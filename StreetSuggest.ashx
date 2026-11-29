<%@ WebHandler Language="VB" Class="StreetSuggestHandler" %>

Imports System
Imports System.Text
Imports System.Web
Imports HotelsApp

''' <summary>
''' Автокомплит для поиска улицы в каталоге (Streets.aspx) — своя БД (z217499.dbo.street),
''' без обращений к внешним API. Запрос: GET StreetSuggest.ashx?s_city=1&amp;q=Тверск
''' Ответ: [{"name":"Тверская улица","street_id":123,"street_url":"tverskaya-ulica"}, ...]
''' </summary>
Public Class StreetSuggestHandler
    Implements IHttpHandler

    Public Sub ProcessRequest(context As HttpContext) Implements IHttpHandler.ProcessRequest
        context.Response.ContentType = "application/json; charset=utf-8"
        ' New UTF8Encoding(False), а не статический Encoding.UTF8 — тот пишет BOM в начало
        ' ответа, из-за которого JS-парсинг JSON (fetch/JSON.parse) может падать с ошибкой,
        ' хотя ответ выглядит нормальным (см. подробности в Districts.ashx).
        context.Response.ContentEncoding = New UTF8Encoding(False)

        Dim cityIdRaw As String = context.Request.QueryString("s_city")
        Dim q As String = context.Request.QueryString("q")

        Dim cityId As Integer
        If String.IsNullOrEmpty(cityIdRaw) OrElse Not Integer.TryParse(cityIdRaw, cityId) OrElse
           String.IsNullOrWhiteSpace(q) OrElse q.Trim().Length < 2 Then
            context.Response.Write("[]")
            Return
        End If

        Dim items As List(Of HotelsDb.StreetListItem) = HotelsDb.SuggestStreets(cityId, q, 10)

        Dim sb As New StringBuilder()
        sb.Append("[")
        For i As Integer = 0 To items.Count - 1
            If i > 0 Then
                sb.Append(",")
            End If
            Dim item As HotelsDb.StreetListItem = items(i)
            sb.Append("{""name"":""").Append(JsonEscape(item.StreetName)).Append(""",")
            sb.Append("""street_id"":").Append(item.StreetId).Append(",")
            sb.Append("""street_url"":""").Append(JsonEscape(item.StreetUrl)).Append("""}")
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
