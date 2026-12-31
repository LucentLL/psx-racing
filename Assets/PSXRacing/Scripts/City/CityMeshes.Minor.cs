using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.City
{
    // ======================================================================
    //  ROADS PASS L8 (plan A13): THROUGH LINES ACROSS MINOR MOUTHS.
    //
    //  Before L8 every junction fan was a bare slab: a road's centre line,
    //  lane lines and far edge line stopped at the mouth of every side street
    //  it passed, as they do only at a signalised junction. Where a road goes
    //  straight on past a lesser street with no signal and no stop of its
    //  own, its paint runs on across the mouth (MUTCD 3B: the through lines
    //  are continued, the near-side edge line is broken where the street
    //  opens).
    //
    //  The lines are cut INTO the fan (critic C5: no lift, no second surface
    //  over the first): each fan triangle loses the strip of each line that
    //  crosses it, and that strip is drawn in the through road's own slot at
    //  the line's own texels, on the fan triangle's plane - the same column
    //  the road's ribbon draws the line from, its dash phase carried on from
    //  the arm it leaves. A broken line cut from a solid column (synth) is
    //  cut into its 10 ft dashes the same way. Draws: the arm's slot is the
    //  tile's already wherever its ribbon is.
    // ======================================================================
    public static partial class CityMeshes
    {
        public static bool ThroughPaintOn = System.Environment.GetEnvironmentVariable("PSX_CITY_THROUGHPAINT") != "0";

        /// <summary>A13's counts (the MARKS report): junctions that carry
        /// through lines, the lines and metres drawn, and why the others
        /// do not (one count per reason, first reason wins).</summary>
        public static class ThroughStats
        {
            public static int junctions, lines, nearEdgesDropped, synthLines, noPartner;
            public static float metres;
            public static int skipSignal, skipAllWay, skipStop, skipRank, skipAngle, skipNoLines, skipCluster, skipStructure, skipRoundabout;
            public static void Reset()
            {
                junctions = lines = nearEdgesDropped = synthLines = noPartner = 0; metres = 0f;
                skipSignal = skipAllWay = skipStop = skipRank = skipAngle = skipNoLines = skipCluster = skipStructure = skipRoundabout = 0;
            }
        }

        /// <summary>One through line across a fan: its centre points and
        /// left normals (tile frame, plan), half width, the U at its right
        /// (lat - half) and left side, V at each point, which quads are paint
        /// (a synth line's dashes), and the slot it is drawn in.</summary>
        sealed class ThroughStrip
        {
            public readonly List<Vector2> c = new List<Vector2>(32), n = new List<Vector2>(32);
            public readonly List<float> v = new List<float>(32);
            public readonly List<bool> paint = new List<bool>(32);
            public float half, uR, uL;
            public int slot;
            public float x0, z0, x1, z1;
            public int armA = -1, armB = -1;   // (PATCH-5) the edge(s) whose line this is (-3: a patch's outline edge line)
            public string traced; public float tracedOn;   // (tools: SpMarkTrace)
        }
        static readonly List<ThroughStrip> throughStrips = new List<ThroughStrip>(8);
        static readonly Stack<ThroughStrip> throughPool = new Stack<ThroughStrip>();
        static readonly List<LineModel.LineAt> tpLinesA = new List<LineModel.LineAt>(12), tpLinesB = new List<LineModel.LineAt>(12);
        static readonly HashSet<int> tpUsedB = new HashSet<int>();
        /// <summary>Round 4: while CrossingLines draws a fan holding a junction-complex link.</summary>
        static bool tpNoEdges;
        /// <summary>(road-surface round 2) Over 0: ThroughPair pairs two arms' lines where one, carried straight on, comes
        /// within this of the other in the WORLD (measured arms' lanes sit on their kerbs, not at a fixed place off their
        /// map lines).</summary>
        static float tpWorldTol;

        static void ReleaseStrips()
        {
            foreach (var s in throughStrips)
            {
                s.c.Clear(); s.n.Clear(); s.v.Clear(); s.paint.Clear(); s.armA = s.armB = -1;
                throughPool.Push(s);
            }
            throughStrips.Clear();
        }

        /// <summary>
        /// The through lines a lone fan carries (A13), into
        /// <see cref="throughStrips"/>, tile frame. A junction qualifies when
        /// two non-link arms go straight through it (cos below -0.85), every
        /// other arm meets them at 60 degrees or more and is of no higher class
        /// than the lower of the two, no arm is a roundabout's, the node is not
        /// a signal's, not an all-way stop and no stop is tagged on either
        /// through arm, and the fan is a lone one on the ground. A line is drawn
        /// where both through arms paint one of the same kind within 0.3 m of
        /// each other (laterals in the frame of travel); an edge line on a side
        /// a street opens on is not.
        /// </summary>
        static bool ThroughLines(CityMap map, Trims trims, int n, Vector3 origin, bool count)
        {
            ReleaseStrips();
            if (!ThroughPaintOn || !trims.patch[n]) return false;
            if (LineModel.SplitFanOn && SfLines(map, trims, n, origin)) return true;   // (LANES 12-25) a road that parts round its median
            // leftover item 3: a junction where a road crosses another at a skew
            // carries its main road's lines across (CrossingLines)
            if (!count && CrossingsOn && CrossingFan(trims, n)) return CrossingLines(map, trims, n, origin);
            if (!count && BarLines(map, trims, n, origin)) return true;   // (MEDIANS-1222) a signal's: its arms' own lines, on to their stop bars
            if (trims.ClusterOfNode(n) != null) { if (count) ThroughStats.skipCluster++; return false; }
            var list = map.nodeEdges[n];
            if (list.Count < 3 || list.Count > 4) return false;
            int iA = -1, iB = -1; float best = 1f;
            for (int i = 0; i < list.Count; i++)
                for (int j = i + 1; j < list.Count; j++)
                {
                    var ei = map.edges[list[i]]; var ej = map.edges[list[j]];
                    if (ei.a == ei.b || ej.a == ej.b || ei.link || ej.link) continue;
                    if (IsJcl(ei) || IsJcl(ej)) continue;   // round 4: never through a junction-complex link
                    float d = Vector2.Dot(OutDir(ei, n), OutDir(ej, n));
                    if (d < best) { best = d; iA = i; iB = j; }
                }
            if (iA < 0 || best >= ThroughCos) { if (count) ThroughStats.skipAngle++; return false; }
            var A = map.edges[list[iA]]; var B = map.edges[list[iB]];
            var dA = OutDir(A, n);
            int thrCls = Mathf.Min(A.cls, B.cls);
            bool sideLeft = false, sideRight = false;
            List<CityMap.Edge> bay = null;   // (LANES 12-25) a turn bay through the median: the yellow line is open only where the bay crosses it
            // travel: in along A, out along B; left of travel is +left of -dA
            var travel = -dA;
            for (int i = 0; i < list.Count; i++)
            {
                if (i == iA || i == iB) continue;
                var s = map.edges[list[i]];
                if (s.a == s.b) continue;
                if (s.roundabout) { if (count) ThroughStats.skipRoundabout++; return false; }
                var ds = OutDir(s, n);
                // (ROADSALL, 12-23) a slip road at a slant on one side of a one-way road: the road's own lines run on past it, all but the edge line on that side
                if (SpAwayOn && SurveyPatchOn && s.link && A.oneway && B.oneway && list.Count == 3) { var q9 = s.PointAt(s.a == n ? Mathf.Min(15f, s.length) : Mathf.Max(0f, s.length - 15f)) - map.nodes[n]; float x9 = travel.x * q9.y - travel.y * q9.x; if (Mathf.Abs(x9) > 1f) { if (x9 > 0f && LineModel.CrossLineOn && MedianBay(map, s, n, A, travel)) (bay ??= new List<CityMap.Edge>(1)).Add(s); else if (x9 > 0f) sideLeft = true; else sideRight = true; SpAwayThrough++; continue; } }
                if (Mathf.Abs(Vector2.Dot(ds, dA)) > 0.5f || Mathf.Abs(Vector2.Dot(ds, OutDir(B, n))) > 0.5f) { if (count) ThroughStats.skipAngle++; return false; }
                if (s.cls > thrCls) { if (count) ThroughStats.skipRank++; return false; }
                if (travel.x * ds.y - travel.y * ds.x > 0f) sideLeft = true; else sideRight = true;
            }
            if (A.roundabout || B.roundabout) { if (count) ThroughStats.skipRoundabout++; return false; }
            int ctl = CitySignals.ControlAt(map, trims, n, A.index, B.index, out bool throughStops);
            if (ctl == 4) { if (count) ThroughStats.skipSignal++; return false; }
            if (ctl == 3) { if (count) ThroughStats.skipAllWay++; return false; }
            if (throughStops) { if (count) ThroughStats.skipStop++; return false; }
            if (FanOnStructure(map, trims, n)) { if (count) ThroughStats.skipStructure++; return false; }

            int drawnN = ThroughPair(map, trims, A, n, B, n, sideLeft, sideRight, origin, count, bay);
            if (drawnN > 0 && count) ThroughStats.junctions++;
            return drawnN > 0;
        }

        /// <summary>The through lines of one pair of arms across a fan: in
        /// along A (meeting the fan at node nA), out along B (at nB; a
        /// cluster's arms meet it at different members), into
        /// <see cref="throughStrips"/>. <paramref name="gaps"/> (a crossing,
        /// leftover item 3): the roads crossing this one inside the junction -
        /// its edge lines are broken over their pavement, and no edge line is
        /// dropped for a side street.</summary>
        static int ThroughPair(CityMap map, Trims trims, CityMap.Edge A, int nA, CityMap.Edge B, int nB, bool sideLeft, bool sideRight,
                               Vector3 origin, bool count, List<CityMap.Edge> gaps)
        {
            float sA = A.a == nA ? trims.atA[A.index] : A.length - trims.atB[A.index];
            float sB = B.a == nB ? trims.atA[B.index] : B.length - trims.atB[B.index];
            LineModel.LinesAt(A, sA, tpLinesA);
            LineModel.LinesAt(B, sB, tpLinesB);
            if (tpLinesA.Count == 0 || tpLinesB.Count == 0) { if (count) ThroughStats.skipNoLines++; return 0; }
            var layA = LineModel.LayoutOf(A); var layB = LineModel.LayoutOf(B);
            float sgnA = A.b == nA ? 1f : -1f;    // A's s along the travel
            float sgnB = B.a == nB ? 1f : -1f;    // B's s along the travel (out of the node)
            var pA = A.PointAt(sA); var rA = RightAt(map, trims, A, sA, out _);
            var pB = B.PointAt(sB); var rB = RightAt(map, trims, B, sB, out _);
            var tA = A.TangentAt(sA) * sgnA; var tB = B.TangentAt(sB) * sgnB;
            int slot = (int)SlotOf(A.profile, SurfaceOf(A, false));
            float PH = layA.half;
            // (LANES-4) a planned road's lanes may still be moving over on their taper across the mouth: the same lines, compared with
            // that sideways move taken out (they were taken for other lines and the road lost its paint past the side street)
            float slSwing = 0f;
            if (A.plan != null || B.plan != null)
            {
                float swA = LineModel.ShiftAt(A, sA) * (sgnA > 0f ? 1f : -1f), swB = LineModel.ShiftAt(B, sB) * (sgnB > 0f ? 1f : -1f);
                if (Mathf.Abs(swA - swB) <= Mathf.Max(0.3f, Vector2.Distance(pA, pB) / 10f)) slSwing = swA - swB;
            }
            tpUsedB.Clear();
            var order = gaps != null && LineModel.CrossLineOn && A.oneway && B.oneway && gaps.Count == 1 && gaps[0].link ? BayPartners(layA, layB, sgnA, sgnB, Vector2.Distance(pA, pB)) : null;   // (LANES 12-25)
            int drawn = 0;
            foreach (var la in tpLinesA)
            {
                byte ka = layA.kind[la.k];
                bool edgeA = ka == LineModel.KEdgeP || ka == LineModel.KEdgeM;
                if (pwPhase.Count > 0 && pwPhase.ContainsKey(B.index) && PwOff(A, la.k)) continue;   // (LANES 145) both streets have this line from their profile, over the mouth too: the rules laid it a second time, solid and up to 2 ft beside it
                float leftA = sgnA > 0f ? la.lat : -la.lat;
                if (edgeA && tpNoEdges) continue;   // round 4: no edge line across a median crossing
                // an edge line on the side a street opens on is broken there
                if (gaps == null && edgeA && ((leftA > 0f && sideLeft) || (leftA < 0f && sideRight))) { if (count) ThroughStats.nearEdgesDropped++; continue; }
                int match = -1; float bestD = tpWorldTol > 0f ? tpWorldTol : 0.3f;
                // (road-surface round 2) where the line, carried straight on, meets B's section (its lateral there)
                float expB = float.NaN;
                if (tpWorldTol > 0f)
                {
                    // a line keeps its lateral along its own edge: at A's node end, read in B's frame at B's node end
                    float sNA = A.a == nA ? 0f : A.length, sNB = B.a == nB ? 0f : B.length;
                    var tNA = A.TangentAt(sNA); var tNB = B.TangentAt(sNB);
                    expB = Vector2.Dot(A.PointAt(sNA) + new Vector2(-tNA.y, tNA.x) * la.lat - B.PointAt(sNB), new Vector2(-tNB.y, tNB.x));
                }
                if (order != null) match = order[tpLinesA.IndexOf(la)];
                else for (int j = 0; j < tpLinesB.Count; j++)
                {
                    if (tpUsedB.Contains(j)) continue;
                    var lb = tpLinesB[j];
                    byte kb = layB.kind[lb.k];
                    bool edgeB = kb == LineModel.KEdgeP || kb == LineModel.KEdgeM;
                    if (edgeA != edgeB || (!edgeA && ka != kb)) continue;
                    float leftB = sgnB > 0f ? lb.lat : -lb.lat;
                    float d = float.IsNaN(expB) ? Mathf.Abs(leftA - leftB - slSwing) : Mathf.Abs(expB - lb.lat);
                    if (edgeA && SpAwayOn && SurveyPatchOn && A.oneway && B.oneway && (A.plan != null || B.plan != null)) d *= 0.4f;   // (ROADSALL) a planned road's edge line may stand up to 0.75 m over past the joint: one line, eased
                    if (d < bestD) { bestD = d; match = j; }
                }
                if (match < 0) { if (count) ThroughStats.noPartner++; continue; }
                tpUsedB.Add(match);
                var lbm = tpLinesB[match];
                // the two ends on the lines' own laterals, plan, world
                Vector2 P0 = pA + rA * la.lat, P1 = pB + rB * lbm.lat;
                float chord = Vector2.Distance(P0, P1);
                if (chord < 0.2f) continue;
                var st = throughPool.Count > 0 ? throughPool.Pop() : new ThroughStrip();
                st.half = PH; st.slot = slot;
                float srcM = layA.srcM[la.k];
                st.uR = (srcM + PH) / layA.W; st.uL = (srcM - PH) / layA.W;
                bool synth = layA.synth[la.k];
                // (ROADS-2C) a texture-dashed line over a fill of the plain slab (one surface): its gaps are the fill's own
                // pavement, not the line's column of its road's texture (a dark thread between the dashes); split at the dash
                // ends as a synth line is (the texture's dash is the first quarter of each repeat, as a synth line's)
                bool dashCut = synth || (JOutlineOn && (ka == LineModel.KWhiteDash || ka == LineModel.KYellowDash));
                bool bend = Vector2.Dot(tA.normalized, tB.normalized) < Mathf.Cos(5f * Mathf.Deg2Rad);
                if (!bend && SpAwayOn && SurveyPatchOn && (A.plan != null || B.plan != null)) bend = Vector2.Dot((P1 - P0) / chord, tA.normalized) < Mathf.Cos(2f * Mathf.Deg2Rad);   // (ROADSALL) moving over: eased, no kink at either end
                // the samples, plus a synth line's dash ends
                // a straight line is one quad (cut into the fan once); a bend every 2 m
                int segs = gaps != null ? Mathf.Max(2, Mathf.CeilToInt(chord / 1.5f)) : bend ? Mathf.Max(2, Mathf.CeilToInt(chord / 2f)) : 1;
                float v0 = (A.vOff + A.vDir * sA) / RoadVTile, dv = A.vDir * sgnA / RoadVTile;
                Vector2 Pt(float u)
                {
                    if (!bend) return Vector2.Lerp(P0, P1, u);
                    // cubic Hermite, end tangents the arms' travel directions
                    float u2 = u * u, u3 = u2 * u;
                    var m0 = tA.normalized * chord; var m1 = tB.normalized * chord;
                    return (2f * u3 - 3f * u2 + 1f) * P0 + (u3 - 2f * u2 + u) * m0 + (-2f * u3 + 3f * u2) * P1 + (u3 - u2) * m1;
                }
                // arc lengths at the metre samples
                var us = tpU; us.Clear();
                for (int i = 0; i <= segs; i++) us.Add((float)i / segs);
                if (dashCut)
                {
                    // a dash's ends: V crosses a whole repeat or its first quarter
                    float len = 0f; var prev = P0;
                    tpArc.Clear(); tpArc.Add(0f);
                    for (int i = 1; i <= segs; i++) { var q = Pt(us[i]); len += Vector2.Distance(prev, q); prev = q; tpArc.Add(len); }
                    float va = v0, vb = v0 + dv * len;
                    float lo = Mathf.Min(va, vb), hi = Mathf.Max(va, vb);
                    for (float k = Mathf.Floor(lo); k <= hi + 1f; k += 1f)
                        foreach (float br in new[] { k, k + 0.25f })
                        {
                            if (br <= lo || br >= hi) continue;
                            float arc = (br - v0) / dv;
                            // the u at that arc length
                            for (int i = 1; i <= segs; i++)
                                if (tpArc[i] >= arc)
                                {
                                    float f = (arc - tpArc[i - 1]) / Mathf.Max(1e-5f, tpArc[i] - tpArc[i - 1]);
                                    us.Add(Mathf.Lerp(us[i - 1], us[i], f));
                                    break;
                                }
                        }
                    us.Sort();
                    ThroughStats.synthLines += count ? 1 : 0;
                }
                float arcAcc = 0f; Vector2 last = Vector2.zero;
                st.x0 = st.z0 = float.MaxValue; st.x1 = st.z1 = float.MinValue;
                for (int i = 0; i < us.Count; i++)
                {
                    if (i > 0 && us[i] - us[i - 1] < 1e-4f) continue;
                    var q = Pt(us[i]);
                    if (st.c.Count > 0) arcAcc += Vector2.Distance(last, q);
                    last = q;
                    // the left normal: the curve's own (the ends: the arms')
                    Vector2 tg = i == 0 ? tA : i == us.Count - 1 ? tB : (Pt(Mathf.Min(1f, us[i] + 1e-3f)) - Pt(Mathf.Max(0f, us[i] - 1e-3f)));
                    tg = tg.sqrMagnitude > 1e-10f ? tg.normalized : tA.normalized;
                    var nl = new Vector2(-tg.y, tg.x);
                    // the ends sit on the arms' own cross-sections: their normals
                    if (i == 0) nl = rA * (sgnA > 0f ? 1f : -1f);
                    if (i == us.Count - 1) nl = rB * (sgnB > 0f ? 1f : -1f);
                    var cq = new Vector2(q.x - origin.x, q.y - origin.z);
                    st.c.Add(cq); st.n.Add(nl.normalized);
                    st.v.Add(v0 + dv * arcAcc);
                    st.x0 = Mathf.Min(st.x0, cq.x - PH); st.x1 = Mathf.Max(st.x1, cq.x + PH);
                    st.z0 = Mathf.Min(st.z0, cq.y - PH); st.z1 = Mathf.Max(st.z1, cq.y + PH);
                }
                for (int i = 0; i + 1 < st.c.Count; i++)
                {
                    bool paint = true;
                    if (dashCut) paint = Mathf.Repeat(0.5f * (st.v[i] + st.v[i + 1]), 1f) < 0.25f;
                    // a crossing: the edge line is broken where a crossing road's pavement lies
                    if (paint && gaps != null && edgeA)
                    {
                        var mid = 0.5f * (st.c[i] + st.c[i + 1]) + new Vector2(origin.x, origin.z);
                        foreach (var g in gaps)
                        {
                            CityElevation.ProjectOn(g, mid, out float gs);
                            if (Vector2.Distance(g.PointAt(gs), mid) < g.HalfMax) { paint = false; break; }
                        }
                    }
                    st.paint.Add(paint);
                }
                // the line's normals point to ITS left; laterals in LinesAt are
                // + left of a->b: on an arm entered against its direction the
                // strip's left is the edge's right, so U swaps
                if (sgnA < 0f) { float t = st.uR; st.uR = st.uL; st.uL = t; }
                throughStrips.Add(st);
                drawn++;
                if (count) { ThroughStats.lines++; ThroughStats.metres += arcAcc; }
            }
            return drawn;
        }
        /// <summary>(tools) Which rule kept the through lines of a node back.</summary>
        public static string ThroughWhy(CityMap map, Trims trims, int n)
        {
            trims = SurfaceTrims(map, trims); trims = trims.control ?? trims; var fs = typeof(ThroughStats).GetFields(); var was = new object[fs.Length]; for (int i = 0; i < fs.Length; i++) was[i] = fs[i].GetValue(null);
            bool any = ThroughLines(map, trims, n, Vector3.zero, true); var sb = new System.Text.StringBuilder($"patch {trims.patch[n]} cluster {trims.ClusterOfNode(n) != null} drawn {any} strips {throughStrips.Count}:");
            for (int i = 0; i < fs.Length; i++) { var v = fs[i].GetValue(null); if (!v.Equals(was[i])) sb.Append($" {fs[i].Name} {was[i]}->{v}"); }
            foreach (int ei in map.nodeEdges[n]) { var e = map.edges[ei]; sb.Append($"; e{ei} trim {trims.TrimAt(e, n):0.0} ctl {CitySignals.ControlAt(map, trims, n, ei, ei, out bool st)}{(st ? " stop" : "")}"); }
            ReleaseStrips(); return sb.ToString();
        }
        static readonly List<float> tpU = new List<float>(48), tpArc = new List<float>(48);

        /// <summary>Diagnostics (CityJunctionProbe): the through lines a fan
        /// carries - each strip's ends (world), half width, U and dash quads.</summary>
        public static string DebugThrough(CityMap map, Trims trims, int n)
        {
            var sb = new System.Text.StringBuilder();
            bool crossing = CrossingsOn && CrossingFan(trims, n);
            bool any = ThroughLines(map, trims, n, Vector3.zero, false);
            sb.Append($"through lines {(any ? throughStrips.Count : 0)} ({(crossing ? "crossing fan" : "lone fan")})");
            if (any)
                foreach (var s in throughStrips)
                {
                    int dashes = 0; foreach (bool p in s.paint) if (!p) dashes++;
                    var a = s.c[0]; var b = s.c[s.c.Count - 1];
                    sb.Append($"; ({a.x:0.0},{a.y:0.0})->({b.x:0.0},{b.y:0.0}) half {s.half:0.00} u {s.uR:0.000}..{s.uL:0.000} slot {s.slot} quads {s.paint.Count} gaps {dashes}");
                }
            ReleaseStrips();
            return sb.ToString();
        }

        /// <summary>Does this fan (or its cluster) hold a node where a road
        /// crosses another at a skew (leftover item 3)?</summary>
        static bool CrossingFan(Trims t, int n)
        {
            var f = CrossingNodeFlags;
            if (f == null) return false;
            var cl = t.ClusterOfNode(n);
            if (cl == null) return n < f.Length && f[n];
            foreach (int m in cl.nodes) if (m < f.Length && f[m]) return true;
            return false;
        }

        static readonly List<(CityMap.Edge e, int node, Vector2 dir)> clArms = new List<(CityMap.Edge, int, Vector2)>(16);
        static readonly List<CityMap.Edge> clEdges = new List<CityMap.Edge>(24), clGaps = new List<CityMap.Edge>(24);
        static readonly List<(int i, int j, float d, int cls)> clPairs = new List<(int, int, float, int)>(16);

        /// <summary>
        /// THE MAIN ROAD'S LINES ACROSS A CROSSING (leftover item 3; review of
        /// the first AFTER photo of Little Rock Road: an unpainted plaza under
        /// the deck). Where a road crosses another at a skew the two pavements
        /// overlap for 15-30 m, all of it the junction's - and a road keeps its
        /// lanes across that. The main road's straight-through pairs of arms
        /// (not ramps: the first pair and any carriageway running parallel to
        /// it - a divided road's two halves; never a road crossing it) carry
        /// their lane lines across the fan, and their edge lines too, broken
        /// where a crossing road's pavement lies. The crossing roads' own lines
        /// stop at the junction.
        /// </summary>
        static bool CrossingLines(CityMap map, Trims trims, int n, Vector3 origin)
        {
            int key = FanKey(trims, n);
            if (FanOnStructure(map, trims, key)) return false;
            clArms.Clear(); clEdges.Clear(); clPairs.Clear();
            var cl = trims.ClusterOfNode(key);
            int members = cl != null ? cl.nodes.Length : 1;
            for (int k = 0; k < members; k++)
            {
                int m = cl != null ? cl.nodes[k] : key;
                foreach (int ei in map.nodeEdges[m])
                {
                    var e = map.edges[ei];
                    if (e.a == e.b || e.length < 0.01f) continue;
                    if (!clEdges.Contains(e)) clEdges.Add(e);
                    // round 4: a link inside the junction complex is never a
                    // through arm (its pavement still breaks the lines: clGaps)
                    if (!trims.Internal(ei) && !IsJcl(e)) clArms.Add((e, m, OutDir(e, m)));
                }
            }
            for (int i = 0; i < clArms.Count; i++)
                for (int j = i + 1; j < clArms.Count; j++)
                {
                    var ei = clArms[i].e; var ej = clArms[j].e;
                    if (ei.link || ej.link || ei == ej || ei.roundabout || ej.roundabout) continue;
                    float d = Vector2.Dot(clArms[i].dir, clArms[j].dir);
                    if (d >= ThroughCos) continue;
                    clPairs.Add((i, j, d, Mathf.Min(ei.cls, ej.cls)));
                }
            if (clPairs.Count == 0) return false;
            // round 4: a divided road's median crossing (a junction-complex
            // link among the fan's edges) is one intersection - no edge line is
            // carried across it (its pieces between the crossing's pavement
            // read as a dashed line along the median: MUTCD carries no edge
            // line through an intersection); lane lines still are
            tpNoEdges = false;
            foreach (var e in clEdges) if (IsJcl(e)) { tpNoEdges = true; break; }
            clPairs.Sort((x, y) => x.cls != y.cls ? y.cls.CompareTo(x.cls) : x.d.CompareTo(y.d));
            int drawn = 0; Vector2 first = Vector2.zero;
            ulong used = 0;
            foreach (var (i, j, _, _) in clPairs)
            {
                if (i >= 64 || j >= 64 || (used & (1UL << i)) != 0 || (used & (1UL << j)) != 0) continue;
                // in along the arm whose travel runs into the fan
                var a = clArms[i]; var b = clArms[j];
                if (a.e.oneway && a.e.a == a.node) { var sw = a; a = b; b = sw; }
                var travel = -a.dir;
                if (first != Vector2.zero && Mathf.Abs(Vector2.Dot(travel, first)) < 0.97f) continue;
                clGaps.Clear();
                foreach (var e in clEdges)
                {
                    if (e == a.e || e == b.e) continue;
                    var dir = e.pts[e.pts.Length - 1] - e.pts[0];
                    if (!e.link && dir.sqrMagnitude > 1e-4f && Mathf.Abs(Vector2.Dot(dir.normalized, travel)) > 0.985f) continue;   // its own carriageway, or a parallel one
                    clGaps.Add(e);
                }
                int k2 = ThroughPair(map, trims, a.e, a.node, b.e, b.node, false, false, origin, false, clGaps);
                if (k2 == 0) continue;
                drawn += k2;
                used |= (1UL << i) | (1UL << j);
                if (first == Vector2.zero) first = travel;
            }
            tpNoEdges = false;
            if (drawn > 0) CrossingLinesDrawn++;
            return drawn > 0;
        }
        /// <summary>Fans the tile builds have carried a main road's lines across (leftover item 3).</summary>
        public static int CrossingLinesDrawn;

        /// <summary>For the audit: every lone fan's A13 decision, counted into
        /// <see cref="ThroughStats"/> (inside the box when one is given: x0, z0,
        /// x1, z1), and the per-tier junctions that carry lines.</summary>
        public static void ThroughCensus(CityMap map, Trims trims, Vector4? box, int[] byTier)
        {
            ThroughStats.Reset();
            for (int n = 0; n < map.nodes.Length; n++)
            {
                if (!trims.patch[n]) continue;
                var p = map.nodes[n];
                if (box.HasValue && (p.x < box.Value.x || p.y < box.Value.y || p.x > box.Value.z || p.y > box.Value.w)) continue;
                int before = ThroughStats.junctions;
                ThroughLines(map, trims, n, Vector3.zero, true);
                if (ThroughStats.junctions > before && byTier != null)
                {
                    int best = 3;
                    foreach (int ei in map.nodeEdges[n]) best = Mathf.Min(best, CityTier.Of(map.edges[ei]));
                    byTier[best]++;
                }
            }
            ReleaseStrips();
        }

        // ==================================================================
        //  ROADS PASS L8 (plan A17): CUL-DE-SAC BULBS AND CLEAN DEAD ENDS.
        //
        //  A dead end OSM tags highway=turning_circle (or turning_loop) is a
        //  bulb: the street's last metres are a one-arm fan whose ring runs
        //  from the street's two edge corners round a circle about the node
        //  (OSM's diameter/2, else 12.2 m - AASHTO's 40 ft cul-de-sac), on a
        //  plane that carries the street's end grade on (5 % at most). Being a
        //  fan, it gets everything a fan gets: verges round its rim, the
        //  lattice held under it, the audits' fan tests. Every other dead end
        //  gets a verge across its end, so the ground meets the tarmac there as
        //  it does along the sides.
        // ==================================================================
        public static bool BulbsOn = System.Environment.GetEnvironmentVariable("PSX_CITY_BULBS") != "0";
        /// <summary>Leftover item 4: the bulb's NECK - a curb return (the class
        /// curb radius, <see cref="CurbRadius"/>) where each street edge meets
        /// the circle, tangent to both (a reverse curve), where the edge ran
        /// straight into the circle at a 60-75 degree kink. PSX_CITY_BULBNECK=0
        /// draws the L8 bulb.</summary>
        public static bool BulbNeckOn = System.Environment.GetEnvironmentVariable("PSX_CITY_BULBNECK") != "0";
        public static class BulbStats { public static int tagged, drawn, skipShort, skipStructure, skipLink, neckFull, neckShrunk, neckReduced, neckNone; }

        static void BulbTrims(CityMap map, Trims t)
        {
            int nn = map.nodes.Length;
            t.bulb = new bool[nn]; t.bulbRad = new float[nn]; t.bulbNeckR = new float[nn]; t.bulbC = new Vector2[nn];
            BulbStats.tagged = BulbStats.drawn = BulbStats.skipShort = BulbStats.skipStructure = BulbStats.skipLink = 0;
            BulbStats.neckFull = BulbStats.neckShrunk = BulbStats.neckReduced = BulbStats.neckNone = 0;
            if (!BulbsOn || map.turns == null) return;
            foreach (var tu in map.turns)
            {
                int n = tu.node;
                BulbStats.tagged++;
                if (map.nodeEdges[n].Count != 1) continue;
                var e = map.edges[map.nodeEdges[n][0]];
                if (e.a == e.b) continue;
                if (e.link) { BulbStats.skipLink++; continue; }
                float sEnd = e.a == n ? 0f : e.length;
                if (e.tunnel || e.ElevatedAt(sEnd)) { BulbStats.skipStructure++; continue; }
                float hw = e.HalfMax;
                float R = Mathf.Max(tu.r, hw + 1.5f);
                float trim = Mathf.Sqrt(R * R - hw * hw);
                float other = e.a == n ? t.atB[e.index] : t.atA[e.index];
                if (e.length < trim + other + 5f) { BulbStats.skipShort++; continue; }
                t.patch[n] = true; t.bulb[n] = true; t.bulbRad[n] = R; t.bulbC[n] = map.nodes[n];
                if (e.a == n) t.atA[e.index] = trim; else t.atB[e.index] = trim;
                BulbStats.drawn++;
            }
        }

        /// <summary>
        /// The bulbs' NECKS (leftover item 4), once the line model's eases and
        /// the merge zones are in (ComputeTrims' end), so the street's drawn
        /// extents and normal at the mouth are the ones BulbCorners draws.
        /// The street is trimmed back until a curb return of the class radius
        /// (<see cref="CurbRadius"/>, solved 5 % over), tangent to each edge at
        /// the mouth, meets the circle from outside (straight street:
        /// t^2 = (R + r)^2 - (h + r)^2). The circle stands on the mouth's own
        /// line - the node's foot on it, within 0.6 R of the node - so a street
        /// that bends into its bulb meets it as a straight one would, and the
        /// fan is laid round that centre. A street too short for it keeps 2 m
        /// of ribbon and takes a smaller bulb (0.5 m steps, down to hw + 1.5 m)
        /// at the class radius, else the largest radius it holds.
        /// </summary>
        static void BulbNecks(CityMap map, Trims t)
        {
            if (!BulbsOn || !BulbNeckOn || t.bulb == null) return;
            for (int n = 0; n < map.nodes.Length; n++)
            {
                if (!t.bulb[n]) continue;
                var e = map.edges[map.nodeEdges[n][0]];
                float hw = e.HalfMax;
                float R = t.bulbRad[n];
                float trim = t.TrimAt(e, n);
                float other = e.a == n ? t.atB[e.index] : t.atA[e.index];
                float rc = CurbRadius(e, e);
                float avail = e.length - other - 2f;
                var node = map.nodes[n];
                // the narrower neck at a mouth tt back from the node, and the
                // circle's centre there (-1 where the centre would stray)
                float NeckAt(float tt, float Rr, out Vector2 cc)
                {
                    float at = e.a == n ? tt : e.length - tt;
                    var p = e.PointAt(at);
                    var nr = RightAt(map, t, e, at, out float w);
                    var d = new Vector2(nr.y, -nr.x);
                    if (e.a != n) d = -d;
                    LineModel.Extents(e, at, out float eM, out float eP);
                    eM *= w; eP *= w;
                    cc = p + d * Vector2.Dot(node - p, d);
                    if ((cc - node).magnitude > 0.6f * Rr) return -1f;
                    float best = float.MaxValue;
                    for (int k = 0; k < 2; k++)
                    {
                        var nn = k == 0 ? nr : -nr; float h = k == 0 ? eP : eM;
                        var q = p + nn * h - cc;
                        float den = 2f * (Rr - Vector2.Dot(q, nn));
                        best = Mathf.Min(best, den > 1e-3f ? (q.sqrMagnitude - Rr * Rr) / den : -1f);
                    }
                    return best;
                }
                // the least trim that holds r: a 0.5 m scan out from the circle
                // (a vertex of the street makes the answer jump), then halving
                float TrimFor(float Rr, float r)
                {
                    float lo = Mathf.Sqrt(Mathf.Max(0f, Rr * Rr - hw * hw)), hi = Mathf.Min(avail, Rr + r + 12f);
                    float prev = lo;
                    for (float tt = lo + 0.5f; tt <= hi + 1e-3f; tt += 0.5f)
                    {
                        if (NeckAt(tt, Rr, out _) >= r)
                        {
                            float a = prev, b = tt;
                            for (int it = 0; it < 16; it++) { float m = 0.5f * (a + b); if (NeckAt(m, Rr, out _) >= r) b = m; else a = m; }
                            return b;
                        }
                        prev = tt;
                    }
                    return -1f;
                }
                float rs = rc * 1.05f, neckR = 0f;
                float tN = TrimFor(R, rs);
                if (tN > 0f) { trim = tN; neckR = rc; BulbStats.neckFull++; }
                else
                {
                    float rShrunk = 0f;
                    for (float Rt = R - 0.5f; Rt >= hw + 1.5f; Rt -= 0.5f)
                        if (TrimFor(Rt, rs) > 0f) { rShrunk = Rt; break; }
                    if (rShrunk > 0f) { R = rShrunk; trim = TrimFor(R, rs); neckR = rc; BulbStats.neckShrunk++; }
                    else
                    {
                        float a0 = 0f, a1 = rs;
                        for (int it = 0; it < 16; it++) { float m = 0.5f * (a0 + a1); if (TrimFor(R, m) > 0f) a0 = m; else a1 = m; }
                        if (a0 >= 1f) { trim = TrimFor(R, a0); neckR = a0; BulbStats.neckReduced++; }
                        else BulbStats.neckNone++;
                    }
                }
                var bc = node;
                if (neckR > 0f && NeckAt(trim, R, out var cFinal) > 0f) bc = cFinal;
                t.bulbRad[n] = R; t.bulbNeckR[n] = neckR; t.bulbC[n] = bc;
                if (e.a == n) t.atA[e.index] = trim; else t.atB[e.index] = trim;
            }
        }

        /// <summary>A bulb's ring: the street's mouth (early, late), then the
        /// circle anticlockwise from the late corner round to the early one,
        /// pieces of 6 cm sagitta, on the plane of the street's end grade.</summary>
        static void BulbCorners(CityMap map, Trims trims, int n, Vector3 origin, List<FanCorner> corners)
        {
            int ei = -1;
            foreach (int x in map.nodeEdges[n]) if (map.edges[x].a != map.edges[x].b) { ei = x; break; }
            if (ei < 0) return;
            var e = map.edges[ei];
            float trim = trims.TrimAt(e, n);
            float at = e.a == n ? trim : e.length - trim;
            var p = e.PointAt(at);
            var right = RightAt(map, trims, e, at, out float widen);
            LineModel.Extents(e, at, out float eMinus, out float ePlus);
            eMinus *= widen; ePlus *= widen;
            var tan = e.TangentAt(at);
            var outDir = e.a == n ? tan : -tan;
            int lateSide = Vector2.Dot(right, new Vector2(-outDir.y, outDir.x)) >= 0f ? 1 : -1;
            Vector2 cPlus = p + right * ePlus, cMinus = p - right * eMinus;
            Vector2 early = lateSide > 0 ? cMinus : cPlus, late = lateSide > 0 ? cPlus : cMinus;
            float yArm = e.YAt(at);
            BulbPlane(map, trims, n, out var np, out float yNode, out float g, out _, out float R);
            float Y(Vector2 q) => yNode + g * Vector2.Dot(q - np, outDir);
            void Add(Vector2 c, float y, int side, bool mouthNext, bool extra) =>
                corners.Add(new FanCorner
                {
                    ang = Mathf.Atan2(c.y - np.y, c.x - np.x),
                    pos = new Vector3(c.x - origin.x, y + FanProudM, c.y - origin.z),
                    edge = ei, side = side, yArm = y, mouthNext = mouthNext, extra = extra, node = n, arc = extra,
                });
            Add(early, yArm, -lateSide, true, false);
            Add(late, yArm, lateSide, false, false);
            // the necks (leftover item 4): each corner's curb return, from the
            // street edge (its tangent point) round to the circle
            bool neck = trims.bulbNeckR != null && trims.bulbNeckR[n] > 0f;
            var nLate = (late - p).normalized; var nEarly = (early - p).normalized;
            neckLate.Clear(); neckEarly.Clear();
            Vector2 t2Late = late, t2Early = early;
            if (neck)
            {
                if (NeckArc(np, R, late, nLate, neckLate)) t2Late = neckLate[neckLate.Count - 1];
                if (NeckArc(np, R, early, nEarly, neckEarly)) t2Early = neckEarly[neckEarly.Count - 1];
            }
            foreach (var q in neckLate) Add(q, Y(q), lateSide, false, true);
            float a0 = Mathf.Atan2(t2Late.y - np.y, t2Late.x - np.x), a1 = Mathf.Atan2(t2Early.y - np.y, t2Early.x - np.x);
            if (a1 <= a0) a1 += 2f * Mathf.PI;
            float step = 2f * Mathf.Acos(1f - 0.06f / Mathf.Max(R, 1f));
            int k = Mathf.Max(3, Mathf.CeilToInt((a1 - a0) / step));
            for (int i = 1; i < k; i++)
            {
                float a = a0 + (a1 - a0) * i / k;
                var q = np + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * R;
                Add(q, Y(q), lateSide, false, true);
            }
            for (int i = neckEarly.Count - 1; i >= 0; i--) { var q = neckEarly[i]; Add(q, Y(q), -lateSide, false, true); }
        }
        static readonly List<Vector2> neckLate = new List<Vector2>(32), neckEarly = new List<Vector2>(32);


        /// <summary>A bulb neck's curb return: tangent to the street edge at
        /// <paramref name="t1"/> (its outward normal <paramref name="nOut"/>)
        /// and to the circle (centre <paramref name="c"/>, radius
        /// <paramref name="R"/>) from outside - the radius that does both,
        /// r = (|q|^2 - R^2) / 2(R - q.n), q = t1 - c - into
        /// <paramref name="pts"/> from just past t1 to the circle's tangent
        /// point (6 cm sagitta). False (nothing added) where the corner is not
        /// outside the circle.</summary>
        static bool NeckArc(Vector2 c, float R, Vector2 t1, Vector2 nOut, List<Vector2> pts)
        {
            var q = t1 - c;
            float qn = Vector2.Dot(q, nOut), den = 2f * (R - qn);
            if (den <= 1e-3f) return false;
            float r = (q.sqrMagnitude - R * R) / den;
            if (r < 0.25f) return false;
            var F = t1 + nOut * r;
            var t2 = c + (F - c).normalized * R;
            float b0 = Mathf.Atan2(t1.y - F.y, t1.x - F.x), b1 = Mathf.Atan2(t2.y - F.y, t2.x - F.x);
            float d = Mathf.DeltaAngle(b0 * Mathf.Rad2Deg, b1 * Mathf.Rad2Deg) * Mathf.Deg2Rad;
            float step = 2f * Mathf.Acos(1f - 0.06f / Mathf.Max(r, 0.5f));
            int k = Mathf.Max(2, Mathf.CeilToInt(Mathf.Abs(d) / step));
            for (int i = 1; i <= k; i++)
            {
                float b = b0 + d * i / k;
                pts.Add(i == k ? t2 : F + new Vector2(Mathf.Cos(b), Mathf.Sin(b)) * r);
            }
            return true;
        }

        /// <summary>
        /// THE NECK CENSUS (leftover item 4): every drawn bulb's two necks as
        /// drawn - the street edge (3 m of it, a virtual point) into the mouth
        /// corner, then the ring on to the circle and one point past - and the
        /// tightest turn along each: the radius of the circle through each
        /// three neighbouring points (a kink reads near 0). A neck is SHARP
        /// when that is under its class curb radius (5 cm slack). Rows: the
        /// bulb, both necks' tightest turns, the kink at each mouth corner.
        /// </summary>
        public static void BulbNeckCensus(CityMap map, Trims trims, List<string> rows, out int bulbs, out int sharp, out float minR, out float kinkMax)
        {
            bulbs = sharp = 0; minR = float.MaxValue; kinkMax = 0f;
            if (trims.bulb == null) { minR = 0f; return; }
            var ring = new List<FanCorner>(128);
            var line = new List<Vector2>(32);
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            for (int n = 0; n < map.nodes.Length; n++)
            {
                if (!trims.bulb[n]) continue;
                if (!BulbPlane(map, trims, n, out var c, out _, out _, out var outDir, out float R)) continue;
                FanCorners(map, trims, n, Vector3.zero, ring);
                if (ring.Count < 4) continue;
                var e = map.edges[ring[0].edge];
                float rc = CurbRadius(e, e);
                bulbs++;
                float rr0 = 0f, kk0 = 0f;
                for (int side = 0; side < 2; side++)
                {
                    // late: ring[1], ring[2], ...; early: ring[0], ring[count-1], ...
                    line.Clear();
                    Vector2 corner = side == 0 ? P2(ring[1]) : P2(ring[0]);
                    line.Add(corner + outDir * 3f);
                    line.Add(corner);
                    int idx = side == 0 ? 2 : ring.Count - 1, stepI = side == 0 ? 1 : -1;
                    bool onCircle = false;
                    for (int g = 0; g < ring.Count - 2; g++, idx += stepI)
                    {
                        var q = P2(ring[idx]);
                        line.Add(q);
                        if (onCircle) break;
                        if ((q - c).magnitude <= R + 0.02f) onCircle = true;
                    }
                    float rMin = float.MaxValue;
                    for (int i = 1; i + 1 < line.Count; i++) rMin = Mathf.Min(rMin, Circumradius(line[i - 1], line[i], line[i + 1]));
                    float kink = line.Count >= 3 ? Vector2.Angle(line[1] - line[0], line[2] - line[1]) : 0f;
                    minR = Mathf.Min(minR, rMin); kinkMax = Mathf.Max(kinkMax, kink);
                    if (rMin < rc - 0.05f) sharp++;
                    if (side == 0) { rr0 = rMin; kk0 = kink; }
                    else if (rows != null)
                        rows.Add(string.Format(inv, "n{0} ({1:0.0}, {2:0.0}) e{3} '{4}' R {5:0.0} m, curb radius {6:0.0} m (neck drawn {7:0.0}): tightest turn {8:0.00} / {9:0.00} m, kink at the mouth corners {10:0} / {11:0} deg{12}",
                            n, c.x, c.y, e.index, e.name, R, rc, trims.bulbNeckR != null ? trims.bulbNeckR[n] : 0f, rr0, rMin, kk0, kink,
                            (rr0 < rc - 0.05f || rMin < rc - 0.05f) ? " SHARP" : ""));
                }
            }
            if (bulbs == 0) minR = 0f;
        }
        static Vector2 P2(FanCorner f) => new Vector2(f.pos.x, f.pos.z);
        static float Circumradius(Vector2 a, Vector2 b, Vector2 c)
        {
            float ab = (b - a).magnitude, bc = (c - b).magnitude, ca = (a - c).magnitude;
            float cr = Mathf.Abs((b.x - a.x) * (c.y - a.y) - (b.y - a.y) * (c.x - a.x));
            if (cr < 1e-9f) return float.MaxValue;
            return ab * bc * ca / (2f * cr);
        }

        /// <summary>A bulb's plane: the node, its height, the street's end
        /// grade (5 % at most) along <paramref name="dir"/> (out of the node
        /// along the street), and the radius.</summary>
        static bool BulbPlane(CityMap map, Trims trims, int n, out Vector2 c, out float y0, out float g, out Vector2 dir, out float R)
        {
            c = map.nodes[n]; y0 = map.nodeY[n]; g = 0f; dir = Vector2.right; R = 0f;
            if (trims.bulb == null || !trims.bulb[n]) return false;
            if (trims.bulbC != null) c = trims.bulbC[n];   // leftover item 4: on the mouth's line
            int ei = -1;
            foreach (int x in map.nodeEdges[n]) if (map.edges[x].a != map.edges[x].b) { ei = x; break; }
            if (ei < 0) return false;
            var e = map.edges[ei];
            float trim = trims.TrimAt(e, n);
            float at = e.a == n ? trim : e.length - trim;
            // the ribbon's own normal there (RightAt: a vertex's bisector), as
            // BulbCorners lays the mouth
            var nrm = RightAt(map, trims, e, at, out _);
            var tan = new Vector2(nrm.y, -nrm.x);
            dir = e.a == n ? tan : -tan;
            g = Mathf.Clamp((e.YAt(at) - y0) / Mathf.Max(trim, 0.5f), -0.05f, 0.05f);
            R = trims.bulbRad[n];
            return true;
        }

        /// <summary>A plain dead end's verge across its end (A17): from the
        /// last section's two edge corners outward along the street, laid by
        /// the fan chords' own verge (EmitVergeLine). Not on structure, not
        /// a link's, not where the end lies inside another road's pavement.</summary>
        public static int DeadEndVerges;
        static void EmitDeadEnd(CityMap map, Trims trims, TileMeshes tm, int n)
        {
            if (map.nodeEdges[n].Count != 1 || trims.patch[n]) return;
            var e = map.edges[map.nodeEdges[n][0]];
            if (e.a == e.b || e.link || e.tunnel) return;
            bool atA = e.a == n;
            if (e.ElevatedAt(atA ? 0f : e.length)) return;
            var ol = OutlineOf(map, trims, e.index);
            if (ol.L == null || ol.L.Length < 2) return;
            int i = atA ? 0 : ol.L.Length - 1;
            Vector3 L = ol.L[i], R = ol.R[i];
            var tan = e.TangentAt(atA ? 0f : e.length);
            var outw = atA ? -tan : tan;
            // the perimeter's outward is the right of a -> b: order the two so
            var ab = new Vector2(R.x - L.x, R.z - L.z);
            bool lr = ab.x * outw.y - ab.y * outw.x < 0f;   // outw on ab's right
            Vector3 a = lr ? L : R, b = lr ? R : L;
            var o = tm.origin;
            if (PaveDeadEnd(map, trims, tm, n, a, b, outw)) return;   // (12-25) a lot's asphalt lies before the end: no lawn between them
            EmitVergeLine(map, trims, tm, a - o, b - o, outw, outw, VergeShoulderM);
            DeadEndVerges++;
        }

        // ---- cutting convex polygons (plan view, x and z of Vector3) ---------

        static readonly List<Vector3> cpA = new List<Vector3>(16), cpB = new List<Vector3>(16);
        static readonly List<List<Vector3>> cutPieces = new List<List<Vector3>>(32), cutNext = new List<List<Vector3>>(32);
        static readonly Stack<List<Vector3>> polyPool = new Stack<List<Vector3>>();
        static List<Vector3> NewPoly() => polyPool.Count > 0 ? polyPool.Pop() : new List<Vector3>(12);
        static void FreePoly(List<Vector3> p) { p.Clear(); polyPool.Push(p); }

        /// <summary>The part of convex <paramref name="poly"/> on the LEFT of
        /// the directed line a -> b (keep) into <paramref name="into"/>, or on
        /// its right (keep false). Heights are carried linearly (the pieces of a
        /// triangle stay on its plane).</summary>
        static void ClipHalfPlane(List<Vector3> poly, Vector2 a, Vector2 b, bool keepLeft, List<Vector3> into)
        {
            into.Clear();
            int n = poly.Count;
            if (n == 0) return;
            var d = b - a;
            float Side(Vector3 p) { float s = d.x * (p.z - a.y) - d.y * (p.x - a.x); return keepLeft ? s : -s; }
            for (int i = 0; i < n; i++)
            {
                var p = poly[i]; var q = poly[(i + 1) % n];
                float sp = Side(p), sq = Side(q);
                if (sp >= 0f) into.Add(p);
                if ((sp >= 0f) != (sq >= 0f))
                {
                    float t = sp / (sp - sq);
                    into.Add(Vector3.Lerp(p, q, t));
                }
            }
        }

        static float PolyArea(List<Vector3> p)
        {
            float a = 0f;
            for (int i = 0; i < p.Count; i++) { var u = p[i]; var w = p[(i + 1) % p.Count]; a += u.x * w.z - w.x * u.z; }
            return 0.5f * a;
        }

        /// <summary>
        /// A fan's triangles drawn with the through strips cut out of them:
        /// the rest into <paramref name="fanBk"/> (world-planar UV), each
        /// strip's share into its slot's bucket at the line's texels. Every
        /// piece lies on its triangle's plane. Returns the fan bucket's new
        /// triangle count; the strips' vertex and triangle ranges go to the
        /// tap (owner: the fan).
        /// </summary>
        static void EmitCutFan(TileMeshes tm, int node, Bucket fanBk, List<FanCorner> corners, Vector3 centre,
                               List<Vector3> steiner, List<int> fanTris, out int fanTriStart, out int fanTriCount)
        {
            fanTriStart = fanBk.t.Count; if (TracedOn && PaintPlanOn) OlPlanStrips(node, new Vector2(tm.origin.x, tm.origin.z));   // (GROUND 12-31, CityMeshes.Outline145.cs)
            int stripV0 = -1, stripT0 = -1; Bucket stripBk = null; int stripSlot = -1; if (OneAsphaltOn && !cutWeld) BsStripSlots(fanBk);   // (LANES-144) a line across the junction lies on the junction's asphalt, not on a ribbon of its own road's
            for (int ti = 0; ti + 2 < fanTris.Count; ti += 3)
            {
                Vector3 a = FanVertex(fanTris[ti], centre, corners, steiner);
                Vector3 b = FanVertex(fanTris[ti + 1], centre, corners, steiner);
                Vector3 c = FanVertex(fanTris[ti + 2], centre, corners, steiner);
                foreach (var pp in cutPieces) FreePoly(pp);
                cutPieces.Clear();
                var first = NewPoly(); first.Add(a); first.Add(b); first.Add(c);
                cutPieces.Add(first);
                float tx0 = Mathf.Min(a.x, Mathf.Min(b.x, c.x)), tx1 = Mathf.Max(a.x, Mathf.Max(b.x, c.x));
                float tz0 = Mathf.Min(a.z, Mathf.Min(b.z, c.z)), tz1 = Mathf.Max(a.z, Mathf.Max(b.z, c.z));
                foreach (var st in throughStrips)
                {
                    if (st.x1 < tx0 || st.x0 > tx1 || st.z1 < tz0 || st.z0 > tz1) continue;
                    if (stripBk == null) { stripBk = buckets[st.slot]; stripSlot = st.slot; stripV0 = stripBk.v.Count; stripT0 = stripBk.t.Count; }
                    for (int qi = 0; qi + 1 < st.c.Count; qi++)
                    {
                        if (!st.paint[qi]) continue;
                        Vector2 c0 = st.c[qi], c1 = st.c[qi + 1];
                        Vector2 R0 = c0 - st.n[qi] * st.half, L0 = c0 + st.n[qi] * st.half;
                        Vector2 R1 = c1 - st.n[qi + 1] * st.half, L1 = c1 + st.n[qi + 1] * st.half;
                        float qx0 = Mathf.Min(Mathf.Min(R0.x, L0.x), Mathf.Min(R1.x, L1.x)), qx1 = Mathf.Max(Mathf.Max(R0.x, L0.x), Mathf.Max(R1.x, L1.x));
                        float qz0 = Mathf.Min(Mathf.Min(R0.y, L0.y), Mathf.Min(R1.y, L1.y)), qz1 = Mathf.Max(Mathf.Max(R0.y, L0.y), Mathf.Max(R1.y, L1.y));
                        if (qx1 < tx0 || qx0 > tx1 || qz1 < tz0 || qz0 > tz1) continue;
                        // the quad R0 R1 L1 L0, anticlockwise
                        cutNext.Clear();
                        foreach (var piece in cutPieces)
                        {
                            // inside: clip by the four edges
                            ClipHalfPlane(piece, R0, R1, true, cpA);
                            ClipHalfPlane(cpA, R1, L1, true, cpB);
                            ClipHalfPlane(cpB, L1, L0, true, cpA);
                            ClipHalfPlane(cpA, L0, R0, true, cpB);
                            if (cpB.Count >= 3 && PolyArea(cpB) > 1e-5f)
                            {
                                if (cutWeld) weldPieces.Add(new WeldPiece { p = new List<Vector3>(cpB), bk = buckets[st.slot], st = st, qi = qi, c0 = c0, c1 = c1 });
                                else EmitStripPiece(buckets[OneAsphaltOn && bsCuts.Count > 0 ? BsSlotAt(st.slot, 0.5f * (c0 + c1) + new Vector2(tm.origin.x, tm.origin.z)) : st.slot], cpB, st, qi, c0, c1);   // (road-surface stage 1: each strip in its own slot; a fan's strips share one)
                            }
                            else if (cpB.Count < 3 || PolyArea(cpB) <= 1e-5f)
                            { cutNext.Add(piece); continue; }
                            // outside: what lies beyond each edge in turn
                            var rem = NewPoly(); rem.AddRange(piece);
                            Vector2 e0, e1;
                            for (int k = 0; k < 4 && rem.Count >= 3; k++)
                            {
                                e0 = k == 0 ? R0 : k == 1 ? R1 : k == 2 ? L1 : L0;
                                e1 = k == 0 ? R1 : k == 1 ? L1 : k == 2 ? L0 : R0;
                                var outP = NewPoly();
                                ClipHalfPlane(rem, e0, e1, false, outP);
                                if (outP.Count >= 3 && PolyArea(outP) > 1e-6f) cutNext.Add(outP); else FreePoly(outP);
                                ClipHalfPlane(rem, e0, e1, true, cpA);
                                rem.Clear(); rem.AddRange(cpA);
                            }
                            FreePoly(rem);
                            FreePoly(piece);
                        }
                        cutPieces.Clear();
                        cutPieces.AddRange(cutNext);
                    }
                }
                // what is left of the triangle: the fan's asphalt
                if (cutWeld) { foreach (var piece in cutPieces) weldPieces.Add(new WeldPiece { p = new List<Vector3>(piece), bk = fanBk }); continue; }
                foreach (var piece in cutPieces)
                {
                    int v0 = fanBk.v.Count;
                    foreach (var p in piece)
                    {
                        fanBk.v.Add(p);
                        fanBk.uv.Add(new Vector2((p.x + tm.origin.x) / 12f, (p.z + tm.origin.z) / 12f));
                    }
                    { int pt0_ = fanBk.t.Count; for (int k = 1; k + 1 < piece.Count; k++) { fanBk.t.Add(v0); fanBk.t.Add(v0 + k + 1); fanBk.t.Add(v0 + k); } ProvHook?.Invoke(fanBk, fanBk.t, pt0_); }
                }
            }
            if (cutWeld) { if (SpWeldOn && spWeldJs != null) SpWeldEmit(tm); else WeldEmit(tm); }   // (PATCH-7: one sheet, on the road ends' own points: JunctionOutline.SurveyWeld.cs)
            fanTriCount = (fanBk.t.Count - fanTriStart) / 3;
            if (stripBk != null && tm.tap != null && stripBk.v.Count > stripV0)
                tm.tap.fans.Add(new RoadTap.Fan { slot = stripSlot, bucketV = stripV0, count = stripBk.v.Count - stripV0, node = node, mouths = 0,
                                                  triStart = stripT0, triCount = (stripBk.t.Count - stripT0) / 3 });
        }

        /// <summary>(PATCH-2) WELDED CUT: a survey patch's sheet is cut at many paint strips; the pieces are gathered and every
        /// piece takes, on each of its edges, the vertices of the pieces beside it that lie on that edge (no T-junction: no
        /// hairline crack and no census seam), then is drawn as a fan from its centre. Off (the old fans): as before.</summary>
        internal static bool cutWeld;
        sealed class WeldPiece { public List<Vector3> p; public Bucket bk; public ThroughStrip st; public int qi; public Vector2 c0, c1; }
        static readonly List<WeldPiece> weldPieces = new List<WeldPiece>(256);
        public static int WeldInserted;
        static void WeldEmit(TileMeshes tm)
        {
            const float Cell = 1f, Eps = 0.001f;
            var grid = new Dictionary<long, List<Vector3>>();
            long Key(int i, int j) => ((long)i << 32) ^ (uint)j;
            var seen = new HashSet<long>();
            foreach (var wp in weldPieces)
                foreach (var v in wp.p)
                {
                    long vk = ((long)Mathf.RoundToInt(v.x * 1000f) << 32) ^ (uint)Mathf.RoundToInt(v.z * 1000f);
                    if (!seen.Add(vk)) continue;
                    long k = Key(Mathf.FloorToInt(v.x / Cell), Mathf.FloorToInt(v.z / Cell));
                    if (!grid.TryGetValue(k, out var l)) grid[k] = l = new List<Vector3>(4);
                    l.Add(v);
                }
            var onEdge = new List<(float t, Vector3 v)>(8);
            foreach (var wp in weldPieces)
            {
                var src = wp.p; var o = new List<Vector3>(src.Count + 4);
                for (int i = 0; i < src.Count; i++)
                {
                    var a = src[i]; var b = src[(i + 1) % src.Count]; o.Add(a);
                    var ab = new Vector2(b.x - a.x, b.z - a.z); float l2 = ab.sqrMagnitude; if (l2 < 1e-8f) continue;
                    onEdge.Clear();
                    int i0 = Mathf.FloorToInt((Mathf.Min(a.x, b.x) - Eps) / Cell), i1 = Mathf.FloorToInt((Mathf.Max(a.x, b.x) + Eps) / Cell);
                    int j0 = Mathf.FloorToInt((Mathf.Min(a.z, b.z) - Eps) / Cell), j1 = Mathf.FloorToInt((Mathf.Max(a.z, b.z) + Eps) / Cell);
                    for (int gi = i0; gi <= i1; gi++)
                        for (int gj = j0; gj <= j1; gj++)
                        {
                            if (!grid.TryGetValue(Key(gi, gj), out var l)) continue;
                            foreach (var v in l)
                            {
                                var av = new Vector2(v.x - a.x, v.z - a.z); float t = Vector2.Dot(av, ab) / l2;
                                if (t <= 1e-4f || t >= 1f - 1e-4f) continue;
                                if ((av - ab * t).sqrMagnitude > Eps * Eps) continue;
                                onEdge.Add((t, new Vector3(v.x, Mathf.Lerp(a.y, b.y, t), v.z)));
                            }
                        }
                    if (onEdge.Count == 0) continue;
                    onEdge.Sort((p, q) => p.t.CompareTo(q.t));
                    foreach (var e in onEdge) o.Add(e.v);
                    WeldInserted += onEdge.Count;
                }
                var bk = wp.bk; int v0 = bk.v.Count; int t0 = bk.t.Count;
                if (o.Count == src.Count)
                {
                    foreach (var p in o) { bk.v.Add(p); bk.uv.Add(WeldUV(tm, wp, p)); }
                    for (int k = 1; k + 1 < o.Count; k++) { bk.t.Add(v0); bk.t.Add(v0 + k + 1); bk.t.Add(v0 + k); }
                }
                else if (wp.st != null)
                {
                    // (a paint strip: no centre vertex - a triangle across a dash end smears the dash; a fan from a corner whose
                    // two edges took no inserted point, degenerate triangles left out)
                    int m = o.Count, start = 0;
                    for (int k = 0; k < m; k++) { bool orig(int q) => src.Contains(o[(q + m) % m]); if (orig(k) && orig(k - 1) && orig(k + 1)) { start = k; break; } }
                    foreach (var p in o) { bk.v.Add(p); bk.uv.Add(WeldUV(tm, wp, p)); }
                    for (int k = 1; k + 1 < m; k++)
                    {
                        int a = (start + k) % m, b2 = (start + k + 1) % m;
                        var pa = o[start]; var pb = o[a]; var pc = o[b2];
                        if (Mathf.Abs((pb.x - pa.x) * (pc.z - pa.z) - (pb.z - pa.z) * (pc.x - pa.x)) < 1e-7f) continue;
                        bk.t.Add(v0 + start); bk.t.Add(v0 + b2); bk.t.Add(v0 + a);
                    }
                }
                else
                {
                    var cen = Vector3.zero; foreach (var p in src) cen += p; cen /= src.Count;
                    bk.v.Add(cen); bk.uv.Add(WeldUV(tm, wp, cen));
                    foreach (var p in o) { bk.v.Add(p); bk.uv.Add(WeldUV(tm, wp, p)); }
                    int m = o.Count;
                    for (int k = 0; k < m; k++) { bk.t.Add(v0); bk.t.Add(v0 + 1 + (k + 1) % m); bk.t.Add(v0 + 1 + k); }
                }
                ProvHook?.Invoke(bk, bk.t, t0);
            }
            weldPieces.Clear();
        }
        static Vector2 WeldUV(TileMeshes tm, WeldPiece wp, Vector3 p)
        {
            if (wp.st == null) return new Vector2((p.x + tm.origin.x) / 12f, (p.z + tm.origin.z) / 12f);
            var st = wp.st; var q = new Vector2(p.x, p.z); var seg = wp.c1 - wp.c0; float L2 = Mathf.Max(seg.sqrMagnitude, 1e-8f);
            float t = Mathf.Clamp01(Vector2.Dot(q - wp.c0, seg) / L2); var cq = Vector2.Lerp(wp.c0, wp.c1, t);
            var nn = Vector2.Lerp(st.n[wp.qi], st.n[wp.qi + 1], t); nn = nn.sqrMagnitude > 1e-8f ? nn.normalized : st.n[wp.qi];
            float lat = Vector2.Dot(q - cq, nn); float f = Mathf.Clamp01((lat + st.half) / (2f * st.half));
            return new Vector2(Mathf.Lerp(st.uR, st.uL, f), Mathf.Lerp(st.v[wp.qi], st.v[wp.qi + 1], t));
        }
        /// <summary>One cut piece of a strip quad: U across the line's own
        /// texels by the lateral, V along it.</summary>
        static void EmitStripPiece(Bucket bk, List<Vector3> piece, ThroughStrip st, int qi, Vector2 c0, Vector2 c1)
        {
            int v0 = bk.v.Count;
            var seg = c1 - c0;
            float L2 = Mathf.Max(seg.sqrMagnitude, 1e-8f);
            foreach (var p in piece)
            {
                var q = new Vector2(p.x, p.z);
                float t = Mathf.Clamp01(Vector2.Dot(q - c0, seg) / L2);
                var cq = Vector2.Lerp(c0, c1, t);
                var nn = Vector2.Lerp(st.n[qi], st.n[qi + 1], t);
                nn = nn.sqrMagnitude > 1e-8f ? nn.normalized : st.n[qi];
                float lat = Vector2.Dot(q - cq, nn);
                float f = Mathf.Clamp01((lat + st.half) / (2f * st.half));
                bk.v.Add(p);
                bk.uv.Add(new Vector2(Mathf.Lerp(st.uR, st.uL, f), Mathf.Lerp(st.v[qi], st.v[qi + 1], t)));
            }
            { int pt0_ = bk.t.Count; for (int k = 1; k + 1 < piece.Count; k++) { bk.t.Add(v0); bk.t.Add(v0 + k + 1); bk.t.Add(v0 + k); } ProvHook?.Invoke(bk, bk.t, pt0_); }
        }
    }
}
