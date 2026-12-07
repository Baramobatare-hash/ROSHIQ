<#
  Манифесты winget для ROSHIQ (пакет Baramobatare.ROSHIQ, команда: winget install roshiq).
  Вызывается из release.yml после выпуска и из winget.yml (вручную). Можно запустить и локально:
    ./winget/make-manifests.ps1 -Version 0.36.0
  Без -Sha256 скрипт сам скачает SHA256SUMS.txt из релиза. Результат — папка manifests\b\Baramobatare\ROSHIQ\<версия>
  в той же раскладке, что в репозитории microsoft/winget-pkgs; её отправляет wingetcreate submit.
#>
param(
    [Parameter(Mandatory)][string]$Version,
    [string]$Sha256,
    [string]$ReleaseDate = (Get-Date -Format 'yyyy-MM-dd'),
    [string]$Repo = 'Baramobatare-hash/ROSHIQ',
    [string]$OutRoot = (Join-Path $PSScriptRoot 'out')
)
$ErrorActionPreference = 'Stop'
$id = 'Baramobatare.ROSHIQ'
$file = "Roshiq-Setup-$Version.exe"
$url = "https://github.com/$Repo/releases/download/v$Version/$file"

if (-not $Sha256) {
    $sums = (Invoke-WebRequest "https://github.com/$Repo/releases/download/v$Version/SHA256SUMS.txt" -UseBasicParsing).Content
    if ($sums -is [byte[]]) { $sums = [Text.Encoding]::UTF8.GetString($sums) }
    $line = ($sums -split "`n") | Where-Object { $_ -match [regex]::Escape($file) } | Select-Object -First 1
    if (-not $line -or $line -notmatch '([0-9a-fA-F]{64})') { throw "В SHA256SUMS.txt нет строки для $file" }
    $Sha256 = $Matches[1]
}
$Sha256 = $Sha256.ToUpperInvariant()

$dir = Join-Path $OutRoot "manifests\b\Baramobatare\ROSHIQ\$Version"
New-Item -ItemType Directory -Force -Path $dir | Out-Null
$schema = '1.6.0'
$head = "# Created by ROSHIQ release workflow (winget/make-manifests.ps1)`n"

$version = @"
${head}# yaml-language-server: `$schema=https://aka.ms/winget-manifest.version.$schema.schema.json
PackageIdentifier: $id
PackageVersion: $Version
DefaultLocale: en-US
ManifestType: version
ManifestVersion: $schema
"@

# Установщик — переходный Roshiq-Setup (Inno Setup), внутри — установщик Velopack. Inno сам ничего не регистрирует
# (Uninstallable=no), программу в «Приложениях» регистрирует Velopack под кодом Roshiq — поэтому тип exe и
# AppsAndFeaturesEntries, а не inno.
$installer = @"
${head}# yaml-language-server: `$schema=https://aka.ms/winget-manifest.installer.$schema.schema.json
PackageIdentifier: $id
PackageVersion: $Version
MinimumOSVersion: 10.0.17763.0
InstallerType: exe
Scope: user
InstallModes:
- interactive
- silent
- silentWithProgress
InstallerSwitches:
  Silent: /VERYSILENT /SUPPRESSMSGBOXES /NORESTART
  SilentWithProgress: /SILENT /SUPPRESSMSGBOXES /NORESTART
UpgradeBehavior: install
ReleaseDate: $ReleaseDate
AppsAndFeaturesEntries:
- DisplayName: ROSHIQ
  Publisher: ROSHIQ
  ProductCode: Roshiq
Installers:
- Architecture: x64
  InstallerUrl: $url
  InstallerSha256: $Sha256
ManifestType: installer
ManifestVersion: $schema
"@

$en = @"
${head}# yaml-language-server: `$schema=https://aka.ms/winget-manifest.defaultLocale.$schema.schema.json
PackageIdentifier: $id
PackageVersion: $Version
PackageLocale: en-US
Publisher: ROSHIQ
PublisherUrl: https://github.com/Baramobatare-hash
PublisherSupportUrl: https://github.com/$Repo/issues
PackageName: ROSHIQ
PackageUrl: https://baramobatare-hash.github.io/ROSHIQ/?lang=en
License: MIT
LicenseUrl: https://github.com/$Repo/blob/main/LICENSE
Copyright: ROSHIQ contributors
ShortDescription: Free Dota 2 assistant — in-game tips, draft help and an AI coach after the match.
Description: |-
  ROSHIQ is a free, open-source Dota 2 assistant for Windows. It shows short tips over the game
  (no TP, falling behind on last hits, short on buyback), helps with the draft and item builds by position,
  and after the match finds the mistake that cost the most and gives one goal for the next game.
  Data comes through Game State Integration, Dota 2's own interface: no game memory reading, no input.
  Not affiliated with Valve.
Moniker: roshiq
Tags:
- dota
- dota2
- overlay
- coach
- gaming
ReleaseNotesUrl: https://github.com/$Repo/releases/tag/v$Version
Documentations:
- DocumentLabel: Help
  DocumentUrl: https://baramobatare-hash.github.io/ROSHIQ/help.html?lang=en
ManifestType: defaultLocale
ManifestVersion: $schema
"@

$ru = @"
${head}# yaml-language-server: `$schema=https://aka.ms/winget-manifest.locale.$schema.schema.json
PackageIdentifier: $id
PackageVersion: $Version
PackageLocale: ru-RU
Publisher: ROSHIQ
PackageName: ROSHIQ
PackageUrl: https://baramobatare-hash.github.io/ROSHIQ/
License: MIT
ShortDescription: Бесплатный помощник для Dota 2 — подсказки в матче, драфт и ИИ-тренер после игры.
Description: |-
  ROSHIQ — бесплатная программа для Dota 2 с открытым кодом. Подсказывает поверх игры
  (нет ТП, отстаёте по добиваниям, не хватает на выкуп), помогает с драфтом и сборками по позициям,
  а после матча находит ошибку, которая стоила дороже всего, и даёт одну цель на следующую игру.
  Данные — через Game State Integration, интерфейс самой Dota 2: без чтения памяти игры и без нажатий.
  Не связана с Valve.
Tags:
- dota
- dota2
- оверлей
- тренер
ReleaseNotesUrl: https://github.com/$Repo/releases/tag/v$Version
ManifestType: locale
ManifestVersion: $schema
"@

$utf8 = New-Object System.Text.UTF8Encoding($false)
[IO.File]::WriteAllText((Join-Path $dir "$id.yaml"), $version.Replace("`r`n", "`n"), $utf8)
[IO.File]::WriteAllText((Join-Path $dir "$id.installer.yaml"), $installer.Replace("`r`n", "`n"), $utf8)
[IO.File]::WriteAllText((Join-Path $dir "$id.locale.en-US.yaml"), $en.Replace("`r`n", "`n"), $utf8)
[IO.File]::WriteAllText((Join-Path $dir "$id.locale.ru-RU.yaml"), $ru.Replace("`r`n", "`n"), $utf8)
Write-Host "winget: манифесты $Version → $dir"
$dir
