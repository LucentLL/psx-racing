using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.City
{
    // ======================================================================
    //  THE MEDIAN RUNS ON TO THE CROSSWALK (MEDIANS-143; North Tryon Street at Atando Avenue, the owner's slide 20 of 12-22). A divided street's
    //  two halves join in the map some way before the junction, and from that node on the street is one two-way line: the raised median ended
    //  twelve metres before the node, and the last 40 to 60 metres had a double yellow line. In the photo the median narrows to a strip of
    //  concrete beside the left-turn lane and runs on to the crosswalk. Each strip here was seen in NC OneMap's photo.
    //  A strip starts inside the median's own end, follows the middle between the halves to the node and the street's middle line from there,
    //  and stops before the junction. It lies ON the pavement (nothing is cut); the yellow lines stand off it, one on either side.
    //  PSX_CITY_APPSTRIP=1 on.
    // ======================================================================
    public static partial class CityMeshes
    {
        public static bool AppStripOn = System.Environment.GetEnvironmentVariable("PSX_CITY_APPSTRIP") == "1";
        /// <summary>node where the halves join, the two-way edges from it to the junction, the strip's width, how far before the junction's node it ends.</summary>
        const string AsData =
            "";
        sealed class AsStrip { public int node, ti, to; public int[] way; public float w, back; public List<Vector2> p = new List<Vector2>(); public List<float> y = new List<float>(); public Vector2 lo, hi; }
        static CityMap asMap; static bool asBusy; static readonly List<AsStrip> asAll = new List<AsStrip>(); static readonly Dictionary<int, List<AsStrip>> asOf = new Dictionary<int, List<AsStrip>>();
        const float AsStartM = 14.5f, AsLineOut = 0.22f;
        static void AsSolve(CityMap map, Trims trims)
        {
            if (ReferenceEquals(asMap, map)) return; asMap = map; asBusy = true; try { AsSolve2(map, trims); } finally { asBusy = false; }
        }
        static void AsSolve2(CityMap map, Trims trims)
        {
            asAll.Clear(); asOf.Clear(); if (!AppStripOn) return; var inv = System.Globalization.CultureInfo.InvariantCulture;
            string t = AsData;
#if UNITY_EDITOR
            string f = System.Environment.GetEnvironmentVariable("PSX_APPSTRIP_FILE"); if (!string.IsNullOrEmpty(f)) t = System.IO.File.ReadAllText(f);
#endif
            foreach (var row in t.Split('\n', ';'))
            {
                var q = row.Trim().Split(' '); if (q.Length < 4 || q[0].StartsWith("#")) continue; var S = new AsStrip { node = int.Parse(q[0], inv), w = float.Parse(q[2], inv), back = float.Parse(q[3], inv), ti = -1, to = -1 };
                var w = q[1].Split(','); S.way = new int[w.Length]; bool ok = S.node < map.nodes.Length; for (int i = 0; i < w.Length; i++) { S.way[i] = int.Parse(w[i], inv); ok &= S.way[i] < map.edges.Length; }
                if (!ok) continue; var e0 = map.edges[S.way[0]]; if (e0.oneway || (e0.a != S.node && e0.b != S.node)) { Debug.LogWarning($"[Medians] approach strip at node {S.node}: the map changed, left out"); continue; }
                foreach (int i in map.nodeEdges[S.node]) { var o = map.edges[i]; if (!o.oneway || o.link || o.name != e0.name) continue; if (o.b == S.node) S.ti = i; else if (o.a == S.node) S.to = i; }
                AsLine(map, trims, S); if (S.p.Count < 4) continue; asAll.Add(S); foreach (int i in S.way) AsAt(i, S); if (S.ti >= 0) AsAt(S.ti, S); if (S.to >= 0) AsAt(S.to, S);
            }
            if (asAll.Count > 0) Debug.Log($"[Medians] {asAll.Count} approach strips"); AsSeams(map);
        }
        static void AsAt(int e, AsStrip S) { if (!asOf.TryGetValue(e, out var l)) asOf[e] = l = new List<AsStrip>(); l.Add(S); }
        /// <summary>The strip's middle line, a point a metre.</summary>
        static void AsLine(CityMap map, Trims trims, AsStrip S)
        {
            var raw = new List<Vector3>();
            if (S.ti >= 0 && S.to >= 0)
            {
                var A = map.edges[S.ti]; var B = map.edges[S.to];
                for (float d = AsStartM; d > 0.75f; d -= 0.5f)
                {
                    if (d > A.length - 1f || d > B.length - 1f) continue; Vector3 a = SectionAt(map, trims, A, A.length - d, false).Edge(1), b = SectionAt(map, trims, B, d, false).Edge(1); raw.Add(0.5f * (a + b));
                }
            }
            int at = S.node; float left = -S.back; foreach (int i in S.way) left += map.edges[i].length;
            foreach (int i in S.way)
            {
                var e = map.edges[i]; bool fwd = e.a == at; at = fwd ? e.b : e.a; var lay = LineModel.LayoutOf(e);
                for (float d = 0.5f; d < e.length && left - d > 0f; d += 0.5f)
                {
                    float s = fwd ? d : e.length - d; LineModel.LinesAt(e, s, asLines); float lo = float.MaxValue, hi = float.MinValue; foreach (var ln in asLines) if (lay.kind[ln.k] == LineModel.KYellow || lay.kind[ln.k] == LineModel.KYellowDash) { lo = Mathf.Min(lo, ln.lat); hi = Mathf.Max(hi, ln.lat); }
                    if (lo > hi) continue; float m = 0.5f * (lo + hi); var c = SectionAt(map, trims, e, s, false); var P = e.PointAt(s) + c.right * m; float w = Vector2.Dot(new Vector2(c.R.x - c.L.x, c.R.z - c.L.z), c.right), x = Vector2.Dot(P - new Vector2(c.L.x, c.L.z), c.right);
                    raw.Add(new Vector3(P.x, Mathf.Lerp(c.L.y, c.R.y, Mathf.Clamp01(x / Mathf.Max(0.1f, w))), P.y));
                }
                left -= e.length; if (left <= 0f) break;
            }
            if (raw.Count < 8) return;
            // eased over two metres either way, then a point a metre
            var sm = new List<Vector3>(); for (int i = 0; i < raw.Count; i++) { int r = Mathf.Min(4, Mathf.Min(i, raw.Count - 1 - i)); var v = Vector3.zero; for (int j = i - r; j <= i + r; j++) v += raw[j]; sm.Add(v / (2 * r + 1)); }
            float run = 0f, next = 0f; S.lo = new Vector2(1e9f, 1e9f); S.hi = -S.lo;
            for (int i = 0; i + 1 < sm.Count; i++)
            {
                float l = new Vector2(sm[i + 1].x - sm[i].x, sm[i + 1].z - sm[i].z).magnitude; if (l < 1e-4f) continue;
                while (next <= run + l) { var v = Vector3.Lerp(sm[i], sm[i + 1], (next - run) / l); var q = new Vector2(v.x, v.z); S.p.Add(q); S.y.Add(v.y); S.lo = Vector2.Min(S.lo, q); S.hi = Vector2.Max(S.hi, q); next += 1f; }
                run += l;
            }
        }
        static readonly List<LineModel.LineAt> asLines = new List<LineModel.LineAt>();
        static Vector2 AsN(AsStrip S, int i) { var d = S.p[Mathf.Min(i + 1, S.p.Count - 1)] - S.p[Mathf.Max(i - 1, 0)]; d.Normalize(); return new Vector2(-d.y, d.x); }
        /// <summary>The yellow lines beside a strip stand off its curbs.</summary>
        internal static void AsYellow(CityMap.Edge e, float s, List<LineModel.LineAt> into)
        {
            if (!AppStripOn || asBusy || (!asSeam.ContainsKey(e.index) && !asOf.ContainsKey(e.index))) return; var tq = e.TangentAt(s); var c = (s: s, right: new Vector2(-tq.y, tq.x), P: e.PointAt(s)); var lay = LineModel.LayoutOf(e);
            if (e.oneway && AsSeamAt(e.index, c.s, out float sw, out float gap))
            {
                LineModel.Extents(e, c.s, out _, out float ep); float most = ep + 0.5f * gap - 0.5f * Mathf.Max(sw, gap) - AsLineOut; for (int i = 0; i < into.Count; i++) if (AsIsYellow(e, lay, into[i].k) && into[i].lat > most) { var ln = into[i]; ln.lat = most; into[i] = ln; }
            }
            if (!asOf.TryGetValue(e.index, out var l)) return;
            foreach (var S in l)
            {
                float lo = float.MaxValue, hi = float.MinValue; for (int i = 0; i < into.Count; i++) if (AsIsYellow(e, lay, into[i].k)) { lo = Mathf.Min(lo, into[i].lat); hi = Mathf.Max(hi, into[i].lat); } if (lo > hi) return; float m = 0.5f * (lo + hi);
                // the strip's middle on this section
                var P = c.P + c.right * m; if (P.x < S.lo.x - 6f || P.y < S.lo.y - 6f || P.x > S.hi.x + 6f || P.y > S.hi.y + 6f) continue; int b = -1; float bd = 1e9f; for (int i = 0; i < S.p.Count; i++) { float d = (S.p[i] - P).sqrMagnitude; if (d < bd) { bd = d; b = i; } }
                if (b < 0 || bd > 36f) continue; var t = S.p[Mathf.Min(b + 1, S.p.Count - 1)] - S.p[Mathf.Max(b - 1, 0)]; t.Normalize(); float along = Vector2.Dot(P - S.p[b], t); if ((b == 0 && along < -0.6f) || (b == S.p.Count - 1 && along > 0.6f)) continue;
                float mid = Vector2.Dot(S.p[b] + t * along - c.P, c.right), off = 0.5f * S.w + AsLineOut;
                for (int i = 0; i < into.Count; i++)
                {
                    var ln = into[i]; if (!AsIsYellow(e, lay, ln.k)) continue; float side = e.oneway ? Mathf.Sign(0f - mid) : hi - lo > 0.05f ? Mathf.Sign(ln.lat - m) : 0f; if (side == 0f) continue;
                    ln.lat = side > 0f ? Mathf.Max(ln.lat, mid + off) : Mathf.Min(ln.lat, mid - off); into[i] = ln;
                }
            }
        }
        static bool AsIsYellow(CityMap.Edge e, LineModel.Layout lay, int k) => lay.kind[k] == LineModel.KYellow || lay.kind[k] == LineModel.KYellowDash || (e.oneway && lay.kind[k] == LineModel.KEdgeP);
        /// <summary>The strips of this tile: a curb on both sides, a concrete top, a flat end before the junction.</summary>
        static void ApproachStrips(CityMap map, Trims trims, TileMeshes tm, Vector2 min, Vector2 max)
        {
            if (!AppStripOn) return; var o = tm.origin;
            foreach (var S in asAll)
            {
                if (S.hi.x < min.x || S.hi.y < min.y || S.lo.x >= max.x || S.lo.y >= max.y) continue; int n = S.p.Count; float e = AsStartM - CurbMedianSplitSetbackM + 1f;
                Vector3 V(int i, float d, float up) { var q = S.p[i] + AsN(S, i) * d; return new Vector3(q.x, S.y[i] + up - (i <= e ? 0.004f : 0f), q.y); }
                for (int i = 0; i + 1 < n; i++)
                {
                    var c = 0.5f * (S.p[i] + S.p[i + 1]); bool mine = c.x >= min.x && c.x < max.x && c.y >= min.y && c.y < max.y; if (!mine) continue; float h = 0.5f * S.w, u0 = i / WalkTexM, u1 = (i + 1) / WalkTexM, dn = -RoadsideRules.EdgeDropM - 0.03f;
                    for (int sd = -1; sd <= 1; sd += 2) MsKerb(V(i, sd * h, dn), V(i, sd * (h - CurbFaceOut), CurbFaceH), V(i, sd * (h - CurbNoseOut), CurbH), V(i + 1, sd * h, dn), V(i + 1, sd * (h - CurbFaceOut), CurbFaceH), V(i + 1, sd * (h - CurbNoseOut), CurbH), u0, u1, o);
                    var tb = MedianTopBucket(MedianTopConcrete); float g = h - CurbNoseOut; Vector3 A = V(i, -g, CurbH), B = V(i, g, CurbH), C = V(i + 1, g, CurbH), D = V(i + 1, -g, CurbH);
                    tb.Up(A - o, B - o, C - o, D - o, MedianTopUV(MedianTopConcrete, A.x, A.z), MedianTopUV(MedianTopConcrete, B.x, B.z), MedianTopUV(MedianTopConcrete, C.x, C.z), MedianTopUV(MedianTopConcrete, D.x, D.z)); MsIslandM += 1f;
                    if (i + 2 == n)
                    {
                        // the end: a curb across, drawn in by its own slope
                        var t = (S.p[n - 1] - S.p[n - 2]).normalized; Vector3 T(float f) => new Vector3(t.x * f, 0f, t.y * f); int j = n - 1;
                        Vector3 a0 = V(j, -h, dn) + T(CurbNoseOut), b0 = V(j, h, dn) + T(CurbNoseOut), a1 = V(j, -h + CurbFaceOut, CurbFaceH) + T(CurbNoseOut - CurbFaceOut), b1 = V(j, h - CurbFaceOut, CurbFaceH) + T(CurbNoseOut - CurbFaceOut), a2 = V(j, -g, CurbH), b2 = V(j, g, CurbH);
                        MsKerb(a0, a1, a2, b0, b1, b2, 0f, S.w / WalkTexM, o);
                        for (int sd = -1; sd <= 1; sd += 2) { var k0 = V(j, sd * h, dn); var k1 = V(j, sd * (h - CurbFaceOut), CurbFaceH); var k2 = V(j, sd * g, CurbH); MsKerb(k0, k1, k2, sd < 0 ? a0 : b0, sd < 0 ? a1 : b1, k2, 0f, CurbNoseOut / WalkTexM, o); }
                    }
                }
            }
        }

        // ---------------------------------------------------------------- the two halves' own pavements meet
        /// <summary>The same where the map keeps the two halves apart to the junction but their drawn pavements meet (a turn lane takes the room: the game's
        /// lanes are wider than the street's): edge, from, to, width. The island of <see cref="MsRead"/> goes on over the seam, on the pavement.</summary>
        // (read off NC OneMap's photos on 12-25; width 0: the photo has no island there, only the yellow lines.
        // 31 more places have the strip in the photo and are left out: the map's two halves overlap there by 0.7 to 14 m, a strip would stand in a lane)
        const string AsSeamData =
            "11715 8 75 1.0; 7493 100 119.5 1.0; 12704 88 117.5 1.0; 10849 1 52 0; 7011 54.0 68.0 1.0; 5948 10.0 34.0 1.0; 5948 45.0 52.9 1.0; 7321 11.0 72.0 1.0; 13509 40.0 65.0 1.0; " +
            "11851 34.0 52.0 1.0; 1456 43.0 51.0 1.0; 12460 21.6 44.0 1.0; 3828 725.0 761.0 1.0; 10690 55.0 88.0 1.0; 10840 15.0 40.0 1.0; 11580 17.0 110.0 1.0; 7001 83.0 102.0 1.0; 7199 47.0 52.0 1.0; " +
            "7340 22.0 36.0 1.0; 12140 162.0 174.0 1.0; 4838 38.0 43.0 1.0; 10302 32.0 67.0 1.0; 6697 71.0 107.0 1.0; 3722 233.0 240.0 1.0; 15560 5.0 61.0 1.0; 2051 31.0 113.0 1.0; 4858 176.0 257.0 1.0; " +
            "4859 211.0 271.0 1.0; 15953 25.0 40.0 1.0; 7001 122.0 255.0 1.0; 7220 4.0 49.0 1.0; 11017 21.0 32.5 1.0; 12873 1.0 32.0 1.0; 12873 61.0 78.4 1.0; 13449 6.1 23.0 1.0; 13449 49.0 60.0 1.0; " +
            "15090 16.4 24.0 1.0; 18296 13.1 23.0 1.0; 18296 63.0 77.7 1.0; 20158 14.1 20.0 1.0; 8074 45.0 65.2 1.0";
        struct AsKnot { public float s, w, gap; }
        static readonly Dictionary<int, List<AsKnot>> asSeam = new Dictionary<int, List<AsKnot>>();
        static void AsSeams(CityMap map)
        {
            asSeam.Clear(); var inv = System.Globalization.CultureInfo.InvariantCulture; string t = AsSeamData;
#if UNITY_EDITOR
            string f = System.Environment.GetEnvironmentVariable("PSX_APPSEAM_FILE"); if (!string.IsNullOrEmpty(f)) t = System.IO.File.ReadAllText(f);
#endif
            MsChains(map); int rows = 0;
            foreach (var row in t.Split('\n', ';'))
            {
                var q = row.Trim().Split(' '); if (q.Length < 4 || q[0].StartsWith("#")) continue; int ei = int.Parse(q[0], inv); float s0 = float.Parse(q[1], inv), s1 = float.Parse(q[2], inv), w = float.Parse(q[3], inv); if (ei >= map.edges.Length || msOf[ei] == null) { Debug.LogWarning($"[Medians] seam strip e{ei}: the map changed, left out"); continue; }
                var c = msOf[ei]; rows++;
                for (float S = msAt[ei] + s0; S <= msAt[ei] + s1; S += 1f) if (AsPairAt(map, c, S, out var e, out float s, out var tw, out float sTw, out float gap) && (w <= 0f || gap > -0.6f)) { AsPut(e.index, s, w, gap); AsPut(tw.index, sTw, w, gap); }   // (overlapping halves: no room)
            }
            foreach (var l in asSeam.Values) l.Sort((a, b) => a.s.CompareTo(b.s)); if (rows > 0) Debug.Log($"[Medians] {rows} seam strips on {asSeam.Count} edges");
        }
        // ---------------------------------------------------------------- raw ground inside a junction
        /// <summary>A piece of raw ground that a junction's patch leaves between the two halves' last metres, where the photo has asphalt: node, x, z, half the
        /// side of a square round it. Only what no pavement covers is laid.</summary>
        const string AsHoleData = "8106 -820.6 6100 3";
        const float AsPaveM = 6f;
        static void AsHoles(CityMap map, Trims trims, TileMeshes tm, Vector2 min, Vector2 max, bool mask)
        {
            if (!AppStripOn) return; var inv = System.Globalization.CultureInfo.InvariantCulture;
            foreach (var row in AsHoleData.Split(';'))
            {
                var q = row.Trim().Split(' '); if (q.Length < 4) continue; int n = int.Parse(q[0], inv); float x = float.Parse(q[1], inv), z = float.Parse(q[2], inv), h = float.Parse(q[3], inv); if (n >= map.nodes.Length || (map.nodes[n] - new Vector2(x, z)).magnitude > 40f || x + h < min.x || x - h > max.x || z + h < min.y || z - h > max.y) continue;
                if (mask) MsGather(map, trims, new Vector2(x - h - 2f, z - h - 2f), new Vector2(x + h + 2f, z + h + 2f)); MsNear(x - h, z - h, x + h, z + h); var ids = new List<int>(msCand); float y0 = 0f; int c = 0; foreach (int i in ids) if (msPieces[i].own == -1 - n) { y0 += msPieces[i].a.y; c++; } if (c == 0) continue; y0 /= c;
                Vector3 At(float dx, float dz)
                {
                    float px = x + dx * h, pz = z + dz * h, y = y0, best = 1e9f;
                    foreach (int i in ids) { var p = msPieces[i]; for (int t = 0; t + 2 < p.n; t++) { Vector3 A = p.a, B = t == 0 ? p.b : p.c, C = t == 0 ? p.c : p.d; float det = (B.x - A.x) * (C.z - A.z) - (C.x - A.x) * (B.z - A.z); if (Mathf.Abs(det) < 1e-4f) continue; float u = ((px - A.x) * (C.z - A.z) - (C.x - A.x) * (pz - A.z)) / det, v = ((B.x - A.x) * (pz - A.z) - (px - A.x) * (B.z - A.z)) / det, off = Mathf.Max(0f, Mathf.Max(-Mathf.Min(u, v), u + v - 1f)); float py = A.y + u * (B.y - A.y) + v * (C.y - A.y); if (Mathf.Abs(py - y0) < 0.5f && off < best) { best = off; y = py; } } }
                    return new Vector3(px, y, pz);
                }
                Vector3 a = At(-1f, -1f), b = At(1f, -1f), d = At(1f, 1f), e = At(-1f, 1f); if (mask) { MsMask(a, b, d, e); continue; }
                var sheet = buckets[(int)SlotOf(JunctionProfile, FanSurface(map, trims, n))]; var down = Vector3.down * MsDrop; if (x < min.x || x >= max.x || z < min.y || z >= max.y) continue; MsSheet(sheet, tm.origin, a + down, b + down, d + down, 0f, 0f); MsSheet(sheet, tm.origin, a + down, d + down, e + down, 0f, 0f);
            }
        }
        /// <summary>Tools: every metre of the table's rows as it is taken: row, edge, s, its place, the way across, the twin's distance, width, the gap by the map.</summary>
        public static void SeamStations(CityMap map, System.Action<int, int, float, Vector2, Vector2, float, float, float> at)
        {
            var inv = System.Globalization.CultureInfo.InvariantCulture; string t = AsSeamData; string f = System.Environment.GetEnvironmentVariable("PSX_APPSEAM_FILE"); if (!string.IsNullOrEmpty(f)) t = System.IO.File.ReadAllText(f); MsChains(map); int r = -1;
            foreach (var row in t.Split('\n', ';'))
            {
                var q = row.Trim().Split(' '); if (q.Length < 4 || q[0].StartsWith("#")) continue; r++; int ei = int.Parse(q[0], inv); if (ei >= map.edges.Length || msOf[ei] == null) continue; float s0 = float.Parse(q[1], inv), s1 = float.Parse(q[2], inv), w = float.Parse(q[3], inv); var c = msOf[ei];
                for (float S = msAt[ei] + s0; S <= msAt[ei] + s1; S += 1f) if (AsPairAt(map, c, S, out var e, out float s, out var tw, out float sTw, out float gap)) { var T = e.TangentAt(s); var N = new Vector2(-T.y, T.x); var P = e.PointAt(s); at(r, e.index, s, P, N, Vector2.Dot(tw.PointAt(sTw) - P, N), w, gap); }
            }
        }
        /// <summary>Tools: PSX_MS_TRACE=file: every median station as it is read, with the reason.</summary>
        static System.Action<string> MsTraceTo(string file) { if (string.IsNullOrEmpty(file)) return null; var w = new System.IO.StreamWriter(file) { AutoFlush = true }; return q => { lock (w) w.WriteLine(q); }; }
        static void AsPut(int e, float s, float w, float gap) { if (!asSeam.TryGetValue(e, out var l)) asSeam[e] = l = new List<AsKnot>(); l.Add(new AsKnot { s = s, w = w, gap = gap }); }
        static bool AsPairAt(CityMap map, MsChain c, float S, out CityMap.Edge e, out float s, out CityMap.Edge tw, out float sTw, out float gap)
        {
            tw = null; sTw = gap = s = 0f; e = null; if (S < 0f || S > c.len) return false; e = MsEdgeAt(map, c, S, out s); var ea = MsEdgeAt(map, c, Mathf.Max(0f, S - 3f), out float sa); var eb = MsEdgeAt(map, c, Mathf.Min(c.len, S + 3f), out float sb); var T = (eb.PointAt(sb) - ea.PointAt(sa)).normalized;
            if (e.ElevatedAt(s) || !MsTwinAt(map, c, S, e, e.PointAt(s), T, new Vector2(-T.y, T.x), out tw, out sTw, out float D) || tw.ElevatedAt(sTw)) return false; LineModel.Extents(e, s, out _, out float ep); LineModel.Extents(tw, sTw, out _, out float tp); gap = D - tp - ep; return true;
        }
        static bool AsSeamAt(int e, float s, out float w, out float gap)
        {
            w = gap = 0f; if (!AppStripOn || !asSeam.TryGetValue(e, out var l)) return false; int b = -1; float bd = 1.1f; for (int i = 0; i < l.Count; i++) { float d = Mathf.Abs(l[i].s - s); if (d < bd) { bd = d; b = i; } } if (b < 0) return false; w = l[b].w; gap = l[b].gap;
            int o = s > l[b].s ? b + 1 : b - 1; if (o >= 0 && o < l.Count && Mathf.Abs(l[o].s - l[b].s) < 2.5f && l[o].s != l[b].s) gap = Mathf.Lerp(l[b].gap, l[o].gap, Mathf.Clamp01((s - l[b].s) / (l[o].s - l[b].s))); return true;
        }
        /// <summary>Tools: every stretch where the two halves' drawn pavements leave less than half a metre between them, outside the junctions' own openings.</summary>
        public static string SeamTable(CityMap map, Trims trims)
        {
            var inv = System.Globalization.CultureInfo.InvariantCulture; var w = new System.Text.StringBuilder("e\ts0\ts1\tL\tx0\tz0\tx1\tz1\thead\ty\tcls\ttw\tbefore\tafter\tk0\tk2\tk3\tk7\tkx\ttoNode\tctl\tname\tminD\n"); MsChains(map); var seen = new HashSet<MsChain>();
            for (int ei = 0; ei < map.edges.Length; ei++)
            {
                var c = msOf[ei]; if (c == null || !seen.Add(c)) continue; var own = MsOpens(map, trims, c); int n = Mathf.FloorToInt(c.len); byte Is(int S, out CityMap.Edge e, out float s, out CityMap.Edge tw, out float sTw, out float gap)
                {
                    if (!AsPairAt(map, c, S, out e, out s, out tw, out sTw, out gap)) return 0; var tc = msOf[tw.index]; if (tc.id < c.id || (tc == c && msAt[tw.index] + sTw < S)) return 0; if (MsInOpen(own, S) || MsInOpen(MsOpens(map, trims, tc), msAt[tw.index] + sTw)) return 3; return gap < 0.5f ? (byte)1 : (byte)2;
                }
                for (int S = 0; S <= n;)
                {
                    if (Is(S, out var e0, out float s0, out var t0, out _, out _) != 1) { S++; continue; } int a = S; var k = new int[8]; float minD = 1e9f; CityMap.Edge e1 = e0, t1 = t0; float s1 = s0;
                    while (S <= n && Is(S, out var e, out float s, out var tw, out _, out float gap) == 1) { byte q = MedianPlanLoaded(map) ? MedianPlanAt(e.index, s, out _, out _) : (byte)0; if (q == 0) q = MedianPlanAt(tw.index, 0f, out _, out _) == 0 ? q : q; k[q]++; minD = Mathf.Min(minD, gap); e1 = e; s1 = s; t1 = tw; S++; }
                    if (S - a < 6) continue; var p0 = e0.PointAt(s0); var p1 = e1.PointAt(s1); var d = p1 - p0; int near = -1; float nd = 1e9f; foreach (int nn in new[] { e1.b, e0.a }) { float q = Mathf.Min((map.nodes[nn] - p0).magnitude, (map.nodes[nn] - p1).magnitude); if (q < nd) { nd = q; near = nn; } }
                    w.Append(string.Format(inv, "{0}\t{1:0}\t{2:0}\t{3}\t{4:0.0}\t{5:0.0}\t{6:0.0}\t{7:0.0}\t{8:0}\t{9:0.0}\t{10}\t{11}\t{12}\t{13}\t{14}\t{15}\t{16}\t{17}\t{18}\t{19:0}\t{20}\t{21}\t{22:0.00}\n", e0.index, s0, s0 + (S - 1 - a), S - a, p0.x, p0.y, p1.x, p1.y, Mathf.Atan2(d.x, d.y) * Mathf.Rad2Deg, e0.YAt(s0), e0.cls, t0.index,
                        Is(a - 1, out _, out _, out _, out _, out _), Is(S, out _, out _, out _, out _, out _), k[0], k[2], k[3], k[7], k[1] + k[4] + k[5] + k[6], nd, map.nodeControl != null ? map.nodeControl[near] : -1, e0.name, minD));
                }
            }
            return w.ToString();
        }

        /// <summary>Tools (MEDIANS-143): where a divided street's two halves join into one two-way street before a junction. The game's raised median ends at the
        /// joining node; in the photos it often runs on, narrow, to the crosswalk. One row per such approach.</summary>
        public static string ApproachStripTable(CityMap map, Trims trims)
        {
            var inv = System.Globalization.CultureInfo.InvariantCulture; var w = new System.Text.StringBuilder("node\tx\tz\ty\thead\te\tjn\tjx\tjz\tctl\tL\tcls\tcentre\tnF\tnB\twidth\ttwIn\ttwOut\tkind\tmedW\tname\tedges\n");
            for (int n = 0; n < map.nodes.Length; n++)
            {
                var ne = map.nodeEdges[n]; if (ne == null || ne.Count < 3) continue;
                foreach (int ei in ne)
                {
                    var e = map.edges[ei]; if (e.oneway || e.link || e.cls < 1 || string.IsNullOrEmpty(e.name) || e.a == e.b || !e.hasLset || e.lsCentre == 0) continue; int ti = -1, to = -1;
                    foreach (int i in ne) { var o = map.edges[i]; if (!o.oneway || o.link || o.name != e.name) continue; if (o.b == n) ti = i; else to = i; }
                    if (ti < 0 || to < 0) continue;
                    // on along the two-way street to the junction it leads to
                    var c = e; int at = n, end = e.a == n ? e.b : e.a; float L = e.length; var way = new List<int> { ei }; bool stop = false;
                    while (L < 200f && !stop)
                    {
                        var ee = map.nodeEdges[end]; if (ee == null) break; int go = -1, other = 0; foreach (int i in ee) { if (i == c.index) continue; var o = map.edges[i]; if (o.name == e.name && !o.link) { if (!o.oneway) go = i; } else other++; }
                        if (map.nodeControl != null && map.nodeControl[end] == 4) break; if (go < 0 || (other > 0 && map.edges[ee[0]].cls >= 3)) break; bool big = false; foreach (int i in ee) if (map.edges[i].name != e.name && map.edges[i].cls >= 1) big = true; if (big) break;
                        c = map.edges[go]; end = c.a == end ? c.b : c.a; L += c.length; way.Add(go); if (end == n) break;
                    }
                    if (L > 200f) continue; Vector2 P = map.nodes[n], J = map.nodes[end]; var tw = map.edges[ti]; byte kind = 0; float wd = 0f;
                    if (MedianPlanLoaded(map)) for (float s = tw.length - 2f; s > tw.length - 40f && s > 0f; s -= 2f) { byte k = MedianPlanAt(ti, s, out float a, out float b); if (k != MpUnknown) { kind = k; wd = b - a; break; } }
                    var d = (e.a == n ? e.TangentAt(0.5f) : -e.TangentAt(e.length - 0.5f)); float y = e.YAt(e.a == n ? 0f : e.length);
                    w.Append(string.Format(inv, "{0}\t{1:0.0}\t{2:0.0}\t{3:0.0}\t{4:0}\t{5}\t{6}\t{7:0.0}\t{8:0.0}\t{9}\t{10:0}\t{11}\t{12}\t{13}\t{14}\t{15:0.0}\t{16}\t{17}\t{18}\t{19:0.0}\t{20}\t{21}\n", n, P.x, P.y, y, Mathf.Atan2(d.x, d.y) * Mathf.Rad2Deg, ei, end, J.x, J.y,
                        map.nodeControl != null ? map.nodeControl[end] : -1, L, e.cls, e.lsCentre, e.lsNF, e.lsNB, e.width, ti, to, kind, wd, e.name, string.Join(",", way)));
                }
            }
            return w.ToString();
        }
    }
}
