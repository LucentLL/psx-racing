using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.City
{
    /// <summary>
    /// THE TWO HALVES RUN SIDE BY SIDE TO THE STOP BAR (MEDIANS-144). OSM lets the two lines of a divided road run together before a junction, often into one node; the
    /// photographs show the halves side by side with a raised strip between them up to the crosswalk. Drawn on the map's lines the lanes of the two halves lie on each
    /// other there and no strip fits. At every place of the list below the halves are moved outward by what is missing (half width + half width + the strip - the
    /// distance of the two lines), each its share, held from the strip's end into the junction and eased out no faster than 1 m in HaTaperM. The lines of the map stay
    /// where they are; lanes, curbs, medians, marks and traffic read the move with LineModel.Extents. Nothing gets narrower.
    /// A list, because the photograph has to show the strip and the county's pavement edge has to lie as far out as the half goes.
    /// PSX_CITY_HALVESAPART=1 on (OFF by default).
    /// </summary>
    public static partial class LineModel
    {
        public static bool HalvesApartOn = System.Environment.GetEnvironmentVariable("PSX_CITY_HALVESAPART") == "1";
        /// <summary>The half that comes to (or leaves) the junction, the other half, the half's end at the junction (0 a, 1 b), the metres from there to the strip's end,
        /// the first half's share of the move, the room wanted between the two halves.</summary>
        const string HaData = "";
        const float HaTaperM = 20f, HaReachM = 170f, HaRoundM = 8f;
        /// <summary>Tools: a line a station: place, d, edge, s, the move, what was missing.</summary>
        public static List<string> HaTell; public static int HaPlaces;

        static void BuildHalvesApart(CityMap map, System.Func<CityMap.Edge, int, int> partner)
        {
            HaPlaces = 0; if (!HalvesApartOn) return; string t = HaData; var inv = System.Globalization.CultureInfo.InvariantCulture; var got = new Dictionary<int, float[]>();
#if UNITY_EDITOR
            string f = System.Environment.GetEnvironmentVariable("PSX_HA_FILE"); if (!string.IsNullOrEmpty(f)) t = System.IO.File.ReadAllText(f); HaTell = new List<string>();
#endif
            foreach (var row in t.Split('\n', ';'))
            {
                var q = row.Trim().Split(' '); if (q.Length < 6 || q[0].StartsWith("#")) continue; int e = int.Parse(q[0], inv), o = int.Parse(q[1], inv); if (e >= map.edges.Length || o >= map.edges.Length) continue; var E = map.edges[e]; var O = map.edges[o];
                if (!E.oneway || !O.oneway) { Debug.LogWarning($"[City] halves apart {row.Trim()}: the map changed, left out"); continue; }
                int n = q[2] == "0" ? E.a : E.b; float stop = float.Parse(q[3], inv), share = Mathf.Clamp01(float.Parse(q[4], inv)), room = float.Parse(q[5], inv);
                int m = (map.nodes[O.a] - map.nodes[n]).sqrMagnitude < (map.nodes[O.b] - map.nodes[n]).sqrMagnitude ? O.a : O.b; var X = GoreWalk(map, partner, E, n, 1f, HaReachM); var Y = GoreWalk(map, partner, O, m, 1f, HaReachM); if (X.Count < 8 || Y.Count < 8) continue;
                int sx = HaSide(X, Y), sy = HaSide(Y, X); if (HaMove(X, Y, sx, sy, stop, share, room, got, e) | HaMove(Y, X, sy, sx, stop, 1f - share, room, got, e)) HaPlaces++;
            }
            foreach (var kv in got)
            {
                var e = map.edges[kv.Key]; var l = new List<Ease>(e.lmEase ?? new Ease[0]) { new Ease { shift = true, fromA = true, dw = 1f, len = e.length + 1f, d0 = 0f, prof = kv.Value, profD0 = 0f, profDs = e.length / (kv.Value.Length - 1), tag = -(5000000L + e.index) } }; e.lmEase = l.ToArray();
            }
            if (HaPlaces > 0) Debug.Log($"[City] MEDIANS 144: the halves moved apart at {HaPlaces} junction mouths ({got.Count} edges)");
        }
        /// <summary>On which side of the first half (its frame away from the junction, +1 left) the other one lies: where they are well apart.</summary>
        static int HaSide(List<GoreSt> X, List<GoreSt> Y)
        {
            float most = 0f; int s = 1; for (int i = 0; i < X.Count && i <= 60; i++) { HaNear(Y, X[i].p, Mathf.Min(i, Y.Count - 1), 40, out var at, out _); float d = Vector2.Dot(at - X[i].p, X[i].left); if (Mathf.Abs(d) > Mathf.Abs(most) + 0.05f) { most = d; s = d > 0f ? 1 : -1; } } return s;
        }
        static int HaNear(List<GoreSt> Y, Vector2 p, int j, int w, out Vector2 at, out float u)
        {
            float best = float.MaxValue; int k0 = j; at = Y[j].p; u = 0f; for (int k = Mathf.Max(0, j - w), hi = Mathf.Min(Y.Count - 2, j + w); k <= hi; k++) { var a = Y[k].p; var ab = Y[k + 1].p - a; float v = Mathf.Clamp01(Vector2.Dot(p - a, ab) / Mathf.Max(1e-6f, ab.sqrMagnitude)), d = (a + ab * v - p).sqrMagnitude; if (d < best) { best = d; k0 = k; at = a + ab * v; u = v; } } return k0;
        }
        static bool HaMove(List<GoreSt> X, List<GoreSt> Y, int sx, int sy, float stop, float share, float room, Dictionary<int, float[]> got, int place)
        {
            int n = X.Count, j = 0; var need = new float[n]; int i0 = Mathf.Clamp(Mathf.RoundToInt(stop), 0, n - 1); bool gone = false;
            for (int i = i0; i < n && !gone; i++)
            {
                j = HaNear(Y, X[i].p, i == i0 ? Mathf.Min(i, Y.Count - 1) : j, i == i0 ? 30 : 6, out var at, out float u); if (j >= Y.Count - 2 && u > 0.999f) { gone = true; break; }
                float D = Vector2.Dot(at - X[i].p, X[i].left) * sx, a = sx > 0 ? X[i].plus : X[i].minus, b = sy > 0 ? Mathf.Lerp(Y[j].plus, Y[j + 1].plus, u) : Mathf.Lerp(Y[j].minus, Y[j + 1].minus, u); need[i] = Mathf.Max(0f, share * (a + b + room - D));
            }
            for (int i = 0; i < i0; i++) need[i] = need[i0]; float most = 0f; foreach (float v in need) most = Mathf.Max(most, v); if (most < 0.02f) return false;
            var r = new float[n]; for (int i = 0; i < n; i++) r[i] = need[i];
            for (int pass = 0; pass < 3; pass++)
            {
                for (int i = 1; i < n; i++) r[i] = Mathf.Max(r[i], r[i - 1] - 1f / HaTaperM); for (int i = n - 2; i >= 0; i--) r[i] = Mathf.Max(r[i], r[i + 1] - 1f / HaTaperM); for (int i = 0; i < n; i++) r[i] = Mathf.Min(r[i], (n - 1 - i) / HaTaperM + (n < HaReachM ? 0.3f : 0f));
                var z = new float[n]; for (int i = 0; i < n; i++) { float sum = 0f, ws = 0f; for (int k = Mathf.Max(0, i - (int)HaRoundM); k <= Mathf.Min(n - 1, i + (int)HaRoundM); k++) { float w = HaRoundM + 1f - Mathf.Abs(k - i); sum += w * r[k]; ws += w; } z[i] = sum / ws; }
                if (pass == 2) { r = z; break; } for (int i = 0; i < n; i++) r[i] = z[i] + Mathf.Max(0f, need[i] - z[i]);
            }
            for (int i = 0; i < n; i++)
            {
                var e = X[i].e; HaTell?.Add(System.FormattableString.Invariant($"{place}\t{i}\t{e.index}\t{X[i].s:0.00}\t{sx}\t{r[i]:0.000}\t{need[i]:0.000}\t{X[i].plus:0.000}\t{X[i].minus:0.000}"));
            }
            for (int i = 0; i < n;)
            {
                var e = X[i].e; int k = i; while (k + 1 < n && X[k + 1].e == e) k++; bool fwd = k > i ? X[k].s > X[i].s : true; int c = Mathf.Max(2, Mathf.CeilToInt(e.length) + 1); if (!got.TryGetValue(e.index, out var p)) got[e.index] = p = new float[c]; float sg = (fwd ? 1f : -1f) * -sx;
                for (int g = 0; g < c; g++) { float s = e.length * g / (c - 1), v = Mathf.Clamp(i + (fwd ? s - X[i].s : X[i].s - s), 0f, k + 1f); float h = Mathf.Lerp(r[Mathf.Min(n - 1, (int)v)], r[Mathf.Min(n - 1, (int)v + 1)], v - (int)v) * sg; if (Mathf.Abs(h) > Mathf.Abs(p[g])) p[g] = h; }
                i = k + 1;
            }
            return true;
        }
    }
}
