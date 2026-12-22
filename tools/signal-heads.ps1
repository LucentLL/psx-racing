# LIGHTS 12-21: the owner's signal heads (SM_SignalHead3_A, SM_SignalHeadPed_A) into a Unity project, for Scripts/SignalHeads.cs.
# Writes four plain files to <Dest>\Assets\PSXRacing\Resources\CityProps\ (gitignored: the art is his):
#   signalhead3_geo.bytes, signalhead3_col.png, signalheadped_geo.bytes, signalheadped_col.png
# No Unity run: the project's next start (or the player build's own) imports them. Run it BEFORE the player build.
# The delivery is read from tools\street-props.ps1's staging folder (its Blender step must have run once: it has, 12-17).
# Pure ASCII. Usage: powershell -NoProfile -ExecutionPolicy Bypass -File tools\signal-heads.ps1 -Dest <project>
param(
    [Parameter(Mandatory = $true)][string]$Dest,
    [string]$Stage = "C:\Users\mcgee\PSXWork\streetprops_fbx",
    [string]$Python = "C:\Users\mcgee\AppData\Local\Programs\Python\Python314\python.exe"
)
$ErrorActionPreference = "Stop"
if (-not (Test-Path "$Dest\Assets\PSXRacing\Resources")) { Write-Host "FAILED no Unity project at $Dest"; exit 1 }
foreach ($n in "SM_SignalHead3_A", "SM_SignalHeadPed_A") {
    if (-not (Test-Path "$Stage\$n.obj")) { Write-Host "FAILED no $Stage\$n.obj (run tools\street-props.ps1 -Dest $Dest first)"; exit 1 }
}
& $Python (Join-Path $PSScriptRoot "city\signal_heads.py") $Stage $Dest
if ($LASTEXITCODE -ne 0) { Write-Host "FAILED signal_heads.py $LASTEXITCODE"; exit 1 }
$have = @("signalhead3_geo.bytes", "signalhead3_col.png", "signalheadped_geo.bytes", "signalheadped_col.png" | Where-Object { Test-Path "$Dest\Assets\PSXRacing\Resources\CityProps\$_" }).Count
Write-Host ("OK signal heads staged: {0} of 4 files in {1}" -f $have, "$Dest\Assets\PSXRacing\Resources\CityProps")
if ($have -ne 4) { exit 1 }
