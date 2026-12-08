<%@ WebHandler Language="VB" Class="HistoryChartTestHandler" %>

' ВРЕМЕННЫЙ обработчик: проверить чтение истории и построение графика на подложенных
' строках. Пишет три строки за прошлые дни, читает их, строит SVG, проверяет, что это
' корректный XML, и удаляет строки. Отвечает только 127.0.0.1.

Public Class HistoryChartTestHandler
    Implements System.Web.IHttpHandler

    Public Sub ProcessRequest(context As System.Web.HttpContext) Implements System.Web.IHttpHandler.ProcessRequest
        If Not context.Request.IsLocal Then
            context.Response.StatusCode = 404
            Return
        End If

        Dim payload As New System.Collections.Generic.Dictionary(Of String, Object)()
        Dim batch As System.Guid = System.Guid.NewGuid()
        Dim testQuery As String = "__chart_probe__"

        Try
            HotelsApp.PositionHistory.EnsureSchema()

            Dim todayMsk As System.DateTime = System.DateTime.UtcNow.AddHours(3).Date
            Dim offsets As Integer() = {5, 3, 1}
            Dim positions As Integer() = {12, 8, 5}

            Using connection As New System.Data.SqlClient.SqlConnection(HotelsApp.PositionHistory.ConnectionString())
                connection.Open()

                For i As Integer = 0 To offsets.Length - 1
                    Using command As New System.Data.SqlClient.SqlCommand(
                        "INSERT INTO dbo.YandexPositionHistory " &
                        "(BatchId, CheckedAtUtc, QueryText, TargetUrl, RegionId, MaxPages, Position, FoundUrl, PagesChecked, DocsChecked, ElapsedMs) " &
                        "VALUES (@b, @at, @q, @u, 213, 1, @p, @fu, 1, @p, 500)", connection)
                        command.Parameters.AddWithValue("@b", batch)
                        command.Parameters.AddWithValue("@at", todayMsk.AddDays(-offsets(i)).AddHours(9))
                        command.Parameters.AddWithValue("@q", testQuery)
                        command.Parameters.AddWithValue("@u", "example.com")
                        command.Parameters.AddWithValue("@p", positions(i))
                        command.Parameters.AddWithValue("@fu", "https://example.com/page" & positions(i))
                        command.ExecuteNonQuery()
                    End Using
                Next
            End Using

            payload("tableExists") = HotelsApp.PositionHistory.TableExists()
            payload("queries") = HotelsApp.PositionHistory.Queries(10).Count

            Dim rows As System.Collections.Generic.List(Of HotelsApp.PositionHistory.CheckRow) =
                HotelsApp.PositionHistory.RecentForQuery(testQuery, 10)
            payload("rows") = rows.Count

            Dim points As System.Collections.Generic.List(Of HotelsApp.PositionHistory.DayPoint) =
                HotelsApp.PositionHistory.DailyBest(testQuery, 30)
            payload("points") = points.Count

            Dim svg As String = HotelsApp.PositionChart.Build(points, 30, todayMsk, testQuery)
            payload("svgLength") = svg.Length

            Try
                Dim doc As New System.Xml.XmlDocument()
                doc.LoadXml(svg)
                payload("svgOk") = True
                payload("svgRoot") = doc.DocumentElement.Name
            Catch ex As System.Exception
                payload("svgOk") = False
                payload("svgError") = ex.Message
            End Try

            payload("error") = ""
        Catch ex As System.Exception
            payload("error") = ex.GetType().Name & ": " & ex.Message
        Finally
            Try
                Using connection As New System.Data.SqlClient.SqlConnection(HotelsApp.PositionHistory.ConnectionString())
                    connection.Open()
                    Using command As New System.Data.SqlClient.SqlCommand("DELETE FROM dbo.YandexPositionHistory WHERE BatchId = @b", connection)
                        command.Parameters.AddWithValue("@b", batch)
                        command.ExecuteNonQuery()
                    End Using
                End Using
            Catch ex As System.Exception
                payload("cleanupError") = ex.Message
            End Try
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
