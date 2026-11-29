<%@ WebHandler Language="VB" Class="HotelGalleryHandler" %>

Imports System
Imports System.Collections.Generic
Imports System.Text
Imports System.Web
Imports HotelsApp

''' <summary>
''' Фото гостиницы для галереи в карточке — подгружаются по AJAX при наведении/касании
''' (см. hotelGalleryLoad в landing.js), а не рендерятся сразу в разметке страницы.
''' Причина не в размере разметки, а в SQL: чтобы отдать все 8 фото сразу, основная
''' процедура выдачи (usp_LandingHotelSearch) обязана разобрать весь блоб images_json по
''' каждой гостинице страницы — по замеру это 125 мс CPU из 250 и 11852 LOB-чтения на 20
''' строк, половина всего времени процедуры. Теперь она достаёт только первый url ($[0],
''' парсер останавливается на первом элементе), а остальные приезжают сюда — по одной
''' гостинице и только если посетитель реально захотел их посмотреть.
'''
''' Запрос:  GET HotelGallery.ashx?id=abc123
''' Ответ:   ["https://.../L.jpg", "https://.../L.jpg", ...]  (до 8 штук, [] если фото нет)
''' </summary>
Public Class HotelGalleryHandler
    Implements IHttpHandler

    Public Sub ProcessRequest(context As HttpContext) Implements IHttpHandler.ProcessRequest
        context.Response.ContentType = "application/json; charset=utf-8"
        ' New UTF8Encoding(False), а не Encoding.UTF8 — тот пишет BOM, на котором ломается
        ' r.json() в браузере (та же грабля, что и в MetroStations.ashx).
        context.Response.ContentEncoding = New UTF8Encoding(False)

        Dim hotelId As String = context.Request.QueryString("id")
        If String.IsNullOrEmpty(hotelId) Then
            context.Response.Write("[]")
            Return
        End If

        Dim urls As List(Of String) = HotelsDb.GetHotelGalleryUrls(hotelId)

        Dim sb As New StringBuilder()
        sb.Append("[")
        For i As Integer = 0 To urls.Count - 1
            If i > 0 Then
                sb.Append(",")
            End If
            sb.Append("""").Append(JsonEscape(urls(i))).Append("""")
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
