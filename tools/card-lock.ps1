# THE GRAPHICS CARD BELONGS TO ONE JOB AT A TIME, and a test that reads no pixel does not open it at all.
#
# A hidden editor (-batchmode) still opens a device on the card and draws every frame, unseen: it slows the
# picture job that has the card, and the owner's game. Only -nographics leaves the card alone. So every test says
# what it is, once, where it starts its job:
#
#   Invoke-UnityJob -Card none     ...    reads no pixel: runs with -nographics
#   Invoke-UnityJob -Card pictures ...    reads no pixel to judge, but saves pictures when it may: -nographics and no
#                                         pictures; $env:PSX_HIDDEN_GFX = '1' draws and saves them, behind the lock
#   Invoke-UnityJob -Card draws    ...    reads pixels: the card lock first, or nothing starts (exit 2)
#
# (-Card is left out by every tool that has not been sorted: nothing changes for it.)
#
# THE LOCK is one text file, C:\Users\mcgee\PSXLab\EDITOR_CARD_LOCK.txt, kept by hand by everybody who takes editor
# pictures. Its first line starting with "free" and naming no "next:" = free; anything else = taken, whoever it names.
# $env:PSX_CARD_MINE = '1' says the caller has the card already: then nothing is asked and nothing is given back.
# A VISIBLE editor draws too. If the lock is taken when a test would have opened one, a test that needs no pixel runs
# hidden and without the card instead, and says so.
#
# In a -nographics play test Editor\HeadlessPlay.cs keeps the cameras from drawing (PSX_NODRAW=1): with no device the
# render pipeline throws on every frame and once took the editor down.

# THE 27 AS SORTED (12-25), each by reading its runner. NOT RUN yet: none of them has been started with a real Unity or
# a real exe since; only the locks and the arguments were tried, with a stand-in for Unity.
#   none      bench, brake, city-fuel, club, crash, drag, events, fuel, nightrace, sprint, topspeed, wheel: they judge
#             numbers a script holds (bench's shadow strength too). parked's second job, the arch sweep, as well.
#   pictures  homewalk (3 snaps), parked (side pictures), traffic (3 frames), traffic-wheel: their pictures judge nothing.
#   draws     camframe (what the camera frames), intro (frames and the video), minimap (counts pixels), paint-glow and
#             rain2 (measure rendered frames), raceflow-play (its frames are the result), refl-map (reads the reflection
#             maps, GL and D3D), speedblur (compares the frame), sunshadow (reads the shadow map).
#   the exe   lab-check and raceflow-built-check start the built game on the card: they take the lock themselves.
# Every other tool that takes pictures or measures frames (shots, probes) still leaves the lock to whoever starts it.

$script:PSXCard = @{ Depth = 0; Line = ""; Rest = @(); Mine = $false }

function Get-PSXCardLock { if ($env:PSX_CARD_LOCK) { return $env:PSX_CARD_LOCK } return "C:\Users\mcgee\PSXLab\EDITOR_CARD_LOCK.txt" }

# The line that says who has the card, or "" when it is free (or when there is no lock on this machine).
function Get-PSXCardHolder {
    if ($env:PSX_CARD_MINE -eq '1' -or $script:PSXCard.Depth -gt 0) { return "" }
    $f = Get-PSXCardLock
    if (-not (Test-Path -LiteralPath $f)) { return "" }
    $first = "$(@(Get-Content -LiteralPath $f -TotalCount 1)[0])"
    if ($first -match '^\W*free' -and $first -notmatch 'next:') { return "" }
    if (-not $first.Trim()) { return "(an empty first line)" }
    return $first
}

# At the top of a tool that draws, before it touches the sandbox: stop here when the card is taken.
function Assert-PSXCard {
    $who = Get-PSXCardHolder
    if ($who) { Write-Host "THE CARD IS TAKEN, nothing started: $who"; exit 2 }
}

# $true = the card is this process's (nested calls count); $false = somebody else has it.
function Enter-PSXCard([string]$Tool, [string]$For = "") {
    if ($script:PSXCard.Depth -gt 0) { $script:PSXCard.Depth++; return $true }
    $who = Get-PSXCardHolder
    if ($who) { return $false }
    $f = Get-PSXCardLock
    $script:PSXCard.Mine = ($env:PSX_CARD_MINE -ne '1') -and (Test-Path -LiteralPath $f)
    if ($script:PSXCard.Mine) {
        $was = @(Get-Content -LiteralPath $f)
        $script:PSXCard.Rest = @($was | Select-Object -Skip 1)
        $script:PSXCard.Line = "$Tool $(Get-Date -Format 'MM-dd HH:mm') pid $PID" + $(if ($For) { " on $For" } else { "" })
        (@($script:PSXCard.Line) + $script:PSXCard.Rest) | Set-Content -LiteralPath $f
        # two tools at the same second both saw "free": the one whose line is still there has it
        Start-Sleep -Milliseconds 1500
        if ("$(@(Get-Content -LiteralPath $f -TotalCount 1)[0])" -ne $script:PSXCard.Line) { $script:PSXCard.Mine = $false; return $false }
        Write-Host "CARD LOCK taken: $($script:PSXCard.Line)"
    }
    $script:PSXCard.Depth = 1
    return $true
}

function Exit-PSXCard([string]$Tool) {
    if ($script:PSXCard.Depth -le 0) { return }
    $script:PSXCard.Depth--
    if ($script:PSXCard.Depth -gt 0 -or -not $script:PSXCard.Mine) { return }
    $script:PSXCard.Mine = $false
    $f = Get-PSXCardLock
    if ("$(@(Get-Content -LiteralPath $f -TotalCount 1)[0])" -ne $script:PSXCard.Line) { Write-Host "CARD LOCK: another line stands there now, left alone"; return }
    (@("free $(Get-Date -Format 'MM-dd HH:mm') ($Tool out)") + $script:PSXCard.Rest) | Set-Content -LiteralPath $f
    Write-Host "CARD LOCK given back"
}

# Invoke-UnityJob's own road when -Card is given. $Job = its other parameters.
function Invoke-PSXCardJob([string]$Card, [hashtable]$Job) {
    $tool = "a tool"
    foreach ($c in Get-PSCallStack) { if ($c.ScriptName -and $c.ScriptName -notmatch '(unity-wait|card-lock)\.ps1$') { $tool = [IO.Path]::GetFileNameWithoutExtension($c.ScriptName); break } }
    $on = ""; $a = @($Job.UnityArgs)
    for ($i = 0; $i -lt $a.Count - 1; $i++) { if ($a[$i] -ieq '-projectPath') { $on = Split-Path -Leaf $a[$i + 1] } }

    $watch = [bool]$Job.Watch
    $draws = $Card -eq 'draws' -or $watch -or $env:PSX_HIDDEN_GFX -eq '1'
    if ($draws -and -not (Enter-PSXCard $tool $on)) {
        if ($Card -eq 'draws' -or $env:PSX_HIDDEN_GFX -eq '1') { Write-Host "THE CARD IS TAKEN, nothing started: $(Get-PSXCardHolder)"; exit 2 }
        Write-Host "THE CARD IS TAKEN ($(Get-PSXCardHolder)): no visible editor, the test runs hidden and without the card"
        $Job.Watch = $false; $draws = $false
    }
    if ($draws) { try { return Invoke-UnityJob @Job } finally { Exit-PSXCard $tool } }

    $Job.UnityArgs = @(foreach ($x in $a) { $x; if ($x -ieq '-batchmode' -and $a -notcontains '-nographics') { '-nographics' } })
    if ($Card -eq 'pictures') { Write-Host "NO CARD, NO PICTURES in this run (PSX_HIDDEN_GFX=1 takes them, behind the card lock)" }
    $was = $env:PSX_NODRAW   # '0' = the runner blinds its cameras itself (TrafficWheelCheck)
    try { if ($was -ne '0') { $env:PSX_NODRAW = '1' }; return Invoke-UnityJob @Job } finally { $env:PSX_NODRAW = $was }
}
