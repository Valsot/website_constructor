# Удаление конструктора сайта. По умолчанию база данных и папка config (подключение, резервные копии) СОХРАНЯЮТСЯ:
# повторная установка подхватит сайт как был.
#   -RemoveDatabase   удалить и базу (нужен пароль администратора PostgreSQL; он есть в config\postgres-admin.json,
#                     если PostgreSQL ставил этот установщик). Перед удалением выгружается резервная копия в backups.
#   -RemoveAll        удалить и папку установки целиком (вместе с резервными копиями).
param(
    [string]$InstallDir = "C:\SiteConstructor",
    [switch]$RemoveDatabase,
    [switch]$RemoveAll
)
$ErrorActionPreference = "Stop"
$isAdmin = ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole([Security.Principal.WindowsBuiltInRole]::Administrator)
if (-not $isAdmin) {
    $a = @("-NoProfile", "-ExecutionPolicy", "Bypass", "-File", "`"$PSCommandPath`"", "-InstallDir", "`"$InstallDir`"")
    if ($RemoveDatabase) { $a += "-RemoveDatabase" }
    if ($RemoveAll) { $a += "-RemoveAll" }
    Start-Process powershell.exe -Verb RunAs -ArgumentList $a
    exit
}
$exe = Join-Path $InstallDir "app\SiteConstructor.Web.exe"
Unregister-ScheduledTask -TaskName "SiteConstructor Update" -Confirm:$false -ErrorAction SilentlyContinue
if (Get-Service SiteConstructor -ErrorAction SilentlyContinue) {
    Stop-Service SiteConstructor -Force -ErrorAction SilentlyContinue
    & sc.exe delete SiteConstructor | Out-Null
    Write-Host "Служба удалена."
}
Get-NetFirewallRule -DisplayName "SiteConstructor" -ErrorAction SilentlyContinue | Remove-NetFirewallRule
Remove-Item (Join-Path ([Environment]::GetFolderPath("CommonDesktopDirectory")) "Конструктор сайта.url") -ErrorAction SilentlyContinue

if ($RemoveDatabase -and (Test-Path $exe)) {
    Push-Location (Join-Path $InstallDir "app")
    $env:ASPNETCORE_ENVIRONMENT = "Production"
    & $exe backup --out (Join-Path $InstallDir ("backups\before-uninstall-{0:yyyyMMdd-HHmm}.json" -f (Get-Date)))
    Pop-Location
    $cs = (Get-Content (Join-Path $InstallDir "config\connection.json") -Raw | ConvertFrom-Json).ConnectionString
    $db = if ($cs -match "Database=([^;]+)") { $Matches[1] } else { "site" }
    $admin = Get-Content (Join-Path $InstallDir "config\postgres-admin.json") -Raw -ErrorAction SilentlyContinue | ConvertFrom-Json
    if (-not $admin) { Write-Host "Пароль администратора PostgreSQL не сохранён — базу «$db» удалите вручную." -ForegroundColor Yellow }
    else {
        $psql = (Get-ChildItem "$env:ProgramFiles\PostgreSQL\*\bin\psql.exe" | Select-Object -First 1).FullName
        $env:PGPASSWORD = $admin.password
        & $psql -h localhost -U $admin.user -d postgres -c "drop database if exists `"$db`" with (force)"
        Remove-Item Env:PGPASSWORD
        Write-Host "База $db удалена (резервная копия — в backups)."
    }
}
if ($RemoveAll) { Remove-Item $InstallDir -Recurse -Force; Write-Host "Папка $InstallDir удалена." }
else {
    Remove-Item (Join-Path $InstallDir "app") -Recurse -Force -ErrorAction SilentlyContinue
    Write-Host "Программа удалена. Папки config и backups в $InstallDir сохранены — повторная установка подхватит сайт."
}
Read-Host "Нажмите Enter, чтобы закрыть окно"
