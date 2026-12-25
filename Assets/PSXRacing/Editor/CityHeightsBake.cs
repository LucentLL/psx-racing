using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;
using PSXRacing.City;
using Root = PSXRacing.City.CityStateFormat.Root;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// CHARLOTTE'S HEIGHTS FILE (loadheights, 2026-12-24; the reader and the why: Scripts/CityHeights.cs). One city load
    /// as a player makes it (no bake-only plan), its whole state compared before the elevation solve and after the
    /// junction trims, and what changed written to &lt;project&gt;/CityHeights/cityheights.bin - a build product, never
    /// committed (it is worked out from data that is not in the repository).
    ///
    ///   Unity.exe -batchmode -nographics -quit -projectPath P -executeMethod PSXRacing.EditorTools.CityHeightsBake.Run
    ///
    /// about two minutes, no graphics; does nothing when the file is already this project's (-psxHeightsForce: again).
    /// The Win64 build ships the file if it is fresh, and makes it itself if this process has not loaded the city yet.
    /// </summary>
    public static class CityHeightsBake
    {
        const string StampAsset = "Assets/PSXRacing/Resources/" + CityHeights.StampResource + ".txt";
        static string ProjectDir => Path.GetDirectoryName(Application.dataPath);
        public static string FilePath => Path.Combine(ProjectDir, CityHeights.FolderName, CityHeights.FileName);

        public static void Run()
        {
            bool force = Array.IndexOf(Environment.GetCommandLineArgs(), "-psxHeightsForce") >= 0;
            bool ok = EnsureFresh(force, out string report);
            File.WriteAllText(Path.Combine(ProjectDir, "PSXRacing_heights.txt"), (ok ? "OK " : "FAIL ") + report + "\n");
            Debug.Log("[CityHeightsBake] " + (ok ? "OK " : "FAIL ") + report);
            if (Application.isBatchMode && !ok) EditorApplication.Exit(1);
        }

        /// <summary>The standing file is this project's: made from these sources, this data and these switches.</summary>
        public static bool IsFresh(out string why)
        {
            try
            {
                if (!File.Exists(FilePath)) { why = "no heights file"; return false; }
                CityHeights.Head h;
                using (var fs = File.OpenRead(FilePath)) h = CityHeights.ReadHead(fs);
                string now = CityTileBake.Fingerprint();
                if (h.fingerprint != now) { why = "the heights file is of " + Short(h.fingerprint) + ", the project is " + Short(now); return false; }
                why = $"heights file fresh: {new FileInfo(FilePath).Length / 1048576.0:0.0} MB, {h.counts}, made {h.made} ({Short(now)})";
                return true;
            }
            catch (Exception e) { why = "the heights file is unreadable: " + e.Message; return false; }
        }
        static string Short(string s) => s.Length > 12 ? s.Substring(0, 12) : s;

        /// <summary>The file, made if it is not this project's. False: none (a player then works its heights out at load, as before).</summary>
        public static bool EnsureFresh(bool force, out string report)
        {
            if (!force && IsFresh(out report)) return true;
            // the file is what ONE load changes: a process that has loaded the city already cannot see that
            if (CityMap.Loaded != null || !string.IsNullOrEmpty(CityElevation.LastSolvePhases)) { report = "this process has loaded the city already: run CityHeightsBake.Run on its own"; return false; }
            bool was = CityMeshes.PlayerViewForTools;
            CityMeshes.PlayerViewForTools = true;
            var lines = CityPlayerLines.Off();   // (PC142) as in the player these heights are for
            try { return Make(FilePath, out report); }
            catch (Exception e) { report = "no heights file: " + e; return false; }
            finally { CityMeshes.PlayerViewForTools = was; CityPlayerLines.Back(lines); CityHeights.Stage = null; }
        }

        public static bool Make(string path, out string report)
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            var roots = CityStateFormat.Roots();
            var before = new Dictionary<string, ulong>();
            ulong input = 0;
            CityHeights.Stage = (m, at) =>
            {
                if (at != "parsed") return;
                _ = CityElevation.HasDem;   // (the reader loads the ground first too)
                input = CityHeights.InputHash(m);
                var w0 = new CityStateHash(m);
                foreach (var r in roots) before[r.Name] = w0.Of(r, out _);
            };
            var map = CityMap.Get();
            CityHeights.Stage = null;
            if (map == null || CityHeights.FromFile || before.Count == 0) { report = "the city did not load, or not by its solve"; return false; }
            CityWorld.TrimsFor(map);   // the junctions, and the lane paint on them
            double solved = clock.Elapsed.TotalSeconds;
            var w = new CityStateHash(map);
            var after = new Dictionary<string, ulong>();
            var changed = new List<Root>(); var same = new List<Root>(); long values = 0;
            foreach (var r in roots)
            {
                ulong h = after[r.Name] = w.Of(r, out long n);
                if (h != before[r.Name]) { changed.Add(r); values += n; } else same.Add(r);
            }
            int changes = changed.Count;
            var along = CityStateWriter.Close(map, changed, same, out var outside);
            var names = new HashSet<string>(); foreach (var r in changed) names.Add(r.Name);
            var writer = new CityStateWriter(map, outside, names);
            var body = writer.Write(changed, r => after[r.Name]);
            int st = 0, dr = 0, deck = 0;
            foreach (var e in map.edges) { st += e.stY.Length; if (e.vY != null) dr += e.vY.Length; foreach (bool b in e.stElev) if (b) deck++; }
            var head = new CityHeights.Head
            {
                fingerprint = CityTileBake.Fingerprint(), settings = CityTileCache.Settings(), input = input,
                made = DateTime.UtcNow.ToString("yyyy-MM-dd HH:mm") + " UTC",
                counts = $"{map.edges.Length} roads, {map.nodes.Length} nodes, {st} stations ({deck} on decks), {dr} drawn knots",
            };
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            var lines = new StringBuilder();
            lines.AppendLine($"{head.counts}; {changes} of {roots.Count} fields changed ({values} values), {along.Count} more hold an object of theirs too; {writer.keptRefs} references to objects the graph had before");
            foreach (var p in writer.problems) lines.AppendLine("PROBLEM " + p);
            foreach (var p in along) lines.AppendLine("ALONG " + p);
            foreach (var p in writer.holes) lines.AppendLine("HOLES " + p.Key + " (" + p.Value + ")");
            writer.sizes.Sort((a, b) => string.CompareOrdinal(b, a));
            foreach (var s in writer.sizes) lines.AppendLine(s);
            File.WriteAllText(path + ".txt", lines.ToString());
            if (writer.problems.Count > 0) { report = writer.problems.Count + " things a file cannot carry, the first: " + writer.problems[0] + " (" + path + ".txt)"; return false; }
            string tmp = path + ".tmp";
            CityHeights.WriteFile(tmp, head, body);
            if (File.Exists(path)) File.Delete(path);
            File.Move(tmp, path);
            report = $"heights file made: {new FileInfo(path).Length / 1048576.0:0.0} MB ({body.Length / 1048576.0:0.0} unpacked), {head.counts}, {changed.Count} fields; {clock.Elapsed.TotalSeconds:0} s ({solved:0} s of it the load); {Short(head.fingerprint)}";
            return true;
        }

        // ---- the Win64 build's part (Editor/PSXBuildWin64.cs) ----
        /// <summary>The player's stamp for one BuildPlayer call: only a player that ships this file carries it.</summary>
        public static void WriteStamp()
        {
            using (var fs = File.OpenRead(FilePath)) File.WriteAllText(Path.Combine(ProjectDir, StampAsset), CityHeights.ReadHead(fs).fingerprint + "\n");
            AssetDatabase.ImportAsset(StampAsset, ImportAssetOptions.ForceSynchronousImport);
        }
        public static void RemoveStamp() { if (File.Exists(Path.Combine(ProjectDir, StampAsset))) AssetDatabase.DeleteAsset(StampAsset); }
        public static long CopyTo(string streamingAssets)
        {
            Directory.CreateDirectory(streamingAssets);
            string dst = Path.Combine(streamingAssets, CityHeights.FileName);
            File.Copy(FilePath, dst, true);
            return new FileInfo(dst).Length;
        }
    }
}
