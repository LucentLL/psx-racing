using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.City
{
    /// <summary>LANES-13 (12-23): THE BROKEN LINES' RHYTHM ALONG A STREET, with a lane plan on (PSX_CITY_SURVEYLANES; PSX_CITY_LANEPHASE=0 takes
    /// it off). The dash phase ran on along a road only through plain joints; at every side street and crossing it began again, so where the
    /// lines run on across the mouth one gap came out too long or too short, and at the lights the first dash past the crosswalk stood
    /// anywhere up to 9 m from it. Now the phase runs on through every junction the road passes without stopping, and between two places where
    /// the road's lines really end (a signal, a stop, the head of a T) the dashes are spaced so that one begins right at each end: the cycle
    /// is stretched by 7 % at most. Where the block is too short for that, the departing lanes' first dash reaches back to the crosswalk.</summary>
    public static partial class CityMeshes
    {
        static readonly bool lanePhaseEnv = System.Environment.GetEnvironmentVariable("PSX_CITY_LANEPHASE") != "0";
        public static bool LanePhaseOn => SurveyLanesOn && lanePhaseEnv;
        static CityMap lpMap; static float[] lpOff, lpDir;
        static readonly List<(int edge, bool atA, float from)> lpEnds = new List<(int, bool, float)>();
        public static int LpChains, LpThrough, LpSpaced, LpEnds, LpLeads;
        const float LpStretch = 0.07f;

        static void LanePhaseReapply(CityMap map)
        {
            if (!LanePhaseOn || lpMap != map || lpOff == null) return;
            foreach (var e in map.edges) if (lpDir[e.index] != 0f) { e.vOff = lpOff[e.index]; e.vDir = lpDir[e.index]; }
        }

        /// <summary>The arm the road goes on in past a junction, or -1; <paramref name="stops"/>: it does, but its lines end there.</summary>
        static int LpPartner(CityMap map, Trims t, CityMap.Edge e, int node, out bool stops)
        {
            stops = false;
            if (t.mitre[node])
            {
                int o = t.throughA[node] == e.index ? t.throughB[node] : t.throughB[node] == e.index ? t.throughA[node] : -1;
                return o < 0 || o == e.index || map.edges[o].a == map.edges[o].b ? -1 : o;
            }
            int Best(CityMap.Edge q)
            {
                int bi = -1; float bs = -0.7f; var dq = OutDir(q, node); string kq = RoadKey(q.name);
                foreach (int oi in map.nodeEdges[node])
                {
                    var o = map.edges[oi]; if (oi == q.index || o.a == o.b || o.link || o.oneway != q.oneway || IsJcl(o)) continue;
                    if (q.oneway && (q.b == node) != (o.a == node)) continue;
                    float sc = Vector2.Dot(dq, OutDir(o, node)) - (kq.Length > 0 && kq == RoadKey(o.name) ? 0.3f : 0f);
                    if (sc < bs) { bs = sc; bi = oi; }
                }
                return bi;
            }
            if (e.link || IsJcl(e)) return -1;
            int p = Best(e); if (p < 0 || Best(map.edges[p]) != e.index) return -1;
            int ctl = CitySignals.ControlAt(map, t, node, e.index, p, out bool ts);
            if (ctl == 4 || ctl == 3 || ts) { stops = true; return -1; }
            // a road with broken lines that goes on in one with none (n921: four lanes out of two): they begin here
            if (LpBroken(e) != LpBroken(map.edges[p])) { stops = true; return -1; }
            // where the junction does not carry the lines across, they end on both sides of it (n1292, n5507)
            if (!LpCarried(map, t, e, map.edges[p], node)) { stops = true; return -1; }
            return p;
        }

        static bool LpBroken(CityMap.Edge e) { var lay = LineModel.LayoutOf(e); if (lay != null) foreach (byte kd in lay.kind) if (kd == LineModel.KWhiteDash) return true; return false; }

        /// <summary>Are the lines of this pair of arms drawn across the junction? (ThroughLines' own conditions)</summary>
        static bool LpCarried(CityMap map, Trims t, CityMap.Edge e, CityMap.Edge p, int node)
        {
            if (!t.patch[node] || t.ClusterOfNode(node) != null || CrossingsOn && CrossingFan(t, node)) return true;
            var list = map.nodeEdges[node]; if (list.Count < 3 || list.Count > 4) return false;
            var dA = OutDir(e, node); var dB = OutDir(p, node); int cls = Mathf.Min(e.cls, p.cls);
            foreach (int oi in list)
            {
                var o = map.edges[oi]; if (oi == e.index || oi == p.index || o.a == o.b) continue;
                var ds = OutDir(o, node); if (o.roundabout || o.cls > cls || Mathf.Abs(Vector2.Dot(ds, dA)) > 0.5f || Mathf.Abs(Vector2.Dot(ds, dB)) > 0.5f) return false;
            }
            return !FanOnStructure(map, t, node);
        }

        /// <summary>How far from the node the road's broken lines may begin (past the crosswalk where there is one), or -1 where nothing ends them.</summary>
        static float LpEndAt(CityMap map, Trims t, CityMap.Edge e, int node)
        {
            if (map.nodeEdges[node].Count < 3 || t.mitre[node] || t.Internal(e.index) || t.BranchAt(e, node) >= 0) return -1f;
            float cw = CitySignals.CrosswalkOuterM(map, t, e, node), d = t.TrimAt(e, node) + (cw > 0f ? cw + 0.25f : 0f);
            return d < 0.45f * e.length ? d : -1f;
        }

        static void LanePhaseEnsure(CityMap map, Trims rule)
        {
            if (!LanePhaseOn || rule == null || map == null) return;
            if (rule.control != null) rule = rule.control;
            if (lpMap == map) return;
            int ne = map.edges.Length; lpMap = map; lpOff = new float[ne]; lpDir = new float[ne]; lpEnds.Clear(); LpChains = LpThrough = LpSpaced = LpEnds = LpLeads = 0;
            var seen = new bool[ne]; var ch = new List<(int e, bool fwd)>(64);
            bool Street(CityMap.Edge e) => e.a != e.b && !e.link && e.cls < 5;
            for (int i = 0; i < ne; i++)
            {
                var e0 = map.edges[i]; if (seen[i] || !Street(e0)) continue;
                int cur = i, entry = e0.a, guard = 0; bool ring = false;
                for (;;)
                {
                    int p = LpPartner(map, rule, map.edges[cur], entry, out _); if (p == i) { ring = true; break; }
                    if (p < 0 || seen[p] || !Street(map.edges[p]) || ++guard > ne) break;
                    var pe = map.edges[p]; entry = pe.a == entry ? pe.b : pe.a; cur = p;
                }
                if (ring) { cur = i; entry = e0.a; }
                ch.Clear(); int first = entry, last = entry, through = 0; guard = 0;
                while (cur >= 0 && !seen[cur] && Street(map.edges[cur]) && ++guard <= ne)
                {
                    var e = map.edges[cur]; seen[cur] = true; bool fwd = entry == e.a; ch.Add((cur, fwd)); int exit = fwd ? e.b : e.a; last = exit;
                    cur = LpPartner(map, rule, e, exit, out _); entry = exit; if (cur >= 0 && !rule.mitre[exit]) through++;
                }
                if (ring || ch.Count == 0) continue;   // (a ring keeps the phase ChainContinuity gave it)
                var eF = map.edges[ch[0].e]; var eL = map.edges[ch[ch.Count - 1].e]; float tot = 0f; foreach (var c in ch) tot += map.edges[c.e].length;
                float a0 = LpEndAt(map, rule, eF, first), a1 = LpEndAt(map, rule, eL, last);
                if (through == 0 && a0 < 0f && a1 < 0f) continue;
                // V(x) = (x - x0) / (k 12.192): a dash is the first quarter of each repeat
                float x0, k = 1f; LpChains++; LpThrough += through;
                if (a0 >= 0f && a1 >= 0f)
                {
                    float D = tot - a1 - a0; int n = Mathf.Max(1, Mathf.RoundToInt(D / RoadVTile - 0.25f)); float kk = D / ((n + 0.25f) * RoadVTile);
                    x0 = a0; if (Mathf.Abs(kk - 1f) <= LpStretch) { k = kk; LpSpaced++; }
                }
                else if (a0 >= 0f) x0 = a0;
                else if (a1 >= 0f) x0 = tot - a1 - 0.25f * RoadVTile;
                else x0 = 0f;
                float X = 0f;
                foreach (var (ei, fwd) in ch)
                {
                    var e = map.edges[ei]; lpDir[ei] = (fwd ? 1f : -1f) / k; lpOff[ei] = Mathf.Repeat(((fwd ? X : X + e.length) - x0) / k, RoadVTile); X += e.length;
                }
                if (a0 >= 0f) { lpEnds.Add((eF.index, ch[0].fwd, a0)); LpEnds++; }
                if (a1 >= 0f) { lpEnds.Add((eL.index, !ch[ch.Count - 1].fwd, a1)); LpEnds++; }
            }
            LanePhaseReapply(map);
            Debug.Log($"[LanePhase] broken lines: {LpChains} runs of street, on through {LpThrough} junctions; {LpEnds} ends, {LpSpaced} runs spaced to begin with a dash at both");
        }

        /// <summary>The departing lanes' first dash reaches back to where the lines may begin, where the spacing alone does not do it.</summary>
        static void LanePhaseLeads(CityMap map, Trims t)
        {
            if (!LanePhaseOn) return;
            LanePhaseEnsure(map, t);
            foreach (var (ei, atA, from) in lpEnds)
            {
                var e = map.edges[ei]; var lay = LineModel.LayoutOf(e); if (lay == null || lay.m.Length == 0 || e.oneway && !atA) continue;
                float mid = float.NaN;
                if (!e.oneway)
                {
                    float lo = float.MaxValue, hi = float.MinValue;
                    for (int k = 0; k < lay.m.Length; k++) if (lay.kind[k] == LineModel.KYellow || lay.kind[k] == LineModel.KYellowDash) { lo = Mathf.Min(lo, lay.m[k]); hi = Mathf.Max(hi, lay.m[k]); }
                    if (lo > hi) continue; mid = 0.5f * (lo + hi);
                }
                // from the end into the road: metres to where the first whole dash is over
                float s0 = atA ? from : e.length - from, v = (e.vOff + e.vDir * s0) / RoadVTile, up = (atA ? 1f : -1f) * e.vDir, f = Mathf.Repeat(up > 0f ? v : 0.25f - v, 1f);
                if (f < 0.04f || f > 0.96f) continue;   // (it begins with a dash)
                float reach = f < 0.25f ? 0.25f * RoadVTile : (1.25f - f) * RoadVTile / Mathf.Abs(e.vDir);   // what is left of a dash: a whole one
                reach = Mathf.Min(reach, e.length - from - 1f); if (reach < 1f) continue;
                for (int k = 0; k < lay.m.Length; k++)
                {
                    if (lay.kind[k] != LineModel.KWhiteDash || !e.oneway && (lay.m[k] > mid) != atA) continue;
                    AddMark(new PaintMark { style = MkLS, edge = ei, s0 = atA ? s0 : s0 - reach, s1 = atA ? s0 + reach : s0, k = k, what = "first dash" }); LpLeads++;
                }
            }
        }
    }

    public static partial class CitySignals
    {
        /// <summary>From an arm's mouth to the far edge of its crosswalk (0: none).</summary>
        public static float CrosswalkOuterM(CityMap map, CityMeshes.Trims trims, CityMap.Edge e, int node)
        {
            float b = CrosswalkStopBack(map, trims, e, node); return b > 0f ? b - StopBackM - 0.5f * BarM : 0f;
        }
    }
}
