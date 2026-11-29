Imports System
Imports System.Collections.Generic
Imports System.Diagnostics
Imports System.Globalization
Imports System.Linq
Imports System.Web
Imports HotelsApp

''' <summary>
''' Каталог улиц города: /{city2}/{city_id}/street → список улиц с поиском по названию,
''' сортировкой (А-Я/Я-А) и пагинацией. Каждая улица ссылается на свой лендинг
''' (/{city2}/{city_id}/street/{street_url}/{street_id}, см. Landing.aspx).
''' </summary>
Public Class StreetsCatalog
    Inherits System.Web.UI.Page

    Private Const PageSize As Integer = 50

    ' Русский алфавит (Ё вместе с Е, как принято в алфавитных указателях) — для навигации
    ' по первым буквам над списком улиц.
    Protected Shared ReadOnly RussianAlphabet As String() = {
        "А", "Б", "В", "Г", "Д", "Е", "Ж", "З", "И", "К", "Л", "М", "Н", "О", "П", "Р", "С", "Т",
        "У", "Ф", "Х", "Ц", "Ч", "Ш", "Щ", "Э", "Ю", "Я"
    }

    ' q/letter/district/sort/page — в query string, city2/s_city часть канонического пути (CanonicalPath).
    Private Shared ReadOnly StateKeys As String() = {"q", "letter", "district", "sort", "page"}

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
    ' Район города (part_area.part_area через city.part_area_id) — для заголовка/описания
    ' страницы. "" — у города нет района в БД (не блокирует показ страницы).
    Protected ResolvedPartAreaName As String = ""

    Protected Streets As New List(Of HotelsDb.StreetListItem)
    Protected TotalCount As Integer = 0
    Protected CurrentPageNumber As Integer = 1
    Protected TotalPagesCount As Integer = 1
    Protected HasPrevPage As Boolean = False
    Protected HasNextPage As Boolean = False
    Protected PrevPageUrl As String = "#"
    Protected NextPageUrl As String = "#"

    ' Буквы, на которые реально есть улицы в этом городе — остальные в навигации показываются
    ' неактивными (см. GetStreetFirstLetters).
    Private AvailableLetterSet As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)

    ' Районы города (левая колонка) — см. HotelsDb.GetStreetDistricts.
    Protected AvailableDistricts As New List(Of String)

    Private ReadOnly QueryOverrides As New Dictionary(Of String, String)(StringComparer.OrdinalIgnoreCase)

    ' ---- Замер скорости (служебный комментарий внизу страницы) ----
    ' Время каждого обращения к базе по отдельности: видно, что именно занимает секунду —
    ' справочник букв, справочник районов или сам список улиц.
    Private ReadOnly PageTimer As Stopwatch = Stopwatch.StartNew()
    Protected CityMs As Long = 0
    Protected LettersMs As Long = 0
    Protected DistrictsMs As Long = 0
    Protected ListMs As Long = 0

    Protected ReadOnly Property PageElapsedMs As Long
        Get
            Return PageTimer.ElapsedMilliseconds
        End Get
    End Property

    Protected Sub Page_Load(sender As Object, e As EventArgs) Handles Me.Load
        ' Холодный замер: с nocache=1 в адресе справочники читаются из базы заново (см.
        ' CacheGet в HotelsCommon.vb), а ответ помечается как не подлежащий сохранению —
        ' чтобы его не отдал по памяти ни браузер, ни прокси, ни кэш IIS.
        If Q("nocache") = "1" Then
            Response.Cache.SetCacheability(HttpCacheability.NoCache)
            Response.Cache.SetNoStore()
            Response.Cache.SetExpires(DateTime.UtcNow.AddDays(-1))
        End If

        Dim stepTimer As Stopwatch = Stopwatch.StartNew()

        Dim cityIdRaw As String = Q("s_city")
        Dim cityId As Integer
        If String.IsNullOrEmpty(cityIdRaw) OrElse Not Integer.TryParse(cityIdRaw, cityId) Then
            ErrorMessage = "Не указан s_city. Откройте страницу как Streets.aspx?s_city=1."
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
        CityMs = stepTimer.ElapsedMilliseconds

        ' Канонический URL: city2 в адресе должен совпадать (с учётом регистра) со слагом в
        ' нижнем регистре для этого city_id (тот же приём, что и на Landing.aspx) — 301 на
        ' корректный адрес при несовпадении, в том числе если регистр отличается.
        Dim urlCity2 As String = Q("city2")
        Dim urlCityId As String = Q("s_city")
        If (Not String.IsNullOrEmpty(urlCity2) AndAlso Not String.Equals(urlCity2, HotelsFormat.UrlSlug(ResolvedCityUrl), StringComparison.Ordinal)) OrElse
           (Not String.IsNullOrEmpty(urlCityId) AndAlso urlCityId <> ResolvedCityId.ToString(CultureInfo.InvariantCulture)) Then
            Dim canonicalUrl As String = CanonicalPath()
            Dim extraQuery As String = BuildRedirectQueryString()
            If extraQuery.Length > 0 Then
                canonicalUrl &= "?" & extraQuery
            End If
            Response.RedirectPermanent(canonicalUrl, True)
            Return
        End If

        stepTimer.Restart()
        AvailableLetterSet = New HashSet(Of String)(HotelsDb.GetStreetFirstLetters(cityId), StringComparer.OrdinalIgnoreCase)
        LettersMs = stepTimer.ElapsedMilliseconds

        stepTimer.Restart()
        AvailableDistricts = HotelsDb.GetStreetDistricts(cityId)
        DistrictsMs = stepTimer.ElapsedMilliseconds

        Dim searchQuery As String = Q("q")
        Dim letter As String = Q("letter")
        Dim district As String = Q("district")
        Dim sortBy As String = CurrentSortKey()

        Dim pageNumber As Integer
        If Not Integer.TryParse(Q("page"), pageNumber) OrElse pageNumber < 1 Then
            pageNumber = 1
        End If

        stepTimer.Restart()
        Dim result As HotelsDb.StreetsPageResult = HotelsDb.GetStreetsForCity(cityId, searchQuery, letter, district, sortBy, pageNumber, PageSize)
        ListMs = stepTimer.ElapsedMilliseconds
        TotalCount = result.TotalCount
        TotalPagesCount = Math.Max(1, CInt(Math.Ceiling(TotalCount / CDbl(PageSize))))

        Dim clampedPageNumber As Integer = pageNumber
        If clampedPageNumber > TotalPagesCount Then
            clampedPageNumber = TotalPagesCount
        End If
        If clampedPageNumber < 1 Then
            clampedPageNumber = 1
        End If

        ' Запрошенная страница за пределами реального числа страниц — перезапрашиваем
        ' с исправленным номером (тот же приём, что и в Landing.aspx.BindResults).
        If clampedPageNumber <> pageNumber Then
            stepTimer.Restart()
            result = HotelsDb.GetStreetsForCity(cityId, searchQuery, letter, district, sortBy, clampedPageNumber, PageSize)
            ListMs += stepTimer.ElapsedMilliseconds
        End If

        Streets = result.Items
        CurrentPageNumber = clampedPageNumber

        HasPrevPage = (CurrentPageNumber > 1)
        HasNextPage = (CurrentPageNumber < TotalPagesCount)
        PrevPageUrl = PageUrl(CurrentPageNumber - 1)
        NextPageUrl = PageUrl(CurrentPageNumber + 1)
    End Sub

    ' ---- GET-параметры и построение ссылок ----

    Protected Function Q(key As String) As String
        Dim overrideValue As String = Nothing
        If QueryOverrides.TryGetValue(key, overrideValue) Then
            Return overrideValue
        End If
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

    ''' <summary>
    ''' Канонический путь каталога: /{city2}/{city_id}/street. Используется и для 301-редиректа
    ''' при несовпадении city2/s_city, и для всех ссылок на странице (поиск/сортировка/пагинация) —
    ''' см. Landing.aspx.CanonicalPath() за тем же паттерном и обоснованием.
    ''' </summary>
    Protected Function CanonicalPath() As String
        Return "/" & HotelsFormat.UrlSlug(ResolvedCityUrl) & "/" & ResolvedCityId & "/street"
    End Function

    Private Function BuildRedirectQueryString() As String
        Dim excludedKeys As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase) From {"city2", "s_city"}
        Dim parts As New List(Of String)()
        For Each key As String In Request.QueryString.AllKeys
            If key Is Nothing OrElse excludedKeys.Contains(key) Then Continue For
            parts.Add(HttpUtility.UrlEncode(key) & "=" & HttpUtility.UrlEncode(Request.QueryString(key)))
        Next
        Return String.Join("&", parts)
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

    Protected Function SortOptionUrl(sortKey As String) As String
        Dim overrideValues As New Dictionary(Of String, String) From {{"sort", sortKey}, {"page", "1"}}
        Return BuildUrl(overrideValues)
    End Function

    Protected Function CurrentSortKey() As String
        Return If(String.IsNullOrEmpty(Q("sort")), "name", Q("sort"))
    End Function

    ' ---- Навигация по первым буквам ----

    Protected Function CurrentLetter() As String
        Return Q("letter").ToUpperInvariant()
    End Function

    Protected Function IsLetterAvailable(letter As String) As Boolean
        Return AvailableLetterSet.Contains(letter)
    End Function

    Protected Function LetterOptionUrl(letter As String) As String
        Dim overrideValues As New Dictionary(Of String, String) From {{"letter", letter}, {"page", "1"}}
        Return BuildUrl(overrideValues)
    End Function

    Protected Function ClearLetterUrl() As String
        Dim overrideValues As New Dictionary(Of String, String) From {{"letter", ""}, {"page", "1"}}
        Return BuildUrl(overrideValues)
    End Function

    ' ---- Фильтр по району (левая колонка) ----

    Protected Function CurrentDistrict() As String
        Return Q("district")
    End Function

    Protected Function DistrictOptionUrl(district As String) As String
        Dim overrideValues As New Dictionary(Of String, String) From {{"district", district}, {"page", "1"}}
        Return BuildUrl(overrideValues)
    End Function

    Protected Function ClearDistrictUrl() As String
        Dim overrideValues As New Dictionary(Of String, String) From {{"district", ""}, {"page", "1"}}
        Return BuildUrl(overrideValues)
    End Function

    ' ", {район}" — если он определён для города (см. ResolvedPartAreaName), иначе "".
    Protected Function AreaSuffix() As String
        If String.IsNullOrEmpty(ResolvedPartAreaName) Then
            Return ""
        End If
        Return ", " & H(ResolvedPartAreaName)
    End Function

    ''' <summary>
    ''' Заголовок страницы и h1 (разметка выводит его же): "Поиск гостиниц рядом
    ''' с улицами в Москве" — формулировка владельца. Каталог нужен не сам по себе: человек
    ''' пришёл за жильём и выбирает, рядом с чем его искать, и заголовок говорит об
    ''' этом прямо, вместо прежнего "Улицы в Москве".
    '''
    ''' city_pred в справочнике хранится уже с предлогом ("в Москве"), поэтому он
    ''' подставляется как есть. Не заполнен — остаётся "в городе {название}": громоздко,
    ''' но верно всегда. Нет и названия — заголовок без города вовсе.
    ''' </summary>
    Protected Function GetPageTitle() As String
        If Not String.IsNullOrEmpty(ResolvedCityNamePred) Then
            Return "Поиск гостиниц рядом с улицами " & H(ResolvedCityNamePred) & AreaSuffix()
        End If
        If Not String.IsNullOrEmpty(ResolvedCityName) Then
            Return "Поиск гостиниц рядом с улицами в городе " & H(ResolvedCityName) & AreaSuffix()
        End If
        Return "Поиск гостиниц рядом с улицами"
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
        Dim place As String = "улиц"
        If Not String.IsNullOrEmpty(ResolvedCityNamePred) Then
            place = place & " " & ResolvedCityNamePred
        End If

        Return "Каталог " & place & " — выберите улицу, чтобы посмотреть отели рядом с ней. " &
               "На странице каждого из них — подборка жилья поблизости: цены, отзывы " &
               "и расстояние до места у каждого варианта. " &
               "Если жильё нужно по всему городу, а не рядом с конкретным местом, " &
               "воспользуйтесь формой поиска выше."
    End Function

    ''' <summary>
    ''' Хлебные крошки — тот же формат, что и на Landing.aspx (RenderBreadcrumbs): Главная →
    ''' [Каталог стран → страна → регион, если город привязан к ним в БД] → Город (ссылка) →
    ''' Улицы (текущая страница, без ссылки).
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
        items.Add(New HotelsFormat.BreadcrumbItem("Улицы", ""))

        Return HotelsFormat.RenderBreadcrumbs(items)
    End Function

    Protected Function StreetHref(item As HotelsDb.StreetListItem) As String
        ' H() — UrlSlug только URL-кодирует, не экранирует HTML-спецсимволы (ResolvedCityUrl/
        ' StreetUrl из БД, выводится прямо в href="...").
        Return H("/" & HotelsFormat.UrlSlug(ResolvedCityUrl) & "/" & ResolvedCityId &
            "/street/" & HotelsFormat.UrlSlug(item.StreetUrl) & "/" & item.StreetId)
    End Function
End Class
