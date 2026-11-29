Imports System
Imports System.Collections.Generic
Imports System.Globalization
Imports HotelsApp

''' <summary>
''' Политика обработки персональных данных: /privacy
'''
''' Статический текст, без обращений к базе. Код-behind здесь только ради общей
''' структуры страницы и даты последнего изменения.
'''
''' Про дату. Она НЕ берётся из DateTime.Today: политика — документ, и дата в нём должна
''' меняться тогда, когда меняется текст, а не каждую ночь сама собой. Поэтому дата стоит
''' константой, и правит её тот, кто правит текст.
''' </summary>
Public Class PrivacyPage
    Inherits System.Web.UI.Page

    ''' <summary>
    ''' Когда текст политики последний раз менялся. Меняя политику, поменяйте и эту дату —
    ''' на неё смотрят и посетитель, и проверяющий.
    ''' </summary>
    Private Const UpdatedOn As String = "2026-11-03"

    Protected ReadOnly Property UpdatedText As String
        Get
            Dim parsed As Date

            If Date.TryParseExact(UpdatedOn, "yyyy-MM-dd", CultureInfo.InvariantCulture,
                                  DateTimeStyles.None, parsed) Then
                Return parsed.ToString("d MMMM yyyy", New CultureInfo("ru-RU"))
            End If

            Return UpdatedOn
        End Get
    End Property

    Protected Function RenderBreadcrumbs() As String
        Dim items As New List(Of HotelsFormat.BreadcrumbItem) From {
            New HotelsFormat.BreadcrumbItem("Главная", "/"),
            New HotelsFormat.BreadcrumbItem("Политика обработки персональных данных", "")
        }
        Return HotelsFormat.RenderBreadcrumbs(items)
    End Function
End Class
