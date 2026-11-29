<#
.SYNOPSIS
    Открывает сетевой доступ (SMB) к папке с картинками сайта.

.DESCRIPTION
    Нужен, чтобы складывать картинки на сервер со своего компьютера обычным
    проводником, не заходя на сервер по RDP.

    Доступ настраивается на двух уровнях, и работает пересечение прав:
      * права самой сетевой папки (SMB) — кому видно по сети;
      * права NTFS на диске — что этот человек может делать с файлами.
    Скрипт выдаёт и те, и другие, иначе папка откроется, но файлы не запишутся.

    Права сайта при этом не трогаются: IIS читает файлы с диска, ему сетевая папка
    ни при чём.

    БЕЗ -Apply ничего не меняет: показывает, что есть сейчас, и что будет сделано.

.PARAMETER Account
    Кому открываем: учётная запись или группа. Несколько — через запятую.
    Например: "DOMAIN\ivanov", ".\Администратор", "SERVER\uploader".

.PARAMETER ReadOnly
    Только чтение. По умолчанию выдаётся запись — картинки ведь кладут, а не смотрят.

.EXAMPLE
    # Посмотреть, ничего не меняя
    .\share_images_folder.ps1 -Account "SERVER\uploader"

.EXAMPLE
    # Открыть доступ на запись
    .\share_images_folder.ps1 -Account "SERVER\uploader" -Apply

.NOTES
    БЕЗОПАСНОСТЬ. Сетевая папка — это порт 445, и наружу его открывать нельзя:
    SMB регулярно оказывается воротами для шифровальщиков. Доступ должен быть
    только из локальной сети или через VPN, а в фаерволе сервера порт 445 для
    интернета должен оставаться закрытым. Скрипт фаервол не трогает — он только
    создаёт папку общего доступа.

    По той же причине скрипт отказывается выдавать доступ группе "Все"/"Everyone":
    это открытая дверь для любого, кто дотянулся до сервера по сети.
#>
param(
    [string]   $Path = "C:\inetpub\wwwroot\hotel24_github\Images",
    [string]   $ShareName = "Images",
    [string[]] $Account,
    [switch]   $ReadOnly,
    [switch]   $Apply
)

$ErrorActionPreference = "Stop"

Write-Host "Папка : $Path"
Write-Host "Имя в сети: \\$env:COMPUTERNAME\$ShareName"

if (-not (Test-Path -LiteralPath $Path)) {
    throw "Папки нет: $Path. Проверьте путь — у сайта он может быть другой: Get-Website | Select name, physicalPath"
}

if (-not $Account -or $Account.Count -eq 0) {
    throw "Не указано, кому открывать доступ. Пример: -Account ""$env:COMPUTERNAME\uploader"""
}

foreach ($item in $Account) {
    if ($item -match '^(Everyone|Все|BUILTIN\\Users|Пользователи)$') {
        throw "Доступ для '$item' скрипт не выдаёт: это открытая дверь для любого, кто дотянулся до сервера по сети. Укажите конкретную учётную запись."
    }
}

# ---------------------------------------------------------------------------
# Что есть сейчас
# ---------------------------------------------------------------------------
$existing = Get-SmbShare -Name $ShareName -ErrorAction SilentlyContinue
if ($existing) {
    Write-Host "`nТакая сетевая папка уже есть:"
    Write-Host ("  путь: {0}" -f $existing.Path)
    Get-SmbShareAccess -Name $ShareName | ForEach-Object {
        Write-Host ("  {0,-40} {1,-10} {2}" -f $_.AccountName, $_.AccessRight, $_.AccessControlType)
    }
} else {
    Write-Host "`nСетевой папки с таким именем сейчас нет."
}

$rightsSmb  = if ($ReadOnly) { "Read" }          else { "Change" }
$rightsNtfs = if ($ReadOnly) { "ReadAndExecute" } else { "Modify" }

Write-Host "`nБудет выдано:"
foreach ($item in $Account) {
    Write-Host ("  {0,-40} по сети: {1,-8} на диске: {2}" -f $item, $rightsSmb, $rightsNtfs)
}

if (-not $Apply) {
    Write-Host "`nНичего не изменено. Чтобы применить, добавьте -Apply." -ForegroundColor Yellow
    return
}

# ---------------------------------------------------------------------------
# Применяем
# ---------------------------------------------------------------------------
Write-Host "`nПрименяю..."

if (-not $existing) {
    if ($ReadOnly) {
        New-SmbShare -Name $ShareName -Path $Path -ReadAccess $Account -Description "Картинки сайта hotel24" | Out-Null
    } else {
        New-SmbShare -Name $ShareName -Path $Path -ChangeAccess $Account -Description "Картинки сайта hotel24" | Out-Null
    }
    Write-Host "  сетевая папка создана"
} else {
    if ($existing.Path -ne $Path) {
        throw "Сетевая папка '$ShareName' уже указывает на другой каталог: $($existing.Path). Выберите другое имя через -ShareName."
    }
    foreach ($item in $Account) {
        Grant-SmbShareAccess -Name $ShareName -AccountName $item -AccessRight $rightsSmb -Force | Out-Null
        Write-Host ("  доступ по сети выдан: {0}" -f $item)
    }
}

# Права на диске: без них папка откроется, но записать в неё не выйдет.
$acl = Get-Acl -LiteralPath $Path
foreach ($item in $Account) {
    $rule = New-Object System.Security.AccessControl.FileSystemAccessRule(
        $item, $rightsNtfs, "ContainerInherit, ObjectInherit", "None", "Allow")
    $acl.AddAccessRule($rule)
    Write-Host ("  права на диске выданы: {0}" -f $item)
}
Set-Acl -LiteralPath $Path -AclObject $acl

Write-Host "`nГотово. Открывать так:"
Write-Host "  \\$env:COMPUTERNAME\$ShareName"
Write-Host "  или по адресу сервера: \\188.124.37.55\$ShareName"
Write-Host "`nПроверьте, что порт 445 закрыт со стороны интернета — сетевые папки наружу не открывают."
