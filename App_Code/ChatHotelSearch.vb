Imports System
Imports System.Collections.Generic
Imports System.Configuration
Imports System.Globalization
Imports System.Linq
Imports System.Web

Namespace HotelsApp

    ''' <summary>Что нашёл поиск для чата: гостиницы и чем они описаны человеку.</summary>
    Public Class ChatHotelSearchResult
        Public Property Hotels As New List(Of YandexHotel)
        Public Property CityName As String = ""
        Public Property CityId As Integer = 0
        Public Property CityUrl As String = ""

        ''' <summary>Найденное место внутри города ("Адлер", "Арбатская") или "" — искали по городу.</summary>
        Public Property PlaceName As String = ""

        ''' <summary>Чем оказалось место: район, метро, пляж. Для фразы в ответе.</summary>
        Public Property PlaceKind As String = ""

        Public Property CheckIn As String = ""
        Public Property CheckOut As String = ""
        Public Property RadiusKm As Double = 0

        ''' <summary>
        ''' Точка, вокруг которой искали: центр города или найденного места. Нужна карте —
        ''' по ней она встаёт, когда у гостиниц координат не оказалось.
        ''' </summary>
        Public Property CenterLat As Double = 0
        Public Property CenterLng As Double = 0

        ''' <summary>Непустая строка — искать не удалось, и вот почему.</summary>
        Public Property ErrorMessage As String = ""

        ''' <summary>Место названо, но в справочнике города не нашлось — искали по городу целиком.</summary>
        Public Property PlaceNotFound As Boolean = False

        ''' <summary>
        ''' Даты назвал человек (True) или подставлены ближайшие (False). От этого зависит
        ''' не только ответ, но и поведение поиска: на названных датах молчаливый сдвиг на
        ''' завтра недопустим — "ничего нет на 5 ноября" и "ничего нет на сегодня" это
        ''' разные ответы.
        ''' </summary>
        Public Property DatesAsked As Boolean = False

        ''' <summary>Названные даты оказались негодными и заменены ближайшими. Причина — здесь.</summary>
        Public Property DateProblem As String = ""

        ''' <summary>Кто дал выдачу: "Яндекс Путешествия" или "Островок". Для ответа человеку.</summary>
        Public Property Source As String = ""

        ''' <summary>
        ''' Выдача ВТОРОГО партнёра и его имя. Ищем обоими: сначала Яндексом, потом
        ''' Островком, и страница показывает их вкладками. Пустой список и пустое имя —
        ''' второго партнёра по этому городу не спрашивали (России в фиде Островка нет,
        ''' см. Find) или он ничего не дал.
        ''' </summary>
        Public Property HotelsAlt As New List(Of YandexHotel)
        Public Property SourceAlt As String = ""

        ''' <summary>
        ''' Потолок цены был назван, но не применён: выдача пришла не в рублях, а переводить
        ''' курсом в проекте нечем. Модели про это говорится прямо — иначе она скажет
        ''' "подобрал в рамках бюджета", не подобрав.
        ''' </summary>
        Public Property PriceFilterSkipped As Boolean = False

        ''' <summary>
        ''' Что просили по типу жилья: "" — гостиницы (по умолчанию), "апартаменты" —
        ''' только квартиры и апартаменты. См. KeepWantedType.
        ''' </summary>
        Public Property AccommWanted As String = ""

        ''' <summary>
        ''' Названное «место» оказалось отдельным городом, и искали в нём, а не в том, что
        ''' пришло в city. Модели про это говорится прямо: она назвала город сама, и молча
        ''' подменить его значило бы отвечать не на тот вопрос, который она задала.
        ''' </summary>
        Public Property PlaceWasCity As Boolean = False

        ''' <summary>
        ''' Просили именно квартиры и апартаменты, а не гостиницы. Разбор значения собран
        ''' здесь, чтобы сравнение строк не расползлось по вызывающим: их уже двое — сам
        ''' поиск и сборка оговорок для модели.
        ''' </summary>
        Public ReadOnly Property WantsApartments As Boolean
            Get
                Dim value As String = If(AccommWanted, "").Trim()

                Return String.Equals(value, "апартаменты", StringComparison.OrdinalIgnoreCase) OrElse
                       String.Equals(value, "apartment", StringComparison.OrdinalIgnoreCase)
            End Get
        End Property

        ''' <summary>
        ''' Сколько вариантов выкинул фильтр типа. Нужно для одного случая: выкинуло всё.
        ''' Тогда модели надо сказать не "ничего нет", а "есть, но не того типа".
        ''' </summary>
        Public Property TypeFilterDropped As Integer = 0

        ''' <summary>
        ''' В заданном радиусе не нашлось ничего, и показаны БЛИЖАЙШИЕ за его пределами.
        ''' Модели про это говорится прямо — иначе она скажет "вот гостиницы в районе",
        ''' хотя они в соседнем.
        ''' </summary>
        Public Property OutsideRadius As Boolean = False
    End Class

    ''' <summary>
    ''' Поиск гостиниц для чата: город и, если назван, район внутри него — на БЛИЖАЙШИЕ даты,
    ''' живым запросом в Яндекс, с фотографиями.
    '''
    ''' Зачем живой Яндекс, а не своя база. У помощника по подбору жилья (AssistantAgent)
    ''' поиск идёт по bigdata.dbo.Hotels — там есть названия и фото, но нет цен и наличия на
    ''' КОНКРЕТНЫЕ даты. Владелец просил именно "на текущие даты", а это может сказать только
    ''' живая выдача партнёра. Поэтому здесь YandexTravelClient.SearchHotels — тот же вызов,
    ''' которым живёт выдача лендингов.
    '''
    ''' Как ищется место. Сначала справочник города: районы, станции метро, пляжи — у всех
    ''' есть название и координаты. Не нашлось — ищем по городу целиком и честно помечаем
    ''' это (PlaceNotFound), чтобы в ответе не делать вид, будто искали в названном районе.
    '''
    ''' Геокодера здесь НЕТ, и это не забывчивость. В проекте живого вызова геокодера не
    ''' существует: GetStreetBoundingBox читает уже сохранённый ответ из колонки json_response
    ''' таблицы улиц, а не ходит в сеть. Живой геокодер — отдельная внешняя служба со своим
    ''' ключом, которого в appSettings нет; появится ключ — место этой ветки здесь, сразу
    ''' после справочника.
    '''
    ''' Прямоугольник описывается вокруг точки и радиуса, как на лендингах
    ''' (см. BindYandexFilteredResults): дельта по широте r/111, по долготе с поправкой на
    ''' косинус широты. Полигонов у районов в справочнике нет — есть только центр.
    ''' </summary>
    Public Class ChatHotelSearch

        ''' <summary>
        ''' Сколько гостиниц отдаём в браузер карточками. Было 8, стало 30, с 29.12.2026 —
        ''' 50, как на /online: там поиск по названию города берёт весь регион по geo_id и
        ''' отдаёт 50 лучших. У одного партнёра столько и просим (SearchHotels по умолчанию
        ''' maxHotels=50, maxPages=6), затем ближайшие 50 и уходят в карточки.
        '''
        ''' На одной странице чат показывает десять, остальные листаются кнопками, без
        ''' нового запроса к поиску (см. addCards в Chat.aspx). Запрос к партнёру от этого
        ''' не дорожает: страницы выдачи он отдаёт пачками, а не по одному отелю.
        ''' </summary>
        Public Const HotelsPerAnswer As Integer = 50

        ''' <summary>
        ''' Сколько описаний гостиниц разрешено запросить у Островка за один поиск
        ''' (hotel/info). Их лимит частоты — порядка десяти запросов в минуту на ключ, и
        ''' один из них уже потрачен на сам поиск. Три — чтобы запас оставался и другим
        ''' посетителям: описания копятся в кэше, и через несколько поисков город
        ''' описывается целиком. Подробнее — в ostrovok_hotel_info_table.sql.
        ''' </summary>
        Private Const OstrovokInfoPerSearch As Integer = 3

        ''' <summary>
        ''' Сколько гостиниц уходит в ЗАДАНИЕ модели (ответ инструмента), а не в браузер.
        '''
        ''' Это не то же, что HotelsPerAnswer, и разводить их обязательно: карточки рисует
        ''' страница, а модель по этому списку пишет текст — ей хватает первых, самых
        ''' близких. Отдай ей все тридцать, и каждый ответ потяжелел бы на три сотни
        ''' строк: это и деньги за токены, и место, которое отнимается у самого разговора.
        ''' </summary>
        Public Const HotelsForModel As Integer = 8

        ''' <summary>
        ''' Сколько страниц выдачи партнёра пролистать, набирая HotelsPerAnswer гостиниц.
        ''' Было две на восемь штук; на пятьдесят двух не хватает — выдача приходит
        ''' пачками, а после фильтра по типу жилья и радиусу от неё остаётся меньше
        ''' половины. Шесть — столько же по умолчанию у SearchHotels и столько же берёт
        ''' текстовый поиск /online.
        ''' </summary>
        Private Const HotelsSearchPages As Integer = 6

        ''' <summary>
        ''' Радиусы поиска, км. Район и пляж шире станции метро не случайно: у метро человек
        ''' имеет в виду "пешком отсюда", а район — это уже область, и жильё на другом его
        ''' конце ответ не портит.
        ''' </summary>
        Private Const DistrictRadiusKm As Double = 3
        Private Const MetroRadiusKm As Double = 2
        Private Const BeachRadiusKm As Double = 3

        ''' <summary>Радиус по городу целиком — как у помощника по подбору жилья.</summary>
        Private Const CityRadiusKm As Double = 10

        ''' <summary>
        ''' Сколько гостей считаем, когда человек о них не сказал. Один — решение владельца:
        ''' цена за номер на одного ниже, и человек, который едет вдвоём, скажет об этом сам,
        ''' а едущему одному двойная цена в ответе выглядит дороже, чем есть. Лендинг считает
        ''' по-своему, по двое, — здесь своя настройка намеренно.
        ''' </summary>
        Private Const DefaultAdults As Integer = 1

        ''' <summary>
        ''' "Текущие даты" — сегодня и завтра, одна ночь.
        '''
        ''' Сегодняшний заезд партнёр принимает не всегда (поздний час, отель закрыл продажу
        ''' на сегодня), и тогда выдача приходит пустой. Поэтому при пустом ответе пробуем
        ''' ещё раз от завтра — см. Find.
        ''' </summary>
        Private Shared Function TodayIso() as string
            return DateTime.Today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
        End Function

        Private Shared Function PlusDaysIso(days as integer) as string
            return DateTime.Today.AddDays(days).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
        End Function

        ''' Самый долгий срок, на который принимаем бронь, в сутках. Дальше партнёры и
        ''' сами обычно не знают цен, а опечатка в годе ("2027" вместо "2026") иначе ушла
        ''' бы в запрос как есть.
        Private Const MaxDaysAhead As Integer = 365

        ''' Самое долгое проживание, в сутках. Тот же смысл: защита от опечатки.
        Private Const MaxNights As Integer = 30

        ''' <summary>
        ''' Разобрать даты, которые назвал человек, и положить в outcome.
        '''
        ''' Даты приходят от модели строками ГГГГ-ММ-ДД — так их просит инструмент. Всё,
        ''' что не разобралось или противоречит здравому смыслу, НЕ уходит в запрос к
        ''' партнёру: берём ближайшие даты и говорим, что именно не так (DateProblem).
        ''' Отправить в API "2025-02-31" или заезд позже выезда значит получить пустую
        ''' выдачу и сказать человеку "ничего нет" вместо "я не понял дату".
        '''
        ''' Назван только заезд — выезд ставим на следующий день: одна ночь, как и в
        ''' поиске по умолчанию.
        ''' </summary>
        Private Shared Sub ApplyDates(outcome as ChatHotelSearchResult,
                                      checkInAsked as string, checkOutAsked as string)
            outcome.CheckIn = TodayIso()
            outcome.CheckOut = PlusDaysIso(1)
            outcome.DatesAsked = False

            if string.IsNullOrEmpty(checkInAsked) andalso string.IsNullOrEmpty(checkOutAsked) then
                return
            end if

            dim checkIn as DateTime? = ParseIso(checkInAsked)
            dim checkOut as DateTime? = ParseIso(checkOutAsked)

            if not checkIn.HasValue then
                outcome.DateProblem = "Дату заезда разобрать не удалось, искали на ближайшие даты."
                return
            end if

            if not checkOut.HasValue then
                checkOut = checkIn.Value.AddDays(1)
            end if

            if checkIn.Value.Date < DateTime.Today then
                ' Прошедшая дата приходит не от человека, а от модели: на живой проверке
                ' она на "на сегодня" прислала февраль прошлого года. Поэтому оговорка
                ' написана так, чтобы модель не пересказала её человеку как его ошибку.
                outcome.DateProblem = "Присланная тобой дата заезда уже прошла, искали на ближайшие даты — " & _
                    "они в полях checkin и checkout. Человек прошедшей даты не называл, не приписывай её ему."
                return
            end if

            if checkOut.Value.Date <= checkIn.Value.Date then
                outcome.DateProblem = "Выезд не позже заезда, искали на ближайшие даты."
                return
            end if

            if (checkIn.Value.Date - DateTime.Today).TotalDays > MaxDaysAhead then
                outcome.DateProblem = "Так далеко вперёд цен ещё нет, искали на ближайшие даты."
                return
            end if

            if (checkOut.Value.Date - checkIn.Value.Date).TotalDays > MaxNights then
                outcome.DateProblem = "Слишком долгое проживание, искали на ближайшие даты."
                return
            end if

            outcome.CheckIn = checkIn.Value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
            outcome.CheckOut = checkOut.Value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
            outcome.DatesAsked = True
        End Sub

        ''' <summary>
        ''' Настроен ли живой поиск. Хватает ЛЮБОГО из двух партнёров: Россию и большинство
        ''' стран ведёт Яндекс, страны из HotelsDb.OstrovokCountryIsoCodes — Островок. Если
        ''' требовать оба, поиск по Минску выключился бы из-за отсутствия токена Яндекса,
        ''' который ему и не нужен.
        ''' </summary>
        Public Shared Function IsEnabled() as boolean
            return OauthToken().Length > 0 orelse OstrovokApiClient.IsConfigured()
        End Function

        Private Shared Function OauthToken() as string
            dim raw as string = ConfigurationManager.AppSettings("YandexTravelOAuthToken")

            if string.IsNullOrEmpty(raw) then
                return ""
            end if

            return New String(raw.Where(Function(c) Not Char.IsControl(c)).ToArray()).Trim()
        End Function

        ''' <summary>
        ''' Главный вход. cityName обязателен, placeName — район/метро/пляж внутри города или "".
        ''' Никогда не бросает исключение: беда возвращается в ErrorMessage.
        ''' </summary>
        Public Shared Function Find(cityName as string, placeName as string,
                                    adults as integer, priceMax as double?,
                                    starsCsv as string,
                                    checkInAsked as string, checkOutAsked as string,
                                    accommWanted as string) as ChatHotelSearchResult
            dim outcome as new ChatHotelSearchResult()

            outcome.AccommWanted = if(accommWanted, "").Trim()

            ' Даты разбираются ДО всего остального: от того, названы они или нет, зависит
            ' и запрос к партнёру, и то, можно ли молча сдвинуть поиск на завтра.
            ApplyDates(outcome, checkInAsked, checkOutAsked)

            if string.IsNullOrEmpty(cityName) orelse cityName.Trim().Length < 2 then
                outcome.ErrorMessage = "Не указан город."
                return outcome
            end if

            ' Токен Яндекса здесь НЕ проверяется, хотя раньше проверялся. Кем искать, видно
            ' только после города (его страна решает, см. ниже), а запрос по стране Островка
            ' токену Яндекса ничем не обязан. Проверка стоит теперь в SearchYandex — там, где
            ' токен действительно нужен.
            Try
                dim cities = HotelsDb.FindCitiesByNamePrefix(cityName.Trim(), 1)

                if cities is nothing orelse cities.Count = 0 then
                    ' Текст написан так, чтобы модель могла по нему ИСПРАВИТЬСЯ, а не просто
                    ' пересказать его человеку. На первой живой проверке она прислала
                    ' city="Адлер" — район вместо города; подсказка про это стоит прямо
                    ' здесь, потому что круг у неё ещё есть (MaxToolRounds).
                    ' Кавычки-ёлочки, а не обратный слэш: в VB кавычка внутри строки
                    ' пишется удвоением (""), а \" — это просто косая черта и конец
                    ' строки, то есть ошибка компиляции.
                    outcome.ErrorMessage = "Город «" & cityName.Trim() & "» не найден в справочнике. " & _
                        "Если это район, микрорайон или станция метро — передай в city город, " & _
                        "в котором это место находится, а само название в place."
                    return outcome
                end if

                dim city = cities(0)
                outcome.CityName = city.CityName
                outcome.CityId = city.CityId
                outcome.CityUrl = city.CityUrl

                dim center as GeoPoint = HotelsDb.GetCityCenter(city.CityId)

                if center is nothing then
                    outcome.ErrorMessage = "У города нет координат."
                    return outcome
                end if

                dim lat as double = center.Latitude
                dim lng as double = center.Longitude
                dim radiusKm as double = CityRadiusKm
                dim placeMatched as boolean = False

                ' Место внутри города ищем только когда оно названо.
                if not string.IsNullOrEmpty(placeName) andalso placeName.Trim().Length >= 2 then
                    dim place as ChatPlaceMatch = FindPlace(city.CityId, placeName.Trim())

                    if place is nothing then
                        ' Названного места в этом городе нет. Прежде чем признать это, пробуем
                        ' другое прочтение: а вдруг это вообще другой ГОРОД.
                        '
                        ' Так выглядит живая беда повторного вопроса. Человек спросил про Брест,
                        ' потом говорит "а в Гродно" — модель держится за прошлый вызов и шлёт
                        ' city=Брест, place=Гродно. Место в Бресте не находится, и поиск шёл по
                        ' Бресту: человек просил другой город, а получал прежний.
                        '
                        ' Порядок проверок важен: сначала место внутри города, и только потом
                        ' город. Иначе Адлер (район Сочи и, возможно, отдельная строка в
                        ' справочнике городов) уводил бы поиск из Сочи.
                        dim asCity = HotelsDb.FindCitiesByNamePrefix(placeName.Trim(), 1)

                        ' Совпадение требуется ТОЧНОЕ, а не по началу названия: справочник
                        ' ищет по префиксу, и место "Центр" нашло бы посёлок Центральный, а
                        ' поиск уехал бы из города вовсе неизвестно куда.
                        if asCity isnot nothing andalso asCity.Count > 0 andalso
                           asCity(0).CityId <> city.CityId andalso
                           string.Equals(if(asCity(0).CityName, "").Trim(), placeName.Trim(),
                                         StringComparison.OrdinalIgnoreCase) then
                            dim otherCenter as GeoPoint = HotelsDb.GetCityCenter(asCity(0).CityId)

                            if otherCenter isnot nothing then
                                city = asCity(0)
                                center = otherCenter
                                lat = center.Latitude
                                lng = center.Longitude
                                radiusKm = CityRadiusKm

                                outcome.CityName = city.CityName
                                outcome.CityId = city.CityId
                                outcome.CityUrl = city.CityUrl
                                outcome.PlaceWasCity = True
                            else
                                outcome.PlaceNotFound = True
                            end if
                        else
                            outcome.PlaceNotFound = True
                        end if
                    else
                        lat = place.Latitude
                        lng = place.Longitude
                        radiusKm = place.RadiusKm
                        outcome.PlaceName = place.Name
                        outcome.PlaceKind = place.Kind
                        placeMatched = True
                    end if
                end if

                outcome.RadiusKm = radiusKm
                outcome.CenterLat = lat
                outcome.CenterLng = lng

                dim guests as integer = adults
                if guests < 1 orelse guests > 8 then
                    guests = DefaultAdults
                end if

                ' Ищем ОБОИМИ партнёрами: сначала Яндексом, потом Островком — решение
                ' владельца. Раньше работал один из них, второй был запасным кругом; теперь
                ' выдачи две, и страница показывает их вкладками (см. addCards в Chat.aspx).
                '
                ' Островка спрашиваем не везде, и это не экономия, а невозможность. Его
                ' выдачу рисует НАША выгрузка фида: в ответе их API нет ни названия, ни
                ' фотографий, ни координат — только hid и цена, остальное берётся из
                ' PartnerFeed по hid. В выгрузке десять стран СНГ
                ' (HotelsDb.OstrovokCountryIsoCodes), и России среди них нет. Для страны не
                ' из списка запрос всегда вернёт ноль гостиниц: цены придут, описать их
                ' будет нечем. Поэтому по России и по странам с ИЗВЕСТНЫМ ISO не из фида
                ' (Турция, Египет, ОАЭ) Островок не вызывается вовсе — вкладки у него
                ' просто не будет.
                '
                ' Страна без ISO в справочнике — к Островку идём: прежнее правило требовало
                ' ISO из списка, и город с незаполненной страной молча оставался без него;
                ' именно так Ташкент оказывался только в Яндексе, который Узбекистан не
                ' покрывает.
                dim countryId as integer = center.CountryId
                dim iso as string = ""

                if countryId > 0 then
                    iso = HotelsDb.GetCountryIsoCode(countryId)
                end if

                iso = if(iso, "").Trim()

                dim isFeedCountry as boolean = HotelsDb.UsesOstrovokFeed(countryId)
                dim askOstrovok as boolean = OstrovokApiClient.IsConfigured() andalso
                                             (isFeedCountry orelse iso.Length = 0)

                ' Первым Яндекс. Его ошибку запоминаем отдельно и в outcome пока не
                ' оставляем: Островок может ответить, и тогда рассказывать про чужую
                ' неудачу незачем.
                outcome.Source = "Яндекс Путешествия"

                dim yandexHotels as List(Of YandexHotel) =
                    SearchYandex(city.CityName, lat, lng, radiusKm, guests, starsCsv, priceMax, Not placeMatched, outcome)

                dim yandexError as string = outcome.ErrorMessage
                outcome.ErrorMessage = ""

                dim ostrovokHotels as List(Of YandexHotel) = Nothing
                dim ostrovokError as string = ""

                if askOstrovok then
                    outcome.SourceAlt = "Островок"
                    ostrovokHotels = SearchOstrovok(lat, lng, countryId, guests, starsCsv, priceMax, outcome)
                    ostrovokError = outcome.ErrorMessage
                    outcome.ErrorMessage = ""
                end if

                ' Для города без места — как /online: выдача по всему региону, поэтому
                ' расстояние не отсекает: иначе из 50 отелей Адлера один за 10-км кругом
                ' пропадал бы (в пробе вышло 49 вместо 50). Для названного района/метро/
                ' пляжа ограничение радиуса остаётся.
                dim nearbyRadiusKm as double = If(placeMatched, radiusKm, Double.MaxValue)
                yandexHotels = Nearby(yandexHotels, outcome, lat, lng, nearbyRadiusKm)
                ostrovokHotels = Nearby(ostrovokHotels, outcome, lat, lng, nearbyRadiusKm)

                outcome.Hotels = yandexHotels
                outcome.HotelsAlt = ostrovokHotels

                ' Если нашли место внутри города (например, район), но по нему выдач нет, а
                ' название совпадает с отдельным городом справочника — пробуем этот город.
                ' Живой случай: «гостиницы Адлера». Адлер — и район Сочи (в таблице area
                ' «Адлерский», центр 43.631,40.215 — это горы), и отдельный город (city_id 186,
                ' центр 43.433,39.917). По районному центру выходило 0 гостиниц, по городу — 30.
                ' Раньше до этой ветки дело не доходило: место находилось, и повторная попытка
                ' «а может, это город» не запускалась.
                If placeMatched AndAlso yandexHotels.Count = 0 AndAlso ostrovokHotels.Count = 0 Then
                    dim exactCity = HotelsDb.FindCitiesByNamePrefix(placeName.Trim(), 1)

                    If exactCity IsNot Nothing AndAlso exactCity.Count > 0 AndAlso
                       exactCity(0).CityId <> city.CityId AndAlso
                       string.Equals(if(exactCity(0).CityName, "").Trim(), placeName.Trim(),
                                     StringComparison.OrdinalIgnoreCase) Then
                        dim asCityOutcome = Find(placeName.Trim(), "", adults, priceMax, starsCsv,
                                                 checkInAsked, checkOutAsked, accommWanted)

                        If asCityOutcome.ErrorMessage.Length = 0 AndAlso
                           (asCityOutcome.Hotels.Count + asCityOutcome.HotelsAlt.Count) > 0 Then
                            asCityOutcome.PlaceWasCity = True
                            Return asCityOutcome
                        End If
                    End If
                End If

                ' Ошибку показываем только когда показывать больше нечего. Если хоть один
                ' партнёр ответил, человеку нужна выдача, а не рассказ про второго.
                if yandexHotels.Count = 0 andalso ostrovokHotels.Count = 0 then
                    if yandexError.Length > 0 andalso ostrovokError.Length > 0 then
                        outcome.ErrorMessage = "По этому городу выдачи нет ни у Яндекса, ни у Островка."
                    elseif yandexError.Length > 0 then
                        outcome.ErrorMessage = yandexError
                    elseif ostrovokError.Length > 0 then
                        outcome.ErrorMessage = ostrovokError
                    end if
                end if

                ' Оговорка про непринятый потолок цены относится к Островку; если его
                ' выдачи в ответе нет, снимаем и её.
                if ostrovokHotels.Count = 0 then
                    outcome.PriceFilterSkipped = False
                end if

                ' Источник в ответе — тот, чья выдача реально есть. Это читает модель, и
                ' «нашёл у Яндекса», когда у Яндекса пусто, было бы прямой неправдой.
                if yandexHotels.Count = 0 then
                    outcome.Source = if(ostrovokHotels.Count > 0, "Островок", "")
                end if

                if ostrovokHotels.Count = 0 then
                    outcome.SourceAlt = ""
                end if

                ' Метка места клика для партнёра: все ссылки из чата — affiliate_vid=ai, как
                ' у выдачи /online стоит affiliate_vid=online (см. WithOnlineAffiliateVid в
                ' Search_yandex.aspx.vb). Ставим на сами гостиницы до return: отсюда же
                ' ссылки уходят в карточки, в подсветку названий в тексте ответа, в
                ' сохранённые поездки и в письмо с подборкой — один источник, не пять.
                MarkChatPartnerLinks(outcome.Hotels)
                MarkChatPartnerLinks(outcome.HotelsAlt)

                return outcome
            Catch ex as Exception
                outcome.ErrorMessage = "Поиск временно недоступен."
                return outcome
            End Try
        End Function

        ''' <summary>
        ''' Метка места клика для партнёра на ссылках из чата: affiliate_vid=ai.
        ''' Как на /online — affiliate_vid=online (см. WithOnlineAffiliateVid в
        ''' Search_yandex.aspx.vb), только ai: решение владельца 29.12.2026.
        '''
        ''' Партнёр по affiliate_vid различает, откуда пришёл человек (город, выдача,
        ''' форма поиска). Уже стоящее значение меняем, а не дописываем второй параметр:
        ''' два affiliate_vid часть систем считает битой меткой. Ссылки не на Яндекс не
        ''' трогаем: у Островка свои метки, он остаётся как есть.
        ''' </summary>
        Private Shared Function WithChatAffiliateVid(url As String) As String
            If String.IsNullOrEmpty(url) Then
                Return url
            End If

            If url.IndexOf("travel.yandex.ru", StringComparison.OrdinalIgnoreCase) < 0 Then
                Return url
            End If

            Dim pattern As String = "([?&])affiliate_vid=[^&]*"
            Dim withVid As String

            If System.Text.RegularExpressions.Regex.IsMatch(url, pattern) Then
                withVid = System.Text.RegularExpressions.Regex.Replace(url, pattern, "$1affiliate_vid=ai")
            Else
                withVid = url & (If(url.Contains("?"), "&", "?")) & "affiliate_vid=ai"
            End If

            Return HotelsFormat.WithYandexErid(withVid)
        End Function

        Private Shared Sub MarkChatPartnerLinks(hotels As List(Of YandexHotel))
            If hotels Is Nothing Then
                Return
            End If

            For Each item As YandexHotel In hotels
                item.LandingUrl = WithChatAffiliateVid(item.LandingUrl)
            Next
        End Sub
        ''' <summary>
        ''' Общая доводка выдачи одного партнёра: выбросить лишнее по типу жилья,
        ''' посчитать расстояние от точки поиска, отсечь всё, что в круг не попало, и
        ''' оставить HotelsPerAnswer ближайших.
        '''
        ''' Выделено в отдельную функцию, когда партнёров стало два: один и тот же разбор,
        ''' написанный дважды, разошёлся бы на первой же правке.
        '''
        ''' Nothing и пустой список — это одно и то же «партнёр ничего не дал»: возвращаем
        ''' пустой список, чтобы вызывающему не приходилось всякий раз проверять на
        ''' Nothing.
        ''' </summary>
        Private Shared Function Nearby(hotels as List(Of YandexHotel),
                                       outcome as ChatHotelSearchResult,
                                       lat as double, lng as double,
                                       radiusKm as double) as List(Of YandexHotel)
            if hotels is nothing orelse hotels.Count = 0 then
                return New List(Of YandexHotel)
            end if

            ' Лишнее по типу жилья — до всего остального, см. KeepWantedType.
            hotels = KeepWantedType(hotels, outcome)

            ' Расстояние от точки поиска — им же и отсекаем всё, что в круг не попало:
            ' у Яндекса это углы прямоугольника, у Островка — весь лишний радиус,
            ' который он отдаёт одним куском (см. SearchOstrovok).
            for each hotel as YandexHotel in hotels
                hotel.DistanceKm = HotelsDb.HaversineDistanceKm(lat, lng, hotel.Latitude, hotel.Longitude)
            next

            dim ordered as List(Of YandexHotel) = hotels.OrderBy(Function(h) h.DistanceKm).ToList()

            dim inside as List(Of YandexHotel) = ordered.
                Where(Function(h) Not h.DistanceKm.HasValue OrElse h.DistanceKm.Value <= radiusKm).
                Take(HotelsPerAnswer).ToList()

            ' В самом районе пусто, а поблизости что-то есть — показываем ближайшие и
            ' помечаем это. Пустой ответ был бы формально верным и бесполезным: человек
            ' спрашивал про жильё, а не про границы района.
            if inside.Count = 0 then
                outcome.OutsideRadius = True
                return ordered.Take(HotelsPerAnswer).ToList()
            end if

            return inside
        End Function

        ''' <summary>
        ''' Выдача Яндекса по прямоугольнику вокруг точки.
        '''
        ''' Прямоугольник описан вокруг круга: дельта по широте r/111, по долготе с поправкой
        ''' на косинус широты — то же, что на лендингах. Углы шире круга, лишнее отсекается
        ''' расстоянием у вызывающего.
        '''
        ''' Пусто на сегодня — пробуем от завтра: заезд "сегодня" отель к вечеру часто уже
        ''' закрыл, и пустой ответ значил бы "ничего нет" вместо "нет на сегодня".
        ''' </summary>
        Private Shared Function SearchYandex(cityName as string, lat as double, lng as double,
                                             radiusKm as double, guests as integer,
                                             starsCsv as string, priceMax as double?,
                                             wholeRegion as boolean,
                                             outcome as ChatHotelSearchResult) as List(Of YandexHotel)
            dim token as string = OauthToken()

            if token.Length = 0 then
                outcome.ErrorMessage = "Живой поиск недоступен: нет токена Яндекса."
                return New List(Of YandexHotel)
            end if

            dim affiliateClid as string = ConfigurationManager.AppSettings("YandexTravelAffiliateClid")
            dim geoId as integer? = YandexTravelClient.ResolveGeoIdCached(cityName, token, affiliateClid)

            if not geoId.HasValue orelse geoId.Value = 0 then
                outcome.ErrorMessage = "Яндекс не знает такого города."
                return New List(Of YandexHotel)
            end if

            dim client as new YandexTravelClient(token, affiliateClid)

            dim starsList as List(Of String) = Nothing

            if not string.IsNullOrEmpty(starsCsv) then
                starsList = starsCsv.Split(","c).Select(Function(s) s.Trim()).
                    Where(Function(s) s.Length > 0).ToList()
            end if

            dim latDelta as double = radiusKm / 111.0
            dim lngDelta as double = radiusKm / (111.0 * Math.Max(0.1, Math.Cos(HotelsDb.ToRadians(lat))))

            ' Даты уже лежат в outcome: либо названные человеком, либо ближайшие — см.
            ' ApplyDates. Здесь их только используют.
            dim hotels as List(Of YandexHotel)

            ' Как на /online: поиск по городу (место не названо или его нет в справочнике)
            ' идёт по всему региону geo_id, без bbox. /online для «Адлер» так находит 50
            ' гостиниц; наш прежний bbox в 10 км вокруг центра давал только 30, а для
            ' района — 3 км и вовсе 0. Для района/метро/пляжа bbox остаётся: там человек
            ' просит конкретное место.
            if wholeRegion then
                hotels = client.SearchHotels(
                    geoId.Value, outcome.CheckIn, outcome.CheckOut, guests,
                    starsList:=starsList, maxPrice:=priceMax)
            else
                hotels = client.SearchHotels(
                    geoId.Value, outcome.CheckIn, outcome.CheckOut, guests,
                    lat - latDelta, lng - lngDelta, lat + latDelta, lng + lngDelta,
                    maxHotels:=HotelsPerAnswer, maxPages:=HotelsSearchPages,
                    starsList:=starsList, maxPrice:=priceMax)
            end if

            ' Пусто — пробуем от завтра. ТОЛЬКО когда даты не называли: человек, спросивший
            ' про 5 ноября, на молчаливый сдвиг не подписывался, и выдача на другие даты
            ' была бы хуже честного "на эти даты ничего нет".
            if (hotels is nothing orelse hotels.Count = 0) andalso not outcome.DatesAsked then
                if wholeRegion then
                    hotels = client.SearchHotels(
                        geoId.Value, PlusDaysIso(1), PlusDaysIso(2), guests,
                        starsList:=starsList, maxPrice:=priceMax)
                else
                    hotels = client.SearchHotels(
                        geoId.Value, PlusDaysIso(1), PlusDaysIso(2), guests,
                        lat - latDelta, lng - lngDelta, lat + latDelta, lng + lngDelta,
                        maxHotels:=HotelsPerAnswer, maxPages:=HotelsSearchPages,
                        starsList:=starsList, maxPrice:=priceMax)
                end if

                if hotels isnot nothing andalso hotels.Count > 0 then
                    outcome.CheckIn = PlusDaysIso(1)
                    outcome.CheckOut = PlusDaysIso(2)
                end if
            end if

            return hotels
        End Function

        ''' <summary>
        ''' Выдача Островка: цены живым запросом, всё остальное — из нашей выгрузки фида.
        '''
        ''' Устройство взято у живого поиска сайта (Search_yandex.aspx.vb,
        ''' TryHandleOstrovokSearch) и повторено намеренно: в ответе search/serp/geo нет ни
        ''' названия, ни адреса, ни координат, ни фотографий — только hid, цена, номер и
        ''' питание. Статика берётся по hid из HotelsDb.FetchPartnerFeedHotelsByHids, и
        ''' гостиница, которой в нашей выгрузке нет, просто пропускается: показать её нечем.
        '''
        ''' Радиус берётся OstrovokApiClient.GeoRadius() — ровно тот, что работает в живом
        ''' поиске сайта. Свой не подставляем: в проекте единица этого параметра спорная
        ''' (комментарий у SearchSerpGeo говорит "километры", а значение по умолчанию 30000),
        ''' и догадка здесь стоила бы пустой выдачи. Сужение до района делает расстояние у
        ''' вызывающего — оно считается по координатам из фида и в единицах не сомневается.
        '''
        ''' Детей не передаём вовсе: инструмент чата про них не спрашивает, а пустой список
        ''' — ровно та форма запроса, которая подтверждена присланным образцом.
        ''' </summary>
        Private Shared Function SearchOstrovok(lat as double, lng as double, countryId as integer,
                                               guests as integer, starsCsv as string,
                                               priceMax as double?,
                                               outcome as ChatHotelSearchResult) as List(Of YandexHotel)
            dim result as new List(Of YandexHotel)

            dim countryCode as string = HotelsDb.OstrovokFeedCountryCode(countryId)
            dim currency as string = OstrovokApiClient.ResolveCurrency(Nothing, countryCode)
            dim client as new OstrovokApiClient()

            ' Даты уже в outcome — названные человеком или ближайшие, см. ApplyDates.
            dim serp as List(Of OstrovokSerpHotel) = client.SearchSerpGeo(
                lat, lng, OstrovokApiClient.GeoRadius(), outcome.CheckIn, outcome.CheckOut,
                guests, New List(Of Integer)(), OstrovokApiClient.Residency(),
                OstrovokApiClient.Language(), currency)

            ' Запрос не удался — так и говорим. Их клиент не бросает исключение, а кладёт
            ' причину в LastError и возвращает пустой список (так же читает его живой поиск
            ' сайта). Без этой проверки отказ API выглядел бы как «гостиниц нет», и модель
            ' уверенно сказала бы человеку неправду.
            if not string.IsNullOrEmpty(client.LastError) then
                outcome.ErrorMessage = "Островок не ответил на запрос."
                return result
            end if

            ' Пусто на сегодня — пробуем от завтра, по той же причине, что и у Яндекса, и
            ' с той же оговоркой: только если даты не называли. Повтор ровно один и только
            ' после УСПЕШНОГО пустого ответа — лимит частоты у них жёсткий (в ответе видно
            ' окно вида 10 запросов в минуту), и второй запрос после отказа потратил бы его
            ' впустую.
            if (serp is nothing orelse serp.Count = 0) andalso not outcome.DatesAsked then
                dim tomorrow as string = PlusDaysIso(1)
                dim afterTomorrow as string = PlusDaysIso(2)

                dim retry as List(Of OstrovokSerpHotel) = client.SearchSerpGeo(
                    lat, lng, OstrovokApiClient.GeoRadius(), tomorrow, afterTomorrow,
                    guests, New List(Of Integer)(), OstrovokApiClient.Residency(),
                    OstrovokApiClient.Language(), currency)

                if string.IsNullOrEmpty(client.LastError) andalso
                   retry isnot nothing andalso retry.Count > 0 then
                    serp = retry
                    outcome.CheckIn = tomorrow
                    outcome.CheckOut = afterTomorrow
                end if
            end if

            if serp is nothing orelse serp.Count = 0 then
                return result
            end if

            dim checkInDate as DateTime? = ParseIso(outcome.CheckIn)
            dim checkOutDate as DateTime? = ParseIso(outcome.CheckOut)

            dim staticByHid as Dictionary(Of String, BigDataHotel) = HotelsDb.FetchPartnerFeedHotelsByHids(
                serp.Select(Function(h) h.Hid).ToList(), countryId,
                checkInDate, checkOutDate, guests, currency)

            if staticByHid is nothing then
                return result
            end if

            ' Чего нет в фиде — ищем в своём кэше описаний, а чего нет и там, спрашиваем у
            ' самого Островка (hotel/info). Так выдача появляется и по странам, которых в
            ' выгрузке нет вовсе, — по России в первую очередь.
            dim missing as List(Of OstrovokSerpHotel) = serp.
                Where(Function(h) not staticByHid.ContainsKey(h.Hid)).ToList()

            dim infoByHid as Dictionary(Of String, OstrovokStaticHotel) =
                HotelsDb.FetchOstrovokInfoByHids(missing.Select(Function(h) h.Hid).ToList())

            if infoByHid is nothing then
                infoByHid = New Dictionary(Of String, OstrovokStaticHotel)(StringComparer.OrdinalIgnoreCase)
            end if

            ' Сколько описаний разрешено запросить за один поиск. Не больше горстки, и это
            ' не осторожность, а их лимит частоты: порядка десяти запросов в минуту на ключ
            ' (видно в ответе, debug.api_endpoint.remaining). Тридцать гостиниц одного
            ' поиска так не описать — это три минуты и весь лимит, который нужен самому
            ' поиску. Поэтому добираем понемногу, складываем в кэш, и описания копятся от
            ' поиска к поиску; прогреть разом можно только выгрузкой их дампа, как сделан
            ' PartnerFeed.
            dim asked as integer = 0

            for each offer as OstrovokSerpHotel in missing
                if asked >= OstrovokInfoPerSearch then
                    Exit For
                end if

                if infoByHid.ContainsKey(offer.Hid) orelse string.IsNullOrEmpty(offer.IdSlug) then
                    Continue For
                end if

                dim fresh as OstrovokStaticHotel = client.HotelInfo(offer.IdSlug)
                asked += 1

                if fresh is nothing then
                    ' Отказ по одной гостинице не повод бросать поиск: остальные
                    ' показываются как есть. Но и долбиться дальше незачем — скорее всего
                    ' это лимит, и следующие запросы уйдут впустую.
                    Exit For
                end if

                if string.IsNullOrEmpty(fresh.Hid) then
                    fresh.Hid = offer.Hid
                end if

                HotelsDb.StoreOstrovokInfo(fresh)
                infoByHid(offer.Hid) = fresh
            next

            for each offer as OstrovokSerpHotel in serp
                dim feedHotel as BigDataHotel = Nothing
                dim hotel as YandexHotel = Nothing

                if staticByHid.TryGetValue(offer.Hid, feedHotel) andalso feedHotel isnot nothing then
                    hotel = New YandexHotel()
                    hotel.Name = feedHotel.Name
                    hotel.Address = feedHotel.Address
                    hotel.CityName = feedHotel.City
                    hotel.Stars = feedHotel.Stars
                    hotel.AccommType = if(feedHotel.TypeHotel, "")
                    hotel.Latitude = feedHotel.Latitude
                    hotel.Longitude = feedHotel.Longitude
                    hotel.ImageUrls = feedHotel.ImageUrls
                    hotel.ImageUrl = feedHotel.ImageUrl
                    hotel.LandingUrl = HotelsFormat.WithYandexErid(feedHotel.HotelUrl)
                    hotel.LocalMatch = feedHotel
                else
                    dim info as OstrovokStaticHotel = Nothing

                    if infoByHid.TryGetValue(offer.Hid, info) andalso info isnot nothing then
                        hotel = New YandexHotel()
                        hotel.Name = info.Name
                        hotel.Address = info.Address
                        hotel.CityName = info.CityName
                        hotel.Stars = info.Stars
                        hotel.AccommType = if(info.Kind, "")
                        hotel.Latitude = info.Latitude
                        hotel.Longitude = info.Longitude
                        hotel.ImageUrls = info.ImageUrls
                        hotel.Rating = info.Rating

                        if info.ImageUrls isnot nothing andalso info.ImageUrls.Count > 0 then
                            hotel.ImageUrl = info.ImageUrls(0)
                        end if

                        ' Короткая форма адреса — /rooms/{слаг}: длинная требует слагов
                        ' страны и города, а их в hotel/info нет. Та же ссылка собирается
                        ' для белорусской выдачи, когда слага страны не оказалось, см.
                        ' HotelsFormat.OstrovokHotelUrl.
                        hotel.LandingUrl = HotelsFormat.OstrovokRoomsUrl(
                            offer.Hid, checkInDate, checkOutDate, guests, currency, info.IdSlug)
                    end if
                end if

                if hotel isnot nothing then
                    hotel.HotelId = offer.Hid
                    hotel.Price = offer.TotalPrice
                    hotel.Currency = offer.Currency
                    hotel.RoomTypeName = offer.RoomName
                    hotel.MealTypeName = OstrovokApiClient.MealLabel(offer.MealToken)

                    result.Add(hotel)
                end if
            next

            ' Звёзды и цену отсекаем здесь, а не запросом: в search/serp/geo таких
            ' параметров нет вовсе. Так же поступает живой поиск сайта с удобствами —
            ' чего API не умеет, фильтруется по нашему фиду после ответа.
            dim starsWanted as List(Of Integer) = ParseStars(starsCsv)

            if starsWanted.Count > 0 then
                result = result.Where(Function(h) starsWanted.Contains(h.Stars)).ToList()
            end if

            ' Потолок цены применяется ТОЛЬКО к рублёвой выдаче. Человек называет бюджет в
            ' рублях, а здесь цены приходят в валюте страны (ResolveCurrency отдаёт BYN для
            ' Беларуси, KZT для Казахстана), и пересчитать их нечем: курса в проекте нет ни
            ' одного — сам Островок решает ту же беду не курсом, а отдельной границей
            ' ползунка на каждую валюту (OstrovokApiClient.PriceSliderMax). Сравнивать 3000
            ' рублей с 3000 тенге было бы не фильтром, а случайностью.
            if priceMax.HasValue andalso priceMax.Value > 0 then
                ' Валюта у всей выдачи одна — она уходит параметром запроса, поэтому
                ' достаточно посмотреть первую строку.
                dim rub as boolean = result.Count = 0 orelse
                                     string.Equals(if(result(0).Currency, ""), "RUB",
                                                   StringComparison.OrdinalIgnoreCase)

                if rub then
                    ' Цена обязана быть известной: гостиница без цены при названном бюджете
                    ' — это не "подходит", а "неизвестно", и в выдаче по бюджету ей не место.
                    result = result.Where(Function(h) h.Price.HasValue AndAlso
                                                      CDbl(h.Price.Value) <= priceMax.Value).ToList()
                else
                    outcome.PriceFilterSkipped = True
                end if
            end if

            return result
        End Function

        ''' <summary>
        ''' Типы жилья, которые считаются квартирой, а не гостиницей. Значение приходит в
        ''' AccommType: у Яндекса это ключ accomm_type из его API, у Островка — колонка kind
        ''' фида, приведённая к нижнему регистру (см. FetchPartnerFeedHotelsByHids). Русская
        ''' подпись проверяется затем, что тем же полем пользуются пути, где тип уже переведён
        ''' (fn_GetAccommodationTypeRu).
        '''
        ''' Апарт-отель сюда НЕ входит, и это не недосмотр: сравнение строгое, на равенство, —
        ''' то же правило и теми же словами стоит в выдаче лендингов (OstrovokNoApartmentsSql,
        ''' BigDataNoApartmentsSql). Апарт-отель это гостиница, а не чья-то квартира.
        ''' </summary>
        Private Shared ReadOnly ApartmentTypeKeys As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase) From {
            "apartment", "апартаменты"
        }

        ''' <summary>
        ''' Оставить то, о чём просили: гостиницы или, если человек попросил именно их,
        ''' квартиры и апартаменты.
        '''
        ''' Зачем вообще: на "гостиницы в Бресте" в ответе оказались "Квартира в тихом районе"
        ''' и "Апартаменты в центре". Человек спросил про гостиницы — значит и показывать надо
        ''' гостиницы. То же правило давно работает в выдаче лендингов: апартаменты там видны
        ''' только по явно выбранному типу.
        '''
        ''' Тип неизвестен (пустая строка) — вариант остаётся при поиске гостиниц и выпадает
        ''' при поиске апартаментов: в первом случае мы не выбрасываем то, про что не знаем,
        ''' во втором — не выдаём за апартаменты то, что ими не названо.
        '''
        ''' Фильтр стоит ДО отсечения по радиусу и до Take(HotelsPerAnswer): иначе квартиры
        ''' занимали бы места в восьмёрке и вытесняли гостиницы, которые в выдаче есть.
        ''' </summary>
        Private Shared Function KeepWantedType(hotels as List(Of YandexHotel),
                                               outcome as ChatHotelSearchResult) as List(Of YandexHotel)
            dim result as new List(Of YandexHotel)

            if hotels is nothing then
                return result
            end if

            dim wantApartments as boolean = outcome.WantsApartments

            for each hotel as YandexHotel in hotels
                dim kind as string = if(hotel.AccommType, "").Trim()
                dim isApartment as boolean = kind.Length > 0 andalso ApartmentTypeKeys.Contains(kind)

                if isApartment = wantApartments then
                    result.Add(hotel)
                else
                    outcome.TypeFilterDropped += 1
                end if
            next

            return result
        End Function

        ''' <summary>Звёзды из "4,5" числами. Пустая строка — пустой список.</summary>
        Private Shared Function ParseStars(starsCsv as string) as List(Of Integer)
            dim wanted as new List(Of Integer)

            if string.IsNullOrEmpty(starsCsv) then
                return wanted
            end if

            for each part as string in starsCsv.Split(","c)
                dim value as integer

                if Integer.TryParse(part.Trim(), value) andalso value > 0 then
                    wanted.Add(value)
                end if
            next

            return wanted
        End Function

        ''' <summary>Дата из ГГГГ-ММ-ДД. Nothing — строка пустая или не разобралась.</summary>
        ''' Два вида записи, а не один. Инструмент просит ГГГГ-ММ-ДД, и свои даты мы
        ''' собираем именно так, но модель легко напишет "2026-11-5" без ведущего нуля — и
        ''' строгий разбор отправил бы человека искать на ближайшие даты вместо названных.
        ''' Разбор остаётся ТОЧНЫМ по виду: общий Parse принял бы "11/05/2026" и молча
        ''' решил бы за нас, ноябрь это или май.
        Private Shared ReadOnly IsoDateFormats As String() = New String() {"yyyy-MM-dd", "yyyy-M-d"}

        Private Shared Function ParseIso(value as string) as DateTime?
            dim parsed as DateTime

            if not string.IsNullOrEmpty(value) andalso
               DateTime.TryParseExact(value.Trim(), IsoDateFormats, CultureInfo.InvariantCulture,
                                      DateTimeStyles.None, parsed) then
                return parsed
            end if

            return Nothing
        End Function

        ''' <summary>Найденное место внутри города.</summary>
        Private Class ChatPlaceMatch
            Public Property Name As String = ""
            Public Property Kind As String = ""
            Public Property Latitude As Double
            Public Property Longitude As Double
            Public Property RadiusKm As Double
        End Class

        ''' <summary>
        ''' Место внутри города по названию: район, станция метро, пляж. Nothing — не нашлось.
        '''
        ''' Порядок перебора не случаен. Район первым: о нём и спрашивают чаще всего, и область
        ''' он покрывает самую большую. Метро вторым: названия станций часто совпадают с
        ''' названиями районов ("Сокольники", "Арбатская"), и если спросили "у Сокольников",
        ''' район ближе к смыслу, чем вестибюль станции. Пляж последним — их мало и названия
        ''' у них своеобразные.
        '''
        ''' Сравнение: сначала точное совпадение, потом вхождение. Вхождение нужно потому, что
        ''' человек пишет "Адлер", а в справочнике может лежать "Адлерский район".
        ''' </summary>
        Private Shared Function FindPlace(cityId as integer, query as string) as ChatPlaceMatch
            ' Типы справочников пишутся с HotelsDb. — они ВЛОЖЕНЫ в этот класс, а не лежат
            ' в пространстве имён, и без приставки компилятор отвечает BC30002 "тип не
            ' определён". У помощника по подбору жилья это не всплывало: там тип нигде не
            ' называется, везде вывод типа (dim city = cities(0)).
            dim needle as string = query.Trim().ToLowerInvariant()

            Try
                dim districts = HotelsDb.GetDistrictsForCity(cityId)

                if districts isnot nothing then
                    for each exactPass as boolean in New Boolean() {True, False}
                        for each item as HotelsDb.CityDistrict in districts
                            if NameMatches(item.AreaName, needle, exactPass) then
                                return MakeMatch(item.AreaName, "район", item.Latitude, item.Longitude, DistrictRadiusKm)
                            end if
                        next
                    next
                end if
            Catch
            End Try

            Try
                dim stations = HotelsDb.GetMetroStationsForCity(cityId)

                if stations isnot nothing then
                    for each exactPass as boolean in New Boolean() {True, False}
                        for each item as HotelsDb.MetroStation in stations
                            if NameMatches(item.StationName, needle, exactPass) then
                                return MakeMatch(item.StationName, "метро", item.Latitude, item.Longitude, MetroRadiusKm)
                            end if
                        next
                    next
                end if
            Catch
            End Try

            Try
                dim beaches = HotelsDb.GetBeachesForCity(cityId)

                if beaches isnot nothing then
                    for each exactPass as boolean in New Boolean() {True, False}
                        for each item as HotelsDb.BeachInfo in beaches
                            if NameMatches(item.BeachName, needle, exactPass) then
                                return MakeMatch(item.BeachName, "пляж", item.Latitude, item.Longitude, BeachRadiusKm)
                            end if
                        next
                    next
                end if
            Catch
            End Try

            return nothing
        End Function

        ''' <summary>
        ''' Совпало ли название. exact — только точное равенство; иначе вхождение в любую
        ''' сторону, но не короче трёх знаков: по двум буквам совпадёт что угодно.
        ''' </summary>
        Private Shared Function NameMatches(candidate as string, needle as string, exact as boolean) as boolean
            if string.IsNullOrEmpty(candidate) orelse needle.Length < 2 then
                return false
            end if

            dim value as string = candidate.Trim().ToLowerInvariant()

            if exact then
                return value = needle
            end if

            if needle.Length < 3 then
                return false
            end if

            return value.IndexOf(needle, StringComparison.Ordinal) >= 0 orelse
                   needle.IndexOf(value, StringComparison.Ordinal) >= 0
        End Function

        ''' <summary>
        ''' Разбор одного поиска словами: кто такой этот город, какой страной он числится и
        ''' кто по этой стране даёт выдачу. Для владельца, /chat?debug=1&amp;city=Ташкент.
        '''
        ''' Понадобилось после живого случая: на "отели в Ташкенте" выдачу дал Яндекс, хотя
        ''' Узбекистан ведёт Островок. Из ответа чата видно только итог, а развилка стоит на
        ''' country_id города и ISO-коде его страны — их и печатаем. Городов показываем ВСЕ
        ''' совпадения по названию, а не одно выбранное: одноимённый посёлок в России
        ''' объяснил бы и выбор Яндекса, и пустую выдачу разом.
        '''
        ''' Ключей и токенов здесь нет — только "задан/не задан".
        ''' </summary>
        Public Shared Function Diagnose(cityName as string, placeName as string,
                                        checkInAsked as string, checkOutAsked as string) as string
            dim lines as new List(Of String)

            lines.Add("=== поиск гостиниц для чата ===")
            lines.Add("просили: city=" & cityName & ", place=" & placeName &
                      ", checkin=" & checkInAsked & ", checkout=" & checkOutAsked)
            lines.Add("токен Яндекса задан: " & (OauthToken().Length > 0).ToString())
            lines.Add("ключи Островка заданы: " & OstrovokApiClient.IsConfigured().ToString())
            lines.Add("адрес API Островка: " & OstrovokApiClient.BaseUrlForDiagnostics())
            lines.Add("")

            if string.IsNullOrEmpty(cityName) orelse cityName.Trim().Length < 2 then
                lines.Add("Город не назван — добавьте &city=Название.")
                return string.Join(Environment.NewLine, lines)
            end if

            Try
                dim cities = HotelsDb.FindCitiesByNamePrefix(cityName.Trim(), 5)

                if cities is nothing orelse cities.Count = 0 then
                    lines.Add("В справочнике городов совпадений нет — поиск ответит ошибкой.")
                    return string.Join(Environment.NewLine, lines)
                end if

                lines.Add("совпадений в справочнике: " & cities.Count & " (берётся первое)")

                for each item as HotelsDb.PartCityListItem in cities
                    dim point as GeoPoint = HotelsDb.GetCityCenter(item.CityId)
                    dim countryId as integer = 0
                    dim countryName as string = ""

                    if point isnot nothing then
                        countryId = point.CountryId
                        countryName = point.CountryName
                    end if

                    dim iso as string = ""

                    if countryId > 0 then
                        iso = HotelsDb.GetCountryIsoCode(countryId)
                    end if

                    lines.Add("  city_id=" & item.CityId & " " & item.CityName &
                              " (" & item.CityUrl & "), регион: " & item.RegionName &
                              ", country_id=" & countryId & " " & countryName &
                              ", ISO: " & if(string.IsNullOrEmpty(iso), "нет", iso) &
                              ", страна в фиде Островка: " & HotelsDb.UsesOstrovokFeed(countryId).ToString())
                next
            Catch ex As Exception
                lines.Add("справочник не ответил: " & ex.Message)
            End Try

            lines.Add("")

            dim outcome as ChatHotelSearchResult = Find(cityName, placeName, 0, Nothing, "",
                                                        checkInAsked, checkOutAsked, "")

            lines.Add("=== что вернул поиск ===")
            lines.Add("город: " & outcome.CityName & " (city_id=" & outcome.CityId & ")")
            lines.Add("точка: " & outcome.CenterLat.ToString(CultureInfo.InvariantCulture) & ", " &
                      outcome.CenterLng.ToString(CultureInfo.InvariantCulture) &
                      ", радиус: " & outcome.RadiusKm.ToString(CultureInfo.InvariantCulture) & " км")
            lines.Add("партнёр: " & if(outcome.Source.Length > 0, outcome.Source, "не выбран"))
            lines.Add("даты: " & outcome.CheckIn & " — " & outcome.CheckOut &
                      " (названы: " & outcome.DatesAsked.ToString() & ")")

            if outcome.DateProblem.Length > 0 then
                lines.Add("с датами: " & outcome.DateProblem)
            end if

            lines.Add("просили тип: " & if(outcome.AccommWanted.Length > 0, outcome.AccommWanted, "гостиницы") &
                      ", отсеяно по типу: " & outcome.TypeFilterDropped)
            lines.Add("место не найдено: " & outcome.PlaceNotFound.ToString() &
                      ", выдача за радиусом: " & outcome.OutsideRadius.ToString() &
                      ", потолок цены пропущен: " & outcome.PriceFilterSkipped.ToString())
            lines.Add("ошибка: " & if(outcome.ErrorMessage.Length > 0, outcome.ErrorMessage, "нет"))
            lines.Add("гостиниц: " & outcome.Hotels.Count)

            for each hotel as YandexHotel in outcome.Hotels
                dim price as string = "цены нет"

                if hotel.Price.HasValue then
                    price = Math.Round(hotel.Price.Value).ToString(CultureInfo.InvariantCulture) & " " & hotel.Currency
                end if

                lines.Add("  " & hotel.Name & " — " & price)
            next

            return string.Join(Environment.NewLine, lines)
        End Function

        Private Shared Function MakeMatch(name as string, kind as string,
                                          lat as double, lng as double, radiusKm as double) as ChatPlaceMatch
            dim match as new ChatPlaceMatch()
            match.Name = name
            match.Kind = kind
            match.Latitude = lat
            match.Longitude = lng
            match.RadiusKm = radiusKm
            return match
        End Function

    End Class

End Namespace
