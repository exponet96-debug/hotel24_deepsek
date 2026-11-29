<%@ WebHandler Language="VB" Class="MapMoveHandler" %>

Imports System
Imports System.Collections.Generic
Imports System.Configuration
Imports System.Globalization
Imports System.IO
Imports System.Linq
Imports System.Text
Imports System.Web
Imports System.Web.Script.Serialization
Imports HotelsApp

''' <summary>
''' Дозагрузка отелей на карте при зуме/перемещении/смене фильтров (map-fullscreen-claude.js,
''' fetchHotelsForBounds) — два источника данных, по полю data_source в запросе:
'''
''' data_source="bigdata" (Landing.aspx, см. MapTempJson) — свой локальный поиск по bigdata.dbo.Hotels
''' в пределах bbox карты (см. HotelsDb.SearchHotelsInBounds), тот же источник, что и у основной
''' выдачи лендинга: без живого HTTP-вызова к Яндексу, звёзды/тип/удобства/цена — настоящий SQL-
''' фильтр, а не постфильтрация уже загруженных маркеров.
'''
''' data_source отсутствует/"yandex" (Search_yandex.aspx, см. MapTempScript в Search_yandex.aspx.vb) —
''' прежнее поведение: свой прокси к hotels/search Партнёрского API Яндекс Путешествий, без выхода
''' в браузере на сторонний домен (тот же приём, что и в CitySuggest.ashx/StreetSuggest.ashx: OAuth-
''' токен остаётся только на сервере). geo_id обычно уже резолвлен вызывающей страницей (geo_id
''' активного живого поиска); при отсутствии geo_id резолвится здесь же по city_name
''' (ResolveGeoIdCached, часовой кэш) — только когда карту реально открыли и подвинули. Без geo_id
''' и без city_name (или если резолв не удался) — пустой список.
'''
''' Запрос:  POST MapMove.ashx, тело — JSON {data_source?, sw_lat, sw_lng, ne_lat, ne_lng,
'''          accomm_type?, price_min?, price_max?, flags?, stars?,
'''          (только для data_source="yandex"/по умолчанию:) geo_id?, city_name?, checkin, checkout, adults}
''' Ответ:   {"geo":[{"stars","type_hotel","lat","lng","hotel_id","price","curr","dest_","guest_review","city","images_","images_all","name_","url_"}, ...]}
''' (та же форма для обоих источников, так формат совместим с уже написанным
''' map-fullscreen-claude.js без изменений на стороне разбора ответа).
'''
''' accomm_type/price_min/price_max/flags/stars — фильтры карты (map-fullscreen-claude.js).
''' Для data_source="bigdata" flags/accomm_type — ключи/значения из словаря bigdata (HotelsDb.
''' AmenityLabels, реальные названия типов через fn_GetAccommodationTypeRu — см. MapTempJson/
''' BigDataAccommTypeOptionsJson), а не словаря Яндекса. price_min/price_max — цена за ВЕСЬ период
''' (как и h.Price/BigDataHotel.Price), а не за ночь — умножение на число ночей делает клиент перед
''' отправкой (см. buildFilterRequestParams в map-fullscreen-claude.js). stars — список значений
''' звёздности (те же, что в чекбоксах сайдбара страницы) — карта своей кнопки для этого фильтра не
''' показывает, значения только унаследованы из активных фильтров страницы (см. resetFilterUI/
''' readPageFilterState в map-fullscreen-claude.js), чтобы дозагружаемые панорамированием отели не
''' выпадали из контекста уже отфильтрованной выдачи.
''' </summary>
Public Class MapMoveHandler
    Implements IHttpHandler

    Public Sub ProcessRequest(context As HttpContext) Implements IHttpHandler.ProcessRequest
        context.Response.ContentType = "application/json; charset=utf-8"
        ' New UTF8Encoding(False), а не статический Encoding.UTF8 — тот пишет BOM в начало
        ' ответа, из-за которого JS-парсинг JSON (fetch/JSON.parse) может падать с ошибкой,
        ' хотя ответ выглядит нормальным (см. подробности в Districts.ashx). Encoding.UTF8
        ' для чтения тела запроса ниже (StreamReader) — другой случай, BOM там не проблема.
        context.Response.ContentEncoding = New UTF8Encoding(False)

        Dim requestBody As String
        Using reader As New StreamReader(context.Request.InputStream, Encoding.UTF8)
            requestBody = reader.ReadToEnd()
        End Using

        Dim serializer As New JavaScriptSerializer()
        Dim req As Dictionary(Of String, Object) = Nothing
        Try
            req = serializer.Deserialize(Of Dictionary(Of String, Object))(requestBody)
        Catch
            req = Nothing
        End Try

        If req Is Nothing Then
            context.Response.Write("{""geo"":[]}")
            Return
        End If

        ' "ostrovok" — тот же локальный путь, но источник bigdata.dbo.PartnerFeed: лендинги
        ' стран, которые ведём через Островок (см. HotelsDb.UsesOstrovokFeed и MapTempJson в
        ' Landing.aspx.vb). Отдельное значение, а не признак внутри "bigdata": иначе пришлось
        ' бы догадываться о стране по одному bbox.
        Dim dataSource As String = DictString(req, "data_source")
        If dataSource = "bigdata" OrElse dataSource = "ostrovok" Then
            ProcessBigDataRequest(context, req, useOstrovokFeed:=(dataSource = "ostrovok"))
            Return
        End If

        Dim oauthToken As String = ConfigurationManager.AppSettings("YandexTravelOAuthToken")
        If String.IsNullOrEmpty(oauthToken) Then
            context.Response.Write("{""geo"":[]}")
            Return
        End If
        oauthToken = New String(oauthToken.Where(Function(c) Not Char.IsControl(c)).ToArray()).Trim()
        Dim affiliateClid As String = ConfigurationManager.AppSettings("YandexTravelAffiliateClid")

        Dim geoId As Integer = DictInt(req, "geo_id")
        If geoId <= 0 Then
            ' Лендинг не резолвит geo_id заранее (см. summary выше) — резолвим здесь по названию
            ' города, с тем же часовым кэшем (ResolveGeoIdCached), что использует и сам лендинг.
            Dim cityName As String = DictString(req, "city_name")
            If Not String.IsNullOrEmpty(cityName) Then
                Dim resolvedGeoId As Integer? = YandexTravelClient.ResolveGeoIdCached(cityName, oauthToken, affiliateClid)
                If resolvedGeoId.HasValue Then
                    geoId = resolvedGeoId.Value
                End If
            End If
        End If
        If geoId <= 0 Then
            context.Response.Write("{""geo"":[]}")
            Return
        End If

        Dim swLat As Double = DictDouble(req, "sw_lat")
        Dim swLng As Double = DictDouble(req, "sw_lng")
        Dim neLat As Double = DictDouble(req, "ne_lat")
        Dim neLng As Double = DictDouble(req, "ne_lng")
        If swLat = 0 AndAlso swLng = 0 AndAlso neLat = 0 AndAlso neLng = 0 Then
            context.Response.Write("{""geo"":[]}")
            Return
        End If

        Dim checkIn As String = DictString(req, "checkin")
        Dim checkOut As String = DictString(req, "checkout")
        If String.IsNullOrEmpty(checkIn) Then checkIn = DateTime.Today.ToString("yyyy-MM-dd")
        If String.IsNullOrEmpty(checkOut) Then checkOut = DateTime.Today.AddDays(1).ToString("yyyy-MM-dd")

        Dim adults As Integer = DictInt(req, "adults")

        ' Страница присылает своё число гостей (window.temp.adults). Не прислала — один
        ' взрослый, как в карточках выдачи и в партнёрской ссылке (Landing.StayAdults):
        ' метки на карте и выдача должны показывать цену за одно и то же.
        If adults < 1 Then adults = 1

        ' Фильтры карты (см. пометку у класса выше) — необязательные, пустые/нулевые значения
        ' просто не передаются в SearchHotels (Nothing/пустой список там уже означает "без фильтра").
        Dim accommTypeKey As String = DictString(req, "accomm_type")
        Dim accommTypes As List(Of String) = Nothing
        If Not String.IsNullOrEmpty(accommTypeKey) Then
            accommTypes = New List(Of String) From {accommTypeKey}
        End If

        Dim flagKeys As List(Of String) = DictStringList(req, "flags")
        If flagKeys.Count = 0 Then flagKeys = Nothing

        Dim starsList As List(Of String) = DictStringList(req, "stars")
        If starsList.Count = 0 Then starsList = Nothing

        Dim priceMin As Double? = Nothing
        Dim priceMinValue As Double = DictDouble(req, "price_min")
        If priceMinValue > 0 Then priceMin = priceMinValue

        Dim priceMax As Double? = Nothing
        Dim priceMaxValue As Double = DictDouble(req, "price_max")
        If priceMaxValue > 0 Then priceMax = priceMaxValue

        Dim client As New YandexTravelClient(oauthToken, affiliateClid)

        Dim hotels As List(Of YandexHotel) = client.SearchHotels(
            geoId, checkIn, checkOut, adults,
            Math.Min(swLat, neLat), Math.Min(swLng, neLng),
            Math.Max(swLat, neLat), Math.Max(swLng, neLng),
            maxHotels:=40, maxPages:=2,
            accommTypes:=accommTypes, flags:=flagKeys, starsList:=starsList, minPrice:=priceMin, maxPrice:=priceMax)

        Dim centerLat As Double = (swLat + neLat) / 2.0
        Dim centerLng As Double = (swLng + neLng) / 2.0

        ' Метки должны вести туда же, куда карточки выдачи: в городах из
        ' HotelsDb.UsesOwnHotelPage — на нашу страницу гостиницы. Признак присылает
        ' страница (own_hotel_page).
        '
        ' Проверки «есть ли гостиница в bigdata» здесь больше нет, как и у карточек: наша
        ' страница собирается и из самого API, когда записи в bigdata нет (см.
        ' BuildHotelFromYandexDetails в HotelPage.aspx.vb). Заодно это убрало запрос к базе
        ' на каждое движение карты.
        '
        ' Признак от страницы перепроверяем своим выключателем: страницы лежат в серверном
        ' кэше до получаса, и сразу после выкладки они ещё присылают старое. Выключатель
        ' здесь общий на все разделы (OwnHotelPageLinksAnywhereOn): какой раздел прислал
        ' запрос, ручка не знает, а у лендингов ресторанов своё исключение — спроси она
        ' OwnHotelPageLinksOn, метки уводили бы к партнёру с карточек, ведущих к нам.
        Dim ownHotelPage As Boolean = HotelsDb.OwnHotelPageLinksAnywhereOn() AndAlso
                                      DictInt(req, "own_hotel_page") = 1

        context.Response.Write(BuildGeoJson(hotels, centerLat, centerLng, ownHotelPage, Nothing,
                                            ParseDate(checkIn), ParseDate(checkOut), adults))
    End Sub

    ''' <summary>
    ''' data_source="bigdata" — см. пометку у класса. Bbox обязателен (в отличие от живого пути,
    ''' здесь нет ни geo_id, ни city_name — просто пустой список без ошибки, если bbox нулевой).
    ''' </summary>
    Private Sub ProcessBigDataRequest(context As HttpContext, req As Dictionary(Of String, Object),
                                      Optional useOstrovokFeed As Boolean = False)
        Dim swLat As Double = DictDouble(req, "sw_lat")
        Dim swLng As Double = DictDouble(req, "sw_lng")
        Dim neLat As Double = DictDouble(req, "ne_lat")
        Dim neLng As Double = DictDouble(req, "ne_lng")
        If swLat = 0 AndAlso swLng = 0 AndAlso neLat = 0 AndAlso neLng = 0 Then
            context.Response.Write("{""geo"":[]}")
            Return
        End If

        ' Фильтры карты (см. пометку у класса выше) — необязательные, пустые/нулевые значения
        ' просто не передаются в SearchHotelsInBounds (Nothing там уже означает "без фильтра").
        Dim starsList As List(Of String) = DictStringList(req, "stars")
        Dim starsCsv As String = If(starsList.Count > 0, String.Join(",", starsList), Nothing)

        ' Фильтр типа приходит по-разному: с лендинга — русской подписью, со страницы живого
        ' поиска — ключом accomm_type (её карточки работают в ключах). Запрос к фиду сравнивает
        ' с подписью, поэтому приводим к ней — см. HotelsDb.AccommTypeLabelFor.
        Dim accommTypeLabel As String = HotelsDb.AccommTypeLabelFor(DictString(req, "accomm_type"))
        Dim typesCsv As String = If(Not String.IsNullOrEmpty(accommTypeLabel), accommTypeLabel, Nothing)

        Dim flagKeys As List(Of String) = DictStringList(req, "flags")
        Dim amenitiesCsv As String = If(flagKeys.Count > 0, String.Join(",", flagKeys), Nothing)

        Dim priceMin As Double? = Nothing
        Dim priceMinValue As Double = DictDouble(req, "price_min")
        If priceMinValue > 0 Then priceMin = priceMinValue

        Dim priceMax As Double? = Nothing
        Dim priceMaxValue As Double = DictDouble(req, "price_max")
        If priceMaxValue > 0 Then priceMax = priceMaxValue

        ' Источник тот же, что у основной выдачи этого лендинга — иначе при панорамировании
        ' карта подмешивала бы к белорусским гостиницам записи из bigdata.dbo.Hotels, то есть
        ' из другого фида и с другими ссылками.
        ' Код страны фида приходит со страницы (temp.countryCode). Без него запрос к фиду
        ' просматривал бы его целиком — он по всем странам, — хотя bbox заведомо внутри одной.
        ' Пусто — фильтра нет, как было раньше.
        Dim countryCode As String = DictString(req, "country_code")

        ' Валюта страницы (temp.currency) — для ссылки на партнёра в балуне: она ведёт туда
        ' же, куда карточки выдачи, и валюта там должна совпадать. Цены на метках не
        ' пересчитываются: они отбираются сразу в родной валюте страны (feed_currency ниже).
        Dim currencyCode As String = DictString(req, "currency")

        ' Апартаменты — только по явно выбранному типу. Правило лендинга, не общее: страница
        ' живого поиска апартаменты показывает наравне с остальными, и её карта не должна их
        ' скрывать. Поэтому флаг приходит со страницы (temp.hideApartments), а не выводится
        ' из источника данных — по фиду Островка работают обе страницы.
        Dim hideApartments As Boolean = (DictInt(req, "hide_apartments") = 1)

        ' Родная валюта страны фида. Метки показывают цены только в ней — то же правило, что
        ' у выдачи лендинга: пересчёт чужих валют оттуда убран, и карта не должна возвращать
        ' на страницу то, чего в выдаче нет. Пусто (страница живого поиска) — без фильтра.
        Dim feedCurrency As String = DictString(req, "feed_currency")

        Dim hotels As List(Of BigDataHotel)
        If useOstrovokFeed Then
            hotels = HotelsDb.SearchOstrovokHotelsInBounds(
                swLat, swLng, neLat, neLng, starsCsv, typesCsv, amenitiesCsv, priceMin, priceMax,
                maxResults:=60, countryCode:=countryCode, currencyCode:=currencyCode,
                hideApartments:=hideApartments, feedCurrencyFilter:=feedCurrency)
        Else
            hotels = HotelsDb.SearchHotelsInBounds(
                swLat, swLng, neLat, neLng, starsCsv, typesCsv, amenitiesCsv, priceMin, priceMax,
                maxResults:=60, hideApartments:=hideApartments)
        End If

        Dim centerLat As Double = (swLat + neLat) / 2.0
        Dim centerLng As Double = (swLng + neLng) / 2.0

        ' Тот же признак, что и у живой ветки. Проверять bigdata не нужно: гостиницы и так
        ' оттуда. Суток у лендинга нет вовсе — адрес уходит без них, как и у карточек.
        ' Фид Островка исключён: там свои идентификаторы, нашей страницы по ним нет.
        Dim ownHotelPage As Boolean = HotelsDb.OwnHotelPageLinksAnywhereOn() AndAlso
                                      (Not useOstrovokFeed) AndAlso DictInt(req, "own_hotel_page") = 1

        context.Response.Write(BuildGeoJsonFromBigData(hotels, centerLat, centerLng, ownHotelPage))
    End Sub

    ''' <summary>
    ''' Адрес карточки для метки: наша страница гостиницы или ссылка партнёра.
    '''
    ''' Метки, догруженные перемещением карты, обязаны вести туда же, куда ведут карточки
    ''' выдачи. Иначе в городах из HotelsDb.UsesOwnHotelPage одна и та же гостиница
    ''' открывалась бы по-разному, смотря подвинул человек карту или нет.
    '''
    ''' Решает город страница — она присылает own_hotel_page (см. MapTempJson в
    ''' Landing.aspx.vb и MapTempScript в Search_yandex.aspx.vb). Сервер проверяет второе
    ''' условие: гостиница должна быть в bigdata, иначе наша страница её не покажет. Для
    ''' живой выдачи это отдельная проверка (localIds), для локальной — самоочевидно.
    '''
    ''' Сутки уезжают в адрес с подписью: без неё страница их не примет. Собирает адрес
    ''' HotelsFormat.OwnHotelPageUrl — тот же, которым пользуются карточки выдачи.
    ''' </summary>
    Private Shared Function CardUrl(hotelId As String, partnerUrl As String, ownHotelPage As Boolean,
                                    localIds As HashSet(Of String),
                                    checkIn As Date?, checkOut As Date?, adults As Integer) As String
        If ownHotelPage AndAlso Not String.IsNullOrEmpty(hotelId) Then
            If localIds Is Nothing OrElse localIds.Contains(hotelId) Then
                Dim query As String = ""

                If checkIn.HasValue AndAlso checkOut.HasValue Then
                    query = HotelsFormat.OwnHotelPageStayQuery(hotelId, checkIn.Value, checkOut.Value, adults)
                End If

                Return HotelsFormat.OwnHotelPageUrl(hotelId, query)
            End If
        End If

        Return partnerUrl
    End Function

    ''' <summary>Дата из строки запроса, Nothing — её нет или она негодная.</summary>
    Private Shared Function ParseDate(value As String) As Date?
        Dim parsed As Date

        If Date.TryParseExact(If(value, ""), "yyyy-MM-dd", CultureInfo.InvariantCulture,
                              DateTimeStyles.None, parsed) Then
            Return parsed
        End If

        Return Nothing
    End Function

    Private Function BuildGeoJsonFromBigData(hotels As List(Of BigDataHotel), centerLat As Double, centerLng As Double,
                                             ownHotelPage As Boolean) As String
        Dim inv As CultureInfo = CultureInfo.InvariantCulture
        Dim sb As New StringBuilder()
        sb.Append("{""geo"":[")

        Dim isFirst As Boolean = True
        For Each h As BigDataHotel In hotels
            If Not h.Price.HasValue Then
                Continue For ' на карте нет смысла показывать маркер без цены (то же правило, что и в самом скрипте)
            End If

            If Not isFirst Then sb.Append(",")
            isFirst = False

            Dim distanceKm As Double = HotelsDb.HaversineDistanceKm(centerLat, centerLng, h.Latitude, h.Longitude)

            sb.Append("{")
            sb.Append("""stars"":").Append(h.Stars.ToString(inv)).Append(",")
            sb.Append("""type_hotel"":""").Append(JsonEscape(h.TypeHotel)).Append(""",")
            sb.Append("""lat"":").Append(h.Latitude.ToString(inv)).Append(",")
            sb.Append("""lng"":").Append(h.Longitude.ToString(inv)).Append(",")
            sb.Append("""hotel_id"":""").Append(JsonEscape(h.HotelId)).Append(""",")
            sb.Append("""price"":").Append(CDbl(h.Price.Value).ToString(inv)).Append(",")
            sb.Append("""curr"":""").Append(JsonEscape(h.Currency)).Append(""",")
            sb.Append("""dest_"":""").Append(JsonEscape(FormatWalkingDest(distanceKm))).Append(""",")
            sb.Append("""guest_review"":""").Append(JsonEscape(If(h.Rating.HasValue, h.Rating.Value.ToString("0.0", inv), ""))).Append(""",")
            ' city — не заполняем: geoItemToHotel в map-fullscreen-claude.js это поле не читает
            ' (используется только в живом hotels/search ответе, для DOM/Метрики).
            sb.Append("""city"":""").Append(JsonEscape("")).Append(""",")
            sb.Append("""images_"":""").Append(JsonEscape(h.ImageUrl)).Append(""",")
            sb.Append("""images_all"":").Append(BuildImagesJson(h.ImageUrls, h.ImageUrl)).Append(",")
            sb.Append("""name_"":""").Append(JsonEscape(h.Name)).Append(""",")
            ' Ссылка метки достраивается тем же EnrichBigDataHotelUrl, что и карточки выдачи:
            ' в bigdata лежит голый адрес страницы отеля — без партнёрской метки, без дат и без
            ' гостей. Без этого вызова метка, появившаяся после сдвига карты, уводила бы к
            ' партнёру без нашей атрибуции и на его даты по умолчанию, тогда как карточка того
            ' же отеля на той же странице уводит с меткой, на сутки и на одного взрослого.
            ' Чужие адреса (фид Островка) функция отдаёт как есть — она сверяет узел.
            sb.Append("""url_"":""").Append(JsonEscape(CardUrl(h.HotelId,
                                                               HotelsFormat.EnrichBigDataHotelUrl(h.HotelUrl, ""),
                                                               ownHotelPage,
                                                               Nothing, Nothing, Nothing, 0))).Append("""")
            sb.Append("}")
        Next

        sb.Append("]}")
        Return sb.ToString()
    End Function

    Private Function BuildGeoJson(hotels As List(Of YandexHotel), centerLat As Double, centerLng As Double,
                                  ownHotelPage As Boolean, localIds As HashSet(Of String),
                                  checkIn As Date?, checkOut As Date?, adults As Integer) As String
        Dim inv As CultureInfo = CultureInfo.InvariantCulture
        Dim sb As New StringBuilder()
        sb.Append("{""geo"":[")

        Dim isFirst As Boolean = True
        For Each h As YandexHotel In hotels
            If Not h.Price.HasValue Then
                Continue For ' на карте нет смысла показывать маркер без цены (то же правило, что и в самом скрипте)
            End If

            If Not isFirst Then sb.Append(",")
            isFirst = False

            Dim distanceKm As Double = HotelsDb.HaversineDistanceKm(centerLat, centerLng, h.Latitude, h.Longitude)

            sb.Append("{")
            sb.Append("""stars"":").Append(h.Stars.ToString(inv)).Append(",")
            sb.Append("""type_hotel"":""").Append(JsonEscape(h.AccommType)).Append(""",")
            sb.Append("""lat"":").Append(h.Latitude.ToString(inv)).Append(",")
            sb.Append("""lng"":").Append(h.Longitude.ToString(inv)).Append(",")
            sb.Append("""hotel_id"":""").Append(JsonEscape(h.HotelId)).Append(""",")
            sb.Append("""price"":").Append(CDbl(h.Price.Value).ToString(inv)).Append(",")
            sb.Append("""curr"":""").Append(JsonEscape(h.Currency)).Append(""",")
            sb.Append("""dest_"":""").Append(JsonEscape(FormatWalkingDest(distanceKm))).Append(""",")
            sb.Append("""guest_review"":""").Append(JsonEscape(If(h.Rating.HasValue, h.Rating.Value.ToString("0.0", inv), ""))).Append(""",")
            sb.Append("""city"":""").Append(JsonEscape(h.CityName)).Append(""",")
            sb.Append("""images_"":""").Append(JsonEscape(h.ImageUrl)).Append(""",")
            sb.Append("""images_all"":").Append(BuildImagesJson(h.ImageUrls, h.ImageUrl)).Append(",")
            sb.Append("""name_"":""").Append(JsonEscape(h.Name)).Append(""",")
            sb.Append("""url_"":""").Append(JsonEscape(CardUrl(h.HotelId, h.LandingUrl, ownHotelPage,
                                                               localIds, checkIn, checkOut, adults))).Append("""")
            sb.Append("}")
        Next

        sb.Append("]}")
        Return sb.ToString()
    End Function

    ''' <summary>
    ''' Фото отеля массивом — для галереи в балуне карты (map-fullscreen-claude.js). Все фото
    ''' уже приехали вместе с отелем (YandexHotel.ImageUrls / BigDataHotel.ImageUrls — до 8
    ''' штук, их отдаёт тот же запрос), поэтому отдать их здесь ничего не стоит. Если списка
    ''' нет, отдаём [первое фото] — клиенту тогда не нужно разбирать два случая.
    ''' </summary>
    Private Function BuildImagesJson(urls As List(Of String), singleUrl As String) As String
        Dim list As New List(Of String)
        If urls IsNot Nothing Then
            For Each url As String In urls
                If Not String.IsNullOrEmpty(url) Then list.Add(url)
            Next
        End If
        If list.Count = 0 AndAlso Not String.IsNullOrEmpty(singleUrl) Then list.Add(singleUrl)

        Dim sb As New StringBuilder()
        sb.Append("[")
        For i As Integer = 0 To list.Count - 1
            If i > 0 Then sb.Append(",")
            sb.Append("""").Append(JsonEscape(list(i))).Append("""")
        Next
        sb.Append("]")
        Return sb.ToString()
    End Function

    ''' <summary>"N минут пешком" / "N.N км" — тот же формат, что в реальном ответе старого
    ''' map_move.aspx (без "до <место>": в баллуне карты место и так видно на самой карте).</summary>
    Private Function FormatWalkingDest(km As Double) As String
        If km < 2 Then
            Const walkingSpeedKmPerHour As Double = 3.5
            Dim minutes As Integer = CInt(Math.Round((km / walkingSpeedKmPerHour) * 60.0))
            If minutes < 1 Then minutes = 1
            Return HotelsFormat.FormatMinutesWord(minutes) & " пешком"
        End If
        Return HotelsFormat.FormatDistance(km)
    End Function

    Private Function DictString(dict As Dictionary(Of String, Object), key As String) As String
        Dim v As Object = Nothing
        If dict IsNot Nothing AndAlso dict.TryGetValue(key, v) AndAlso v IsNot Nothing Then
            Return Convert.ToString(v, CultureInfo.InvariantCulture)
        End If
        Return ""
    End Function

    ''' <summary>Массив строк из тела запроса (JavaScriptSerializer десериализует JSON-массив в
    ''' ArrayList) — для "flags" (выбранные удобства-фильтры карты).</summary>
    Private Function DictStringList(dict As Dictionary(Of String, Object), key As String) As List(Of String)
        Dim result As New List(Of String)()
        Dim v As Object = Nothing
        If dict IsNot Nothing AndAlso dict.TryGetValue(key, v) AndAlso v IsNot Nothing Then
            Dim items As System.Collections.ArrayList = TryCast(v, System.Collections.ArrayList)
            If items IsNot Nothing Then
                For Each item In items
                    Dim s As String = Convert.ToString(item, CultureInfo.InvariantCulture)
                    If Not String.IsNullOrEmpty(s) Then result.Add(s)
                Next
            End If
        End If
        Return result
    End Function

    Private Function DictInt(dict As Dictionary(Of String, Object), key As String) As Integer
        Dim result As Integer
        Integer.TryParse(DictString(dict, key), NumberStyles.Integer, CultureInfo.InvariantCulture, result)
        Return result
    End Function

    Private Function DictDouble(dict As Dictionary(Of String, Object), key As String) As Double
        Dim result As Double
        Double.TryParse(DictString(dict, key), NumberStyles.Float, CultureInfo.InvariantCulture, result)
        Return result
    End Function

    Private Function JsonEscape(value As String) As String
        If value Is Nothing Then Return ""
        Return value.Replace("\", "\\").Replace("""", "\""").Replace(vbCr, "").Replace(vbLf, " ")
    End Function

    Public ReadOnly Property IsReusable() As Boolean Implements IHttpHandler.IsReusable
        Get
            Return True
        End Get
    End Property
End Class
