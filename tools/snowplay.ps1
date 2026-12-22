# SNOW (12-21): ONE Unity run in PLAY MODE - the snow's OLD | NEW pictures with the mesh trees, and its frame cost part by part
# (Editor/SnowPlay.cs), silent (batch mode, -psx-mute), in the owner's own tier: HD textures and car, PC profile. Take the sandbox lock yourself.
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
# the owner's tier: in the editor each of these is OFF unless asked for (TextureHD.cs, CarHD.cs, PlatformProfile.cs)
$env:PSX_HD = "1"; $env:PSX_CAR_HD = "1"; $env:PSX_PROFILE = "PC"; $env:PSX_PC_CONTENT = "1"; $env:PSX_TEX = "enhanced"
$env:PSX_BUILD_TARGET = "StandaloneWindows64"   # (unity-wait.ps1's default is the web's: smaller textures)
$log = "$proj\snowplay.log"
Invoke-UnityJob -Log $log -MaxMinutes 60 -Project $proj -UnityArgs @(
    "-batchmode","-projectPath",$proj,"-psx-mute",
    "-executeMethod","PSXRacing.EditorTools.SnowPlay.RunAll",
    "-logFile",$log,"-accept-apiupdate") | Out-Null
Get-Content "$proj\PSXRacing_snowplay.txt" -ErrorAction SilentlyContinue
Select-String -Path $log -Pattern "\[SnowHD\] (COMPILE errors|windrow|city mesh)|\[TextureHD\] HD tier|\[CarHD\]|\[MasterOut\]|error CS|Shader error" | Select-Object -First 20 | ForEach-Object { $_.Line }
if (-not $Out) { $Out = Join-Path $proj "Screenshots\snowhd_sheets" }
$hd = if (Select-String -Path $log -Pattern "\[TextureHD\] HD tier on" -Quiet) { "PC, HD tier" } else { "NOT the HD tier" }
& py -3 -I "$PSScriptRoot\snowhd_sheets.py" "$proj\Screenshots" $Out "$hd, 1920x1080, play mode"
