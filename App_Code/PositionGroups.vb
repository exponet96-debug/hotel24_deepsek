Imports System
Imports System.Collections.Generic
Imports System.Configuration
Imports System.Data
Imports System.Data.SqlClient
Imports System.Linq

Namespace HotelsApp

    ''' <summary>
    ''' Группы поисковых запросов для проверки позиций (раздел /stat?view=position).
    '''
    ''' Зачем. Проверять позиции приходится списками: город, район, сеть отелей — у каждого
    ''' свой набор запросов. До этого списки каждый раз вставляли заново в поле формы, а
    ''' история проверок хранила только текст запроса, без принадлежности к группе, и
    ''' «проверить позиции по гостиницам Москвы» было ручной работой. Здесь группы лежат в
    ''' тех же таблицах, что и история (база z217499), и по ним можно запустить проверку
    ''' одной кнопкой.
    '''
    ''' Хранение без лишних сущностей: у группы есть имя, у запроса — только его текст,
    ''' повторы в одной группе не хранятся (первичный ключ group_id + query).
    '''
    ''' Ошибка записи не должна ломать саму страницу проверки — поэтому все исключения
    ''' ловятся в вызывающем коде и показываются отдельной плашкой.
    ''' </summary>
    Public Class PositionGroups

        ''' <summary>База, в которой живут группы, — та же, что у истории позиций.</summary>
        Public Const DatabaseName As String = "z217499"

        ''' <summary>Таблица групп.</summary>
        Public Const GroupsTable As String = "dbo.YandexPositionGroup"

        ''' <summary>Таблица запросов группы.</summary>
        Public Const QueriesTable As String = "dbo.YandexPositionGroupQuery"

        ''' <summary>Предел длины запроса — как у истории проверок (NVARCHAR(400)).</summary>
        Public Const MaxQueryLength As Integer = 400

        ''' <summary>Сколько запросов разрешаем в одной группе.</summary>
        Public Const MaxQueriesPerGroup As Integer = 200

        ''' <summary>
        ''' Строка подключения сайта с подменённой базой: сервер и учётные данные из
        ''' web.config, меняется только Initial Catalog.
        ''' </summary>
        Public Shared Function ConnectionString() As String
            Dim settings As ConnectionStringSettings = ConfigurationManager.ConnectionStrings(HotelsDb.ConnectionStringName)

            If settings Is Nothing OrElse String.IsNullOrEmpty(settings.ConnectionString) Then
                Throw New Exception("В web.config не найдена строка подключения с именем " & HotelsDb.ConnectionStringName & ".")
            End If

            Dim builder As New SqlConnectionStringBuilder(settings.ConnectionString)

            If Not String.Equals(builder.InitialCatalog, DatabaseName, StringComparison.OrdinalIgnoreCase) Then
                builder.InitialCatalog = DatabaseName
            End If

            Return builder.ConnectionString
        End Function

        ''' <summary>Описание группы для списка на странице.</summary>
        Public Class GroupInfo
            Public Property Id As Integer
            Public Property Name As String = ""
            Public Property QueryCount As Integer
            Public Property CreatedAtUtc As DateTime
        End Class

        ''' <summary>
        ''' Создаёт таблицы групп, если их ещё нет. Повторный вызов безопасен.
        ''' </summary>
        Public Shared Sub EnsureSchema()
            Using connection As New SqlConnection(ConnectionString())
                connection.Open()
                EnsureSchema(connection)
            End Using
        End Sub

        Private Shared Sub EnsureSchema(connection As SqlConnection)
            Execute(connection, _
                "IF OBJECT_ID(N'" & GroupsTable & "', N'U') IS NULL " & _
                "CREATE TABLE " & GroupsTable & " (" & _
                " id INT IDENTITY(1,1) NOT NULL PRIMARY KEY, " & _
                " name NVARCHAR(200) NOT NULL, " & _
                " created_utc DATETIME2 NOT NULL CONSTRAINT DF_YandexPositionGroup_created DEFAULT SYSUTCDATETIME(), " & _
                " CONSTRAINT UQ_YandexPositionGroup_name UNIQUE (name))")

            Execute(connection, _
                "IF OBJECT_ID(N'" & QueriesTable & "', N'U') IS NULL " & _
                "CREATE TABLE " & QueriesTable & " (" & _
                " group_id INT NOT NULL, " & _
                " query NVARCHAR(400) NOT NULL, " & _
                " added_utc DATETIME2 NOT NULL CONSTRAINT DF_YandexPositionGroupQuery_added DEFAULT SYSUTCDATETIME(), " & _
                " CONSTRAINT PK_YandexPositionGroupQuery PRIMARY KEY (group_id, query), " & _
                " CONSTRAINT FK_YandexPositionGroupQuery_group FOREIGN KEY (group_id) REFERENCES " & GroupsTable & " (id) ON DELETE CASCADE)")
        End Sub

        ''' <summary>Список групп в порядке создания, с числом запросов.</summary>
        Public Shared Function ListGroups() As List(Of GroupInfo)
            Dim result As New List(Of GroupInfo)()

            Using connection As New SqlConnection(ConnectionString())
                connection.Open()
                EnsureSchema(connection)

                Using command As New SqlCommand( _
                    "SELECT g.id, g.name, g.created_utc, " & _
                    "       (SELECT COUNT(*) FROM " & QueriesTable & " q WHERE q.group_id = g.id) AS query_count " & _
                    "FROM " & GroupsTable & " g ORDER BY g.name", connection)
                    Using reader As SqlDataReader = command.ExecuteReader()
                        While reader.Read()
                            Dim item As New GroupInfo()
                            item.Id = Convert.ToInt32(reader.GetValue(0))
                            item.Name = Convert.ToString(reader.GetValue(1))
                            item.CreatedAtUtc = Convert.ToDateTime(reader.GetValue(2))
                            item.QueryCount = Convert.ToInt32(reader.GetValue(3))
                            result.Add(item)
                        End While
                    End Using
                End Using
            End Using

            Return result
        End Function

        ''' <summary>Запросы группы в порядке добавления к базе (по тексту).</summary>
        Public Shared Function Queries(groupId As Integer) As List(Of String)
            Dim result As New List(Of String)()

            If groupId <= 0 Then
                Return result
            End If

            Using connection As New SqlConnection(ConnectionString())
                connection.Open()
                EnsureSchema(connection)

                Using command As New SqlCommand("SELECT query FROM " & QueriesTable & " WHERE group_id = @groupId ORDER BY query", connection)
                    command.Parameters.Add("@groupId", SqlDbType.Int).Value = groupId

                    Using reader As SqlDataReader = command.ExecuteReader()
                        While reader.Read()
                            Dim value As String = Convert.ToString(reader.GetValue(0)).Trim()

                            If value.Length > 0 Then
                                result.Add(value)
                            End If
                        End While
                    End Using
                End Using
            End Using

            Return result
        End Function

        ''' <summary>
        ''' Создаёт группу и кладёт в неё запросы. Возвращает номер новой группы.
        ''' Имя должно быть непустым и не занятым: повторное имя — ошибка, а не вторая группа.
        ''' Пустой список запросов допустим: группу можно завести заранее.
        ''' </summary>
        Public Shared Function CreateGroup(name As String, queries As IEnumerable(Of String)) As Integer
            Dim cleanName As String = (If(name, "")).Trim()

            If cleanName.Length = 0 Then
                Throw New Exception("Название группы не может быть пустым.")
            End If

            If cleanName.Length > 200 Then
                cleanName = cleanName.Substring(0, 200)
            End If

            Dim cleanQueries As List(Of String) = NormalizeQueries(queries)

            If cleanQueries.Count > MaxQueriesPerGroup then
                Throw New Exception("В группе слишком много запросов: максимум " & MaxQueriesPerGroup & ".")
            End If

            Using connection As New SqlConnection(ConnectionString())
                connection.Open()
                EnsureSchema(connection)

                Using transaction As SqlTransaction = connection.BeginTransaction()
                    Dim groupId As Integer

                    Using command As New SqlCommand("INSERT INTO " & GroupsTable & " (name) VALUES (@name); SELECT CAST(SCOPE_IDENTITY() AS INT);", connection, transaction)
                        command.Parameters.Add("@name", SqlDbType.NVarChar, 200).Value = cleanName
                        groupId = Convert.ToInt32(command.ExecuteScalar())
                    End Using

                    InsertQueries(connection, transaction, groupId, cleanQueries)
                    transaction.Commit()

                    Return groupId
                End Using
            End Using
        End Function

        ''' <summary>Добавляет запросы в существующую группу (повторы пропускаются).</summary>
        Public Shared Sub AddQueries(groupId As Integer, queries As IEnumerable(Of String))
            If groupId <= 0 Then
                Throw New Exception("Группа не выбрана.")
            End If

            Dim cleanQueries As List(Of String) = NormalizeQueries(queries)

            If cleanQueries.Count = 0 Then
                Return
            End If

            Using connection As New SqlConnection(ConnectionString())
                connection.Open()
                EnsureSchema(connection)

                Dim existing As Integer

                Using command As New SqlCommand("SELECT COUNT(*) FROM " & QueriesTable & " WHERE group_id = @groupId", connection)
                    command.Parameters.Add("@groupId", SqlDbType.Int).Value = groupId
                    existing = Convert.ToInt32(command.ExecuteScalar())
                End Using

                If existing + cleanQueries.Count > MaxQueriesPerGroup Then
                    Throw New Exception("В группе слишком много запросов: максимум " & MaxQueriesPerGroup & ".")
                End If

                Using transaction As SqlTransaction = connection.BeginTransaction()
                    InsertQueries(connection, transaction, groupId, cleanQueries)
                    transaction.Commit()
                End Using
            End Using
        End Sub

        ''' <summary>Удаляет группу вместе с её запросами (каскад по ключу).</summary>
        Public Shared Sub DeleteGroup(groupId As Integer)
            If groupId <= 0 Then
                Return
            End If

            Using connection As New SqlConnection(ConnectionString())
                connection.Open()
                EnsureSchema(connection)

                Using command As New SqlCommand("DELETE FROM " & QueriesTable & " WHERE group_id = @groupId; DELETE FROM " & GroupsTable & " WHERE id = @groupId;", connection)
                    command.Parameters.Add("@groupId", SqlDbType.Int).Value = groupId
                    command.ExecuteNonQuery()
                End Using
            End Using
        End Sub

        ''' <summary>Имя группы по номеру. "" — такой группы нет.</summary>
        Public Shared Function GroupName(groupId As Integer) As String
            If groupId <= 0 Then
                Return ""
            End If

            Using connection As New SqlConnection(ConnectionString())
                connection.Open()
                EnsureSchema(connection)

                Using command As New SqlCommand("SELECT name FROM " & GroupsTable & " WHERE id = @groupId", connection)
                    command.Parameters.Add("@groupId", SqlDbType.Int).Value = groupId
                    Dim value As Object = command.ExecuteScalar()

                    If value Is Nothing OrElse value Is DBNull.Value Then
                        Return ""
                    End If

                    Return Convert.ToString(value)
                End Using
            End Using
        End Function

        Private Shared Sub InsertQueries(connection As SqlConnection, transaction As SqlTransaction,
                                         groupId As Integer, queries As List(Of String))
            For Each queryText As String In queries
                Using command As New SqlCommand( _
                    "IF NOT EXISTS (SELECT 1 FROM " & QueriesTable & " WHERE group_id = @groupId AND query = @query) " & _
                    "INSERT INTO " & QueriesTable & " (group_id, query) VALUES (@groupId, @query)", connection, transaction)
                    command.Parameters.Add("@groupId", SqlDbType.Int).Value = groupId
                    command.Parameters.Add("@query", SqlDbType.NVarChar, 400).Value = queryText
                    command.ExecuteNonQuery()
                End Using
            Next
        End Sub

        ''' <summary>
        ''' Разбор многострочного текста в список запросов: обрезка пробелов, без пустых
        ''' строк, без повторов (без учёта регистра), длинные отбрасываются.
        ''' </summary>
        Public Shared Function NormalizeQueries(text As String) As List(Of String)
            Dim result As New List(Of String)()

            If String.IsNullOrEmpty(text) Then
                Return result
            End If

            Return NormalizeQueries(CType(text.Split(New String() {vbCrLf, vbLf, vbCr}, StringSplitOptions.None), IEnumerable(Of String)))
        End Function

        ''' <summary>
        ''' То же для готового списка строк: обрезка, без пустых и длинных, без повторов
        ''' (без учёта регистра).
        ''' </summary>
        Public Shared Function NormalizeQueries(queries As IEnumerable(Of String)) As List(Of String)
            Dim result As New List(Of String)()

            If queries Is Nothing Then
                Return result
            End If

            Dim seen As New HashSet(Of String)(StringComparer.OrdinalIgnoreCase)

            For Each raw As String In queries
                Dim line As String = (If(raw, "")).Trim()

                If line.Length = 0 OrElse line.Length > MaxQueryLength Then
                    Continue For
                End If

                If seen.Add(line) Then
                    result.Add(line)
                End If
            Next

            Return result
        End Function

        Private Shared Sub Execute(connection As SqlConnection, sql As String)
            Using command As New SqlCommand(sql, connection)
                command.CommandTimeout = 60
                command.ExecuteNonQuery()
            End Using
        End Sub

    End Class

End Namespace
