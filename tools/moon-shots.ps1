# The moon's pictures (Editor/MoonShots, moon-1221): OLD | NEW night frames per venue and NEW close-ups
# (phases, low / high, closest / farthest). Syncs Scripts, Editor, Shaders and Resources\Sky.
#
#   $env:PSX_SANDBOX = "D:\..."; powershell -ExecutionPolicy Bypass -File tools\moon-shots.ps1 [-Venues "LakeLure,Charlotte"] [-Sky photo|dynamic]
param([string]$Venues = "LakeLure,Charlotte", [string]$Sky = "photo")
$ErrorActionPreference = "Stop"
$proj = if ($env:PSX_SANDBOX) { $env:PSX_SANDBOX } else { "C:\Users\mcgee\PSXBuild" }
$src  = Split-Path -Parent $PSScriptRoot
. "$PSScriptRoot\unity-wait.ps1"

foreach ($d in @("Assets\PSXRacing\Scripts", "Assets\PSXRacing\Editor", "Assets\PSXRacing\Shaders")) {
    robocopy "$src\$d" "$proj\$d" /MIR /NFL /NDL /NJH /NJS /NP /R:1 /W:1 | Out-Null
}
robocopy "$src\Assets\PSXRacing\Resources\Sky" "$proj\Assets\PSXRacing\Resources\Sky" /E /NFL /NDL /NJH /NJS /NP /R:1 /W:1 | Out-Null
New-Item -ItemType Directory -Force "$proj\Screenshots" | Out-Null
Remove-Item "$proj\Screenshots\moon_*" -ErrorAction SilentlyContinue
$env:PSX_MOON_VENUES = $Venues
$env:PSX_MOON_SKY = $Sky
Invoke-UnityJob -Log "$proj\moon.log" -UnityArgs @(
    "-quit","-batchmode","-projectPath",$proj,
    "-executeMethod","PSXRacing.EditorTools.MoonShots.Capture",
    "-logFile","$proj\moon.log","-accept-apiupdate","-psx-mute") | Out-Null
Select-String -Path "$proj\moon.log" -Pattern "\[Moon\]|error CS|Shader error" | Select-Object -First 60 | ForEach-Object { $_.Line }
if (Select-String -Path "$proj\moon.log" -Pattern "Screenshots written to" -Quiet) { Write-Host "MOON SHOTS OK -> $proj\Screenshots\moon_*" }
else { Write-Host "CAPTURE FAILED"; Get-Content "$proj\moon.log" -Tail 20 }
