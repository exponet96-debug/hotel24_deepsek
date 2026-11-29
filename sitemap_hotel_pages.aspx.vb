Imports System
Imports System.Collections.Generic
Imports System.Configuration
Imports System.Data
Imports System.Data.SqlClient
Imports System.Globalization
Imports System.Text.RegularExpressions
Imports System.Web
Imports System.Web.UI
Imports HotelsApp

''' <summary>
''' Карта сайта страниц гостиниц: /sitemap_hotel_pages и /sitemap_hotel_pages/{часть}.
'''
''' Зачем она есть. Страницы /hotel/{hotel_id} поиску открыты (см. HotelPage.aspx: сняты и
''' Disallow, и noindex), но ссылок на них на сайте почти нет — карточки выдачи и лендингов
''' ведут к партнёру. Снятый запрет разрешает индексировать, но обхода сам по себе не
''' создаёт: его и создаёт эта карта.
'''
''' Откуда адреса. Прямо из bigdata.dbo.Hotels (HotelsDb.BigDataHotelsTable) — той же
''' таблицы, по которой страница гостиницы и строится. Своей готовой процедуры у этой карты
''' нет намеренно: остальные карты сайта собирает процедура sitemap_hotel24 в базе, а её
''' править мы не можем, и заводить ради одного списка ещё одну — лишний переезд.
'''
''' В карту идут не все строки, а только с ценой — см. RowFilter.
'''
''' Устройство в два уровня, как требует стандарт: в одной карте не больше 50 000 адресов,
''' поэтому /sitemap_hotel_pages отдаёт ПЕРЕЧЕНЬ частей (sitemapindex), а
''' /sitemap_hotel_pages/3 — третью часть (urlset). Число частей считается по числу строк в
''' таблице, то есть само подстраивается, когда гостиниц становится больше.
'''
''' Чего в карте нет сознательно:
'''   lastmod — у таблицы нет отметки времени, которая означала бы «страница изменилась».
'''     Есть price_updated_at, но это свежесть цены, а не страницы, и подсовывать её
'''     поисковику как дату изменения значило бы врать ему каждый раз, когда цена
'''     обновилась, а страница — нет.
'''   changefreq и priority — ни Яндекс, ни Google их не учитывают много лет.
'''
''' Адреса строятся от постоянного https://www.hotel24.ru, а не от адреса запроса: ровно по
''' той же причине, по которой так сделано в IndexNow, — запрос может прийти и на поддомен,
''' и на localhost:81, а в карте сайта адреса обязаны совпадать с каноническими (их ставит
''' HotelPage.aspx тем же постоянным узлом).
'''
''' Отдаётся потоком, по строке за раз: часть на 50 000 адресов — это около трёх мегабайт,
''' и собирать их в памяти целиком незачем.
''' </summary>
Partial Class sitemap_hotel_pages
    Inherits Page

    ''' <summary>Адресов в одной части. Больше 50 000 стандарт не разрешает.</summary>
    Private Const UrlsPerPart As Integer = 50000

    ''' <summary>
    ''' Какие строки идут в карту.
    '''
    ''' Только с ценой — так просил владелец. Причина не в объёме: без цены страница
    ''' гостиницы открывается, но показать на ней нечего ради чего человек пришёл из
    ''' поиска — ни «от столько-то за ночь», ни номеров. Такую страницу Яндекс считает
    ''' малополезной, и десятки тысяч таких портят мнение о сайте целиком.
    '''
    ''' Условие ОДНО на оба запроса — на счёт строк и на выборку части. Разойдись они, и
    ''' число частей считалось бы по одному набору, а строки брались из другого: последние
    ''' части оказались бы пустыми, а часть гостиниц не попала бы в карту вовсе.
    ''' </summary>
    Private Const RowFilter As String = " WHERE [hotel_id] IS NOT NULL AND [price] IS NOT NULL"

    ''' <summary>Узел сайта для адресов в карте — см. описание класса.</summary>
    Private Const SiteHost As String = "https://www.hotel24.ru"

    ''' <summary>
    ''' Какие hotel_id вообще открываются по адресу /hotel/{id}: правило Rewrites_hotel_page
    ''' в web.config пропускает только такие. Строка с чем-то иным (пробел, точка, кириллица)
    ''' в карту не попадает — это был бы адрес, по которому сайт ответит 404.
    ''' </summary>
    Private Shared ReadOnly IdShape As New Regex("^[-a-zA-Z0-9_]+$", RegexOptions.Compiled)

    ''' <summary>Сколько ждём базу. Запрос считает строки по всей таблице, и обычных
    ''' тридцати секунд ему может не хватить.</summary>
    Private Const CommandTimeoutSeconds As Integer = 120

    ''' <summary>
    ''' Ушла ли роботу первая порция ответа. После неё заголовки уже отправлены, и
    ''' переписать ответ на 503 нельзя — остаётся только честно оборвать карту и сказать об
    ''' этом внутри неё (см. Fail).
    ''' </summary>
    Private Flushed As Boolean = False

    Protected Sub Page_Load(sender As Object, e As EventArgs) Handles Me.Load
        Response.ContentType = "text/xml"

        ' Карту забирает робот, и забирает редко. Разрешаем ему и промежуточным кэшам
        ' держать ответ шесть часов: запрос к базе тяжёлый, а список за полдня не меняется
        ' настолько, чтобы это стоило лишнего прохода по таблице.
        Response.Cache.SetCacheability(HttpCacheability.Public)
        Response.Cache.SetExpires(DateTime.UtcNow.AddHours(6))
        Response.Cache.SetMaxAge(TimeSpan.FromHours(6))
        Response.Cache.SetValidUntilExpires(True)

        Dim settings As ConnectionStringSettings = ConfigurationManager.ConnectionStrings(HotelsDb.ConnectionStringName)

        If settings Is Nothing Then
            Fail("нет строки подключения")
            Return
        End If

        Dim part As Integer = 0
        Integer.TryParse(Q("page"), NumberStyles.Integer, CultureInfo.InvariantCulture, part)

        Try
            Using connection As New SqlConnection(settings.ConnectionString)
                connection.Open()

                Dim total As Integer = CountHotels(connection)

                If total <= 0 Then
                    ' Таблица пуста или не отдалась: пустая карта — законный ответ, а 404
                    ' заставил бы робота решить, что карты нет совсем.
                    WriteEmptyUrlSet()
                    Return
                End If

                Dim parts As Integer = (total + UrlsPerPart - 1) \ UrlsPerPart

                If part <= 0 Then
                    WriteIndex(parts)
                    Return
                End If

                If part > parts Then
                    ' Части с таким номером нет. Тут именно 404, а не пустая карта: робот
                    ' должен забыть этот адрес, а не возвращаться к нему.
                    Response.Clear()
                    Response.StatusCode = 404
                    Response.StatusDescription = "Not Found"
                    Response.TrySkipIisCustomErrors = True
                    Response.ContentType = "text/plain; charset=utf-8"
                    Response.Write("sitemap part not found")
                    Return
                End If

                WritePart(connection, part)
            End Using
        Catch ex As Exception
            Fail(ex.Message)
        End Try
    End Sub

    ''' <summary>Сколько строк в таблице — по нему считается число частей.</summary>
    Private Function CountHotels(connection As SqlConnection) As Integer
        Using command As New SqlCommand(
            "SELECT COUNT(*) FROM " & HotelsDb.BigDataHotelsTable & RowFilter,
            connection)

            command.CommandTimeout = CommandTimeoutSeconds

            Dim answer As Object = command.ExecuteScalar()

            If answer Is Nothing OrElse TypeOf answer Is DBNull Then
                Return 0
            End If

            Return Convert.ToInt32(answer)
        End Using
    End Function

    ''' <summary>Перечень частей — то, что отдаётся по /sitemap_hotel_pages.</summary>
    Private Sub WriteIndex(parts As Integer)
        Response.Write("<?xml version=""1.0"" encoding=""UTF-8""?>" & vbLf)
        Response.Write("<sitemapindex xmlns=""http://www.sitemaps.org/schemas/sitemap/0.9"">" & vbLf)

        For number As Integer = 1 To parts
            Response.Write("<sitemap><loc>" & SiteHost & "/sitemap_hotel_pages/" &
                           number.ToString(CultureInfo.InvariantCulture) & "</loc></sitemap>" & vbLf)
        Next

        Response.Write("</sitemapindex>" & vbLf)
    End Sub

    ''' <summary>
    ''' Одна часть карты.
    '''
    ''' Нумерация через ROW_NUMBER, а не OFFSET/FETCH: вторая короче, но требует SQL Server
    ''' 2012 и новее, а версия сервера у этой базы из кода не видна (так же сделано на
    ''' /clicks и в разделе посетителей на /stat).
    '''
    ''' Порядок по hotel_id — не ради красоты: части нарезаются по номеру строки, и порядок
    ''' обязан быть один и тот же в каждом запросе. Без ORDER BY база вправе вернуть строки
    ''' как ей удобнее, и тогда одна гостиница попала бы в две части, а другая — ни в одну.
    ''' </summary>
    Private Sub WritePart(connection As SqlConnection, part As Integer)
        Dim sql As String =
            "SELECT [hotel_id] FROM (" &
            "SELECT ROW_NUMBER() OVER (ORDER BY [hotel_id]) AS rn, [hotel_id] FROM " &
            HotelsDb.BigDataHotelsTable & RowFilter &
            ") AS numbered WHERE rn > @skip AND rn <= @last ORDER BY rn"

        Response.Write("<?xml version=""1.0"" encoding=""UTF-8""?>" & vbLf)
        Response.Write("<urlset xmlns=""http://www.sitemaps.org/schemas/sitemap/0.9"">" & vbLf)

        Using command As New SqlCommand(sql, connection)
            command.CommandTimeout = CommandTimeoutSeconds

            Dim skip As Integer = (part - 1) * UrlsPerPart
            command.Parameters.Add("@skip", SqlDbType.Int).Value = skip
            command.Parameters.Add("@last", SqlDbType.Int).Value = skip + UrlsPerPart

            Dim written As Integer = 0

            Using reader As SqlDataReader = command.ExecuteReader()
                While reader.Read()
                    Dim value As Object = reader.GetValue(0)

                    If value Is Nothing OrElse TypeOf value Is DBNull Then
                        Continue While
                    End If

                    Dim hotelId As String = Convert.ToString(value, CultureInfo.InvariantCulture).Trim()

                    If hotelId.Length = 0 OrElse Not IdShape.IsMatch(hotelId) Then
                        Continue While
                    End If

                    ' Экранировать нечего: IdShape пропускает только буквы, цифры, дефис и
                    ' подчёркивание, а они в XML и в адресе значат сами себя.
                    Response.Write("<url><loc>" & SiteHost & "/hotel/" & hotelId & "</loc></url>" & vbLf)

                    written += 1

                    ' Отдаём робот порциями, а не всем куском: часть — это мегабайты, и
                    ' держать их в буфере ответа незачем.
                    If (written Mod 2000) = 0 Then
                        Response.Flush()
                        Flushed = True
                    End If
                End While
            End Using
        End Using

        Response.Write("</urlset>" & vbLf)
    End Sub

    ''' <summary>Пустая карта — когда строк не нашлось вовсе.</summary>
    Private Sub WriteEmptyUrlSet()
        Response.Write("<?xml version=""1.0"" encoding=""UTF-8""?>" & vbLf)
        Response.Write("<urlset xmlns=""http://www.sitemaps.org/schemas/sitemap/0.9""></urlset>" & vbLf)
    End Sub

    ''' <summary>
    ''' Беда с базой. Роботу отвечаем 503, а не пустой картой и не 200: пустая карта значит
    ''' «страниц нет», и Яндекс вправе выкинуть из индекса то, что в ней не упомянуто. 503
    ''' значит «зайди позже», и это правда.
    ''' </summary>
    Private Sub Fail(reason As String)
        ' Часть ответа уже у робота: заголовки отправлены, и 503 вместо них поставить
        ' нечем. Закрываем карту и оставляем в ней след о беде — обрыв посреди XML робот
        ' считает испорченным файлом и ругается внятнее, чем на молчание.
        If Flushed Then
            Response.Write("<!-- оборвано: " & reason.Replace("--", "—") & " -->" & vbLf)
            Response.Write("</urlset>" & vbLf)
            Return
        End If

        Response.Clear()
        Response.StatusCode = 503
        Response.StatusDescription = "Service Unavailable"
        Response.TrySkipIisCustomErrors = True
        Response.ContentType = "text/plain; charset=utf-8"
        Response.Write("sitemap temporarily unavailable: " & reason)
    End Sub

    ''' <summary>Параметр адреса или "". Как Q на остальных служебных страницах.</summary>
    Private Function Q(key As String) As String
        Dim value As String = Request.QueryString(key)

        If value Is Nothing Then
            Return ""
        End If

        Return value
    End Function
End Class
