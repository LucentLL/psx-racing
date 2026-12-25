# UPTOWN KIT (uptown-1224): the wall arrays of the UPTOWN LOOK (Codex's art: 22 wall materials as three HD arrays and one Enhanced
# one, 370 MB as Unity text assets, about 180 MB in a PC build). Too heavy for this public repository: Resources/UptownR2 is
# gitignored, and a project without it builds and runs with the old walls.
#
#   -Make           copies the arrays out of the art package into -Kit and marks them not readable (no second copy in main memory)
#   -Dest <project> puts the kit into a PC project (its .meta files with it: the ids never change)
#   -Remove -Dest   takes it out again: DO THIS BEFORE AN ANDROID OR WEB BUILD (a Resources folder ships whole; Editor/UptownKitGuard.cs
#                   stops such a build with the kit in)
#   powershell -NoProfile -ExecutionPolicy Bypass -File tools\uptown-kit.ps1 -Dest <project>
# Pure ASCII.
param(
    [string]$Dest = "", [switch]$Make, [switch]$Remove,
    [string]$Kit = "D:\Claude Code\uptownkit",
    [string]$Art = "$env:USERPROFILE\OneDrive\Documents\Game Development\PSX Assets\PSX Racing\Environment_HD\Candidates\Uptown_Drive_R2\Unity\Assets\PSXRacing\Resources\UptownR2"
)
$ErrorActionPreference = "Stop"
$names = @("Colour", "Normal", "Surface", "Enhanced")
$files = @($names | ForEach-Object { "$_.asset"; "$_.asset.meta" })
if ($Make) {
    New-Item -ItemType Directory -Force $Kit | Out-Null
    foreach ($f in $files) {
        if (-not (Test-Path -LiteralPath "$Art\$f")) { Write-Host "FAILED not in the art package: $Art\$f"; exit 1 }
        Copy-Item -LiteralPath "$Art\$f" "$Kit\$f" -Force
    }
    foreach ($n in $names) {
        # "m_IsReadable: 1" stands in the first few lines; one byte changes in place
        $s = [System.IO.File]::Open("$Kit\$n.asset", "Open", "ReadWrite")
        try {
            $b = New-Object byte[] 4096; $got = $s.Read($b, 0, 4096)
            $at = [System.Text.Encoding]::ASCII.GetString($b, 0, $got).IndexOf("m_IsReadable: 1")
            if ($at -ge 0) { $s.Position = $at + 14; $s.WriteByte(48) }
        } finally { $s.Close() }
    }
}
$gone = @($files | Where-Object { -not (Test-Path -LiteralPath "$Kit\$_") })
if ($gone.Count -and -not $Remove) { Write-Host "FAILED the kit at $Kit is incomplete: $($gone -join ', ')"; exit 1 }
if (-not $Dest) { Write-Host "OK kit: $($files.Count) files in $Kit"; exit 0 }
if (-not (Test-Path -LiteralPath "$Dest\Assets\PSXRacing\Resources")) { Write-Host "FAILED no Unity project at $Dest"; exit 1 }
$to = "$Dest\Assets\PSXRacing\Resources\UptownR2"
if ($Remove) {
    foreach ($f in $files) { if (Test-Path -LiteralPath "$to\$f") { Remove-Item -LiteralPath "$to\$f" -Force -Confirm:$false } }
    if ((Test-Path -LiteralPath $to) -and -not (Get-ChildItem -LiteralPath $to -Force)) { Remove-Item -LiteralPath $to -Force -Confirm:$false; Remove-Item -LiteralPath "$to.meta" -Force -Confirm:$false -ErrorAction SilentlyContinue }
    Write-Host "OK the kit is out of $Dest"; exit 0
}
New-Item -ItemType Directory -Force $to | Out-Null
foreach ($f in $files) { if (-not (Test-Path -LiteralPath "$to\$f") -or (Get-Item -LiteralPath "$to\$f").Length -ne (Get-Item -LiteralPath "$Kit\$f").Length) { Copy-Item -LiteralPath "$Kit\$f" "$to\$f" -Force } }
Write-Host "OK the kit is in $Dest"
