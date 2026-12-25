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
    //  PSX_CITY_APPSTRIP=0 off.
    // ======================================================================
    public static partial class CityMeshes
    {
        public static bool AppStripOn = System.Environment.GetEnvironmentVariable("PSX_CITY_APPSTRIP") != "0";
        /// <summary>node where the halves join, the two-way edges from it to the junction, the strip's width, how far before the junction's node it ends.</summary>
        const string AsData =
            "";
        sealed class AsStrip { public int node, ti, to; public int[] way; public float w, back; public List<Vector2> p = new List<Vector2>(); public List<float> y = new List<float>(); public Vector2 lo, hi; }
        static CityMap asMap; static bool asBusy; static readonly List<AsStrip> asAll = new List<AsStrip>(); static readonly Dictionary<int, List<AsStrip>> asOf = new Dictionary<int, List<AsStrip>>();
        const float AsStartM = 14.5f, AsLineOut = 0.22f;
        static void AsSolve(CityMap map, Trims trims)
        {
            if (ReferenceEquals(asMap, map)) return; asMap = map; asBusy = true; try { AsSolve2(map, trims); } finally { asBusy = false; } AsCentreMarks(map, false);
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
            if (asAll.Count > 0) Debug.Log($"[Medians] {asAll.Count} approach strips"); AsSeams(map); AsEase(map);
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
            if (!AppStripOn || asBusy || (!asSeam.ContainsKey(e.index) && !asOf.ContainsKey(e.index) && !asProf.ContainsKey(e.index))) return; var tq = e.TangentAt(s); var c = (s: s, right: new Vector2(-tq.y, tq.x), P: e.PointAt(s)); var lay = LineModel.LayoutOf(e);
            if (e.oneway && AppEaseOn)
            {
                // (MEDIANS-144) one curve over the whole half: CityMeshes.ApproachEase.cs
                if (AeAt(e.index, c.s, out float at, out float by))
                {
                    int up = -1; for (int i = 0; i < into.Count; i++) if (AsIsYellow(e, lay, into[i].k) && (up < 0 || into[i].lat > into[up].lat)) up = i;
                    if (up >= 0 && marksMap != null && Mathf.Abs(by) > 1.2f) { byte ov = OverrideAt(e, into[up].k, c.s); if (ov == MkLS || ov == MkDW || ov == MkCH) up = -1; }   // (white there, a lane away from the strip: the line of a turn bay; a small move it goes along with, or the yellow line would end beside it)
                    if (up >= 0) { var ln = into[up]; ln.lat = at; into[up] = ln; for (int i = 0; i < into.Count; i++) if (i != up && AsIsYellow(e, lay, into[i].k) && into[i].lat > at) { ln = into[i]; ln.lat = at; into[i] = ln; } }
                }
            }
            else if (e.oneway && AsSeamBeside(e.index, c.s, out float sw, out float gap, out float past))
            {
                // the median-side yellow line stands off the strip's curb all along it, also where it had wandered off across its own lane; past the nose it eases back over AsTaperM
                LineModel.Extents(e, c.s, out _, out float ep); float most = ep + AsShiftAt(e.index, c.s) + 0.5f * gap - 0.5f * Mathf.Max(AsWideAt(e.index, c.s, sw), gap) - AsLineOut; int top = -1; for (int i = 0; i < into.Count; i++) if (AsIsYellow(e, lay, into[i].k) && (top < 0 || into[i].lat > into[top].lat)) top = i;
                if (top >= 0 && marksMap != null) { byte ov = OverrideAt(e, into[top].k, c.s); if (ov == MkLS || ov == MkDW || ov == MkCH) top = -1; }   // (painted white there: the line of a turn bay beside it)
                if (top >= 0) { var ln = into[top]; float to = Mathf.Lerp(most, ln.lat, past * past * (3f - 2f * past)); ln.lat = to; into[top] = ln; for (int i = 0; i < into.Count; i++) if (i != top && AsIsYellow(e, lay, into[i].k) && into[i].lat > to) { ln = into[i]; ln.lat = to; into[i] = ln; } }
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
            "11715 8 62.2 1 640.4 7457.4; 7493 100 113 1 701.0 7501.7; 2028 338 363.5 1 -10553.7 -11314.2; 2045 78 154.7 1 -11478.3 5633.7 108.3; 2051 30.7 106 1 9639.0 16839.1; 2763 8.8 32 1 -6884.9 2805.6; " +
            "2763 109 121 1 -6878.1 2899.9; 3286 147 159 1 6760.2 4977.9; 3447 154 200 1 -851.4 11389.9; 3722 233 257 1 -10281.6 5429.2; 4756 30.2 64.2 1 7014.4 4871.1; 4858 215 258 1 10034.4 16977.9 214.0; " +
            "4859 211 271 1 10208.1 17118.9 223.7; 5787 94 98 1 -4552.5 18887.8; #5948 11 52.5 1 -14107.3 6151.9; #5948 45 52.5 1 -14090.7 6148.5; 6697 71 107 1 -10685.1 5506.9; 7001 83 102 1 -6728.6 -691.4; " +
            "7001 122 255 1 -6786.6 -767.9; 7011 54 68 1 11744.3 -6520.5; 10302 33 68 1 -12471.9 5717.2; " +
            "10437 2 10.5 1 -19042.1 8317.9; 10690 55 99 1 6904.7 20103.7; 10897 34.3 55.8 1 -5514.8 -3501.9; 11017 21 30 1 -3482.2 10459.2; 11851 34 66 1 -13927.9 -2747.3; 12422 49 52.5 1 2447.4 -4050.7; " +
            "13509 40 64.5 1 -5562.4 4347.9; " +
            "14637 82 95 1 -3380.8 5385.1; 15560 5 61 1 -6019.7 5994.1 18.7; 15953 25 40 1 -15573.7 -9424.1; " +
            "16411 186 210.9 1 2446.6 1413.9 185.4; 16420 68 82 1 7358.0 7526.2; 16868 37.8 43 1 -5498.1 -2114.0; 20158 66 70.8 1 1752.5 19237.4; 20681 219 253 1 17058.5 22785.4; 424 32.5 44 0.9 -4659.6 19083.1; " +
            "607 10 18 0.9 -5338.3 897.6; 1456 51.5 61.5 0.9 -2904.9 18261.0; 2028 326 337.5 0.9 -10557.0 -11332.9; 2045 66 77.5 0.9 -11514.8 5635.9; 2763 32.5 44 0.9 -6883.5 2823.4; 2763 97 108.5 0.9 -6878.9 2887.7; " +
            "3286 135 146.5 0.9 6749.3 4972.4; 3286 159.5 169.5 0.9 6770.4 4983.3; 3447 128 139.5 0.9 -812.7 11409.2; 3714 53.5 65 0.9 4964.3 13703.5; 3714 191 194 0.9 4962.6 13836.7; 3722 221 232.5 0.9 -10299.5 5432.5; " +
            "3897 4 13.5 0.9 2570.2 20449.1; 4102 21.5 30 0.9 -19025.1 7843.5 25.2; #4296 11 20 0.9 -11733.2 4843.2; " +
            "4529 19.5 29 0.9 3414.4 20205.8; 4541 29.5 41 0.9 3395.5 20179.6; 4769 65.5 70 0.9 -1592.1 6099.2; #4838 44.5 55 0.9 11098.6 17859.2; 4858 164 175.5 0.9 9997.5 16953.5; 4859 199 210.5 0.9 10193.5 17106.7; " +
            "5022 44 53 0.9 -8541.1 16326.2; 5024 23 34.5 0.9 -8563.4 16426.3; 5280 20.5 25 0.9 -4777.1 19133.0; " +
            "5787 82 93.5 0.9 -4546.6 18882.1; 5811 119 128.5 0.9 15144.3 -12022.4; #5948 -2 8.5 0.9 -14135.2 6157.6; 6697 59 70.5 0.9 -10708.9 5511.5; 7001 71 82.5 0.9 -6718.9 -679.0; " +
            "7001 102.5 114 0.9 -6738.3 -703.8; 7001 110 121.5 0.9 -6742.9 -709.8; 7011 42 53.5 0.9 11736.4 -6531.2; 7011 68.5 80 0.9 11752.2 -6509.9; #7016 15 25 0.9 -5690.6 -7252.6; #7053 61 68 0.9 -5797.2 -11026.8; " +
            "7186 36.5 40.5 0.9 6260.8 4386.9; 7203 23 28 0.9 14384.4 -1423.2; 7286 18 27 0.9 2503.8 1284.6; 7340 36.5 48 0.9 2115.8 -3294.4; 7631 140 151.5 0.9 2282.6 1248.7; 9312 76 82.5 0.9 11739.7 348.9; " +
            "9506 10.5 20 0.9 8239.6 -13562.3; 9508 11.5 21 0.9 8246.3 -13527.7; 9518 14.5 24 0.9 3264.0 986.5; 10302 20 31.5 0.9 -12495.7 5724.1; 10437 -10 1.5 0.9 -19041.6 8311.7 0.0; " +
            "10462 74.5 86 0.9 -17037.2 -10123.6; 10690 32.5 44 0.9 6940.4 20118.8; 10690 43 54.5 0.9 6930.6 20114.8; 11017 9 20.5 0.9 -3484.9 10469.6; 11851 22 33.5 0.9 -13929.4 -2725.1; " +
            "12066 14 25.5 0.9 6086.8 16640.8; 12138 13 23.5 0.9 8095.6 6.2; 12422 37 48.5 0.9 2451.8 -4057.4; 12558 18 25 0.9 709.7 10076.0; " +
            "12876 13.5 22 0.9 -1714.1 6587.9; 13354 21 30 0.9 12689.5 -9841.1; 13509 28 39.5 0.9 -5580.8 4349.1; 13804 30 39 0.9 17845.9 -12530.2; " +
            "13806 29.5 41 0.9 17851.2 -12587.3; 14258 157 168.5 0.9 -4463.1 -7370.9; 14637 70 81.5 0.9 -3393.5 5386.4; 14637 95.5 107 0.9 -3368.1 5383.8; " +
            "15560 -7 4.5 0.9 -6005.9 5981.4 0.0; 15953 13 24.5 0.9 -15566.2 -9412.5; " +
            "16411 128 139.5 0.9 2478.3 1454.7; 16420 56 67.5 0.9 7360.0 7539.3; 16420 82.5 94 0.9 7356.0 7513.2; 16868 43.5 55 0.9 -5506.8 -2112.3; 20158 54 65.5 0.9 1748.8 19245.2; 20384 35.5 47 0.9 13738.0 25311.1; " +
            "20554 14 25.5 0.9 11831.2 -6403.7; 20681 207 218.5 0.9 17036.6 22777.6; 20681 253.5 265 0.9 17080.4 22793.3; 23718 20.5 27 0.9 -1805.8 7685.8; 24135 19 22.5 0.9 1887.6 661.8; 24482 30.5 32 0.9 1816.7 3011.0; " +
            "25280 17 21.5 0.9 2616.3 7110.7; 25421 24 28.5 0.9 4544.7 11268.0; 2051 113 138.9 0 9693.3 16852.2 124.2";
        struct AsKnot { public float s, w, gap, d, W; }   // w: the photo's class, W: as wide as it is built, d: aside of the seam
        static readonly Dictionary<int, List<AsKnot>> asSeam = new Dictionary<int, List<AsKnot>>();
        /// <summary>One row: edge, from, to, width and a place on it (x z: its middle, or the station that follows). The edge numbers are those of the map it was read on: where the numbered
        /// edge does not pass the place, the one that does is taken (edge -1: none within a metre).</summary>
        static bool AsRow(CityMap map, string row, out int ei, out float s0, out float s1, out float w)
        {
            ei = -1; s0 = s1 = w = 0f; var inv = System.Globalization.CultureInfo.InvariantCulture; var q = row.Trim().Split(' '); if (q.Length < 4 || q[0].StartsWith("#")) return false;
            ei = int.Parse(q[0], inv); s0 = float.Parse(q[1], inv); s1 = float.Parse(q[2], inv); w = float.Parse(q[3], inv); if (q.Length < 6) { if (ei >= map.edges.Length) ei = -1; return true; }
            var at = new Vector2(float.Parse(q[4], inv), float.Parse(q[5], inv)); float mid = q.Length > 6 ? float.Parse(q[6], inv) : 0.5f * (s0 + s1); if (ei < map.edges.Length) { var e = map.edges[ei]; if ((e.PointAt(Mathf.Clamp(mid, 0f, e.length)) - at).magnitude < 0.6f) return true; }
            float best = 1f; int to = -1; float t = 0f; foreach (var e in map.edges) { if (!e.oneway || (e.PointAt(0.5f * e.length) - at).magnitude > 0.5f * e.length + 2f) continue; CityElevation.ProjectOn(e, at, out float s); float d = (e.PointAt(s) - at).magnitude; if (d < best) { best = d; to = e.index; t = s; } }
            ei = to; if (to >= 0) { s0 += t - mid; s1 += t - mid; } return true;
        }
        static readonly List<(int e, float s, int tw, float ts, float gap, float d, float W)> asRow = new List<(int, float, int, float, float, float, float)>(); static readonly List<LineModel.LineAt> asA = new List<LineModel.LineAt>(12), asB = new List<LineModel.LineAt>(12);
        const float AsLaneM = 3.08f, AsLeastM = 0.62f;
        /// <summary>How far the strip stands off the seam toward the twin (minus: toward e) so that the lane on either side keeps AsLaneM: a turn lane is narrower
        /// than the lane across. A lane that only opens there keeps what it has.</summary>
        static float AsShift(CityMap.Edge e, float s, CityMap.Edge tw, float ts, float gap, float w, out float W)
        {
            W = w;
            bool Lane(CityMap.Edge q, float at, List<LineModel.LineAt> l, out float wide, out float left, out float off)
            {
                l.Clear(); LineModel.LinesAt(q, at, l); float y = float.MinValue, n = float.MinValue; wide = left = off = 0f; var lay = LineModel.LayoutOf(q); foreach (var a in l) if (AsIsYellow(q, lay, a.k)) y = Mathf.Max(y, a.lat); if (y == float.MinValue) return false; foreach (var a in l) if (a.lat < y - 0.6f) n = Mathf.Max(n, a.lat); if (n == float.MinValue) return false;
                LineModel.Extents(q, at, out _, out float ep); off = ep - y; wide = y - n; left = Mathf.Min(ep + 0.5f * gap - 0.5f * w - AsLineOut, y) - n; return true;
            }
            if (!Lane(e, s, asA, out float wa, out float la, out float oa) | !Lane(tw, ts, asB, out float wb, out float lb, out float ob)) return 0f;
            // the two yellow lines stand further apart than a strip needs (a widened half, a bay that ended): the island fills the room between them and no line moves
            float room = gap + oa + ob - 2f * AsLineOut; if (room > w + 0.1f && oa > -0.5f && ob > -0.5f) { float own = AppEaseOn ? Mathf.Clamp01(gap - 1f) : 0f; W = Mathf.Min(Mathf.Lerp(room, Mathf.Max(w, gap - 0.3f), own), 6f); return 0.5f * (ob - oa) * (1f - own); }   // (MEDIANS-144: where the gap has room for the median itself the strip goes on as wide as that one, without a swelling)
            if (gap >= w) return 0f; float na = Mathf.Min(wa, AsLaneM) - la, nb = Mathf.Min(wb, AsLaneM) - lb;   // (what each lacks; minus: to spare)
            // narrower where the two lanes have no room for the whole metre, AsLeastM at least; then aside only as far as a lane needs it
            W = Mathf.Clamp(w - Mathf.Max(0f, na + nb), AsLeastM, w); float x = 0.5f * (w - W), lo = na - x, hi = x - nb; return lo <= hi ? Mathf.Clamp(0f, lo, hi) : 0.5f * (lo + hi);
        }
        static void AsSeams(CityMap map)
        {
            asSeam.Clear(); string t = AsSeamData;
#if UNITY_EDITOR
            string f = System.Environment.GetEnvironmentVariable("PSX_APPSEAM_FILE"); if (!string.IsNullOrEmpty(f)) t = System.IO.File.ReadAllText(f);
#endif
            MsChains(map); int rows = 0;
            foreach (var row in t.Split('\n', ';'))
            {
                if (!AsRow(map, row, out int ei, out float s0, out float s1, out float w)) continue; if (ei < 0 || msOf[ei] == null) { Debug.LogWarning($"[Medians] seam strip {row.Trim()}: the map changed, left out"); continue; }
                var c = msOf[ei]; rows++; asRow.Clear();
                for (float S = msAt[ei] + s0; S <= msAt[ei] + s1; S += 1f) if (AsPairAt(map, c, S, out var e, out float s, out var tw, out float sTw, out float gap) && (w <= 0f || gap > -0.6f)) { float W = w, d = w > 0f && gap < 6f ? AsShift(e, s, tw, sTw, gap, w, out W) : 0f; asRow.Add((e.index, s, tw.index, sTw, gap, d, W)); }   // (overlapping halves: no room)
                for (int i = 0; i < asRow.Count; i++)
                {
                    float d = 0f, W = 0f; int k = 0; for (int j = Mathf.Max(0, i - 4); j <= Mathf.Min(asRow.Count - 1, i + 4); j++) { d += asRow[j].d; W += asRow[j].W; k++; } W /= k; var q = asRow[i]; float room = Mathf.Max(0f, 0.5f * (W - q.gap)); d = Mathf.Clamp(d / k, -room, room);   // (none where the island fills the gap itself)
                    AsPut(q.e, q.s, w, q.gap, d, W); AsPut(q.tw, q.ts, w, q.gap, -d, W);
                }
            }
            foreach (var l in asSeam.Values) l.Sort((a, b) => a.s.CompareTo(b.s)); if (rows > 0) Debug.Log($"[Medians] {rows} seam strips on {asSeam.Count} edges");
        }
        // ---------------------------------------------------------------- raw ground inside a junction
        /// <summary>A piece of raw ground that a junction's patch leaves between the two halves' last metres, where the photo has asphalt: node, x, z, half the
        /// side of a square round it. Only what no pavement covers is laid.</summary>
        const string AsHoleData = "8106 -820.6 6100 3";
        const float AsPaveM = 9f;   // (every opening of the table was seen in the photo, one by one)
        static void AsHoles(CityMap map, Trims trims, TileMeshes tm, Vector2 min, Vector2 max, bool mask)
        {
            if (!AppStripOn) return; var inv = System.Globalization.CultureInfo.InvariantCulture;
            foreach (var row in AsHoleData.Split(';'))
            {
                var q = row.Trim().Split(' '); if (q.Length < 4) continue; int n = int.Parse(q[0], inv); float x = float.Parse(q[1], inv), z = float.Parse(q[2], inv), h = float.Parse(q[3], inv); if (n >= map.nodes.Length || (map.nodes[n] - new Vector2(x, z)).magnitude > 40f || x + h < min.x || x - h > max.x || z + h < min.y || z - h > max.y) continue;
                if (mask) MsGather(map, trims, new Vector2(x - h - 2f, z - h - 2f), new Vector2(x + h + 2f, z + h + 2f)); MsNear(x - h, z - h, x + h, z + h); var ids = new List<int>(msCand); float y0 = 0f; int c = 0; foreach (int i in ids) if (msPieces[i].own < 0) { y0 += msPieces[i].a.y; c++; } if (c == 0) continue; y0 /= c;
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
        public static void SeamStations(CityMap map, System.Action<int, int, float, Vector2, Vector2, float, float, float, int, float> at, float step = 1f, float more = 0f)
        {
            string t = AsSeamData; string f = System.Environment.GetEnvironmentVariable("PSX_APPSEAM_FILE"); if (!string.IsNullOrEmpty(f)) t = System.IO.File.ReadAllText(f); MsChains(map); int r = -1;
            foreach (var row in t.Split('\n', ';'))
            {
                if (!AsRow(map, row, out int ei, out float s0, out float s1, out float w)) continue; r++; if (ei < 0 || msOf[ei] == null) continue; var c = msOf[ei];
                for (float S = msAt[ei] + s0 - more; S <= msAt[ei] + s1 + more; S += step) if (AsPairAt(map, c, S, out var e, out float s, out var tw, out float sTw, out float gap)) { var T = e.TangentAt(s); var N = new Vector2(-T.y, T.x); var P = e.PointAt(s); at(r, e.index, s, P, N, Vector2.Dot(tw.PointAt(sTw) - P, N), w, gap, tw.index, sTw); }
            }
        }
        /// <summary>Tools: PSX_MS_TRACE=file: every median station as it is read, with the reason.</summary>
        static System.Action<string> MsTraceTo(string file) { if (string.IsNullOrEmpty(file)) return null; var w = new System.IO.StreamWriter(file) { AutoFlush = true }; return q => { lock (w) w.WriteLine(q); }; }
        static void AsPut(int e, float s, float w, float gap, float d, float W) { if (!asSeam.TryGetValue(e, out var l)) asSeam[e] = l = new List<AsKnot>(); l.Add(new AsKnot { s = s, w = w, gap = gap, d = d, W = W }); }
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
        const float AsTaperM = 8f;
        /// <summary>Does a strip move this span's yellow line? (Then the span draws its lines, not its texture's.)</summary>
        static bool AsMoves(CityMap.Edge e, float a, float b)
        {
            if (AppEaseOn && e.oneway && !asBusy) return AeMoves(e.index, Mathf.Min(a, b), Mathf.Max(a, b)); if (!e.oneway || asBusy || !asSeam.TryGetValue(e.index, out var l)) return false; if (a > b) { float t = a; a = b; b = t; } foreach (var q in l) if (q.w > 0f && q.s > a - AsTaperM && q.s < b + AsTaperM) return true; return false;
        }
        /// <summary>A cross-section every 2 m beside a strip and along its yellow line's taper: between two sections a line is drawn straight.</summary>
        static void AsStations(CityMap map, Trims t, CityMap.Edge e, float sMin, float sMax, List<float> S)
        {
            if (!e.oneway || asBusy) return; if (!ReferenceEquals(asMap, map)) AsSolve(map, t); if (AppEaseOn || !asSeam.TryGetValue(e.index, out var l)) return;   // (MEDIANS-144: the span itself is cut, AeRibbon, and the verge keeps its shape)
            for (float s = Mathf.Ceil((sMin + 0.3f) / 2f) * 2f; s < sMax - 0.3f; s += 2f)
            {
                bool on = false; foreach (var q in l) if (q.w > 0f && Mathf.Abs(q.s - s) < AsTaperM) { on = true; break; } if (!on) continue;
                int k = 0; while (k < S.Count && S[k] < s) k++; if ((k < S.Count && S[k] - s < 0.5f) || (k > 0 && s - S[k - 1] < 0.5f)) continue; S.Insert(k, s);
            }
        }
        static float AsWideAt(int e, float s, float w) { AsNear2(e, s, out int a, out int b, out float t); if (a < 0) return w; var l = asSeam[e]; return Mathf.Lerp(l[a].W, l[b].W, t); }
        static void AsNear2(int e, float s, out int a, out int b, out float t)
        {
            a = b = -1; t = 0f; if (!asSeam.TryGetValue(e, out var l)) return; float bd = AsTaperM; for (int i = 0; i < l.Count; i++) { if (l[i].w <= 0f) continue; float d = Mathf.Abs(l[i].s - s); if (d < bd) { bd = d; a = i; } } if (a < 0) return;
            b = a; int o = s > l[a].s ? a + 1 : a - 1; if (o >= 0 && o < l.Count && l[o].w > 0f && Mathf.Abs(l[o].s - l[a].s) < 2.5f && l[o].s != l[a].s) { b = o; t = Mathf.Clamp01((s - l[a].s) / (l[o].s - l[a].s)); }
        }
        static float AsShiftAt(int e, float s)
        {
            if (!asSeam.TryGetValue(e, out var l)) return 0f; int b = -1; float bd = AsTaperM; for (int i = 0; i < l.Count; i++) { if (l[i].w <= 0f) continue; float d = Mathf.Abs(l[i].s - s); if (d < bd) { bd = d; b = i; } } if (b < 0) return 0f;
            int o = s > l[b].s ? b + 1 : b - 1; return o >= 0 && o < l.Count && l[o].w > 0f && Mathf.Abs(l[o].s - l[b].s) < 2.5f && l[o].s != l[b].s ? Mathf.Lerp(l[b].d, l[o].d, Mathf.Clamp01((s - l[b].s) / (l[o].s - l[b].s))) : l[b].d;
        }
        /// <summary>The strip beside a station, or the end of one up to AsTaperM away (past: 0 beside it, 1 at AsTaperM).</summary>
        static bool AsSeamBeside(int e, float s, out float w, out float gap, out float past)
        {
            past = 0f; w = gap = 0f; if (!asSeam.TryGetValue(e, out var l)) return false; int b = -1; float bd = AsTaperM; for (int i = 0; i < l.Count; i++) { if (l[i].w <= 0f) continue; float d = Mathf.Abs(l[i].s - s); if (d < bd) { bd = d; b = i; } } if (b < 0) return false;
            w = l[b].w; gap = l[b].gap; past = Mathf.Clamp01((bd - 0.5f) / (AsTaperM - 0.5f)); int o = s > l[b].s ? b + 1 : b - 1; if (o >= 0 && o < l.Count && l[o].w > 0f && Mathf.Abs(l[o].s - l[b].s) < 2.5f && l[o].s != l[b].s) { gap = Mathf.Lerp(l[b].gap, l[o].gap, Mathf.Clamp01((s - l[b].s) / (l[o].s - l[b].s))); past = 0f; }
            return true;
        }
        static readonly HashSet<PaintMark> asMoved = new HashSet<PaintMark>();
        /// <summary>The arrows and words of a lane that a strip narrows or widens: in the middle between its yellow line and its white one again.</summary>
        static void AsCentreMarks(CityMap map, bool fresh)
        {
            if (fresh) asMoved.Clear(); if (!AppStripOn || asBusy || asSeam.Count == 0 || marksMap != map || !ReferenceEquals(asMap, map)) return; int n = 0; var ls = new List<LineModel.LineAt>(12);
            foreach (int ei in AppEaseOn ? (IEnumerable<int>)asProf.Keys : asSeam.Keys)
            {
                var e = map.edges[ei]; if (!e.oneway || !Marks.TryGetValue(ei, out var ms)) continue; var lay = LineModel.LayoutOf(e);
                foreach (var m in ms)
                {
                    if (m.style != MkGlyph || m.pieces == null || m.pieces.Count == 0 || m.yellow || m.what == null || m.s1 - m.s0 > 9f || !(m.what.Contains("turn") || m.what.Contains("arrow") || m.what.Contains("lane-use") || m.what.Contains("pocket")) || asMoved.Contains(m)) continue; float sm = 0.5f * (m.s0 + m.s1); if (AppEaseOn ? !AeAt(ei, sm, out _, out float moved) || Mathf.Abs(moved) < 0.02f : !AsSeamBeside(ei, sm, out _, out _, out _)) continue;
                    float lo = float.MaxValue, hi = float.MinValue; foreach (var q in m.pieces) foreach (var v in q) { lo = Mathf.Min(lo, v.x); hi = Mathf.Max(hi, v.x); } float c = 0.5f * (lo + hi), y = float.MinValue, w = float.MinValue; ls.Clear(); LineModel.LinesAt(e, sm, ls);
                    foreach (var l in ls) if (AsIsYellow(e, lay, l.k)) y = Mathf.Max(y, l.lat); foreach (var l in ls) if (l.lat < y - 1.5f) w = Mathf.Max(w, l.lat); if (y == float.MinValue || w == float.MinValue || y - w > 5.5f || c < w || c > y + 0.6f) continue;   // (the lane beside the strip, no other)
                    float by = 0.5f * (y + w) - c; asMoved.Add(m); if (Mathf.Abs(by) < 0.02f || Mathf.Abs(by) > 1.2f) continue; foreach (var q in m.pieces) for (int i = 0; i < q.Length; i++) q[i].x += by; n++;
                }
            }
            if (n > 0) Debug.Log($"[Medians] {n} arrows and words centred beside the seam strips");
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
