Imports System
Imports System.Collections.Generic
Imports System.Globalization
Imports System.Web
Imports HotelsApp

''' <summary>
''' Каталог районов города: /{city2}/{city_id}/area → список районов
''' (таблица z217499.dbo.area, колонка area) с поиском по названию (q) и пагинацией (page) — тот же
''' приём, что и у Streets.aspx (GetStreetsForCity: COUNT(*) OVER() + OFFSET/FETCH). Лендинг
''' конкретного района живёт на Landing.aspx (правило Rewrites_area_landing в web.config):
''' /{city2}/{city_id}/area/{area2}/{id} — area2 здесь реальный слаг из БД (не фиксированная
''' строка, как у прошлых типов), см. AreaHref.
''' </summary>
Public Class DistrictsCatalog
    Inherits System.Web.UI.Page

    Private Const PageSize As Integer = 50

    ' q/page — в query string, city2/s_city часть канонического пути (CanonicalPath).
    Private Shared ReadOnly StateKeys As String() = {"q", "page"}

    Protected ErrorMessage As String = ""
    Protected ResolvedCityName As String = ""
    Protected ResolvedCityNamePred As String = ""
    ' Родительный падеж города (city_rod, см. GetCityCenter) — для заголовка
    ' "Поиск гостиниц по районам Москвы". В справочнике пусто — процедура отдаёт
    ' именительный (ISNULL), и фраза просто звучит именительным.
    Protected ResolvedCityNameGenitive As String = ""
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

    Protected Districts As New List(Of HotelsDb.AreaListItem)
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
            ErrorMessage = "Не указан s_city. Откройте страницу как Districts.aspx?s_city=1."
            Return
        End If

        Dim coords As GeoPoint = HotelsDb.GetCityCenter(cityId)
        If coords Is Nothing Then
            Response.RedirectPermanent("/", True)
            Return
        End If

        ResolvedCityName = coords.CityName
        ResolvedCityNamePred = coords.CityNamePrepositional
        ResolvedCityNameGenitive = coords.CityNameGenitive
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

        ' Канонический URL — та же проверка, что и в Vokzaly.aspx.vb/Aeroporty.aspx.vb/Metro.aspx.vb.
        Dim urlCity2 As String = Q("city2")
        Dim urlCityId As String = Q("s_city")
        If (Not String.IsNullOrEmpty(urlCity2) AndAlso Not String.Equals(urlCity2, HotelsFormat.UrlSlug(ResolvedCityUrl), StringComparison.Ordinal)) OrElse
           (Not String.IsNullOrEmpty(urlCityId) AndAlso urlCityId <> ResolvedCityId.ToString(CultureInfo.InvariantCulture)) Then
            Response.RedirectPermanent(CanonicalPath(), True)
            Return
        End If

        Dim searchQuery As String = Q("q")

        Dim pageNumber As Integer
        If Not Integer.TryParse(Q("page"), pageNumber) OrElse pageNumber < 1 Then
            pageNumber = 1
        End If

        Dim result As HotelsDb.AreasPageResult = HotelsDb.GetAreasForCity(cityId, searchQuery, pageNumber, PageSize)
        TotalCount = result.TotalCount

        ' Каталог пуст у этого города (не из-за поиска — q не задан) — 301 на страницу
        ' города вместо пустой страницы каталога (SEO: не плодить тонкие пустые страницы).
        If TotalCount = 0 AndAlso String.IsNullOrEmpty(searchQuery) Then
            Response.RedirectPermanent("/" & HotelsFormat.UrlSlug(ResolvedCityUrl) & "/" & ResolvedCityId, True)
            Return
        End If

        TotalPagesCount = Math.Max(1, CInt(Math.Ceiling(TotalCount / CDbl(PageSize))))

        Dim clampedPageNumber As Integer = pageNumber
        If clampedPageNumber > TotalPagesCount Then
            clampedPageNumber = TotalPagesCount
        End If
        If clampedPageNumber < 1 Then
            clampedPageNumber = 1
        End If

        ' Запрошенная страница за пределами реального числа страниц — перезапрашиваем
        ' с исправленным номером (тот же приём, что и в Streets.aspx.vb).
        If clampedPageNumber <> pageNumber Then
            result = HotelsDb.GetAreasForCity(cityId, searchQuery, clampedPageNumber, PageSize)
        End If

        Districts = result.Items
        CurrentPageNumber = clampedPageNumber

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

    ''' <summary>
    ''' Канонический путь каталога: /{city2}/{city_id}/area. См. Vokzaly.aspx.CanonicalPath()
    ''' за тем же паттерном.
    ''' </summary>
    Protected Function CanonicalPath() As String
        Return "/" & HotelsFormat.UrlSlug(ResolvedCityUrl) & "/" & ResolvedCityId & "/area"
    End Function

    Protected Function AreaSuffix() As String
        If String.IsNullOrEmpty(ResolvedPartAreaName) Then
            Return ""
        End If
        Return ", " & H(ResolvedPartAreaName)
    End Function

    ''' <summary>
    ''' Заголовок страницы и h1: "Поиск гостиниц по районам Москвы". Остальные каталоги
    ''' получили формулировку "Поиск гостиниц рядом с {чем-то} в Москве", но район —
    ''' не точка на карте, рядом с которой ищут жильё, а область, ВНУТРИ которой его
    ''' ищут (та же причина, что у BuildDistrictSnippetLine в Landing.aspx.vb), поэтому
    ''' здесь "по районам", а не "рядом с районами".
    '''
    ''' Падеж нужен родительный (city_rod), а не предложный: "по районам Москвы".
    ''' Не заполнен — остаётся "по районам города {название}".
    ''' </summary>
    Protected Function GetPageTitle() As String
        If Not String.IsNullOrEmpty(ResolvedCityNameGenitive) Then
            Return "Поиск гостиниц по районам " & H(ResolvedCityNameGenitive) & AreaSuffix()
        End If
        If Not String.IsNullOrEmpty(ResolvedCityName) Then
            Return "Поиск гостиниц по районам города " & H(ResolvedCityName) & AreaSuffix()
        End If
        Return "Поиск гостиниц по районам"
    End Function

    Protected Function GetPageDescription() As String
        Return HotelsFormat.PageDescription(GetPageTitle())
    End Function

    ''' <summary>
    ''' Пояснение под h1 — то же, что у остальных каталогов, но про район говорится "в
    ''' нём", а не "рядом с ним": район не точка на карте, а область, внутри которой ищут
    ''' жильё (та же причина, что у заголовка этой страницы).
    ''' </summary>
    Protected Function GetPageSnippet() As String
        Dim place As String = "районов"
        If Not String.IsNullOrEmpty(ResolvedCityNamePred) Then
            place = place & " " & ResolvedCityNamePred
        End If

        Return "Каталог " & place & " — выберите район, чтобы посмотреть отели в нём. " &
               "На странице района — подборка жилья по всему району: цены, отзывы " &
               "и расстояние до центра у каждого варианта. " &
               "Если жильё нужно по всему городу, а не рядом с конкретным местом, " &
               "воспользуйтесь формой поиска выше."
    End Function

    ''' <summary>
    ''' Хлебные крошки — тот же формат, что и на Vokzaly.aspx/Aeroporty.aspx/Metro.aspx:
    ''' Главная → [Каталог стран → страна → регион] → Город (ссылка) → Районы
    ''' (текущая страница, без ссылки).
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
        items.Add(New HotelsFormat.BreadcrumbItem("Районы", ""))

        Return HotelsFormat.RenderBreadcrumbs(items)
    End Function

    ''' <summary>
    ''' Лендинг конкретного района живёт на Landing.aspx (web.config: правило
    ''' Rewrites_area_landing, geo=area). В отличие от прошлых типов (malls/science/
    ''' aqua-parks/...) здесь frend_url — не фиксированная строка, а реальный слаг из колонки
    ''' area2 (подтверждено пользователем: "area/[area2]/id"), см. HotelsDb.AreaListItem и
    ''' HotelsDb.GetDistrictCoordinatesWithCity.
    ''' </summary>
    Protected Function AreaHref(item As HotelsDb.AreaListItem) As String
        Return H("/" & HotelsFormat.UrlSlug(ResolvedCityUrl) & "/" & ResolvedCityId &
            "/area/" & item.AreaSlug & "/" & item.AreaId)
    End Function
End Class
