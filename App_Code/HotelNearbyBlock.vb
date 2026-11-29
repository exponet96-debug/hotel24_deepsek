Imports System
Imports System.Collections.Generic
Imports System.Configuration
Imports System.Globalization
Imports System.Linq
Imports System.Text
Imports System.Web

Namespace HotelsApp

    ''' <summary>
    ''' Блок «Жильё рядом» на странице гостиницы — готовая разметка.
    '''
    ''' Что показывает. До восьми гостиниц в двух с половиной километрах, по возрастанию
    ''' расстояния: снимок, название, оценка, расстояние и цена НА ТЕ ЖЕ ВЫБРАННЫЕ СУТКИ.
    ''' То есть не «что есть поблизости вообще», а «где рядом есть места на эти даты», —
    ''' поэтому блок особенно нужен там, где у самой гостиницы мест нет.
    '''
    ''' Цены нет — пишем «Нет мест», как и везде на этой странице: у партнёра в выдаче
    ''' строка без цены означает, что на эти сутки продавать нечего.
    '''
    ''' Отзывов в ответе hotels/search нет — ни числа, ни текста (они приходят только
    ''' отдельным запросом на одну гостиницу). Поэтому в строке их и нет: восемь лишних
    ''' вызовов к партнёру ради цифры рядом с оценкой не стоят ни задержки, ни нагрузки.
    '''
    ''' Куда ведут строки. В городах из HotelsDb.UsesOwnHotelPage — на нашу же страницу
    ''' гостиницы (с теми же сутками и подписью), если гостиница есть в bigdata; иначе к
    ''' партнёру, как карточки выдачи. Решение то же самое, что у карточек и у меток карты.
    '''
    ''' Приезжает блок отдельным запросом (HotelNearby.ashx), а не рисуется в Page_Load:
    ''' это ещё один HTTPS-вызов к партнёру, а документ и так ждёт двух.
    ''' </summary>
    Public Class HotelNearbyBlock

        ''' <summary>
        ''' Адрес ручки с подписью — его ставит страница (NearbyUrl в HotelPage.aspx.vb).
        ''' Набор параметров и ключ те же, что у ручки номеров.
        ''' </summary>
        Public Shared Function PageUrl(hotelId as string, checkIn as Date, checkOut as Date,
                                       adults as integer) as string
            if string.IsNullOrEmpty(hotelId) then
                return ""
            end if

            dim values as new Dictionary(Of String, String)(StringComparer.OrdinalIgnoreCase)
            values("hotel_id") = hotelId.Trim()
            values("checkin") = checkIn.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
            values("checkout") = checkOut.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
            values("adults") = adults.ToString(CultureInfo.InvariantCulture)

            dim signature as string = SearchUrlSignature.Compute(SearchUrlSignature.HotelPageParamNames,
                                                                 function(name) values(name))

            return "/hotelnearby.ashx?hotel_id=" & HttpUtility.UrlEncode(values("hotel_id")) &
                   "&checkin=" & HttpUtility.UrlEncode(values("checkin")) &
                   "&checkout=" & HttpUtility.UrlEncode(values("checkout")) &
                   "&adults=" & HttpUtility.UrlEncode(values("adults")) &
                   "&" & SearchUrlSignature.ParamName & "=" & HttpUtility.UrlEncode(signature)
        End Function

        ''' <summary>Готовая разметка блока. "" — показывать нечего.</summary>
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
            ' в заголовок Authorization не пропускает сам HttpWebRequest.
            oauthToken = new String(oauthToken.Where(function(c) not Char.IsControl(c)).ToArray()).Trim()
            if string.IsNullOrEmpty(oauthToken) then
                return ""
            end if

            dim affiliateClid as string = ConfigurationManager.AppSettings("YandexTravelAffiliateClid")

            ' Где эта гостиница стоит. Нужны две вещи: координаты (от них меряется
            ' расстояние и строится прямоугольник поиска) и населённый пункт (по нему
            ' партнёр резолвит geo_id, без него hotels/search не зовётся вовсе).
            '
            ' Сначала bigdata, потом добор из hotels/hotel. Второй источник тут не роскошь:
            ' у части записей bigdata город пуст, а есть гостиницы, которых в bigdata нет
            ' вовсе (страница тогда собрана из API — см. BuildHotelFromYandexDetails), и без
            ' добора блок у них не появлялся бы никогда. Ответ hotels/hotel лежит в кэше
            ' шесть часов, и страница его к этому моменту уже спрашивала.
            dim settlement as string = ""
            dim lat as double = 0
            dim lng as double = 0

            dim self as BigDataHotel = Nothing
            dim found as Dictionary(Of String, BigDataHotel) =
                HotelsDb.FetchBigDataHotelsByIds(new List(Of String) from {hotelId.Trim()})

            if found isnot nothing then
                found.TryGetValue(hotelId.Trim(), self)
            end if

            if self isnot nothing then
                settlement = if(self.City, "")
                lat = self.Latitude
                lng = self.Longitude
            end if

            if settlement.Length = 0 orelse lat = 0 orelse lng = 0 then
                dim details as YandexHotelDetails = YandexTravelClient.FetchHotelDetailsCached(
                    hotelId.Trim(), oauthToken, affiliateClid)

                if details isnot nothing then
                    if settlement.Length = 0 then
                        settlement = if(details.SettlementName, "")
                    end if

                    if lat = 0 orelse lng = 0 then
                        lat = details.Latitude.GetValueOrDefault()
                        lng = details.Longitude.GetValueOrDefault()
                    end if
                end if
            end if

            if settlement.Length = 0 orelse lat = 0 orelse lng = 0 then
                return ""
            end if

            dim checkIn as Date
            dim checkOut as Date
            dim adults as integer
            HotelRoomsBlock.ResolveStay(checkInText, checkOutText, adultsText, checkIn, checkOut, adults)

            dim neighbours as List(Of YandexHotel) = YandexTravelClient.FetchNearbyHotelsCached(
                hotelId.Trim(), settlement, lat, lng,
                checkIn.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                checkOut.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                adults, oauthToken, affiliateClid)

            if neighbours is nothing orelse neighbours.Count = 0 then
                return ""
            end if

            ' Куда вести строки — решается один раз на весь блок, по городу самой
            ' гостиницы: соседи в двух с половиной километрах, город у них тот же.
            '
            ' Проверки «есть ли сосед в bigdata» здесь нет, как и у карточек выдачи: наша
            ' страница собирается и из самого API, когда записи в bigdata нет (см.
            ' BuildHotelFromYandexDetails в HotelPage.aspx.vb).
            dim ownPages as boolean = HotelsDb.UsesOwnHotelPage(HotelsDb.GetCityIdForBigDataHotel(hotelId.Trim()))

            dim sb as new StringBuilder()
            sb.Append("<h3 class=""hp-nearby-title"">Жильё рядом</h3>")
            sb.Append("<ul class=""hp-nearby-list"">")

            for each hotel as YandexHotel in neighbours
                sb.Append("<li class=""hp-nearby-item"">")
                sb.Append(RowHtml(hotel, ownPages, checkIn, checkOut, adults))
                sb.Append("</li>")
            next

            sb.Append("</ul>")

            return sb.ToString()
        End Function

        ''' <summary>Одна строка списка — целиком ссылка.</summary>
        Private Shared Function RowHtml(hotel as YandexHotel, ownPage as boolean,
                                        checkIn as Date, checkOut as Date, adults as integer) as string
            dim sb as new StringBuilder()
            dim name as string = hotel.Name
            if string.IsNullOrEmpty(name) then
                name = "Без названия"
            end if

            if ownPage then
                sb.Append("<a class=""hp-nearby-link"" data-no-ajax=""1"" href=""")
                sb.Append(HotelsFormat.H(HotelsFormat.OwnHotelPageUrl(
                    hotel.HotelId, HotelsFormat.OwnHotelPageStayQuery(hotel.HotelId, checkIn, checkOut, adults))))
                sb.Append(""" target=""_blank"" rel=""nofollow noopener"">")
            else
                sb.Append("<a class=""hp-nearby-link"" href=""").Append(HotelsFormat.H(hotel.LandingUrl))
                sb.Append(""" target=""_blank"" rel=""nofollow noindex noopener"">")
            end if

            ' Снимок. Нет — серый прямоугольник того же размера: строка без него поехала бы.
            sb.Append("<span class=""hp-nearby-photo""")
            if not string.IsNullOrEmpty(hotel.ImageUrl) then
                sb.Append(" style=""background-image: url('").Append(HotelsFormat.H(hotel.ImageUrl)).Append("')""")
            end if
            sb.Append("></span>")

            sb.Append("<span class=""hp-nearby-text"">")
            sb.Append("<span class=""hp-nearby-name"">").Append(HotelsFormat.H(name)).Append("</span>")

            sb.Append("<span class=""hp-nearby-meta"">")

            if hotel.Rating.HasValue then
                sb.Append("<span class=""hp-nearby-rating"">").Append(HotelsFormat.H(HotelsFormat.FormatRating(hotel.Rating.Value)))
                sb.Append("</span>")
            end if

            if hotel.DistanceKm.HasValue then
                sb.Append("<span class=""hp-nearby-distance"">").Append(HotelsFormat.H(DistanceLabel(hotel.DistanceKm.Value)))
                sb.Append("</span>")
            end if

            sb.Append("</span>")

            ' Цена на выбранные сутки — или «Нет мест», как и везде на этой странице.
            if hotel.Price.HasValue then
                sb.Append("<span class=""hp-nearby-price"">от ")
                sb.Append(HotelsFormat.H(HotelRoomsBlock.MoneyLabel(hotel.Price.Value, hotel.Currency)))
                sb.Append("</span>")
            else
                sb.Append("<span class=""hp-nearby-price is-empty"">Нет мест</span>")
            end if

            sb.Append("</span></a>")

            return sb.ToString()
        End Function

        ''' <summary>«350 м» или «1,2 км» — метрами до километра, дальше километрами с одним
        ''' знаком. Та же мерка, что в блоке «Рядом с гостиницей» на этой же странице.</summary>
        Private Shared Function DistanceLabel(km as double) as string
            dim ru as CultureInfo = CultureInfo.GetCultureInfo("ru-RU")

            if km < 1 then
                return CInt(Math.Round(km * 1000 / 10.0)) * 10 & " м"
            end if

            return km.ToString("0.#", ru) & " км"
        End Function

    End Class

End Namespace
