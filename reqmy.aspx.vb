


Imports System.IO
Imports System.Net

Imports System.Net.Http
Imports System.Threading
Imports System.Threading.Tasks


Imports System.Data
Imports System.Data.SqlClient
Imports Newtonsoft.Json.Linq
Imports Newtonsoft.Json
Imports System.Web.Script.Serialization
Imports System
Imports System.Runtime.Remoting.Contexts
Imports System.Text
Imports System.Web.Caching
Imports System.Web.UI
Imports System.Configuration
Imports HotelsApp

Partial Class reqmy
    Inherits Page




    Protected Sub Page_Load(ByVal sender As Object, ByVal e As System.EventArgs) Handles Me.Load





Dim json_request As String
    Dim reader = New StreamReader(Request.InputStream)

    If True Then
        json_request = reader.ReadToEnd()
   End If

        'json_reques  =   "{""checkin"": ""2022-04-20"",""min_price"":1000,""max_price"":10000, ""order_by"":""distance"",""property_type"":""all"", ""checkout"": ""2022-04-21"",""residency"": ""gb"",""language"": ""en"",""guests"": [{""adults"": 2,""children"": []}],""longitude"": 37.6173,""latitude"": 55.755826,""radius"": 1000,""currency"": ""EUR""}"



        Response.ContentType = "application/json; charset=utf-8"


        Dim connetionString As String
        Dim str_ As String
        Dim connection As SqlConnection
        Dim adapter As SqlDataAdapter
        Dim command As New SqlCommand
        Dim param As SqlParameter
        Dim enc As Encoding = New UTF8Encoding(True, True)
        Dim mylanguage As String
        Dim ds As New DataSet

         If Context.Cache("wwceeacwwhe_w" +  json_request) Is Nothing Then

        ' Та же строка подключения (web.config, <connectionStrings>), что и в остальном
        ' проекте (см. HotelsDb.ConnectionStringName в App_Code/HotelsCommon.vb) — раньше
        ' здесь была захардкожена строка с открытым паролем.
        connetionString = ConfigurationManager.ConnectionStrings(HotelsDb.ConnectionStringName).ConnectionString
            connection = New SqlConnection(connetionString)

            connection.Open()
            command.Connection = connection
            command.CommandType = CommandType.StoredProcedure

            command.CommandText = "reqmy"

            command.Parameters.Add("req", SqlDbType.VarChar).Value = json_request
            adapter = New SqlDataAdapter(command)

            Response.ContentType = "application/json"

        adapter.Fill(ds)



        writeds(ds)

        Context.Cache.Add("wwceeacwwhe_w" + json_request, ds, Nothing, Cache.NoAbsoluteExpiration, TimeSpan.FromSeconds(1), CacheItemPriority.Default, Nothing)

            connection.Close()
            connection.Dispose()


        Else



        ds = CType(Context.Cache("wwceeacwwhe_w" + json_request), DataSet)

        writeds(ds)



        End If





    End Sub


    Public Function writeds(ByVal ds As DataSet)

        Response.Write(ds.Tables(0).Rows(0).Item(0))



    End Function


    Function myreturnQuery(ByVal myrequest_string) As String
        If String.IsNullOrEmpty(myrequest_string) Then
            Return "-1"
        Else
            Return myrequest_string
        End If

    End Function





End Class



