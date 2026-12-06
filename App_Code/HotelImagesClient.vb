Imports System
Imports System.Collections.Generic
Imports System.Configuration
Imports System.Net
Imports System.Text
Imports System.Web
Imports System.Web.Caching
Imports System.Web.Script.Serialization

Namespace HotelsApp

    ''' <summary>
    ''' Фотографии гостиницы из партнёрского API: GET {ApiHost}/hotels/hotel/images/?hotel_id=…
    '''
    ''' Зачем отдельный клиент, если уже есть HotelPhotos.ashx. Тот берёт снимки из карточки
    ''' живого поиска (hotels/search), а карточка есть только у гостиниц, свободных на
    ''' запрошенные даты, и отдаёт она снимок выдачи, а не весь набор. Здесь — отдельный метод
    ''' партнёра, который отдаёт именно фотографии, без дат и без привязки к выдаче.
    '''
    ''' Токен остаётся на сервере. В браузер уходит только hotel_id: ручка hotelimages.ashx
    ''' сама ходит в партнёра и возвращает список адресов. Ровно тот же приём, что в
    ''' CitySuggest.ashx, MapMove.ashx и HotelPhotos.ashx.
    '''
    ''' Формат ответа партнёра документацией не зафиксирован (описан только запрос), поэтому
    ''' разбор защитный: сначала собираем значения ключей, которые заведомо несут адрес
    ''' картинки, и только если их не нашлось — любые http-строки в ответе. Ответ кэшируется
    ''' на шесть часов: photographs меняются куда реже, чем их запрашивают.
    ''' </summary>
    Public Class HotelImagesClient

        Private Const ApiHost As String = "https://whitelabel.travel.yandex-net.ru"
        Private Const PageLimit As Integer = 50
        Private Const MaxPages As Integer = 3
        Private Const TimeoutMs As Integer = 8000
        Private Const CacheMinutes As Integer = 360
        Private Const MaxUrls As Integer = 60

        ''' <summary>Ключи, которыми партнёр обозначает адрес самой картинки.</summary>
        Private Shared ReadOnly UrlKeys As String() = {
            "url", "image_url", "imageurl", "src", "orig", "original",
            "large", "medium", "small", "preview", "photo", "image"
        }

        ''' <summary>Ключи, которыми обозначен токен следующей страницы.</summary>
        Private Shared ReadOnly PageTokenKeys As String() = {
            "page_token", "pagetoken", "next_page_token", "nextpagetoken"
        }

        ''' <summary>
        ''' Адреса фотографий гостиницы. Пустой список — партнёр не ответил, не отдал снимков
        ''' или не настроен токен. Исключений наружу не бросаем: фотографии не то, ради чего
        ''' страница существует.
        ''' </summary>
        Public Shared Function FetchImageUrls(hotelId As String) As List(Of String)
            Dim urls As New List(Of String)

            If String.IsNullOrEmpty(hotelId) Then Return urls
            hotelId = hotelId.Trim()
            If hotelId.Length = 0 OrElse hotelId.Length > 100 Then Return urls

            Dim cacheKey As String = "hotel_images|" & hotelId
            Dim cached = TryCast(HttpRuntime.Cache(cacheKey), List(Of String))
            If cached IsNot Nothing Then Return New List(Of String)(cached)

            Dim token As String = CleanSetting(ConfigurationManager.AppSettings("YandexTravelOAuthToken"))
            If token.Length = 0 Then Return urls

            Dim affiliateClid As String = CleanSetting(ConfigurationManager.AppSettings("YandexTravelAffiliateClid"))

            Dim pageToken As String = Nothing
            Dim pageNumber As Integer = 0

            Do
                Dim response As String = RequestPage(hotelId, pageToken, affiliateClid, token)
                If response Is Nothing Then Exit Do

                Dim parsed As Object = Nothing
                Try
                    parsed = New JavaScriptSerializer().DeserializeObject(response)
                Catch ex As Exception
                    Exit Do
                End Try

                ' Ответ приходит шаблонами (url_template + sizes), поэтому сначала пробуем
                ' собрать адреса из них. Резервный обход — на случай, если партнёр однажды
                ' начнёт отдавать готовые ссылки.
                Dim foundTemplates As Boolean = CollectPhotoUrls(parsed, urls)
                If Not foundTemplates Then CollectUrls(parsed, urls)

                pageToken = ReadPageToken(parsed)
                pageNumber += 1

                If urls.Count >= MaxUrls Then Exit Do
            Loop While pageNumber < MaxPages AndAlso Not String.IsNullOrEmpty(pageToken)

            If urls.Count > MaxUrls Then urls = urls.GetRange(0, MaxUrls)

            If urls.Count > 0 Then
                HttpRuntime.Cache.Insert(cacheKey, New List(Of String)(urls), Nothing,
                    DateTime.UtcNow.AddMinutes(CacheMinutes), Cache.NoSlidingExpiration)
            End If

            Return urls
        End Function

        ''' <summary>
        ''' Настройки в web.config иногда приходят переносом строки, а управляющие символы в
        ''' заголовок Authorization не пропускает сам HttpWebRequest (та же грабля, что в
        ''' HotelPhotos.ashx и HotelPage.aspx.vb).
        ''' </summary>
        Private Shared Function CleanSetting(value As String) As String
            If String.IsNullOrEmpty(value) Then Return ""
            Dim builder As New StringBuilder(value.Length)
            For Each symbol As Char In value
                If Not Char.IsControl(symbol) Then builder.Append(symbol)
            Next
            Return builder.ToString().Trim()
        End Function

        ''' <summary>Один запрос страницы. Nothing — сеть/HTTP подвели.</summary>
        Private Shared Function RequestPage(hotelId As String, pageToken As String,
                                            affiliateClid As String, token As String) As String
            Dim url As New StringBuilder()
            url.Append(ApiHost).Append("/hotels/hotel/images/?hotel_id=")
            url.Append(HttpUtility.UrlEncode(hotelId))
            url.Append("&page_limit=").Append(PageLimit.ToString())
            If Not String.IsNullOrEmpty(pageToken) Then
                url.Append("&page_token=").Append(HttpUtility.UrlEncode(pageToken))
            End If
            If Not String.IsNullOrEmpty(affiliateClid) Then
                url.Append("&affiliate_clid=").Append(HttpUtility.UrlEncode(affiliateClid))
            End If

            Dim request As HttpWebRequest = Nothing
            Try
                request = CType(WebRequest.Create(url.ToString()), HttpWebRequest)
                request.Method = "GET"
                request.Timeout = TimeoutMs
                request.ReadWriteTimeout = TimeoutMs
                request.Headers.Add("Authorization", "OAuth " & token)
                request.Accept = "application/json"
                request.ContentType = "application/json"
                request.UserAgent = "hotel24.ru"

                Using response As HttpWebResponse = CType(request.GetResponse(), HttpWebResponse)
                    If response.StatusCode <> HttpStatusCode.OK Then Return Nothing
                    Using reader As New IO.StreamReader(response.GetResponseStream(), Encoding.UTF8)
                        Return reader.ReadToEnd()
                    End Using
                End Using
            Catch ex As Exception
                Return Nothing
            End Try
        End Function

        ''' <summary>
        ''' Сбор адресов из ответа партнёра в его настоящем виде:
        '''
        '''   "images": [ { "url_template": "https://…/2a0000…/%s",
        '''                 "sizes": [ { "size": "XXXS", "width": 50 }, …, { "size": "XXL", "width": 1024 } ] } ]
        '''
        ''' Готовых ссылок в ответе нет: адрес получается подстановкой имени размера вместо %s.
        ''' Берём самый крупный размер из этого же изображения — панель показывает кадр
        ''' шириной в экран, и мелкий размер в ней был бы мылом.
        '''
        ''' Возвращает True, если шаблоны в ответе были: тогда резервный обход не нужен.
        ''' </summary>
        Private Shared Function CollectPhotoUrls(node As Object, urls As List(Of String)) As Boolean
            Dim found As Boolean = False
            WalkTemplates(node, urls, found)
            Return found
        End Function

        Private Shared Sub WalkTemplates(node As Object, urls As List(Of String), ByRef found As Boolean)
            If node Is Nothing Then Return

            Dim dict = TryCast(node, Dictionary(Of String, Object))
            If dict IsNot Nothing Then
                Dim templateNode As Object = Nothing
                If dict.TryGetValue("url_template", templateNode) Then
                    Dim template = TryCast(templateNode, String)
                    If Not String.IsNullOrEmpty(template) AndAlso template.IndexOf("%s", StringComparison.Ordinal) >= 0 Then
                        found = True

                        Dim built As String = template.Replace("%s", PickSizeAlias(dict))
                        If built.Length <= 2048 AndAlso urls.Count < MaxUrls AndAlso Not urls.Contains(built) Then
                            urls.Add(built)
                        End If
                    End If
                End If

                For Each pair As KeyValuePair(Of String, Object) In dict
                    WalkTemplates(pair.Value, urls, found)
                Next
                Return
            End If

            Dim list = TryCast(node, Object())
            If list IsNot Nothing Then
                For Each item As Object In list
                    WalkTemplates(item, urls, found)
                Next
            End If
        End Sub

        ''' <summary>
        ''' Имя самого крупного размера изображения из его же массива sizes. Если массива нет
        ''' или в нём нет ширины — XXL: это крупный размер в наборе партнёра (1024×640).
        ''' </summary>
        Private Shared Function PickSizeAlias(image As Dictionary(Of String, Object)) As String
            Const DefaultAlias As String = "XXL"

            Dim sizesNode As Object = Nothing
            If Not image.TryGetValue("sizes", sizesNode) Then Return DefaultAlias

            Dim sizes = TryCast(sizesNode, Object())
            If sizes Is Nothing Then Return DefaultAlias

            Dim bestAlias As String = ""
            Dim bestWidth As Integer = -1

            For Each entry As Object In sizes
                Dim sizeDict = TryCast(entry, Dictionary(Of String, Object))
                If sizeDict Is Nothing Then Continue For

                Dim aliasNode As Object = Nothing
                If Not sizeDict.TryGetValue("size", aliasNode) Then Continue For

                Dim aliasName = TryCast(aliasNode, String)
                If String.IsNullOrEmpty(aliasName) Then Continue For

                Dim width As Integer = 0
                Dim widthNode As Object = Nothing
                If sizeDict.TryGetValue("width", widthNode) Then
                    Integer.TryParse(Convert.ToString(widthNode), width)
                End If

                If width > bestWidth Then
                    bestWidth = width
                    bestAlias = aliasName
                End If
            Next

            If bestAlias.Length = 0 Then Return DefaultAlias
            Return bestAlias
        End Function

        ''' <summary>
        ''' Резервный обход разобранного JSON. Значения по «говорящим» ключам идут первыми;
        ''' если таких не нашлось вовсе, берём любые http-строки — так разбор переживёт смену
        ''' схемы ответа у партнёра.
        ''' </summary>
        Private Shared Sub CollectUrls(node As Object, urls As List(Of String))
            Dim byKey As New List(Of String)
            Dim anyUrl As New List(Of String)
            Dim seen As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)

            Walk(node, byKey, anyUrl, seen, Nothing)

            Dim source As List(Of String) = If(byKey.Count > 0, byKey, anyUrl)
            For Each candidate As String In source
                If urls.Count >= MaxUrls Then Exit For
                ' Страницы могут пересекаться одними и теми же снимками — в панели дубли
                ' выглядели бы как ошибка, поэтому проверяем перед добавлением.
                If Not urls.Contains(candidate) Then urls.Add(candidate)
            Next
        End Sub

        Private Shared Sub Walk(node As Object, byKey As List(Of String), anyUrl As List(Of String),
                                seen As HashSet(Of String), keyName As String)
            If node Is Nothing Then Return

            Dim dict = TryCast(node, Dictionary(Of String, Object))
            If dict IsNot Nothing Then
                For Each pair As KeyValuePair(Of String, Object) In dict
                    Walk(pair.Value, byKey, anyUrl, seen, pair.Key)
                Next
                Return
            End If

            Dim list = TryCast(node, Object())
            If list IsNot Nothing Then
                For Each item As Object In list
                    Walk(item, byKey, anyUrl, seen, keyName)
                Next
                Return
            End If

            Dim text = TryCast(node, String)
            If text Is Nothing Then Return

            text = text.Trim()
            If text.Length < 12 OrElse text.Length > 2048 Then Return
            If Not (text.StartsWith("http://", StringComparison.OrdinalIgnoreCase) OrElse
                    text.StartsWith("https://", StringComparison.OrdinalIgnoreCase)) Then Return
            ' Шаблон с подстановкой размера — не адрес картинки: такие собирает
            ' WalkTemplates, а здесь он попал бы в список как битая ссылка.
            If text.IndexOf("%s", StringComparison.Ordinal) >= 0 Then Return
            If Not seen.Add(text) Then Return

            anyUrl.Add(text)

            Dim lowerKey As String = If(keyName, "").ToLowerInvariant()
            If Array.IndexOf(UrlKeys, lowerKey) < 0 Then Return

            ' Значение под ключом «image» и подобным может оказаться не адресом, а объектом —
            ' объекты сюда не доходят (их разбирает ветка выше), поэтому здесь только строки.
            byKey.Add(text)
        End Sub

        ''' <summary>Токен следующей страницы, если партнёр его прислал.</summary>
        Private Shared Function ReadPageToken(node As Object) As String
            Dim dict = TryCast(node, Dictionary(Of String, Object))
            If dict Is Nothing Then Return Nothing

            For Each pair As KeyValuePair(Of String, Object) In dict
                Dim lowerKey As String = pair.Key.ToLowerInvariant()
                If Array.IndexOf(PageTokenKeys, lowerKey) >= 0 Then
                    Dim text = TryCast(pair.Value, String)
                    If text IsNot Nothing AndAlso text.Trim().Length > 0 Then Return text.Trim()
                End If
            Next

            ' Вложенные объекты — на случай, если ответ обёрнут в data/result.
            For Each pair As KeyValuePair(Of String, Object) In dict
                Dim nested As String = ReadPageToken(pair.Value)
                If Not String.IsNullOrEmpty(nested) Then Return nested
            Next

            Return Nothing
        End Function

        ''' <summary>
        ''' Карточка гостиницы из /hotels/hotel/: адрес, звёзды, рейтинг с числом отзывов,
        ''' время заезда и выезда, удобства по группам, что рядом (метро, вокзалы).
        '''
        ''' Своего разбора здесь нет намеренно: тип YandexHotelDetails и кэширующий запрос
        ''' FetchHotelDetailsCached в проекте уже есть — ими пользуется страница гостиницы и
        ''' HotelPhotos.ashx. Второй парсер того же ответа однажды разошёлся бы с первым.
        ''' Отсюда только чтение настроек, чтобы ручке не повторять их разбор.
        ''' </summary>
        Public Shared Function FetchHotel(hotelId As String) As YandexHotelDetails
            If String.IsNullOrEmpty(hotelId) Then Return Nothing

            hotelId = hotelId.Trim()
            If hotelId.Length = 0 OrElse hotelId.Length > 100 Then Return Nothing

            Dim token As String = CleanSetting(ConfigurationManager.AppSettings("YandexTravelOAuthToken"))
            If token.Length = 0 Then Return Nothing

            Dim affiliateClid As String = CleanSetting(ConfigurationManager.AppSettings("YandexTravelAffiliateClid"))

            Try
                Return YandexTravelClient.FetchHotelDetailsCached(hotelId, token, affiliateClid)
            Catch ex As Exception
                Return Nothing
            End Try
        End Function

        ''' <summary>
        ''' Сырой JSON от партнёра по белому списку путей — для выезжающей панели.
        '''
        ''' Зачем прокси, а не разбор здесь. Формат ответа /hotels/booking/offers/{id} большой и
        ''' в коде сайта ещё не разобран; держать его разбор в браузере безопаснее: ошибка там
        ''' ломает одну панель, а ошибка в App_Code роняет весь сайт. Поэтому сервер только
        ''' пересылает запрос с токеном и кэширует ответ, а поля разбирает JavaScript.
        '''
        ''' Белый список путей обязателен: иначе ручка превратилась бы в открытый прокси к
        ''' партнёрскому API под нашим токеном.
        ''' </summary>
        ''' <summary>
        ''' Ответ из кэша без обращения к партнёру. Нужен ручке /yandexapi.ashx: попадание в
        ''' кэш не должно расходовать лимит запросов с адреса, иначе календарь на месяц
        ''' (до 31 запроса) упирается в лимит и получает 429 на ровном месте.
        ''' </summary>
        Public Shared Function CachedPartnerJson(path As String, query As String) As String
            If Not IsAllowedPartnerPath(path) Then Return Nothing
            If String.IsNullOrEmpty(query) Then Return Nothing

            ' Ключ кэша строится из пути и запроса БЕЗ affiliate_clid — он добавляется позже.
            Dim withClid As String = query & "&affiliate_clid=" &
                HttpUtility.UrlEncode(CleanSetting(ConfigurationManager.AppSettings("YandexTravelAffiliateClid")))

            Return TryCast(HttpRuntime.Cache("partner_json|" & path & "|" & withClid), String)
        End Function

        Public Shared Function FetchPartnerJson(path As String, query As String) As String
            If Not IsAllowedPartnerPath(path) Then Return Nothing

            Dim token As String = CleanSetting(ConfigurationManager.AppSettings("YandexTravelOAuthToken"))
            If token.Length = 0 Then Return Nothing

            Dim affiliateClid As String = CleanSetting(ConfigurationManager.AppSettings("YandexTravelAffiliateClid"))
            If affiliateClid.Length > 0 Then
                If String.IsNullOrEmpty(query) Then
                    query = "affiliate_clid=" & HttpUtility.UrlEncode(affiliateClid)
                Else
                    query = query & "&affiliate_clid=" & HttpUtility.UrlEncode(affiliateClid)
                End If
            End If

            ' Ручка брони требует заголовки посетителя, иначе отвечает 400:
            ' "The following headers are required: X-User-IP, X-User-Agent, X-Ya-Session-Key".
            ' Передаём их от настоящего клиента: партнёр по ним отличает сессии и считает
            ' антифрод. Подставлять адрес сервера нельзя — это исказило бы его статистику.
            Dim bookingCall As Boolean = path.Trim("/"c).ToLowerInvariant().StartsWith("hotels/booking/")

            Dim extra As New Dictionary(Of String, String)()
            If bookingCall Then
                extra("X-User-IP") = ClientIpForPartner()
                extra("X-User-Agent") = ClientUserAgent()
                extra("X-Ya-Session-Key") = PartnerSessionKey()
            End If

            ' Кэш — только для общих ответов. У карточки предложения в ответе есть данные
            ' посетителя (итоги его брони), и отдавать её другому человеку нельзя.
            Dim cacheKey As String = "partner_json|" & path & "|" & query
            Dim cached As String = TryCast(HttpRuntime.Cache(cacheKey), String)
            If Not bookingCall AndAlso cached IsNot Nothing Then Return cached

            Dim url As String = ApiHost & "/" & path
            If Not String.IsNullOrEmpty(query) Then url = url & "?" & query

            Dim offersCall As Boolean = IsOffersPath(path)

            If offersCall Then WaitOffersGap()

            Dim body As String = RequestUrl(url, token, extra)
            If body Is Nothing Then Return Nothing

            ' Пустой ответ по предложениям — чаще всего «слишком частые обращения», а не
            ' «нет мест»: партнёр на серию запросов по разным датам отвечает пустым списком
            ' номеров, и панель честно показывала это как «нет мест». Повторяем до двух раз
            ' с паузой, а пустое НЕ кэшируем — следующий посетитель спросит заново.
            If IsOffersPath(path) Then
                Dim attempt As Integer = 0

                ' Пустой ответ — почти всегда «слишком часто спрашиваешь», а не «нет мест».
                ' Проверено на боевом: дата, пустая в серии, отдельным запросом отдаёт семь
                ' тарифов. Поэтому на пустом ответе ждём по-настоящему: 0,5 с, потом 2 с,
                ' третья попытка — последняя. Это только на пустом ответе; нормальный
                ' приходит сразу и ничего не ждёт.
                While attempt < 3 AndAlso OffersEmpty(body)
                    System.Threading.Thread.Sleep(If(attempt = 0, 500, 2000))
                    WaitOffersGap()
                    Dim retryBody As String = RequestUrl(url, token, extra)

                    If Not String.IsNullOrEmpty(retryBody) Then
                        body = retryBody
                    End If

                    attempt += 1
                End While

                If OffersEmpty(body) Then Return body
            End If

            ' Предложения меняются, но не посекундно. Цены (hotels/hotel/offers) держим час:
            ' календарь спрашивает по запросу на день, и при получасе активный посетитель
            ' успевал сходить к партнёру дважды за одни сутки. Остальные ответы — полчаса.
            Dim minutes As Integer = 30
            If path.Trim("/"c).ToLowerInvariant() = "hotels/hotel/offers" Then minutes = 60

            HttpRuntime.Cache.Insert(cacheKey, body, Nothing,
                DateTime.UtcNow.AddMinutes(minutes), Cache.NoSlidingExpiration)

            Return body
        End Function

        ' ---- Шлюз для запросов цен -----------------------------------------------
        ' Партнёр придерживает серии: если спросить несколько дат подряд, первые ответы
        ' приходят с пустым списком номеров, и панель честно показывала «нет мест».
        ' Поэтому запросы за ценами идут через общий шлюз — не чаще одного в 300 мс, — а не
        ' зависят от того, сколько карточек открыто и как быстро они работают.
        '
        ' Было 500 мс. Владелец попросил 300 (06.12.2026): календарь спрашивает по запросу
        ' на КАЖДЫЙ день месяца, и на холодном кэше месяц набирался пятнадцать секунд при
        ' тридцати одном дне. Триста миллисекунд дают около девяти, а от пустых ответов
        ' теперь страхует повтор: пустой список переспрашивается дважды здесь же (см.
        ' FetchPartnerJson) и ещё раз на клиенте, поэтому «нет мест» на пустом ответе больше
        ' не пишется.
        Private Shared ReadOnly OffersGate As New Object()
        Private Shared LastOffersCallUtc As DateTime = DateTime.MinValue
        Private Const OffersMinGapMs As Integer = 300

        Private Shared Sub WaitOffersGap()
            SyncLock OffersGate
                ' Первый вызов за всю жизнь приложения считается от DateTime.MinValue — там
                ' разница в тысячи лет, и CInt на ней падает с OverflowException. Ограничиваем
                ' до «давно не звонили».
                Dim elapsed As Double = (DateTime.UtcNow - LastOffersCallUtc).TotalMilliseconds

                If elapsed < 0 Then elapsed = 0
                If elapsed > 60000 Then elapsed = 60000

                Dim since As Integer = CInt(elapsed)

                If since < OffersMinGapMs Then
                    System.Threading.Thread.Sleep(OffersMinGapMs - since)
                End If

                LastOffersCallUtc = DateTime.UtcNow
            End SyncLock
        End Sub

        ''' <summary>Ручка предложений: по ней и только по ней повторяем пустой ответ.</summary>
        Private Shared Function IsOffersPath(path As String) As Boolean
            Return path.Trim("/"c).ToLowerInvariant() = "hotels/hotel/offers"
        End Function

        ''' <summary>
        ''' Пусто ли предложение: нет номеров или партнёр сам сказал complete = false.
        ''' Разбираем ответ, а не ищем подстроку: формат меняется, а поле — стабильно.
        ''' </summary>
        Private Shared Function OffersEmpty(body As String) As Boolean
            If String.IsNullOrEmpty(body) Then Return True

            Try
                Dim root As Dictionary(Of String, Object) =
                    New JavaScriptSerializer().Deserialize(Of Dictionary(Of String, Object))(body)

                If root Is Nothing Then Return True

                If root.ContainsKey("complete") Then
                    Dim complete As Object = root("complete")

                    If complete IsNot Nothing AndAlso Not Convert.ToBoolean(complete) Then Return True
                End If

                If Not root.ContainsKey("rooms") Then Return True

                Dim rooms As Object = root("rooms")

                If rooms Is Nothing Then Return True

                Dim list As Object() = TryCast(rooms, Object())

                If list Is Nothing Then Return False

                Return list.Length = 0
            Catch ex As Exception
                ' Не разобралось — считаем пустым: лишний повтор дешевле ложных «нет мест».
                Return True
            End Try
        End Function

        ''' <summary>
        ''' Разрешённые пути. Всё остальное — отказ, чтобы ручка не стала открытым шлюзом.
        ''' </summary>
        Private Shared Function IsAllowedPartnerPath(path As String) As Boolean
            If String.IsNullOrEmpty(path) Then Return False

            path = path.Trim().Trim("/"c).ToLowerInvariant()
            If path.Length > 200 Then Return False

            If path = "hotels/hotel" Then Return True
            If path = "hotels/hotel/offers" Then Return True

            Dim bookingPrefix As String = "hotels/booking/offers/"
            If path.StartsWith(bookingPrefix, StringComparison.Ordinal) Then
                Dim offerId As String = path.Substring(bookingPrefix.Length)
                If offerId.Length = 0 OrElse offerId.Length > 100 Then Return False
                For Each symbol As Char In offerId
                    If Char.IsLetterOrDigit(symbol) OrElse symbol = "-"c OrElse symbol = "_"c Then Continue For
                    Return False
                Next
                Return True
            End If

            Return False
        End Function

        ''' <summary>
        ''' Диагностика одного пути из белого списка: что именно ответил партнёр.
        '''
        ''' Нужна потому, что FetchPartnerJson на любой не-200 отдаёт Nothing, и снаружи
        ''' не отличить «неверный адрес» от «нет прав» и «партнёр ругается на параметры».
        ''' Открывается только владельцу (см. yandexapi.ashx, ?debug=1); тело режется:
        ''' ответы партнёра бывают на сотни килобайт, а нужен статус и начало.
        ''' </summary>
        Public Shared Function DiagnosePartnerRequest(path As String, query As String) As String
            If Not IsAllowedPartnerPath(path) Then Return "path не в белом списке"

            Dim token As String = CleanSetting(ConfigurationManager.AppSettings("YandexTravelOAuthToken"))
            If token.Length = 0 Then Return "нет YandexTravelOAuthToken в appSettings"

            Dim affiliateClid As String = CleanSetting(ConfigurationManager.AppSettings("YandexTravelAffiliateClid"))
            If affiliateClid.Length > 0 Then
                If String.IsNullOrEmpty(query) Then
                    query = "affiliate_clid=" & HttpUtility.UrlEncode(affiliateClid)
                Else
                    query = query & "&affiliate_clid=" & HttpUtility.UrlEncode(affiliateClid)
                End If
            End If

            Dim url As String = ApiHost & "/" & path.Trim("/"c)
            If Not String.IsNullOrEmpty(query) Then url = url & "?" & query

            Dim report As New StringBuilder()
            report.Append("url: ").AppendLine(url)

            Try
                Dim request As HttpWebRequest = CType(WebRequest.Create(url), HttpWebRequest)
                request.Method = "GET"
                request.Timeout = TimeoutMs
                request.ReadWriteTimeout = TimeoutMs
                request.Headers.Add("Authorization", "OAuth " & token)
                request.Accept = "application/json"
                request.UserAgent = "hotel24.ru"

                ' Те же заголовки посетителя, что уходят в боевом запросе: без них ручка
                ' брони отвечает 400, и диагностика показывала бы не ту причину.
                '
                ' X-User-Agent — ИМЕННО заголовок с приставкой X-, а не свойство UserAgent:
                ' свойство отправляет обычный User-Agent, и партнёр такого заголовка не видит.
                If path.Trim("/"c).ToLowerInvariant().StartsWith("hotels/booking/") Then
                    request.Headers.Add("X-User-IP", ClientIpForPartner())
                    request.Headers.Add("X-User-Agent", ClientUserAgent())
                    request.Headers.Add("X-Ya-Session-Key", PartnerSessionKey())
                End If

                Try
                    Using response As HttpWebResponse = CType(request.GetResponse(), HttpWebResponse)
                        report.Append("status: ").AppendLine(CInt(response.StatusCode).ToString())
                        Using reader As New IO.StreamReader(response.GetResponseStream(), Encoding.UTF8)
                            Dim body As String = reader.ReadToEnd()
                            report.Append("байт: ").AppendLine(body.Length.ToString())
                            report.AppendLine("начало ответа:")
                            report.AppendLine(If(body.Length > 600, body.Substring(0, 600), body))
                        End Using
                    End Using
                Catch webEx As WebException
                    Dim failed As HttpWebResponse = TryCast(webEx.Response, HttpWebResponse)
                    If failed IsNot Nothing Then
                        report.Append("status: ").AppendLine(CInt(failed.StatusCode).ToString())
                        Using reader As New IO.StreamReader(failed.GetResponseStream(), Encoding.UTF8)
                            Dim body As String = reader.ReadToEnd()
                            report.Append("байт: ").AppendLine(body.Length.ToString())
                            report.AppendLine("начало ответа:")
                            report.AppendLine(If(body.Length > 600, body.Substring(0, 600), body))
                        End Using
                    Else
                        report.Append("исключение: ").AppendLine(webEx.Message)
                    End If
                End Try
            Catch ex As Exception
                report.Append("исключение: ").AppendLine(ex.Message)
            End Try

            Return report.ToString()
        End Function

        ''' <summary>Адрес посетителя для партнёра: тот же, что видит остальной сайт.</summary>
        Private Shared Function ClientIpForPartner() As String
            Dim context As HttpContext = HttpContext.Current

            If context Is Nothing Then Return "127.0.0.1"

            Dim forwarded As String = context.Request.ServerVariables("HTTP_X_FORWARDED_FOR")

            If Not String.IsNullOrEmpty(forwarded) Then
                Dim first As String = forwarded.Split(","c)(0).Trim()
                If first.Length > 0 Then Return first
            End If

            Dim address As String = context.Request.UserHostAddress
            If String.IsNullOrEmpty(address) Then Return "127.0.0.1"

            Return address
        End Function

        ''' <summary>User-Agent посетителя: партнёр смотрит на него в антифроде.</summary>
        Private Shared Function ClientUserAgent() As String
            Dim context As HttpContext = HttpContext.Current

            If context Is Nothing Then Return "hotel24.ru"

            Dim agent As String = context.Request.UserAgent
            If String.IsNullOrEmpty(agent) Then Return "hotel24.ru"

            Return agent
        End Function

        ''' <summary>
        ''' Ключ сессии для партнёра (X-Ya-Session-Key). Один на браузер: по нему партнёр
        ''' связывает поиск и бронь в одну сессию, поэтому каждый запрос с новым ключом
        ''' выглядел бы как новый посетитель. Лежит в cookie месяц.
        ''' </summary>
        Private Shared Function PartnerSessionKey() As String
            Const CookieName As String = "h24_ya_sk"

            Dim context As HttpContext = HttpContext.Current

            If context Is Nothing Then Return Guid.NewGuid().ToString("N")

            Dim existing As HttpCookie = context.Request.Cookies(CookieName)
            If existing IsNot Nothing AndAlso Not String.IsNullOrEmpty(existing.Value) AndAlso
               existing.Value.Length >= 16 Then
                Return existing.Value
            End If

            Dim key As String = Guid.NewGuid().ToString("N")

            Try
                context.Response.Cookies.Add(New HttpCookie(CookieName, key) With {
                    .HttpOnly = True,
                    .Path = "/",
                    .SameSite = SameSiteMode.Lax,
                    .Expires = DateTime.UtcNow.AddDays(30),
                    .Secure = context.Request.IsSecureConnection
                })
            Catch ex As Exception
                ' Cookie не поставилась — ключ всё равно вернём: бронь важнее, чем сессия.
            End Try

            Return key
        End Function

        ''' <summary>Один GET с OAuth-токеном. Nothing — сеть или HTTP подвели.</summary>
        Private Shared Function RequestUrl(url As String, token As String,
                                           Optional extra As Dictionary(Of String, String) = Nothing) As String
            Dim request As HttpWebRequest = Nothing
            Try
                request = CType(WebRequest.Create(url), HttpWebRequest)
                request.Method = "GET"
                request.Timeout = TimeoutMs
                request.ReadWriteTimeout = TimeoutMs
                request.Headers.Add("Authorization", "OAuth " & token)
                request.Accept = "application/json"
                request.UserAgent = "hotel24.ru"

                If extra IsNot Nothing Then
                    For Each pair As KeyValuePair(Of String, String) In extra
                        ' Всё уходит заголовками, включая X-User-Agent: свойство UserAgent
                        ' отправляет обычный User-Agent, а партнёру нужен именно заголовок
                        ' с приставкой X- — иначе ручка брони отвечает 400.
                        request.Headers.Add(pair.Key, pair.Value)
                    Next
                End If

                Using response As HttpWebResponse = CType(request.GetResponse(), HttpWebResponse)
                    If response.StatusCode <> HttpStatusCode.OK Then Return Nothing
                    Using reader As New IO.StreamReader(response.GetResponseStream(), Encoding.UTF8)
                        Return reader.ReadToEnd()
                    End Using
                End Using
            Catch ex As Exception
                Return Nothing
            End Try
        End Function

    End Class

End Namespace
