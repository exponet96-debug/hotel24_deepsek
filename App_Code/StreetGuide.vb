Imports System
Imports System.Collections.Generic
Imports System.Configuration
Imports System.Data
Imports System.Data.SqlClient
Imports System.Globalization
Imports System.Text
Imports System.Text.RegularExpressions
Imports System.Web
Imports System.Web.Caching

Namespace HotelsApp

    ''' <summary>
    ''' Рассказ об улице внизу её лендинга: что это за улица, как с транспортом, где тут
    ''' тише, а где ночью шумно, и на что смотреть, выбирая жильё именно здесь.
    '''
    ''' Текст пишет модель (CloudChatAgent.AskOnce) по заданию владельца — само задание
    ''' лежит ниже в Prompt, слово в слово, как он его прислал. Подставляются только
    ''' название улицы и города, и берутся они ИЗ БАЗЫ по street_id, а не из адреса
    ''' запроса: пустить в задание модели строку из адреса значило бы отдать ей перо.
    '''
    ''' Почему подгрузкой, а не сразу в странице. Ответ модели идёт секунды, а лендинг
    ''' должен открываться мгновенно — и открывается он тысячам обходчиков, которым этот
    ''' рассказ не нужен вовсе. Блок грузится отдельным запросом и только когда человек
    ''' до него долистал (см. Landing.aspx, IntersectionObserver): скрипт выполняется у
    ''' человека, а не у обходчика, и денег на обходчиков не тратится.
    '''
    ''' Деньги вообще главная забота этого модуля, поэтому ограничителей три:
    '''   1. Готовый текст лежит в памяти приложения GuideCacheDays суток — улица за это
    '''      время не меняется, а первый же посетитель оплачивает рассказ для всех.
    '''   2. Он же лежит в базе (PlaceGuides) GuideRefreshDays суток — выкладка память
    '''      обнуляет, а база переживает её.
    '''   3. На всё приложение не больше GuidesPerDay новых рассказов в сутки.
    ''' Упёрлись в потолок — блок просто не показывается, а уже готовые тексты из памяти и
    ''' базы отдаются по-прежнему.
    ''' </summary>
    Public Class StreetGuide

        ''' <summary>Сколько суток держим готовый рассказ в памяти. Память — первый ярус,
        ''' за ней база (см. StoredGuide), и перезапуск приложения теперь не теряет
        ''' написанное.</summary>
        Private Const GuideCacheDays As Integer = 30

        ''' <summary>Сколько суток рассказ из базы считается годным. Само место не
        ''' меняется, но внутри рассказа стоят ссылки с датами и упоминания цен, а они
        ''' за три месяца устаревают — старая строка просто переписывается новой.</summary>
        Private Const GuideRefreshDays As Integer = 90

        ''' <summary>Сколько новых рассказов разрешено всему сайту в сутки. Потолок на
        ''' расходы: мест в справочниках десятки тысяч, и без него один обход мог бы
        ''' заказать модели столько текстов, сколько никто не планировал оплачивать.
        '''
        ''' Было 300. Поднято до 3000 по решению владельца: при 300 прогрев страниц
        ''' упирался в потолок на первой же сотне, а посчитанный на весь справочник он всё
        ''' равно растянут на дни.
        '''
        ''' Часового потолка по адресу (было 6 новых рассказов в час с одного IP) больше
        ''' нет — он мешал самому владельцу: обход своих же страниц упирался в него после
        ''' шестой и дальше получал пустые ответы, неотличимые от «рассказывать нечего».
        ''' Защита кошелька теперь только здесь, и она общая на всех.</summary>
        Private Const GuidesPerDay As Integer = 10

        ''' <summary>Сколько гостиниц из нашей базы показать модели и в каком радиусе их
        ''' брать. Десяти хватает, чтобы было из чего выбрать, и мало, чтобы не съесть
        ''' половину задания; два километра — это всё ещё «у этой улицы», а не «в этом
        ''' районе».</summary>
        Private Const NearbyHotelCount As Integer = 10
        Private Const NearbyRadiusKm As Double = 2.0

        ''' <summary>Радиус для рассказа о городе: вокруг центра, но шире — иначе в список
        ''' попадут десять гостиниц одного квартала.</summary>
        Private Const CityRadiusKm As Double = 7.0

        ''' <summary>Радиус для рассказа о районе. Меньше городского и больше точечного:
        ''' район — это не адрес, но и не весь город, а семь километров от его середины
        ''' накрыли бы половину соседних.</summary>
        Private Const AreaRadiusKm As Double = 4.0

        ''' <summary>Сколько районов города показать модели. Десяти хватает, чтобы было из
        ''' чего выбрать, и мало, чтобы список не занял половину задания.</summary>
        Private Const DistrictCount As Integer = 10

        ''' <summary>Потолок длины ответа. Пять пунктов задания в 2500 токенов укладываются
        ''' с запасом, но запас нужен: оборванный на полуслове рассказ хуже короткого.</summary>
        Private Const GuideMaxTokens As Integer = 2500

        ''' <summary>Разряд места из того, что приехало в адресе ручки. Пустая строка —
        ''' разряд незнакомый, и рассказывать не о чем: чужое значение в ключе кэша и в
        ''' колонке kind нам ни к чему.</summary>
        Private Shared Function KindOf(kind as string) as string
            if string.Equals(kind, CityKind, StringComparison.OrdinalIgnoreCase) then
                return CityKind
            end if

            if string.Equals(kind, MetroKind, StringComparison.OrdinalIgnoreCase) then
                return MetroKind
            end if

            if string.Equals(kind, VokKind, StringComparison.OrdinalIgnoreCase) then
                return VokKind
            end if

            if string.Equals(kind, AreaKind, StringComparison.OrdinalIgnoreCase) then
                return AreaKind
            end if

            if string.Equals(kind, BusKind, StringComparison.OrdinalIgnoreCase) then
                return BusKind
            end if

            if string.Equals(kind, HallKind, StringComparison.OrdinalIgnoreCase) then
                return HallKind
            end if

            if string.Equals(kind, BeachKind, StringComparison.OrdinalIgnoreCase) then
                return BeachKind
            end if

            if string.Equals(kind, StreetKind, StringComparison.OrdinalIgnoreCase) then
                return StreetKind
            end if

            return ""
        End Function

        ''' <summary>
        ''' Буква разряда в адресе ручки: /streetguide.ashx?m=123 — станция метро и так
        ''' далее. Здесь, а не на страницах, потому что спрашивают уже трое — лендинг,
        ''' живой поиск и сама ручка, — а буквы должны совпадать у всех. Двумя копиями
        ''' они разъехались бы при первом же новом разряде места.
        '''
        ''' Пляж — p, а не b: b занял автовокзал.
        ''' </summary>
        Public Shared Function ParamName(kind as string) as string
            Select Case KindOf(kind)
                Case MetroKind
                    return "m"
                Case VokKind
                    return "v"
                Case AreaKind
                    return "a"
                Case BusKind
                    return "b"
                Case HallKind
                    return "h"
                Case BeachKind
                    return "p"
                Case CityKind
                    return "c"
                Case Else
                    return "s"
            End Select
        End Function

        ''' <summary>Есть ли чем писать: ключ площадки задан.</summary>
        Public Shared Function IsEnabled() as boolean
            return CloudChatAgent.IsEnabled()
        End Function

        ''' <summary>Разряд места, про которое рассказываем. Строкой, а не перечислением:
        ''' она же приезжает в адресе ручки и ею же различается кэш.</summary>
        Public Const StreetKind as string = "street"
        Public Const MetroKind as string = "metro"
        Public Const CityKind as string = "city"
        Public Const VokKind as string = "vok"
        Public Const AreaKind as string = "area"
        Public Const BusKind as string = "bus"
        Public Const HallKind as string = "hall"
        Public Const BeachKind as string = "beach"

        ''' <summary>
        ''' Готовая разметка рассказа о месте (улица или станция метро) или пустая строка.
        '''
        ''' Пусто бывает по трём разным поводам, и все они для страницы одинаковы: места с
        ''' таким номером нет, модель не ответила, упёрлись в потолок расходов. Во всех
        ''' случаях блок внизу лендинга просто не появляется — пустая рамка с обещанием
        ''' рассказа хуже, чем её отсутствие.
        '''
        ''' cacheOnly — отдать только то, что уже написано (память приложения или база), а
        ''' за новым рассказом к модели не ходить. Так лендинг просит рассказ при пагинации
        ''' и смене фильтров: место на всех страницах выдачи одно и то же, рассказ о нём
        ''' тоже, и платить за него второй раз незачем. Нет готового — отвечаем пусто, и
        ''' блок на этой странице просто не появится.
        ''' </summary>
        Public Shared Function Html(kind as string, placeId as integer,
                                    optional cacheOnly as boolean = False) as string
            if placeId <= 0 orelse not IsEnabled() then
                return ""
            end if

            dim storedKind as string = KindOf(kind)

            if storedKind.Length = 0 then
                return ""
            end if

            dim isMetro as boolean = (storedKind = MetroKind)
            dim isCity as boolean = (storedKind = CityKind)
            dim isVok as boolean = (storedKind = VokKind)
            dim isArea as boolean = (storedKind = AreaKind)
            dim isBus as boolean = (storedKind = BusKind)
            dim isHall as boolean = (storedKind = HallKind)
            dim isBeach as boolean = (storedKind = BeachKind)

            ' Разряд в ключе обязателен: номера городов, улиц и станций живут в разных
            ' справочниках и спокойно совпадают, а рассказ у них разный.
            dim cacheKey as string = "placeguide|" & storedKind & "|" &
                                     placeId.ToString(CultureInfo.InvariantCulture)
            dim cached as string = TryCast(HttpRuntime.Cache(cacheKey), String)

            if cached isnot nothing then
                ' Даты заезда в партнёрских ссылках переписываются на сегодняшние при каждой
                ' отдаче, а не один раз при сборке: рассказ лежит в памяти до выкладки и в
                ' базе до месяца, а ссылка с прошлогодними датами ведёт к партнёру на пустую
                ' выдачу. Подробнее — HotelsFormat.FreshenPartnerDates.
                return HotelsFormat.FreshenPartnerDates(cached)
            end if

            ' Второй ярус — база: память живёт до ближайшей выкладки, а выкладки бывают
            ' каждый день, и без базы каждый рассказ писался бы заново (и оплачивался).
            dim stored as string = StoredGuide(storedKind, placeId)

            if stored.Length > 0 then
                Remember(cacheKey, stored)
                return HotelsFormat.FreshenPartnerDates(stored)
            end if

            ' Дальше начинается платная часть: справочники, поиск гостиниц, запрос к
            ' модели. При пагинации и смене фильтров нам сюда нельзя — см. cacheOnly.
            if cacheOnly then
                return ""
            end if

            dim point as GeoPoint = Nothing

            Try
                if isCity then
                    point = HotelsDb.GetCityCenter(placeId)
                elseif isMetro then
                    point = HotelsDb.GetMetroStationCoordinatesWithCity(placeId)
                elseif isVok then
                    point = HotelsDb.GetVokzalCoordinatesWithCity(placeId)
                elseif isArea then
                    point = HotelsDb.GetDistrictCoordinatesWithCity(placeId)
                elseif isBus then
                    point = HotelsDb.GetBusStationCoordinatesWithCity(placeId)
                elseif isHall then
                    point = HotelsDb.GetConcertHallCoordinatesWithCity(placeId)
                elseif isBeach then
                    point = HotelsDb.GetBeachCoordinatesWithCity(placeId)
                else
                    point = HotelsDb.GetStreetCoordinatesWithCity(placeId)
                end if
            Catch ex as Exception
                return ""
            End Try

            if point is nothing then
                return ""
            end if

            dim placeName as string = point.StreetName

            if isCity then
                placeName = point.CityName
            elseif isMetro then
                placeName = point.MetroName
            elseif isVok then
                placeName = point.VokName
            elseif isArea then
                placeName = point.DistrictName
            elseif isBus then
                placeName = point.BusStationName
            elseif isHall then
                placeName = point.ConcertHallName
            elseif isBeach then
                placeName = point.BeachName
            end if

            if string.IsNullOrEmpty(placeName) then
                return ""
            end if

            if not AllowNewGuide() then
                return ""
            end if

            ' Гостиницы берём ОДИН раз: тот же список уходит и в задание модели, и в
            ' подстановку ссылок — иначе названия в тексте и адреса под ними могли бы
            ' разойтись (выдача меняется, цены тоже).
            ' Радиус зависит от того, насколько велико само место: у города — от центра и
            ' широко, у района — поуже, у точки (улица, станция, вокзал) — совсем узко.
            dim radiusKm as double = NearbyRadiusKm

            if isCity then
                radiusKm = CityRadiusKm
            elseif isArea then
                radiusKm = AreaRadiusKm
            end if

            dim hotels as List(Of BigDataHotel) = NearbyHotels(point, radiusKm)

            ' Районы спрашиваем ОДИН раз: тот же список уходит и в задание, и в
            ' подстановку ссылок — иначе названия в тексте и адреса под ними могли бы
            ' разойтись, да и лишние запросы к справочнику ни к чему.
            dim districts as new Dictionary(Of String, String)(StringComparer.OrdinalIgnoreCase)

            if isCity then
                districts = CityDistricts(point)
            end if

            dim answer as string = CloudChatAgent.AskOnce(Prompt(storedKind, point, hotels, districts),
                                                          GuideMaxTokens)

            if string.IsNullOrEmpty(answer) then
                return ""
            end if

            dim markup as string = LinkHotels(Render(answer), hotels, point.CityName, placeName)

            ' Районы — ссылками на их же страницы. После гостиниц: там, где название
            ' района вдруг совпало с названием гостиницы, ссылка на бронирование полезнее.
            markup = LinkPlaces(markup, districts, placeName)

            if markup.Length = 0 then
                return ""
            end if

            ' Сразу после записи в базу — просьба к Яндексу зайти за новым текстом
            ' (IndexNow). Именно после записи, а не после показа: пока строка не легла в
            ' базу, рассказ живёт только в памяти этого приложения и до робота может не
            ' дожить. Ошибку отправки IndexNow глотает сам, в фоне.
            if StoreGuide(storedKind, placeId, markup, placeName, point.CityName, hotels.Count) then
                IndexNow.Ping(PagePath(storedKind, point, placeId))
            end if

            Remember(cacheKey, markup)

            return HotelsFormat.FreshenPartnerDates(markup)
        End Function

        ''' <summary>
        ''' Путь страницы места от корня сайта — тот самый, по которому её знает поисковик:
        ''' /{city2}/{city_id}/street/{street_url}/{street_id} у улицы и
        ''' /{city2}/{city_id}/metro/{slug}/{metro_id} у станции.
        '''
        ''' Собирается теми же кусками и теми же способами, что CanonicalPath в
        ''' Landing.aspx.vb: слаг станции берётся из metro.metro2 (point.MetroSlug), а не
        ''' из Slugify(название) — для станций с уточнением линии в названии эти два
        ''' способа дают разные строки, и ссылка со вторым ведёт в 404 (проверено, см.
        ''' MetroHref в Metro.aspx.vb).
        '''
        ''' Пустая строка, если слага города нет: без него адрес не собрать, а гадать
        ''' нельзя — отправили бы роботу несуществующую страницу.
        ''' </summary>
        Private Shared Function PagePath(kind as string, point as GeoPoint, placeId as integer) as string
            if point is nothing orelse string.IsNullOrEmpty(point.CityUrlSlug) orelse point.CityId <= 0 then
                return ""
            end if

            dim basePath as string = "/" & HotelsFormat.UrlSlug(point.CityUrlSlug) & "/" &
                                     point.CityId.ToString(CultureInfo.InvariantCulture)

            ' У города адрес на этом и кончается: /{city2}/{city_id}.
            if kind = CityKind then
                return basePath
            end if

            ' У вокзала и аэропорта разряд страницы один, а кусок адреса разный — по
            ' vok_type, ровно как в VokUrlSegment на самой странице.
            if kind = VokKind then
                if string.IsNullOrEmpty(point.VokUrlSlug) then
                    return ""
                end if

                return basePath & "/" & If(point.VokType = 2, "aeroport", "vokzal") & "/" &
                       HotelsFormat.UrlSlug(point.VokUrlSlug) & "/" &
                       placeId.ToString(CultureInfo.InvariantCulture)
            end if

            ' Слаг у всех автовокзалов в адресе один и тот же — так устроены ссылки из
            ' каталога (BusStationHref в BusStations.aspx.vb) и так их знает лендинг,
            ' см. StationUrlSlug в Landing.aspx.vb.
            if kind = BusKind then
                return basePath & "/bus-stations/hotels-near-bus-station/" &
                       placeId.ToString(CultureInfo.InvariantCulture)
            end if

            ' У концертных залов слаг в адресе тоже один на все записи — "hotels-near-
            ' concert-hall", своей колонки у таблицы concerthalls нет (см.
            ' GetConcertHallCoordinatesWithCity и HallUrlSlug в Landing.aspx.vb).
            if kind = HallKind then
                return basePath & "/concert-halls/hotels-near-concert-hall/" &
                       placeId.ToString(CultureInfo.InvariantCulture)
            end if

            ' У пляжа слаг в адресе настоящий — колонка beaches.beach2
            ' (point.BeachUrlSlug), ровно как его собирает CanonicalPath в
            ' Landing.aspx.vb. Нет слага — адрес не собрать, и гадать нельзя.
            if kind = BeachKind then
                if string.IsNullOrEmpty(point.BeachUrlSlug) then
                    return ""
                end if

                return basePath & "/beaches/" & HotelsFormat.UrlSlug(point.BeachUrlSlug) & "/" &
                       placeId.ToString(CultureInfo.InvariantCulture)
            end if

            if kind = AreaKind then
                if string.IsNullOrEmpty(point.DistrictUrlSlug) then
                    return ""
                end if

                return basePath & "/area/" & HotelsFormat.UrlSlug(point.DistrictUrlSlug) & "/" &
                       placeId.ToString(CultureInfo.InvariantCulture)
            end if

            if kind = MetroKind then
                dim slug as string = If(string.IsNullOrEmpty(point.MetroSlug),
                                        HotelsFormat.Slugify(point.MetroName), point.MetroSlug)

                if string.IsNullOrEmpty(slug) then
                    return ""
                end if

                return basePath & "/metro/" & HttpUtility.UrlPathEncode(slug) & "/" &
                       placeId.ToString(CultureInfo.InvariantCulture)
            end if

            if string.IsNullOrEmpty(point.StreetUrlSlug) then
                return ""
            end if

            return basePath & "/street/" & HotelsFormat.UrlSlug(point.StreetUrlSlug) & "/" &
                   placeId.ToString(CultureInfo.InvariantCulture)
        End Function

        ''' <summary>Положить рассказ в память приложения — первый ярус перед базой.</summary>
        Private Shared Sub Remember(cacheKey as string, markup as string)
            HttpRuntime.Cache.Insert(cacheKey, markup, Nothing,
                                     DateTime.UtcNow.AddDays(GuideCacheDays),
                                     Cache.NoSlidingExpiration)
        End Sub

        ''' <summary>
        ''' Задание для модели. Текст владельца, слово в слово — у улицы свой, у станции
        ''' метро свой; подставлены только название места и города.
        '''
        ''' Падежи не выдумываются: у улицы берётся готовая предложная форма справочника
        ''' (street_pred, та же, из которой собран текст под заголовком лендинга), у города
        ''' — city_pred. У станции склонять нечего: само слово «метро» не склоняется, а
        ''' название остаётся как есть. Нет готовой формы — ставим именительное название,
        ''' фраза получится корявее, но верной: модели важно, ЧТО за место, а не как оно
        ''' просклонялось.
        ''' </summary>
        Private Shared Function Prompt(kind as string, point as GeoPoint,
                                       hotels as List(Of BigDataHotel),
                                       districts as Dictionary(Of String, String)) as string
            dim isMetro as boolean = (kind = MetroKind)
            dim isCity as boolean = (kind = CityKind)
            dim isVok as boolean = (kind = VokKind)
            dim isArea as boolean = (kind = AreaKind)
            dim isBus as boolean = (kind = BusKind)
            dim isHall as boolean = (kind = HallKind)
            dim isBeach as boolean = (kind = BeachKind)

            ' У аэропорта и вокзала один разряд страницы (таблица vok, см. vok_type), а
            ' слово в задании должно быть своё: рассказ про «железнодорожный вокзал
            ' Шереметьево» читался бы как издевательство.
            dim vokWord as string = If(point.VokType = 2, "аэропорт", "железнодорожный вокзал")
            dim vokShort as string = If(point.VokType = 2, "аэропорта", "вокзала")

            dim city as string = If(string.IsNullOrEmpty(point.CityNamePrepositional),
                                    point.CityName, point.CityNamePrepositional)

            dim sb as new StringBuilder()

            sb.Append("Ты — опытный местный гид и эксперт по туризму. Твоя задача — составить ")

            if isCity then
                sb.Append("подробное, честное и практичное описание города ")
                sb.Append(CityFullName(point))
                sb.Append(" с точки зрения поиска гостиниц и проживания в нём.").AppendLine()
            elseif isBus then
                sb.Append("подробное, честное и практичное описание: ")

                ' Слово "автовокзал" перед названием — только если его там ещё нет:
                ' половина записей так и называется, и выходило бы "автовокзал
                ' Автовокзал".
                if point.BusStationName.IndexOf("автовокзал", StringComparison.OrdinalIgnoreCase) < 0 then
                    sb.Append("автовокзал ")
                end if

                sb.Append(point.BusStationName)

                if city.Length > 0 then
                    sb.Append(" (").Append(city).Append(")")
                end if

                ' Адрес обязателен именно здесь. Названия у автовокзалов сплошь
                ' одинаковые — "Автовокзал", "Центральный автовокзал", — и по одному
                ' названию с городом модель не поймёт, о каком из трёх в этом городе
                ' речь. Адрес прогоняется через тот же FormatHotelAddress, что и адреса
                ' в карточках: из него убираются область, район и страна, остаётся
                ' ориентир.
                dim address as string = HotelsFormat.FormatHotelAddress(point.PlaceAddress, point.CountryName)

                if not string.IsNullOrEmpty(address) then
                    sb.Append(", адрес: ").Append(address)
                end if

                sb.Append(" — с точки зрения поиска гостиниц и проживания рядом с ним.").AppendLine()
            elseif isHall then
                sb.Append("подробное, честное и практичное описание: ")

                ' Слово "зал" перед названием — только если его в названии ещё нет:
                ' "Большой зал филармонии" с припиской выходил бы "концертный зал Большой
                ' зал филармонии". Проверка по одному корню, а не по списку слов:
                ' названия у залов самые разные ("Крокус Сити Холл", "Дворец культуры"),
                ' и приписка "концертный зал" перед любым из них верна.
                if point.ConcertHallName.IndexOf("зал", StringComparison.OrdinalIgnoreCase) < 0 then
                    sb.Append("концертный зал ")
                end if

                sb.Append(point.ConcertHallName)

                if city.Length > 0 then
                    sb.Append(" (").Append(city).Append(")")
                end if

                ' Адрес нужен по той же причине, что у автовокзала: "Дом культуры" и
                ' "Городской дворец культуры" в одном городе бывают в нескольких местах, и
                ' без адреса модель не поймёт, о каком речь. FormatHotelAddress — тот же,
                ' что у адресов в карточках: убирает область, район и страну.
                dim hallAddress as string = HotelsFormat.FormatHotelAddress(point.PlaceAddress, point.CountryName)

                if not string.IsNullOrEmpty(hallAddress) then
                    sb.Append(", адрес: ").Append(hallAddress)
                end if

                sb.Append(" — с точки зрения поиска гостиниц и проживания рядом с ним.").AppendLine()
            elseif isBeach then
                sb.Append("подробное, честное и практичное описание: ")

                ' Слово "пляж" перед названием — только если его в названии ещё нет:
                ' половина записей так и называется ("Пляж Альбатрос"), и выходило бы
                ' "пляж Пляж Альбатрос". Та же осторожность, что у автовокзала и зала.
                if point.BeachName.IndexOf("пляж", StringComparison.OrdinalIgnoreCase) < 0 then
                    sb.Append("пляж ")
                end if

                sb.Append(point.BeachName)

                if city.Length > 0 then
                    sb.Append(" (").Append(city).Append(")")
                end if

                ' Адрес нужен по той же причине, что у автовокзала: названия у пляжей
                ' сплошь одинаковые — "Центральный", "Южный", "Солнечный", — и по одному
                ' названию с городом модель не поймёт, о каком из них речь. Через тот же
                ' FormatHotelAddress, что и адреса в карточках: убирает область, район и
                ' страну, оставляет ориентир.
                dim beachAddress as string = HotelsFormat.FormatHotelAddress(point.PlaceAddress, point.CountryName)

                if not string.IsNullOrEmpty(beachAddress) then
                    sb.Append(", адрес: ").Append(beachAddress)
                end if

                sb.Append(" — с точки зрения поиска гостиниц и проживания рядом с ним.").AppendLine()
            elseif isArea then
                sb.Append("подробное, честное и практичное описание района ")
                sb.Append(point.DistrictName)

                if city.Length > 0 then
                    sb.Append(" (").Append(city).Append(")")
                end if

                sb.Append(" с точки зрения поиска гостиниц и проживания в нём.").AppendLine()
            elseif isVok then
                sb.Append("подробное, честное и практичное описание: ").Append(vokWord)
                sb.Append(" ").Append(point.VokName)

                if city.Length > 0 then
                    sb.Append(" (").Append(city).Append(")")
                end if

                sb.Append(" с точки зрения поиска гостиниц и проживания рядом с ним.").AppendLine()
            elseif isMetro then
                sb.Append("подробное, честное и практичное описание станции метро ")
                sb.Append(point.MetroName)

                if city.Length > 0 then
                    sb.Append(" (").Append(city).Append(")")
                end if

                sb.Append(" с точки зрения поиска гостиниц и проживания рядом с ней.").AppendLine()
            else
                dim street as string = If(string.IsNullOrEmpty(point.StreetNamePrepositional),
                                          point.StreetName, point.StreetNamePrepositional)

                sb.Append("подробное, честное и практичное описание улицы ").Append(point.StreetName)
                sb.Append(" (").Append(street)

                if city.Length > 0 then
                    sb.Append(", ").Append(city)
                end if

                sb.Append(") с точки зрения поиска гостиниц и проживания на ней.").AppendLine()
            end if

            sb.AppendLine()
            sb.AppendLine("Напиши структурированный гид по следующим пунктам:")
            sb.AppendLine()

            if isCity then
                sb.AppendLine("1. Краткий обзор: Общий характер города (шумный, пешеходный, исторический, деловой), его атмосфера и главные особенности.")
                sb.AppendLine("2. Локация и транспорт: Как обстоят дела с доступностью, остановками, парковкой и пешей доступностью до главных достопримечательностей?")
                sb.AppendLine("3. Специфика жилья (Плюсы и Минусы): Опиши честные преимущества проживания здесь (например, красивые виды, много ресторанов) и скрытые недостатки, о которых туристы не догадываются (например, шум от баров под окнами ночью, проблемы с заездом такси, высокие цены).")
                sb.AppendLine("4. Как и где искать гостиницы:")
                sb.AppendLine("   - Какое место рядом с каким метро лучше всего подходит для спокойного отдыха, а какое — для любителей ночной жизни?")
                sb.AppendLine("   - Какие типы жилья здесь преобладают (крупные сетевые отели, бутик-отели, апартаменты)? Предложи варианты гостиниц.")
                sb.AppendLine("5. Полезный лайфхак: Один неочевидный совет для тех, кто собирается бронировать жильё именно в этом городе.")
            elseif isBus then
                ' Автовокзал — это не вокзал в миниатюре. Автобус приходит ночью и уходит
                ' на рассвете, здание часто без зала ожидания, а сам автовокзал нередко
                ' стоит на окраине или вовсе на площади у рынка. Человеку важно, где
                ' переждать несколько часов и как уехать в город, когда транспорт ещё
                ' не ходит.
                sb.AppendLine("1. Краткий обзор: Что это за автовокзал — большой или просто площадка с кассой, куда с него ходят автобусы, где он стоит относительно центра города и что вокруг.")
                sb.AppendLine("2. Как добраться до центра и обратно: Автобусы, маршрутки, метро или трамвай, такси — сколько занимает дорога и ходит ли транспорт рано утром и поздно вечером, когда приходят и уходят рейсы.")
                sb.AppendLine("3. Стоит ли ночевать рядом (Плюсы и Минусы): Честно — кому это нужно (ночной или ранний автобус, пересадка, приезд затемно), а кому лучше ехать в город. И то, о чём не догадываются: есть ли вообще зал ожидания и работает ли он ночью, шум и публика у автовокзала, скудный выбор жилья поблизости, цены за сутки при заезде на несколько часов.")
                sb.AppendLine("4. Как и где искать гостиницы:")
                sb.AppendLine("   - Что важнее у автовокзала: сколько идти пешком с сумками, круглосуточная стойка и ранний выезд, где оставить вещи, есть ли рядом круглосуточная еда.")
                sb.AppendLine("   - Какие типы жилья здесь преобладают (гостиницы, мини-отели, хостелы, квартиры посуточно)? Предложи варианты гостиниц.")
                sb.AppendLine("5. Полезный лайфхак: Один неочевидный совет для тех, кто собирается ночевать у этого автовокзала перед рейсом или после него.")
            elseif isHall then
                ' У концертного зала вопросы свои. Жильё рядом ищут не ради места, а ради
                ' одного вечера: приехали на концерт из другого города, он кончается в
                ' одиннадцать, и дальше важно только одно — как попасть в номер, когда
                ' метро закрывается, а такси у выхода стоит втрое дороже. Общие слова про
                ' «атмосферу района» на такой странице бесполезны.
                sb.AppendLine("1. Краткий обзор: Что это за зал — большой концертный комплекс, филармония, дом культуры или клубная площадка, сколько вмещает и какие концерты там бывают. Где он стоит относительно центра города и что вокруг.")
                sb.AppendLine("2. Как добраться до зала и обратно после концерта: Метро, автобусы, трамвай, такси — сколько занимает дорога. Главное: работает ли транспорт после окончания концерта (а кончаются они в десять-одиннадцать вечера), как быстро разъезжается публика и есть ли парковка, если человек на машине.")
                sb.AppendLine("3. Стоит ли ночевать рядом (Плюсы и Минусы): Честно — кому это нужно (вечерний концерт, приезд из другого города на один вечер, утром обратно), а кому лучше жить в центре. И то, о чём не догадываются заранее: толпа и шум после концерта, пробки на выезде, закрытые кафе в это время, цены на жильё в даты крупных концертов и то, что свободных номеров к этим датам может не остаться вовсе.")
                sb.AppendLine("4. Как и где искать гостиницы:")
                sb.AppendLine("   - Что важнее у концертного зала: сколько идти пешком от выхода, круглосуточная стойка и поздний заезд, тишина в номере, бронь заранее именно на дату концерта.")
                sb.AppendLine("   - Какие типы жилья здесь преобладают (крупные сетевые отели, мини-отели, апартаменты, квартиры посуточно)? Предложи варианты гостиниц.")
                sb.AppendLine("5. Полезный лайфхак: Один неочевидный совет для тех, кто едет на концерт в этот зал и остаётся рядом на ночь.")
            elseif isBeach then
                ' У пляжа вопросы свои, и ни на город, ни на вокзал они не похожи. Жильё
                ' тут выбирают на неделю отпуска, и решают два вопроса: сколько реально
                ' идти до воды и чем придётся заплатить за «первую линию». Общие слова
                ' про «атмосферу места» на такой странице бесполезны, а вот переход через
                ' железнодорожные пути к морю или музыка с набережной до двух ночи — это
                ' ровно то, из-за чего отпуск выходит не таким, как на картинке.
                sb.AppendLine("1. Краткий обзор: Что это за пляж — песчаный, галечный или бетонные плиты, городской и бесплатный или при санатории и платный, широкий или узкий, как заходить в воду и глубоко ли сразу. Насколько он многолюден в разгар сезона и что вокруг — набережная, парк, аквапарк, порт, частный сектор.")
                sb.AppendLine("2. Как добраться до воды и до города: Сколько идти до пляжа и что по дороге — надо ли переходить шоссе или железнодорожные пути, спускаться по длинной лестнице или ехать на лифте. Как доехать до центра города, до вокзала и до аэропорта, ходит ли транспорт поздним вечером.")
                sb.AppendLine("3. Стоит ли жить у этого пляжа (Плюсы и Минусы): Честно — кому подойдёт первая линия, а кому лучше жить в двух-трёх кварталах от воды. И то, о чём не догадываются заранее: музыка с набережной до ночи, шум с пляжа с утра, цены в июле и августе, жильё «в пяти минутах от моря», откуда идти двадцать, отсутствие тени, водоросли или мутная вода при определённом ветре, платный вход и лежаки.")
                sb.AppendLine("4. Как и где искать гостиницы:")
                sb.AppendLine("   - Что важнее у пляжа: сколько РЕАЛЬНО идти до воды и по какой дороге, свой или ближайший пляж у гостиницы, кондиционер и тень во дворе, где завтракать и обедать рядом, парковка. И чем жильё на первой линии отличается от жилья в глубине, кроме цены.")
                sb.AppendLine("   - Какие типы жилья здесь преобладают (гостиницы, гостевые дома, апартаменты, частный сектор)? Предложи варианты гостиниц.")
                sb.AppendLine("5. Полезный лайфхак: Один неочевидный совет для тех, кто собирается жить рядом с этим пляжем.")
            elseif isArea then
                ' У района свои вопросы. Человек, выбирающий район, уже решил ехать в этот
                ' город и спрашивает другое: далеко ли отсюда до центра, спокойно ли тут
                ' вечером, есть ли где поесть рядом и не окажется ли «дешевле» синонимом
                ' «час на транспорте».
                sb.AppendLine("1. Краткий обзор: Что это за район — центральный или окраинный, старый или новый, жилой, деловой или промышленный. Чем он известен и как выглядит на улице.")
                sb.AppendLine("2. Как добраться: Сколько ехать до центра города и до вокзала или аэропорта, какие станции метро и остановки рядом, как здесь с пробками и парковкой.")
                sb.AppendLine("3. Жить здесь (Плюсы и Минусы): Честно — кому этот район подойдёт, а кому нет. И то, о чём не догадываются по карте: шумные улицы, промзона или стройка рядом, пустые вечера, далеко до магазинов и кафе, неспокойные места.")
                sb.AppendLine("4. Как и где искать гостиницы:")
                sb.AppendLine("   - Какая часть района тише и удобнее для отдыха, а какая ближе к ночной жизни и транспорту.")
                sb.AppendLine("   - Какие типы жилья здесь преобладают (крупные сетевые отели, мини-отели, апартаменты)? Предложи варианты гостиниц.")
                sb.AppendLine("5. Полезный лайфхак: Один неочевидный совет для тех, кто собирается бронировать жильё именно в этом районе.")
            elseif isVok andalso point.VokType = 2 then
                ' У аэропорта вопросы свои. Ночуют рядом с ним не ради места, а ради
                ' раннего рейса или долгой пересадки, и человека волнует совсем другое: за
                ' сколько доедешь до города, стоит ли вообще ночевать здесь, разбудит ли
                ' шум полос и примут ли в три часа ночи.
                sb.AppendLine("1. Краткий обзор: Что это за аэропорт — большой или маленький, международный или местный, сколько в нём терминалов и как далеко он от города. Его атмосфера и главные особенности.")
                sb.AppendLine("2. Как добраться до города и обратно: Аэроэкспресс, автобусы, электрички, такси — сколько времени занимает дорога и чем она отличается днём и ночью. Ходит ли транспорт круглосуточно.")
                sb.AppendLine("3. Стоит ли ночевать рядом (Плюсы и Минусы): Честно — кому это нужно (ранний рейс, долгая пересадка, поздняя посадка), а кому лучше ехать в город. И скрытые недостатки, о которых не догадываются: шум взлётной полосы, отсутствие жизни вокруг после восьми вечера, цены выше городских при худшем номере, долгий путь от терминала до самой гостиницы.")
                sb.AppendLine("4. Как и где искать гостиницы:")
                sb.AppendLine("   - Что важнее у аэропорта: бесплатный трансфер до терминала и его расписание, круглосуточная стойка, возможность заселиться ночью и уехать до рассвета, шумоизоляция окон.")
                sb.AppendLine("   - Какие типы жилья здесь преобладают (крупные сетевые отели, капсульные, апартаменты)? Предложи варианты гостиниц.")
                sb.AppendLine("5. Полезный лайфхак: Один неочевидный совет для тех, кто собирается ночевать у этого аэропорта перед рейсом.")
            elseif isVok then
                ' У вокзала вопросы такие же свои, как у аэропорта, только другие: сюда
                ' приезжают ночным поездом и уезжают утренним, тащат чемодан до платформы
                ' пешком и ночуют рядом не ради вида из окна. Общие слова про «атмосферу
                ' места» на такой странице бесполезны.
                sb.AppendLine("1. Краткий обзор: Что это за вокзал — какие направления с него идут, большой он или маленький, историческое это здание или обычное, и где он стоит относительно центра города.")
                sb.AppendLine("2. Как добраться до центра и обратно: Метро, трамвай, автобус, такси — сколько занимает дорога и чем она отличается днём и ночью. Работает ли транспорт в то время, когда приходят и уходят поезда.")
                sb.AppendLine("3. Стоит ли ночевать рядом (Плюсы и Минусы): Честно — кому это нужно (ночной или ранний поезд, пересадка, приезд затемно), а кому лучше ехать в город. И скрытые недостатки, о которых не догадываются: шум поездов и объявлений, публика у вокзала поздним вечером, качество жилья «при вокзале», цены за сутки при заезде на несколько часов.")
                sb.AppendLine("4. Как и где искать гостиницы:")
                sb.AppendLine("   - Что важнее у вокзала: сколько идти до платформы с чемоданом, круглосуточная стойка и ранний выезд, камера хранения, шумоизоляция окон. Какое метро или остановка рядом, если они есть.")
                sb.AppendLine("   - Какие типы жилья здесь преобладают (крупные сетевые отели, мини-отели, хостелы, апартаменты)? Предложи варианты гостиниц.")
                sb.AppendLine("5. Полезный лайфхак: Один неочевидный совет для тех, кто собирается ночевать у этого вокзала перед поездом или после него.")
            elseif isMetro then
                sb.AppendLine("1. Краткий обзор: Общий характер станции метро (шумная, пешеходная, историческая, деловая), её атмосфера и главные особенности.")
                sb.AppendLine("2. Локация и транспорт: Насколько метро удобно географически? Как обстоят дела с доступностью, остановками, парковкой и пешей доступностью до главных достопримечательностей?")
                sb.AppendLine("3. Специфика жилья (Плюсы и Минусы): Опиши честные преимущества проживания здесь (например, красивые виды, много ресторанов) и скрытые недостатки, о которых туристы не догадываются (например, шум от баров под окнами ночью, проблемы с заездом такси, высокие цены).")
                sb.AppendLine("4. Как и где искать гостиницы:")
                sb.AppendLine("   - Какое место рядом с метро лучше всего подходит для спокойного отдыха, а какое — для любителей ночной жизни?")
                sb.AppendLine("   - Какие типы жилья здесь преобладают (крупные сетевые отели, бутик-отели, апартаменты)? Предложи варианты гостиниц.")
                sb.AppendLine("5. Полезный лайфхак: Один неочевидный совет для тех, кто собирается бронировать жильё именно рядом с этим метро.")
            else
                sb.AppendLine("1. Краткий обзор: Общий характер улицы (шумная, пешеходная, историческая, деловая), её атмосфера и главные особенности.")
                sb.AppendLine("2. Локация и транспорт: Насколько улица удобна географически? Как обстоят дела с метро, остановками, парковкой и пешей доступностью до главных достопримечательностей?")
                sb.AppendLine("3. Специфика жилья (Плюсы и Минусы): Опиши честные преимущества проживания здесь (например, красивые виды, много ресторанов) и скрытые недостатки, о которых туристы не догадываются (например, шум от баров под окнами ночью, проблемы с заездом такси, высокие цены).")
                sb.AppendLine("4. Как и где искать гостиницы:")
                sb.AppendLine("   - Какая часть улицы (или её переулки) лучше всего подходит для спокойного отдыха, а какая — для любителей ночной жизни?")
                sb.AppendLine("   - Какие типы жилья здесь преобладают (крупные сетевые отели, бутик-отели, апартаменты)? Предложи варианты гостиниц.")
                sb.AppendLine("5. Полезный лайфхак: Один неочевидный совет для тех, кто собирается бронировать жильё именно на этой улице.")
            end if

            sb.AppendLine()
            sb.AppendLine("Пиши в тёплом, авторитетном и вовлекающем стиле. Избегай рекламных штампов вроде «идеальное место для каждого». Текст должен быть максимально полезным для самостоятельного путешественника.")
            sb.AppendLine()

            dim fromLabel as string = "от улицы"

            if isCity then
                fromLabel = "от центра"
            elseif isMetro then
                fromLabel = "от станции"
            elseif isVok then
                fromLabel = "от " & vokShort
            elseif isArea then
                fromLabel = "от середины района"
            elseif isBus then
                fromLabel = "от автовокзала"
            elseif isHall then
                fromLabel = "от зала"
            elseif isBeach then
                fromLabel = "от пляжа"
            end if

            ' Варианты «где жить» — районами, и только на странице города: внутри района,
            ' улицы или вокзала это уже не вопрос, там место и так выбрано.
            if isCity then
                if districts isnot nothing andalso districts.Count > 0 then
                    sb.AppendLine("Вот районы этого города — это наш справочник, у каждого есть своя страница на сайте:")
                    sb.AppendLine()

                    For Each name as String in districts.Keys
                        sb.Append("- ").AppendLine(name)
                    Next

                    sb.AppendLine()
                    sb.Append("В четвёртом пункте назови два-три района из этого списка, где стоит ")
                    sb.Append("остановиться, и объясни, кому какой подойдёт: где тише, где ближе к ")
                    sb.Append("центру, где дешевле. Названия пиши ТОЧНО как в списке — сайт сам ")
                    sb.Append("превращает их в ссылки на страницы районов. Районов, которых в списке ")
                    sb.Append("нет, не придумывай.").AppendLine()
                    sb.AppendLine()
                end if
            end if

            dim nearby as string = HotelsListText(hotels, fromLabel)

            if nearby.Length > 0 then
                if isCity then
                    sb.AppendLine("Вот гостиницы этого города — это наши собственные данные, они показаны на той же странице:")
                elseif isBus then
                    sb.AppendLine("Вот гостиницы рядом с этим автовокзалом — это наши собственные данные, они показаны на той же странице:")
                elseif isHall then
                    sb.AppendLine("Вот гостиницы рядом с этим концертным залом — это наши собственные данные, они показаны на той же странице:")
                elseif isBeach then
                    sb.AppendLine("Вот гостиницы рядом с этим пляжем — это наши собственные данные, они показаны на той же странице:")
                elseif isArea then
                    sb.AppendLine("Вот гостиницы этого района и вокруг него — это наши собственные данные, они показаны на той же странице:")
                elseif isVok then
                    sb.AppendLine("Вот гостиницы рядом с этим местом — это наши собственные данные, они показаны на той же странице:")
                elseif isMetro then
                    sb.AppendLine("Вот гостиницы рядом с этой станцией — это наши собственные данные, они показаны на той же странице:")
                else
                    sb.AppendLine("Вот гостиницы на этой улице и рядом с ней — это наши собственные данные, они показаны на той же странице:")
                end if
                sb.AppendLine()
                sb.Append(nearby)
                sb.AppendLine()
                sb.Append("В четвёртом пункте предлагай гостиницы ТОЛЬКО из этого списка, по две-три ")
                sb.Append("штуки и с коротким объяснением, кому какая подойдёт. Никаких других названий ")
                sb.Append("не придумывай. Название пиши ТОЧНО так, как оно стоит в списке, без ")
                sb.Append("сокращений и склонения: сайт сам превращает его в ссылку на бронирование, ")
                sb.Append("и изменённое название ссылкой не станет. ")
            else
                sb.Append("Названий гостиниц не придумывай: вместо них опиши, что именно искать ")
                if isCity then
                    sb.Append("в этом городе. ")
                elseif isBus then
                    sb.Append("рядом с этим автовокзалом. ")
                elseif isHall then
                    sb.Append("рядом с этим концертным залом. ")
                elseif isBeach then
                    sb.Append("рядом с этим пляжем. ")
                elseif isArea then
                    sb.Append("в этом районе. ")
                elseif isVok then
                    sb.Append("рядом с этим " & vokShort & ". ")
                else
                    sb.Append(If(isMetro, "рядом с этой станцией. ", "на этой улице. "))
                end if
            end if

            sb.Append("Если про само это место ты ничего достоверного не знаешь, так и напиши одной ")
            sb.Append("строкой и не выдумывай подробностей: выдуманный ориентир хуже, чем его отсутствие.")

            return sb.ToString()
        End Function

        ''' <summary>
        ''' Гостиницы на самой улице и вокруг — из НАШЕЙ базы, тем же поиском, что рисует
        ''' карточки на этой же странице.
        '''
        ''' Зачем список вообще. Просьба «предложи варианты гостиниц» без него означает
        ''' «вспомни названия», а модель либо осторожничает и не называет ничего, либо
        ''' называет гостиницу, которой нет. Со списком у неё нет ни того, ни другого
        ''' повода: предлагать велено только из него. Он же потом превращает названия в
        ''' тексте в ссылки к партнёру (см. LinkHotels).
        '''
        ''' Радиус небольшой — рассказ про улицу, а не про город; порядок по расстоянию,
        ''' чтобы первыми шли те, что действительно на ней. Пустой список, если база
        ''' ничего не вернула или запрос не удался: тогда в задании остаётся запрет
        ''' называть гостиницы вовсе.
        ''' </summary>
        Private Shared Function NearbyHotels(point as GeoPoint, radiusKm as double) as List(Of BigDataHotel)
            Try
                dim found as LandingSearchResult = HotelsDb.SearchLandingHotelsPage(
                    point.Latitude, point.Longitude, radiusKm, point.CityId,
                    "", "", "", CType(Nothing, double?), CType(Nothing, double?),
                    CType(Nothing, double?), CType(Nothing, integer?),
                    "distance", 1, NearbyHotelCount)

                if found isnot nothing andalso found.PageItems isnot nothing then
                    return found.PageItems
                end if
            Catch ex as Exception
                ' Список — подспорье, а не условие: не вышло, значит рассказ будет без
                ' названий, и это лучше, чем страница с ошибкой.
            End Try

            return New List(Of BigDataHotel)()
        End Function

        ''' <summary>Тот же список строками для задания модели: название, звёзды, тип, цена
        ''' и расстояние — всё, по чему она сможет сказать, кому какая подойдёт.</summary>
        Private Shared Function HotelsListText(hotels as List(Of BigDataHotel),
                                               fromLabel as string) as string
            if hotels is nothing orelse hotels.Count = 0 then
                return ""
            end if

            dim sb as new StringBuilder()

            For Each hotel as BigDataHotel in hotels
                if string.IsNullOrEmpty(hotel.Name) then
                    Continue For
                end if

                sb.Append("- ").Append(hotel.Name)

                dim parts as new List(Of String)

                if hotel.Stars > 0 then
                    parts.Add(hotel.Stars.ToString(CultureInfo.InvariantCulture) & " звезды")
                end if

                if not string.IsNullOrEmpty(hotel.TypeHotel) then
                    parts.Add(hotel.TypeHotel)
                end if

                if hotel.Price.HasValue andalso hotel.Price.Value > 0 then
                    parts.Add("от " & CInt(Math.Round(hotel.Price.Value)).ToString(CultureInfo.InvariantCulture) &
                              " " & If(string.IsNullOrEmpty(hotel.Currency), "RUB", hotel.Currency) & " за ночь")
                end if

                if hotel.DistanceKm.HasValue then
                    if hotel.DistanceKm.Value < 1 then
                        parts.Add(CInt(Math.Round(hotel.DistanceKm.Value * 1000)).ToString(CultureInfo.InvariantCulture) &
                                  " м " & fromLabel)
                    else
                        parts.Add(hotel.DistanceKm.Value.ToString("0.#", CultureInfo.InvariantCulture) &
                                  " км " & fromLabel)
                    end if
                end if

                if parts.Count > 0 then
                    sb.Append(" (").Append(string.Join(", ", parts)).Append(")")
                end if

                sb.AppendLine()
            Next

            return sb.ToString()
        End Function

        ''' <summary>
        ''' Названия гостиниц в готовом тексте — ссылками к партнёру.
        '''
        ''' rel у ссылки тот же, что у карточек выдачи (см. HotelCardLinkHtml): ссылка
        ''' партнёрская, вес ей передавать незачем, а noindex поисковики молча пропускают
        ''' и стоит он по просьбе владельца — работу делает nofollow.
        '''
        ''' Ссылку строит САЙТ, а не модель: адрес собирается тем же
        ''' HotelsFormat.EnrichBigDataHotelUrl, что и у карточек этой же страницы, то есть
        ''' с партнёрской меткой и датами. Проси адрес у модели — получишь выдуманный.
        '''
        ''' Подменяются только названия из нашего же списка (их мы ей и давали), и только в
        ''' ТЕКСТЕ: разметка сначала разбирается на куски «тег — текст — тег», и подстановка
        ''' идёт лишь по текстовым кускам. Иначе название, случайно совпавшее с куском
        ''' адреса в href, порвало бы готовую ссылку.
        '''
        ''' Длинные названия заменяются раньше коротких: "Отель Москва" и "Москва" в одном
        ''' списке — и короткое, применённое первым, откусило бы половину длинного.
        ''' </summary>
        ''' <remarks>Public, а не Private: этой же подстановкой пользуется гид по деловым
        ''' площадкам (BusinessGuide). Второй копии разбора готовой разметки на теги и текст
        ''' быть не должно — ошибиться в нём легко, и ошибка разъехалась бы по двум местам.
        ''' streetName там пустой: у города своей улицы нет.</remarks>
        Public Shared Function LinkHotels(markup as string, hotels as List(Of BigDataHotel),
                                           cityName as string, streetName as string) as string
            if string.IsNullOrEmpty(markup) orelse hotels is nothing orelse hotels.Count = 0 then
                return markup
            end if

            dim links as new Dictionary(Of String, String)(StringComparer.OrdinalIgnoreCase)

            For Each hotel as BigDataHotel in hotels
                if string.IsNullOrEmpty(hotel.Name) orelse string.IsNullOrEmpty(hotel.HotelUrl) then
                    Continue For
                end if

                ' Гостиница, названная как сам город или сама улица ("Москва", "Арбат"),
                ' ссылкой не становится: такое слово в рассказе встречается по десять раз
                ' и почти всегда не про гостиницу, а про место.
                if string.Equals(hotel.Name.Trim(), If(cityName, "").Trim(), StringComparison.OrdinalIgnoreCase) orelse
                   string.Equals(hotel.Name.Trim(), If(streetName, "").Trim(), StringComparison.OrdinalIgnoreCase) then
                    Continue For
                end if

                dim escapedName as string = HotelsFormat.H(hotel.Name)

                if links.ContainsKey(escapedName) then
                    Continue For
                end if

                links(escapedName) = HotelsFormat.H(
                    HotelsFormat.EnrichBigDataHotelUrl(hotel.HotelUrl, cityName))
            Next

            return ApplyLinks(markup, links, "street-guide-link", True)
        End Function

        ''' <summary>
        ''' Названия районов в готовом тексте — ссылками на их же страницы сайта.
        '''
        ''' Ссылки внутренние: ни nofollow, ни новой вкладки. Это переход по своему же
        ''' сайту — из рассказа про город в выдачу по выбранному району, то самое
        ''' «где жить», ради которого районы и попали в задание.
        '''
        ''' Район, названный как само место страницы, пропускаем: на странице района
        ''' ссылка на неё же бессмысленна.
        ''' </summary>
        ''' <remarks>Public по той же причине, что и LinkHotels выше: этой же подстановкой
        ''' гид по деловым площадкам (BusinessGuide) превращает названия площадок в ссылки на
        ''' их собственные страницы сайта.</remarks>
        Public Shared Function LinkPlaces(markup as string, places as Dictionary(Of String, String),
                                           placeName as string) as string
            if string.IsNullOrEmpty(markup) orelse places is nothing orelse places.Count = 0 then
                return markup
            end if

            dim links as new Dictionary(Of String, String)(StringComparer.OrdinalIgnoreCase)

            For Each pair as KeyValuePair(Of String, String) in places
                if string.IsNullOrEmpty(pair.Key) orelse string.IsNullOrEmpty(pair.Value) then
                    Continue For
                end if

                if string.Equals(pair.Key.Trim(), If(placeName, "").Trim(), StringComparison.OrdinalIgnoreCase) then
                    Continue For
                end if

                dim escapedName as string = HotelsFormat.H(pair.Key)

                if links.ContainsKey(escapedName) then
                    Continue For
                end if

                links(escapedName) = HotelsFormat.H(pair.Value)
            Next

            return ApplyLinks(markup, links, "street-guide-place", False)
        End Function

        ''' <summary>
        ''' Общая подстановка ссылок: словарь «экранированное название — экранированный
        ''' адрес» и готовая разметка.
        '''
        ''' Подменяются только названия из словаря и только в ТЕКСТЕ: разметка сначала
        ''' разбирается на куски «тег — текст — тег», и подстановка идёт лишь по текстовым
        ''' кускам. Иначе название, случайно совпавшее с куском адреса в href, порвало бы
        ''' готовую ссылку.
        '''
        ''' Длинные названия заменяются раньше коротких: "Отель Москва" и "Москва" в одном
        ''' списке — и короткое, применённое первым, откусило бы половину длинного.
        '''
        ''' Ссылкой становится только ПЕРВОЕ упоминание каждого названия: три ссылки на
        ''' одно и то же в одном рассказе читаются как навязчивость, а не как подсказка.
        ''' </summary>
        Private Shared Function ApplyLinks(markup as string, links as Dictionary(Of String, String),
                                           cssClass as string, external as boolean) as string
            if links.Count = 0 then
                return markup
            end if

            dim names as new List(Of String)(links.Keys)
            names.Sort(AddressOf LongestFirst)

            dim pattern as new StringBuilder()

            For Each name as String in names
                if pattern.Length > 0 then
                    pattern.Append("|")
                end if

                pattern.Append(Regex.Escape(name))
            Next

            dim finder as new Regex(pattern.ToString(), RegexOptions.IgnoreCase)
            dim result as new StringBuilder()
            dim used as new HashSet(Of String)(StringComparer.OrdinalIgnoreCase)

            ' Разбор на теги и текст: в нечётных кусках лежат теги, в чётных — текст.
            For Each chunk as String in Regex.Split(markup, "(<[^>]*>)")
                if chunk.Length = 0 then
                    Continue For
                end if

                if chunk(0) = "<"c then
                    result.Append(chunk)
                    Continue For
                end if

                dim position as integer = 0

                For Each found as Match in finder.Matches(chunk)
                    result.Append(chunk.Substring(position, found.Index - position))

                    dim href as string = Nothing

                    if not used.Contains(found.Value) andalso links.TryGetValue(found.Value, href) then
                        used.Add(found.Value)
                        result.Append("<a class=""").Append(cssClass).Append(""" href=""").Append(href)

                        if external then
                            result.Append(""" target=""_blank"" rel=""nofollow noindex noopener"">")
                        else
                            result.Append(""">")
                        end if

                        result.Append(found.Value).Append("</a>")
                    else
                        result.Append(found.Value)
                    end if

                    position = found.Index + found.Length
                Next

                result.Append(chunk.Substring(position))
            Next

            return result.ToString()
        End Function

        ''' <summary>Сравнение для сортировки названий: сначала длинные. Обычной функцией,
        ''' а не лямбдой на месте, — так однозначнее читается, какой порядок имеется в
        ''' виду.</summary>
        Private Shared Function LongestFirst(first as string, second as string) as integer
            return second.Length.CompareTo(first.Length)
        End Function

        ''' <summary>
        ''' Название города с уточнением: "Красноармейск, Московская область" или
        ''' "Пушкино, Пушкинский район, Московская область".
        '''
        ''' Зачем. Одноимённых городов в России десятки: Красноармейск есть в Подмосковье,
        ''' в Саратовской области и на Донбассе, Пушкино — в Подмосковье и в Азербайджане.
        ''' Модель, получив одно название, расскажет про самый известный из них — то есть
        ''' напишет неправду про тот, на чьей странице это висит.
        '''
        ''' Область добавляется по тому же правилу, что в заголовке страницы
        ''' (CityRegionSuffix в Landing.aspx.vb): у самого областного центра её не пишем —
        ''' "Самара, Самарская область" выглядит как справка для иностранца. Район
        ''' спрашивается отдельным запросом (GetPartAreaNameForCity, у него свой кэш) и
        ''' ставится перед областью, как в почтовом адресе: от мелкого к крупному.
        ''' </summary>
        Private Shared Function CityFullName(point as GeoPoint) as string
            dim sb as new StringBuilder()

            sb.Append(point.CityName)

            Try
                dim area as string = HotelsDb.GetPartAreaNameForCity(point.CityId)

                if not string.IsNullOrEmpty(area) then
                    sb.Append(", ").Append(area)
                end if
            Catch ex as Exception
                ' Район — уточнение, а не условие: не спросился, обойдёмся без него.
            End Try

            if not string.IsNullOrEmpty(point.PartName) andalso
               point.PartOblCenterCityId > 0 andalso
               point.PartOblCenterCityId <> point.CityId then
                sb.Append(", ").Append(point.PartName)
            end if

            return sb.ToString()
        End Function

        ''' <summary>
        ''' Районы города из нашего же справочника, с адресами их страниц.
        '''
        ''' Зачем. «Предложи, где жить» без списка — это снова «вспомни»: модель назовёт
        ''' районы по памяти, половина окажется не теми или вовсе не районами. Со списком
        ''' она выбирает из того, что у нас есть, а названия потом становятся ссылками на
        ''' страницы этих районов — то есть человек из рассказа про город попадает прямо в
        ''' выдачу по выбранному району.
        '''
        ''' Слаг у каждого района спрашивается отдельно (GetDistrictCoordinatesWithCity, у
        ''' неё свой кэш): в списке районов для фильтра его нет, а без него ссылки не
        ''' собрать. Запросов ровно столько, сколько районов в списке, и только в момент
        ''' написания рассказа — то есть раз в три месяца на город.
        '''
        ''' Пустой словарь — у города нет районов или справочник не ответил: тогда в
        ''' задании про районы не будет ни слова.
        ''' </summary>
        Private Shared Function CityDistricts(point as GeoPoint) as Dictionary(Of String, String)
            dim result as new Dictionary(Of String, String)(StringComparer.OrdinalIgnoreCase)

            Try
                dim districts as List(Of HotelsDb.CityDistrict) = HotelsDb.GetDistrictsForCity(point.CityId)

                if districts is nothing then
                    return result
                end if

                dim basePath as string = "/" & HotelsFormat.UrlSlug(point.CityUrlSlug) & "/" &
                                         point.CityId.ToString(CultureInfo.InvariantCulture)

                For Each district as HotelsDb.CityDistrict in districts
                    if result.Count >= DistrictCount then
                        Exit For
                    end if

                    if string.IsNullOrEmpty(district.AreaName) orelse district.AreaId <= 0 then
                        Continue For
                    end if

                    if result.ContainsKey(district.AreaName) then
                        Continue For
                    end if

                    dim slug as string = ""

                    Try
                        dim info as GeoPoint = HotelsDb.GetDistrictCoordinatesWithCity(district.AreaId)

                        if info isnot nothing then
                            slug = info.DistrictUrlSlug
                        end if
                    Catch ex as Exception
                        ' Нет слага — нет ссылки; название в списке всё равно останется.
                    End Try

                    if string.IsNullOrEmpty(slug) then
                        result(district.AreaName) = ""
                    else
                        result(district.AreaName) = basePath & "/area/" & HotelsFormat.UrlSlug(slug) & "/" &
                                                    district.AreaId.ToString(CultureInfo.InvariantCulture)
                    end if
                Next
            Catch ex as Exception
                ' Районы — подспорье, а не условие.
            End Try

            return result
        End Function

        ''' <summary>
        ''' Ответ модели в разметку страницы.
        '''
        ''' Сначала экранируется ВСЁ — потом из экранированного собираются свои теги. Иначе
        ''' ответ модели был бы разметкой страницы: она умеет писать и теги, и адреса, а
        ''' текст приходит с чужой стороны.
        '''
        ''' Разбирается ровно то, чем модель пользуется в таком задании: заголовки решёткой,
        ''' списки через дефис или цифру, жирный текст звёздочками, пустая строка как
        ''' граница абзаца. Остальное остаётся текстом.
        ''' </summary>
        Private Shared Function Render(answer as string) as string
            dim lines as string() = answer.Replace(vbCrLf, vbLf).Replace(vbCr, vbLf).Split(ChrW(10))
            dim sb as new StringBuilder()
            dim inList as boolean = False

            For Each raw as string in lines
                dim line as string = raw.Trim()

                if line.Length = 0 orelse IsThematicBreak(line) then
                    if inList then
                        sb.Append("</ul>")
                        inList = False
                    end if
                    Continue For
                end if

                dim text as string = HotelsFormat.H(line)
                text = Bold(text)

                ' Заголовок решётками.
                dim heads as integer = 0
                While heads < line.Length andalso line(heads) = "#"c
                    heads += 1
                End While

                if heads > 0 then
                    if inList then
                        sb.Append("</ul>")
                        inList = False
                    end if

                    sb.Append("<h3>").Append(Bold(HotelsFormat.H(line.Substring(heads).Trim()))).Append("</h3>")
                    Continue For
                end if

                ' Пункт списка: дефис, звёздочка или "1." в начале строки.
                dim bullet as string = ListItemText(line)

                if bullet isnot nothing then
                    if not inList then
                        sb.Append("<ul>")
                        inList = True
                    end if

                    sb.Append("<li>").Append(Bold(HotelsFormat.H(bullet))).Append("</li>")
                    Continue For
                end if

                if inList then
                    sb.Append("</ul>")
                    inList = False
                end if

                sb.Append("<p>").Append(text).Append("</p>")
            Next

            if inList then
                sb.Append("</ul>")
            end if

            return sb.ToString()
        End Function

        ''' <summary>
        ''' Строка-разделитель markdown: "---", "***", "___" и любые их длины, хоть с
        ''' пробелами между знаками.
        '''
        ''' Нужна затем, что разметку мы собираем сами и из шести тегов (h2, h3, p, ul, li,
        ''' b). Горизонтальной черты среди них нет, и такая строка попадала на страницу
        ''' абзацем из дефисов — «---» прямо посреди текста. Владелец на это и указал.
        '''
        ''' Считается пустой строкой: модель ставит черту между разделами, и ровно это
        ''' пустая строка здесь и значит — закрыть список и начать новое.
        ''' </summary>
        Private Shared Function IsThematicBreak(line as string) as boolean
            if string.IsNullOrEmpty(line) then
                return False
            end if

            dim mark as char = line(0)

            if mark <> "-"c andalso mark <> "*"c andalso mark <> "_"c then
                return False
            end if

            dim marks as integer = 0

            For Each symbol as char in line
                if symbol = mark then
                    marks += 1
                elseif symbol <> " "c andalso symbol <> ChrW(9) then
                    return False
                end if
            Next

            return marks >= 3
        End Function

        ''' <summary>Текст пункта списка или Nothing, если строка пунктом не является.
        ''' Нумерованные пункты тоже собираются в ul: номер остаётся в самом тексте, и
        ''' второй нумерации поверх первой не возникает.</summary>
        Private Shared Function ListItemText(line as string) as string
            if line.StartsWith("- ") orelse line.StartsWith("* ") orelse line.StartsWith("• ") then
                return line.Substring(2).Trim()
            end if

            dim match as Match = Regex.Match(line, "^\d{1,2}[\.\)]\s+")

            if match.Success then
                return line.Trim()
            end if

            return Nothing
        End Function

        ''' <summary>Жирный текст звёздочками — уже в ЭКРАНИРОВАННОЙ строке, поэтому ничего
        ''' чужого в теги попасть не может.</summary>
        Private Shared Function Bold(escaped as string) as string
            return Regex.Replace(escaped, "\*\*(.+?)\*\*", "<b>$1</b>")
        End Function

        ''' <summary>
        ''' Прочитать рассказ из базы. Пустая строка — нет его там или он слишком старый.
        '''
        ''' База — второй ярус после памяти: память быстрее, но живёт до ближайшей
        ''' выкладки, а выкладки бывают каждый день. Ошибку чтения глотаем молча — не
        ''' прочитали, значит напишем заново; падать из-за недоданного права SELECT
        ''' рассказ не должен.
        ''' </summary>
        Private Shared Function StoredGuide(kind as string, placeId as integer) as string
            Try
                dim settings as ConnectionStringSettings =
                    ConfigurationManager.ConnectionStrings(HotelsDb.ConnectionStringName)

                if settings is nothing then
                    return ""
                end if

                Using connection as new SqlConnection(settings.ConnectionString)
                    Using command as new SqlCommand(
                        "SELECT TOP (1) guide_html FROM " & HotelsDb.PlaceGuidesTable &
                        " WHERE kind = @kind AND place_id = @placeId" &
                        " AND created_at >= DATEADD(DAY, -@days, SYSUTCDATETIME())",
                        connection)

                        command.Parameters.Add("@kind", SqlDbType.VarChar, 16).Value = kind
                        command.Parameters.Add("@placeId", SqlDbType.Int).Value = placeId
                        command.Parameters.Add("@days", SqlDbType.Int).Value = GuideRefreshDays

                        connection.Open()

                        dim value as object = command.ExecuteScalar()

                        if value is nothing orelse value is DBNull.Value then
                            return ""
                        end if

                        return Convert.ToString(value)
                    End Using
                End Using
            Catch ex as Exception
                return ""
            End Try
        End Function

        ''' <summary>
        ''' Положить рассказ в базу: сначала UPDATE, и только если он никого не задел —
        ''' INSERT.
        '''
        ''' Именно в таком порядке, а не наоборот: на одно место строка одна (уникальный
        ''' индекс, см. place_guides_table.sql), и слепой INSERT поверх существующей
        ''' упирался бы в него на каждом переписывании.
        '''
        ''' Ошибки глотаем молча и ничего о них человеку не говорим: рассказ он уже
        ''' увидел, а права на запись могли и не выдать — так было и с кликами, и с
        ''' заявками на письмо.
        ''' </summary>
        Private Shared Function StoreGuide(kind as string, placeId as integer, markup as string,
                                           placeName as string, cityName as string,
                                           hotelsCount as integer) as boolean
            Try
                dim settings as ConnectionStringSettings =
                    ConfigurationManager.ConnectionStrings(HotelsDb.ConnectionStringName)

                if settings is nothing then
                    return False
                end if

                Using connection as new SqlConnection(settings.ConnectionString)
                    connection.Open()

                    Using command as new SqlCommand(
                        "UPDATE " & HotelsDb.PlaceGuidesTable &
                        " SET guide_html = @html, created_at = SYSUTCDATETIME(), place_name = @place," &
                        " city_name = @city, hotels_count = @hotels, model_name = @model" &
                        " WHERE kind = @kind AND place_id = @placeId;" &
                        " IF @@ROWCOUNT = 0" &
                        " INSERT INTO " & HotelsDb.PlaceGuidesTable &
                        " (kind, place_id, guide_html, place_name, city_name, hotels_count, model_name)" &
                        " VALUES (@kind, @placeId, @html, @place, @city, @hotels, @model);",
                        connection)

                        command.Parameters.Add("@kind", SqlDbType.VarChar, 16).Value = kind
                        command.Parameters.Add("@placeId", SqlDbType.Int).Value = placeId
                        command.Parameters.Add("@html", SqlDbType.NVarChar, -1).Value = markup
                        command.Parameters.Add("@place", SqlDbType.NVarChar, 200).Value =
                            If(string.IsNullOrEmpty(placeName), CType(DBNull.Value, object), Cut(placeName, 200))
                        command.Parameters.Add("@city", SqlDbType.NVarChar, 200).Value =
                            If(string.IsNullOrEmpty(cityName), CType(DBNull.Value, object), Cut(cityName, 200))
                        command.Parameters.Add("@hotels", SqlDbType.Int).Value = hotelsCount
                        command.Parameters.Add("@model", SqlDbType.NVarChar, 64).Value =
                            Cut(CloudChatAgent.ModelName(), 64)

                        command.ExecuteNonQuery()
                    End Using
                End Using

                return True
            Catch ex as Exception
                ' Молча: см. пояснение выше.
            End Try

            return False
        End Function

        ''' <summary>Обрезка по длине колонки: длинное значение иначе валит всю запись, а
        ''' рассказ важнее лишних символов в названии.</summary>
        Private Shared Function Cut(value as string, maxLength as integer) as string
            if string.IsNullOrEmpty(value) then
                return ""
            end if

            dim trimmed as string = value.Trim()

            if trimmed.Length <= maxLength then
                return trimmed
            end if

            return trimmed.Substring(0, maxLength)
        End Function

        ''' <summary>
        ''' Можно ли заказать модели ещё один рассказ — потолок на сутки.
        '''
        ''' Счётчики лежат в кэше массивом из одного числа и меняются через Interlocked:
        ''' то же устройство, что у ограничителей в Global.asax, включая причину — класть
        ''' значение обратно через Cache(key) = ... значило бы положить запись заново, уже
        ''' без срока жизни, и окно перестало бы кончаться.
        ''' </summary>
        Private Shared Function AllowNewGuide() as boolean
            dim today as string = DateTime.UtcNow.ToString("yyyyMMdd", CultureInfo.InvariantCulture)

            ' Потолок один — суточный на весь сайт. Часовой по адресу посетителя отсюда
            ' убран: см. GuidesPerDay.
            return Allow("streetguide_day|" & today, GuidesPerDay, DateTime.UtcNow.Date.AddDays(1))
        End Function

        ''' <summary>Общий счётчик: не больше limit за окно, кончающееся в expires.</summary>
        Private Shared Function Allow(key as string, limit as integer, expires as DateTime) as boolean
            dim counter as integer() = TryCast(HttpRuntime.Cache(key), integer())

            if counter is nothing then
                counter = New integer() {0}

                ' Add, а не Insert: одновременный запрос мог уже положить свой счётчик, и
                ' Insert затёр бы его нулём — потолок обходился бы распараллеливанием.
                dim existing as object = HttpRuntime.Cache.Add(key, counter, Nothing, expires,
                                                               Cache.NoSlidingExpiration,
                                                               CacheItemPriority.Normal, Nothing)

                if existing isnot nothing then
                    counter = TryCast(existing, integer())
                end if
            end if

            if counter is nothing then
                return True
            end if

            return System.Threading.Interlocked.Increment(counter(0)) <= limit
        End Function

    End Class

End Namespace
