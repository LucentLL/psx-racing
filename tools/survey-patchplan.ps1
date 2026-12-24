# PATCH-2: writes the survey PATCH PLAN (charlotte_patchplan.bytes) into the baked folder, once, from a Unity sandbox (never the
# bake project while it bakes). The county file is read from outside the project (PSX_CITY_TRUTH), never staged into Resources.
#   powershell -NoProfile -ExecutionPolicy Bypass -File tools\survey-patchplan.ps1 -Project <sandbox>
# Then stage it with tools\county-pavement.ps1 -Dest <bake project> -WalkPlan. Pure ASCII.
param(
    [Parameter(Mandatory = $true)][string]$Project,
    [string]$Baked = "C:\Users\mcgee\PSXWork\county_pavement_2026-11-27\baked",
    [string]$Unity = "C:\Program Files\Unity\Hub\Editor\6000.5.5f1\Editor\Unity.exe"
)
$ErrorActionPreference = "Stop"
$county = Join-Path $Baked "county_pavement.bytes"
# (PATCH-7) the 90 m disc (tools\city\county_pavement_wide.py) when it is there: rows where the roads have really parted
$wide = Join-Path $Baked "county_pavement_r90.bytes"; if (Test-Path $wide) { $county = $wide }
# (PATCH-7) the clean test runs with the solve, and the junctions the fault census of the finished tiles judged worse than today's stay out
$env:PSX_SP_CLEAN = "1"; $ex = Join-Path $Baked "patchplan_exclude.txt"; if (Test-Path $ex) { $env:PSX_SP_EXCLUDE = $ex }
if (-not (Test-Path $county)) { Write-Host "FAILED no $county (tools\county-pavement.ps1 -County bakes it)"; exit 1 }
foreach ($f in "county_pavement.bytes", "county_pavement.bytes.meta") { $p = "$Project\Assets\PSXRacing\Resources\$f"; if (Test-Path $p) { Remove-Item $p -Force; Write-Host "removed from the project's Resources: $f" } }
$env:PSX_CITY_TRUTH = $county; $env:PSX_CITY_TRUTH_WALKS = Join-Path $Baked "county_walks.bytes"; $env:PSX_SP_PLAN_OUT = Join-Path $Baked "charlotte_patchplan.bytes"; $env:PSX_TILECACHE = "0"
Remove-Item env:PSX_CITY_SURVEYPATCH -ErrorAction SilentlyContinue
$log = Join-Path $Baked "patchplan_unity.log"
$p = Start-Process -FilePath $Unity -ArgumentList @('-batchmode', '-projectPath', $Project, '-executeMethod', 'PSXRacing.EditorTools.CityPatchPlan.Write', '-logFile', $log, '-buildTarget', 'StandaloneWindows64', '-psx-mute') -PassThru -WindowStyle Hidden
Start-Sleep 2; try { $p.PriorityClass = 'BelowNormal' } catch {}
Wait-Process -Id $p.Id -Timeout 3600 -ErrorAction SilentlyContinue
if ($p.ExitCode -ne 0 -or -not (Test-Path $env:PSX_SP_PLAN_OUT)) { Write-Host "FAILED (exit $($p.ExitCode)); see $log"; exit 1 }
Get-Content (Join-Path $Baked "patchplan_report.txt") | Select-Object -First 3
Write-Host ("wrote: {0} ({1:N0} bytes)" -f $env:PSX_SP_PLAN_OUT, (Get-Item $env:PSX_SP_PLAN_OUT).Length)
