# RACE-FLOW round 2 (2026-12-13): THE THREE FAULTS MEASURED IN A BUILT GAME, OLD | NEW from one exe.
#
#   powershell -ExecutionPolicy Bypass -File tools\raceflow-built-check.ps1 -N 115 -Out <folder> [-Stage CltC7] [-Hour Night] [-Rivals 7]
#
# Runs C:\Users\mcgee\PSXRelease\Win64_PC<N>\PSXRacing.exe twice, hidden, batch mode and silent (the build mutes a
# batch run: "[MasterOut] test run: the sound is muted"), as a perf tour's race start with the new start asked for
# (PSX_RACEFLOW=1: a batch run keeps the old start otherwise) and the probe on (PSX_RACEFLOW_PROBE, RaceFlowProbe):
#   OLD  PSX_RACEFLOW2=0  the start as PC113 had it
#   NEW  (default)        round 2
# and prints each run's raceflow_probe_<old|new>.txt: the picture difference between frames at +0, 0.5, 1, 2, 4 s
# from the overview's lens and from the racing camera (cars masked), the master level behind the loading screen,
# the tiles whose trees were still cards at the lift, the wait at the head of the replay's recording.
# The exe must carry round 2 (RaceFlowProbe): PC113 / PC114 do not. For those, -AsBuilt runs the start once as the
# build has it and prints its [RaceFlow] lines and the mesh trees' own trace (ctrees_trace.csv) instead.
#
# NEVER while the owner's game (a PSXRacing.exe with no -batchmode) or another test run is going: it waits for both,
# at most -WaitMin minutes, then says NOT RUN and exits 3.
param([Parameter(Mandatory = $true)][int]$N, [Parameter(Mandatory = $true)][string]$Out, [string]$Stage = "CltC7", [string]$Hour = "Night",
      [int]$Rivals = 7, [int]$WaitMin = 45, [int]$MaxMin = 8, [switch]$AsBuilt)
$ErrorActionPreference = "Continue"
$exe = "C:\Users\mcgee\PSXRelease\Win64_PC$N\PSXRacing.exe"
function P([string]$t) { Write-Host ("{0:HH:mm:ss} {1}" -f (Get-Date), $t) }
if ($N -lt 70) { P "PC$N is older than PC70: not run"; exit 2 }
if (-not (Test-Path $exe)) { P "NO EXE $exe"; exit 2 }
New-Item -ItemType Directory -Force $Out | Out-Null
# busy = any PSXRacing.exe (the owner's game or a test run: one save file), or a smoke between two of its tours
function Busy {
    if (@(Get-CimInstance Win32_Process -Filter "Name='PSXRacing.exe'").Count -gt 0) { return $true }
    @(Get-CimInstance Win32_Process -Filter "Name='powershell.exe'" | Where-Object { $_.CommandLine -match "smoke_any" }).Count -gt 0
}
function Wait-Clear {
    $t0 = Get-Date
    while (Busy) {
        if (((Get-Date) - $t0).TotalMinutes -gt $WaitMin) { return $false }
        Start-Sleep -Seconds 6
    }
    Start-Sleep -Seconds 6
    return -not (Busy)
}
$query = "stage=$Stage&field=1&rivals=$Rivals&traffic=1&hour=$Hour&weather=Clear&day=152&secs=20&view=chase"
$runs = if ($AsBuilt) { @(@{ Tag = "asbuilt"; R2 = "" }) } else { @(@{ Tag = "old"; R2 = "0" }, @{ Tag = "new"; R2 = "" }) }
. "$PSScriptRoot\card-lock.ps1"
Assert-PSXCard   # a built game draws on the card even hidden: the card lock, or nothing starts
$code = 0
foreach ($r in $runs) {
    if (-not (Wait-Clear)) { P ("NOT RUN (" + $r.Tag + "): a PSXRacing.exe was still running after $WaitMin min"); exit 3 }
    $env:PSX_INJURY = "0"; $env:PSX_FAULT_FAIL = "0"
    $env:PSX_RACEFLOW = "1"
    if ($AsBuilt) { Remove-Item Env:PSX_RACEFLOW_PROBE -ErrorAction SilentlyContinue } else { $env:PSX_RACEFLOW_PROBE = $Out }
    if ($r.R2) { $env:PSX_RACEFLOW2 = $r.R2 } else { Remove-Item Env:PSX_RACEFLOW2 -ErrorAction SilentlyContinue }
    $tag = "rf2_" + $r.Tag
    $log = "$Out\${tag}_player.log"
    # the mesh trees' own per-frame trace (frame,time,dt_ms,fit_ms,fills,jobs,...,car_x,car_z,...): jobs after the lift = tiles still cards
    $env:PSX_CT_TRACE = "$Out\ctrees_trace_" + $r.Tag + ".csv"
    P ("PC$N " + $r.Tag + ": " + $query)
    if (-not (Enter-PSXCard "raceflow-built-check" "PC$N")) { Assert-PSXCard; exit 2 }
    try {
    $p = Start-Process -FilePath $exe -PassThru -ArgumentList @("-batchmode", "-perftour", ('"' + $query + "&tag=$tag" + '"'), "-perfout", ('"' + $Out + '"'), "-logFile", ('"' + $log + '"'))
    if (-not $p.WaitForExit($MaxMin * 60000)) { $p.Kill(); P ("KILLED " + $r.Tag + " after $MaxMin min"); $code = 5 }
    } finally { Exit-PSXCard "raceflow-built-check" }
    $mute = @(Select-String -LiteralPath $log -Pattern "\[MasterOut\] test run: the sound is muted").Count
    $exc = @(Select-String -LiteralPath $log -Pattern "Exception").Count
    P ("PC$N " + $r.Tag + " done: muted line " + $mute + ", exceptions " + $exc)
    if ($mute -lt 1) { P "NO MUTE LINE"; $code = 1 }
    Select-String -LiteralPath $log -Pattern "^\[RaceFlow\]|^\[Replay\] recording|^\[CityWorld\] course preload" | ForEach-Object { "   " + $_.Line.Substring(0, [Math]::Min(230, $_.Line.Length)) }
    if (-not $AsBuilt) {
        $rep = "$Out\raceflow_probe_" + $r.Tag + ".txt"
        if (Test-Path $rep) { Get-Content $rep | ForEach-Object { "   " + $_ } } else { P ("NO PROBE REPORT " + $rep + " (does this exe carry round 2?)"); $code = 1 }
    } else {
        $tr = "$Out\ctrees_trace_" + $r.Tag + ".csv"
        if (Test-Path $tr) { P ("mesh trees' trace: " + $tr + " (" + (Get-Content $tr | Measure-Object -Line).Lines + " frames)") } else { P "no mesh trees' trace (cards only on this run?)" }
    }
}
Remove-Item Env:PSX_RACEFLOW, Env:PSX_RACEFLOW2, Env:PSX_RACEFLOW_PROBE, Env:PSX_CT_TRACE -ErrorAction SilentlyContinue
exit $code
