<%@ WebHandler Language="VB" Class="AssistantHandler" %>

Imports System
Imports System.Collections
Imports System.Collections.Generic
Imports System.IO
Imports System.Text
Imports System.Web
Imports System.Web.Caching
Imports System.Web.Script.Serialization
Imports HotelsApp

''' <summary>
''' Помощник по подбору жилья — обмен репликами с посетителем (assistant.js).
'''
''' Запрос:  POST Assistant.ashx, тело — JSON {"messages":[{"role":"user","text":"..."}, ...]}
''' Ответ:   {"reply":"...","hotels":[{"name","price","stars","rating","url","image"}],
'''           "city":{"name","url"},"error":""}
'''
''' Вся работа с моделью — в HotelsApp.AssistantAgent; здесь только разбор запроса, защита от
''' перебора и сборка ответа. Ключ API в браузер не уходит ни при каких условиях.
'''
''' Ограничения намеренно жёсткие: это публичная ручка, за каждый вызов которой платит
''' владелец сайта. Длина реплики, длина переписки и число запросов с одного адреса в минуту
''' ограничены; превышение — отказ без обращения к модели.
''' </summary>
Public Class AssistantHandler
    Implements IHttpHandler

    ''' <summary>Сколько запросов с одного адреса разрешено в минуту.</summary>
    Private Const RequestsPerMinute As Integer = 10

    ''' <summary>Длина одной реплики посетителя.</summary>
    Private Const MaxMessageLength As Integer = 1000

    ''' <summary>Сколько последних реплик переписки берём в работу.</summary>
    Private Const MaxHistory As Integer = 12

    Public Sub ProcessRequest(context As HttpContext) Implements IHttpHandler.ProcessRequest
        context.Response.ContentType = "application/json; charset=utf-8"
        ' New UTF8Encoding(False), а не Encoding.UTF8 — тот пишет BOM, на котором ломается
        ' разбор JSON в браузере (та же грабля, что в MetroStations.ashx).
        context.Response.ContentEncoding = New UTF8Encoding(False)
        context.Response.Cache.SetCacheability(HttpCacheability.NoCache)

        If Not String.Equals(context.Request.HttpMethod, "POST", StringComparison.OrdinalIgnoreCase) Then
            context.Response.StatusCode = 405
            WriteError(context, "Только POST.")
            Return
        End If

        If Not AssistantAgent.IsEnabled() Then
            WriteError(context, "Помощник сейчас недоступен.")
            Return
        End If

        If Not AllowRequest(context) Then
            context.Response.StatusCode = 429
            WriteError(context, "Слишком много запросов подряд. Подождите минуту.")
            Return
        End If

        Dim serializer As New JavaScriptSerializer()

        Dim history As List(Of AssistantMessage) = ReadHistory(context, serializer)
        If history Is Nothing OrElse history.Count = 0 Then
            WriteError(context, "Пустой запрос.")
            Return
        End If

        Dim outcome As AssistantAnswer = AssistantAgent.Answer(history)

        Dim hotels As New List(Of Object)
        If outcome.Hotels IsNot Nothing Then
            For Each hotel As BigDataHotel In outcome.Hotels
                Dim row As New Dictionary(Of String, Object)
                row("id") = hotel.HotelId
                row("name") = hotel.Name
                row("stars") = hotel.Stars
                row("type") = hotel.TypeHotel
                row("image") = hotel.ImageUrl
                row("url") = "/hotel/" & HttpUtility.UrlPathEncode(Convert.ToString(hotel.HotelId))
                If hotel.Rating.HasValue Then
                    row("rating") = Math.Round(hotel.Rating.Value, 1)
                End If
                If hotel.Price.HasValue Then
                    row("price") = HotelsFormat.FormatYandexPrice(hotel.Price.Value, hotel.Currency)
                End If
                hotels.Add(row)
            Next
        End If

        Dim city As New Dictionary(Of String, Object)
        city("name") = outcome.CityName
        If outcome.CityId > 0 AndAlso Not String.IsNullOrEmpty(outcome.CityUrl) Then
            city("url") = "/" & HotelsFormat.UrlSlug(outcome.CityUrl) & "/" & outcome.CityId
        Else
            city("url") = ""
        End If

        Dim payload As New Dictionary(Of String, Object)
        payload("reply") = outcome.Reply
        payload("hotels") = hotels
        payload("city") = city
        payload("error") = outcome.ErrorMessage

        context.Response.Write(serializer.Serialize(payload))
    End Sub

    ''' <summary>
    ''' Разбор тела запроса. Берём только последние MaxHistory реплик: переписку хранит
    ''' браузер, и доверять её длине нельзя — за длинный хвост платил бы владелец сайта.
    ''' </summary>
    Private Function ReadHistory(context As HttpContext, serializer As JavaScriptSerializer) As List(Of AssistantMessage)
        Dim body As String = ""

        Try
            Using reader As New StreamReader(context.Request.InputStream, Encoding.UTF8)
                body = reader.ReadToEnd()
            End Using
        Catch
            Return Nothing
        End Try

        If String.IsNullOrEmpty(body) OrElse body.Length > 64000 Then
            Return Nothing
        End If

        Dim root As Dictionary(Of String, Object) = Nothing
        Try
            root = TryCast(serializer.Deserialize(Of Dictionary(Of String, Object))(body), Dictionary(Of String, Object))
        Catch
            Return Nothing
        End Try

        If root Is Nothing Then
            Return Nothing
        End If

        Dim rawMessages As Object = Nothing
        If Not root.TryGetValue("messages", rawMessages) Then
            Return Nothing
        End If

        Dim list = TryCast(rawMessages, ArrayList)
        If list Is Nothing Then
            Return Nothing
        End If

        Dim result As New List(Of AssistantMessage)
        For Each rawItem As Object In list
            Dim item = TryCast(rawItem, Dictionary(Of String, Object))
            If item Is Nothing Then
                Continue For
            End If

            Dim text As Object = Nothing
            item.TryGetValue("text", text)
            Dim value As String = Convert.ToString(text)
            If String.IsNullOrEmpty(value) Then
                Continue For
            End If
            If value.Length > MaxMessageLength Then
                value = value.Substring(0, MaxMessageLength)
            End If

            Dim role As Object = Nothing
            item.TryGetValue("role", role)

            Dim message As New AssistantMessage()
            message.Role = If(Convert.ToString(role) = "assistant", "assistant", "user")
            message.Text = value
            result.Add(message)
        Next

        If result.Count > MaxHistory Then
            result = result.GetRange(result.Count - MaxHistory, MaxHistory)
        End If

        Return result
    End Function

    ''' <summary>
    ''' Счётчик запросов по адресу в окне в одну минуту (HttpRuntime.Cache с абсолютным сроком
    ''' жизни — отдельного хранилища ради этого заводить не стали). Прокси-заголовкам не верим:
    ''' X-Forwarded-For подделывается одной строкой, и защита превратилась бы в украшение.
    ''' </summary>
    Private Function AllowRequest(context As HttpContext) As Boolean
        Dim ip As String = context.Request.UserHostAddress
        If String.IsNullOrEmpty(ip) Then
            Return True
        End If

        Dim key As String = "assistant_rate|" & ip
        Dim window As RateWindow = TryCast(HttpRuntime.Cache(key), RateWindow)

        If window Is Nothing Then
            window = New RateWindow()
            window.Count = 1
            HttpRuntime.Cache.Insert(key, window, Nothing, DateTime.UtcNow.AddMinutes(1), Cache.NoSlidingExpiration)
            Return True
        End If

        If window.Count >= RequestsPerMinute Then
            Return False
        End If

        ' Счётчик меняем в самом объекте, а не через Cache(key) = ... : присваивание
        ' индексатором кладёт запись заново, уже без срока жизни, и окно перестало бы
        ' заканчиваться вовсе.
        window.Count += 1
        Return True
    End Function

    ''' <summary>Счётчик запросов одного адреса в текущем окне. См. AllowRequest.</summary>
    Private Class RateWindow
        Public Property Count As Integer = 0
    End Class

    Private Sub WriteError(context As HttpContext, message As String)
        Dim serializer As New JavaScriptSerializer()
        Dim payload As New Dictionary(Of String, Object)
        payload("reply") = ""
        payload("hotels") = New List(Of Object)
        payload("error") = message
        context.Response.Write(serializer.Serialize(payload))
    End Sub

    Public ReadOnly Property IsReusable() As Boolean Implements IHttpHandler.IsReusable
        Get
            Return True
        End Get
    End Property
End Class
