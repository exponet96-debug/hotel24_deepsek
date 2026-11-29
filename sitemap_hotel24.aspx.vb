
Imports System
Imports System.Collections.Generic
Imports System.Configuration
Imports System.Data
Imports System.Data.SqlClient
Imports System.Globalization
Imports System.IO
Imports System.Net
Imports System.Net.Http
Imports System.Net.NetworkInformation
Imports System.Net.Sockets
Imports System.Runtime.Versioning
Imports System.Text.RegularExpressions
Imports System.Threading
Imports System.Threading.Tasks
Imports System.Xml
Imports HotelsApp

Partial Class sitemap_hotel24
    Inherits Page


 Protected Sub Page_Load(ByVal sender As Object, ByVal e As System.EventArgs) Handles Me.Load




        Dim connetionString As String
        Dim connection As SqlConnection

        Dim adapter As SqlDataAdapter
        Dim command As New SqlCommand

        Dim param As SqlParameter

        Dim ds As New DataSet


           '-----------------------------------S_CITY
		dim s_city as string
        if String.IsNullOrEmpty(Request.QueryString("s_city") ) then
        s_city = "-1"
        else
        s_city =Request.QueryString("s_city")
        end if

         '-----------------------------------country
		dim country as string
        if String.IsNullOrEmpty(Request.QueryString("country") ) then
        country = "-1"
        else
        country =Request.QueryString("country")
        end if

   '-----------------------------------page
		dim page as string
        if String.IsNullOrEmpty(Request.QueryString("page") ) then
        page = "-1"
        else
       page =Request.QueryString("page")
        end if

        '-----------------------------------country_id
		dim country_id as string
        if String.IsNullOrEmpty(Request.QueryString("country_id") ) then
        country_id = "-1"
        else
       country_id =Request.QueryString("country_id")
        end if




        Dim i As Integer
        Dim MyTextBox As String


        If Request.UserAgent Like "*AhrefsBot*" Or
                Request.UserAgent Like "*PetalBot*" Or
            Request.UserAgent Like "*SeznamBot*" Then
            Response.StatusCode = "403"
            Response.StatusDescription = "403 Access Denied"


        Else

            ' Та же строка подключения (web.config, <connectionStrings>), что и в остальном
            ' проекте (см. HotelsDb.ConnectionStringName в App_Code/HotelsCommon.vb) — раньше
            ' здесь была захардкожена строка с открытым паролем.
            connetionString = ConfigurationManager.ConnectionStrings(HotelsDb.ConnectionStringName).ConnectionString
            connection = New SqlConnection(connetionString)

            connection.Open()
            command.Connection = connection
            command.CommandType = CommandType.StoredProcedure

            command.CommandText = "sitemap_hotel24"

            command.Parameters.Add("@HOST_URL", SqlDbType.nVarchar).Value = Request.Url.Host.ToLower()
            command.Parameters.Add("@RAW_URL", SqlDbType.VarChar).Value = Request.RawUrl
            command.Parameters.Add("@s_city", SqlDbType.nVarchar).Value = s_city
            command.Parameters.Add("@country", SqlDbType.nVarchar).Value = country
            command.Parameters.Add("@page", SqlDbType.nVarchar).Value = page
            command.Parameters.Add("@country_id", SqlDbType.NVarChar).Value = country_id
            command.Parameters.Add("@subdomen", SqlDbType.NVarChar).Value = GetSubdomain(Request.Url.ToString)

            adapter = New SqlDataAdapter(command)
            adapter.Fill(ds)

            ' Процедура возвращает набор строк только для тех адресов карты сайта,
            ' которые знает. Для незнакомого адреса она не возвращает вообще
            ' ничего, и обращение к ds.Tables(0) роняло страницу в "Server Error
            ' in '/' Application" — поисковик и посетитель видели 500 там, где по
            ' смыслу 404. Так вылезал, например, /sitemapmuseums?s_city=15: город
            ' в строке запроса вместо пути (адрес приводится к виду
            ' /sitemapmuseums/15 правилом RedirectSitemapCityQueryToPath в
            ' web.config, но защита нужна и на случай других незнакомых адресов).
            If ds.Tables.Count = 0 OrElse ds.Tables(0).Rows.Count = 0 Then
                connection.Close()
                Response.Clear()
                Response.StatusCode = 404
                Response.StatusDescription = "Not Found"
                Response.TrySkipIisCustomErrors = True
                Response.ContentType = "text/plain; charset=utf-8"
                Response.Write("sitemap not found")
                Return
            End If

            response.ContentType = "text/xml"

            For i = 0 To ds.Tables(0).Rows.Count - 1
                Response.Write(ds.Tables(0).Rows(i).Item(0).ToString().Replace("xhtml:link xmlns:xhtml=""http://www.w3.org/1999/xhtml"" xmlns=""http://www.sitemaps.org/schemas/sitemap/0.9""", "xhtml:link"))

            Next
            connection.Close()

        End If


    End Sub


    Function GetSubdomain(ByVal urlString As String) As String
        Try
            Dim uri As New Uri(urlString)

            ' Check if it's a DNS host name and has more than two parts (e.g., www.example.com)
            If uri.HostNameType = UriHostNameType.Dns AndAlso uri.Host.Split(".").Length > 2 Then
                ' Split the host into parts by the dot
                Dim hostParts As String() = uri.Host.Split(".")

                ' The last two parts are typically the domain and TLD (e.g., example.com)
                ' The parts before that are the subdomains
                Dim subdomainParts As New System.Collections.Generic.List(Of String)()
                For i As Integer = 0 To hostParts.Length - 3
                    subdomainParts.Add(hostParts(i))
                Next

                Return String.Join(".", subdomainParts)
            Else
                Return String.Empty ' No subdomain found or not a valid DNS host
            End If
        Catch ex As UriFormatException
            Console.WriteLine("Invalid URL format: " & ex.Message)
            Return String.Empty
        End Try
    End Function
End Class



