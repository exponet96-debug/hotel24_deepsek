<%@ WebHandler Language="VB" Class="RaspCitySuggestHandler" %>

Imports System
Imports System.Collections.Generic
Imports System.Text
Imports System.Web
Imports HotelsApp

''' <summary>
''' Автокомплит городов для формы расписаний (/rasp) — свой справочник (z217499.dbo.city),
''' без обращений к внешним API. Запрос: GET RaspCitySuggest.ashx?q=Тул
''' Ответ: [{"id":1234,"name":"Тула","region":"Тульская область"}, ...]
'''
''' Область идёт вместе с названием: одноимённых городов в справочнике много, и без неё
''' в списке подсказок получаются неразличимые строки.
''' </summary>
Public Class RaspCitySuggestHandler
    Implements IHttpHandler

    Private Const SuggestLimit As Integer = 8

    Public Sub ProcessRequest(context As HttpContext) Implements IHttpHandler.ProcessRequest
        context.Response.ContentType = "application/json; charset=utf-8"
        ' New UTF8Encoding(False), а не статический Encoding.UTF8 — тот пишет BOM в начало
        ' ответа, из-за которого JSON.parse в браузере падает на внешне нормальном ответе.
        context.Response.ContentEncoding = New UTF8Encoding(False)

        Dim q As String = context.Request.QueryString("q")
        If String.IsNullOrWhiteSpace(q) OrElse q.Trim().Length < 2 Then
            context.Response.Write("[]")
            Return
        End If

        Dim items As List(Of HotelsDb.PartCityListItem) = HotelsDb.FindCitiesByNamePrefix(q.Trim(), SuggestLimit)

        Dim sb As New StringBuilder()
        sb.Append("[")
        For i As Integer = 0 To items.Count - 1
            If i > 0 Then
                sb.Append(",")
            End If

            Dim item As HotelsDb.PartCityListItem = items(i)
            sb.Append("{""id"":").Append(item.CityId).Append(",")
            sb.Append("""name"":""").Append(JsonEscape(item.CityName)).Append(""",")
            sb.Append("""region"":""").Append(JsonEscape(item.RegionName)).Append("""}")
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
