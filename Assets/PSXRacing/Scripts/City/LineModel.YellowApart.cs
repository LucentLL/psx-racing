using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.City
{
    /// <summary>
    /// THE TWO YELLOWS OF A DIVIDED ROAD NEVER CROSS (LANES-23, 12-23, only with PSX_CITY_SURVEYLANES=1; off alone: PSX_CITY_YELLOWAPART=0).
    /// Where a road parts round an island its two carriageways are drawn as wide as their lanes, and at the split node they often lie over
    /// each other (South Boulevard by n15095: four lanes north against two south, 3.4 m of overlap). Each drew its own left edge line there, so the two
    /// yellows crossed some metres off the node and crossed back: an X on the road, 200 times in the city, with the plan and without it.
    ///
    /// Here the left edge line of a carriageway gives way where it would come closer than a double yellow's 24 cm to the other one's:
    /// the two run as ONE double yellow from the node, where they meet the undivided road's own yellow, to where the carriageways have parted.
    /// A lane line the edge line comes nearer than a narrow lane to ends there (that lane opens beside the island). The pavement does not move.
    /// </summary>
    public static partial class LineModel
    {
        public static bool YellowApartOn = System.Environment.GetEnvironmentVariable("PSX_CITY_YELLOWAPART") != "0";
        const float YaPair = 0.24f, YaLaneMin = 2.3f, YaTwinMax = 16f, YaMoveMax = 4.5f, YaMoveStep = 0.6f, YaLeaveMin = 2.8f, YaEase = 0.25f, YaJoint = 0.15f;
        /// <summary>Only at these split nodes (12-23): the 75 tiles where the line gate and the fault census ran with and without it and found nothing worse
        /// within 80 m. At 77 more it cured the crossing and brought another fault (a narrow lane, a line's end, a yellow that swings too fast): those, and
        /// the 1277 nobody has judged yet, keep their lines. PSX_CITY_YELLOWAPART=all: everywhere. Node numbers hold for graph b2aa3453 alone.</summary>
        static readonly bool yaAll = System.Environment.GetEnvironmentVariable("PSX_CITY_YELLOWAPART") == "all"; const uint YaGraph = 0xb2aa3453u;
        static readonly HashSet<int> yaNodes = new HashSet<int>
        {
            190, 195, 541, 731, 770, 1051, 1063, 1070, 1493, 1613, 2536, 3035, 3068, 3262, 3399, 4271, 4361, 4387, 4402, 4674, 4751, 5099, 5100, 5425, 5462, 5463,
            5478, 5493, 5540, 5546, 5667, 5678, 5680, 5704, 5731, 5732, 5780, 5822, 5849, 6007, 6090, 6116, 6144, 6177, 6320, 6612, 6613, 6615, 6619, 6620, 6623,
            6624, 6651, 6663, 6883, 6940, 6941, 7249, 7293, 7294, 7309, 7310, 7311, 7316, 7331, 7504, 7505, 7794, 7795, 7799, 8050, 8058, 8335, 8813, 9035, 9107,
            9518, 10083, 10321, 10404, 10420, 10434, 10487, 10508, 10816, 10817, 10818, 10831, 10849, 10932, 10933, 10937, 11559, 12215, 12359, 12471, 12684,
            12756, 12889, 12890, 13105, 13129, 13140, 13141, 13155, 13171, 13172, 13174, 13224, 13225, 13405, 13748, 13977, 14210, 14212, 14819, 14820, 14821,
            14822, 14823, 14824, 14825, 14826, 14827, 14886, 14911, 15094, 15095, 17423, 20383, 20384, 20496, 20497
        };
        /// <summary>By edge: how far its left edge line gives way to the right, a value a metre from its start (null: nowhere).</summary>
        static Dictionary<int, float[]> yaMove; static readonly List<LineAt> yaTmp = new List<LineAt>(16);
        /// <summary>The roads whose left edge line gives way (for the lists).</summary>
        public static IEnumerable<int> YellowApartRoads => yaMove == null ? new int[0] : (IEnumerable<int>)yaMove.Keys;
        public static int YellowApartN, YellowApartLanes; public static float YellowApartM;

        public static void YellowApartClear() { yaMove = null; }

        static float YaAt(CityMap.Edge e, float s)
        {
            if (yaMove == null || !yaMove.TryGetValue(e.index, out var v)) return 0f; float x = Mathf.Clamp(s, 0f, v.Length - 1); int i = Mathf.Min((int)x, v.Length - 2); return Mathf.Lerp(v[i], v[i + 1], x - i);
        }

        /// <summary>The lines of a carriageway with its left edge line moved off the other's.</summary>
        static void YaApply(CityMap.Edge e, Layout lay, float s, List<LineAt> into)
        {
            float m = YaAt(e, s); if (m <= 1e-3f) return; float edge = float.NaN;
            for (int i = 0; i < into.Count; i++) if (lay.kind[into[i].k] == KEdgeP) { edge = into[i].lat - m; into[i] = new LineAt { k = into[i].k, lat = edge }; }
            if (float.IsNaN(edge)) return; int w = 0;
            for (int i = 0; i < into.Count; i++) { byte k = lay.kind[into[i].k]; if (k != KEdgeP && k != KEdgeM && into[i].lat > edge - YaLaneMin) continue; into[w++] = into[i]; }
            into.RemoveRange(w, into.Count - w);
        }

        /// <summary>Sections where that move starts, bends and ends.</summary>
        static void YaSamples(CityMap.Edge e, float sMin, float sMax, List<float> into)
        {
            if (yaMove == null || !yaMove.TryGetValue(e.index, out var v)) return; int last = -9;
            for (int i = 0; i < v.Length; i++)
            {
                bool on = v[i] > 1e-3f, edge = on != (i > 0 ? v[i - 1] > 1e-3f : on) || on != (i + 1 < v.Length ? v[i + 1] > 1e-3f : on); if (!edge && !(on && i - last >= 2)) continue;
                last = i; if (i > sMin + 0.6f && i < sMax - 0.6f) into.Add(i);
            }
        }

        static bool YaLeft(CityMap.Edge e, float s, out float lat) { LinesAt(e, s, yaTmp); var lay = LayoutOf(e); foreach (var l in yaTmp) if (lay.kind[l.k] == KEdgeP) { lat = l.lat; return true; } lat = 0f; return false; }
        // the outer edge line of the carriageway (none: far off)
        static float YaRight(CityMap.Edge e, float s) { LinesAt(e, s, yaTmp); var lay = LayoutOf(e); float lat = -99f; foreach (var l in yaTmp) if (lay.kind[l.k] == KEdgeM) lat = Mathf.Max(lat, l.lat); return lat; }
        static Vector2 YaNormal(CityMap.Edge e, float s) { if (SectionNormal(e, s, out var l)) return l; var d = e.TangentAt(s); return new Vector2(-d.y, d.x); }

        public static void YellowApart(CityMap map)
        {
            yaMove = null; YellowApartN = YellowApartLanes = 0; YellowApartM = 0f; if (!YellowApartOn) return;
            var clock = System.Diagnostics.Stopwatch.StartNew(); var line = new Dictionary<int, Vector2[]>(1024); var res = new Dictionary<int, float[]>(512);
            bool Half(CityMap.Edge e) => e.oneway && !e.roundabout && e.a != e.b && e.length > 2f && (!e.hasLset || (e.lsFlags & 1) != 0);
            // a carriageway's left edge line on the ground, a point a metre, read when it is asked for (NaN: none there; 5 m past its ends:
            // two carriageways are not cut on one line at a node)
            Vector2 LineAtM(CityMap.Edge e, int q)
            {
                int n = Mathf.CeilToInt(e.length) + 1; if (!line.TryGetValue(e.index, out var v)) { line[e.index] = v = new Vector2[n + 2]; for (int k = 0; k < v.Length; k++) v[k].y = float.NaN; }
                if (!float.IsNaN(v[q].y)) return v[q]; if (q == 0) return v[0] = LineAtM(e, 1) - e.TangentAt(0f) * 5f; if (q == n + 1) return v[q] = LineAtM(e, n) + e.TangentAt(e.length) * 5f;
                float s = Mathf.Min(q - 1, e.length); return v[q] = YaLeft(e, s, out float lat) ? e.PointAt(s) + YaNormal(e, s) * lat : new Vector2(float.NaN, 0f);
            }
            // across from c along l (the way travelled there: t): the other carriageway's left edge line, NaN none
            float Across(CityMap.Edge o, ref int at, Vector2 c, Vector2 l, Vector2 t)
            {
                int n = Mathf.CeilToInt(o.length) + 1; float P(int q) => Vector2.Dot((q == 0 ? o.PointAt(0f) - o.TangentAt(0f) * 5f : q == n + 1 ? o.PointAt(o.length) + o.TangentAt(o.length) * 5f : o.PointAt(Mathf.Min(q - 1, o.length))) - c, t);
                int k = Mathf.Clamp(at, 0, n); bool found = false; for (int g = 0; g < 600; g++) { float a0 = P(k), a1 = P(k + 1); if (a0 >= 0f && a1 < 0f) { found = true; break; } int to = a1 >= 0f ? k + 1 : k - 1; if (to < 0 || to > n) break; k = to; }
                at = k; if (!found) return float.NaN;
                for (int d = 0; d < 7; d++)
                {
                    int q = k + ((d & 1) == 1 ? (d + 1) / 2 : -d / 2); if (q < 0 || q > n) continue; Vector2 u = LineAtM(o, q), v = LineAtM(o, q + 1); float p0 = Vector2.Dot(u - c, t), p1 = Vector2.Dot(v - c, t); if (float.IsNaN(p0) || float.IsNaN(p1) || p0 < 0f || p1 >= 0f) continue;
                    return Vector2.Dot(Vector2.Lerp(u, v, p0 / (p0 - p1)) - c, l);
                }
                return float.NaN;
            }
            var near = new List<int>(16);
            // the carriageways that come the other way: from this road's own two nodes, and one road piece further
            void Twins(CityMap.Edge e)
            {
                near.Clear();
                for (int q = 0; q < 2; q++)
                    foreach (int i in map.nodeEdges[q == 0 ? e.a : e.b])
                    {
                        var o = map.edges[i]; if (i == e.index || !Half(o)) continue; bool opp = q == 0 ? o.b == e.a : o.a == e.b; if (!opp || near.Contains(i)) continue; if (Same(e, o) || Vector2.Dot(e.TangentAt(q == 0 ? 0f : e.length), o.TangentAt(q == 0 ? o.length : 0f)) < -0.85f) near.Add(i);   // (another name, but they leave the node side by side: two carriageways all the same)
                    }
                for (int k = 0, n = near.Count; k < n; k++)
                {
                    var o = map.edges[near[k]]; foreach (int nd in new[] { o.a, o.b }) foreach (int i in map.nodeEdges[nd]) { var p = map.edges[i]; if (i != e.index && Half(p) && !near.Contains(i) && Same(e, p) && (p.b == o.a || p.a == o.b)) near.Add(i); }
                }
            }
            bool Same(CityMap.Edge a, CityMap.Edge b) => a.name == b.name && (!string.IsNullOrEmpty(a.name) || a.link && b.link) || SameRefuge(a.index, b.index) || a.a == b.b && a.b == b.a;
            // the undivided road's yellow at a node, across a carriageway's section there: the middle of its pair (NaN: none, or a turn lane still open)
            float Middle(CityMap.Edge e, bool atA, Vector2 c, Vector2 l)
            {
                int n = atA ? e.a : e.b; var d = e.TangentAt(atA ? 0f : e.length); float best = 0.5f, at = float.NaN;
                foreach (int i in map.nodeEdges[n])
                {
                    var u = map.edges[i]; if (u.oneway || u.a == u.b) continue; float su = u.a == n ? 0f : u.length; float dot = Mathf.Abs(Vector2.Dot(d, u.TangentAt(su))); if (dot < best || u.name != e.name) continue;
                    LinesAt(u, su, yaTmp); var lay = LayoutOf(u); float lo = 99f, hi = -99f; foreach (var q in yaTmp) { byte k = lay.kind[q.k]; if (k != KYellow && k != KYellowDash) continue; lo = Mathf.Min(lo, q.lat); hi = Mathf.Max(hi, q.lat); }
                    if (hi < lo || hi - lo > 1f) continue; best = dot; at = Vector2.Dot(u.PointAt(su) + YaNormal(u, su) * (0.5f * (lo + hi)) - c, l);
                }
                return at;
            }
            int left1 = 0, left2 = 0, left3 = 0, left4 = 0, left5 = 0;
            if (!yaAll && map.graphHash != YaGraph) return;
            foreach (var e in map.edges)
            {
                if (!Half(e) || !yaAll && !yaNodes.Contains(e.a) && !yaNodes.Contains(e.b)) continue; Twins(e); if (near.Count == 0) continue; int n = Mathf.CeilToInt(e.length) + 1; float[] own = null, gap = null; var hint = new int[near.Count];
                for (int h = 0; h < hint.Length; h++) { var o = map.edges[near[h]]; hint[h] = o.b == e.a ? Mathf.CeilToInt(o.length) : o.a == e.b ? Mathf.CeilToInt(e.length) : Mathf.CeilToInt(0.5f * o.length); }
                for (int i = 0; i < n;)
                {
                    float s = Mathf.Min(i, e.length); if (!YaLeft(e, s, out float a)) { i++; continue; } Vector2 c = e.PointAt(s), l = YaNormal(e, s), t = new Vector2(l.y, -l.x); float best = float.NaN;
                    for (int h = 0; h < hint.Length; h++) { float u = Across(map.edges[near[h]], ref hint[h], c, l, t) - a; if (Mathf.Abs(u) < YaTwinMax && (float.IsNaN(best) || Mathf.Abs(u) < Mathf.Abs(best))) best = u; }
                    if (gap == null) { gap = new float[n]; own = new float[n]; for (int q = 0; q < n; q++) gap[q] = float.NaN; }
                    own[i] = a; gap[i] = best; int skip = float.IsNaN(best) ? 3 : Mathf.Clamp((int)((best - YaPair) * 1.5f), 1, 8); i = i < n - 3 ? Mathf.Min(i + skip, n - 3) : i + 1;   // (they come together at no more than 0.67 m a metre)
                }
                if (gap == null) continue; float[] m = null;
                for (int i = 0; i < n; i++)
                {
                    if (!(gap[i] < YaPair - 0.005f)) continue; int j = i; while (j + 1 < n && gap[j + 1] < YaPair - 0.005f) j++;
                    // who gives way: at a split node whoever stands off the undivided road's own yellow; elsewhere both alike
                    float F(int k, bool atA) { float s = atA ? 0f : e.length; Vector2 c = e.PointAt(s), l = YaNormal(e, s); float mid = Middle(e, atA, c, l); return float.IsNaN(mid) ? 0.5f : Mathf.Clamp01((own[k] - mid + 0.5f * YaPair) / Mathf.Max(0.05f, YaPair - gap[k])); }
                    bool tA = i <= 1, tB = j >= n - 2; float fA = tA ? F(0, true) : 0.5f, fB = tB ? F(n - 1, false) : 0.5f; if (tA && !tB) fB = fA; else if (tB && !tA) fA = fB;
                    if (!yaAll)
                    {
                        // whose split is it: the node it runs to, both when it runs from one to the other, else the nearer one
                        bool okA = yaNodes.Contains(e.a), okB = yaNodes.Contains(e.b); bool ok = tA && tB ? okA && okB : tA ? okA : tB ? okB : i + j < n ? okA : okB; if (!ok) { i = j; continue; }
                    }
                    if (m == null) m = new float[n];
                    for (int k = i; k <= j; k++) m[k] = Mathf.Lerp(fA, fB, j > i ? (k - i) / (float)(j - i) : 0f) * (YaPair - gap[k]);
                    // never by more than a lane, never with a jump, never onto the last lane: there the two are no halves of one road at that spot, and the line stays
                    int why = 0; for (int k = i; k <= j; k++) if (m[k] > YaMoveMax) why |= 1; bool bad = why != 0; for (int k = i; k <= j; k++) bad |= Mathf.Abs(m[k] - (k > 0 ? m[k - 1] : m[k])) > YaMoveStep; if (j < n - 1) bad |= m[j] > YaMoveStep; if (bad && why == 0) why = 2; for (int k = i; k <= j && !bad; k++) if (m[k] > 0.3f) bad |= own[k] - m[k] - YaRight(e, Mathf.Min(k, e.length)) < YaLeaveMin; if (bad) { if (why == 1) left1++; else if (why == 2) left2++; else left3++; for (int k = i; k <= j; k++) m[k] = 0f; }
                    i = j;
                }
                if (m == null) continue; bool any = false;
                // it gives way gently: 25 cm a metre at most before the two run together
                for (int k = 1; k < n; k++) m[k] = Mathf.Max(m[k], m[k - 1] - YaEase); for (int k = n - 2; k >= 0; k--) m[k] = Mathf.Max(m[k], m[k + 1] - YaEase);
                // and no bend a driver would see that was not there
                for (int i = 0; i < n; i++)
                {
                    if (m[i] <= 1e-3f) continue; int j = i; while (j + 1 < n && m[j + 1] > 1e-3f) j++; bool bend = false; int g0 = Mathf.Max(0, i - 2), g1 = Mathf.Min(n - 1, j + 2); var was = new Vector2[g1 - g0 + 1]; var now = new Vector2[g1 - g0 + 1]; var has = new bool[g1 - g0 + 1];
                    for (int k = g0; k <= g1; k++) { float s = Mathf.Min(k, e.length); if (!YaLeft(e, s, out float a)) continue; Vector2 c = e.PointAt(s), l = YaNormal(e, s); has[k - g0] = true; was[k - g0] = c + l * a; now[k - g0] = c + l * (a - m[k]); }
                    for (int k = 2; k + 2 < has.Length && !bend; k++) { if (!has[k - 2] || !has[k] || !has[k + 2]) continue; float t0 = Mathf.Abs(Vector2.SignedAngle(was[k] - was[k - 2], was[k + 2] - was[k])), t1 = Mathf.Abs(Vector2.SignedAngle(now[k] - now[k - 2], now[k + 2] - now[k])); bend = t1 > Mathf.Max(17f, t0 + 1f); }
                    if (bend) { left5++; for (int k = i; k <= j; k++) m[k] = 0f; }
                    i = j;
                }
                foreach (float x in m) any |= x > 1e-3f; if (any) res[e.index] = m;
            }
            // over a joint the line runs on: where the next piece does not give way alike, neither does
            void Off(int ei, bool atA) { if (!res.TryGetValue(ei, out var m)) return; for (int k = atA ? 0 : m.Length - 1; k >= 0 && k < m.Length && m[k] > 0f; k += atA ? 1 : -1) m[k] = 0f; }
            for (int pass = 0; pass < 4; pass++)
            {
                int off = 0;
                foreach (var e in map.edges)
                {
                    if (!Half(e)) continue; res.TryGetValue(e.index, out var m); var d = e.TangentAt(e.length);
                    foreach (int i in map.nodeEdges[e.b])
                    {
                        var o = map.edges[i]; if (i == e.index || o.a != e.b || !Half(o) || o.name != e.name || Vector2.Dot(d, o.TangentAt(0f)) < 0.85f) continue; res.TryGetValue(i, out var w); float x = m == null ? 0f : m[m.Length - 1], y = w == null ? 0f : w[0];
                        if (Mathf.Abs(x - y) > (yaAll ? YaMoveStep : YaJoint)) { Off(e.index, false); Off(i, true); off++; left4++; }
                    }
                }
                if (off == 0) break;
            }
            foreach (int k in new List<int>(res.Keys)) { bool any = false; foreach (float x in res[k]) if (x > 1e-3f) { any = true; YellowApartM += 1f; } if (!any) res.Remove(k); }
            YellowApartN = res.Count;
            yaMove = res.Count > 0 ? res : null;
            Debug.Log($"[YellowApart] left edge lines led off the other carriageway's: {YellowApartN} roads, {YellowApartM:0} m (left as they were: {left1} over a lane, {left2} by a jump, {left5} by a bend, {left3} on a last lane, {left4} at a joint), in {clock.Elapsed.TotalMilliseconds:0} ms");
        }
    }
}
