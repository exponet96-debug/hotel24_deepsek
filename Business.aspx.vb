Imports System
Imports System.Collections.Generic
Imports System.Configuration
Imports System.Globalization
Imports System.Web.Script.Serialization
Imports HotelsApp

''' <summary>
''' Гид по деловым площадкам города — страница /{city2}/{city_id}/business (см. web.config,
''' правило Rewrites_business).
'''
''' Город берётся из адреса (s_city) и резолвится по справочнику: название, падежи и слаг
''' приходят ИЗ БАЗЫ, а не из строки запроса. Города с таким номером нет — уходим на
''' главную, как это делают каталоги.
'''
    ''' 01.01.2027: страница переделана в настоящий хаб деловых площадок (вариант А).
    ''' Никакой статьи модели и общего списка отелей: только справочник канонических
    ''' площадок с координатами и POI-страницами. У каждой площадки собственная карточка:
    ''' до пяти ближайших отелей с актуальной ценой в радиусе 2 км от ЕЁ координат,
    ''' расстояние и ссылка на её лендинг. Всё собирается сервером сразу — поэтому
    ''' страница всегда index, follow, без скелетонов и фоновой генерации.
'''
''' AutoEventWireup="false" в директиве страницы не случайно: обработчик навешен через
''' Handles Me.Load, и при включённом AutoEventWireup он отработал бы дважды — вместе с
''' ним дважды сходили бы в базу все запросы страницы.
''' </summary>
Public Class BusinessPage
    Inherits System.Web.UI.Page

    ''' <summary>
    ''' Радиус поиска по умолчанию, км — городской, как у лендинга города (MaxRadiusKm в
    ''' Landing.aspx.vb): точка отсчёта здесь центр города, а не конкретный адрес.
    ''' </summary>
    Private Const CitySearchRadiusKm As String = "20"

    Protected ResolvedCityId As Integer = 0
    Protected ResolvedCityName As String = ""
    Protected ResolvedCityNamePred As String = ""
    Protected ResolvedCityUrl As String = ""

    ''' <summary>Регион города (parts.part) и номер города — центра этого региона
    ''' (parts.obl_center). Нужны, чтобы разводить одноимённые города: без региона у
    ''' пятнадцати Александровок заголовок, h1 и описание совпадают слово в слово.</summary>
    Protected ResolvedPartName As String = ""
    Protected ResolvedPartOblCenterCityId As Integer = 0

    ''' <summary>Район города (part_area.part_area) — вторая половина той же развязки:
    ''' одноимённые сёла встречаются и внутри одного региона.</summary>
    Protected ResolvedPartAreaName As String = ""

    ''' <summary>Страна и центр города — для карты: window.temp собирается теми же кусками,
    ''' что на каталогах (HotelsFormat.CityMapTempJson).</summary>
    Protected ResolvedCountryId As Integer = 0
    Protected ResolvedCityLat As Double = 0
    Protected ResolvedCityLng As Double = 0

    ''' <summary>Деловые площадки города из справочника — те же, что в каталоге
    ''' экспоцентров. По ним строится список под текстом и разметка для машин.</summary>
    Protected CityVenues As New List(Of HotelsDb.ExpoCenterListItem)

    ''' <summary>Разделы каталога этого города — только непустые. По ним собирается блок
    ''' «где остановиться»: ссылка на каталог метро в городе без метро вела бы в пустоту
    ''' (справочник один общий, см. HotelsDb.GetAvailableCatalogsForCity).</summary>
    Protected CityCatalogLinks As New List(Of HotelsDb.CityCatalogLink)

    Protected Sub Page_Load(sender As Object, e As EventArgs) Handles Me.Load
        Dim cityIdRaw As String = Q("s_city")
        Dim cityId As Integer

        If String.IsNullOrEmpty(cityIdRaw) OrElse Not Integer.TryParse(cityIdRaw, cityId) OrElse cityId <= 0 Then
            Response.RedirectPermanent("/", True)
            Return
        End If

        Dim coords As GeoPoint = Nothing

        Try
            coords = HotelsDb.GetCityCenter(cityId)
        Catch ex As Exception
            coords = Nothing
        End Try

        If coords Is Nothing Then
            Response.RedirectPermanent("/", True)
            Return
        End If

        ResolvedCityId = coords.CityId
        ResolvedCityName = coords.CityName
        ResolvedCityNamePred = coords.CityNamePrepositional
        ResolvedCityUrl = coords.CityUrlSlug
        ResolvedPartName = coords.PartName
        ResolvedPartOblCenterCityId = coords.PartOblCenterCityId

        ' Район города — отдельный запрос, но он кэшируется в HotelsDb (и пустой ответ
        ' тоже), поэтому на каждую загрузку в базу не ходит.
        Try
            ResolvedPartAreaName = HotelsDb.GetPartAreaNameForCity(ResolvedCityId)
        Catch ex As Exception
            ResolvedPartAreaName = ""
        End Try
        ResolvedCountryId = coords.CountryId
        ResolvedCityLat = coords.Latitude
        ResolvedCityLng = coords.Longitude

        ' Канонический адрес — та же проверка, что в каталогах города (Zoo.aspx.vb и
        ' соседние): слаг в адресе не тот, что в справочнике, — уводим на правильный, иначе
        ' у одной страницы было бы столько адресов, сколько слов можно написать до номера.
        Dim urlCity2 As String = Q("city2")

        If Not String.IsNullOrEmpty(urlCity2) AndAlso
           Not String.Equals(urlCity2, HotelsFormat.UrlSlug(ResolvedCityUrl), StringComparison.Ordinal) Then
            Response.RedirectPermanent(CanonicalPath(), True)
            Return
        End If

        ' Соседний гид этого же города — ссылка на него появится, только если текст у
        ' него уже есть (см. BusinessGuideReady/WeekendGuideReady).
        Try
            WeekendGuideReady = WeekendGuide.HasStored(ResolvedCityId)
        Catch ex As Exception
            WeekendGuideReady = False
        End Try

        Try
            HostelsGuideReady = HostelsGuide.HasStored(ResolvedCityId)
        Catch ex As Exception
            HostelsGuideReady = False
        End Try

        Try
            CityCatalogLinks = HotelsDb.GetAvailableCatalogsForCity(ResolvedCityId, ResolvedCityUrl)
        Catch ex As Exception
            CityCatalogLinks = New List(Of HotelsDb.CityCatalogLink)()
        End Try

        ' 01.01.2027: хаб деловых площадок строится не из текста модели, а из справочника.
        ' Только канонические площадки с настоящими координатами; у каждой — свои ближайшие
        ' отели с ценой в радиусе 2 км (см. HotelsDb.GetBusinessVenuesForCity).
        Try
            CityVenues = HotelsDb.GetBusinessVenuesForCity(ResolvedCityId)
        Catch ex As Exception
            CityVenues = New List(Of HotelsDb.ExpoCenterListItem)()
        End Try

        ' Форма поиска гостиниц наверху: город и его центр уже резолвлены, поэтому поиск
        ' уходит на /online сразу по этому городу — без координат первая же отправка ушла
        ' бы с одним названием (тот же приём, что на каталогах).
        SearchFormControl.DefaultCityName = ResolvedCityName
        SearchFormControl.DefaultDestinationText = "центр " & ResolvedCityName
        SearchFormControl.DefaultLat = coords.Latitude.ToString(CultureInfo.InvariantCulture)
        SearchFormControl.DefaultLng = coords.Longitude.ToString(CultureInfo.InvariantCulture)
        SearchFormControl.DefaultRadius = CitySearchRadiusKm
    End Sub


    ''' <summary>
    ''' Есть ли у этого города готовый гид «Чем заняться в выходные». Если есть — внизу
    ''' стоит ссылка на него (взаимная: там такая же ведёт сюда).
    '''
    ''' Спрашивается коротким HasStored, а не чтением статьи: страницам друг от друга нужен
    ''' ответ «да или нет», а не чужой текст.
    '''
    ''' Ссылку ставим ТОЛЬКО когда текст есть. Вести человека и робота на пустую заглушку
    ''' незачем: она и сама отдаёт noindex, пока её не написали.
    ''' </summary>
    Protected WeekendGuideReady As Boolean = False

    ''' <summary>Адрес гида «Чем заняться в выходные» этого города.</summary>
    Protected Function WeekendPath() As String
        Return CityPath() & "/weekend"
    End Function

    ''' <summary>
    ''' Есть ли у этого города готовый гид «Хостелы в городе».
    '''
    ''' Спрашивается коротким HasStored: страницам друг от друга нужен ответ «да или нет»,
    ''' а не чужой текст. Ссылка ставится, только когда текст есть.
    ''' </summary>
    Protected HostelsGuideReady As Boolean = False

    ''' <summary>Адрес соседнего гида этого города.</summary>
    Protected Function HostelsPath() As String
        Return CityPath() & "/hostels"
    End Function

    ''' <summary>Канонический путь страницы: /{city2}/{city_id}/business.</summary>
    Protected Function CanonicalPath() As String
        Return "/" & HotelsFormat.UrlSlug(ResolvedCityUrl) & "/" &
               ResolvedCityId.ToString(CultureInfo.InvariantCulture) & "/business"
    End Function

    ''' <summary>Адрес лендинга города — им кончается страница («где остановиться»).</summary>
    Protected Function CityPath() As String
        Return "/" & HotelsFormat.UrlSlug(ResolvedCityUrl) & "/" &
               ResolvedCityId.ToString(CultureInfo.InvariantCulture)
    End Function

    ''' <summary>Адрес раздела каталога этого города или пустая строка, если раздела у
    ''' города нет вовсе. Пустую ссылку разметка просто не выводит.</summary>
    Protected Function CatalogPath(typeKey As String) As String
        If CityCatalogLinks Is Nothing Then
            Return ""
        End If

        For Each link As HotelsDb.CityCatalogLink In CityCatalogLinks
            If link IsNot Nothing AndAlso String.Equals(link.TypeKey, typeKey, StringComparison.Ordinal) Then
                Return link.Href
            End If
        Next

        Return ""
    End Function

    ''' <summary>
    ''' Город в предложном падеже с предлогом — «в Москве». city_pred в справочнике
    ''' хранится уже с предлогом, так его читают и лендинг, и каталоги. Не заполнен —
    ''' остаётся громоздкое «в городе Сочи»: это хуже на вид, но верно всегда.
    ''' </summary>
    Protected Function CityInPrepositional() As String
        If Not String.IsNullOrEmpty(ResolvedCityNamePred) Then
            Return ResolvedCityNamePred
        End If

        If Not String.IsNullOrEmpty(ResolvedCityName) Then
            Return "в городе " & ResolvedCityName
        End If

        Return ""
    End Function

    ''' <summary>
    ''' ", {район}" — если он известен для города (part_area.part_area), иначе "".
    ''' Та же приставка, что у каталогов города (Restaurants.aspx.vb и соседние).
    ''' </summary>
    Protected Function AreaSuffix() As String
        If String.IsNullOrEmpty(ResolvedPartAreaName) Then
            Return ""
        End If

        Return ", " & ResolvedPartAreaName
    End Function

    ''' <summary>
    ''' ", {регион}" — "Республика Башкортостан". Пустая строка, если дописывать не нужно.
    '''
    ''' Дописывается только тем городам, про которые ТОЧНО известно, что они не областные
    ''' центры: parts.obl_center хранит номер города — центра региона, и условие здесь —
    ''' центр у региона указан И это не наш город. Когда obl_center пуст, мы не знаем
    ''' ничего, и регион не дописываем: иначе Москва получила бы ", Москва".
    '''
    ''' Правило взято у лендинга города (Landing.aspx.vb, CityRegionSuffix) — заголовки
    ''' одного города на разных страницах не должны расходиться.
    ''' </summary>
    Protected Function CityRegionSuffix() As String
        If String.IsNullOrEmpty(ResolvedPartName) Then
            Return ""
        End If

        If ResolvedPartOblCenterCityId <= 0 Then
            Return ""
        End If

        If ResolvedPartOblCenterCityId = ResolvedCityId Then
            Return ""
        End If

        Return ", " & ResolvedPartName
    End Function

    ''' <summary>
    ''' Район и регион одной строкой — ", Гафурийский район, Республика Башкортостан".
    ''' Этим заголовок, h1 и описание страницы отличаются у одноимённых городов: без него
    ''' у всех Аркасов страны они совпадают слово в слово, и поисковик видит дубли.
    '''
    ''' Порядок от меньшего к большему, как в почтовом адресе. Пусто — ни района, ни
    ''' региона в справочнике нет (или город и есть центр региона), и приписывать нечего.
    ''' </summary>
    Protected Function CityPlaceSuffix() As String
        Return AreaSuffix() & CityRegionSuffix()
    End Function

    ''' <summary>
    ''' 01.01.2027: единый шаблон title хаба — «Деловые площадки в городе: отели на
    ''' выставки и форумы — от N ₽». Цена — минимальная среди отелей, реально показанных
    ''' в мини-блоках (актуальная цена, радиус 2 км от площадки). H1 — про площадки и
    ''' деловой туризм, без коммерческого хвоста цены.
    ''' </summary>
    Protected Function GetPageTitle() As String
        Dim city As String = CityInPrepositional()
        Dim head As String = If(city.Length > 0, "Деловые площадки " & city & CityPlaceSuffix(), "Деловые площадки")
        Dim title As String = head & ": отели на выставки и форумы"
        Dim minPrice As Decimal? = MinDisplayedHotelPrice()
        If minPrice.HasValue Then
            title &= " — от " & FormatWholePrice(minPrice.Value) & " ₽"
        End If
        Return title
    End Function

    ''' <summary>H1 хаба: про деловые площадки города и деловой туризм, без цены.</summary>
    Protected Function GetPageH1() As String
        Dim city As String = CityInPrepositional()
        Dim head As String = If(city.Length > 0, "Деловые площадки " & city & CityPlaceSuffix(), "Деловые площадки")
        Return head & ": выставки, конгрессы и отели рядом"
    End Function

    ''' <summary>Хвост title больше не нужен: заголовок собирается целиком в GetPageTitle.</summary>
    Protected Function TitleTail() As String
        Return ""
    End Function

    ''' <summary>Минимальная цена среди отелей, которые реально выведены в карточках площадок.</summary>
    Private Function MinDisplayedHotelPrice() As Decimal?
        Dim best As Decimal? = Nothing
        For Each venue As HotelsDb.ExpoCenterListItem In CityVenues
            If venue Is Nothing OrElse venue.Hotels Is Nothing Then Continue For
            For Each hotel As HotelsDb.BusinessVenueHotel In venue.Hotels
                If Not best.HasValue OrElse hotel.Price < best.Value Then best = hotel.Price
            Next
        Next
        Return best
    End Function

    Protected Function GetPageDescription() As String
        Dim city As String = CityInPrepositional()
        If CityVenues.Count = 0 Then
            Return H("Деловые площадки " & city & ": выставочные центры, конгресс-холлы и отели рядом с ними.")
        End If

        Dim minPrice As Decimal? = MinDisplayedHotelPrice()
        Dim text As String = "Деловые площадки " & city & ": " & CityVenues.Count.ToString(CultureInfo.InvariantCulture) &
            " выставочных и конгресс-центров. У каждой — ближайшие отели в радиусе 2 км с ценами"
        If minPrice.HasValue Then text &= " от " & FormatWholePrice(minPrice.Value) & " ₽"
        text &= " и ссылка на страницу площадки."
        Return H(text)
    End Function

    ''' <summary>Целое число цены с разделителями разрядов по-русски: 2 500.</summary>
    Protected Function FormatWholePrice(value As Decimal) As String
        Return Math.Round(value, 0, MidpointRounding.AwayFromZero).ToString("N0", CultureInfo.GetCultureInfo("ru-RU"))
    End Function

    ''' <summary>Расстояние до отеля от координат конкретной площадки.</summary>
    Protected Function FormatHotelDistance(distanceMeters As Double) As String
        If distanceMeters < 1000 Then
            Return Math.Round(distanceMeters, 0, MidpointRounding.AwayFromZero).ToString("0", CultureInfo.InvariantCulture) & " м"
        End If
        Return (distanceMeters / 1000.0).ToString("0.0", CultureInfo.GetCultureInfo("ru-RU")) & " км"
    End Function

    ''' <summary>Человеческое название типа жилья для бейджа (для отелей звёзды показываем отдельно).</summary>
    Protected Function HotelKindLabel(kind As String) As String
        Select Case (kind & "").Trim().ToLowerInvariant()
            Case "hostel" : Return "Хостел"
            Case "apartment", "apartments" : Return "Апартаменты"
            Case "guest-house", "guesthouse" : Return "Гостевой дом"
            Case "holiday-home", "holidayhome" : Return "Дом отдыха"
            Case "cottages_and_houses", "cottage" : Return "Коттедж"
            Case Else : Return ""
        End Select
    End Function

    ''' <summary>Понятное название площадки для хаба; ссылка при этом ведёт на её обычную POI-страницу.</summary>
    Protected Function VenueDisplayName(venue As HotelsDb.ExpoCenterListItem) As String
        If venue Is Nothing Then Return ""
        If String.Equals(venue.ExpoCenterSlug, "skolkovo", StringComparison.OrdinalIgnoreCase) Then Return "Технопарк «Сколково»"
        Select Case venue.ExpoCenterId
            Case 1 : Return "ЦВК «Экспоцентр»"
            Case 2 : Return "ВДНХ"
            Case 3 : Return "Крокус Экспо"
            Case 4 : Return "Конгрессно-выставочный центр «Сокольники»"
            Case 5 : Return "Манеж"
            Case 7 : Return "Гостиный двор"
            Case 8 : Return "Центральный дом художника (ЦДХ)"
            Case 10 : Return "Спортивный комплекс «Олимпийский»"
            Case 11 : Return "Центр международной торговли (ЦМТ/WTC)"
            Case 12 : Return "Торгово-выставочный комплекс «Тишинка»"
        End Select
        Return Regex.Replace((venue.ExpoCenterName & "").Trim(), "\s+", " ")
    End Function

    ''' <summary>Географическая оговорка там, где площадка не в центре Москвы — чтобы «рядом» было честным.</summary>
    Protected Function VenueLocationNote(venue As HotelsDb.ExpoCenterListItem) As String
        If venue Is Nothing Then Return ""
        If venue.ExpoCenterId = 3 Then
            Return "Площадка фактически находится в Красногорске за МКАД — отели считаны от её координат, а не от центра Москвы."
        End If
        If String.Equals(venue.ExpoCenterSlug, "skolkovo", StringComparison.OrdinalIgnoreCase) Then
            Return "Технопарк южнее МКАД, в Инновационном центре «Сколково» — расстояния считаны от его координат. Рядом представлены апартаменты: отелей с актуальной ценой в радиусе 2 км нет."
        End If
        Return ""
    End Function

    ''' <summary>
    ''' Разметка для машин (JSON-LD) — CollectionPage хаба и ItemList деловых площадок.
    ''' Площадка — EventVenue с координатами и ссылкой на свою POI-страницу. Никаких
    ''' выдуманных дат/телефонов/сайтов: только справочник и реально показанные отели.
    ''' </summary>
    Protected Function JsonLd() As String
        Dim serializer As New JavaScriptSerializer()

        Dim page As New Dictionary(Of String, Object)(StringComparer.Ordinal)
        page("@context") = "https://schema.org"
        page("@type") = "CollectionPage"
        page("name") = GetPageH1()
        page("headline") = GetPageTitle()
        page("description") = HttpUtility.HtmlDecode(GetPageDescription())
        page("url") = SiteOrigin & CanonicalPath()
        page("inLanguage") = "ru-RU"
        page("mainEntityOfPage") = SiteOrigin & CanonicalPath()

        If Not String.IsNullOrEmpty(ResolvedCityName) Then
            page("about") = New Dictionary(Of String, Object)(StringComparer.Ordinal) From {
                {"@type", "City"},
                {"name", ResolvedCityName}
            }
        End If

        Dim items As New List(Of Object)()
        Dim position As Integer = 0

        For Each venue As HotelsDb.ExpoCenterListItem In CityVenues
            If venue Is Nothing OrElse String.IsNullOrEmpty(venue.ExpoCenterName) Then Continue For

            position += 1
            Dim place As New Dictionary(Of String, Object)(StringComparer.Ordinal)
            place("@type") = "EventVenue"
            place("name") = VenueDisplayName(venue)
            Dim href As String = VenueHref(venue)
            If href.Length > 0 Then place("url") = SiteOrigin & href
            If venue.Latitude <> 0 AndAlso venue.Longitude <> 0 Then
                place("geo") = New Dictionary(Of String, Object)(StringComparer.Ordinal) From {
                    {"@type", "GeoCoordinates"},
                    {"latitude", venue.Latitude},
                    {"longitude", venue.Longitude}
                }
            End If
            items.Add(New Dictionary(Of String, Object)(StringComparer.Ordinal) From {
                {"@type", "ListItem"},
                {"position", position},
                {"item", place}
            })
        Next

        If items.Count = 0 Then Return Harden(serializer.Serialize(page))

        Dim list As New Dictionary(Of String, Object)(StringComparer.Ordinal)
        list("@context") = "https://schema.org"
        list("@type") = "ItemList"
        list("name") = "Деловые площадки" & If(CityInPrepositional().Length > 0, " " & CityInPrepositional(), "")
        list("numberOfItems") = items.Count
        list("itemListElement") = items
        page("mainEntity") = list

        Return Harden(serializer.Serialize(page))
    End Function

    ''' <summary>
    ''' Добить угловые скобки после сериализатора — ровно как в JSON-LD страницы гостиницы
    ''' (HotelPage.aspx.vb). Названия площадок приходят из базы, и «&lt;/script» внутри
    ''' одного из них закрыло бы блок раньше времени.
    ''' </summary>
    Private Shared Function Harden(json As String) As String
        If String.IsNullOrEmpty(json) Then
            Return "{}"
        End If

        Return json.Replace("<", "\u003c").Replace(">", "\u003e")
    End Function

    ''' <summary>Постоянный узел сайта — тот же, что в каноническом адресе и в картах
    ''' сайта: разметку для машин читают не только с www.hotel24.ru.</summary>
    Private Const SiteOrigin As String = "https://www.hotel24.ru"

    ''' <summary>Адрес страницы площадки: /{city2}/{city_id}/expo/{слаг}/{номер} — тот же,
    ''' что строит каталог экспоцентров (ExpoCenterHref в ExpoCenters.aspx.vb).</summary>
    Protected Function VenueHref(venue As HotelsDb.ExpoCenterListItem) As String
        If venue Is Nothing OrElse venue.ExpoCenterId <= 0 OrElse String.IsNullOrEmpty(venue.ExpoCenterSlug) Then
            Return ""
        End If

        Return "/" & HotelsFormat.UrlSlug(ResolvedCityUrl) & "/" &
               ResolvedCityId.ToString(CultureInfo.InvariantCulture) & "/expo/" &
               venue.ExpoCenterSlug & "/" & venue.ExpoCenterId.ToString(CultureInfo.InvariantCulture)
    End Function

    ''' <summary>Хлебные крошки: Главная → город (его лендинг) → этот гид.</summary>
    Protected Function RenderBreadcrumbs() As String
        Dim items As New List(Of HotelsFormat.BreadcrumbItem) From {
            New HotelsFormat.BreadcrumbItem("Главная", "/"),
            New HotelsFormat.BreadcrumbItem(ResolvedCityName, CityPath()),
            New HotelsFormat.BreadcrumbItem("Деловые площадки", "")
        }
        Return HotelsFormat.RenderBreadcrumbs(items)
    End Function

    Protected Function Q(key As String) As String
        Dim value As String = Request.QueryString(key)

        If value Is Nothing Then
            Return ""
        End If

        Return value
    End Function

    Protected Function H(value As Object) As String
        Return HotelsFormat.H(value)
    End Function
    ''' <summary>
    ''' geoId города для виджета Яндекс.Путешествий (блок «Топ гостиниц»).
    '''
    ''' Яндекс нумерует города по-своему: Москва — 213, Казань — 43. Номер берём у партнёра
    ''' (ResolveGeoIdCached ищет его по названию и держит в кэше час), а не хардкодим:
    ''' городов в справочнике тысячи, и таблицу соответствий пришлось бы поддерживать руками.
    '''
    ''' Пустая строка — номера нет: тогда виджет на страницу не ставим вовсе. Пустой блок
    ''' «Топ гостиниц» без городов хуже, чем его отсутствие.
    ''' </summary>
    Protected Function CityGeoId() As String
        Dim token As String = ConfigurationManager.AppSettings("YandexTravelOAuthToken")

        If String.IsNullOrEmpty(token) OrElse String.IsNullOrEmpty(ResolvedCityName) Then
            Return ""
        End If

        Dim affiliateClid As String = ConfigurationManager.AppSettings("YandexTravelAffiliateClid")
        Dim geoId As Integer? = YandexTravelClient.ResolveGeoIdCached(ResolvedCityName, token, affiliateClid)

        If Not geoId.HasValue Then
            Return ""
        End If

        Return geoId.Value.ToString(CultureInfo.InvariantCulture)
    End Function
End Class
