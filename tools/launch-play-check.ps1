# The standing start in the RUNNING game (LaunchPlayCheck): a grid of eight with
# the pedals live before GO (the player on a virtual keyboard), the old start
# beside it, and six cars over a standing quarter from idle, low, right and too
# high revs against the old start. PSX_LAUNCH_PART=grid or strip runs one half.
# Exit 0 = all hold.
#
#   powershell -ExecutionPolicy Bypass -File tools/launch-play-check.ps1 -NoWatch
#
param([switch]$NoWatch, [int]$MaxMinutes = 30)
$ErrorActionPreference = "Stop"
$proj = if ($env:PSX_SANDBOX) { $env:PSX_SANDBOX } else { "C:\Users\mcgee\PSXBuild" }
$src  = Split-Path -Parent $PSScriptRoot
. "$PSScriptRoot\unity-wait.ps1"

foreach ($d in @("Assets\PSXRacing\Scripts", "Assets\PSXRacing\Editor")) {
    robocopy "$src\$d" "$proj\$d" /E /NFL /NDL /NJH /NJS /NP /MT:8 /R:1 /W:1 | Out-Null
}
Copy-Item "$src\Assets\PSXRacing\Resources\rg2_cars.json" "$proj\Assets\PSXRacing\Resources\rg2_cars.json" -Force

# A stale report certifies the previous run as convincingly as a fresh one.
Remove-Item "$proj\PSXRacing_launch_play_check.txt" -ErrorAction SilentlyContinue

# NO -quit: it enters play mode and exits itself when it is done.
# Watched by default: a visible editor plays the test in front of you.
# -NoWatch (or $env:PSX_WATCH='0') runs it hidden; -MaxMinutes raises the
# budget (a cold sandbox imports for an hour). See tools\unity-wait.ps1.
Invoke-UnityJob -Watch:(Test-PSXWatch -NoWatch:$NoWatch) -Log "$proj\launchplay.log" -MaxMinutes $MaxMinutes -UnityArgs @(
    "-batchmode","-nographics","-projectPath",$proj,
    "-executeMethod","PSXRacing.EditorTools.LaunchPlayCheck.Run",
    "-logFile","$proj\launchplay.log","-accept-apiupdate","-job-worker-count","4") | Out-Null

Select-String -Path "$proj\launchplay.log" -Pattern "error CS" | Select-Object -First 15 | ForEach-Object { $_.Line }
if (Test-Path "$proj\PSXRacing_launch_play_check.txt") {
    Get-Content "$proj\PSXRacing_launch_play_check.txt"
    if (Select-String -Path "$proj\PSXRacing_launch_play_check.txt" -Pattern "FAIL" -CaseSensitive -Quiet) { exit 1 }
    exit 0
}
"NO REPORT - the run threw. Tail of launchplay.log:"
Get-Content "$proj\launchplay.log" -Tail 40
exit 1
