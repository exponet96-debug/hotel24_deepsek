<%@ WebHandler Language="VB" Class="HotelReviewsHandler" %>

Imports System
Imports System.Text
Imports System.Web
Imports HotelsApp

''' <summary>
''' Отзывы гостей — отдельным запросом из браузера, а не в отрисовке страницы
''' /hotel/{hotel_id}.
'''
''' Зачем так. Ответ партнёра (hotels/hotel/reviews) — это HTTPS-вызов, и пока он шёл бы в
''' Page_Load, документ отдавался бы заметно дольше; у страницы и без него два таких вызова.
''' Отзывы же читают не все и не сразу. Тот же приём, что у номеров (HotelRooms.ashx) и
''' фотографий (HotelPhotos.ashx).
'''
''' Запрос:  GET /hotelreviews.ashx?hotel_id=abc123&page_token=&sig=…
'''          Адрес принимается только со своей подписью (SearchUrlSignature,
'''          HotelReviewsParamNames) — её ставит сервер: первую страницу подписывает сама
'''          страница гостиницы (ReviewsUrl в HotelPage.aspx.vb), следующие — эта же ручка,
'''          когда рисует кнопку «Показать ещё». За каждым обращением сюда стоит живой
'''          запрос к API Яндекса, и перебирать метки страниц руками нельзя: без подписи или
'''          с подправленной меткой — 403.
'''          page_token пустой — первая страница; дальше в нём едет next_page_token из
'''          предыдущего ответа партнёра.
''' Ответ:   готовая разметка порции отзывов (text/html; charset=utf-8), её собирает
'''          HotelsApp.HotelReviewsBlock. Пусто (204) — показывать нечего: отзывов у
'''          гостиницы нет, партнёр не ответил или ключей нет вовсе. Страница тогда убирает
'''          блок целиком.
'''
''' Диагностика: &debug=1 к тому же подписанному адресу — вместо разметки текстовый
''' отчёт о том, что ручка спросила у партнёра и что получила (HotelReviewsBlock.DebugText).
''' Пустой ответ 204 одинаков и когда отзывов у гостиницы нет, и когда партнёр промолчал, —
''' отчёт эту разницу показывает. В подпись debug не входит: его дописывают к готовому
''' адресу со страницы, как &debug=1 на выдаче /online.
'''
''' Обращаться надо строчными буквами — /hotelreviews.ashx. Правило Lowercase_urls в
''' web.config отдаёт на адрес с заглавной 301, и запрос ушёл бы по второму кругу (на этом
''' уже обожглись с hit.ashx).
'''
''' Разметкой, а не данными: отзыв — это звёзды, дата, абзацы текста, снимки и счётчик
''' полезности. Собирать это второй раз на JavaScript значило бы держать вёрстку в двух
''' местах.
''' </summary>
Public Class HotelReviewsHandler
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

        If Not SearchUrlSignature.IsValid(SearchUrlSignature.HotelReviewsParamNames, queryValue,
                                          queryValue(SearchUrlSignature.ParamName)) Then
            context.Response.StatusCode = 403
            context.Response.ContentType = "text/plain; charset=utf-8"

            ' Без этого IIS заменяет написанное нами своей страницей ошибки, и причина
            ' отказа до человека не доезжает — видно только пустое место.
            context.Response.TrySkipIisCustomErrors = True

            context.Response.Write("Адрес без подписи. hotel_id=" & queryValue("hotel_id") &
                                   " page_token=" & queryValue("page_token"))
            Return
        End If

        ' Диагностика: &debug=1 к тому же подписанному адресу показывает, что ручка
        ' спросила у партнёра и что получила. Нужна потому, что пустой ответ (204)
        ' одинаков и когда отзывов нет, и когда партнёр промолчал. В подпись debug не
        ' входит намеренно — его дописывают к готовому адресу со страницы, как &debug=1
        ' на выдаче /online.
        If queryValue("debug") = "1" Then
            context.Response.ContentType = "text/plain; charset=utf-8"
            context.Response.ContentEncoding = New UTF8Encoding(False)
            context.Response.AppendHeader("Cache-Control", "private, no-store, max-age=0")
            context.Response.Write(HotelReviewsBlock.DebugText(hotelId, queryValue("page_token")))
            Return
        End If

        Dim markup As String = ""

        Try
            markup = HotelReviewsBlock.Html(hotelId, queryValue("page_token"))
        Catch ex As Exception
            ' Отзывы — украшение страницы, а не её содержание: их сбой не должен
            ' оборачиваться для посетителя ошибкой.
            markup = ""
        End Try

        If String.IsNullOrEmpty(markup) Then
            context.Response.StatusCode = 204
            Return
        End If

        context.Response.ContentType = "text/html; charset=utf-8"
        ' New UTF8Encoding(False), а не Encoding.UTF8 — тот пишет BOM (та же грабля, что в
        ' HotelRooms.ashx, MetroStations.ashx и HotelPhotos.ashx).
        context.Response.ContentEncoding = New UTF8Encoding(False)

        ' В браузере не кэшировать: порция отзывов и так лежит в кэше приложения на шесть
        ' часов, а кэш браузера тут только мешал бы кнопке «Показать ещё».
        context.Response.AppendHeader("Cache-Control", "private, no-store, max-age=0")
        context.Response.Write(markup)
    End Sub

    Public ReadOnly Property IsReusable As Boolean Implements IHttpHandler.IsReusable
        Get
            Return True
        End Get
    End Property

End Class
