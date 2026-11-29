<%@ WebHandler Language="VB" Class="VoiceToTextHandler" %>

Imports System
Imports System.Collections.Generic
Imports System.IO
Imports System.Text
Imports System.Web
Imports System.Web.Caching
Imports System.Web.Script.Serialization
Imports HotelsApp

''' <summary>
''' Расшифровка надиктованного — запасной путь голосового ввода для страницы /chat.
'''
''' Запрос:  POST voicetotext.ashx, тело — сам звук, тип в заголовке Content-Type
'''          ("audio/webm", "audio/mp4" и т.п.).
''' Ответ:   {"text":"...","error":""}
'''
''' Тело сырым звуком, а не multipart: браузер и так умеет послать запись одним куском
''' (fetch(body: blob)), а разбирать multipart на своей стороне значило бы писать разбор
''' ради удобства, которого никто не просил. Наружу, к Cloud.ru, multipart собирается уже
''' в CloudSpeechToText — там он обязателен, так в их примере.
'''
''' Адрес в разметке СТРОЧНЫМИ. В web.config есть правило Lowercase_urls: адрес с
''' заглавной буквой оно отдаёт как 301, а браузер после 301 повторяет запрос методом
''' GET — POST теряется, и обработчик отвечает 405. Ровно на этом уже обожглись с
''' Hit.ashx, см. footer.js.
'''
''' Ключ API в браузер не уходит ни при каких условиях.
''' </summary>
Public Class VoiceToTextHandler
    Implements IHttpHandler

    ' Кому открыта ручка — то же правило, что у страницы /chat и у отправки сообщений,
    ' см. ChatAccess. Иначе страница открылась бы, а голос отвечал бы 404.

    ''' <summary>
    ''' Сколько расшифровок с одного адреса разрешено в минуту. Меньше, чем реплик в
    ''' чате: расшифровка минуты речи стоит дороже короткого вопроса, а надиктовывать
    ''' чаще раза в несколько секунд человек всё равно не станет.
    ''' </summary>
    Private Const RequestsPerMinute As Integer = 6

    ''' <summary>
    ''' Потолок на размер записи. Запись в браузере идёт сжатой (opus или aac), и минута
    ''' речи занимает около полумегабайта — четырёх хватает с запасом на любую разумную
    ''' фразу. Это же и защита: открытая ручка, принимающая файлы без предела, — готовая
    ''' мишень, а платит за расшифровку владелец сайта.
    ''' </summary>
    Private Const MaxBytes As Integer = 4 * 1024 * 1024

    ''' <summary>Короче этого — не речь, а щелчок по кнопке. Расшифровывать нечего.</summary>
    Private Const MinBytes As Integer = 512

    Public ReadOnly Property IsReusable As Boolean Implements IHttpHandler.IsReusable
        Get
            Return False
        End Get
    End Property

    Public Sub ProcessRequest(context As HttpContext) Implements IHttpHandler.ProcessRequest
        context.Response.ContentType = "application/json; charset=utf-8"
        context.Response.Cache.SetCacheability(HttpCacheability.NoCache)

        If Not ChatAccess.IsAllowed(context.Request) Then
            context.Response.StatusCode = 404
            context.Response.StatusDescription = "Not Found"
            context.Response.TrySkipIisCustomErrors = True
            Return
        End If

        ' Отметки о пройденной проверке браузера ручка больше НЕ спрашивает: заслонку
        ' с /chat сняли (Global.asax, IsGuardedByChallenge), и отметки у человека,
        ' пришедшего прямо на страницу помощника, просто нет.
        '
        ' Что осталось от перебора: ограничитель частоты по адресу, потолок и пол на
        ' размер записи ниже.

        If Not String.Equals(context.Request.HttpMethod, "POST", StringComparison.OrdinalIgnoreCase) Then
            context.Response.StatusCode = 405
            WriteError(context, "Только POST.")
            Return
        End If

        If Not AllowRequest(context) Then
            ' 429 и отказ БЕЗ обращения к площадке, то есть бесплатно.
            context.Response.StatusCode = 429
            WriteError(context, "Слишком часто. Подождите минуту.")
            Return
        End If

        Dim audio As Byte() = ReadBody(context)

        If audio Is Nothing OrElse audio.Length < MinBytes Then
            WriteError(context, "Запись слишком короткая.")
            Return
        End If

        If audio.Length > MaxBytes Then
            WriteError(context, "Запись слишком длинная.")
            Return
        End If

        Dim outcome As SpeechToTextResult =
            CloudSpeechToText.Transcribe(audio, context.Request.ContentType)

        If Not String.IsNullOrEmpty(outcome.ErrorMessage) Then
            ' Ответ площадки целиком показываем ТОЛЬКО владельцу и только по явной
            ' просьбе: там бывает и текст запроса, и подробности о ключе. Зато с ним
            ' видно, чем именно она недовольна, — обычно форматом записи.
            Dim detail As String = ""

            If context.Request.QueryString("debug") = "1" AndAlso
               OwnerAccess.IsOwnerRequest(context.Request) Then
                detail = outcome.Detail
            End If

            WriteJson(context, New Dictionary(Of String, Object) From {
                {"text", ""}, {"error", outcome.ErrorMessage}, {"detail", detail}})
            Return
        End If

        WriteJson(context, New Dictionary(Of String, Object) From {
            {"text", outcome.Text}, {"error", ""}})
    End Sub

    ''' <summary>
    ''' Тело запроса целиком. Читаем ограниченно: больше MaxBytes не берём вовсе, иначе
    ''' размер присланного задавал бы не сайт, а тот, кто его прислал.
    ''' </summary>
    Private Function ReadBody(context As HttpContext) As Byte()
        Try
            Dim limit As Integer = MaxBytes + 1

            Using buffer As New MemoryStream()
                Dim chunk(16 * 1024 - 1) As Byte
                Dim read As Integer

                Do
                    read = context.Request.InputStream.Read(chunk, 0, chunk.Length)

                    If read > 0 Then
                        buffer.Write(chunk, 0, read)
                    End If
                Loop While read > 0 AndAlso buffer.Length <= limit

                Return buffer.ToArray()
            End Using
        Catch ex As Exception
            Return Nothing
        End Try
    End Function

    ''' <summary>
    ''' Счётчик запросов по адресу в окне в одну минуту. Устройство взято у ChatSend.ashx
    ''' слово в слово, включая грабли: счётчик меняется В САМОМ объекте, а не присваиванием
    ''' через Cache(key) = ... — то кладёт запись заново, уже без срока жизни, и окно
    ''' перестало бы заканчиваться вовсе.
    '''
    ''' Адрес берётся из Request.UserHostAddress — адреса соединения. Заголовку
    ''' X-Forwarded-For верить нельзя: подделать его может кто угодно одной строкой.
    ''' </summary>
    Private Function AllowRequest(context As HttpContext) As Boolean
        Dim ip As String = context.Request.UserHostAddress

        If String.IsNullOrEmpty(ip) Then
            Return True
        End If

        Dim key As String = "voicetotext_rate|" & ip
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

        window.Count += 1
        Return True
    End Function

    ''' <summary>Счётчик запросов одного адреса в текущем окне. См. AllowRequest.</summary>
    Private Class RateWindow
        Public Property Count As Integer = 0
    End Class

    Private Sub WriteError(context As HttpContext, message As String)
        WriteJson(context, New Dictionary(Of String, Object) From {
            {"text", ""}, {"error", message}})
    End Sub

    Private Sub WriteJson(context As HttpContext, payload As Dictionary(Of String, Object))
        Dim serializer As New JavaScriptSerializer()
        context.Response.Write(serializer.Serialize(payload))
    End Sub

End Class
