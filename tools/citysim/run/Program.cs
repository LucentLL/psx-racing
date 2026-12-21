// CITYSIM runner: the city generator, its identity dump, fault census and line gate as a plain console program.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;

namespace CitySim
{
    static class Program
    {
        static readonly Dictionary<string, string> opt = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        static string Opt(string k, string d = null) => opt.TryGetValue(k, out var v) ? v : d;

        static int Main(string[] a)
        {
            // (the machine is shared: a run never takes a core from a bake or an editor)
            try { using (var me = Process.GetCurrentProcess()) me.PriorityClass = ProcessPriorityClass.BelowNormal; } catch (Exception) { }
            string cmd = a.Length > 0 ? a[0] : "help";
            for (int i = 1; i < a.Length; i++) if (a[i].StartsWith("-")) { var k = a[i].TrimStart('-'); opt[k] = i + 1 < a.Length && !(a[i + 1].StartsWith("-") && !char.IsDigit(a[i + 1], Math.Min(1, a[i + 1].Length - 1))) ? a[++i] : "1"; }
            // the assemblies nobody ships beside the program: Unity's managed ones, and the sandbox's packages
            var dirs = (Environment.GetEnvironmentVariable("CITYSIM_LIBS") ?? "").Split(';').Where(d => d.Length > 0).ToArray();
            AppDomain.CurrentDomain.AssemblyResolve += (s, e) => { var n = new AssemblyName(e.Name).Name + ".dll"; foreach (var d in dirs) { var f = Path.Combine(d, n); if (File.Exists(f)) return Assembly.LoadFrom(f); } return null; };
            System.Threading.Thread.CurrentThread.CurrentCulture = System.Globalization.CultureInfo.InvariantCulture;
            int code = 1; Exception err = null;
            // (Unity's main thread has a large stack; so has this one)
            var t = new System.Threading.Thread(() => { try { code = Go(cmd); } catch (Exception e) { err = e; } }, 256 * 1024 * 1024); t.Start(); t.Join();
            if (err != null) { Console.Error.WriteLine(err.ToString()); return 1; }
            return code;
        }

        [MethodImpl(MethodImplOptions.NoInlining)]
        static int Go(string cmd)
        {
            Assets.Roots = (Opt("roots") ?? Environment.GetEnvironmentVariable("CITYSIM_ROOTS") ?? ".").Split(';');
            Assets.CacheDir = Opt("cache") ?? Environment.GetEnvironmentVariable("CITYSIM_CACHE") ?? Path.GetTempPath(); Directory.CreateDirectory(Assets.CacheDir);
            if (Opt("log") != null) Log.Open(Opt("log"));
            Files.OutRoot = Path.GetFullPath(Opt("outroot") ?? Environment.GetEnvironmentVariable("CITYSIM_OUTROOT") ?? Path.Combine(Assets.CacheDir, "out")); Directory.CreateDirectory(Files.OutRoot);
            LikeTheEditor.UnityTypes();
            var w = Stopwatch.StartNew(); int code;
            switch (cmd)
            {
                case "run": { int nw = int.Parse(Opt("workers", "0")); Farm.TapWanted = Opt("method", "").EndsWith(".RunLineGate"); code = nw > 1 ? Farm.Main(nw, () => RunMethod(Opt("method"))) : RunMethod(Opt("method")); break; }
                case "tiles": return Farm.Worker(Opt("list"), Opt("part"), Opt("tap") == "1");
                case "identity": code = Jobs.Identity(Opt("out"), Opt("tiles"), int.Parse(Opt("n", "300")), Opt("part"), Opt("style", "bits")); break;
                default: Console.WriteLine("citysim run -method Namespace.Class.Method | identity -out file [-n 300] [-tiles file] [-part k/n] [-style bits|truth]"); return 2;
            }
            if (cmd == "run") Console.WriteLine("  (files the job wrote beside Assets are under " + Files.OutRoot + "; the checkout and the sandbox are never written)");
            Console.WriteLine($"[citysim] {cmd} done in {w.Elapsed.TotalSeconds:0.0} s, exit {code}; {Log.Errors} errors, {Log.Warnings} warnings in the log" + (Assets.Missing.Count > 0 ? "; " + Assets.Missing.Count + " resources not found" : ""));
            return code;
        }

        /// <summary>Any static editor job by name, as -executeMethod runs it.</summary>
        static int RunMethod(string name)
        {
            int k = name.LastIndexOf('.'); var asm = new[] { Assembly.Load("Assembly-CSharp-Editor"), Assembly.Load("Assembly-CSharp") };
            Type t = null; foreach (var q in asm) t = t ?? q.GetType(name.Substring(0, k));
            var m = t?.GetMethod(name.Substring(k + 1), BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic, null, Type.EmptyTypes, null);
            if (m == null) { Console.Error.WriteLine("no such method: " + name); return 2; }
            try { m.Invoke(null, null); } catch (TargetInvocationException e) { Console.Error.WriteLine(e.InnerException); return 1; }
            return Math.Max(0, UnityEditor.EditorApplication.SimExit);
        }
    }
}
