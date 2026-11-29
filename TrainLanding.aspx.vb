Imports System
Imports System.Collections.Generic
Imports System.Globalization
Imports System.Linq
Imports System.Web
Imports HotelsApp

''' <summary>
''' Лендинг "ж/д билеты из города в город" — адрес вида /volgograd/33/train-ticket-to-anadyr
''' (правило Rewrites_train_ticket в web.config). Город отправления берётся из адреса по
''' city_id, город прибытия — по имени в адресе (city.city2).
'''
''' Страница показывает расписание поездов на выбранный день (Яндекс.Расписания, тот же
''' YandexRaspClient, что и /rasp) и уводит покупать билет на Яндекс Путешествия. Своей
''' продажи билетов нет, и это единственное честное действие, которое можно предложить.
'''
''' Выдачу рисует общий контрол RaspResults.ascx — карточка одна и та же, что на /rasp.
''' </summary>
Public Class TrainLandingPage
    Inherits System.Web.UI.Page

    ''' <summary>На сколько дней вперёд пускаем выбор даты.</summary>
    Private Const MaxDaysAhead As Integer = 30

    ''' <summary>Сколько дней показывать в полоске дат.</summary>
    Private Const DateStripLength As Integer = 5

    Protected FromCity As GeoPoint = Nothing
    Protected ToCity As GeoPoint = Nothing
    Protected ScheduleDate As Date = Date.Today
    Protected Segments As New List(Of RaspSegment)
    Protected ErrorMessage As String = ""

    Protected Sub Page_Load(sender As Object, e As EventArgs) Handles Me.Load
        Dim fromCityId As Integer
        Integer.TryParse(Q("s_city"), fromCityId)

        If fromCityId > 0 Then
            FromCity = HotelsDb.GetCityCenter(fromCityId)
        End If

        Dim toCityId As Integer = HotelsDb.FindCityIdByUrlSlug(Q("to"))
        If toCityId > 0 Then
            ToCity = HotelsDb.GetCityCenter(toCityId)
        End If

        ' Города нет — страницы нет. 404 честнее, чем красивый пустой лендинг.
        If FromCity Is Nothing OrElse ToCity Is Nothing OrElse FromCity.CityId = ToCity.CityId Then
            Response.StatusCode = 404
            Return
        End If

        ' Имена городов в адресе должны совпадать со справочником, иначе на одну страницу
        ' ведёт сколько угодно адресов. Разошлось — уводим на правильный, один раз и навсегда.
        ' Сравниваем то, что выхватило правило перезаписи (city2/to), а не Request.Path: после
        ' перезаписи там уже имя файла, а не адрес, по которому пришли.
        If Not String.Equals(Q("city2"), HotelsFormat.UrlSlug(FromCity.CityUrlSlug), StringComparison.Ordinal) OrElse
           Not String.Equals(Q("to"), HotelsFormat.UrlSlug(ToCity.CityUrlSlug), StringComparison.Ordinal) Then
            Response.RedirectPermanent(CanonicalPath(), True)
            Return
        End If

        ScheduleDate = ReadScheduleDate()
        FillSearchBar()

        If Not YandexRaspClient.IsConfigured Then
            ErrorMessage = "Расписание временно недоступно."
            Return
        End If

        Dim client As New YandexRaspClient()
        Dim fromCode As String = client.GetSettlementCode(FromCity.Latitude, FromCity.Longitude)
        Dim toCode As String = client.GetSettlementCode(ToCity.Latitude, ToCity.Longitude)

        If Not String.IsNullOrEmpty(fromCode) AndAlso Not String.IsNullOrEmpty(toCode) Then
            Segments = client.SearchRoutes(fromCode, toCode, ScheduleDate, "train")
        End If

        RouteResults.Segments = Segments
        RouteResults.Title = ""
        RouteResults.BuyUrl = BuyUrl()
        RouteResults.EmptyText = "Прямых поездов на " & RaspFormat.DayAndMonth(ScheduleDate) &
            " не нашлось. Посмотрите соседние дни — расписание у дальних поездов не ежедневное."
    End Sub

    ''' <summary>
    ''' Полоса поиска над страницей: города уже вписаны, дата — выбранная. Отправляется она
    ''' в /rasp, где есть и другие виды транспорта, и станции.
    ''' </summary>
    Private Sub FillSearchBar()
        SearchBar.FromValue = FromCity.CityName
        SearchBar.FromId = FromCity.CityId.ToString(CultureInfo.InvariantCulture)
        SearchBar.ToValue = ToCity.CityName
        SearchBar.ToId = ToCity.CityId.ToString(CultureInfo.InvariantCulture)
        SearchBar.DateValue = ScheduleDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
        SearchBar.MinDateValue = Date.Today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
        SearchBar.MaxDateValue = Date.Today.AddDays(MaxDaysAhead).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
        SearchBar.ToPlaceholder = "Город"
        SearchBar.SwapUrl = ReversePath()

        ' Кнопка ведёт к партнёру, а не отправляет форму: своего поиска рейсов у нас
        ' больше нет, /rasp отдаёт редирект на главную (см. web.config).
        SearchBar.SubmitUrl = TravelLinks.TrainsSearchUrl()
    End Sub

    ''' <summary>Этот же маршрут наоборот — свой лендинг, а не поиск.</summary>
    Protected Function ReversePath() As String
        Dim path As String = "/" & HotelsFormat.UrlSlug(ToCity.CityUrlSlug) & "/" &
                             ToCity.CityId.ToString(CultureInfo.InvariantCulture) &
                             "/train-ticket-to-" & HotelsFormat.UrlSlug(FromCity.CityUrlSlug)

        If ScheduleDate = Date.Today Then
            Return path
        End If
        Return path & "?date=" & ScheduleDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
    End Function

    ''' <summary>Адрес этой страницы, каким он должен быть: /{city2}/{city_id}/train-ticket-to-{city2}.</summary>
    Protected Function CanonicalPath() As String
        Return "/" & HotelsFormat.UrlSlug(FromCity.CityUrlSlug) & "/" &
               FromCity.CityId.ToString(CultureInfo.InvariantCulture) &
               "/train-ticket-to-" & HotelsFormat.UrlSlug(ToCity.CityUrlSlug)
    End Function

    Private Function ReadScheduleDate() As Date
        Dim parsed As Date
        If Not Date.TryParseExact(Q("date"), "yyyy-MM-dd", CultureInfo.InvariantCulture,
                                  DateTimeStyles.None, parsed) Then
            Return Date.Today
        End If

        If parsed < Date.Today Then
            Return Date.Today
        End If
        If parsed > Date.Today.AddDays(MaxDaysAhead) Then
            Return Date.Today.AddDays(MaxDaysAhead)
        End If
        Return parsed
    End Function

    Protected Function Q(key As String) As String
        Dim value As String = Request.QueryString(key)
        If value Is Nothing Then
            Return ""
        End If
        Return value
    End Function

    Protected Function H(value As Object) As String
        Return HttpUtility.HtmlEncode(If(value, "").ToString())
    End Function

    ''' <summary>Ссылка на покупку билета на Яндекс Путешествиях по этому маршруту и дате.</summary>
    Protected Function BuyUrl() As String
        Return TravelLinks.TrainsUrl(FromCity.CityName, ToCity.CityName, ScheduleDate)
    End Function

    ''' <summary>Полоска дат: пять дней подряд, среди них выбранный.</summary>
    Protected Function DateStripDays() As List(Of Date)
        Dim lastAllowed As Date = Date.Today.AddDays(MaxDaysAhead)
        Dim start As Date = ScheduleDate.AddDays(-1)

        If start < Date.Today Then
            start = Date.Today
        End If
        If start.AddDays(DateStripLength - 1) > lastAllowed Then
            start = lastAllowed.AddDays(-(DateStripLength - 1))
        End If
        If start < Date.Today Then
            start = Date.Today
        End If

        Dim days As New List(Of Date)
        For offset As Integer = 0 To DateStripLength - 1
            Dim day As Date = start.AddDays(offset)
            If day > lastAllowed Then
                Exit For
            End If
            days.Add(day)
        Next
        Return days
    End Function

    Protected Function DateUrl(value As Date) As String
        If value = Date.Today Then
            Return CanonicalPath()
        End If
        Return CanonicalPath() & "?date=" & value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
    End Function

    Protected Function IsScheduleDate(value As Date) As Boolean
        Return value = ScheduleDate
    End Function

    Protected Function FormatDateChip(value As Date) As String
        Return RaspFormat.DateChip(value)
    End Function

    ''' <summary>
    ''' Адрес поиска рейсов у партнёра. Раньше вёл на наш /rasp с уже заполненными
    ''' городами, но /rasp теперь отдаёт редирект на главную, и ссылка приводила бы
    ''' человека не туда.
    '''
    ''' Маршрут в адрес не подставляется. Подставить его есть чем — TravelLinks.TrainsUrl
    ''' делает ровно это, и кнопки в карточках рейсов им и пользуются. Здесь ссылка
    ''' называется "другие дни и виды транспорта", то есть ведёт искать ЗАНОВО, и
    ''' заранее вписанный маршрут этому мешал бы.
    ''' </summary>
    Protected Function RaspSearchUrl() As String
        Return TravelLinks.TrainsSearchUrl()
    End Function

    ''' <summary>Адрес лендинга гостиниц города — то, ради чего сайт и существует.</summary>
    Protected Function CityHotelsUrl(city As GeoPoint) As String
        Return "/" & HotelsFormat.UrlSlug(city.CityUrlSlug) & "/" & city.CityId.ToString(CultureInfo.InvariantCulture)
    End Function

    ''' <summary>"в Анадыре" — предложный падеж из справочника, если он там есть.</summary>
    Protected Function CityIn(city As GeoPoint) As String
        If city Is Nothing Then
            Return ""
        End If
        If Not String.IsNullOrEmpty(city.CityNamePrepositional) Then
            Return "в " & city.CityNamePrepositional
        End If
        Return "в городе " & city.CityName
    End Function

    Protected Function RouteName() As String
        Return FromCity.CityName & " — " & ToCity.CityName
    End Function

    Protected Function GetPageTitle() As String
        Return "Ж/д билеты " & RouteName() & ": расписание поездов и цены"
    End Function

    Protected Function GetPageDescription() As String
        Dim price As String = RaspFormat.MinPriceLabel(Segments)
        Dim text As String = "Расписание поездов " & RouteName() & " на " &
            RaspFormat.DayAndMonth(ScheduleDate) & ": время отправления и прибытия, вокзалы, время в пути"

        If Not String.IsNullOrEmpty(price) Then
            text &= ", билеты " & price
        End If
        Return text & "."
    End Function

    ''' <summary>
    ''' Страница направления открыта для индексации ВСЕГДА — так решил владелец.
    '''
    ''' Раньше здесь стоял noindex на пустую выдачу: страница без единого рейса, дескать,
    ''' ничего не отвечает на запрос, ради которого её открыли. На деле это отсекало
    ''' страницу целиком из-за одного дня: расписание у дальних поездов не ежедневное, и
    ''' «прямых поездов на 3 ноября не нашлось» не значит, что направления нет — на
    ''' соседний день рейсы есть, а робот пришёл именно в этот. Содержимое же у страницы
    ''' остаётся и на пустой выдаче: название направления, полоса поиска с уже вписанными
    ''' городами, подсказка про соседние дни и ссылка к партнёру.
    '''
    ''' Что по-прежнему в индекс НЕ идёт: адрес, по которому направления нет вовсе
    ''' (неизвестный город или город сам в себя). Там страница отвечает 404 и своим
    ''' noindex в разметке — см. Page_Load и ветку Else в TrainLanding.aspx.
    ''' </summary>
    Protected Function RobotsValue() As String
        Return "index, follow"
    End Function

    Protected Function RenderBreadcrumbs() As String
        Dim items As New List(Of HotelsFormat.BreadcrumbItem) From {
            New HotelsFormat.BreadcrumbItem("Главная", "/"),
            New HotelsFormat.BreadcrumbItem(FromCity.CityName, CityHotelsUrl(FromCity)),
            New HotelsFormat.BreadcrumbItem("Ж/д билеты " & RouteName(), "")
        }

        Return HotelsFormat.RenderBreadcrumbs(items)
    End Function
End Class
