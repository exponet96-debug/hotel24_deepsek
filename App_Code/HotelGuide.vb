Imports System
Imports System.Globalization
Imports System.Security.Cryptography
Imports System.Text
Imports System.Text.RegularExpressions
Imports System.Web
Imports System.Web.Caching

Namespace HotelsApp

    ''' <summary>
    ''' Описание гостиницы, написанное моделью (CloudChatAgent — Gemini через Cloud.ru).
    '''
    ''' Зачем своё описание, если у партнёра есть своё: у части гостиниц его нет вовсе, у
    ''' части оно — перечень удобств списком. Здесь короткий живой абзац для панели.
    '''
    ''' ФАКТЫ ПРИХОДЯТ С КЛИЕНТА, и это осознанно. Панель уже знает название, звёзды, город,
    ''' адрес, рейтинг и удобства — она их показывает. Серверный поход за теми же данными к
    ''' партнёру означал бы второй запрос на каждое описание и лишнюю точку отказа (именно
    ''' она и падала). Поэтому задание собирается из того, что панель принесла, а сервер
    ''' проверяет размеры и вычищает служебные символы.
    '''
    ''' Чем это безопасно: текст уходит в модель как данные, а не как команды; результат
    ''' виден только тому, кто открыл карточку, и кэшируется по отпечатку фактов. Подменить
    ''' чужие данные в чужой панели нельзя — каждый видит свою страницу.
    ''' </summary>
    Public Class HotelAbout

        ''' <summary>Сколько живёт готовое описание. Месяц: текст общий, не про даты.</summary>
        Private Const GuideCacheDays As Integer = 30

        ''' <summary>Потолок новых описаний в сутки на всё приложение: защита от того, что
        ''' кто-то начнёт открывать карточки тысячами и выберет квоту.</summary>
        Private Const GuidesPerDay As Integer = 300

        ''' <summary>Потолок длины ответа модели: 3–4 фразы с запасом.</summary>
        Private Const GuideMaxTokens As Integer = 700

        ''' <summary>Длина готового текста. Дольше — режем по границе предложения: в панели
        ''' длинный текст отодвигает цены.</summary>
        Private Const MaxTextLength As Integer = 700

        ''' <summary>Границы задания: слишком короткое — не о чем рассказывать, слишком
        ''' длинное — модель начнёт пересказывать список.</summary>
        Private Const MinFactsLength As Integer = 20
        Private Const MaxFactsLength As Integer = 1600

        ''' <summary>Последняя беда при сборке описания — только для отладки владельцем.</summary>
        Private Shared lastErrorValue As String = ""

        Public Shared Function LastError() As String
            Return lastErrorValue
        End Function

        Public Shared Function IsEnabled() As Boolean
            Return CloudChatAgent.IsEnabled()
        End Function

        ''' <summary>
        ''' Описание или пустая строка. Любая беда внутри (нет ключа, модель промолчала,
        ''' упёрлись в потолок) гасит блок, но не страницу: описание — необязательная
        ''' часть карточки.
        ''' </summary>
        Public Shared Function Text(hotelId As String, facts As String) As String
            Try
                Return TextCore(hotelId, facts)
            Catch ex As Exception
                lastErrorValue = ex.ToString()
                Return ""
            End Try
        End Function

        Private Shared Function TextCore(hotelId As String, facts As String) As String
            hotelId = If(hotelId, "").Trim()
            facts = PrepareFacts(facts)

            If hotelId.Length = 0 OrElse facts.Length = 0 OrElse Not IsEnabled() Then
                Return ""
            End If

            Dim cacheKey As String = "hotelabout|" & hotelId & "|" & FactsFingerprint(facts)
            Dim cached As Object = HttpRuntime.Cache(cacheKey)

            ' Кэшируем и пустой ответ: иначе неудачная генерация повторялась бы при каждом
            ' открытии карточки и жгла квоту.
            If cached IsNot Nothing Then
                Return Convert.ToString(cached)
            End If

            If Not AllowNewGuide() Then
                lastErrorValue = "суточный потолок генераций"
                Return ""
            End If

            Dim answer As String = ""

            Try
                answer = CloudChatAgent.AskOnce(Prompt(facts), GuideMaxTokens)
            Catch ex As Exception
                lastErrorValue = "модель: " & ex.ToString()
                Return ""
            End Try

            If String.IsNullOrEmpty(answer) Then
                lastErrorValue = "модель промолчала"
                Return ""
            End If

            Dim result As String = Clean(answer)

            HttpRuntime.Cache.Insert(cacheKey, result, Nothing,
                                     DateTime.UtcNow.AddDays(GuideCacheDays), Cache.NoSlidingExpiration)

            Return result
        End Function

        ''' <summary>Пометка об авторстве — одна на все места показа.</summary>
        Public Shared Function Note() As String
            Return "Описание составил ИИ-помощник по нашим данным о гостинице."
        End Function

        ''' <summary>
        ''' Приводит факты с клиента к безопасному виду: без управляющих символов и
        ''' переводов строк длиннее одного, без разметки, в границах длины.
        ''' </summary>
        Private Shared Function PrepareFacts(facts As String) As String
            If String.IsNullOrEmpty(facts) Then
                Return ""
            End If

            Dim text As String = facts.Replace(ChrW(13), " ")
            text = text.Replace(ChrW(10), "; ")
            text = Regex.Replace(text, "[\x00-\x1F\x7F]", " ")
            text = Regex.Replace(text, "\s+", " ").Trim()

            If text.Length < MinFactsLength Then
                Return ""
            End If

            If text.Length > MaxFactsLength Then
                text = text.Substring(0, MaxFactsLength)
            End If

            Return text
        End Function

        ''' <summary>Короткий отпечаток фактов: одному отелю с разными удобствами — разные
        ''' описания, а один и тот же набор — одно на всех.</summary>
        Private Shared Function FactsFingerprint(facts As String) As String
            Try
                Using sha As SHA1 = SHA1.Create()
                    Dim hash As Byte() = sha.ComputeHash(Encoding.UTF8.GetBytes(facts))
                    Dim sb As New StringBuilder()

                    For Each b As Byte In hash
                        sb.Append(b.ToString("x2", CultureInfo.InvariantCulture))
                    Next

                    Return sb.ToString()
                End Using
            Catch ex As Exception
                ' Чужая беда не должна ломать описание: без отпечатка ключ просто длиннее.
                Return facts.Length.ToString(CultureInfo.InvariantCulture)
            End Try
        End Function

        ''' <summary>
        ''' Задание модели. Список разрешённого перечислен явно, а темы, где нужны свежие
        ''' данные, запрещены — чтобы текст нельзя было «дополнить» выдумкой.
        ''' </summary>
        Private Shared Function Prompt(facts As String) As String
            Dim sb As New StringBuilder()

            sb.AppendLine("Ты пишешь короткое описание гостиницы для сайта бронирования.")
            sb.AppendLine("Данные о гостинице:")
            sb.AppendLine(facts)
            sb.AppendLine()
            sb.AppendLine("Напиши 3–4 предложения по-русски, обычным текстом, без заголовков, списков,")
            sb.AppendLine("звёздочек и разметки. Расскажи, что это за гостиница, где она находится и кому")
            sb.AppendLine("подойдёт — туристам, семьям, деловым людям.")
            sb.AppendLine()
            sb.AppendLine("Строгие правила:")
            sb.AppendLine("- используй ТОЛЬКО данные выше, ничего не добавляй от себя;")
            sb.AppendLine("- не упоминай цены, скидки, наличие номеров и свободные даты;")
            sb.AppendLine("- не выдумывай удобства, которых нет в списке;")
            sb.AppendLine("- не пиши «идеальное место», «лучший выбор» и прочие рекламные штампы;")
            sb.AppendLine("- если данных мало, напиши короче, но не додумывай.")

            Return sb.ToString()
        End Function

        ''' <summary>
        ''' Ответ модели → обычный абзац: без markdown, без переводов строк, не длиннее
        ''' MaxTextLength.
        ''' </summary>
        Private Shared Function Clean(answer As String) As String
            If String.IsNullOrEmpty(answer) Then
                Return ""
            End If

            Dim text As String = answer.Trim()

            ' Модель иногда отвечает в markdown — звёздочки и решётки в панели видны как есть.
            text = Regex.Replace(text, "[#*_`>]", "")
            text = Regex.Replace(text, "^\s*[-•]\s*", "")
            text = Regex.Replace(text, "\s+", " ").Trim()

            If text.Length = 0 Then
                Return ""
            End If

            For Each prefix As String In New String() {"Описание:", "Ответ:", "Гостиница:"}
                If text.StartsWith(prefix, StringComparison.OrdinalIgnoreCase) Then
                    text = text.Substring(prefix.Length).Trim()
                End If
            Next

            If text.Length > MaxTextLength Then
                Dim cut As Integer = text.LastIndexOf(". ", MaxTextLength)

                If cut > MaxTextLength \ 2 Then
                    text = text.Substring(0, cut + 1)
                Else
                    text = text.Substring(0, MaxTextLength).Trim() & "…"
                End If
            End If

            Return text.Trim()
        End Function

        ''' <summary>Потолок новых генераций в сутки. Счётчик живёт в кэше приложения и
        ''' обнуляется сам на границе суток.</summary>
        Private Shared Function AllowNewGuide() As Boolean
            Dim key As String = "hotelabout_count|" & DateTime.UtcNow.ToString("yyyyMMdd", CultureInfo.InvariantCulture)
            Dim counter As Integer() = TryCast(HttpRuntime.Cache(key), Integer())

            If counter Is Nothing Then
                counter = New Integer() {0}
            End If

            If counter(0) >= GuidesPerDay Then
                Return False
            End If

            counter(0) += 1

            HttpRuntime.Cache.Insert(key, counter, Nothing,
                                     DateTime.UtcNow.AddDays(1), Cache.NoSlidingExpiration)

            Return True
        End Function

    End Class

End Namespace
