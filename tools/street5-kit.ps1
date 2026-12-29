# STREET5 KIT (street5-1225): Codex's Charlotte_Street_R5 (house siding and shingles, the facade atlas's columns 4, 8, 15 and its
# stone and metal column 7; its column 3 is left out, today's tan brick stays), Default set only. The art stays out of this public repository: everything lands in gitignored folders, and
# a project without the kit builds and runs with the old walls (LAB "BUILDINGS: NEW MATERIALS" then says NOT IN THIS BUILD).
#
#   -Make           makes the kit out of the art package (tools/city/street5_kit.py: color corrections, both tiers; about 75 s; needs
#                   Python with numpy and Pillow). The package itself is only read.
#   -Dest <project> puts it into a project, BEFORE the texture imports of the build: StoreGen\Street5HD (TextureHDTool.Import reads it
#                   with the other HD sets) and Assets\PSXRacing\EnhancedSrc\TexEnhanced\StoreGen\Street5 (TextureTierTool.BuildMap)
#   -Remove -Dest   takes it out again (then run both imports again, or the build does)
#   powershell -NoProfile -ExecutionPolicy Bypass -File tools\street5-kit.ps1 -Dest <project>
# Classic textures, the night masks and the city tiles are not touched. Pure ASCII.
param(
    [string]$Dest = "", [switch]$Make, [switch]$Remove,
    [string]$Kit = "D:\Claude Code\street5kit",
    [string]$Python = "$env:LOCALAPPDATA\Programs\Python\Python313\python.exe",
    # Additional private maps are optional. Only desktop HD reads them.
    [string]$StreetHD = "$env:USERPROFILE\OneDrive\Documents\Game Development\PSX Assets\PSX Racing\Environment_HD\Candidates\Charlotte_PC146_Lighting\HD",
    [string]$Art = "$env:USERPROFILE\OneDrive\Documents\Game Development\PSX Assets\PSX Racing\Environment_HD\Candidates\Charlotte_Street_R5"
)
$ErrorActionPreference = "Stop"
$sets = @("city_house_detail", "city_house_shingle", "city_facade_parts", "city_facade_c04", "city_facade_c08", "city_facade_c15")
$hd = @(foreach ($s in $sets) { foreach ($m in "", "_normal", "_rough", "_ao") { "${s}_overhaul1_hd$m.png" }; if ($s -match "_c\d\d$") { "${s}_overhaul1_hd_glass.png" } })
$enh = @("Core_cityatlas.png", "city_house_detail.png", "city_house_shingle.png")
if ($Make) {
    if (-not (Test-Path -LiteralPath $Python)) { Write-Host "STREET5 FAILED no Python at $Python"; exit 1 }
    & $Python -I "$PSScriptRoot\city\street5_kit.py" -art $Art -kit $Kit | Write-Host
    if ($LASTEXITCODE -ne 0) { Write-Host "STREET5 FAILED the kit was not made"; exit 1 }
}
$pairs = @($hd | ForEach-Object { , @("$Kit\hd\$_", "StoreGen\Street5HD\$_") }) + @($enh | ForEach-Object { , @("$Kit\enh\$_", "Assets\PSXRacing\EnhancedSrc\TexEnhanced\StoreGen\Street5\$_") })
# The same live switch as the original building set. No atlas renumbering.
if ($StreetHD -and (Test-Path -LiteralPath $StreetHD -PathType Container)) {
    foreach ($column in "09","11","13","14") {
        $stem = "city_facade_c" + $column + "_overhaul1_hd"
        $files = @("", "_normal", "_rough", "_ao", "_glass") | ForEach-Object { "$stem$_.png" }
        foreach ($file in $files) {
            $pairs += ,@((Join-Path $StreetHD $file), "StoreGen\Street5HD\$file")
            $hd += $file
        }
    }
}
$gone = @($pairs | Where-Object { -not (Test-Path -LiteralPath $_[0]) })
if ($gone.Count -and -not $Remove) { Write-Host "STREET5 FAILED missing kit input: $($gone[0][0])"; exit 1 }
if (-not $Dest) { Write-Host "STREET5 OK kit: $($pairs.Count) files in $Kit"; exit 0 }
$Dest = $Dest.TrimEnd("\")
if (-not (Test-Path -LiteralPath "$Dest\Assets\PSXRacing")) { Write-Host "STREET5 FAILED no Unity project at $Dest"; exit 1 }
foreach ($p in $pairs) {
    $to = "$Dest\$($p[1])"
    if ($Remove) { foreach ($f in $to, "$to.meta") { if (Test-Path -LiteralPath $f) { Remove-Item -LiteralPath $f -Force -Confirm:$false } }; continue }
    New-Item -ItemType Directory -Force (Split-Path -Parent $to) | Out-Null
    $a = Get-Item -LiteralPath $p[0]; $b = Get-Item -LiteralPath $to -ErrorAction SilentlyContinue
    if ($null -eq $b -or $b.Length -ne $a.Length -or $b.LastWriteTimeUtc -ne $a.LastWriteTimeUtc) { Copy-Item -LiteralPath $p[0] $to -Force }
}
# a set that has left the kit since this project was staged: put aside, not deleted (the import reads *_overhaul1_hd.png alone)
foreach ($f in @(Get-ChildItem "$Dest\StoreGen\Street5HD\*_overhaul1_hd*.png" -ErrorAction SilentlyContinue)) {
    if ($hd -notcontains $f.Name) { Move-Item -LiteralPath $f.FullName "$($f.FullName).out" -Force; Write-Host "  put aside: $($f.Name)" } }
if ($Remove) { Write-Host "STREET5 OK the kit is out of $Dest"; exit 0 }
Write-Host "STREET5 OK the kit is in ${Dest}: $($hd.Count) HD files, $($enh.Count) Enhanced"
