Imports System
Imports System.Collections.Generic
Imports HotelsApp

''' <summary>
''' Страница "О нас" — статический текст, без обращений к БД.
''' </summary>
Public Class AboutPage
    Inherits System.Web.UI.Page

    Protected Function RenderBreadcrumbs() As String
        Dim items As New List(Of HotelsFormat.BreadcrumbItem) From {
            New HotelsFormat.BreadcrumbItem("Главная", "/"),
            New HotelsFormat.BreadcrumbItem("О нас", "")
        }
        Return HotelsFormat.RenderBreadcrumbs(items)
    End Function
End Class
