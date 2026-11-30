Imports System
Imports System.Collections.Generic
Imports System.Configuration
Imports System.Data
Imports System.Data.SqlClient
Imports System.Globalization
Imports System.Linq
Imports System.Web
Imports HotelsApp

''' <summary>
''' Страница /clicks — уходы к партнёру из таблицы PartnerClicks, страницами по 10 строк.
'''
''' Откуда берутся строки: их пишет Hit.ashx по сигналу из footer.js, один клик по карточке —
''' одна строка (см. partner_clicks_table.sql). Эта страница только читает.
'''
''' Зачем отдельная страница, когда есть Метрика и GA4: там клик виден числом, а здесь видно
''' каждый — с адресом страницы и временем. Это и позволяет сверить клики с отчётом о заказах
''' из Яндекс Путешествий, который показывает /stat.
'''
''' Доступ — как у /stat и /charts: только учётная запись владельца (OwnerEmail, сейчас
''' hotel24@yandex.ru). Ограничения по IP больше нет. Вошедшему под другой почтой — 404
''' без тела, не 403: отказ подтвердил бы, что по адресу что-то есть.
'''
''' Счётчиков на странице нет: служебная страница для одного человека.
''' </summary>
Public Class ClicksPage
    Inherits System.Web.UI.Page

    ''' <summary>Почта учётной записи, которой открыта страница — то же правило, что у
    ''' Stat.aspx и Charts.aspx: доступ по владельцу, а не по адресу.</summary>
    Private Const OwnerEmail As String = "hotel24@yandex.ru"

    ''' <summary>Строк на странице. Десять по просьбе владельца: страницу видно целиком, без
    ''' прокрутки, а до нужного дня довозит листалка. Менять здесь — остальное подстроится,
    ''' число нигде больше не повторяется.</summary>
    Protected Const RowsPerPage As Integer = 10

    ''' <summary>Потолок номера страницы. Нужен от случайного ?page=99999999999: номер идёт
    ''' в арифметику (page - 1) * RowsPerPage, и без потолка она переполнит Integer.</summary>
    Private Const MaxPageNumber As Integer = 100000

    ''' <summary>Длина, до которой режется агент в таблице. Целиком он занимает пол-экрана и
    ''' мешает читать остальное; полное значение всегда видно во всплывающей подсказке.</summary>
    Private Const AgentPreviewLength As Integer = 60

    ''' <summary>Значение в выпадающем списке партнёров, означающее "партнёр не указан".
    ''' Такие строки есть: их оставляет Hit.ashx?debug=1, он пишет только адрес. Дефис, а не
    ''' пустая строка, потому что пустая в адресе неотличима от "фильтр не выбран".</summary>
    Protected Const PartnerNoneValue As String = "-"

    Protected Rows As New List(Of PartnerClickRow)
    Protected Partners As New List(Of PartnerOption)
    Protected FromIso As String = ""
    Protected ToIso As String = ""
    Protected PartnerFilter As String = ""

    ''' <summary>Выборка за последние N часов; 0 — не выбрана. Отдельно от дат, потому что
    ''' отвечает на другой вопрос: не "что было такого-то числа", а "что происходит прямо
    ''' сейчас". Для второго календарь бесполезен — за час границы суток не переставишь.</summary>
    Protected HoursFilter As Integer = 0

    ''' <summary>Потолок в часах — год. Нужен от случайного ?hours=999999999: число идёт в
    ''' AddHours, а тот на слишком больших значениях бросает исключение.</summary>
    Private Const MaxHoursFilter As Integer = 8760
    Protected TotalRows As Integer = 0

    ''' <summary>Сколько разных адресов среди отобранных кликов. Отвечает на вопрос, который
    ''' по одному числу кликов не виден: двести кликов с двухсот адресов и двести с трёх —
    ''' разные вещи, и второе означает не спрос, а чьё-то развлечение.</summary>
    Protected UniqueIps As Integer = 0
    Protected PageNumber As Integer = 1
    Protected TotalPages As Integer = 1
    Protected ErrorMessage As String = ""

    Protected Sub Page_Load(sender As Object, e As EventArgs) Handles Me.Load
        If Not IsAllowedClient() Then
            DenyAccess()
            Return
        End If

        ResolveFilters()
        PageNumber = ResolvePageNumber()
        LoadClicks()
    End Sub

    ''' <summary>
    ''' Фильтры из адреса: даты и партнёр.
    '''
    ''' Даты проверяем разбором, а не доверием: в запрос они идут параметрами, так что дырой
    ''' не станут, но кривое значение молча сузило бы выборку, и человек увидел бы пустую
    ''' таблицу вместо ошибки. Непонятную дату просто выбрасываем — фильтра нет.
    '''
    ''' Партнёр в проверке не нуждается: он уходит параметром команды, и чего бы в нём ни
    ''' прислали, это будет значением для сравнения, а не куском запроса. Несуществующий
    ''' партнёр даст пустую выборку — честный ответ на вопрос "сколько кликов у такого".
    ''' </summary>
    Private Sub ResolveFilters()
        FromIso = ResolveDate(Q("from"))
        ToIso = ResolveDate(Q("to"))
        PartnerFilter = Q("partner").Trim()
        HoursFilter = ResolveHours(Q("hours"))

        ' Часы и даты вместе противоречивы: "за последний час" и "с 1 октября" одновременно
        ' бессмысленны. Выигрывают часы — их выбирают кнопкой, то есть последним действием,
        ' а даты остаются в адресе от предыдущего захода.
        If HoursFilter > 0 Then
            FromIso = ""
            ToIso = ""
        End If

        ' Даты наоборот (с 10-го по 5-е) — не ошибка ввода, а пустая выборка без объяснения.
        ' Меняем местами: человек почти наверняка имел в виду период между ними.
        If FromIso <> "" AndAlso ToIso <> "" AndAlso String.CompareOrdinal(FromIso, ToIso) > 0 Then
            Dim swap As String = FromIso
            FromIso = ToIso
            ToIso = swap
        End If
    End Sub

    ''' <summary>Дата из адреса в виде ГГГГ-ММ-ДД или "" — если её нет или она непонятна.</summary>
    Private Shared Function ResolveDate(raw As String) As String
        If String.IsNullOrEmpty(raw) Then
            Return ""
        End If

        Dim parsed As DateTime

        If Not DateTime.TryParseExact(raw.Trim(), "yyyy-MM-dd", CultureInfo.InvariantCulture,
                                      DateTimeStyles.None, parsed) Then
            Return ""
        End If

        Return parsed.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
    End Function

    ''' <summary>Число часов из адреса; 0 — выборки за последние часы нет.</summary>
    Private Shared Function ResolveHours(raw As String) As Integer
        If String.IsNullOrEmpty(raw) Then
            Return 0
        End If

        Dim parsed As Integer

        If Not Integer.TryParse(raw.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, parsed) Then
            Return 0
        End If

        If parsed < 1 Then
            Return 0
        End If

        If parsed > MaxHoursFilter Then
            Return MaxHoursFilter
        End If

        Return parsed
    End Function

    ''' <summary>Выбран ли хоть один фильтр — от этого зависят подписи и ссылка "сбросить".</summary>
    Protected Function HasFilter() As Boolean
        Return FromIso <> "" OrElse ToIso <> "" OrElse PartnerFilter <> "" OrElse HoursFilter > 0
    End Function

    ''' <summary>
    ''' Условие отбора для запросов. Собирается из тех же кусков для подсчёта и для выборки —
    ''' иначе число в плитке и число строк в таблице однажды разойдутся.
    '''
    ''' Верхняя дата сравнивается строго меньше следующих суток, а не "меньше или равно
    ''' выбранной дате": clicked_at — момент времени, и условие <= '2026-10-13' отсекло бы всё,
    ''' что произошло в этот день после полуночи, то есть почти весь день.
    '''
    ''' Обе границы переводятся из московских суток в UTC (см. ToUtc): в календаре человек
    ''' выбирает своё время, а в базе лежит UTC. Без перевода "за 13 октября" означало бы с
    ''' трёх часов ночи 13-го до трёх ночи 14-го по Москве.
    ''' </summary>
    Private Function BuildWhere() As String
        Dim parts As New List(Of String)

        If FromIso <> "" Then
            parts.Add("clicked_at >= @fromDate")
        End If

        If ToIso <> "" Then
            parts.Add("clicked_at < @toDate")
        End If

        If HoursFilter > 0 Then
            parts.Add("clicked_at >= @sinceMoment")
        End If

        If PartnerFilter = PartnerNoneValue Then
            parts.Add("(partner IS NULL OR partner = '')")
        ElseIf PartnerFilter <> "" Then
            parts.Add("partner = @partner")
        End If

        If parts.Count = 0 Then
            Return ""
        End If

        Return " WHERE " & String.Join(" AND ", parts.ToArray())
    End Function

    ''' <summary>Значения для условия из BuildWhere. Набор параметров обязан совпадать с
    ''' набором кусков условия, поэтому проверки здесь те же и в том же порядке.</summary>
    Private Sub AddFilterParameters(command As SqlCommand)
        If FromIso <> "" Then
            command.Parameters.Add("@fromDate", SqlDbType.DateTime2).Value =
                ToUtc(DateTime.ParseExact(FromIso, "yyyy-MM-dd", CultureInfo.InvariantCulture))
        End If

        If ToIso <> "" Then
            command.Parameters.Add("@toDate", SqlDbType.DateTime2).Value =
                ToUtc(DateTime.ParseExact(ToIso, "yyyy-MM-dd", CultureInfo.InvariantCulture).AddDays(1))
        End If

        If HoursFilter > 0 Then
            ' Отсчёт от UtcNow, а не от местного времени: clicked_at пишется через
            ' SYSUTCDATETIME, и сравнивать его с московским временем значит промахнуться
            ' ровно на разницу часовых поясов.
            command.Parameters.Add("@sinceMoment", SqlDbType.DateTime2).Value = DateTime.UtcNow.AddHours(-HoursFilter)
        End If

        If PartnerFilter <> "" AndAlso PartnerFilter <> PartnerNoneValue Then
            command.Parameters.Add("@partner", SqlDbType.VarChar, 32).Value = PartnerFilter
        End If
    End Sub

    ''' <summary>
    ''' Номер страницы из адреса. Всё непонятное — первая страница: страница служебная, и
    ''' ругаться на кривой номер незачем, показать первую понятнее.
    ''' </summary>
    Private Function ResolvePageNumber() As Integer
        Dim raw As String = Q("page")
        If raw = "" Then
            Return 1
        End If

        Dim parsed As Integer
        If Not Integer.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, parsed) Then
            Return 1
        End If

        If parsed < 1 Then
            Return 1
        End If

        If parsed > MaxPageNumber Then
            Return MaxPageNumber
        End If

        Return parsed
    End Function

    ''' <summary>
    ''' Чтение страницы кликов. Два запроса на одном подключении: сначала сколько всего строк,
    ''' потом сама страница. Порядок именно такой, чтобы номер страницы можно было прижать к
    ''' последней существующей ДО выборки — иначе ?page=500 на сотне кликов показывал бы пустую
    ''' таблицу вместо последней страницы.
    '''
    ''' Нумерация через ROW_NUMBER, а не OFFSET/FETCH: вторая короче, но требует SQL Server 2012
    ''' и новее, а какой версии сервер у этой базы — из кода не видно. ROW_NUMBER работает и на
    ''' 2005-м, а разницы в скорости на таких объёмах нет.
    '''
    ''' Порядок по click_id, а не по clicked_at: это IDENTITY, он строго возрастает, и у двух
    ''' кликов в одну секунду порядок всё равно будет определён. clicked_at — datetime2(0), то
    ''' есть с точностью до секунды, и сортировка по нему для таких пар случайна.
    ''' </summary>
    Private Sub LoadClicks()
        Dim settings As ConnectionStringSettings = ConfigurationManager.ConnectionStrings(HotelsDb.ConnectionStringName)

        If settings Is Nothing Then
            ErrorMessage = "В web.config не найдена строка подключения с именем " & HotelsDb.ConnectionStringName & "."
            Return
        End If

        Try
            Using connection As New SqlConnection(settings.ConnectionString)
                connection.Open()

                LoadPartners(connection)

                Dim where As String = BuildWhere()

                ' Оба числа одним запросом: иначе они считались бы по двум разным снимкам
                ' таблицы, и в редком случае (клик пришёл между запросами) не сошлись бы.
                ' COUNT(DISTINCT client_ip) не считает NULL — адреса без значения в числе
                ' уникальных не окажутся, и это правильно: неизвестный адрес не адрес.
                Dim countSql As String =
                    "SELECT COUNT(*), COUNT(DISTINCT client_ip) FROM " & HotelsDb.PartnerClicksTable & where

                Using countCommand As New SqlCommand(countSql, connection)
                    AddFilterParameters(countCommand)

                    Using reader As SqlDataReader = countCommand.ExecuteReader()
                        If reader.Read() Then
                            TotalRows = Convert.ToInt32(reader(0))
                            UniqueIps = Convert.ToInt32(reader(1))
                        End If
                    End Using
                End Using

                TotalPages = (TotalRows + RowsPerPage - 1) \ RowsPerPage
                If TotalPages < 1 Then
                    TotalPages = 1
                End If

                If PageNumber > TotalPages Then
                    PageNumber = TotalPages
                End If

                Dim sql As String =
                    "SELECT click_id, clicked_at, page_url, partner, place, hotel_name, " &
                    "client_ip, user_agent FROM (" &
                    "SELECT ROW_NUMBER() OVER (ORDER BY click_id DESC) AS rn, click_id, clicked_at, " &
                    "page_url, partner, place, hotel_name, client_ip, user_agent " &
                    "FROM " & HotelsDb.PartnerClicksTable & where & ") AS numbered " &
                    "WHERE rn > @skip AND rn <= @last ORDER BY rn"

                Using command As New SqlCommand(sql, connection)
                    Dim skip As Integer = (PageNumber - 1) * RowsPerPage
                    command.Parameters.Add("@skip", SqlDbType.Int).Value = skip
                    command.Parameters.Add("@last", SqlDbType.Int).Value = skip + RowsPerPage
                    AddFilterParameters(command)

                    Using reader As SqlDataReader = command.ExecuteReader()
                        While reader.Read()
                            Rows.Add(ReadRow(reader))
                        End While
                    End Using
                End Using
            End Using
        Catch ex As Exception
            ErrorMessage = "Не удалось прочитать клики: " & ex.Message
        End Try
    End Sub

    ''' <summary>
    ''' Партнёры для выпадающего списка — те, что реально встречаются в таблице, с числом
    ''' кликов у каждого. Список не зашит в код намеренно: появится третий партнёр — он
    ''' появится и в фильтре сам, а зашитый пришлось бы не забыть дописать.
    '''
    ''' Считается по всей таблице, без учёта выбранных дат: иначе выбранный партнёр мог бы
    ''' исчезнуть из собственного списка, когда в периоде у него ни одного клика, и переключить
    ''' фильтр обратно стало бы нечем.
    ''' </summary>
    Private Sub LoadPartners(connection As SqlConnection)
        Dim sql As String =
            "SELECT partner, COUNT(*) AS cnt FROM " & HotelsDb.PartnerClicksTable &
            " GROUP BY partner ORDER BY COUNT(*) DESC"

        Using command As New SqlCommand(sql, connection)
            Using reader As SqlDataReader = command.ExecuteReader()
                While reader.Read()
                    Dim item As New PartnerOption()
                    Dim name As String = TextValue(reader("partner"))

                    If name = "" Then
                        item.Value = PartnerNoneValue
                        item.Label = "без партнёра"
                    Else
                        item.Value = name
                        item.Label = name
                    End If

                    item.Count = Convert.ToInt32(reader("cnt"))
                    Partners.Add(item)
                End While
            End Using
        End Using
    End Sub

    ''' <summary>Одна строка таблицы. NULL в базе — пустая строка здесь: в таблице на экране
    ''' разницы между NULL и пустым значением всё равно не видно.</summary>
    Private Shared Function ReadRow(reader As SqlDataReader) As PartnerClickRow
        Dim row As New PartnerClickRow()

        row.ClickId = Convert.ToInt64(reader("click_id"))
        row.ClickedAt = Convert.ToDateTime(reader("clicked_at"))
        row.PageUrl = TextValue(reader("page_url"))
        row.Partner = TextValue(reader("partner"))
        row.Place = TextValue(reader("place"))
        row.HotelName = TextValue(reader("hotel_name"))
        row.ClientIp = TextValue(reader("client_ip"))
        row.UserAgent = TextValue(reader("user_agent"))

        Return row
    End Function

    Private Shared Function TextValue(value As Object) As String
        If value Is Nothing OrElse IsDBNull(value) Then
            Return ""
        End If

        Return Convert.ToString(value)
    End Function

    ''' <summary>
    ''' Пускать ли этого посетителя. Сравнение точное, по строке: адрес у IPv4 записывается
    ''' однозначно, и городить разбор подсетей ради одного адреса незачем.
    ''' </summary>
    Private Function IsAllowedClient() As Boolean
        Dim account As AccountRow = Accounts.Current()

        If account Is Nothing Then
            Return False
        End If

        Dim email As String = ""

        If Not String.IsNullOrEmpty(account.Email) Then
            email = account.Email.Trim()
        End If

        Return String.Equals(email, OwnerEmail, StringComparison.OrdinalIgnoreCase)
    End Function

    ''' <summary>
    ''' Отказать в доступе. Не вошедшему — на страницу входа, вошедшему под другой почтой —
    ''' 404 без тела. Ровно так же на /stat и /charts.
    ''' </summary>
    Private Sub DenyAccess()
        If Accounts.Current() Is Nothing Then
            Response.Redirect("/login", True)
            Return
        End If

        Response.Clear()
        Response.StatusCode = 404
        Response.StatusDescription = "Not Found"
        Response.TrySkipIisCustomErrors = True
        Response.End()
    End Sub

    Protected Function Q(key As String) As String
        Dim value As String = Request.QueryString(key)

        If value Is Nothing Then
            Return ""
        End If

        Return value
    End Function

    Protected Function H(value As Object) As String
        Return HotelsFormat.H(value)
    End Function

    ''' <summary>Числа одинаково на любом сервере, не по культуре потока: пробел между
    ''' разрядами, запятая в дробной части — как на /stat.</summary>
    Private Shared ReadOnly NumberFormat As NumberFormatInfo = BuildNumberFormat()

    Private Shared Function BuildNumberFormat() As NumberFormatInfo
        Dim format As NumberFormatInfo = CType(CultureInfo.InvariantCulture.NumberFormat.Clone(), NumberFormatInfo)
        format.NumberGroupSeparator = " "
        format.NumberDecimalSeparator = ","
        Return format
    End Function

    Protected Function N(value As Integer) As String
        Return value.ToString("N0", NumberFormat)
    End Function

    ''' <summary>
    ''' Сколько кликов приходится на один адрес. Считается здесь, а не в запросе: это просто
    ''' деление двух уже полученных чисел.
    '''
    ''' С одним знаком после запятой: 1,0 и 1,4 — разные картины (во втором случае кто-то
    ''' кликает по нескольку раз), а округление до целого стёрло бы эту разницу.
    ''' </summary>
    Protected Function ClicksPerIp() As String
        If UniqueIps <= 0 Then
            Return "0"
        End If

        Return (CDbl(TotalRows) / CDbl(UniqueIps)).ToString("N1", NumberFormat)
    End Function

    ''' <summary>Число без разделителя разрядов — для атрибутов разметки (min, max, value
    ''' у поля ввода). N() ставит между разрядами пробел, и "1 000" браузер за число не
    ''' примет: поле станет пустым, а переход к странице перестанет работать.</summary>
    Protected Function PlainNumber(value As Integer) As String
        Return value.ToString(CultureInfo.InvariantCulture)
    End Function

    ''' <summary>
    ''' Московская зона. Ищется по имени, а не прибавлением трёх часов: прибавление считает,
    ''' что смещение никогда не изменится, а оно в России уже менялось — и в 2011-м, и в
    ''' 2014-м. Windows про это знает, и перевод остаётся верным и для старых записей.
    '''
    ''' Не нашлась (зона переименована, система не та) — работаем прибавлением трёх часов:
    ''' сейчас это и есть московское время, а падать на служебной странице из-за имени зоны
    ''' незачем. Поиск делается один раз: он лезет в реестр, и на каждую строку таблицы это
    ''' было бы расточительно.
    ''' </summary>
    Private Shared ReadOnly MoscowZone As TimeZoneInfo = FindMoscowZone()

    ''' <summary>Смещение на случай, когда зона не нашлась: Москва — UTC+3 с 2014 года.</summary>
    Private Const MoscowFallbackOffsetHours As Integer = 3

    Private Shared Function FindMoscowZone() As TimeZoneInfo
        Try
            Return TimeZoneInfo.FindSystemTimeZoneById("Russian Standard Time")
        Catch ex As Exception
            Return Nothing
        End Try
    End Function

    ''' <summary>UTC из базы — в московское. Kind помечаем явно: из SQL Server время приходит
    ''' без признака зоны, а ConvertTimeFromUtc на значении с Kind = Local бросает ошибку.</summary>
    Private Shared Function ToMoscow(value As DateTime) As DateTime
        Dim utc As DateTime = DateTime.SpecifyKind(value, DateTimeKind.Utc)

        If MoscowZone Is Nothing Then
            Return utc.AddHours(MoscowFallbackOffsetHours)
        End If

        Return TimeZoneInfo.ConvertTimeFromUtc(utc, MoscowZone)
    End Function

    ''' <summary>Московское время — обратно в UTC. Нужно для границ периода: в календаре
    ''' человек выбирает московские сутки, а в базе лежит UTC, и сравнивать надо с ним.</summary>
    Private Shared Function ToUtc(value As DateTime) As DateTime
        Dim local As DateTime = DateTime.SpecifyKind(value, DateTimeKind.Unspecified)

        If MoscowZone Is Nothing Then
            Return local.AddHours(-MoscowFallbackOffsetHours)
        End If

        Return TimeZoneInfo.ConvertTimeToUtc(local, MoscowZone)
    End Function

    ''' <summary>Время строки — московское. В базе оно хранится в UTC (его ставит
    ''' SYSUTCDATETIME при вставке), переводим только при показе: хранить лучше в UTC, а
    ''' смотреть удобнее в своём времени.
    '''
    ''' Важно при сверке с логами IIS на /stat: там время как раз UTC, то есть на три часа
    ''' меньше. Это не рассогласование, это разные шкалы у двух страниц.</summary>
    Protected Function Moment(value As DateTime) As String
        Return ToMoscow(value).ToString("dd.MM.yyyy HH:mm:ss", CultureInfo.InvariantCulture)
    End Function

    ''' <summary>Короткий вид длинного значения. Имя Shorten, а не Short: Short — это тип
    ''' VB, и функция с таким именем его затеняет.</summary>
    Protected Function Shorten(value As String, maxLength As Integer) As String
        If String.IsNullOrEmpty(value) Then
            Return ""
        End If

        If value.Length <= maxLength Then
            Return value
        End If

        Return value.Substring(0, maxLength) & "..."
    End Function

    ''' <summary>
    ''' Можно ли показать адрес страницы ссылкой.
    '''
    ''' Проверка не формальность: page_url приходит из Hit.ashx, а тот открыт всему свету —
    ''' прислать туда произвольный адрес может кто угодно. В тексте такое значение безопасно,
    ''' H() его экранирует, а вот в href адрес вида javascript:... был бы дырой ровно на той
    ''' странице, которую открывает владелец сайта. Поэтому ссылкой показываем только http и
    ''' https, всё остальное — обычным текстом.
    ''' </summary>
    Protected Function IsLinkable(url As String) As Boolean
        If String.IsNullOrEmpty(url) Then
            Return False
        End If

        Return url.StartsWith("http://", StringComparison.OrdinalIgnoreCase) OrElse
               url.StartsWith("https://", StringComparison.OrdinalIgnoreCase)
    End Function

    ''' <summary>
    ''' Один путь страницы: без схемы, домена, строки запроса и якоря. Вместо
    ''' https://www.hotel24.ru/moskva/1?utm_source=... в таблице видно /moskva/1.
    '''
    ''' Домен у всех строк один и занимает половину колонки, а строка запроса бывает длиннее
    ''' самого адреса — метки рекламных кампаний тянутся на сотню символов и к тому, какую
    ''' страницу смотрели, отношения не имеют. Читают колонку ради пути.
    '''
    ''' Отброшенное не теряется: полный адрес остаётся и в ссылке, и во всплывающей подсказке.
    ''' Это не придирка — строки с localhost:81 (проверки на тестовой копии) иначе стали бы
    ''' неотличимы от боевых, да и метку кампании иногда нужно увидеть.
    '''
    ''' Разбор вручную, без класса Uri: значение приходит из открытого обработчика, и New Uri
    ''' на мусоре бросает исключение, а падать на служебной странице из-за одной кривой строки
    ''' незачем.
    ''' </summary>
    Protected Function PagePath(url As String) As String
        If String.IsNullOrEmpty(url) Then
            Return ""
        End If

        Dim result As String = url
        Dim schemeAt As Integer = result.IndexOf("://", StringComparison.Ordinal)

        If schemeAt >= 0 Then
            Dim pathAt As Integer = result.IndexOf("/"c, schemeAt + 3)

            If pathAt < 0 Then
                Return "/"
            End If

            result = result.Substring(pathAt)
        End If

        Dim cutAt As Integer = result.IndexOfAny(New Char() {"?"c, "#"c})

        If cutAt = 0 Then
            Return "/"
        End If

        If cutAt > 0 Then
            result = result.Substring(0, cutAt)
        End If

        Return result
    End Function

    ''' <summary>
    ''' Адрес соседней страницы списка. Фильтры переносятся в него обязательно: без этого
    ''' "вперёд" со второй страницы отфильтрованной выборки возвращал бы к полному списку.
    ''' Даты в адрес идут как есть — они уже проверены разбором и состоят из цифр и дефисов, —
    ''' а имя партнёра кодируется: оно пришло снаружи и может содержать что угодно.
    ''' </summary>
    Protected Function PageLink(number As Integer) As String
        Dim url As String = "/clicks?page=" & number.ToString(CultureInfo.InvariantCulture)

        If FromIso <> "" Then
            url &= "&from=" & FromIso
        End If

        If ToIso <> "" Then
            url &= "&to=" & ToIso
        End If

        If PartnerFilter <> "" Then
            url &= "&partner=" & HttpUtility.UrlEncode(PartnerFilter)
        End If

        If HoursFilter > 0 Then
            url &= "&hours=" & HoursFilter.ToString(CultureInfo.InvariantCulture)
        End If

        Return url
    End Function

    ''' <summary>
    ''' Адрес кнопки быстрой выборки. Партнёр в ней сохраняется, даты — нет: кнопка и выбирает
    ''' период, оставлять рядом с ней старые даты значило бы оставить противоречие.
    ''' </summary>
    Protected Function QuickLink(hours As Integer) As String
        Dim url As String = "/clicks"

        If hours > 0 Then
            url &= "?hours=" & hours.ToString(CultureInfo.InvariantCulture)

            If PartnerFilter <> "" Then
                url &= "&partner=" & HttpUtility.UrlEncode(PartnerFilter)
            End If
        ElseIf PartnerFilter <> "" Then
            url &= "?partner=" & HttpUtility.UrlEncode(PartnerFilter)
        End If

        Return url
    End Function

    ''' <summary>Выбрана ли сейчас эта быстрая выборка — чтобы подсветить её кнопку.</summary>
    Protected Function IsQuick(hours As Integer) As Boolean
        If hours = 0 Then
            Return HoursFilter = 0 AndAlso FromIso = "" AndAlso ToIso = ""
        End If

        Return HoursFilter = hours
    End Function

    ''' <summary>Номер первой строки страницы в общем списке — для подписи "строки X-Y".</summary>
    Protected Function FirstRowNumber() As Integer
        If Rows.Count = 0 Then
            Return 0
        End If

        Return (PageNumber - 1) * RowsPerPage + 1
    End Function

    Protected Function LastRowNumber() As Integer
        If Rows.Count = 0 Then
            Return 0
        End If

        Return (PageNumber - 1) * RowsPerPage + Rows.Count
    End Function
End Class

''' <summary>Партнёр в выпадающем списке фильтра: значение для адреса, подпись и сколько
''' у него кликов.</summary>
Public Class PartnerOption
    Public Value As String = ""
    Public Label As String = ""
    Public Count As Integer
End Class

''' <summary>Строка таблицы PartnerClicks в том виде, в каком её показывает страница.</summary>
Public Class PartnerClickRow
    Public ClickId As Long
    Public ClickedAt As DateTime
    Public PageUrl As String = ""
    Public Partner As String = ""
    Public Place As String = ""
    Public HotelName As String = ""

    Public ClientIp As String = ""
    Public UserAgent As String = ""
End Class
