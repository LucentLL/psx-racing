# PEOPLE KIT (people151-1230): the figures at the drag strip, the car meets and Tony's: meshes, loops and pictures made from the owner's 100 retro characters
# (a store pack: none of it may be in this public repository). Lays the kit into the project's gitignored Assets\PSXRacing\Resources\People
# BEFORE the asset import of a build. A build without the kit has no people and says nothing.
#   powershell -NoProfile -ExecutionPolicy Bypass -File tools\people-kit.ps1 -Dest <project>
# kit22: the wardrobe of Creator_v22 (creator154-0102); builds from before it need -Kit "D:\Claude Code\peoplekit\kit".
# kit.txt lists every file with its size; when one is missing or cut short: exit 1, "PEOPLEKIT FAILED", nothing copied. Pure ASCII.
param(
    [Parameter(Mandatory = $true)][string]$Dest,
    [string]$Kit = "D:\Claude Code\peoplekit\kit22"
)
$ErrorActionPreference = "Stop"
$Dest = $Dest.TrimEnd("\")
if (-not (Test-Path -LiteralPath "$Dest\Assets\PSXRacing")) { Write-Host "PEOPLEKIT FAILED no Unity project at $Dest"; exit 1 }
if (-not (Test-Path -LiteralPath "$Kit\kit.txt")) { Write-Host "PEOPLEKIT FAILED no kit at $Kit"; exit 1 }
$files = @(); $bad = @()
foreach ($line in (Get-Content -LiteralPath "$Kit\kit.txt" | Select-Object -Skip 1)) {
    if (-not $line.Trim()) { continue }
    $w = $line.Split(" "); $f = Get-Item -LiteralPath "$Kit\$($w[0])" -ErrorAction SilentlyContinue
    if ($null -eq $f -or $f.Length -ne [long]$w[1]) { $bad += $w[0] } else { $files += $f }
}
if ($bad.Count -gt 0) { Write-Host "PEOPLEKIT FAILED $($bad.Count) files missing or cut short, nothing was copied: $($bad -join ', ')"; exit 1 }
$to = "$Dest\Assets\PSXRacing\Resources\People"
New-Item -ItemType Directory -Force $to | Out-Null
$n = 0
foreach ($a in $files + (Get-Item -LiteralPath "$Kit\kit.txt")) {
    $b = Get-Item -LiteralPath "$to\$($a.Name)" -ErrorAction SilentlyContinue
    if ($null -eq $b -or $b.Length -ne $a.Length -or $b.LastWriteTimeUtc -ne $a.LastWriteTimeUtc) { Copy-Item -LiteralPath $a.FullName "$to\$($a.Name)" -Force; $n++ }
}
# (a figure struck from the kit goes from the project too)
$names = @{}; foreach ($a in $files) { $names[$a.Name] = 1 }
foreach ($b in Get-ChildItem -LiteralPath $to -File | Where-Object { $_.Name -match '^([ptcnro]\d{3}|w[cms]_\w+)\.' }) { if (-not $names.ContainsKey($b.Name) -and -not ($b.Name -match '\.bytes\.meta$')) { Remove-Item -LiteralPath $b.FullName -Confirm:$false } }
Write-Host "PEOPLEKIT OK $($files.Count) files in $to, $n copied"
