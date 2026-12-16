<%@ WebHandler Language="VB" Class="PositionCheckHandler" %>

Imports System
Imports System.Collections.Generic
Imports System.Web
Imports System.Web.Script.Serialization
Imports HotelsApp

''' <summary>
''' Проверка позиции ОДНОГО запроса — отдельным AJAX-запросом из раздела /stat?view=position.
'''
''' Зачем отдельным обработчиком, а не страницей. Раньше форма раздела отправлялась
''' обычным POST-ом, и вся проверка шла внутри отрисовки страницы: человек ждал до конца
''' списка с пустым экраном. Плюс квота Search API — 1 запрос в секунду, поэтому список
''' из полусотни запросов проверяется около минуты, и всё это время страница была занята.
'''
''' Теперь страница отправляет по одному запросу за раз и рисует строку сразу, как только
''' пришёл ответ (см. positionAjax в Stat.aspx). История пишется здесь же: один вызов —
''' одна строка PositionHistory.Save с общим BatchId, который присылает страница.
'''
''' Доступ тот же, что у /stat: только учётная запись владельца (или локальный запрос
''' с сервера — чтобы можно было проверить без входа).
''' </summary>
Public Class PositionCheckHandler
    Implements IHttpHandler

    Private Const OwnerEmail As String = "hotel24@yandex.ru"
    Private Const MaxQueryLength As Integer = 400
    Private Const MaxPages As Integer = 10

    Public ReadOnly Property IsReusable As Boolean Implements IHttpHandler.IsReusable
        Get
            Return False
        End Get
    End Property

    Public Sub ProcessRequest(context As HttpContext) Implements IHttpHandler.ProcessRequest
        context.Response.ContentType = "application/json; charset=utf-8"
        context.Response.Cache.SetCacheability(HttpCacheability.NoCache)

        Dim serializer As New JavaScriptSerializer()

        Try
            If Not IsAllowedClient(context) Then
                context.Response.StatusCode = 403
                ' Без этого IIS подменит наш JSON своей HTML-страницей ошибки.
                context.Response.TrySkipIisCustomErrors = True
                context.Response.Write(serializer.Serialize(New Dictionary(Of String, Object) From {
                    {"ok", False}, {"error", "Доступ запрещён."}}))
                Return
            End If

            ' --- Список запросов группы: страница сначала спрашивает его, а потом гоняет по одному.
            Dim groupText As String = context.Request("group")
            If Not String.IsNullOrEmpty(groupText) Then
                Dim groupId As Integer
                If Integer.TryParse(groupText.Trim(), groupId) AndAlso groupId > 0 Then
                    context.Response.Write(serializer.Serialize(New Dictionary(Of String, Object) From {
                        {"ok", True}, {"queries", PositionGroups.Queries(groupId)}}))
                    Return
                End If
            End If

            Dim query As String = (If(context.Request("q"), "")).Trim()
            If query.Length = 0 Then
                context.Response.Write(serializer.Serialize(New Dictionary(Of String, Object) From {
                    {"ok", False}, {"error", "Пустой запрос."}}))
                Return
            End If

            If query.Length > MaxQueryLength Then
                context.Response.Write(serializer.Serialize(New Dictionary(Of String, Object) From {
                    {"ok", False}, {"error", "Запрос длиннее " & MaxQueryLength & " символов."}}))
                Return
            End If

            Dim url As String = (If(context.Request("url"), "")).Trim()
            If url.Length = 0 Then
                context.Response.Write(serializer.Serialize(New Dictionary(Of String, Object) From {
                    {"ok", False}, {"error", "Не указан URL сайта."}}))
                Return
            End If

            Dim region As Integer = 213
            Dim parsedRegion As Integer
            If Integer.TryParse((If(context.Request("region"), "")).Trim(), parsedRegion) AndAlso parsedRegion > 0 Then
                region = parsedRegion
            End If

            Dim pages As Integer = 1
            Dim parsedPages As Integer
            If Integer.TryParse((If(context.Request("pages"), "")).Trim(), parsedPages) AndAlso parsedPages > 0 Then
                pages = Math.Min(parsedPages, MaxPages)
            End If

            Dim batchId As Guid = Guid.NewGuid()
            Dim batchText As String = (If(context.Request("batch"), "")).Trim()
            Dim parsedBatch As Guid
            If batchText.Length > 0 AndAlso Guid.TryParse(batchText, parsedBatch) Then
                batchId = parsedBatch
            End If

            ' Страница ждёт ответа до минуты (столько занимает запрос с десятью страницами плюс
            ' подъём сертификатов); лимит времени ASP.NET здесь не должен обрывать проверку.
            context.Server.ScriptTimeout = 120

            Dim result As YandexSearchApi.PositionResult = YandexSearchApi.CheckPosition(query, url, region, pages)

            ' История: ошибка записи не должна отменять уже полученную позицию — вернём её
            ' отдельным полем, страница покажет плашкой.
            Dim historyError As String = ""
            Try
                PositionHistory.Save(batchId, url, region, pages, New YandexSearchApi.PositionResult() {result})
            Catch ex As Exception
                historyError = ex.Message
            End Try

            context.Response.Write(serializer.Serialize(New Dictionary(Of String, Object) From {
                {"ok", True},
                {"query", result.Query},
                {"position", result.Position},
                {"foundUrl", result.FoundUrl},
                {"pagesChecked", result.PagesChecked},
                {"docsChecked", result.DocsChecked},
                {"elapsedMs", result.ElapsedMs},
                {"error", result.ErrorText},
                {"historyError", historyError},
                {"batch", batchId.ToString()}
            }))
        Catch ex As Exception
            context.Response.StatusCode = 500
            context.Response.Write(serializer.Serialize(New Dictionary(Of String, Object) From {
                {"ok", False}, {"error", ex.Message}}))
        End Try
    End Sub

    ''' <summary>
    ''' Доступ — как у /stat: учётная запись владельца. Локальный запрос (с самого сервера)
    ''' тоже пропускаем — так проверку можно запустить без входа.
    ''' </summary>
    Private Shared Function IsAllowedClient(context As HttpContext) As Boolean
        Try
            If context.Request.IsLocal Then
                Return True
            End If
        Catch
        End Try

        Try
            Dim account As AccountRow = Accounts.Current()
            If account Is Nothing Then
                Return False
            End If

            Dim email As String = ""
            If Not String.IsNullOrEmpty(account.Email) Then
                email = account.Email.Trim()
            End If

            Return String.Equals(email, OwnerEmail, StringComparison.OrdinalIgnoreCase)
        Catch
            Return False
        End Try
    End Function

End Class
