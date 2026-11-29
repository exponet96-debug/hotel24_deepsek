Imports System
Imports System.Collections
Imports System.Collections.Generic
Imports System.Configuration
Imports System.Globalization
Imports System.IO
Imports System.Linq
Imports System.Net
Imports System.Text
Imports System.Web
Imports System.Web.Script.Serialization

Namespace HotelsApp

    ''' <summary>
    ''' Яндекс Вебмастер, API v4: что поисковик знает про наши карты сайта.
    '''
    ''' Зачем он тут. Карт сайта у нас десятки (см. правила Rewrites_sitemap* в web.config), и
    ''' вопрос «а Яндекс их вообще забрал, сколько в них увидел адресов и на что ругается»
    ''' отвечается только с его стороны. Отсюда и ручка, которую прислал владелец:
    '''   GET /v4/user/{user-id}/hosts/{host-id}/sitemaps ? [parent_id] &amp; [limit] &amp; [from]
    '''
    ''' Номера user-id и host-id нам неизвестны, и угадывать их нечем: оба берутся у самого
    ''' API — сначала GET /v4/user/ (кто мы с этим токеном), потом GET .../hosts/ (какие сайты
    ''' за нами). Поэтому здесь три вызова, а не один.
    '''
    ''' ТОКЕН ЗДЕСЬ СВОЙ, а не партнёрский. YandexTravelOAuthToken выдан приложению Travel и
    ''' к Вебмастеру отношения не имеет: у Вебмастера свои права (webmaster:hostinfo), и токен
    ''' под них получается отдельно, на oauth.yandex.ru. Поэтому ключ новый —
    ''' YandexWebmasterOAuthToken в appSettings. Нет ключа — модуль ничего не делает и прямо
    ''' об этом говорит; подставлять вместо него партнёрский нельзя, это был бы заведомо
    ''' чужой ключ в чужую дверь.
    '''
    ''' Разбор ответа — НАМЕРЕННО без имён полей. Владелец прислал только вид запроса, а как
    ''' называются поля в ответе, мы не знаем и выдумывать не станем: ResponseTable находит в
    ''' ответе первый массив объектов и показывает ровно те поля, которые в нём есть, своими
    ''' именами. Когда увидим настоящий ответ — тогда и будет разбор по именам, а до тех пор
    ''' страница показывает правду, а не догадку. Сырой ответ рядом, целиком.
    '''
    ''' Кэша нет: это служебный запрос владельца, десяток в день, и показывать ему вместо
    ''' ответа Яндекса позапрошлый ответ незачем.
    ''' </summary>
    Public Class YandexWebmaster

        ''' <summary>Имя ключа в appSettings. Своё, не партнёрское — см. описание класса.</summary>
        Public Const TokenAppSettingName As String = "YandexWebmasterOAuthToken"

        Private Const ApiHost As String = "https://api.webmaster.yandex.net"

        ''' <summary>Сколько ждём ответа. Страницу открывает человек и ждёт у экрана.</summary>
        Private Const TimeoutMs As Integer = 15000

        ''' <summary>Адрес последнего запроса — без токена: он уходит заголовком.</summary>
        Public Property LastRequestUrl As String = ""

        ''' <summary>Код ответа HTTP последнего запроса. 0 — до сервера не дошло вовсе.</summary>
        Public Property LastStatusCode As Integer = 0

        ''' <summary>Ответ как пришёл, целиком.</summary>
        Public Property LastRawResponse As String = ""

        ''' <summary>Почему не получилось. "" — получилось.</summary>
        Public Property LastError As String = ""

        ''' <summary>Токен из web.config, очищенный от переносов. "" — ключа нет.</summary>
        Public Shared Function Token() As String
            Dim raw As String = ConfigurationManager.AppSettings(TokenAppSettingName)

            If String.IsNullOrEmpty(raw) Then
                Return ""
            End If

            ' Токен в web.config нередко оказывается с переносом строки, а управляющие символы
            ' в заголовок Authorization не пропускает сам HttpWebRequest (так же сделано у
            ' партнёрского токена, см. HotelReviewsBlock).
            Return New String(raw.Where(Function(c) Not Char.IsControl(c)).ToArray()).Trim()
        End Function

        Public Shared Function IsConfigured() As Boolean
            Return Token().Length > 0
        End Function

        ''' <summary>GET /v4/user/ — кто мы с этим токеном. Отсюда берётся user-id.</summary>
        Public Function FetchUser() As String
            Return CallApi(ApiHost & "/v4/user/")
        End Function

        ''' <summary>GET /v4/user/{user-id}/hosts/ — какие сайты за нами. Отсюда host-id.</summary>
        Public Function FetchHosts(userId As String) As String
            If String.IsNullOrEmpty(userId) Then
                LastError = "Не задан user-id: сначала спросите «кто я»."
                Return Nothing
            End If

            Return CallApi(ApiHost & "/v4/user/" & HttpUtility.UrlEncode(userId) & "/hosts/")
        End Function

        ''' <summary>
        ''' GET /v4/user/{user-id}/hosts/{host-id}/sitemaps — карты сайта, как их видит Яндекс.
        '''
        ''' Все три необязательных параметра — ровно те, что в присланном виде запроса:
        ''' parent_id (карты внутри индексной), limit и from (постраничный обход). Пустые не
        ''' дописываются: лишний пустой параметр — это запрос, которого API не обещало.
        ''' </summary>
        Public Function FetchSitemaps(userId As String, hostId As String,
                                      parentId As String, limit As Integer, fromId As String) As String
            If String.IsNullOrEmpty(userId) OrElse String.IsNullOrEmpty(hostId) Then
                LastError = "Нужны оба номера: user-id и host-id."
                Return Nothing
            End If

            Dim url As New StringBuilder()
            url.Append(ApiHost).Append("/v4/user/").Append(HttpUtility.UrlEncode(userId))
            url.Append("/hosts/").Append(HttpUtility.UrlEncode(hostId)).Append("/sitemaps")

            Dim first As Boolean = True

            If Not String.IsNullOrEmpty(parentId) Then
                url.Append(If(first, "?", "&")).Append("parent_id=").Append(HttpUtility.UrlEncode(parentId))
                first = False
            End If

            If limit > 0 Then
                url.Append(If(first, "?", "&")).Append("limit=").Append(limit.ToString(CultureInfo.InvariantCulture))
                first = False
            End If

            If Not String.IsNullOrEmpty(fromId) Then
                url.Append(If(first, "?", "&")).Append("from=").Append(HttpUtility.UrlEncode(fromId))
                first = False
            End If

            Return CallApi(url.ToString())
        End Function

        ''' <summary>
        ''' GET /v4/user/{user-id}/hosts/{host-id}/search-urls/in-search/history — сколько
        ''' наших страниц было в поиске, по дням.
        '''
        ''' Зачем это владельцу. Карты сайта отвечают «что мы отдали поисковику», а эта ручка —
        ''' «сколько из этого он держит в поиске» и как число менялось. Вопрос один и тот же,
        ''' поэтому ручка живёт рядом с картами сайта, в том же разделе.
        '''
        ''' Обе границы необязательные, как в описании (date_from, date_to), и пустыми не
        ''' дописываются. Значения уходят РОВНО такими, как их написал владелец: в описании
        ''' сказано «datetime» без образца, а придумывать за API вид даты (с временем,
        ''' с часовым поясом) мы не станем. Не тот вид — API скажет это сам, и его ответ
        ''' виден на странице целиком.
        ''' </summary>
        Public Function FetchInSearchHistory(userId As String, hostId As String,
                                             dateFrom As String, dateTo As String) As String
            If String.IsNullOrEmpty(userId) OrElse String.IsNullOrEmpty(hostId) Then
                LastError = "Нужны оба номера: user-id и host-id."
                Return Nothing
            End If

            Dim url As New StringBuilder()
            url.Append(ApiHost).Append("/v4/user/").Append(HttpUtility.UrlEncode(userId))
            url.Append("/hosts/").Append(HttpUtility.UrlEncode(hostId))
            url.Append("/search-urls/in-search/history")

            Dim first As Boolean = True

            If Not String.IsNullOrEmpty(dateFrom) Then
                url.Append(If(first, "?", "&")).Append("date_from=").Append(HttpUtility.UrlEncode(dateFrom))
                first = False
            End If

            If Not String.IsNullOrEmpty(dateTo) Then
                url.Append(If(first, "?", "&")).Append("date_to=").Append(HttpUtility.UrlEncode(dateTo))
                first = False
            End If

            Return CallApi(url.ToString())
        End Function

        ''' <summary>
        ''' Один GET с токеном в заголовке Authorization.
        '''
        ''' Ответ с ошибкой у этого API содержательный (нет прав, неизвестный host-id,
        ''' просрочен токен), поэтому его текст не глотается, а показывается как есть: на
        ''' служебной странице причина отказа и есть ответ на вопрос.
        ''' </summary>
        Private Function CallApi(url As String) As String
            LastRequestUrl = url
            LastStatusCode = 0
            LastRawResponse = ""
            LastError = ""

            Dim oauthToken As String = Token()

            If oauthToken.Length = 0 Then
                LastError = "В web.config нет ключа " & TokenAppSettingName & " — спрашивать Вебмастера нечем."
                Return Nothing
            End If

            Try
                Dim request As HttpWebRequest = CType(WebRequest.Create(url), HttpWebRequest)
                request.Method = "GET"
                request.Accept = "application/json"
                request.Timeout = TimeoutMs

                Try
                    request.Headers("Authorization") = "OAuth " & oauthToken
                Catch headerEx As ArgumentException
                    LastError = "Ключ " & TokenAppSettingName & " содержит недопустимые символы " &
                                "(похоже, при копировании в web.config попал перенос строки). " &
                                "Впишите его заново одной строкой."
                    Return Nothing
                End Try

                Using response As HttpWebResponse = CType(request.GetResponse(), HttpWebResponse)
                    LastStatusCode = CInt(response.StatusCode)

                    Using reader As New StreamReader(response.GetResponseStream(), Encoding.UTF8)
                        LastRawResponse = reader.ReadToEnd()
                        Return LastRawResponse
                    End Using
                End Using
            Catch ex As WebException
                If ex.Response IsNot Nothing Then
                    Dim webResponse As HttpWebResponse = TryCast(ex.Response, HttpWebResponse)

                    If webResponse IsNot Nothing Then
                        LastStatusCode = CInt(webResponse.StatusCode)
                    End If

                    Using reader As New StreamReader(ex.Response.GetResponseStream(), Encoding.UTF8)
                        LastRawResponse = reader.ReadToEnd()
                    End Using

                    LastError = "Вебмастер ответил ошибкой " & LastStatusCode.ToString(CultureInfo.InvariantCulture) & "."
                Else
                    LastError = "Не удалось связаться с Вебмастером: " & ex.Message
                End If

                Return Nothing
            Catch ex As Exception
                LastError = "Неожиданная ошибка при запросе к Вебмастеру: " & ex.Message
                Return Nothing
            End Try
        End Function

        ''' <summary>
        ''' Значение поля верхнего уровня строкой. "" — такого поля нет.
        '''
        ''' Нужно ровно для двух номеров, без которых следующего запроса не сделать: user_id из
        ''' ответа про нас и host_id из списка сайтов. Имена эти — не догадка о схеме, а то, что
        ''' видно в самом ответе: страница сначала показывает ответ целиком, и номер из него
        ''' переносится в поле формы хоть руками.
        ''' </summary>
        Public Shared Function TopField(json As String, name As String) As String
            Dim root As Dictionary(Of String, Object) = ParseObject(json)

            If root Is Nothing Then
                Return ""
            End If

            Dim value As Object = Nothing

            If Not root.TryGetValue(name, value) OrElse value Is Nothing Then
                Return ""
            End If

            Return Convert.ToString(value, CultureInfo.InvariantCulture)
        End Function

        ''' <summary>
        ''' Ответ как таблица: имена столбцов берутся из самого ответа.
        '''
        ''' Как работает. В разобранном ответе ищется первый массив, в котором лежат объекты
        ''' (у списков Вебмастера это и есть список); столбцы — все поля, встреченные в этих
        ''' объектах, по порядку первого появления. Вложенный объект или массив показывается
        ''' своим JSON-видом в одной ячейке: разворачивать его, не зная схемы, значило бы
        ''' решать за API, что в нём главное.
        '''
        ''' Nothing — в ответе списка нет (ошибка, пустой ответ, одиночный объект). Тогда
        ''' страница показывает только сырой ответ, и это честнее пустой таблицы.
        ''' </summary>
        Public Shared Function ResponseTable(json As String) As WebmasterTable
            Dim root As Dictionary(Of String, Object) = ParseObject(json)

            If root Is Nothing Then
                Return Nothing
            End If

            Dim list As ArrayList = FindObjectList(root, 0)

            If list Is Nothing OrElse list.Count = 0 Then
                Return Nothing
            End If

            Dim table As New WebmasterTable()

            For Each item As Object In list
                Dim row As Dictionary(Of String, Object) = TryCast(item, Dictionary(Of String, Object))

                If row Is Nothing Then
                    Continue For
                End If

                Dim cells As New Dictionary(Of String, String)(StringComparer.Ordinal)

                For Each pair As KeyValuePair(Of String, Object) In row
                    If Not table.Columns.Contains(pair.Key) Then
                        table.Columns.Add(pair.Key)
                    End If

                    cells(pair.Key) = CellText(pair.Value)
                Next

                table.Rows.Add(cells)
            Next

            If table.Rows.Count = 0 Then
                Return Nothing
            End If

            Return table
        End Function

        ''' <summary>
        ''' Первый массив объектов в ответе, хоть на каком уровне. Глубина ограничена: ответ
        ''' чужой, и обходить его без потолка — приглашение зациклиться на вложенности.
        ''' </summary>
        Private Shared Function FindObjectList(node As Object, depth As Integer) As ArrayList
            If depth > 6 OrElse node Is Nothing Then
                Return Nothing
            End If

            Dim asObject As Dictionary(Of String, Object) = TryCast(node, Dictionary(Of String, Object))

            If asObject IsNot Nothing Then
                For Each pair As KeyValuePair(Of String, Object) In asObject
                    Dim found As ArrayList = FindObjectList(pair.Value, depth + 1)

                    If found IsNot Nothing Then
                        Return found
                    End If
                Next

                Return Nothing
            End If

            Dim asList As ArrayList = TryCast(node, ArrayList)

            If asList Is Nothing Then
                Return Nothing
            End If

            For Each item As Object In asList
                If TryCast(item, Dictionary(Of String, Object)) IsNot Nothing Then
                    Return asList
                End If
            Next

            Return Nothing
        End Function

        ''' <summary>Значение в ячейку: простое — строкой, составное — своим JSON-видом.</summary>
        Private Shared Function CellText(value As Object) As String
            If value Is Nothing Then
                Return ""
            End If

            If TypeOf value Is Dictionary(Of String, Object) OrElse TypeOf value Is ArrayList Then
                Try
                    Return New JavaScriptSerializer().Serialize(value)
                Catch ex As Exception
                    Return "(не показать)"
                End Try
            End If

            If TypeOf value Is Boolean Then
                Return If(CBool(value), "да", "нет")
            End If

            Return Convert.ToString(value, CultureInfo.InvariantCulture)
        End Function

        ''' <summary>Разбор ответа в словарь. Nothing — это не объект JSON.</summary>
        Private Shared Function ParseObject(json As String) As Dictionary(Of String, Object)
            If String.IsNullOrEmpty(json) Then
                Return Nothing
            End If

            Try
                Dim serializer As New JavaScriptSerializer()

                ' Потолок на длину ответа снят: у списка карт сайта он может быть большим, а
                ' по умолчанию сериализатор отказывает уже на четырёх мегабайтах.
                serializer.MaxJsonLength = Integer.MaxValue

                Return serializer.Deserialize(Of Dictionary(Of String, Object))(json)
            Catch ex As Exception
                Return Nothing
            End Try
        End Function

        ''' <summary>Красивый вид JSON — чтобы сырой ответ можно было читать глазами.</summary>
        Public Shared Function Pretty(json As String) As String
            If String.IsNullOrEmpty(json) Then
                Return ""
            End If

            Dim sb As New StringBuilder()
            Dim indent As Integer = 0
            Dim inString As Boolean = False
            Dim escaped As Boolean = False

            For Each symbol As Char In json
                If inString Then
                    sb.Append(symbol)

                    If escaped Then
                        escaped = False
                    ElseIf symbol = "\"c Then
                        escaped = True
                    ElseIf symbol = """"c Then
                        inString = False
                    End If

                    Continue For
                End If

                Select Case symbol
                    Case """"c
                        inString = True
                        sb.Append(symbol)
                    Case "{"c, "["c
                        indent += 1
                        sb.Append(symbol).Append(vbLf).Append(New String(" "c, indent * 2))
                    Case "}"c, "]"c
                        indent -= 1
                        If indent < 0 Then
                            indent = 0
                        End If
                        sb.Append(vbLf).Append(New String(" "c, indent * 2)).Append(symbol)
                    Case ","c
                        sb.Append(symbol).Append(vbLf).Append(New String(" "c, indent * 2))
                    Case ":"c
                        sb.Append(": ")
                    Case " "c, ChrW(9), ChrW(13), ChrW(10)
                        ' Пробелы между значениями пропускаем: свои мы уже расставили.
                        ' Символы заданы кодами, а не vbTab и роднёй: те — строки, и
                        ' сравнивать их с Char пришлось бы с индексом, то есть загадкой.
                    Case Else
                        sb.Append(symbol)
                End Select
            Next

            Return sb.ToString()
        End Function
    End Class

    ''' <summary>Список из ответа Вебмастера: столбцы и строки, как их назвал сам API.</summary>
    Public Class WebmasterTable
        Public Property Columns As New List(Of String)
        Public Property Rows As New List(Of Dictionary(Of String, String))
    End Class
End Namespace
