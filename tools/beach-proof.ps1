# THE BEACH PROOF STRETCH (beach-proof, 2026-12-04): one Unity job in a sandbox, started DETACHED (hidden, batch
# mode, edit mode only - never play mode), its process id written to <scratch>\job.pid so the caller waits on it in
# its own bounded steps. Code (Scripts, Editor, Shaders) is mirrored first; the Coast & Dunes kit is staged if
# missing. PSXRacingBuilder.BeachProofRun builds Emerald Isle (both sets) and, unless BP_SHOOT=0, shoots and
# measures it (BP_OUT).
#
#   powershell -ExecutionPolicy Bypass -File tools\beach-proof.ps1 -Project C:\Users\mcgee\PSXLab -Scratch <dir> [-Tag x]
# The caller holds the sandbox's AGENT_LOCK.txt for the job.
param([Parameter(Mandatory = $true)][string]$Project, [Parameter(Mandatory = $true)][string]$Scratch, [string]$Tag = "")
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
# the PC player's look in the editor (TextureHD takes PSX_HD off every material in the editor unless asked)
if (-not $env:PSX_HD) { $env:PSX_HD = "1" }
$log = Join-Path $Scratch ("unity_bp" + $Tag + ".log")
$p = Start-Process -FilePath $unity -WindowStyle Hidden -PassThru -ArgumentList @(
    "-quit", "-batchmode", "-projectPath", "`"$Project`"", "-buildTarget", "StandaloneWindows64",
    "-executeMethod", "PSXRacing.EditorTools.PSXRacingBuilder.BeachProofRun",
    "-logFile", "`"$log`"", "-accept-apiupdate")
$p.Id | Out-File -Encoding ascii (Join-Path $Scratch "job.pid")
Write-Host "started BeachProofRun pid $($p.Id), log $log"
