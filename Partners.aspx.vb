Imports System
Imports System.Collections.Generic
Imports HotelsApp

Public Class PartnersPage
    Inherits System.Web.UI.Page

    Protected Function RenderBreadcrumbs() As String
        Dim items As New List(Of HotelsFormat.BreadcrumbItem) From {
            New HotelsFormat.BreadcrumbItem("Главная", "/"),
            New HotelsFormat.BreadcrumbItem("Партнёры", "")
        }
        Return HotelsFormat.RenderBreadcrumbs(items)
    End Function
End Class
