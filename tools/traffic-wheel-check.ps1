# All four wheels of every traffic car on the road, at every distance, in the RUNNING game (TrafficWheelCheck).
# Hidden and silent. Passes on the stance (2026-12-23), FAILS on PC138B's level body (-Arms old).
#
#   powershell -ExecutionPolicy Bypass -File tools/traffic-wheel-check.ps1 [-Venues MtMitchell,BeechGap] [-Arms old,new] [-Out folder]
#
param([string]$Venues = "GillespieGap", [string]$Arms = "new", [int]$Seconds = 60, [string]$Out = "", [int]$MaxMinutes = 25)
$ErrorActionPreference = "Stop"
$proj = if ($env:PSX_SANDBOX) { $env:PSX_SANDBOX } else { "C:\Users\mcgee\PSXBuild" }
$src  = Split-Path -Parent $PSScriptRoot
. "$PSScriptRoot\unity-wait.ps1"
foreach ($d in @("Assets\PSXRacing\Scripts", "Assets\PSXRacing\Editor")) { robocopy "$src\$d" "$proj\$d" /E /NFL /NDL /NJH /NJS /NP /MT:8 /R:1 /W:1 | Out-Null }
Remove-Item "$proj\PSXRacing_traffic_wheels.txt" -ErrorAction SilentlyContinue
$env:PSX_TWC_VENUES = $Venues; $env:PSX_TWC_ARMS = $Arms; $env:PSX_TWC_SECONDS = "$Seconds"; $env:PSX_TWC_OUT = $Out
$env:PSX_NODRAW = '0'   # without the card this runner blinds the cameras itself (and measures from the camera, last of all)
Invoke-UnityJob -Card pictures -Log "$proj\trafficwheels.log" -MaxMinutes $MaxMinutes -UnityArgs @(
    "-batchmode","-projectPath",$proj,"-executeMethod","PSXRacing.EditorTools.TrafficWheelCheck.Run",
    "-logFile","$proj\trafficwheels.log","-accept-apiupdate","-psx-mute") | Out-Null
$env:PSX_NODRAW = $null
Select-String -Path "$proj\trafficwheels.log" -Pattern "error CS" | Select-Object -First 15 | ForEach-Object { $_.Line }
if (Test-Path "$proj\PSXRacing_traffic_wheels.txt") {
    $report = Get-Content "$proj\PSXRacing_traffic_wheels.txt"; $report
    if ($report -match "FAIL" -or $report -notmatch "FOUR WHEELS ON THE ROAD") { exit 1 }
    exit 0
}
"NO REPORT - the run threw. Tail of trafficwheels.log:"
Get-Content "$proj\trafficwheels.log" -Tail 40
exit 1
