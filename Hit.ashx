<%@ WebHandler Language="VB" Class="HitHandler" %>

Imports System
Imports System.Configuration
Imports System.Data
Imports System.Data.SqlClient
Imports System.Globalization
Imports System.Threading
Imports System.Web
Imports HotelsApp

''' <summary>
''' Запись ухода к партнёру в свою базу: один клик по карточке — одна строка в
''' dbo.PartnerClicks (таблицу создаёт partner_clicks_table.sql).
'''
''' Вызывается из reachPartnerOutboundGoal в footer.js — той же функции, что отправляет
''' цель Метрики и событие partner_click в GA4. Поэтому точки вызова уже все: карточки
''' лендинга и поиска, карточки и балун карты, кнопки на странице гостиницы, кнопка
''' "Найти рейсы".
'''
''' Зачем своя таблица, если есть GA4 и Метрика: в них нет наших заказов. Эту таблицу
''' можно соединить с отчётом о заказах, который /stat забирает из API Яндекс
''' Путешествий, и получить конверсию "клик -> заказ" по страницам.
'''
''' ЧЕТЫРЕ РЕШЕНИЯ, которые здесь важны:
'''
''' 1. Ответ отдаётся СРАЗУ (204, без тела), вставка идёт на фоновом потоке. Человек в
'''    этот момент уходит на сайт партнёра, и заставлять его ждать нашу базу нельзя:
'''    медленная вставка стала бы задержкой перехода.
'''
''' 2. Все значения из запроса читаются ДО того, как задание уходит в пул потоков. На
'''    фоновом потоке HttpContext уже недоступен — обращение к context.Request оттуда
'''    даёт NullReferenceException в лучшем случае и чужие данные в худшем.
'''
''' 3. Тело фонового задания целиком в Try. Необработанное исключение на потоке из пула
'''    в .NET роняет весь рабочий процесс — то же правило, что у RefreshHomeCaches и
'''    HostNameLookupCompleted в Global.asax.
'''
''' 4. Ошибка вставки НЕ ломает переход: клик для нас важен, но не важнее того, чтобы
'''    человек дошёл до партнёра. Поэтому ответ всегда 204, а ошибка уходит в Trace.
'''    Чтобы её всё-таки увидеть, есть Hit.ashx?debug=1 — он делает вставку синхронно
'''    и возвращает текст ошибки. Этим же проверяется, выдано ли учётной записи право
'''    INSERT: до этой таблицы приложение в базу не писало вообще.
'''
''' Защита. Отдельной нет: обработчик закрыт общим ограничением в пять запросов в
''' секунду с адреса (Global.asax) и принимает только POST. Подделать клик можно —
''' поэтому и хранится client_ip: мусор из таблицы потом удаляется по адресу.
''' </summary>
Public Class HitHandler
    Implements IHttpHandler

    ''' <summary>Длины, по которым обрезаются значения. Те же, что у колонок в
    ''' partner_clicks_table.sql — обрезаем здесь, чтобы вставка не падала на слишком
    ''' длинном значении.</summary>
    Private Const MaxUrlLength As Integer = 300
    Private Const MaxNameLength As Integer = 200
    Private Const MaxAgentLength As Integer = 400
    Private Const MaxShortLength As Integer = 32

    ''' <summary>Длина колонки account_id (add_partnerclicks_account.sql). Там лежит ключ
    ''' записи из dbo.AspNetUsers — Guid строкой.</summary>
    Private Const MaxAccountLength As Integer = 128

    ''' <summary>Полное имя таблицы — одно на всех, в HotelsDb.PartnerClicksTable: сюда
    ''' пишет этот обработчик, отсюда читает Clicks.aspx, и расходиться им незачем.
    ''' Имя полное, с базой ([z217499].[dbo].[PartnerClicks]), потому что строка подключения
    ''' к базе не привязана — весь код сайта называет таблицы так же.
    ''' Сменить базу = поправить ту константу и USE в partner_clicks_table.sql.</summary>
    Private Const ClicksTable As String = HotelsDb.PartnerClicksTable

    ''' <summary>Адрес страницы, который подставляется в режиме отладки, когда параметр
    ''' u не передан. Нужен, чтобы Hit.ashx?debug=1 работал без единого параметра: смысл
    ''' отладки — проверить подключение, таблицу и право INSERT, а не обязательность u.
    ''' Отладочные строки потом видно и легко убрать:
    ''' DELETE FROM [z217499].[dbo].[PartnerClicks] WHERE page_url = '/hit-debug';</summary>
    Private Const DebugPageUrl As String = "/hit-debug"

    ''' <summary>Валюта отдельно: колонка varchar(8), и обрезка по 32 привела бы к
    ''' ошибке вставки на значении длиннее восьми символов.</summary>
    Private Const MaxCurrencyLength As Integer = 8

    Public Sub ProcessRequest(context As HttpContext) Implements IHttpHandler.ProcessRequest
        Dim debugMode As Boolean = (context.Request.QueryString("debug") = "1")

        ' Только POST. sendBeacon всегда POST, а запрет GET заодно отсекает случайные
        ' переходы по адресу обработчика из браузера и обходчиков по ссылкам.
        ' В режиме отладки GET разрешён: иначе проверить вставку из браузера нечем.
        '
        ' ВАЖНО про адрес вызова. Обращаться сюда надо строго как /hit.ashx, в нижнем
        ' регистре, хотя файл называется Hit.ashx. Правило Lowercase_urls в web.config
        ' отдаёт на адрес с заглавной буквой 301 на тот же адрес строчными, а браузер
        ' после 301 повторяет запрос методом GET — POST теряется, и сюда приходит GET,
        ' который и получает 405. Так оно и было в первой версии footer.js.
        If Not debugMode AndAlso Not String.Equals(context.Request.HttpMethod, "POST", StringComparison.OrdinalIgnoreCase) Then
            context.Response.StatusCode = 405
            context.Response.ContentType = "text/plain"
            context.Response.Write("POST only.")
            Return
        End If

        ' --- Решение 2: всё читаем здесь, на потоке запроса ---
        Dim pageUrl As String = Cut(Field(context, "u"), MaxUrlLength)
        Dim partner As String = Cut(Field(context, "p"), MaxShortLength)
        Dim place As String = Cut(Field(context, "pl"), MaxShortLength)
        ' Признак «клик со страницы-лендинга»: sendPartnerClickHit в footer.js добавляет
        ' ld=1, когда на странице есть #ajaxRegion[data-landing-region]. По нему в
        ' sc-substatus ставится 701 (см. ниже, перед ответом 204). Пусто — не лендинг.
        Dim landing As String = Cut(Field(context, "ld"), 8)
        Dim hotelName As String = Cut(Field(context, "h"), MaxNameLength)
        Dim currency As String = Cut(Field(context, "c"), MaxCurrencyLength)
        Dim priceText As String = Field(context, "pr")
        Dim clientIp As String = Cut(ReadClientIp(context), 64)
        Dim userAgent As String = Cut(context.Request.UserAgent, MaxAgentLength)

        ' Кто ушёл, если он вошёл. Читается ЗДЕСЬ, на потоке запроса, по тому же правилу,
        ' что и всё остальное (решение 2): на фоновом потоке HttpContext уже недоступен.
        ' Разбор одной подписанной cookie, без обращения к базе.
        Dim accountId As String = ""
        Dim visitor As AccountRow = Accounts.Current()

        If visitor IsNot Nothing Then
            accountId = Cut(visitor.Id, MaxAccountLength)
        End If

        ' Без адреса страницы строка бессмысленна — это единственное обязательное поле.
        ' Обычный запрос без него просто молча отбрасываем: это либо обходчик, либо
        ' ошибка в вызове, и 204 здесь честнее ошибки.
        ' В отладке — наоборот, подставляем адрес сами (DebugPageUrl): проверяется
        ' подключение к базе, а не умение передать параметр.
        If String.IsNullOrEmpty(pageUrl) Then
            If Not debugMode Then
                context.Response.StatusCode = 204
                Return
            End If

            pageUrl = DebugPageUrl
        End If

        Dim price As Object = ParsePrice(priceText)

        If debugMode Then
            ' Синхронно и с текстом ошибки — этим проверяется и строка подключения, и
            ' наличие таблицы, и право INSERT.
            context.Response.ContentType = "text/plain; charset=utf-8"
            context.Response.ContentEncoding = New System.Text.UTF8Encoding(False)

            context.Response.Write("Таблица: " & ClicksTable & vbCrLf)

            Try
                Insert(pageUrl, partner, place, hotelName, price, currency, clientIp, userAgent, accountId)
                context.Response.Write("Вставка выполнена." & vbCrLf)
            Catch ex As Exception
                context.Response.Write("Вставка не удалась: " & ex.Message & vbCrLf)
            End Try

            context.Response.Write("page_url  = " & If(pageUrl, "") & vbCrLf)
            context.Response.Write("partner   = " & If(partner, "") & vbCrLf)
            context.Response.Write("place     = " & If(place, "") & vbCrLf)
            context.Response.Write("hotel     = " & If(hotelName, "") & vbCrLf)
            context.Response.Write("price     = " & If(priceText, "") & vbCrLf)
            context.Response.Write("currency  = " & If(currency, "") & vbCrLf)
            context.Response.Write("client_ip = " & If(clientIp, "") & vbCrLf)
            context.Response.Write("account   = " & If(accountId.Length > 0, accountId, "не вошёл") & vbCrLf)
            context.Response.Write("колонка account_id в таблице: " &
                                   If(RecentViews.AccountColumnExists(), "есть", "нет (см. add_partnerclicks_account.sql)") & vbCrLf)
            Return
        End If

        ' --- Решение 1: отвечаем сразу, пишем в фоне ---
        ThreadPool.QueueUserWorkItem(Sub(state)
                                         ' --- Решение 3: тело целиком в Try ---
                                         Try
                                             Insert(pageUrl, partner, place, hotelName, price, currency, clientIp, userAgent, accountId)
                                         Catch ex As Exception
                                             ' --- Решение 4: ошибка не ломает переход ---
                                             System.Diagnostics.Trace.WriteLine("PartnerClicks insert error: " & ex.Message)
                                         End Try
                                     End Sub)

        context.Response.StatusCode = 204

        ' Маркировка клика в журнале IIS: подсостояние ответа (sc-substatus) — числовой
        ' признак, по которому запрос /hit.ashx находится в W3C-журнале, ведь тело POST
        ' туда не попадает. 701 — клик по карточке на лендинге (pl=card и ld=1 — страница
        ' с #ajaxRegion[data-landing-region], см. sendPartnerClickHit в footer.js),
        ' 702 — прочие партнёрские переходы. 9 не занимать: им помечена капча-заглушка
        ' (200 + sc-substatus=9, см. RespondChallenge в Global.asax).
        If String.Equals(place, "card", StringComparison.OrdinalIgnoreCase) AndAlso landing = "1" Then
            context.Response.SubStatusCode = 701
        Else
            context.Response.SubStatusCode = 702
        End If
    End Sub

    ''' <summary>
    ''' Сама вставка. Одна команда, без SELECT: обработчик публичный, и чем он дешевле,
    ''' тем безопаснее. Таблица названа полностью (см. ClicksTable), чтобы вставка не
    ''' зависела от базы по умолчанию у учётной записи.
    ''' </summary>
    Private Shared Sub Insert(pageUrl As String, partner As String, place As String,
                              hotelName As String, price As Object, currency As String,
                              clientIp As String, userAgent As String, accountId As String)
        Dim connectionString As String =
            ConfigurationManager.ConnectionStrings(HotelsDb.ConnectionStringName).ConnectionString

        ' Колонку account_id добавляет отдельный скрипт (add_partnerclicks_account.sql), и
        ' накатить его могли ещё не успеть. Спрашиваем базу, есть ли колонка, и собираем
        ' запрос по ответу: иначе учёт уходов, работающий с августа, сломался бы до самого
        ' накатывания. Ответ запоминается на десять минут (RecentViews.AccountColumnExists).
        Dim withAccount As Boolean = accountId.Length > 0 AndAlso RecentViews.AccountColumnExists()
        Dim columns As String = "(clicked_at, page_url, partner, place, hotel_name, hotel_price, currency, client_ip, user_agent"
        Dim values As String = "VALUES (SYSUTCDATETIME(), @url, @partner, @place, @hotel, @price, @currency, @ip, @agent"

        If withAccount Then
            columns &= ", account_id"
            values &= ", @account"
        End If

        Using connection As New SqlConnection(connectionString)
            Using command As New SqlCommand(
                "INSERT INTO " & ClicksTable & " " & columns & ") " & values & ")",
                connection)

                If withAccount Then
                    command.Parameters.Add("@account", SqlDbType.NVarChar, MaxAccountLength).Value = accountId
                End If

                command.Parameters.Add("@url", SqlDbType.NVarChar, MaxUrlLength).Value = pageUrl
                command.Parameters.Add("@partner", SqlDbType.VarChar, MaxShortLength).Value = DbValue(partner)
                command.Parameters.Add("@place", SqlDbType.VarChar, MaxShortLength).Value = DbValue(place)
                command.Parameters.Add("@hotel", SqlDbType.NVarChar, MaxNameLength).Value = DbValue(hotelName)
                Dim priceParam As SqlParameter = command.Parameters.Add("@price", SqlDbType.Decimal)
                priceParam.Precision = 18
                priceParam.Scale = 2
                priceParam.Value = If(price Is Nothing, DBNull.Value, price)
                command.Parameters.Add("@currency", SqlDbType.VarChar, MaxCurrencyLength).Value = DbValue(currency)
                command.Parameters.Add("@ip", SqlDbType.VarChar, 64).Value = DbValue(clientIp)
                command.Parameters.Add("@agent", SqlDbType.NVarChar, MaxAgentLength).Value = DbValue(userAgent)

                connection.Open()
                command.ExecuteNonQuery()
            End Using
        End Using
    End Sub

    ''' <summary>Значение поля: сначала из тела запроса (его присылает sendBeacon), потом
    ''' из строки запроса — так работает и отладочный GET.</summary>
    Private Shared Function Field(context As HttpContext, name As String) As String
        Dim value As String = context.Request.Form(name)

        If String.IsNullOrEmpty(value) Then
            value = context.Request.QueryString(name)
        End If

        If value Is Nothing Then
            Return Nothing
        End If

        Return value.Trim()
    End Function

    ''' <summary>Обрезка под длину колонки.</summary>
    Private Shared Function Cut(value As String, maxLength As Integer) As String
        If String.IsNullOrEmpty(value) Then
            Return Nothing
        End If

        If value.Length <= maxLength Then
            Return value
        End If

        Return value.Substring(0, maxLength)
    End Function

    ''' <summary>Пустую строку отдаём как DBNull: в таблице пусто и NULL — не одно и то
    ''' же, и считать потом удобнее по NULL.
    ''' 
    ''' Имя DbValue, а НЕ Nullable: Nullable — это тип .NET (System.Nullable), и функция
    ''' с таким именем его затеняет. При Option Strict Off это компилируется и потом
    ''' стреляет в неожиданном месте.</summary>
    Private Shared Function DbValue(value As String) As Object
        If String.IsNullOrEmpty(value) Then
            Return DBNull.Value
        End If

        Return value
    End Function

    ''' <summary>
    ''' Цена числом. Разделитель только точка и только InvariantCulture: значение
    ''' приходит из JavaScript, а он форматирует числа именно так, независимо от
    ''' языка браузера. Не разобралось — пишем NULL, а не ноль: ноль был бы ложью.
    ''' </summary>
    Private Shared Function ParsePrice(value As String) As Object
        If String.IsNullOrEmpty(value) Then
            Return Nothing
        End If

        Dim parsed As Decimal

        If Decimal.TryParse(value.Replace(",", "."), NumberStyles.Float,
                            CultureInfo.InvariantCulture, parsed) Then
            Return parsed
        End If

        Return Nothing
    End Function

    ''' <summary>
    ''' Адрес посетителя. Повторяет GetClientIp из Global.asax, и это осознанно: та —
    ''' метод класса приложения, из обработчика она не видна. Правите здесь — поправьте
    ''' и там.
    ''' Имя именно ReadClientIp, а не ClientIp: VB не различает регистр, и рядом есть
    ''' переменная clientIp. Пока функция звалась ClientIp, компилятор читал вызов
    ''' ClientIp(context) как обращение к символу строки по номеру и падал с BC30311
    ''' ("невозможно преобразовать HttpContext в Integer").
    ''' </summary>
    Private Shared Function ReadClientIp(context As HttpContext) As String
        Dim ip As String = context.Request.ServerVariables("HTTP_X_FORWARDED_FOR")

        If String.IsNullOrEmpty(ip) Then
            Return context.Request.UserHostAddress
        End If

        Return ip.Split(","c)(0).Trim()
    End Function

    Public ReadOnly Property IsReusable As Boolean Implements IHttpHandler.IsReusable
        Get
            Return False
        End Get
    End Property
End Class
