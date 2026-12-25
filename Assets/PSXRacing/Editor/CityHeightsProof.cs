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

        /// <summary>The skyline's mesh in numbers and hashes: the same text is the same mesh.</summary>
        static string SkyText(CityMeshes.SkylineMesh s, System.Collections.Generic.List<int> elems)
        {
            ulong H<T>(System.Collections.Generic.IEnumerable<T> a, Func<T, ulong> f) { ulong h = 14695981039346656037UL; foreach (var x in a) h = (h ^ f(x)) * 1099511628211UL; return h; }
            ulong F(float x) => (uint)BitConverter.SingleToInt32Bits(x);
            ulong V3(Vector3 v) => F(v.x) * 31 + F(v.y) * 1000003 + (F(v.z) << 21);
            ulong V4(Vector4 v) => F(v.x) * 31 + F(v.y) * 1000003 + (F(v.z) << 21) + (F(v.w) << 9);
            var sb = new StringBuilder($"{elems.Count} elements {H(elems, x => (ulong)x):x16}\n{s.mesh.vertexCount} corners, {s.triangles} triangles, {s.slots.Length} parts\n");
            sb.AppendLine($"at {H(s.mesh.vertices, V3):x16} normals {H(s.mesh.normals, V3):x16} colours {H(s.mesh.colors32, c => (ulong)(c.r << 24 | c.g << 16 | c.b << 8 | c.a)):x16}");
            for (int c = 0; c < 3; c++) { var uv = new System.Collections.Generic.List<Vector4>(); s.mesh.GetUVs(c, uv); sb.AppendLine($"uv{c} {uv.Count} {H(uv, V4):x16}"); }
            foreach (var x in s.indices) sb.AppendLine($"indices {x.Length} {H(x, i => (ulong)i):x16}");
            foreach (var x in s.ranges) sb.AppendLine($"ranges {x.Length} {H(x, i => (ulong)i):x16}");
            sb.AppendLine($"bounds {H(s.bounds, b => V3(b.center) * 7 + V3(b.extents)):x16}");
            return sb.ToString();
        }

        /// <summary>The load as the loading screen's gate walks it (CityWorld.Prepare): every part between two frames with its
        /// line and its milliseconds, the longest first in the summary. What the bar stands still for.</summary>
        public static void RunSteps()
        {
            System.Runtime.CompilerServices.RuntimeHelpers.RunClassConstructor(typeof(CityTileBake).TypeHandle);
            CityMeshes.PlayerViewForTools = Environment.GetEnvironmentVariable("PSX_HEIGHTSPROOF_EDITORVIEW") != "1";
            var parts = (System.Collections.IEnumerator)typeof(CityWorld).GetMethod("Prepare").Invoke(null, new object[] { true });
            var all = System.Diagnostics.Stopwatch.StartNew(); var rows = new System.Collections.Generic.List<(double ms, string what)>();
            while (true)
            {
                string was = CityHeights.Doing; double t = all.Elapsed.TotalMilliseconds;
                bool more = parts.MoveNext();
                rows.Add((all.Elapsed.TotalMilliseconds - t, $"{was} -> {CityHeights.Doing} {CityHeights.Progress * 100f:0} %"));
                if (!more) break;
            }
            var sb = new StringBuilder($"{all.Elapsed.TotalMilliseconds:0} ms in {rows.Count} parts; heights {(CityHeights.FromFile ? "from the file" : "solved (" + CityHeights.Why + ")")}\n");
            var by = new System.Collections.Generic.List<(double ms, string what)>(rows); by.Sort((a, b) => b.ms.CompareTo(a.ms));
            for (int i = 0; i < Mathf.Min(12, by.Count); i++) sb.AppendLine($"{by[i].ms,7:0} ms  {by[i].what}");
            sb.AppendLine("in order:"); foreach (var (ms, what) in rows) if (ms >= 5) sb.AppendLine($"{ms,7:0} ms  {what}");
            // the skyline made in parts against one made in one go, on the same map
            var F = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static;
            var made = typeof(CitySkyline).GetField("made", F).GetValue(null);
            if (made == null) sb.AppendLine("NO SKYLINE WAS MADE AHEAD");
            else
            {
                var map = CityMap.Get(); var trims = CityWorld.TrimsFor(map);
                var elems = (System.Collections.Generic.List<int>)made.GetType().GetField("elems").GetValue(made);
                string x = SkyText((CityMeshes.SkylineMesh)made.GetType().GetField("sm").GetValue(made), elems), y = SkyText(CityMeshes.BuildSkyline(map, trims, elems), elems);
                sb.AppendLine(x == y ? "skyline in parts = in one go: EQUAL" : "SKYLINE IN PARTS DIFFERS FROM ONE GO:\n" + x + y);
            }
            File.WriteAllText(Out + "_steps.txt", sb.ToString());
            Debug.Log("[CityHeightsProof] " + sb);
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
            // the skyline as a world makes it next (its first building reads the lane paint: worked out there, or here already)
            var pa = new object[] { map, 0, 0, 0, new System.Collections.Generic.HashSet<int>(), new System.Collections.Generic.List<bool>() };
            var elems = (System.Collections.Generic.List<int>)typeof(CitySkyline).GetMethod("Pick", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static).Invoke(null, pa);
            Lap("CitySkyline.Pick");
            var sky = CityMeshes.BuildSkyline(map, trims, elems);
            Lap("CityMeshes.BuildSkyline");
            File.WriteAllLines(Out + "_5sky.txt", CityStateHash.Dump(map));
            File.WriteAllText(Out + "_6skymesh.txt", SkyText(sky, elems));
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
