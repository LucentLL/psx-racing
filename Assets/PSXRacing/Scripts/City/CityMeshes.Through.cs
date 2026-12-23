using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.City
{
    public static partial class CityMeshes
    {
        /// <summary>Round J2 fix (12-08, PSX_CITY_JTHRU, review D1): the lanes LineModel's through pass found not to run
        /// on across the box (LineModel.ThruTurnAdd: an approach's inner lane landing on the far arm's oncoming lanes,
        /// its outer lane landing past the far curb; OSM's turn:lanes silent there) get what a real turn lane has
        /// (MUTCD 3B.20 / 3B.04): a turn arrow and ONLY before the stop bar (TurnMarks' own group and place) and a solid
        /// lane line between it and the through lanes over the last <see cref="LineModel.ThruLsM"/>. The same roads as
        /// TurnMarks (tier 1-2, not freeways).</summary>
        public static int ThruMarkGroups, ThruMarkLines, ThruMarkSkipped;

        static void ThroughTurnMarks(CityMap map, Trims t)
        {
            ThruMarkGroups = ThruMarkLines = ThruMarkSkipped = 0;
            if (LineModel.ThruTurnAdd.Count == 0) return;
            var ws = new List<int>(6);
            foreach (var kv in LineModel.ThruTurnAdd)
            {
                int ei = (int)(kv.Key >> 1);
                if (ei < 0 || ei >= map.edges.Length) continue;
                var e = map.edges[ei];
                bool forward = (kv.Key & 1) != 0;
                int left = kv.Value & 0xFF, right = (kv.Value >> 8) & 0xFF, add = left | right;
                if (e.a == e.b || e.oneway || !e.hasLset || add == 0) { ThruMarkSkipped++; continue; }
                if (CityTier.Of(e) > 2 || (!e.link && e.cls >= 5)) { ThruMarkSkipped++; continue; }
                if (TurnLanesOn && TurnLanesOf(e, forward) != null) { TL.thruSkipped++; continue; }   // DOT-3: the map's own arrows stand there
                TurnOnly(e, out int fwd, out int bwd, out int nF, out int nB, out _);
                int n = forward ? nF : nB, osm = forward ? fwd : bwd;
                if (n < 2) { ThruMarkSkipped++; continue; }
                int nd = forward ? e.b : e.a;
                if (map.nodeEdges[nd].Count < 3 || CitySignals.CpInside(e)) { ThruMarkSkipped++; continue; }
                var lay = LineModel.LayoutOf(e);
                float lo = float.MaxValue, hi = float.MinValue;
                for (int k = 0; k < lay.m.Length; k++)
                    if (lay.kind[k] == LineModel.KYellow || lay.kind[k] == LineModel.KYellowDash) { lo = Mathf.Min(lo, lay.m[k]); hi = Mathf.Max(hi, lay.m[k]); }
                if (lo > hi) { ThruMarkSkipped++; continue; }
                float mid = 0.5f * (lo + hi);
                // this direction's white lane lines from the centre out (TurnMarks' rule)
                ws.Clear();
                for (int k = 0; k < lay.m.Length; k++)
                    if (lay.kind[k] == LineModel.KWhiteDash && (forward ? lay.m[k] > mid : lay.m[k] < mid)) ws.Add(k);
                if (forward) ws.Sort((a, b) => lay.m[a].CompareTo(lay.m[b])); else ws.Sort((a, b) => lay.m[b].CompareTo(lay.m[a]));
                float sEnd = forward ? e.length - t.TrimAt(e, e.b) : t.TrimAt(e, e.a);
                // the solid lane line between a turn lane and a through lane, over the last ThruLsM before the stop end
                int bits = osm | add;
                if (ws.Count == n - 1)
                    for (int i = 0; i + 1 < n; i++)
                    {
                        bool a = ((bits >> i) & 1) != 0, b = ((bits >> (i + 1)) & 1) != 0;
                        if (a == b) continue;
                        bool oa = ((osm >> i) & 1) != 0, ob = ((osm >> (i + 1)) & 1) != 0;
                        if (oa != ob) continue;   // TurnMarks already draws this one
                        float s0 = forward ? Mathf.Max(0f, sEnd - LineModel.ThruLsM) : 0f, s1 = forward ? e.length : Mathf.Min(e.length, sEnd + LineModel.ThruLsM);
                        AddMark(new PaintMark { style = MkLS, edge = e.index, s0 = s0, s1 = s1, k = ws[i], what = "through turn-only" });
                        MarkStats.lsLines++; MarkStats.lsM += s1 - s0; ThruMarkLines++;
                    }
                // the arrow and ONLY, behind a crosswalk's stop bar, else 3 m back (TurnMarks' place)
                float cwBack = CitySignals.CrosswalkStopBack(map, t, e, nd);
                float back = cwBack > 0f ? cwBack + CitySignals.CpMarkBack : 3.0f;
                float sRef = forward ? sEnd - back : sEnd + back;
                var pr = RoadProfiles.All[e.profile];
                for (int i = 0; i < n; i++)
                {
                    bool L = ((left >> i) & 1) != 0, R = ((right >> i) & 1) != 0;
                    if (!L && !R) continue;
                    float medStart = pr.shl + e.lsNB * RoadProfiles.LaneM;
                    float farStart = medStart + (e.lsCentre == 2 ? RoadProfiles.LaneM : 0f);
                    float m = forward ? farStart + (i + 0.5f) * RoadProfiles.LaneM : medStart - (i + 0.5f) * RoadProfiles.LaneM;
                    if (Group(map, t, e, sRef, forward, PlusOf(e) - m, L ? -1 : 1, 1f, "through turn-only")) ThruMarkGroups++;
                    else ThruMarkSkipped++;
                }
            }
        }
    }
}
