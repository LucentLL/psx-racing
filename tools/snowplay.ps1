# SNOW (12-21, round 4): ONE Unity run - the snowhd pictures (SnowHDShots) and the snow's frame cost in PLAY MODE (SnowPlay),
# silent (batch mode, -psx-mute). Take the sandbox lock yourself.
#   powershell -ExecutionPolicy Bypass -File tools\snowplay.ps1 -Sandbox <no-space path> -Staged <earlier extract> -Out <sheets dir>
param([Parameter(Mandatory=$true)][string]$Sandbox, [string]$Staged = "", [string]$Out = "")
$ErrorActionPreference = "Stop"
$proj = $Sandbox
$src  = Split-Path -Parent $PSScriptRoot
. "$PSScriptRoot\unity-wait.ps1"
foreach ($d in @("Assets\PSXRacing\Scripts", "Assets\PSXRacing\Editor", "Assets\PSXRacing\Shaders")) {
    robocopy "$src\$d" "$proj\$d" /E /NFL /NDL /NJH /NJS /NP /MT:8 /R:1 /W:1 | Out-Null
}
if ($Staged -and (Test-Path "$Staged\Assets\StoreAssets\SnowHD")) {
    robocopy "$Staged\Assets\StoreAssets\SnowHD" "$proj\Assets\StoreAssets\SnowHD" /E /NFL /NDL /NJH /NJS /NP /R:1 /W:1 | Out-Null
} else { & powershell -ExecutionPolicy Bypass -File "$PSScriptRoot\store-assets.ps1" -Dest $proj -Only "Forest 2" }
Remove-Item "$proj\Screenshots\snowhd_*.png" -ErrorAction SilentlyContinue
$log = "$proj\snowplay.log"
Invoke-UnityJob -Log $log -MaxMinutes 60 -Project $proj -UnityArgs @(
    "-batchmode","-projectPath",$proj,"-psx-mute",
    "-executeMethod","PSXRacing.EditorTools.SnowPlay.RunAll",
    "-logFile",$log,"-accept-apiupdate") | Out-Null
Get-Content "$proj\PSXRacing_snowplay.txt" -ErrorAction SilentlyContinue
Select-String -Path $log -Pattern "\[SnowHD\] (COMPILE errors|windrow|city mesh)|error CS|Shader error" | Select-Object -First 20 | ForEach-Object { $_.Line }
if (-not $Out) { $Out = Join-Path $proj "Screenshots\snowhd_sheets" }
& py -3 -I "$PSScriptRoot\snowhd_sheets.py" "$proj\Screenshots" $Out
