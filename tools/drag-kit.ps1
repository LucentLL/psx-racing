# DRAG KIT (dragstrip-1225): the HD maps of the drag strip's three surfaces (Codex's Concord_Drag_1225, Default set only: drag_apron, drag_grip,
# drag_cast). They stay out of this public repository: the script lays them into the project's gitignored StoreGen\DragHD BEFORE the texture
# imports of a build (TextureHDTool.Import reads that folder with the other HD sets). Without them the strip wears its 512 px sheets, no error.
#   powershell -NoProfile -ExecutionPolicy Bypass -File tools\drag-kit.ps1 -Dest <project>
# The art folder is only read. Pure ASCII.
param(
    [Parameter(Mandatory = $true)][string]$Dest,
    [string]$Art = "$env:USERPROFILE\OneDrive\Documents\Game Development\PSX Assets\PSX Racing\Environment_HD\Candidates\Concord_Drag_1225\Default\HD"
)
$ErrorActionPreference = "Stop"
$Dest = $Dest.TrimEnd("\")
if (-not (Test-Path -LiteralPath "$Dest\Assets\PSXRacing")) { Write-Host "DRAGKIT FAILED no Unity project at $Dest"; exit 1 }
$n = 0
foreach ($s in "drag_apron", "drag_grip", "drag_cast") {
    foreach ($m in "", "_normal", "_rough", "_ao") {
        $f = "${s}_overhaul1_hd$m.png"
        if (-not (Test-Path -LiteralPath "$Art\$f")) { Write-Host "DRAGKIT FAILED missing: $Art\$f"; exit 1 }
        New-Item -ItemType Directory -Force "$Dest\StoreGen\DragHD" | Out-Null
        $a = Get-Item -LiteralPath "$Art\$f"; $b = Get-Item -LiteralPath "$Dest\StoreGen\DragHD\$f" -ErrorAction SilentlyContinue
        if ($null -eq $b -or $b.Length -ne $a.Length -or $b.LastWriteTimeUtc -ne $a.LastWriteTimeUtc) { Copy-Item -LiteralPath $a.FullName "$Dest\StoreGen\DragHD\$f" -Force }
        $n++
    }
}
Write-Host "DRAGKIT OK $n HD files in $Dest\StoreGen\DragHD"
