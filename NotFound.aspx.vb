Imports System
Imports HotelsApp

''' <summary>
''' Страница "404 — не найдено" — открывается через catch-all в web.config (см.
''' Rewrites_notfound) для любого адреса, не подошедшего ни под одно другое правило
''' и не совпадающего с реальным файлом/директорией на диске. Response.StatusCode
''' выставляется явно (а не через customErrors/httpErrors IIS) — при URL Rewrite
''' на статичную страницу IIS сам по себе вернул бы 200, хотя адрес не найден.
''' </summary>
Public Class NotFoundPage
    Inherits System.Web.UI.Page

    Protected Sub Page_Load(sender As Object, e As EventArgs) Handles Me.Load
        Response.StatusCode = 404
        Response.TrySkipIisCustomErrors = True
    End Sub
End Class
