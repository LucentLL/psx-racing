# PHONE KIT (phone144-1225): the placeholder handset for a Unity project. It is made from a model the owner found on the web;
# its license is unknown and this repository is public, so neither the model nor anything made from it is ever committed
# (Assets/PSXRacing/Resources/Devices/PhoneKit is gitignored). It is for his own test builds only: PhoneModelImport.cs writes
# "PLACEHOLDER HANDSET IN THIS BUILD" into the build's log, and a public build (PSX_PUBLIC_BUILD=1, and every web build) stops
# while it is staged. A project without it has our own plain handset. The finished handset goes to Resources/Devices/Phone.
#
#   -Make    makes the kit once into -Kit: -Src = the model's .fbx, -Textures = its folder of pictures (no name plate and no
#            screen picture is read; Blender without a window, scripts in files off; about half an hour)
#   -Dest    copies the kit into a project; the import settings are made by the player build or by
#            -executeMethod PSXRacing.EditorTools.PhoneModelImport.Run
#   -Remove  with -Dest: takes it out of that project again
#   powershell -NoProfile -ExecutionPolicy Bypass -File tools\phone-kit.ps1 -Dest <project>
# Pure ASCII.
param(
    [string]$Dest = "", [switch]$Remove, [switch]$Make,
    [string]$Src = "", [string]$Textures = "", [int]$Size = 1024,
    [string]$Kit = "D:\Claude Code\phonekit",
    [string]$Blender = "C:\Program Files\Blender Foundation\Blender 4.1\blender.exe"
)
$ErrorActionPreference = "Stop"
$repo = Split-Path -Parent $PSScriptRoot
$need = @("handset_placeholder.fbx") + @("color", "normal", "metalsmooth", "ao", "glow" | ForEach-Object { "handset_placeholder_$_.png" })
if ($Make) {
    if (-not (Test-Path $Src) -or -not (Test-Path $Textures)) { Write-Host "FAILED -Make needs -Src (the .fbx) and -Textures (its folder)"; exit 1 }
    New-Item -ItemType Directory -Force $Kit | Out-Null
    $p = Start-Process -FilePath $Blender -ArgumentList @("-b", "--factory-startup", "--disable-autoexec", "--python", "`"$repo\tools\phone_kit_make.py`"", "--", "`"$Src`"", "`"$Textures`"", "`"$Kit`"", "$Size") -PassThru -WindowStyle Hidden -RedirectStandardOutput "$Kit\make.log"
    try { $p.PriorityClass = "BelowNormal" } catch {}
    $p.WaitForExit()
}
$at = if ($Dest) { "$Dest\Assets\PSXRacing\Resources\Devices\PhoneKit" } else { "" }
if ($Dest -and -not (Test-Path "$Dest\Assets\PSXRacing")) { Write-Host "FAILED no Unity project at $Dest"; exit 1 }
if ($Remove) {
    if (-not $Dest) { Write-Host "FAILED -Remove needs -Dest"; exit 1 }
    foreach ($f in $need) { Remove-Item "$at\$f", "$at\$f.meta" -Force -Confirm:$false -ErrorAction SilentlyContinue }
    if ((Test-Path $at) -and -not (Get-ChildItem $at)) { Remove-Item $at, "$at.meta" -Force -Confirm:$false -ErrorAction SilentlyContinue }
    Write-Host "OK the placeholder handset is out of $Dest"; exit 0
}
$gone = @($need | Where-Object { -not (Test-Path "$Kit\$_") })
if ($gone.Count) { Write-Host "FAILED the kit at $Kit is incomplete: $($gone -join ', ')"; exit 1 }
Write-Host "kit: $($need.Count) files in $Kit"
if (-not $Dest) { exit 0 }
New-Item -ItemType Directory -Force $at | Out-Null
foreach ($f in $need) { Copy-Item "$Kit\$f" "$at\$f" -Force }
Write-Host "OK placeholder handset staged in $at (his own test builds only)"
