# BOX SCENES CHECK: are the scenes in the test boxes the ones the game was built from?
# A box fed from the repository holds scenes as committed in August: corners that snap to whole pixels (sky through the joints of walls,
# dashes along trims), other fog and OLD HANDLING. Pictures and drives in such a scene say nothing about the game.
#   powershell -NoProfile -ExecutionPolicy Bypass -File tools\box-scenes-check.ps1 [-Box sbE,sbF] [-Scene Charlotte,Garage] [-All]
# One line per scene: OK, or OLD with every value that differs from the reference (PSXLab, where the game is built). -All prints the OK
# lines' values too. "other size" on an OK line = the same values, another build of the scene; more than a fifth away counts as OLD. Exit code 1 when anything is OLD.
# After that tools\box-refs-check.py (needs python): does every scene and tree kit in the box find its far trees, materials and pictures?
# LACKS = it does not: far trees stand as white blocks or are missing in every picture from that box (sbE, 12-26). -NoRefs leaves it out.
# Only reads. No Unity, nothing is copied. The cure is the .unity file from the reference's Scenes folder (keep the .meta), box free. Pure ASCII.
param([string[]]$Box = @(), [string[]]$Scene = @(), [string]$Boxes = 'D:\Claude Code\sandboxes', [string]$Ref = "$env:USERPROFILE\PSXLab", [switch]$All, [switch]$NoRefs)
$Box = @($Box | ForEach-Object { $_ -split ',' } | Where-Object { $_ }); $Scene = @($Scene | ForEach-Object { $_ -split ',' } | Where-Object { $_ })
try { (Get-Process -Id $PID).PriorityClass = 'BelowNormal' } catch {}
# (tireMu, wheelRadius, wheelbase, trackWidth are left out: they belong to the single car, not to the age of the scene)
$keys = 'vertexSnap', 'fogScale',   # the picture
    'lateralDampGrip', 'lateralDampMaxG', 'downforceWeightFractionAtVmax', 'brakeFrontShare',   # CarController: grip, brakes
    'maxSteerHighSpeedDeg', 'steerSpeedFalloff', 'steerRateDeg',   # CarController: steering
    'maxScrapeDecel'   # CollisionResponder: scraping along a wall or curb
$car = @($keys[2..8])   # these stand side by side in one car's block: searched only once the first of them has turned up (100 MB scenes)
$sub = 'Assets\PSXRacing\Scenes'; $enc = [Text.Encoding]::GetEncoding(28591); $buf = New-Object byte[] (4MB); $t0 = Get-Date

# the first value of every key in a scene file; stops reading when it has them all
function Read-SceneValues([string]$file) {
    $v = @{}; $left = [Collections.Generic.List[string]]::new([string[]]$keys); $tail = ''; $near = $false
    $s = [IO.File]::Open($file, 'Open', 'Read', 'ReadWrite')
    try {
        while ($left.Count -gt 0 -and ($n = $s.Read($buf, 0, $buf.Length)) -gt 0) {
            $txt = $tail + $enc.GetString($buf, 0, $n)
            if (-not $near) { $near = $txt.IndexOf("`n  $($car[0]): ", [StringComparison]::Ordinal) -ge 0 }
            foreach ($k in @($left)) {
                if (-not $near -and $car -contains $k) { continue }
                $i = $txt.IndexOf("`n  ${k}: ", [StringComparison]::Ordinal); if ($i -lt 0) { continue }
                $a = $i + $k.Length + 5; $e = $txt.IndexOf("`n", $a, [StringComparison]::Ordinal)
                if ($e -lt 0) { if ($s.Position -lt $s.Length) { continue } $e = $txt.Length }   # (cut by the block's end: the next round has it whole)
                $v[$k] = $txt.Substring($a, $e - $a).Trim(); [void]$left.Remove($k)
            }
            $tail = $txt.Substring([Math]::Max(0, $txt.Length - 16000))   # (longer than a car's block, so a field above the first one is not lost at the seam)
        }
    } finally { $s.Dispose() }
    $v
}

if (-not (Test-Path -LiteralPath "$Ref\$sub")) { "no reference scenes at $Ref\$sub"; exit 2 }
$want = @{}; $old = 0; $seen = 0
$dirs = @(Get-ChildItem -LiteralPath $Boxes -Directory | Where-Object { ($Box.Count -eq 0 -or $Box -contains $_.Name) -and (Test-Path -LiteralPath (Join-Path $_.FullName $sub)) })
if ($dirs.Count -eq 0) { "no such box with scenes in $Boxes"; exit 2 }
foreach ($d in $dirs) {
    $files = @(Get-ChildItem -LiteralPath (Join-Path $d.FullName $sub) -Filter *.unity | Where-Object { $Scene.Count -eq 0 -or $Scene -contains $_.BaseName }); $bad = 0
    "== $($d.Name): $($files.Count) scenes"
    foreach ($f in $files) {
        $r = "$Ref\$sub\$($f.Name)"
        if (-not (Test-Path -LiteralPath $r)) { "  ?    $($f.BaseName): not in the reference"; continue }
        if (-not $want.ContainsKey($f.Name)) { $want[$f.Name] = @{ v = (Read-SceneValues $r); size = (Get-Item -LiteralPath $r).Length } }
        $w = $want[$f.Name]; $h = Read-SceneValues $f.FullName; $seen++
        $diff = @(foreach ($k in $keys) { if ("$($h[$k])" -ne "$($w.v[$k])") { "$k $(if ($h[$k]) { $h[$k] } else { 'none' }) (game $(if ($w.v[$k]) { $w.v[$k] } else { 'none' }))" } })
        $size = if ($f.Length -ne $w.size) { ", other size ($([math]::Round($f.Length / 1KB)) KB, game $([math]::Round($w.size / 1KB)) KB)" } else { '' }
        if ([math]::Abs($f.Length - $w.size) -gt $w.size / 5) { $diff += 'another scene by its size' }   # (sbE's LakeLure: 5 MB against 101, its values right)
        if ($diff.Count) { $bad++; "  OLD  $($f.BaseName): $($diff -join ', ')$size" }
        else { "  OK   $($f.BaseName)$size$(if ($All) { ': ' + (($keys | ForEach-Object { "$_ $($h[$_])" }) -join ', ') })" }
    }
    $old += $bad
}
"$seen scenes in $($dirs.Count) boxes: $old OLD, $([int]((Get-Date) - $t0).TotalSeconds) s"
if ($old) { "Copy the OLD ones from $Ref\$sub (only the .unity, only into a box that is free)." }
$lack = 0
if (-not $NoRefs) {
    $py = @((Get-Command python -ErrorAction SilentlyContinue).Source, "$env:LOCALAPPDATA\Programs\Python\Python314\python.exe") | Where-Object { $_ -and $_ -notmatch 'WindowsApps' -and (Test-Path -LiteralPath $_) } | Select-Object -First 1
    if ($py) {
        & $py "$PSScriptRoot\box-refs-check.py" --boxes $Boxes --ref $Ref --box ($Box -join ',') --scene ($Scene -join ','); $lack = $LASTEXITCODE
        if ($lack) { "LACKS: python tools\box-refs-check.py --box <box> --fix <box> puts the lab's files in (only in your own box, no editor open on it)." }
    } else { "no python here: the far trees and pictures of the boxes are NOT checked"; $lack = 1 }
}
if ($old -or $lack) { exit 1 }
exit 0
