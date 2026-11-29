Imports System
Imports System.Configuration
Imports System.Data
Imports System.Data.SqlClient
Imports System.Globalization
Imports System.Web
Imports System.Web.UI
Imports HotelsApp

''' <summary>
''' Карта сайта гидов по деловым площадкам города: /sitemap_business.
'''
''' Устроена и работает ровно как /sitemap_weekend (sitemap_weekend.aspx.vb) — отличается
''' только разрядом, по которому выбирает строки, и адресом страницы.
'''
''' Зачем она есть. Страница /{city2}/{city_id}/business появляется у города не сразу: она
''' живёт только после того, как модель написала для этого города текст и он лёг в базу
''' (см. App_Code/BusinessGuide.vb). Ссылок на такую страницу с сайта пока нет, а IndexNow
''' зовёт робота один раз — сразу после записи. Если тот заход не удался, другого способа
''' узнать об адресе у поисковика нет. Эта карта и есть такой способ: постоянный список
''' всех готовых гидов.
'''
''' Откуда адреса. Только из базы, из таблицы готовых текстов (HotelsDb.PlaceGuidesTable),
''' по разряду BusinessGuide.Kind. Именно «у кого сохранён текст», а не «у кого есть
''' координаты»: страница города без сохранённого текста отдаёт заглушку и уходит к
''' модели, и приводить на неё робота не за чем — в карте сайта должны стоять адреса с
''' готовым содержимым.
'''
''' Разряд берётся из BusinessGuide.Kind, а не строкой "business" здесь: тогда карта и тот,
''' кто пишет текст, не смогут разойтись.
'''
''' city2 — из таблицы городов, тем же INNER JOIN по city_id. Без него адрес не собрать:
''' в таблице текстов лежит только номер города. JOIN внутренний не случайно — у города,
''' которого в справочнике нет, адреса страницы тоже нет.
'''
''' Адрес собирается ровно теми же кусками и той же UrlSlug, что CanonicalPath в
''' Business.aspx.vb и PagePath в BusinessGuide.vb. Иначе в карте стоял бы адрес, с которого
''' страница отвечает 301, — худшее, что можно положить в карту сайта.
'''
''' lastmod здесь есть, в отличие от карты страниц гостиниц, и это не формальность:
''' created_at в таблице текстов — время, когда текст страницы записали (его ставит
''' StoreGuide при каждой перезаписи). У этой страницы текст и есть всё её содержимое,
''' так что «изменился текст» и значит «изменилась страница». Время в базе в UTC — отдаём
''' его с Z, как требует W3C.
'''
''' changefreq и priority не ставим: ни Яндекс, ни Google их не учитывают много лет.
'''
''' Карта в один уровень, без деления на части. Предел стандарта — 50 000 адресов в одной
''' карте, а гид есть только у городов, и городов в справочнике на порядки меньше. На
''' случай, если список однажды дорастёт до предела, стоит TOP и честная отметка внутри
''' карты (см. UrlLimit): молча потерять часть адресов хуже, чем сказать об этом.
'''
''' Адреса от постоянного https://www.hotel24.ru, а не от адреса запроса: запрос может
''' прийти и на поддомен, и на localhost:81, а в карте сайта адреса обязаны совпадать с
''' каноническими. Так же сделано в IndexNow и в карте страниц гостиниц.
''' </summary>
Partial Class sitemap_business
    Inherits Page

    ''' <summary>Узел сайта для адресов в карте — см. описание класса.</summary>
    Private Const SiteHost As String = "https://www.hotel24.ru"

    ''' <summary>
    ''' Сколько адресов берём из базы. Предел стандарта на одну карту — 50 000; дорастёт
    ''' список до него, и карту придётся делить на части, как у страниц гостиниц. Пока это
    ''' запас на годы вперёд, но запрос ограничен, чтобы страница не превращалась в выгрузку
    ''' всей таблицы.
    ''' </summary>
    Private Const UrlLimit As Integer = 50000

    ''' <summary>Сколько ждём базу. Запрос короткий, но ходит в две таблицы.</summary>
    Private Const CommandTimeoutSeconds As Integer = 60

    ''' <summary>
    ''' Ушла ли роботу первая порция ответа. После неё заголовки уже отправлены, и
    ''' переписать ответ на 503 нельзя — остаётся оборвать карту и сказать об этом внутри
    ''' неё (см. Fail).
    ''' </summary>
    Private Flushed As Boolean = False

    Protected Sub Page_Load(sender As Object, e As EventArgs) Handles Me.Load
        Response.ContentType = "text/xml"

        ' Карту забирает робот, и забирает редко. Шесть часов кэша, как у карты страниц
        ' гостиниц: за полдня список меняется на один-два города, а о свежем адресе
        ' поисковик и так узнаёт сразу — его отправляет IndexNow.
        Response.Cache.SetCacheability(HttpCacheability.Public)
        Response.Cache.SetExpires(DateTime.UtcNow.AddHours(6))
        Response.Cache.SetMaxAge(TimeSpan.FromHours(6))
        Response.Cache.SetValidUntilExpires(True)

        Dim settings As ConnectionStringSettings = ConfigurationManager.ConnectionStrings(HotelsDb.ConnectionStringName)

        If settings Is Nothing Then
            Fail("нет строки подключения")
            Return
        End If

        ' Карта пуста, а гид на странице есть — значит расходятся карта и то, что лежит в
        ' базе, и догадками тут делать нечего. ?debug=1 показывает, что видит запрос: сколько
        ' строк в таблице текстов по каждому разряду и что из них даёт соединение с
        ' городами. Только владельцу (OwnerAccess.IsOwnerRequest пускает и проверочную копию
        ' на localhost): постороннему знать состав таблицы не за чем.
        If Q("debug") = "1" AndAlso OwnerAccess.IsOwnerRequest(Request) Then
            Response.ContentType = "text/plain; charset=utf-8"

            ' Шестичасовой кэш, выставленный выше, служебному выводу только мешает: ответ
            ' смотрят, чтобы увидеть сегодняшнее состояние базы, а не вчерашнее.
            Response.Cache.SetCacheability(HttpCacheability.NoCache)
            Response.Cache.SetNoStore()

            Try
                Using connection As New SqlConnection(settings.ConnectionString)
                    connection.Open()
                    WriteDebug(connection)
                End Using
            Catch ex As Exception
                Response.Write("exception " & ex.GetType().Name & ": " & ex.Message & vbLf)
            End Try

            Return
        End If

        Try
            Using connection As New SqlConnection(settings.ConnectionString)
                connection.Open()
                WriteUrlSet(connection)
            End Using
        Catch ex As Exception
            Fail(ex.Message)
        End Try
    End Sub

    ''' <summary>
    ''' Что видит запрос в базе — для ?debug=1. Ничего не пишет, только читает.
    '''
    ''' Соединение с городами здесь LEFT, а не INNER, как в самой карте: именно так видно
    ''' разницу между «строк разряда business нет вовсе» и «строки есть, а города к ним не
    ''' нашлось» — это две разные беды с разным лечением.
    ''' </summary>
    Private Sub WriteDebug(connection As SqlConnection)
        Response.Write("kind=" & BusinessGuide.Kind & vbLf)
        Response.Write("table=" & HotelsDb.PlaceGuidesTable & vbLf)

        ' Кто мы для базы и что нам разрешено. Отдельным Try: HAS_PERMS_BY_NAME для имени
        ' из трёх частей отвечает NULL, когда соединение открыто к другой базе, и на старых
        ' серверах её может не быть вовсе — ронять из-за этого остальной вывод нечего.
        Try
            Using command As New SqlCommand(
                "SELECT DB_NAME() AS db_name, SUSER_SNAME() AS login_name," &
                " HAS_PERMS_BY_NAME(@table, 'OBJECT', 'SELECT') AS can_select," &
                " HAS_PERMS_BY_NAME(@table, 'OBJECT', 'INSERT') AS can_insert," &
                " HAS_PERMS_BY_NAME(@table, 'OBJECT', 'UPDATE') AS can_update", connection)

                command.CommandTimeout = CommandTimeoutSeconds
                command.Parameters.Add("@table", SqlDbType.NVarChar, 256).Value =
                    HotelsDb.StreetDatabaseName & ".dbo.PlaceGuides"

                Using reader As SqlDataReader = command.ExecuteReader(CommandBehavior.SingleRow)
                    If reader.Read() Then
                        Response.Write("db=" & ReadText(reader, "db_name") &
                                       " login=" & ReadText(reader, "login_name") &
                                       " select=" & Permission(reader, "can_select") &
                                       " insert=" & Permission(reader, "can_insert") &
                                       " update=" & Permission(reader, "can_update") & vbLf)
                    End If
                End Using
            End Using
        Catch ex As Exception
            Response.Write("права: не узнать (" & ex.GetType().Name & ")" & vbLf)
        End Try

        Using command As New SqlCommand(
            "SELECT [kind], COUNT(*) AS rows_count FROM " & HotelsDb.PlaceGuidesTable &
            " GROUP BY [kind] ORDER BY [kind]", connection)

            command.CommandTimeout = CommandTimeoutSeconds

            Using reader As SqlDataReader = command.ExecuteReader()
                Dim any As Boolean = False

                While reader.Read()
                    any = True
                    Response.Write("rows " & ReadText(reader, "kind") & "=" &
                                   ReadInt(reader, "rows_count").ToString(CultureInfo.InvariantCulture) & vbLf)
                End While

                If Not any Then
                    Response.Write("rows: таблица пуста" & vbLf)
                End If
            End Using
        End Using

        Using command As New SqlCommand(
            "SELECT TOP 30 [g].[place_id] AS city_id, [g].[city_name] AS city_name," &
            " [g].[created_at] AS written_at, [c].[city2] AS city_url," &
            " LEN([g].[guide_html]) AS html_length" &
            " FROM " & HotelsDb.PlaceGuidesTable & " AS [g]" &
            " LEFT JOIN [" & HotelsDb.StreetDatabaseName & "].[dbo].[city] AS [c]" &
            " ON [c].[city_id] = [g].[place_id]" &
            " WHERE [g].[kind] = @kind" &
            " ORDER BY [g].[place_id]", connection)

            command.CommandTimeout = CommandTimeoutSeconds
            command.Parameters.Add("@kind", SqlDbType.VarChar, 16).Value = BusinessGuide.Kind

            Using reader As SqlDataReader = command.ExecuteReader()
                Dim shown As Integer = 0

                While reader.Read()
                    shown += 1

                    Dim cityUrl As String = ReadText(reader, "city_url")

                    Response.Write("city_id=" & ReadInt(reader, "city_id").ToString(CultureInfo.InvariantCulture) &
                                   " city2=" & If(cityUrl.Length = 0, "<нет>", cityUrl) &
                                   " name=" & ReadText(reader, "city_name") &
                                   " html_length=" & ReadInt(reader, "html_length").ToString(CultureInfo.InvariantCulture) &
                                   " written_at=" & ReadStamp(reader, "written_at") & vbLf)
                End While

                If shown = 0 Then
                    Response.Write("строк разряда " & BusinessGuide.Kind & " в таблице нет" & vbLf)
                End If
            End Using
        End Using
    End Sub

    ''' <summary>
    ''' Ответ HAS_PERMS_BY_NAME словами: 1 — можно, 0 — нельзя, NULL — вопрос задан не о
    ''' той базе, к которой открыто соединение, и ответа на него нет.
    ''' </summary>
    Private Function Permission(reader As SqlDataReader, column As String) As String
        Dim value As Object = reader(column)

        If value Is Nothing OrElse TypeOf value Is DBNull Then
            Return "<не знаю>"
        End If

        If Convert.ToInt32(value, CultureInfo.InvariantCulture) = 1 Then
            Return "да"
        End If

        Return "нет"
    End Function

    ''' <summary>Параметр адреса или "". Как Q на остальных служебных страницах.</summary>
    Private Function Q(key As String) As String
        Dim value As String = Request.QueryString(key)

        If value Is Nothing Then
            Return ""
        End If

        Return value
    End Function

    ''' <summary>
    ''' Сама карта.
    '''
    ''' Порядок по номеру города — не ради красоты: один и тот же порядок при каждом заходе
    ''' делает ответ предсказуемым, и если карту однажды придётся делить на части, нарезать
    ''' её будет чем.
    '''
    ''' Пустая карта — законный ответ: гидов может не быть ни одного (например, сразу после
    ''' выкладки). 404 на этом месте заставил бы робота решить, что карты нет совсем.
    ''' </summary>
    Private Sub WriteUrlSet(connection As SqlConnection)
        Dim sql As String =
            "SELECT TOP (@limit) [c].[city2] AS city_url, [g].[place_id] AS city_id, [g].[created_at] AS written_at" &
            " FROM " & HotelsDb.PlaceGuidesTable & " AS [g]" &
            " INNER JOIN [" & HotelsDb.StreetDatabaseName & "].[dbo].[city] AS [c]" &
            " ON [c].[city_id] = [g].[place_id]" &
            " WHERE [g].[kind] = @kind" &
            " ORDER BY [g].[place_id]"

        Response.Write("<?xml version=""1.0"" encoding=""UTF-8""?>" & vbLf)
        Response.Write("<urlset xmlns=""http://www.sitemaps.org/schemas/sitemap/0.9"">" & vbLf)

        Dim written As Integer = 0

        Using command As New SqlCommand(sql, connection)
            command.CommandTimeout = CommandTimeoutSeconds
            command.Parameters.Add("@limit", SqlDbType.Int).Value = UrlLimit
            command.Parameters.Add("@kind", SqlDbType.VarChar, 16).Value = BusinessGuide.Kind

            Using reader As SqlDataReader = command.ExecuteReader()
                While reader.Read()
                    Dim cityId As Integer = ReadInt(reader, "city_id")

                    If cityId <= 0 Then
                        Continue While
                    End If

                    ' Пустой city2 пропускаем, а не подставляем заглушку: UrlSlug вернула бы
                    ' дефис, и в карте оказался бы адрес /-/123/business. Сама страница по
                    ' нему откроется, но звать на него робота нечего — название города в
                    ' адресе и есть половина его смысла.
                    Dim cityUrl As String = ReadText(reader, "city_url")

                    If cityUrl.Length = 0 Then
                        Continue While
                    End If

                    Dim address As String = SiteHost & "/" & HotelsFormat.UrlSlug(cityUrl) & "/" &
                                            cityId.ToString(CultureInfo.InvariantCulture) & "/business"

                    Response.Write("<url><loc>" & XmlText(address) & "</loc>")

                    Dim writtenAt As String = ReadStamp(reader, "written_at")

                    If writtenAt.Length > 0 Then
                        Response.Write("<lastmod>" & writtenAt & "</lastmod>")
                    End If

                    Response.Write("</url>" & vbLf)

                    written += 1

                    If (written Mod 2000) = 0 Then
                        Response.Flush()
                        Flushed = True
                    End If
                End While
            End Using
        End Using

        ' Список дорос до предела — значит часть адресов в карту не попала. Говорим об
        ' этом внутри карты: иначе о потере узнать неоткуда.
        If written >= UrlLimit Then
            Response.Write("<!-- список обрезан по " & UrlLimit.ToString(CultureInfo.InvariantCulture) &
                           " адресов: пора делить карту на части -->" & vbLf)
        End If

        Response.Write("</urlset>" & vbLf)
    End Sub

    ''' <summary>Целое из строки ответа или 0.</summary>
    Private Function ReadInt(reader As SqlDataReader, column As String) As Integer
        Dim value As Object = reader(column)

        If value Is Nothing OrElse TypeOf value Is DBNull Then
            Return 0
        End If

        Return Convert.ToInt32(value, CultureInfo.InvariantCulture)
    End Function

    ''' <summary>Строка из ответа или "" — без Nothing, его сразу берут за .Length.</summary>
    Private Function ReadText(reader As SqlDataReader, column As String) As String
        Dim value As Object = reader(column)

        If value Is Nothing OrElse TypeOf value Is DBNull Then
            Return ""
        End If

        Return If(Convert.ToString(value), "").Trim()
    End Function

    ''' <summary>
    ''' Время записи текста в том виде, которого ждёт lastmod: 2026-11-10T07:30:00Z.
    ''' В базе оно в UTC (SYSUTCDATETIME), поэтому Z дописывается, а не вычисляется.
    ''' Пустая строка, если времени нет, — тогда lastmod просто не пишем.
    ''' </summary>
    Private Function ReadStamp(reader As SqlDataReader, column As String) As String
        Dim value As Object = reader(column)

        If value Is Nothing OrElse TypeOf value Is DBNull Then
            Return ""
        End If

        Try
            Dim moment As DateTime = Convert.ToDateTime(value, CultureInfo.InvariantCulture)
            Return moment.ToString("yyyy-MM-dd\THH:mm:ss", CultureInfo.InvariantCulture) & "Z"
        Catch ex As Exception
            Return ""
        End Try
    End Function

    ''' <summary>
    ''' Экранирование для XML. Слаг города проходит через UrlPathEncode, и амперсанд с
    ''' угловыми скобками она не трогает — а в XML они значат разметку, и один такой
    ''' символ в названии города сделал бы всю карту испорченным файлом.
    ''' </summary>
    Private Function XmlText(value As String) As String
        If String.IsNullOrEmpty(value) Then
            Return ""
        End If

        Return value.Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;").
                     Replace("""", "&quot;").Replace("'", "&apos;")
    End Function

    ''' <summary>
    ''' Беда с базой. Роботу 503, а не пустая карта и не 200: пустая карта значит «страниц
    ''' нет», и Яндекс вправе выкинуть из индекса то, что в ней не упомянуто. 503 значит
    ''' «зайди позже», и это правда.
    ''' </summary>
    Private Sub Fail(reason As String)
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
End Class
