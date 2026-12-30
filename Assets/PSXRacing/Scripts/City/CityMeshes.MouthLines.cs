using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.City
{
    // ======================================================================
    //  THE LAST METRES BEFORE THE STOP BAR (MEDIANS-1222, with PSX_CITY_MOUTHPLAN; PSX_CITY_MOUTHLINES=0 leaves it out). A road's ribbon,
    //  with its lines, ends at the junction's mouth, and the mouth stands as far back as the widest corner beside it needs. Where the stop
    //  bar or the crosswalk stands nearer to the crossing road than that (a slip lane's corner beside it, a skew crossing: Statesville
    //  Avenue, 19 m), the lane lines, the yellow line and the median's island all ended at the mouth and the bar lay alone on bare
    //  asphalt. The photographs carry all three on to the bar.
    //    The lines   run on over the junction's slab, cut into it, solid, at their own place along the road's own curve, up to the bar
    //                (the lanes that leave: up to the crosswalk's far side, or level with the other half's bar).
    //    The island  runs on beside them over the slab, on it like any traffic island, up to its place behind the crosswalk or level with the
    //                bar; only where the median plan has an island there, never nearer than a metre to the crossing road's edge.
    // ======================================================================
    public static partial class CityMeshes
    {
        static readonly bool MouthLinesOn = System.Environment.GetEnvironmentVariable("PSX_CITY_MOUTHLINES") != "0";
        const float MlLeastM = 0.4f;
        public static int MlArms, MlStrips, MlNoses; public static float MlNoseM;
        static readonly List<LineModel.LineAt> mlLines = new List<LineModel.LineAt>(16), mlAt = new List<LineModel.LineAt>(16);

        /// <summary>The lines of the arms of a signalised junction's slab whose bar stands on it, into <see cref="throughStrips"/>.</summary>
        static bool BarLines(CityMap map, Trims trims, int n, Vector3 origin)
        {
            if (!MouthLinesOn || !MouthPlanOn || !CrossPlanOn) return false; var cl = trims.ClusterOfNode(n); int members = cl != null ? cl.nodes.Length : 1, before = throughStrips.Count;
            for (int q = 0; q < members; q++) if (CpPatched(map, cl != null ? cl.nodes[q] : n)) return false;
            for (int q = 0; q < members; q++)
            {
                int m = cl != null ? cl.nodes[q] : n;
                foreach (int ei in map.nodeEdges[m])
                {
                    var e = map.edges[ei]; if (e.a == e.b || trims.Internal(ei) || IsJcl(e) || trims.BranchAt(e, m) >= 0) continue; var lay = LineModel.LayoutOf(e); if (lay == null || lay.m.Length == 0) continue;
                    if (!CitySignals.CpLinesEnd(map, trims, e, m, out float d)) continue; bool atA = e.a == m; float mouth = trims.TrimAt(e, m); if (MpArmMeet(e, m, out var meet)) d = Mathf.Max(d, Mathf.Min(meet.x, meet.y)); if (mouth - d < MlLeastM || mouth > e.length - 1f) continue;
                    float s0 = atA ? mouth : e.length - mouth, s1 = atA ? d : e.length - d; int noEdge = CurbNoEdgeLines(e); LineModel.LinesAt(e, s0, mlLines); var r0 = RightAt(map, trims, e, s0, out _); int got = 0;
                    foreach (var ln in mlLines)
                    {
                        byte kind = lay.kind[ln.k]; bool left = kind == LineModel.KEdgeP && e.oneway; if (kind == LineModel.KEdgeM || (kind == LineModel.KEdgeP && (!left || (noEdge & 1) != 0))) continue;   // (the outer edge lines turn off with the corner)
                        if (SpLineOff(e, ln.k, atA ? s0 + 0.3f : s0 - 0.3f)) continue; bool yellow = left || kind == LineModel.KYellow || kind == LineModel.KYellowDash; RsPaintU(e, yellow, out int slot, out float uR, out float uL);
                        if (kind == LineModel.KWhiteDash) { int read = ReadStyleAt(e, ln.k, s0); if (read == 0 || read == 2 || read == 3) { if (read != 3) got += ReadLineOn(e, ln.k, ln.lat, s0, s1, read == 2, origin, slot, uR, uL, lay.half); continue; } }   // (LANES 145) broken or dotted on the photograph: so up to the bar
                        rsPts.Clear(); rsNrm.Clear(); int steps = Mathf.Max(1, Mathf.CeilToInt(Mathf.Abs(s1 - s0) / 2f)); float lat = ln.lat;
                        for (int i = 0; i <= steps; i++)
                        {
                            float s = Mathf.Lerp(s0, s1, i / (float)steps); if (i > 0) { LineModel.LinesAt(e, s, mlAt); foreach (var l2 in mlAt) if (l2.k == ln.k && Mathf.Abs(l2.lat - lat) < 0.5f) { lat = l2.lat; break; } }
                            var t = e.TangentAt(s); var nl = i == 0 ? r0 : new Vector2(-t.y, t.x); rsPts.Add(e.PointAt(s) + nl * lat); rsNrm.Add(nl);
                        }
                        RsStrip(origin, slot, uR, uL, lay.half, rsPts, rsNrm, false); got++;
                    }
                    if (got > 0) { MlArms++; MlStrips += got; }
                }
            }
            return throughStrips.Count > before;
        }

        /// <summary>Does the island of this carriageway run on over the junction's slab, past the arm's mouth? How far from the node it then ends.</summary>
        static bool NoseOnSlab(CityMap map, Trims trims, CityMap.Edge e, int n, out float d)
        {
            d = 0f; if (!MouthLinesOn || !MouthPlanOn || !CrossPlanOn || e.a == e.b || map.nodeEdges[n].Count < 3 || CpPatched(map, n) || !trims.patch[n] || !MedianPlanLoaded(map)) return false; float mouth = SpMedianTrim(trims, e, e.a == n);
            if (NwNose(map, trims, e, n, out d)) return d < mouth + 0.6f - MlLeastM;
            if (!CitySignals.CpNoseEnd(map, trims, e, n, out d)) return false; if (MpArmMeet(e, n, out var meet)) d = Mathf.Max(d, Mathf.Max(meet.x, meet.y) + 1f); return d < mouth + 0.6f - MlLeastM;
        }
        /// <summary>A station of the strip on a junction's slab: the two halves' own edges stand for the pavement's, where the plan has an island there.</summary>
        static bool MsOnSlab(CityMap map, Trims trims, CityMap.Edge e, float s, float D, float tp, float ep, float yP, float yQ, out float ra, out float rb, out float ya, out float yb)
        {
            ra = ep; rb = D - tp; ya = yP; yb = yQ; if (!MouthLinesOn || !MouthPlanOn || !CrossPlanOn || rb - ra < MpMinM + 0.1f || (rb - ra > MsWideM && !NoseWalkOn) || !MedianPlanLoaded(map)) return false; if (s > trims.atA[e.index] + 0.6f && s < e.length - trims.atB[e.index] - 0.6f) return false;
            byte k = MedianPlanAt(e.index, s, out float a, out float b); if (k == MpUnknown || k == MpPaint || k == MpPaved || k == MpLawn || b - a < MpMinM) return false;
            if (NoseWalkOn && a > ra - 1f && b < rb + 1f) { ra = Mathf.Max(ra, a); rb = Mathf.Min(rb, b); if (rb - ra < MpMinM) return false; }   // (the photo's own island: the gap between the halves is wider than it on a slab)
            float mid = 0.5f * (ra + rb); bool slab = false; foreach (var v in msIv) if (v.own < 0 && v.d0 <= mid && v.d1 >= mid) slab = true; if (!slab) return false;
            float At(float d, float or) { foreach (var v in msIv) if (v.d0 <= d + 0.02f && v.d1 >= d - 0.02f) return Mathf.Lerp(v.y0, v.y1, v.d1 - v.d0 > 1e-4f ? Mathf.Clamp01((d - v.d0) / (v.d1 - v.d0)) : 0f); return or; }
            ya = At(ra, yP); yb = At(rb, yQ); float ym = At(mid, 0.5f * (ya + yb)), lift = Mathf.Max(0f, ym - 0.5f * (ya + yb)); ya += lift; yb += lift; return true;   // (a crowned slab does not show through the island's top)
        }
    }

    public static partial class CitySignals
    {
        static Junction CpSignalAt(CityMap map, CityMeshes.Trims trims, int n)
        {
            Ensure(map, trims); if (junctions == null) return null; if (nodeJunction == null) { var d = new Dictionary<int, Junction>(junctions.Count * 2); foreach (var jj in junctions) foreach (int m in jj.nodes) d[m] = jj; nodeJunction = d; }
            return nodeJunction.TryGetValue(n, out var j) && j.signal ? j : null;
        }
        /// <summary>The other half's bar, level on this carriageway: metres from the node.</summary>
        static bool CpTwinBar(CityMap map, Junction j, CityMap.Edge e, int n, out float d)
        {
            d = 0f; if (!e.oneway || string.IsNullOrEmpty(e.name)) return false; float best = 30f;
            foreach (var a in j.approaches)
            {
                var f = map.edges[a.edge]; if (f.index == e.index || !f.oneway || f.name != e.name) continue; CityElevation.ProjectOn(e, a.at, out float s); if (s < 0.3f || s > e.length - 0.3f) continue; var t = e.TangentAt(s); if (e.b == n) t = -t; if (Vector2.Dot(a.u, t) > -0.9f) continue;
                float x = Vector2.Distance(e.PointAt(s), a.at); if (x >= best) continue; best = x; d = e.a == n ? s : e.length - s;
            }
            return best < 30f;
        }
        /// <summary>Where an arm's lines end at a signalised junction, metres from its node: under the stop bar; on a carriageway that leaves, at the crosswalk's
        /// far side or level with the other half's bar.</summary>
        internal static bool CpLinesEnd(CityMap map, CityMeshes.Trims trims, CityMap.Edge e, int n, out float d)
        {
            d = 0f; var j = CpSignalAt(map, trims, n); if (j == null) return false;
            foreach (var a in j.approaches) if (a.edge == e.index && a.node == n) { d = (e.a == n ? a.sStop : e.length - a.sStop) + 0.2f; return true; }
            if (!e.oneway || e.a != n) return false; float f = CpFar(e, n); if (f > 0f) { d = f - 0.3f; return true; } if (!CpTwinBar(map, j, e, n, out d)) return false; d += 0.2f; return true;
        }
        /// <summary>Where the island's nose stands at a signalised junction, metres from this carriageway's node: behind the crosswalk (either half's, its far line
        /// and 0.6 m); without one level with the stop bar.</summary>
        internal static bool CpNoseEnd(CityMap map, CityMeshes.Trims trims, CityMap.Edge e, int n, out float d)
        {
            d = 0f; var j = CpSignalAt(map, trims, n); if (j == null || !e.oneway) return false; d = CpFar(e, n); var P = e.PointAt(e.a == n ? 0f : e.length); var T = e.TangentAt(e.a == n ? 0f : e.length); if (e.b == n) T = -T;
            foreach (int m in j.nodes) foreach (int fi in map.nodeEdges[m])
            {
                var f = map.edges[fi]; if (fi == e.index || f.a == f.b || !f.oneway || f.name != e.name || string.IsNullOrEmpty(e.name)) continue; var F = f.TangentAt(f.a == m ? 0f : f.length); if (f.b == m) F = -F; if (Vector2.Dot(F, T) < 0.8f) continue;
                float far = CpFar(f, m); if (far > 0f) d = Mathf.Max(d, far + Vector2.Dot(map.nodes[m] - P, T));
            }
            if (d > 0f) return true; foreach (var a in j.approaches) if (a.edge == e.index && a.node == n) { d = e.a == n ? a.sStop : e.length - a.sStop; return true; }
            return CpTwinBar(map, j, e, n, out d);
        }
    }
}
