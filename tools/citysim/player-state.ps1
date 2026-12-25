# THE CITY AS A PLAYER SEES IT, without Unity (REVIEW 12-25). Every merge that touches Scripts/City has to pass this.
#
# A player has no CityPlan folder: the surveyed patches' plan is null there, and code that asks "is this junction patched?" (yes, from a
# shipped list) and then reads the plan throws. The editor always has the plan, so no editor test shows it: PC142 was four hours from
# shipping a Charlotte that did not load (CityMeshes.YcRoom).
#
#   powershell -NoProfile -ExecutionPolicy Bypass -File tools\citysim\player-state.ps1 -Data <SP>\pc143\bakedata [-Tiles 250]
#
# -Data: a folder with the bake's data: CityPlan\charlotte_*.bytes, and Assets\... for files that are not in git.
# 1. every step of CityWorld.Prepare, as the loading screen walks it, with no plan: to the end, no exception
# 2. -Tiles tiles built live in that state: no exception
# 3. every road's heights, and all mouths, signals, stop lines, crosswalks, kerbs, traffic stops and ways through junctions, in that state
#    and in the bake's: the same, line for line
# 4. the player build's own step: CityHeightsBake.Run writes the file of road heights, and the whole of CityWorld.Prepare again from that file
# About 3 min with -Tiles 0, 12 with 250. One process each, below normal, processors 0 to 11. Exit 0: passed.
param([string]$Source = "", [string]$Project = 'D:\Claude Code\sandboxes\carsbox', [Parameter(Mandatory)][string]$Data,
      [string]$Out = 'D:\Claude Code\scratch_1224\playerstate', [int]$Tiles = 250, [switch]$NoBuild, [string]$Editor = 'C:\Program Files\Unity\Hub\Editor\6000.5.5f1\Editor')
$ErrorActionPreference = "Stop"; if (-not $Source) { $Source = Split-Path (Split-Path $PSScriptRoot) }
$me = [Diagnostics.Process]::GetCurrentProcess(); $me.PriorityClass = 'Idle'; try { $me.ProcessorAffinity = [IntPtr]0xFFF } catch { }
$bin = "$Out\bin"; $res = "$Out\result"; Remove-Item $res -Recurse -Force -ErrorAction SilentlyContinue
foreach ($d in $bin, $res, "$Out\cache", "$Out\player\Assets", "$Out\bake\Assets", "$Out\bake\CityPlan") { New-Item -ItemType Directory -Force $d | Out-Null }
if (Test-Path "$Out\player\CityPlan") { Write-Host "FAIL $Out\player holds a CityPlan: a player has none"; exit 2 }
if (-not (Test-Path "$Data\CityPlan\charlotte_patchplan.bytes")) { Write-Host "FAIL no patch plan in $Data\CityPlan"; exit 2 }
Copy-Item "$Data\CityPlan\*" "$Out\bake\CityPlan" -Force
if (-not $NoBuild) { & "$PSScriptRoot\build.ps1" -Source $Source -Project $Project -Out $bin -Editor $Editor }
if (-not (Test-Path "$bin\citysim.exe")) { Write-Host "FAIL the city code did not compile"; exit 2 }

$jobs = @(
    @{ n = 'steps'; player = $true; m = 'CityHeightsProof.RunSteps'; e = @{ PSX_HEIGHTSPROOF_OUT = "$res\p" } },
    @{ n = 'heights_player'; player = $true; m = 'CityRefSpots.HeightsDump'; e = @{ PSX_HD_OUT = "$res\heights_player.tsv" } },
    @{ n = 'heights_bake'; player = $false; m = 'CityRefSpots.HeightsDump'; e = @{ PSX_HD_OUT = "$res\heights_bake.tsv" } },
    @{ n = 'view_player'; player = $true; m = 'CityRefSpots.RunRoadsAll'; e = @{ PSX_RA_DIR = $res; PSX_RA_TAG = 'player'; PSX_RA_PHASES = 'playerview' } },
    @{ n = 'view_bake'; player = $false; m = 'CityRefSpots.RunRoadsAll'; e = @{ PSX_RA_DIR = $res; PSX_RA_TAG = 'bake'; PSX_RA_PHASES = 'playerview' } })
if ($Tiles -gt 0) { $jobs += @{ n = 'tiles'; player = $true; m = 'CityHeightsProof.RunTiles'; e = @{ PSX_HEIGHTSPROOF_OUT = "$res\p"; PSX_HEIGHTSPROOF_N = "$Tiles" } } }
$jobs += @{ n = 'heights_file'; root = "$res\hf"; m = 'CityHeightsBake.Run'; e = @{} }
New-Item -ItemType Directory -Force "$res\hf\Assets", "$res\hf\CityPlan" | Out-Null; Copy-Item "$Out\bake\CityPlan\*" "$res\hf\CityPlan"
function Start-One($j) {
    $root = $(if ($j.root) { $j.root } elseif ($j.player) { "$Out\player" } else { "$Out\bake" })
    $si = New-Object Diagnostics.ProcessStartInfo; $si.FileName = "$Editor\Data\DotNetSdk\dotnet.exe"; $si.Arguments = "exec `"$bin\citysim.exe`" run -method PSXRacing.EditorTools.$($j.m) -log `"$res\$($j.n).log`""
    $si.UseShellExecute = $false; $si.CreateNoWindow = $true; $si.WorkingDirectory = $res; $si.RedirectStandardError = $true; $si.RedirectStandardOutput = $true
    foreach ($k in @($si.EnvironmentVariables.Keys)) { if ($k -like 'PSX_*') { $si.EnvironmentVariables.Remove($k) } }   # (a switch left in this shell would test another city)
    $e = @{ PSX_TILECACHE = '0'; PSX_CITY_CACHE = '0'; DOTNET_PROCESSOR_COUNT = '2'; DOTNET_gcServer = '0'; CITYSIM_CACHE = "$Out\cache"; CITYSIM_LIBS = "$Editor\Data\Managed\UnityEngine;$Project\Library\ScriptAssemblies"
            CITYSIM_ROOTS = "$root;$Data;$Source;$Project" } + $j.e
    if ($j.player) { $e.PSX_CITY_PLAYERVIEW = '1' }
    foreach ($k in $e.Keys) { $si.EnvironmentVariables[$k] = $e[$k] }
    $p = [Diagnostics.Process]::Start($si); try { $p.PriorityClass = 'Idle'; $p.ProcessorAffinity = [IntPtr]0xFFF } catch { }
    return @{ n = $j.n; p = $p; o = $p.StandardOutput.ReadToEndAsync(); r = $p.StandardError.ReadToEndAsync() }
}
$script:bad = 0
function End-One($q) {
    $q.p.WaitForExit(); $err = $q.r.Result.Trim(); $log = @(Select-String -LiteralPath "$res\$($q.n).log" -Pattern '^\S*\s*\w*Exception:|\] FAILED' -ErrorAction SilentlyContinue | Select-Object -First 3 | ForEach-Object { $_.Line })
    if ($q.p.ExitCode -ne 0 -or $log.Count) { $script:bad++; Write-Host "FAIL $($q.n): exit $($q.p.ExitCode)"; (@($err -split "`r?`n" | Select-Object -First 6) + $log) | ForEach-Object { Write-Host "     $_" } } else { Write-Host "ok   $($q.n)" }
}
$run = @($jobs | ForEach-Object { Start-One $_ }); foreach ($q in $run) { End-One $q }
$t = "$(Get-Content "$res\hf\PSXRacing_heights.txt" -TotalCount 1 -ErrorAction SilentlyContinue)"
if ($t -match '^OK heights file made: (.*? MB)') { Write-Host "ok   heights file written: $($Matches[1])"
    End-One (Start-One @{ n = 'steps_from_file'; root = "$res\hf"; m = 'CityHeightsProof.RunSteps'; e = @{ PSX_HEIGHTSPROOF_OUT = "$res\q"; PSX_ROADHEIGHTS = '1' } })
    $t = "$(Get-Content "$res\q_steps.txt" -TotalCount 1 -ErrorAction SilentlyContinue)"; if ($t -match 'heights from the file') { Write-Host "ok   heights file read: $t" } else { $script:bad++; Write-Host "FAIL the heights file is not read: $t" } } else { $script:bad++; Write-Host "FAIL heights file: $t" }
foreach ($pair in @('heights_bake.tsv', 'heights_player.tsv', 'road heights'), @('pv_bake.txt', 'pv_player.txt', 'signals, stop lines, mouths, kerbs, traffic')) {
    if (-not (Test-Path "$res\$($pair[0])") -or -not (Test-Path "$res\$($pair[1])")) { $bad++; Write-Host "FAIL $($pair[2]): a list is missing"; continue }
    $a = [IO.File]::ReadAllLines("$res\$($pair[0])"); $b = [IO.File]::ReadAllLines("$res\$($pair[1])"); $d = 0; $first = ''
    for ($i = 0; $i -lt [Math]::Max($a.Length, $b.Length); $i++) { if ($i -ge $a.Length -or $i -ge $b.Length -or $a[$i] -cne $b[$i]) { if (-not $d) { $first = "line $($i + 1): bake '$($a[$i])' player '$($b[$i])'" }; $d++ } }
    if ($d -or $a.Length -lt 1000) { $bad++; Write-Host "FAIL $($pair[2]): $d of $($a.Length) lines differ; $first" } else { Write-Host "ok   $($pair[2]): $($a.Length) lines, bake = player" }
}
Write-Host $(if ($bad) { "PLAYER STATE FAILED ($bad); logs in $res" } else { "PLAYER STATE OK" }); exit $(if ($bad) { 1 } else { 0 })
