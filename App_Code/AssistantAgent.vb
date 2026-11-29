Imports System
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

    ''' <summary>
    ''' Одно сообщение переписки с помощником. Role — "user" или "assistant".
    ''' </summary>
    Public Class AssistantMessage
        Public Property Role As String = "user"
        Public Property Text As String = ""
    End Class

    ''' <summary>
    ''' Ответ помощника: текст реплики и гостиницы, которые он нашёл через поиск. Карточки
    ''' рисует браузер по этому списку — в текст реплики они не входят, чтобы модель не
    ''' переписывала названия и цены своими словами.
    ''' </summary>
    Public Class AssistantAnswer
        Public Property Reply As String = ""
        Public Property Hotels As New List(Of BigDataHotel)
        Public Property CityName As String = ""
        Public Property CityUrl As String = ""
        Public Property CityId As Integer = 0
        Public Property ErrorMessage As String = ""
    End Class

    ''' <summary>
    ''' Помощник по подбору гостиницы: посетитель пишет словами ("номер в Сочи у моря на
    ''' выходные до 5 тысяч"), помощник разбирает запрос и подбирает по НАШЕЙ выдаче.
    '''
    ''' Устройство. Это обычный цикл работы с инструментом (tool use) поверх Messages API
    ''' Claude: модель получает описание одного инструмента search_hotels, решает, с какими
    ''' параметрами его позвать, мы выполняем поиск по своей базе тем же
    ''' HotelsDb.SearchLandingHotelsPage, которым считается страница города, и возвращаем
    ''' результат модели. Она отвечает человеку словами, а карточки гостиниц браузер рисует
    ''' сам по списку, который вернул поиск.
    '''
    ''' Почему именно так, а не "модель сама знает отели": своей выдачей мы отвечаем за цены и
    ''' наличие ссылок, а выдуманные моделью гостиницы были бы ложью в чистом виде. Поэтому в
    ''' системной подсказке прямо запрещено называть гостиницы, которых нет в ответе
    ''' инструмента.
    '''
    ''' Ключ API живёт только на сервере (web.config, appSettings AnthropicApiKey — на боевом
    ''' сервере раздел зашифрован). В браузер уходит только текст переписки.
    '''
    ''' Нет ключа — помощник выключен целиком: обработчик отвечает отказом, а кнопка в разметке
    ''' не выводится вовсе (см. IsEnabled).
    '''
    ''' Вызов сетевой и небыстрый, поэтому идёт отдельным запросом из браузера
    ''' (Assistant.ashx), а не в рендере страницы.
    ''' </summary>
    Public Class AssistantAgent

        Private Const ApiUrl As String = "https://api.anthropic.com/v1/messages"
        Private Const ApiVersion As String = "2023-06-01"

        ''' <summary>Модель по умолчанию. Меняется в web.config (AnthropicModel) без правки кода.</summary>
        Private Const DefaultModel As String = "claude-opus-5-5"

        ''' <summary>
        ''' Потолок ответа в токенах. Не маленький намеренно: у этой модели рассуждение всегда
        ''' включено и считается в тот же max_tokens, и при тесном потолке ответ обрывается на
        ''' середине мысли.
        ''' </summary>
        Private Const DefaultMaxTokens As Integer = 8000

        ''' <summary>
        ''' Глубина рассуждения. Для чата-подборщика низкая: задача простая, а каждый уровень
        ''' выше — это и деньги, и ожидание в живом разговоре.
        ''' </summary>
        Private Const DefaultEffort As String = "low"

        ''' <summary>Сколько раз подряд модель может позвать инструмент за один ответ.</summary>
        Private Const MaxToolRounds As Integer = 3

        ''' <summary>Сколько гостиниц отдаём модели и показываем карточками.</summary>
        Private Const HotelsPerAnswer As Integer = 6

        ''' <summary>Радиус поиска по умолчанию, км — как у городского лендинга.</summary>
        Private Const DefaultRadiusKm As Double = 10

        Private Const RequestTimeoutMs As Integer = 60000

        ''' <summary>
        ''' Ключ API из web.config. "" — помощника на сайте нет. Управляющие символы срезаем:
        ''' ключ, вставленный с переносом строки, иначе уронил бы заголовок запроса (та же
        ''' грабля, что с токеном Яндекса).
        ''' </summary>
        Public Shared Function ApiKey() as string
            dim raw as string = ConfigurationManager.AppSettings("AnthropicApiKey")
            if string.IsNullOrEmpty(raw) then
                return ""
            end if
            return New String(raw.Where(Function(c) Not Char.IsControl(c)).ToArray()).Trim()
        End Function

        ''' <summary>
        ''' Включён ли помощник. Ключа нет — выключен. Отдельный выключатель AssistantEnabled
        ''' = "false" позволяет погасить его, не трогая ключ (например, если счёт за месяц
        ''' оказался больше ожидаемого).
        ''' </summary>
        Public Shared Function IsEnabled() as boolean
            if string.IsNullOrEmpty(ApiKey()) then
                return false
            end if

            dim flag as string = ConfigurationManager.AppSettings("AssistantEnabled")
            if not string.IsNullOrEmpty(flag) andalso flag.Trim().ToLowerInvariant() = "false" then
                return false
            end if

            return true
        End Function

        Private Shared Function ModelName() as string
            dim value as string = ConfigurationManager.AppSettings("AnthropicModel")
            if string.IsNullOrEmpty(value) then
                return DefaultModel
            end if
            return value.Trim()
        End Function

        Private Shared Function EffortLevel() as string
            dim value as string = ConfigurationManager.AppSettings("AssistantEffort")
            if string.IsNullOrEmpty(value) then
                return DefaultEffort
            end if
            return value.Trim().ToLowerInvariant()
        End Function

        ''' <summary>
        ''' Системная подсказка. Правила тут не для красоты: модель, оставленную без них, тянет
        ''' отвечать "общими знаниями" — называть гостиницы, которых у нас нет, и сочинять цены.
        ''' </summary>
        Private Shared Function SystemPrompt() as string
            dim today as string = DateTime.Today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)

            dim sb as new StringBuilder()
            sb.Append("Ты — помощник по подбору гостиницы на сайте hotel24.ru. ")
            sb.Append("Отвечай по-русски, коротко и по делу, без воды и без списков из пяти пунктов там, где хватит одной фразы.")
            sb.Append(vbLf & vbLf)
            sb.Append("Сегодня ").Append(today).Append(".")
            sb.Append(vbLf & vbLf)
            sb.Append("Главное правило: гостиницы ты называешь ТОЛЬКО те, что вернул инструмент search_hotels. ")
            sb.Append("Ни одного названия, ни одной цены, ни одного адреса из головы — у сайта своя база, и выдуманный отель это обман посетителя. ")
            sb.Append("Инструмент ничего не вернул — так и скажи, и предложи поменять город, даты или цену.")
            sb.Append(vbLf & vbLf)
            sb.Append("Как работать. Понял город — зови search_hotels. Город не назван — спроси его одной фразой, не устраивай анкету. ")
            sb.Append("Даты, число гостей и цену спрашивай только если человек сам о них заговорил или без них не обойтись: ")
            sb.Append("искать можно и без дат.")
            sb.Append(vbLf & vbLf)
            sb.Append("Карточки найденных гостиниц сайт покажет сам, под твоим ответом. ")
            sb.Append("Поэтому не перечисляй их списком и не повторяй цены — скажи одной-двумя фразами, что нашлось и чем эти варианты отличаются.")
            sb.Append(vbLf & vbLf)
            sb.Append("О постороннем — о погоде, визах, билетах, политике — вежливо скажи, что помогаешь только с жильём.")

            return sb.ToString()
        End Function

        ''' <summary>
        ''' Описание инструмента для модели. Названия полей совпадают с тем, что принимает наш
        ''' поиск, чтобы между моделью и базой не было ещё одного слоя перевода.
        ''' </summary>
        Private Shared Function SearchToolDefinition() as Dictionary(Of String, Object)
            dim cityField as new Dictionary(Of String, Object)
            cityField("type") = "string"
            cityField("description") = "Город по-русски, в именительном падеже: Москва, Сочи, Казань."

            dim checkInField as new Dictionary(Of String, Object)
            checkInField("type") = "string"
            checkInField("description") = "Дата заезда в виде ГГГГ-ММ-ДД. Не называли — не передавай."

            dim checkOutField as new Dictionary(Of String, Object)
            checkOutField("type") = "string"
            checkOutField("description") = "Дата выезда в виде ГГГГ-ММ-ДД."

            dim adultsField as new Dictionary(Of String, Object)
            adultsField("type") = "integer"
            adultsField("description") = "Сколько взрослых. По умолчанию 2."

            dim priceMaxField as new Dictionary(Of String, Object)
            priceMaxField("type") = "number"
            priceMaxField("description") = "Потолок цены за ночь в рублях."

            dim priceMinField as new Dictionary(Of String, Object)
            priceMinField("type") = "number"
            priceMinField("description") = "Нижняя граница цены за ночь в рублях."

            dim starsItem as new Dictionary(Of String, Object)
            starsItem("type") = "integer"

            dim starsField as new Dictionary(Of String, Object)
            starsField("type") = "array"
            starsField("items") = starsItem
            starsField("description") = "Нужные звёзды, например [4,5]. Не называли — не передавай."

            dim properties as new Dictionary(Of String, Object)
            properties("city") = cityField
            properties("checkin") = checkInField
            properties("checkout") = checkOutField
            properties("adults") = adultsField
            properties("price_max") = priceMaxField
            properties("price_min") = priceMinField
            properties("stars") = starsField

            dim schema as new Dictionary(Of String, Object)
            schema("type") = "object"
            schema("properties") = properties
            schema("required") = New String() {"city"}

            dim tool as new Dictionary(Of String, Object)
            tool("name") = "search_hotels"
            tool("description") = "Поиск гостиниц по базе hotel24.ru. Возвращает до " &
                HotelsPerAnswer & " вариантов с названием, ценой за ночь, звёздами и оценкой."
            tool("input_schema") = schema

            return tool
        End Function

        ''' <summary>
        ''' Главный вход: переписка на входе, реплика и найденные гостиницы на выходе.
        '''
        ''' Цикл простой: спросили модель — если она просит инструмент, выполнили и спросили
        ''' снова, и так не больше MaxToolRounds раз. Ограничение не теоретическое: без него
        ''' зацикленный вызов инструмента стоил бы денег и держал бы запрос до таймаута.
        ''' </summary>
        Public Shared Function Answer(history as List(Of AssistantMessage)) as AssistantAnswer
            dim outcome as new AssistantAnswer()

            if not IsEnabled() then
                outcome.ErrorMessage = "Помощник сейчас недоступен."
                return outcome
            end if

            if history is nothing orelse history.Count = 0 then
                outcome.ErrorMessage = "Пустой запрос."
                return outcome
            end if

            dim messages as new List(Of Object)
            for each item as AssistantMessage in history
                if item is nothing orelse string.IsNullOrEmpty(item.Text) then
                    continue for
                end if

                dim role as string = if(item.Role = "assistant", "assistant", "user")
                dim message as new Dictionary(Of String, Object)
                message("role") = role
                message("content") = item.Text
                messages.Add(message)
            next

            if messages.Count = 0 then
                outcome.ErrorMessage = "Пустой запрос."
                return outcome
            end if

            dim serializer as new JavaScriptSerializer()
            serializer.MaxJsonLength = Integer.MaxValue

            for roundIndex as integer = 1 to MaxToolRounds
                dim response as Dictionary(Of String, Object) = CallClaude(messages, serializer)
                if response is nothing then
                    outcome.ErrorMessage = "Не удалось связаться с помощником. Попробуйте ещё раз."
                    return outcome
                end if

                dim contentBlocks as ArrayList = TryCast(DictValue(response, "content"), ArrayList)
                dim stopReason as string = Convert.ToString(DictValue(response, "stop_reason"))

                ' Отказ модели по соображениям безопасности приходит с кодом 200 и этим
                ' stop_reason — ответ при этом пустой, поэтому проверяем до разбора содержимого.
                if stopReason = "refusal" then
                    outcome.Reply = "Не могу помочь с этим запросом. Спросите про подбор жилья."
                    return outcome
                end if

                dim toolCalls as new List(Of Dictionary(Of String, Object))
                dim replyText as new StringBuilder()

                if contentBlocks isnot nothing then
                    for each rawBlock as Object in contentBlocks
                        dim block = TryCast(rawBlock, Dictionary(Of String, Object))
                        if block is nothing then
                            continue for
                        end if

                        dim blockType as string = Convert.ToString(DictValue(block, "type"))
                        if blockType = "text" then
                            dim text as string = Convert.ToString(DictValue(block, "text"))
                            if not string.IsNullOrEmpty(text) then
                                if replyText.Length > 0 then
                                    replyText.Append(vbLf)
                                end if
                                replyText.Append(text)
                            end if
                        elseif blockType = "tool_use" then
                            toolCalls.Add(block)
                        end if
                    next
                end if

                if toolCalls.Count = 0 orelse stopReason <> "tool_use" then
                    outcome.Reply = replyText.ToString().Trim()
                    if string.IsNullOrEmpty(outcome.Reply) then
                        outcome.Reply = "Уточните, пожалуйста, город — и я подберу."
                    end if
                    return outcome
                end if

                ' Ответ модели возвращаем в переписку как есть: блоки tool_use должны прийти
                ' обратно ровно теми же, иначе API не свяжет результат с вызовом.
                dim assistantTurn as new Dictionary(Of String, Object)
                assistantTurn("role") = "assistant"
                assistantTurn("content") = DictValue(response, "content")
                messages.Add(assistantTurn)

                dim resultBlocks as new List(Of Object)
                for each toolCall as Dictionary(Of String, Object) in toolCalls
                    dim toolResult as new Dictionary(Of String, Object)
                    toolResult("type") = "tool_result"
                    toolResult("tool_use_id") = DictValue(toolCall, "id")
                    toolResult("content") = RunSearchTool(toolCall, outcome, serializer)
                    resultBlocks.Add(toolResult)
                next

                ' Все результаты — одним сообщением: раздельными сообщениями API считает, что
                ' параллельные вызовы не поддерживаются, и перестаёт их делать.
                dim userTurn as new Dictionary(Of String, Object)
                userTurn("role") = "user"
                userTurn("content") = resultBlocks
                messages.Add(userTurn)
            next

            outcome.Reply = "Не получилось подобрать с первого раза. Напишите город и примерную цену."
            return outcome
        End Function

        ''' <summary>
        ''' Выполнение search_hotels: город по названию → его координаты → обычный поиск по
        ''' базе (та же процедура, что считает страницу города). Модели возвращаем компактный
        ''' JSON, а найденные гостиницы кладём в ответ — из них браузер нарисует карточки.
        '''
        ''' Текст ошибки тоже уходит модели: пусть лучше скажет человеку "такого города не
        ''' нашлось", чем промолчит.
        ''' </summary>
        Private Shared Function RunSearchTool(toolCall as Dictionary(Of String, Object),
                                               outcome as AssistantAnswer,
                                               serializer as JavaScriptSerializer) as string
            dim input = TryCast(DictValue(toolCall, "input"), Dictionary(Of String, Object))
            if input is nothing then
                return "{""error"": ""Не переданы параметры поиска.""}"
            end if

            dim cityName as string = Convert.ToString(DictValue(input, "city")).Trim()
            if cityName.Length < 2 then
                return "{""error"": ""Не указан город.""}"
            end if

            Try
                dim cities = HotelsDb.FindCitiesByNamePrefix(cityName, 1)
                if cities is nothing orelse cities.Count = 0 then
                    return "{""error"": ""Город не найден в справочнике.""}"
                end if

                dim city = cities(0)
                dim center as GeoPoint = HotelsDb.GetCityCenter(city.CityId)
                if center is nothing then
                    return "{""error"": ""У города нет координат.""}"
                end if

                dim priceMin as double? = ReadNullableDouble(input, "price_min")
                dim priceMax as double? = ReadNullableDouble(input, "price_max")
                dim starsCsv as string = ReadStarsCsv(input)

                dim result as LandingSearchResult = HotelsDb.SearchLandingHotelsPage(
                    center.Latitude, center.Longitude, DefaultRadiusKm, city.CityId,
                    starsCsv, "", "", priceMin, priceMax, CType(Nothing, Double?),
                    CType(Nothing, Integer?), "rating_desc", 1, HotelsPerAnswer)

                if result is nothing orelse result.PageItems is nothing orelse result.PageItems.Count = 0 then
                    return "{""found"": 0, ""note"": ""По этим условиям ничего нет.""}"
                end if

                outcome.Hotels = result.PageItems
                outcome.CityName = city.CityName
                outcome.CityUrl = city.CityUrl
                outcome.CityId = city.CityId

                dim items as new List(Of Object)
                for each hotel as BigDataHotel in result.PageItems
                    dim row as new Dictionary(Of String, Object)
                    row("name") = hotel.Name
                    row("stars") = hotel.Stars
                    if hotel.Rating.HasValue then
                        row("rating") = Math.Round(hotel.Rating.Value, 1)
                    end if
                    if hotel.Price.HasValue then
                        row("price_rub") = CInt(Math.Round(hotel.Price.Value))
                    end if
                    if hotel.DistanceKm.HasValue then
                        row("distance_km") = Math.Round(hotel.DistanceKm.Value, 1)
                    end if
                    row("type") = hotel.TypeHotel
                    items.Add(row)
                next

                dim payload as new Dictionary(Of String, Object)
                payload("city") = city.CityName
                payload("found") = result.TotalCount
                payload("hotels") = items

                return serializer.Serialize(payload)
            Catch ex as Exception
                return "{""error"": ""Поиск временно недоступен.""}"
            End Try
        End Function

        Private Shared Function ReadNullableDouble(input as Dictionary(Of String, Object), key as string) as double?
            dim raw as Object = DictValue(input, key)
            if raw is nothing then
                return Nothing
            end if

            dim value as double
            if double.TryParse(Convert.ToString(raw, CultureInfo.InvariantCulture),
                               NumberStyles.Float, CultureInfo.InvariantCulture, value) then
                if value > 0 then
                    return value
                end if
            end if
            return Nothing
        End Function

        ''' <summary>Звёзды списком чисел → "4,5", как их ждёт процедура поиска.</summary>
        Private Shared Function ReadStarsCsv(input as Dictionary(Of String, Object)) as string
            dim raw = TryCast(DictValue(input, "stars"), ArrayList)
            if raw is nothing orelse raw.Count = 0 then
                return ""
            end if

            dim parts as new List(Of String)
            for each item as Object in raw
                dim star as integer
                if integer.TryParse(Convert.ToString(item, CultureInfo.InvariantCulture), star) then
                    if star >= 1 andalso star <= 5 then
                        parts.Add(star.ToString(CultureInfo.InvariantCulture))
                    end if
                end if
            next

            return string.Join(",", parts)
        End Function

        ''' <summary>
        ''' Один запрос к Messages API. Инструмент и системная подсказка передаются на каждом
        ''' круге — они и есть неизменная часть запроса, по которой работает кэш подсказки.
        ''' </summary>
        Private Shared Function CallClaude(messages as List(Of Object),
                                            serializer as JavaScriptSerializer) as Dictionary(Of String, Object)
            dim systemBlock as new Dictionary(Of String, Object)
            systemBlock("type") = "text"
            systemBlock("text") = SystemPrompt()
            systemBlock("cache_control") = New Dictionary(Of String, Object) From {{"type", "ephemeral"}}

            dim outputConfig as new Dictionary(Of String, Object)
            outputConfig("effort") = EffortLevel()

            dim body as new Dictionary(Of String, Object)
            body("model") = ModelName()
            body("max_tokens") = DefaultMaxTokens
            body("system") = New Object() {systemBlock}
            body("tools") = New Object() {SearchToolDefinition()}
            body("output_config") = outputConfig
            body("messages") = messages

            dim json as string = serializer.Serialize(body)

            Try
                dim request as HttpWebRequest = CType(WebRequest.Create(ApiUrl), HttpWebRequest)
                request.Method = "POST"
                request.ContentType = "application/json"
                request.Accept = "application/json"
                request.Timeout = RequestTimeoutMs
                request.ReadWriteTimeout = RequestTimeoutMs
                request.Headers.Add("x-api-key", ApiKey())
                request.Headers.Add("anthropic-version", ApiVersion)

                dim payload as byte() = Encoding.UTF8.GetBytes(json)
                request.ContentLength = payload.Length
                using stream as Stream = request.GetRequestStream()
                    stream.Write(payload, 0, payload.Length)
                end using

                using response as HttpWebResponse = CType(request.GetResponse(), HttpWebResponse)
                    using reader as new StreamReader(response.GetResponseStream(), Encoding.UTF8)
                        dim text as string = reader.ReadToEnd()
                        return TryCast(serializer.Deserialize(Of Dictionary(Of String, Object))(text),
                                       Dictionary(Of String, Object))
                    end using
                end using
            Catch ex as WebException
                ' Текст ошибки API содержательный (неверный ключ, лимит, кончились деньги), но
                ' посетителю его показывать нельзя — пишем в трассировку и отвечаем общим
                ' отказом выше по стеку.
                Try
                    if ex.Response isnot nothing then
                        using reader as new StreamReader(ex.Response.GetResponseStream(), Encoding.UTF8)
                            HttpContext.Current.Trace.Warn("assistant", reader.ReadToEnd())
                        end using
                    end if
                Catch
                End Try
                return Nothing
            Catch ex as Exception
                return Nothing
            End Try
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
