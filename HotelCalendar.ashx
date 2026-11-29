<%@ WebHandler Language="VB" Class="HotelCalendarHandler" %>

Imports System
Imports System.Text
Imports System.Web
Imports HotelsApp

''' <summary>
''' Цены по дням для календаря на странице /hotel/{hotel_id} — отдельным запросом из
''' браузера и только по открытию календаря.
'''
''' Зачем так. Цену на другие сутки партнёр иначе не считает: на каждый день свой запрос
''' hotels/hotel/offers, и их тут до месяца. В отрисовке страницы это были бы десятки
''' секунд, да и календарь открывает меньшинство посетителей — платить за всех запросами к
''' партнёру незачем.
'''
''' Запрос:  GET /hotelcalendar.ashx?hotel_id=abc123&checkin=2026-12-01&checkout=2026-12-04&adults=2&sig=…
'''          checkin — первый день нужного месяца, checkout — он же плюс выбранная
'''          длительность: из этой пары ручка берёт и окно, и число ночей. Адрес
'''          принимается только со своей подписью — набор параметров и ключ те же, что у
'''          ручки номеров (SearchUrlSignature.HotelPageParamNames): за каждым днём стоит
'''          живой запрос к API, и подбирать даты руками нельзя. Без подписи — 403.
''' Ответ:   JSON {"nights":3,"currency":"₽","days":{"2026-12-01":5848,…}} — его собирает
'''          HotelsApp.HotelCalendarPrices. Пусто (204) — ни на один день цены нет.
'''
''' Обращаться надо строчными буквами — /hotelcalendar.ashx. Правило Lowercase_urls в
''' web.config отдаёт на адрес с заглавной 301, и запрос ушёл бы по второму кругу (на этом
''' уже обожглись с hit.ashx).
''' </summary>
Public Class HotelCalendarHandler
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
            markup = HotelCalendarPrices.Json(hotelId,
                                              queryValue("checkin"),
                                              queryValue("checkout"),
                                              queryValue("adults"))
        Catch ex As Exception
            ' Цены в календаре — украшение, а не содержание страницы: их сбой не должен
            ' оборачиваться для посетителя ошибкой.
            markup = ""
        End Try

        If String.IsNullOrEmpty(markup) Then
            context.Response.StatusCode = 204
            Return
        End If

        context.Response.ContentType = "application/json; charset=utf-8"
        ' New UTF8Encoding(False), а не Encoding.UTF8 — тот пишет BOM, и JSON.parse на нём
        ' спотыкается (та же грабля, что в HotelRooms.ashx и HotelPhotos.ashx).
        context.Response.ContentEncoding = New UTF8Encoding(False)

        ' Не кэшировать в браузере: это живые цены, а вчерашние в клетках хуже пустых
        ' клеток. Повторных запросов это почти не добавляет — ответы партнёра лежат в кэше
        ' приложения по получасу каждый.
        context.Response.AppendHeader("Cache-Control", "private, no-store, max-age=0")
        context.Response.Write(markup)
    End Sub

    Public ReadOnly Property IsReusable As Boolean Implements IHttpHandler.IsReusable
        Get
            Return True
        End Get
    End Property

End Class
