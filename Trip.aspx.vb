Imports System
Imports System.Collections.Generic
Imports System.Globalization
Imports System.Web
Imports System.Web.Script.Serialization
Imports HotelsApp

''' <summary>
''' Сохранённый план поездки: /trip?id=...
'''
''' Показывает то, что помощник собрал и человек сохранил: дорогу, жильё и слова
''' помощника. Чужой план по подобранному номеру не открыть — запись ищется ВСЕГДА вместе
''' с учётной записью (TripPlans.One).
'''
''' Главное про содержимое: это СНИМОК на день сохранения, а не живые данные. Цены и
''' наличие меняются каждый день, поэтому страница прямо пишет дату снимка и зовёт искать
''' заново, а не выдаёт вчерашнюю цену за сегодняшнюю.
'''
''' Снимок пришёл из браузера (сервер прошлый ответ помощника не помнит), поэтому
''' разбирается он терпимо — чего нет, того нет, — и КАЖДОЕ значение уходит в разметку
''' через HotelsFormat.H.
''' </summary>
Public Class TripPage
    Inherits System.Web.UI.Page

    Protected Property Plan As TripPlan = Nothing
    Protected Property Problem As String = ""

    ''' <summary>Рейсы и гостиницы из снимка — разобранные, но не проверенные.</summary>
    Protected Property Routes As New List(Of Dictionary(Of String, Object))
    Protected Property Hotels As New List(Of Dictionary(Of String, Object))

    Protected Sub Page_Load(sender As Object, e As EventArgs)
        Response.AppendHeader("Cache-Control", "no-store")
        Response.AppendHeader("X-Robots-Tag", "noindex, nofollow")

        Dim current As AccountRow = Accounts.Current()

        If current Is Nothing Then
            Response.Redirect("/login", True)
            Exit Sub
        End If

        Dim planId As Long = 0

        Long.TryParse(If(Request.QueryString("id"), ""), NumberStyles.Integer,
                      CultureInfo.InvariantCulture, planId)

        Dim detail As String = ""

        Plan = TripPlans.One(current.Id, planId, detail)

        If Plan Is Nothing Then
            Problem = "Такой поездки нет — возможно, вы её убрали."

            If detail.Length > 0 AndAlso OwnerAccess.IsOwnerRequest(Request) Then
                Problem &= " (" & detail & ")"
            End If

            Exit Sub
        End If

        ReadSnapshot(Plan.Snapshot)
    End Sub

    ''' <summary>
    ''' Разобрать снимок. Любая беда здесь — это «показать нечего», а не ошибка страницы:
    ''' сам план (куда, когда, слова помощника) лежит в отдельных колонках и виден всегда.
    ''' </summary>
    Private Sub ReadSnapshot(json As String)
        If String.IsNullOrEmpty(json) Then
            Exit Sub
        End If

        Try
            Dim serializer As New JavaScriptSerializer()

            serializer.MaxJsonLength = Integer.MaxValue

            Dim root As Dictionary(Of String, Object) =
                TryCast(serializer.Deserialize(Of Dictionary(Of String, Object))(json),
                        Dictionary(Of String, Object))

            If root Is Nothing Then
                Exit Sub
            End If

            Routes = Rows(root, "routes")
            Hotels = Rows(root, "hotels")
        Catch ex As Exception
            ' Снимок не разобрался — покажем план без него.
        End Try
    End Sub

    Private Shared Function Rows(root As Dictionary(Of String, Object), key As String) As List(Of Dictionary(Of String, Object))
        Dim items As New List(Of Dictionary(Of String, Object))

        If root Is Nothing OrElse Not root.ContainsKey(key) Then
            Return items
        End If

        Dim list As Object() = TryCast(root(key), Object())

        If list Is Nothing Then
            Return items
        End If

        For Each item As Object In list
            Dim row As Dictionary(Of String, Object) = TryCast(item, Dictionary(Of String, Object))

            If row IsNot Nothing Then
                items.Add(row)
            End If
        Next

        Return items
    End Function

    ''' <summary>
    ''' Значение поля снимка строкой. Нет поля — пустая строка.
    '''
    ''' Имя Field, а не Value: Value в VB — контекстное слово (им называется входящее
    ''' значение в аксессоре Set свойства), и давать его методу, который зовут из
    ''' разметки, значит спорить с компилятором без нужды.
    ''' </summary>
    Protected Function Field(row As Dictionary(Of String, Object), key As String) As String
        If row Is Nothing OrElse Not row.ContainsKey(key) OrElse row(key) Is Nothing Then
            Return ""
        End If

        Return Convert.ToString(row(key), CultureInfo.InvariantCulture)
    End Function

    ''' <summary>Когда план сохранён — словами, московским временем.</summary>
    Protected Function SavedText() As String
        If Plan Is Nothing OrElse Plan.SavedAt = DateTime.MinValue Then
            Return ""
        End If

        Return Plan.SavedAt.AddHours(3).ToString("d MMMM yyyy", New CultureInfo("ru-RU"))
    End Function

    ''' <summary>
    ''' Адрес поиска жилья с теми же городом и датами: цены в снимке вчерашние, и человеку
    ''' нужен способ посмотреть сегодняшние одним нажатием.
    ''' </summary>
    Protected Function SearchAgainUrl() As String
        If Plan Is Nothing OrElse Plan.ToCity.Length = 0 Then
            Return "/online"
        End If

        Dim path As String = "/online?yq=" & HttpUtility.UrlEncode(Plan.ToCity)

        If Plan.CheckIn.Length > 0 AndAlso Plan.CheckOut.Length > 0 Then
            path &= "&checkin=" & Plan.CheckIn & "&checkout=" & Plan.CheckOut
        End If

        If Plan.Adults > 0 Then
            path &= "&adults=" & Plan.Adults.ToString(CultureInfo.InvariantCulture)
        End If

        Return path
    End Function

    ''' <summary>Адрес расписаний с теми же городами и датой.</summary>
    Protected Function RaspUrl() As String
        If Plan Is Nothing OrElse Plan.FromCity.Length = 0 OrElse Plan.ToCity.Length = 0 Then
            Return ""
        End If

        Dim path As String = "/rasp?from=" & HttpUtility.UrlEncode(Plan.FromCity) &
                             "&to=" & HttpUtility.UrlEncode(Plan.ToCity)

        If Plan.TravelDate.Length > 0 Then
            path &= "&date=" & Plan.TravelDate
        End If

        Return path
    End Function

    Protected Function RenderBreadcrumbs() As String
        Dim items As New List(Of HotelsFormat.BreadcrumbItem) From {
            New HotelsFormat.BreadcrumbItem("Главная", "/"),
            New HotelsFormat.BreadcrumbItem("Личный кабинет", "/account"),
            New HotelsFormat.BreadcrumbItem("Поездка", "")
        }
        Return HotelsFormat.RenderBreadcrumbs(items)
    End Function
End Class
