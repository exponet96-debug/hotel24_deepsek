


Imports System
Imports System.Configuration
Imports System.Data
Imports System.Data.SqlClient
Imports System.EnterpriseServices
Imports System.IO
Imports System.Net
Imports System.Net.Http
Imports System.Net.WebRequestMethods
Imports System.Runtime.CompilerServices
Imports System.Runtime.Remoting.Contexts
Imports System.Security.Policy
Imports System.Text
Imports System.Threading
Imports System.Threading.Tasks
Imports System.Web.Caching
Imports System.Web.Hosting
Imports System.Web.Script.Serialization
Imports System.Web.UI
Imports System.Web.UI.HtmlControls
Imports System.Windows.Forms
Imports System.Windows.Forms.VisualStyles.VisualStyleElement
Imports System.Windows.Forms.VisualStyles.VisualStyleElement.TextBox
Imports Microsoft.VisualBasic.Logging
Imports Newtonsoft.Json
Imports Newtonsoft.Json.Linq
Imports HotelsApp

Partial Class csstest4

    Inherits System.Web.UI.Page




    Protected Sub Page_Load(ByVal sender As Object, ByVal e As System.EventArgs) Handles Me.Load

        If Not Me.IsPostBack Then

            Me.BindGrid()
        End If

    End Sub





    Private Sub BindGrid()
        Dim dns_ As String

        Try

            Dim addr As IPAddress = IPAddress.Parse(Request.UserHostAddress())
            Dim entry As IPHostEntry = Dns.GetHostEntry(addr)


            dns_ = entry.HostName

        Catch ex As Exception

            '	Response.Write("Error msg: " + ex.Message)

            dns_ = "---"

        End Try



        Dim referer_ As String = "$$"



        Try

            Dim myReferrer As Uri = Request.UrlReferrer


            referer_ = myReferrer.ToString()


        Catch ex As Exception

            referer_ = "$NONEREFERER$"

        End Try



        Dim yaid As Integer

        If Request.QueryString("yaid") = "undefined" Then

            yaid = -1

        End If


        If Request.QueryString("yaid") <> "undefined" Then

            yaid = Request.QueryString("yaid")

        End If

        Dim url_ As String
        url_ = Request.Url.ToString

        Dim subdomen As String
        subdomen = "www"


        Dim s_city As String = 3

        ' Dim s() As String = {"31.181.204.111",
        ' "83.239.99.75",
        ' "46.158.153.3",
        ' "31.181.135.251",
        ' "46.158.159.250",
        ' "46.159.171.69",
        ' "46.159.54.70",
        ' "46.158.120.154",
        ' "5.138.226.77",
        ' "5.138.251.75",
        ' "198.16.74.45",
        ' "46.158.237.118",
        ' "185.185.217.75",
        ' "95.32.74.114",
        ' "185.174.135.100",
        ' "176.193.248.181",
        ' "8.218.248.49",
        ' "46.158.86.156",
        ' "91.193.177.193",
        ' "31.181.90.168", "46.158.49.112", "31.181.181.18", "46.158.202.56"}



        If Request.RawUrl Like "*.zip" Then
            Page.Response.StatusCode = "403"
            Page.Response.StatusDescription = "403 Access Denied"

        End If


        If Request.RawUrl Like "*""*" Then

            Page.Response.StatusCode = "404"

        End If





        If Request.UserAgent Like "*zoominfobot*" Or
                            Request.UserAgent Like "*SeznamBot*" Or
                            Request.UserAgent Like "*MJ12bot*" Or
                            Request.UserAgent Like "*keys-so-bot*" Or
                            dns_ Like "*free.*" Or
                            dns_ Like "*ptr*" Or
                            dns_ Like "*free.*" Or
                            dns_ Like "*author=*" Or
                            dns_ Like "*your-server.*" Or
                            dns_ Like "*.ua" Or
                            dns_ Like "*.xyz" Or
                            dns_ Like "*twc1.net" Or
                            dns_ Like "*webmeup*" Or
                            Request.RawUrl = "*backup*" Or
                            Request.RawUrl Like "*author=*" Or
                            Request.RawUrl Like "*.zip*" Or
                            dns_ Like "*seo*" Or
                            dns_ Like "*.scw.*" Or
                            dns_ Like "*undefined*" Or
                            dns_ Like "*data.com.cn*" Or
                            dns_ Like "*example*" Or
                            dns_ Like "*timeweb.ru*" Or
                            dns_ Like "*fwdproxy*" Or
                            dns_ Like "*Semrush*" Or
                            dns_ Like "*amazon*" Or
                            Request.UserAgent Like "*python*" Or
                            Request.UserAgent Like "*Seopult*" Or
                            Request.UserAgent Like "*Go-http-client*" Or
                            Request.UserAgent Like "*Timpibot*" Or
                            dns_ Like "*bras*" Or
                            dns_ Like "*quintex*" Or
                            dns_ Like "*quintex*" Or
                            dns_ Like "*.text.ru*" Or
                            dns_ Like "*.geedo.*" Or
                            dns_ Like "*amazon*" Or
                            dns_ Like "*.africa" Or
                            dns_ Like "*.za" Or
                            dns_ Like "*.uzpak.uz*" Or
                            dns_ Like "*starlinkisp.net*" Or
                            dns_ Like "*smailru*" Or
                            dns_ Like "*hwclouds*" Or
                            dns_ Like "*http://*" Or
                            dns_ Like "*exit" Or
                            dns_ Like "*plesk*" Or
                            dns_ Like "*kidki" Or
                            dns_ Like "*ahrefs.net*" Or
                            dns_ Like "*crack*" Or
                            dns_ Like "*vpn*" Or
                            dns_ Like "*petal*" Or
                            dns_ Like "*lightspeed*" Or
                            dns_ Like "*svnet.ru*" Or
                            dns_ Like "*baidu.com*" Or
                            dns_ Like "*petalsearch.com*" Or
                            dns_ Like "*kabel-deutschland.de*" Or
                            dns_ Like "*.com.cn*" Or
                            dns_ Like "*colocrossing*" Or
                            dns_ Like "*standard.com*" Or
                            dns_ Like "*.geedo.com*" Or
                            dns_ Like "*wa.com*" Or
                            dns_ Like "*.cc" Or
                            dns_ Like "*.link" Or
                            dns_ Like "*coccoc*" Or
                            dns_ Like "*unknown.imidc.com*" Or
                            dns_ Like "*atomicnetworks*" Or
                            dns_ Like "*webmeup*" Or
                            dns_ Like "*quido.org*" Or
                            dns_ Like "*keys-so-bot*" Or
                            dns_ Like "*brandonkuschel.com*" Or
                            dns_ Like "*.hosted-by-vdsina.ru*" Or
                            dns_ Like "*hwclouds-dns.com*" Or
                            dns_ Like "*qwarta*" Or
                            dns_ Like "*dfri*" Or
                            dns_ Like "*in-addr.arpa*" Or
                            dns_ Like "*samtel*" Or
                            dns_ Like "*ahrefs*" Or
                            dns_ Like "*datapacket*" Or
                            dns_ Like "*PetalBot*" Or
                            dns_ Like "*http://ahrefs.com*" Or
                            Request.UserHostAddress() Like "74.7.*" Or
                            Request.UserHostAddress() Like "47.79.*" Or
                            Request.UserHostAddress() Like "57.141.*" Or
                              Request.UserHostAddress() Like "52.187.246.*" Or
                                dns_ Like "*bc.googleusercontent.*" Or
                            Request.UserAgent Like "*zoominfobot*" Or
                            (Request.UserHostAddress() Like "5.139*" And Request.RawUrl Like "*hotel_for_co*") Or
                            (Request.UserHostAddress() Like "85.174*" And Request.RawUrl Like "*hotel_for_co*") Or
                            (Request.UserHostAddress() Like "85.172*" And Request.RawUrl Like "*hotel_for_co*") Or
                            (Request.UserHostAddress() Like "46.159*" And Request.RawUrl Like "*hotel_for_co*") Or
                            (Request.UserHostAddress() Like "46.158*" And Request.RawUrl Like "*hotel_for_co*") Or
                            (Request.UserHostAddress() Like "31.181*" And Request.RawUrl Like "*hotel_for_co*") Or
                            Request.UserAgent Like "*keys-so-bot*" Or
                            Request.UserAgent Like "*facebook*" Or
                            Request.UserAgent Like "*CCBot*" Or
                            Request.UserAgent Like "*bytedance*" Or
                            dns_ Like "*free.*" Or
                            dns_ Like "*ptr*" Or
                            dns_ Like "*free.*" Or
                            dns_ Like "*author=*" Or
                            dns_ Like "*your-server.*" Or
                            dns_ Like "*.ua" Or
                            dns_ Like "*.br" Or
                            dns_ Like "*.vn" Or
                            dns_ Like "*.ar" Or
                            dns_ Like "*.co" Or
                            dns_ Like "*.py" Or
                            dns_ Like "*.cl" Or
                            dns_ Like "*.nicesrv.de" Or
                            dns_ Like "*.ec" Or
                            dns_ Like "*.xyz" Or
                            dns_ Like "*webmeup*" Or
                            Request.RawUrl = "*backup*" Or
                            Request.RawUrl Like "*author=*" Or
                            Request.RawUrl Like "*.zip*" Or
                            dns_ Like "*seo*" Or
                            dns_ Like "*.scw.*" Or
                            dns_ Like "*undefined*" Or
                            dns_ Like "*fix-addr*" Or
                            dns_ Like "*data.com.cn*" Or
                            dns_ Like "*example*" Or
                            dns_ Like "*timeweb.ru*" Or
                            dns_ Like "*fwdproxy*" Or
                            dns_ Like "*amazon*" Or
                            Request.UserAgent Like "*bytedance*" Or
                            Request.UserAgent Like "*Seopult*" Or
                            Request.UserAgent Like "*Go-http-client*" Or
                            Request.UserAgent Like "*Timpibot*" Or
                            dns_ Like "*bras*" Or
                            dns_ Like "*quintex*" Or
                            dns_ Like "*quintex*" Or
                            dns_ Like "*.text.ru*" Or
                            dns_ Like "*.geedo.*" Or
                            dns_ Like "*.obit.ru*" Or
                            dns_ Like "*smailru*" Or
                            dns_ Like "*hwclouds*" Or
                            dns_ Like "*co.uk" Or
                            dns_ Like "*http://*" Or
                            dns_ Like "*exit" Or
                            dns_ Like "*plesk*" Or
                            dns_ Like "*kidki" Or
                            dns_ Like "*crack*" Or
                            dns_ Like "*.obit." Or
                            dns_ Like "*.eu" Or
                            dns_ Like "*.mx" Or
                            dns_ Like "*vpn*" Or
                            dns_ Like "*petal*" Or
                            dns_ Like "*lightspeed*" Or
                            dns_ Like "*svnet.ru*" Or
                            dns_ Like "*colocrossing*" Or
                            dns_ Like "*standard.com*" Or
                            dns_ Like "*.geedo.com*" Or
                            dns_ Like "*wa.com*" Or
                            dns_ Like "*.cc" Or
                            dns_ Like "*.link" Or
                            dns_ Like "*.obit." Or
                            dns_ Like "*coccoc*" Or
                            dns_ Like "*unknown.imidc.com*" Or
                            dns_ Like "*atomicnetworks*" Or
                            dns_ Like "*webmeup*" Or
                            dns_ Like "*quido.org*" Or
                            dns_ Like "*brandonkuschel.com*" Or
                            dns_ Like "*.hosted-by-vdsina.ru*" Or
                            dns_ Like "*hwclouds-dns.com*" Or
                            dns_ Like "*qwarta*" Or
                            dns_ Like "*dfri*" Or
                            dns_ Like "*in-addr.arpa*" Or
                            dns_ Like "*samtel*" Or
                            dns_ Like "*datapacket*" Or
                            Request.QueryString("Thenmax_price") Like "*[A-z|\/]*" Then


            Page.Response.StatusCode = "403"
            Page.Response.StatusDescription = "403 Access Denied"


        Else







            Dim mypage As String

            If IsNumeric(myreturnQueryPage(Request.QueryString("page")).Replace(".", ",").Replace("?", "")) Then

                mypage = myreturnQueryPage(Request.QueryString("page")).Replace(".", ",").Replace("?", "")

            Else

                mypage = "1"

            End If



            Dim count_ As String
            Dim connetionString As String
            Dim connection As SqlConnection
            Dim adapter As SqlDataAdapter
            Dim command As New SqlCommand
            Dim param As SqlParameter
            Dim enc As Encoding = New UTF8Encoding(True, True)
            Dim mylanguage As String
            Dim ds As New DataSet




            ' Та же строка подключения (web.config, <connectionStrings>), что и в остальном
            ' проекте (см. HotelsDb.ConnectionStringName в App_Code/HotelsCommon.vb) — раньше
            ' здесь читалась строка "constr", которой нет в актуальном web.config (там
            ' зашифрованная секция connectionStrings с именем "SqlServer").
            Dim constr As String = ConfigurationManager.ConnectionStrings(HotelsDb.ConnectionStringName).ConnectionString
            connection = New SqlConnection(constr)

            connection.Open()
            command.Connection = connection
            command.CommandType = CommandType.StoredProcedure

            '    command.CommandText = "check_country"
            '   command.Parameters.Add("@device_info", SqlDbType.NVarChar).Value = returnQuery(Request.UserHostAddress() + "|" + dns_ + "#$" + referer_ + "$" + Request.RawUrl + "|" + Request.Headers("User-Agent")) + "|" + "subdomen:" + subdomen
            ''  command.Parameters.Add("@subdomen", SqlDbType.NVarChar).Value = subdomen
            adapter = New SqlDataAdapter(command)
            '  adapter.Fill(ds)


            ' If ds.Tables(0).Rows(0).Item(0) = "false" Then

            '    Page.Response.StatusCode = "403"
            '    Page.Response.StatusDescription = "403 Access Denied"

            '    End If


            'If ds.Tables(0).Rows(0).Item(0) = "ok" Or Request.UserHostAddress() = "52.22.66.203" Then



            If Context.Cache("mycache" + Request.RawUrl) Is Nothing Then



                    ds.Clear()
                    command.Parameters.Clear()


                    command.CommandText = "csstest_2"

                    command.Parameters.Add("@device_info", SqlDbType.NVarChar).Value = returnQuery(Request.UserHostAddress() + "|" + dns_ + "#$" + referer_ + "$" + Request.RawUrl + "|" + Request.Headers("User-Agent"))

                    command.Parameters.Add("@page", SqlDbType.Int).Value = Convert.ToInt32(myUP(mypage))
                    command.Parameters.Add("@city2", SqlDbType.NVarChar).Value = returnQuery(Request.QueryString("city2"))
                    command.Parameters.Add("@city_id", SqlDbType.Int).Value = returnQuery(Request.QueryString("city_id"))
                    command.Parameters.Add("@geo", SqlDbType.NVarChar).Value = returnQuery(Request.QueryString("geo"))
                    command.Parameters.Add("@id", SqlDbType.BigInt).Value = returnQuery(Request.QueryString("id"))
                    command.Parameters.Add("@frend_url", SqlDbType.NVarChar).Value = returnQuery(Request.QueryString("frend_url"))
                    command.Parameters.Add("@RAW_URL", SqlDbType.VarChar).Value = Request.RawUrl
                    command.Parameters.Add("@min_price", SqlDbType.Int).Value = returnQuery(Request.QueryString("min_price"))
                    command.Parameters.Add("@max_price", SqlDbType.Int).Value = returnQuery(Request.QueryString("max_price"))
                    command.Parameters.Add("@type_hotel", SqlDbType.VarChar).Value = returnQuery(Request.QueryString("type_hotel"))
                    command.Parameters.Add("@sort", SqlDbType.VarChar).Value = returnQuery(Request.QueryString("sort"))
                    command.Parameters.Add("@subdomen", SqlDbType.VarChar).Value = subdomen
                    command.Parameters.Add("@stars", SqlDbType.Int).Value = returnQuery(Request.QueryString("stars"))
                    command.Parameters.Add("@meal_type", SqlDbType.VarChar).Value = returnQuery(Request.QueryString("meal_type"))
                    command.Parameters.Add("@amenities", SqlDbType.VarChar).Value = returnQuery(Request.QueryString("amenities"))
                    command.Parameters.Add("@checkin", SqlDbType.VarChar).Value = returnQuery(Request.QueryString("checkinDate"))
                    command.Parameters.Add("@checkout", SqlDbType.VarChar).Value = returnQuery(Request.QueryString("checkoutDate"))
                    command.Parameters.Add("@adults", SqlDbType.VarChar).Value = returnQuery(Request.QueryString("adults"))
                    command.Parameters.Add("@childrenages", SqlDbType.VarChar).Value = returnQuery(Request.QueryString("childrenAges"))
                    command.Parameters.Add("@uid", SqlDbType.VarChar).Value = returnQuery(Request.QueryString("uid"))
                    command.Parameters.Add("@host", SqlDbType.VarChar).Value = Request.UserHostAddress()
                    'command.Parameters.Add("@checkinDate", SqlDbType.VarChar).Value = returnDate(Request.QueryString("checkinDate"))
                    'command.Parameters.Add("@checkoutDate", SqlDbType.VarChar).Value = returnQuery(Request.QueryString("checkoutDate"))
                    'command.Parameters.Add("@adults", SqlDbType.VarChar).Value = returnQuery(Request.QueryString("adults"))
                    'command.Parameters.Add("@childrenAges", SqlDbType.VarChar).Value = returnQuery(Request.QueryString("childrenAges"))
                    'command.Parameters.Add("@place", SqlDbType.VarChar).Value = returnQuery(Request.QueryString("place"))
                    'command.Parameters.Add("@yaid", SqlDbType.VarChar).Value = returnQuery(yaid)
                    'command.Parameters.Add("@country_id", SqlDbType.Int).Value = returnQuery(Request.QueryString("country_id"))
                    'command.Parameters.Add("@country2", SqlDbType.NVarChar).Value = returnQuery(Request.QueryString("country2"))
                    'command.Parameters.Add("@railway_id", SqlDbType.Int).Value = returnQuery(Request.QueryString("railway_id"))
                    command.Parameters.Add("@count_", SqlDbType.Int)
                command.Parameters("@count_").Direction = ParameterDirection.Output

                command.Parameters.Add("@redirekt", SqlDbType.NVarChar, 800)
                command.Parameters("@redirekt").Direction = ParameterDirection.Output

                adapter = New SqlDataAdapter(command)

                    adapter.Fill(ds)


                count_ = command.Parameters("@count_").Value.ToString()


                Dim redirekt As Object = command.Parameters("@redirekt").Value

                If Not Convert.IsDBNull(redirekt) AndAlso Not String.IsNullOrEmpty(redirekt.ToString()) Then
                    ' Используем RedirectPermanent для корректного возврата статуса 301
                    ' Передаем переменную redirekt.ToString(), а не строку в кавычках
                    Response.RedirectPermanent(redirekt.ToString(), True)
                End If


                writeds(ds, count_)

                    Context.Cache.Add("mycache" + Request.RawUrl, ds, Nothing, Cache.NoAbsoluteExpiration, TimeSpan.FromSeconds(1), CacheItemPriority.Default, Nothing)


                    connection.Close()
                    connection.Dispose()


                Else

                    ds = CType(Context.Cache("mycache" + Request.RawUrl), DataSet)

                    writeds(ds, count_)

                End If

            '   Else


            '    Page.Response.StatusCode = "403"
            '   Page.Response.StatusDescription = "403 Access Denied"

            '   End If





        End If





    End Sub


    Public Function writeds(ByVal ds As DataSet, count_ As String)
        Page.Header.DataBind()

        ' Content-Security-Policy/Permissions-Policy теперь одним общим заголовком в web.config
        ' (httpProtocol/customHeaders) — на весь сайт, не только на эту страницу. Раньше добавлялись
        ' здесь же, per-request, с nonce (ds.Tables(0).Rows(0).Item(6)) — если добавлять и тут, и в
        ' web.config, браузер получил бы ДВА CSP-заголовка сразу и требовал бы соответствия ОБЕИМ
        ' политикам одновременно (пересечение, не замена) — ничего не выигрывая и рискуя лишний раз
        ' что-то заблокировать.


        If ds.Tables(0).Rows(0).Item(10) = 82 And GetSubdomain(Request.Url.ToString) = "www" Then
            Page.Response.AddHeader("Content-Language", "ru")
        Else
            If GetSubdomain(Request.Url.ToString) = "kz" Then
                Page.Response.AddHeader("Accept-Language", "kk-KZ,ru;q=0.9,ru-RU,ru;q=0.5")
                Page.Response.AddHeader("Content-Language", "kk")
            End If
        End If

        'If ds.Tables(0).Rows(0).Item(6) Like "*noindex*" Then
        '	Page.Response.AddHeader("X-Robots-Tag", "noindex")
        'End If


        Dim maket = String.Empty
        Dim city = String.Empty

        Dim stars = String.Empty
        Dim NumberOfTimes As Int32 = 2
        Dim row_index As Integer = 0
        Dim pre_snipet = String.Empty
        Dim faq_hotels = String.Empty
        Dim presnipet_row As Int32 = 2
        Dim images = String.Empty
        Dim separator = String.Empty

        Dim dist_ As String = "дистанция"


        If ds.Tables(0).Rows(0).Item(0) = "404" Then

            Page.Response.StatusCode = "404"

        End If

        If ds.Tables(0).Rows(0).Item(0) <> "404" Then


            If ds.Tables(1).Rows.Count() = 0 Then

                cards.Controls.Add(New LiteralControl("<p></p>"))



            End If

            'If ds.Tables(4).Rows.Count() <> 0 Then

            '    For Each Row As DataRow In ds.Tables(2).Rows

            '        city += "<a href='/" + Row(1) + "/" + Row(2).ToString() + "' class='link-item'><i class='che-right'></i>" + Row(0) + "</a>"
            '    Next

            '    cities.Controls.Add(New LiteralControl(city))

            'End If

            If ds.Tables(0).Rows.Count() <> 0 Then

                Page.Title = ds.Tables(0).Rows(0).Item(0)

            End If

            '############### 
            ' If ds.Tables(1).Rows.Count() < 3 Then

            date_form.Controls.Add(New LiteralControl(ds.Tables(0).Rows(0).Item(9)))


            ' End If

            '################################

            '        If Request.QueryString("city_id") = "3" Then
            '            glide.Controls.Add(New LiteralControl(
            '"<link rel='dns-prefetch' href='https://cdn.jsdelivr.net'>" +
            '"<link rel='preconnect' href='https://cdn.jsdelivr.net'>" +
            '"<link   rel='stylesheet' href='https://cdn.jsdelivr.net/npm/@glidejs/glide@latest/dist/css/glide.core.min.css'>" +
            '"<link   rel='stylesheet' href='https://cdn.jsdelivr.net/npm/@glidejs/glide@latest/dist/css/glide.theme.min.css'>"
            '))

            '        End If

            Dim iii As String = " и "

            If ds.Tables(0).Rows(0).Item(0) <> "404" And ds.Tables(1).Rows.Count() <> 0 Then



                If ds.Tables(1).Rows.Count > 0 Then

                    If ds.Tables(1).Rows(0).Item(0) <> "map" And ds.Tables(1).Rows(0).Item(0) <> "catalog" Then




                        For Each Row As DataRow In ds.Tables(1).Rows


                            If Row(12) > 0 Then
                                For i As Int32 = 1 To Row(12)
                                    stars += "<i class='star'></i>"
                                Next i

                            End If

                            If Row(12) = 0 Then
                                stars = "<i Class='best'></i>"
                            End If

                            row_index += 1

                            If row_index = 1 Then
                                separator = ""
                            Else
                                separator = ", "
                            End If






                            '   If (Request.QueryString("city_id") = "2" Or Request.QueryString("city_id") = "1") And row_index < 4 Then

                            If row_index <= 4 Then



                                pre_snipet += "<span itemprop=""itemListElement"" itemscope itemtype=""https://schema.org/ListItem"" class=""hotel-item  pre_snipet_links"" style=""display:flex;gap:4px;cursor:pointer;""   data-href=""" + Row(6).ToString + """>" +
                                    "<span   class=""hotel-icon"">" + stars + "</span>" +
                                 "<span class=""hotel-info"" itemprop=""item"" itemscope itemtype=""https://schema.org/Hotel"">" +
                                "<meta itemprop=""image"" content=""" + Row(1).ToString + """>" +
                                "<meta itemprop=""priceRange"" content=""" + Row(2).ToString + """>" +
                                Row(20).ToString +
                                "<span itemprop=""name"" class=""hotel-name"">" + Row(0).ToString + "</span>" +
                                "<span class=""hotel-distance gray"">~ " +
                                "<span itemprop=""amenityFeature"" itemscope itemtype=""https://schema.org/LocationFeatureSpecification"">" +
                                "<meta itemprop=""name"" content=""" + Row(21) + " " + Row(0).ToString + """>" +
                                "<span itemprop=""value"">" + Row(9).ToString + "</span></span></span></span>" +
                                "<span class=""hotel-price"">" + Row(2).ToString + " " + Row(15).ToString + "</span>" +
                                 "<meta itemprop=""position"" content=""" + row_index.ToString + """>" +
                                               "</span>"






                                faq_hotels += separator + Row(3).ToString + " " + Row(0).ToString

                                End If


                            'pre_snipet += "<a itemprop =""itemListElement"" itemscope itemtype=""https://schema.org/ListItem"" Class=""hotel-item"" target=""_blank"" rel=""noindex,nofollow"" href=""" + Row(6).ToString + """>" +
                            '  "<span class=""hotel-icon"">" + stars + "</span>" +
                            '"<span class=""hotel-info"" itemprop=""item"" itemscope itemtype=""https://schema.org/Hotel"">" +
                            '"<meta itemprop=""image"" content=""" + Row(1).ToString + """>" +
                            '"<meta itemprop=""priceRange"" content=""" + Row(21) + """>" +
                            '"<span itemprop=""geo"" itemscope itemtype=""https://schema.org/GeoCoordinates"">" +
                            '"<meta itemprop=""latitude"" content=""51.6974"">" +
                            '"<meta itemprop=""longitude"" content=""36.106"">" +
                            '"</span>" +
                            'Row(20).ToString +
                            '"<span class=""hotel-name"" itemprop=""name"">" + Row(0).ToString + "</span>" +
                            '"<span class=""hotel-distance gray"">" +
                            '"~ <span itemprop=""amenityFeature"" itemscope itemtype=""https://schema.org/LocationFeatureSpecification"">" +
                            '"<meta itemprop =""name"" content=""Дистанция до Спортивно-оздоровительный центр имени в. Терешковой"">" +
                            '"<span itemprop =""value"" > Адрес    Курск, улица Парк Солянка, 16</span>" +
                            '"</span>" +
                            '"</span>" +
                            '"</span>" +
                            '"<span class=""hotel-price"">" + Row(21) + " " + Row(0).ToString + "</span" +
                            '"<meta itemprop =""position"" content=""" + row_index.ToString + """>" +
                            '"</a>"


                            '"<button Class='glider-prev b-prev-" + row_index.ToString() + "'>«</button>" + "<button class='glider-next b-next-" + row_index.ToString() + "'>»</button>" +



                            If Request.QueryString("city_id") = "-2" Then



                                '                                maket += "<a class='sr-card hotel-card' target='_blank' rel='noindex,nofollow' href=" + Row(6).ToString + ">" +
                                '"<div class='myimg2 blazy' style='background-image: url(&quot;" + Row(1).ToString + "&quot;);'></div>" +
                                '"<div class='hotel-block-main'>" +
                                '"<div class='hotel-info'><div class='hotel-details'>" +
                                '"<div class='title' style=' display: flex;gap:2px;'>" + Row(0).ToString + " " + stars + "</div>" +
                                '"<p class='channel-name'><span class='badge badge-" + Row(10).ToString + "'>" + Row(3).ToString + "</span> <span class='blue'>" + Row(5).ToString + "</span></p>" +
                                '"<p class='views way badge-way'><i class='dist'></i><strong>" + Row(9).ToString + "</strong> " + Row(4).ToString + "</p>" +
                                '"<div class='price-info'><span class='price_deal'>" + Row(2).ToString + " " + Row(15).ToString + "</span>" +
                                'Row(17).ToString +
                                '"<span class='small'>" + Row(8).ToString + "</span></div>" +
                                '"</div>" +
                                '"</div>" +
                                '"</div>" +
                                '"</a>"

                                '"<div class=""glide__bullets"" data-glide-el=""controls[nav]"">" +
                                '               "<button Class=""glide__bullet"" data-glide-dir=""=0"" ></button>" +
                                '               "<button Class=""glide__bullet"" data-glide-dir=""=1""></button>" +
                                '               "<button class=""glide__bullet"" data-glide-dir=""=2""></button>" +
                                '           "</div>" +

                                maket += "<a rel='noindex,nofollow' href='" + Row(6).ToString + "' class='hotel-card url-" + row_index.ToString() + "'>" +
            "<div class='  thumbnail-container' style=""height:200px"">" +
            "<div class=' glider-contain'>" +
            "<div class=""glider blazy_glide glide-" + row_index.ToString() + """ data-src=""/blank.gif"" data-index=""" + row_index.ToString() + """ >" +
            Row(14).ToString +
            "</div>" +
            "<div role=""tablist"" class=""dots dots-" + row_index.ToString() + """></div>" +
            "<button class='glider-prev gl-prev-" + row_index.ToString() + "'>&laquo;</button>" +
            "<button Class='glider-next gl-next-" + row_index.ToString() + "'>&raquo;</button>" +
            "</div>" +
            "</div>" +
            "<div Class='hotel-info'><div class='hotel-details'>" +
            "<div class='price-info'><span class='price_deal'>" + Row(2).ToString + " " + Row(15).ToString + "</span>" +
            Row(17).ToString +
            "<span class='small'>" +
            Row(8).ToString +
            "</span></div>" +
            "<span class=""title"" style=""display:flex;gap:2px;""><span class=""shrink"">" + Row(0).ToString + "</span></span>" +
            "<p style=""display:flex;gap:2px;""><span class='badge badge-" + Row(10).ToString + "'>" + Row(3).ToString + "</span>" + stars + "</p>" +
            "<p class='channel-name'>" + Row(20) + "</p>" +
            "<p class=""channel-name blue "">" + Row(5).ToString.ToString + "</p>" +
            "<p class='views small'>" + Row(7).ToString + "</p>" +
            "<p class='views'><span  class='badge-way'>" + Row(9).ToString + "</span></p>" +
            "</div></div></a>"




                                'maket += "<a   rel='noindex,nofollow' href='" + Row(6).ToString + "' class='hotel-card url-" + row_index.ToString() + "'>" +
                                '"<div class='thumbnail-container'>" +
                                '"<div class=' glide glide-hotel-" + row_index.ToString() + " ' >" +
                                '"<div class='glide__track' data-glide-el='track' >" +
                                '"<ul class='glide__slides '>" +
                                'Row(14).ToString +
                                '"</ul>" +
                                '"</div>" +
                                '"<div class='glide__arrows dark-mode mobile-none' data-glide-el='controls'>" +
                                '"<button   Class='glide__arrow glide__arrow--left che-left b-" + row_index.ToString() + " ' data-glide-dir='<' ></button>" +
                                '"<button   Class='glide__arrow glide__arrow--right che-right  ' data-glide-dir='>'></button>" +
                                '"</div>" +
                                '"<div Class='glide__bullets' data-glide-el='controls[nav]'>" +
                                '"<button Class='glide__bullet' data-glide-dir='=0'></button>" +
                                '"<button Class='glide__bullet' data-glide-dir='=1'></button>" +
                                '"<button Class='glide__bullet' data-glide-dir='=2'></button>" +
                                '"</div>" +
                                '"</div>" +
                                ' "</div>" +
                                '"<div class='hotel-info'><div class='hotel-details'>" +
                                '"<div class='price-info'><span class='price_deal'>" + Row(2).ToString + " " + Row(15).ToString + "</span>" +
                                'Row(17).ToString +
                                '"<span class='small'>" +
                                'Row(8).ToString +
                                '"</span></div>" +
                                '"<h2 class='title' style=' display: flex;gap:2px;'>" + Row(0).ToString + " " + stars + "</h2>" +
                                '"<p class='channel-name'><span class='badge badge-" + Row(10).ToString + "'>" + Row(3).ToString + "</span> <span class='blue'>" + Row(5).ToString + "</span></p>" +
                                '"<p class='views small'>" + Row(7).ToString + Row(13).ToString + "</p>" +
                                '"<p class='views way'><i class='dist '></i><strong>" + Row(9).ToString + "</strong><span class='badge-way'>" + Row(4).ToString + "</span>" + "</p>" +
                                '" " +
                                '"</div></div>" +
                                '"</a>"
                                '<span class=""badge badge-" + Row(10).ToString + """>" + Row(3).ToString + "</span>
                                '"<p class=""views green mobile-none"">" + Row(7).ToString + "</p>" +
                                ' "<p class=""channel-name"" style=""display:flex;gap:2px;"">" + stars + "</p>" +
                            Else

                                maket += "<a rel=""noindex,nofollow"" href=""" + Row(6).ToString() + """ class=""h-card"">" +
"<div class=""myimg blazy thumbnail"" data-src=""" + Row(1).ToString() + """></div>" +
"<div class=""h-info""><div class=""h-details"">" +
"<div class=""price-info""><span class=""price_deal"">" + Row(2).ToString() + " " + Row(15).ToString() + "</span>" +
"<span class=""small"">" + Row(8).ToString() + "</span></div>" +
"<span class=""title""><span class=""shrink"">" + Row(0).ToString() + "</span></span>" +
"<p><span class=""badge badge-" + Row(10).ToString() + """>" + Row(3).ToString() + "</span>" + stars + "</p>" +
"<p class=""channel-name blue ""><span class=""shrink "">" + Row(5).ToString() + "</span></p>" +
"<p class=""views small"">" + Row(7).ToString() + "</p>" +
"<p class=""views""><span class=""badge-way"">" + Row(9).ToString() + "</span></p>" +
"</div></div></a>"


                            End If


                            stars = String.Empty

                        Next

                        'If ds.Tables(0).Rows(0).Item(14) <> "" And returnQuery(Request.QueryString("checkinDate")) = "-1" Then
                        '    pre_snipet_div.Controls.Add(New LiteralControl(ds.Tables(0).Rows(0).Item(14).ToString().Replace("[hotels]", pre_snipet)))
                        '    '  faq.Controls.Add(New LiteralControl(ds.Tables(0).Rows(0).Item(20).ToString().Replace("[hotels]", faq_hotels)))

                        'End If


                        cards.Controls.Add(New LiteralControl(ds.Tables(0).Rows(0).Item(15) +
                               "<div class=""hotels_output h-list"">" +
                                 maket + "</div>"))


                        pagination.Controls.Add(New LiteralControl("<div id='pagination'  class='pagination' data-count='" + ds.Tables(1).Rows(0).Item(11) + "'></div>"))


                            '    If Request.QueryString("city_id") Or Request.QueryString("city_id") = "1" Then
                            map_button_static.Controls.Add(New LiteralControl(ds.Tables(0).Rows(0).Item(18)))
                            '     End If




                        End If




                        '----------------------------------------






                        'If ds.Tables(1).Rows(0).Item(0) = "map" Then

                        '    maps.Controls.Add(New LiteralControl(""))

                        'End If

                    End If

                '-------------






                '----------------------


            End If


            If ds.Tables(1).Rows.Count() = 0 Then

                cards.Controls.Add(New LiteralControl(ds.Tables(0).Rows(0).Item(19)))


            End If




            'Dim noindex_message As New HtmlMeta()
            'noindex_message.Name = "robots"
            'noindex_message.Content = "noindex,nofollow"

            'If ds.Tables(1).Rows.Count = 0 Then

            '    Page.Header.Controls.Add(noindex_message)

            'End If



            'noindex.Controls.Add(New LiteralControl(ds.Tables(0).Rows(0).Item(6)))
            h1.Controls.Add(New LiteralControl(ds.Tables(0).Rows(0).Item(1)))

            input_form.Controls.Add(New LiteralControl("<input id=""input"" type=""search""   placeholder=""" + ds.Tables(0).Rows(0).Item(17) + """ autocomplete=""off"" class=""search-input search-data"" required />"))

            snipet.Controls.Add(New LiteralControl(ds.Tables(0).Rows(0).Item(3)))

            '---------------------
            Dim description As New HtmlMeta()
            description.Name = "description"
            description.Content = ds.Tables(0).Rows(0).Item(2)
            Page.Header.Controls.Add(description)

            '-------------------------


            navig.Controls.Add(New LiteralControl(ds.Tables(0).Rows(0).Item(4)))
            script.Controls.Add(New LiteralControl(ds.Tables(0).Rows(0).Item(5)))






            Dim top_menu_div = String.Empty

            '---------------------------------------

            '      If ds.Tables(4).Rows.Count() <> 0 And Not Request.RawUrl.Contains("map") Then
            '          For Each Row As DataRow In ds.Tables(4).Rows

            '           top_menu_div += "<a href='?type_hotel=" + Row(0) + "' >" + Row(0) + "</a>"
            '       Next


            '    top_menu.Controls.Add(New LiteralControl("<li><div class='bselect_container'><button class='bselect' id='filter_select'>Фильтры<i class='chevron-bottom' id='arrow'></i></button><div class='dropdown' id='dropdown_filter'>" + top_menu_div + "</div></div></li>"))

            '  End If

            '-----------------------------------


            ' date_form.Controls.Add(New LiteralControl(ds.Tables(0).Rows(0).Item(9)))


            ' top_menu.Controls.Add(New LiteralControl(ds.Tables(0).Rows(0).Item(7)))

            Dim canonical As HtmlLink = New HtmlLink()

            Dim og_url As New HtmlMeta()




            If Not (ds.Tables(0).Rows(0).Item(8).Equals(DBNull.Value)) And Not ds.Tables(0).Rows(0).Item(8).Equals("") Then
                canonical.Attributes.Add("rel", "canonical")
                ' og_url.Attributes.Add("property", "og:url")

                '   If ds.Tables(0).Rows(0).Item(10) = 82 Or GetSubdomain(Request.Url.ToString) <> "www" Then
                canonical.Href = ds.Tables(0).Rows(0).Item(8).ToString()
                ' og_url.Content = ds.Tables(0).Rows(0).Item(8).ToString().Replace("www", GetSubdomain(Request.Url.ToString))
                'Else
                '    canonical.Href = ds.Tables(0).Rows(0).Item(8).ToString()
                '    og_url.Content = ds.Tables(0).Rows(0).Item(8).ToString()
                'End If

                'If Request.RawUrl.ToString().Contains("?") Then
                '    canonical.Href = "https://" + GetSubdomain(Request.Url.ToString) + ".hotel24.ru" + Request.RawUrl
                'End If


                Page.Header.Controls.Add(canonical)
                ' Page.Header.Controls.Add(og_url)


            End If




            '    Dim og_title As New HtmlMeta()
            'og_title.Attributes.Add("property", "og:title")
            'og_title.Content = ds.Tables(0).Rows(0).Item(0)
            'Page.Header.Controls.Add(og_title)

            Dim noindex As New HtmlMeta()
            If Not (ds.Tables(0).Rows(0).Item(11).Equals(DBNull.Value)) And Not ds.Tables(0).Rows(0).Item(11).Equals("") Then
                noindex.Attributes.Add("name", "yandex")
                noindex.Content = ds.Tables(0).Rows(0).Item(11)
                Page.Header.Controls.Add(noindex)
            End If


            'Dim og_description As New HtmlMeta()
            'og_description.Attributes.Add("property", "og:description")
            'og_description.Content = ds.Tables(0).Rows(0).Item(0)
            'Page.Header.Controls.Add(og_description)



            Dim uri As New Uri("https://ttt.ru" + Request.RawUrl.ToString())

            Dim urlWithoutQueryString As String = uri.GetLeftPart(UriPartial.Path)




            Dim alternate As HtmlLink = New HtmlLink()
            Dim xdefault As HtmlLink = New HtmlLink()
            Dim alternate_self As HtmlLink = New HtmlLink()

            Dim alternate_ru As HtmlLink = New HtmlLink()

            'If Not Request.RawUrl.ToString().Contains("-map") And ds.Tables(0).Rows(0).Item(10) = 82 And GetSubdomain(Request.Url.ToString) = "www" Then 'And Not (ds.Tables(0).Rows(0).Item(8).Equals(DBNull.Value)) And Not ds.Tables(0).Rows(0).Item(8).Equals("") 
            '    alternate.Attributes.Add("rel", "alternate")
            '    alternate.Attributes.Add("hreflang", "kk")
            '    alternate.Href = "https://kz.hotel24.ru" + urlWithoutQueryString.Replace("https://ttt.ru", "")
            '    Page.Header.Controls.Add(alternate)

            '    alternate_self.Attributes.Add("rel", "alternate")
            '    alternate_self.Attributes.Add("hreflang", "ru")
            '    alternate_self.Href = "https://www.hotel24.ru" + urlWithoutQueryString.Replace("https://ttt.ru", "")
            '    Page.Header.Controls.Add(alternate_self)



            'End If





            'If GetSubdomain(Request.Url.ToString) = "kz" Then

            '    alternate.Attributes.Add("rel", "alternate")
            '    alternate.Attributes.Add("hreflang", "ru")
            '    alternate.Href = "https://www.hotel24.ru" + urlWithoutQueryString.Replace("https://ttt.ru", "")
            '    Page.Header.Controls.Add(alternate)

            '    alternate_self.Attributes.Add("rel", "alternate")
            '    alternate_self.Attributes.Add("hreflang", "kk")
            '    alternate_self.Href = "https://kz.hotel24.ru" + urlWithoutQueryString.Replace("https://ttt.ru", "")
            '    Page.Header.Controls.Add(alternate_self)




            'End If


            If GetSubdomain(Request.Url.ToString) = "www" Then
                mypage.Attributes.Add("lang", "ru")

            End If

            If GetSubdomain(Request.Url.ToString) = "kz" Then
                mypage.Attributes.Add("lang", "kk")

            End If









            ' Сайт всегда www.hotel24.ru — раньше ссылка строилась через
            ' GetSubdomain(...), которая при "" ломала её ("https://.hotel24.ru").
            logo_link.Attributes.Add("href", "https://www.hotel24.ru")


            Dim price_link = String.Empty
                Dim price As Integer = 0
                Dim price_html = String.Empty

                Dim price_step As Integer = 0





            Dim place_filters_content = String.Empty


            '---------------------------------


            '  If ds.Tables(6).Rows.Count() > 0 Then

            '   For Each Row As DataRow In ds.Tables(6).Rows

            'place_filters_content += Row.Item(0)

            '    Next


            '   place_filters.Controls.Add(New LiteralControl("<ul class='tab-menu place-filters'>" + place_filters_content + "</ul>"))

            '    End If


            If ds.Tables(7).Rows.Count() > 0 Then


                    left_sort_menu.Controls.Add(New LiteralControl(ds.Tables(7).Rows(0).Item(0)))

                End If



            '&&&&&&&&&&&&&&&&

            If Not (ds.Tables(0).Rows(0).Item(12).Equals(DBNull.Value)) And Not ds.Tables(0).Rows(0).Item(12).Equals("") Then

                links_footer.Controls.Add(New LiteralControl(ds.Tables(0).Rows(0).Item(12)))

            End If



            '-------------------------------



            '  If String.IsNullOrEmpty(ds.Tables(5).Rows.Count()) = False Then
            '     If ds.Tables(5).Rows.Count() > 0 Then

            '       price_select.Controls.Add(New LiteralControl(ds.Tables(5).Rows(0).Item(0)))

            '     End If

            '   End If


            '------------------------------
            'Else
            '    price_select.Controls.Add(New LiteralControl("<div class='price_container'><button class='price_select' id='price_select'>Цена" + price_html + "<i class='chevron-bottom' id='arrow'></i></button><div class='dropdown' id='dropdown'>" + price_link + "</div></div>"))


            'End If

            '   If Request.QueryString("city_id") = "2" Then

            'promo.Controls.Add(New LiteralControl("<noindex>" +
            '                       "<h2 class='h2-promo'>Используйте актуальные промокоды при бронировании любых гостиниц через <a rel='noindex, nofollow' href='https://travel.yandex.ru/?affiliate_clid=2767478&affiliate_vid=promo_search&service=hotelsSearchForm&utm_source=distribution&utm_medium=cpa&utm_content=widget_hotels_search'>Travel.Yandex.ru</a>:</h2>" +
            '              "<blockquote>" +
            '                "<p>Мы подготовили для вас новый промокод  <strong>DI-MORE5000</strong> - даёт скидку 5000 ₽ при бронировании от 60 000 ₽. Действует до 30.09. Баллы Плюса не начисляются.</p>" +
            '                    "</blockquote>" +
            '                  "</noindex>"))
            '"<h2>Яндекс Путешествия: <a target='_blank' rel='noindex,nofollow' href='https://travel.yandex.ru/--/F9BB9Wej7QuKou?erid=5jtCeReNx12oajvGYNd4eXS'>Гостиницы</a> | <a target='_blank' rel='noindex,nofollow' href='https://travel.yandex.ru/--/6EjCrKmN7Qub93?erid=5jtCeReNx12oajvGYNd4eXS'>Авиа</a> | <a target='_blank' rel='noindex,nofollow' href='https://travel.yandex.ru/--/22B6BQl37Qud6K?erid=5jtCeReNx12oajvGYNd4eXS'>Ж/д</a></h2>" +

            If Request.RawUrl Like "*/map" Or Request.RawUrl Like "*-map" Or ds.Tables(0).Rows(0).Item(10) <> 162 Then

                    promo.Controls.Add(New LiteralControl(""))

                Else
                    promo.Controls.Add(New LiteralControl(""))
                    '                                  "<blockquote noindex class=""mobile-none"">" +
                    '           "<p><span class=""red"">БАРХАТНЫЙ СЕЗОН</span>: Промокод <strong>BARHAT</strong> скидка до 20%, не более 2000 р., действует по 31.10.2025 включительно при бронировании отелей и иного жилья в направлениях:Турция, ОАЭ, Таиланд, Китай, Египет. <a href=""/search"">Искать отели</a></p>" +
                    '"<p>Мы подготовили для вас новый промокод  <strong>DI-MORE5000</strong> - даёт скидку 5000 ₽ при бронировании от 60000 ₽. Действует до 30.09. Баллы Плюса не начисляются <a rel='noindex, nofollow' href='https://travel.yandex.ru/--/vL8TH4k36yVK9f?erid=5jtCeReNx12oajvFYAECxW3'>Подробно..</a></p>" +
                    '"</blockquote>"

                End If


                '  End If






                ' End If

            End If






    End Function


    Function myreturnQueryPage(ByVal myrequest_string) As String
        If String.IsNullOrEmpty(myrequest_string) Then
            Return 1
        Else
            Return myrequest_string
        End If

    End Function

    Function returnQuery(ByVal request_string) As String
        If String.IsNullOrEmpty(request_string) Or request_string Like "undefined*" Then
            Return -1
        Else
            Return request_string
        End If
    End Function

    Function returnDate(ByVal request_string) As String
        If String.IsNullOrEmpty(request_string) Then
            Return "date_null"
        Else
            Return request_string
        End If
    End Function


    Public Function myUP(x As Double) As Long
        If x \ 1 > x Then x = x \ 1
        If x \ 1 < x Then x = x \ 1 + 1
        myUP = x
    End Function

    Public Shared Function encode(ByVal str As String) As String
        'supply True as the construction parameter to indicate
        'that you wanted the class to emit BOM (Byte Order Mark)
        'NOTE: this BOM value is the indicator of a UTF-8 string
        Dim utf8Encoding As New System.Text.UTF8Encoding(True)
        Dim encodedString() As Byte

        encodedString = utf8Encoding.GetBytes(str)

        Return utf8Encoding.GetString(encodedString)
    End Function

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
    Protected Overrides Sub Render(ByVal writer As System.Web.UI.HtmlTextWriter)

        Dim stringWriter As New System.IO.StringWriter()
        Dim htmlWriter As New HtmlTextWriter(stringWriter)
        MyBase.Render(htmlWriter)
        Dim html As String = stringWriter.ToString()
        Dim t1 As Integer = html.IndexOf("<title>")
        Dim t2 As Integer = html.IndexOf("</title>") + 8
        Dim newTitleTag As String = html.Substring(t1, t2 - t1)
        html = html.Replace(newTitleTag, String.Format("<title>{0}</title>", Me.Title))

        writer.Write(html)

    End Sub



End Class



