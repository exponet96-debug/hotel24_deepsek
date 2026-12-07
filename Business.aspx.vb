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
''' Сам текст статьи пишет модель, а не мы: задание владельца и всё хозяйство вокруг него
''' лежат в BusinessGuide. Страница делает из этого ровно два вывода:
'''   * статья уже написана (память приложения или таблица PlaceGuides) — отдаём её
'''     СЕРВЕРОМ прямо в разметке. Так её видят и все повторные посетители, и поисковые
'''     обходчики, и стоит это один SELECT;
'''   * статьи ещё нет — рисуем заглушку, а текст просит у ручки /businessguide.ashx уже
'''     браузер. Ответ модели идёт секунды, и держать на них саму страницу нельзя.
''' Здесь нарочно НЕ вызывается BusinessGuide.Build: первый посетитель не должен ждать
''' модель с пустым экраном, а обходчик — заказывать нам платную генерацию.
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

    ''' <summary>Готовая статья из памяти или базы. Пусто — её ещё не писали, и страница
    ''' покажет заглушку, а текст подгрузит скрипт.</summary>
    Protected GuideHtml As String = ""

    ''' <summary>Есть ли что отдавать сервером — разметка выбирает ветку по этому
    ''' признаку, а не по длине строки, чтобы условие читалось.</summary>
    Protected ReadOnly Property GuideReady As Boolean
        Get
            Return GuideHtml.Length > 0
        End Get
    End Property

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

        ' Только готовое: Stored не ходит к модели и не стоит денег (см. BusinessGuide).
        Try
            GuideHtml = BusinessGuide.Stored(ResolvedCityId)
        Catch ex As Exception
            GuideHtml = ""
        End Try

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

        ' Площадки для списка и для разметки — пересечение двух источников, и ни один из
        ' них в одиночку не годится.
        '
        ' Справочник экспоцентров знает настоящие координаты и адрес страницы, но он
        ' широкий: вместе с «Крокус Экспо» в нём лежат «Anima Art Gallery» и «Art boutique
        ' Moon». Это выставочные залы, но не деловые площадки, и на этой странице им не
        ' место — задание модели прямо велит исключить художественные галереи.
        '
        ' Статья знает, какие площадки деловые, но у неё нет ни координат, ни страниц.
        '
        ' Берём то, что есть в обоих: площадки справочника, НАЗВАННЫЕ в статье. Проверка
        ' точная, без догадок по названию: при написании статьи BusinessGuide подставил в
        ' неё ссылки на страницы площадок (StreetGuide.LinkPlaces), и достаточно поискать
        ' в готовой разметке этот самый адрес.
        '
        ' Пока статьи нет (первый заход, текст ещё пишется) список пуст и блока на странице
        ' нет — показывать «эти площадки» раньше, чем появилось «эти», не из чего.
        CityVenues = MentionedVenues(BusinessGuide.CityVenues(ResolvedCityId))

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

    ''' <summary>Заголовок страницы и h1 — разметка выводит его в обоих местах.</summary>
    Protected Function GetPageTitle() As String
        Dim city As String = CityInPrepositional()

        If city.Length = 0 Then
            Return "Где проходят выставки и деловые форумы"
        End If

        Return "Где проходят выставки и деловые форумы " & city & CityPlaceSuffix()
    End Function

    ''' <summary>
    ''' Хвост заголовка вкладки — ": экспоцентры, конгресс-холлы и технопарки". Отдаётся ТОЛЬКО когда к названию
    ''' города нечего дописать: у одноимённых городов его место занимают район и регион,
    ''' и они там нужнее. Хвост одинаков у всех городов и от дублей не спасает, а длину
    ''' съедает — поисковик обрежет заголовок как раз там, где начинается отличие.
    ''' </summary>
    Protected Function TitleTail() As String
        If CityPlaceSuffix().Length > 0 Then
            Return ""
        End If

        Return ": экспоцентры, конгресс-холлы и технопарки"
    End Function

    Protected Function GetPageDescription() As String
        Return HotelsFormat.PageDescription(GetPageTitle())
    End Function

    ''' <summary>
    ''' Из всех площадок города — только те, что названы в статье.
    '''
    ''' Ищем не название, а АДРЕС страницы площадки: его подставил в разметку сам
    ''' BusinessGuide, когда писал статью (StreetGuide.LinkPlaces). Поиск по названию
    ''' ошибался бы в обе стороны — «Олимпийский» встречается в тексте и как район, а
    ''' «Экспоцентр» модель пишет и просто словом.
    '''
    ''' Порядок — как в статье: читатель идёт по списку сверху вниз и находит те же
    ''' площадки в том же порядке, в каком только что про них прочитал.
    ''' </summary>
    Private Function MentionedVenues(venues As List(Of HotelsDb.ExpoCenterListItem)) As List(Of HotelsDb.ExpoCenterListItem)
        Dim found As New List(Of HotelsDb.ExpoCenterListItem)

        If venues Is Nothing OrElse venues.Count = 0 OrElse GuideHtml.Length = 0 Then
            Return found
        End If

        Dim order As New Dictionary(Of Integer, Integer)()

        For Each venue As HotelsDb.ExpoCenterListItem In venues
            If venue Is Nothing Then
                Continue For
            End If

            Dim path As String = VenueHref(venue)

            If path.Length = 0 Then
                Continue For
            End If

            ' Кавычка после адреса обязательна: без неё ссылка на площадку 3 нашлась бы
            ' внутри адреса площадки 37.
            Dim at As Integer = GuideHtml.IndexOf(path & """", StringComparison.OrdinalIgnoreCase)

            If at < 0 Then
                Continue For
            End If

            order(venue.ExpoCenterId) = at
            found.Add(venue)
        Next

        found.Sort(Function(a, b) order(a.ExpoCenterId).CompareTo(order(b.ExpoCenterId)))

        Return found
    End Function

    ''' <summary>
    ''' Разметка для машин (JSON-LD) — поисковикам и ИИ-помощникам.
    '''
    ''' Зачем отдельно от текста. Сам гид пишет модель, и разобрать его обратно в данные
    ''' нечем: где там название площадки, а где оборот речи — видно только человеку. А вот
    ''' справочник экспоцентров — это уже данные: настоящее название, настоящие координаты и
    ''' своя страница. Их и отдаём машинам, честно и без догадок.
    '''
    ''' Что внутри: сама страница (Article — у неё есть текст и он про город) и список
    ''' площадок (ItemList из ExhibitionEvent-площадок, тип Place с координатами и адресом
    ''' страницы). Ничего, чего нет в базе, сюда не попадает: ни дат мероприятий, ни
    ''' телефонов, ни сайтов.
    '''
    ''' Пустой список площадок — отдаём одну страницу без ItemList: пустой список в разметке
    ''' говорит «мы знаем, что их нет», а правда в том, что их нет В СПРАВОЧНИКЕ.
    ''' </summary>
    Protected Function JsonLd() As String
        Dim serializer As New JavaScriptSerializer()

        Dim page As New Dictionary(Of String, Object)(StringComparer.Ordinal)
        page("@context") = "https://schema.org"
        page("@type") = "Article"
        page("headline") = GetPageTitle()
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
            If venue Is Nothing OrElse String.IsNullOrEmpty(venue.ExpoCenterName) Then
                Continue For
            End If

            position += 1

            Dim place As New Dictionary(Of String, Object)(StringComparer.Ordinal)
            place("@type") = "ExhibitionEvent"
            place("name") = venue.ExpoCenterName.Trim()

            Dim href As String = VenueHref(venue)

            If href.Length > 0 Then
                place("url") = SiteOrigin & href
            End If

            ' Координаты только настоящие: ноль в таблице значит «не заполнено», и выдавать
            ' его за точку в Гвинейском заливе нельзя.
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

        If items.Count = 0 Then
            Return Harden(serializer.Serialize(page))
        End If

        Dim list As New Dictionary(Of String, Object)(StringComparer.Ordinal)
        list("@context") = "https://schema.org"
        list("@type") = "ItemList"
        list("name") = "Площадки деловых мероприятий" & If(CityInPrepositional().Length > 0, " " & CityInPrepositional(), "")
        list("numberOfItems") = items.Count
        list("itemListElement") = items

        Return Harden(serializer.Serialize(New Object() {page, list}))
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
