<%@ WebHandler Language="VB" Class="HotelAboutHandler" %>

Imports System
Imports System.Collections.Generic
Imports System.Text
Imports System.Web
Imports System.Web.Caching
Imports System.Web.Script.Serialization
Imports HotelsApp

''' <summary>
''' Описание гостиницы от модели — для панели-карточки.
'''
''' Запрос: POST /hotelabout.ashx  (тело: hotel_id=…&amp;facts=…)
'''         либо GET /hotelabout.ashx?hotel_id=…&amp;facts=…  — короткие запросы, отладка.
''' Ответ:  {"ok":true,"text":"…","note":"…"} либо {"ok":false} — тогда блока просто нет.
'''
''' Почему POST. Факты о гостинице в %-кодировке занимают 2–5 КБ, а IIS по умолчанию
''' отдаёт 404 на строку запроса длиннее 2048 символов (requestLimits.maxQueryString).
''' С GET это выглядело как «ручка сломана»: в консоли браузера — 404 на /hotelabout.ashx,
''' и описания не было ни у одной гостиницы. Сами данные — не секрет, но и не адрес:
''' их место в теле.
'''
''' Ключ модели живёт только на сервере (см. App_Code/CloudChatAgent.vb): посетителю
''' уходит готовый текст. Сам текст кэшируется на месяц в HotelAbout, здесь — только
''' раздача и защита от частых запросов.
'''
''' Адрес строчными буквами: правило Lowercase_urls в web.config отдаёт на адрес с
''' заглавной 301, и запрос ушёл бы по второму кругу.
''' </summary>
Public Class HotelAboutHandler
    Implements IHttpHandler

    ''' <summary>Запросов с одного адреса в минуту. Панель спрашивает один раз на
    ''' гостиницу, дальше отвечает кэш приложения; 30 — с запасом на переоткрытия.</summary>
    Private Const PerMinuteLimit As Integer = 30

    Public Sub ProcessRequest(context As HttpContext) Implements IHttpHandler.ProcessRequest
        context.Response.ContentType = "application/json; charset=utf-8"
        ' New UTF8Encoding(False), а не Encoding.UTF8: тот пишет BOM (та же грабля, что в
        ' yandexapi.ashx и MetroStations.ashx).
        context.Response.ContentEncoding = New UTF8Encoding(False)
        context.Response.Cache.SetCacheability(HttpCacheability.Private)
        context.Response.Cache.SetMaxAge(TimeSpan.FromMinutes(30))

        If IsOverLimit(context) Then
            WriteEmpty(context)
            Return
        End If

        Dim hotelId As String = If(Field(context, "hotel_id"), "").Trim()

        If hotelId.Length = 0 OrElse Not IsDigits(hotelId) Then
            WriteEmpty(context)
            Return
        End If

        ' Факты приходят от панели: она их уже знает и показывает (название, звёзды, город,
        ' адрес, рейтинг, удобства). Серверу остаётся проверка размеров и генерация.
        Dim facts As String = If(Field(context, "facts"), "")
        If facts.Length > 2000 Then
            facts = facts.Substring(0, 2000)
        End If

        Dim text As String = HotelAbout.Text(hotelId, facts)

        ' Диагностика для владельца: почему описания нет. Отдаётся только владельцу —
        ' в тексте отказа бывают внутренние адреса и куски ответа площадки.
        If context.Request.QueryString("debug") = "1" Then
            If Not OwnerAccess.IsOwnerRequest(context.Request) Then
                WriteEmpty(context)
                Return
            End If

            context.Response.ContentType = "text/plain; charset=utf-8"
            context.Response.Write(If(text.Length > 0, text, "пусто. " & HotelAbout.LastError()))
            Return
        End If

        If String.IsNullOrEmpty(text) Then
            WriteEmpty(context)
            Return
        End If

        Dim payload As New Dictionary(Of String, Object)()
        payload("ok") = True
        payload("text") = text
        payload("note") = HotelAbout.Note()

        context.Response.Write(New JavaScriptSerializer().Serialize(payload))
    End Sub

    ''' <summary>
    ''' Поле запроса: сначала тело (так присылает панель — POST), потом строка запроса
    ''' (короткие GET-запросы и отладочные вызовы из браузера).
    ''' </summary>
    Private Shared Function Field(context As HttpContext, name As String) As String
        Dim value As String = Nothing

        Try
            value = context.Request.Form(name)
        Catch ex As Exception
            ' Чтение Form на GET кидает исключение — это нормально, идём в строку запроса.
            value = Nothing
        End Try

        If String.IsNullOrEmpty(value) Then
            value = context.Request.QueryString(name)
        End If

        Return If(value, "")
    End Function

    ''' <summary>Только цифры: идентификатор уходит и в адрес партнёра, и в задание модели,
    ''' поэтому посторонние символы отсекаем до всякой работы.</summary>
    Private Shared Function IsDigits(value As String) As Boolean
        If value.Length = 0 OrElse value.Length > 20 Then
            Return False
        End If

        For Each symbol As Char In value
            If Not Char.IsDigit(symbol) Then
                Return False
            End If
        Next

        Return True
    End Function

    Private Shared Sub WriteEmpty(context As HttpContext)
        context.Response.Write("{""ok"":false}")
    End Sub

    Private Shared Function IsOverLimit(context As HttpContext) As Boolean
        Dim address As String = context.Request.UserHostAddress
        If String.IsNullOrEmpty(address) Then Return False

        Dim key As String = "hotelabout_rate|" & address
        Dim count As Integer = 0

        Dim current As Object = HttpRuntime.Cache(key)
        If current IsNot Nothing Then Integer.TryParse(Convert.ToString(current), count)

        If count >= PerMinuteLimit Then Return True

        HttpRuntime.Cache.Insert(key, count + 1, Nothing,
            DateTime.UtcNow.AddMinutes(1), Cache.NoSlidingExpiration)

        Return False
    End Function

    Public ReadOnly Property IsReusable As Boolean Implements IHttpHandler.IsReusable
        Get
            Return True
        End Get
    End Property
End Class
