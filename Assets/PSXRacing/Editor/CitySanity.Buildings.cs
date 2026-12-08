using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEngine;
using PSXRacing.City;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// B1 - BUILDING FLOORS MEET THE GROUND (city faults round B, 2026-12-07;
    /// the owner on PC107: "Stores entrances are halfway underground").
    ///
    /// Builds every tile that draws a building that is not a house, the way
    /// the game does (CityMeshes.Build, the switches as set), and reads
    /// <see cref="CityMeshes.FloorAudit"/>: every ENTRANCE wall the build drew
    /// (a lettered shopfront's 6 m fronts, a strip centre's bays, an Uptown
    /// ground-floor bay's door, a fill box's front, and the street wall of
    /// every other building) with the floor it drew there. The SURFACE in
    /// front is the tile's own drawn ground and road meshes (lattice, verges,
    /// lots, walks, plazas, pavement), the highest one 1 m out of the wall,
    /// read every metre along it (outside the tile: the lattice, counted).
    ///   SUNK      the surface over the floor anywhere along an entrance
    ///             (the glass buried): > 0.15 m fails.
    ///   FLOATING  a door's floor over the surface at that door (the middle of
    ///             a shop front, a ground-floor bay's door), or a wall's foot
    ///             over the surface (air under it): > 0.15 m fails.
    /// One NEW build gives both rules: every record carries the floor the old
    /// rule (PSX_CITY_FLOORFIX=0) drew on the same wall; PSX_SANITY_B1_VERIFY=N
    /// builds N tiles both ways and checks those against the old build's own
    /// records, and that the road, ground, curb and barrier meshes - the line
    /// gate's input - are the same to the bit.
    /// Prints SANITY B1 lines, writes city_sanity_b1.txt / .csv / _worst.tsv.
    /// Headless: -executeMethod PSXRacing.EditorTools.CitySanity.RunBuildings
    /// (PSX_SANITY_B1_BOX "x0,z0,x1,z1" a box; PSX_SANITY_B1_MAXTILES a cap).
    /// </summary>
    public static partial class CitySanity
    {
        /// <summary>B1 alone (CitySanity.Run calls PartB1 with the other parts): its lines to city_sanity_b1.txt.</summary>
        public static void RunBuildings()
        {
            log = new StringBuilder();
            try { PartB1(); }
            catch (System.Exception ex) { Line("SANITY B1 FAILED (" + ex.GetType().Name + ": " + ex.Message + ")"); Debug.LogException(ex); }
            File.WriteAllText(Path.Combine(Root, "city_sanity_b1.txt"), log.ToString());
        }

        const float B1Tol = 0.15f;
        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

        sealed class B1Res
        {
            public int id; public byte kind; public bool core;
            public float sunkN = float.NegativeInfinity, floN = float.NegativeInfinity, sunkO = float.NegativeInfinity, floO = float.NegativeInfinity;
            public float plinthN = float.NegativeInfinity, worstN = float.NegativeInfinity;
            /// <summary>(Round B2) as built: a sample outside the tile read off the tile it lies in (PSX_SANITY_B1_NBR=1).</summary>
            public float sunkT = float.NegativeInfinity, floT = float.NegativeInfinity, sunkTO = float.NegativeInfinity, floTO = float.NegativeInfinity;
            public Vector2 atN, atO, nN, nO; public float floorN, floorO, surfN, surfO;
            public float wallLen;
        }

        /// <summary>The drawn surfaces of one tile (ground and roads meshes), a 4 m grid of their non-vertical triangles.</summary>
        sealed class B1Surf
        {
            const float Cell = 4f, Margin = 8f;
            const int N = 68;
            float x0, z0;
            readonly List<Vector3> v = new List<Vector3>(1 << 18);
            readonly List<int> tri = new List<int>(1 << 19);
            readonly List<int>[] cells = new List<int>[N * N];
            public B1Surf() { for (int i = 0; i < cells.Length; i++) cells[i] = new List<int>(8); }
            public void Reset(float tileX, float tileZ)
            {
                x0 = tileX - Margin; z0 = tileZ - Margin;
                v.Clear(); tri.Clear();
                foreach (var c in cells) c.Clear();
            }
            public void Add(Mesh m, Vector3 origin)
            {
                if (m == null) return;
                var vs = m.vertices; var ts = m.triangles;
                int b = v.Count;
                for (int i = 0; i < vs.Length; i++) v.Add(vs[i] + origin);
                for (int i = 0; i + 2 < ts.Length; i += 3)
                {
                    Vector3 p = v[b + ts[i]], q = v[b + ts[i + 1]], r = v[b + ts[i + 2]];
                    var nrm = Vector3.Cross(q - p, r - p);
                    float mag = nrm.magnitude;
                    if (mag < 1e-6f || Mathf.Abs(nrm.y) < 0.25f * mag) continue;   // a vertical face (a curb's, a wall's)
                    int ti = tri.Count;
                    tri.Add(b + ts[i]); tri.Add(b + ts[i + 1]); tri.Add(b + ts[i + 2]);
                    int cx0 = Mathf.Clamp((int)((Mathf.Min(p.x, Mathf.Min(q.x, r.x)) - x0) / Cell), 0, N - 1);
                    int cx1 = Mathf.Clamp((int)((Mathf.Max(p.x, Mathf.Max(q.x, r.x)) - x0) / Cell), 0, N - 1);
                    int cz0 = Mathf.Clamp((int)((Mathf.Min(p.z, Mathf.Min(q.z, r.z)) - z0) / Cell), 0, N - 1);
                    int cz1 = Mathf.Clamp((int)((Mathf.Max(p.z, Mathf.Max(q.z, r.z)) - z0) / Cell), 0, N - 1);
                    for (int cz = cz0; cz <= cz1; cz++)
                        for (int cx = cx0; cx <= cx1; cx++) cells[cz * N + cx].Add(ti);
                }
            }
            /// <summary>The highest drawn surface over (x, z) at or under yMax.</summary>
            public bool Top(float x, float z, float yMax, out float y)
            {
                y = float.NegativeInfinity;
                int cx = (int)((x - x0) / Cell), cz = (int)((z - z0) / Cell);
                if (cx < 0 || cz < 0 || cx >= N || cz >= N) return false;
                bool hit = false;
                foreach (int ti in cells[cz * N + cx])
                {
                    Vector3 a = v[tri[ti]], b = v[tri[ti + 1]], c = v[tri[ti + 2]];
                    float d = (b.z - c.z) * (a.x - c.x) + (c.x - b.x) * (a.z - c.z);
                    if (Mathf.Abs(d) < 1e-9f) continue;
                    float l1 = ((b.z - c.z) * (x - c.x) + (c.x - b.x) * (z - c.z)) / d;
                    float l2 = ((c.z - a.z) * (x - c.x) + (a.x - c.x) * (z - c.z)) / d;
                    float l3 = 1f - l1 - l2;
                    const float e = -1e-4f;
                    if (l1 < e || l2 < e || l3 < e) continue;
                    float yy = l1 * a.y + l2 * b.y + l3 * c.y;
                    if (yy > yMax) continue;
                    if (yy > y) { y = yy; hit = true; }
                }
                return hit;
            }
        }

        static int b1Samples, b1Fallback;
        /// <summary>The drawn surface over the rule's frontage ground (the lattice plane), in 5 cm bins from -1 m: what the rule does not see (a walk, a lot's grade).</summary>
        static readonly int[] b1Over = new int[60];

        static float B1Surface(B1Surf s, CityMap map, int tx, int tz, Vector2 p, float yMax) => B1Surface(s, map, tx, tz, p, yMax, out _);

        /// <summary><paramref name="outside"/>: the sample lies outside its building's tile (read as the lattice here).</summary>
        static float B1Surface(B1Surf s, CityMap map, int tx, int tz, Vector2 p, float yMax, out bool outside)
        {
            b1Samples++;
            bool inTile = Mathf.FloorToInt(p.x / CityMeshes.TileSize) == tx && Mathf.FloorToInt(p.y / CityMeshes.TileSize) == tz;
            outside = !inTile;
            if (inTile && s.Top(p.x, p.y, yMax, out float y))
            {
                b1Over[Mathf.Clamp(Mathf.FloorToInt((y - CityMeshes.FrontGround(map, p.x, p.y) + 1f) / 0.05f), 0, b1Over.Length - 1)]++;
                return y;
            }
            b1Fallback++;
            return CityMeshes.LatticeAt(map, p.x, p.y);
        }

        // ---- (round B2) the as-built reading of the samples outside their building's tile ----
        // B1 reads a sample that lies outside the tile drawing its building as the lattice (the tile's own meshes
        // end at its edge): 8-10 % of the samples, where the neighbouring tile may draw a walk, its backing or a lot
        // over it. PSX_SANITY_B1_NBR=1 reads each of them again off the tile it lies in, built for it (or read when
        // that tile is built later in the pass), and prints "B1 as built" BESIDE the B1 class, which keeps its own
        // definition (the class is never redefined to fit a fix).
        struct B1Def { public int id; public float floor, foot, floorOld, footOld, yMax; public bool doorMid; public Vector2 p; }
        static bool b1Nbr;
        static readonly Dictionary<long, List<B1Def>> b1Deferred = new Dictionary<long, List<B1Def>>();
        static int b1DefSamples, b1DefTilesLater, b1DefTilesExtra, b1DefNoSurface;

        static long B1TileKey(Vector2 p) => ((long)Mathf.FloorToInt(p.x / CityMeshes.TileSize) << 32) ^ (uint)Mathf.FloorToInt(p.y / CityMeshes.TileSize);

        /// <summary>One sample into a building's as-built ("T") worst, under both rules.</summary>
        static void B1Acc(B1Res b, float y, float floor, float foot, float floorOld, float footOld, bool doorMid)
        {
            float sk = y - floor, fl = foot - y;
            if (doorMid) fl = Mathf.Max(fl, floor - y);
            b.sunkT = Mathf.Max(b.sunkT, sk); b.floT = Mathf.Max(b.floT, fl);
            float so = y - floorOld, fo = footOld - y;
            if (doorMid) fo = Mathf.Max(fo, floorOld - y);
            b.sunkTO = Mathf.Max(b.sunkTO, so); b.floTO = Mathf.Max(b.floTO, fo);
        }

        /// <summary>The deferred samples lying in this tile, read off its drawn surface (else the lattice).</summary>
        static void B1EvalDeferred(long key, B1Surf s, CityMap map, Dictionary<int, B1Res> res)
        {
            if (!b1Deferred.TryGetValue(key, out var list)) return;
            foreach (var d in list)
            {
                if (!res.TryGetValue(d.id, out var b)) continue;
                float y;
                if (!s.Top(d.p.x, d.p.y, d.yMax, out y)) { y = CityMeshes.LatticeAt(map, d.p.x, d.p.y); b1DefNoSurface++; }
                B1Acc(b, y, d.floor, d.foot, d.floorOld, d.footOld, d.doorMid);
            }
            b1Deferred.Remove(key);
        }

        static string B1OverText()
        {
            long n = 0; foreach (int c in b1Over) n += c;
            if (n == 0) return "no samples";
            var sb = new StringBuilder();
            float[] qs = { 0.05f, 0.5f, 0.9f, 0.99f };
            long acc = 0; int qi = 0;
            for (int i = 0; i < b1Over.Length && qi < qs.Length; i++)
            {
                acc += b1Over[i];
                while (qi < qs.Length && acc >= qs[qi] * n) { sb.Append($"p{qs[qi] * 100:0} {(i + 1) * 0.05f - 1f:+0.00;-0.00} m, "); qi++; }
            }
            long over10 = 0, over20 = 0;
            for (int i = 0; i < b1Over.Length; i++) { float lo = i * 0.05f - 1f; if (lo >= 0.10f - 1e-4f) over10 += b1Over[i]; if (lo >= 0.20f - 1e-4f) over20 += b1Over[i]; }
            sb.Append($"over +0.10 m {over10 * 100f / n:0.0}%, over +0.20 m {over20 * 100f / n:0.0}%");
            return sb.ToString();
        }

        static bool B1DoorKind(byte k) => k == CityMeshes.FloorKindShopsCore || k == CityMeshes.FloorKindShopsCov || k == CityMeshes.FloorKindGf || k == CityMeshes.FloorKindFillShop;

        /// <summary>One record against the drawn surface: its building's worst, under both rules.</summary>
        static void B1Eval(in CityMeshes.FloorRec r, B1Surf s, CityMap map, int tx, int tz, B1Res b)
        {
            float len = Vector2.Distance(r.a, r.c);
            if (len < 0.05f) return;
            b.wallLen = Mathf.Max(b.wallLen, len);
            float yMax = Mathf.Max(r.floor, r.floorOld) + 8f;
            bool door = B1DoorKind(r.kind);
            float s0, s1;
            if (r.t0 == r.t1) { s0 = s1 = r.t0 * len; }
            else
            {
                s0 = r.t0 * len; s1 = r.t1 * len;
                float inset = Mathf.Min(0.5f, len * 0.25f);
                if (r.t0 <= 0f) s0 = Mathf.Max(s0, inset);
                if (r.t1 >= 1f) s1 = Mathf.Min(s1, len - inset);
                if (s1 < s0) s0 = s1 = (r.t0 + r.t1) * 0.5f * len;
            }
            var dir = (r.c - r.a) / len;
            int k = s1 > s0 ? Mathf.Max(2, Mathf.CeilToInt(s1 - s0)) : 0;
            for (int j = 0; j <= k; j++)
            {
                float sm = k == 0 ? s0 : Mathf.Lerp(s0, s1, j / (float)k);
                var p = r.a + dir * sm + r.n * CityMeshes.FrontOutM;
                float y = B1Surface(s, map, tx, tz, p, yMax, out bool outside);
                bool mid = k == 0 || j * 2 == k || (k % 2 == 1 && (j * 2 == k - 1));
                // (round B2) the as-built reading: the same sample, or - outside the tile - read off its own tile later
                if (outside && b1Nbr)
                {
                    long key = B1TileKey(p);
                    if (!b1Deferred.TryGetValue(key, out var dl)) b1Deferred[key] = dl = new List<B1Def>();
                    dl.Add(new B1Def { id = r.id, floor = r.floor, foot = r.foot, floorOld = r.floorOld, footOld = r.footOld, yMax = yMax, doorMid = door && mid, p = p });
                    b1DefSamples++;
                }
                else B1Acc(b, y, r.floor, r.foot, r.floorOld, r.footOld, door && mid);
                // NEW (as built)
                float sk = y - r.floor;
                float fl = r.foot - y;
                if (door && mid) fl = Mathf.Max(fl, r.floor - y);
                b.sunkN = Mathf.Max(b.sunkN, sk);
                b.floN = Mathf.Max(b.floN, fl);
                if (Mathf.Max(sk, fl) > b.worstN) { b.worstN = Mathf.Max(sk, fl); b.atN = p; b.nN = r.n; b.floorN = r.floor; b.surfN = y; }
                b.plinthN = Mathf.Max(b.plinthN, r.floor - y);
                // OLD (the old rule's floor on the same wall)
                float so = y - r.floorOld;
                if (so > b.sunkO) { b.sunkO = so; b.atO = p; b.nO = r.n; b.floorO = r.floorOld; b.surfO = y; }
                float fo = r.footOld - y;
                if (door && mid) fo = Mathf.Max(fo, r.floorOld - y);
                if (fo > b.floO) b.floO = fo;
            }
        }

        static ulong B1Hash(Mesh m, ulong h)
        {
            if (m == null) return h ^ 0x9E3779B97F4A7C15UL;
            unchecked
            {
                foreach (var p in m.vertices)
                {
                    h = (h ^ (uint)System.BitConverter.SingleToInt32Bits(p.x)) * 1099511628211UL;
                    h = (h ^ (uint)System.BitConverter.SingleToInt32Bits(p.y)) * 1099511628211UL;
                    h = (h ^ (uint)System.BitConverter.SingleToInt32Bits(p.z)) * 1099511628211UL;
                }
                foreach (int t in m.triangles) h = (h ^ (uint)t) * 1099511628211UL;
            }
            return h;
        }

        static ulong B1RoadHash(CityMeshes.TileMeshes tm)
        {
            ulong h = 1469598103934665603UL;
            foreach (var m in new[] { tm.ground, tm.roads, tm.kerbs, tm.barriers, tm.water, tm.banks, tm.guardrails, tm.lampPosts }) h = B1Hash(m, h);
            return h;
        }

        /// <summary>(Round B2) what the line gate reads of a tile: the roads, kerbs, barriers, guardrails and lamps, and the
        /// ground mesh's WALK submesh only (CityAudit.LgCollect2's curb vertices) - the raised walks lie in its Pavement.</summary>
        static ulong B1GateHash(CityMeshes.TileMeshes tm)
        {
            ulong h = 1469598103934665603UL;
            foreach (var m in new[] { tm.roads, tm.kerbs, tm.barriers, tm.water, tm.banks, tm.guardrails, tm.lampPosts }) h = B1Hash(m, h);
            if (tm.ground != null && tm.groundSlots != null)
            {
                var v = tm.ground.vertices;
                unchecked
                {
                    for (int sm = 0; sm < tm.groundSlots.Length; sm++)
                    {
                        if (tm.groundSlots[sm] != CityMeshes.Slot.Sidewalk) continue;
                        foreach (int i in tm.ground.GetTriangles(sm))
                        {
                            var p = v[i];
                            h = (h ^ (uint)System.BitConverter.SingleToInt32Bits(p.x)) * 1099511628211UL;
                            h = (h ^ (uint)System.BitConverter.SingleToInt32Bits(p.y)) * 1099511628211UL;
                            h = (h ^ (uint)System.BitConverter.SingleToInt32Bits(p.z)) * 1099511628211UL;
                        }
                    }
                }
            }
            return h;
        }

        static void B1Drop(CityMeshes.TileMeshes tm)
        {
            foreach (var m in new[] { tm.ground, tm.roads, tm.barriers, tm.kerbs, tm.water, tm.banks, tm.buildings, tm.buildingCollider, tm.lampPosts, tm.guardrails })
                if (m != null) Object.DestroyImmediate(m);
        }

        static long B1Tris(Mesh m)
        {
            if (m == null) return 0;
            long n = 0;
            for (int i = 0; i < m.subMeshCount; i++) n += (long)m.GetIndexCount(i);
            return n / 3;
        }

        static string B1Key(in CityMeshes.FloorRec r) =>
            string.Format(Inv, "{0}|{1}|{2:0.0}|{3:0.0}|{4:0.000}", r.id, r.kind, r.a.x, r.a.y, r.t0);

        /// <summary>N tiles of the pass: the investigation's worst sites and his candidates (+ PSX_SANITY_B1_VERIFY_FI), then an even spread.</summary>
        static List<Vector2Int> B1PickTiles(CityMap map, List<Vector2Int> tiles, int n)
        {
            float T = CityMeshes.TileSize;
            var vt = new List<Vector2Int>();
            var vfi = new List<int> { 26114, 32369, 1, 18310, 11639, 15164, 15246, 49 };
            foreach (var sfi in (System.Environment.GetEnvironmentVariable("PSX_SANITY_B1_VERIFY_FI") ?? "").Split(','))
                if (int.TryParse(sfi.Trim(), out int xfi) && xfi >= 0) vfi.Add(xfi);
            foreach (int fi in vfi)
                if (fi < map.footprints.Length)
                {
                    var c = map.footprints[fi].centre;
                    var t = new Vector2Int(Mathf.FloorToInt(c.x / T), Mathf.FloorToInt(c.y / T));
                    if (!vt.Contains(t)) vt.Add(t);
                }
            int step = Mathf.Max(1, tiles.Count / Mathf.Max(1, n - vt.Count));
            for (int i = step / 2; i < tiles.Count && vt.Count < n; i += step) if (!vt.Contains(tiles[i])) vt.Add(tiles[i]);
            return vt;
        }

        /// <summary>
        /// (Round B2 fix, the review's D4) ROUND L's G1 / G2 on tiles built PC108 (PSX_CITY_FLOORFIX_DRAWN=0) and NEW (the
        /// switches as set), in turn (PC108 first on even tiles): CitySanity.Lots.cs LtMeasure, which rasterises the
        /// buildings mesh as "under a building" (G1 counts it, G2 skips it), so the shop runs' splits - each run's canopy
        /// inset 0.4 m, none under 4 m (EmitStorefront) - can move both. PSX_SANITY_B1_G=N tiles (the verify's sites first).
        /// </summary>
        static void B1GroundCheck(CityMap map, CityMeshes.Trims trims, Dictionary<long, List<CityBuildings.B>> buildings, List<Vector2Int> gt)
        {
            bool keepFix = CityMeshes.FloorFixOn, keepD = CityMeshes.FloorDrawnOn;
            var acc = new double[2, 7];   // lattice m2, G1, G1 under a road/lot/walk, G1 under a building, G1 lattice twice, G2 holes, G2 slivers
            var bt = new long[2];
            int differG1 = 0, differG2 = 0; double maxDG1 = 0, maxDG2 = 0; string worstG1 = "", worstG2 = "";
            int sameRoads = 0, sameGate = 0;
            var clock = System.Diagnostics.Stopwatch.StartNew();
            try
            {
                CityMeshes.FloorFixOn = true;
                CityMeshes.FloorAudit = null;
                int ti = 0;
                foreach (var t in gt)
                {
                    var one = new LtTile[2];
                    var hr = new ulong[2]; var hg = new ulong[2];
                    for (int pass = 0; pass < 2; pass++)
                    {
                        int s = (pass == 0) == (ti % 2 == 0) ? 0 : 1;   // 0 PC108, 1 NEW
                        CityMeshes.FloorDrawnOn = s == 1 && keepD;
                        var tm = CityMeshes.Build(map, trims, buildings, t.x, t.y);
                        if (tm == null) continue;
                        bt[s] += B1Tris(tm.buildings);
                        hr[s] = B1RoadHash(tm); hg[s] = B1GateHash(tm);
                        one[s] = LtMeasure(tm);
                        LtDestroy(tm);
                        var r = one[s];
                        acc[s, 0] += r.latM2; acc[s, 1] += r.g1M2; acc[s, 2] += r.g1RoadM2; acc[s, 3] += r.g1BldM2; acc[s, 4] += r.g1TwiceM2; acc[s, 5] += r.holeM2; acc[s, 6] += r.sliverM2;
                    }
                    ti++;
                    if (hr[0] == hr[1]) sameRoads++;
                    if (hg[0] == hg[1]) sameGate++;
                    double d1 = one[1].g1M2 - one[0].g1M2, d2 = (one[1].holeM2 + one[1].sliverM2) - (one[0].holeM2 + one[0].sliverM2);
                    if (System.Math.Abs(d1) > 1e-6) { differG1++; if (System.Math.Abs(d1) > System.Math.Abs(maxDG1)) { maxDG1 = d1; worstG1 = $"tile ({t.x}, {t.y})"; } }
                    if (System.Math.Abs(d2) > 1e-6) { differG2++; if (System.Math.Abs(d2) > System.Math.Abs(maxDG2)) { maxDG2 = d2; worstG2 = $"tile ({t.x}, {t.y})"; } }
                }
            }
            finally
            {
                CityMeshes.FloorFixOn = keepFix;
                CityMeshes.FloorDrawnOn = keepD;
            }
            Line(string.Format(Inv, "B1 round L's ground check on {0} tiles (the verify's sites + an even spread of the building tiles), each built PC108 (PSX_CITY_FLOORFIX_DRAWN=0) | NEW, 0.5 m raster (CitySanity.Lots LtMeasure), {1:0} s; PC108 | NEW: the road, ground, curb, barrier, water, rail and lamp meshes identical to the bit on {2}/{0} tiles, what the line gate reads on {3}/{0}:", gt.Count, clock.Elapsed.TotalSeconds, sameRoads, sameGate));
            Line(string.Format(Inv, "  G1 stacked ground m2 PC108 {0:0.0} | NEW {1:0.0} ({2:+0.0;-0.0}; under a road/lot/walk {3:0.0} | {4:0.0}, under a building {5:0.0} | {6:0.0}, lattice twice {7:0.0} | {8:0.0}); G1 differs on {9} tiles, the most {10:+0.00;-0.00} m2 ({11})",
                acc[0, 1], acc[1, 1], acc[1, 1] - acc[0, 1], acc[0, 2], acc[1, 2], acc[0, 3], acc[1, 3], acc[0, 4], acc[1, 4], differG1, maxDG1, worstG1));
            Line(string.Format(Inv, "  G2 holes m2 PC108 {0:0.00} | NEW {1:0.00} ({2:+0.00;-0.00}; nothing drawn {3:0.00} | {4:0.00}, lattice seen in a gap under 1 m {5:0.00} | {6:0.00}); G2 differs on {7} tiles, the most {8:+0.00;-0.00} m2 ({9}); lattice drawn {10:0} | {11:0} m2; building triangles {12} | {13}",
                acc[0, 5] + acc[0, 6], acc[1, 5] + acc[1, 6], acc[1, 5] + acc[1, 6] - acc[0, 5] - acc[0, 6], acc[0, 5], acc[1, 5], acc[0, 6], acc[1, 6], differG2, maxDG2, worstG2, acc[0, 0], acc[1, 0], bt[0], bt[1]));
        }

        public static void PartB1()
        {
            var map = CityMap.Get();
            if (map == null) { Line("SANITY B1 FAILED (no city map)"); return; }
            var clock = System.Diagnostics.Stopwatch.StartNew();
            var trims = CityMeshes.NodeTrims(map);
            var buildings = CityBuildings.Precompute(map);
            float T = CityMeshes.TileSize;

            // the box (a place) or the whole city
            bool box = false; float bx0 = 0, bz0 = 0, bx1 = 0, bz1 = 0;
            var bs = System.Environment.GetEnvironmentVariable("PSX_SANITY_B1_BOX");
            if (!string.IsNullOrEmpty(bs))
            {
                var p = bs.Split(',');
                if (p.Length == 4) { box = true; bx0 = float.Parse(p[0], Inv); bz0 = float.Parse(p[1], Inv); bx1 = float.Parse(p[2], Inv); bz1 = float.Parse(p[3], Inv); }
            }
            bool InBox(Vector2 q) => !box || (q.x >= bx0 && q.x <= bx1 && q.y >= bz0 && q.y <= bz1);

            // the tiles that draw a building that is not a house (footprints by their centre, CityBuildings' boxes)
            var tileSet = new HashSet<long>();
            var tiles = new List<Vector2Int>();
            void AddTile(Vector2 q)
            {
                int tx = Mathf.FloorToInt(q.x / T), tz = Mathf.FloorToInt(q.y / T);
                if (tileSet.Add(((long)tx << 32) ^ (uint)tz)) tiles.Add(new Vector2Int(tx, tz));
            }
            int cand = 0;
            foreach (var f in map.footprints)
            {
                if (f.propKind != 0 || f.hidden || f.style == 3 || f.gable || !InBox(f.centre)) continue;
                cand++; AddTile(f.centre);
            }
            int boxes = 0;
            if (buildings != null)
                foreach (var kv in buildings)
                    foreach (var b in kv.Value)
                        if (b.kind == 0 && !b.gable && InBox(b.pos)) { boxes++; AddTile(b.pos); }
            tiles.Sort((x, y) => x.y != y.y ? x.y.CompareTo(y.y) : x.x.CompareTo(y.x));
            int allTiles = tiles.Count;
            // a long city in two holds of the shared sandbox: PSX_SANITY_B1_SKIP tiles skipped, PSX_SANITY_B1_MAXMIN minutes at most (the CSVs merge)
            int skip = int.TryParse(System.Environment.GetEnvironmentVariable("PSX_SANITY_B1_SKIP"), out int sk0) && sk0 > 0 ? Mathf.Min(sk0, tiles.Count) : 0;
            if (skip > 0) tiles.RemoveRange(0, skip);
            float maxMin = float.TryParse(System.Environment.GetEnvironmentVariable("PSX_SANITY_B1_MAXMIN"), NumberStyles.Float, Inv, out float mm) && mm > 0 ? mm : float.MaxValue;
            // (round B2 fix) PSX_SANITY_B1_JOBMIN: the whole editor job's minutes from its start (a shared sandbox's hold, the
            // pictures first): the pass stops in time for the as-built reads and the report to be written
            float jobMin = float.TryParse(System.Environment.GetEnvironmentVariable("PSX_SANITY_B1_JOBMIN"), NumberStyles.Float, Inv, out float jm0) && jm0 > 0 ? jm0 : 0f;
            var procStart = System.Diagnostics.Process.GetCurrentProcess().StartTime;
            double JobLeft() => jobMin > 0 ? jobMin - (System.DateTime.Now - procStart).TotalMinutes : double.MaxValue;
            int maxTiles = int.TryParse(System.Environment.GetEnvironmentVariable("PSX_SANITY_B1_MAXTILES"), out int mt) && mt > 0 ? mt : int.MaxValue;
            if (tiles.Count > maxTiles) tiles.RemoveRange(maxTiles, tiles.Count - maxTiles);
            Line($"B1 setup: {cand} footprints (not houses, not models) + {boxes} fill boxes on {tiles.Count} tiles{(box ? " (box " + bs + ")" : " (the whole city)")}; map + trims + lots {clock.ElapsedMilliseconds} ms; FLOORFIX switch default {(CityMeshes.FloorFixOn ? "ON" : "OFF")}");

            bool keepFix = CityMeshes.FloorFixOn, keepDrawnP = CityMeshes.FloorDrawnOn;
            var surf = new B1Surf();
            var res = new Dictionary<int, B1Res>();
            var verifyLines = new List<string>();
            try
            {
                // ---- VERIFY: N tiles built both ways ----
                int nVerify = int.TryParse(System.Environment.GetEnvironmentVariable("PSX_SANITY_B1_VERIFY"), out int nv) ? nv : 0;
                if (nVerify > 0 && tiles.Count > 0)
                {
                    var vt = new List<Vector2Int>();
                    // the investigation's worst sites and his candidates first, then an even spread
                    var vfi = new List<int> { 26114, 32369, 1, 18310, 11639, 15164, 15246, 49 };
                    // (round B2) PSX_SANITY_B1_VERIFY_FI="a,b,...": more footprints whose tiles are verified (the raised walks' strip centres)
                    foreach (var sfi in (System.Environment.GetEnvironmentVariable("PSX_SANITY_B1_VERIFY_FI") ?? "").Split(','))
                        if (int.TryParse(sfi.Trim(), out int xfi) && xfi >= 0) vfi.Add(xfi);
                    foreach (int fi in vfi)
                        if (fi < map.footprints.Length)
                        {
                            var c = map.footprints[fi].centre;
                            var t = new Vector2Int(Mathf.FloorToInt(c.x / T), Mathf.FloorToInt(c.y / T));
                            if (!vt.Contains(t)) vt.Add(t);
                        }
                    int step = Mathf.Max(1, tiles.Count / Mathf.Max(1, nVerify - vt.Count));
                    for (int i = step / 2; i < tiles.Count && vt.Count < nVerify; i += step) if (!vt.Contains(tiles[i])) vt.Add(tiles[i]);
                    long msO = 0, msN = 0, trisO = 0, trisN = 0, subO = 0, subN = 0, vertsO = 0, vertsN = 0;
                    int sameRoads = 0, matched = 0, unmatched = 0, oldOnly = 0;
                    float maxDF = 0f, maxDFoot = 0f; string worstD = "";
                    var oldRecs = new Dictionary<string, CityMeshes.FloorRec>();
                    List<CityMeshes.FloorRec> newRecs = null;
                    int vi = 0;
                    int sameGate = 0;
                    foreach (var t in vt)
                    {
                        ulong hO = 0, hN = 0, gO = 0, gN = 0;
                        // the two builds in turn, OLD first on even tiles and NEW first on odd (the first build of a tile warms its sections)
                        for (int pass = 0; pass < 2; pass++)
                        {
                            bool fix = (pass == 0) == (vi % 2 == 1);
                            CityMeshes.FloorFixOn = fix;
                            CityMeshes.FloorAudit = new List<CityMeshes.FloorRec>();
                            var sw = System.Diagnostics.Stopwatch.StartNew();
                            var tmB = CityMeshes.Build(map, trims, buildings, t.x, t.y);
                            long bms = sw.ElapsedMilliseconds;
                            ulong h = B1RoadHash(tmB), g = B1GateHash(tmB);
                            long tr = B1Tris(tmB.buildings); int sbm = tmB.buildings != null ? tmB.buildings.subMeshCount : 0; int vx = tmB.buildings != null ? tmB.buildings.vertexCount : 0;
                            if (fix) { msN += bms; hN = h; gN = g; trisN += tr; subN += sbm; vertsN += vx; newRecs = CityMeshes.FloorAudit; }
                            else { msO += bms; hO = h; gO = g; trisO += tr; subO += sbm; vertsO += vx; oldRecs.Clear(); foreach (var r in CityMeshes.FloorAudit) oldRecs[B1Key(r)] = r; }
                            B1Drop(tmB);
                        }
                        vi++;
                        if (hO == hN) sameRoads++;
                        if (gO == gN) sameGate++;
                        var seen = new HashSet<string>();
                        foreach (var r in newRecs)
                        {
                            string key = B1Key(r);
                            if (oldRecs.TryGetValue(key, out var o))
                            {
                                matched++; seen.Add(key);
                                float df = Mathf.Abs(o.floor - r.floorOld), dfo = Mathf.Abs(o.foot - r.footOld);
                                if (df > maxDF) { maxDF = df; worstD = $"id {r.id} kind {r.kind} at ({r.a.x:0.0},{r.a.y:0.0}) old built {o.floor:0.000} recorded {r.floorOld:0.000}"; }
                                maxDFoot = Mathf.Max(maxDFoot, dfo);
                            }
                            else if (r.kind != CityMeshes.FloorKindShopsCore && r.kind != CityMeshes.FloorKindShopsCov && r.kind != CityMeshes.FloorKindFillShop) unmatched++;
                        }
                        foreach (var kv in oldRecs) if (!seen.Contains(kv.Key) && kv.Value.kind != CityMeshes.FloorKindShopsCore && kv.Value.kind != CityMeshes.FloorKindShopsCov && kv.Value.kind != CityMeshes.FloorKindFillShop) oldOnly++;
                    }
                    verifyLines.Add($"B1 verify ({vt.Count} tiles built both ways, the worst sites + an even spread): road, ground, curb, barrier, water, rail and lamp meshes identical to the bit on {sameRoads}/{vt.Count} tiles; what the line gate reads (those, the ground's walk submesh, not its Pavement where the raised walks lie) on {sameGate}/{vt.Count}");
                    verifyLines.Add($"B1 verify: the old rule's floors recorded by the NEW build vs the OLD build's own: {matched} walls matched, max |floor diff| {maxDF:0.000} m, max |foot diff| {maxDFoot:0.000} m{(worstD.Length > 0 ? " (" + worstD + ")" : "")}; unmatched (not shop runs) new {unmatched} old {oldOnly}");
                    verifyLines.Add($"B1 cost on those tiles OLD | NEW: build {msO} | {msN} ms ({(msN - msO) * 100f / Mathf.Max(1, msO):+0.0;-0.0}%), building triangles {trisO} | {trisN} ({(trisN - trisO) * 100f / Mathf.Max(1, trisO):+0.00;-0.00}%), building vertices {vertsO} | {vertsN}, building submeshes (draws) {subO} | {subN}");
                    foreach (var l in verifyLines) Line(l);
                }

                // ---- (round B2 fix, the review's D4) round L's G1 / G2 on tiles built PC108 | NEW ----
                int nG = int.TryParse(System.Environment.GetEnvironmentVariable("PSX_SANITY_B1_G"), out int ng) ? ng : 0;
                if (nG > 0 && tiles.Count > 0) B1GroundCheck(map, trims, buildings, B1PickTiles(map, tiles, nG));

                // ---- THE WHOLE PASS: every tile, NEW as built (both rules' floors in each record) ----
                CityMeshes.FloorFixOn = string.IsNullOrEmpty(System.Environment.GetEnvironmentVariable("PSX_SANITY_B1_MODE")) ? true : System.Environment.GetEnvironmentVariable("PSX_SANITY_B1_MODE") != "0";
                // (round B2 fix) PSX_SANITY_B1_DRAWN=0 / 1: the whole pass alone with PSX_CITY_FLOORFIX_DRAWN off / on (PC108's
                // as-built pass in the same editor as NEW's pictures)
                string b1Drawn = System.Environment.GetEnvironmentVariable("PSX_SANITY_B1_DRAWN");
                if (b1Drawn == "0") CityMeshes.FloorDrawnOn = false; else if (b1Drawn == "1") CityMeshes.FloorDrawnOn = true;
                CityMeshes.FloorAudit = new List<CityMeshes.FloorRec>(1 << 16);
                b1Samples = 0; b1Fallback = 0; System.Array.Clear(b1Over, 0, b1Over.Length);
                CityMeshes.FloorDrawnStats.Reset();
                b1Nbr = System.Environment.GetEnvironmentVariable("PSX_SANITY_B1_NBR") == "1";
                b1Deferred.Clear(); b1DefSamples = b1DefTilesLater = b1DefTilesExtra = b1DefNoSurface = 0;
                long ms = 0, tris = 0, subs = 0; int done = 0;
                var sw2 = System.Diagnostics.Stopwatch.StartNew();
                float nbrCap = float.TryParse(System.Environment.GetEnvironmentVariable("PSX_SANITY_B1_NBRMIN"), NumberStyles.Float, Inv, out float nm0) && nm0 > 0 ? nm0 : 8f;
                foreach (var t in tiles)
                {
                    if (sw2.Elapsed.TotalMinutes > maxMin || JobLeft() < (b1Nbr ? nbrCap : 0f) + 1.0) break;
                    int r0 = CityMeshes.FloorAudit.Count;
                    var sw = System.Diagnostics.Stopwatch.StartNew();
                    var tm = CityMeshes.Build(map, trims, buildings, t.x, t.y);
                    ms += sw.ElapsedMilliseconds;
                    tris += B1Tris(tm.buildings); subs += tm.buildings != null ? tm.buildings.subMeshCount : 0;
                    int r1 = CityMeshes.FloorAudit.Count;
                    long tkey = ((long)t.x << 32) ^ (uint)t.y;
                    bool wantDef = b1Nbr && b1Deferred.ContainsKey(tkey);
                    if (r1 > r0 || wantDef)
                    {
                        surf.Reset(t.x * T, t.y * T);
                        surf.Add(tm.ground, tm.origin);
                        surf.Add(tm.roads, tm.origin);
                        for (int i = r0; i < r1; i++)
                        {
                            var r = CityMeshes.FloorAudit[i];
                            if (!res.TryGetValue(r.id, out var b)) res[r.id] = b = new B1Res { id = r.id, kind = r.kind, core = r.core };
                            B1Eval(r, surf, map, t.x, t.y, b);
                        }
                        if (wantDef) { b1DefTilesLater++; B1EvalDeferred(tkey, surf, map, res); }
                    }
                    B1Drop(tm);
                    CityMeshes.FloorAudit.Clear();
                    if (++done % 500 == 0)
                    {
                        Debug.Log($"[CitySanity] B1 {done}/{tiles.Count} tiles, {res.Count} buildings, {sw2.Elapsed.TotalMinutes:0.0} min");
                        System.GC.Collect();
                    }
                }
                Line($"B1 pass: tiles {skip}..{skip + done} of {allTiles}{(skip + done < allTiles ? " (PARTIAL: PSX_SANITY_B1_SKIP=" + (skip + done) + " for the rest)" : " (all)")} built in {ms / 1000f:0.0} s (FLOORFIX={(CityMeshes.FloorFixOn ? 1 : 0)} as built), {res.Count} buildings with an entrance wall, {b1Samples} surface samples ({b1Fallback * 100f / Mathf.Max(1, b1Samples):0.00}% outside the tile or over no drawn surface: the lattice), building triangles {tris}, building submeshes {subs}, {sw2.Elapsed.TotalMinutes:0.0} min");
                // (round B2) the samples outside their tile whose tile came earlier in the pass (or draws no building): built now
                if (b1Nbr)
                {
                    float nbrMax = float.TryParse(System.Environment.GetEnvironmentVariable("PSX_SANITY_B1_NBRMIN"), NumberStyles.Float, Inv, out float nm) && nm > 0 ? nm : 8f;
                    var sw3 = System.Diagnostics.Stopwatch.StartNew();
                    var keys = new List<long>(b1Deferred.Keys);
                    keys.Sort();
                    int left = 0;
                    foreach (long key in keys)
                    {
                        if (sw3.Elapsed.TotalMinutes > nbrMax || JobLeft() < 0.8) { left += b1Deferred[key].Count; continue; }
                        int tx = (int)(key >> 32), tz = (int)(uint)(key & 0xFFFFFFFF);
                        CityMeshes.FloorAudit = null;   // (the neighbour's own buildings are not recorded twice)
                        var tm = CityMeshes.Build(map, trims, buildings, tx, tz);
                        surf.Reset(tx * T, tz * T);
                        surf.Add(tm.ground, tm.origin);
                        surf.Add(tm.roads, tm.origin);
                        B1EvalDeferred(key, surf, map, res);
                        B1Drop(tm);
                        b1DefTilesExtra++;
                        if (b1DefTilesExtra % 500 == 0) { Debug.Log($"[CitySanity] B1 as built: {b1DefTilesExtra} neighbour tiles, {sw3.Elapsed.TotalMinutes:0.0} min"); System.GC.Collect(); }
                    }
                    // (any left past the cap: read as the lattice, as B1 reads them, and counted)
                    foreach (var kv in b1Deferred)
                        foreach (var d in kv.Value)
                            if (res.TryGetValue(d.id, out var b)) B1Acc(b, CityMeshes.LatticeAt(map, d.p.x, d.p.y), d.floor, d.foot, d.floorOld, d.footOld, d.doorMid);
                    b1Deferred.Clear();
                    Line($"B1 as built (PSX_SANITY_B1_NBR=1): {b1DefSamples} samples outside their building's tile read off the tile they lie in - {b1DefTilesLater} tiles read as the pass built them, {b1DefTilesExtra} built for them ({sw3.Elapsed.TotalMinutes:0.0} min), {b1DefNoSurface} over no drawn surface (the lattice), {left} past the time cap (the lattice)");
                }
                Line($"B1 the drawn surface 1 m out over the rule's lattice frontage (what the floor rule does not see: walks, lot grades): {B1OverText()}");
                Line($"B1 (round B2) PSX_CITY_FLOORFIX_DRAWN {(CityMeshes.FloorDrawnOn ? "ON" : "OFF")} as built: {CityMeshes.FloorDrawnStats.Line()}");
            }
            finally
            {
                CityMeshes.FloorAudit = null;
                CityMeshes.FloorFixOn = keepFix;
                CityMeshes.FloorDrawnOn = keepDrawnP;
            }

            // ---- THE REPORT ----
            int nk = CityMeshes.FloorKindNames.Length;
            var n = new int[nk]; var sO = new int[nk, 4]; var sN = new int[nk, 4]; var fO = new int[nk, 2]; var fN = new int[nk, 2]; var bO = new int[nk]; var bN = new int[nk]; var pl = new int[nk];
            float[] tiers = { B1Tol, 0.5f, 1f, 2f };
            foreach (var b in res.Values)
            {
                int k = b.kind;
                n[k]++;
                for (int i = 0; i < 4; i++) { if (b.sunkO > tiers[i]) sO[k, i]++; if (b.sunkN > tiers[i]) sN[k, i]++; }
                if (b.floO > B1Tol) fO[k, 0]++; if (b.floO > 0.5f) fO[k, 1]++;
                if (b.floN > B1Tol) fN[k, 0]++; if (b.floN > 0.5f) fN[k, 1]++;
                if (b.sunkO > B1Tol || b.floO > B1Tol) bO[k]++;
                if (b.sunkN > B1Tol || b.floN > B1Tol) bN[k]++;
                if (b.plinthN > 1.5f) pl[k]++;
            }
            int Sum(int[] a) { int s = 0; foreach (int x in a) s += x; return s; }
            int Sum2(int[,] a, int j) { int s = 0; for (int i = 0; i < nk; i++) s += a[i, j]; return s; }
            int total = Sum(n);
            Line($"SANITY B1 {Sum(bN)} (entrance floors sunk or floating > 0.15 m against the drawn surface 1 m in front of the doors, FLOORFIX=1; OLD rule {Sum(bO)}; of {total} non-house buildings with an entrance wall; " +
                 $"sunk > 0.15 OLD {Sum2(sO, 0)} | NEW {Sum2(sN, 0)}, > 0.5 {Sum2(sO, 1)} | {Sum2(sN, 1)}, > 1 {Sum2(sO, 2)} | {Sum2(sN, 2)}, > 2 {Sum2(sO, 3)} | {Sum2(sN, 3)}; " +
                 $"floating > 0.15 OLD {Sum2(fO, 0)} | NEW {Sum2(fN, 0)}, > 0.5 {Sum2(fO, 1)} | {Sum2(fN, 1)}; plinths > 1.5 m NEW {Sum(pl)})");
            for (int k = 0; k < nk; k++)
                if (n[k] > 0)
                    Line($"  B1 {CityMeshes.FloorKindNames[k],-26} n {n[k],6}: fail OLD {bO[k],6} | NEW {bN[k],6}; sunk >0.15 {sO[k, 0],6} | {sN[k, 0],6}  >0.5 {sO[k, 1],5} | {sN[k, 1],5}  >1 {sO[k, 2],5} | {sN[k, 2],5}  >2 {sO[k, 3],4} | {sN[k, 3],4}; floating >0.15 {fO[k, 0],5} | {fN[k, 0],5}  >0.5 {fO[k, 1],5} | {fN[k, 1],5}; plinth >1.5 m {pl[k]}");
            // (round B2) the as-built reading beside the class (PSX_SANITY_B1_NBR=1): the samples outside their tile read off the tile they lie in
            if (b1Nbr)
            {
                var tbO = new int[nk]; var tbN = new int[nk]; var tsO = new int[nk]; var tsN = new int[nk]; var tfO = new int[nk]; var tfN = new int[nk];
                foreach (var b in res.Values)
                {
                    int k = b.kind;
                    if (b.sunkTO > B1Tol) tsO[k]++; if (b.sunkT > B1Tol) tsN[k]++;
                    if (b.floTO > B1Tol) tfO[k]++; if (b.floT > B1Tol) tfN[k]++;
                    if (b.sunkTO > B1Tol || b.floTO > B1Tol) tbO[k]++;
                    if (b.sunkT > B1Tol || b.floT > B1Tol) tbN[k]++;
                }
                Line($"B1 AS BUILT {Sum(tbN)} (the same check, a sample outside its building's tile read off the drawn surface of the tile it lies in, not the lattice; OLD rule {Sum(tbO)}; sunk > 0.15 OLD {Sum(tsO)} | NEW {Sum(tsN)}; floating > 0.15 OLD {Sum(tfO)} | NEW {Sum(tfN)}) - beside SANITY B1, whose definition stands");
                for (int k = 0; k < nk; k++)
                    if (n[k] > 0)
                        Line($"  B1 as built {CityMeshes.FloorKindNames[k],-26} n {n[k],6}: fail OLD {tbO[k],6} | NEW {tbN[k],6}; sunk >0.15 {tsO[k],6} | {tsN[k],6}; floating >0.15 {tfO[k],5} | {tfN[k],5}");
            }

            // ---- the CSV (every building) and the worst list (pictures) ----
            var csv = new StringBuilder();
            csv.AppendLine("id,kind,core,old_sunk,old_float,new_sunk,new_float,new_plinth,old_x,old_z,old_floor,old_surface,new_x,new_z,new_floor,new_surface,nx,nz,wall_len,latlon" + (b1Nbr ? ",t_old_sunk,t_old_float,t_new_sunk,t_new_float" : ""));
            var list = new List<B1Res>(res.Values);
            list.Sort((x, y) => y.sunkO.CompareTo(x.sunkO));
            foreach (var b in list)
                csv.AppendLine(string.Format(Inv, "{0},{1},{2},{3:0.000},{4:0.000},{5:0.000},{6:0.000},{7:0.000},{8:0.0},{9:0.0},{10:0.000},{11:0.000},{12:0.0},{13:0.0},{14:0.000},{15:0.000},{16:0.000},{17:0.000},{18:0.0},\"{19}\"",
                    b.id, CityMeshes.FloorKindNames[b.kind], b.core ? 1 : 0, b.sunkO, b.floO, b.sunkN, b.floN, b.plinthN, b.atO.x, b.atO.y, b.floorO, b.surfO, b.atN.x, b.atN.y, b.floorN, b.surfN, b.nO.x, b.nO.y, b.wallLen, CityAudit.LatLon(b.atO.x, b.atO.y))
                    + (b1Nbr ? string.Format(Inv, ",{0:0.000},{1:0.000},{2:0.000},{3:0.000}", b.sunkTO, b.floTO, b.sunkT, b.floT) : ""));
            File.WriteAllText(CsvPath("b1"), csv.ToString());
            var worst = new StringBuilder();
            worst.AppendLine("rank\tid\tkind\told_sunk\tnew_sunk\tnew_float\tx\tz\tnx\tnz\tfloor_old\tfloor_new\tsurface");
            for (int i = 0; i < Mathf.Min(80, list.Count); i++)
            {
                var b = list[i];
                worst.AppendLine(string.Format(Inv, "{0}\t{1}\t{2}\t{3:0.00}\t{4:0.00}\t{5:0.00}\t{6:0.0}\t{7:0.0}\t{8:0.000}\t{9:0.000}\t{10:0.00}\t{11:0.00}\t{12:0.00}",
                    i + 1, b.id, CityMeshes.FloorKindNames[b.kind], b.sunkO, b.sunkN, b.floN, b.atO.x, b.atO.y, b.nO.x, b.nO.y, b.floorO, b.floorN, b.surfO));
            }
            // the NEW worst too (what is left)
            list.Sort((x, y) => Mathf.Max(y.sunkN, y.floN).CompareTo(Mathf.Max(x.sunkN, x.floN)));
            worst.AppendLine("NEW worst (sunk or floating)");
            for (int i = 0; i < Mathf.Min(40, list.Count); i++)
            {
                var b = list[i];
                worst.AppendLine(string.Format(Inv, "{0}\t{1}\t{2}\t{3:0.00}\t{4:0.00}\t{5:0.00}\t{6:0.0}\t{7:0.0}\t{8:0.000}\t{9:0.000}\t{10:0.00}\t{11:0.00}\t{12:0.00}",
                    i + 1, b.id, CityMeshes.FloorKindNames[b.kind], b.sunkO, b.sunkN, b.floN, b.atN.x, b.atN.y, b.nN.x, b.nN.y, b.floorO, b.floorN, b.surfN));
            }
            File.WriteAllText(Path.Combine(Root, "city_sanity_b1_worst.tsv"), worst.ToString());
            Line($"B1 files: city_sanity_b1.csv ({list.Count} buildings), city_sanity_b1_worst.tsv; {clock.Elapsed.TotalMinutes:0.0} min in all");
        }
    }
}
