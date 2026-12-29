# Does a shader COMPILE? In a minute and without Unity: every CGPROGRAM pass of a shader goes through Windows' own D3D compiler
# (d3dcompiler_47.dll, the one behind Unity's d3d11 variants) with the keyword sets that the game draws with. typecheck.ps1 reads
# C# only, and Unity itself says nothing before the first picture: a name that only one variant knows (bldgmtn 12-23: Ngeo without
# PSX_HD) then paints the whole stage magenta, after 25 minutes of scene build.
# It finds undeclared names, wrong types, too many samplers, a missing brace. It does not judge the picture, nor Vulkan / Android,
# and it does not read compute shaders. URP passes (HLSLPROGRAM) are read too (srpbatch 12-23); they need the packages of a project.
# ALL shaders of the game, one line (before every scene build and before every player):
#   powershell -NoProfile -ExecutionPolicy Bypass -File tools\shader-check.ps1 -Shader *
# Usage: ... -File tools\shader-check.ps1 [-Shader PSXLit.shader | *] [-Dir <folder with the shaders>] [-Sets "A B;C;..."] [-Project <a Unity project>]
#   -Sets: the keyword sets, ';' between ('-' = none). Default for PSXLit: the ones below; other shaders: none, and each keyword of their pragmas alone.
#   -Project: whose Library\PackageCache holds URP. Default: the first one found of the list below.
# Last line: SHADER CHECK OK ... / SHADER CHECK FAILED ... (exit code 1). A shader of which nothing could be compiled is a failure. Pure ASCII.
param([string]$Shader = "PSXLit.shader", [string]$Dir = "", [string]$Sets = "", [string]$Project = "", [string]$Unity = "C:\Program Files\Unity\Hub\Editor\6000.5.5f1\Editor\Data")
$ErrorActionPreference = "Stop"
if (-not $Dir) { $Dir = Join-Path (Split-Path -Parent $PSScriptRoot) "Assets\PSXRacing\Shaders" }
$cg = "$Unity\Resources\CGIncludes"; if (-not (Test-Path "$cg\UnityCG.cginc")) { Write-Host "SHADER CHECK FAILED no UnityCG.cginc under $Unity"; exit 1 }
Add-Type -TypeDefinition @"
using System; using System.IO; using System.Text; using System.Collections.Generic; using System.Runtime.InteropServices; using System.Threading.Tasks; using System.Text.RegularExpressions;
public static class ShCheck {
  [DllImport("d3dcompiler_47.dll")] static extern int D3DCompile(byte[] src, IntPtr len, string name, [In] Macro[] defs, IntPtr inc, string entry, string target, uint f1, uint f2, out IntPtr code, out IntPtr err);
  [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Ansi)] struct Macro { public string n, v; }
  [UnmanagedFunctionPointer(CallingConvention.StdCall)] delegate IntPtr PtrFn(IntPtr self);
  static string Blob(IntPtr b) { if (b == IntPtr.Zero) return ""; IntPtr vt = Marshal.ReadIntPtr(b); var fn = (PtrFn)Marshal.GetDelegateForFunctionPointer(Marshal.ReadIntPtr(vt, 3 * IntPtr.Size), typeof(PtrFn)); string s = Marshal.PtrToStringAnsi(fn(b)); Marshal.Release(b); return s; }
  // every #include written out where it stands (the files guard themselves), with #line, so that an error names its own file
  public static string Cache = ""; static readonly HashSet<string> open = new HashSet<string>();
  static string Pack(string p) { if (!p.StartsWith("Packages/")) return null; var a = p.Split(new[] { '/' }, 3); foreach (var d in Directory.GetDirectories(Cache, a[1] + "@*")) { var f = Path.Combine(d, a[2]); if (File.Exists(f)) return f; } return null; }
  public static void Flat(string text, string file, string[] dirs, StringBuilder o, int firstLine) { o.Append("#line " + firstLine + " \"" + Path.GetFileName(file) + "\"\n"); int n = firstLine;
    foreach (var raw in text.Replace("\r", "").Split('\n')) { var m = Regex.Match(raw, "^\\s*#include(?:_with_pragmas)?\\s+\"([^\"]+)\""); n++;
      if (!m.Success) { var pf = Regex.Match(raw, "^\\s*#pragma\\s+instancing_options\\b.*\\bprocedural:(\\w+)"); o.Append(pf.Success ? "#define UNITY_INSTANCING_PROCEDURAL_FUNC " + pf.Groups[1].Value : Regex.IsMatch(raw, "^\\s*#pragma|^\\s*#define\\s+\\w+\\(\\)") ? "" : raw).Append('\n'); continue; }
      string f = Pack(m.Groups[1].Value); if (f == null) { var q = Path.Combine(Path.GetDirectoryName(file) ?? "", m.Groups[1].Value); if (File.Exists(q)) f = q; } if (f == null) foreach (var d in dirs) { var p = Path.Combine(d, m.Groups[1].Value); if (File.Exists(p)) { f = p; break; } }
      if (f == null) { o.Append("#error no include " + m.Groups[1].Value + "\n"); continue; }
      if (!open.Add(f)) continue; Flat(File.ReadAllText(f), f, dirs, o, 1); open.Remove(f); o.Append("#line " + n + " \"" + Path.GetFileName(file) + "\"\n"); } }
  public static string One(string src, string entry, bool frag, string[] keys, string name) { var d = new List<Macro>(); foreach (var k in keys) d.Add(new Macro { n = k, v = "1" });
    foreach (var k in new[] { "SHADER_API_D3D11=1", "SHADER_API_DESKTOP=1", "SHADER_TARGET=45", "UNITY_VERSION=60000505", "UNITY_PBS_USE_BRDF1=1", "UNITY_SPECCUBE_BLENDING=1", "UNITY_SPECCUBE_BOX_PROJECTION=1", frag ? "SHADER_STAGE_FRAGMENT=1" : "SHADER_STAGE_VERTEX=1" }) { var v = k.Split('='); d.Add(new Macro { n = v[0], v = v[1] }); }
    d.Add(new Macro()); var b = Encoding.ASCII.GetBytes(src); IntPtr c, e; int hr = D3DCompile(b, (IntPtr)b.Length, name, d.ToArray(), IntPtr.Zero, entry, frag ? "ps_5_0" : "vs_5_0", 0x1000 | 0x4000, 0, out c, out e); string msg = Blob(e); if (c != IntPtr.Zero) Marshal.Release(c); return hr >= 0 ? null : msg; }
}
"@
if (-not $Project) { foreach ($q in (Split-Path -Parent $PSScriptRoot), "C:\Users\mcgee\PSXLab", "C:\Users\mcgee\PSXWork\dd\sandboxes\stage", "C:\Users\mcgee\PSXWork\dd\sandboxes\sbF") { if (Test-Path "$q\Library\PackageCache\com.unity.render-pipelines.universal@*") { $Project = $q; break } } }
if (-not (Test-Path "$Project\Library\PackageCache\com.unity.render-pipelines.universal@*")) { Write-Host "SHADER CHECK FAILED no URP package under '$Project' (-Project)"; exit 1 }
[ShCheck]::Cache = "$Project\Library\PackageCache"; $jobs = @(); $t0 = Get-Date
$names = @(if ($Shader.Contains("*")) { Get-ChildItem $Dir -Filter $Shader | Where-Object { $_.Extension -eq ".shader" } | ForEach-Object { $_.Name } } else { $Shader })
if ($names.Count -eq 0) { Write-Host "SHADER CHECK FAILED no shader $Shader in $Dir"; exit 1 }
foreach ($name in $names) {
$path = Join-Path $Dir $name; $txt = [IO.File]::ReadAllText($path); $dirs = @($Dir, (Split-Path -Parent $path), $cg)
$pre = ""; $preLine = 1
foreach ($m in [regex]::Matches($txt, "(?s)\b(CGINCLUDE|HLSLINCLUDE|CGPROGRAM|HLSLPROGRAM)\b(.*?)\b(ENDCG|ENDHLSL)\b")) {
    $line = ($txt.Substring(0, $m.Groups[2].Index) -split "`n").Count; $code = $m.Groups[2].Value
    if ($m.Groups[1].Value -like "*INCLUDE") { $pre += "`n" + $code; $preLine = $line; continue }
    $hl = $m.Groups[1].Value -eq "HLSLPROGRAM"
    $vs = [regex]::Match($code, "#pragma\s+vertex\s+(\w+)").Groups[1].Value; $fs = [regex]::Match($code, "#pragma\s+fragment\s+(\w+)").Groups[1].Value
    $sb = New-Object System.Text.StringBuilder
    if (-not $hl) { foreach ($h in "HLSLSupport.cginc", "UnityShaderVariables.cginc") { [ShCheck]::Flat([IO.File]::ReadAllText("$cg\$h"), $h, $dirs, $sb, 1) } }
    if ($pre) { [ShCheck]::Flat($pre, $name, $dirs, $sb, $preLine - 1) }
    [ShCheck]::Flat($code, $name, $dirs, $sb, $line)
    $list = @()
    if ($Sets) { $list = $Sets.Split(";") }
    elseif ($name -eq "PSXLit.shader" -and $vs -eq "vert") { $list = "-", "PSX_HD", "PSX_SKYVIS", "PSX_HD PSX_SKYVIS", "PSX_HD PSX_SKYVIS PSX_GROUNDBLEND", "PSX_SKYVIS PSX_GROUNDBLEND", "PSX_HD PSX_SKYVIS PSX_ROCKFACE", "PSX_SKYVIS PSX_ROCKFACE", "PSX_FACADE", "PSX_HD PSX_FACADE", "PSX_FACADE PSX_UPTOWN_LOOK", "PSX_HD PSX_FACADE PSX_UPTOWN_LOOK", "PSX_HD PSX_FACADE PSX_CLT_AIR", "PSX_CLT_AIR", "PSX_HD PSX_CLT_AIR", "PSX_HD PSX_SKYVIS PSX_CLT_AIR", "PSX_ATLAS_RECT", "PSX_HD PSX_ATLAS_RECT", "PSX_HD PSX_FURNITURE", "PSX_HD PSX_SKYVIS PSX_LODFADE", "PSX_HD INSTANCING_ON", "PSX_HD PSX_SKYVIS PROCEDURAL_INSTANCING_ON" }
    else { $list = @("-") + @([regex]::Matches($code, "#pragma\s+(?:shader_feature|multi_compile)\w*\s+([^\r\n/]+)") | ForEach-Object { $_.Groups[1].Value -split "\s+" } | Where-Object { $_ -match "[A-Z]" } | Select-Object -Unique) }
    $known = [regex]::Matches($code, "#pragma[^\r\n]*") | ForEach-Object { $_.Value }; if ($known -match "multi_compile_instancing") { $known += "INSTANCING_ON" }; $seen = @{}   # (a pass takes only the keywords that it knows)
    foreach ($s in $list) { $k = @($s.Trim() -split "\s+" | Where-Object { $_ -and $_ -ne "-" -and ("$known" -match "\b$_\b") }); if ($seen["$k"]) { continue }; $seen["$k"] = 1; $jobs += , @($sb.ToString(), $vs, $false, $k, $line, $name); $jobs += , @($sb.ToString(), $fs, $true, $k, $line, $name) }
}
}
$bad = 0; $done = @{}; $fail = @{}; foreach ($name in $names) { $done[$name] = 0; $fail[$name] = 0 }
$pool = [runspacefactory]::CreateRunspacePool(1, [Math]::Max(2, [int]($env:NUMBER_OF_PROCESSORS / 2))); $pool.Open(); $run = @()
foreach ($j in $jobs) { $ps = [powershell]::Create(); $ps.RunspacePool = $pool; $null = $ps.AddScript({ param($a, $n) [ShCheck]::One($a[0], $a[1], $a[2], [string[]]$a[3], $n) }).AddArgument($j).AddArgument($j[5]); $run += , @($ps, $ps.BeginInvoke(), $j) }
foreach ($r in $run) {
    $e = $r[0].EndInvoke($r[1]) | Where-Object { $_ }; $r[0].Dispose(); $j = $r[2]; $done[$j[5]]++
    if ($e) { $bad++; $fail[$j[5]]++; Write-Host ("  FAIL {4} {0} {1} [{2}] pass at line {3}" -f $(if ($j[2]) { "fragment" } else { "vertex" }), $j[1], ($j[3] -join " "), $j[4], $j[5]); "$e" -split "`n" | Where-Object { $_ -match "error" } | Select-Object -Unique -First 4 | ForEach-Object { Write-Host ("      " + $_.Trim()) } }
}
$pool.Close(); $sec = [int]((Get-Date) - $t0).TotalSeconds
foreach ($name in $names) { if ($done[$name] -eq 0) { $bad++; Write-Host "  FAIL ${name}: no program found in it, nothing was compiled" } elseif ($names.Count -gt 1) { Write-Host ("  {0,-32} {1,3} programs{2}" -f $name, $done[$name], $(if ($fail[$name]) { ", $($fail[$name]) FAILED" })) } }
$all = ($done.Values | Measure-Object -Sum).Sum; $what = if ($names.Count -gt 1) { "$($names.Count) shaders" } else { $names[0] }
if ($bad) { Write-Host "SHADER CHECK FAILED ${what}: $bad faults, $all programs ($sec s)"; exit 1 }
Write-Host "SHADER CHECK OK ${what}: $all programs compile ($sec s)"
