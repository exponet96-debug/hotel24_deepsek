Imports System
Imports System.Collections
Imports System.Collections.Generic
Imports System.Configuration
Imports System.Globalization
Imports System.IO
Imports System.Linq
Imports System.Net
Imports System.Text
Imports System.Web
Imports System.Web.Script.Serialization

Namespace HotelsApp

    ''' <summary>Одна реплика переписки. Role — "user" или "assistant".</summary>
    Public Class CloudChatMessage
        Public Property Role As String = "user"
        Public Property Text As String = ""
    End Class

    ''' <summary>Ответ модели: текст реплики, найденные гостиницы либо причина отказа.</summary>
    Public Class CloudChatAnswer
        Public Property Reply As String = ""
        Public Property ErrorMessage As String = ""

        ''' <summary>
        ''' Гостиницы, которые вернул инструмент поиска. Карточки рисует браузер по этому
        ''' списку — в текст реплики они не входят, чтобы модель не переписывала названия и
        ''' цены своими словами.
        ''' </summary>
        Public Property Hotels As New List(Of YandexHotel)

        ''' <summary>
        ''' Выдача второго партнёра и имена обоих. Поиск идёт сначала Яндексом, потом
        ''' Островком (см. ChatHotelSearch.Find), и страница показывает две выдачи
        ''' вкладками. Пусто — второго партнёра не спрашивали или он ничего не дал.
        ''' </summary>
        Public Property HotelsAlt As New List(Of YandexHotel)
        Public Property Source As String = ""
        Public Property SourceAlt As String = ""

        Public Property CityName As String = ""
        Public Property PlaceName As String = ""
        Public Property PlaceKind As String = ""
        Public Property CheckIn As String = ""
        Public Property CheckOut As String = ""

        ''' <summary>Точка поиска — для карты под карточками.</summary>
        Public Property CenterLat As Double = 0
        Public Property CenterLng As Double = 0

        ''' <summary>
        ''' Рейсы, которые вернул поиск дороги (search_transport). Здесь они по той же
        ''' причине, что и гостиницы: страница показывает их сама, а модель только
        ''' рассказывает словами. Пустой список — про дорогу речи не было.
        ''' </summary>
        Public Property Transport As New List(Of RaspSegment)
        Public Property FromCity As String = ""
        Public Property ToCity As String = ""

        ''' <summary>День поездки в виде ГГГГ-ММ-ДД и адрес нашего полного расписания.</summary>
        Public Property TravelDate As String = ""
        Public Property TransportPage As String = ""

        ''' <summary>
        ''' Адрес почты, набранный САМИМ человеком в переписке, или "".
        '''
        ''' Берётся из сообщений, а не из ответа модели, и это не перестраховка: площадка
        ''' прячет личные данные, и адрес доезжает до модели заглушкой EMAIL_1 — её она нам
        ''' и возвращает. На живой проверке письмо из-за этого не ушло вовсе.
        ''' </summary>
        Public Property AskedEmail As String = ""

        ''' <summary>
        ''' Адрес написан в ПОСЛЕДНЕМ сообщении человека. Тогда письмо шлём и без просьбы
        ''' модели: человек назвал почту только что, и ждёт он именно письма.
        ''' </summary>
        Public Property AskedEmailFresh As Boolean = False
    End Class

    ''' <summary>
    ''' Чат с моделью Cloud.ru Foundation Models — страница /chat. Какая именно модель,
    ''' см. DefaultModel и настройку CloudRuModel.
    '''
    ''' Чем отличается от AssistantAgent, который уже есть в проекте. Тот — подборщик
    ''' гостиниц: он ходит в нашу базу инструментом search_hotels и ему запрещено называть
    ''' отели, которых в выдаче нет. Здесь ничего подобного: обычный разговор с моделью,
    ''' без инструментов и без доступа к базе. Поэтому отдельный класс, а не ветка внутри
    ''' того: у них разные задачи, разные API и разные ключи, а смешанный класс пришлось бы
    ''' распутывать при первой же правке любого из двух.
    '''
    ''' API совместим с OpenAI (как в примере владельца на python: base_url + /chat/completions,
    ''' ключ уходит заголовком Authorization: Bearer). Поэтому здесь обычный HttpWebRequest,
    ''' без всяких клиентских библиотек — ровно как в AssistantAgent.
    '''
    ''' КЛЮЧ ЖИВЁТ ТОЛЬКО НА СЕРВЕРЕ. В appSettings web.config, имя CloudRuApiKey; на боевом
    ''' сервере раздел зашифрован RSA. В браузер ключ не уходит ни при каких условиях — для
    ''' того тут и серверный обработчик, а не прямой вызов из JavaScript. Нет ключа — чат
    ''' выключен целиком: страница отвечает 404, обработчик — отказом.
    ''' </summary>
    Public Class CloudChatAgent

        ''' <summary>
        ''' Адрес и модель — из примера владельца. Меняются в appSettings без правки кода
        ''' (CloudRuApiUrl, CloudRuModel): модели у таких площадок переименовываются чаще,
        ''' чем выкладывается сайт.
        ''' </summary>
        Private Const DefaultApiUrl As String = "https://foundation-models.api.cloud.ru/v1/chat/completions"
        ''' <summary>
        ''' Модель по умолчанию. Решение владельца: до неё тут стояла
        ''' google/gemini-2.5-pro, а до той — ai-sage/GigaChat3.5-432B-A28B-Reasoning.
        '''
        ''' Остальные параметры запроса менять не пришлось: в присланном примере те же
        ''' 2500 токенов, temperature 0.5, top_p 0.95 и presence_penalty 0, что уже стоят
        ''' ниже, и тот же адрес — client с base_url ".../v1" дописывает к нему
        ''' /chat/completions, то есть ровно DefaultApiUrl.
        '''
        ''' Настройка CloudRuModel, если она задана в web.config, по-прежнему сильнее этой
        ''' строки: там зашифрованный раздел, и увидеть отсюда, что в нём лежит, нельзя.
        ''' Какая модель отвечает на самом деле, показывает /chat?debug=1.
        ''' </summary>
        Private Const DefaultModel As String = "google/gemini-3.1-flash-lite"

        ''' <summary>
        ''' Параметры запроса — те же числа, что в примере владельца: 2500 токенов,
        ''' temperature 0.5, top_p 0.95, presence_penalty 0.
        '''
        ''' Потолок в 2500 у модели с рассуждением тесноват: рассуждение считается в тот же
        ''' max_tokens, и длинный ответ может оборваться. Оставлено как в примере намеренно —
        ''' это осознанный выбор владельца, а не наш; поднять можно настройкой CloudRuMaxTokens.
        ''' </summary>
        Private Const DefaultMaxTokens As Integer = 2500
        Private Const DefaultTemperature As Double = 0.5
        Private Const DefaultTopP As Double = 0.95
        Private Const DefaultPresencePenalty As Double = 0

        ''' <summary>
        ''' Сколько ждём ответа. Минута: модель с рассуждением думает долго, а обрыв по
        ''' таймауту для посетителя неотличим от поломки.
        ''' </summary>
        Private Const RequestTimeoutMs As Integer = 120000

        ''' <summary>
        ''' Ключ API из web.config. "" — чата на сайте нет.
        '''
        ''' Управляющие символы срезаем: ключ, вставленный в конфиг с переносом строки, иначе
        ''' уронил бы заголовок запроса. На этом в проекте уже обжигались дважды — с токеном
        ''' Яндекса и с ключом Anthropic, поэтому строка здесь та же.
        ''' </summary>
        Public Shared Function ApiKey() as string
            dim raw as string = ConfigurationManager.AppSettings("CloudRuApiKey")

            if string.IsNullOrEmpty(raw) then
                return ""
            end if

            return New String(raw.Where(Function(c) Not Char.IsControl(c)).ToArray()).Trim()
        End Function

        ''' <summary>
        ''' Включён ли чат. Ключа нет — выключен. Отдельный выключатель CloudChatEnabled =
        ''' "false" гасит его, не трогая ключ: вынуть ключ из зашифрованного раздела дороже,
        ''' чем дописать одну настройку, а погасить может понадобиться срочно — например,
        ''' если счёт за месяц окажется больше ожидаемого.
        ''' </summary>
        Public Shared Function IsEnabled() as boolean
            if string.IsNullOrEmpty(ApiKey()) then
                return false
            end if

            dim flag as string = ConfigurationManager.AppSettings("CloudChatEnabled")

            if not string.IsNullOrEmpty(flag) andalso flag.Trim().ToLowerInvariant() = "false" then
                return false
            end if

            return true
        End Function

        ''' <summary>Длина ключа — для страницы отладки. Сам ключ не возвращается никогда.</summary>
        Public Shared Function ApiKeyLength() as integer
            return ApiKey().Length
        End Function

        Private Shared Function ApiUrl() as string
            dim value as string = ConfigurationManager.AppSettings("CloudRuApiUrl")

            if string.IsNullOrEmpty(value) then
                return DefaultApiUrl
            end if

            return value.Trim()
        End Function

        Public Shared Function ModelName() as string
            dim value as string = ConfigurationManager.AppSettings("CloudRuModel")

            if string.IsNullOrEmpty(value) then
                return DefaultModel
            end if

            return value.Trim()
        End Function

        Private Shared Function MaxTokens() as integer
            dim value as string = ConfigurationManager.AppSettings("CloudRuMaxTokens")
            dim parsed as integer

            if not string.IsNullOrEmpty(value) andalso Integer.TryParse(value.Trim(), parsed) andalso parsed > 0 then
                return parsed
            end if

            return DefaultMaxTokens
        End Function

        ''' <summary>
        ''' Сколько раз подряд модель может позвать инструмент за один ответ.
        '''
        ''' Больше двух. Два хватает на обычный случай: круг поиска и круг ответа. Но поиск
        ''' может честно не найти город — например, модель назвала городом район ("Адлер"
        ''' вместо "Сочи"), и это ровно то, что случилось на первой живой проверке. Третий
        ''' круг даёт ей возможность исправиться по тексту ошибки, а не отвечать человеку
        ''' "ничего не нашлось".
        '''
        ''' Четвёртый круг добавлен вместе со вторым инструментом: «собери поездку» — это
        ''' поиск дороги, потом поиск жилья, потом ответ, то есть ровно три круга, и
        ''' прежний потолок обрывал такой разговор на последнем шаге. Тратится он только
        ''' там, где модель действительно звала оба инструмента.
        '''
        ''' Без потолка зацикленный вызов стоил бы денег и держал запрос до таймаута.
        ''' </summary>
        Private Const MaxToolRounds As Integer = 4

        ''' <summary>
        ''' Описание инструмента поиска в формате OpenAI (tools/function). У Anthropic в
        ''' помощнике по подбору жилья формат другой (tools/input_schema), поэтому описание
        ''' своё, а не общее с AssistantAgent.
        '''
        ''' Поля названы так же, как их принимает ChatHotelSearch.Find — чтобы между моделью
        ''' и поиском не было ещё одного слоя перевода.
        '''
        ''' Сегодняшнее число стоит ПРЯМО В ОПИСАНИИ полей дат, хотя оно есть и в системной
        ''' подсказке. Это не дубль ради надёжности: на живой проверке модель на "отели в
        ''' Ташкенте на сегодня" прислала checkin=2025-02-20 — число из собственной памяти,
        ''' мимо подсказки. Описание поля она читает в тот момент, когда поле заполняет, и
        ''' число там видно именно тогда, когда оно нужно.
        ''' </summary>
        Private Shared Function SearchToolDefinition() as Dictionary(Of String, Object)
            ' Разделение города и места описано подробно не из любви к словам. На первой же
            ' живой проверке модель на вопрос "гостиницы в Адлере" прислала city="Адлер" —
            ' а Адлер это район Сочи, и в справочнике городов его может не быть вовсе.
            dim cityField as new Dictionary(Of String, Object)
            cityField("type") = "string"
            cityField("description") = "ГОРОД по-русски, в именительном падеже: Москва, Сочи, Казань. " &
                "Если человек назвал район, микрорайон, станцию метро или пляж — сюда всё равно идёт ГОРОД, " &
                "в котором это место находится (Адлер -> Сочи, Арбатская -> Москва), а само название в place."

            dim placeField as new Dictionary(Of String, Object)
            placeField("type") = "string"
            placeField("description") = "Район города, микрорайон, станция метро или пляж, если человек их назвал: " &
                "Адлер, Арбатская, Ривьера. Не называл — не передавай. " &
                "Сюда идёт только то, что названо СЕЙЧАС: место из прошлого вызова не повторяй, " &
                "а другой город — это city, а не place."

            ' Тип жилья. Значения нарочно русские и всего два: ими же называет их человек, и
            ' переводить их туда-обратно незачем. Перечень закрытый (enum) — модель иначе
            ' присылает что попало ("квартира", "hotel", "любой"), а поиск сравнивает строкой.
            dim accommItems as new List(Of Object)
            accommItems.Add("гостиница")
            accommItems.Add("апартаменты")

            dim accommField as new Dictionary(Of String, Object)
            accommField("type") = "string"
            accommField("enum") = accommItems
            accommField("description") = "Тип жилья, если человек его назвал: " & _
                "«гостиница» (отель, гостиница, хостел) или «апартаменты» (квартира, апартаменты). " & _
                "Не назвал — не передавай: по умолчанию ищутся гостиницы, " & _
                "а квартиры и апартаменты в ответ не идут."

            dim adultsField as new Dictionary(Of String, Object)
            adultsField("type") = "integer"
            adultsField("description") = "Сколько взрослых. Не называли — НЕ передавай: " & _
                "поиск посчитает на одного, а не придумывай число сам."

            dim priceMaxField as new Dictionary(Of String, Object)
            priceMaxField("type") = "number"
            priceMaxField("description") = "Потолок цены за ночь в рублях. " & _
                "В странах, где выдачу даёт Островок (Беларусь, Казахстан и другие бывшие " & _
                "союзные республики), цены приходят в местной валюте, и тогда потолок не " & _
                "применяется — об этом придёт оговорка в note."

            dim starsItem as new Dictionary(Of String, Object)
            starsItem("type") = "integer"

            dim starsField as new Dictionary(Of String, Object)
            starsField("type") = "array"
            starsField("items") = starsItem
            starsField("description") = "Нужные звёзды, например [4,5]. Не называли — не передавай."

            ' Даты. Просим ровно в виде ГГГГ-ММ-ДД: в этом виде их принимают оба
            ' партнёра, а сегодняшнее число модель знает — оно стоит и в подсказке, и ниже,
            ' в описании самих полей. Считать "с пятницы на выходные" в даты — её работа,
            ' не наша: разбирать русские описания дат своим кодом значило бы писать второй
            ' распознаватель речи.
            dim todayIso as string = DateTime.Today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
            dim tomorrowIso as string = DateTime.Today.AddDays(1).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)

            dim checkInField as new Dictionary(Of String, Object)
            checkInField("type") = "string"
            checkInField("description") = "Дата заезда в виде ГГГГ-ММ-ДД. " & _
                "СЕГОДНЯ " & todayIso & ", завтра " & tomorrowIso & " — считай от этого числа, " & _
                "а не от даты, которую помнишь: другой год здесь означает поиск в прошлом. " & _
                "Не назвали — не передавай, поиск возьмёт ближайшие даты."

            dim checkOutField as new Dictionary(Of String, Object)
            checkOutField("type") = "string"
            checkOutField("description") = "Дата выезда в виде ГГГГ-ММ-ДД, строго позже заезда. " & _
                "Назвали только заезд или число ночей — посчитай сам и передай выезд. " & _
                "«На сегодня» значит заезд " & todayIso & ", выезд " & tomorrowIso & "."

            ' Адрес почты. Поле у поиска, а не отдельный инструмент, нарочно: письмо шлётся
            ' по НАЙДЕННОМУ, а найденное живёт ровно один вызов — переписка уходит модели
            ' обычным текстом, без прошлых ответов инструмента (см. ChatSend.ReadHistory).
            ' Отдельный инструмент пришлось бы кормить вторым поиском, то есть лишним
            ' вызовом партнёра, и человек ждал бы дважды.
            dim emailField as new Dictionary(Of String, Object)
            emailField("type") = "string"
            emailField("description") = "Человек просит выслать найденное на почту — передай сюда адрес " & _
                "в том виде, в каком ты его видишь. Сам адрес сайт возьмёт из сообщения человека: " & _
                "до тебя личные данные доходят скрытыми (EMAIL_1 и подобное), и это нормально. " & _
                "Про почту речи не было — не передавай."

            dim properties as new Dictionary(Of String, Object)
            properties("city") = cityField
            properties("checkin") = checkInField
            properties("checkout") = checkOutField
            properties("place") = placeField
            properties("adults") = adultsField
            properties("accomm_type") = accommField
            properties("email") = emailField
            properties("price_max") = priceMaxField
            properties("stars") = starsField

            dim schema as new Dictionary(Of String, Object)
            schema("type") = "object"
            schema("properties") = properties
            schema("required") = New String() {"city"}

            dim fn as new Dictionary(Of String, Object)
            fn("name") = "search_hotels"
            ' Партнёр не назван: его выбирает страна города (Яндекс или Островок, см.
            ' ChatHotelSearch.Find). Прежний текст обещал Яндекс всегда, и модель повторяла
            ' это человеку даже для Минска, выдачу по которому даёт Островок. Кто дал выдачу
            ' на самом деле, приезжает в ответе инструмента полем source.
            fn("description") = "Поиск гостиниц по живой выдаче партнёра на названные даты, " &
                "а если дат не назвали — на ближайшие. " &
                "Возвращает до " & ChatHotelSearch.HotelsPerAnswer & " вариантов с ценой за ночь и фотографиями."
            fn("parameters") = schema

            dim tool as new Dictionary(Of String, Object)
            tool("type") = "function"
            tool("function") = fn

            return tool
        End Function

        ''' <summary>
        ''' Описание инструмента поиска дороги — поездов, самолётов, автобусов между
        ''' городами (ChatTransportSearch, под ним Яндекс.Расписания).
        '''
        ''' Он нужен затем, что человек, собирающийся в поездку, спрашивает не только «где
        ''' жить», но и «как доехать», а до сих пор помощник на второй вопрос отвечал
        ''' общими знаниями — то есть выдумывал номера поездов и время. Теперь у него есть,
        ''' откуда взять настоящие.
        '''
        ''' Сегодняшнее число стоит прямо в описании поля даты — по той же причине, что и
        ''' у дат заезда: описание поля модель читает тогда, когда поле заполняет.
        ''' </summary>
        Private Shared Function TransportToolDefinition() as Dictionary(Of String, Object)
            dim todayIso as string = DateTime.Today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
            dim tomorrowIso as string = DateTime.Today.AddDays(1).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)

            dim fromField as new Dictionary(Of String, Object)
            fromField("type") = "string"
            fromField("description") = "Город отправления по-русски, в именительном падеже: Москва, Сочи. " &
                "Станцию или аэропорт сюда не передавай — только город."

            dim toField as new Dictionary(Of String, Object)
            toField("type") = "string"
            toField("description") = "Город прибытия по-русски, в именительном падеже."

            dim dateField as new Dictionary(Of String, Object)
            dateField("type") = "string"
            dateField("description") = "День поездки в виде ГГГГ-ММ-ДД. " &
                "СЕГОДНЯ " & todayIso & ", завтра " & tomorrowIso & " — считай от этого числа. " &
                "Не назвали — не передавай, поиск возьмёт сегодняшний день."

            dim transportItems as new List(Of Object)
            transportItems.Add("train")
            transportItems.Add("plane")
            transportItems.Add("bus")
            transportItems.Add("suburban")

            dim transportField as new Dictionary(Of String, Object)
            transportField("type") = "string"
            transportField("enum") = transportItems
            transportField("description") = "Вид транспорта, если человек его назвал: train (поезд), " &
                "plane (самолёт), bus (автобус), suburban (электричка). " &
                "Не назвал — НЕ передавай: тогда покажутся все виды сразу, и это обычно то, что нужно."

            dim properties as new Dictionary(Of String, Object)
            properties("from_city") = fromField
            properties("to_city") = toField
            properties("date") = dateField
            properties("transport") = transportField

            dim schema as new Dictionary(Of String, Object)
            schema("type") = "object"
            schema("properties") = properties
            schema("required") = New String() {"from_city", "to_city"}

            dim fn as new Dictionary(Of String, Object)
            fn("name") = "search_transport"
            fn("description") = "Как доехать из города в город: поезда, самолёты, автобусы и электрички " &
                "на выбранный день, по расписанию Яндекса. Возвращает до " &
                ChatTransportSearch.RoutesPerAnswer & " рейсов со временем отправления и прибытия, " &
                "временем в пути и ценой билета, если перевозчик её прислал."
            fn("parameters") = schema

            dim tool as new Dictionary(Of String, Object)
            tool("type") = "function"
            tool("function") = fn

            return tool
        End Function

        ''' <summary>
        ''' Системная подсказка. Пустая строка — не отправляем её вовсе.
        '''
        ''' Задаётся настройкой CloudChatSystemPrompt, а не зашита в код: это текст, который
        ''' владелец будет править чаще всего, а каждая правка через выкладку сайта — лишний
        ''' круг. По умолчанию пусто: чат общий, и подсказка про гостиницы сузила бы его без
        ''' спроса.
        ''' </summary>
        Private Shared Function SystemPrompt() as string
            dim value as string = ConfigurationManager.AppSettings("CloudChatSystemPrompt")
            dim own as string = if(string.IsNullOrEmpty(value), "", value.Trim())

            dim hotelsReady as boolean = ChatHotelSearch.IsEnabled()
            dim transportReady as boolean = ChatTransportSearch.IsEnabled()

            ' Правила нужны ровно для инструментов, которые сегодня включены: подсказка про
            ' поиск дороги у сайта без ключа расписаний заставила бы модель обещать то,
            ' чего она сделать не может.
            if not hotelsReady andalso not transportReady then
                return own
            end if

            ' Правила про инструмент — не для красоты: модель, оставленную без них, тянет
            ' отвечать "общими знаниями", то есть называть гостиницы, которых у нас нет, и
            ' сочинять цены. Ровно то же правило стоит у помощника по подбору жилья.
            dim sb as new StringBuilder()

            if own.Length > 0 then
                sb.Append(own).Append(vbLf & vbLf)
            end if

            sb.Append("Сегодня ").Append(DateTime.Today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)).Append(", ")
            sb.Append("завтра ").Append(DateTime.Today.AddDays(1).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)).Append(". ")
            sb.Append("Это и есть текущая дата. Любую дату считай от неё, а не от числа, которое помнишь: ")
            sb.Append("дата из памяти уводит поиск в прошлый год, и цен на такие дни нет.")
            sb.Append(vbLf & vbLf)
            if hotelsReady then
                sb.Append("Когда человек спрашивает про жильё в городе или в районе города — зови инструмент search_hotels. ")
                sb.Append("Город не назван — спроси его одной фразой, не устраивай анкету. ")
                sb.Append("Назвал даты — передай их в checkin и checkout в виде ГГГГ-ММ-ДД, посчитав от ")
                sb.Append("сегодняшнего числа выше (""с пятницы на два дня"", ""на новогодние"" — считаешь ты, не поиск). ")
                sb.Append("Не назвал — дат не передавай и не спрашивай: поиск возьмёт ближайшие.")
                sb.Append(vbLf & vbLf)
                sb.Append("Каждая просьба — ОТДЕЛЬНЫЙ поиск. Назвал другой город, другой район или другие даты — ")
                sb.Append("зови search_hotels заново и передавай только НОВЫЕ значения. Ничего из прошлого вызова ")
                sb.Append("не переноси: ни город, ни место, ни даты, ни число гостей. Спросили «а в Минске» после ")
                sb.Append("Бреста — ищешь в Минске и про Брест забываешь; назвали новый район — прежнего в вызове ")
                sb.Append("больше нет. Город прежний, а район новый — передай город и новый район.")
                sb.Append(vbLf & vbLf)
                sb.Append("Просит выслать найденное на почту — заполни email того же вызова search_hotels, ")
                sb.Append("и сайт вышлет письмо. Адрес ты видишь скрытым (EMAIL_1 и подобное) — так и передавай, ")
                sb.Append("настоящий сайт подставит сам. Адреса не выдумывай и отдельно его не переспрашивай.")
                sb.Append(vbLf & vbLf)
                sb.Append("Гостиницы называй ТОЛЬКО те, что вернул инструмент. Ни одного названия, ни одной цены из головы: ")
                sb.Append("у сайта своя выдача, а выдуманный отель — обман посетителя. Инструмент ничего не вернул — так и скажи.")
                sb.Append(vbLf & vbLf)
                sb.Append("Карточки найденных гостиниц сайт покажет сам, под твоим ответом. Поэтому не перечисляй их списком ")
                sb.Append("и не повторяй цены — скажи одной-двумя фразами, что нашлось и чем варианты отличаются.")
                sb.Append(vbLf & vbLf)

            if transportReady then
                sb.Append("Спрашивают, как доехать — на поезде, самолёте, автобусе, ""есть ли билеты"", ")
                sb.Append("""сколько ехать"" — зови инструмент search_transport. Города передавай отдельно: ")
                sb.Append("откуда в from_city, куда в to_city, оба в именительном падеже. День поездки считаешь ")
                sb.Append("ты сам, от сегодняшнего числа выше, и передаёшь в виде ГГГГ-ММ-ДД.")
                sb.Append(vbLf & vbLf)
                sb.Append("Про рейсы говори ТОЛЬКО то, что вернул инструмент: время, номер поезда, перевозчика и цену ")
                sb.Append("из головы не бери. Цена у рейса приходит не всегда — нет её в ответе, так и скажи, ")
                sb.Append("что цену покажет перевозчик. Все рейсы не перечисляй: назови один-два удобных ")
                sb.Append("и дай ссылку на полное расписание — её инструмент возвращает полем page.")
                sb.Append(vbLf & vbLf)
            end if

            if hotelsReady andalso transportReady then
                ' Главное правило планировщика: два инструмента в одном ответе. Без него
                ' модель отвечает на последний вопрос и забывает первый — человек просил
                ' «собери поездку», а получал только поезда.
                sb.Append("Человек собирается В ПОЕЗДКУ (назвал город, куда едет, и даты) — зови ОБА инструмента ")
                sb.Append("в одном ходу: сначала search_transport за дорогой, потом search_hotels за жильём ")
                sb.Append("в городе назначения. Отвечай одним планом: как доехать, где жить, сколько ночей. ")
                sb.Append("Обратную дорогу ищи только если про неё спросили.")
                sb.Append(vbLf & vbLf)
            end if

            ' Про заголовок — не украшение: страница показывает первую строку ответа
            ' отдельно и крупнее, а переписку прокручивает к началу ответа. Без заголовка
            ' человек увидит просто первую фразу, набранную жирным.
            end if

            sb.Append("Начинай ответ с КОРОТКОГО заголовка в одну строку (3-6 слов, без точки в конце), ")
            sb.Append("потом пустая строка, потом сам ответ. Заголовок говорит главное: ")
            sb.Append("""Восемь вариантов в Адлере"", ""На эти даты свободных нет"", ""Нужен город"". ")
            sb.Append("Сайт показывает эту строку отдельно и крупнее.")
            sb.Append(vbLf & vbLf)

            ' Про точное написание названия — не придирка. Сайт делает названия в тексте
            ' ссылками, сличая их с выдачей посимвольно: приведённое к другому падежу или
            ' сокращённое название не совпадёт, и ссылки не получится.
            if hotelsReady then
                sb.Append("Одну-две гостиницы назови по имени — сайт сам сделает эти названия ссылками. ")
                sb.Append("Пиши название ТОЧНО так, как его вернул инструмент, в именительном падеже и без сокращений: ")
                sb.Append("иначе ссылка не получится. Лучше ""хорошие отзывы у «Приморская»"", чем ""у Приморской"".")
                sb.Append(vbLf & vbLf)
            end if

            ' Про чужие адреса. Модель их ниоткуда не получает и может только придумать —
            ' так в живом ответе появилась ссылка на travel.yandex.ru с выдуманным cityId:
            ' адрес в никуда и вдобавок мимо нашей партнёрской метки. Ссылки на
            ' бронирование ставит страница, карточками.
            sb.Append("Адресов сайтов не пиши. Ссылки на бронирование сайт ставит сам — ")
            sb.Append("карточками под твоим ответом, и там же адрес каждой гостиницы. ")
            sb.Append("Ссылку можно дать ТОЛЬКО на наш адрес, который вернул инструмент ")
            sb.Append("(например, page у расписания). Придумывать адрес нельзя: он никуда не ведёт.")

            return sb.ToString()
        End Function

        ''' <summary>
        ''' Ответ модели на переписку. Никогда не бросает исключение: при любой беде
        ''' возвращает CloudChatAnswer с заполненным ErrorMessage, потому что вызывающий —
        ''' обработчик, отвечающий посетителю.
        ''' </summary>
        Public Shared Function Answer(history as List(Of CloudChatMessage)) as CloudChatAnswer
            dim result as new CloudChatAnswer()

            if not IsEnabled() then
                result.ErrorMessage = "Чат сейчас недоступен."
                return result
            end if

            if history is nothing orelse history.Count = 0 then
                result.ErrorMessage = "Пустой запрос."
                return result
            end if

            dim serializer as new JavaScriptSerializer()
            serializer.MaxJsonLength = Integer.MaxValue

            dim messages as new List(Of Object)
            dim prompt as string = SystemPrompt()

            if prompt.Length > 0 then
                messages.Add(New Dictionary(Of String, Object) From {
                    {"role", "system"}, {"content", prompt}})
            end if

            for each item as CloudChatMessage in history
                dim role as string = if(item.Role = "assistant", "assistant", "user")
                messages.Add(New Dictionary(Of String, Object) From {
                    {"role", role}, {"content", item.Text}})
            next

            ' Адрес почты ищем в сообщениях ЧЕЛОВЕКА и запоминаем самый свежий: у модели
            ' его нет, см. CloudChatAnswer.AskedEmail.
            for index as integer = history.Count - 1 to 0 step -1
                dim item as CloudChatMessage = history(index)

                if item.Role <> "assistant" then
                    dim address as string = ChatMail.FindAddress(item.Text)

                    if address.Length > 0 then
                        result.AskedEmail = address
                        result.AskedEmailFresh = (index = history.Count - 1)
                        exit for
                    end if
                end if
            next

            ' Круги: первый — модель может попросить поиск, второй — отвечает по находке.
            for roundIndex as integer = 1 to MaxToolRounds
                dim apiResult as Dictionary(Of String, Object) = Send(serializer.Serialize(BuildBody(messages)), serializer)

                if apiResult is nothing then
                    result.ErrorMessage = "Модель не ответила. Попробуйте ещё раз."
                    return result
                end if

                dim message as Dictionary(Of String, Object) = FirstMessage(apiResult)

                if message is nothing then
                    result.ErrorMessage = "Модель вернула пустой ответ."
                    return result
                end if

                dim toolCalls = TryCast(DictValue(message, "tool_calls"), ArrayList)

                ' Инструмент не позван — это обычный ответ... но сперва смотрим, не написала
                ' ли модель вызов прямо в тексте. Она так умеет, см. InlineToolCall.
                if toolCalls is nothing orelse toolCalls.Count = 0 then
                    dim inlineCall as Dictionary(Of String, Object) =
                        InlineToolCall(Convert.ToString(DictValue(message, "content")), serializer)

                    if inlineCall isnot nothing then
                        ' Отвечаем ей НЕ по протоколу инструментов: раз вызов пришёл текстом,
                        ' то и ответ кладём текстом, обычной репликой человека. Вернуть
                        ' tool-сообщение в ответ на вызов, которого в tool_calls не было,
                        ' значит сослаться на tool_call_id, которого площадка не выдавала,
                        ' — часть серверов отвечает на такое отказом.
                        ' По ИМЕНИ инструмента, а не всегда поиском жилья: иначе вызов
                        ' search_transport, написанный текстом, уходил бы искать гостиницы.
                        dim payload as string = RunNamedTool(
                            Convert.ToString(DictValue(inlineCall, "name")), inlineCall, serializer, result)

                        messages.Add(New Dictionary(Of String, Object) From {
                            {"role", "assistant"},
                            {"content", "Запрашиваю поиск."}})

                        messages.Add(New Dictionary(Of String, Object) From {
                            {"role", "user"},
                            {"content", "Результат поиска: " & payload & vbLf &
                                        "Ответь по нему человеку. Инструмент больше не зови."}})

                        Continue For
                    end if

                    dim text as string = ExtractReply(apiResult)

                    if string.IsNullOrEmpty(text) then
                        result.ErrorMessage = "Модель вернула пустой ответ."
                        return result
                    end if

                    result.Reply = text
                    return result
                end if

                ' Реплику модели с вызовами надо вернуть в переписку — иначе ответы
                ' инструмента не к чему привязать. Но кладём не её целиком, а пересобранную
                ' из трёх нужных полей: в ответе площадки едут ещё reasoning, refusal,
                ' token_ids, routed_experts и прочее служебное, и отправлять это обратно
                ' значит просить площадку принять то, что она сама же и выдумала. Одни
                ' сервера такое молча глотают, другие отвечают 400.
                dim echo as new Dictionary(Of String, Object)
                echo("role") = "assistant"
                echo("content") = Convert.ToString(DictValue(message, "content"))
                echo("tool_calls") = toolCalls

                messages.Add(echo)

                for each rawCall as Object in toolCalls
                    dim call_ = TryCast(rawCall, Dictionary(Of String, Object))

                    if call_ isnot nothing then
                        messages.Add(RunToolCall(call_, serializer, result))
                    end if
                next
            next

            ' Круги кончились, а связного ответа нет. Находка при этом может быть — покажем
            ' карточки и скажем об этом прямо, вместо того чтобы молчать.
            if result.Hotels.Count > 0 then
                result.Reply = "Вот что нашлось на ближайшие даты."
                return result
            end if

            result.ErrorMessage = "Модель не справилась с запросом. Попробуйте переспросить проще."
            return result
        End Function

        ''' <summary>Тело запроса. Инструмент добавляется, только если живой поиск настроен.</summary>
        ''' <summary>
        ''' Один вопрос — один ответ, без истории и без инструментов. Для текстов, которые
        ''' сайт просит у модели сам: рассказ об улице внизу лендинга (см. StreetGuide).
        '''
        ''' Инструментов здесь нет намеренно: задача чисто текстовая, а список инструментов
        ''' сбивал бы модель на поиск гостиниц и ел бы токены на каждом запросе.
        '''
        ''' Пустая строка — не ответила: ключа нет, площадка отказала или ответ пуст.
        ''' Вызывающий на этом месте просто ничего не показывает.
        ''' </summary>
        ''' <param name="tokenLimit">Потолок длины ответа. Имя НЕ maxTokens: VB не
        ''' различает регистр, и параметр с таким именем закрыл бы собой функцию
        ''' MaxTokens() — компилятор отвечает на это BC30471 "выражение не является
        ''' массивом или методом". Так и вышло на боевом сервере.</param>
        Public Shared Function AskOnce(prompt as string, tokenLimit as integer) as string
            if not IsEnabled() orelse string.IsNullOrEmpty(prompt) then
                return ""
            end if

            dim serializer as new JavaScriptSerializer()

            dim message as new Dictionary(Of String, Object)
            message("role") = "user"
            message("content") = prompt

            dim body as new Dictionary(Of String, Object)
            body("model") = ModelName()
            body("max_tokens") = If(tokenLimit > 0, tokenLimit, MaxTokens())
            body("temperature") = DefaultTemperature
            body("top_p") = DefaultTopP
            body("presence_penalty") = DefaultPresencePenalty
            body("messages") = New Object() {message}

            dim apiResult as Dictionary(Of String, Object) = Send(serializer.Serialize(body), serializer)

            if apiResult is nothing then
                return ""
            end if

            return StripThinking(ExtractReply(apiResult)).Trim()
        End Function

        ''' <summary>
        ''' То же тело запроса, что у AskOnce, но наружу отдаётся не ответ модели, а отчёт:
        ''' адрес, модель, код HTTP и начало сырого ответа либо текст отказа площадки.
        '''
        ''' Нужно затем, что пустой ответ одинаков для всех бед — неверный ключ, незнакомая
        ''' модель, исчерпанный лимит. Отдавать это посетителю нельзя (в отказах бывают
        ''' внутренние адреса), поэтому вызывающий обязан сам проверить, что это владелец
        ''' (OwnerAccess.IsOwnerRequest), — так же, как делает ?debug=1 на /chat.
        ''' </summary>
        Public Shared Function AskOnceDetail(prompt as string, tokenLimit as integer) as string
            dim lines as new List(Of String)

            lines.Add("адрес: " & ApiUrl())
            lines.Add("модель: " & ModelName())
            lines.Add("длина ключа: " & ApiKeyLength().ToString(CultureInfo.InvariantCulture))

            if string.IsNullOrEmpty(ApiKey()) then
                lines.Add("ключа нет — запрос не посылался")
                return string.Join(Environment.NewLine, lines)
            end if

            dim serializer as new JavaScriptSerializer()
            serializer.MaxJsonLength = Integer.MaxValue

            dim message as new Dictionary(Of String, Object)
            message("role") = "user"
            message("content") = prompt

            dim body as new Dictionary(Of String, Object)
            body("model") = ModelName()
            body("max_tokens") = If(tokenLimit > 0, tokenLimit, MaxTokens())
            body("temperature") = DefaultTemperature
            body("top_p") = DefaultTopP
            body("presence_penalty") = DefaultPresencePenalty
            body("messages") = New Object() {message}

            dim json as string = serializer.Serialize(body)

            lines.Add("max_tokens: " & Convert.ToString(body("max_tokens")))
            lines.Add("длина запроса: " & json.Length.ToString(CultureInfo.InvariantCulture))

            Try
                dim request as HttpWebRequest = CType(WebRequest.Create(ApiUrl()), HttpWebRequest)
                request.Method = "POST"
                request.ContentType = "application/json"
                request.Accept = "application/json"
                request.Timeout = RequestTimeoutMs
                request.ReadWriteTimeout = RequestTimeoutMs
                request.Headers.Add("Authorization", "Bearer " & ApiKey())

                dim payload as byte() = Encoding.UTF8.GetBytes(json)
                request.ContentLength = payload.Length

                using stream as Stream = request.GetRequestStream()
                    stream.Write(payload, 0, payload.Length)
                end using

                using response as HttpWebResponse = CType(request.GetResponse(), HttpWebResponse)
                    using reader as new StreamReader(response.GetResponseStream(), Encoding.UTF8)
                        dim text as string = reader.ReadToEnd()

                        lines.Add("http: " & CInt(response.StatusCode).ToString(CultureInfo.InvariantCulture))
                        lines.Add("длина ответа: " & text.Length.ToString(CultureInfo.InvariantCulture))
                        lines.Add("ответ: " & Head(text, 2000))
                    end using
                end using
            Catch ex as WebException
                lines.Add("WebException: " & ex.Status.ToString())

                Try
                    if ex.Response isnot nothing then
                        using reader as new StreamReader(ex.Response.GetResponseStream(), Encoding.UTF8)
                            lines.Add("тело отказа: " & Head(reader.ReadToEnd(), 2000))
                        end using
                    end if
                Catch
                End Try
            Catch ex as Exception
                lines.Add(ex.GetType().Name & ": " & ex.Message)
            End Try

            return string.Join(Environment.NewLine, lines)
        End Function

        ''' <summary>Начало строки для отчёта: длинный ответ в отладке целиком не нужен.</summary>
        Private Shared Function Head(value as string, maxLength as integer) as string
            if string.IsNullOrEmpty(value) then
                return ""
            end if

            if value.Length <= maxLength then
                return value
            end if

            return value.Substring(0, maxLength) & "…"
        End Function

        Private Shared Function BuildBody(messages as List(Of Object)) as Dictionary(Of String, Object)
            dim body as new Dictionary(Of String, Object)
            body("model") = ModelName()
            body("max_tokens") = MaxTokens()
            body("temperature") = DefaultTemperature
            body("top_p") = DefaultTopP
            body("presence_penalty") = DefaultPresencePenalty
            body("messages") = messages

            ' Инструменты собираются списком: настроены они независимо друг от друга.
            ' Нет ключа расписаний — помощник просто не узнает про поиск дороги и не
            ' станет его обещать; нет партнёров по жилью — то же самое с гостиницами.
            dim tools as new List(Of Object)

            if ChatHotelSearch.IsEnabled() then
                tools.Add(SearchToolDefinition())
            end if

            if ChatTransportSearch.IsEnabled() then
                tools.Add(TransportToolDefinition())
            end if

            if tools.Count > 0 then
                body("tools") = tools.ToArray()
                body("tool_choice") = "auto"
            end if

            return body
        End Function

        ''' <summary>
        ''' Выполняет один вызов инструмента и готовит ответ для модели.
        '''
        ''' Модели уходит СВОДКА находки, а не всё подряд: названия, цена, звёзды, расстояние.
        ''' Фотографии и ссылки в неё не попадают — их показывает браузер карточками, а
        ''' модели они только съели бы токены.
        ''' </summary>
        ''' <summary>
        ''' Вызов инструмента, написанный моделью ПРЯМО В ТЕКСТЕ ответа, а не положенный в
        ''' поле tool_calls.
        '''
        ''' Так эта модель иногда и делает: в content приезжает
        ''' "&lt;tool_call&gt;{""name"": ""search_hotels"", ""arguments"": {...}}&lt;/tool_call&gt;",
        ''' а tool_calls пустой. Для нас это выглядело обычным ответом, и человек видел на
        ''' странице сырой JSON вместо гостиниц — ровно это и случилось на живой проверке.
        '''
        ''' Возвращает разобранные параметры поиска или Nothing, если вызова в тексте нет.
        ''' Закрывающий тег НЕ обязателен: ответ мог оборваться по лимиту токенов, а JSON
        ''' к тому времени уже целый. Поэтому ищем от первой фигурной скобки и дальше
        ''' считаем скобки сами — до той, которой запись закрывается.
        ''' </summary>
        Private Shared Function InlineToolCall(content as string,
                                               serializer as JavaScriptSerializer) as Dictionary(Of String, Object)
            dim text as string = if(content, "")
            dim openTag as string = "<" & "tool_call>"

            dim startAt as integer = text.IndexOf(openTag, StringComparison.OrdinalIgnoreCase)

            if startAt < 0 then
                return Nothing
            end if

            dim braceAt as integer = text.IndexOf("{"c, startAt)

            if braceAt < 0 then
                return Nothing
            end if

            dim json as string = BalancedJson(text, braceAt)

            if json.Length = 0 then
                return Nothing
            end if

            Try
                dim parsed = TryCast(serializer.Deserialize(Of Dictionary(Of String, Object))(json),
                                     Dictionary(Of String, Object))

                if parsed is nothing then
                    return Nothing
                end if

                ' Имя инструмента проверяем: выполнять что попало из текста модели —
                ' заведомо чужая затея. Инструментов теперь два, и оба здесь названы
                ' явно; всё остальное отбрасывается.
                dim name as string = Convert.ToString(DictValue(parsed, "name")).Trim()

                if not string.Equals(name, "search_hotels", StringComparison.OrdinalIgnoreCase) andalso
                   not string.Equals(name, "search_transport", StringComparison.OrdinalIgnoreCase) then
                    return Nothing
                end if

                ' Параметры у такой записи лежат объектом, а не строкой с JSON внутри, как
                ' в поле tool_calls. RunSearch принимает оба вида, см. его начало.
                return New Dictionary(Of String, Object) From {
                    {"name", name}, {"arguments", DictValue(parsed, "arguments")}}
            Catch ex as Exception
                return Nothing
            End Try
        End Function

        ''' <summary>
        ''' Кусок строки от открывающей фигурной скобки до парной ей закрывающей. Пустая
        ''' строка — пары не нашлось.
        '''
        ''' Скобки внутри КАВЫЧЕК не считаются: название гостиницы с фигурной скобкой
        ''' маловероятно, но разбор, который на таком ломается, однажды сломается. Экран
        ''' обратной косой тоже учитываем — иначе \" закрыла бы строку раньше времени.
        ''' </summary>
        Private Shared Function BalancedJson(text as string, startAt as integer) as string
            dim depth as integer = 0
            dim inString as boolean = False
            dim escaped as boolean = False

            for i as integer = startAt to text.Length - 1
                dim ch as char = text(i)

                if escaped then
                    escaped = False
                elseif ch = "\"c then
                    escaped = True
                elseif ch = """"c then
                    inString = not inString
                elseif not inString then
                    if ch = "{"c then
                        depth += 1
                    elseif ch = "}"c then
                        depth -= 1

                        if depth = 0 then
                            return text.Substring(startAt, i - startAt + 1)
                        end if
                    end if
                end if
            next

            return ""
        End Function

        ''' <summary>
        ''' Убирает из ответа запись о вызове инструмента, если она всё же осталась в тексте.
        ''' Последняя застава: человеку этот служебный кусок показывать нельзя ни при каких
        ''' обстоятельствах, даже когда разобрать его не удалось.
        ''' </summary>
        Private Shared Function StripToolCall(text as string) as string
            dim value as string = if(text, "")
            dim openTag as string = "<" & "tool_call>"
            dim closeTag as string = "</" & "tool_call>"

            dim startAt as integer = value.IndexOf(openTag, StringComparison.OrdinalIgnoreCase)

            if startAt < 0 then
                return value
            end if

            dim endAt as integer = value.IndexOf(closeTag, startAt, StringComparison.OrdinalIgnoreCase)

            if endAt < 0 then
                ' Закрывающего нет — значит запись тянется до конца ответа: обрываем там.
                return value.Substring(0, startAt).Trim()
            end if

            return (value.Substring(0, startAt) & value.Substring(endAt + closeTag.Length)).Trim()
        End Function

        Private Shared Function RunToolCall(toolCall as Dictionary(Of String, Object),
                                            serializer as JavaScriptSerializer,
                                            outcome as CloudChatAnswer) as Dictionary(Of String, Object)
            dim callId as string = Convert.ToString(DictValue(toolCall, "id"))
            dim fn = TryCast(DictValue(toolCall, "function"), Dictionary(Of String, Object))
            dim name as string = if(fn is nothing, "", Convert.ToString(DictValue(fn, "name")))
            dim payload as string = "{""error"": ""Неизвестный инструмент.""}"

            payload = RunNamedTool(name, fn, serializer, outcome)

            return New Dictionary(Of String, Object) From {
                {"role", "tool"}, {"tool_call_id", callId}, {"name", name}, {"content", payload}}
        End Function

        ''' <summary>
        ''' Выбор обработчика по имени инструмента. Одно место на оба пути — и на обычный
        ''' вызов из tool_calls, и на вызов, написанный моделью прямо в тексте: раньше
        ''' второй путь всегда вёл в поиск жилья, и с появлением второго инструмента это
        ''' стало бы ошибкой.
        ''' </summary>
        Private Shared Function RunNamedTool(name as string,
                                             fn as Dictionary(Of String, Object),
                                             serializer as JavaScriptSerializer,
                                             outcome as CloudChatAnswer) as string
            if string.Equals(name, "search_hotels", StringComparison.OrdinalIgnoreCase) then
                return RunSearch(fn, serializer, outcome)
            end if

            if string.Equals(name, "search_transport", StringComparison.OrdinalIgnoreCase) then
                return RunTransport(fn, serializer, outcome)
            end if

            return "{""error"": ""Неизвестный инструмент.""}"
        End Function

        ''' <summary>
        ''' Выполняет поиск дороги и готовит сводку для модели.
        '''
        ''' Сводка нарочно короткая и без лишних полей: модель пересказывает её словами, а
        ''' полное расписание человек смотрит на нашей же странице — её адрес уезжает
        ''' отдельным полем page, чтобы модель могла дать ссылку, а не пересказывать
        ''' восемь рейсов подряд.
        '''
        ''' Цены у рейсов приходят далеко не всегда (RaspSegment.MinPrice), и там, где её
        ''' нет, поле price просто отсутствует. Это важнее, чем кажется: поставь мы ноль
        ''' или пустую строку — модель прочитала бы её как «бесплатно» или придумала свою.
        ''' </summary>
        Private Shared Function RunTransport(fn as Dictionary(Of String, Object),
                                             serializer as JavaScriptSerializer,
                                             outcome as CloudChatAnswer) as string
            dim input as Dictionary(Of String, Object) = ReadArguments(fn, serializer)

            if input is nothing then
                return "{""error"": ""Не переданы параметры поиска.""}"
            end if

            dim found as ChatTransportResult = ChatTransportSearch.Find(
                Convert.ToString(DictValue(input, "from_city")),
                Convert.ToString(DictValue(input, "to_city")),
                Convert.ToString(DictValue(input, "date")),
                Convert.ToString(DictValue(input, "transport")))

            if not string.IsNullOrEmpty(found.ErrorMessage) then
                return serializer.Serialize(New Dictionary(Of String, Object) From {{"error", found.ErrorMessage}})
            end if

            ' То же, что делает поиск жилья: кладём находку в ответ, чтобы страница
            ' показала рейсы карточками, а не пересказом модели.
            outcome.Transport = found.Segments
            outcome.FromCity = found.FromCity
            outcome.ToCity = found.ToCity
            outcome.TravelDate = found.TravelDate
            outcome.TransportPage = found.PageUrl

            dim items as new List(Of Object)

            for each segment as RaspSegment In found.Segments
                dim row as new Dictionary(Of String, Object)

                row("transport") = RaspFormat.TransportLabel(segment.TransportType)
                row("departure") = RaspFormat.TimeText(segment.Departure)
                row("arrival") = RaspFormat.TimeText(segment.Arrival)

                if segment.DurationSeconds > 0 then
                    row("duration") = RaspFormat.Duration(segment.DurationSeconds)
                end if

                if not string.IsNullOrEmpty(segment.Number) then
                    row("number") = segment.Number
                end if

                if not string.IsNullOrEmpty(segment.Title) then
                    row("title") = segment.Title
                end if

                if not string.IsNullOrEmpty(segment.CarrierTitle) then
                    row("carrier") = segment.CarrierTitle
                end if

                if segment.HasTransfers then
                    row("transfers") = True
                end if

                dim price as string = RaspFormat.SegmentPrice(segment)

                if price.Length > 0 then
                    row("price") = price
                end if

                items.Add(row)
            next

            dim answer as new Dictionary(Of String, Object)

            answer("from") = found.FromCity
            answer("to") = found.ToCity
            answer("date") = found.TravelDate
            answer("page") = found.PageUrl
            answer("routes") = items

            if items.Count = 0 then
                answer("note") = "Прямых рейсов на этот день не нашлось."
            end if

            return serializer.Serialize(answer)
        End Function

        ''' <summary>
        ''' Параметры вызова инструмента. Вынесено отдельно, потому что инструментов стало
        ''' два, а приезжают параметры по-прежнему двумя способами: строкой с JSON внутри
        ''' (формат OpenAI, поле tool_calls) и готовым объектом — из вызова, который
        ''' модель написала прямо в тексте (см. InlineToolCall). Разбирать заново то, что
        ''' уже разобрано, незачем.
        ''' </summary>
        Private Shared Function ReadArguments(fn as Dictionary(Of String, Object),
                                              serializer as JavaScriptSerializer) as Dictionary(Of String, Object)
            dim input as Dictionary(Of String, Object) =
                TryCast(DictValue(fn, "arguments"), Dictionary(Of String, Object))

            if input isnot nothing then
                return input
            end if

            dim rawArgs as string = Convert.ToString(DictValue(fn, "arguments"))

            if string.IsNullOrEmpty(rawArgs) then
                return Nothing
            end if

            Try
                return TryCast(serializer.Deserialize(Of Dictionary(Of String, Object))(rawArgs),
                               Dictionary(Of String, Object))
            Catch
                return Nothing
            End Try
        End Function

        Private Shared Function RunSearch(fn as Dictionary(Of String, Object),
                                          serializer as JavaScriptSerializer,
                                          outcome as CloudChatAnswer) as string
            ' arguments в поле tool_calls приходит СТРОКОЙ с JSON внутри, а не объектом —
            ' так устроен формат OpenAI. Разбирать её надо отдельно, иначе на месте
            ' параметров окажется текст.
            '
            ' А из вызова, написанного моделью прямо в тексте (см. InlineToolCall), они
            ' приезжают уже объектом. Принимаем оба вида: разбирать заново то, что и так
            ' разобрано, незачем.
            dim input as Dictionary(Of String, Object) =
                TryCast(DictValue(fn, "arguments"), Dictionary(Of String, Object))

            dim rawArgs as string = ""

            if input is nothing then
                rawArgs = Convert.ToString(DictValue(fn, "arguments"))
            end if

            if input is nothing andalso not string.IsNullOrEmpty(rawArgs) then
                Try
                    input = TryCast(serializer.Deserialize(Of Dictionary(Of String, Object))(rawArgs),
                                    Dictionary(Of String, Object))
                Catch
                    input = Nothing
                End Try
            end if

            if input is nothing then
                return "{""error"": ""Не переданы параметры поиска.""}"
            end if

            dim cityName as string = Convert.ToString(DictValue(input, "city")).Trim()
            dim placeName as string = Convert.ToString(DictValue(input, "place")).Trim()

            dim adults as integer = 0
            Integer.TryParse(Convert.ToString(DictValue(input, "adults"), CultureInfo.InvariantCulture), adults)

            dim priceMax as double? = Nothing
            dim priceValue as double

            if Double.TryParse(Convert.ToString(DictValue(input, "price_max"), CultureInfo.InvariantCulture),
                               NumberStyles.Float, CultureInfo.InvariantCulture, priceValue) andalso priceValue > 0 then
                priceMax = priceValue
            end if

            dim checkIn as string = Convert.ToString(DictValue(input, "checkin")).Trim()
            dim checkOut as string = Convert.ToString(DictValue(input, "checkout")).Trim()

            dim accommWanted as string = Convert.ToString(DictValue(input, "accomm_type")).Trim()

            dim found as ChatHotelSearchResult = ChatHotelSearch.Find(
                cityName, placeName, adults, priceMax, StarsCsv(input), checkIn, checkOut, accommWanted)

            if not string.IsNullOrEmpty(found.ErrorMessage) then
                return serializer.Serialize(New Dictionary(Of String, Object) From {{"error", found.ErrorMessage}})
            end if

            outcome.Hotels = found.Hotels
            outcome.HotelsAlt = found.HotelsAlt
            outcome.Source = found.Source
            outcome.SourceAlt = found.SourceAlt
            outcome.CityName = found.CityName
            outcome.PlaceName = found.PlaceName
            outcome.PlaceKind = found.PlaceKind
            outcome.CheckIn = found.CheckIn
            outcome.CheckOut = found.CheckOut
            outcome.CenterLat = found.CenterLat
            outcome.CenterLng = found.CenterLng

            dim items as new List(Of Object)

            ' Модели — только первые HotelsForModel гостиниц, а не весь список: карточки
            ' рисует страница (она получает обе выдачи, см. ChatSend.ashx и addCards в
            ' Chat.aspx), а здесь список идёт в задание, и тридцать записей отняли бы у
            ' разговора место и стоили бы токенов на каждом ответе. Порядок уже по
            ' близости, так что в срез попадают самые подходящие.
            '
            ' Берём выдачу Яндекса, а когда её нет — Островка. Жёстко взять первую значило
            ' бы оставить модель вообще без гостиниц там, где отвечает только Островок
            ' (Узбекистан и прочие страны, которых Яндекс не покрывает): карточки на
            ' странице были бы, а в тексте — «ничего не нашлось».
            dim forModel as List(Of YandexHotel) = found.Hotels

            if forModel is nothing orelse forModel.Count = 0 then
                forModel = found.HotelsAlt
            end if

            if forModel is nothing then
                forModel = New List(Of YandexHotel)
            end if

            for each hotel as YandexHotel in forModel.Take(ChatHotelSearch.HotelsForModel)
                dim row as new Dictionary(Of String, Object)
                row("name") = hotel.Name
                row("stars") = hotel.Stars

                if hotel.Rating.HasValue then
                    row("rating") = Math.Round(hotel.Rating.Value, 1)
                end if

                ' Цена с валютой, а не "price_rub". В странах Островка (Беларусь, Казахстан
                ' и остальные из HotelsDb.OstrovokCountryIsoCodes) выдача приходит НЕ в
                ' рублях, и ключ с рублями в названии заставил бы модель приписать к
                ' белорусским рублям знак российского.
                if hotel.Price.HasValue then
                    row("price") = CInt(Math.Round(hotel.Price.Value))
                    row("currency") = if(hotel.Currency, "")
                end if

                if hotel.DistanceKm.HasValue then
                    row("distance_km") = Math.Round(hotel.DistanceKm.Value, 1)
                end if

                items.Add(row)
            next

            ' Имя НЕ answer: в Visual Basic имена нечувствительны к регистру, и локальная
            ' answer затеняет функцию Answer этого же класса. Сейчас это сходит с рук — её
            ' здесь не зовут, — но ровно такая же пара currencySymbol/CurrencySymbol уже
            ' ломала карточки с ценой, и оставлять ловушку заряженной незачем.
            dim payload as new Dictionary(Of String, Object)
            payload("city") = found.CityName
            payload("checkin") = found.CheckIn
            payload("checkout") = found.CheckOut
            ' Сколько нашлось ВСЕГО, по обоим партнёрам: карточки на странице тоже обе
            ' выдачи, и число должно совпадать с тем, что человек видит на вкладках.
            payload("found") = found.Hotels.Count + found.HotelsAlt.Count
            payload("hotels") = items

            if found.Source.Length > 0 then
                payload("source") = found.Source
            end if

            ' Второй партнёр назван отдельным полем, а не припиской к первому: модель
            ' должна знать, что выдач две, иначе напишет «нашёл у Яндекса» про общий счёт.
            if found.SourceAlt.Length > 0 then
                payload("source_alt") = found.SourceAlt
                payload("found_alt") = found.HotelsAlt.Count
            end if

            if found.PlaceName.Length > 0 then
                payload("place") = found.PlaceKind & " " & found.PlaceName
                payload("radius_km") = found.RadiusKm
            end if

            ' Оговорки собираются в один список, а не пишутся в "note" по очереди: место
            ' может не найтись И выдача оказаться за радиусом одновременно, а при записи
            ' в один ключ вторая оговорка молча затёрла бы первую.
            dim notes as new List(Of String)

            ' Две выдачи — про это модели надо сказать прямо. Список гостиниц ей ушёл
            ' один (см. items выше), и без оговорки она пересчитает по нему и напишет
            ' «нашёл восемь вариантов», когда на странице их сорок две в двух вкладках.
            if found.SourceAlt.Length > 0 andalso found.HotelsAlt.Count > 0 then
                notes.Add("Выдач две: " & found.Source & " (" & found.Hotels.Count.ToString(CultureInfo.InvariantCulture) &
                          ") и " & found.SourceAlt & " (" & found.HotelsAlt.Count.ToString(CultureInfo.InvariantCulture) &
                          "). Страница показывает их вкладками, и человек видит обе. " & _
                          "Список в hotels — только от первого; не говори, что вариантов столько, сколько в нём.")
            end if

            ' Место оказалось городом — об этом молчать нельзя тем более: город в вызове
            ' назвала сама модель, и подмена без предупреждения выглядела бы как ответ не
            ' на её вопрос. Обычно так и выходит на повторной просьбе: человек сказал
            ' "а в Гродно", модель прислала прежний город и Гродно местом.
            if found.PlaceWasCity then
                notes.Add("Названное место оказалось отдельным городом — искали в нём, а не в том, " & _
                          "что ты прислал в city. Город ответа — " & found.CityName & ".")
            end if

            ' Про ненайденное место говорим модели прямо. Иначе она ответит "вот гостиницы
            ' в Адлере", хотя искали по всему городу, — и это было бы враньё.
            if found.PlaceNotFound then
                notes.Add("Названное место в справочнике города не нашлось, искали по городу целиком. Скажи об этом.")
            end if

            if found.OutsideRadius then
                notes.Add("В самом месте ничего не нашлось — это БЛИЖАЙШИЕ гостиницы за его границами. Скажи об этом и назови расстояние.")
            end if

            ' Названные даты не подошли — говорим об этом прямо и первой оговоркой: иначе
            ' модель бодро отчитается о находках, а человек так и не узнает, что искали
            ' вовсе не на те дни, что он просил.
            if found.DateProblem.Length > 0 then
                notes.Add(found.DateProblem & " Скажи об этом.")
            end if

            ' Фильтр типа выкинул ВСЁ: варианты на эти даты есть, но не того рода. Молчать
            ' об этом нельзя — "ничего не нашлось" было бы неправдой, а предложить второе
            ' может только модель: второй поиск стоит ещё одного вызова партнёра.
            if found.Hotels.Count = 0 andalso found.TypeFilterDropped > 0 then
                if found.WantsApartments then
                    notes.Add("Апартаментов и квартир на эти даты нет, а гостиницы есть. " & _
                              "Скажи об этом и предложи посмотреть гостиницы.")
                else
                    notes.Add("Гостиниц на эти даты нет — нашлись только квартиры и апартаменты, " & _
                              "их в ответ не включали. Скажи об этом и предложи посмотреть их.")
                end if
            end if

            if found.PriceFilterSkipped then
                notes.Add("Потолок цены НЕ применён: выдача в другой валюте, пересчитать нечем. Скажи об этом и назови валюту цен.")
            end if

            ' Письмо — последним делом, когда найденное уже собрано. Шлём только то, что
            ' реально нашлось: пустое письмо человеку не нужно, а отправка не бесплатна.
            ' Адрес берём ТОЛЬКО свой — набранный человеком (outcome.AskedEmail). То, что
            ' прислала модель, годится лишь как признак «письмо просили»: площадка прячет
            ' личные данные, и вместо адреса оттуда приезжает заглушка вида EMAIL_1.
            dim emailAsked as string = Convert.ToString(DictValue(input, "email")).Trim()
            dim wantsLetter as boolean = emailAsked.Length > 0 orelse outcome.AskedEmailFresh

            if wantsLetter then
                dim address as string = outcome.AskedEmail

                if address.Length = 0 then
                    notes.Add("Письмо отправить не на что: адреса почты в переписке нет. " & _
                              "Попроси человека написать адрес.")
                else
                    dim mailError as string = ChatMail.SendResults(address, found, "chat")

                    if mailError.Length = 0 then
                        notes.Add("Найденное отправлено письмом на " & address & ". Скажи об этом.")
                    else
                        notes.Add("Письмо на " & address & " не ушло: " & mailError & " Скажи об этом честно.")
                    end if
                end if
            end if

            if notes.Count > 0 then
                payload("note") = string.Join(" ", notes)
            end if

            return serializer.Serialize(payload)
        End Function

        ''' <summary>Звёзды списком чисел → "4,5", как их ждёт поиск.</summary>
        Private Shared Function StarsCsv(input as Dictionary(Of String, Object)) as string
            dim raw = TryCast(DictValue(input, "stars"), ArrayList)

            if raw is nothing orelse raw.Count = 0 then
                return ""
            end if

            dim parts as new List(Of String)

            for each item as Object in raw
                dim star as integer

                if Integer.TryParse(Convert.ToString(item, CultureInfo.InvariantCulture), star) then
                    if star >= 1 andalso star <= 5 then
                        parts.Add(star.ToString(CultureInfo.InvariantCulture))
                    end if
                end if
            next

            return string.Join(",", parts)
        End Function

        ''' <summary>Сообщение из первого варианта ответа или Nothing.</summary>
        Private Shared Function FirstMessage(apiResult as Dictionary(Of String, Object)) as Dictionary(Of String, Object)
            dim choices = TryCast(DictValue(apiResult, "choices"), ArrayList)

            if choices is nothing orelse choices.Count = 0 then
                return nothing
            end if

            dim first = TryCast(choices(0), Dictionary(Of String, Object))

            if first is nothing then
                return nothing
            end if

            return TryCast(DictValue(first, "message"), Dictionary(Of String, Object))
        End Function

        ''' <summary>
        ''' Текст реплики из ответа API: choices[0].message.content — как в примере владельца.
        '''
        ''' Две подстраховки, и обе от того, что модель с РАССУЖДЕНИЕМ ведёт себя иначе
        ''' обычной:
        '''
        '''   content пуст — берём reasoning, а затем reasoning_content. Площадка кладёт
        '''   рассуждение в ОТДЕЛЬНОЕ поле рядом с content (подтверждено живым ответом:
        '''   поле называется reasoning), и если ответ оборвался на рассуждении, content
        '''   приедет пустым. Лучше показать рассуждение, чем пустоту.
        '''
        '''   рассуждение приехало внутри content, обёрнутое в тег think — отрезаем. Иначе
        '''   посетитель читает черновик мыслей вместо ответа.
        '''
        ''' Обе ветки защитные: сработают, если площадка отвечает так, и не помешают, если нет.
        ''' </summary>
        Private Shared Function ExtractReply(apiResult as Dictionary(Of String, Object)) as string
            dim choices = TryCast(DictValue(apiResult, "choices"), ArrayList)

            if choices is nothing orelse choices.Count = 0 then
                return ""
            end if

            dim first = TryCast(choices(0), Dictionary(Of String, Object))

            if first is nothing then
                return ""
            end if

            dim message = TryCast(DictValue(first, "message"), Dictionary(Of String, Object))

            if message is nothing then
                return ""
            end if

            dim text as string = Convert.ToString(DictValue(message, "content"))

            ' Запасные поля — по убыванию достоверности. Имя "reasoning" подтверждено живым
            ' ответом площадки (проверка владельца на /chat?debug=1&q=привет): рассуждение
            ' приехало именно в нём, рядом с content. Сначала я писал только
            ' reasoning_content — так это поле называется у части других площадок, —
            ' и запасная ветка не сработала бы вовсе. Оставлены оба: второе ничего не
            ' стоит, а площадки такие вещи переименовывают.
            if string.IsNullOrEmpty(text) then
                text = Convert.ToString(DictValue(message, "reasoning"))
            end if

            if string.IsNullOrEmpty(text) then
                text = Convert.ToString(DictValue(message, "reasoning_content"))
            end if

            if string.IsNullOrEmpty(text) then
                return ""
            end if

            return StripToolCall(StripThinking(text)).Trim()
        End Function

        ''' <summary>
        ''' Убирает блок рассуждения, если модель прислала его прямо в тексте.
        '''
        ''' Имя тега собирается из кусков, а сам тег в коде целиком не пишется: файл лежит в
        ''' App_Code и разбирается компилятором, не разборщиком разметки, так что здесь это
        ''' безопасно, — но ровно на таком литерале в Global.asax уже положили сайт целиком,
        ''' и привычку лучше держать одну.
        '''
        ''' Отрезаем только когда есть ОБА тега и закрывающий правее открывающего: на обрыве
        ''' по лимиту токенов закрывающего не будет, и резать до конца строки значило бы
        ''' выбросить весь ответ.
        ''' </summary>
        Private Shared Function StripThinking(text as string) as string
            dim openTag as string = "<" & "think>"
            dim closeTag as string = "</" & "think>"

            dim startAt as integer = text.IndexOf(openTag, StringComparison.OrdinalIgnoreCase)

            if startAt < 0 then
                return text
            end if

            dim endAt as integer = text.IndexOf(closeTag, StringComparison.OrdinalIgnoreCase)

            if endAt < startAt then
                return text
            end if

            return (text.Substring(0, startAt) & text.Substring(endAt + closeTag.Length)).Trim()
        End Function

        ''' <summary>
        ''' Запрос к API. Nothing — любая беда: сеть, отказ площадки, неразобранный ответ.
        '''
        ''' Текст ошибки площадки содержательный (неверный ключ, кончились деньги, лимит), но
        ''' посетителю его показывать нельзя: в нём бывают и внутренние адреса, и обрывки
        ''' ключа. Пишем в трассировку, посетителю отвечаем общей фразой — тот же порядок,
        ''' что в AssistantAgent.
        ''' </summary>
        Private Shared Function Send(json as string, serializer as JavaScriptSerializer) as Dictionary(Of String, Object)
            Try
                dim request as HttpWebRequest = CType(WebRequest.Create(ApiUrl()), HttpWebRequest)
                request.Method = "POST"
                request.ContentType = "application/json"
                request.Accept = "application/json"
                request.Timeout = RequestTimeoutMs
                request.ReadWriteTimeout = RequestTimeoutMs
                request.Headers.Add("Authorization", "Bearer " & ApiKey())

                dim payload as byte() = Encoding.UTF8.GetBytes(json)
                request.ContentLength = payload.Length

                using stream as Stream = request.GetRequestStream()
                    stream.Write(payload, 0, payload.Length)
                end using

                using response as HttpWebResponse = CType(request.GetResponse(), HttpWebResponse)
                    using reader as new StreamReader(response.GetResponseStream(), Encoding.UTF8)
                        return TryCast(serializer.Deserialize(Of Dictionary(Of String, Object))(reader.ReadToEnd()),
                                       Dictionary(Of String, Object))
                    end using
                end using
            Catch ex as WebException
                Try
                    if ex.Response isnot nothing then
                        using reader as new StreamReader(ex.Response.GetResponseStream(), Encoding.UTF8)
                            HttpContext.Current.Trace.Warn("cloudchat", reader.ReadToEnd())
                        end using
                    end if
                Catch
                End Try

                return Nothing
            Catch ex as Exception
                return Nothing
            End Try
        End Function

        ''' <summary>
        ''' То же, что Send, но с текстом ошибки площадки наружу — только для ?debug=1 на
        ''' странице чата, и только с адресов владельца. Нужно затем, чтобы "Модель не
        ''' ответила" можно было отличить от "неверный ключ" и "кончились деньги", не лазая
        ''' в журнал сервера.
        ''' </summary>
        Public Shared Function Diagnose(question as string) as string
            if string.IsNullOrEmpty(ApiKey()) then
                return "Ключа CloudRuApiKey в appSettings нет — чат выключен."
            end if

            dim lines as new List(Of String)
            lines.Add("Ключ найден, длина " & ApiKeyLength().ToString() & " знаков.")
            lines.Add("Адрес: " & ApiUrl())
            lines.Add("Модель: " & ModelName())
            lines.Add("max_tokens: " & MaxTokens().ToString())
            lines.Add("Включён: " & IsEnabled().ToString())
            lines.Add("Живой поиск гостиниц настроен (хватает любого партнёра): " & ChatHotelSearch.IsEnabled().ToString())
            lines.Add("Поиск дороги настроен (ключ YandexRaspApiKey): " & ChatTransportSearch.IsEnabled().ToString())
            lines.Add("Токен Яндекса задан: " & (Not string.IsNullOrEmpty(ConfigurationManager.AppSettings("YandexTravelOAuthToken"))).ToString())
            lines.Add("Ключи Островка заданы: " & OstrovokApiClient.IsConfigured().ToString())
            lines.Add("Инструмент search_hotels уходит в запросе: " & ChatHotelSearch.IsEnabled().ToString())
            ' Подсказка про настройки — только когда отправка выключена: при включённой она
            ' читается как претензия на ровном месте.
            lines.Add("Отправка найденного письмом настроена: " & ChatMail.IsEnabled().ToString() &
                      If(ChatMail.IsEnabled(), "",
                         " — нужны настройки " & ChatMail.HostAppSettingName & " и " & ChatMail.UserAppSettingName))
            lines.Add("")
            lines.Add("Расшифровка речи (запасной голосовой ввод):")
            lines.Add("  настроена: " & CloudSpeechToText.IsEnabled().ToString())
            lines.Add("  адрес: " & CloudSpeechToText.ApiUrl())
            lines.Add("  модель: " & CloudSpeechToText.ModelName())
            lines.Add("  язык: " & CloudSpeechToText.Language())
            lines.Add("  проверить целиком: послать запись на /voicetotext.ashx?debug=1 —")
            lines.Add("  при отказе ответ площадки придёт в поле detail, в нём и видно причину.")

            if string.IsNullOrEmpty(question) then
                lines.Add("Пробный запрос не отправлялся: добавьте &q=вопрос.")
                return string.Join(Environment.NewLine, lines)
            end if

            dim serializer as new JavaScriptSerializer()
            serializer.MaxJsonLength = Integer.MaxValue

            ' Тело собираем той же BuildBody, что и в бою, — вместе с описанием инструмента.
            ' Это и есть главное, ради чего страница отладки нужна сейчас: по сырому ответу
            ' видно, вернула ли площадка tool_calls, то есть поддерживает ли эта модель
            ' вызов инструментов вообще. Собери тело отдельно — проверка показывала бы не то,
            ' что уходит в бою.
            dim probe as new List(Of Object)
            probe.Add(New Dictionary(Of String, Object) From {{"role", "user"}, {"content", question}})

            dim body as Dictionary(Of String, Object) = BuildBody(probe)

            Try
                dim request as HttpWebRequest = CType(WebRequest.Create(ApiUrl()), HttpWebRequest)
                request.Method = "POST"
                request.ContentType = "application/json"
                request.Accept = "application/json"
                request.Timeout = RequestTimeoutMs
                request.ReadWriteTimeout = RequestTimeoutMs
                request.Headers.Add("Authorization", "Bearer " & ApiKey())

                dim payload as byte() = Encoding.UTF8.GetBytes(serializer.Serialize(body))
                request.ContentLength = payload.Length

                using stream as Stream = request.GetRequestStream()
                    stream.Write(payload, 0, payload.Length)
                end using

                using response as HttpWebResponse = CType(request.GetResponse(), HttpWebResponse)
                    using reader as new StreamReader(response.GetResponseStream(), Encoding.UTF8)
                        dim raw as string = reader.ReadToEnd()
                        lines.Add("Код ответа: " & CInt(response.StatusCode).ToString())
                        lines.Add("Ответ площадки целиком:")
                        lines.Add(raw)
                    end using
                end using
            Catch ex as WebException
                lines.Add("Сетевая ошибка: " & ex.Message)

                Try
                    if ex.Response isnot nothing then
                        using reader as new StreamReader(ex.Response.GetResponseStream(), Encoding.UTF8)
                            lines.Add("Тело ответа:")
                            lines.Add(reader.ReadToEnd())
                        end using
                    end if
                Catch
                End Try
            Catch ex as Exception
                lines.Add("Ошибка: " & ex.Message)
            End Try

            return string.Join(Environment.NewLine, lines)
        End Function

        Private Shared Function DictValue(source as Dictionary(Of String, Object), key as string) as Object
            if source is nothing then
                return Nothing
            end if

            dim value as Object = Nothing

            if source.TryGetValue(key, value) then
                return value
            end if

            return Nothing
        End Function

    End Class

End Namespace
