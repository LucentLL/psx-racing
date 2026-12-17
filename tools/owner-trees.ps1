# The owner's own tree models (Codex, 2026-12-17) into a checkout or sandbox: BOTH kits.
#   Charlotte_Edge_Evergreens  -> Assets\CharlotteEdgeEvergreens  (loblolly pine, red cedar, magnolia: the city)
#   Mountain_Conifers          -> Assets\MountainConifers         (hemlock, white pine, spruce, fir, snags: the stages)
# About 470 MB together, so they are gitignored like the store packs and copied from his art folder WITH their .meta
# files (every model and texture keeps its GUID) and their TextureCredits.txt, which must stay with the textures
# (CC BY / CC BY-SA photographs). The art folder is never written to. A missing kit is a warning: the builder then
# makes what it made before (PSXRacingBuilder.OwnerTrees.cs).
#
#   powershell -ExecutionPolicy Bypass -File tools\owner-trees.ps1 -Dest <project root> [-Art <art folder>]
#
# No /MIR: the builder sets importer sizes in the copy's .meta files, and /XO leaves those (newer) as they are.
param(
    [string]$Dest = (Split-Path -Parent $PSScriptRoot),
    [string]$Art = (Join-Path $env:USERPROFILE "OneDrive\Documents\Game Development\PSX Assets\PSX Racing")
)
$ErrorActionPreference = "Stop"
$assets = Join-Path $Dest "Assets"
if (-not (Test-Path -LiteralPath $assets)) { throw "not a Unity project: $Dest" }
foreach ($k in @(@("Charlotte_Edge_Evergreens", "CharlotteEdgeEvergreens"), @("Mountain_Conifers", "MountainConifers"))) {
    $src = Join-Path $Art ($k[0] + "\Unity\" + $k[1])
    if (-not (Test-Path -LiteralPath (Join-Path $src "Models"))) { Write-Warning "owner trees: no delivery at $src"; continue }
    $dst = Join-Path $assets $k[1]
    $null = robocopy $src $dst /E /XO /XD Stands /R:2 /W:2 /NFL /NDL /NJH /NJS /NP
    if ($LASTEXITCODE -ge 8) { throw "robocopy failed ($LASTEXITCODE) copying $src -> $dst" }
    # the 4,096 maps are read at 2,048 (PSXRacingBuilder.OwnerTrees.cs, OwnerTreeTexels): set here, so they import once
    foreach ($m in Get-ChildItem -LiteralPath (Join-Path $dst "Textures") -Filter *.png.meta -File) {
        $x = [IO.File]::ReadAllText($m.FullName)
        if ($x.Contains("maxTextureSize: 4096")) { [IO.File]::WriteAllText($m.FullName, $x.Replace("maxTextureSize: 4096", "maxTextureSize: 2048")) }
    }
    "$($k[1]): $(@(Get-ChildItem -LiteralPath (Join-Path $dst 'Models') -Filter *.fbx -File).Count) models, $(@(Get-ChildItem -LiteralPath (Join-Path $dst 'Textures') -Filter *.png -File).Count) textures"
}
exit 0