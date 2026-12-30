Imports System
Imports System.Collections.Generic
Imports System.Globalization
Imports System.Linq
Imports System.Web
Imports HotelsApp

''' <summary>
''' Переиспользуемая строка поиска отелей через Яндекс Путешествия ("Куда поедете? / даты / гости").
''' Вставляется на любую страницу через:
'''   &lt;%@ Register Src="~/SearchForm.ascx" TagPrefix="uc" TagName="SearchForm" %&gt;
'''   &lt;uc:SearchForm runat="server" /&gt;
''' Отправляет данные методом GET на /online (Search_yandex.aspx) — сама логика поиска
''' и результаты там.
''' </summary>
Public Class SearchForm
    Inherits System.Web.UI.UserControl

    ''' <summary>
    ''' Страница, на которую отправляется форма поиска. Можно поменять здесь, если файл переименуют.
    ''' </summary>
    ' Абсолютный (root-relative) friendly-URL /online (см. web.config, rewrite на
    ' Search_yandex.aspx) — контрол встраивается и на Landing.aspx, которая открывается
    ' по pretty URL (/{city2}/{city_id}/street/{street_url}/{street_id}); там относительный
    ' "Search_yandex.aspx" резолвился бы в тот же каталог и вёл на 404.
    Public Const TargetPage As String = "/online"

    ''' <summary>
    ''' Значения, которые форма должна пронести через отправку скрытыми полями. Страница
    ''' поиска кладёт сюда текущие фильтры и сортировку: без этого новый поиск (сменили даты
    ''' или город) сбрасывал бы всё, что человек уже выбрал слева.
    '''
    ''' Имя-значение, а не готовая строка запроса: форма отправляется POST, и значения едут
    ''' полями, а не в адресе (см. комментарий у тега form в SearchForm.ascx).
    ''' </summary>
    Public Property CarriedFields As New List(Of KeyValuePair(Of String, String))

    ''' <summary>
    ''' Выбранное место (метро/район/пляж) — тоже скрытыми полями, но отдельным списком от
    ''' CarriedFields: эти значения привязаны к конкретному городу (в адресе едет числовой id
    ''' из его справочника), и при смене места поиска их надо обнулять, а звёзды и сортировку
    ''' из CarriedFields — нет. Поля помечаются в разметке data-ya-location-filter, по нему их
    ''' и чистит скрипт формы вместе с координатами (см. yaClearSearchCoords в search-form.js).
    ''' </summary>
    Public Property CarriedLocationFields As New List(Of KeyValuePair(Of String, String))

    ''' <summary>
    ''' Название города по умолчанию для поля "Куда поедете?" (если yq в URL ещё нет) —
    ''' например, вызывающая страница может передать сюда город, определённый по street_id.
    ''' </summary>
    Public Property DefaultCityName As String = ""

    ''' <summary>
    ''' Название улицы/локации (если известна, например по street_id) — показывается
    ''' подстрокой под городом в поле "Куда поедете?", для уточнения места поиска.
    ''' </summary>
    Public Property DefaultLocationName As String = ""

    ''' <summary>
    ''' Координаты по умолчанию (центр города/улицы) — например, на Landing.aspx их знает сама
    ''' страница (GetCityCenter/GetStreetCoordinatesWithCity), а в query string этой страницы их
    ''' нет (там city2/s_city, а не lat/lng). Без этих значений скрытые поля lat/lng формы
    ''' оставались бы пустыми при первой отправке (пока пользователь явно не искал), и клик
    ''' "Найти" на городской странице уходил бы вообще без координат и без yq.
    ''' </summary>
    Public Property DefaultLat As String = ""
    Public Property DefaultLng As String = ""

    ''' <summary>
    ''' Радиус поиска по умолчанию (км), если в URL его ещё нет — например, Landing.aspx
    ''' задаёт здесь более широкий радиус для лендинга на весь город (мало отелей у самого
    ''' центра). Пусто — используется общий дефолт "10" прямо в разметке.
    ''' </summary>
    Public Property DefaultRadius As String = ""

    ''' <summary>
    ''' Готовая строка-описание места целиком (например "центр Москвы" на лендинге города,
    ''' где нет конкретной улицы) — если задана, используется вместо склейки
    ''' DefaultCityName+DefaultLocationName и передаётся дальше при отправке формы (см. hidden
    ''' поле "loc"), чтобы на /online описание места не терялось (там своего city_id уже нет —
    ''' только резолвленные из Landing.aspx координаты).
    ''' </summary>
    Public Property DefaultDestinationText As String = ""

    ''' <summary>
    ''' Сутки и гости, которые форма должна показать, когда их нет в адресе страницы.
    '''
    ''' Страница гостиницы передаёт сутки из cookie stay (HotelRoomsBlock.ResolveRequestStay),
    ''' а лендинг — число взрослых, для которого рассчитаны цены карточек. Форме разбирать
    ''' эти источники не нужно: она получает готовые значения, адрес страницы приоритетнее.
    '''
    ''' Пусто — прежнее поведение: сегодня, завтра и двое гостей.
    ''' </summary>
    Public Property DefaultCheckIn As String = ""
    Public Property DefaultCheckOut As String = ""
    Public Property DefaultAdultsCount As String = ""

    ''' <summary>
    ''' Гостиница, со страницы которой человек ищет: уедет скрытым полем top_hotel, и выдача
    ''' поставит её первой (см. PinTopHotel в Search_yandex.aspx.vb). Пусто — поля нет вовсе.
    ''' </summary>
    Public Property TopHotelId As String = ""

    ''' <summary>
    ''' Значение поля формы: сначала адрес страницы, потом то, что передала страница, потом
    ''' общее значение по умолчанию.
    ''' </summary>
    Protected Function StayValue(key As String, fallback As String, pageDefault As String) As String
        Dim fromQuery As String = Q(key)
        If Not String.IsNullOrEmpty(fromQuery) Then
            Return HttpUtility.HtmlEncode(fromQuery)
        End If

        If Not String.IsNullOrEmpty(pageDefault) Then
            Return HttpUtility.HtmlEncode(pageDefault)
        End If

        Return HttpUtility.HtmlEncode(fallback)
    End Function

    ''' <summary>
    ''' Город и локация (улица) — в одну строку через запятую: "Москва, ул. Тверская".
    ''' Если локация не известна — просто город. DefaultDestinationText, если задан, — в приоритете.
    ''' </summary>
    Protected Function GetDestinationWithLocation() As String
        If Not String.IsNullOrEmpty(DefaultDestinationText) Then
            Return DefaultDestinationText
        End If
        If String.IsNullOrEmpty(DefaultLocationName) Then
            Return DefaultCityName
        End If
        If String.IsNullOrEmpty(DefaultCityName) Then
            Return DefaultLocationName
        End If
        Return DefaultCityName & ", " & DefaultLocationName
    End Function

    Protected Sub Page_Load(sender As Object, e As EventArgs) Handles Me.Load
    End Sub

    ''' <summary>
    ''' Безопасно читает GET-параметр текущего запроса. Возвращает "" вместо Nothing.
    ''' </summary>
    Protected Function Q(key As String) As String
        Dim v As String = Request.QueryString(key)
        If v Is Nothing Then
            Return ""
        End If
        Return v
    End Function

    ''' <summary>
    ''' То же самое, но с HTML-кодированием — для безопасной вставки в value="..." атрибуты.
    ''' </summary>
    Protected Function QH(key As String, Optional defaultValue As String = "") As String
        Dim v As String = Q(key)
        If String.IsNullOrEmpty(v) Then
            v = defaultValue
        End If
        Return HttpUtility.HtmlEncode(v)
    End Function

    ''' <summary>
    ''' Короткая сводка текущего поиска для компактной кнопки на мобильном — например
    ''' «Москва · 1–2 окт · 2 гостя». Показывает только то, что реально известно (город может
    ''' быть не указан явно, а браться из DefaultCityName — определён по street_id и т.п.).
    ''' Если вообще ничего не известно — возвращает "" (тогда показывается общая подпись-плейсхолдер).
    ''' </summary>
    ''' <summary>
    ''' Главная строка компактной кнопки — только город/локация (жирным, крупно), как "Батуми: жильё"
    ''' у Airbnb. Возвращает "", если ничего не известно (тогда показывается плейсхолдер).
    ''' </summary>
    Protected Function GetCompactSummaryMain() As String
        If String.IsNullOrEmpty(Q("yq")) AndAlso Not String.IsNullOrEmpty(DefaultDestinationText) Then
            Return DefaultDestinationText
        End If

        Dim destination As String = Q("yq")
        If String.IsNullOrEmpty(destination) Then
            destination = DefaultCityName
        End If

        If String.IsNullOrEmpty(Q("yq")) AndAlso Not String.IsNullOrEmpty(DefaultLocationName) Then
            If String.IsNullOrEmpty(destination) Then
                Return DefaultLocationName
            End If
            Return destination & ", " & DefaultLocationName
        End If

        Return destination
    End Function

    ''' <summary>
    ''' Подстрока компактной кнопки — даты и число гостей (серым, мельче), например «9–11 сент. · 2 гостя».
    ''' </summary>
    Protected Function GetCompactSummarySub() As String
        Dim parts As New List(Of String)()

        ' До первой реальной отправки формы checkin/checkout/adults ещё нет в URL — берём те же
        ' значения по умолчанию, что подставляются в сами поля формы (см. ниже в разметке),
        ' чтобы кнопка сразу показывала полную сводку, а не только город.
        Dim datesPart As String = FormatCompactDates(GetInitialCheckIn(), GetInitialCheckOut())
        If Not String.IsNullOrEmpty(datesPart) Then
            parts.Add(datesPart)
        End If

        ' Сводка на компактной кнопке должна называть то же число, что стоит в полях формы:
        ' сначала адрес, потом переданное страницей (DefaultAdultsCount), и только потом общее
        ' значение. Иначе на странице гостиницы кнопка обещала бы двоих, а уходил бы один.
        Dim adultsNum As Integer = GetInitialAdultsCount()

        Dim childrenCount As Integer = GetChildrenCount(Q("children_ages"))
        Dim guestsTotal As Integer = adultsNum + childrenCount
        parts.Add(FormatGuestsShort(guestsTotal))

        Return String.Join(" · ", parts)
    End Function

    ''' <summary>
    ''' Полная сводка одной строкой (используется, например, в заголовке вкладки браузера) —
    ''' главная строка + подстрока через " · ".
    ''' </summary>
    Protected Function GetCompactSummary() As String
        Dim mainPart As String = GetCompactSummaryMain()
        Dim subPart As String = GetCompactSummarySub()

        If String.IsNullOrEmpty(mainPart) Then
            Return subPart
        End If
        If String.IsNullOrEmpty(subPart) Then
            Return mainPart
        End If
        Return mainPart & " · " & subPart
    End Function

    ''' <summary>
    ''' Возрасты детей из скрытого поля children_ages ("5,10") в число детей.
    ''' </summary>
    Protected Function GetChildrenCount(childrenAges As String) As Integer
        If String.IsNullOrWhiteSpace(childrenAges) Then
            Return 0
        End If
        Return childrenAges.Split(","c).Where(Function(a) Not String.IsNullOrWhiteSpace(a)).Count()
    End Function

    ''' <summary>
    ''' Текст поля "Гости" — «2 взрослых» или «2 взрослых, 1 ребёнок», с правильным склонением.
    ''' </summary>
    Protected Function FormatGuestsDisplay(adultsStr As String, childrenAges As String) As String
        Dim adultsNum As Integer
        If Not Integer.TryParse(adultsStr, adultsNum) OrElse adultsNum <= 0 Then
            adultsNum = 2
        End If

        Dim result As String = FormatAdultsWord(adultsNum)

        Dim childrenCount As Integer = GetChildrenCount(childrenAges)
        If childrenCount > 0 Then
            result &= ", " & FormatChildrenWord(childrenCount)
        End If

        Return result
    End Function

    Private Function FormatAdultsWord(count As Integer) As String
        Dim word As String
        Dim mod100 As Integer = count Mod 100
        Dim mod10 As Integer = count Mod 10
        If mod100 >= 11 AndAlso mod100 <= 14 Then
            word = "взрослых"
        ElseIf mod10 = 1 Then
            word = "взрослый"
        ElseIf mod10 >= 2 AndAlso mod10 <= 4 Then
            word = "взрослых"
        Else
            word = "взрослых"
        End If
        Return count & " " & word
    End Function

    Private Function FormatChildrenWord(count As Integer) As String
        Dim word As String
        Dim mod100 As Integer = count Mod 100
        Dim mod10 As Integer = count Mod 10
        If mod100 >= 11 AndAlso mod100 <= 14 Then
            word = "детей"
        ElseIf mod10 = 1 Then
            word = "ребёнок"
        ElseIf mod10 >= 2 AndAlso mod10 <= 4 Then
            word = "ребёнка"
        Else
            word = "детей"
        End If
        Return count & " " & word
    End Function

    Private Function GetInitialCheckIn() As String
        Return HttpUtility.HtmlDecode(StayValue("checkin", DateTime.Today.ToString("yyyy-MM-dd"), DefaultCheckIn))
    End Function

    Private Function GetInitialCheckOut() As String
        Return HttpUtility.HtmlDecode(StayValue("checkout", DateTime.Today.AddDays(1).ToString("yyyy-MM-dd"), DefaultCheckOut))
    End Function

    ''' <summary>Одно число взрослых для скрытого поля, подписи и стартового значения степпера.</summary>
    Protected Function GetInitialAdultsCount() As Integer
        Dim adults As String = HttpUtility.HtmlDecode(StayValue("adults", "2", DefaultAdultsCount))
        Dim adultsNum As Integer
        If Integer.TryParse(adults, adultsNum) AndAlso adultsNum > 0 Then
            Return adultsNum
        End If
        Return 2
    End Function

    ''' <summary>Тот же текст, что yaUpdateDisplay в search-form.js, но уже в серверном HTML.</summary>
    Protected Function GetInitialDateDisplay() As String
        Dim checkInDate As DateTime
        Dim checkOutDate As DateTime
        Dim hasIn As Boolean = DateTime.TryParse(GetInitialCheckIn(), CultureInfo.InvariantCulture, DateTimeStyles.None, checkInDate)
        Dim hasOut As Boolean = DateTime.TryParse(GetInitialCheckOut(), CultureInfo.InvariantCulture, DateTimeStyles.None, checkOutDate)
        If Not hasIn Then Return "Когда едем?"

        Dim monthNamesShort As String() = {"янв.", "февр.", "марта", "апр.", "мая", "июня", "июля", "авг.", "сент.", "окт.", "нояб.", "дек."}
        If hasOut Then
            If checkInDate.Year = checkOutDate.Year AndAlso checkInDate.Month = checkOutDate.Month Then
                Return checkInDate.Day & " – " & checkOutDate.Day & " " & monthNamesShort(checkInDate.Month - 1)
            End If
            Return checkInDate.Day & " " & monthNamesShort(checkInDate.Month - 1) & " – " &
                   checkOutDate.Day & " " & monthNamesShort(checkOutDate.Month - 1)
        End If
        Return checkInDate.Day & " " & monthNamesShort(checkInDate.Month - 1) & " – …"
    End Function

    ''' <summary>
    ''' Даты в коротком виде для сводки: «1–2 окт.» (один месяц) или «30 сент. – 2 окт.» (разные
    ''' месяцы). Возвращает "", если хотя бы одна из дат не заполнена или не распознана.
    ''' </summary>
    Private Function FormatCompactDates(checkIn As String, checkOut As String) As String
        If String.IsNullOrEmpty(checkIn) OrElse String.IsNullOrEmpty(checkOut) Then
            Return ""
        End If

        Dim checkInDate As DateTime
        Dim checkOutDate As DateTime
        If Not DateTime.TryParse(checkIn, CultureInfo.InvariantCulture, DateTimeStyles.None, checkInDate) OrElse
           Not DateTime.TryParse(checkOut, CultureInfo.InvariantCulture, DateTimeStyles.None, checkOutDate) Then
            Return ""
        End If

        Dim monthNamesShort As String() = {"янв.", "февр.", "марта", "апр.", "мая", "июня", "июля", "авг.", "сент.", "окт.", "нояб.", "дек."}

        If checkInDate.Month = checkOutDate.Month AndAlso checkInDate.Year = checkOutDate.Year Then
            Return checkInDate.Day & "–" & checkOutDate.Day & " " & monthNamesShort(checkInDate.Month - 1)
        End If

        Return checkInDate.Day & " " & monthNamesShort(checkInDate.Month - 1) & " – " &
               checkOutDate.Day & " " & monthNamesShort(checkOutDate.Month - 1)
    End Function

    ''' <summary>
    ''' Короткая форма "N гостя/гостей" для сводки (без слова "гость" при N=1 — просто "1 гость").
    ''' </summary>
    Private Function FormatGuestsShort(count As Integer) As String
        Dim word As String
        Dim mod100 As Integer = count Mod 100
        Dim mod10 As Integer = count Mod 10

        If mod100 >= 11 AndAlso mod100 <= 14 Then
            word = "гостей"
        ElseIf mod10 = 1 Then
            word = "гость"
        ElseIf mod10 >= 2 AndAlso mod10 <= 4 Then
            word = "гостя"
        Else
            word = "гостей"
        End If

        Return count & " " & word
    End Function

End Class
