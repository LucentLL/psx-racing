# The moon's pictures (Editor/MoonShots, moon-1221): OLD | NEW night frames per venue from the game's chase rig and the
# driver's eye, NEW close-ups (phases, low / high, closest / farthest), shader compile check, cost. In the PC look
# (PSX_PROFILE=PC, PSX_HD=1). Syncs Scripts, Editor, Shaders and Resources\Sky.
#
#   $env:PSX_SANDBOX = "D:\..."; powershell -ExecutionPolicy Bypass -File tools\moon-shots.ps1 [-Venues "LakeLure,Charlotte"] [-Quick]
param([string]$Venues = "LakeLure,Charlotte", [switch]$Quick)
$ErrorActionPreference = "Stop"
$proj = if ($env:PSX_SANDBOX) { $env:PSX_SANDBOX } else { "C:\Users\mcgee\PSXBuild" }
$src  = Split-Path -Parent $PSScriptRoot
. "$PSScriptRoot\unity-wait.ps1"

foreach ($d in @("Assets\PSXRacing\Scripts", "Assets\PSXRacing\Editor", "Assets\PSXRacing\Shaders")) {
    robocopy "$src\$d" "$proj\$d" /MIR /XF SnowHDImport.cs SnowHDImport.cs.meta /NFL /NDL /NJH /NJS /NP /R:1 /W:1 | Out-Null
}
# a texture post-processor that is new to a sandbox makes Unity import every texture again (4,400 of them); no picture
# of the moon needs this one
Remove-Item "$proj\Assets\PSXRacing\Editor\SnowHDImport.cs", "$proj\Assets\PSXRacing\Editor\SnowHDImport.cs.meta" -ErrorAction SilentlyContinue
robocopy "$src\Assets\PSXRacing\Resources\Sky" "$proj\Assets\PSXRacing\Resources\Sky" /E /NFL /NDL /NJH /NJS /NP /R:1 /W:1 | Out-Null
New-Item -ItemType Directory -Force "$proj\Screenshots" | Out-Null
Remove-Item "$proj\Screenshots\moon_*" -ErrorAction SilentlyContinue
$env:PSX_MOON_VENUES = $Venues
$env:PSX_MOON_QUICK = $(if ($Quick) { "1" } else { "0" })
$env:PSX_PROFILE = "PC"; $env:PSX_HD = "1"; $env:PSX_CAR_HD = "1"; $env:PSX_PC_CONTENT = "1"
if (-not $env:PSX_BUILD_TARGET) { $env:PSX_BUILD_TARGET = "StandaloneWindows64" }
Invoke-UnityJob -Log "$proj\moon.log" -UnityArgs @(
    "-quit","-batchmode","-projectPath",$proj,
    "-executeMethod","PSXRacing.EditorTools.MoonShots.Capture",
    "-logFile","$proj\moon.log","-accept-apiupdate","-psx-mute") | Out-Null
Select-String -Path "$proj\moon.log" -Pattern "\[Moon\]|error CS|Shader error" | Select-Object -First 160 | ForEach-Object { $_.Line }
if (Select-String -Path "$proj\moon.log" -Pattern "Screenshots written to" -Quiet) { Write-Host "MOON SHOTS OK -> $proj\Screenshots\moon_*" }
else { Write-Host "CAPTURE FAILED"; Get-Content "$proj\moon.log" -Tail 20 }
