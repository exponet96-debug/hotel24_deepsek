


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
Imports System.Web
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

Partial Class csstest5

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
        subdomen = GetSubdomain(url_)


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
            ' зашифрованная секция connectionStrings с именем "SqlServer"), и страница
            ' падала с NullReferenceException прямо здесь. Та же правка, что и у csstest4.
            Dim constr As String = ConfigurationManager.ConnectionStrings(HotelsDb.ConnectionStringName).ConnectionString
            '  connetionString = "Data Source=PASCAL;Initial Catalog=z217499;User ID=hotel24;Password=Hannover2;TransparentNetworkIPResolution=False;Max Pool Size=50000;Pooling=True;"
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


                command.CommandText = "csstest_5"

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

        Page.Response.AddHeader("Content-Security-Policy", " script-src https://yastatic.net 'self'     https: 'unsafe-inline'  'nonce-" + S(ds.Tables(0).Rows(0).Item(6)) + "' 'strict-dynamic' https://log.api-maps.yandex.ru https://kz.hotel24.ru https://rabota.hotel24.ru https://abt.s3.yandex.net   https://yandexmetrica.com https://ymetrica1.com/watch/3/1  https://api-maps.yandex.ru https://suggest-maps.yandex.ru https://*.maps.yandex.net https://cdn.hotel24.ru https://yandex.ru https://*.googletagmanager.com   https://*.yandex.com  https://*.yandex.ru ")
        Page.Response.AddHeader("Content-Security-Policy", " img-src data:  https://mc.yandex.com https://yandex.ru https://cpa.ostrovok.ru https://www.googletagmanager.com https://log.api-maps.yandex.ru https://mc.yandex.ru   https://yastatic.net   https://*.maps.yandex.net  https://api-maps.yandex.ru https://cdn.worldota.net https://avatars.mds.yandex.net   'self' ")
        Page.Response.AddHeader("Content-Security-Policy", "object-src 'none'")
        Page.Response.AddHeader("Content-Security-Policy", "base-uri 'none'")
        Page.Response.AddHeader("Permissions-Policy", "browsing-topics=()")
        Page.Response.AddHeader("Content-Security-Policy", "frame-src blob:  https://mc.yandex.ru  https://aflt.travel.yandex.ru  ")

        Page.Response.AddHeader("Content-Security-Policy", "child-src blob:  https://mc.yandex.ru  https://aflt.travel.yandex.ru")
        Page.Response.AddHeader("Content-Security-Policy", "connect-src wss://mc.yandex.ru/solid.ws https://www.hotel24.ru/map_move.aspx https://mc.yandex.ru  https://mc.yandex.com 'self' https://log.api-maps.yandex.ru https://ymetrica1.com/watch/3/1     https://yastatic.net https://kz.hotel24.ru https://rabota.hotel24.ru https://uaas.yandex.ru https://cpa.ostrovok.ru   https://api-maps.yandex.ru https://yandexmetrica.com https://suggest-maps.yandex.ru https://*.maps.yandex.net *.yandex.ru   https://*.google-analytics.com https://*.analytics.google.com  ")


        If N(ds.Tables(0).Rows(0).Item(10)) = 82 And GetSubdomain(Request.Url.ToString) = "www" Then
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


        If S(ds.Tables(0).Rows(0).Item(0)) = "404" Then

            Page.Response.StatusCode = "404"

        End If

        If S(ds.Tables(0).Rows(0).Item(0)) <> "404" Then


            If ds.Tables(1).Rows.Count() = 0 Then

                cards.Controls.Add(New LiteralControl("<p></p>"))



            End If



            If ds.Tables(0).Rows.Count() <> 0 Then

                Page.Title = S(ds.Tables(0).Rows(0).Item(0))

            End If

            '############### 
            ' If ds.Tables(1).Rows.Count() < 3 Then

            date_form.Controls.Add(New LiteralControl(S(ds.Tables(0).Rows(0).Item(9))))


            ' End If

            '################################



            Dim iii As String = " и "

            If S(ds.Tables(0).Rows(0).Item(0)) <> "404" And ds.Tables(1).Rows.Count() <> 0 Then



                If ds.Tables(1).Rows.Count > 0 Then

                    If S(ds.Tables(1).Rows(0).Item(0)) <> "map" And S(ds.Tables(1).Rows(0).Item(0)) <> "catalog" Then




                        For Each Row As DataRow In ds.Tables(1).Rows
                            Dim imgSrc As String = If(Row(1).ToString() <> "", Row(1).ToString(), "/blank.gif")
                            Dim altText As String = HttpUtility.HtmlEncode(Row(0).ToString() + ", " + Row(5).ToString())

                            If N(Row(12)) > 0 Then
                                For i As Int32 = 1 To N(Row(12))
                                    stars += "<i class='star'></i>"
                                Next i

                            End If

                            If N(Row(12)) = 0 Then
                                stars = "<i Class='best'></i>"
                            End If

                            row_index += 1

                            If row_index = 1 Then
                                separator = ""
                            Else
                                separator = ", "
                            End If





                            maket += "<a rel=""noindex,nofollow"" href=""" + Row(6).ToString() + """ class=""h-card"">" +
"<img class=""thumbnail"" src=""" + imgSrc + """ alt=""" + Row(0).ToString() + ", " + Row(5).ToString() + """ loading=""lazy"" width=""400""   />" +
"<div class=""h-info""><div class=""h-details"">" +
"<div class=""price-info""><span class=""price_deal"">" + Row(2).ToString() + " " + Row(15).ToString() + "</span>" +
"<span class=""small"">" + Row(8).ToString() + "</span></div>" +
"<span class=""title""><span class=""shrink"">" + Row(0).ToString() + "</span>" +
    If(Row(16).ToString() <> "", "<span class=""rating"">" + Row(16).ToString() + "</span>", "") + "</span>" +
    "<p class=""views""><span class=""badge-way"">" + Row(9).ToString() + "</span></p>" +
"<p><span class=""badge badge-" + Row(10).ToString() + """>" + Row(3).ToString() + "</span>" + stars + "</p>" +
"<p class=""channel-name blue ""><span class=""shrink "">" + Row(5).ToString() + "</span></p>" +
"<p class=""views"">" + Row(7).ToString() + "</p>" +
"</div></div></a>"






                            stars = String.Empty

                        Next




                        cards.Controls.Add(New LiteralControl(S(ds.Tables(0).Rows(0).Item(15)) +
                               "<div class=""hotels_output h-list"">" +
                                 maket + "</div>"))


                        pagination.Controls.Add(New LiteralControl("<div id='pagination'  class='pagination' data-count='" + S(ds.Tables(1).Rows(0).Item(11)) + "'></div>"))


                        '    If Request.QueryString("city_id") Or Request.QueryString("city_id") = "1" Then
                        map_button_static.Controls.Add(New LiteralControl(S(ds.Tables(0).Rows(0).Item(18))))
                        '     End If




                    End If







                End If




            End If


            If ds.Tables(1).Rows.Count() = 0 Then

                cards.Controls.Add(New LiteralControl(S(ds.Tables(0).Rows(0).Item(19))))


            End If






            'noindex.Controls.Add(New LiteralControl(ds.Tables(0).Rows(0).Item(6)))
            h1.Controls.Add(New LiteralControl(S(ds.Tables(0).Rows(0).Item(1))))

            input_form.Controls.Add(New LiteralControl("<input id=""input"" type=""search""   placeholder=""" + S(ds.Tables(0).Rows(0).Item(17)) + """ autocomplete=""off"" class=""search-input search-data"" required />"))

            snipet.Controls.Add(New LiteralControl(S(ds.Tables(0).Rows(0).Item(3))))

            '---------------------
            Dim description As New HtmlMeta()
            description.Name = "description"
            description.Content = S(ds.Tables(0).Rows(0).Item(2))
            Page.Header.Controls.Add(description)

            '-------------------------


            navig.Controls.Add(New LiteralControl(S(ds.Tables(0).Rows(0).Item(4))))
            script.Controls.Add(New LiteralControl(S(ds.Tables(0).Rows(0).Item(5))))






            Dim top_menu_div = String.Empty



            Dim canonical As HtmlLink = New HtmlLink()

            Dim og_url As New HtmlMeta()




            If Not (ds.Tables(0).Rows(0).Item(8).Equals(DBNull.Value)) And Not ds.Tables(0).Rows(0).Item(8).Equals("") Then
                canonical.Attributes.Add("rel", "canonical")
                canonical.Href = ds.Tables(0).Rows(0).Item(8).ToString()

                Page.Header.Controls.Add(canonical)




            End If







            Dim noindex As New HtmlMeta()
            If Not (ds.Tables(0).Rows(0).Item(11).Equals(DBNull.Value)) And Not ds.Tables(0).Rows(0).Item(11).Equals("") Then
                noindex.Attributes.Add("name", "yandex")
                noindex.Content = S(ds.Tables(0).Rows(0).Item(11))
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









            If GetSubdomain(Request.Url.ToString) = "www" Then
                mypage.Attributes.Add("lang", "ru")

            End If

            If GetSubdomain(Request.Url.ToString) = "kz" Then
                mypage.Attributes.Add("lang", "kk")

            End If









            logo_link.Attributes.Add("href", "https://" + GetSubdomain(Request.Url.ToString) + ".hotel24.ru")


            Dim price_link = String.Empty
            Dim price As Integer = 0
            Dim price_html = String.Empty

            Dim price_step As Integer = 0








            '---------------------------------




            ' Проверяем и наличие самой таблицы: процедура может вернуть меньше наборов
            ' результатов, чем ожидает страница, и обращение к несуществующему индексу
            ' уронило бы её целиком ради необязательного бокового меню.
            If ds.Tables.Count > 7 AndAlso ds.Tables(7).Rows.Count() > 0 Then


                left_sort_menu.Controls.Add(New LiteralControl(S(ds.Tables(7).Rows(0).Item(0))))

            End If











        End If






    End Function


    ''' <summary>
    ''' Значение поля выдачи как строка. NULL в базе приходит сюда как DBNull, а его неявное
    ''' приведение к строке — исключение InvalidCastException, то есть белый экран на всю
    ''' страницу из-за одной незаполненной колонки. Пустая строка вместо этого просто ничего
    ''' не выводит в своём блоке.
    ''' </summary>
    Private Shared Function S(ByVal value As Object) As String
        If value Is Nothing OrElse Convert.IsDBNull(value) Then
            Return ""
        End If
        Return value.ToString()
    End Function

    ''' <summary>
    ''' То же самое для числового поля: DBNull или нечисловое значение — 0. Нужно там, где
    ''' число сравнивается или считает повторы (звёздность в карточке, код языка).
    ''' </summary>
    Private Shared Function N(ByVal value As Object) As Integer
        If value Is Nothing OrElse Convert.IsDBNull(value) Then
            Return 0
        End If
        Dim parsed As Integer
        If Integer.TryParse(value.ToString(), parsed) Then
            Return parsed
        End If
        Return 0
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



