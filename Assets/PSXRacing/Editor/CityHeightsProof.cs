using System;
using System.IO;
using System.Text;
using UnityEngine;
using PSXRacing.City;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// THE CITY'S LOAD, TIMED AND HASHED (loadheights, 2026-12-24). A console job (tools/citysim, or Unity -batchmode
    /// -nographics -quit -executeMethod PSXRacing.EditorTools.CityHeightsProof.RunLoad):
    /// loads Charlotte as a player does (no bake-only plan), writes how long each part took and two lists of
    /// <see cref="CityStateHash"/> - every field of the city's classes, of the map and of its roads - after the junction
    /// trims, and after the tables CityWorld makes from them. Run it once with the solve and once with
    /// PSX_ROADHEIGHTS=1 (the heights from the file): equal lists are the same city. PSX_HEIGHTSPROOF_OUT = the folder
    /// and name the lists begin with.
    /// </summary>
    public static class CityHeightsProof
    {
        static string Out => Environment.GetEnvironmentVariable("PSX_HEIGHTSPROOF_OUT") ?? "cityheights";

        /// <summary>What the Win64 build does with the heights file, without a build (Unity only): made or fresh, the stamp a
        /// player finds in its Resources, the copy beside the player, the stamp gone again. PSXRacing_heights_buildpart.txt.</summary>
        public static void RunBuildPart()
        {
            var sb = new StringBuilder(); bool all = true;
            void Say(bool ok, string what) { all &= ok; sb.AppendLine((ok ? "ok   " : "FAIL ") + what); }
            string dir = Path.Combine(Path.GetDirectoryName(Application.dataPath), "Temp", "heights_buildpart", "PSXRacing_Data", "StreamingAssets");
            try
            {
                Say(CityHeightsBake.EnsureFresh(false, out string report), report);
                Say(CityHeightsBake.EnsureFresh(false, out report), "asked again: " + report);
                try
                {
                    CityHeightsBake.WriteStamp();
                    var ta = Resources.Load<TextAsset>(CityHeights.StampResource);
                    Say(ta != null && ta.text.Trim() == CityTileBake.Fingerprint(), "the stamp in Resources is this project's: " + (ta != null ? ta.text.Trim() : "none"));
                    long n = CityHeightsBake.CopyTo(dir);
                    var x = File.ReadAllBytes(CityHeightsBake.FilePath); var y = File.ReadAllBytes(Path.Combine(dir, CityHeights.FileName));
                    Say(n == x.Length && x.AsSpan().SequenceEqual(y), $"the copy beside the player: {n} bytes, the same");
                }
                finally { CityHeightsBake.RemoveStamp(); }
                string left = Path.Combine(Application.dataPath, "PSXRacing", "Resources", CityHeights.StampResource + ".txt");
                Say(!File.Exists(left) && !File.Exists(left + ".meta") && Resources.Load<TextAsset>(CityHeights.StampResource) == null, "the stamp is gone again");
            }
            catch (Exception e) { Say(false, e.ToString()); }
            string text = (all ? "OK" : "FAIL") + " the build's part of the heights file\n" + sb;
            File.WriteAllText(Path.Combine(Path.GetDirectoryName(Application.dataPath), "PSXRacing_heights_buildpart.txt"), text);
            Debug.Log("[CityHeightsProof] " + text);
        }

        /// <summary>The tiles themselves: PSX_HEIGHTSPROOF_N of them (250) built and encoded by the tile bake's own two calls,
        /// on the city as <see cref="RunLoad"/> loads it: a line a tile, its bytes and their hash. Solved and read from the
        /// file: the same list.</summary>
        public static void RunTiles()
        {
            System.Runtime.CompilerServices.RuntimeHelpers.RunClassConstructor(typeof(CityTileBake).TypeHandle);
            CityMeshes.PlayerViewForTools = Environment.GetEnvironmentVariable("PSX_HEIGHTSPROOF_EDITORVIEW") != "1";
            var map = CityMap.Get();
            // what a world has before its first tile (CityWorld.EnsureInit), in its order
            var trims = CityWorld.TrimsFor(map); var blds = CityBuildings.Precompute(map);
            CityPoles.Warm(map); CitySigns.Warm(map); CitySignals.AnyIn(map, trims, 0, 0);
            int want = int.TryParse(Environment.GetEnvironmentVariable("PSX_HEIGHTSPROOF_N"), out int n) ? n : 250;
            var seen = new System.Collections.Generic.HashSet<(int, int)>();
            var sb = new StringBuilder(); long bytes = 0;
            for (int i = 0; i < map.nodes.Length && seen.Count < want; i += Mathf.Max(1, map.nodes.Length / (want * 5 / 4)))
            {
                int tx = Mathf.FloorToInt(map.nodes[i].x / CityMeshes.TileSize), tz = Mathf.FloorToInt(map.nodes[i].y / CityMeshes.TileSize);
                if (!seen.Add((tx, tz))) continue;
                var body = CityTileCache.Encode(CityMeshes.Build(map, trims, blds, tx, tz));
                ulong h = 14695981039346656037UL; foreach (byte x in body) h = (h ^ x) * 1099511628211UL;
                sb.AppendLine($"{tx},{tz}\t{body.Length}\t{h:x16}"); bytes += body.Length;
            }
            File.WriteAllText(Out + "_tiles.txt", sb.ToString());
            Debug.Log($"[CityHeightsProof] {seen.Count} tiles, {bytes} bytes; heights {(CityHeights.FromFile ? "FROM THE FILE" : "SOLVED")}");
        }

        public static void RunLoad()
        {
            var sb = new StringBuilder();
            var clock = System.Diagnostics.Stopwatch.StartNew(); double last = 0;
            void Lap(string what) { double t = clock.Elapsed.TotalMilliseconds; string l = $"{what}\t{t - last:0} ms"; sb.AppendLine(l); Debug.Log("[HEIGHTSPROOF] " + l); last = clock.Elapsed.TotalMilliseconds; }
            System.Runtime.CompilerServices.RuntimeHelpers.RunClassConstructor(typeof(CityTileBake).TypeHandle);   // (the console program runs no InitializeOnLoad: who answers for the fingerprint)
            CityMeshes.PlayerViewForTools = Environment.GetEnvironmentVariable("PSX_HEIGHTSPROOF_EDITORVIEW") != "1";
            var map = CityMap.Get();
            Lap("CityMap.Get");
            var trims = CityWorld.TrimsFor(map);
            Lap("CityWorld.TrimsFor");
            sb.AppendLine($"  heights {(CityHeights.FromFile ? $"FROM THE FILE: unpack {CityHeights.UnpackMs:0} ms, read {CityHeights.ReadMs:0} ms" : "SOLVED (" + CityHeights.Why + ")")}; parse {CityMap.LastParseMs:0} ms, solve {CityMap.LastSolveMs:0} ms; {CityElevation.LastSolvePhases}; seats found in {CityElevation.SeatPrepMs} ms");
            File.WriteAllLines(Out + "_1trims.txt", CityStateHash.Dump(map));
            // the heights as plain numbers (int count, floats): how far two solves lie apart, when they are not the same
            using (var w = new BinaryWriter(File.Create(Out + "_4heights.bin")))
            {
                void Put(float[] v) { w.Write(v.Length); foreach (float x in v) w.Write(x); }
                Put(map.nodeY);
                foreach (var pick in new Func<CityMap.Edge, float[]>[] { e => e.stY, e => e.vS, e => e.vY })
                {
                    var all = new System.Collections.Generic.List<float>();
                    foreach (var e in map.edges) if (pick(e) != null) all.AddRange(pick(e));
                    Put(all.ToArray());
                }
            }
            Lap("(state written)");
            CityBuildings.Precompute(map);
            Lap("CityBuildings.Precompute");
            CityPoles.Warm(map);
            Lap("CityPoles.Warm");
            CitySigns.Warm(map);
            Lap("CitySigns.Warm");
            CitySignals.AnyIn(map, trims, 0, 0);
            Lap("CitySignals.AnyIn");
            File.WriteAllLines(Out + "_2world.txt", CityStateHash.Dump(map));
            Lap("(state written)");
            File.WriteAllText(Out + "_times.txt", sb.ToString());
            // the texts with clock readings in them, to be compared with the readings struck out
            var rt = new StringBuilder();
            foreach (var r in CityStateFormat.Roots())
            {
                if (!CityStateFormat.Reports.Contains(r.Name)) continue;
                var v = r.f.GetValue(r.Target(map));
                var get = v?.GetType().GetMethod("Get", Type.EmptyTypes);   // (CityMeshes.DivText)
                rt.AppendLine(r.Name + "\t" + (get != null ? get.Invoke(v, null) : v));
            }
            File.WriteAllText(Out + "_3reports.txt", rt.ToString());
        }
    }
}
