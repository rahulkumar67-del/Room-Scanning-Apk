# Builds the Quest APK headlessly.
#   .\Tools\build-apk.ps1
$ErrorActionPreference = "Stop"
$unity = "C:\Program Files\Unity\Hub\Editor\6000.0.68f1\Editor\Unity.exe"
$proj  = (Resolve-Path "$PSScriptRoot\..").Path
$log   = Join-Path $proj "Logs\apk-build.log"

New-Item -ItemType Directory -Force (Split-Path $log) | Out-Null
Write-Host "Building Quest APK. This takes a while on a cold IL2CPP cache."
Write-Host "Log: $log"

& $unity -projectPath $proj -batchmode -nographics -silent-crashes `
    -executeMethod Arena.EditorTools.ArenaBuild.Android -logFile $log

if ($LASTEXITCODE -ne 0) {
    Write-Host "Build failed. Compiler errors:" -ForegroundColor Red
    Select-String -Path $log -Pattern "error CS" | Select-Object -First 20
    exit 1
}
Select-String -Path $log -Pattern "\[Arena\] Build"
