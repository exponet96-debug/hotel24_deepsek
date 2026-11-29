Imports System
Imports System.Collections.Generic
Imports System.Configuration
Imports System.Diagnostics
Imports System.Globalization
Imports System.Linq
Imports System.Text
Imports System.Web

Namespace HotelsApp

    ''' <summary>
    ''' Полоса «Цены на соседние даты» на странице гостиницы — готовая разметка.
    '''
    ''' Что показывает. Те же сутки, что выбраны на странице, и шесть следующих — каждые со
    ''' сдвигом на день вперёд и той же длительностью. Выбрал человек три ночи со 2 ноября —
    ''' в полосе будут 2–5, 3–6, 4–7 ноября и так далее, а не одиночные ночи: иначе цена в
    ''' карточке не имела бы отношения к тому, что он ищет.
    '''
    ''' Первая карточка — его собственные сутки, с пометкой «Ваши даты», и она не ссылка
    ''' (вести ей некуда — он уже здесь). Остальные ведут на эту же страницу с другими
    ''' сутками в адресе, подписанными как положено (SearchUrlSignature).
    '''
    ''' Цена — самое дешёвое предложение гостиницы на эти сутки
    ''' (HotelRoomsBlock.CheapestOfferOfHotel, то же правило, что в списке номеров) и за всё
    ''' проживание, как и в списке номеров. Нет предложений — карточки нет вовсе: пустая
    ''' карточка читалась бы как «мест нет», а это другое утверждение.
    '''
    ''' Откуда берётся. По одному запросу hotels/hotel/offers на каждые сутки — дешевле
    ''' никак: цену на другие даты партнёр иначе не считает. Поэтому полоса приезжает
    ''' отдельным запросом из браузера (HotelPrices.ashx), а не в отрисовке страницы, и
    ''' поэтому же у неё есть предел по времени (StripBudgetMs): дошли до предела — рисуем
    ''' то, что успели собрать. Ответы партнёра кэшируются на полчаса каждый
    ''' (FetchHotelOffersCached), а у первой карточки кэш общий с блоком номеров — её сутки
    ''' те же самые, и лишнего запроса она не делает.
    '''
    ''' Пустая строка означает «показывать нечего»: цены нашлись меньше чем на двое суток, и
    ''' полоса из одной карточки ничего не сравнивает.
    ''' </summary>
    Public Class HotelDatesStrip

        ''' <summary>Сколько карточек: выбранные сутки и шесть следующих. Семь — столько же,
        ''' сколько показывает партнёр, и неделя вперёд это понятный шаг.</summary>
        Private Const CardCount As Integer = 7

        ''' <summary>
        ''' Сколько карточек должно получить ответ партнёра — ценой или словами «нет мест»,
        ''' — чтобы полосу показывать. Одна карточка ничего не сравнивает.
        ''' </summary>
        Private Const MinAnsweredCards As Integer = 2

        ''' <summary>
        ''' Предел по времени на всю полосу. Запросов до семи, каждый — HTTPS-вызов к
        ''' партнёру; на холодном кэше это секунды. Страница к этому моменту давно открыта
        ''' (полоса приезжает отдельным запросом), но держать браузер в ожидании бесконечно
        ''' всё равно нельзя: дошли до предела — отдаём собранное.
        ''' </summary>
        Private Const StripBudgetMs As Integer = 9000

        ''' <summary>
        ''' Адрес ручки полосы с подписью — его ставит страница (DatesStripUrl в
        ''' HotelPage.aspx.vb).
        '''
        ''' Параметры и подпись те же, что у ручки номеров (SearchUrlSignature.
        ''' HotelPageParamNames): гостиница и сутки с гостями — больше ни той, ни другой
        ''' ручке ничего не нужно.
        '''
        ''' Строчными буквами: правило Lowercase_urls в web.config отдаёт на адрес с
        ''' заглавной 301, и запрос ушёл бы по второму кругу.
        ''' </summary>
        Public Shared Function PageUrl(hotelId as string, checkIn as Date, checkOut as Date,
                                       adults as integer) as string
            if string.IsNullOrEmpty(hotelId) then
                return ""
            end if

            dim values as new Dictionary(Of String, String)(StringComparer.OrdinalIgnoreCase)
            values("hotel_id") = hotelId.Trim()
            values("checkin") = Iso(checkIn)
            values("checkout") = Iso(checkOut)
            values("adults") = adults.ToString(CultureInfo.InvariantCulture)

            dim signature as string = SearchUrlSignature.Compute(SearchUrlSignature.HotelPageParamNames,
                                                                 function(name) values(name))

            return "/hotelprices.ashx?hotel_id=" & HttpUtility.UrlEncode(values("hotel_id")) &
                   "&checkin=" & HttpUtility.UrlEncode(values("checkin")) &
                   "&checkout=" & HttpUtility.UrlEncode(values("checkout")) &
                   "&adults=" & HttpUtility.UrlEncode(values("adults")) &
                   "&" & SearchUrlSignature.ParamName & "=" & HttpUtility.UrlEncode(signature)
        End Function

        ''' <summary>
        ''' Адрес страницы гостиницы на другие сутки — туда ведёт карточка полосы. Подпись
        ''' обязательна: без неё страница сутки из адреса не примет и уведёт на себя же без
        ''' них (см. StayQueryAccepted в HotelPage.aspx.vb).
        ''' </summary>
        Private Shared Function HotelPageUrl(hotelId as string, checkIn as Date, checkOut as Date,
                                             adults as integer) as string
            ' Адрес и подпись собирает HotelsFormat — одна сборка на всех, кто ставит ссылки
            ' на нашу страницу гостиницы (карточки выдачи и карты, дозагрузка меток, эта
            ' полоса): подпись не прощает расхождений даже в порядке параметров.
            return HotelsFormat.OwnHotelPageUrl(hotelId,
                                                HotelsFormat.OwnHotelPageStayQuery(hotelId, checkIn, checkOut, adults))
        End Function

        ''' <summary>Готовая разметка полосы. "" — показывать нечего.</summary>
        Public Shared Function Html(hotelId as string, checkInText as string, checkOutText as string,
                                    adultsText as string) as string
            if string.IsNullOrEmpty(hotelId) then
                return ""
            end if

            dim oauthToken as string = ConfigurationManager.AppSettings("YandexTravelOAuthToken")
            if string.IsNullOrEmpty(oauthToken) then
                return ""
            end if

            ' Токен в web.config иногда оказывается с переносом строки, а управляющие символы
            ' в заголовок Authorization не пропускает сам HttpWebRequest (как в HotelRoomsBlock).
            oauthToken = new String(oauthToken.Where(function(c) not Char.IsControl(c)).ToArray()).Trim()
            if string.IsNullOrEmpty(oauthToken) then
                return ""
            end if

            dim affiliateClid as string = ConfigurationManager.AppSettings("YandexTravelAffiliateClid")

            ' Сутки и гости — той же меркой, что страница и список номеров.
            dim checkIn as Date
            dim checkOut as Date
            dim adults as integer
            HotelRoomsBlock.ResolveStay(checkInText, checkOutText, adultsText, checkIn, checkOut, adults)

            dim watch as Stopwatch = Stopwatch.StartNew()
            dim cards as new List(Of String)
            dim answeredCards as integer = 0

            for shift as integer = 0 to CardCount - 1
                ' Предел по времени: собранное отдаём, за остальным не идём. Первую карточку
                ' спрашиваем всегда — без неё полосы нет вовсе.
                if shift > 0 andalso watch.ElapsedMilliseconds > StripBudgetMs then
                    Exit For
                end if

                dim cardIn as Date = checkIn.AddDays(shift)
                dim cardOut as Date = checkOut.AddDays(shift)
                dim offers as YandexHotelOffers = Nothing

                Try
                    offers = YandexTravelClient.FetchHotelOffersCached(
                        hotelId.Trim(), Iso(cardIn), Iso(cardOut), adults, oauthToken, affiliateClid)
                Catch ex as Exception
                    ' Полоса — не то, ради чего страница существует: не ответил партнёр на
                    ' эти сутки, значит карточки не будет, остальные остаются.
                    offers = Nothing
                End Try

                dim offer as YandexRoomOffer = HotelRoomsBlock.CheapestOfferOfHotel(offers)

                ' Ответил ли партнёр по этим суткам. Пустой ответ — это «мест нет», и так
                ' и пишем. Признак complete тут не участвует: у гостиницы без свободных
                ' номеров партнёру нечего собирать, ответ приходит пустым и недособранным
                ' разом, и по complete такие сутки выпадали из полосы всегда.
                '
                ' Молчим только там, где партнёр не ответил вовсе: соврать «нет мест» в
                ' карточке хуже, чем её не показать.
                dim answered as boolean = offers isnot nothing

                if not answered then
                    Continue For
                end if

                answeredCards += 1
                cards.Add(CardHtml(hotelId, cardIn, cardOut, adults, offer, shift = 0))
            next

            if answeredCards < MinAnsweredCards then
                return ""
            end if

            dim sb as new StringBuilder()
            sb.Append("<h3 class=""hp-dates-title"">Цены на соседние даты</h3>")
            sb.Append("<div class=""hp-dates-strip"">")
            sb.Append("<button type=""button"" class=""hp-dates-nav hp-dates-prev"" aria-label=""Левее"" hidden>‹</button>")
            sb.Append("<div class=""hp-dates-track"">")

            for each card as string in cards
                sb.Append(card)
            next

            sb.Append("</div>")
            sb.Append("<button type=""button"" class=""hp-dates-nav hp-dates-next"" aria-label=""Правее"" hidden>›</button>")
            sb.Append("</div>")

            return sb.ToString()
        End Function

        ''' <summary>
        ''' Одна карточка. Свои сутки — не ссылка: вести ей некуда, человек уже на этой
        ''' странице. Остальные ведут на неё же с другими сутками в адресе.
        ''' </summary>
        Private Shared Function CardHtml(hotelId as string, checkIn as Date, checkOut as Date,
                                         adults as integer, offer as YandexRoomOffer,
                                         isCurrent as boolean) as string
            dim sb as new StringBuilder()

            if isCurrent then
                sb.Append("<span class=""hp-dates-card is-current"">")
                sb.Append("<span class=""hp-dates-badge"">Ваши даты</span>")
            else
                sb.Append("<a class=""hp-dates-card"" href=""")
                sb.Append(HotelsFormat.H(HotelPageUrl(hotelId, checkIn, checkOut, adults)))
                sb.Append(""" data-no-ajax=""1"">")
            end if

            sb.Append("<span class=""hp-dates-range"">").Append(HotelsFormat.H(RangeLabel(checkIn, checkOut))).Append("</span>")

            ' Нет предложений — так и пишем, просил владелец. Раньше такие сутки из полосы
            ' выпадали, и ряд молча редел. Карточка остаётся ссылкой: открыть её можно, и
            ' на странице будет то же самое, только подробнее.
            if offer is nothing then
                sb.Append("<span class=""hp-dates-price is-empty"">Нет мест</span>")
            else
                sb.Append("<span class=""hp-dates-price"">от ")
                sb.Append(HotelsFormat.H(HotelRoomsBlock.MoneyLabel(offer.Price.Value, offer.Currency)))
                sb.Append("</span>")
            end if
            sb.Append("<span class=""hp-dates-week"">").Append(HotelsFormat.H(WeekLabel(checkIn, checkOut))).Append("</span>")

            sb.Append(If(isCurrent, "</span>", "</a>"))

            return sb.ToString()
        End Function

        ''' <summary>
        ''' «2 — 3 ноября», а в разных месяцах — «31 октября — 1 ноября». Месяц дважды в
        ''' одной строке читается тяжело, а в карточке и места на него нет.
        ''' </summary>
        Private Shared Function RangeLabel(checkIn as Date, checkOut as Date) as string
            dim ru as CultureInfo = CultureInfo.GetCultureInfo("ru-RU")

            if checkIn.Month = checkOut.Month andalso checkIn.Year = checkOut.Year then
                return checkIn.Day.ToString(CultureInfo.InvariantCulture) & " — " & checkOut.ToString("d MMMM", ru)
            end if

            return checkIn.ToString("d MMMM", ru) & " — " & checkOut.ToString("d MMMM", ru)
        End Function

        ''' <summary>«пн — вт»: короткие названия дней из той же русской локали, строчными —
        ''' как у партнёра.</summary>
        Private Shared Function WeekLabel(checkIn as Date, checkOut as Date) as string
            dim ru as CultureInfo = CultureInfo.GetCultureInfo("ru-RU")

            return ru.DateTimeFormat.GetAbbreviatedDayName(checkIn.DayOfWeek).ToLower(ru) & " — " &
                   ru.DateTimeFormat.GetAbbreviatedDayName(checkOut.DayOfWeek).ToLower(ru)
        End Function

        ''' <summary>Дата в том виде, какого ждут и адрес страницы, и запрос к партнёру.</summary>
        Private Shared Function Iso(value as Date) as string
            return value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
        End Function

    End Class

End Namespace
