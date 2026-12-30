$ErrorActionPreference = "Stop"

$root = Split-Path -Parent $PSScriptRoot
$publish = Join-Path $root "publish\win-x64"
$installDir = Join-Path $env:LOCALAPPDATA "ChargeBar"
$exe = Join-Path $installDir "ChargeBar.exe"

Write-Host "Сборка ChargeBar..."
dotnet publish (Join-Path $root "src\ChargeBar\ChargeBar.csproj") -c Release -r win-x64 --self-contained true -o $publish

New-Item -ItemType Directory -Force -Path $installDir | Out-Null
Copy-Item -Path (Join-Path $publish "*") -Destination $installDir -Recurse -Force

$runKey = "HKCU:\Software\Microsoft\Windows\CurrentVersion\Run"
New-ItemProperty -Path $runKey -Name "ChargeBar" -Value "`"$exe`"" -PropertyType String -Force | Out-Null

Start-Process $exe

Write-Host "Установлено: $exe"
Write-Host "Настройки: $(Join-Path $env:APPDATA 'ChargeBar\settings.json')"
Write-Host "Индикатор появится на панели задач сразу после погоды."
