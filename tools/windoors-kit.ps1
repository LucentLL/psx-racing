# WINDOORS KIT (desk144-1225): the owner's private desktop pictures from the art folder (Props\Windoors98_v0N).
# Assets/PSXRacing/Resources/Devices/WindoorsKit is ignored by git. Never commit the pictures (this repository is public).
#   -Dest      copies the teal picture with its import settings into the local Unity project.
#   -WithHill  the hill as well: only for the owner's own test builds and only with his yes. It was made from a real
#              system's wallpaper photo, so it may not be sold; the build log then says HILL WALLPAPER IN THIS BUILD,
#              NOT FOR SALE and a public build stops (Editor/WindoorsKitCheck.cs). Without -WithHill a hill that is there goes out.
#   -Remove    with -Dest: takes the staged files out of that project again.
# Only pick a finished set with a README. Older teal-only kits remain usable. A project without the pictures has the
# desk's own pattern, pixel door and name, without an error.
#   powershell -NoProfile -ExecutionPolicy Bypass -File tools\windoors-kit.ps1 -Dest <project>
param([string]$Dest = "", [switch]$Remove, [switch]$WithHill, [string]$Props = "C:\Users\mcgee\OneDrive\Documents\Game Development\PSX Assets\PSX Racing\Props")
$ErrorActionPreference = "Stop"
$repo = Split-Path -Parent $PSScriptRoot
if (-not $Dest -or -not (Test-Path "$Dest\Assets\PSXRacing")) { Write-Host "FAILED no Unity project at '$Dest'"; exit 1 }
$Dest = (Resolve-Path -LiteralPath $Dest).Path
$at = "$Dest\Assets\PSXRacing\Resources\Devices\WindoorsKit"
function Remove-WindoorsPicture([string[]]$Names) {
    foreach ($n in $Names) { foreach ($file in "$n.png", "$n.png.meta") { if (Test-Path -LiteralPath "$at\$file") { Remove-Item -LiteralPath "$at\$file" -Force -Confirm:$false } } }
}
if ($Remove) {
    Remove-WindoorsPicture 'teal', 'hill'
    if ((Test-Path $at) -and -not (Get-ChildItem $at -Force)) { Remove-Item -LiteralPath $at -Force -Confirm:$false; if (Test-Path "$at.meta") { Remove-Item -LiteralPath "$at.meta" -Force -Confirm:$false } }
    Write-Host "OK the Windoors pictures are out of $Dest"; exit 0
}
$size = "6x5_2304x1920"   # (the close view at 4K shows the picture about 1600 pixels high)
$from = Get-ChildItem $Props -Directory -Filter "Windoors98_v*" | Where-Object { (Test-Path "$($_.FullName)\README.md") -and (Test-Path "$($_.FullName)\Wallpapers\$size\Windoors98_Teal.png") } | Sort-Object Name | Select-Object -Last 1
if (-not $from) { Write-Host "FAILED no finished Windoors98 folder in $Props (the desk keeps its own door)"; exit 1 }
$source = "$($from.FullName)\Wallpapers\$size"
New-Item -ItemType Directory -Force $at | Out-Null
$m = [IO.File]::ReadAllText("$repo\Assets\PSXRacing\Resources\Devices\PcRoom\papers.png.meta")
$m = $m -replace 'maxTextureSize: 2048', 'maxTextureSize: 4096' -replace 'nPOTScale: 1', 'nPOTScale: 0' -replace 'textureCompression: 1', 'textureCompression: 2'
function Copy-WindoorsPicture([string]$Name, [string]$Guid) {
    $file = $Name.ToLowerInvariant() + '.png'
    Copy-Item -LiteralPath "$source\Windoors98_$Name.png" -Destination "$at\$file" -Force
    [IO.File]::WriteAllText("$at\$file.meta", ($m -replace 'guid: [0-9a-f]{32}', "guid: $Guid"))
}
Copy-WindoorsPicture Teal '5d1c7b0e94a24f6c8e3b2f7a61d09c48'
if ($WithHill) { Copy-WindoorsPicture Hill '4f6390c8966f4cc2ba09e393d4f20253'; Write-Host "HILL WALLPAPER STAGED, NOT FOR SALE" } else { Remove-WindoorsPicture 'hill' }
Write-Host "OK $($from.Name): Windoors picture staged in $at"
