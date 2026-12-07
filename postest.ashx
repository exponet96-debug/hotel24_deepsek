<%@ WebHandler Language="VB" Class="PositionTestHandler" %>
<%@ Import Namespace="System" %>
<%@ Import Namespace="System.Collections.Generic" %>
<%@ Import Namespace="System.Diagnostics" %>
<%@ Import Namespace="System.Globalization" %>
<%@ Import Namespace="System.Web" %>
<%@ Import Namespace="System.Web.Script.Serialization" %>
<%@ Import Namespace="HotelsApp" %>

<%--
    ВРЕМЕННЫЙ обработчик. Нужен ровно для одного: проверить клиент YandexSearchApi
    с самого сервера, где расшифровываются ключи из web.config. Отвечает только
    локальным запросам (Request.IsLocal), то есть с 127.0.0.1; снаружи — 404.
    После проверки файл удаляется, в репозитории он не остаётся.
--%>

Public Class PositionTestHandler
    Implements IHttpHandler

    Public Sub ProcessRequest(context As HttpContext) Implements IHttpHandler.ProcessRequest
        If Not context.Request.IsLocal Then
            context.Response.StatusCode = 404
            Return
        End If

        Dim query As String = If(context.Request("q"), "")
        Dim url As String = If(context.Request("url"), "")

        Dim region As Integer = 213
        Integer.TryParse(context.Request("region"), NumberStyles.Integer, CultureInfo.InvariantCulture, region)

        Dim pages As Integer = 1
        Integer.TryParse(context.Request("pages"), NumberStyles.Integer, CultureInfo.InvariantCulture, pages)

        Dim watch As Stopwatch = Stopwatch.StartNew()
        Dim result As YandexSearchApi.PositionResult = YandexSearchApi.CheckPosition(query, url, region, pages)
        watch.Stop()

        Dim payload As New Dictionary(Of String, Object)()
        payload("position") = result.Position
        payload("foundUrl") = result.FoundUrl
        payload("pagesChecked") = result.PagesChecked
        payload("docsChecked") = result.DocsChecked
        payload("error") = result.ErrorText
        payload("elapsedMs") = watch.ElapsedMilliseconds

        context.Response.ContentType = "application/json; charset=utf-8"
        context.Response.Write(New JavaScriptSerializer().Serialize(payload))
    End Sub

    Public ReadOnly Property IsReusable As Boolean Implements IHttpHandler.IsReusable
        Get
            Return False
        End Get
    End Property
End Class
