# mtn-signs.ps1: ten more shop boards on the mountain towns' sign sheet (Art\LakeLure\lure_signs2.png + .json), in the empty column right of the
# others and the empty corner at the top. Trades that fit the shop windows of the kit: books, pottery, outfitters, antiques. No brands, no real shops.
# The sheet itself comes from tools\roads\lure_town2_art.py; run this after it. Running it twice changes nothing. ASCII only.
param([string]$Root = (Split-Path $PSScriptRoot -Parent))
$ErrorActionPreference = 'Stop'; Add-Type -AssemblyName System.Drawing
$dir = Join-Path $Root 'Assets\PSXRacing\Art\LakeLure'; $png = Join-Path $dir 'lure_signs2.png'; $json = Join-Path $dir 'lure_signs2.json'
$words = 'BOOKS', 'POTTERY', 'CAMPING', 'CURIOS', 'USED BOOKS', 'STONEWARE', 'WOOLENS', 'CLOCKS', 'MAPS', 'KITCHENWARE'
$boxes = @(); for ($k = 0; $k -lt 8; $k++) { $boxes += , @(772, (533 + 60 * $k), 248, 56) }; $boxes += , @(692, 6, 248, 56); $boxes += , @(692, 66, 248, 56)
$styles = @(@(@(32, 58, 44), @(236, 222, 180)), @(@(240, 232, 210), @(40, 70, 52)), @(@(70, 44, 26), @(240, 226, 190)), @(@(236, 230, 214), @(120, 40, 30)), @(@(128, 34, 30), @(246, 236, 214)), @(@(34, 50, 74), @(240, 230, 204)))
$pf = New-Object System.Drawing.Text.PrivateFontCollection; $pf.AddFontFile((Join-Path $Root 'tools\city\fonts\Overpass-Variable.ttf')); $fam = $pf.Families[0]
function Round([single]$x, [single]$y, [single]$w, [single]$h, [single]$r) { $p = New-Object System.Drawing.Drawing2D.GraphicsPath; $d = 2 * $r; $p.AddArc($x, $y, $d, $d, 180, 90); $p.AddArc($x + $w - $d, $y, $d, $d, 270, 90); $p.AddArc($x + $w - $d, $y + $h - $d, $d, $d, 0, 90); $p.AddArc($x, $y + $h - $d, $d, $d, 90, 90); $p.CloseFigure(); return , $p }
$src = [System.Drawing.Image]::FromFile($png); $W = $src.Width; $H = $src.Height; $bmp = New-Object System.Drawing.Bitmap $W, $H, ([System.Drawing.Imaging.PixelFormat]::Format32bppArgb); $g = [System.Drawing.Graphics]::FromImage($bmp)
$g.CompositingMode = 'SourceCopy'; $g.DrawImage($src, 0, 0, $W, $H); $src.Dispose()
$j = Get-Content $json -Raw | ConvertFrom-Json; $names = @($j.names | Where-Object { $_ -notlike 'more*' }); $uv = @($j.uv)[0..(4 * $names.Count - 1)]
$S = 4   # drawn four times as large, then brought down
for ($k = 0; $k -lt $words.Count; $k++) {
    $b = $boxes[$k]; $st = $styles[$k % $styles.Count]; $big = New-Object System.Drawing.Bitmap ($b[2] * $S), ($b[3] * $S), ([System.Drawing.Imaging.PixelFormat]::Format32bppArgb); $q = [System.Drawing.Graphics]::FromImage($big); $q.SmoothingMode = 'AntiAlias'; $q.PixelOffsetMode = 'Half'
    $edge = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(255, 40, 28, 20)); $bg = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(255, $st[0][0], $st[0][1], $st[0][2])); $fg = New-Object System.Drawing.SolidBrush ([System.Drawing.Color]::FromArgb(255, $st[1][0], $st[1][1], $st[1][2]))
    $q.FillPath($edge, (Round 0 0 ($b[2] * $S) ($b[3] * $S) (6 * $S))); $q.FillPath($bg, (Round (4 * $S) (4 * $S) (($b[2] - 8) * $S) (($b[3] - 8) * $S) (3 * $S)))
    # the letters as an outline: capitals 26 pixels high (24 where the word is long), a line round them for the weight of the other boards
    $p = New-Object System.Drawing.Drawing2D.GraphicsPath; $p.AddString($words[$k], $fam, 0, (36 * $S), (New-Object System.Drawing.PointF 0, 0), [System.Drawing.StringFormat]::GenericTypographic)
    $r = $p.GetBounds(); $cap = [math]::Min((26 * $S) / $r.Height, (($b[2] - 26) * $S) / $r.Width); $m = New-Object System.Drawing.Drawing2D.Matrix; $m.Translate((($b[2] * $S) / 2), (($b[3] * $S) / 2)); $m.Scale($cap, $cap); $m.Translate((-($r.X + $r.Width / 2)), (-($r.Y + $r.Height / 2))); $p.Transform($m)
    $q.FillPath($fg, $p); $pen = New-Object System.Drawing.Pen $fg, ([single](1.5 * $S)); $pen.LineJoin = 'Round'; $q.DrawPath($pen, $p); $q.Dispose()
    # box filter, colours weighted by their cover
    for ($y = 0; $y -lt $b[3]; $y++) { for ($x = 0; $x -lt $b[2]; $x++) { $a = 0; $cr = 0; $cg = 0; $cb = 0; for ($i = 0; $i -lt $S; $i += 1) { for ($n = 0; $n -lt $S; $n += 1) { $c = $big.GetPixel($x * $S + $n, $y * $S + $i); $a += $c.A; $cr += $c.R * $c.A; $cg += $c.G * $c.A; $cb += $c.B * $c.A } }; if ($a -gt 0) { $bmp.SetPixel($b[0] + $x, $b[1] + $y, [System.Drawing.Color]::FromArgb([int]($a / ($S * $S)), [int]($cr / $a), [int]($cg / $a), [int]($cb / $a))) } else { $bmp.SetPixel($b[0] + $x, $b[1] + $y, [System.Drawing.Color]::FromArgb(0, 0, 0, 0)) } } }
    $big.Dispose(); $names += ('more{0:00}' -f $k); $uv += [math]::Round($b[0] / $W, 6); $uv += [math]::Round(1 - ($b[1] + $b[3]) / $H, 6); $uv += [math]::Round($b[2] / $W, 6); $uv += [math]::Round($b[3] / $H, 6)
}
$g.Dispose(); $bmp.Save("$png.new", [System.Drawing.Imaging.ImageFormat]::Png); $bmp.Dispose(); Move-Item -Force "$png.new" $png
$o = [ordered]@{ note = $j.note; shops = $j.shops; more = $words; names = $names; uv = $uv }
[System.IO.File]::WriteAllText($json, ($o | ConvertTo-Json -Compress -Depth 4)); "$($words.Count) boards added; $($names.Count) faces"
