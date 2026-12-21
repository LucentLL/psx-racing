# truth-1220: stage the baked county pavement for a Unity project (the county's data stays out of the public repo:
# Assets/PSXRacing/Resources/county_pavement.bytes is gitignored; the game ships only meshes built from it).
#   1. bakes it once (again with -Force) with tools\city\county_pavement.py from the local GeoPackage into -Baked
#      (outside the repo; the tool refuses an output inside the repo);
#   2. copies county_pavement.bytes into <Dest>\Assets\PSXRacing\Resources\.
# Credit: Mecklenburg County GIS. Never query the county's live map services.
# Pure ASCII. Usage: powershell -NoProfile -ExecutionPolicy Bypass -File tools\county-pavement.ps1 -Dest <project> [-Force]
param(
    [Parameter(Mandatory = $true)][string]$Dest,
    [string]$Gpkg = "C:\Users\mcgee\PSXWork\county_pavement_2026-11-27\Impervious_RightOfWay.gpkg",
    [string]$Baked = "C:\Users\mcgee\PSXWork\county_pavement_2026-11-27\baked",
    [string]$Places = "",
    [switch]$Force
)
$ErrorActionPreference = "Stop"
$repo = Split-Path -Parent $PSScriptRoot
if (-not (Test-Path "$Dest\Assets\PSXRacing")) { Write-Host "FAILED no Unity project at $Dest"; exit 1 }
if (-not (Test-Path $Gpkg)) { Write-Host "FAILED no county GeoPackage at $Gpkg"; exit 1 }
$bin = Join-Path $Baked "county_pavement.bytes"
if ($Force -or -not (Test-Path $bin)) {
    $args2 = @("-3", "$repo\tools\city\county_pavement.py", "--gpkg", $Gpkg, "--out", $Baked, "--map", "$repo\Assets\PSXRacing\Resources\charlotte_city.bytes")
    if ($Places -ne "") { $args2 += @("--places", $Places) }
    & py @args2
    if (-not (Test-Path $bin)) { Write-Host "FAILED the bake wrote no $bin"; exit 1 }
}
$res = "$Dest\Assets\PSXRacing\Resources"
New-Item -ItemType Directory -Force $res | Out-Null
Copy-Item $bin "$res\county_pavement.bytes" -Force
Write-Host ("staged: {0} ({1:N0} bytes) -> {2}" -f $bin, (Get-Item $bin).Length, "$res\county_pavement.bytes")
# (round 2) the road sides per edge, for PSX_CITY_SURVEYWALKS (CityMeshes.SurveyWalks)
$wk = Join-Path $Baked "county_walks.bytes"
if (-not (Test-Path $wk)) { & py -3 "$repo\tools\city\county_pavement.py" --gpkg $Gpkg --out $Baked --map "$repo\Assets\PSXRacing\Resources\charlotte_city.bytes" --walks-only }
if (Test-Path $wk) { Copy-Item $wk "$res\county_walks.bytes" -Force; Write-Host ("staged: {0} ({1:N0} bytes)" -f $wk, (Get-Item $wk).Length) } else { Write-Host "FAILED no $wk"; exit 1 }
