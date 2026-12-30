# The parts shop's own icons, drawn here: white on clear, 256 x 256, one PNG a
# shape, into Assets/PSXRacing/Resources/PartIcons. The page tints them (black on
# an amber tile, amber on a dark one). No font, no picture, no borrowed shape:
# every one is lines and circles in the units below (0..100 across, y down).
#
#   powershell -ExecutionPolicy Bypass -File tools\part_icons.ps1 [-Only brakes] [-Sheet out.png]
#
# The big pictures on the group tiles (tile_*.png, 512 x 512) are not drawn here: they are the owner's icon
# set, UI_Parts/release/icons in his art folder, copied as they are. The seat is his "others" drawing without
# its wrench. The engine is drawn from a CC BY 4.0 model: its credit is a row of tools/city/SOURCES.md.
#
#   powershell -ExecutionPolicy Bypass -File tools\part_icons.ps1 -Art <...\UI_Parts\release\icons>
param([string]$Only = "", [string]$Out = "", [string]$Sheet = "", [string]$Art = "")
$ErrorActionPreference = "Stop"
if (-not $Out) { $Out = Join-Path (Split-Path -Parent $PSScriptRoot) "Assets\PSXRacing\Resources\PartIcons" }
Add-Type -AssemblyName System.Drawing
New-Item -ItemType Directory -Force -Path $Out | Out-Null

if ($Art) {
    foreach ($k in "engine", "turbo", "drivetrain", "suspension", "brakes", "tires", "weight") {
        Copy-Item (Join-Path $Art "icon_$k.png") (Join-Path $Out "tile_$k.png") -Force
    }
    # The seat stands right of a slanted gap, the wrench left of it; then the seat goes to the middle.
    $src = New-Object System.Drawing.Bitmap((Join-Path $Art "icon_others.png"))
    $n = $src.Width; $rect = New-Object System.Drawing.Rectangle(0, 0, $n, $n)
    $fmt = [System.Drawing.Imaging.PixelFormat]::Format32bppArgb
    $d = $src.LockBits($rect, [System.Drawing.Imaging.ImageLockMode]::ReadOnly, $fmt)
    $a = New-Object byte[] ($d.Stride * $n); [System.Runtime.InteropServices.Marshal]::Copy($d.Scan0, $a, 0, $a.Length); $src.UnlockBits($d); $src.Dispose()
    $x0 = $n; $x1 = 0; $y0 = $n; $y1 = 0; $cut = 0
    for ($y = 0; $y -lt $n; $y++) {
        $edge = [int](285 - ($y - 60) * 0.32)
        if ($a[($y * $n + $edge) * 4 + 3] -gt 0) { $cut++ }
        for ($x = $edge; $x -lt $n; $x++) { if ($a[($y * $n + $x) * 4 + 3] -gt 8) {
            if ($x -lt $x0) { $x0 = $x }; if ($x -gt $x1) { $x1 = $x }; if ($y -lt $y0) { $y0 = $y }; if ($y -gt $y1) { $y1 = $y } } }
    }
    if ($cut -gt 0) { throw "the gap between wrench and seat has moved: $cut rows of the cut are not clear" }
    $dx = [int](($n - ($x0 + $x1 + 1)) / 2); $dy = [int](($n - ($y0 + $y1 + 1)) / 2)
    $o = New-Object byte[] $a.Length
    for ($i = 0; $i -lt $o.Length; $i += 4) { $o[$i] = 255; $o[$i + 1] = 255; $o[$i + 2] = 255 }
    for ($y = $y0; $y -le $y1; $y++) {
        $edge = [int](285 - ($y - 60) * 0.32)
        for ($x = [Math]::Max($edge, $x0); $x -le $x1; $x++) { $o[(($y + $dy) * $n + $x + $dx) * 4 + 3] = $a[($y * $n + $x) * 4 + 3] }
    }
    $bmp = New-Object System.Drawing.Bitmap($n, $n, $fmt)
    $d = $bmp.LockBits($rect, [System.Drawing.Imaging.ImageLockMode]::WriteOnly, $fmt)
    [System.Runtime.InteropServices.Marshal]::Copy($o, 0, $d.Scan0, $o.Length); $bmp.UnlockBits($d)
    $bmp.Save((Join-Path $Out "tile_seat.png"), [System.Drawing.Imaging.ImageFormat]::Png); $bmp.Dispose()
    "tiles: 8, seat $x0..$x1 x $y0..$y1"
    return
}

$N = 256; $SS = 4; $U = $N * $SS / 100.0
$script:g = $null
$white = [System.Drawing.Color]::White
function F([double]$v) { [single]($v * $U) }
function Pen([double]$w) {
    $p = New-Object System.Drawing.Pen($white, (F $w))
    $p.StartCap = $p.EndCap = [System.Drawing.Drawing2D.LineCap]::Round
    $p.LineJoin = [System.Drawing.Drawing2D.LineJoin]::Round
    return $p
}
$brush = New-Object System.Drawing.SolidBrush($white)
$clear = New-Object System.Drawing.SolidBrush([System.Drawing.Color]::Transparent)
function Pts([double[]]$a) {
    $r = New-Object 'System.Drawing.PointF[]' ($a.Length / 2)
    for ($i = 0; $i -lt $a.Length; $i += 2) { $r[$i / 2] = New-Object System.Drawing.PointF((F $a[$i]), (F $a[$i + 1])) }
    return , $r
}
function Line([double]$w, [double[]]$a) { $script:g.DrawLines((Pen $w), (Pts $a)) }
function Poly([double[]]$a) { $script:g.FillPolygon($brush, (Pts $a)) }
function Disc([double]$x, [double]$y, [double]$r) { $script:g.FillEllipse($brush, (F ($x - $r)), (F ($y - $r)), (F (2 * $r)), (F (2 * $r))) }
function Ring([double]$x, [double]$y, [double]$r, [double]$w) { $script:g.DrawEllipse((Pen $w), (F ($x - $r)), (F ($y - $r)), (F (2 * $r)), (F (2 * $r))) }
function Arc([double]$x, [double]$y, [double]$r, [double]$a, [double]$s, [double]$w) { $script:g.DrawArc((Pen $w), (F ($x - $r)), (F ($y - $r)), (F (2 * $r)), (F (2 * $r)), [single]$a, [single]$s) }
function Box([double]$x, [double]$y, [double]$w, [double]$h, [double]$r) {
    if ($r -le 0) { $script:g.FillRectangle($brush, (F $x), (F $y), (F $w), (F $h)); return }
    $p = New-Object System.Drawing.Drawing2D.GraphicsPath
    $d = 2 * $r
    $p.AddArc((F $x), (F $y), (F $d), (F $d), 180, 90); $p.AddArc((F ($x + $w - $d)), (F $y), (F $d), (F $d), 270, 90)
    $p.AddArc((F ($x + $w - $d)), (F ($y + $h - $d)), (F $d), (F $d), 0, 90); $p.AddArc((F $x), (F ($y + $h - $d)), (F $d), (F $d), 90, 90)
    $p.CloseFigure(); $script:g.FillPath($brush, $p)
}
# A hole is painted with nothing: the drawing under it is taken out.
function Hole([scriptblock]$s) {
    $script:g.CompositingMode = [System.Drawing.Drawing2D.CompositingMode]::SourceCopy
    $keep = $script:brush; $kw = $script:white
    $script:brush = $clear; $script:white = [System.Drawing.Color]::Transparent
    & $s
    $script:brush = $keep; $script:white = $kw
    $script:g.CompositingMode = [System.Drawing.Drawing2D.CompositingMode]::SourceOver
}
function Turn([double]$x, [double]$y, [double]$deg, [scriptblock]$s) {
    $st = $script:g.Save()
    $script:g.TranslateTransform((F $x), (F $y)); $script:g.RotateTransform([single]$deg); $script:g.TranslateTransform((F (-$x)), (F (-$y)))
    & $s
    $script:g.Restore($st)
}
function Gear([double]$x, [double]$y, [double]$r, [int]$n, [double]$tooth) {
    Disc $x $y $r
    for ($i = 0; $i -lt $n; $i++) {
        $a = 2 * [Math]::PI * $i / $n; $da = 0.55 * [Math]::PI / $n; $db = 0.34 * [Math]::PI / $n; $o = $r + $tooth
        Poly @(($x + ($r - 1) * [Math]::Cos($a - $da)), ($y + ($r - 1) * [Math]::Sin($a - $da)), ($x + $o * [Math]::Cos($a - $db)), ($y + $o * [Math]::Sin($a - $db)),
               ($x + $o * [Math]::Cos($a + $db)), ($y + $o * [Math]::Sin($a + $db)), ($x + ($r - 1) * [Math]::Cos($a + $da)), ($y + ($r - 1) * [Math]::Sin($a + $da)))
    }
}

$icons = [ordered]@{
    # an engine from the side: cam cover with its cap, head, block, sump, pulley and belt, bellhousing
    engine = {
        Box 34 8 12 9 2
        Box 22 15 50 13 4
        Poly @(20,31, 74,31, 74,38, 92,34, 92,76, 74,72, 72,78, 20,78)
        Poly @(30,82, 66,82, 62,92, 34,92)
        Disc 11 40 7.5; Disc 11 67 10; Box 3.5 40 5 26 0; Box 14 42 5 24 0
        Hole { Disc 11 67 4; Disc 11 40 3; for ($i = 0; $i -lt 4; $i++) { Box (27 + $i * 11.4) 40 6.4 22 2.4 } }
        Hole { Box 26 68 42 3 1 }
    }
    # a compressor housing: the volute, its outlet, the wheel
    turbo = {
        Disc 46 56 36
        Poly @(46,20, 92,20, 92,44, 72,44)
        Box 86 14 8 36 2
        Hole { Disc 46 56 22 }
        for ($i = 0; $i -lt 8; $i++) { Turn 46 56 ($i * 45) { Poly @(46,50, 51,37, 57,39, 50,54) } }
        Disc 46 56 7
        Hole { Disc 46 56 2.6 }
    }
    # a belt-driven blower on its manifold: the scoop, the ribbed case, the snout with its pulley, the belt down
    blower = {
        Poly @(40,32, 46,10, 84,10, 84,18, 76,32)
        Box 34 32 50 6 1
        Box 28 40 64 28 5
        Box 34 71 52 7 1
        Poly @(38,80, 82,80, 92,94, 28,94)
        Box 18 48 12 12 2
        Disc 12 54 10; Disc 12 86 7; Box 2 54 5 32 0; Box 17 54 5 32 0
        Hole { Disc 12 54 4; Disc 12 86 2.6; for ($i = 0; $i -lt 5; $i++) { Box (36 + $i * 11) 45 5 18 2 } }
    }
    # a shaft between two wheels through a diff
    drivetrain = {
        Box 5 18 13 64 5; Box 82 18 13 64 5
        Box 18 46 64 8 0
        Gear 50 50 17 12 6
        Hole { Disc 50 50 9 }
        Disc 50 50 4.5
        Box 46 4 8 24 2
    }
    # a coilover: eyes, rod, perch, spring
    suspension = {
        Ring 50 10 5.5 5; Ring 50 90 5.5 5
        Box 46.5 15 7 24 1
        Box 28 18 44 7 3; Box 30 66 40 7 3
        Box 40 60 20 25 3
        Line 6.5 @(30,31, 70,38); Line 6.5 @(70,38, 30,45); Line 6.5 @(30,45, 70,52); Line 6.5 @(70,52, 30,59)
    }
    # a rotor with its slots, and the caliper over it
    brakes = {
        Disc 46 52 40
        Hole { Ring 46 52 20 4; Disc 46 52 7 }
        for ($i = 0; $i -lt 5; $i++) { $a = 2 * [Math]::PI * $i / 5; $hx = 46 + 13 * [Math]::Cos($a); $hy = 52 + 13 * [Math]::Sin($a); Hole { Disc $hx $hy 2.6 } }
        for ($i = 0; $i -lt 6; $i++) { Turn 46 52 ($i * 60 + 105) { Hole { Line 3 @(70,48, 80,58) } } }
        Hole { Arc 46 52 35 -62 74 27 }
        Arc 46 52 35 -56 62 19
        Hole { Disc 66.5 26.5 4; Disc 79.5 43 4 }
    }
    # a tire: tread blocks, sidewall, a five-spoke wheel
    tires = {
        Gear 50 50 42 26 4
        Hole { Disc 50 50 28 }
        Ring 50 50 23.5 4
        for ($i = 0; $i -lt 5; $i++) { Turn 50 50 ($i * 72) { Poly @(46,46, 47,27, 53,27, 54,46) } }
        Disc 50 50 7.5
        Hole { Disc 50 50 2.8 }
        Hole { Ring 50 50 35.5 1.8 }
    }
    # a weight with an arrow down
    weight = {
        Ring 50 17 8.5 6.5
        Poly @(27,30, 73,30, 90,92, 10,92)
        Hole { Box 45 42 10 26 1; Poly @(33,64, 67,64, 50,84) }
    }
    # a bucket seat from the side
    seat = {
        Poly @(30,8, 44,6, 52,16, 52,30, 58,58, 86,58, 92,66, 88,78, 40,80, 32,72, 24,34)
        Box 34 84 50 6 2
        Hole { Line 3.4 @(38,24, 46,64, 82,66); Box 36 13 8 6 2 }
    }
    # a clipboard with a list, two of its lines ticked
    order = {
        Box 16 14 68 80 7
        Hole { Box 24 24 52 62 2 }
        Box 34 6 32 16 4
        foreach ($y in @(38, 55, 72)) { Box 48 ($y - 3) 22 6 2 }
        foreach ($y in @(38, 55)) { Line 4.5 @(30,($y), 35,($y + 5), 42,($y - 6)) }
        Ring 36 72 4 2.6
    }
    # three sliders
    tuning = {
        foreach ($r in @(@(24, 32), @(50, 68), @(76, 44))) { Box 8 ($r[0] - 4) 84 8 4 }
        foreach ($r in @(@(24, 32), @(50, 68), @(76, 44))) { $cx = $r[1]; $cy = $r[0]; Hole { Disc $cx $cy 14.5 }; Disc $cx $cy 11 }
    }
    # a spanner across a warning
    repairs = {
        Turn 50 50 45 {
            Box 42 26 16 60 7
            Disc 50 20 17
            Hole { Box 43.5 0 13 20 2; Disc 50 78 4 }
        }
    }
    hands = {
        Turn 50 50 45 { Box 43 34 14 58 6; Disc 50 24 17; Hole { Box 43.5 4 13 20 2 } }
        Turn 50 50 -45 { Box 45.5 8 9 44 2; Box 42 50 16 42 6 }
    }
    parts = { Gear 50 50 30 9 11; Hole { Disc 50 50 14 } }
    # a workshop: roof, door
    shop = {
        Poly @(50,8, 94,34, 94,42, 6,42, 6,34)
        Box 10 42 80 48 0
        Hole { Box 24 52 52 38 0 }
        Box 24 56 52 6 0; Box 24 67 52 6 0; Box 24 78 52 6 0
    }
    shelf = {
        Box 8 8 7 86 2; Box 85 8 7 86 2; Box 8 44 84 7 0; Box 8 84 84 7 0
        Box 22 20 22 22 3; Disc 66 31 12; Box 24 62 34 20 3; Box 64 66 14 16 3
        Hole { Disc 66 31 5 }
    }
    lock = {
        Arc 50 38 18 180 180 9; Line 9 @(32,38, 32,50); Line 9 @(68,38, 68,50)
        Box 20 46 60 44 8
        Hole { Disc 50 63 6.5; Box 47 64 6 14 2 }
    }
    check = { Line 16 @(16,54, 40,78, 85,24) }
    clock = { Ring 50 50 38 10; Line 9 @(50,27, 50,52, 66,62) }
    arrow = { Line 13 @(10,50, 80,50); Line 13 @(56,24, 84,50, 56,76) }
    less = { Line 16 @(18,50, 82,50) }
    more = { Line 16 @(18,50, 82,50); Line 16 @(50,18, 50,82) }
    go = { Line 15 @(36,16, 68,50, 36,84) }
}

$made = @()
foreach ($k in $icons.Keys) {
    if ($Only -and $k -ne $Only) { continue }
    $big = New-Object System.Drawing.Bitmap(($N * $SS), ($N * $SS), [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $script:g = [System.Drawing.Graphics]::FromImage($big)
    $script:g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
    & $icons[$k]
    $script:g.Dispose()
    $bmp = New-Object System.Drawing.Bitmap($N, $N, [System.Drawing.Imaging.PixelFormat]::Format32bppArgb)
    $h = [System.Drawing.Graphics]::FromImage($bmp)
    $h.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
    $h.PixelOffsetMode = [System.Drawing.Drawing2D.PixelOffsetMode]::HighQuality
    $h.DrawImage($big, 0, 0, $N, $N); $h.Dispose(); $big.Dispose()
    # White everywhere, the shape in the alpha alone: no dark fringe when it is scaled down.
    $rect = New-Object System.Drawing.Rectangle(0, 0, $N, $N)
    $d = $bmp.LockBits($rect, [System.Drawing.Imaging.ImageLockMode]::ReadWrite, $bmp.PixelFormat)
    $b = New-Object byte[] ($d.Stride * $N); [System.Runtime.InteropServices.Marshal]::Copy($d.Scan0, $b, 0, $b.Length)
    for ($i = 0; $i -lt $b.Length; $i += 4) { $b[$i] = 255; $b[$i + 1] = 255; $b[$i + 2] = 255 }
    [System.Runtime.InteropServices.Marshal]::Copy($b, 0, $d.Scan0, $b.Length); $bmp.UnlockBits($d)
    $path = Join-Path $Out ($k + ".png"); $bmp.Save($path, [System.Drawing.Imaging.ImageFormat]::Png); $bmp.Dispose()
    $made += $path
}
Write-Host ("icons: " + $made.Count)
if ($Sheet) {
    $c = 7; $cell = 180; $rows = [Math]::Ceiling($made.Count / $c)
    $s = New-Object System.Drawing.Bitmap(($c * $cell), ([int]$rows * $cell)); $h = [System.Drawing.Graphics]::FromImage($s)
    $h.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
    $h.Clear([System.Drawing.Color]::FromArgb(247, 166, 35))
    $ink = New-Object System.Drawing.Imaging.ColorMatrix; $ink.Matrix00 = $ink.Matrix11 = $ink.Matrix22 = 0.05
    $at = New-Object System.Drawing.Imaging.ImageAttributes; $at.SetColorMatrix($ink)
    for ($i = 0; $i -lt $made.Count; $i++) {
        $im = [System.Drawing.Image]::FromFile($made[$i])
        $x = ($i % $c) * $cell + 20; $y = [Math]::Floor($i / $c) * $cell + 20
        $h.DrawImage($im, (New-Object System.Drawing.Rectangle([int]$x, [int]$y, 140, 140)), 0, 0, 256, 256, [System.Drawing.GraphicsUnit]::Pixel, $at); $im.Dispose()
    }
    $h.Dispose(); $s.Save($Sheet, [System.Drawing.Imaging.ImageFormat]::Png)
}
