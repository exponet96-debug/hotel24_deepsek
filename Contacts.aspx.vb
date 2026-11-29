Imports System
Imports System.Collections.Generic
Imports HotelsApp

''' <summary>
''' Страница "Контакты" — статический текст, без обращений к БД.
''' </summary>
Public Class ContactsPage
    Inherits System.Web.UI.Page

    Protected Function RenderBreadcrumbs() As String
        Dim items As New List(Of HotelsFormat.BreadcrumbItem) From {
            New HotelsFormat.BreadcrumbItem("Главная", "/"),
            New HotelsFormat.BreadcrumbItem("Контакты", "")
        }
        Return HotelsFormat.RenderBreadcrumbs(items)
    End Function
End Class
