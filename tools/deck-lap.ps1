# THE DRIVABLE DECKS' LAPS without a picture (decks3-1224): Editor/DeckLapCheck.cs in a project that has the Charlotte scene.
#   powershell -NoProfile -ExecutionPolicy Bypass -File tools\deck-lap.ps1 -Project <project> [-Ids "way,way"] [-Speed 12] [-MaxMin 8]
# No graphics, no paint faces, no frame drawn: the log stays small. Idle priority (or -Priority), off logical processors 12 to 15 (a bake's own), four job
# threads. It stops only the editor it started. Prints the result lines; exit 0 clean, 1 a failed lap, 3 over its time. Pure ASCII.
param([Parameter(Mandatory = $true)][string]$Project, [string]$Ids = "", [string]$Speed = "12", [int]$MaxMin = 8, [string]$Log = "", [string]$Priority = "Idle",
      [string]$Unity = "C:\Program Files\Unity\Hub\Editor\6000.5.5f1\Editor\Unity.exe")
$ErrorActionPreference = "Stop"
if (-not (Test-Path "$Project\Assets\PSXRacing")) { Write-Host "FAILED no project at $Project"; exit 2 }
if (Test-Path "$Project\Temp\UnityLockfile") { try { [IO.File]::Open("$Project\Temp\UnityLockfile", 'Open', 'ReadWrite', 'None').Close() } catch { Write-Host "FAILED an editor has $Project open"; exit 2 } }
if (-not $Log) { $Log = "$Project\deck_lap.log" }
$env:PSX_DECK_SPEED = $Speed; $env:PSX_DECK_FAST = "1"; $env:PSX_DECK_SHOTS = ""; $env:PSX_DECK_LAPS = ""
if ($Ids) { $env:PSX_DECK_IDS = $Ids } else { Remove-Item Env:PSX_DECK_IDS -ErrorAction SilentlyContinue }
$out = "$Project\PSXRacing_deck_lap.txt"; Remove-Item $out -Force -Confirm:$false -ErrorAction SilentlyContinue
$sets = "GraphicsSettings.asset", "QualitySettings.asset", "ProjectSettings.asset" | ForEach-Object { "$Project\ProjectSettings\$_" }
$was = $sets | ForEach-Object { (Get-FileHash $_).Hash }
$t0 = Get-Date
$p = Start-Process -FilePath $Unity -PassThru -WindowStyle Hidden -ArgumentList "-batchmode -nographics -projectPath `"$Project`" -buildTarget StandaloneWindows64 -executeMethod PSXRacing.EditorTools.DeckLapCheck.Run -logFile `"$Log`" -job-worker-count 4 -psx-mute"
try { $p.PriorityClass = $Priority; $p.ProcessorAffinity = [IntPtr]0x0FFF } catch { Write-Host "priority not set" }
while (-not $p.HasExited) {
    Start-Sleep 3
    if (((Get-Date) - $t0).TotalMinutes -gt $MaxMin) { $p.Kill(); $p.WaitForExit(20000) | Out-Null; Write-Host "FAILED over $MaxMin minutes"; if (Test-Path $Log) { Get-Content $Log | Where-Object { $_ -like "[[]DeckLap]*" } }; exit 3 }
}
Write-Host ("{0:0.0} min, log {1:0} MB" -f ((Get-Date) - $t0).TotalMinutes, ((Get-Item $Log).Length / 1MB))
$now = $sets | ForEach-Object { (Get-FileHash $_).Hash }
if (($was -join ' ') -ne ($now -join ' ')) { Write-Host "WARNING the project's graphics or quality settings changed on disk: look at them before the next build" }
if (-not (Test-Path $out)) { Write-Host "FAILED no result (log $Log)"; exit 2 }
Get-Content $out | ForEach-Object { Write-Host $_ }
exit $p.ExitCode
