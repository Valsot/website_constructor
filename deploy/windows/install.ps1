# Установка и переустановка конструктора сайта на Windows 10/11 или Windows Server 2019+.
# Запуск: двойной клик по install.cmd (попросит права администратора).
#
# Что делает (каждый шаг безопасно повторять — это же «переустановка» и «починка»):
#   1. PostgreSQL. Если на компьютере нет PostgreSQL — ставит PostgreSQL 17 (winget или установщик рядом со скриптом),
#      пароль суперпользователя генерирует и сохраняет в config\postgres-admin.json (доступ — только администраторам).
#   2. База. Если нет роли siteconstructor или базы site — создаёт. Если база есть — не трогает.
#   3. Файлы сайта — в C:\SiteConstructor\app. Папки config (подключение, ключи), logs и backups при переустановке сохраняются.
#   4. Таблицы. Применяет миграции; если в базе нет ни одной страницы (новая база или содержимое удалили) — наполняет
#      исходной вёрсткой. Существующее содержимое НЕ перезаписывается.
#   5. Служба Windows «SiteConstructor» (LOCAL SERVICE, автозапуск, перезапуск при сбое).
#   6. Порт в брандмауэре, проверка, ярлык. По желанию — автообновление из релизов GitHub (-AutoUpdate).
#
# Параметры:
#   -Port 8080                  порт сайта
#   -InstallDir C:\SiteConstructor
#   -DbName site -DbUser siteconstructor
#   -PgHost localhost -PgPort 5432
#   -PgAdminUser postgres -PgAdminPassword ...   если PostgreSQL уже стоит и пароль ещё не сохранён (иначе спросит)
#   -PostgresInstaller путь\postgresql-17-windows-x64.exe   поставить PostgreSQL из файла (без интернета)
#   -ResetContent               заменить содержимое сайта исходной вёрсткой (текущее сохранится резервной вёрсткой)
#   -PublicNetwork              открыть порт и для общественных сетей (сервер в интернете)
#   -AutoUpdate                 включить ежедневную проверку обновлений (update.ps1)
#   -Unattended                 без вопросов и пауз (так установщик запускает автообновление)

param(
    [int]$Port = 8080,
    [string]$InstallDir = "C:\SiteConstructor",
    [string]$DbName = "site",
    [string]$DbUser = "siteconstructor",
    [string]$PgHost = "localhost",
    [int]$PgPort = 5432,
    [string]$PgAdminUser = "postgres",
    [string]$PgAdminPassword = "",
    [string]$PostgresInstaller = "",
    [switch]$ResetContent,
    [switch]$PublicNetwork,
    [switch]$AutoUpdate,
    [switch]$Unattended
)

$ErrorActionPreference = "Stop"
$PSNativeCommandArgumentPassing = "Legacy"
$ServiceName = "SiteConstructor"
$FirewallRule = "SiteConstructor"
$LocalServiceSid = "*S-1-5-19"
$Source = Join-Path $PSScriptRoot "app"
$AppDir = Join-Path $InstallDir "app"
$ConfigDir = Join-Path $InstallDir "config"
$LogsDir = Join-Path $InstallDir "logs"
$BackupsDir = Join-Path $InstallDir "backups"
$Exe = Join-Path $AppDir "SiteConstructor.Web.exe"

function Step($text) { Write-Host ""; Write-Host "==> $text" -ForegroundColor Cyan }
function Fail($text) {
    Write-Host ""
    Write-Host "ОШИБКА: $text" -ForegroundColor Red
    if (-not $Unattended) { Read-Host "Нажмите Enter, чтобы закрыть окно" }
    exit 1
}
function New-Password([int]$length = 24) {
    $chars = "ABCDEFGHJKLMNPQRSTUVWXYZabcdefghijkmnopqrstuvwxyz23456789"
    $bytes = New-Object byte[] $length
    [Security.Cryptography.RandomNumberGenerator]::Create().GetBytes($bytes)
    -join ($bytes | ForEach-Object { $chars[$_ % $chars.Length] })
}
function Protect-Folder([string]$dir, [bool]$serviceCanWrite) {
    # Только SYSTEM, администраторы и (если нужно) служба сайта. Обычные пользователи не видят паролей.
    $grants = @("*S-1-5-18:(OI)(CI)F", "*S-1-5-32-544:(OI)(CI)F")
    if ($serviceCanWrite) { $grants += "${LocalServiceSid}:(OI)(CI)M" }
    & icacls.exe $dir /inheritance:r /grant:r @grants /C /Q | Out-Null
    if ($LASTEXITCODE -ne 0) { Fail "Не удалось выставить права на $dir." }
}

# ── Права администратора ─────────────────────────────────────────────────────
$isAdmin = ([Security.Principal.WindowsPrincipal][Security.Principal.WindowsIdentity]::GetCurrent()).IsInRole(
    [Security.Principal.WindowsBuiltInRole]::Administrator)
if (-not $isAdmin) {
    $forward = @("-NoProfile", "-ExecutionPolicy", "Bypass", "-File", "`"$PSCommandPath`"")
    foreach ($kv in $PSBoundParameters.GetEnumerator()) {
        if ($kv.Value -is [switch]) { if ($kv.Value) { $forward += "-$($kv.Key)" } }
        else { $forward += "-$($kv.Key)"; $forward += "`"$($kv.Value)`"" }
    }
    $p = Start-Process powershell.exe -Verb RunAs -Wait:$Unattended -PassThru -ArgumentList $forward
    if ($Unattended) { exit $p.ExitCode }
    exit
}

$version = if (Test-Path (Join-Path $Source "version.txt")) { (Get-Content (Join-Path $Source "version.txt") -Raw).Trim() } else { "?" }
Write-Host "Установка конструктора сайта, версия $version" -ForegroundColor Green
Write-Host "Папка: $InstallDir   Порт: $Port   База: $DbName на ${PgHost}:$PgPort"
if (-not (Test-Path (Join-Path $Source "SiteConstructor.Web.exe"))) {
    Fail "Рядом со скриптом нет папки app с сайтом. Распакуйте архив целиком и запустите install.cmd снова."
}
New-Item -ItemType Directory -Force -Path $InstallDir, $ConfigDir, $LogsDir, $BackupsDir | Out-Null
Protect-Folder $ConfigDir $true

# ── 1. PostgreSQL ────────────────────────────────────────────────────────────
Step "Проверяю PostgreSQL"
$pgAdminFile = Join-Path $ConfigDir "postgres-admin.json"
function Find-Psql {
    $cmd = Get-Command psql.exe -ErrorAction SilentlyContinue
    if ($cmd) { return $cmd.Source }
    $found = Get-ChildItem "$env:ProgramFiles\PostgreSQL\*\bin\psql.exe" -ErrorAction SilentlyContinue | Sort-Object FullName -Descending | Select-Object -First 1
    if ($found) { return $found.FullName }
    return $null
}
$pgService = Get-Service -Name "postgresql*" -ErrorAction SilentlyContinue | Select-Object -First 1
$psql = Find-Psql
$isLocalPg = $PgHost -in @("localhost", "127.0.0.1", "::1")

if ($isLocalPg -and -not $pgService) {
    Write-Host "PostgreSQL не найден — устанавливаю PostgreSQL 17 (несколько минут)."
    $PgAdminPassword = New-Password
    $installerArgs = "--mode unattended --unattendedmodeui none --superpassword `"$PgAdminPassword`" --serverport $PgPort --enable-components server,commandlinetools"
    if ($PostgresInstaller) {
        if (-not (Test-Path $PostgresInstaller)) { Fail "Нет файла $PostgresInstaller." }
        $p = Start-Process $PostgresInstaller -ArgumentList $installerArgs -Wait -PassThru
        if ($p.ExitCode -ne 0) { Fail "Установщик PostgreSQL завершился с кодом $($p.ExitCode)." }
    } else {
        $winget = Get-Command winget.exe -ErrorAction SilentlyContinue
        if (-not $winget) {
            Start-Process "https://www.enterprisedb.com/downloads/postgres-postgresql-downloads"
            Fail ("Нет winget. Скачайте установщик PostgreSQL 17 для Windows x64 (открыл страницу) и запустите: " +
                  "install.cmd -PostgresInstaller путь\к\файлу.exe")
        }
        & winget.exe install --id PostgreSQL.PostgreSQL.17 --exact --silent --accept-package-agreements --accept-source-agreements --override $installerArgs
        if ($LASTEXITCODE -ne 0) { Fail "winget не смог установить PostgreSQL (код $LASTEXITCODE)." }
    }
    # Пароль суперпользователя — в config (только администраторы и служба сайта), чтобы переустановка могла чинить базу.
    @{ user = $PgAdminUser; password = $PgAdminPassword } | ConvertTo-Json | Set-Content $pgAdminFile -Encoding UTF8
    $pgService = Get-Service -Name "postgresql*" -ErrorAction SilentlyContinue | Select-Object -First 1
    if (-not $pgService) { Fail "PostgreSQL установлен, но его служба не найдена." }
    $psql = Find-Psql
}
if ($pgService -and $pgService.Status -ne "Running") { Start-Service $pgService.Name }
if (-not $psql) { Fail "Не найден psql.exe (клиент PostgreSQL). Установите «Command Line Tools» PostgreSQL." }
Write-Host "PostgreSQL: $(if ($pgService) { $pgService.Name } else { "внешний сервер $PgHost" }); psql: $psql"

if (-not $PgAdminPassword -and (Test-Path $pgAdminFile)) {
    $saved = Get-Content $pgAdminFile -Raw | ConvertFrom-Json
    $PgAdminUser = $saved.user
    $PgAdminPassword = $saved.password
}

# ── 2. Роль и база ───────────────────────────────────────────────────────────
Step "Проверяю базу данных «$DbName»"
$connFile = Join-Path $ConfigDir "connection.json"
$dbPassword = $null
if (Test-Path $connFile) {
    $cs = (Get-Content $connFile -Raw | ConvertFrom-Json).ConnectionString
    if ($cs -match "Password=([^;]+)") { $dbPassword = $Matches[1] }
}

function Invoke-Psql([string]$sql, [string]$database = "postgres") {
    $env:PGPASSWORD = $PgAdminPassword
    try {
        $out = & $psql -h $PgHost -p $PgPort -U $PgAdminUser -d $database -v ON_ERROR_STOP=1 -tAc $sql 2>&1
        if ($LASTEXITCODE -ne 0) { throw "psql: $out" }
        return ($out | Out-String).Trim()
    } finally {
        Remove-Item Env:PGPASSWORD -ErrorAction SilentlyContinue
    }
}

# Проверяем, подходит ли сохранённое подключение сайта. Подходит — суперпользователь не нужен.
$siteConnects = $false
if ($dbPassword) {
    $env:PGPASSWORD = $dbPassword
    & $psql -h $PgHost -p $PgPort -U $DbUser -d $DbName -tAc "select 1" 2>$null | Out-Null
    $siteConnects = ($LASTEXITCODE -eq 0)
    Remove-Item Env:PGPASSWORD -ErrorAction SilentlyContinue
}

if (-not $siteConnects) {
    if (-not $PgAdminPassword) {
        if ($Unattended) { Fail "Сайт не может подключиться к базе, а пароль администратора PostgreSQL не сохранён." }
        $secure = Read-Host "Пароль пользователя «$PgAdminUser» PostgreSQL (нужен один раз, чтобы создать базу)" -AsSecureString
        $PgAdminPassword = [Runtime.InteropServices.Marshal]::PtrToStringAuto([Runtime.InteropServices.Marshal]::SecureStringToBSTR($secure))
    }
    try { Invoke-Psql "select 1" | Out-Null } catch { Fail "Не удалось войти в PostgreSQL как $PgAdminUser`: $($_.Exception.Message)" }
    if (-not $dbPassword) { $dbPassword = New-Password }
    $roleExists = Invoke-Psql "select 1 from pg_roles where rolname = '$DbUser'"
    if ($roleExists -eq "1") {
        Invoke-Psql "alter role `"$DbUser`" with login password '$dbPassword'" | Out-Null
        Write-Host "Роль $DbUser есть — пароль обновлён."
    } else {
        Invoke-Psql "create role `"$DbUser`" with login password '$dbPassword'" | Out-Null
        Write-Host "Создана роль $DbUser."
    }
    $dbExists = Invoke-Psql "select 1 from pg_database where datname = '$DbName'"
    if ($dbExists -ne "1") {
        Invoke-Psql "create database `"$DbName`" owner `"$DbUser`" encoding 'UTF8' template template0" | Out-Null
        Write-Host "Создана база $DbName."
    } else {
        Invoke-Psql "alter database `"$DbName`" owner to `"$DbUser`"" | Out-Null
        Write-Host "База $DbName уже есть — данные сохранены."
    }
    Invoke-Psql "create schema if not exists site authorization `"$DbUser`"" $DbName | Out-Null
    $cs = "Host=$PgHost;Port=$PgPort;Database=$DbName;Username=$DbUser;Password=$dbPassword"
    @{ ConnectionString = $cs } | ConvertTo-Json | Set-Content $connFile -Encoding UTF8
} else {
    Write-Host "Подключение сайта к базе работает — оставляю как есть."
}

# ── 3. Файлы ─────────────────────────────────────────────────────────────────
Step "Останавливаю прошлую версию, если она есть"
if (Get-Service -Name $ServiceName -ErrorAction SilentlyContinue) { Stop-Service -Name $ServiceName -Force -ErrorAction SilentlyContinue }
Get-CimInstance Win32_Process -ErrorAction SilentlyContinue |
    Where-Object { $_.ExecutablePath -and $_.ExecutablePath -like "$AppDir*" } |
    ForEach-Object { Stop-Process -Id $_.ProcessId -Force -ErrorAction SilentlyContinue }
Start-Sleep -Seconds 2

Step "Копирую файлы в $AppDir"
if (Test-Path $AppDir) { Remove-Item $AppDir -Recurse -Force }
New-Item -ItemType Directory -Force -Path $AppDir | Out-Null
Copy-Item (Join-Path $Source "*") $AppDir -Recurse -Force
Copy-Item (Join-Path $PSScriptRoot "*.ps1"), (Join-Path $PSScriptRoot "*.cmd") $InstallDir -Force -ErrorAction SilentlyContinue
& icacls.exe $AppDir /grant "${LocalServiceSid}:(OI)(CI)RX" /T /C /Q | Out-Null
& icacls.exe $LogsDir /grant "${LocalServiceSid}:(OI)(CI)M" /T /C /Q | Out-Null

# Настройки службы: порт и папки. Файл перезаписывается при каждой установке.
@{
    Urls = "http://*:$Port"
    Site = @{ ConfigDirectory = $ConfigDir }
    Logging = @{ File = @{ Directory = $LogsDir } }
} | ConvertTo-Json -Depth 4 | Set-Content (Join-Path $AppDir "appsettings.Production.json") -Encoding UTF8

# ── 4. Таблицы и содержимое ──────────────────────────────────────────────────
Step "Готовлю таблицы (миграции) и проверяю содержимое"
Push-Location $AppDir
try {
    $env:ASPNETCORE_ENVIRONMENT = "Production"
    & $Exe migrate
    if ($LASTEXITCODE -ne 0) { Fail "Не удалось подготовить базу (код $LASTEXITCODE). Подробности выше." }
    if ($ResetContent) {
        $backup = Join-Path $BackupsDir ("before-reset-{0:yyyyMMdd-HHmm}.json" -f (Get-Date))
        & $Exe backup --out $backup | Out-Null
        & $Exe apply-layout forward --mode all
        if ($LASTEXITCODE -ne 0) { Fail "Не удалось применить исходную вёрстку." }
        Write-Host "Содержимое заменено исходной вёрсткой. Прежнее — в $backup и в админке (Вёрстки → «До применения…»)."
    }
} finally {
    Pop-Location
}
# Файлы ключей и журналы, созданные от администратора, должны быть доступны службе.
& icacls.exe $ConfigDir /grant "${LocalServiceSid}:(OI)(CI)M" /T /C /Q | Out-Null

# ── 5. Служба ────────────────────────────────────────────────────────────────
Step "Настраиваю службу Windows «$ServiceName»"
$binPath = "`"$Exe`" --contentRoot `"$AppDir`" --environment Production"
$binPathArg = $binPath.Replace('"', '\"')
function Invoke-Sc([string[]]$scArgs, [string]$what) {
    $out = & sc.exe @scArgs 2>&1
    if ($LASTEXITCODE -ne 0) { Fail "$what (sc.exe, код $LASTEXITCODE): $out" }
}
if (Get-Service -Name $ServiceName -ErrorAction SilentlyContinue) {
    Invoke-Sc @("config", $ServiceName, "binPath=", $binPathArg, "start=", "delayed-auto") "Не удалось обновить службу"
} else {
    Invoke-Sc @("create", $ServiceName, "binPath=", $binPathArg, "start=", "delayed-auto",
        "obj=", "NT AUTHORITY\LocalService", "DisplayName=", "Конструктор сайта") "Не удалось создать службу"
}
Invoke-Sc @("description", $ServiceName, "Сайт и админка-конструктор, порт $Port, база $DbName") "Не удалось задать описание службы"
Invoke-Sc @("failure", $ServiceName, "reset=", "86400", "actions=", "restart/30000/restart/60000/restart/60000") "Не удалось настроить перезапуск"
Invoke-Sc @("failureflag", $ServiceName, "1") "Не удалось настроить перезапуск"
if ($pgService) {
    # Сайт стартует после PostgreSQL.
    & sc.exe config $ServiceName depend= $pgService.Name | Out-Null
}
try { Start-Service -Name $ServiceName } catch { Fail "Служба не запустилась: $($_.Exception.Message). Журнал: $LogsDir" }

# ── 6. Брандмауэр, проверка ──────────────────────────────────────────────────
Step "Открываю порт $Port в брандмауэре"
Get-NetFirewallRule -DisplayName $FirewallRule -ErrorAction SilentlyContinue | Remove-NetFirewallRule
$profiles = if ($PublicNetwork) { @("Domain", "Private", "Public") } else { @("Domain", "Private") }
New-NetFirewallRule -DisplayName $FirewallRule -Direction Inbound -Protocol TCP -LocalPort $Port -Action Allow -Profile $profiles | Out-Null

Step "Жду, пока сайт запустится"
$local = "http://localhost:$Port/"
$ok = $false
for ($i = 0; $i -lt 40; $i++) {
    try {
        $r = Invoke-WebRequest -Uri $local -UseBasicParsing -TimeoutSec 3
        if ($r.StatusCode -eq 200) { $ok = $true; break }
    } catch { }
    Start-Sleep -Seconds 1
}
if (-not $ok) { Fail "Сайт не ответил за 40 секунд. Проверьте журнал $LogsDir и не занят ли порт $Port." }

if ($AutoUpdate) {
    Step "Включаю автообновление"
    & powershell.exe -NoProfile -ExecutionPolicy Bypass -File (Join-Path $InstallDir "update.ps1") -Register -Port $Port -InstallDir $InstallDir
}

$shortcut = Join-Path ([Environment]::GetFolderPath("CommonDesktopDirectory")) "Конструктор сайта.url"
Set-Content -Path $shortcut -Value "[InternetShortcut]`r`nURL=${local}admin" -Encoding ASCII

Write-Host ""
Write-Host "Готово! Версия $version работает и будет запускаться вместе с компьютером." -ForegroundColor Green
Write-Host "  Сайт:     $local"
Write-Host "  Админка:  ${local}admin   (при первом входе создайте администратора)"
Write-Host "  Журнал:   $LogsDir"
Write-Host "  Резервная копия сайта файлом: $Exe backup --out $BackupsDir\site.json (запускать из папки $AppDir)"
if ($Unattended) { exit 0 }
Start-Process "${local}admin"
Read-Host "Нажмите Enter, чтобы закрыть окно"
