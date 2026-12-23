# Does a shader COMPILE? In a minute and without Unity: every CGPROGRAM pass of a shader goes through Windows' own D3D compiler
# (d3dcompiler_47.dll, the one behind Unity's d3d11 variants) with the keyword sets that the game draws with. typecheck.ps1 reads
# C# only, and Unity itself says nothing before the first picture: a name that only one variant knows (bldgmtn 12-23: Ngeo without
# PSX_HD) then paints the whole stage magenta, after 25 minutes of scene build.
# It finds undeclared names, wrong types, too many samplers, a missing brace. It does not judge the picture, nor Vulkan / Android.
# Usage: powershell -NoProfile -ExecutionPolicy Bypass -File tools\shader-check.ps1 [-Shader PSXLit.shader] [-Dir <folder with the shaders>] [-Sets "A B;C;..."]
#   -Sets: the keyword sets, ';' between ('-' = none). Default for PSXLit: the ones below; other shaders: none, and each keyword of their pragmas alone.
# Last line: SHADER CHECK OK ... / SHADER CHECK FAILED ... (exit code 1). Pure ASCII.
param([string]$Shader = "PSXLit.shader", [string]$Dir = "", [string]$Sets = "", [string]$Unity = "C:\Program Files\Unity\Hub\Editor\6000.5.5f1\Editor\Data")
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
  public static void Flat(string text, string file, string[] dirs, StringBuilder o, int firstLine) { o.Append("#line " + firstLine + " \"" + Path.GetFileName(file) + "\"\n"); int n = firstLine;
    foreach (var raw in text.Replace("\r", "").Split('\n')) { var m = Regex.Match(raw, "^\\s*#include(?:_with_pragmas)?\\s+\"([^\"]+)\""); n++;
      if (!m.Success) { var pf = Regex.Match(raw, "^\\s*#pragma\\s+instancing_options\\b.*\\bprocedural:(\\w+)"); o.Append(pf.Success ? "#define UNITY_INSTANCING_PROCEDURAL_FUNC " + pf.Groups[1].Value : Regex.IsMatch(raw, "^\\s*#pragma") ? "" : raw).Append('\n'); continue; }
      string f = null; foreach (var d in dirs) { var p = Path.Combine(d, m.Groups[1].Value); if (File.Exists(p)) { f = p; break; } }
      if (f == null) throw new Exception("no include " + m.Groups[1].Value + " (" + file + ")");
      Flat(File.ReadAllText(f), f, dirs, o, 1); o.Append("#line " + n + " \"" + Path.GetFileName(file) + "\"\n"); } }
  public static string One(string src, string entry, bool frag, string[] keys, string name) { var d = new List<Macro>(); foreach (var k in keys) d.Add(new Macro { n = k, v = "1" });
    foreach (var k in new[] { "SHADER_API_D3D11=1", "SHADER_API_DESKTOP=1", "SHADER_TARGET=45", "UNITY_VERSION=60000505", "UNITY_PBS_USE_BRDF1=1", "UNITY_SPECCUBE_BLENDING=1", "UNITY_SPECCUBE_BOX_PROJECTION=1", frag ? "SHADER_STAGE_FRAGMENT=1" : "SHADER_STAGE_VERTEX=1" }) { var v = k.Split('='); d.Add(new Macro { n = v[0], v = v[1] }); }
    d.Add(new Macro()); var b = Encoding.ASCII.GetBytes(src); IntPtr c, e; int hr = D3DCompile(b, (IntPtr)b.Length, name, d.ToArray(), IntPtr.Zero, entry, frag ? "ps_5_0" : "vs_5_0", 0x1000 | 0x4000, 0, out c, out e); string msg = Blob(e); if (c != IntPtr.Zero) Marshal.Release(c); return hr >= 0 ? null : msg; }
}
"@
$path = Join-Path $Dir $Shader; $txt = [IO.File]::ReadAllText($path); $dirs = @($Dir, (Split-Path -Parent $path), $cg)
$pre = ""; $preLine = 1; $jobs = @(); $t0 = Get-Date
foreach ($m in [regex]::Matches($txt, "(?s)\b(CGINCLUDE|HLSLINCLUDE|CGPROGRAM|HLSLPROGRAM)\b(.*?)\b(ENDCG|ENDHLSL)\b")) {
    $line = ($txt.Substring(0, $m.Groups[2].Index) -split "`n").Count; $code = $m.Groups[2].Value
    if ($m.Groups[1].Value -like "*INCLUDE") { $pre += "`n" + $code; $preLine = $line; continue }
    if ($m.Groups[1].Value -eq "HLSLPROGRAM") { Write-Host "  (pass at line ${line}: HLSLPROGRAM, not read)"; continue }
    $vs = [regex]::Match($code, "#pragma\s+vertex\s+(\w+)").Groups[1].Value; $fs = [regex]::Match($code, "#pragma\s+fragment\s+(\w+)").Groups[1].Value
    $sb = New-Object System.Text.StringBuilder
    foreach ($h in "HLSLSupport.cginc", "UnityShaderVariables.cginc") { [ShCheck]::Flat([IO.File]::ReadAllText("$cg\$h"), $h, $dirs, $sb, 1) }
    if ($pre) { [ShCheck]::Flat($pre, $Shader, $dirs, $sb, $preLine - 1) }
    [ShCheck]::Flat($code, $Shader, $dirs, $sb, $line)
    $list = @()
    if ($Sets) { $list = $Sets.Split(";") }
    elseif ($Shader -eq "PSXLit.shader" -and $vs -eq "vert") { $list = "-", "PSX_HD", "PSX_SKYVIS", "PSX_HD PSX_SKYVIS", "PSX_HD PSX_SKYVIS PSX_GROUNDBLEND", "PSX_SKYVIS PSX_GROUNDBLEND", "PSX_HD PSX_SKYVIS PSX_ROCKFACE", "PSX_SKYVIS PSX_ROCKFACE", "PSX_FACADE", "PSX_HD PSX_FACADE", "PSX_ATLAS_RECT", "PSX_HD PSX_ATLAS_RECT", "PSX_HD PSX_FURNITURE", "PSX_HD PSX_SKYVIS PSX_LODFADE", "PSX_HD INSTANCING_ON", "PSX_HD PSX_SKYVIS PROCEDURAL_INSTANCING_ON" }
    else { $list = @("-") + @([regex]::Matches($code, "#pragma\s+(?:shader_feature|multi_compile)\w*\s+([^\r\n/]+)") | ForEach-Object { $_.Groups[1].Value -split "\s+" } | Where-Object { $_ -match "[A-Z]" } | Select-Object -Unique) }
    $known = [regex]::Matches($code, "#pragma[^\r\n]*") | ForEach-Object { $_.Value }; if ($known -match "multi_compile_instancing") { $known += "INSTANCING_ON" }; $seen = @{}   # (a pass takes only the keywords that it knows)
    foreach ($s in $list) { $k = @($s.Trim() -split "\s+" | Where-Object { $_ -and $_ -ne "-" -and ("$known" -match "\b$_\b") }); if ($seen["$k"]) { continue }; $seen["$k"] = 1; $jobs += , @($sb.ToString(), $vs, $false, $k, $line); $jobs += , @($sb.ToString(), $fs, $true, $k, $line) }
}
$bad = 0; $done = 0
$pool = [runspacefactory]::CreateRunspacePool(1, [Math]::Max(2, [int]($env:NUMBER_OF_PROCESSORS / 2))); $pool.Open(); $run = @()
foreach ($j in $jobs) { $ps = [powershell]::Create(); $ps.RunspacePool = $pool; $null = $ps.AddScript({ param($a, $n) [ShCheck]::One($a[0], $a[1], $a[2], [string[]]$a[3], $n) }).AddArgument($j).AddArgument($Shader); $run += , @($ps, $ps.BeginInvoke(), $j) }
foreach ($r in $run) {
    $e = $r[0].EndInvoke($r[1]) | Where-Object { $_ }; $r[0].Dispose(); $done++; $j = $r[2]
    if ($e) { $bad++; Write-Host ("  FAIL {0} {1} [{2}] pass at line {3}" -f $(if ($j[2]) { "fragment" } else { "vertex" }), $j[1], ($j[3] -join " "), $j[4]); "$e" -split "`n" | Where-Object { $_ -match "error" } | Select-Object -Unique -First 4 | ForEach-Object { Write-Host ("      " + $_.Trim()) } }
}
$pool.Close(); $sec = [int]((Get-Date) - $t0).TotalSeconds
if ($bad) { Write-Host "SHADER CHECK FAILED ${Shader}: $bad of $done programs do not compile ($sec s)"; exit 1 }
Write-Host "SHADER CHECK OK ${Shader}: $done programs compile ($sec s)"
