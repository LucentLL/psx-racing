# TRACK RECORDS, the rules without Unity: compiles LifeSimSelfTest.TrackRecords.cs with a small host against the
# assembly tools\typecheck.ps1 has just written, and runs its engine-free half (about ten seconds).
#   tools\typecheck.ps1 -Project <a project with a Library> -Source <this checkout> -OutDir <dir>
#   tools\records-check.ps1 -OutDir <the same dir>
param(
    [Parameter(Mandatory = $true)][string]$OutDir,
    [string]$What = "",   # "footage" = the rules of LifeSimSelfTest.Footage.cs instead
    [string]$Editor = "C:\Program Files\Unity\Hub\Editor\6000.5.5f1\Editor"
)
$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot
$dotnet = Join-Path $Editor "Data\NetCoreRuntime\dotnet.exe"
$csc = Get-ChildItem (Join-Path $Editor "Data\DotNetSdk\sdk") -Recurse -Filter csc.dll | Where-Object { $_.FullName -like "*Roslyn\bincore*" } | Select-Object -First 1
$fw = Get-ChildItem (Join-Path $Editor "Data\NetCoreRuntime\shared\Microsoft.NETCore.App") -Directory | Select-Object -Last 1
$game = Join-Path $OutDir "Assembly-CSharp.dll"
if (-not (Test-Path $game)) { Write-Host "run typecheck.ps1 -OutDir $OutDir first"; exit 2 }
# the engine and package assemblies the game's own compile named (the framework ones come from the runtime)
$refs = Get-Content (Join-Path $OutDir "runtime.rsp") | Where-Object { $_ -match '^/r:"(.+)"$' } | ForEach-Object { $_.Substring(4).TrimEnd('"') } |
        Where-Object { $_ -notmatch 'NetStandard' }
$dirs = @($OutDir) + ($refs | ForEach-Object { Split-Path -Parent $_ } | Select-Object -Unique)
$exe = Join-Path $OutDir "records-check.dll"
$rsp = Join-Path $OutDir "records-check.rsp"
$l = @('/nologo', '/noconfig', '/nostdlib+', '/langversion:9.0', '/target:exe', '/nowarn:CS1701,CS1702,CS0169,CS0649,CS0414,CS8632', "/out:`"$exe`"", "/r:`"$game`"")
$l += Get-ChildItem $fw.FullName -Filter *.dll | Where-Object { $_.Name -match '^(System|Microsoft|netstandard|mscorlib|WindowsBase)' -and $_.Name -notmatch 'Native' } | ForEach-Object { "/r:`"$($_.FullName)`"" }
$l += $refs | ForEach-Object { "/r:`"$_`"" }
$l += "`"$(Join-Path $PSScriptRoot 'records-check.cs')`""
$l += "`"$(Join-Path $root 'Assets\PSXRacing\Editor\LifeSimSelfTest.TrackRecords.cs')`""
$l += "`"$(Join-Path $root 'Assets\PSXRacing\Editor\LifeSimSelfTest.Footage.cs')`""
Set-Content $rsp $l -Encoding UTF8
& $dotnet $csc.FullName "@$rsp"
if ($LASTEXITCODE -ne 0) { Write-Host "RECORDS CHECK does not compile"; exit 1 }
Set-Content (Join-Path $OutDir "records-check.runtimeconfig.json") ('{"runtimeOptions":{"framework":{"name":"Microsoft.NETCore.App","version":"' + $fw.Name + '"}}}') -Encoding ASCII
$json = (Get-ChildItem (Join-Path $root "Assets") -Recurse -Filter "rg2_cars.json" | Select-Object -First 1).FullName
& $dotnet $exe $json ($dirs -join ';') $What
exit $LASTEXITCODE
