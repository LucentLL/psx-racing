# DECK KIT (decks2-1224): the parking decks' surfaces and pieces for a Unity project. They are made from the owner's bought
# underground garage: paid content, and this repository is public, so nothing of it is ever committed (Art/CityDeck, Art/CityProps
# and Resources/CityProps are gitignored). A project without the kit builds and runs; its decks then have plain grey surfaces.
#
#   -Make   makes the kit once into -Kit from the unpacked pack (-Pack) and the text dumps of its models (-Dump)
#   -Dest   copies the kit's surface sheet into a project and, with -Run, imports the pieces (no editor may have the project open):
#             Unity.exe -batchmode -quit -projectPath <Dest> -executeMethod PSXRacing.EditorTools.DeckKitImport.ImportAll
#           with PSX_DECKKIT_SRC = -Kit; the report is <Dest>\Screenshots\deckkit_import.txt (last line OK / FAILED)
#   powershell -NoProfile -ExecutionPolicy Bypass -File tools\deck-kit.ps1 -Dest <project> -Run
# The pieces are placements of the city's tiles: THE BAKE needs PSX_CITY_DECKKIT=1 (or CityMeshes.DeckKitDefault). Pure ASCII.
param(
    [string]$Dest = "", [switch]$Make, [switch]$Run,
    [string]$Kit = "D:\Claude Code\deckkit",
    [string]$Pack = "D:\Claude Code\scratch_1224\envpacks\staged\Assets\StoreAssets\FANNC\Underground",
    [string]$Dump = "D:\Claude Code\scratch_1224\envpacks\dump\Underground",
    [string]$Python = "$env:LOCALAPPDATA\Programs\Python\Python313\python.exe",
    [string]$Unity = "C:\Program Files\Unity\Hub\Editor\6000.5.5f1\Editor\Unity.exe"
)
$ErrorActionPreference = "Stop"
$repo = Split-Path -Parent $PSScriptRoot
if ($Make) {
    if (-not (Test-Path "$Pack\Textures")) { Write-Host "FAILED no unpacked pack at $Pack"; exit 1 }
    New-Item -ItemType Directory -Force $Kit | Out-Null
    & $Python "$repo\tools\deck_kit_pieces.py" $Dump "$Pack\Textures" $Kit
    & $Python "$repo\tools\deck_kit_art.py" "$Pack\Textures" $Kit
    & $Python "$repo\tools\deck_floor_art.py" $Kit
}
$need = @("deck_room.png", "deck_floor.png", "bk_deck.png") + @("light", "light_dead", "stop", "riser", "door", "exit", "cabinet" | ForEach-Object { "deck_$_.kit.json"; "deck_$_.kit.bin" })
$gone = @($need | Where-Object { -not (Test-Path "$Kit\$_") })
if ($gone.Count) { Write-Host "FAILED the kit at $Kit is incomplete: $($gone -join ', ')"; exit 1 }
Write-Host "kit: $($need.Count) files in $Kit"
if (-not $Dest) { exit 0 }
if (-not (Test-Path "$Dest\Assets\PSXRacing")) { Write-Host "FAILED no Unity project at $Dest"; exit 1 }
if (-not $Run) { Write-Host "import: PSX_DECKKIT_SRC=$Kit; '$Unity' -batchmode -quit -projectPath '$Dest' -buildTarget StandaloneWindows64 -executeMethod PSXRacing.EditorTools.DeckKitImport.ImportAll -logFile '$Dest\deckkit_import.log' -psx-mute"; exit 0 }
$env:PSX_DECKKIT_SRC = $Kit
Remove-Item "$Dest\Screenshots\deckkit_import.txt" -Force -Confirm:$false -ErrorAction SilentlyContinue
$p = Start-Process -FilePath $Unity -ArgumentList @("-batchmode", "-quit", "-projectPath", "`"$Dest`"", "-executeMethod", "PSXRacing.EditorTools.DeckKitImport.ImportAll", "-logFile", "`"$Dest\deckkit_import.log`"", "-buildTarget", "StandaloneWindows64", "-psx-mute") -PassThru -WindowStyle Hidden
Wait-Process -Id $p.Id -Timeout 3600 -ErrorAction SilentlyContinue
$r = "$Dest\Screenshots\deckkit_import.txt"
if (Test-Path $r) { Get-Content $r | ForEach-Object { Write-Host $_ } } else { Write-Host "FAILED no import report (log $Dest\deckkit_import.log)"; exit 1 }
