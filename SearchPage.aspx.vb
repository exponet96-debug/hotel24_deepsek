Imports System
Imports System.Collections.Generic
Imports System.Web
Imports HotelsApp

''' <summary>
''' Страница /search (правило Rewrites_search в web.config) — только форма поиска гостиниц
''' и ничего лишнего. Нужна как постоянный адрес "начать поиск": на него можно вести из
''' писем, из меню и с чужих страниц, не завися от того, как устроена главная.
'''
''' Сам поиск живёт на /online (Search_yandex.aspx) — форма отправляется туда.
''' </summary>
Public Class SearchPage
    Inherits System.Web.UI.Page

    ''' <summary>
    ''' WebSite/SearchAction ведёт сюда GET-шаблоном /search?yq={search_term_string}.
    ''' /online принимает только подписанные параметры, поэтому сервер сам подписывает
    ''' один текстовый запрос и уводит на настоящую выдачу. Без yq страница остаётся
    ''' обычной формой поиска.
    ''' </summary>
    Protected Sub Page_Load(sender As Object, e As EventArgs) Handles Me.Load
        If Not String.Equals(Request.HttpMethod, "GET", StringComparison.OrdinalIgnoreCase) Then Return
        Dim raw As String = Request.QueryString("yq")
        If raw Is Nothing Then Return
        Dim term As String = raw.Trim()
        If term.Length = 0 Then Return
        If term.Length > 200 Then term = term.Substring(0, 200)

        Dim values As New Dictionary(Of String, String)(StringComparer.OrdinalIgnoreCase) From {{"yq", term}}
        Dim signature As String = SearchUrlSignature.Compute(Function(name) If(values.ContainsKey(name), values(name), ""))
        Dim url As String = "/online?yq=" & HttpUtility.UrlEncode(term)
        If signature.Length > 0 Then url &= "&" & SearchUrlSignature.ParamName & "=" & HttpUtility.UrlEncode(signature)
        Response.Redirect(url, False)
        Context.ApplicationInstance.CompleteRequest()
    End Sub

    Protected Function RenderBreadcrumbs() As String
        Dim items As New List(Of HotelsFormat.BreadcrumbItem) From {
            New HotelsFormat.BreadcrumbItem("Главная", "/"),
            New HotelsFormat.BreadcrumbItem("Поиск гостиниц", "")
        }

        Return HotelsFormat.RenderBreadcrumbs(items)
    End Function
End Class
