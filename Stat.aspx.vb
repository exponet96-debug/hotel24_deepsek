Imports System
Imports System.Collections.Generic
Imports System.Configuration
Imports System.Data
Imports System.Data.SqlClient
Imports System.Globalization
Imports System.Linq
Imports System.Text
Imports System.Threading.Tasks
Imports System.Web
Imports HotelsApp

''' <summary>
''' Страница статистики по заказам партнёрской программы Яндекс Путешествий: /stat.
'''
''' Заказы — отчёт reports/orders/by_created_date (см.
''' YandexTravelClient.FetchOrdersByCreatedDate). Уникальные переходы — PartnerClicks.
''' Каждый заход запрашивает оба источника заново за выбранный период.
'''
''' Доступ — только учётной записи владельца (OwnerEmail, сейчас hotel24@yandex.ru).
''' Ограничения по IP больше нет: владелец заходит с разных мест, а список адресов надо
''' было обновлять после каждой смены провайдера или VPN.
'''
''' Вошедшему под другим адресом отдаётся 404 без тела: не "403 Forbidden", потому что
''' отказ подтвердил бы, что по этому адресу что-то есть, а 404 не говорит ничего. Тому,
''' кто не вошёл вовсе, — переход на страницу входа: он не знает, что страница есть, а
''' после входа вернётся сюда же.
'''
''' Защита нужна по делу: на странице суммы заказов, вознаграждение, названия гостиниц и
''' номера заказов, а в режиме отладки — ещё и сырой ответ партнёрского API.
'''
''' Счётчиков на странице нет намеренно: ни Метрики, ни GA. Это служебная страница для одного
''' человека, и считать её посещения незачем. По той же причине нет и общего подвала сайта —
''' счётчики живут в нём.
''' </summary>
Public Class StatPage
    Inherits System.Web.UI.Page

    ''' <summary>
    ''' Почта единственной учётной записи, которой открыта страница.
    ''' </summary>
    Private Const OwnerEmail As String = "hotel24@yandex.ru"

    ''' <summary>
    ''' Адреса владельца. На допуск к странице они больше НЕ влияют (см. IsAllowedClient),
    ''' но нужны отчёту за последний час: IisLogReader.BuildLastHour не считает заходы с
    ''' этих адресов, чтобы собственные проверки владельца не попадали в статистику.
    '''
    ''' Список общий с Global.asax (HotelsApp.OwnerAccess.Ips): он же выключает защитные
    ''' правила, и дописывать новый адрес нужно ровно в одном месте.
    ''' </summary>
    Private Shared ReadOnly OwnerIps As String() = OwnerAccess.Ips

    ''' <summary>Сколько заказов просим у API за один запрос.</summary>
    Private Const ApiPageSize As Integer = 100

    ''' <summary>
    ''' Сколько страниц отчёта забираем максимум. Потолок нужен: без него период в год на
    ''' активном аккаунте превратился бы в десятки запросов подряд и минуту ожидания.
    ''' </summary>
    Private Const MaxApiPages As Integer = 20

    ''' <summary>Период по умолчанию, если в адресе дат нет.</summary>
    Private Const DefaultDays As Integer = 30

    ''' <summary>
    ''' Сколько строк показывать на одной странице таблицы. Одно число на всю страницу:
    ''' раньше у каждой таблицы был свой потолок (25, 30, 50, 100) и показывались они все
    ''' разом — страница выходила на несколько экранов, а до нижних таблиц никто не
    ''' доходил. Теперь показывается одна выбранная таблица и по десять строк с листалкой.
    ''' </summary>
    Protected Const RowsPerPage As Integer = 10

    ''' <summary>Какая таблица открыта (?t=). Пусто — первая в списке раздела.</summary>
    Protected TableKey As String = ""

    ''' <summary>Страница листалки (?p=), начиная с единицы.</summary>
    Protected PageNumber As Integer = 1

    ''' <summary>
    ''' Отбор по коду ответа (?st=). Пусто — все коды.
    '''
    ''' Действует на ВЕСЬ свод логов, а не только на показанную таблицу: отбор делается при
    ''' разборе строк лога, поэтому плитки сверху считают те же строки. Иначе на странице
    ''' оказались бы числа, посчитанные по разным наборам, и сравнивать их стало бы нельзя.
    ''' </summary>
    Protected StatusFilter As String = ""

    ''' <summary>Сколько строк в выбранной таблице всего — заполняет Slice.</summary>
    Protected TotalRows As Integer = 0

    ''' <summary>Сколько страниц в выбранной таблице — заполняет Slice.</summary>
    Protected TotalPages As Integer = 1

    ''' <summary>
    ''' Коды ответа для кнопок отбора. 5xx записью в одну строку: перечислять 500, 502, 503
    ''' поодиночке пришлось бы без конца, а разбирается такая запись в IisLogReader
    ''' (StatusMatches), который сравнивает её по первому знаку.
    ''' </summary>
    Protected Shared ReadOnly StatusChoices As String() = {"200", "301", "302", "403", "404", "5xx"}

    Protected ErrorMessage As String = ""
    Protected ResolvedOrders As New List(Of YandexOrder)
    Protected DateFromIso As String = ""
    Protected DateToIso As String = ""
    Protected PlatformFilter As String = ""
    Protected PlatformChoices As New List(Of String)
    Protected OrdersBeforePlatformFilter As Integer = 0

    ''' <summary>Отбор заказов по «метке» (YandexOrder.AffiliateVid, колонка «Метка» в
    ''' таблице заказов). Решение владельца 25.12.2026: поиск по подстроке и выборка
    ''' из списка меток за выбранный период. См. ApplyLabelFilter.</summary>
    Protected LabelFilter As String = ""
    Protected LabelChoices As New List(Of String)
    Protected OrdersBeforeLabelFilter As Integer = 0

    Protected Class ConversionDayRow
        Public Property DayUtc As DateTime
        Public Property Orders As Integer = 0
        Public Property UniqueTransitions As Integer = 0
        Public Property Conversion As Nullable(Of Double) = Nothing
    End Class

    Protected ConversionDays As New List(Of ConversionDayRow)

    ''' <summary>Сколько разных IP ушло к партнёру за тот же период, что и заказы.</summary>
    Protected UniquePartnerTransitions As Integer = 0

    ''' <summary>Ошибка чтения переходов не должна скрывать уже полученные заказы.</summary>
    Protected PartnerTransitionsError As String = ""

    ''' <summary>
    ''' Открытия карточки гостиницы по часам московского времени: 24 числа, индекс — час.
    ''' Считается по своей таблице (dbo.PartnerClicks, place = 'card_open'), куда пишет
    ''' Hit.ashx: из Метрики эти данные не забрать — токена её API у сайта нет.
    ''' </summary>
    Protected CardOpenHours As Integer() = New Integer(23) {}

    ''' <summary>Всего открытий карточки за период — для подписи и проверки «пусто/не пусто».</summary>
    Protected CardOpensTotal As Integer = 0

    ''' <summary>Ошибка чтения открытий карточки: заказы и конверсия от неё не страдают.</summary>
    Protected CardOpensError As String = ""

    ''' <summary>True — API отдал ровно столько, сколько мы согласились забрать: часть заказов
    ''' за период могла не поместиться, и заказы, суммы и конверсия ниже неполные.</summary>
    Protected HitPageLimit As Boolean = False

    ''' <summary>True — дату "по" пришлось сдвинуть на день вперёд, см. ResolveDates.</summary>
    Protected DateToShifted As Boolean = False

    ''' <summary>
    ''' Выбранный день, когда в форме стоит одна и та же дата. "" — обычный период.
    ''' Отчёт при этом запрашивается за два дня (иначе API отвечает ошибкой), а лишнее
    ''' отсекается уже у нас, см. KeepSelectedDayOnly.
    ''' </summary>
    Protected SingleDayIso As String = ""

    ''' <summary>Сколько заказов пришло от API до отсечения лишнего дня. См. SingleDayIso.</summary>
    Protected FetchedBeforeDayFilter As Integer = 0

    ''' <summary>
    ''' Что ушло в Яндекс и что он ответил — показывается только при ?debug=1. Нужно, когда
    ''' отчёт приходит пустым и непонятно, чья это пустота: периода, запроса или ответа.
    ''' Токена здесь нет: он уходит заголовком, а не в адресе.
    ''' </summary>
    Protected DebugRequestUrl As String = ""
    Protected DebugRawResponse As String = ""

    ''' <summary>Даты создания первых заказов — чтобы видеть, в каком виде приходит created_at.</summary>
    Protected DebugCreatedSample As String = ""

    ''' <summary>True — за один день ничего не нашлось, и период пришлось расширить. См.
    ''' WidenSingleDayIfEmpty.</summary>
    Protected WidenedForSingleDay As Boolean = False

    Protected Sub Page_Load(sender As Object, e As EventArgs) Handles Me.Load
        If Not IsAllowedClient() Then
            DenyAccess()
            Return
        End If

        ' Раздел проверки позиции (?view=position): поход на чужой сервер, поэтому тоже
        ' только по кнопке. HTTP, base64 и разбор XML живут в процедуре, здесь — форма
        ' и показ результата.
        If IsPositionView() Then
            LoadPosition()
            Return
        End If

        ' Раздел Вебмастера (?view=webmaster) спрашивает Яндекс, и только по кнопке:
        ' см. LoadWebmaster.
        If IsWebmasterView() Then
            ResolveTable()
            LoadWebmaster()
            Return
        End If

        ' Раздел посетителей (?view=members) читает только свою таблицу: ни отчёт партнёра,
        ' ни логи сервера к учётным записям отношения не имеют.
        If IsMembersView() Then
            ResolveTable()
            LoadMembers()
            Return
        End If

        ' Раздел логов живёт на той же странице (?view=logs) и за заказами в API не ходит:
        ' это другой источник и другой вопрос, а лишний запрос к партнёру ради страницы,
        ' которая его не показывает, — просто трата.
        If IsLogsView() Then
            ResolveLogDay()
            ResolveTable()
            LogStats = IisLogReader.Build(LogDayUtc, LogDaysBack, LogWithStatic, StatusFilter)

            ' Свой адрес в свод за час не попадает: смотреть в нём на себя бессмысленно.
            ' Список берётся тот же, по которому пускают на страницу, — второго списка
            ' своих адресов заводить незачем.
            HourStats = IisLogReader.BuildLastHour(OwnerIps)
            Return
        End If

        ' Раздел «Яндекс-бот» (?view=yandexbot): свой свод из журналов IIS, без заказов.
        If IsYandexBotView() Then
            LoadYandexBot()
            Return
        End If

        ResolveTable()
        ResolveDates()
        LoadOrders(DateFromIso, DateToIso)
        WidenSingleDayIfEmpty()
        KeepSelectedDayOnly()
        ApplyPlatformFilter()
        ApplyLabelFilter()
        LoadUniquePartnerTransitions()

        ' Открытия карточки по часам — та же таблица, что и у переходов, но другой place.
        ' Отдельным вызовом: свои ошибки, свой период чтения, и падать вместе с конверсией
        ' этим цифрам незачем.
        LoadCardOpenHours()
    End Sub

    ''' <summary>Открыт раздел логов сервера, а не заказов.</summary>
    Protected Function IsLogsView() As Boolean
        Return String.Equals(Q("view"), "logs", StringComparison.OrdinalIgnoreCase)
    End Function

    ' =====================================================================
    '  Раздел «Посетители» (?view=members): учётные записи сайта
    ' =====================================================================

    ''' <summary>Открыт раздел посетителей, а не заказов и не логов.</summary>
    Protected Function IsMembersView() As Boolean
        Return String.Equals(Q("view"), "members", StringComparison.OrdinalIgnoreCase)
    End Function

    ''' <summary>Одна учётная запись в таблице раздела.</summary>
    Protected Class MemberRow
        Public Property Id As String = ""
        Public Property UserName As String = ""
        Public Property Email As String = ""
        Public Property EmailConfirmed As Boolean = False

        ''' <summary>До какого времени запрет входа, словами. "" — запрета нет.</summary>
        Public Property LockedUntil As String = ""

        ''' <summary>Чем вошёл извне ("Yandex") или "" — только почтой и паролем.</summary>
        Public Property ExternalProvider As String = ""

        Public Property FavoritesCount As Integer = 0
        Public Property ChatCount As Integer = 0

        ''' <summary>Последний след человека в наших таблицах. MinValue — следов нет.</summary>
        Public Property LastSeenUtc As DateTime = DateTime.MinValue
    End Class

    ''' <summary>Записи показанной страницы. Заполняет LoadMembers.</summary>
    Protected Members As New List(Of MemberRow)

    ''' <summary>Сколько записей с подтверждённой почтой — по всей таблице, не по странице.</summary>
    Protected MembersConfirmed As Integer = 0

    ''' <summary>Сколько записей со внешним входом и сколько с избранным — по всей таблице.</summary>
    Protected MembersWithExternal As Integer = 0
    Protected MembersWithFavorites As Integer = 0

    ''' <summary>
    ''' Чего недосчитали: таблицы-спутники (избранное, вопросы помощнику, внешние входы)
    ''' накатываются отдельными скриптами и могут не существовать. Тогда свои столбцы
    ''' остаются пустыми, и об этом надо сказать прямо, а не показывать нули как правду.
    ''' </summary>
    Protected MembersMissing As New List(Of String)

    ''' <summary>
    ''' Учётные записи посетителей страницами по RowsPerPage.
    '''
    ''' Источник — та же готовая таблица AspNetUsers, с которой работает App_Code/Accounts.vb,
    ''' и колонки берутся ровно те, которые читает она: Id, UserName, Email, EmailConfirmed,
    ''' LockoutEnd. Ни одной колонки сверх стандартной схемы Identity здесь не придумано —
    ''' проверить догадку о схеме этой таблице нечем, кроме /register?diag=1.
    '''
    ''' Отсюда и порядок строк: ПО ПОЧТЕ, а не «новые сверху». Даты регистрации в стандартной
    ''' схеме нет вовсе, а ключ там — Guid строкой, и сортировка по нему не значит ничего.
    ''' Когда человек последний раз что-то делал, видно в столбце «последний след»: он
    ''' считается по нашим собственным таблицам, где время есть.
    '''
    ''' Нумерация через ROW_NUMBER, а не OFFSET/FETCH — по той же причине, что на /clicks:
    ''' вторая требует SQL Server 2012 и новее, а версия сервера из кода не видна.
    ''' </summary>
    Private Sub LoadMembers()
        Dim settings As ConnectionStringSettings = ConfigurationManager.ConnectionStrings(HotelsDb.ConnectionStringName)

        If settings Is Nothing Then
            ErrorMessage = "В web.config не найдена строка подключения с именем " & HotelsDb.ConnectionStringName & "."
            Return
        End If

        Try
            Using connection As New SqlConnection(settings.ConnectionString)
                connection.Open()

                ' Оба числа одним запросом: иначе они считались бы по двум разным снимкам
                ' таблицы и в редком случае (регистрация между запросами) не сошлись бы.
                Using totals As New SqlCommand(
                    "SELECT COUNT(*), SUM(CASE WHEN [EmailConfirmed] = 1 THEN 1 ELSE 0 END) FROM " &
                    HotelsDb.AspNetUsersTable, connection)

                    Using reader As SqlDataReader = totals.ExecuteReader()
                        If reader.Read() Then
                            TotalRows = Convert.ToInt32(reader.GetValue(0))

                            Dim confirmed As Object = reader.GetValue(1)

                            If confirmed IsNot Nothing AndAlso Not TypeOf confirmed Is DBNull Then
                                MembersConfirmed = Convert.ToInt32(confirmed)
                            End If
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
                    "SELECT [Id],[UserName],[Email],[EmailConfirmed],[LockoutEnd] FROM (" &
                    "SELECT ROW_NUMBER() OVER (ORDER BY [Email],[Id]) AS rn," &
                    "[Id],[UserName],[Email],[EmailConfirmed],[LockoutEnd] FROM " &
                    HotelsDb.AspNetUsersTable & ") AS numbered " &
                    "WHERE rn > @skip AND rn <= @last ORDER BY rn"

                Using command As New SqlCommand(sql, connection)
                    Dim skip As Integer = (PageNumber - 1) * RowsPerPage
                    command.Parameters.Add("@skip", SqlDbType.Int).Value = skip
                    command.Parameters.Add("@last", SqlDbType.Int).Value = skip + RowsPerPage

                    Using reader As SqlDataReader = command.ExecuteReader()
                        While reader.Read()
                            Members.Add(ReadMember(reader))
                        End While
                    End Using
                End Using

                AddMemberExternalLogins(connection)
                AddMemberCounts(connection, HotelsDb.FavoritesTable, "added_at", False)
                AddMemberCounts(connection, HotelsDb.ChatRequestsTable, "created_at", True)
            End Using
        Catch ex As Exception
            ErrorMessage = "Не удалось прочитать учётные записи: " & ex.Message
        End Try
    End Sub

    ''' <summary>
    ''' Одна строка выборки в запись. Разбор LockoutEnd повторяет Accounts.ReadRow, и
    ''' повторяет намеренно: тип этой колонки нам не подтверждён, поэтому читаются оба
    ''' возможных, а третий не читается вовсе — «запрета нет» безопаснее догадки.
    ''' </summary>
    Private Function ReadMember(reader As SqlDataReader) As MemberRow
        Dim row As New MemberRow()

        row.Id = TextOfValue(reader.GetValue(0))
        row.UserName = TextOfValue(reader.GetValue(1))
        row.Email = TextOfValue(reader.GetValue(2))

        Dim confirmed As Object = reader.GetValue(3)

        If confirmed IsNot Nothing AndAlso Not TypeOf confirmed Is DBNull Then
            row.EmailConfirmed = Convert.ToBoolean(confirmed)
        End If

        Dim until As Object = reader.GetValue(4)

        If until IsNot Nothing AndAlso Not TypeOf until Is DBNull Then
            Dim moment As DateTime = DateTime.MinValue

            If TypeOf until Is DateTimeOffset Then
                moment = CType(until, DateTimeOffset).UtcDateTime
            ElseIf TypeOf until Is DateTime Then
                moment = DateTime.SpecifyKind(CType(until, DateTime), DateTimeKind.Utc)
            End If

            If moment > DateTime.UtcNow Then
                row.LockedUntil = moment.ToString("dd.MM.yyyy HH:mm", CultureInfo.InvariantCulture) & " UTC"
            End If
        End If

        Return row
    End Function

    ''' <summary>
    ''' Внешние входы: связь «эта запись — тот самый человек у Яндекса» (таблица
    ''' AspNetUserLogins, колонки LoginProvider, ProviderKey, UserId).
    '''
    ''' Таблицу эту мы не создавали, и её может не быть вовсе — ровно поэтому своя
    ''' проверка стоит и в App_Code/AccountData.vb. Сбой здесь не должен ронять всю
    ''' страницу: столбец останется пустым, а внизу будет сказано, чего недосчитали.
    ''' </summary>
    Private Sub AddMemberExternalLogins(connection As SqlConnection)
        Try
            Dim found As New Dictionary(Of String, String)(StringComparer.OrdinalIgnoreCase)

            Using command As New SqlCommand(
                "SELECT [UserId], MAX([LoginProvider]) FROM " & HotelsDb.AspNetUserLoginsTable &
                " GROUP BY [UserId]", connection)

                Using reader As SqlDataReader = command.ExecuteReader()
                    While reader.Read()
                        Dim key As String = TextOfValue(reader.GetValue(0))

                        If key.Length > 0 Then
                            found(key) = TextOfValue(reader.GetValue(1))
                        End If
                    End While
                End Using
            End Using

            MembersWithExternal = found.Count

            For Each row As MemberRow In Members
                Dim provider As String = ""

                If found.TryGetValue(row.Id, provider) Then
                    row.ExternalProvider = provider
                End If
            Next
        Catch ex As Exception
            MembersMissing.Add("внешние входы (" & HotelsDb.AspNetUserLoginsTable & "): " & ex.Message)
        End Try
    End Sub

    ''' <summary>
    ''' Сколько строк у каждой записи в нашей таблице-спутнике и когда была последняя.
    '''
    ''' Одна функция на избранное и на вопросы помощнику: таблицы разные, а вопрос один —
    ''' «сколько и когда». Имя колонки времени передаётся, потому что в избранном это
    ''' added_at, а в заявках помощнику created_at; обе заводим мы сами (favorites_table.sql,
    ''' chat_requests_table.sql), так что имена тут не догадка.
    '''
    ''' Имя колонки подставляется в текст запроса, и это единственное место, где так можно:
    ''' значения приходят не из адреса, а из двух строк этого же файла. Параметром имя
    ''' колонки не передать — SQL Server принимает параметры только на месте значений.
    '''
    ''' Таблицы может не быть (скрипт не накатывали) — тогда столбец остаётся пустым, и об
    ''' этом говорится внизу страницы.
    ''' </summary>
    Private Sub AddMemberCounts(connection As SqlConnection, table As String,
                                momentColumn As String, chats As Boolean)
        Try
            Dim counts As New Dictionary(Of String, Integer)(StringComparer.OrdinalIgnoreCase)
            Dim moments As New Dictionary(Of String, DateTime)(StringComparer.OrdinalIgnoreCase)

            Using command As New SqlCommand(
                "SELECT account_id, COUNT(*), MAX([" & momentColumn & "]) FROM " & table &
                " GROUP BY account_id", connection)

                Using reader As SqlDataReader = command.ExecuteReader()
                    While reader.Read()
                        Dim key As String = TextOfValue(reader.GetValue(0))

                        If key.Length = 0 Then
                            Continue While
                        End If

                        counts(key) = Convert.ToInt32(reader.GetValue(1))

                        Dim moment As Object = reader.GetValue(2)

                        If moment IsNot Nothing AndAlso Not TypeOf moment Is DBNull Then
                            moments(key) = Convert.ToDateTime(moment)
                        End If
                    End While
                End Using
            End Using

            If Not chats Then
                MembersWithFavorites = counts.Count
            End If

            For Each row As MemberRow In Members
                Dim count As Integer = 0

                If counts.TryGetValue(row.Id, count) Then
                    If chats Then
                        row.ChatCount = count
                    Else
                        row.FavoritesCount = count
                    End If
                End If

                ' Имя другое, чем у moment выше: там Object из выборки, здесь дата. VB
                ' такие в соседних блоках допускает, но читающему это ловушка.
                Dim seenAt As DateTime

                ' Последний след — самое позднее из того, что нашлось: человек мог год не
                ' сохранять гостиницы, но спрашивать помощника вчера.
                If moments.TryGetValue(row.Id, seenAt) AndAlso seenAt > row.LastSeenUtc Then
                    row.LastSeenUtc = seenAt
                End If
            Next
        Catch ex As Exception
            MembersMissing.Add(table & ": " & ex.Message)
        End Try
    End Sub

    ''' <summary>Значение из базы строкой; пусто у NULL. Как TextOf в App_Code/Accounts.vb.</summary>
    Private Function TextOfValue(value As Object) As String
        If value Is Nothing OrElse TypeOf value Is DBNull Then
            Return ""
        End If

        Return Convert.ToString(value, CultureInfo.InvariantCulture)
    End Function

    ''' <summary>
    ''' Время последнего следа по-московски. Наши таблицы пишут время по UTC
    ''' (SYSUTCDATETIME в favorites_table.sql и chat_requests_table.sql), а читает страницу
    ''' владелец — ему удобнее своё. Перевод тот же, что у времени заказа (OrderMoment):
    ''' зона, а если её в системе нет — постоянные три часа.
    ''' </summary>
    Protected Function MemberMoment(value As DateTime) As String
        If value = DateTime.MinValue Then
            Return ""
        End If

        Dim utc As DateTime = DateTime.SpecifyKind(value, DateTimeKind.Utc)
        Dim moscow As DateTime

        If MoscowZone Is Nothing Then
            moscow = utc.AddHours(MoscowFallbackOffsetHours)
        Else
            moscow = TimeZoneInfo.ConvertTimeFromUtc(utc, MoscowZone)
        End If

        Return moscow.ToString("dd.MM.yyyy HH:mm", CultureInfo.InvariantCulture)
    End Function

    Protected LogStats As IisLogStats = Nothing

    ''' <summary>Свод за последний час — таблица в самом верху раздела логов.</summary>
    Protected HourStats As IisHourStats = Nothing
    Protected LogDayUtc As Date = Date.MinValue
    Protected LogDaysBack As Integer = 1
    Protected LogWithStatic As Boolean = False

    ''' <summary>
    ''' Сутки и глубина для раздела логов (?day=ГГГГ-ММ-ДД&amp;days=N&amp;static=1).
    '''
    ''' По умолчанию — вчерашние сутки ПО UTC, и это не придирка: IIS пишет время в лог по
    ''' UTC, и файл суток назван по той же шкале. Взяли бы местную дату — в середине ночи
    ''' просили бы файл, которого ещё нет.
    ''' </summary>
    Private Sub ResolveLogDay()
        Dim inv As CultureInfo = CultureInfo.InvariantCulture

        Dim parsed As DateTime
        If DateTime.TryParseExact(Q("day"), "yyyy-MM-dd", inv, DateTimeStyles.None, parsed) Then
            LogDayUtc = parsed.Date
        Else
            LogDayUtc = DateTime.UtcNow.Date.AddDays(-1)
        End If

        Dim days As Integer
        If Integer.TryParse(Q("days"), NumberStyles.Integer, inv, days) AndAlso days >= 1 Then
            LogDaysBack = Math.Min(days, 31)
        Else
            LogDaysBack = 1
        End If

        LogWithStatic = (Q("static") = "1")
    End Sub

    ''' <summary>Адрес раздела логов за сутки N дней назад — для быстрых ссылок.</summary>
    Protected Function LogDayUrl(daysAgo As Integer, days As Integer) As String
        Dim day As Date = DateTime.UtcNow.Date.AddDays(-daysAgo)
        Dim staticPart As String = If(LogWithStatic, "&static=1", "")
        Dim statusPart As String = ""

        If StatusFilter <> "" Then
            statusPart = "&st=" & HttpUtility.UrlEncode(StatusFilter)
        End If

        ' Выбранная таблица и отбор по коду переносятся: кнопка меняет период, а не то,
        ' на что человек смотрит. Иначе каждый выбор дней возвращал бы на первую вкладку.
        Return "/stat?view=logs&day=" & day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) &
               "&days=" & days.ToString(CultureInfo.InvariantCulture) & staticPart & statusPart &
               "&t=" & HttpUtility.UrlEncode(TableKey)
    End Function

    ''' <summary>Одна вкладка списка таблиц: ключ для адреса и заголовок для глаза.</summary>
    Protected Class StatTab
        Public Key As String = ""
        Public Title As String = ""

        Public Sub New(tabKey As String, tabTitle As String)
            Key = tabKey
            Title = tabTitle
        End Sub
    End Class

    ''' <summary>
    ''' Таблицы открытого раздела — по порядку, в каком стоят во вкладках.
    '''
    ''' Один список на две работы: по нему рисуется навигация и по нему же проверяется
    ''' ?t= из адреса. Второго списка заводить нельзя — разъехались бы, и чужой ключ в
    ''' адресе показал бы пустую страницу вместо таблицы.
    ''' </summary>
    Protected Function TableTabs() As List(Of StatTab)
        Dim tabs As New List(Of StatTab)

        If IsWebmasterView() Then
            tabs.Add(New StatTab("sitemaps", "Карты сайта"))
        ElseIf IsMembersView() Then
            ' Таблица в разделе одна, а список всё равно нужен: по нему ResolveTable
            ' проверяет ?t= из адреса, а StatLink собирает ссылки листалки.
            tabs.Add(New StatTab("list", "Учётные записи"))
        ElseIf IsLogsView() Then
            tabs.Add(New StatTab("now", "Кто ходит сейчас"))
            tabs.Add(New StatTab("summary", "Свод за сутки"))
            tabs.Add(New StatTab("days", "Запросы по дням"))
            tabs.Add(New StatTab("status", "Коды ответа"))
            tabs.Add(New StatTab("errors", "Ошибки сервера"))
            tabs.Add(New StatTab("slow", "Самые медленные"))
            tabs.Add(New StatTab("pages", "Частые адреса"))
            tabs.Add(New StatTab("bots", "Боты"))
            tabs.Add(New StatTab("blocked-ips", "Отбитые 403: адреса"))
            tabs.Add(New StatTab("blocked-agents", "Отбитые 403: агенты"))
            tabs.Add(New StatTab("blocked-requests", "Отбитые 403: запросы"))
            tabs.Add(New StatTab("nostatic", "Без статики"))
            tabs.Add(New StatTab("nojs", "Без JavaScript"))
            tabs.Add(New StatTab("notfound", "Нет страницы (404)"))
            tabs.Add(New StatTab("referers", "Источники переходов"))
            tabs.Add(New StatTab("clients", "Адреса клиентов"))
        Else
            tabs.Add(New StatTab("summary", "Свод"))
            tabs.Add(New StatTab("type", "Вид заказа"))
            tabs.Add(New StatTab("state", "По статусу"))
            tabs.Add(New StatTab("month", "По месяцам"))
            tabs.Add(New StatTab("currency", "По валюте"))
            tabs.Add(New StatTab("traffic", "По типу трафика"))
            tabs.Add(New StatTab("cities", "Города"))
            tabs.Add(New StatTab("orders", "Заказы"))
        End If

        Return tabs
    End Function

    ' =====================================================================
    '  Раздел «Позиция» (?view=position): где сайт стоит в выдаче Яндекса
    ' =====================================================================

    ''' <summary>Открыт раздел проверки позиции.</summary>
    Protected Function IsPositionView() As Boolean
        Return String.Equals(Q("view"), "position", StringComparison.OrdinalIgnoreCase)
    End Function

    ''' <summary>Открыта вкладка «История» раздела «Позиция».</summary>
    Protected Function IsPositionHistory() As Boolean
        Return IsPositionView() AndAlso String.Equals(Q("tab"), "history", StringComparison.OrdinalIgnoreCase)
    End Function

    ''' <summary>Выбранный в истории запрос.</summary>
    Protected HistoryQuery As String = ""

    ''' <summary>Период графика в днях.</summary>
    Protected HistoryDays As Integer = 30

    ''' <summary>Запросы, которые есть в истории, — для выпадающего списка.</summary>
    Protected HistoryQueries As New List(Of PositionHistory.QueryStat)

    ''' <summary>Последние проверки выбранного запроса.</summary>
    Protected HistoryRows As New List(Of PositionHistory.CheckRow)

    ''' <summary>Точки графика: лучшая позиция по московским суткам.</summary>
    Protected HistoryPoints As New List(Of PositionHistory.DayPoint)

    ''' <summary>Почему не удалось прочитать историю. "" — прочитали.</summary>
    Protected HistoryError As String = ""

    ''' <summary>Границы периода — московские сутки.</summary>
    Protected HistoryFromDay As DateTime = DateTime.MinValue
    Protected HistoryToDay As DateTime = DateTime.MinValue

    ''' <summary>Те же границы словами, чтобы не форматировать даты в разметке.</summary>
    Protected HistoryFromText As String = ""
    Protected HistoryToText As String = ""

    ''' <summary>Сколько дней предлагать в выборе периода.</summary>
    Protected ReadOnly HistoryPeriodChoices As Integer() = {7, 30, 90, 365}

    ''' <summary>Ключ appSettings с идентификатором каталога Yandex Cloud.</summary>
    Private Const PositionFolderSetting As String = "YandexSearchFolderId"

    ''' <summary>Ключ appSettings с API-ключом сервисного аккаунта.</summary>
    Private Const PositionApiKeySetting As String = "YandexSearchApiKey"

    ''' <summary>
    ''' Сколько страниц выдачи разрешаем просить по одному запросу. Каждая страница —
    ''' отдельный платный запрос; десять страниц (сто документов) — предел разумного
    ''' ожидания у экрана.
    ''' </summary>
    Private Const PositionMaxPages As Integer = 10

    ''' <summary>
    ''' Сколько запросов разрешаем проверить за один раз. Список идёт последовательно,
    ''' и каждый запрос — это ещё PositionPages запросов к API: сотня строк превратилась
    ''' бы в много минут ожидания и лишний счёт за Search API.
    ''' </summary>
    Private Const PositionMaxQueries As Integer = 50

    ''' <summary>Длина запроса ограничена параметром процедуры (@Query NVARCHAR(400)).</summary>
    Private Const PositionMaxQueryLength As Integer = 400

    ''' <summary>Что было в поле «Запросы»: показывается обратно после проверки.</summary>
    Protected PositionRawQueries As String = ""

    ''' <summary>Список запросов после разбора: без пустых строк и повторов.</summary>
    Protected PositionQueries As New List(Of String)

    ''' <summary>Результат по каждому запросу — в порядке ввода.</summary>
    Protected PositionRows As New List(Of YandexSearchApi.PositionResult)

    ''' <summary>Сколько строк пропущено: длиннее 400 символов или сверх лимита.</summary>
    Protected PositionSkippedQueries As Integer = 0

    Protected PositionUrl As String = ""
    Protected PositionRegion As Integer = 213

    ''' <summary>
    ''' Страниц на запрос по умолчанию — одна: у большинства запросов сайт либо в первой
    ''' десятке, либо не нужен глубже. Проверка идёт параллельно, но каждая лишняя страница
    ''' — это ещё один платный запрос на каждый запрос списка.
    ''' </summary>
    Protected PositionPages As Integer = 1

    ''' <summary>True — процедуру уже спросили (пусть даже она ответила ошибкой).</summary>
    Protected PositionChecked As Boolean = False

    Protected PositionFoundCount As Integer = 0
    Protected PositionNotFoundCount As Integer = 0
    Protected PositionErrorCount As Integer = 0

    ''' <summary>Текст ошибки, если проверить не удалось. "" — ошибки нет.</summary>
    Protected PositionError As String = ""

    ''' <summary>Каких ключей appSettings не хватает. Пусто — всё на месте.</summary>
    Protected PositionConfigMissing As New List(Of String)

    ''' <summary>Номер этой проверки в истории (одно нажатие кнопки — один номер).</summary>
    Protected PositionHistoryBatch As Guid = Guid.Empty

    ''' <summary>Сколько строк записано в историю за эту проверку.</summary>
    Protected PositionHistorySaved As Integer = 0

    ''' <summary>Почему не удалось записать историю. "" — записалось (или писать было нечего).</summary>
    Protected PositionHistoryError As String = ""

    ''' <summary>Группы запросов для проверки позиций (список для страницы).</summary>
    Protected PositionGroupList As New List(Of PositionGroups.GroupInfo)

    ''' <summary>Номер группы, по которой запущена проверка. 0 — обычный список из поля.</summary>
    Protected PositionGroupId As Integer = 0

    ''' <summary>Имя группы, по которой запущена проверка. "" — её нет.</summary>
    Protected PositionGroupName As String = ""

    ''' <summary>Плашка о действии с группами (создана, удалена). "" — действия не было.</summary>
    Protected PositionGroupNotice As String = ""

    ''' <summary>Почему не удалось прочитать или изменить группы. "" — всё в порядке.</summary>
    Protected PositionGroupError As String = ""

    ''' <summary>
    ''' Группы запросов: читает список, разбирает кнопки «создать» и «удалить», ставит
    ''' PositionGroupId, если нажата кнопка «Проверить группу».
    '''
    ''' Всё в try/catch: таблиц групп может ещё не быть, и тогда проверять позиции по
    ''' свободному списку это не должно мешать — показываем ошибку отдельной плашкой.
    ''' </summary>
    Private Sub LoadPositionGroups()
        Try
            PositionGroups.EnsureSchema()

            Dim action As String = F("action").Trim().ToLowerInvariant()

            If action = "group_create" Then
                Dim groupName As String = F("group_name").Trim()

                If groupName.Length = 0 Then
                    PositionGroupError = "Укажите название группы."
                Else
                    PositionGroups.CreateGroup(groupName, PositionGroups.NormalizeQueries(F("group_queries")))
                    PositionGroupNotice = "Группа «" & groupName & "» создана."
                End If
            ElseIf action = "group_delete" Then
                Dim removeId As Integer
                If Integer.TryParse(F("group_id"), NumberStyles.Integer, CultureInfo.InvariantCulture, removeId) AndAlso removeId > 0 Then
                    PositionGroups.DeleteGroup(removeId)
                    PositionGroupNotice = "Группа удалена."
                End If
            End If

            PositionGroupList = PositionGroups.ListGroups()

            ' Проверка группы — только когда не нажата кнопка управления группами.
            Dim checkId As Integer
            If action.Length = 0 AndAlso Integer.TryParse(F("group_id"), NumberStyles.Integer, CultureInfo.InvariantCulture, checkId) AndAlso checkId > 0 Then
                PositionGroupId = checkId
                PositionGroupName = PositionGroups.GroupName(checkId)
            End If
        Catch ex As Exception
            PositionGroupError = ex.Message
        End Try
    End Sub

    ''' <summary>
    ''' Проверка списка запросов по кнопке.
    '''
    ''' Список приходит полем «queries» (POST, по одному запросу в строке), URL, регион и
    ''' число страниц — общие для всех строк. Каждый запрос проверяет YandexSearchApi
    ''' (App_Code/YandexSearchApi.vb): один HTTPS-запрос к Search API и разбор ответа на
    ''' .NET. Раньше здесь вызывалась процедура dbo.usp_GetYandexPosition, но её путь через
    ''' Ole Automation на списке оказывался слишком медленным — на каждый запрос sp_OACreate,
    ''' ADODB.Stream и обратный разбор base64. Процедура осталась для вызовов из SQL.
    '''
    ''' Запросы идут параллельно, по четыре одновременно: ошибка по одному не валит
    ''' остальные, она пишется в его строку. Общая ошибка (нет ключей) — одна на страницу.
    '''
    ''' Ключи лежат в зашифрованной секции appSettings, в адрес и в разметку не попадают.
    ''' Каждый запрос — платный вызов Search API, поэтому проверка идёт только по кнопке.
    ''' </summary>
    Private Sub LoadPosition()
        If IsPositionHistory() Then
            LoadPositionHistory()
            Return
        End If

        PositionRawQueries = F("queries").Trim()
        PositionUrl = F("url").Trim()

        Dim region As Integer

        If Integer.TryParse(F("region"), NumberStyles.Integer, CultureInfo.InvariantCulture, region) AndAlso region > 0 Then
            PositionRegion = region
        End If

        Dim pages As Integer

        If Integer.TryParse(F("pages"), NumberStyles.Integer, CultureInfo.InvariantCulture, pages) AndAlso pages > 0 Then
            PositionPages = Math.Min(pages, PositionMaxPages)
        End If

        ' ---- Группы запросов: список, создание, удаление и проверка по группе ----
        LoadPositionGroups()

        ' Проверка группы: запросы берём из базы, а не из поля формы. Дальше всё как
        ' обычно — разбор, параллельная проверка, история.
        If PositionGroupId > 0 Then
            Dim groupQueries As List(Of String) = PositionGroups.Queries(PositionGroupId)

            If groupQueries.Count > 0 Then
                PositionRawQueries = String.Join(vbCrLf, groupQueries.ToArray())
            End If
        End If

        ' Список — из поля; старые ссылки с ?q= (один запрос) тоже понимаем.
        Dim source As String = PositionRawQueries

        If source.Length = 0 Then
            source = F("q").Trim()
        End If

        Dim lines As New List(Of String)

        If source.Length > 0 Then
            For Each raw As String In source.Split(New String() {vbCrLf, vbLf, vbCr}, StringSplitOptions.None)
                Dim line As String = raw.Trim()

                If line.Length = 0 Then
                    Continue For
                End If

                If line.Length > PositionMaxQueryLength Then
                    PositionSkippedQueries += 1
                    Continue For
                End If

                If Not lines.Any(Function(existing) String.Equals(existing, line, StringComparison.OrdinalIgnoreCase)) Then
                    lines.Add(line)
                End If
            Next
        End If

        If lines.Count > PositionMaxQueries Then
            PositionSkippedQueries += lines.Count - PositionMaxQueries
            lines = lines.Take(PositionMaxQueries).ToList()
        End If

        PositionQueries = lines

        ' Нечего проверять — страница покажет форму и подсказку, что заполнить.
        If PositionQueries.Count = 0 OrElse PositionUrl.Length = 0 Then
            Return
        End If

        If Not YandexSearchApi.IsConfigured() Then
            If YandexSearchApi.FolderId().Length = 0 Then
                PositionConfigMissing.Add(YandexSearchApi.FolderSettingName)
            End If

            If YandexSearchApi.ApiKey().Length = 0 Then
                PositionConfigMissing.Add(YandexSearchApi.ApiKeySettingName)
            End If

            Return
        End If

        ' Список идёт параллельно: каждая проверка — отдельный HTTPS-запрос к Яндексу, и
        ' ждать их по очереди незачем. Четыре потока — компромисс между скоростью и лимитом
        ' на частоту запросов; каждая проверка при этом ещё и страницы запрашивает подряд.
        Server.ScriptTimeout = 600

        Dim results(PositionQueries.Count - 1) As YandexSearchApi.PositionResult
        Dim options As New ParallelOptions()
        options.MaxDegreeOfParallelism = 4

        Parallel.For(0, PositionQueries.Count, options,
            Sub(index As Integer)
                Dim one As String = PositionQueries(index)
                Dim watch As New System.Diagnostics.Stopwatch()
                watch.Start()

                Dim row As YandexSearchApi.PositionResult

                Try
                    row = YandexSearchApi.CheckPosition(one, PositionUrl, PositionRegion, PositionPages)
                Catch ex As Exception
                    row = New YandexSearchApi.PositionResult()
                    row.Query = one
                    row.ErrorText = ex.Message
                End Try

                watch.Stop()

                If String.IsNullOrEmpty(row.Query) Then
                    row.Query = one
                End If

                row.ElapsedMs = CInt(watch.ElapsedMilliseconds)
                results(index) = row
            End Sub)

        PositionRows.AddRange(results)

        For Each resultRow As YandexSearchApi.PositionResult In PositionRows
            If resultRow.ErrorText <> "" Then
                PositionErrorCount += 1
            ElseIf resultRow.Position > 0 Then
                PositionFoundCount += 1
            Else
                PositionNotFoundCount += 1
            End If
        Next

        PositionChecked = True

        ' История для графиков: одна проверка — один BatchId. Неудача записи не должна
        ' скрывать уже полученные позиции, поэтому ошибка идёт в отдельную плашку.
        Try
            PositionHistoryBatch = Guid.NewGuid()
            PositionHistorySaved = PositionHistory.Save(PositionHistoryBatch, PositionUrl, PositionRegion,
                                                        PositionPages, PositionRows)
        Catch ex As Exception
            PositionHistoryError = ex.Message
        End Try
    End Sub

    ''' <summary>
    ''' Вкладка «История»: что уже проверяли и как менялась позиция.
    '''
    ''' Читаем из отдельной базы (PositionHistory), поэтому ошибка чтения не должна ронять
    ''' страницу проверки — у истории своя плашка с причиной. Таблицы может ещё не быть:
    ''' тогда это не ошибка, а пустая история.
    ''' </summary>
    Private Sub LoadPositionHistory()
        Dim days As Integer

        If Integer.TryParse(Q("days"), NumberStyles.Integer, CultureInfo.InvariantCulture, days) AndAlso days > 0 Then
            HistoryDays = Math.Min(days, 3650)
        End If

        HistoryToDay = MoscowNow().Date
        HistoryFromDay = HistoryToDay.AddDays(-(HistoryDays - 1))
        HistoryFromText = HistoryFromDay.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture)
        HistoryToText = HistoryToDay.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture)

        Try
            If Not PositionHistory.TableExists() Then
                Return
            End If

            HistoryQueries = PositionHistory.Queries(200)
        Catch ex As Exception
            HistoryError = ex.Message
            Return
        End Try

        If HistoryQueries.Count = 0 Then
            Return
        End If

        HistoryQuery = Q("hq").Trim()

        If HistoryQuery.Length = 0 OrElse
           Not HistoryQueries.Any(Function(item) String.Equals(item.Query, HistoryQuery, StringComparison.OrdinalIgnoreCase)) Then
            HistoryQuery = HistoryQueries(0).Query
        End If

        Try
            HistoryRows = PositionHistory.RecentForQuery(HistoryQuery, 50)
            HistoryPoints = PositionHistory.DailyBest(HistoryQuery, HistoryDays)
        Catch ex As Exception
            HistoryError = ex.Message
        End Try
    End Sub

    ''' <summary>Текущее московское время: по нему считаются границы суток и подписи.</summary>
    Private Shared Function MoscowNow() As DateTime
        If MoscowZone Is Nothing Then
            Return DateTime.UtcNow.AddHours(MoscowFallbackOffsetHours)
        End If

        Return TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, MoscowZone)
    End Function

    ''' <summary>Момент проверки по-московски: в базе он хранится по UTC.</summary>
    Protected Function HistoryMoment(value As DateTime) As String
        Dim moscow As DateTime

        If MoscowZone Is Nothing Then
            moscow = value.AddHours(MoscowFallbackOffsetHours)
        Else
            moscow = TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(value, DateTimeKind.Utc), MoscowZone)
        End If

        Return moscow.ToString("dd.MM.yyyy HH:mm", CultureInfo.InvariantCulture)
    End Function

    ''' <summary>Сам график строит PositionChart: странице остаётся отдать ему точки.</summary>
    Protected Function PositionChartSvg() As String
        Return PositionChart.Build(HistoryPoints, HistoryDays, HistoryToDay, HistoryQuery)
    End Function

    ' =====================================================================
    '  Раздел «Вебмастер» (?view=webmaster): что Яндекс знает про наши карты сайта
    ' =====================================================================

    ''' <summary>Открыт раздел Вебмастера.</summary>
    Protected Function IsWebmasterView() As Boolean
        Return String.Equals(Q("view"), "webmaster", StringComparison.OrdinalIgnoreCase)
    End Function

    ''' <summary>Что спрашивали: "user", "hosts" или "sitemaps". Пусто — ещё ничего.</summary>
    Protected WebmasterStep As String = ""

    ''' <summary>Номера для адреса ручки. Заполняются из адреса страницы либо из ответа API.</summary>
    Protected WebmasterUserId As String = ""
    Protected WebmasterHostId As String = ""

    ''' <summary>Необязательные параметры ручки карт сайта — ровно те, что в её описании.</summary>
    Protected WebmasterParentId As String = ""
    Protected WebmasterLimit As Integer = 0
    Protected WebmasterFrom As String = ""

    ''' <summary>
    ''' Границы периода для ручки «сколько страниц в поиске» (date_from, date_to).
    '''
    ''' Строками, а не датами: в описании ручки сказано «datetime» без образца, и перекладывать
    ''' значение через Date значило бы навязать API свой вид записи. Что владелец написал, то и
    ''' уедет в запрос.
    ''' </summary>
    Protected WebmasterDateFrom As String = ""
    Protected WebmasterDateTo As String = ""

    Protected WebmasterRequestUrl As String = ""
    Protected WebmasterStatus As Integer = 0
    Protected WebmasterRaw As String = ""
    Protected WebmasterError As String = ""

    ''' <summary>Ответ списком, если в нём список нашёлся. Nothing — только сырой ответ.</summary>
    Protected WebmasterRows As WebmasterTable = Nothing

    ''' <summary>
    ''' Один запрос к Вебмастеру — тот, который попросили кнопкой.
    '''
    ''' Цепочка из трёх ручек, а не одна: в адресе карт сайта стоят два номера (user-id и
    ''' host-id), и взять их больше негде — только у самого API. Поэтому «кто я» и «сайты»
    ''' здесь не украшение, а способ добыть эти номера.
    '''
    ''' Номер из ответа подхватывается сам, но имя поля в ответе — догадка (user_id, host_id),
    ''' и честно считается догадкой: не нашлось — страница скажет об этом и покажет ответ
    ''' целиком, а номер можно вписать в поле руками. Выдумывать схему чужого ответа мы не
    ''' будем, см. YandexWebmaster.
    ''' </summary>
    Private Sub LoadWebmaster()
        WebmasterStep = Q("wm").Trim().ToLowerInvariant()

        If WebmasterStep <> "user" AndAlso WebmasterStep <> "hosts" AndAlso
           WebmasterStep <> "sitemaps" AndAlso WebmasterStep <> "insearch" Then
            WebmasterStep = ""
        End If

        WebmasterUserId = Q("uid").Trim()
        WebmasterHostId = Q("hid").Trim()
        WebmasterParentId = Q("parent").Trim()
        WebmasterFrom = Q("wmfrom").Trim()
        WebmasterDateFrom = Q("df").Trim()
        WebmasterDateTo = Q("dt").Trim()

        Dim limit As Integer

        If Integer.TryParse(Q("wmlimit"), NumberStyles.Integer, CultureInfo.InvariantCulture, limit) AndAlso limit > 0 Then
            WebmasterLimit = Math.Min(limit, 1000)
        End If

        ' Ничего не просили — страница просто показывает форму. Запрос к Яндексу делается
        ' только по кнопке: это платный по времени поход на чужой сервер, и дёргать его при
        ' каждом открытии служебной страницы незачем.
        If WebmasterStep.Length = 0 Then
            Return
        End If

        If Not YandexWebmaster.IsConfigured() Then
            WebmasterError = "В web.config нет ключа " & YandexWebmaster.TokenAppSettingName &
                             ". Это ОТДЕЛЬНЫЙ токен, не партнёрский: права у Вебмастера свои " &
                             "(webmaster:hostinfo), и получается он на oauth.yandex.ru."
            Return
        End If

        Dim client As New YandexWebmaster()
        Dim json As String = Nothing

        Select Case WebmasterStep
            Case "user"
                json = client.FetchUser()

                If Not String.IsNullOrEmpty(json) Then
                    Dim found As String = YandexWebmaster.TopField(json, "user_id")

                    If found.Length > 0 Then
                        WebmasterUserId = found
                    End If
                End If

            Case "hosts"
                EnsureWebmasterUserId(client)

                If WebmasterUserId.Length > 0 Then
                    json = client.FetchHosts(WebmasterUserId)
                End If

            Case "sitemaps"
                If ReadyForHostRequest(client) Then
                    json = client.FetchSitemaps(WebmasterUserId, WebmasterHostId,
                                                WebmasterParentId, WebmasterLimit, WebmasterFrom)
                End If

            Case "insearch"
                If ReadyForHostRequest(client) Then
                    json = client.FetchInSearchHistory(WebmasterUserId, WebmasterHostId,
                                                       WebmasterDateFrom, WebmasterDateTo)
                End If
        End Select

        WebmasterRequestUrl = client.LastRequestUrl
        WebmasterStatus = client.LastStatusCode
        WebmasterRaw = client.LastRawResponse

        ' Своё сообщение (нет host-id) важнее сообщения клиента: оно про то, что делать.
        If WebmasterError.Length = 0 Then
            WebmasterError = client.LastError
        End If

        If Not String.IsNullOrEmpty(json) Then
            WebmasterRows = YandexWebmaster.ResponseTable(json)
        End If
    End Sub

    ''' <summary>
    ''' Готовы ли оба номера для ручек, которые просят host-id (карты сайта, страницы в
    ''' поиске). Одна проверка на обе: сообщение «нажмите Сайты и впишите номер» должно быть
    ''' одним и тем же, а не двумя разными в двух ветках.
    ''' </summary>
    Private Function ReadyForHostRequest(client As YandexWebmaster) As Boolean
        EnsureWebmasterUserId(client)

        If WebmasterUserId.Length = 0 Then
            Return False
        End If

        If WebmasterHostId.Length = 0 Then
            WebmasterError = "Не задан host-id. Нажмите «Сайты», найдите в ответе наш сайт " &
                             "и впишите его номер в поле host-id."
            Return False
        End If

        Return True
    End Function

    ''' <summary>
    ''' user-id: из адреса страницы, а если его там нет — лишним запросом «кто я».
    ''' Так кнопки «Сайты» и «Карты сайта» работают с первого нажатия, без ручного переноса
    ''' номера; номер при этом остаётся виден в поле и в ссылках.
    ''' </summary>
    Private Sub EnsureWebmasterUserId(client As YandexWebmaster)
        If WebmasterUserId.Length > 0 Then
            Return
        End If

        Dim json As String = client.FetchUser()

        If String.IsNullOrEmpty(json) Then
            WebmasterError = client.LastError
            WebmasterRequestUrl = client.LastRequestUrl
            WebmasterStatus = client.LastStatusCode
            WebmasterRaw = client.LastRawResponse
            Return
        End If

        WebmasterUserId = YandexWebmaster.TopField(json, "user_id")

        If WebmasterUserId.Length = 0 Then
            WebmasterError = "В ответе про нас нет поля user_id — значит в нём номер назван иначе. " &
                             "Посмотрите ответ кнопки «Кто я» и впишите номер в поле user-id."
            WebmasterRequestUrl = client.LastRequestUrl
            WebmasterStatus = client.LastStatusCode
            WebmasterRaw = client.LastRawResponse
        End If
    End Sub

    ''' <summary>Адрес кнопки раздела. Номера и параметры переносятся: иначе каждое нажатие
    ''' начинало бы цепочку заново.</summary>
    Protected Function WebmasterLink(stepName As String) As String
        ' Имя stepName, а не step: Step — слово языка (For ... Step), и параметром его
        ' называть значит спорить с компилятором без нужды.
        Dim url As New StringBuilder()
        url.Append("/stat?view=webmaster&wm=").Append(HttpUtility.UrlEncode(stepName))

        If WebmasterUserId.Length > 0 Then
            url.Append("&uid=").Append(HttpUtility.UrlEncode(WebmasterUserId))
        End If

        If WebmasterHostId.Length > 0 Then
            url.Append("&hid=").Append(HttpUtility.UrlEncode(WebmasterHostId))
        End If

        If WebmasterParentId.Length > 0 Then
            url.Append("&parent=").Append(HttpUtility.UrlEncode(WebmasterParentId))
        End If

        If WebmasterLimit > 0 Then
            url.Append("&wmlimit=").Append(WebmasterLimit.ToString(CultureInfo.InvariantCulture))
        End If

        If WebmasterFrom.Length > 0 Then
            url.Append("&wmfrom=").Append(HttpUtility.UrlEncode(WebmasterFrom))
        End If

        If WebmasterDateFrom.Length > 0 Then
            url.Append("&df=").Append(HttpUtility.UrlEncode(WebmasterDateFrom))
        End If

        If WebmasterDateTo.Length > 0 Then
            url.Append("&dt=").Append(HttpUtility.UrlEncode(WebmasterDateTo))
        End If

        Return url.ToString()
    End Function

    ''' <summary>Задан ли токен Вебмастера. Обёртка затем, что в разметке страницы место
    ''' вопросам «показывать или нет», а не именам классов из App_Code.</summary>
    Protected Function WebmasterConfigured() As Boolean
        Return YandexWebmaster.IsConfigured()
    End Function

    ''' <summary>Имя ключа в appSettings — показать в подсказке, чтобы не разошлось с кодом.</summary>
    Protected Function WebmasterTokenName() As String
        Return YandexWebmaster.TokenAppSettingName
    End Function

    ''' <summary>Ответ Вебмастера в читаемом виде.</summary>
    Protected Function WebmasterPretty() As String
        Return YandexWebmaster.Pretty(WebmasterRaw)
    End Function

    ''' <summary>Значение ячейки таблицы ответа. "" — такого поля в этой строке не было.</summary>
    Protected Function WebmasterCell(row As Dictionary(Of String, String), column As String) As String
        Dim value As String = ""

        If row IsNot Nothing AndAlso row.TryGetValue(column, value) Then
            Return value
        End If

        Return ""
    End Function

    ''' <summary>
    ''' Разбор ?t=, ?p= и ?st= из адреса.
    '''
    ''' Неизвестный ключ таблицы молча заменяется на первую вкладку, а не ругается: это
    ''' служебная страница, и ошибка в адресе тут должна показать таблицу, а не сообщение.
    ''' Так же сделано с датами в ResolveDates.
    ''' </summary>
    Private Sub ResolveTable()
        Dim requested As String = Q("t").Trim().ToLowerInvariant()
        Dim tabs As List(Of StatTab) = TableTabs()

        TableKey = tabs(0).Key

        For Each tab As StatTab In tabs
            If tab.Key = requested Then
                TableKey = tab.Key
                Exit For
            End If
        Next

        Dim number As Integer
        If Integer.TryParse(Q("p"), NumberStyles.Integer, CultureInfo.InvariantCulture, number) AndAlso number >= 1 Then
            PageNumber = number
        Else
            PageNumber = 1
        End If

        ' Фильтр по коду сверяется со списком кнопок, а не берётся из адреса как есть.
        ' Не из придирчивости: значение уходит в ключ кэша свода, и свободная строка в
        ' адресе позволила бы забить кэш чем угодно с любой страницы.
        StatusFilter = ""

        If IsLogsView() Then
            Dim wanted As String = Q("st").Trim().ToLowerInvariant()

            For Each choice As String In StatusChoices
                If choice = wanted Then
                    StatusFilter = choice
                    Exit For
                End If
            Next
        End If
    End Sub

    ''' <summary>Открыта ли сейчас эта таблица — для разметки.</summary>
    Protected Function IsTable(key As String) As Boolean
        Return TableKey = key
    End Function

    ''' <summary>
    ''' Адрес страницы с выбранной таблицей, страницей листалки, кодом ответа и платформой.
    '''
    ''' Сборка ссылок в одном месте намеренно: параметров много (view, day, days, static, st,
    ''' platform, t, p), и собирать их по месту в разметке значило бы терять то один, то
    ''' другой при каждом переходе. Ровно так уже сделано на /charts (ChartLink).
    ''' </summary>
    Protected Function StatLink(table As String, tablePage As Integer, status As String) As String
        Dim inv As CultureInfo = CultureInfo.InvariantCulture
        Dim url As String

        If IsWebmasterView() Then
            url = "/stat?view=webmaster"
        ElseIf IsMembersView() Then
            url = "/stat?view=members"
        ElseIf IsLogsView() Then
            url = "/stat?view=logs&day=" & LogDayUtc.ToString("yyyy-MM-dd", inv) &
                  "&days=" & LogDaysBack.ToString(inv)

            If LogWithStatic Then
                url &= "&static=1"
            End If

            If Not String.IsNullOrEmpty(status) Then
                url &= "&st=" & HttpUtility.UrlEncode(status)
            End If
        Else
            url = "/stat?from=" & HttpUtility.UrlEncode(DateFromIso) &
                  "&to=" & HttpUtility.UrlEncode(DateToIso)
            url &= PlatformQuery()
            url &= LabelQuery()
        End If

        url &= "&t=" & HttpUtility.UrlEncode(table)

        ' Первая страница в адресе не нужна: она же и есть значение по умолчанию.
        '
        ' Параметр назван tablePage, а не pageNumber: поле с таким именем у страницы уже
        ' есть, и одноимённый параметр его бы здесь заслонял. Компилятор молчит, а читающий
        ' код гадает, чей это номер — ровно так в этом проекте уже ломались (ClientIp).
        If tablePage > 1 Then
            url &= "&p=" & tablePage.ToString(inv)
        End If

        Return url
    End Function

    ''' <summary>Адрес вкладки. Страница листалки сбрасывается: в новой таблице пятая
    ''' страница — это чужой номер, которого там может и не быть.</summary>
    Protected Function TabLink(table As String) As String
        Return StatLink(table, 1, StatusFilter)
    End Function

    ''' <summary>Адрес страницы листалки в текущей таблице.</summary>
    Protected Function PageLink(number As Integer) As String
        Return StatLink(TableKey, number, StatusFilter)
    End Function

    ''' <summary>Адрес кнопки отбора по коду. Листалка сбрасывается: с другим отбором в
    ''' таблице другие строки, и прежний номер страницы ничего не значит.</summary>
    Protected Function StatusLink(status As String) As String
        Return StatLink(TableKey, 1, status)
    End Function

    ''' <summary>
    ''' Строки выбранной страницы и попутно TotalRows с TotalPages для листалки.
    '''
    ''' Одна функция на все таблицы, с выводом типа: таблиц шестнадцать, и у них семь разных
    ''' типов строк. Шестнадцать почти одинаковых обрезок — это шестнадцать мест, где можно
    ''' разойтись в поведении; листалка внизу одна, значит и счёт страниц должен быть один.
    '''
    ''' PageNumber правится ЗДЕСЬ, а не при разборе адреса: сколько в таблице страниц, до
    ''' чтения данных неизвестно. Номер больше последней страницы показывает последнюю —
    ''' это дешевле, чем пустая таблица с правильным номером.
    ''' </summary>
    Protected Function Slice(Of T)(rows As List(Of T)) As List(Of T)
        If rows Is Nothing Then
            TotalRows = 0
            TotalPages = 1
            PageNumber = 1
            Return New List(Of T)
        End If

        TotalRows = rows.Count
        TotalPages = (TotalRows + RowsPerPage - 1) \ RowsPerPage

        If TotalPages < 1 Then
            TotalPages = 1
        End If

        If PageNumber > TotalPages Then
            PageNumber = TotalPages
        End If

        Return rows.Skip((PageNumber - 1) * RowsPerPage).Take(RowsPerPage).ToList()
    End Function

    ''' <summary>
    ''' Сколько строк осталось выше показанной страницы — слагаемое для столбца «№».
    '''
    ''' Вызывается ВНУТРИ строки таблицы, а не до цикла, и это не придирка: Slice правит
    ''' PageNumber, когда в адресе номер больше последней страницы. Посчитанный заранее
    ''' отступ остался бы от запрошенного номера, и у таблицы из 34 строк при ?p=7
    ''' показались бы строки 31–34 под номерами 61–64.
    ''' </summary>
    Protected Function RowOffset() As Integer
        Return (PageNumber - 1) * RowsPerPage
    End Function

    ''' <summary>Доля строки в процентах от общего числа — для сводов.</summary>
    Protected Function Share(count As Integer, total As Integer) As String
        If total <= 0 Then
            Return ""
        End If
        Return (100.0 * count / total).ToString("0.0", CultureInfo.InvariantCulture) & "%"
    End Function

    ''' <summary>Размер в мегабайтах — для списка файлов лога.</summary>
    Protected Function Megabytes(bytes As Long) As String
        Return (bytes / 1048576.0).ToString("0.0", CultureInfo.InvariantCulture) & " МБ"
    End Function

    ''' <summary>
    ''' Период из адреса (?from=ГГГГ-ММ-ДД&amp;to=ГГГГ-ММ-ДД). Непонятная дата — молча берём
    ''' значение по умолчанию: это служебная страница, ругаться на опечатку в адресе тут
    ''' бессмысленнее, чем показать последний месяц.
    ''' </summary>
    Private Sub ResolveDates()
        Dim inv As CultureInfo = CultureInfo.InvariantCulture
        Dim dateTo As DateTime = DateTime.Today
        Dim dateFrom As DateTime = dateTo.AddDays(-DefaultDays)

        Dim parsed As DateTime
        If DateTime.TryParseExact(Q("from"), "yyyy-MM-dd", inv, DateTimeStyles.None, parsed) Then
            dateFrom = parsed
        End If
        If DateTime.TryParseExact(Q("to"), "yyyy-MM-dd", inv, DateTimeStyles.None, parsed) Then
            dateTo = parsed
        End If

        If dateFrom > dateTo Then
            Dim swap As DateTime = dateFrom
            dateFrom = dateTo
            dateTo = swap
        End If

        ' Одинаковые даты API не принимает: отвечает 400 с текстом "dateTo should be after
        ' dateFrom". То есть конец периода должен быть строго позже начала, и один день
        ' выбирается как "с этого дня по следующий". Сдвигаем сами, иначе выбор одной даты
        ' в форме всегда упирался бы в ошибку.
        If dateTo <= dateFrom Then
            SingleDayIso = dateFrom.ToString("yyyy-MM-dd", inv)
            dateTo = dateFrom.AddDays(1)
            DateToShifted = True
        End If

        DateFromIso = dateFrom.ToString("yyyy-MM-dd", inv)
        DateToIso = dateTo.ToString("yyyy-MM-dd", inv)
    End Sub

    ''' <summary>
    ''' Уникальные уходы к Яндексу за тот же период и их разбивка по суткам. Повторные клики
    ''' с одного IP считаются один раз; границы дат те же, что у отчёта заказов, а clicked_at хранится в UTC.
    ''' Переходы к Островку не входят: заказов этого партнёра в отчёте нет.
    ''' </summary>
    Private Sub LoadUniquePartnerTransitions()
        If Not String.IsNullOrEmpty(ErrorMessage) Then
            Return
        End If

        Dim fromDate As DateTime = DateTime.ParseExact(DateFromIso, "yyyy-MM-dd", CultureInfo.InvariantCulture)
        Dim toDate As DateTime = DateTime.ParseExact(DateToIso, "yyyy-MM-dd", CultureInfo.InvariantCulture)
        Dim transitionsByDay As New Dictionary(Of DateTime, Integer)
        Dim settings As ConnectionStringSettings = ConfigurationManager.ConnectionStrings(HotelsDb.ConnectionStringName)

        If settings Is Nothing Then
            PartnerTransitionsError = "В web.config не найдена строка подключения с именем " & HotelsDb.ConnectionStringName & "."
            Return
        End If

        Try
            Using connection As New SqlConnection(settings.ConnectionString)
                Using command As New SqlCommand(
                    "SELECT COUNT(DISTINCT client_ip) FROM " & HotelsDb.PartnerClicksTable &
                    " WHERE clicked_at >= @fromDate AND clicked_at < @toDate" &
                    " AND partner = @partner", connection)

                    command.Parameters.Add("@partner", SqlDbType.VarChar, 32).Value = "travel_yandex"
                    command.Parameters.Add("@fromDate", SqlDbType.DateTime2).Value = fromDate
                    command.Parameters.Add("@toDate", SqlDbType.DateTime2).Value = toDate

                    connection.Open()
                    UniquePartnerTransitions = Convert.ToInt32(command.ExecuteScalar())
                End Using

                Using command As New SqlCommand(
                    "SELECT CAST(clicked_at AS date) AS day, COUNT(DISTINCT client_ip)" &
                    " FROM " & HotelsDb.PartnerClicksTable &
                    " WHERE clicked_at >= @fromDate AND clicked_at < @toDate" &
                    " AND partner = @partner" &
                    " GROUP BY CAST(clicked_at AS date)" &
                    " ORDER BY CAST(clicked_at AS date)", connection)

                    command.Parameters.Add("@partner", SqlDbType.VarChar, 32).Value = "travel_yandex"
                    command.Parameters.Add("@fromDate", SqlDbType.DateTime2).Value = fromDate
                    command.Parameters.Add("@toDate", SqlDbType.DateTime2).Value = toDate

                    Using reader As SqlDataReader = command.ExecuteReader()
                        While reader.Read()
                            transitionsByDay(reader.GetDateTime(0).Date) = Convert.ToInt32(reader(1))
                        End While
                    End Using
                End Using
            End Using

            BuildConversionDays(fromDate, toDate, transitionsByDay)
        Catch ex As Exception
            ConversionDays.Clear()
            PartnerTransitionsError = ex.Message
        End Try
    End Sub

    Private Sub BuildConversionDays(fromDate As DateTime, toDate As DateTime,
                                    transitionsByDay As Dictionary(Of DateTime, Integer))
        Dim ordersByDay As New Dictionary(Of DateTime, Integer)

        For Each item As YandexOrder In ResolvedOrders
            Dim createdAt As DateTimeOffset
            If Not DateTimeOffset.TryParse(item.CreatedAt, CultureInfo.InvariantCulture,
                                           DateTimeStyles.AssumeUniversal, createdAt) Then
                Continue For
            End If

            Dim day As DateTime = createdAt.UtcDateTime.Date
            If ordersByDay.ContainsKey(day) Then
                ordersByDay(day) += 1
            Else
                ordersByDay(day) = 1
            End If
        Next

        ConversionDays.Clear()
        Dim currentDay As DateTime = fromDate.Date
        While currentDay < toDate.Date
            Dim orders As Integer = 0
            Dim transitions As Integer = 0
            ordersByDay.TryGetValue(currentDay, orders)
            transitionsByDay.TryGetValue(currentDay, transitions)

            Dim conversion As Nullable(Of Double) = Nothing
            If transitions > 0 Then
                conversion = 100.0 * orders / transitions
            End If

            ConversionDays.Add(New ConversionDayRow With {
                .DayUtc = currentDay,
                .Orders = orders,
                .UniqueTransitions = transitions,
                .Conversion = conversion
            })
            currentDay = currentDay.AddDays(1)
        End While
    End Sub

    ''' <summary>Метка открытия карточки в колонке place таблицы dbo.PartnerClicks.
    ''' Ставится в drawer.snippet.html рядом с целью Метрики open_card_hotel.</summary>
    Private Const CardOpenPlace As String = "card_open"

    ''' <summary>Смещение московского времени от UTC в часах. Перевода часов с 2014 года
    ''' нет, поэтому число, а не зона: так одинаково считается и здесь, и в SQL.</summary>
    Private Const MoscowUtcOffsetHours As Integer = 3

    ''' <summary>
    ''' Открытия карточки гостиницы по часам за тот же период, что и заказы (open_card_hotel).
    '''
    ''' Откуда данные. Своя таблица dbo.PartnerClicks: Hit.ashx пишет туда открытие с
    ''' place = 'card_open'. Метрика эти цифры наружу не отдаёт — её API требует отдельный
    ''' токен, которого у сайта нет, — а таблица уже есть и уже наполняется переходами.
    '''
    ''' Время в таблице UTC, а часы на графике московские: сдвигаем на +3 и складываем по
    ''' остатку от деления, чтобы 22:00 UTC попало в 01:00 следующих суток.
    ''' </summary>
    Private Sub LoadCardOpenHours()
        If Not IsTable("summary") Then
            Return
        End If

        Dim settings As ConnectionStringSettings = ConfigurationManager.ConnectionStrings(HotelsDb.ConnectionStringName)

        If settings Is Nothing Then
            CardOpensError = "В web.config не найдена строка подключения с именем " & HotelsDb.ConnectionStringName & "."
            Return
        End If

        Dim fromDate As DateTime = DateTime.ParseExact(DateFromIso, "yyyy-MM-dd", CultureInfo.InvariantCulture)
        Dim toDate As DateTime = DateTime.ParseExact(DateToIso, "yyyy-MM-dd", CultureInfo.InvariantCulture)

        Try
            Using connection As New SqlConnection(settings.ConnectionString)
                Using command As New SqlCommand(
                    "SELECT DATEPART(hour, clicked_at) AS utc_hour, COUNT(*)" &
                    " FROM " & HotelsDb.PartnerClicksTable &
                    " WHERE clicked_at >= @fromDate AND clicked_at < @toDate" &
                    " AND place = @place" &
                    " GROUP BY DATEPART(hour, clicked_at)", connection)

                    command.Parameters.Add("@place", SqlDbType.VarChar, 32).Value = CardOpenPlace
                    command.Parameters.Add("@fromDate", SqlDbType.DateTime2).Value = fromDate
                    command.Parameters.Add("@toDate", SqlDbType.DateTime2).Value = toDate

                    connection.Open()

                    Using reader As SqlDataReader = command.ExecuteReader()
                        While reader.Read()
                            Dim utcHour As Integer = Convert.ToInt32(reader(0))
                            Dim openCount As Integer = Convert.ToInt32(reader(1))
                            Dim moscowHour As Integer = ((utcHour + MoscowUtcOffsetHours) Mod 24 + 24) Mod 24

                            CardOpenHours(moscowHour) += openCount
                            CardOpensTotal += openCount
                        End While
                    End Using
                End Using
            End Using
        Catch ex As Exception
            ' Ошибка чтения открытий не должна ломать страницу заказов: показываем её
            ' отдельной строкой, а сумма и график остаются пустыми.
            CardOpensError = ex.Message
            CardOpenHours = New Integer(23) {}
            CardOpensTotal = 0
        End Try
    End Sub

    ''' <summary>Наибольшее число открытий в одном часе — мерка высоты столбиков.
    ''' Ноль заменяем единицей, чтобы делить было на что.</summary>
    Private Function CardOpenMaximum() As Integer
        Dim highest As Integer = 0

        For Each value As Integer In CardOpenHours
            If value > highest Then
                highest = value
            End If
        Next

        Return Math.Max(1, highest)
    End Function

    ''' <summary>
    ''' Столбики по часам: 24 столбца, подпись каждые три часа (иначе на телефоне подписи
    ''' наезжают друг на друга). Ноль — пустое место, а не столбик высотой в пиксель:
    ''' иначе «нет открытий» и «одно открытие» выглядели бы одинаково.
    ''' </summary>
    Protected Function CardOpenHoursSvg() As String
        Const plotTop As Double = 30.0
        Const plotBottom As Double = 262.0
        Const plotLeft As Double = 46.0
        Const plotRight As Double = 14.0
        Const slotWidth As Double = 34.0

        Dim plotWidth As Double = slotWidth * CardOpenHours.Length
        Dim width As Double = Math.Max(840.0, plotLeft + plotRight + plotWidth)
        Dim plotHeight As Double = plotBottom - plotTop
        Dim maximum As Integer = CardOpenMaximum()
        Dim svg As New StringBuilder()

        svg.Append("<svg xmlns=""http://www.w3.org/2000/svg"" width=""").
            Append(SvgNumber(width)).Append(""" height=""300"" viewBox=""0 0 ").
            Append(SvgNumber(width)).Append(" 300"" role=""img"" aria-label=""").
            Append(H("Открытия карточки гостиницы по часам московского времени")).Append(""">")
        svg.Append("<rect width=""100%"" height=""100%"" fill=""#fff""/>")
        svg.Append("<text x=""").Append(SvgNumber(plotLeft)).
            Append(""" y=""18"" font-size=""12"" fill=""#64748b"">Открытий карточки, ").
            Append(N(CardOpensTotal)).Append(" за период</text>")

        ' Сетка: ноль и максимум — по ним видно масштаб, больше линий не нужно.
        For tick As Integer = 0 To 1
            Dim y As Double = If(tick = 0, plotTop, plotBottom)
            Dim value As Integer = If(tick = 0, maximum, 0)

            svg.Append("<line x1=""").Append(SvgNumber(plotLeft)).
                Append(""" y1=""").Append(SvgNumber(y)).
                Append(""" x2=""").Append(SvgNumber(width - plotRight)).
                Append(""" y2=""").Append(SvgNumber(y)).
                Append(""" stroke=""").Append(If(tick = 1, "#94a3b8", "#e2e8f0")).Append("""/>")
            svg.Append("<text x=""").Append(SvgNumber(plotLeft - 8)).
                Append(""" y=""").Append(SvgNumber(y + 4)).
                Append(""" text-anchor=""end"" font-size=""12"" fill=""#64748b"">").
                Append(N(value)).Append("</text>")
        Next

        For hour As Integer = 0 To CardOpenHours.Length - 1
            Dim openCount As Integer = CardOpenHours(hour)
            Dim barWidth As Double = slotWidth * 0.62
            Dim x As Double = plotLeft + hour * slotWidth + (slotWidth - barWidth) / 2

            If openCount > 0 Then
                Dim barHeight As Double = openCount * plotHeight / maximum
                Dim y As Double = plotBottom - barHeight

                svg.Append("<rect x=""").Append(SvgNumber(x)).
                    Append(""" y=""").Append(SvgNumber(y)).
                    Append(""" width=""").Append(SvgNumber(barWidth)).
                    Append(""" height=""").Append(SvgNumber(barHeight)).
                    Append(""" rx=""3"" fill=""#4f46e5"">").
                    Append("<title>").Append(H(hour.ToString("00", CultureInfo.InvariantCulture) & ":00 — " &
                        N(openCount) & " " & OpeningsWord(openCount))).Append("</title></rect>")
            End If

            If hour Mod 3 = 0 Then
                svg.Append("<text x=""").Append(SvgNumber(plotLeft + hour * slotWidth + slotWidth / 2)).
                    Append(""" y=""284"" text-anchor=""middle"" font-size=""11"" fill=""#64748b"">").
                    Append(hour.ToString("00", CultureInfo.InvariantCulture)).Append("</text>")
            End If
        Next

        svg.Append("<text x=""").Append(SvgNumber(width - plotRight)).
            Append(""" y=""284"" text-anchor=""end"" font-size=""11"" fill=""#94a3b8"">час (МСК)</text>")
        svg.Append("</svg>")

        Return svg.ToString()
    End Function

    ''' <summary>Слово после числа: «1 открытие», «2 открытия», «5 открытий».</summary>
    Private Shared Function OpeningsWord(count As Integer) As String
        Dim tail As Integer = count Mod 100

        If tail >= 11 AndAlso tail <= 14 Then
            Return "открытий"
        End If

        Select Case count Mod 10
            Case 1
                Return "открытие"
            Case 2, 3, 4
                Return "открытия"
            Case Else
                Return "открытий"
        End Select
    End Function

    ''' <summary>
    ''' Заказы за период. Отчёт отдаётся страницами, поэтому идём по offset, пока страница
    ''' приходит полной; неполная страница означает, что заказы кончились.
    ''' </summary>
    Private Sub LoadOrders(fromIso As String, toIso As String)
        Dim oauthToken As String = ConfigurationManager.AppSettings("YandexTravelOAuthToken")
        If Not String.IsNullOrEmpty(oauthToken) Then
            ' Токен в web.config иногда оказывается с переносом строки, а управляющие символы
            ' в заголовок Authorization не пропускает сам HttpWebRequest.
            oauthToken = New String(oauthToken.Where(Function(c) Not Char.IsControl(c)).ToArray()).Trim()
        End If

        If String.IsNullOrEmpty(oauthToken) Then
            ErrorMessage = "В web.config не задан YandexTravelOAuthToken — отчёт запросить нечем."
            Return
        End If

        Dim affiliateClid As String = ConfigurationManager.AppSettings("YandexTravelAffiliateClid")
        Dim client As New YandexTravelClient(oauthToken, affiliateClid)

        Dim offset As Integer = 0

        For pageIndex As Integer = 0 To MaxApiPages - 1
            Dim page As YandexOrdersPage = Nothing

            Try
                page = client.FetchOrdersByCreatedDate(fromIso, toIso, ApiPageSize, offset)
            Catch ex As Exception
                page = Nothing
            End Try

            If page Is Nothing Then
                DebugRequestUrl = client.LastRequestUrl
                DebugRawResponse = client.LastRawResponse
                If ResolvedOrders.Count = 0 Then
                    ErrorMessage = "Яндекс не ответил на запрос отчёта. " & client.LastRawResponse
                End If
                Return
            End If

            DebugRequestUrl = client.LastRequestUrl
            DebugRawResponse = client.LastRawResponse

            If page.Orders Is Nothing OrElse page.Orders.Count = 0 Then
                Return
            End If

            ResolvedOrders.AddRange(page.Orders)

            ' Сдвигаемся на фактически полученное, а не на запрошенное: если API отдаёт
            ' страницами меньше, чем мы просим, шаг по ApiPageSize перепрыгивал бы заказы.
            offset += page.Orders.Count

            ' Страница пришла неполной — значит заказы кончились. "Полная" считается по
            ' limit из ответа, а не по нашему: свой потолок у API может быть ниже.
            Dim effectiveLimit As Integer = If(page.Limit > 0, page.Limit, ApiPageSize)
            If page.Orders.Count < effectiveLimit Then
                Return
            End If

            If pageIndex = MaxApiPages - 1 Then
                HitPageLimit = True
            End If
        Next
    End Sub

    ''' <summary>
    ''' Отчёт за один день пришёл пустым — пробуем взять с запасом по дню с каждой стороны.
    '''
    ''' Зачем. Известно, что конец периода должен быть строго позже начала: на одинаковых
    ''' датах API отвечает ошибкой. А вот включает ли он сами границы в выборку, документация
    ''' не говорит — и если не включает ни одну, то запрос "с 7-го по 8-е" оказывается пустым
    ''' промежутком, хотя заказы в этот день были. Расширение на день в каждую сторону
    ''' закрывает оба случая, а лишнее всё равно отсечёт отбор по дню (KeepSelectedDayOnly).
    '''
    ''' Второй запрос делается только когда первый не дал ничего, так что обычному отчёту за
    ''' день он ничего не стоит.
    ''' </summary>
    Private Sub WidenSingleDayIfEmpty()
        If String.IsNullOrEmpty(SingleDayIso) OrElse ResolvedOrders.Count > 0 Then
            Return
        End If
        If Not String.IsNullOrEmpty(ErrorMessage) Then
            Return
        End If

        Dim inv As CultureInfo = CultureInfo.InvariantCulture
        Dim day As DateTime
        If Not DateTime.TryParseExact(SingleDayIso, "yyyy-MM-dd", inv, DateTimeStyles.None, day) Then
            Return
        End If

        WidenedForSingleDay = True
        LoadOrders(day.AddDays(-1).ToString("yyyy-MM-dd", inv),
                   day.AddDays(1).ToString("yyyy-MM-dd", inv))
    End Sub

    ''' <summary>
    ''' Отчёт за один день. API не принимает одинаковые даты, поэтому мы просим у него два дня
    ''' (см. ResolveDates) и оставляем только заказы выбранного — иначе в цифры попал бы
    ''' следующий день: включает ли метод правую границу периода, документация не уточняет, а
    ''' показывать "один день" с чужими заказами внутри нельзя.
    '''
    ''' Отбор по началу строки created_at: там дата идёт первой, как ГГГГ-ММ-ДД (на этом же
    ''' держится группировка по месяцам). Если формат окажется другим, отбор не выбросит
    ''' ничего — на странице видно и сколько заказов пришло всего, и сколько осталось.
    ''' </summary>
    Private Sub KeepSelectedDayOnly()
        ' Образец дат берём до отбора: именно он показывает, в каком виде приходит created_at.
        DebugCreatedSample = String.Join(" | ",
            ResolvedOrders.Take(5).Select(Function(o) o.CreatedAt).ToArray())

        If String.IsNullOrEmpty(SingleDayIso) OrElse ResolvedOrders.Count = 0 Then
            Return
        End If

        FetchedBeforeDayFilter = ResolvedOrders.Count

        Dim kept As New List(Of YandexOrder)
        For Each item As YandexOrder In ResolvedOrders
            If item.CreatedAt IsNot Nothing AndAlso item.CreatedAt.StartsWith(SingleDayIso) Then
                kept.Add(item)
            End If
        Next

        ' Ничего не совпало, хотя заказы пришли — значит created_at записан не так, как мы
        ' ждём. Тогда честнее показать всё, что отдал API, чем пустую страницу.
        If kept.Count = 0 Then
            Return
        End If

        ResolvedOrders = kept
    End Sub

    Private Sub ApplyPlatformFilter()
        OrdersBeforePlatformFilter = ResolvedOrders.Count
        PlatformChoices = ResolvedOrders.
            Select(Function(item) If(item.SourcePlatform, "")).
            Where(Function(platform) Not String.IsNullOrWhiteSpace(platform)).
            Distinct(StringComparer.OrdinalIgnoreCase).
            ToList()

        For Each known As String In New String() {"MOBILE_APP", "WEB"}
            If Not PlatformChoices.Contains(known, StringComparer.OrdinalIgnoreCase) Then
                PlatformChoices.Add(known)
            End If
        Next
        PlatformChoices = PlatformChoices.OrderBy(
            Function(platform) platform, StringComparer.OrdinalIgnoreCase).ToList()

        Dim requested As String = Q("platform").Trim()
        PlatformFilter = PlatformChoices.FirstOrDefault(
            Function(platform) String.Equals(platform, requested, StringComparison.OrdinalIgnoreCase))

        If Not String.IsNullOrEmpty(PlatformFilter) Then
            ResolvedOrders = ResolvedOrders.Where(
                Function(item) String.Equals(If(item.SourcePlatform, ""), PlatformFilter,
                                             StringComparison.OrdinalIgnoreCase)).ToList()
        End If
    End Sub

    ''' <summary>
    ''' Отбор заказов по метке — YandexOrder.AffiliateVid (колонка «Метка» в таблице
    ''' заказов). Решение владельца 25.12.2026: в заказах нужны поиск по метке и выборка
    ''' из списка меток за выбранный период.
    '''
    ''' ?label= — подстрока без учёта регистра (пусто — без отбора). Список меток
    ''' (LabelChoices) строится из заказов ПОСЛЕ отбора по платформе, но ДО отбора по
    ''' метке: иначе после выбора одной метки список сузился бы до неё одной и
    ''' переключиться на другую было бы нельзя. Он же идёт в подсказки поля поиска и в
    ''' быстрые ссылки под формой.
    ''' </summary>
    Private Sub ApplyLabelFilter()
        OrdersBeforeLabelFilter = ResolvedOrders.Count

        LabelChoices = ResolvedOrders.
            Select(Function(item) If(item.AffiliateVid, "").Trim()).
            Where(Function(value) value.Length > 0).
            Distinct(StringComparer.OrdinalIgnoreCase).
            OrderBy(Function(value) value, StringComparer.OrdinalIgnoreCase).
            ToList()

        LabelFilter = Q("label").Trim()

        If LabelFilter.Length > 200 Then
            LabelFilter = LabelFilter.Substring(0, 200)
        End If

        If LabelFilter.Length > 0 Then
            ResolvedOrders = ResolvedOrders.Where(
                Function(item) If(item.AffiliateVid, "").IndexOf(LabelFilter, StringComparison.OrdinalIgnoreCase) >= 0).ToList()
        End If
    End Sub

    Protected Function PlatformTitle(platform As String) As String
        Select Case platform.ToUpperInvariant()
            Case "WEB"
                Return "Сайт (WEB)"
            Case "MOBILE_APP"
                Return "Мобильное приложение (MOBILE_APP)"
            Case Else
                Return platform
        End Select
    End Function

    Private Function PlatformQuery() As String
        If String.IsNullOrEmpty(PlatformFilter) Then
            Return ""
        End If
        Return "&platform=" & HttpUtility.UrlEncode(PlatformFilter)
    End Function

    ''' <summary>Сохранение отбора по метке во всех ссылках раздела заказов.</summary>
    Private Function LabelQuery() As String
        If String.IsNullOrEmpty(LabelFilter) Then
            Return ""
        End If
        Return "&label=" & HttpUtility.UrlEncode(LabelFilter)
    End Function

    ''' <summary>
    ''' Ссылка на раздел заказов с выбранной меткой ("" — все метки): быстрые ссылки
    ''' «Метки за период» под формой. Период, платформа и таблица сохраняются.
    ''' </summary>
    Protected Function LabelLink(label As String) As String
        Dim url As String = "/stat?from=" & HttpUtility.UrlEncode(DateFromIso) &
                            "&to=" & HttpUtility.UrlEncode(DateToIso) &
                            PlatformQuery()

        If Not String.IsNullOrEmpty(label) Then
            url &= "&label=" & HttpUtility.UrlEncode(label)
        End If

        Return url & "&t=" & HttpUtility.UrlEncode(TableKey)
    End Function

    ''' <summary>
    ''' Пускать ли этого посетителя. Решает учётная запись, а не адрес: почта сверяется
    ''' без учёта регистра и пробелов по краям — ровно та запись, что задана в OwnerEmail.
    '''
    ''' Accounts.Current() разбирает подписанную cookie и держит результат в пределах
    ''' запроса, так что лишних обращений к базе здесь нет.
    ''' </summary>
    Private Function IsAllowedClient() As Boolean
        Dim account As AccountRow = Accounts.Current()

        If account Is Nothing Then
            Return False
        End If

        ' Почта может прийти пустой или не быть вовсе — Trim по Nothing дал бы исключение
        ' на странице, которую открывает служебный человек, а не проверяемый посетитель.
        Dim email As String = ""

        If Not String.IsNullOrEmpty(account.Email) Then
            email = account.Email.Trim()
        End If

        Return String.Equals(email, OwnerEmail, StringComparison.OrdinalIgnoreCase)
    End Function

    ''' <summary>
    ''' Отказать в доступе. Не вошедшему — на страницу входа: он не знает, что страница
    ''' есть, а после входа вернётся сюда же. Вошедшему под другой почтой — 404 без тела,
    ''' чтобы не подтверждать существование служебной страницы.
    ''' </summary>
    Private Sub DenyAccess()
        If Accounts.Current() Is Nothing Then
            ' True — прервать обработку запроса: иначе страница продолжила бы собираться
            ' и отдала бы данные вместе с ответом 302.
            Response.Redirect("/login", True)
            Return
        End If

        Response.Clear()
        Response.StatusCode = 404
        Response.StatusDescription = "Not Found"
        Response.TrySkipIisCustomErrors = True
        Response.End()
    End Sub

    ''' <summary>Включён ли режим отладки (?debug=1).</summary>
    Protected Function IsDebug() As Boolean
        Return Q("debug") = "1"
    End Function

    Protected Function Q(key As String) As String
        Dim value As String = Request.QueryString(key)
        If value Is Nothing Then
            Return ""
        End If
        Return value
    End Function

    ''' <summary>
    ''' Значение поля формы, а если его нет — параметр адреса. Форма раздела «Позиция»
    ''' отправляется POST-ом: список запросов в адрес не влезает. Старые ссылки с ?q=
    ''' при этом остаются рабочими.
    ''' </summary>
    Protected Function F(key As String) As String
        Dim value As String = Request.Form(key)

        If value Is Nothing Then
            Return Q(key)
        End If

        Return value
    End Function

    Protected Function H(value As Object) As String
        Return HotelsFormat.H(value)
    End Function

    ''' <summary>
    ''' Формат чисел задаём сами, а не берём у культуры потока: страница должна выглядеть
    ''' одинаково независимо от настроек сервера. Пробел между разрядами, запятая в дробной
    ''' части — как принято у нас.
    ''' </summary>
    Private Shared ReadOnly MoneyFormat As NumberFormatInfo = BuildMoneyFormat()

    Private Shared Function BuildMoneyFormat() As NumberFormatInfo
        Dim format As NumberFormatInfo = CType(CultureInfo.InvariantCulture.NumberFormat.Clone(), NumberFormatInfo)
        format.NumberGroupSeparator = " "
        format.NumberDecimalSeparator = ","
        Return format
    End Function

    ''' <summary>Целое с разделителями разрядов: 1 234 567.</summary>
    Protected Function N(value As Integer) As String
        Return value.ToString("N0", MoneyFormat)
    End Function

    ''' <summary>Число без разделителя разрядов — для атрибутов разметки (min, max, value у
    ''' поля ввода). N() ставит между разрядами пробел, и "1 000" браузер за число не
    ''' примет: поле станет пустым, а переход к странице перестанет работать. То же
    ''' различение уже сделано на /clicks.</summary>
    ''' <summary>
    ''' Московская зона. Ищется по имени, а не прибавлением трёх часов: прибавление
    ''' считает, что смещение никогда не изменится, а оно в России уже менялось — и в
    ''' 2011-м, и в 2014-м. Windows про это знает, и перевод остаётся верным и для старых
    ''' заказов.
    '''
    ''' Не нашлась (зона переименована, система не та) — работаем прибавлением трёх часов:
    ''' сейчас это и есть московское время, а падать на служебной странице из-за имени зоны
    ''' незачем. Поиск делается один раз: он лезет в реестр, и на каждую строку таблицы это
    ''' было бы расточительно.
    '''
    ''' То же самое и теми же словами сделано на /clicks — страницы соседние, и время на
    ''' них должно читаться одинаково.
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

    ''' <summary>
    ''' Время создания заказа по-московски: «03.11.2026 08:06» вместо
    ''' «2026-11-03T05:06:22Z».
    '''
    ''' Яндекс присылает created_at строкой в UTC с буквой Z на конце. Так оно и
    ''' показывалось — машинным видом и на три часа раньше, чем на часах у владельца.
    '''
    ''' Разбор не строгий по формату, а DateTimeOffset.TryParse: у API нет обещания, что
    ''' формат не поменяется, а у нас нет повода падать из-за этого. Не разобралось —
    ''' показываем строку как пришла: данные важнее вида, и по ней сразу видно, что формат
    ''' сменился.
    '''
    ''' Отбор заказов за один день по-прежнему идёт по UTC-дате из той же строки
    ''' (KeepSelectedDayOnly), и у заказов, созданных после 21:00 по Москве, показанная дата
    ''' будет на день больше дня отчёта. Это не ошибка перевода, а разные шкалы: период
    ''' задаёт Яндекс по UTC, а читаем мы по-московски.
    ''' </summary>
    Protected Function OrderMoment(value As String) As String
        If String.IsNullOrEmpty(value) Then
            Return ""
        End If

        Dim parsed As DateTimeOffset

        If Not DateTimeOffset.TryParse(value, CultureInfo.InvariantCulture,
                                       DateTimeStyles.None, parsed) Then
            Return value
        End If

        Dim utc As DateTime = parsed.UtcDateTime
        Dim moscow As DateTime

        If MoscowZone Is Nothing Then
            moscow = utc.AddHours(MoscowFallbackOffsetHours)
        Else
            moscow = TimeZoneInfo.ConvertTimeFromUtc(utc, MoscowZone)
        End If

        Return moscow.ToString("dd.MM.yyyy HH:mm", CultureInfo.InvariantCulture)
    End Function

    Protected Function PlainNumber(value As Integer) As String
        Return value.ToString(CultureInfo.InvariantCulture)
    End Function

    ''' <summary>Отношение с одним знаком после запятой: 0,0 — статики нет вовсе, 34,7 —
    ''' обычный браузер. Целое число здесь не годится: 0 и 0,4 — разные случаи, во втором
    ''' клиент что-то всё же грузит.</summary>
    ''' <summary>Время окна свода за час: "14:05" по UTC.</summary>
    Protected Function HourMoment(value As DateTime) As String
        Return value.ToString("HH:mm", CultureInfo.InvariantCulture)
    End Function

    Protected Function Ratio(value As Double) As String
        Return value.ToString("N1", MoneyFormat)
    End Function

    ''' <summary>
    ''' Деньги: 10 212,00. Знака валюты нет намеренно — в отчёте она своя у каждого заказа,
    ''' и приписывать рубль ко всему подряд было бы враньём. Когда все заказы периода в одной
    ''' валюте, её код дописывается рядом с итогами (см. SingleCurrency).
    ''' </summary>
    Protected Function M(value As Decimal) As String
        Return value.ToString("N2", MoneyFormat)
    End Function

    ''' <summary>
    ''' Код валюты, если он у всех заказов периода один. "" — валют несколько либо заказов нет.
    ''' </summary>
    Protected Function SingleCurrency() As String
        Dim codes = ResolvedOrders.
            Select(Function(o) If(o.Currency, "")).
            Where(Function(c) Not String.IsNullOrEmpty(c)).
            Distinct(StringComparer.OrdinalIgnoreCase).
            ToList()

        If codes.Count = 1 Then
            Return codes(0)
        End If
        Return ""
    End Function

    ''' <summary>
    ''' Строка свода: по чему сгруппировали, сколько заказов и три суммы.
    ''' </summary>
    Protected Class SummaryRow
        Public Property Title As String = ""
        Public Property Count As Integer = 0
        Public Property OrderAmount As Decimal = 0
        Public Property FeeAmount As Decimal = 0
        Public Property FeeWithoutNds As Decimal = 0
    End Class

    ''' <summary>
    ''' Общий свод по ключу: группируем заказы и складываем суммы. Ключ выбирает вызывающий —
    ''' так один и тот же код считает и по статусу, и по валюте, и по месяцу.
    ''' </summary>
    Private Function Summarize(keySelector As Func(Of YandexOrder, String)) As List(Of SummaryRow)
        Dim map As New Dictionary(Of String, SummaryRow)(StringComparer.OrdinalIgnoreCase)

        For Each item As YandexOrder In ResolvedOrders
            Dim key As String = keySelector(item)
            If String.IsNullOrEmpty(key) Then
                key = "—"
            End If

            Dim row As SummaryRow = Nothing
            If Not map.TryGetValue(key, row) Then
                row = New SummaryRow()
                row.Title = key
                map(key) = row
            End If

            row.Count += 1
            row.OrderAmount += item.OrderAmount
            row.FeeAmount += item.FeeAmount
            row.FeeWithoutNds += item.FeeAmountWithoutNds
        Next

        Return map.Values.OrderByDescending(Function(r) r.Count).ToList()
    End Function

    Protected Function ByState() As List(Of SummaryRow)
        Return Summarize(Function(o) o.State)
    End Function

    Protected Function ByCurrency() As List(Of SummaryRow)
        Return Summarize(Function(o) o.Currency)
    End Function

    Protected Function ByTraffic() As List(Of SummaryRow)
        Return Summarize(Function(o) o.TrafficType)
    End Function

    ''' <summary>
    ''' По месяцам создания заказа. created_at приходит строкой, и первых семи символов
    ''' (ГГГГ-ММ) достаточно: разбирать дату целиком ради группировки незачем, а формат у
    ''' Яндекса в этом поле стабильный.
    ''' </summary>
    Protected Function ByMonth() As List(Of SummaryRow)
        Dim rows As List(Of SummaryRow) = Summarize(Function(o) MonthKey(o.CreatedAt))
        Return rows.OrderBy(Function(r) r.Title).ToList()
    End Function

    Private Function MonthKey(createdAt As String) As String
        If String.IsNullOrEmpty(createdAt) OrElse createdAt.Length < 7 Then
            Return ""
        End If
        Return createdAt.Substring(0, 7)
    End Function

    ''' <summary>
    ''' Все города периода, самые частые сверху. С листалкой обрезать список незачем:
    ''' раньше показывались первые двадцать, и остальные было просто негде посмотреть.
    ''' </summary>
    Protected Function AllCities() As List(Of SummaryRow)
        Return Summarize(Function(o) o.City)
    End Function

    Protected Function TotalOrders() As Integer
        Return ResolvedOrders.Count
    End Function

    ''' <summary>Заказы / уникальные IP с переходом к партнёру, в процентах.</summary>
    Protected Function OrderConversion() As String
        If Not String.IsNullOrEmpty(PartnerTransitionsError) OrElse UniquePartnerTransitions <= 0 Then
            Return "—"
        End If

        Return (100.0 * TotalOrders() / UniquePartnerTransitions).ToString("N2", MoneyFormat) & "%"
    End Function

    Protected Function ConversionDayPercent(row As ConversionDayRow) As String
        If Not row.Conversion.HasValue Then
            Return "—"
        End If
        Return row.Conversion.Value.ToString("N2", MoneyFormat) & "%"
    End Function

    Protected Function HasConversionSeries() As Boolean
        Return ConversionDays.Any(Function(row) row.Conversion.HasValue)
    End Function

    Private Function ConversionAxisMaximum() As Double
        Dim highest As Double = ConversionDays.
            Where(Function(row) row.Conversion.HasValue).
            Select(Function(row) row.Conversion.Value).
            DefaultIfEmpty(0.0).
            Max()
        If highest <= 0 Then
            Return 1.0
        End If

        Dim magnitude As Double = 10.0 ^ Math.Floor(Math.Log10(highest))
        Dim stepValue As Double = magnitude
        If highest / magnitude > 5.0 Then
            stepValue = magnitude * 5.0
        ElseIf highest / magnitude > 2.0 Then
            stepValue = magnitude * 2.5
        ElseIf highest / magnitude > 1.0 Then
            stepValue = magnitude * 2.0
        End If
        Return Math.Ceiling(highest / stepValue) * stepValue
    End Function

    Private Function SvgNumber(value As Double) As String
        Return value.ToString("0.###", CultureInfo.InvariantCulture)
    End Function

    Protected Function ConversionChartSvg() As String
        If Not HasConversionSeries() Then
            Return ""
        End If

        Const plotTop As Double = 32.0
        Const plotBottom As Double = 266.0
        Const plotLeft As Double = 64.0
        Const plotRight As Double = 28.0
        Const pointGap As Double = 38.0
        Dim width As Double = Math.Max(840.0, plotLeft + plotRight + (ConversionDays.Count - 1) * pointGap)
        Dim plotHeight As Double = plotBottom - plotTop
        Dim maximum As Double = ConversionAxisMaximum()
        Dim svg As New StringBuilder()

        svg.Append("<svg xmlns=""http://www.w3.org/2000/svg"" width=""").
            Append(SvgNumber(width)).Append(""" height=""320"" viewBox=""0 0 ").
            Append(SvgNumber(width)).Append(" 320"" role=""img"" aria-label=""").
            Append(H("Конверсия в заказ по дням, в процентах")).Append(""">")
        svg.Append("<rect width=""100%"" height=""100%"" fill=""#fff""/>")
        svg.Append("<text x=""").Append(SvgNumber(plotLeft)).
            Append(""" y=""18"" font-size=""12"" fill=""#64748b"">Конверсия, %</text>")

        For tick As Integer = 0 To 4
            Dim y As Double = plotTop + plotHeight * tick / 4.0
            Dim value As Double = maximum * (4 - tick) / 4.0
            svg.Append("<line x1=""").Append(SvgNumber(plotLeft)).
                Append(""" y1=""").Append(SvgNumber(y)).
                Append(""" x2=""").Append(SvgNumber(width - plotRight)).
                Append(""" y2=""").Append(SvgNumber(y)).
                Append(""" stroke=""").Append(If(tick = 4, "#94a3b8", "#e2e8f0")).Append("""/>")
            svg.Append("<text x=""").Append(SvgNumber(plotLeft - 10)).
                Append(""" y=""").Append(SvgNumber(y + 4)).
                Append(""" text-anchor=""end"" font-size=""12"" fill=""#64748b"">").
                Append(value.ToString("0.##", MoneyFormat)).Append("</text>")
        Next

        Dim line As New StringBuilder()
        Dim marks As New StringBuilder()
        Dim moveToPoint As Boolean = True
        Dim labelEvery As Integer = Math.Max(1, CInt(Math.Ceiling(70.0 / pointGap)))

        For index As Integer = 0 To ConversionDays.Count - 1
            Dim row As ConversionDayRow = ConversionDays(index)
            Dim x As Double = If(ConversionDays.Count = 1, width / 2.0, plotLeft + index * pointGap)

            If row.Conversion.HasValue Then
                Dim y As Double = plotBottom - row.Conversion.Value / maximum * plotHeight
                line.Append(If(moveToPoint, "M", "L")).Append(SvgNumber(x)).Append(" ").Append(SvgNumber(y)).Append(" ")
                moveToPoint = False

                Dim tooltip As String = row.DayUtc.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture) &
                    ": " & ConversionDayPercent(row) & "; заказов — " & N(row.Orders) &
                    "; уникальных переходов — " & N(row.UniqueTransitions)
                marks.Append("<circle cx=""").Append(SvgNumber(x)).Append(""" cy=""").
                    Append(SvgNumber(y)).Append(""" r=""4.5"" fill=""#fff"" stroke=""#2563eb"" stroke-width=""2.5"">").
                    Append("<title>").Append(H(tooltip)).Append("</title></circle>")
            Else
                moveToPoint = True
            End If

            If index Mod labelEvery = 0 OrElse index = ConversionDays.Count - 1 Then
                marks.Append("<text x=""").Append(SvgNumber(x)).Append(""" y=""294"" text-anchor=""middle"" font-size=""12"" fill=""#64748b"">").
                    Append(row.DayUtc.ToString("dd.MM", CultureInfo.InvariantCulture)).Append("</text>")
            End If
        Next

        svg.Append("<path d=""").Append(line.ToString()).Append(""" fill=""none"" stroke=""#2563eb"" stroke-width=""2.5"" stroke-linecap=""round"" stroke-linejoin=""round""/>")
        svg.Append(marks.ToString())
        svg.Append("</svg>")
        Return svg.ToString()
    End Function

    Protected Function TotalOrderAmount() As Decimal
        Return ResolvedOrders.Sum(Function(o) o.OrderAmount)
    End Function

    Protected Function TotalFee() As Decimal
        Return ResolvedOrders.Sum(Function(o) o.FeeAmount)
    End Function

    Protected Function TotalFeeWithoutNds() As Decimal
        Return ResolvedOrders.Sum(Function(o) o.FeeAmountWithoutNds)
    End Function

    ''' <summary>
    ''' По виду заказа: в отчёте вперемешку гостиницы и поезда (поле type — "hotels", "train").
    ''' Для сайта про гостиницы это важно: без разделения вознаграждение за билеты
    ''' приплюсовывалось бы к гостиничному.
    ''' </summary>
    Protected Function ByOrderType() As List(Of SummaryRow)
        Return Summarize(Function(o) o.OrderType)
    End Function

    ''' <summary>Заказы для таблицы — свежие сверху.</summary>
    Protected Function OrdersNewestFirst() As List(Of YandexOrder)
        Return ResolvedOrders.OrderByDescending(Function(o) o.CreatedAt).ToList()
    End Function

    ''' <summary>Адрес этой же страницы с другим периодом — для ссылок-быстрых периодов.</summary>
    Protected Function PeriodUrl(days As Integer) As String
        Dim inv As CultureInfo = CultureInfo.InvariantCulture
        Dim dateTo As DateTime = DateTime.Today
        Dim dateFrom As DateTime = dateTo.AddDays(-days)
        Return "/stat?from=" & dateFrom.ToString("yyyy-MM-dd", inv) &
               "&to=" & dateTo.ToString("yyyy-MM-dd", inv) &
               PlatformQuery() & LabelQuery() &
               "&t=" & HttpUtility.UrlEncode(TableKey)
    End Function

    ''' <summary>
    ''' Адрес отчёта за один день: обе даты одинаковые. Остальное делает ResolveDates —
    ''' сдвигает конец периода и включает отбор по дню.
    ''' </summary>
    Protected Function DayUrl(daysAgo As Integer) As String
        Dim day As String = DateTime.Today.AddDays(-daysAgo).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
        Return "/stat?from=" & day & "&to=" & day & PlatformQuery() & LabelQuery() & "&t=" & HttpUtility.UrlEncode(TableKey)
    End Function
    ' =====================================================================
    '  Раздел «Яндекс-бот» (?view=yandexbot): заходы роботов Яндекса по времени
    ' =====================================================================

    ''' <summary>Открыт раздел графика заходов Яндекс-бота.</summary>
    Protected Function IsYandexBotView() As Boolean
        Return String.Equals(Q("view"), "yandexbot", StringComparison.OrdinalIgnoreCase)
    End Function

    Protected YandexBotStats As IisYandexBotStats = Nothing
    Protected YandexBotDay As DateTime = DateTime.MinValue
    Protected YandexBotHour As Integer = 0
    Protected YandexBotDays As Integer = 14
    Protected YandexBotError As String = ""

    ''' <summary>
    ''' Читает свод заходов Яндекс-бота (IisLogReader.BuildYandexBot): выбранные сутки
    ''' (?d=yyyy-MM-dd, по умолчанию сегодняшние московские), час (?h=0..23, по умолчанию
    ''' текущий московский) и число суток дневного графика (?days=, по умолчанию 14).
    ''' </summary>
    Private Sub LoadYandexBot()
        Dim moscowNow As DateTime = DateTime.UtcNow.AddHours(IisLogReader.MoscowOffsetHours)
        Dim day As DateTime = moscowNow.Date
        Dim parsed As DateTime

        If DateTime.TryParseExact(Q("d"), "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, parsed) Then
            day = parsed.Date
        End If
        If day > moscowNow.Date Then
            day = moscowNow.Date
        End If

        Dim hour As Integer
        If Not Integer.TryParse(Q("h"), hour) OrElse hour < 0 OrElse hour > 23 Then
            hour = moscowNow.Hour
        End If

        Dim days As Integer = 14
        If Integer.TryParse(Q("days"), days) Then
            If days < 1 Then days = 1
            If days > 60 Then days = 60
        Else
            days = 14
        End If

        YandexBotDay = day
        YandexBotHour = hour
        YandexBotDays = days
        YandexBotStats = IisLogReader.BuildYandexBot(day, hour, days)

        If YandexBotStats IsNot Nothing Then
            YandexBotError = YandexBotStats.ErrorText
        End If
    End Sub

    ''' <summary>Ссылка на этот же раздел с другими днём, часом и числом дней.</summary>
    Protected Function YandexBotLink(day As DateTime, hour As Integer, days As Integer) As String
        Return "/stat?view=yandexbot&d=" & day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) &
               "&h=" & hour.ToString(CultureInfo.InvariantCulture) &
               "&days=" & days.ToString(CultureInfo.InvariantCulture)
    End Function

    ''' <summary>Общий столбчатый SVG-график заходов: один столбик на значение массива.</summary>
    Private Function YandexBotBarsSvg(values As Integer(), labels As String(), tooltips As String(),
                                        slotWidth As Double, labelStep As Integer, ariaLabel As String) As String
        Const plotTop As Double = 30.0
        Const plotBottom As Double = 262.0
        Const plotLeft As Double = 46.0
        Const plotRight As Double = 14.0

        Dim count As Integer = values.Length
        If count = 0 Then
            Return ""
        End If

        Dim plotHeight As Double = plotBottom - plotTop
        Dim maximum As Integer = 0
        For Each v As Integer In values
            If v > maximum Then maximum = v
        Next
        If maximum < 1 Then maximum = 1

        Dim plotWidth As Double = slotWidth * count
        Dim width As Double = Math.Max(840.0, plotLeft + plotRight + plotWidth)
        Dim svg As New StringBuilder()

        svg.Append("<svg xmlns=""http://www.w3.org/2000/svg"" width=""").Append(SvgNumber(width)).
            Append(""" height=""300"" viewBox=""0 0 ").Append(SvgNumber(width)).
            Append(" 300"" role=""img"" aria-label=""").Append(H(ariaLabel)).Append(""">")
        svg.Append("<rect width=""100%"" height=""100%"" fill=""#fff""/>")

        For tick As Integer = 0 To 1
            Dim y As Double = If(tick = 0, plotTop, plotBottom)
            Dim value As Integer = If(tick = 0, maximum, 0)

            svg.Append("<line x1=""").Append(SvgNumber(plotLeft)).
                Append(""" y1=""").Append(SvgNumber(y)).
                Append(""" x2=""").Append(SvgNumber(width - plotRight)).
                Append(""" y2=""").Append(SvgNumber(y)).
                Append(""" stroke=""").Append(If(tick = 1, "#94a3b8", "#e2e8f0")).Append("""/>")
            svg.Append("<text x=""").Append(SvgNumber(plotLeft - 8)).
                Append(""" y=""").Append(SvgNumber(y + 4)).
                Append(""" text-anchor=""end"" font-size=""12"" fill=""#64748b"">").
                Append(N(value)).Append("</text>")
        Next

        For i As Integer = 0 To count - 1
            Dim v As Integer = values(i)
            Dim barWidth As Double = slotWidth * 0.62
            Dim x As Double = plotLeft + i * slotWidth + (slotWidth - barWidth) / 2

            If v > 0 Then
                Dim barHeight As Double = v * plotHeight / maximum
                If barHeight < 2 Then barHeight = 2
                Dim y As Double = plotBottom - barHeight

                svg.Append("<rect x=""").Append(SvgNumber(x)).
                    Append(""" y=""").Append(SvgNumber(y)).
                    Append(""" width=""").Append(SvgNumber(barWidth)).
                    Append(""" height=""").Append(SvgNumber(barHeight)).
                    Append(""" rx=""3"" fill=""#2563eb"">").
                    Append("<title>").Append(H(tooltips(i))).Append("</title></rect>")
            End If

            If i Mod labelStep = 0 Then
                svg.Append("<text x=""").Append(SvgNumber(plotLeft + i * slotWidth + slotWidth / 2)).
                    Append(""" y=""284"" text-anchor=""middle"" font-size=""11"" fill=""#64748b"">").
                    Append(H(labels(i))).Append("</text>")
            End If
        Next

        svg.Append("</svg>")
        Return svg.ToString()
    End Function

    ''' <summary>График заходов Яндекс-бота по дням (длина — YandexBotDays от FirstDay).</summary>
    Protected Function YandexBotDaysSvg() As String
        If YandexBotStats Is Nothing Then Return ""

        Dim count As Integer = YandexBotStats.DayCounts.Length
        Dim labels(count - 1) As String
        Dim tooltips(count - 1) As String

        For i As Integer = 0 To count - 1
            Dim d As DateTime = YandexBotStats.FirstDay.AddDays(i)
            labels(i) = d.ToString("dd.MM", CultureInfo.InvariantCulture)
            tooltips(i) = d.ToString("dd.MM.yyyy", CultureInfo.InvariantCulture) & " — " &
                "запросов: " & N(YandexBotStats.DayCounts(i))
        Next

        Dim labelEvery As Integer = If(count <= 14, 1, If(count <= 31, 2, 5))
        Return YandexBotBarsSvg(YandexBotStats.DayCounts, labels, tooltips, 34.0, labelEvery, "Заходы Яндекс-бота по дням")
    End Function

    ''' <summary>График заходов Яндекс-бота по часам выбранных суток.</summary>
    Protected Function YandexBotHoursSvg() As String
        If YandexBotStats Is Nothing Then Return ""

        Dim labels(23) As String
        Dim tooltips(23) As String

        For h As Integer = 0 To 23
            labels(h) = h.ToString("00", CultureInfo.InvariantCulture)
            tooltips(h) = h.ToString("00", CultureInfo.InvariantCulture) & ":00 — " &
                "запросов: " & N(YandexBotStats.HourCounts(h))
        Next

        Return YandexBotBarsSvg(YandexBotStats.HourCounts, labels, tooltips, 34.0, 3, "Заходы Яндекс-бота по часам")
    End Function

    ''' <summary>График заходов Яндекс-бота по минутам выбранного часа.</summary>
    Protected Function YandexBotMinutesSvg() As String
        If YandexBotStats Is Nothing Then Return ""

        Dim labels(59) As String
        Dim tooltips(59) As String
        Dim hourPrefix As String = YandexBotStats.Hour.ToString("00", CultureInfo.InvariantCulture) & ":"

        For m As Integer = 0 To 59
            labels(m) = m.ToString("00", CultureInfo.InvariantCulture)
            tooltips(m) = hourPrefix & m.ToString("00", CultureInfo.InvariantCulture) & " — " &
                "запросов: " & N(YandexBotStats.MinuteCounts(m))
        Next

        Return YandexBotBarsSvg(YandexBotStats.MinuteCounts, labels, tooltips, 14.0, 5, "Заходы Яндекс-бота по минутам")
    End Function
End Class
