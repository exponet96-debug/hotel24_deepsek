Imports System
Imports System.Collections.Generic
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

    Protected Function RenderBreadcrumbs() As String
        Dim items As New List(Of HotelsFormat.BreadcrumbItem) From {
            New HotelsFormat.BreadcrumbItem("Главная", "/"),
            New HotelsFormat.BreadcrumbItem("Поиск гостиниц", "")
        }

        Return HotelsFormat.RenderBreadcrumbs(items)
    End Function
End Class
