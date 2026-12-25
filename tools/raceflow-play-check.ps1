# RACE-FLOW (2026-12-13): what is on screen when, at a race's start and a tape's
# start, OLD (RaceFlow off) and NEW. Editor\RaceFlowPlayCheck.cs.
#
#   $env:PSX_SANDBOX = 'C:\Users\mcgee\PSXPerf'
#   powershell -ExecutionPolicy Bypass -File tools\raceflow-play-check.ps1 [-Venue UptownLoop] [-Plans old,new] [-Src <snapshot>] [-Out <folder>]
#
# A PLAY test, hidden and silent (batch mode mutes the game: the log line
# "[MasterOut] test run: the sound is muted"). It never starts while the
# owner's own PSXRacing.exe (one with no -batchmode) is running: it waits once,
# at most 45 minutes, then prints PLAY CHECK NOT RUN and exits 5.
# The venue's scene must be built in the sandbox (the city's four:
# -executeMethod PSXRacing.EditorTools.PSXRacingBuilder.BuildCityScenesOnly, 2 min).
# Takes the sandbox's lock (AGENT_LOCK.txt, the 12-13 rounds' convention: a
# first line starting "free" is free), mirrors ONLY Scripts / Editor / Shaders.
# Reports: PSXRacing_raceflow_check_old.txt / _new.txt; frames: RaceFlowShots\.
# -Profile PC (default): the PC build's profile, the owner's game - a city race's whole course is
#   built before the start (CityWorld.CourseOn). -Profile "" = the phone's: only the ring round the cars.
param([string]$Venue = "UptownLoop", [string[]]$Plans = @("old", "new"), [int]$MaxMinutes = 12,
      [string]$Me = "raceflow", [string]$Src = "", [string]$Out = "", [string]$Profile = "PC")
$env:PSX_PROFILE = $Profile
$ErrorActionPreference = "Stop"
$proj = if ($env:PSX_SANDBOX) { $env:PSX_SANDBOX } else { "C:\Users\mcgee\PSXPerf" }
$from = if ($Src) { $Src } else { Split-Path -Parent $PSScriptRoot }
. "$PSScriptRoot\unity-wait.ps1"
Assert-PSXCard   # reads pixels: the card lock, or nothing starts (tools\card-lock.ps1)
if (-not $env:PSX_BUILD_TARGET) { $env:PSX_BUILD_TARGET = "StandaloneWindows64" }

function Get-OwnersGame { @(Get-CimInstance Win32_Process -Filter "Name='PSXRacing.exe'" -ErrorAction SilentlyContinue | Where-Object { -not ($_.CommandLine -match "-batchmode") }) }
$his = Get-OwnersGame
if ($his.Count -gt 0) {
    "the owner's game is running (pid $($his[0].ProcessId)): waiting, at most 45 min"
    try { Wait-Process -Id $his[0].ProcessId -Timeout 2700 -ErrorAction Stop } catch {}
    if ((Get-OwnersGame).Count -gt 0) { "PLAY CHECK NOT RUN: the owner's game is still running"; exit 5 }
}

$lock = Join-Path $proj "AGENT_LOCK.txt"
function Read-LockLine { try { $l = Get-Content $lock -TotalCount 1 -ErrorAction Stop; if ($null -eq $l) { return "" } return [string]$l } catch { return "free" } }
$stamp = "$Me play check " + (Get-Date -Format s) + " pid $PID"
$w0 = Get-Date
while ($true) {
    if (((Get-Date) - $w0).TotalMinutes -gt 60) { "LOCK: $proj still busy after 60 min ('" + (Read-LockLine) + "')"; exit 3 }
    if ((Read-LockLine).StartsWith("free")) {
        Set-Content -Path $lock -Value $stamp -Encoding ascii
        Start-Sleep -Seconds 5
        if ((Read-LockLine) -eq $stamp) { break }
    }
    Start-Sleep -Seconds 5
}
"LOCK taken: $stamp"
$code = 0
try {
    foreach ($d in @("Assets\PSXRacing\Scripts", "Assets\PSXRacing\Editor", "Assets\PSXRacing\Shaders")) {
        robocopy "$from\$d" "$proj\$d" /MIR /NFL /NDL /NJH /NJS /NP /MT:8 /R:1 /W:1 | Out-Null
    }
    Remove-Item "$proj\RaceFlowShots" -Recurse -Force -ErrorAction SilentlyContinue
    $env:PSX_EDITION = "ALL"
    $env:PSX_RF_VENUE = $Venue
    foreach ($plan in $Plans) {
        if ((Get-OwnersGame).Count -gt 0) { "PLAY CHECK NOT RUN ($plan): the owner's game started"; $code = 5; break }
        $env:PSX_RF_PLAN = $plan
        $report = "$proj\PSXRacing_raceflow_check_$plan.txt"
        Remove-Item $report -ErrorAction SilentlyContinue
        $log = "$proj\raceflow_$plan.log"
        # hidden, WITH a graphics device (it saves frames); no -quit: the check exits the editor itself
        Invoke-UnityJob -Card draws -Log $log -MaxMinutes $MaxMinutes -Project $proj -UnityArgs @(
            "-batchmode","-projectPath",$proj,
            "-executeMethod","PSXRacing.EditorTools.RaceFlowPlayCheck.Run",
            "-logFile",$log,"-accept-apiupdate","-psx-mute") | Out-Null
        Select-String -Path $log -Pattern "error CS" | Select-Object -First 15 | ForEach-Object { $_.Line }
        if (-not (Select-String -Path $log -Pattern "\[MasterOut\] test run: the sound is muted" -Quiet)) { "NO MUTE LINE in $log"; $code = 1 }
        if (Test-Path $report) {
            Get-Content $report
            if (Select-String -Path $report -Pattern "^\s+FAIL " -Quiet) { $code = 1 }
        } else {
            "NO REPORT ($plan) - the run threw. Tail of the log:"
            Get-Content $log -Tail 40
            $code = 1
        }
    }
    if ($Out) {
        New-Item -ItemType Directory -Force $Out | Out-Null
        if (Test-Path "$proj\RaceFlowShots") { robocopy "$proj\RaceFlowShots" "$Out\RaceFlowShots" /MIR /NFL /NDL /NJH /NJS /NP | Out-Null }
        Get-ChildItem "$proj\PSXRacing_raceflow_check_*.txt" -ErrorAction SilentlyContinue | Copy-Item -Destination $Out -Force
    }
}
finally { if ((Read-LockLine) -eq $stamp) { Set-Content -Path $lock -Value ("free (released by $Me " + (Get-Date -Format s) + ")") -Encoding ascii; "LOCK released" } }
exit $code
