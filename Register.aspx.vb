Imports System
Imports System.Collections.Generic
Imports HotelsApp

''' <summary>
''' Регистрация: /register
'''
''' Форма обычная, без серверных элементов и без состояния вида (ViewState) — страница сама
''' читает Request.Form. Так устроены и остальные страницы сайта: состояние вида на них
''' выключено, а польза от серверных элементов здесь нулевая — полей три.
'''
''' Что защищает форму:
'''   1. разовый ключ (Accounts.FormToken) — от отправки формы с чужого сайта;
'''   2. капча — та же, что у заслонки каталога: виджет отправляет ответ на
'''      /captchacheck.ashx, тот спрашивает Яндекс и ставит подписанную cookie, а мы
'''      проверяем cookie. Нет секретного ключа капчи — капчи нет вовсе (проверять её ответ
'''      всё равно нечем), и остаются пункты 1 и 3;
'''   3. потолок по адресу — три регистрации в час (Accounts.AllowRegistration).
'''
''' Страница закрыта от поисковиков (noindex): в выдаче ей делать нечего.
''' </summary>
Public Class RegisterPage
    Inherits System.Web.UI.Page

    ''' <summary>Что не так — красной строкой над формой.</summary>
    Protected Property Problem As String = ""

    ''' <summary>Разовый ключ формы, он же в cookie.</summary>
    Protected Property FormKey As String = ""

    ''' <summary>Нужно ли показывать капчу.</summary>
    Protected Property NeedCaptcha As Boolean = False

    ''' <summary>Что человек уже написал в поле почты — чтобы не набирать заново.</summary>
    Protected Property EmailValue As String = ""

    ''' <summary>Разбор для владельца (/register?diag=1) — что видно про таблицу.</summary>
    Protected Property DiagText As String = ""

    ''' <summary>Открытый ключ капчи — он не секрет, см. Global.asax.</summary>
    Protected ReadOnly Property CaptchaSiteKey As String
        Get
            Return "ysc1_3G9A8ChoNEVNzdHQtH9SFuqzzmFmjd66EEI3J9FJ662444ec"
        End Get
    End Property

    ''' <summary>Настроен ли вход через Яндекс — от этого зависит, есть ли кнопка.</summary>
    Protected ReadOnly Property YandexEnabled As Boolean
        Get
            Return YandexLogin.IsEnabled()
        End Get
    End Property

    Protected Sub Page_Load(sender As Object, e As EventArgs)
        Response.AppendHeader("Cache-Control", "no-store")

        ' Запрет на выдачу — ещё и заголовком, не только тегом meta в разметке. Тег
        ' поисковик видит только там, где есть разметка, а страница отвечает и переходом
        ' (302 на /login, на /account), и у такого ответа тела нет вовсе.
        Response.AppendHeader("X-Robots-Tag", "noindex, nofollow")

        ' Уже вошёл — регистрировать нечего.
        If Accounts.Current() IsNot Nothing Then
            Response.Redirect("/account", True)
            Exit Sub
        End If

        FormKey = Accounts.FormToken(Context)
        NeedCaptcha = Accounts.CaptchaNeeded(Request)

        If Request.QueryString("diag") = "1" AndAlso OwnerAccess.IsOwnerRequest(Request) Then
            DiagText = Accounts.Diagnose()
        End If

        If Not String.Equals(Request.HttpMethod, "POST", StringComparison.OrdinalIgnoreCase) Then
            Exit Sub
        End If

        EmailValue = Accounts.CleanEmail(Request.Form("email"))

        Dim password As String = If(Request.Form("password"), "")
        Dim again As String = If(Request.Form("password2"), "")

        ' Разовый ключ не сошёлся — чаще всего страница просто долго лежала открытой или
        ' cookie выключены. Говорим об этом словами, а не "ошибка 400".
        If Not Accounts.FormTokenValid(Context) Then
            Problem = "Форма устарела. Проверьте, что cookie включены, и отправьте ещё раз."
            Exit Sub
        End If

        If NeedCaptcha Then
            Problem = "Подтвердите, что вы не робот."
            Exit Sub
        End If

        If Not String.Equals(password, again, StringComparison.Ordinal) Then
            Problem = "Пароли не совпадают."
            Exit Sub
        End If

        If Not Accounts.AllowRegistration(Request) Then
            Problem = "Слишком много регистраций с этого адреса. Попробуйте через час."
            Exit Sub
        End If

        Dim created As AccountRow = Nothing
        Dim detail As String = ""
        Dim failure As String = Accounts.Register(EmailValue, password, created, detail)

        If failure.Length > 0 Then
            Problem = failure

            ' Сообщение базы — только владельцу: в нём бывают имена и строение таблицы.
            If detail.Length > 0 AndAlso OwnerAccess.IsOwnerRequest(Request) Then
                Problem &= " (" & detail & ")"
            End If

            Exit Sub
        End If

        ' Записали — сразу впускаем: заставлять человека входить паролем, который он
        ' только что придумал, незачем.
        Accounts.SignInCookie(Context, created)

        ' Письмо с подтверждением. Не ушло (почта не настроена, сервер не ответил) — это не
        ' повод отменять регистрацию: учётная запись работает и с неподтверждённой почтой, а
        ' письмо можно попросить заново в кабинете.
        Accounts.SendConfirmLetter(created)

        ' Переходом, а не разметкой в ответ на POST: иначе обновление страницы отправляло бы
        ' форму заново.
        Response.Redirect("/account?welcome=1", True)
    End Sub

    Protected Function RenderBreadcrumbs() As String
        Dim items As New List(Of HotelsFormat.BreadcrumbItem) From {
            New HotelsFormat.BreadcrumbItem("Главная", "/"),
            New HotelsFormat.BreadcrumbItem("Регистрация", "")
        }
        Return HotelsFormat.RenderBreadcrumbs(items)
    End Function
End Class
