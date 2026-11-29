<%@ WebHandler Language="VB" Class="CaptchaCheckHandler" %>

Imports System
Imports System.Configuration
Imports System.IO
Imports System.Net
Imports System.Text
Imports System.Web
Imports HotelsApp

''' <summary>
''' Проверка ответа Яндекс SmartCaptcha: /captchacheck.ashx
'''
''' Как это работает целиком. Заслонка на каталоге (Global.asax, RespondChallenge) рисует
''' виджет капчи. Человек её разгадывает, виджет отдаёт странице одноразовый токен, страница
''' присылает токен сюда. Мы спрашиваем у Яндекса, настоящий ли токен, и только после его
''' "да" ставим cookie с отметкой (BrowserChallenge.SetCookie). Дальше сутки человек ходит
''' по каталогу свободно.
'''
''' Почему проверку нельзя делать на стороне страницы. В примере из документации callback
''' просто перенаправляет на сайт, если токен непустой. Это не защита: токен виден в
''' браузере, и парсеру достаточно вызвать тот же переход, ничего не разгадывая. Настоящая
''' проверка возможна только здесь, на сервере, и только с секретным ключом.
'''
''' АДРЕС ТОЛЬКО В НИЖНЕМ РЕГИСТРЕ: /captchacheck.ashx. Правило Lowercase_urls в web.config
''' отдаёт на адрес с заглавной буквой 301, а браузер после 301 повторяет запрос методом GET
''' — POST теряется. Так уже было с hit.ashx.
'''
''' Секретный ключ лежит в appSettings под именем SmartCaptchaServerKey. В репозитории его
''' нет и быть не должно: раздел appSettings в web.config зашифрован RSA. Ключа нет —
''' обработчик честно отвечает "нет ключа", а заслонка в этом случае капчу и не показывает
''' (см. Global.asax): лучше тихая проверка браузера, чем капча, которую невозможно пройти.
''' </summary>
Public Class CaptchaCheckHandler
    Implements IHttpHandler

    ''' <summary>Имя настройки с секретным ключом. Парный к нему открытый ключ сайта лежит
    ''' в Global.asax прямо в коде — он и так виден в разметке страницы.</summary>
    Private Const ServerKeyAppSettingName As String = "SmartCaptchaServerKey"

    ''' <summary>Куда Яндекс просит присылать токен на проверку.</summary>
    Private Const ValidateUrl As String = "https://smartcaptcha.yandexcloud.net/validate"

    ''' <summary>Сколько ждём ответа. Человек стоит перед капчей и ждёт, поэтому недолго:
    ''' лучше показать "попробуйте ещё раз", чем держать страницу полминуты.</summary>
    Private Const TimeoutMs As Integer = 5000

    Public Sub ProcessRequest(context As HttpContext) Implements IHttpHandler.ProcessRequest
        Dim debugMode As Boolean = (context.Request.QueryString("debug") = "1")

        context.Response.ContentType = "text/plain; charset=utf-8"
        context.Response.ContentEncoding = New UTF8Encoding(False)
        context.Response.AppendHeader("Cache-Control", "no-store")

        If Not debugMode AndAlso Not String.Equals(context.Request.HttpMethod, "POST", StringComparison.OrdinalIgnoreCase) Then
            context.Response.StatusCode = 405
            context.Response.Write("POST only.")
            Return
        End If

        Dim serverKey As String = ConfigurationManager.AppSettings(ServerKeyAppSettingName)

        If String.IsNullOrEmpty(serverKey) Then
            If debugMode Then
                context.Response.Write("Ключ " & ServerKeyAppSettingName & " в appSettings НЕ найден." & vbCrLf)
                context.Response.Write("Пока его нет, заслонка на каталоге показывает тихую проверку браузера," & vbCrLf)
                context.Response.Write("а не капчу: проверить ответ капчи без ключа нечем." & vbCrLf)
                Return
            End If

            context.Response.Write("nokey")
            Return
        End If

        Dim token As String = context.Request.Form("token")

        If String.IsNullOrEmpty(token) Then
            token = context.Request.QueryString("token")
        End If

        If String.IsNullOrEmpty(token) Then
            ' В отладке отсутствие токена не ошибка: обычно адрес открывают руками именно
            ' затем, чтобы узнать, виден ли ключ. Про сам ключ отвечаем, а разгадывать за
            ' человека капчу мы, понятно, не можем.
            If debugMode Then
                context.Response.Write("Ключ " & ServerKeyAppSettingName & " в appSettings найден, длина " &
                    serverKey.Length.ToString(System.Globalization.CultureInfo.InvariantCulture) & " знаков." & vbCrLf)
                context.Response.Write("Сам ключ здесь не печатается намеренно." & vbCrLf)
                context.Response.Write(vbCrLf)
                context.Response.Write("Токен капчи не передан, поэтому связь с Яндексом не проверялась." & vbCrLf)
                context.Response.Write("Чтобы проверить и её, нужен настоящий токен от виджета:" & vbCrLf)
                context.Response.Write("откройте подряд девять страниц каталога — покажется капча, разгадайте её," & vbCrLf)
                context.Response.Write("и если после этого каталог открылся, значит ответ Яндекса получен и принят." & vbCrLf)
                Return
            End If

            context.Response.Write("notoken")
            Return
        End If

        Dim clientIp As String = ReadClientIp(context)
        Dim answer As String = ""
        Dim failure As String = ""

        Try
            answer = AskYandex(serverKey, token, clientIp)
        Catch ex As Exception
            failure = ex.Message
        End Try

        ''' Ответ Яндекса — небольшой JSON вида {"status":"ok","message":""}. Разбирать его
        ''' целиком незачем: нам нужно одно слово. Ищем именно "status":"ok" подстрокой, а не
        ''' просто "ok" где угодно: слово ok может попасться и в тексте сообщения.
        Dim passed As Boolean = (answer.Replace(" ", "").IndexOf("""status"":""ok""", StringComparison.OrdinalIgnoreCase) >= 0)

        If passed Then
            BrowserChallenge.SetCookie(context.Response, clientIp)
        End If

        If debugMode Then
            context.Response.Write("ключ настроен: да" & vbCrLf)
            context.Response.Write("адрес: " & If(clientIp, "") & vbCrLf)
            context.Response.Write("токен принят: " & If(passed, "да", "нет") & vbCrLf)
            context.Response.Write("ошибка связи: " & If(failure = "", "нет", failure) & vbCrLf)
            context.Response.Write("ответ Яндекса: " & answer & vbCrLf)
            Return
        End If

        If passed Then
            context.Response.Write("ok")
        Else
            context.Response.Write("fail")
        End If
    End Sub

    ''' <summary>
    ''' Спросить у Яндекса про токен. Обычный POST формой, как в документации.
    '''
    ''' Адрес посетителя передаём отдельным полем: по нему Яндекс сам отличает подозрительные
    ''' случаи, и без него проверка слабее.
    ''' </summary>
    Private Shared Function AskYandex(serverKey As String, token As String, clientIp As String) As String
        Dim form As String = "secret=" & HttpUtility.UrlEncode(serverKey) &
                             "&token=" & HttpUtility.UrlEncode(token) &
                             "&ip=" & HttpUtility.UrlEncode(If(clientIp, ""))

        Dim payload As Byte() = Encoding.UTF8.GetBytes(form)
        Dim request As HttpWebRequest = CType(WebRequest.Create(ValidateUrl), HttpWebRequest)

        request.Method = "POST"
        request.ContentType = "application/x-www-form-urlencoded"
        request.ContentLength = payload.Length
        request.Timeout = TimeoutMs
        request.ReadWriteTimeout = TimeoutMs

        Using stream As Stream = request.GetRequestStream()
            stream.Write(payload, 0, payload.Length)
        End Using

        Using response As HttpWebResponse = CType(request.GetResponse(), HttpWebResponse)
            Using reader As New StreamReader(response.GetResponseStream(), Encoding.UTF8)
                Return reader.ReadToEnd()
            End Using
        End Using
    End Function

    ''' <summary>Адрес посетителя. Считается одним местом на весь сайт —
    ''' BrowserChallenge.ClientIp: отметка привязана к адресу, и стоит двум местам
    ''' посчитать его по-разному, как cookie перестанет сходиться и человек с пройденной
    ''' капчей начнёт получать отказ. Здесь была своя копия той же логики; её убрали,
    ''' когда отметку стали проверять ещё и ручки чата. Чат с заслонки потом сняли, но
    ''' копию назад не вернули: второе место считать адрес по-своему незачем.
    '''
    ''' Имя ReadClientIp, а не ClientIp, сохранено: VB не различает регистр, и переменная
    ''' clientIp рядом затенила бы одноимённую функцию.</summary>
    Private Shared Function ReadClientIp(context As HttpContext) As String
        Return BrowserChallenge.ClientIp(context.Request)
    End Function

    Public ReadOnly Property IsReusable As Boolean Implements IHttpHandler.IsReusable
        Get
            Return False
        End Get
    End Property
End Class
