# RIVALS OLD AGAINST NEW, eight races, same seeds, one command (airace2, 2026-12-25: "they regularly drive off the road,
# drivers slow, or get stuck behind traffic when they should be more aggressive in a street race").
#
#   $env:PSX_SANDBOX = "<a free sandbox>"; powershell -NoProfile -ExecutionPolicy Bypass -File tools\race-street-check.ps1
#   ... -Read "<folder>"     only the table again, from the folder of a run
#   ... -Arms old,W,E,S,L    one switch at a time (W street racers, E the edge of the road, S side by side, L the race line without its jogs, R put back when clear; street = all five; ...+F the curb and flip rules too, ...@0.84 a field of that skill)
#   ... -Races "TryonSprint:HEAVY:1;MtMitchell:MEDIUM:4"   other races (venue:traffic:seed, or venue:traffic:seed=arm,arm with rules of its own)
#
# Each race is run old then new in ONE hidden editor (tools\race-play-check.ps1 -NoWatch), a field of eight, a clear sky, the
# planned driver error OFF (so every retirement is one nobody planned). Then the table: per race and in all, seconds the
# rivals were held behind traffic, seconds off the gas for traffic (give; follow = with no line round the car),
# lifts with a free road, times every wheel was off the pavement, unplanned retirements -
# and what those must not be bought with: metres driven (the field's mean, the best rival's), contacts, damage, cost.
# The owner's own races stand first, old and new side by side: a run cut off in the middle still answers for them.
# The planned driver error, the old one against the new (PSX_AI_ERRLOOK): every rival makes one, 35 % into the race:
#   ... -Races "BlowingRock:LIGHT:1;LittleSwitzerland:LIGHT:2;TryonSprint:LIGHT:3" -Arms old,M -Errors 0.35
# ... -Errors one@0.3 : one rival makes one, as in a real race, the same car in every arm
# Sixteen races of 240 s: about 60 to 90 minutes. The sandbox needs its scenes built. It takes the sandbox's lock.
param([string]$Races = "UptownLoop:HEAVY:1;BlowingRock:HEAVY:2;LittleSwitzerland:MEDIUM:1;TryonSprint:MEDIUM:2;GillespieGap:MEDIUM:3;IndependenceSprint:HEAVY:3;BlueRidge:MEDIUM:4;LakeLure:LIGHT:5",
      [string]$Arms = "old,street", [int]$Seconds = 240, [double]$TimeScale = 1, [int]$MaxMinutes = 0, [string]$Out = "", [string]$Read = "", [string]$Errors = "", [string]$Skill = "")
$ErrorActionPreference = "Stop"
$inv = [Globalization.CultureInfo]::InvariantCulture

function Show-Table([string]$file) {
    $rows = @(Get-Content $file | Where-Object { $_ -match "^(SUMMARY )?STREET " } | ForEach-Object {
        $h = @{}
        foreach ($m in [regex]::Matches($_, "(\w+)=(\S+)")) { $h[$m.Groups[1].Value] = $m.Groups[2].Value }
        $h })
    if ($rows.Count -eq 0) { "no STREET line in $file"; return }
    $cols = @("heldS", "standS", "standMaxS", "standHimS", "home", "giveS", "followS", "freeLifts", "offRoad", "unplanned", "meanM", "leadM", "trafficHits", "hardTrafficHits", "headOns", "carHits", "playerHits", "playerRammed", "damage", "airborne", "gatheredS", "flashes", "farLines", "step8Ms")
    $fmt = "{0,-20}{1,-8}{2,4} {3,-7}" + (-join (4..27 | ForEach-Object { "{$_,11}" }))
    $fmt -f (@("race", "traffic", "seed", "rules") + @("held s", "STAND s", "longest", "he stands", "home", "give s", "follow s", "free lifts", "off road", "unplanned", "metres", "best m", "traf hits", "...hard", "head-ons", "car hits", "hits him", "..rammed", "damage", "airborne", "gathered", "flashes", "far lines", "ms/step 8"))
    foreach ($r in $rows) { $fmt -f (@($r.venue, $r.traffic, $r.seed, $r.arm) + @($cols | ForEach-Object { $r[$_] })) }
    ""
    # a sum over the races every arm finished: a race one arm lost would count for nothing
    $armsSeen = @($rows | ForEach-Object { $_.arm } | Select-Object -Unique)
    $key = { param($r) "$($r.venue):$($r.traffic):$($r.seed)" }
    $whole = @($rows | Group-Object { & $key $_ } | Where-Object { @($_.Group | ForEach-Object { $_.arm } | Select-Object -Unique).Count -eq $armsSeen.Count } | ForEach-Object { $_.Name })
    foreach ($a in $armsSeen) {
        $mine = @($rows | Where-Object { $_.arm -eq $a -and $whole -contains (& $key $_) })
        $sum = @($cols | ForEach-Object { $c = $_; $t = 0.0; foreach ($r in $mine) { $t += [double]::Parse($r[$c], $inv) }; if ($c -eq "step8Ms") { ($t / [Math]::Max($mine.Count, 1)).ToString("0.000", $inv) } else { $t.ToString("0", $inv) } })
        $fmt -f (@("ALL ($($mine.Count) races)", "", "", $a) + $sum)
    }
}

if ($Read) { Show-Table (Join-Path $Read "PSXRacing_race_matrix.txt"); exit 0 }
if (-not $env:PSX_SANDBOX -or -not (Test-Path "$env:PSX_SANDBOX\Assets\PSXRacing")) { throw "set PSX_SANDBOX to a free sandbox first" }
$proj = $env:PSX_SANDBOX
if (-not $Out) { $Out = Join-Path $proj ("race-street-" + (Get-Date -Format "MMdd-HHmm")) }
$matrix = @(foreach ($r in ($Races -split ";")) { if ($r.Trim()) { $own = $r.Trim() -split "="; foreach ($a in ($(if ($own.Count -gt 1) { $own[1] } else { $Arms }) -split ",")) { "$($own[0]):clear:$($a.Trim())" } } }) -join ";"
$env:PSX_RACE_NOPLAN = if ($Errors) { "" } else { "1" }
$env:PSX_RACE_FIELD = "8"
# as in the PC game: a city race stands its whole course before the countdown (the editor takes the web profile, which does not:
# at 3 times speed the cars drove off the end of the tiles and fell through, 12-25)
if (-not $env:PSX_PROFILE) { $env:PSX_PROFILE = "PC" }
if (-not $env:PSX_RACE_HOLD) { $env:PSX_RACE_HOLD = "900" }   # the editor builds the course tile by tile: some minutes before the green
$env:PSX_RACE_SKILL = $Skill   # an easy, a middle, a hard field: 0.84, 0.92, 1.00 (empty: the grid's own mix, 0.82 to 1.00)
foreach ($v in "PSX_AI_STREET", "PSX_AI_EDGE", "PSX_AI_SIDE", "PSX_LINE_EASE", "PSX_AI_ERRLOOK", "PSX_AI_REJOIN", "PSX_AI_CARRY", "PSX_AI_CITY", "PSX_CAR_RUB", "PSX_AI_KEEPRIGHT", "PSX_AI_DROPIN", "PSX_AI_SIDELOOK", "PSX_AI_MAKEROOM", "PSX_AI_LANELOOK", "PSX_AI_FLATOUT", "PSX_AI_WIDEPASS") { Remove-Item "Env:$v" -ErrorAction SilentlyContinue }   # the arm decides
. "$PSScriptRoot\sandbox-lock.ps1"
$stamp = Enter-SandboxLock -Project $proj -Me "airace2"
try {
    "the races: $matrix"
    Remove-Item "$proj\street_trace" -Recurse -Force -Confirm:$false -ErrorAction SilentlyContinue
    & "$PSScriptRoot\race-play-check.ps1" -Matrix $matrix -Mistake $Errors -Seconds $Seconds -TimeScale $TimeScale -NoWatch -MaxMinutes $MaxMinutes | Select-Object -Last 40
}
finally {
    New-Item -ItemType Directory -Force -Path $Out | Out-Null
    foreach ($f in "PSXRacing_race_matrix.txt", "PSXRacing_race_play_check.txt") { if (Test-Path "$proj\$f") { Copy-Item "$proj\$f" $Out -Force } }
    if (Test-Path "$proj\street_trace") { Copy-Item "$proj\street_trace" $Out -Recurse -Force }
    if (Test-Path "$proj\raceplay.log") {   # the log can run to gigabytes: its end is enough
        Get-Content "$proj\raceplay.log" -Tail 400 | Set-Content "$Out\raceplay_end.log" -Encoding utf8
        if ((Get-Item "$proj\raceplay.log").Length -gt 50MB) { Remove-Item "$proj\raceplay.log" -ErrorAction SilentlyContinue }
    }
    Exit-SandboxLock -Project $proj -Stamp $stamp
}
"=== OLD AGAINST NEW ($Out) ==="
if (Test-Path "$Out\PSXRacing_race_matrix.txt") { Show-Table "$Out\PSXRacing_race_matrix.txt" } else { "no race finished; see $Out\raceplay_end.log" }
