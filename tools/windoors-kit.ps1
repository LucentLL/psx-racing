# WINDOORS KIT (desk144-1225): the owner's own picture for the computer's desktop (Props\Windoors98_v0N in his art folder),
# staged into a Unity project and never committed (Assets/PSXRacing/Resources/Devices/WindoorsKit is gitignored; this repository
# is public). A project without it has the desk's own pattern, pixel door and name, without an error.
#   -Dest    copies the teal picture in, with its import settings (whole size, clamped, BC7)
#   -Remove  with -Dest: takes it out of that project again
#   The newest version of the folder that has its README.md is taken (a version without one is still being checked).
#   Windoors98_Hill.png is NOT taken: it was made from a real system's wallpaper photo, so it may not go into the game.
#   powershell -NoProfile -ExecutionPolicy Bypass -File tools\windoors-kit.ps1 -Dest <project>
# Pure ASCII.
param([string]$Dest = "", [switch]$Remove, [string]$Props = "C:\Users\mcgee\OneDrive\Documents\Game Development\PSX Assets\PSX Racing\Props")
$ErrorActionPreference = "Stop"
$repo = Split-Path -Parent $PSScriptRoot
if (-not $Dest -or -not (Test-Path "$Dest\Assets\PSXRacing")) { Write-Host "FAILED no Unity project at '$Dest'"; exit 1 }
$at = "$Dest\Assets\PSXRacing\Resources\Devices\WindoorsKit"
if ($Remove) {
    Remove-Item "$at\teal.png", "$at\teal.png.meta" -Force -Confirm:$false -ErrorAction SilentlyContinue
    if ((Test-Path $at) -and -not (Get-ChildItem $at)) { Remove-Item $at, "$at.meta" -Force -Confirm:$false -ErrorAction SilentlyContinue }
    Write-Host "OK the Windoors picture is out of $Dest"; exit 0
}
$from = Get-ChildItem $Props -Directory -Filter "Windoors98_v*" | Where-Object { (Test-Path "$($_.FullName)\README.md") -and (Test-Path "$($_.FullName)\Wallpapers\6x5_2304x1920\Windoors98_Teal.png") } | Sort-Object Name | Select-Object -Last 1
if (-not $from) { Write-Host "FAILED no finished Windoors98 folder in $Props (the desk keeps its own door)"; exit 1 }
New-Item -ItemType Directory -Force $at | Out-Null
Copy-Item "$($from.FullName)\Wallpapers\6x5_2304x1920\Windoors98_Teal.png" "$at\teal.png" -Force
# the import settings of the desk's papers beside it, for a picture that is shown whole
$m = [IO.File]::ReadAllText("$repo\Assets\PSXRacing\Resources\Devices\PcRoom\papers.png.meta")
$m = $m -replace 'guid: [0-9a-f]{32}', 'guid: 5d1c7b0e94a24f6c8e3b2f7a61d09c48' -replace 'maxTextureSize: 2048', 'maxTextureSize: 4096' -replace 'nPOTScale: 1', 'nPOTScale: 0' -replace 'textureCompression: 1', 'textureCompression: 2'
[IO.File]::WriteAllText("$at\teal.png.meta", $m)
Write-Host "OK $($from.Name): the Windoors picture staged in $at"
