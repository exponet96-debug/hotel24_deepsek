<%@ WebHandler Language="VB" Class="AfishaListHandler" %>

Imports System
Imports System.Collections.Generic
Imports System.Globalization
Imports System.Web
Imports HotelsApp

''' <summary>
''' Список мероприятий города для страницы афиши — /{city2}/{city_id}/afisha.
'''
''' Принимает номер города СПРАВОЧНИКА (?c=), а не номер города Яндекса: соответствие
''' между ними держит настройка YandexTicketsCityMap, и пускать чужой номер прямо в
''' запрос к партнёру нельзя — так любой желающий спрашивал бы нашим ключом что угодно.
''' Нет записи для города — ответ пустой (204), и страница говорит, что афиша для этого
''' города не настроена.
'''
''' Обращаться надо строчными буквами — /afishalist.ashx. Правило Lowercase_urls в
''' web.config отдаёт на адрес с заглавной 301, и запрос ушёл бы по второму кругу.
'''
''' Ответ — кусок разметки с карточками (ровно та же, что страница кладёт сервером, —
''' YandexAfisha.RenderCards). Сколько карточек пришло, сказано в заголовке
''' X-Afisha-Count: по нему страница решает, показывать ли кнопку «Показать ещё».
''' Пусто (204) значит «показывать нечего»: нет ключа, нет города в соответствии,
''' партнёр не ответил или мероприятий действительно нет.
''' </summary>
Public Class AfishaListHandler
    Implements IHttpHandler

    Public Sub ProcessRequest(context As HttpContext) Implements IHttpHandler.ProcessRequest
        ' Только GET: ручка ничего не меняет, POST сюда приходил бы только по ошибке.
        If Not String.Equals(context.Request.HttpMethod, "GET", StringComparison.OrdinalIgnoreCase) Then
            context.Response.StatusCode = 405
            context.Response.ContentType = "text/plain"
            context.Response.Write("GET only.")
            Return
        End If

        Dim cityId As Integer

        If Not Integer.TryParse(context.Request.QueryString("c"), NumberStyles.Integer,
                                CultureInfo.InvariantCulture, cityId) OrElse cityId <= 0 Then
            context.Response.StatusCode = 204
            Return
        End If

        Dim limit As Integer = YandexAfisha.DefaultLimit
        Integer.TryParse(context.Request.QueryString("limit"), NumberStyles.Integer,
                         CultureInfo.InvariantCulture, limit)

        If limit <= 0 OrElse limit > YandexAfisha.MaxLimit Then
            limit = YandexAfisha.DefaultLimit
        End If

        Dim offset As Integer = 0
        Integer.TryParse(context.Request.QueryString("offset"), NumberStyles.Integer,
                         CultureInfo.InvariantCulture, offset)

        If offset < 0 Then
            offset = 0
        End If

        Dim result As AfishaResult = Nothing

        Try
            result = YandexAfisha.Fetch(cityId, limit, offset)
        Catch ex As Exception
            ' Афиша — содержание страницы, но не её работоспособность: сбой у партнёра не
            ' должен оборачиваться для посетителя ошибкой.
            result = Nothing
        End Try

        ' ?debug=1 — почему пусто. Снаружи все причины выглядят одинаково (204), и без
        ' этого не отличить «нет ключа» от «партнёр молчит». Секретов тут нет: сам ключ не
        ' отдаётся ни в каком виде, только признак «настроен или нет».
        If String.Equals(context.Request.QueryString("debug"), "1", StringComparison.Ordinal) Then
            context.Response.StatusCode = 200
            context.Response.ContentType = "text/plain; charset=utf-8"
            context.Response.ContentEncoding = New System.Text.UTF8Encoding(False)
            context.Response.AppendHeader("Cache-Control", "private, no-store, max-age=0")
            context.Response.Write("city=" & cityId.ToString(CultureInfo.InvariantCulture) & vbLf)
            context.Response.Write("yandex_city=" & YandexAfisha.YandexCityId(cityId).ToString(CultureInfo.InvariantCulture) & vbLf)
            context.Response.Write("auth_configured=" & YandexAfisha.AuthConfigured().ToString().ToLowerInvariant() & vbLf)
            context.Response.Write("limit=" & limit.ToString(CultureInfo.InvariantCulture) & vbLf)
            context.Response.Write("offset=" & offset.ToString(CultureInfo.InvariantCulture) & vbLf)

            If result Is Nothing Then
                context.Response.Write("outcome=exception" & vbLf)
            Else
                context.Response.Write("outcome=" & result.Outcome & vbLf)
                context.Response.Write("http_status=" & result.StatusCode.ToString(CultureInfo.InvariantCulture) & vbLf)
                context.Response.Write("items=" & result.Items.Count.ToString(CultureInfo.InvariantCulture) & vbLf)
            End If

            Return
        End If

        If result Is Nothing OrElse Not result.HasItems Then
            context.Response.StatusCode = 204
            Return
        End If

        Dim markup As String = ""

        Try
            markup = YandexAfisha.RenderCards(result.Items)
        Catch ex As Exception
            markup = ""
        End Try

        If String.IsNullOrEmpty(markup) Then
            context.Response.StatusCode = 204
            Return
        End If

        context.Response.ContentType = "text/html; charset=utf-8"
        context.Response.ContentEncoding = New System.Text.UTF8Encoding(False)

        ' Сколько карточек в ответе — страница по этому числу решает, есть ли смысл в
        ' кнопке «Показать ещё»: пришло меньше, чем просили, — дальше ничего нет.
        context.Response.AppendHeader("X-Afisha-Count", result.Items.Count.ToString(CultureInfo.InvariantCulture))

        ' Не кэшировать у посетителя: список и так лежит в памяти приложения на полчаса, а
        ' ответ, застрявший в браузере, пережил бы обновление афиши.
        context.Response.AppendHeader("Cache-Control", "private, no-store, max-age=0")
        context.Response.Write(markup)
    End Sub

    Public ReadOnly Property IsReusable As Boolean Implements IHttpHandler.IsReusable
        Get
            Return True
        End Get
    End Property

End Class
