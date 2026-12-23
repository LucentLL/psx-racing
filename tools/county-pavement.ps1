# truth-1220 / integ-1221: stage the county survey's products for a Unity project. The county's data stays out of the
# public repo AND out of every player: the game reads only its own WALK PLAN (Resources/charlotte_walkplan.bytes, the
# walk builder's decisions per map edge side; no county geometry), which is gitignored and staged by this script.
#
#   -WalkPlan (the bake): writes <Baked>\charlotte_walkplan.bytes with tools\city\walk_plan.py from county_walks.bytes
#             (made once from the local GeoPackage by tools\city\county_pavement.py --walks-only), copies it into
#             <Dest>\Assets\PSXRacing\Resources\ and REMOVES county_walks.bytes / county_pavement.bytes (+ .meta) there.
#   -LanePlan (lanes-1221, with or without -WalkPlan): writes <Baked>\charlotte_laneplan.bytes with tools\city\lane_plan.py
#             from county_walks.bytes and the map (the game's lane decisions per edge: lanes, centre, kerb line; no county
#             geometry) and copies it into Resources; read only with PSX_CITY_SURVEYLANES=1.
#   -LotPlan  (DRIVES-1221, PSX_CITY_SURVEYLOTS bake): writes <Baked>\charlotte_lotplan.bytes with tools\city\survey_lots.py
#             from the county's Single Family / Commercial impervious GeoPackages (if missing or -Force) and copies it to
#             <Dest>\CityPlan\ - OUTSIDE Assets: it holds outlines, so it is read at the bake only and never enters a player.
#   -PhotoPlans (MEDIANS-1222, the bake AND the player: trims, stop bars and signals are worked out in both): copies the three
#             plans read off the public overhead photos (decisions only, no picture and no outline) from <Baked>\ into Resources:
#             charlotte_medianplan.bytes (PSX_CITY_MEDIANSOLID), charlotte_crosswalks.bytes (PSX_CITY_CROSSPLAN) and
#             charlotte_mouths.bytes (PSX_CITY_MOUTHPLAN).
#   -County   (editor tools only: JOUTLINE / SURVEYWIDTH experiments): also copies the county's own two files. Never for
#             a bake or a player build.
# Credit: Mecklenburg County GIS. Never query the county's live map services.
# Pure ASCII. Usage: powershell -NoProfile -ExecutionPolicy Bypass -File tools\county-pavement.ps1 -Dest <project> -WalkPlan [-LanePlan] [-LotPlan] [-NoPatchPlan] [-Force]
param(
    [Parameter(Mandatory = $true)][string]$Dest,
    [string]$Gpkg = "C:\Users\mcgee\PSXWork\county_pavement_2026-11-27\Impervious_RightOfWay.gpkg",
    [string]$Baked = "C:\Users\mcgee\PSXWork\county_pavement_2026-11-27\baked",
    [string]$Places = "",
    [string]$PatchPlan = "",
    [switch]$WalkPlan, [switch]$LanePlan, [switch]$LotPlan, [switch]$County, [switch]$Force, [switch]$NoPatchPlan, [switch]$PhotoPlans
)
$ErrorActionPreference = "Stop"
$repo = Split-Path -Parent $PSScriptRoot
if (-not (Test-Path "$Dest\Assets\PSXRacing")) { Write-Host "FAILED no Unity project at $Dest"; exit 1 }
if (-not $WalkPlan -and -not $LanePlan -and -not $LotPlan -and -not $County -and -not $PhotoPlans) { Write-Host "FAILED say -WalkPlan / -LanePlan / -LotPlan / -PhotoPlans (the bake) or -County (editor tools)"; exit 1 }
if ($PhotoPlans) {
    $rs = "$Dest\Assets\PSXRacing\Resources"
    foreach ($f in "charlotte_medianplan.bytes", "charlotte_crosswalks.bytes", "charlotte_mouths.bytes") {
        $src = Join-Path $Baked $f
        if (-not (Test-Path $src)) { Write-Host "FAILED no $src"; exit 1 }
        Copy-Item $src "$rs\$f" -Force
        Write-Host ("staged: {0} ({1:N0} bytes) -> {2}" -f $src, (Get-Item $src).Length, "$rs\$f")
    }
    if (-not $WalkPlan -and -not $LanePlan -and -not $LotPlan -and -not $County) { exit 0 }
}
if ($LotPlan) {
    $lp = Join-Path $Baked "charlotte_lotplan.bytes"
    if ($Force -or -not (Test-Path $lp)) {
        & py -3 "$repo\tools\city\survey_lots.py" --map "$repo\Assets\PSXRacing\Resources\charlotte_city.bytes" --out $lp
        if (-not (Test-Path $lp)) { Write-Host "FAILED no $lp"; exit 1 }
    }
    # (ROADSALL-16) the paved Uptown disc's private walks and plazas out of the car parks' asphalt (kind 3, concrete)
    $lw = Join-Path $Baked "charlotte_lotplan_walks.bytes"
    if (Test-Path $lw) { Remove-Item $lw -Force }
    & py -3 "$repo\tools\city\lot_walks.py" $lp $lw --map "$repo\Assets\PSXRacing\Resources\charlotte_city.bytes"
    if (-not (Test-Path $lw)) { Write-Host "FAILED no $lw"; exit 1 }
    # (ROADSALL 12-23) asphalt only where something says that cars stand there; the plazas, patios and small drives are light paving
    $lc = Join-Path $Baked "charlotte_lotplan_cars.bytes"
    if (Test-Path $lc) { Remove-Item $lc -Force }
    & py -3 "$repo\tools\city\lot_cars.py" $lw $lc --map "$repo\Assets\PSXRacing\Resources\charlotte_city.bytes"
    if (-not (Test-Path $lc)) { Write-Host "FAILED no $lc"; exit 1 }
    $lp = $lc
    New-Item -ItemType Directory -Force "$Dest\CityPlan" | Out-Null
    Copy-Item $lp "$Dest\CityPlan\charlotte_lotplan.bytes" -Force
    Write-Host ("staged: {0} ({1:N0} bytes) -> {2}" -f $lp, (Get-Item $lp).Length, "$Dest\CityPlan\charlotte_lotplan.bytes")
    # the PAVED MASK (4 m cells, no outline): the one survey product that ships, for trees planted live in a player
    $mk = Join-Path $Baked "charlotte_lotmask.bytes"
    & py -3 "$repo\tools\city\lot_mask.py" $lp $mk
    if (-not (Test-Path $mk)) { Write-Host "FAILED no $mk"; exit 1 }
    New-Item -ItemType Directory -Force "$Dest\Assets\PSXRacing\Resources" | Out-Null; Copy-Item $mk "$Dest\Assets\PSXRacing\Resources\charlotte_lotmask.bytes" -Force
    Write-Host ("staged: {0} ({1:N0} bytes) -> {2}" -f $mk, (Get-Item $mk).Length, "$Dest\Assets\PSXRacing\Resources\charlotte_lotmask.bytes")
    if (-not $WalkPlan -and -not $LanePlan -and -not $County) { exit 0 }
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
    # (PATCH-2) the survey PATCH PLAN, written once by Editor/CityPatchPlan.cs (tools\survey-patchplan.ps1) into the baked folder:
    # staged with the walk plan when it exists (its presence turns PSX_CITY_SURVEYPATCH on: AUTO); -NoPatchPlan leaves it out,
    # -PatchPlan <file> stages another one (it must be written with the same lane plan staged: its rows stand on the ribbon's edges)
    $pp = if ($PatchPlan -ne "") { $PatchPlan } else { Join-Path $Baked "charlotte_patchplan.bytes" }
    if ((Test-Path $pp) -and -not $NoPatchPlan) {
        # (PC139) bake only: it lies in CityPlan\ beside the lot plan, outside Assets, at the bake AND at the player build (the tile
        # fingerprint covers the folder). A player reads Resources\charlotte_patchnodes.bytes instead (which junctions carry a patch).
        New-Item -ItemType Directory -Force "$Dest\CityPlan" | Out-Null
        Copy-Item $pp "$Dest\CityPlan\charlotte_patchplan.bytes" -Force
        Write-Host ("staged: {0} ({1:N0} bytes) -> {2}" -f $pp, (Get-Item $pp).Length, "$Dest\CityPlan\charlotte_patchplan.bytes")
    } elseif (Test-Path "$Dest\CityPlan\charlotte_patchplan.bytes") { Remove-Item "$Dest\CityPlan\charlotte_patchplan.bytes" -Force; Write-Host "removed from CityPlan: charlotte_patchplan.bytes (no plan staged: survey patches OFF)" }
    if (Test-Path "$res\charlotte_patchplan.bytes") { Remove-Item "$res\charlotte_patchplan.bytes", "$res\charlotte_patchplan.bytes.meta" -Force -ErrorAction SilentlyContinue; Write-Host "removed from Resources: charlotte_patchplan.bytes (its place is CityPlan now)" }
    if (-not $County) {
        foreach ($f in "county_walks.bytes", "county_walks.bytes.meta", "county_pavement.bytes", "county_pavement.bytes.meta") {
            if (Test-Path "$res\$f") { Remove-Item "$res\$f" -Force; Write-Host "removed from Resources: $f" }
        }
    }
}
if ($LanePlan) {
    # (ROADSALL-1) written here: lanes-1221 documented the switch and its jobs copied a plan by hand
    $ln = Join-Path $Baked "charlotte_laneplan.bytes"
    & py -3 "$repo\tools\city\lane_plan.py" $map $wk $ln
    if (-not (Test-Path $ln)) { Write-Host "FAILED no $ln"; exit 1 }
    Copy-Item $ln "$res\charlotte_laneplan.bytes" -Force
    Write-Host ("staged: {0} ({1:N0} bytes) -> {2}" -f $ln, (Get-Item $ln).Length, "$res\charlotte_laneplan.bytes")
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
