Imports System
Imports System.Collections.Generic
Imports System.Configuration
Imports System.Globalization
Imports System.Linq
Imports System.Text
Imports System.Web

Namespace HotelsApp

    ''' <summary>
    ''' Блок «Свободные номера на сегодня» на странице гостиницы — готовая разметка.
    '''
    ''' Отдельным классом, а не функциями страницы, потому что рисует его не страница:
    ''' разметка уходит в браузер отдельным запросом (HotelRooms.ashx), а страница ставит
    ''' вместо блока пустое место с адресом ручки. Так сделано затем же, что и с
    ''' фотографиями (HotelPhotos.ashx): ответ партнёра — это HTTPS-вызов, и пока он шёл в
    ''' Page_Load, документ отдавался заметно дольше. Теперь страница приходит сразу, а
    ''' номера доезжают следом.
    '''
    ''' Источник — hotels/hotel/offers (YandexTravelClient.FetchHotelOffersCached): настоящий
    ''' список номеров с тарифами. У карточки поиска в top_offers лежит лишь короткая
    ''' выжимка, из неё номер обычно ровно один.
    '''
    ''' Даты — сегодня и завтра, гостей двое: те же, что подставлены в форму «Даты и гости»
    ''' и в ссылку брони. Другие даты человек выбирает в форме и уходит к партнёру — своей
    ''' брони у сайта нет, пересчитать нам нечем.
    '''
    ''' Пустая строка означает «показывать нечего», и тогда страница убирает блок целиком:
    ''' заголовок «свободные номера» над пустым местом читался бы как «мест нет», а это
    ''' другое утверждение — партнёр мог и просто не ответить.
    ''' </summary>
    Public Class HotelRoomsBlock

        ''' <summary>Гостей, на которых спрашиваем цены, когда в адресе их нет. ОДИН — то же
        ''' число, что в форме страницы, в ссылке брони и в карточках лендинга
        ''' (Landing.StayAdults): цена на странице и цена по переходу должны быть посчитаны на
        ''' одних и тех же гостей, а человек, пришедший с карточки «1 ночь, 1 взрослый», не
        ''' должен увидеть здесь цену на двоих.</summary>
        ' Эти три предела открыты наружу (Public): по ним же проверяет сутки календарь
        ' цен (HotelCalendarPrices), и второй список тех же чисел рано или поздно разошёлся
        ' бы с этим.
        Public Const DefaultAdults As Integer = 1

        ''' <summary>
        ''' Разбор дат и гостей, пришедших в адресе: «сколько суток и на скольких человек
        ''' показывать номера».
        '''
        ''' Одна функция на двоих, и это важно: даты читает и страница (чтобы подставить их в
        ''' форму «Даты и гости» и в адрес ручки), и сама ручка (чтобы спросить партнёра).
        ''' Разойдись правила проверки — человек видел бы в форме одни сутки, а цены под ней
        ''' за другие.
        '''
        ''' Значения приходят из адреса, то есть от кого угодно, и уходят в запрос к
        ''' партнёру. Поэтому проверка строгая:
        '''   формат строго yyyy-MM-dd, никаких «вольных» разборов;
        '''   заезд не раньше сегодня — прошедшие сутки партнёр всё равно не продаст;
        '''   выезд строго позже заезда;
        '''   не больше MaxStayNights суток — защита от ?checkout=2099-01-01;
        '''   гостей от одного до MaxAdults.
        ''' Не сошлось хоть что-то — берутся СУТКИ ПО УМОЛЧАНИЮ целиком, сегодня и завтра.
        ''' Не вперемешку: заезд из адреса с выездом по умолчанию дал бы отрицательную
        ''' длительность или чужие сутки.
        ''' </summary>
        Public Const MaxStayNights As Integer = 30
        Public Const MaxAdults As Integer = 10

        Public Shared Sub ResolveStay(checkInText as string, checkOutText as string, adultsText as string,
                                      ByRef checkIn as Date, ByRef checkOut as Date, ByRef adults as integer)
            checkIn = DateTime.Today
            checkOut = DateTime.Today.AddDays(1)
            adults = DefaultAdults

            dim requestedIn as Date
            dim requestedOut as Date

            if Date.TryParseExact(if(checkInText, ""), "yyyy-MM-dd", CultureInfo.InvariantCulture,
                                  DateTimeStyles.None, requestedIn) andalso
               Date.TryParseExact(if(checkOutText, ""), "yyyy-MM-dd", CultureInfo.InvariantCulture,
                                  DateTimeStyles.None, requestedOut) then

                dim nights as integer = CInt((requestedOut - requestedIn).TotalDays)

                if requestedIn >= DateTime.Today andalso nights >= 1 andalso nights <= MaxStayNights then
                    checkIn = requestedIn
                    checkOut = requestedOut
                end if
            end if

            dim requestedAdults as integer
            if integer.TryParse(if(adultsText, ""), NumberStyles.Integer, CultureInfo.InvariantCulture, requestedAdults) andalso
               requestedAdults >= 1 andalso requestedAdults <= MaxAdults then
                adults = requestedAdults
            end if
        End Sub

        ''' <summary>
        ''' Имя cookie с выбранными сутками: «заезд.выезд.взрослые», живёт до закрытия
        ''' браузера. Её пишет и страница гостиницы (когда сутки пришли в адресе), и форма
        ''' «Даты и гости» из браузера (hotel-booking.js), а читают — ResolveRequestStay
        ''' ниже и ключ серверного кэша. Имя одно на всех и лежит здесь, рядом с разбором.
        '''
        ''' Разделитель точка: System.Web кодирует значение cookie при записи и раскодирует
        ''' при чтении, а JavaScript пишет её как есть — символ, который одна сторона
        ''' закодировала бы, а другая нет, развёл бы их. Точка, дефис и цифры не кодируются
        ''' никем.
        ''' </summary>
        Public Const StayCookieName as string = "stay"

        ''' <summary>
        ''' Сутки и гости ЭТОГО ЗАХОДА: сначала адрес, потом cookie, потом сегодня-завтра.
        '''
        ''' Порядок именно такой. Адрес главнее всего: по ссылке с живого поиска человек
        ''' пришёл ИМЕННО на эти сутки, и прошлый выбор тут ни при чём. Нет адреса — берём,
        ''' что он выбирал раньше. Нет и этого — сегодня и завтра, как было всегда.
        '''
        ''' Проверка во всех трёх случаях одна (ResolveStay выше): cookie правит кто угодно,
        ''' доверять ей не больше, чем адресу. Протухшие даты она же и отсечёт — заезд
        ''' раньше сегодняшнего не проходит.
        '''
        ''' Живёт здесь, а не на странице, потому что спрашивают эти сутки двое: сама
        ''' страница (форма, адрес ручки номеров, ссылка брони, карточка из поиска) и ключ
        ''' серверного кэша страницы (Global.asax/GetVaryByCustomString). Разойдись у них
        ''' правила хоть на шаг — кэш отдал бы человеку страницу, собранную на другие сутки,
        ''' и поймать такое по жалобе было бы почти нельзя.
        '''
        ''' fromQuery — сутки взяты из адреса и приняты проверкой. По нему страница решает,
        ''' запоминать ли их в cookie: запоминается только осознанный выбор, сделанный
        ''' человеком на другой странице, а не подставленные по умолчанию сегодня-завтра.
        ''' </summary>
        Public Shared Sub ResolveRequestStay(request as HttpRequest,
                                             byref checkIn as Date, byref checkOut as Date,
                                             byref adults as integer, byref fromQuery as boolean)
            fromQuery = False

            dim queryIn as string = if(request.QueryString("checkin"), "")
            dim queryOut as string = if(request.QueryString("checkout"), "")
            dim queryAdults as string = if(request.QueryString("adults"), "")

            if queryIn.Length > 0 andalso queryOut.Length > 0 then
                ResolveStay(queryIn, queryOut, queryAdults, checkIn, checkOut, adults)

                ' Приняты ли сутки из адреса, видно только обратным сравнением: негодные
                ' ResolveStay отвергает парой и подставляет сегодня-завтра, ничего об этом
                ' не сообщая. Совпало со строкой адреса — значит оттуда и взято. Гостей в
                ' адресе может не быть вовсе, и это нормально: их тогда двое по умолчанию.
                fromQuery = (checkIn.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) = queryIn andalso
                             checkOut.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) = queryOut andalso
                             (queryAdults.Length = 0 orelse
                              queryAdults = adults.ToString(CultureInfo.InvariantCulture)))
                return
            end if

            dim cookie as HttpCookie = request.Cookies(StayCookieName)

            if cookie isnot nothing then
                dim parts as string() = Convert.ToString(cookie.Value).Split("."c)

                if parts.Length = 3 then
                    ResolveStay(parts(0), parts(1), parts(2), checkIn, checkOut, adults)
                    return
                end if
            end if

            ResolveStay("", "", "", checkIn, checkOut, adults)
        End Sub

        ''' <summary>
        ''' Те же сутки одной строкой «заезд.выезд.взрослые» — для ключа серверного кэша
        ''' страницы гостиницы (VaryByCustom="stay", см. Global.asax).
        '''
        ''' Ключ — это РЕЗУЛЬТАТ разбора, а не то, что прислал клиент, и в этом вся суть.
        ''' Один посетитель пришёл с датами в адресе, другой с теми же в cookie, третий без
        ''' всего — показать им надо одно и то же, и общая копия в кэше у них одна. А тот,
        ''' у кого в cookie свои сутки, попадёт в свою копию и чужих суток не увидит.
        ''' Негодные значения все сходятся в одну строку сегодня-завтра: подделкой cookie
        ''' кэш не размножить сверх того, что и так возможно датами в адресе.
        '''
        ''' Заодно строка несёт в себе сегодняшнее число (сутки по умолчанию — это сегодня
        ''' и завтра), так что копия, собранная на вчерашние «сегодня-завтра», в полночь
        ''' перестаёт находиться сама.
        '''
        ''' Подпись адреса здесь не проверяется, и это не упущение: страница сама уводит
        ''' заход с неподписанными сутками на адрес без них, не дойдя до отрисовки (см.
        ''' StayQueryAccepted в HotelPage.aspx.vb), а редирект в кэш не кладётся. То есть
        ''' ключ и готовая копия расходятся только там, где копии и не будет.
        ''' </summary>
        Public Shared Function RequestStayKey(request as HttpRequest) as string
            dim checkIn as Date
            dim checkOut as Date
            dim adults as integer
            dim fromQuery as boolean

            ResolveRequestStay(request, checkIn, checkOut, adults, fromQuery)

            return checkIn.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) & "." &
                   checkOut.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) & "." &
                   adults.ToString(CultureInfo.InvariantCulture)
        End Function

        ''' <summary>
        ''' Готовая разметка блока по hotel_id. "" — показывать нечего.
        '''
        ''' Ключи партнёра остаются здесь, на сервере: в браузер уходит только hotel_id — тот
        ''' же приём, что в HotelPhotos.ashx и CitySuggest.ashx.
        ''' </summary>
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
            ' в заголовок Authorization не пропускает сам HttpWebRequest (как в HotelPage.aspx.vb).
            oauthToken = new String(oauthToken.Where(function(c) not Char.IsControl(c)).ToArray()).Trim()
            if string.IsNullOrEmpty(oauthToken) then
                return ""
            end if

            dim affiliateClid as string = ConfigurationManager.AppSettings("YandexTravelAffiliateClid")

            ' Сутки и гости — из адреса, с проверкой (см. ResolveStay). Так человек, пришедший
            ' с живого поиска, видит номера на ТЕ ЖЕ даты, что искал, а не на сегодня.
            dim checkIn as Date
            dim checkOut as Date
            dim adults as integer
            ResolveStay(checkInText, checkOutText, adultsText, checkIn, checkOut, adults)

            dim offers as YandexHotelOffers = Nothing

            Try
                offers = YandexTravelClient.FetchHotelOffersCached(
                    hotelId.Trim(),
                    checkIn.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                    checkOut.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                    adults, oauthToken, affiliateClid)
            Catch ex as Exception
                ' Номера — не то, ради чего страница существует: сорвался запрос, значит
                ' партнёр не ответил, и блок скажет об этом строкой (offers остаётся
                ' Nothing). Падать страница из-за номеров не должна.
                offers = Nothing
            End Try

            dim hasRooms as boolean = offers isnot nothing andalso
                                      offers.Rooms isnot nothing andalso offers.Rooms.Count > 0
            dim sb as new StringBuilder()

            ' «на сегодня» — только когда это правда сегодня: человек мог прийти с живого
            ' поиска на другие даты, и заголовок обязан это признавать.
            sb.Append("<h3 class=""hp-rooms-title"">Свободные номера ")
            sb.Append(If(checkIn = DateTime.Today, "на сегодня", "на выбранные даты"))
            sb.Append("</h3>")
            sb.Append(TermsHtml(checkIn, checkOut, adults,
                                StayTimesHtml(hotelId.Trim(), oauthToken, affiliateClid)))

            ' Предложений нет — пишем об этом, а не прячем блок: пустое место под
            ' заголовком «Даты и гости» читается как недогрузившаяся страница, и владелец
            ' просил этого не допускать.
            '
            ' Две разные надписи, и разница не придирка. Партнёр ответил и предложений не
            ' дал — «мест нет», это его ответ. Партнёр не ответил вовсе — так и пишем:
            ' утверждать «мест нет» там, где мы просто не дозвонились, значит отправить
            ' человека искать в другом месте, хотя места, возможно, есть.
            '
            ' Признак complete в этом решении НЕ участвует. Раньше участвовал, и это было
            ' ошибкой: у гостиницы без свободных номеров партнёру нечего собирать, ответ
            ' приходит пустым и недособранным разом — и блок молчал всегда.
            if not hasRooms then
                return sb.Append(If(offers is nothing, UnknownHtml(), EmptyHtml())).ToString()
            end if

            ' data-cheapest — самое дешёвое предложение гостиницы на ЭТИ сутки, строкой.
            ' Его забирает скрипт и ставит в верхнюю кнопку «Выбрать» (см. hotel-booking.js):
            ' у сервера живой цены на выбранные сутки нет, а здесь она уже посчитана, и
            ' считать её второй раз, другим запросом, было бы расточительством.
            dim cheapest as YandexRoomOffer = CheapestOfferOfHotel(offers)

            ' Ни одного номера с ценой — показывать нечего, и читается это так же, как
            ' пустой ответ. Заголовок уже написан выше.
            if cheapest is nothing then
                return sb.Append(EmptyHtml()).ToString()
            end if

            ' Сутки числом — для подписи «за N ночей» у каждой цены. Партнёр присылает
            ' цену за весь период, а не за ночь, и подпись «за 1 ночь» при трёхдневном
            ' заходе врала: та же цена, но обещанная за треть срока.
            dim nights as integer = CInt((checkOut - checkIn).TotalDays)

            sb.Append("<ul class=""hp-rooms-list"" data-cheapest=""")
            sb.Append(HotelsFormat.H(MoneyText(cheapest.Price.Value, cheapest.Currency)))
            sb.Append(""">")

            for each room as YandexRoom in offers.Rooms
                dim roomOffers as List(Of YandexRoomOffer) = PricedOffers(room)
                if roomOffers.Count = 0 then
                    Continue For
                end if

                dim roomName as string = room.Name
                if string.IsNullOrEmpty(roomName) then
                    roomName = "Номер"
                end if

                sb.Append("<li class=""hp-room"">")

                ' Шапка номера: слева фотографии, справа название, кровати и удобства. Всё
                ' это общее для тарифов — потому и вынесено над ними, как у партнёра.
                sb.Append("<div class=""hp-room-head"">")
                sb.Append(GalleryHtml(room, roomName))

                sb.Append("<div class=""hp-room-text"">")
                sb.Append("<h4 class=""hp-room-name"">").Append(HotelsFormat.H(roomName)).Append("</h4>")
                sb.Append(FactsHtml(room))
                sb.Append("</div>")
                sb.Append("</div>")

                ' Тарифы — строками под шапкой. Раньше показывался только самый дешёвый, и
                ' это скрывало главный выбор: у одного и того же номера бывает «без
                ' питания» за 5 848 и «с завтраком» за 10 089, и решает человек именно
                ' между ними. Так же устроена и карточка у партнёра.
                sb.Append("<ul class=""hp-room-offers"">")

                dim shown as integer = 0
                for each offer as YandexRoomOffer in roomOffers
                    if shown >= MaxOffersPerRoom then
                        Exit For
                    end if
                    shown += 1

                    sb.Append("<li class=""hp-room-offer"">")

                    sb.Append("<div class=""hp-room-offer-text"">")

                    ' Питание — цветной пометкой: с питанием зелёным, без питания жёлтым.
                    ' Класс даёт MealClass, он же решает, когда цвета нет вовсе.
                    if not string.IsNullOrEmpty(offer.MealTypeName) then
                        sb.Append("<span class=""hp-room-meal ").Append(MealClass(offer.MealTypeName))
                        sb.Append(""">").Append(HotelsFormat.H(offer.MealTypeName)).Append("</span>")
                    end if

                    ' Условия отмены — рядом с питанием: и то, и другое про тариф, и
                    ' спрашивают их об одном и том же — «что я получу за эти деньги».
                    ' Внутри пометки лежит и срок бесплатной отмены, и правила по шагам
                    ' под знаком вопроса — см. RefundHtml.
                    sb.Append(RefundHtml(offer))

                    dim terms as string = TermsOfOffer(room, offer)
                    if terms.Length > 0 then
                        sb.Append("<span class=""hp-room-note"">").Append(HotelsFormat.H(terms)).Append("</span>")
                    end if

                    sb.Append("</div>")

                    sb.Append("<div class=""hp-room-buy"">")
                    sb.Append("<span class=""hp-room-price"">").Append(HotelsFormat.H(PriceText(offer))).Append("</span>")

                    ' Старая цена и процент — только когда партнёр прислал и то и другое, и
                    ' зачёркнутая действительно больше нынешней. Иначе скидка выглядела бы
                    ' выдуманной, а это худшее, что можно написать рядом с ценой.
                    if offer.StrikethroughPrice.HasValue andalso offer.Price.HasValue andalso
                       offer.StrikethroughPrice.Value > offer.Price.Value then
                        sb.Append("<span class=""hp-room-old"">")

                        if offer.DiscountPercent.HasValue andalso offer.DiscountPercent.Value > 0 then
                            sb.Append("<span class=""hp-room-sale"">−")
                            sb.Append(offer.DiscountPercent.Value.ToString(CultureInfo.InvariantCulture))
                            sb.Append("%</span> ")
                        end if

                        sb.Append("<s>").Append(HotelsFormat.H(MoneyText(offer.StrikethroughPrice.Value, offer.Currency))).Append("</s>")
                        sb.Append("</span>")
                    end if

                    sb.Append("<span class=""hp-room-per"">за ").Append(NightsPhrase(nights)).Append("</span>")
                    sb.Append("</div>")

                    if not string.IsNullOrEmpty(offer.BookingUrl) then
                        sb.Append("<a class=""hp-room-book"" href=""").Append(HotelsFormat.H(offer.BookingUrl))
                        sb.Append(""" rel=""nofollow noindex"">Забронировать</a>")
                    end if

                    sb.Append("</li>")
                next

                ' Тарифов больше, чем показали. Молчать об этом нельзя: человек решит, что
                ' выбор исчерпан. Ссылка ведёт туда же, куда кнопки тарифов, — на страницу
                ' этого номера у партнёра, где перечислены все.
                if roomOffers.Count > shown then
                    dim moreUrl as string = roomOffers(0).BookingUrl
                    dim moreCount as integer = roomOffers.Count - shown

                    if not string.IsNullOrEmpty(moreUrl) then
                        sb.Append("<li class=""hp-room-offer is-more""><a class=""hp-room-more"" href=""")
                        sb.Append(HotelsFormat.H(moreUrl))
                        sb.Append(""" rel=""nofollow noindex"">Ещё ")
                        sb.Append(TariffsPhrase(moreCount))
                        sb.Append("</a></li>")
                    end if
                end if

                sb.Append("</ul>")
                sb.Append("</li>")
            next
            sb.Append("</ul>")

            return sb.ToString()
        End Function

        ''' <summary>
        ''' Отчёт для диагностики (&debug=1 к адресу ручки): что спросили у партнёра и что
        ''' он ответил — целиком, как пришло.
        '''
        ''' Нужен ровно для одного: в ответе есть cancellation с refund_type и refund_rules,
        ''' а какие у них бывают значения, по документации не видно. Пока не видно — и
        ''' условия отмены на странице не пишутся: сказать человеку о его деньгах то, чего
        ''' мы не знаем, нельзя. Этот отчёт показывает настоящие значения, и по ним подпись
        ''' пишется уже без догадок.
        '''
        ''' Запрос идёт мимо кэша, своим клиентом: кэш отдаёт разобранный ответ, а здесь
        ''' нужен сырой. Поэтому отчёт — только по &debug=1 и только руками.
        ''' </summary>
        Public Shared Function DebugText(hotelId as string, checkInText as string, checkOutText as string,
                                         adultsText as string) as string
            dim sb as new StringBuilder()
            sb.AppendLine("=== номера: диагностика ===")
            sb.AppendLine("hotel_id: " & if(hotelId, ""))

            dim oauthToken as string = ConfigurationManager.AppSettings("YandexTravelOAuthToken")
            if string.IsNullOrEmpty(oauthToken) then
                sb.AppendLine("токен YandexTravelOAuthToken: НЕ ЗАДАН в web.config — ручка вернёт пусто")
                return sb.ToString()
            end if

            oauthToken = new String(oauthToken.Where(function(c) not Char.IsControl(c)).ToArray()).Trim()
            sb.AppendLine("токен YandexTravelOAuthToken: задан, " &
                          oauthToken.Length.ToString(CultureInfo.InvariantCulture) & " символов")

            dim checkIn as Date
            dim checkOut as Date
            dim adults as integer
            ResolveStay(checkInText, checkOutText, adultsText, checkIn, checkOut, adults)

            sb.AppendLine("сутки: " & checkIn.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) &
                          " — " & checkOut.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) &
                          ", гостей " & adults.ToString(CultureInfo.InvariantCulture))
            sb.AppendLine()

            dim affiliateClid as string = ConfigurationManager.AppSettings("YandexTravelAffiliateClid")
            dim client as new YandexTravelClient(oauthToken, affiliateClid)
            dim offers as YandexHotelOffers = Nothing
            dim failure as string = ""

            Try
                offers = client.FetchHotelOffers(if(hotelId, "").Trim(),
                                                 checkIn.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                                                 checkOut.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                                                 adults)
            Catch ex as Exception
                failure = ex.Message
            End Try

            sb.AppendLine("адрес запроса: " & if(client.LastRequestUrl, ""))
            sb.AppendLine("код ответа: " & client.LastStatusCode.ToString(CultureInfo.InvariantCulture))

            if failure.Length > 0 then
                sb.AppendLine("исключение: " & failure)
            end if

            if offers is nothing then
                sb.AppendLine("разобрано: НИЧЕГО (партнёр не ответил или ответ не разобрался)")
            else
                sb.AppendLine("разобрано: complete=" & offers.Complete.ToString() &
                              ", номеров " & offers.Rooms.Count.ToString(CultureInfo.InvariantCulture))

                for each room as YandexRoom in offers.Rooms
                    sb.AppendLine()
                    sb.AppendLine("  номер: " & if(room.Name, ""))

                    if room.Offers isnot nothing then
                        for each offer as YandexRoomOffer in room.Offers
                            sb.AppendLine("    тариф: " & if(offer.Name, ""))
                            sb.AppendLine("      цена: " &
                                          if(offer.Price.HasValue,
                                             offer.Price.Value.ToString(CultureInfo.InvariantCulture), "нет") &
                                          " " & if(offer.Currency, ""))
                            sb.AppendLine("      питание: " & if(offer.MealTypeName, ""))
                            ' Ради этих двух строк отчёт и существует.
                            sb.AppendLine("      refund_type: " & if(offer.RefundType, ""))
                            sb.AppendLine("      refund_rules: " & if(offer.RefundRulesRaw, ""))
                        next
                    end if
                next
            end if

            sb.AppendLine()
            sb.AppendLine("=== ответ партнёра как есть ===")
            sb.AppendLine(Cut(client.LastRawResponse, 40000))

            return sb.ToString()
        End Function

        ''' <summary>Обрезка длинного текста для отчёта: ответ партнёра бывает в сотни
        ''' килобайт, а в отчёте нужен его вид, а не весь объём.</summary>
        Private Shared Function Cut(value as string, limit as integer) as string
            if string.IsNullOrEmpty(value) then
                return "(пусто)"
            end if

            if value.Length <= limit then
                return value
            end if

            return value.Substring(0, limit) & vbLf & "… (обрезано, всего " &
                   value.Length.ToString(CultureInfo.InvariantCulture) & " символов)"
        End Function

        ''' <summary>
        ''' «Мест нет» — строка вместо списка номеров. Отдельной функцией, потому что
        ''' случаев два: пустой ответ партнёра и ответ, в котором ни у одного номера нет
        ''' цены. Читаются они одинаково.
        '''
        ''' Про соседние даты словами не пишем: полоса цен приезжает своим запросом и может
        ''' не приехать вовсе, а подпись, указывающая на пустое место, хуже её отсутствия.
        ''' </summary>
        Private Shared Function EmptyHtml() as string
            return "<p class=""hp-rooms-empty"">На эти даты мест нет.</p>"
        End Function

        ''' <summary>
        ''' Партнёр не ответил — об этом и пишем. Не «мест нет»: мы этого не знаем, а
        ''' человек по такой надписи уйдёт искать в другое место.
        ''' </summary>
        Private Shared Function UnknownHtml() as string
            return "<p class=""hp-rooms-empty is-unknown"">Не удалось узнать наличие мест. Обновите страницу через минуту.</p>"
        End Function

        ''' <summary>
        ''' Маленькая галерея фотографий номера: один снимок в коробке, стрелки и счётчик
        ''' «1/5». Листает hotel-booking.js, подменяя src у того же img.
        '''
        ''' Почему один img, а не все сразу под display: none. Скрытые картинки браузер всё
        ''' равно качает, и страница с пятью номерами по шесть снимков утянула бы тридцать
        ''' файлов ради шести показанных. Адреса остальных лежат строкой в data-photos и
        ''' ничего не весят.
        '''
        ''' Снимков нет — пусто: карточка без картинки выглядит нормально, а серый
        ''' прямоугольник на её месте читается как несработавшая загрузка.
        '''
        ''' Снимок один — ни стрелок, ни счётчика: листать нечего, а кнопки, которые ничего
        ''' не делают, хуже их отсутствия. Полноэкранный просмотр при этом работает и у
        ''' одного снимка: по клику он открывается во весь экран, как и у остальных.
        ''' </summary>
        Private Shared Function GalleryHtml(room as YandexRoom, roomName as string) as string
            if room is nothing orelse room.ImageUrls is nothing orelse room.ImageUrls.Count = 0 then
                return ""
            end if

            dim sb as new StringBuilder()
            dim count as integer = room.ImageUrls.Count

            ' В карточке показываем маленький снимок, а в data-photos кладём крупные: по
            ' ним работает полноэкранный просмотрщик, и мелкий кадр там был бы мыльным.
            ' Веса это не добавляет — крупные не качаются, пока человек не нажал.
            dim thumb as string = room.ThumbUrl
            if string.IsNullOrEmpty(thumb) then
                thumb = room.ImageUrls(0)
            end if

            sb.Append("<div class=""hp-room-gallery"" data-index=""0""")

            ' Адреса — одной строкой через вертикальную черту; в самих адресах её нет,
            ' такие отброшены при разборе (см. ParseRoomImages).
            sb.Append(" data-photos=""").Append(HotelsFormat.H(string.Join("|", room.ImageUrls)))
            sb.Append("""")

            sb.Append(">")

            sb.Append("<img class=""hp-room-photo"" src=""").Append(HotelsFormat.H(thumb))
            sb.Append(""" alt=""").Append(HotelsFormat.H(roomName))
            sb.Append(""" loading=""lazy"" decoding=""async"" width=""160"" height=""120"" />")

            if count > 1 then
                sb.Append("<button type=""button"" class=""hp-room-nav hp-room-prev"" aria-label=""Предыдущее фото"">&#8249;</button>")
                sb.Append("<button type=""button"" class=""hp-room-nav hp-room-next"" aria-label=""Следующее фото"">&#8250;</button>")
                sb.Append("<span class=""hp-room-count"">1/").Append(count.ToString(CultureInfo.InvariantCulture)).Append("</span>")
            end if

            sb.Append("</div>")

            return sb.ToString()
        End Function

        ''' <summary>
        ''' Плашки «Заезд с 14:00» и «Выезд до 12:00» — к тем же условиям, что сутки и гости.
        ''' Просил владелец: время заселения спрашивают сразу после дат, и место ему здесь,
        ''' а не внизу страницы среди прочих сведений.
        '''
        ''' Часы приходят из hotels/hotel (check_in/check_out), и ответ почти наверняка уже
        ''' в кэше: ту же карточку страница запросила, когда рисовала себя (кэш на шесть
        ''' часов). Пусто там — спрашиваем свою базу: у части гостиниц часы есть только в
        ''' ней, и первая же проверка на боевом это показала.
        '''
        ''' Нет ни там, ни там — плашек просто не будет: придумывать «с 14:00» нельзя, это
        ''' условие заселения.
        ''' </summary>
        Private Shared Function StayTimesHtml(hotelId as string, oauthToken as string,
                                              affiliateClid as string) as string
            dim checkInTime as string = ""
            dim checkOutTime as string = ""

            ' Сначала партнёр: у hotels/hotel часы приходят разложенными на «с» и «до».
            dim details as YandexHotelDetails = Nothing

            Try
                details = YandexTravelClient.FetchHotelDetailsCached(hotelId, oauthToken, affiliateClid)
            Catch ex as Exception
                details = Nothing
            End Try

            if details isnot nothing then
                checkInTime = TimeRange(details.CheckInFrom, details.CheckInUntil)
                checkOutTime = TimeRange(details.CheckOutFrom, details.CheckOutUntil)
            end if

            ' Запас — своя база: в ней часы лежат готовой строкой («с 14:00»), и у части
            ' гостиниц они есть именно там, а в ответе партнёра check_in пуст. Ровно так же
            ' поступает и сама страница (CheckInText в HotelPage.aspx.vb), только в обратном
            ' порядке — ей база ближе, она из неё и собрана.
            '
            ' Запрос по одному идентификатору и по ключу: дешевле, чем молчание на странице.
            if checkInTime.Length = 0 orelse checkOutTime.Length = 0 then
                Try
                    dim rows as Dictionary(Of String, BigDataHotel) =
                        HotelsDb.FetchBigDataHotelsByIds(new List(Of String) from {hotelId})

                    dim row as BigDataHotel = Nothing
                    if rows isnot nothing andalso rows.TryGetValue(hotelId, row) andalso row isnot nothing then
                        if checkInTime.Length = 0 andalso not string.IsNullOrEmpty(row.CheckIn) then
                            checkInTime = row.CheckIn.Trim()
                        end if
                        if checkOutTime.Length = 0 andalso not string.IsNullOrEmpty(row.CheckOut) then
                            checkOutTime = row.CheckOut.Trim()
                        end if
                    end if
                Catch ex as Exception
                    ' База не ответила — плашек просто не будет.
                End Try
            end if

            dim sb as new StringBuilder()

            if checkInTime.Length > 0 then
                sb.Append("<span class=""hp-rooms-term is-time"">Заезд ").Append(HotelsFormat.H(checkInTime)).Append("</span>")
            end if

            if checkOutTime.Length > 0 then
                sb.Append("<span class=""hp-rooms-term is-time"">Выезд ").Append(HotelsFormat.H(checkOutTime)).Append("</span>")
            end if

            return sb.ToString()
        End Function

        ''' <summary>«с 14:00», «с 14:00 до 23:00», «до 12:00» — то же правило, что у строки
        ''' фактов на странице (FormatTimeRange в HotelPage.aspx.vb). Пусто — часов нет.</summary>
        Private Shared Function TimeRange(fromTime as string, untilTime as string) as string
            dim hasFrom as boolean = not string.IsNullOrEmpty(fromTime)
            dim hasUntil as boolean = not string.IsNullOrEmpty(untilTime)

            if hasFrom andalso hasUntil then
                return "с " & fromTime & " до " & untilTime
            end if
            if hasFrom then
                return "с " & fromTime
            end if
            if hasUntil then
                return "до " & untilTime
            end if

            return ""
        End Function

        ''' <summary>
        ''' Подпись под заголовком: на какие сутки и на скольких гостей эти цены. Без неё
        ''' число на экране ничего не значит — цена всегда за конкретные сутки.
        '''
        ''' Не строкой, а плашками, просил владелец: серое предложение под серым заголовком
        ''' читалось как примечание мелким шрифтом, хотя это условия, по которым посчитаны
        ''' все цены ниже. Плашки те же по духу, что у удобств номера, и взгляд выхватывает
        ''' из них нужное — сутки, гостей, за что цена.
        ''' </summary>
        Private Shared Function TermsHtml(checkIn as Date, checkOut as Date, adults as integer,
                                          timesHtml as string) as string
            dim ru as CultureInfo = CultureInfo.GetCultureInfo("ru-RU")
            dim nights as integer = CInt((checkOut - checkIn).TotalDays)

            dim period as string
            if nights = 1 then
                period = "Ночь " & checkIn.ToString("d MMMM", ru) & " — " & checkOut.ToString("d MMMM", ru)
            else
                period = "С " & checkIn.ToString("d MMMM", ru) & " по " & checkOut.ToString("d MMMM", ru) &
                         ", " & NightsPhrase(nights)
            end if

            dim sb as new StringBuilder()
            sb.Append("<p class=""hp-rooms-terms"">")
            sb.Append("<span class=""hp-rooms-term is-dates"">").Append(HotelsFormat.H(period)).Append("</span>")
            sb.Append("<span class=""hp-rooms-term"">").Append(HotelsFormat.H(AdultsPhrase(adults))).Append("</span>")
            sb.Append("<span class=""hp-rooms-term is-note"">Цена за всё проживание</span>")

            ' Часы заезда и выезда — здесь же, рядом с сутками: это тоже условия, и
            ' спрашивают их сразу после дат.
            if not string.IsNullOrEmpty(timesHtml) then
                sb.Append(timesHtml)
            end if

            sb.Append("</p>")

            return sb.ToString()
        End Function

        ''' <summary>«3 ночи» — со склонением: 1 ночь, 2-4 ночи, 5 ночей. Исключения 11-14
        ''' учтены.</summary>
        Private Shared Function NightsPhrase(count as integer) as string
            dim lastTwo as integer = count Mod 100
            dim last as integer = count Mod 10

            if lastTwo >= 11 andalso lastTwo <= 14 then
                return count & " ночей"
            end if

            if last = 1 then
                return count & " ночь"
            end if

            if last >= 2 andalso last <= 4 then
                return count & " ночи"
            end if

            return count & " ночей"
        End Function

        ''' <summary>«2 взрослых» — у этого слова от двух и дальше форма одна, своя только у
        ''' единицы: «1 взрослый». Исключения 11-14 всё равно учитываем, чтобы «21 взрослый»
        ''' не стал «21 взрослых».</summary>
        Private Shared Function AdultsPhrase(count as integer) as string
            dim lastTwo as integer = count Mod 100

            if count Mod 10 = 1 andalso (lastTwo < 11 orelse lastTwo > 14) then
                return count & " взрослый"
            end if

            return count & " взрослых"
        End Function

        ''' <summary>
        ''' Тарифы номера с ценой, от дешёвого к дорогому. Без цены тариф не показываем:
        ''' строка «Забронировать» без числа рядом ничего не обещает.
        ''' </summary>
        Private Shared Function PricedOffers(room as YandexRoom) as List(Of YandexRoomOffer)
            if room is nothing orelse room.Offers is nothing then
                return new List(Of YandexRoomOffer)
            end if

            return room.Offers.
                Where(function(o) o isnot nothing andalso o.Price.HasValue).
                OrderBy(function(o) o.Price.Value).
                ToList()
        End Function

        ''' <summary>Сколько тарифов одного номера показываем. Обычно их два-три, но
        ''' попадаются гостиницы с десятком: страница от этого растянулась бы на экраны,
        ''' а остальные видны у партнёра по ссылке «Ещё N тарифов».</summary>
        Private Const MaxOffersPerRoom As Integer = 4

        ''' <summary>«3 тарифа» — со склонением, для ссылки «Ещё …».</summary>
        Private Shared Function TariffsPhrase(count as integer) as string
            dim lastTwo as integer = count Mod 100
            dim last as integer = count Mod 10

            if lastTwo >= 11 andalso lastTwo <= 14 then
                return count & " тарифов"
            end if
            if last = 1 then
                return count & " тариф"
            end if
            if last >= 2 andalso last <= 4 then
                return count & " тарифа"
            end if

            return count & " тарифов"
        End Function

        ''' <summary>
        ''' Самый дешёвый тариф номера. В карточке теперь показываются все его тарифы
        ''' (см. PricedOffers), а этот нужен там, где у номера должно быть одно число: в
        ''' цене гостиницы «от» (CheapestOfferOfHotel) и в полосе соседних дат.
        '''
        ''' Тарифы без цены не рассматриваем: сравнивать нечего и показывать нечего.
        ''' </summary>
        Private Shared Function CheapestOffer(room as YandexRoom) as YandexRoomOffer
            if room is nothing orelse room.Offers is nothing then
                return Nothing
            end if

            return room.Offers.
                Where(function(o) o isnot nothing andalso o.Price.HasValue).
                OrderBy(function(o) o.Price.Value).
                FirstOrDefault()
        End Function

        ''' <summary>
        ''' Самое дешёвое предложение ГОСТИНИЦЫ — по всем её номерам сразу. Это и есть та
        ''' цена, что показывают словом «от»: в полосе цен на соседние даты
        ''' (HotelDatesStrip) и везде, где нужен ориентир по гостинице, а не по номеру.
        '''
        ''' Живёт здесь, рядом с CheapestOffer, нарочно: правило «самое дешёвое» должно быть
        ''' одно. Разойдись они — в полосе стояло бы «от 950», а в списке номеров ниже не
        ''' нашлось бы ни одного номера за 950.
        ''' </summary>
        Public Shared Function CheapestOfferOfHotel(offers as YandexHotelOffers) as YandexRoomOffer
            if offers is nothing orelse offers.Rooms is nothing then
                return Nothing
            end if

            return offers.Rooms.
                Select(function(room) CheapestOffer(room)).
                Where(function(offer) offer isnot nothing andalso offer.Price.HasValue).
                OrderBy(function(offer) offer.Price.Value).
                FirstOrDefault()
        End Function

        ''' <summary>Цена числом со знаком валюты: «950 ₽». Та же, что в строке номера, —
        ''' чтобы «от 950 ₽» в полосе дат и «950 ₽» у номера писались одинаково.</summary>
        Public Shared Function MoneyLabel(amount as Decimal, currencyCode as string) as string
            return MoneyText(amount, currencyCode)
        End Function

        ''' <summary>Цена тарифа числом со знаком валюты, без «от»: это цена конкретного
        ''' номера на конкретные сутки, а не ориентир по гостинице.</summary>
        Private Shared Function PriceText(offer as YandexRoomOffer) as string
            if offer is nothing orelse not offer.Price.HasValue then
                return ""
            end if

            return MoneyText(offer.Price.Value, offer.Currency)
        End Function

        ''' <summary>
        ''' Что в номере — одной строкой плашек: кровати, площадь, важные удобства.
        ''' «1 двуспальная кровать», «25 м²», «Интернет», «Холодильник», «Кондиционер».
        ''' Так просил владелец.
        '''
        ''' До этого было два блока: список кроватей под заголовком «В номере:» и сетка
        ''' удобств с галочками под ним. Сетка занимала четыре строки там, где хватает
        ''' одной, а список из одной кровати выглядел списком ради списка.
        '''
        ''' Кровати первыми и своим цветом: в номере это главное, остальное — подробности.
        '''
        ''' Пусто — ни кроватей, ни площади, ни удобств в ответе не было, и строки не будет
        ''' вовсе.
        ''' </summary>
        Private Shared Function FactsHtml(room as YandexRoom) as string
            if room is nothing then
                return ""
            end if

            dim sb as new StringBuilder()
            dim count as integer = 0

            if room.BedParts isnot nothing then
                for each bed as string in room.BedParts
                    if string.IsNullOrEmpty(bed) then
                        Continue For
                    end if
                    count += 1
                    sb.Append("<li class=""hp-room-chip is-bed"">").Append(HotelsFormat.H(bed)).Append("</li>")
                next
            end if

            if room.AreaValue > 0 then
                dim unit as string = AreaUnitLabel(room.AreaUnit)

                ' Единицы не разобрали — площадь не показываем вовсе. «12» без единицы это
                ' двенадцать чего угодно, а «12 SQUARE_METERS» на русской странице просто
                ' мусор: именно он и вылез на боевом.
                if unit.Length > 0 then
                    count += 1
                    sb.Append("<li class=""hp-room-chip"">")
                    sb.Append(room.AreaValue.ToString(CultureInfo.InvariantCulture))
                    sb.Append(" ").Append(HotelsFormat.H(unit)).Append("</li>")
                end if
            end if

            if room.ImportantAmenities isnot nothing then
                for each amenity as string in room.ImportantAmenities
                    if string.IsNullOrEmpty(amenity) then
                        Continue For
                    end if
                    count += 1
                    sb.Append("<li class=""hp-room-chip"">").Append(HotelsFormat.H(amenity)).Append("</li>")
                next
            end if

            if count = 0 then
                return ""
            end if

            return "<ul class=""hp-room-facts"">" & sb.ToString() & "</ul>"
        End Function

        ''' <summary>
        ''' Московская зона — для сроков отмены. Партнёр присылает их в UTC
        ''' ("2026-11-04T21:00:00Z"), а человек читает по своим часам; Яндекс в своей
        ''' карточке так и пишет — «по московскому времени».
        '''
        ''' Не нашлась (зона переименована, система не та) — работаем прибавлением трёх
        ''' часов: сейчас это и есть московское время, а падать из-за имени зоны незачем.
        ''' Поиск делается один раз: он лезет в реестр. Тот же приём и теми же словами
        ''' сделан на /stat и /clicks.
        ''' </summary>
        Private Shared ReadOnly MoscowZone as TimeZoneInfo = FindMoscowZone()

        ''' <summary>Смещение на случай, когда зона не нашлась: Москва — UTC+3 с 2014 года.</summary>
        Private Const MoscowFallbackOffsetHours as integer = 3

        Private Shared Function FindMoscowZone() as TimeZoneInfo
            Try
                return TimeZoneInfo.FindSystemTimeZoneById("Russian Standard Time")
            Catch ex as Exception
                return Nothing
            End Try
        End Function

        ''' <summary>Момент из UTC в московское время.</summary>
        Private Shared Function MoscowMoment(utc as DateTime) as DateTime
            if MoscowZone isnot Nothing then
                Try
                    return TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), MoscowZone)
                Catch ex as Exception
                End Try
            end if

            return utc.AddHours(MoscowFallbackOffsetHours)
        End Function

        ''' <summary>
        ''' Признак означает, что деньги вернут полностью.
        '''
        ''' FULLY_REFUNDABLE — то, что партнёр присылает живьём (видно в отчёте
        ''' диагностики). Остальные написания на всякий случай: если вариант придёт, подпись
        ''' будет сразу, а не после нового отчёта.
        ''' </summary>
        Private Shared Function IsFreeRefund(refundType as string) as boolean
            if string.IsNullOrEmpty(refundType) then
                return false
            end if

            Select Case refundType.Trim().ToUpperInvariant()
                Case "FULLY_REFUNDABLE", "FULLYREFUNDABLE", "FREE_CANCELLATION", "FREECANCELLATION", "REFUNDABLE"
                    return true
                Case Else
                    return false
            End Select
        End Function

        ''' <summary>
        ''' Условия отмены словами — по cancellation.refund_type из ответа партнёра.
        '''
        ''' Долго не писались вовсе: значение приходит признаком, а какие у него бывают
        ''' варианты, по документации не видно. Теперь видно живьём — отчёт диагностики
        ''' (DebugText, &debug=1) показал в боевых ответах оба: NON_REFUNDABLE и
        ''' FULLY_REFUNDABLE, и у второго рядом лежит срок в refund_rules.
        '''
        ''' Каждая подпись — буквальный перевод самого признака, а не наше обещание:
        ''' REFUNDABLE это «возврат возможен», а не «бесплатная отмена» (о штрафе признак
        ''' молчит). Про деньги человека лишнего слова говорить нельзя.
        '''
        ''' Незнакомый признак — пустая строка, и подписи не будет вовсе. Увидеть новый
        ''' вариант просто: он сразу виден в отчёте диагностики, и тогда строка добавляется
        ''' сюда — по факту, а не по догадке.
        ''' </summary>
        Private Shared Function RefundLabel(refundType as string) as string
            if string.IsNullOrEmpty(refundType) then
                return ""
            end if

            Select Case refundType.Trim().ToUpperInvariant()
                Case "NON_REFUNDABLE", "NONREFUNDABLE"
                    return "Оплата не возвращается"
                Case "FULLY_REFUNDABLE", "FULLYREFUNDABLE", "FREE_CANCELLATION", "FREECANCELLATION"
                    return "Бесплатная отмена"
                Case "REFUNDABLE"
                    return "Возврат возможен"
                Case "PARTIALLY_REFUNDABLE", "PARTIAL_REFUND", "PARTIALLYREFUNDABLE"
                    return "Частичный возврат"
                Case Else
                    return ""
            End Select
        End Function

        ''' <summary>
        ''' Каким цветом пометить условия отмены: is-free — деньги вернут (зелёным),
        ''' is-strict — не вернут (янтарным), пустая строка — пометка остаётся серой.
        '''
        ''' Янтарный, а не красный: «без возврата» — это условие тарифа, часто самого
        ''' дешёвого, а не ошибка и не отказ. Красным на этой странице помечается только
        ''' «мест нет».
        ''' </summary>
        Private Shared Function RefundClass(refundType as string) as string
            if string.IsNullOrEmpty(refundType) then
                return ""
            end if

            if IsFreeRefund(refundType) then
                return "is-free"
            end if

            Select Case refundType.Trim().ToUpperInvariant()
                Case "NON_REFUNDABLE", "NONREFUNDABLE"
                    return "is-strict"
                Case Else
                    return ""
            End Select
        End Function

        ''' <summary>
        ''' До какого момента отмена бесплатная — по шагам refund_rules. Nothing, если
        ''' такого шага партнёр не прислал или срок уже прошёл.
        '''
        ''' Прошедший срок молчим намеренно: «бесплатная отмена до 1 ноября», когда на
        ''' дворе 3-е, — это обещание, которого уже нет. Сам признак при этом остаётся
        ''' признаком партнёра, и подпись «Бесплатная отмена» без даты мы оставляем: спорить
        ''' с партнёром о его же тарифе нам нечем.
        ''' </summary>
        Private Shared Function FreeRefundUntilUtc(offer as YandexRoomOffer) as DateTime?
            if offer is nothing orelse offer.RefundRules is nothing then
                return Nothing
            end if

            for each refundRule as YandexRefundRule in offer.RefundRules
                if IsFreeRefund(refundRule.RefundType) andalso refundRule.EndsAtUtc.HasValue andalso
                   refundRule.EndsAtUtc.Value > DateTime.UtcNow then
                    return refundRule.EndsAtUtc
                end if
            next

            return Nothing
        End Function

        ''' <summary>
        ''' Когда шаг действует, словами: «до 5 ноября, 00:00 по московскому времени».
        '''
        ''' Время пишется всегда, даже ровное: 00:00 — это граница суток, и без неё
        ''' «до 5 ноября» можно прочитать и как «включая 5-е». Именно так подписывает срок и
        ''' партнёр в своей карточке.
        ''' </summary>
        Private Shared Function RefundRuleWhen(refundRule as YandexRefundRule, ru as CultureInfo) as string
            if refundRule is nothing then
                return ""
            end if

            dim parts as new List(Of String)

            if refundRule.StartsAtUtc.HasValue then
                parts.Add("с " & MomentText(refundRule.StartsAtUtc.Value, ru))
            end if

            if refundRule.EndsAtUtc.HasValue then
                parts.Add("до " & MomentText(refundRule.EndsAtUtc.Value, ru))
            end if

            if parts.Count = 0 then
                return ""
            end if

            return string.Join(" ", parts.ToArray()) & " по московскому времени"
        End Function

        ''' <summary>Момент по-московски: «5 ноября, 00:00».</summary>
        Private Shared Function MomentText(utc as DateTime, ru as CultureInfo) as string
            dim local as DateTime = MoscowMoment(utc)
            return local.ToString("d MMMM", ru) & ", " & local.ToString("HH:mm", CultureInfo.InvariantCulture)
        End Function

        ''' <summary>
        ''' Как шаг называется словами. Незнакомый признак — пустая строка, и строки в
        ''' правилах не будет: про деньги человека наугад не пишем.
        ''' </summary>
        Private Shared Function RefundRuleTitle(refundType as string) as string
            if string.IsNullOrEmpty(refundType) then
                return ""
            end if

            if IsFreeRefund(refundType) then
                return "Бесплатная отмена"
            end if

            Select Case refundType.Trim().ToUpperInvariant()
                Case "NON_REFUNDABLE", "NONREFUNDABLE"
                    return "Деньги за отмену не возвращаются"
                Case Else
                    return ""
            End Select
        End Function

        ''' <summary>
        ''' Правила отмены по шагам — то, что раскрывается по знаку вопроса рядом с
        ''' подписью: «Бесплатная отмена до 5 ноября, 00:00 по московскому времени», а ниже
        ''' «Деньги за отмену не возвращаются с 5 ноября, 00:00 по московскому времени».
        ''' Так это показывает и партнёр.
        '''
        ''' Шаги идут в том порядке, в каком прислал партнёр: он и есть порядок во времени.
        ''' Ни одного знакомого шага — пустая строка, и знака вопроса тоже не будет.
        ''' </summary>
        Private Shared Function RefundRulesHtml(offer as YandexRoomOffer, ru as CultureInfo) as string
            if offer is nothing orelse offer.RefundRules is nothing orelse offer.RefundRules.Count = 0 then
                return ""
            end if

            dim rows as new StringBuilder()
            dim dated as integer = 0

            for each refundRule as YandexRefundRule in offer.RefundRules
                dim title as string = RefundRuleTitle(refundRule.RefundType)
                if title.Length = 0 then
                    Continue For
                end if

                rows.Append("<span class=""hp-room-refund-rule ").Append(RefundClass(refundRule.RefundType)).Append(""">")
                rows.Append("<span class=""hp-room-refund-what"">").Append(HotelsFormat.H(title)).Append("</span>")

                dim period as string = RefundRuleWhen(refundRule, ru)
                if period.Length > 0 then
                    rows.Append("<span class=""hp-room-refund-when"">").Append(HotelsFormat.H(period)).Append("</span>")
                    dated += 1
                end if

                rows.Append("</span>")
            next

            ' Ни у одного шага нет срока — раскрывать нечего: «Деньги за отмену не
            ' возвращаются» под подписью «Оплата не возвращается» — та же фраза
            ' другими словами, а знак вопроса обещает, что внутри есть что-то ещё.
            if rows.Length = 0 orelse dated = 0 then
                return ""
            end if

            dim sb as new StringBuilder()
            sb.Append("<span class=""hp-room-refund-rules"" role=""tooltip"">")
            sb.Append("<span class=""hp-room-refund-head"">Правила отмены</span>")
            sb.Append(rows.ToString())
            sb.Append("</span>")

            return sb.ToString()
        End Function

        ''' <summary>
        ''' Пометка об отмене целиком: подпись со сроком и, если партнёр прислал правила
        ''' по шагам, знак вопроса с их расшифровкой.
        '''
        ''' Срок в подписи — короткий, одной датой («Бесплатная отмена до 5 ноября»): это
        ''' главное, что нужно знать на бегу. Час и слова «по московскому времени» — внутри,
        ''' под знаком вопроса, чтобы строка тарифа не разбухала.
        '''
        ''' Раскрывается без скриптов: знак вопроса — кнопка, а правила лежат соседним
        ''' блоком и показываются, пока она в фокусе (:focus-within у пометки). На телефоне
        ''' касание даёт фокус, касание мимо — убирает. Блок раскрывается на месте, а не
        ''' всплывает поверх: карточка номера обрезает всё, что из неё торчит
        ''' (overflow: hidden ради скруглённых углов), и всплывающее окно в нижних строках
        ''' было бы срезано.
        ''' </summary>
        Private Shared Function RefundHtml(offer as YandexRoomOffer) as string
            if offer is nothing then
                return ""
            end if

            dim label as string = RefundLabel(offer.RefundType)
            if label.Length = 0 then
                return ""
            end if

            dim ru as CultureInfo = CultureInfo.GetCultureInfo("ru-RU")
            dim freeUntil as DateTime? = FreeRefundUntilUtc(offer)

            if freeUntil.HasValue then
                label = label & " до " & MoscowMoment(freeUntil.Value).ToString("d MMMM", ru)
            end if

            dim sb as new StringBuilder()
            sb.Append("<span class=""hp-room-refund ").Append(RefundClass(offer.RefundType)).Append(""">")
            sb.Append("<span class=""hp-room-refund-text"">").Append(HotelsFormat.H(label)).Append("</span>")

            dim rules as string = RefundRulesHtml(offer, ru)
            if rules.Length > 0 then
                sb.Append("<button type=""button"" class=""hp-room-refund-q"" aria-label=""Правила отмены"">?</button>")
            end if

            sb.Append("</span>")

            ' Правила — соседним блоком, не внутри пометки: внутри они растянули бы её
            ' цветную подложку на весь абзац.
            sb.Append(rules)

            return sb.ToString()
        End Function

        ''' <summary>
        ''' Условия тарифа: пока только его название.
        '''
        ''' Условия отмены сюда не идут: у них своя пометка, цветная, рядом с питанием
        ''' (см. RefundLabel выше). Здесь остаётся только название тарифа — в нём партнёр
        ''' часто сам пишет срок бесплатной отмены («Отмена без штрафа до 18 ноября»).
        '''
        ''' Название тарифа — только если оно не повторяет название номера: у части гостиниц
        ''' они совпадают слово в слово.
        ''' </summary>
        Private Shared Function TermsOfOffer(room as YandexRoom, offer as YandexRoomOffer) as string
            if offer is nothing then
                return ""
            end if

            dim parts as new List(Of String)

            ' Питание сюда НЕ идёт: оно рисуется отдельной цветной пометкой выше
            ' (см. MealClass).
            if not string.IsNullOrEmpty(offer.Name) andalso
               (room is nothing orelse not string.Equals(offer.Name, room.Name, StringComparison.OrdinalIgnoreCase)) then
                parts.Add(offer.Name)
            end if

            return string.Join(" · ", parts)
        End Function

        ''' <summary>
        ''' Единица площади по-русски. В ответе она приходит НЕ словом, а признаком:
        ''' area.unit = "SQUARE_METERS". Печатать его как есть нельзя — на боевой странице
        ''' так и вышло: «12 SQUARE_METERS».
        '''
        ''' Пустая единица — метры: ровно это показывали до появления признака, и для
        ''' русскоязычного партнёра другое маловероятно.
        '''
        ''' Незнакомый признак — пустая строка, и площадь не показывается вовсе. Это не
        ''' перестраховка: число без единицы ничего не значит, а угадать между метрами и
        ''' футами нельзя — ошибка втрое меняет размер номера. Появится новый признак —
        ''' добавляется сюда одной строкой.
        ''' </summary>
        Private Shared Function AreaUnitLabel(unitToken as string) as string
            if string.IsNullOrEmpty(unitToken) then
                return "м²"
            end if

            Select Case unitToken.Trim().ToUpperInvariant()
                Case "SQUARE_METERS", "SQUARE_METER", "SQM", "M2"
                    return "м²"
                Case "SQUARE_FEET", "SQUARE_FOOT", "SQFT", "FT2"
                    return "фут²"
                Case Else
                    return ""
            End Select
        End Function

        ''' <summary>
        ''' Каким цветом пометить питание: is-meal — с питанием (зелёным), is-nomeal — без
        ''' питания (жёлтым), пустая строка — цвета нет, пометка остаётся серой.
        '''
        ''' Решение по СЛОВАМ, и это вынужденно. У партнёра в ответе есть meal_type.id, по
        ''' нему и надо бы различать, но какие у него бывают значения — неизвестно, а
        ''' придумать их нельзя: ошибка здесь обещает человеку еду, которой нет.
        ''' Как только значения id станут известны, эта функция заменяется их списком, и
        ''' разбор слов уйдёт.
        '''
        ''' Порядок проверок важен. Сначала отрицание: «питание не включено» содержит и
        ''' слово «питание», и отрицание, и зелёным быть не должно. Поэтому сперва ищем
        ''' «без» и «не включ», и только потом — слова про еду.
        '''
        ''' Чего не узнали — оставляем серым. Нераспознанная формулировка лучше выглядит
        ''' бесцветной, чем покрашенной наугад.
        ''' </summary>
        Private Shared ReadOnly NoMealMarkers As String() = {"без", "не включ", "не предостав"}
        Private Shared ReadOnly MealMarkers As String() = {"завтрак", "питание", "пансион", "ужин", "обед", "включ", "all inclusive"}

        Private Shared Function MealClass(mealName as string) as string
            if string.IsNullOrEmpty(mealName) then
                return ""
            end if

            dim value as string = mealName.ToLowerInvariant()

            for each marker as string in NoMealMarkers
                if value.IndexOf(marker, StringComparison.Ordinal) >= 0 then
                    return "is-nomeal"
                end if
            next

            for each marker as string in MealMarkers
                if value.IndexOf(marker, StringComparison.Ordinal) >= 0 then
                    return "is-meal"
                end if
            next

            return ""
        End Function

        ''' <summary>Сумма со знаком валюты. Отдельно от PriceText, потому что её же просит
        ''' зачёркнутая старая цена, а у той своего поля валюты нет — она в той же, что и
        ''' нынешняя.</summary>
        Private Shared Function MoneyText(amount as Decimal, currencyCode as string) as string
            dim currency as string = currencyCode
            if string.IsNullOrEmpty(currency) then
                currency = "RUB"
            end if

            return HotelsFormat.MoneyNumber(CDbl(amount)) & " " & HotelsFormat.CurrencySymbol(currency)
        End Function

    End Class

End Namespace
