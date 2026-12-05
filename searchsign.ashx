<%@ WebHandler Language="VB" Class="SearchSignHandler" %>

Imports System
Imports System.Collections.Generic
Imports System.Linq
Imports System.Text
Imports System.Web
Imports System.Web.Script.Serialization
Imports HotelsApp

''' <summary>
''' Новая подпись адреса выдачи: панель-карточка меняет даты или число гостей, а /online
''' принимает адрес только со своей подписью (SearchUrlSignature). Без неё сервер считает
''' адрес подобранным руками и уводит на главную — это и был «редирект при смене гостей».
'''
''' Запрос: POST /searchsign.ashx
'''   q = строка запроса текущей страницы (без ведущего "?")
'''   checkin, checkout, adults = новые значения
''' Ответ:  {"ok":true,"query":"lat=…&checkin=…&sig=…"} либо {"ok":false}
''' Адрес страницы клиент подставляет сам (location.pathname), сервер отдаёт только запрос.
'''
''' Защита — главное здесь. Подписываем ТОЛЬКО в ответ на уже подписанный адрес: сначала
''' проверяем sig присланной строки. Иначе это была бы открытая ручка, выдающая подписи
''' кому угодно и на что угодно, и защита «адрес принимается только из формы поиска»
''' перестала бы значить что-либо. Меняются при этом только даты и число гостей — ровно
''' то, что панель умеет менять.
'''
''' Адрес строчными буквами: правило Lowercase_urls в web.config отдаёт на адрес с
''' заглавной 301, и POST терялся бы.
''' </summary>
Public Class SearchSignHandler
    Implements IHttpHandler

    ''' <summary>Строка запроса выдачи — это десяток параметров; 2000 символов с запасом.</summary>
    Private Const MaxQueryLength As Integer = 2000

    ''' <summary>Что панель разрешено менять. Остальные параметры переносятся как есть.</summary>
    Private Shared ReadOnly EditableParams As String() = {"checkin", "checkout", "adults"}

    Public Sub ProcessRequest(context As HttpContext) Implements IHttpHandler.ProcessRequest
        context.Response.ContentType = "application/json; charset=utf-8"
        ' New UTF8Encoding(False): Encoding.UTF8 пишет BOM, и разбор ответа в браузере падал
        ' (та же грабля, что в hotelabout.ashx и yandexapi.ashx).
        context.Response.ContentEncoding = New UTF8Encoding(False)

        ' Только POST: обработчик меняет то, что влияет на выдачу, и GET разрешать незачем.
        If Not String.Equals(context.Request.HttpMethod, "POST", StringComparison.OrdinalIgnoreCase) Then
            WriteEmpty(context)
            Return
        End If

        Dim raw As String = If(context.Request.Form("q"), "")

        If raw.StartsWith("?"c) Then
            raw = raw.Substring(1)
        End If

        If raw.Length = 0 OrElse raw.Length > MaxQueryLength Then
            WriteEmpty(context)
            Return
        End If

        Dim values As New Dictionary(Of String, String)(StringComparer.OrdinalIgnoreCase)
        Dim order As New List(Of String)

        For Each pair As String In raw.Split("&"c)
            If pair.Length = 0 Then
                Continue For
            End If

            Dim eq As Integer = pair.IndexOf("="c)
            Dim key As String = HttpUtility.UrlDecode(If(eq < 0, pair, pair.Substring(0, eq)))
            Dim value As String = HttpUtility.UrlDecode(If(eq < 0, "", pair.Substring(eq + 1)))

            If key.Length = 0 Then
                Continue For
            End If

            If Not values.ContainsKey(key) Then
                order.Add(key)
            End If

            values(key) = value
        Next

        Dim provided As String = ""

        If values.ContainsKey(SearchUrlSignature.ParamName) Then
            provided = values(SearchUrlSignature.ParamName)
        End If

        ' Подпись присланного адреса должна сходиться: иначе ручка подписывала бы что угодно.
        If Not SearchUrlSignature.IsValid(Function(name) ValueOf(values, name), provided) Then
            ' Диагностика для владельца: видно, какая строка подписывалась и что пришло.
            If context.Request.QueryString("debug") = "1" AndAlso OwnerAccess.IsOwnerRequest(context.Request) Then
                context.Response.ContentType = "text/plain; charset=utf-8"

                Dim payload2 As New Dictionary(Of String, Object)()
                payload2("provided") = provided
                payload2("computed") = SearchUrlSignature.Compute(Function(name) ValueOf(values, name))
                payload2("names") = String.Join(",", SearchUrlSignature.SignedParamNames)
                payload2("parts") = String.Join(" | ", SearchUrlSignature.SignedParamNames.
                    Select(Function(name) name & "=" & ValueOf(values, name)).ToArray())

                context.Response.Write(New JavaScriptSerializer().Serialize(payload2))
                Return
            End If

            WriteEmpty(context)
            Return
        End If

        For Each name As String In EditableParams
            Dim nextValue As String = If(context.Request.Form(name), "")

            If nextValue.Length = 0 Then
                Continue For
            End If

            If Not values.ContainsKey(name) Then
                order.Add(name)
            End If

            values(name) = nextValue
        Next

        Dim signature As String = SearchUrlSignature.Compute(Function(name) ValueOf(values, name))
        Dim query As New StringBuilder()

        For Each key As String In order
            ' Старую подпись не переносим: ниже встанет новая.
            If String.Equals(key, SearchUrlSignature.ParamName, StringComparison.OrdinalIgnoreCase) Then
                Continue For
            End If

            If query.Length > 0 Then
                query.Append("&"c)
            End If

            query.Append(HttpUtility.UrlEncode(key)).Append("="c).
                Append(HttpUtility.UrlEncode(ValueOf(values, key)))
        Next

        If query.Length > 0 Then
            query.Append("&"c)
        End If

        query.Append(SearchUrlSignature.ParamName).Append("="c).
            Append(HttpUtility.UrlEncode(signature))

        Dim payload As New Dictionary(Of String, Object)()
        payload("ok") = True
        payload("query") = query.ToString()

        context.Response.Write(New JavaScriptSerializer().Serialize(payload))
    End Sub

    ''' <summary>Значение параметра; отсутствующий — пустая строка, как и при подписи.</summary>
    Private Shared Function ValueOf(values As Dictionary(Of String, String), name As String) As String
        Dim value As String = ""

        If values.TryGetValue(name, value) Then
            Return value
        End If

        Return ""
    End Function

    Private Shared Sub WriteEmpty(context As HttpContext)
        context.Response.Write("{""ok"":false}")
    End Sub

    Public ReadOnly Property IsReusable As Boolean Implements IHttpHandler.IsReusable
        Get
            Return True
        End Get
    End Property
End Class
