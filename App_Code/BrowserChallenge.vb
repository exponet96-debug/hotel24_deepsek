Imports System
Imports System.Text
Imports System.Web
Imports System.Web.Security

Namespace HotelsApp

    ''' <summary>
    ''' Отметка "этот браузер проверку прошёл" — общая для двух мест: её ставит обработчик
    ''' CaptchaCheck.ashx после разгаданной капчи, а проверяет Global.asax на каждом запросе
    ''' к каталогу.
    '''
    ''' Код один на оба места намеренно. Отметка подписана и разбирается по одним правилам;
    ''' разойдись эти правила хоть в одном знаке — капча разгадывалась бы, а проверка её не
    ''' признавала, и человек ходил бы по кругу. В этом проекте такое уже случалось с двумя
    ''' списками имён ботов, и повторять незачем.
    '''
    ''' Что внутри отметки: адрес посетителя и время выдачи, подписанные ключом приложения
    ''' (MachineKey). Отсюда три её свойства:
    '''   подделать нельзя — подпись чужим ключом не сойдётся;
    '''   одолжить нельзя — внутри адрес, с другого адреса отметка не годится;
    '''   навсегда не останется — через HoursValid протухает сама.
    ''' </summary>
    ''' <summary>Класс с общими членами, а не Module: у модуля публичные члены попадают в
    ''' пространство имён целиком, и имя вроде SetCookie могло бы однажды столкнуться с
    ''' чужим. У класса такого нет — члены видны только через BrowserChallenge.</summary>
    Public Class BrowserChallenge

        ''' <summary>Имя cookie с отметкой.</summary>
        Public Const CookieName As String = "h24_ck"

        ''' <summary>Сколько часов отметка годна.</summary>
        Public Const HoursValid As Integer = 24

        ''' <summary>
        ''' Единый выключатель заслонки и капчи.
        '''
        ''' False — заслонка в каталоге не показывается (RespondChallenge выходит сразу),
        ''' регистрация и вход не требуют капчи (Accounts.CaptchaConfigured). Проверка
        ''' гео-правил и ограничения частоты запросов в Global.asax при этом продолжают
        ''' работать: это отдельный механизм.
        '''
        ''' Отключено по просьбе владельца. Чтобы вернуть, поставьте True — больше ничего
        ''' менять не нужно, все места смотрят на эту константу.
        ''' </summary>
        Public Const CaptchaEnabled As Boolean = False

        ''' <summary>
        ''' Временный выключатель капчи — просьба владельца 23.12.2026: капча не показывается
        ''' никому, в том числе правилам, которые зовут RespondChallenge(ignoreSwitch:=True),
        ''' и по ?challenge=1. CaptchaEnabled не трогаем (он и так False — он не выключал
        ''' правила с ignoreSwitch). Вернуть капчу — поставить False.
        ''' </summary>
        Public Const CaptchaTemporarilyDisabled As Boolean = True

        ''' <summary>Назначение подписи. Разное назначение — разные подписи, поэтому отметку
        ''' отсюда нельзя подставить вместо какой-нибудь другой подписанной строки.</summary>
        Private Const Purpose As String = "hotel24.catalog.challenge"

        ''' <summary>
        ''' Новая отметка для адреса, шестнадцатеричной строкой.
        '''
        ''' Шестнадцатеричная, а не Base64: отметка едет в cookie, а в Base64 бывают знаки +,
        ''' / и =, которые пришлось бы отдельно обходить. Цифры и буквы a-f безопасны везде, а
        ''' лишняя длина строки роли не играет.
        ''' </summary>
        Public Shared Function MakeToken(clientIp As String) As String
            Dim payload As String = clientIp & "|" & DateTime.UtcNow.Ticks.ToString(System.Globalization.CultureInfo.InvariantCulture)
            Dim signed As Byte() = MachineKey.Protect(Encoding.UTF8.GetBytes(payload), Purpose)

            Return BitConverter.ToString(signed).Replace("-", "").ToLowerInvariant()
        End Function

        ''' <summary>
        ''' Годна ли отметка для этого адреса. Любое отклонение — это "не годна", а не
        ''' исключение: в cookie приезжает что угодно, и падать из-за чужой строки нельзя.
        ''' </summary>
        Public Shared Function IsTokenValid(value As String, clientIp As String) As Boolean
            If String.IsNullOrEmpty(value) OrElse String.IsNullOrEmpty(clientIp) Then
                Return False
            End If

            Try
                Dim raw As Byte() = FromHex(value)

                If raw Is Nothing Then
                    Return False
                End If

                Dim plain As Byte() = MachineKey.Unprotect(raw, Purpose)

                If plain Is Nothing Then
                    Return False
                End If

                Dim parts As String() = Encoding.UTF8.GetString(plain).Split("|"c)

                If parts.Length <> 2 Then
                    Return False
                End If

                If Not String.Equals(parts(0), clientIp, StringComparison.Ordinal) Then
                    Return False
                End If

                Dim issued As Long

                If Not Long.TryParse(parts(1), issued) Then
                    Return False
                End If

                Dim age As TimeSpan = DateTime.UtcNow - New DateTime(issued, DateTimeKind.Utc)

                If age.TotalHours < 0 OrElse age.TotalHours > HoursValid Then
                    Return False
                End If

                Return True
            Catch ex As Exception
                Return False
            End Try
        End Function

        ''' <summary>
        ''' Адрес, по которому выписана отметка. Тот же порядок, что у GetClientIp в
        ''' Global.asax: сначала X-Forwarded-For, потом адрес соединения.
        '''
        ''' Повторён здесь затем, чтобы отметку могли проверять и обработчики (.ashx), у
        ''' которых функций Global.asax нет. Считать адрес иначе нельзя: отметка привязана
        ''' к адресу, и при другом порядке она не сошлась бы с выписанной — человек с
        ''' пройденной капчей получал бы отказ.
        '''
        ''' Доверять X-Forwarded-For здесь не страшно: подделавший заголовок получит
        ''' отметку, выписанную на им же выдуманный адрес, то есть ровно ничего сверх того,
        ''' что даёт честно пройденная проверка.
        ''' </summary>
        Public Shared Function ClientIp(request As HttpRequest) As String
            If request Is Nothing Then
                Return ""
            End If

            Try
                Dim forwarded As String = request.ServerVariables("HTTP_X_FORWARDED_FOR")

                If Not String.IsNullOrEmpty(forwarded) Then
                    Return forwarded.Split(","c)(0).Trim()
                End If

                Return request.UserHostAddress
            Catch ex As Exception
                Return ""
            End Try
        End Function

        ''' <summary>Отметка из cookie запроса, если она есть и годна.</summary>
        Public Shared Function HasValidCookie(request As HttpRequest, clientIp As String) As Boolean
            If request Is Nothing Then
                Return False
            End If

            Dim cookie As HttpCookie = request.Cookies(CookieName)

            If cookie Is Nothing Then
                Return False
            End If

            Return IsTokenValid(cookie.Value, clientIp)
        End Function

        ''' <summary>Положить отметку в ответ. HttpOnly намеренно НЕ ставим: cookie читает и
        ''' пишет только сервер, но на будущее пусть остаётся видимой для отладки из консоли
        ''' браузера. Secure тоже не ставим: сайт и так весь на https, а на localhost:81
        ''' (тестовая копия) cookie с Secure просто не сохранилась бы.</summary>
        Public Shared Sub SetCookie(response As HttpResponse, clientIp As String)
            Dim cookie As New HttpCookie(CookieName, MakeToken(clientIp))

            cookie.Path = "/"
            cookie.Expires = DateTime.Now.AddHours(HoursValid)
            response.Cookies.Add(cookie)
        End Sub

        ''' <summary>Шестнадцатеричная строка обратно в байты. Нечётная длина или не та
        ''' буква — Nothing, то есть "отметка не годна".</summary>
        Private Shared Function FromHex(value As String) As Byte()
            If String.IsNullOrEmpty(value) OrElse (value.Length Mod 2) <> 0 Then
                Return Nothing
            End If

            Dim bytes As Byte() = New Byte(value.Length \ 2 - 1) {}

            Try
                For index As Integer = 0 To bytes.Length - 1
                    bytes(index) = Convert.ToByte(value.Substring(index * 2, 2), 16)
                Next
            Catch ex As Exception
                Return Nothing
            End Try

            Return bytes
        End Function
    End Class

End Namespace
