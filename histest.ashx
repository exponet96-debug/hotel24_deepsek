<%@ WebHandler Language="VB" Class="HistoryTestHandler" %>

' ВРЕМЕННЫЙ обработчик: проверить, что с сервера доступна база z217499, что таблица
' истории создаётся и что запись/чтение/удаление проходят. Отвечает только 127.0.0.1.
' После проверки файл удаляется.

Public Class HistoryTestHandler
    Implements System.Web.IHttpHandler

    Public Sub ProcessRequest(context As System.Web.HttpContext) Implements System.Web.IHttpHandler.ProcessRequest
        If Not context.Request.IsLocal Then
            context.Response.StatusCode = 404
            Return
        End If

        Dim payload As New System.Collections.Generic.Dictionary(Of String, Object)()

        Try
            payload("siteDb") = HotelsApp.PositionHistory.SiteDatabaseName()
            payload("historyDb") = HotelsApp.PositionHistory.DatabaseName
            payload("schemaOk") = False
            payload("connOk") = False

            HotelsApp.PositionHistory.EnsureSchema()
            payload("schemaOk") = True

            Dim probe As New System.Collections.Generic.List(Of HotelsApp.YandexSearchApi.PositionResult)()
            Dim one As New HotelsApp.YandexSearchApi.PositionResult()
            one.Query = "__probe__"
            one.Position = 1
            one.FoundUrl = "https://example.com/probe"
            one.PagesChecked = 1
            one.DocsChecked = 1
            one.ElapsedMs = 1
            probe.Add(one)

            Dim batch As System.Guid = System.Guid.NewGuid()
            payload("saved") = HotelsApp.PositionHistory.Save(batch, "example.com", 213, 1, probe)

            Using connection As New System.Data.SqlClient.SqlConnection(HotelsApp.PositionHistory.ConnectionString())
                connection.Open()
                payload("connOk") = True

                Using command As New System.Data.SqlClient.SqlCommand("SELECT COUNT(*) FROM dbo.YandexPositionHistory WHERE BatchId = @b", connection)
                    command.Parameters.AddWithValue("@b", batch)
                    payload("probeRows") = CInt(command.ExecuteScalar())
                End Using

                Using command As New System.Data.SqlClient.SqlCommand("DELETE FROM dbo.YandexPositionHistory WHERE BatchId = @b", connection)
                    command.Parameters.AddWithValue("@b", batch)
                    command.ExecuteNonQuery()
                End Using

                Using command As New System.Data.SqlClient.SqlCommand("SELECT COUNT(*) FROM dbo.YandexPositionHistory", connection)
                    payload("rowsInTable") = CInt(command.ExecuteScalar())
                End Using
            End Using

            payload("error") = ""
        Catch ex As System.Exception
            payload("error") = ex.GetType().Name & ": " & ex.Message
        End Try

        context.Response.ContentType = "application/json; charset=utf-8"
        context.Response.Write(New System.Web.Script.Serialization.JavaScriptSerializer().Serialize(payload))
    End Sub

    Public ReadOnly Property IsReusable As Boolean Implements System.Web.IHttpHandler.IsReusable
        Get
            Return False
        End Get
    End Property
End Class
