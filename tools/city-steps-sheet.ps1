# STEPS-1215: picture sheets from the step tools' frames (System.Drawing; python is not on this machine's PATH).
#   -Mode pair    -Old a.png -New b.png -Out sheet.png -Title "..." -LookFor "..." -Crop "x,y,w,h" (source pixels)
#                 OLD | NEW side by side, the crop box drawn on both, the zoomed crops under them, the LOOK FOR band.
#   -Mode contact -Dir folder -Filter "sv_c7_*_new.png" -Out sheet.png -Title "..." [-Cols 4] [-Captions file.tsv (file<TAB>caption)]
#   -Mode triple  -Old a.png -Mid b.png -New c.png -MidLabel "..." (three frames: OLD | the round before | NEW)
#   -Mode one     -Old a.png -Out sheet.png -Title "..." -LookFor "..." -Crop "x,y,w,h"   (a single frame and its crop)
param([string]$Mode = "pair", [string]$Old = "", [string]$New = "", [string]$Out = "", [string]$Title = "", [string]$LookFor = "",
      [string]$Crop = "", [string]$Dir = "", [string]$Filter = "*.png", [int]$Cols = 4, [string]$Captions = "",
      [string]$OldLabel = "OLD  (PSX_CITY_STEPFIX=0 = as PC125)  EDITOR", [string]$NewLabel = "NEW  (PSX_CITY_STEPFIX on)  EDITOR",
      [string]$Mid = "", [string]$MidLabel = "THE ROUND BEFORE  EDITOR")
$ErrorActionPreference = "Stop"
Add-Type -AssemblyName System.Drawing
$fontB = New-Object System.Drawing.Font("Segoe UI", 20, [System.Drawing.FontStyle]::Bold)
$font  = New-Object System.Drawing.Font("Segoe UI", 15)
$small = New-Object System.Drawing.Font("Segoe UI", 11)
$white = [System.Drawing.Brushes]::White; $black = [System.Drawing.Brushes]::Black
$red = New-Object System.Drawing.Pen([System.Drawing.Color]::Red, 4)
function Load([string]$p) { $b = [System.IO.File]::ReadAllBytes($p); $ms = New-Object System.IO.MemoryStream(,$b); return [System.Drawing.Image]::FromStream($ms) }
if ($Mode -eq "pair" -or $Mode -eq "one" -or $Mode -eq "triple") {
    $imgs = @(Load $Old); $labels = @($OldLabel)
    if ($Mode -eq "triple") { $imgs += (Load $Mid); $labels += $MidLabel }
    if ($Mode -ne "one") { $imgs += (Load $New); $labels += $NewLabel }
    $n = $imgs.Count; $W = 960; $H = [int]($W * $imgs[0].Height / $imgs[0].Width)
    $c = if ($Crop) { $Crop.Split(',') | ForEach-Object { [int]$_ } } else { @(0, 0, $imgs[0].Width, $imgs[0].Height) }
    $CH = [int]($W * $c[3] / $c[2])
    $top = 56; $band = if ($n -eq 1) { 170 } else { 76 }
    $bmp = New-Object System.Drawing.Bitmap(($W * $n), ($top + $H + 34 + $CH + $band))
    $g = [System.Drawing.Graphics]::FromImage($bmp); $g.Clear([System.Drawing.Color]::FromArgb(24, 24, 28))
    $g.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
    $g.DrawString($Title, $fontB, $white, 10, 10)
    for ($i = 0; $i -lt $n; $i++) {
        $x = $i * $W
        $g.DrawImage($imgs[$i], $x, $top, $W, $H)
        $sx = $W / $imgs[$i].Width
        $g.DrawRectangle($red, [int]($x + $c[0] * $sx), [int]($top + $c[1] * $sx), [int]($c[2] * $sx), [int]($c[3] * $sx))
        $g.FillRectangle([System.Drawing.Brushes]::Black, $x + 6, $top + 6, 14 + $labels[$i].Length * 11, 30)
        $g.DrawString($labels[$i], $font, $white, $x + 10, $top + 7)
        $g.DrawString("the red box, enlarged:", $small, $white, $x + 10, $top + $H + 8)
        $src = New-Object System.Drawing.Rectangle($c[0], $c[1], $c[2], $c[3])
        $dst = New-Object System.Drawing.Rectangle($x, ($top + $H + 34), $W, $CH)
        $g.DrawImage($imgs[$i], $dst, $src, [System.Drawing.GraphicsUnit]::Pixel)
        $g.DrawRectangle($red, $x + 2, $top + $H + 36, $W - 4, $CH - 4)
    }
    $g.FillRectangle([System.Drawing.Brushes]::Gold, 0, $top + $H + 34 + $CH, $W * $n, $band)
    $rect = New-Object System.Drawing.RectangleF(10, ($top + $H + 34 + $CH + 6), ($W * $n - 20), ($band - 8))
    $g.DrawString("LOOK FOR: $LookFor", $font, $black, $rect)
    $bmp.Save($Out, [System.Drawing.Imaging.ImageFormat]::Png); $g.Dispose(); $bmp.Dispose()
} elseif ($Mode -eq "section") {
    # -Old a_section_old.tsv -New a_section_new.tsv -Crop "ahead" (the row of the section, m ahead of the eye): the top
    # pavement's height across the travel line, OLD red, NEW green, 1 px = 2 cm across, the height scale 10 x
    $ahead = [int]$Crop
    function Rows([string]$p) { @(Import-Csv $p -Delimiter "`t" | Where-Object { [int]$_.ahead -eq $ahead } | ForEach-Object { [pscustomobject]@{ a = [double]$_.across; y = [double]$_.y; slot = $_.slot } }) }
    $ro = Rows $Old; $rn = if ($New) { Rows $New } else { @() }
    $all = @($ro) + @($rn); if ($all.Count -eq 0) { throw "no rows at ahead $ahead" }
    $ymin = ($all | Measure-Object y -Minimum).Minimum - 0.05; $ymax = ($all | Measure-Object y -Maximum).Maximum + 0.05
    $W = 1700; $H = 560; $mx = 90; $my = 70; $pw = $W - 2 * $mx; $ph = $H - 2 * $my
    $bmp = New-Object System.Drawing.Bitmap($W, $H); $g = [System.Drawing.Graphics]::FromImage($bmp); $g.Clear([System.Drawing.Color]::White)
    $g.SmoothingMode = [System.Drawing.Drawing2D.SmoothingMode]::AntiAlias
    function PX([double]$a) { [single]($mx + ($a + 16) / 32 * $pw) }
    function PY([double]$y) { [single]($my + $ph - ($y - $ymin) / ($ymax - $ymin) * $ph) }
    $grid = New-Object System.Drawing.Pen([System.Drawing.Color]::Gainsboro, 1)
    for ($a = -16; $a -le 16; $a += 2) { $g.DrawLine($grid, (PX $a), $my, (PX $a), $my + $ph); $g.DrawString("$a", $small, $black, (PX $a) - 10, $my + $ph + 4) }
    for ($y = [Math]::Ceiling($ymin * 10) / 10; $y -le $ymax; $y += 0.1) { $g.DrawLine($grid, $mx, (PY $y), $mx + $pw, (PY $y)); $g.DrawString(("{0:0.00}" -f $y), $small, $black, 8, (PY $y) - 9) }
    function Plot($rows, [System.Drawing.Color]$col) {
        $pen = New-Object System.Drawing.Pen($col, 3)
        for ($i = 1; $i -lt $rows.Count; $i++) {
            if ($rows[$i].a - $rows[$i - 1].a -gt 0.15) { continue }   # a gap in the pavement
            $g.DrawLine($pen, (PX $rows[$i - 1].a), (PY $rows[$i - 1].y), (PX $rows[$i].a), (PY $rows[$i].y))
        }
    }
    Plot $ro ([System.Drawing.Color]::Red); if ($rn.Count) { Plot $rn ([System.Drawing.Color]::Green) }
    $g.DrawString($Title, $font, $black, $mx, 8)
    $g.DrawString("metres across the travel line (- left, + right of the eye's line); height in game metres, 10 x exaggerated; RED = OLD (as PC125), GREEN = NEW", $small, $black, $mx, 36)
    if ($LookFor) { $g.DrawString($LookFor, $small, [System.Drawing.Brushes]::DarkRed, $mx, $H - 26) }
    $bmp.Save($Out, [System.Drawing.Imaging.ImageFormat]::Png); $g.Dispose(); $bmp.Dispose()
} else {
    $files = @(Get-ChildItem -Path $Dir -Filter $Filter | Sort-Object Name)
    if ($files.Count -eq 0) { throw "no frames match $Filter in $Dir" }
    $cap = @{}
    if ($Captions -and (Test-Path $Captions)) { foreach ($l in Get-Content $Captions) { $q = $l.Split("`t"); if ($q.Count -ge 2) { $cap[$q[0]] = $q[1] } } }
    $tw = 640; $th = 360; $ch = 26; $top = 50
    $rows = [int][Math]::Ceiling($files.Count / $Cols)
    $bmp = New-Object System.Drawing.Bitmap(($tw * $Cols), ($top + $rows * ($th + $ch)))
    $g = [System.Drawing.Graphics]::FromImage($bmp); $g.Clear([System.Drawing.Color]::FromArgb(24, 24, 28))
    $g.InterpolationMode = [System.Drawing.Drawing2D.InterpolationMode]::HighQualityBicubic
    $g.DrawString($Title, $fontB, $white, 10, 8)
    for ($i = 0; $i -lt $files.Count; $i++) {
        $img = Load $files[$i].FullName
        $x = ($i % $Cols) * $tw; $y = $top + [int][Math]::Floor($i / $Cols) * ($th + $ch)
        $g.DrawImage($img, $x, $y, $tw, $th); $img.Dispose()
        $key = [System.IO.Path]::GetFileNameWithoutExtension($files[$i].Name)
        $t = if ($cap.ContainsKey($key)) { $cap[$key] } else { $key }
        $g.DrawString($t, $small, $white, $x + 4, $y + $th + 3)
    }
    $bmp.Save($Out, [System.Drawing.Imaging.ImageFormat]::Png); $g.Dispose(); $bmp.Dispose()
}
Write-Host "SHEET -> $Out"
