# WINDOORS KIT (desk144-1225): the owner's private desktop pictures from the art folder.
# Assets/PSXRacing/Resources/Devices/WindoorsKit is ignored by git. Never commit the pictures.
#   -Dest    copies both backgrounds with their import settings into the local Unity project.
#   -Remove  with -Dest: takes the staged files out of that project again.
# Only pick a finished set with a README. Older teal-only kits remain usable.
#   powershell -NoProfile -ExecutionPolicy Bypass -File tools\windoors-kit.ps1 -Dest <project>
param([string]$Dest = "", [switch]$Remove, [string]$Props = "C:\Users\mcgee\OneDrive\Documents\Game Development\PSX Assets\PSX Racing\Props")
$ErrorActionPreference = "Stop"
if (-not $Dest -or -not (Test-Path "$Dest\Assets\PSXRacing")) { Write-Host "FAILED no Unity project at '$Dest'"; exit 1 }
$Dest = (Resolve-Path -LiteralPath $Dest).Path
$at = "$Dest\Assets\PSXRacing\Resources\Devices\WindoorsKit"
if ($Remove) {
    foreach ($file in 'teal.png','teal.png.meta','hill.png','hill.png.meta') {
        Remove-Item -LiteralPath "$at\$file" -Force -Confirm:$false -ErrorAction SilentlyContinue
    }
    if ((Test-Path $at) -and -not (Get-ChildItem $at -Force)) { Remove-Item -LiteralPath $at, "$at.meta" -Force -Confirm:$false -ErrorAction SilentlyContinue }
    Write-Host "OK the Windoors pictures are out of $Dest"; exit 0
}
$from = Get-ChildItem $Props -Directory -Filter "Windoors98_v*" | Where-Object { (Test-Path "$($_.FullName)\README.md") -and (Test-Path "$($_.FullName)\Wallpapers\4x3_1280x960\Windoors98_Teal.png") } | Sort-Object Name | Select-Object -Last 1
if (-not $from) { Write-Host "FAILED no finished Windoors98 folder in $Props (the desk keeps its own door)"; exit 1 }
$source = "$($from.FullName)\Wallpapers\4x3_1280x960"
New-Item -ItemType Directory -Force $at | Out-Null
$m = [IO.File]::ReadAllText("$at\..\PcRoom\papers.png.meta")
$m = $m -replace 'nPOTScale: 1', 'nPOTScale: 0' -replace 'textureCompression: 1', 'textureCompression: 2'
function Copy-WindoorsPicture([string]$Name, [string]$Guid) {
    $file = $Name.ToLowerInvariant() + '.png'
    Copy-Item -LiteralPath "$source\Windoors98_$Name.png" -Destination "$at\$file" -Force
    [IO.File]::WriteAllText("$at\$file.meta", ($m -replace 'guid: [0-9a-f]{32}', "guid: $Guid"))
}
Copy-WindoorsPicture Teal '5d1c7b0e94a24f6c8e3b2f7a61d09c48'
if (Test-Path "$source\Windoors98_Hill.png") { Copy-WindoorsPicture Hill '4f6390c8966f4cc2ba09e393d4f20253' }
Write-Host "OK $($from.Name): Windoors backgrounds staged in $at"

