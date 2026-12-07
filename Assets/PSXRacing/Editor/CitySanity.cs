using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEngine;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// THE CITY SANITY CHECK (city faults, 2026-12-07; the owner on PC107:
    /// junctions that make no sense, lots sealed by curb, ground seen through
    /// ground, store entrances half underground). One partial file per class
    /// of fault (CitySanity.Junctions.cs, .Lots.cs, .Buildings.cs), each a
    /// <c>public static void Part*()</c> that measures the AS-BUILT city and
    /// prints one line per class, <c>SANITY &lt;code&gt; &lt;count&gt; (&lt;detail&gt;)</c>,
    /// with a CSV of every case (world x/z). <see cref="Run"/> calls every part
    /// it finds, in name order, and writes the lines to city_sanity.txt.
    /// Headless: -executeMethod PSXRacing.EditorTools.CitySanity.Run
    /// </summary>
    public static partial class CitySanity
    {
        static readonly List<string> sanityLines = new List<string>();

        public static void Run()
        {
            sanityLines.Clear();
            var parts = new List<MethodInfo>();
            foreach (var m in typeof(CitySanity).GetMethods(BindingFlags.Public | BindingFlags.Static))
                if (m.Name.StartsWith("Part") && m.GetParameters().Length == 0 && m.ReturnType == typeof(void)) parts.Add(m);
            parts.Sort((x, y) => string.CompareOrdinal(x.Name, y.Name));
            foreach (var m in parts)
            {
                try { m.Invoke(null, null); }
                catch (System.Exception ex) { Line($"SANITY {m.Name} FAILED ({(ex.InnerException ?? ex).GetType().Name}: {(ex.InnerException ?? ex).Message})"); Debug.LogException(ex); }
            }
            Flush("city_sanity.txt");
        }

        /// <summary>One line of the report (the log and the file).</summary>
        public static void Line(string s)
        {
            sanityLines.Add(s);
            Debug.Log("[CitySanity] " + s);
        }

        static void Flush(string path)
        {
            File.WriteAllLines(path, sanityLines);
            Debug.Log("[CitySanity] DONE " + sanityLines.Count + " lines -> " + Path.GetFullPath(path));
        }
    }
}
