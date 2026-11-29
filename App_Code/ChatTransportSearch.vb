Imports System
Imports System.Collections.Generic
Imports System.Configuration
Imports System.Globalization
Imports System.Web

Namespace HotelsApp

    ''' <summary>Что нашлось по дороге из города в город.</summary>
    Public Class ChatTransportResult
        Public Property Segments As New List(Of RaspSegment)
        Public Property FromCity As String = ""
        Public Property ToCity As String = ""

        ''' <summary>Дата, на которую искали, в виде ГГГГ-ММ-ДД.</summary>
        Public Property TravelDate As String = ""

        Public Property TransportType As String = ""

        ''' <summary>Адрес нашей страницы расписаний с теми же параметрами.</summary>
        Public Property PageUrl As String = ""

        Public Property ErrorMessage As String = ""
    End Class

    ''' <summary>
    ''' Поиск дороги между городами для ИИ-помощника — то же, что ChatHotelSearch делает с
    ''' жильём, только с рейсами.
    '''
    ''' Зачем отдельный класс, если есть YandexRaspClient. Клиент умеет искать по КОДАМ
    ''' станций, а помощник знает только названия городов («из Москвы в Сочи»). Между ними
    ''' три шага: найти город в нашем справочнике, взять его координаты и спросить у
    ''' Яндекса код населённого пункта. Ровно это здесь и делается — тем же путём, каким
    ''' ищет страница /rasp (см. Rasp.aspx.vb, SearchRoutes), чтобы помощник и страница не
    ''' расходились в ответах.
    '''
    ''' Ответ помощнику отдаётся коротким: восемь рейсов, у каждого время, в пути,
    ''' перевозчик и цена, если партнёр её прислал. Цены по рейсам приходят далеко не
    ''' всегда — это обычное дело, а не ошибка (см. RaspSegment.MinPrice), и модели прямо
    ''' говорится «цены нет», чтобы она не придумала её сама.
    ''' </summary>
    Public Class ChatTransportSearch

        ''' <summary>Сколько рейсов показываем помощнику. Больше незачем: он пересказывает
        ''' их словами, а полное расписание человек смотрит на /rasp.</summary>
        Public Const RoutesPerAnswer As Integer = 8

        ''' <summary>На сколько дней вперёд разрешаем искать. Расписание дальше этого срока
        ''' у перевозчиков ещё не открыто, и ответ был бы пустым без объяснения.</summary>
        Private Const MaxDaysAhead As Integer = 120

        Private Const KeyAppSettingName As String = "YandexRaspApiKey"

        ''' <summary>
        ''' Настроен ли поиск дороги. Нет ключа — инструмента у помощника не будет вовсе:
        ''' обещать «посмотрю поезда» и не мочь посмотреть хуже, чем не обещать.
        ''' </summary>
        Public Shared Function IsEnabled() As Boolean
            Return Not String.IsNullOrEmpty(ConfigurationManager.AppSettings(KeyAppSettingName))
        End Function

        ''' <summary>
        ''' Главный вход. Никогда не бросает исключение: беда приезжает в ErrorMessage —
        ''' помощник перескажет её человеку сам.
        ''' </summary>
        Public Shared Function Find(fromCity As String, toCity As String,
                                    dateAsked As String, transportAsked As String) As ChatTransportResult
            Dim outcome As New ChatTransportResult()

            outcome.FromCity = If(fromCity, "").Trim()
            outcome.ToCity = If(toCity, "").Trim()
            outcome.TransportType = NormalizeTransport(transportAsked)

            If outcome.FromCity.Length < 2 OrElse outcome.ToCity.Length < 2 Then
                outcome.ErrorMessage = "Нужны оба города: откуда и куда."
                Return outcome
            End If

            If String.Equals(outcome.FromCity, outcome.ToCity, StringComparison.OrdinalIgnoreCase) Then
                outcome.ErrorMessage = "Города совпадают — ехать некуда."
                Return outcome
            End If

            If Not IsEnabled() Then
                outcome.ErrorMessage = "Поиск дороги на сайте не настроен."
                Return outcome
            End If

            Dim travelDay As Date = ParseDay(dateAsked)

            If travelDay > Date.Today.AddDays(MaxDaysAhead) Then
                outcome.ErrorMessage = "Так далеко расписание ещё не открыто — его публикуют примерно за " &
                                       MaxDaysAhead.ToString(CultureInfo.InvariantCulture) & " дней."
                Return outcome
            End If

            outcome.TravelDate = travelDay.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
            outcome.PageUrl = PagePath(outcome)

            Try
                Dim client As New YandexRaspClient()

                Dim fromCode As String = SettlementCode(client, outcome.FromCity)

                If fromCode.Length = 0 Then
                    outcome.ErrorMessage = "Город «" & outcome.FromCity & "» не нашёлся в справочнике — " &
                                           "назови его обычным именем, без области."
                    Return outcome
                End If

                Dim toCode As String = SettlementCode(client, outcome.ToCity)

                If toCode.Length = 0 Then
                    outcome.ErrorMessage = "Город «" & outcome.ToCity & "» не нашёлся в справочнике — " &
                                           "назови его обычным именем, без области."
                    Return outcome
                End If

                Dim found As List(Of RaspSegment) =
                    client.SearchRoutes(fromCode, toCode, travelDay, outcome.TransportType)

                If found Is Nothing OrElse found.Count = 0 Then
                    ' Пусто — это ответ, а не сбой: прямых рейсов в этот день может не быть.
                    ' Отдельно говорим про причину, если клиент её назвал (нет ключа, отказ API).
                    If client.LastError.Length > 0 Then
                        outcome.ErrorMessage = "Расписание сейчас недоступно."
                    End If

                    Return outcome
                End If

                For Each segment As RaspSegment In found
                    If outcome.Segments.Count >= RoutesPerAnswer Then
                        Exit For
                    End If

                    outcome.Segments.Add(segment)
                Next
            Catch ex As Exception
                outcome.ErrorMessage = "Расписание сейчас недоступно."
            End Try

            Return outcome
        End Function

        ''' <summary>
        ''' Код населённого пункта у Яндекса по НАШЕМУ названию города: справочник даёт
        ''' координаты, координаты — код. Тот же путь, что на странице /rasp.
        ''' </summary>
        Private Shared Function SettlementCode(client As YandexRaspClient, cityName As String) As String
            Dim cities As List(Of HotelsDb.PartCityListItem) = HotelsDb.FindCitiesByNamePrefix(cityName, 1)

            If cities Is Nothing OrElse cities.Count = 0 Then
                Return ""
            End If

            Dim center As GeoPoint = HotelsDb.GetCityCenter(cities(0).CityId)

            If center Is Nothing OrElse (center.Latitude = 0 AndAlso center.Longitude = 0) Then
                Return ""
            End If

            Return If(client.GetSettlementCode(center.Latitude, center.Longitude), "")
        End Function

        ''' <summary>
        ''' День поездки. Пусто или непонятное — сегодня: помощнику сказано считать даты
        ''' самому, и если он этого не сделал, честнее показать ближайшие рейсы, чем
        ''' отказать. Прошедший день — тоже сегодня: расписания на вчера не бывает.
        ''' </summary>
        Private Shared Function ParseDay(value As String) As Date
            Dim parsed As Date

            If Not String.IsNullOrEmpty(value) AndAlso
               Date.TryParseExact(value.Trim(), "yyyy-MM-dd", CultureInfo.InvariantCulture,
                                  DateTimeStyles.None, parsed) Then
                If parsed.Date >= Date.Today Then
                    Return parsed.Date
                End If
            End If

            Return Date.Today
        End Function

        ''' <summary>
        ''' Вид транспорта в том виде, в каком его понимает API. Модель называет его
        ''' по-русски и как придётся, поэтому принимаем оба языка; непонятное — пустая
        ''' строка, то есть «любой транспорт», а не отказ.
        ''' </summary>
        Private Shared Function NormalizeTransport(value As String) As String
            Dim text As String = If(value, "").Trim().ToLowerInvariant()

            If text.Length = 0 Then
                Return ""
            End If

            If text = "train" OrElse text.StartsWith("поезд") OrElse text = "жд" Then
                Return "train"
            End If

            If text = "plane" OrElse text = "avia" OrElse text.StartsWith("самол") OrElse text.StartsWith("авиа") Then
                Return "plane"
            End If

            If text = "bus" OrElse text.StartsWith("автобус") Then
                Return "bus"
            End If

            If text = "suburban" OrElse text.StartsWith("электрич") Then
                Return "suburban"
            End If

            Return ""
        End Function

        ''' <summary>Адрес страницы расписаний с теми же параметрами — её помощник даёт
        ''' человеку, чтобы посмотреть все рейсы, а не восемь.</summary>
        Private Shared Function PagePath(outcome As ChatTransportResult) As String
            Dim path As String = "/rasp?from=" & HttpUtility.UrlEncode(outcome.FromCity) &
                                 "&to=" & HttpUtility.UrlEncode(outcome.ToCity) &
                                 "&date=" & outcome.TravelDate

            If outcome.TransportType.Length > 0 Then
                path &= "&transport=" & outcome.TransportType
            End If

            Return path
        End Function
    End Class

End Namespace
