Imports System
Imports System.Collections.Generic
Imports System.Configuration
Imports System.IO
Imports System.Net
Imports System.Text
Imports System.Web.Script.Serialization

Namespace HotelsApp

    ''' <summary>Что вышло из расшифровки: текст или причина отказа.</summary>
    Public Class SpeechToTextResult
        Public Property Text As String = ""

        ''' <summary>Непустая строка — расшифровать не удалось, и вот почему (для человека).</summary>
        Public Property ErrorMessage As String = ""

        ''' <summary>Ответ площадки целиком. Только для /chat?debug=1, в браузер не уходит.</summary>
        Public Property Detail As String = ""
    End Class

    ''' <summary>
    ''' Расшифровка речи через Cloud.ru (Whisper) — запасной путь голосового ввода.
    '''
    ''' Зачем он нужен, хотя в браузере есть своё распознавание. Web Speech API есть не
    ''' везде: в Firefox его нет вовсе, а на iPhone он достаётся только Safari — все
    ''' прочие браузеры там WebKit в чужой обёртке, и распознавание им не отдают. Там
    ''' страница записывает звук сама (MediaRecorder) и присылает его сюда.
    '''
    ''' Площадка та же и ключ тот же, что у чата (CloudRuApiKey): это соседняя ручка того
    ''' же API. Поэтому отдельной настройки для ключа нет — появится вторая площадка,
    ''' тогда и будет.
    '''
    ''' Форма запроса взята из рабочего примера владельца и повторена дословно:
    ''' multipart/form-data, поле file с самим звуком, рядом поля model, response_format,
    ''' temperature и language. При response_format = "text" ответ приходит простым
    ''' текстом, а не JSON, — поэтому его и не разбираем.
    '''
    ''' Чего в примере НЕ было и чего здесь поэтому нет: ни потоковой передачи, ни
    ''' подсказок (prompt), ни разбивки по времени. Догадываться о форме этих полей
    ''' незачем — то, что проверено, работает.
    ''' </summary>
    Public Class CloudSpeechToText

        ''' <summary>
        ''' Адрес и модель — настройками, как у чата: модели у таких площадок
        ''' переименовываются чаще, чем выкладывается сайт.
        ''' </summary>
        Private Const DefaultApiUrl As String = "https://foundation-models.api.cloud.ru/v1/audio/transcriptions"
        Private Const DefaultModel As String = "openai/whisper-large-v3"

        ''' <summary>
        ''' Язык распознавания. "ru" — как в примере. Без него Whisper определяет язык сам,
        ''' и на коротких записях ошибается: "Сочи" он может услышать как английское слово.
        ''' </summary>
        Private Const DefaultLanguage As String = "ru"

        ''' <summary>
        ''' temperature как в примере. У Whisper это не "фантазия", а порог, при котором он
        ''' пересобирает кусок заново, если не уверен.
        ''' </summary>
        Private Const DefaultTemperature As String = "0.5"

        ''' <summary>
        ''' Расшифровка минутной записи идёт секунды, но сеть бывает медленной, а запись —
        ''' длинной. Потолок тот же, что у чата.
        ''' </summary>
        Private Const RequestTimeoutMs As Integer = 120000

        Public Const ApiUrlAppSettingName As String = "CloudRuSpeechUrl"
        Public Const ModelAppSettingName As String = "CloudRuSpeechModel"
        Public Const LanguageAppSettingName As String = "CloudRuSpeechLanguage"

        ''' <summary>Настроена ли расшифровка. Ключ общий с чатом.</summary>
        Public Shared Function IsEnabled() as boolean
            return CloudChatAgent.ApiKey().Length > 0
        End Function

        Public Shared Function ApiUrl() as string
            return SettingOrDefault(ApiUrlAppSettingName, DefaultApiUrl)
        End Function

        Public Shared Function ModelName() as string
            return SettingOrDefault(ModelAppSettingName, DefaultModel)
        End Function

        Public Shared Function Language() as string
            return SettingOrDefault(LanguageAppSettingName, DefaultLanguage)
        End Function

        Private Shared Function SettingOrDefault(name as string, fallback as string) as string
            dim value as string = ConfigurationManager.AppSettings(name)

            if string.IsNullOrEmpty(value) then
                return fallback
            end if

            return value.Trim()
        End Function

        ''' <summary>
        ''' Расшифровать запись. audio — то, что прислал браузер; contentType — его же
        ''' объявленный тип ("audio/webm", "audio/mp4" и т.п.).
        '''
        ''' Имя файла собирается по типу: Whisper узнаёт формат и по нему тоже, и
        ''' присылать webm под именем audio.mp3 — верный способ получить отказ.
        '''
        ''' Никогда не бросает исключение: беда возвращается в ErrorMessage.
        ''' </summary>
        Public Shared Function Transcribe(audio as byte(), contentType as string) as SpeechToTextResult
            dim outcome as new SpeechToTextResult()

            if audio is nothing orelse audio.Length = 0 then
                outcome.ErrorMessage = "Пустая запись."
                return outcome
            end if

            if not IsEnabled() then
                outcome.ErrorMessage = "Расшифровка речи не настроена."
                return outcome
            end if

            dim mime as string = CleanContentType(contentType)

            Try
                dim boundary as string = "----hotel24" & Guid.NewGuid().ToString("N")
                dim body as byte() = BuildMultipart(boundary, audio, mime)

                dim request as HttpWebRequest = CType(WebRequest.Create(ApiUrl()), HttpWebRequest)
                request.Method = "POST"
                request.ContentType = "multipart/form-data; boundary=" & boundary
                request.Timeout = RequestTimeoutMs
                request.ReadWriteTimeout = RequestTimeoutMs
                request.Headers.Add("Authorization", "Bearer " & CloudChatAgent.ApiKey())
                request.ContentLength = body.Length

                using stream as Stream = request.GetRequestStream()
                    stream.Write(body, 0, body.Length)
                end using

                using response as HttpWebResponse = CType(request.GetResponse(), HttpWebResponse)
                    using reader as new StreamReader(response.GetResponseStream(), Encoding.UTF8)
                        dim raw as string = reader.ReadToEnd()

                        outcome.Detail = raw
                        outcome.Text = ExtractText(raw, outcome)

                        if outcome.Text.Length = 0 then
                            outcome.ErrorMessage = "Ничего не расслышал."
                        end if

                        return outcome
                    end using
                end using
            Catch ex as WebException
                ' Текст отказа площадки кладём в Detail: в браузер он не уходит, но на
                ' /chat?debug=1 по нему сразу видно, чем именно она недовольна — чаще
                ' всего это неподходящий формат записи или кончившиеся деньги.
                outcome.Detail = ReadErrorBody(ex)
                outcome.ErrorMessage = "Служба расшифровки не ответила."
                return outcome
            Catch ex as Exception
                outcome.Detail = ex.Message
                outcome.ErrorMessage = "Не удалось расшифровать запись."
                return outcome
            End Try
        End Function

        ''' <summary>
        ''' Тело multipart собираем байтами, а не строкой: внутри звук, и любая попытка
        ''' пропустить его через String испортит байты необратимо.
        ''' </summary>
        Private Shared Function BuildMultipart(boundary as string, audio as byte(), mime as string) as byte()
            dim head as new StringBuilder()

            head.Append(Field(boundary, "model", ModelName()))
            head.Append(Field(boundary, "response_format", "text"))
            head.Append(Field(boundary, "temperature", DefaultTemperature))
            head.Append(Field(boundary, "language", Language()))

            head.Append("--").Append(boundary).Append(vbCrLf)
            head.Append("Content-Disposition: form-data; name=""file""; filename=""")
            head.Append(FileName(mime)).Append("""").Append(vbCrLf)
            head.Append("Content-Type: ").Append(mime).Append(vbCrLf).Append(vbCrLf)

            dim headBytes as byte() = Encoding.UTF8.GetBytes(head.ToString())
            dim tailBytes as byte() = Encoding.UTF8.GetBytes(vbCrLf & "--" & boundary & "--" & vbCrLf)

            dim all as byte() = New Byte(headBytes.Length + audio.Length + tailBytes.Length - 1) {}

            Buffer.BlockCopy(headBytes, 0, all, 0, headBytes.Length)
            Buffer.BlockCopy(audio, 0, all, headBytes.Length, audio.Length)
            Buffer.BlockCopy(tailBytes, 0, all, headBytes.Length + audio.Length, tailBytes.Length)

            return all
        End Function

        Private Shared Function Field(boundary as string, name as string, value as string) as string
            return "--" & boundary & vbCrLf &
                   "Content-Disposition: form-data; name=""" & name & """" & vbCrLf & vbCrLf &
                   value & vbCrLf
        End Function

        ''' <summary>
        ''' Тип записи от браузера. Приходит с довеском ("audio/webm;codecs=opus") — его
        ''' отрезаем, в заголовке части он ни к чему. Чужую строку в заголовок пускаем
        ''' только разобранной: перевод строки в ней означал бы подделку всего запроса.
        ''' </summary>
        Private Shared Function CleanContentType(contentType as string) as string
            dim value as string = if(contentType, "").Trim()

            dim cut as integer = value.IndexOf(";"c)
            if cut >= 0 then
                value = value.Substring(0, cut).Trim()
            end if

            dim allowed as new List(Of String)(New String() {
                "audio/webm", "audio/ogg", "audio/mp4", "audio/mpeg", "audio/mp3",
                "audio/wav", "audio/x-wav", "audio/aac", "audio/flac", "audio/m4a"})

            for each known as string in allowed
                if string.Equals(known, value, StringComparison.OrdinalIgnoreCase) then
                    return known
                end if
            next

            ' Непонятный или подделанный тип — говорим то, что вернее всего: webm отдают
            ' Chrome и Firefox, то есть подавляющее большинство записей.
            return "audio/webm"
        End Function

        ''' <summary>Имя файла по типу: Whisper узнаёт формат и по расширению.</summary>
        Private Shared Function FileName(mime as string) as string
            select case mime.ToLowerInvariant()
                case "audio/ogg"
                    return "audio.ogg"
                case "audio/mp4", "audio/m4a", "audio/aac"
                    return "audio.m4a"
                case "audio/mpeg", "audio/mp3"
                    return "audio.mp3"
                case "audio/wav", "audio/x-wav"
                    return "audio.wav"
                case "audio/flac"
                    return "audio.flac"
                case else
                    return "audio.webm"
            end select
        End Function

        ''' <summary>
        ''' Достать расшифровку из ответа.
        '''
        ''' response_format = "text" мы просим, но площадка на него НЕ смотрит и отвечает
        ''' JSON: {"text":" Тест. Тест.","usage":{"type":"duration","seconds":8}}. Это не
        ''' догадка — ровно такой ответ пришёл на первой живой проверке с айфона, и до
        ''' этой правки он целиком попадал в поле ввода и уходил модели.
        '''
        ''' Поэтому: похоже на JSON — разбираем и берём поле text; не похоже или не
        ''' разобралось — считаем простым текстом. Так работает и то, и другое, и
        ''' переставшая однажды отвечать JSON площадка ничего не сломает.
        ''' </summary>
        Private Shared Function ExtractText(raw as string, outcome as SpeechToTextResult) as string
            if string.IsNullOrEmpty(raw) then
                return ""
            end if

            dim value as string = raw.Trim()

            if value.StartsWith("{") then
                Try
                    dim serializer as new JavaScriptSerializer()
                    dim parsed as Dictionary(Of String, Object) =
                        TryCast(serializer.Deserialize(Of Dictionary(Of String, Object))(value),
                                Dictionary(Of String, Object))

                    if parsed isnot nothing then
                        ' Отказ, пришедший с кодом 200: такое у площадок бывает, и
                        ' принять его за расшифровку значило бы положить текст ошибки
                        ' человеку в поле ввода.
                        if parsed.ContainsKey("error") then
                            outcome.ErrorMessage = "Служба расшифровки вернула ошибку."
                            return ""
                        end if

                        if parsed.ContainsKey("text") then
                            return CleanText(Convert.ToString(parsed("text")))
                        end if
                    end if
                Catch
                    ' Не разобралось — ниже возьмём как простой текст.
                End Try
            end if

            return CleanText(value)
        End Function

        ''' <summary>
        ''' Лишние пробелы и переводы строк убираем: в поле ввода они не нужны. Whisper
        ''' к тому же начинает расшифровку с пробела.
        ''' </summary>
        Private Shared Function CleanText(raw as string) as string
            if string.IsNullOrEmpty(raw) then
                return ""
            end if

            dim value as string = raw.Replace(vbCr, " ").Replace(vbLf, " ").Trim()

            while value.IndexOf("  ") >= 0
                value = value.Replace("  ", " ")
            end while

            return value
        End Function

        Private Shared Function ReadErrorBody(ex as WebException) as string
            Try
                if ex.Response is nothing then
                    return ex.Message
                end if

                using reader as new StreamReader(ex.Response.GetResponseStream(), Encoding.UTF8)
                    return reader.ReadToEnd()
                end using
            Catch
                return ex.Message
            End Try
        End Function
    End Class

End Namespace
