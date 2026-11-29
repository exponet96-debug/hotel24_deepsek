Imports System
Imports System.Collections.Generic
Imports System.Configuration
Imports System.Data
Imports System.Data.SqlClient
Imports System.Globalization
Imports System.Security.Cryptography
Imports System.Text
Imports System.Web
Imports System.Web.Caching
Imports System.Web.Security

Namespace HotelsApp

    ''' <summary>
    ''' Одна запись посетителя из таблицы AspNetUsers — только те колонки, которые нужны
    ''' входу и личному кабинету. Остальные колонки таблицы (телефон, двухфакторная
    ''' проверка) мы не трогаем вовсе: заполнять их нам нечем.
    ''' </summary>
    Public Class AccountRow

        ''' <summary>Ключ записи строкой — он же едет в cookie.</summary>
        Public Property Id As String = ""

        ''' <summary>
        ''' Тот же ключ, но КАК ЕГО ВЕРНУЛА БАЗА. Нужен для последующих запросов по ключу:
        ''' тип колонки Id нам не подтверждён (в схеме ASP.NET Core Identity это
        ''' nvarchar(450), но никто не обещал, что здесь именно она), и подставлять в
        ''' параметр значение того же типа, что пришло, надёжнее, чем приводить его к
        ''' своему.
        ''' </summary>
        Public Property IdValue As Object = Nothing

        Public Property UserName As String = ""
        Public Property Email As String = ""
        Public Property PasswordHash As String = ""
        Public Property EmailConfirmed As Boolean = False

        ''' <summary>Стоит ли на записи запрет входа (LockoutEnd в будущем).</summary>
        Public Property Locked As Boolean = False

        ''' <summary>До какого времени запрет — словами, для сообщения человеку.</summary>
        Public Property LockedUntil As String = ""
    End Class

    ''' <summary>
    ''' Учётные записи посетителей: регистрация, вход, выход, подтверждение почты.
    '''
    ''' Записи лежат в ГОТОВОЙ таблице AspNetUsers (база z217499) — её создали не мы, и
    ''' схема у неё стандартная для ASP.NET Core Identity. Отсюда два следствия, которые и
    ''' определили устройство этого файла.
    '''
    ''' Первое: пароль хранится в том виде, в каком его пишет и читает сам Identity
    ''' (PasswordHasher, формат версии 3) — первый байт 0x01, дальше номер алгоритма,
    ''' число повторов, длина соли, соль и ключ, всё вместе в base64. Формат этот открытый
    ''' и описан у Microsoft; повторён он здесь затем, чтобы запись, созданную нашей
    ''' страницей, мог проверить и любой другой код над этой же таблицей — и наоборот,
    ''' чтобы мы пускали человека, которого зарегистрировали не мы. Выдумай мы свой формат
    ''' — таблица стала бы общей только на вид.
    '''
    ''' Второе: мы не трогаем ни одной колонки, которой нет в стандартной схеме, и не
    ''' считаем, что у нас есть права на что-то кроме SELECT, INSERT и одного UPDATE
    ''' (подтверждение почты). Запрет входа (LockoutEnd) мы ЧИТАЕМ и уважаем, но не
    ''' выставляем: тип этой колонки нам не подтверждён, а перебор пароля ограничен своими
    ''' счётчиками в памяти приложения.
    ''' </summary>
    Public Class Accounts

        ' ---- cookie входа ----

        ''' <summary>
        ''' Имя cookie с отметкой "это такой-то посетитель". Внутри — ключ записи, почта и
        ''' время выдачи, подписанные ключом приложения (MachineKey), как у отметки о
        ''' пройденной капче (BrowserChallenge). Подделать нельзя, протухает сама.
        ''' </summary>
        Public Const AuthCookieName As String = "h24_id"

        ''' <summary>Имя cookie с разовым ключом формы — от отправки формы с чужого сайта.</summary>
        Public Const FormCookieName As String = "h24_fk"

        Private Const AuthPurpose As String = "hotel24.account.auth"
        Private Const ConfirmPurpose As String = "hotel24.account.confirm"

        ''' <summary>Сколько дней держится вход.</summary>
        Public Const AuthDays As Integer = 30

        ''' <summary>Сколько дней годна ссылка подтверждения почты.</summary>
        Public Const ConfirmDays As Integer = 3

        ''' <summary>Куда ведут ссылки в письмах. Тот же адрес, что у IndexNow.</summary>
        Private Const SiteHost As String = "https://www.hotel24.ru"

        ' ---- требования к почте и паролю ----

        Private Const PasswordMinLength As Integer = 8
        Private Const PasswordMaxLength As Integer = 128

        ''' <summary>Длина колонок Email/UserName в стандартной схеме Identity.</summary>
        Private Const EmailMaxLength As Integer = 256

        ' ---- потолки, чтобы ручку не использовали как инструмент ----
        '
        ' Регистрация пишет в базу, вход проверяет пароль — и то и другое открыто всем.
        ' Счётчики живут в памяти приложения (HttpRuntime.Cache), как у писем в ChatMail и
        ' у запросов в чат: лишней таблицы не нужно, а после выкладки счётчики обнуляются —
        ' для защиты от перебора это не страшно, выкладки редки.

        Private Const RegistrationsPerHourPerIp As Integer = 3
        Private Const SignInsPerHourPerIp As Integer = 30
        Private Const FailuresPerEmail As Integer = 5
        Private Const FailureWindowMinutes As Integer = 15

        ''' <summary>
        ''' Сколько повторов в PBKDF2 у новых паролей. Число лежит ВНУТРИ самой записи
        ''' пароля, поэтому менять его можно когда угодно: старые записи продолжат
        ''' проверяться со своим числом. 100 000 — то же, что у свежего ASP.NET Core
        ''' Identity; на сервере это десятки миллисекунд на один вход.
        ''' </summary>
        Private Const IterationCount As Integer = 100000

        Private Const SaltBytes As Integer = 16
        Private Const SubkeyBytes As Integer = 32

        ''' <summary>Ключ, под которым лежит разобранная cookie входа в пределах запроса.</summary>
        Private Const CurrentItemKey As String = "hotel24.account.current"

        ''' <summary>Ключ, под которым лежит ответ базы про колонку Id.</summary>
        Private Const IdentityCacheKey As String = "hotel24.account.idcolumn"

        ' =====================================================================
        '  Пароль: формат ASP.NET Core Identity
        ' =====================================================================

        ''' <summary>
        ''' Запись пароля в формате Identity версии 3:
        '''   0x01 | номер алгоритма (4 байта) | число повторов (4) | длина соли (4) | соль | ключ
        ''' Все числа — старшим байтом вперёд, всё вместе — base64.
        ''' </summary>
        Public Shared Function HashPassword(password As String) As String
            Dim salt As Byte() = RandomBytes(SaltBytes)
            Dim subkey As Byte() = Pbkdf2(password, salt, IterationCount, HashAlgorithmName.SHA256, SubkeyBytes)

            ' Имя не buffer: VB не различает регистр, и локальная buffer затенила бы класс
            ' System.Buffer, которым тут же и копируем. На таком затенении в этом проекте
            ' уже падала сборка (параметр maxTokens против функции MaxTokens).
            Dim blob As Byte() = New Byte(13 + salt.Length + subkey.Length - 1) {}

            blob(0) = &H1
            WriteUInt32(blob, 1, 1UI)
            WriteUInt32(blob, 5, CUInt(IterationCount))
            WriteUInt32(blob, 9, CUInt(salt.Length))

            Buffer.BlockCopy(salt, 0, blob, 13, salt.Length)
            Buffer.BlockCopy(subkey, 0, blob, 13 + salt.Length, subkey.Length)

            Return Convert.ToBase64String(blob)
        End Function

        ''' <summary>
        ''' Сходится ли пароль с записью. Понимаем оба формата Identity: версию 3 (0x01) и
        ''' старую версию 2 (0x00) — вторая нужна, если записи в таблице делал код старых
        ''' лет. Любая порча записи — это "не сходится", а не исключение: в колонке может
        ''' оказаться что угодно, падать из-за этого нельзя.
        ''' </summary>
        Public Shared Function VerifyPassword(storedHash As String, password As String) As Boolean
            If String.IsNullOrEmpty(storedHash) OrElse String.IsNullOrEmpty(password) Then
                Return False
            End If

            Dim blob As Byte()

            Try
                blob = Convert.FromBase64String(storedHash)
            Catch ex As Exception
                Return False
            End Try

            If blob Is Nothing OrElse blob.Length < 1 Then
                Return False
            End If

            Try
                If blob(0) = &H0 Then
                    Return VerifyVersion2(blob, password)
                End If

                If blob(0) = &H1 Then
                    Return VerifyVersion3(blob, password)
                End If
            Catch ex As Exception
                Return False
            End Try

            Return False
        End Function

        ''' <summary>Версия 2: 0x00 | соль 16 байт | ключ 32 байта, PBKDF2-SHA1, 1000 повторов.</summary>
        Private Shared Function VerifyVersion2(blob As Byte(), password As String) As Boolean
            If blob.Length <> 1 + 16 + 32 Then
                Return False
            End If

            Dim salt As Byte() = New Byte(15) {}
            Dim expected As Byte() = New Byte(31) {}

            Buffer.BlockCopy(blob, 1, salt, 0, 16)
            Buffer.BlockCopy(blob, 17, expected, 0, 32)

            Dim actual As Byte() = Pbkdf2(password, salt, 1000, HashAlgorithmName.SHA1, 32)

            Return SameBytes(expected, actual)
        End Function

        ''' <summary>Версия 3 — числа читаем из самой записи, а не берём свои.</summary>
        Private Shared Function VerifyVersion3(blob As Byte(), password As String) As Boolean
            If blob.Length < 13 Then
                Return False
            End If

            Dim algorithm As UInteger = ReadUInt32(blob, 1)
            Dim iterations As UInteger = ReadUInt32(blob, 5)
            Dim saltLength As UInteger = ReadUInt32(blob, 9)

            ' Числа из записи задают нашу же работу, поэтому проверяем их на здравость:
            ' испорченная запись с миллиардом повторов заняла бы сервер надолго.
            If saltLength < 8UI OrElse saltLength > 1024UI Then
                Return False
            End If

            If iterations < 1UI OrElse iterations > 1000000UI Then
                Return False
            End If

            Dim subkeyLength As Integer = blob.Length - 13 - CInt(saltLength)

            If subkeyLength < 16 Then
                Return False
            End If

            Dim hash As HashAlgorithmName

            If algorithm = 0UI Then
                hash = HashAlgorithmName.SHA1
            ElseIf algorithm = 1UI Then
                hash = HashAlgorithmName.SHA256
            ElseIf algorithm = 2UI Then
                hash = HashAlgorithmName.SHA512
            Else
                Return False
            End If

            Dim salt As Byte() = New Byte(CInt(saltLength) - 1) {}
            Dim expected As Byte() = New Byte(subkeyLength - 1) {}

            Buffer.BlockCopy(blob, 13, salt, 0, CInt(saltLength))
            Buffer.BlockCopy(blob, 13 + CInt(saltLength), expected, 0, subkeyLength)

            Dim actual As Byte() = Pbkdf2(password, salt, CInt(iterations), hash, subkeyLength)

            Return SameBytes(expected, actual)
        End Function

        Private Shared Function Pbkdf2(password As String, salt As Byte(), iterations As Integer,
                                       algorithm As HashAlgorithmName, length As Integer) As Byte()
            Using kdf As New Rfc2898DeriveBytes(password, salt, iterations, algorithm)
                Return kdf.GetBytes(length)
            End Using
        End Function

        ''' <summary>
        ''' Сравнение байт за одно и то же время при любом расхождении. Обычное сравнение
        ''' выходит на первом несовпавшем байте, и по времени ответа можно подбирать ключ
        ''' побайтно. В .NET Framework готового FixedTimeEquals нет, поэтому своим циклом.
        ''' </summary>
        Private Shared Function SameBytes(first As Byte(), second As Byte()) As Boolean
            If first Is Nothing OrElse second Is Nothing Then
                Return False
            End If

            If first.Length <> second.Length Then
                Return False
            End If

            Dim different As Integer = 0

            For index As Integer = 0 To first.Length - 1
                different = different Or (CInt(first(index)) Xor CInt(second(index)))
            Next

            Return different = 0
        End Function

        ''' <summary>
        ''' Число в четыре байта, старшим вперёд. Делением и остатком, а не сдвигами: у
        ''' беззнаковых типов в VB сдвиги есть, но спорить о них с компилятором, которого у
        ''' нас под рукой нет, незачем.
        ''' </summary>
        Private Shared Sub WriteUInt32(target As Byte(), offset As Integer, value As UInteger)
            target(offset) = CByte(value \ 16777216UI)
            target(offset + 1) = CByte((value \ 65536UI) Mod 256UI)
            target(offset + 2) = CByte((value \ 256UI) Mod 256UI)
            target(offset + 3) = CByte(value Mod 256UI)
        End Sub

        Private Shared Function ReadUInt32(source As Byte(), offset As Integer) As UInteger
            Return CUInt(source(offset)) * 16777216UI +
                   CUInt(source(offset + 1)) * 65536UI +
                   CUInt(source(offset + 2)) * 256UI +
                   CUInt(source(offset + 3))
        End Function

        Private Shared Function RandomBytes(count As Integer) As Byte()
            Dim bytes As Byte() = New Byte(count - 1) {}

            Using rng As RandomNumberGenerator = RandomNumberGenerator.Create()
                rng.GetBytes(bytes)
            End Using

            Return bytes
        End Function

        Private Shared Function RandomHex(count As Integer) As String
            Return BitConverter.ToString(RandomBytes(count)).Replace("-", "").ToLowerInvariant()
        End Function

        ' =====================================================================
        '  Проверка того, что ввёл человек
        ' =====================================================================

        ''' <summary>
        ''' Почта в том виде, в каком мы её храним: без пробелов по краям. Регистр НЕ
        ''' меняем — человек написал Ivan@mail.ru, пусть так и останется в письмах. Для
        ''' поиска и сравнения есть отдельные колонки Normalized* (см. Normalize).
        ''' </summary>
        Public Shared Function CleanEmail(value As String) As String
            Dim text As String = If(value, "").Trim()

            If text.Length > EmailMaxLength Then
                text = text.Substring(0, EmailMaxLength)
            End If

            Return text
        End Function

        ''' <summary>
        ''' Тот же вид, в каком Identity держит колонки NormalizedEmail и
        ''' NormalizedUserName — заглавными буквами. Иначе наши записи искались бы его
        ''' кодом, а его — нашим, только по счастливой случайности.
        ''' </summary>
        Public Shared Function Normalize(value As String) As String
            Return If(value, "").Trim().ToUpperInvariant()
        End Function

        ''' <summary>Что не так с почтой — словами, или "" если всё в порядке.</summary>
        Public Shared Function EmailProblem(email As String) As String
            Dim text As String = CleanEmail(email)

            If text.Length = 0 Then
                Return "Напишите адрес почты."
            End If

            ' Проверка одна на весь сайт — та же, что у писем из чата: там она разбирает
            ' адрес тем же разборщиком, который потом и отправляет письмо. Второй набор
            ' правил рядом с первым однажды разошёлся бы с ним.
            If Not ChatMail.LooksLikeAddress(text) Then
                Return "Адрес почты выглядит неверно. Пример: ivan@mail.ru"
            End If

            Return ""
        End Function

        ''' <summary>Что не так с паролем — словами, или "" если всё в порядке.</summary>
        Public Shared Function PasswordProblem(password As String) As String
            Dim text As String = If(password, "")

            If text.Length = 0 Then
                Return "Придумайте пароль."
            End If

            If text.Length < PasswordMinLength Then
                Return "Пароль короче " & PasswordMinLength.ToString(CultureInfo.InvariantCulture) & " знаков."
            End If

            If text.Length > PasswordMaxLength Then
                Return "Пароль длиннее " & PasswordMaxLength.ToString(CultureInfo.InvariantCulture) & " знаков."
            End If

            Dim hasLetter As Boolean = False
            Dim hasDigit As Boolean = False

            For Each ch As Char In text
                If Char.IsLetter(ch) Then
                    hasLetter = True
                ElseIf Char.IsDigit(ch) Then
                    hasDigit = True
                End If
            Next

            If Not hasLetter OrElse Not hasDigit Then
                Return "В пароле нужны и буквы, и цифры."
            End If

            Return ""
        End Function

        ' =====================================================================
        '  Таблица: поиск, запись
        ' =====================================================================

        Private Shared Function ConnectionText() As String
            Dim settings As ConnectionStringSettings =
                ConfigurationManager.ConnectionStrings(HotelsDb.ConnectionStringName)

            If settings Is Nothing Then
                Return ""
            End If

            Return settings.ConnectionString
        End Function

        Private Const SelectColumns As String =
            "[Id],[UserName],[Email],[PasswordHash],[EmailConfirmed],[LockoutEnd]"

        ''' <summary>Запись по почте или "" — такой нет. Ошибка базы возвращается в detail.</summary>
        Public Shared Function FindByEmail(email As String, ByRef detail As String) As AccountRow
            Return ReadOne("[NormalizedEmail] = @key OR [NormalizedUserName] = @key",
                           Normalize(email), detail)
        End Function

        Public Shared Function FindById(id As String, ByRef detail As String) As AccountRow
            Return ReadOne("[Id] = @key", If(id, ""), detail)
        End Function

        Private Shared Function ReadOne(filter As String, key As String, ByRef detail As String) As AccountRow
            detail = ""

            Dim connect As String = ConnectionText()

            If connect.Length = 0 Then
                detail = "строка подключения " & HotelsDb.ConnectionStringName & " не найдена"
                Return Nothing
            End If

            Try
                Using connection As New SqlConnection(connect)
                    Using command As New SqlCommand(
                        "SELECT TOP 1 " & SelectColumns & " FROM " & HotelsDb.AspNetUsersTable &
                        " WHERE " & filter, connection)

                        command.Parameters.Add("@key", SqlDbType.NVarChar, 450).Value = key

                        connection.Open()

                        Using reader As SqlDataReader = command.ExecuteReader()
                            If Not reader.Read() Then
                                Return Nothing
                            End If

                            Return ReadRow(reader)
                        End Using
                    End Using
                End Using
            Catch ex As Exception
                detail = ex.Message
                Return Nothing
            End Try
        End Function

        Private Shared Function ReadRow(reader As SqlDataReader) As AccountRow
            Dim row As New AccountRow()

            row.IdValue = reader.GetValue(0)
            row.Id = TextOf(row.IdValue)
            row.UserName = TextOf(reader.GetValue(1))
            row.Email = TextOf(reader.GetValue(2))
            row.PasswordHash = TextOf(reader.GetValue(3))

            Dim confirmed As Object = reader.GetValue(4)

            If confirmed IsNot Nothing AndAlso Not TypeOf confirmed Is DBNull Then
                row.EmailConfirmed = Convert.ToBoolean(confirmed)
            End If

            ' Запрет входа. Тип колонки LockoutEnd нам не подтверждён (в стандартной схеме
            ' это datetimeoffset, но проверить нечем), поэтому разбираем оба возможных
            ' типа, а третий просто не читаем — "запрета нет" безопаснее догадки.
            Dim until As Object = reader.GetValue(5)

            If until IsNot Nothing AndAlso Not TypeOf until Is DBNull Then
                Dim moment As DateTime = DateTime.MinValue

                If TypeOf until Is DateTimeOffset Then
                    moment = CType(until, DateTimeOffset).UtcDateTime
                ElseIf TypeOf until Is DateTime Then
                    moment = DateTime.SpecifyKind(CType(until, DateTime), DateTimeKind.Utc)
                End If

                If moment > DateTime.UtcNow Then
                    row.Locked = True
                    row.LockedUntil = moment.ToString("dd.MM.yyyy HH:mm", CultureInfo.InvariantCulture) & " UTC"
                End If
            End If

            Return row
        End Function

        Private Shared Function TextOf(value As Object) As String
            If value Is Nothing OrElse TypeOf value Is DBNull Then
                Return ""
            End If

            Return Convert.ToString(value, CultureInfo.InvariantCulture)
        End Function

        ''' <summary>
        ''' Заполняется ли ключ записи самой базой (IDENTITY).
        '''
        ''' Зачем спрашивать. В стандартной схеме Identity ключ — строка, и её придумывает
        ''' приложение (мы кладём туда Guid). Но таблицу делали не мы, и если ключ там
        ''' считает сама база, наша вставка со своим Id упала бы. Один запрос к сведениям о
        ''' колонке снимает эту догадку совсем; ответ держим в памяти десять минут.
        '''
        ''' Нет ответа (нет прав на сведения, нет таблицы) — считаем, что ключ наш: это
        ''' стандартная схема, а если нет, вставка скажет об этом сама, и владелец увидит
        ''' сообщение базы на /register?diag=1.
        '''
        ''' Спрашиваем sys.columns ТОЙ ЖЕ базы, а не COLUMNPROPERTY: вторая считает номер
        ''' объекта в базе соединения, а строка подключения у нас к базе не привязана —
        ''' ответ был бы пустым безо всякой причины.
        ''' </summary>
        Private Shared Function IdIsAutomatic() As Boolean
            Dim cached As Object = HttpRuntime.Cache(IdentityCacheKey)

            If cached IsNot Nothing Then
                Return Convert.ToBoolean(cached)
            End If

            Dim automatic As Boolean = False
            Dim connect As String = ConnectionText()

            If connect.Length > 0 Then
                Try
                    Using connection As New SqlConnection(connect)
                        Using command As New SqlCommand(
                            "SELECT TOP 1 c.is_identity FROM [" & HotelsDb.StreetDatabaseName &
                            "].sys.columns c WHERE c.object_id = OBJECT_ID(@table) AND c.name = 'Id'",
                            connection)

                            command.Parameters.Add("@table", SqlDbType.NVarChar, 400).Value = HotelsDb.AspNetUsersTable

                            connection.Open()

                            Dim answer As Object = command.ExecuteScalar()

                            If answer IsNot Nothing AndAlso Not TypeOf answer Is DBNull Then
                                automatic = (Convert.ToInt32(answer) = 1)
                            End If
                        End Using
                    End Using
                Catch ex As Exception
                    automatic = False
                End Try
            End If

            HttpRuntime.Cache.Insert(IdentityCacheKey, automatic, Nothing,
                                     DateTime.UtcNow.AddMinutes(10), Cache.NoSlidingExpiration)

            Return automatic
        End Function

        ''' <summary>
        ''' Новая запись посетителя. Возвращает "" — записали, иначе текст для человека;
        ''' в detail ложится сообщение базы (его видит только владелец, см. /register?diag=1).
        '''
        ''' Что кладём в колонки:
        '''   Id                    — Guid строкой, как это делает Identity (или не кладём
        '''                           вовсе, если ключ считает база — см. IdIsAutomatic);
        '''   UserName = Email      — отдельного имени на сайте нет, вход по почте;
        '''   Normalized*           — то же заглавными, как ищет Identity;
        '''   EmailConfirmed = 0    — письмо ещё не подтверждено;
        '''   SecurityStamp,
        '''   ConcurrencyStamp      — Guid: Identity их только сравнивает, а не разбирает;
        '''   LockoutEnabled = 1    — как у новых записей Identity;
        '''   остальные нули.
        '''
        ''' Колонки PhoneNumber и LockoutEnd в запросе не упомянуты намеренно: в стандартной
        ''' схеме они пустые, и класть в них догадку незачем.
        ''' </summary>
        Public Shared Function Register(email As String, password As String,
                                        ByRef created As AccountRow, ByRef detail As String) As String
            created = Nothing
            detail = ""

            Dim clean As String = CleanEmail(email)
            Dim problem As String = EmailProblem(clean)

            If problem.Length > 0 Then
                Return problem
            End If

            problem = PasswordProblem(password)

            If problem.Length > 0 Then
                Return problem
            End If

            Return Create(clean, HashPassword(password), False, created, detail)
        End Function

        ''' <summary>
        ''' Запись для того, кто вошёл через Яндекс (см. App_Code/YandexLogin.vb).
        '''
        ''' Отличий от обычной регистрации два, и оба по делу:
        '''   пароля нет вовсе — в колонке PasswordHash остаётся пусто, и войти паролем в
        '''     такую запись нельзя (VerifyPassword на пустой записи всегда отвечает «нет»).
        '''     Так же это устроено и у самого Identity: учётная запись, заведённая внешним
        '''     входом, пароля не имеет, пока человек его не заведёт;
        '''   почта сразу подтверждённая — её подтвердил Яндекс, и просить человека ещё раз
        '''     ходить по ссылке из письма незачем.
        ''' </summary>
        Public Shared Function RegisterExternal(email As String,
                                                ByRef created As AccountRow, ByRef detail As String) As String
            created = Nothing
            detail = ""

            Dim clean As String = CleanEmail(email)
            Dim problem As String = EmailProblem(clean)

            If problem.Length > 0 Then
                Return problem
            End If

            Return Create(clean, "", True, created, detail)
        End Function

        ''' <summary>
        ''' Сама вставка — общая для обычной регистрации и для входа через Яндекс. Пустой
        ''' passwordHash означает запись без пароля, и в колонку кладётся NULL, а не пустая
        ''' строка: пустая строка выглядела бы паролем, которого нет.
        ''' </summary>
        Private Shared Function Create(clean As String, passwordHash As String, confirmed As Boolean,
                                       ByRef created As AccountRow, ByRef detail As String) As String
            created = Nothing
            detail = ""

            Dim connect As String = ConnectionText()

            If connect.Length = 0 Then
                detail = "строка подключения " & HotelsDb.ConnectionStringName & " не найдена"
                Return "Регистрация сейчас недоступна. Попробуйте позже."
            End If

            ' Такая почта уже есть — говорим об этом прямо. Скрывать нечего: кто угодно
            ' может это же узнать, попробовав зарегистрироваться, а молчание только сбивает
            ' человека, который просто забыл, что уже заводил учётную запись.
            Dim existing As AccountRow = FindByEmail(clean, detail)

            If existing IsNot Nothing Then
                Return "Такая почта уже зарегистрирована — войдите."
            End If

            If detail.Length > 0 Then
                Return "Регистрация сейчас недоступна. Попробуйте позже."
            End If

            Dim row As New AccountRow()

            row.Id = Guid.NewGuid().ToString()
            row.IdValue = row.Id
            row.Email = clean
            row.UserName = clean
            row.PasswordHash = passwordHash
            row.EmailConfirmed = confirmed

            Dim automatic As Boolean = IdIsAutomatic()
            Dim columns As String = "[UserName],[NormalizedUserName],[Email],[NormalizedEmail]," &
                                    "[EmailConfirmed],[PasswordHash],[SecurityStamp],[ConcurrencyStamp]," &
                                    "[PhoneNumberConfirmed],[TwoFactorEnabled],[LockoutEnabled],[AccessFailedCount]"
            Dim values As String = "@user,@nuser,@mail,@nmail,@confirmed,@hash,@stamp,@concurrency,0,0,1,0"

            If Not automatic Then
                columns = "[Id]," & columns
                values = "@id," & values
            End If

            Try
                Using connection As New SqlConnection(connect)
                    Using command As New SqlCommand(
                        "INSERT INTO " & HotelsDb.AspNetUsersTable & " (" & columns & ") VALUES (" & values & ")",
                        connection)

                        If Not automatic Then
                            command.Parameters.Add("@id", SqlDbType.NVarChar, 450).Value = row.Id
                        End If

                        command.Parameters.Add("@user", SqlDbType.NVarChar, EmailMaxLength).Value = clean
                        command.Parameters.Add("@nuser", SqlDbType.NVarChar, EmailMaxLength).Value = Normalize(clean)
                        command.Parameters.Add("@mail", SqlDbType.NVarChar, EmailMaxLength).Value = clean
                        command.Parameters.Add("@nmail", SqlDbType.NVarChar, EmailMaxLength).Value = Normalize(clean)
                        command.Parameters.Add("@confirmed", SqlDbType.Bit).Value = confirmed

                        If passwordHash.Length > 0 Then
                            command.Parameters.Add("@hash", SqlDbType.NVarChar, 4000).Value = passwordHash
                        Else
                            command.Parameters.Add("@hash", SqlDbType.NVarChar, 4000).Value = DBNull.Value
                        End If

                        command.Parameters.Add("@stamp", SqlDbType.NVarChar, 4000).Value = Guid.NewGuid().ToString()
                        command.Parameters.Add("@concurrency", SqlDbType.NVarChar, 4000).Value = Guid.NewGuid().ToString()

                        connection.Open()
                        command.ExecuteNonQuery()
                    End Using
                End Using
            Catch ex As SqlException
                detail = "SQL " & ex.Number.ToString(CultureInfo.InvariantCulture) & ": " & ex.Message

                ' 2601 и 2627 — нарушение уникальности. Значит пока мы считали, ту же почту
                ' успели зарегистрировать (или в таблице стоит свой запрет на повтор).
                If ex.Number = 2601 OrElse ex.Number = 2627 Then
                    Return "Такая почта уже зарегистрирована — войдите."
                End If

                Return "Регистрация сейчас недоступна. Попробуйте позже."
            Catch ex As Exception
                detail = ex.Message
                Return "Регистрация сейчас недоступна. Попробуйте позже."
            End Try

            ' Ключ, который придумала база, нам неизвестен — перечитываем запись, чтобы
            ' ссылка подтверждения и cookie входа ссылались на настоящий ключ.
            If automatic Then
                Dim saved As AccountRow = FindByEmail(clean, detail)

                If saved IsNot Nothing Then
                    row = saved
                End If
            End If

            created = row
            Return ""
        End Function

        ''' <summary>
        ''' Вход. Возвращает "" — пустили, иначе текст для человека. Найденная запись
        ''' приезжает в found.
        '''
        ''' Почему при неверном пароле и при незнакомой почте один и тот же ответ: иначе
        ''' страница превращается в список зарегистрированных адресов — проверяй по одному
        ''' и смотри, какой ответ другой.
        ''' </summary>
        Public Shared Function SignIn(email As String, password As String,
                                      ByRef found As AccountRow, ByRef detail As String) As String
            found = Nothing
            detail = ""

            Dim clean As String = CleanEmail(email)

            If clean.Length = 0 OrElse String.IsNullOrEmpty(password) Then
                Return "Введите почту и пароль."
            End If

            Dim failureKey As String = "acc_fail|" & Normalize(clean)

            If FailuresReached(failureKey) Then
                Return "Слишком много попыток. Подождите " &
                       FailureWindowMinutes.ToString(CultureInfo.InvariantCulture) & " минут."
            End If

            Dim row As AccountRow = FindByEmail(clean, detail)

            If detail.Length > 0 Then
                Return "Вход сейчас недоступен. Попробуйте позже."
            End If

            If row Is Nothing OrElse Not VerifyPassword(row.PasswordHash, password) Then
                CountFailure(failureKey)
                Return "Почта или пароль не подходят."
            End If

            ' Запрет входа, выставленный не нами (LockoutEnd). Мы его только уважаем.
            If row.Locked Then
                Return "Вход в эту учётную запись закрыт до " & row.LockedUntil & "."
            End If

            found = row
            Return ""
        End Function

        ''' <summary>
        ''' Задать или сменить пароль. Возвращает "" — поменяли, иначе текст для человека.
        '''
        ''' Два случая в одной работе, и различаются они состоянием записи, а не желанием
        ''' страницы:
        '''   пароля ещё нет (вошёл через Яндекс) — текущий спрашивать не у чего, человек
        '''     просто задаёт первый;
        '''   пароль есть — обязателен текущий. Иначе любой, кто дорвался до чужой открытой
        '''     вкладки, менял бы пароль и забирал учётную запись себе.
        '''
        ''' Вместе с паролем меняется SecurityStamp — так делает и сам Identity: эта отметка
        ''' означает «состав учётных данных изменился», и по ней другие приложения над этой
        ''' же таблицей разлогинивают старые сеансы.
        ''' </summary>
        Public Shared Function ChangePassword(row As AccountRow, currentPassword As String,
                                              newPassword As String, ByRef detail As String) As String
            detail = ""

            If row Is Nothing Then
                Return "Войдите заново."
            End If

            If row.PasswordHash.Length > 0 Then
                If Not VerifyPassword(row.PasswordHash, currentPassword) Then
                    Return "Текущий пароль не подходит."
                End If
            End If

            Dim problem As String = PasswordProblem(newPassword)

            If problem.Length > 0 Then
                Return problem
            End If

            ' Новый пароль, совпадающий со старым, — это не смена пароля. Говорим об этом
            ' словами, а не делаем вид, что сработало.
            If row.PasswordHash.Length > 0 AndAlso VerifyPassword(row.PasswordHash, newPassword) Then
                Return "Новый пароль совпадает с нынешним."
            End If

            Dim connect As String = ConnectionText()

            If connect.Length = 0 Then
                detail = "строка подключения " & HotelsDb.ConnectionStringName & " не найдена"
                Return "Сменить пароль сейчас не получилось. Попробуйте позже."
            End If

            Dim hash As String = HashPassword(newPassword)

            Try
                Using connection As New SqlConnection(connect)
                    Using command As New SqlCommand(
                        "UPDATE " & HotelsDb.AspNetUsersTable &
                        " SET [PasswordHash] = @hash, [SecurityStamp] = @stamp," &
                        " [ConcurrencyStamp] = @concurrency WHERE [Id] = @id", connection)

                        command.Parameters.Add("@hash", SqlDbType.NVarChar, 4000).Value = hash
                        command.Parameters.Add("@stamp", SqlDbType.NVarChar, 4000).Value = Guid.NewGuid().ToString()
                        command.Parameters.Add("@concurrency", SqlDbType.NVarChar, 4000).Value = Guid.NewGuid().ToString()
                        command.Parameters.AddWithValue("@id", If(row.IdValue, row.Id))

                        connection.Open()

                        If command.ExecuteNonQuery() = 0 Then
                            detail = "запись не найдена по ключу"
                            Return "Сменить пароль сейчас не получилось. Попробуйте позже."
                        End If
                    End Using
                End Using
            Catch ex As Exception
                detail = ex.Message
                Return "Сменить пароль сейчас не получилось. Попробуйте позже."
            End Try

            row.PasswordHash = hash

            Return ""
        End Function

        ''' <summary>
        ''' Отметить почту подтверждённой — один UPDATE одной колонки (второй, где мы
        ''' меняем готовую таблицу, — ChangePassword выше).
        ''' </summary>
        Public Shared Function MarkEmailConfirmed(row As AccountRow, ByRef detail As String) As Boolean
            detail = ""

            If row Is Nothing Then
                Return False
            End If

            Dim connect As String = ConnectionText()

            If connect.Length = 0 Then
                detail = "строка подключения " & HotelsDb.ConnectionStringName & " не найдена"
                Return False
            End If

            Try
                Using connection As New SqlConnection(connect)
                    Using command As New SqlCommand(
                        "UPDATE " & HotelsDb.AspNetUsersTable &
                        " SET [EmailConfirmed] = 1, [ConcurrencyStamp] = @concurrency WHERE [Id] = @id",
                        connection)

                        command.Parameters.Add("@concurrency", SqlDbType.NVarChar, 4000).Value = Guid.NewGuid().ToString()
                        command.Parameters.AddWithValue("@id", If(row.IdValue, row.Id))

                        connection.Open()

                        Return command.ExecuteNonQuery() > 0
                    End Using
                End Using
            Catch ex As Exception
                detail = ex.Message
                Return False
            End Try
        End Function

        ' =====================================================================
        '  cookie входа
        ' =====================================================================

        ''' <summary>
        ''' Положить отметку входа. Secure ставим только на https: тестовая копия сайта
        ''' живёт на http://localhost:81, и cookie с Secure там просто не сохранилась бы (та
        ''' же причина, что у отметки о капче в BrowserChallenge). SameSite не ставим —
        ''' браузеры по умолчанию считают такие cookie Lax, а от отправки формы со стороннего
        ''' сайта защищает разовый ключ формы (FormToken).
        ''' </summary>
        Public Shared Sub SignInCookie(context As HttpContext, row As AccountRow)
            If context Is Nothing OrElse row Is Nothing Then
                Exit Sub
            End If

            Dim payload As String = row.Id & "|" & row.Email & "|" &
                                    DateTime.UtcNow.Ticks.ToString(CultureInfo.InvariantCulture)
            Dim signed As Byte() = MachineKey.Protect(Encoding.UTF8.GetBytes(payload), AuthPurpose)
            Dim cookie As New HttpCookie(AuthCookieName,
                                         BitConverter.ToString(signed).Replace("-", "").ToLowerInvariant())

            cookie.Path = "/"
            cookie.HttpOnly = True
            cookie.Expires = DateTime.Now.AddDays(AuthDays)

            If context.Request IsNot Nothing AndAlso context.Request.IsSecureConnection Then
                cookie.Secure = True
            End If

            context.Response.Cookies.Add(cookie)
            context.Items(CurrentItemKey) = row
        End Sub

        ''' <summary>Выход: отметка стирается и у нас, и в браузере.</summary>
        Public Shared Sub SignOut(context As HttpContext)
            If context Is Nothing Then
                Exit Sub
            End If

            Dim cookie As New HttpCookie(AuthCookieName, "")

            cookie.Path = "/"
            cookie.Expires = New DateTime(2000, 1, 1)

            context.Response.Cookies.Add(cookie)
            context.Items(CurrentItemKey) = Nothing
        End Sub

        ''' <summary>
        ''' Кто сейчас на сайте — по одной cookie, БЕЗ обращения к базе. Так и задумано:
        ''' ссылку в подвале рисует каждая страница сайта, и лишний запрос к базе на каждой
        ''' из них был бы платой ни за что. Внутри cookie есть и почта — её и показываем.
        '''
        ''' Разобранный ответ держим в HttpContext.Items: на одной странице спрашивают и
        ''' подвал, и сама страница, а проверка подписи — работа не бесплатная.
        ''' </summary>
        Public Shared Function Current() As AccountRow
            Dim context As HttpContext = HttpContext.Current

            If context Is Nothing Then
                Return Nothing
            End If

            If context.Items.Contains(CurrentItemKey) Then
                Return TryCast(context.Items(CurrentItemKey), AccountRow)
            End If

            Dim row As AccountRow = FromCookie(context)

            context.Items(CurrentItemKey) = row

            Return row
        End Function

        Private Shared Function FromCookie(context As HttpContext) As AccountRow
            If context.Request Is Nothing Then
                Return Nothing
            End If

            Dim cookie As HttpCookie = context.Request.Cookies(AuthCookieName)

            If cookie Is Nothing OrElse String.IsNullOrEmpty(cookie.Value) Then
                Return Nothing
            End If

            Try
                Dim raw As Byte() = FromHex(cookie.Value)

                If raw Is Nothing Then
                    Return Nothing
                End If

                Dim plain As Byte() = MachineKey.Unprotect(raw, AuthPurpose)

                If plain Is Nothing Then
                    Return Nothing
                End If

                Dim parts As String() = Encoding.UTF8.GetString(plain).Split("|"c)

                If parts.Length <> 3 Then
                    Return Nothing
                End If

                Dim issued As Long

                If Not Long.TryParse(parts(2), issued) Then
                    Return Nothing
                End If

                Dim age As TimeSpan = DateTime.UtcNow - New DateTime(issued, DateTimeKind.Utc)

                If age.TotalDays < 0 OrElse age.TotalDays > AuthDays Then
                    Return Nothing
                End If

                Dim row As New AccountRow()

                row.Id = parts(0)
                row.IdValue = parts(0)
                row.Email = parts(1)
                row.UserName = parts(1)

                Return row
            Catch ex As Exception
                Return Nothing
            End Try
        End Function

        ''' <summary>
        ''' Значок посетителя для шапки сайта — готовая разметка.
        '''
        ''' Зовут его шапки всех страниц сайта одной строкой —
        ''' HotelsApp.Accounts.HeaderAvatar(). Какое-то время значка в шапках не было (его
        ''' убирали по решению владельца), теперь он вернулся туда же.
        '''
        ''' Вошёл — кружок с первой буквой его почты и ссылкой в кабинет; не вошёл —
        ''' человечек со ссылкой на вход. Подпись (title) у вошедшего — сам адрес: иначе по
        ''' одной букве не понять, под какой учётной записью сидишь, а это первое, что
        ''' спрашивают, когда записей несколько.
        '''
        ''' Почему разметка собирается здесь, а не пишется в страницах. Шапка на этом сайте
        ''' не общий контрол, а копия в каждой из полусотни страниц: одно место на всех
        ''' избавляет от полусотни одинаковых правок при каждом изменении значка. Страницы
        ''' зовут его одной строкой — HotelsApp.Accounts.HeaderAvatar().
        '''
        ''' Буква берётся из почты и экранируется, как любое значение от человека: адрес он
        ''' выбирал сам, и в нём может оказаться что угодно.
        ''' </summary>
        Public Shared Function HeaderAvatarCore() As String
            Dim row As AccountRow = Current()

            If row Is Nothing OrElse row.Email.Length = 0 Then
                Return "<a href=""/login"" class=""site-header-user"" aria-label=""Вход в личный кабинет"" " &
                       "title=""Вход"">" &
                       "<svg viewBox=""0 0 24 24"" fill=""none"" stroke=""currentColor"" stroke-width=""1.7"" " &
                       "stroke-linecap=""round"" stroke-linejoin=""round"" aria-hidden=""true"" focusable=""false"">" &
                       "<circle cx=""12"" cy=""8"" r=""4""/>" &
                       "<path d=""M4 21c0-4.4 3.6-7 8-7s8 2.6 8 7""/>" &
                       "</svg></a>"
            End If

            Dim letter As String = row.Email.Substring(0, 1).ToUpperInvariant()

            Return "<a href=""/account"" class=""site-header-user is-signed"" " &
                   "aria-label=""Личный кабинет"" title=""" & HotelsFormat.H(row.Email) & """>" &
                   HotelsFormat.H(letter) & "</a>"
        End Function

        ''' <summary>
        ''' Тот же значок, но для страницы, которая лежит в серверном кэше.
        '''
        ''' Зачем отдельный вход. Страница гостиницы кэшируется целиком
        ''' (OutputCache Location="Server" в HotelPage.aspx), и значок, нарисованный в
        ''' разметке, застрял бы в кэше вместе с ней: следующие посетители увидели бы
        ''' букву ЧУЖОЙ почты, а в подсказке — чужой адрес целиком. Это уже не косметика,
        ''' а утечка.
        '''
        ''' Поэтому на той странице значок выводится через Response.WriteSubstitution: в
        ''' кэш ложится не разметка, а место под неё, и эта функция зовётся заново на
        ''' каждый запрос — хоть из кэша, хоть нет.
        '''
        ''' Try вокруг всего: ошибка здесь прошла бы по странице, которую уже начали
        ''' отдавать. Значка не будет — переживём, упавшей страницы гостиницы — нет.
        ''' </summary>
                ''' <summary>
        ''' Правая часть шапки: переключатель темы и значок посетителя.
        '''
        ''' Обёртка, а не сама разметка: шапка скопирована в каждой странице, и это
        ''' единственное место, где кнопку можно добавить один раз на все. См.
        ''' HotelsApp.ThemeToggle.
        ''' </summary>
        Public Shared Function HeaderAvatar() As String
            Try
                Return ThemeToggle.HeaderHtml() & HeaderAvatarCore()
            Catch ex As Exception
                ' Кнопка темы не стоит того, чтобы ронять из-за неё шапку на всех
                ' страницах: без неё сайт работает как раньше.
                Return HeaderAvatarCore()
            End Try
        End Function

        Public Shared Function HeaderAvatarForCache(context As HttpContext) As String
            Try
                Return HeaderAvatar()
            Catch ex As Exception
                Return ""
            End Try
        End Function

        ' =====================================================================
        '  Подтверждение почты
        ' =====================================================================

        ''' <summary>Ссылка подтверждения для этой записи.</summary>
        Public Shared Function ConfirmLink(row As AccountRow) As String
            If row Is Nothing Then
                Return ""
            End If

            Dim payload As String = row.Id & "|" &
                                    DateTime.UtcNow.Ticks.ToString(CultureInfo.InvariantCulture)
            Dim signed As Byte() = MachineKey.Protect(Encoding.UTF8.GetBytes(payload), ConfirmPurpose)

            Return SiteHost & "/account?confirm=" &
                   BitConverter.ToString(signed).Replace("-", "").ToLowerInvariant()
        End Function

        ''' <summary>
        ''' Подтвердить почту по ссылке из письма. Возвращает "" — подтвердили, иначе текст
        ''' для человека.
        ''' </summary>
        Public Shared Function Confirm(code As String, ByRef row As AccountRow, ByRef detail As String) As String
            row = Nothing
            detail = ""

            If String.IsNullOrEmpty(code) Then
                Return "Ссылка подтверждения неполная."
            End If

            Dim id As String = ""

            Try
                Dim raw As Byte() = FromHex(code)

                If raw Is Nothing Then
                    Return "Ссылка подтверждения испорчена."
                End If

                Dim plain As Byte() = MachineKey.Unprotect(raw, ConfirmPurpose)

                If plain Is Nothing Then
                    Return "Ссылка подтверждения испорчена."
                End If

                Dim parts As String() = Encoding.UTF8.GetString(plain).Split("|"c)

                If parts.Length <> 2 Then
                    Return "Ссылка подтверждения испорчена."
                End If

                Dim issued As Long

                If Not Long.TryParse(parts(1), issued) Then
                    Return "Ссылка подтверждения испорчена."
                End If

                Dim age As TimeSpan = DateTime.UtcNow - New DateTime(issued, DateTimeKind.Utc)

                If age.TotalDays < 0 OrElse age.TotalDays > ConfirmDays Then
                    Return "Ссылка подтверждения устарела — попросите новое письмо."
                End If

                id = parts(0)
            Catch ex As Exception
                Return "Ссылка подтверждения испорчена."
            End Try

            Dim stored As AccountRow = FindById(id, detail)

            If detail.Length > 0 Then
                Return "Подтвердить почту сейчас не получилось. Попробуйте позже."
            End If

            If stored Is Nothing Then
                Return "Учётная запись не найдена."
            End If

            If stored.EmailConfirmed Then
                row = stored
                Return ""
            End If

            If Not MarkEmailConfirmed(stored, detail) Then
                Return "Подтвердить почту сейчас не получилось. Попробуйте позже."
            End If

            stored.EmailConfirmed = True
            row = stored

            Return ""
        End Function

        ''' <summary>
        ''' Письмо со ссылкой подтверждения. Возвращает "" — ушло, иначе причину.
        '''
        ''' Почта на сайте может быть и не настроена (см. ChatMail): тогда письма нет, но
        ''' регистрация всё равно работает — учётная запись остаётся с неподтверждённой
        ''' почтой, и войти с ней можно. Запирать человека за письмо, которое мы не умеем
        ''' отправить, нельзя.
        ''' </summary>
        Public Shared Function SendConfirmLetter(row As AccountRow) As String
            If row Is Nothing OrElse row.Email.Length = 0 Then
                Return "Адрес почты неизвестен."
            End If

            If Not ChatMail.IsEnabled() Then
                Return "Отправка почты на сайте не настроена."
            End If

            Dim link As String = ConfirmLink(row)
            Dim plain As New StringBuilder()

            plain.Append("Здравствуйте!").Append(vbCrLf).Append(vbCrLf)
            plain.Append("Вы зарегистрировались на hotel24.ru. Подтвердите адрес почты:").Append(vbCrLf)
            plain.Append(link).Append(vbCrLf).Append(vbCrLf)
            plain.Append("Ссылка годна ").Append(ConfirmDays.ToString(CultureInfo.InvariantCulture))
            plain.Append(" дня. Если вы не регистрировались, просто не отвечайте на это письмо.").Append(vbCrLf)

            Dim html As New StringBuilder()

            html.Append("<p>Здравствуйте!</p>")
            html.Append("<p>Вы зарегистрировались на hotel24.ru. Подтвердите адрес почты:</p>")
            html.Append("<p><a href=""").Append(HotelsFormat.H(link)).Append(""">Подтвердить почту</a></p>")
            html.Append("<p style=""color:#64748b;font-size:13px"">Ссылка годна ")
            html.Append(ConfirmDays.ToString(CultureInfo.InvariantCulture))
            html.Append(" дня. Если вы не регистрировались, просто не отвечайте на это письмо.</p>")

            Return ChatMail.SendLetter(row.Email, "Подтверждение почты на hotel24.ru",
                                       plain.ToString(), html.ToString())
        End Function

        ' =====================================================================
        '  Разовый ключ формы (от отправки формы с чужого сайта)
        ' =====================================================================

        ''' <summary>
        ''' Ключ для скрытого поля формы. Тот же ключ кладётся в cookie, и при отправке они
        ''' должны совпасть: чужой сайт может заставить браузер отправить нашу форму, но
        ''' прочитать нашу cookie, чтобы подставить в поле её значение, он не может.
        ''' </summary>
        Public Shared Function FormToken(context As HttpContext) As String
            If context Is Nothing Then
                Return ""
            End If

            Dim existing As HttpCookie = context.Request.Cookies(FormCookieName)

            If existing IsNot Nothing AndAlso LooksLikeToken(existing.Value) Then
                Return existing.Value
            End If

            Dim token As String = RandomHex(16)
            Dim cookie As New HttpCookie(FormCookieName, token)

            cookie.Path = "/"
            cookie.HttpOnly = True

            If context.Request IsNot Nothing AndAlso context.Request.IsSecureConnection Then
                cookie.Secure = True
            End If

            context.Response.Cookies.Add(cookie)

            Return token
        End Function

        ''' <summary>Сошлись ли ключ из формы и ключ из cookie.</summary>
        Public Shared Function FormTokenValid(context As HttpContext) As Boolean
            If context Is Nothing OrElse context.Request Is Nothing Then
                Return False
            End If

            Dim sent As String = If(context.Request.Form("fk"), "")
            Dim cookie As HttpCookie = context.Request.Cookies(FormCookieName)

            If cookie Is Nothing OrElse Not LooksLikeToken(cookie.Value) Then
                Return False
            End If

            If Not LooksLikeToken(sent) Then
                Return False
            End If

            Return String.Equals(sent, cookie.Value, StringComparison.Ordinal)
        End Function

        Private Shared Function LooksLikeToken(value As String) As Boolean
            Dim text As String = If(value, "")

            If text.Length <> 32 Then
                Return False
            End If

            For Each ch As Char In text
                If Not ((ch >= "0"c AndAlso ch <= "9"c) OrElse (ch >= "a"c AndAlso ch <= "f"c)) Then
                    Return False
                End If
            Next

            Return True
        End Function

        ' =====================================================================
        '  Проверка "не робот" и потолки
        ' =====================================================================

        ''' <summary>
        ''' Включена ли капча и задан ли её секретный ключ. Нет ключа — капчу не показываем
        ''' вовсе: проверить её ответ всё равно нечем (тот же порядок, что у заслонки в Global.asax).
        ''' </summary>
        Public Shared Function CaptchaConfigured() As Boolean
            Return BrowserChallenge.CaptchaEnabled AndAlso
                   Not String.IsNullOrEmpty(ConfigurationManager.AppSettings("SmartCaptchaServerKey"))
        End Function

        ''' <summary>
        ''' Нужно ли этому посетителю пройти капчу перед регистрацией.
        '''
        ''' Отдельной проверки ответа капчи здесь нет и не нужно: страница показывает тот же
        ''' виджет, что и заслонка каталога, виджет отправляет ответ на /captchacheck.ashx,
        ''' тот спрашивает Яндекс и только после его «да» ставит подписанную cookie
        ''' (BrowserChallenge). Нам остаётся проверить эту cookie — то есть доверять не
        ''' браузеру, а своей подписи.
        '''
        ''' На проверочной копии капчи нет вовсе, и это не поблажка, а единственный
        ''' возможный ответ. Копия открыта по адресу localhost:81, а ключ SmartCaptcha
        ''' привязан к домену hotel24.ru — виджет на localhost рисует красным «ключ не
        ''' может использоваться на домене localhost:81», ответа не даёт, и кнопка
        ''' регистрации не включается никогда. Проверить там форму было бы нечем.
        '''
        ''' Подменить это снаружи нельзя: IsLocal смотрит на адрес соединения, а не на
        ''' заголовки запроса (в отличие от X-Forwarded-For, которому мы в других местах
        ''' верим сознательно). На боевом сайте local — это сам сервер.
        ''' </summary>
        Public Shared Function CaptchaNeeded(request As HttpRequest) As Boolean
            If Not CaptchaConfigured() Then
                Return False
            End If

            If request Is Nothing Then
                Return False
            End If

            If request.IsLocal Then
                Return False
            End If

            Dim ip As String = BrowserChallenge.ClientIp(request)

            Return Not BrowserChallenge.HasValidCookie(request, ip)
        End Function

        Public Shared Function AllowRegistration(request As HttpRequest) As Boolean
            Return AllowAction("acc_reg|" & BrowserChallenge.ClientIp(request),
                               RegistrationsPerHourPerIp, 60)
        End Function

        Public Shared Function AllowSignIn(request As HttpRequest) As Boolean
            Return AllowAction("acc_in|" & BrowserChallenge.ClientIp(request),
                               SignInsPerHourPerIp, 60)
        End Function

        ''' <summary>
        ''' Счётчик в окне. Устройство то же, что у писем в ChatMail, включая грабли:
        ''' счётчик меняется В САМОМ объекте, а не присваиванием Cache(key) = ... — то
        ''' кладёт запись заново, уже без срока жизни, и окно перестало бы заканчиваться.
        ''' </summary>
        Private Shared Function AllowAction(key As String, limit As Integer, windowMinutes As Integer) As Boolean
            If limit <= 0 Then
                Return True
            End If

            Dim counter As ActionWindow = TryCast(HttpRuntime.Cache(key), ActionWindow)

            If counter Is Nothing Then
                counter = New ActionWindow()
                counter.Count = 1

                HttpRuntime.Cache.Insert(key, counter, Nothing,
                                         DateTime.UtcNow.AddMinutes(windowMinutes), Cache.NoSlidingExpiration)
                Return True
            End If

            If counter.Count >= limit Then
                Return False
            End If

            counter.Count += 1
            Return True
        End Function

        Private Shared Function FailuresReached(key As String) As Boolean
            Dim counter As ActionWindow = TryCast(HttpRuntime.Cache(key), ActionWindow)

            If counter Is Nothing Then
                Return False
            End If

            Return counter.Count >= FailuresPerEmail
        End Function

        Private Shared Sub CountFailure(key As String)
            Dim counter As ActionWindow = TryCast(HttpRuntime.Cache(key), ActionWindow)

            If counter Is Nothing Then
                counter = New ActionWindow()
                counter.Count = 1

                HttpRuntime.Cache.Insert(key, counter, Nothing,
                                         DateTime.UtcNow.AddMinutes(FailureWindowMinutes), Cache.NoSlidingExpiration)
                Exit Sub
            End If

            counter.Count += 1
        End Sub

        Private Class ActionWindow
            Public Property Count As Integer = 0
        End Class

        ' =====================================================================
        '  Служебное
        ' =====================================================================

        ''' <summary>Видна ли приложению такая таблица. Только для разбора владельцу.</summary>
        Private Shared Function TableExists(fullName As String) As Boolean
            Dim connect As String = ConnectionText()

            If connect.Length = 0 Then
                Return False
            End If

            Try
                Using connection As New SqlConnection(connect)
                    Using command As New SqlCommand("SELECT OBJECT_ID(@table)", connection)
                        command.Parameters.Add("@table", SqlDbType.NVarChar, 400).Value = fullName

                        connection.Open()

                        Dim answer As Object = command.ExecuteScalar()

                        Return answer IsNot Nothing AndAlso Not TypeOf answer Is DBNull
                    End Using
                End Using
            Catch ex As Exception
                Return False
            End Try
        End Function

        ''' <summary>Шестнадцатеричная строка обратно в байты — как в BrowserChallenge.</summary>
        Private Shared Function FromHex(value As String) As Byte()
            If String.IsNullOrEmpty(value) OrElse (value.Length Mod 2) <> 0 Then
                Return Nothing
            End If

            Dim bytes As Byte() = New Byte(value.Length \ 2 - 1) {}

            Try
                For index As Integer = 0 To bytes.Length - 1
                    bytes(index) = Convert.ToByte(value.Substring(index * 2, 2), 16)
                Next
            Catch ex As Exception
                Return Nothing
            End Try

            Return bytes
        End Function

        ''' <summary>
        ''' Что видно про таблицу — для владельца, /register?diag=1. Своего доступа к базе
        ''' у разработчика нет, и это единственный способ проверить, та ли таблица, те ли
        ''' колонки и кто считает ключ, не угадывая.
        ''' </summary>
        Public Shared Function Diagnose() As String
            Dim lines As New List(Of String)

            lines.Add("таблица: " & HotelsDb.AspNetUsersTable)

            Dim connect As String = ConnectionText()

            If connect.Length = 0 Then
                lines.Add("строка подключения " & HotelsDb.ConnectionStringName & ": НЕ найдена")
                Return String.Join(vbCrLf, lines.ToArray())
            End If

            lines.Add("строка подключения " & HotelsDb.ConnectionStringName & ": найдена")

            Try
                Using connection As New SqlConnection(connect)
                    connection.Open()

                    Using command As New SqlCommand(
                        "SELECT c.name, t.name, c.max_length, c.is_nullable, c.is_identity" &
                        " FROM [" & HotelsDb.StreetDatabaseName & "].sys.columns c" &
                        " JOIN [" & HotelsDb.StreetDatabaseName & "].sys.types t ON t.user_type_id = c.user_type_id" &
                        " WHERE c.object_id = OBJECT_ID(@table) ORDER BY c.column_id", connection)

                        command.Parameters.Add("@table", SqlDbType.NVarChar, 400).Value = HotelsDb.AspNetUsersTable

                        Dim seen As Integer = 0

                        lines.Add("колонки:")

                        Using reader As SqlDataReader = command.ExecuteReader()
                            While reader.Read()
                                seen += 1

                                lines.Add("  " & TextOf(reader.GetValue(0)) & " — " &
                                          TextOf(reader.GetValue(1)) &
                                          "(" & TextOf(reader.GetValue(2)) & ")" &
                                          If(Convert.ToBoolean(reader.GetValue(3)), ", может быть пустой", ", обязательна") &
                                          If(Convert.ToBoolean(reader.GetValue(4)), ", считает база", ""))
                            End While
                        End Using

                        If seen = 0 Then
                            lines.Add("  колонок не видно — таблицы нет или нет прав на сведения о ней")
                        End If
                    End Using

                    ' Указатели. Нужны затем, что от двух одинаковых почт нас защищает
                    ' либо запрет повтора в самой таблице (в стандартной схеме Identity это
                    ' уникальный указатель по NormalizedUserName), либо ничего: наша
                    ' проверка "такая почта уже есть" и вставка — это два разных запроса, и
                    ' между ними может вклиниться второй такой же посетитель.
                    Using indexes As New SqlCommand(
                        "SELECT i.name, i.is_unique FROM [" & HotelsDb.StreetDatabaseName &
                        "].sys.indexes i WHERE i.object_id = OBJECT_ID(@table) AND i.name IS NOT NULL" &
                        " ORDER BY i.name", connection)

                        indexes.Parameters.Add("@table", SqlDbType.NVarChar, 400).Value = HotelsDb.AspNetUsersTable

                        lines.Add("указатели:")

                        Using reader As SqlDataReader = indexes.ExecuteReader()
                            While reader.Read()
                                lines.Add("  " & TextOf(reader.GetValue(0)) &
                                          If(Convert.ToBoolean(reader.GetValue(1)), " — запрещает повторы", ""))
                            End While
                        End Using
                    End Using

                    Using tally As New SqlCommand(
                        "SELECT COUNT(*) FROM " & HotelsDb.AspNetUsersTable, connection)

                        lines.Add("записей: " & TextOf(tally.ExecuteScalar()))
                    End Using
                End Using
            Catch ex As Exception
                lines.Add("ошибка базы: " & ex.Message)
            End Try

            lines.Add("ключ капчи SmartCaptchaServerKey: " & If(CaptchaConfigured(), "задан", "не задан"))
            lines.Add("отправка почты (ChatMail): " & If(ChatMail.IsEnabled(), "настроена", "не настроена"))
            lines.Add(YandexLogin.Describe())

            ' Две вещи, которые накатываются отдельными скриптами, — видно сразу, накатили
            ' их или ещё нет: без первой не работает избранное в учётной записи, без
            ' второй не наполняется раздел "вы недавно смотрели".
            lines.Add("таблица избранного (favorites_table.sql): " &
                      If(TableExists(HotelsDb.FavoritesTable), "есть", "НЕТ"))
            lines.Add("колонка account_id у уходов (add_partnerclicks_account.sql): " &
                      If(RecentViews.AccountColumnExists(), "есть", "НЕТ"))
            lines.Add("колонка account_id у заявок (add_mailrequests_account.sql): " &
                      If(MailHistory.AccountColumnExists(), "есть", "НЕТ"))
            lines.Add("таблица запросов к помощнику (chat_requests_table.sql): " &
                      If(ChatHistory.TableReady(), "есть", "НЕТ"))
            lines.Add("таблица сохранённых поисков (saved_searches_table.sql): " &
                      If(SavedSearches.TableReady(), "есть", "НЕТ"))
            lines.Add("таблица поездок (trip_plans_table.sql): " &
                      If(TripPlans.TableReady(), "есть", "НЕТ"))
            lines.Add("поиск дороги для помощника (ключ YandexRaspApiKey): " &
                      If(ChatTransportSearch.IsEnabled(), "настроен", "НЕ настроен"))

            Return String.Join(vbCrLf, lines.ToArray())
        End Function
    End Class

End Namespace
