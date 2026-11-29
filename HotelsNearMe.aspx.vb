Imports System
Imports System.Collections.Generic
Imports HotelsApp

''' <summary>
''' Страница "Отели рядом со мной" — статический шелл, вся логика на клиенте (geolocation
''' → редирект на /online?ya=1&amp;lat=..&amp;lng=..&amp;radius=10, см. &lt;script&gt; в
''' HotelsNearMe.aspx). Без обращений к БД — сама страница отелей не показывает, только
''' запрашивает координаты и передаёт их дальше в уже существующий поиск по месту.
''' </summary>
Public Class HotelsNearMePage
    Inherits System.Web.UI.Page

    Protected Function RenderBreadcrumbs() As String
        Dim items As New List(Of HotelsFormat.BreadcrumbItem) From {
            New HotelsFormat.BreadcrumbItem("Главная", "/"),
            New HotelsFormat.BreadcrumbItem("Отели рядом со мной", "")
        }
        Return HotelsFormat.RenderBreadcrumbs(items)
    End Function
End Class
