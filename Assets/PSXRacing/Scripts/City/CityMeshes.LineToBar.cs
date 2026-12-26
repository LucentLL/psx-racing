using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.City
{
    public static partial class CityMeshes
    {
        /// <summary>(LANES 12-25) A road's lines run on over a surveyed junction to its stop line. They ended where the old corner rule had the road's end; where the photograph has the stop line nearer to the crossing, up to 60 ft before it lay without a line (West Tyvola Road at n818). "0": as PC143.</summary>
        public static readonly bool LineToBarOn = System.Environment.GetEnvironmentVariable("PSX_CITY_LINETOBAR") != "0";
        public static int LbArms; public static float LbMetres;
        static float LbEnd(float old, float bar) { if (!LineToBarOn || bar <= 0f || bar >= old) return old; LbArms++; LbMetres += old - bar; return bar; }

        /// <summary>(tools) For every approach with a stop line: how far before it the painted lines end. The worst of the lines between the road's edges, and the yellow one; -1: no line there.</summary>
        public static string LineEndList(CityMap map, Trims world)
        {
            var inv = System.Globalization.CultureInfo.InvariantCulture; var sb = new System.Text.StringBuilder("edge\tnode\tjunction\tsignal\troad\tx\tz\tbar_m\tmouth_m\tlines\tgap_worst\tgap_yellow\tpatch\tbar\twalk\n"); var t = SurfaceTrims(map, world); EnsureMarks(map, world);
            var of = new Dictionary<int, JunctionSurfaces.Built>(); foreach (var js in JunctionSurfaces.All) if (js.Solved) foreach (int m in js.nodes) of[m] = js; var at = new List<LineModel.LineAt>(16);
            foreach (var j in CitySignals.All(map, world)) foreach (var a in j.approaches)
            {
                if (!j.signal && a.ctl != 2) continue; var e = map.edges[a.edge]; int n = a.node; bool fromA = e.a == n; float bar = (fromA ? a.sStop : e.length - a.sStop) + 0.2f, mouth = t.TrimAt(e, n); float S(float d) => fromA ? d : e.length - d; if (e.length < 12f) continue;
                of.TryGetValue(n, out var js); string kind = js == null ? "old" : js.survey ? "survey" : js.rule ? "rule" : "outline"; ReleaseStrips();
                try { if (js != null && js.survey) { SpThroughLines(map, t, js, Vector3.zero); SpCarryLines(map, t, js, Vector3.zero); SbBare(map, t, js, Vector3.zero); SpStopBars(map, t, js, Vector3.zero); } else ThroughLines(map, t, js != null ? js.ownerNode : n, Vector3.zero, false); } catch (System.Exception) { kind += "!"; }
                // the painted points of the junction's strips in this road's own frame
                var pts = new List<Vector2>(); float reach = Mathf.Min(e.length * 0.9f, Mathf.Max(mouth, bar) + 12f); var P = new List<Vector2>(); var N = new List<Vector2>(); for (float d = 0f; d <= reach; d += 0.5f) { P.Add(e.PointAt(S(d))); N.Add(LineModel.LineNormal(e, S(d))); }
                foreach (var st in throughStrips)
                {
                    if (st.half > 0.2f || (st.armA < 0 && st.armB < 0)) continue;
                    for (int q = 0; q + 1 < st.c.Count && q < st.paint.Count; q++)
                    {
                        if (!st.paint[q]) continue; int cuts = Mathf.Max(1, Mathf.CeilToInt((st.c[q + 1] - st.c[q]).magnitude / 0.5f));
                        for (int c = 0; c <= cuts; c++) { var p = Vector2.Lerp(st.c[q], st.c[q + 1], (float)c / cuts); int b = -1; float bd = 400f; for (int i = 0; i < P.Count; i++) { float dd = (P[i] - p).sqrMagnitude; if (dd < bd) { bd = dd; b = i; } } if (b >= 0) { float lat = Vector2.Dot(p - P[b], N[b]); if (Mathf.Abs(bd - lat * lat) < 1f) pts.Add(new Vector2(b * 0.5f, lat)); } }
                    }
                }
                var lay = LineModel.LayoutOf(e); var ms = MarksOf(e.index); int lines = 0, off = 0; float worst = -99f, yel = -99f; LineModel.LinesAt(e, S(Mathf.Min(e.length - 0.3f, bar + 0.6f)), at); var own = new List<int>(8); foreach (var ln in at) own.Add(ln.k);
                foreach (int k0 in own)
                {
                    // from the stop line outward: the metres on which this line should be painted and is not, up to its first paint
                    byte k = lay.kind[k0]; if (k == LineModel.KEdgeP || k == LineModel.KEdgeM) continue; bool own8 = false; bool On(float d) { own8 = false; if (ms != null) foreach (var m in ms) if (m.k == k0 && (m.style <= MkDW || m.style == MkYS) && S(d) >= m.s0 && S(d) <= m.s1) { own8 = js != null && js.survey && m.style != MkOff; return m.style != MkOff; } return true; }   // (own8: a solid or dotted stretch of the road lies on the junction by itself, SpMarkLines)
                    float miss = 0f, bare = 0f; bool found = false;
                    for (float d = bar + 0.3f; d < Mathf.Min(e.length - 0.3f, mouth + 8f); d += 0.5f)
                    {
                        float lat = float.NaN; LineModel.LinesAt(e, S(d), at); foreach (var l in at) if (l.k == k0) lat = l.lat; if (float.IsNaN(lat) || !On(d)) { bare += 0.5f; if (bare > 8f) break; continue; }
                        if (d > mouth + 0.2f || own8) { found = true; break; } foreach (var p in pts) if (Mathf.Abs(p.x - d) < 0.6f && Mathf.Abs(p.y - lat) < 0.4f) { found = true; break; } if (found) break; miss += 0.5f;
                    }
                    if (!found && bare > 8f && miss < 0.6f) { off++; continue; } lines++; worst = Mathf.Max(worst, miss); if (k == LineModel.KYellow || k == LineModel.KYellowDash) yel = Mathf.Max(yel, miss);
                }
                ReleaseStrips(); sb.Append(string.Format(inv, "{0}\t{1}\t{2}\t{3}\t{4}\t{5:0.0}\t{6:0.0}\t{7:0.0}\t{8:0.0}\t{9}\t{10:0.0}\t{11:0.0}\t{12}\t{13}\t{14}\n", a.edge, n, j.id, j.signal ? 1 : 0, e.name, a.at.x, a.at.y, bar, mouth, lines, worst, yel, lines == 0 && off > 0 ? kind + " bare" : kind, SpPaintsBar(map, n, a.edge, a.sStop) && !(js != null && js.survey && spBarOf.ContainsKey(a.edge)) ? "lost" : "yes", CitySignals.CpHasWalk(e, n) ? 1 : 0));
            }
            return sb.ToString();
        }
    }
}
