# sounds-1224: stage the clips of the owner's sound packs for a Unity project (tools\sound-packs.py says what and why).
# Needs Python with numpy. For a build to go by: exit 0 "SOUNDS OK: 118 clips ...", 1 "SOUNDS FAILED ..." (a bad clip),
# 3 "SOUNDS NOT STAGED: reason" (no Python, no packs, clips missing): built like that the game has only its old sounds.
# Pure ASCII. Usage: powershell -NoProfile -ExecutionPolicy Bypass -File tools\sound-packs.ps1 -Dest <project>
param([Parameter(Mandatory = $true)][string]$Dest)
$py = @("$env:LOCALAPPDATA\Programs\Python\Python313\python.exe") + @(Get-Command python.exe -ErrorAction SilentlyContinue | ForEach-Object { $_.Source }) |
    Where-Object { $_ -and (Test-Path $_) -and $_ -notlike '*WindowsApps*' } | Select-Object -First 1
if (-not $py) { Write-Host "SOUNDS NOT STAGED: no Python on this machine"; exit 3 }
& $py -I (Join-Path $PSScriptRoot "sound-packs.py") $Dest
exit $LASTEXITCODE
