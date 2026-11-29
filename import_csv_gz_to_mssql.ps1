<#
.SYNOPSIS
    Распаковывает .csv.gz и заливает его в таблицу MS SQL.

.DESCRIPTION
    Структуру файла знать заранее не нужно: скрипт читает строку заголовка, создаёт по
    ней таблицу (все колонки nvarchar) и переносит данные через SqlBulkCopy.

    Почему SqlBulkCopy, а не BULK INSERT в T-SQL:
      * BULK INSERT читает файл учётной записью службы SQL Server, а не вашей — файл
        на рабочем столе администратора ей обычно недоступен;
      * разбор кавычек (FORMAT = 'CSV') появился только в SQL Server 2017;
      * здесь же разбор делает .NET, а по сети идут уже готовые строки.

    Все колонки создаются как nvarchar: это промежуточная таблица, в которую данные
    попадают без потерь и искажений. Приводить типы лучше следующим шагом, уже
    запросом в базе, когда видно, что в колонках реально лежит.

.PARAMETER GzPath
    Путь к .csv.gz.

.PARAMETER Database
    База, куда грузим.

.PARAMETER Table
    Имя таблицы. По умолчанию берётся из имени файла.

.PARAMETER Recreate
    Удалить таблицу, если она уже есть, и создать заново.

.PARAMETER Truncate
    Очистить существующую таблицу перед заливкой (структуру оставить).

.EXAMPLE
    # Выгрузка Яндекс.Вебмастера "Все страницы сайта": адрес, HTTP-код, статус в поиске,
    # дата обхода, адрес перенаправления, rel=canonical, заголовок, описание.
    .\import_csv_gz_to_mssql.ps1 -GzPath .\www.hotel24.ru_d4614eee.csv.gz `
        -Database bigdata -Table webmaster_pages -Recreate

    # Если после заливки вся строка оказалась в одной колонке — в файле другой
    # разделитель. У выгрузок Вебмастера встречается точка с запятой:
    #   -Delimiter ";"

.EXAMPLE
    .\import_csv_gz_to_mssql.ps1 -GzPath .\data.csv.gz -Server "SRV\SQLEXPRESS" `
        -Database bigdata -Table gsc_queries -Recreate -Delimiter ";"
#>
param(
    [Parameter(Mandatory = $true)][string] $GzPath,
    [string] $Server = "localhost",
    [Parameter(Mandatory = $true)][string] $Database,
    [string] $Schema = "dbo",
    [string] $Table,
    [string] $Delimiter = ",",
    [int]    $BatchSize = 10000,
    [int]    $ColumnLength = 4000,
    [switch] $Recreate,
    [switch] $Truncate,
    [string] $UserId,
    [string] $Password,
    [switch] $KeepCsv
)

$ErrorActionPreference = "Stop"
Add-Type -AssemblyName Microsoft.VisualBasic

# ---------------------------------------------------------------------------
# Подготовка путей и имени таблицы
# ---------------------------------------------------------------------------
$gz = (Resolve-Path -LiteralPath $GzPath).Path
$csv = [System.IO.Path]::ChangeExtension($gz, $null).TrimEnd('.')
if (-not $csv.EndsWith(".csv", [System.StringComparison]::OrdinalIgnoreCase)) { $csv += ".csv" }

if (-not $Table) {
    # Из "www.hotel24.ru_d4614eee.csv.gz" получится "www_hotel24_ru_d4614eee" — имя
    # таблицы не должно содержать точек и дефисов, иначе его придётся всюду брать в скобки.
    $base = [System.IO.Path]::GetFileName($gz) -replace '\.csv\.gz$', '' -replace '\.gz$', ''
    $Table = ($base -replace '[^\w]', '_')
    if ($Table -match '^\d') { $Table = "t_$Table" }
}

Write-Host "Файл    : $gz"
Write-Host "Таблица : [$Schema].[$Table] в базе [$Database] на $Server"

# ---------------------------------------------------------------------------
# 1. Распаковка
# ---------------------------------------------------------------------------
Write-Host "`n[1/4] Распаковываю..."
$inStream = [System.IO.File]::OpenRead($gz)
try {
    $gzStream = New-Object System.IO.Compression.GzipStream($inStream, [System.IO.Compression.CompressionMode]::Decompress)
    $outStream = [System.IO.File]::Create($csv)
    try {
        $gzStream.CopyTo($outStream)
    } finally {
        $outStream.Dispose()
        $gzStream.Dispose()
    }
} finally {
    $inStream.Dispose()
}
Write-Host ("      готово: {0:N1} МБ" -f ((Get-Item $csv).Length / 1MB))

# ---------------------------------------------------------------------------
# 2. Заголовок → список колонок
#
# Разбираем заголовок тем же парсером, что и данные (TextFieldParser), а не Split(','):
# в названии колонки может оказаться запятая внутри кавычек.
# ---------------------------------------------------------------------------
Write-Host "`n[2/4] Читаю заголовок..."
$parser = New-Object Microsoft.VisualBasic.FileIO.TextFieldParser($csv, [System.Text.Encoding]::UTF8)
$parser.TextFieldType = [Microsoft.VisualBasic.FileIO.FieldType]::Delimited
$parser.SetDelimiters($Delimiter)
$parser.HasFieldsEnclosedInQuotes = $true
try {
    if ($parser.EndOfData) { throw "Файл пустой." }
    $rawHeader = $parser.ReadFields()
} finally {
    $parser.Close()
}

# Имена колонок приводим к виду, пригодному для SQL, и разводим повторы.
$columns = @()
$seen = @{}
for ($i = 0; $i -lt $rawHeader.Count; $i++) {
    $name = ($rawHeader[$i] -replace '[^\w]', '_').Trim('_')
    if (-not $name) { $name = "col$($i + 1)" }
    if ($name -match '^\d') { $name = "c_$name" }
    if ($seen.ContainsKey($name)) {
        $seen[$name]++
        $name = "$($name)_$($seen[$name])"
    } else {
        $seen[$name] = 1
    }
    $columns += $name
}
Write-Host ("      колонок: {0} — {1}" -f $columns.Count, ($columns -join ", "))

# ---------------------------------------------------------------------------
# 3. Таблица
# ---------------------------------------------------------------------------
Write-Host "`n[3/4] Готовлю таблицу..."

if ($UserId) {
    $connectionString = "Server=$Server;Database=$Database;User ID=$UserId;Password=$Password;TrustServerCertificate=True"
} else {
    $connectionString = "Server=$Server;Database=$Database;Integrated Security=SSPI;TrustServerCertificate=True"
}

$connection = New-Object System.Data.SqlClient.SqlConnection($connectionString)
$connection.Open()
try {
    $full = "[$Schema].[$Table]"

    if ($Recreate) {
        $cmd = $connection.CreateCommand()
        $cmd.CommandText = "IF OBJECT_ID(N'$full', N'U') IS NOT NULL DROP TABLE $full;"
        [void]$cmd.ExecuteNonQuery()
        Write-Host "      старая таблица удалена"
    }

    $definition = ($columns | ForEach-Object { "[$_] nvarchar($ColumnLength) NULL" }) -join ",`n    "
    $cmd = $connection.CreateCommand()
    $cmd.CommandText = @"
IF OBJECT_ID(N'$full', N'U') IS NULL
CREATE TABLE $full (
    $definition
);
"@
    [void]$cmd.ExecuteNonQuery()

    if ($Truncate) {
        $cmd = $connection.CreateCommand()
        $cmd.CommandText = "TRUNCATE TABLE $full;"
        [void]$cmd.ExecuteNonQuery()
        Write-Host "      таблица очищена"
    }
} finally {
    $connection.Close()
}

# ---------------------------------------------------------------------------
# 4. Заливка порциями
#
# Порциями, а не целиком: файл может не поместиться в память, а так в ней живёт
# только текущая порция.
# ---------------------------------------------------------------------------
Write-Host "`n[4/4] Заливаю данными..."

$table = New-Object System.Data.DataTable
foreach ($name in $columns) { [void]$table.Columns.Add($name, [string]) }

$bulk = New-Object System.Data.SqlClient.SqlBulkCopy($connectionString)
$bulk.DestinationTableName = "[$Schema].[$Table]"
$bulk.BatchSize = $BatchSize
$bulk.BulkCopyTimeout = 0
for ($i = 0; $i -lt $columns.Count; $i++) {
    [void]$bulk.ColumnMappings.Add($i, $i)
}

$parser = New-Object Microsoft.VisualBasic.FileIO.TextFieldParser($csv, [System.Text.Encoding]::UTF8)
$parser.TextFieldType = [Microsoft.VisualBasic.FileIO.FieldType]::Delimited
$parser.SetDelimiters($Delimiter)
$parser.HasFieldsEnclosedInQuotes = $true

$total = 0
$skipped = 0
try {
    [void]$parser.ReadFields()   # заголовок уже разобран выше

    while (-not $parser.EndOfData) {
        try {
            $fields = $parser.ReadFields()
        } catch [Microsoft.VisualBasic.FileIO.MalformedLineException] {
            # Битая строка не должна останавливать заливку остальных. Номер строки
            # печатаем, чтобы потом можно было посмотреть глазами.
            Write-Warning "Строка $($parser.ErrorLineNumber) разобрана неверно, пропущена."
            $skipped++
            continue
        }

        $row = $table.NewRow()
        for ($i = 0; $i -lt $columns.Count; $i++) {
            if ($i -lt $fields.Count -and $fields[$i] -ne $null) {
                $row[$i] = $fields[$i]
            } else {
                $row[$i] = [DBNull]::Value
            }
        }
        $table.Rows.Add($row)

        if ($table.Rows.Count -ge $BatchSize) {
            $bulk.WriteToServer($table)
            $total += $table.Rows.Count
            $table.Clear()
            Write-Host ("      строк перенесено: {0:N0}" -f $total)
        }
    }

    if ($table.Rows.Count -gt 0) {
        $bulk.WriteToServer($table)
        $total += $table.Rows.Count
        $table.Clear()
    }
} finally {
    $parser.Close()
    $bulk.Close()
}

if (-not $KeepCsv) { Remove-Item -LiteralPath $csv -Force }

Write-Host ("`nГотово. Перенесено строк: {0:N0}{1}" -f $total, $(if ($skipped) { "; пропущено битых: $skipped" } else { "" }))
Write-Host "Проверка: SELECT TOP (20) * FROM [$Schema].[$Table];"
