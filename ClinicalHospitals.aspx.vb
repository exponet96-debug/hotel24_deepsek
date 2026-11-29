Imports System
Imports System.Collections.Generic
Imports System.Globalization
Imports System.Web
Imports HotelsApp

''' <summary>
''' Каталог городских клинических больниц города: /{city2}/{city_id}/city-clinical-hospitals → список городских клинических больниц
''' (таблица z217499.dbo.clinical_hospitals) с поиском по названию (q) и пагинацией (page) — тот же
''' приём, что и у Streets.aspx (GetStreetsForCity: COUNT(*) OVER() + OFFSET/FETCH). Лендинг
''' конкретной больницы — Landing.aspx (см. web.config, правило
''' Rewrites_clinical_hospitals_landing): /{city2}/{city_id}/city-clinical-hospitals/hotels-city-clinical-hospital/{id} —
''' frend_url в этом маршруте фиксированная строка для всех городских клинических больниц (не колонка БД),
''' см. ClinicalHospitalHref.
''' </summary>
Public Class ClinicalHospitalsCatalog
    Inherits System.Web.UI.Page

    Private Const PageSize As Integer = 50

    ' q/cat/page — в query string, city2/s_city часть канонического пути (CanonicalPath).
    Private Shared ReadOnly StateKeys As String() = {"q", "cat", "page"}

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

    Protected ClinicalHospitals As New List(Of HotelsDb.ClinicalHospitalListItem)
    ' Категории объектов города (class/name из json_) — чипсы фильтра над списком,
    ' см. HotelsDb.GetClinicalHospitalCategoriesForCity и CategoryOptionUrl.
    Protected PlaceCategories As New List(Of HotelsDb.PlaceCategoryItem)
    Protected SelectedCategoryClass As String = ""
    Protected SelectedCategoryName As String = ""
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
            ErrorMessage = "Не указан s_city. Откройте страницу как ClinicalHospitals.aspx?s_city=1."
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

        ' Канонический URL — та же проверка, что и в Vokzaly.aspx.vb/Aeroporty.aspx.vb/Metro.aspx.vb.
        Dim urlCity2 As String = Q("city2")
        Dim urlCityId As String = Q("s_city")
        If (Not String.IsNullOrEmpty(urlCity2) AndAlso Not String.Equals(urlCity2, HotelsFormat.UrlSlug(ResolvedCityUrl), StringComparison.Ordinal)) OrElse
           (Not String.IsNullOrEmpty(urlCityId) AndAlso urlCityId <> ResolvedCityId.ToString(CultureInfo.InvariantCulture)) Then
            Response.RedirectPermanent(CanonicalPath(), True)
            Return
        End If

        Dim searchQuery As String = Q("q")

        PlaceCategories = HotelsDb.GetClinicalHospitalCategoriesForCity(cityId)

        ' Фильтр применяем только если такая категория у города действительно есть:
        ' с чужим ?cat= показываем весь каталог, а не пустую страницу (канонический URL
        ' всё равно без query string).
        Dim categoryRaw As String = Q("cat")
        If Not String.IsNullOrEmpty(categoryRaw) Then
            For Each category In PlaceCategories
                If String.Equals(category.CategoryClass, categoryRaw, StringComparison.OrdinalIgnoreCase) Then
                    SelectedCategoryClass = category.CategoryClass
                    SelectedCategoryName = category.CategoryName
                    Exit For
                End If
            Next
        End If

        Dim pageNumber As Integer
        If Not Integer.TryParse(Q("page"), pageNumber) OrElse pageNumber < 1 Then
            pageNumber = 1
        End If

        Dim result As HotelsDb.ClinicalHospitalsPageResult = HotelsDb.GetClinicalHospitalsForCity(cityId, searchQuery, SelectedCategoryClass, pageNumber, PageSize)
        TotalCount = result.TotalCount

        ' Каталог пуст у этого города (не из-за поиска — q не задан) — 301 на страницу
        ' города вместо пустой страницы каталога (SEO: не плодить тонкие пустые страницы).
        ' Фильтр по категории тоже не повод для редиректа — только пустой каталог целиком.
        If TotalCount = 0 AndAlso String.IsNullOrEmpty(searchQuery) AndAlso String.IsNullOrEmpty(SelectedCategoryClass) Then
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
            result = HotelsDb.GetClinicalHospitalsForCity(cityId, searchQuery, SelectedCategoryClass, clampedPageNumber, PageSize)
        End If

        ClinicalHospitals = result.Items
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
    ''' Ссылка чипса фильтра по категории: меняет cat и сбрасывает страницу на первую
    ''' (пустая categoryClass — "Все", то есть каталог без фильтра). Поиск q сохраняется.
    ''' </summary>
    Protected Function CategoryOptionUrl(categoryClass As String) As String
        Dim overrideValues As New Dictionary(Of String, String) From {
            {"cat", If(categoryClass, "")},
            {"page", ""}
        }
        Return H(BuildUrl(overrideValues))
    End Function

    ''' <summary>
    ''' Фильтр показываем, только когда есть из чего выбирать: одна категория на весь
    ''' город ничего не фильтрует.
    ''' </summary>
    Protected Function ShowCategoryFilter() As Boolean
        Return PlaceCategories.Count > 1
    End Function

    ''' <summary>
    ''' Канонический путь каталога: /{city2}/{city_id}/city-clinical-hospitals. См. Vokzaly.aspx.CanonicalPath()
    ''' за тем же паттерном.
    ''' </summary>
    Protected Function CanonicalPath() As String
        Return "/" & HotelsFormat.UrlSlug(ResolvedCityUrl) & "/" & ResolvedCityId & "/city-clinical-hospitals"
    End Function

    Protected Function AreaSuffix() As String
        If String.IsNullOrEmpty(ResolvedPartAreaName) Then
            Return ""
        End If
        Return ", " & H(ResolvedPartAreaName)
    End Function

    ''' <summary>
    ''' Заголовок страницы и h1 (разметка выводит его же): "Поиск гостиниц рядом
    ''' с городскими клиническими больницами в Москве" — формулировка владельца. Каталог нужен не сам по себе: человек
    ''' пришёл за жильём и выбирает, рядом с чем его искать, и заголовок говорит об
    ''' этом прямо, вместо прежнего "Городские клинические больницы в Москве".
    '''
    ''' city_pred в справочнике хранится уже с предлогом ("в Москве"), поэтому он
    ''' подставляется как есть. Не заполнен — остаётся "в городе {название}": громоздко,
    ''' но верно всегда. Нет и названия — заголовок без города вовсе.
    ''' </summary>
    Protected Function GetPageTitle() As String
        If Not String.IsNullOrEmpty(ResolvedCityNamePred) Then
            Return "Поиск гостиниц рядом с городскими клиническими больницами " & H(ResolvedCityNamePred) & AreaSuffix()
        End If
        If Not String.IsNullOrEmpty(ResolvedCityName) Then
            Return "Поиск гостиниц рядом с городскими клиническими больницами в городе " & H(ResolvedCityName) & AreaSuffix()
        End If
        Return "Поиск гостиниц рядом с городскими клиническими больницами"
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
        Dim place As String = "городских клинических больниц"
        If Not String.IsNullOrEmpty(ResolvedCityNamePred) Then
            place = place & " " & ResolvedCityNamePred
        End If

        Return "Каталог " & place & " — выберите больницу, чтобы посмотреть отели рядом с ней. " &
               "На странице каждого из них — подборка жилья поблизости: цены, отзывы " &
               "и расстояние до места у каждого варианта. " &
               "Если жильё нужно по всему городу, а не рядом с конкретным местом, " &
               "воспользуйтесь формой поиска выше."
    End Function

    ''' <summary>
    ''' Хлебные крошки — тот же формат, что и на Vokzaly.aspx/Aeroporty.aspx/Metro.aspx:
    ''' Главная → [Каталог стран → страна → регион] → Город (ссылка) → Городские клинические больницы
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
        items.Add(New HotelsFormat.BreadcrumbItem("Городские клинические больницы", ""))

        Return HotelsFormat.RenderBreadcrumbs(items)
    End Function

    ''' <summary>
    ''' Лендинг конкретной больницы — Landing.aspx (см. web.config: правило
    ''' Rewrites_clinical_hospitals_landing, geo=city-clinical-hospitals). frend_url там для всех
    ''' записей этого типа — фиксированная строка (не колонка БД, см. WHERE в
    ''' csstest_2: "@frend_url = 'hotels-city-clinical-hospital'"), поэтому здесь она тоже жёстко зашита,
    ''' а не читается из HotelsDb.ClinicalHospitalListItem.
    ''' </summary>
    Protected Function ClinicalHospitalHref(item As HotelsDb.ClinicalHospitalListItem) As String
        Return H("/" & HotelsFormat.UrlSlug(ResolvedCityUrl) & "/" & ResolvedCityId &
            "/city-clinical-hospitals/hotels-city-clinical-hospital/" & item.ClinicalHospitalId)
    End Function
End Class
