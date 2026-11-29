<%@ WebHandler Language="VB" Class="HotelNearbyHandler" %>

Imports System
Imports System.Text
Imports System.Web
Imports HotelsApp

''' <summary>
''' Блок «Жильё рядом» — отдельным запросом из браузера, а не в отрисовке страницы
''' /hotel/{hotel_id}.
'''
''' Зачем так. Соседей ищет hotels/search — это ещё один HTTPS-вызов к партнёру, а документ
''' и так ждёт двух. Тот же приём, что у номеров, цен на соседние даты и отзывов.
'''
''' Запрос:  GET /hotelnearby.ashx?hotel_id=abc123&checkin=2026-11-17&checkout=2026-11-21&adults=2&sig=…
'''          Адрес принимается только со своей подписью — набор параметров и ключ те же,
'''          что у ручки номеров (SearchUrlSignature.HotelPageParamNames): за обращением
'''          стоит живой запрос к API, и подбирать даты руками нельзя.
''' Ответ:   готовая разметка списка (text/html; charset=utf-8), её собирает
'''          HotelsApp.HotelNearbyBlock. Пусто (204) — показывать нечего: соседей не
'''          нашлось, координат гостиницы нет или партнёр не ответил.
'''
''' Обращаться надо строчными буквами — /hotelnearby.ashx. Правило Lowercase_urls в
''' web.config отдаёт на адрес с заглавной 301, и запрос ушёл бы по второму кругу.
''' </summary>
Public Class HotelNearbyHandler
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

        Dim markup As String = ""

        Try
            markup = HotelNearbyBlock.Html(hotelId,
                                           queryValue("checkin"),
                                           queryValue("checkout"),
                                           queryValue("adults"))
        Catch ex As Exception
            ' Соседи — украшение страницы, а не её содержание: их сбой не должен
            ' оборачиваться для посетителя ошибкой.
            markup = ""
        End Try

        If String.IsNullOrEmpty(markup) Then
            context.Response.StatusCode = 204
            Return
        End If

        context.Response.ContentType = "text/html; charset=utf-8"
        ' New UTF8Encoding(False), а не Encoding.UTF8 — тот пишет BOM (та же грабля, что в
        ' HotelRooms.ashx и HotelPhotos.ashx).
        context.Response.ContentEncoding = New UTF8Encoding(False)

        ' Не кэшировать в браузере: это живые цены на выбранные сутки. Ответ партнёра и так
        ' лежит в кэше приложения полчаса.
        context.Response.AppendHeader("Cache-Control", "private, no-store, max-age=0")
        context.Response.Write(markup)
    End Sub

    Public ReadOnly Property IsReusable As Boolean Implements IHttpHandler.IsReusable
        Get
            Return True
        End Get
    End Property

End Class
