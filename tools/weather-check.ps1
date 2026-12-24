# THE FIVE WEATHER LAYERS (weatherlayers-1223): Editor/WeatherLayersCheck.cs, run on the typecheck's DLLs, without Unity.
#   tools\typecheck.ps1 -Project <a project with a Library> -Source <this checkout> -OutDir <dir>
#   tools\weather-check.ps1 -Dir <dir>
# Any other check of that shape (static bool Run(out string)) that calls nothing of the engine's own runs with -Type.
param([string]$Dir = (Join-Path $env:TEMP "psxtypecheck"), [string]$Type = "PSXRacing.EditorTools.WeatherLayersCheck",
      [string]$Editor = "C:\Program Files\Unity\Hub\Editor\6000.5.5f1\Editor")
$dotnet = Join-Path $Editor "Data\NetCoreRuntime\dotnet.exe"
$core = Get-ChildItem (Join-Path $Editor "Data\NetCoreRuntime\shared\Microsoft.NETCore.App") | Select-Object -Last 1
$csc = Get-ChildItem (Join-Path $Editor "Data\DotNetSdk\sdk") -Recurse -Filter csc.dll | Where-Object { $_.FullName -like "*Roslyn\bincore*" } | Select-Object -First 1
$Dir = (Resolve-Path $Dir).Path
$src = Join-Path $Dir "weatherhost.cs"; $exe = Join-Path $Dir "weatherhost.dll"
[IO.File]::WriteAllText($src, @'
using System; using System.IO; using System.Reflection; using System.Runtime.Loader;
static class Host {
  static int Main(string[] a) {
    string[] dirs = { a[0], Path.Combine(a[1], "UnityEngine"), a[1] };
    AssemblyLoadContext.Default.Resolving += (c, n) => { foreach (var d in dirs) { var p = Path.Combine(d, n.Name + ".dll"); if (File.Exists(p)) return c.LoadFromAssemblyPath(p); } return null; };
    var t = AssemblyLoadContext.Default.LoadFromAssemblyPath(Path.Combine(a[0], "Assembly-CSharp-Editor.dll")).GetType(a[2], true);
    var o = new object[] { null };
    try { bool ok = (bool)t.GetMethod("Run").Invoke(null, o); Console.WriteLine(o[0] + (ok ? "PASS" : "FAIL")); return ok ? 0 : 1; }
    catch (TargetInvocationException x) { Console.WriteLine("THREW " + x.InnerException); return 2; }
  }
}
'@)
[IO.File]::WriteAllText((Join-Path $Dir "weatherhost.runtimeconfig.json"), '{"runtimeOptions":{"framework":{"name":"Microsoft.NETCore.App","version":"' + $core.Name + '"}}}')
$refs = Get-ChildItem $core.FullName -Filter "System*.dll" | Where-Object { $_.Name -notlike "*.Native.dll" } | ForEach-Object { "-r:" + $_.FullName }
& $dotnet $csc.FullName -nologo -noconfig -nostdlib -target:exe "-out:$exe" $refs $src
if ($LASTEXITCODE -ne 0) { exit 2 }
& $dotnet $exe $Dir (Join-Path $Editor "Data\Managed") $Type
exit $LASTEXITCODE
