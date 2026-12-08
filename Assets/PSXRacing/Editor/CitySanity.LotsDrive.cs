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
    /// CITY SANITY, LOTS ROUND 2 (city faults 12-07, round L2; the owner on PC107: "Parking lots with curbs that
    /// block the exit. And you can see through the ground to drawn layers underneath"). Round L's classes
    /// (CitySanity.Lots.cs: L1 by the tile builder's rules, G1, G2) stay as they are; this part adds what they
    /// could not see, all from the DRAWN meshes (CityMeshes.Build: the tiles the game stands up):
    ///   L1d - lots with no way in a car can DRIVE as drawn: for every lot the rules give its own way in
    ///         (CityMeshes.LotEntranceAudit's entrance), a car-sized path (three lines 0.9 m apart) from the
    ///         street lane (2.5 m inside the pavement's edge) square in to 3 m inside the lot, over the
    ///         collided surfaces as built (the ground mesh - lattice, walks, lot kerbs, beds - and the road
    ///         mesh): no step over 10 cm between samples 0.25 m apart (a curb; a cut's 2 cm lip passes), no
    ///         metre over 20 %, no hole, no wall (barrier, guardrail, noise wall, building) in the car's box
    ///         (0.25-1.6 m over the surface); a lot reached through one that passes passes. Counted beside the
    ///         rules' L1 (the baseline's own class, not redefined).
    ///   G2e - THE OWNER'S SHOT-2 KIND at the lot entrances: in each entrance's window (the pavement's edge to
    ///         1 m inside the lot, the way's width + 1.5 m either side, 0.25 m), the lattice (grass or the
    ///         concrete lattice) seen as the top in a gap under 1 m between paved surfaces 4 cm or more over it
    ///         (round L's G2 rule, here per entrance), the green part of it, and asphalt over the concrete
    ///         lattice or a walk within 2 cm (two layers in one place: the lower one shows through).
    ///   G   - round L's G1 / G2 per tile (LtMeasure, the same rule) on the same 1-in-16 hash sample, with
    ///         each G2 gap sample placed: at a lot entrance (an apron, corridor or throat within 1.5 m), at a
    ///         lot's edge (a lot's asphalt within 1.5 m) or elsewhere; FALL HOLES (with the ground fix on,
    ///         a sample whose lattice went and nothing collided is left within 6 cm under to 61 cm over it,
    ///         not inside a building); the ground fix's longest single step of a live (sliced) tile build.
    ///   -executeMethod PSXRacing.EditorTools.CitySanity.RunLotsDrive
    /// PSX_SANITY_OUT / PSX_SANITY_TAG as CitySanity.Lots.cs; PSX_SANITY_L2PARTS "L1,DRIVE,G" (default
    /// "L1,DRIVE"); PSX_SANITY_GMODES "old,new"; PSX_SANITY_GTILES (default 2397: round L's sample);
    /// PSX_SANITY_DRIVE=0 skips the part in CitySanity.Run.
    /// </summary>
    public static partial class CitySanity
    {
        public static void RunLotsDrive()
        {
            int code = 0;
            try { LdRun(true); }
            catch (System.Exception ex) { Debug.LogError("[CitySanity] lots drive FAILED: " + ex); code = 1; }
            if (Application.isBatchMode) EditorApplication.Exit(code);
        }

        /// <summary>CitySanity.Run's part: the drive test and the entrance gaps (G with PSX_SANITY_L2PARTS).</summary>
        public static void PartLotsDrive()
        {
            if (System.Environment.GetEnvironmentVariable("PSX_SANITY_DRIVE") == "0") { Line("SANITY L1d skipped (PSX_SANITY_DRIVE=0)"); return; }
            LdRun(false);
        }

        static void LdRun(bool standalone)
        {
            var log = new StringBuilder();
            string dir = LtDir();
            string tag = System.Environment.GetEnvironmentVariable("PSX_SANITY_TAG");
            if (string.IsNullOrEmpty(tag)) tag = "run";
            string parts = System.Environment.GetEnvironmentVariable("PSX_SANITY_L2PARTS");
            if (string.IsNullOrEmpty(parts)) parts = "L1,DRIVE";
            var clock = System.Diagnostics.Stopwatch.StartNew();
            var map = CityMap.Get();
            if (map == null) throw new System.Exception("charlotte_city.bytes missing");
            var trims = CityMeshes.NodeTrims(map);
            var proc = CityBuildings.Precompute(map);
            log.AppendLine($"CITY SANITY - LOTS ROUND 2 ({System.DateTime.Now:yyyy-MM-dd HH:mm}, tag {tag}): PSX_CITY_LOTFIX={System.Environment.GetEnvironmentVariable("PSX_CITY_LOTFIX") ?? "(unset)"} (LotFixOn {CityMeshes.LotFixOn}), " +
                           $"PSX_CITY_GROUNDFIX={System.Environment.GetEnvironmentVariable("PSX_CITY_GROUNDFIX") ?? "(unset)"} (GroundFixOn {CityMeshes.GroundFixOn}, buildings {CityMeshes.GroundFixBuildings}); graph hash {map.graphHash:x8}; " +
                           $"lot entrances {CityMeshes.LotEntSource}; map + trims + buildings {clock.ElapsedMilliseconds} ms");
            log.AppendLine(CityMeshes.LotEntStats.Line());
            if (parts.Contains("L1")) LtL1(map, trims, proc, dir, tag, log);
            if (parts.Contains("DRIVE")) LdDrive(map, trims, proc, dir, tag, log);
            if (parts.Contains("G")) LdGround(map, trims, proc, dir, tag, log);
            if (parts.Contains("DUMP")) LdDump(map, trims, proc, dir, tag, log);
            if (parts.Contains("GAPTILES"))
            {
                // the tiles where a strip under 2 m between lots is paved and loses its kerbs (the ground fix's gaps):
                // a lot ring's edge every 2 m with a lot's asphalt 1.2-2 m out (LotAcrossNarrowGap) - for the gate's tile A/B
                var gt = new HashSet<long>(); int hits = 0;
                for (int li = 0; li < map.lots.Length; li++)
                {
                    var L = map.lots[li];
                    if (L.aisleOnly || L.ring == null || L.ring.Length < 3) continue;
                    var r = L.ring; int n = r.Length;
                    float area = 0f;
                    for (int i = 0; i < n; i++) { var p = r[i]; var q = r[(i + 1) % n]; area += p.x * q.y - q.x * p.y; }
                    float sgn = area > 0f ? 1f : -1f;
                    for (int i = 0; i < n; i++)
                    {
                        Vector2 a = r[i], b = r[(i + 1) % n];
                        var d = b - a; float len = d.magnitude;
                        if (len < 0.05f) continue;
                        var outw = new Vector2(d.y, -d.x) / len * sgn;
                        int k = Mathf.Max(1, Mathf.CeilToInt(len / 2f));
                        for (int j = 0; j < k; j++)
                        {
                            var m = a + d * ((j + 0.5f) / k);
                            if (!CityMeshes.LotGapForTools(map, m, outw)) continue;
                            hits++;
                            for (int dx = -1; dx <= 1; dx++)
                                for (int dz = -1; dz <= 1; dz++)
                                {
                                    var q = m + new Vector2(dx, dz) * 2.5f;
                                    gt.Add(LdKey(Mathf.FloorToInt(q.x / CityMeshes.TileSize), Mathf.FloorToInt(q.y / CityMeshes.TileSize)));
                                }
                        }
                    }
                }
                var sbt = new StringBuilder();
                foreach (long k in gt) sbt.AppendLine($"{(int)(k >> 32)} {(int)(uint)k}");
                File.WriteAllText(Path.Combine(dir, "gap_tiles_" + tag + ".txt"), sbt.ToString());
                log.AppendLine($"GAPTILES {hits} lot-edge places with another lot's asphalt 1.2-2 m out, in {gt.Count} tiles (gap_tiles_{tag}.txt)");
            }
            if (parts.Contains("TILES"))
            {
                // the lamps and street trees of the tiles listed (PSX_SANITY_TILES: "tx,tz;tx,tz..."): the other side's count
                ldMap = map; ldTrims = trims; ldProc = proc; ldFurniture.Clear();
                var fcsv = new StringBuilder("tx,tz,lamps,street_trees\n");
                foreach (var tt in (System.Environment.GetEnvironmentVariable("PSX_SANITY_TILES") ?? "").Split(';'))
                {
                    var c = tt.Split(',');
                    if (c.Length < 2 || !int.TryParse(c[0], out int tx) || !int.TryParse(c[1], out int tz)) continue;
                    var tm = CityMeshes.Build(map, trims, proc, tx, tz);
                    fcsv.AppendLine(string.Format(LtI, "{0},{1},{2},{3}", tx, tz, tm != null && tm.lamps != null ? tm.lamps.Count : 0, tm != null && tm.streetTrees != null ? tm.streetTrees.Count : 0));
                    LtDestroy(tm);
                }
                File.WriteAllText(Path.Combine(dir, "sanity_tiles_" + tag + ".csv"), fcsv.ToString());
            }
            File.WriteAllText(Path.Combine(dir, "sanity_lots2_" + tag + ".txt"), log.ToString());
            foreach (var ln in log.ToString().Split('\n'))
                if (ln.StartsWith("SANITY ")) Line(ln.TrimEnd('\r'));
            Line($"  (lots round 2: sanity_lots2_{tag}.txt, sanity_drive_{tag}.csv, sanity_drivelots_{tag}.csv, sanity_G2_{tag}.csv in {dir})");
            if (standalone) Debug.Log("[CitySanity]\n" + log);
        }

        // ------------------------------------------------------------------ the tiles as drawn
        /// <summary>Kinds of a collided surface triangle: 1 the lattice's grass (and the verges on it), 2 the
        /// concrete lattice, 3 a walk / lot kerb / bed / paver (the ground mesh's other submeshes), 4 the road
        /// mesh (roads, fans, lots, corridors).</summary>
        sealed class LdTile
        {
            public Vector3 o;
            public Vector3[] s; public byte[] sk;      // surface triangles, world space, 3 a triangle
            public Vector3[] w;                        // wall triangles
            public List<int>[] sb, wb;                 // 8 m bins (32 x 32)
            public int[] stamp, wstamp;
            // (round L2 fix round, the review's L2-9: L1d+ only) the street lamps' posts (with a collider) and the street
            // trees' trunks, each a vertical edge from its foot (a 'triangle': foot, top, foot + 1 cm)
            public Vector3[] p; public List<int>[] pb; public int[] pstamp;
        }
        const int LdBins = 32;
        const float LdBin = CityMeshes.TileSize / LdBins;
        static readonly Dictionary<long, LdTile> ldCache = new Dictionary<long, LdTile>();
        static readonly List<long> ldOrder = new List<long>();
        static int ldStamp = 1;
        static CityMap ldMap; static CityMeshes.Trims ldTrims; static Dictionary<long, List<CityBuildings.B>> ldProc;
        static long ldBuilt; static double ldBuildMs;
        /// <summary>Per tile built: its lamps and street trees (the new driveways' lamp / tree changes, OLD | NEW).</summary>
        static readonly Dictionary<long, (int lamps, int trees)> ldFurniture = new Dictionary<long, (int, int)>();
        static readonly HashSet<long> ldFurnSeen = new HashSet<long>();
        static readonly StringBuilder ldFurnPos = new StringBuilder();

        static long LdKey(int tx, int tz) => ((long)tx << 32) ^ (uint)tz;

        static LdTile LdTileAt(int tx, int tz)
        {
            long k = LdKey(tx, tz);
            if (ldCache.TryGetValue(k, out var T)) { ldOrder.Remove(k); ldOrder.Add(k); return T; }
            var c = System.Diagnostics.Stopwatch.StartNew();
            var tm = CityMeshes.Build(ldMap, ldTrims, ldProc, tx, tz);
            ldBuildMs += c.Elapsed.TotalMilliseconds; ldBuilt++;
            T = LdFrom(tm, new Vector3(tx * CityMeshes.TileSize, 0f, tz * CityMeshes.TileSize));
            if (tm != null) ldFurniture[k] = (tm.lamps != null ? tm.lamps.Count : 0, tm.streetTrees != null ? tm.streetTrees.Count : 0);
            // (round L2 fix round, the review's L2-6) every lamp post and street tree by POSITION, for an OLD | NEW compare
            if (tm != null && !ldFurnSeen.Contains(k))
            {
                ldFurnSeen.Add(k);
                if (tm.lamps != null) foreach (var l in tm.lamps) ldFurnPos.AppendLine(string.Format(LtI, "{0},{1},lamp,{2:0.00},{3:0.00},{4:0.00}", tx, tz, l.foot.x + tm.origin.x, l.foot.z + tm.origin.z, l.foot.y + tm.origin.y));
                if (tm.streetTrees != null) foreach (var st in tm.streetTrees) ldFurnPos.AppendLine(string.Format(LtI, "{0},{1},tree,{2:0.00},{3:0.00},{4:0.00}", tx, tz, st.foot.x + tm.origin.x, st.foot.z + tm.origin.z, st.foot.y + tm.origin.y));
            }
            LtDestroy(tm);
            ldCache[k] = T; ldOrder.Add(k);
            while (ldOrder.Count > 96) { ldCache.Remove(ldOrder[0]); ldOrder.RemoveAt(0); }
            return T;
        }

        static LdTile LdFrom(CityMeshes.TileMeshes tm, Vector3 origin)
        {
            var T = new LdTile { o = tm != null ? tm.origin : origin };
            var sv = new List<Vector3>(); var sk = new List<byte>(); var wv = new List<Vector3>();
            if (tm != null)
            {
                void Add(Mesh m, CityMeshes.Slot[] slots, bool ground, bool wall)
                {
                    if (m == null) return;
                    var v = m.vertices;
                    for (int sm = 0; sm < m.subMeshCount; sm++)
                    {
                        byte kind = 4;
                        if (ground)
                        {
                            var sl = slots != null && sm < slots.Length ? slots[sm] : CityMeshes.Slot.Ground;
                            kind = sl == CityMeshes.Slot.Ground ? (byte)1 : sl == CityMeshes.Slot.Pavement ? (byte)2 : (byte)3;
                        }
                        var tr = m.GetTriangles(sm);
                        for (int q = 0; q + 2 < tr.Length; q += 3)
                        {
                            var a = v[tr[q]] + T.o; var b = v[tr[q + 1]] + T.o; var c = v[tr[q + 2]] + T.o;
                            if (wall) { wv.Add(a); wv.Add(b); wv.Add(c); }
                            else { sv.Add(a); sv.Add(b); sv.Add(c); sk.Add(kind); }
                        }
                    }
                }
                Add(tm.ground, tm.groundSlots, true, false);
                Add(tm.roads, tm.roadSlots, false, false);
                Add(tm.barriers, null, false, true);
                Add(tm.guardrails, null, false, true);
                Add(tm.noiseWalls, null, false, true);
                Add(tm.buildingCollider != null ? tm.buildingCollider : tm.buildings, null, false, true);
            }
            var pv = new List<Vector3>();
            if (tm != null)
            {
                if (tm.lamps != null)
                    foreach (var l in tm.lamps)
                    {
                        if (l.breakaway) continue;   // drawn, no box: a car passes
                        var f = l.foot + T.o;
                        pv.Add(f); pv.Add(f + Vector3.up * Mathf.Max(2f, l.height)); pv.Add(f + new Vector3(0.01f, 0f, 0f));
                    }
                if (tm.streetTrees != null)
                    foreach (var st in tm.streetTrees)
                    {
                        var f = st.foot + T.o;
                        pv.Add(f); pv.Add(f + Vector3.up * 3f); pv.Add(f + new Vector3(0.01f, 0f, 0f));
                    }
            }
            T.s = sv.ToArray(); T.sk = sk.ToArray(); T.w = wv.ToArray(); T.p = pv.ToArray();
            T.sb = LdBinOf(T.s, T.o); T.wb = LdBinOf(T.w, T.o); T.pb = LdBinOf(T.p, T.o);
            T.stamp = new int[T.sk.Length]; T.wstamp = new int[T.w.Length / 3]; T.pstamp = new int[T.p.Length / 3];
            return T;
        }

        static List<int>[] LdBinOf(Vector3[] v, Vector3 o)
        {
            var bins = new List<int>[LdBins * LdBins];
            for (int t = 0; t * 3 + 2 < v.Length; t++)
            {
                Vector3 a = v[t * 3], b = v[t * 3 + 1], c = v[t * 3 + 2];
                int i0 = Mathf.Clamp(Mathf.FloorToInt((Mathf.Min(a.x, Mathf.Min(b.x, c.x)) - o.x) / LdBin), 0, LdBins - 1);
                int i1 = Mathf.Clamp(Mathf.FloorToInt((Mathf.Max(a.x, Mathf.Max(b.x, c.x)) - o.x) / LdBin), 0, LdBins - 1);
                int j0 = Mathf.Clamp(Mathf.FloorToInt((Mathf.Min(a.z, Mathf.Min(b.z, c.z)) - o.z) / LdBin), 0, LdBins - 1);
                int j1 = Mathf.Clamp(Mathf.FloorToInt((Mathf.Max(a.z, Mathf.Max(b.z, c.z)) - o.z) / LdBin), 0, LdBins - 1);
                for (int j = j0; j <= j1; j++)
                    for (int i = i0; i <= i1; i++)
                    {
                        var l = bins[j * LdBins + i];
                        if (l == null) bins[j * LdBins + i] = l = new List<int>(8);
                        l.Add(t);
                    }
            }
            return bins;
        }

        // ------------------------------------------------------------------ one way in, as drawn
        const float LdStep = 0.25f, LdStart = -2.5f, LdHalfCar = 0.9f, LdCurbM = 0.10f, LdSlope = 0.20f;
        const int LdHits = 6;
        sealed class LdGrid
        {
            public int nd, nl; public float d0, l0;
            public float[] y = new float[0]; public byte[] k = new byte[0]; public byte[] c = new byte[0];
            public void Reset(int nd_, int nl_, float d0_, float l0_)
            {
                nd = nd_; nl = nl_; d0 = d0_; l0 = l0_;
                int n = nd * nl;
                if (c.Length < n) { y = new float[n * LdHits]; k = new byte[n * LdHits]; c = new byte[n]; }
                System.Array.Clear(c, 0, n);
            }
        }
        static readonly LdGrid ldG = new LdGrid();

        public struct LdResult
        {
            public bool pass; public string why; public float maxStep, maxSlope, at;
            public float gapM2, greenM2, zM2, unpavedM2, sliverM2;
            /// <summary>(round L2 fix round, L1d+) the pass with a lamp post or street tree in the car's box failing too,
            /// and grass inside the way between the walk and the lot (over 0.5 m2) failing as unpaved.</summary>
            public bool passPlus; public string whyPlus;
        }
        const float LdUnpavedFailM2 = 0.5f;

        /// <summary>The way from (mouth, n) - t along the street - half <paramref name="half"/>, the lot's asphalt
        /// <paramref name="dLot"/> along n: the drive test and the entrance window's gaps.</summary>
        static LdResult LdTest(Vector2 mouth, Vector2 n, Vector2 t, float half, float dLot)
        {
            var R = new LdResult { pass = true };
            float dEnd = dLot + 3f;
            float lw = Mathf.Max(half, LdHalfCar) + 1.5f;
            int nd = Mathf.CeilToInt((dEnd - LdStart) / LdStep) + 1, nl = Mathf.CeilToInt(2f * lw / LdStep) + 1;
            var G = ldG; G.Reset(nd, nl, LdStart, -lw);
            // the plan box of the window
            Vector2 p0 = mouth + n * LdStart - t * lw, p1 = mouth + n * LdStart + t * lw, p2 = mouth + n * dEnd + t * lw, p3 = mouth + n * dEnd - t * lw;
            Vector2 mn = Vector2.Min(Vector2.Min(p0, p1), Vector2.Min(p2, p3)) - Vector2.one, mx = Vector2.Max(Vector2.Max(p0, p1), Vector2.Max(p2, p3)) + Vector2.one;
            int stamp = ++ldStamp;
            var walls = new List<Vector3>();
            var posts = new List<Vector3>();
            for (int tx = Mathf.FloorToInt(mn.x / CityMeshes.TileSize); tx <= Mathf.FloorToInt(mx.x / CityMeshes.TileSize); tx++)
                for (int tz = Mathf.FloorToInt(mn.y / CityMeshes.TileSize); tz <= Mathf.FloorToInt(mx.y / CityMeshes.TileSize); tz++)
                {
                    var T = LdTileAt(tx, tz);
                    int i0 = Mathf.Clamp(Mathf.FloorToInt((mn.x - T.o.x) / LdBin), 0, LdBins - 1), i1 = Mathf.Clamp(Mathf.FloorToInt((mx.x - T.o.x) / LdBin), 0, LdBins - 1);
                    int j0 = Mathf.Clamp(Mathf.FloorToInt((mn.y - T.o.z) / LdBin), 0, LdBins - 1), j1 = Mathf.Clamp(Mathf.FloorToInt((mx.y - T.o.z) / LdBin), 0, LdBins - 1);
                    for (int j = j0; j <= j1; j++)
                        for (int i = i0; i <= i1; i++)
                        {
                            var sl = T.sb[j * LdBins + i];
                            if (sl != null)
                                foreach (int ti in sl)
                                {
                                    if (T.stamp[ti] == stamp) continue;
                                    T.stamp[ti] = stamp;
                                    LdRaster(G, T.s[ti * 3], T.s[ti * 3 + 1], T.s[ti * 3 + 2], T.sk[ti], mouth, n, t);
                                }
                            var wl = T.wb[j * LdBins + i];
                            if (wl != null)
                                foreach (int ti in wl)
                                {
                                    if (T.wstamp[ti] == stamp) continue;
                                    T.wstamp[ti] = stamp;
                                    walls.Add(T.w[ti * 3]); walls.Add(T.w[ti * 3 + 1]); walls.Add(T.w[ti * 3 + 2]);
                                }
                            var pl = T.pb != null ? T.pb[j * LdBins + i] : null;
                            if (pl != null)
                                foreach (int ti in pl)
                                {
                                    if (T.pstamp[ti] == stamp) continue;
                                    T.pstamp[ti] = stamp;
                                    posts.Add(T.p[ti * 3]); posts.Add(T.p[ti * 3 + 1]); posts.Add(T.p[ti * 3 + 2]);
                                }
                        }
                }
            // the floor along the car's three lines (and the centre line's, for the window)
            var floorC = new float[nd];
            for (int li = -1; li <= 1; li++)
            {
                int col = Mathf.RoundToInt((li * LdHalfCar - G.l0) / LdStep);
                float prev = float.NaN;
                var fl = new float[nd];
                for (int di = 0; di < nd; di++)
                {
                    int idx = di * nl + col;
                    float best = float.NaN;
                    for (int h = 0; h < G.c[idx]; h++)
                    {
                        float y = G.y[idx * LdHits + h];
                        if (!float.IsNaN(prev) && y > prev + 0.5f) continue;   // over the car's reach: an obstacle, not a floor
                        if (float.IsNaN(best) || y > best) best = y;
                    }
                    fl[di] = best;
                    float d = G.d0 + di * LdStep;
                    if (float.IsNaN(best))
                    {
                        if (R.pass) { R.pass = false; R.why = "no surface (a hole)"; R.at = d; }
                        continue;
                    }
                    if (!float.IsNaN(prev))
                    {
                        float st = Mathf.Abs(best - prev);
                        if (st > R.maxStep) R.maxStep = st;
                        if (st > LdCurbM && R.pass) { R.pass = false; R.why = best > prev ? "a curb or step up" : "a curb or step down"; R.at = d; }
                    }
                    if (di >= 4 && !float.IsNaN(fl[di - 4]))
                    {
                        float sl = Mathf.Abs(best - fl[di - 4]);
                        if (sl > R.maxSlope) R.maxSlope = sl;
                        if (sl > LdSlope && R.pass) { R.pass = false; R.why = "steeper than 20%"; R.at = d; }
                    }
                    prev = best;
                }
                if (li == 0) System.Array.Copy(fl, floorC, nd);
            }
            // a wall in the car's box (0.25-1.6 m over the floor)
            for (int q = 0; q + 2 < walls.Count && R.pass; q += 3)
            {
                for (int e = 0; e < 3 && R.pass; e++)
                {
                    var A = walls[q + e]; var B = walls[q + (e + 1) % 3];
                    float da = Vector2.Dot(new Vector2(A.x, A.z) - mouth, n), la = Vector2.Dot(new Vector2(A.x, A.z) - mouth, t);
                    float db = Vector2.Dot(new Vector2(B.x, B.z) - mouth, n), lb = Vector2.Dot(new Vector2(B.x, B.z) - mouth, t);
                    float u0 = 0f, u1 = 1f;
                    if (!LdClip(da, db, LdStart, dEnd, ref u0, ref u1) || !LdClip(la, lb, -LdHalfCar, LdHalfCar, ref u0, ref u1)) continue;
                    for (int s = 0; s <= 4; s++)
                    {
                        float u = Mathf.Lerp(u0, u1, s / 4f);
                        float d = Mathf.Lerp(da, db, u), y = Mathf.Lerp(A.y, B.y, u);
                        int di = Mathf.Clamp(Mathf.RoundToInt((d - G.d0) / LdStep), 0, nd - 1);
                        float f = floorC[di];
                        if (float.IsNaN(f)) continue;
                        if (y > f + 0.25f && y < f + 1.6f) { R.pass = false; R.why = "a wall in the way"; R.at = d; break; }
                    }
                }
            }
            // the window: the pavement's edge to 1 m inside the lot - the top surface (not over the floor + 0.5 m)
            int diA = Mathf.Clamp(Mathf.RoundToInt((0f - G.d0) / LdStep), 0, nd - 1), diB = Mathf.Clamp(Mathf.RoundToInt((dLot + 1f - G.d0) / LdStep), 0, nd - 1);
            var topY = new float[nd * nl]; var topK = new byte[nd * nl];
            for (int di = diA; di <= diB; di++)
            {
                float f = floorC[di];
                for (int lj = 0; lj < nl; lj++)
                {
                    int idx = di * nl + lj;
                    float best = float.NaN; byte bk = 0; float second = float.NaN; byte sk2 = 0;
                    for (int h = 0; h < G.c[idx]; h++)
                    {
                        float y = G.y[idx * LdHits + h];
                        if (!float.IsNaN(f) && y > f + 0.5f) continue;
                        if (float.IsNaN(best) || y > best) { second = best; sk2 = bk; best = y; bk = G.k[idx * LdHits + h]; }
                        else if (float.IsNaN(second) || y > second) { second = y; sk2 = G.k[idx * LdHits + h]; }
                    }
                    topY[idx] = best; topK[idx] = bk;
                    const float cell = LdStep * LdStep;
                    if (bk == 4 && !float.IsNaN(second) && (sk2 == 2 || sk2 == 3) && best - second < 0.02f) R.zM2 += cell;
                    float l = G.l0 + lj * LdStep, d = G.d0 + di * LdStep;
                    if (bk == 1 && Mathf.Abs(l) <= half - 0.5f && d >= 1f && d <= dLot - 0.5f) R.unpavedM2 += cell;
                }
            }
            for (int di = diA; di <= diB; di++)
                for (int lj = 0; lj < nl; lj++)
                {
                    int idx = di * nl + lj;
                    byte k0 = topK[idx];
                    if (k0 != 1 && k0 != 2) continue;
                    float y = topY[idx] + 0.04f;
                    bool Hi(int a, int b) => a >= diA && a <= diB && b >= 0 && b < nl && (topK[a * nl + b] == 3 || topK[a * nl + b] == 4) && topY[a * nl + b] > y;
                    // (round L's G2 rule: paved over it within 1 m either side - four samples of 0.25 m here)
                    bool gapD = (Hi(di - 1, lj) || Hi(di - 2, lj) || Hi(di - 3, lj) || Hi(di - 4, lj)) && (Hi(di + 1, lj) || Hi(di + 2, lj) || Hi(di + 3, lj) || Hi(di + 4, lj));
                    bool gapL = (Hi(di, lj - 1) || Hi(di, lj - 2) || Hi(di, lj - 3) || Hi(di, lj - 4)) && (Hi(di, lj + 1) || Hi(di, lj + 2) || Hi(di, lj + 3) || Hi(di, lj + 4));
                    if (gapD || gapL) { R.gapM2 += LdStep * LdStep; if (k0 == 1) R.greenM2 += LdStep * LdStep; }
                    // the green sliver at any height (the owner's shot 2): grass on top, paving (the concrete ground, a walk,
                    // a road or a lot) within 1 m on both sides
                    if (k0 == 1)
                    {
                        bool Pv(int a, int b) => a >= diA && a <= diB && b >= 0 && b < nl && topK[a * nl + b] >= 2 && topK[a * nl + b] <= 4;
                        bool sD = (Pv(di - 1, lj) || Pv(di - 2, lj) || Pv(di - 3, lj) || Pv(di - 4, lj)) && (Pv(di + 1, lj) || Pv(di + 2, lj) || Pv(di + 3, lj) || Pv(di + 4, lj));
                        bool sL = (Pv(di, lj - 1) || Pv(di, lj - 2) || Pv(di, lj - 3) || Pv(di, lj - 4)) && (Pv(di, lj + 1) || Pv(di, lj + 2) || Pv(di, lj + 3) || Pv(di, lj + 4));
                        if (sD || sL) R.sliverM2 += LdStep * LdStep;
                    }
                }
            // (round L2 fix round, L1d+) the same path with the lamp posts and street trees as walls, and unpaved fails
            R.passPlus = R.pass; R.whyPlus = R.why;
            for (int q = 0; q + 2 < posts.Count && R.passPlus; q += 3)
            {
                var A = posts[q]; var B = posts[q + 1];   // the vertical edge
                float da = Vector2.Dot(new Vector2(A.x, A.z) - mouth, n), la = Vector2.Dot(new Vector2(A.x, A.z) - mouth, t);
                // the post's own half width (a cobra head's 0.26 m, a trunk's about 0.3 m) widens the car's box
                if (da < LdStart || da > dEnd || la < -LdHalfCar - 0.15f || la > LdHalfCar + 0.15f) continue;
                int di = Mathf.Clamp(Mathf.RoundToInt((da - G.d0) / LdStep), 0, nd - 1);
                float f = floorC[di];
                if (float.IsNaN(f)) continue;
                if (B.y > f + 0.25f && A.y < f + 1.6f) { R.passPlus = false; R.whyPlus = "a lamp post or street tree in the way"; }
            }
            if (R.passPlus && R.unpavedM2 > LdUnpavedFailM2) { R.passPlus = false; R.whyPlus = "unpaved: grass inside the way between the walk and the lot"; }
            return R;
        }

        static bool LdClip(float va, float vb, float lo, float hi, ref float u0, ref float u1)
        {
            float dv = vb - va;
            if (Mathf.Abs(dv) < 1e-6f) return va >= lo && va <= hi && u1 >= u0;
            float ua = (lo - va) / dv, ub = (hi - va) / dv;
            if (ua > ub) { float x = ua; ua = ub; ub = x; }
            u0 = Mathf.Max(u0, ua); u1 = Mathf.Min(u1, ub);
            return u1 >= u0;
        }

        static void LdRaster(LdGrid G, Vector3 a, Vector3 b, Vector3 c, byte kind, Vector2 mouth, Vector2 n, Vector2 t)
        {
            // into the way's frame: x = along (d), z = across (l)
            float ad = (a.x - mouth.x) * n.x + (a.z - mouth.y) * n.y, al = (a.x - mouth.x) * t.x + (a.z - mouth.y) * t.y;
            float bd = (b.x - mouth.x) * n.x + (b.z - mouth.y) * n.y, bl = (b.x - mouth.x) * t.x + (b.z - mouth.y) * t.y;
            float cd = (c.x - mouth.x) * n.x + (c.z - mouth.y) * n.y, cl = (c.x - mouth.x) * t.x + (c.z - mouth.y) * t.y;
            int i0 = Mathf.Max(0, Mathf.CeilToInt((Mathf.Min(ad, Mathf.Min(bd, cd)) - G.d0) / LdStep)), i1 = Mathf.Min(G.nd - 1, Mathf.FloorToInt((Mathf.Max(ad, Mathf.Max(bd, cd)) - G.d0) / LdStep));
            int j0 = Mathf.Max(0, Mathf.CeilToInt((Mathf.Min(al, Mathf.Min(bl, cl)) - G.l0) / LdStep)), j1 = Mathf.Min(G.nl - 1, Mathf.FloorToInt((Mathf.Max(al, Mathf.Max(bl, cl)) - G.l0) / LdStep));
            if (i0 > i1 || j0 > j1) return;
            float den = (bl - cl) * (ad - cd) + (cd - bd) * (al - cl);
            if (Mathf.Abs(den) < 1e-7f) return;
            float inv = 1f / den;
            for (int i = i0; i <= i1; i++)
            {
                float pd = G.d0 + i * LdStep;
                for (int j = j0; j <= j1; j++)
                {
                    float pl = G.l0 + j * LdStep;
                    float w0 = ((bl - cl) * (pd - cd) + (cd - bd) * (pl - cl)) * inv;
                    if (w0 < -1e-4f) continue;
                    float w1 = ((cl - al) * (pd - cd) + (ad - cd) * (pl - cl)) * inv;
                    if (w1 < -1e-4f) continue;
                    float w2 = 1f - w0 - w1;
                    if (w2 < -1e-4f) continue;
                    float y = w0 * a.y + w1 * b.y + w2 * c.y;
                    int idx = i * G.nl + j;
                    int h = G.c[idx];
                    if (h < LdHits) { G.y[idx * LdHits + h] = y; G.k[idx * LdHits + h] = kind; G.c[idx] = (byte)(h + 1); }
                    else
                    {
                        // full: keep the highest ones (replace the lowest)
                        int lo = 0;
                        for (int q = 1; q < LdHits; q++) if (G.y[idx * LdHits + q] < G.y[idx * LdHits + lo]) lo = q;
                        if (y > G.y[idx * LdHits + lo]) { G.y[idx * LdHits + lo] = y; G.k[idx * LdHits + lo] = kind; }
                    }
                }
            }
        }

        /// <summary>Can a car cross from lot <paramref name="a"/> into lot <paramref name="b"/> AS DRAWN where their asphalt
        /// meets (a ring point of either whose land 0.8 m out is the other's asphalt, the rules' LotsTouch points): the drive
        /// test 2.5 m back on the one to 3.8 m on into the other, square across the edge; up to 8 places tried.</summary>
        static readonly Dictionary<long, (bool old, bool plus, string why)> ldJoinMemo = new Dictionary<long, (bool, bool, string)>();

        static bool LdJoinDrawn(CityMap map, int a, int b, out string why) => LdJoinDrawn(map, a, b, out why, out _);

        /// <summary>(round L2 fix round) the join as drawn, both definitions: L1d's (<paramref name="why"/>, the return) and
        /// L1d+'s (<paramref name="plus"/>: lamp posts and street trees as walls); memoised by the pair.</summary>
        static bool LdJoinDrawn(CityMap map, int a, int b, out string why, out bool plus)
        {
            long key = (long)a * 1000003L + b;
            if (ldJoinMemo.TryGetValue(key, out var mm)) { why = mm.why; plus = mm.plus; return mm.old; }
            bool old = LdJoinDrawnOnce(map, a, b, out why, out plus);
            ldJoinMemo[key] = (old, plus, why);
            return old;
        }

        static bool LdJoinDrawnOnce(CityMap map, int a, int b, out string why, out bool plus)
        {
            why = "no place where they touch";
            plus = false; bool old = false;
            int tries = 0;
            for (int pass = 0; pass < 2; pass++)
            {
                int li = pass == 0 ? a : b, lj = pass == 0 ? b : a;
                var r = map.lots[li].ring; int nr = r.Length;
                float area = 0f;
                for (int i = 0; i < nr; i++) { var p = r[i]; var q = r[(i + 1) % nr]; area += p.x * q.y - q.x * p.y; }
                float sgn = area > 0f ? 1f : -1f;
                var bj = map.lots[lj].box;
                for (int i = 0; i < nr && tries < 8; i++)
                {
                    Vector2 p0 = r[i], p1 = r[(i + 1) % nr];
                    var d = p1 - p0; float len = d.magnitude;
                    if (len < 3f) continue;
                    if (Mathf.Max(p0.x, p1.x) < bj.x - 1f || Mathf.Min(p0.x, p1.x) > bj.z + 1f || Mathf.Max(p0.y, p1.y) < bj.y - 1f || Mathf.Min(p0.y, p1.y) > bj.w + 1f) continue;
                    var outw = new Vector2(d.y, -d.x) / len * sgn;
                    var t = d / len;
                    int k = Mathf.Max(1, Mathf.CeilToInt(len / 3f));
                    for (int j = 0; j < k && tries < 8; j++)
                    {
                        var m = p0 + d * ((j + 0.5f) / k);
                        if (CityMeshes.LotPavedForTools(map, m + outw * 0.8f) != lj || CityMeshes.LotPavedForTools(map, m - outw * 2.5f) != li) continue;
                        tries++;
                        // (the test runs from the mouth along n: here from 2.5 m inside li, across the edge, 3.8 m on)
                        var R = LdTest(m, outw, t, LdHalfCar, 0.8f);
                        // (the first pass decides L1d as before; the tries go on only for L1d+)
                        if (R.pass && !old) { old = true; why = null; }
                        if (R.passPlus) plus = true;
                        if (old && plus) return true;
                        if (!old) why = R.why;
                    }
                }
            }
            return old;
        }

        /// <summary>Where along n from the mouth lot <paramref name="li"/>'s asphalt starts (-1: not within 62 m).</summary>
        static float LdLotAt(CityMap map, Vector2 mouth, Vector2 n, int li)
        {
            for (float d = 0f; d <= 62f; d += 0.25f)
            {
                int at = CityMeshes.LotPavedForTools(map, mouth + n * d);
                if (li < 0 ? at >= 0 && !map.lots[at].aisleOnly : at == li) return d;
            }
            return -1f;
        }

        // ------------------------------------------------------------------ L1d and G2e
        static void LdDrive(CityMap map, CityMeshes.Trims trims, Dictionary<long, List<CityBuildings.B>> proc, string dir, string tag, StringBuilder log)
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            ldMap = map; ldTrims = trims; ldProc = proc; ldCache.Clear(); ldOrder.Clear(); ldBuilt = 0; ldBuildMs = 0;
            var A = CityMeshes.LotEntranceAudit(map, trims, proc);
            int nl = map.lots.Length, ne = map.lotEntrances != null ? map.lotEntrances.Length : 0;
            // every entrance: its first lot, the way, in tile order (so the cached tiles serve their neighbours)
            var ents = new List<(int ei, int tx, int tz)>();
            for (int ei = 0; ei < ne; ei++)
            {
                if (CityMeshes.LotEntranceHiddenForTools(map, ei)) continue;
                CityMeshes.LotEntranceFrame(map, ei, out var m, out _, out _);
                ents.Add((ei, Mathf.FloorToInt(m.x / CityMeshes.TileSize), Mathf.FloorToInt(m.y / CityMeshes.TileSize)));
            }
            // in bands of four tile columns, serpentine (a way's window that reaches the next tile finds it built)
            ents.Sort((p, q) =>
            {
                int bp = Mathf.FloorToInt(p.tx / 4f), bq = Mathf.FloorToInt(q.tx / 4f);
                if (bp != bq) return bp.CompareTo(bq);
                if (p.tz != q.tz) return (bp & 1) == 0 ? p.tz.CompareTo(q.tz) : q.tz.CompareTo(p.tz);
                return p.tx.CompareTo(q.tx);
            });
            // the lots' own ways (the audit's entrance per lot) by entrance
            var lotsOf = new Dictionary<int, List<int>>();
            for (int li = 0; li < nl; li++)
                if (A.state[li] == 1 && A.best != null && A.best[li] >= 0)
                {
                    if (!lotsOf.TryGetValue(A.best[li], out var l)) lotsOf[A.best[li]] = l = new List<int>(2);
                    l.Add(li);
                }
            var lotPass = new sbyte[nl];       // 0 not tested, 1 passes as drawn, -1 fails
            var lotWhy = new string[nl];
            // (round L2 fix round, the review's L2-9) L1d+: ANY entrance path into the lot credits it (not only the audit's
            // best), lamp posts and street trees are walls, a way over grass between the walk and the lot fails as unpaved
            var lotPlus = new sbyte[nl]; var lotWhyPlus = new string[nl];
            ldJoinMemo.Clear();
            var csv = new StringBuilder("entrance,x,z,lot,d_lot,half,pass,why,at_m,max_step_m,max_slope,gap_m2,green_m2,z_m2,unpaved_m2,green_sliver_m2,pass_plus,why_plus\n");
            int tested = 0, passN = 0, gapEnts = 0, greenEnts = 0, zEnts = 0, unpavedEnts = 0, sliverEnts = 0;
            double gapM2 = 0, greenM2 = 0, zM2 = 0, unpavedM2 = 0, sliverM2 = 0;
            var whyEnt = new SortedDictionary<string, int>();
            foreach (var en in ents)
            {
                int ei = en.ei;
                CityMeshes.LotEntranceFrame(map, ei, out var mouth, out var nn, out var tt);
                float half = map.lotEntrances[ei].half;
                // the lots this entrance is the audit's way into, else its first lot
                var mine = lotsOf.TryGetValue(ei, out var ml) ? ml : null;
                int first = -1; float dFirst = LdLotAt(map, mouth, nn, -1);
                if (dFirst >= 0f) first = CityMeshes.LotPavedForTools(map, mouth + nn * dFirst);
                var targets = new List<(int li, float d)>();
                if (mine != null) foreach (int li in mine) { float d = LdLotAt(map, mouth, nn, li); if (d >= 0f) targets.Add((li, d)); else { lotPass[li] = -1; lotWhy[li] = "its way does not reach it square"; } }
                if (targets.Count == 0 && first >= 0 && dFirst <= 30f) targets.Add((-1 - first, dFirst));
                if (targets.Count == 0) continue;
                for (int q = 0; q < targets.Count; q++)
                {
                    var (li, d) = targets[q];
                    var R = LdTest(mouth, nn, tt, half, d);
                    tested++;
                    if (R.pass) passN++;
                    else whyEnt[R.why] = (whyEnt.TryGetValue(R.why, out int cw) ? cw : 0) + 1;
                    if (q == 0)
                    {
                        if (R.gapM2 > 0) { gapEnts++; gapM2 += R.gapM2; }
                        if (R.greenM2 > 0) { greenEnts++; greenM2 += R.greenM2; }
                        if (R.zM2 > 0) { zEnts++; zM2 += R.zM2; }
                        if (R.unpavedM2 > 0) { unpavedEnts++; unpavedM2 += R.unpavedM2; }
                        if (R.sliverM2 > 0) { sliverEnts++; sliverM2 += R.sliverM2; }
                    }
                    if (li >= 0) { if (lotPass[li] != 1) { lotPass[li] = (sbyte)(R.pass ? 1 : -1); lotWhy[li] = R.pass ? null : R.why; } }
                    int lotNo = li >= 0 ? li : -1 - li;
                    if (lotPlus[lotNo] != 1) { lotPlus[lotNo] = (sbyte)(R.passPlus ? 1 : -1); lotWhyPlus[lotNo] = R.passPlus ? null : R.whyPlus; }
                    csv.AppendLine(string.Format(LtI, "{0},{1:0.0},{2:0.0},{3},{4:0.00},{5:0.00},{6},{7},{8:0.00},{9:0.000},{10:0.000},{11:0.00},{12:0.00},{13:0.00},{14:0.00},{15:0.00},{16},{17}",
                        ei, mouth.x, mouth.y, lotNo, d, half, R.pass ? 1 : 0, R.why ?? "", R.at, R.maxStep, R.maxSlope * 1f, R.gapM2, R.greenM2, R.zM2, R.unpavedM2, R.sliverM2,
                        R.passPlus ? 1 : 0, R.whyPlus ?? ""));
                }
            }
            // the lots: own way passes as drawn, else through a lot that does (asphalt to asphalt: the audit's join)
            var drive = new bool[nl];
            var queue = new Queue<int>();
            int joinFail = 0; var joinWhy = new Dictionary<int, string>();
            for (int li = 0; li < nl; li++) if (lotPass[li] == 1) { drive[li] = true; queue.Enqueue(li); }
            while (queue.Count > 0)
            {
                int a = queue.Dequeue();
                var b = map.lots[a].box;
                for (int tx = Mathf.FloorToInt((b.x - 1f) / CityMeshes.TileSize); tx <= Mathf.FloorToInt((b.z + 1f) / CityMeshes.TileSize); tx++)
                    for (int tz = Mathf.FloorToInt((b.y - 1f) / CityMeshes.TileSize); tz <= Mathf.FloorToInt((b.w + 1f) / CityMeshes.TileSize); tz++)
                    {
                        var ll = CityMeshes.LotsInTile(map, tx, tz);
                        if (ll == null) continue;
                        foreach (int lj in ll)
                        {
                            if (drive[lj] || map.lots[lj].ring == null || map.lots[lj].ring.Length < 3) continue;
                            var ob = map.lots[lj].box;
                            if (ob.z < b.x - 1f || ob.x > b.z + 1f || ob.w < b.y - 1f || ob.y > b.w + 1f) continue;
                            if (!CityMeshes.LotsTouchForTools(map, a, lj)) continue;
                            // and AS DRAWN: a car crosses from the one to the other where they touch (no kerb between)
                            if (!LdJoinDrawn(map, a, lj, out string jw)) { joinFail++; joinWhy[lj] = jw; continue; }
                            drive[lj] = true; queue.Enqueue(lj);
                        }
                    }
            }
            // L1d+: the same walk from every lot that ANY tested path reaches (posts / trees / unpaved as above)
            var drivePlus = new bool[nl];
            var queueP = new Queue<int>();
            int joinFailPlus = 0;
            for (int li = 0; li < nl; li++) if (lotPlus[li] == 1) { drivePlus[li] = true; queueP.Enqueue(li); }
            while (queueP.Count > 0)
            {
                int a = queueP.Dequeue();
                var b = map.lots[a].box;
                for (int tx = Mathf.FloorToInt((b.x - 1f) / CityMeshes.TileSize); tx <= Mathf.FloorToInt((b.z + 1f) / CityMeshes.TileSize); tx++)
                    for (int tz = Mathf.FloorToInt((b.y - 1f) / CityMeshes.TileSize); tz <= Mathf.FloorToInt((b.w + 1f) / CityMeshes.TileSize); tz++)
                    {
                        var ll = CityMeshes.LotsInTile(map, tx, tz);
                        if (ll == null) continue;
                        foreach (int lj in ll)
                        {
                            if (drivePlus[lj] || map.lots[lj].ring == null || map.lots[lj].ring.Length < 3) continue;
                            var ob = map.lots[lj].box;
                            if (ob.z < b.x - 1f || ob.x > b.z + 1f || ob.w < b.y - 1f || ob.y > b.w + 1f) continue;
                            if (!CityMeshes.LotsTouchForTools(map, a, lj)) continue;
                            LdJoinDrawn(map, a, lj, out _, out bool jp);
                            if (!jp) { joinFailPlus++; continue; }
                            drivePlus[lj] = true; queueP.Enqueue(lj);
                        }
                    }
            }
            int counted = 0, noDrive = 0, rulesOwnFail = 0, rulesThroughFail = 0, rulesNone = 0;
            int noDrivePlus = 0, plusCredited = 0, plusPost = 0, plusUnpaved = 0, plusRulesNone = 0;
            var whyLot = new SortedDictionary<string, int>();
            var lcsv = new StringBuilder("lot,x,z,area_m2,rules,drawn,why,drawn_plus,why_plus\n");
            for (int li = 0; li < nl; li++)
            {
                if (A.state[li] == 0) continue;
                counted++;
                var bb = map.lots[li].box;
                string rules = A.state[li] == 1 ? "own" : A.state[li] == 2 ? "through" : "none";
                string w = drive[li] ? "" : A.state[li] == 3 ? "no way in by the rules (L1)" : lotPass[li] == -1 ? "its own way fails as drawn: " + lotWhy[li] :
                           joinWhy.TryGetValue(li, out string jw2) ? "where it joins a lot with a way in, as drawn: " + jw2 : A.state[li] == 2 ? "the lot it is reached through has no way in as drawn" : "not tested";
                if (!drive[li])
                {
                    noDrive++;
                    if (A.state[li] == 1) rulesOwnFail++; else if (A.state[li] == 2) rulesThroughFail++; else rulesNone++;
                    if (A.state[li] != 3) whyLot[w] = (whyLot.TryGetValue(w, out int cw) ? cw : 0) + 1;
                }
                if (!drivePlus[li]) noDrivePlus++;
                if (drivePlus[li] && !drive[li]) { plusCredited++; if (A.state[li] == 3) plusRulesNone++; }
                string wp = drivePlus[li] ? "" : lotPlus[li] == -1 ? "its ways fail as drawn: " + lotWhyPlus[li] : drive[li] ? "reached only through a lot or join that fails L1d+" : w;
                if (!drivePlus[li] && drive[li] && lotWhyPlus[li] != null && lotWhyPlus[li].StartsWith("a lamp")) plusPost++;
                if (!drivePlus[li] && drive[li] && lotWhyPlus[li] != null && lotWhyPlus[li].StartsWith("unpaved")) plusUnpaved++;
                lcsv.AppendLine(string.Format(LtI, "{0},{1:0.0},{2:0.0},{3:0},{4},{5},{6},{7},{8}", li, 0.5f * (bb.x + bb.z), 0.5f * (bb.y + bb.w), A.areaM2[li], rules, drive[li] ? 1 : 0, w.Replace(',', ';'),
                    drivePlus[li] ? 1 : 0, (wp ?? "").Replace(',', ';')));
            }
            log.AppendLine(string.Format(LtI, "SANITY L1d+ {0} (L1d with the review's L2-9 corrections, beside L1d (not replacing it): a lot is credited by ANY entrance path into it that passes, not only the audit's best; a street lamp's post or a street tree in the car's box is a wall; grass inside the way between the walk and the lot (over {1:0.0} m2) fails as unpaved. Not walls here: utility poles and roadside trees, which are planted at run time. {2} lots pass L1d+ that fail L1d (another entrance; {6} of them have no way in by the rules, L1); {3} pass L1d but fail L1d+ on a post or tree, {4} on unpaved; joins that fail L1d+: {5})",
                noDrivePlus, LdUnpavedFailM2, plusCredited, plusPost, plusUnpaved, joinFailPlus, plusRulesNone));
            log.AppendLine(string.Format(LtI, "SANITY L1d {0} (lots with no way in a car can DRIVE as drawn - a car-sized path from the street lane into the lot over the built meshes: no step over 10 cm, no metre over 20 %, no hole, no wall; or through a lot that has one - of {1} drawn lots: {2} have no way in by the rules (L1), {3} have their own way in by the rules but it fails as drawn, {4} are reached through a lot that fails; {5} entrance paths tested, {6} pass; tiles built {7} in {8:0} s; {9:0} s in all)",
                noDrive, counted, rulesNone, rulesOwnFail, rulesThroughFail, tested, passN, ldBuilt, ldBuildMs / 1000.0, clock.Elapsed.TotalSeconds));
            log.AppendLine($"  L1d joins between lots (the rules' LotsTouch) that a car cannot cross as drawn (a kerb, a step, a wall between): {joinFail}");
            foreach (var kv in whyEnt) log.AppendLine($"  L1d entrance paths that fail as drawn: {kv.Value,5}  {kv.Key}");
            foreach (var kv in whyLot) log.AppendLine($"  L1d lots (rules: a way in) that fail as drawn: {kv.Value,5}  {kv.Key}");
            log.AppendLine(string.Format(LtI, "SANITY G2e {0} (lot entrances with a GREEN SLIVER as drawn - the owner's shot 2: grass the top surface with paving (the concrete ground, a walk, the way, a road or the lot) within 1 m on both sides, at any height, in the entrance's window - {1:0.0} m2; " +
                "round L's G2 rule there (the ground in a gap under 1 m between paving 4 cm or more over it) at {2} entrances, {3:0.0} m2 (green {4}, {5:0.0} m2); asphalt over the concrete ground or a walk within 2 cm at {6} entrances, {7:0.0} m2; grass inside the way between the walk and the lot at {8} entrances, {9:0.0} m2; of {10} entrance paths)",
                sliverEnts, sliverM2, gapEnts, gapM2, greenEnts, greenM2, zEnts, zM2, unpavedEnts, unpavedM2, tested));
            File.WriteAllText(Path.Combine(dir, "sanity_drive_" + tag + ".csv"), csv.ToString());
            File.WriteAllText(Path.Combine(dir, "sanity_drivelots_" + tag + ".csv"), lcsv.ToString());
            var fcsv = new StringBuilder("tx,tz,lamps,street_trees\n");
            int lampsAll = 0, treesAll = 0;
            foreach (var kv in ldFurniture)
            {
                fcsv.AppendLine(string.Format(LtI, "{0},{1},{2},{3}", (int)(kv.Key >> 32), (int)(uint)kv.Key, kv.Value.lamps, kv.Value.trees));
                lampsAll += kv.Value.lamps; treesAll += kv.Value.trees;
            }
            File.WriteAllText(Path.Combine(dir, "sanity_drivetiles_" + tag + ".csv"), fcsv.ToString());
            File.WriteAllText(Path.Combine(dir, "sanity_drivefurn_" + tag + ".csv"), "tx,tz,kind,x,z,y\n" + ldFurnPos.ToString());
            ldFurnPos.Clear(); ldFurnSeen.Clear();
            log.AppendLine($"  (the {ldFurniture.Count} tiles built for the drive test hold {lampsAll} street lamps and {treesAll} street trees: sanity_drivetiles_{tag}.csv, for the OLD | NEW lamp and tree count)");
            ldCache.Clear(); ldOrder.Clear(); ldFurniture.Clear();
        }

        // ------------------------------------------------------------------ G: round L's measure + where + fall holes + the step
        static float[] fhLat;

        static void LdGround(CityMap map, CityMeshes.Trims trims, Dictionary<long, List<CityBuildings.B>> proc, string dir, string tag, StringBuilder log)
        {
            string gm = System.Environment.GetEnvironmentVariable("PSX_SANITY_GMODES");
            if (string.IsNullOrEmpty(gm)) gm = "old,new";
            bool wantOld = gm.Contains("old"), wantNew = gm.Contains("new");
            // (round L2 fix round) "loose": the ground fix on with the old 0.5 m rule alone (PSX_CITY_GROUNDFIX_EXACT=0's drop):
            // the holes the review found, so the void check is seen to find them
            bool wantLoose = gm.Contains("loose");
            var vcsv = new StringBuilder("tx,tz,mode,x,z,dir,void_m,gone_tri\n");
            float x0 = float.MaxValue, z0 = float.MaxValue, x1 = float.MinValue, z1 = float.MinValue;
            foreach (var nd in map.nodes) { x0 = Mathf.Min(x0, nd.x); z0 = Mathf.Min(z0, nd.y); x1 = Mathf.Max(x1, nd.x); z1 = Mathf.Max(z1, nd.y); }
            int tx0 = Mathf.FloorToInt(x0 / CityMeshes.TileSize), tx1 = Mathf.FloorToInt(x1 / CityMeshes.TileSize);
            int tz0 = Mathf.FloorToInt(z0 / CityMeshes.TileSize), tz1 = Mathf.FloorToInt(z1 / CityMeshes.TileSize);
            int utx = Mathf.FloorToInt(map.uptown.x / CityMeshes.TileSize), utz = Mathf.FloorToInt(map.uptown.y / CityMeshes.TileSize);
            var spot = new List<(int tx, int tz, string label)>();
            for (int dz = -2; dz <= 2; dz++) for (int dx = -2; dx <= 2; dx++) spot.Add((utx + dx, utz + dz, "uptown"));
            spot.Add((1, 14, "plaza_midwood")); spot.Add((2, 14, "plaza_midwood")); spot.Add((1, 15, "plaza_midwood")); spot.Add((2, 15, "plaza_midwood"));
            // (round L2 fix round) PSX_SANITY_GSPOTX "x,z;x,z": more spot tiles by a world point (the review's holes), set "review"
            string gsx = System.Environment.GetEnvironmentVariable("PSX_SANITY_GSPOTX");
            if (!string.IsNullOrEmpty(gsx))
                foreach (var spec in gsx.Split(';'))
                {
                    var cc = spec.Split(',');
                    if (cc.Length < 2) continue;
                    int stx = Mathf.FloorToInt(float.Parse(cc[0], LtI) / CityMeshes.TileSize), stz = Mathf.FloorToInt(float.Parse(cc[1], LtI) / CityMeshes.TileSize);
                    if (!spot.Exists(s => s.tx == stx && s.tz == stz)) spot.Add((stx, stz, "review"));
                }
            var all = new List<(uint h, int tx, int tz)>();
            for (int tx = tx0; tx <= tx1; tx++) for (int tz = tz0; tz <= tz1; tz++)
            {
                uint h = (uint)(tx * 73856093) ^ (uint)(tz * 19349663); h ^= h >> 16; h *= 0x7feb352d; h ^= h >> 15; h *= 0x846ca68b; h ^= h >> 16;
                all.Add((h, tx, tz));
            }
            all.Sort((p, q) => p.h.CompareTo(q.h));
            int cityTiles = all.Count;
            int sampleMax = int.TryParse(System.Environment.GetEnvironmentVariable("PSX_SANITY_GTILES"), out int gt) && gt > 0 ? Mathf.Min(gt, cityTiles) : 2397;
            int from = int.TryParse(System.Environment.GetEnvironmentVariable("PSX_SANITY_GFROM"), out int gf) && gf > 0 ? gf : 0;
            // (a run in parts: PSX_SANITY_GFROM..PSX_SANITY_GTILES of the same hash order; the spot tiles with the first
            // part only, or never with PSX_SANITY_GSPOTS=0; the parts' CSVs sum to the whole)
            bool spots = from == 0 && System.Environment.GetEnvironmentVariable("PSX_SANITY_GSPOTS") != "0";
            var tiles = new List<(int tx, int tz, string label)>();
            if (spots) tiles.AddRange(spot);
            for (int i = from; i < sampleMax; i++) tiles.Add((all[i].tx, all[i].tz, "sample"));
            var csv = new StringBuilder("tx,tz,x,z,set,mode,lattice_m2,g1_m2,g2_hole_m2,g2_gap_m2,gap_entrance_m2,gap_lotedge_m2,gap_other_m2,gap_x,gap_z,fall_m2,fall_x,fall_z,lattice_tris,all_tris,submeshes,build_ms,drop_ms,drop_step_ms,green_sliver_entrance_m2,green_sliver_other_m2,green_x,green_z,void_rows_m2,void_cols_m2,void_tris,gone_tris,exact_kept\n");
            var acc = new Dictionary<string, double[]>();   // 0 tiles 1 lat 2 g1 3 hole 4 gap 5 gapEnt 6 gapLot 7 gapOther 8 fall 9 latTris 10 allTris 11 sub 12 ms 13 dropMs 14 maxStep 15 greenEnt 16 greenOther
                                                            // 17 exactKept 18 exactKeptM2 19 void rows m2 20 void only-a-building m2 21 tris with a void 22 void cols m2 23 gone tris 24 steps 25 gaveUp 26 tiles with a void
                                                            // 27 whole-tile voids m2 (spot tiles) 28 of them under 1 m wide
            double[] Acc(string k) { if (!acc.TryGetValue(k, out var a)) acc[k] = a = new double[32]; return a; }
            var clock = System.Diagnostics.Stopwatch.StartNew();
            bool was = CityMeshes.GroundFixOn, wasExact = CityMeshes.GroundFixExact;
            { var w = CityMeshes.Build(map, trims, proc, utx, utz); LtDestroy(w); }
            int tileNo = 0, fallTiles = 0;
            string[] modeName = { "old", "new", "loose" };
            foreach (var t in tiles)
            {
                var modes = new List<int>();
                if (wantOld) modes.Add(0);
                if (wantNew) modes.Add(1);
                if (wantLoose) modes.Add(2);
                if ((tileNo++ & 1) == 1) modes.Reverse();
                var tmBy = new CityMeshes.TileMeshes[3];
                var res = new Dictionary<int, (LtTile r, double ms, double dropMs, double step, double gapE, double gapL, double gapO, float gx, float gz)>();
                var slE = new Dictionary<int, double>(); var slO = new Dictionary<int, double>(); var slX = new Dictionary<int, float>(); var slZ = new Dictionary<int, float>();
                var exK = new Dictionary<int, (long kept, double m2, long steps, long gaveUp)>();
                var vAll = new Dictionary<int, (double m2, double under1m, float x, float z)>();
                foreach (int md in modes)
                {
                    bool on = md != 0;
                    CityMeshes.GroundFixOn = on;
                    CityMeshes.GroundFixExact = md == 2 ? false : wasExact;
                    long fix0 = CityMeshes.GroundFixStats.ticks, k0 = CityMeshes.GroundFixStats.exactKept, st0 = CityMeshes.GroundFixStats.steps, gu0 = CityMeshes.GroundFixStats.exactGaveUp;
                    double km0 = CityMeshes.GroundFixStats.exactKeptM2;
                    CityMeshes.GroundFixStats.maxStepTicks = 0;
                    var c = System.Diagnostics.Stopwatch.StartNew();
                    var tm = CityMeshes.Build(map, trims, proc, t.tx, t.tz);
                    double ms = c.Elapsed.TotalMilliseconds;
                    double dropMs = (CityMeshes.GroundFixStats.ticks - fix0) * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
                    double step = on ? CityMeshes.GroundFixStats.MaxStepMs : 0.0;
                    exK[md] = (CityMeshes.GroundFixStats.exactKept - k0, CityMeshes.GroundFixStats.exactKeptM2 - km0, CityMeshes.GroundFixStats.steps - st0, CityMeshes.GroundFixStats.exactGaveUp - gu0);
                    if (tm == null) continue;
                    var r = LtMeasure(tm);
                    // each gap sample placed (the arrays LtMeasure left: the same rule)
                    double gE = 0, gL = 0, gO = 0; float gx = float.NaN, gz = float.NaN;
                    var o = tm.origin;
                    const float cellA = LtStep * LtStep;
                    for (int j = 0; j < LtN; j++)
                        for (int i = 0; i < LtN; i++)
                        {
                            int idx = j * LtN + i;
                            if (float.IsNaN(ltLat[idx]) || (ltFlag[idx] & 6) != 0) continue;
                            float y = ltLat[idx] + 0.04f;
                            bool Hi(int ii, int jj) => ii >= 0 && jj >= 0 && ii < LtN && jj < LtN && !float.IsNaN(ltPav[jj * LtN + ii]) && ltPav[jj * LtN + ii] > y;
                            bool gapX = (Hi(i - 1, j) || Hi(i - 2, j)) && (Hi(i + 1, j) || Hi(i + 2, j));
                            bool gapZ = (Hi(i, j - 1) || Hi(i, j - 2)) && (Hi(i, j + 1) || Hi(i, j + 2));
                            if (!gapX && !gapZ) continue;
                            float wx = o.x + (i + 0.5f) * LtStep, wz = o.z + (j + 0.5f) * LtStep;
                            bool ent = false, lotEdge = false;
                            for (int q = 0; q < 5 && !ent; q++)
                            {
                                float qx = wx + (q == 1 ? 1.5f : q == 2 ? -1.5f : 0f), qz = wz + (q == 3 ? 1.5f : q == 4 ? -1.5f : 0f);
                                if (CityMeshes.ApronAtForTools(map, qx, qz)) ent = true;
                                else if (!lotEdge && CityMeshes.LotPavedForTools(map, new Vector2(qx, qz)) >= 0) lotEdge = true;
                            }
                            if (ent) { gE += cellA; if (float.IsNaN(gx)) { gx = wx; gz = wz; } } else if (lotEdge) gL += cellA; else gO += cellA;
                        }
                    // THE GREEN SLIVERS (the owner's shot 2, as built): grass as the top surface with paving (the concrete
                    // ground, a walk, a road or a lot) within 1 m on both sides, at any height, 0.25 m
                    var gs = LdSlivers(map, tm);
                    slE[md] = gs.ent; slO[md] = gs.other; slX[md] = gs.x; slZ[md] = gs.z;
                    res[md] = (r, ms, dropMs, step, gE, gL, gO, gx, gz);
                    tmBy[md] = tm;
                    if (t.label != "sample") vAll[md] = LdVoidAll(tm);   // (the whole tile at 2 cm: the spot tiles only)
                    if (md == 0) { if (fhLat == null) fhLat = new float[LtN * LtN]; System.Array.Copy(ltLat, fhLat, fhLat.Length); }
                }
                // FALL HOLES (round L2's GFALL, 0.5 m) and GVOID (the fix round's independent check, 2 cm lines exact along
                // their length, over the dropped triangles themselves): where the lattice went (off -> on)
                var fall = new Dictionary<int, (double m2, float x, float z)>();
                var voids = new Dictionary<int, (double rows, double bldOnly, double cols, int tris, int trisVoid, float x, float z, long pts)>();
                for (int md = 1; md <= 2; md++)
                {
                    var tmOn = tmBy[md]; var tmOff = tmBy[0];
                    if (tmOn == null || tmOff == null) continue;
                    double fallM2 = 0; float fx = float.NaN, fz = float.NaN;
                    LtMeasure(tmOn);   // ltLat = the lattice left; the others below
                    var gone = new List<int>();
                    for (int k = 0; k < fhLat.Length; k++) if (!float.IsNaN(fhLat[k]) && float.IsNaN(ltLat[k])) gone.Add(k);
                    if (gone.Count > 0)
                    {
                        var cover = LdCover(tmOn, gone);
                        var o = tmOn.origin;
                        foreach (int k in gone)
                            if (!cover.Contains(k)) { fallM2 += LtStep * LtStep; if (float.IsNaN(fx)) { fx = o.x + (k % LtN + 0.5f) * LtStep; fz = o.z + (k / LtN + 0.5f) * LtStep; } }
                        if (fallM2 > 0 && md == 1) fallTiles++;
                    }
                    fall[md] = (fallM2, fx, fz);
                    voids[md] = LdVoids(tmOff, tmOn, t.tx, t.tz, modeName[md], vcsv);
                }
                foreach (var kv in res)
                {
                    int md = kv.Key; bool on = md != 0; var v = kv.Value; var r = v.r;
                    string key = t.label + "|" + modeName[md];
                    var a = Acc(key);
                    a[0]++; a[1] += r.latM2; a[2] += r.g1M2; a[3] += r.holeM2; a[4] += r.sliverM2; a[5] += v.gapE; a[6] += v.gapL; a[7] += v.gapO;
                    double fallM2 = on && fall.TryGetValue(md, out var fl) ? fl.m2 : 0.0;
                    float fx = on && fall.TryGetValue(md, out var fl2) ? fl2.x : float.NaN, fz = on && fall.TryGetValue(md, out var fl3) ? fl3.z : float.NaN;
                    if (on) a[8] += fallM2;
                    a[9] += r.latTris; a[10] += r.allTris; a[11] += r.subMeshes; a[12] += v.ms; a[13] += v.dropMs; a[14] = System.Math.Max(a[14], v.step);
                    a[15] += slE[md]; a[16] += slO[md];
                    if (exK.TryGetValue(md, out var ek)) { a[17] += ek.kept; a[18] += ek.m2; a[24] += ek.steps; a[25] += ek.gaveUp; }
                    if (on && voids.TryGetValue(md, out var vd)) { a[19] += vd.rows; a[20] += vd.bldOnly; a[21] += vd.trisVoid; a[22] += vd.cols; a[23] += vd.tris; if (vd.rows + vd.cols > 0) a[26]++; a[29] += vd.pts; if (vd.pts > 0) a[30]++; }
                    if (vAll.TryGetValue(md, out var va))
                    {
                        a[27] += va.m2; a[28] += va.under1m;
                        if (!float.IsNaN(va.x)) vcsv.AppendLine(string.Format(LtI, "{0},{1},{2},{3:0.00},{4:0.00},voidall,{5:0.0000},-1", t.tx, t.tz, modeName[md], va.x, va.z, va.under1m));
                    }
                    var oo = new Vector3(t.tx * CityMeshes.TileSize, 0f, t.tz * CityMeshes.TileSize);
                    csv.AppendLine(string.Format(LtI, "{0},{1},{2:0},{3:0},{4},{5},{6:0},{7:0},{8:0.00},{9:0.00},{10:0.00},{11:0.00},{12:0.00},{13},{14},{15:0.00},{16},{17},{18},{19},{20},{21:0.0},{22:0.0},{23:0.00},{24:0.00},{25:0.00},{26},{27},{28:0.0000},{29:0.0000},{30},{31},{32}",
                        t.tx, t.tz, oo.x + 128f, oo.z + 128f, t.label, modeName[md], r.latM2, r.g1M2, r.holeM2, r.sliverM2, v.gapE, v.gapL, v.gapO,
                        float.IsNaN(v.gx) ? "" : v.gx.ToString("0.0", LtI), float.IsNaN(v.gz) ? "" : v.gz.ToString("0.0", LtI),
                        fallM2, !float.IsNaN(fx) ? fx.ToString("0.0", LtI) : "", !float.IsNaN(fz) ? fz.ToString("0.0", LtI) : "",
                        r.latTris, r.allTris, r.subMeshes, v.ms, v.dropMs, v.step, slE[md], slO[md],
                        float.IsNaN(slX[md]) ? "" : slX[md].ToString("0.0", LtI), float.IsNaN(slZ[md]) ? "" : slZ[md].ToString("0.0", LtI),
                        on && voids.TryGetValue(md, out var vd2) ? vd2.rows : 0.0, on && voids.TryGetValue(md, out var vd3) ? vd3.cols : 0.0,
                        on && voids.TryGetValue(md, out var vd4) ? vd4.trisVoid : 0, on && voids.TryGetValue(md, out var vd5) ? vd5.tris : 0,
                        exK.TryGetValue(md, out var ek2) ? ek2.kept : 0));
                }
                for (int md = 0; md < 3; md++) LtDestroy(tmBy[md]);
            }
            CityMeshes.GroundFixOn = was; CityMeshes.GroundFixExact = wasExact;
            File.WriteAllText(Path.Combine(dir, "sanity_GVOID_" + tag + ".csv"), vcsv.ToString());
            int sampled = Mathf.Max(1, (int)(acc.TryGetValue("sample|old", out var so) ? so[0] : acc.TryGetValue("sample|new", out var sn) ? sn[0] : 1));
            double kc = (double)cityTiles / sampleMax;
            log.AppendLine(string.Format(LtI, "GROUND (round L's G, as built, 0.5 m raster): sample tiles {0}..{1} of the hash order ({2} of the {3} tiles of the city's box; city figure = whole sample x {4:0.00}) + {5} spot tiles; modes {6}; {7:0} s",
                from, sampleMax, sampleMax, cityTiles, kc, from == 0 ? spot.Count : 0, gm, clock.Elapsed.TotalSeconds));
            foreach (string set in new[] { "sample", "uptown", "plaza_midwood", "review" })
            {
                acc.TryGetValue(set + "|old", out var A0); acc.TryGetValue(set + "|new", out var A1); acc.TryGetValue(set + "|loose", out var A2);
                double kk = set == "sample" ? kc : 1.0;
                string F(double[] a, int i, double scale, string fmt) => a == null ? "-" : (a[i] * scale).ToString(fmt, LtI);
                log.AppendLine($"  [{set}, {(set == "sample" ? "city-wide est." : "exact")}, tiles {F(A0, 0, 1, "0")} | {F(A1, 0, 1, "0")} | {F(A2, 0, 1, "0")}] ground fix OFF | ON (exact test {(wasExact ? "on" : "OFF")}) | LOOSE (the 0.5 m rule alone)");
                log.AppendLine($"    GVOID (2 cm lines exact along x and z over the dropped triangles; nothing of the ground or road mesh within 6 cm under to 61 cm over the old lattice, no building over it) m2 raw: ON rows {F(A1, 19, 1, "0.0000")} cols {F(A1, 22, 1, "0.0000")} in {F(A1, 21, 1, "0")} of {F(A1, 23, 1, "0")} dropped triangles, {F(A1, 26, 1, "0")} tiles | LOOSE rows {F(A2, 19, 1, "0.0000")} cols {F(A2, 22, 1, "0.0000")} in {F(A2, 21, 1, "0")} of {F(A2, 23, 1, "0")} triangles, {F(A2, 26, 1, "0")} tiles; covered by a building alone m2 ON {F(A1, 20, 1, "0.00")} | LOOSE {F(A2, 20, 1, "0.00")}");
                if (set != "sample")
                    log.AppendLine($"    VOIDS beside G2 (the whole tile, 2 cm lines exact along x: NOTHING drawn at any height - ground, roads, buildings, barriers, water, banks, structure) m2 OLD {F(A0, 27, 1, "0.000")} (under 1 m wide {F(A0, 28, 1, "0.000")}) | ON {F(A1, 27, 1, "0.000")} ({F(A1, 28, 1, "0.000")}) | LOOSE {F(A2, 27, 1, "0.000")} ({F(A2, 28, 1, "0.000")})");
                log.AppendLine($"    GVOIDp (the review's reading: the 2 cm POINTS of those lines, offset 13.7 mm from the drop's 0.5 m grid, with nothing under them) points ON {F(A1, 29, 1, "0")} ({F(A1, 29, VdStep * VdStep, "0.0000")} m2) in {F(A1, 30, 1, "0")} tiles | LOOSE {F(A2, 29, 1, "0")} ({F(A2, 29, VdStep * VdStep, "0.0000")} m2) in {F(A2, 30, 1, "0")} tiles");
                log.AppendLine($"    the exact test kept {F(A1, 17, 1, "0")} triangles ({F(A1, 18, 1, "0.0")} m2 raw) the 0.5 m samples would have dropped; gave up (too many pieces, kept) {F(A1, 25, 1, "0")}; live-build steps {F(A1, 24, 1, "0")} ON | {F(A2, 24, 1, "0")} LOOSE; G1 LOOSE {F(A2, 2, kk, "0")}; build ms a tile LOOSE {(A2 == null ? "-" : (A2[12] / Mathf.Max(1, (float)A2[0])).ToString("0.0", LtI))} (drop {(A2 == null ? "-" : (A2[13] / Mathf.Max(1, (float)A2[0])).ToString("0.0", LtI))}, longest step {F(A2, 14, 1, "0.00")} ms)");
                log.AppendLine($"    G1 m2 {F(A0, 2, kk, "0")} | {F(A1, 2, kk, "0")}; lattice drawn m2 {F(A0, 1, kk, "0")} | {F(A1, 1, kk, "0")}");
                log.AppendLine($"    G2 nothing drawn m2 {F(A0, 3, kk, "0.0")} | {F(A1, 3, kk, "0.0")}; lattice seen in a gap under 1 m {F(A0, 4, kk, "0.0")} | {F(A1, 4, kk, "0.0")} (at a lot entrance {F(A0, 5, kk, "0.0")} | {F(A1, 5, kk, "0.0")}; at a lot's edge {F(A0, 6, kk, "0.0")} | {F(A1, 6, kk, "0.0")}; elsewhere {F(A0, 7, kk, "0.0")} | {F(A1, 7, kk, "0.0")})");
                log.AppendLine($"    GREEN SLIVERS (grass the top surface with paving - the concrete ground, a walk, a road or a lot - within 1 m on both sides, any height; 0.25 m) m2: at a lot entrance {F(A0, 15, kk, "0.0")} | {F(A1, 15, kk, "0.0")}; elsewhere {F(A0, 16, kk, "0.0")} | {F(A1, 16, kk, "0.0")}");
                log.AppendLine($"    FALL HOLES (the lattice gone, nothing collided within 6 cm under to 61 cm over it, no building over it) m2 {F(A1, 8, kk, "0.00")} (raw {F(A1, 8, 1, "0.00")} in the tiles measured)");
                log.AppendLine($"    COST lattice triangles {F(A0, 9, kk, "0")} | {F(A1, 9, kk, "0")}; all triangles {F(A0, 10, kk, "0")} | {F(A1, 10, kk, "0")}; submeshes {F(A0, 11, kk, "0")} | {F(A1, 11, kk, "0")}; build ms a tile {(A0 == null ? "-" : (A0[12] / Mathf.Max(1, (float)A0[0])).ToString("0.0", LtI))} | {(A1 == null ? "-" : (A1[12] / Mathf.Max(1, (float)A1[0])).ToString("0.0", LtI))} (the drop's own {(A1 == null ? "-" : (A1[13] / Mathf.Max(1, (float)A1[0])).ToString("0.0", LtI))} a tile; its LONGEST SINGLE STEP of a sliced build {F(A1, 14, 1, "0.00")} ms)");
                if (set == "sample")
                {
                    var Am = A1 ?? A0;
                    log.AppendLine(string.Format(LtI, "SANITY G1 {0:0} (m2 of ground drawn under another surface, city-wide est., {1}; OFF {2:0})", Am[2] * kk, A1 != null ? "ground fix ON" : "OFF", A0 != null ? A0[2] * kk : double.NaN));
                    log.AppendLine(string.Format(LtI, "SANITY G2 {0:0} (m2: nothing drawn {1:0} + the lattice seen in a gap under 1 m {2:0} - at a lot entrance {3:0}, at a lot's edge {4:0}, elsewhere {5:0} - city-wide est., {6}; OFF {7:0} = {8:0} + {9:0})",
                        (Am[3] + Am[4]) * kk, Am[3] * kk, Am[4] * kk, Am[5] * kk, Am[6] * kk, Am[7] * kk, A1 != null ? "ground fix ON" : "OFF",
                        A0 != null ? (A0[3] + A0[4]) * kk : double.NaN, A0 != null ? A0[3] * kk : double.NaN, A0 != null ? A0[4] * kk : double.NaN));
                    log.AppendLine(string.Format(LtI, "SANITY G2s {0:0} (m2 of GREEN SLIVERS - the owner's shot 2: grass the top surface with paving within 1 m on both sides, at any height - city-wide est., {1}: at a lot entrance {2:0}, elsewhere {3:0}; OFF {4:0})",
                        (Am[15] + Am[16]) * kk, A1 != null ? "ground fix ON" : "OFF", Am[15] * kk, Am[16] * kk, A0 != null ? (A0[15] + A0[16]) * kk : double.NaN));
                    if (A1 != null) log.AppendLine(string.Format(LtI, "SANITY GFALL {0:0.00} (m2 of fall holes with the ground fix on, in {1} of the tiles measured: a drivable sample whose lattice went with nothing collided left at its level; target 0) ; the drop's longest single step {2:0.00} ms (target about 8)", A1[8], fallTiles, A1[14]));
                    if (A1 != null) log.AppendLine(string.Format(LtI, "SANITY GVOID {0:0.0000} (m2 raw, the sample tiles: the dropped lattice's plan with no collided surface at its level and no building over it, 2 cm lines exact along x | along z {1:0.0000}; {2:0} of {3:0} dropped triangles; 2 cm points {5:0}; target 0){4}",
                        A1[19], A1[22], A1[21], A1[23], A2 != null ? string.Format(LtI, " ; LOOSE (the old 0.5 m rule) {0:0.0000} | {1:0.0000} m2 in {2:0} triangles, 2 cm points {3:0}", A2[19], A2[22], A2[21], A2[29]) : "", A1[29]));
                }
            }
            File.WriteAllText(Path.Combine(dir, "sanity_G2_" + tag + ".csv"), csv.ToString());
        }

        const int SlN = 1024;
        const float SlStep = CityMeshes.TileSize / SlN;
        static float[] slY; static byte[] slK;

        /// <summary>THE GREEN SLIVERS of a built tile: at 0.25 m the top surface's kind (1 grass: the ground mesh's
        /// Ground slot, 2 the concrete ground, 3 a walk / bed / paver, 4 the road mesh, 5 a building); a grass top with
        /// paving (2-4) within 1 m on both sides along x or z is a sliver - at a lot entrance (an apron, corridor or
        /// throat within 1.5 m) or elsewhere. The first entrance sliver's place.</summary>
        static (double ent, double other, float x, float z) LdSlivers(CityMap map, CityMeshes.TileMeshes tm)
        {
            if (slY == null) { slY = new float[SlN * SlN]; slK = new byte[SlN * SlN]; }
            for (int i = 0; i < slY.Length; i++) slY[i] = float.NegativeInfinity;
            System.Array.Clear(slK, 0, slK.Length);
            void Ras(Mesh m, CityMeshes.Slot[] slots, int mode)
            {
                if (m == null) return;
                var v = m.vertices;
                for (int sm = 0; sm < m.subMeshCount; sm++)
                {
                    byte kind = (byte)mode;
                    if (mode == 0)
                    {
                        var sl = slots != null && sm < slots.Length ? slots[sm] : CityMeshes.Slot.Ground;
                        kind = sl == CityMeshes.Slot.Ground ? (byte)1 : sl == CityMeshes.Slot.Pavement ? (byte)2 : (byte)3;
                    }
                    var tr = m.GetTriangles(sm);
                    for (int q = 0; q + 2 < tr.Length; q += 3)
                    {
                        Vector3 a = v[tr[q]], b = v[tr[q + 1]], c = v[tr[q + 2]];
                        float minx = Mathf.Min(a.x, Mathf.Min(b.x, c.x)), maxx = Mathf.Max(a.x, Mathf.Max(b.x, c.x));
                        float minz = Mathf.Min(a.z, Mathf.Min(b.z, c.z)), maxz = Mathf.Max(a.z, Mathf.Max(b.z, c.z));
                        int i0 = Mathf.Max(0, Mathf.CeilToInt(minx / SlStep - 0.5f)), i1 = Mathf.Min(SlN - 1, Mathf.FloorToInt(maxx / SlStep - 0.5f));
                        int j0 = Mathf.Max(0, Mathf.CeilToInt(minz / SlStep - 0.5f)), j1 = Mathf.Min(SlN - 1, Mathf.FloorToInt(maxz / SlStep - 0.5f));
                        if (i0 > i1 || j0 > j1) continue;
                        float d = (b.z - c.z) * (a.x - c.x) + (c.x - b.x) * (a.z - c.z);
                        if (Mathf.Abs(d) < 1e-7f) continue;
                        float inv = 1f / d;
                        for (int j = j0; j <= j1; j++)
                        {
                            float pz = (j + 0.5f) * SlStep;
                            for (int i = i0; i <= i1; i++)
                            {
                                float px = (i + 0.5f) * SlStep;
                                float w0 = ((b.z - c.z) * (px - c.x) + (c.x - b.x) * (pz - c.z)) * inv;
                                if (w0 < -1e-4f) continue;
                                float w1 = ((c.z - a.z) * (px - c.x) + (a.x - c.x) * (pz - c.z)) * inv;
                                if (w1 < -1e-4f) continue;
                                float w2 = 1f - w0 - w1;
                                if (w2 < -1e-4f) continue;
                                float y = w0 * a.y + w1 * b.y + w2 * c.y;
                                int k = j * SlN + i;
                                if (y > slY[k]) { slY[k] = y; slK[k] = kind; }
                            }
                        }
                    }
                }
            }
            Ras(tm.ground, tm.groundSlots, 0);
            Ras(tm.roads, null, 4);
            Ras(tm.buildings, null, 5);
            double ent = 0, other = 0; float fx = float.NaN, fz = float.NaN;
            var o = tm.origin;
            const float cell = SlStep * SlStep;
            bool P(int i, int j) { if (i < 0 || j < 0 || i >= SlN || j >= SlN) return false; byte k = slK[j * SlN + i]; return k >= 2 && k <= 4; }
            for (int j = 0; j < SlN; j++)
                for (int i = 0; i < SlN; i++)
                {
                    if (slK[j * SlN + i] != 1) continue;
                    bool gx = (P(i - 1, j) || P(i - 2, j) || P(i - 3, j) || P(i - 4, j)) && (P(i + 1, j) || P(i + 2, j) || P(i + 3, j) || P(i + 4, j));
                    bool gz = (P(i, j - 1) || P(i, j - 2) || P(i, j - 3) || P(i, j - 4)) && (P(i, j + 1) || P(i, j + 2) || P(i, j + 3) || P(i, j + 4));
                    if (!gx && !gz) continue;
                    float wx = o.x + (i + 0.5f) * SlStep, wz = o.z + (j + 0.5f) * SlStep;
                    bool at = false;
                    for (int q = 0; q < 5 && !at; q++)
                        at = CityMeshes.ApronAtForTools(map, wx + (q == 1 ? 1.5f : q == 2 ? -1.5f : 0f), wz + (q == 3 ? 1.5f : q == 4 ? -1.5f : 0f));
                    if (at) { ent += cell; if (float.IsNaN(fx)) { fx = wx; fz = wz; } } else other += cell;
                }
            return (ent, other, fx, fz);
        }

        /// <summary>The samples (of <paramref name="gone"/>) where something collided lies 6 cm under to 61 cm over
        /// the lattice that was there (fhLat), or a building is drawn over it.</summary>
        static HashSet<int> LdCover(CityMeshes.TileMeshes tm, List<int> gone)
        {
            var want = new HashSet<int>(gone);
            var got = new HashSet<int>();
            void Scan(Mesh m, CityMeshes.Slot[] slots, bool ground, bool building)
            {
                if (m == null) return;
                var v = m.vertices;
                for (int sm = 0; sm < m.subMeshCount; sm++)
                {
                    var tr = m.GetTriangles(sm);
                    for (int q = 0; q + 2 < tr.Length; q += 3)
                    {
                        Vector3 a = v[tr[q]], b = v[tr[q + 1]], c = v[tr[q + 2]];
                        float minx = Mathf.Min(a.x, Mathf.Min(b.x, c.x)), maxx = Mathf.Max(a.x, Mathf.Max(b.x, c.x));
                        float minz = Mathf.Min(a.z, Mathf.Min(b.z, c.z)), maxz = Mathf.Max(a.z, Mathf.Max(b.z, c.z));
                        int i0 = Mathf.Max(0, Mathf.CeilToInt(minx / LtStep - 0.5f)), i1 = Mathf.Min(LtN - 1, Mathf.FloorToInt(maxx / LtStep - 0.5f));
                        int j0 = Mathf.Max(0, Mathf.CeilToInt(minz / LtStep - 0.5f)), j1 = Mathf.Min(LtN - 1, Mathf.FloorToInt(maxz / LtStep - 0.5f));
                        if (i0 > i1 || j0 > j1) continue;
                        float d = (b.z - c.z) * (a.x - c.x) + (c.x - b.x) * (a.z - c.z);
                        if (Mathf.Abs(d) < 1e-7f) continue;
                        float inv = 1f / d;
                        for (int j = j0; j <= j1; j++)
                        {
                            float pz = (j + 0.5f) * LtStep;
                            for (int i = i0; i <= i1; i++)
                            {
                                int k = j * LtN + i;
                                if (!want.Contains(k) || got.Contains(k)) continue;
                                float px = (i + 0.5f) * LtStep;
                                float w0 = ((b.z - c.z) * (px - c.x) + (c.x - b.x) * (pz - c.z)) * inv;
                                if (w0 < -1e-4f) continue;
                                float w1 = ((c.z - a.z) * (px - c.x) + (a.x - c.x) * (pz - c.z)) * inv;
                                if (w1 < -1e-4f) continue;
                                float w2 = 1f - w0 - w1;
                                if (w2 < -1e-4f) continue;
                                float y = w0 * a.y + w1 * b.y + w2 * c.y, l = fhLat[k];
                                if (building ? y >= l - 0.05f : (y >= l - 0.06f && y <= l + 0.61f)) got.Add(k);
                            }
                        }
                    }
                }
            }
            Scan(tm.ground, tm.groundSlots, true, false);
            Scan(tm.roads, tm.roadSlots, false, false);
            Scan(tm.buildings, null, false, true);
            return got;
        }

        // ------------------------------------------------------------------ GVOID (round L2 fix round; the review's L2-1)
        // The lattice triangles the drop took (OFF's Ground / Pavement triangles that ON's mesh does not hold, by position),
        // crossed by lines every 2 cm along x and along z (offset 13.7 mm from the 0.5 m grid the drop samples), each line
        // EXACT along its length: the stretches where no triangle of ON's ground or road mesh (the game's two MeshColliders,
        // any slot) lies within 6 cm under to 61 cm over the lattice that was there, and no building (its collider mesh) is
        // drawn over it at any height. Nothing of the drop's own state is read: only the two built tiles' meshes.
        const float VdStep = 0.02f, VdOff = 0.0137f;
        const double VdTol = 1e-4, VdLo = -0.06, VdHi = 0.61, VdBldLo = -0.05;
        const int VdCN = 128;
        const float VdCStep = CityMeshes.TileSize / VdCN;
        static readonly List<Vector3> vdTri = new List<Vector3>(1 << 17);
        static readonly List<bool> vdBld = new List<bool>(1 << 15);
        static List<int>[] vdCell;
        static int[] vdStamp = new int[1 << 15];
        static int vdStampNo;
        struct VdIv { public double a, b; public bool bld; }
        static readonly List<VdIv> vdIv = new List<VdIv>(256);
        static readonly System.Comparison<VdIv> vdCmp = (p, q) => p.a.CompareTo(q.a);

        /// <summary>(round L2 fix round, the review's L2-4: "a void count (nothing drawn at 2 cm or finer) beside G2") THE
        /// WHOLE TILE's voids: lines every 2 cm along x (offset 13.7 mm), each exact along its length, where NO triangle of the
        /// ground, road, building (collider), barrier or water mesh lies over the plan point at any height - see-through to
        /// nothing. m2 and the stretches under 1 m wide (cracks and slots) apart; the first place.</summary>
        static (double m2, double under1m, float x, float z) LdVoidAll(CityMeshes.TileMeshes tm)
        {
            vdTri.Clear(); vdBld.Clear();
            if (vdCell == null) { vdCell = new List<int>[VdCN * VdCN]; for (int i = 0; i < vdCell.Length; i++) vdCell[i] = new List<int>(16); }
            else for (int i = 0; i < vdCell.Length; i++) vdCell[i].Clear();
            void AddMesh(Mesh m)
            {
                if (m == null) return;
                var v = m.vertices;
                for (int sm = 0; sm < m.subMeshCount; sm++)
                {
                    var tr = m.GetTriangles(sm);
                    for (int q = 0; q + 2 < tr.Length; q += 3)
                    {
                        Vector3 a = v[tr[q]], b = v[tr[q + 1]], c = v[tr[q + 2]];
                        float d = (b.x - a.x) * (c.z - a.z) - (b.z - a.z) * (c.x - a.x);
                        if (Mathf.Abs(d) < 1e-7f) continue;
                        float minz = Mathf.Min(a.z, Mathf.Min(b.z, c.z)), maxz = Mathf.Max(a.z, Mathf.Max(b.z, c.z));
                        float minx = Mathf.Min(a.x, Mathf.Min(b.x, c.x)), maxx = Mathf.Max(a.x, Mathf.Max(b.x, c.x));
                        if (maxx < 0f || maxz < 0f || minx > CityMeshes.TileSize || minz > CityMeshes.TileSize) continue;
                        int id = vdBld.Count;
                        vdTri.Add(a); vdTri.Add(b); vdTri.Add(c); vdBld.Add(false);
                        // rows only: bin by z (one cell row per 2 m band, every column it spans)
                        int i0 = Mathf.Clamp(Mathf.FloorToInt(minx / VdCStep), 0, VdCN - 1), i1 = Mathf.Clamp(Mathf.FloorToInt(maxx / VdCStep), 0, VdCN - 1);
                        int j0 = Mathf.Clamp(Mathf.FloorToInt(minz / VdCStep), 0, VdCN - 1), j1 = Mathf.Clamp(Mathf.FloorToInt(maxz / VdCStep), 0, VdCN - 1);
                        for (int j = j0; j <= j1; j++) for (int i = i0; i <= i1; i++) vdCell[j * VdCN + i].Add(id);
                    }
                }
            }
            AddMesh(tm.ground); AddMesh(tm.roads); AddMesh(tm.buildingCollider != null ? tm.buildingCollider : tm.buildings);
            AddMesh(tm.barriers); AddMesh(tm.water); AddMesh(tm.banks); AddMesh(tm.structure);
            if (vdStamp.Length < vdBld.Count) vdStamp = new int[Mathf.NextPowerOfTwo(vdBld.Count + 1)];
            double m2 = 0, u1 = 0; float fx = float.NaN, fz = float.NaN;
            var o = tm.origin;
            int rows = Mathf.FloorToInt((CityMeshes.TileSize - VdOff) / VdStep) + 1;
            for (int k = 0; k < rows; k++)
            {
                double w = VdOff + k * (double)VdStep;
                vdIv.Clear();
                if (++vdStampNo == int.MaxValue) { System.Array.Clear(vdStamp, 0, vdStamp.Length); vdStampNo = 1; }
                int cw = Mathf.Clamp(Mathf.FloorToInt((float)w / VdCStep), 0, VdCN - 1);
                for (int cu = 0; cu < VdCN; cu++)
                {
                    var cell = vdCell[cw * VdCN + cu];
                    for (int q = 0; q < cell.Count; q++)
                    {
                        int id = cell[q];
                        if (vdStamp[id] == vdStampNo) continue;
                        vdStamp[id] = vdStampNo;
                        if (!VdSpan(vdTri[3 * id], vdTri[3 * id + 1], vdTri[3 * id + 2], w, true, out double ca, out double cb)) continue;
                        ca = System.Math.Max(ca, 0.0); cb = System.Math.Min(cb, CityMeshes.TileSize);
                        if (cb > ca) vdIv.Add(new VdIv { a = ca, b = cb });
                    }
                }
                vdIv.Sort(vdCmp);
                double cur = 0.0;
                void Gap(double g0, double g1)
                {
                    double len = g1 - g0;
                    if (len <= VdTol) return;
                    m2 += len * VdStep; if (len < 1.0) u1 += len * VdStep;
                    if (float.IsNaN(fx) && len < 1.0) { fx = o.x + (float)(0.5 * (g0 + g1)); fz = o.z + (float)w; }
                }
                foreach (var iv in vdIv)
                {
                    if (iv.a > cur + VdTol) Gap(cur, iv.a);
                    if (iv.b > cur) cur = iv.b;
                }
                if (CityMeshes.TileSize > cur + VdTol) Gap(cur, CityMeshes.TileSize);
            }
            return (m2, u1, fx, fz);
        }

        static List<Vector3> LdGoneTris(CityMeshes.TileMeshes off, CityMeshes.TileMeshes on)
        {
            ulong Key(Vector3 a, Vector3 b, Vector3 c)
            {
                ulong h = 1469598103934665603UL;
                void M(float f) { h ^= (ulong)(long)Mathf.RoundToInt(f * 1000f); h *= 1099511628211UL; }
                M(a.x); M(a.y); M(a.z); M(b.x); M(b.y); M(b.z); M(c.x); M(c.y); M(c.z);
                return h;
            }
            void Each(CityMeshes.TileMeshes tm, System.Action<Vector3, Vector3, Vector3> f)
            {
                if (tm == null || tm.ground == null || tm.groundSlots == null) return;
                var v = tm.ground.vertices;
                for (int sm = 0; sm < tm.ground.subMeshCount && sm < tm.groundSlots.Length; sm++)
                {
                    var sl = tm.groundSlots[sm];
                    if (sl != CityMeshes.Slot.Ground && sl != CityMeshes.Slot.Pavement) continue;
                    var tr = tm.ground.GetTriangles(sm);
                    for (int q = 0; q + 2 < tr.Length; q += 3) f(v[tr[q]], v[tr[q + 1]], v[tr[q + 2]]);
                }
            }
            var have = new Dictionary<ulong, int>();
            Each(on, (a, b, c) => { var k = Key(a, b, c); have[k] = (have.TryGetValue(k, out int n) ? n : 0) + 1; });
            var gone = new List<Vector3>();
            Each(off, (a, b, c) =>
            {
                var k = Key(a, b, c);
                if (have.TryGetValue(k, out int n) && n > 0) have[k] = n - 1;
                else { gone.Add(a); gone.Add(b); gone.Add(c); }
            });
            return gone;
        }

        static double VdPlaneY(Vector3 a, Vector3 b, Vector3 c, double x, double z)
        {
            double d = ((double)b.z - c.z) * ((double)a.x - c.x) + ((double)c.x - b.x) * ((double)a.z - c.z);
            double w0 = (((double)b.z - c.z) * (x - c.x) + ((double)c.x - b.x) * (z - c.z)) / d;
            double w1 = (((double)c.z - a.z) * (x - c.x) + ((double)a.x - c.x) * (z - c.z)) / d;
            return w0 * a.y + w1 * b.y + (1.0 - w0 - w1) * c.y;
        }

        /// <summary>The triangle's span on the line u = <paramref name="w"/> (alongX: the line z = w, the span in x; else
        /// the line x = w, the span in z); false when the line misses it.</summary>
        static bool VdSpan(Vector3 a, Vector3 b, Vector3 c, double w, bool alongX, out double lo, out double hi)
        {
            lo = double.MaxValue; hi = double.MinValue;
            for (int e = 0; e < 3; e++)
            {
                Vector3 p = e == 0 ? a : e == 1 ? b : c, q = e == 0 ? b : e == 1 ? c : a;
                double pw = alongX ? p.z : p.x, qw = alongX ? q.z : q.x, pu = alongX ? p.x : p.z, qu = alongX ? q.x : q.z;
                if ((pw - w) * (qw - w) > 0.0) continue;
                if (pw == qw) { if (pw == w) { lo = System.Math.Min(lo, System.Math.Min(pu, qu)); hi = System.Math.Max(hi, System.Math.Max(pu, qu)); } continue; }
                double u = pu + (w - pw) * (qu - pu) / (qw - pw);
                lo = System.Math.Min(lo, u); hi = System.Math.Max(hi, u);
            }
            return hi >= lo;
        }

        static long vdPts;

        static (double rows, double bldOnly, double cols, int tris, int trisVoid, float x, float z, long pts) LdVoids(CityMeshes.TileMeshes off, CityMeshes.TileMeshes on, int tx, int tz, string mode, StringBuilder vcsv)
        {
            vdPts = 0;
            var gone = LdGoneTris(off, on);
            int nT = gone.Count / 3;
            if (nT == 0) return (0, 0, 0, 0, 0, float.NaN, float.NaN, 0);
            vdTri.Clear(); vdBld.Clear();
            if (vdCell == null) { vdCell = new List<int>[VdCN * VdCN]; for (int i = 0; i < vdCell.Length; i++) vdCell[i] = new List<int>(16); }
            else for (int i = 0; i < vdCell.Length; i++) vdCell[i].Clear();
            void AddMesh(Mesh m, bool bld)
            {
                if (m == null) return;
                var v = m.vertices;
                for (int sm = 0; sm < m.subMeshCount; sm++)
                {
                    var tr = m.GetTriangles(sm);
                    for (int q = 0; q + 2 < tr.Length; q += 3)
                    {
                        Vector3 a = v[tr[q]], b = v[tr[q + 1]], c = v[tr[q + 2]];
                        float d = (b.x - a.x) * (c.z - a.z) - (b.z - a.z) * (c.x - a.x);
                        if (Mathf.Abs(d) < 1e-7f) continue;
                        float minx = Mathf.Min(a.x, Mathf.Min(b.x, c.x)), maxx = Mathf.Max(a.x, Mathf.Max(b.x, c.x));
                        float minz = Mathf.Min(a.z, Mathf.Min(b.z, c.z)), maxz = Mathf.Max(a.z, Mathf.Max(b.z, c.z));
                        if (maxx < -1f || maxz < -1f || minx > CityMeshes.TileSize + 1f || minz > CityMeshes.TileSize + 1f) continue;
                        int id = vdBld.Count;
                        vdTri.Add(a); vdTri.Add(b); vdTri.Add(c); vdBld.Add(bld);
                        int i0 = Mathf.Clamp(Mathf.FloorToInt(minx / VdCStep), 0, VdCN - 1), i1 = Mathf.Clamp(Mathf.FloorToInt(maxx / VdCStep), 0, VdCN - 1);
                        int j0 = Mathf.Clamp(Mathf.FloorToInt(minz / VdCStep), 0, VdCN - 1), j1 = Mathf.Clamp(Mathf.FloorToInt(maxz / VdCStep), 0, VdCN - 1);
                        for (int j = j0; j <= j1; j++) for (int i = i0; i <= i1; i++) vdCell[j * VdCN + i].Add(id);
                    }
                }
            }
            AddMesh(on.ground, false);
            AddMesh(on.roads, false);
            AddMesh(on.buildingCollider != null ? on.buildingCollider : on.buildings, true);
            if (vdStamp.Length < vdBld.Count) vdStamp = new int[Mathf.NextPowerOfTwo(vdBld.Count + 1)];
            double rows = 0, bldOnly = 0, cols = 0; int trisVoid = 0; float fx = float.NaN, fz = float.NaN; int listed = 0;
            var o = on.origin;
            for (int ti = 0; ti < nT; ti++)
            {
                Vector3 A = gone[3 * ti], B = gone[3 * ti + 1], C = gone[3 * ti + 2];
                double dT = ((double)B.z - C.z) * ((double)A.x - C.x) + ((double)C.x - B.x) * ((double)A.z - C.z);
                if (System.Math.Abs(dT) < 1e-10) continue;
                bool tVoid = false;
                for (int dir = 0; dir < 2; dir++)
                {
                    bool alongX = dir == 0;   // lines z = w (spans in x) | lines x = w (spans in z)
                    float wMin = alongX ? Mathf.Min(A.z, Mathf.Min(B.z, C.z)) : Mathf.Min(A.x, Mathf.Min(B.x, C.x));
                    float wMax = alongX ? Mathf.Max(A.z, Mathf.Max(B.z, C.z)) : Mathf.Max(A.x, Mathf.Max(B.x, C.x));
                    for (int k = Mathf.CeilToInt((wMin - VdOff) / VdStep); VdOff + k * VdStep <= wMax; k++)
                    {
                        double w = VdOff + k * (double)VdStep;
                        if (!VdSpan(A, B, C, w, alongX, out double ua, out double ub) || ub - ua < 1e-6) continue;
                        vdIv.Clear();
                        if (++vdStampNo == int.MaxValue) { System.Array.Clear(vdStamp, 0, vdStamp.Length); vdStampNo = 1; }
                        int cw = Mathf.Clamp(Mathf.FloorToInt((float)w / VdCStep), 0, VdCN - 1);
                        int c0 = Mathf.Clamp(Mathf.FloorToInt((float)ua / VdCStep), 0, VdCN - 1), c1 = Mathf.Clamp(Mathf.FloorToInt((float)ub / VdCStep), 0, VdCN - 1);
                        for (int cu = c0; cu <= c1; cu++)
                        {
                            var cell = vdCell[alongX ? cw * VdCN + cu : cu * VdCN + cw];
                            for (int q = 0; q < cell.Count; q++)
                            {
                                int id = cell[q];
                                if (vdStamp[id] == vdStampNo) continue;
                                vdStamp[id] = vdStampNo;
                                Vector3 P = vdTri[3 * id], Q = vdTri[3 * id + 1], R = vdTri[3 * id + 2];
                                if (!VdSpan(P, Q, R, w, alongX, out double ca, out double cb)) continue;
                                ca = System.Math.Max(ca, ua); cb = System.Math.Min(cb, ub);
                                if (cb <= ca) continue;
                                // the height window along the line (linear: solved at the span's ends)
                                double xa = alongX ? ca : w, za = alongX ? w : ca, xb = alongX ? cb : w, zb = alongX ? w : cb;
                                double da = VdPlaneY(P, Q, R, xa, za) - VdPlaneY(A, B, C, xa, za);
                                double db = VdPlaneY(P, Q, R, xb, zb) - VdPlaneY(A, B, C, xb, zb);
                                bool bld = vdBld[id];
                                double lo = bld ? VdBldLo : VdLo, hi = bld ? double.MaxValue : VdHi;
                                double s0 = ca, s1 = cb;
                                if (System.Math.Abs(db - da) < 1e-12) { if (da < lo || da > hi) continue; }
                                else
                                {
                                    double tLo = (lo - da) / (db - da), tHi = (hi - da) / (db - da);
                                    double t0 = System.Math.Min(tLo, tHi), t1 = System.Math.Max(tLo, tHi);
                                    t0 = System.Math.Max(t0, 0.0); t1 = System.Math.Min(t1, 1.0);
                                    if (t1 <= t0) continue;
                                    s0 = ca + (cb - ca) * t0; s1 = ca + (cb - ca) * t1;
                                }
                                vdIv.Add(new VdIv { a = s0, b = s1, bld = bld });
                            }
                        }
                        vdIv.Sort(vdCmp);
                        double gapAll = 0, gapNoBld = 0;
                        for (int pass = 0; pass < 2; pass++)
                        {
                            double cur = ua, gap = 0; double firstGap = double.NaN;
                            // (the review's own reading as well: the 2 cm POINTS of the line - x = 13.7 mm + i x 2 cm on a row -
                            // that fall in a gap of any width; a point lands in a hairline seam about as often as the seam is
                            // wide over 2 cm, in a 3-5 mm crack every few lines)
                            void Pts(double g0, double g1)
                            {
                                if (pass != 0 || !alongX || g1 <= g0) return;
                                for (int pi = Mathf.CeilToInt((float)((g0 - VdOff) / VdStep)); VdOff + pi * (double)VdStep < g1; pi++)
                                {
                                    double px = VdOff + pi * (double)VdStep;
                                    if (px > g0 && px > ua && px < ub) vdPts++;
                                }
                            }
                            foreach (var iv in vdIv)
                            {
                                if (pass == 1 && iv.bld) continue;
                                if (iv.a > cur) Pts(cur, iv.a);
                                if (iv.a > cur + VdTol) { gap += iv.a - cur; if (double.IsNaN(firstGap)) firstGap = cur; }
                                if (iv.b > cur) cur = iv.b;
                                if (cur >= ub) break;
                            }
                            if (ub > cur) Pts(cur, ub);
                            if (ub > cur + VdTol) { gap += ub - cur; if (double.IsNaN(firstGap)) firstGap = cur; }
                            if (pass == 0)
                            {
                                gapAll = gap;
                                if (gap > 0)
                                {
                                    float px = (float)(alongX ? firstGap : w), pz = (float)(alongX ? w : firstGap);
                                    if (float.IsNaN(fx)) { fx = o.x + px; fz = o.z + pz; }
                                    if (listed < 60) { listed++; vcsv.AppendLine(string.Format(LtI, "{0},{1},{2},{3:0.00},{4:0.00},{5},{6:0.0000},{7}", tx, tz, mode, o.x + px, o.z + pz, alongX ? "x" : "z", gap, ti)); }
                                }
                            }
                            else gapNoBld = gap;
                        }
                        if (gapAll > 0) tVoid = true;
                        if (alongX) { rows += gapAll * VdStep; bldOnly += System.Math.Max(0.0, gapNoBld - gapAll) * VdStep; }
                        else cols += gapAll * VdStep;
                    }
                }
                if (tVoid) trisVoid++;
            }
            return (rows, bldOnly, cols, nT, trisVoid, fx, fz, vdPts);
        }

        // ------------------------------------------------------------------ DUMP: the triangles round a point (the gaps' shape)
        static void LdDump(CityMap map, CityMeshes.Trims trims, Dictionary<long, List<CityBuildings.B>> proc, string dir, string tag, StringBuilder log)
        {
            string pts = System.Environment.GetEnvironmentVariable("PSX_SANITY_DUMP");
            if (string.IsNullOrEmpty(pts)) return;
            var sb = new StringBuilder("pt,mesh,slot,ax,ay,az,bx,by,bz,cx,cy,cz\n");
            int pn = 0;
            foreach (var spec in pts.Split(';'))
            {
                var c = spec.Split(',');
                if (c.Length < 2) continue;
                float px = float.Parse(c[0], LtI), pz = float.Parse(c[1], LtI), r = c.Length > 2 ? float.Parse(c[2], LtI) : 6f;
                int tx = Mathf.FloorToInt(px / CityMeshes.TileSize), tz = Mathf.FloorToInt(pz / CityMeshes.TileSize);
                var tm = CityMeshes.Build(map, trims, proc, tx, tz);
                if (tm == null) continue;
                var o = tm.origin;
                void D(string name, Mesh m, CityMeshes.Slot[] slots)
                {
                    if (m == null) return;
                    var v = m.vertices;
                    for (int sm = 0; sm < m.subMeshCount; sm++)
                    {
                        string sl = slots != null && sm < slots.Length ? slots[sm].ToString() : "sm" + sm;
                        var tr = m.GetTriangles(sm);
                        for (int q = 0; q + 2 < tr.Length; q += 3)
                        {
                            Vector3 a = v[tr[q]] + o, b = v[tr[q + 1]] + o, cc = v[tr[q + 2]] + o;
                            float mx = (a.x + b.x + cc.x) / 3f, mz = (a.z + b.z + cc.z) / 3f;
                            float minx = Mathf.Min(a.x, Mathf.Min(b.x, cc.x)), maxx = Mathf.Max(a.x, Mathf.Max(b.x, cc.x));
                            float minz = Mathf.Min(a.z, Mathf.Min(b.z, cc.z)), maxz = Mathf.Max(a.z, Mathf.Max(b.z, cc.z));
                            if (maxx < px - r || minx > px + r || maxz < pz - r || minz > pz + r) continue;
                            sb.AppendLine(string.Format(LtI, "{0},{1},{2},{3:0.000},{4:0.000},{5:0.000},{6:0.000},{7:0.000},{8:0.000},{9:0.000},{10:0.000},{11:0.000}", pn, name, sl, a.x, a.y, a.z, b.x, b.y, b.z, cc.x, cc.y, cc.z));
                        }
                    }
                }
                D("ground", tm.ground, tm.groundSlots); D("roads", tm.roads, tm.roadSlots); D("kerbs", tm.kerbs, null); D("buildings", tm.buildings, null); D("barriers", tm.barriers, null);
                // the plan data round it: aprons and lots each 0.5 m
                for (float yy = pz - r; yy <= pz + r; yy += 0.5f)
                    for (float xx = px - r; xx <= px + r; xx += 0.5f)
                    {
                        bool ap = CityMeshes.ApronAtForTools(map, xx, yy); int lot = CityMeshes.LotPavedForTools(map, new Vector2(xx, yy));
                        if (ap || lot >= 0) sb.AppendLine(string.Format(LtI, "{0},plan,{1},{2:0.00},0,{3:0.00},{4},0,0,0,0,0", pn, ap ? "apron" : "lot", xx, yy, lot));
                    }
                LtDestroy(tm);
                pn++;
            }
            File.WriteAllText(Path.Combine(dir, "sanity_dump_" + tag + ".csv"), sb.ToString());
            log.AppendLine($"DUMP {pn} points to sanity_dump_{tag}.csv");
        }
    }
}
