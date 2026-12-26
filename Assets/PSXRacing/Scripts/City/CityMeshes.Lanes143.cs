using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.City
{
    public static partial class LineModel
    {
        // LANES, the round for PC143 (12-24, night): each rule its own default and its own switch; PSX_CITY_LANES143=1 / 0 turns all of them on / off. A rule that is off changes nothing.
        static bool Part143(string name, bool on) { string v = System.Environment.GetEnvironmentVariable(name); if (string.IsNullOrEmpty(v)) v = System.Environment.GetEnvironmentVariable("PSX_CITY_LANES143"); return string.IsNullOrEmpty(v) ? on : v != "0"; }
        /// <summary>(LANES, 12-25) THE NARROW ROADS BEFORE THE SPLITS. Providence Road and West Sugar Creek Road have five lanes in the photographs and were
        /// drawn with two: the map carries no lane count for them, and a count is never taken from the width alone. The lanes come from the photographs, the
        /// kerbs follow the survey with them. A second plan file of the same format, read in the first one's place. "0": as PC143.</summary>
        public static bool ReadLanesOn = Part143("PSX_CITY_READLANES", true);
        /// <summary>A short turn lane through a median has its road's asphalt (CityMeshes.LinkAges). "0": as PC143.</summary>
        public static bool LinkAgeOn = Part143("PSX_CITY_LINKAGE", true);
        /// <summary>A broken line ends where a split's yellow curve runs over it (CityMeshes.YcDashUnder).</summary>
        public static bool DashUnderOn = Part143("PSX_CITY_DASHUNDER", true);
        /// <summary>The yellow line runs on into a lane that opens on the left, and back out of one that joins there (CityMeshes.YcTurnLanes).</summary>
        public static bool TurnYellowOn = Part143("PSX_CITY_TURNYELLOW", false);
        /// <summary>The places that have it without the switch: 12 were looked at beside their photos (12-25), and only here it was clearly better. Elsewhere the yellow line bulged into the lane (n5701) or stood twice (n13947, n5075). PSX_CITY_TURNYELLOW=0 takes them out too.</summary>
        public static readonly HashSet<int> turnYellowNodes = System.Environment.GetEnvironmentVariable("PSX_CITY_TURNYELLOW") == "0" ? new HashSet<int>() : new HashSet<int> { 1409 };
        /// <summary>A junction's lines begin where the road's own lines end on its row (CityMeshes.SpRowTie).</summary>
        /// Only at the junctions of rowTieNodes unless PSX_CITY_ROWTIEALL=1: all 31 with such a line were looked at before and after (12-25); at 9 of the others the rule made a new step (n7198, n484, n2600, n4570, n7719, n8032, n735, n7013, n331), the rest stayed as they were or gained one line and lost another.
        public static bool RowTieAll = Part143("PSX_CITY_ROWTIEALL", false);
        /// <summary>North Tryon at Atando (slide 20), Dalton Avenue, East 3rd Street, The Plaza (three), South Kings Drive.</summary>
        public static readonly HashSet<int> rowTieNodes = new HashSet<int> { 6252, 6352, 2140, 6172, 6173, 6175, 7717 };
        public static bool RowTieOn = Part143("PSX_CITY_ROWTIE", true);
        /// <summary>No gore strip over a surveyed junction's own pavement (CityMeshes.SpGoreUnder).</summary>
        public static bool GorePatchOn = Part143("PSX_CITY_GOREPATCH", false);
        /// <summary>The dotted lane lines of the photographs (CityMeshes.YcDotsSeen).</summary>
        public static bool DotsSeenOn = Part143("PSX_CITY_DOTSSEEN", true);
        /// <summary>The curve of 12-24 at the splits that stayed as they were (CityMeshes.ycStay), now that a broken line no longer hides part of it.</summary>
        public static bool CurveMoreOn = Part143("PSX_CITY_CURVEMORE", false);
        /// <summary>A yellow curve's first and last half metre lie on the road's own line (CityMeshes.YcHairEnds). OFF: the count of 12-25 has the same thin lines (52 cm long, about 1 cm wide) with it and without it.</summary>
        public static bool HairEndOn = Part143("PSX_CITY_HAIREND", false);
        /// <summary>The audit's list of lane openings with a photographed length (node, road, end, side, width, the rule's metres, the photograph's, 1: at most that, street); null: not kept.</summary>
        public static List<string> LoTell;
        /// <summary>A turn lane that opens in the short bay taper of its photograph.</summary>
        public static bool LaneOpenSeenOn = Part143("PSX_CITY_LANEOPENSEEN", false);
        /// <summary>2 x edge + end (0 a, 1 b) -> metres from there to the full lane. North Tryon Street before Atando Avenue (slide 20 of 12-22): the photograph has the turn lane complete, with a solid line, from
        /// this road's first metre; the 1:8 floor had it open over 28 m, dots beside the median's nose. 15 m (50 ft) is the shortest bay taper in use here.</summary>
        static readonly Dictionary<int, float> laneOpenSeen = new Dictionary<int, float> { { 2 * 11715, 15f } };
        /// <summary>A road that opens into halves with more lanes than it has: both yellow lines grow out of its own (CityMeshes.YcHalfOpen).</summary>
        public static bool HalfOpenOn = Part143("PSX_CITY_HALFOPEN", true);
    }

    public static partial class CityMeshes
    {
        /// <summary>A TURN LANE THROUGH THE MEDIAN IS THE SAME PAVEMENT AS ITS ROAD (LANES, 12-25; West Sugar Creek Road at n8087: a black square of new
        /// asphalt between gray lanes). A short link whose two ends lie on one named road takes that road's age, as a ramp takes its host's at a merge.</summary>
        static void LinkAges(CityMap map)
        {
            int n = 0, bad = 0; var who = new System.Text.StringBuilder();
            foreach (var e in map.edges)
            {
                if (!e.link || e.cls > 3 || e.bridge || e.tunnel || e.a == e.b || e.length > 80f && !IpTurnBay(map, e)) continue; CityMap.Edge host = null;
                foreach (int i in map.nodeEdges[e.a]) { var h = map.edges[i]; if (h.link || h.bridge || string.IsNullOrEmpty(h.name) || host != null && h.length <= host.length) continue; foreach (int k in map.nodeEdges[e.b]) if (!map.edges[k].link && map.edges[k].name == h.name) { host = h; break; } }
                // (LANES-144, South Boulevard at Woodlawn: a black wedge between gray lanes) a right-turn slip lane from one street to another has the asphalt of the street it leaves
                if (host == null && e.oneway) { bool to = false; foreach (int k in map.nodeEdges[e.b]) to |= !map.edges[k].link && !string.IsNullOrEmpty(map.edges[k].name); if (to) foreach (int i in map.nodeEdges[e.a]) { var h = map.edges[i]; if (!h.link && !h.bridge && !string.IsNullOrEmpty(h.name) && (host == null || h.length > host.length)) host = h; } }
                if (host == null) continue; if (IsFresh(AgeSeedOf(e)) != IsFresh(AgeSeedOf(host))) { bad++; who.Append(' ').Append(e.index); } mergeAgeHost[e.index] = host; n++;
            }
            Debug.Log($"[City] LANES 143: {n} turn lanes through a median have their road's asphalt; {bad} of them had the other one:{who}");
        }

        /// <summary>The road's own line runs on to its next section, up to half a metre into a curve, and the curve has already turned a centimetre away there: a dark hair 1 cm wide between the two
        /// (n7445, n6115, n10035, n17376: the thin lines of the count). Over that half metre the curve now lies on the road's own line.</summary>
        static void YcHairEnds(YcRun r, int i0, int i1)
        {
            if (i1 - i0 < 12) return; foreach (int j in new[] { i0, i0 + 1, i1 - 1, i1 }) if (j >= 0 && j < r.q.Length && j < r.p.Count && (r.p[j] - r.q[j]).sqrMagnitude < 0.03f * 0.03f) r.q[j] = r.p[j];
        }
        // ------------------------------------------------------------------ 1. a broken line under the curve
        /// <summary>Three splits stay as they were: the count of 12-25 found a corner of 26 degrees (n6528) and a thin line (n5959, n12614) there that were not there before.</summary>
        static readonly HashSet<int> dashUnderNot = new HashSet<int> { 5959, 6528, 12614 };
        public static int YcDashEnds;
        /// <summary>
        /// THE HAIR AT n13512 (South Boulevard, 12-24). A ribbon paints a curve's pieces into the pavement BETWEEN its own lines; a broken line has a strip of its own, and nothing else is painted
        /// there. A curve that goes over the broken line of a turn lane was seen only where it stuck out of that strip: 15 m of yellow line thinned to a hair, gone, and back. The broken line ends
        /// there instead (whole dashes): its lane has ended by then.
        /// </summary>
        static void YcDashUnder(CityMap map)
        {
            YcDashEnds = 0; if (!LineModel.DashUnderOn) return;
            foreach (int ei in new List<int>(Marks.Keys))
            {
                var ms = Marks[ei]; var e = map.edges[ei]; if (dashUnderNot.Contains(e.a) || dashUnderNot.Contains(e.b)) continue; var lay = LineModel.LayoutOf(e); Dictionary<int, Vector2> off = null;
                foreach (var m in ms)
                {
                    if (m.style != MkGlyph || m.zone != SpSplitZone || !m.yellow) continue;
                    foreach (var pc in m.pieces)
                    {
                        float lo = float.MaxValue, hi = float.MinValue, lat = 0f; foreach (var v in pc) { lo = Mathf.Min(lo, v.y); hi = Mathf.Max(hi, v.y); lat += v.x / pc.Length; } float s = Mathf.Clamp(0.5f * (lo + hi), 0f, e.length), hw = 0.5f * Mathf.Abs(pc[1].x - pc[0].x);
                        LineModel.LinesAt(e, s, ycTmp);
                        foreach (var l in ycTmp)
                        {
                            if (!lay.synth[l.k] || Mathf.Abs(l.lat - lat) > hw + lay.half + 0.01f || SpLineOff(e, l.k, s)) continue;
                            off ??= new Dictionary<int, Vector2>(); off[l.k] = off.TryGetValue(l.k, out var r) ? new Vector2(Mathf.Min(r.x, lo), Mathf.Max(r.y, hi)) : new Vector2(lo, hi);
                        }
                    }
                }
                if (off == null) continue;
                foreach (var kv in off)
                {
                    // whole dashes; and what is left of the broken line up to a road's end within one repeat goes too
                    bool Dash(float s) => Mathf.Repeat((e.vOff + e.vDir * s) / RoadVTile, 1f) < 0.25f;
                    float lo = Mathf.Clamp(kv.Value.x, 0f, e.length), hi = Mathf.Clamp(kv.Value.y, 0f, e.length); for (int i = 0; i < 60 && lo > 0f && Dash(lo); i++) lo = Mathf.Max(0f, lo - 0.1f); for (int i = 0; i < 60 && hi < e.length && Dash(hi); i++) hi = Mathf.Min(e.length, hi + 0.1f);
                    if (lo < 0.35f) lo = 0f; if (hi > e.length - 0.35f) hi = e.length;
                    ms.Insert(0, new PaintMark { style = MkOff, edge = ei, s0 = lo, s1 = hi, k = kv.Key, what = "split: drawn by the curve" }); YcDashEnds++;
                }
            }
        }

        // ------------------------------------------------------------------ 2. the yellow line into a turn lane
        public static int YcTurns; const float YcTurnDots = 0.35f;
        /// <summary>
        /// WHERE A LANE OPENS ON THE LEFT, THE YELLOW LINE GOES WITH IT (12-24: 60 of the city's gaps in yellow lines). On a one-way half the yellow line is the median's edge: where a turn lane
        /// opens, it follows the median into that lane, and a dotted white line goes straight on between the lane and the road (every photo looked at). Here the road's yellow line stopped at the
        /// node and the turn lane's own began where its ribbon comes out from under the road, 3 to 14 m further on. One curve from the one to the other; the same where a ramp joins on the left
        /// (12th Street, n1409). The dots begin where the yellow line has left them room.
        /// </summary>
        static void YcTurnLanes(CityMap map, Trims t)
        {
            YcTurns = 0; if ((!LineModel.TurnYellowOn && LineModel.turnYellowNodes.Count == 0) || t.mitre == null) return; float cos40 = Mathf.Cos(40f * Mathf.Deg2Rad);
            for (int n = 0; n < map.nodes.Length; n++)
            {
                if (!LineModel.TurnYellowOn && !LineModel.turnYellowNodes.Contains(n)) continue;
                var at = map.nodeEdges[n]; if (at == null || at.Count != 3 || !t.mitre[n] || CpPatched(map, n)) continue; CityMap.Edge R = null, O = null, I = null; bool bad = false;
                foreach (int i in at) { var x = map.edges[i]; if (x.a == x.b || x.roundabout || !x.oneway || (x.link && R != null)) { bad = true; break; } if (x.link) R = x; } if (bad || R == null) continue;
                foreach (int i in at) { var x = map.edges[i]; if (x == R) continue; if ((x.a == n) == (R.a == n)) O = O == null ? x : null; else I = x; } if (O == null || I == null) continue;
                bool rA = R.a == n, oA = O.a == n, iA = I.a == n; Vector2 dR = OutDir(R, n), dO = OutDir(O, n); if (Vector2.Dot(dR, dO) < cos40 || Vector2.Dot(OutDir(I, n), dO) > -0.7f) continue;
                Vector2 Far(CityMap.Edge x) => x.PointAt(x.a == n ? Mathf.Min(15f, x.length) : Mathf.Max(0f, x.length - 15f)); var u = rA ? dO : -dO; if (Vector2.Dot(Far(R) - Far(O), new Vector2(-u.y, u.x)) < 0.8f) continue;   // (on the right: a white line's place)
                int kR = LineOfKind(LineModel.LayoutOf(R), LineModel.KEdgeP), kO = LineOfKind(LineModel.LayoutOf(O), LineModel.KEdgeP), kI = LineOfKind(LineModel.LayoutOf(I), LineModel.KEdgeP);
                void Say(string res, string how = "") => YcTell?.Add(string.Format(System.Globalization.CultureInfo.InvariantCulture, "{0}\t{1:0.0}\t{2:0.0}\tturn lane e{3}: {4}\t{5}\t{6}", n, map.nodes[n].x, map.nodes[n].y, R.index, res, how, O.name));
                if (kR < 0 || kO < 0 || kI < 0 || !YcDrawn(O) || !YcDrawn(I) || JunctionMeasures.Fits.ContainsKey(R.index)) { Say("no yellow line of its own"); continue; } if (ZoneAt(R.index, n) != null) { Say("a merge zone"); continue; }
                // where the lane's own line comes out from under the road
                float dV = -1f; Vector2 P1 = default, D1 = default; for (float d = 0.25f; d < Mathf.Min(45f, R.length - 1f); d += 0.25f) { if (!SpHalfAt(R, kR, rA, d, out P1, out D1)) break; if (!YcInside(O, P1) && !YcInside(I, P1)) { dV = d; break; } }
                if (dV < 0f) { Say("its line never comes out"); continue; }
                float bestK = float.MaxValue, back = 0f, land = dV; List<Vector2> way = null;
                foreach (float ld in new[] { dV, dV + 1.5f, dV + 3f, dV + 5f, dV + 8f }) foreach (float bk in new[] { 0f, 3f, 6f, 10f, 14f })
                {
                    if (ld > R.length - 1.5f || bk > I.length - 3f || !SpHalfAt(R, kR, rA, ld, out var p1, out var o1) || !SpHalfAt(I, kI, iA, bk, out var m1, out var oI)) continue; var c = -oI; float L = (p1 - m1).magnitude; if (L < 0.3f || Vector2.Dot(p1 - m1, c) < 0.3f) continue;
                    var w = new List<Vector2>(80); int seg = Mathf.Max(8, Mathf.CeilToInt(L / 0.4f)); float tight = 0f, bare = 0f, into = 0f; Vector2 last = c; for (int i = 0; i <= seg; i++) { float x = i / (float)seg, x2 = x * x, x3 = x2 * x; w.Add((2f * x3 - 3f * x2 + 1f) * m1 + (x3 - 2f * x2 + x) * L * c + (3f * x2 - 2f * x3) * p1 + (x3 - x2) * L * o1); }
                    for (int i = 1; i < w.Count; i++)
                    {
                        var d = w[i] - w[i - 1]; float l = d.magnitude; tight = Mathf.Max(tight, Vector2.Angle(last, d) / Mathf.Max(0.2f, l)); last = d; if (!YcInside(O, w[i]) && !YcInside(I, w[i]) && !YcInside(R, w[i])) bare += l;
                        CityElevation.ProjectOn(O, w[i], out float sO); float dO9 = oA ? sO : O.length - sO; if (dO9 > 0.3f && YcLat(O, kO, sO, out float lO)) { var tO = O.TangentAt(sO); var q = w[i] - O.PointAt(sO); float lat = q.x * -tO.y + q.y * tO.x; into = Mathf.Max(into, lO - lat); }
                    }
                    float cost = Mathf.Max(tight, 2f) + 0.04f * (bk + 2f * (ld - dV)) + 20f * Mathf.Max(0f, bare - 0.4f) + (into > 0.25f ? 40f * into : 0f); if (cost < bestK) { bestK = cost; back = bk; land = ld; way = w; }
                }
                if (way == null) { Say("no way to it"); continue; } if (bestK > 14f) { Say("no smooth way on the pavement", $"cost {bestK:0.0}"); continue; }
                // ...and on along the lane's line until its whole left edge stands clear, and a section more
                float roomR = YcRoom(map, R, rA ? R.b : R.a); roomR = roomR < R.length ? roomR : R.length - 1f; float dC = land; for (float d = land; d < Mathf.Min(dV + 16f, roomR); d += 0.25f) { dC = d; float s = rA ? d : R.length - d; LineModel.Extents(R, s, out _, out float eP); var q = R.PointAt(s) + LineModel.LineNormal(R, s) * eP; if (!YcInside(O, q) && !YcInside(I, q)) break; }
                for (float d = land + 0.5f; d < Mathf.Min(dC + 4.25f, roomR); d += 0.5f) if (SpHalfAt(R, kR, rA, d, out var q, out _)) way.Add(q);
                var r = YcToday(map, YcArmOf(map, I, n, kI), YcArmOf(map, R, n, kR), way, back, out int clear); if (r == null) { Say("too short"); continue; } if (YcCurved(r, r.way0 < 9999 ? r.way0 - 2 : r.nx - 4, r.nx + 4)) { Say("another curve is there"); continue; }
                float was = YcCost(r, r.p, false), now = was; if (!YcCurve(r, out _, out now)) { r.q = r.p.ToArray(); now = was; } if (now > 6f) { Say("a corner is left", $"{was:0.00}>{now:0.00}"); continue; }
                var roads = new List<CityMap.Edge> { I, O, R }; foreach (var a in r.arm) if (!roads.Contains(a.e)) roads.Add(a.e); if (YcMarked(r, roads, clear, out string w9)) { Say("marked: " + w9); continue; }
                YcKeepOn(r, roads); YcLay(map, r, roads, clear);
                // the road's own line across the mouth: nothing where the curve runs in its place, the dots from there on
                float dS = 0f; for (float d = 0.25f; d < Mathf.Min(60f, O.length); d += 0.25f) { if (!SpHalfAt(O, kO, oA, d, out var q, out _)) break; float near = 9f; for (int i = Mathf.Max(1, r.nx - 6); i < r.q.Length; i++) { var a = r.q[i - 1]; var ab = r.q[i] - a; near = Mathf.Min(near, (a + ab * Mathf.Clamp01(Vector2.Dot(q - a, ab) / Mathf.Max(1e-6f, ab.sqrMagnitude)) - q).magnitude); } dS = d; if (near > YcTurnDots) break; }
                if (dS > 0.3f)
                {
                    if (!Marks.TryGetValue(O.index, out var ms)) Marks[O.index] = ms = new List<PaintMark>(2);
                    foreach (var mk in ms) if (mk.k == kO && mk.what == "dotted mouth of e" + R.index) { if (oA) mk.s0 = Mathf.Max(mk.s0, dS); else mk.s1 = Mathf.Min(mk.s1, O.length - dS); if (mk.s1 - mk.s0 < 0.6f) mk.s0 = mk.s1 = -9f; }
                    ms.Insert(0, new PaintMark { style = MkOff, edge = O.index, s0 = oA ? 0f : O.length - dS, s1 = oA ? dS : O.length, k = kO, what = "split: drawn by the curve" });
                }
                YcTurns++; Say("laid", $"{was:0.00}>{now:0.00} comes out at {dV:0.0} m, back {back:0}, dots from {dS:0.0} m");
            }
        }

        // ------------------------------------------------------------------ 2b. a road that opens into halves with more lanes than it has
        public static int YcOpens; static float ycReachNow = YcReach;
        /// <summary>Where the seat census found something new after it and nothing gone (12-25, 145 places counted before and after): there the lines stay as they were.</summary>
        static readonly HashSet<int> halfOpenNot = new HashSet<int> { 1893, 4477, 5959, 6115, 6528, 7445, 7605, 8519, 10534, 11424, 12614, 15029 };
        /// <summary>
        /// BOTH HALVES' YELLOW LINES GROW OUT OF THE ROAD'S (12-24: 90 splits). A two-lane road opens into two halves of two lanes each: every half begins with its outer edge on the road's outer
        /// edge, so its yellow line begins a lane's width on the WRONG side of the road's middle and comes over to its own within 20 to 50 m. A driver saw the two yellow lines cross (Bellhaven Boulevard,
        /// n14074), or one of them only, and a broken white line that began on the yellow. Here each of the two goes from the road's yellow line straight over to where the halves have parted; the
        /// broken line between the half's lanes begins where the new lane has room (2.5 m). Paint only.
        /// </summary>
        static bool YcHalfOpen(CityMap map, int n, CityMap.Edge T, CityMap.Edge L, CityMap.Edge H)
        {
            if (!LineModel.HalfOpenOn || halfOpenNot.Contains(n) || YcPlanless(map) || !YcDrawn(T) || !YcDrawn(L) || !YcDrawn(H) || T.oneway || (L.a == n) == (H.a == n)) return false; Vector2 c = -OutDir(T, n); if (Vector2.Dot(c, OutDir(L, n)) < 0.5f || Vector2.Dot(c, OutDir(H, n)) < 0.5f) return false;
            float sT = T.a == n ? 0.1f : T.length - 0.1f; var nT = LineModel.LineNormal(T, sT); var kt = LineModel.LayoutOf(T).kind; var ys = new List<(int k, Vector2 p)>(4); LineModel.LinesAt(T, sT, ycTmp); foreach (var l in ycTmp) if (kt[l.k] == LineModel.KYellow) ys.Add((l.k, T.PointAt(sT) + nT * l.lat)); if (ys.Count == 0) return false;
            var half = new[] { H, L }; var run = new YcRun[2]; var kT = new int[2]; float worst = 0f; Vector2 Side(CityMap.Edge x) => x.a == n ? new Vector2(c.y, -c.x) : new Vector2(-c.y, c.x);
            void Say(string res, string how = "") => YcTell?.Add(string.Format(System.Globalization.CultureInfo.InvariantCulture, "{0}\t{1:0.0}\t{2:0.0}\topens: {3}\t{4}\t{5}", n, map.nodes[n].x, map.nodes[n].y, res, how, T.name));
            for (int h = 0; h < 2; h++)
            {
                var x = half[h]; int kX = LineOfKind(LineModel.LayoutOf(x), LineModel.KEdgeP); if (kX < 0 || !YcLat(x, kX, x.a == n ? 0.25f : x.length - 0.25f, out float lat)) return false; var sd = Side(x); float sX = x.a == n ? 0.25f : x.length - 0.25f; var pX = x.PointAt(sX) + LineModel.LineNormal(x, sX) * lat;
                float hi = float.MinValue; Vector2 pT = default; foreach (var y in ys) { float v = Vector2.Dot(y.p, sd); if (v > hi) { hi = v; kT[h] = y.k; pT = y.p; } } worst = Mathf.Max(worst, Vector2.Dot(pT - pX, sd));
                ycReachNow = 75f; try { run[h] = YcRunOf(map, YcArmOf(map, T, n, kT[h]), YcArmOf(map, x, n, kX)); } finally { ycReachNow = YcReach; } if (run[h] == null) return false;
            }
            if (worst < 1.2f) return false;
            // where the halves' lines have come over to their own sides, and where neither lies on the other's pavement any more
            int most = Mathf.Min(run[0].p.Count - run[0].nx, run[1].p.Count - run[1].nx) - 4, part = -1, free = -1;
            for (int i = 0; i < most; i++)
            {
                int a = run[0].nx + i, b = run[1].nx + i; float sep = Vector2.Dot(run[0].p[a] - run[1].p[b], Side(H)); if (sep < 0.35f) { if (part >= 0 && i - part >= 16) break; part = free = -1; continue; }   /* (parted for 8 m: a short island's other end is that split's own) */ if (part < 0) part = i;
                bool on = false; for (int h = 0; h < 2; h++) { int j = h == 0 ? a : b; var e = run[h].arm[j].e; LineModel.Extents(e, run[h].s[j], out _, out float eP); var q = e.PointAt(run[h].s[j]) + LineModel.LineNormal(e, run[h].s[j]) * eP; if (YcInside(run[1 - h].arm[h == 0 ? b : a].e, q)) on = true; } if (on) free = -1; else if (free < 0) free = i;
            }
            if (part < 0) { Say("the halves' lines never part"); return false; } if (free < 0) free = Mathf.Min(most - 1, part + 24);
            // every way over for each half: from 0.5 to 15 m before the node to where the lines have parted, or up to 15 m further; then the best pair that keeps a double yellow's gap
            var made = new YcRun[2]; var land = new int[2]; string how = ""; var ways = new[] { new List<(float cost, int i0, int i1, Vector2[] w)>(25), new List<(float cost, int i0, int i1, Vector2[] w)>(25) }; bool shared = kT[0] == kT[1];
            for (int h = 0; h < 2; h++)
            {
                var r = run[h];
                foreach (int more in new[] { 0, 6, 12, 20, 30 }) foreach (int bk in new[] { 1, 6, 12, 20, 30 })
                {
                    int i0 = r.nx - bk, i1 = r.nx + part + more; if (i0 < 4 || i1 > r.p.Count - 5) continue; var m1 = r.p[i0]; var p1 = r.p[i1]; var o0 = (m1 - r.p[i0 - 3]).normalized; var o1 = (r.p[i1 + 3] - p1).normalized; float D = (p1 - m1).magnitude; if (D < 3f || Vector2.Dot(p1 - m1, o0) < 0.5f * D) continue;
                    var w = new Vector2[i1 - i0 + 1]; float tight = 0f, bare = 0f, thin = 9f, early = 0f; for (int i = 0; i < w.Length; i++) { float x = i / (float)(w.Length - 1), x2 = x * x, x3 = x2 * x; w[i] = (2f * x3 - 3f * x2 + 1f) * m1 + (x3 - 2f * x2 + x) * D * o0 + (3f * x2 - 2f * x3) * p1 + (x3 - x2) * D * o1; }
                    for (int i = 1; i < w.Length; i++)
                    {
                        if (i > 1) tight = Mathf.Max(tight, Vector2.Angle(w[i] - w[i - 1], w[i - 1] - w[i - 2]) / Mathf.Max(0.2f, (w[i] - w[i - 1]).magnitude)); var e = r.arm[i0 + i].e; if (!YcInside(T, w[i]) && !YcInside(e, w[i]) && !YcInside(half[1 - h], w[i])) bare += (w[i] - w[i - 1]).magnitude;
                        if (i0 + i < r.nx) { early = Mathf.Max(early, (w[i] - r.p[i0 + i]).magnitude); continue; } CityElevation.ProjectOn(e, w[i], out float s); var u = e.TangentAt(s); var q = w[i] - e.PointAt(s); LineModel.Extents(e, s, out float eM, out _); thin = Mathf.Min(thin, q.x * -u.y + q.y * u.x + eM);
                    }
                    float cost = Mathf.Max(tight, 1.2f) + 0.02f * (bk + more) + 10f * Mathf.Max(0f, bare - 0.4f) + 20f * Mathf.Max(0f, 3f - thin) + 10f * Mathf.Max(0f, early - 0.7f); if (cost < 9f) ways[h].Add((cost, i0, i1, w));
                }
                if (ways[h].Count == 0) { Say("no smooth way"); return false; }
            }
            var pairs = new List<(float cost, int a, int b)>(300); for (int a = 0; a < ways[0].Count; a++) for (int b = 0; b < ways[1].Count; b++) pairs.Add((ways[0][a].cost + ways[1][b].cost, a, b)); pairs.Sort((x, y) => x.cost != y.cost ? x.cost.CompareTo(y.cost) : x.a != y.a ? x.a.CompareTo(y.a) : x.b.CompareTo(y.b));
            Vector2[] With(YcRun r, (float cost, int i0, int i1, Vector2[] w) v) { var p = r.p.ToArray(); for (int i = 0; i < v.w.Length; i++) p[v.i0 + i] = v.w[i]; return p; }
            // the signed gap: L's line stays on L's side of H's
            float Gap(Vector2[] p, Vector2[] q) { float least = 9f; var sd = Side(L); for (int i = 3; i < q.Length - 3; i++) { int j = Mathf.Clamp(run[0].nx + i - run[1].nx, 3, p.Length - 4), best = j; float d = float.MaxValue; for (int g = Mathf.Max(1, j - 8); g <= Mathf.Min(p.Length - 2, j + 8); g++) { float x = (p[g] - q[i]).sqrMagnitude; if (x < d) { d = x; best = g; } } var t = (p[best + 1] - p[best - 1]).normalized; var l = new Vector2(-t.y, t.x); if (Vector2.Dot(l, sd) < 0f) l = -l; if (i >= run[1].nx - 34 && i <= run[1].nx + free + 4) least = Mathf.Min(least, Vector2.Dot(q[i] - p[best], l)); } return least; }
            int pick = -1; float need = 0f; { float today = 9f; for (int i = Mathf.Max(3, run[1].nx - 34); i < run[1].nx; i++) { int j = run[0].nx + i - run[1].nx; if (j > 0) today = Mathf.Min(today, (run[0].p[j] - run[1].p[i]).magnitude); } need = shared ? -0.05f : Mathf.Min(0.16f, today - 0.04f); }
            for (int i = 0; i < Mathf.Min(pairs.Count, 160); i++) if (Gap(With(run[0], ways[0][pairs[i].a]), With(run[1], ways[1][pairs[i].b])) >= need) { pick = i; break; }
            if (pick < 0) { Say("the two would touch"); return false; }
            for (int h = 0; h < 2; h++)
            {
                var r = run[h]; var v = ways[h][h == 0 ? pairs[pick].a : pairs[pick].b];
                for (int i = 0; i < v.w.Length; i++) { int j = v.i0 + i; r.p[j] = v.w[i]; var d = (v.w[Mathf.Min(i + 1, v.w.Length - 1)] - v.w[Mathf.Max(i - 1, 0)]).normalized; r.n[j] = new Vector2(-d.y, d.x); r.lo[j] = r.lo2[j] = -YcTake; r.hi[j] = r.hi2[j] = YcTake; }
                r.way0 = v.i0; land[h] = v.i1 - r.nx; made[h] = r; if (YcCurved(r, v.i0, v.i1)) { Say("another curve is there"); return false; }
            }
            var now = new float[2]; for (int h = 0; h < 2; h++) { now[h] = YcCost(made[h], made[h].p, false); if (!YcCurve(made[h], out _, out float b)) made[h].q = made[h].p.ToArray(); else now[h] = b; }
            // smoothed, the two may come too near: then the ways as they were found
            if (Gap(made[0].q, made[1].q) < need) for (int h = 0; h < 2; h++) { made[h].q = made[h].p.ToArray(); made[h].z0 = made[h].z1 = -1; now[h] = YcCost(made[h], made[h].p, false); }
            for (int h = 0; h < 2; h++) { if (now[h] > 6f) { Say("a corner is left", $"{now[h]:0.00}"); return false; } how += $"{(h == 0 ? "H" : " L")} {now[h]:0.00} from {(run[h].nx - run[h].way0) * YcStep:0} m before to {land[h] * YcStep:0} m after"; }
            var roads = new List<CityMap.Edge> { T, H, L }; foreach (var r in made) foreach (var a in r.arm) if (!roads.Contains(a.e)) roads.Add(a.e);
            for (int h = 0; h < 2; h++) if (YcMarked(made[h], roads, made[h].nx + free, out string w9)) { Say("marked: " + w9); return false; }
            for (int h = 0; h < 2; h++)
            {
                var r = made[h]; YcLay(map, r, roads, Mathf.Min(r.q.Length - 2, r.nx + Mathf.Max(free + 6, land[h] + 2)), h == 1 && shared);
                // the half's white lines begin where the lane beside the yellow line has room
                var off = new Dictionary<(int e, int k), Vector2>();
                for (int i = r.nx; i < Mathf.Min(r.q.Length, r.nx + free + 40); i++)
                {
                    var a = r.arm[i]; var lay = LineModel.LayoutOf(a.e); CityElevation.ProjectOn(a.e, r.q[i], out float s); var u = a.e.TangentAt(s); var q = r.q[i] - a.e.PointAt(s); float lat = q.x * -u.y + q.y * u.x; LineModel.LinesAt(a.e, s, ycTmp);
                    foreach (var l in ycTmp) { if (l.k == a.k || lay.kind[l.k] == LineModel.KEdgeM || YcIsYellow(a.e, l.k) || lat - l.lat > 2.5f) continue; var key = (a.e.index, l.k); float lo = i == r.nx ? (a.atA ? 0f : a.e.length) : s; off[key] = off.TryGetValue(key, out var v) ? new Vector2(Mathf.Min(v.x, lo), Mathf.Max(v.y, lo)) : new Vector2(lo, lo); }
                }
                foreach (var kv in off)
                {
                    var e = map.edges[kv.Key.e]; bool dash = LineModel.LayoutOf(e).synth[kv.Key.k]; bool Dash(float s) => dash && Mathf.Repeat((e.vOff + e.vDir * s) / RoadVTile, 1f) < 0.25f; float lo = Mathf.Max(0f, kv.Value.x - 0.3f), hi = Mathf.Min(e.length, kv.Value.y + 0.3f);
                    for (int i = 0; i < 60 && lo > 0f && Dash(lo); i++) lo = Mathf.Max(0f, lo - 0.1f); for (int i = 0; i < 60 && hi < e.length && Dash(hi); i++) hi = Mathf.Min(e.length, hi + 0.1f); if (!Marks.TryGetValue(e.index, out var ms)) Marks[e.index] = ms = new List<PaintMark>(2);
                    ms.Insert(0, new PaintMark { style = MkOff, edge = e.index, s0 = lo, s1 = hi, k = kv.Key.k, what = "split: the lane opens" });
                }
            }
            YcOpens++; YcNodes++; Say("laid", how + $", {worst:0.0} m on the wrong side, parted after {part * YcStep:0} m, clear after {free * YcStep:0} m"); return true;
        }

        /// <summary>Is a line of the run, from point i0 to i1, drawn by another split's curve already?</summary>
        static bool YcCurved(YcRun r, int i0, int i1)
        {
            for (int i = Mathf.Max(0, i0); i <= Mathf.Min(i1, r.s.Count - 1); i++) if (Marks.TryGetValue(r.arm[i].e.index, out var ms)) foreach (var mk in ms) if (mk.style == MkOff && mk.k == r.arm[i].k && mk.what == "split: drawn by the curve" && r.s[i] >= mk.s0 && r.s[i] <= mk.s1) return true; return false;
        }
        /// <summary>The curve stays a hand inside the pavement's edge: where the two roads' edges meet in a corner that points in (12th Street's bridge), it gives way there, eased over 20 times as far.</summary>
        static void YcKeepOn(YcRun r, List<CityMap.Edge> roads)
        {
            int m = r.q.Length; var push = new float[m]; bool any = false; Vector2 Out(int i) { var t = r.arm[i].e.TangentAt(r.s[i]); return new Vector2(-t.y, t.x); }
            for (int i = 0; i < m; i++) { var o = Out(i); for (int k = 0; k <= 18; k++) { float p = 0.05f * k; bool on = false; foreach (var x in roads) if (YcInside(x, r.q[i] + o * (0.13f - p))) { on = true; break; } if (!on) continue; push[i] = p; any |= k > 0; break; } } if (!any) return;
            for (int i = 0; i < m; i++) { float off = 0f; for (int j = Mathf.Max(0, i - 40); j < Mathf.Min(m, i + 41); j++) if (push[j] > 0f) { float x = Mathf.Abs(i - j) * YcStep / Mathf.Max(3f, push[j] * 20f); if (x < 1f) off = Mathf.Max(off, push[j] * (1f - x * x * (3f - 2f * x))); } if (off > 0f) r.q[i] -= Out(i) * off; }
        }

        /// <summary>A lane line that the photograph shows dotted, not broken: the one on the right of a one-way road, over its whole length (East 4th Street before South Davidson, e13294: the bus and bicycle lane).</summary>
        static readonly int[] ycDotsSeen = { 13294 };
        static void YcDotsSeen(CityMap map)
        {
            if (!LineModel.DotsSeenOn || map.listHash != 0xb2aa3453u) return;
            foreach (int ei in ycDotsSeen)
            {
                var e = map.edges[ei]; var lay = LineModel.LayoutOf(e); int k = -1; float low = float.MaxValue; LineModel.LinesAt(e, 0.5f * e.length, ycTmp); foreach (var l in ycTmp) if (lay.kind[l.k] == LineModel.KWhiteDash && l.lat < low) { low = l.lat; k = l.k; } if (k < 0) continue;
                if (!Marks.TryGetValue(ei, out var ms)) Marks[ei] = ms = new List<PaintMark>(2); float s0 = 0f, s1 = e.length; foreach (var mk in ms) if (mk.style == MkOff && (mk.k == k || mk.k < 0)) { if (mk.s1 > e.length - 1f) s1 = Mathf.Min(s1, mk.s0); else if (mk.s0 < 1f) s0 = Mathf.Max(s0, mk.s1); }
                if (s1 - s0 > 5f) ms.Insert(0, new PaintMark { style = MkDW, edge = ei, s0 = s0, s1 = s1, k = k, what = "dotted in the photo" });
            }
        }

        // ------------------------------------------------------------------ 3. a patch's lines on its rows
        public static int SpTied; public static List<string> SpTieTell; static readonly List<LineModel.LineAt> spTie = new List<LineModel.LineAt>(12);
        struct TieEnd { public ThroughStrip st; public bool first; public float lat; public int col; }
        /// <summary>The colour of a strip: 1 yellow, 0 white (by the texture column it is drawn from).</summary>
        static int SpStripColour(CityMap map, ThroughStrip st)
        {
            if (st.armA < 0) return -1; var e = map.edges[st.armA]; RsPaintU(e, true, out _, out float yR, out float yL); float u = 0.5f * (st.uR + st.uL); var lay = LineModel.LayoutOf(e); float best = Mathf.Abs(0.5f * (yR + yL) - u); int col = 1; RsPaintU(e, false, out _, out float wR, out float wL); if (Mathf.Abs(0.5f * (wR + wL) - u) < best) { best = Mathf.Abs(0.5f * (wR + wL) - u); col = 0; }
            for (int k = 0; k < lay.kind.Length; k++) { float d = Mathf.Abs(lay.srcM[k] / lay.W - u); if (d < best - 1e-5f) { best = d; col = YcIsYellow(e, k) ? 1 : 0; } } return best < 0.02f ? col : -1;
        }
        /// <summary>
        /// A LINE GOES ON WHERE IT WAS (North Tryon Street, e11715, 12-24): a junction's own lines began 0.1 to 0.6 m beside the road's where its pavement begins, a step across the way in every
        /// line there. The road's ribbon ends on the row; the junction's line begins at that very point and eases over to its own place within 3 to 12 m.
        /// </summary>
        /// <summary>(tools) roads at rows, off the road, photo-fitted, no line of the road, no line of the junction, looked at, unsure which, on it, too far, tied.</summary>
        public static readonly int[] SpTieWhy = new int[10];
        static void SpRowTie(CityMap map, Trims trims, JunctionSurfaces.Built js, Vector3 origin)
        {
            if (!LineModel.RowTieAll) { bool named = false; foreach (int nd in js.nodes) if (LineModel.rowTieNodes.Contains(nd)) named = true; if (!named) return; } var o = new Vector2(origin.x, origin.z); var road = new List<(float lat, int col)>(8); var ends = new List<TieEnd>(12);
            foreach (var kv in js.rowOf)
            {
                var e = map.edges[kv.Key]; bool fromA = js.nodes.Contains(e.a); float row = kv.Value, sR = fromA ? row : e.length - row, sOut = fromA ? sR + 0.35f : sR - 0.35f; SpTieWhy[0]++; if (sR < 0.01f || sR > e.length - 0.01f || sOut < 0f || sOut > e.length) { SpTieWhy[1]++; continue; } if (JunctionMeasures.Fits.ContainsKey(e.index)) { SpTieWhy[2]++; continue; }
                var t = e.TangentAt(sR); var l = LineModel.LineNormal(e, sR); var p0 = e.PointAt(sR);   // (the ribbon's own place, not the axis the patch's half was moved to: SpP)
                var lay = LineModel.LayoutOf(e); SpRibbonLines(e, sR, spTie); LineModel.Extents(e, sR, out float eM, out float eP);
                // where two halves run close the ribbon's edge is held in, and its edge line with it (DrawnLines): North Tryon (e11715) drew its yellow line 0.33 m beside the junction's
                float cutP = EasedCut(map, trims, e, sR, 1), cutM = EasedCut(map, trims, e, sR, -1); if (cutP > 0.01f || cutM > 0.01f) for (int i = 0; i < spTie.Count; i++) { var x = spTie[i]; byte kd = lay.kind[x.k]; float lat = x.lat; if (kd == LineModel.KEdgeP && cutP > 0.01f) lat = eP - cutP - e.shl - RoadProfiles.PaintHalfM; else if (kd == LineModel.KEdgeM && cutM > 0.01f) lat = -eM + cutM + e.shr + RoadProfiles.PaintHalfM; else continue; if (e.plan != null) lat = kd == LineModel.KEdgeM ? Mathf.Max(lat, x.lat) : Mathf.Min(lat, x.lat); spTie[i] = new LineModel.LineAt { k = x.k, lat = lat }; }
                for (int col = 0; col < 2; col++)
                {
                    road.Clear(); foreach (var x in spTie) if ((YcIsYellow(e, x.k) ? 1 : 0) == col && !SpLineOff(e, x.k, sOut) && RaRibbonPaints(e, x.k)) road.Add((x.lat, col)); if (road.Count == 0) { SpTieWhy[3]++; continue; } road.Sort((a, b) => a.lat.CompareTo(b.lat));
                    ends.Clear();
                    foreach (var st in throughStrips)
                    {
                        if (st.half >= 0.99f || st.half > 0.15f || st.c.Count < 2) continue; bool near = false;
                        for (int q = 0; q < 2; q++)
                        {
                            int i = q == 0 ? 0 : st.c.Count - 1, j = q == 0 ? 1 : i - 1; var d = st.c[i] + o - p0; if (Mathf.Abs(Vector2.Dot(d, t)) > 0.3f || near) continue; float lat = Vector2.Dot(d, l); if (lat > eP + 0.4f || lat < -eM - 0.4f) continue;
                            var dir = (st.c[j] - st.c[i]).normalized; if (Mathf.Abs(Vector2.Dot(dir, t)) < 0.9f || SpStripColour(map, st) != col) continue; near = true; ends.Add(new TieEnd { st = st, first = q == 0, lat = lat, col = col });
                        }
                    }
                    if (ends.Count == 0) { SpTieWhy[4]++; continue; } SpTieWhy[5]++; ends.Sort((a, b) => a.lat.CompareTo(b.lat));
                    // as many as there are: in their order; else each line's nearest, where both agree
                    for (int i = 0; i < ends.Count; i++)
                    {
                        int j = -1; if (ends.Count == road.Count) j = i; else { float bd = 9f; for (int q = 0; q < road.Count; q++) { float d = Mathf.Abs(road[q].lat - ends[i].lat); if (d < bd) { bd = d; j = q; } } for (int q = 0; q < ends.Count; q++) if (q != i && Mathf.Abs(road[j].lat - ends[q].lat) < bd - 1e-4f) { j = -1; break; } }
                        if (j < 0) { SpTieWhy[6]++; continue; } float gap = road[j].lat - ends[i].lat; SpTieWhy[Mathf.Abs(gap) < 0.02f ? 7 : Mathf.Abs(gap) > 0.75f ? 8 : 9]++; if (Mathf.Abs(gap) < 0.02f || Mathf.Abs(gap) > 0.75f) continue;
                        SpTieTell?.Add(string.Format(System.Globalization.CultureInfo.InvariantCulture, "{0}\t{1:0.0}\t{2:0.0}\te{3}\t{4}\t{5:0.00}\t{6}", js.ownerNode, (p0 + l * road[j].lat).x, (p0 + l * road[j].lat).y, e.index, col == 1 ? "yellow" : "white", gap, e.name));
                        SpTieBend(ends[i].st, ends[i].first, l * gap, Mathf.Clamp(Mathf.Abs(gap) * 25f, 3f, 12f)); SpTied++;
                    }
                }
            }
        }
        /// <summary>One end of a strip moves by m, the rest eases back within reach.</summary>
        static void SpTieBend(ThroughStrip st, bool first, Vector2 m, float reach)
        {
            if (st.paint.Count > st.c.Count - 1) st.paint.RemoveRange(st.c.Count - 1, st.paint.Count - st.c.Count + 1); if (!first) { st.c.Reverse(); st.n.Reverse(); st.v.Reverse(); st.paint.Reverse(); }
            float total = 0f; for (int i = 0; i + 1 < st.c.Count; i++) total += (st.c[i + 1] - st.c[i]).magnitude; reach = Mathf.Min(reach, total * 0.9f);
            // points close enough together to bend
            float at = 0f; for (int i = 0; i + 1 < st.c.Count && at < reach; i++) { float len = (st.c[i + 1] - st.c[i]).magnitude; int k = Mathf.FloorToInt(len / 1.05f); if (k > 0) { var a = st.c[i]; var b = st.c[i + 1]; var na = st.n[i]; var nb = st.n[i + 1]; float va = st.v[i], vb = st.v[i + 1]; bool p = i < st.paint.Count && st.paint[i]; int put = Mathf.Min(k, Mathf.CeilToInt((reach - at) / (len / (k + 1)))); for (int q = 1; q <= put; q++) { float f = q / (float)(k + 1); st.c.Insert(i + q, Vector2.Lerp(a, b, f)); st.n.Insert(i + q, Vector2.Lerp(na, nb, f).normalized); st.v.Insert(i + q, Mathf.Lerp(va, vb, f)); st.paint.Insert(i, p); } i += put; } at += len; }
            var old = st.c.ToArray(); float run = 0f; for (int i = 0; i < st.c.Count && run < reach; i++) { if (i > 0) run += (old[i] - old[i - 1]).magnitude; float x = Mathf.Clamp01(run / reach); st.c[i] = old[i] + m * (1f - x * x * (3f - 2f * x)); }
            for (int i = 0; i < st.c.Count; i++) { if ((st.c[i] - old[i]).sqrMagnitude < 1e-8f && i > 0) break; var d = st.c[Mathf.Min(i + 1, st.c.Count - 1)] - st.c[Mathf.Max(i - 1, 0)]; if (d.sqrMagnitude < 1e-8f) continue; d.Normalize(); var g = new Vector2(-d.y, d.x); st.n[i] = Vector2.Dot(g, st.n[i]) < 0f ? -g : g; st.x0 = Mathf.Min(st.x0, st.c[i].x - st.half); st.x1 = Mathf.Max(st.x1, st.c[i].x + st.half); st.z0 = Mathf.Min(st.z0, st.c[i].y - st.half); st.z1 = Mathf.Max(st.z1, st.c[i].y + st.half); }
            if (!first) { st.c.Reverse(); st.n.Reverse(); st.v.Reverse(); st.paint.Reverse(); }
        }

        // ------------------------------------------------------------------ 4. a gore over a patch
        public static int SpGoreLess;
        /// <summary>Is there a surveyed junction's pavement at the place (any junction: a gore's node need not be its own)?</summary>
        static bool SpOnPatch(Vector2 w)
        {
            foreach (var b in JunctionSurfaces.All)
            {
                if (!b.survey || !b.Solved) continue; var p = w - b.origin; if (p.x < b.min.x || p.x > b.max.x || p.y < b.min.y || p.y > b.max.y || !JunctionOutline.InPoly(b.res.outline, p)) continue;
                bool hole = false; foreach (var h in b.res.holes) if (JunctionOutline.InPoly(h, p)) { hole = true; break; } if (!hole) return true;
            }
            return false;
        }
        /// <summary>A gore strip's corner on a surveyed junction's pavement goes 2.5 cm under it: what is left of the strip beyond the junction still joins on. Beside a junction's plain fan (within 8 m of its edge) 3 cm: the fan sags between its arms, and a shard of the gore stood 8 mm out of it (University City Boulevard at Shopping Center Drive, n11023).</summary>
        static Vector3 SpGoreSink(Vector3 origin, Vector3 v, float lower) { v.y -= SurveyPatchOn && SpOnPatch(new Vector2(v.x + origin.x, v.z + origin.z)) ? 0.025f : lower; return v; }
        /// <summary>Does a gore strip's quad lie wholly on a surveyed junction's pavement?</summary>
        static bool SpGoreUnder(Vector3 origin, Vector3 a, Vector3 b, Vector3 c, Vector3 d)
        {
            if (!LineModel.GorePatchOn || !SurveyPatchOn) return false; var m = (a + b + c + d) * 0.25f; foreach (var v in new[] { a, b, c, d }) { var w = Vector3.Lerp(v, m, 0.08f); if (!SpOnPatch(new Vector2(w.x + origin.x, w.z + origin.z))) return false; }
            SpGoreLess++; return true;
        }
        static readonly Dictionary<int, (Vector2[] was, Vector2[] now)> leTaperQuads = new Dictionary<int, (Vector2[], Vector2[])>();
        /// <summary>
        /// A DRIVEWAY'S CONCRETE GOES WITH THE SPLIT'S TAPER (12-25). The corridor of a derived lot entrance (LotEntCorridor) is worked out at load, from the edges before the tapers, and ends at the
        /// lot; the lot keeps off the road by its strip, so where the road was made wider the lot stepped back and grass lay between it and the walk (n12856). There the corridor's far end, and the strip along the lot's own edge (LeThroat), move out
        /// by the taper's width. The surveyed mouths do the same in SurveyDrive (n12593).
        /// </summary>
        static void LotEntFollowTaper(CityMap map)
        {
            foreach (var kv in leTaperQuads) if (kv.Key < lotEntQuads.Count && ReferenceEquals(lotEntQuads[kv.Key], kv.Value.now)) lotEntQuads[kv.Key] = kv.Value.was;
            bool had = leTaperQuads.Count > 0; leTaperQuads.Clear();
            if ((LineModel.SplitTaperOn || LineModel.BeWidened > 0) && LotsOn && LotEntOn && lotEntMapFor == map)
            {
                var segs = new HashSet<int>();
                for (int i = 0; i < lotEntQuads.Count; i++)
                {
                    bool throat = lotEntThroatQuads.Contains(i); var Q = lotEntQuads[i]; if (Q == null || Q.Length != 4) continue; Vector2 m = (Q[0] + Q[1]) * 0.5f, n = ((Q[2] + Q[3]) * 0.5f - m).normalized; if (throat) n = -n; float most = 0f;   // n: from the road to the lot (a throat's quad runs from the lot to the road)
                    segs.Clear(); map.EdgeSegsInRect(m - Vector2.one * 20f, m + Vector2.one * 20f, segs);
                    foreach (int packed in segs)
                    {
                        var e = map.edges[packed >> 12]; int si = packed & 0xFFF; if (si + 1 >= e.pts.Length) continue; Vector2 a = e.pts[si], ab = e.pts[si + 1] - a; float u = Mathf.Clamp01(Vector2.Dot(m - a, ab) / Mathf.Max(1e-6f, ab.sqrMagnitude));
                        float s = Mathf.Lerp(e.s[si], e.s[si + 1], u); int side = Vector2.Dot(LineModel.SectionLeft(e, s), n) > 0f ? 1 : -1; float w = LineModel.SplitTaperAt(e, s, side); if (w < 0.02f) continue;
                        // the corridor begins at this road's edge as it was (its eases came after it: a lane either way)
                        LineModel.Extents(e, s, out float mi, out float pl); var foot = e.PointAt(s) + LineModel.SectionLeft(e, s) * side * ((side > 0 ? pl : mi) - w);
                        var of = foot - m; float outBy = Vector2.Dot(of, n), along = Mathf.Abs(of.x * n.y - of.y * n.x);
                        if (along < 4f && outBy > (throat ? -9f : -4f) && outBy < (throat ? 4f : 9f) && Mathf.Abs(Vector2.Dot(LineModel.SectionLeft(e, s), n)) > 0.8f) most = Mathf.Max(most, w);   // (a half begins shifted up to 5.5 m out)
                    }
                    if (most <= 0f) continue; var N = throat ? new[] { Q[0] + n * most, Q[1] + n * most, Q[2], Q[3] } : new[] { Q[0], Q[1], Q[2] + n * most, Q[3] + n * most }; leTaperQuads[i] = (Q, N); lotEntQuads[i] = N;
                }
            }
            if (had || leTaperQuads.Count > 0) lotMapFor = null;   // the lots' tile index is made again with them
            if (leTaperQuads.Count > 0) Debug.Log($"[City] LANES 143: the concrete of {leTaperQuads.Count} lot entrances reaches out to the lot again beside a split's taper");
        }
    }
}
