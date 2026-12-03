# THE BOGUE BANKS DUNES (beach-dunes, 2026-12-03): one Unity job in a sandbox, started DETACHED (hidden, batch
# mode, never play mode), its process id written to <scratch>\job.pid so the caller waits on it in its own
# bounded steps. Code (Scripts, Editor, Shaders) is mirrored first; the Coast & Dunes kit is staged if missing.
#
#   powershell -ExecutionPolicy Bypass -File tools\beach-shots.ps1 -Method Probe       -Project C:\Users\mcgee\PSXPerf -Scratch <dir>
#   powershell -ExecutionPolicy Bypass -File tools\beach-shots.ps1 -Method BuildVenues -Project ... (BS_VENUES, PSX_BEACH_DUNES)
#   powershell -ExecutionPolicy Bypass -File tools\beach-shots.ps1 -Method Shots       -Project ...
# The caller holds the sandbox's AGENT_LOCK.txt for the job.
param([Parameter(Mandatory = $true)][string]$Method, [Parameter(Mandatory = $true)][string]$Project,
      [Parameter(Mandatory = $true)][string]$Scratch, [string]$Tag = "")
$ErrorActionPreference = "Stop"
$src = Split-Path -Parent $PSScriptRoot
$unity = "C:\Program Files\Unity\Hub\Editor\6000.5.5f1\Editor\Unity.exe"
foreach ($d in @("Assets\PSXRacing\Scripts", "Assets\PSXRacing\Editor", "Assets\PSXRacing\Shaders")) {
    robocopy "$src\$d" "$Project\$d" /MIR /NFL /NDL /NJH /NJS /NP /MT:8 /R:1 /W:1 | Out-Null
}
& "$PSScriptRoot\store-assets.ps1" -Dest $Project -Only "Coast" | Out-Null
$env:PSX_BUILD_TARGET = "StandaloneWindows64"
$env:PSX_PROFILE = "PC"
$env:PSX_PC_CONTENT = "1"
$env:PSX_WATCH = "0"
$log = Join-Path $Scratch ("unity_" + $Method + $Tag + ".log")
$p = Start-Process -FilePath $unity -WindowStyle Hidden -PassThru -ArgumentList @(
    "-quit", "-batchmode", "-projectPath", "`"$Project`"", "-buildTarget", "StandaloneWindows64",
    "-executeMethod", "PSXRacing.EditorTools.BeachShots.$Method",
    "-logFile", "`"$log`"", "-accept-apiupdate")
$p.Id | Out-File -Encoding ascii (Join-Path $Scratch "job.pid")
Write-Host "started $Method pid $($p.Id), log $log"
