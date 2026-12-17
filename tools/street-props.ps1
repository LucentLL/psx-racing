# props-1217: stage the owner's street props for a Unity project (the art is his and stays out of the public repo:
# Assets/PSXRacing/Art/CityProps/ and Assets/PSXRacing/Resources/CityProps/ are gitignored).
#   1. converts the delivery (Charlotte_Models\Street_Props, read only) with Blender headless into -Stage
#      (<name>.obj + <name>.boxes.json + Textures\), once (again with -Force);
#   2. prints the batch import for -Dest (run it while no editor has the project open):
#        Unity.exe -batchmode -quit -projectPath <Dest> -executeMethod PSXRacing.EditorTools.CityPropKitImport.ImportAll
#      with PSX_PROPS_SRC = -Stage; the report is <Dest>\Screenshots\cityprops_import.txt (first line per prop, last line OK / FAILED).
# Pure ASCII. Usage: powershell -NoProfile -ExecutionPolicy Bypass -File tools\street-props.ps1 -Dest <project> [-Run] [-Force]
#   -Run also runs the import (batch, BelowNormal) and prints its last line.
param(
    [Parameter(Mandatory = $true)][string]$Dest,
    [string]$Delivery = "C:\Users\mcgee\OneDrive\Documents\Game Development\PSX Assets\PSX Racing\Charlotte_Models\Street_Props",
    [string]$Stage = "C:\Users\mcgee\PSXWork\streetprops_fbx",
    [string]$Blender = "C:\Program Files\Blender Foundation\Blender 4.1\blender.exe",
    [string]$Unity = "C:\Program Files\Unity\Hub\Editor\6000.5.5f1\Editor\Unity.exe",
    [switch]$Run, [switch]$Force
)
$ErrorActionPreference = "Stop"
$repo = Split-Path -Parent $PSScriptRoot
if (-not (Test-Path "$Dest\Assets\PSXRacing")) { Write-Host "FAILED no Unity project at $Dest"; exit 1 }
if (-not (Test-Path $Delivery)) { Write-Host "FAILED no delivery at $Delivery"; exit 1 }
New-Item -ItemType Directory -Force $Stage | Out-Null
$have = @(Get-ChildItem $Stage -Filter "SM_*.obj").Count
if ($Force -or $have -lt 17) {
    & $Blender --background --python "$repo\tools\city\street_props_convert.py" -- $Delivery $Stage 2>&1 | Select-String "^PROP " | ForEach-Object { Write-Host $_.Line }
}
robocopy "$Delivery\Textures" "$Stage\Textures" *.png /NFL /NDL /NJH /NJS /NP /R:1 /W:1 | Out-Null
$objs = @(Get-ChildItem $Stage -Filter "SM_*.obj").Count; $pngs = @(Get-ChildItem "$Stage\Textures" -Filter "*.png").Count
if ($objs -lt 17 -or $pngs -lt 85) { Write-Host "FAILED stage incomplete: $objs OBJ (17), $pngs PNG (85) in $Stage"; exit 1 }
Write-Host "staged: $objs props, $pngs textures in $Stage"
$cmd = "`$env:PSX_PROPS_SRC = '$Stage'; & '$Unity' -batchmode -quit -projectPath '$Dest' -executeMethod PSXRacing.EditorTools.CityPropKitImport.ImportAll -logFile '$Dest\cityprops_import.log' -buildTarget StandaloneWindows64"
Write-Host "import: $cmd"
if ($Run) {
    $env:PSX_PROPS_SRC = $Stage
    $p = Start-Process -FilePath $Unity -ArgumentList @("-batchmode", "-quit", "-projectPath", $Dest, "-executeMethod", "PSXRacing.EditorTools.CityPropKitImport.ImportAll", "-logFile", "$Dest\cityprops_import.log", "-buildTarget", "StandaloneWindows64") -PassThru -WindowStyle Hidden
    try { $p.PriorityClass = "BelowNormal" } catch {}
    Wait-Process -Id $p.Id -Timeout 1800 -ErrorAction SilentlyContinue
    $r = "$Dest\Screenshots\cityprops_import.txt"
    if (Test-Path $r) { Get-Content $r | ForEach-Object { Write-Host $_ } } else { Write-Host "FAILED no import report (log $Dest\cityprops_import.log)"; exit 1 }
}
