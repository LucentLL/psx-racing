using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.City
{
    public static partial class LineModel
    {
        // THE ROUND LANES 12-24, three parts, each with its own default (one line each) and its own switch; PSX_CITY_LANES1224=1 / 0 turns all three on / off. A part that is off changes nothing.
        static bool Part1224(string name, bool on) { string v = System.Environment.GetEnvironmentVariable(name); if (string.IsNullOrEmpty(v)) v = System.Environment.GetEnvironmentVariable("PSX_CITY_LANES1224"); return string.IsNullOrEmpty(v) ? on : v != "0"; }
        /// <summary>The yellow lines where a road parts into its halves: one curve through the node (CityMeshes.YcNode).</summary>
        public static bool YellowCurveOn = Part1224("PSX_CITY_YELLOWCURVE", true);
        /// <summary>The yellow lines at a surveyed patch: whole up to its row, under its pavement and beside it (SpUnderLines, SpCrossTidy, SplitLineMarks).</summary>
        public static bool PatchLinesOn = Part1224("PSX_CITY_PATCHLINES", true);
        /// <summary>No dotted lines straight on over a junction whose photo shows none (CityMeshes.JunctionMarks, extSeenNone).</summary>
        public static bool NoDotsSeenOn = Part1224("PSX_CITY_NODOTSSEEN", true);
        internal static Vector2 LineNormal(CityMap.Edge e, float s) => YaNormal(e, s);
    }

    /// <summary>
    /// A YELLOW LINE BENDS, IT NEVER CORNERS (LANES 12-24, only with PSX_CITY_LANES1224=1). Where a two-way road parts into its halves and has no surveyed
    /// patch, each road drew its yellow line on its own: from the driver's seat the line stepped aside at the node, turned by 10 to 40 degrees within two
    /// metres (South Boulevard, n12883) or stopped and began again 10 m further on. Three in five of the city's kinks were at such a place.
    ///
    /// Here each of the two yellow lines is read as the driver sees it today, 40 m to either side of the node, and laid on the smoothest curve that stays nearest to
    /// it (Whittaker's smoother: distance plus lambda times bend), the weakest that a driver would not see turn. It is paint only: the road, its sections, its kerbs and
    /// its white lines stay as they are. No point of a line moves into a lane by more than 30 cm, none leaves a lane under 2.75 m that had it; towards the median, where no lane is, it may go
    /// 60 cm, never off its own pavement. Only in the few metres at the node where the line stepped aside or was missing it takes the straight way over; the two keep a double yellow's gap, and nothing is drawn over a crosswalk or behind a stop bar. Where that does not make the line
    /// clearly smoother it stays.
    /// </summary>
    public static partial class CityMeshes
    {
        const float YcStep = 0.5f, YcReach = 40f, YcTurnMax = 5.5f, YcCornerMax = 3.2f, YcLaneMin = 2.75f, YcTake = 0.3f, YcMedian = 0.6f, YcPair = 0.22f, YcOk = 1.25f;
        sealed class YcArm { public CityMap.Edge e; public bool atA; public int k; public float len; }   // read outwards from its node; len: as far as the ribbon goes (to a patch's row)
        sealed class YcRun { public List<Vector2> p = new List<Vector2>(170), n = new List<Vector2>(170); public List<float> lo = new List<float>(170), hi = new List<float>(170), lo2 = new List<float>(170), hi2 = new List<float>(170), s = new List<float>(170), w = new List<float>(170); public List<YcArm> arm = new List<YcArm>(170); public int nx, own, way0 = 9999, z0 = -1, z1 = -1; public float turn, corner; public Vector2[] q; }
        static readonly List<LineModel.LineAt> ycTmp = new List<LineModel.LineAt>(16); static readonly List<int> ycIdx = new List<int>(200);
        static readonly float[] ycLambda = { 1e2f, 1e3f, 5e3f, 2e4f, 6e4f, 2e5f, 6e5f, 2e6f, 6e6f, 2e7f };
        public static List<string> YcTell; public static int YcNodes;

        static bool YcDrawn(CityMap.Edge e) => e.a != e.b && !e.roundabout && !e.link && e.length > 0.6f && (!e.hasLset || (e.lsFlags & 1) != 0) && !JunctionMeasures.Fits.ContainsKey(e.index);
        static bool YcLat(CityMap.Edge e, int k, float s, out float lat) { LineModel.LinesAt(e, s, ycTmp); foreach (var l in ycTmp) if (l.k == k) { lat = l.lat; return true; } lat = 0f; return false; }
        static bool YcIsYellow(CityMap.Edge e, int k) { byte d = LineModel.LayoutOf(e).kind[k]; return e.oneway ? d == LineModel.KEdgeP : d == LineModel.KYellow || d == LineModel.KYellowDash; }
        /// <summary>
        /// A PLAYER HAS NO PATCH PLAN (PC142, 12-25: an exception in the lane paint and no Charlotte). CityPlan is never shipped; a player knows which junctions are patches, not their rows. The lines
        /// are in the tiles, baked with these rules, and what he works out for himself (signals, stop lines, traffic) does not read them: without the plan no curve is worked out.
        /// </summary>
        static bool YcPlanless(CityMap map) { if (!SurveyPatchOn) return false; SpPlanEnsure(map); return spPlan == null && SpNodeListed(map, -1); }
        /// <summary>How far a road's own ribbon goes from its near end: to the far node, or to the row of the surveyed patch there.</summary>
        static float YcRoom(CityMap map, CityMap.Edge e, int far)
        {
            if (!CpPatched(map, far)) return e.length; if (spPlan != null) foreach (var b in spPlan.Values) if (b.nodes.Contains(far) && b.rowOf.TryGetValue(e.index, out float row)) return e.length - row; return e.length - 14f;
        }
        static YcArm YcArmOf(CityMap map, CityMap.Edge e, int n, int k) => new YcArm { e = e, atA = e.a == n, k = k, len = YcRoom(map, e, e.a == n ? e.b : e.a) };
        /// <summary>The same line on the next road piece (null: a crossing, a patch, or the line ends there).</summary>
        static YcArm YcNext(CityMap map, YcArm a, Vector2 at)
        {
            int m = a.atA ? a.e.b : a.e.a; var es = map.nodeEdges[m]; if (a.len < a.e.length - 0.01f || es == null || es.Count < 2 || es.Count > 3 || CpPatched(map, m)) return null; YcArm best = null; float near = 0.7f;
            foreach (int i in es)
            {
                var e = map.edges[i]; if (e == a.e || !YcDrawn(e) || e.oneway != a.e.oneway || (es.Count > 2 && e.name != a.e.name) || Vector2.Dot(OutDir(e, m), OutDir(a.e, m)) > -0.85f || (e.oneway && (e.a == m) != a.atA)) continue;
                float s = e.a == m ? 0.1f : e.length - 0.1f; LineModel.LinesAt(e, s, ycTmp); var l0 = LineModel.LineNormal(e, s); int k = -1; foreach (var l in ycTmp) { if (!YcIsYellow(e, l.k) || LineModel.LayoutOf(e).kind[l.k] == LineModel.KYellowDash) continue; float d = (e.PointAt(s) + l0 * l.lat - at).magnitude; if (d < near) { near = d; k = l.k; } }
                if (k >= 0) best = YcArmOf(map, e, m, k);
            }
            return best;
        }
        static int YcRead(CityMap map, YcArm a, YcRun r)
        {
            int c = 0; float left = ycReachNow, d0 = 0.25f;
            for (int hop = 0; a != null && hop < 6 && left > 2f; hop++)
            {
                var e = a.e; var lay = LineModel.LayoutOf(e); float d = d0;
                for (; d < Mathf.Min(left, a.len - 0.1f); d += YcStep)
                {
                    float s = a.atA ? d : e.length - d; if (!YcLat(e, a.k, s, out float lat)) return c; LineModel.Extents(e, s, out float eM, out float eP); float up = eP - 0.12f, dn = -eM + 0.12f, up2 = e.oneway ? Mathf.Min(eP - 0.15f, lat + YcMedian) : up, dn2 = dn; if (e.oneway) up = Mathf.Min(eP - 0.15f, lat + YcMedian);
                    float twin = float.NaN; foreach (var l in ycTmp) if (l.k != a.k && YcIsYellow(e, l.k) && !e.oneway && (float.IsNaN(twin) || Mathf.Abs(l.lat - lat) > Mathf.Abs(twin - lat))) twin = l.lat;
                    foreach (var l in ycTmp) { if (l.k == a.k || YcIsYellow(e, l.k)) continue; float g = l.lat - lat; if (!float.IsNaN(twin) && Mathf.Abs(l.lat - twin) < Mathf.Abs(g)) continue; float take = Mathf.Clamp(Mathf.Abs(g) - YcLaneMin, 0f, YcTake); if (g > 0f) { up = Mathf.Min(up, lat + take); up2 = Mathf.Min(up2, lat + take); } else { dn = Mathf.Max(dn, lat - take); dn2 = Mathf.Max(dn2, lat - take); } }
                    // the pavement's edge bounds a lane as a line does (a half's median side has no lane)
                    if (float.IsNaN(twin) || twin > lat) { float take = Mathf.Clamp(lat + eM - YcLaneMin, 0f, YcTake); dn = Mathf.Max(dn, lat - take); dn2 = Mathf.Max(dn2, lat - take); } if (!e.oneway && (float.IsNaN(twin) || twin < lat)) { float take = Mathf.Clamp(eP - lat - YcLaneMin, 0f, YcTake); up = Mathf.Min(up, lat + take); up2 = Mathf.Min(up2, lat + take); }
                    if (!float.IsNaN(twin) && Mathf.Abs(twin - lat) > 1.5f) { float take = Mathf.Clamp(Mathf.Abs(twin - lat) - YcLaneMin, 0f, YcTake); if (twin > lat) { up = Mathf.Min(up, lat + take); up2 = Mathf.Min(up2, lat + take); } else { dn = Mathf.Max(dn, lat - take); dn2 = Mathf.Max(dn2, lat - take); } }
                    var m = LineModel.LineNormal(e, s); r.p.Add(e.PointAt(s) + m * lat); r.n.Add(m); r.lo.Add(Mathf.Min(0f, dn - lat)); r.hi.Add(Mathf.Max(0f, up - lat)); r.lo2.Add(Mathf.Min(0f, dn2 - lat)); r.hi2.Add(Mathf.Max(0f, up2 - lat)); r.s.Add(s); r.w.Add(1f); r.arm.Add(a); c++;
                }
                left -= a.len; d0 = Mathf.Max(0.1f, d - a.len); a = left > 2f && c > 0 ? YcNext(map, a, r.p[r.p.Count - 1]) : null;
            }
            return c;
        }
        /// <summary>One line through the node: the arm x from far to near, then the arm y from near to far.</summary>
        static YcRun YcRunOf(CityMap map, YcArm x, YcArm y)
        {
            var r = new YcRun(); int cx = YcRead(map, x, r); if (cx < 8) return null; r.p.Reverse(); r.n.Reverse(); r.lo.Reverse(); r.hi.Reverse(); r.lo2.Reverse(); r.hi2.Reverse(); r.s.Reverse(); r.w.Reverse(); r.arm.Reverse(); r.nx = cx; return YcRead(map, y, r) < 8 ? null : r;
        }
        static bool YcInside(CityMap.Edge x, Vector2 q) { CityElevation.ProjectOn(x, q, out float s); if (s < 0.02f || s > x.length - 0.02f) return false; var u = x.TangentAt(s); var d = q - x.PointAt(s); float lat = d.x * -u.y + d.y * u.x; LineModel.Extents(x, s, out float eM, out float eP); return lat < eP + 0.02f && lat > -eM - 0.02f; }

        /// <summary>How sharply a line turns from one 2 m to the next, and how much of it is a corner (more than 2.5 m to either side); 1: a driver begins to see it. seen: without the hidden part.</summary>
        static float YcCost(YcRun r, IList<Vector2> p, bool seen, int from = 0)
        {
            r.turn = r.corner = 0f; ycIdx.Clear(); for (int i = from; i < p.Count; i++) if (!seen || r.w[i] > 0f) ycIdx.Add(i); int m = ycIdx.Count; if (m < 9) return 0f; var a = new float[m];
            for (int i = 4; i + 4 < m; i++) { Vector2 u = p[ycIdx[i]] - p[ycIdx[i - 4]], v = p[ycIdx[i + 4]] - p[ycIdx[i]]; a[i] = u.sqrMagnitude < 0.09f || v.sqrMagnitude < 0.09f ? 0f : Mathf.Abs(Vector2.SignedAngle(u, v)); }
            for (int i = 4; i + 4 < m; i++) { r.corner = Mathf.Max(r.corner, a[i] - Mathf.Max(i >= 9 ? a[i - 5] : 0f, i + 9 < m ? a[i + 5] : 0f)); r.turn = Mathf.Max(r.turn, a[i]); }
            return Mathf.Max(r.turn / YcTurnMax, r.corner / YcCornerMax);
        }
        // (W + L D'D) q = W p, D the second difference: a symmetric band of five (LDL'); both ends and the first own points stay where they are
        static Vector2[] YcSmooth(YcRun r, float L)
        {
            int n = r.p.Count; var d0 = new double[n]; var d1 = new double[n]; var d2 = new double[n]; var bx = new double[n]; var by = new double[n]; Vector2 o = r.p[r.nx];
            for (int i = 0; i < n; i++) { double w = i < Mathf.Max(3, r.own) || i >= n - 3 ? 1e10 : r.w[i]; var v = r.p[i] - o; d0[i] = w; bx[i] = w * v.x; by[i] = w * v.y; }
            for (int i = 0; i + 2 < n; i++) { d0[i] += L; d0[i + 1] += 4.0 * L; d0[i + 2] += L; d1[i] -= 2.0 * L; d1[i + 1] -= 2.0 * L; d2[i] += L; }
            var l1 = new double[n]; var l2 = new double[n]; var D = new double[n];
            for (int i = 0; i < n; i++)
            {
                double v = d0[i]; if (i > 0) v -= l1[i - 1] * l1[i - 1] * D[i - 1]; if (i > 1) v -= l2[i - 2] * l2[i - 2] * D[i - 2]; D[i] = v;
                if (i + 1 < n) { double g = d1[i]; if (i > 0) g -= l2[i - 1] * l1[i - 1] * D[i - 1]; l1[i] = g / v; } if (i + 2 < n) l2[i] = d2[i] / v;
            }
            for (int i = 0; i < n; i++) { if (i > 0) { bx[i] -= l1[i - 1] * bx[i - 1]; by[i] -= l1[i - 1] * by[i - 1]; } if (i > 1) { bx[i] -= l2[i - 2] * bx[i - 2]; by[i] -= l2[i - 2] * by[i - 2]; } }
            for (int i = 0; i < n; i++) { bx[i] /= D[i]; by[i] /= D[i]; }
            for (int i = n - 1; i >= 0; i--) { if (i + 1 < n) { bx[i] -= l1[i] * bx[i + 1]; by[i] -= l1[i] * by[i + 1]; } if (i + 2 < n) { bx[i] -= l2[i] * bx[i + 2]; by[i] -= l2[i] * by[i + 2]; } }
            var q = new Vector2[n]; for (int i = 0; i < n; i++) q[i] = o + new Vector2((float)bx[i], (float)by[i]);
            // only aside, and no further than the line may go there
            for (int i = r.own; i < n; i++) { if (r.w[i] <= 0f) continue; float m = Vector2.Dot(q[i] - r.p[i], r.n[i]); q[i] = r.p[i] + r.n[i] * Mathf.Clamp(m, r.lo[i], r.hi[i]); }
            return q;
        }
        /// <summary>b stays on its side of a (left: that side is a's left, going out), a double yellow's gap off it, or as near as the two were.</summary>
        static void YcApart(YcRun a, YcRun b, float left)
        {
            for (int i = b.own; i < b.q.Length; i++)
            {
                int j = Mathf.Clamp(a.nx + i - b.nx, 1, a.q.Length - 2), best = j; float d = float.MaxValue; for (int h = Mathf.Max(1, j - 8); h <= Mathf.Min(a.q.Length - 2, j + 8); h++) { float x = (a.q[h] - b.q[i]).sqrMagnitude; if (x < d) { d = x; best = h; } } if (d > 4f) continue;
                var t = (a.q[best + 1] - a.q[best - 1]).normalized; var l = new Vector2(-t.y, t.x) * left; float now = Vector2.Dot(b.q[i] - a.q[best], l), need = YcPair; if (b.own > 0) need = Mathf.Min(need, 0.06f * (i - b.own)); if (i < b.nx) need = Mathf.Min(need, Mathf.Max(0f, Vector2.Dot(b.p[i] - a.p[best], l)));
                if (now < need) b.q[i] += l * (need - now);
            }
        }

        /// <summary>The line of today through the node: the pair's line kM back from it, the curve that is drawn there now (way; null: the roads' own lines), the half's line onwards.</summary>
        static YcRun YcToday(CityMap map, YcArm x, YcArm y, List<Vector2> way, float back, out int clear)
        {
            clear = -1; var r = YcRunOf(map, x, y); if (r == null || way == null || way.Count < 3) return r;
            // the way of today, a point every half metre
            var g = new List<Vector2> { way[0] }; float need = YcStep; for (int i = 0; i + 1 < way.Count; i++) { var a = way[i]; var b = way[i + 1]; float L = (b - a).magnitude, at = 0f; while (L - at >= need) { at += need; g.Add(Vector2.Lerp(a, b, at / L)); need = YcStep; } need -= L - at; }
            int i0 = r.nx; while (i0 > 0 && r.arm[i0 - 1] == x && (x.atA ? r.s[i0 - 1] : x.e.length - r.s[i0 - 1]) < back + 0.3f) i0--; CityElevation.ProjectOn(y.e, g[g.Count - 1], out float sE); float dE = (y.atA ? sE : y.e.length - sE) + 0.3f; int i1 = r.nx; while (i1 < r.p.Count && r.arm[i1] == y && (y.atA ? r.s[i1] : y.e.length - r.s[i1]) < dE) i1++;
            if (i0 < 4) return null; var q = new YcRun(); void Take(int i) { q.p.Add(r.p[i]); q.n.Add(r.n[i]); q.lo.Add(r.lo[i]); q.hi.Add(r.hi[i]); q.lo2.Add(r.lo2[i]); q.hi2.Add(r.hi2[i]); q.s.Add(r.s[i]); q.w.Add(1f); q.arm.Add(r.arm[i]); }
            for (int i = 0; i < i0; i++) Take(i); q.nx = -1;
            for (int i = 0; i < g.Count; i++)
            {
                CityElevation.ProjectOn(x.e, g[i], out float sx); bool onX = q.nx < 0 && (x.atA ? sx > 0.05f : sx < x.e.length - 0.05f); var arm = onX ? x : y; if (!onX && q.nx < 0) q.nx = q.p.Count; float s = sx; if (!onX) CityElevation.ProjectOn(y.e, g[i], out s);
                var d = (g[Mathf.Min(i + 1, g.Count - 1)] - g[Mathf.Max(i - 1, 0)]).normalized; q.p.Add(g[i]); q.n.Add(new Vector2(-d.y, d.x)); bool half = !onX, out9 = y.atA; q.lo.Add(half && !out9 ? -YcMedian : -YcTake); q.hi.Add(half && out9 ? YcMedian : YcTake); q.lo2.Add(half && !out9 ? -YcMedian : -YcTake); q.hi2.Add(half && out9 ? YcMedian : YcTake); q.s.Add(s); q.w.Add(1f); q.arm.Add(arm);   // (towards the median there is room)
            }
            clear = q.p.Count; for (int i = i1; i < r.p.Count; i++) Take(i); if (q.nx < 4) return null; q.way0 = i0; return q;
        }

        /// <summary>How near the two lines come to each other from 20 m before the node to 20 m after it.</summary>
        static float YcGap(YcRun a, IList<Vector2> p, YcRun b, IList<Vector2> q)
        {
            float least = 9f; for (int i = Mathf.Max(0, b.nx - 40); i < Mathf.Min(q.Count, b.nx + 40); i++) { int j = a.nx + i - b.nx; float d = 9f; for (int h = Mathf.Max(0, j - 6); h < Mathf.Min(p.Count - 1, j + 6); h++) { var u = p[h + 1] - p[h]; float x = Mathf.Clamp01(Vector2.Dot(q[i] - p[h], u) / Mathf.Max(1e-6f, u.sqrMagnitude)); d = Mathf.Min(d, (p[h] + u * x - q[i]).magnitude); } least = Mathf.Min(least, d); }
            return least;
        }

        static readonly Vector2Int[] ycZones = { new Vector2Int(2, 12), new Vector2Int(8, 16), new Vector2Int(16, 24), new Vector2Int(24, 36) }; static readonly float[] ycLambda3 = { 1f, 1e2f, 1e4f };
        static bool YcCurve(YcRun r, out float was, out float now)
        {
            was = YcCost(r, r.p, false); now = was; if (was <= 1f) return false; Vector2[] best = null; float bc = Mathf.Min(0.7f * was, 4.5f);
            foreach (float la in ycLambda) { var q = YcSmooth(r, la); float c = YcCost(r, q, false); if (c < bc - 0.02f) { bc = c; best = q; } if (c <= 1f) break; }
            // the last metres before the node and the first after it, where the line steps aside or is not drawn: there it goes straight from the one to the other, on its own pavement, no more than 0.3 m into a lane
            if (bc > 1f) foreach (var z in ycZones)
            {
                int i0 = Mathf.Max(r.own > 0 ? r.own : 3, r.nx - z.x), i1 = Mathf.Min(r.p.Count - 4, r.nx + z.y); var w = r.w.ToArray(); var lo = r.lo.ToArray(); var hi = r.hi.ToArray(); for (int i = i0; i < i1; i++) { r.w[i] = 1e-4f; r.lo[i] = r.lo2[i]; r.hi[i] = r.hi2[i]; }
                foreach (float la in ycLambda3) { var q = YcSmooth(r, la); float c = YcCost(r, q, false); if (c < bc - 0.1f) { bc = c; best = q; r.z0 = i0; r.z1 = i1; } if (c <= 1f) break; }
                for (int i = i0; i < i1; i++) { r.w[i] = w[i]; r.lo[i] = lo[i]; r.hi[i] = hi[i]; } if (bc <= 1f) break;
            }
            if (best == null) return false; now = bc; r.q = best; return true;
        }

        /// <summary>(MEDIANS, 12-29) Two left-turn lanes face each other over a crossing: the yellow line ends before it and begins again behind it, a lane's width aside. No yellow in between.</summary>
        static void SpYellowStep(int n, CityMap.Edge T, CityMap.Edge L, CityMap.Edge H)
        {
            foreach (var e in new[] { T, L, H })
            {
                var kd = LineModel.LayoutOf(e).kind; float d = Mathf.Min(e == T ? 9f : 11f, e.length);
                for (int k = 0; k < kd.Length; k++) if (e.oneway ? kd[k] == LineModel.KEdgeP && SpYellowEdge(e, k) : kd[k] == LineModel.KYellow || kd[k] == LineModel.KYellowDash) AddMark(new PaintMark { style = MkOff, edge = e.index, s0 = e.a == n ? 0f : e.length - d, s1 = e.a == n ? d : e.length, k = k, what = "turn lane faces turn lane" });
            }
        }

        /// <summary>Both yellow lines at a road that parts. way: the curve that is drawn today for the branch's line (from back metres before the node), null: its own line is seen from the node on. True: both are laid (or the one that needed
        /// it), and the caller draws nothing; false: it goes on as before.</summary>
        // the places where the seat census (12-24, 249 places, old against new) finds one kind of fault more than before with the curve: they stay as they are
        static readonly HashSet<int> ycStay = new HashSet<int> { 1114, 1456, 1643, 1783, 2372, 2642, 3143, 3325, 3358, 3962, 4215, 4230, 4882, 5100, 5394, 5593, 5632, 5860, 6098, 6144, 6371, 6400, 6528, 6624, 7174, 7686, 7969, 7983, 8804, 9157, 9429, 9639, 9715, 9992, 10035, 10230, 10231, 10232, 10233, 10236, 10238, 10327, 10329, 10487, 10514, 10529, 10534, 10723, 10736, 10789, 10887, 11033, 11559, 11637, 12028, 12619, 12735, 13044, 13150, 13153, 13171, 13194, 13438, 13512, 13571, 13981, 14057, 14165, 14167, 14479, 15673, 16028, 16265, 17344 };
        static bool YcNode(CityMap map, Trims t, int n, CityMap.Edge T, CityMap.Edge L, CityMap.Edge H, int kL, int tL, List<Vector2> way, float back)
        {
            if (!LineModel.YellowCurveOn) return false; string say = "", res = "as it was"; bool laidL = false, laidH = false; if (!LineModel.CurveMoreOn && map.listHash == 0xb2aa3453u && ycStay.Contains(n)) { YcSay(map, n, T, "stays", ""); return false; }
            if (!YcDrawn(T) || !YcDrawn(L) || !YcDrawn(H)) { YcSay(map, n, T, "not drawn", ""); return false; }
            int kH = LineOfKind(LineModel.LayoutOf(H), LineModel.KEdgeP); Vector2 c = -OutDir(T, n); if (kH < 0 || tL < 0 || Vector2.Dot(c, OutDir(L, n)) < 0.5f || Vector2.Dot(c, OutDir(H, n)) < 0.5f) { YcSay(map, n, T, "turns off", ""); return false; }
            // the pair at the node, and which of its lines the other half's goes on from
            float sT = T.a == n ? 0.1f : T.length - 0.1f; var nT = LineModel.LineNormal(T, sT); var side = L.a == n ? new Vector2(c.y, -c.x) : new Vector2(-c.y, c.x); var kt = LineModel.LayoutOf(T).kind; int tH = -1; float low = float.MaxValue, high = float.MinValue; var ys = new List<(int k, float v)>(4);
            LineModel.LinesAt(T, sT, ycTmp); foreach (var l in ycTmp) if (kt[l.k] == LineModel.KYellow) { float v = Vector2.Dot(T.PointAt(sT) + nT * l.lat, side); ys.Add((l.k, v)); if (v < low) { low = v; tH = l.k; } high = Mathf.Max(high, v); }
            float sH = H.a == n ? 0.25f : H.length - 0.25f; if (tH < 0 || !YcLat(H, kH, sH, out float latH)) { YcSay(map, n, T, "no line at the node", ""); return false; }
            if (high - low > 1.2f) { float at = Vector2.Dot(H.PointAt(sH) + LineModel.LineNormal(H, sH) * latH, side), near = float.MaxValue; foreach (var y in ys) if (Mathf.Abs(at - y.v) < near) { near = Mathf.Abs(at - y.v); tH = y.k; } }
            bool shared = tH == tL; var rH = YcRunOf(map, YcArmOf(map, T, n, tH), YcArmOf(map, H, n, kH)); var rL = YcToday(map, YcArmOf(map, T, n, tL), YcArmOf(map, L, n, kL), way, back, out int clear); if (rH == null || rL == null) { YcSay(map, n, T, "too short", ""); return false; }
            if (shared) { rH.own = rH.nx; rL.own = way == null ? rL.nx : Mathf.Max(3, rL.way0); }
            // closer than a double yellow where the roads are drawn over one another: the branch's line stands off (South Boulevard, n15095: the two crossed)
            float gap0 = YcGap(rH, rH.p, rL, rL.p); bool off = false; if (!shared && gap0 < 0.17f) { var keep = rL.p.ToArray(); var klo = rL.lo.ToArray(); var khi = rL.hi.ToArray(); rH.q = rH.p.ToArray(); rL.q = rL.p.ToArray(); YcApart(rH, rL, L.a == n ? -1f : 1f); for (int i = 0; i < rL.q.Length; i++) { float m = (rL.q[i] - rL.p[i]).magnitude; if (m < 0.005f) continue; if (m > 0.45f) { off = true; break; } rL.p[i] = rL.q[i]; rL.lo[i] = Mathf.Max(rL.lo[i], -0.1f); rL.hi[i] = Mathf.Min(rL.hi[i], 0.1f); laidL = true; } if (off) { laidL = false; for (int i = 0; i < keep.Length; i++) { rL.p[i] = keep[i]; rL.lo[i] = klo[i]; rL.hi[i] = khi[i]; } } rL.q = rL.p.ToArray(); rH.q = null; }
            bool cH = YcCurve(rH, out float wH, out float nH); laidH = cH; if (!cH) rH.q = rH.p.ToArray(); var pL = rL.p.ToArray(); float wL = YcCost(rL, pL, false);
            // the pair stays a pair: where the one line gives way before the node, the other goes with it
            if (cH && !shared && gap0 < 1.2f) for (int i = 3; i < Mathf.Min(rL.p.Count - 3, rL.nx + 16); i++) { int j = rH.nx + i - rL.nx; if (j < 0 || j >= rH.q.Length) continue; var m = (rH.q[j] - rH.p[j]) * (i < rL.nx ? 1f : 1f - (i - rL.nx) / 16f); float a = Vector2.Dot(m, rL.n[i]); if (Mathf.Abs(a) < 0.002f) continue; a = Mathf.Clamp(a, rL.lo[i], rL.hi[i]); rL.p[i] += rL.n[i] * a; rL.lo[i] -= a; rL.hi[i] -= a; laidL = true; }
            bool cL = YcCurve(rL, out _, out float nL); if (cL && nL > 0.7f * wL && !laidL) cL = false; if (!cL) rL.q = rL.p.ToArray(); laidL |= cL; if (!cL && laidL && YcCost(rL, rL.q, false) > 4.5f) { laidL = false; rL.q = pL; } for (int i = 0; i < pL.Length; i++) rL.p[i] = pL[i];
            say = $"L {wL:0.00}>{nL:0.00} H {wH:0.00}>{nH:0.00} gap {gap0:0.00}";
            if (!shared && (laidL || laidH))
            {
                float least = Mathf.Min(0.12f, gap0 - 0.03f); float g = YcGap(rH, rH.q, rL, rL.q); say += $">{g:0.00}";
                if (g < least) { if (laidH && YcGap(rH, rH.p, rL, rL.q) >= least && wL - nL >= wH - nH) { laidH = false; rH.q = rH.p.ToArray(); } else if (laidL && YcGap(rH, rH.q, rL, rL.p) >= least) { laidL = false; rL.q = rL.p.ToArray(); } else { laidL = laidH = false; res = "the two would touch"; } }
            }
            var roads = new List<CityMap.Edge> { T, H, L }; foreach (var r in new[] { rH, rL }) foreach (var a in r.arm) if (!roads.Contains(a.e)) roads.Add(a.e);
            if (laidH && YcMarked(rH, roads, -1, out string w1)) { laidH = false; res = "marked: " + w1; } if (laidL && YcMarked(rL, roads, clear, out string w2)) { laidL = false; res = "marked: " + w2; }
            if (LineModel.HalfOpenOn && laidH) { YcRange(rH, -1, out int a0, out int a1); if (YcCurved(rH, a0, a1)) { laidH = false; res = "another curve is there"; } } if (LineModel.HalfOpenOn && laidL) { YcRange(rL, clear, out int b0, out int b1); if (YcCurved(rL, b0, b1)) { laidL = false; res = "another curve is there"; } }   // (LANES 143)
            if (!laidH && !laidL) { YcSay(map, n, T, res, say); return false; }
            float mv = 0f; if (laidH) for (int i = 0; i < rH.q.Length; i++) mv = Mathf.Max(mv, (rH.q[i] - rH.p[i]).magnitude); if (laidL) for (int i = 0; i < rL.q.Length; i++) mv = Mathf.Max(mv, (rL.q[i] - rL.p[i]).magnitude);
            if (laidH) YcLay(map, rH, roads, -1); if (laidL || way != null) YcLay(map, rL, roads, clear, shared); YcNodes++; YcSay(map, n, T, "laid" + (laidL ? " L" : "") + (laidH ? " H" : ""), say + $" moved {mv:0.00}{(shared ? " one line" : "")}{(way == null ? " bare" : "")}"); return true;
        }
        static void YcSay(CityMap map, int n, CityMap.Edge T, string res, string say) => YcTell?.Add(string.Format(System.Globalization.CultureInfo.InvariantCulture, "{0}\t{1:0.0}\t{2:0.0}\t{3}\t{4}\t{5}", n, map.nodes[n].x, map.nodes[n].y, res, say, T.name));
        /// <summary>A mark of another kind on this line (a dotted mouth of a third road): not this curve's place.</summary>
        static bool YcMarked(YcRun r, List<CityMap.Edge> roads, int clear, out string what)
        {
            what = null; YcRange(r, clear, out int i0, out int i1); for (int i = i0; i <= i1; i++) { var a = r.arm[i]; var ms = MarksOf(a.e.index); if (ms != null) foreach (var mk in ms) if (mk.k == a.k && r.s[i] >= mk.s0 && r.s[i] <= mk.s1 && !YcOurs(mk, roads) && mk.style != MkOff && mk.style != MkYS) { what = mk.what; return true; } } return false;
        }

        /// <summary>THE NEXT ROAD'S YELLOW LINE UNDER A PATCH: where a patch's pavement lies over the other half of its own road (that half is no arm of the
        /// junction), the half's yellow line was covered for a metre or two (South Boulevard at Cleveland Avenue, n17261): the patch draws it there.</summary>
        static void SpUnderLines(CityMap map, JunctionSurfaces.Built js, Vector3 origin)
        {
            var seen = new HashSet<int>(); foreach (var a in js.res.arms) seen.Add(a.id); foreach (int i in js.inside) seen.Add(i); var o = new Vector2(origin.x, origin.z);
            foreach (var a in js.res.arms)
            {
                var A = map.edges[a.id]; int far = js.nodes.Contains(A.a) ? A.b : A.a; if (js.nodes.Contains(far)) continue;
                foreach (int i in map.nodeEdges[far])
                {
                    var e = map.edges[i]; if (!e.oneway || e.link || e.name != A.name || !seen.Add(i)) continue; int k = LineOfKind(LineModel.LayoutOf(e), LineModel.KEdgeP); if (k < 0) continue; bool fromA = e.a == far; ThroughStrip st = null; float half = LineModel.LayoutOf(e).half;
                    for (float d = 0.5f; d < Mathf.Min(60f, e.length); d += 0.25f)
                    {
                        float s = fromA ? d : e.length - d; bool on = YcLat(e, k, s, out float lat); var n = on ? LineModel.LineNormal(e, s) : default; var p = on ? e.PointAt(s) + n * lat : default;
                        on &= JunctionOutline.InPoly(js.res.outline, p - js.origin) && !SpLineOff(e, k, s); foreach (var h in js.res.holes) on &= !JunctionOutline.InPoly(h, p - js.origin);
                        if (!on) { st = null; continue; }
                        if (st == null)
                        {
                            st = throughPool.Count > 0 ? throughPool.Pop() : new ThroughStrip(); st.armA = e.index; st.armB = -4; RsPaintU(e, true, out int slot, out float uR, out float uL); st.half = half; st.slot = slot; st.uR = uR; st.uL = uL; st.x0 = st.z0 = float.MaxValue; st.x1 = st.z1 = float.MinValue;
                            throughStrips.Add(st); SpUnder++; var b = p - (fromA ? e.TangentAt(s) : -e.TangentAt(s)) * 0.24f; Put(st, b, n, s);
                        }
                        Put(st, p, n, s);
                    }
                    void Put(ThroughStrip x, Vector2 p, Vector2 n, float s) { var c = p - o; x.c.Add(c); x.n.Add(fromA ? n : -n); x.v.Add((e.vOff + e.vDir * s) / RoadVTile); if (x.c.Count > 1) x.paint.Add(true); x.x0 = Mathf.Min(x.x0, c.x - half); x.x1 = Mathf.Max(x.x1, c.x + half); x.z0 = Mathf.Min(x.z0, c.y - half); x.z1 = Mathf.Max(x.z1, c.y + half); }
                }
            }
            for (int q = throughStrips.Count - 1; q >= 0; q--) if (throughStrips[q].armB == -4 && throughStrips[q].c.Count < 2) throughStrips.RemoveAt(q);
        }
        public static int SpUnder;
        /// <summary>(tools) Every line painted on every surveyed patch: owner, kind (S: a road parting into its halves), the arms whose line it is, its length and the painted metres of it.</summary>
        public static string SpStripList(CityMap map, Trims world)
        {
            var inv = System.Globalization.CultureInfo.InvariantCulture; var sb = new System.Text.StringBuilder("node\tkind\tarms\ta\tb\tslot\tuR\tmetres\tpainted\n"); var t = SurfaceTrims(map, world);
            foreach (var js in JunctionSurfaces.All)
            {
                if (!js.survey || !js.Solved) continue; string arms = ""; foreach (var a in js.res.arms) arms += (arms.Length > 0 ? "," : "") + a.id; bool split = SpSplitEnd(map, js, out _, out _, out _);
                try
                {
                    ReleaseStrips(); SpThroughLines(map, t, js, Vector3.zero); SpCarryLines(map, t, js, Vector3.zero); int n = 0;
                    foreach (var st in throughStrips)
                    {
                        float all = 0f, on = 0f; for (int q = 0; q + 1 < st.c.Count; q++) { float d = (st.c[q + 1] - st.c[q]).magnitude; all += d; if (q < st.paint.Count && st.paint[q]) on += d; }
                        sb.Append(string.Format(inv, "{0}\t{1}\t{2}\t{3}\t{4}\t{5}\t{6:0.000}\t{7:0.0}\t{8:0.0}\n", js.ownerNode, split ? "S" : "-", arms, st.armA, st.armB, st.slot, st.uR, all, on)); n++;
                    }
                    if (n == 0) sb.Append(string.Format(inv, "{0}\t{1}\t{2}\t-1\t-1\t0\t0\t0\t0\n", js.ownerNode, split ? "S" : "-", arms));
                }
                catch (System.Exception ex) { sb.Append($"{js.ownerNode}\tERROR {ex.Message}\n"); }
                ReleaseStrips();
            }
            return sb.ToString();
        }
        /// <summary>(tools) A number for the painted lines of every surveyed patch: two settings are the same picture where the numbers are.</summary>
        public static Dictionary<int, long> SpStripSums(CityMap map, Trims world)
        {
            var r = new Dictionary<int, long>(); var t = SurfaceTrims(map, world);
            foreach (var js in JunctionSurfaces.All)
            {
                if (!js.survey || !js.Solved) continue; double sum = 0;
                try { ReleaseStrips(); SpThroughLines(map, t, js, Vector3.zero); SpCarryLines(map, t, js, Vector3.zero); SpEdgeLines(map, js, Vector3.zero); SpGlyphs(map, t, js, Vector3.zero); SpStopBars(map, t, js, Vector3.zero); SpMarkLines(map, t, js, Vector3.zero); foreach (var st in throughStrips) for (int q = 0; q + 1 < st.c.Count && q < st.paint.Count; q++) if (st.paint[q]) { var a = st.c[q] - js.origin; var b = st.c[q + 1] - js.origin; sum += (b - a).magnitude * (1.0 + 0.01 * (a.x + b.x) + 0.017 * (a.y + b.y)); } } catch (System.Exception) { sum = -1; }
                ReleaseStrips(); r[js.ownerNode] = (long)(sum * 50.0);
            }
            return r;
        }

        static bool YcOurs(PaintMark mk, List<CityMap.Edge> roads) { if (mk.what == null || !mk.what.Contains("mouth of e")) return false; foreach (var x in roads) if (mk.what.EndsWith("mouth of e" + x.index)) return true; return false; }
        static void YcRange(YcRun r, int clear, out int i0, out int i1)
        {
            i0 = r.q.Length; i1 = -1; for (int i = r.own; i < r.q.Length; i++) if (r.w[i] <= 0f || i == r.nx || (i >= r.z0 && i < r.z1) || (r.q[i] - r.p[i]).sqrMagnitude > 2.25e-4f) { i0 = Mathf.Min(i0, i); i1 = Mathf.Max(i1, i); }
            if (r.way0 < 9999) i0 = Mathf.Min(i0, r.way0 + 2); i0 = Mathf.Max(r.own > 0 ? r.own - 1 : 0, i0 - 2); i1 = Mathf.Min(r.q.Length - 1, Mathf.Max(i1 + 2, clear));
        }
        /// <summary>The run's end (index end, 0 or the last) stands before a patch's row, and the curve comes within 1.2 m of it: to the end, and the line's own place on the row.</summary>
        static bool YcTail(YcRun r, int end, int i, out int j, out Vector2 p)
        {
            j = i; p = default; var a = r.arm[end]; if (r.arm[i] != a || a.len > a.e.length - 0.01f || (end == 0 && r.own > 0)) return false; float D(int q) => a.atA ? r.s[q] : a.e.length - r.s[q]; if (a.len - D(end) > 0.7f || a.len - D(end) < 0.02f || a.len - D(i) > 1.2f) return false;
            float s = a.atA ? a.len : a.e.length - a.len; if (!YcLat(a.e, a.k, s, out float lat)) return false; p = a.e.PointAt(s) + LineModel.LineNormal(a.e, s) * lat; j = end; return true;
        }
        static void YcLay(CityMap map, YcRun r, List<CityMap.Edge> roads, int clear, bool pairStays = false)
        {
            YcRange(r, clear, out int i0, out int i1); if (i1 <= i0) return; if (LineModel.HairEndOn) YcHairEnds(r, i0, i1);
            // a patch begins right after the curve (or before it): the curve goes on to its row, a road's last half metre takes no paint of its own (n17261: 35 cm without a line)
            bool tailA = YcTail(r, 0, i0, out int j0, out Vector2 pA), tailB = YcTail(r, r.q.Length - 1, i1, out int j1, out Vector2 pB); if (tailA) i0 = j0; if (tailB) i1 = j1; float half = LineModel.LayoutOf(r.arm[i1].e).half;
            // the roads' own lines are left out there (32 cm less than the curve goes: a section may stand 30 cm beside the mark's end, and where the two lie on each other a hair of the road's own line shows): first in the list, a mark before them would hold; a dotted mouth of one of these roads goes
            for (int from = i0; from <= i1;)
            {
                var a = r.arm[from]; int to = from; while (to + 1 <= i1 && r.arm[to + 1] == a) to++; var e = a.e; if (pairStays && from < r.nx) { from = to + 1; continue; }   /* (the other half's line goes on from the same one) */ float s0 = from == i0 && from < to && r.own == 0 ? Mathf.Lerp(r.s[from], r.s[from + 1], 0.64f) : r.s[from], s1 = to == i1 && to > from ? Mathf.Lerp(r.s[to], r.s[to - 1], 0.64f) : r.s[to]; bool toA = (from > i0 && from > 0 && r.arm[from - 1] != a) || (tailA && from == i0), toB = to < i1 || (tailB && to == i1); float near = a.atA ? 0f : e.length, far = a.atA ? a.len : e.length - a.len; bool second = from >= r.nx;
                if (toA) s0 = second ? near : far; if (toB) s1 = second ? far : near; if (from <= r.nx - 1 && to == r.nx - 1) s1 = near; if (from == r.nx) s0 = near; float lo = Mathf.Min(s0, s1), hi = Mathf.Max(s0, s1);
                if (!Marks.TryGetValue(e.index, out var ms)) Marks[e.index] = ms = new List<PaintMark>(2); foreach (var mk in ms) if (mk.k == a.k && mk.s0 < hi && mk.s1 > lo && YcOurs(mk, roads)) mk.s0 = mk.s1 = -9f;
                ms.Insert(0, new PaintMark { style = MkOff, edge = e.index, s0 = lo, s1 = hi, k = a.k, what = "split: drawn by the curve" });
                // the turn lane's broken line beside its solid one ends with it
                if (!e.oneway) { YcLat(e, a.k, r.s[from], out float lat); var lay = LineModel.LayoutOf(e); var ks = new List<int>(); foreach (var l in ycTmp) if (l.k != a.k && lay.kind[l.k] == LineModel.KYellowDash && Mathf.Abs(l.lat - lat) < 0.45f) ks.Add(l.k); foreach (int k in ks) ms.Insert(0, new PaintMark { style = MkOff, edge = e.index, s0 = lo, s1 = hi, k = k, what = "split: drawn by the curve" }); }
                from = to + 1;
            }
            var byE = new Dictionary<CityMap.Edge, List<Vector2[]>>();
            for (int i = tailA ? i0 - 1 : i0; i < (tailB ? i1 + 1 : i1); i++)
            {
                int ia = Mathf.Max(i, i0), ib = Mathf.Min(i + 1, i1); var a = i < i0 ? pA : r.q[ia]; var b = i >= i1 ? pB : r.q[ib]; var mid = 0.5f * (a + b); var ea = r.arm[ia]; float sm = 0.5f * (r.s[ia] + (r.arm[ib] == ea ? r.s[ib] : r.s[ia]));
                // a crosswalk, a stop bar: the line is broken there as it was
                bool broken = false; if (r.w[ia] > 0f && Marks.TryGetValue(ea.e.index, out var ms)) foreach (var mk in ms) if (mk.style == MkOff && (mk.k == ea.k || mk.k < 0) && mk.what != "split: drawn by the curve" && sm > mk.s0 && sm < mk.s1) broken = true; if (broken) continue;
                foreach (var x in roads)
                {
                    CityElevation.ProjectOn(x, mid, out float s); if ((x.PointAt(s) - mid).sqrMagnitude > 400f) continue;
                    Vector2 F(Vector2 q) { CityElevation.ProjectOn(x, q, out float s1); var u1 = x.TangentAt(s1); var r1 = q - x.PointAt(s1); return new Vector2(r1.x * -u1.y + r1.y * u1.x, s1 + (s1 < 0.02f || s1 > x.length - 0.02f ? Vector2.Dot(r1, u1) : 0f)); }
                    var fa = F(a); var fb = F(b); float ds = fb.y - fa.y, len = (b - a).magnitude; if (Mathf.Abs(ds) < 0.02f) continue; var hw = new Vector2(half * Mathf.Clamp(len / Mathf.Abs(ds), 1f, 2f), 0f); if (a == (tailA ? pA : r.q[i0])) fa.y -= 0.02f * Mathf.Sign(ds); if (b == (tailB ? pB : r.q[i1])) fb.y += 0.02f * Mathf.Sign(ds);
                    var pc = new[] { fa - hw, fa + hw, fb + hw, fb - hw }; if (Mathf.Max(fa.y, fb.y) < 0.01f || Mathf.Min(fa.y, fb.y) > x.length - 0.01f) continue;
                    LineModel.Extents(x, s, out float eM, out float eP); if (0.5f * (fa.x + fb.x) > eP + 0.2f || 0.5f * (fa.x + fb.x) < -eM - 0.2f) continue; if (!byE.TryGetValue(x, out var pl)) byE[x] = pl = new List<Vector2[]>(); pl.Add(pc);
                }
            }
            foreach (var kv in byE)
            {
                var bp = new List<float>(); foreach (var pc in kv.Value) foreach (var v in pc) bp.Add(Mathf.Clamp(v.y, 0f, kv.Key.length)); bp.Sort(); var uq = new List<float>(bp.Count); foreach (float v in bp) if (uq.Count == 0 || v - uq[uq.Count - 1] > 0.02f) uq.Add(v); if (uq.Count < 2) continue;
                AddMark(new PaintMark { style = MkGlyph, edge = kv.Key.index, s0 = uq[0], s1 = uq[uq.Count - 1], pieces = kv.Value, bps = uq.ToArray(), side = 0, zone = SpSplitZone, what = "split: the half's yellow line", yellow = true });
            }
        }
    }
}
