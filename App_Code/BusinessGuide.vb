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
    ''' Гид по деловым площадкам города — где проходят промышленные и отраслевые выставки,
    ''' технологические форумы и крупные B2B-конференции. Текст пишет модель по заданию
    ''' владельца (Prompt ниже, слово в слово, как он его прислал; подставляется только
    ''' название города).
    '''
    ''' Устроено ровно как гид «Чем заняться в выходные» (WeekendGuide) — те же три яруса,
    ''' та же таблица, та же ручка с подгрузкой. Отличий два: своё задание модели и свой
    ''' разряд в таблице. Второй копии этих правил быть не должно, но и общего предка у них
    ''' нет намеренно: пока гидов два, развилка в общем коде стоила бы дороже, чем копия.
    '''
    ''' Город берётся ИЗ БАЗЫ по city_id, а не из адреса запроса: пустить в задание модели
    ''' строку из адреса значило бы отдать перо любому, кто этот адрес наберёт. То же
    ''' правило, что у StreetGuide.
    '''
    ''' Три яруса, и все три — про деньги: ответ модели стоит, а страница открывается
    ''' обходчикам тысячи раз.
    '''   1. Память приложения (CacheDays) — первый ярус, переживает всех посетителей до
    '''      ближайшей выкладки.
    '''   2. Таблица PlaceGuides (RefreshDays) — та же, в которой лежат рассказы об улицах
    '''      и станциях, с собственным разрядом kind = "business" и place_id = city_id.
    '''      Новых таблиц и колонок не понадобилось: строка там ровно того же вида —
    '''      разряд, номер места, разметка, название, модель, дата.
    '''   3. Суточного потолка на число новых статей нет — решение владельца: нет
    '''      сохранённого — всегда идём к модели. Осталась только защёлка от двойной
    '''      оплаты одного и того же текста (WritingLockMinutes).
    '''
    ''' Отдаётся это в двух режимах, и в этом вся соль устройства страницы:
    '''   * Stored — только готовое, без единого обращения к модели. Этим страница
    '''     отрисовывает текст СЕРВЕРОМ на втором и всех следующих заходах: статья уже
    '''     написана, и ждать её в браузере незачем — она едет в HTML сразу.
    '''   * Build — написать, если готового нет. Этим ходит ручка /businessguide.ashx,
    '''     которую страница зовёт ПЕРВЫЙ раз подгрузкой: ответ модели идёт секунды, и
    '''     держать на них саму страницу нельзя.
    ''' </summary>
    Public Class BusinessGuide

        ''' <summary>Разряд в таблице PlaceGuides. Восемь букв — в varchar(16) колонки kind
        ''' помещается с запасом, рядом с "street", "metro", "weekend" и остальными.</summary>
        Public Const Kind as string = "business"

        ''' <summary>Сколько суток держим готовую статью в памяти приложения.</summary>
        Private Const CacheDays as integer = 30

        ''' <summary>
        ''' Сколько суток статья из базы считается годной. Меньше, чем у гида на выходные
        ''' (там 180): тот стареет медленно, а здесь половина текста — про конкретные
        ''' выставки конкретного года. Календарь мероприятий пересобирается каждый сезон,
        ''' и через квартал список прошедшего года читается как устаревший.
        ''' </summary>
        Private Const RefreshDays as integer = 90

        ''' <summary>
        ''' Сколько минут держится отметка «статью для этого города уже пишут».
        '''
        ''' Это НЕ потолок и не экономия: по решению владельца нет сохранённого — всегда
        ''' идём к модели. Отметка спасает только от двойной оплаты ОДНОГО и того же
        ''' текста: два одновременных запроса на один город (два посетителя, две вкладки,
        ''' повторный клик) иначе заказали бы модели две одинаковых статьи. Второй запрос
        ''' получает пусто и попросит снова на следующем заходе — к тому времени текст уже
        ''' будет в базе.
        '''
        ''' Три минуты — с запасом на самый долгий ответ модели; отметка снимается сразу
        ''' после ответа, так что срок важен только на случай упавшего запроса.
        ''' </summary>
        Private Const WritingLockMinutes as integer = 3

        ''' <summary>
        ''' Потолок длины ответа. Задание просит план на три дня с разбивкой по времени,
        ''' списком мест и практическими советами — это заметно длиннее рассказа об улице
        ''' (там 2500), и на тесном потолке текст обрывался бы на воскресенье.
        ''' </summary>
        Private Const GuideMaxTokens as integer = 6000

        ''' <summary>Работает ли это вообще: ключа площадки нет — нет и статей.</summary>
        Public Shared Function IsEnabled() as boolean
            return CloudChatAgent.IsEnabled()
        End Function

        ''' <summary>
        ''' Готовая статья или пустая строка — БЕЗ обращения к модели.
        '''
        ''' Этим пользуется сама страница при отрисовке: есть написанное — отдаём его
        ''' сервером сразу в HTML, нет — страница покажет заглушку и попросит ручку.
        ''' </summary>
        Public Shared Function Stored(cityId as integer) as string
            dim stage as string = ""

            ' Эту функцию зовёт сама страница при отрисовке, и упасть она не имеет права:
            ' не прочитали сохранённое — страница покажет заглушку и попросит текст у ручки,
            ' а не отдаст посетителю жёлтый экран.
            Try
                return StoredWithStep(cityId, stage)
            Catch ex as Exception
                return ""
            End Try
        End Function

        ''' <summary>
        ''' То же самое, но с названием шага — для ?debug=1. На локальной странице Казани
        ''' именно здесь вылетал NullReferenceException, и без шага было не понять, на чём:
        ''' память, база или запись в память.
        '''
        ''' Заодно каждый шаг сделан безопасным по отдельности: чтение памяти и запись в
        ''' неё — в своих Try, а результат чтения из базы проверяется через IsNullOrEmpty, а не
        ''' .Length: функция с Try/Catch внутри может вернуть Nothing, и .Length на нём — ровно
        ''' та ошибка, которую мы и ловили.
        ''' </summary>
        Private Shared Function StoredWithStep(cityId as integer, ByRef stage as string) as string
            stage = "bad_id"

            if cityId <= 0 then
                return ""
            end if

            ' Ключ собирается здесь же, а не вызовом CacheKey: именно на этом шаге на
            ' проверочной копии вылетал NullReferenceException, и вызов маленькой функции только
            ' мешает читать след: её встраивает JIT, и место падения смазывается.
            stage = "cache_key"

            dim cacheKey as string = "placeguide|business|" & cityId.ToString(CultureInfo.InvariantCulture)

            stage = "cache_read"

            dim cached as string = Nothing

            Try
                dim box as System.Web.Caching.Cache = HttpRuntime.Cache

                if box isnot nothing then
                    cached = TryCast(box(cacheKey), String)
                end if
            Catch ex as Exception
                cached = Nothing
            End Try

            if not string.IsNullOrEmpty(cached) then
                stage = "from_cache"
                return cached
            end if

            stage = "db_read"

            dim fromDb as string = StoredGuide(cityId)

            if string.IsNullOrEmpty(fromDb) then
                stage = "db_empty"
                return ""
            end if

            stage = "cache_write"

            Try
                Remember(cacheKey, fromDb)
            Catch ex as Exception
                ' Не запомнили — переживём: следующий запрос снова возьмёт статью из базы.
            End Try

            stage = "from_db"
            return fromDb
        End Function

        ''' <summary>
        ''' Готовая статья, а если её нет — написать, сохранить и отдать.
        '''
        ''' Пусто бывает по трём поводам, и для страницы они одинаковы: города с таким
        ''' номером нет, модель не ответила, упёрлись в суточный потолок. Во всех случаях
        ''' страница оставляет свою заглушку.
        ''' </summary>
        Public Shared Function Build(cityId as integer) as string
            dim status as string = ""

            return BuildWithStatus(cityId, status)
        End Function

        ''' <summary>
        ''' То же самое, но с кодом исхода — для отладки с /businessguide.ashx?debug=1.
        '''
        ''' Повод: снаружи пустой ответ (204) одинаков для всех причин, и по странице
        ''' не понять, что именно случилось: нет ключа, молчит модель или статью прямо
        ''' сейчас пишет соседний запрос. Коды нарочно короткие и ничего не рассказывают
        ''' постороннему: ни ключа, ни текста ошибки площадки в них нет.
        '''
        ''' Коды: ready (было готовое), written (написали сейчас), ai_off (нет ключа или
        ''' CloudChatEnabled=false), no_city (города нет в справочнике), busy (пишется сейчас),
        ''' model_empty (модель не ответила или запрос упал), render_empty (ответ был, но разметка
        ''' вышла пустой), bad_id (номер города не число больше нуля).
        ''' </summary>
        Public Shared Function BuildWithStatus(cityId as integer, ByRef status as string) as string
            dim storedNote as string = ""
            dim text as string = BuildCore(cityId, status, storedNote)

            if storedNote.Length > 0 then
                status = status & " [stored:" & storedNote & "]"
            end if

            return text
        End Function

        ''' <summary>Сама работа. storedNote — жалоба на чтение сохранённого, если оно
        ''' не удалось; на ход дела она не влияет — не прочитали, значит напишем заново.</summary>
        Private Shared Function BuildCore(cityId as integer, ByRef status as string,
                                          ByRef storedNote as string) as string
            status = "bad_id"

            if cityId <= 0 then
                return ""
            end if

            status = "ai_off"

            if not IsEnabled() then
                return ""
            end if

            ' Чтение сохранённого не должно срывать написание: не смогли взять готовое —
            ' значит пишем заново. Именно из-за этого страница Казани стояла пустой: ошибка
            ' на чтении кэша обрывала всю работу, и до модели дело не доходило вовсе.
            dim storedStage as string = ""
            dim ready as string = ""

            Try
                ready = StoredWithStep(cityId, storedStage)
            Catch ex as Exception
                storedNote = storedStage & " " & ex.GetType().Name & FailurePlace(ex)
                ready = ""
            End Try

            if not string.IsNullOrEmpty(ready) then
                status = "ready"
                return ready
            end if

            dim point as GeoPoint = Nothing

            Try
                point = HotelsDb.GetCityCenter(cityId)
            Catch ex as Exception
                return ""
            End Try

            status = "no_city"

            if point is nothing orelse string.IsNullOrEmpty(point.CityName) then
                return ""
            end if

            ' Статью для этого города пишут прямо сейчас — второй раз за то же самое не
            ' платим. Это не потолок: на следующем заходе текст уже будет в базе.
            status = "busy"

            if not BeginWriting(cityId) then
                return ""
            end if

            Try
                status = "model_empty"

                ' Гостиницы города — до обращения к модели: их названия уходят в задание,
                ' чтобы модель называла настоящие, а не выдуманные. Тот же список потом
                ' превращает названия в ссылки на партнёра.
                dim hotels as List(Of BigDataHotel) = NearbyHotels(point)

                ' Запрос к площадке — в своём Try, а не просто вызовом: чужой код может упасть
                ' на неожиданном ответе модели (так и случилось на казанской странице:
                ' NullReferenceException из глубины вызова). Для страницы это та же неудача,
                ' что и молчание модели, но в коде исхода видно, что именно произошло.
                dim answer as string = ""

                Try
                    answer = CloudChatAgent.AskOnce(Prompt(point.CityName, HotelsListText(hotels)), GuideMaxTokens)
                Catch ex as Exception
                    status = "model_error: " & ex.GetType().Name & FailurePlace(ex)
                    return ""
                End Try

                if string.IsNullOrEmpty(answer) then
                    return ""
                end if

                status = "render_empty"

                dim markup as string = ""

                Try
                    ' Названия гостиниц — ссылками на партнёра. Подстановка та же самая, что
                    ' у рассказа об улице (StreetGuide.LinkHotels), и намеренно она же, а не
                    ' вторая копия: разбор готовой разметки на теги и текст — место, где
                    ' легко ошибиться один раз и ошибаться потом везде.
                    '
                    ' Второй аргумент места здесь пустой: у рассказа об улице им отсекается
                    ' гостиница, названная как сама улица, а у города такой улицы нет —
                    ' совпадение с названием города отсекается и так, первым аргументом.
                    markup = StreetGuide.LinkHotels(Render(answer), hotels, point.CityName, "")

                    ' Названия площадок — ссылками на их собственные страницы сайта: там у
                    ' каждой своя карта и гостиницы вокруг. Ставится ПОСЛЕ гостиниц: там,
                    ' где площадка названа так же, как гостиница, полезнее ссылка на бронь.
                    markup = StreetGuide.LinkPlaces(markup, VenueLinks(point, CityVenues(cityId)), point.CityName)
                Catch ex as Exception
                    status = "render_error: " & ex.GetType().Name & FailurePlace(ex)
                    return ""
                End Try

                if markup.Length = 0 then
                    return ""
                end if

                ' Сразу после записи в базу — просьба к Яндексу зайти за новым текстом
                ' (IndexNow). Именно после записи, а не после показа: пока строка не легла
                ' в базу, статья живёт только в памяти этого приложения и до робота может
                ' не дожить. Ошибку отправки IndexNow глотает сам, в фоне.
                dim storeNote as string = ""

                if StoreGuide(cityId, markup, point.CityName, storeNote) then
                    IndexNow.Ping(PagePath(cityId, point))
                    status = "written"
                else
                    ' Статью отдаём всё равно, но исход теперь другой и его видно:
                    ' написали, а в базу не положили. Без этого карта сайта оставалась
                    ' пустой, а причина нигде не всплывала.
                    status = "written_nodb" & If(storeNote.Length > 0, ": " & storeNote, "")
                end if

                Remember(CacheKey(cityId), markup)

                return markup
            Finally
                ' Снимаем отметку в любом случае: модель не ответила — следующий посетитель
                ' должен попробовать снова, а не ждать три минуты впустую.
                EndWriting(cityId)
            End Try
        End Function

        ''' <summary>
        ''' Задание модели. Первая часть — дословно то, что прислал владелец; подставляется
        ''' только название города, и только из справочника.
        '''
        ''' Вторая часть — наша, про форму ответа: модель пишет текст, который ляжет на
        ''' страницу как разметка, и ей надо знать, чем мы эту разметку собираем (Render
        ''' понимает заголовки решётками, списки и **жирный**, и больше ничего). Запрет на
        ''' выдуманные цены и часы работы там же и по той же причине, по какой его нет в
        ''' самом тексте страницы: цены меняются чаще, чем переписывается статья.
        ''' </summary>
        Private Shared Function Prompt(cityName as string, hotelsList as string) as string
            dim sb as new StringBuilder()

            sb.AppendLine("Найди и составь список основных площадок в городе " & cityName & ", где регулярно проходят промышленные и отраслевые выставки, технологические форумы и крупные B2B-конференции.")
            sb.AppendLine()
            sb.AppendLine("Для каждой площадки укажи:")
            sb.AppendLine("1. Точное название и адрес.")
            sb.AppendLine("2. Тип и масштаб площадки (специализированный экспоцентр, технопарк, спортивная арена, конгресс-холл или бизнес-пространство).")
            sb.AppendLine("3. Примеры конкретных выставок или форумов, которые там проводились на следующий год и будут проводиться в текущем и следующем.")
            sb.AppendLine("4. Гостиницы рядом.")
            sb.AppendLine("Исключи из списка обычные художественные галереи, музеи и развлекательные фестивали — интересуют только деловые, производственные и технологические события.")
            sb.AppendLine()

            ' Список гостиниц — из нашей базы, и выбирать модель должна только из него.
            ' Это не прихоть: ссылки на партнёра ставятся потом по совпадению названия
            ' (StreetGuide.LinkHotels), и выдуманное моделью название ссылкой не станет
            ' никогда. Заодно это и честнее: названия настоящие, а не придуманные.
            if not string.IsNullOrEmpty(hotelsList) then
                sb.AppendLine("Гостиницы рядом с площадкой выбирай ТОЛЬКО из этого списка, названия переписывай точно как здесь:")
                sb.Append(hotelsList)
                sb.AppendLine("Если для какой-то площадки подходящей гостиницы в списке нет — просто не пиши про неё пункт о гостиницах. Своих названий не придумывай.")
                sb.AppendLine()
            end if

            sb.AppendLine("Оформление ответа:")
            sb.AppendLine("- только текст с разметкой markdown: ## для названия площадки, ### для подзаголовка внутри неё, списки через дефис, **жирным** названия и адреса;")
            sb.AppendLine("- без HTML, без таблиц и без горизонтальных линий (--- между разделами не ставь);")
            sb.AppendLine("- не указывай адреса сайтов, домены и ссылки — ни строкой «Официальный сайт», ни внутри предложения, никак;")
            sb.AppendLine("- не указывай цены участия и телефоны: они меняются, а страница живёт долго;")
            sb.AppendLine("- если в чём-то не уверен — про площадку, адрес или дату — лучше не пиши этого вовсе, чем напиши наугад;")
            sb.AppendLine("- не начинай ответ вступлением вроде «конечно» — сразу с первого заголовка.")

            return sb.ToString()
        End Function

        ''' <summary>Сколько площадок города берём. Больше в городе их и не бывает: даже у
        ''' Москвы в справочнике их десятки, а не сотни.</summary>
        Private Const VenueCount as integer = 60

        ''' <summary>
        ''' Экспоцентры города из НАШЕГО справочника (таблица expocenter) — название, слаг,
        ''' номер и координаты.
        '''
        ''' Это единственные деловые площадки, о которых у сайта есть твёрдые данные:
        ''' настоящее название, своя страница и настоящие координаты. Текст гида пишет
        ''' модель, и проверить по нему ни адрес, ни координаты нечем, — поэтому и карта, и
        ''' разметка для машин строятся по справочнику, а не по тексту.
        '''
        ''' Пусто — не беда: у города может не быть ни одного экспоцентра в справочнике.
        ''' Тогда текст останется без ссылок на площадки, а карта на странице — без их меток.
        ''' </summary>
        Public Shared Function CityVenues(cityId as integer) as List(Of HotelsDb.ExpoCenterListItem)
            Try
                if cityId <= 0 then
                    return New List(Of HotelsDb.ExpoCenterListItem)()
                end if

                dim found as HotelsDb.ExpoCentersPageResult =
                    HotelsDb.GetExpoCentersForCity(cityId, Nothing, 1, VenueCount)

                if found isnot nothing andalso found.Items isnot nothing then
                    return found.Items
                end if
            Catch ex as Exception
                ' Справочник — подспорье, а не условие: не вышло, значит гид будет без
                ' ссылок на площадки, и это лучше, чем страница с ошибкой.
            End Try

            return New List(Of HotelsDb.ExpoCenterListItem)()
        End Function

        ''' <summary>
        ''' Словарь «название площадки — адрес её страницы» для подстановки ссылок.
        '''
        ''' Адрес тот же, что строит каталог экспоцентров (ExpoCenterHref в
        ''' ExpoCenters.aspx.vb): /{city2}/{city_id}/expo/{слаг}/{номер}. Ссылки внутренние —
        ''' у каждой площадки своя страница с картой и гостиницами вокруг, и это и есть
        ''' ответ на «покажи её на карте».
        ''' </summary>
        Private Shared Function VenueLinks(point as GeoPoint,
                                           venues as List(Of HotelsDb.ExpoCenterListItem)) as Dictionary(Of String, String)
            dim links as new Dictionary(Of String, String)(StringComparer.OrdinalIgnoreCase)

            if point is nothing orelse venues is nothing orelse venues.Count = 0 then
                return links
            end if

            dim cityPath as string = "/" & HotelsFormat.UrlSlug(point.CityUrlSlug) & "/" &
                                     point.CityId.ToString(CultureInfo.InvariantCulture) & "/expo/"

            For Each venue as HotelsDb.ExpoCenterListItem in venues
                if venue is nothing orelse string.IsNullOrEmpty(venue.ExpoCenterName) orelse
                   string.IsNullOrEmpty(venue.ExpoCenterSlug) orelse venue.ExpoCenterId <= 0 then
                    Continue For
                end if

                dim name as string = venue.ExpoCenterName.Trim()

                ' Совсем короткие названия ссылками не делаем: двух-трёх буквенное слово
                ' встретится в тексте где угодно, и ссылка встанет посреди чужого слова.
                if name.Length < 4 orelse links.ContainsKey(name) then
                    Continue For
                end if

                links(name) = cityPath & venue.ExpoCenterSlug & "/" &
                              venue.ExpoCenterId.ToString(CultureInfo.InvariantCulture)
            Next

            return links
        End Function

        ''' <summary>Сколько гостиниц города берём в задание модели. Больше десятка, как у
        ''' рассказа об улице: здесь площадки разбросаны по всему городу, и выбирать модели
        ''' приходится из города целиком.</summary>
        Private Const NearbyHotelCount as integer = 60

        ''' <summary>Радиус вокруг центра города, в километрах. Выставочные комплексы часто
        ''' стоят на окраине, поэтому шире, чем у рассказа об улице (там 2).</summary>
        Private Const NearbyRadiusKm as double = 15.0

        ''' <summary>
        ''' Гостиницы города — те же, что показывает его лендинг, и тем же запросом.
        '''
        ''' Нужны дважды: списком уходят в задание модели (HotelsListText), чтобы она
        ''' называла настоящие гостиницы, а не выдуманные, и этим же списком потом
        ''' подставляются ссылки на партнёра (StreetGuide.LinkHotels). Одно без другого не
        ''' работает: ссылка ставится по совпадению названия, а совпасть оно может только
        ''' если модель взяла название у нас.
        '''
        ''' Развилка по партнёру обязательна. У стран Островка своя процедура и свои
        ''' ссылки; позвать для Минска процедуру bigdata значило бы получить пустой список
        ''' и гид без единой ссылки. Так же развилкой устроен и сам лендинг
        ''' (RunLandingSearch в Landing.aspx.vb).
        '''
        ''' Пустой список — не беда: задание тогда идёт без перечня, а текст получится без
        ''' ссылок. Статья важнее ссылок в ней.
        ''' </summary>
        Private Shared Function NearbyHotels(point as GeoPoint) as List(Of BigDataHotel)
            Try
                if point is nothing orelse point.CityId <= 0 then
                    return New List(Of BigDataHotel)()
                end if

                dim found as LandingSearchResult = Nothing

                if HotelsDb.UsesOstrovokFeed(point.CountryId) then
                    found = HotelsDb.SearchOstrovokLandingHotelsPage(
                        point.Latitude, point.Longitude, NearbyRadiusKm, point.CountryId,
                        "", "", "", CType(Nothing, double?), CType(Nothing, double?),
                        "distance", 1, NearbyHotelCount)
                else
                    found = HotelsDb.SearchLandingHotelsPage(
                        point.Latitude, point.Longitude, NearbyRadiusKm, point.CityId,
                        "", "", "", CType(Nothing, double?), CType(Nothing, double?),
                        CType(Nothing, double?), CType(Nothing, integer?),
                        "distance", 1, NearbyHotelCount)
                end if

                if found isnot nothing andalso found.PageItems isnot nothing then
                    return found.PageItems
                end if
            Catch ex as Exception
                ' Список — подспорье, а не условие: не вышло, значит гид будет без ссылок на
                ' гостиницы, и это лучше, чем страница с ошибкой.
            End Try

            return New List(Of BigDataHotel)()
        End Function

        ''' <summary>
        ''' Тот же список строками для задания модели: название, звёзды и тип — всё, по чему
        ''' она сможет выбрать подходящую под площадку.
        '''
        ''' Названия идут как есть, из базы: именно по ним потом ставятся ссылки, и любая
        ''' наша правка названия здесь означала бы ссылку, которая не прицепится.
        ''' </summary>
        Private Shared Function HotelsListText(hotels as List(Of BigDataHotel)) as string
            if hotels is nothing orelse hotels.Count = 0 then
                return ""
            end if

            dim sb as new StringBuilder()
            dim seen as new HashSet(Of String)(StringComparer.OrdinalIgnoreCase)

            For Each hotel as BigDataHotel in hotels
                if string.IsNullOrEmpty(hotel.Name) orelse not seen.Add(hotel.Name.Trim()) then
                    Continue For
                end if

                sb.Append("- ").Append(hotel.Name.Trim())

                dim parts as new List(Of String)

                if hotel.Stars > 0 then
                    parts.Add(hotel.Stars.ToString(CultureInfo.InvariantCulture) & " звезды")
                end if

                if not string.IsNullOrEmpty(hotel.TypeHotel) then
                    parts.Add(hotel.TypeHotel)
                end if

                if parts.Count > 0 then
                    sb.Append(" (").Append(string.Join(", ", parts)).Append(")")
                end if

                sb.AppendLine()
            Next

            return sb.ToString()
        End Function

        ''' <summary>
        ''' Адрес сайта в тексте: president-hotel.by, https://www.belexpo.by/calendar,
        ''' expoforum.ru/events. Зоны перечислены явно, а не «точка и буквы»: иначе под
        ''' правило попали бы «т.д.», «кв. м» и сокращения в адресах.
        ''' </summary>
        Private Shared ReadOnly SiteAddress as new Regex(
            "(?:https?://)?(?:www\.)?[a-z0-9][a-z0-9-]*(?:\.[a-z0-9-]+)*\.(?:ru|by|kz|ua|su|com|net|org|info|uz|am|ge|md|kg|tj|az|рф)(?:/[^\s,;)\]]*)?",
            RegexOptions.IgnoreCase or RegexOptions.Compiled)

        ''' <summary>Тот же адрес, но в скобках: «Президент-Отель (president-hotel.by) — …».</summary>
        Private Shared ReadOnly SiteAddressInBrackets as new Regex(
            "\s*[\(\[]\s*(?:https?://)?(?:www\.)?[a-z0-9][a-z0-9-]*(?:\.[a-z0-9-]+)*\.(?:ru|by|kz|ua|su|com|net|org|info|uz|am|ge|md|kg|tj|az|рф)(?:/[^\s,;)\]]*)?\s*[\)\]]",
            RegexOptions.IgnoreCase or RegexOptions.Compiled)

        ''' <summary>
        ''' Выкинуть из строки адреса сайтов — так просил владелец: «не надо в выдачу пихать
        ''' типа Официальный сайт president-hotel.by».
        '''
        ''' Запрет стоит и в задании модели, но одного задания мало: отрицательные указания
        ''' модель выполняет не всегда, а страница живёт долго. Это второй рубеж, уже на
        ''' нашей стороне.
        '''
        ''' Правило простое и предсказуемое, в два шага:
        '''   1. Адрес в скобках — убираем вместе со скобками, строка остаётся. Так уцелеет
        '''      «**Президент-Отель** (president-hotel.by) — конгресс-холл на 1000 мест»:
        '''      в ней кроме адреса есть что читать.
        '''   2. Адрес остался где-то ещё — выбрасываем строку целиком. Вырезать его из
        '''      середины предложения нельзя: от «Регистрация на tibo.by, вход свободный»
        '''      осталось бы «Регистрация на, вход свободный». А строки вида «Официальный
        '''      сайт: president-hotel.by» без адреса не значат ничего.
        '''
        ''' Пустая строка на выходе значит «этой строки больше нет»; Render отличает её от
        ''' настоящей пустой строки и не закрывает из-за неё список (иначе один выброшенный
        ''' пункт разорвал бы список надвое).
        ''' </summary>
        Private Shared Function WithoutSiteAddresses(line as string) as string
            if string.IsNullOrEmpty(line) orelse line.IndexOf("."c) < 0 then
                return line
            end if

            dim cleaned as string = SiteAddressInBrackets.Replace(line, "")

            if SiteAddress.IsMatch(cleaned) then
                return ""
            end if

            return cleaned.Trim()
        End Function

        ''' <summary>
        ''' Ответ модели в разметку. Разбор тот же, что у рассказа об улице (StreetGuide),
        ''' и по той же причине: сначала всё ЭКРАНИРУЕТСЯ, и только потом в уже безопасную
        ''' строку добавляются наши теги. Что бы модель ни прислала, в разметку попадут
        ''' только h2, h3, p, ul, li и b.
        '''
        ''' Отличие одно: уровней заголовка два. У списка площадок есть сами площадки и
        ''' разделы внутри каждой (что за место, какие мероприятия, что рядом), и плоский
        ''' список h3 читался бы сплошняком.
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

                ' Адреса сайтов из текста убираем — см. WithoutSiteAddresses. Строка могла
                ' от этого исчезнуть целиком; тогда просто идём дальше, НЕ закрывая список:
                ' выброшенный пункт посреди перечня иначе разорвал бы его надвое.
                line = WithoutSiteAddresses(line)

                if line.Length = 0 then
                    Continue For
                end if

                dim heads as integer = 0
                While heads < line.Length andalso line(heads) = "#"c
                    heads += 1
                End While

                if heads > 0 then
                    if inList then
                        sb.Append("</ul>")
                        inList = False
                    end if

                    ' Одна и две решётки — название площадки (h2), три и больше —
                    ' подзаголовок внутри неё (h3). Выше h2 не поднимаемся: h1 на странице
                    ' свой.
                    dim tag as string = If(heads <= 2, "h2", "h3")

                    sb.Append("<").Append(tag).Append(">") _
                      .Append(Bold(HotelsFormat.H(line.Substring(heads).Trim()))) _
                      .Append("</").Append(tag).Append(">")
                    Continue For
                end if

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

                sb.Append("<p>").Append(Bold(HotelsFormat.H(line))).Append("</p>")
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
        ''' Нумерованный пункт остаётся с номером внутри текста — второй нумерации поверх
        ''' первой не возникает.</summary>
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

        ''' <summary>Ключ памяти. Разряд в нём обязателен: номера городов и улиц живут в
        ''' разных справочниках и спокойно совпадают.</summary>
        Private Shared Function CacheKey(cityId as integer) as string
            return "placeguide|" & Kind & "|" & cityId.ToString(CultureInfo.InvariantCulture)
        End Function

        Private Shared Sub Remember(cacheKey as string, markup as string)
            HttpRuntime.Cache.Insert(cacheKey, markup, Nothing,
                                     DateTime.UtcNow.AddDays(CacheDays),
                                     Cache.NoSlidingExpiration)
        End Sub

        ''' <summary>
        ''' Есть ли у города готовая статья — коротким вопросом, без чтения самого текста.
        '''
        ''' Нужна тому, кто ставит ссылку на эту страницу: пока статьи нет, ссылке положены
        ''' rel="nofollow noindex" — так это сделано у гида выходных (WeekendInviteHtml в
        ''' Landing.aspx.vb). Звать для этого Stored нельзя: он тянет из базы всю разметку,
        ''' несколько килобайт, и всё ради вопроса «да или нет».
        '''
        ''' Три яруса, как у самой статьи, и все дешёвые:
        '''   1. Готовый текст уже лежит в памяти — значит статья есть, и в базу не идём.
        '''   2. Ответ на этот самый вопрос лежит в памяти — отдаём его.
        '''   3. Короткий SELECT TOP 1: ровно по уникальному индексу kind + place_id, без
        '''      чтения guide_html. С той же проверкой свежести, что у Stored, — иначе
        '''      ссылка звалась бы «без nofollow» на статью, которую страница всё равно
        '''      перепишет заново.
        '''
        ''' Ответ кладётся в память на час. Час — компромисс в одну сторону: «нет» может
        ''' устареть в любую минуту (кто-то открыл страницу, и её написали), и всё это время
        ''' ссылка будет с nofollow. Ошибиться в эту сторону безопасно, в обратную — нет.
        '''
        ''' Беда с базой — False: не подтвердили, что статья есть, значит и ручаться за
        ''' страницу ссылкой не будем.
        ''' </summary>
        Public Shared Function HasStored(cityId as integer) as boolean
            if cityId <= 0 then
                return False
            end if

            Try
                dim box as System.Web.Caching.Cache = HttpRuntime.Cache

                if box isnot nothing then
                    if TryCast(box(CacheKey(cityId)), String) isnot nothing then
                        return True
                    end if

                    dim known as object = box(HasKey(cityId))

                    if known isnot nothing then
                        return CBool(known)
                    end if
                end if
            Catch ex as Exception
                ' Память не ответила — спросим базу.
            End Try

            dim exists as boolean = StoredExists(cityId)

            Try
                if HttpRuntime.Cache isnot nothing then
                    HttpRuntime.Cache.Insert(HasKey(cityId), exists, Nothing,
                                             DateTime.UtcNow.AddHours(1),
                                             Cache.NoSlidingExpiration)
                end if
            Catch ex as Exception
                ' Не запомнили — в следующий раз спросим базу снова.
            End Try

            return exists
        End Function

        ''' <summary>Ключ памяти для ответа «есть или нет» — отдельный от ключа самой
        ''' статьи: под тем лежит строка, под этим — да/нет.</summary>
        Private Shared Function HasKey(cityId as integer) as string
            return "placeguide|business|has|" & cityId.ToString(CultureInfo.InvariantCulture)
        End Function

        ''' <summary>Сам короткий вопрос к базе. Ошибку глотаем молча и отвечаем «нет», как
        ''' и чтение статьи рядом.</summary>
        Private Shared Function StoredExists(cityId as integer) as boolean
            Try
                dim settings as ConnectionStringSettings =
                    ConfigurationManager.ConnectionStrings(HotelsDb.ConnectionStringName)

                if settings is nothing then
                    return False
                end if

                Using connection as new SqlConnection(settings.ConnectionString)
                    Using command as new SqlCommand(
                        "SELECT TOP (1) 1 FROM " & HotelsDb.PlaceGuidesTable &
                        " WHERE kind = @kind AND place_id = @placeId" &
                        " AND created_at >= DATEADD(DAY, -@days, SYSUTCDATETIME())",
                        connection)

                        command.Parameters.Add("@kind", SqlDbType.VarChar, 16).Value = Kind
                        command.Parameters.Add("@placeId", SqlDbType.Int).Value = cityId
                        command.Parameters.Add("@days", SqlDbType.Int).Value = RefreshDays

                        connection.Open()

                        dim value as object = command.ExecuteScalar()

                        return value isnot nothing andalso value isnot DBNull.Value
                    End Using
                End Using
            Catch ex as Exception
                return False
            End Try
        End Function

        ''' <summary>
        ''' Прочитать статью из базы. Пустая строка — нет её там или она слишком старая.
        ''' Ошибку чтения глотаем молча: не прочитали — значит напишем заново, а падать
        ''' из-за недоданного права SELECT страница не должна.
        ''' </summary>
        Private Shared Function StoredGuide(cityId as integer) as string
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

                        command.Parameters.Add("@kind", SqlDbType.VarChar, 16).Value = Kind
                        command.Parameters.Add("@placeId", SqlDbType.Int).Value = cityId
                        command.Parameters.Add("@days", SqlDbType.Int).Value = RefreshDays

                        connection.Open()

                        dim value as object = command.ExecuteScalar()

                        if value is nothing orelse value is DBNull.Value then
                            return ""
                        end if

                        ' If(..., "") обязателен: Convert.ToString у некоторых значений отдаёт Nothing,
                        ' а эта функция обещала строку — и вызывающий сразу брал у неё .Length.
                        return If(Convert.ToString(value), "")
                    End Using
                End Using
            Catch ex as Exception
                return ""
            End Try

            ' Сюда попасть нельзя — все ветки выше возвращают. Но без этой строки функция
            ' формально умеет вернуть Nothing (значение String по умолчанию), и вызывающий
            ' код обязан был бы это учитывать.
            return ""
        End Function

        ''' <summary>
        ''' Путь страницы от корня сайта — тот самый, по которому её знает поисковик:
        ''' /{city2}/{city_id}/business. Собирается теми же кусками и тем же способом, что
        ''' CanonicalPath в Business.aspx.vb: иначе в IndexNow ушёл бы адрес, с которого
        ''' страница отвечает редиректом.
        '''
        ''' Пустая строка, если слага города нет: Ping пустой путь не отправляет.
        ''' </summary>
        Private Shared Function PagePath(cityId as integer, point as GeoPoint) as string
            if cityId <= 0 orelse point is nothing orelse string.IsNullOrEmpty(point.CityUrlSlug) then
                return ""
            end if

            return "/" & HotelsFormat.UrlSlug(point.CityUrlSlug) & "/" &
                   cityId.ToString(CultureInfo.InvariantCulture) & "/business"
        End Function

        ''' <summary>
        ''' Положить статью в базу: сначала UPDATE, и только если он никого не задел —
        ''' INSERT. Именно в таком порядке: на одно место строка одна (уникальный индекс по
        ''' kind + place_id), и слепой INSERT поверх существующей упирался бы в него при
        ''' каждом переписывании.
        '''
        ''' Колонки те же, что у рассказа об улице, — таблица одна на оба вида текста.
        ''' hotels_count = 0: гостиниц этой статье не показывали, она про город целиком.
        '''
        ''' Неудача записи не роняет страницу — статью посетитель уже увидел. Но и молча
        ''' она больше не проходит: причина уходит в note и дальше в код исхода (?debug=1).
        ''' Молчание как раз и стоило дорого — в таблице не оказалось ни одной строки
        ''' разряда business, и узнать об этом было неоткуда.
        '''
        ''' Чем это оказалось в тот раз: в базе не было места, и помог shrink. Снаружи
        ''' выглядело обманчиво — страница с готовой статьёй (она лежала в памяти
        ''' приложения) и пустая карта сайта. Читалось при этом всё как обычно, прав на
        ''' запись хватало, и ни одно из подозрений на разметку, разряд или колонки не
        ''' оправдалось. Если это повторится, смотреть надо сюда: исход written_nodb с
        ''' номером ошибки базы говорит прямо, что запись не прошла и почему.
        ''' </summary>
        Private Shared Function StoreGuide(cityId as integer, markup as string, cityName as string,
                                           ByRef note as string,
                                           Optional rollback as boolean = False,
                                           Optional verbose as boolean = False) as boolean
            note = ""

            Try
                dim settings as ConnectionStringSettings =
                    ConfigurationManager.ConnectionStrings(HotelsDb.ConnectionStringName)

                if settings is nothing then
                    note = "нет строки подключения"
                    return False
                end if

                Using connection as new SqlConnection(settings.ConnectionString)
                    connection.Open()

                    ' Своя сделка на оба действия. В обычной работе это просто
                    ' правильно: UPDATE и следующий за ним INSERT — одно изменение, и
                    ' разрывать его посередине нечему. А ещё она даёт пробную запись:
                    ' rollback = True прогоняет те же самые запросы и откатывает их, и
                    ' отказ базы виден без строки в таблице (см. DiagnoseStore).
                    Using tran as SqlTransaction = connection.BeginTransaction()
                        Using command as new SqlCommand(
                            "UPDATE " & HotelsDb.PlaceGuidesTable &
                            " SET guide_html = @html, created_at = SYSUTCDATETIME(), place_name = @place," &
                            " city_name = @city, hotels_count = 0, model_name = @model" &
                            " WHERE kind = @kind AND place_id = @placeId;" &
                            " IF @@ROWCOUNT = 0" &
                            " INSERT INTO " & HotelsDb.PlaceGuidesTable &
                            " (kind, place_id, guide_html, place_name, city_name, hotels_count, model_name)" &
                            " VALUES (@kind, @placeId, @html, @place, @city, 0, @model);",
                            connection, tran)

                            command.Parameters.Add("@kind", SqlDbType.VarChar, 16).Value = Kind
                            command.Parameters.Add("@placeId", SqlDbType.Int).Value = cityId
                            command.Parameters.Add("@html", SqlDbType.NVarChar, -1).Value = markup
                            command.Parameters.Add("@place", SqlDbType.NVarChar, 200).Value = Cut(cityName, 200)
                            command.Parameters.Add("@city", SqlDbType.NVarChar, 200).Value = Cut(cityName, 200)
                            command.Parameters.Add("@model", SqlDbType.NVarChar, 64).Value =
                                Cut(CloudChatAgent.ModelName(), 64)

                            command.ExecuteNonQuery()
                        End Using

                        if rollback then
                            tran.Rollback()
                        else
                            tran.Commit()
                        end if
                    End Using
                End Using

                return True
            Catch ex as Exception
                ' Статью посетитель уже увидел, и ронять страницу из-за неудачной записи
                ' по-прежнему нечего. Но молчать больше нельзя: именно молчание и привело к
                ' тому, что в таблице не оказалось ни одной строки разряда business, а узнать
                ' об этом было неоткуда. Жалоба уходит в note и дальше в код исхода.
                note = Trouble(ex)

                ' Полный текст отказа — только по явной просьбе (verbose), и просит его
                ' единственное место: владельческая проба DiagnoseStore. В обычный код
                ' исхода он не попадает — ?debug=1 виден любому, а в сообщениях SQL Server
                ' бывают имена сервера и базы.
                if verbose then
                    note = note & vbLf & "текст отказа: " & Convert.ToString(ex.Message)
                end if
            End Try

            return False
        End Function

        ''' <summary>
        ''' Короткая и безобидная запись о неудаче: класс ошибки, место и — у ошибок самой
        ''' базы — её номер.
        '''
        ''' Номер, а не текст сообщения: код исхода виден по ?debug=1 любому, а в тексте
        ''' ошибки SQL Server попадаются и имя сервера, и имя базы. Номер же говорит ровно
        ''' то, что нужно: 229 — не выдано право, 8152 — значение не влезло в колонку,
        ''' 207 — нет такой колонки, 547 — не прошло ограничение. Полный текст отдаёт
        ''' DiagnoseStore, и только владельцу.
        ''' </summary>
        Private Shared Function Trouble(ex as Exception) as string
            if ex is nothing then
                return ""
            end if

            dim number as string = ""
            dim failure as SqlException = TryCast(ex, SqlException)

            if failure isnot nothing then
                number = "#" & failure.Number.ToString(CultureInfo.InvariantCulture)
            end if

            return ex.GetType().Name & number & FailurePlace(ex)
        End Function

        ''' <summary>
        ''' Пробная запись статьи — для владельца, через /businessguide.ashx?debug=1&amp;store=1.
        '''
        ''' Прогоняет ровно те же запросы, что обычная запись (одна и та же StoreGuide), и
        ''' откатывает их. Строки в таблице после пробы не остаётся, а отказ базы виден
        ''' целиком, с текстом — поэтому только владельцу: в тексте ошибки SQL Server бывают
        ''' имена сервера и базы.
        '''
        ''' Текст берётся готовый, если он ещё лежит в памяти приложения: у пробы с чужой
        ''' длиной отказ «значение не влезло в колонку» мог бы и не повториться. Готового в
        ''' памяти нет — берём набивку сопоставимой длины и честно пишем, что это набивка.
        ''' </summary>
        Public Shared Function DiagnoseStore(cityId as integer) as string
            if cityId <= 0 then
                return "номер города не годится"
            end if

            dim markup as string = ""
            dim source as string = "готовый текст из памяти"

            Try
                dim box as System.Web.Caching.Cache = HttpRuntime.Cache

                if box isnot nothing then
                    markup = If(TryCast(box(CacheKey(cityId)), String), "")
                end if
            Catch ex as Exception
                markup = ""
            End Try

            if string.IsNullOrEmpty(markup) then
                markup = new String("я"c, 20000)
                source = "набивка (готового текста в памяти нет)"
            end if

            dim cityName as string = "проба записи"

            Try
                dim point as GeoPoint = HotelsDb.GetCityCenter(cityId)

                if point isnot nothing andalso not string.IsNullOrEmpty(point.CityName) then
                    cityName = point.CityName
                end if
            Catch ex as Exception
                ' Название для пробы не главное — колонка под него есть и допускает что угодно.
            End Try

            dim note as string = ""
            dim ok as boolean = StoreGuide(cityId, markup, cityName, note, True, True)

            dim report as string = "текст: " & source & ", длина " &
                                   markup.Length.ToString(CultureInfo.InvariantCulture) & vbLf &
                                   "модель: " & Cut(CloudChatAgent.ModelName(), 64) & vbLf

            report = report & Columns()

            if ok then
                return report & "запись прошла (откатили, строки в таблице не осталось)"
            end if

            return report & "запись не прошла: " & note
        End Function

        ''' <summary>
        ''' Как колонки таблицы описаны в самой базе — для той же владельческой пробы.
        '''
        ''' Нужно затем, что скрипт place_guides_table.sql описывает таблицу такой, какой её
        ''' создавали, а живая могла с тех пор разойтись со скриптом. Проверять стоит прежде
        ''' всего kind: разряды, что уже лежат в таблице, короткие (street, metro, beach,
        ''' city, area, hall, vok, bus, weekend), а business — восемь символов. Окажись
        ''' колонка короче заявленных varchar(16), запись падала бы с ошибкой 8152 ровно у
        ''' этого разряда и ни у кого больше.
        '''
        ''' max_length у nvarchar — в байтах, то есть вдвое больше числа символов; -1 значит
        ''' max. Так это и пишем, чтобы не путаться при чтении.
        ''' </summary>
        Private Shared Function Columns() as string
            dim answer as new StringBuilder()

            answer.Append("колонки таблицы:").Append(vbLf)

            Try
                dim settings as ConnectionStringSettings =
                    ConfigurationManager.ConnectionStrings(HotelsDb.ConnectionStringName)

                if settings is nothing then
                    return answer.Append("  строки подключения нет").Append(vbLf).ToString()
                end if

                dim sql as string =
                    "SELECT [c].[name] AS column_name, [t].[name] AS type_name," &
                    " [c].[max_length] AS max_length" &
                    " FROM [" & HotelsDb.StreetDatabaseName & "].[sys].[columns] AS [c]" &
                    " INNER JOIN [" & HotelsDb.StreetDatabaseName & "].[sys].[types] AS [t]" &
                    " ON [t].[user_type_id] = [c].[user_type_id]" &
                    " WHERE [c].[object_id] = OBJECT_ID(@table)" &
                    " ORDER BY [c].[column_id]"

                Using connection as new SqlConnection(settings.ConnectionString)
                    connection.Open()

                    Using command as new SqlCommand(sql, connection)
                        command.Parameters.Add("@table", SqlDbType.NVarChar, 256).Value =
                            HotelsDb.StreetDatabaseName & ".dbo.PlaceGuides"

                        Using reader as SqlDataReader = command.ExecuteReader()
                            dim seen as integer = 0

                            while reader.Read()
                                seen += 1

                                dim size as integer = Convert.ToInt32(reader("max_length"), CultureInfo.InvariantCulture)

                                answer.Append("  ").
                                       Append(Convert.ToString(reader("column_name"))).
                                       Append(" ").
                                       Append(Convert.ToString(reader("type_name"))).
                                       Append(" max_length=").
                                       Append(if(size = -1, "max", size.ToString(CultureInfo.InvariantCulture))).
                                       Append(vbLf)
                            end while

                            if seen = 0 then
                                answer.Append("  таблицу не видно (OBJECT_ID вернул NULL)").Append(vbLf)
                            end if
                        End Using
                    End Using
                End Using
            Catch ex as Exception
                answer.Append("  не прочитать: ").Append(ex.GetType().Name).Append(": ").
                       Append(Convert.ToString(ex.Message)).Append(vbLf)
            End Try

            return answer.ToString()
        End Function

        ''' <summary>Обрезка по длине колонки: длинное значение иначе валит всю запись, а
        ''' статья важнее лишних символов в названии.</summary>
        Private Shared Function Cut(value as string, maxLength as integer) as string
            if string.IsNullOrEmpty(value) then
                return ""
            end if

            if value.Length <= maxLength then
                return value
            end if

            return value.Substring(0, maxLength)
        End Function

        ''' <summary>
        ''' Занять город на время написания. True — заняли мы, можно идти к модели;
        ''' False — тут уже кто-то пишет.
        '''
        ''' Add, а не Insert: Insert затёр бы чужую отметку, и защёлка обходилась бы
        ''' распараллеливанием. Add возвращает старое значение, если ключ уже занят.
        ''' </summary>
        Private Shared Function BeginWriting(cityId as integer) as boolean
            dim key as string = WritingKey(cityId)

            dim existing as object = HttpRuntime.Cache.Add(key, "1", Nothing,
                                                           DateTime.UtcNow.AddMinutes(WritingLockMinutes),
                                                           Cache.NoSlidingExpiration,
                                                           CacheItemPriority.Normal, Nothing)

            return existing is nothing
        End Function

        ''' <summary>
        ''' Что отвечает площадка на наш запрос — для /businessguide.ashx?debug=1&amp;raw=1,
        ''' только с адресов владельца (проверку делает ручка).
        '''
        ''' Пустой ответ модели одинаков на всё: неверный ключ, незнакомая модель, лимит,
        ''' отказ по содержанию. Здесь видно, что именно прислала площадка.
        ''' </summary>
        Public Shared Function DiagnoseModel(cityId as integer) as string
            if cityId <= 0 then
                return "номер города не задан"
            end if

            dim point as GeoPoint = Nothing

            Try
                point = HotelsDb.GetCityCenter(cityId)
            Catch ex as Exception
                return "город не прочитан: " & ex.GetType().Name
            End Try

            if point is nothing orelse string.IsNullOrEmpty(point.CityName) then
                return "города нет в справочнике"
            end if

            Try
                return CloudChatAgent.AskOnceDetail(Prompt(point.CityName, HotelsListText(NearbyHotels(point))), GuideMaxTokens)
            Catch ex as Exception
                return "запрос упал: " & ex.GetType().Name & FailurePlace(ex)
            End Try
        End Function

        ''' <summary>
        ''' Где именно упало — класс и метод, без путей к файлам и без текста
        ''' ошибки площадки: код исхода виден снаружи по ?debug=1, и внутренностей
        ''' сервера в нём быть не должно. Пусто — рамка неизвестна.
        ''' </summary>
        Private Shared Function FailurePlace(ex as Exception) as string
            if ex is nothing orelse ex.TargetSite is nothing then
                return ""
            end if

            dim owner as string = ""

            if ex.TargetSite.DeclaringType isnot nothing then
                owner = ex.TargetSite.DeclaringType.Name & "."
            end if

            return " в " & owner & ex.TargetSite.Name
        End Function

        ''' <summary>Снять отметку «пишется».</summary>
        Private Shared Sub EndWriting(cityId as integer)
            Try
                HttpRuntime.Cache.Remove(WritingKey(cityId))
            Catch ex as Exception
                ' Отметка всё равно протухнет сама через WritingLockMinutes.
            End Try
        End Sub

        Private Shared Function WritingKey(cityId as integer) as string
            return "businessguide_writing|" & cityId.ToString(CultureInfo.InvariantCulture)
        End Function

    End Class

End Namespace
