<%@ WebHandler Language="VB" Class="HotelImagesHandler" %>

Imports System
Imports System.Collections.Generic
Imports System.Text
Imports System.Web
Imports System.Web.Caching
Imports System.Web.Script.Serialization
Imports HotelsApp

''' <summary>
''' Фотографии гостиницы для выезжающей панели: GET /hotelimages.ashx?hotel_id=…
'''
''' Ответ:  { "ok": true, "count": 12, "urls": [ "https://…", … ] }
'''         Пустой список — фотографий не нашлось или партнёр не ответил. Панель в этом
'''         случае остаётся с тем, что уже показала карточка, — ничего не ломается.
'''
''' Зачем прокси. У партнёрского метода /hotels/hotel/images/ авторизация по OAuth-токену,
''' а токен живёт в appSettings сервера. Положи его в JavaScript — и он окажется в исходнике
''' страницы. Поэтому браузер зовёт нашу ручку, а уже она ходит в партнёра: тот же приём,
''' что в HotelPhotos.ashx, CitySuggest.ashx и MapMove.ashx.
'''
''' Ответ самодостаточен (список адресов), а не разметка мозаики: панель строит кадры сама,
''' и держать её вёрстку в двух местах незачем.
''' </summary>
Public Class HotelImagesHandler
    Implements IHttpHandler

    ''' <summary>
    ''' Сколько запросов с одного адреса в минуту допускается. Каждый запрос — обращение к
    ''' партнёрскому API под нашим токеном, поэтому публичная ручка без счётчика означала бы
    ''' чужой перебор hotel_id за наш счёт. Ответ кэшируется на шесть часов, так что реальная
    ''' нагрузка на партнёра много ниже этого лимита.
    ''' </summary>
    Private Const PerMinuteLimit As Integer = 30

    Public Sub ProcessRequest(context As HttpContext) Implements IHttpHandler.ProcessRequest
        context.Response.ContentType = "application/json; charset=utf-8"
        ' New UTF8Encoding(False), а не Encoding.UTF8 — тот пишет BOM (та же грабля, что в
        ' MetroStations.ashx и HotelPhotos.ashx).
        context.Response.ContentEncoding = New UTF8Encoding(False)
        context.Response.Cache.SetCacheability(HttpCacheability.Private)
        context.Response.Cache.SetMaxAge(TimeSpan.FromMinutes(30))

        Dim hotelId As String = If(context.Request.QueryString("hotel_id"), String.Empty).Trim()

        If Not IsValidHotelId(hotelId) OrElse IsOverLimit(context) Then
            WriteResult(context, New List(Of String)(), Nothing)
            Return
        End If

        WriteResult(context, HotelImagesClient.FetchImageUrls(hotelId),
                    HotelImagesClient.FetchHotel(hotelId))
    End Sub

    Private Shared Sub WriteResult(context As HttpContext, urls As List(Of String),
                                   hotel As YandexHotelDetails)
        Dim payload As New Dictionary(Of String, Object)()
        payload("ok") = True
        payload("count") = urls.Count
        payload("urls") = urls
        ' Карточка гостиницы для панели: адрес, звёзды, рейтинг с числом отзывов, время
        ' заезда и выезда, удобства по группам, что рядом (метро, вокзалы). null — партнёр
        ' не ответил или токен не настроен; панель тогда обходится тем, что дала разметка.
        If hotel Is Nothing Then
            payload("hotel") = Nothing
        Else
            payload("hotel") = hotel
        End If
        context.Response.Write(New JavaScriptSerializer().Serialize(payload))
    End Sub

    ''' <summary>
    ''' Идентификаторы гостиниц у партнёра — латиница, цифры, дефис и подчёркивание. Всё
    ''' остальное отсекаем до запроса: адрес уходит в чужой API, и мусор там искать незачем.
    ''' </summary>
    Private Shared Function IsValidHotelId(value As String) As Boolean
        If String.IsNullOrEmpty(value) OrElse value.Length > 100 Then Return False

        For Each symbol As Char In value
            If Char.IsLetterOrDigit(symbol) Then Continue For
            If symbol = "-"c OrElse symbol = "_"c Then Continue For
            Return False
        Next

        Return True
    End Function

    Private Shared Function IsOverLimit(context As HttpContext) As Boolean
        Dim address As String = context.Request.UserHostAddress
        If String.IsNullOrEmpty(address) Then Return False

        Dim key As String = "hotel_images_rate|" & address
        Dim count As Integer = 0

        Dim current As Object = HttpRuntime.Cache(key)
        If current IsNot Nothing Then Integer.TryParse(Convert.ToString(current), count)

        If count >= PerMinuteLimit Then Return True

        HttpRuntime.Cache.Insert(key, count + 1, Nothing,
            DateTime.UtcNow.AddMinutes(1), Cache.NoSlidingExpiration)

        Return False
    End Function

    Public ReadOnly Property IsReusable() As Boolean Implements IHttpHandler.IsReusable
        Get
            Return True
        End Get
    End Property
End Class
