using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.City
{
    // ======================================================================
    //  CORNER ISLANDS (MEDIANS-1222). The owner's slide 20 again: "chunks of ground missing, grass appearing in road". A turning lane that
    //  leaves a street before a junction and joins the cross street behind it cuts an island off the corner. That island was nobody's: the
    //  junction laid a kerb on its own side, the street a piece on its side, the turning lane none, the ground filled what was left, and in
    //  the points where the pavements run together a blade of grass lay between the lanes.
    //  THE RULE is the medians' (CityMeshes.MedianSolid.cs): the drawn pavement is read, everything the other builders laid in the land it
    //  encloses goes, and ONE closed solid is laid: a kerb all the way round, one top, and pavement in the points too narrow for an island. A
    //  blade of land too thin for an island anywhere is pavement. It holds for every piece of land up to CiMaxM2 the pavement encloses between
    //  kerbed streets (no building, car park or railway on it), not for turning lanes alone.
    //  Read on a raster that lies fixed in the world, so every tile the island reaches finds the same one; the outline itself is drawn
    //  through the raster's distances, not along its cells.
    //  PSX_CITY_KERBRETURN=1 with PSX_CITY_MEDIANSOLID=1 (baked; OFF: the tiles as before).
    // ======================================================================
    public static partial class CityMeshes
    {
        const float CiCell = 0.25f, CiCoarse = 0.5f, CiPadM = 64f, CiNoseM = 0.6f, CiMaxM2 = 1500f, CiMinM2 = 5f, CiSliverM2 = 40f, CiTipM = 14f, CiRimM = 0.8f, CiConcreteM2 = 90f, CiLongM = 60f, CiKerbed = 0.5f;
        public static int CiCount, CiPaved, CiTris, CiPoints; public static float CiAreaM2; public static double CiMs;
        /// <summary>One island: its kerb's foot anticlockwise, the top's triangles, and the land it stands in (with a rim under the pavement). p null: a
        /// blade of land too thin for an island, paved.</summary>
        sealed class CiIsland { public Vector3[] p; public int[] tri; public Vector3[] rim; public int[] rimTri; public Vector3[] band; public int[] bandTri; public byte top; public int edge; public float area; public Vector2 lo, hi; }
        static readonly Dictionary<long, CiIsland> ciDone = new Dictionary<long, CiIsland>(); static readonly Dictionary<long, List<long>> ciOf = new Dictionary<long, List<long>>(); static object ciFor;
        static List<CiIsland> ciNow = new List<CiIsland>(); static bool[] ciRoad; static int[] ciComp, ciQ; static readonly List<(Vector2 a, Vector2 b)> ciTracks = new List<(Vector2, Vector2)>();

        /// <summary>The islands that reach into this tile (MsSolve, before anything is laid). The land the drawn pavement encloses is found on a
        /// half-metre raster of the tile and its surroundings; each piece is then read again on a quarter metre (CiFine).</summary>
        static void CiSolve(CityMap map, Trims trims, Vector2 min, Vector2 max)
        {
            ciNow.Clear(); if (!KerbReturnOn || !MedianSolidOn) return; var clock = System.Diagnostics.Stopwatch.StartNew(); if (!ReferenceEquals(ciFor, trims)) { ciDone.Clear(); ciOf.Clear(); ciFor = trims; }
            int ox = Mathf.FloorToInt((min.x - CiPadM) / CiCoarse), oz = Mathf.FloorToInt((min.y - CiPadM) / CiCoarse), N = Mathf.CeilToInt((Mathf.Max(max.x - min.x, max.y - min.y) + 2f * CiPadM) / CiCoarse); var lo = new Vector2(ox, oz) * CiCoarse; var hi = lo + Vector2.one * (N * CiCoarse);
            if (ciRoad == null || ciRoad.Length < N * N) { ciRoad = new bool[N * N]; ciComp = new int[N * N]; ciQ = new int[N * N]; } if (CiRaster(map, trims, ciRoad, N, ox, oz, CiCoarse) == 0) return; MtGather(map, trims, min, max);
            CityRail.TracksNear(min - Vector2.one * (CiPadM + 40f), max + Vector2.one * (CiPadM + 40f), ciTracks); var have = new HashSet<long>(); var toRoad = CiDist(ciRoad, N); float r = CiNoseM / CiCoarse; var shut = new HashSet<int>();
            for (int pass = 0; pass < 2; pass++)
            {
                // (0) all the land; (1) what is wide enough for an island, where a crack joins it to the open
                if (pass == 0) System.Array.Clear(ciComp, 0, N * N); else for (int k = 0; k < N * N; k++) if (!shut.Contains(ciComp[k])) ciComp[k] = 0;
                int cid = pass == 0 ? 0 : 1 << 20;
                for (int s = 0; s < N * N; s++)
                {
                    if (ciRoad[s] || ciComp[s] != 0 || (pass == 1 && toRoad[s] < r)) continue; cid++; int n = 0, h = 0; ciQ[n++] = s; ciComp[s] = cid; bool open = false; int i0 = N, i1 = 0, j0 = N, j1 = 0; int first = s;
                    while (h < n) { int k = ciQ[h++], i = k % N, j = k / N; if (i < i0) i0 = i; if (i > i1) i1 = i; if (j < j0) j0 = j; if (j > j1) j1 = j; if (i == 0 || j == 0 || i == N - 1 || j == N - 1) { open = true; continue; } for (int d = 0; d < 4; d++) { int m = d == 0 ? k - 1 : d == 1 ? k + 1 : d == 2 ? k - N : k + N; if (ciRoad[m] || ciComp[m] != 0 || (pass == 1 && toRoad[m] < r)) continue; ciComp[m] = cid; ciQ[n++] = m; } }
                    if (open || n * CiCoarse * CiCoarse > CiMaxM2 * 1.1f || (i1 - i0) * CiCoarse > CiLongM || (j1 - j0) * CiCoarse > CiLongM) continue; if (pass == 0) shut.Add(cid);
                    if (MsTrace != null) MsTrace(string.Format(System.Globalization.CultureInfo.InvariantCulture, "land pass {0} : {1} cells, x {2:0.0}..{3:0.0} z {4:0.0}..{5:0.0}", pass, n, (ox + i0) * CiCoarse, (ox + i1 + 1) * CiCoarse, (oz + j0) * CiCoarse, (oz + j1 + 1) * CiCoarse));
                    Vector2 a = new Vector2(ox + i0, oz + j0) * CiCoarse, b = new Vector2(ox + i1 + 1, oz + j1 + 1) * CiCoarse; float reach = MtReach(a, b); if (b.x < min.x - reach || a.x > max.x + reach || b.y < min.y - reach || a.y > max.y + reach) continue;
                    long ck = ((long)(ox + first % N) << 33) ^ ((long)(uint)(oz + first / N) << 1) ^ pass; if (!ciOf.TryGetValue(ck, out var keys)) ciOf[ck] = keys = CiFine(map, trims, a, b);
                    foreach (long k in keys) if (have.Add(k)) { var I = ciDone[k]; if (I == null) continue; float mr = MtReach(I.lo, I.hi); if (I.hi.x > min.x - mr && I.lo.x < max.x + mr && I.hi.y > min.y - mr && I.lo.y < max.y + mr && !CiInMedian(I, min, max)) ciNow.Add(I); }
                }
            }
            if (NoPatchOn) NpSolve(map, trims, min, max);
            foreach (var I in ciNow) for (int q = 0; q + 2 < I.rimTri.Length; q += 3) { Vector3 a = I.rim[I.rimTri[q]], b = I.rim[I.rimTri[q + 1]], c = I.rim[I.rimTri[q + 2]]; MsStrip(a, b, c, c); }
            CiMs += clock.Elapsed.TotalMilliseconds;
        }
        /// <summary>The drawn pavement on a raster that lies fixed in the world; the number of pieces.</summary>
        static int CiRaster(CityMap map, Trims trims, bool[] road, int N, int ox, int oz, float cell)
        {
            System.Array.Clear(road, 0, N * N); var lo = new Vector2(ox, oz) * cell; var hi = lo + Vector2.one * (N * cell); MsGather(map, trims, lo - Vector2.one * 2f, hi + Vector2.one * 2f); MsNear(lo.x, lo.y, hi.x, hi.y); int cnt = 0;
            foreach (int id in msCand)
            {
                var p = msPieces[id]; int i0 = Mathf.Max(0, Mathf.FloorToInt((p.x0 - lo.x) / cell - 0.5f)), i1 = Mathf.Min(N - 1, Mathf.CeilToInt((p.x1 - lo.x) / cell - 0.5f)), j0 = Mathf.Max(0, Mathf.FloorToInt((p.z0 - lo.y) / cell - 0.5f)), j1 = Mathf.Min(N - 1, Mathf.CeilToInt((p.z1 - lo.y) / cell - 0.5f)); cnt++;
                for (int j = j0; j <= j1; j++)
                {
                    // the piece's stretch of this row
                    float z = lo.y + (j + 0.5f) * cell, x0 = p.x0, x1 = p.x1; bool none = false;
                    for (int k = 0; k < p.n && !none; k++) { var a = MsCorner(p, k); var b = MsCorner(p, (k + 1) % p.n); float dz = b.z - a.z, c = (b.x - a.x) * (z - a.z); if (Mathf.Abs(dz) < 1e-6f) { none = c < -1e-5f; continue; } float x = a.x + c / dz; if (dz > 0f) x1 = Mathf.Min(x1, x); else x0 = Mathf.Max(x0, x); }
                    if (none || x1 < x0) continue; int a0 = Mathf.Max(i0, Mathf.CeilToInt((x0 - lo.x) / cell - 0.5f - 0.02f)), a1 = Mathf.Min(i1, Mathf.FloorToInt((x1 - lo.x) / cell - 0.5f + 0.02f)); for (int i = a0; i <= a1; i++) road[j * N + i] = true;
                }
            }
            return cnt;
        }
        /// <summary>A strip the medians' pass lays already.</summary>
        static bool CiInMedian(CiIsland I, Vector2 min, Vector2 max)
        {
            bool was = msSolved; msSolved = true; int n = 0, on = 0;
            if (I.p == null) { for (int q = 0; q + 2 < I.rimTri.Length; q += 3) { var g = (I.rim[I.rimTri[q]] + I.rim[I.rimTri[q + 1]] + I.rim[I.rimTri[q + 2]]) / 3f; n++; if (MsStripAt(new Vector2(g.x, g.z), g.y)) on++; } msSolved = was; return on * 2 > n; }
            foreach (var p in I.p) { var q = new Vector2(p.x, p.z); var m = Vector2.Lerp(q, 0.5f * (I.lo + I.hi), 0.2f); if (m.x < min.x || m.x > max.x || m.y < min.y || m.y > max.y) continue; n++; if (MsStripAt(m, p.y)) on++; }
            msSolved = was; return on * 3 > n && on > 0;
        }

        // ------------------------------------------------------------------ one piece of land
        static List<long> CiFine(CityMap map, Trims trims, Vector2 a, Vector2 b)
        {
            var res = new List<long>(); float pad = CiTipM + 3f; int ox = Mathf.FloorToInt((a.x - pad) / CiCell), oz = Mathf.FloorToInt((a.y - pad) / CiCell), N = Mathf.CeilToInt((Mathf.Max(b.x - a.x, b.y - a.y) + 2f * pad) / CiCell); var lo = new Vector2(ox, oz) * CiCell; var road = new bool[N * N]; if (CiRaster(map, trims, road, N, ox, oz, CiCell) == 0) return res;
            var toRoad = CiDist(road, N); float r = CiNoseM / CiCell; var comp = new int[N * N]; int cid = 0; int i0 = Mathf.FloorToInt((a.x - lo.x) / CiCell), i1 = Mathf.CeilToInt((b.x - lo.x) / CiCell), j0 = Mathf.FloorToInt((a.y - lo.y) / CiCell), j1 = Mathf.CeilToInt((b.y - lo.y) / CiCell);
            long Key(List<int> l, int kind) { int lowI = int.MaxValue, lowJ = 0; foreach (int k in l) { int i = k % N + ox, j = k / N + oz; if (i < lowI || (i == lowI && j < lowJ)) { lowI = i; lowJ = j; } } return ((long)lowI << 33) ^ ((long)(uint)lowJ << 1) ^ kind; }
            var cores = new List<List<int>>();
            for (int j = j0; j < j1; j++) for (int i = i0; i < i1; i++)
            {
                int s = j * N + i; if (toRoad[s] < r || comp[s] != 0) continue; cid++; var core = CiFlood(s, N, comp, cid, k => toRoad[k] >= r, (int)(CiMaxM2 / (CiCell * CiCell)), float.MaxValue, null); if (core == null) continue; cores.Add(core);
            }
            // what has no room for an island anywhere: a blade between two lanes
            var c2 = new int[N * N]; int rid = 0;
            for (int j = j0; j < j1; j++) for (int i = i0; i < i1; i++)
            {
                int s = j * N + i; if (road[s] || c2[s] != 0) continue; rid++; var raw = CiFlood(s, N, c2, rid, k => !road[k], (int)(CiSliverM2 / (CiCell * CiCell)), float.MaxValue, null); if (raw == null || raw.Count < 3) continue; bool wide = false; foreach (int k in raw) if (toRoad[k] >= r) { wide = true; break; } if (wide || NpOwn(raw, N, lo)) continue;
                long key = Key(raw, 1); if (!ciDone.ContainsKey(key)) ciDone[key] = CiBlade(map, raw, N, lo); if (ciDone[key] != null) res.Add(key);
            }
            foreach (var core in cores) { if (NpOwn(core, N, lo)) continue; long key = Key(core, 0); if (!ciDone.ContainsKey(key)) ciDone[key] = CiMake(map, core, road, toRoad, N, lo); if (ciDone[key] != null) res.Add(key); }
            return res;
        }
        static bool CiOnTrack(Vector2 p, float by) { foreach (var (a, b) in ciTracks) { var ab = b - a; float u = Mathf.Clamp01(Vector2.Dot(p - a, ab) / Mathf.Max(1e-6f, ab.sqrMagnitude)); if ((p - a - ab * u).sqrMagnitude < by * by) return true; } return false; }
        static CiIsland CiBlade(CityMap map, List<int> raw, int N, Vector2 lo)
        {
            var set = new bool[N * N]; foreach (int k in raw) set[k] = true; var p0 = new Vector2(lo.x + (raw[0] % N + 0.5f) * CiCell, lo.y + (raw[0] / N + 0.5f) * CiCell); if (CiOnTrack(p0, 4f)) return null;
            var ring = CiContour(CiDist(set, N), 0.5f / CiCell, N, lo); if (ring == null) return null; ring = CiThin(ring, 0.06f); var t = new List<int>(); var I = new CiIsland { rim = CiLevel(ring, 0f), edge = CiOwner(map, ring) }; if (I.rim == null || I.edge < 0 || !CiEars(ring, t)) { if (MsTrace != null) MsTrace($"blade at {p0} not made: rim {I.rim != null} edge {I.edge} points {ring.Count}"); return null; } I.rimTri = t.ToArray(); CiBox(I); if (MsTrace != null) MsTrace(string.Format(System.Globalization.CultureInfo.InvariantCulture, "island ({0:0.0},{1:0.0}) {2:0.0} m2 : a blade, paved", p0.x, p0.y, raw.Count * CiCell * CiCell)); return I;
        }
        /// <summary>The pavement round the island: from its rim in under the kerb, the land's own polygon with the island cut out (a sheet right across
        /// would cut through the kerb where the ground is not flat).</summary>
        static void CiBand(CiIsland I)
        {
            int n = I.p.Length, m = I.rim.Length; var inner = new Vector3[n];
            for (int k = 0; k < n; k++)
            {
                Vector3 a = I.p[(k + n - 1) % n], b = I.p[k], c = I.p[(k + 1) % n]; Vector2 u = new Vector2(b.x - a.x, b.z - a.z).normalized, v = new Vector2(c.x - b.x, c.z - b.z).normalized; var w = new Vector2(-u.y - v.y, u.x + v.x); float l = w.magnitude; w = l < 0.2f ? new Vector2(-v.y, v.x) : w / l; inner[k] = b + new Vector3(w.x, 0f, w.y) * 0.12f;
            }
            int bi = 0, bj = 0; float best = float.MaxValue; for (int i = 0; i < m; i++) for (int j = 0; j < n; j++) { float d = new Vector2(I.rim[i].x - inner[j].x, I.rim[i].z - inner[j].z).sqrMagnitude; if (d < best) { best = d; bi = i; bj = j; } }
            var ring = new List<Vector3>(n + m + 2); for (int i = 0; i <= m; i++) ring.Add(I.rim[(bi + i) % m]); for (int j = 0; j <= n; j++) ring.Add(inner[(bj + n - j) % n]);
            var flat = new List<Vector2>(ring.Count); foreach (var q in ring) flat.Add(new Vector2(q.x, q.z)); var t = new List<int>(); if (!CiEars(flat, t)) return; I.band = ring.ToArray(); I.bandTri = t.ToArray();
        }
        static void CiBox(CiIsland I) { I.lo = I.hi = new Vector2(I.rim[0].x, I.rim[0].z); foreach (var p in I.rim) { I.lo = Vector2.Min(I.lo, new Vector2(p.x, p.z)); I.hi = Vector2.Max(I.hi, new Vector2(p.x, p.z)); } }
        /// <summary>The road whose pavement goes on in the island's points: a street before a turning lane.</summary>
        static int CiOwner(CityMap map, List<Vector2> ring) { int best = -1; foreach (var q in ring) { MsNear(q.x, q.y, q.x, q.y); foreach (int i in msCand) { int o = msPieces[i].own; if (o < 0 || o == best) continue; if (best < 0 || (map.edges[best].link && !map.edges[o].link) || (map.edges[best].link == map.edges[o].link && o < best)) best = o; } } return best; }
        /// <summary>The share of the outline that lies beside kerbed streets.</summary>
        static float CiKerbShare(CityMap map, List<Vector2> ring)
        {
            int n = ring.Count; float all = 0f, kerb = 0f;
            for (int i = 0; i < n; i++)
            {
                var a = ring[i]; var b = ring[(i + 1) % n]; float L = (b - a).magnitude; if (L < 1e-3f) continue; var o = new Vector2(b.y - a.y, a.x - b.x) / L; int steps = Mathf.Max(1, Mathf.CeilToInt(L / 2f));
                for (int s = 0; s < steps; s++)
                {
                    var q = Vector2.Lerp(a, b, (s + 0.5f) / steps) + o * 0.6f; MsNear(q.x, q.y, q.x, q.y); all += L / steps; bool k = false;
                    foreach (int id in msCand) { var p = msPieces[id]; bool on = true; for (int c = 0; c < p.n && on; c++) { var u = MsCorner(p, c); var v = MsCorner(p, (c + 1) % p.n); on = (v.x - u.x) * (q.y - u.z) - (q.x - u.x) * (v.z - u.z) >= -0.02f; } if (!on) continue; if (p.own >= 0) k |= CurbClassOf(map, map.edges[p.own]) != CurbNone; else foreach (int ai in map.nodeEdges[-1 - p.own]) k |= CurbClassOf(map, map.edges[ai]) != CurbNone; if (k) break; }
                    if (k) kerb += L / steps;
                }
            }
            return all > 0f ? kerb / all : 0f;
        }
        /// <summary>The cells joined to the seed; null when they reach the window's rim or are too many.</summary>
        static List<int> CiFlood(int seed, int N, int[] comp, int id, System.Func<int, bool> ok, int max, float reach, List<int> from)
        {
            var l = new List<int>(); var way = reach < float.MaxValue ? new Dictionary<int, float>() : null; if (from != null) { l.AddRange(from); foreach (int k in from) if (way != null) way[k] = 0f; } else { l.Add(seed); comp[seed] = id; if (way != null) way[seed] = 0f; }
            bool bad = false;
            for (int h = 0; h < l.Count; h++)
            {
                int k = l[h], i = k % N, j = k / N; if (i == 0 || j == 0 || i == N - 1 || j == N - 1) { bad = true; continue; } float w = way != null ? way[k] + CiCell : 0f; if (w > reach) continue;
                for (int d = 0; d < 4; d++) { int m = d == 0 ? k - 1 : d == 1 ? k + 1 : d == 2 ? k - N : k + N; if (comp[m] == id || !ok(m)) continue; comp[m] = id; if (way != null) way[m] = w; l.Add(m); }
                if (l.Count > max) { bad = true; if (from == null) max = int.MaxValue; else break; }
            }
            return bad ? null : l;
        }
        /// <summary>Every cell's distance (in cells, middle to middle) to the nearest set cell: exact, two passes of parabolas.</summary>
        static float[] CiDist(bool[] set, int N)
        {
            var f = new float[N * N]; const float Far = 1e9f; for (int k = 0; k < f.Length; k++) f[k] = set[k] ? 0f : Far; var v = new int[N]; var z = new float[N + 1]; var g = new float[N];
            for (int pass = 0; pass < 2; pass++)
                for (int line = 0; line < N; line++)
                {
                    int b = pass == 0 ? line : line * N, st = pass == 0 ? N : 1; int n = -1;
                    for (int q = 0; q < N; q++)
                    {
                        float fq = f[b + q * st]; if (fq >= Far) continue; float s = float.MinValue;
                        while (n >= 0) { float fv = f[b + v[n] * st]; s = ((fq + (float)q * q) - (fv + (float)v[n] * v[n])) / (2f * (q - v[n])); if (s > z[n]) break; n--; }
                        n++; v[n] = q; z[n] = n == 0 ? float.MinValue : s;
                    }
                    if (n < 0) continue; int m = 0; for (int q = 0; q < N; q++) { while (m < n && z[m + 1] < q) m++; float d = q - v[m]; g[q] = d * d + f[b + v[m] * st]; } for (int q = 0; q < N; q++) f[b + q * st] = g[q];
                }
            for (int k = 0; k < f.Length; k++) f[k] = Mathf.Sqrt(f[k]); return f;
        }

        static CiIsland CiMake(CityMap map, List<int> core, bool[] road, float[] toRoad, int N, Vector2 lo, bool listed = false)
        {
            float a2 = CiCell * CiCell; if (core.Count * a2 < 0.3f) return null; float r = CiNoseM / CiCell; var set = new bool[N * N]; foreach (int k in core) set[k] = true; var toCore = CiDist(set, N); Vector2 Mid(int k) => new Vector2(lo.x + (k % N + 0.5f) * CiCell, lo.y + (k / N + 0.5f) * CiCell);
            var ring = CiContour(toCore, r - 0.25f, N, lo); if (ring == null || ring.Count < 6) return null; var fair = CiFairOn ? CiFair(ring) : null; if (fair != null && !CiEars(fair, new List<int>())) fair = null; if (fair == null) CiRaw++; ring = fair ?? CiThin(ring, 0.05f); float area = CiArea(ring); if (area > CiMaxM2) return null; if (area < CiMinM2) return CiBlade(map, CiLand(core, road, N), N, lo);   // (too small to raise: AASHTO's least island)
            string Why(string s) { if (MsTrace != null) MsTrace(string.Format(System.Globalization.CultureInfo.InvariantCulture, "island ({0:0.0},{1:0.0}) {2:0} m2 : {3}", ring[0].x, ring[0].y, area, s)); return s; }
            // not an island: a block with a house on it, a car park, a railway's bed, land between roads without kerbs
            for (int h = 0; h < core.Count; h += 23) { var q = Mid(core[h]); if (CiOnTrack(q, 4f) || (LotsOn && LotPavementAt(map, q) >= 0) || map.AnyFootprintNear(q, 1.5f)) { Why("a track, a car park or a house"); return null; } } byte np = listed ? NpIsland : NpFor(core, N, lo); if (np == NpPave) { NpPaved++; return CiBlade(map, CiLand(core, road, N), N, lo); } float ks = np == NpIsland ? 1f : CiKerbShare(map, ring); if (np == NpIsland && !listed) NpIslands++; if (ks < CiKerbed) { Why($"kerbed streets round {ks:0.00} of it"); return null; }
            // the land it stands in, out into the points; and a hand's breadth over the pavement round it
            var comp = new int[N * N]; foreach (int k in core) comp[k] = 1; var raw = CiFlood(-1, N, comp, 1, k => !road[k], core.Count + (int)((40f + 0.6f * area) / a2), CiTipM, core);
            if (raw == null)
            {
                // (ROADSALL, n1403) the land runs on through a crack: the points alone - land too narrow for an island, clear of any other wide piece - so
                // the pavement still reaches from the island's nose to where the lanes meet (it ended a metre past the kerb and left a blade of grass)
                var wide = new bool[N * N]; for (int k = 0; k < wide.Length; k++) wide[k] = toRoad[k] >= r && toCore[k] > 0f; var toWide = CiDist(wide, N); System.Array.Clear(comp, 0, comp.Length); foreach (int k in core) comp[k] = 1;
                raw = CiFlood(-1, N, comp, 1, k => !road[k] && toRoad[k] < r && toWide[k] > r + 1.5f, core.Count + (int)((40f + 0.6f * area) / a2), CiTipM, core); if (raw != null) CiPoints++;
            }
            if (raw == null) { raw = new List<int>(); for (int k = 0; k < toCore.Length; k++) if (toCore[k] <= r + 1.5f && !road[k]) raw.Add(k); }
            System.Array.Clear(set, 0, set.Length); foreach (int k in raw) set[k] = true; foreach (int k in core) set[k] = true; var rimRing = CiContour(CiDist(set, N), CiRimM / CiCell, N, lo); if (rimRing == null) return null; rimRing = CiThin(rimRing, 0.08f);
            var I = new CiIsland { area = area, edge = CiOwner(map, rimRing), top = (byte)(area < CiConcreteM2 ? MedianTopConcrete : MedianTopGrass) };
            I.p = CiLevel(ring, 0.35f); I.rim = CiLevel(rimRing, 0f); if (I.p == null || I.rim == null || I.edge < 0) return null; var t = new List<int>(); if (!CiEars(ring, t)) return null; I.tri = t.ToArray(); t.Clear(); if (!CiEars(rimRing, t)) return null; I.rimTri = t.ToArray(); CiBand(I); CiBox(I); Why("laid"); return I;
        }
        /// <summary>All the land round these cells.</summary>
        static List<int> CiLand(List<int> core, bool[] road, int N) { var comp = new int[N * N]; foreach (int k in core) comp[k] = 1; return CiFlood(-1, N, comp, 1, k => !road[k], core.Count + (int)(CiSliverM2 / (CiCell * CiCell)), CiTipM, core) ?? core; }

        /// <summary>The line on which the field is <paramref name="iso"/> round the cell, anticlockwise.</summary>
        static List<Vector2> CiContour(float[] f, float iso, int N, Vector2 lo)
        {
            // the crossings, each on an edge between two cell middles: (cell, right) or (cell, up)
            var next = new Dictionary<int, int>(); Vector2 P(int id) { int k = id >> 1; int i = k % N, j = k / N; float a = f[k], b = f[(id & 1) == 0 ? k + 1 : k + N]; float t = Mathf.Clamp01((iso - a) / (b - a)); return new Vector2(lo.x + (i + 0.5f + ((id & 1) == 0 ? t : 0f)) * CiCell, lo.y + (j + 0.5f + ((id & 1) == 1 ? t : 0f)) * CiCell); }
            for (int j = 0; j + 1 < N; j++) for (int i = 0; i + 1 < N; i++)
            {
                int k = j * N + i; int m = (f[k] < iso ? 1 : 0) | (f[k + 1] < iso ? 2 : 0) | (f[k + N + 1] < iso ? 4 : 0) | (f[k + N] < iso ? 8 : 0); if (m == 0 || m == 15) continue;
                int B = k << 1, R = ((k + 1) << 1) | 1, Tp = (k + N) << 1, L = (k << 1) | 1;   // bottom, right, top, left; the inside on the left hand of a line from.. to
                void S(int from, int to) { next[from] = to; }
                switch (m)
                {
                    case 1: S(B, L); break; case 2: S(R, B); break; case 3: S(R, L); break; case 4: S(Tp, R); break; case 5: S(B, R); S(Tp, L); break; case 6: S(Tp, B); break; case 7: S(Tp, L); break;
                    case 8: S(L, Tp); break; case 9: S(B, Tp); break; case 10: S(L, B); S(R, Tp); break; case 11: S(R, Tp); break; case 12: S(L, R); break; case 13: S(B, R); break; case 14: S(L, B); break;
                }
            }
            // the outermost one: the largest
            List<Vector2> best = null; float bestA = 0f; var seen = new HashSet<int>();
            foreach (int s in next.Keys)
            {
                if (seen.Contains(s)) continue; var l = new List<Vector2>(); int c = s; bool shut = false; while (seen.Add(c)) { l.Add(P(c)); if (!next.TryGetValue(c, out c)) break; if (c == s) { shut = true; break; } }
                if (!shut || l.Count < 4) continue; float a = CiArea(l); if (a > bestA) { bestA = a; best = l; }
            }
            return best;
        }
        static float CiArea(List<Vector2> p) { float a = 0f; for (int i = 0; i < p.Count; i++) a += Cross2(p[i], p[(i + 1) % p.Count]); return 0.5f * a; }

        /// <summary>The same line with only the points it needs (none closer than a hand to its neighbour).</summary>
        static List<Vector2> CiThin(List<Vector2> p, float tol)
        {
            // the raster's own ripple first, then the points a chord stands in for
            int n = p.Count; for (int pass = 0; pass < 3; pass++) { var q = new List<Vector2>(n); for (int i = 0; i < n; i++) q.Add(0.25f * p[(i + n - 1) % n] + 0.5f * p[i] + 0.25f * p[(i + 1) % n]); p = q; }
            int far = 0; for (int i = 1; i < n; i++) if ((p[i] - p[0]).sqrMagnitude > (p[far] - p[0]).sqrMagnitude) far = i; var keep = new bool[n]; keep[0] = keep[far] = true; var st = new Stack<(int, int)>(); st.Push((0, far)); st.Push((far, n));
            while (st.Count > 0) { var (a, b) = st.Pop(); Vector2 A = p[a], B = p[b % n]; var ab = B - A; float L = ab.magnitude, w = 0f; int at = -1; for (int i = a + 1; i < b; i++) { float d = L > 1e-4f ? Mathf.Abs(Cross2(ab, p[i] - A)) / L : (p[i] - A).magnitude; if (d > w) { w = d; at = i; } } if (at < 0 || (w <= tol && L < 9f)) continue; if (w <= tol) at = (a + b) / 2; keep[at] = true; st.Push((a, at)); st.Push((at, b)); }
            var res = new List<Vector2>(); for (int i = 0; i < n; i++) if (keep[i] && (res.Count == 0 || (res[res.Count - 1] - p[i]).magnitude > 0.12f)) res.Add(p[i]); while (res.Count > 3 && (res[0] - res[res.Count - 1]).magnitude < 0.12f) res.RemoveAt(res.Count - 1); return res;
        }

        /// <summary>The line at the height of the pavement beside it.</summary>
        static Vector3[] CiLevel(List<Vector2> p, float outBy)
        {
            int n = p.Count; var y = new float[n]; bool any = false;
            for (int i = 0; i < n; i++)
            {
                var t = (p[(i + 1) % n] - p[(i + n - 1) % n]).normalized; var o = new Vector2(t.y, -t.x); y[i] = float.NaN;
                for (float d = outBy; d <= outBy + 1.3f && float.IsNaN(y[i]); d += 0.3f) y[i] = CiRoadY(p[i] + o * d); any |= !float.IsNaN(y[i]);
            }
            if (!any) return null;
            for (int i = 0; i < n; i++)
            {
                if (!float.IsNaN(y[i])) continue; int a = 1, b = 1; while (float.IsNaN(y[(i + n - a) % n])) a++; while (float.IsNaN(y[(i + b) % n])) b++; float ya = y[(i + n - a) % n], yb = y[(i + b) % n]; for (int k = 0; k < b; k++) y[(i + k) % n] = Mathf.Lerp(ya, yb, (a + k) / (float)(a + b));
            }
            var res = new Vector3[n]; for (int i = 0; i < n; i++) res[i] = new Vector3(p[i].x, y[i], p[i].y); return res;
        }
        static float CiRoadY(Vector2 q, float tol = 0f)
        {
            MsNear(q.x - tol, q.y - tol, q.x + tol, q.y + tol); float best = float.NaN;
            foreach (int i in msCand)
            {
                var p = msPieces[i]; bool on = true; for (int k = 0; k < p.n && on; k++) { var a = MsCorner(p, k); var b = MsCorner(p, (k + 1) % p.n); float ex = b.x - a.x, ez = b.z - a.z; on = ex * (q.y - a.z) - (q.x - a.x) * ez >= (tol > 0f ? -tol * Mathf.Sqrt(ex * ex + ez * ez) : -1e-3f); } if (!on) continue;
                Vector3 A = p.a, B = p.b, C = p.c; if (p.n == 4 && MsArea(p.a, p.c, new Vector3(q.x, 0f, q.y)) > 0f) { B = p.c; C = p.d; } float det = (B.x - A.x) * (C.z - A.z) - (C.x - A.x) * (B.z - A.z); if (Mathf.Abs(det) < 1e-6f) continue;
                float u = ((q.x - A.x) * (C.z - A.z) - (C.x - A.x) * (q.y - A.z)) / det, v = ((B.x - A.x) * (q.y - A.z) - (q.x - A.x) * (B.z - A.z)) / det; float y = A.y + u * (B.y - A.y) + v * (C.y - A.y); if (float.IsNaN(best) || y > best) best = y;
            }
            return best;
        }

        /// <summary>Ear clipping of an anticlockwise outline.</summary>
        static bool CiEars(List<Vector2> p, List<int> t)
        {
            var id = new List<int>(p.Count); for (int i = 0; i < p.Count; i++) id.Add(i); int guard = 0;
            while (id.Count > 3 && guard++ < 4 * p.Count)
            {
                int best = -1; float bestQ = -1f;
                for (int i = 0; i < id.Count; i++)
                {
                    int a = id[(i + id.Count - 1) % id.Count], b = id[i], c = id[(i + 1) % id.Count]; float ar = Cross2(p[b] - p[a], p[c] - p[a]); if (ar < 1e-6f) { if (ar > -1e-6f) { best = i; bestQ = 9f; break; } continue; } bool clear = true;
                    foreach (int k in id) { if (k == a || k == b || k == c) continue; var q = p[k]; if (q == p[a] || q == p[b] || q == p[c]) continue; if (Cross2(p[b] - p[a], q - p[a]) >= 0f && Cross2(p[c] - p[b], q - p[b]) >= 0f && Cross2(p[a] - p[c], q - p[c]) >= 0f) { clear = false; break; } }
                    if (!clear) continue; float per = (p[b] - p[a]).sqrMagnitude + (p[c] - p[b]).sqrMagnitude + (p[a] - p[c]).sqrMagnitude, ql = ar / per; if (ql > bestQ) { bestQ = ql; best = i; }
                }
                if (best < 0) return false; if (bestQ < 9f) { t.Add(id[(best + id.Count - 1) % id.Count]); t.Add(id[best]); t.Add(id[(best + 1) % id.Count]); } id.RemoveAt(best);
            }
            if (id.Count == 3) { t.Add(id[0]); t.Add(id[1]); t.Add(id[2]); } return t.Count > 0;
        }

        // ------------------------------------------------------------------ what lies on the asphalt
        public static int CiSwept; public static float CiSweptM2; public static readonly Dictionary<string, (int n, float m2)> CiSweptBy = new Dictionary<string, (int, float)>(); public static System.Action<string, Vector3, float> CiSweepTrace;
        const float CiFlushM = 0.09f, CiUnderM = 0.12f, CiHidM = 0.008f;
        /// <summary>The last word on the ground's sheets: a triangle of grass, walk or paving that lies WHOLLY on drawn pavement, flush with it, goes.
        /// The asphalt under it is whole; what shows there is another builder's outline that ran past the road's (a verge folded over a bend, a corner's
        /// ground laid to a chord). What stands on the pavement on purpose (a refuge island) is a kerb high and stays; so does what hangs over the edge.</summary>
        static void CiSweep(CityMap map, Trims trims, Vector3 o, Vector2 min, Vector2 max)
        {
            var clock = System.Diagnostics.Stopwatch.StartNew(); MsGather(map, trims, min - Vector2.one * 6f, max + Vector2.one * 6f);
            void One(Bucket bk, string name, bool stubs)
            {
                if (bk == null || bk.v.Count == 0) return; List(bk, bk.t, name, stubs); if (bk.tn != null) List(bk, bk.tn, name, stubs);
            }
            float top = 0f;   // (how far it shows: what lies wholly under the asphalt, the ground's own sheet below a road, stays)
            void List(Bucket bk, List<int> tl, string name, bool stubs)
            {
                int w = 0;
                for (int k = 0; k + 2 < tl.Count; k += 3)
                {
                    Vector3 a = bk.v[tl[k]] + o, b = bk.v[tl[k + 1]] + o, c = bk.v[tl[k + 2]] + o; float ar = Mathf.Abs(MsArea(a, b, c)) * 0.5f;
                    if (SpGen8On && SpOnIsland((a + b + c) / 3f)) { tl[w++] = tl[k]; tl[w++] = tl[k + 1]; tl[w++] = tl[k + 2]; continue; }   // (ROADSALL)
                    if (stubs && ciNow.Count > 0 && ByIsland((a + b + c) / 3f) && Stub(a) && Stub(b) && Stub(c)) { CiSwept++; CiSweptBy.TryGetValue("by an island", out var q0); CiSweptBy["by an island"] = (q0.n + 1, q0.m2 + ar); continue; }
                    top = float.MinValue; if (ar > 1e-3f && Flush((a + b + c) / 3f) && Flush(a) && Flush(b) && Flush(c) && Flush(0.5f * (a + b)) && Flush(0.5f * (b + c)) && Flush(0.5f * (c + a)) && top > -CiHidM)
                    { CiSwept++; CiSweptM2 += ar; CiSweptBy.TryGetValue(name, out var q); CiSweptBy[name] = (q.n + 1, q.m2 + ar); CiSweepTrace?.Invoke(name, (a + b + c) / 3f, ar); continue; }
                    tl[w++] = tl[k]; tl[w++] = tl[k + 1]; tl[w++] = tl[k + 2];
                }
                if (w < tl.Count) tl.RemoveRange(w, tl.Count - w);
            }
            bool Flush(Vector3 p) { float y = CiRoadY(new Vector2(p.x, p.z), 0.04f); if (float.IsNaN(y)) return false; top = Mathf.Max(top, p.y - y); return p.y - y < CiFlushM && p.y - y > -CiUnderM; }
            // a kerb or a walk standing on the pavement right beside an island: the rest of the corner it replaces
            bool Stub(Vector3 p) { float y = CiRoadY(new Vector2(p.x, p.z), 0.04f); return !float.IsNaN(y) && p.y - y < 0.3f && p.y - y > -0.3f; }
            bool ByIsland(Vector3 p)
            {
                foreach (var I in ciNow)
                {
                    if (I.p == null || p.x < I.lo.x - 1f || p.x > I.hi.x + 1f || p.z < I.lo.y - 1f || p.z > I.hi.y + 1f) continue;
                    for (int i = 0; i < I.p.Length; i++) { Vector3 a = I.p[i], b = I.p[(i + 1) % I.p.Length]; if (PcSeg(new Vector2(p.x, p.z), new Vector2(a.x, a.z), new Vector2(b.x, b.z)) < 1.5f) return true; }
                }
                return false;
            }
            foreach (var s in new[] { Slot.Ground, Slot.Pavement, Slot.Sidewalk, Slot.MedianBed, Slot.WalkPaver }) { if (s == Slot.Pavement && SurveyLotsOn) continue; One(buckets[(int)s], s.ToString(), s == Slot.Sidewalk || s == Slot.WalkPaver); }
            One(bankBucket, "bank", false); One(kerbBucket, "kerb", true); CiMs += clock.Elapsed.TotalMilliseconds;
        }

        // ------------------------------------------------------------------ laid
        /// <summary>What the other builders laid there goes (with the medians' strips: MedianSolids).</summary>
        static void CiMasks()
        {
            foreach (var I in ciNow) for (int q = 0; q + 2 < I.rimTri.Length; q += 3) { Vector3 dn = Vector3.down * RoadsideRules.EdgeDropM; MsMask3(I.rim[I.rimTri[q]] + dn, I.rim[I.rimTri[q + 1]] + dn, I.rim[I.rimTri[q + 2]] + dn); }
        }
        static void CiLay(CityMap map, Trims trims, Vector3 o, Vector2 min, Vector2 max)
        {
            bool Mine(Vector3 p) => p.x >= min.x && p.x < max.x && p.z >= min.y && p.z < max.y; msIsl.Clear(); msIslAt.Clear();
            foreach (var I in ciNow)
            {
                var sheet = buckets[(int)SlotOf(JunctionProfile, SurfaceOf(map.edges[I.edge], false))]; Vector3 dn = Vector3.down * MsDrop;
                var sv = I.band ?? I.rim; var si = I.bandTri ?? I.rimTri; for (int q = 0; q + 2 < si.Length; q += 3) { Vector3 a = sv[si[q]], b = sv[si[q + 1]], c = sv[si[q + 2]]; if (Mine((a + b + c) / 3f)) MsSheet(OneAsphaltOn ? buckets[(int)SlotOf(JunctionProfile, SgOr(map, trims, map.edges[I.edge], (a + b + c) / 3f, SurfaceOf(map.edges[I.edge], false)))] : sheet, o, a + dn, b + dn, c + dn, 0f, 0f); }
                if (I.p == null) { if (Mine(I.rim[0])) CiPaved++; continue; }
                int n = I.p.Length; var p1 = new Vector3[n]; var p2 = new Vector3[n]; float s = 0f; var tb = MedianTopBucket(I.top); if (Mine(0.5f * (I.p[0] + I.p[n / 2]))) { CiCount++; CiAreaM2 += I.area; }
                for (int k = 0; k < n; k++)
                {
                    Vector3 a = I.p[(k + n - 1) % n], b = I.p[k], c = I.p[(k + 1) % n]; Vector2 u = new Vector2(b.x - a.x, b.z - a.z).normalized, v = new Vector2(c.x - b.x, c.z - b.z).normalized; var w = new Vector2(-u.y - v.y, u.x + v.x); float l = w.magnitude; w = l < 0.2f ? new Vector2(-v.y, v.x) : w / l / Mathf.Max(0.6f, Vector2.Dot(w / l, new Vector2(-v.y, v.x)));
                    p1[k] = b + new Vector3(w.x * CurbFaceOut, CurbFaceH, w.y * CurbFaceOut); p2[k] = b + new Vector3(w.x * CurbNoseOut, CurbH, w.y * CurbNoseOut);
                }
                for (int k = 0; k < n; k++) { int m = (k + 1) % n; float L = Vector3.Distance(I.p[k], I.p[m]); Vector3 f = Vector3.down * 0.06f; if (Mine(0.5f * (I.p[k] + I.p[m]))) { MsKerb(I.p[k] + f, p1[k], p2[k], I.p[m] + f, p1[m], p2[m], s / WalkTexM, (s + L) / WalkTexM, o); CiTris += 4; } s += L; }
                for (int q = 0; q + 2 < I.tri.Length; q += 3) { Vector3 a = p2[I.tri[q]], b = p2[I.tri[q + 1]], c = p2[I.tri[q + 2]]; if (!Mine((a + b + c) / 3f) || MsArea(a, b, c) < 1e-4f) continue; tb.Tri(a - o, b - o, c - o, MedianTopUV(I.top, a.x, a.z), MedianTopUV(I.top, b.x, b.z), MedianTopUV(I.top, c.x, c.z)); CiTris++; }
            }
        }
    }
}
