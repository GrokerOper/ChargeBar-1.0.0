$ErrorActionPreference = "Stop"

$root = Split-Path -Parent $PSScriptRoot
$prebuilt = Join-Path $root "ChargeBar-Windows\ChargeBar.exe"
$installDir = Join-Path $env:LOCALAPPDATA "ChargeBar"
$exe = Join-Path $installDir "ChargeBar.exe"

New-Item -ItemType Directory -Force -Path $installDir | Out-Null

if (Test-Path $prebuilt) {
    Copy-Item -Path $prebuilt -Destination $exe -Force
} else {
    $publish = Join-Path $root "publish\win-x64"
    dotnet publish (Join-Path $root "src\ChargeBar\ChargeBar.csproj") -c Release -r win-x64 --self-contained true -o $publish
    Copy-Item -Path (Join-Path $publish "*") -Destination $installDir -Recurse -Force
}

Start-Process $exe

Write-Host "Готово: $exe"
Write-Host "Настройки: $(Join-Path $env:APPDATA 'ChargeBar\settings.json')"
Write-Host "Индикатор появится на панели задач сразу после погоды."
