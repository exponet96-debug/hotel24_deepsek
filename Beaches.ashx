<%@ WebHandler Language="VB" Class="BeachesHandler" %>

Imports System
Imports System.Collections.Generic
Imports System.Globalization
Imports System.Text
Imports System.Web
Imports HotelsApp

''' <summary>
''' Список пляжей города для вкладки "Пляжи" в модалке выбора точки поиска (#locationModal,
''' Landing.aspx) — подгружается по AJAX при переключении на эту вкладку (см. loadBeaches
''' в landing.js), а не рендерится сразу в разметке страницы (тот же приём, что и у станций
''' метро/районов — см. MetroStations.ashx/Districts.ashx). Сама выборка (и OBJECT_ID-проверка
''' на случай отсутствия таблицы beaches в БД) — в HotelsDb.GetBeachesForCity, тот же кэш на
''' HttpRuntime.Cache, что уже использует Landing.aspx для проверки "есть ли вообще пляжи
''' у города" (AvailableBeaches).
'''
''' Запрос:  GET Beaches.ashx?s_city=1
''' Ответ:   [{"id":506,"name":"Адалар","lat":36.8782764,"lng":30.7047613}, ...]
''' </summary>
Public Class BeachesHandler
    Implements IHttpHandler

    Public Sub ProcessRequest(context As HttpContext) Implements IHttpHandler.ProcessRequest
        context.Response.ContentType = "application/json; charset=utf-8"
        ' New UTF8Encoding(False), а не статический Encoding.UTF8 — тот пишет BOM в начало
        ' ответа (3 служебных байта), а fetch().then(r => r.json()) в браузере ломается на
        ' JSON с BOM (см. тот же приём в Districts.ashx/MetroStations.ashx).
        context.Response.ContentEncoding = New UTF8Encoding(False)

        Dim cityIdRaw As String = context.Request.QueryString("s_city")
        Dim cityId As Integer
        If String.IsNullOrEmpty(cityIdRaw) OrElse Not Integer.TryParse(cityIdRaw, cityId) Then
            context.Response.Write("[]")
            Return
        End If

        Dim items As List(Of HotelsDb.BeachInfo) = HotelsDb.GetBeachesForCity(cityId)

        Dim inv As CultureInfo = CultureInfo.InvariantCulture
        Dim sb As New StringBuilder()
        sb.Append("[")
        For i As Integer = 0 To items.Count - 1
            If i > 0 Then
                sb.Append(",")
            End If
            Dim item As HotelsDb.BeachInfo = items(i)
            sb.Append("{""id"":").Append(item.BeachId).Append(",")
            sb.Append("""name"":""").Append(JsonEscape(item.BeachName)).Append(""",")
            sb.Append("""lat"":").Append(item.Latitude.ToString(inv)).Append(",")
            sb.Append("""lng"":").Append(item.Longitude.ToString(inv)).Append("}")
        Next
        sb.Append("]")

        context.Response.Write(sb.ToString())
    End Sub

    Private Function JsonEscape(value As String) As String
        If value Is Nothing Then
            Return ""
        End If
        Return value.Replace("\", "\\").Replace("""", "\""").Replace(vbCr, "").Replace(vbLf, " ")
    End Function

    Public ReadOnly Property IsReusable() As Boolean Implements IHttpHandler.IsReusable
        Get
            Return True
        End Get
    End Property
End Class
