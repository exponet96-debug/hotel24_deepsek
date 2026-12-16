Imports System
Imports System.Collections.Generic
Imports System.Configuration
Imports System.Globalization
Imports System.IO
Imports System.Linq
Imports System.Net
Imports System.Text
Imports System.Web
Imports System.Web.Script.Serialization
Imports System.Xml

Namespace HotelsApp

    ''' <summary>
    ''' Yandex Cloud Search API v2: позиция сайта по запросу — на .NET, без SQL.
    '''
    ''' Зачем свой клиент, если есть процедура dbo.usp_GetYandexPosition. Процедура ходит
    ''' в API через Ole Automation: на каждый запрос — sp_OACreate, ADODB.Stream, обратный
    ''' разбор base64 и вызов из SQL Server. Для одиночной проверки этого достаточно, но на
    ''' списке запросов накладные расходы складываются, и страница ждёт минутами.
    '''
    ''' Здесь то же самое, но одним HTTPS-запросом: Convert.FromBase64String и XmlDocument.
    ''' Правила те же, что в процедуре: ответ приходит как JSON с base64 от XML, документы
    ''' берутся из grouping/group/doc/url, позиция считается по порядку документов, а
    ''' совпадение — по хосту (с поддоменами) и, если он задан, по пути.
    '''
    ''' Ключи — из зашифрованной секции appSettings, в разметку и в адрес не попадают.
    ''' </summary>
    Public Class YandexSearchApi

        ''' <summary>Имя ключа appSettings с каталогом Yandex Cloud.</summary>
        Public Const FolderSettingName As String = "YandexSearchFolderId"

        ''' <summary>Имя ключа appSettings с API-ключом сервисного аккаунта.</summary>
        Public Const ApiKeySettingName As String = "YandexSearchApiKey"

        Private Const Endpoint As String = "https://searchapi.api.cloud.yandex.net/v2/web/search"

        ''' <summary>Сколько ждём ответа API. Страницу открывает человек и ждёт у экрана.</summary>
        Private Const TimeoutMs As Integer = 15000

        ''' <summary>Сколько раз повторяем при 429 и 5xx.</summary>
        Private Const MaxRetries As Integer = 3

        ''' <summary>
        ''' Минимальный интервал между запросами к Search API, в миллисекундах.
        '''
        ''' У сервиса квота «search-api.webSearchRequestsPerSecond» — 1 запрос в секунду на
        ''' всё приложение. Страница проверки запускает до четырёх запросов параллельно, и
        ''' каждый запрос просит ещё и несколько страниц — то есть пачкой уходило больше
        ''' запросов в секунду, чем разрешено, и API отвечал 429 «rate quota limit exceed».
        '''
        ''' Поэтому перед КАЖДЫМ запросом (включая повторы) берётся слот из общей очереди:
        ''' следующее окно — не раньше чем через 1100 мс после предыдущего. Параллельные
        ''' потоки при этом не отключаются, они просто ждут своей очереди.
        ''' </summary>
        Private Const MinRequestIntervalMs As Integer = 1100

        ''' <summary>Общая очередь слотов: последнее выданное время следующего запроса (UTC).</summary>
        Private Shared ReadOnly RateGate As New Object()
        Private Shared RateNextUtc As DateTime = DateTime.MinValue

        ''' <summary>
        ''' Ждём, пока наступит наш слот. Время резервируется под замком, а сон — уже вне
        ''' него: иначе четыре потока ждали бы по очереди под замком и выходили бы всё равно
        ''' пачкой. Схема «занять слот и поспать до него» даёт ровно один запрос в секунду.
        ''' </summary>
        Private Shared Sub WaitForRateSlot()
            Dim waitMs As Integer

            SyncLock RateGate
                Dim now As DateTime = DateTime.UtcNow
                Dim start As DateTime = If(RateNextUtc > now, RateNextUtc, now)
                RateNextUtc = start.AddMilliseconds(MinRequestIntervalMs)
                waitMs = CInt(Math.Max(0.0, (start - now).TotalMilliseconds))
            End SyncLock

            If waitMs > 0 Then
                System.Threading.Thread.Sleep(waitMs)
            End If
        End Sub

        ''' <summary>Результат проверки одного запроса.</summary>
        Public Class PositionResult
            ''' <summary>Запрос, который проверяли.</summary>
            Public Property Query As String = ""

            ''' <summary>Позиция в выдаче; 0 — не найдено среди проверенных страниц.</summary>
            Public Property Position As Integer = 0

            ''' <summary>Адрес, который совпал с проверяемым сайтом. "" — не найдено.</summary>
            Public Property FoundUrl As String = ""

            ''' <summary>Сколько страниц выдачи успели посмотреть.</summary>
            Public Property PagesChecked As Integer = 0

            ''' <summary>Сколько документов просмотрено всего.</summary>
            Public Property DocsChecked As Integer = 0

            ''' <summary>Сколько заняла проверка, мс. Заполняет вызывающий.</summary>
            Public Property ElapsedMs As Integer = 0

            ''' <summary>Почему не получилось. "" — получилось.</summary>
            Public Property ErrorText As String = ""
        End Class

        ''' <summary>Значение appSettings без управляющих символов. "" — ключа нет.</summary>
        Public Shared Function Setting(name As String) As String
            Dim raw As String = ConfigurationManager.AppSettings(name)

            If String.IsNullOrEmpty(raw) Then
                Return ""
            End If

            ' Ключ в web.config нередко оказывается с переносом строки, а управляющие символы
            ' в заголовок Authorization не пропускает сам HttpWebRequest.
            Return New String(raw.Where(Function(c) Not Char.IsControl(c)).ToArray()).Trim()
        End Function

        Public Shared Function FolderId() As String
            Return Setting(FolderSettingName)
        End Function

        Public Shared Function ApiKey() As String
            Return Setting(ApiKeySettingName)
        End Function

        ''' <summary>Оба ключа на месте? Иначе проверять нечем.</summary>
        Public Shared Function IsConfigured() As Boolean
            Return FolderId().Length > 0 AndAlso ApiKey().Length > 0
        End Function

        ''' <summary>
        ''' Позиция сайта по одному запросу.
        '''
        ''' Ошибки не выбрасываются наружу: они возвращаются в ErrorText, чтобы список мог
        ''' продолжить работу и показать причину в своей строке.
        ''' </summary>
        Public Shared Function CheckPosition(query As String, targetUrl As String,
                                             regionId As Integer, maxPages As Integer) As PositionResult
            Dim result As New PositionResult()
            result.Query = If(query, "").Trim()

            If String.IsNullOrEmpty(query) OrElse query.Trim().Length = 0 Then
                result.ErrorText = "Пустой запрос."
                Return result
            End If

            Dim target As TargetAddress = TargetAddress.Parse(targetUrl)

            If target Is Nothing Then
                result.ErrorText = "Из адреса не удалось выделить домен: " & targetUrl
                Return result
            End If

            Dim folder As String = FolderId()
            Dim key As String = ApiKey()

            If folder.Length = 0 OrElse key.Length = 0 Then
                result.ErrorText = "В web.config нет ключей " & FolderSettingName & " и " & ApiKeySettingName & "."
                Return result
            End If

            Dim docs As Integer = 0
            Dim pages As Integer = Math.Max(1, maxPages)

            ' По умолчанию .NET держит не больше двух соединений на хост, а страница
            ' запускает четыре проверки параллельно: без этого две из них стояли бы в
            ' очереди за соединением.
            Try
                Dim servicePoint As ServicePoint = ServicePointManager.FindServicePoint(New Uri(Endpoint))
                servicePoint.ConnectionLimit = Math.Max(8, servicePoint.ConnectionLimit)
            Catch ex As Exception
                ' Не удалось поднять лимит — работаем как есть, это не повод падать.
            End Try

            For page As Integer = 0 To pages - 1
                If page > 0 Then
                    ' Пауза между страницами одного запроса: у Яндекса есть лимит на частоту,
                    ' и подряд идущие страницы — самое частое место, где его можно задеть.
                    System.Threading.Thread.Sleep(300)
                End If

                Dim rawData As String = Nothing

                Try
                    Dim json As String = PostWithRetry(BuildRequest(query, folder, regionId, page), key)

                    Dim serializer As New JavaScriptSerializer()
                    Dim envelope As Dictionary(Of String, Object) = Nothing

                    Try
                        envelope = serializer.Deserialize(Of Dictionary(Of String, Object))(json)
                    Catch parseEx As Exception
                        Throw New Exception("Ответ API не разобрался как JSON: " & Shorten(json, 300))
                    End Try

                    If envelope Is Nothing OrElse Not envelope.ContainsKey("rawData") Then
                        Throw New Exception("В ответе API нет rawData: " & Shorten(json, 300))
                    End If

                    rawData = Convert.ToString(envelope("rawData"), CultureInfo.InvariantCulture)

                    If String.IsNullOrEmpty(rawData) Then
                        Throw New Exception("В ответе API пустой rawData.")
                    End If
                Catch ex As Exception
                    result.ErrorText = ex.Message
                    result.PagesChecked = page
                    result.DocsChecked = docs
                    Return result
                End Try

                Dim xmlText As String

                Try
                    xmlText = Encoding.UTF8.GetString(Convert.FromBase64String(rawData.Trim()))
                Catch ex As Exception
                    result.ErrorText = "rawData не декодируется из base64: " & ex.Message
                    result.PagesChecked = page
                    result.DocsChecked = docs
                    Return result
                End Try

                Dim urls As List(Of String)

                Try
                    urls = ExtractUrls(xmlText)
                Catch ex As Exception
                    result.ErrorText = ex.Message
                    result.PagesChecked = page
                    result.DocsChecked = docs
                    Return result
                End Try

                result.PagesChecked = page + 1

                If urls.Count = 0 Then
                    ' Выдача закончилась: дальше страниц нет.
                    Exit For
                End If

                For Each url As String In urls
                    docs += 1
                    result.DocsChecked = docs

                    If target.Matches(url) Then
                        result.Position = docs
                        result.FoundUrl = url
                        Return result
                    End If
                Next
            Next

            result.PagesChecked = Math.Min(pages, Math.Max(1, result.PagesChecked))
            Return result
        End Function

        ''' <summary>Тело запроса к API. JSON собирается сериализатором, а не склейкой.</summary>
        Private Shared Function BuildRequest(query As String, folder As String, regionId As Integer, page As Integer) As String
            Dim queryObject As New Dictionary(Of String, Object)()
            queryObject("searchType") = "SEARCH_TYPE_RU"
            queryObject("queryText") = query.Trim()
            queryObject("page") = page.ToString(CultureInfo.InvariantCulture)

            Dim payload As New Dictionary(Of String, Object)()
            payload("query") = queryObject
            payload("region") = regionId.ToString(CultureInfo.InvariantCulture)
            payload("folderId") = folder
            payload("responseFormat") = "FORMAT_XML"

            Return New JavaScriptSerializer().Serialize(payload)
        End Function

        ''' <summary>POST с повторами на 429 и 5xx. Возвращает тело ответа при 200.</summary>
        Private Shared Function PostWithRetry(body As String, key As String) As String
            Dim attempt As Integer = 0

            Do
                Dim status As Integer = 0
                Dim text As String = Post(body, key, status)

                If status = 200 Then
                    Return text
                End If

                If status = 0 Then
                    Throw New Exception("Нет связи с Yandex API: " & Shorten(text, 300))
                End If

                If (status = 429 OrElse status = 500 OrElse status = 502 OrElse status = 503 OrElse status = 504) AndAlso attempt < MaxRetries Then
                    attempt += 1
                    System.Threading.Thread.Sleep(1000 * attempt)
                    Continue Do
                End If

                Throw New Exception("Yandex API HTTP " & status.ToString(CultureInfo.InvariantCulture) & ": " & Shorten(text, 500))
            Loop
        End Function

        ''' <summary>Один POST. Тело ответа возвращается и при ошибке: там причина.</summary>
        Private Shared Function Post(body As String, key As String, ByRef status As Integer) As String
            ' Квота сервиса — 1 запрос в секунду на приложение: ждём свой слот (см.
            ' WaitForRateSlot). Стоит здесь, а не в вызывающем коде, чтобы очередь была
            ' общей для всех проверок и повторов.
            WaitForRateSlot()

            Dim request As HttpWebRequest = CType(WebRequest.Create(Endpoint), HttpWebRequest)
            request.Method = "POST"
            request.ContentType = "application/json"
            request.Accept = "application/json"
            request.Timeout = TimeoutMs
            request.ReadWriteTimeout = TimeoutMs
            request.KeepAlive = False

            ' Не ждём «100 Continue»: на маленьком теле это только лишний круг задержки.
            Try
                request.ServicePoint.Expect100Continue = False
            Catch ex As Exception
                ' Свойство может быть недоступно — не критично.
            End Try

            Try
                request.Headers("Authorization") = "Api-Key " & key
            Catch ex As ArgumentException
                Throw New Exception("Ключ " & ApiKeySettingName & " содержит недопустимые символы " &
                                    "(похоже, при копировании попал перенос строки).")
            End Try

            Dim bytes As Byte() = Encoding.UTF8.GetBytes(body)
            request.ContentLength = bytes.Length

            Using stream As Stream = request.GetRequestStream()
                stream.Write(bytes, 0, bytes.Length)
            End Using

            Try
                Using response As HttpWebResponse = CType(request.GetResponse(), HttpWebResponse)
                    status = CInt(response.StatusCode)

                    Using reader As New StreamReader(response.GetResponseStream(), Encoding.UTF8)
                        Return reader.ReadToEnd()
                    End Using
                End Using
            Catch ex As WebException
                If ex.Response IsNot Nothing Then
                    Using response As HttpWebResponse = CType(ex.Response, HttpWebResponse)
                        status = CInt(response.StatusCode)

                        Using reader As New StreamReader(response.GetResponseStream(), Encoding.UTF8)
                            Return reader.ReadToEnd()
                        End Using
                    End Using
                End If

                status = 0
                Return ex.Message
            End Try
        End Function

        ''' <summary>
        ''' Адреса документов страницы в порядке выдачи. local-name() — чтобы не зависеть
        ''' от namespace, если Яндекс когда-нибудь его добавит.
        ''' </summary>
        Private Shared Function ExtractUrls(xmlText As String) As List(Of String)
            Dim urls As New List(Of String)()

            If String.IsNullOrEmpty(xmlText) Then
                Return urls
            End If

            Dim doc As New XmlDocument()

            Try
                doc.LoadXml(xmlText.TrimStart(ChrW(65279)))
            Catch ex As Exception
                Throw New Exception("XML из rawData не разобрался: " & ex.Message)
            End Try

            Dim nodes As XmlNodeList = doc.SelectNodes(
                "//*[local-name()='grouping']/*[local-name()='group']/*[local-name()='doc']/*[local-name()='url']")

            If nodes IsNot Nothing Then
                For Each node As XmlNode In nodes
                    If node IsNot Nothing AndAlso node.InnerText IsNot Nothing Then
                        Dim url As String = node.InnerText.Trim()

                        If url.Length > 0 Then
                            urls.Add(url)
                        End If
                    End If
                Next
            End If

            Return urls
        End Function

        Private Shared Function Shorten(text As String, max As Integer) As String
            If String.IsNullOrEmpty(text) Then
                Return ""
            End If

            If text.Length <= max Then
                Return text
            End If

            Return text.Substring(0, max) & "…"
        End Function

        ''' <summary>
        ''' Проверяемый адрес: хост без www и, если он был, путь. Совпадением считается
        ''' тот же хост, его поддомен (m., www.) и — когда путь задан — URL, содержащий
        ''' этот путь.
        '''
        ''' Имена свойств с суффиксом Name/Prefix, а не Host/Path: VB не различает регистр,
        ''' и локальная переменная host внутри Matches перекрыла бы свойство Host — сравнение
        ''' пошло бы само с собой, и совпадал бы любой сайт.
        ''' </summary>
        Private Class TargetAddress
            Public Property HostName As String = ""
            Public Property PathPrefix As String = ""

            Public Shared Function Parse(raw As String) As TargetAddress
                If String.IsNullOrEmpty(raw) Then
                    Return Nothing
                End If

                Dim value As String = raw.Trim().ToLowerInvariant()

                If value.StartsWith("https://") Then
                    value = value.Substring(8)
                ElseIf value.StartsWith("http://") Then
                    value = value.Substring(7)
                End If

                Dim cut As Integer = value.IndexOfAny(New Char() {"?"c, "#"c})

                If cut >= 0 Then
                    value = value.Substring(0, cut)
                End If

                Dim slash As Integer = value.IndexOf("/"c)
                Dim host As String = If(slash >= 0, value.Substring(0, slash), value)
                Dim path As String = If(slash >= 0, value.Substring(slash), "")

                If host.StartsWith("www.") Then
                    host = host.Substring(4)
                End If

                If host.Length = 0 Then
                    Return Nothing
                End If

                Dim target As New TargetAddress()
                target.HostName = host
                target.PathPrefix = path.TrimEnd("/"c)
                Return target
            End Function

            Public Function Matches(url As String) As Boolean
                If String.IsNullOrEmpty(url) Then
                    Return False
                End If

                Dim lower As String = url.ToLowerInvariant()

                If PathPrefix.Length > 0 AndAlso Not lower.Contains(PathPrefix) Then
                    Return False
                End If

                Dim uri As Uri = Nothing

                If Not Uri.TryCreate(url, UriKind.Absolute, uri) Then
                    Return False
                End If

                Dim docHost As String = uri.Host.ToLowerInvariant()

                Return String.Equals(docHost, HostName, StringComparison.OrdinalIgnoreCase) OrElse
                       docHost.EndsWith("." & HostName, StringComparison.OrdinalIgnoreCase)
            End Function
        End Class
    End Class
End Namespace
