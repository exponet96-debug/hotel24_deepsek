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
Imports System.Web.Script.Serialization

Namespace HotelsApp

    ''' <summary>Одна сохранённая карточка — ровно те поля, что собирает wishlist.js.</summary>
    Public Class FavoriteItem

        ''' <summary>Ключ карточки. На сайте это её партнёрская ссылка (data-map-url).</summary>
        Public Property Id As String = ""

        Public Property Name As String = ""

        ''' <summary>Цена СТРОКОЙ, как её видел человек: "от 3 500 ₽". Намеренно не число:
        ''' цена в избранном — это снимок того, что показывали, а не сегодняшняя цена.</summary>
        Public Property Price As String = ""

        Public Property Image As String = ""
        Public Property Url As String = ""

        ''' <summary>Когда сохранено — в миллисекундах, как их считает JavaScript
        ''' (Date.now), чтобы список можно было отдать браузеру как есть.</summary>
        Public Property AddedAt As Long = 0
    End Class

    ''' <summary>
    ''' Избранное вошедшего посетителя — таблица dbo.Favorites (favorites_table.sql).
    '''
    ''' Главным остаётся браузер: сердечко закрашивается из localStorage мгновенно, не
    ''' дожидаясь сети, а сюда список приезжает зеркалом. Так сделано не из лени — у
    ''' избранного нет ни одной причины ждать сервер, зато есть причина пережить браузер.
    '''
    ''' Не вошёл — этот класс не трогается вовсе: ни одного запроса к базе на обычном
    ''' посещении сайта.
    ''' </summary>
    Public Class Favorites

        ''' <summary>
        ''' Потолок на одну учётную запись. Нужен затем, что список приходит из браузера:
        ''' без потолка туда можно было бы залить что угодно и в любом количестве.
        ''' </summary>
        Public Const MaxPerAccount As Integer = 200

        Private Const MaxKeyLength As Integer = 1000
        Private Const MaxNameLength As Integer = 200
        Private Const MaxPriceLength As Integer = 64
        Private Const MaxImageLength As Integer = 500

        Private Shared Function ConnectionText() As String
            Dim settings As ConnectionStringSettings =
                ConfigurationManager.ConnectionStrings(HotelsDb.ConnectionStringName)

            If settings Is Nothing Then
                Return ""
            End If

            Return settings.ConnectionString
        End Function

        ''' <summary>
        ''' Отпечаток ключа карточки. Уникальность в таблице держится на нём, а не на
        ''' самой ссылке: ссылка бывает длиннее, чем влезает в ключ указателя (900 байт),
        ''' а отпечаток всегда 32 байта.
        ''' </summary>
        Private Shared Function Fingerprint(itemKey As String) As Byte()
            Using sha As SHA256 = SHA256.Create()
                Return sha.ComputeHash(Encoding.UTF8.GetBytes(If(itemKey, "")))
            End Using
        End Function

        ''' <summary>
        ''' Весь список, свежие сверху. Ошибка базы приезжает в detail.
        '''
        ''' Имя Saved, а не List: в этом же классе объявляется List(Of FavoriteItem), и
        ''' одноимённый метод компилятор принял бы за попытку вызвать его с параметром
        ''' типа. Та же ловушка, что с maxTokens и MaxTokens в CloudChatAgent — VB не
        ''' различает регистр и разбирает имя раньше, чем смотрит на скобки.
        ''' </summary>
        Public Shared Function Saved(accountId As String, ByRef detail As String) As List(Of FavoriteItem)
            detail = ""

            Dim items As New List(Of FavoriteItem)
            Dim connect As String = ConnectionText()

            If connect.Length = 0 OrElse String.IsNullOrEmpty(accountId) Then
                Return items
            End If

            Try
                Using connection As New SqlConnection(connect)
                    Using command As New SqlCommand(
                        "SELECT TOP (" & MaxPerAccount.ToString(CultureInfo.InvariantCulture) & ") " &
                        "item_key, hotel_name, price_text, image_url, link_url, added_at " &
                        "FROM " & HotelsDb.FavoritesTable & " WHERE account_id = @account " &
                        "ORDER BY added_at DESC", connection)

                        command.Parameters.Add("@account", SqlDbType.NVarChar, 128).Value = accountId

                        connection.Open()

                        Using reader As SqlDataReader = command.ExecuteReader()
                            While reader.Read()
                                Dim item As New FavoriteItem()

                                item.Id = TextOf(reader.GetValue(0))
                                item.Name = TextOf(reader.GetValue(1))
                                item.Price = TextOf(reader.GetValue(2))
                                item.Image = TextOf(reader.GetValue(3))
                                item.Url = TextOf(reader.GetValue(4))
                                item.AddedAt = Milliseconds(reader.GetValue(5))

                                items.Add(item)
                            End While
                        End Using
                    End Using
                End Using
            Catch ex As Exception
                detail = ex.Message
            End Try

            Return items
        End Function

        ''' <summary>
        ''' Сохранить карточку. Повтор не плодится: сначала обновляем, и только если
        ''' обновлять было нечего — вставляем. Два действия в одной команде, чтобы между
        ''' ними не успел вклиниться второй такой же запрос из соседней вкладки.
        ''' </summary>
        Public Shared Function Save(accountId As String, item As FavoriteItem, ByRef detail As String) As Boolean
            detail = ""

            If item Is Nothing OrElse String.IsNullOrEmpty(accountId) Then
                Return False
            End If

            Dim key As String = Cut(item.Id, MaxKeyLength)

            If key.Length = 0 Then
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
                        "UPDATE " & HotelsDb.FavoritesTable & " SET hotel_name = @name, " &
                        "price_text = @price, image_url = @image, link_url = @link " &
                        "WHERE account_id = @account AND item_hash = @hash; " &
                        "IF @@ROWCOUNT = 0 AND (SELECT COUNT(*) FROM " & HotelsDb.FavoritesTable &
                        " WHERE account_id = @account) < " & MaxPerAccount.ToString(CultureInfo.InvariantCulture) &
                        " INSERT INTO " & HotelsDb.FavoritesTable &
                        " (account_id, item_hash, item_key, hotel_name, price_text, image_url, link_url) " &
                        "VALUES (@account, @hash, @key, @name, @price, @image, @link);", connection)

                        command.Parameters.Add("@account", SqlDbType.NVarChar, 128).Value = accountId
                        command.Parameters.Add("@hash", SqlDbType.Binary, 32).Value = Fingerprint(key)
                        command.Parameters.Add("@key", SqlDbType.NVarChar, MaxKeyLength).Value = key
                        command.Parameters.Add("@name", SqlDbType.NVarChar, MaxNameLength).Value = DbValue(Cut(item.Name, MaxNameLength))
                        command.Parameters.Add("@price", SqlDbType.NVarChar, MaxPriceLength).Value = DbValue(Cut(item.Price, MaxPriceLength))
                        command.Parameters.Add("@image", SqlDbType.NVarChar, MaxImageLength).Value = DbValue(Cut(item.Image, MaxImageLength))
                        command.Parameters.Add("@link", SqlDbType.NVarChar, MaxKeyLength).Value = DbValue(Cut(item.Url, MaxKeyLength))

                        connection.Open()
                        command.ExecuteNonQuery()
                    End Using
                End Using

                Return True
            Catch ex As Exception
                detail = ex.Message
                Return False
            End Try
        End Function

        ''' <summary>Убрать карточку из избранного.</summary>
        Public Shared Function Remove(accountId As String, itemKey As String, ByRef detail As String) As Boolean
            detail = ""

            Dim key As String = Cut(itemKey, MaxKeyLength)

            If key.Length = 0 OrElse String.IsNullOrEmpty(accountId) Then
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
                        "DELETE FROM " & HotelsDb.FavoritesTable &
                        " WHERE account_id = @account AND item_hash = @hash", connection)

                        command.Parameters.Add("@account", SqlDbType.NVarChar, 128).Value = accountId
                        command.Parameters.Add("@hash", SqlDbType.Binary, 32).Value = Fingerprint(key)

                        connection.Open()
                        command.ExecuteNonQuery()
                    End Using
                End Using

                Return True
            Catch ex As Exception
                detail = ex.Message
                Return False
            End Try
        End Function

        ''' <summary>
        ''' Сколько карточек сохранено. Нужен кабинету: показывать там весь список
        ''' незачем, для него есть страница избранного.
        ''' </summary>
        Public Shared Function Count(accountId As String) As Integer
            Dim connect As String = ConnectionText()

            If connect.Length = 0 OrElse String.IsNullOrEmpty(accountId) Then
                Return 0
            End If

            Try
                Using connection As New SqlConnection(connect)
                    Using command As New SqlCommand(
                        "SELECT COUNT(*) FROM " & HotelsDb.FavoritesTable &
                        " WHERE account_id = @account", connection)

                        command.Parameters.Add("@account", SqlDbType.NVarChar, 128).Value = accountId

                        connection.Open()

                        Return Convert.ToInt32(command.ExecuteScalar())
                    End Using
                End Using
            Catch ex As Exception
                Return 0
            End Try
        End Function

        Private Shared Function Cut(value As String, maxLength As Integer) As String
            If String.IsNullOrEmpty(value) Then
                Return ""
            End If

            Dim trimmed As String = value.Trim()

            If trimmed.Length <= maxLength Then
                Return trimmed
            End If

            Return trimmed.Substring(0, maxLength)
        End Function

        Private Shared Function DbValue(value As String) As Object
            If String.IsNullOrEmpty(value) Then
                Return DBNull.Value
            End If

            Return value
        End Function

        Private Shared Function TextOf(value As Object) As String
            If value Is Nothing OrElse TypeOf value Is DBNull Then
                Return ""
            End If

            Return Convert.ToString(value, CultureInfo.InvariantCulture)
        End Function

        ''' <summary>Время в миллисекундах от 1970 года — в том же виде, в каком его
        ''' считает Date.now в браузере.</summary>
        Private Shared Function Milliseconds(value As Object) As Long
            If value Is Nothing OrElse TypeOf value Is DBNull Then
                Return 0
            End If

            Dim moment As DateTime = Convert.ToDateTime(value)

            Return CLng((moment - New DateTime(1970, 1, 1)).TotalMilliseconds)
        End Function
    End Class

    ''' <summary>
    ''' Связь учётной записи с внешним входом — таблица dbo.AspNetUserLogins.
    '''
    ''' Зачем она, если вход через Яндекс и так работает. Сейчас человек находится по
    ''' почте: Яндекс сказал адрес, мы нашли запись с таким адресом. Это работает ровно до
    ''' того дня, когда он сменит почту у Яндекса — после этого тот же человек окажется
    ''' для нас новым, и ему заведётся вторая учётная запись, пустая. Связь по постоянному
    ''' номеру (поле id в ответе login.yandex.ru) этого не допускает.
    '''
    ''' Таблицу делали НЕ мы — она пришла вместе с AspNetUsers, и это она мешала сделать
    ''' TRUNCATE. Поэтому ни одной догадки: прежде чем читать или писать, спрашиваем у
    ''' базы, есть ли таблица и те ли в ней колонки. Нет — сайт работает как раньше, по
    ''' почте, и ничего не ломается.
    '''
    ''' Колонки стандартной схемы: LoginProvider, ProviderKey, ProviderDisplayName, UserId.
    ''' </summary>
    Public Class ExternalLogins

        ''' <summary>Как называется наш внешний вход в колонке LoginProvider.</summary>
        Public Const YandexProvider As String = "Yandex"

        Private Const TableCacheKey As String = "hotel24.logins.usable"
        Private Const TableCacheMinutes As Integer = 10

        Private Shared Function ConnectionText() As String
            Dim settings As ConnectionStringSettings =
                ConfigurationManager.ConnectionStrings(HotelsDb.ConnectionStringName)

            If settings Is Nothing Then
                Return ""
            End If

            Return settings.ConnectionString
        End Function

        ''' <summary>
        ''' Можно ли пользоваться таблицей: она видна, и в ней есть все три колонки, с
        ''' которыми мы работаем. Ответ держится в памяти десять минут — его спрашивает
        ''' каждый вход через Яндекс.
        ''' </summary>
        Public Shared Function Usable() As Boolean
            Dim cached As Object = HttpRuntime.Cache(TableCacheKey)

            If cached IsNot Nothing Then
                Return Convert.ToBoolean(cached)
            End If

            ' Имя НЕ usable: локальная переменная не может называться так же, как
            ' содержащая её функция (BC30290) — на этом уже падала сборка.
            Dim ready As Boolean = False
            Dim connect As String = ConnectionText()

            If connect.Length > 0 Then
                Try
                    Using connection As New SqlConnection(connect)
                        Using command As New SqlCommand(
                            "SELECT COUNT(*) FROM [" & HotelsDb.StreetDatabaseName &
                            "].sys.columns WHERE object_id = OBJECT_ID(@table) " &
                            "AND name IN ('LoginProvider', 'ProviderKey', 'UserId')", connection)

                            command.Parameters.Add("@table", SqlDbType.NVarChar, 400).Value = HotelsDb.AspNetUserLoginsTable

                            connection.Open()

                            ready = (Convert.ToInt32(command.ExecuteScalar()) = 3)
                        End Using
                    End Using
                Catch ex As Exception
                    ready = False
                End Try
            End If

            HttpRuntime.Cache.Insert(TableCacheKey, ready, Nothing,
                                     DateTime.UtcNow.AddMinutes(TableCacheMinutes), Cache.NoSlidingExpiration)

            Return ready
        End Function

        ''' <summary>Чья это внешняя учётная запись. "" — связи нет.</summary>
        Public Shared Function AccountOf(provider As String, key As String, ByRef detail As String) As String
            detail = ""

            If String.IsNullOrEmpty(key) OrElse Not Usable() Then
                Return ""
            End If

            Dim connect As String = ConnectionText()

            If connect.Length = 0 Then
                Return ""
            End If

            Try
                Using connection As New SqlConnection(connect)
                    Using command As New SqlCommand(
                        "SELECT TOP 1 [UserId] FROM " & HotelsDb.AspNetUserLoginsTable &
                        " WHERE [LoginProvider] = @provider AND [ProviderKey] = @key", connection)

                        command.Parameters.Add("@provider", SqlDbType.NVarChar, 450).Value = provider
                        command.Parameters.Add("@key", SqlDbType.NVarChar, 450).Value = key

                        connection.Open()

                        Dim answer As Object = command.ExecuteScalar()

                        If answer Is Nothing OrElse TypeOf answer Is DBNull Then
                            Return ""
                        End If

                        Return Convert.ToString(answer, CultureInfo.InvariantCulture)
                    End Using
                End Using
            Catch ex As Exception
                detail = ex.Message
                Return ""
            End Try
        End Function

        ''' <summary>
        ''' Привязать внешний вход к учётной записи. Повтор не плодится: сначала обновляем
        ''' владельца связи, и только если обновлять было нечего — вставляем. Обновление, а
        ''' не отказ, потому что ключ той же внешней записи мог раньше принадлежать другой
        ''' нашей записи — например, человек завёл вторую до того, как связь появилась.
        ''' </summary>
        Public Shared Function Link(accountId As String, provider As String, key As String,
                                    displayName As String, ByRef detail As String) As Boolean
            detail = ""

            If String.IsNullOrEmpty(accountId) OrElse String.IsNullOrEmpty(key) OrElse Not Usable() Then
                Return False
            End If

            Dim connect As String = ConnectionText()

            If connect.Length = 0 Then
                Return False
            End If

            Try
                Using connection As New SqlConnection(connect)
                    Using command As New SqlCommand(
                        "UPDATE " & HotelsDb.AspNetUserLoginsTable & " SET [UserId] = @account " &
                        "WHERE [LoginProvider] = @provider AND [ProviderKey] = @key; " &
                        "IF @@ROWCOUNT = 0 INSERT INTO " & HotelsDb.AspNetUserLoginsTable &
                        " ([LoginProvider], [ProviderKey], [ProviderDisplayName], [UserId]) " &
                        "VALUES (@provider, @key, @name, @account);", connection)

                        command.Parameters.Add("@provider", SqlDbType.NVarChar, 450).Value = provider
                        command.Parameters.Add("@key", SqlDbType.NVarChar, 450).Value = key
                        command.Parameters.Add("@name", SqlDbType.NVarChar, 4000).Value = If(String.IsNullOrEmpty(displayName), CObj(DBNull.Value), CObj(displayName))
                        command.Parameters.Add("@account", SqlDbType.NVarChar, 450).Value = accountId

                        connection.Open()
                        command.ExecuteNonQuery()
                    End Using
                End Using

                Return True
            Catch ex As Exception
                detail = ex.Message
                Return False
            End Try
        End Function

        ''' <summary>Привязан ли у этой записи такой внешний вход.</summary>
        Public Shared Function Linked(accountId As String, provider As String) As Boolean
            If String.IsNullOrEmpty(accountId) OrElse Not Usable() Then
                Return False
            End If

            Dim connect As String = ConnectionText()

            If connect.Length = 0 Then
                Return False
            End If

            Try
                Using connection As New SqlConnection(connect)
                    Using command As New SqlCommand(
                        "SELECT COUNT(*) FROM " & HotelsDb.AspNetUserLoginsTable &
                        " WHERE [LoginProvider] = @provider AND [UserId] = @account", connection)

                        command.Parameters.Add("@provider", SqlDbType.NVarChar, 450).Value = provider
                        command.Parameters.Add("@account", SqlDbType.NVarChar, 450).Value = accountId

                        connection.Open()

                        Return Convert.ToInt32(command.ExecuteScalar()) > 0
                    End Using
                End Using
            Catch ex As Exception
                Return False
            End Try
        End Function

        ''' <summary>
        ''' Отвязать внешний вход. Проверку «а сможет ли человек войти после этого» делает
        ''' не этот метод, а страница: здесь мы только удаляем связь.
        ''' </summary>
        Public Shared Function Unlink(accountId As String, provider As String, ByRef detail As String) As Boolean
            detail = ""

            If String.IsNullOrEmpty(accountId) OrElse Not Usable() Then
                Return False
            End If

            Dim connect As String = ConnectionText()

            If connect.Length = 0 Then
                Return False
            End If

            Try
                Using connection As New SqlConnection(connect)
                    Using command As New SqlCommand(
                        "DELETE FROM " & HotelsDb.AspNetUserLoginsTable &
                        " WHERE [LoginProvider] = @provider AND [UserId] = @account", connection)

                        command.Parameters.Add("@provider", SqlDbType.NVarChar, 450).Value = provider
                        command.Parameters.Add("@account", SqlDbType.NVarChar, 450).Value = accountId

                        connection.Open()
                        command.ExecuteNonQuery()
                    End Using
                End Using

                Return True
            Catch ex As Exception
                detail = ex.Message
                Return False
            End Try
        End Function
    End Class

    ''' <summary>Одна строка раздела «вы недавно смотрели».</summary>
    Public Class ViewedItem
        Public Property HotelName As String = ""
        Public Property PriceText As String = ""
        Public Property PageUrl As String = ""
        Public Property SeenAt As DateTime = DateTime.MinValue
    End Class

    ''' <summary>
    ''' «Вы недавно смотрели» — последние уходы к партнёру этого посетителя.
    '''
    ''' Своей таблицы у раздела нет и не нужно: уходы уже пишутся на каждое нажатие по
    ''' карточке (Hit.ashx в dbo.PartnerClicks), и там есть и название гостиницы, и цена,
    ''' и страница, с которой ушли. Не хватало одного — чьё это нажатие; за это отвечает
    ''' колонка account_id (add_partnerclicks_account.sql).
    '''
    ''' Колонки может не быть: скрипт накатывает владелец, а клики писались и до него.
    ''' Поэтому её наличие СПРАШИВАЕТСЯ у базы и запоминается на десять минут — без этого
    ''' вставка клика падала бы до самого накатывания, то есть сломался бы учёт уходов,
    ''' который работает с августа.
    ''' </summary>
    Public Class RecentViews

        ''' <summary>Сколько строк показываем в кабинете.</summary>
        Public Const ShownCount As Integer = 10

        Private Const ColumnCacheKey As String = "hotel24.clicks.accountcolumn"
        Private Const ColumnCacheMinutes As Integer = 10

        Private Shared Function ConnectionText() As String
            Dim settings As ConnectionStringSettings =
                ConfigurationManager.ConnectionStrings(HotelsDb.ConnectionStringName)

            If settings Is Nothing Then
                Return ""
            End If

            Return settings.ConnectionString
        End Function

        ''' <summary>
        ''' Есть ли в таблице уходов колонка account_id. Ответ держится в памяти
        ''' приложения: его спрашивает Hit.ashx на каждом нажатии, и ходить за ним в базу
        ''' каждый раз было бы платой ни за что.
        ''' </summary>
        Public Shared Function AccountColumnExists() As Boolean
            Dim cached As Object = HttpRuntime.Cache(ColumnCacheKey)

            If cached IsNot Nothing Then
                Return Convert.ToBoolean(cached)
            End If

            Dim exists As Boolean = False
            Dim connect As String = ConnectionText()

            If connect.Length > 0 Then
                Try
                    Using connection As New SqlConnection(connect)
                        Using command As New SqlCommand(
                            "SELECT COUNT(*) FROM [" & HotelsDb.StreetDatabaseName &
                            "].sys.columns WHERE object_id = OBJECT_ID(@table) AND name = 'account_id'",
                            connection)

                            command.Parameters.Add("@table", SqlDbType.NVarChar, 400).Value = HotelsDb.PartnerClicksTable

                            connection.Open()

                            exists = (Convert.ToInt32(command.ExecuteScalar()) > 0)
                        End Using
                    End Using
                Catch ex As Exception
                    exists = False
                End Try
            End If

            HttpRuntime.Cache.Insert(ColumnCacheKey, exists, Nothing,
                                     DateTime.UtcNow.AddMinutes(ColumnCacheMinutes), Cache.NoSlidingExpiration)

            Return exists
        End Function

        ''' <summary>
        ''' Последние просмотренные гостиницы, по одной строке на гостиницу.
        '''
        ''' Одну и ту же карточку человек нажимает по нескольку раз (ушёл, вернулся,
        ''' сравнил), и без схлопывания по названию раздел состоял бы из одного отеля.
        ''' Берём самое свежее нажатие по каждому названию — с его ценой и страницей.
        ''' </summary>
        ''' <summary>Имя Seen, а не List — см. Favorites.Saved выше.</summary>
        Public Shared Function Seen(accountId As String, ByRef detail As String) As List(Of ViewedItem)
            detail = ""

            Dim items As New List(Of ViewedItem)

            If String.IsNullOrEmpty(accountId) OrElse Not AccountColumnExists() Then
                Return items
            End If

            Dim connect As String = ConnectionText()

            If connect.Length = 0 Then
                Return items
            End If

            Try
                Using connection As New SqlConnection(connect)
                    Using command As New SqlCommand(
                        "SELECT TOP (" & ShownCount.ToString(CultureInfo.InvariantCulture) & ") " &
                        "hotel_name, hotel_price, currency, page_url, clicked_at FROM (" &
                        "SELECT hotel_name, hotel_price, currency, page_url, clicked_at, " &
                        "ROW_NUMBER() OVER (PARTITION BY hotel_name ORDER BY clicked_at DESC) AS rn " &
                        "FROM " & HotelsDb.PartnerClicksTable & " WHERE account_id = @account " &
                        "AND hotel_name IS NOT NULL AND hotel_name <> ''" &
                        ") x WHERE rn = 1 ORDER BY clicked_at DESC", connection)

                        command.Parameters.Add("@account", SqlDbType.NVarChar, 128).Value = accountId

                        connection.Open()

                        Using reader As SqlDataReader = command.ExecuteReader()
                            While reader.Read()
                                Dim item As New ViewedItem()

                                item.HotelName = TextOf(reader.GetValue(0))
                                item.PriceText = MoneyText(reader.GetValue(1), reader.GetValue(2))
                                item.PageUrl = TextOf(reader.GetValue(3))
                                item.SeenAt = Moment(reader.GetValue(4))

                                items.Add(item)
                            End While
                        End Using
                    End Using
                End Using
            Catch ex As Exception
                detail = ex.Message
            End Try

            Return items
        End Function

        ''' <summary>Цена с её знаком: "3 500 ₽". Цены нет — пустая строка, а не ноль.</summary>
        Private Shared Function MoneyText(price As Object, currency As Object) As String
            If price Is Nothing OrElse TypeOf price Is DBNull Then
                Return ""
            End If

            Dim amount As Decimal = Convert.ToDecimal(price)

            If amount <= 0D Then
                Return ""
            End If

            ' Число и знак — теми же средствами, что и в карточках выдачи
            ' (HotelsFormat): разделитель тысяч и знак валюты на сайте должны быть одни.
            Return HotelsFormat.MoneyNumber(CDbl(amount)) & " " &
                   HotelsFormat.CurrencySymbol(TextOf(currency))
        End Function

        Private Shared Function Moment(value As Object) As DateTime
            If value Is Nothing OrElse TypeOf value Is DBNull Then
                Return DateTime.MinValue
            End If

            Return Convert.ToDateTime(value)
        End Function

        Private Shared Function TextOf(value As Object) As String
            If value Is Nothing OrElse TypeOf value Is DBNull Then
                Return ""
            End If

            Return Convert.ToString(value, CultureInfo.InvariantCulture)
        End Function
    End Class

    ''' <summary>Одна строка раздела «письма, которые вы просили».</summary>
    Public Class MailedItem
        Public Property City As String = ""
        Public Property Place As String = ""
        Public Property CheckIn As String = ""
        Public Property CheckOut As String = ""
        Public Property HotelsCount As Integer = 0
        Public Property Sent As Boolean = False
        Public Property AskedAt As DateTime = DateTime.MinValue
    End Class

    ''' <summary>
    ''' «Письма, которые вы просили» — заявки на подборку из dbo.MailRequests.
    '''
    ''' Таблица пишется с тех пор, как в чате появилась отправка подборок на почту, и уже
    ''' знает и город, и даты, и чем кончилась отправка. Своей таблицы разделу не
    ''' понадобилось — не хватало только колонки account_id
    ''' (add_mailrequests_account.sql), и её наличие, как и у уходов, спрашивается у базы:
    ''' пока скрипт не накатили, заявки пишутся по-прежнему и ничего не ломается.
    ''' </summary>
    Public Class MailHistory

        ''' <summary>Сколько строк показываем в кабинете.</summary>
        Public Const ShownCount As Integer = 10

        Private Const ColumnCacheKey As String = "hotel24.mail.accountcolumn"
        Private Const ColumnCacheMinutes As Integer = 10

        Private Shared Function ConnectionText() As String
            Dim settings As ConnectionStringSettings =
                ConfigurationManager.ConnectionStrings(HotelsDb.ConnectionStringName)

            If settings Is Nothing Then
                Return ""
            End If

            Return settings.ConnectionString
        End Function

        ''' <summary>Есть ли в таблице заявок колонка account_id. Ответ на десять минут.</summary>
        Public Shared Function AccountColumnExists() As Boolean
            Dim cached As Object = HttpRuntime.Cache(ColumnCacheKey)

            If cached IsNot Nothing Then
                Return Convert.ToBoolean(cached)
            End If

            Dim found As Boolean = False
            Dim connect As String = ConnectionText()

            If connect.Length > 0 Then
                Try
                    Using connection As New SqlConnection(connect)
                        Using command As New SqlCommand(
                            "SELECT COUNT(*) FROM [" & HotelsDb.StreetDatabaseName &
                            "].sys.columns WHERE object_id = OBJECT_ID(@table) AND name = 'account_id'",
                            connection)

                            command.Parameters.Add("@table", SqlDbType.NVarChar, 400).Value = HotelsDb.MailRequestsTable

                            connection.Open()

                            found = (Convert.ToInt32(command.ExecuteScalar()) > 0)
                        End Using
                    End Using
                Catch ex As Exception
                    found = False
                End Try
            End If

            HttpRuntime.Cache.Insert(ColumnCacheKey, found, Nothing,
                                     DateTime.UtcNow.AddMinutes(ColumnCacheMinutes), Cache.NoSlidingExpiration)

            Return found
        End Function

        ''' <summary>Последние заявки этого посетителя, свежие сверху.</summary>
        Public Shared Function Asked(accountId As String, ByRef detail As String) As List(Of MailedItem)
            detail = ""

            Dim items As New List(Of MailedItem)

            If String.IsNullOrEmpty(accountId) OrElse Not AccountColumnExists() Then
                Return items
            End If

            Dim connect As String = ConnectionText()

            If connect.Length = 0 Then
                Return items
            End If

            Try
                Using connection As New SqlConnection(connect)
                    Using command As New SqlCommand(
                        "SELECT TOP (" & ShownCount.ToString(CultureInfo.InvariantCulture) & ") " &
                        "city, place, check_in, check_out, hotels_count, status, created_at " &
                        "FROM " & HotelsDb.MailRequestsTable & " WHERE account_id = @account " &
                        "ORDER BY created_at DESC", connection)

                        command.Parameters.Add("@account", SqlDbType.NVarChar, 128).Value = accountId

                        connection.Open()

                        Using reader As SqlDataReader = command.ExecuteReader()
                            While reader.Read()
                                Dim item As New MailedItem()

                                item.City = TextOf(reader.GetValue(0))
                                item.Place = TextOf(reader.GetValue(1))
                                item.CheckIn = DayText(reader.GetValue(2))
                                item.CheckOut = DayText(reader.GetValue(3))
                                item.HotelsCount = NumberOf(reader.GetValue(4))
                                item.Sent = String.Equals(TextOf(reader.GetValue(5)), "sent", StringComparison.OrdinalIgnoreCase)
                                item.AskedAt = MomentOf(reader.GetValue(6))

                                items.Add(item)
                            End While
                        End Using
                    End Using
                End Using
            Catch ex As Exception
                detail = ex.Message
            End Try

            Return items
        End Function

        Private Shared Function TextOf(value As Object) As String
            If value Is Nothing OrElse TypeOf value Is DBNull Then
                Return ""
            End If

            Return Convert.ToString(value, CultureInfo.InvariantCulture)
        End Function

        ''' <summary>Дата заезда или выезда коротко: 14.11. Года нет — заявки свежие.</summary>
        Private Shared Function DayText(value As Object) As String
            If value Is Nothing OrElse TypeOf value Is DBNull Then
                Return ""
            End If

            Return Convert.ToDateTime(value).ToString("dd.MM", CultureInfo.InvariantCulture)
        End Function

        Private Shared Function NumberOf(value As Object) As Integer
            If value Is Nothing OrElse TypeOf value Is DBNull Then
                Return 0
            End If

            Return Convert.ToInt32(value)
        End Function

        Private Shared Function MomentOf(value As Object) As DateTime
            If value Is Nothing OrElse TypeOf value Is DBNull Then
                Return DateTime.MinValue
            End If

            Return Convert.ToDateTime(value)
        End Function
    End Class

    ''' <summary>Один сохранённый запрос к помощнику.</summary>
    Public Class ChatItem
        Public Property Question As String = ""
        Public Property Reply As String = ""
        Public Property City As String = ""
        Public Property Place As String = ""
        Public Property CheckIn As String = ""
        Public Property CheckOut As String = ""
        Public Property HotelsCount As Integer = 0
        Public Property AskedAt As DateTime = DateTime.MinValue
    End Class

    ''' <summary>
    ''' Запросы к ИИ-помощнику, сохранённые в учётную запись (dbo.ChatRequests).
    '''
    ''' Пишутся только у вошедших: у остальных переписка как жила в браузере, так и живёт.
    ''' Таблицы может не быть (скрипт накатывает владелец) — тогда запись молча
    ''' пропускается, и чат работает ровно как раньше. Ответ помощника важнее любой нашей
    ''' записи, поэтому ни одна беда здесь не должна доходить до человека.
    ''' </summary>
    Public Class ChatHistory

        ''' <summary>Сколько запросов показываем в кабинете.</summary>
        Public Const ShownCount As Integer = 5

        ''' <summary>Длины, по которым обрезаем значения, — те же, что у колонок.</summary>
        Private Const MaxQuestionLength As Integer = 1000
        Private Const MaxNameLength As Integer = 200

        Private Const TableCacheKey As String = "hotel24.chathistory.table"
        Private Const TableCacheMinutes As Integer = 10

        Private Shared Function ConnectionText() As String
            Dim settings As ConnectionStringSettings =
                ConfigurationManager.ConnectionStrings(HotelsDb.ConnectionStringName)

            If settings Is Nothing Then
                Return ""
            End If

            Return settings.ConnectionString
        End Function

        ''' <summary>Видна ли таблица. Ответ держится в памяти десять минут.</summary>
        Public Shared Function TableReady() As Boolean
            Dim cached As Object = HttpRuntime.Cache(TableCacheKey)

            If cached IsNot Nothing Then
                Return Convert.ToBoolean(cached)
            End If

            Dim found As Boolean = False
            Dim connect As String = ConnectionText()

            If connect.Length > 0 Then
                Try
                    Using connection As New SqlConnection(connect)
                        Using command As New SqlCommand("SELECT OBJECT_ID(@table)", connection)
                            command.Parameters.Add("@table", SqlDbType.NVarChar, 400).Value = HotelsDb.ChatRequestsTable

                            connection.Open()

                            Dim answer As Object = command.ExecuteScalar()

                            found = answer IsNot Nothing AndAlso Not TypeOf answer Is DBNull
                        End Using
                    End Using
                Catch ex As Exception
                    found = False
                End Try
            End If

            HttpRuntime.Cache.Insert(TableCacheKey, found, Nothing,
                                     DateTime.UtcNow.AddMinutes(TableCacheMinutes), Cache.NoSlidingExpiration)

            Return found
        End Function

        ''' <summary>
        ''' Сохранить запрос и ответ. Молча: это побочная запись, и ни её отказ, ни
        ''' отсутствие таблицы не должны мешать человеку получить ответ помощника.
        ''' </summary>
        Public Shared Sub Save(accountId As String, question As String, reply As String,
                               city As String, place As String,
                               checkIn As String, checkOut As String, hotelsCount As Integer)
            If String.IsNullOrEmpty(accountId) OrElse String.IsNullOrEmpty(question) Then
                Exit Sub
            End If

            If Not TableReady() Then
                Exit Sub
            End If

            Dim connect As String = ConnectionText()

            If connect.Length = 0 Then
                Exit Sub
            End If

            Try
                Using connection As New SqlConnection(connect)
                    Using command As New SqlCommand(
                        "INSERT INTO " & HotelsDb.ChatRequestsTable &
                        " (account_id, question, reply, city, place, check_in, check_out, hotels_count) " &
                        "VALUES (@account, @question, @reply, @city, @place, @checkin, @checkout, @hotels)",
                        connection)

                        command.Parameters.Add("@account", SqlDbType.NVarChar, 128).Value = accountId
                        command.Parameters.Add("@question", SqlDbType.NVarChar, MaxQuestionLength).Value = Cut(question, MaxQuestionLength)
                        command.Parameters.Add("@reply", SqlDbType.NVarChar).Value = DbValue(reply)
                        command.Parameters.Add("@city", SqlDbType.NVarChar, MaxNameLength).Value = DbValue(Cut(city, MaxNameLength))
                        command.Parameters.Add("@place", SqlDbType.NVarChar, MaxNameLength).Value = DbValue(Cut(place, MaxNameLength))
                        command.Parameters.Add("@checkin", SqlDbType.Date).Value = DbDate(checkIn)
                        command.Parameters.Add("@checkout", SqlDbType.Date).Value = DbDate(checkOut)
                        command.Parameters.Add("@hotels", SqlDbType.Int).Value = hotelsCount

                        connection.Open()
                        command.ExecuteNonQuery()
                    End Using
                End Using
            Catch ex As Exception
                ' Запись не удалась — человек об этом знать не должен.
            End Try
        End Sub

        ''' <summary>Последние запросы этого посетителя, свежие сверху.</summary>
        Public Shared Function Asked(accountId As String, ByRef detail As String) As List(Of ChatItem)
            detail = ""

            Dim items As New List(Of ChatItem)

            If String.IsNullOrEmpty(accountId) OrElse Not TableReady() Then
                Return items
            End If

            Dim connect As String = ConnectionText()

            If connect.Length = 0 Then
                Return items
            End If

            Try
                Using connection As New SqlConnection(connect)
                    Using command As New SqlCommand(
                        "SELECT TOP (" & ShownCount.ToString(CultureInfo.InvariantCulture) & ") " &
                        "question, reply, city, place, check_in, check_out, hotels_count, created_at " &
                        "FROM " & HotelsDb.ChatRequestsTable & " WHERE account_id = @account " &
                        "ORDER BY created_at DESC", connection)

                        command.Parameters.Add("@account", SqlDbType.NVarChar, 128).Value = accountId

                        connection.Open()

                        Using reader As SqlDataReader = command.ExecuteReader()
                            While reader.Read()
                                Dim item As New ChatItem()

                                item.Question = TextOf(reader.GetValue(0))
                                item.Reply = TextOf(reader.GetValue(1))
                                item.City = TextOf(reader.GetValue(2))
                                item.Place = TextOf(reader.GetValue(3))
                                item.CheckIn = DayText(reader.GetValue(4))
                                item.CheckOut = DayText(reader.GetValue(5))
                                item.HotelsCount = NumberOf(reader.GetValue(6))
                                item.AskedAt = MomentOf(reader.GetValue(7))

                                items.Add(item)
                            End While
                        End Using
                    End Using
                End Using
            Catch ex As Exception
                detail = ex.Message
            End Try

            Return items
        End Function

        Private Shared Function Cut(value As String, maxLength As Integer) As String
            If String.IsNullOrEmpty(value) Then
                Return ""
            End If

            Dim trimmed As String = value.Trim()

            If trimmed.Length <= maxLength Then
                Return trimmed
            End If

            Return trimmed.Substring(0, maxLength)
        End Function

        Private Shared Function DbValue(value As String) As Object
            If String.IsNullOrEmpty(value) Then
                Return DBNull.Value
            End If

            Return value
        End Function

        ''' <summary>Дата из строки вида 2026-10-25 — именно так их пишет поиск чата.</summary>
        Private Shared Function DbDate(value As String) As Object
            Dim parsed As DateTime

            If Not String.IsNullOrEmpty(value) AndAlso
               DateTime.TryParseExact(value, "yyyy-MM-dd", CultureInfo.InvariantCulture,
                                      DateTimeStyles.None, parsed) Then
                Return parsed.Date
            End If

            Return DBNull.Value
        End Function

        Private Shared Function TextOf(value As Object) As String
            If value Is Nothing OrElse TypeOf value Is DBNull Then
                Return ""
            End If

            Return Convert.ToString(value, CultureInfo.InvariantCulture)
        End Function

        Private Shared Function DayText(value As Object) As String
            If value Is Nothing OrElse TypeOf value Is DBNull Then
                Return ""
            End If

            Return Convert.ToDateTime(value).ToString("dd.MM", CultureInfo.InvariantCulture)
        End Function

        Private Shared Function NumberOf(value As Object) As Integer
            If value Is Nothing OrElse TypeOf value Is DBNull Then
                Return 0
            End If

            Return Convert.ToInt32(value)
        End Function

        Private Shared Function MomentOf(value As Object) As DateTime
            If value Is Nothing OrElse TypeOf value Is DBNull Then
                Return DateTime.MinValue
            End If

            Return Convert.ToDateTime(value)
        End Function
    End Class

    ''' <summary>Один сохранённый поиск со своими ценами.</summary>
    Public Class SavedSearch
        Public Property Id As Long = 0
        Public Property CityName As String = ""
        Public Property PlaceName As String = ""
        Public Property Adults As Integer = 2
        Public Property CheckIn As String = ""
        Public Property CheckOut As String = ""
        Public Property PageUrl As String = ""

        ''' <summary>Цена при сохранении и валюта, в которой она была.</summary>
        Public Property FirstPrice As Double = 0
        Public Property FirstCurrency As String = ""

        ''' <summary>То же при последней проверке. Ноль — ещё не проверяли.</summary>
        Public Property LastPrice As Double = 0
        Public Property LastCurrency As String = ""
        Public Property CheckedAt As DateTime = DateTime.MinValue
        Public Property SavedAt As DateTime = DateTime.MinValue
    End Class

    ''' <summary>
    ''' Сохранённые поиски и слежение за ценой — таблица dbo.SavedSearches.
    '''
    ''' Что здесь происходит. Человек нажимает на странице поиска «Следить за ценой»; мы
    ''' запоминаем сам запрос (город, место, даты, сколько людей) и минимальную цену
    ''' выдачи на этот момент. В кабинете рядом с запросом стоят две цены — та и
    ''' сегодняшняя, — и кнопка «Проверить».
    '''
    ''' Почему проверка по нажатию, а не сама собой. Проверка — это обращение к
    ''' партнёрскому API, то есть ровно такой же поиск, как обычный, со своей стоимостью и
    ''' своими ограничениями по частоте. Обходить все сохранённые поиски всех посетителей
    ''' по расписанию можно будет тогда, когда на сайте заработает почта и человеку будет
    ''' куда прислать «подешевело»: тот обход — это тот же Refresh, только из планировщика.
    ''' До тех пор дёргать партнёров вхолостую незачем.
    '''
    ''' Цены хранятся вместе с валютой и сравниваются только внутри одной: выдача бывает и
    ''' в рублях, и в тенге, и «было 30 000, стало 4 000» на смене валюты — не скидка.
    ''' </summary>
    Public Class SavedSearches

        ''' <summary>Сколько запросов разрешаем держать одному человеку.</summary>
        Public Const MaxPerAccount As Integer = 10

        ''' <summary>Сколько проверок цены в час разрешено одной учётной записи.</summary>
        Private Const ChecksPerHour As Integer = 20

        Private Const MaxNameLength As Integer = 200
        Private Const MaxUrlLength As Integer = 500
        Private Const TableCacheKey As String = "hotel24.searches.table"
        Private Const TableCacheMinutes As Integer = 10

        Private Shared Function ConnectionText() As String
            Dim settings As ConnectionStringSettings =
                ConfigurationManager.ConnectionStrings(HotelsDb.ConnectionStringName)

            If settings Is Nothing Then
                Return ""
            End If

            Return settings.ConnectionString
        End Function

        ''' <summary>Видна ли таблица. Ответ держится в памяти десять минут.</summary>
        Public Shared Function TableReady() As Boolean
            Dim cached As Object = HttpRuntime.Cache(TableCacheKey)

            If cached IsNot Nothing Then
                Return Convert.ToBoolean(cached)
            End If

            Dim found As Boolean = False
            Dim connect As String = ConnectionText()

            If connect.Length > 0 Then
                Try
                    Using connection As New SqlConnection(connect)
                        Using command As New SqlCommand("SELECT OBJECT_ID(@table)", connection)
                            command.Parameters.Add("@table", SqlDbType.NVarChar, 400).Value = HotelsDb.SavedSearchesTable

                            connection.Open()

                            Dim answer As Object = command.ExecuteScalar()

                            found = answer IsNot Nothing AndAlso Not TypeOf answer Is DBNull
                        End Using
                    End Using
                Catch ex As Exception
                    found = False
                End Try
            End If

            HttpRuntime.Cache.Insert(TableCacheKey, found, Nothing,
                                     DateTime.UtcNow.AddMinutes(TableCacheMinutes), Cache.NoSlidingExpiration)

            Return found
        End Function

        ''' <summary>Все сохранённые запросы этого человека, свежие сверху.</summary>
        Public Shared Function All(accountId As String, ByRef detail As String) As List(Of SavedSearch)
            detail = ""

            Dim items As New List(Of SavedSearch)

            If String.IsNullOrEmpty(accountId) OrElse Not TableReady() Then
                Return items
            End If

            Dim connect As String = ConnectionText()

            If connect.Length = 0 Then
                Return items
            End If

            Try
                Using connection As New SqlConnection(connect)
                    Using command As New SqlCommand(
                        "SELECT TOP (" & MaxPerAccount.ToString(CultureInfo.InvariantCulture) & ") " &
                        "search_id, city_name, place_name, adults, check_in, check_out, page_url, " &
                        "first_price, first_currency, last_price, last_currency, last_checked_at, created_at " &
                        "FROM " & HotelsDb.SavedSearchesTable & " WHERE account_id = @account " &
                        "ORDER BY created_at DESC", connection)

                        command.Parameters.Add("@account", SqlDbType.NVarChar, 128).Value = accountId

                        connection.Open()

                        Using reader As SqlDataReader = command.ExecuteReader()
                            While reader.Read()
                                items.Add(ReadRow(reader))
                            End While
                        End Using
                    End Using
                End Using
            Catch ex As Exception
                detail = ex.Message
            End Try

            Return items
        End Function

        Private Shared Function ReadRow(reader As SqlDataReader) As SavedSearch
            Dim item As New SavedSearch()

            item.Id = Convert.ToInt64(reader.GetValue(0))
            item.CityName = TextOf(reader.GetValue(1))
            item.PlaceName = TextOf(reader.GetValue(2))
            item.Adults = NumberOf(reader.GetValue(3))
            item.CheckIn = DateText(reader.GetValue(4))
            item.CheckOut = DateText(reader.GetValue(5))
            item.PageUrl = TextOf(reader.GetValue(6))
            item.FirstPrice = MoneyOf(reader.GetValue(7))
            item.FirstCurrency = TextOf(reader.GetValue(8))
            item.LastPrice = MoneyOf(reader.GetValue(9))
            item.LastCurrency = TextOf(reader.GetValue(10))
            item.CheckedAt = MomentOf(reader.GetValue(11))
            item.SavedAt = MomentOf(reader.GetValue(12))

            Return item
        End Function

        ''' <summary>
        ''' Сохранить запрос. Возвращает "" — сохранили, иначе текст для человека.
        '''
        ''' Цена берётся не со слов браузера, а своим поиском: иначе «было» и «стало»
        ''' считались бы по-разному, и сравнение между ними ничего бы не значило.
        ''' </summary>
        Public Shared Function Save(accountId As String, cityName As String, placeName As String,
                                    adults As Integer, checkIn As String, checkOut As String,
                                    pageUrl As String, ByRef detail As String) As String
            detail = ""

            If String.IsNullOrEmpty(accountId) Then
                Return "Войдите, чтобы следить за ценой."
            End If

            If Not TableReady() Then
                detail = "таблицы " & HotelsDb.SavedSearchesTable & " не видно"
                Return "Слежение за ценой пока не включено."
            End If

            Dim city As String = Cut(cityName, MaxNameLength)

            If city.Length = 0 Then
                Return "Непонятно, какой город сохранять."
            End If

            Dim connect As String = ConnectionText()

            If connect.Length = 0 Then
                detail = "строка подключения " & HotelsDb.ConnectionStringName & " не найдена"
                Return "Сохранить сейчас не получилось."
            End If

            If Count(accountId) >= MaxPerAccount Then
                Return "Сохранено уже " & MaxPerAccount.ToString(CultureInfo.InvariantCulture) &
                       " запросов — уберите ненужные в кабинете."
            End If

            ' Цена на сейчас. Поиск может и не отработать (партнёр молчит, даты в прошлом) —
            ' тогда запрос всё равно сохраняется, просто без цены: следить за ним человек
            ' просил, а цену добудем при первой же проверке.
            Dim currency As String = ""
            Dim price As Double = MinPrice(city, placeName, adults, checkIn, checkOut, currency)

            Try
                Using connection As New SqlConnection(connect)
                    Using command As New SqlCommand(
                        "INSERT INTO " & HotelsDb.SavedSearchesTable &
                        " (account_id, city_name, place_name, adults, check_in, check_out, page_url, " &
                        "first_price, first_currency, last_price, last_currency, last_checked_at) " &
                        "VALUES (@account, @city, @place, @adults, @checkin, @checkout, @url, " &
                        "@price, @currency, @price, @currency, @checked)", connection)

                        command.Parameters.Add("@account", SqlDbType.NVarChar, 128).Value = accountId
                        command.Parameters.Add("@city", SqlDbType.NVarChar, MaxNameLength).Value = city
                        command.Parameters.Add("@place", SqlDbType.NVarChar, MaxNameLength).Value = DbValue(Cut(placeName, MaxNameLength))
                        command.Parameters.Add("@adults", SqlDbType.Int).Value = Guests(adults)
                        command.Parameters.Add("@checkin", SqlDbType.Date).Value = DbDate(checkIn)
                        command.Parameters.Add("@checkout", SqlDbType.Date).Value = DbDate(checkOut)
                        command.Parameters.Add("@url", SqlDbType.NVarChar, MaxUrlLength).Value = DbValue(Cut(pageUrl, MaxUrlLength))

                        Dim priceParam As SqlParameter = command.Parameters.Add("@price", SqlDbType.Decimal)

                        priceParam.Precision = 18
                        priceParam.Scale = 2
                        priceParam.Value = DbPrice(price)

                        command.Parameters.Add("@currency", SqlDbType.VarChar, 8).Value = DbValue(currency)

                        If price > 0 Then
                            command.Parameters.Add("@checked", SqlDbType.DateTime2).Value = DateTime.UtcNow
                        Else
                            command.Parameters.Add("@checked", SqlDbType.DateTime2).Value = DBNull.Value
                        End If

                        connection.Open()
                        command.ExecuteNonQuery()
                    End Using
                End Using
            Catch ex As Exception
                detail = ex.Message
                Return "Сохранить сейчас не получилось."
            End Try

            Return ""
        End Function

        ''' <summary>Убрать запрос из сохранённых.</summary>
        Public Shared Function Remove(accountId As String, searchId As Long, ByRef detail As String) As Boolean
            detail = ""

            If String.IsNullOrEmpty(accountId) OrElse searchId <= 0 OrElse Not TableReady() Then
                Return False
            End If

            Dim connect As String = ConnectionText()

            If connect.Length = 0 Then
                Return False
            End If

            Try
                Using connection As New SqlConnection(connect)
                    Using command As New SqlCommand(
                        "DELETE FROM " & HotelsDb.SavedSearchesTable &
                        " WHERE search_id = @id AND account_id = @account", connection)

                        command.Parameters.Add("@id", SqlDbType.BigInt).Value = searchId
                        command.Parameters.Add("@account", SqlDbType.NVarChar, 128).Value = accountId

                        connection.Open()
                        command.ExecuteNonQuery()
                    End Using
                End Using

                Return True
            Catch ex As Exception
                detail = ex.Message
                Return False
            End Try
        End Function

        ''' <summary>
        ''' Пересчитать цену одного запроса. Возвращает "" — проверили, иначе текст для
        ''' человека. Это и есть то действие, которое однажды будет делать планировщик.
        ''' </summary>
        Public Shared Function Refresh(accountId As String, searchId As Long, ByRef detail As String) As String
            detail = ""

            If String.IsNullOrEmpty(accountId) OrElse searchId <= 0 OrElse Not TableReady() Then
                Return "Проверить сейчас не получилось."
            End If

            If Not AllowCheck(accountId) Then
                Return "Слишком много проверок подряд. Попробуйте через час."
            End If

            Dim one As SavedSearch = Nothing

            For Each item As SavedSearch In All(accountId, detail)
                If item.Id = searchId Then
                    one = item
                    Exit For
                End If
            Next

            If one Is Nothing Then
                Return "Этот запрос уже не сохранён."
            End If

            Dim currency As String = ""
            Dim price As Double = MinPrice(one.CityName, one.PlaceName, one.Adults, one.CheckIn, one.CheckOut, currency)

            If price <= 0 Then
                Return "Сейчас по этому запросу цен нет."
            End If

            Dim connect As String = ConnectionText()

            Try
                Using connection As New SqlConnection(connect)
                    Using command As New SqlCommand(
                        "UPDATE " & HotelsDb.SavedSearchesTable &
                        " SET last_price = @price, last_currency = @currency, last_checked_at = @checked " &
                        "WHERE search_id = @id AND account_id = @account", connection)

                        Dim priceParam As SqlParameter = command.Parameters.Add("@price", SqlDbType.Decimal)

                        priceParam.Precision = 18
                        priceParam.Scale = 2
                        priceParam.Value = DbPrice(price)

                        command.Parameters.Add("@currency", SqlDbType.VarChar, 8).Value = DbValue(currency)
                        command.Parameters.Add("@checked", SqlDbType.DateTime2).Value = DateTime.UtcNow
                        command.Parameters.Add("@id", SqlDbType.BigInt).Value = searchId
                        command.Parameters.Add("@account", SqlDbType.NVarChar, 128).Value = accountId

                        connection.Open()
                        command.ExecuteNonQuery()
                    End Using
                End Using
            Catch ex As Exception
                detail = ex.Message
                Return "Проверить сейчас не получилось."
            End Try

            ' Если первой цены не было (при сохранении поиск не отработал), считаем
            ' сегодняшнюю первой: иначе сравнивать будет не с чем никогда.
            FillFirstPriceIfEmpty(searchId, accountId, price, currency)

            Return ""
        End Function

        Private Shared Sub FillFirstPriceIfEmpty(searchId As Long, accountId As String,
                                                 price As Double, currency As String)
            Dim connect As String = ConnectionText()

            If connect.Length = 0 Then
                Exit Sub
            End If

            Try
                Using connection As New SqlConnection(connect)
                    Using command As New SqlCommand(
                        "UPDATE " & HotelsDb.SavedSearchesTable &
                        " SET first_price = @price, first_currency = @currency " &
                        "WHERE search_id = @id AND account_id = @account AND first_price IS NULL", connection)

                        Dim priceParam As SqlParameter = command.Parameters.Add("@price", SqlDbType.Decimal)

                        priceParam.Precision = 18
                        priceParam.Scale = 2
                        priceParam.Value = DbPrice(price)

                        command.Parameters.Add("@currency", SqlDbType.VarChar, 8).Value = DbValue(currency)
                        command.Parameters.Add("@id", SqlDbType.BigInt).Value = searchId
                        command.Parameters.Add("@account", SqlDbType.NVarChar, 128).Value = accountId

                        connection.Open()
                        command.ExecuteNonQuery()
                    End Using
                End Using
            Catch ex As Exception
                ' Не вышло — не беда: цена «стало» уже записана.
            End Try
        End Sub

        ''' <summary>Сколько запросов уже сохранено.</summary>
        Public Shared Function Count(accountId As String) As Integer
            Dim connect As String = ConnectionText()

            If connect.Length = 0 OrElse String.IsNullOrEmpty(accountId) OrElse Not TableReady() Then
                Return 0
            End If

            Try
                Using connection As New SqlConnection(connect)
                    Using command As New SqlCommand(
                        "SELECT COUNT(*) FROM " & HotelsDb.SavedSearchesTable &
                        " WHERE account_id = @account", connection)

                        command.Parameters.Add("@account", SqlDbType.NVarChar, 128).Value = accountId

                        connection.Open()

                        Return Convert.ToInt32(command.ExecuteScalar())
                    End Using
                End Using
            Catch ex As Exception
                Return 0
            End Try
        End Function

        ''' <summary>
        ''' Минимальная цена выдачи по запросу. Тем же поиском, которым пользуется
        ''' ИИ-помощник: второй способ искать то же самое однажды разошёлся бы с первым.
        ''' Ноль — цен нет или поиск не отработал.
        ''' </summary>
        Private Shared Function MinPrice(cityName As String, placeName As String, adults As Integer,
                                         checkIn As String, checkOut As String, ByRef currency As String) As Double
            currency = ""

            Try
                Dim outcome As ChatHotelSearchResult =
                    ChatHotelSearch.Find(cityName, placeName, Guests(adults), Nothing, "",
                                         checkIn, checkOut, "")

                If outcome Is Nothing OrElse outcome.Hotels Is Nothing Then
                    Return 0
                End If

                Dim best As Double = 0

                For Each hotel As YandexHotel In outcome.Hotels
                    ' Цена у гостиницы Decimal, а считаем мы в Double: приводим явно, а не
                    ' полагаемся на то, что Option Strict выключен.
                    If hotel.Price.HasValue Then
                        Dim amount As Double = CDbl(hotel.Price.Value)

                        If amount > 0 AndAlso (best = 0 OrElse amount < best) Then
                            best = amount
                            currency = If(hotel.Currency, "")
                        End If
                    End If
                Next

                Return best
            Catch ex As Exception
                Return 0
            End Try
        End Function

        ''' <summary>Сколько человек едет. Ноль и отрицательные — это двое по умолчанию.</summary>
        Private Shared Function Guests(adults As Integer) As Integer
            If adults < 1 OrElse adults > 20 Then
                Return 2
            End If

            Return adults
        End Function

        ''' <summary>Потолок проверок цены: каждая — это обращение к партнёрскому API.</summary>
        Private Shared Function AllowCheck(accountId As String) As Boolean
            Dim key As String = "acc_pricecheck|" & accountId
            Dim counter As Object = HttpRuntime.Cache(key)

            If counter Is Nothing Then
                HttpRuntime.Cache.Insert(key, New Integer() {1}, Nothing,
                                         DateTime.UtcNow.AddHours(1), Cache.NoSlidingExpiration)
                Return True
            End If

            Dim box As Integer() = TryCast(counter, Integer())

            If box Is Nothing Then
                Return True
            End If

            If box(0) >= ChecksPerHour Then
                Return False
            End If

            ' Счётчик меняется В САМОМ объекте: присваивание Cache(key) = ... положило бы
            ' запись заново, уже без срока жизни, и окно перестало бы заканчиваться.
            box(0) += 1

            Return True
        End Function

        Private Shared Function Cut(value As String, maxLength As Integer) As String
            If String.IsNullOrEmpty(value) Then
                Return ""
            End If

            Dim trimmed As String = value.Trim()

            If trimmed.Length <= maxLength Then
                Return trimmed
            End If

            Return trimmed.Substring(0, maxLength)
        End Function

        Private Shared Function DbValue(value As String) As Object
            If String.IsNullOrEmpty(value) Then
                Return DBNull.Value
            End If

            Return value
        End Function

        Private Shared Function DbPrice(value As Double) As Object
            If value <= 0 Then
                Return DBNull.Value
            End If

            Return Convert.ToDecimal(value)
        End Function

        Private Shared Function DbDate(value As String) As Object
            Dim parsed As DateTime

            If Not String.IsNullOrEmpty(value) AndAlso
               DateTime.TryParseExact(value, "yyyy-MM-dd", CultureInfo.InvariantCulture,
                                      DateTimeStyles.None, parsed) Then
                Return parsed.Date
            End If

            Return DBNull.Value
        End Function

        Private Shared Function TextOf(value As Object) As String
            If value Is Nothing OrElse TypeOf value Is DBNull Then
                Return ""
            End If

            Return Convert.ToString(value, CultureInfo.InvariantCulture)
        End Function

        ''' <summary>Дата из базы в том же виде, в каком её ждёт поиск: 2026-11-14.</summary>
        Private Shared Function DateText(value As Object) As String
            If value Is Nothing OrElse TypeOf value Is DBNull Then
                Return ""
            End If

            Return Convert.ToDateTime(value).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
        End Function

        Private Shared Function NumberOf(value As Object) As Integer
            If value Is Nothing OrElse TypeOf value Is DBNull Then
                Return 0
            End If

            Return Convert.ToInt32(value)
        End Function

        Private Shared Function MoneyOf(value As Object) As Double
            If value Is Nothing OrElse TypeOf value Is DBNull Then
                Return 0
            End If

            Return Convert.ToDouble(value)
        End Function

        Private Shared Function MomentOf(value As Object) As DateTime
            If value Is Nothing OrElse TypeOf value Is DBNull Then
                Return DateTime.MinValue
            End If

            Return Convert.ToDateTime(value)
        End Function
    End Class

    ''' <summary>Один сохранённый план поездки.</summary>
    Public Class TripPlan
        Public Property Id As Long = 0
        Public Property Title As String = ""
        Public Property FromCity As String = ""
        Public Property ToCity As String = ""
        Public Property TravelDate As String = ""
        Public Property CheckIn As String = ""
        Public Property CheckOut As String = ""
        Public Property Adults As Integer = 0

        ''' <summary>Что сказал помощник словами.</summary>
        Public Property Reply As String = ""

        ''' <summary>Снимок находки (рейсы и гостиницы) в JSON — разбирает его страница плана.</summary>
        Public Property Snapshot As String = ""

        Public Property SavedAt As DateTime = DateTime.MinValue
    End Class

    ''' <summary>
    ''' Планы поездок — таблица dbo.TripPlans (trip_plans_table.sql).
    '''
    ''' Помощник умеет собрать поездку целиком, но его ответ живёт до закрытия вкладки.
    ''' Здесь он получает адрес: страница /trip?id=..., список в кабинете и жизнь дольше
    ''' одной переписки.
    '''
    ''' Снимок находки приходит из браузера — сервер прошлый ответ помощника не помнит.
    ''' Поэтому две меры: потолок на размер (что угодно длиной в мегабайт в базу не
    ''' попадёт) и экранирование всего при показе. Подделать человек может только СВОЙ
    ''' план, который больше никто не увидит.
    ''' </summary>
    Public Class TripPlans

        ''' <summary>Сколько планов разрешаем держать одному человеку.</summary>
        Public Const MaxPerAccount As Integer = 20

        ''' <summary>Потолок на снимок. Восемь рейсов и восемь гостиниц — это несколько
        ''' килобайт; всё, что сильно больше, в план не поместится и не нужно.</summary>
        Private Const MaxSnapshotLength As Integer = 65536

        Private Const MaxReplyLength As Integer = 8000
        Private Const MaxTitleLength As Integer = 300
        Private Const MaxNameLength As Integer = 200
        Private Const TableCacheKey As String = "hotel24.trips.table"
        Private Const TableCacheMinutes As Integer = 10

        Private Shared Function ConnectionText() As String
            Dim settings As ConnectionStringSettings =
                ConfigurationManager.ConnectionStrings(HotelsDb.ConnectionStringName)

            If settings Is Nothing Then
                Return ""
            End If

            Return settings.ConnectionString
        End Function

        ''' <summary>Видна ли таблица. Ответ держится в памяти десять минут.</summary>
        Public Shared Function TableReady() As Boolean
            Dim cached As Object = HttpRuntime.Cache(TableCacheKey)

            If cached IsNot Nothing Then
                Return Convert.ToBoolean(cached)
            End If

            Dim found As Boolean = False
            Dim connect As String = ConnectionText()

            If connect.Length > 0 Then
                Try
                    Using connection As New SqlConnection(connect)
                        Using command As New SqlCommand("SELECT OBJECT_ID(@table)", connection)
                            command.Parameters.Add("@table", SqlDbType.NVarChar, 400).Value = HotelsDb.TripPlansTable

                            connection.Open()

                            Dim answer As Object = command.ExecuteScalar()

                            found = answer IsNot Nothing AndAlso Not TypeOf answer Is DBNull
                        End Using
                    End Using
                Catch ex As Exception
                    found = False
                End Try
            End If

            HttpRuntime.Cache.Insert(TableCacheKey, found, Nothing,
                                     DateTime.UtcNow.AddMinutes(TableCacheMinutes), Cache.NoSlidingExpiration)

            Return found
        End Function

        ''' <summary>
        ''' Сохранить план. Возвращает "" — сохранили (ключ новой записи приезжает в
        ''' savedId), иначе текст для человека.
        ''' </summary>
        Public Shared Function Save(accountId As String, plan As TripPlan,
                                    ByRef savedId As Long, ByRef detail As String) As String
            savedId = 0
            detail = ""

            If String.IsNullOrEmpty(accountId) Then
                Return "Войдите, чтобы сохранить поездку."
            End If

            If plan Is Nothing OrElse plan.Title.Trim().Length = 0 Then
                Return "Нечего сохранять."
            End If

            If Not TableReady() Then
                detail = "таблицы " & HotelsDb.TripPlansTable & " не видно"
                Return "Сохранение поездок пока не включено."
            End If

            If Count(accountId) >= MaxPerAccount Then
                Return "Сохранено уже " & MaxPerAccount.ToString(CultureInfo.InvariantCulture) &
                       " поездок — уберите ненужные в кабинете."
            End If

            Dim connect As String = ConnectionText()

            If connect.Length = 0 Then
                detail = "строка подключения " & HotelsDb.ConnectionStringName & " не найдена"
                Return "Сохранить сейчас не получилось."
            End If

            Try
                Using connection As New SqlConnection(connect)
                    Using command As New SqlCommand(
                        "INSERT INTO " & HotelsDb.TripPlansTable &
                        " (account_id, title, from_city, to_city, travel_date, check_in, check_out, " &
                        "adults, reply, snapshot) OUTPUT INSERTED.plan_id " &
                        "VALUES (@account, @title, @from, @to, @travel, @checkin, @checkout, " &
                        "@adults, @reply, @snapshot)", connection)

                        command.Parameters.Add("@account", SqlDbType.NVarChar, 128).Value = accountId
                        command.Parameters.Add("@title", SqlDbType.NVarChar, MaxTitleLength).Value = Cut(plan.Title, MaxTitleLength)
                        command.Parameters.Add("@from", SqlDbType.NVarChar, MaxNameLength).Value = DbValue(Cut(plan.FromCity, MaxNameLength))
                        command.Parameters.Add("@to", SqlDbType.NVarChar, MaxNameLength).Value = DbValue(Cut(plan.ToCity, MaxNameLength))
                        command.Parameters.Add("@travel", SqlDbType.Date).Value = DbDate(plan.TravelDate)
                        command.Parameters.Add("@checkin", SqlDbType.Date).Value = DbDate(plan.CheckIn)
                        command.Parameters.Add("@checkout", SqlDbType.Date).Value = DbDate(plan.CheckOut)

                        If plan.Adults > 0 Then
                            command.Parameters.Add("@adults", SqlDbType.Int).Value = plan.Adults
                        Else
                            command.Parameters.Add("@adults", SqlDbType.Int).Value = DBNull.Value
                        End If

                        command.Parameters.Add("@reply", SqlDbType.NVarChar).Value = DbValue(Cut(plan.Reply, MaxReplyLength))
                        command.Parameters.Add("@snapshot", SqlDbType.NVarChar).Value = DbValue(Cut(plan.Snapshot, MaxSnapshotLength))

                        connection.Open()

                        Dim answer As Object = command.ExecuteScalar()

                        If answer IsNot Nothing AndAlso Not TypeOf answer Is DBNull Then
                            savedId = Convert.ToInt64(answer)
                        End If
                    End Using
                End Using
            Catch ex As Exception
                detail = ex.Message
                Return "Сохранить сейчас не получилось."
            End Try

            Return ""
        End Function

        ''' <summary>
        ''' Все планы этого человека, свежие сверху. Снимок и слова помощника сюда НЕ
        ''' читаются: списку они не нужны, а весят больше всего остального вместе взятого.
        ''' </summary>
        Public Shared Function All(accountId As String, ByRef detail As String) As List(Of TripPlan)
            detail = ""

            Dim items As New List(Of TripPlan)

            If String.IsNullOrEmpty(accountId) OrElse Not TableReady() Then
                Return items
            End If

            Dim connect As String = ConnectionText()

            If connect.Length = 0 Then
                Return items
            End If

            Try
                Using connection As New SqlConnection(connect)
                    Using command As New SqlCommand(
                        "SELECT TOP (" & MaxPerAccount.ToString(CultureInfo.InvariantCulture) & ") " &
                        "plan_id, title, from_city, to_city, travel_date, check_in, check_out, adults, created_at " &
                        "FROM " & HotelsDb.TripPlansTable & " WHERE account_id = @account " &
                        "ORDER BY created_at DESC", connection)

                        command.Parameters.Add("@account", SqlDbType.NVarChar, 128).Value = accountId

                        connection.Open()

                        Using reader As SqlDataReader = command.ExecuteReader()
                            While reader.Read()
                                Dim item As New TripPlan()

                                item.Id = Convert.ToInt64(reader.GetValue(0))
                                item.Title = TextOf(reader.GetValue(1))
                                item.FromCity = TextOf(reader.GetValue(2))
                                item.ToCity = TextOf(reader.GetValue(3))
                                item.TravelDate = DateText(reader.GetValue(4))
                                item.CheckIn = DateText(reader.GetValue(5))
                                item.CheckOut = DateText(reader.GetValue(6))
                                item.Adults = NumberOf(reader.GetValue(7))
                                item.SavedAt = MomentOf(reader.GetValue(8))

                                items.Add(item)
                            End While
                        End Using
                    End Using
                End Using
            Catch ex As Exception
                detail = ex.Message
            End Try

            Return items
        End Function

        ''' <summary>
        ''' Один план целиком, со снимком и словами помощника. Ключ ВСЕГДА вместе с
        ''' учётной записью: чужой план по подобранному номеру открыть нельзя.
        ''' </summary>
        Public Shared Function One(accountId As String, planId As Long, ByRef detail As String) As TripPlan
            detail = ""

            If String.IsNullOrEmpty(accountId) OrElse planId <= 0 OrElse Not TableReady() Then
                Return Nothing
            End If

            Dim connect As String = ConnectionText()

            If connect.Length = 0 Then
                Return Nothing
            End If

            Try
                Using connection As New SqlConnection(connect)
                    Using command As New SqlCommand(
                        "SELECT TOP 1 plan_id, title, from_city, to_city, travel_date, check_in, check_out, " &
                        "adults, created_at, reply, snapshot FROM " & HotelsDb.TripPlansTable &
                        " WHERE plan_id = @id AND account_id = @account", connection)

                        command.Parameters.Add("@id", SqlDbType.BigInt).Value = planId
                        command.Parameters.Add("@account", SqlDbType.NVarChar, 128).Value = accountId

                        connection.Open()

                        Using reader As SqlDataReader = command.ExecuteReader()
                            If Not reader.Read() Then
                                Return Nothing
                            End If

                            Dim item As New TripPlan()

                            item.Id = Convert.ToInt64(reader.GetValue(0))
                            item.Title = TextOf(reader.GetValue(1))
                            item.FromCity = TextOf(reader.GetValue(2))
                            item.ToCity = TextOf(reader.GetValue(3))
                            item.TravelDate = DateText(reader.GetValue(4))
                            item.CheckIn = DateText(reader.GetValue(5))
                            item.CheckOut = DateText(reader.GetValue(6))
                            item.Adults = NumberOf(reader.GetValue(7))
                            item.SavedAt = MomentOf(reader.GetValue(8))
                            item.Reply = TextOf(reader.GetValue(9))
                            item.Snapshot = TextOf(reader.GetValue(10))

                            Return item
                        End Using
                    End Using
                End Using
            Catch ex As Exception
                detail = ex.Message
                Return Nothing
            End Try
        End Function

        ''' <summary>Убрать план.</summary>
        Public Shared Function Remove(accountId As String, planId As Long, ByRef detail As String) As Boolean
            detail = ""

            If String.IsNullOrEmpty(accountId) OrElse planId <= 0 OrElse Not TableReady() Then
                Return False
            End If

            Dim connect As String = ConnectionText()

            If connect.Length = 0 Then
                Return False
            End If

            Try
                Using connection As New SqlConnection(connect)
                    Using command As New SqlCommand(
                        "DELETE FROM " & HotelsDb.TripPlansTable &
                        " WHERE plan_id = @id AND account_id = @account", connection)

                        command.Parameters.Add("@id", SqlDbType.BigInt).Value = planId
                        command.Parameters.Add("@account", SqlDbType.NVarChar, 128).Value = accountId

                        connection.Open()
                        command.ExecuteNonQuery()
                    End Using
                End Using

                Return True
            Catch ex As Exception
                detail = ex.Message
                Return False
            End Try
        End Function

        ''' <summary>Сколько планов уже сохранено.</summary>
        Public Shared Function Count(accountId As String) As Integer
            Dim connect As String = ConnectionText()

            If connect.Length = 0 OrElse String.IsNullOrEmpty(accountId) OrElse Not TableReady() Then
                Return 0
            End If

            Try
                Using connection As New SqlConnection(connect)
                    Using command As New SqlCommand(
                        "SELECT COUNT(*) FROM " & HotelsDb.TripPlansTable &
                        " WHERE account_id = @account", connection)

                        command.Parameters.Add("@account", SqlDbType.NVarChar, 128).Value = accountId

                        connection.Open()

                        Return Convert.ToInt32(command.ExecuteScalar())
                    End Using
                End Using
            Catch ex As Exception
                Return 0
            End Try
        End Function

        Private Shared Function Cut(value As String, maxLength As Integer) As String
            If String.IsNullOrEmpty(value) Then
                Return ""
            End If

            Dim trimmed As String = value.Trim()

            If trimmed.Length <= maxLength Then
                Return trimmed
            End If

            Return trimmed.Substring(0, maxLength)
        End Function

        Private Shared Function DbValue(value As String) As Object
            If String.IsNullOrEmpty(value) Then
                Return DBNull.Value
            End If

            Return value
        End Function

        Private Shared Function DbDate(value As String) As Object
            Dim parsed As DateTime

            If Not String.IsNullOrEmpty(value) AndAlso
               DateTime.TryParseExact(value, "yyyy-MM-dd", CultureInfo.InvariantCulture,
                                      DateTimeStyles.None, parsed) Then
                Return parsed.Date
            End If

            Return DBNull.Value
        End Function

        Private Shared Function TextOf(value As Object) As String
            If value Is Nothing OrElse TypeOf value Is DBNull Then
                Return ""
            End If

            Return Convert.ToString(value, CultureInfo.InvariantCulture)
        End Function

        ''' <summary>Дата из базы в том же виде, в каком её прислал браузер: 2026-11-14.</summary>
        Private Shared Function DateText(value As Object) As String
            If value Is Nothing OrElse TypeOf value Is DBNull Then
                Return ""
            End If

            Return Convert.ToDateTime(value).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
        End Function

        Private Shared Function NumberOf(value As Object) As Integer
            If value Is Nothing OrElse TypeOf value Is DBNull Then
                Return 0
            End If

            Return Convert.ToInt32(value)
        End Function

        Private Shared Function MomentOf(value As Object) As DateTime
            If value Is Nothing OrElse TypeOf value Is DBNull Then
                Return DateTime.MinValue
            End If

            Return Convert.ToDateTime(value)
        End Function
    End Class

    ''' <summary>
    ''' Выгрузка своих данных и удаление учётной записи — две кнопки в кабинете.
    '''
    ''' Почему удаление устроено сложнее, чем один DELETE. Строку в dbo.AspNetUsers
    ''' держат внешние ключи: таблицу делали не мы, и какие именно спутники Identity там
    ''' заведены, нам никто не обещал (именно они и не дали сделать TRUNCATE). Поэтому
    ''' список ссылающихся таблиц СПРАШИВАЕТСЯ у базы, а не выдумывается: что ссылается,
    ''' то и чистится, и ровно по той колонке, которой ссылается.
    '''
    ''' Уходы к партнёру НЕ удаляются, а обезличиваются (account_id становится пустым).
    ''' Это не хитрость: человек просит удалить СЕБЯ, а не выкинуть из отчётов владельца
    ''' тот факт, что по такой-то странице в такой-то день кто-то ушёл к партнёру. После
    ''' обезличивания строка перестаёт быть его данными и становится просто цифрой.
    ''' </summary>
    Public Class AccountErase

        Private Shared Function ConnectionText() As String
            Dim settings As ConnectionStringSettings =
                ConfigurationManager.ConnectionStrings(HotelsDb.ConnectionStringName)

            If settings Is Nothing Then
                Return ""
            End If

            Return settings.ConnectionString
        End Function

        ''' <summary>
        ''' Всё, что сайт о человеке знает, — одним куском JSON: сама учётная запись,
        ''' избранное и просмотренное. Больше о нём на сайте ничего и нет.
        ''' </summary>
        Public Shared Function Export(row As AccountRow) As String
            Dim answer As New Dictionary(Of String, Object)

            If row Is Nothing Then
                Return "{}"
            End If

            Dim account As New Dictionary(Of String, Object)

            account("email") = row.Email
            account("email_confirmed") = row.EmailConfirmed
            account("has_password") = (row.PasswordHash.Length > 0)
            account("yandex_linked") = ExternalLogins.Linked(row.Id, ExternalLogins.YandexProvider)

            Dim favoritesDetail As String = ""
            Dim saved As New List(Of Object)

            For Each item As FavoriteItem In Favorites.Saved(row.Id, favoritesDetail)
                Dim one As New Dictionary(Of String, Object)

                one("name") = item.Name
                one("price") = item.Price
                one("url") = item.Url
                one("added_at_ms") = item.AddedAt

                saved.Add(one)
            Next

            Dim viewedDetail As String = ""
            Dim seen As New List(Of Object)

            For Each item As ViewedItem In RecentViews.Seen(row.Id, viewedDetail)
                Dim one As New Dictionary(Of String, Object)

                one("name") = item.HotelName
                one("price") = item.PriceText
                one("page") = item.PageUrl
                one("seen_at_utc") = item.SeenAt.ToString("s", CultureInfo.InvariantCulture)

                seen.Add(one)
            Next

            Dim mailDetail As String = ""
            Dim letters As New List(Of Object)

            For Each item As MailedItem In MailHistory.Asked(row.Id, mailDetail)
                Dim one As New Dictionary(Of String, Object)

                one("city") = item.City
                one("place") = item.Place
                one("check_in") = item.CheckIn
                one("check_out") = item.CheckOut
                one("hotels") = item.HotelsCount
                one("sent") = item.Sent

                letters.Add(one)
            Next

            Dim chatDetail As String = ""
            Dim questions As New List(Of Object)

            For Each item As ChatItem In ChatHistory.Asked(row.Id, chatDetail)
                Dim one As New Dictionary(Of String, Object)

                one("question") = item.Question
                one("reply") = item.Reply
                one("city") = item.City
                one("hotels") = item.HotelsCount

                questions.Add(one)
            Next

            Dim tripDetail As String = ""
            Dim trips As New List(Of Object)

            For Each item As TripPlan In TripPlans.All(row.Id, tripDetail)
                Dim one As New Dictionary(Of String, Object)

                one("title") = item.Title
                one("from") = item.FromCity
                one("to") = item.ToCity
                one("check_in") = item.CheckIn
                one("check_out") = item.CheckOut

                trips.Add(one)
            Next

            answer("account") = account
            answer("trips") = trips
            answer("favorites") = saved
            answer("recently_viewed") = seen
            answer("mail_requests") = letters
            answer("assistant_requests") = questions
            answer("exported_at_utc") = DateTime.UtcNow.ToString("s", CultureInfo.InvariantCulture)

            Dim serializer As New JavaScriptSerializer()

            Return serializer.Serialize(answer)
        End Function

        ''' <summary>
        ''' Удалить учётную запись со всем, что к ней относится. Возвращает "" — удалили,
        ''' иначе текст для человека; подробность базы приезжает в detail.
        '''
        ''' Порядок важен: сначала наше и спутники, потом сама запись. Иначе последний
        ''' DELETE упрётся во внешний ключ и не сделает ничего.
        ''' </summary>
        ''' <summary>Имя EraseAll, а не Erase: Erase — оператор VB (очистка массива), и
        ''' ключевое слово нельзя взять именем метода (BC30183). На этом уже падала
        ''' сборка.</summary>
        Public Shared Function EraseAll(row As AccountRow, ByRef detail As String) As String
            detail = ""

            If row Is Nothing OrElse row.Id.Length = 0 Then
                Return "Войдите заново."
            End If

            Dim connect As String = ConnectionText()

            If connect.Length = 0 Then
                detail = "строка подключения " & HotelsDb.ConnectionStringName & " не найдена"
                Return "Удалить сейчас не получилось. Попробуйте позже."
            End If

            Try
                Using connection As New SqlConnection(connect)
                    connection.Open()

                    ' 1. Избранное — наша таблица, удаляется целиком.
                    Run(connection, "DELETE FROM " & HotelsDb.FavoritesTable & " WHERE account_id = @id", row.Id)

                    ' 2. Уходы к партнёру — обезличиваются, см. пояснение у класса.
                    If RecentViews.AccountColumnExists() Then
                        Run(connection, "UPDATE " & HotelsDb.PartnerClicksTable &
                                        " SET account_id = NULL WHERE account_id = @id", row.Id)
                    End If

                    ' 3. Сохранённые поиски — наша таблица, удаляется целиком.
                    If SavedSearches.TableReady() Then
                        Run(connection, "DELETE FROM " & HotelsDb.SavedSearchesTable & " WHERE account_id = @id", row.Id)
                    End If

                    ' 4. Планы поездок — наша таблица, удаляется целиком.
                    If TripPlans.TableReady() Then
                        Run(connection, "DELETE FROM " & HotelsDb.TripPlansTable & " WHERE account_id = @id", row.Id)
                    End If

                    ' 5. Запросы к помощнику — наша таблица, удаляется целиком.
                    If ChatHistory.TableReady() Then
                        Run(connection, "DELETE FROM " & HotelsDb.ChatRequestsTable & " WHERE account_id = @id", row.Id)
                    End If

                    ' 6. Заявки на письмо — обезличиваются, как и уходы: это отчёт
                    ' владельца об отправках, а не данные человека, пока в нём нет ключа
                    ' его записи.
                    If MailHistory.AccountColumnExists() Then
                        Run(connection, "UPDATE " & HotelsDb.MailRequestsTable &
                                        " SET account_id = NULL WHERE account_id = @id", row.Id)
                    End If

                    ' 7. Спутники Identity — те, что реально ссылаются на таблицу записей.
                    For Each reference As String In Referencing(connection)
                        Run(connection, "DELETE FROM " & reference, row.Id)
                    Next

                    ' 8. Сама запись.
                    Dim removed As Integer = Run(connection,
                        "DELETE FROM " & HotelsDb.AspNetUsersTable & " WHERE [Id] = @id", row.Id)

                    If removed = 0 Then
                        detail = "запись не найдена по ключу"
                        Return "Удалить сейчас не получилось. Попробуйте позже."
                    End If
                End Using
            Catch ex As Exception
                detail = ex.Message
                Return "Удалить сейчас не получилось. Попробуйте позже."
            End Try

            Return ""
        End Function

        ''' <summary>Одна команда с ключом записи. Возвращает число затронутых строк.</summary>
        Private Shared Function Run(connection As SqlConnection, sql As String, accountId As String) As Integer
            Using command As New SqlCommand(sql, connection)
                command.Parameters.Add("@id", SqlDbType.NVarChar, 450).Value = accountId

                Return command.ExecuteNonQuery()
            End Using
        End Function

        ''' <summary>
        ''' Кто ссылается на таблицу учётных записей: готовые куски "таблица WHERE колонка
        ''' = @id". Имена берутся у базы, а не из нашей головы и тем более не от
        ''' посетителя; скобки в них на всякий случай удваиваются.
        '''
        ''' Связи из нескольких колонок пропускаются: такой в стандартной схеме Identity
        ''' нет, а удалять по части составного ключа — значит удалять не то.
        ''' </summary>
        Private Shared Function Referencing(connection As SqlConnection) As List(Of String)
            Dim parts As New List(Of String)

            Using command As New SqlCommand(
                "SELECT OBJECT_NAME(fk.parent_object_id, DB_ID(@db)) AS table_name, " &
                "COL_NAME(fkc.parent_object_id, fkc.parent_column_id, DB_ID(@db)) AS column_name " &
                "FROM [" & HotelsDb.StreetDatabaseName & "].sys.foreign_keys fk " &
                "JOIN [" & HotelsDb.StreetDatabaseName & "].sys.foreign_key_columns fkc " &
                "ON fkc.constraint_object_id = fk.object_id " &
                "WHERE fk.referenced_object_id = OBJECT_ID(@table) " &
                "AND (SELECT COUNT(*) FROM [" & HotelsDb.StreetDatabaseName &
                "].sys.foreign_key_columns c WHERE c.constraint_object_id = fk.object_id) = 1",
                connection)

                command.Parameters.Add("@db", SqlDbType.NVarChar, 128).Value = HotelsDb.StreetDatabaseName
                command.Parameters.Add("@table", SqlDbType.NVarChar, 400).Value = HotelsDb.AspNetUsersTable

                Using reader As SqlDataReader = command.ExecuteReader()
                    While reader.Read()
                        Dim tableName As String = Safe(reader.GetValue(0))
                        Dim columnName As String = Safe(reader.GetValue(1))

                        If tableName.Length > 0 AndAlso columnName.Length > 0 Then
                            parts.Add("[" & HotelsDb.StreetDatabaseName & "].[dbo].[" & tableName & "] " &
                                      "WHERE [" & columnName & "] = @id")
                        End If
                    End While
                End Using
            End Using

            Return parts
        End Function

        Private Shared Function Safe(value As Object) As String
            If value Is Nothing OrElse TypeOf value Is DBNull Then
                Return ""
            End If

            Return Convert.ToString(value, CultureInfo.InvariantCulture).Replace("]", "]]")
        End Function
    End Class

End Namespace
