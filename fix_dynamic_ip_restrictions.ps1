<#
.SYNOPSIS
    Снимает блокировку картинок на www.hotel24.ru: поднимает лимит
    одновременных запросов с одного IP в модуле Dynamic IP Restrictions.

.DESCRIPTION
    Диагностика (run 492 деплоя) показала: пятьдесят одновременных запросов
    к /Images/Cities/ с самого сервера дают 1 ответ 200 и 49 ответов
    403.502. Подстатус 502 у модуля IIS Web Core означает ровно одно —
    denyByConcurrentRequests: сработал лимит одновременных запросов с одного
    IP-адреса. Прав на диске это не касается (ACL на папке разрешают чтение
    всем), файл на месте, обработчик StaticFile отдаёт его нормально —
    одиночный запрос возвращает 200 и 221 406 байт.

    Браузер на главной странице просит около пятидесяти картинок сразу,
    поэтому почти все они и получают 403.

    Секция dynamicIpSecurity по умолчанию заблокирована на уровне сервера
    (overrideModeDefault="Deny"), поэтому через web.config сайта её не
    изменить — нужен именно этот скрипт, запущенный на сервере с правами
    администратора.

.PARAMETER SiteName
    Имя сайта в IIS, для которого менять настройку. Если не указано,
    настройка меняется на уровне сервера (MACHINE/WEBROOT/APPHOST) — её
    наследуют все сайты.

.PARAMETER MaxConcurrentRequests
    Новый лимит одновременных запросов с одного IP. По умолчанию 200:
    страница со сотней картинок и скриптов проходит с запасом, а защита от
    настоящего флуда остаётся.

.PARAMETER DisableConcurrentLimit
    Вместо поднятия лимита выключить проверку одновременных запросов
    целиком. Ограничение по частоте запросов (denyByRequestRate) при этом
    продолжает работать.

.PARAMETER Apply
    Без этого ключа скрипт только показывает текущие настройки и ничего не
    меняет. Сначала запустите без ключа, посмотрите вывод, потом с ключом.

.EXAMPLE
    .\fix_dynamic_ip_restrictions.ps1
    Только показать текущие настройки на уровне сервера и всех сайтов.

.EXAMPLE
    .\fix_dynamic_ip_restrictions.ps1 -Apply
    Поднять лимит до 200 на уровне сервера.

.EXAMPLE
    .\fix_dynamic_ip_restrictions.ps1 -SiteName "hotel24_github" -Apply
    То же, но только для одного сайта.

.EXAMPLE
    .\fix_dynamic_ip_restrictions.ps1 -DisableConcurrentLimit -Apply
    Выключить проверку одновременных запросов совсем.

.NOTES
    Запускать на сервере PASCAL в PowerShell от имени администратора:
    правка конфигурации IIS без повышенных прав невозможна — служба
    раннера GitHub Actions как раз на этом и спотыкается
    ("redirection.config: Cannot read configuration file due to
    insufficient permissions").
#>
[CmdletBinding()]
param(
    [string] $SiteName = "",
    [int]    $MaxConcurrentRequests = 200,
    [switch] $DisableConcurrentLimit,
    [switch] $Apply
)

$ErrorActionPreference = "Stop"

$identity = [Security.Principal.WindowsIdentity]::GetCurrent()
$principal = New-Object Security.Principal.WindowsPrincipal($identity)
if (-not $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
    Write-Host ""
    Write-Host "Нужны права администратора." -ForegroundColor Red
    Write-Host "Закройте это окно и откройте PowerShell через правую кнопку -> 'Запуск от имени администратора'."
    exit 1
}

Import-Module WebAdministration -ErrorAction Stop

$concurrentFilter = "system.webServer/security/dynamicIpSecurity/denyByConcurrentRequests"
$rateFilter       = "system.webServer/security/dynamicIpSecurity/denyByRequestRate"
$rootFilter       = "system.webServer/security/dynamicIpSecurity"

function Get-Prop {
    param($PsPath, $Filter, $Name)
    try {
        $value = Get-WebConfigurationProperty -PSPath $PsPath -Filter $Filter -Name $Name -ErrorAction Stop
        if ($null -ne $value -and $value.PSObject.Properties.Match("Value").Count -gt 0) {
            return $value.Value
        }
        return $value
    } catch {
        return "<не прочитать: $($_.Exception.Message)>"
    }
}

function Show-Settings {
    param($PsPath, $Label)
    Write-Host ""
    Write-Host "--- $Label ---" -ForegroundColor Cyan
    Write-Host ("  denyAction                     : {0}" -f (Get-Prop $PsPath $rootFilter "denyAction"))
    Write-Host ("  enableLoggingOnlyMode          : {0}" -f (Get-Prop $PsPath $rootFilter "enableLoggingOnlyMode"))
    Write-Host ("  enableProxyMode                : {0}" -f (Get-Prop $PsPath $rootFilter "enableProxyMode"))
    Write-Host ("  concurrent: enabled            : {0}" -f (Get-Prop $PsPath $concurrentFilter "enabled"))
    Write-Host ("  concurrent: maxConcurrentRequests : {0}" -f (Get-Prop $PsPath $concurrentFilter "maxConcurrentRequests"))
    Write-Host ("  rate: enabled                  : {0}" -f (Get-Prop $PsPath $rateFilter "enabled"))
    Write-Host ("  rate: maxRequests              : {0}" -f (Get-Prop $PsPath $rateFilter "maxRequests"))
    Write-Host ("  rate: requestIntervalInMilliseconds : {0}" -f (Get-Prop $PsPath $rateFilter "requestIntervalInMilliseconds"))
}

Write-Host "=== Текущие настройки Dynamic IP Restrictions ===" -ForegroundColor Yellow
Show-Settings "MACHINE/WEBROOT/APPHOST" "уровень сервера (наследуют все сайты)"

$sites = @(Get-Website)
foreach ($site in $sites) {
    Show-Settings ("IIS:\Sites\" + $site.Name) ("сайт " + $site.Name + "  ->  " + $site.physicalPath)
}

if (-not $Apply) {
    Write-Host ""
    Write-Host "Ничего не менял: нет ключа -Apply." -ForegroundColor Yellow
    Write-Host "Смотрите строку 'concurrent: maxConcurrentRequests' выше — именно она режет картинки."
    Write-Host "Чтобы применить правку, запустите тот же скрипт с -Apply:"
    Write-Host "    .\fix_dynamic_ip_restrictions.ps1 -Apply"
    exit 0
}

if ($SiteName -ne "") {
    $target = "IIS:\Sites\" + $SiteName
    $targetLabel = "сайт " + $SiteName
    if (-not ($sites | Where-Object { $_.Name -eq $SiteName })) {
        Write-Host ""
        Write-Host ("Сайта '{0}' в IIS нет. Возможные имена перечислены выше." -f $SiteName) -ForegroundColor Red
        exit 1
    }
} else {
    $target = "MACHINE/WEBROOT/APPHOST"
    $targetLabel = "уровень сервера"
}

Write-Host ""
Write-Host ("=== Применяю правку: {0} ===" -f $targetLabel) -ForegroundColor Yellow

try {
    if ($DisableConcurrentLimit) {
        Set-WebConfigurationProperty -PSPath $target -Filter $concurrentFilter -Name "enabled" -Value $false
        Write-Host "  denyByConcurrentRequests выключен."
    } else {
        Set-WebConfigurationProperty -PSPath $target -Filter $concurrentFilter -Name "enabled" -Value $true
        Set-WebConfigurationProperty -PSPath $target -Filter $concurrentFilter -Name "maxConcurrentRequests" -Value $MaxConcurrentRequests
        Write-Host ("  maxConcurrentRequests = {0}." -f $MaxConcurrentRequests)
    }
} catch {
    Write-Host ""
    Write-Host ("Правка не прошла: {0}" -f $_.Exception.Message) -ForegroundColor Red
    Write-Host "Если написано про блокировку секции, попробуйте уровень сервера — без -SiteName."
    exit 1
}

Show-Settings $target ("после правки: " + $targetLabel)

Write-Host ""
Write-Host "Готово. Настройка применяется сразу, перезапуск пула не нужен." -ForegroundColor Green
Write-Host "Проверьте: откройте главную страницу сайта с Ctrl+F5 — картинки городов должны появиться."
Write-Host "Или запустите деплой: шаг 'Check 403 on Images with a burst of parallel requests'"
Write-Host "должен показать 'status 200: 50'."
