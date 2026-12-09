using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;
using PSXRacing.City;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// CITY SANITY, BARRIERS / WALLS / RAILS (round B of the city roads 12-08; the owner on PC108's Uptown Loop:
    /// "wavy lines on merging highways with a random 1ft chunk of median missing"). AS BUILT: every piece is
    /// read back from the tile's drawn barrier mesh (TileMeshes.barriers: each piece's top quad, its faces and
    /// end caps, by position and texture mapping) and the W-beam pieces the tile hands the furniture
    /// (TileMeshes.wbeams) - never from the rule that asked for them. The concrete gate's record
    /// (CityMeshes.concreteLog) only NAMES a piece (its rule, road and side) for the lists.
    ///
    ///   M1  GAPS in a line that continues: two piece ends that face each other (each the other's nearest end
    ///       ahead, within 5 m, headings within 40 degrees, tops within 2 m) whose end faces stand 0.02 m to 5 m
    ///       apart in plan. Bands: 0.1 m, 0.3 m (the owner's "1 ft"), 1 m.
    ///   M2  STEPS at such a joint: the two pieces' faces more than 0.05 m apart sideways (the larger of the
    ///       left-face and right-face offsets), or their tops more than 0.05 m apart in height. Like to like
    ///       only (concrete to concrete, steel to steel); a W-beam tied to a parapet is counted apart (M2w).
    ///   M3  CROSSINGS: (a) two pieces whose centre lines cross away from their ends, at overlapping heights;
    ///       (b) one piece running 0.5 m or more inside another's footprint (a double wall); (c) a piece with
    ///       1 m or more of its length inside the travelled lanes of a drawn road at its own level.
    ///   M4  RAILS IN THE AIR, OR TOO SHORT: (a) a piece's foot more than 0.15 m over the highest drawn
    ///       surface under it (ground, roads, kerb faces and structure meshes of its tile) along half its
    ///       length or more - both faces for a piece on the ground, its traffic face on a deck; a W-beam whose
    ///       top stands more than 1.1 m over the surface; (b) a run (pieces joined end to end) under 30 m with
    ///       both ends free: under 10 m counted apart.
    ///   M5  THINGS ON OR THROUGH A STRUCTURE: a billboard or business sign whose post stands on a bridge deck;
    ///       any gantry leg or billboard post that runs up through a deck; a gantry or billboard
    ///       whose post or span stands inside a building.
    ///
    /// THE READINGS THAT CHANGED IN THE ROUND (each line prints the first reading's count beside the second):
    ///   M3b the first reading took every pair with 0.5 m of one piece inside the other. Counted apart since:
    ///       a W-beam bolted along the concrete it leads into (the transition, by design), a split leg's foot
    ///       built inside its own carriageway's Jersey, and two pieces that start at one point and part (M3v).
    ///   M4a the first reading took either face of every piece off a deck. A RAIL is a closed solid that stands
    ///       out over the edge that carries it (a deck's, a retaining face's): the second reading takes its
    ///       traffic face only; an open-bottomed piece (a Jersey, a wall) still by either face.
    ///   M5d (added) a ground-legged overhead sign within 60 m past an overpass over its own road, or 8 m before
    ///       one: nothing stands through the bridge, but from the roads round it the legs read as through the
    ///       deck and the truss as on it (the sweep's u08450), and a driver cannot read it behind the bridge.
    ///
    ///   -executeMethod PSXRacing.EditorTools.CitySanity.RunBarriers
    /// PSX_SANITY_OUT: the folder (default city_sanity beside Assets); PSX_SANITY_TAG: the files' suffix.
    /// PSX_SANITY_BAR_MODE: collect (build the tiles, write the pieces), judge (read every part's pieces of
    /// this tag, judge), all (default: both). PSX_SANITY_BAR_PART "k/N": the k-th of N shares of the tiles
    /// (a whole-city run in parts that merge). PSX_SANITY_BAR_BOX "x0,z0,x1,z1": only the tiles touching the box.
    /// PSX_SANITY_BAR_SPOT "x,z,r;...": every piece and joint within r of each spot, as text.
    /// PSX_SANITY_BAR_BLD=1: build the tiles with the buildings (default: without, as the line gate does).
    /// PSX_SANITY_BAR_SIGNS=0: no M5.
    /// </summary>
    public static partial class CitySanity
    {
        static readonly CultureInfo BrI = CultureInfo.InvariantCulture;
        const float BrGapMin = 0.02f, BrGapMax = 5f, BrStep = 0.05f, BrJoinCos = 0.766f, BrJoinSideMax = 4.5f, BrJoinDy = 2f;
        const float BrEndClear = 0.35f, BrAirM = 0.15f, BrShortM = 30f, BrVeryShortM = 10f;
        const byte BrJersey = 0, BrRail = 1, BrUnion = 2, BrLeg = 3, BrInset = 4, BrWBeam = 7, BrOther = 8;
        static readonly string[] BrKindNames = { "jersey", "rail", "union-jersey", "union-leg", "inset-jersey", "?", "?", "w-beam", "other" };

        sealed class BrP
        {
            public int tx, tz; public byte kind; public string rule = ""; public int edge = -1, side; public bool elev, hold;
            /// <summary>The top's four corners, world: the traffic-side (texture u 0.45) and outer (u 0.5) corner at each end.</summary>
            public Vector3 i0, o0, i1, o1;
            /// <summary>The faces' feet under those corners (NaN: no face drawn there).</summary>
            public float fi0 = float.NaN, fi1 = float.NaN, fo0 = float.NaN, fo1 = float.NaN;
            public bool cap0, cap1;
            /// <summary>M4a: the foot over the drawn surface (NaN: not sampled); it stands on a deck.</summary>
            public float air = float.NaN; public bool onDeck;
            /// <summary>M4a's two readings: the traffic face's foot and the outer face's over the drawn surface under each (NaN: not read).</summary>
            public float airIn = float.NaN, airOut = float.NaN;
            /// <summary>M3c: metres of it inside a drawn road's lanes, whose, and whether that is a two-way ribbon's centre.</summary>
            public float laneM; public int laneEdge = -1; public bool laneCentre;
            // judged
            public int run = -1; public int joint0 = -1, joint1 = -1; public bool tee0, tee1;
            public Vector3 C0 => (i0 + o0) * 0.5f;
            public Vector3 C1 => (i1 + o1) * 0.5f;
            public Vector3 C(int end) => end == 0 ? C0 : C1;
            public Vector3 In(int end) => end == 0 ? i0 : i1;
            public Vector3 Out(int end) => end == 0 ? o0 : o1;
            public float Len => Vector2.Distance(BrXZ(C0), BrXZ(C1));
            public float Top(int end) => end == 0 ? Mathf.Max(i0.y, o0.y) : Mathf.Max(i1.y, o1.y);
            public float Foot(int end)
            {
                float a = end == 0 ? fi0 : fi1, b = end == 0 ? fo0 : fo1;
                if (float.IsNaN(a)) return float.IsNaN(b) ? Top(end) - 0.9f : b;
                return float.IsNaN(b) ? a : Mathf.Max(a, b);   // the higher foot: what it stands on
            }
            public bool Steel => kind == BrWBeam;
        }

        struct BrJoint { public int p, pe, q, qe; public float gap, side, rise, fwd; public bool like; }

        static Vector2 BrXZ(Vector3 v) => new Vector2(v.x, v.z);
        static long BrKey(float x, float z, float cell) => ((long)Mathf.FloorToInt(x / cell) << 32) ^ (uint)Mathf.FloorToInt(z / cell);
        static float BrCross(Vector2 a, Vector2 b) => a.x * b.y - a.y * b.x;

        static string BrDir()
        {
            string dir = Environment.GetEnvironmentVariable("PSX_SANITY_OUT");
            if (string.IsNullOrEmpty(dir)) dir = Path.Combine(Directory.GetParent(Application.dataPath).FullName, "city_sanity");
            Directory.CreateDirectory(dir);
            return dir;
        }

        public static void RunBarriers()
        {
            int code = 0;
            try { PartBarriers(); }
            catch (Exception ex) { Debug.LogError("[CitySanity] barriers FAILED: " + ex); code = 1; }
            if (Application.isBatchMode) EditorApplication.Exit(code);
        }

        public static void PartBarriers()
        {
            string dir = BrDir();
            string tag = Environment.GetEnvironmentVariable("PSX_SANITY_TAG");
            if (string.IsNullOrEmpty(tag)) tag = "run";
            string mode = Environment.GetEnvironmentVariable("PSX_SANITY_BAR_MODE");
            if (string.IsNullOrEmpty(mode)) mode = "all";
            var clock = System.Diagnostics.Stopwatch.StartNew();
            var map = CityMap.Get();
            if (map == null) throw new Exception("charlotte_city.bytes missing");
            var trims = CityMeshes.NodeTrims(map);
            var log = new StringBuilder();
            log.AppendLine($"CITY SANITY - BARRIERS, WALLS AND RAILS ({DateTime.Now:yyyy-MM-dd HH:mm}, tag {tag}, mode {mode}): PSX_CITY_BARFIX={Environment.GetEnvironmentVariable("PSX_CITY_BARFIX") ?? "(unset)"} (BarFixOn {CityMeshes.BarFixOn}); graph hash {map.graphHash:x8}; map + trims {clock.ElapsedMilliseconds} ms");
            var pieces = new List<BrP>(1 << 16);
            var built = new HashSet<long>();
            bool whole = true;
            if (mode != "judge") whole = BrCollect(map, trims, dir, tag, pieces, built, log);
            if (mode != "collect")
            {
                if (mode == "judge")
                {
                    whole = BrRead(dir, tag, pieces, built, log);
                    // (no tile was built in this process: one build sets up what the probes read - the section caches, the fans)
                    float T0 = CityMeshes.TileSize;
                    var warm = CityMeshes.Build(map, trims, new Dictionary<long, List<CityBuildings.B>>(), Mathf.FloorToInt(map.uptown.x / T0), Mathf.FloorToInt(map.uptown.y / T0));
                    if (warm != null)
                        foreach (var m in new[] { warm.ground, warm.roads, warm.barriers, warm.kerbs, warm.water, warm.banks, warm.buildings, warm.buildingCollider, warm.lampPosts, warm.guardrails, warm.structure, warm.medianPlants, warm.noiseWalls, warm.rail })
                            if (m != null) UnityEngine.Object.DestroyImmediate(m);
                }
                BrJudge(map, trims, dir, tag, pieces, built, whole, log);
            }
            File.WriteAllText(Path.Combine(dir, "sanity_barriers_" + tag + (mode == "collect" ? "_collect" + BrPartSuffix() : "") + ".txt"), log.ToString());
            foreach (var ln in log.ToString().Split('\n'))
                if (ln.StartsWith("SANITY ")) Line(ln.TrimEnd('\r'));
            Line($"  (barriers: the cases in {Path.Combine(dir, "sanity_M_" + tag + ".csv")}; the full report sanity_barriers_{tag}.txt)");
        }

        static string BrPartSuffix()
        {
            string part = Environment.GetEnvironmentVariable("PSX_SANITY_BAR_PART");
            return string.IsNullOrEmpty(part) ? "" : "_" + part.Replace("/", "of");
        }

        // ------------------------------------------------------------------ the tiles
        static bool BrCollect(CityMap map, CityMeshes.Trims trims, string dir, string tag, List<BrP> pieces, HashSet<long> built, StringBuilder log)
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            float T = CityMeshes.TileSize;
            string box = Environment.GetEnvironmentVariable("PSX_SANITY_BAR_BOX");
            float bx0 = float.MinValue, bz0 = float.MinValue, bx1 = float.MaxValue, bz1 = float.MaxValue;
            if (!string.IsNullOrWhiteSpace(box))
            {
                var q = box.Split(',');
                bx0 = float.Parse(q[0], BrI); bz0 = float.Parse(q[1], BrI); bx1 = float.Parse(q[2], BrI); bz1 = float.Parse(q[3], BrI);
            }
            // every road tile, as the line gate lists them
            var seen = new HashSet<long>(); var tiles = new List<(int tx, int tz)>();
            foreach (var e in map.edges)
            {
                float rr = e.HalfMax + 1f;
                for (float s = 0f; ; s += 2f)
                {
                    var p = e.PointAt(Mathf.Min(s, e.length));
                    if (p.x >= bx0 && p.x <= bx1 && p.y >= bz0 && p.y <= bz1)
                    {
                        int x0 = Mathf.FloorToInt((p.x - rr) / T), x1 = Mathf.FloorToInt((p.x + rr) / T), z0 = Mathf.FloorToInt((p.y - rr) / T), z1 = Mathf.FloorToInt((p.y + rr) / T);
                        for (int tx = x0; tx <= x1; tx++) for (int tz = z0; tz <= z1; tz++) if (seen.Add(((long)tx << 32) ^ (uint)tz)) tiles.Add((tx, tz));
                    }
                    if (s >= e.length) break;
                }
            }
            tiles.Sort((a, b) => a.tz != b.tz ? a.tz.CompareTo(b.tz) : a.tx.CompareTo(b.tx));
            int all = tiles.Count;
            bool whole = string.IsNullOrWhiteSpace(box);
            string part = Environment.GetEnvironmentVariable("PSX_SANITY_BAR_PART");
            int pk = 0, pn = 1;
            if (!string.IsNullOrWhiteSpace(part))
            {
                var q = part.Split('/');
                pk = int.Parse(q[0], BrI); pn = Mathf.Max(1, int.Parse(q[1], BrI));
                var mine = new List<(int, int)>();
                for (int i = 0; i < tiles.Count; i++) if (i % pn == pk) mine.Add(tiles[i]);
                tiles = mine;
            }
            bool withBld = Environment.GetEnvironmentVariable("PSX_SANITY_BAR_BLD") == "1";
            var bld = withBld ? CityBuildings.Precompute(map) : new Dictionary<long, List<CityBuildings.B>>();
            log.AppendLine($"  tiles: {tiles.Count} of {all} road tiles{(whole ? " (the whole city)" : $" (PSX_SANITY_BAR_BOX '{box}')")}{(pn > 1 ? $", part {pk} of {pn}" : "")}; built {(withBld ? "WITH" : "without")} the buildings");

            var tileRows = new StringBuilder("tx\ttz\tms\tbarrier_tris\tpieces\twbeams\n");
            var logWas = CityMeshes.concreteLog;
            CityMeshes.concreteLog = new List<CityMeshes.ConcretePiece>(4096);
            long barTris = 0; double buildMs = 0, readMs = 0; int n = 0, unknownQuads = 0, unnamed = 0;
            CityMeshes.BarWeldsAll = CityMeshes.BarBridgesAll = CityMeshes.BarRaisedAll = CityMeshes.BarLeftAll = CityMeshes.BarBeamWeldsAll = CityMeshes.BarWedgesAll = CityMeshes.BarWeldTiles = 0;
            CityMeshes.BarWeldMsAll = CityMeshes.BarWeldMsMax = 0;
            var tilePieces = new List<BrP>(1024);
            try
            {
                foreach (var (tx, tz) in tiles)
                {
                    CityMeshes.concreteLog.Clear();
                    double t0 = clock.Elapsed.TotalMilliseconds;
                    var tm = CityMeshes.Build(map, trims, bld, tx, tz);
                    double t1 = clock.Elapsed.TotalMilliseconds;
                    buildMs += t1 - t0;
                    built.Add(((long)tx << 32) ^ (uint)tz);
                    n++;
                    if (tm == null) { tileRows.AppendLine(string.Format(BrI, "{0}\t{1}\t{2:0}\t0\t0\t0", tx, tz, t1 - t0)); continue; }
                    tilePieces.Clear();
                    int tris = 0;
                    if (tm.barriers != null) { tris = BrTris(tm.barriers); unknownQuads += BrPiecesOf(tm.barriers, tm.origin, tx, tz, tilePieces); }
                    int wb = 0;
                    foreach (var w in tm.wbeams)
                    {
                        // the beam: its face line a-b (its front), a quarter metre of steel and posts behind it
                        var oa = new Vector3(w.outA.x, 0f, w.outA.y) * 0.25f; var ob = new Vector3(w.outB.x, 0f, w.outB.y) * 0.25f;
                        var p = new BrP { tx = tx, tz = tz, kind = BrWBeam, rule = "w-beam" };
                        p.i0 = new Vector3(w.a.x, w.topA, w.a.z) + tm.origin; p.o0 = p.i0 + oa;
                        p.i1 = new Vector3(w.b.x, w.topB, w.b.z) + tm.origin; p.o1 = p.i1 + ob;
                        p.fi0 = p.fo0 = w.botA + tm.origin.y; p.fi1 = p.fo1 = w.botB + tm.origin.y;
                        tilePieces.Add(p); wb++;
                    }
                    unnamed += BrName(tilePieces);
                    BrProbe(map, trims, tm, tx, tz, tilePieces);
                    pieces.AddRange(tilePieces);
                    barTris += tris;
                    tileRows.AppendLine(string.Format(BrI, "{0}\t{1}\t{2:0}\t{3}\t{4}\t{5}", tx, tz, t1 - t0, tris, tilePieces.Count - wb, wb));
                    foreach (var m in new[] { tm.ground, tm.roads, tm.barriers, tm.kerbs, tm.water, tm.banks, tm.buildings, tm.buildingCollider, tm.lampPosts, tm.guardrails, tm.structure, tm.medianPlants, tm.noiseWalls, tm.rail })
                        if (m != null) UnityEngine.Object.DestroyImmediate(m);
                    readMs += clock.Elapsed.TotalMilliseconds - t1;
                    if (n % 500 == 0) Debug.Log($"[CitySanity] barriers {n} of {tiles.Count} tiles, {clock.Elapsed.TotalSeconds:0} s, {pieces.Count} pieces");
                }
            }
            finally { CityMeshes.concreteLog = logWas; }
            log.AppendLine(string.Format(BrI, "  COST {0} tiles built in {1:0.0} s ({2:0.0} ms a tile; reading them {3:0.0} s more); barrier mesh triangles {4}; pieces {5} ({6} not named by the gate's record; {7} barrier-mesh top quads of an unknown layout)",
                n, buildMs / 1000.0, n > 0 ? buildMs / n : 0, readMs / 1000.0, barTris, pieces.Count, unnamed, unknownQuads));
            log.AppendLine(string.Format(BrI, "  THE FIX on these tiles (BarFixOn {0}): joints welded {1}, bridged {2}, turned-down ends raised {3}, joints left as they were {4}; W-beam joints welded {5}; noses drawn as one wedge {6}; the weld's own time {7:0.0} ms a tile ({8:0.0} ms the slowest tile, {9:0.0} s in all)",
                CityMeshes.BarFixOn, CityMeshes.BarWeldsAll, CityMeshes.BarBridgesAll, CityMeshes.BarRaisedAll, CityMeshes.BarLeftAll, CityMeshes.BarBeamWeldsAll, CityMeshes.BarWedgesAll,
                CityMeshes.BarWeldTiles > 0 ? CityMeshes.BarWeldMsAll / CityMeshes.BarWeldTiles : 0, CityMeshes.BarWeldMsMax, CityMeshes.BarWeldMsAll / 1000.0));
            string suffix = BrPartSuffix();
            File.WriteAllText(Path.Combine(dir, "bar_tiles_" + tag + suffix + ".tsv"), tileRows.ToString());
            BrWrite(Path.Combine(dir, "bar_pieces_" + tag + suffix + ".tsv"), pieces, whole);
            return whole;
        }

        static int BrTris(Mesh m)
        {
            long n = 0;
            for (int s = 0; s < m.subMeshCount; s++) n += (long)m.GetIndexCount(s) / 3;
            return (int)n;
        }

        // ------------------------------------------------------------------ the mesh, read back
        static readonly Dictionary<(long, long), (float ya, float yb, long ka)> brFaces = new Dictionary<(long, long), (float, float, long)>();

        static long BrVKey(Vector3 v) =>
            ((long)(Mathf.RoundToInt(v.x * 500f) & 0x1FFFFF) << 42) | ((long)(Mathf.RoundToInt(v.y * 500f) & 0x1FFFFF) << 21) | (long)(Mathf.RoundToInt(v.z * 500f) & 0x1FFFFF);

        static (long, long) BrEdgeKey(Vector3 a, Vector3 b)
        {
            long ka = BrVKey(a), kb = BrVKey(b);
            return ka <= kb ? (ka, kb) : (kb, ka);
        }

        /// <summary>The pieces of a barrier mesh (tile-local) into <paramref name="into"/>, world space. A piece is one
        /// TOP quad (facing up, its texture u 0.45 on the traffic side and 0.5 on the outer side, v along it: every
        /// writer of the barrier bucket maps its top so); its feet and end caps are the vertical quads hanging from
        /// the top's four edges. Returns the quads facing up that are mapped otherwise (not read as pieces).</summary>
        static int BrPiecesOf(Mesh mesh, Vector3 origin, int tx, int tz, List<BrP> into)
        {
            var V = mesh.vertices; var U = mesh.uv; var T = mesh.triangles;
            brFaces.Clear();
            int odd = 0;
            // 1: every vertical quad, by its upper edge
            for (int t = 0; t + 5 < T.Length;)
            {
                int i = T[t];
                if (!(T[t + 1] == i + 2 && T[t + 2] == i + 1 && T[t + 3] == i && T[t + 4] == i + 3 && T[t + 5] == i + 2)) { t += 3; continue; }
                t += 6;
                Vector3 a = V[i], b = V[i + 1], c = V[i + 2], d = V[i + 3];
                var n = Vector3.Cross(c - a, b - a);
                float nm = n.magnitude;
                if (nm < 1e-7f || Mathf.Abs(n.y / nm) > 0.35f) continue;
                // two plan-coincident pairs: (a, b) and (c, d), or (a, d) and (b, c)
                Vector3 lo0, hi0, lo1, hi1;
                if (BrSameXZ(a, b) && BrSameXZ(c, d)) { lo0 = a.y <= b.y ? a : b; hi0 = a.y <= b.y ? b : a; lo1 = c.y <= d.y ? c : d; hi1 = c.y <= d.y ? d : c; }
                else if (BrSameXZ(a, d) && BrSameXZ(b, c)) { lo0 = a.y <= d.y ? a : d; hi0 = a.y <= d.y ? d : a; lo1 = b.y <= c.y ? b : c; hi1 = b.y <= c.y ? c : b; }
                else continue;
                var key = BrEdgeKey(hi0, hi1);
                long k0 = BrVKey(hi0);
                // (the deeper face wins where two hang from one edge)
                if (!brFaces.TryGetValue(key, out var was) || Mathf.Min(lo0.y, lo1.y) < Mathf.Min(was.ya, was.yb))
                    brFaces[key] = (lo0.y, lo1.y, k0);
            }
            // 2: every top quad
            for (int t = 0; t + 5 < T.Length;)
            {
                int i = T[t];
                if (!(T[t + 1] == i + 2 && T[t + 2] == i + 1 && T[t + 3] == i && T[t + 4] == i + 3 && T[t + 5] == i + 2)) { t += 3; continue; }
                t += 6;
                Vector3 a = V[i], b = V[i + 1], c = V[i + 2], d = V[i + 3];
                var n = Vector3.Cross(c - a, b - a);
                float nm = n.magnitude;
                if (nm < 1e-7f || n.y / nm < 0.7f) continue;
                int inner = 0, outer = 0;
                for (int k = 0; k < 4; k++)
                {
                    float u = U[i + k].x;
                    if (Mathf.Abs(u - 0.45f) < 0.002f) inner |= 1 << k;
                    else if (Mathf.Abs(u - 0.5f) < 0.002f) outer |= 1 << k;
                }
                // the traffic-side edge: two neighbouring corners with u 0.45
                int k0 = -1;
                for (int k = 0; k < 4; k++)
                    if ((inner & (1 << k)) != 0 && (inner & (1 << ((k + 1) & 3))) != 0 && (outer & (1 << ((k + 2) & 3))) != 0 && (outer & (1 << ((k + 3) & 3))) != 0) { k0 = k; break; }
                if (k0 < 0) { odd++; continue; }
                Vector3 I0 = V[i + k0], I1 = V[i + ((k0 + 1) & 3)], O1 = V[i + ((k0 + 2) & 3)], O0 = V[i + ((k0 + 3) & 3)];
                var p = new BrP { tx = tx, tz = tz, kind = BrOther };
                p.i0 = I0 + origin; p.i1 = I1 + origin; p.o0 = O0 + origin; p.o1 = O1 + origin;
                if (brFaces.TryGetValue(BrEdgeKey(I0, I1), out var fi)) { bool fwd = fi.ka == BrVKey(I0); p.fi0 = (fwd ? fi.ya : fi.yb) + origin.y; p.fi1 = (fwd ? fi.yb : fi.ya) + origin.y; }
                if (brFaces.TryGetValue(BrEdgeKey(O0, O1), out var fo)) { bool fwd = fo.ka == BrVKey(O0); p.fo0 = (fwd ? fo.ya : fo.yb) + origin.y; p.fo1 = (fwd ? fo.yb : fo.ya) + origin.y; }
                p.cap0 = brFaces.ContainsKey(BrEdgeKey(I0, O0));
                p.cap1 = brFaces.ContainsKey(BrEdgeKey(I1, O1));
                float w = 0.5f * (Vector2.Distance(BrXZ(I0), BrXZ(O0)) + Vector2.Distance(BrXZ(I1), BrXZ(O1)));
                p.kind = Mathf.Abs(w - (CityMeshes.RailW + CityMeshes.RailOverhangM)) < 0.03f ? BrRail : Mathf.Abs(w - CityMeshes.BarrierW) < 0.03f ? BrJersey : BrOther;
                into.Add(p);
            }
            return odd;
        }

        static bool BrSameXZ(Vector3 a, Vector3 b) => Mathf.Abs(a.x - b.x) < 0.002f && Mathf.Abs(a.z - b.z) < 0.002f;

        /// <summary>Names the tile's mesh pieces from the gate's record of what it let through (rule, road, side):
        /// the record whose centre line ends within 0.15 m of the piece's. Returns the pieces left unnamed.</summary>
        static int BrName(List<BrP> tilePieces)
        {
            var logp = CityMeshes.concreteLog;
            if (logp == null) return 0;
            var grid = new Dictionary<long, List<int>>();
            for (int i = 0; i < logp.Count; i++)
            {
                var r = logp[i];
                if ((r.stage != 1 && r.stage != 2) || r.kind > CityMeshes.ConKind.InsetJersey) continue;
                var m = (r.a + r.b) * 0.5f;
                long k = BrKey(m.x, m.z, 1f);
                if (!grid.TryGetValue(k, out var l)) grid[k] = l = new List<int>(4);
                l.Add(i);
            }
            int unnamed = 0;
            foreach (var p in tilePieces)
            {
                if (p.kind == BrWBeam) continue;
                var m = (p.C0 + p.C1) * 0.5f; Vector2 c0 = BrXZ(p.C0), c1 = BrXZ(p.C1);
                int best = -1; float bd = 1.2f;   // (both ends' distances together: a welded end has moved up to 0.45 m)
                for (int dx = -1; dx <= 1; dx++)
                    for (int dz = -1; dz <= 1; dz++)
                    {
                        if (!grid.TryGetValue(BrKey(m.x + dx, m.z + dz, 1f), out var l)) continue;
                        foreach (int i in l)
                        {
                            var r = logp[i];
                            Vector2 a = BrXZ(r.a), b = BrXZ(r.b);
                            float d = Mathf.Min(Vector2.Distance(a, c0) + Vector2.Distance(b, c1), Vector2.Distance(a, c1) + Vector2.Distance(b, c0));
                            if (d < bd) { bd = d; best = i; }
                        }
                    }
                if (best < 0) { unnamed++; continue; }
                var hit = logp[best];
                p.rule = hit.rule ?? ""; p.edge = hit.edge; p.side = hit.side; p.elev = hit.elev; p.hold = hit.hold;
                p.kind = hit.kind == CityMeshes.ConKind.Jersey ? BrJersey : hit.kind == CityMeshes.ConKind.Rail ? BrRail : hit.kind == CityMeshes.ConKind.UnionJersey ? BrUnion
                       : hit.kind == CityMeshes.ConKind.UnionLeg ? BrLeg : BrInset;
            }
            return unnamed;
        }

        // ------------------------------------------------------------------ a tile's probes: the drawn surface under each piece, the lanes it stands in
        static readonly List<CityMeshes.BarPave> brPave = new List<CityMeshes.BarPave>(8);
        struct BrSample { public int piece; public byte face, k; public float x, z, foot, limit, best; }

        static void BrProbe(CityMap map, CityMeshes.Trims trims, CityMeshes.TileMeshes tm, int tx, int tz, List<BrP> tilePieces)
        {
            if (tilePieces.Count == 0) return;
            // ---- M3c: the lanes, and whether it stands on a deck (the ribbons as this tile build drew them)
            foreach (var p in tilePieces)
            {
                float len = p.Len;
                Vector2 c0 = BrXZ(p.C0), c1 = BrXZ(p.C1);
                var dir = len > 1e-4f ? (c1 - c0) / len : Vector2.right;
                int steps = Mathf.Clamp(Mathf.CeilToInt(len / 0.5f), 2, 40);
                float inLane = 0f; int centre = 0, hits = 0;
                for (int k = 0; k < steps; k++)
                {
                    float t = (k + 0.5f) / steps;
                    var q = Vector2.Lerp(c0, c1, t);
                    float foot = Mathf.Lerp(p.Foot(0), p.Foot(1), t);
                    CityMeshes.BarPaveLevels(map, trims, q, brPave);
                    bool lane = false;
                    foreach (var pv in brPave)
                    {
                        if (Mathf.Abs(pv.y - foot) > 0.75f) continue;
                        if (pv.deck && k == steps / 2) p.onDeck = true;
                        if (!pv.InLanes(0.3f)) continue;
                        lane = true; p.laneEdge = pv.who;
                        // a two-way ribbon's own centre, the piece along the road: a median barrier where the map has one line
                        if (!pv.oneway && Mathf.Abs(pv.dL - pv.dR) < 1.6f && Mathf.Abs(Vector2.Dot(dir, pv.along)) > 0.8f) centre++;
                    }
                    if (lane) { inLane += len / steps; hits++; }
                }
                p.laneM = inLane; p.laneCentre = hits > 0 && centre * 2 >= hits;
                if (!p.onDeck)
                {
                    // (a deck rail stands at the ribbon's edge: just inside its traffic face)
                    var mid = Vector2.Lerp(BrXZ(p.i0), BrXZ(p.i1), 0.5f);
                    var inw = (mid - Vector2.Lerp(BrXZ(p.o0), BrXZ(p.o1), 0.5f)).normalized;
                    CityMeshes.BarPaveLevels(map, trims, mid + inw * 0.25f, brPave);
                    float foot = 0.5f * (p.Foot(0) + p.Foot(1));
                    foreach (var pv in brPave) if (pv.deck && Mathf.Abs(pv.y - foot) <= 0.75f) p.onDeck = true;
                }
            }
            // ---- M4a: the highest drawn surface under each face's foot
            var samples = new List<BrSample>(tilePieces.Count * 6);
            var org = tm.origin;
            for (int pi = 0; pi < tilePieces.Count; pi++)
            {
                var p = tilePieces[pi];
                Vector2 mi = Vector2.Lerp(BrXZ(p.i0), BrXZ(p.i1), 0.5f), mo = Vector2.Lerp(BrXZ(p.o0), BrXZ(p.o1), 0.5f);
                var outw = mo - mi;
                if (outw.sqrMagnitude < 1e-6f) continue;
                outw.Normalize();
                for (byte face = 0; face < 2; face++)
                {
                    if (p.kind == BrWBeam && face == 1) continue;
                    float f0 = face == 0 ? p.fi0 : p.fo0, f1 = face == 0 ? p.fi1 : p.fo1;
                    if (float.IsNaN(f0) || float.IsNaN(f1)) continue;
                    Vector3 a = face == 0 ? p.i0 : p.o0, b = face == 0 ? p.i1 : p.o1;
                    var off = outw * (face == 0 ? -0.03f : 0.03f);
                    for (byte k = 0; k < 3; k++)
                    {
                        float t = k == 0 ? 0.15f : k == 1 ? 0.5f : 0.85f;
                        var q = Vector3.Lerp(a, b, t);
                        samples.Add(new BrSample { piece = pi, face = face, k = k, x = q.x + off.x - org.x, z = q.z + off.y - org.z, foot = Mathf.Lerp(f0, f1, t) - org.y, limit = q.y - org.y + 0.05f, best = float.NegativeInfinity });
                    }
                }
            }
            if (samples.Count == 0) return;
            const float Cell = 2f;
            var grid = new Dictionary<long, List<int>>(samples.Count);
            for (int i = 0; i < samples.Count; i++)
            {
                long k = BrKey(samples[i].x, samples[i].z, Cell);
                if (!grid.TryGetValue(k, out var l)) grid[k] = l = new List<int>(4);
                l.Add(i);
            }
            foreach (var mesh in new[] { tm.ground, tm.roads, tm.kerbs, tm.structure, tm.banks })
            {
                if (mesh == null) continue;
                var V = mesh.vertices; var T = mesh.triangles;
                for (int t = 0; t + 2 < T.Length; t += 3)
                {
                    Vector3 A = V[T[t]], B = V[T[t + 1]], C = V[T[t + 2]];
                    float x0 = Mathf.Min(A.x, Mathf.Min(B.x, C.x)), x1 = Mathf.Max(A.x, Mathf.Max(B.x, C.x));
                    float z0 = Mathf.Min(A.z, Mathf.Min(B.z, C.z)), z1 = Mathf.Max(A.z, Mathf.Max(B.z, C.z));
                    int cx0 = Mathf.FloorToInt(x0 / Cell), cx1 = Mathf.FloorToInt(x1 / Cell), cz0 = Mathf.FloorToInt(z0 / Cell), cz1 = Mathf.FloorToInt(z1 / Cell);
                    if ((long)(cx1 - cx0 + 1) * (cz1 - cz0 + 1) > 4096) continue;   // (no surface triangle is 128 m across)
                    float det = (B.x - A.x) * (C.z - A.z) - (C.x - A.x) * (B.z - A.z);
                    if (Mathf.Abs(det) < 1e-7f) continue;
                    for (int cx = cx0; cx <= cx1; cx++)
                        for (int cz = cz0; cz <= cz1; cz++)
                        {
                            if (!grid.TryGetValue(((long)cx << 32) ^ (uint)cz, out var l)) continue;
                            foreach (int si in l)
                            {
                                var s = samples[si];
                                float u = ((s.x - A.x) * (C.z - A.z) - (C.x - A.x) * (s.z - A.z)) / det;
                                float v = ((B.x - A.x) * (s.z - A.z) - (s.x - A.x) * (B.z - A.z)) / det;
                                if (u < -1e-4f || v < -1e-4f || u + v > 1.0001f) continue;
                                float y = A.y + u * (B.y - A.y) + v * (C.y - A.y);
                                if (y > s.limit || y <= s.best) continue;
                                s.best = y; samples[si] = s;
                            }
                        }
                }
            }
            // a piece's reading: on each face, the gap at least two of its three samples reach
            float T2 = CityMeshes.TileSize;
            var g = new float[2, 3];
            int at = 0;
            while (at < samples.Count)
            {
                int pi = samples[at].piece;
                for (int f = 0; f < 2; f++) for (int k = 0; k < 3; k++) g[f, k] = float.NaN;
                for (; at < samples.Count && samples[at].piece == pi; at++)
                {
                    var s = samples[at];
                    if (float.IsNegativeInfinity(s.best))
                    {
                        // nothing drawn under it: only where this tile owns the ground there
                        bool inside = s.x > 0.5f && s.x < T2 - 0.5f && s.z > 0.5f && s.z < T2 - 0.5f;
                        g[s.face, s.k] = inside ? 99f : float.NaN;
                    }
                    else g[s.face, s.k] = s.foot - s.best;
                }
                var p = tilePieces[pi];
                float gi = BrSecond(g[0, 0], g[0, 1], g[0, 2]), go = BrSecond(g[1, 0], g[1, 1], g[1, 2]);
                p.airIn = gi; p.airOut = go;
                if (p.kind == BrWBeam)
                {
                    // the beam's top over the surface under it (its foot is the beam's underside: 0.31 m of steel)
                    float topOver = float.IsNaN(gi) ? float.NaN : gi + (0.5f * (p.i0.y + p.i1.y) - 0.5f * (p.fi0 + p.fi1));
                    p.air = float.IsNaN(topOver) ? float.NaN : Mathf.Max(0f, topOver - 1.1f + BrAirM);   // over 0.15: its top more than 1.1 m up
                }
                else if (p.onDeck) p.air = gi;
                else p.air = float.IsNaN(gi) ? go : float.IsNaN(go) ? gi : Mathf.Max(gi, go);
            }
        }

        /// <summary>The second largest of three readings (the gap two of them reach); NaN where fewer than two were read.</summary>
        static float BrSecond(float a, float b, float c)
        {
            int n = (float.IsNaN(a) ? 0 : 1) + (float.IsNaN(b) ? 0 : 1) + (float.IsNaN(c) ? 0 : 1);
            if (n < 2) return float.NaN;
            if (n == 2) return float.IsNaN(a) ? Mathf.Min(b, c) : float.IsNaN(b) ? Mathf.Min(a, c) : Mathf.Min(a, b);
            float mx = Mathf.Max(a, Mathf.Max(b, c)), mn = Mathf.Min(a, Mathf.Min(b, c));
            return a + b + c - mx - mn;
        }

        // ------------------------------------------------------------------ the pieces file (a whole-city run in parts)
        static void BrWrite(string path, List<BrP> pieces, bool whole)
        {
            var sb = new StringBuilder(pieces.Count * 200);
            sb.Append("#whole\t").Append(whole ? 1 : 0).Append('\n');
            foreach (var p in pieces)
            {
                sb.Append(p.tx).Append('\t').Append(p.tz).Append('\t').Append(p.kind).Append('\t').Append(string.IsNullOrEmpty(p.rule) ? "-" : p.rule).Append('\t').Append(p.edge).Append('\t').Append(p.side).Append('\t')
                  .Append(p.elev ? 1 : 0).Append('\t').Append(p.hold ? 1 : 0).Append('\t').Append(p.cap0 ? 1 : 0).Append('\t').Append(p.cap1 ? 1 : 0).Append('\t').Append(p.onDeck ? 1 : 0).Append('\t')
                  .Append(p.laneEdge).Append('\t').Append(p.laneCentre ? 1 : 0);
                foreach (float f in new[] { p.i0.x, p.i0.y, p.i0.z, p.o0.x, p.o0.y, p.o0.z, p.i1.x, p.i1.y, p.i1.z, p.o1.x, p.o1.y, p.o1.z, p.fi0, p.fi1, p.fo0, p.fo1, p.air, p.laneM, p.airIn, p.airOut })
                    sb.Append('\t').Append(float.IsNaN(f) ? "nan" : f.ToString("0.###", BrI));
                sb.Append('\n');
            }
            File.WriteAllText(path, sb.ToString());
        }

        static bool BrRead(string dir, string tag, List<BrP> pieces, HashSet<long> built, StringBuilder log)
        {
            bool whole = true; int files = 0;
            foreach (var path in Directory.GetFiles(dir, "bar_pieces_" + tag + "*.tsv"))
            {
                // (tag "old" must not read "old2": the name is the tag, then nothing or _KofN)
                string rest = Path.GetFileNameWithoutExtension(path).Substring(("bar_pieces_" + tag).Length);
                if (rest.Length > 0 && !(rest[0] == '_' && rest.Contains("of"))) continue;
                files++;
                foreach (var ln in File.ReadLines(path))
                {
                    if (ln.Length == 0) continue;
                    var q = ln.Split('\t');
                    if (q[0] == "#whole") { if (q[1] != "1") whole = false; continue; }
                    float F(int i) => q[i] == "nan" ? float.NaN : float.Parse(q[i], BrI);
                    var p = new BrP
                    {
                        tx = int.Parse(q[0], BrI), tz = int.Parse(q[1], BrI), kind = byte.Parse(q[2], BrI), rule = q[3] == "-" ? "" : q[3], edge = int.Parse(q[4], BrI), side = int.Parse(q[5], BrI),
                        elev = q[6] == "1", hold = q[7] == "1", cap0 = q[8] == "1", cap1 = q[9] == "1", onDeck = q[10] == "1", laneEdge = int.Parse(q[11], BrI), laneCentre = q[12] == "1",
                        i0 = new Vector3(F(13), F(14), F(15)), o0 = new Vector3(F(16), F(17), F(18)), i1 = new Vector3(F(19), F(20), F(21)), o1 = new Vector3(F(22), F(23), F(24)),
                        fi0 = F(25), fi1 = F(26), fo0 = F(27), fo1 = F(28), air = F(29), laneM = F(30),
                    };
                    if (q.Length > 32) { p.airIn = F(31); p.airOut = F(32); }
                    pieces.Add(p);
                }
            }
            foreach (var path in Directory.GetFiles(dir, "bar_tiles_" + tag + "*.tsv"))
            {
                string rest = Path.GetFileNameWithoutExtension(path).Substring(("bar_tiles_" + tag).Length);
                if (rest.Length > 0 && !(rest[0] == '_' && rest.Contains("of"))) continue;
                bool head = true; long tris = 0; double ms = 0; int n = 0;
                foreach (var ln in File.ReadLines(path))
                {
                    if (head) { head = false; continue; }
                    var q = ln.Split('\t');
                    if (q.Length < 4) continue;
                    built.Add(((long)int.Parse(q[0], BrI) << 32) ^ (uint)int.Parse(q[1], BrI));
                    ms += double.Parse(q[2], BrI); tris += long.Parse(q[3], BrI); n++;
                }
                log.AppendLine(string.Format(BrI, "  COST part {0}: {1} tiles, {2:0.0} s of tile building ({3:0.0} ms a tile), barrier mesh triangles {4}", Path.GetFileName(path), n, ms / 1000.0, n > 0 ? ms / n : 0, tris));
            }
            log.AppendLine($"  read {pieces.Count} pieces of {built.Count} tiles from {files} part file(s){(whole ? " (the whole city)" : " (a box run)")}");
            return whole;
        }

        // ------------------------------------------------------------------ the judging
        static float BrSegSeg(Vector2 a, Vector2 b, Vector2 c, Vector2 d)
        {
            if (BrProper(a, b, c, d, out _, out _)) return 0f;
            return Mathf.Min(Mathf.Min(RoadsideOccupancy.DistToSeg(a, c, d), RoadsideOccupancy.DistToSeg(b, c, d)), Mathf.Min(RoadsideOccupancy.DistToSeg(c, a, b), RoadsideOccupancy.DistToSeg(d, a, b)));
        }

        /// <summary>Do the plan segments a-b and c-d cross (at t along a-b, u along c-d)?</summary>
        static bool BrProper(Vector2 a, Vector2 b, Vector2 c, Vector2 d, out float t, out float u)
        {
            t = u = 0f;
            Vector2 r = b - a, s = d - c;
            float den = BrCross(r, s);
            if (Mathf.Abs(den) < 1e-9f) return false;
            t = BrCross(c - a, s) / den; u = BrCross(c - a, r) / den;
            return t >= 0f && t <= 1f && u >= 0f && u <= 1f;
        }

        static bool BrInQuad(Vector2 q, Vector2 a, Vector2 b, Vector2 c, Vector2 d)
        {
            float s0 = BrCross(b - a, q - a), s1 = BrCross(c - b, q - b), s2 = BrCross(d - c, q - c), s3 = BrCross(a - d, q - d);
            return (s0 >= 0f && s1 >= 0f && s2 >= 0f && s3 >= 0f) || (s0 <= 0f && s1 <= 0f && s2 <= 0f && s3 <= 0f);
        }

        static string BrRoad(CityMap map, int edge)
        {
            if (edge < 0 || edge >= map.edges.Length) return "";
            var e = map.edges[edge];
            return (string.IsNullOrEmpty(e.name) ? (e.link ? "(ramp)" : "(unnamed)") : e.name.Replace(',', ' ')) + (e.bridge ? " [bridge]" : "");
        }

        static string brOutDir, brOutTag;

        static void BrJudge(CityMap map, CityMeshes.Trims trims, string dir, string tag, List<BrP> P, HashSet<long> built, bool whole, StringBuilder log)
        {
            brOutDir = dir; brOutTag = tag;
            var clock = System.Diagnostics.Stopwatch.StartNew();
            float T = CityMeshes.TileSize;
            var csv = new StringBuilder("class,sub,x,z,y,measure_m,side_m,rise_m,kind_a,rule_a,edge_a,road_a,kind_b,rule_b,edge_b,road_b,note\n");
            void Row(string cls, string sub, Vector3 at, float m, float side, float rise, BrP a, BrP b, string note)
            {
                csv.Append(cls).Append(',').Append(sub).Append(',').Append(at.x.ToString("0.0", BrI)).Append(',').Append(at.z.ToString("0.0", BrI)).Append(',').Append(at.y.ToString("0.0", BrI)).Append(',')
                   .Append(m.ToString("0.00", BrI)).Append(',').Append(side.ToString("0.00", BrI)).Append(',').Append(rise.ToString("0.00", BrI)).Append(',')
                   .Append(a != null ? BrKindNames[a.kind] : "").Append(',').Append(a != null ? a.rule : "").Append(',').Append(a != null ? a.edge.ToString(BrI) : "").Append(',').Append(a != null ? BrRoad(map, a.edge) : "").Append(',')
                   .Append(b != null ? BrKindNames[b.kind] : "").Append(',').Append(b != null ? b.rule : "").Append(',').Append(b != null ? b.edge.ToString(BrI) : "").Append(',').Append(b != null ? BrRoad(map, b.edge) : "").Append(',')
                   .Append(note.Replace(',', ';')).Append('\n');
            }
            int nConc = 0, nSteel = 0; double mConc = 0, mSteel = 0;
            foreach (var p in P) { if (p.Steel) { nSteel++; mSteel += p.Len; } else { nConc++; mConc += p.Len; } }
            log.AppendLine(string.Format(BrI, "  pieces: {0} of concrete ({1:0.0} km), {2} of W-beam ({3:0.0} km)", nConc, mConc / 1000.0, nSteel, mSteel / 1000.0));

            // ---- the ends, on a grid
            const float Cell = 3f;
            var ends = new Dictionary<long, List<int>>(P.Count * 2);   // value: piece * 2 + end
            for (int i = 0; i < P.Count; i++)
                for (int e = 0; e < 2; e++)
                {
                    var c = P[i].C(e);
                    long k = BrKey(c.x, c.z, Cell);
                    if (!ends.TryGetValue(k, out var l)) ends[k] = l = new List<int>(4);
                    l.Add(i * 2 + e);
                }
            // each end's best partner: the nearest end ahead of it of a piece that carries on in its heading
            var best = new int[P.Count * 2];
            var bestScore = new float[P.Count * 2];
            for (int i = 0; i < P.Count; i++)
            {
                var p = P[i];
                float len = p.Len;
                for (int e = 0; e < 2; e++)
                {
                    best[i * 2 + e] = -1; bestScore[i * 2 + e] = float.MaxValue;
                    if (len < 0.02f) continue;
                    Vector2 c = BrXZ(p.C(e)), u = (c - BrXZ(p.C(1 - e))) / len;
                    int r = Mathf.CeilToInt((BrGapMax + 1.5f) / Cell);
                    int cx = Mathf.FloorToInt(c.x / Cell), cz = Mathf.FloorToInt(c.y / Cell);
                    for (int x = cx - r; x <= cx + r; x++)
                        for (int z = cz - r; z <= cz + r; z++)
                        {
                            if (!ends.TryGetValue(((long)x << 32) ^ (uint)z, out var l)) continue;
                            foreach (int code in l)
                            {
                                int j = code >> 1, je = code & 1;
                                if (j == i) continue;
                                var q = P[j];
                                float ql = q.Len;
                                if (ql < 0.02f) continue;
                                Vector2 cq = BrXZ(q.C(je)), v = (BrXZ(q.C(1 - je)) - cq) / ql;
                                if (Vector2.Dot(u, v) < BrJoinCos) continue;
                                var d = cq - c;
                                float f = Vector2.Dot(d, u), s = Mathf.Abs(BrCross(u, d));
                                if (f < -0.6f || f > BrGapMax + 0.6f || s > BrJoinSideMax) continue;
                                float dy = Mathf.Abs(q.Top(je) - p.Top(e));
                                if (dy > BrJoinDy) continue;
                                float score = d.magnitude + 2f * dy;
                                if (score < bestScore[i * 2 + e]) { bestScore[i * 2 + e] = score; best[i * 2 + e] = code; }
                            }
                        }
                }
            }
            var joints = new List<BrJoint>(P.Count);
            for (int a = 0; a < best.Length; a++)
            {
                int b = best[a];
                if (b < 0 || b < a || best[b] != a) continue;   // mutual, once
                var p = P[a >> 1]; var q = P[b >> 1]; int pe = a & 1, qe = b & 1;
                Vector2 c = BrXZ(p.C(pe)), u = (c - BrXZ(p.C(1 - pe))) / p.Len;
                Vector2 cq = BrXZ(q.C(qe));
                var d = cq - c;
                float fwd = Vector2.Dot(d, u);
                // the two faces of each, by the side of the heading they stand on
                Vector2 pi = BrXZ(p.In(pe)), po = BrXZ(p.Out(pe)), qi = BrXZ(q.In(qe)), qo = BrXZ(q.Out(qe));
                bool pInLeft = BrCross(u, pi - c) > 0f, qInLeft = BrCross(u, qi - cq) > 0f;
                Vector3 pL = pInLeft ? p.In(pe) : p.Out(pe), pR = pInLeft ? p.Out(pe) : p.In(pe), qL = qInLeft ? q.In(qe) : q.Out(qe), qR = qInLeft ? q.Out(qe) : q.In(qe);
                float sideL = Mathf.Abs(BrCross(u, BrXZ(qL) - BrXZ(pL))), sideR = Mathf.Abs(BrCross(u, BrXZ(qR) - BrXZ(pR)));
                float side = Mathf.Max(sideL, sideR);
                float rise = Mathf.Max(Mathf.Abs(qL.y - pL.y), Mathf.Abs(qR.y - pR.y));
                float wsum = 0.5f * (Vector2.Distance(pi, po) + Vector2.Distance(qi, qo));
                float gap = fwd > -0.05f ? BrSegSeg(pi, po, qi, qo) : Mathf.Max(0f, Mathf.Abs(BrCross(u, d)) - wsum);
                var jn = new BrJoint { p = a >> 1, pe = pe, q = b >> 1, qe = qe, gap = gap, side = side, rise = rise, fwd = fwd, like = p.Steel == q.Steel };
                if (pe == 0) p.joint0 = joints.Count; else p.joint1 = joints.Count;
                if (qe == 0) q.joint0 = joints.Count; else q.joint1 = joints.Count;
                joints.Add(jn);
            }
            // ---- an end with no partner that stands inside another piece's body is tied to it (a T, a leg on a parapet)
            var segs = new Dictionary<long, List<int>>(P.Count * 2);
            const float SegCell = 4f;
            for (int i = 0; i < P.Count; i++)
            {
                Vector2 a = BrXZ(P[i].C0), b = BrXZ(P[i].C1);
                int x0 = Mathf.FloorToInt((Mathf.Min(a.x, b.x) - 0.6f) / SegCell), x1 = Mathf.FloorToInt((Mathf.Max(a.x, b.x) + 0.6f) / SegCell);
                int z0 = Mathf.FloorToInt((Mathf.Min(a.y, b.y) - 0.6f) / SegCell), z1 = Mathf.FloorToInt((Mathf.Max(a.y, b.y) + 0.6f) / SegCell);
                if ((long)(x1 - x0 + 1) * (z1 - z0 + 1) > 400) continue;
                for (int x = x0; x <= x1; x++) for (int z = z0; z <= z1; z++)
                    {
                        long k = ((long)x << 32) ^ (uint)z;
                        if (!segs.TryGetValue(k, out var l)) segs[k] = l = new List<int>(4);
                        l.Add(i);
                    }
            }
            bool HeightsMeet(BrP a, float ta, BrP b, float tb)
            {
                float topA = Mathf.Lerp(a.Top(0), a.Top(1), ta), footA = Mathf.Lerp(a.Foot(0), a.Foot(1), ta);
                float topB = Mathf.Lerp(b.Top(0), b.Top(1), tb), footB = Mathf.Lerp(b.Foot(0), b.Foot(1), tb);
                return Mathf.Min(topA, topB) - Mathf.Max(footA, footB) > 0.1f;
            }
            for (int i = 0; i < P.Count; i++)
            {
                var p = P[i];
                for (int e = 0; e < 2; e++)
                {
                    if ((e == 0 ? p.joint0 : p.joint1) >= 0) continue;
                    var c = BrXZ(p.C(e));
                    if (!segs.TryGetValue(BrKey(c.x, c.y, SegCell), out var l)) continue;
                    foreach (int j in l)
                    {
                        if (j == i) continue;
                        var q = P[j];
                        // inside its footprint, a hand's width of slack
                        Vector2 a = BrXZ(q.C0), b = BrXZ(q.C1);
                        var ab = b - a; float L2 = ab.sqrMagnitude;
                        if (L2 < 1e-6f) continue;
                        float t = Mathf.Clamp01(Vector2.Dot(c - a, ab) / L2);
                        float w = 0.5f * Mathf.Lerp(Vector2.Distance(BrXZ(q.i0), BrXZ(q.o0)), Vector2.Distance(BrXZ(q.i1), BrXZ(q.o1)), t);
                        if (Vector2.Distance(c, a + ab * t) > w + 0.1f || !HeightsMeet(p, e, q, t)) continue;
                        if (e == 0) p.tee0 = true; else p.tee1 = true;
                        break;
                    }
                }
            }

            // ---- M1, M2
            int m1 = 0, m1a = 0, m1b = 0, m1c = 0, m2 = 0, m2s = 0, m2s15 = 0, m2s30 = 0, m2r = 0, m2r15 = 0, m2r30 = 0, m2w = 0, both = 0, sound = 0;
            float worstGap = 0f, worstSide = 0f, worstRise = 0f;
            int m1Seam = 0, m1Steel = 0, m2Seam = 0, m2Steel = 0, m1Paved = 0, m1Wide = 0;
            var m1Rule = new SortedDictionary<string, int>(); var m2Rule = new SortedDictionary<string, int>();
            string Pair(BrP a, BrP b)
            {
                string ra = string.IsNullOrEmpty(a.rule) ? BrKindNames[a.kind] : a.rule, rb = string.IsNullOrEmpty(b.rule) ? BrKindNames[b.kind] : b.rule;
                string k = string.CompareOrdinal(ra, rb) <= 0 ? ra + " | " + rb : rb + " | " + ra;
                return k + (a.edge >= 0 && a.edge == b.edge ? " (one road piece)" : a.edge >= 0 && b.edge >= 0 ? " (two road pieces)" : "");
            }
            foreach (var jn in joints)
            {
                var p = P[jn.p]; var q = P[jn.q];
                var at = (p.C(jn.pe) + q.C(jn.qe)) * 0.5f;
                bool gapped = jn.gap >= BrGapMin && jn.gap <= BrGapMax;
                bool stepS = jn.like && jn.side > BrStep, stepR = jn.like && jn.rise > BrStep;
                // (counted apart, inside the totals: the two pieces belong to two tiles, or are steel)
                bool seam = p.tx != q.tx || p.tz != q.tz;
                if (gapped && seam) m1Seam++;
                if (gapped && p.Steel && q.Steel) m1Steel++;
                if ((stepS || stepR) && seam) m2Seam++;
                if ((stepS || stepR) && p.Steel && q.Steel) m2Steel++;
                bool paved = false;
                if (gapped)
                {
                    // (counted apart, inside the total) drawn pavement at the middle of the gap, at the pieces' own level: a way through
                    CityMeshes.BarPaveLevels(map, trims, new Vector2(at.x, at.z), brPave);
                    float standAt = 0.5f * (p.Foot(jn.pe) + q.Foot(jn.qe));
                    foreach (var pv in brPave) if (Mathf.Abs(pv.y - standAt) <= 0.75f) paved = true;
                    if (paved) m1Paved++;
                    if (jn.gap >= 2.5f) m1Wide++;
                }
                if (gapped)
                {
                    m1++; if (jn.gap >= 0.1f) m1a++; if (jn.gap >= 0.3f) m1b++; if (jn.gap >= 1f) m1c++;
                    worstGap = Mathf.Max(worstGap, jn.gap);
                    string k = Pair(p, q); m1Rule[k] = m1Rule.TryGetValue(k, out int v) ? v + 1 : 1;
                    Row("M1", jn.gap >= 1f ? "gap 1 m+" : jn.gap >= 0.3f ? "gap 0.3 m+" : jn.gap >= 0.1f ? "gap 0.1 m+" : "gap 0.02 m+", at, jn.gap, jn.side, jn.rise, p, q,
                        string.Format(BrI, "ahead {0:0.00} m; caps {1}{2}{3}{4}{5}", jn.fwd, (jn.pe == 0 ? p.cap0 : p.cap1) ? "Y" : "n", (jn.qe == 0 ? q.cap0 : q.cap1) ? "Y" : "n", seam ? "; two tiles" : "", p.Steel && q.Steel ? "; steel" : "", paved ? "; pavement in the gap" : ""));
                }
                if (stepS || stepR)
                {
                    m2++;
                    if (stepS) { m2s++; if (jn.side > 0.15f) m2s15++; if (jn.side > 0.3f) m2s30++; worstSide = Mathf.Max(worstSide, jn.side); }
                    if (stepR) { m2r++; if (jn.rise > 0.15f) m2r15++; if (jn.rise > 0.3f) m2r30++; worstRise = Mathf.Max(worstRise, jn.rise); }
                    string k = Pair(p, q); m2Rule[k] = m2Rule.TryGetValue(k, out int v) ? v + 1 : 1;
                    Row("M2", stepS && stepR ? "sideways and height" : stepS ? "sideways" : "height", at, Mathf.Max(jn.side, jn.rise), jn.side, jn.rise, p, q, string.Format(BrI, "gap {0:0.00} m", jn.gap));
                    if (gapped) both++;
                }
                else if (!jn.like && (jn.side > BrStep || jn.rise > BrStep)) m2w++;
                if (!gapped && !stepS && !stepR) sound++;
            }
            string Top(SortedDictionary<string, int> d, int n)
            {
                var l = new List<KeyValuePair<string, int>>(d);
                l.Sort((a, b) => b.Value.CompareTo(a.Value));
                var sb = new StringBuilder();
                for (int i = 0; i < l.Count && i < n; i++) sb.Append(i > 0 ? "; " : "").Append(l[i].Key).Append(' ').Append(l[i].Value);
                if (l.Count > n) sb.Append("; ... ").Append(l.Count - n).Append(" more kinds");
                return sb.ToString();
            }
            log.AppendLine(string.Format(BrI, "SANITY M1 {0} (gaps in a barrier line that continues, 0.02-5 m between the two end faces: {1} of 0.1 m or more, {2} of 0.3 m or more, {3} of 1 m or more; worst {4:0.00} m; of {5} joints read ({6} sound); of the {0}: {8} between two W-beam pieces, {9} between pieces of two tiles, {10} with drawn pavement in the gap at the pieces' level (a way through), {11} of 2.5 m or more; by the rules that meet: {7})",
                m1, m1a, m1b, m1c, worstGap, joints.Count, sound, Top(m1Rule, 8), m1Steel, m1Seam, m1Paved, m1Wide));
            log.AppendLine(string.Format(BrI, "SANITY M2 {0} (steps at a joint, like to like: sideways over 0.05 m {1} (over 0.15 m {2}, over 0.3 m {3}; worst {4:0.00} m), in height over 0.05 m {5} (over 0.15 m {6}, over 0.3 m {7}; worst {8:0.00} m); {9} of them also an M1 gap; of the {0}: {12} between two W-beam pieces, {13} between pieces of two tiles; by the rules that meet: {10}. Apart, M2w {11}: a W-beam tied to concrete off its line or height)",
                m2, m2s, m2s15, m2s30, worstSide, m2r, m2r15, m2r30, worstRise, both, Top(m2Rule, 8), m2w, m2Steel, m2Seam));

            // ---- M3 a, b: pieces through each other
            int m3a = 0, m3b = 0, m3bOld = 0, m3Lap = 0, m3Inset = 0, m3Fork = 0; float m3bM = 0f;
            var m3Rule = new SortedDictionary<string, int>();
            var done = new HashSet<long>();
            for (int i = 0; i < P.Count; i++)
            {
                var p = P[i];
                float pl = p.Len;
                if (pl < 0.05f) continue;
                Vector2 a = BrXZ(p.C0), b = BrXZ(p.C1);
                int x0 = Mathf.FloorToInt((Mathf.Min(a.x, b.x) - 0.6f) / SegCell), x1 = Mathf.FloorToInt((Mathf.Max(a.x, b.x) + 0.6f) / SegCell);
                int z0 = Mathf.FloorToInt((Mathf.Min(a.y, b.y) - 0.6f) / SegCell), z1 = Mathf.FloorToInt((Mathf.Max(a.y, b.y) + 0.6f) / SegCell);
                if ((long)(x1 - x0 + 1) * (z1 - z0 + 1) > 400) continue;
                for (int x = x0; x <= x1; x++) for (int z = z0; z <= z1; z++)
                    {
                        if (!segs.TryGetValue(((long)x << 32) ^ (uint)z, out var l)) continue;
                        foreach (int j in l)
                        {
                            if (j <= i || !done.Add(((long)i << 32) | (uint)j)) continue;
                            var q = P[j];
                            float ql = q.Len;
                            if (ql < 0.05f) continue;
                            Vector2 c = BrXZ(q.C0), d = BrXZ(q.C1);
                            // (a) the centre lines cross, away from every end
                            if (BrProper(a, b, c, d, out float t, out float u) && t * pl > BrEndClear && (1f - t) * pl > BrEndClear && u * ql > BrEndClear && (1f - u) * ql > BrEndClear && HeightsMeet(p, t, q, u))
                            {
                                m3a++;
                                var at = Vector3.Lerp(p.C0, p.C1, t);
                                string k = Pair(p, q); m3Rule[k] = m3Rule.TryGetValue(k, out int v) ? v + 1 : 1;
                                Row("M3", "a cross", at, 0f, 0f, Mathf.Abs(Mathf.Lerp(p.Top(0), p.Top(1), t) - Mathf.Lerp(q.Top(0), q.Top(1), u)), p, q, string.Format(BrI, "angle {0:0} deg", Mathf.Acos(Mathf.Clamp01(Mathf.Abs(Vector2.Dot((b - a) / pl, (d - c) / ql)))) * Mathf.Rad2Deg));
                                continue;
                            }
                            // (b) one runs inside the other's footprint
                            float inside = 0f; Vector3 where = default;
                            for (int pass = 0; pass < 2; pass++)
                            {
                                var s = pass == 0 ? p : q; var o = pass == 0 ? q : p;
                                float sl = pass == 0 ? pl : ql;
                                if (sl <= 2f * BrEndClear) continue;
                                int steps = Mathf.Clamp(Mathf.CeilToInt((sl - 2f * BrEndClear) / 0.25f), 1, 80);
                                float got = 0f;
                                Vector2 oa = BrXZ(o.C0), ob = BrXZ(o.C1); float ol = Vector2.Distance(oa, ob);
                                for (int k = 0; k < steps; k++)
                                {
                                    float ts = (BrEndClear + (k + 0.5f) * (sl - 2f * BrEndClear) / steps) / sl;
                                    var pt = Vector2.Lerp(BrXZ(s.C0), BrXZ(s.C1), ts);
                                    if (!BrInQuad(pt, BrXZ(o.i0), BrXZ(o.i1), BrXZ(o.o1), BrXZ(o.o0))) continue;
                                    float to = Mathf.Clamp01(Vector2.Dot(pt - oa, ob - oa) / (ol * ol));
                                    if (to * ol < BrEndClear || (1f - to) * ol < BrEndClear || !HeightsMeet(s, ts, o, to)) continue;
                                    got += (sl - 2f * BrEndClear) / steps;
                                    where = Vector3.Lerp(s.C0, s.C1, ts);
                                }
                                inside = Mathf.Max(inside, got);
                            }
                            if (inside >= 0.5f)
                            {
                                m3bOld++;
                                // counted apart (the round's first reading, M3b-first, took all of these as doubles):
                                //   steel on concrete - a W-beam's first metres are bolted along the parapet it leads into;
                                //   a split leg's foot, built a hair inside its own carriageway's Jersey;
                                //   two pieces that start at one point and part (a V's two legs): they share ground until they are apart
                                float nearEnds = Mathf.Min(Mathf.Min(Vector2.Distance(a, c), Vector2.Distance(a, d)), Mathf.Min(Vector2.Distance(b, c), Vector2.Distance(b, d)));
                                if (p.Steel != q.Steel) { m3Lap++; continue; }
                                if (p.kind == BrInset || q.kind == BrInset) { m3Inset++; continue; }
                                if (nearEnds <= 0.7f) { m3Fork++; Row("M3v", "two pieces from one point", where, inside, 0f, 0f, p, q, ""); continue; }
                                m3b++; m3bM += inside;
                                string k = Pair(p, q); m3Rule[k] = m3Rule.TryGetValue(k, out int v) ? v + 1 : 1;
                                Row("M3", "b inside another", where, inside, 0f, 0f, p, q, "");
                            }
                        }
                    }
            }
            // ---- M3 c: in a lane
            int m3c = 0, m3cCentre = 0; float m3cM = 0f;
            var m3cRule = new SortedDictionary<string, int>();
            foreach (var p in P)
            {
                if (p.laneM < 1f) continue;
                if (p.laneCentre) { m3cCentre++; continue; }
                m3c++; m3cM += p.laneM;
                string k = (string.IsNullOrEmpty(p.rule) ? BrKindNames[p.kind] : p.rule) + (p.laneEdge == p.edge ? " in its own road's lanes" : " in another road's lanes");
                m3cRule[k] = m3cRule.TryGetValue(k, out int v) ? v + 1 : 1;
                Row("M3", "c in a lane", (p.C0 + p.C1) * 0.5f, p.laneM, 0f, 0f, p, null, "the lanes of e" + p.laneEdge + " " + BrRoad(map, p.laneEdge));
            }
            log.AppendLine(string.Format(BrI, "SANITY M3 {0} (pieces crossing: (a) {1} pairs whose centre lines cross away from their ends at one height; (b) {2} pairs with 0.5 m or more of one inside the other's footprint ({3:0} m); by the rules: {4}. (c) {5} pieces with 1 m or more inside a drawn road's lanes at their own level ({6:0} m; {7}); apart, {8} on a two-way ribbon's own centre line. Apart from (b), which by the round's first reading was {9}: M3v {10} pairs that start at one point and part (a V), {11} W-beam pieces bolted along concrete, {12} split feet inside their own Jersey)",
                m3a + m3b + m3c, m3a, m3b, m3bM, Top(m3Rule, 6), m3c, m3cM, Top(m3cRule, 6), m3cCentre, m3bOld, m3Fork, m3Lap, m3Inset));

            // ---- M4 a: in the air
            int m4a = 0, m4a50 = 0, m4a100 = 0, m4aNothing = 0, sampled = 0, m4aFirst = 0;
            var m4aRule = new SortedDictionary<string, int>();
            foreach (var p in P)
            {
                // the round's first reading (either face of every piece off a deck): kept beside the count below
                if (!float.IsNaN(p.air) && p.air > BrAirM) m4aFirst++;
                // A RAIL is a closed solid (traffic face, top, outer face, underside): it stands out over the edge that carries
                // it - a deck's, a retaining face's - by design, and nothing shows under it. It is in the air where its
                // TRAFFIC face is. An open-bottomed piece (a Jersey, a wall) is in the air where either face is.
                float air = p.kind == BrRail ? p.airIn : p.air;
                if (float.IsNaN(air)) continue;
                sampled++;
                if (air <= BrAirM) continue;
                m4a++; if (air > 0.5f) m4a50++; if (air > 1f) m4a100++; if (air >= 98f) m4aNothing++;
                string k = (string.IsNullOrEmpty(p.rule) ? BrKindNames[p.kind] : p.rule) + (p.onDeck ? " on a deck" : "");
                m4aRule[k] = m4aRule.TryGetValue(k, out int v) ? v + 1 : 1;
                Row("M4", "a in the air", (p.C0 + p.C1) * 0.5f, Mathf.Min(air, 99f), 0f, 0f, p, null, p.kind == BrRail ? "a rail: its traffic face" : "");
            }
            // ---- runs: pieces joined end to end (a joint under 0.5 m of gap and 1 m of step)
            var par = new int[P.Count];
            for (int i = 0; i < par.Length; i++) par[i] = i;
            int Find(int i) { while (par[i] != i) { par[i] = par[par[i]]; i = par[i]; } return i; }
            foreach (var jn in joints)
            {
                if (jn.gap > 0.5f || jn.side > 1f) continue;
                int ra = Find(jn.p), rb = Find(jn.q);
                if (ra != rb) par[ra] = rb;
            }
            var runLen = new Dictionary<int, float>(); var runFree = new Dictionary<int, int>(); var runTie = new Dictionary<int, int>(); var runEdge = new Dictionary<int, bool>();
            bool NearUnbuilt(Vector3 c)
            {
                for (int dx = -1; dx <= 1; dx++) for (int dz = -1; dz <= 1; dz++)
                        if (!built.Contains(((long)Mathf.FloorToInt((c.x + dx * 40f) / T) << 32) ^ (uint)Mathf.FloorToInt((c.z + dz * 40f) / T))) return true;
                return false;
            }
            for (int i = 0; i < P.Count; i++)
            {
                var p = P[i]; int r = Find(i);
                p.run = r;
                runLen[r] = (runLen.TryGetValue(r, out float v) ? v : 0f) + p.Len;
                for (int e = 0; e < 2; e++)
                {
                    int jn = e == 0 ? p.joint0 : p.joint1;
                    bool tee = e == 0 ? p.tee0 : p.tee1;
                    bool joined = jn >= 0 && joints[jn].gap <= 0.5f && joints[jn].side <= 1f;
                    if (joined) continue;
                    if (tee || jn >= 0) runTie[r] = (runTie.TryGetValue(r, out int tv) ? tv : 0) + 1;   // tied to a body, or faces another run across a gap or a step
                    else runFree[r] = (runFree.TryGetValue(r, out int fv) ? fv : 0) + 1;
                    if (!whole && NearUnbuilt(p.C(e))) runEdge[r] = true;
                }
            }
            int m4b = 0, m4bVery = 0, runsN = 0; float m4bM = 0f;
            var m4bRule = new SortedDictionary<string, int>();
            var runHead = new Dictionary<int, BrP>();
            for (int i = 0; i < P.Count; i++) { int r = P[i].run; if (!runHead.TryGetValue(r, out var h) || P[i].Len > h.Len) runHead[r] = P[i]; }
            foreach (var kv in runLen)
            {
                runsN++;
                if (kv.Value >= BrShortM || runEdge.ContainsKey(kv.Key)) continue;
                int free = runFree.TryGetValue(kv.Key, out int fv) ? fv : 0, tie = runTie.TryGetValue(kv.Key, out int tv) ? tv : 0;
                if (free < 2 || tie > 0) continue;
                var h = runHead[kv.Key];
                m4b++; m4bM += kv.Value; if (kv.Value < BrVeryShortM) m4bVery++;
                string k = (string.IsNullOrEmpty(h.rule) ? BrKindNames[h.kind] : h.rule) + (h.onDeck ? " on a deck" : h.hold ? " on a retaining face" : "");
                m4bRule[k] = m4bRule.TryGetValue(k, out int v) ? v + 1 : 1;
                Row("M4", kv.Value < BrVeryShortM ? "b run under 10 m" : "b run under 30 m", (h.C0 + h.C1) * 0.5f, kv.Value, 0f, 0f, h, null, "both ends free");
            }
            log.AppendLine(string.Format(BrI, "SANITY M4 {0} (rails in the air or too short: (a) {1} pieces with the foot more than 0.15 m over the drawn surface under them - a rail's traffic face, either face of an open-bottomed piece (over 0.5 m {2}, over 1 m {3}, nothing drawn under {4}; of {5} sampled; {6}; by the round's first reading, either face of every piece off a deck, {12}); (b) {7} runs under 30 m with both ends free ({8} of them under 10 m; {9:0} m in all; of {10} runs; {11}))",
                m4a + m4b, m4a, m4a50, m4a100, m4aNothing, sampled, Top(m4aRule, 6), m4b, m4bVery, m4bM, runsN, Top(m4bRule, 8), m4aFirst));

            // ---- M5: things on or through a structure
            if (Environment.GetEnvironmentVariable("PSX_SANITY_BAR_SIGNS") != "0") BrSigns(map, trims, built, whole, log, Row);
            else log.AppendLine("  M5 not run (PSX_SANITY_BAR_SIGNS=0)");

            File.WriteAllText(Path.Combine(dir, "sanity_M_" + tag + ".csv"), csv.ToString());
            log.AppendLine($"  judged in {clock.Elapsed.TotalSeconds:0.0} s");

            // ---- the spots: every piece and joint near each
            string spots = Environment.GetEnvironmentVariable("PSX_SANITY_BAR_SPOT");
            if (!string.IsNullOrWhiteSpace(spots))
            {
                var sb = new StringBuilder();
                foreach (var spec in spots.Split(';'))
                {
                    var q = spec.Split(',');
                    if (q.Length < 3) continue;
                    var c = new Vector2(float.Parse(q[0], BrI), float.Parse(q[1], BrI)); float r = float.Parse(q[2], BrI);
                    sb.Append("SPOT ").Append(spec).Append('\n');
                    sb.Append("P\tidx\tkind\trule\tedge\tside\telev\tcap0\tcap1\tlen\tc0x\tc0z\ttop0\tfoot0\tc1x\tc1z\ttop1\tfoot1\twidth\tair\tlaneM\trun\tjoint0\tjoint1\ttee0\ttee1\n");
                    for (int i = 0; i < P.Count; i++)
                    {
                        var p = P[i];
                        if (Vector2.Distance(BrXZ(p.C0), c) > r && Vector2.Distance(BrXZ(p.C1), c) > r) continue;
                        sb.Append(string.Format(BrI, "P\t{0}\t{1}\t{2}\t{3}\t{4}\t{5}\t{6}\t{7}\t{8:0.00}\t{9:0.00}\t{10:0.00}\t{11:0.00}\t{12:0.00}\t{13:0.00}\t{14:0.00}\t{15:0.00}\t{16:0.00}\t{17:0.00}\t{18:0.00}\t{19:0.0}\t{20}\t{21}\t{22}\t{23}\t{24}\n",
                            i, BrKindNames[p.kind], p.rule, p.edge, p.side, p.elev ? 1 : 0, p.cap0 ? 1 : 0, p.cap1 ? 1 : 0, p.Len, p.C0.x, p.C0.z, p.Top(0), p.Foot(0), p.C1.x, p.C1.z, p.Top(1), p.Foot(1),
                            Vector2.Distance(BrXZ(p.i0), BrXZ(p.o0)), p.air, p.laneM, p.run, p.joint0, p.joint1, p.tee0 ? 1 : 0, p.tee1 ? 1 : 0));
                    }
                    sb.Append("J\tidx\tp\tpe\tq\tqe\tgap\tside\trise\tfwd\tx\tz\n");
                    for (int j = 0; j < joints.Count; j++)
                    {
                        var jn = joints[j];
                        var at = (P[jn.p].C(jn.pe) + P[jn.q].C(jn.qe)) * 0.5f;
                        if (Vector2.Distance(BrXZ(at), c) > r) continue;
                        sb.Append(string.Format(BrI, "J\t{0}\t{1}\t{2}\t{3}\t{4}\t{5:0.000}\t{6:0.000}\t{7:0.000}\t{8:0.000}\t{9:0.00}\t{10:0.00}\n", j, jn.p, jn.pe, jn.q, jn.qe, jn.gap, jn.side, jn.rise, jn.fwd, at.x, at.z));
                    }
                }
                File.WriteAllText(Path.Combine(dir, "bar_spots_" + tag + ".tsv"), sb.ToString());
            }
        }

        // ------------------------------------------------------------------ M5
        static void BrSigns(CityMap map, CityMeshes.Trims trims, HashSet<long> built, bool whole, StringBuilder log, Action<string, string, Vector3, float, float, float, BrP, BrP, string> Row)
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            if (!CitySignData.Loaded) { log.AppendLine("SANITY M5 0 (NOT RUN: the sign data did not load)"); return; }
            float T = CityMeshes.TileSize;
            var bld = CityBuildings.Precompute(map);
            // every gantry and billboard that could reach a built tile, decided as the game decides them (from the map alone)
            var tiles = new List<(int tx, int tz)>();
            foreach (long k in built) tiles.Add(((int)(k >> 32), (int)(uint)k));
            tiles.Sort((a, b) => a.tz != b.tz ? a.tz.CompareTo(b.tz) : a.tx.CompareTo(b.tx));
            foreach (var (tx, tz) in tiles) CitySigns.Prepare(map, trims, bld, tx, tz, 1e9f);
            var pures = new List<CitySigns.Pure>();
            CitySigns.BarPures(pures);
            var pave = new List<CityMeshes.BarPave>(8);
            int placed = 0, through = 0, onDeck = 0, inBuilding = 0, lampsThrough = 0;
            var cand = new List<(CitySigns.Pure pu, string sub, Vector3 at, float m, string note)>();
            bool InBuilding(Vector2 p)
            {
                if (map.AnyFootprintNear(p, 0.02f)) return true;
                long key = ((long)Mathf.FloorToInt(p.x / T) << 24) ^ (Mathf.FloorToInt(p.y / T) & 0xFFFFFF);
                if (!bld.TryGetValue(key, out var list)) return false;
                foreach (var b in list)
                {
                    var d = p - b.pos;
                    float c = Mathf.Cos(b.yaw), s = Mathf.Sin(b.yaw);
                    float lx = d.x * c - d.y * s, lz = d.x * s + d.y * c;
                    if (Mathf.Abs(lx) < b.w * 0.5f - 0.1f && Mathf.Abs(lz) < b.d * 0.5f - 0.1f) return true;
                }
                return false;
            }
            // the spots: every sign near each, its posts and what is drawn over or under them
            string spotsEnv = Environment.GetEnvironmentVariable("PSX_SANITY_BAR_SPOT");
            if (!string.IsNullOrWhiteSpace(spotsEnv) && brOutDir != null)
            {
                var sb = new StringBuilder();
                foreach (var spec in spotsEnv.Split(';'))
                {
                    var q = spec.Split(',');
                    if (q.Length < 3) continue;
                    var c = new Vector2(float.Parse(q[0], BrI), float.Parse(q[1], BrI)); float r = float.Parse(q[2], BrI);
                    sb.Append("SPOT ").Append(spec).Append('\n');
                    foreach (var pu in pures)
                    {
                        if (Vector2.Distance(pu.sign.pos, c) > r + 40f && Vector2.Distance(pu.sign.owner, c) > r + 40f) continue;
                        sb.Append(string.Format(BrI, "S\t{0}\tplaced {1}\tpos ({2:0.0}, {3:0.0})\towner ({4:0.0}, {5:0.0})\tground {6:0.0}\tbottom {7:0.0}\ttop {8:0.0}\tlegA ({9:0.0}, {10:0.0})\tlegB ({11:0.0}, {12:0.0})\tedge {13}\n",
                            pu.kind, pu.placed ? 1 : 0, pu.sign.pos.x, pu.sign.pos.y, pu.sign.owner.x, pu.sign.owner.y, pu.sign.ground, pu.sign.bottom, pu.sign.top, pu.sign.legA.x, pu.sign.legA.y, pu.sign.legB.x, pu.sign.legB.y, pu.sign.edge));
                        foreach (var (pc, size, yaw) in pu.posts)
                        {
                            CityMeshes.BarPaveLevels(map, trims, new Vector2(pc.x, pc.z), pave);
                            var p2 = new Vector2(pc.x, pc.z);
                            float fpNear = map.AnyFootprintNear(p2, 0.02f) ? 0f : map.AnyFootprintNear(p2, 1f) ? 1f : map.AnyFootprintNear(p2, 2f) ? 2f : map.AnyFootprintNear(p2, 4f) ? 4f : map.AnyFootprintNear(p2, 8f) ? 8f : 99f;
                            sb.Append(string.Format(BrI, "  post ({0:0.0}, {1:0.0}) y {2:0.0}..{3:0.0} size {4:0.0} x {5:0.0}; in a building {6}; a real footprint within {7:0} m; pavement there:", pc.x, pc.z, pc.y - size.y * 0.5f, pc.y + size.y * 0.5f, size.x, size.z, InBuilding(p2) ? 1 : 0, fpNear));
                            foreach (var pv in pave) sb.Append(string.Format(BrI, " [{0} y {1:0.0}{2} dL {3:0.0} dR {4:0.0}]", pv.who >= 0 ? "e" + pv.who : "fan n" + (-1 - pv.who), pv.y, pv.deck ? " DECK" : "", pv.dL, pv.dR));
                            sb.Append('\n');
                        }
                        foreach (var (a, b) in pu.spans) sb.Append(string.Format(BrI, "  span ({0:0.0}, {1:0.0}) - ({2:0.0}, {3:0.0})\n", a.x, a.y, b.x, b.y));
                    }
                }
                File.WriteAllText(Path.Combine(brOutDir, "bar_signs_" + brOutTag + ".tsv"), sb.ToString());
            }
            foreach (var pu in pures)
            {
                if (!pu.placed) continue;
                var own = pu.sign.owner;
                if (!built.Contains(((long)Mathf.FloorToInt(own.x / T) << 32) ^ (uint)Mathf.FloorToInt(own.y / T))) continue;
                placed++;
                bool board = pu.kind == CitySigns.Kind.Bulletin || pu.kind == CitySigns.Kind.Poster || pu.kind == CitySigns.Kind.PoleSign;
                string what = pu.kind.ToString();
                bool hitThrough = false, hitOn = false, hitBld = false; Vector3 atT = default, atO = default, atB = default; float mT = 0f;
                foreach (var (c, size, yaw) in pu.posts)
                {
                    float y0 = c.y - size.y * 0.5f, y1 = c.y + size.y * 0.5f;
                    var p2 = new Vector2(c.x, c.z);
                    CityMeshes.BarPaveLevels(map, trims, p2, pave);
                    foreach (var pv in pave)
                    {
                        if (!pv.deck) continue;
                        if (y0 < pv.y - 0.6f && y1 > pv.y + 0.3f) { hitThrough = true; atT = new Vector3(c.x, pv.y, c.z); mT = Mathf.Max(mT, pv.y - y0); }
                        else if (board && Mathf.Abs(y0 - pv.y) <= 0.6f) { hitOn = true; atO = new Vector3(c.x, pv.y, c.z); }
                    }
                    if (InBuilding(p2)) { hitBld = true; atB = c; }
                }
                if (pu.kind == CitySigns.Kind.Gantry || board)
                    foreach (var (a, b) in pu.spans)
                    {
                        float len = Vector2.Distance(a, b);
                        int steps = Mathf.Clamp(Mathf.CeilToInt(len / 0.5f), 1, 400);
                        for (int k = 0; k <= steps && !hitBld; k++)
                        {
                            var q = Vector2.Lerp(a, b, (float)k / steps);
                            if (InBuilding(q)) { hitBld = true; atB = new Vector3(q.x, pu.sign.bottom, q.y); }
                        }
                    }
                if (hitThrough) cand.Add((pu, "through a deck", atT, mT, what));
                if (hitOn) cand.Add((pu, "a billboard on a deck", atO, 0f, what));
                if (hitBld) cand.Add((pu, "in a building", atB, 0f, what));
                // M5d (added in the round, counted apart): a ground-legged overhead sign just past an overpass over its own
                // road - from the roads round it its legs and truss read as standing through and on the bridge
                if (pu.kind == CitySigns.Kind.Gantry && pu.sign.edge >= 0 && pu.sign.edge < map.edges.Length)
                {
                    var e = map.edges[pu.sign.edge];
                    CityElevation.ProjectOn(e, pu.sign.pos, out float sg);
                    float hitD = float.NaN;
                    for (float d = -CitySigns.BarPastOverpassM; d <= (e.oneway ? CitySigns.BarBeforeOverpassM : CitySigns.BarPastOverpassM) && float.IsNaN(hitD); d += 4f)
                    {
                        float ss = sg + d;
                        if (ss < 0f || ss > e.length) continue;
                        CityMeshes.BarPaveLevels(map, trims, e.PointAt(ss), pave);
                        foreach (var pv in pave) if (pv.who != e.index && pv.y > e.YAt(ss) + 3.5f) { hitD = d; break; }
                    }
                    if (!float.IsNaN(hitD)) cand.Add((pu, "behind an overpass", new Vector3(pu.sign.pos.x, pu.sign.bottom, pu.sign.pos.y), -hitD, what));
                }
            }
            // as built: the owner tile's own signs (it may drop one on its fill houses or lamps)
            var tileSigns = new Dictionary<long, List<Vector2>>();
            bool Stands(CitySigns.Pure pu)
            {
                var own = pu.sign.owner;
                int tx = Mathf.FloorToInt(own.x / T), tz = Mathf.FloorToInt(own.y / T);
                long key = ((long)tx << 32) ^ (uint)tz;
                if (!tileSigns.TryGetValue(key, out var list))
                {
                    tileSigns[key] = list = new List<Vector2>();
                    var tm = CityMeshes.Build(map, trims, bld, tx, tz);
                    if (tm != null)
                    {
                        var occ = RoadsideOccupancy.Build(map, trims, bld, tm, tx, tz);
                        var st = CitySigns.Build(map, trims, bld, tm, occ, tx, tz);
                        foreach (var sg in st.signs) list.Add(sg.pos);
                        foreach (var m in new[] { st.mesh, st.guideMesh }) if (m != null) UnityEngine.Object.DestroyImmediate(m);
                        foreach (var m in new[] { tm.ground, tm.roads, tm.barriers, tm.kerbs, tm.water, tm.banks, tm.buildings, tm.buildingCollider, tm.lampPosts, tm.guardrails, tm.structure, tm.medianPlants, tm.noiseWalls, tm.rail })
                            if (m != null) UnityEngine.Object.DestroyImmediate(m);
                    }
                }
                foreach (var p in list) if (Vector2.Distance(p, pu.sign.pos) < 0.05f) return true;
                return false;
            }
            int dropped = 0, behind = 0;
            var kinds = new SortedDictionary<string, int>();
            foreach (var (pu, sub, at, m, note) in cand)
            {
                if (!Stands(pu)) { dropped++; continue; }
                if (sub == "behind an overpass")
                {
                    behind++;
                    Row("M5d", sub, at, m, 0f, 0f, null, null, string.Format(BrI, "{0} at ({1:0.0}; {2:0.0}) on e{3}: a road crosses over {4:0} m up the road from it", note, pu.sign.pos.x, pu.sign.pos.y, pu.sign.edge, m));
                    continue;
                }
                if (sub == "through a deck") through++; else if (sub == "a billboard on a deck") onDeck++; else inBuilding++;
                string k = note + " " + sub; kinds[k] = kinds.TryGetValue(k, out int v) ? v + 1 : 1;
                Row("M5", sub, at, m, 0f, 0f, null, null, string.Format(BrI, "{0} at ({1:0.0}; {2:0.0}) ground {3:0.0} top {4:0.0}", note, pu.sign.pos.x, pu.sign.pos.y, pu.sign.ground, pu.sign.top));
            }
            var ks = new StringBuilder();
            foreach (var kv in kinds) ks.Append(ks.Length > 0 ? "; " : "").Append(kv.Key).Append(' ').Append(kv.Value);
            log.AppendLine(string.Format(BrI, "SANITY M5 {0} (things on or through a structure: {1} gantries / billboards with a post or leg up through a bridge deck, {2} billboards standing on a deck, {3} with a post or span inside a building; of {4} placed on the built tiles ({5} candidates their own tile does not draw); {6}; {7:0} s. Not read: street lamps, utility poles, signal poles, trees)",
                through + onDeck + inBuilding, through, onDeck, inBuilding, placed, dropped, ks, clock.Elapsed.TotalSeconds));
            log.AppendLine(string.Format(BrI, "SANITY M5d {0} (added in the round, apart from M5: ground-legged overhead signs within {1:0} m past an overpass over their own road, or {2:0} m before one - from the roads round them their legs read as through the bridge and their truss as on it)",
                behind, CitySigns.BarPastOverpassM, CitySigns.BarBeforeOverpassM));
            _ = lampsThrough; _ = whole;
        }
    }
}
