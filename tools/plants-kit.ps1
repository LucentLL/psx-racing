# PLANTS-1217: Codex's roadside plant kit (owner's art folder, Roadside_Plants\Unity\RoadsidePlants) into a checkout or
# sandbox as Assets\RoadsidePlants (gitignored, like the store packs and tools\owner-trees.ps1's kits), WITH the .meta
# files (every model and texture keeps its GUID) and TextureCredits.txt. Only the groups the game uses or tests, and the
# maps at the sizes it reads: 1,024 px for grass, low plants and ground tiles, 2,048 px for shrubs and stems.
# No prefabs (URP previews), no roughness or AO maps except the stems'.
#
#   powershell -ExecutionPolicy Bypass -File tools\plants-kit.ps1 -Dest <project root> [-Art <art folder>]
param(
    [string]$Dest = (Split-Path -Parent $PSScriptRoot),
    [string]$Art = (Join-Path $env:USERPROFILE "OneDrive\Documents\Game Development\PSX Assets\PSX Racing")
)
$ErrorActionPreference = "Stop"
$kit = Join-Path $Art "Roadside_Plants\Unity\RoadsidePlants"
if (-not (Test-Path -LiteralPath (Join-Path $kit "Models"))) { Write-Warning "plants kit: no delivery at $kit"; exit 0 }
$dst = Join-Path $Dest "Assets\RoadsidePlants"
$groups = "PavementFringe|TallVerge|Fescue|Broomsedge|Thicket|Blackberry|CrapeMyrtle|RedMaple|Sourwood|FloweringDogwood|ChristmasFern|HayScentedFern|Rosebay|MountainLaurel|StemWood|StemMyrtle|PiedmontSummer|PiedmontDormant|BankSummer|BankFall|ShadeLitter|Boxwood|Azalea|WaxMyrtle"
$shrub = "Thicket|Blackberry|CrapeMyrtle|RedMaple|Sourwood|FloweringDogwood|Rosebay|MountainLaurel|StemWood|StemMyrtle|Boxwood|Azalea|WaxMyrtle"
New-Item -ItemType Directory -Force (Join-Path $dst "Textures") | Out-Null
$null = robocopy (Join-Path $kit "Models") (Join-Path $dst "Models") /E /XO /R:2 /W:2 /NFL /NDL /NJH /NJS /NP
foreach ($f in @("Models.meta", "Textures.meta", "TextureCredits.txt", "TextureCredits.txt.meta")) { Copy-Item (Join-Path $kit $f) $dst -Force }
$folderMeta = Join-Path $kit "..\RoadsidePlants.meta"
if (Test-Path -LiteralPath $folderMeta) { Copy-Item $folderMeta (Join-Path $Dest "Assets\") -Force }
$n = 0
foreach ($f in Get-ChildItem -LiteralPath (Join-Path $kit "Textures") -File) {
    if ($f.Name -notmatch "^($groups)_") { continue }
    if ($f.Name -match "_(ao|rough)\.png" -and $f.Name -notmatch "^Stem") { continue }
    $to = Join-Path $dst ("Textures\" + $f.Name)
    if ((Test-Path -LiteralPath $to) -and (Get-Item -LiteralPath $to).LastWriteTime -ge $f.LastWriteTime) { continue }
    Copy-Item -LiteralPath $f.FullName $to -Force
    if ($f.Name -like "*.meta") {
        $size = $(if ($f.Name -match "^($shrub)_") { "2048" } else { "1024" })
        $x = [IO.File]::ReadAllText($to)
        [IO.File]::WriteAllText($to, [regex]::Replace($x, "maxTextureSize: \d+", "maxTextureSize: $size"))
    }
    $n++
}
"RoadsidePlants: $(@(Get-ChildItem -LiteralPath (Join-Path $dst 'Models') -Filter *.fbx -File).Count) models, $n files copied now"
exit 0
