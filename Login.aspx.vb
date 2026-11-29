Imports System
Imports System.Collections.Generic
Imports HotelsApp

''' <summary>
''' Вход: /login
'''
''' Устройство то же, что у регистрации (см. Register.aspx.vb): обычная форма, разовый ключ
''' от отправки с чужого сайта, потолок попыток по адресу. Капчу на входе не показываем —
''' перебор пароля здесь ограничен счётчиком неудач по самой почте (Accounts.SignIn), а
''' живому человеку, который просто забыл пароль, капча на каждом заходе только мешает.
'''
''' Ответ при неверном пароле и при незнакомой почте один и тот же — иначе страница
''' превращается в список зарегистрированных адресов.
''' </summary>
Public Class LoginPage
    Inherits System.Web.UI.Page

    Protected Property Problem As String = ""
    Protected Property Notice As String = ""
    Protected Property FormKey As String = ""
    Protected Property EmailValue As String = ""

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

        If Accounts.Current() IsNot Nothing Then
            Response.Redirect("/account", True)
            Exit Sub
        End If

        FormKey = Accounts.FormToken(Context)

        If Request.QueryString("out") = "1" Then
            Notice = "Вы вышли из учётной записи."
        End If

        ' Сюда же приходит человек, который только что удалил свою запись (см.
        ' HandleErase в Account.aspx.vb): сказать об этом надо, а кабинета уже нет.
        If Request.QueryString("erased") = "1" Then
            Notice = "Учётная запись удалена. Избранное и связь с Яндексом удалены вместе с ней."
        End If

        If Not String.Equals(Request.HttpMethod, "POST", StringComparison.OrdinalIgnoreCase) Then
            Exit Sub
        End If

        EmailValue = Accounts.CleanEmail(Request.Form("email"))

        Dim password As String = If(Request.Form("password"), "")

        If Not Accounts.FormTokenValid(Context) Then
            Problem = "Форма устарела. Проверьте, что cookie включены, и отправьте ещё раз."
            Exit Sub
        End If

        If Not Accounts.AllowSignIn(Request) Then
            Problem = "Слишком много попыток входа с этого адреса. Попробуйте через час."
            Exit Sub
        End If

        Dim found As AccountRow = Nothing
        Dim detail As String = ""
        Dim failure As String = Accounts.SignIn(EmailValue, password, found, detail)

        If failure.Length > 0 Then
            Problem = failure

            If detail.Length > 0 AndAlso OwnerAccess.IsOwnerRequest(Request) Then
                Problem &= " (" & detail & ")"
            End If

            Exit Sub
        End If

        Accounts.SignInCookie(Context, found)
        Response.Redirect("/account", True)
    End Sub

    Protected Function RenderBreadcrumbs() As String
        Dim items As New List(Of HotelsFormat.BreadcrumbItem) From {
            New HotelsFormat.BreadcrumbItem("Главная", "/"),
            New HotelsFormat.BreadcrumbItem("Вход", "")
        }
        Return HotelsFormat.RenderBreadcrumbs(items)
    End Function
End Class
