# envpacks-1224: the owner's three bought environments (car dealership, car service garage, underground garage) for a Unity project.
# The packs are paid content and this repository is public: nothing of them is ever committed (Assets/StoreAssets, EnvRoomsBuilt and
# Resources/EnvRooms are gitignored). A project without them builds and runs with the pages as they were.
#
#   -Kit    the finished rooms (prefabs, welded meshes, light maps and only the pack maps they use), made once by -Pack
#   -Dest   put the kit into a project: that is all a build needs, no pack and no baking
#   -Pack   take the finished rooms out of the project that built them (-From) into the kit (-Rooms: which; the kit then holds only those)
#   -Stage  the unpacked packs, for the project that builds the rooms: copies them in and draws our own signs (tools\env-rooms-art.py)
#
#   powershell -NoProfile -ExecutionPolicy Bypass -File tools\env-rooms.ps1 -Dest <project>
# Building a room again (minutes): -Stage <project>, then Unity -executeMethod PSXRacing.EditorTools.EnvRoomBuilder.Build with
# PSX_ENV_ROOMS=Showroom,Service (on the graphics card, or without it: -force-d3d11 -force-driver-type-warp; never -nographics, it
# bakes no bounced light), then -Pack -From <project> -Rooms Showroom. The street outside the windows: CityRefSpots.RunRoomView in a
# project that has the city, then tools\env-rooms-street.py; -Pack keeps the pictures in the kit's street folder, -Stage brings them. Pure ASCII.
param(
    [string]$Dest = "", [string]$From = "", [switch]$Pack, [string]$Stage = "", [string]$Rooms = "Showroom,Service,Garage,Home",
    [string]$Kit = "D:\Claude Code\envrooms_kit",
    [string]$Unpacked = "D:\Claude Code\scratch_1224\envpacks\staged\Assets\StoreAssets\FANNC",
    [string]$Python = "$env:LOCALAPPDATA\Programs\Python\Python313\python.exe"
)
$ErrorActionPreference = "Stop"
$repo = Split-Path -Parent $PSScriptRoot
function Copy-Tree($a, $b) { robocopy $a $b /E /NFL /NDL /NJH /NJS /NP /R:1 /W:1 | Out-Null; if ($LASTEXITCODE -ge 8) { Write-Host "FAILED copy $a -> $b"; exit 1 } }
if ($Stage) {
    if (-not (Test-Path "$Stage\Assets\PSXRacing")) { Write-Host "FAILED no Unity project at $Stage"; exit 1 }
    if (-not (Test-Path $Unpacked)) { Write-Host "FAILED no unpacked packs at $Unpacked"; exit 1 }
    Copy-Tree $Unpacked "$Stage\Assets\StoreAssets\FANNC"
    & $Python "$repo\tools\env-rooms-floors.py" "$Stage\Assets\StoreAssets\FANNC\Own"
    & $Python "$repo\tools\env-rooms-art.py" "$Stage\Assets\StoreAssets\FANNC\Own"
    if (Test-Path "$Kit\street") { Copy-Tree "$Kit\street" "$Stage\Assets\StoreAssets\FANNC\Own\street~" } else { Write-Host "no street pictures in $Kit\street: a tree line stands outside" }
    Write-Host "staged the packs in $Stage"
}
if ($Pack) {
    if (-not $From) { Write-Host "FAILED -Pack needs -From <project>"; exit 1 }
    $want = @()
    foreach ($room in $Rooms.Split(",")) {
        $list = "$From\Assets\PSXRacing\EnvRoomsBuilt\needs_$($room.Trim()).txt"
        if (-not (Test-Path $list)) { Write-Host "FAILED no $list (EnvRoomBuilder.Build writes it)"; exit 1 }
        $want += Get-Content $list
    }
    $want = @($want | Sort-Object -Unique)
    # the kit is only ever this script's own work: the last one goes, so no file of an older bake stays behind
    if (Test-Path "$Kit\Assets\PSXRacing\Resources\EnvRooms") { Remove-Item -Recurse -Force "$Kit\Assets" }
    New-Item -ItemType Directory -Force "$Kit\street" | Out-Null
    # (street~: a name Unity does not look into, so a strip is imported once, as the build's own copy)
    Get-ChildItem "$From\Assets\StoreAssets\FANNC\Own\street~", "$From\Assets\StoreAssets\FANNC\Own" -Filter "street_*_*_*.png" -ErrorAction SilentlyContinue | Copy-Item -Destination "$Kit\street" -Force
    $n = 0; $bytes = 0
    foreach ($rel in $want) {
        if (-not $rel.Trim()) { continue }
        foreach ($f in @($rel, "$rel.meta")) {
            $src = Join-Path $From $f; $to = Join-Path $Kit $f
            if (-not (Test-Path -LiteralPath $src)) { Write-Host "FAILED missing $src"; exit 1 }
            New-Item -ItemType Directory -Force (Split-Path -Parent $to) | Out-Null
            Copy-Item -LiteralPath $src $to -Force
            $bytes += (Get-Item -LiteralPath $src).Length
        }
        $n++
    }
    Write-Host ("packed {0} files, {1:N1} MB in {2}" -f $n, ($bytes / 1MB), $Kit)
}
if ($Dest) {
    if (-not (Test-Path "$Dest\Assets\PSXRacing")) { Write-Host "FAILED no Unity project at $Dest"; exit 1 }
    if (-not (Test-Path "$Kit\Assets\PSXRacing\Resources\EnvRooms")) { Write-Host "FAILED no kit at $Kit"; exit 1 }
    $files = @(Get-ChildItem -LiteralPath "$Kit\Assets" -Recurse -File)
    $inKit = @($files | Where-Object { $_.Extension -eq ".prefab" -and $_.DirectoryName -like "*\Resources\EnvRooms" } | ForEach-Object { $_.BaseName })
    if ($inKit.Count -eq 0) { Write-Host "FAILED no room in the kit at $Kit"; exit 1 }
    Copy-Tree "$Kit\Assets" "$Dest\Assets"
    # every file of the kit stands in the project, whole
    foreach ($f in $files) {
        $to = Get-Item -LiteralPath ($Dest + $f.FullName.Substring($Kit.TrimEnd("\").Length)) -ErrorAction SilentlyContinue
        if (-not $to -or $to.Length -ne $f.Length) { Write-Host "FAILED did not arrive: $($f.FullName)"; exit 1 }
    }
    Write-Host ("env-rooms: ok, {0}: {1} files, {2:N1} MB in {3}" -f ($inKit -join ", "), $files.Count, (($files | Measure-Object Length -Sum).Sum / 1MB), $Dest)
}
if (-not ($Dest -or $Pack -or $Stage)) { Write-Host "FAILED nothing asked: -Dest, -Pack or -Stage"; exit 1 }
exit 0
