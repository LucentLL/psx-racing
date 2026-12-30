using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.City
{
    /// <summary>
    /// FIVE LANES IN 51 FEET (LANES 144, 12-25; asked by GROUND for the undivided side of a split, South Boulevard at n12883: 2 + turn lane + 2 in 15.6 m). Every lane of ours is 12 ft wide, and the pavement never
    /// ends inside the lanes: a road whose lanes the photograph shows, on a narrower pavement, was drawn wider than it is. Where the lanes of an undivided road were READ from a photograph and the county's
    /// edges lie closer together than twelve feet a lane need, the lanes share the real width, never under 10 ft each. The number of lanes never changes here. A piece ends as wide as the next one of the road begins.
    /// PSX_CITY_TIGHTLANES.
    /// </summary>
    public static partial class LineModel
    {
        public static bool TightLanesOn = Part143("PSX_CITY_TIGHTLANES", true);
        const float TlLeast = 0.3f, TlOpen = 15f; const int TlRound = 6;
        sealed class TlSqz { public float[] p, m, c, g, at, gap; public float yc; public float[][] yl, yw; }   // what comes off each side, a station a metre
        static Dictionary<int, TlSqz> tlSq;
        /// <summary>(tools) edge, node a and b, road, lanes, our width and the survey's in the middle, the narrowest lane now.</summary>
        public static readonly List<string> TlList = new List<string>();

        static void TlExt(CityMap.Edge e, float s, ref float eMinus, ref float ePlus) { if (tlSq.TryGetValue(e.index, out var q)) { if (q.g != null) { LrExt(e, q, s, ref eMinus, ref ePlus); return; } ePlus -= StLerp(e, q.p, s); eMinus -= StLerp(e, q.m, s); } }
        /// <summary>The lines keep their share of the width between the two edges.</summary>
        static void TlLines(CityMap.Edge e, float s, List<LineAt> into, List<LineAt> hid)
        {
            if (!tlSq.TryGetValue(e.index, out var q)) return; if (q.g != null) { LrLines(e, q, s, into); LrLines(e, q, s, hid); return; } float a = StLerp(e, q.p, s), b = StLerp(e, q.m, s); if (a + b < 1e-3f) return; Extents(e, s, out float eM, out float eP); float w = eM + eP, f = w / (w + a + b), o0 = -eM - b;
            // (LANES 145) a hatched strip between the directions gives first: seven feet of paint may become three, a lane may not
            float c = q.c == null ? 0f : Mathf.Min(StLerp(e, q.c, s), a + b), c0 = 0f, c1 = 0f; bool strip = c > 0.02f && TlStrip(e, into, out c0, out c1);
            float all = w + a + b, fl = strip ? (w - (c1 - c0 - c)) / Mathf.Max(1f, all - (c1 - c0)) : f, n0 = -eM + (c0 - o0) * fl, n1 = n0 + (c1 - c0 - c);
            float To(float x) => !strip ? -eM + (x - o0) * f : x <= c0 ? -eM + (x - o0) * fl : x >= c1 ? n1 + (x - c1) * fl : n0 + (x - c0) * (n1 - n0) / Mathf.Max(0.1f, c1 - c0);
            void Do(List<LineAt> l) { if (l != null) for (int i = 0; i < l.Count; i++) { var x = l[i]; x.lat = To(x.lat); l[i] = x; } }
            Do(into); Do(hid);
        }
        /// <summary>The strip between the two directions' yellow lines, over a metre wide; false: none here.</summary>
        static bool TlStrip(CityMap.Edge e, List<LineAt> l, out float c0, out float c1)
        {
            c0 = c1 = 0f; if (l == null) return false; var lay = LayoutOf(e); float best = 1f; var y = new List<float>(4);
            foreach (var x in l) if (x.k >= 0 && x.k < lay.kind.Length && (lay.kind[x.k] == KYellow || lay.kind[x.k] == KYellowDash)) y.Add(x.lat);
            y.Sort(); for (int i = 1; i < y.Count; i++) if (y[i] - y[i - 1] > best) { best = y[i] - y[i - 1]; c0 = y[i - 1]; c1 = y[i]; }
            return best > 1f;
        }
        static void TlSamples(CityMap.Edge e, float sMin, float sMax, List<float> into)
        {
            if (!tlSq.TryGetValue(e.index, out var q)) return; int n = Mathf.CeilToInt(e.length / 4f); bool Turns(float[] a, float s) => Mathf.Abs(StLerp(e, a, Mathf.Max(0f, s - 4f)) - StLerp(e, a, Mathf.Min(e.length, s + 4f))) > 0.01f;
            for (int i = 0; i <= n; i++) { float s = e.length * i / n; if (s > sMin + 0.3f && s < sMax - 0.3f && (Turns(q.p, s) || Turns(q.m, s) || (q.g != null && (Turns(q.g, s) || Turns(q.at, s) || (q.gap != null && Turns(q.gap, s)) || LrYellowTurns(q, s, Turns))))) into.Add(s); }
        }
        static float[] TlSmooth(float[] v, int round = TlRound)
        {
            int m = v.Length - 1; var lo = new float[m + 1]; for (int i = 0; i <= m; i++) { float x = v[i]; for (int k = Mathf.Max(0, i - round); k <= Mathf.Min(m, i + round); k++) x = Mathf.Min(x, v[k]); lo[i] = x; }
            var r = KcSmooth(lo); return r;
        }

        internal static void BuildTightLanes(CityMap map)
        {
            tlSq = null; TlList.Clear(); if (!TightLanesOn || !CityMeshes.SurveyLanesOn) return; var clock = System.Diagnostics.Stopwatch.StartNew(); var D = new Dictionary<int, TlSqz>(); var tmp = new List<LineAt>(12); var inv = System.Globalization.CultureInfo.InvariantCulture;
            foreach (var e in map.edges)
            {
                bool rule = CityMeshes.SlRule.Contains(e.index), asked = rule || CityMeshes.SlTight.Contains(e.index);   // (LANES 145) the plan names it: both edges and the lanes stand in the photograph
                if (e.plan == null || e.a == e.b || (e.oneway && !asked) || e.link || e.tunnel || (e.bridge && !asked) || e.roundabout || e.cls >= 5 || e.length < 2f || !(rule || CityMeshes.SurveySeenLanes(e)) || e.index == 723) continue;   // 723 Dalton Avenue: the end of Duls Lane lies on its full width
                if (rule && LrBuild(e, D)) continue;   // (MEDIANS 145) the plan says how wide a lane is here
                int m = Mathf.Max(1, Mathf.CeilToInt(e.length)); var p = new float[m + 1]; var q = new float[m + 1]; float[] st = null; bool any = false;
                for (int i = 0; i <= m; i++)
                {
                    float s = e.length * i / m, tp = EdgeAt(e.plan.tp, s, e.length), tm = EdgeAt(e.plan.tm, s, e.length); if (float.IsNaN(tp) || float.IsNaN(tm)) continue; Extents(e, s, out float eM, out float eP); float dP = eP - tp, dM = eM - tm, over = dP + dM; if (over < TlLeast) continue;
                    LinesAt(e, s, tmp); tmp.Sort((x, y) => x.lat.CompareTo(y.lat)); int n = 0; float least = 99f; for (int k = 1; k < tmp.Count; k++) { float g = tmp[k].lat - tmp[k - 1].lat; int two = asked ? Mathf.Max(1, Mathf.RoundToInt(g / RoadProfiles.LaneM)) : 1; if (g > 0.6f) n += two; if (g > 2.5f) least = Mathf.Min(least, g / two); }   /* (an exit lane has no lane line in this list: a gap of two lanes) */ if (n < 1 || least > 90f) continue;
                    float cs = 0f, c0 = 0f, c1 = 0f; if (rule && !e.oneway && TlStrip(e, tmp, out c0, out c1) && (e.lsHatch || CityMeshes.StripKindAt(e, s) >= 23)) { cs = Mathf.Clamp(c1 - c0 - 0.9f, 0f, over); if (cs > 0.05f) { n--; st ??= new float[m + 1]; st[i] = cs; } else cs = 0f; }
                    float w = eM + eP - (cs > 0f ? c1 - c0 : 0f), can = Mathf.Min(w - KcGutters - KcLaneM * n, w * (1f - KcLaneM / least)), give = cs + Mathf.Max(0f, Mathf.Min(over - cs, can)); if (give < 0.05f) continue;
                    float a = Mathf.Max(0f, dP), b = Mathf.Max(0f, dM), f = give / Mathf.Max(1e-3f, a + b); p[i] = a * f; q[i] = b * f; any = true;
                }
                if (!any) continue; D[e.index] = new TlSqz { p = TlSmooth(p, rule ? 2 : TlRound), m = TlSmooth(q, rule ? 2 : TlRound), c = st == null ? null : TlSmooth(st, rule ? 2 : TlRound) };
            }
            // over a plain joint the edges go on: both pieces give the less of the two there; where the next piece gives nothing (another way, a bridge, a split whose halves keep their place) it runs out toward it, 1 in 15
            float End(TlSqz z, bool atA, bool plus) { var v = plus ? z.p : z.m; return v[atA ? 0 : v.Length - 1]; }
            var cap = new Dictionary<long, float>(); long Key(int e, bool atA, bool plus) => ((long)e << 2) | (atA ? 0L : 1L) | (plus ? 0L : 2L);
            foreach (var kv in D)
            {
                if (kv.Value.g != null) continue; var e = map.edges[kv.Key];
                foreach (bool atA in new[] { true, false })
                {
                    int nd = atA ? e.a : e.b; var es = map.nodeEdges[nd]; if (es.Count > 2 && AllRuled(es)) continue; CityMap.Edge o = null; int roads = 0, halves = 0; foreach (int i in es) { var y = map.edges[i]; if (y == e || y.a == y.b) continue; roads++; o = y; if (y.oneway && !y.link) halves++; }
                    if (roads >= 2 && !(roads == 2 && halves == 2 && !(KeepCurbOn && kcGo.Contains(nd)))) continue;   // a junction: the edges run into its mouth as they are; a split with straight curbs starts from these edges
                    foreach (bool plus in new[] { true, false })
                    {
                        float c = 0f; if (roads == 1 && D.TryGetValue(o.index, out var z)) { bool oa = o.a == nd; c = Mathf.Min(End(kv.Value, atA, plus), End(z, oa, oa != atA ? plus : !plus)); }
                        cap[Key(kv.Key, atA, plus)] = c;
                    }
                }
            }
            int worst = 0;
            foreach (var kv in D)
            {
                var e = map.edges[kv.Key]; int m = kv.Value.p.Length - 1; float ds = e.length / m;
                foreach (bool plus in new[] { true, false }) { var v = plus ? kv.Value.p : kv.Value.m; foreach (bool atA in new[] { true, false }) if (cap.TryGetValue(Key(kv.Key, atA, plus), out float c)) for (int i = 0; i <= m; i++) v[i] = Mathf.Min(v[i], c + (atA ? i : m - i) * ds / TlOpen); }
                int h = m / 2; Extents(e, e.length * h / m, out float eM, out float eP); LinesAt(e, e.length * h / m, tmp); float g = kv.Value.p[h] + kv.Value.m[h], w = eM + eP, lane = 99f; tmp.Sort((x, y) => x.lat.CompareTo(y.lat)); for (int k = 1; k < tmp.Count; k++) { float x = tmp[k].lat - tmp[k - 1].lat; if (x > 2.5f) lane = Mathf.Min(lane, x * (w - g) / w); }
                if (lane < 3.2f) worst++; TlList.Add(string.Format(inv, "{0}\t{1}\t{2}\t{3}\t{4}\t{5:0.0}\t{6:0.0}\t{7:0.00}\t{8:0}", e.index, e.a, e.b, e.name, e.lanes, w, w - g, lane, e.length));
            }
            if (D.Count > 0) tlSq = D; LrJointLog(); Debug.Log("[City] LANES 144: " + D.Count + " pieces of undivided roads share the surveyed width among the lanes read from the photographs, " + worst + " of them with lanes under 10.5 ft, " + clock.ElapsedMilliseconds + " ms");
        }
        /// <summary>(LANES 145) every road at the joint follows the survey: no hand-over between two rules is needed there.</summary>
        static bool AllRuled(List<int> es) { foreach (int i in es) if (!CityMeshes.SlRule.Contains(i)) return false; return true; }
        static float EdgeAt(float[] v, float s, float len) => v == null ? float.NaN : CityMeshes.EdgePlan.At(v, s, len);
    }
}
