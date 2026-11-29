<%@ WebHandler Language="VB" Class="HotelGuideHandler" %>

Imports System
Imports System.Globalization
Imports System.Text
Imports System.Web
Imports HotelsApp

''' <summary>
''' Пояснение гида «чем эта гостиница удобна относительно станции метро» — отдельным
''' запросом из браузера.
'''
''' Зачем так. Текст пишет модель, это секунды и деньги; показывать его нужно только тем,
''' кто пришёл со страницы станции, а сама страница гостиницы лежит в серверном кэше и
''' одна на всех. Поэтому номер станции в разметку не попадает вовсе: его берёт из адреса
''' сам браузер (см. hotel-booking.js) и присылает сюда.
'''
''' Запрос:  GET /hotelguide.ashx?hotel_id=abc123&checkin=…&checkout=…&adults=2&sig=…&metro=123
'''          Гостиница и сутки подписаны тем же ключом, что у ручки номеров
'''          (SearchUrlSignature.HotelPageParamNames). Номер станции не подписан — он
'''          приходит из адреса страницы, который человек мог и сам поправить, — поэтому
'''          станция проверяется по справочнику и по расстоянию до гостиницы (см.
'''          HotelMetroGuide). Чужой номер даст пустой ответ, а не рассказ о станции на
'''          другом конце страны.
''' Ответ:   готовая разметка блока (text/html; charset=utf-8), её собирает
'''          HotelsApp.HotelMetroGuide. Пусто (204) — пояснять нечего: станция далеко,
'''          модель не ответила или упёрлись в суточный потолок расходов.
'''
''' Обращаться надо строчными буквами — /hotelguide.ashx. Правило Lowercase_urls в
''' web.config отдаёт на адрес с заглавной 301, и запрос ушёл бы по второму кругу.
''' </summary>
Public Class HotelGuideHandler
    Implements IHttpHandler

    Public Sub ProcessRequest(context As HttpContext) Implements IHttpHandler.ProcessRequest
        ' Только GET: ручка ничего не меняет, а POST сюда приходил бы только по ошибке.
        If Not String.Equals(context.Request.HttpMethod, "GET", StringComparison.OrdinalIgnoreCase) Then
            context.Response.StatusCode = 405
            context.Response.ContentType = "text/plain"
            context.Response.Write("GET only.")
            Return
        End If

        Dim hotelId As String = context.Request.QueryString("hotel_id")
        If String.IsNullOrEmpty(hotelId) OrElse hotelId.Length > 200 Then
            context.Response.StatusCode = 204
            Return
        End If

        ' Подпись адреса. Проверяется до всего остального: дальше начинаются платные
        ' запросы к партнёру, а подобранный руками адрес до них доходить не должен.
        Dim queryValue As Func(Of String, String) =
            Function(name) If(context.Request.QueryString(name), "")

        If Not SearchUrlSignature.IsValid(SearchUrlSignature.HotelPageParamNames, queryValue,
                                          queryValue(SearchUrlSignature.ParamName)) Then
            context.Response.StatusCode = 403
            context.Response.ContentType = "text/plain; charset=utf-8"

            ' Без этого IIS заменяет написанное нами своей страницей ошибки, и причина
            ' отказа до человека не доезжает — видно только пустое место.
            context.Response.TrySkipIisCustomErrors = True

            context.Response.Write("Адрес без подписи.")
            Return
        End If

        ' Номер станции — из адреса, числом и без подписи. Всё, что не число, отбрасываем
        ' здесь же: до справочника и тем более до модели такому значению доходить незачем.
        Dim metroId As Integer

        If Not Integer.TryParse(queryValue("metro"), NumberStyles.Integer,
                                CultureInfo.InvariantCulture, metroId) OrElse metroId <= 0 Then
            context.Response.StatusCode = 204
            Return
        End If

        Dim markup As String = ""

        Try
            markup = HotelMetroGuide.Html(hotelId, metroId)
        Catch ex As Exception
            ' Пояснение — украшение страницы, а не её содержание: его сбой не должен
            ' оборачиваться для посетителя ошибкой.
            markup = ""
        End Try

        If String.IsNullOrEmpty(markup) Then
            context.Response.StatusCode = 204
            Return
        End If

        context.Response.ContentType = "text/html; charset=utf-8"
        ' New UTF8Encoding(False), а не Encoding.UTF8 — тот пишет BOM (та же грабля, что в
        ' HotelRooms.ashx, HotelReviews.ashx и HotelPhotos.ashx).
        context.Response.ContentEncoding = New UTF8Encoding(False)

        ' Не кэшировать в браузере: текст один на пару «гостиница + станция», и живёт он
        ' в памяти приложения — браузеру держать свою копию незачем.
        context.Response.AppendHeader("Cache-Control", "private, no-store, max-age=0")
        context.Response.Write(markup)
    End Sub

    Public ReadOnly Property IsReusable As Boolean Implements IHttpHandler.IsReusable
        Get
            Return True
        End Get
    End Property

End Class
