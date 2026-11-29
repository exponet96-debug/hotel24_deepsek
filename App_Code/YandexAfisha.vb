Imports System
Imports System.Collections.Generic
Imports System.Configuration
Imports System.Globalization
Imports System.IO
Imports System.Net
Imports System.Text
Imports System.Text.RegularExpressions
Imports System.Web
Imports System.Web.Caching
Imports System.Web.Script.Serialization

Namespace HotelsApp

    ''' <summary>Одно мероприятие афиши — ровно те поля ответа, которые показывает
    ''' страница. Остальные (genres_id, pro_culture_id и соседние) не читаются: показать
    ''' их нечем, справочника жанров у нас нет.</summary>
    Public Class AfishaEvent

        Public Property Id As Long = 0
        Public Property Name As String = ""

        ''' <summary>Возрастная отметка строкой — «6+», «18+». Приходит уже со знаком.</summary>
        Public Property Age As String = ""

        ''' <summary>Картинка мероприятия. Выбирается из трёх полей ответа
        ''' (image_list, image, image_poster) — первое непустое и похожее на адрес.</summary>
        Public Property ImageUrl As String = ""

        Public Property Description As String = ""

    End Class

    ''' <summary>Исход запроса афиши. Отдельный класс, а не общая переменная класса:
    ''' запросов одновременно много, и «почему пусто» у каждого своё.</summary>
    Public Class AfishaResult

        ''' <summary>Что произошло: ok, no-auth, no-city, http, bad-json, empty, error.
        ''' Наружу этот код отдаётся только в режиме отладки (?debug=1), посетителю —
        ''' разметка или пустой ответ.</summary>
        Public Property Outcome As String = ""

        Public Property StatusCode As Integer = 0
        Public Property Items As New List(Of AfishaEvent)

        Public ReadOnly Property HasItems As Boolean
            Get
                Return Items IsNot Nothing AndAlso Items.Count > 0
            End Get
        End Property

    End Class

    ''' <summary>
    ''' Афиша мероприятий города — запрос activity.list к API Яндекс.Билетов
    ''' (api.tickets.yandex.net/api/agent/), по описанию, которое прислал владелец.
    '''
    ''' Две настройки в appSettings, обе заполняет владелец на сервере, в чат они не
    ''' попадают:
    '''   * YandexTicketsAuth — идентификатор внешней системы (параметр auth). Без него
    '''     запрос не уходит вовсе: на чужой ключ надеяться нечего, а ходить к партнёру
    '''     заведомо негодным запросом незачем.
    '''   * YandexTicketsCityMap — соответствие «номер города у нас = номер города в
    '''     Яндексе», например "1=213;2=2". Номера разные, и угадывать их нельзя: запрос
    '''     с чужим city_id вернёт чужой город, и это будет выглядеть как рабочая афиша.
    '''     Нет записи для города — страница честно говорит, что афиша для него не
    '''     настроена.
    '''
    ''' Ответ кладётся в память приложения на CacheMinutes. Это не про скорость, а про
    ''' уважение к партнёру: страницу города открывают тысячи раз, а список мероприятий
    ''' за полчаса не меняется.
    '''
    ''' Cached() network НЕ трогает — её зовёт страница, когда рисует разметку сервером.
    ''' Fetch() ходит к API — её зовёт только ручка /afishalist.ashx, то есть уже браузер.
    ''' Тот же приём, что у гидов (WeekendGuide.Stored против Build): первый посетитель не
    ''' должен ждать чужой сервер с пустым экраном.
    ''' </summary>
    Public Class YandexAfisha

        Private Const ApiUrl As String = "https://api.tickets.yandex.net/api/agent/"
        Private Const AuthAppSettingName As String = "YandexTicketsAuth"
        Private Const CityMapAppSettingName As String = "YandexTicketsCityMap"
        Private Const RequestTimeoutMs As Integer = 8000
        Private Const CacheMinutes As Integer = 30
        Private Const DescriptionLength As Integer = 320

        ''' <summary>Сколько мероприятий просим за раз и максимум, который примем от
        ''' адреса запроса. Потолок нужен, чтобы ?limit=100000 не превращался в вызов,
        ''' которого партнёр от нас не ждёт.</summary>
        Public Const DefaultLimit As Integer = 24
        Public Const MaxLimit As Integer = 48

        Private Shared ReadOnly TagPattern As New Regex("<[^>]{1,400}>", RegexOptions.Compiled)
        Private Shared ReadOnly SpacePattern As New Regex("\s+", RegexOptions.Compiled)

        ''' <summary>Ключ внешней системы из настроек, без управляющих символов: в
        ''' web.config значение нередко оказывается с переносом строки, а он поехал бы
        ''' прямо в адрес запроса.</summary>
        Private Shared Function AuthToken() As String
            Dim raw As String = ConfigurationManager.AppSettings(AuthAppSettingName)

            If String.IsNullOrEmpty(raw) Then
                Return ""
            End If

            Dim builder As New StringBuilder()

            For Each c As Char In raw
                If Not Char.IsControl(c) Then
                    builder.Append(c)
                End If
            Next

            Return builder.ToString().Trim()
        End Function

        ''' <summary>Настроен ли ключ. Страница спрашивает об этом, чтобы не предлагать
        ''' человеку подождать загрузку, которой не будет.</summary>
        Public Shared Function AuthConfigured() As Boolean
            Return AuthToken().Length > 0
        End Function

        ''' <summary>
        ''' Номер города в Яндексе по нашему номеру города. Ноль — соответствия нет.
        '''
        ''' Разбор строки настройки вида "1=213;2=2". Перенос строки и пробелы вокруг
        ''' пар допускаются: настройку правит человек, а не программа.
        ''' </summary>
        Public Shared Function YandexCityId(cityId As Integer) As Integer
            If cityId <= 0 Then
                Return 0
            End If

            Dim raw As String = ConfigurationManager.AppSettings(CityMapAppSettingName)

            If String.IsNullOrEmpty(raw) Then
                Return 0
            End If

            Dim pairs As String() = raw.Split(New Char() {";"c, ","c, " "c, ControlChars.Lf, ControlChars.Cr},
                                              StringSplitOptions.RemoveEmptyEntries)

            For Each pair As String In pairs
                Dim parts As String() = pair.Split("="c)

                If parts.Length = 2 Then
                    Dim ours As Integer
                    Dim theirs As Integer

                    If Integer.TryParse(parts(0).Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, ours) AndAlso
                       Integer.TryParse(parts(1).Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, theirs) AndAlso
                       ours = cityId AndAlso theirs > 0 Then
                        Return theirs
                    End If
                End If
            Next

            Return 0
        End Function

        Private Shared Function CacheKey(yandexCityId As Integer, limit As Integer, offset As Integer) As String
            Return "afisha:" & yandexCityId.ToString(CultureInfo.InvariantCulture) & ":" &
                   limit.ToString(CultureInfo.InvariantCulture) & ":" &
                   offset.ToString(CultureInfo.InvariantCulture)
        End Function

        ''' <summary>
        ''' Готовый список из памяти приложения — к API не ходит и ничего не ждёт.
        ''' Nothing значит «ещё не спрашивали»: страница в этом случае рисует заглушку, а
        ''' список просит скрипт.
        ''' </summary>
        Public Shared Function Cached(cityId As Integer, limit As Integer, offset As Integer) As List(Of AfishaEvent)
            Dim yandexCity As Integer = YandexCityId(cityId)

            If yandexCity <= 0 Then
                Return Nothing
            End If

            Dim stored As Object = HttpRuntime.Cache(CacheKey(yandexCity, limit, offset))

            If stored Is Nothing Then
                Return Nothing
            End If

            Return TryCast(stored, List(Of AfishaEvent))
        End Function

        ''' <summary>
        ''' Список мероприятий города: память приложения, а если там пусто — запрос к API.
        ''' Всегда возвращает объект исхода, никогда Nothing: «почему пусто» нужно и
        ''' ручке, и режиму отладки.
        ''' </summary>
        Public Shared Function Fetch(cityId As Integer, limit As Integer, offset As Integer) As AfishaResult
            Dim result As New AfishaResult()

            If limit <= 0 OrElse limit > MaxLimit Then
                limit = DefaultLimit
            End If

            If offset < 0 Then
                offset = 0
            End If

            Dim auth As String = AuthToken()

            If auth.Length = 0 Then
                result.Outcome = "no-auth"
                Return result
            End If

            Dim yandexCity As Integer = YandexCityId(cityId)

            If yandexCity <= 0 Then
                result.Outcome = "no-city"
                Return result
            End If

            Dim key As String = CacheKey(yandexCity, limit, offset)
            Dim stored As List(Of AfishaEvent) = TryCast(HttpRuntime.Cache(key), List(Of AfishaEvent))

            If stored IsNot Nothing Then
                result.Items = stored

                If stored.Count > 0 Then
                    result.Outcome = "ok"
                Else
                    ' В памяти лежит и пустой ответ — это такой же ответ партнёра, и
                    ' отличать его от «ещё не спрашивали» нужно в отладке.
                    result.Outcome = "empty"
                End If

                Return result
            End If

            Dim statusCode As Integer = 0
            Dim body As String = CallApi(auth, yandexCity, limit, offset, statusCode)
            result.StatusCode = statusCode

            If String.IsNullOrEmpty(body) Then
                result.Outcome = "http"
                Return result
            End If

            Dim items As List(Of AfishaEvent) = Parse(body)

            If items Is Nothing Then
                result.Outcome = "bad-json"
                Return result
            End If

            result.Items = items

            If items.Count = 0 Then
                ' Пустой список — такой же ответ партнёра, как и полный: в городе на эти
                ' дни ничего не продаётся. Кладём его в память тоже, иначе каждый заход
                ' снова дёргал бы API ради того же «ничего».
                result.Outcome = "empty"
            Else
                result.Outcome = "ok"
            End If

            HttpRuntime.Cache.Insert(key, items, Nothing,
                                     DateTime.UtcNow.AddMinutes(CacheMinutes),
                                     Cache.NoSlidingExpiration)

            Return result
        End Function

        ''' <summary>
        ''' Сам запрос: POST, параметры в адресе — так описан метод у владельца. Тело
        ''' пустое, поэтому ContentLength = 0: без него HttpWebRequest ждал бы, что мы
        ''' что-то пришлём.
        '''
        ''' Пустая строка — ответа нет. Код HTTP уходит в statusCode: 403 на ключ и
        ''' обрыв связи — разные беды, и в отладке их надо различать.
        ''' </summary>
        Private Shared Function CallApi(auth As String, yandexCityId As Integer, limit As Integer,
                                        offset As Integer, ByRef statusCode As Integer) As String
            Dim url As String = ApiUrl &
                "?action=activity.list" &
                "&auth=" & HttpUtility.UrlEncode(auth) &
                "&city_id=" & yandexCityId.ToString(CultureInfo.InvariantCulture) &
                "&limit=" & limit.ToString(CultureInfo.InvariantCulture) &
                "&offset=" & offset.ToString(CultureInfo.InvariantCulture)

            Try
                Dim request As HttpWebRequest = CType(WebRequest.Create(url), HttpWebRequest)
                request.Method = "POST"
                request.ContentLength = 0
                request.Accept = "application/json"
                request.UserAgent = "Hotel24Bot/1.0 (https://www.hotel24.ru; афиша города)"
                request.Timeout = RequestTimeoutMs
                request.ReadWriteTimeout = RequestTimeoutMs

                Using response As HttpWebResponse = CType(request.GetResponse(), HttpWebResponse)
                    statusCode = CInt(response.StatusCode)

                    Using reader As New StreamReader(response.GetResponseStream(), Encoding.UTF8)
                        Return reader.ReadToEnd()
                    End Using
                End Using
            Catch ex As WebException
                Dim failed As HttpWebResponse = TryCast(ex.Response, HttpWebResponse)

                If failed IsNot Nothing Then
                    statusCode = CInt(failed.StatusCode)
                End If

                Return ""
            Catch ex As Exception
                Return ""
            End Try
        End Function

        ''' <summary>
        ''' Разбор ответа {"status": ..., "result": [...]}. Nothing — ответ не похож на
        ''' описанный: это не «мероприятий нет», и выдавать его за пустую афишу нельзя.
        ''' </summary>
        Private Shared Function Parse(body As String) As List(Of AfishaEvent)
            Try
                Dim serializer As New JavaScriptSerializer()
                serializer.MaxJsonLength = Integer.MaxValue

                Dim root As Dictionary(Of String, Object) =
                    TryCast(serializer.DeserializeObject(body), Dictionary(Of String, Object))

                If root Is Nothing OrElse Not root.ContainsKey("result") Then
                    Return Nothing
                End If

                Dim rows As Object() = TryCast(root("result"), Object())

                If rows Is Nothing Then
                    Return Nothing
                End If

                Dim items As New List(Of AfishaEvent)

                For Each row As Object In rows
                    Dim map As Dictionary(Of String, Object) = TryCast(row, Dictionary(Of String, Object))

                    If map Is Nothing Then
                        Continue For
                    End If

                    Dim item As New AfishaEvent()
                    item.Id = Num(map, "id")
                    item.Name = SpacePattern.Replace(Txt(map, "name"), " ").Trim()
                    item.Age = Txt(map, "age").Trim()
                    item.ImageUrl = FirstImage(map)
                    item.Description = PlainText(Txt(map, "description"), DescriptionLength)

                    ' Мероприятие без названия показывать нечем: карточка из одной
                    ' картинки — это не мероприятие.
                    If item.Name.Length > 0 Then
                        items.Add(item)
                    End If
                Next

                Return items
            Catch ex As Exception
                Return Nothing
            End Try
        End Function

        Private Shared Function Txt(map As Dictionary(Of String, Object), key As String) As String
            If map Is Nothing OrElse Not map.ContainsKey(key) OrElse map(key) Is Nothing Then
                Return ""
            End If

            Return Convert.ToString(map(key), CultureInfo.InvariantCulture)
        End Function

        Private Shared Function Num(map As Dictionary(Of String, Object), key As String) As Long
            Dim value As Long

            If Long.TryParse(Txt(map, key), NumberStyles.Integer, CultureInfo.InvariantCulture, value) Then
                Return value
            End If

            Return 0
        End Function

        ''' <summary>
        ''' Первая годная картинка из трёх полей ответа. Порядок — от списочной к
        ''' афишной: в карточке стоит горизонтальная, постер в неё не ляжет.
        '''
        ''' Адрес без схемы ("//avatars...") дополняем https: в разметке он сработал бы и
        ''' так, но страница у нас всегда по https, и пусть это будет видно явно.
        ''' </summary>
        Private Shared Function FirstImage(map As Dictionary(Of String, Object)) As String
            For Each key As String In New String() {"image_list", "image", "image_poster"}
                Dim value As String = Txt(map, key).Trim()

                If value.StartsWith("//", StringComparison.Ordinal) Then
                    value = "https:" & value
                End If

                If value.StartsWith("https://", StringComparison.OrdinalIgnoreCase) OrElse
                   value.StartsWith("http://", StringComparison.OrdinalIgnoreCase) Then
                    Return value
                End If
            Next

            Return ""
        End Function

        ''' <summary>
        ''' Описание в виде обычного текста: теги вырезаем, сущности раскрываем, длину
        ''' режем по границе слова. Чужую разметку в свою страницу не вставляем — что
        ''' именно придёт в этом поле, мы не решаем.
        ''' </summary>
        Private Shared Function PlainText(raw As String, maxLength As Integer) As String
            If String.IsNullOrEmpty(raw) Then
                Return ""
            End If

            Dim text As String = HttpUtility.HtmlDecode(TagPattern.Replace(raw, " "))
            text = SpacePattern.Replace(text, " ").Trim()

            If text.Length <= maxLength Then
                Return text
            End If

            Dim cut As Integer = text.LastIndexOf(" "c, maxLength)

            If cut < maxLength \ 2 Then
                cut = maxLength
            End If

            Return text.Substring(0, cut).TrimEnd(" "c, ","c, "."c, ";"c, ":"c, "-"c) & "…"
        End Function

        ''' <summary>
        ''' Карточки мероприятий — одна разметка на всех: сервером её кладёт страница,
        ''' когда список уже в памяти, и та же самая приходит от ручки по ajax. Будь их
        ''' две, они разошлись бы на второй правке стилей.
        ''' </summary>
        Public Shared Function RenderCards(items As List(Of AfishaEvent)) As String
            If items Is Nothing OrElse items.Count = 0 Then
                Return ""
            End If

            Dim html As New StringBuilder()

            For Each item As AfishaEvent In items
                html.Append("<article class=""afisha-card"">")

                If item.ImageUrl.Length > 0 Then
                    html.Append("<div class=""afisha-card-pic""><img src=""").
                         Append(HotelsFormat.H(item.ImageUrl)).
                         Append(""" alt="""" loading=""lazy"" decoding=""async"" /></div>")
                End If

                html.Append("<div class=""afisha-card-body"">")
                html.Append("<h3 class=""afisha-card-name"">").Append(HotelsFormat.H(item.Name)).Append("</h3>")

                If item.Age.Length > 0 Then
                    html.Append("<span class=""afisha-card-age"">").Append(HotelsFormat.H(item.Age)).Append("</span>")
                End If

                If item.Description.Length > 0 Then
                    html.Append("<p class=""afisha-card-text"">").Append(HotelsFormat.H(item.Description)).Append("</p>")
                End If

                html.Append("</div></article>")
            Next

            Return html.ToString()
        End Function

    End Class

End Namespace
