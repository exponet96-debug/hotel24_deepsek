Imports System
Imports System.Collections.Generic
Imports System.Globalization
Imports System.Linq
Imports System.Web
Imports HotelsApp

''' <summary>
''' Каталог станций метро города: /{city2}/{city_id}/metro → список станций (таблица metro,
''' та же функция, что и для фильтра "Метро" на Landing.aspx, см. HotelsDb.GetMetroStationsForCity),
''' с фильтром по ветке (слева) и пагинацией — та же схема, что и в PartCities.aspx (сайдбар
''' фильтра + сетка + pager), только фильтрация и пагинация не в SQL, а в VB поверх уже
''' закэшированного полного списка станций города (GetMetroStationsForCity кэширует на
''' StreetInfoCacheDurationMinutes, а станций метро даже у самого крупного города — не тысячи,
''' так что Skip/Take в памяти дешевле отдельного параметризованного запроса на каждую комбинацию
''' фильтр+страница). Каждая станция ссылается на свой лендинг
''' (/{city2}/{city_id}/metro/{slug}/{metro_id}, см. Landing.aspx). У metro нет своей
''' колонки-слага в БД — слаг для ссылки считается на лету через HotelsFormat.Slugify (тот же
''' приём, что и у Parts.aspx.PartHref для регионов).
''' </summary>
Public Class MetroCatalog
    Inherits System.Web.UI.Page

    Private Const PageSize As Integer = 50

    ' q/sort/vetka_id/page — в query string, city2/s_city часть канонического пути (CanonicalPath).
    Private Shared ReadOnly StateKeys As String() = {"q", "sort", "vetka_id", "page"}

    Protected ErrorMessage As String = ""
    Protected ResolvedCityName As String = ""
    Protected ResolvedCityNamePred As String = ""
    Protected ResolvedCityUrl As String = ""
    Protected ResolvedCityId As Integer = 0
    ' Центр города для кнопки "Показать на карте": оттуда карта открывается и
    ' туда же ставит подписанную метку города (см. HotelsFormat.CityMapTempJson).
    Protected ResolvedCityLat As Double = 0
    Protected ResolvedCityLng As Double = 0
    ' Страна/регион города (city.country/city.part) — для расширенных хлебных крошек, см.
    ' RenderBreadcrumbs и Landing.aspx.vb.
    Protected ResolvedCountryId As Integer = 0
    Protected ResolvedCountryName As String = ""
    Protected ResolvedCountryUrl As String = ""
    Protected ResolvedPartId As Integer = 0
    Protected ResolvedPartName As String = ""
    Protected ResolvedPartAreaName As String = ""

    ''' <summary>
    ''' Одна ветка метро для фильтра слева — производная от полного списка станций (см.
    ''' AvailableLines), а не отдельный запрос к vetka: у нас уже есть все нужные поля
    ''' (LineId/LineName/LineCss) в каждой станции.
    ''' </summary>
    Protected Class MetroLineOption
        Public Property LineId As Integer
        Public Property LineName As String
        Public Property LineCss As String
    End Class

    Protected AvailableLines As New List(Of MetroLineOption)
    Protected SelectedLineId As Integer = 0

    Protected Stations As New List(Of HotelsDb.MetroStation)
    Protected TotalCount As Integer = 0
    Protected CurrentPageNumber As Integer = 1
    Protected TotalPagesCount As Integer = 1
    Protected HasPrevPage As Boolean = False
    Protected HasNextPage As Boolean = False
    Protected PrevPageUrl As String = "#"
    Protected NextPageUrl As String = "#"

    Protected Sub Page_Load(sender As Object, e As EventArgs) Handles Me.Load
        Dim cityIdRaw As String = Q("s_city")
        Dim cityId As Integer
        If String.IsNullOrEmpty(cityIdRaw) OrElse Not Integer.TryParse(cityIdRaw, cityId) Then
            ErrorMessage = "Не указан s_city. Откройте страницу как Metro.aspx?s_city=1."
            Return
        End If

        Dim coords As GeoPoint = HotelsDb.GetCityCenter(cityId)
        If coords Is Nothing Then
            Response.RedirectPermanent("/", True)
            Return
        End If

        ResolvedCityName = coords.CityName
        ResolvedCityNamePred = coords.CityNamePrepositional
        ResolvedCityUrl = coords.CityUrlSlug
        ResolvedCityId = coords.CityId
        ResolvedCountryId = coords.CountryId
        ResolvedCountryName = coords.CountryName
        ResolvedCountryUrl = coords.CountryUrlSlug
        ResolvedPartId = coords.PartId
        ResolvedPartName = coords.PartName
        ResolvedPartAreaName = HotelsDb.GetPartAreaNameForCity(ResolvedCityId)

        ' Форма поиска гостиниц над каталогом (SearchForm.ascx) отправляется на /online.
        ' Город и его центр уже резолвлены выше (coords), поэтому подставляем их в
        ' форму: без координат первая же отправка ушла бы с одним названием города,
        ' и выдаче пришлось бы искать точку заново (ср. Landing.aspx.vb, там тот же приём).
        ' Место называется "центр {города}" — именно им и являются эти координаты
        ' (city.lat_city/lng_city, см. GetCityCenter), а радиус городской, 20 км: столько же
        ' берёт лендинг города (MaxRadiusKm в Landing.aspx.vb), у которого поиск тоже идёт
        ' от центра, а не от конкретной точки.
        ResolvedCityLat = coords.Latitude
        ResolvedCityLng = coords.Longitude

        SearchFormControl.DefaultCityName = ResolvedCityName
        SearchFormControl.DefaultDestinationText = "центр " & ResolvedCityName
        SearchFormControl.DefaultLat = coords.Latitude.ToString(CultureInfo.InvariantCulture)
        SearchFormControl.DefaultLng = coords.Longitude.ToString(CultureInfo.InvariantCulture)
        SearchFormControl.DefaultRadius = "20"

        ' Канонический URL — та же проверка, что и в Vokzaly.aspx.vb/Aeroporty.aspx.vb.
        Dim urlCity2 As String = Q("city2")
        Dim urlCityId As String = Q("s_city")
        If (Not String.IsNullOrEmpty(urlCity2) AndAlso Not String.Equals(urlCity2, HotelsFormat.UrlSlug(ResolvedCityUrl), StringComparison.Ordinal)) OrElse
           (Not String.IsNullOrEmpty(urlCityId) AndAlso urlCityId <> ResolvedCityId.ToString(CultureInfo.InvariantCulture)) Then
            Response.RedirectPermanent(CanonicalPath(), True)
            Return
        End If

        Dim allStations As List(Of HotelsDb.MetroStation) = HotelsDb.GetMetroStationsForCity(cityId)

        ' Метро в городе нет вовсе — страницы тоже быть не должно: уводим на лендинг города,
        ' где человеку есть что делать. Редирект постоянный (301) — так решено осознанно:
        ' поисковик выкинет пустую страницу из индекса и передаст её вес лендингу. Плата за
        ' это — если станции в справочнике всё-таки появятся, браузеры и поисковики будут
        ' какое-то время водить на лендинг по кэшу, не перепроверяя адрес.
        If allStations.Count = 0 Then
            Response.RedirectPermanent(CityLandingPath(), True)
            Return
        End If

        ' Станции без ветки (LineId = 0 — ветка не заведена в справочнике или не проставлена
        ' у станции) в список фильтра не попадают: фильтровать по безымянной ветке нечего.
        ' Сами станции при этом показываются — см. GetMetroStationsForCity.
        AvailableLines = allStations.
            Where(Function(s) s.LineId > 0 AndAlso Not String.IsNullOrEmpty(s.LineName)).
            GroupBy(Function(s) s.LineId).
            Select(Function(g) New MetroLineOption With {
                .LineId = g.Key,
                .LineName = g.First().LineName,
                .LineCss = g.First().LineCss
            }).
            OrderBy(Function(l) l.LineName).
            ToList()

        If Not String.IsNullOrEmpty(Q("vetka_id")) Then
            Integer.TryParse(Q("vetka_id"), SelectedLineId)
        End If

        Dim filteredStations As IEnumerable(Of HotelsDb.MetroStation) =
            If(SelectedLineId > 0, allStations.Where(Function(s) s.LineId = SelectedLineId), allStations)

        Dim searchQuery As String = Q("q").Trim()
        If Not String.IsNullOrEmpty(searchQuery) Then
            filteredStations = filteredStations.Where(
                Function(s) s.StationName IsNot Nothing AndAlso
                    s.StationName.IndexOf(searchQuery, StringComparison.OrdinalIgnoreCase) >= 0)
        End If

        filteredStations = If(CurrentSortKey() = "name_desc",
            filteredStations.OrderByDescending(Function(s) s.StationName, StringComparer.OrdinalIgnoreCase),
            filteredStations.OrderBy(Function(s) s.StationName, StringComparer.OrdinalIgnoreCase))

        Dim filteredStationsList As List(Of HotelsDb.MetroStation) = filteredStations.ToList()

        TotalCount = filteredStationsList.Count
        TotalPagesCount = Math.Max(1, CInt(Math.Ceiling(TotalCount / CDbl(PageSize))))

        Dim pageNumber As Integer
        If Not Integer.TryParse(Q("page"), pageNumber) OrElse pageNumber < 1 Then
            pageNumber = 1
        End If
        If pageNumber > TotalPagesCount Then
            pageNumber = TotalPagesCount
        End If

        Stations = filteredStationsList.Skip((pageNumber - 1) * PageSize).Take(PageSize).ToList()
        CurrentPageNumber = pageNumber

        HasPrevPage = (CurrentPageNumber > 1)
        HasNextPage = (CurrentPageNumber < TotalPagesCount)
        PrevPageUrl = PageUrl(CurrentPageNumber - 1)
        NextPageUrl = PageUrl(CurrentPageNumber + 1)
    End Sub

    Protected Function Q(key As String) As String
        Dim v As String = Request.QueryString(key)
        If v Is Nothing Then
            Return ""
        End If
        Return v
    End Function

    Protected Function QH(key As String, Optional defaultValue As String = "") As String
        Dim v As String = Q(key)
        If String.IsNullOrEmpty(v) Then
            v = defaultValue
        End If
        Return HttpUtility.HtmlEncode(v)
    End Function

    Protected Function H(value As Object) As String
        Return HotelsFormat.H(value)
    End Function

    Protected Function CurrentSortKey() As String
        Return If(String.IsNullOrEmpty(Q("sort")), "name", Q("sort"))
    End Function

    ''' <summary>
    ''' Канонический путь каталога: /{city2}/{city_id}/metro. См. Vokzaly.aspx.CanonicalPath()
    ''' за тем же паттерном.
    ''' </summary>
    Protected Function CanonicalPath() As String
        Return "/" & HotelsFormat.UrlSlug(ResolvedCityUrl) & "/" & ResolvedCityId & "/metro"
    End Function

    ''' <summary>Лендинг города — куда уходим, если метро в городе не оказалось.</summary>
    Private Function CityLandingPath() As String
        Return "/" & HotelsFormat.UrlSlug(ResolvedCityUrl) & "/" & ResolvedCityId
    End Function

    Protected Function AreaSuffix() As String
        If String.IsNullOrEmpty(ResolvedPartAreaName) Then
            Return ""
        End If
        Return ", " & H(ResolvedPartAreaName)
    End Function

    ''' <summary>
    ''' Заголовок страницы и h1 (разметка выводит его же): "Поиск гостиниц рядом
    ''' со станциями метро в Москве" — формулировка владельца. Каталог нужен не сам по себе: человек
    ''' пришёл за жильём и выбирает, рядом с чем его искать, и заголовок говорит об
    ''' этом прямо, вместо прежнего "Станции метро в Москве".
    '''
    ''' city_pred в справочнике хранится уже с предлогом ("в Москве"), поэтому он
    ''' подставляется как есть. Не заполнен — остаётся "в городе {название}": громоздко,
    ''' но верно всегда. Нет и названия — заголовок без города вовсе.
    ''' </summary>
    Protected Function GetPageTitle() As String
        If Not String.IsNullOrEmpty(ResolvedCityNamePred) Then
            Return "Поиск гостиниц рядом со станциями метро " & H(ResolvedCityNamePred) & AreaSuffix()
        End If
        If Not String.IsNullOrEmpty(ResolvedCityName) Then
            Return "Поиск гостиниц рядом со станциями метро в городе " & H(ResolvedCityName) & AreaSuffix()
        End If
        Return "Поиск гостиниц рядом со станциями метро"
    End Function

    Protected Function GetPageDescription() As String
        Return HotelsFormat.PageDescription(GetPageTitle())
    End Function

    ''' <summary>
    ''' Пояснение под h1. Первая фраза — та же, что была в каталоге улиц: каталог сам по
    ''' себе ничего не бронирует, и человеку надо сказать, зачем ему этот список. Дальше
    ''' две фразы о том, что он получит на странице объекта и что делать, если объект ему
    ''' не нужен вовсе (форма поиска стоит тут же, выше).
    '''
    ''' Город берётся из city_pred — он хранится уже с предлогом ("в Москве"). Не заполнен
    ''' — фраза идёт без города, она и без него верна.
    ''' </summary>
    Protected Function GetPageSnippet() As String
        Dim place As String = "станций метро"
        If Not String.IsNullOrEmpty(ResolvedCityNamePred) Then
            place = place & " " & ResolvedCityNamePred
        End If

        Return "Каталог " & place & " — выберите станцию, чтобы посмотреть отели рядом с ней. " &
               "На странице каждого из них — подборка жилья поблизости: цены, отзывы " &
               "и расстояние до места у каждого варианта. " &
               "Если жильё нужно по всему городу, а не рядом с конкретным местом, " &
               "воспользуйтесь формой поиска выше."
    End Function

    Protected Function BuildUrl(overrideValues As Dictionary(Of String, String)) As String
        Dim parts As New List(Of String)()
        For Each key As String In StateKeys
            Dim value As String = Nothing
            If overrideValues IsNot Nothing AndAlso overrideValues.ContainsKey(key) Then
                value = overrideValues(key)
            Else
                value = Q(key)
            End If
            If Not String.IsNullOrEmpty(value) Then
                parts.Add(key & "=" & HttpUtility.UrlEncode(value))
            End If
        Next

        If parts.Count = 0 Then
            Return CanonicalPath()
        End If
        Return CanonicalPath() & "?" & String.Join("&", parts)
    End Function

    Protected Function PageUrl(pageNumber As Integer) As String
        Dim overrideValues As New Dictionary(Of String, String) From {{"page", pageNumber.ToString()}}
        Return BuildUrl(overrideValues)
    End Function

    Protected Function LineOptionUrl(lineId As Integer) As String
        Dim overrideValues As New Dictionary(Of String, String) From {{"vetka_id", lineId.ToString()}, {"page", "1"}}
        Return BuildUrl(overrideValues)
    End Function

    Protected Function SortOptionUrl(sortKey As String) As String
        Dim overrideValues As New Dictionary(Of String, String) From {{"sort", sortKey}, {"page", "1"}}
        Return BuildUrl(overrideValues)
    End Function

    Protected Function ClearLineUrl() As String
        Dim overrideValues As New Dictionary(Of String, String) From {{"vetka_id", ""}, {"page", "1"}}
        Return BuildUrl(overrideValues)
    End Function

    ''' <summary>
    ''' Хлебные крошки — тот же формат, что и на Vokzaly.aspx/Aeroporty.aspx: Главная →
    ''' [Каталог стран → страна → регион] → Город (ссылка) → Метро (текущая страница, без ссылки).
    ''' </summary>
    Protected Function RenderBreadcrumbs() As String
        If String.IsNullOrEmpty(ResolvedCityUrl) OrElse ResolvedCityId <= 0 Then
            Return ""
        End If

        Dim cityUrl As String = "/" & HotelsFormat.UrlSlug(ResolvedCityUrl) & "/" & ResolvedCityId

        Dim items As New List(Of HotelsFormat.BreadcrumbItem)
        items.Add(New HotelsFormat.BreadcrumbItem("Главная", "/"))

        If ResolvedCountryId > 0 Then
            Dim countryPath As String = "/catalog/" & HotelsFormat.UrlSlug(ResolvedCountryUrl) & "/" & ResolvedCountryId
            items.Add(New HotelsFormat.BreadcrumbItem("Каталог стран", "/catalog"))
            items.Add(New HotelsFormat.BreadcrumbItem(ResolvedCountryName, countryPath))

            If ResolvedPartId > 0 Then
                Dim partPath As String = countryPath & "/part/" &
                    HttpUtility.UrlPathEncode(HotelsFormat.Slugify(ResolvedPartName)) & "/" & ResolvedPartId
                items.Add(New HotelsFormat.BreadcrumbItem(ResolvedPartName, partPath))
            End If
        End If

        items.Add(New HotelsFormat.BreadcrumbItem(ResolvedCityName, cityUrl))
        items.Add(New HotelsFormat.BreadcrumbItem("Метро", ""))

        Return HotelsFormat.RenderBreadcrumbs(items)
    End Function

    Protected Function MetroHref(item As HotelsDb.MetroStation) As String
        ' item.Slug — из metro.metro2 (реальный слаг в БД), а не Slugify(StationName) на лету:
        ' для станций с уточнением линии в названии ("Арбатская (Филевская линия)" — таких
        ' несколько "Арбатских" на разных ветках) Slugify даёт другую строку, чем сохранённый
        ' в БД слаг, и итоговая ссылка не находится хранимой процедурой на /metro/{slug}/{id}
        ' (см. историю правки — подтверждённый 404 на живой ссылке из каталога). Slugify —
        ' запасной вариант, если metro2 у станции пустой.
        Dim slug As String = If(Not String.IsNullOrEmpty(item.Slug), item.Slug, HotelsFormat.Slugify(item.StationName))
        Return H("/" & HotelsFormat.UrlSlug(ResolvedCityUrl) & "/" & ResolvedCityId &
            "/metro/" & HttpUtility.UrlPathEncode(slug) & "/" & item.StationId)
    End Function
End Class
