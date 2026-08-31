# Installs the APK onto a connected Quest.
# Uses the adb bundled with Unity's Android module, so nothing extra is needed on PATH.
$ErrorActionPreference = "Stop"
$adb = "C:\Program Files\Unity\Hub\Editor\6000.0.68f1\Editor\Data\PlaybackEngines\AndroidPlayer\SDK\platform-tools\adb.exe"
$apk = Join-Path (Resolve-Path "$PSScriptRoot\..").Path "Builds\Android\LivingRoomArena.apk"

if (-not (Test-Path $apk)) { Write-Host "No APK. Run Tools\build-apk.ps1 first." -ForegroundColor Red; exit 1 }

$devices = & $adb devices | Select-Object -Skip 1 | Where-Object { $_ -match "device$" }
if (-not $devices) {
    Write-Host "No headset detected. Check it is plugged in, developer mode is on," -ForegroundColor Yellow
    Write-Host "and that you accepted the USB debugging prompt inside the headset." -ForegroundColor Yellow
    exit 1
}

& $adb install -r $apk
