# CITYSIM (2026-12-21): the city generator, its identity dump, fault census and line gate WITHOUT Unity, on all cores.
#
#   tools\citysim.ps1 -Identity                                  300 tiles over the city, CityTileIdentity's own dump
#   tools\citysim.ps1 -Identity -Tiles tiles.txt                 only these ("tx tz" a line)
#   tools\citysim.ps1 -Census  -Tiles "x0,z0,x1,z1"              the fault census (CityRefSpots.RunFaultCensus) in a box (metres);
#                       -Only ids.txt: these places; neither: the whole city. One table, fc_<Tag>.tsv, whatever the number of workers
#   tools\citysim.ps1 -LineGate -Tiles "x0,z0,x1,z1"             the line gate (CityAudit.RunLineGate) in a box, or -Tiles tiles.txt
#   tools\citysim.ps1 -Method PSXRacing.EditorTools.X.Run        any other static editor job that reads meshes, not pictures (one process)
#   -Set PSX_CITY_X=1,PSX_CITY_Y=0     switches for this run       -Compare other.txt   compare the identity dump with another one
#   -Source <checkout>   the code and data to run (default: this checkout)
#   -Project <sandbox>   a Unity project whose Library, materials and textures are read, never written (default C:\Users\mcgee\PSXPerf)
#   -Workers n           processes, below normal priority (default 6: the machine is shared; each is one core and about 1 GB)
#   -Out <folder>        default <temp>\citysim\<branch>
#
# How close to Unity: the game's own C# and Unity's own Mono and maths run here, so generated meshes come out bit for bit the
# editor's (Docs in tools\citysim\README.txt). Pack props (houses as prefabs, towers) are not loaded; physics and pictures are not there.
param(
    [string[]]$Set = @(), [string]$Tiles = "", [switch]$Census, [switch]$LineGate, [switch]$Identity, [string]$Method = "",
    [string]$Compare = "", [int]$N = 300, [ValidateSet("bits", "truth")][string]$Style = "bits", [string]$Tag = "RUN", [string]$Only = "",
    [string]$Source = (Split-Path -Parent $PSScriptRoot), [string]$Project = "C:\Users\mcgee\PSXPerf",
    [int]$Workers = 0, [string]$Out = "", [string]$Bin = "", [ValidateSet("mono", "core")][string]$Runtime = "mono",
    [string]$Editor = "C:\Program Files\Unity\Hub\Editor\6000.5.5f1\Editor", [switch]$Build, [switch]$KeepParts
)
$ErrorActionPreference = "Stop"; $clock = [Diagnostics.Stopwatch]::StartNew()
$Source = (Resolve-Path $Source).Path; $D = Join-Path $Editor "Data"
if (-not $Out) { $name = ($Source -replace '[:\\/ ]+', '_').Trim('_'); $Out = Join-Path $env:TEMP "citysim\$name" }
New-Item -ItemType Directory -Force $Out | Out-Null; $Out = (Resolve-Path $Out).Path
if (-not $Bin) { $Bin = Join-Path $Out "bin" }
& (Join-Path $PSScriptRoot "citysim\build.ps1") -Source $Source -Project $Project -Out $Bin -Editor $Editor
if ($Build) { return }

$fw = Join-Path $D "MonoBleedingEdge\lib\mono\unityjit-win32"
$old = @{}; function Set-Env($k, $v) { if (-not $old.ContainsKey($k)) { $old[$k] = [Environment]::GetEnvironmentVariable($k) }; [Environment]::SetEnvironmentVariable($k, $v) }
if ($Workers -le 0) { $Workers = [Math]::Max(1, [Math]::Min(6, [Environment]::ProcessorCount - 2)) }

# n processes of the runner, each with its own arguments; true when all came back 0
function Invoke-Workers([object[]]$jobs) {
    $ps = @(); $i = 0
    foreach ($j in $jobs) {
        $si = New-Object Diagnostics.ProcessStartInfo
        if ($Runtime -eq "mono") { $si.FileName = "$D\MonoBleedingEdge\bin\mono.exe"; $pre = "" } else { $si.FileName = "$D\DotNetSdk\dotnet.exe"; $pre = "exec " }
        $si.Arguments = $pre + "`"$Bin\citysim.exe`" " + $j.args; $si.UseShellExecute = $false; $si.CreateNoWindow = $true; $si.RedirectStandardOutput = $true; $si.RedirectStandardError = $true; $si.WorkingDirectory = $Out
        foreach ($k in $j.env.Keys) { $si.EnvironmentVariables[$k] = $j.env[$k] }
        $p = [Diagnostics.Process]::Start($si); try { $p.PriorityClass = "BelowNormal" } catch { }
        $ps += [pscustomobject]@{ p = $p; o = $p.StandardOutput.ReadToEndAsync(); e = $p.StandardError.ReadToEndAsync(); i = $i }; $i++
    }
    $ok = $true
    foreach ($q in $ps) {
        $q.p.WaitForExit(); $txt = $q.o.Result.TrimEnd(); $er = $q.e.Result.TrimEnd()
        if ($q.i -eq 0 -or $q.p.ExitCode -ne 0) { Write-Host $txt }; if ($er -and ($q.i -eq 0 -or $q.p.ExitCode -ne 0)) { Write-Host ($er.Substring(0, [Math]::Min(3000, $er.Length))) }
        if ($q.p.ExitCode -ne 0) { Write-Host "  worker $($q.i) exit $($q.p.ExitCode)"; $ok = $false }
    }
    return $ok
}

$good = $true
try {
    foreach ($s in ($Set | ForEach-Object { $_ -split '[,;]' } | Where-Object { $_ })) { $k, $v = $s -split '=', 2; Set-Env $k $v }
    Set-Env "PSX_TILECACHE" "0"
    if ($Runtime -eq "mono") { Set-Env "MONO_PATH" "$fw;$fw\Facades;$D\BCLExtensions\runtime\netstandard2.1" }
    Set-Env "CITYSIM_LIBS" "$D\Managed\UnityEngine;$Project\Library\ScriptAssemblies"
    Set-Env "CITYSIM_ROOTS" "$Source;$Project"; Set-Env "CITYSIM_CACHE" (Join-Path $Out "cache")
    $box = if ($Tiles -and -not (Test-Path $Tiles)) { $Tiles } else { "" }; $tileFile = if ($Tiles -and -not $box) { (Resolve-Path $Tiles).Path } else { "" }

    if ($Identity) {
        $jobs = 0..($Workers - 1) | ForEach-Object { @{ args = "identity -out `"$Out\ti_$_.part`" -n $N -style $Style -part $_/$Workers -log `"$Out\ti_$_.log`"" + $(if ($tileFile) { " -tiles `"$tileFile`"" }); env = @{} } }
        $good = (Invoke-Workers $jobs) -and $good; $blocks = @{}
        foreach ($k in 0..($Workers - 1)) { $f = "$Out\ti_$k.part"; if (-not (Test-Path $f)) { continue }; $cur = -1; foreach ($l in [IO.File]::ReadLines($f)) { if ($l.StartsWith('#')) { $cur = [int]$l.Substring(1); $blocks[$cur] = New-Object Text.StringBuilder } elseif ($cur -ge 0) { [void]$blocks[$cur].AppendLine($l) } }; if (-not $KeepParts) { Remove-Item $f } }
        $dump = Join-Path $Out "tile_identity_$Tag.txt"; $sw = New-Object IO.StreamWriter $dump; foreach ($k in ($blocks.Keys | Sort-Object)) { $sw.Write($blocks[$k].ToString()) }; $sw.WriteLine("DONE $($blocks.Count) tiles"); $sw.Close()
        Write-Host ("IDENTITY: {0} tiles -> {1} ({2:0} s)" -f $blocks.Count, $dump, $clock.Elapsed.TotalSeconds)
        if ($Compare) { & (Join-Path $PSScriptRoot "citysim\compare.ps1") -A $Compare -B $dump }
    }

    if ($Census) {
        # the places come from the map alone: listed once a map, then dealt out in the census's own order
        $inv = [Globalization.CultureInfo]::InvariantCulture; $mapFile = Get-Item (Join-Path $Source "Assets\PSXRacing\Resources\charlotte_city.bytes"); $listDir = Join-Path $Out ("cache\places_" + $mapFile.Length); $listFile = Join-Path $listDir "fc_places_all.tsv"
        if (-not (Test-Path $listFile)) { New-Item -ItemType Directory -Force $listDir | Out-Null; if (-not (Invoke-Workers @(@{ args = "run -method PSXRacing.EditorTools.CityRefSpots.RunFaultCensus -outroot `"$Out\files`" -log `"$listDir\log.txt`""; env = @{ PSX_FC_DIR = $listDir; PSX_FC_TAG = "LIST"; PSX_FC_LIST = "1"; PSX_FC_MAX = "0" } }))) { throw "citysim: the list of places failed" } }
        $places = [IO.File]::ReadAllLines($listFile) | Select-Object -Skip 1 | Where-Object { $_ } | ForEach-Object { $q = $_.Split("`t"); [pscustomobject]@{ id = $q[0]; x = [double]::Parse($q[3], $inv); z = [double]::Parse($q[4], $inv) } }
        if ($Only) { $ids = New-Object Collections.Generic.HashSet[string]; foreach ($l in [IO.File]::ReadLines((Resolve-Path $Only).Path)) { $k = ($l -split '[\t ,]')[0].Trim(); if ($k) { [void]$ids.Add($k) } }; $places = @($places | Where-Object { $ids.Contains($_.id) }) }
        if ($box) { $b = $box.Split(',') | ForEach-Object { [double]::Parse($_, $inv) }; $places = @($places | Where-Object { $_.x -ge $b[0] -and $_.x -le $b[2] -and $_.z -ge $b[1] -and $_.z -le $b[3] }) }
        $T = 256.0; $places = @($places | Sort-Object { [Math]::Floor($_.z / $T) }, { [Math]::Floor($_.x / $T) }, id); if ($places.Count -eq 0) { throw "citysim: no place of the census lies there" }
        $nw = [Math]::Max(1, [Math]::Min($Workers, [Math]::Ceiling($places.Count / 25))); $per = [Math]::Ceiling($places.Count / $nw); $jobs = @(); $parts = @()
        for ($k = 0; $k * $per -lt $places.Count; $k++) { $pd = Join-Path $Out "fc_${Tag}_part$k"; New-Item -ItemType Directory -Force $pd | Out-Null; $parts += $pd; $places[($k * $per)..([Math]::Min($places.Count, ($k + 1) * $per) - 1)] | ForEach-Object { $_.id } | Set-Content "$pd\ids.txt" -Encoding ascii; Remove-Item "$pd\fc_$Tag.tsv" -ErrorAction SilentlyContinue; $jobs += @{ args = "run -method PSXRacing.EditorTools.CityRefSpots.RunFaultCensus -outroot `"$Out\files`" -log `"$pd\log.txt`""; env = @{ PSX_FC_DIR = $pd; PSX_FC_TAG = $Tag; PSX_FC_ONLY = "$pd\ids.txt" } } }
        Write-Host "  census of $($places.Count) places on $($jobs.Count) workers"; $good = (Invoke-Workers $jobs) -and $good
        $table = Join-Path $Out "fc_$Tag.tsv"; $sw = New-Object IO.StreamWriter $table; $rows = 0; $first = $true
        foreach ($pd in $parts) { $f = "$pd\fc_$Tag.tsv"; if (-not (Test-Path $f)) { Write-Host "  MISSING: $f"; $good = $false; continue }; $h = $true; foreach ($l in [IO.File]::ReadLines($f)) { if ($h) { $h = $false; if ($first) { $sw.WriteLine($l); $first = $false }; continue }; if ($l) { $sw.WriteLine($l); $rows++ } } }; $sw.Close()
        if ($rows -ne $places.Count) { Write-Host "  THE TABLE IS NOT WHOLE: $rows rows for $($places.Count) places"; $good = $false }
        Write-Host ("CENSUS: {0} places -> {1} ({2:0} s)" -f $rows, $table, $clock.Elapsed.TotalSeconds)
    }

    if ($LineGate) {
        $e = @{ PSX_LG_TAG = $Tag }; if ($box) { $e.PSX_LG_BOX = $box }; if ($tileFile) { $e.PSX_LG_TILES = $tileFile }; $lg = Join-Path $Out "linegate_$Tag"; New-Item -ItemType Directory -Force $lg | Out-Null
        $good = (Invoke-Workers @(@{ args = "run -method PSXRacing.EditorTools.CityAudit.RunLineGate -workers $Workers -outroot `"$lg`" -log `"$lg\log.txt`""; env = $e })) -and $good
        if (Test-Path "$lg\city_linegate.txt") { Get-Content "$lg\city_linegate.txt" | Select-Object -First 18 | ForEach-Object { Write-Host $_ } } else { $good = $false }
        Write-Host ("LINE GATE -> {0} ({1:0} s)" -f $lg, $clock.Elapsed.TotalSeconds)
    }

    if ($Method) { $good = (Invoke-Workers @(@{ args = "run -method $Method -outroot `"$Out\files`" -log `"$Out\log_$Tag.txt`""; env = @{} })) -and $good }
}
finally { foreach ($k in $old.Keys) { [Environment]::SetEnvironmentVariable($k, $old[$k]) } }
Write-Host ("citysim: {0:0} s in all{1}" -f $clock.Elapsed.TotalSeconds, $(if ($good) { "" } else { " - SOMETHING FAILED, see above" }))
if (-not $good) { exit 1 }
