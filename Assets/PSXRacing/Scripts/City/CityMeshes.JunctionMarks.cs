using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.City
{
    /// <summary>
    /// DOT-1 (2026-12-21, the owner on the signalised crossing n7842: "would never pass DOT and no driver would know
    /// how to navigate this"). Junction markings by rule on the junction builder the city uses, behind ONE baked switch
    /// PSX_CITY_DOTMARKS (default on; 0 = today's paint):
    ///   1 STOP LINES   a STOP approach's bar only where the game stands its STOP sign (a bar with neither a sign nor a
    ///                  signal is a phantom); 0.6 m wide on class 3 and up, 0.45 m on class 2, 0.3 m below (MUTCD 3B.16),
    ///                  its near edge where today's is.
    ///   4 CROSSWALKS   at every junction the game signalises (OSM's and the warrants'), on every arm with a walk on at
    ///                  least one side that has room for it (no ramp, no freeway): ladder on class 2 and up, two
    ///                  transverse lines below (3B.18). The stop bar stands 1.2 m before it (CitySignals.CrossStopBackM).
    ///   5 EXTENSIONS   through a wide junction (mouth to mouth over 25 m, a skew over 20 degrees, or arms offset over
    ///                  1.5 m), dotted white lines (0.6 m dashes, 1.2 m gaps, 0.15 m wide: 3B.08) for the through lanes'
    ///                  lane lines and right edge, from the approach's mouth to the receiving arm's, on pavement only
    ///                  (an approach whose line would leave the pavement keeps today's paint: counted).
    /// Everything is paint: the stop line's place (Approach.sStop, which traffic, the signal plan and FirstDrive read)
    /// moves only where a crosswalk is new on the arm.
    /// </summary>
    public static partial class CityMeshes
    {
        /// <summary>Default ON since the round's proof (12-21); PSX_CITY_DOTMARKS=0 is today's paint. Baked: a city re-bake carries it.</summary>
        public static bool DotMarksOn = System.Environment.GetEnvironmentVariable("PSX_CITY_DOTMARKS") != "0";
    }

    public static partial class CitySignals
    {
        /// <summary>DOT-1 tallies (the junction furniture of the tiles built since the last reset).</summary>
        public struct DotTally
        {
            public int bars, barsNoSign, extJunctions, extLines, extDashes, extNoArm, extOffPave, extSkippedNarrow, extNotMain, cwFurniture, narrowCrosswalks, ladders, twoLines;
            public float extM;
        }
        public static DotTally Dot;
        public static readonly List<string> DotLog = new List<string>();
        /// <summary>The tools: log only these junctions (null: the first 400 lines).</summary>
        public static HashSet<int> DotWatch;
        /// <summary>The tools: signalised junctions that took extension lines (id, centre), in build order.</summary>
        public static readonly List<(int id, Vector2 c)> DotExtSeen = new List<(int, Vector2)>();
        static readonly List<(Vector2[] p, bool[] kerb)> dotFans = new List<(Vector2[] p, bool[] kerb)>(4);

        /// <summary>The tools: why arm e takes no crosswalk at node n ("" = it fits).</summary>
        public static string DotCrosswalkWhy(CityMap map, CityMeshes.Trims trims, CityMap.Edge e, int n)
        {
            if (e.a == e.b || e.tunnel || e.link || e.cls >= 5 || e.length < 6f) return "a ramp, freeway, tunnel or stub";
            if (trims.Internal(e.index)) return "inside a junction cluster";
            if (trims.BranchAt(e, n) >= 0) return "clipped onto a host (branch)";
            if (!trims.patch[n] || trims.TrimAt(e, n) < 0.5f) return "no patch / mouth at the node (trim " + trims.TrimAt(e, n).ToString("0.0") + ")";
            float rib = e.length - trims.atA[e.index] - trims.atB[e.index];
            if (rib < CrossStopBackM + 2f) return "ribbon " + rib.ToString("0.0") + " m, under " + (CrossStopBackM + 2f).ToString("0.0");
            if (!ArmWalksNow(map, e, n)) return "no walk on either side at the mouth (the walk plan)";
            return "";
        }

        /// <summary>The tools' reset: the junctions, approaches and crosswalks are decided again on the next ask.</summary>
        public static void DotReset() { mapFor = null; trimsFor = null; junctions = null; nodeJunction = null; Dot = default; DotLog.Clear(); DotExtSeen.Clear(); }

        /// <summary>Does this signalised junction take crosswalks (the walks decision of BuildCluster)?</summary>
        static bool DotWalks(bool warrant, int tier) =>
            CrosswalksOn && (CityMeshes.DotMarksOn || (!warrant && tier == CityTier.T1));

        /// <summary>DOT-1: an arm takes a crosswalk only where it has a walk on a side.</summary>
        static bool DotArmWalks(CityMap map, CityMap.Edge e, int n, float sNear = -1f, float sFar = -1f) => !CityMeshes.DotMarksOn || ArmWalksNow(map, e, n, sNear, sFar);

        /// <summary>(INTEG-2) With the walk plan on and DOTMARKS on: does a side of arm e that has a walk today have none
        /// at the crosswalk's near or far edge (arc sNear / sFar)? Then a crosswalk there would end on grass where today
        /// it ends on a walk - it is not laid, by the tier-1 rule either (census: 76 such ends, 74 on country sections).</summary>
        static bool DotArmLostWalk(CityMap map, CityMap.Edge e, float sNear, float sFar)
        {
            if (sNear >= 0f && CityMeshes.SurveyCountryAt(map, e, sNear)) return true;   // (ROADSALL) no surveyed walk within 60 m along the street: the photographed ones have no crosswalk either (n2717)
            if (!CityMeshes.DotMarksOn || !CityMeshes.SurveyWalksOn || !CityMeshes.WalkEdge(map, e) || sNear < 0f) return false;
            for (int side = -1; side <= 1; side += 2)
                if (CityMeshes.TodayWalkW(map, e, side) >= 1f &&
                    (CityMeshes.PlannedWalkW(map, e, side, sNear) < 1f || CityMeshes.PlannedWalkW(map, e, side, sFar) < 1f)) return true;
            return false;
        }

        /// <summary>(INTEG-1221) Does arm e have a walk on a side where it meets node n NOW: the walk builder's own answer
        /// (CityMeshes.PlannedWalkW, 1 m or more, 5 m out from the node), which follows the walk plan when
        /// PSX_CITY_SURVEYWALKS is on - at the bake and at run time alike (the plan is in Resources).</summary>
        public static bool ArmWalksNow(CityMap map, CityMap.Edge e, int n, float sNear = -1f, float sFar = -1f)
        {
            if (!CityMeshes.WalkEdge(map, e)) return false;
            if (!CityMeshes.SurveyWalksOn) return true;   // the switch off: DOT-2's own rule (a walk street)
            float s = n == e.a ? Mathf.Min(5f, e.length * 0.5f) : Mathf.Max(e.length - 5f, e.length * 0.5f);
            // a walk now on a side, and no walk today's rule lays at the mouth taken away by the walk plan (else that end
            // of the crosswalk would land on grass: the crosswalks stay a subset of today's, ends on no walk at most today's)
            bool any = false, lost = false;
            for (int side = -1; side <= 1; side += 2)
            {
                bool now = CityMeshes.PlannedWalkW(map, e, side, s) >= 1f, today = CityMeshes.TodayWalkW(map, e, side) >= 1f;
                any |= now; lost |= today && !now;
            }
            // (INTEG-2) and none lost at the crosswalk itself (its mouth can stand past the walk kept near the junction)
            return any && !lost && !DotArmLostWalk(map, e, sNear, sFar);
        }

        /// <summary>DOT-2: the 6 ft crosswalk (MUTCD 3B.18's least) for an arm whose ribbon is too short for the 10 ft one
        /// and its bar: the same tests as CrosswalkFits, the ribbon only long enough for the crosswalk and the bar.</summary>
        public const float DotNarrowWideM = 1.8f;
        static bool DotNarrowFits(CityMap map, CityMeshes.Trims trims, CityMap.Edge e, int n)
        {
            if (!CityMeshes.DotMarksOn) return false;
            if (e.a == e.b || e.tunnel || e.link || e.cls >= 5 || e.length < 6f) return false;
            if (trims.Internal(e.index) || trims.BranchAt(e, n) >= 0) return false;
            if (!trims.patch[n] || trims.TrimAt(e, n) < 0.5f) return false;
            float rib = e.length - trims.atA[e.index] - trims.atB[e.index];
            return rib >= CrossInsetM + DotNarrowWideM + StopBackM + BarM + 0.2f;
        }

        /// <summary>The bar's width by the approach's class (MUTCD 3B.16: 12 to 24 in).</summary>
        static float DotBarW(Approach a)
        {
            if (!CityMeshes.DotMarksOn || mapNow == null) return BarM;
            int cls = mapNow.edges[a.edge].cls;
            return cls >= 3 ? 0.6f : 0.45f;   // DOT-2: 0.3 m read thinner than the real local bars (n18230): 18 in below class 3
        }

        // ---- 5: dotted extension lines through a wide junction -------------------------

        public const float ExtWideM = 25f, ExtSkewDeg = 20f, ExtOffsetM = 1.8f;
        const float ExtDash = 0.6f, ExtGap = 1.2f, ExtHalfW = 0.075f;
        static readonly HashSet<int> dotNear = new HashSet<int>();

        struct Arm { public int edge, node; public float sM, outR, outW, y; public Vector2 P, d; }
        static readonly List<Arm> dotArms = new List<Arm>(8);

        /// <summary>Is q on a usable road's pavement at height y, 0.2 m in from its edge?</summary>
        static bool DotOnPave(CityMap map, Vector2 q, float y)
        {
            const float r = 14f;
            dotNear.Clear();
            map.EdgeSegsInRect(q - new Vector2(r, r), q + new Vector2(r, r), dotNear);
            foreach (int pk in dotNear)
            {
                int hi = pk >> 12, seg = pk & 0xFFF;
                var h = map.edges[hi];
                if (h.a == h.b || !Usable(h) || seg + 1 >= h.pts.Length) continue;
                Vector2 a = h.pts[seg], b = h.pts[seg + 1], ab = b - a;
                float L2 = ab.sqrMagnitude;
                float t = L2 > 1e-6f ? Mathf.Clamp01(Vector2.Dot(q - a, ab) / L2) : 0f;
                float dist = Vector2.Distance(a + ab * t, q);
                if (dist > 12f) continue;
                float sh = h.s[seg] + t * Mathf.Sqrt(L2);
                if (Mathf.Abs(h.YAt(sh) - y) > 2.5f) continue;
                if (dist < h.PaveEdgeM(sh, h.SideOf(seg, q)) - 0.2f) return true;
            }
            return false;
        }

        /// <summary>The highest road centre-line height near q within a level of y (the dash sits 3.5 cm over it, plus the
        /// crown's rise toward the centre).</summary>
        static float DotPaveY(CityMap map, Vector2 q, float y)
        {
            float best = y;
            dotNear.Clear();
            map.EdgeSegsInRect(q - new Vector2(12f, 12f), q + new Vector2(12f, 12f), dotNear);
            foreach (int pk in dotNear)
            {
                int hi = pk >> 12, seg = pk & 0xFFF;
                var h = map.edges[hi];
                if (h.a == h.b || seg + 1 >= h.pts.Length) continue;
                Vector2 a = h.pts[seg], b = h.pts[seg + 1], ab = b - a;
                float L2 = ab.sqrMagnitude;
                float t = L2 > 1e-6f ? Mathf.Clamp01(Vector2.Dot(q - a, ab) / L2) : 0f;
                if (Vector2.Distance(a + ab * t, q) > h.PaveEdgeM(h.s[seg] + t * Mathf.Sqrt(L2), h.SideOf(seg, q))) continue;
                float sq = h.s[seg] + t * Mathf.Sqrt(L2), yy = h.YAt(sq); if (CityMeshes.MouthSeatOn && L2 > 1e-6f) yy += CityMeshes.MtDyAt(map, trimsNow, h, sq, (ab.x * (q.y - a.y) - ab.y * (q.x - a.x)) / Mathf.Sqrt(L2));   // (GROUND 145)
                if (Mathf.Abs(yy - y) < 1.0f) best = Mathf.Max(best, yy);
            }
            return best + 0.02f;
        }

        /// <summary>The arms traffic can leave junction j by: mouth point, outbound direction, right pavement edge and
        /// the outbound lanes' width (travel-right metres).</summary>
        static void DotArmsOut(CityMap map, CityMeshes.Trims trims, Junction j)
        {
            dotArms.Clear();
            foreach (int n in j.nodes)
                foreach (int ei in map.nodeEdges[n])
                {
                    var e = map.edges[ei];
                    if (e.a == e.b || e.tunnel || trims.Internal(ei)) continue;
                    int o = e.a == n ? e.b : e.a;
                    if (System.Array.IndexOf(j.nodes, o) >= 0) continue;
                    if (e.cls >= 5 && !e.link) continue;
                    if (e.oneway && e.b == n) continue;                  // it arrives only
                    bool atA = e.a == n;
                    float sM = atA ? trims.atA[ei] : e.length - trims.atB[ei];
                    if (sM < 0f || sM > e.length) continue;
                    var tan = e.TangentAt(sM);
                    var d = atA ? tan : -tan;
                    int sideOut = atA ? 1 : -1;
                    // (ROADSALL) the receiving lanes, not the parking lane beside them, on the plan's lane shift (0 with the plan off)
                    float outR = e.PaveEdgeM(sM, sideOut) - LineModel.PlanExtra(e, sM, sideOut) - 0.3f;
                    float outL = e.oneway ? -e.PaveEdgeM(sM, -sideOut) + LineModel.PlanExtra(e, sM, -sideOut) + 0.3f : (atA ? -LineModel.DividerLat(e) - LineModel.PlanShift(e, sM) : LineModel.DividerLat(e) + LineModel.PlanShift(e, sM)) + 0.15f;
                    dotArms.Add(new Arm { edge = ei, node = n, sM = sM, outR = outR, outW = Mathf.Max(0f, outR - outL), y = e.YAt(sM), P = e.PointAt(sM), d = d });
                }
        }

        static readonly List<Vector2> extPts = new List<Vector2>(64);
        static readonly HashSet<int> extSeenNone = new HashSet<int> { 10924 };

        /// <summary>DOT-1 item 5 for one junction: emits (emit) or only counts its dotted extension lines.</summary>
        static void DotExtensions(CityMap map, CityMeshes.Trims trims, Junction j, bool emit)
        {
            if (!CityMeshes.DotMarksOn || j.approaches.Count < 2) return;
            // (LANES 12-24) seen on the overhead photo: no dotted line for the traffic going straight on in the box (North Tryon at Sugar Creek)
            if (LineModel.NoDotsSeenOn) foreach (int n0 in j.nodes) if (extSeenNone.Contains(n0) && map.listHash == 0xb2aa3453u) { Dot.extSkippedNarrow++; return; }
            foreach (var a in j.approaches) if (CityMeshes.PwStreet(a.edge)) { Dot.extSkippedNarrow++; return; }   // (LANES 12-30) a street with a profile: the photo has dots for its left turns only (University City Boulevard at North Tryon had three lines straight through)
            DotArmsOut(map, trims, j);
            CityMeshes.DotFans(map, trims, j.nodes, dotFans);
            bool OnPave(Vector2 q, float yy) => DotOnPave(map, q, yy) || CityMeshes.DotInFans(dotFans, q);
            bool log = DotWatch != null ? DotWatch.Contains(j.id) : DotLog.Count < 400;
            float cosMin = Mathf.Cos(40f * Mathf.Deg2Rad);
            bool any = false;
            // the through movement of the junction's main street only (its best class, then lanes): two streets' lines
            // crossing in the box read as a grid, not as lanes
            string main = null; int mainCls = -1, mainLanes = -1;
            foreach (var a in j.approaches)
            {
                var e = map.edges[a.edge];
                if (string.IsNullOrEmpty(e.name)) continue;
                if (e.cls > mainCls || (e.cls == mainCls && a.lanesIn > mainLanes)) { main = e.name; mainCls = e.cls; mainLanes = a.lanesIn; }
            }
            foreach (var a in j.approaches)
            {
                if (!j.signal && a.ctl != 2) continue;
                var e = map.edges[a.edge];
                if (!j.signal && e.cls < 2) continue;                       // a local STOP junction: no guide lines
                if (main == null || e.name != main) { Dot.extNotMain++; continue; }
                bool atB = e.b == a.node;
                float sMouth = atB ? e.length - trims.TrimAt(e, a.node) : trims.TrimAt(e, a.node);
                var MA = e.PointAt(sMouth); var rA = a.Right;
                // the receiving arm: the one straight ahead
                int best = -1; float bestCos = cosMin;
                for (int i = 0; i < dotArms.Count; i++)
                {
                    if (dotArms[i].edge == a.edge) continue;
                    float c = Vector2.Dot(dotArms[i].d, a.u);
                    if (c > bestCos) { bestCos = c; best = i; }
                }
                if (best < 0) { Dot.extNoArm++; if (log) DotLog.Add($"ext no arm ahead: j{j.id} e{a.edge}"); continue; }
                var R = dotArms[best];
                if (map.edges[R.edge].name != main) { Dot.extNotMain++; if (log) DotLog.Add($"ext not the main street ahead: j{j.id} e{a.edge} -> e{R.edge}"); continue; }
                var rR = new Vector2(R.d.y, -R.d.x);
                float L = Vector2.Dot(R.P - MA, a.u);
                float skew = Mathf.Acos(Mathf.Clamp(bestCos, -1f, 1f)) * Mathf.Rad2Deg;
                // the approach's right edge line carried straight on, against the receiving arm's right edge
                var rightA = MA + rA * a.inR; var rightR = R.P + rR * R.outR;
                float offset = Mathf.Abs(Vector2.Dot(rightR - rightA, rA));
                // DOT-2: the far side's lanes, carried back into this approach's frame: where one lane band holds the other
                // (lanes added or dropped, turn lanes on either side) the lanes line up - no offset; else the smaller of the
                // two edges' misalignments
                var leftR = R.P + rR * (R.outR - R.outW);
                float xR = Vector2.Dot(rightR - MA, rA), xL = Vector2.Dot(leftR - MA, rA);
                if (xL > xR) { float tq = xL; xL = xR; xR = tq; }
                bool holds = (xL >= a.inL - 0.3f && xR <= a.inR + 0.3f) || (a.inL >= xL - 0.3f && a.inR <= xR + 0.3f);
                offset = holds ? 0f : Mathf.Min(Mathf.Abs(xL - a.inL), Mathf.Abs(xR - a.inR));
                if (L < 2f) continue;
                if (skew <= ExtSkewDeg && offset <= ExtOffsetM) { Dot.extSkippedNarrow++; if (log) DotLog.Add($"ext narrow: j{j.id} e{a.edge} -> e{R.edge} L {L:0} skew {skew:0} off {offset:0.0}"); continue; }
                // the lines: each lane line between the approach's lanes and its right edge (its left edge too on a one-way)
                int nl = Mathf.Max(1, a.lanesIn);
                float w = a.inR - a.inL;
                var lines = new List<(Vector2 s, Vector2 t)>(nl + 1);
                for (int k = e.oneway ? 0 : 1; k <= nl; k++)
                {
                    float o = a.inL + w * k / nl;
                    float dR = a.inR - o;                           // metres in from the right edge
                    if (dR > R.outW + 0.2f) continue;               // no receiving lane there
                    lines.Add((MA + rA * o, R.P + rR * (R.outR - dR)));
                }
                if (lines.Count == 0) { Dot.extNoArm++; continue; }
                // the path: straight, or a quadratic through the two directions' meeting point on a skew
                bool ok = true; float metres = 0f; int dashes = 0;
                var segs = new List<(Vector2 p, Vector2 q, float y)>(64);
                foreach (var ln in lines)
                {
                    extPts.Clear();
                    Vector2 ctrl = 0.5f * (ln.s + ln.t);
                    if (skew > 5f)
                    {
                        // where s + u x meets t - d y
                        var d1 = a.u; var d2 = -R.d; float den = d1.x * d2.y - d1.y * d2.x;
                        if (Mathf.Abs(den) > 1e-3f)
                        {
                            var dp = ln.t - ln.s; float x = (dp.x * d2.y - dp.y * d2.x) / den;
                            if (x > 0f && x < 1.5f * Vector2.Distance(ln.s, ln.t)) ctrl = ln.s + d1 * x;
                        }
                    }
                    float len = 0f; var prev = ln.s;
                    for (int i = 1; i <= 64; i++) { float t = i / 64f; var p = Bez(ln.s, ctrl, ln.t, t); len += Vector2.Distance(prev, p); prev = p; }
                    // dashes from the approach's side: the first dash starts one gap in (the crosswalk or stop bar side)
                    float pos = ExtGap * 0.5f;
                    while (pos + ExtDash <= len - ExtGap * 0.5f)
                    {
                        var p0 = AtLen(ln.s, ctrl, ln.t, len, pos); var p1 = AtLen(ln.s, ctrl, ln.t, len, pos + ExtDash);
                        var pm = 0.5f * (p0 + p1);
                        float y = Mathf.Lerp(a.roadY, R.y, Mathf.Clamp01((pos + 0.5f * ExtDash) / len));
                        // DOT-2: on the pavement as drawn there (the box is not a plane between the two mouths: dashes sank
                        // under a crowned fan at j222): the highest road surface under the dash
                        y = DotPaveY(map, pm, y);
                        if (!OnPave(pm, y) || !OnPave(p0, y) || !OnPave(p1, y)) { ok = false; break; }
                        segs.Add((p0, p1, y)); dashes++; metres += ExtDash;
                        pos += ExtDash + ExtGap;
                    }
                    if (!ok) break;
                }
                if (!ok) { Dot.extOffPave++; if (log) DotLog.Add($"ext off-pave: j{j.id} e{a.edge} '{e.name}' L {L:0} m skew {skew:0} off {offset:0.0}"); continue; }
                any = true; Dot.extLines += lines.Count; Dot.extDashes += dashes; Dot.extM += metres;
                if (log) DotLog.Add($"ext: j{j.id} e{a.edge} '{e.name}' -> e{R.edge}: L {L:0} m skew {skew:0} off {offset:0.0}, {lines.Count} lines, {dashes} dashes");
                if (emit) foreach (var sg in segs) DotDash(sg.p, sg.q, sg.y + 0.035f);
            }
            if (any) { Dot.extJunctions++; if (j.signal && DotExtSeen.Count < 4000) DotExtSeen.Add((j.id, j.centre)); }
        }

        static Vector2 Bez(Vector2 a, Vector2 c, Vector2 b, float t) => (1 - t) * (1 - t) * a + 2 * (1 - t) * t * c + t * t * b;

        static Vector2 AtLen(Vector2 a, Vector2 c, Vector2 b, float total, float want)
        {
            // even enough for a gentle quadratic: arc by 64 steps
            float acc = 0f; var prev = a;
            for (int i = 1; i <= 64; i++)
            {
                float t = i / 64f; var p = Bez(a, c, b, t); float sl = Vector2.Distance(prev, p);
                if (acc + sl >= want && sl > 1e-5f) return Vector2.Lerp(prev, p, (want - acc) / sl);
                acc += sl; prev = p;
            }
            return b;
        }

        /// <summary>One dash of white paint (the stop bar's cell) from p to q at height y.</summary>
        static void DotDash(Vector2 p, Vector2 q, float y)
        {
            var d = q - p; float len = d.magnitude; if (len < 1e-3f) return;
            d /= len; var r = new Vector2(d.y, -d.x) * ExtHalfW;
            int i0 = vs.Count;
            Vector2[] c = { p - r, p + r, q + r, q - r };
            for (int k = 0; k < 4; k++)
            {
                vs.Add(new Vector3(c[k].x, y, c[k].y)); ns.Add(Vector3.up); cols.Add(CellPaint); wire.Add(Vector2.zero);
                uvs.Add(new Vector2(k == 1 || k == 2 ? 0.15f : 0f, k >= 2 ? len : 0f));
            }
            if (Vector3.Dot(Vector3.Cross(vs[i0 + 1] - vs[i0], vs[i0 + 2] - vs[i0]), Vector3.up) > 0f)
            { tris.Add(i0); tris.Add(i0 + 1); tris.Add(i0 + 2); tris.Add(i0); tris.Add(i0 + 2); tris.Add(i0 + 3); }
            else
            { tris.Add(i0); tris.Add(i0 + 2); tris.Add(i0 + 1); tris.Add(i0); tris.Add(i0 + 3); tris.Add(i0 + 2); }
        }

        /// <summary>DOT-1: a crosswalk on an arm the ribbon draws with no line columns (an unmarked street: its ribbon
        /// takes no paint marks, CityMeshes.cs "bool marks = lay.m.Length &gt; 0 ...") is laid here as paint quads, the
        /// ladder the marks would draw (0.6 m bars 0.6 m apart, 0.3 m in from the pavement edges).</summary>
        static void DotCrosswalkPaint(CityMap map, Junction j)
        {
            if (crosswalks == null) return;
            foreach (var cw in crosswalks)
            {
                if (cw.junction != j.id) continue;
                var e = map.edges[cw.edge];
                var lay = LineModel.LayoutOf(e);
                var tex = lay != null ? (lay.tex ?? lay) : null;
                if (lay != null && lay.m.Length > 0 && tex.m.Length > 0) continue;     // the ribbon draws it
                if (CityMeshes.CrossPlanOn && CityMeshes.MouthPlanOn && !CityMeshes.CpPatched(map, cw.node)) continue;   // (MEDIANS-1222) CpFanPaint lays these bars on the drawn pavement (flat ones went under it at one end)
                float sLo = Mathf.Min(cw.sNear, cw.sFar), sHi = Mathf.Max(cw.sNear, cw.sFar), sm = 0.5f * (sLo + sHi);
                float edgeR = e.PaveEdgeM(sm, 1), edgeL = e.PaveEdgeM(sm, -1);
                float lo = -edgeL + 0.3f, hi = edgeR - 0.3f;
                const float bar = 0.6f, gap = 0.6f;
                int nB = Mathf.FloorToInt((hi - lo + gap) / (bar + gap));
                if (nB < 2) continue;
                float start = 0.5f * (lo + hi) - 0.5f * (nB * bar + (nB - 1) * gap);
                var t0 = e.TangentAt(sLo); var t1 = e.TangentAt(sHi);
                Vector2 r0 = new Vector2(t0.y, -t0.x), r1 = new Vector2(t1.y, -t1.x);
                Vector2 p0 = e.PointAt(sLo), p1 = e.PointAt(sHi);
                float y0 = e.YAt(sLo) + 0.03f, y1 = e.YAt(sHi) + 0.03f;
                for (int i = 0; i < nB; i++)
                {
                    float x0 = start + i * (bar + gap), x1 = x0 + bar;
                    Vector2 a = p0 + r0 * x0, b = p0 + r0 * x1, c = p1 + r1 * x1, d = p1 + r1 * x0;
                    if (cw.k != 0f) { a -= t0 * (cw.k * x0); b -= t0 * (cw.k * x1); c -= t1 * (cw.k * x1); d -= t1 * (cw.k * x0); }   // (slanted: x is to the right of a->b, k per metre to the left)
                    int i0 = vs.Count;
                    float D(float s, float x) => CityMeshes.MtDyAt(map, trimsNow, e, s, -x);   // (GROUND 145)
                    vs.Add(new Vector3(a.x, y0 + D(sLo, x0), a.y)); vs.Add(new Vector3(b.x, y0 + D(sLo, x1), b.y)); vs.Add(new Vector3(c.x, y1 + D(sHi, x1), c.y)); vs.Add(new Vector3(d.x, y1 + D(sHi, x0), d.y));
                    for (int k = 0; k < 4; k++) { ns.Add(Vector3.up); cols.Add(CellPaint); wire.Add(Vector2.zero); }
                    uvs.Add(new Vector2(0f, 0f)); uvs.Add(new Vector2(bar, 0f)); uvs.Add(new Vector2(bar, sHi - sLo)); uvs.Add(new Vector2(0f, sHi - sLo));
                    if (Vector3.Dot(Vector3.Cross(vs[i0 + 1] - vs[i0], vs[i0 + 2] - vs[i0]), Vector3.up) > 0f)
                    { tris.Add(i0); tris.Add(i0 + 1); tris.Add(i0 + 2); tris.Add(i0); tris.Add(i0 + 2); tris.Add(i0 + 3); }
                    else
                    { tris.Add(i0); tris.Add(i0 + 2); tris.Add(i0 + 1); tris.Add(i0); tris.Add(i0 + 3); tris.Add(i0 + 2); }
                }
                Dot.cwFurniture++; if (walkTell != null) walkTell[((long)cw.edge << 1) | (e.a == cw.node ? 0L : 1L)] = nB;
            }
        }

        /// <summary>DOT-2 item 4: is arc s of edge inside one of its crosswalks' bands (from the mouth to 0.6 m past the
        /// crosswalk's far line)? Read off the junctions as last decided (no new decision here).</summary>
        public static bool DotCrosswalkBand(int edge, float s)
        {
            if (!CityMeshes.DotMarksOn || crosswalkAt == null || crosswalks == null) return false;
            for (int end = 0; end < 2; end++)
            {
                if (!crosswalkAt.TryGetValue(((long)edge << 1) | (uint)end, out int ci) || ci >= crosswalks.Count) continue;
                var c = crosswalks[ci]; float dir = Mathf.Sign(c.sFar - c.sNear);
                float lo = c.sNear - dir * CrossInsetM, hi = c.sFar + dir * 0.6f;
                if (s >= Mathf.Min(lo, hi) - 1e-3f && s <= Mathf.Max(lo, hi) + 1e-3f) return true;
            }
            return false;
        }

        /// <summary>DOT-2 item 4: how far out from its mouth the crosswalk of the edge's end at node reaches (its far line
        /// + 0.6 m), 0 where none.</summary>
        public static float DotCrosswalkReach(CityMap.Edge e, int node)
        {
            if (!CityMeshes.DotMarksOn || crosswalkAt == null || crosswalks == null) return 0f;
            if (!crosswalkAt.TryGetValue(((long)e.index << 1) | (e.b == node ? 1L : 0L), out int ci) || ci >= crosswalks.Count) return 0f;
            var c = crosswalks[ci];
            if (CityMeshes.CrossPlanOn && trimsFor != null) return Mathf.Max(0.6f, (e.a == node ? c.sFar : e.length - c.sFar) - trimsFor.TrimAt(e, node) + CpLean(mapFor, c) + 0.6f);   // (a crosswalk stands where both halves' mouths, or the photo, put it)
            return CrossInsetM + Mathf.Abs(c.sFar - c.sNear) + 0.6f;
        }
        public static int DotIslandSectionsCut, DotNoseCuts;

        /// <summary>The tools: junction j's extension lines (counted, not drawn) and every arm's crosswalk verdict.</summary>
        public static string DotExplain(CityMap map, CityMeshes.Trims trims, Junction j)
        {
            var keepW = DotWatch; var keepD = Dot; var keepMap = mapNow;
            DotWatch = new HashSet<int> { j.id }; DotLog.Clear(); mapNow = map;
            DotExtensions(map, trims, j, false);
            var sb = new System.Text.StringBuilder();
            foreach (var l in DotLog) sb.Append(l).Append(" | ");
            foreach (int n in j.nodes)
                foreach (int ei in map.nodeEdges[n])
                {
                    var e = map.edges[ei]; int o = e.a == n ? e.b : e.a;
                    if (e.a == e.b || System.Array.IndexOf(j.nodes, o) >= 0) continue;
                    string w = DotCrosswalkWhy(map, trims, e, n);
                    sb.Append($"cw e{ei} '{e.name}': {(w.Length == 0 ? "fits" : w)} | ");
                }
            DotWatch = keepW; Dot = keepD; DotLog.Clear(); mapNow = keepMap;
            return sb.ToString();
        }

        /// <summary>The tools' city count of item 5 (no meshes).</summary>
        public static void DotCountExtensions(CityMap map, CityMeshes.Trims trims)
        {
            Ensure(map, trims);
            var keep = mapNow; mapNow = map;
            foreach (var j in junctions) DotExtensions(map, trims, j, false);
            mapNow = keep;
        }
    }

    public static partial class CityMeshes
    {
        /// <summary>DOT-1 item 4: a crosswalk below class 2 is two transverse lines (0.3 m) at its edges, else the ladder.</summary>
        /// (DOT-1 round end: the two-line glyph did not draw on the ribbon in the frames - n16227's west arm - so every
        /// crosswalk is the ladder, as the real ones in the sample are; PSX_CITY_DOTTWOLINES=1 tries the two lines.)
        static readonly bool DotTwoLinesOn = System.Environment.GetEnvironmentVariable("PSX_CITY_DOTTWOLINES") == "1";
        public static int DotArrowsAlone, DotArrowsLost, DotLaneBarLines; public static float DotLaneBarM;
        /// <summary>DOT-2: the last stretch of an approach's white lane lines before its stop bar is solid, so every
        /// lane line reaches the bar (a dash phase left it up to 9 m short): one dash cycle (40 ft) on every signal and
        /// STOP approach (MUTCD 3B.04: solid lane lines where crossing is discouraged).</summary>
        public const float DotLaneSolidM = 12.2f;
        static void DotLanesToBar(CityMap map, Trims t)
        {
            if (!DotMarksOn) return;
            foreach (var j in CitySignals.All(map, t))
                foreach (var a in j.approaches)
                {
                    if (!j.signal && a.ctl != 2) continue;
                    var e = map.edges[a.edge];
                    var lay = LineModel.LayoutOf(e);
                    if (lay == null || lay.m.Length == 0) continue;
                    bool atB = e.b == a.node;
                    float mid = float.NaN;
                    if (!e.oneway)
                    {
                        float lo = float.MaxValue, hi = float.MinValue;
                        for (int k = 0; k < lay.m.Length; k++)
                            if (lay.kind[k] == LineModel.KYellow || lay.kind[k] == LineModel.KYellowDash) { lo = Mathf.Min(lo, lay.m[k]); hi = Mathf.Max(hi, lay.m[k]); }
                        if (lo > hi) continue;
                        mid = 0.5f * (lo + hi);
                    }
                    float s0 = atB ? a.sStop - DotLaneSolidM : a.sStop, s1 = atB ? a.sStop : a.sStop + DotLaneSolidM;
                    s0 = Mathf.Max(s0, t.TrimAt(e, e.a)); s1 = Mathf.Min(s1, e.length - t.TrimAt(e, e.b));
                    if (s1 - s0 < 1f) continue;
                    for (int k = 0; k < lay.m.Length; k++)
                    {
                        if (lay.kind[k] != LineModel.KWhiteDash) continue;
                        // the approach's own lanes: arriving at b = the forward (a->b) lines, as TurnMarks splits them
                        if (!e.oneway && (lay.m[k] > mid) != atB) continue;
                        AddMark(new PaintMark { style = MkLS, edge = e.index, s0 = s0, s1 = s1, k = k, what = "to the bar" });
                        DotLaneBarLines++; DotLaneBarM += s1 - s0;
                    }
                }
        }

        static MarkTally rlFor;
        /// <summary>Tools: lane lines stood off at rail crossings.</summary>
        public static int RailLinesCut;
        /// <summary>(MEDIANS-1222, PSX_CITY_RXRCLEAR) At a rail crossing the lane and centre lines end at the stop line and go on past the
        /// tracks; a white dash ends half a metre short of the line, so none runs through it. (After EnsureMarks, once: the crossings are known
        /// when the rails are solved.)</summary>
        static void RailLineCuts(CityMap map, Trims trims, Dictionary<long, List<CityBuildings.B>> bld)
        {
            EnsureMarks(map, trims); if (!MarksOn || ReferenceEquals(rlFor, MarkStats)) return; rlFor = MarkStats; RailLinesCut = 0;
            CityRail.LineCuts(map, trims, bld, (ei, s0, s1, dir, bar) =>
            {
                var e = map.edges[ei]; var lay = LineModel.LayoutOf(e); if (lay == null || lay.m.Length == 0) return; float lo = float.MaxValue, hi = float.MinValue;
                for (int k = 0; k < lay.m.Length; k++) if (lay.kind[k] == LineModel.KYellow || lay.kind[k] == LineModel.KYellowDash) { lo = Mathf.Min(lo, lay.m[k]); hi = Mathf.Max(hi, lay.m[k]); }
                float mid = 0.5f * (lo + hi);
                for (int k = 0; k < lay.m.Length; k++)
                {
                    byte kd = lay.kind[k]; if (kd == LineModel.KEdgeP || kd == LineModel.KEdgeM) continue;
                    bool white = kd == LineModel.KWhiteDash; if (!e.oneway && white && lo <= hi && (lay.m[k] > mid) != (dir > 0)) continue;   // (the other way's lanes: their own stop line)
                    float back = bar && white ? 0.8f : 0f, a = dir > 0 ? s0 - back : s0, b = dir > 0 ? s1 : s1 + back;
                    AddMark(new PaintMark { style = MkOff, edge = ei, s0 = Mathf.Max(0f, a), s1 = Mathf.Min(e.length, b), k = k, what = "rail crossing" }); RailLinesCut++;
                }
            });
            Debug.Log($"[Marks] rail crossings: {RailLinesCut} lane and centre lines end at the stop line");
        }

        /// <summary>DOT-1: crosswalks kept on a split junction's inner roads (their other marks go, as before).</summary>
        public static int DotStripCrosswalksKept;
        static bool DotTwoLines(CityMap.Edge e) => DotMarksOn && DotTwoLinesOn && e.cls < 2;

        /// <summary>DOT-1: the fan (junction patch) polygons of these nodes, plan x/z, with which sides are kerbs
        /// (not road mouths).</summary>
        public static void DotFans(CityMap map, Trims trims, int[] nodes, List<(Vector2[] p, bool[] kerb)> into)
        {
            into.Clear();
            var seen = new HashSet<int>(); var corners = new List<FanCorner>(12);
            foreach (int n0 in nodes)
            {
                if (n0 < 0 || n0 >= trims.patch.Length || !trims.patch[n0]) continue;
                int n = FanKey(trims, n0);
                if (!seen.Add(n) || !trims.patch[n]) continue;
                FanCorners(map, trims, n, Vector3.zero, corners);
                if (corners.Count < 3) continue;
                var p = new Vector2[corners.Count]; var k = new bool[corners.Count];
                for (int i = 0; i < corners.Count; i++) { p[i] = new Vector2(corners[i].pos.x, corners[i].pos.z); k[i] = !corners[i].mouthNext; }
                into.Add((p, k));
            }
        }

        /// <summary>Is q inside one of the fans, 0.2 m in from its kerb sides?</summary>
        public static bool DotInFans(List<(Vector2[] p, bool[] kerb)> fans, Vector2 q)
        {
            foreach (var f in fans)
            {
                var p = f.p; bool inside = false;
                for (int i = 0, j = p.Length - 1; i < p.Length; j = i++)
                    if ((p[i].y > q.y) != (p[j].y > q.y) && q.x < (p[j].x - p[i].x) * (q.y - p[i].y) / (p[j].y - p[i].y) + p[i].x) inside = !inside;
                if (!inside) continue;
                bool clear = true;
                for (int i = 0; i < p.Length && clear; i++)
                {
                    if (!f.kerb[i]) continue;
                    Vector2 a = p[i], b = p[(i + 1) % p.Length], ab = b - a;
                    float t = ab.sqrMagnitude > 1e-6f ? Mathf.Clamp01(Vector2.Dot(q - a, ab) / ab.sqrMagnitude) : 0f;
                    if (Vector2.Distance(a + ab * t, q) < 0.2f) clear = false;
                }
                if (clear) return true;
            }
            return false;
        }
    }
}
