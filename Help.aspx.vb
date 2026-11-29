Imports System
Imports System.Collections.Generic
Imports HotelsApp

''' <summary>
''' Страница "Как искать гостиницу" — статический текст-инструкция, без обращений к БД.
''' </summary>
Public Class HelpPage
    Inherits System.Web.UI.Page

    Protected Function RenderBreadcrumbs() As String
        Dim items As New List(Of HotelsFormat.BreadcrumbItem) From {
            New HotelsFormat.BreadcrumbItem("Главная", "/"),
            New HotelsFormat.BreadcrumbItem("Как искать гостиницу", "")
        }
        Return HotelsFormat.RenderBreadcrumbs(items)
    End Function
End Class
