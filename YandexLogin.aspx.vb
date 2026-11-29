Imports System
Imports HotelsApp

''' <summary>
''' Возвращение от Яндекса и начало перехода к нему: /yandex-login
'''
''' Один адрес на оба конца пути — так его проще держать в приложении на oauth.yandex.ru
''' (адрес возврата там сверяется посимвольно) и незачем заводить вторую страницу:
'''   адрес без параметров  — человек нажал кнопку, уводим его к Яндексу;
'''   адрес с code и state  — Яндекс вернул человека, заканчиваем вход;
'''   адрес с error         — человек на стороне Яндекса отказался.
'''
''' Разметки у страницы почти нет: при удачном входе она отвечает переходом, и человек её
''' не видит вовсе. Показывать ей есть что только при отказе.
'''
''' Имя класса YandexLoginPage, а не YandexLogin: страница видит пространство имён
''' HotelsApp целиком (Imports), и одноимённый класс сделал бы обращение к нему
''' неоднозначным для компилятора.
''' </summary>
Public Class YandexLoginPage
    Inherits System.Web.UI.Page

    Protected Property Problem As String = ""

    Protected Sub Page_Load(sender As Object, e As EventArgs)
        Response.AppendHeader("Cache-Control", "no-store")
        Response.AppendHeader("X-Robots-Tag", "noindex, nofollow")

        Dim code As String = If(Request.QueryString("code"), "")
        Dim denied As String = If(Request.QueryString("error"), "")

        If Not YandexLogin.IsEnabled() Then
            Problem = "Вход через Яндекс на сайте не настроен."
            Exit Sub
        End If

        ' Ни кода, ни отказа — значит человек только что нажал кнопку. Уводим его решать.
        '
        ' Вошедшего — только если он сам попросил привязать Яндекс к своей записи
        ' (/yandex-login?link=1, кнопка в кабинете). Без этой просьбы вошедшему здесь
        ' делать нечего, и он отправляется в кабинет.
        If code.Length = 0 AndAlso denied.Length = 0 Then
            If Accounts.Current() IsNot Nothing AndAlso Request.QueryString("link") <> "1" Then
                Response.Redirect("/account", True)
                Exit Sub
            End If

            Response.Redirect(YandexLogin.Begin(Context), True)
            Exit Sub
        End If

        Dim email As String = ""
        Dim externalId As String = ""
        Dim detail As String = ""
        Dim failure As String = YandexLogin.Finish(Context, email, externalId, detail)

        If failure.Length > 0 Then
            Problem = failure
            AddDetail(detail)
            Exit Sub
        End If

        ' Человек вернулся, уже будучи вошедшим, — значит он привязывал Яндекс к своей
        ' записи (кнопка в кабинете). Тогда никого не ищем: привязываем к ней, какой бы
        ' адрес Яндекс ни назвал. Это и есть смысл привязки — связать ДВА разных способа
        ' входа в ОДНУ запись.
        Dim current As AccountRow = Accounts.Current()

        If current IsNot Nothing Then
            Dim linkDetail As String = ""

            If Not ExternalLogins.Link(current.Id, ExternalLogins.YandexProvider, externalId, email, linkDetail) Then
                Problem = "Привязать Яндекс не получилось."
                AddDetail(linkDetail)
                Exit Sub
            End If

            ' Сразу в раздел «Вход и пароль»: человек нажимал привязку именно там,
            ' и возвращать его в начало кабинета значило бы прятать результат.
            Response.Redirect("/account?tab=access&linked=1", True)
            Exit Sub
        End If

        ' Сначала ищем по связи, и только потом по почте. Порядок важен: почту у Яндекса
        ' человек может сменить, и тогда поиск по ней нашёл бы «нового» человека и завёл
        ' ему вторую, пустую запись. Постоянный номер такого не допускает.
        Dim found As AccountRow = Nothing
        Dim linkedId As String = ExternalLogins.AccountOf(ExternalLogins.YandexProvider, externalId, detail)

        If linkedId.Length > 0 Then
            found = Accounts.FindById(linkedId, detail)
        End If

        ' Связи нет — значит это или первый вход через Яндекс, или запись заведена
        ' паролем на тот же адрес. Почту назвал Яндекс, и он за неё ручается:
        ' подтверждать её письмом не нужно.
        If found Is Nothing Then
            found = Accounts.FindByEmail(email, detail)
        End If

        If detail.Length > 0 Then
            Problem = "Войти сейчас не получилось. Попробуйте позже."
            AddDetail(detail)
            Exit Sub
        End If

        If found Is Nothing Then
            If Not Accounts.AllowRegistration(Request) Then
                Problem = "Слишком много регистраций с этого адреса. Попробуйте через час."
                Exit Sub
            End If

            failure = Accounts.RegisterExternal(email, found, detail)

            If failure.Length > 0 Then
                Problem = failure
                AddDetail(detail)
                Exit Sub
            End If

            Remember(found, externalId, email)
            Accounts.SignInCookie(Context, found)
            Response.Redirect("/account?welcome=1", True)
            Exit Sub
        End If

        ' Запрет входа, выставленный не нами (LockoutEnd), уважаем и здесь: обойти его
        ' через Яндекс было бы странно.
        If found.Locked Then
            Problem = "Вход в эту учётную запись закрыт до " & found.LockedUntil & "."
            Exit Sub
        End If

        Remember(found, externalId, email)
        Accounts.SignInCookie(Context, found)
        Response.Redirect("/account", True)
    End Sub

    ''' <summary>
    ''' Запомнить связь «эта запись — тот самый человек у Яндекса», чтобы следующий вход
    ''' нашёлся по номеру, а не по почте.
    '''
    ''' Молча: таблицы связей может не быть вовсе (её создавали не мы), и это не повод
    ''' не пускать человека — вход и без неё работает, просто по почте.
    ''' </summary>
    Private Sub Remember(row As AccountRow, externalId As String, email As String)
        If row Is Nothing OrElse externalId.Length = 0 Then
            Exit Sub
        End If

        Dim linkDetail As String = ""

        ExternalLogins.Link(row.Id, ExternalLogins.YandexProvider, externalId, email, linkDetail)
    End Sub

    ''' <summary>
    ''' Подробность отказа — только владельцу: в ответе Яндекса бывает и секрет приложения
    ''' в виде "неверный client_secret", и адрес возврата, и служебные коды.
    ''' </summary>
    Private Sub AddDetail(detail As String)
        If detail.Length > 0 AndAlso OwnerAccess.IsOwnerRequest(Request) Then
            Problem &= " (" & detail & ")"
        End If
    End Sub
End Class
