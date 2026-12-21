# SNOW HD (12-21): OLD | NEW of the LAB row "snowhd" in a sandbox, no scene build (Editor/SnowHDShots.cs).
# Syncs this checkout's Scripts / Editor / Shaders, stages the pack's snow (store-assets.ps1 -Only "Forest 2"),
# runs the bench in batch mode (silent: no play mode, no audio), then builds OLD | NEW sheets with Python.
#
#   powershell -ExecutionPolicy Bypass -File tools\snowhd-shots.ps1 -Sandbox "D:\Claude Code\sandboxes\sbF" [-Stages "LakeLure:0.4,ChimneyRock:0.5"] [-Routes "tryon,independence"] [-Out <dir>]
#
# A shared sandbox: take AGENT_LOCK.txt yourself before running and release it after (this script does not).
param([Parameter(Mandatory=$true)][string]$Sandbox, [string]$Stages = "", [string]$Routes = "", [string]$Out = "", [string]$Staged = "")
$ErrorActionPreference = "Stop"
$proj = $Sandbox
$src  = Split-Path -Parent $PSScriptRoot
. "$PSScriptRoot\unity-wait.ps1"
foreach ($d in @("Assets\PSXRacing\Scripts", "Assets\PSXRacing\Editor", "Assets\PSXRacing\Shaders")) {
    robocopy "$src\$d" "$proj\$d" /E /NFL /NDL /NJH /NJS /NP /MT:8 /R:1 /W:1 | Out-Null
}
# the pack's snow: copied from an earlier extract when one exists (-Staged), else out of the 4.6 GB package
if ($Staged -and (Test-Path "$Staged\Assets\StoreAssets\SnowHD")) {
    robocopy "$Staged\Assets\StoreAssets\SnowHD" "$proj\Assets\StoreAssets\SnowHD" /E /NFL /NDL /NJH /NJS /NP /R:1 /W:1 | Out-Null
} else { & powershell -ExecutionPolicy Bypass -File "$PSScriptRoot\store-assets.ps1" -Dest $proj -Only "Forest 2" }
Remove-Item "$proj\Screenshots\snowhd_*.png" -ErrorAction SilentlyContinue
if ($Stages) { $env:PSX_SNOW_STAGES = $Stages }
if ($Routes) { $env:PSX_SNOW_ROUTES = $Routes }
$log = "$proj\snowhd.log"
Invoke-UnityJob -Log $log -MaxMinutes 40 -Project $proj -UnityArgs @(
    "-quit","-batchmode","-projectPath",$proj,
    "-executeMethod","PSXRacing.EditorTools.SnowHDShots.Capture",
    "-logFile",$log,"-accept-apiupdate") | Out-Null
Select-String -Path $log -Pattern "\[SnowHD\]|error CS|Shader error" | Select-Object -First 60 | ForEach-Object { $_.Line }
if (-not $Out) { $Out = Join-Path $proj "Screenshots\snowhd_sheets" }
& py -3 -I "$PSScriptRoot\snowhd_sheets.py" "$proj\Screenshots" $Out
