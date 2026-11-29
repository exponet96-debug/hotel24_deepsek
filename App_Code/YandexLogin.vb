Imports System
Imports System.Collections.Generic
Imports System.Configuration
Imports System.Globalization
Imports System.IO
Imports System.Net
Imports System.Security.Cryptography
Imports System.Text
Imports System.Web
Imports System.Web.Script.Serialization

Namespace HotelsApp

    ''' <summary>
    ''' Вход через Яндекс (протокол OAuth 2.0) — кнопка на /register и /login.
    '''
    ''' Как это выглядит целиком:
    '''   1. человек жмёт кнопку и попадает на /yandex-login без параметров;
    '''   2. мы выписываем разовый ключ перехода (state), кладём его в cookie и уводим
    '''      человека на oauth.yandex.ru — решать, доверяет ли он нам свою почту;
    '''   3. Яндекс возвращает его на тот же /yandex-login, но уже с code и тем же state;
    '''   4. мы меняем code на токен (это запрос с нашего сервера, с секретом приложения),
    '''      спрашиваем по токену почту и дальше работаем как с обычным входом: почта
    '''      знакомая — пускаем, незнакомая — заводим запись (Accounts.RegisterExternal).
    '''
    ''' Зачем state. Без него кто угодно мог бы подсунуть человеку ссылку возврата со своим
    ''' code и войти в НАШ сайт под СВОЕЙ учётной записью Яндекса в чужом браузере. Ключ
    ''' лежит в cookie, которую чужой сайт прочитать не может, и обязан совпасть.
    '''
    ''' Почему токен меняется здесь, на сервере, а не в браузере: обмен требует секрета
    ''' приложения, и браузеру его показывать нельзя.
    '''
    ''' Настройки (appSettings; раздел на боевом сервере зашифрован RSA — порядок тот же,
    ''' что с ключом Cloud.ru: расшифровать, дописать, зашифровать обратно):
    '''   YandexOAuthClientId     — идентификатор приложения с oauth.yandex.ru;
    '''   YandexOAuthClientSecret — его секрет, в репозитории его нет и быть не должно.
    ''' Нет хотя бы одной — кнопки на страницах нет вовсе, а /yandex-login честно говорит,
    ''' что вход через Яндекс не настроен. Выдумывать за владельца приложение нельзя.
    '''
    ''' В самом приложении на oauth.yandex.ru должны быть: право «Доступ к адресу
    ''' электронной почты» (login:email) и адрес возврата ровно
    ''' https://www.hotel24.ru/yandex-login — Яндекс сверяет его посимвольно.
    ''' </summary>
    Public Class YandexLogin

        Public Const ClientIdAppSettingName As String = "YandexOAuthClientId"
        Public Const ClientSecretAppSettingName As String = "YandexOAuthClientSecret"

        ''' <summary>Куда уводим человека решать.</summary>
        Private Const AuthorizeEndpoint As String = "https://oauth.yandex.ru/authorize"

        ''' <summary>Куда меняем code на токен — запрос с нашего сервера.</summary>
        Private Const TokenEndpoint As String = "https://oauth.yandex.ru/token"

        ''' <summary>Откуда берём почту по токену.</summary>
        Private Const InfoEndpoint As String = "https://login.yandex.ru/info?format=json"

        ''' <summary>Адрес возврата. Тот же самый должен стоять в приложении на Яндексе.</summary>
        Public Const RedirectUri As String = "https://www.hotel24.ru/yandex-login"

        ''' <summary>Имя cookie с разовым ключом перехода.</summary>
        Private Const StateCookieName As String = "h24_ys"

        Private Const TimeoutMs As Integer = 10000

        ''' <summary>Настроен ли вход через Яндекс.</summary>
        Public Shared Function IsEnabled() As Boolean
            Return ClientId().Length > 0 AndAlso ClientSecret().Length > 0
        End Function

        Private Shared Function ClientId() As String
            Return If(ConfigurationManager.AppSettings(ClientIdAppSettingName), "").Trim()
        End Function

        Private Shared Function ClientSecret() As String
            Return If(ConfigurationManager.AppSettings(ClientSecretAppSettingName), "").Trim()
        End Function

        ''' <summary>
        ''' Начало перехода: выписать разовый ключ, положить его в cookie и вернуть адрес,
        ''' на который надо отправить человека.
        ''' </summary>
        Public Shared Function Begin(context As HttpContext) As String
            Dim state As String = RandomHex(16)
            Dim cookie As New HttpCookie(StateCookieName, state)

            cookie.Path = "/"
            cookie.HttpOnly = True

            ' Ключ живёт ровно столько, сколько человек решает на стороне Яндекса.
            cookie.Expires = DateTime.Now.AddMinutes(30)

            If context.Request IsNot Nothing AndAlso context.Request.IsSecureConnection Then
                cookie.Secure = True
            End If

            context.Response.Cookies.Add(cookie)

            Return AuthorizeEndpoint &
                   "?response_type=code" &
                   "&client_id=" & HttpUtility.UrlEncode(ClientId()) &
                   "&redirect_uri=" & HttpUtility.UrlEncode(RedirectUri) &
                   "&state=" & HttpUtility.UrlEncode(state)
        End Function

        ''' <summary>
        ''' Возвращение от Яндекса. В email приезжает подтверждённый им адрес, в detail —
        ''' подробность для владельца. Ответ "" означает «всё в порядке».
        ''' </summary>
        Public Shared Function Finish(context As HttpContext, ByRef email As String,
                                      ByRef externalId As String, ByRef detail As String) As String
            email = ""
            externalId = ""
            detail = ""

            If Not IsEnabled() Then
                Return "Вход через Яндекс на сайте не настроен."
            End If

            Dim denied As String = If(context.Request.QueryString("error"), "")

            If denied.Length > 0 Then
                detail = denied & " " & If(context.Request.QueryString("error_description"), "")

                ' Человек просто передумал на странице Яндекса — это не ошибка сайта.
                Return "Вход через Яндекс не состоялся."
            End If

            Dim code As String = If(context.Request.QueryString("code"), "")

            If code.Length = 0 Then
                Return "Яндекс не вернул код подтверждения."
            End If

            ' Разовый ключ должен совпасть с тем, что мы клали в cookie перед уходом.
            Dim sent As String = If(context.Request.QueryString("state"), "")
            Dim saved As HttpCookie = context.Request.Cookies(StateCookieName)

            If saved Is Nothing OrElse saved.Value.Length = 0 OrElse
               Not String.Equals(sent, saved.Value, StringComparison.Ordinal) Then
                detail = "state не совпал"
                Return "Переход устарел. Нажмите «Войти через Яндекс» ещё раз."
            End If

            ClearState(context)

            Dim token As String = Exchange(code, detail)

            If token.Length = 0 Then
                Return "Яндекс не подтвердил вход. Попробуйте ещё раз."
            End If

            email = Profile(token, externalId, detail)

            If email.Length = 0 Then
                Return "Яндекс не дал адрес почты — войдите обычным способом."
            End If

            Return ""
        End Function

        Private Shared Sub ClearState(context As HttpContext)
            Dim cookie As New HttpCookie(StateCookieName, "")

            cookie.Path = "/"
            cookie.Expires = New DateTime(2000, 1, 1)

            context.Response.Cookies.Add(cookie)
        End Sub

        ''' <summary>Обменять код на токен. Пустая строка — не вышло, причина в detail.</summary>
        Private Shared Function Exchange(code As String, ByRef detail As String) As String
            Dim form As String = "grant_type=authorization_code" &
                                 "&code=" & HttpUtility.UrlEncode(code) &
                                 "&client_id=" & HttpUtility.UrlEncode(ClientId()) &
                                 "&client_secret=" & HttpUtility.UrlEncode(ClientSecret()) &
                                 "&redirect_uri=" & HttpUtility.UrlEncode(RedirectUri)

            Dim answer As Dictionary(Of String, Object) = PostForm(TokenEndpoint, form, detail)

            If answer Is Nothing Then
                Return ""
            End If

            Return TextOf(answer, "access_token")
        End Function

        ''' <summary>
        ''' Почта по токену. Пустая строка — не вышло, причина в detail. В externalId
        ''' приезжает постоянный номер этого человека у Яндекса (поле id).
        '''
        ''' Номер нужен затем, что почту человек может и сменить, а связь «эта учётная
        ''' запись у нас — тот самый человек у Яндекса» должна пережить такую смену. Она
        ''' хранится в dbo.AspNetUserLogins (см. ExternalLogins в App_Code/AccountData.vb).
        ''' </summary>
        Private Shared Function Profile(token As String, ByRef externalId As String, ByRef detail As String) As String
            Try
                Dim request As HttpWebRequest = CType(WebRequest.Create(InfoEndpoint), HttpWebRequest)

                request.Method = "GET"
                request.Accept = "application/json"
                request.Timeout = TimeoutMs
                request.ReadWriteTimeout = TimeoutMs
                request.Headers.Add("Authorization", "OAuth " & token)

                Using response As HttpWebResponse = CType(request.GetResponse(), HttpWebResponse)
                    Using reader As New StreamReader(response.GetResponseStream(), Encoding.UTF8)
                        Dim serializer As New JavaScriptSerializer()
                        Dim answer As Dictionary(Of String, Object) =
                            TryCast(serializer.Deserialize(Of Dictionary(Of String, Object))(reader.ReadToEnd()),
                                    Dictionary(Of String, Object))

                        If answer Is Nothing Then
                            detail = "ответ login.yandex.ru не разобрался"
                            Return ""
                        End If

                        externalId = TextOf(answer, "id")

                        Dim address As String = TextOf(answer, "default_email")

                        ' Основного адреса может не быть, если человек не дал на него права,
                        ' — но тогда часто есть список. Берём первый: любой подтверждённый
                        ' Яндексом адрес нам одинаково годится.
                        If address.Length = 0 Then
                            address = FirstEmail(answer)
                        End If

                        If address.Length = 0 Then
                            detail = "в ответе нет ни default_email, ни emails"
                        End If

                        Return address
                    End Using
                End Using
            Catch ex As WebException
                detail = "login.yandex.ru: " & ex.Message & " " & ErrorBody(ex)
                Return ""
            Catch ex As Exception
                detail = "login.yandex.ru: " & ex.Message
                Return ""
            End Try
        End Function

        Private Shared Function PostForm(address As String, form As String, ByRef detail As String) As Dictionary(Of String, Object)
            Try
                Dim request As HttpWebRequest = CType(WebRequest.Create(address), HttpWebRequest)
                Dim payload As Byte() = Encoding.UTF8.GetBytes(form)

                request.Method = "POST"
                request.ContentType = "application/x-www-form-urlencoded"
                request.Accept = "application/json"
                request.Timeout = TimeoutMs
                request.ReadWriteTimeout = TimeoutMs
                request.ContentLength = payload.Length

                Using stream As Stream = request.GetRequestStream()
                    stream.Write(payload, 0, payload.Length)
                End Using

                Using response As HttpWebResponse = CType(request.GetResponse(), HttpWebResponse)
                    Using reader As New StreamReader(response.GetResponseStream(), Encoding.UTF8)
                        Dim serializer As New JavaScriptSerializer()

                        Return TryCast(serializer.Deserialize(Of Dictionary(Of String, Object))(reader.ReadToEnd()),
                                       Dictionary(Of String, Object))
                    End Using
                End Using
            Catch ex As WebException
                detail = "oauth.yandex.ru: " & ex.Message & " " & ErrorBody(ex)
                Return Nothing
            Catch ex As Exception
                detail = "oauth.yandex.ru: " & ex.Message
                Return Nothing
            End Try
        End Function

        ''' <summary>
        ''' Тело ответа при отказе — там Яндекс пишет, что именно не так (неверный секрет,
        ''' чужой адрес возврата). Видит его только владелец, на странице возврата.
        ''' </summary>
        Private Shared Function ErrorBody(ex As WebException) As String
            Try
                If ex.Response Is Nothing Then
                    Return ""
                End If

                Using reader As New StreamReader(ex.Response.GetResponseStream(), Encoding.UTF8)
                    Return reader.ReadToEnd()
                End Using
            Catch other As Exception
                Return ""
            End Try
        End Function

        Private Shared Function TextOf(answer As Dictionary(Of String, Object), key As String) As String
            If answer Is Nothing OrElse Not answer.ContainsKey(key) Then
                Return ""
            End If

            Dim value As Object = answer(key)

            If value Is Nothing Then
                Return ""
            End If

            Return Convert.ToString(value, CultureInfo.InvariantCulture).Trim()
        End Function

        ''' <summary>Первый адрес из списка emails, если он там есть.</summary>
        Private Shared Function FirstEmail(answer As Dictionary(Of String, Object)) As String
            If answer Is Nothing OrElse Not answer.ContainsKey("emails") Then
                Return ""
            End If

            Dim list As Object() = TryCast(answer("emails"), Object())

            If list Is Nothing OrElse list.Length = 0 Then
                Return ""
            End If

            If list(0) Is Nothing Then
                Return ""
            End If

            Return Convert.ToString(list(0), CultureInfo.InvariantCulture).Trim()
        End Function

        Private Shared Function RandomHex(count As Integer) As String
            Dim bytes As Byte() = New Byte(count - 1) {}

            Using rng As RandomNumberGenerator = RandomNumberGenerator.Create()
                rng.GetBytes(bytes)
            End Using

            Return BitConverter.ToString(bytes).Replace("-", "").ToLowerInvariant()
        End Function

        ''' <summary>Что видно про настройки — для владельца, /register?diag=1.</summary>
        Public Shared Function Describe() As String
            If Not IsEnabled() Then
                Return "вход через Яндекс: не настроен (нужны " & ClientIdAppSettingName &
                       " и " & ClientSecretAppSettingName & " в appSettings)"
            End If

            Return "вход через Яндекс: настроен, идентификатор приложения " & ClientId() &
                   ", адрес возврата " & RedirectUri
        End Function
    End Class

End Namespace
