# THE FAR MOUNTAINS' OLD | NEW PICTURES (farhills 2026-12-21): one Unity start in a sandbox, two stages, six views each.
#   powershell -NoProfile -ExecutionPolicy Bypass -File tools\farhills-shots.ps1 -Sandbox C:\Users\mcgee\PSXWork\dd\sandboxes\sbA
# It syncs this checkout's Scripts / Editor / Shaders and the nine baked rock files, builds Blue Ridge without and with the far
# mountain template, Lake Lure without it and then patches it in, shoots the same eyes of each, and makes labelled sheets.
#   -Stages "BlueRidge,LakeLure"  also: ChimneyRock, BeechGap, MtMitchell, BlowingRock (views are in Editor\FarHillsShots.cs)
#   -SheetsOnly   only the sheets again      -NoBuild  the NEW scenes stand already: pictures only
#   -Full         Lake Lure's NEW scene built whole instead of patched (also proves the granite refactor)
# Writes <sandbox>\Screenshots\farhills\{old,new,key,sheets}, farhills_log.txt, views.csv, build_*.txt. Exit code 1 = a FAULT in the log.
# Never on the owner's project, the bake project or a checkout. It takes the sandbox's AGENT_LOCK.txt and gives it back.
param([Parameter(Mandatory = $true)][string]$Sandbox, [string]$Stages = "BlueRidge,LakeLure", [string]$Who = "farhills-1221",
      [string]$Unity = "C:\Program Files\Unity\Hub\Editor\6000.5.5f1\Editor\Unity.exe", [switch]$SheetsOnly, [switch]$NoBuild, [switch]$Full)
$ErrorActionPreference = "Stop"
$wt = Split-Path -Parent $PSScriptRoot
$sb = (Resolve-Path -LiteralPath $Sandbox).Path.TrimEnd("\")
$out = "$sb\Screenshots\farhills"
function Say([string]$t) { Write-Host ("{0:HH:mm:ss} {1}" -f (Get-Date), $t) }
if ($sb -match "PSXLab|\\PSX Racing|PSX Racing-mtn|\\wt\\") { Say "REFUSED: $sb is not a sandbox"; exit 2 }
if (-not (Test-Path "$sb\Assets\PSXRacing\Editor") -or -not (Test-Path "$sb\ProjectSettings")) { Say "REFUSED: $sb is not one of the game's projects"; exit 2 }

function Make-Sheets {
    Add-Type -AssemblyName System.Drawing
    New-Item -ItemType Directory -Force "$out\sheets" | Out-Null
    $enc = [System.Drawing.Imaging.ImageCodecInfo]::GetImageEncoders() | Where-Object { $_.MimeType -eq "image/jpeg" }
    $ep = New-Object System.Drawing.Imaging.EncoderParameters 1
    $ep.Param[0] = New-Object System.Drawing.Imaging.EncoderParameter ([System.Drawing.Imaging.Encoder]::Quality), 93L
    $font = New-Object System.Drawing.Font "Arial", 26, ([System.Drawing.FontStyle]::Bold)
    $n = 0
    foreach ($l in (Get-Content "$out\views.csv" | Select-Object -Skip 1)) {
        $c = $l.Split(";"); if ($c.Count -lt 8) { continue }
        $name = $c[0]; $a = "$out\old\$name.jpg"; $b = "$out\new\$name.jpg"
        if (-not (Test-Path $a) -or -not (Test-Path $b)) { Say "no pair for $name"; continue }
        $ia = [System.Drawing.Image]::FromFile($a); $ib = [System.Drawing.Image]::FromFile($b)
        $w = [int]($ia.Width / 2); $h = [int]($ia.Height / 2); $gap = 8; $bar = 52
        # the close-up: one screen pixel = one picture pixel, centred on the rock (or on what changed)
        $cw = [Math]::Min($w, $ia.Width); $ch = [int]($w * 0.36)
        $cx = [int](([int]$c[4] + [int]$c[6]) / 2); $cy = [int](([int]$c[5] + [int]$c[7]) / 2)
        if ([int]$c[6] -le 0) { $cx = [int]($ia.Width / 2); $cy = [int]($ia.Height * 0.4) }
        $x0 = [Math]::Max(0, [Math]::Min($ia.Width - $cw, $cx - [int]($cw / 2))); $y0 = [Math]::Max(0, [Math]::Min($ia.Height - $ch, $cy - [int]($ch / 2)))
        $bmp = New-Object System.Drawing.Bitmap ($w * 2 + $gap), ($bar + $h + $bar + $ch)
        $g = [System.Drawing.Graphics]::FromImage($bmp); $g.InterpolationMode = "HighQualityBicubic"; $g.Clear([System.Drawing.Color]::Black)
        $src = New-Object System.Drawing.Rectangle $x0, $y0, $cw, $ch
        $pen = New-Object System.Drawing.Pen ([System.Drawing.Color]::Yellow), 2
        $k = 0
        foreach ($im in @($ia, $ib)) {
            $ox = $k * ($w + $gap)
            $g.DrawImage($im, $ox, $bar, $w, $h)
            $g.DrawRectangle($pen, [int]($ox + $x0 / 2), [int]($bar + $y0 / 2), [int]($cw / 2), [int]($ch / 2))
            $g.DrawImage($im, (New-Object System.Drawing.Rectangle $ox, ($bar + $h + $bar), $cw, $ch), $src, [System.Drawing.GraphicsUnit]::Pixel)
            $t = if ($k -eq 0) { "OLD (PC136's far mountains)" } else { "NEW (far mountain rock)" }
            $g.DrawString("$t   $($name -replace '_', ' ')", $font, [System.Drawing.Brushes]::Yellow, [single]($ox + 8), [single]6)
            $g.DrawString("the yellow box, pixel for pixel   $($c[1])", $font, [System.Drawing.Brushes]::White, [single]($ox + 8), [single]($bar + $h + 6))
            $k++
        }
        $bmp.Save("$out\sheets\$name.jpg", $enc, $ep); $n++
        $pen.Dispose(); $g.Dispose(); $bmp.Dispose(); $ia.Dispose(); $ib.Dispose()
    }
    Say "$n sheets in $out\sheets (editor frames with the PC tier: say so in the caption)"
}
if ($SheetsOnly) { Make-Sheets; exit 0 }

# ---- what the pictures need, before an hour is spent
foreach ($need in @("Assets\PSXRacing\Resources\TextureHDMap.asset")) {
    if (-not (Test-Path "$sb\$need")) { Say "STOP: $sb has no HD tier ($need): run hd_into_sandbox.ps1 -Dest $sb first, else these are not the PC game's pictures"; exit 3 }
}
if (-not (Get-ChildItem "$sb\Assets\StoreAssets" -Recurse -Filter "T_Photoscanned_Cliff_01_BC*" -ErrorAction SilentlyContinue | Select-Object -First 1)) { Say "STOP: the Meadow pack's cliffs are not in $sb (tools\store-assets.ps1 -Dest $sb): the rock has no texture without them"; exit 3 }
if ((Get-PSDrive C).Free / 1GB -lt 8) { Say "STOP: C: has under 8 GB free"; exit 3 }
$lock = "$sb\AGENT_LOCK.txt"
if ((Test-Path $lock) -and ((Get-Content $lock -Raw) -notmatch "^\s*(free|$Who)")) { Say "STOP: $sb is taken: $((Get-Content $lock -Raw).Trim())"; exit 3 }
if (Test-Path "$sb\Temp\UnityLockfile") { try { $fs = [IO.File]::Open("$sb\Temp\UnityLockfile", "Open", "ReadWrite", "None"); $fs.Close() } catch { Say "STOP: a Unity has $sb open"; exit 3 } }

Set-Content $lock "$Who farhills-shots $(Get-Date -Format s)" -Encoding ascii
$code = 1
try {
    foreach ($d in "Editor", "Scripts", "Shaders") {
        & robocopy "$wt\Assets\PSXRacing\$d" "$sb\Assets\PSXRacing\$d" /E /MT:8 /R:1 /W:1 /NFL /NDL /NP /NJH /NJS /XF SnowHDImport.cs SnowHDImport.cs.meta | Out-Null
        if ($LASTEXITCODE -ge 8) { throw "copy of $d failed (robocopy $LASTEXITCODE)" }
    }
    if ($sb -notmatch "sandboxes\\stage$") { Remove-Item "$sb\Assets\PSXRacing\Editor\SnowHDImport.cs", "$sb\Assets\PSXRacing\Editor\SnowHDImport.cs.meta" -ErrorAction SilentlyContinue }   # it re-imports every texture (NOTICE 17:27)
    $rocks = @(Get-ChildItem "$wt\Assets\PSXRacing\Art" -Recurse -Filter "*_rock.bytes")
    foreach ($r in $rocks) {
        $to = "$sb\Assets\PSXRacing\Art\" + $r.Directory.FullName.Substring("$wt\Assets\PSXRacing\Art\".Length)
        New-Item -ItemType Directory -Force $to | Out-Null
        Copy-Item $r.FullName, "$($r.FullName).meta" $to -Force
    }
    if ($rocks.Count -lt 9) { throw "only $($rocks.Count) baked rock files in $wt (nine expected)" }
    Say "synced; $($rocks.Count) baked rock files"
    if (-not $NoBuild) { foreach ($d in "old", "new", "key", "sheets") { if (Test-Path "$out\$d") { Remove-Item "$out\$d" -Recurse -Force } } }
    New-Item -ItemType Directory -Force $out | Out-Null
    $set = @{ PSX_PROFILE = "PC"; PSX_PC_CONTENT = "1"; PSX_HD = "1"; PSX_CAR_HD = "1"; PSX_TEX = "enhanced"; PSX_LAB_BUNDLE = "1"; PSX_MUTE = "1"; PSX_FARMTN_TEMPLATE = "0"
              FARHILLS_OUT = $out; FARHILLS_STAGES = $Stages; FARHILLS_BUILD = $(if ($NoBuild) { "0" } else { "1" }); FARHILLS_FULL = $(if ($Full) { "1" } else { "0" }) }
    foreach ($k in $set.Keys) { Set-Item "env:$k" $set[$k] }
    $t0 = Get-Date
    $p = Start-Process $Unity -PassThru -WindowStyle Hidden -ArgumentList @("-batchmode", "-projectPath", "`"$sb`"", "-buildTarget", "StandaloneWindows64",
        "-executeMethod", "PSXRacing.EditorTools.FarHillsShots.Run", "-logFile", "`"$out\unity.log`"", "-psx-mute")
    $null = $p.Handle
    Say "Unity started, pid $($p.Id); read $out\farhills_log.txt while it works"
    $p.WaitForExit(); $code = $p.ExitCode
    Say ("Unity ended after {0:N1} min, exit {1}" -f ((Get-Date) - $t0).TotalMinutes, $code)
    if (Test-Path "$out\farhills_log.txt") { Get-Content "$out\farhills_log.txt" | Select-String "FAULT|FLICKER|COST|PCLook|built in|patched|DONE" | ForEach-Object { Write-Host "  $($_.Line)" } }
    else { Say "no farhills_log.txt: it never got to the job (compile error?). Search $out\unity.log for 'error CS'"; $code = 1 }
} finally {
    Set-Content "$sb\LAST_USER.txt" $Who -Encoding ascii
    Remove-Item $lock -ErrorAction SilentlyContinue
}
if (Test-Path "$out\views.csv") { Make-Sheets }
exit $code
