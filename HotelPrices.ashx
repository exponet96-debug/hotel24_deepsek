<%@ WebHandler Language="VB" Class="HotelPricesHandler" %>

Imports System
Imports System.Text
Imports System.Web
Imports HotelsApp

''' <summary>
''' Полоса «Цены на соседние даты» — отдельным запросом из браузера, а не в отрисовке
''' страницы /hotel/{hotel_id}.
'''
''' Зачем так. Цену на другие сутки партнёр иначе не считает: на каждые сутки свой запрос
''' hotels/hotel/offers, и их тут до семи. В отрисовке страницы это были бы секунды
''' ожидания документа. Тот же приём, что у номеров, отзывов и живых фотографий.
'''
''' Запрос:  GET /hotelprices.ashx?hotel_id=abc123&checkin=2026-11-03&checkout=2026-11-05&adults=2&sig=…
'''          Адрес принимается только со своей подписью — набор параметров и ключ те же,
'''          что у ручки номеров (SearchUrlSignature.HotelPageParamNames): за каждым
'''          обращением стоят живые запросы к API, и подбирать даты руками нельзя. Без
'''          подписи или с подправленными датами — 403.
''' Ответ:   готовая разметка полосы (text/html; charset=utf-8), её собирает
'''          HotelsApp.HotelDatesStrip. Пусто (204) — показывать нечего: цены нашлись меньше
'''          чем на двое суток. Страница тогда убирает полосу целиком.
'''
''' Обращаться надо строчными буквами — /hotelprices.ashx. Правило Lowercase_urls в
''' web.config отдаёт на адрес с заглавной 301, и запрос ушёл бы по второму кругу (на этом
''' уже обожглись с hit.ashx).
''' </summary>
Public Class HotelPricesHandler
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
            markup = HotelDatesStrip.Html(hotelId,
                                          queryValue("checkin"),
                                          queryValue("checkout"),
                                          queryValue("adults"))
        Catch ex As Exception
            ' Полоса — украшение страницы, а не её содержание: её сбой не должен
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

        ' Не кэшировать в браузере: это живые цены, а полоса с вчерашними хуже полосы без
        ' цен. Повторных запросов это почти не добавляет — ответы партнёра лежат в кэше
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
