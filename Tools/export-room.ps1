# Pulls the room the headset scanned, so it can be replayed in the desktop simulator.
#
# This is the loop that lets wave balance be tuned against a room that actually
# exists rather than only against invented ones: play once on the headset, pull the
# JSON, then point the simulator at it.
$ErrorActionPreference = "Stop"
$adb = "C:\Program Files\Unity\Hub\Editor\6000.0.68f1\Editor\Data\PlaybackEngines\AndroidPlayer\SDK\platform-tools\adb.exe"
$pkg = "com.arena.livingroomarena"
$out = Join-Path (Resolve-Path "$PSScriptRoot\..").Path "Tools\out"

New-Item -ItemType Directory -Force $out | Out-Null
$remote = "/sdcard/Android/data/$pkg/files/scanned-room.json"
$local  = Join-Path $out "scanned-room.json"

& $adb pull $remote $local
if ($LASTEXITCODE -ne 0) {
    Write-Host "Could not pull the room. Run the app on the headset at least once first." -ForegroundColor Yellow
    exit 1
}
Write-Host "Room saved to $local"
Write-Host "Paste its contents into ArenaSimBootstrap > Captured Room Json, set Preset to CapturedJson."
