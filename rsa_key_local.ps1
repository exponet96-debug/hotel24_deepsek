<#
.SYNOPSIS
    Перенос RSA-контейнера, которым зашифрованы appSettings и connectionStrings, с сервера
    на локальную машину — чтобы сайт разворачивался локально с тем же web.config из ветки.

.DESCRIPTION
    Секции appSettings и connectionStrings зашифрованы RsaProtectedConfigurationProvider.
    Ключ лежит в машинном хранилище того сервера, где шифровали, и больше нигде. Поэтому
    локально нельзя "сгенерировать такой же" — новый ключ не расшифрует старый блок. Рабочих
    путей два:

      1. Перенести контейнер с сервера (этот скрипт): локальный сайт читает тот же web.config,
         что и продакшен, ничего не расходится.

      2. Держать локально свой web.config с открытыми значениями и не коммитить его. Проще на
         старте, но файл рано или поздно уедет в репозиторий или перезапишется деплоем.

    Скрипт выполняется в два захода: Export на сервере, Import на локальной машине.

.PARAMETER Mode
    Export — выгрузить контейнер в файл (запускать на сервере).
    Import — загрузить контейнер из файла (запускать на локальной машине).

.PARAMETER Path
    Файл выгрузки. По умолчанию rsa-key.xml в текущей папке.

.PARAMETER Container
    Имя контейнера. По умолчанию NetFrameworkConfigurationKey — его использует
    RsaProtectedConfigurationProvider, когда в web.config провайдер указан без своего
    keyContainerName (как здесь).

.PARAMETER GrantTo
    Кому дать доступ к ключу после импорта. Для IIS Express и запуска из Visual Studio это
    ваша учётная запись, для локального IIS — "IIS APPPOOL\ИмяПула".

.EXAMPLE
    # На сервере (PowerShell от администратора):
    .\rsa_key_local.ps1 -Mode Export -Path C:\rsa-key.xml

.EXAMPLE
    # На локальной машине (PowerShell от администратора):
    .\rsa_key_local.ps1 -Mode Import -Path C:\rsa-key.xml -GrantTo "$env:USERDOMAIN\$env:USERNAME"

.NOTES
    Файл выгрузки содержит ЗАКРЫТЫЙ ключ. Кто его получил — расшифрует и пароль к базе, и
    OAuth-токен. Не кладите его в репозиторий и не пересылайте почтой или мессенджером;
    после импорта удалите (скрипт напомнит).
#>

[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)]
    [ValidateSet('Export', 'Import')]
    [string]$Mode,

    [string]$Path = (Join-Path (Get-Location) 'rsa-key.xml'),

    [string]$Container = 'NetFrameworkConfigurationKey',

    [string]$GrantTo = ''
)

$ErrorActionPreference = 'Stop'

# aspnet_regiis лежит в каталоге .NET Framework и не попадает в PATH. Ещё и запускать его из
# PowerShell надо по пути: имя без ".\" или полного пути PowerShell не ищет в текущей папке.
$regiis = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\aspnet_regiis.exe'
if (-not (Test-Path $regiis)) {
    $regiis = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319\aspnet_regiis.exe'
}
if (-not (Test-Path $regiis)) {
    throw "Не найден aspnet_regiis.exe. Проверьте, установлен ли .NET Framework 4.x."
}

# Права администратора нужны обоим режимам: машинное хранилище ключей иначе не открыть.
$identity = [Security.Principal.WindowsIdentity]::GetCurrent()
$principal = New-Object Security.Principal.WindowsPrincipal($identity)
if (-not $principal.IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)) {
    throw "Запустите PowerShell от имени администратора."
}

if ($Mode -eq 'Export') {
    if (Test-Path $Path) {
        throw "Файл $Path уже существует. Удалите его или укажите другой -Path: aspnet_regiis не перезаписывает выгрузку."
    }

    Write-Host "Выгружаю контейнер $Container в $Path ..."
    # -pri: вместе с закрытым ключом. Без него на другой машине расшифровать будет нечем.
    & $regiis -px $Container $Path -pri
    if ($LASTEXITCODE -ne 0) { throw "aspnet_regiis -px завершился с кодом $LASTEXITCODE" }

    Write-Host ""
    Write-Host "Готово. Дальше:" -ForegroundColor Green
    Write-Host "  1. Перенесите $Path на локальную машину (не через мессенджер и не в репозиторий)."
    Write-Host "  2. Там выполните: .\rsa_key_local.ps1 -Mode Import -Path <файл> -GrantTo ""$env:USERDOMAIN\$env:USERNAME"""
    Write-Host "  3. Удалите файл с обеих машин."
    Write-Host ""
    Write-Host "В файле закрытый ключ: он расшифровывает и пароль к базе, и OAuth-токен." -ForegroundColor Yellow
}
else {
    if (-not (Test-Path $Path)) {
        throw "Файл $Path не найден."
    }

    Write-Host "Импортирую контейнер $Container из $Path ..."
    & $regiis -pi $Container $Path
    if ($LASTEXITCODE -ne 0) { throw "aspnet_regiis -pi завершился с кодом $LASTEXITCODE" }

    if ($GrantTo) {
        Write-Host "Даю доступ к ключу учётной записи $GrantTo ..."
        # Без этого контейнер есть, но процесс сайта его не откроет — и конфигурация
        # расшифрована не будет.
        & $regiis -pa $Container $GrantTo
        if ($LASTEXITCODE -ne 0) { throw "aspnet_regiis -pa завершился с кодом $LASTEXITCODE" }
    }
    else {
        Write-Host ""
        Write-Host "Доступ никому не выдан (-GrantTo не указан)." -ForegroundColor Yellow
        Write-Host "Для IIS Express и запуска из Visual Studio:"
        Write-Host "  .\rsa_key_local.ps1 -Mode Import -Path $Path -GrantTo ""$env:USERDOMAIN\$env:USERNAME"""
        Write-Host "Для локального IIS (подставьте имя пула):"
        Write-Host "  & '$regiis' -pa $Container ""IIS APPPOOL\hotel24"""
    }

    Write-Host ""
    Write-Host "Готово. Удалите файл выгрузки: Remove-Item '$Path' -Force" -ForegroundColor Green
}
