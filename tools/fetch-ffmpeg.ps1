<#
  0.45: ffmpeg для клипов встраивается в программу — игрокам ничего не нужно докачивать.
  Скачивает официальную сборку ffmpeg 9.1 для Windows (gyan.dev), проверяет SHA-256 архива
  и кладёт ffmpeg.exe и лицензию в src\Roshiq.App\Assets\ffmpeg\ (в репозиторий не попадает, см. .gitignore).
  build.ps1 вызывает этот скрипт сам. Уже скачанный ffmpeg повторно не качается.
  Без ffmpeg сборка релиза останавливается: клипы без него не работают.
#>
param([switch]$Force)

$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot -Parent
$dir = Join-Path $root 'src\Roshiq.App\Assets\ffmpeg'
$exe = Join-Path $dir 'ffmpeg.exe'
$sha = 'b9bbbb3acece000cbeec994f856649354e52c773807841e78908374b24d658fd'
$sources = @(
    'https://www.gyan.dev/ffmpeg/builds/packages/ffmpeg-9.1-essentials_build.zip',
    'https://github.com/GyanD/codexffmpeg/releases/download/9.1/ffmpeg-9.1-essentials_build.zip',
    'https://www.gyan.dev/ffmpeg/builds/ffmpeg-release-essentials.zip'
)

if ((Test-Path $exe) -and -not $Force) { Write-Host "ffmpeg уже есть: $exe"; exit 0 }
New-Item -ItemType Directory -Force -Path $dir | Out-Null
[Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12
$zip = Join-Path $env:TEMP "roshiq-ffmpeg-$([guid]::NewGuid().ToString('N')).zip"
$ok = $false
foreach ($url in $sources) {
    try {
        Write-Host "Скачиваю $url"
        Invoke-WebRequest -Uri $url -OutFile $zip -UseBasicParsing -TimeoutSec 900
        $h = (Get-FileHash $zip -Algorithm SHA256).Hash
        if ($h -ne $sha) { Write-Host "SHA-256 не совпал ($h) — пробую другой адрес" -ForegroundColor Yellow; continue }
        Add-Type -AssemblyName System.IO.Compression.FileSystem
        $a = [IO.Compression.ZipFile]::OpenRead($zip)
        try {
            foreach ($e in $a.Entries) {
                if ($e.FullName -match '/bin/ffmpeg\.exe$') { [IO.Compression.ZipFileExtensions]::ExtractToFile($e, $exe, $true) }
                elseif ($e.FullName -match '^[^/]+/LICENSE(\.txt)?$') { [IO.Compression.ZipFileExtensions]::ExtractToFile($e, (Join-Path $dir 'LICENSE.txt'), $true) }
            }
        } finally { $a.Dispose() }
        if (Test-Path $exe) { $ok = $true; break }
    } catch {
        Write-Host "Не получилось: $($_.Exception.Message)" -ForegroundColor Yellow
    } finally {
        Remove-Item $zip -ErrorAction SilentlyContinue
    }
}
if (-not $ok) { Write-Host 'ffmpeg не скачан' -ForegroundColor Red; exit 1 }
Write-Host "ffmpeg готов: $exe" -ForegroundColor Green
