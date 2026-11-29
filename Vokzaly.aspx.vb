Imports System
Imports System.Collections.Generic
Imports System.Globalization
Imports System.Web
Imports HotelsApp

''' <summary>
''' Каталог ЖД вокзалов города: /{city2}/{city_id}/vokzal → список вокзалов (таблица vok,
''' vok_type=1), без поиска/пагинации (станций в городе обычно единицы, см.
''' HotelsDb.GetVokzalsForCity) — проще, чем Streets.aspx, ближе к Countries.aspx. Каждый
''' вокзал ссылается на свой лендинг (/{city2}/{city_id}/vokzal/{vok2}/{vok_id}, см.
''' Landing.aspx).
''' </summary>
Public Class VokzalyCatalog
    Inherits System.Web.UI.Page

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

    Protected Vokzaly As New List(Of HotelsDb.VokzalListItem)

    Protected Sub Page_Load(sender As Object, e As EventArgs) Handles Me.Load
        Dim cityIdRaw As String = Q("s_city")
        Dim cityId As Integer
        If String.IsNullOrEmpty(cityIdRaw) OrElse Not Integer.TryParse(cityIdRaw, cityId) Then
            ErrorMessage = "Не указан s_city. Откройте страницу как Vokzaly.aspx?s_city=1."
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

        ' Канонический URL — та же проверка, что и в Streets.aspx.vb.
        Dim urlCity2 As String = Q("city2")
        Dim urlCityId As String = Q("s_city")
        If (Not String.IsNullOrEmpty(urlCity2) AndAlso Not String.Equals(urlCity2, HotelsFormat.UrlSlug(ResolvedCityUrl), StringComparison.Ordinal)) OrElse
           (Not String.IsNullOrEmpty(urlCityId) AndAlso urlCityId <> ResolvedCityId.ToString(CultureInfo.InvariantCulture)) Then
            Response.RedirectPermanent(CanonicalPath(), True)
            Return
        End If

        Vokzaly = HotelsDb.GetVokzalsForCity(cityId)
    End Sub

    Protected Function Q(key As String) As String
        Dim v As String = Request.QueryString(key)
        If v Is Nothing Then
            Return ""
        End If
        Return v
    End Function

    Protected Function H(value As Object) As String
        Return HotelsFormat.H(value)
    End Function

    ''' <summary>
    ''' Канонический путь каталога: /{city2}/{city_id}/vokzal. См. Streets.aspx.CanonicalPath()
    ''' за тем же паттерном.
    ''' </summary>
    Protected Function CanonicalPath() As String
        Return "/" & HotelsFormat.UrlSlug(ResolvedCityUrl) & "/" & ResolvedCityId & "/vokzal"
    End Function

    Protected Function AreaSuffix() As String
        If String.IsNullOrEmpty(ResolvedPartAreaName) Then
            Return ""
        End If
        Return ", " & H(ResolvedPartAreaName)
    End Function

    ''' <summary>
    ''' Заголовок страницы и h1 (разметка выводит его же): "Поиск гостиниц рядом
    ''' с ЖД вокзалами в Москве" — формулировка владельца. Каталог нужен не сам по себе: человек
    ''' пришёл за жильём и выбирает, рядом с чем его искать, и заголовок говорит об
    ''' этом прямо, вместо прежнего "ЖД вокзалы в Москве".
    '''
    ''' city_pred в справочнике хранится уже с предлогом ("в Москве"), поэтому он
    ''' подставляется как есть. Не заполнен — остаётся "в городе {название}": громоздко,
    ''' но верно всегда. Нет и названия — заголовок без города вовсе.
    ''' </summary>
    Protected Function GetPageTitle() As String
        If Not String.IsNullOrEmpty(ResolvedCityNamePred) Then
            Return "Поиск гостиниц рядом с ЖД вокзалами " & H(ResolvedCityNamePred) & AreaSuffix()
        End If
        If Not String.IsNullOrEmpty(ResolvedCityName) Then
            Return "Поиск гостиниц рядом с ЖД вокзалами в городе " & H(ResolvedCityName) & AreaSuffix()
        End If
        Return "Поиск гостиниц рядом с ЖД вокзалами"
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
        Dim place As String = "ЖД вокзалов"
        If Not String.IsNullOrEmpty(ResolvedCityNamePred) Then
            place = place & " " & ResolvedCityNamePred
        End If

        Return "Каталог " & place & " — выберите вокзал, чтобы посмотреть отели рядом с ним. " &
               "На странице каждого из них — подборка жилья поблизости: цены, отзывы " &
               "и расстояние до места у каждого варианта. " &
               "Если жильё нужно по всему городу, а не рядом с конкретным местом, " &
               "воспользуйтесь формой поиска выше."
    End Function

    ''' <summary>
    ''' Хлебные крошки — тот же формат, что и на Streets.aspx: Главная → [Каталог стран →
    ''' страна → регион] → Город (ссылка) → Вокзалы (текущая страница, без ссылки).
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
        items.Add(New HotelsFormat.BreadcrumbItem("Вокзалы", ""))

        Return HotelsFormat.RenderBreadcrumbs(items)
    End Function

    Protected Function VokzalHref(item As HotelsDb.VokzalListItem) As String
        ' H() — UrlSlug только URL-кодирует, не экранирует HTML-спецсимволы (ResolvedCityUrl/
        ' VokUrl из БД, выводится прямо в href="...").
        Return H("/" & HotelsFormat.UrlSlug(ResolvedCityUrl) & "/" & ResolvedCityId &
            "/vokzal/" & HotelsFormat.UrlSlug(item.VokUrl) & "/" & item.VokId)
    End Function
End Class
