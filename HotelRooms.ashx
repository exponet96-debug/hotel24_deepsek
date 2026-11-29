<%@ WebHandler Language="VB" Class="HotelRoomsHandler" %>

Imports System
Imports System.Text
Imports System.Web
Imports HotelsApp

''' <summary>
''' Свободные номера гостиницы с ценами на сегодня — отдельным запросом из браузера, а не в
''' отрисовке страницы /hotel/{hotel_id}.
'''
''' Зачем так. Ответ партнёра (hotels/hotel/offers) — это HTTPS-вызов, и пока он шёл в
''' Page_Load, документ отдавался заметно дольше; у страницы и без него два таких вызова.
''' Теперь страница приходит сразу, а номера доезжают следом — тот же приём, что с
''' фотографиями (HotelPhotos.ashx).
'''
''' Запрос:  GET /hotelrooms.ashx?hotel_id=abc123&checkin=2026-11-03&checkout=2026-11-05&adults=2&sig=…
'''          Адрес принимается только со своей подписью (SearchUrlSignature,
'''          HotelPageParamNames) — её ставит страница, см. RoomsUrl в HotelPage.aspx.vb. За
'''          каждым обращением сюда стоит живой запрос к API Яндекса, и подбирать даты
'''          руками нельзя: без подписи или с подправленными датами — 403. Тем же приёмом и
'''          тем же ключом закрыты адрес выдачи /online и адрес самой страницы гостиницы.
'''          Имена параметров — те, что входят в подпись: hotel_id, а не id.
'''          Даты и гости в подписи обязательны, но пустыми приходить могут: тогда берутся
'''          сегодня-завтра на двоих. Проверяет их HotelRoomsBlock.ResolveStay, одной и той
'''          же меркой со страницей: иначе в форме «Даты и гости» стояли бы одни сутки, а
'''          цены под ней за другие.
''' Ответ:   готовая разметка блока (text/html; charset=utf-8), её собирает
'''          HotelsApp.HotelRoomsBlock. Пусто (204) — показывать нечего: номеров у партнёра
'''          на эти сутки нет, он не ответил или ключей нет вовсе. Страница тогда убирает
'''          блок целиком.
'''
''' Обращаться надо строчными буквами — /hotelrooms.ashx. Правило Lowercase_urls в
''' web.config отдаёт на адрес с заглавной 301, и запрос ушёл бы по второму кругу (на этом
''' уже обожглись с hit.ashx).
'''
''' Разметкой, а не данными: строка номера — это название, кровати, площадь, питание и цена
''' ссылкой на тариф. Собирать это второй раз на JavaScript значило бы держать вёрстку в
''' двух местах.
'''
''' Токен и партнёрская метка остаются на сервере: в браузер уходит только hotel_id — тот же
''' приём, что в HotelPhotos.ashx и CitySuggest.ashx.
''' </summary>
Public Class HotelRoomsHandler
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

        ' Диагностика: &debug=1 к тому же подписанному адресу показывает, что ручка
        ' спросила у партнёра и что получила — целиком, как пришло. Нужна из-за условий
        ' отмены: в ответе есть cancellation, а какие у него бывают значения, по
        ' документации не видно, и писать об этом на странице наугад нельзя. В подпись
        ' debug не входит намеренно — его дописывают к готовому адресу со страницы, как и
        ' у ручки отзывов.
        If queryValue("debug") = "1" Then
            context.Response.ContentType = "text/plain; charset=utf-8"
            context.Response.ContentEncoding = New UTF8Encoding(False)
            context.Response.AppendHeader("Cache-Control", "private, no-store, max-age=0")
            context.Response.Write(HotelRoomsBlock.DebugText(hotelId,
                                                             context.Request.QueryString("checkin"),
                                                             context.Request.QueryString("checkout"),
                                                             context.Request.QueryString("adults")))
            Return
        End If

        Dim markup As String = ""

        Try
            markup = HotelRoomsBlock.Html(hotelId,
                                          context.Request.QueryString("checkin"),
                                          context.Request.QueryString("checkout"),
                                          context.Request.QueryString("adults"))
        Catch ex As Exception
            ' Номера — украшение страницы, а не её содержание: их сбой не должен
            ' оборачиваться для посетителя ошибкой.
            markup = ""
        End Try

        If String.IsNullOrEmpty(markup) Then
            context.Response.StatusCode = 204
            Return
        End If

        context.Response.ContentType = "text/html; charset=utf-8"
        ' New UTF8Encoding(False), а не Encoding.UTF8 — тот пишет BOM (та же грабля, что в
        ' MetroStations.ashx и HotelPhotos.ashx).
        context.Response.ContentEncoding = New UTF8Encoding(False)

        ' Не кэшировать в браузере: это живые цены на сегодня, а страница с ценами вчерашней
        ' ночи хуже страницы без цен. Повторных запросов это почти не добавляет — блок
        ' грузится один раз на просмотр, а сам ответ партнёра лежит в кэше приложения.
        context.Response.AppendHeader("Cache-Control", "private, no-store, max-age=0")
        context.Response.Write(markup)
    End Sub

    Public ReadOnly Property IsReusable As Boolean Implements IHttpHandler.IsReusable
        Get
            Return True
        End Get
    End Property

End Class
