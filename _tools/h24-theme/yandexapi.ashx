<%@ WebHandler Language="VB" Class="YandexApiHandler" %>

Imports System
Imports System.Text
Imports System.Web
Imports System.Web.Caching
Imports HotelsApp

''' <summary>
''' Прокси к партнёрскому API для выезжающей панели: GET /yandexapi.ashx?path=…&amp;query=…
'''
''' Что отдаёт: сырой JSON партнёра, как есть. Разбирает его JavaScript панели.
'''
''' Зачем прокси. У методов партнёра авторизация по OAuth-токену, а токен живёт в
''' appSettings сервера. Положи его в браузер — и он окажется в исходнике страницы. Тот же
''' приём, что в HotelPhotos.ashx и hotelimages.ashx.
'''
''' Почему разбор не здесь. Формат ответа /hotels/booking/offers/{id} объёмный и в коде сайта
''' пока не разобран; ошибка в разборе внутри App_Code роняет ВЕСЬ сайт, а ошибка в
''' JavaScript панели — только панель. Поэтому сервер только пересылает и кэширует.
'''
''' Безопасность. Пути ограничены белым списком в HotelImagesClient.IsAllowedPartnerPath:
''' только предложения по гостинице и карточка конкретного предложения. Счётчик запросов с
''' адреса нужен, чтобы ручка не стала чужим ключом к нашему токену.
''' </summary>
Public Class YandexApiHandler
    Implements IHttpHandler

    ''' <summary>
    ''' Запросов с одного адреса в минуту. Считаются только те, что реально уходят к
    ''' партнёру: попадание в кэш лимит не тратит. 120, а не 60: календарь панели грузит
    ''' цены на весь показываемый месяц, это до 31 запроса за одно открытие, и при холодном
    ''' кэше человек упирался в лимит на ровном месте — видел 429 и «нет мест» вместо цен.
    ''' </summary>
    Private Const PerMinuteLimit As Integer = 120

    Public Sub ProcessRequest(context As HttpContext) Implements IHttpHandler.ProcessRequest
        context.Response.ContentType = "application/json; charset=utf-8"
        ' New UTF8Encoding(False), а не Encoding.UTF8 — тот пишет BOM (та же грабля, что в
        ' MetroStations.ashx и HotelPhotos.ashx).
        context.Response.ContentEncoding = New UTF8Encoding(False)
        context.Response.Cache.SetCacheability(HttpCacheability.Private)
        context.Response.Cache.SetMaxAge(TimeSpan.FromMinutes(5))

        Dim path As String = If(context.Request.QueryString("path"), String.Empty)
        Dim query As String = If(context.Request.QueryString("query"), String.Empty)

        ' Кэш проверяем ДО лимита: повторный показ того же месяца не должен стоить запроса.
        Dim cached As String = HotelImagesClient.CachedPartnerJson(path, query)
        If cached IsNot Nothing Then
            context.Response.Write(cached)
            Return
        End If

        If IsOverLimit(context) Then
            ' Настоящий 429 с Retry-After: панель по нему понимает, что это отказ по частоте,
            ' а не «мест нет», и делает паузу вместо рисования прочерков.
            context.Response.StatusCode = 429
            context.Response.AddHeader("Retry-After", "6")
            WriteError(context)
            Return
        End If

        ' Диагностика для владельца: ?debug=1 показывает, что именно ответил партнёр —
        ' адрес, статус и начало ответа. Иначе не отличить неверный путь от отказа в правах.
        If context.Request.QueryString("debug") = "1" Then
            If Not OwnerAccess.IsOwnerRequest(context.Request) Then
                WriteError(context)
                Return
            End If

            context.Response.ContentType = "text/plain; charset=utf-8"
            context.Response.Write(HotelImagesClient.DiagnosePartnerRequest(path, query))
            Return
        End If

        Dim body As String = HotelImagesClient.FetchPartnerJson(path, query)
        If body Is Nothing Then
            WriteError(context)
            Return
        End If

        context.Response.Write(body)
    End Sub

    Private Shared Sub WriteError(context As HttpContext)
        context.Response.Write("{""ok"":false}")
    End Sub

    Private Shared Function IsOverLimit(context As HttpContext) As Boolean
        Dim address As String = context.Request.UserHostAddress
        If String.IsNullOrEmpty(address) Then Return False

        Dim key As String = "yandex_api_rate|" & address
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
