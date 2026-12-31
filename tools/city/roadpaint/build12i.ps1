param([string]$Out = "cs1")
# LANES 12-24 second round: he plays, so everything of mine shares ONE core (the last) at Idle priority. The whole-city count stands behind the other jobs on that core (thread priority lowest).
$G = 'D:\Claude Code\scratch_1224\lanes'; $W = 'D:\Claude Code\wt\lanes1224'; $P = "$G\proj"; $Ed = 'C:\Program Files\Unity\Hub\Editor\6000.5.5f1\Editor\Data'
$me = [Diagnostics.Process]::GetCurrentProcess(); $me.PriorityClass = 'Idle'; $me.ProcessorAffinity = [IntPtr]0xFFF0; $env:DOTNET_PROCESSOR_COUNT = '3'
& "$W\tools\citysim\build.ps1" -Source $W -Project $P -Out "$G\$Out" -Priority Idle 2>&1 | Select-Object -Last 14; Get-Date -f HH:mm:ss



