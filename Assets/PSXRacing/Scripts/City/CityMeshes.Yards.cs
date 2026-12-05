using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.City
{
    // ======================================================================
    //  THE YARDS AS CAR PARKS AND SERVICE YARDS (city-ground round 3,
    //  2026-12-04; the owner's Charlotte list: "ground around city"). Since
    //  PC96 the asphalt yard of a shop's or a works' landuse parcel
    //  (CityMeshes.Parcels) was a bare slab: no bays, no islands, no way in.
    //
    //  THE RULE (InstallYardLots, once per map at the end of CityMap.Parse,
    //  before the lot entrances; nothing maps these aisles, so by rule):
    //   - the parcel's main building (its largest non-house footprint) has a
    //     FRONT: for a shop or an office (retail, commercial) the wall with
    //     the most yard before it, for a works (industrial) the wall that
    //     faces its nearest street;
    //   - rows run parallel to that wall (the aerials: strip malls and big
    //     boxes alike), an AISLE (7.3 m) along the store front past its
    //     apron, then modules of two stall rows (5.49 m each) back to back
    //     and the next aisle, as far as the yard reaches; a works gets one
    //     aisle and one row before its street-side wall, no wider than the
    //     wall (an open apron round it);
    //   - every run is a LOT (CityMap.Lot, yard = true) on the yard's own
    //     asphalt: its stall lines, a raised kerbed grass ISLAND at each row
    //     end and every 16 stalls (each with a tree, CityTrees.PlantLots);
    //     no kerb round it (the yard goes on past it);
    //   - the lot entrances then give it a way in from its street as they do
    //     a mapped lot (InstallLotEntrances: the kerb cut, the corridor, no
    //     stall across it);
    //   - a yard too small for one aisle and one row of 3 bays stays plain.
    //  GREEN AT THE STREET: a yard stops YardSetbackM short of a street's
    //  walk (by parcel kind, fitted on the aerials); the strip is grass and
    //  takes trees.
    //  PSX_CITY_YARDS=0: the yards as in PC96 (no rows, no setback).
    // ======================================================================
    public static partial class CityMeshes
    {
        public static bool YardsOn = System.Environment.GetEnvironmentVariable("PSX_CITY_YARDS") != "0";
        /// <summary>The grass strip past a street's walk before a yard, m, by parcel kind
        /// (1 commercial, 2 retail, 3 industrial): fitted on the 130 places' aerials (fit3.py).</summary>
        public static readonly float[] YardSetbackM = System.Environment.GetEnvironmentVariable("PSX_CITY_YARDSETBACK") == "0" ? new[] { 0f, 0f, 0f, 0f } : new[] { 0f, 8f, 0f, 25f };   // (PSX_CITY_YARDSETBACK=0: no grass strip - a probe)
        public const float YardAisleM = 7.3f, YardIslandW = StallW;
        const float YardCellM = 2f;
        const int YardMidIslandEvery = 16, YardMinStalls = 3;

        public static class YardStats
        {
            public static int parcels, laid, lots, stalls, islands, runs, tooSmall, noFront, stubs, waysCleared, islandsCleared, streetRows;
            public static readonly int[] byKind = new int[4], laidByKind = new int[4];
            public static float ms;
            public static long tScan, tCanopy, tRest, tRoad;
            static float Ms(long t) => (float)(t * 1000.0 / System.Diagnostics.Stopwatch.Frequency);
            public static void Reset() { parcels = laid = lots = stalls = islands = runs = tooSmall = noFront = stubs = streetRows = 0; ms = 0f; tScan = tCanopy = tRest = tRoad = 0; System.Array.Clear(byKind, 0, 4); System.Array.Clear(laidByKind, 0, 4); }
            public static string Line() =>
                $"yards ({(YardsOn && Ground2On ? "ON" : "OFF")}): {parcels} yard parcels (commercial {byKind[1]}, retail {byKind[2]}, industrial {byKind[3]}); " +
                $"{laid} laid out with rows (commercial {laidByKind[1]}, retail {laidByKind[2]}, industrial {laidByKind[3]}), {tooSmall} too small for a row, {noFront} with no yard before a wall, {stubs} given a driveway square only, {streetRows} street rows; " +
                $"{lots} lots, {runs} stall runs, {stalls} stalls, {islands} islands ({islandsCleared} taken out of {waysCleared} entrances' ways and sight lines); {YardSource}, {ms:0} ms (parcel scan {Ms(tScan):0}, canopy {Ms(tCanopy):0}, buildings/streets/lots {Ms(tRest):0}, of it streets {Ms(tRoad):0})";
        }
        /// <summary>The first yard lot in map.lots (-1: none).</summary>
        public static int YardLotsFrom = -1;

        // ---- the setback on the tile (PrepareGround2): the streets near the window's yard parcels
        struct YRoad { public Vector2 a, b; public float hw; }
        static readonly List<YRoad> g2Roads = new List<YRoad>(64);
        static readonly List<int>[] g2RGrid = new List<int>[G2GridN * G2GridN];
        static readonly HashSet<int> yardSegs = new HashSet<int>();

        static bool YardRoadEdge(CityMap.Edge e) => !e.tunnel && !e.bridge;
        static float YardRoadHalf(CityMap.Edge e) => e.HalfMax + WalkW;

        /// <summary>(G2PrepareParcels) the streets within reach of the window's yards, and the setback's
        /// lines (parallel to each street piece) among the parcel edges the cells are cut along.</summary>
        static void G2PrepareSetback(CityMap map)
        {
            g2Roads.Clear();
            foreach (var l in g2RGrid) l?.Clear();
            if (!YardsOn || !g2AnyYard) return;
            float maxS = 0f; bool[] kinds = new bool[4];
            foreach (var tp in g2Parcels) if (tp.yard && YardSetbackM[tp.kind] > 0f) { kinds[tp.kind] = true; maxS = Mathf.Max(maxS, YardSetbackM[tp.kind]); }
            if (maxS <= 0f) return;
            var lo = new Vector2(g2GridX0, g2GridZ0); var hi = lo + Vector2.one * (G2GridN * G2GridCell);
            yardSegs.Clear();
            map.EdgeSegsInRect(lo - Vector2.one * 60f, hi + Vector2.one * 60f, yardSegs);
            foreach (int packed in yardSegs)
            {
                var e = map.edges[packed >> 12]; int si = packed & 0xFFF;
                if (si + 1 >= e.pts.Length || !YardRoadEdge(e)) continue;
                Vector2 a = e.pts[si], b = e.pts[si + 1];
                float hw = YardRoadHalf(e), R = hw + maxS + 0.5f;
                int k = g2Roads.Count;
                g2Roads.Add(new YRoad { a = a, b = b, hw = hw });
                G2Register(g2RGrid, k, Mathf.Min(a.x, b.x) - R, Mathf.Min(a.y, b.y) - R, Mathf.Max(a.x, b.x) + R, Mathf.Max(a.y, b.y) + R);
                // the strip's edge: the piece's offsets at each kind's setback, either side
                var d = b - a; float L = d.magnitude; if (L < 0.05f) continue;
                var n = new Vector2(-d.y, d.x) / L; var u = d / L;
                for (int kd = 1; kd <= 3; kd++)
                {
                    if (!kinds[kd]) continue;
                    float off = hw + YardSetbackM[kd];
                    for (int sd = -1; sd <= 1; sd += 2)
                    {
                        Vector2 s0 = a + n * (sd * off) - u * 0.05f, s1 = b + n * (sd * off) + u * 0.05f;
                        int si2 = g2PSegs.Count;
                        g2PSegs.Add(new[] { s0, s1 });
                        G2Register(g2SGrid, si2, Mathf.Min(s0.x, s1.x), Mathf.Min(s0.y, s1.y), Mathf.Max(s0.x, s1.x), Mathf.Max(s0.y, s1.y));
                    }
                }
            }
        }

        /// <summary>Is a plan point within the setback of parcel kind <paramref name="kind"/> (tile state)?</summary>
        static bool G2InSetback(Vector2 p, int kind)
        {
            if (!YardsOn || YardSetbackM[kind] <= 0f || g2Roads.Count == 0) return false;
            int gx = Mathf.FloorToInt((p.x - g2GridX0) / G2GridCell), gz = Mathf.FloorToInt((p.y - g2GridZ0) / G2GridCell);
            if ((uint)gx >= G2GridN || (uint)gz >= G2GridN) return false;
            var l = g2RGrid[gz * G2GridN + gx];
            if (l == null) return false;
            float S = YardSetbackM[kind];
            foreach (int k in l)
            {
                var r = g2Roads[k];
                if (SegDist(p, r.a, r.b) < r.hw + S) return true;
            }
            return false;
        }

        /// <summary>The same with no tile state (the trees, the layout).</summary>
        static bool YardInSetbackAt(CityMap map, Vector2 p, int kind)
        {
            if (!YardsOn || YardSetbackM[kind] <= 0f) return false;
            float S = YardSetbackM[kind];
            yardSegs.Clear();
            map.EdgeSegsInRect(p - Vector2.one * (S + 30f), p + Vector2.one * (S + 30f), yardSegs);
            foreach (int packed in yardSegs)
            {
                var e = map.edges[packed >> 12]; int si = packed & 0xFFF;
                if (si + 1 >= e.pts.Length || !YardRoadEdge(e)) continue;
                if (SegDist(p, e.pts[si], e.pts[si + 1]) < YardRoadHalf(e) + S) return true;
            }
            return false;
        }


        // ---- the layout -------------------------------------------------------
        /// <summary>
        /// THE PASS (once per map, CityMap.Parse, before InstallLotEntrances): every yard parcel's rows
        /// as lots appended to map.lots. Deterministic from the map alone, in parcel order.
        /// </summary>
        public static void InstallYardLots(CityMap map)
        {
            YardStats.Reset(); YardLotsFrom = -1;
            if (!YardsOn || !Ground2On || !LotsOn || map == null || map.footprints == null) return;
            var clock = System.Diagnostics.Stopwatch.StartNew();
            EnsureParcels();
            if (parcels == null || parcels.Length == 0) { Debug.LogWarning("[City] yards: no parcels (charlotte_landuse.bytes)"); return; }
            var lots = new List<CityMap.Lot>(map.lots ?? System.Array.Empty<CityMap.Lot>());
            int l0 = lots.Count;
            yRecs.Clear(); YardDebug.Clear(); yDbgPts.Clear(); yardGroups = null; YardReadVetoes();
            foreach (var item in (System.Environment.GetEnvironmentVariable("PSX_YARD_DEBUG") ?? "").Split('/'))
            {
                var v = item.Split(','); if (v.Length < 2) continue;
                yDbgPts.Add(new Vector2(float.Parse(v[v.Length - 2], System.Globalization.CultureInfo.InvariantCulture), float.Parse(v[v.Length - 1], System.Globalization.CultureInfo.InvariantCulture)));
            }
            yardKey = YardKeyOf(map, l0);
            var kept = YardRead(yardKey);
            YardSource = kept != null ? "read from " + YardResName + ".bytes" : "worked out at load";
            if (kept == null && System.Environment.GetEnvironmentVariable("PSX_YARDS_LIVE") != "1")
                Debug.LogWarning("[City] charlotte_yards.bytes is missing or was made for other city data or another rule: the yards' rows are worked out now (tens of seconds at load). " +
                                 "Remake it: Unity -executeMethod PSXRacing.EditorTools.CityAudit.YardBake");
            for (int pi = 0; pi < parcels.Length; pi++)
            {
                var pc = parcels[pi];
                if (pc.hole || pc.kind < 1 || pc.kind > 3 || G2YardRule[pc.kind] == 0) continue;
                var mid = new Vector2(0.5f * (pc.box.x + pc.box.z), 0.5f * (pc.box.y + pc.box.w));
                if (Vector2.Distance(mid, map.uptown) < G2UptownM) continue;
                if (G2YardNeedsBuilding && !ParcelHasBuilding(map, pi)) continue;
                YardStats.parcels++; YardStats.byKind[pc.kind]++;
                if (kept != null) continue;
                int before = lots.Count, stubs0 = YardStats.stubs;
                yParcel = pi;
                YardLayout(map, pi, lots, l0);
                if (lots.Count - before > YardStats.stubs - stubs0) { YardStats.laid++; YardStats.laidByKind[pc.kind]++; }
            }
            if (kept != null)
            {
                var laid = new HashSet<int>();
                foreach (var rec in kept)
                {
                    var lot = YardLotFrom(map, rec);
                    if (lot == null) continue;
                    lots.Add(lot); yRecs.Add(rec);
                    if (rec.D < 0f) { YardStats.stubs++; continue; }
                    if (laid.Add(rec.parcel)) { YardStats.laid++; YardStats.laidByKind[rec.kind]++; }
                }
            }
            if (lots.Count > l0) { YardLotsFrom = l0; map.lots = lots.ToArray(); lotMapFor = null; }
            YardStats.lots = lots.Count - l0;
            YardStats.ms = (float)clock.Elapsed.TotalMilliseconds;
            Debug.Log("[City] " + YardStats.Line());
        }

        // the raster of a parcel, in its main building's frame
        static bool[] yv = new bool[0];
        static int yW, yH; static float yA0, yB0; static Vector2 yC, yAx, yBx;
        /// <summary>(3b) the building whose walls the rows stand before: its middle in the frame and in the world.</summary>
        static Vector2 yOF, yOrgW;

        static bool YV(float a, float b)
        {
            int i = Mathf.FloorToInt((a - yA0) / YardCellM), j = Mathf.FloorToInt((b - yB0) / YardCellM);
            return (uint)i < (uint)yW && (uint)j < (uint)yH && yv[j * yW + i];
        }
        /// <summary>Valid at the frame point (t along the front, n out from it) of a front.</summary>
        static bool YVF(Vector2 tdir, Vector2 ndir, float t, float n)
        {
            var q = yOF + tdir * t + ndir * n;   // in the frame's own axes (A, B components), from the building's middle
            return YV(q.x, q.y);
        }

        static void YardLayout(CityMap map, int pi, List<CityMap.Lot> lots, int l0)
        {
            var pc = parcels[pi];
            int kind = pc.kind;
            // the main building
            int main = -1; float bestA = 0f;
            int tx0 = Mathf.FloorToInt((pc.box.x - 40f) / TileSize), tx1 = Mathf.FloorToInt((pc.box.z + 40f) / TileSize);
            int tz0 = Mathf.FloorToInt((pc.box.y - 40f) / TileSize), tz1 = Mathf.FloorToInt((pc.box.w + 40f) / TileSize);
            for (int tx = tx0; tx <= tx1; tx++)
                for (int tz = tz0; tz <= tz1; tz++)
                {
                    var l = map.FootprintsInTile(tx, tz);
                    if (l == null) continue;
                    foreach (int fi in l)
                    {
                        var f = map.footprints[fi];
                        if (f.style == 3 || f.gable || f.part || f.replaced || f.pts == null) continue;
                        var c = f.centre;
                        if (c.x < pc.box.x || c.x > pc.box.z || c.y < pc.box.y || c.y > pc.box.w || !G2InPoly(pc.ring, c)) continue;
                        float A = 4f * f.hu * f.hv;
                        if (A > bestA) { bestA = A; main = fi; }
                    }
                }
            yDbg = null;
            foreach (var dp in yDbgPts) if (dp.x >= pc.box.x && dp.x <= pc.box.z && dp.y >= pc.box.y && dp.y <= pc.box.w && G2InPoly(pc.ring, dp)) { yDbg = new System.Text.StringBuilder($"parcel {pi} kind {kind} at ({dp.x:0},{dp.y:0}): "); YardDebug.Add(yDbg); }
            if (main < 0) { yDbg?.Append("no main building"); return; }
            var mf = map.footprints[main];
            yDbg?.Append($"main {main} {2f * mf.hu:0}x{2f * mf.hv:0} m; ");
            yC = mf.centre; yAx = mf.u.normalized; yBx = new Vector2(-yAx.y, yAx.x);
            // the raster's extent: the parcel's ring in the frame (capped at 400 m either way)
            float a0 = float.MaxValue, a1 = float.MinValue, b0 = float.MaxValue, b1 = float.MinValue;
            foreach (var q in pc.ring) { var d = q - yC; float a = Vector2.Dot(d, yAx), b = Vector2.Dot(d, yBx); a0 = Mathf.Min(a0, a); a1 = Mathf.Max(a1, a); b0 = Mathf.Min(b0, b); b1 = Mathf.Max(b1, b); }
            // (no row lies farther than YardReachM past the building's walls)
            a0 = Mathf.Max(a0, -mf.hu - YardReachM); a1 = Mathf.Min(a1, mf.hu + YardReachM); b0 = Mathf.Max(b0, -mf.hv - YardReachM); b1 = Mathf.Min(b1, mf.hv + YardReachM);
            if (a1 <= a0 || b1 <= b0) return;
            yA0 = a0; yB0 = b0;
            yW = Mathf.Max(1, Mathf.CeilToInt((a1 - a0) / YardCellM)); yH = Mathf.Max(1, Mathf.CeilToInt((b1 - b0) / YardCellM));
            int N = yW * yH;
            if (yv.Length < N) yv = new bool[N];
            Vector2 P(int i, int j) => yC + yAx * (yA0 + (i + 0.5f) * YardCellM) + yBx * (yB0 + (j + 0.5f) * YardCellM);
            long tk0 = System.Diagnostics.Stopwatch.GetTimestamp();
            // the holes of the parcel set that overlap
            var holes = new List<Parcel>();
            {
                var seen = new HashSet<int>();
                for (int tx = Mathf.FloorToInt(pc.box.x / TileSize); tx <= Mathf.FloorToInt(pc.box.z / TileSize); tx++)
                    for (int tz = Mathf.FloorToInt(pc.box.y / TileSize); tz <= Mathf.FloorToInt(pc.box.w / TileSize); tz++)
                        if (parcelTiles.TryGetValue(((long)tx << 32) ^ (uint)tz, out var pl))
                            foreach (int pj in pl)
                                if (parcels[pj].hole && seen.Add(pj) && parcels[pj].box.z >= pc.box.x && parcels[pj].box.x <= pc.box.z && parcels[pj].box.w >= pc.box.y && parcels[pj].box.y <= pc.box.w) holes.Add(parcels[pj]);
            }
            // in the parcel (scanlines in the frame), not in a hole, out of the canopy (the yard's own test)
            System.Array.Clear(yv, 0, N);
            YardScan(pc.ring, true);
            foreach (var h in holes) YardScan(h.ring, false);
            YDbgCount("in parcel", N);
            long tk1 = System.Diagnostics.Stopwatch.GetTimestamp();
            if (G2YardRule[kind] == 2)
                for (int j = 0; j < yH; j++)
                    for (int i = 0; i < yW; i++)
                    {
                        int ix = j * yW + i;
                        if (!yv[ix]) continue;
                        var p = P(i, j);
                        if (CityCanopy.Fraction(p.x, p.y) >= G2CanopyThr) yv[ix] = false;
                    }
            YDbgCount("out of canopy", N);
            YardClearGreen(pc.box);   // (item 5) no row in a park, a lawn, a school's or a cemetery's ground
            YDbgCount("out of green", N);
            long tk2 = System.Diagnostics.Stopwatch.GetTimestamp();
            YardStats.tScan += tk1 - tk0; YardStats.tCanopy += tk2 - tk1;
            // a box of the frame round a world rect, as cell ranges
            void Cells(Vector2 wmin, Vector2 wmax, out int i0, out int i1, out int j0, out int j1)
            {
                float fa0 = float.MaxValue, fa1 = float.MinValue, fb0 = float.MaxValue, fb1 = float.MinValue;
                for (int k = 0; k < 4; k++)
                {
                    var w = new Vector2((k & 1) == 0 ? wmin.x : wmax.x, (k & 2) == 0 ? wmin.y : wmax.y) - yC;
                    float a = Vector2.Dot(w, yAx), b = Vector2.Dot(w, yBx);
                    fa0 = Mathf.Min(fa0, a); fa1 = Mathf.Max(fa1, a); fb0 = Mathf.Min(fb0, b); fb1 = Mathf.Max(fb1, b);
                }
                i0 = Mathf.Max(0, Mathf.FloorToInt((fa0 - yA0) / YardCellM)); i1 = Mathf.Min(yW - 1, Mathf.FloorToInt((fa1 - yA0) / YardCellM));
                j0 = Mathf.Max(0, Mathf.FloorToInt((fb0 - yB0) / YardCellM)); j1 = Mathf.Min(yH - 1, Mathf.FloorToInt((fb1 - yB0) / YardCellM));
            }
            // the buildings and their aprons (a house 1.5 m)
            for (int tx = tx0; tx <= tx1; tx++)
                for (int tz = tz0; tz <= tz1; tz++)
                {
                    var l = map.FootprintsInTile(tx, tz);
                    if (l == null) continue;
                    foreach (int fi in l)
                    {
                        var f = map.footprints[fi];
                        if (f.part || f.pts == null || f.pts.Length < 3) continue;
                        float w = G2ApronOf(map, fi);
                        float clr = w > 0f ? Mathf.Max(w, 3f) + 0.25f : 1.5f;
                        float x0 = float.MaxValue, z0 = float.MaxValue, x1 = float.MinValue, z1 = float.MinValue;
                        foreach (var q in f.pts) { x0 = Mathf.Min(x0, q.x); z0 = Mathf.Min(z0, q.y); x1 = Mathf.Max(x1, q.x); z1 = Mathf.Max(z1, q.y); }
                        if (x1 + clr < pc.box.x || x0 - clr > pc.box.z || z1 + clr < pc.box.y || z0 - clr > pc.box.w) continue;
                        Cells(new Vector2(x0 - clr, z0 - clr), new Vector2(x1 + clr, z1 + clr), out int i0, out int i1, out int j0, out int j1);
                        for (int j = j0; j <= j1; j++)
                            for (int i = i0; i <= i1; i++)
                            {
                                int ix = j * yW + i; if (!yv[ix]) continue;
                                var p = P(i, j);
                                if (G2InPoly(f.pts, p)) { yv[ix] = false; continue; }
                                for (int k = 0; k < f.pts.Length; k++)
                                    if (SegDist(p, f.pts[k], f.pts[(k + 1) % f.pts.Length]) < clr) { yv[ix] = false; break; }
                            }
                    }
                }
            YDbgCount("clear of buildings", N);
            // the streets (their pavement and walk, + 1.5 m, + the kind's setback); the nearest street to the building
            float nearRoad = float.MaxValue; Vector2 nearRoadPt = yC;
            yardSegs.Clear();
            map.EdgeSegsInRect(new Vector2(pc.box.x, pc.box.y) - Vector2.one * 80f, new Vector2(pc.box.z, pc.box.w) + Vector2.one * 80f, yardSegs);
            float S = YardSetbackM[kind];
            // (a nearest-seed distance transform over the raster and 40 m round it: seeds every metre along each
            // street piece, each cell keeps the seed that leaves it the least clearance - |cell - seed| - R)
            const int mg = 24; long tkR = System.Diagnostics.Stopwatch.GetTimestamp();
            int EW = yW + 2 * mg, EH = yH + 2 * mg, EN = EW * EH;
            if (ySeed.Length < EN) { ySeed = new int[EN]; yScore = new float[EN]; }
            for (int k = 0; k < EN; k++) { ySeed[k] = -1; yScore[k] = float.MaxValue; }
            ySeedPos.Clear(); ySeedR.Clear();
            float ea0 = yA0 - mg * YardCellM, eb0 = yB0 - mg * YardCellM;
            foreach (int packed in yardSegs)
            {
                var e = map.edges[packed >> 12]; int si = packed & 0xFFF;
                if (si + 1 >= e.pts.Length || e.tunnel) continue;
                Vector2 a = e.pts[si], b = e.pts[si + 1];
                if (e.cls < 5 && !e.link && !e.bridge)
                {
                    var d = b - a; float L2 = d.sqrMagnitude; float t = L2 > 1e-8f ? Mathf.Clamp01(Vector2.Dot(yC - a, d) / L2) : 0f;
                    var q = a + d * t; float dd = Vector2.Distance(yC, q);
                    if (dd < nearRoad) { nearRoad = dd; nearRoadPt = q; }
                }
                float R = e.HalfMax + WalkW + 1.5f + (e.bridge ? 0f : S);
                var fa = new Vector2(Vector2.Dot(a - yC, yAx), Vector2.Dot(a - yC, yBx)); var fb = new Vector2(Vector2.Dot(b - yC, yAx), Vector2.Dot(b - yC, yBx));
                int ns = Mathf.Max(1, Mathf.CeilToInt(Vector2.Distance(fa, fb) / 1f));
                for (int k = 0; k <= ns; k++)
                {
                    var q = Vector2.Lerp(fa, fb, k / (float)ns);
                    int ci = Mathf.FloorToInt((q.x - ea0) / YardCellM), cj = Mathf.FloorToInt((q.y - eb0) / YardCellM);
                    if ((uint)ci >= (uint)EW || (uint)cj >= (uint)EH) continue;
                    int si2 = ySeedPos.Count; ySeedPos.Add(q); ySeedR.Add(R);
                    var cc = new Vector2(ea0 + (ci + 0.5f) * YardCellM, eb0 + (cj + 0.5f) * YardCellM);
                    float sc = Vector2.Distance(cc, q) - R;
                    int ix = cj * EW + ci;
                    if (sc < yScore[ix]) { yScore[ix] = sc; ySeed[ix] = si2; }
                }
            }
            if (ySeedPos.Count > 0)
            {
                void Relax(int i, int j, int ni, int nj)
                {
                    if ((uint)ni >= (uint)EW || (uint)nj >= (uint)EH) return;
                    int s2 = ySeed[nj * EW + ni]; if (s2 < 0) return;
                    var cc = new Vector2(ea0 + (i + 0.5f) * YardCellM, eb0 + (j + 0.5f) * YardCellM);
                    float sc = Vector2.Distance(cc, ySeedPos[s2]) - ySeedR[s2];
                    int ix = j * EW + i;
                    if (sc < yScore[ix]) { yScore[ix] = sc; ySeed[ix] = s2; }
                }
                for (int j = 0; j < EH; j++)
                    for (int i = 0; i < EW; i++) { Relax(i, j, i - 1, j); Relax(i, j, i - 1, j - 1); Relax(i, j, i, j - 1); Relax(i, j, i + 1, j - 1); }
                for (int j = EH - 1; j >= 0; j--)
                    for (int i = EW - 1; i >= 0; i--) { Relax(i, j, i + 1, j); Relax(i, j, i + 1, j + 1); Relax(i, j, i, j + 1); Relax(i, j, i - 1, j + 1); }
                for (int j = 0; j < yH; j++)
                    for (int i = 0; i < yW; i++)
                        if (yScore[(j + mg) * EW + i + mg] < 0f) yv[j * yW + i] = false;
            }
            YardStats.tRoad += System.Diagnostics.Stopwatch.GetTimestamp() - tkR;
            YDbgCount("clear of streets", N);
            // the lots already there (the map's, the stations', this pass's earlier ones), 1.5 m clear
            for (int li = 0; li < lots.Count; li++)
            {
                var L = lots[li];
                if (L.ring == null || L.ring.Length < 3) continue;
                var bx = L.box;
                if (bx.z + 2f < pc.box.x || bx.x - 2f > pc.box.z || bx.w + 2f < pc.box.y || bx.y - 2f > pc.box.w) continue;
                Cells(new Vector2(bx.x - 1.5f, bx.y - 1.5f), new Vector2(bx.z + 1.5f, bx.w + 1.5f), out int i0, out int i1, out int j0, out int j1);
                for (int j = j0; j <= j1; j++)
                    for (int i = i0; i <= i1; i++)
                    {
                        int ix = j * yW + i; if (!yv[ix]) continue;
                        var p = P(i, j);
                        if (InRing(L.ring, p)) { yv[ix] = false; continue; }
                        for (int k = 0; k < L.ring.Length; k++)
                            if (SegDist(p, L.ring[k], L.ring[(k + 1) % L.ring.Length]) < 1.5f) { yv[ix] = false; break; }
                    }
            }
            YDbgCount("clear of lots", N);
            YardStats.tRest += System.Diagnostics.Stopwatch.GetTimestamp() - tk2;
            yMap = map;

            // THE FRONTS (round 3b, 12-04 PM): every non-house building of the parcel (the main one first, then the
            // others of 250 m2 or more by size, 12 at most) lays rows before its walls: the wall that faces the nearest
            // street first (a driver sees its rows from there), a shop's or office's two flank walls too, the back
            // (service) none, a works its street-side wall only, along that wall. Each side's first module starts where
            // its yard does (past a grass strip or a kerb band); a module that finds no room is tried again 2 m further
            // out; the cells of a laid lot leave the raster, so no two rows overlap.
            var blds = new List<int> { main };
            {
                var others = new List<(float a, int fi)>();
                for (int tx = tx0; tx <= tx1; tx++)
                    for (int tz = tz0; tz <= tz1; tz++)
                    {
                        var l = map.FootprintsInTile(tx, tz);
                        if (l == null) continue;
                        foreach (int fi in l)
                        {
                            if (fi == main) continue;
                            var f = map.footprints[fi];
                            if (f.style == 3 || f.gable || f.part || f.replaced || f.pts == null) continue;
                            float A = 4f * f.hu * f.hv; if (A < 250f) continue;
                            var c = f.centre;
                            if (c.x < pc.box.x || c.x > pc.box.z || c.y < pc.box.y || c.y > pc.box.w || !G2InPoly(pc.ring, c)) continue;
                            others.Add((A, fi));
                        }
                    }
                others.Sort((x, y) => y.a.CompareTo(x.a));
                for (int k = 0; k < others.Count && blds.Count < 12; k++) blds.Add(others[k].fi);
            }
            float dSingle = YardAisleM + StallD, dDouble = YardAisleM + 2f * StallD;
            int laidRuns = 0, sidesTried = 0;
            foreach (int bi in blds)
            {
                var bf = map.footprints[bi];
                var bu = bf.u.normalized; var bv = new Vector2(-bu.y, bu.x);
                var cbW = bf.centre - yC;
                yOF = new Vector2(Vector2.Dot(cbW, yAx), Vector2.Dot(cbW, yBx)); yOrgW = bf.centre;
                var buF = new Vector2(Vector2.Dot(bu, yAx), Vector2.Dot(bu, yBx)); var bvF = new Vector2(Vector2.Dot(bv, yAx), Vector2.Dot(bv, yBx));
                var axesB = new[] { buF, -buF, bvF, -bvF };
                float apron = Mathf.Max(G2ApronOf(map, bi), 3f) + 0.25f;
                var toRoad = nearRoadPt - bf.centre; var toRoadF = new Vector2(Vector2.Dot(toRoad, yAx), Vector2.Dot(toRoad, yBx));
                if (toRoadF.sqrMagnitude < 1e-6f) toRoadF = buF;
                toRoadF.Normalize();
                var order = new List<int> { 0, 1, 2, 3 };
                order.Sort((x, y) => Vector2.Dot(axesB[y], toRoadF).CompareTo(Vector2.Dot(axesB[x], toRoadF)));
                int bSides = 0;
                foreach (int k in order)
                {
                    var nf = axesB[k]; var tf = new Vector2(-nf.y, nf.x);
                    float facing = Vector2.Dot(nf, toRoadF);
                    bool front = bSides == 0;   // the most street-facing wall that has a yard before it
                    if (!front && (kind == 3 || facing < -0.5f)) continue;   // a works: that side only; nobody: the back
                    float hn = k < 2 ? bf.hu : bf.hv, ht = k < 2 ? bf.hv : bf.hu;
                    int cnt = 0;
                    for (float t = -ht; t <= ht; t += YardCellM)
                        for (float n = hn + apron; n <= hn + apron + 60f; n += YardCellM)
                            if (YVF(tf, nf, t, n)) cnt++;
                    yDbg?.Append($"building {bi} side {k} (facing {facing:0.00}): {cnt} cells before it; ");
                    if (cnt < 20) continue;
                    bSides++; sidesTried++;
                    var nW = (yAx * nf.x + yBx * nf.y).normalized; var tW = (yAx * tf.x + yBx * tf.y).normalized;
                    float tLo = -ht, tHi = ht;
                    if (front && kind != 3 && bi == main)
                    {
                        // the main front: the whole raster's extent along the wall
                        float m0 = float.MaxValue, m1 = float.MinValue;
                        for (int c = 0; c < 4; c++)
                        {
                            float a = ((c & 1) == 0 ? yA0 : yA0 + yW * YardCellM) - yOF.x, b = ((c & 2) == 0 ? yB0 : yB0 + yH * YardCellM) - yOF.y;
                            float t = a * tf.x + b * tf.y;
                            m0 = Mathf.Min(m0, t); m1 = Mathf.Max(m1, t);
                        }
                        tLo = m0; tHi = m1;
                    }
                    float s = hn + apron;
                    int maxModules = kind == 3 ? 1 : 12, misses = 0, m = 0;
                    while (m < maxModules && misses < 10)
                    {
                        bool any = false;
                        foreach (float D in kind == 3 ? new[] { dSingle } : (m == 0 ? new[] { dDouble, dSingle, StallD } : new[] { dDouble, dSingle }))
                        {
                            int got = YardModule(map, lots, kind, tf, nf, tW, nW, s, D, tLo, tHi);
                            if (got > 0) yDbg?.Append($"building {bi} side {k} module {m} depth {s:0}..{s + D:0}: {got} lots; ");
                            if (got > 0) { laidRuns += got; any = true; s += D; break; }
                        }
                        if (any) { m++; misses = 0; continue; }
                        misses++; s += 2f;
                        if (m > 0 && misses > 2) break;   // past the yard's far edge
                    }
                    // (3b) THE STREET ROW: on a shop's or office's front, what is left between the last module and the
                    // street gets one row against the yard's far edge (the street side), its aisle behind it - so the
                    // rows a driver passes stand at the kerb, as the aerials show, not only 40 m back at the wall
                    if (front && kind != 3)
                    {
                        float s0 = hn + apron;
                        for (float nEnd = s0 + 60f; nEnd >= s0 + StallD + YardCourtAisleM + 1f; nEnd -= 2f)
                        {
                            int got = YardModule(map, lots, kind, tf, -nf, tW, -nW, -nEnd, StallD, tLo, tHi);
                            if (got > 0) { laidRuns += got; YardStats.streetRows += got; yDbg?.Append($"building {bi} side {k} street row at {nEnd:0}: {got} lots; "); break; }
                        }
                    }
                }
            }
            yOF = Vector2.zero; yOrgW = yC;
            if (laidRuns == 0)
            {
                // NO ROOM FOR A ROW: the yard still gets a way in - a 6 m square of its paving nearest its street (no
                // stalls, no kerb) that the lot entrances give a driveway to, as they do a mapped lot
                var rF = new Vector2(Vector2.Dot(nearRoadPt - yC, yAx), Vector2.Dot(nearRoadPt - yC, yBx));
                float best = float.MaxValue; int bi2 = -1, bj2 = -1;
                for (int j = 1; j < yH - 1; j++)
                    for (int i = 1; i < yW - 1; i++)
                    {
                        bool ok = true;
                        for (int dj = -1; dj <= 1 && ok; dj++) for (int di = -1; di <= 1 && ok; di++) ok = yv[(j + dj) * yW + i + di];
                        if (!ok) continue;
                        float a = yA0 + (i + 0.5f) * YardCellM, b = yB0 + (j + 0.5f) * YardCellM;
                        float d2 = (new Vector2(a, b) - rF).sqrMagnitude;
                        if (d2 < best) { best = d2; bi2 = i; bj2 = j; }
                    }
                if (bi2 >= 0)
                {
                    float a = yA0 + (bi2 + 0.5f) * YardCellM, b = yB0 + (bj2 + 0.5f) * YardCellM;
                    var rec = new YRec { c = yC, tW = yAx, nW = yBx, s = b - 3f, D = -6f, ta = a - 3f, tb = a + 3f, kind = kind, parcel = yParcel };
                    var lot = YardLotFrom(map, rec);
                    if (lot != null) { lots.Add(lot); yRecs.Add(rec); YardStats.stubs++; yDbg?.Append("a driveway square; "); }
                }
            }
            if (sidesTried == 0) YardStats.noFront++;
            else if (laidRuns == 0) YardStats.tooSmall++;
        }

        static readonly List<Vector2> yRuns = new List<Vector2>(8);
        /// <summary>(the audit) why a parcel at a PSX_YARD_DEBUG point ("x,z/x,z") got its rows or none.</summary>
        public static readonly List<System.Text.StringBuilder> YardDebug = new List<System.Text.StringBuilder>();
        static System.Text.StringBuilder yDbg;
        static readonly List<Vector2> yDbgPts = new List<Vector2>();
        static void YDbgCount(string what, int N)
        {
            if (yDbg == null) return;
            int c = 0; for (int k = 0; k < N; k++) if (yv[k]) c++;
            yDbg.Append($"{what} {c * YardCellM * YardCellM:0} m2; ");
        }
        static readonly List<float> yX = new List<float>(16);
        static CityMap yMap;
        static int[] ySeed = new int[0]; static float[] yScore = new float[0];
        static readonly List<Vector2> ySeedPos = new List<Vector2>(1024); static readonly List<float> ySeedR = new List<float>(1024);
        /// <summary>How far past the main building's walls a yard's rows may reach, m.</summary>
        public static float YardReachM = 200f;
        /// <summary>(3b) a row at the wall needs this much yard beyond it for its aisle (a court between two
        /// buildings: one-way, as the aerials show the strip malls' courts), m.</summary>
        public static float YardCourtAisleM = 4.0f;
        /// <summary>(3b) the steepest ground a row is laid on (rise over run along either side).</summary>
        public static float YardMaxGrade = 1f / 12f;

        /// <summary>
        /// (3b, after the lot entrances: CityMap.Parse) every entrance into a yard's rows keeps its way and its
        /// sight line clear: an island of any yard lot inside the way widened 1.5 m either side, from the mouth to
        /// 6 m past the lot's edge, is taken out (grass no more, plain paving), and the stall lines across the way
        /// are taken out as the lot entrances do (LotEntClearStalls). Deterministic, so the kept results stay valid.
        /// </summary>
        public static void YardClearWays(CityMap map)
        {
            YardStats.waysCleared = YardStats.islandsCleared = 0; YardWays.Clear();
            if (!YardsOn || YardLotsFrom < 0 || map.lotEntrances == null) return;
            EnsureLots(map);
            // first every yard entrance's frame (the lots' caches as they are), then the changes
            var ways = new List<(int li, Vector2 mouth, Vector2 n, Vector2 t, float gap, float half)>();
            for (int k = 0; k < map.lotEntrances.Length; k++)
            {
                int li0 = LotOfEntrance(map, k, out float gap0);
                if (li0 < 0 || li0 >= map.lots.Length || !map.lots[li0].yard) continue;
                LotEntranceFrame(map, k, out var m0, out var n0, out var t0);
                ways.Add((li0, m0, n0, t0, gap0, map.lotEntrances[k].half));
            }
            foreach (var w in ways)
            {
                int li = w.li; float gap = w.gap; Vector2 mouth = w.mouth, n = w.n, t = w.t;
                float half = w.half, reach = gap + 6f, wide = half + 1.5f;
                bool any = false;
                var b0 = mouth - Vector2.one * (reach + wide); var b1 = mouth + Vector2.one * (reach + wide);
                for (int tx = Mathf.FloorToInt(b0.x / TileSize); tx <= Mathf.FloorToInt(b1.x / TileSize); tx++)
                    for (int tz = Mathf.FloorToInt(b0.y / TileSize); tz <= Mathf.FloorToInt(b1.y / TileSize); tz++)
                    {
                        var ll = LotsInTile(map, tx, tz);
                        if (ll == null) continue;
                        foreach (int lj in ll)
                        {
                            var L = map.lots[lj];
                            if (!L.yard || L.holes.Length == 0) continue;
                            var keepH = new List<Vector2[]>(L.holes.Length); var keepK = new List<byte>(L.holes.Length);
                            for (int h = 0; h < L.holes.Length; h++)
                            {
                                bool inWay = false;
                                foreach (var q in L.holes[h])
                                {
                                    float d = Vector2.Dot(q - mouth, n), o = Vector2.Dot(q - mouth, t);
                                    if (d >= -1f && d <= reach && Mathf.Abs(o) <= wide) { inWay = true; break; }
                                }
                                if (inWay) { YardStats.islandsCleared++; continue; }
                                keepH.Add(L.holes[h]); keepK.Add(L.holeKind[h]);
                            }
                            if (keepH.Count != L.holes.Length) { L.holes = keepH.ToArray(); L.holeKind = keepK.ToArray(); any = true; }
                        }
                    }
                LotEntClearStalls(map.lots[li], mouth, n, t, half, gap);
                if (any) YardStats.waysCleared++;
                // (yards fix 12-04 PM) the corridor lots of this way are a yard's driveway: no sign yields to them
                // (the driveway yields to the sign instead: the vetoes, YardBake)
                if (LotEntLotsFrom >= 0)
                {
                    var mid = mouth + n * Mathf.Min(gap * 0.5f, 6f);
                    var ll = LotsInTile(map, Mathf.FloorToInt(mid.x / TileSize), Mathf.FloorToInt(mid.y / TileSize));
                    if (ll != null)
                        foreach (int lj in ll)
                        {
                            if (lj < LotEntLotsFrom || !map.lots[lj].aisleOnly || map.lots[lj].yardDrive) continue;
                            var b = map.lots[lj].box;
                            if (mid.x < b.x - 0.5f || mid.x > b.z + 0.5f || mid.y < b.y - 0.5f || mid.y > b.w + 0.5f) continue;
                            if (!InRing(map.lots[lj].ring, mid)) continue;
                            map.lots[lj].yardDrive = true;
                        }
                }
                YardWays.Add((mouth, n, t, half, gap));
            }
            lotMapFor = null;   // the lots' caches again (the holes' boxes)
        }

        /// <summary>Set (<paramref name="on"/>) or clear the raster's cells whose middles lie inside
        /// <paramref name="ring"/> (even-odd, one scanline per row of cells in the frame).</summary>
        static void YardScan(Vector2[] ring, bool on)
        {
            int n = ring.Length;
            var fa = new float[n]; var fb = new float[n];
            for (int k = 0; k < n; k++) { var d = ring[k] - yC; fa[k] = Vector2.Dot(d, yAx); fb[k] = Vector2.Dot(d, yBx); }
            for (int j = 0; j < yH; j++)
            {
                float b = yB0 + (j + 0.5f) * YardCellM;
                yX.Clear();
                for (int k = 0, m = n - 1; k < n; m = k++)
                    if ((fb[k] > b) != (fb[m] > b)) yX.Add(fa[k] + (b - fb[k]) * (fa[m] - fa[k]) / (fb[m] - fb[k]));
                if (yX.Count < 2) continue;
                yX.Sort();
                for (int q = 0; q + 1 < yX.Count; q += 2)
                {
                    int i0 = Mathf.Max(0, Mathf.CeilToInt((yX[q] - yA0) / YardCellM - 0.5f)), i1 = Mathf.Min(yW - 1, Mathf.FloorToInt((yX[q + 1] - yA0) / YardCellM - 0.5f));
                    for (int i = i0; i <= i1; i++) yv[j * yW + i] = on;
                }
            }
        }

        /// <summary>One module (an aisle and one or two rows) at depth <paramref name="s"/>..s+D from the
        /// front: a lot per run of t where the module lies wholly in the yard. The lots it added.</summary>
        static int YardModule(CityMap map, List<CityMap.Lot> lots, int kind, Vector2 tf, Vector2 nf, Vector2 tW, Vector2 nW, float s, float D, float tLo, float tHi)
        {
            yRuns.Clear();
            float runStart = float.NaN, last = float.NaN;
            for (float t = tLo; t <= tHi + 1e-3f; t += 1f)
            {
                bool ok = true;
                // (3b) 0.75 m inside the module's two long sides: a neighbouring module's cells leave the raster
                for (float n = s + 0.75f; n <= s + D - 0.75f + (D < YardAisleM ? YardCourtAisleM : 0f) + 1e-3f && ok; n += 1f)   // (a row at the wall: its aisle beyond it must be yard too)
                    ok = YVF(tf, nf, t, n) && YVF(tf, nf, t, Mathf.Min(n + 0.5f, s + D - 0.75f));
                if (ok) { if (float.IsNaN(runStart)) runStart = t; last = t; }
                else if (!float.IsNaN(runStart)) { yRuns.Add(new Vector2(runStart, last)); runStart = float.NaN; }
            }
            if (!float.IsNaN(runStart)) yRuns.Add(new Vector2(runStart, last));
            int added = 0;
            foreach (var r in yRuns)
            {
                var rec = new YRec { c = yOrgW, tW = tW, nW = nW, s = s, D = D, ta = r.x + 0.5f, tb = r.y - 0.5f, kind = kind, parcel = yParcel };
                var lot = YardLotFrom(map, rec);
                if (lot == null) continue;
                lots.Add(lot); yRecs.Add(rec);
                YardScan(lot.ring, false);   // (3b) its cells leave the raster: another side's rows stop at it
                added++;
            }
            return added;
        }

        /// <summary>One run's record: the frame, the module's depth, the run's ends (the kept result's unit).</summary>
        struct YRec { public Vector2 c, tW, nW; public float s, D, ta, tb; public int kind, parcel; }
        static readonly List<YRec> yRecs = new List<YRec>(8192);
        static int yParcel;

        /// <summary>The lot of one run (null: too short, no corner on the old paving, water under it):
        /// the ring, the stall runs of its one or two rows, its islands. Counts into YardStats.</summary>
        static CityMap.Lot YardLotFrom(CityMap map, in YRec rec)
        {
            Vector2 c = rec.c, tW = rec.tW, nW = rec.nW; float s = rec.s, D = rec.D, ta = rec.ta, tb = rec.tb;
            if (D < 0f)
            {
                // (3b) a driveway square: plain yard paving the lot entrances lead into (no stalls, islands or kerb)
                Vector2 Sq(float t, float n) => c + tW * t + nW * n;
                var sq = new[] { Sq(ta, s), Sq(tb, s), Sq(tb, s - D), Sq(ta, s - D) };
                if (Cross2(sq[1] - sq[0], sq[2] - sq[1]) < 0f) System.Array.Reverse(sq);
                for (int k = 0; k < 4 && IsFresh(sq[0]); k++) { var f0 = sq[0]; sq[0] = sq[1]; sq[1] = sq[2]; sq[2] = sq[3]; sq[3] = f0; }
                if (IsFresh(sq[0])) return null;
                foreach (var q in sq) if (GreenAt(q) || map.InLake(q)) return null;
                return new CityMap.Lot { ring = sq, box = CityStations.BoxOf(sq), u = tW, runFoot = System.Array.Empty<Vector2>(), runN = System.Array.Empty<byte>(), runU = System.Array.Empty<Vector2>(), yard = true, yardParcel = rec.parcel };
            }
            int rows = D > YardAisleM + StallD + 0.5f ? 2 : 1;
            {
                float len = tb - ta;
                float body = len - 2f * YardIslandW;
                int nAll = Mathf.FloorToInt(body / StallW);
                if (nAll < YardMinStalls) return null;
                int nSeg = Mathf.Max(1, Mathf.CeilToInt(nAll / (float)YardMidIslandEvery));
                nAll = Mathf.FloorToInt((body - (nSeg - 1) * YardIslandW) / StallW);
                if (nAll < YardMinStalls) { nSeg = 1; nAll = Mathf.FloorToInt(body / StallW); }
                float slack = body - (nSeg - 1) * YardIslandW - nAll * StallW;
                float endW = YardIslandW + 0.5f * slack;
                Vector2 Wp(float t, float n) => c + tW * t + nW * n;
                // the ring, anticlockwise, its first corner not fresh paving (the yard's asphalt is the old)
                var ring = new[] { Wp(ta, s), Wp(tb, s), Wp(tb, s + D), Wp(ta, s + D) };
                if (Cross2(ring[1] - ring[0], ring[2] - ring[1]) < 0f) System.Array.Reverse(ring);
                for (int k = 0; k < 4 && IsFresh(ring[0]); k++) { var f0 = ring[0]; ring[0] = ring[1]; ring[1] = ring[2]; ring[2] = ring[3]; ring[3] = f0; }
                if (IsFresh(ring[0])) return null;   // (no corner of the old paving: leave it plain)
                // no water under it
                bool wet = false;
                for (int k = 0; k < 9 && !wet; k++) { var q = Wp(Mathf.Lerp(ta, tb, (k % 3) * 0.5f), s + D * (k / 3) * 0.5f); wet = map.InLake(q) || map.NearRavine(q, 3f); }
                if (wet) return null;
                // (item 5) no row with a corner or a sample on a green outline (parks, lawns, schools' and cemeteries' grounds)
                bool green = false;
                foreach (var q in ring) green |= GreenAt(q);
                for (int k = 0; k < 15 && !green; k++) green = GreenAt(Wp(Mathf.Lerp(ta, tb, (k % 5) * 0.25f), s + D * (k / 5) * 0.5f));
                if (green) return null;
                // (3b) no row on ground steeper than 1 in 12 (a car park is graded; the yard stays plain there)
                {
                    Vector2 qa = Wp(ta, s), qb = Wp(tb, s), qc = Wp(ta, s + D), qm = Wp(0.5f * (ta + tb), s + 0.5f * D);
                    float h0 = LatticeAt(map, qa.x, qa.y), h1 = LatticeAt(map, qb.x, qb.y), h2 = LatticeAt(map, qc.x, qc.y), hm = LatticeAt(map, qm.x, qm.y);
                    if (Mathf.Abs(h1 - h0) > YardMaxGrade * (tb - ta) || Mathf.Abs(h2 - h0) > YardMaxGrade * D || Mathf.Abs(hm - 0.5f * (h1 + h2)) > YardMaxGrade * 0.5f * D) return null;
                }
                // the stall direction: u with v = u's left pointing out from the front
                var u = Cross2(tW, nW) > 0f ? tW : -tW;
                bool flip = u != tW;
                var foots = new List<Vector2>(); var ns = new List<byte>(); var us = new List<Vector2>();
                var holes = new List<Vector2[]>(); var hk = new List<byte>();
                float vRow0 = D < YardAisleM ? s : s + YardAisleM;   // (3b) a row at the wall: the aisle is the yard beyond it
                // islands and runs along t, from ta
                float tcur = ta;
                void Island(float t0, float t1)
                {
                    var h = new[] { Wp(t0, vRow0), Wp(t1, vRow0), Wp(t1, s + D), Wp(t0, s + D) };
                    if (Cross2(h[1] - h[0], h[2] - h[1]) < 0f) System.Array.Reverse(h);
                    holes.Add(h); hk.Add(1); YardStats.islands++;
                }
                Island(tcur, tcur + endW); tcur += endW;
                for (int g = 0; g < nSeg; g++)
                {
                    int n = nAll / nSeg + (g < nAll % nSeg ? 1 : 0);
                    float t0 = tcur, t1 = tcur + n * StallW;
                    for (int row = 0; row < rows; row++)
                    {
                        float v = vRow0 + row * StallD;
                        // the run's foot: its first separator, with u along +t, or from t1 with u along -t
                        foots.Add(flip ? Wp(t1, v) : Wp(t0, v)); ns.Add((byte)n); us.Add(u);
                        YardStats.stalls += n; YardStats.runs++;
                    }
                    tcur = t1;
                    if (g < nSeg - 1) { Island(tcur, tcur + YardIslandW); tcur += YardIslandW; }
                }
                Island(tcur, tb);
                return new CityMap.Lot
                {
                    ring = ring, box = CityStations.BoxOf(ring), u = u,
                    runFoot = foots.ToArray(), runN = ns.ToArray(), runU = us.ToArray(),
                    holes = holes.ToArray(), holeKind = hk.ToArray(), yard = true, yardParcel = rec.parcel,
                };
            }
        }

        // ---- THE PASS'S RESULT, KEPT (Resources/charlotte_yards.bytes; the editor's CityAudit.YardBake) ----
        public const string YardResName = "charlotte_yards";
        const uint YardMagic = 0x44524159u;   // "YARD"
        /// <summary>Bump when the rule changes: a kept result of another version is not read.</summary>
        const int YardVersion = 8;   // 2: every building's walls, driveway squares
        public static string YardSource = "";
        static uint yardKey;

        static uint YardKeyOf(CityMap map, int lotsBefore)
        {
            unchecked
            {
                uint h = 2166136261u;
                void Mix(int v) { h = (h ^ (uint)v) * 16777619u; }
                void MixF(float f) { Mix(Mathf.RoundToInt(f * 100f)); }
                Mix((int)map.graphHash); Mix(YardVersion); Mix(lotsBefore); Mix(map.footprints.Length); Mix(map.edges.Length); Mix(parcels.Length);
                foreach (var v in YardSetbackM) MixF(v);
                foreach (var v in G2YardRule) Mix(v);
                MixF(G2CanopyThr); MixF(YardReachM); MixF(G2UptownM); Mix(G2YardNeedsBuilding ? 1 : 0);
                MixF(G2ApronShop); MixF(G2ApronWork); MixF(G2ApronOther);
                if (GreenOn) { EnsureGreens(); Mix(0x47524e ^ GreenRingCount); }
                return h;
            }
        }

        /// <summary>The last pass's result as bytes (the editor writes them to Resources/charlotte_yards.bytes).</summary>
        public static byte[] YardBytes()
        {
            using (var ms = new System.IO.MemoryStream())
            using (var w = new System.IO.BinaryWriter(ms))
            {
                w.Write(YardMagic); w.Write(YardVersion); w.Write(yardKey); w.Write(yRecs.Count);
                foreach (var r in yRecs)
                {
                    w.Write(r.c.x); w.Write(r.c.y); w.Write(r.tW.x); w.Write(r.tW.y); w.Write(r.nW.x); w.Write(r.nW.y);
                    w.Write(r.s); w.Write(r.D); w.Write(r.ta); w.Write(r.tb); w.Write((byte)r.kind); w.Write(r.parcel);
                }
                // (yards fix) the sign feet a yard's driveway must keep 1.5 m clear of (YardBake), after the records
                w.Write(YardVetoes.Count);
                foreach (var v in YardVetoes) { w.Write(v.x); w.Write(v.y); }
                w.Flush();
                return ms.ToArray();
            }
        }

        /// <summary>(yards fix 12-04 PM) Sign feet (business pole signs and billboards as placed with the yards off)
        /// that a yard's driveway keeps 1.5 m clear of: kept at the end of charlotte_yards.bytes (YardBake), read
        /// whatever the records' key. A yard's driveway that would cover one is moved along the frontage, or not built.</summary>
        public static readonly List<Vector2> YardVetoes = new List<Vector2>();
        /// <summary>Every yard entrance's way after the pass (YardClearWays): mouth, n, t, half, gap.</summary>
        public static readonly List<(Vector2 mouth, Vector2 n, Vector2 t, float half, float gap)> YardWays = new List<(Vector2, Vector2, Vector2, float, float)>();
        public const float YardSignClearM = 1.5f;
        /// <summary>(yards fix, final) a yard driveway's concrete strip starts this far past the pavement's edge (inside the kerb cut's apron).</summary>
        public const float YardDriveFromM = 2.0f;

        static void YardReadVetoes()
        {
            YardVetoes.Clear();
            if (System.Environment.GetEnvironmentVariable("PSX_YARD_NOVETO") == "1") return;
            var ta = Resources.Load<TextAsset>(YardResName);
            if (ta == null) return;
            try
            {
                using (var r = new System.IO.BinaryReader(new System.IO.MemoryStream(ta.bytes)))
                {
                    if (r.ReadUInt32() != YardMagic || r.ReadInt32() != YardVersion) return;
                    r.ReadUInt32(); int n = r.ReadInt32();
                    r.BaseStream.Position += (long)n * 45;
                    if (r.BaseStream.Position + 4 > r.BaseStream.Length) return;
                    int nv = r.ReadInt32();
                    for (int i = 0; i < nv; i++) YardVetoes.Add(new Vector2(r.ReadSingle(), r.ReadSingle()));
                }
            }
            catch (System.Exception) { }
            finally { Resources.UnloadAsset(ta); }
        }

        /// <summary>Would a driveway way (mouth, n, t, half, gap) come within YardSignClearM of a vetoed sign foot?</summary>
        public static bool YardWayHitsSign(Vector2 mouth, Vector2 n, Vector2 t, float half, float gap)
        {
            foreach (var v in YardVetoes)
            {
                var d = v - mouth;
                if (d.sqrMagnitude > (gap + half + 20f) * (gap + half + 20f)) continue;
                float a = Vector2.Dot(d, n), b = Vector2.Dot(d, t);
                if (a >= -3.5f - YardSignClearM && a <= gap + 1f + YardSignClearM && Mathf.Abs(b) <= half + LotEntThroatDropM + YardSignClearM) return true;
            }
            return false;
        }

        /// <summary>(yards fix) Would a yard driveway's corridor (the way from 3 m inside the pavement to 0.5 m
        /// inside its lot, the throat's width) lie on another lot's pavement (a mapped lot, a station's)? Then that
        /// place is passed over: a yard's driveway never paves over another lot.</summary>
        static bool YardCorridorOverLot(CityMap map, in LotPathInfo info, float half, int li)
        {
            for (float d = -3f; d <= info.gap + 0.5f; d += 1f)
                for (float o = -half + 0.25f; o <= half - 0.25f + 1e-3f; o += 1f)
                {
                    var q = info.mouth + info.n * d + info.t * o;
                    int at = LotPavementAt(map, q);
                    if (at >= 0 && at != li && !map.lots[at].yard && !map.lots[at].aisleOnly) return true;
                }
            return false;
        }

        /// <summary>The kept records (null: none, or made for other data or another rule).</summary>
        static List<YRec> YardRead(uint key)
        {
            if (System.Environment.GetEnvironmentVariable("PSX_YARDS_LIVE") == "1") return null;
            var ta = Resources.Load<TextAsset>(YardResName);
            if (ta == null) return null;
            try
            {
                using (var r = new System.IO.BinaryReader(new System.IO.MemoryStream(ta.bytes)))
                {
                    if (r.ReadUInt32() != YardMagic || r.ReadInt32() != YardVersion || r.ReadUInt32() != key) return null;
                    int n = r.ReadInt32();
                    var list = new List<YRec>(n);
                    for (int i = 0; i < n; i++)
                        list.Add(new YRec
                        {
                            c = new Vector2(r.ReadSingle(), r.ReadSingle()), tW = new Vector2(r.ReadSingle(), r.ReadSingle()), nW = new Vector2(r.ReadSingle(), r.ReadSingle()),
                            s = r.ReadSingle(), D = r.ReadSingle(), ta = r.ReadSingle(), tb = r.ReadSingle(), kind = r.ReadByte(), parcel = r.ReadInt32(),
                        });
                    return list;
                }
            }
            catch (System.Exception) { return null; }
            finally { Resources.UnloadAsset(ta); }
        }

        /// <summary>(yards fix) The trees: is a plan point on a yard's row lot or a yard's driveway corridor? No tree
        /// is planted there (the yard lots no longer mark the roadside mask, so the mask does not say it).</summary>
        public static bool InYardLotOrDrive(CityMap map, Vector2 q)
        {
            if (!YardsOn || YardLotsFrom < 0 || map.lots == null) return false;
            foreach (var w in YardWays)
            {
                // (final) a yard's driveway strip (Ground2) and 1 m round it
                var d = q - w.mouth; if (d.sqrMagnitude > (w.gap + 12f) * (w.gap + 12f)) continue;
                float a = Vector2.Dot(d, w.n), b = Vector2.Dot(d, w.t);
                if (a >= YardDriveFromM - 1f && a <= w.gap + 1.5f && Mathf.Abs(b) <= w.half + 1f) return true;
            }
            EnsureLots(map);
            var ll = LotsInTile(map, Mathf.FloorToInt(q.x / TileSize), Mathf.FloorToInt(q.y / TileSize));
            if (ll == null) return false;
            foreach (int li in ll)
            {
                var L = map.lots[li];
                if (!L.yard && !L.yardDrive) continue;
                var b = L.box;
                if (q.x < b.x - 1f || q.x > b.z + 1f || q.y < b.y - 1f || q.y > b.w + 1f) continue;
                if (InRing(L.ring, q)) return true;
                for (int k = 0; k < L.ring.Length; k++) if (SegDist(q, L.ring[k], L.ring[(k + 1) % L.ring.Length]) < 1f) return true;
            }
            return false;
        }

        /// <summary>For the ground audit's pictures: is the plan point on a lot's pavement inside a stall row?</summary>
        public static bool LotStallBandForTools(CityMap map, Vector2 q)
        {
            if (!LotsOn || map.lots == null) return false;
            EnsureLots(map);
            var ll = LotsInTile(map, Mathf.FloorToInt(q.x / TileSize), Mathf.FloorToInt(q.y / TileSize));
            if (ll == null) return false;
            foreach (int li in ll)
            {
                var L = map.lots[li]; var b = L.box;
                if (q.x < b.x || q.x > b.z || q.y < b.y || q.y > b.w || L.runFoot == null) continue;
                if (LotClass(map, li, q, false) == 1 && InStallBand(L, q)) return true;
            }
            return false;
        }

        /// <summary>For the ground audit: is the plan point on a lot's island (a raised kerbed top)?</summary>
        public static bool LotIslandForTools(CityMap map, Vector2 q)
        {
            if (!LotsOn || map.lots == null) return false;
            EnsureLots(map);
            var ll = LotsInTile(map, Mathf.FloorToInt(q.x / TileSize), Mathf.FloorToInt(q.y / TileSize));
            if (ll == null) return false;
            foreach (int li in ll)
            {
                var b = map.lots[li].box;
                if (q.x < b.x || q.x > b.z || q.y < b.y || q.y > b.w) continue;
                if (LotClass(map, li, q, false) == 2) return true;
            }
            return false;
        }

        /// <summary>(3b) the other yard lots of the same yard (they join through its paving), or null.</summary>
        static List<int> YardGroupOf(CityMap map, int li)
        {
            var L = map.lots[li];
            if (!L.yard || L.yardParcel < 0) return null;
            if (yardGroupsFor != map || yardGroups == null)
            {
                yardGroupsFor = map; yardGroups = new Dictionary<int, List<int>>();
                for (int k = 0; k < map.lots.Length; k++)
                {
                    var Lk = map.lots[k];
                    if (!Lk.yard || Lk.yardParcel < 0) continue;
                    if (!yardGroups.TryGetValue(Lk.yardParcel, out var g)) yardGroups[Lk.yardParcel] = g = new List<int>(4);
                    g.Add(k);
                }
            }
            return yardGroups.TryGetValue(L.yardParcel, out var r) ? r : null;
        }
        static Dictionary<int, List<int>> yardGroups; static CityMap yardGroupsFor;

        // ---- the census (the ground audit) --------------------------------------
        public struct YardCensusResult { public int yards, fronting, withDrive, frontingNoDrive, laid, yardLotsInGreen, corridorsInGreen; public List<string> noDriveAt; }

        /// <summary>Every yard parcel (as InstallYardLots counts them): does it front a street (its yard
        /// within 12 m of a street's walk), has a driveway (an entrance's way runs into the parcel within
        /// 30 m), has it rows (a yard lot in it)?</summary>
        public static YardCensusResult YardCensus(CityMap map)
        {
            var r = new YardCensusResult { noDriveAt = new List<string>() };
            EnsureParcels();
            if (parcels == null) return r;
            var segs = new HashSet<int>();
            var ents = map.lotEntrances ?? System.Array.Empty<CityMap.LotEntrance>();
            var mouths = new List<(Vector2 m, Vector2 n)>(ents.Length);
            foreach (var en in ents) { LotEntFrame(map.edges[en.edge], en.s, en.side, out var mo, out var nn, out _); mouths.Add((mo, nn)); }
            // (item 5) any yard lot or entrance corridor with a corner or its middle on a green outline
            if (map.lots != null)
                for (int li = 0; li < map.lots.Length; li++)
                {
                    var L = map.lots[li];
                    bool corridor = LotEntLotsFrom >= 0 && li >= LotEntLotsFrom && L.aisleOnly;
                    if (!L.yard && !corridor) continue;
                    bool g = GreenAt(0.5f * (L.ring[0] + L.ring[2]));
                    foreach (var q in L.ring) g |= GreenAt(q);
                    if (g) { if (L.yard) r.yardLotsInGreen++; else r.corridorsInGreen++; }
                }
            for (int pi = 0; pi < parcels.Length; pi++)
            {
                var pc = parcels[pi];
                if (pc.hole || pc.kind < 1 || pc.kind > 3 || G2YardRule[pc.kind] == 0) continue;
                var mid = new Vector2(0.5f * (pc.box.x + pc.box.z), 0.5f * (pc.box.y + pc.box.w));
                if (Vector2.Distance(mid, map.uptown) < G2UptownM) continue;
                if (G2YardNeedsBuilding && !ParcelHasBuilding(map, pi)) continue;
                r.yards++;
                // fronting: a ring point (every 4 m) within walk + 12 m of a street that is not a freeway
                bool front = false;
                segs.Clear();
                map.EdgeSegsInRect(new Vector2(pc.box.x, pc.box.y) - Vector2.one * 40f, new Vector2(pc.box.z, pc.box.w) + Vector2.one * 40f, segs);
                for (int k = 0; k < pc.ring.Length && !front; k++)
                {
                    Vector2 a = pc.ring[k], b = pc.ring[(k + 1) % pc.ring.Length];
                    int steps = Mathf.Max(1, Mathf.CeilToInt(Vector2.Distance(a, b) / 4f));
                    for (int j = 0; j <= steps && !front; j++)
                    {
                        var p = Vector2.Lerp(a, b, j / (float)steps);
                        foreach (int packed in segs)
                        {
                            var e = map.edges[packed >> 12]; int si = packed & 0xFFF;
                            if (si + 1 >= e.pts.Length || e.tunnel || e.bridge || e.link || e.cls >= 5) continue;
                            if (SegDist(p, e.pts[si], e.pts[si + 1]) < e.HalfMax + WalkW + 12f) { front = true; break; }
                        }
                    }
                }
                if (front) r.fronting++;
                bool drive = false;
                foreach (var (mo, nn) in mouths)
                {
                    if (mo.x < pc.box.x - 32f || mo.x > pc.box.z + 32f || mo.y < pc.box.y - 32f || mo.y > pc.box.w + 32f) continue;
                    for (float d = 0f; d <= 30f && !drive; d += 1f) { var q = mo + nn * d; if (G2InPoly(pc.ring, q)) drive = true; }
                    if (drive) break;
                }
                if (drive) r.withDrive++;
                if (front && !drive) { r.frontingNoDrive++; if (r.noDriveAt.Count < 60) r.noDriveAt.Add($"{mid.x:0},{mid.y:0} kind {pc.kind}"); }
                if (YardLotsFrom >= 0)
                    for (int li = YardLotsFrom; li < map.lots.Length; li++)
                    {
                        var L = map.lots[li];
                        if (!L.yard || L.runFoot.Length == 0) continue;   // (a driveway square is no row)
                        var c = 0.5f * (L.ring[0] + L.ring[2]);
                        if (c.x >= pc.box.x && c.x <= pc.box.z && c.y >= pc.box.y && c.y <= pc.box.w && G2InPoly(pc.ring, c)) { r.laid++; break; }
                    }
            }
            return r;
        }
    }
}
