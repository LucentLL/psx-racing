param([string]$Tag = "a", [string]$Method = "CityPatchPics.Run", [string]$Extra = "", [string]$Bin = "cs1", [string]$Verb = "run", [string]$VerbArgs = "", [int]$LimitS = 3000, [string]$Prio = "Idle", [string]$Ov = "", [string]$Roots = "")
# LANES 12-24: the generator without Unity on the base of the bake PC142. -Extra "A=1;B=2" (~ stands for ; inside a value)
# LANES 12-24 second round: he plays, so everything of mine shares ONE core (the last) at Idle priority. The whole-city count stands behind the other jobs on that core (thread priority lowest).
$G = 'D:\Claude Code\scratch_1224\lanes'; $W = 'D:\Claude Code\wt\lanes1224'; $P = "$G\proj"; $Ed = 'C:\Program Files\Unity\Hub\Editor\6000.5.5f1\Editor\Data'
. 'D:\Claude Code\scratch_1224\lanes\prio.ps1'; $me = [Diagnostics.Process]::GetCurrentProcess(); Set-LanesPrio $me; $env:DOTNET_PROCESSOR_COUNT = '1'
$b = "$G\$Bin"; $out = "D:\Claude Code\scratch_1224\lanes145_old\sim\$Tag"; New-Item -ItemType Directory -Force $out, "$G\cscache" | Out-Null
$sw = [Diagnostics.Stopwatch]::StartNew(); $si = New-Object Diagnostics.ProcessStartInfo; $si.FileName = "$Ed\DotNetSdk\dotnet.exe"
$si.Arguments = "exec `"$b\citysim.exe`" $Verb " + $(if ($Verb -eq 'run') { "-method PSXRacing.EditorTools.$Method " } else { "$VerbArgs " }) + "-log `"$out\u.log`""; $si.UseShellExecute = $false; $si.CreateNoWindow = $true; $si.RedirectStandardOutput = $true; $si.RedirectStandardError = $true; $si.WorkingDirectory = $out
$rr = "$G\kit144;$W;D:\Claude Code\scratch_1224\ground\data144b"; if ($Ov) { $rr = "$G\$Ov;$rr" }; if ($Roots) { $rr = $Roots }; if ($Verb -eq 'run') { Assert-CityPlan $rr }; "roots $rr" | Out-File "$out\roots.txt"   # ($roots and $Roots are ONE variable in PowerShell: until 12:30 on 12-25 every -Roots was ignored)
$e = @{ PSX_TILECACHE = "0"; PSX_CITY_FADE = "0"; PSX_CITY_CACHE = "0"; DOTNET_PROCESSOR_COUNT = "1"; DOTNET_gcServer = "0"; DOTNET_TieredPGO = "0"; CITYSIM_LIBS = "$Ed\Managed\UnityEngine;$P\Library\ScriptAssemblies"; CITYSIM_ROOTS = $rr; CITYSIM_CACHE = "$G\cscache"; P7P_DIR = $out; P7P_STATES = "on"; P7P_EYES = "driver"; PSX_FC_DIR = $out; PSX_FC_TAG = $Tag }
foreach ($kv in $Extra.Split(';')) { if ($kv) { $a = $kv.Split('=', 2); $e[$a[0]] = $a[1].Replace('~', ';') } }
foreach ($n in $e.Keys) { $si.EnvironmentVariables[$n] = $e[$n] }
$p = [Diagnostics.Process]::Start($si); Set-LanesPrio $p; $o = $p.StandardOutput.ReadToEndAsync(); $r = $p.StandardError.ReadToEndAsync()
while (-not $p.WaitForExit(15000)) { Set-LanesPrio $p; if ($sw.Elapsed.TotalSeconds -gt $LimitS) { $p.Kill(); "over the time limit, stopped" } }; $p.WaitForExit()
$x = $o.Result.TrimEnd(); $y = $r.Result.TrimEnd(); $x.Substring([Math]::Max(0, $x.Length - 1500)); if ($p.ExitCode -ne 0) { "exit $($p.ExitCode)"; $y.Substring(0, [Math]::Min(1800, $y.Length)) }; "{0}: {1:0} s" -f $Tag, $sw.Elapsed.TotalSeconds
