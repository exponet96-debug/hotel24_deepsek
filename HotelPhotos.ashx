<%@ WebHandler Language="VB" Class="HotelPhotosHandler" %>

Imports System
Imports System.Collections.Generic
Imports System.Configuration
Imports System.Globalization
Imports System.Linq
Imports System.Text
Imports System.Web
Imports HotelsApp

''' <summary>
''' Фотографии гостиницы из Яндекса для страницы /hotel/{hotel_id} — отдельным запросом из
''' браузера, а не в рендере страницы.
'''
''' Зачем так. Фотографии на странице должны быть живые: в bigdata лежит слепок фида, и у
''' части записей он устарел. Но живой ответ Яндекса — это два последовательных HTTPS-вызова
''' (hotels/hotel ради названия населённого пункта и geo_id, затем hotels/search), и пока они
''' шли в Page_Load, документ отдавался на сотни миллисекунд дольше. Теперь страница сразу
''' приходит со снимком из bigdata, а мозаика подменяется, когда ответ Яндекса доедет
''' (hotel-gallery.js, data-photos-url).
'''
''' Запрос:  GET /hotelphotos.ashx?hotel_id=abc123&checkin=2026-11-20&checkout=2026-11-23&adults=2&sig=…
'''          Сутки необязательны, но если они есть — адрес принимается только со своей
'''          подписью (SearchUrlSignature, те же имена, что у ручки номеров). Без суток
'''          ищется сегодня-завтра на двоих, как было раньше.
''' Ответ:   готовая разметка мозаики (text/html; charset=utf-8) — ровно та же, что рисует
'''          сервер в Page_Load, её делает HotelsFormat.RenderHotelPageGallery. Пустое тело —
'''          фотографий у Яндекса нет или до него не достучались; страница тогда остаётся с
'''          тем, что показала сразу.
'''
''' Разметкой, а не списком адресов: мозаика — это пять плиток разного размера, счётчик
''' "N фото" на последней и спрятанный блок со всеми адресами для просмотрщика. Собирать всё
''' это второй раз на JavaScript значило бы держать вёрстку в двух местах.
'''
''' Токен и партнёрская метка остаются на сервере — тот же приём, что в CitySuggest.ashx и
''' MapMove.ashx: в браузер уходит только hotel_id.
''' </summary>
Public Class HotelPhotosHandler
    Implements IHttpHandler

    Public Sub ProcessRequest(context As HttpContext) Implements IHttpHandler.ProcessRequest
        context.Response.ContentType = "text/html; charset=utf-8"
        ' New UTF8Encoding(False), а не Encoding.UTF8 — тот пишет BOM (та же грабля, что в
        ' MetroStations.ashx и HotelGallery.ashx).
        context.Response.ContentEncoding = New UTF8Encoding(False)

        ' hotel_id — имя из подписываемого набора (SearchUrlSignature.HotelPageParamNames),
        ' то же, что у ручки номеров. Старое имя id ещё принимается: страницы лежат в
        ' серверном кэше до получаса, и выданные до правки адреса должны доработать.
        Dim hotelId As String = context.Request.QueryString("hotel_id")
        If String.IsNullOrEmpty(hotelId) Then
            hotelId = context.Request.QueryString("id")
        End If

        If String.IsNullOrEmpty(hotelId) OrElse hotelId.Length > 200 Then
            Return
        End If
        hotelId = hotelId.Trim()
        If hotelId.Length = 0 Then
            Return
        End If

        ' Сутки. Фотографии партнёр отдаёт только в карточке живого поиска, а та есть лишь
        ' у гостиниц, свободных на запрошенные даты: раньше ручка спрашивала сегодня-завтра,
        ' и у занятой на сегодня гостиницы фотографий не было вовсе — хотя на выбранные
        ' человеком сутки карточка у партнёра есть.
        '
        ' Даты принимаются только с подписью: за ними стоит живой запрос к партнёру, и
        ' подбирать их руками нельзя (то же правило, что у ручки номеров). Нет дат вовсе —
        ' работаем как прежде, сегодня-завтра на двоих: такой адрес ничего нового партнёру
        ' не открывает.
        Dim checkIn As Date = DateTime.Today
        Dim checkOut As Date = DateTime.Today.AddDays(1)
        Dim adults As Integer = 2

        Dim checkInText As String = If(context.Request.QueryString("checkin"), "")
        Dim checkOutText As String = If(context.Request.QueryString("checkout"), "")

        If checkInText.Length > 0 OrElse checkOutText.Length > 0 Then
            Dim queryValue As Func(Of String, String) =
                Function(name) If(context.Request.QueryString(name), "")

            If Not SearchUrlSignature.IsValid(SearchUrlSignature.HotelPageParamNames, queryValue,
                                              queryValue(SearchUrlSignature.ParamName)) Then
                Return
            End If

            ' Разбор и проверка — те же, что у страницы и у ручки номеров: негодные сутки
            ' она отвергает парой и подставляет сегодня-завтра.
            HotelRoomsBlock.ResolveStay(checkInText, checkOutText,
                                        If(context.Request.QueryString("adults"), ""),
                                        checkIn, checkOut, adults)
        End If

        Dim oauthToken As String = ConfigurationManager.AppSettings("YandexTravelOAuthToken")
        If String.IsNullOrEmpty(oauthToken) Then
            Return
        End If
        ' Токен в web.config иногда оказывается с переносом строки, а управляющие символы в
        ' заголовок Authorization не пропускает сам HttpWebRequest (как в HotelPage.aspx.vb).
        oauthToken = New String(oauthToken.Where(Function(c) Not Char.IsControl(c)).ToArray()).Trim()
        If String.IsNullOrEmpty(oauthToken) Then
            Return
        End If

        Dim affiliateClid As String = ConfigurationManager.AppSettings("YandexTravelAffiliateClid")

        Dim details As YandexHotelDetails = Nothing
        Dim card As YandexHotel = Nothing

        Try
            ' Населённый пункт и координаты — из hotels/hotel: по ним резолвится geo_id и
            ' строится прямоугольник поиска. К этому моменту ответ почти наверняка уже в кэше:
            ' та же страница запросила его в Page_Load (кэш на 6 часов).
            details = YandexTravelClient.FetchHotelDetailsCached(hotelId, oauthToken, affiliateClid)
            If details Is Nothing Then
                Return
            End If

            card = YandexTravelClient.FetchHotelCardFromSearchCached(
                hotelId, details.SettlementName,
                details.Latitude.GetValueOrDefault(), details.Longitude.GetValueOrDefault(),
                checkIn.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                checkOut.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                adults, oauthToken, affiliateClid)
        Catch ex As Exception
            ' Фотографии — не то, ради чего страница существует: не отдались, значит останутся
            ' те, что уже показаны.
            Return
        End Try

        If card Is Nothing OrElse card.ImageUrls Is Nothing OrElse card.ImageUrls.Count = 0 Then
            Return
        End If

        context.Response.Write(HotelsFormat.RenderHotelPageGallery(card.ImageUrls, details.Name))
    End Sub

    Public ReadOnly Property IsReusable() As Boolean Implements IHttpHandler.IsReusable
        Get
            Return True
        End Get
    End Property
End Class
