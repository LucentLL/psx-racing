# BLDG KIT (12-21): stage the owner's Charlotte building pieces for a Unity project (his art stays out of the public repo:
# Assets/PSXRacing/Art/CityProps/ and Assets/PSXRacing/Resources/CityProps/ are gitignored).
#   1. unpacks Models/Charlotte and HD/ModelOnly of Carolina_Fidelity_R3.zip (read only) once, unless -Extracted names a folder that holds them;
#   2. converts the 27 GLBs into -Stage (tools/city/bldg_kit_convert.py: <name>.kit.json/.kit.bin + bk_*.png), once (again with -Force);
#   3. prints the import for -Dest, and runs it with -Run (no editor may have the project open):
#        Unity.exe -batchmode -quit -projectPath <Dest> -executeMethod PSXRacing.EditorTools.BldgKitImport.ImportAll
#      with PSX_BLDGKIT_SRC = -Stage; the report is <Dest>\Screenshots\bldgkit_import.txt (a line a piece, last line OK / FAILED).
# THEN A CITY BAKE with PSX_CITY_SMALLBLDG3=1: the pieces are placements of the tiles.
# Pure ASCII. Usage: powershell -NoProfile -ExecutionPolicy Bypass -File tools\bldg-kit.ps1 -Dest <project> [-Run] [-Force]
param(
    [Parameter(Mandatory = $true)][string]$Dest,
    [string]$Zip = "C:\Users\mcgee\OneDrive\Documents\Game Development\PSX Assets\PSX Racing\Carolina_Fidelity_R3.zip",
    [string]$Extracted = "C:\Users\mcgee\PSXWork\dd\scratch_1221\codex_r3\x",
    [string]$Stage = "C:\Users\mcgee\PSXWork\dd\bldgkit",
    [string]$Python = "C:\Users\mcgee\AppData\Local\Programs\Python\Python313\python.exe",
    [string]$Unity = "C:\Program Files\Unity\Hub\Editor\6000.5.5f1\Editor\Unity.exe",
    [string]$Target = "StandaloneWindows64",
    [switch]$Run, [switch]$Force
)
$ErrorActionPreference = "Stop"
$repo = Split-Path -Parent $PSScriptRoot
if (-not (Test-Path "$Dest\Assets\PSXRacing")) { Write-Host "FAILED no Unity project at $Dest"; exit 1 }
New-Item -ItemType Directory -Force $Stage | Out-Null
$have = @(Get-ChildItem $Stage -Filter "*.kit.bin").Count
if ($Force -or $have -lt 63) {
    if (-not (Test-Path "$Extracted\Models\Charlotte\house_porch_rail.glb")) {
        if (-not (Test-Path $Zip)) { Write-Host "FAILED no delivery at $Zip"; exit 1 }
        Add-Type -AssemblyName System.IO.Compression.FileSystem
        $z = [System.IO.Compression.ZipFile]::OpenRead($Zip)
        try {
            foreach ($e in $z.Entries) {
                if ($e.FullName -notmatch "^(Models/Charlotte|HD/ModelOnly)/" -or $e.FullName.EndsWith("/")) { continue }
                $to = Join-Path $Extracted ($e.FullName -replace "/", "\")
                New-Item -ItemType Directory -Force (Split-Path -Parent $to) | Out-Null
                [System.IO.Compression.ZipFileExtensions]::ExtractToFile($e, $to, $true)
            }
        } finally { $z.Dispose() }
    }
    & $Python -I "$repo\tools\city\bldg_kit_convert.py" "$Extracted\Models\Charlotte" $Stage | Select-String "^KIT " | ForEach-Object { Write-Host $_.Line }
    & $Python -I "$repo\tools\city\strip_signs.py" $Stage | Select-String "^KIT " | ForEach-Object { Write-Host $_.Line }   # the strip centres' shop signs (code-drawn, the game's own)
    & $Python -I "$repo\tools\city\shop_views.py" $Stage $Extracted | Select-String "^KIT shops" | ForEach-Object { Write-Host $_.Line }   # the rooms behind their glass (two minutes)
}
$have = @(Get-ChildItem $Stage -Filter "*.kit.bin").Count; $pngs = @(Get-ChildItem $Stage -Filter "bk_*.png").Count
if ($have -lt 63 -or $pngs -lt 82) { Write-Host "FAILED stage incomplete: $have of 63 pieces (27 models + 24 signs + 12 shop rooms), $pngs pictures in $Stage"; exit 1 }
Write-Host "staged: $have pieces, $pngs pictures in $Stage"
Write-Host "import: PSX_BLDGKIT_SRC=$Stage; '$Unity' -batchmode -quit -projectPath '$Dest' -buildTarget $Target -executeMethod PSXRacing.EditorTools.BldgKitImport.ImportAll -logFile '$Dest\bldgkit_import.log'"
if ($Run) {
    $env:PSX_BLDGKIT_SRC = $Stage
    $p = Start-Process -FilePath $Unity -ArgumentList @("-batchmode", "-quit", "-projectPath", $Dest, "-executeMethod", "PSXRacing.EditorTools.BldgKitImport.ImportAll", "-logFile", "$Dest\bldgkit_import.log", "-buildTarget", $Target, "-psx-mute") -PassThru -WindowStyle Hidden
    Wait-Process -Id $p.Id -Timeout 3600 -ErrorAction SilentlyContinue
    $r = "$Dest\Screenshots\bldgkit_import.txt"
    if (Test-Path $r) { Get-Content $r | ForEach-Object { Write-Host $_ } } else { Write-Host "FAILED no import report (log $Dest\bldgkit_import.log)"; exit 1 }
}
