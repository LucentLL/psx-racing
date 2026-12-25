using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.City
{
    /// <summary>
    /// THE HALVES LEAVE A WIDE ROAD ON A STRAIGHT EDGE (LANES 143, 12-25). Where a two-way road opens into its two one-way halves, each half begins shifted sideways, so that its outer edge meets the
    /// road's (5.5 m at a five-lane road), and the shift faded over the speed's taper length (45 mph: 250 m) - while the half's own map line had long moved out to its place beside the median. The same
    /// distance counted twice: both halves ran 4 to 6 m too far out, over the verge and the sidewalk (Old Statesville n5045, Sunset n10329; 105 halves at 90 splits by PHOTOLANES' count, 12-25), and the
    /// road swelled where the overhead photo has straight edges. Here the shift is what is still MISSING between the half's own line and its place beside the wide road, never more than before: the
    /// outer edge runs straight on until the half's line has come out to it. Two halves without room beside each other (the road narrower than both) stay apart as far as they need. A short island: at
    /// a half with a split at both ends the larger of the two counts, not the sum. The whole cross-section moves, no lane gets narrower. PSX_CITY_SPLITSTRAIGHT.
    /// </summary>
    public static partial class LineModel
    {
        public static bool SplitStraightOn = Part143("PSX_CITY_SPLITSTRAIGHT", false);
        /// <summary>The audit's list (node, half, the shift at the split, the most taken off it, where); null: not kept.</summary>
        public static List<string> SsTell;
        public static int SsHalves; static readonly Dictionary<int, List<float[]>> ssOf = new Dictionary<int, List<float[]>>();
        const float SsMinM = 0.5f, SsSmoothM = 8f;

        static bool StraightShift(CityMap map, System.Func<CityMap.Edge, int, int> partner, int node, CityMap.Edge C, CityMap.Edge O, float offC, float offO, float out1, float shift0, float len)
        {
            float S = Mathf.Abs(shift0); if (O == null || S < SsMinM || Mathf.Sign(shift0) != out1) return false;   // (a half pulled in at a narrow road: as it was)
            if (CityMeshes.SurveyLanesOn && CityMeshes.SurveyJoinShift(C, node, shift0)) { ReShiftsPlanned++; return true; }
            float lenT = Mathf.Max(0.5f, Mathf.Min(len, ShiftRunOn ? RoomAlongShift(map, partner, C, node) : RoomAlongFloor(map, partner, C, node, 1, true, len)));
            List<(CityMap.Edge e, bool fwd, float d0)> Chain(CityMap.Edge e, float upTo)
            {
                var l = new List<(CityMap.Edge, bool, float)>(4); int from = node; float d0 = 0f;
                for (int k = 0; k < 12; k++) { bool fwd = e.a == from; l.Add((e, fwd, d0)); d0 += e.length; if (d0 >= upTo) break; int far = fwd ? e.b : e.a, pi = partner(e, far); if (pi < 0) break; var p = map.edges[pi]; if (p == e || p.a == p.b) break; e = p; from = far; }
                return l;
            }
            var ch = Chain(C, lenT); var oth = Chain(O, lenT + 30f); var q = new List<Vector2>(128); foreach (var c in oth) for (float d = 0f; d <= c.e.length; d += 2f) q.Add(c.e.PointAt(c.fwd ? d : c.e.length - d));
            { var c = oth[oth.Count - 1]; q.Add(c.e.PointAt(c.fwd ? c.e.length : 0f)); }
            float share = Mathf.Abs(offC) + Mathf.Abs(offO) > 0.5f ? Mathf.Clamp(Mathf.Abs(offC) / (Mathf.Abs(offC) + Mathf.Abs(offO)), 0.2f, 0.8f) : 0.5f, cIn = out1 > 0f ? C.lmMinus : C.lmPlus;
            int m = Mathf.CeilToInt(lenT); var v = new float[m + 1]; int j = 0, piece = 0; float most = 0f, at = 0f;
            for (int i = 0; i <= m; i++)
            {
                while (piece + 1 < ch.Count && i > ch[piece].d0 + ch[piece].e.length) piece++;
                var c = ch[piece]; float d = Mathf.Clamp(i - c.d0, 0f, c.e.length); var p = c.e.PointAt(c.fwd ? d : c.e.length - d); float best = float.MaxValue;
                for (int k = Mathf.Max(0, j - 8), hi = Mathf.Min(q.Count - 2, j + 12); k <= hi; k++) { var a = q[k]; var ab = q[k + 1] - a; float u = Mathf.Clamp01(Vector2.Dot(p - a, ab) / Mathf.Max(1e-6f, ab.sqrMagnitude)), dd = (a + ab * u - p).sqrMagnitude; if (dd < best) { best = dd; j = k; } }
                float moved = q.Count > 1 ? Mathf.Sqrt(best) * share : 0f, was = S * (1f - Smooth(i / lenT)); v[i] = Mathf.Min(was, Mathf.Max(0f, Mathf.Max(S, cIn) - moved)); if (was - v[i] > most) { most = was - v[i]; at = i; }
            }
            var r = new float[m + 1]; for (int i = 0; i <= m; i++) { int w = Mathf.Min(Mathf.FloorToInt(SsSmoothM), Mathf.Min(i, m - i)); float sum = 0f; for (int k = i - w; k <= i + w; k++) sum += v[k]; r[i] = sum / (2 * w + 1); }
            float sg = Mathf.Sign(shift0); for (int k = 0; k < ch.Count; k++)
            {
                var c = ch[k]; if (k > 0) { var b = ch[k - 1]; if (b.fwd != c.fwd) sg = -sg; }   // the shift in this piece's own frame
                int n = Mathf.Max(1, Mathf.CeilToInt(c.e.length)); var a = new float[n + 1]; for (int i = 0; i <= n; i++) { float s = c.e.length * i / n, d = c.d0 + (c.fwd ? s : c.e.length - s); if (d >= m) continue; int k0 = Mathf.FloorToInt(d); a[i] = sg * Mathf.Lerp(r[k0], r[Mathf.Min(m, k0 + 1)], d - k0); }
                if (!ssOf.TryGetValue(c.e.index, out var l)) ssOf[c.e.index] = l = new List<float[]>(2); l.Add(a);
            }
            SsHalves++; SsTell?.Add(System.FormattableString.Invariant($"{node}\te{C.index}\t{shift0:0.00}\t{most:0.00}\t{at:0}\t{lenT:0}\t{C.name}")); return true;
        }
        static CityMap.Edge OtherHalf(CityMap map, in Split sp, int c) { int i = c == 0 ? sp.b : sp.a; if (i < 0 || i >= map.edges.Length) return null; var e = map.edges[i]; return e.a == sp.node || e.b == sp.node ? e : null; }
        /// <summary>One profile an edge: where both its ends are splits, the larger shift at each place.</summary>
        static void StraightFlush(CityMap map, List<Ease>[] add)
        {
            foreach (var kv in ssOf)
            {
                var a = kv.Value[0]; for (int k = 1; k < kv.Value.Count; k++) { var b = kv.Value[k]; for (int i = 0; i < a.Length && i < b.Length; i++) if (Mathf.Abs(b[i]) > Mathf.Abs(a[i])) a[i] = b[i]; }
                float L = map.edges[kv.Key].length; (add[kv.Key] ??= new List<Ease>(2)).Add(new Ease { shift = true, fromA = true, dw = 1f, len = L + 1f, d0 = 0f, prof = a, profD0 = 0f, profDs = L / (a.Length - 1), tag = -(4000000L + kv.Key) });
            }
            if (SsHalves > 0) Debug.Log($"[City] LANES 143: {SsHalves} halves leave a wide road on a straight outer edge"); ssOf.Clear();
        }
    }
}
