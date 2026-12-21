# truth-1220 / integ-1221: stage the county survey's products for a Unity project. The county's data stays out of the
# public repo AND out of every player: the game reads only its own WALK PLAN (Resources/charlotte_walkplan.bytes, the
# walk builder's decisions per map edge side; no county geometry), which is gitignored and staged by this script.
#
#   -WalkPlan (the bake): writes <Baked>\charlotte_walkplan.bytes with tools\city\walk_plan.py from county_walks.bytes
#             (made once from the local GeoPackage by tools\city\county_pavement.py --walks-only), copies it into
#             <Dest>\Assets\PSXRacing\Resources\ and REMOVES county_walks.bytes / county_pavement.bytes (+ .meta) there.
#   -LotPlan  (DRIVES-1221, PSX_CITY_SURVEYLOTS bake): writes <Baked>\charlotte_lotplan.bytes with tools\city\survey_lots.py
#             from the county's Single Family / Commercial impervious GeoPackages (if missing or -Force) and copies it to
#             <Dest>\CityPlan\ - OUTSIDE Assets: it holds outlines, so it is read at the bake only and never enters a player.
#   -County   (editor tools only: JOUTLINE / SURVEYWIDTH experiments): also copies the county's own two files. Never for
#             a bake or a player build.
# Credit: Mecklenburg County GIS. Never query the county's live map services.
# Pure ASCII. Usage: powershell -NoProfile -ExecutionPolicy Bypass -File tools\county-pavement.ps1 -Dest <project> -WalkPlan [-Force]
param(
    [Parameter(Mandatory = $true)][string]$Dest,
    [string]$Gpkg = "C:\Users\mcgee\PSXWork\county_pavement_2026-11-27\Impervious_RightOfWay.gpkg",
    [string]$Baked = "C:\Users\mcgee\PSXWork\county_pavement_2026-11-27\baked",
    [string]$Places = "",
    [switch]$WalkPlan, [switch]$County, [switch]$LotPlan, [switch]$Force
)
$ErrorActionPreference = "Stop"
$repo = Split-Path -Parent $PSScriptRoot
if (-not (Test-Path "$Dest\Assets\PSXRacing")) { Write-Host "FAILED no Unity project at $Dest"; exit 1 }
if (-not $WalkPlan -and -not $County -and -not $LotPlan) { Write-Host "FAILED say -WalkPlan / -LotPlan (the bake) or -County (editor tools)"; exit 1 }
if ($LotPlan) {
    $lp = Join-Path $Baked "charlotte_lotplan.bytes"
    if ($Force -or -not (Test-Path $lp)) {
        & py -3 "$repo\tools\city\survey_lots.py" --map "$repo\Assets\PSXRacing\Resources\charlotte_city.bytes" --out $lp
        if (-not (Test-Path $lp)) { Write-Host "FAILED no $lp"; exit 1 }
    }
    New-Item -ItemType Directory -Force "$Dest\CityPlan" | Out-Null
    Copy-Item $lp "$Dest\CityPlan\charlotte_lotplan.bytes" -Force
    Write-Host ("staged: {0} ({1:N0} bytes) -> {2}" -f $lp, (Get-Item $lp).Length, "$Dest\CityPlan\charlotte_lotplan.bytes")
    # the PAVED MASK (4 m cells, no outline): the one survey product that ships, for trees planted live in a player
    $mk = Join-Path $Baked "charlotte_lotmask.bytes"
    & py -3 "$repo\tools\city\lot_mask.py" $lp $mk
    if (-not (Test-Path $mk)) { Write-Host "FAILED no $mk"; exit 1 }
    New-Item -ItemType Directory -Force "$Dest\Assets\PSXRacing\Resources" | Out-Null; Copy-Item $mk "$Dest\Assets\PSXRacing\Resources\charlotte_lotmask.bytes" -Force
    Write-Host ("staged: {0} ({1:N0} bytes) -> {2}" -f $mk, (Get-Item $mk).Length, "$Dest\Assets\PSXRacing\Resources\charlotte_lotmask.bytes")
    if (-not $WalkPlan -and -not $County) { exit 0 }
}
$res = "$Dest\Assets\PSXRacing\Resources"
New-Item -ItemType Directory -Force $res | Out-Null
$map = "$repo\Assets\PSXRacing\Resources\charlotte_city.bytes"
$wk = Join-Path $Baked "county_walks.bytes"
if ($Force -or -not (Test-Path $wk)) {
    if (-not (Test-Path $Gpkg)) { Write-Host "FAILED no county GeoPackage at $Gpkg"; exit 1 }
    & py -3 "$repo\tools\city\county_pavement.py" --gpkg $Gpkg --out $Baked --map $map --walks-only
    if (-not (Test-Path $wk)) { Write-Host "FAILED no $wk"; exit 1 }
}
if ($WalkPlan) {
    $plan = Join-Path $Baked "charlotte_walkplan.bytes"
    & py -3 "$repo\tools\city\walk_plan.py" $wk $plan
    if (-not (Test-Path $plan)) { Write-Host "FAILED no $plan"; exit 1 }
    Copy-Item $plan "$res\charlotte_walkplan.bytes" -Force
    Write-Host ("staged: {0} ({1:N0} bytes) -> {2}" -f $plan, (Get-Item $plan).Length, "$res\charlotte_walkplan.bytes")
    if (-not $County) {
        foreach ($f in "county_walks.bytes", "county_walks.bytes.meta", "county_pavement.bytes", "county_pavement.bytes.meta") {
            if (Test-Path "$res\$f") { Remove-Item "$res\$f" -Force; Write-Host "removed from Resources: $f" }
        }
    }
}
if ($County) {
    $bin = Join-Path $Baked "county_pavement.bytes"
    if ($Force -or -not (Test-Path $bin)) {
        $args2 = @("-3", "$repo\tools\city\county_pavement.py", "--gpkg", $Gpkg, "--out", $Baked, "--map", $map)
        if ($Places -ne "") { $args2 += @("--places", $Places) }
        & py @args2
    }
    Copy-Item $bin "$res\county_pavement.bytes" -Force; Copy-Item $wk "$res\county_walks.bytes" -Force
    Write-Host "staged the county's own files (EDITOR TOOLS ONLY - never bake or build a player with them)"
}
