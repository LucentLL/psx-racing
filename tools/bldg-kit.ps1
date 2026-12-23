# BLDG KIT (12-21): stage the owner's Charlotte building pieces for a Unity project (his art stays out of the public repo:
# Assets/PSXRacing/Art/CityProps/ and Assets/PSXRacing/Resources/CityProps/ are gitignored).
#   1. unpacks Models/Charlotte and HD/ModelOnly of Carolina_Fidelity_R3.zip and the 13 newer house pieces of
#      Carolina_Residential_R4.zip (porch posts, rail, pier, steps, mailbox: the same names, R4 wins), both read only, once;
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
    [string]$Zip4 = "C:\Users\mcgee\OneDrive\Documents\Game Development\PSX Assets\PSX Racing\Carolina_Residential_R4.zip",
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
$source = "Carolina_Fidelity_R3 + Carolina_Residential_R4"; $stampFile = "$Stage\SOURCE.txt"   # (what this stage was made from: an older one is made again)
$stamp = if (Test-Path $stampFile) { (Get-Content $stampFile -Raw).Trim() } else { "" }
if ($Force -or $have -lt 63 -or $stamp -ne $source) {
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
    # one folder of 27 GLBs: R3's, then R4's over them
    # (laid out as the delivery is: the converter finds models.json and HD\ModelOnly's window panes beside the models)
    $glb = "$Stage-src\Models\Charlotte"; New-Item -ItemType Directory -Force $glb, "$Stage-src\HD\ModelOnly" | Out-Null
    Copy-Item "$Extracted\Models\Charlotte\*.glb", "$Extracted\Models\Charlotte\models.json" $glb -Force
    Copy-Item "$Extracted\HD\ModelOnly\carolina_sash_overhaul1_hd_pane.png" "$Stage-src\HD\ModelOnly" -Force
    if (-not (Test-Path $Zip4)) { Write-Host "FAILED no delivery at $Zip4"; exit 1 }
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    $z = [System.IO.Compression.ZipFile]::OpenRead($Zip4); $n4 = 0
    try {
        foreach ($e in $z.Entries) {
            if ($e.FullName -notmatch "^Carolina_Residential_R4/Models/Charlotte/(\w+\.glb)$") { continue }
            [System.IO.Compression.ZipFileExtensions]::ExtractToFile($e, (Join-Path $glb $Matches[1]), $true); $n4++
        }
    } finally { $z.Dispose() }
    if ($n4 -ne 13 -or @(Get-ChildItem $glb -Filter *.glb).Count -ne 27) { Write-Host "FAILED $n4 of 13 R4 pieces, $(@(Get-ChildItem $glb -Filter *.glb).Count) of 27 in all"; exit 1 }
    Get-ChildItem $Stage -File | Where-Object { $_.Name -match "\.kit\.(json|bin)$|^bk_.*\.png$|^SOURCE\.txt$" } | Remove-Item -Force -Confirm:$false   # (no leftovers of an older delivery)
    & $Python -I "$repo\tools\city\bldg_kit_convert.py" $glb $Stage | Select-String "^KIT " | ForEach-Object { Write-Host $_.Line }
    & $Python -I "$repo\tools\city\strip_signs.py" $Stage --shops "$Dest\Assets\PSXRacing\HDSrc\TexHD\city_shops.png" | Select-String "^KIT " | ForEach-Object { Write-Host $_.Line }   # the strip centres' shop signs (code-drawn, the game's own)
    & $Python -I "$repo\tools\city\shop_views.py" $Stage $Extracted | Select-String "^KIT shops" | ForEach-Object { Write-Host $_.Line }   # the rooms behind their glass (two minutes)
}
$have = @(Get-ChildItem $Stage -Filter "*.kit.bin").Count; $pngs = @(Get-ChildItem $Stage -Filter "bk_*.png").Count
if (-not (Test-Path "$Stage\bk_windows_night.png")) { Write-Host "FAILED no night mask for the windows in $Stage"; exit 1 }
if ($have -lt 63 -or $pngs -lt 82) { Write-Host "FAILED stage incomplete: $have of 63 pieces (27 models + 24 signs + 12 shop rooms), $pngs pictures in $Stage"; exit 1 }
Set-Content $stampFile $source -Encoding ascii
Write-Host "staged: $have pieces, $pngs pictures in $Stage ($source)"
Write-Host "import: PSX_BLDGKIT_SRC=$Stage; '$Unity' -batchmode -quit -projectPath '$Dest' -buildTarget $Target -executeMethod PSXRacing.EditorTools.BldgKitImport.ImportAll -logFile '$Dest\bldgkit_import.log'"
if ($Run) {
    $env:PSX_BLDGKIT_SRC = $Stage
    $p = Start-Process -FilePath $Unity -ArgumentList @("-batchmode", "-quit", "-projectPath", $Dest, "-executeMethod", "PSXRacing.EditorTools.BldgKitImport.ImportAll", "-logFile", "$Dest\bldgkit_import.log", "-buildTarget", $Target, "-psx-mute") -PassThru -WindowStyle Hidden
    Wait-Process -Id $p.Id -Timeout 3600 -ErrorAction SilentlyContinue
    $r = "$Dest\Screenshots\bldgkit_import.txt"
    if (Test-Path $r) { Get-Content $r | ForEach-Object { Write-Host $_ } } else { Write-Host "FAILED no import report (log $Dest\bldgkit_import.log)"; exit 1 }
}
