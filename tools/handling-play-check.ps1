# The owner's handling notes of 2026-09-30 in the RUNNING game
# (HandlingPlayCheck): A 100 mph full brake (distance, lock, screech),
# B the 180 then full gas, C the 180 then full brake (no reverse while
# moving), D a 90 mph drift slowed to 30 (grip comes back), E a 70 mph
# keyboard lane change (yaw lobes, settle, lens lag). Exit 0 = all hold.
#
#   powershell -ExecutionPolicy Bypass -File tools/handling-play-check.ps1 -NoWatch
#
# HIDDEN RUNS STAY OFF THE GRAPHICS CARD (12-25): -nographics, nothing here needs a
# picture. The pictures of part R do (PSX_R_SNAP), and PSX_HIDDEN_GFX=1 asks for the
# card too: such a run takes EDITOR_CARD_LOCK.txt first and gives it back, or does not
# start. PSX_CARD_MINE=1: the caller holds the lock already.
#
param([switch]$NoWatch, [int]$MaxMinutes = 30)
$ErrorActionPreference = "Stop"
$proj = if ($env:PSX_SANDBOX) { $env:PSX_SANDBOX } else { "C:\Users\mcgee\PSXBuild" }
$src  = Split-Path -Parent $PSScriptRoot
. "$PSScriptRoot\unity-wait.ps1"

$watch = Test-PSXWatch -NoWatch:$NoWatch
$gfx = $watch -or $env:PSX_HIDDEN_GFX -eq '1' -or [bool]$env:PSX_R_SNAP
$cardLock = "C:\Users\mcgee\PSXLab\EDITOR_CARD_LOCK.txt"; $cardWas = $null
if ($gfx -and -not $watch -and $env:PSX_CARD_MINE -ne '1' -and (Test-Path $cardLock)) {
    $cardWas = @(Get-Content $cardLock)
    if ("$($cardWas[0])" -notmatch '^\W*free' -or "$($cardWas[0])" -match 'next:') { "THE CARD IS TAKEN, nothing started: $($cardWas[0])"; exit 2 }
    "handling-play-check $(Get-Date -f 'MM-dd HH:mm') on $proj" | Set-Content $cardLock
}

try {
foreach ($d in @("Assets\PSXRacing\Scripts", "Assets\PSXRacing\Editor")) {
    robocopy "$src\$d" "$proj\$d" /E /NFL /NDL /NJH /NJS /NP /MT:8 /R:1 /W:1 | Out-Null
}
Copy-Item "$src\Assets\PSXRacing\Resources\rg2_cars.json" "$proj\Assets\PSXRacing\Resources\rg2_cars.json" -Force

# A stale report certifies the previous run as convincingly as a fresh one.
Remove-Item "$proj\PSXRacing_handling_play_check.txt" -ErrorAction SilentlyContinue

# NO -quit: it enters play mode and exits itself when it is done.
# Watched by default: a visible editor plays the test in front of you.
# -NoWatch (or $env:PSX_WATCH='0') runs it hidden; -MaxMinutes raises the
# budget (a cold sandbox imports for an hour). See tools\unity-wait.ps1.
[string[]]$gfxArgs = if ($gfx) { @("-batchmode") } else { @("-batchmode","-nographics") }
Invoke-UnityJob -Watch:$watch -Log "$proj\handlingplay.log" -MaxMinutes $MaxMinutes -UnityArgs ($gfxArgs + @(
    "-projectPath",$proj,
    "-executeMethod","PSXRacing.EditorTools.HandlingPlayCheck.Run",
    "-logFile","$proj\handlingplay.log","-accept-apiupdate")) | Out-Null
} finally {
    if ($cardWas) { (@("free $(Get-Date -f 'MM-dd HH:mm') (handling-play-check out)") + @($cardWas | Select-Object -Skip 1)) | Set-Content $cardLock }
}

Select-String -Path "$proj\handlingplay.log" -Pattern "error CS" | Select-Object -First 15 | ForEach-Object { $_.Line }
if (Test-Path "$proj\PSXRacing_handling_play_check.txt") {
    Get-Content "$proj\PSXRacing_handling_play_check.txt"
    if (Select-String -Path "$proj\PSXRacing_handling_play_check.txt" -Pattern "FAIL" -CaseSensitive -Quiet) { exit 1 }
    exit 0
}
"NO REPORT - the run threw. Tail of handlingplay.log:"
Get-Content "$proj\handlingplay.log" -Tail 40
exit 1
