<#
  ROSHIQ — сборка, тесты, публикация и установщики.
  Запуск:  powershell -ExecutionPolicy Bypass -File .\build.ps1
  Параметры:
    -SkipTests          не запускать тесты
    -FrameworkDependent программа без встроенного .NET (меньше размер; установщик Velopack сам поставит .NET 8 Desktop Runtime)
    -Sign               подпись обязательна: без настроенного сертификата сборка остановится
    -KeepReleases       не очищать dist\velopack (туда release.yml заранее скачивает прошлый релиз — для дельта-обновлений)

  Что получается в dist:
    Roshiq\                       опубликованная программа (папка, не single-file — так дельты Velopack маленькие)
    velopack\                     пакеты Velopack: *-full.nupkg, *-delta.nupkg, releases.win.json, Setup и Portable
    Roshiq-Setup-<версия>.exe      переходный установщик (installer\Roshiq.iss): ставит Velopack и убирает старую установку
    Roshiq-Portable-<версия>.zip   переносная версия (Velopack Portable — тоже умеет обновляться)
    SHA256SUMS.txt                 контрольные суммы двух файлов выше

  Нужен vpk (Velopack CLI) той же версии, что пакет Velopack в Roshiq.App.csproj:
    dotnet tool install -g vpk --version 1.2.161

  Подпись (Authenticode) включается сама, если задана одна из переменных окружения:
    ROSHIQ_SIGN_THUMBPRINT     отпечаток сертификата в хранилище Windows (в т.ч. на USB-токене)
    ROSHIQ_SIGN_PFX            путь к .pfx (+ ROSHIQ_SIGN_PFX_PASSWORD)
    ROSHIQ_SIGNTOOL            (необязательно) полный путь к signtool.exe
    ROSHIQ_TIMESTAMP_URL       (необязательно) сервер метки времени, по умолчанию http://timestamp.digicert.com
  Подробности — RELEASING.md.
#>
param(
    [switch]$SkipTests,
    [switch]$FrameworkDependent,
    [switch]$Sign,
    [switch]$KeepReleases
)

# Версия vpk должна совпадать с пакетом Velopack в src\Roshiq.App\Roshiq.App.csproj
$vpkVersion = '1.2.161'

$ErrorActionPreference = 'Continue'  # ошибки отслеживаются по $LASTEXITCODE
Set-Location -Path $PSScriptRoot
# Сообщения dotnet на английском — иначе кириллица в build.log превращается в кракозябры
$env:DOTNET_CLI_UI_LANGUAGE = 'en'
[Console]::OutputEncoding = [System.Text.Encoding]::UTF8
$log = Join-Path $PSScriptRoot 'build.log'
"=== ROSHIQ build $(Get-Date -Format s) ===" | Out-File $log -Encoding utf8

function Step($name, [scriptblock]$action) {
    Write-Host ""
    Write-Host "==> $name" -ForegroundColor Magenta
    "==> $name" | Out-File $log -Append -Encoding utf8
    & $action 2>&1 | Tee-Object -FilePath $log -Append
    if ($LASTEXITCODE -ne 0) {
        Write-Host "ОШИБКА на шаге: $name (подробности в build.log)" -ForegroundColor Red
        exit $LASTEXITCODE
    }
}

# 1. Проверка .NET SDK
$dotnet = Get-Command dotnet -ErrorAction SilentlyContinue
if (-not $dotnet) {
    Write-Host ".NET SDK не найден. Установите .NET 8 SDK: https://dotnet.microsoft.com/download/dotnet/8.0" -ForegroundColor Red
    exit 1
}
$sdks = & dotnet --list-sdks
if (-not ($sdks | Where-Object { $_ -match '^(8|9|10)\.' })) {
    Write-Host "Нужен .NET SDK 8.0 или новее. Найдено:`n$sdks" -ForegroundColor Red
    exit 1
}
Write-Host "SDK: $(($sdks | Select-Object -Last 1))"

# Версия берётся из Directory.Build.props — менять её нужно только там
$version = ([xml](Get-Content (Join-Path $PSScriptRoot 'Directory.Build.props') -Raw)).Project.PropertyGroup.Version | Select-Object -First 1
if (-not $version) { Write-Host "Не найдена <Version> в Directory.Build.props" -ForegroundColor Red; exit 1 }
Write-Host "Версия: $version"

# ---------- Подпись ----------
function Find-SignTool {
    if ($env:ROSHIQ_SIGNTOOL -and (Test-Path $env:ROSHIQ_SIGNTOOL)) { return $env:ROSHIQ_SIGNTOOL }
    $cmd = Get-Command signtool.exe -ErrorAction SilentlyContinue
    if ($cmd) { return $cmd.Source }
    $kits = @("${env:ProgramFiles(x86)}\Windows Kits\10\bin", "$env:ProgramFiles\Windows Kits\10\bin") | Where-Object { Test-Path $_ }
    foreach ($k in $kits) {
        $found = Get-ChildItem -Path $k -Filter signtool.exe -Recurse -ErrorAction SilentlyContinue |
            Where-Object { $_.FullName -match '\\x64\\' } | Sort-Object FullName -Descending | Select-Object -First 1
        if ($found) { return $found.FullName }
    }
    return $null
}

$signArgs = $null
if ($env:ROSHIQ_SIGN_THUMBPRINT) {
    $signArgs = @('/sha1', ($env:ROSHIQ_SIGN_THUMBPRINT -replace '\s', ''))
} elseif ($env:ROSHIQ_SIGN_PFX) {
    if (-not (Test-Path $env:ROSHIQ_SIGN_PFX)) { Write-Host "Файл сертификата не найден: $env:ROSHIQ_SIGN_PFX" -ForegroundColor Red; exit 1 }
    $signArgs = @('/f', $env:ROSHIQ_SIGN_PFX)
    if ($env:ROSHIQ_SIGN_PFX_PASSWORD) { $signArgs += @('/p', $env:ROSHIQ_SIGN_PFX_PASSWORD) }
}
$signtool = $null
if ($signArgs) {
    $signtool = Find-SignTool
    if (-not $signtool) {
        Write-Host "signtool.exe не найден. Установите Windows SDK (компонент «Signing Tools»): https://developer.microsoft.com/windows/downloads/windows-sdk/" -ForegroundColor Red
        exit 1
    }
    Write-Host "Подпись: включена ($signtool)"
} elseif ($Sign) {
    Write-Host "Указан -Sign, но сертификат не настроен (ROSHIQ_SIGN_THUMBPRINT или ROSHIQ_SIGN_PFX). См. RELEASING.md" -ForegroundColor Red
    exit 1
} else {
    Write-Host "Подпись: выключена (сертификат не настроен)" -ForegroundColor Yellow
}
$timestamp = if ($env:ROSHIQ_TIMESTAMP_URL) { $env:ROSHIQ_TIMESTAMP_URL } else { 'http://timestamp.digicert.com' }

function Sign-File($path) {
    & $signtool sign /fd sha256 /tr $timestamp /td sha256 /d "ROSHIQ" @signArgs $path
    if ($LASTEXITCODE -ne 0) { return }
    & $signtool verify /pa /q $path
}

# Иконки предметов встраиваются в программу; без интернета шаг просто пропускается
Write-Host ""
Write-Host "==> Иконки предметов" -ForegroundColor Magenta
try { & (Join-Path $PSScriptRoot 'tools\fetch-item-icons.ps1') 2>&1 | Tee-Object -FilePath $log -Append }
catch { Write-Host "Иконки не обновлены: $($_.Exception.Message)" -ForegroundColor Yellow }
$global:LASTEXITCODE = 0
# Портреты героев для интерфейса (тоже картинки Valve — в репозиторий не кладём)
Write-Host ""
Write-Host "==> Портреты героев" -ForegroundColor Magenta
try { & (Join-Path $PSScriptRoot 'tools\fetch-hero-art.ps1') 2>&1 | Tee-Object -FilePath $log -Append }
catch { Write-Host "Портреты не обновлены: $($_.Exception.Message)" -ForegroundColor Yellow }
$global:LASTEXITCODE = 0

# ffmpeg для клипов встраивается в программу (игрокам ничего не нужно докачивать). Без него сборку не продолжаем
Step "ffmpeg для клипов" { & (Join-Path $PSScriptRoot 'tools\fetch-ffmpeg.ps1') }

Step "Восстановление пакетов" { dotnet restore Roshiq.sln }
Step "Сборка (Release)" { dotnet build Roshiq.sln -c Release --no-restore }

if (-not $SkipTests) {
    Step "Тесты" { dotnet test tests/Roshiq.Tests/Roshiq.Tests.csproj -c Release --no-build --logger "console;verbosity=normal" }
}

$dist = Join-Path $PSScriptRoot 'dist\Roshiq'
if (Test-Path $dist) { Remove-Item $dist -Recurse -Force }

# Обычная папка, а не single-file: Velopack сам упакует её в один пакет, а дельта-обновление
# скачивает только изменившиеся файлы (у single-file меняется весь exe целиком).
if ($FrameworkDependent) {
    Step "Публикация (нужен .NET 8 Desktop Runtime — его поставит установщик)" {
        dotnet publish src/Roshiq.App/Roshiq.App.csproj -c Release -r win-x64 --self-contained false -o $dist
    }
} else {
    Step "Публикация (win-x64, .NET внутри)" {
        dotnet publish src/Roshiq.App/Roshiq.App.csproj -c Release -r win-x64 --self-contained true -o $dist
    }
}
Write-Host "Программа: $dist\Roshiq.exe" -ForegroundColor Green

# ---------- Velopack ----------
$distRoot = Join-Path $PSScriptRoot 'dist'
$releases = Join-Path $distRoot 'velopack'
if (-not $KeepReleases -and (Test-Path $releases)) { Remove-Item $releases -Recurse -Force }
New-Item -ItemType Directory -Force -Path $releases | Out-Null

$vpk = Get-Command vpk -ErrorAction SilentlyContinue
if (-not $vpk) {
    Write-Host "vpk не найден — устанавливаю Velopack CLI $vpkVersion" -ForegroundColor Yellow
    & dotnet tool install -g vpk --version $vpkVersion 2>&1 | Tee-Object -FilePath $log -Append
    $env:PATH = "$env:PATH;$env:USERPROFILE\.dotnet\tools"
    $vpk = Get-Command vpk -ErrorAction SilentlyContinue
}
if (-not $vpk) {
    Write-Host "vpk не установился. Установите вручную: dotnet tool install -g vpk --version $vpkVersion" -ForegroundColor Red
    Write-Host "Можно запускать dist\Roshiq\Roshiq.exe без установки." -ForegroundColor Yellow
    exit 1
}

$packArgs = @('pack', '--packId', 'Roshiq', '--packVersion', $version, '--packDir', $dist, '--mainExe', 'Roshiq.exe',
    '--packTitle', 'ROSHIQ', '--packAuthors', 'ROSHIQ', '--icon', (Join-Path $PSScriptRoot 'src\Roshiq.App\Assets\roshiq.ico'),
    '--outputDir', $releases)
if ($FrameworkDependent) { $packArgs += @('--framework', 'net8.0-x64-desktop') }
if ($signArgs) {
    # Velopack подписывает Roshiq.exe, свои файлы и установщик тем же сертификатом
    $quotedSign = ($signArgs | ForEach-Object { if ($_ -match '[\s"]') { '"' + $_ + '"' } else { $_ } }) -join ' '
    $packArgs += @('--signParams', "/fd sha256 /tr $timestamp /td sha256 /d ROSHIQ $quotedSign")
}
Step "Пакет Velopack $version" { & vpk @packArgs }

$veloSetup = Get-ChildItem $releases -Filter '*-Setup.exe' | Select-Object -First 1
$veloPortable = Get-ChildItem $releases -Filter '*-Portable.zip' | Select-Object -First 1
if (-not $veloSetup -or -not $veloPortable) {
    Write-Host "В $releases нет Setup.exe или Portable.zip от Velopack" -ForegroundColor Red
    exit 1
}

# Переносная версия под прежним именем (сайт и README ссылаются на Roshiq-Portable-*.zip)
$portable = Join-Path $distRoot "Roshiq-Portable-$version.zip"
Copy-Item $veloPortable.FullName $portable -Force
Write-Host "Переносная версия: $portable" -ForegroundColor Green

# Переходный установщик (Inno Setup): старые версии ROSHIQ обновляются именно им
function Find-Iscc {
    $cmd = Get-Command ISCC.exe -ErrorAction SilentlyContinue
    if ($cmd) { return $cmd.Source }
    $candidates = @()
    foreach ($v in '6', '7') {
        $candidates += "${env:ProgramFiles(x86)}\Inno Setup $v\ISCC.exe", "$env:ProgramFiles\Inno Setup $v\ISCC.exe",
            "$env:LOCALAPPDATA\Programs\Inno Setup $v\ISCC.exe"
    }
    # Путь из реестра (установка в нестандартную папку)
    $keys = 'HKLM:\SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall\Inno Setup*',
            'HKLM:\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\Inno Setup*',
            'HKCU:\SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\Inno Setup*'
    foreach ($k in $keys) {
        Get-ItemProperty $k -ErrorAction SilentlyContinue | ForEach-Object {
            if ($_.InstallLocation) { $candidates += (Join-Path $_.InstallLocation 'ISCC.exe') }
        }
    }
    # Установка в корень любого диска, например D:\Inno Setup 7
    foreach ($d in (Get-PSDrive -PSProvider FileSystem -ErrorAction SilentlyContinue)) {
        foreach ($v in '6', '7') { $candidates += (Join-Path $d.Root "Inno Setup $v\ISCC.exe") }
    }
    return $candidates | Where-Object { $_ -and (Test-Path $_) } | Select-Object -First 1
}
$iscc = Find-Iscc
if ($iscc) { Write-Host "Inno Setup: $iscc" }

$setup = Join-Path $distRoot "Roshiq-Setup-$version.exe"
if ($iscc) {
    $isccArgs = @("/DAppVersion=$version", "/DVeloSetup=$($veloSetup.FullName)")
    if ($signArgs) {
        # Inno Setup сам подписывает установщик этой командой ($f — файл, $q — кавычка)
        $quoted = ($signArgs | ForEach-Object { if ($_ -match '[\s"]') { '$q' + $_ + '$q' } else { $_ } }) -join ' '
        $isccArgs += @('/DSign', "/Sroshiq=`$q$signtool`$q sign /fd sha256 /tr $timestamp /td sha256 /d `$qROSHIQ`$q $quoted `$f")
    }
    if (Test-Path $setup) { Remove-Item $setup -Force }
    Step "Переходный установщик (Inno Setup)" { & $iscc @isccArgs "installer\Roshiq.iss" }
    if ($signArgs) { Step "Проверка подписи установщика" { & $signtool verify /pa /q $setup } }
    Write-Host "Установщик: $setup" -ForegroundColor Green
} else {
    # без Inno Setup установщиком служит сам Setup.exe от Velopack (старые версии ROSHIQ им обновиться не смогут)
    Copy-Item $veloSetup.FullName $setup -Force
    Write-Host "Inno Setup не найден — Roshiq-Setup-$version.exe = установщик Velopack без перехода со старых версий. Скачать Inno Setup: https://jrsoftware.org/isdl.php" -ForegroundColor Yellow
}

# Контрольные суммы: программа сверяет с ними скачанное обновление
$sums = Join-Path $distRoot 'SHA256SUMS.txt'
$files = @($setup, $portable) | Where-Object { Test-Path $_ }
($files | ForEach-Object { "{0}  {1}" -f (Get-FileHash $_ -Algorithm SHA256).Hash.ToLowerInvariant(), (Split-Path $_ -Leaf) }) |
    Out-File $sums -Encoding ascii
Write-Host "Контрольные суммы: $sums" -ForegroundColor Green

Write-Host ""
Write-Host "Готово." -ForegroundColor Green
