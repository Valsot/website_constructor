# Обновление конструктора сайта из релизов GitHub (готовые сборки, Git и .NET SDK на сервере не нужны).
#
#   Включить ежедневную проверку:   powershell -ExecutionPolicy Bypass -File update.ps1 -Register
#   Выключить:                      powershell -ExecutionPolicy Bypass -File update.ps1 -Unregister
#   Обновить прямо сейчас:          powershell -ExecutionPolicy Bypass -File update.ps1
#   Поставить конкретную версию:    powershell -ExecutionPolicy Bypass -File update.ps1 -Version 1.2.0
#
# Как работает: смотрит последний релиз https://github.com/<Repo>/releases, сравнивает с установленной версией
# (app\version.txt). Если новее — скачивает SiteConstructor-win-x64.zip, проверяет SHA-256 (файл .sha256 рядом в релизе),
# делает резервную копию сайта (backups\before-update-*.json) и запускает install.ps1 -Unattended новой версии.
# Содержимое сайта, подключение к базе и ключи сохраняются. Журнал — logs\update-*.log.

param(
    [switch]$Register,
    [switch]$Unregister,
    [string]$Version = "",
    [string]$Repo = "Valsot/website_constructor",
    [int]$Port = 8080,
    [string]$InstallDir = "C:\SiteConstructor"
)

$ErrorActionPreference = "Stop"
$TaskName = "SiteConstructor Update"
$LogsDir = Join-Path $InstallDir "logs"
$StateFile = Join-Path $InstallDir "config\update.json"
New-Item -ItemType Directory -Force -Path $LogsDir | Out-Null
$log = Join-Path $LogsDir ("update-{0:yyyy-MM-dd}.log" -f (Get-Date))
function Log($text) { $line = "{0:yyyy-MM-dd HH:mm:ss} {1}" -f (Get-Date), $text; Add-Content $log $line -Encoding UTF8; Write-Host $line }

if ($Register -or $Unregister) {
    if ($Unregister) {
        Unregister-ScheduledTask -TaskName $TaskName -Confirm:$false -ErrorAction SilentlyContinue
        Write-Host "Автообновление выключено." -ForegroundColor Green
        return
    }
    @{ repo = $Repo; port = $Port } | ConvertTo-Json | Set-Content $StateFile -Encoding UTF8
    $action = New-ScheduledTaskAction -Execute "powershell.exe" `
        -Argument "-NoProfile -NonInteractive -ExecutionPolicy Bypass -File `"$InstallDir\update.ps1`" -InstallDir `"$InstallDir`""
    # Раз в сутки ночью (с разбросом в час, чтобы много сайтов не шли на GitHub одновременно).
    $trigger = New-ScheduledTaskTrigger -Daily -At "04:10" -RandomDelay (New-TimeSpan -Hours 1)
    $settings = New-ScheduledTaskSettingsSet -StartWhenAvailable -ExecutionTimeLimit (New-TimeSpan -Hours 1) -MultipleInstances IgnoreNew
    $principal = New-ScheduledTaskPrincipal -UserId "SYSTEM" -LogonType ServiceAccount -RunLevel Highest
    Register-ScheduledTask -TaskName $TaskName -Action $action -Trigger $trigger -Settings $settings -Principal $principal `
        -Description "Проверка и установка новой версии конструктора сайта ($Repo)" -Force | Out-Null
    Write-Host "Автообновление включено: каждую ночь, журнал $LogsDir\update-*.log" -ForegroundColor Green
    return
}

try {
    if (Test-Path $StateFile) {
        $state = Get-Content $StateFile -Raw | ConvertFrom-Json
        if ($state.repo) { $Repo = $state.repo }
        if ($state.port) { $Port = [int]$state.port }
    }
    [Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12
    $headers = @{ "User-Agent" = "SiteConstructor-Updater"; "Accept" = "application/vnd.github+json" }
    $url = if ($Version) { "https://api.github.com/repos/$Repo/releases/tags/v$Version" } else { "https://api.github.com/repos/$Repo/releases/latest" }
    $release = Invoke-RestMethod -Uri $url -Headers $headers -TimeoutSec 60
    $latest = $release.tag_name.TrimStart("v")
    $installedFile = Join-Path $InstallDir "app\version.txt"
    $installed = if (Test-Path $installedFile) { (Get-Content $installedFile -Raw).Trim() } else { "0.0.0" }
    if (-not $Version -and [version]$latest -le [version]$installed) {
        Log "Установлена $installed, последняя $latest — обновлять нечего."
        return
    }
    Log "Обновляю $installed → $latest"
    $asset = $release.assets | Where-Object name -eq "SiteConstructor-win-x64.zip"
    $sumAsset = $release.assets | Where-Object name -eq "SiteConstructor-win-x64.zip.sha256"
    if (-not $asset) { throw "В релизе $latest нет SiteConstructor-win-x64.zip" }
    $work = Join-Path $env:TEMP "site-constructor-update"
    if (Test-Path $work) { Remove-Item $work -Recurse -Force }
    New-Item -ItemType Directory -Path $work | Out-Null
    $zip = Join-Path $work $asset.name
    Invoke-WebRequest -Uri $asset.browser_download_url -OutFile $zip -UseBasicParsing -Headers $headers
    if ($sumAsset) {
        $expected = ((Invoke-WebRequest -Uri $sumAsset.browser_download_url -UseBasicParsing -Headers $headers).Content -split "\s+")[0].Trim().ToLower()
        $actual = (Get-FileHash $zip -Algorithm SHA256).Hash.ToLower()
        if ($expected -ne $actual) { throw "Контрольная сумма архива не совпала — обновление отменено." }
    } else {
        Log "ВНИМАНИЕ: в релизе нет .sha256 — архив не проверен."
    }
    Expand-Archive $zip -DestinationPath $work -Force

    # Резервная копия содержимого перед обновлением.
    $exe = Join-Path $InstallDir "app\SiteConstructor.Web.exe"
    if (Test-Path $exe) {
        Push-Location (Join-Path $InstallDir "app")
        $env:ASPNETCORE_ENVIRONMENT = "Production"
        & $exe backup --out (Join-Path $InstallDir ("backups\before-update-{0}-{1:yyyyMMdd-HHmm}.json" -f $installed, (Get-Date))) | Out-Null
        Pop-Location
        Get-ChildItem (Join-Path $InstallDir "backups") -Filter "before-update-*.json" | Sort-Object LastWriteTime -Descending | Select-Object -Skip 10 | Remove-Item -Force
    }

    $installer = Get-ChildItem $work -Filter install.ps1 -Recurse | Select-Object -First 1
    $p = Start-Process powershell.exe -Wait -PassThru -NoNewWindow -ArgumentList @(
        "-NoProfile", "-ExecutionPolicy", "Bypass", "-File", "`"$($installer.FullName)`"", "-Unattended", "-Port", $Port, "-InstallDir", "`"$InstallDir`"")
    if ($p.ExitCode -ne 0) { throw "Установщик новой версии завершился с кодом $($p.ExitCode)" }
    Log "Готово: установлена версия $latest"
} catch {
    Log "ОШИБКА: $($_.Exception.Message)"
    exit 1
}
