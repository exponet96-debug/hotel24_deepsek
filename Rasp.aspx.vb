Imports System
Imports System.Collections.Generic
Imports System.Globalization
Imports System.Linq
Imports System.Web
Imports HotelsApp

''' <summary>
''' Расписание транспорта — страница /rasp (правило Rewrites_rasp в web.config). Работает на
''' API Яндекс.Расписаний (https://yandex.ru/dev/rasp/), см. HotelsApp.YandexRaspClient.
'''
''' Два режима, оба от одной формы:
'''   откуда + куда  → рейсы между городами на дату (операция search);
'''   только откуда  → станции рядом с городом, а по выбранной станции её расписание.
''' Второй режим остаётся полезным сам по себе: часто нужно не "доехать до Б", а "что вообще
''' ходит рядом".
'''
''' Города выбираются по своему справочнику (z217499.dbo.city, HotelsDb.FindCitiesByNamePrefix),
''' а не поиском по названию в самом API: открытого автокомплита по станциям у него нет, зато
''' есть поиск по координатам — а координаты городов у нас уже есть. Дальше координаты
''' превращаются в код населённого пункта (nearest_settlement), который и понимает search.
''' </summary>
Public Class RaspPage
    Inherits System.Web.UI.Page

    ''' <summary>Радиус поиска станций вокруг города, км. Предел самого API — 50.</summary>
    Private Const StationSearchRadiusKm As Integer = 50

    Private Const StationLimit As Integer = 40

    ''' <summary>Насколько вперёд разрешаем смотреть расписание.</summary>
    Private Const MaxDaysAhead As Integer = 30

    ''' <summary>Сколько городов предлагаем на выбор, когда название неоднозначно.</summary>
    Private Const CityChoiceLimit As Integer = 12

    Protected ErrorMessage As String = ""

    ''' <summary>Ответ API как есть — заполняется только для ?raw=1 с самого сервера.</summary>
    Protected RawResponse As String = ""

    ' Что ввели в форму
    Protected FromQuery As String = ""
    Protected ToQuery As String = ""
    Protected ScheduleDate As Date = Date.Today
    Protected SelectedTransportType As String = ""

    ' Что из этого удалось опознать
    Protected FromCity As HotelsDb.PartCityListItem = Nothing
    Protected ToCity As HotelsDb.PartCityListItem = Nothing
    Protected FromCityLat As Double = 0
    Protected FromCityLng As Double = 0
    Protected ToCityLat As Double = 0
    Protected ToCityLng As Double = 0

    ''' <summary>Варианты, когда по названию нашлось несколько городов. Пусто — выбор не нужен.</summary>
    Protected FromChoices As New List(Of HotelsDb.PartCityListItem)
    Protected ToChoices As New List(Of HotelsDb.PartCityListItem)

    ' Результаты
    Protected Segments As New List(Of RaspSegment)
    Protected Stations As New List(Of RaspStation)
    Protected SelectedStationCode As String = ""
    Protected SelectedStationTitle As String = ""
    Protected Threads As New List(Of RaspThread)

    ''' <summary>Виды транспорта, как их называет API, и подписи для страницы.</summary>
    Protected Shared ReadOnly TransportTypes As List(Of KeyValuePair(Of String, String)) =
        New List(Of KeyValuePair(Of String, String)) From {
            New KeyValuePair(Of String, String)("", "Любой"),
            New KeyValuePair(Of String, String)("train", "Поезда"),
            New KeyValuePair(Of String, String)("plane", "Самолёты"),
            New KeyValuePair(Of String, String)("water", "Водный")
        }

    ''' <summary>
    ''' Электрички и автобусы со страницы убраны: купить их через Яндекс нельзя, а расписание
    ''' само по себе людям здесь не нужно — они пришли за билетом. API их всё равно присылает
    ''' в режиме "Любой", поэтому вычищаем на выходе.
    ''' </summary>
    Private Shared ReadOnly HiddenTransportTypes As String() = {"suburban", "bus"}

    Private Shared Function IsShownTransport(transportType As String) As Boolean
        Return Not HiddenTransportTypes.Contains(If(transportType, ""))
    End Function

    ''' <summary>Быстрые подсказки под полями — просто частые города, без всякой логики.</summary>
    Protected Shared ReadOnly QuickCities As String() = {"Москва", "Санкт-Петербург"}

    Protected Sub Page_Load(sender As Object, e As EventArgs) Handles Me.Load
        If Not YandexRaspClient.IsConfigured Then
            ErrorMessage = "Страница не настроена: не задан ключ API Яндекс.Расписаний " &
                "(appSettings, YandexRaspApiKey). Форму можно открыть, но данные не придут."
        End If

        FromQuery = Q("from").Trim()
        ToQuery = Q("to").Trim()
        ScheduleDate = ReadScheduleDate()
        SelectedTransportType = ReadTransportType()

        FromCity = ResolveCity("from_id", FromQuery, FromChoices, FromCityLat, FromCityLng)
        ToCity = ResolveCity("to_id", ToQuery, ToChoices, ToCityLat, ToCityLng)

        FillSearchBar()

        If FromCity Is Nothing Then
            Return
        End If

        Dim client As New YandexRaspClient()

        If ToCity IsNot Nothing Then
            SearchRoutes(client)
        Else
            ShowNearbyStations(client)
        End If

        If Not String.IsNullOrEmpty(client.LastError) AndAlso String.IsNullOrEmpty(ErrorMessage) Then
            ErrorMessage = client.LastError
        End If

        If HasRouteSearch() Then
            RouteResults.Segments = Segments
            RouteResults.Title = RouteHeading()
            RouteResults.BuyUrl = TrainsBuyUrl()
        End If

        ' Отладка: ?raw=1 показывает ответ API как есть. Только с самого сервера — гадать,
        ' почему цен нет, бессмысленно, а выкладывать ответы наружу незачем.
        If Q("raw") = "1" AndAlso Request.IsLocal Then
            RawResponse = client.LastRawResponse
        End If
    End Sub

    ''' <summary>Полоса поиска над страницей — показывает то, что уже ищут.</summary>
    Private Sub FillSearchBar()
        SearchBar.FromValue = FromQuery
        SearchBar.FromId = Q("from_id")
        SearchBar.ToValue = ToQuery
        SearchBar.ToId = Q("to_id")
        SearchBar.DateValue = DateInputValue()
        SearchBar.MinDateValue = MinDateValue()
        SearchBar.MaxDateValue = MaxDateValue()
        SearchBar.SwapUrl = SwapUrl()
    End Sub

    ''' <summary>
    ''' Рейсы между городами. Коды населённых пунктов берём по координатам из своего
    ''' справочника — в API уезжают наши координаты, а не введённые кем-то в адресе.
    ''' </summary>
    Private Sub SearchRoutes(client As YandexRaspClient)
        Dim fromCode As String = client.GetSettlementCode(FromCityLat, FromCityLng)
        Dim toCode As String = client.GetSettlementCode(ToCityLat, ToCityLng)

        If String.IsNullOrEmpty(fromCode) OrElse String.IsNullOrEmpty(toCode) Then
            If String.IsNullOrEmpty(ErrorMessage) Then
                ErrorMessage = "Не удалось определить города в справочнике расписаний. " &
                    "Попробуйте соседний крупный город."
            End If
            Return
        End If

        Segments = client.SearchRoutes(fromCode, toCode, ScheduleDate, SelectedTransportType).
            Where(Function(segment) IsShownTransport(segment.TransportType)).ToList()
    End Sub

    ''' <summary>
    ''' Станции рядом с городом отправления, а если выбрана станция — её расписание.
    ''' </summary>
    Private Sub ShowNearbyStations(client As YandexRaspClient)
        Stations = client.GetNearestStations(FromCityLat, FromCityLng, StationSearchRadiusKm, StationLimit).
            Where(Function(item) IsShownTransport(item.TransportType)).ToList()

        SelectedStationCode = Q("station").Trim()
        If String.IsNullOrEmpty(SelectedStationCode) Then
            Return
        End If

        ' Код станции принимаем только из того списка, который сами же показали: так на вход
        ' API не уедет произвольная строка из адреса.
        Dim station As RaspStation = Stations.FirstOrDefault(
            Function(s) String.Equals(s.Code, SelectedStationCode, StringComparison.OrdinalIgnoreCase))
        If station Is Nothing Then
            SelectedStationCode = ""
            Return
        End If

        SelectedStationTitle = station.Title
        Threads = client.GetStationSchedule(station.Code, ScheduleDate, SelectedTransportType).
            Where(Function(thread) IsShownTransport(thread.TransportType)).ToList()
    End Sub

    ''' <summary>
    ''' Опознаёт город: сначала по city_id (человек уже выбрал вариант), иначе по названию.
    ''' Точное совпадение названия побеждает сразу; если совпало несколько разных городов —
    ''' складываем их в choices, и страница предложит выбрать.
    '''
    ''' Координаты берём из своего справочника (GetCityCenter), а не из адреса.
    ''' </summary>
    Private Function ResolveCity(idParamName As String, query As String,
                                 choices As List(Of HotelsDb.PartCityListItem),
                                 ByRef cityLat As Double, ByRef cityLng As Double) As HotelsDb.PartCityListItem
        Dim cityId As Integer
        If Integer.TryParse(Q(idParamName), cityId) AndAlso cityId > 0 Then
            Dim center As GeoPoint = HotelsDb.GetCityCenter(cityId)
            If center IsNot Nothing Then
                cityLat = center.Latitude
                cityLng = center.Longitude
                Return New HotelsDb.PartCityListItem With {
                    .CityId = cityId,
                    .CityName = center.CityName,
                    .CityUrl = center.CityUrlSlug
                }
            End If
        End If

        If String.IsNullOrEmpty(query) Then
            Return Nothing
        End If

        Dim found As List(Of HotelsDb.PartCityListItem) = HotelsDb.FindCitiesByNamePrefix(query, CityChoiceLimit)
        If found.Count = 0 Then
            Return Nothing
        End If

        Dim exactMatches As List(Of HotelsDb.PartCityListItem) = found.
            Where(Function(c) String.Equals(c.CityName, query, StringComparison.CurrentCultureIgnoreCase)).
            ToList()

        Dim candidate As HotelsDb.PartCityListItem = Nothing
        If exactMatches.Count = 1 Then
            candidate = exactMatches(0)
        ElseIf found.Count = 1 Then
            candidate = found(0)
        End If

        If candidate Is Nothing Then
            choices.AddRange(found)
            Return Nothing
        End If

        Dim resolved As GeoPoint = HotelsDb.GetCityCenter(candidate.CityId)
        If resolved Is Nothing Then
            Return Nothing
        End If

        cityLat = resolved.Latitude
        cityLng = resolved.Longitude
        Return candidate
    End Function

    Private Function ReadScheduleDate() As Date
        Dim parsed As Date
        If Not Date.TryParseExact(Q("date"), "yyyy-MM-dd", CultureInfo.InvariantCulture,
                                  DateTimeStyles.None, parsed) Then
            Return Date.Today
        End If

        ' Прошлого в расписании нет, а заглядывать на год вперёд незачем.
        If parsed < Date.Today Then
            Return Date.Today
        End If
        If parsed > Date.Today.AddDays(MaxDaysAhead) Then
            Return Date.Today.AddDays(MaxDaysAhead)
        End If
        Return parsed
    End Function

    Private Function ReadTransportType() As String
        Dim value As String = Q("transport").Trim().ToLowerInvariant()
        If TransportTypes.Any(Function(t) t.Key = value) Then
            Return value
        End If
        Return ""
    End Function

    ' ---- Вспомогательное для разметки ----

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

    Protected Function HasRouteSearch() As Boolean
        Return FromCity IsNot Nothing AndAlso ToCity IsNot Nothing
    End Function

    ''' <summary>Дата в поле формы — в формате, который понимает input type="date".</summary>
    Protected Function DateInputValue() As String
        Return ScheduleDate.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
    End Function

    Protected Function MinDateValue() As String
        Return Date.Today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
    End Function

    Protected Function MaxDateValue() As String
        Return Date.Today.AddDays(MaxDaysAhead).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
    End Function

    ''' <summary>
    ''' Адрес этой же страницы с заменой части параметров. Пустое значение убирает параметр.
    ''' </summary>
    Private Function BuildUrl(overrideValues As Dictionary(Of String, String)) As String
        Dim keys As String() = {"from", "from_id", "to", "to_id", "date", "transport", "station"}
        Dim parts As New List(Of String)

        For Each key As String In keys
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
            Return "/rasp"
        End If
        Return "/rasp?" & String.Join("&", parts)
    End Function

    ''' <summary>
    ''' Выбор конкретного города из подсказки. Текст запроса заменяем на само название, чтобы
    ''' в поле формы осталось то, что выбрали, а не то, что набрали.
    ''' </summary>
    Protected Function CityChoiceUrl(side As String, city As HotelsDb.PartCityListItem) As String
        Dim overrideValues As New Dictionary(Of String, String) From {
            {side, city.CityName},
            {side & "_id", city.CityId.ToString(CultureInfo.InvariantCulture)},
            {"station", ""}
        }
        Return BuildUrl(overrideValues)
    End Function

    Protected Function QuickCityUrl(side As String, cityName As String) As String
        Dim overrideValues As New Dictionary(Of String, String) From {
            {side, cityName},
            {side & "_id", ""},
            {"station", ""}
        }
        Return BuildUrl(overrideValues)
    End Function

    Protected Function QuickDateUrl(daysFromToday As Integer) As String
        Return BuildUrl(New Dictionary(Of String, String) From {
            {"date", Date.Today.AddDays(daysFromToday).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}
        })
    End Function

    Protected Function SwapUrl() As String
        Return BuildUrl(New Dictionary(Of String, String) From {
            {"from", ToQuery}, {"from_id", Q("to_id")},
            {"to", FromQuery}, {"to_id", Q("from_id")},
            {"station", ""}
        })
    End Function

    Protected Function StationUrl(stationCode As String) As String
        Return BuildUrl(New Dictionary(Of String, String) From {{"station", stationCode}})
    End Function

    Protected Function TransportUrl(transportType As String) As String
        Return BuildUrl(New Dictionary(Of String, String) From {{"transport", transportType}})
    End Function

    Protected Function DateShiftUrl(shiftDays As Integer) As String
        Dim target As Date = ScheduleDate.AddDays(shiftDays)
        If target < Date.Today OrElse target > Date.Today.AddDays(MaxDaysAhead) Then
            Return ""
        End If
        Return BuildUrl(New Dictionary(Of String, String) From {
            {"date", target.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}
        })
    End Function

    Protected Function IsQuickDateActive(daysFromToday As Integer) As Boolean
        Return ScheduleDate = Date.Today.AddDays(daysFromToday)
    End Function

    ''' <summary>
    ''' Полоска дат над выдачей: пять дней подряд, среди них выбранный. Показываем день назад
    ''' (если он не в прошлом), чтобы можно было отступить на шаг, не пользуясь стрелками.
    ''' </summary>
    Protected Function DateStripDays() As List(Of Date)
        Const stripLength As Integer = 5

        Dim lastAllowed As Date = Date.Today.AddDays(MaxDaysAhead)
        Dim start As Date = ScheduleDate.AddDays(-1)

        If start < Date.Today Then
            start = Date.Today
        End If
        If start.AddDays(stripLength - 1) > lastAllowed Then
            start = lastAllowed.AddDays(-(stripLength - 1))
        End If
        If start < Date.Today Then
            start = Date.Today
        End If

        Dim days As New List(Of Date)
        For offset As Integer = 0 To stripLength - 1
            Dim day As Date = start.AddDays(offset)
            If day > lastAllowed Then
                Exit For
            End If
            days.Add(day)
        Next
        Return days
    End Function

    Protected Function DateUrl(value As Date) As String
        Return BuildUrl(New Dictionary(Of String, String) From {
            {"date", value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)}
        })
    End Function

    Protected Function IsScheduleDate(value As Date) As Boolean
        Return value = ScheduleDate
    End Function

    ''' <summary>Подпись дня в полоске дат: "21 сен, пн".</summary>
    Protected Function FormatDateChip(value As Date) As String
        Return RaspFormat.DateChip(value)
    End Function

    Protected Function FormatTime(value As String) As String
        Return RaspFormat.TimeText(value)
    End Function

    Protected Function FormatDuration(seconds As Double) As String
        Return RaspFormat.Duration(seconds)
    End Function

    Protected Function TransportLabel(transportType As String) As String
        Return RaspFormat.TransportLabel(transportType)
    End Function

    ''' <summary>
    ''' Ссылка на поиск поездов Яндекс Путешествий по этому же маршруту и дате. Своей продажи
    ''' билетов нет, поэтому карточка ведёт туда, где рейс можно купить.
    '''
    ''' Пусто, если город не превратился в имя для адреса или выбран не железнодорожный
    ''' транспорт: адрес /trains/ про автобусы и самолёты ничего не знает.
    ''' </summary>
    Protected Function TrainsBuyUrl() As String
        If FromCity Is Nothing OrElse ToCity Is Nothing Then
            Return ""
        End If
        If SelectedTransportType <> "" AndAlso SelectedTransportType <> "train" Then
            Return ""
        End If

        Return TravelLinks.TrainsUrl(FromCity.CityName, ToCity.CityName, ScheduleDate)
    End Function

    ''' <summary>Заголовок над выдачей: "Москва — Санкт-Петербург, 23 сентября".</summary>
    Protected Function RouteHeading() As String
        If FromCity Is Nothing OrElse ToCity Is Nothing Then
            Return ""
        End If

        Return FromCity.CityName & " — " & ToCity.CityName & ", " & RaspFormat.DayAndMonth(ScheduleDate)
    End Function


    Protected Function GetPageTitle() As String
        If HasRouteSearch() Then
            Return FromCity.CityName & " — " & ToCity.CityName & ": расписание"
        End If
        If FromCity IsNot Nothing AndAlso Not String.IsNullOrEmpty(SelectedStationTitle) Then
            Return "Расписание: " & SelectedStationTitle
        End If
        If FromCity IsNot Nothing Then
            Return "Станции рядом: " & FromCity.CityName
        End If
        Return "Расписание транспорта"
    End Function

    Protected Function RenderBreadcrumbs() As String
        Dim items As New List(Of HotelsFormat.BreadcrumbItem) From {
            New HotelsFormat.BreadcrumbItem("Главная", "/")
        }

        If FromCity Is Nothing Then
            items.Add(New HotelsFormat.BreadcrumbItem("Расписание транспорта", ""))
        Else
            items.Add(New HotelsFormat.BreadcrumbItem("Расписание транспорта", "/rasp"))
            If HasRouteSearch() Then
                items.Add(New HotelsFormat.BreadcrumbItem(FromCity.CityName & " — " & ToCity.CityName, ""))
            ElseIf Not String.IsNullOrEmpty(SelectedStationTitle) Then
                items.Add(New HotelsFormat.BreadcrumbItem(FromCity.CityName,
                    BuildUrl(New Dictionary(Of String, String) From {{"station", ""}})))
                items.Add(New HotelsFormat.BreadcrumbItem(SelectedStationTitle, ""))
            Else
                items.Add(New HotelsFormat.BreadcrumbItem(FromCity.CityName, ""))
            End If
        End If

        Return HotelsFormat.RenderBreadcrumbs(items)
    End Function
End Class
