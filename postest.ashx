<%@ WebHandler Language="VB" Class="PositionTestHandler" %>

<%--
    ВРЕМЕННЫЙ обработчик. Нужен ровно для одного: проверить клиент YandexSearchApi
    с самого сервера, где расшифровываются ключи из web.config. Отвечает только
    локальным запросам (Request.IsLocal), то есть с 127.0.0.1; снаружи — 404.
    После проверки файл удаляется, в репозитории он не остаётся.

    Директивы Import в .ashx не поддерживаются, поэтому все типы названы полными
    именами, а не через Imports.
--%>

Public Class PositionTestHandler
    Implements System.Web.IHttpHandler

    Public Sub ProcessRequest(context As System.Web.HttpContext) Implements System.Web.IHttpHandler.ProcessRequest
        If Not context.Request.IsLocal Then
            context.Response.StatusCode = 404
            Return
        End If

        Dim query As String = If(context.Request("q"), "")
        Dim url As String = If(context.Request("url"), "")

        Dim region As Integer = 213
        Integer.TryParse(context.Request("region"), System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, region)

        Dim pages As Integer = 1
        Integer.TryParse(context.Request("pages"), System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, pages)

        Dim watch As New System.Diagnostics.Stopwatch()
        watch.Start()

        Dim result As HotelsApp.YandexSearchApi.PositionResult =
            HotelsApp.YandexSearchApi.CheckPosition(query, url, region, pages)

        watch.Stop()

        Dim payload As New System.Collections.Generic.Dictionary(Of String, Object)()
        payload("position") = result.Position
        payload("foundUrl") = result.FoundUrl
        payload("pagesChecked") = result.PagesChecked
        payload("docsChecked") = result.DocsChecked
        payload("error") = result.ErrorText
        payload("elapsedMs") = watch.ElapsedMilliseconds

        context.Response.ContentType = "application/json; charset=utf-8"
        context.Response.Write(New System.Web.Script.Serialization.JavaScriptSerializer().Serialize(payload))
    End Sub

    Public ReadOnly Property IsReusable As Boolean Implements System.Web.IHttpHandler.IsReusable
        Get
            Return False
        End Get
    End Property
End Class
