Imports System
Imports System.Collections.Generic
Imports System.Globalization
Imports System.Linq
Imports System.Web
Imports HotelsApp

''' <summary>
''' Каталог городов региона: catalog/{country2}/{country_id}/part/{part_url}/{part_id} → список
''' городов (SELECT city, city_id, city2 FROM city WHERE part = @partId) с поиском по названию,
''' сортировкой (А-Я/Я-А), навигацией по первым буквам и пагинацией — тот же приём, что и в
''' каталоге улиц (Streets.aspx). Слева — фильтр по районам региона (z217499.dbo.part_area,
''' WHERE part_id = @partId), сами города при выборе района фильтруются по city.part_area_id
''' (см. HotelsDb.GetCitiesForPart/GetPartAreasForPart). Каждый город ссылается на свой лендинг
''' (/{city2}/{city_id}, см. Landing.aspx). country2/part_url в URL — человекочитаемые слаги для
''' адреса, без сверки с БД (нет подтверждённых колонок-слагов у countries/parts).
''' </summary>
Public Class PartCitiesCatalog
    Inherits System.Web.UI.Page

    ' 10 городов на страницу. Пагинация уже была (OFFSET/FETCH в GetCitiesForPart плюс
    ' номера страниц внизу), так что меняется только размер страницы — ни запрос, ни
    ' разметка не затронуты.
    Private Const PageSize As Integer = 10

    ' Размер "страницы", которым забираем из БД сразу все города региона, прошедшие
    ' фильтр city.count_hotels > 5. Пагинация — уже в памяти (см. Page_Load).
    ' Самый большой регион здесь — больше тысячи городов, предел взят с запасом.
    Private Const AllCitiesPageSize As Integer = 100000

    ' Русский алфавит (Ё вместе с Е, как принято в алфавитных указателях) — тот же список,
    ' что и на Streets.aspx.
    Protected Shared ReadOnly RussianAlphabet As String() = {
        "А", "Б", "В", "Г", "Д", "Е", "Ж", "З", "И", "К", "Л", "М", "Н", "О", "П", "Р", "С", "Т",
        "У", "Ф", "Х", "Ц", "Ч", "Ш", "Щ", "Э", "Ю", "Я"
    }

    ' q/letter/part_area_id/sort/page — в query string, country2/country_id/part_url/part_id
    ' часть канонического пути (CanonicalPath).
    Private Shared ReadOnly StateKeys As String() = {"q", "letter", "part_area_id", "sort", "page"}

    Protected ErrorMessage As String = ""
    Protected ResolvedCountry2 As String = ""
    Protected ResolvedCountryId As Integer = 0
    Protected ResolvedCountryName As String = ""
    Protected ResolvedPartUrl As String = ""
    Protected ResolvedPartId As Integer = 0
    Protected ResolvedPartName As String = ""
    Protected SelectedPartAreaId As Integer = 0

    Protected Cities As New List(Of HotelsDb.PartCityListItem)
    Protected AvailablePartAreas As New List(Of HotelsDb.PartAreaListItem)
    ' Областной центр региона (parts.obl_center) — Nothing, если не указан у региона (см.
    ' HotelsDb.GetRegionalCapitalCity). Показывается отдельной строкой над списком остальных
    ' городов (см. PartCities.aspx) и исключается из самой сетки, чтобы не дублировался.
    Protected RegionalCapitalCity As HotelsDb.PartCityListItem = Nothing
    ' Контур региона (parts.polygon) — "" у регионов без границ в БД, тогда кнопка "Показать
    ' на карте" не выводится (см. HotelsDb.GetPartPolygonJson/PartCities.aspx).
    Protected PartPolygonJson As String = ""
    Protected TotalCount As Integer = 0
    Protected CurrentPageNumber As Integer = 1
    Protected TotalPagesCount As Integer = 1
    Protected HasPrevPage As Boolean = False
    Protected HasNextPage As Boolean = False
    Protected PrevPageUrl As String = "#"
    Protected NextPageUrl As String = "#"

    ' Буквы, на которые реально есть города в этом регионе — остальные в навигации показываются
    ' неактивными (см. GetCityFirstLettersForPart).
    Private AvailableLetterSet As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)

    Protected Sub Page_Load(sender As Object, e As EventArgs) Handles Me.Load
        Dim countryIdRaw As String = Request.QueryString("country_id")
        Dim partIdRaw As String = Request.QueryString("part_id")
        Dim countryId As Integer
        Dim partId As Integer
        If String.IsNullOrEmpty(countryIdRaw) OrElse Not Integer.TryParse(countryIdRaw, countryId) OrElse
           String.IsNullOrEmpty(partIdRaw) OrElse Not Integer.TryParse(partIdRaw, partId) Then
            ErrorMessage = "Не указан country_id или part_id. Откройте страницу как " &
                "PartCities.aspx?country2=kazakhstan&country_id=82&part_url=akmolinskaya-oblast&part_id=1159."
            Return
        End If

        ResolvedCountryId = countryId
        ResolvedCountry2 = If(Request.QueryString("country2"), "")
        ResolvedPartId = partId
        ResolvedPartUrl = If(Request.QueryString("part_url"), "")

        Dim part As HotelsDb.PartListItem = HotelsDb.GetPartById(partId)
        If part Is Nothing Then
            ErrorMessage = "Регион с id=" & partId & " не найден в базе данных."
            Return
        End If
        ResolvedPartName = part.PartName

        ' Адрес приводится к каноническому виду редиректом 301.
        '
        ' Зачем. Правило переписывания принимает ЛЮБОЙ part_url и использует только part_id,
        ' поэтому у одной страницы бесконечно много адресов. В логах сервера это видно прямо:
        ' /catalog/russia/162/part/irkutskaya-oblast/72 и .../part/irkutsk_region/72 — одна и
        ' та же страница по 0,9 секунды каждая, и обходчик исправно качает обе.
        '
        ' Тега canonical для этого мало, и в этом была отдельная беда: он собирался из того же
        ' part_url, что пришёл в запросе, то есть каждый дубль объявлял каноническим САМ СЕБЯ
        ' и ничего не склеивал.
        '
        ' Канонический слаг — Slugify(PartName), ровно так строит ссылки Parts.aspx и все
        ' страницы объектов. Редирект не может увести в никуда: адрес ищется по part_id, а он
        ' остаётся прежним.
        If Not RedirectToCanonicalUrl(part) Then
            Return
        End If
        RegionalCapitalCity = HotelsDb.GetRegionalCapitalCity(partId)
        PartPolygonJson = HotelsDb.GetPartPolygonJson(partId)

        ResolvedCountryName = HotelsDb.GetCountryName(countryId)

        If Not String.IsNullOrEmpty(Q("part_area_id")) Then
            Integer.TryParse(Q("part_area_id"), SelectedPartAreaId)
        End If

        AvailablePartAreas = HotelsDb.GetPartAreasForPart(partId)
        AvailableLetterSet = New HashSet(Of String)(HotelsDb.GetCityFirstLettersForPart(partId), StringComparer.OrdinalIgnoreCase)

        Dim searchQuery As String = Q("q")
        Dim letter As String = Q("letter")
        Dim sortBy As String = CurrentSortKey()

        Dim pageNumber As Integer
        If Not Integer.TryParse(Q("page"), pageNumber) OrElse pageNumber < 1 Then
            pageNumber = 1
        End If

        ' Российские города (bigdata-фид): порог city.count_hotels > 5 и признак
        ' has_fresh_hotels_2_5km = 1 (минимум 5 свежих объектов в радиусе 2,5 км).
        ' SQL уже отбирает города по этим условиям и возвращает count_hotels в
        ' PartCityListItem.HotelCount — им же показываем число на карточке.
        ' Для стран Островка источник выдачи — партнёрский фид, а не bigdata, поэтому
        ' эти условия к ним неприменимы: там показываем только областной центр.
        ' Забираем все города региона и режем на страницы уже здесь, чтобы
        ' "Найдено городов" и пагинация считались по реально видимому списку.
        Dim result As HotelsDb.PartCitiesPageResult =
            HotelsDb.GetCitiesForPart(partId, searchQuery, letter, SelectedPartAreaId, sortBy, 1, AllCitiesPageSize)

        Dim matchingCities As List(Of HotelsDb.PartCityListItem) = result.Items

        If HotelsDb.UsesOstrovokFeed(ResolvedCountryId) Then
            ' Островок (Беларусь, Казахстан, Узбекистан, Грузия и др.): в каталоге городов
            ' региона оставляем ТОЛЬКО областной центр (parts.obl_center). Остальные города
            ' региона не показываем; count_hotels и has_fresh_hotels_2_5km — признаки
            ' bigdata-фида, к Островку не применяются. Без областного центра список пуст.
            AvailablePartAreas = New List(Of HotelsDb.PartAreaListItem)()
            AvailableLetterSet = New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)
            matchingCities = New List(Of HotelsDb.PartCityListItem)()
            If RegionalCapitalCity IsNot Nothing Then
                Dim centerCity As HotelsDb.PartCityListItem = RegionalCapitalCity
                RegionalCapitalCity = Nothing
                Dim centerMatches As Boolean = True
                Dim searchClean As String = If(searchQuery, "").Trim()
                If searchClean.Length > 0 AndAlso
                   centerCity.CityName.IndexOf(searchClean, StringComparison.OrdinalIgnoreCase) < 0 Then
                    centerMatches = False
                End If
                Dim letterClean As String = If(letter, "").Trim()
                If letterClean.Length > 0 AndAlso
                   Not centerCity.CityName.StartsWith(letterClean.Substring(0, 1), StringComparison.OrdinalIgnoreCase) Then
                    centerMatches = False
                End If
                If centerCity.CityName.Length > 0 Then
                    AvailableLetterSet.Add(centerCity.CityName.Substring(0, 1).ToUpperInvariant())
                End If
                If centerMatches Then
                    Dim centerCount As Integer? = HotelsDb.GetCityCountHotels(centerCity.CityId, includeHidden:=True)
                    centerCity.HotelCount = If(centerCount.HasValue, centerCount.Value, 0)
                    matchingCities.Add(centerCity)
                End If
            End If
        ElseIf RegionalCapitalCity IsNot Nothing Then
            ' Российская область: областной центр показывается отдельной строкой над сеткой
            ' и из неё исключается. Его объект кэшируется на часы, поэтому сам счётчик
            ' читаем свежим из city: если count_hotels <= 5 или город скрыт признаком
            ' has_fresh_hotels_2_5km, областной центр тоже не показываем.
            Dim capitalId As Integer = RegionalCapitalCity.CityId
            Dim capitalCount As Integer? = HotelsDb.GetCityCountHotels(capitalId)
            If Not capitalCount.HasValue OrElse capitalCount.Value <= 5 Then
                RegionalCapitalCity = Nothing
            Else
                RegionalCapitalCity.HotelCount = capitalCount.Value
                matchingCities = matchingCities.Where(Function(c) c.CityId <> capitalId).ToList()
            End If
        End If

        ' Считаем и страницы, и "Найдено городов" по тому, что реально видно.
        TotalCount = matchingCities.Count
        TotalPagesCount = Math.Max(1, CInt(Math.Ceiling(TotalCount / CDbl(PageSize))))

        Dim clampedPageNumber As Integer = pageNumber
        If clampedPageNumber > TotalPagesCount Then
            clampedPageNumber = TotalPagesCount
        End If
        If clampedPageNumber < 1 Then
            clampedPageNumber = 1
        End If

        Cities = matchingCities.Skip((clampedPageNumber - 1) * PageSize).Take(PageSize).ToList()

        CurrentPageNumber = clampedPageNumber

        HasPrevPage = (CurrentPageNumber > 1)
        HasNextPage = (CurrentPageNumber < TotalPagesCount)
        PrevPageUrl = PageUrl(CurrentPageNumber - 1)
        NextPageUrl = PageUrl(CurrentPageNumber + 1)
    End Sub

    ' ---- GET-параметры и построение ссылок ----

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

    ''' <summary>
    ''' Заголовок страницы и h1. Та же формулировка, что у остальных каталогов: страница
    ''' нужна не ради списка городов, а ради жилья в них. "В городах региона {название}" —
    ''' название региона остаётся в именительном, как и было: падежной формы у region в
    ''' справочнике нет, а выдумывать её нельзя.
    ''' </summary>
    Protected Function GetPageTitle() As String
        If Not String.IsNullOrEmpty(ResolvedPartName) Then
            Return "Поиск гостиниц в городах региона " & H(ResolvedPartName)
        End If
        Return "Поиск гостиниц в городах региона"
    End Function

    ''' <summary>
    ''' Пояснение под h1 — то же, что у остальных каталогов. Название региона остаётся
    ''' в именительном после слова "региона": падежной формы у регионов в справочнике нет.
    ''' </summary>
    Protected Function GetPageSnippet() As String
        Dim head As String = "Каталог городов региона"
        If Not String.IsNullOrEmpty(ResolvedPartName) Then
            head = head & " " & ResolvedPartName
        End If

        Return head & " — выберите город, чтобы посмотреть отели в нём. " &
               "Внутри города можно спуститься до улицы, метро, района или любого другого " &
               "места и искать жильё рядом с ним. " &
               "Если город уже известен, быстрее найти жильё через форму поиска выше."
    End Function

    Protected Function GetPageDescription() As String
        Return HotelsFormat.PageDescription(GetPageTitle())
    End Function

    ''' <summary>
    ''' Канонический путь каталога городов региона:
    ''' /catalog/{country2}/{country_id}/part/{part_url}/{part_id}.
    ''' </summary>
    ''' <summary>
    ''' Если part_url в адресе не канонический — 301 на правильный адрес. False означает,
    ''' что ответ уже отдан и странице делать нечего.
    '''
    ''' Переносятся все параметры, которые задал человек (поиск, буква, страница, сортировка),
    ''' и отбрасываются четыре, которые подставляет само правило переписывания, — иначе они
    ''' полезли бы в видимый адрес.
    '''
    ''' Редирект только для GET: на POST он превратил бы отправку формы в GET и потерял данные.
    ''' Зацикливания не будет — после перехода слаг совпадёт с каноническим.
    ''' </summary>
    Private Function RedirectToCanonicalUrl(part As HotelsDb.PartListItem) As Boolean
        If Not String.Equals(Request.HttpMethod, "GET", StringComparison.OrdinalIgnoreCase) Then
            Return True
        End If

        Dim canonicalSlug As String = HotelsFormat.Slugify(part.PartName)
        If String.IsNullOrEmpty(canonicalSlug) Then
            Return True
        End If

        If String.Equals(ResolvedPartUrl, canonicalSlug, StringComparison.Ordinal) Then
            Return True
        End If

        Dim target As String = "/catalog/" & HotelsFormat.UrlSlug(ResolvedCountry2) & "/" &
            ResolvedCountryId.ToString(CultureInfo.InvariantCulture) & "/part/" &
            HttpUtility.UrlPathEncode(canonicalSlug) & "/" &
            ResolvedPartId.ToString(CultureInfo.InvariantCulture)

        Dim injected As New HashSet(Of String)(
            {"country2", "country_id", "part_url", "part_id"}, StringComparer.OrdinalIgnoreCase)

        Dim kept As New List(Of String)
        For Each key As String In Request.QueryString.AllKeys
            If String.IsNullOrEmpty(key) OrElse injected.Contains(key) Then
                Continue For
            End If
            kept.Add(HttpUtility.UrlEncode(key) & "=" & HttpUtility.UrlEncode(Request.QueryString(key)))
        Next

        If kept.Count > 0 Then
            target &= "?" & String.Join("&", kept)
        End If

        ' CompleteRequest, а не Response.End: последний бросает ThreadAbortException, и
        ' дальше по коду ничего не выполняется — ни возврат False, ни выход из Page_Load.
        ' Работало бы и так, но исключение на каждый редирект обходчика стоит дороже, чем
        ' честный возврат.
        Response.RedirectPermanent(target, False)
        HttpContext.Current.ApplicationInstance.CompleteRequest()
        Return False
    End Function

    Protected Function CanonicalPath() As String
        ' Слаг берётся из названия региона, а НЕ из адреса запроса. Раньше было наоборот, и
        ' каждый дубль объявлял каноническим сам себя — тег не склеивал ничего. Теперь он
        ' совпадает с тем, куда ведёт редирект (см. RedirectToCanonicalUrl), и остаётся
        ' страховкой для случаев, когда редирект не сработал: POST или пустое название.
        Dim slug As String = HotelsFormat.Slugify(ResolvedPartName)
        If String.IsNullOrEmpty(slug) Then
            slug = HotelsFormat.UrlSlug(ResolvedPartUrl)
        End If

        Return "/catalog/" & HotelsFormat.UrlSlug(ResolvedCountry2) & "/" & ResolvedCountryId &
            "/part/" & slug & "/" & ResolvedPartId
    End Function

    ''' <summary>
    ''' Ссылка на страну (каталог регионов) — /catalog/{country2}/{country_id}.
    ''' </summary>
    Protected Function CountryPath() As String
        Return "/catalog/" & HotelsFormat.UrlSlug(ResolvedCountry2) & "/" & ResolvedCountryId
    End Function

    ''' <summary>
    ''' Ссылка на лендинг города — /{city2}/{city_id} (см. Landing.aspx).
    ''' </summary>
    Protected Function CityHref(item As HotelsDb.PartCityListItem) As String
        ' H() — UrlSlug только URL-кодирует, не экранирует HTML-спецсимволы (CityUrl из БД,
        ' выводится прямо в href="...").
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

    Protected Function DistrictOptionUrl(partAreaId As Integer) As String
        Dim overrideValues As New Dictionary(Of String, String) From {{"part_area_id", partAreaId.ToString()}, {"page", "1"}}
        Return BuildUrl(overrideValues)
    End Function

    Protected Function ClearDistrictUrl() As String
        Dim overrideValues As New Dictionary(Of String, String) From {{"part_area_id", ""}, {"page", "1"}}
        Return BuildUrl(overrideValues)
    End Function

    Protected Function RenderBreadcrumbs() As String
        Dim items As New List(Of HotelsFormat.BreadcrumbItem) From {
            New HotelsFormat.BreadcrumbItem("Главная", "/"),
            New HotelsFormat.BreadcrumbItem("Каталог стран", "/catalog"),
            New HotelsFormat.BreadcrumbItem(ResolvedCountryName, CountryPath()),
            New HotelsFormat.BreadcrumbItem(ResolvedPartName, "")
        }
        Return HotelsFormat.RenderBreadcrumbs(items)
    End Function

    ' ---- Контур региона на карте ----

    ''' <summary>
    ''' Есть ли у региона контур для кнопки "Показать на карте" (см. PartPolygonJson).
    ''' </summary>
    Protected Function HasPartPolygon() As Boolean
        Return Not String.IsNullOrWhiteSpace(PartPolygonJson)
    End Function

    ''' <summary>
    ''' PartPolygonJson как есть (с точностью до Trim), для вставки прямо в инлайновый
    ''' &lt;script&gt; JS-массивом координат — сам разбор вложенности (плоское кольцо или
    ''' массив колец) и переворот пар в [lat,lng] делает JS (см. PartCities.aspx), тут не
    ''' предполагаем заранее конкретную форму. Значение из БД, не пользовательский ввод —
    ''' единственная реальная опасность вставки как есть в &lt;script&gt; — буквальное
    ''' "&lt;/script" внутри строки, ломающее тег; на этот случай отдаём пустой массив вместо
    ''' него. (Раньше тут была белая проверка по regex на набор символов — отбрасывала
    ''' реальные полигоны из-за непредусмотренных символов/пробелов, из-за чего карта
    ''' открывалась без контура.)
    ''' </summary>
    Protected Function PolygonJsArray() As String
        Dim trimmed As String = If(PartPolygonJson, "").Trim()
        If String.IsNullOrEmpty(trimmed) Then
            Return "[]"
        End If
        If trimmed.IndexOf("</script", StringComparison.OrdinalIgnoreCase) >= 0 Then
            Return "[]"
        End If
        Return trimmed
    End Function
End Class
