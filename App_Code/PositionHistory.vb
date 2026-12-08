Imports System
Imports System.Collections.Generic
Imports System.Configuration
Imports System.Data
Imports System.Data.SqlClient
Imports System.Globalization
Imports System.Linq

Namespace HotelsApp

    ''' <summary>
    ''' История проверок позиций: таблица dbo.YandexPositionHistory в базе z217499.
    '''
    ''' Зачем отдельная база. История — это данные для графиков, а не для работы сайта: их
    ''' можно держать рядом с сайтом, но не в его основной базе, чтобы рост истории не
    ''' раздувал бэкапы и не мешал основной таблице.
    '''
    ''' Подключение берётся из строки сайта (HotelsDb.ConnectionStringName) и отличается
    ''' только именем базы: сервер и учётные данные те же, поэтому новый ключ в web.config
    ''' не нужен. Если сервер или логин поменяются — поменяется и это подключение.
    '''
    ''' Таблица создаётся сама при первой записи (CREATE TABLE под IF OBJECT_ID). Если у
    ''' логина сайта нет прав на создание таблиц в z217499, запись не пройдёт — страница
    ''' покажет это отдельной плашкой, а сами позиции останутся на экране. Тогда таблицу
    ''' достаточно создать один раз скриптом usp_GetYandexPosition.sql-рядом лежащим
    ''' position_history.sql.
    ''' </summary>
    Public Class PositionHistory

        ''' <summary>База, в которой живёт история.</summary>
        Public Const DatabaseName As String = "z217499"

        ''' <summary>Имя таблицы истории.</summary>
        Public Const TableName As String = "dbo.YandexPositionHistory"

        ''' <summary>
        ''' Строка подключения сайта с подменённой базой. Сервер и учётные данные берутся
        ''' из web.config, меняется только Initial Catalog.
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

        ''' <summary>Имя базы из строки подключения сайта — для диагностики, не секрет.</summary>
        Public Shared Function SiteDatabaseName() As String
            Dim settings As ConnectionStringSettings = ConfigurationManager.ConnectionStrings(HotelsDb.ConnectionStringName)

            If settings Is Nothing OrElse String.IsNullOrEmpty(settings.ConnectionString) Then
                Return ""
            End If

            Dim builder As New SqlConnectionStringBuilder(settings.ConnectionString)
            Return builder.InitialCatalog
        End Function

        ''' <summary>Создаёт таблицу истории, если её ещё нет. Повторный вызов безопасен.</summary>
        Public Shared Sub EnsureSchema()
            Using connection As New SqlConnection(ConnectionString())
                connection.Open()
                EnsureSchema(connection)
            End Using
        End Sub

        ''' <summary>
        ''' Пишет результаты одной проверки (одного нажатия кнопки) в историю. Возвращает
        ''' число записанных строк. Все строки одной проверки связаны BatchId.
        ''' </summary>
        Public Shared Function Save(batchId As Guid, targetUrl As String, regionId As Integer, maxPages As Integer,
                                    rows As IEnumerable(Of YandexSearchApi.PositionResult)) As Integer
            If rows Is Nothing Then
                Return 0
            End If

            Dim list As List(Of YandexSearchApi.PositionResult) = rows.ToList()

            If list.Count = 0 Then
                Return 0
            End If

            Using connection As New SqlConnection(ConnectionString())
                connection.Open()
                EnsureSchema(connection)

                Using transaction As SqlTransaction = connection.BeginTransaction()
                    Dim saved As Integer = 0

                    Using command As New SqlCommand(InsertSql, connection, transaction)
                        command.CommandTimeout = 60

                        command.Parameters.Add("@BatchId", SqlDbType.UniqueIdentifier)
                        command.Parameters.Add("@QueryText", SqlDbType.NVarChar, 400)
                        command.Parameters.Add("@TargetUrl", SqlDbType.NVarChar, 500)
                        command.Parameters.Add("@RegionId", SqlDbType.Int)
                        command.Parameters.Add("@MaxPages", SqlDbType.Int)
                        command.Parameters.Add("@Position", SqlDbType.Int)
                        command.Parameters.Add("@FoundUrl", SqlDbType.NVarChar, 2000)
                        command.Parameters.Add("@PagesChecked", SqlDbType.Int)
                        command.Parameters.Add("@DocsChecked", SqlDbType.Int)
                        command.Parameters.Add("@ElapsedMs", SqlDbType.Int)
                        command.Parameters.Add("@ErrorText", SqlDbType.NVarChar, 1000)

                        For Each one As YandexSearchApi.PositionResult In list
                            command.Parameters("@BatchId").Value = batchId
                            command.Parameters("@QueryText").Value = DbText(one.Query, 400)
                            command.Parameters("@TargetUrl").Value = DbText(targetUrl, 500)
                            command.Parameters("@RegionId").Value = regionId
                            command.Parameters("@MaxPages").Value = maxPages
                            command.Parameters("@PagesChecked").Value = one.PagesChecked
                            command.Parameters("@DocsChecked").Value = one.DocsChecked

                            If one.ErrorText <> "" Then
                                ' Ошибка — это не «позиция 0»: в графике такая точка должна
                                ' отсутствовать, а не выглядеть провалом.
                                command.Parameters("@Position").Value = DBNull.Value
                                command.Parameters("@FoundUrl").Value = DBNull.Value
                                command.Parameters("@ElapsedMs").Value = DBNull.Value
                                command.Parameters("@ErrorText").Value = DbText(one.ErrorText, 1000)
                            Else
                                command.Parameters("@Position").Value = one.Position
                                command.Parameters("@FoundUrl").Value = DbText(one.FoundUrl, 2000)
                                command.Parameters("@ElapsedMs").Value = one.ElapsedMs
                                command.Parameters("@ErrorText").Value = DBNull.Value
                            End If

                            saved += command.ExecuteNonQuery()
                        Next
                    End Using

                    transaction.Commit()
                    Return saved
                End Using
            End Using
        End Function

        Private Shared Sub EnsureSchema(connection As SqlConnection)
            Using command As New SqlCommand(SchemaSql, connection)
                command.CommandTimeout = 60
                command.ExecuteNonQuery()
            End Using
        End Sub

        ''' <summary>Строка для параметра: "" превращается в NULL, длинное — обрезается.</summary>
        Private Shared Function DbText(value As String, max As Integer) As Object
            If String.IsNullOrEmpty(value) Then
                Return DBNull.Value
            End If

            If value.Length <= max Then
                Return value
            End If

            Return value.Substring(0, max)
        End Function

        Private Shared ReadOnly InsertSql As String = String.Join(vbCrLf, New String() {
            "INSERT INTO dbo.YandexPositionHistory",
            "    (BatchId, QueryText, TargetUrl, RegionId, MaxPages, Position, FoundUrl,",
            "     PagesChecked, DocsChecked, ElapsedMs, ErrorText)",
            "VALUES",
            "    (@BatchId, @QueryText, @TargetUrl, @RegionId, @MaxPages, @Position, @FoundUrl,",
            "     @PagesChecked, @DocsChecked, @ElapsedMs, @ErrorText);"})

        ''' <summary>
        ''' Схема истории. CheckedAtUtc — время проверки по UTC; московское время считается
        ''' при чтении (MSK = UTC+3), чтобы не хранить одно и то же дважды.
        ''' </summary>
        Private Shared ReadOnly SchemaSql As String = String.Join(vbCrLf, New String() {
            "IF OBJECT_ID(N'dbo.YandexPositionHistory', N'U') IS NULL",
            "BEGIN",
            "    CREATE TABLE dbo.YandexPositionHistory",
            "    (",
            "        Id           BIGINT IDENTITY(1,1) NOT NULL CONSTRAINT PK_YandexPositionHistory PRIMARY KEY,",
            "        BatchId      UNIQUEIDENTIFIER NOT NULL,",
            "        CheckedAtUtc DATETIME2(0) NOT NULL CONSTRAINT DF_YandexPositionHistory_CheckedAtUtc DEFAULT (SYSUTCDATETIME()),",
            "        QueryText    NVARCHAR(400) NOT NULL,",
            "        TargetUrl    NVARCHAR(500) NOT NULL,",
            "        RegionId     INT NOT NULL,",
            "        MaxPages     INT NOT NULL,",
            "        Position     INT NULL,",
            "        FoundUrl     NVARCHAR(2000) NULL,",
            "        PagesChecked INT NOT NULL,",
            "        DocsChecked  INT NOT NULL,",
            "        ElapsedMs    INT NULL,",
            "        ErrorText    NVARCHAR(1000) NULL",
            "    );",
            "",
            "    CREATE INDEX IX_YandexPositionHistory_Query_Date",
            "        ON dbo.YandexPositionHistory (QueryText, CheckedAtUtc DESC);",
            "",
            "    CREATE INDEX IX_YandexPositionHistory_Batch",
            "        ON dbo.YandexPositionHistory (BatchId);",
            "END"})
    End Class
End Namespace
