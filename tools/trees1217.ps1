# TREES-1217: the round's jobs on a shared sandbox - the lock taken for one job only, the code mirrored before each.
#   tools\trees1217.ps1 -Job old|city|stages [-Stages ChimneyRock,BeechGap] [-NoBuild] [-Only uptown] [-NoKit]
param([ValidateSet("old", "city", "stages", "swap", "species")][string]$Job = "city", [string]$Stages = "ChimneyRock,BeechGap,MtMitchell,LakeLure",
      [switch]$NoBuild, [switch]$NoKit, [string]$Only = "", [int]$MaxMinutes = 60, [string]$Owner = "", [string]$ScenesFrom = "")
$ErrorActionPreference = "Stop"
$proj = if ($env:PSX_SANDBOX) { $env:PSX_SANDBOX } else { "C:\Users\mcgee\PSXWork\PSXPerf2" }
$src = Split-Path -Parent $PSScriptRoot
. "$PSScriptRoot\unity-wait.ps1"
. "$PSScriptRoot\sandbox-lock.ps1"
$env:PSX_BUILD_TARGET = "StandaloneWindows64"; $env:PSX_PROFILE = "PC"; $env:PSX_PC_CONTENT = "1"; $env:PSX_WATCH = "0"
$lock = Join-Path $proj "AGENT_LOCK.txt"
for ($i = 0; $i -lt 180; $i++) {
    $t = if (Test-Path $lock) { (Get-Content $lock -TotalCount 1) } else { "free" }
    if ($t -match '^free') { "TREES-1217 $Job $(Get-Date -Format s)" | Out-File $lock -Encoding ascii; Start-Sleep 5
        if ((Get-Content $lock -TotalCount 1) -match '^TREES-1217') { break } }
    Start-Sleep 10
    if ($i -eq 179) { throw "the lock did not come free in 30 minutes: $t" }
}
try {
    foreach ($d in @("Scripts", "Editor", "Shaders")) { robocopy "$src\Assets\PSXRacing\$d" "$proj\Assets\PSXRacing\$d" /MIR /NFL /NDL /NJH /NJS /NP /MT:8 /R:1 /W:1 | Out-Null }
    & "$PSScriptRoot\owner-trees.ps1" -Dest $proj
    foreach ($d in @("NMMountain", "NMMountainEnv")) {
        if (-not (Test-Path "$proj\Assets\StoreAssets\$d")) { robocopy "C:\Users\mcgee\PSXLab\Assets\StoreAssets\$d" "$proj\Assets\StoreAssets\$d" /E /NFL /NDL /NJH /NJS /NP | Out-Null; Copy-Item "C:\Users\mcgee\PSXLab\Assets\StoreAssets\$d.meta" "$proj\Assets\StoreAssets\" -ErrorAction SilentlyContinue }
    }
    $method = @{ old = "Trees1217Stage.RunOld"; swap = "Trees1217Stage.Swap"; species = "Trees1217Stage.Species"; city = "CityRefSpots.RunTrees1217"; stages = "Trees1217Stage.BuildAndShoot" }[$Job]
    $env:PSX_T1217_STAGES = $Stages; $env:PSX_T1217_ONLY = $Only
    $env:PSX_T1217_NOBUILD = $(if ($NoBuild) { "1" } else { "0" }); $env:PSX_T1217_KIT = $(if ($NoKit) { "0" } else { "1" })
    if ($Job -eq "stages") { $env:PSX_CONIFER_MODELS = "hemlock,pine,spruce,fir,snags"; if ($Owner) { $env:PSX_CONIFER_OWNER = $Owner } }
    $log = "$proj\trees1217_$Job.log"
    Invoke-UnityJob -Watch:$false -Project $proj -Log $log -MaxMinutes $MaxMinutes -UnityArgs (Add-PSXBuildTarget @("-batchmode", "-projectPath", $proj, "-executeMethod", "PSXRacing.EditorTools.$method", "-logFile", $log, "-accept-apiupdate"))
    Select-String -Path $log -Pattern "error CS|Exception:" | Select-Object -First 10 | ForEach-Object { $_.Line }
}
finally { "free (TREES-1217 $Job done $(Get-Date -Format s))" | Out-File $lock -Encoding ascii }
