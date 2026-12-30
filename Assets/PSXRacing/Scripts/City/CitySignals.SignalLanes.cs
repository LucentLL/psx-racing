using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.City
{
    /// <summary>
    /// DOT-3 round 3 (2026-12-21, inside PSX_CITY_TURNLANES; off: nothing). The owner's Q1 rule leaves local streets
    /// unmarked, so a two-lane approach to a SIGNAL on one (Dilworth Road at n7842, a two-lane one-way) reached its stop
    /// bar with no lane line and no arrow: a driver could not tell the lanes apart. The coordinator's rule: every
    /// approach to a signal with two lanes or more gets its lane lines and lane-use arrows for the last 30 m, whatever
    /// its class. Where the ribbon already draws white lane lines (a marked street) nothing changes here (TurnMarks and
    /// TurnLanesLay paint those). On an unmarked approach this lays them as junction-furniture paint (the stop bar's
    /// cell, one mesh with the bars: no new draw call): solid white 0.15 m lane lines from the bar back SignalLanesM, and,
    /// where the map's turn:lanes tags the approach with the game's lane count, each lane's arrow (and ONLY in a
    /// turn-only lane) 3 m behind the bar. Untagged approaches get the lines alone (no guessed arrows).
    /// </summary>
    public static partial class CitySignals
    {
        public const float SignalLanesM = 30f, SignalLaneHalfW = 0.075f;
        public struct SignalLaneTally { public int approaches, lines, arrows, skippedMarked, skippedShort; }
        public static SignalLaneTally SLT;

        static bool UnmarkedRibbon(CityMap.Edge e)
        {
            var lay = LineModel.LayoutOf(e);
            if (lay == null) return true;
            for (int k = 0; k < lay.kind.Length; k++)
                if (lay.kind[k] == LineModel.KWhiteDash) return false;
            return lay.m.Length == 0 || !e.hasLset || (e.lsFlags & 1) == 0;
        }

        /// <summary>One signal junction's unmarked multi-lane approaches: lines and arrows (furniture paint).</summary>
        static void DotSignalLanes(CityMap map, CityMeshes.Trims trims, Junction j)
        {
            if (!CityMeshes.TurnLanesOn || !j.signal) return;
            foreach (var a in j.approaches)
            {
                int n = a.lanesIn;
                if (n < 2) continue;
                var e = map.edges[a.edge];
                if (!UnmarkedRibbon(e)) { SLT.skippedMarked++; continue; }
                bool toB = e.b == a.node;
                // back from the bar along the approach's own edge (the ribbon there)
                float sFar = toB ? Mathf.Max(trims.TrimAt(e, e.a) + 1f, a.sStop - SignalLanesM) : Mathf.Min(e.length - trims.TrimAt(e, e.b) - 1f, a.sStop + SignalLanesM);
                float run = Mathf.Abs(a.sStop - sFar);
                if (run < 8f) { SLT.skippedShort++; continue; }
                SLT.approaches++;
                float w = a.inR - a.inL, lane = w / n;
                Vector2 P(float s, float lat)
                {
                    var tg = e.TangentAt(s); if (!toB) tg = -tg;
                    if (CityMeshes.SurveyLanesOn) { float ds = LineModel.PlanShift(e, s) - LineModel.PlanShift(e, a.sStop); lat += toB ? -ds : ds; }   // (ROADSALL) along the plan's lane shift
                    return e.PointAt(s) + new Vector2(tg.y, -tg.x) * lat;
                }
                // the lane lines: boundaries 1..n-1, from 0.5 m behind the bar's far edge back to sFar, a quad per metre
                float s0 = toB ? a.sStop - 0.5f : a.sStop + 0.5f;
                for (int k = 1; k < n; k++)
                {
                    float o = a.inL + lane * k;
                    int steps = Mathf.Max(1, Mathf.CeilToInt((run - 0.5f) / 1f));
                    for (int i = 0; i < steps; i++)
                    {
                        float sa = Mathf.Lerp(s0, sFar, i / (float)steps), sb = Mathf.Lerp(s0, sFar, (i + 1) / (float)steps);
                        var pa = P(sa, o); var pb = P(sb, o);
                        float y = DotPaveY(map, 0.5f * (pa + pb), e.YAt(0.5f * (sa + sb)));
                        DotDashW(pa, pb, y + 0.03f, SignalLaneHalfW);
                    }
                    SLT.lines++;
                }
                // the arrows: the map's lanes (its count the game's), 3 m behind the bar
                var tl = CityMeshes.TurnLanesOf(e, toB);
                if (tl == null || tl.Length != n) continue;
                bool anyTurn = false; foreach (byte q in tl) if ((q & (CityMeshes.TlLeft | CityMeshes.TlRight)) != 0) anyTurn = true;
                for (int i = 0; i < n; i++)
                {
                    int q = tl[i]; if ((q & CityMeshes.TlReverse) != 0) q |= 1;
                    bool L = (q & CityMeshes.TlLeft) != 0, T = (q & CityMeshes.TlThrough) != 0, R = (q & CityMeshes.TlRight) != 0;
                    if (!L && !T && !R) continue;
                    if (T && !L && !R && !anyTurn) continue;
                    int glyph = (L ? 1 : 0) | (T ? 2 : 0) | (R ? 4 : 0);
                    var pieces = CityMeshes.LaneGlyphPieces(glyph, !T, out float len, e.PointAt(a.sStop));
                    float back = 3f + len;                                   // the group's upstream end, this far behind the bar
                    float sStart = toB ? a.sStop - back : a.sStop + back;
                    if (toB ? sStart < sFar : sStart > sFar) continue;       // no room on the approach
                    float lat = a.inL + lane * (i + 0.5f);
                    foreach (var poly in pieces)
                    {
                        var wp = new Vector2[poly.Length];
                        for (int v = 0; v < poly.Length; v++)
                        {
                            float sv = toB ? sStart + poly[v].y : sStart - poly[v].y;
                            wp[v] = P(sv, lat + poly[v].x);
                        }
                        Vector2 c = Vector2.zero; foreach (var v2 in wp) c += v2; c /= wp.Length;
                        float y = DotPaveY(map, c, e.YAt(toB ? sStart + 1f : sStart - 1f));
                        DotPoly(wp, y + 0.032f);
                    }
                    SLT.arrows++;
                }
            }
        }

        /// <summary>A dash of white paint from p to q of half width hw at height y (the stop bar's cell).</summary>
        static void DotDashW(Vector2 p, Vector2 q, float y, float hw)
        {
            var d = q - p; float len = d.magnitude; if (len < 1e-3f) return;
            d /= len; var r = new Vector2(d.y, -d.x) * hw;
            DotPoly(new[] { p - r, p + r, q + r, q - r }, y);
        }

        /// <summary>A convex polygon of white paint at height y, facing up.</summary>
        static void DotPoly(Vector2[] c, float y)
        {
            if (c.Length < 3) return;
            int i0 = vs.Count;
            for (int k = 0; k < c.Length; k++)
            {
                vs.Add(new Vector3(c[k].x, y, c[k].y)); ns.Add(Vector3.up); cols.Add(CellPaint); wire.Add(Vector2.zero);
                uvs.Add(new Vector2(c[k].x * 0.25f, c[k].y * 0.25f));
            }
            bool up = Vector3.Dot(Vector3.Cross(vs[i0 + 1] - vs[i0], vs[i0 + 2] - vs[i0]), Vector3.up) > 0f;
            for (int k = 1; k + 1 < c.Length; k++)
            {
                if (up) { tris.Add(i0); tris.Add(i0 + k); tris.Add(i0 + k + 1); }
                else { tris.Add(i0); tris.Add(i0 + k + 1); tris.Add(i0 + k); }
            }
        }
    }
}
