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
''' Страница /charts — картинки по журналам IIS. Сейчас одна: посетители по часам.
'''
''' Почему отдельной страницей, а не разделом на /clicks, где она родилась. Источники
''' разные: клики лежат в базе, посещаемость — в журналах сервера. Пока картинка была
''' одна, соседство терпели; но у графика свои фильтры (сутки, код ответа), у кликов свои
''' (период, партнёр), и на одной странице два набора кнопок начинают путать: неясно, что
''' к чему относится. Здесь же место для следующих графиков, а их будет больше.
'''
''' Доступ — как у /stat: только учётная запись владельца (OwnerEmail, сейчас
''' hotel24@yandex.ru). Ограничения по IP больше нет; вошедшему под другой почтой — 404
''' без тела. Не 403, потому что отказ подтвердил бы, что по адресу что-то есть.
'''
''' Счётчиков на странице нет: служебная страница для одного человека.
''' </summary>
Public Class ChartsPage
    Inherits System.Web.UI.Page

    ''' <summary>Почта учётной записи, которой открыта страница — то же правило, что у
    ''' Stat.aspx: доступ по владельцу, а не по адресу.</summary>
    Private Const OwnerEmail As String = "hotel24@yandex.ru"

    ''' <summary>Адреса владельца. На допуск к странице они больше НЕ влияют (см.
    ''' IsAllowedClient), но нужны графикам: IisLogReader.BuildHostsByHour не считает
    ''' заходы с этих адресов, иначе собственные проверки владельца искажали бы картину.
    ''' Список общий с Global.asax (HotelsApp.OwnerAccess.Ips).</summary>
    Private Shared ReadOnly OwnerIps As String() = OwnerAccess.Ips

    ''' <summary>Разные адреса по часам за выбранные сутки.</summary>
    Protected HostsStats As IisHostsByHourStats = Nothing

    ''' <summary>
    ''' Сутки графика по МОСКОВСКОМУ времени — как их понимает человек, который смотрит.
    '''
    ''' Оба источника хранят время в UTC: журнал IIS пишет его так сам, clicked_at ставится
    ''' через SYSUTCDATETIME. Перевод делается при чтении, и у обоих графиков одинаково —
    ''' иначе две картинки на одной странице разъехались бы на три часа, а сравнение их и
    ''' есть главное.
    '''
    ''' Московские сутки в источниках лежат двумя кусками: с 21:00 предыдущего дня по UTC и
    ''' до 21:00 выбранного. Это учтено и при отборе файлов журнала, и в границах запроса к
    ''' базе.
    ''' </summary>
    Protected ChartDay As Date = Date.MinValue

    ''' <summary>
    ''' Вторые сутки — для сравнения. Выбираются своим параметром (?day2=ГГГГ-ММ-ДД), по
    ''' умолчанию это день перед основным: чаще всего сравнивают с предыдущим.
    '''
    ''' Зачем вообще вторая картинка. Одни сутки показывают форму дня, но не отвечают на
    ''' главный вопрос — это много или мало. Ответ даёт только соседний день рядом, на
    ''' одном экране: вчера в три часа ночи было столько же или это сегодняшний всплеск.
    ''' </summary>
    Protected ChartDay2 As Date = Date.MinValue

    ''' <summary>Свод по часам за вторые сутки. Отбор и код ответа те же, что у первых:
    ''' сравнивать можно только одинаково посчитанное.</summary>
    Protected HostsStats2 As IisHostsByHourStats = Nothing

    ''' <summary>
    ''' Общий потолок для высоты столбиков обеих картинок.
    '''
    ''' Это и есть главное в сравнении. Считай каждый график от своего максимума — и день
    ''' с тремя посетителями нарисуется точно так же, как день с тремя тысячами: обе
    ''' картинки «до потолка», разница не видна вовсе. Поэтому меряем обе одной меркой —
    ''' большим из двух максимумов.
    ''' </summary>
    Protected ChartScaleMax As Integer = 0

    ''' <summary>Клики по карточкам по часам тех же суток, из таблицы PartnerClicks.
    ''' Двадцать четыре числа, включая нули: час без кликов должен быть нулевым столбиком,
    ''' а не дырой.</summary>
    ''' <summary>
    ''' Шаг нижнего графика в минутах: 60 (по часам) или 10.
    '''
    ''' Десятиминутный шаг нужен не для красоты. Клики — событие редкое: за час их бывает
    ''' пять-десять, и часовой столбик показывает только "были". А вот пришли они ровной
    ''' струйкой или все шесть в одну минуту — вопрос по существу: второе означает не
    ''' интерес, а чей-то перебор. На часовом шаге эта разница не видна вовсе.
    ''' </summary>
    Protected ClickStepMinutes As Integer = 60

    ''' <summary>Клики по вёдрам: 24 ведра при часовом шаге, 144 при десятиминутном.</summary>
    Protected ClickBuckets As Integer() = New Integer(23) {}

    ''' <summary>Разные адреса, кликавшие в этом ведре. Высота столбиков считается именно по
    ''' ним, а не по числу кликов: верхний график тоже про адреса, и только при одной мерке
    ''' две картинки можно сравнивать. К тому же десять кликов одного человека — это один
    ''' заинтересованный, а не десять.</summary>
    Protected ClickHostBuckets As Integer() = New Integer(23) {}

    Protected ClickTotal As Integer = 0

    ''' <summary>Разных адресов за сутки целиком. Считается отдельным запросом, а НЕ суммой
    ''' по часам: один и тот же человек, кликавший в разные часы, в сумме по часам был бы
    ''' посчитан дважды.</summary>
    Protected ClickTotalHosts As Integer = 0

    Protected ClickMax As Integer = 0
    Protected ClickError As String = ""

    ''' <summary>
    ''' Те же вёдра за вторые сутки (ChartDay2) — подложкой под столбиками первых.
    '''
    ''' День выбирается тот же самый, что и у верхнего графика: один параметр ?day2= на
    ''' обе картинки. Два разных дня сравнения на одной странице человек бы не удержал в
    ''' голове, да и вопрос у обоих графиков один — "вчера было так же или нет".
    ''' </summary>
    Protected ClickBuckets2 As Integer() = New Integer(23) {}

    ''' <summary>Разные адреса вторых суток по вёдрам: по ним и рисуется подложка —
    ''' столбики первых суток считаются так же (см. ClickHostBuckets).</summary>
    Protected ClickHostBuckets2 As Integer() = New Integer(23) {}

    Protected ClickTotal2 As Integer = 0

    ''' <summary>Разных адресов за вторые сутки целиком — тем же отдельным запросом и по
    ''' той же причине, что и за первые (см. ClickTotalHosts).</summary>
    Protected ClickTotalHosts2 As Integer = 0

    Protected ClickMax2 As Integer = 0

    ''' <summary>
    ''' Общая мерка для высоты столбиков обоих дней — большее из двух максимумов.
    '''
    ''' Та же причина, что и у верхнего графика (см. ChartScaleMax): считай каждый день от
    ''' своего максимума — и день с тремя кликавшими нарисуется точно так же, как день с
    ''' тремя сотнями.
    ''' </summary>
    Protected ClickScaleMax As Integer = 0

    ''' <summary>Выбранный партнёр, "" — все.</summary>
    Protected ClickPartner As String = ""

    ''' <summary>Партнёры для кнопок: те, что реально встречаются в таблице. Список не зашит
    ''' в код намеренно — появится третий партнёр, появится и в фильтре сам.</summary>
    Protected ClickPartners As New List(Of ChartPartnerOption)

    ''' <summary>Какой код ответа показывает график.</summary>
    Protected ChartStatus As String = "200"

    ''' <summary>Допустимые значения фильтра и подписи к ним, через двоеточие. Список один
    ''' на проверку адреса и на кнопки, чтобы они не разошлись.</summary>
    Protected Const ChartStatusChoices As String = "200:успешные 200,403:отказы 403,404:ненайденные 404,5xx:ошибки сервера,:все коды"

    Protected Sub Page_Load(sender As Object, e As EventArgs) Handles Me.Load
        If Not IsAllowedClient() Then
            DenyAccess()
            Return
        End If

        ResolveChartDay()
        ResolveChartDay2()
        ResolveChartStatus()

        ' Свой адрес из свода исключаем тем же списком, по которому раньше пускали на
        ' страницу: смотреть в нём на себя бессмысленно.
        HostsStats = IisLogReader.BuildHostsByHour(ChartDay, ChartStatus, OwnerIps)

        ' Вторые сутки тем же вызовом и с тем же отбором — см. ChartDay2.
        HostsStats2 = IisLogReader.BuildHostsByHour(ChartDay2, ChartStatus, OwnerIps)

        ChartScaleMax = Math.Max(If(HostsStats Is Nothing, 0, HostsStats.MaxHosts),
                                 If(HostsStats2 Is Nothing, 0, HostsStats2.MaxHosts))

        ResolveClickPartner()
        ResolveClickStep()
        LoadClickBuckets()
    End Sub

    ''' <summary>Сутки графика из адреса (?day=ГГГГ-ММ-ДД). По умолчанию сегодняшние по UTC.</summary>
    Private Sub ResolveChartDay()
        Dim raw As String = Q("day").Trim()
        Dim parsed As DateTime

        If raw <> "" AndAlso DateTime.TryParseExact(raw, "yyyy-MM-dd", CultureInfo.InvariantCulture,
                                                    DateTimeStyles.None, parsed) Then
            ChartDay = parsed.Date
            Return
        End If

        ChartDay = DateTime.UtcNow.Date
    End Sub

    ''' <summary>
    ''' Вторые сутки из адреса (?day2=ГГГГ-ММ-ДД). По умолчанию — день перед основным.
    '''
    ''' Совпадение с основным днём допускаем: человек волен сравнить сутки с ними же,
    ''' и запрещать это значило бы спорить с ним на ровном месте.
    ''' </summary>
    Private Sub ResolveChartDay2()
        Dim raw As String = Q("day2").Trim()
        Dim parsed As DateTime

        If raw <> "" AndAlso DateTime.TryParseExact(raw, "yyyy-MM-dd", CultureInfo.InvariantCulture,
                                                    DateTimeStyles.None, parsed) Then
            ChartDay2 = parsed.Date
            Return
        End If

        ChartDay2 = ChartDay.AddDays(-1)
    End Sub

    ''' <summary>
    ''' Код ответа из адреса (?status=403). Принимаются только значения из ChartStatusChoices;
    ''' всё остальное — успешные 200, как по умолчанию. Чужое значение не принимаем, иначе
    ''' график молча показал бы пустоту вместо ответа.
    '''
    ''' Пустое значение (?status=) разрешено и означает "все коды", поэтому "параметра нет"
    ''' и "параметр пустой" приходится различать явно.
    ''' </summary>
    Private Sub ResolveChartStatus()
        Dim raw As String = Request.QueryString("status")

        If raw Is Nothing Then
            ChartStatus = "200"
            Return
        End If

        raw = raw.Trim()

        For Each choice As String In ChartStatusChoices.Split(","c)
            Dim value As String = choice.Split(":"c)(0)

            If String.Equals(raw, value, StringComparison.OrdinalIgnoreCase) Then
                ChartStatus = value
                Return
            End If
        Next

        ChartStatus = "200"
    End Sub

    Protected Function ChartStatusList() As List(Of String)
        Return ChartStatusChoices.Split(","c).ToList()
    End Function

    ''' <summary>Значение из записи "код:подпись".</summary>
    Protected Function ChoiceValue(choice As String) As String
        Return choice.Split(":"c)(0)
    End Function

    ''' <summary>Подпись из записи "код:подпись".</summary>
    Protected Function ChoiceLabel(choice As String) As String
        Dim parts As String() = choice.Split(":"c)

        If parts.Length < 2 Then
            Return choice
        End If

        Return parts(1)
    End Function

    ''' <summary>Подпись выбранного кода — для заголовка.</summary>
    Protected Function ChartStatusCaption() As String
        For Each choice As String In ChartStatusChoices.Split(","c)
            If ChoiceValue(choice) = ChartStatus Then
                Return ChoiceLabel(choice)
            End If
        Next

        Return ""
    End Function

    ''' <summary>
    ''' Адрес страницы со всеми тремя настройками. Сборщик один на все кнопки намеренно:
    ''' настроек стало три (сутки, код ответа, партнёр), и собирай их каждая кнопка сама —
    ''' однажды какая-нибудь потеряла бы чужую. А потерянная настройка выглядит не как
    ''' ошибка, а как "почему-то сбросилось", и ищут её долго.
    ''' </summary>
    Private Function ChartLink(day As Date, status As String, partner As String, stepMinutes As Integer) As String
        Return ChartLink(day, ChartDay2, status, partner, stepMinutes)
    End Function

    ''' <summary>То же, но с явными вторыми сутками — для кнопок нижнего графика.</summary>
    Private Function ChartLink(day As Date, day2 As Date, status As String, partner As String,
                               stepMinutes As Integer) As String
        Dim url As String = "/charts?day=" & day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) &
                            "&day2=" & day2.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) &
                            "&status=" & HttpUtility.UrlEncode(If(status, ""))

        If partner <> "" Then
            url &= "&partner=" & HttpUtility.UrlEncode(partner)
        End If

        ' Шаг — такой же параметр сборщика, как и остальные, а не добавка поверх готового
        ' адреса. Иначе кнопка "по часам" получала бы &step=10 от текущего состояния и
        ' никогда не срабатывала.
        If stepMinutes = 10 Then
            url &= "&step=10"
        End If

        Return url
    End Function

    ''' <summary>Адрес с другим кодом ответа; сутки и партнёр сохраняются.</summary>
    Protected Function StatusLink(status As String) As String
        Return ChartLink(ChartDay, status, ClickPartner, ClickStepMinutes)
    End Function

    ''' <summary>Адрес за другие сутки; код ответа и партнёр сохраняются.</summary>
    Protected Function DayLink(offsetDays As Integer) As String
        Return ChartLink(ChartDay.AddDays(offsetDays), ChartStatus, ClickPartner, ClickStepMinutes)
    End Function

    ''' <summary>Адрес с другим партнёром; сутки и код ответа сохраняются.</summary>
    Protected Function PartnerLink(partner As String) As String
        Return ChartLink(ChartDay, ChartStatus, partner, ClickStepMinutes)
    End Function

    ''' <summary>Можно ли листать вперёд: будущих суток в журналах нет.</summary>
    Protected Function HasNextDay() As Boolean
        Return ChartDay < DateTime.UtcNow.Date
    End Function

    ''' <summary>Адрес с другими вторыми сутками; всё остальное сохраняется.</summary>
    Protected Function Day2Link(offsetDays As Integer) As String
        Return ChartLink(ChartDay, ChartDay2.AddDays(offsetDays), ChartStatus, ClickPartner, ClickStepMinutes)
    End Function

    ''' <summary>Можно ли листать вторые сутки вперёд.</summary>
    Protected Function HasNextDay2() As Boolean
        Return ChartDay2 < DateTime.UtcNow.Date
    End Function

    ''' <summary>Значение для поля выбора даты: ГГГГ-ММ-ДД, как его понимает input type=date.</summary>
    Protected Function DayValue(day As Date) As String
        Return day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
    End Function

    ''' <summary>Сегодняшние сутки по UTC — потолок для поля выбора: будущего в журналах нет.</summary>
    Protected Function TodayValue() As String
        Return DayValue(DateTime.UtcNow.Date)
    End Function

    ''' <summary>
    ''' Высота столбика в процентах от самого высокого.
    '''
    ''' Ноль остаётся нулём: пустой час должен быть виден как пустой. А всё ненулевое
    ''' поднимаем минимум до двух процентов — иначе час с одним посетителем на фоне часа с
    ''' тысячей превращается в невидимую полоску, и график врёт, будто там никого не было.
    ''' </summary>
    Protected Function BarHeight(hosts As Integer) As String
        ' Мерка общая на обе картинки, см. ChartScaleMax: только так рядом стоящие сутки
        ' можно сравнивать глазами.
        If hosts <= 0 OrElse ChartScaleMax <= 0 Then
            Return "0"
        End If

        Dim percent As Double = CDbl(hosts) * 100.0 / CDbl(ChartScaleMax)

        If percent < 2 Then
            percent = 2
        End If

        Return percent.ToString("F1", CultureInfo.InvariantCulture)
    End Function

    ''' <summary>
    ''' Есть ли что накладывать: свод за вторые сутки построен и не пуст.
    '''
    ''' Пустые сутки сравнением не считаем: столбики подложки были бы нулевыми, а подпись
    ''' под картинкой обещала бы сравнение, которого нет.
    ''' </summary>
    Protected Function ShowCompare() As Boolean
        Return HostsStats2 IsNot Nothing AndAlso HostsStats2.ErrorText = "" AndAlso HostsStats2.MaxHosts > 0
    End Function

    ''' <summary>
    ''' Адреса за этот час во вторых сутках. Ищем по номеру часа, а не по порядку в списке:
    ''' порядок у двух сводов совпадать не обязан, а час — это час.
    ''' </summary>
    Protected Function CompareHosts(hour As Integer) As Integer
        If HostsStats2 Is Nothing OrElse HostsStats2.Hours Is Nothing Then
            Return 0
        End If

        For Each bucket As IisHourBucket In HostsStats2.Hours
            If bucket.Hour = hour Then
                Return bucket.Hosts
            End If
        Next

        Return 0
    End Function

    ''' <summary>Подпись часа: 00, 01 … 23.</summary>
    Protected Function HourLabel(hour As Integer) As String
        Return hour.ToString("00", CultureInfo.InvariantCulture)
    End Function

    ''' <summary>Подписи под столбиками ставим не у всех: двадцать четыре числа в ряд
    ''' сливаются. Каждый третий час — шаг, при котором ряд читается и на телефоне.</summary>
    Protected Function ShowHourLabel(hour As Integer) As Boolean
        Return (hour Mod 3) = 0
    End Function

    ''' <summary>Шаг нижнего графика из адреса (?step=10). Любое другое значение — часовой
    ''' шаг: промежуточных шагов нет, а молча принимать ?step=7 значило бы рисовать картинку,
    ''' подписи к которой никто не поймёт.</summary>
    Private Sub ResolveClickStep()
        If Q("step").Trim() = "10" Then
            ClickStepMinutes = 10
        Else
            ClickStepMinutes = 60
        End If

        Dim count As Integer = 1440 \ ClickStepMinutes
        ClickBuckets = New Integer(count - 1) {}
        ClickHostBuckets = New Integer(count - 1) {}
        ClickBuckets2 = New Integer(count - 1) {}
        ClickHostBuckets2 = New Integer(count - 1) {}
    End Sub

    ''' <summary>Партнёр из адреса (?partner=). Проверять значение не нужно: оно уходит
    ''' параметром команды, и чего бы в нём ни прислали, это будет значением для сравнения,
    ''' а не куском запроса. Несуществующий партнёр даст пустой график — честный ответ на
    ''' вопрос "сколько у него кликов".</summary>
    Private Sub ResolveClickPartner()
        ClickPartner = Q("partner").Trim()
    End Sub

    ''' <summary>
    ''' Клики по часам за выбранные сутки и список партнёров — одним подключением.
    '''
    ''' Часы считает сама база (DATEPART), а не мы перебором строк: за сутки кликов могут
    ''' быть тысячи, и тащить их все в приложение ради двадцати четырёх чисел незачем.
    '''
    ''' Границы суток переводятся в UTC... точнее, НЕ переводятся: clicked_at пишется через
    ''' SYSUTCDATETIME, и сутки здесь те же UTC, что и у верхнего графика. Это осознанно —
    ''' два графика на одной странице с разными шкалами времени сравнивать было бы нельзя.
    ''' На /clicks время показано московское, и там это сказано; здесь UTC, и сказано тоже.
    ''' </summary>
    Private Sub LoadClickBuckets()
        Dim settings As ConnectionStringSettings = ConfigurationManager.ConnectionStrings(HotelsDb.ConnectionStringName)

        If settings Is Nothing Then
            ClickError = "В web.config не найдена строка подключения с именем " & HotelsDb.ConnectionStringName & "."
            Return
        End If

        Try
            Using connection As New SqlConnection(settings.ConnectionString)
                connection.Open()

                LoadClickPartners(connection)

                LoadDayClicks(connection, DayStartUtc(ChartDay), ClickBuckets, ClickHostBuckets,
                              ClickTotal, ClickMax)
                ClickTotalHosts = LoadDayClickHosts(connection, DayStartUtc(ChartDay))

                ' Вторые сутки тем же запросом и с тем же отбором: сравнивать можно только
                ' одинаково посчитанное (см. ChartDay2 у верхнего графика).
                LoadDayClicks(connection, DayStartUtc(ChartDay2), ClickBuckets2, ClickHostBuckets2,
                              ClickTotal2, ClickMax2)
                ClickTotalHosts2 = LoadDayClickHosts(connection, DayStartUtc(ChartDay2))

                ClickScaleMax = Math.Max(ClickMax, ClickMax2)
            End Using
        Catch ex As Exception
            ClickError = "Не удалось прочитать клики: " & ex.Message
        End Try
    End Sub

    ''' <summary>
    ''' Клики по вёдрам за одни сутки — в переданные массивы.
    '''
    ''' Вынесено из LoadClickBuckets затем, что суток теперь двое: первые рисуются
    ''' столбиками, вторые подложкой, и считать их надо ОДИНАКОВО. Два почти одинаковых
    ''' запроса рядом разошлись бы при первой же правке — скажем, фильтр по партнёру
    ''' добавили бы только в один.
    '''
    ''' Номер ведра считает база: сколько минут прошло от начала суток, делённое на шаг.
    ''' Так один запрос годится и для часового шага, и для десятиминутного, а главное —
    ''' сдвиг на московское время уже заложен в @fromDate, и отдельного DATEADD не нужно.
    ''' </summary>
    Private Sub LoadDayClicks(connection As SqlConnection, dayStartUtc As DateTime,
                              buckets As Integer(), hostBuckets As Integer(),
                              ByRef total As Integer, ByRef maxHosts As Integer)
        Dim sql As String =
            "SELECT DATEDIFF(minute, @fromDate, clicked_at) / @step AS b, COUNT(*) AS cnt, " &
            "COUNT(DISTINCT client_ip) AS hosts FROM " & HotelsDb.PartnerClicksTable &
            " WHERE clicked_at >= @fromDate AND clicked_at < @toDate"

        If ClickPartner <> "" Then
            sql &= " AND partner = @partner"
        End If

        sql &= " GROUP BY DATEDIFF(minute, @fromDate, clicked_at) / @step"

        Using command As New SqlCommand(sql, connection)
            command.Parameters.Add("@fromDate", SqlDbType.DateTime2).Value = dayStartUtc
            command.Parameters.Add("@toDate", SqlDbType.DateTime2).Value = dayStartUtc.AddDays(1)
            command.Parameters.Add("@step", SqlDbType.Int).Value = ClickStepMinutes

            If ClickPartner <> "" Then
                command.Parameters.Add("@partner", SqlDbType.VarChar, 32).Value = ClickPartner
            End If

            Using reader As SqlDataReader = command.ExecuteReader()
                While reader.Read()
                    Dim bucket As Integer = Convert.ToInt32(reader(0))
                    Dim count As Integer = Convert.ToInt32(reader(1))
                    Dim hosts As Integer = Convert.ToInt32(reader(2))

                    If bucket >= 0 AndAlso bucket < buckets.Length Then
                        buckets(bucket) = count
                        hostBuckets(bucket) = hosts
                        total += count

                        ' Максимум по адресам, а не по кликам: по ним и рисуем.
                        If hosts > maxHosts Then
                            maxHosts = hosts
                        End If
                    End If
                End While
            End Using
        End Using
    End Sub

    ''' <summary>
    ''' Разных адресов за сутки целиком — отдельным запросом.
    '''
    ''' Отдельным потому, что сумма по часам дала бы другое, большее число: человек,
    ''' кликнувший в десять утра и в семь вечера, попал бы в неё дважды. Сутки — это сутки,
    ''' и считать их надо по суткам.
    ''' </summary>
    Private Function LoadDayClickHosts(connection As SqlConnection, dayStartUtc As DateTime) As Integer
        Dim sql As String =
            "SELECT COUNT(DISTINCT client_ip) FROM " & HotelsDb.PartnerClicksTable &
            " WHERE clicked_at >= @fromDate AND clicked_at < @toDate"

        If ClickPartner <> "" Then
            sql &= " AND partner = @partner"
        End If

        Using command As New SqlCommand(sql, connection)
            command.Parameters.Add("@fromDate", SqlDbType.DateTime2).Value = dayStartUtc
            command.Parameters.Add("@toDate", SqlDbType.DateTime2).Value = dayStartUtc.AddDays(1)

            If ClickPartner <> "" Then
                command.Parameters.Add("@partner", SqlDbType.VarChar, 32).Value = ClickPartner
            End If

            Return Convert.ToInt32(command.ExecuteScalar())
        End Using
    End Function

    ''' <summary>Партнёры с числом кликов — по всей таблице, без учёта выбранных суток.
    ''' Иначе выбранный партнёр исчезал бы из собственного списка в день, когда у него нет
    ''' ни одного клика, и переключить фильтр обратно стало бы нечем.</summary>
    Private Sub LoadClickPartners(connection As SqlConnection)
        Dim sql As String =
            "SELECT partner, COUNT(*) AS cnt FROM " & HotelsDb.PartnerClicksTable &
            " WHERE partner IS NOT NULL AND partner <> '' GROUP BY partner ORDER BY COUNT(*) DESC"

        Using command As New SqlCommand(sql, connection)
            Using reader As SqlDataReader = command.ExecuteReader()
                While reader.Read()
                    Dim item As New ChartPartnerOption()
                    item.Value = Convert.ToString(reader(0))
                    item.Label = item.Value
                    item.Count = Convert.ToInt32(reader(1))
                    ClickPartners.Add(item)
                End While
            End Using
        End Using
    End Sub

    ''' <summary>Время начала ведра: "14" при часовом шаге, "14:20" при десятиминутном.
    ''' При часовом шаге минуты не пишем — они всегда нулевые, и подпись только
    ''' загромождала бы ось.</summary>
    Protected Function BucketLabel(index As Integer) As String
        Dim moment As DateTime = ChartDay.AddMinutes(index * ClickStepMinutes)

        If ClickStepMinutes >= 60 Then
            Return moment.ToString("HH", CultureInfo.InvariantCulture)
        End If

        Return moment.ToString("HH:mm", CultureInfo.InvariantCulture)
    End Function

    ''' <summary>
    ''' Подписывать ли это ведро на оси.
    '''
    ''' При часовом шаге — каждый третий час: двадцать четыре числа в ряд сливаются.
    ''' При десятиминутном — только круглые часы, то есть каждое шестое ведро: сто сорок
    ''' четыре подписи не поместятся никуда, а по часам ось остаётся читаемой.
    ''' </summary>
    Protected Function ShowBucketLabel(index As Integer) As Boolean
        If ClickStepMinutes >= 60 Then
            Return (index Mod 3) = 0
        End If

        Return (index Mod 6) = 0
    End Function

    ''' <summary>Подпись ведра для подсказки: "14:00-15:00" или "14:20-14:30". Промежуток,
    ''' а не момент: столбик считает всё, что случилось внутри него.</summary>
    Protected Function BucketRange(index As Integer) As String
        ' Имя startAt, а не from: From — служебное слово VB (запросы LINQ), и переменная с
        ' таким именем читается двусмысленно даже там, где компилятор её стерпит.
        Dim startAt As DateTime = ChartDay.AddMinutes(index * ClickStepMinutes)

        Return startAt.ToString("HH:mm", CultureInfo.InvariantCulture) & "-" &
               startAt.AddMinutes(ClickStepMinutes).ToString("HH:mm", CultureInfo.InvariantCulture)
    End Function

    ''' <summary>Адрес с другим шагом; остальное сохраняется.</summary>
    Protected Function StepLink(minutes As Integer) As String
        Return ChartLink(ChartDay, ChartStatus, ClickPartner, minutes)
    End Function

    ''' <summary>
    ''' Начало выбранных московских суток в UTC — с ним и сравнивается clicked_at, который
    ''' хранится в UTC. Смещение берём из IisLogReader: оно одно на оба графика, и держать
    ''' его в двух местах значило бы однажды сдвинуть картинки друг относительно друга.
    ''' </summary>
    Private Function DayStartUtc(day As Date) As DateTime
        Return day.AddHours(-IisLogReader.MoscowOffsetHours)
    End Function

    ''' <summary>
    ''' Есть ли что накладывать на нижний график: вторые сутки прочитаны и в них кто-то
    ''' кликал.
    '''
    ''' Пустые сутки сравнением не считаем — подложка была бы нулевой, а легенда обещала
    ''' бы сравнение, которого нет (то же правило, что у верхнего графика, см.
    ''' ShowCompare).
    ''' </summary>
    Protected Function ShowClickCompare() As Boolean
        Return ClickError = "" AndAlso ClickMax2 > 0
    End Function

    ''' <summary>Адреса вторых суток в этом ведре. Ведро — это промежуток от начала суток,
    ''' и у обоих дней он один и тот же: шаг общий, значит и номер ведра сравним
    ''' напрямую.</summary>
    Protected Function CompareClickHosts(index As Integer) As Integer
        If ClickHostBuckets2 Is Nothing OrElse index < 0 OrElse index >= ClickHostBuckets2.Length Then
            Return 0
        End If

        Return ClickHostBuckets2(index)
    End Function

    ''' <summary>Клики вторых суток в этом ведре — для подсказки и таблицы.</summary>
    Protected Function CompareClickCount(index As Integer) As Integer
        If ClickBuckets2 Is Nothing OrElse index < 0 OrElse index >= ClickBuckets2.Length Then
            Return 0
        End If

        Return ClickBuckets2(index)
    End Function

    ''' <summary>Показывать ли строку таблицы: ведро непустое хоть в одних сутках. Нулевые
    ''' строки при десятиминутном шаге читать невозможно — их сто сорок из ста сорока
    ''' четырёх (на графике нули нужны, там это форма дня).</summary>
    Protected Function ShowBucketRow(index As Integer) As Boolean
        Return ClickBuckets(index) > 0 OrElse (ShowClickCompare() AndAlso CompareClickCount(index) > 0)
    End Function

    ''' <summary>Высота столбика — по РАЗНЫМ АДРЕСАМ, а не по числу кликов. Правило то же,
    ''' что у верхнего графика: ноль остаётся нулём, всё ненулевое не ниже двух
    ''' процентов.</summary>
    Protected Function ClickBarHeight(count As Integer) As String
        ' Мерка общая на оба дня, см. ClickScaleMax.
        If count <= 0 OrElse ClickScaleMax <= 0 Then
            Return "0"
        End If

        Dim percent As Double = CDbl(count) * 100.0 / CDbl(ClickScaleMax)

        If percent < 2 Then
            percent = 2
        End If

        Return percent.ToString("F1", CultureInfo.InvariantCulture)
    End Function

    ''' <summary>
    ''' Пускать ли этого посетителя. То же правило, что у Stat.aspx: решает учётная запись
    ''' владельца (OwnerEmail), а не адрес. Почта сверяется без учёта регистра и пробелов
    ''' по краям, пустая почта не роняет страницу.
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
    ''' Отказать в доступе. Не вошедшему — на страницу входа: он не знает, что страница
    ''' есть, а после входа вернётся сюда же. Вошедшему под другой почтой — 404 без тела,
    ''' чтобы не подтверждать существование служебной страницы. Ровно так же на /stat.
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
    ''' разрядами — как на /stat и /clicks.</summary>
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
End Class

''' <summary>Партнёр в кнопках фильтра: значение для адреса, подпись и сколько у него
''' кликов всего. Имя своё, а не общее с Clicks.aspx.vb: страницы компилируются порознь,
''' и общий класс пришлось бы выносить в App_Code ради двух полей.</summary>
Public Class ChartPartnerOption
    Public Value As String = ""
    Public Label As String = ""
    Public Count As Integer
End Class
