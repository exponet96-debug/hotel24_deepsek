Imports System
Imports System.Collections.Generic
Imports System.Configuration
Imports System.Data
Imports System.Data.SqlClient
Imports System.Globalization
Imports System.IO
Imports System.Net
Imports System.Net.Mail
Imports System.Net.Security
Imports System.Net.Sockets
Imports System.Security.Authentication
Imports System.Text
Imports System.Text.RegularExpressions
Imports System.Web
Imports System.Web.Caching

Namespace HotelsApp

    ''' <summary>
    ''' Письмо с найденными гостиницами — человеку, который назвал в чате свой адрес.
    '''
    ''' Почты у сайта до сих пор не было вовсе: ни SmtpClient, ни раздела mailSettings в
    ''' web.config. Поэтому всё, что нужно для отправки, задаётся настройками, а без них
    ''' отправка просто выключена и говорит об этом словами — выдумывать за владельца
    ''' сервер, ящик и пароль нельзя.
    '''
    ''' Настройки (appSettings, раздел на боевом сервере зашифрован — порядок тот же, что
    ''' с ключом Cloud.ru: расшифровать, дописать, зашифровать обратно):
    '''   MailSmtpHost     — сервер исходящей почты, например smtp.yandex.ru
    '''   MailSmtpPort     — порт, по умолчанию 587
    '''   MailSmtpSsl      — true/false, по умолчанию true (STARTTLS на 587, SSL на 465)
    '''   MailSmtpUser     — имя ящика, от которого шлём
    '''   MailSmtpPassword — пароль ящика или пароль приложения
    '''   MailFrom         — адрес в поле «От кого»; не задан — берётся MailSmtpUser
    '''   MailFromName     — подпись отправителя, по умолчанию "Hotel24"
    '''
    ''' Адрес «От кого» должен быть на домене, которому разрешено слать почту (SPF и DKIM
    ''' у домена настроены). Чужой адрес в From — прямая дорога в спам, а то и отказ самого
    ''' сервера: здесь это не наша придирка, а правило приёмной стороны.
    ''' </summary>
    Public Class ChatMail

        Public Const HostAppSettingName As String = "MailSmtpHost"
        Public Const PortAppSettingName As String = "MailSmtpPort"
        Public Const SslAppSettingName As String = "MailSmtpSsl"
        Public Const UserAppSettingName As String = "MailSmtpUser"
        Public Const PasswordAppSettingName As String = "MailSmtpPassword"
        Public Const FromAppSettingName As String = "MailFrom"
        Public Const FromNameAppSettingName As String = "MailFromName"

        Private Const DefaultPort As Integer = 587
        Private Const DefaultFromName As String = "Hotel24"

        ''' <summary>
        ''' Сколько писем разрешено с одного адреса в час. Ручка открыта всем, а письмо
        ''' уходит НАРУЖУ, кому угодно: без потолка отсюда рассылали бы спам чужими руками,
        ''' и отвечал бы за это домен владельца. Три штуки хватает человеку, который ищет
        ''' себе жильё, и не хватает тому, кто пришёл за рассылкой.
        ''' </summary>
        Private Const LettersPerHour As Integer = 3

        Public Shared Function IsEnabled() as boolean
            return Host().Length > 0 andalso
                   Setting(UserAppSettingName).Length > 0
        End Function

        ''' <summary>
        ''' Похоже ли это на адрес почты. Своей проверкой, а не регулярным выражением:
        ''' MailAddress разбирает адрес по тем же правилам, по которым потом и отправляет,
        ''' и второй набор правил рядом с первым однажды разошёлся бы с ним.
        ''' </summary>
        Public Shared Function LooksLikeAddress(value as string) as boolean
            dim text as string = if(value, "").Trim()

            if text.Length < 5 orelse text.Length > 254 then
                return False
            end if

            ' Пробел внутри MailAddress считает разделителем имени и адреса ("Вася <v@m.ru>"),
            ' а нам нужен голый адрес: такую запись отбрасываем сразу.
            if text.IndexOf(" "c) >= 0 then
                return False
            end if

            Try
                dim parsed as new MailAddress(text)

                ' Домен без точки — это не домен ("вася@localhost"), и письмо с таким
                ' адресом всё равно никуда не уйдёт.
                return parsed.Address = text andalso parsed.Host.IndexOf("."c) > 0
            Catch ex as Exception
                return False
            End Try
        End Function

        ''' <summary>
        ''' Первый адрес почты в тексте или "" — адреса нет.
        '''
        ''' Нужен затем, что площадка прячет личные данные: адрес, написанный человеком,
        ''' доезжает до модели заглушкой вида EMAIL_1, и она возвращает нам её же. Настоящий
        ''' адрес есть только у нас — в сообщении, которое человек отправил. Отсюда и
        ''' правило: письмо уходит ТОЛЬКО на адрес, набранный самим человеком, а не на тот,
        ''' что пришёл от модели.
        '''
        ''' Выражение нарочно простое. Его дело — найти кусок, похожий на адрес, а судит о
        ''' пригодности всё равно LooksLikeAddress, то есть сам MailAddress.
        ''' </summary>
        Public Shared Function FindAddress(text as string) as string
            dim value as string = if(text, "")

            if value.Length < 5 then
                return ""
            end if

            dim found as Match = Regex.Match(value,
                "[A-Za-z0-9._%+\-]+@[A-Za-z0-9\-]+(\.[A-Za-z0-9\-]+)+")

            if not found.Success then
                return ""
            end if

            ' Точка в конце предложения ("пришлите на vasya@mail.ru.") в адрес не входит.
            dim address as string = found.Value.TrimEnd("."c)

            if LooksLikeAddress(address) then
                return address
            end if

            return ""
        End Function

        ''' <summary>
        ''' Отправить найденное письмом. Возвращает "" при удаче и причину — для человека —
        ''' при отказе. Исключений не бросает: зовут её из обработчика, отвечающего
        ''' посетителю, и падать ему нельзя.
        ''' </summary>
        Public Shared Function SendResults(address as string,
                                           found as ChatHotelSearchResult,
                                           Optional source as string = "") as string
            if not IsEnabled() then
                return "Отправка почты на сайте не настроена."
            end if

            if not LooksLikeAddress(address) then
                return "Это не похоже на адрес почты."
            end if

            if found is nothing orelse found.Hotels is nothing orelse found.Hotels.Count = 0 then
                return "Нечего отправлять: ничего не нашлось."
            end if

            if not AllowLetter() then
                return "Слишком много писем с одного адреса. Попробуйте через час."
            end if

            ' Разговор ведём сами, см. Deliver: SmtpClient на этом сервере пропускал
            ' проверку пароля и получал отказ.
            dim failure as string = Deliver(address, Subject(found),
                                            PlainBody(found), HtmlBody(found), Nothing)

            ' Человек, оставивший адрес, — это заявка, а не просто отправка: город, даты и
            ' сам адрес нужны владельцу и после того, как письмо ушло. Пишем и удачи, и
            ' отказы, см. SaveRequest; ошибка записи ответ человеку не меняет.
            SaveRequest(address, found, source, failure)

            if failure.Length = 0 then
                return ""
            end if

            ' Наружу — коротко и без ответа сервера: в нём бывает и имя ящика, и подсказка
            ' про учётные данные. Подробности остаются владельцу, в разборе Diagnose.
            return "Письмо отправить не удалось."
        End Function

        ''' <summary>
        ''' Отправить произвольное письмо — для тех мест сайта, где письмо не подборка
        ''' гостиниц: подтверждение почты при регистрации (см. Accounts.SendConfirmLetter).
        ''' Возвращает "" — письмо ушло, иначе короткую причину.
        '''
        ''' Разговор с сервером один и тот же (Deliver): второй его копии рядом быть не
        ''' должно — вся отладка отправки на этом сервере (SmtpClient, STARTTLS, Tls12)
        ''' стоила слишком дорого, чтобы однажды разойтись в двух местах.
        '''
        ''' Потолок AllowLetter здесь НЕ применяется: он считает письма с одного адреса
        ''' посетителя и сделан для ручки чата, открытой всем. У писем регистрации свой
        ''' потолок — по числу регистраций с адреса (Accounts.AllowRegistration).
        ''' </summary>
        Public Shared Function SendLetter(toAddress as string, subject as string,
                                          plain as string, html as string) as string
            if not IsEnabled() then
                return "Отправка почты на сайте не настроена."
            end if

            if not LooksLikeAddress(toAddress) then
                return "Это не похоже на адрес почты."
            end if

            dim failure as string = Deliver(toAddress, subject, plain, html, Nothing)

            if failure.Length = 0 then
                return ""
            end if

            ' Наружу — коротко и без ответа сервера: в нём бывает и имя ящика, и подсказка
            ' про учётные данные. Подробности остаются владельцу, в разборе Diagnose.
            return "Письмо отправить не удалось."
        End Function

        ''' <summary>
        ''' Проверка отправки для владельца: /chat?debug=1&amp;mailto=адрес.
        '''
        ''' Печатает настройки (без пароля) и шлёт короткое письмо, а при отказе —
        ''' исключение целиком, вместе с вложенным и кодом состояния SMTP. Посетителю
        ''' этого не показывают никогда: в ответе сервера бывает и имя ящика, и подсказка
        ''' про учётные данные. Но без него причина отказа не видна вовсе — наружу
        ''' SendResults отдаёт только «Письмо отправить не удалось».
        ''' </summary>
        Public Shared Function Diagnose(address as string) as string
            dim lines as new List(Of String)

            lines.Add("=== отправка почты ===")
            lines.Add("настроена: " & IsEnabled().ToString())
            lines.Add("сервер: " & Host() & ":" & Port())

            ' Лишнее в настройке имени сервера — именно на этом отправка и падала.
            if Setting(HostAppSettingName) <> Host() then
                lines.Add("ВНИМАНИЕ: в настройке " & HostAppSettingName & " лишний текст: " &
                          Setting(HostAppSettingName))
                lines.Add("Берём первое слово. Оставьте в настройке только имя сервера.")
            end if
            lines.Add("SSL: " & UseSsl().ToString())
            lines.Add("ящик: " & Setting(UserAppSettingName))
            lines.Add("пароль задан: " & (Setting(PasswordAppSettingName).Length > 0).ToString())
            lines.Add("от кого: " & SenderAddress() & " (" & SenderName() & ")")

            ' Порт 465 — частая причина молчаливого отказа. Разговор начинается открытым и
            ' переходит на шифрование командой STARTTLS, а 465 — это сразу зашифрованное
            ' соединение: сервер ждёт шифрования с первого байта и на наше приветствие
            ' открытым текстом просто не отвечает.
            if Port() = 465 then
                lines.Add("")
                lines.Add("ВНИМАНИЕ: порт 465 не поддерживается — нужен STARTTLS.")
                lines.Add("Поставьте " & PortAppSettingName & "=587 и " & SslAppSettingName & "=true.")
            end if

            lines.Add("")

            ' Без адреса — только разговор без пароля: посмотреть, с чем сервер согласен.
            ' С адресом Deliver ведёт тот же разговор и записывает его целиком, так что
            ' второй раз ходить на сервер незачем.
            if address.Trim().Length = 0 then
                lines.Add(Probe())
                lines.Add("")
                lines.Add("Пробное письмо не отправлялось: добавьте &mailto=адрес.")
                return string.Join(Environment.NewLine, lines)
            end if

            if not LooksLikeAddress(address) then
                lines.Add("Адрес " & address & " не похож на почтовый — письмо не отправлялось.")
                return string.Join(Environment.NewLine, lines)
            end if

            dim talk as new List(Of String)

            dim failure as string = Deliver(address, "Проверка отправки с hotel24.ru",
                                            "Это пробное письмо со страницы проверки. Если оно дошло, " &
                                            "отправка найденного из чата работает.",
                                            "<p>Это пробное письмо со страницы проверки. Если оно дошло, " &
                                            "отправка найденного из чата работает.</p>", talk)

            lines.AddRange(talk)
            lines.Add("")

            if failure.Length = 0 then
                lines.Add("Письмо отправлено на " & address.Trim() & " без ошибок.")
            else
                lines.Add("ОТКАЗ: " & failure)
            end if

            ' Заодно проверяем запись заявки: право INSERT приложению могли и не выдать
            ' (см. mail_requests_table.sql), а узнать об этом иначе неоткуда — в обычной
            ' работе ошибка записи молчит, чтобы не ломать ответ человеку.
            lines.Add("")

            dim saveError as string = SaveRequest(address, Nothing, "diag", failure)

            if saveError.Length = 0 then
                lines.Add("запись в базу: получилась (" & HotelsDb.MailRequestsTable & ")")
            else
                lines.Add("запись в базу: НЕ получилась — " & saveError)
                lines.Add("Накатите mail_requests_table.sql и выдайте право INSERT.")
            end if

            return string.Join(Environment.NewLine, lines)
        End Function

        ''' <summary>
        ''' Разговор с сервером почты своими руками: приветствие, EHLO, STARTTLS и ещё раз
        ''' EHLO — с записью всего, что он ответил.
        '''
        ''' Понадобилось, когда Яндекс отказал словами "send AUTH command first". Это значит,
        ''' что SmtpClient дошёл до отправки, не поздоровавшись паролем, — а почему, по его
        ''' исключению не видно вовсе. Здесь видно: чем сервер представился, предложил ли
        ''' STARTTLS, удалось ли шифрование и какие способы проверки пароля он называет
        ''' ПОСЛЕ него (до шифрования Яндекс не называет никаких — в этом обычно и дело).
        '''
        ''' Пароль и имя ящика здесь не передаются: ни одной команды AUTH мы не шлём.
        ''' </summary>
        Public Shared Function Probe() as string
            dim lines as new List(Of String)
            dim serverHost as string = Host()

            if serverHost.Length = 0 then
                return "Сервер не задан."
            end if

            Try
                using client as new TcpClient()
                    client.SendTimeout = 10000
                    client.ReceiveTimeout = 10000
                    client.Connect(serverHost, Port())

                    lines.Add("соединение с " & serverHost & ":" & Port() & " установлено")

                    dim plain as Stream = client.GetStream()
                    dim reader as new StreamReader(plain, Encoding.ASCII)
                    dim writer as new StreamWriter(plain, Encoding.ASCII)
                    writer.AutoFlush = True
                    writer.NewLine = vbCrLf

                    lines.Add("< " & ReadAnswer(reader))

                    writer.WriteLine("EHLO hotel24.ru")
                    lines.Add("> EHLO hotel24.ru")

                    dim greeting as string = ReadAnswer(reader)
                    lines.Add("< " & greeting)

                    if greeting.IndexOf("STARTTLS", StringComparison.OrdinalIgnoreCase) < 0 then
                        lines.Add("Сервер не предлагает STARTTLS — шифрование на этом порту не поднять.")
                        return string.Join(Environment.NewLine, lines)
                    end if

                    writer.WriteLine("STARTTLS")
                    lines.Add("> STARTTLS")
                    lines.Add("< " & ReadAnswer(reader))

                    using secure as new SslStream(plain, False)
                        secure.AuthenticateAsClient(serverHost)

                        lines.Add("шифрование установлено: " & secure.SslProtocol.ToString())

                        dim secureReader as new StreamReader(secure, Encoding.ASCII)
                        dim secureWriter as new StreamWriter(secure, Encoding.ASCII)
                        secureWriter.AutoFlush = True
                        secureWriter.NewLine = vbCrLf

                        secureWriter.WriteLine("EHLO hotel24.ru")
                        lines.Add("> EHLO hotel24.ru (уже по шифрованию)")

                        dim secureGreeting as string = ReadAnswer(secureReader)
                        lines.Add("< " & secureGreeting)

                        if secureGreeting.IndexOf("AUTH", StringComparison.OrdinalIgnoreCase) < 0 then
                            lines.Add("Сервер не назвал ни одного способа проверки пароля.")
                        end if

                        secureWriter.WriteLine("QUIT")
                    end using
                end using
            Catch ex as Exception
                lines.Add("ОБРЫВ: " & ex.GetType().Name & " — " & ex.Message)

                dim inner as Exception = ex.InnerException

                while inner isnot nothing
                    lines.Add("причина: " & inner.GetType().Name & " — " & inner.Message)
                    inner = inner.InnerException
                end while
            End Try

            return string.Join(Environment.NewLine, lines)
        End Function

        ''' <summary>
        ''' Ответ сервера целиком. В SMTP он бывает из нескольких строк: продолжение
        ''' помечено дефисом сразу после кода ("250-AUTH ..."), последняя строка — пробелом
        ''' ("250 OK"). Читать одну строку значило бы оборвать список возможностей на первой.
        ''' </summary>
        Private Shared Function ReadAnswer(reader as StreamReader) as string
            dim parts as new List(Of String)

            while True
                dim line as string = reader.ReadLine()

                if line is nothing then
                    exit while
                end if

                parts.Add(line)

                ' Продолжение — только когда после трёх цифр кода стоит дефис.
                if line.Length < 4 orelse line(3) <> "-"c then
                    exit while
                end if
            end while

            return string.Join(" | ", parts)
        End Function

        ''' <summary>Адрес в поле «От кого»: MailFrom, а если он не задан — сам ящик.</summary>
        ''' <summary>
        ''' Отправка письма своим разговором с сервером, без SmtpClient.
        '''
        ''' Почему не SmtpClient. На живой проверке он молча пропускал проверку пароля:
        ''' сервер предлагал AUTH LOGIN PLAIN XOAUTH2 (это видно в Probe, разговор тот же
        ''' самый), а он сразу брался отправлять и получал "5.5.4 Error: send AUTH command
        ''' first". Известная его беда на свежем шифровании: после STARTTLS он не разбирает
        ''' ответ сервера на второй EHLO, остаётся без списка способов проверки пароля и
        ''' пропускает её вовсе. Спорить с ним изнутри нечем — у него всё закрыто.
        '''
        ''' Разговор здесь ровно тот, что сервер и ждёт: EHLO, STARTTLS, EHLO, AUTH LOGIN,
        ''' MAIL FROM, RCPT TO, DATA, точка на отдельной строке, QUIT. Каждый ответ сервера
        ''' читается целиком и проверяется по коду.
        '''
        ''' Шифрование просим Tls12 явно. Система сама договаривается и на Tls13 (так и было
        ''' в проверке), но именно на нём спотыкается SmtpClient, и повторять его путь, когда
        ''' достаточно попросить проверенную версию, незачем.
        '''
        ''' log — для разбора владельца: туда ложится весь разговор. Пароль в него НЕ
        ''' попадает: строка с ним заменяется звёздочками.
        ''' </summary>
        Private Shared Function Deliver(toAddress as string, subject as string,
                                        plain as string, html as string,
                                        log as List(Of String)) as string
            dim serverHost as string = Host()

            if serverHost.Length = 0 then
                return "Сервер исходящей почты не задан."
            end if

            Try
                using client as new TcpClient()
                    client.SendTimeout = 20000
                    client.ReceiveTimeout = 20000
                    client.Connect(serverHost, Port())

                    dim raw as Stream = client.GetStream()
                    dim reader as new StreamReader(raw, Encoding.ASCII)
                    dim writer as new StreamWriter(raw, Encoding.ASCII)
                    writer.AutoFlush = True
                    writer.NewLine = vbCrLf

                    dim answer as string = ReadAnswer(reader)
                    Note(log, "< " & answer)

                    if not StartsWithCode(answer, "220") then
                        return "Сервер не поздоровался: " & answer
                    end if

                    Say(writer, log, "EHLO hotel24.ru")
                    answer = ReadAnswer(reader)
                    Note(log, "< " & answer)

                    ' Разговор всегда переходит на шифрование: пароль открытым текстом не
                    ' шлём ни при каких настройках, и Яндекс его так всё равно не примет.
                    ' MailSmtpSsl=false поэтому не означает «говорить открыто» — такой
                    ' отправки здесь просто нет, и притворяться незачем.
                    if not UseSsl() then
                        return "Отправка без шифрования не поддерживается: поставьте " &
                               SslAppSettingName & "=true."
                    end if

                    if answer.IndexOf("STARTTLS", StringComparison.OrdinalIgnoreCase) < 0 then
                        return "Сервер не предлагает шифрование на этом порту."
                    end if

                    Say(writer, log, "STARTTLS")
                    answer = ReadAnswer(reader)
                    Note(log, "< " & answer)

                    if not StartsWithCode(answer, "220") then
                        return "Сервер отказал в шифровании: " & answer
                    end if

                    using secure as new SslStream(raw, False)
                        secure.AuthenticateAsClient(serverHost, Nothing, SslProtocols.Tls12, False)

                        Note(log, "шифрование: " & secure.SslProtocol.ToString())

                        dim secureReader as new StreamReader(secure, Encoding.ASCII)
                        dim secureWriter as new StreamWriter(secure, Encoding.ASCII)
                        secureWriter.AutoFlush = True
                        secureWriter.NewLine = vbCrLf

                        Say(secureWriter, log, "EHLO hotel24.ru")
                        answer = ReadAnswer(secureReader)
                        Note(log, "< " & answer)

                        if answer.IndexOf("AUTH", StringComparison.OrdinalIgnoreCase) < 0 then
                            return "Сервер не предлагает проверку пароля: " & answer
                        end if

                        ' AUTH LOGIN: имя и пароль идут отдельными строками в base64, каждый
                        ' раз по приглашению сервера (код 334).
                        Say(secureWriter, log, "AUTH LOGIN")
                        answer = ReadAnswer(secureReader)
                        Note(log, "< " & answer)

                        if not StartsWithCode(answer, "334") then
                            return "Сервер не принял способ проверки пароля: " & answer
                        end if

                        secureWriter.WriteLine(ToBase64(Setting(UserAppSettingName)))
                        Note(log, "> (имя ящика)")
                        answer = ReadAnswer(secureReader)
                        Note(log, "< " & answer)

                        if not StartsWithCode(answer, "334") then
                            return "Сервер не принял имя ящика: " & answer
                        end if

                        secureWriter.WriteLine(ToBase64(Setting(PasswordAppSettingName)))
                        Note(log, "> (пароль)")
                        answer = ReadAnswer(secureReader)
                        Note(log, "< " & answer)

                        if not StartsWithCode(answer, "235") then
                            return "Пароль не подошёл: " & answer
                        end if

                        Say(secureWriter, log, "MAIL FROM:<" & SenderAddress() & ">")
                        answer = ReadAnswer(secureReader)
                        Note(log, "< " & answer)

                        if not StartsWithCode(answer, "250") then
                            return "Сервер не принял отправителя: " & answer
                        end if

                        Say(secureWriter, log, "RCPT TO:<" & toAddress.Trim() & ">")
                        answer = ReadAnswer(secureReader)
                        Note(log, "< " & answer)

                        if not StartsWithCode(answer, "250") andalso not StartsWithCode(answer, "251") then
                            return "Сервер не принял получателя: " & answer
                        end if

                        Say(secureWriter, log, "DATA")
                        answer = ReadAnswer(secureReader)
                        Note(log, "< " & answer)

                        if not StartsWithCode(answer, "354") then
                            return "Сервер не принял письмо: " & answer
                        end if

                        ' Само письмо. Разделитель — точка на отдельной строке, поэтому
                        ' тела кодируются base64: в нём нет ни точки в начале строки, ни
                        ' чего-либо ещё, что пришлось бы прятать.
                        secure.Write(Encoding.ASCII.GetBytes(Letter(toAddress, subject, plain, html)))
                        secure.Flush()

                        Note(log, "> (письмо, " & plain.Length & " знаков текстом)")

                        answer = ReadAnswer(secureReader)
                        Note(log, "< " & answer)

                        if not StartsWithCode(answer, "250") then
                            return "Сервер не принял письмо: " & answer
                        end if

                        Say(secureWriter, log, "QUIT")
                    end using
                end using

                return ""
            Catch ex as Exception
                Note(log, "ОБРЫВ: " & ex.GetType().Name & " — " & ex.Message)

                dim inner as Exception = ex.InnerException

                while inner isnot nothing
                    Note(log, "причина: " & inner.GetType().Name & " — " & inner.Message)
                    inner = inner.InnerException
                end while

                return "Письмо отправить не удалось."
            End Try
        End Function

        ''' <summary>Письмо целиком: заголовки, два тела и точка в конце.</summary>
        Private Shared Function Letter(toAddress as string, subject as string,
                                       plain as string, html as string) as string
            dim boundary as string = "h24-" & Guid.NewGuid().ToString("N")
            dim sender as string = SenderAddress()
            dim domain as string = "hotel24.ru"
            dim at as integer = sender.IndexOf("@"c)

            if at > 0 andalso at < sender.Length - 1 then
                domain = sender.Substring(at + 1)
            end if

            dim sb as new StringBuilder()

            sb.Append("From: ").Append(EncodeHeader(SenderName())).Append(" <").Append(sender).Append(">").Append(vbCrLf)
            sb.Append("To: <").Append(toAddress.Trim()).Append(">").Append(vbCrLf)
            sb.Append("Subject: ").Append(EncodeHeader(subject)).Append(vbCrLf)
            sb.Append("Date: ").Append(DateTime.Now.ToString("ddd, d MMM yyyy HH:mm:ss zzz",
                                                             CultureInfo.InvariantCulture)).Append(vbCrLf)
            sb.Append("Message-ID: <").Append(Guid.NewGuid().ToString("N")).Append("@").Append(domain).Append(">").Append(vbCrLf)
            sb.Append("MIME-Version: 1.0").Append(vbCrLf)
            sb.Append("Content-Type: multipart/alternative; boundary=""").Append(boundary).Append("""").Append(vbCrLf)
            sb.Append(vbCrLf)

            ' Текстовое тело первым, разметка вторым: почтовик показывает последнее, которое
            ' понимает, а понять текст умеют все.
            sb.Append("--").Append(boundary).Append(vbCrLf)
            sb.Append("Content-Type: text/plain; charset=utf-8").Append(vbCrLf)
            sb.Append("Content-Transfer-Encoding: base64").Append(vbCrLf)
            sb.Append(vbCrLf)
            sb.Append(Base64Body(plain))

            sb.Append("--").Append(boundary).Append(vbCrLf)
            sb.Append("Content-Type: text/html; charset=utf-8").Append(vbCrLf)
            sb.Append("Content-Transfer-Encoding: base64").Append(vbCrLf)
            sb.Append(vbCrLf)
            sb.Append(Base64Body(html))

            sb.Append("--").Append(boundary).Append("--").Append(vbCrLf)
            sb.Append(".").Append(vbCrLf)

            return sb.ToString()
        End Function

        ''' <summary>Тело в base64 строками по 76 знаков, как требует формат письма.</summary>
        Private Shared Function Base64Body(text as string) as string
            dim encoded as string = Convert.ToBase64String(Encoding.UTF8.GetBytes(if(text, "")))
            dim sb as new StringBuilder()
            dim at as integer = 0

            while at < encoded.Length
                dim take as integer = Math.Min(76, encoded.Length - at)
                sb.Append(encoded.Substring(at, take)).Append(vbCrLf)
                at += take
            end while

            return sb.ToString()
        End Function

        ''' <summary>
        ''' Заголовок с русскими буквами — в виде =?UTF-8?B?...?=. Латиница остаётся как
        ''' есть: прятать её незачем, а читать письмо с нечитаемым заголовком неприятно.
        ''' </summary>
        Private Shared Function EncodeHeader(text as string) as string
            dim value as string = if(text, "")

            if value.Length = 0 then
                return ""
            end if

            dim plain as boolean = True

            for each ch as char in value
                if AscW(ch) > 126 then
                    plain = False
                    exit for
                end if
            next

            if plain then
                return value
            end if

            return "=?UTF-8?B?" & Convert.ToBase64String(Encoding.UTF8.GetBytes(value)) & "?="
        End Function

        Private Shared Function ToBase64(text as string) as string
            return Convert.ToBase64String(Encoding.UTF8.GetBytes(if(text, "")))
        End Function

        ''' <summary>Начинается ли ответ сервера с этого кода.</summary>
        Private Shared Function StartsWithCode(answer as string, code as string) as boolean
            return if(answer, "").TrimStart().StartsWith(code, StringComparison.Ordinal)
        End Function

        Private Shared Sub Say(writer as StreamWriter, log as List(Of String), command as string)
            writer.WriteLine(command)
            Note(log, "> " & command)
        End Sub

        Private Shared Sub Note(log as List(Of String), text as string)
            if log isnot nothing then
                log.Add(text)
            end if
        End Sub

        ''' <summary>
        ''' Имя сервера исходящей почты — ПЕРВОЕ слово настройки.
        '''
        ''' Пробелов в имени сервера не бывает, а в настройку легко попадает лишнее: на
        ''' живой проверке там оказалось "smtp.yandex.ru (или сервер твоего хостинга)" —
        ''' вместе с пояснением, рядом с которым имя было написано. Отправка падала на
        ''' «Невозможно разрешить удаленное имя», и по этой фразе причину видно не сразу.
        ''' Берём первое слово, а про лишнее предупреждаем в Diagnose: молча делать вид,
        ''' что настройка верная, значило бы прятать ошибку в настройках.
        ''' </summary>
        Private Shared Function Host() as string
            dim value as string = Setting(HostAppSettingName)

            if value.Length = 0 then
                return ""
            end if

            dim parts as string() = value.Split(New Char() {" "c, ControlChars.Tab},
                                                StringSplitOptions.RemoveEmptyEntries)

            if parts.Length = 0 then
                return ""
            end if

            return parts(0)
        End Function

        Private Shared Function SenderAddress() as string
            dim value as string = Setting(FromAppSettingName)

            if value.Length = 0 then
                value = Setting(UserAppSettingName)
            end if

            return value
        End Function

        Private Shared Function SenderName() as string
            dim value as string = Setting(FromNameAppSettingName)

            if value.Length = 0 then
                value = DefaultFromName
            end if

            return value
        End Function

        Private Shared Function Subject(found as ChatHotelSearchResult) as string
            dim where as string = found.CityName

            if found.PlaceName.Length > 0 then
                where &= ", " & found.PlaceName
            end if

            return "Гостиницы: " & where & ", " & found.CheckIn & " — " & found.CheckOut
        End Function

        ''' <summary>Текстовое тело письма — то же, что и в разметке, но словами.</summary>
        Private Shared Function PlainBody(found as ChatHotelSearchResult) as string
            dim lines as new List(Of String)

            lines.Add("Найденное на сайте hotel24.ru")
            lines.Add("")
            lines.Add("Город: " & found.CityName)

            if found.PlaceName.Length > 0 then
                lines.Add("Место: " & found.PlaceName)
            end if

            lines.Add("Даты: " & found.CheckIn & " — " & found.CheckOut)
            lines.Add("")

            for each hotel as YandexHotel in found.Hotels
                lines.Add(hotel.Name)

                ' Цена отдельной строкой и первой: в письме её ищут раньше всего, а в общем
                ' перечне через запятую она терялась между звёздами и расстоянием.
                if hotel.Price.HasValue then
                    lines.Add("  " & PriceText(hotel))
                end if

                dim bits as new List(Of String)

                if hotel.Stars > 0 then
                    bits.Add(hotel.Stars & "*")
                end if

                if hotel.Rating.HasValue then
                    bits.Add("оценка " & Math.Round(hotel.Rating.Value, 1).ToString(CultureInfo.InvariantCulture))
                end if

                if hotel.DistanceKm.HasValue then
                    bits.Add("в " & Math.Round(hotel.DistanceKm.Value, 1).ToString(CultureInfo.InvariantCulture) & " км от центра")
                end if

                if bits.Count > 0 then
                    lines.Add("  " & string.Join(", ", bits))
                end if

                if not string.IsNullOrEmpty(hotel.LandingUrl) then
                    lines.Add("  " & hotel.LandingUrl)
                end if

                lines.Add("")
            next

            lines.Add("Цены и наличие мест меняются — проверяйте их по ссылке.")
            lines.Add("Письмо отправлено по вашей просьбе в чате помощника на hotel24.ru.")

            return string.Join(Environment.NewLine, lines)
        End Function

        ''' <summary>
        ''' Разметка письма: фотография, название ссылкой, строка подробностей и цена.
        '''
        ''' Таблицами, а не блоками, и стили только построчные (style="..."). Это не
        ''' старомодность: почтовики вырезают теги style и внешние таблицы стилей, классам
        ''' опереться не на что, а раскладку блоками часть из них (Outlook) показывает
        ''' по-своему. Таблица же выглядит одинаково везде.
        '''
        ''' Фотография — та же первая, что на карточке в чате (hotel.ImageUrl). Картинки
        ''' почтовик по умолчанию не показывает, пока человек не разрешит, поэтому письмо
        ''' обязано читаться и без них: ширина у ячейки задана, и текст не разъезжается.
        ''' </summary>
        Private Shared Function HtmlBody(found as ChatHotelSearchResult) as string
            dim sb as new StringBuilder()

            sb.Append("<div style=""font-family:-apple-system,Segoe UI,Roboto,Arial,sans-serif;")
            sb.Append("font-size:15px;color:#0f172a;line-height:1.5"">")

            sb.Append("<p style=""margin:0 0 12px"">Найденное на <a href=""https://www.hotel24.ru/"" ")
            sb.Append("style=""color:#2563eb"">hotel24.ru</a>:</p>")

            sb.Append("<p style=""margin:0 0 16px;color:#475569"">")
            sb.Append(HotelsFormat.H(found.CityName))

            if found.PlaceName.Length > 0 then
                sb.Append(", ").Append(HotelsFormat.H(found.PlaceName))
            end if

            sb.Append(", ").Append(HotelsFormat.H(found.CheckIn))
            sb.Append(" — ").Append(HotelsFormat.H(found.CheckOut))
            sb.Append("</p>")

            for each hotel as YandexHotel in found.Hotels
                sb.Append("<table role=""presentation"" cellpadding=""0"" cellspacing=""0"" border=""0"" ")
                sb.Append("style=""border-collapse:collapse;width:100%;margin:0 0 18px""><tr>")

                if not string.IsNullOrEmpty(hotel.ImageUrl) then
                    sb.Append("<td width=""132"" valign=""top"" style=""width:132px;padding:0 12px 0 0"">")
                    sb.Append("<img src=""").Append(HotelsFormat.H(hotel.ImageUrl)).Append(""" ")
                    sb.Append("width=""120"" height=""80"" alt="""" ")
                    sb.Append("style=""display:block;width:120px;height:80px;border:0;border-radius:8px""></td>")
                end if

                sb.Append("<td valign=""top"">")

                sb.Append("<div style=""font-weight:600;font-size:16px;line-height:1.3"">")

                if not string.IsNullOrEmpty(hotel.LandingUrl) then
                    sb.Append("<a href=""").Append(HotelsFormat.H(hotel.LandingUrl))
                    sb.Append(""" style=""color:#2563eb;text-decoration:underline"">")
                    sb.Append(HotelsFormat.H(hotel.Name)).Append("</a>")
                else
                    sb.Append(HotelsFormat.H(hotel.Name))
                end if

                sb.Append("</div>")

                dim bits as new List(Of String)

                if hotel.Stars > 0 then
                    bits.Add(hotel.Stars & "&#9733;")
                end if

                if hotel.Rating.HasValue then
                    bits.Add("оценка " & Math.Round(hotel.Rating.Value, 1).ToString(CultureInfo.InvariantCulture))
                end if

                if hotel.DistanceKm.HasValue then
                    bits.Add("в " & Math.Round(hotel.DistanceKm.Value, 1).ToString(CultureInfo.InvariantCulture) & " км от центра")
                end if

                if bits.Count > 0 then
                    sb.Append("<div style=""color:#64748b;font-size:13px;margin-top:3px"">")
                    sb.Append(string.Join(" · ", bits))
                    sb.Append("</div>")
                end if

                ' Цена — главное, за чем в такое письмо и смотрят: крупнее названия, жирным
                ' и своим цветом. Зелёный, а не синий: синим тут набраны ссылки, и цена
                ' читалась бы как ещё одна.
                if hotel.Price.HasValue then
                    sb.Append("<div style=""margin-top:6px;font-weight:700;font-size:19px;color:#15803d"">")
                    sb.Append(HotelsFormat.H(PriceText(hotel)))
                    sb.Append("</div>")
                end if

                sb.Append("</td></tr></table>")
            next

            sb.Append("<p style=""color:#64748b;font-size:13px;margin:16px 0 0;")
            sb.Append("border-top:1px solid #e2e8f0;padding-top:12px"">")
            sb.Append("Цены и наличие мест меняются — проверяйте их по ссылке.<br>")
            sb.Append("Письмо отправлено по вашей просьбе в чате помощника на hotel24.ru.")
            sb.Append("</p>")

            sb.Append("</div>")

            return sb.ToString()
        End Function

        ''' <summary>
        ''' Цена строкой — тем же способом, что и в карточках чата (ChatSend.ashx):
        ''' HotelsFormat.FormatYandexPrice сам ставит "от", пробел между тысячами и знак
        ''' валюты, а у Островка она не рублёвая. Своё форматирование здесь означало бы,
        ''' что в письме и на странице одна цена написана по-разному.
        ''' </summary>
        Private Shared Function PriceText(hotel as YandexHotel) as string
            return HotelsFormat.FormatYandexPrice(hotel.Price.Value, hotel.Currency)
        End Function

        ''' <summary>
        ''' Записать заявку в базу: адрес человека, его запрос и чем кончилась отправка.
        ''' Возвращает "" при удаче и текст ошибки — для разбора владельцу.
        '''
        ''' Пишется ПОСЛЕ отправки и своим Try: письмо уже ушло, и валить ответ человеку
        ''' из-за недоданного права INSERT нельзя (у PartnerClicks на этом как раз
        ''' обожглись — см. partner_clicks_table.sql, права приложению могли и не выдать).
        '''
        ''' Неудачные отправки записываются наравне с удачными: иначе "писем никто не
        ''' просит" и "письма не доходят" выглядели бы в таблице одинаково.
        ''' </summary>
        Private Shared Function SaveRequest(address as string,
                                            found as ChatHotelSearchResult,
                                            source as string,
                                            failure as string) as string
            Try
                dim settings as ConnectionStringSettings =
                    ConfigurationManager.ConnectionStrings(HotelsDb.ConnectionStringName)

                if settings is nothing then
                    return "строка подключения " & HotelsDb.ConnectionStringName & " не найдена"
                end if

                dim context as HttpContext = HttpContext.Current
                dim pageUrl as string = ""
                dim referer as string = ""
                dim clientIp as string = ""
                dim agent as string = ""

                if context isnot nothing andalso context.Request isnot nothing then
                    ' Адрес страницы — тот, что в браузере у человека. В чате запрос
                    ' приходит на /chatsend.ashx, и сама страница видна только по
                    ' заголовку перехода, поэтому referer тут не роскошь.
                    pageUrl = Cut(context.Request.Url.AbsoluteUri, 300)

                    if context.Request.UrlReferrer isnot nothing then
                        referer = Cut(context.Request.UrlReferrer.AbsoluteUri, 300)
                    end if

                    clientIp = Cut(BrowserChallenge.ClientIp(context.Request), 64)
                    agent = Cut(context.Request.UserAgent, 400)
                end if

                dim city as string = ""
                dim place as string = ""
                dim provider as string = ""
                dim hotels as integer = 0

                if found isnot nothing then
                    city = Cut(found.CityName, 200)
                    place = Cut(found.PlaceName, 200)
                    provider = Cut(found.Source, 64)

                    if found.Hotels isnot nothing then
                        hotels = found.Hotels.Count
                    end if
                end if

                ' Чья это заявка, если человек вошёл. Колонку account_id добавляет
                ' отдельный скрипт (add_mailrequests_account.sql), и накатить его могли
                ' ещё не успеть: спрашиваем у базы, есть ли она, и собираем запрос по
                ' ответу — иначе запись заявок, работающая с осени, сломалась бы до
                ' самого накатывания.
                dim accountId as string = ""
                dim visitor as AccountRow = Accounts.Current()

                if visitor isnot nothing then
                    accountId = Cut(visitor.Id, 128)
                end if

                dim withAccount as boolean = accountId.Length > 0 andalso MailHistory.AccountColumnExists()
                dim columns as string = "(created_at, email, source, status, failure, city, place, check_in, check_out, " &
                                        "hotels_count, provider, page_url, referer, client_ip, user_agent"
                dim values as string = "VALUES (SYSUTCDATETIME(), @email, @source, @status, @failure, @city, @place, " &
                                       "@checkin, @checkout, @hotels, @provider, @url, @referer, @ip, @agent"

                if withAccount then
                    columns &= ", account_id"
                    values &= ", @account"
                end if

                Using connection as new SqlConnection(settings.ConnectionString)
                    Using command as new SqlCommand(
                        "INSERT INTO " & HotelsDb.MailRequestsTable & " " & columns & ") " & values & ")",
                        connection)

                        if withAccount then
                            command.Parameters.Add("@account", SqlDbType.NVarChar, 128).Value = accountId
                        end if

                        command.Parameters.Add("@email", SqlDbType.NVarChar, 200).Value = Cut(address, 200)
                        command.Parameters.Add("@source", SqlDbType.VarChar, 16).Value = DbValue(Cut(source, 16))
                        command.Parameters.Add("@status", SqlDbType.VarChar, 16).Value =
                            If(string.IsNullOrEmpty(failure), "sent", "failed")
                        command.Parameters.Add("@failure", SqlDbType.NVarChar, 200).Value = DbValue(Cut(failure, 200))
                        command.Parameters.Add("@city", SqlDbType.NVarChar, 200).Value = DbValue(city)
                        command.Parameters.Add("@place", SqlDbType.NVarChar, 200).Value = DbValue(place)
                        command.Parameters.Add("@checkin", SqlDbType.Date).Value =
                            DbDate(If(found is nothing, "", found.CheckIn))
                        command.Parameters.Add("@checkout", SqlDbType.Date).Value =
                            DbDate(If(found is nothing, "", found.CheckOut))
                        command.Parameters.Add("@hotels", SqlDbType.Int).Value = hotels
                        command.Parameters.Add("@provider", SqlDbType.NVarChar, 64).Value = DbValue(provider)
                        command.Parameters.Add("@url", SqlDbType.NVarChar, 300).Value = DbValue(pageUrl)
                        command.Parameters.Add("@referer", SqlDbType.NVarChar, 300).Value = DbValue(referer)
                        command.Parameters.Add("@ip", SqlDbType.VarChar, 64).Value = DbValue(clientIp)
                        command.Parameters.Add("@agent", SqlDbType.NVarChar, 400).Value = DbValue(agent)

                        connection.Open()
                        command.ExecuteNonQuery()
                    End Using
                End Using

                return ""
            Catch ex as Exception
                return ex.Message
            End Try
        End Function

        ''' <summary>Обрезка по длине колонки: длинное значение иначе валит всю вставку, а
        ''' заявка важнее лишних символов в адресе страницы.</summary>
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

        ''' <summary>Пусто — это NULL, а не пустая строка: в отчётах NULL честно означает
        ''' "не знаем", а пустая строка выглядела бы значением.</summary>
        Private Shared Function DbValue(value as string) as object
            if string.IsNullOrEmpty(value) then
                return DBNull.Value
            end if

            return value
        End Function

        ''' <summary>Дата из строки вида 2026-10-21 (именно так их пишет поиск, см.
        ''' ChatHotelSearch). Неразобранная дата — NULL: класть в колонку date догадку
        ''' хуже, чем не класть ничего.</summary>
        Private Shared Function DbDate(value as string) as object
            dim parsed as DateTime

            if not string.IsNullOrEmpty(value) andalso
               DateTime.TryParseExact(value, "yyyy-MM-dd", CultureInfo.InvariantCulture,
                                      DateTimeStyles.None, parsed) then
                return parsed.Date
            end if

            return DBNull.Value
        End Function

        ''' <summary>
        ''' Счётчик писем по адресу в окне в час. Устройство то же, что у ограничителей в
        ''' ChatSend.ashx и VoiceToText.ashx, включая грабли: счётчик меняется В САМОМ
        ''' объекте, а не присваиванием через Cache(key) = ... — то кладёт запись заново,
        ''' уже без срока жизни, и окно перестало бы заканчиваться вовсе.
        ''' </summary>
        Private Shared Function AllowLetter() as boolean
            dim context as HttpContext = HttpContext.Current

            if context is nothing then
                return True
            end if

            dim ip as string = BrowserChallenge.ClientIp(context.Request)

            if string.IsNullOrEmpty(ip) then
                return True
            end if

            dim key as string = "chatmail_rate|" & ip
            dim window as LetterWindow = TryCast(HttpRuntime.Cache(key), LetterWindow)

            if window is nothing then
                window = New LetterWindow()
                window.Count = 1
                HttpRuntime.Cache.Insert(key, window, Nothing, DateTime.UtcNow.AddHours(1), Cache.NoSlidingExpiration)
                return True
            end if

            if window.Count >= LettersPerHour then
                return False
            end if

            window.Count += 1
            return True
        End Function

        Private Class LetterWindow
            Public Property Count As Integer = 0
        End Class

        Private Shared Function Port() as integer
            dim value as integer

            if Integer.TryParse(Setting(PortAppSettingName), NumberStyles.Integer,
                                CultureInfo.InvariantCulture, value) andalso
               value > 0 andalso value < 65536 then
                return value
            end if

            return DefaultPort
        End Function

        Private Shared Function UseSsl() as boolean
            dim raw as string = Setting(SslAppSettingName)

            if raw.Length = 0 then
                return True
            end if

            return string.Equals(raw, "true", StringComparison.OrdinalIgnoreCase) orelse
                   raw = "1"
        End Function

        Private Shared Function Setting(name as string) as string
            dim raw as string = ConfigurationManager.AppSettings(name)

            if string.IsNullOrEmpty(raw) then
                return ""
            end if

            return raw.Trim()
        End Function

    End Class

End Namespace
