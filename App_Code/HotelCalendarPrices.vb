Imports System
Imports System.Collections.Concurrent
Imports System.Collections.Generic
Imports System.Configuration
Imports System.Diagnostics
Imports System.Globalization
Imports System.Linq
Imports System.Text
Imports System.Threading.Tasks
Imports System.Web

Namespace HotelsApp

    ''' <summary>
    ''' Цены по дням для календаря на странице гостиницы — готовый JSON.
    '''
    ''' Что это. В клетках календаря под числом стоит цена: сколько стоит заехать ИМЕННО в
    ''' этот день на ту же длительность, что человек уже выбрал. Нет цены — значит на эти
    ''' сутки мест нет (или партнёр не ответил), и в клетке остаётся одно число. Так просил
    ''' владелец, и так же сделано у партнёра.
    '''
    ''' Откуда берётся. По одному запросу hotels/hotel/offers на КАЖДЫЙ день — другого
    ''' способа узнать цену на другие даты у партнёра нет (см. ту же оговорку в
    ''' HotelDatesStrip). Поэтому:
    '''
    ''' * запросы идут параллельно, не больше Parallelism разом: тридцать один
    '''   последовательный HTTPS-вызов — это полминуты, а столько браузер ждать не должен;
    ''' * на всё про всё есть предел по времени (BudgetMs): дошли до него — отдаём
    '''   собранное, остальные клетки останутся без цены;
    ''' * каждый ответ кэшируется на полчаса (FetchHotelOffersCached), и кэш общий с
    '''   полосой соседних дат и списком номеров — те дни, что уже спрашивала страница,
    '''   календарю достаются даром;
    ''' * месяц запрашивается один раз за заход: повторно открытый календарь рисуется из
    '''   того, что уже лежит в браузере (см. hotel-booking.js).
    '''
    ''' Запрашивается календарь только по открытию: большинство посетителей его не
    ''' открывает вовсе, и платить за них запросами к партнёру незачем.
    ''' </summary>
    Public Class HotelCalendarPrices

        ''' <summary>Сколько дней отдаём за один запрос. Месяц — ровно то, что видно в
        ''' сетке календаря; больше за раз не нужно, меньше — оставит часть месяца без
        ''' цен.</summary>
        Private Const MaxDays As Integer = 31

        ''' <summary>Сколько запросов к партнёру идёт одновременно. Шесть — компромисс:
        ''' месяц собирается за несколько секунд, но мы не бьём по партнёру тридцатью
        ''' соединениями разом с каждой открытой страницы.</summary>
        Private Const Parallelism As Integer = 6

        ''' <summary>Предел по времени на весь месяц. Дошли — отдаём собранное: пустая
        ''' клетка честнее, чем браузер, ждущий ответа полминуты.</summary>
        Private Const BudgetMs As Integer = 8000

        ''' <summary>
        ''' Адрес ручки с подписью — его ставит страница (CalendarUrlsJson в
        ''' HotelPage.aspx.vb) для каждого месяца, который может понадобиться.
        '''
        ''' Параметры и подпись те же, что у ручки номеров (SearchUrlSignature.
        ''' HotelPageParamNames): за каждым днём стоит живой запрос к партнёру, и подбирать
        ''' даты руками нельзя. checkin — первый день месяца, checkout — он же плюс
        ''' выбранная длительность: из этой пары ручка и берёт окно и число ночей.
        ''' </summary>
        Public Shared Function PageUrl(hotelId as string, monthStart as Date, nights as integer,
                                       adults as integer) as string
            if string.IsNullOrEmpty(hotelId) then
                return ""
            end if

            if nights < 1 then
                nights = 1
            end if

            dim values as new Dictionary(Of String, String)(StringComparer.OrdinalIgnoreCase)
            values("hotel_id") = hotelId.Trim()
            values("checkin") = Iso(monthStart)
            values("checkout") = Iso(monthStart.AddDays(nights))
            values("adults") = adults.ToString(CultureInfo.InvariantCulture)

            dim signature as string = SearchUrlSignature.Compute(SearchUrlSignature.HotelPageParamNames,
                                                                 function(name) values(name))

            ' Строчными буквами: правило Lowercase_urls в web.config отвечает на заглавные
            ' переходом 301, а запрос ушёл бы по второму кругу.
            return "/hotelcalendar.ashx?hotel_id=" & HttpUtility.UrlEncode(values("hotel_id")) &
                   "&checkin=" & HttpUtility.UrlEncode(values("checkin")) &
                   "&checkout=" & HttpUtility.UrlEncode(values("checkout")) &
                   "&adults=" & HttpUtility.UrlEncode(values("adults")) &
                   "&" & SearchUrlSignature.ParamName & "=" & HttpUtility.UrlEncode(signature)
        End Function

        ''' <summary>
        ''' Цены месяца как JSON: {"nights":3,"currency":"₽","days":{"2026-11-20":5848,
        ''' "2026-11-21":0}}.
        '''
        ''' Ноль означает «партнёр ответил, мест нет» — клетка станет красной. День, по
        ''' которому партнёр промолчал или до которого не дошли по времени, в ответ не
        ''' попадает вовсе: он останется без цвета, потому что мы о нём ничего не знаем.
        '''
        ''' "" — показывать нечего (нет гостиницы, токена или ни один день не ответил).
        '''
        ''' Числом, а не строкой с валютой: в клетке календаря места на «5 848 ₽» нет, и
        ''' рисует её браузер сам. Валюта поэтому одна на весь ответ — у одной гостиницы
        ''' она и не может быть разной.
        '''
        ''' Прошедшие дни пропускаем: заехать вчера нельзя, и запрос по ним — выброшенный
        ''' вызов к партнёру.
        ''' </summary>
        Public Shared Function Json(hotelId as string, checkInText as string, checkOutText as string,
                                    adultsText as string) as string
            if string.IsNullOrEmpty(hotelId) then
                return ""
            end if

            dim oauthToken as string = ConfigurationManager.AppSettings("YandexTravelOAuthToken")
            if string.IsNullOrEmpty(oauthToken) then
                return ""
            end if

            ' Токен в web.config иногда оказывается с переносом строки, а управляющие символы
            ' в заголовок Authorization не пропускает сам HttpWebRequest.
            oauthToken = new String(oauthToken.Where(function(c) not Char.IsControl(c)).ToArray()).Trim()
            if string.IsNullOrEmpty(oauthToken) then
                return ""
            end if

            dim affiliateClid as string = ConfigurationManager.AppSettings("YandexTravelAffiliateClid")

            ' Разбираем сами, а не через HotelRoomsBlock.ResolveStay: та отвергает прошедший
            ' заезд и подставляет сегодня-завтра, а здесь первый день месяца в прошлом —
            ' обычное дело (текущий месяц), и терять из-за этого число ночей нельзя.
            dim monthStart as Date
            dim windowEnd as Date

            if not Date.TryParseExact(checkInText, "yyyy-MM-dd", CultureInfo.InvariantCulture,
                                      DateTimeStyles.None, monthStart) then
                return ""
            end if
            if not Date.TryParseExact(checkOutText, "yyyy-MM-dd", CultureInfo.InvariantCulture,
                                      DateTimeStyles.None, windowEnd) then
                return ""
            end if

            dim nights as integer = CInt((windowEnd - monthStart).TotalDays)
            if nights < 1 then
                nights = 1
            end if
            if nights > HotelRoomsBlock.MaxStayNights then
                nights = HotelRoomsBlock.MaxStayNights
            end if

            dim adults as integer
            if not Integer.TryParse(adultsText, NumberStyles.Integer, CultureInfo.InvariantCulture, adults) then
                adults = HotelRoomsBlock.DefaultAdults
            end if
            if adults < 1 orelse adults > HotelRoomsBlock.MaxAdults then
                adults = HotelRoomsBlock.DefaultAdults
            end if

            ' Окно — от первого дня месяца (но не раньше сегодня) до конца того же месяца.
            dim first as Date = monthStart.Date
            if first < DateTime.Today then
                first = DateTime.Today
            end if

            dim lastOfMonth as Date = new Date(monthStart.Year, monthStart.Month, 1).AddMonths(1).AddDays(-1)
            if first > lastOfMonth then
                return ""
            end if

            dim days as integer = CInt((lastOfMonth - first).TotalDays) + 1
            if days > MaxDays then
                days = MaxDays
            end if

            dim dates as new List(Of Date)
            for i as integer = 0 to days - 1
                dates.Add(first.AddDays(i))
            next

            dim prices as new ConcurrentDictionary(Of String, Decimal)
            dim currency as string = ""
            dim watch as Stopwatch = Stopwatch.StartNew()
            dim options as new ParallelOptions()
            options.MaxDegreeOfParallelism = Parallelism

            Parallel.ForEach(dates, options,
                Sub(day)
                    ' Предел по времени: начатые запросы доедут, новые не начинаем.
                    if watch.ElapsedMilliseconds > BudgetMs then
                        Return
                    end if

                    dim offers as YandexHotelOffers = Nothing

                    Try
                        offers = YandexTravelClient.FetchHotelOffersCached(
                            hotelId.Trim(), Iso(day), Iso(day.AddDays(nights)), adults,
                            oauthToken, affiliateClid)
                    Catch ex as Exception
                        ' День без цены — просто клетка без цены. Ради календаря страница
                        ' падать не должна.
                        offers = Nothing
                    End Try

                    ' Ответил ли партнёр по этим суткам. Пустой ответ — это «мест нет», и
                    ' это такой же ответ, как цена: клетка станет красной. Молчание — другое
                    ' дело: соврать «мест нет» там, где мы просто не дозвонились, нельзя,
                    ' поэтому такой день в ответ не попадает вовсе и остаётся без цвета.
                    '
                    ' Признак complete здесь не участвует — по той же причине, что в полосе
                    ' соседних дат: у гостиницы без свободных номеров партнёру нечего
                    ' собирать, и ответ приходит пустым и недособранным разом.
                    if offers is nothing then
                        Return
                    end if

                    dim offer as YandexRoomOffer = HotelRoomsBlock.CheapestOfferOfHotel(offers)

                    if offer is nothing orelse not offer.Price.HasValue then
                        ' Ноль — «мест нет». Отдельным полем это было бы честнее, но ответ
                        ' читает клетка календаря, а ей нужно ровно одно число: цена или
                        ' ноль. Цены в ноль не бывает, спутать не с чем.
                        prices(Iso(day)) = 0D
                        Return
                    end if

                    prices(Iso(day)) = offer.Price.Value

                    if currency.Length = 0 andalso not string.IsNullOrEmpty(offer.Currency) then
                        currency = offer.Currency
                    end if
                End Sub)

            if prices.Count = 0 then
                return ""
            end if

            dim sb as new StringBuilder()
            sb.Append("{""nights"":").Append(nights.ToString(CultureInfo.InvariantCulture))
            sb.Append(",""currency"":").Append(HotelsFormat.JsString(HotelsFormat.CurrencySymbol(
                if(currency.Length > 0, currency, "RUB"))))
            sb.Append(",""days"":{")

            dim firstPair as boolean = True
            for each day as Date in dates
                dim key as string = Iso(day)
                dim value as Decimal

                if not prices.TryGetValue(key, value) then
                    Continue For
                end if

                if not firstPair then
                    sb.Append(",")
                end if
                firstPair = False

                sb.Append("""").Append(key).Append(""":")
                sb.Append(Math.Round(value).ToString("0", CultureInfo.InvariantCulture))
            next

            sb.Append("}}")

            return sb.ToString()
        End Function

        ''' <summary>Дата в том виде, какого ждут и адрес, и запрос к партнёру.</summary>
        Private Shared Function Iso(value as Date) as string
            return value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
        End Function

    End Class

End Namespace
