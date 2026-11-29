Imports System
Imports System.Collections.Generic
Imports System.Globalization
Imports System.Web
Imports HotelsApp

''' <summary>
''' Каталог регионов страны: catalog/{country2}/{country_id} → список регионов
''' (SELECT part, id, part2 FROM parts WHERE country = @countryId), например catalog/kazakhstan/82.
''' Слева — фильтр по федеральным округам страны (z217499.dbo.fed_okrugs, WHERE country =
''' @countryId), сами регионы при выборе округа фильтруются по parts.fed_okrug (см.
''' HotelsDb.GetPartsForCountry/GetFedOkrugsForCountry). Название страны — HotelsDb.GetCountryName
''' (countries.country по id). country2 в URL — человекочитаемый слаг для адреса, без сверки с БД
''' (нет подтверждённой таблицы со слагом страны). Если у страны в parts вообще нет регионов —
''' вместо пустого списка сразу показываются города страны (city.country = @countryId, см.
''' HotelsDb.GetCitiesForCountry), каждый со ссылкой на свой лендинг.
''' Над списком регионов — блок популярных курортов страны со ссылками на лендинги курортных
''' городов (HotelsDb.GetResortCitiesForCountry); для страны без курортов в перечне блока нет.
''' </summary>
Public Class PartsCatalog
    Inherits System.Web.UI.Page

    ' fed_okrug_id — в query string, country2/country_id часть канонического пути (CanonicalPath).
    Private Shared ReadOnly StateKeys As String() = {"fed_okrug_id"}

    Protected ErrorMessage As String = ""
    Protected ResolvedCountry2 As String = ""
    Protected ResolvedCountryId As Integer = 0
    Protected ResolvedCountryName As String = ""
    Protected SelectedFedOkrugId As Integer = 0

    Protected Parts As New List(Of HotelsDb.PartListItem)
    Protected AvailableFedOkrugs As New List(Of HotelsDb.FedOkrugListItem)
    ' Заполняется, только если у страны в parts вообще нет ни одного региона — тогда вместо
    ' пустого списка регионов сразу показываются города страны (см. HotelsDb.GetCitiesForCountry).
    Protected CountryCities As New List(Of HotelsDb.PartCityListItem)
    ' Популярные курорты страны — ссылки на лендинги курортных городов над списком регионов
    ' (см. HotelsDb.GetResortCitiesForCountry). Пусто для стран, у которых курортов в перечне
    ' нет — тогда блока на странице просто не будет.
    Protected ResortCities As New List(Of HotelsDb.PartCityListItem)

    Protected Sub Page_Load(sender As Object, e As EventArgs) Handles Me.Load
        Dim countryIdRaw As String = Request.QueryString("country_id")
        Dim countryId As Integer
        If String.IsNullOrEmpty(countryIdRaw) OrElse Not Integer.TryParse(countryIdRaw, countryId) Then
            ErrorMessage = "Не указан country_id. Откройте страницу как Parts.aspx?country2=kazakhstan&country_id=82."
            Return
        End If

        ResolvedCountryId = countryId
        ResolvedCountry2 = Request.QueryString("country2")
        If ResolvedCountry2 Is Nothing Then
            ResolvedCountry2 = ""
        End If

        ResolvedCountryName = HotelsDb.GetCountryName(countryId)

        If Not String.IsNullOrEmpty(Q("fed_okrug_id")) Then
            Integer.TryParse(Q("fed_okrug_id"), SelectedFedOkrugId)
        End If

        AvailableFedOkrugs = HotelsDb.GetFedOkrugsForCountry(countryId)
        Parts = HotelsDb.GetPartsForCountry(countryId, SelectedFedOkrugId)
        ResortCities = HotelsDb.GetResortCitiesForCountry(countryId)

        If Parts.Count = 0 Then
            CountryCities = HotelsDb.GetCitiesForCountry(countryId)
        End If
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
    ''' Заголовок страницы и h1. Формулировка общая для каталогов: человек пришёл не за
    ''' списком регионов, а за жильём, и выбирает, где его искать. "По регионам", а не
    ''' "рядом с регионами": регион — не точка на карте, а область, внутри которой ищут.
    '''
    ''' Название страны остаётся через двоеточие, как было: падежной формы у стран в
    ''' справочнике нет, а выдумывать её нельзя ("по регионам Россия" — ошибка).
    ''' </summary>
    Protected Function GetPageTitle() As String
        If Not String.IsNullOrEmpty(ResolvedCountryName) Then
            Return "Поиск гостиниц по регионам: " & H(ResolvedCountryName)
        End If
        If Not String.IsNullOrEmpty(ResolvedCountry2) Then
            Return "Поиск гостиниц по регионам: " & H(ResolvedCountry2)
        End If
        Return "Поиск гостиниц по регионам"
    End Function

    ''' <summary>
    ''' Пояснение под h1 — то же, что у остальных каталогов: зачем этот список, что
    ''' будет на следующем шаге и что делать, если город уже известен (форма поиска
    ''' стоит тут же, выше). Название страны в именительном и через запятую: падежной
    ''' формы у стран в справочнике нет.
    ''' </summary>
    Protected Function GetPageSnippet() As String
        Dim head As String = "Каталог регионов"
        If Not String.IsNullOrEmpty(ResolvedCountryName) Then
            head = head & ", " & ResolvedCountryName
        End If

        Return head & " — выберите регион, чтобы посмотреть его города. " &
               "В городе можно спуститься до улицы, метро, района или любого другого " &
               "места и посмотреть отели рядом. " &
               "Если город уже известен, быстрее найти жильё через форму поиска выше."
    End Function

    Protected Function GetPageDescription() As String
        Return HotelsFormat.PageDescription(GetPageTitle())
    End Function

    ''' <summary>
    ''' Канонический путь каталога регионов: /catalog/{country2}/{country_id}.
    ''' </summary>
    Protected Function CanonicalPath() As String
        Return "/catalog/" & HotelsFormat.UrlSlug(ResolvedCountry2) & "/" & ResolvedCountryId
    End Function

    ''' <summary>
    ''' Ссылка на каталог городов региона — /catalog/{country2}/{country_id}/part/{part_url}/{part_id}
    ''' (см. PartCities.aspx). У parts нет своей колонки-слага, поэтому part_url строится из
    ''' названия региона через HotelsFormat.Slugify — сама ссылка при заходе ищет регион по
    ''' part_id, так что точное совпадение слага не требуется.
    ''' </summary>
    Protected Function PartHref(item As HotelsDb.PartListItem) As String
        ' H() — UrlSlug/UrlPathEncode только URL-кодируют, не экранируют HTML-спецсимволы
        ' (PartName/CanonicalPath из БД, выводится прямо в href="...").
        Return H(CanonicalPath() & "/part/" & HttpUtility.UrlPathEncode(HotelsFormat.Slugify(item.PartName)) & "/" & item.PartId)
    End Function

    ''' <summary>
    ''' Ссылка на лендинг города — /{city2}/{city_id} (см. Landing.aspx). Используется, когда
    ''' у страны нет регионов и вместо них показываются сразу города (CountryCities).
    ''' </summary>
    Protected Function CityHref(item As HotelsDb.PartCityListItem) As String
        Return H("/" & HotelsFormat.UrlSlug(item.CityUrl) & "/" & item.CityId)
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

    ''' <summary>
    ''' Ссылка на текущую страницу с фильтром по федеральному округу (fed_okrug_id).
    ''' </summary>
    Protected Function FedOkrugOptionUrl(fedOkrugId As Integer) As String
        Dim overrideValues As New Dictionary(Of String, String) From {{"fed_okrug_id", fedOkrugId.ToString()}}
        Return BuildUrl(overrideValues)
    End Function

    Protected Function ClearFedOkrugUrl() As String
        Dim overrideValues As New Dictionary(Of String, String) From {{"fed_okrug_id", ""}}
        Return BuildUrl(overrideValues)
    End Function

    Protected Function RenderBreadcrumbs() As String
        Dim countryLabel As String = If(String.IsNullOrEmpty(ResolvedCountryName), ResolvedCountry2, ResolvedCountryName)
        Dim items As New List(Of HotelsFormat.BreadcrumbItem) From {
            New HotelsFormat.BreadcrumbItem("Главная", "/"),
            New HotelsFormat.BreadcrumbItem("Каталог стран", "/catalog"),
            New HotelsFormat.BreadcrumbItem(countryLabel, "")
        }
        Return HotelsFormat.RenderBreadcrumbs(items)
    End Function
End Class
