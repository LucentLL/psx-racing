# Where the flagger stands on EVERY road of the sanctioned cups (the list comes from Scripts\LifeSim\Events.cs), in numbers, no graphics card:
# what is under each foot, how far the nearest pavement is. For after the last merge and the scene bake: it reads the scenes as they are in -Project.
#
#   powershell -NoProfile -ExecutionPolicy Bypass -File tools\flagger-list.ps1 -Project C:\Users\mcgee\PSXLab
#
# The project's own code is run, nothing is copied into it (the people kit must be staged: tools\people-kit.ps1). 10 to 15 minutes for ten roads (-Tiles = the baked city), silent, no window.
# FAILED = a road without its scene, nobody there, a foot on a rail or a wall (layer Solid), a foot more than 10 cm (4 in) off the ground,
# pavement nearer than 0.61 m (2 ft). Exit code 0 = none failed, 1 = some did, 2 = the editor did not get to the end. The whole report: <Out>\race_shots.txt. Pure ASCII.
param([Parameter(Mandatory = $true)][string]$Project, [string]$Out = "", [int]$Minutes = 30, [int]$MaxGB = 114, [string]$Tiles = "C:\Users\mcgee\PSXLab\CityTiles", [string]$Unity = "C:\Program Files\Unity\Hub\Editor\6000.5.5f1\Editor\Unity.exe")
$ErrorActionPreference = "Stop"
$Project = (Resolve-Path -LiteralPath $Project).Path.TrimEnd("\"); if (-not $Out) { $Out = "$Project\Logs\flagger-list" }
if (@(Get-Process PSXRacing -ErrorAction SilentlyContinue | Where-Object { $_.MainWindowHandle -ne 0 }).Count -gt 0) { Write-Host "his game is open: nothing started"; exit 2 }
if (Test-Path -LiteralPath "$Project\Temp\UnityLockfile") { try { [IO.File]::Open("$Project\Temp\UnityLockfile", "Open", "ReadWrite", "None").Close() } catch { Write-Host "an editor has $Project open: nothing started"; exit 2 } }
New-Item -ItemType Directory -Force $Out | Out-Null; $report = "$Out\race_shots.txt"; $log = "$Out\editor.log"; Remove-Item -LiteralPath $report -ErrorAction SilentlyContinue
$set = @{ PSX_RS_PLAN = "cups"; PSX_RS_OUT = $Out; PSX_PROFILE = "PC"; PSX_HD = "1"; PSX_PC_CONTENT = "1" }; $old = @{}
if (Test-Path -LiteralPath $Tiles) { $set.PSX_TILECACHE_DIR = $Tiles.Replace("\", "/") }   # (the baked city: without it the two city roads build theirs for many minutes)
foreach ($k in $set.Keys) { $old[$k] = [Environment]::GetEnvironmentVariable($k); [Environment]::SetEnvironmentVariable($k, $set[$k]) }
try { $p = Start-Process $Unity -PassThru -WindowStyle Hidden -ArgumentList @("-batchmode", "-nographics", "-psx-mute", "-projectPath", "`"$Project`"", "-buildTarget", "StandaloneWindows64", "-executeMethod", "PSXRacing.EditorTools.RaceShots.Run", "-logFile", "`"$log`"") }
finally { foreach ($k in $set.Keys) { [Environment]::SetEnvironmentVariable($k, $old[$k]) } }
$com = New-Object Diagnostics.PerformanceCounter("Memory", "Committed Bytes"); $h = $p.Handle; $p.PriorityClass = "BelowNormal"; $t0 = Get-Date; $done = $null; Write-Host "editor $($p.Id) started $($t0.ToString('HH:mm:ss')), $Minutes minutes at most"
while (-not $p.HasExited) {
    Start-Sleep 3
    if (((Get-Date) - $t0).TotalMinutes -gt $Minutes) { Write-Host "TIME IS UP: editor $($p.Id) is ended"; $p.Kill(); break }
    if ($com.NextValue() / 1GB -gt $MaxGB) { Write-Host "OVER $MaxGB GB of memory promised on this machine: editor $($p.Id) is ended"; $p.Kill(); break }
    # (an editor that has given its report and hangs while closing: ended 40 s later)
    if ((Test-Path -LiteralPath $report) -and (Select-String -LiteralPath $report -Pattern "^RACE PEOPLE" -Quiet)) { if (-not $done) { $done = Get-Date } elseif (((Get-Date) - $done).TotalSeconds -gt 40) { $p.Kill(); break } }
}
if (-not (Test-Path -LiteralPath $report)) { Write-Host "NO REPORT, see $log"; Select-String -LiteralPath $log -Pattern "error CS|Exception" -ErrorAction SilentlyContinue | Select-Object -First 8 | ForEach-Object { $_.Line }; exit 2 }
Select-String -LiteralPath $report -Pattern "FLAGGER|FAIL|^RACE PEOPLE" -CaseSensitive | ForEach-Object { $_.Line.Trim() }
Write-Host "$([int]((Get-Date) - $t0).TotalMinutes) minutes, $((Select-String -LiteralPath $report -Pattern 'FLAGGER' -CaseSensitive).Count) roads"
if (-not (Select-String -LiteralPath $report -Pattern "^RACE PEOPLE" -Quiet)) { Write-Host "NOT FINISHED"; exit 2 }
if (Select-String -LiteralPath $report -Pattern "FAIL" -CaseSensitive -Quiet) { Write-Host "FLAGGERS: FAILED"; exit 1 }
Write-Host "FLAGGERS: ALL GOOD"; exit 0
