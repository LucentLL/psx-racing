# CITYSIM build: the game's C#, its editor tools, the stand-in engine and the runner, compiled with the compiler inside the Unity
# install, without Unity. Called by tools\citysim.ps1; nothing is compiled again when no source changed.
param(
    [string]$Source = (Split-Path -Parent (Split-Path -Parent $PSScriptRoot)),
    [string]$Project = "C:\Users\mcgee\PSXPerf",     # a Unity sandbox: its csproj files name the references
    [string]$Out = "",
    [string]$Editor = "C:\Program Files\Unity\Hub\Editor\6000.5.5f1\Editor",
    [string]$Priority = "BelowNormal",               # Idle while the owner plays
    [switch]$Force
)
$ErrorActionPreference = "Stop"
# (the machine is shared: the compiler runs below normal priority - a child takes it from this shell - and on 6 cores at most)
$me = [Diagnostics.Process]::GetCurrentProcess(); $myPri = $me.PriorityClass; $myCount = $env:DOTNET_PROCESSOR_COUNT
try {
$me.PriorityClass = $Priority; if (-not $myCount) { $env:DOTNET_PROCESSOR_COUNT = "6" }
$D = Join-Path $Editor "Data"
$dotnet = Join-Path $D "DotNetSdk\dotnet.exe"
$csc = (Get-ChildItem (Join-Path $D "DotNetSdk\sdk") -Recurse -Filter csc.dll | Where-Object { $_.FullName -like "*Roslyn\bincore*" } | Select-Object -First 1).FullName
$fw = Join-Path $D "MonoBleedingEdge\lib\mono\unityjit-win32"
$here = $PSScriptRoot
New-Item -ItemType Directory -Force $Out | Out-Null
$obj = Join-Path $Out "obj"; New-Item -ItemType Directory -Force $obj | Out-Null

function Get-Key([string[]]$files, [string]$extra) {
    $sb = New-Object System.Text.StringBuilder; [void]$sb.Append($extra)
    foreach ($f in $files) { $i = New-Object IO.FileInfo $f; [void]$sb.Append($f).Append('|').Append($i.Length).Append('|').Append($i.LastWriteTimeUtc.Ticks).Append("`n") }
    $sha = [Security.Cryptography.SHA1]::Create(); return [BitConverter]::ToString($sha.ComputeHash([Text.Encoding]::UTF8.GetBytes($sb.ToString()))).Replace('-', '')
}
function Test-Fresh($target, $key) { return (-not $Force) -and (Test-Path $target) -and (Test-Path "$target.key") -and ((Get-Content "$target.key" -Raw).Trim() -eq $key) }
function Invoke-Csc($rsp, $what) {
    $o = & $dotnet exec $csc "@$rsp" 2>&1 | ForEach-Object { "$_" }
    if ($LASTEXITCODE -ne 0) { $o | Where-Object { $_ -match 'error' } | Select-Object -First 40 | ForEach-Object { Write-Host $_ }; throw "citysim: $what did not compile" }
}
function Get-Csproj($name) {
    $xml = [xml](Get-Content (Join-Path $Project $name)); $refs = New-Object System.Collections.Generic.List[string]
    foreach ($n in $xml.SelectNodes("//*[local-name()='HintPath']")) { $p = $n.InnerText; if (-not [IO.Path]::IsPathRooted($p)) { $p = Join-Path $Project $p }; if (Test-Path $p) { $refs.Add((Resolve-Path $p).Path) } }
    return @{ refs = $refs; def = ($xml.SelectNodes("//*[local-name()='DefineConstants']") | Select-Object -First 1).InnerText }
}
$swAll = [Diagnostics.Stopwatch]::StartNew()

# 1. the stand-in engine and the relinker
$unityDir = Join-Path $D "Managed\UnityEngine"
$bcl = @('mscorlib.dll', 'System.dll', 'System.Core.dll', 'Facades\netstandard.dll') | ForEach-Object { Join-Path $fw $_ }
$engSrc = @(Get-ChildItem (Join-Path $here "engine") -Filter *.cs | ForEach-Object { $_.FullName })
$engDll = Join-Path $Out "CitySim.Engine.dll"; $k = Get-Key $engSrc "e3"
if (-not (Test-Fresh $engDll $k)) {
    $r = @('/nologo', '/nostdlib+', '/noconfig', '/langversion:9.0', '/target:library', '/optimize+', '/debug-', '/unsafe+', '/nowarn:0436,0660,0661,0067,0649,0169,0414', "/out:`"$engDll`"")
    $r += $bcl | ForEach-Object { "/r:`"$_`"" }
    $r += Get-ChildItem $unityDir -Filter *.dll | Where-Object { $_.Name -like 'UnityEngine.*Module.dll' -or $_.Name -eq 'UnityEditor.CoreModule.dll' } | ForEach-Object { "/r:`"$($_.FullName)`"" }
    $r += $engSrc | ForEach-Object { "`"$_`"" }
    $r | Set-Content "$obj\engine.rsp" -Encoding utf8; Invoke-Csc "$obj\engine.rsp" "the stand-in engine"; $k | Set-Content "$engDll.key"
}
$relDll = Join-Path $obj "relink.dll"; $relSrc = Join-Path $here "relink\Relink.cs"; $k = Get-Key @($relSrc) "r1"
if (-not (Test-Fresh $relDll $k)) {
    $refp = Get-ChildItem (Join-Path $D "DotNetSdk\packs\Microsoft.NETCore.App.Ref") -Directory | Select-Object -First 1
    $r = @('/nologo', '/noconfig', '/langversion:latest', '/target:exe', '/optimize+', "/out:`"$relDll`"") + (Get-ChildItem "$($refp.FullName)\ref\net8.0" -Filter *.dll | ForEach-Object { "/r:`"$($_.FullName)`"" }) + "/r:`"$D\Managed\Unity.Cecil.dll`"" + "`"$relSrc`""
    $r | Set-Content "$obj\relink.rsp" -Encoding utf8; Invoke-Csc "$obj\relink.rsp" "the relinker"
    Copy-Item "$D\Managed\Unity.Cecil.dll" $obj -Force
    '{ "runtimeOptions": { "tfm": "net8.0", "framework": { "name": "Microsoft.NETCore.App", "version": "8.0.0" } } }' | Set-Content "$obj\relink.runtimeconfig.json" -Encoding ascii
    $k | Set-Content "$relDll.key"
}

# 2. the game (both assemblies), as Unity compiles them (optimised, as the batch editor's Release code mode)
$rtSrc = New-Object System.Collections.Generic.List[string]; $edSrc = New-Object System.Collections.Generic.List[string]
foreach ($f in [IO.Directory]::EnumerateFiles((Join-Path $Source "Assets"), "*.cs", [IO.SearchOption]::AllDirectories)) { if ($f -match '\\Editor\\') { $edSrc.Add($f) } else { $rtSrc.Add($f) } }
# Unity's order (ordinal, '/' between folders), whatever order the disk lists them in: the static fields of a class spread over many files start in the order
# the files are compiled. On C: CityMeshes.cs came before CityMeshes.HouseWalls.cs and every brick house lost its colour, in the simulator only (BLDGCLT 12-23).
$byName = [Comparison[string]]{ param($x, $y) [string]::CompareOrdinal($x.Replace('\', '/'), $y.Replace('\', '/')) }; $rtSrc.Sort($byName); $edSrc.Sort($byName)
$common = @('/nologo', '/nostdlib+', '/noconfig', '/langversion:9.0', '/nowarn:0169,0649,0414,0618,CS8632', '/target:library', '/optimize+', '/debug-', '/unsafe+')
$rt = Get-Csproj "Assembly-CSharp.csproj"; $rtDll = Join-Path $obj "Assembly-CSharp.dll"; $kr = Get-Key $rtSrc.ToArray() "g1"
$gameNew = $false
if (-not (Test-Fresh $rtDll $kr)) {
    $r = $common + "/out:`"$rtDll`"" + "/define:$($rt.def)" + ($rt.refs | ForEach-Object { "/r:`"$_`"" }) + ($rtSrc | ForEach-Object { "`"$_`"" })
    $r | Set-Content "$obj\runtime.rsp" -Encoding utf8; Invoke-Csc "$obj\runtime.rsp" "the game"; $kr | Set-Content "$rtDll.key"; $gameNew = $true
}
$ed = Get-Csproj "Assembly-CSharp-Editor.csproj"; $edDll = Join-Path $obj "Assembly-CSharp-Editor.dll"; $ke = Get-Key $edSrc.ToArray() "g1$kr"
if (-not (Test-Fresh $edDll $ke)) {
    $r = $common + "/out:`"$edDll`"" + "/define:$($ed.def)" + ($ed.refs | ForEach-Object { "/r:`"$_`"" }) + "/r:`"$rtDll`"" + ($edSrc | ForEach-Object { "`"$_`"" })
    $r | Set-Content "$obj\editor.rsp" -Encoding utf8; Invoke-Csc "$obj\editor.rsp" "the editor tools"; $ke | Set-Content "$edDll.key"; $gameNew = $true
}

# 3. relinked onto the stand-in, and the runner
$kl = Get-Key @($engDll, $relDll, $rtDll, $edDll) "l1"; $gl = Join-Path $Out "Assembly-CSharp.dll"
if (-not (Test-Fresh $gl $kl)) {
    & $dotnet exec $relDll $engDll $Out $rtDll $edDll -search $unityDir -search $fw -search "$fw\Facades" -search "$Project\Library\ScriptAssemblies" -stub "PSXRacing.EditorTools.PSXRacingBuilder::EnsureCityTextures" -report "$Out\missing.txt" | ForEach-Object { Write-Host $_ }
    if ($LASTEXITCODE -ne 0) { throw "citysim: the relink failed" }; $kl | Set-Content "$gl.key"
}
$runSrc = @(Get-ChildItem (Join-Path $here "run") -Filter *.cs | ForEach-Object { $_.FullName }); $exe = Join-Path $Out "citysim.exe"; $kx = Get-Key ($runSrc + $gl + $engDll) "x1"
if (-not (Test-Fresh $exe $kx)) {
    $r = @('/nologo', '/nostdlib+', '/noconfig', '/langversion:9.0', '/target:exe', '/platform:x64', '/optimize+', '/debug-', '/unsafe+', '/nowarn:0436,0618', "/out:`"$exe`"")
    $r += $bcl | ForEach-Object { "/r:`"$_`"" }; $r += "/r:`"$engDll`"", "/r:`"$gl`"", "/r:`"$(Join-Path $Out 'Assembly-CSharp-Editor.dll')`"", "/r:unity=`"$unityDir\UnityEngine.CoreModule.dll`""
    $r += $runSrc | ForEach-Object { "`"$_`"" }
    $r | Set-Content "$obj\run.rsp" -Encoding utf8; Invoke-Csc "$obj\run.rsp" "the runner"; $kx | Set-Content "$exe.key"
    '{ "runtimeOptions": { "tfm": "net8.0", "framework": { "name": "Microsoft.NETCore.App", "version": "8.0.0" }, "configProperties": { "System.GC.Server": false, "System.GC.Concurrent": false, "System.Runtime.TieredPGO": false } } }' | Set-Content (Join-Path $Out "citysim.runtimeconfig.json") -Encoding ascii
}
Write-Host ("  build ready in {0:0.0} s{1}" -f $swAll.Elapsed.TotalSeconds, $(if ($gameNew) { " (the game was compiled again)" } else { "" }))
}
finally { $me.PriorityClass = $myPri; $env:DOTNET_PROCESSOR_COUNT = $myCount }
