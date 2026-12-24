# sounds-1224: stage the clips of the owner's sound packs for a Unity project (tools\sound-packs.py says what and why).
# Needs Python with numpy. No packs or no Python: the game keeps the sounds it had; only a bad clip is a failure.
# Pure ASCII. Usage: powershell -NoProfile -ExecutionPolicy Bypass -File tools\sound-packs.ps1 -Dest <project>
param([Parameter(Mandatory = $true)][string]$Dest)
$py = @("$env:LOCALAPPDATA\Programs\Python\Python313\python.exe") + @(Get-Command python.exe -ErrorAction SilentlyContinue | ForEach-Object { $_.Source }) |
    Where-Object { $_ -and (Test-Path $_) -and $_ -notlike '*WindowsApps*' } | Select-Object -First 1
if (-not $py) { Write-Host "SOUNDS OK: no Python here, nothing staged; the game keeps the sounds it had"; exit 0 }
& $py -I (Join-Path $PSScriptRoot "sound-packs.py") $Dest
exit $LASTEXITCODE
