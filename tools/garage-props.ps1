# GARAGE PROPS (garage153-1231): the tool chest with its drawers, the gas can, the box, the lift's posts and the compressor for the
# room of the MY CARS page, out of the owner's bought pack "Car garage shop - Game environment 1.0". Paid content, and this repository
# is public: nothing of it is ever committed (Assets/StoreAssets, EnvRoomsBuilt and Resources/EnvRooms are gitignored).
#
#   -Make   takes the pieces out of the Asset Store cache once, into -Kit (two minutes; pictures 1024 wide, the can painted red)
#   -Dest   puts them into the project that BUILDS the room: Assets/StoreAssets/FANNC/CarShop
# A build does not need this script: the finished room, with these things in it, is in the rooms' kit:
#   powershell -NoProfile -ExecutionPolicy Bypass -File tools\env-rooms.ps1 -Dest <project> -Kit "D:\Claude Code\envrooms_kit_153"
# To build the room again: this with -Dest, the other packs with tools\env-rooms.ps1 -Stage, then EnvRoomBuilder.Build with
# PSX_ENV_ROOMS=Home, then env-rooms.ps1 -Pack. A project with an older room keeps the pages as they were (GarageRoom.Ready). Pure ASCII.
param(
    [string]$Dest = "", [switch]$Make,
    [string]$Kit = "D:\Claude Code\garagekit",
    [string]$Package = "$env:APPDATA\Unity\Asset Store-5.x\Marpa Studio\3D ModelsEnvironments\Car garage shop - Game environment.unitypackage",
    [string]$Python = "$env:LOCALAPPDATA\Programs\Python\Python313\python.exe"
)
$ErrorActionPreference = "Stop"
if ($Make) {
    if (-not (Test-Path $Package)) { Write-Host "FAILED no package at $Package"; exit 1 }
    & $Python "$PSScriptRoot\garage_props.py" $Package $Kit
    if ($LASTEXITCODE -ne 0) { Write-Host "FAILED garage_props.py"; exit 1 }
}
$files = @(Get-ChildItem -LiteralPath "$Kit\CarShop" -Recurse -File -ErrorAction SilentlyContinue)
if ($files.Count -lt 40) { Write-Host "FAILED the kit at $Kit is incomplete ($($files.Count) files): run with -Make"; exit 1 }
if ($Dest) {
    if (-not (Test-Path "$Dest\Assets\PSXRacing")) { Write-Host "FAILED no Unity project at $Dest"; exit 1 }
    robocopy "$Kit\CarShop" "$Dest\Assets\StoreAssets\FANNC\CarShop" /E /NFL /NDL /NJH /NJS /NP /R:1 /W:1 | Out-Null
    if ($LASTEXITCODE -ge 8) { Write-Host "FAILED copy"; exit 1 }
}
Write-Host "garage-props: ok, $($files.Count) files"
exit 0
