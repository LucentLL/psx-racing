using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using UnityEngine;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// THE CITY SANITY CHECK (12-07; the owner on PC107: "still so many intersections that don't make any
    /// logical sense. Parking lots with curbs that block the exit. And you can see through the ground to drawn
    /// layers underneath ... Stores entrances are halfway underground"). One whole-city check of the AS-BUILT
    /// city - the solved data and the meshes the game draws, not OSM alone - with one partial file per fault
    /// class: CitySanity.Junctions.cs (J1-J4), CitySanity.Lots.cs (L1, G1, G2), CitySanity.Buildings.cs (B1).
    ///
    /// A PART is a static method of this class named Part* with no arguments and no result. <see cref="Run"/>
    /// finds every one by reflection (so the rounds add their files and never edit this one) and calls them in
    /// name order. Each part prints one line per class, <c>SANITY code count (detail)</c> (<see cref="Report"/>),
    /// and writes a CSV of every case with its world x / z (<see cref="CsvPath"/>: city_sanity_*.csv in the
    /// project root).
    ///
    ///   Unity -batchmode -nographics -quit -projectPath P -executeMethod PSXRacing.EditorTools.CitySanity.Run
    ///   PSX_SANITY_ONLY=Junctions,Lots   only those parts (the method name less "Part")
    ///
    /// Writes city_sanity.txt in the project root: every SANITY line and the parts' notes, "SANITY DONE" last
    /// (deleted first: a run that dies leaves no file to be read as this one's).
    /// </summary>
    public static partial class CitySanity
    {
        static StringBuilder log;

        /// <summary>The project root (the CSVs and city_sanity.txt go here).</summary>
        public static string Root => Directory.GetParent(Application.dataPath).FullName;

        public static void Run()
        {
            log = new StringBuilder();
            string txt = Path.Combine(Root, "city_sanity.txt");
            if (File.Exists(txt)) File.Delete(txt);
            string only = Environment.GetEnvironmentVariable("PSX_SANITY_ONLY");
            HashSet<string> want = null;
            if (!string.IsNullOrWhiteSpace(only))
                want = new HashSet<string>(only.Split(new[] { ',', ' ', ';' }, StringSplitOptions.RemoveEmptyEntries), StringComparer.OrdinalIgnoreCase);
            var parts = new List<MethodInfo>();
            foreach (var m in typeof(CitySanity).GetMethods(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic))
                if (m.Name.StartsWith("Part", StringComparison.Ordinal) && m.Name.Length > 4 && m.GetParameters().Length == 0 && m.ReturnType == typeof(void))
                    parts.Add(m);
            parts.Sort((a, b) => string.CompareOrdinal(a.Name, b.Name));
            var names = new List<string>();
            foreach (var p in parts) names.Add(p.Name.Substring(4));
            var clock = System.Diagnostics.Stopwatch.StartNew();
            Line($"CITY SANITY {DateTime.Now:yyyy-MM-dd HH:mm}: parts [{string.Join(", ", names)}]{(want != null ? " (PSX_SANITY_ONLY " + only + ")" : "")}");
            int failed = 0;
            foreach (var m in parts)
            {
                string name = m.Name.Substring(4);
                if (want != null && !want.Contains(name)) continue;
                double t0 = clock.Elapsed.TotalSeconds;
                try { m.Invoke(null, null); }
                catch (Exception ex)
                {
                    failed++;
                    var inner = ex is TargetInvocationException tie && tie.InnerException != null ? tie.InnerException : ex;
                    Line($"SANITY {name} FAILED {inner.GetType().Name}: {inner.Message}");
                    Debug.LogException(inner);
                }
                Line($"  ({name}: {clock.Elapsed.TotalSeconds - t0:0} s)");
            }
            Line(failed == 0 ? "SANITY DONE" : $"SANITY DONE with {failed} failed part(s)");
            File.WriteAllText(txt, log.ToString());
        }

        /// <summary>A line of city_sanity.txt (and the editor log).</summary>
        public static void Line(string s)
        {
            if (log == null) log = new StringBuilder();
            log.AppendLine(s);
            Debug.Log("[CitySanity] " + s);
        }

        /// <summary>The one line a class prints: <c>SANITY code count (detail)</c>.</summary>
        public static void Report(string code, int count, string detail) => Line($"SANITY {code} {count} ({detail})");

        /// <summary>A part's CSV: city_sanity_{part}.csv in the project root.</summary>
        public static string CsvPath(string part) => Path.Combine(Root, "city_sanity_" + part + ".csv");
    }
}
