<%@ Page Language="VB" %>
<%@ Import Namespace="System.Data" %>
<%@ Import Namespace="System.Data.SqlClient" %>
<%@ Import Namespace="System.Configuration" %>
<%
    Response.ContentType = "text/plain; charset=utf-8"
    Dim cs As String = ConfigurationManager.ConnectionStrings("SqlServer").ConnectionString
    Using conn As New SqlConnection(cs)
        conn.Open()
        For Each q As String In New String() {
            "SELECT TOP (3) id, name, city_id, lat, lng FROM z217499.dbo.torg_center WHERE city_id = 1 AND lat IS NOT NULL",
            "SELECT TOP (3) id, name, city_id, lat, lng FROM z217499.dbo.edu WHERE city_id = 1 AND lat IS NOT NULL",
            "SELECT TOP (3) id, name, city_id, lat, lng FROM z217499.dbo.science WHERE city_id = 1 AND lat IS NOT NULL",
            "SELECT TOP (3) vok_id, vok, city_id, lat, lng, type FROM z217499.dbo.vok WHERE city_id = 1 AND lat IS NOT NULL AND type = 2"
        }
            Response.Write("--- " & q.Substring(0, Math.Min(90, q.Length)) & vbCrLf)
            Try
                Using cmd As New SqlCommand(q, conn)
                    Using r As SqlDataReader = cmd.ExecuteReader()
                        While r.Read()
                            Dim parts As New List(Of String)
                            For i As Integer = 0 To r.FieldCount - 1
                                parts.Add(If(r.IsDBNull(i), "", r.GetValue(i).ToString()))
                            Next
                            Response.Write(String.Join(" | ", parts) & vbCrLf)
                        End While
                    End Using
                End Using
            Catch ex As Exception
                Response.Write("ERR: " & ex.Message & vbCrLf)
            End Try
        Next
    End Using
%>
