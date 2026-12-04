using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.City
{
    // ======================================================================
    //  ROAD KERBS AND MEDIANS 12-04 (the owner: "many medians and intersections where they rise up and then
    //  they drop down sharply at angles, and everything just looks broken").
    //
    //  THE RAISED CENSUS (editor instrument; RaisedCensusOn, false in the game): once at the end of a tile's
    //  build, over the buckets every emitter has filled, the tile is rasterised at RcCell (0.25 m): the open
    //  pavement (every driving surface's top), and the top of every raised layer (kerbs, barriers, sidewalks,
    //  median beds, concrete, pavers and the ground). A RAISED cell stands RcMinH or more over the open
    //  pavement nearest it (within RcNearCells). Along each raised cell at the pavement's edge the run's
    //  direction is the edge's (perpendicular to the way to the pavement), and the driver's classes are read:
    //   A PROFILE   inside a run (1.75 m or more from either end), the height over the pavement changes by more
    //               than RcSlopeM over 1 m (3-cell means at both points);
    //   B JOINT     inside a run, a step of RcStepM or more between two neighbouring cells with flat either side;
    //   C END       where the run stops at open pavement: the last cell stands RcBluntH or more (a blunt face to
    //               traffic), or the top fell from full height in under 0.5 m (a knife ramp);
    //   D SHORT     a raised piece (4-connected raised cells) under 6 m long and over 0.5 m2 inside the tile;
    //   E GAP       two run ends facing each other in line under 12 m apart across open pavement, no junction
    //               node within 20 m;
    //   F IN LANE   a raised cell inside a drawn arm's travelled way (the lane clip's bands, 0.15 m grown);
    //   G CLOSED    not read here (the island gate's SEETHRU).
    //  Places are 4 m cells; each class keeps its own measure for "the worst".
    //  When RaisedOn the census runs twice: as the emitters left the tile (before) and after the final rule.
    // ======================================================================
    public static partial class CityMeshes
    {
        /// <summary>The census (editor only): off in the game.</summary>
        public static bool RaisedCensusOn;
        public struct RaisedRec { public char cls; public bool after; public float x, z, y, m, h; public int tx, tz; public string src; }
        public static readonly List<RaisedRec> RaisedRecs = new List<RaisedRec>(1 << 16);
        /// <summary>Totals since load (census): raised cells, edge cells, pieces, by before (0) / after (1).</summary>
        public static readonly long[] RaisedCells = new long[2], RaisedEdgeCells = new long[2], RaisedPieces = new long[2];
        public static double RaisedCensusMs;

        const float RcCell = 0.25f;
        const int RcN = (int)(TileSize / RcCell);
        const float RcMinH = 0.04f, RcSlopeM = 0.02f, RcStepM = 0.02f, RcBluntH = 0.08f;
        const int RcNearCells = 3;
        static float[] rcPave, rcTop; static byte[] rcSrc; static int[] rcNear; static byte[] rcDist;
        static int[] rcComp; static readonly Queue<int> rcQ = new Queue<int>(1 << 16);
        static readonly HashSet<long> rcSeen = new HashSet<long>();
        static int[] rcNodeDeg;
        static readonly List<(Vector2 p, Vector2 d, float h)> rcEnds = new List<(Vector2, Vector2, float)>(256);

        static readonly string[] RcSrcName = { "-", "kerbs", "barriers", "Sidewalk", "MedianBed", "Concrete", "WalkPaver", "Ground" };

        /// <summary>Called once a tile's buckets are final (TileSteps, after LaneClip): the census, the final rule,
        /// the census again.</summary>
        static void RaisedPass(CityMap map, Trims trims, Vector2 min, Vector2 max, int tx, int tz)
        {
            // the rule's emitter changes (median runs) act inside the emitters, so BEFORE is a build with RaisedOn
            // false and AFTER one with it true (the audit builds each tile both ways)
            if (RaisedOn) RaisedRule(map, trims, min, max);
            if (RaisedCensusOn) RaisedCensus(map, trims, min, max, tx, tz, RaisedOn);
        }

        static void RcRasterPave()
        {
            for (int i = 0; i < (int)Slot.COUNT; i++)
            {
                if (!RoadSlot(i, out _, out _)) continue;
                var bk = buckets[i];
                RcSplat(bk, bk.t, rcPave, null, 0, false);
                if (bk.tn != null) RcSplat(bk, bk.tn, rcPave, null, 0, false);
            }
        }

        static void RcRasterTops()
        {
            void One(Bucket bk, byte id) { if (bk == null || bk.v.Count == 0) return; RcSplat(bk, bk.t, rcTop, rcSrc, id, true); if (bk.tn != null) RcSplat(bk, bk.tn, rcTop, rcSrc, id, true); }
            One(kerbBucket, 1); One(barrierBucket, 2);
            One(buckets[(int)Slot.Sidewalk], 3); One(buckets[(int)Slot.MedianBed], 4);
            One(buckets[(int)Slot.Concrete], 5); One(buckets[(int)Slot.WalkPaver], 6); One(buckets[(int)Slot.Ground], 7);
        }

        /// <summary>Max-splat a bucket's triangles into a raster: every cell centre inside it, and points along its
        /// edges every half cell (so a 0.15 m kerb top is never missed). upOnly: faces steeper than 60 deg skipped.</summary>
        static void RcSplat(Bucket bk, List<int> tl, float[] dst, byte[] src, byte id, bool upOnly)
        {
            var o = tileOrigin;
            for (int k = 0; k + 2 < tl.Count; k += 3)
            {
                Vector3 a = bk.v[tl[k]] + o, b = bk.v[tl[k + 1]] + o, c = bk.v[tl[k + 2]] + o;
                float ax = 0.5f * ((b.x - a.x) * (c.z - a.z) - (c.x - a.x) * (b.z - a.z));
                if (upOnly)
                {
                    float a3 = 0.5f * Vector3.Cross(b - a, c - a).magnitude;
                    if (a3 < 1e-6f || Mathf.Abs(ax) < 0.5f * a3) continue;
                }
                float ox = rcOrigin.x, oz = rcOrigin.y;
                int cx0 = Mathf.FloorToInt((Mathf.Min(a.x, Mathf.Min(b.x, c.x)) - ox) / RcCell), cx1 = Mathf.FloorToInt((Mathf.Max(a.x, Mathf.Max(b.x, c.x)) - ox) / RcCell);
                int cz0 = Mathf.FloorToInt((Mathf.Min(a.z, Mathf.Min(b.z, c.z)) - oz) / RcCell), cz1 = Mathf.FloorToInt((Mathf.Max(a.z, Mathf.Max(b.z, c.z)) - oz) / RcCell);
                if (cx1 < 0 || cz1 < 0 || cx0 >= RcN || cz0 >= RcN) continue;
                if (Mathf.Abs(ax) > 1e-6f)
                {
                    float den = (b.z - c.z) * (a.x - c.x) + (c.x - b.x) * (a.z - c.z);
                    for (int cz = Mathf.Max(0, cz0); cz <= Mathf.Min(RcN - 1, cz1); cz++)
                        for (int cx = Mathf.Max(0, cx0); cx <= Mathf.Min(RcN - 1, cx1); cx++)
                        {
                            float px = ox + (cx + 0.5f) * RcCell, pz = oz + (cz + 0.5f) * RcCell;
                            float w0 = ((b.z - c.z) * (px - c.x) + (c.x - b.x) * (pz - c.z)) / den;
                            float w1 = ((c.z - a.z) * (px - c.x) + (a.x - c.x) * (pz - c.z)) / den;
                            float w2 = 1f - w0 - w1;
                            if (w0 < -1e-4f || w1 < -1e-4f || w2 < -1e-4f) continue;
                            float y = a.y * w0 + b.y * w1 + c.y * w2;
                            int i = cz * RcN + cx;
                            if (y > dst[i]) { dst[i] = y; if (src != null) src[i] = id; }
                        }
                }
                // the edges, every half cell
                for (int e = 0; e < 3; e++)
                {
                    Vector3 p = e == 0 ? a : e == 1 ? b : c, q = e == 0 ? b : e == 1 ? c : a;
                    float len = new Vector2(q.x - p.x, q.z - p.z).magnitude;
                    int n = Mathf.Max(1, Mathf.CeilToInt(len / (0.5f * RcCell)));
                    for (int j = 0; j <= n; j++)
                    {
                        var r = Vector3.Lerp(p, q, j / (float)n);
                        int cx = Mathf.FloorToInt((r.x - ox) / RcCell), cz = Mathf.FloorToInt((r.z - oz) / RcCell);
                        if (cx < 0 || cz < 0 || cx >= RcN || cz >= RcN) continue;
                        int i = cz * RcN + cx;
                        if (r.y > dst[i]) { dst[i] = r.y; if (src != null) src[i] = id; }
                    }
                }
            }
        }

        static Vector2 rcOrigin;

        /// <summary>Rasterise the tile: open pavement, tops, and for every cell the nearest open pavement within
        /// RcNearCells + 5 (BFS, Chebyshev rings). Returns false when the tile has no pavement.</summary>
        static bool RcRaster(Vector2 min)
        {
            int NN = RcN * RcN;
            if (rcPave == null) { rcPave = new float[NN]; rcTop = new float[NN]; rcSrc = new byte[NN]; rcNear = new int[NN]; rcDist = new byte[NN]; rcComp = new int[NN]; }
            rcOrigin = min;
            for (int i = 0; i < NN; i++) { rcPave[i] = float.MinValue; rcTop[i] = float.MinValue; rcSrc[i] = 0; rcNear[i] = -1; rcDist[i] = 255; }
            RcRasterPave();
            RcRasterTops();
            rcQ.Clear();
            bool any = false;
            for (int i = 0; i < NN; i++)
            {
                if (rcPave[i] == float.MinValue) continue;
                any = true;
                // open pavement: nothing raised stands over it
                if (rcTop[i] > rcPave[i] + RcMinH) continue;
                rcNear[i] = i; rcDist[i] = 0; rcQ.Enqueue(i);
            }
            if (!any) return false;
            const int MaxD = 8;
            while (rcQ.Count > 0)
            {
                int i = rcQ.Dequeue();
                int d = rcDist[i]; if (d >= MaxD) continue;
                int cx = i % RcN, cz = i / RcN;
                for (int dz = -1; dz <= 1; dz++)
                    for (int dx = -1; dx <= 1; dx++)
                    {
                        if (dx == 0 && dz == 0) continue;
                        int x = cx + dx, z = cz + dz;
                        if (x < 0 || z < 0 || x >= RcN || z >= RcN) continue;
                        int j = z * RcN + x;
                        if (rcDist[j] <= d + 1) continue;
                        rcDist[j] = (byte)(d + 1); rcNear[j] = rcNear[i]; rcQ.Enqueue(j);
                    }
            }
            return true;
        }

        /// <summary>Height of cell i's top over the open pavement nearest it; NaN when it is not raised.</summary>
        static float RcH(int i)
        {
            if (rcTop[i] == float.MinValue) return float.NaN;
            int n = rcNear[i];
            if (n < 0 || rcDist[i] == 0) return float.NaN;
            float h = rcTop[i] - rcPave[n];
            return h >= RcMinH && h < 3f ? h : float.NaN;
        }

        static bool RcEdge(int i) => rcNear[i] >= 0 && rcDist[i] <= RcNearCells && !float.IsNaN(RcH(i));

        static void RaisedCensus(CityMap map, Trims trims, Vector2 min, Vector2 max, int tx, int tz, bool after)
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            int ai = after ? 1 : 0;
            if (!RcRaster(min)) { RaisedCensusMs += clock.Elapsed.TotalMilliseconds; return; }
            if (rcNodeDeg == null || rcNodeDeg.Length != map.nodes.Length)
            {
                rcNodeDeg = new int[map.nodes.Length];
                foreach (var e in map.edges) { if (e.a == e.b) continue; rcNodeDeg[e.a]++; rcNodeDeg[e.b]++; }
            }
            rcSeen.Clear(); rcEnds.Clear();
            Vector2 curN = Vector2.up;
            int NN = RcN * RcN;
            // lane bands (the lane clip's own)
            lBands.Clear(); foreach (var l in lGrid.Values) l.Clear(); lSegs.Clear(); lEdges.Clear();
            map.EdgeSegsInRect(min - Vector2.one * 12f, max + Vector2.one * 12f, lSegs);
            foreach (int pk in lSegs) lEdges.Add(pk >> 12);
            foreach (int ei in lEdges) LaneBands(map, trims, map.edges[ei], min, max);

            void Rec(char cls, int i, float m, float h)
            {
                float x = rcOrigin.x + (i % RcN + 0.5f) * RcCell, z = rcOrigin.y + (i / RcN + 0.5f) * RcCell;
                long key = ((long)cls << 48) ^ ((long)Mathf.FloorToInt(x / 4f) << 24) ^ (uint)(Mathf.FloorToInt(z / 4f) & 0xFFFFFF);
                if (!rcSeen.Add(key))
                {
                    // keep the worst measure of a place
                    for (int r = RaisedRecs.Count - 1; r >= 0 && r >= RaisedRecs.Count - 4000; r--)
                    {
                        var q = RaisedRecs[r];
                        if (q.cls == cls && q.after == after && Mathf.FloorToInt(q.x / 4f) == Mathf.FloorToInt(x / 4f) && Mathf.FloorToInt(q.z / 4f) == Mathf.FloorToInt(z / 4f))
                        { if (m > q.m) { q.m = m; q.h = h; q.x = x; q.z = z; q.y = rcTop[i]; RaisedRecs[r] = q; } break; }
                    }
                    return;
                }
                // a median or island: open pavement again within 12 m back across the piece (along -normal)
                bool between = false;
                for (int k = 2; k <= 48 && !between; k++)
                {
                    float qx = x - curN.x * k * RcCell, qz = z - curN.y * k * RcCell;
                    int ix = Mathf.FloorToInt((qx - rcOrigin.x) / RcCell), iz = Mathf.FloorToInt((qz - rcOrigin.y) / RcCell);
                    if (ix < 0 || iz < 0 || ix >= RcN || iz >= RcN) break;
                    if (rcDist[iz * RcN + ix] == 0) between = true;
                }
                RaisedRecs.Add(new RaisedRec { cls = cls, after = after, x = x, z = z, y = rcTop[i], m = m, h = h, tx = tx, tz = tz, src = RcSrcName[rcSrc[i]] + (between ? "/median" : "/side") });
            }

            float HAt(Vector2 p, out bool raised, out bool open)
            {
                raised = false; open = false;
                int cx = Mathf.FloorToInt((p.x - rcOrigin.x) / RcCell), cz = Mathf.FloorToInt((p.y - rcOrigin.y) / RcCell);
                if (cx < 0 || cz < 0 || cx >= RcN || cz >= RcN) return float.NaN;
                int j = cz * RcN + cx;
                if (rcDist[j] == 0) { open = true; return float.NaN; }
                float h = RcH(j);
                if (float.IsNaN(h)) return float.NaN;
                raised = true;
                if (rcDist[j] > RcNearCells) return float.NaN;
                // the pavement beside: the first open pavement out along the run's own normal (not the raster's nearest)
                for (int k = 1; k <= 6; k++)
                {
                    var q = p + curN * (k * RcCell);
                    int qx = Mathf.FloorToInt((q.x - rcOrigin.x) / RcCell), qz = Mathf.FloorToInt((q.y - rcOrigin.y) / RcCell);
                    if (qx < 0 || qz < 0 || qx >= RcN || qz >= RcN) break;
                    int m = qz * RcN + qx;
                    if (rcDist[m] == 0) return rcTop[j] - rcPave[m];
                }
                return h;
            }
            float Mean3(Vector2 p, Vector2 t)
            {
                float s = 0f; int n = 0;
                for (int k = -1; k <= 1; k++) { float h = HAt(p + t * (k * RcCell), out _, out _); if (!float.IsNaN(h)) { s += h; n++; } }
                return n > 0 ? s / n : float.NaN;
            }

            long cells = 0, edges = 0;
            for (int i = 0; i < NN; i++)
            {
                float h = RcH(i);
                if (float.IsNaN(h)) continue;
                cells++;
                int cx = i % RcN, cz = i / RcN;
                var p = new Vector2(rcOrigin.x + (cx + 0.5f) * RcCell, rcOrigin.y + (cz + 0.5f) * RcCell);
                // F: in a lane band
                {
                    int lx = Mathf.FloorToInt(p.x / LCell), lz = Mathf.FloorToInt(p.y / LCell);
                    if (lGrid.TryGetValue(LKey(lx, lz), out var bl))
                        foreach (int bi in bl)
                        {
                            var q = lBands[bi];
                            if (rcTop[i] < q.y + RcMinH) continue;
                            if (InBand(q, p)) { Rec('F', i, rcTop[i] - q.y, h); break; }
                        }
                }
                if (rcDist[i] > RcNearCells) continue;
                edges++;
                // the way to the pavement: the mean offset to every open pavement cell within 1 m (a 9x9 window),
                // so the run's direction is the edge's, not a raster diagonal
                var nrm = Vector2.zero;
                for (int dz = -4; dz <= 4; dz++)
                    for (int dx = -4; dx <= 4; dx++)
                    {
                        int x = cx + dx, z = cz + dz;
                        if (x < 0 || z < 0 || x >= RcN || z >= RcN || rcDist[z * RcN + x] != 0) continue;
                        float w = 1f / (dx * dx + dz * dz);
                        nrm += new Vector2(dx, dz) * w;
                    }
                if (nrm.sqrMagnitude < 1e-6f) continue;
                nrm.Normalize();
                curN = nrm;
                var t = new Vector2(-nrm.y, nrm.x);
                h = HAt(p, out _, out _); if (float.IsNaN(h)) continue;
                // run ends each way
                int dF = 9, dB = 9; bool openF = false, openB = false;
                for (int k = 1; k <= 8; k++) { HAt(p + t * (k * RcCell), out bool r, out bool o); if (!r) { dF = k; openF = o; break; } }
                for (int k = 1; k <= 8; k++) { HAt(p - t * (k * RcCell), out bool r, out bool o); if (!r) { dB = k; openB = o; break; } }
                if (dF >= 8 && dB >= 8)
                {
                    float h0 = Mean3(p, t), hf = Mean3(p + t * 1f, t);
                    if (!float.IsNaN(h0) && !float.IsNaN(hf) && Mathf.Abs(hf - h0) > RcSlopeM) Rec('A', i, Mathf.Abs(hf - h0), h0);
                    float h1 = HAt(p + t * RcCell, out _, out _), hm = HAt(p - t * RcCell, out _, out _), h2 = HAt(p + t * (2 * RcCell), out _, out _);
                    if (!float.IsNaN(h1) && !float.IsNaN(hm) && !float.IsNaN(h2) && Mathf.Abs(h1 - h) >= RcStepM && Mathf.Abs(h - hm) < 0.01f && Mathf.Abs(h2 - h1) < 0.01f)
                        Rec('B', i, Mathf.Abs(h1 - h), h);
                }
                // C: the run stops at open pavement right past this cell
                void End(int d, bool open, Vector2 dir)
                {
                    if (d != 1 || !open) return;
                    // a real end: nothing raised for 1 m on past it
                    for (int k = 2; k <= 4; k++) { HAt(p + dir * (k * RcCell), out bool r2, out _); if (r2) return; }
                    rcEnds.Add((p, dir, h));
                    if (h >= RcBluntH) { Rec('C', i, h, h); return; }
                    float hb = HAt(p - dir * (2 * RcCell), out _, out _);
                    if (!float.IsNaN(hb) && hb >= 0.12f && hb - h > 0.08f) Rec('C', i, (hb - h) / (2 * RcCell) * 0.1f, h);
                }
                End(dF, openF, t); End(dB, openB, -t);
            }
            RaisedCells[ai] += cells; RaisedEdgeCells[ai] += edges;

            // D: pieces (4-connected raised cells)
            for (int i = 0; i < NN; i++) rcComp[i] = 0;
            int compId = 0;
            for (int i = 0; i < NN; i++)
            {
                if (rcComp[i] != 0 || float.IsNaN(RcH(i))) continue;
                compId++;
                rcQ.Clear(); rcQ.Enqueue(i); rcComp[i] = compId;
                int cnt = 0; bool border = false; float sx = 0, sz = 0, sxx = 0, szz = 0, sxz = 0; int worst = i;
                while (rcQ.Count > 0)
                {
                    int j = rcQ.Dequeue(); cnt++;
                    int x = j % RcN, z = j / RcN;
                    if (x < 8 || z < 8 || x >= RcN - 8 || z >= RcN - 8) border = true;
                    sx += x; sz += z; sxx += x * x; szz += z * z; sxz += x * z;
                    if (rcTop[j] > rcTop[worst]) worst = j;
                    if (x > 0) Push(j - 1); if (x < RcN - 1) Push(j + 1); if (z > 0) Push(j - RcN); if (z < RcN - 1) Push(j + RcN);
                }
                void Push(int j) { if (rcComp[j] == 0 && !float.IsNaN(RcH(j))) { rcComp[j] = compId; rcQ.Enqueue(j); } }
                if (border) continue;
                float area = cnt * RcCell * RcCell;
                if (area < 0.5f) continue;
                float mx = sx / cnt, mz = sz / cnt;
                float cxx = sxx / cnt - mx * mx, czz = szz / cnt - mz * mz, cxz = sxz / cnt - mx * mz;
                float tr = cxx + czz, det = cxx * czz - cxz * cxz;
                float l1 = 0.5f * tr + Mathf.Sqrt(Mathf.Max(0f, 0.25f * tr * tr - det));
                float len = Mathf.Sqrt(12f * l1) * RcCell;   // a uniform bar's length from its variance
                if (len < 6f) Rec('D', worst, 6f - len, RcH(worst));
            }
            RaisedPieces[ai] += compId;

            // E: two ends facing each other across open pavement, in line, under 12 m apart, no junction node near
            for (int a = 0; a < rcEnds.Count; a += 3)
            {
                var ea = rcEnds[a];
                for (int b = a + 1; b < rcEnds.Count; b += 3)
                {
                    var eb = rcEnds[b];
                    var dlt = eb.p - ea.p; float dist = dlt.magnitude;
                    if (dist < 1.5f || dist > 12f) continue;
                    if (Vector2.Dot(dlt, ea.d) < 0.97f * dist || Vector2.Dot(ea.d, eb.d) > -0.95f) continue;
                    var mid = 0.5f * (ea.p + eb.p);
                    bool node = false;
                    lSegs.Clear(); map.EdgeSegsInRect(mid - Vector2.one * 20f, mid + Vector2.one * 20f, lSegs);
                    foreach (int pk in lSegs)
                    {
                        var e = map.edges[pk >> 12];
                        if ((rcNodeDeg[e.a] >= 3 && (map.nodes[e.a] - mid).sqrMagnitude < 400f) || (rcNodeDeg[e.b] >= 3 && (map.nodes[e.b] - mid).sqrMagnitude < 400f)) { node = true; break; }
                    }
                    if (node) continue;
                    int ci = Mathf.Clamp(Mathf.FloorToInt((ea.p.y - rcOrigin.y) / RcCell), 0, RcN - 1) * RcN + Mathf.Clamp(Mathf.FloorToInt((ea.p.x - rcOrigin.x) / RcCell), 0, RcN - 1);
                    Rec('E', ci, 12f - dist, ea.h);
                    break;
                }
            }
            RaisedCensusMs += clock.Elapsed.TotalMilliseconds;
        }
    }
}
