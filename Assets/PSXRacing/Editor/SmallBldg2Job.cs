using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;
using PSXRacing.City;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// SMALL BUILDINGS 2 (2026-12-21): one batch job per switch state - the city kit, the
    /// tile cost on 3x3 rings at the house streets (triangles a tile, build ms, warm pass),
    /// then the house frames (CityRefSpots.RunHouseMix, which exits).
    ///   -executeMethod PSXRacing.EditorTools.SmallBldg2Job.Run   (PSX_BLDG_TAG names the state)
    /// Writes &lt;project&gt;/Screenshots/bldg/sb2_cost_&lt;tag&gt;.txt.
    /// </summary>
    public static class SmallBldg2Job
    {
        static Vector2 LL(double lat, double lon) =>
            new Vector2((float)((lon + 80.81770185962013) * 111320.0 * System.Math.Cos(35.18456 * System.Math.PI / 180.0)),
                        (float)((lat - 35.18456015184093) * 111132.0));

        /// <summary>BOTH states in one process (the switch is a static the tile build reads): OLD
        /// (off) then NEW (on), each the cost rings and the frames, tags "before" and "after".</summary>
        /// <summary>ROUND 4 (BLDGCLT-4): every switch off (cost + tile hashes only: the identity against 646cd5cf), then
        /// OLD = tonight's bake (SMALLBLDG2 on) and NEW = SMALLBLDG2 + SMALLBLDG3 + SB2BRICK, each with its frames.</summary>
        public static void RunRound4()
        {
            System.Environment.SetEnvironmentVariable("PSX_HM_NOEXIT", "1");
            // the owner's building pieces (tools/bldg-kit.ps1) before anything stands a tile
            Debug.Log("[SmallBldg2] building pieces: " + (BldgKitImport.Ensure(out string kitRep) ? "in" : "NOT IN") + "\n" + kitRep);
            CityMeshes.SmallBldg2On = false; CityMeshes.SmallBldg3On = false; CityMeshes.SmallBldg3StripOn = false; CityMeshes.SmallBldg2BrickOn = false;
            // (PSX_SB2_SKIPOLD=1: the OLD frames of an earlier run at the same places are used again; OLD's tile hashes only)
            bool skipOld = System.Environment.GetEnvironmentVariable("PSX_SB2_SKIPOLD") == "1";
            System.Environment.SetEnvironmentVariable("PSX_SB2_COSTONLY", "1");
            // (PSX_SB2_SKIPOFF=1: without the all-off pass)
            bool skipOff = System.Environment.GetEnvironmentVariable("PSX_SB2_SKIPOFF") == "1";
            if (!skipOld) { System.Environment.SetEnvironmentVariable("PSX_BLDG_TAG", "off"); if (!skipOff) Run(); System.Environment.SetEnvironmentVariable("PSX_SB2_COSTONLY", null); }
            CityMeshes.SmallBldg2On = true;
            System.Environment.SetEnvironmentVariable("PSX_BLDG_TAG", "before"); Run();
            System.Environment.SetEnvironmentVariable("PSX_SB2_COSTONLY", null);
            CityMeshes.Sb2Windows = CityMeshes.Sb2Doors = CityMeshes.Sb2Gutters = CityMeshes.Sb2CornerCount = 0;
            if (System.Environment.GetEnvironmentVariable("PSX_SB3_JOB_GAS") != "0")
            {
                // (letter g) the stations are read with the map: NEW reads it again
                CityStations.CanopyOn = System.Environment.GetEnvironmentVariable("PSX_SB3_JOB_GAS") != "1f";
                CityMeshes.SmallBldg3Feet = System.Environment.GetEnvironmentVariable("PSX_SB3_JOB_FEET") != "0";   // (letter f: heights that are feet)
                typeof(CityMap).GetField("loaded", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static).SetValue(null, null);
                Debug.Log($"[SmallBldg2] NEW's map read again with the stations of letter g: {CityMap.Get().stations.Length}; {CityMap.Get().lots.Length} lots");
            }
            CityMeshes.SmallBldg3On = System.Environment.GetEnvironmentVariable("PSX_SB3_JOB_HOUSES") != "0"; CityMeshes.SmallBldg3StripOn = System.Environment.GetEnvironmentVariable("PSX_SB3_JOB_STRIPS") != "0"; CityMeshes.SmallBldg2BrickOn = System.Environment.GetEnvironmentVariable("PSX_SB2_JOB_BRICK") != "0";
            System.Environment.SetEnvironmentVariable("PSX_HM_FLICK", "1");
            System.Environment.SetEnvironmentVariable("PSX_BLDG_TAG", "after"); Run();
            if (CityMeshes.SmallBldg3Feet) { System.IO.File.WriteAllText("Screenshots/bldg/feet_over15m.txt", CityMeshes.FeetReportText + "\nlowered\twas\tis\tm2\tkind\tlat\tlon\n" + string.Join("\n", CityMeshes.FeetBigDrops)); try { System.IO.File.WriteAllText("Screenshots/bldg/feet_check.txt", FeetCheck.Run(CityMap.Get())); } catch (System.Exception ex) { Debug.Log("[SmallBldg2] FEET CHECK FAILED " + ex); } }
            // (letter a: the missing blocks of flats) the same state again with them, its own places; what each costs and what made room
            string flatSpots = System.Environment.GetEnvironmentVariable("PSX_SB3_JOB_FLATSPOTS");
            if (!string.IsNullOrEmpty(flatSpots))
            {
                System.Environment.SetEnvironmentVariable("PSX_HM_SPOT", flatSpots.Replace(',', ';'));
                System.Environment.SetEnvironmentVariable("PSX_BLDG_TAG", "aoff"); Run();
                CityMeshes.SmallBldg3Flats = true;
                var was = CityMap.Get();
                typeof(CityMap).GetField("loaded", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static).SetValue(null, null);
                System.Environment.SetEnvironmentVariable("PSX_BLDG_TAG", "aon"); Run();
                try { System.IO.File.WriteAllText("Screenshots/bldg/flats_check.txt", FlatsCheck.Run(was, CityMap.Get())); } catch (System.Exception ex) { Debug.LogError("FLATS CHECK FAILED " + ex); }
            }
            if (System.Environment.GetEnvironmentVariable("PSX_SB2_NOLETTERS") != "1") ByLetter();   // (last: the pictures first)
            if (Application.isBatchMode) EditorApplication.Exit(0);
        }

        /// <summary>SEVERAL STATES, ONE EDITOR (the start alone takes half an hour on a loaded machine): PSX_SB3_PLAN = steps split by '/',
        /// each "tag~letters~places": the letters of PSX_CITY_SMALLBLDG3 that are on ("-" none), the places as PSX_HM_SPOT's rows split by ',' (a fourth part: this step's hours, "noon+night").
        /// A step reads the map again when a letter that changes it does. Places "cost" = triangles, build time and tile hashes instead of
        /// frames, "feet" = FeetCheck, "flats" = FlatsCheck against the last map read without letter a.</summary>
        public static void RunPlan()
        {
            System.Environment.SetEnvironmentVariable("PSX_HM_NOEXIT", "1");
            Debug.Log("[SmallBldg2] building pieces: " + (BldgKitImport.Ensure(out string kitRep) ? "in" : "NOT IN") + "\n" + kitRep);
            CityMeshes.SmallBldg2On = true; CityMeshes.SmallBldg2BrickOn = false;
            CityMap noFlats = null; string last = null, hours = System.Environment.GetEnvironmentVariable("PSX_HM_HOURS"); bool kit = false;
            foreach (string step in (System.Environment.GetEnvironmentVariable("PSX_SB3_PLAN") ?? "").Split('/'))
            {
                var w = step.Split('~'); if (w.Length < 3) continue;
                bool L(char c) => w[1].IndexOf(c) >= 0;
                CityMeshes.SmallBldg3On = L('h'); CityMeshes.SmallBldg3StripOn = L('s'); CityMeshes.SmallBldg3Long = L('l'); CityMeshes.SmallBldg3Patio = L('p'); CityMeshes.Sb12Reset(); CityPropKit.ParkedPeak = ""; CityPropKit.ParkedPeakTris = 0;
                string data = (L('l') ? "l" : "") + (L('g') ? "g" : "") + (L('f') ? "f" : "") + (L('a') ? "a" : "") + (L('s') ? "s" : "") + (L('k') ? "k" : "");   // (what the map's stations, footprints and heights hang on)
                if (data != last)
                {
                    CityStations.CanopyOn = L('g'); CityMeshes.SmallBldg3Feet = L('f'); CityMeshes.SmallBldg3Flats = L('a'); CityMeshes.SmallBldg3Kinds = L('k');
                    typeof(CityMap).GetField("loaded", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static).SetValue(null, null);
                    last = data;
                }
                var map = CityMap.Get(); if (!L('a')) noFlats = map;
                Debug.Log($"[SmallBldg2] PLAN step {w[0]}: letters {w[1]}, {map.stations.Length} stations, {map.footprints.Length} footprints, {System.DateTime.Now:HH:mm:ss}");
                System.Environment.SetEnvironmentVariable("PSX_BLDG_TAG", w[0]);
                try
                {
                    if (w[2] == "feet") { CityBuildings.Precompute(map); File.WriteAllText("Screenshots/bldg/feet_over15m.txt", CityMeshes.FeetReportText + "\nlowered\twas\tis\tm2\tkind\tlat\tlon\n" + string.Join("\n", CityMeshes.FeetBigDrops)); File.WriteAllText("Screenshots/bldg/feet_check.txt", FeetCheck.Run(map)); }
                    else if (w[2] == "time")   // what a frame costs with h, s and l off and on in turn (the other letters as this step has them)
                    {
                        System.Environment.SetEnvironmentVariable("PSX_HM_SPOT", null); System.Environment.SetEnvironmentVariable("PSX_SB2_TIME", "3");
                        if (!kit && !PSXRacingBuilder.HouseMixKitBuild()) Debug.LogError("[SmallBldg2] the city kit did not build");
                        kit = true; System.Environment.SetEnvironmentVariable("PSX_HM_KIT", "0");
                        CityMeshes.HouseMixPrime(map); CityRefSpots.RunHouseMix(); System.Environment.SetEnvironmentVariable("PSX_SB2_TIME", null);
                    }
                    else if (w[2] == "flats") File.WriteAllText("Screenshots/bldg/flats_check.txt", FlatsCheck.Run(noFlats, map));
                    else if (w[2] == "cost") { System.Environment.SetEnvironmentVariable("PSX_SB2_COSTONLY", "1"); Run(); System.Environment.SetEnvironmentVariable("PSX_SB2_COSTONLY", null); }
                    else
                    {
                        System.Environment.SetEnvironmentVariable("PSX_HM_SPOT", w[2].Replace(',', ';'));
                        System.Environment.SetEnvironmentVariable("PSX_HM_HOURS", w.Length > 3 ? w[3].Replace('+', ',') : hours);
                        if (!kit && !PSXRacingBuilder.HouseMixKitBuild()) Debug.LogError("[SmallBldg2] the city kit did not build");
                        kit = true;
                        System.Environment.SetEnvironmentVariable("PSX_HM_KIT", "0");
                        CityMeshes.HouseMixPrime(map); CityRefSpots.RunHouseMix();
                    }
                }
                catch (System.Exception ex) { Debug.LogError($"[SmallBldg2] PLAN step {w[0]} FAILED " + ex); }
                CityMeshes.Sb12BakeCheck(0, out string lots12);
                File.AppendAllText("Screenshots/bldg/plan_log.txt", $"{System.DateTime.Now:HH:mm:ss} {w[0]} {w[1]} {(w[2].Length > 60 ? w[2].Substring(0, 60) : w[2])}\n    {lots12}\n    {CityMeshes.LgCounts}\n    {CityBuildings.FrontageReport}\n    parked, the fullest picture: {CityPropKit.ParkedPeak}\n");
            }
            if (Application.isBatchMode) EditorApplication.Exit(0);
        }

        [System.Runtime.InteropServices.DllImport("kernel32.dll")] static extern System.IntPtr GetCurrentThread();
        [System.Runtime.InteropServices.DllImport("kernel32.dll")] static extern bool GetThreadTimes(System.IntPtr t, out long made, out long gone, out long kernel, out long user);
        static double ThreadMs() { GetThreadTimes(GetCurrentThread(), out _, out _, out long k, out long u); return (k + u) / 10000.0; }

        /// <summary>What each letter of PSX_CITY_SMALLBLDG3 costs by itself: triangles a tile, and the build in this thread's own
        /// processor time (the clock on the wall measured the machine's other work: r8 read 408 and 3,807 ms), the states in turn,
        /// the least of two. Screenshots/bldg/sb2_letters.txt.</summary>
        static void ByLetter()
        {
            var sb = new StringBuilder("BY LETTER: triangles a tile (3 x 3 ring), thread ms a tile (least of 2 rounds)\n");
            try
            {
                var map = CityMap.Get(); CityMeshes.HouseMixPrime(map);
                var trims = CityMeshes.NodeTrims(map);
                CityMeshes.SmallBldg3On = false; var procOld = CityBuildings.Precompute(map);
                CityMeshes.SmallBldg3On = true; var procNew = CityBuildings.Precompute(map);   // (round 10: the frontage differs)
                var fields = typeof(CityMeshes.TileMeshes).GetFields().Where(f => f.FieldType == typeof(Mesh)).ToArray();
                var states = new (string, bool, bool)[] { ("old", false, false), ("s", false, true), ("h", true, false), ("hs", true, true) };
                foreach (var (name, c) in new (string, Vector2)[] { ("dilworth", LL(35.2050, -80.8530)), ("millvillage", LL(35.2470, -80.8010)), ("ranch", LL(35.2300, -80.7850)), ("strip", LL(35.1737, -80.8487)), ("tryon start", LL(35.251798, -80.810356)) })
                {
                    int cx = Mathf.FloorToInt(c.x / CityMeshes.TileSize), cz = Mathf.FloorToInt(c.y / CityMeshes.TileSize);
                    var ms = new double[states.Length]; var tris = new long[states.Length]; var most = new long[states.Length];
                    for (int r = 0; r < 3; r++)   // (round 0 warms up)
                        for (int s = 0; s < states.Length; s++)
                        {
                            CityMeshes.SmallBldg3On = states[s].Item2; CityMeshes.SmallBldg3StripOn = states[s].Item3; CityMeshes.Sb3StripHeights(map);
                            var proc = states[s].Item2 ? procNew : procOld;
                            { var w0 = CityMeshes.Build(map, trims, proc, cx + 40, cz); Kill(w0, fields); }   // (the tables of this state, outside the clock)
                            double t0 = ThreadMs(), kill = 0; long all = 0, top = 0;
                            for (int dz = -1; dz <= 1; dz++)
                                for (int dx = -1; dx <= 1; dx++)
                                {
                                    var tm = CityMeshes.Build(map, trims, proc, cx + dx, cz + dz);
                                    double k0 = ThreadMs(); long one = 0;
                                    foreach (var f in fields) { var m = f.GetValue(tm) as Mesh; if (m != null) for (int q = 0; q < m.subMeshCount; q++) one += (long)m.GetIndexCount(q) / 3; }
                                    all += one; if (one > top) top = one;
                                    Kill(tm, fields); kill += ThreadMs() - k0;
                                }
                            double e = (ThreadMs() - t0 - kill) / 9.0;
                            tris[s] = all / 9; most[s] = top;
                            if (r > 0) ms[s] = r == 1 ? e : System.Math.Min(ms[s], e);
                        }
                    for (int s = 0; s < states.Length; s++) sb.AppendLine($"  {name} {states[s].Item1}: {tris[s]:N0} triangles a tile, densest {most[s]:N0}, {ms[s]:0.0} ms");
                }
                CityMeshes.SmallBldg3On = CityMeshes.SmallBldg3StripOn = false; CityMeshes.Sb3StripHeights(map);
            }
            catch (System.Exception ex) { sb.AppendLine("BY LETTER FAILED " + ex); }
            Debug.Log("[SmallBldg2] " + sb);
            File.WriteAllText(Path.Combine(Directory.GetParent(Application.dataPath).FullName, "Screenshots", "bldg", "sb2_letters.txt"), sb.ToString());
        }

        public static void RunBoth()
        {
            System.Environment.SetEnvironmentVariable("PSX_HM_NOEXIT", "1");
            CityMeshes.SmallBldg2On = false; System.Environment.SetEnvironmentVariable("PSX_BLDG_TAG", "before"); Run();
            CityMeshes.Sb2Windows = CityMeshes.Sb2Doors = CityMeshes.Sb2Gutters = CityMeshes.Sb2CornerCount = 0;
            CityMeshes.SmallBldg2On = true; CityMeshes.SmallBldg2BrickOn = System.Environment.GetEnvironmentVariable("PSX_SB2_JOB_BRICK") != "0";
            System.Environment.SetEnvironmentVariable("PSX_BLDG_TAG", "after");
            System.Environment.SetEnvironmentVariable("PSX_HM_FLICK", "1");   // the near-plane x1.01 twin of each NEW frame: trim / shutter depth ties show as changes
            System.Environment.SetEnvironmentVariable("PSX_SB2_TIME", "1");   // the render-time A/B (CityRefSpots.Sb2Timing) at the end of this pass
            Run();
            if (Application.isBatchMode) EditorApplication.Exit(0);
        }

        public static void Run()
        {
            var I = CultureInfo.InvariantCulture;
            string tag = System.Environment.GetEnvironmentVariable("PSX_BLDG_TAG") ?? "x";
            string dir = Path.Combine(Directory.GetParent(Application.dataPath).FullName, "Screenshots", "bldg");
            Directory.CreateDirectory(dir);
            var sb = new StringBuilder($"SMALLBLDG2 COST {System.DateTime.Now:yyyy-MM-dd HH:mm} tag {tag} switch {CityMeshes.SmallBldg2On}\n");
            try
            {
                if (!PSXRacingBuilder.HouseMixKitBuild()) sb.AppendLine("kit build FAILED (housemix_kit_log.txt)");
                var kit = CityKit.Get();
                sb.AppendLine($"kit slots {(kit != null && kit.slots != null ? kit.slots.Length : -1)} (code {(int)CityMeshes.Slot.COUNT}); HouseDetail mat {(kit != null && kit.slots.Length > (int)CityMeshes.Slot.HouseDetail && kit.slots[(int)CityMeshes.Slot.HouseDetail] != null)}");
                var map = CityMap.Get();
                CityMeshes.HouseMixPrime(map);
                var trims = CityMeshes.NodeTrims(map);
                var proc = CityBuildings.Precompute(map);
                var meshFields = typeof(CityMeshes.TileMeshes).GetFields().Where(f => f.FieldType == typeof(Mesh)).ToArray();
                var rings = new (string, Vector2)[]
                {
                    ("dilworth", LL(35.2050, -80.8530)), ("millvillage", LL(35.2470, -80.8010)),
                    ("ranch", LL(35.2300, -80.7850)), ("newer", LL(35.0800, -80.8100)),
                };
                { var w = CityMeshes.Build(map, trims, proc, Mathf.FloorToInt(map.uptown.x / CityMeshes.TileSize), Mathf.FloorToInt(map.uptown.y / CityMeshes.TileSize)); Kill(w, meshFields); }
                var hashes = new StringBuilder();
                foreach (var (name, c) in rings)
                {
                    int cx = Mathf.FloorToInt(c.x / CityMeshes.TileSize), cz = Mathf.FloorToInt(c.y / CityMeshes.TileSize);
                    double ms = 0, msMax = 0; long all = 0, bld = 0, bldV = 0; int subs = 0;
                    ulong tileHash = 1469598103934665603UL;
                    for (int pass = 0; pass < 2; pass++)
                    {
                        ms = 0; msMax = 0; all = 0; bld = 0; bldV = 0; subs = 0;
                        for (int dz = -1; dz <= 1; dz++)
                            for (int dx = -1; dx <= 1; dx++)
                            {
                                var t0 = System.Diagnostics.Stopwatch.StartNew();
                                var tm = CityMeshes.Build(map, trims, proc, cx + dx, cz + dz);
                                double e = t0.Elapsed.TotalMilliseconds; ms += e; if (e > msMax) msMax = e;
                                foreach (var f in meshFields)
                                {
                                    var m = f.GetValue(tm) as Mesh; if (m == null) continue;
                                    long t = 0; for (int s = 0; s < m.subMeshCount; s++) t += (long)m.GetIndexCount(s) / 3;
                                    all += t;
                                    if (f.Name == "buildings") { bld += t; bldV += m.vertexCount; subs += m.subMeshCount; }
                                    if (pass == 1) Hash(ref tileHash, m);
                                }
                                ulong propHash = 1469598103934665603UL;
                                if (pass == 1) HashProps(ref propHash, tm.props);
                                if (pass == 1) hashes.AppendLine($"  tile {cx + dx},{cz + dz} {tileHash:X16} props {(tm.props != null ? tm.props.Count : 0)} {propHash:X16}");
                                tileHash = 1469598103934665603UL;
                                Kill(tm, meshFields);
                            }
                    }
                    sb.AppendLine(string.Format(I, "RING {0} tile {1},{2}: build {3:0} ms a tile (max {4:0}); triangles a tile {5:0}; buildings mesh {6:0} tris {7:0} verts {8:0.0} submeshes a tile",
                        name, cx, cz, ms / 9, msMax, all / 9.0, bld / 9.0, bldV / 9.0, subs / 9.0));
                }
                sb.Append("TILE HASHES (every mesh of the tile: positions, UVs, colours, each submesh's triangles)\n").Append(hashes);
                sb.AppendLine($"SB3 {CityMeshes.SmallBldg3On}: pack-house lots drawn {CityMeshes.Sb3PropHouses}, wings {CityMeshes.Sb3Wings}, storefronts {CityMeshes.Sb3Storefronts}; brick {CityMeshes.SmallBldg2BrickOn}");
                sb.AppendLine("SB10 " + CityMeshes.Sb10Counts + "; " + CityMeshes.Sb10LotCounts); { CityMeshes.Sb12BakeCheck(9, out string lots12); sb.AppendLine("SB12 " + lots12 + " (all builds of this process)"); } sb.AppendLine("SB13 " + CityMeshes.LgCounts + "; " + CityBuildings.FrontageReport); sb.AppendLine($"SB4 models {CityPropKit.BldgLoaded} of {CityPropKit.BldgKinds}: {CityMeshes.Sb4Counts} (all builds of this process)");
            sb.AppendLine($"windows {CityMeshes.Sb2Windows} doors {CityMeshes.Sb2Doors} gutters {CityMeshes.Sb2Gutters} corner walls {CityMeshes.Sb2CornerCount} (all builds of this process)");
            }
            catch (System.Exception ex) { sb.AppendLine("COST FAILED " + ex); }
            File.WriteAllText(Path.Combine(dir, $"sb2_cost_{tag}.txt"), sb.ToString());
            Debug.Log("[SmallBldg2]\n" + sb);
            System.Environment.SetEnvironmentVariable("PSX_HM_KIT", "0");
            if (System.Environment.GetEnvironmentVariable("PSX_SB2_COSTONLY") == "1") return;
            CityRefSpots.RunHouseMix();
        }

        static ulong hh;
        static void Mix(long v) { for (int b = 0; b < 8; b++) { hh ^= (ulong)((v >> (8 * b)) & 0xFF); hh *= 1099511628211UL; } }
        static void Hash(ref ulong h, Mesh m)
        {
            hh = h;
            long F(float f) => System.BitConverter.SingleToInt32Bits(f);
            var vs = m.vertices; Mix(vs.Length); foreach (var v in vs) { Mix(F(v.x)); Mix(F(v.y)); Mix(F(v.z)); }
            foreach (var u in m.uv) { Mix(F(u.x)); Mix(F(u.y)); }
            foreach (var c in m.colors32) Mix(c.r | c.g << 8 | c.b << 16 | c.a << 24);
            Mix(m.subMeshCount);
            for (int s = 0; s < m.subMeshCount; s++) { var t = m.GetTriangles(s); Mix(t.Length); foreach (var i in t) Mix(i); }
            h = hh;
        }

        /// <summary>The tile's prop placements in its hash too (a building piece is not in any mesh).</summary>
        static void HashProps(ref ulong h, System.Collections.Generic.List<CityPropKit.Placement> l)
        {
            if (l == null || l.Count == 0) return;
            hh = h;
            long F(float f) => System.BitConverter.SingleToInt32Bits(f);
            foreach (var q in l) { Mix(q.kind); Mix(F(q.pos.x)); Mix(F(q.pos.y)); Mix(F(q.pos.z)); Mix(F(q.yaw)); Mix(F(q.length)); Mix(q.flags); }
            h = hh;
        }

        static void Kill(CityMeshes.TileMeshes tm, System.Reflection.FieldInfo[] fields)
        {
            foreach (var f in fields) { var m = f.GetValue(tm) as Mesh; if (m != null) Object.DestroyImmediate(m); }
        }
    }
}
