using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.City
{
    /// <summary>
    /// PATCH-7 part 2 (12-21): A SURVEY PATCH IS ONE SHEET WITH ITS ROADS. The census found open seams in and round the patches,
    /// and more of them the farther a junction lies from the city's origin (19 % of the plain ones at 2 to 4 km, 82 % past 8 km).
    /// Three causes, all here; nothing runs where no survey patch stands (no plan staged: the tiles are unchanged).
    ///
    /// 1. THE NUMBERS ARE COARSE FAR OUT. A point worked out in city metres steps by 1 mm past 8 km and 2 mm past 16 km, so two
    ///    pieces that share a corner have it 1 to 2 mm apart; the old weld (WeldEmit) took 1 mm. Points within SpWeldM become ONE.
    /// 2. THE OLD WELD LEFT T-VERTICES: it skipped a point within 1/10000 of an edge's length of its end, and it dropped a paint
    ///    piece's flat triangles together with the point on their edge. Here every edge takes every point on it, the nearest first
    ///    and then its two halves again (two points on either side of an edge never swap places), and each piece is cut into
    ///    triangles on exactly those points.
    /// 3. THE RIM (SpRim). A patch is laid whole in its node's tile, a road's end by the tile its last span lies in, and the
    ///    tile weld (OnePaveWeld) sees one tile. The points of a road's end - its two corners and both sides of each of its
    ///    lines - are worked out from the road alone, so both tiles have the same ones; the patch's edge and the ribbon's end
    ///    are both put on them and cut at them (SpWeldRows). The two meet in the same points, not along the same line.
    /// </summary>
    public static partial class CityMeshes
    {
        /// <summary>PSX_CITY_SP_WELD=0: PATCH-2's weld of the paint cuts and no common rim.</summary>
        public static bool SpWeldOn = System.Environment.GetEnvironmentVariable("PSX_CITY_SP_WELD") != "0";
        /// <summary>Since the editor started: sheets welded, points put on an edge, rows met, their points moved, triangles cut at a
        /// row, points on a row's line but over 12 mm above or below it (left alone: a step there is not hidden).</summary>
        public static int SpWeldSheets, SpWeldInserted, SpWeldRepaired, SpRimRows, SpRimMoved, SpRimSplit, SpRimHigh, SpRimStray;
        static JunctionSurfaces.Built spWeldJs; static CityMap spWeldMap; static Trims spWeldTrims;

        /// <summary>How near two points are one: 3 mm, or 2.5 steps of a 32-bit number at that distance from the origin.</summary>
        static float SpWeldM(Vector2 w)
        {
            float a = Mathf.Max(1f, Mathf.Max(Mathf.Abs(w.x), Mathf.Abs(w.y)));
            return Mathf.Max(0.003f, 2.5f * Mathf.Pow(2f, Mathf.Floor(Mathf.Log(a, 2f)) - 23f));
        }

        // ------------------------------------------------------------------ the rim
        static readonly List<LineModel.LineAt> spRimLines = new List<LineModel.LineAt>(12);
        static readonly List<float> spRimLat = new List<float>(24);
        /// <summary>The points of arm i's road end, from its one corner to the other, tile-local: from the road alone (its own
        /// section there: RightAt, LineModel.Extents, LinesAt), so every tile that asks gets the same ones.</summary>
        static void SpRim(CityMap map, Trims trims, JunctionSurfaces.Built b, int i, Vector3 origin, List<Vector3> into)
        {
            into.Clear();
            var a = b.res.arms[i]; var e = map.edges[a.id]; if (!b.rowOf.TryGetValue(a.id, out float row)) return;
            float s = a.fromA ? row : e.length - row; if (s < 0f || s > e.length) return;
            var P = e.PointAt(s); var right = RightAt(map, trims, e, s, out float widen);
            LineModel.Extents(e, s, out float eM, out float eP);
            float hw = 0.5f * (eM + eP) * widen, c = 0.5f * (eP - eM), lo = c - hw, hi = c + hw, m2 = 2f * SpWeldM(P); if (hi - lo < 0.5f) return;
            float half = LineModel.LayoutOf(e).half;
            spRimLat.Clear(); LineModel.LinesAt(e, s, spRimLines);
            foreach (var l in spRimLines) { spRimLat.Add(l.lat - half); spRimLat.Add(l.lat + half); }
            spRimLat.Sort();
            float y = e.YAt(s), last = lo;
            void Put(float lat) { var w = P + right * lat; into.Add(new Vector3(w.x - origin.x, y + MtDy(map, trims, e, s, (lat - lo) / (hi - lo)), w.y - origin.z)); }   // (GROUND 145: + CityMeshes.MouthSeat.cs)
            Put(lo);
            foreach (float lat in spRimLat) { if (lat < last + m2 || lat > hi - m2) continue; Put(lat); last = lat; }
            Put(hi);
        }

        /// <summary>Does an outline (anticlockwise) face another stretch of itself across less than 8 cm of ground?</summary>
        static bool SpSlit(List<Vector2> o)
        {
            int m = o.Count;
            for (int i = 0; i < m; i++)
            {
                var a = o[i]; var ab = o[(i + 1) % m] - a; float l = ab.magnitude; if (l < 0.05f) continue;
                var c = a + 0.5f * ab; var n = new Vector2(ab.y, -ab.x) / l;   // off the pavement
                for (int j = 0; j < m; j++)
                {
                    int gap = Mathf.Abs(i - j); if (Mathf.Min(gap, m - gap) < 3) continue;
                    var x = o[j]; var u = o[(j + 1) % m] - x; float den = n.x * u.y - n.y * u.x; if (Mathf.Abs(den) < 1e-9f) continue;
                    float d = ((x.x - c.x) * u.y - (x.y - c.y) * u.x) / den, t = ((x.x - c.x) * n.y - (x.y - c.y) * n.x) / den;
                    if (d > 0f && d < 0.08f && t >= 0f && t <= 1f) return true;
                }
            }
            return false;
        }

        // ------------------------------------------------------------------ the patch's own sheet
        static readonly List<Vector3> swPos = new List<Vector3>(2048);
        static readonly Dictionary<long, List<int>> swGrid = new Dictionary<long, List<int>>();
        static readonly Dictionary<long, List<int>> swChains = new Dictionary<long, List<int>>();
        static readonly HashSet<int> swUsed = new HashSet<int>();
        static float swM; const float SwCell = 0.25f;
        static long SwKey(int i, int j) => ((long)i << 32) ^ (uint)j;

        static int SwPoint(Vector3 p)
        {
            int best = -1; float bd = swM * swM;
            for (int i = Mathf.FloorToInt((p.x - swM) / SwCell); i <= Mathf.FloorToInt((p.x + swM) / SwCell); i++)
                for (int j = Mathf.FloorToInt((p.z - swM) / SwCell); j <= Mathf.FloorToInt((p.z + swM) / SwCell); j++)
                {
                    if (!swGrid.TryGetValue(SwKey(i, j), out var l)) continue;
                    foreach (int q in l) { float dx = swPos[q].x - p.x, dz = swPos[q].z - p.z, d = dx * dx + dz * dz; if (d <= bd && (d < bd || best < 0)) { bd = d; best = q; } }
                }
            if (best >= 0) return best;
            int id = swPos.Count; swPos.Add(p); long k = SwKey(Mathf.FloorToInt(p.x / SwCell), Mathf.FloorToInt(p.z / SwCell));
            if (!swGrid.TryGetValue(k, out var g)) swGrid[k] = g = new List<int>(4);
            g.Add(id); return id;
        }
        /// <summary>The points on the way from a to b, nearest to the line first, then the two halves.</summary>
        static void SwRec(int a, int b, int depth, List<int> into)
        {
            var A = swPos[a]; var B = swPos[b]; float dx = B.x - A.x, dz = B.z - A.z, l2 = dx * dx + dz * dz; if (l2 < 1e-12f || depth > 60) return;
            int best = -1; float bd = float.MaxValue;
            int i1 = Mathf.FloorToInt((Mathf.Max(A.x, B.x) + swM) / SwCell), j1 = Mathf.FloorToInt((Mathf.Max(A.z, B.z) + swM) / SwCell);
            float inv = 1f / Mathf.Sqrt(l2);
            for (int i = Mathf.FloorToInt((Mathf.Min(A.x, B.x) - swM) / SwCell); i <= i1; i++)
                for (int j = Mathf.FloorToInt((Mathf.Min(A.z, B.z) - swM) / SwCell); j <= j1; j++)
                {
                    // (a long slanting edge: only the cells its line passes)
                    float cx = (i + 0.5f) * SwCell - A.x, cz = (j + 0.5f) * SwCell - A.z; if (Mathf.Abs(cx * dz - cz * dx) * inv > SwCell) continue;
                    if (!swGrid.TryGetValue(SwKey(i, j), out var l)) continue;
                    foreach (int q in l)
                    {
                        if (swUsed.Contains(q)) continue;
                        float px = swPos[q].x - A.x, pz = swPos[q].z - A.z, t = (px * dx + pz * dz) / l2; if (t <= 0f || t >= 1f) continue;
                        float ex = dx * t - px, ez = dz * t - pz, d = ex * ex + ez * ez; if (d > swM * swM) continue;
                        if (d < bd || (d == bd && q < best)) { bd = d; best = q; }
                    }
                }
            if (best < 0) return;
            swUsed.Add(best); SwRec(a, best, depth + 1, into); into.Add(best); SwRec(best, b, depth + 1, into);
        }
        /// <summary>One answer per edge, whichever piece asks and from whichever end.</summary>
        static void SwChain(int u, int v, List<int> into)
        {
            bool turn = u > v; int a = turn ? v : u, b = turn ? u : v; long k = SwKey(a, b);
            if (!swChains.TryGetValue(k, out var c)) { c = new List<int>(4); swUsed.Clear(); swUsed.Add(a); swUsed.Add(b); SwRec(a, b, 0, c); swChains[k] = c; SpWeldInserted += c.Count; }
            if (turn) for (int i = c.Count - 1; i >= 0; i--) into.Add(c[i]); else into.AddRange(c);
        }
        static float SwCross(int a, int b, int c) { var A = swPos[a]; var B = swPos[b]; var C = swPos[c]; return (B.x - A.x) * (C.z - A.z) - (B.z - A.z) * (C.x - A.x); }
        static float SwLen2(int a, int b) { float dx = swPos[a].x - swPos[b].x, dz = swPos[a].z - swPos[b].z; return dx * dx + dz * dz; }

        /// <summary>A closed walk into simple loops: a stretch there and back goes, a point met twice splits it.</summary>
        static void SwLoops(List<int> o, List<List<int>> into)
        {
            var s = new List<int>(o.Count);
            foreach (int q in o)
            {
                int at = s.IndexOf(q);
                if (at < 0) { s.Add(q); continue; }
                if (s.Count - at >= 3) into.Add(s.GetRange(at, s.Count - at));
                s.RemoveRange(at + 1, s.Count - at - 1);
            }
            if (s.Count >= 3) into.Add(s);
        }
        /// <summary>A loop cut into triangles on its own points (best ear first): every edge of the loop is an edge of a triangle,
        /// a point in the middle of a straight side included. Anticlockwise in map view.</summary>
        static void SwEars(List<int> lp, List<int> tris)
        {
            float a2 = 0f; for (int i = 1; i + 1 < lp.Count; i++) a2 += SwCross(lp[0], lp[i], lp[i + 1]);
            if (a2 < 0f) lp.Reverse();
            while (lp.Count > 3)
            {
                int m = lp.Count, best = 0; float bq = float.MinValue;
                for (int i = 0; i < m; i++)
                {
                    int a = lp[(i + m - 1) % m], b = lp[i], c = lp[(i + 1) % m]; float ar = SwCross(a, b, c);
                    float q = ar / Mathf.Max(1e-12f, Mathf.Max(SwLen2(a, b), Mathf.Max(SwLen2(b, c), SwLen2(a, c))));
                    if (q > 1e-7f)
                        foreach (int z in lp) { if (z == a || z == b || z == c) continue; if (SwCross(a, b, z) >= 0f && SwCross(b, c, z) >= 0f && SwCross(c, a, z) >= 0f) { q -= 10f; break; } }
                    if (q > bq) { bq = q; best = i; }
                }
                tris.Add(lp[(best + m - 1) % m]); tris.Add(lp[best]); tris.Add(lp[(best + 1) % m]); lp.RemoveAt(best);
            }
            tris.Add(lp[0]); tris.Add(lp[1]); tris.Add(lp[2]);
        }

        static readonly List<Vector3[]> swRows = new List<Vector3[]>(8);
        /// <summary>A line's end lies along the row, and cutting it by the fill's edge there crosses two near-parallel edges: a
        /// point anywhere on the line's 10 cm, by rounding alone, which the road's own tile cannot know (14 of 264 patches). Such a
        /// point - on a row, not one of its rim points, its piece straight through it - is left out; a real corner stays.</summary>
        static bool SwRowStray(Vector3 before, Vector3 p, Vector3 after)
        {
            foreach (var rw in swRows)
            {
                var A = rw[0]; var Z = rw[rw.Length - 1]; float dx = Z.x - A.x, dz = Z.z - A.z, len = Mathf.Sqrt(dx * dx + dz * dz); dx /= len; dz /= len;
                bool On(Vector3 q) { float x = q.x - A.x, z = q.z - A.z, t = x * dx + z * dz; return Mathf.Abs(x * dz - z * dx) <= swM && t > -swM && t < len + swM; }
                if (!On(p) || !On(before) || !On(after)) continue;
                foreach (var q in rw) { float x = q.x - p.x, z = q.z - p.z; if (x * x + z * z <= swM * swM) return false; }
                SpRimStray++; return true;
            }
            return false;
        }
        static List<(int a, int b, int c, int w)> swTris = new List<(int, int, int, int)>(4096), swTrisNext = new List<(int, int, int, int)>(4096);
        static readonly Dictionary<long, int> swOpen = new Dictionary<long, int>(4096);
        static readonly Dictionary<long, List<int>> swOpenGrid = new Dictionary<long, List<int>>(); static readonly HashSet<int> swOpenSeen = new HashSet<int>();
        static readonly Dictionary<int, (int e, int q)> swCuts = new Dictionary<int, (int, int)>();
        /// <summary>What the points' merging pushed just off an edge: an edge only one triangle has is cut at a point of another such
        /// edge within 2.5 SpWeldM of it (the nearest), one cut a triangle. Edges with both their triangles are never touched.</summary>
        static int SwRepair()
        {
            swOpen.Clear(); swOpenSeen.Clear(); swCuts.Clear(); foreach (var l in swOpenGrid.Values) l.Clear(); float r = 2.5f * swM;
            for (int i = 0; i < swTris.Count; i++)
                for (int e = 0; e < 3; e++)
                {
                    var t = swTris[i]; int u = e == 0 ? t.a : e == 1 ? t.b : t.c, v = e == 0 ? t.b : e == 1 ? t.c : t.a; long k = SwKey(Mathf.Min(u, v), Mathf.Max(u, v));
                    swOpen[k] = swOpen.ContainsKey(k) ? -1 : i * 4 + e;
                }
            foreach (var kv in swOpen)
            {
                if (kv.Value < 0) continue;
                for (int z = 0; z < 2; z++)
                {
                    int q = z == 0 ? (int)(kv.Key >> 32) : (int)(kv.Key & 0xffffffff); if (!swOpenSeen.Add(q)) continue;
                    long g = SwKey(Mathf.FloorToInt(swPos[q].x), Mathf.FloorToInt(swPos[q].z)); if (!swOpenGrid.TryGetValue(g, out var l)) swOpenGrid[g] = l = new List<int>(8); l.Add(q);
                }
            }
            foreach (var kv in swOpen)
            {
                if (kv.Value < 0 || swCuts.ContainsKey(kv.Value >> 2)) continue;
                var t = swTris[kv.Value >> 2]; int e = kv.Value & 3, u = e == 0 ? t.a : e == 1 ? t.b : t.c, v = e == 0 ? t.b : e == 1 ? t.c : t.a;
                var A = swPos[u]; var B = swPos[v]; float dx = B.x - A.x, dz = B.z - A.z, l2 = dx * dx + dz * dz; if (l2 < 1e-12f) continue; int best = -1; float bd = r * r;
                for (int i = Mathf.FloorToInt(Mathf.Min(A.x, B.x) - r); i <= Mathf.FloorToInt(Mathf.Max(A.x, B.x) + r); i++)
                    for (int j = Mathf.FloorToInt(Mathf.Min(A.z, B.z) - r); j <= Mathf.FloorToInt(Mathf.Max(A.z, B.z) + r); j++)
                    {
                        if (!swOpenGrid.TryGetValue(SwKey(i, j), out var l)) continue;
                        foreach (int q in l)
                        {
                            if (q == t.a || q == t.b || q == t.c) continue; float px = swPos[q].x - A.x, pz = swPos[q].z - A.z, f = (px * dx + pz * dz) / l2; if (f <= 0f || f >= 1f) continue;
                            float ex = dx * f - px, ez = dz * f - pz, d = ex * ex + ez * ez; if (d < bd || (d == bd && (best < 0 || q < best))) { bd = d; best = q; }
                        }
                    }
                if (best >= 0) swCuts[kv.Value >> 2] = (e, best);
            }
            if (swCuts.Count == 0) return 0;
            swTrisNext.Clear();
            for (int i = 0; i < swTris.Count; i++)
            {
                var t = swTris[i]; if (!swCuts.TryGetValue(i, out var c)) { swTrisNext.Add(t); continue; }
                int u = c.e == 0 ? t.a : c.e == 1 ? t.b : t.c, v = c.e == 0 ? t.b : c.e == 1 ? t.c : t.a, o = c.e == 0 ? t.c : c.e == 1 ? t.a : t.b;
                swTrisNext.Add((u, c.q, o, t.w)); swTrisNext.Add((c.q, v, o, t.w));
            }
            (swTris, swTrisNext) = (swTrisNext, swTris); SpWeldRepaired += swCuts.Count; return swCuts.Count;
        }

        /// <summary>The gathered pieces of a survey patch (weldPieces) drawn as one sheet. Points first: the rims, the fill's own
        /// corners (its kerb stands on them), then the cuts'.</summary>
        static void SpWeldEmit(TileMeshes tm)
        {
            var js = spWeldJs; SpAgeSplit(spWeldMap, js); swPos.Clear(); swChains.Clear(); foreach (var l in swGrid.Values) l.Clear(); swM = SpWeldM(js.origin);
            var rim = new List<Vector3>(24); var o = tm.origin; var r = js.res;
            swRows.Clear(); for (int i = 0; i < r.arms.Count; i++) { SpRim(spWeldMap, spWeldTrims, js, i, o, rim); foreach (var p in rim) SwPoint(p); if (rim.Count > 1) swRows.Add(rim.ToArray()); }
            for (int i = 0; i < r.fillVerts.Count; i++) { var p = r.fillVerts[i]; SwPoint(new Vector3(p.x + js.origin.x - o.x, r.fillY[i], p.y + js.origin.y - o.z)); }
            var ids = new List<int[]>(weldPieces.Count);
            var on = new List<int>(16);
            foreach (var wp in weldPieces)
            {
                on.Clear(); int m = wp.p.Count;
                for (int i = 0; i < m; i++) if (!SwRowStray(wp.p[(i + m - 1) % m], wp.p[i], wp.p[(i + 1) % m])) on.Add(SwPoint(wp.p[i]));
                ids.Add(on.ToArray());
            }
            var walk = new List<int>(32); var loops = new List<List<int>>(4); var tris = new List<int>(48); swTris.Clear();
            for (int w = 0; w < weldPieces.Count; w++)
            {
                var id = ids[w]; walk.Clear(); loops.Clear(); tris.Clear();
                for (int i = 0; i < id.Length; i++) { int u = id[i], v = id[(i + 1) % id.Length]; if (u == v) continue; walk.Add(u); SwChain(u, v, walk); }
                SwLoops(walk, loops); foreach (var lp in loops) SwEars(lp, tris);
                for (int k = 0; k + 2 < tris.Count; k += 3) swTris.Add((tris[k], tris[k + 1], tris[k + 2], w));
            }
            for (int pass = 0; pass < 8; pass++) if (SwRepair() == 0) break;
            var at = new Dictionary<int, int>(32);
            for (int k = 0; k < swTris.Count;)
            {
                int w = swTris[k].w; var wp = weldPieces[w]; var bk = wp.bk; int t0 = bk.t.Count; at.Clear();
                int V(int q) { if (at.TryGetValue(q, out int vi)) return vi; vi = bk.v.Count; bk.v.Add(swPos[q]); bk.uv.Add(WeldUV(tm, wp, swPos[q])); if (bk.col != null) bk.col.Add(Bucket.Tint); if (bk.fac != null) bk.fac.Add(Vector4.zero); at[q] = vi; return vi; }
                // anticlockwise in map view is clockwise seen from above: up
                for (; k < swTris.Count && swTris[k].w == w; k++) { int a = V(swTris[k].a), b = V(swTris[k].b), c = V(swTris[k].c); bk.t.Add(a); bk.t.Add(c); bk.t.Add(b); }
                ProvHook?.Invoke(bk, bk.t, t0);
            }
            weldPieces.Clear(); SpWeldSheets++;
        }

        // ------------------------------------------------------------------ both sides of every row on the rim's points
        sealed class SpRimRec { public Vector3[] p; public float[] t; public Vector2 a, d; public float len, y, m; }
        static readonly List<SpRimRec> spRims = new List<SpRimRec>(32);
        static readonly Dictionary<long, List<int>> spRimGrid = new Dictionary<long, List<int>>();
        static int[] spRimOf = new int[1 << 15]; static float[] spRimT = new float[1 << 15];

        /// <summary>Every driving sheet of the tile where it ends on a survey patch's row: its points there moved onto the rim's
        /// (SpWeldM at most, and 12 mm in height) and its edge along the row cut at them. The patch's own sheet and the road's end
        /// alike, each in whichever tile draws it. Before the tile weld.</summary>
        static void SpWeldRows(CityMap map, Trims trims)
        {
            if (!SpWeldOn || rsHere.Count == 0) return;
            spRims.Clear(); foreach (var l in spRimGrid.Values) l.Clear(); var o = tileOrigin; var rim = new List<Vector3>(24);
            foreach (var b in rsHere)
            {
                if (!b.survey || !b.Solved) continue;
                for (int i = 0; i < b.res.arms.Count; i++)
                {
                    SpRim(map, trims, b, i, o, rim); if (rim.Count < 2) continue;
                    var a = new Vector2(rim[0].x, rim[0].z); var z = new Vector2(rim[rim.Count - 1].x, rim[rim.Count - 1].z); float len = (z - a).magnitude;
                    var rc = new SpRimRec { p = rim.ToArray(), t = new float[rim.Count], a = a, d = (z - a) / len, len = len, y = rim[0].y, m = SpWeldM(b.origin) };
                    for (int k = 0; k < rc.t.Length; k++) rc.t[k] = Vector2.Dot(new Vector2(rc.p[k].x, rc.p[k].z) - a, rc.d);
                    int id = spRims.Count; spRims.Add(rc); SpRimRows++;
                    for (float s = 0f; ; s += 0.5f)
                    {
                        var c = a + rc.d * Mathf.Min(s, len);
                        for (int gi = -1; gi <= 1; gi++) for (int gj = -1; gj <= 1; gj++)
                        { long k = SwKey(Mathf.FloorToInt(c.x) + gi, Mathf.FloorToInt(c.y) + gj); if (!spRimGrid.TryGetValue(k, out var l)) spRimGrid[k] = l = new List<int>(4); if (!l.Contains(id)) l.Add(id); }
                        if (s >= len) break;
                    }
                }
            }
            if (spRims.Count == 0) return;
            for (int slot = 0; slot < (int)Slot.COUNT; slot++)
            {
                if (!RoadSlot(slot, out _, out _)) continue;
                var bk = buckets[slot]; int nv = bk.v.Count; if (nv == 0 || bk.t.Count == 0) continue;
                if (spRimOf.Length < nv) { spRimOf = new int[nv + nv / 2]; spRimT = new float[nv + nv / 2]; }
                bool any = false;
                for (int vi = 0; vi < nv; vi++)
                {
                    spRimOf[vi] = -1; var p = bk.v[vi];
                    if (!spRimGrid.TryGetValue(SwKey(Mathf.FloorToInt(p.x), Mathf.FloorToInt(p.z)), out var l)) continue;
                    float bd = float.MaxValue;
                    foreach (int ri in l)
                    {
                        var rc = spRims[ri]; var q = new Vector2(p.x, p.z) - rc.a; float t = Vector2.Dot(q, rc.d), off = Mathf.Abs(q.x * rc.d.y - q.y * rc.d.x);
                        if (off > rc.m || off >= bd || t < -rc.m || t > rc.len + rc.m) continue;
                        if (Mathf.Abs(p.y - rc.y) > 0.012f) { SpRimHigh++; continue; }
                        bd = off; spRimOf[vi] = ri; spRimT[vi] = t;
                    }
                    if (spRimOf[vi] < 0) continue;
                    any = true; var rr = spRims[spRimOf[vi]]; int near = -1; float nd = rr.m;
                    for (int k = 0; k < rr.t.Length; k++) { float d = Mathf.Abs(rr.t[k] - spRimT[vi]); if (d <= nd) { nd = d; near = k; } }
                    if (near < 0) continue;
                    spRimT[vi] = rr.t[near]; if (bk.v[vi] != rr.p[near]) { bk.v[vi] = rr.p[near]; SpRimMoved++; }
                }
                if (!any) continue;
                int nt = bk.t.Count;
                for (int ti = 0; ti + 2 < nt; ti += 3)
                    for (int e = 0; e < 3; e++)
                    {
                        int i0 = bk.t[ti + e], i1 = bk.t[ti + (e + 1) % 3], i2 = bk.t[ti + (e + 2) % 3]; int ri = spRimOf[i0];
                        if (ri < 0 || spRimOf[i1] != ri || spRimOf[i2] == ri) continue;
                        var rc = spRims[ri]; float t0 = spRimT[i0], t1 = spRimT[i1], lo = Mathf.Min(t0, t1) + rc.m, hi = Mathf.Max(t0, t1) - rc.m; int n = rc.t.Length, prev = i0; bool cut = false; bool up = t1 > t0;
                        for (int h = 0; h < n; h++)
                        {
                            int k = up ? h : n - 1 - h; if (rc.t[k] <= lo || rc.t[k] >= hi) continue;
                            float f = (rc.t[k] - t0) / (t1 - t0); int ni = bk.v.Count; bk.v.Add(rc.p[k]); bk.uv.Add(Vector2.LerpUnclamped(bk.uv[i0], bk.uv[i1], f));
                            if (bk.col != null) bk.col.Add(bk.col[i0]);
                            if (bk.fac != null) bk.fac.Add(Vector4.LerpUnclamped(bk.fac[i0], bk.fac[i1], f));
                            if (!cut) { bk.t[ti + e] = i0; bk.t[ti + (e + 1) % 3] = ni; bk.t[ti + (e + 2) % 3] = i2; cut = true; }
                            else { bk.t.Add(prev); bk.t.Add(ni); bk.t.Add(i2); }
                            prev = ni;
                        }
                        if (cut) { bk.t.Add(prev); bk.t.Add(i1); bk.t.Add(i2); SpRimSplit++; }
                        break;
                    }
            }
        }
    }
}
