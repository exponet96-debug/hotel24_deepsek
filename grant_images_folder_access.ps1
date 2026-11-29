<#
.SYNOPSIS
    Выдаёт IIS права на папку с фотографиями городов (по умолчанию Images\Cities).

.DESCRIPTION
    Папку Images\Cities создаёт само приложение во время работы — скачивает туда фото
    городов. Если права на чтение у пользователя сайта не унаследовались, IIS отвечает
    на картинки 403 (подстатус 403.2 — Read access denied), хотя файлы на диске есть.

    Скрипт делает три вещи:
      1) включает наследование прав от родительской папки — обычно этого уже хватает,
         потому что права на корень сайта настроены правильно;
      2) добавляет явное разрешение на чтение пользователям, от имени которых IIS
         обслуживает запросы: группе IIS_IUSRS и анонимному пользователю IUSR;
      3) даёт пулу приложения право на запись — оно нужно, чтобы приложение могло
         скачивать новые фотографии.

    БЕЗ параметра -Apply скрипт ничего не меняет: показывает текущие права и список
    того, что будет добавлено. Меняет права только при -Apply.

.PARAMETER Path
    Папка, которой выдаём права. По умолчанию Images\Cities в каталоге сайта.

.PARAMETER SiteRoot
    Каталог сайта. Нужен только чтобы собрать путь по умолчанию.

.PARAMETER AppPool
    Имя пула приложения, например "hotel24_github". Ему выдаётся право на запись.
    Узнать имя: в IIS Manager у сайта → Basic Settings → Application pool,
    или командой: Import-Module WebAdministration; Get-Website | Select name, applicationPool

.EXAMPLE
    # Посмотреть, что не так, ничего не меняя
    .\grant_images_folder_access.ps1 -SiteRoot C:\inetpub\wwwroot\hotel24_github

.EXAMPLE
    # Выдать права
    .\grant_images_folder_access.ps1 -SiteRoot C:\inetpub\wwwroot\hotel24_github `
        -AppPool hotel24_github -Apply

.EXAMPLE
    # Та же операция для второго каталога сайта
    .\grant_images_folder_access.ps1 `
        -Path C:\inetpub\wwwroot\gitclone\exponet96-debug\claude_aspx\Images\Cities -Apply
#>
param(
    [string] $SiteRoot = "C:\inetpub\wwwroot\hotel24_github",
    [string] $Path,
    [string] $AppPool,
    [switch] $Apply
)

$ErrorActionPreference = "Stop"

if (-not $Path) { $Path = Join-Path $SiteRoot "Images\Cities" }

Write-Host "Папка: $Path"

# ---------------------------------------------------------------------------
# 1. Папка на месте?
# ---------------------------------------------------------------------------
if (-not (Test-Path -LiteralPath $Path)) {
    Write-Warning "Папки нет. Приложение создаст её при первом скачивании фото."
    if ($Apply) {
        New-Item -ItemType Directory -Path $Path -Force | Out-Null
        Write-Host "Папка создана."
    } else {
        Write-Host "С -Apply скрипт создал бы её сам."
        return
    }
}

$fileCount = @(Get-ChildItem -LiteralPath $Path -File -ErrorAction SilentlyContinue).Count
Write-Host "Файлов внутри: $fileCount"

# ---------------------------------------------------------------------------
# 2. Что сейчас
# ---------------------------------------------------------------------------
$acl = Get-Acl -LiteralPath $Path

Write-Host "`nТекущие права:"
Write-Host ("  наследование от родителя: {0}" -f $(if ($acl.AreAccessRulesProtected) { "ОТКЛЮЧЕНО — это и есть обычная причина 403" } else { "включено" }))
$acl.Access | ForEach-Object {
    Write-Host ("  {0,-45} {1,-18} {2}" -f $_.IdentityReference, $_.FileSystemRights, $_.AccessControlType)
}

# ---------------------------------------------------------------------------
# 3. Кому и что выдаём
#
# IIS_IUSRS — группа, в которую входят учётные записи пулов приложений.
# IUSR — анонимный пользователь: именно от его имени IIS читает статические файлы,
#        если в сайте включена анонимная аутентификация с этой учёткой.
# IIS AppPool\<имя> — учётная запись конкретного пула, ей нужна запись: приложение
#        само скачивает фотографии в эту папку.
# ---------------------------------------------------------------------------
$wanted = @(
    @{ Account = "IIS_IUSRS"; Rights = "ReadAndExecute"; Why = "чтение файлов сайтом" },
    @{ Account = "IUSR";      Rights = "ReadAndExecute"; Why = "чтение анонимным пользователем" }
)

if ($AppPool) {
    $wanted += @{ Account = "IIS AppPool\$AppPool"; Rights = "Modify"; Why = "скачивание новых фото приложением" }
} else {
    Write-Warning "Имя пула не указано (-AppPool) — право на запись не выдаётся. Приложение сможет читать существующие фото, но не сможет скачать новые."
}

Write-Host "`nБудет выдано:"
foreach ($item in $wanted) {
    Write-Host ("  {0,-45} {1,-18} ({2})" -f $item.Account, $item.Rights, $item.Why)
}

if (-not $Apply) {
    Write-Host "`nНичего не изменено. Чтобы применить, запустите ту же команду с -Apply." -ForegroundColor Yellow
    return
}

# ---------------------------------------------------------------------------
# 4. Применяем
# ---------------------------------------------------------------------------
Write-Host "`nПрименяю..."

# Включаем наследование и сохраняем уже выданные явные права ($true во втором
# аргументе): ничего из настроенного руками не потеряется.
$acl.SetAccessRuleProtection($false, $true)

foreach ($item in $wanted) {
    try {
        $rule = New-Object System.Security.AccessControl.FileSystemAccessRule(
            $item.Account,
            $item.Rights,
            "ContainerInherit, ObjectInherit",   # правило распространяется на вложенные папки и файлы
            "None",
            "Allow")
        $acl.AddAccessRule($rule)
        Write-Host ("  {0} — добавлено" -f $item.Account)
    } catch {
        # Учётной записи может не быть (например, IUSR отключён, или имя пула другое) —
        # это не повод останавливать всю выдачу прав.
        Write-Warning ("{0} — пропущено: {1}" -f $item.Account, $_.Exception.Message)
    }
}

Set-Acl -LiteralPath $Path -AclObject $acl

# Уже лежащие файлы могли быть созданы со своими правами — приводим их к правам папки.
if ($fileCount -gt 0) {
    Write-Host "  привожу права существующих файлов к правам папки..."
    icacls $Path /reset /T /C /Q | Out-Null
}

# ---------------------------------------------------------------------------
# 5. Что получилось
# ---------------------------------------------------------------------------
$acl = Get-Acl -LiteralPath $Path
Write-Host "`nПрава после изменения:"
Write-Host ("  наследование от родителя: {0}" -f $(if ($acl.AreAccessRulesProtected) { "ОТКЛЮЧЕНО" } else { "включено" }))
$acl.Access | ForEach-Object {
    Write-Host ("  {0,-45} {1,-18} {2}" -f $_.IdentityReference, $_.FileSystemRights, $_.AccessControlType)
}

Write-Host "`nГотово. Проверьте картинку прямой ссылкой, например:"
Write-Host "  https://www.hotel24.ru/Images/Cities/34.jpg"
Write-Host "Если 403 останется — дело не в правах на папку, пришлите подстатус ошибки (403.2, 403.14, 403.501 и т.п.)."
