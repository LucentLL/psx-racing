// The host of tools/records-check.ps1: the self-test's Guard / Line / Check without the editor, the car catalog read
// from its JSON instead of Resources, and the rules of LifeSimSelfTest.TrackRecords.cs run on them.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.Loader;
using System.Text.Json;

static class RecordsCheckMain
{
    static int Main(string[] a)
    {
        // a[0] = the catalog JSON, a[1] = a list of folders with the engine's assemblies
        var dirs = a[1].Split(';');
        AssemblyLoadContext.Default.Resolving += (ctx, name) =>
        {
            foreach (var d in dirs) { var f = Path.Combine(d, name.Name + ".dll"); if (File.Exists(f)) return ctx.LoadFromAssemblyPath(f); }
            return null;
        };
        return Run(a[0], a.Length > 2 ? a[2] : "");
    }
    static int Run(string json, string what) => PSXRacing.EditorTools.LifeSimSelfTest.Host(json, what);
}

namespace PSXRacing.EditorTools
{
    public static partial class LifeSimSelfTest
    {
        static int failures;
        static void Line(string s) => Console.WriteLine(s);
        static void Check(bool ok, string what, object got = null)
        {
            if (!ok) failures++;
            Line((ok ? "  ok   " : "  FAIL ") + what + (got != null ? "  (got " + got + ")" : ""));
        }
        static void Guard(string name, Action test)
        {
            try { test(); }
            catch (Exception e) { failures++; Line("  FAIL " + name + " THREW: " + e); }
        }
        // what only the engine's half of the file calls
        static PSXRacing.CarSpec FirstSpec(Func<PSXRacing.CarSpec, bool> pick) => null;
        static string FirstDifference(string a, string b) => "";
        static PSXRacing.LifeSim.LifeState EvCareer(PSXRacing.CarSpec spec, int money = 0) => null;

        internal static int Host(string json, string what)
        {
            var o = new JsonSerializerOptions { IncludeFields = true, NumberHandling = System.Text.Json.Serialization.JsonNumberHandling.AllowReadingFromString };
            using var doc = JsonDocument.Parse(File.ReadAllText(json));
            var root = doc.RootElement;
            var arr = root.ValueKind == JsonValueKind.Array ? root : root.EnumerateObject().First(p => p.Value.ValueKind == JsonValueKind.Array).Value;
            var all = arr.EnumerateArray().Select(e => e.Deserialize<PSXRacing.CarSpec>(o)).ToList();
            var cat = typeof(PSXRacing.CarCatalog);
            const BindingFlags F = BindingFlags.Static | BindingFlags.NonPublic;
            cat.GetField("all", F).SetValue(null, all);
            cat.GetField("byId", F).SetValue(null, all.GroupBy(c => c.id).ToDictionary(g => g.Key, g => g.First()));
            PSXRacing.LifeSim.TrackRecords.NameOf = id => id;
            // (a notice is written with the game's names in it, the tracks' among them, which are read from Resources: none here)
            var names = typeof(PSXRacing.LifeSim.PhoneTalk).GetField("names", F);
            names.SetValue(null, Activator.CreateInstance(names.FieldType));
            Console.WriteLine("catalog: " + all.Count + " cars");
            if (what == "footage") RunFootageRules(); else RunTrackRecordRules();
            Console.WriteLine(failures == 0 ? "RECORDS CHECK OK" : "RECORDS CHECK: " + failures + " FAILED");
            return failures == 0 ? 0 : 1;
        }
    }
}
