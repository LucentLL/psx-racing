# bldgmtn-1221: stage the owner's mountain building kit (Codex, 2026-12-21, delivery R3: 4 village shopfronts, 4 cabins, the lakeside inn, the church,
# a porch bay) and the HD sets of the mountain town's own textures (t2_*) for a Unity project. The art is his and stays out of the public
# repo: everything lands in gitignored folders (StoreGen, Assets/StoreAssets, Assets/PSXRacing/HDSrc).
#   1. once (again with -Force): the delivery's Models/Mountain/*.glb and HD/Mountain/*.png come out of the zip into -Stage; node
#      (tools/roads/mtn_kit_extract.mjs) turns the models into <Stage>/geo/*.mkb and their maps into <Stage>/raw; the three texture tiers
#      are made from those: HD as delivered (<Stage>/hd/<name>_overhaul1_hd*.png, roughness and AO split from the packed map), Classic a quarter.
#   2. into -Dest: StoreGen/MtnKit/geo + mats.json (the stage builder reads them: Editor/PSXRacingBuilder.MtnKit.cs), StoreGen/MtnKitHD
#      (TextureHDTool.Import reads it with the other HD sets), Assets/StoreAssets/Gen/MtnKit (the Classic textures the materials wear).
#   -Sandbox: also the HD sets straight into Assets/PSXRacing/HDSrc/TexHD with their import settings and rows in TextureHDMap.asset, for an
#      editor sandbox that hd_into_sandbox.ps1 prepared (the slow importer is skipped; never for the player build).
# Without this step the builder makes the generated town (its fallback on a checkout or a build without the kit).
# Pure ASCII. Usage: powershell -NoProfile -ExecutionPolicy Bypass -File tools\mtn-kit.ps1 -Dest <project> [-Sandbox] [-Force]
param(
    [Parameter(Mandatory = $true)][string]$Dest,
    [string]$Zip = "C:\Users\mcgee\OneDrive\Documents\Game Development\PSX Assets\PSX Racing\Carolina_Fidelity_R3.zip",
    [string]$Zip2 = "C:\Users\mcgee\OneDrive\Documents\Game Development\PSX Assets\PSX Racing\Carolina_Residential_R4.zip",
    [string]$Stage = "C:\Users\mcgee\PSXWork\dd\kits\mtnkit",
    [switch]$Sandbox, [switch]$Force
)
$ErrorActionPreference = "Stop"
$repo = Split-Path -Parent $PSScriptRoot
$Dest = $Dest.TrimEnd("\")
if (-not (Test-Path "$Dest\Assets\PSXRacing")) { Write-Host "MTNKIT FAILED no Unity project at $Dest"; exit 1 }
$stampFile = "$Stage\stage.txt"; $want = "mtnkit-6"
if ($Force -or -not (Test-Path $stampFile) -or (Get-Content $stampFile -Raw).Trim() -ne $want) {
    if (-not (Test-Path $Zip)) { Write-Host "MTNKIT FAILED no delivery at $Zip"; exit 1 }
    New-Item -ItemType Directory -Force "$Stage\glb", "$Stage\glb2", "$Stage\hd", "$Stage\classic", "$Stage\night" | Out-Null
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    $z = [IO.Compression.ZipFile]::OpenRead($Zip)
    try {
        foreach ($e in $z.Entries) {
            if ($e.FullName -match "^Models/Mountain/([^/]+\.glb)$") { [IO.Compression.ZipFileExtensions]::ExtractToFile($e, "$Stage\glb\$($Matches[1])", $true) }
            elseif ($e.FullName -match "^HD/Mountain/([^/]+\.png)$") { [IO.Compression.ZipFileExtensions]::ExtractToFile($e, "$Stage\hd\$($Matches[1])", $true) }
        }
    } finally { $z.Dispose() }
    # R4 (2026-12-21): the frame farmhouse, and better sheets for the town's own five surfaces (t2_*). Without that zip the kit is complete without it.
    if (Test-Path $Zip2) {
        $z = [IO.Compression.ZipFile]::OpenRead($Zip2)
        try {
            foreach ($e in $z.Entries) {
                if ($e.FullName -match "/Models/Mountain/(mtn_cabin_kit_farmhouse\.glb)$") { [IO.Compression.ZipFileExtensions]::ExtractToFile($e, "$Stage\glb2\$($Matches[1])", $true) }
                elseif ($e.FullName -match "R4/HD/Mountain/([^/]+\.png)$") { [IO.Compression.ZipFileExtensions]::ExtractToFile($e, "$Stage\hd\$($Matches[1])", $true) }
            }
        } finally { $z.Dispose() }
    } else { Write-Host "MTNKIT note: no $Zip2 (the farmhouse and the R4 sheets are left out)" }
    & node "$repo\tools\roads\mtn_kit_extract.mjs" "$Stage\glb" $Stage "$Stage\glb2" | Write-Host
    if ($LASTEXITCODE -ne 0) { Write-Host "MTNKIT FAILED the extraction"; exit 1 }
    Add-Type -ReferencedAssemblies System.Drawing -TypeDefinition @"
using System; using System.Drawing; using System.Drawing.Imaging; using System.Runtime.InteropServices;
public static class MkPng {
  static byte[] Read(string p, out int w, out int h) { using (var b = new Bitmap(p)) { w = b.Width; h = b.Height; var d = b.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb); var o = new byte[w * h * 4]; for (int y = 0; y < h; y++) Marshal.Copy(d.Scan0 + y * d.Stride, o, y * w * 4, w * 4); b.UnlockBits(d); return o; } }
  static void Write(string p, byte[] a, int w, int h, bool alpha) { using (var b = new Bitmap(w, h, alpha ? PixelFormat.Format32bppArgb : PixelFormat.Format24bppRgb)) { int bpp = alpha ? 4 : 3; var d = b.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.WriteOnly, b.PixelFormat); var row = new byte[w * bpp]; for (int y = 0; y < h; y++) { for (int x = 0; x < w; x++) { int i = (y * w + x) * 4; row[x * bpp] = a[i]; row[x * bpp + 1] = a[i + 1]; row[x * bpp + 2] = a[i + 2]; if (alpha) row[x * bpp + 3] = a[i + 3]; } Marshal.Copy(row, 0, d.Scan0 + y * d.Stride, row.Length); } b.UnlockBits(d); b.Save(p, ImageFormat.Png); } }
  // the mean of the source pixels under each new one (a tile's edges stay its own: nothing is read past them)
  public static void Shrink(string src, string dst, int w, int h, bool alpha) { int sw, sh; var s = Read(src, out sw, out sh); var o = new byte[w * h * 4];
    for (int y = 0; y < h; y++) for (int x = 0; x < w; x++) { int x0 = x * sw / w, x1 = Math.Max(x0 + 1, (x + 1) * sw / w), y0 = y * sh / h, y1 = Math.Max(y0 + 1, (y + 1) * sh / h); long b = 0, g = 0, r = 0, a = 0, n = 0; for (int j = y0; j < y1; j++) for (int i = x0; i < x1; i++) { int k = (j * sw + i) * 4; int al = alpha ? s[k + 3] : 255; b += s[k] * al; g += s[k + 1] * al; r += s[k + 2] * al; a += al; n++; } int q = (y * w + x) * 4; if (a > 0) { o[q] = (byte)(b / a); o[q + 1] = (byte)(g / a); o[q + 2] = (byte)(r / a); } o[q + 3] = (byte)(a / n); }
    Write(dst, o, w, h, alpha); }
  // one channel of the packed map (0 red = AO, 1 green = roughness) as a grey picture
  public static void Channel(string src, string dst, int ch) { int w, h; var s = Read(src, out w, out h); for (int i = 0; i < w * h; i++) { byte v = s[i * 4 + (2 - ch)]; s[i * 4] = s[i * 4 + 1] = s[i * 4 + 2] = v; } Write(dst, s, w, h, false); }
  public static void Size(string src, out int w, out int h) { using (var b = new Bitmap(src)) { w = b.Width; h = b.Height; } }
  // the sash sheet's glass (3 x 2 windows) for the night, as PSX/Lit reads a window mask: red = the pane (not its bars), green = the
  // window's own number over its WHOLE cell, bars and frame too (the shader's draw of which are lit at this hour: the number at a pane's filtered edge must
  // be the pane's own - with 0 under the bars every dark window showed its outline lit), blue 0 = a home's warm light
  // (a step of 42: PSX/Lit draws frac(number x 7.13), and 42 spreads the six windows evenly over it; 37 gave all six one draw - whole houses lit or dark)
  public static void SashNight(string dst, int n) { var o = new byte[n * n * 4]; for (int i = 3; i < o.Length; i += 4) o[i] = 255; int[] up = { 3, 1, 3, 3, 1, 3 }, dn = { 3, 1, 1, 3, 1, 1 }, rows = { 2, 1, 1, 2, 1, 1 };
    for (int y = 0; y < n; y++) for (int x = 0; x < n; x++) { double u = (x + 0.5) / n * 3, v = (y + 0.5) / n * 2; int c = (int)u, r = (int)v; double fu = u - c, fv = v - r; int id = r * 3 + c, q = (y * n + x) * 4; o[q + 1] = (byte)(23 + 42 * id); double gx = (fu - 0.10) / 0.80; if (gx <= 0 || gx >= 1) continue; bool upper = fv > 0.06 && fv < 0.455, lower = fv > 0.49 && fv < 0.915; if (!upper && !lower) continue;
      double gy = upper ? (fv - 0.06) / 0.395 : (fv - 0.49) / 0.425; int cols = upper ? up[id] : dn[id], rw = rows[id]; double bx = gx * cols, by = gy * rw; bool bar = (cols > 1 && Math.Abs(bx - Math.Round(bx)) < 0.045 * cols / 3.0 && Math.Round(bx) > 0 && Math.Round(bx) < cols) || (rw > 1 && Math.Abs(by - Math.Round(by)) < 0.035 && Math.Round(by) > 0 && Math.Round(by) < rw); if (!bar) o[q + 2] = 255; } Write(dst, o, n, n, false); }
  public static void Flat(string dst, int n, byte v) { var o = new byte[n * n * 4]; for (int i = 0; i < o.Length; i += 4) { o[i] = o[i + 1] = o[i + 2] = v; o[i + 3] = 255; } Write(dst, o, n, n, false); }
}
"@
    foreach ($f in Get-ChildItem "$Stage\raw" -Filter "*_color.png") {
        $k = $f.Name -replace "_color\.png$", ""; $w = 0; $h = 0; [MkPng]::Size($f.FullName, [ref]$w, [ref]$h)
        $alpha = $k -eq "mk_railcard"
        [MkPng]::Shrink($f.FullName, "$Stage\classic\$k.png", [Math]::Max(48, [int]($w / 4)), [Math]::Max(48, [int]($h / 4)), $alpha)
        Copy-Item $f.FullName "$Stage\hd\${k}_overhaul1_hd.png" -Force
        Copy-Item "$Stage\raw\${k}_normal.png" "$Stage\hd\${k}_overhaul1_hd_normal.png" -Force
        [MkPng]::Channel("$Stage\raw\${k}_orm.png", "$Stage\hd\${k}_overhaul1_hd_ao.png", 0)
        [MkPng]::Channel("$Stage\raw\${k}_orm.png", "$Stage\hd\${k}_overhaul1_hd_rough.png", 1)
    }
    [MkPng]::SashNight("$Stage\night\mk_sash_night.png", 628); [MkPng]::Flat("$Stage\night\mk_face_night.png", 16, 220)
    Set-Content $stampFile $want -Encoding ascii
    Write-Host "MTNKIT staged: $(@(Get-ChildItem "$Stage\geo").Count) models, $(@(Get-ChildItem "$Stage\classic").Count) kit textures, $(@(Get-ChildItem "$Stage\hd" -Filter *_overhaul1_hd.png).Count) HD sets in $Stage"
}
# ---- into the project
$md5 = [Security.Cryptography.MD5]::Create()
function Guid32([string]$s) { ([BitConverter]::ToString($md5.ComputeHash([Text.Encoding]::UTF8.GetBytes("mtnkit/" + $s))) -replace "-", "").ToLower() }
function Put([string]$from, [string]$to) { $a = Get-Item $from; $b = Get-Item $to -ErrorAction SilentlyContinue; if (-not $b -or $b.Length -ne $a.Length -or $b.LastWriteTimeUtc -lt $a.LastWriteTimeUtc) { Copy-Item $from $to -Force; $script:nput++ } }
$nput = 0
New-Item -ItemType Directory -Force "$Dest\StoreGen\MtnKit\geo", "$Dest\StoreGen\MtnKitHD", "$Dest\Assets\StoreAssets\Gen\MtnKit" | Out-Null
foreach ($f in Get-ChildItem "$Stage\geo" -Filter *.mkb) { Put $f.FullName "$Dest\StoreGen\MtnKit\geo\$($f.Name)" }
Put "$Stage\mats.json" "$Dest\StoreGen\MtnKit\mats.json"
$gen = "$Dest\Assets\StoreAssets\Gen\MtnKit"
foreach ($f in @(Get-ChildItem "$Stage\classic" -Filter *.png) + @(Get-ChildItem "$Stage\night" -Filter *.png)) { Put $f.FullName "$gen\$($f.Name)" }
if (-not $Sandbox) {
    foreach ($f in Get-ChildItem "$Stage\hd" -Filter *.png) { Put $f.FullName "$Dest\StoreGen\MtnKitHD\$($f.Name)" }
} else {
    $hd = "$Dest\Assets\PSXRacing\HDSrc\TexHD"; $mapFile = "$Dest\Assets\PSXRacing\Resources\TextureHDMap.asset"
    if (-not (Test-Path $mapFile)) { Write-Host "MTNKIT FAILED -Sandbox needs hd_into_sandbox.ps1 first (no TextureHDMap.asset in $Dest)"; exit 1 }
    $tpl = @{ "" = Get-Content "$hd\brick_paver_walk.png.meta" -Raw; "_normal" = Get-Content "$hd\brick_paver_walk_normal.png.meta" -Raw; "_rough" = Get-Content "$hd\brick_paver_walk_rough.png.meta" -Raw; "_ao" = Get-Content "$hd\brick_paver_walk_ao.png.meta" -Raw }
    $cTpl = "$Dest\Assets\StoreAssets\Gen\HouseMix\house_brick_red.png.meta"
    $rows = @()
    foreach ($f in Get-ChildItem "$Stage\hd" -Filter "*_overhaul1_hd.png") {
        $k = $f.Name -replace "_overhaul1_hd\.png$", ""
        # the game texture it stands for: the kit's own Classic one, or the town's committed art
        $orig = @("$gen\$k.png", "$Dest\Assets\PSXRacing\Art\LakeLure\Tex2\$k.png", "$Dest\Assets\PSXRacing\Art\LakeLure\Tex\$k.png") | Where-Object { Test-Path $_ } | Select-Object -First 1
        if (-not $orig) { Write-Host "MTNKIT note: no game texture named $k"; continue }
        if ($orig -like "$gen*") {
            if (-not (Test-Path "$orig.meta") -and (Test-Path $cTpl)) {
                $m = (Get-Content $cTpl -Raw) -replace "(?m)^guid: \w+", "guid: $(Guid32 $k)"
                if ($k -eq "mk_railcard") { $m = $m -replace "alphaUsage: 0", "alphaUsage: 1" -replace "alphaIsTransparency: 0", "alphaIsTransparency: 1" }
                [IO.File]::WriteAllText("$orig.meta", $m)
            }
        }
        $og = [regex]::Match((Get-Content "$orig.meta" -Raw), "(?m)^guid: (\w+)").Groups[1].Value
        foreach ($s in "", "_normal", "_rough", "_ao") {
            $from = "$Stage\hd\${k}_overhaul1_hd$s.png"; $to = "$hd\$k$s.png"; if (-not (Test-Path $from)) { continue }
            Put $from $to
            if (-not (Test-Path "$to.meta")) { [IO.File]::WriteAllText("$to.meta", ($tpl[$s] -replace "(?m)^guid: \w+", "guid: $(Guid32 "hd/$k$s")")) }
        }
        $rows += "  - original: {fileID: 2800000, guid: $og, type: 3}`n    key: $k"
    }
    foreach ($nm in "mk_sash_night", "mk_face_night") { if (-not (Test-Path "$gen\$nm.png.meta") -and (Test-Path $cTpl)) { [IO.File]::WriteAllText("$gen\$nm.png.meta", ((Get-Content $cTpl -Raw) -replace "(?m)^guid: \w+", "guid: $(Guid32 $nm)" -replace "sRGBTexture: 1", "sRGBTexture: 0")) } }
    $map = (Get-Content $mapFile -Raw) -replace "`r`n", "`n"; $add = @($rows | Where-Object { $map -notmatch ("(?m)^    key: " + [regex]::Escape(($_ -split "key: ")[1]) + "$") })
    if ($add.Count -gt 0) { $map = $map -replace "(?m)^  roads:", (($add -join "`n") + "`n  roads:"); [IO.File]::WriteAllText($mapFile, $map) }
    Write-Host "MTNKIT sandbox: $($rows.Count) HD sets, $($add.Count) rows added to the HD map"
}
Write-Host "MTNKIT OK ${Dest}: $nput files written"
