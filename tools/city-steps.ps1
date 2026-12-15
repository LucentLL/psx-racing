# STEPS-1215: the junction STEP census, the probe and the survey (Editor/CityRefSpots.Steps.cs), edit mode, one
# Unity batch job on a sandbox, at BelowNormal priority.
#
#   $env:PSX_SANDBOX='C:\Users\mcgee\PSXWork\PSXPerf2'
#   powershell -ExecutionPolicy Bypass -File tools\city-steps.ps1 -Mode census -Tag new -Scope "near:x,z,3000;sample:300"
#   powershell -ExecutionPolicy Bypass -File tools\city-steps.ps1 -Mode census -Tag old -Old          (PSX_CITY_STEPFIX=0)
#   powershell -ExecutionPolicy Bypass -File tools\city-steps.ps1 -Mode probe  -Tag old -Old -Spots "owner,e13224,47,1,1"
#   powershell -ExecutionPolicy Bypass -File tools\city-steps.ps1 -Mode survey -Tag new -Survey "route:c7:12;signals:12"
#   -Env "PSX_CITY_MERGEFIX=0;PSX_CITY_JOINTFIX=0"   extra switches for the one job (a round switched off)
#
# Output: -Out (default <sandbox>\Screenshots\City\steps): census_<tag>.txt/.tsv, probe_<tag>.txt, <id>_eye/plan/side_<tag>.png,
# <id>_section_<tag>.tsv, <id>_hits_<tag>.tsv, survey_<tag>.tsv + sv_*.png.
param([string]$Mode = "census", [string]$Tag = "run", [switch]$Old, [string]$Scope = "", [string]$Spots = "", [string]$Survey = "",
      [string]$Env = "", [string]$Out = "", [int]$MaxMin = 12, [switch]$NoMirror, [switch]$NoShots, [int]$JobMinutes = 30)
$ErrorActionPreference = "Stop"
$proj = if ($env:PSX_SANDBOX) { $env:PSX_SANDBOX } else { throw "set PSX_SANDBOX" }
$src  = Split-Path -Parent $PSScriptRoot
if (-not $env:PSX_BUILD_TARGET) { $env:PSX_BUILD_TARGET = 'StandaloneWindows64' }
. "$PSScriptRoot\unity-wait.ps1"
if (-not $Out) { $Out = Join-Path $proj "Screenshots\City\steps" }
New-Item -ItemType Directory -Force -Path $Out | Out-Null
if (-not $NoMirror) {
    foreach ($d in @("Assets\PSXRacing\Scripts", "Assets\PSXRacing\Editor", "Assets\PSXRacing\Shaders")) {
        robocopy "$src\$d" "$proj\$d" /MIR /NFL /NDL /NJH /NJS /NP /MT:8 /R:1 /W:1 | Out-Null
    }
}
$method = switch ($Mode) { "census" { "RunStepCensus" } "probe" { "RunStepProbe" } "survey" { "RunStepSurvey" } "seats" { "RunSeatCensus" } "batch" { "RunStepBatch" } default { throw "mode?" } }
$set = @{ PSX_STEPS_TAG = $Tag; PSX_STEPS_DIR = $Out; PSX_STEPS_SCOPE = $Scope; PSX_STEPS_SPOTS = $Spots; PSX_STEPS_SURVEY = $Survey;
          PSX_STEPS_MAXMIN = "$MaxMin"; PSX_CITY_CACHE = "0"; PSX_STEPS_SHOTS = $(if ($NoShots) { "0" } else { "1" }) }
if ($Old) { $set["PSX_CITY_STEPFIX"] = "0" }
foreach ($kv in ($Env -split ';')) { if ($kv -match '^\s*([A-Z0-9_]+)=(.*)$') { $set[$Matches[1]] = $Matches[2] } }
$saved = @{}
foreach ($k in $set.Keys) { $saved[$k] = [Environment]::GetEnvironmentVariable($k); [Environment]::SetEnvironmentVariable($k, $(if ($set[$k] -eq "") { $null } else { $set[$k] })) }
# the owner plays on this machine: the job's processes at BelowNormal as soon as they appear
$leaf = Split-Path -Leaf $proj
$prio = Start-Job -ArgumentList $leaf -ScriptBlock {
    param($leaf)
    $until = (Get-Date).AddMinutes(4)
    while ((Get-Date) -lt $until) {
        $u = @(Get-CimInstance Win32_Process -Filter "Name='Unity.exe'" -ErrorAction SilentlyContinue | Where-Object { $_.CommandLine -match [regex]::Escape($leaf) })
        $ids = @($u | ForEach-Object { $_.ProcessId })
        $kids = @(Get-CimInstance Win32_Process -ErrorAction SilentlyContinue | Where-Object { $ids -contains $_.ParentProcessId })
        foreach ($p in @($u) + $kids) { try { (Get-Process -Id $p.ProcessId -ErrorAction Stop).PriorityClass = 'BelowNormal' } catch { } }
        Start-Sleep -Seconds 3
    }
}
$log = Join-Path $proj "citysteps_$Tag.log"
try {
    $ok = Invoke-UnityJob -Log $log -MaxMinutes $JobMinutes -UnityArgs @(
        "-quit","-batchmode","-projectPath",$proj,
        "-executeMethod","PSXRacing.EditorTools.CityRefSpots.$method",
        "-logFile",$log,"-accept-apiupdate")
} finally {
    foreach ($k in $saved.Keys) { [Environment]::SetEnvironmentVariable($k, $saved[$k]) }
    Stop-Job $prio -ErrorAction SilentlyContinue; Remove-Job $prio -Force -ErrorAction SilentlyContinue
}
Select-String -Path $log -Pattern "error CS\d+|STEP (CENSUS|PROBE|SURVEY) (OK|FAILED)|^CENSUS " -ErrorAction SilentlyContinue | Select-Object -First 20 | ForEach-Object { $_.Line }
if (-not $ok) { Write-Host "CITY-STEPS: the job did not finish - see $log" -ForegroundColor Red; exit 1 }
Write-Host "CITY-STEPS $Mode $Tag DONE -> $Out"
exit 0
