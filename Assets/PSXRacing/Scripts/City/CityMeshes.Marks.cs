using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.City
{
    /// <summary>
    /// LANE-USE PAINT (roads pass L6, 2026-10-03; plan A8 + owner Q5 (b)/(c);
    /// Docs/CHARLOTTE.md "L6").
    ///
    /// Every mark here is CUT INTO the ribbon (critic C5): the span it lies on
    /// is drawn as columns and the mark is one of them, coplanar with the
    /// pavement around it, in the road's own slot and from the texture's own
    /// solid-white texels. No lift, no decal, no new draw call.
    ///
    ///   AUX DW     a merge zone's aux lane (L5) gets the wide dotted white
    ///              lane line (0.20 m, 3 ft line / 9 ft gap) at the through
    ///              lanes' edge, from the nose N to where the taper starts
    ///              (MUTCD 3B.04: none through the taper).
    ///   GORE CH    the gore between N and the physical nose P (where the two
    ///              pavements are 4.5 m apart and the painted gore ends) is
    ///              bounded by two 0.20 m solid white channelizing lines that
    ///              meet at N: the host's edge line on that side, and the
    ///              ramp's inner lane edge - drawn on the HOST's ribbon while
    ///              it lies over the host's shoulder, on the ramp's own (its
    ///              inner edge line, white, no longer stood down by the clip)
    ///              once it is over its own. The ramp's yellow left edge
    ///              starts at P.
    ///   EXIT DROP  a style G diverge (OSM drops the lane at the exit node):
    ///              the line between the exit-only lane and the through lanes
    ///              is wide dotted for min(OSM's run, 805 m) before the node.
    ///   MOUTH      a branch clipped onto a mitred host at over 35 degrees: the
    ///              host's edge line stops across its mouth (+0.6 m each side).
    ///   LS         a lane line between a turn-only lane (turn:lanes, or a TAPR
    ///              left-turn bay) and a through lane is solid white.
    ///   ARROW/ONLY tier 1: a turn arrow and the word ONLY in each turn-only
    ///              lane before its junction; an exit-only lane gets them too.
    ///   YIELD      tier 1: a row of shark teeth where a link ends at a yield
    ///              (OSM give_way, or a link entering a street with no signal
    ///              or stop at more than 35 degrees).
    /// PSX_CITY_MARKS=0 draws L5's paint.
    /// </summary>
    public static partial class CityMeshes
    {
        public const byte MkOff = 0, MkLS = 1, MkCH = 2, MkDW = 3, MkAuxDW = 4, MkGoreCH = 5, MkGlyph = 6, MkYS = 7, MkAuxLS = 8;
        public static readonly string[] MarkNames = { "off", "LS", "CH", "DW", "aux DW", "gore CH", "glyph", "YS", "aux LS" };

        /// <summary>One mark on one edge over [s0, s1].
        ///   MkOff / MkLS / MkCH / MkDW  override the layout line k there
        ///   MkAuxDW   a line at the through lanes' edge on side (+1 plus)
        ///   MkGoreCH  a line at the ramp's inner lane edge: chain x =
        ///             c0 + (fromA ? s : L - s), lateral sideH * pd(x)
        ///   MkGlyph   convex polygons in (lat, s) (yellow: the yellow
        ///             line's texels - an obstruction approach's hatch)
        ///   MkYS      override layout line k there: solid yellow</summary>
        public sealed class PaintMark
        {
            public byte style; public int edge; public float s0, s1;
            public int k = -1, side;
            public float[] px, pd; public bool fromA; public float c0, xN, blend; public int sideH;
            public List<Vector2[]> pieces; public float[] bps; public float hdg;
            public int zone; public string what; public bool yellow;
            /// <summary>(LANES 145) MkGlyph: the painted line itself, map view; its pieces are moved onto it row by row (CityMeshes.ProfileLines.cs). Null: they lie by their laterals, as ever.</summary>
            public Vector2[] line;
            /// <summary>(road forks 12-05) MkAuxDW / MkAuxLS: the lanes the aux run carries (lane lines between them).</summary>
            public int lanes;
            /// <summary>(round A, 12-13/14) a MIRROR zone's aux mark: the trunk hands these lanes over, so they are full
            /// lanes all along its mirrored ease; their lines are counted from the OUTER edge line (the exit lanes' line
            /// to the through lanes too), and are drawn through the taper, where the trunk's own lines for them end.</summary>
            public bool mirror;
            /// <summary>(round A, 12-13/14) an OPEN zone's aux mark (the ramp brings more lanes than the aux lane carries and the
            /// edge line opens to them on a taper): the lane line starts where the outer lane has half its width.</summary>
            public bool open;
            /// <summary>(road forks 12-05) MkGoreCH: the gap between the ramp's lane edge and the host's edge line at N.</summary>
            public float gap0;
            /// <summary>(road-surface round 2) MkPick: the picked line; MkBand: an offset off the band's left edge.</summary>
            public JunctionMeasures.LineM pick; public float off;
        }

        public static bool MarksOn = System.Environment.GetEnvironmentVariable("PSX_CITY_MARKS") != "0";
        public static readonly Dictionary<int, List<PaintMark>> Marks = new Dictionary<int, List<PaintMark>>();
        static CityMap marksMap; static Trims marksTrims;

        /// <summary>The last build's tallies (the PAINT report's MARKS lines).</summary>
        public sealed class MarkTally
        {
            public int auxZones, auxMarks, goreZones, goreHostPieces, goreRampPieces, noGore, exitDrops, exitDropPieces, mouths, mouthsSkipped, mouthsDotted, mouthsDottedOut, mouthsDottedYellow,
                       lsLines, lsEdges, bays, groups, groupsSkipped, noseArrows, noseArrowsRefuge, noseSkipped, noseHatches, noseHatchBars, noseSolid, noseNoRoom, noseWhiteOnly, noseUnsteady, noseNoCentre, noseFlushTip, noseSolidFallback, ysDrawn, ysFallback, noseNonRefuge, arrowsL, arrowsR, yields, yieldsSkipped, yieldsTagged,
                       crosswalks, crosswalkBars, crosswalksSkipped, pocketLines, pocketArrows, pocketZoneLines,
                       noseBayOpen, noseSplit, noseSplitHatched, noseMeeting, twltlPairs, vSplit, auxLaneLines, slivers, goreBlunt;
            public float auxM, exitDropM, lsM, buildMs, pocketM; public string partsMs = "";
            /// <summary>(ramp forks 12-06) arrow + ONLY groups: approaches (edge &lt;&lt; 1 | direction) whose groups the
            /// rule took out (a link / freeway lane into a node of links and freeways only) and that keep them.</summary>
            public readonly HashSet<long> f2TurnDropped = new HashSet<long>(), f2TurnKept = new HashSet<long>(), f2ExitDropped = new HashSet<long>(), f2ExitKept = new HashSet<long>();
            public readonly HashSet<int> f2NodesDropped = new HashSet<int>(), f2NodesKept = new HashSet<int>();
            public int f2GroupsDropped;
            /// <summary>(DOT-3) turn and lane-use arrows laid per approach (edge &lt;&lt; 1 | toward b): the OFF | ON census.</summary>
            public readonly Dictionary<long, int> arrowsPerApp = new Dictionary<long, int>();
            /// <summary>Per zone (by id): the gore's P on the host chain and
            /// the ramp travel at N and P (0: no gore).</summary>
            public readonly Dictionary<int, (float xP, float tO, float tP)> gore = new Dictionary<int, (float, float, float)>();
            public readonly List<string> notes = new List<string>();
            /// <summary>Round 5: the nose lines forced solid yellow (edge << 8 | k), to match against the render-time keys.</summary>
            public readonly HashSet<long> noseYs = new HashSet<long>();
        }
        /// <summary>Round 5 (review r4 #7): set by the medians gate before it
        /// builds tiles - every (edge << 8 | k) whose forced-solid yellow span
        /// rendered solid, or fell back to the layout's line (null: not kept).</summary>
        public static HashSet<long> YsDrawnKeys, YsFallbackKeys;
        public static MarkTally MarkStats = new MarkTally();

        /// <summary>The marks of the map as these trims draw it (built once per
        /// trims, after the merge zones).</summary>
        public static void EnsureMarks(CityMap map, Trims t)
        {
            // (road-surface stage 1) the marks keep the CONTROL trim (stop lines, arrows and crosswalks stay where the
            // traffic stops), whichever trims the caller builds its ribbons on
            if (t != null && t.control != null) t = t.control;
            if (marksMap == map && marksTrims == t) return;
            marksMap = map; marksTrims = t;
            EnsureJcl(map);   // Five Points round 4: short links inside a junction complex
            EnsureStrips(map, t);   // round J (J3): a split signalised junction's inner roads
            Marks.Clear();
            MarkStats = new MarkTally(); TL = default; DotStripCrosswalksKept = 0; DotArrowsAlone = DotArrowsLost = DotLaneBarLines = 0; DotLaneBarM = 0f;
            if (!MarksOn || map == null || t == null) return;
            var sw = System.Diagnostics.Stopwatch.StartNew();
            foreach (var z in Zones) ZoneMarks(map, t, z);
            float t0 = (float)sw.Elapsed.TotalMilliseconds;
            MouthMarks(map, t);
            CrosswalkMarks(map, t);
            bool yc0 = LineModel.YellowCurveOn, yp0 = LineModel.PatchLinesOn, yNo = YcPlanless(map); if (yNo) LineModel.YellowCurveOn = LineModel.PatchLinesOn = false;   // (LANES 143) a player
            try { SplitLineMarks(map, t); } finally { LineModel.YellowCurveOn = yc0; LineModel.PatchLinesOn = yp0; }
            if (!yNo) { YcTurnLanes(map, t); YcDashUnder(map); }   // (ROADSALL) a divided road's end without a patch: the second yellow line runs on into its half
            BarLineEnds(map, t);   // (MEDIANS-1222) with the crosswalk plan on
            DotLanesToBar(map, t);   // DOT-1: every approach's lane lines solid into its bar
            LanePhaseLeads(map, t); YcDotsSeen(map);   // (LANES-13) and the departing lanes' first dash at the crosswalk
            float t1 = (float)sw.Elapsed.TotalMilliseconds;
            TurnMarks(map, t);
            if (JunctionFix.ThruOn) ThroughTurnMarks(map, t);   // round J2 fix: LEFT / RIGHT ONLY where a lane does not run on (CityMeshes.Through.cs)
            CentrePocketMarks(map, t);   // (LANES-8) CityMeshes.SurveyLanes.cs
            ExpressMarks(map, t);   // (LANES 145)
            StripTaperMarks(map); StripMarks(map, t);   // (LANES-144) CityMeshes.MidStrip.cs
            PaintedMedians(map, t);   // (LANES-5) CityMeshes.SurveyLanes.cs
            PocketMarks(map, t);
            MeasureMarks(map, t);   // (road-surface round 2) a measured edge's fitted and picked paint
            NoseReadMiddle = 0; NoseReadList.Clear(); NoseMarks(map, t);
            if (NoseReadMiddle > 0) Debug.Log($"[city] middle lanes read from photographs that keep clear of an island nose's hatching: {NoseReadMiddle}:{NoseReadList}");
            TwltlArrows(map, t);
            ReadPaintMarks(map, t);   // (LANES 145) lines and arrows off a photograph: CityMeshes.ReadPaint.cs
            ForkGoreMarks(map, t);   // (JUNCTION-1219 round 2) the painted gore at a split of two roads that are not ramps
            float t2 = (float)sw.Elapsed.TotalMilliseconds;
            YieldMarks(map, t);
            // round J (J3): a split junction's inner road is inside the box - no arrow, no lane-use line on it
            if (strip != null)
                for (int i = 0; i < strip.Length; i++)
                    if (strip[i] && Marks.TryGetValue(i, out var sl))
                    {
                        // DOT-1: a signal arm's crosswalk (and its lines' stop at the bar) stays - its stop bar stands behind it
                        if (DotMarksOn) { int k0 = sl.Count; sl.RemoveAll(m => m.what != "crosswalk"); StripMarksDropped += k0 - sl.Count; DotStripCrosswalksKept += sl.Count > 0 ? 1 : 0; if (sl.Count == 0) Marks.Remove(i); }
                        else { StripMarksDropped += sl.Count; Marks.Remove(i); }
                    }
            FanArrowMarks(map, t);   // (LANES-144) CityMeshes.FanArrows.cs
            ReadArrowsAhead(map, t);
            FreeYellow(map, t);   // (MEDIANS 145) CityMeshes.FreeYellow.cs: the yellow line where the photograph has it
            if (AppStripOn) AsCentreMarks(map, true);   // (MEDIANS-143) CityMeshes.ApproachStrip.cs
            OpWalks(map);   // CityMeshes.OnePaint.cs
            LsGather(map);   // (MEDIANS 145) CityMeshes.LineOnSheets.cs
            MarkStats.buildMs = (float)sw.Elapsed.TotalMilliseconds;
            MarkStats.partsMs = $"zones {t0:0} / mouths {t1 - t0:0} / turn-only {t2 - t1:0} / yields {MarkStats.buildMs - t2:0} ms";
            Debug.Log($"[City] lane-use paint (L6): {MarkStats.auxZones} aux lanes dotted ({MarkStats.auxM:0} m), {MarkStats.goreZones} gores white to their nose, " +
                      $"{MarkStats.exitDrops} exit-only drops ({MarkStats.exitDropM:0} m), {MarkStats.mouths} mouths, {MarkStats.lsLines} turn-only lines solid, " +
                      $"{MarkStats.groups} arrow+ONLY groups, {MarkStats.yields} yield lines, {MarkStats.crosswalks} crosswalks; {MarkStats.buildMs:0} ms");
        }

        public static List<PaintMark> MarksOf(int edge) => Marks.TryGetValue(edge, out var l) ? l : null;

        static void Note(string what) { if (MarkStats.notes.Count < 40) MarkStats.notes.Add(what); }

        /// <summary>(LANES 145) PSX_MARKLIST=id,id: the marks of these edges' turn lanes in the log (a look into the rule, no paint of its own).</summary>
        static readonly HashSet<int> MarkList = MarkListOf(System.Environment.GetEnvironmentVariable("PSX_MARKLIST"));
        static HashSet<int> MarkListOf(string t) { if (string.IsNullOrEmpty(t)) return null; var h = new HashSet<int>(); foreach (var w in t.Split(',')) if (int.TryParse(w, out int i)) h.Add(i); return h; }
        static void AddMark(PaintMark m)
        {
            if (m.s1 - m.s0 < 0.05f && m.style != MkGlyph) return;
            if (!Marks.TryGetValue(m.edge, out var l)) Marks[m.edge] = l = new List<PaintMark>(2);
            l.Add(m);
        }

        /// <summary>The style the marks give layout line k of an edge at s
        /// (255: none) - the builder's and the audit's one rule.</summary>
        public static byte OverrideAt(CityMap.Edge e, int k, float s)
        {
            var l = MarksOf(e.index);
            if (l == null) return 255;
            foreach (var m in l)
                if (m.k == k && (m.style <= MkDW || m.style == MkYS) && s >= m.s0 && s <= m.s1) return m.style;
            return 255;
        }

        static int LineOfKind(LineModel.Layout lay, byte kind)
        {
            for (int i = 0; i < lay.kind.Length; i++) if (lay.kind[i] == kind) return i;
            return -1;
        }

        // ================================================================
        //  Merge zones: the aux lane's DW, the gore's CH, the exit-only drop
        // ================================================================

        static void ZoneMarks(CityMap map, Trims t, MergeZone z)
        {
            // ---- AUX DW: over the aux lane's full width, N to the taper start
            bool any = false;
            // (the arterials pass) a link leaving a divided street's carriageway on its MEDIAN side - a
            // crossover, a left turn through the median - is fed by a LEFT-TURN LANE, not an exit lane:
            // its line is solid white and it carries a left arrow (Brookshire Blvd by N Crigler St)
            bool leftTurn = TurnPocketsOn && !z.merge && z.branch >= 0 && map.edges[z.branch].link;
            CityMap.Edge arrowE = null; float arrowS = 0f, arrowW = 0f, arrowLen = 0f;
            foreach (int ei in z.auxEdges)
            {
                var e = map.edges[ei];
                if (e.lmEase == null) continue;
                foreach (var q in e.lmEase)
                {
                    if (!q.aux || q.auxZone != z.id || q.auxXF >= q.auxD - 0.5f) continue;
                    float dLo = q.auxArm > 0 ? q.auxXF : -q.auxD, dHi = q.auxArm > 0 ? q.auxD : -q.auxXF;
                    bool mirror = MergeMirrorZone(z);
                    if (mirror && q.auxArm < 0) dHi = -q.auxXF + q.auxLt;   // (round A) through the mirrored taper
                    float a = q.fromA ? dLo - q.d0 : e.length - (dHi - q.d0);
                    float b = q.fromA ? dHi - q.d0 : e.length - (dLo - q.d0);
                    a = Mathf.Max(0f, a); b = Mathf.Min(e.length, b); PcTrim(ei, q.side > 0, ref a, ref b);
                    if (b - a < 0.3f) continue;
                    bool pocket = (leftTurn && q.side > 0 && PocketClass(map, e)) || (z.bay && BayMarksOn);
                    // (c7roads round 4, A3) a bay: an arrow every BayArrowEveryM back from its end, at least one
                    if (z.bay && BayMarksOn && q.side > 0)
                        for (float sa = b - 6f, n = 0; sa - ArrowH >= a + 2f && n < 6; sa -= BayArrowEveryM, n++)
                            if (PocketArrow(t, e, sa, Mathf.Min(q.auxW, PocketLaneM))) MarkStats.pocketArrows++;
                    AddMark(new PaintMark { style = pocket ? MkAuxLS : MkAuxDW, edge = ei, s0 = a, s1 = b, side = q.side, zone = z.id, lanes = MergeOpenLanes(z), mirror = mirror, open = MergeOpenLanes(z) != z.k });
                    MarkStats.auxMarks++; MarkStats.auxM += b - a; any = true;
                    if (pocket) { MarkStats.pocketZoneLines++; if (b - a > arrowLen) { arrowLen = b - a; arrowE = e; arrowS = b - 6f; arrowW = q.auxW; } }
                }
            }
            if (any) MarkStats.auxZones++;
            if (!(z.bay && BayMarksOn) && arrowE != null && arrowLen >= ArrowH + 8f && PocketArrow(t, arrowE, arrowS, Mathf.Min(arrowW, PocketLaneM))) MarkStats.pocketArrows++;
            // (c7roads round 4, A3) a bay ends at a stop line across its lane at the nose; no exit gore
            if (z.bay && BayMarksOn) { BayStopLine(map, z); return; }

            // ---- GORE CH: from N to the physical nose P
            var host = z.hostChain;
            var br = BuildChain(map, map.edges[z.branch], z.node, linkChain: true, GoreReach + 10f, host);
            float tO = -1f;
            for (int j = 0; j < br.seg.Count; j++)
            {
                if (br.seg[j].index != z.cutEdge) continue;
                float lo = Mathf.Min(br.sA[j], br.sB[j]), hi = Mathf.Max(br.sA[j], br.sB[j]);
                if (z.sCut < lo - 1e-3f || z.sCut > hi + 1e-3f) continue;
                tO = br.cum[j] + Mathf.Abs(z.sCut - br.sA[j]);
                break;
            }
            if (tO < 0f) { MarkStats.noGore++; return; }
            var px = new List<float>(64); var pd = new List<float>(64); var pt = new List<float>(64);
            float tP = -1f, xP = -1f;
            for (float tt = Mathf.Max(0f, tO - 4f); tt <= tO + GoreReach; tt += tt < tO + 20f ? 1f : 2f)
            {
                if (!GoreSample(host, br, tt, z.side, out float gap, out float x, out float dist)) { if (tt < tO) continue; break; }
                if (px.Count == 0 || x > px[px.Count - 1] + 1e-3f) { px.Add(x); pd.Add(dist); pt.Add(tt); }
                if (tt < tO) continue;
                if (gap > GoreMaxGap) break;
                tP = tt; xP = x;
            }
            if (tP < tO + 2f || xP < z.D + 1f) { MarkStats.noGore++; return; }
            MarkStats.gore[z.id] = (xP, tO, tP);
            var pxa = px.ToArray(); var pda = pd.ToArray();
            bool hostOk = false, rampOk = false;
            // (road forks 12-05) how far OUTSIDE the host's edge line the ramp's lane edge stands just past N: the gap
            // the gore's ramp-side line closes over its first metres so the two whites start at one point (GoreDrawn)
            float gap0 = 0f; bool blunt = false;
            if (LineModel.ForkLinesOn && z.HostAt(map, z.D + 0.05f, out var HN0, out float sN0, out int sideN0))
            {
                LineModel.LinesAt(HN0, sN0, markLines);
                var layN = LineModel.LayoutOf(HN0);
                byte wantN = sideN0 > 0 ? LineModel.KEdgeP : LineModel.KEdgeM;
                foreach (var l in markLines)
                    if (layN.kind[l.k] == wantN)
                    {
                        // up to half a metre (a shoulder's rounding) is closed; a ramp whose own lanes stand further
                        // off its host's at N keeps both lines where they are (an open V: counted, the zone's
                        // geometry is off there, not its paint)
                        float g = GoreInterp(pxa, pda, z.D + 0.05f) - sideN0 * l.lat;
                        if (g > 0.5f) { MarkStats.goreBlunt++; blunt = true; } else gap0 = Mathf.Max(0f, g);
                        break;
                    }
            }
            // (road forks 12-05, rule 1) WHERE THE RAMP-SIDE LINE LEAVES THE HOST'S PAVEMENT: xE1 its outer side reaches the
            // host's drawn edge, xE2 its inner side does. The host paints it up to xE2 and no further, with a section at
            // each (a mark's ends are sections), so the last span is the crossing itself: before, one long span held the
            // line inside at one section and outside at the other and drew it as a hairline along the pavement edge.
            float xE1 = float.MaxValue, xE2 = float.MaxValue;
            if (LineModel.ForkLinesOn && !blunt)
            {
                float Over(float x, float half)
                {
                    if (!z.HostAt(map, x, out var Hx, out float sx, out int sdx)) return -1f;
                    LineModel.Extents(Hx, sx, out float exM, out float exP);
                    return GoreInterp(pxa, pda, x) + half - (sdx > 0 ? exP : exM);
                }
                for (float x = z.D + 0.05f; x <= xP + 1e-3f; x += 0.5f)
                {
                    if (xE1 == float.MaxValue && Over(x, CHHalf) > 0f) xE1 = Mathf.Max(z.D + 0.05f, x - 0.25f);
                    if (Over(x, -CHHalf) > 0f) { xE2 = Mathf.Max(z.D + 0.05f, x - 0.25f); break; }
                }
            }
            // (road forks 12-05, follow-up, rule 6: each arm ONE line of constant width, no offset where the ramp's ribbon
            // takes it over) the closing of the gap at the nose is over by xE1, so the host's piece ends ON the ramp's own
            // line; and xT, where the two 0.2 m lines stop touching, is a section too: up to it the two columns share a
            // boundary all the way (their exact union), from it each is its full width - before, the first span that held
            // the point drew both arms tapering in width.
            float blendG = Mathf.Clamp(0.5f * (xP - z.D), 0.5f, 6f), xT = float.MaxValue;
            if (LineModel.ForkLinesOn && !blunt)
            {
                if (xE1 < float.MaxValue) blendG = Mathf.Min(blendG, Mathf.Max(0.3f, xE1 - z.D));
                float Sep(float x)
                {
                    if (!z.HostAt(map, x, out var Hx, out float sx, out int sdx)) return -1f;
                    LineModel.LinesAt(Hx, sx, markLines);
                    var layX = LineModel.LayoutOf(Hx);
                    byte wantX = sdx > 0 ? LineModel.KEdgeP : LineModel.KEdgeM;
                    foreach (var l in markLines)
                        if (layX.kind[l.k] == wantX)
                            return GoreInterp(pxa, pda, x) - gap0 * (1f - LineModel.Smooth((x - z.D) / Mathf.Max(0.1f, blendG))) - sdx * l.lat;
                    return -1f;
                }
                float xStop = Mathf.Min(xP, xE2 < float.MaxValue ? xE2 : xP);
                for (float x = z.D + 0.25f; x <= xStop + 1e-3f; x += 0.25f)
                {
                    if (Sep(x) < 2f * CHHalf) continue;
                    float lo = x - 0.25f, hi = x;
                    for (int it = 0; it < 6; it++) { float mid = 0.5f * (lo + hi); if (Sep(mid) >= 2f * CHHalf) hi = mid; else lo = mid; }
                    xT = hi;
                    break;
                }
            }
            // ... and the same two points as the ramp's own travel: its ribbon takes the line over between them (the
            // ramp's mark is cut there too, so its first span is not one long taper beside the host's line)
            float tX1 = float.NaN, tX2 = float.NaN;
            if (xE2 < float.MaxValue)
            {
                var pta = pt.ToArray();
                tX2 = GoreInterp(pxa, pta, xE2);
                tX1 = xE1 < float.MaxValue ? GoreInterp(pxa, pta, xE1) : tX2;
            }
            // the host pieces over [D, xP]: the edge line CH, the ramp's lane edge CH
            var done = new HashSet<int>();
            for (int j = 0; j < host.seg.Count; j++)
            {
                var H = host.seg[j];
                if (done.Contains(H.index)) continue;
                if (!host.PieceRange(H, out float p0, out float p1) || p1 <= z.D || p0 >= xP) continue;
                done.Add(H.index);
                // the piece's s <-> chain x (its first segment)
                int j0 = -1;
                for (int q = 0; q < host.seg.Count; q++) if (host.seg[q] == H) { j0 = q; break; }
                bool fromA = host.sB[j0] > host.sA[j0];
                float c0 = host.cum[j0] - (fromA ? host.sA[j0] : H.length - host.sA[j0]);
                float xa = Mathf.Max(z.D, p0), xb = Mathf.Min(xP, p1);
                float sa = fromA ? xa - c0 : H.length - (xa - c0), sb = fromA ? xb - c0 : H.length - (xb - c0);
                if (sa > sb) { float tmp = sa; sa = sb; sb = tmp; }
                sa = Mathf.Clamp(sa, 0f, H.length); sb = Mathf.Clamp(sb, 0f, H.length);
                if (!z.HostAt(map, 0.5f * (xa + xb), out var H2, out _, out int sideH) || H2 != H) continue;
                var lay = LineModel.LayoutOf(H);
                int k = LineOfKind(lay, sideH > 0 ? LineModel.KEdgeP : LineModel.KEdgeM);
                if (k < 0) continue;
                AddMark(new PaintMark { style = MkCH, edge = H.index, s0 = sa, s1 = sb, k = k, zone = z.id, what = "gore: host edge" });
                // (an open V: the ramp's own ribbon paints its inner edge line from its own place; no second copy here)
                if (!blunt)
                {
                    // marks to xT, to xE1 and to xE2 (this piece's share of each): their ends are sections
                    float blendM = blendG;
                    float xEnd = Mathf.Clamp(xE2, xa, xb), xMid = Mathf.Clamp(xE1, xa, xEnd), xTouch = Mathf.Clamp(xT, xa, xMid);
                    for (int part = 0; part < 3; part++)
                    {
                        float x0 = part == 0 ? xa : part == 1 ? xTouch : xMid, x1 = part == 0 ? xTouch : part == 1 ? xMid : xEnd;
                        if (x1 - x0 < 0.05f) continue;
                        float s0 = fromA ? x0 - c0 : H.length - (x0 - c0), s1 = fromA ? x1 - c0 : H.length - (x1 - c0);
                        if (s0 > s1) { float tmp = s0; s0 = s1; s1 = tmp; }
                        AddMark(new PaintMark { style = MkGoreCH, edge = H.index, s0 = Mathf.Clamp(s0, 0f, H.length), s1 = Mathf.Clamp(s1, 0f, H.length), px = pxa, pd = pda, fromA = fromA, c0 = c0, sideH = sideH, zone = z.id,
                                                xN = z.D, blend = blendM, gap0 = gap0, what = "gore: ramp lane edge" });
                    }
                }
                MarkStats.goreHostPieces++; hostOk = true;
            }
            // the ramp pieces over [tO, tP]: their inner edge line white
            done.Clear();
            for (int j = 0; j < br.seg.Count; j++)
            {
                var E = br.seg[j];
                if (done.Contains(E.index)) continue;
                if (!br.PieceRange(E, out float b0, out float b1) || b1 <= tO || b0 >= tP) continue;
                done.Add(E.index);
                float ta = Mathf.Max(tO, b0), tb = Mathf.Min(tP, b1);
                if (!br.Walk(0.5f * (ta + tb), out var Em, out float sEm, out var pm, out _)) continue;
                if (Em != E) continue;
                host.Project(pm, out _, out _, out _, out var dirM);
                var rM = new Vector2(-dirM.y, dirM.x);
                var tE = E.TangentAt(sEm);
                int innerE = Vector2.Dot(new Vector2(-tE.y, tE.x), rM) * z.side < 0f ? 1 : -1;
                var lay = LineModel.LayoutOf(E);
                int k = LineOfKind(lay, innerE > 0 ? LineModel.KEdgeP : LineModel.KEdgeM);
                if (k < 0) continue;
                float sa = ChainS(br, E, ta), sb = ChainS(br, E, tb);
                if (float.IsNaN(sa) || float.IsNaN(sb)) continue;
                if (sa > sb) { float tmp = sa; sa = sb; sb = tmp; }
                if (!float.IsNaN(tX2))
                {
                    // the same mark in up to three pieces: to where the line reaches this ribbon, across, and on
                    float c1 = Mathf.Clamp(tX1, ta, tb), c2 = Mathf.Clamp(tX2, ta, tb);
                    for (int part = 0; part < 3; part++)
                    {
                        float u0 = part == 0 ? ta : part == 1 ? c1 : c2, u1 = part == 0 ? c1 : part == 1 ? c2 : tb;
                        if (u1 - u0 < 0.05f) continue;
                        float q0 = ChainS(br, E, u0), q1 = ChainS(br, E, u1);
                        if (float.IsNaN(q0) || float.IsNaN(q1)) continue;
                        if (q0 > q1) { float tmp = q0; q0 = q1; q1 = tmp; }
                        AddMark(new PaintMark { style = MkCH, edge = E.index, s0 = q0, s1 = q1, k = k, zone = z.id, what = "gore: ramp inner edge" });
                    }
                }
                else
                AddMark(new PaintMark { style = MkCH, edge = E.index, s0 = sa, s1 = sb, k = k, zone = z.id, what = "gore: ramp inner edge" });
                MarkStats.goreRampPieces++; rampOk = true;
            }
            if (hostOk && rampOk) MarkStats.goreZones++; else MarkStats.noGore++;

            // ---- EXIT DROP: a style G diverge's exit-only lane, DW back from the node
            if (z.style == 'G' && !z.merge) ExitDropMarks(map, t, z);
        }

        /// <summary>A chain arc on one of its pieces as that piece's own s
        /// (NaN: the piece does not hold it).</summary>
        static float ChainS(Chain ch, CityMap.Edge E, float t)
        {
            for (int j = 0; j < ch.seg.Count; j++)
            {
                if (ch.seg[j] != E || t < ch.cum[j] - 1e-3f || t > ch.cum[j + 1] + 1e-3f) continue;
                float dir = ch.sB[j] >= ch.sA[j] ? 1f : -1f;
                return Mathf.Clamp(ch.sA[j] + dir * (t - ch.cum[j]), 0f, E.length);
            }
            return float.NaN;
        }

        /// <summary>The ramp at travel tt beside its host: the pavement gap,
        /// and its inner edge line's centre as host-chain x and distance off
        /// the host's line toward the zone side.</summary>
        static bool GoreSample(Chain host, Chain br, float tt, int side, out float gap, out float x, out float dist)
        {
            gap = 0f; x = 0f; dist = 0f;
            if (!br.Walk(tt, out var E, out float sE, out var p, out var dirL)) return false;
            host.Project(p, out var H, out float sM, out var q, out var dirM, out bool atEnd, out _);
            if (atEnd) return false;
            var rM = new Vector2(-dirM.y, dirM.x);
            float off = Vector2.Dot(p - q, rM);
            if (Mathf.Abs(off) > 0.4f && (off >= 0f ? 1 : -1) != side) return false;
            var rL = new Vector2(-dirL.y, dirL.x);
            float lSign = Vector2.Dot(rL, rM) >= 0f ? -side : side;
            float inExt = ExtToward(E, sE, rL, lSign), inSh = ShoulderToward(E, sE, rL, lSign);
            var inLane = p + rL * (lSign * Mathf.Max(0f, inExt - inSh));
            var lineC = inLane - rL * (lSign * RoadProfiles.PaintHalfM);
            if (LineModel.ForkLinesOn)
            {
                // (road forks 12-05, rule 1) THE RAMP'S OWN INNER EDGE LINE as its ribbon paints it (the model's line:
                // its offset, shift and eases), not the edge rebuilt from the pavement's extents - where the pavement
                // carries a widening the lanes never see, the rebuilt edge ran metres beside the ramp's real line
                var tE = E.TangentAt(sE);
                var leftE = new Vector2(-tE.y, tE.x);
                bool innerPlus = (Vector2.Dot(leftE, rL) >= 0f) == (lSign > 0f);
                LineModel.LinesAt(E, sE, goreLines);
                var layE = LineModel.LayoutOf(E);
                byte wantE = innerPlus ? LineModel.KEdgeP : LineModel.KEdgeM;
                foreach (var l in goreLines)
                    if (layE.kind[l.k] == wantE) { lineC = p + leftE * l.lat; break; }
            }
            float hExt = HostEdgeNoAux(H, sM, rM, side, out float hSh);
            float g = Vector2.Dot(inLane - q, rM) * side - (hExt - hSh);
            gap = g - inSh - hSh;
            host.Project(lineC, out _, out _, out var q2, out var d2, out bool atEnd2, out x);
            if (atEnd2) return false;
            dist = Vector2.Dot(lineC - q2, new Vector2(-d2.y, d2.x)) * side;
            return true;
        }

        /// <summary>The ramp's lane edge line in the host's frame at s.</summary>
        static float GoreLat(PaintMark m, CityMap.Edge e, float s)
        {
            float x = m.c0 + (m.fromA ? s : e.length - s);
            return m.sideH * GoreInterp(m.px, m.pd, x);
        }

        /// <summary>The ramp's lane edge line off the host's line (toward the zone side) at host-chain x.</summary>
        static float GoreInterp(float[] px, float[] pd, float x)
        {
            if (x <= px[0]) return pd[0];
            if (x >= px[px.Length - 1]) return pd[pd.Length - 1];
            int lo = 0, hi = px.Length - 1;
            while (hi - lo > 1) { int mid = (lo + hi) >> 1; if (px[mid] <= x) lo = mid; else hi = mid; }
            float f = (x - px[lo]) / Mathf.Max(1e-4f, px[hi] - px[lo]);
            return Mathf.Lerp(pd[lo], pd[hi], f);
        }

        /// <summary>The gore's ramp-side line as drawn, from the host's edge line
        /// at the same s: never inside the through lanes (where N was nudged
        /// toward the node the ramp's lane edge still lies a little inside),
        /// and eased onto the host's line over the first metres past N, so the
        /// two white lines always meet at N (the lane-edge offsets of the two
        /// roads differ by a shoulder's rounding at a few gores).</summary>
        static float GoreDrawn(PaintMark m, CityMap.Edge e, float s, float hostLat)
        {
            float lat = GoreLat(m, e, s);
            float x = m.c0 + (m.fromA ? s : e.length - s);
            float f = LineModel.Smooth((x - m.xN) / Mathf.Max(0.1f, m.blend));
            if (LineModel.ForkLinesOn)
            {
                // (road forks 12-05, rules 1 / 2) THE RAMP'S OWN LANE EDGE, where its own ribbon paints it too once it
                // is over its own pavement: one line, not the eased copy beside the real one (the owner's "line on
                // top of a line" out of the wedge). Only a real gap at N is closed over the first metres; the line is
                // never inside the host's.
                lat -= m.sideH * m.gap0 * (1f - f);
                return m.sideH > 0 ? Mathf.Max(lat, hostLat) : Mathf.Min(lat, hostLat);
            }
            lat = m.sideH > 0 ? Mathf.Max(lat, hostLat) : Mathf.Min(lat, hostLat);
            return Mathf.Lerp(hostLat, lat, f);
        }

        static readonly List<LineModel.LineAt> markLines = new List<LineModel.LineAt>(16), goreLines = new List<LineModel.LineAt>(16);

        /// <summary>The through lanes' edge on a side at s: the edge line where
        /// it would be with no aux lane (NaN: none).</summary>
        static float AuxThroughLat(CityMap.Edge e, float s, int side)
        {
            LineModel.LinesAt(e, s, markLines);
            var lay = LineModel.LayoutOf(e);
            byte want = side > 0 ? LineModel.KEdgeP : LineModel.KEdgeM;
            foreach (var l in markLines)
                if (lay.kind[l.k] == want) return l.lat - side * LineModel.AuxLineShift(e, s, side);
            return float.NaN;
        }

        /// <summary>A style G diverge: the k lanes OSM drops at the node are
        /// exit-only upstream of it - their line to the through lanes DW over
        /// min(OSM's run, 805 m); an arrow and ONLY in the exit lane.</summary>
        static void ExitDropMarks(CityMap map, Trims t, MergeZone z)
        {
            float run = Mathf.Min(805f, ZoneDataAux(map, t, z));
            if (run < 5f) { Note($"exit drop n{z.node}: OSM's lane runs {run:0.0} m"); return; }
            var near = new List<int>(8);
            var ch = MitredChain(map, t, map.edges[z.other], z.node, run + 2f, near);
            var d0 = OutDir(map.edges[z.other], z.node);
            int sideC = Vector2.Dot(new Vector2(-d0.y, d0.x), z.nZ) >= 0f ? 1 : -1;
            bool any = false, arrow = false;
            for (int i = 0; i < ch.edges.Count; i++)
            {
                var P = ch.edges[i];
                if (!ch.PieceRange(P, out float c0, out float c1) || c0 >= run) break;

                var dP = OutDir(P, near[i]);
                var nP = new Vector2(-dP.y, dP.x) * sideC;
                float sMid = P.length * 0.5f;
                var tP = P.TangentAt(sMid);
                int sideP = Vector2.Dot(new Vector2(-tP.y, tP.x), nP) >= 0f ? 1 : -1;
                var lay = LineModel.LayoutOf(P);
                var whites = new List<int>(6);
                float ymid = float.NaN;
                if (!P.oneway)
                {
                    float ylo = float.MaxValue, yhi = float.MinValue;
                    for (int k = 0; k < lay.m.Length; k++)
                        if (lay.kind[k] == LineModel.KYellow || lay.kind[k] == LineModel.KYellowDash) { ylo = Mathf.Min(ylo, lay.m[k]); yhi = Mathf.Max(yhi, lay.m[k]); }
                    if (ylo > yhi) { Note($"exit drop n{z.node}: e{P.index} two-way with no centre line"); break; }
                    ymid = 0.5f * (ylo + yhi);
                }
                // m < ymid is the plus side of the centre
                for (int k = 0; k < lay.m.Length; k++)
                    if (lay.kind[k] == LineModel.KWhiteDash && (P.oneway || (lay.m[k] < ymid) == (sideP > 0))) whites.Add(k);
                if (sideP > 0) whites.Sort((a, b) => lay.m[a].CompareTo(lay.m[b])); else whites.Sort((a, b) => lay.m[b].CompareTo(lay.m[a]));
                if (whites.Count < z.k) { Note($"exit drop n{z.node}: e{P.index} has {whites.Count} lane lines for k {z.k}"); break; }
                int kl = whites[z.k - 1];
                bool fromNode = P.a == near[i];
                float xa = 0f, xb = Mathf.Min(run, c1) - c0;
                float sa = fromNode ? xa : P.length - xb, sb = fromNode ? xb : P.length - xa;
                AddMark(new PaintMark { style = MkDW, edge = P.index, s0 = Mathf.Max(0f, sa), s1 = Mathf.Min(P.length, sb), k = kl, zone = z.id, what = "exit-only drop" });
                MarkStats.exitDropPieces++; MarkStats.exitDropM += sb - sa; any = true;
                // tier 1 (Q5 b): an arrow and ONLY in the exit lane, the group ending
                // 30 m before the node, elongated for the freeway (MUTCD 3B.20)
                if (!arrow && P.oneway && c1 >= 30f + 26f)
                {
                    float xRef = 30f - c0;   // on this piece, from its near end
                    if (xRef >= 0f && xRef < P.length)
                    {
                        float sRef = fromNode ? xRef : P.length - xRef;
                        // travel on P runs TOWARD the node on a diverge's other arm
                        // (a one-way's points run in its travel, toward the node here)
                        int n = RoadProfiles.All[P.profile].lanes;
                        int lane = sideP > 0 ? 0 : n - 1;    // the outermost lane on the zone side (lane 0 at plus)
                        int turn = sideP > 0 ? -1 : 1;       // plus is the left of travel
                        // elongated (x2) on a freeway-like road (MUTCD 3B.20), standard on a street
                        float sy = P.link || P.cls >= 5 || P.cls == 4 ? 2.0f : 1.0f;
                        // (forks2) an exit-only lane of a link or freeway into a node of links and freeways only turns
                        // nowhere: no turn arrow, no ONLY (MUTCD 3B.20 / 2E); the dotted exit-only line stays
                        if (P.b == near[i] && n >= 2 && LineModel.Forks2On && FreewayOnlyNode(map, t, z.node))
                        { MarkStats.f2ExitDropped.Add(((long)P.index << 1) | 1L); MarkStats.f2NodesDropped.Add(z.node); MarkStats.f2GroupsDropped++; arrow = true; }
                        else if (P.b == near[i] && n >= 2 && Group(map, t, P, sRef, true, LaneLatOneWay(P, lane), turn, sy, "exit-only"))
                        { arrow = true; MarkStats.f2ExitKept.Add(((long)P.index << 1) | 1L); MarkStats.f2NodesKept.Add(z.node); }
                    }
                }
            }
            if (any) MarkStats.exitDrops++;
        }

        static float PlusOf(CityMap.Edge e) => e.lmPlus != 0f || e.lmMinus != 0f ? e.lmPlus : e.width * 0.5f;

        /// <summary>A one-way's lane i (0 at the plus edge) centre, lateral.</summary>
        static float LaneLatOneWay(CityMap.Edge e, int i)
        {
            var pr = RoadProfiles.All[e.profile];
            return PlusOf(e) - (pr.shl + (i + 0.5f) * RoadProfiles.LaneM);
        }

        // ================================================================
        //  Mouths: the host's edge line stops across a branch over 35 deg
        // ================================================================

        /// <summary>PSX_CITY_MOUTH_DOTS=0: a branch joining at 35 degrees or
        /// less keeps the host's solid edge line across its mouth (before).</summary>
        public static bool MouthDotsOn = System.Environment.GetEnvironmentVariable("PSX_CITY_MOUTH_DOTS") != "0";
        /// <summary>The longest dotted extension one shallow mouth gets.</summary>
        const float MouthDotsMaxM = 60f;

        /// <summary>
        /// MOUTHS. A branch clipped onto a mitred host at over 35 degrees: the
        /// host's edge line stops across its mouth. At 35 degrees or less (a
        /// slip lane merging: Five Points' Trade-to-W-5th slip at 20 degrees,
        /// 2026-11-03; owner: "a driver cannot merge through a solid line ...
        /// roads that intersect should meet at dashed line") the edge line runs
        /// on across the mouth as a wide DOTTED extension (MUTCD 3B.09's dotted
        /// line extension through a merge or diverge), no longer solid. A merge
        /// zone's own aux-lane marks are left as they are.
        /// </summary>
        static void MouthMarks(CityMap map, Trims t)
        {
            float cos35 = Mathf.Cos(35f * Mathf.Deg2Rad), cos5 = Mathf.Cos(5f * Mathf.Deg2Rad);
            foreach (var L in map.edges)
            {
                if (L.a == L.b) continue;
                for (int end = 0; end < 2; end++)
                {
                    int node = end == 0 ? L.a : L.b;
                    int hi = t.BranchAt(L, node);
                    if (hi < 0 || !t.mitre[node]) continue;
                    if (ZoneAt(L.index, node) != null) continue;
                    var M = map.edges[hi];
                    var dB = OutDir(L, node); var dM = OutDir(M, node);
                    float c = Vector2.Dot(dB, dM);
                    bool shallow = c >= cos35;
                    if (shallow && (!MouthDotsOn || c >= cos5)) continue;
                    // (ROADSALL) one road comes in, the other leaves: the two halves of a divided road at its end (n2236), nobody merges there
                    if (shallow && SpSplitOn && SurveyPatchOn && L.oneway && M.oneway && (L.a == node) != (M.a == node)) { SpSplitMouths++; continue; }
                    // round 4: dotted mouths are proven at Five Points' slip
                    // (n13203 / n13204) only; elsewhere a shallow join keeps the
                    // host's line as before (counted: PSX_CITY_R23_SCOPE=all
                    // draws them city-wide for an audit)
                    // (road forks 12-05, rule 2 / owner 11-03 "a driver cannot merge through a solid line") with the fork
                    // lines on, every shallow mouth in the city: the host's edge line is dotted across it and solid
                    // again from where the branch's inner edge leaves it (the gore point)
                    if (shallow && !InR23Scope(map.nodes[node])) { MarkStats.mouthsDottedOut++; if (!LineModel.ForkLinesOn) continue; }
                    var lay = LineModel.LayoutOf(M);
                    float sN = M.a == node ? 0f : M.length;
                    var nM = LineModel.SectionLeft(M, sN);
                    int sigma = Vector2.Dot(dB, nM) >= 0f ? 1 : -1;
                    int k = LineOfKind(lay, sigma > 0 ? LineModel.KEdgeP : LineModel.KEdgeM);
                    if (k < 0) { MarkStats.mouthsSkipped++; continue; }
                    LineModel.Extents(M, sN, out float eM, out float eP);
                    float E = sigma > 0 ? eP : eM;
                    float w = L.HalfMax;
                    // in the node's frame: x along M's outward direction, y toward the branch
                    var yAx = new Vector2(-dM.y, dM.x);
                    if (Vector2.Dot(yAx, dB) < 0f) yAx = -yAx;
                    float cs = Vector2.Dot(dB, dM), sn = Mathf.Max(0.05f, Vector2.Dot(dB, yAx));
                    float x0 = float.MaxValue, x1 = float.MinValue;
                    for (int sg = -1; sg <= 1; sg += 2)
                    {
                        float tt = (E - sg * w * cs) / sn;
                        float xx = tt * cs - sg * w * sn;
                        x0 = Mathf.Min(x0, xx); x1 = Mathf.Max(x1, xx);
                    }
                    x0 = Mathf.Max(0f, x0 - 0.6f); x1 = Mathf.Min(M.length, x1 + 0.6f);
                    if (shallow) x1 = Mathf.Min(x1, x0 + MouthDotsMaxM);
                    if (x1 - x0 < 0.3f) { MarkStats.mouthsSkipped++; continue; }
                    float s0 = M.a == node ? x0 : M.length - x1, s1 = M.a == node ? x1 : M.length - x0;
                    AddMark(new PaintMark { style = shallow ? MkDW : MkOff, edge = M.index, s0 = s0, s1 = s1, k = k, what = (shallow ? "dotted mouth of e" : "mouth of e") + L.index });
                    MarkStats.mouths++;
                    if (shallow) { MarkStats.mouthsDotted++; byte lk = lay.kind[k]; if (lk == LineModel.KYellow || lk == LineModel.KYellowDash) MarkStats.mouthsDottedYellow++; }
                }
            }
        }

        // ================================================================
        //  Turn-only lanes: solid lines, arrows and ONLY
        // ================================================================

        /// <summary>An edge's turn-only lanes per direction (bit i = OSM lane
        /// i, 0 the leftmost in travel), a TAPR left-turn bay counted as its
        /// leftmost lane where turn:lanes says nothing.</summary>
        public static void TurnOnly(CityMap.Edge e, out int fwd, out int bwd, out int nF, out int nB, out bool bay)
        {
            fwd = e.lsTurnOnly & 0xFF; bwd = e.oneway ? 0 : (e.lsTurnOnly >> 8) & 0xFF;
            nF = e.oneway ? RoadProfiles.All[e.profile].lanes : e.lsNF; nB = e.oneway ? 0 : e.lsNB;
            bay = false;
            if ((e.lsFlags & 2) != 0 && fwd == 0 && nF >= 2) { fwd = 1; bay = true; }
            if ((e.lsFlags & 4) != 0 && bwd == 0 && nB >= 2) { bwd = 1; bay = true; }
        }
        static void TurnBits(CityMap.Edge e, out int fwd, out int bwd, out int nF, out int nB)
        {
            TurnOnly(e, out fwd, out bwd, out nF, out nB, out bool bay);
            if (bay) MarkStats.bays++;
        }

        /// <summary>The through lanes' edge on a side at s (audits).</summary>
        public static float AuxThroughLatAt(CityMap.Edge e, float s, int side) => AuxThroughLat(e, s, side);

        /// <summary>The gore's two lines on a host at s, as drawn (audits): the
        /// ramp's lane edge (kept outside the through lanes) and the host's
        /// edge line (NaN: not white CH there).</summary>
        public static bool GoreLatAt(CityMap.Edge e, float s, out float lat, out float hostLat)
        {
            lat = 0f; hostLat = float.NaN;
            var l = MarksOf(e.index);
            if (l == null) return false;
            foreach (var m in l)
            {
                if (m.style != MkGoreCH || s < m.s0 - 1e-3f || s > m.s1 + 1e-3f) continue;
                lat = GoreLat(m, e, s);
                foreach (var h in l)
                {
                    if (h.style != MkCH || h.zone != m.zone || h.k < 0 || s < h.s0 - 1e-3f || s > h.s1 + 1e-3f) continue;
                    LineModel.LinesAt(e, s, rawA);
                    if (FindLat(rawA, h.k, out float hl))
                    {
                        hostLat = hl;
                        lat = GoreDrawn(m, e, s, hl);
                    }
                    break;
                }
                return true;
            }
            return false;
        }

        static void TurnMarks(CityMap map, Trims t)
        {
            foreach (var e in map.edges)
            {
                if (e.a == e.b || !e.hasLset || (e.lsFlags & 1) == 0) continue;
                TurnBits(e, out int fwd, out int bwd, out int nF, out int nB);
                if (fwd == 0 && bwd == 0 && !(TurnLanesOn && TurnLanesAny(e)) && SurveyBays(e) == null) continue;   // DOT-3: a shared lane alone is tagged too
                var lay = LineModel.LayoutOf(e);
                var pr = RoadProfiles.All[e.profile];
                // the white lane lines of each direction, from its leftmost lane out
                var wf = new List<int>(6); var wb = new List<int>(6);
                float mid = float.NaN;
                if (!e.oneway)
                {
                    float lo = float.MaxValue, hi = float.MinValue;
                    for (int k = 0; k < lay.m.Length; k++)
                        if (lay.kind[k] == LineModel.KYellow || lay.kind[k] == LineModel.KYellowDash) { lo = Mathf.Min(lo, lay.m[k]); hi = Mathf.Max(hi, lay.m[k]); }
                    if (lo > hi) continue;
                    mid = 0.5f * (lo + hi);
                }
                for (int k = 0; k < lay.m.Length; k++)
                {
                    if (lay.kind[k] != LineModel.KWhiteDash) continue;
                    if (e.oneway || lay.m[k] > mid) wf.Add(k); else wb.Add(k);
                }
                wf.Sort((a, b) => lay.m[a].CompareTo(lay.m[b]));        // forward: from the centre (or the left edge) out
                wb.Sort((a, b) => lay.m[b].CompareTo(lay.m[a]));        // backward: from the centre out
                bool lsAny = false;
                void Solid(List<int> ws, int bits, int n)
                {
                    if (bits == 0 || ws.Count != n - 1) return;
                    for (int i = 0; i + 1 < n; i++)
                    {
                        bool a = ((bits >> i) & 1) != 0, b = ((bits >> (i + 1)) & 1) != 0;
                        if (a == b) continue;
                        float s0 = 0f, s1 = e.length;
                        if (SurveyLanesOn)
                        {
                            // (LANES-6) dotted where the lane opens or closes, solid over the last stretch before its turn
                            bool fw = ReferenceEquals(ws, wf); float from = -1f, lo = 0f, hi = e.length;
                            if (e.lmEase != null)
                                for (float s = 0.5f; ; s += 1f)
                                {
                                    bool end = s >= e.length, op = !end && LineModel.TurnLineOpening(e, s, ws[i]);
                                    if (op && from < 0f) from = s - 0.5f;
                                    if (!op && from >= 0f)
                                    {
                                        float to = end ? e.length : s - 0.5f;
                                        if (to - from > 3f) AddMark(new PaintMark { style = MkDW, edge = e.index, s0 = from + 0.5f, s1 = to - 0.5f, k = ws[i], what = "turn lane opens" });   // (LANES-13: half a metre clear of the yellow line it comes out of)
                                        if (to - from > 3f) { AddMark(new PaintMark { style = MkOff, edge = e.index, s0 = from, s1 = from + 0.5f, k = ws[i], what = "turn lane opens" }); AddMark(new PaintMark { style = MkOff, edge = e.index, s0 = to - 0.5f, s1 = to, k = ws[i], what = "turn lane opens" }); }
                                        // (LANES 145) a road with several bays on one side: the line counts from where the last one before the junction opens, not from the middle of the block
                                        if (slShutEdges.Contains(e.index)) { if (fw) { if (to < e.length - 1f) lo = to; else hi = from; } else if (from > 1f) hi = Mathf.Min(hi, from); else lo = to; }
                                        else if (from + to < e.length) lo = Mathf.Max(lo, to); else hi = Mathf.Min(hi, from);
                                        from = -1f;
                                    }
                                    if (end) break;
                                }
                            if (!TurnSolidRun(map, t, e, fw, a ? i : i + 1, n, fw ? e.length - hi : lo, out s0, out s1)) continue;
                            s0 = Mathf.Max(s0, lo); s1 = Mathf.Min(s1, hi); if (s1 - s0 < 3f) continue;
                        }
                        AddMark(new PaintMark { style = MkLS, edge = e.index, s0 = s0, s1 = s1, k = ws[i], what = "turn-only" });
                        MarkStats.lsLines++; MarkStats.lsM += s1 - s0; lsAny = true;
                    }
                }
                Solid(wf, fwd, nF);
                Solid(wb, bwd, nB);
                if (MarkList != null && MarkList.Contains(e.index))
                {
                    var sb = new System.Text.StringBuilder($"[Marks] {e.index} turn-only {fwd}/{bwd} of {nF}/{nB}, white lines {string.Join(" ", wf)}, line kinds {string.Join(" ", lay.kind)} at {string.Join(" ", lay.m)}:");
                    if (Marks.TryGetValue(e.index, out var ml)) foreach (var m in ml) sb.Append($" [{m.style} k{m.k} {m.s0:0.0}-{m.s1:0.0} {m.what}]");
                    foreach (int k in wf) if (e.lmEase != null) { sb.Append($" | line {k} opens at"); for (float s = 0.5f; s < e.length; s += 2f) if (LineModel.TurnLineOpening(e, s, k)) sb.Append($" {s:0}"); }
                    Debug.Log(sb.ToString());
                }
                // (LANES-6) a bay for a drive the map has not got: its line solid and its arrows where the photograph has them
                var bays = SurveyBays(e);
                if (bays != null)
                    foreach (var by in bays)
                    {
                        var ws = by.forward ? wf : wb; int n = by.forward ? nF : nB, ln = by.left ? 0 : n - 1, bits = by.forward ? fwd : bwd;
                        if (n < 2 || ws.Count != n - 1 || by.s1 - by.s0 < 9f) continue;
                        // where the same lane also turns at the junction ahead (Quail Hollow Road e410: a bay for the school's drive, then the junction's
                        // own): only a bay that ends before that lane's own solid line starts
                        if (((bits >> ln) & 1) != 0 && TurnSolidRun(map, t, e, by.forward, ln, n, 0f, out float j0, out float j1) && (by.forward ? by.s1 > j0 - 6f : by.s0 < j1 + 6f)) continue;
                        AddMark(new PaintMark { style = MkLS, edge = e.index, s0 = Mathf.Max(0f, by.s0), s1 = Mathf.Min(e.length, by.s1), k = ws[by.left ? 0 : n - 2], what = "bay" });
                        MarkStats.lsLines++; MarkStats.lsM += by.s1 - by.s0; lsAny = true;
                        float bm = e.oneway ? pr.shl + (ln + 0.5f) * RoadProfiles.LaneM
                            : by.forward ? pr.shl + (e.lsNB + (e.lsCentre == 2 ? 1 : 0) + ln + 0.5f) * RoadProfiles.LaneM : pr.shl + (e.lsNB - ln - 0.5f) * RoadProfiles.LaneM;
                        float dirS = by.forward ? -1f : 1f, head = by.forward ? by.s1 - 3f : by.s0 + 3f, room = by.s1 - by.s0;
                        Group(map, t, e, head, by.forward, PlusOf(e) - bm, by.left ? -1 : 1, 1f, "bay", false);
                        if (room >= 24f) Group(map, t, e, head + dirS * (room - 9f), by.forward, PlusOf(e) - bm, by.left ? -1 : 1, 1f, "bay", false);
                    }
                if (lsAny) MarkStats.lsEdges++;
                // tiers 1 and 2 (Q5 b; tier 2 from roads pass L8, plan A13): an arrow and ONLY in each turn-only lane before its
                // junction (a freeway's exit-only lane has the zone's elongated group)
                if (CityTier.Of(e) > 2 || (!e.link && (e.cls >= 5 || (e.cls == 4 && e.oneway)))) continue;
                for (int dir = 0; dir < 2; dir++)
                {
                    int bits = dir == 0 ? fwd : bwd, n = dir == 0 ? nF : nB;
                    if ((bits == 0 && TurnLanesOf(e, dir == 0) == null) || n < 2) continue;
                    bool forward = dir == 0;
                    int nd = forward ? e.b : e.a;
                    bool cpJ = map.nodeEdges[nd].Count < 3 && CitySignals.CpArmAtJoint(map, e, nd) && !CpStubArrows(map, e, nd);   // (MEDIANS-1222) the arm begins at a plain joint: its arrows stand here, unless the short piece behind it carries the map's own
                    if (map.nodeEdges[nd].Count < 3 && !cpJ) { MarkStats.groupsSkipped++; continue; }
                    // the medians pass (2026-11-02): a lane that runs into the
                    // nose of a plain carriageway split (no street of another
                    // name there) turns nowhere - no arrow and ONLY into a kerb
                    bool nose = PlainSplitNose(map, nd, e);
                    // (forks2) a link or freeway lane into a node where every road is a link or a freeway (a ramp
                    // that splits into two ramps, a freeway split) and nothing stops or signals: no lane turns there,
                    // so no turn arrow and no ONLY (MUTCD 3B.20 / 2E); they stay where a lane turns at a surface junction
                    if (LineModel.Forks2On && FreewayLike(e) && FreewayOnlyNode(map, t, nd))
                    {
                        for (int i = 0; i < n; i++) if (((bits >> i) & 1) != 0) MarkStats.f2GroupsDropped++;
                        MarkStats.f2TurnDropped.Add(((long)e.index << 1) | (forward ? 1L : 0L)); MarkStats.f2NodesDropped.Add(nd);
                        continue;
                    }
                    float sEnd = forward ? e.length - t.TrimAt(e, e.b) : t.TrimAt(e, e.a);
                    // behind a crosswalk's stop bar (roads pass L7), else 3 m back
                    float cwBack = CitySignals.CrosswalkStopBack(map, t, e, nd);
                    float back = cwBack > 0f ? cwBack + CitySignals.CpMarkBack : 3.0f;
                    float sRef = forward ? sEnd - back : sEnd + back;
                    // DOT-3 (PSX_CITY_TURNLANES=1): the map's own lane-use per lane where its count is the game's
                    if (TurnLanesOn && !(nose && LineModel.IsRefugeNode(nd)) && TurnLanesLay(map, t, e, forward, n, sRef, cwBack, nd)) continue;
                    if (CitySignals.CpInside(e)) continue;   // (MEDIANS-1222) this short piece lies inside the junction
                    for (int i = 0; i < n; i++)
                    {
                        if (((bits >> i) & 1) == 0) continue;
                        int turn = i < n - 1 - i ? -1 : i > n - 1 - i ? 1 : 0;
                        if (turn == 0) { MarkStats.groupsSkipped++; continue; }
                        // round 5b (review r5 #4): only at an accepted (drawn)
                        // refuge pair's nose - every other plain nose, a reverted
                        // pair's included, keeps live's arrow and ONLY
                        if (nose && LineModel.IsRefugeNode(nd)) { MarkStats.noseSkipped++; continue; }
                        // the lane's centre, m from the plus edge (RoadProfiles.LinesFor)
                        float m;
                        if (e.oneway) m = pr.shl + (i + 0.5f) * RoadProfiles.LaneM;
                        else
                        {
                            float medStart = pr.shl + e.lsNB * RoadProfiles.LaneM;
                            float farStart = medStart + (e.lsCentre == 2 ? RoadProfiles.LaneM : 0f);
                            m = forward ? farStart + (i + 0.5f) * RoadProfiles.LaneM : medStart - (i + 0.5f) * RoadProfiles.LaneM;
                        }
                        bool laid = Group(map, t, e, sRef, forward, PlusOf(e) - m, turn, 1f, "turn-only");
                        // DOT-1 (12-21): an arrow is never lost behind a new crosswalk - the arrow alone, then a 3/4 one
                        if (!laid && DotMarksOn && cwBack > 0f)
                        {
                            laid = Group(map, t, e, sRef, forward, PlusOf(e) - m, turn, 1f, "turn-only", false)
                                || Group(map, t, e, sRef, forward, PlusOf(e) - m, turn, 0.75f, "turn-only", false);
                            if (laid) DotArrowsAlone++; else DotArrowsLost++;
                        }
                        if (laid) { MarkStats.f2TurnKept.Add(((long)e.index << 1) | (forward ? 1L : 0L)); MarkStats.f2NodesKept.Add(nd); }
                        if (laid && nose)
                        {
                            MarkStats.noseArrows++;
                            if (LineModel.IsRefugeNode(nd)) MarkStats.noseArrowsRefuge++;
                        }
                    }
                }
            }
        }

        // ---- (LANES-6, 12-23) A TURN LANE'S LINE IS SOLID WHERE THE TURN IS ----
        // The photographs of n8754 Monroe Road: a turn lane that runs along for two hundred metres has dashes beside it, and a solid
        // line only over its last stretch before the junction it turns at (PHOTOLANES measured 52 left-turn and 17 right-turn lanes that
        // lie whole in a photograph: half of the left ones are solid for 45 to 78 m, median 63; the right ones 34 to 72, median 48). The rule above painted it solid over the whole piece of
        // road, and over every piece the lane passes on its way there. With the surveyed lanes on (PSX_CITY_SURVEYLANES=1; off:
        // as before): solid over the last 60 m (right turns 48 m), measured back along the road from the junction where the lane ends.
        const float TurnSolidLeftM = 60f, TurnSolidRightM = 48f, TurnSolidRestM = 9f;
        // (LANES 145, off unless PSX_CITY_TURNSREAD=1) The walk below went on through a signalized junction whenever the road behind it has a turn lane on
        // the same side too (Eastway at Central, 7989 -> 6188): the lane that turns at the first signal was then "a lane that goes on" and its line stayed
        // broken up to the stop bar. A turn-only lane that stands at a signal turns there.
        static CityMap tasMap; static HashSet<long> tasEnds;
        static bool TurnsAtSignal(CityMap map, Trims t, CityMap.Edge e, int nd)
        {
            if (!TurnsReadOn || SameNameArms(map, nd, e)) return false;
            if (tasMap != map)
            {
                tasMap = map; tasEnds = new HashSet<long>();
                foreach (var j in CitySignals.All(map, t)) if (j.signal && j.approaches != null) foreach (var a in j.approaches) tasEnds.Add(((long)a.edge << 32) | (uint)a.node);
            }
            return tasEnds.Contains(((long)e.index << 32) | (uint)nd);
        }
        static bool TurnSolidRun(CityMap map, Trims t, CityMap.Edge e, bool forward, int lane, int n, float closing, out float s0, out float s1)
        {
            s0 = 0f; s1 = e.length;
            bool left = lane < n - 1 - lane || lane == 0; float TurnSolidM = left ? TurnSolidLeftM : TurnSolidRightM;
            float on = 0f; var cur = e; bool fw = forward; int nd = fw ? e.b : e.a;
            for (int guard = 0; guard < 12 && on < 250f; guard++)
            {
                // the same road straight on, with a turn lane on the same side of it: the lane goes on, the turn comes later
                if (TurnsAtSignal(map, t, cur, nd)) break;
                CityMap.Edge next = null; bool nf = false; float best = 0.7f;
                var d = fw ? cur.TangentAt(cur.length) : -cur.TangentAt(0f);
                foreach (int oi in map.nodeEdges[nd])
                {
                    var o = map.edges[oi];
                    if (oi == cur.index || o.a == o.b || !o.hasLset || o.link != cur.link || o.name != cur.name) continue;
                    bool of = o.a == nd; if (!of && o.oneway) continue;
                    float c = Vector2.Dot(d, of ? o.TangentAt(0f) : -o.TangentAt(o.length));
                    if (c > best) { best = c; next = o; nf = of; }
                }
                if (next == null) break;
                TurnOnly(next, out int fwd, out int bwd, out int nF, out int nB, out _);
                int bits = nf ? fwd : bwd, m = nf ? nF : nB;
                if (m < 2 || (bits & (left ? 1 : 1 << (m - 1))) == 0) break;
                on += next.length; cur = next; fw = nf; nd = nf ? next.b : next.a;
            }
            float seenM = SurveyTurnSolid(cur, fw, left); if (seenM > 0f) TurnSolidM = seenM;   // (this very lane's, off a photograph)
            float solid = TurnSolidM - on;
            if (solid < TurnSolidRestM) return false;                  // the turn is further on: dashes, as between any two lanes
            float trim = on > 0f ? 0f : Mathf.Max(closing, (forward ? t.TrimAt(e, e.b) : t.TrimAt(e, e.a)) + (CrossPlanOn ? CitySignals.CrosswalkStopBack(map, t, e, forward ? e.b : e.a) : 0f));   // (closing: a lane that ends at a plain joint, its last metres dotted)
            if (e.length - trim - solid < TurnSolidRestM) return true;  // no short piece of dashes left over
            if (forward) s0 = e.length - trim - solid; else s1 = trim + solid;
            return true;
        }

        /// <summary>Phase C: every arm of node nd carries e's name (a plain same-name meeting).</summary>
        static bool SameNameArms(CityMap map, int nd, CityMap.Edge e)
        {
            if (string.IsNullOrEmpty(e.name)) return false;
            foreach (int i in map.nodeEdges[nd]) if (map.edges[i].name != e.name) return false;
            return true;
        }
        static CityMap noseMap; static HashSet<int> noseSplits;
        /// <summary>Is node nd a carriageway split (section SPLT) whose arms
        /// all carry e's name - the nose of an island, no side street?</summary>
        public static bool PlainSplitNose(CityMap map, int nd, CityMap.Edge e)
        {
            if (noseMap != map)
            {
                noseMap = map; noseSplits = new HashSet<int>();
                if (map.splt != null) foreach (var sp in map.splt) noseSplits.Add(sp.node);
            }
            if (!noseSplits.Contains(nd) || string.IsNullOrEmpty(e.name)) return false;
            foreach (int i in map.nodeEdges[nd])
                if (map.edges[i].name != e.name) return false;
            return true;
        }

        // ================================================================
        //  THE NOSE APPROACH (the medians pass round 2, 2026-11-02)
        // ================================================================
        // The owner on Beatties Ford: a centre left-turn lane running at full
        // width into a kerb. Where an undivided road's centre lane (a TWLTL
        // or a left-turn bay) runs into the nose of a plain carriageway split
        // (every arm the same name - no street to turn into), the lane ends
        // as MUTCD 3B.10's obstruction approach: over the last
        // Lh = clamp(rate * W, 15, 30) m its two bounding lines are solid
        // (a TWLTL's dashed yellow turns solid, a bay's white line solid)
        // and yellow diagonal bars fill it, up to the island's tip. Where the
        // undivided road between two noses is short (a median opening) each
        // nose takes at most 45 % of it, so the opening itself stays open.
        // Same switch as the islands (PSX_CITY_REFUGE).
        const float HatchBarW = 0.30f, HatchStepM = 3.0f, HatchMinW = 1.5f, HatchMaxW = 4.6f;

        /// <summary>Round 4 (review r3 #4): the plain noses whose centre lane
        /// could not be hatched (it moves, or there is room for fewer than 3
        /// bars): the island's kerb is kept back from these tips (a flush
        /// painted tip, CityMeshes.Walks IslandKerbSpan) so no centre lane runs
        /// into a 15 cm kerb unmarked.</summary>
        public static readonly HashSet<int> NoseFlushTip = new HashSet<int>();
        /// <summary>The splits round: long-split noses (axis-frame profile) that could not be hatched.</summary>
        public static readonly HashSet<int> SplitNoseFlushTip = new HashSet<int>();
        public const int HatchMinBars = 3;

        /// <summary>Does a forced-solid yellow line render solid on this
        /// texture (EmitMarked's own test - it falls back to the layout's line
        /// when the texture has no solid yellow)?</summary>
        static bool YellowSolidRenders(LineModel.Layout tex) => LineOfKind(tex, LineModel.KYellow) >= 0;

        static void NoseMarks(CityMap map, Trims t)
        {
            NoseFlushTip.Clear(); SplitNoseFlushTip.Clear();
            if (!LineModel.RefugeOn || map.splt == null) return;
            var noseNodes = new HashSet<int>();
            foreach (var sp in map.splt) noseNodes.Add(sp.node);
            var ls = new List<LineModel.LineAt>(16);
            // Phase C (scope city): a same-name meeting's shaped nose (no SPLT record: n7868, n9152 on Beatties
            // Ford) gets its approach marking too, where every arm carries the road's name (no side street's
            // mouth for a hatch to cross); J1 walked map.splt only
            var noseList = new List<(int node, int u)>(map.splt.Length + 64);
            foreach (var sp0 in map.splt) noseList.Add((sp0.node, sp0.u));
            if (LineModel.CityPhaseC)
                foreach (int mn in LineModel.SplitNoseNodes)
                    if (!noseNodes.Contains(mn) && LineModel.SplitMeetingU(mn, out int mu)) noseList.Add((mn, mu));
            foreach (var sp in noseList)
            {
                if (sp.u < 0 || sp.u >= map.edges.Length) continue;
                var U = map.edges[sp.u];
                if (U.a == U.b || U.oneway || U.link || Barriered(U) || CityTier.Of(U) > 2 || U.lsHatch) continue;
                if (IslandLineAt(map, sp.node)) continue;   // (LANES 12-25) the photograph has the center turn lane right up to the island
                bool meeting = !noseNodes.Contains(sp.node);
                if (meeting ? !SameNameArms(map, sp.node, U) : !PlainSplitNose(map, sp.node, U)) continue;
                if (meeting) MarkStats.noseMeeting++;
                // round 5 (review r4 #8): the hatch and the flush tip only at the
                // noses of drawn (accepted) refuge pairs - every other plain nose
                // keeps live's paint and its kerb (only its turn arrows are gone)
                // the splits round (PSX_CITY_NOSE): an in-scope long split's nose
                // is marked too (every split nose gets its approach marking)
                bool splitNose = !LineModel.IsRefugeNode(sp.node) && LineModel.SplitNoseMarked(map, sp.node);
                if (!LineModel.IsRefugeNode(sp.node) && !splitNose) { MarkStats.noseNonRefuge++; continue; }
                if (splitNose) MarkStats.noseSplit++;
                // a bay leaving the nose toward a real junction (LaSalle St's at
                // n10238) opens at the island's end: no hatch across its entry
                if (LineModel.BayOpensAt(sp.node)) { MarkStats.noseBayOpen++; continue; }
                if (SlOtherLanes(U.index) && MidLane(U)) { NoseReadMiddle++; NoseReadList.Append($" n{sp.node}"); continue; }   // the middle lane was read from the photograph: no hatching laid over it and its arrows (Clanton Road, North Sharon Amity Road); where the photograph has it hatched, MidStrip paints it
                bool forward = U.b == sp.node;                         // U runs INTO the nose a->b
                float trimNear = t.TrimAt(U, sp.node);
                int other = forward ? U.a : U.b;
                float trimFar = t.TrimAt(U, other);
                float drawn = U.length - trimNear - trimFar;
                if (drawn < 6f) { MarkStats.noseNoRoom++; MarkStats.noseNoCentre++; continue; }
                float sEnd = forward ? U.length - trimNear : trimNear;
                // the centre lane at the nose: the lines nearest the axis (U's own line) on each side
                float sProbe = forward ? sEnd - 2f : sEnd + 2f;
                LineModel.LinesAt(U, sProbe, ls);
                var lay = LineModel.LayoutOf(U);
                int kLo = -1, kHi = -1; float lo = float.MinValue, hi = float.MaxValue;
                foreach (var l in ls)
                {
                    if (l.lat < 0f && l.lat > lo) { lo = l.lat; kLo = l.k; }
                    if (l.lat > 0f && l.lat < hi) { hi = l.lat; kHi = l.k; }
                }
                if (kLo < 0 || kHi < 0 || hi - lo < HatchMinW || hi - lo > HatchMaxW) { MarkStats.noseNoRoom++; MarkStats.noseNoCentre++; continue; }
                if (LineModel.ReadLanesOn && (lay.kind[kLo] == LineModel.KWhiteDash || lay.kind[kHi] == LineModel.KWhiteDash)) { NoseReadMiddle++; NoseReadList.Append($" n{sp.node}(lane)"); MarkStats.noseNoRoom++; MarkStats.noseNoCentre++; continue; }   // what lies between the two lines is a travel lane (Providence Road West, n14038)
                float W = hi - lo;
                // Round 3 (review r2 #7, #8). The hatch covers only where the
                // centre lane is STEADY: both bounding lines drawn, each within
                // 0.3 m of where it is at the nose, the lane at least HatchMinW -
                // a relay or a bay's taper moving them ends it (round 2 laid
                // every bar at the nose's laterals, and where the lines had
                // moved the column renderer clamped them into "Z" pieces). And
                // it takes at most 45 % of the undivided stretch whatever is at
                // its other end: a cross street there keeps the opposite
                // direction's left-turn bay (round 2 hatched it end to end).
                float LhMax = Mathf.Min(Mathf.Clamp(LineModel.ShiftRateOf(U) * W, 15f, 30f), 0.45f * drawn);
                float dir = forward ? -1f : 1f;                      // from the nose back along U
                // Round 4 (review r3 #5): the hatch follows the centre lane where
                // it IS - both its bounding lines drawn, no other line between
                // them, its width within the hatch's range, each line moving at
                // most 0.15 m per half metre (a relay's gentle move is followed;
                // round 3 stopped at the first 0.3 m and left n10229 a lone bar)
                float pl0 = lo, pl1 = hi;
                bool LaneAt(float s, out float l0, out float l1)
                {
                    l0 = l1 = float.NaN;
                    LineModel.LinesAt(U, Mathf.Clamp(s, 0f, U.length), ls);
                    foreach (var l in ls) { if (l.k == kLo) l0 = l.lat; else if (l.k == kHi) l1 = l.lat; }
                    if (float.IsNaN(l0) || float.IsNaN(l1)) return false;
                    foreach (var l in ls) if (l.k != kLo && l.k != kHi && l.lat > l0 + 0.05f && l.lat < l1 - 0.05f) return false;
                    return l1 - l0 >= HatchMinW && l1 - l0 <= HatchMaxW;
                }
                float Lh = 0f;
                for (float y = 0f; y <= LhMax + 1e-3f; y += 0.5f)
                {
                    if (!LaneAt(sEnd + dir * y, out float a0, out float a1)) break;
                    if (y > 0f && (Mathf.Abs(a0 - pl0) > 0.15f || Mathf.Abs(a1 - pl1) > 0.15f)) break;
                    pl0 = a0; pl1 = a1;
                    Lh = y;
                }
                // the diagonal bars (45 degrees across the lane), each end on the
                // lines where it is, clear of them; from 0.2 m off the nose (the
                // island's tip is RefugeTipM in from it)
                var pieces = new List<Vector2[]>(12); var bps = new List<float>(48);
                float h = HatchBarW * 1.41421356f;                   // a 0.30 m bar at 45 degrees, measured along s
                float rise = W - 0.3f;
                // a bar end off the line (NaN where the lane is not there: the bar is dropped)
                float A(float s) => LaneAt(s, out float l0, out _) ? l0 + 0.15f : float.NaN;
                float B(float s) => LaneAt(s, out _, out float l1) ? l1 - 0.15f : float.NaN;
                for (float y = 0.2f; y + rise + h <= Lh + 1e-3f; y += HatchStepM)
                {
                    float n0 = sEnd + dir * y, n1 = sEnd + dir * (y + rise);
                    var pc = new[] { new Vector2(A(n0), n0), new Vector2(A(n0 + dir * h), n0 + dir * h), new Vector2(B(n1 + dir * h), n1 + dir * h), new Vector2(B(n1), n1) };
                    bool ok = true;
                    foreach (var v in pc) if (float.IsNaN(v.x)) ok = false;
                    if (!ok) continue;
                    pieces.Add(pc);
                    foreach (var v in pc) bps.Add(v.y);
                }
                // never a lone bar (review r3 #5): fewer than HatchMinBars and the
                // nose is not hatched - its island keeps the kerb back from the tip
                if (pieces.Count < HatchMinBars)
                {
                    MarkStats.noseNoRoom++; MarkStats.noseUnsteady++;
                    // the splits round: a long split's nose (not a refuge pair's) keeps CurbMedian's set-back
                    if (splitNose) { SplitNoseFlushTip.Add(sp.node); continue; }
                    MarkStats.noseFlushTip++;
                    NoseFlushTip.Add(sp.node);
                    continue;
                }
                float s0 = forward ? sEnd - Lh : sEnd, s1 = forward ? sEnd : sEnd + Lh;
                // the bounding lines solid over the hatch (counted as they will render)
                var texL = lay.tex ?? lay;
                for (int q = 0; q < 2; q++)
                {
                    int k = q == 0 ? kLo : kHi;
                    byte kind = lay.kind[k];
                    if (kind == LineModel.KYellowDash)
                    {
                        AddMark(new PaintMark { style = MkYS, edge = U.index, s0 = s0, s1 = s1, k = k, what = "nose: TWLTL line solid" });
                        if (!splitNose) MarkStats.noseYs.Add(((long)U.index << 8) | (uint)k);   // (the medians gate renders the refuge noses' tiles)
                        if (YellowSolidRenders(texL)) MarkStats.noseSolid++; else MarkStats.noseSolidFallback++;
                    }
                    else if (kind == LineModel.KWhiteDash) { AddMark(new PaintMark { style = MkLS, edge = U.index, s0 = s0, s1 = s1, k = k, what = "nose: bay line solid" }); MarkStats.noseSolid++; }
                }
                bps.Sort();
                var uq = new List<float>(bps.Count);
                foreach (float v in bps) if (uq.Count == 0 || v - uq[uq.Count - 1] > 1e-3f) uq.Add(v);
                var tg = U.TangentAt(0.5f * (s0 + s1)); if (!forward) tg = -tg;
                if (LineOfKind(lay.tex ?? lay, LineModel.KYellow) < 0) MarkStats.noseWhiteOnly++;
                AddMark(new PaintMark { style = MkGlyph, edge = U.index, s0 = Mathf.Min(s0, s1), s1 = Mathf.Max(s0, s1), pieces = pieces, bps = uq.ToArray(), side = 0, what = "nose hatch", yellow = true,
                                        hdg = Mathf.Repeat(Mathf.Atan2(tg.x, tg.y) * Mathf.Rad2Deg, 360f) });
                MarkStats.noseHatches++; MarkStats.noseHatchBars += pieces.Count;
                if (splitNose) MarkStats.noseSplitHatched++;
            }
        }

        // ---- the glyphs (local frame: x to the driver's right, y forward) ----
        const float ArrowH = 3.66f, WordH = 2.44f, GroupGap = 1.5f;

        static void GRect(List<Vector2[]> into, float x0, float x1, float y0, float y1) =>
            into.Add(new[] { new Vector2(x0, y0), new Vector2(x1, y0), new Vector2(x1, y1), new Vector2(x0, y1) });

        /// <summary>A turn arrow (turn -1 left, +1 right), y 0..ArrowH, centred on x = 0.</summary>
        static void Arrow(List<Vector2[]> into, int turn)
        {
            if (ArrowShapeOn) { ShapeTurn(into, turn); return; }   // (LANES 145) CityMeshes.ArrowShape.cs
            const float H = ArrowH;
            float yA0 = H - 1.0f, yA1 = H - 0.70f, yM = 0.5f * (yA0 + yA1);
            var ps = new List<Vector2[]>(3);
            GRect(ps, 0.40f, 0.65f, 0f, yA0);                         // the stem
            GRect(ps, -0.05f, 0.65f, yA0, yA1);                       // the arm
            ps.Add(new[] { new Vector2(-0.05f, yM - 0.5f), new Vector2(-0.05f, yM + 0.5f), new Vector2(-0.65f, yM) });   // the head
            foreach (var p in ps)
            {
                if (turn > 0) for (int i = 0; i < p.Length; i++) p[i].x = -p[i].x;
                into.Add(p);
            }
        }

        /// <summary>The word ONLY, y 0..WordH, centred on x = 0.</summary>
        static void Only(List<Vector2[]> into)
        {
            if (WordShapeOn) { ShapeOnly(into); return; }   // (LANES 145, 12-30) CityMeshes.WordShape.cs
            const float H = WordH, w = 0.55f, t = 0.14f, gap = 0.15f;
            float x = -(4f * w + 3f * gap) * 0.5f;
            // O
            GRect(into, x, x + t, 0f, H); GRect(into, x + w - t, x + w, 0f, H);
            GRect(into, x + t, x + w - t, 0f, t); GRect(into, x + t, x + w - t, H - t, H);
            x += w + gap;
            // N: two bars and the diagonal from the top left down to the bottom right
            GRect(into, x, x + t, 0f, H); GRect(into, x + w - t, x + w, 0f, H);
            float dw = 0.12f;
            into.Add(new[] { new Vector2(x + t, H), new Vector2(x + t + dw, H), new Vector2(x + w - t, 0f), new Vector2(x + w - t - dw, 0f) });
            x += w + gap;
            // L
            GRect(into, x, x + t, 0f, H); GRect(into, x + t, x + w, 0f, t);
            x += w + gap;
            // Y: the stem and two arms meeting on it
            float c = x + 0.5f * w, ym = H * 0.45f;
            GRect(into, c - 0.5f * t, c + 0.5f * t, 0f, ym);
            into.Add(new[] { new Vector2(c - 0.5f * t, ym), new Vector2(c, ym), new Vector2(x + t, H), new Vector2(x, H) });
            into.Add(new[] { new Vector2(c, ym), new Vector2(c + 0.5f * t, ym), new Vector2(x + w, H), new Vector2(x + w - t, H) });
        }

        static readonly List<Vector2[]> glyphLocal = new List<Vector2[]>(32);

        /// <summary>(ROADSALL, tools) every group refused, and by which test; null = not kept.</summary>
        public static List<(int edge, bool fwd, float s, string why, float a, float b)> groupWhy;
        static void GroupWhy(CityMap.Edge e, bool forward, float sRef, string why, float a, float b) { if (groupDryRun) return; if (groupWhy != null) groupWhy.Add((e.index, forward, sRef, why, a, b)); if (MarkList != null && MarkList.Contains(e.index)) Debug.Log($"[Marks] arrow of {e.index} {(forward ? "a>b" : "b>a")} not laid at {sRef:0.0}: {why} ({a:0.00} {b:0.00})"); }
        /// <summary>An arrow + ONLY group in a lane (lateral laneLat), ENDING
        /// downstream at sRef: ONLY over the last WordH (x sy), the arrow
        /// GroupGap (x sy) before it - read in that order by the driver. Laid
        /// only where the lane runs at full width (no taper, aux lane, relay
        /// or shift change) inside the drawn ribbon.</summary>
        static bool Group(CityMap map, Trims t, CityMap.Edge e, float sRef, bool forward, float laneLat, int turn, float sy, string what, bool withWord = true, int glyph = 0)
        {
            if (rpArrows.Count > 0 && what != "TWLTL arrow" && what != "centre pocket" && ArrowsRead(e, forward)) return false;   // (LANES 145) this approach has the photograph's
            bool alone = withWord && glyph == 0 && what == ReadArrow;   // (LANES 145, 12-30) the word by itself: its arrow is worn off on the photograph
            float len = (alone ? WordH : withWord ? WordH + GroupGap + ArrowH : ArrowH) * sy;
            float sLo = forward ? sRef - len : sRef, sHi = forward ? sRef : sRef + len;
            float d0 = t.TrimAt(e, e.a) + 1f, d1 = e.length - t.TrimAt(e, e.b) - 1f;
            if (what == ReadArrow && PwStreet(e.index)) { d0 = 0f; d1 = e.length; }   // (LANES 145) read on the photograph: it may lie on a crossing's paving (PwFan, SpGlyphs)
            if (sLo < d0 || sHi > d1) { MarkStats.groupsSkipped++; GroupWhy(e, forward, sRef, "no room", sLo - d0, d1 - sHi); return false; }
            bool prof = LineModel.PlHas(e);   // (LANES 145) on a street with a profile SqueezeLat puts even lanes on the profile's own: the plan's shift is in those already. Counted twice it laid the arrow of a lane on its neighbor's line, or not at all (100 of 186 on the University City lap)
            float sMidG = 0.5f * (sLo + sHi), shMid = prof ? 0f : LineModel.ShiftAt(e, sMidG);
            // (ROADSALL) the lane plan's own slow shift is not a taper of the lanes: taken out of the test, the glyph follows it (0 with the plan off)
            float plMid = prof ? 0f : LineModel.PlanShift(e, sMidG);
            // (LANES-8) an exit's or a slip road's lane runs OUTSIDE the lanes these arrows belong to, and moves none of them: with the survey's
            // edges that lane is drawn where today it was refused, and the through lanes beside it lost their arrows (University City Boulevard e15318)
            bool auxBeside = SurveyLanesOn && e.plan != null && glyph != 0;
            for (float s = sLo; s <= sHi + 1e-3f; s += 1f)
            {
                float sc = Mathf.Min(s, sHi);
                if (what == ReadArrow) { if (ReadLaneThere(e, sc, LineModel.SqueezeLat(e, sc, laneLat + shMid + (SurveyLanesOn && !prof ? LineModel.PlanShift(e, sc) - plMid : 0f)), out float wide)) continue; MarkStats.groupsSkipped++; GroupWhy(e, forward, sRef, "lane too narrow", wide, sc); return false; }   // (LANES 145) the photograph has it in this lane: only this lane is asked
                LineModel.Extents(e, sc, out float eM, out float eP);
                float plSh = SurveyLanesOn ? LineModel.PlanShift(e, sc) : 0f;
                // (a left-turn pocket beside the lanes is not a change of theirs)
                float pkW = PocketWidthAt(e, sc);
                // (round J2) the through alignment's held shift moves the whole lane band, no lane's width: under it a
                // lane runs at full width (its taper is a shift change: the test below still skips that)
                float thr = JunctionFix.ThruOn ? LineModel.ThruShiftAt(e, sc) : 0f;
                eM += thr; eP -= thr;
                // (LANES-4) on a planned edge the pavement is the survey's, not the rule's: "full width" is asked of the LANES (their
                // own frame, the plan's and the line model's shift taken out). (ROADSALL-11) this is LANES' test; the round 8 merge had
                // kept an older one (Extents less PlanPart) that no longer added up: 2,711 arrow groups in the city fell to 1,391.
                // Read as today's roads are (the pavement's tapers without the survey's part), not in the traffic's frame, where a
                // centre-only ease counts as a narrowing: 47 planned roads lost arrows that way
                if (e.plan != null) { LineModel.ExtentsNoAux(e, sc, out eM, out eP); float shs = LineModel.ShiftAt(e, sc); eM += shs; eP += pkW - shs; }
                LineModel.SqueezeAt(e, sc, out float sqM, out float sqP); eM += sqM; eP += sqP;   // (LANES-144) lanes drawn closer together before a split are full lanes: Oakdale Road lost its first arrow to the narrow median
                if (LineModel.LrWidth(e, sc, out _)) { eM = Mathf.Min(eM, e.lmMinus); eP = Mathf.Min(eP, e.lmPlus + pkW); }   // (LANES 145) lanes with a width of their own: the shoulder beside them is no change of the lanes (Eastway Drive lost 52 of 108 arrows)
                if ((e.lmPlus != 0f || e.lmMinus != 0f) && (Mathf.Abs(eM - e.lmMinus) > (e.plan != null ? 0.12f : 1e-3f) || Mathf.Abs(eP - pkW - e.lmPlus) > (e.plan != null ? 0.12f : 1e-3f)))   // (LANES-7) a planned lane 12 cm short of full is full: the last metre of an opening cost its arrows
                { MarkStats.groupsSkipped++; GroupWhy(e, forward, sRef, "width", eM - e.lmMinus, eP - pkW - e.lmPlus); return false; }
                if (LineModel.Relayed(e, sc) || Mathf.Abs(LineModel.ShiftAt(e, sc) - plSh - (shMid - plMid)) > 0.05f || !auxBeside && (pkW > 0f ? AuxActiveBesidePocket(e, sc, pkW) : AuxActive(e, sc))) { MarkStats.groupsSkipped++; GroupWhy(e, forward, sRef, LineModel.Relayed(e, sc) ? "relayed" : Mathf.Abs(LineModel.ShiftAt(e, sc) - plSh - (shMid - plMid)) > 0.05f ? "shift" : "aux lane", LineModel.ShiftAt(e, sc) - shMid, plSh - plMid); return false; }
            }
            if (groupDryRun) return true;   // DOT-3: the arrow placer's fit test
            laneLat += shMid;
            glyphLocal.Clear();
            int wordFrom = glyphLocal.Count;
            if (withWord) Only(glyphLocal);
            int wordTo = glyphLocal.Count;
            if (alone) { }
            else if (glyph != 0) LaneArrow(glyphLocal, glyph);   // DOT-3 (PSX_CITY_TURNLANES): the lane's own arrow from turn:lanes
            else Arrow(glyphLocal, turn);
            var pieces = new List<Vector2[]>(glyphLocal.Count);
            var bps = new List<float>(32);
            for (int g = 0; g < glyphLocal.Count; g++)
            {
                var p = glyphLocal[g];
                bool word = g >= wordFrom && g < wordTo;
                // back-distance of the piece's foot from sRef: the word's foot WordH back,
                // the arrow's foot the whole group back
                float foot = word ? WordH * sy : len;
                var q = new Vector2[p.Length];
                for (int i = 0; i < p.Length; i++)
                {
                    float back = foot - p[i].y * sy;
                    float s = forward ? sRef - back : sRef + back;
                    float lat = forward ? laneLat - p[i].x : laneLat + p[i].x;
                    if (SurveyLanesOn && !prof) lat += LineModel.PlanShift(e, s) - plMid;   // (ROADSALL) the glyph lies in its lane along the plan's slow shift
                    lat = LineModel.SqueezeLat(e, s, lat);
                    q[i] = new Vector2(lat, s);
                    bps.Add(s);
                }
                pieces.Add(q);
            }
            bps.Sort();
            var u = new List<float>(bps.Count);
            foreach (float b in bps) if (u.Count == 0 || b - u[u.Count - 1] > 1e-3f) u.Add(b);
            var tg = e.TangentAt(0.5f * (sLo + sHi));
            if (!forward) tg = -tg;
            AddMark(new PaintMark { style = MkGlyph, edge = e.index, s0 = sLo, s1 = sHi, pieces = pieces, bps = u.ToArray(), side = turn, what = what,
                                    hdg = Mathf.Repeat(Mathf.Atan2(tg.x, tg.y) * Mathf.Rad2Deg, 360f) });
            if (MarkList != null && MarkList.Contains(e.index)) Debug.Log($"[Marks] arrow of {e.index} {(forward ? "a>b" : "b>a")} laid at {sLo:0.0}-{sHi:0.0}, {laneLat:0.00} beside the line, turn {turn}, glyph {glyph}, {what}");
            MarkStats.groups++;
            if (turn < 0) MarkStats.arrowsL++; else MarkStats.arrowsR++;
            if (what == "turn-only" || what == "through turn-only" || what == "lane-use (turn:lanes)") { long ak = ((long)e.index << 1) | (forward ? 1L : 0L); MarkStats.arrowsPerApp.TryGetValue(ak, out int ac); MarkStats.arrowsPerApp[ak] = ac + 1; }
            return true;
        }

        // ================================================================
        //  THE TWO-WAY LEFT-TURN LANE'S ARROWS (the road-lines round, 2026-11-16)
        // ================================================================
        // MUTCD 3B.03 (Figure 3B-7): a two-way left-turn lane carries, between its solid + broken yellow
        // pairs, opposing left-turn lane-use arrows - one for each direction, back to back - at or just
        // past its start and repeated along it. Laid (PSX_CITY_ROADLINES) on every marked two-way edge whose
        // centre is a TWLTL: a pair at the middle of a drawn piece of 24 m or more, every TwltlArrowStepM on
        // a long one, where the centre lane runs at full width (Group's own rule: no taper, relay or shift).
        public const float TwltlArrowStepM = 80f, TwltlArrowMinM = 24f, TwltlArrowGapM = 2.4f;
        /// <summary>(LANES 144, 12-25) The rule above hung on ROADLINES, which is off: no middle turn lane in the city had an arrow. PSX_CITY_MIDARROWS lays them by the overhead photographs of ten roads.</summary>
        public static bool MidArrowsOn = System.Environment.GetEnvironmentVariable("PSX_CITY_MIDARROWS") != "0";
        // 83 pairs read in the photographs: the two arrows 5.5 m apart from middle to middle, tips toward each other, a driver meets his own first; a pair about every 97 m where the road is open (39 of 44 gaps 96 to 98), the
        // first 25 to 30 m behind the start of the lane, none nearer than 20 m to its end, and one pair of its own between two side streets, however short the block (65 m)
        const float MidArrowGapM = 5.5f - ArrowH, MidArrowEvery = 97f, MidArrowFirst = 27f, MidArrowLast = 20f;
        public static int NoseReadMiddle; public static readonly System.Text.StringBuilder NoseReadList = new System.Text.StringBuilder();
        static bool MidLane(CityMap.Edge e) => e.a != e.b && !e.oneway && !e.link && e.hasLset && (e.lsFlags & 1) != 0 && e.lsCentre == 2 && !e.lsHatch && CityTier.Of(e) <= 2;
        static void MidArrows(CityMap map, Trims t)
        {
            var seen = new HashSet<int>(); var chain = new List<(CityMap.Edge e, bool fwd)>(); MidMissed = 0; MidPairs.Clear();
            CityMap.Edge Next(CityMap.Edge e, int n) { var es = map.nodeEdges[n]; if (es == null || es.Count != 2) return null; var o = map.edges[es[0] == e.index ? es[1] : es[0]]; return o != e && MidLane(o) ? o : null; }
            foreach (var first in map.edges)
            {
                if (!MidLane(first) || seen.Contains(first.index)) continue;
                // the lane from side street to side street: over the plain joints of the map
                var e = first; bool fwd = true; for (int guard = 0; guard < 200; guard++) { int n = fwd ? e.a : e.b; var o = Next(e, n); if (o == null || o == first) break; fwd = o.b == n; e = o; }
                chain.Clear(); for (int guard = 0; guard < 400 && e != null && seen.Add(e.index); guard++) { chain.Add((e, fwd)); int n = fwd ? e.b : e.a; var o = Next(e, n); if (o == null) break; fwd = o.a == n; e = o; }
                float len = 0f; foreach (var c in chain) len += c.e.length; var A = chain[0]; var Z = chain[chain.Count - 1];
                float Out(CityMap.Edge x, bool atA) { float d = t.TrimAt(x, atA ? x.a : x.b) + 1f, pk = CentrePocketM(x, atA); return pk > 0f ? Mathf.Max(d, pk + 6f) : d; }   // (none where the lane is one direction's own turn lane)
                float d0 = Out(A.e, A.fwd), end = len - Out(Z.e, !Z.fwd), run = 0f;
                // (LANES-144) only where the strip is two-way: each such stretch between two left-turn lanes or hatched ones is a lane of its own (CityMeshes.MidStrip.cs)
                var taken = new List<(float a, float b)>(); foreach (var c in chain) { var l = StripsOf(c.e); if (l != null) foreach (var p in l) if (p.kind != 20) taken.Add(c.fwd ? (run + p.s0, run + p.s1) : (run + c.e.length - p.s1, run + c.e.length - p.s0));
                    float pa = CentrePocketM(c.e, c.fwd), pb = CentrePocketM(c.e, !c.fwd); if (pa > 0f) taken.Add((run, run + pa + 6f)); if (pb > 0f) taken.Add((run + c.e.length - pb - 6f, run + c.e.length));   // (a left-turn lane at a plain joint in the middle of the chain: Eastway Drive e16876 had both arrows in it)
                    run += c.e.length; }
                taken.Sort((x, y) => x.a.CompareTo(y.a)); taken.Add((end, end + 1f));
                foreach (var g in taken)
                {
                    float d1 = Mathf.Min(g.a, end), room = d1 - d0; float from = d0; d0 = Mathf.Max(d0, g.b); if (room < TwltlArrowMinM) continue;
                    if (room < 100f) { MidPair(map, t, chain, 0.5f * (from + d1), from, d1); continue; }
                    for (float s = from + MidArrowFirst; s <= d1 - MidArrowLast; s += MidArrowEvery) MidPair(map, t, chain, s, from, d1);
                }
            }
        }
        /// <summary>One pair at this place of the lane, or up to 12 m beside it where the lanes change there.</summary>
        static void MidPair(CityMap map, Trims t, List<(CityMap.Edge e, bool fwd)> chain, float at, float d0, float d1)
        {
            foreach (float off in midTry)
            {
                float s = at + off; if (s < d0 + 6f || s > d1 - 6f) continue; foreach (var (e, fwd) in chain)
                {
                    if (s > e.length) { s -= e.length; continue; }
                    float q = fwd ? s : e.length - s, lat = PlusOf(e) - (RoadProfiles.All[e.profile].shl + (e.lsNB + 0.5f) * RoadProfiles.LaneM); bool Lay() => Group(map, t, e, q - 0.5f * MidArrowGapM, true, lat, -1, 1f, "TWLTL arrow", false) && Group(map, t, e, q + 0.5f * MidArrowGapM, false, lat, -1, 1f, "TWLTL arrow", false);
                    if (e.index == 2800 || e.index == 18850) break;   // Remount Road, McLean Road: one direction's turn lane in the photograph, a two-way strip in the data
                    if (!TwoWayAt(e, q - 6f) || !TwoWayAt(e, q) || !TwoWayAt(e, q + 6f)) break;
                    bool was = groupDryRun, ok; groupDryRun = true; try { ok = Lay(); } finally { groupDryRun = was; }
                    if (!ok) break; if (Lay()) { MarkStats.twltlPairs++; MidPairs.Add((e.index, q)); } return;
                }
            }
            MidMissed++;
        }
        /// <summary>The middle strip is a two-way turn lane here: open over its whole width and in no direction's own turn lane.</summary>
        static bool TwoWayAt(CityMap.Edge e, float s)
        {
            if (!MidStripOn) return true; s = Mathf.Clamp(s, 0f, e.length); if (StripKindAt(e, s) != 20 || s < CentrePocketM(e, true) || s > e.length - CentrePocketM(e, false)) return false;
            var lay = LineModel.LayoutOf(e); stYs.Clear(); for (int k = 0; k < lay.m.Length; k++) if (lay.kind[k] == LineModel.KYellow || lay.kind[k] == LineModel.KYellowDash) stYs.Add(k);
            if (stYs.Count != 4) return true; stYs.Sort((p, q) => lay.m[p].CompareTo(lay.m[q])); return StripWide(e, stYs, s) > Mathf.Abs(lay.m[stYs[3]] - lay.m[stYs[0]]) - 0.3f;
        }
        static readonly List<int> stYs = new List<int>(4);
        static readonly float[] midTry = { 0f, 4f, -4f, 8f, -8f, 12f, -12f }; public static int MidMissed; public static readonly List<(int edge, float s)> MidPairs = new List<(int edge, float s)>();
        static void TwltlArrows(CityMap map, Trims t)
        {
            if (MidArrowsOn) { MidArrows(map, t); return; }
            if (!LineModel.RoadLinesOn) return;
            foreach (var e in map.edges)
            {
                if (e.a == e.b || e.oneway || e.link || !e.hasLset || (e.lsFlags & 1) == 0 || e.lsCentre != 2 || e.lsHatch || CityTier.Of(e) > 2) continue;
                var pr = RoadProfiles.All[e.profile];
                float d0 = t.TrimAt(e, e.a) + 1f, d1 = e.length - t.TrimAt(e, e.b) - 1f;
                float pkA = CentrePocketM(e, true), pkB = CentrePocketM(e, false);   // (LANES-8) none where the lane is one direction's own
                if (pkA > 0f) d0 = Mathf.Max(d0, pkA + 6f); if (pkB > 0f) d1 = Mathf.Min(d1, e.length - pkB - 6f);
                float drawn = d1 - d0;
                if (drawn < TwltlArrowMinM) continue;
                // the centre lane's centre, m from the plus edge (RoadProfiles.LinesFor)
                float m = pr.shl + e.lsNB * RoadProfiles.LaneM + 0.5f * RoadProfiles.LaneM;
                float lat = PlusOf(e) - m;
                int n = Mathf.Max(1, Mathf.FloorToInt(drawn / TwltlArrowStepM));
                for (int i = 0; i < n; i++)
                {
                    float sMid = d0 + drawn * (i + 0.5f) / n;
                    // back to back: the a->b arrow ends half the gap before the middle, the b->a arrow half past it
                    bool a = Group(map, t, e, sMid - 0.5f * TwltlArrowGapM, true, lat, -1, 1f, "TWLTL arrow", false);
                    bool b = Group(map, t, e, sMid + 0.5f * TwltlArrowGapM, false, lat, -1, 1f, "TWLTL arrow", false);
                    if (a || b) MarkStats.twltlPairs++;
                }
            }
        }

        static bool AuxActive(CityMap.Edge e, float s) =>
            (LineModel.AuxWidth(e, s, 1) > 1e-3f && !(BayMarksOn && BayAuxAt(e, s))) || LineModel.AuxWidth(e, s, -1) > 1e-3f;
        // (c7roads round 4) a bay's aux lane widens the median side outside the lanes a turn-only group is placed in
        // (PlusOf is the edge's own extent): the group stands beside it (80 lost its right-turn ONLY to the U-turn bay)
        /// <summary>An aux lane other than the left-turn pocket's.</summary>
        static bool AuxActiveBesidePocket(CityMap.Edge e, float s, float pocketW) =>
            LineModel.AuxWidth(e, s, 1) > pocketW + 1e-3f || LineModel.AuxWidth(e, s, -1) > 1e-3f;

        // ================================================================
        //  Yield lines (shark teeth) where a tier-1 link ends at a yield
        // ================================================================

        // ================================================================
        //  Crosswalks (roads pass L7, owner Q5 a)
        // ================================================================

        /// <summary>Continental crosswalk bars (0.6 m, 0.6 m apart, along the
        /// travel) across each crosswalk arm's whole pavement, CrossInsetM
        /// out from the junction's patch and CrossWideM wide; the lines stop
        /// short of it at the stop bar (MUTCD 3B.18 / 3B.16).</summary>
        static void CrosswalkMarks(CityMap map, Trims t)
        {
            if (!CitySignals.CrosswalksOn) return;
            const float bar = 0.6f, gap = 0.6f, edgeIn = 0.3f;
            foreach (var cw in CitySignals.Crosswalks(map, t))
            {
                // (road-surface round 2) a measured junction's marks are the measure's (the rule's stop bars stand down
                // there too: CitySignals.Furnish); a crosswalk pick is not in the socket yet
                if (RoadSurfaceOn && JunctionSurfaces.MeasuredNode(cw.node)) continue;
                var e = map.edges[cw.edge];
                float sLo = Mathf.Min(cw.sNear, cw.sFar), sHi = Mathf.Max(cw.sNear, cw.sFar);
                LineModel.Extents(e, 0.5f * (sLo + sHi), out float eM, out float eP);
                float lo = -eM + edgeIn, hi = eP - edgeIn;
                int nB = Mathf.FloorToInt((hi - lo + gap) / (bar + gap));
                if (nB < 2) { MarkStats.crosswalksSkipped++; continue; }
                float start = 0.5f * (lo + hi) - 0.5f * (nB * bar + (nB - 1) * gap);
                var pieces = new List<Vector2[]>(nB); bool onTop = cw.twin == -2 || CitySignals.CpOnFan(map, t, cw);
                if (onTop) { }   // (MEDIANS-1222) CitySignals.CpFanPaint lays the whole of it
                else if (DotTwoLines(e))
                {
                    // DOT-1: below class 2, two transverse lines (0.3 m) at the crosswalk's edges (MUTCD 3B.18)
                    const float tl = 0.3f;
                    pieces.Add(new[] { new Vector2(lo, sLo), new Vector2(hi, sLo), new Vector2(hi, sLo + tl), new Vector2(lo, sLo + tl) });
                    pieces.Add(new[] { new Vector2(lo, sHi - tl), new Vector2(hi, sHi - tl), new Vector2(hi, sHi), new Vector2(lo, sHi) });
                    CitySignals.Dot.twoLines++;
                }
                else
                for (int i = 0; i < nB; i++)
                {
                    float x0 = start + i * (bar + gap); if (CitySignals.CpTwins(map, cw, x0 + 0.5f * bar)) continue;
                    if (cw.k != 0f) { float k0 = cw.k * x0, k1 = cw.k * (x0 + bar); pieces.Add(new[] { new Vector2(x0, sLo + k0), new Vector2(x0 + bar, sLo + k1), new Vector2(x0 + bar, sHi + k1), new Vector2(x0, sHi + k0) }); continue; }
                    pieces.Add(new[] { new Vector2(x0, sLo), new Vector2(x0 + bar, sLo), new Vector2(x0 + bar, sHi), new Vector2(x0, sHi) });
                }
                if (!onTop && pieces.Count == 0) { MarkStats.crosswalksSkipped++; continue; }   // (LANES-144) the other half's bars lie on every one of these
                // (MEDIANS-1222) a slanted crosswalk: its rows break at every bar's corners, its stretch reaches from the first to the last
                float[] kb = null; if (cw.k != 0f && !onTop && !DotTwoLines(e)) { var q = new List<float>(); foreach (var pc in pieces) foreach (var v in pc) q.Add(v.y); q.Sort(); sLo = q[0]; sHi = q[q.Count - 1]; var o = new List<float>(); foreach (float v in q) if (o.Count == 0 || v - o[o.Count - 1] > 0.02f) o.Add(v); if (sHi - o[o.Count - 1] > 1e-4f) o.Add(sHi); kb = o.ToArray(); }
                var tg = e.TangentAt(0.5f * (sLo + sHi));
                if (!onTop) AddMark(new PaintMark { style = MkGlyph, edge = e.index, s0 = sLo, s1 = sHi, pieces = pieces, bps = kb ?? (DotTwoLines(e) ? new[] { sLo, sLo + 0.3f, sHi - 0.3f, sHi } : new[] { sLo, sHi }), what = "crosswalk",
                                        hdg = Mathf.Repeat(Mathf.Atan2(tg.x, tg.y) * Mathf.Rad2Deg, 360f) });
                // every line stops at the stop bar (the patch side of it is the crosswalk's)
                bool atA = e.a == cw.node;
                float mouth = atA ? t.atA[e.index] : e.length - t.atB[e.index]; if (LineToBarOn && (atA ? cw.sStop < mouth : cw.sStop > mouth)) mouth = atA ? 0f : e.length;   // (LANES 12-25) a stop bar inside the mouth: the lines are off from the bar toward the crossing, not from the bar back to the mouth (Queens Road at n10797 lost 45 ft of them)
                float oLo = Mathf.Min(mouth, cw.sStop), oHi = Mathf.Max(mouth, cw.sStop);
                var lay = LineModel.LayoutOf(e);
                // (LANES-13) with a lane plan on the lines of the lanes that leave come up to the crosswalk itself: they have no stop bar
                float dLo = oLo, dHi = oHi, midL = float.NaN;
                if (LanePhaseOn && lay != null)
                {
                    if (atA) dHi = Mathf.Min(oHi, sHi + 0.25f); else dLo = Mathf.Max(oLo, sLo - 0.25f);
                    float yLo = float.MaxValue, yHi = float.MinValue;
                    for (int k = 0; k < lay.kind.Length; k++) if (lay.kind[k] == LineModel.KYellow || lay.kind[k] == LineModel.KYellowDash) { yLo = Mathf.Min(yLo, lay.m[k]); yHi = Mathf.Max(yHi, lay.m[k]); }
                    if (yLo <= yHi) midL = 0.5f * (yLo + yHi);
                }
                for (int k = 0; lay != null && k < lay.kind.Length; k++)
                {
                    bool leaves = LanePhaseOn && (e.oneway ? atA : !float.IsNaN(midL) && lay.kind[k] != LineModel.KYellow && lay.kind[k] != LineModel.KYellowDash && (lay.m[k] > midL) == atA);
                    AddMark(new PaintMark { style = MkOff, edge = e.index, s0 = leaves ? dLo : oLo, s1 = leaves ? dHi : oHi, k = k, what = "crosswalk" });
                }
                MarkStats.crosswalks++; MarkStats.crosswalkBars += nB;
            }
        }

        /// <summary>(MEDIANS-1222) With the crosswalk plan on, an arm's lines end at its stop bar also where the bar stands far out without a crosswalk
        /// (at the map's own tag), and a short piece of road between a junction and the joint its crosswalk stands behind has none.</summary>
        static void BarLineEnds(CityMap map, Trims t)
        {
            if (!CrossPlanOn || !CitySignals.CrosswalksOn) return;
            void Off(CityMap.Edge e, float a, float b) { var lay = LineModel.LayoutOf(e); for (int k = 0; lay != null && k < lay.kind.Length; k++) AddMark(new PaintMark { style = MkOff, edge = e.index, s0 = Mathf.Min(a, b), s1 = Mathf.Max(a, b), k = k, what = "stop bar" }); }
            foreach (var j in CitySignals.All(map, t))
            {
                if (!j.signal || j.approaches == null) continue;
                foreach (var a in j.approaches) { var e = map.edges[a.edge]; if (CitySignals.CpHasWalk(e, a.node)) continue; float back = CitySignals.CrosswalkStopBack(map, t, e, a.node); if (back <= 0f) continue; float m = t.TrimAt(e, a.node); if (LineToBarOn && (e.a == a.node ? a.sStop < m : a.sStop > e.length - m)) m = 0f; Off(e, e.a == a.node ? m : e.length - m, a.sStop); }
            }
            foreach (var e in map.edges) if (CitySignals.CpStub(e.index)) Off(e, 0f, e.length);
            // the road between a divided road's halves is the junction: no yellow line, no lane line across it (the photos show at most the dotted guide lines)
            if (MouthPlanOn) foreach (var e in map.edges) if (SpInsideSignal(map, t, e)) Off(e, 0f, e.length);
        }
        /// <summary>Does the short piece behind this joint, inside the junction, carry the map's own lane arrows (they are then laid on this arm)?</summary>
        static bool CpStubArrows(CityMap map, CityMap.Edge e, int nd)
        {
            if (!TurnLanesOn) return false;
            foreach (int oi in map.nodeEdges[nd]) { var o = map.edges[oi]; if (oi == e.index || !CitySignals.CpInside(o)) continue; bool fw = o.a == nd; if (o.oneway && !fw) continue; var tl = TurnLanesOf(o, fw); if (tl == null) continue; TurnOnly(o, out _, out _, out int nF, out int nB, out _); if (tl.Length == (fw ? nF : nB)) return true; }
            return false;
        }

        static void YieldMarks(CityMap map, Trims t)
        {
            int nn = map.nodes.Length;
            // controlled nodes: a stop or signal there, or a signal within 40 m
            var ctl = new bool[nn]; var sig = new bool[nn]; var yieldTag = new HashSet<long>();
            if (map.nodeControl != null)
                for (int i = 0; i < nn && i < map.nodeControl.Length; i++) { ctl[i] = (map.nodeControl[i] & 6) != 0; sig[i] = map.nodeControl[i] == 4; }
            if (map.tagged != null)
                foreach (var tg in map.tagged)
                {
                    if (tg.edge < 0 || tg.edge >= map.edges.Length) continue;
                    var e = map.edges[tg.edge];
                    float d0 = tg.s, d1 = e.length - tg.s;
                    if (Mathf.Min(d0, d1) > 30f) continue;
                    int n = d0 <= d1 ? e.a : e.b;
                    if (tg.kind == 4) { ctl[n] = true; sig[n] = true; }
                    else if (tg.kind == 2) ctl[n] = true;
                    else if (tg.kind == 1) yieldTag.Add(((long)tg.edge << 1) | (n == e.b ? 1L : 0L));
                }
            var near = (bool[])ctl.Clone();
            foreach (var e in map.edges)
            {
                if (e.a == e.b || e.length > 40f) continue;
                if (sig[e.a]) near[e.b] = true;
                if (sig[e.b]) near[e.a] = true;
            }
            float cos35 = Mathf.Cos(35f * Mathf.Deg2Rad);
            foreach (var e in map.edges)
            {
                if (e.a == e.b || !e.link || !e.oneway || CityTier.Of(e) > 2) continue;   // tiers 1 and 2 (L8: A13 for T2)
                int n = e.b;
                if (map.nodeEdges[n].Count < 3) continue;
                if (ZoneAt(e.index, n) != null || IpTurnBay(map, e)) continue;
                bool tagged = yieldTag.Contains(((long)e.index << 1) | 1L) || (map.nodeControl != null && n < map.nodeControl.Length && (map.nodeControl[n] & 1) != 0);
                if (near[n]) continue;
                // it enters a street (not a freeway, not only other links)
                bool street = false, freeway = false;
                var dIn = -OutDir(e, n);   // travel into the node
                float bestCos = -1f;
                foreach (int oi in map.nodeEdges[n])
                {
                    if (oi == e.index) continue;
                    var o = map.edges[oi];
                    if (o.cls >= 5 && !o.link) freeway = true;
                    if (!o.link) street = true;
                    bestCos = Mathf.Max(bestCos, Vector2.Dot(dIn, OutDir(o, n)));
                }
                if (freeway || !street) continue;
                // a merge at a shallow angle is not a yield (DOT practice) unless tagged
                if (!tagged && bestCos >= cos35) continue;
                float sEnd = e.length - t.TrimAt(e, n);
                // a link clipped onto a mitred road ends where it meets that
                // road's pavement, not at the node on its centre line
                if (t.mitre[n] && t.BranchAt(e, n) >= 0)
                {
                    float best = -1f;
                    for (float d = 0f; d <= Mathf.Min(60f, e.length - 1f); d += 0.5f)
                    {
                        var p = e.PointAt(e.length - d);
                        bool clear = true;
                        foreach (int hx in new[] { t.throughA[n], t.throughB[n], t.BranchAt(e, n) })
                        {
                            if (hx < 0) continue;
                            var H = map.edges[hx];
                            if (DistTo(H, p) < H.HalfMax + 0.3f) { clear = false; break; }
                        }
                        if (clear) { best = e.length - d; break; }
                    }
                    if (best < 0f) { MarkStats.yieldsSkipped++; continue; }
                    sEnd = Mathf.Min(sEnd, best);
                }
                float sB = sEnd - 0.5f, sA = sB - 0.6f;
                if (sA < t.TrimAt(e, e.a) + 1f) { MarkStats.yieldsSkipped++; continue; }
                LineModel.LinesAt(e, sA, markLines);
                var lay = LineModel.LayoutOf(e);
                float lo = float.NaN, hi = float.NaN;
                foreach (var l in markLines)
                {
                    if (lay.kind[l.k] == LineModel.KEdgeM) lo = l.lat + lay.half;
                    if (lay.kind[l.k] == LineModel.KEdgeP) hi = l.lat - lay.half;
                }
                if (float.IsNaN(lo) || float.IsNaN(hi))
                {
                    LineModel.Extents(e, sA, out float eM, out float eP);
                    lo = -eM + e.shr; hi = eP - e.shl;
                }
                lo += 0.15f; hi -= 0.15f;
                const float baseW = 0.45f, toothGap = 0.15f;
                int nT = Mathf.FloorToInt((hi - lo + toothGap) / (baseW + toothGap));
                if (nT < 2) { MarkStats.yieldsSkipped++; continue; }
                float start = 0.5f * (lo + hi) - 0.5f * (nT * baseW + (nT - 1) * toothGap);
                var pieces = new List<Vector2[]>(nT);
                for (int i = 0; i < nT; i++)
                {
                    float x0 = start + i * (baseW + toothGap);
                    // the base at the junction side, the point toward the driver
                    pieces.Add(new[] { new Vector2(x0, sB), new Vector2(x0 + baseW, sB), new Vector2(x0 + 0.5f * baseW, sA) });
                }
                var ty = e.TangentAt(sB);
                AddMark(new PaintMark { style = MkGlyph, edge = e.index, s0 = sA, s1 = sB, pieces = pieces, bps = new[] { sA, sB }, what = tagged ? "yield (tagged)" : "yield",
                                        hdg = Mathf.Repeat(Mathf.Atan2(ty.x, ty.y) * Mathf.Rad2Deg, 360f) });
                MarkStats.yields++;
                if (tagged) MarkStats.yieldsTagged++;
            }
        }

        static float DistTo(CityMap.Edge H, Vector2 p)
        {
            float best = float.MaxValue;
            for (int i = 0; i + 1 < H.pts.Length; i++)
            {
                Vector2 a = H.pts[i], d = H.pts[i + 1] - a;
                float L2 = d.sqrMagnitude;
                float u = L2 > 1e-8f ? Mathf.Clamp01(Vector2.Dot(p - a, d) / L2) : 0f;
                best = Mathf.Min(best, (p - (a + d * u)).magnitude);
            }
            return best;
        }

        // ================================================================
        //  The builder's side
        // ================================================================

        /// <summary>After SamplePositions' dedupe, before the zones': a
        /// section where each line mark starts and ends, so the span that
        /// changes a line changes it exactly there.</summary>
        static void MarkForcedSamples(CityMap map, Trims trims, CityMap.Edge e, float sMin, float sMax)
        {
            if (!MarksOn) return;
            EnsureMarks(map, trims);
            var l = MarksOf(e.index);
            if (l == null) return;
            bool added = false;
            foreach (var m in l)
            {
                if (m.style == MkGlyph) continue;
                for (int q = 0; q < 2; q++)
                {
                    float s = q == 0 ? m.s0 : m.s1;
                    if (s <= sMin + 0.3f || s >= sMax - 0.3f) continue;
                    bool close = false;
                    foreach (float v in sampleS) if (Mathf.Abs(v - s) < 0.3f) { close = true; break; }
                    if (close) continue;
                    sampleS.Add(s); added = true;
                }
            }
            if (added) sampleS.Sort();
        }

        static readonly List<PaintMark> spanMarks = new List<PaintMark>(8);

        /// <summary>The marks a span draws: line marks whose range holds its
        /// middle, glyphs that overlap it.</summary>
        static bool SpanMarks(CityMap.Edge e, float sA, float sB)
        {
            spanMarks.Clear();
            if (!MarksOn) return false;
            var l = MarksOf(e.index);
            if (l == null) return false;
            float mid = 0.5f * (sA + sB);
            foreach (var m in l)
            {
                if (m.style == MkGlyph) { if (m.s1 > sA + 1e-4f && m.s0 < sB - 1e-4f) spanMarks.Add(m); }
                else if (mid >= m.s0 && mid <= m.s1) spanMarks.Add(m);
            }
            return spanMarks.Count > 0;
        }

        static byte SpanOverride(int k)
        {
            foreach (var m in spanMarks) if (m.k == k && (m.style <= MkDW || m.style == MkYS)) return m.style;
            return 255;
        }

        const float CHHalf = 0.10f, DWHalf = 0.10f, DWPeriod = 3.6576f, DWDash = 0.9144f;

        /// <summary>A column of a marked span: laterals at A and B; kind 0 a
        /// texture line (uL..uR), 1 a texture line cut into 10 ft dashes, 2
        /// solid white, 3 wide dotted white.</summary>
        struct MCol { public float loA, hiA, loB, hiB, uL, uR; public byte kind; public int k; public bool extra; }
        static readonly List<MCol> mcols = new List<MCol>(24);
        static readonly List<LineModel.LineAt> rawA = new List<LineModel.LineAt>(16), rawB = new List<LineModel.LineAt>(16);
        static readonly List<float> subT = new List<float>(32);
        static readonly List<(float la0, float la1, float lb0, float lb1, float u)> ivs = new List<(float, float, float, float, float)>(16);

        static bool FindLat(List<LineModel.LineAt> ls, int k, out float lat)
        {
            foreach (var l in ls) if (l.k == k) { lat = l.lat; return true; }
            lat = 0f; return false;
        }

        static Vector3 ColAt(in Section c, float lL, float lR, float lat, float aS, Vector2 along)
        {
            float t = lR - lL > 1e-4f ? Mathf.Clamp01((lat - lL) / (lR - lL)) : 0.5f;
            if (c.zoneEnd) return Vector3.Lerp(c.L, c.R, t);
            var q = c.P + c.right * lat + (c.s <= aS ? -along : along);   // (ROADS-1C: the paint keeps its 2 mm reach, as PC133)
            float y = Mathf.Lerp(c.L.y, c.R.y, t);
            return new Vector3(q.x - tileOrigin.x, y, q.y - tileOrigin.z);
        }

        /// <summary>
        /// A span with marks on it, drawn as columns (the caller has its model
        /// lines in <see cref="spanLines"/>): the model's lines (a mark may
        /// remove one, make it solid, white CH or wide dotted), the marks' own
        /// lines, and the pavement between - subdivided where a glyph lies in
        /// it. Returns the quads drawn.
        /// </summary>
        /// <summary>(road forks 12-05, rule 1) An aux run that carries two or more lanes (a two-lane exit's lanes
        /// between the node and the nose, a double turn bay): the lane lines BETWEEN its lanes, broken white, each
        /// only where the lane beyond it has its width (rule 4). Before, the run had the one line at the through
        /// lanes' edge and its lanes ran unmarked into the ramp's own lane line.</summary>
        static void AuxLaneLines(CityMap.Edge e, float sA, float sB, PaintMark m, float la, float lb, float PH, float wHi, float wLo)
        {
            if (!LineModel.ForkLinesOn || m.lanes < 2) return;
            float wa = LineModel.AuxLineShift(e, sA, m.side), wb = LineModel.AuxLineShift(e, sB, m.side);
            // (forks2) the lane lines stay on their lanes: only the edge line rides the nose fillet
            wa -= LineModel.AuxFilletAt(e, sA, m.side); wb -= LineModel.AuxFilletAt(e, sB, m.side);
            for (int j = 1; j < m.lanes; j++)
            {
                // (follow-up) counted from the OUTER edge line inward, as the stem's and the ramp's own lane lines are laid
                // from their edge lines: where the aux run is wider than its lanes (a shoulder's difference at the node)
                // a line counted from the through edge stood 1.3 m beside the stem's lane line it continues
                float oa = wa - j * RoadProfiles.LaneM, ob = wb - j * RoadProfiles.LaneM;
                float least = (m.open ? 0.5f : 0.6f) * RoadProfiles.LaneM - (m.open ? 0.02f : 0f);
                if (!m.mirror && (oa < least || ob < least)) break;
                mcols.Add(new MCol { loA = la + m.side * oa - PH, hiA = la + m.side * oa + PH, loB = lb + m.side * ob - PH, hiB = lb + m.side * ob + PH, kind = 1, uL = wHi, uR = wLo, k = -1, extra = true });
                MarkStats.auxLaneLines++;
            }
        }

        static int EmitMarked(Bucket bk, CityMap.Edge e, in Section A, in Section B, float v0, float v1,
                              LineModel.Layout lay, LineModel.Layout tex, float latLA, float latRA, float latLB, float latRB)
        {
            float tw = tex.texW, PH = lay.half;
            int jw = LineOfKind(tex, LineModel.KEdgeM);
            if (jw < 0) jw = 0;
            float wHi = (tex.x1[jw] + 0.5f) / tw, wLo = (tex.x0[jw] + 0.5f) / tw;
            int jy = LineOfKind(tex, LineModel.KYellow);
            float yHi = jy >= 0 ? (tex.x1[jy] + 0.5f) / tw : wHi, yLo = jy >= 0 ? (tex.x0[jy] + 0.5f) / tw : wLo;
            // (road-surface round 2) a fitted one-way's yellow paint: its texture's yellow left edge line
            if (jy < 0 && !tex.twoWay && RoadSurfaceOn && JunctionMeasures.FitOf(e.index) != null)
            {
                int je = LineOfKind(tex, LineModel.KEdgeP);
                if (je >= 0) { yHi = (tex.x1[je] + 0.5f) / tw; yLo = (tex.x0[je] + 0.5f) / tw; }
            }
            mcols.Clear(); float sA9 = A.s, sB9 = B.s;
            void Add(float la0, float la1, float lb0, float lb1, byte kind, float uL, float uR, int k, bool extra)
            {
                if (SpRibbonJump(sA9, sB9, 0.5f * (la0 + la1), 0.5f * (lb0 + lb1))) return;   // (ROADSALL) a line that changes its place at one station
                mcols.Add(new MCol { loA = la0, hiA = la1, loB = lb0, hiB = lb1, kind = kind, uL = uL, uR = uR, k = k, extra = extra });
            }
            foreach (var sl in spanLines)
            {
                byte ov = SpanOverride(sl.k);
                if (ov == MkOff || ov == MkCH) continue;
                if (ov == MkLS && SpanExpress(sl.k)) { Add(sl.latA - ExpressHalf - PH, sl.latA - ExpressHalf + PH, sl.latB - ExpressHalf - PH, sl.latB - ExpressHalf + PH, 2, wHi, wLo, sl.k, false); Add(sl.latA + ExpressHalf - PH, sl.latA + ExpressHalf + PH, sl.latB + ExpressHalf - PH, sl.latB + ExpressHalf + PH, 2, wHi, wLo, sl.k, true); continue; }   // (LANES 145)
                if (ov == MkLS) { Add(sl.latA - PH, sl.latA + PH, sl.latB - PH, sl.latB + PH, 2, wHi, wLo, sl.k, false); continue; }
                if (ov == MkYS)
                {
                    if (jy >= 0) MarkStats.ysDrawn++; else MarkStats.ysFallback++;
                    (jy >= 0 ? YsDrawnKeys : YsFallbackKeys)?.Add(((long)e.index << 8) | (uint)sl.k);
                }
                if (ov == MkYS && jy >= 0) { Add(sl.latA - PH, sl.latA + PH, sl.latB - PH, sl.latB + PH, 2, yHi, yLo, sl.k, false); continue; }
                if (ov == MkDW)
                {
                    // round 4 (MUTCD 3B.09): a dotted extension takes the colour of
                    // the line it extends - a yellow line's from the yellow texels
                    // (a one-way texture's yellow left edge is its KEdgeP column)
                    float dHi = wHi, dLo = wLo;
                    byte lk = lay.kind[sl.k];
                    bool white = false; foreach (var m in spanMarks) if (m.k == sl.k && m.style == MkDW) { white = m.what == StripOpens; break; }   // (LANES 12-25: a turn lane that opens out of the yellow line)
                    if (!white && (lk == LineModel.KYellow || lk == LineModel.KYellowDash))
                    {
                        int jj = jy >= 0 ? jy : (!tex.twoWay ? LineOfKind(tex, LineModel.KEdgeP) : -1);
                        if (jj >= 0) { dHi = (tex.x1[jj] + 0.5f) / tw; dLo = (tex.x0[jj] + 0.5f) / tw; }
                    }
                    Add(sl.latA - DWHalf, sl.latA + DWHalf, sl.latB - DWHalf, sl.latB + DWHalf, 3, dHi, dLo, sl.k, false);
                    continue;
                }
                float uHi = (lay.srcM[sl.k] + PH) / lay.W, uLo = (lay.srcM[sl.k] - PH) / lay.W;
                Add(sl.latA - PH, sl.latA + PH, sl.latB - PH, sl.latB + PH, (byte)(lay.synth[sl.k] ? 1 : 0), uHi, uLo, sl.k, false);
            }
            bool raw = false;
            bool glyphs = false;
            foreach (var m in spanMarks)
            {
                if (m.style == MkCH)
                {
                    if (!raw) { LineModel.LinesAt(e, A.s, rawA); LineModel.LinesAt(e, B.s, rawB); raw = true; }
                    if (!FindLat(rawA, m.k, out float la) || !FindLat(rawB, m.k, out float lb)) continue;
                    Add(la - CHHalf, la + CHHalf, lb - CHHalf, lb + CHHalf, 2, wHi, wLo, m.k, false);
                }
                else if (m.style == MkAuxDW)
                {
                    float la = AuxThroughLat(e, A.s, m.side), lb = AuxThroughLat(e, B.s, m.side);
                    if (float.IsNaN(la) || float.IsNaN(lb)) continue;
                    float da = la, db = lb;
                    if (m.mirror)
                    {
                        // the exit lanes' line to the through lanes: its lanes' widths in from the outer edge line
                        float wa = LineModel.AuxLineShift(e, A.s, m.side) - LineModel.AuxFilletAt(e, A.s, m.side), wb = LineModel.AuxLineShift(e, B.s, m.side) - LineModel.AuxFilletAt(e, B.s, m.side);
                        da = la + m.side * (wa - m.lanes * RoadProfiles.LaneM); db = lb + m.side * (wb - m.lanes * RoadProfiles.LaneM);
                    }
                    Add(da - DWHalf, da + DWHalf, db - DWHalf, db + DWHalf, 3, wHi, wLo, -1, true);
                    AuxLaneLines(e, A.s, B.s, m, la, lb, PH, wHi, wLo);
                }
                else if (m.style == MkAuxLS)
                {
                    // a left-turn pocket's lane line: solid white at the through lanes' edge
                    float la = AuxThroughLat(e, A.s, m.side), lb = AuxThroughLat(e, B.s, m.side);
                    if (float.IsNaN(la) || float.IsNaN(lb)) continue;
                    Add(la - PH, la + PH, lb - PH, lb + PH, 2, wHi, wLo, -1, true);
                    AuxLaneLines(e, A.s, B.s, m, la, lb, PH, wHi, wLo);
                }
                else if (m.style == MkGoreCH)
                {
                    float la = GoreLat(m, e, A.s), lb = GoreLat(m, e, B.s);
                    // never inside the through lanes: where N was nudged toward the
                    // node the ramp's lane edge still lies a little inside the host's
                    // line - the two are one line there, the V's point
                    foreach (var h in spanMarks)
                    {
                        if (h.style != MkCH || h.zone != m.zone || h.k < 0) continue;
                        if (!raw) { LineModel.LinesAt(e, A.s, rawA); LineModel.LinesAt(e, B.s, rawB); raw = true; }
                        if (FindLat(rawA, h.k, out float ha) && FindLat(rawB, h.k, out float hb))
                        { la = GoreDrawn(m, e, A.s, ha); lb = GoreDrawn(m, e, B.s, hb); }
                        break;
                    }
                    Add(la - CHHalf, la + CHHalf, lb - CHHalf, lb + CHHalf, 2, wHi, wLo, -1, true);
                }
                else if (m.style == MkBand)
                {
                    // (road-surface round 2) the fitted lanes' left line (beside a bay; a painted median's second yellow)
                    if (!JunctionMeasures.BandLeft(e, A.s, out float la, out _) || !JunctionMeasures.BandLeft(e, B.s, out float lb, out _)) continue;
                    la += m.off; lb += m.off;
                    if (m.yellow) Add(la - PH, la + PH, lb - PH, lb + PH, 2, yHi, yLo, -1, true);
                    else Add(la - PH, la + PH, lb - PH, lb + PH, 2, wHi, wLo, -1, true);
                }
                else if (m.style == MkPick)
                {
                    // (road-surface round 2) a picked line of paint
                    if (m.pick == null || !m.pick.At(A.s, out float la, out _) || !m.pick.At(B.s, out float lb, out _)) continue;
                    byte pk = m.pick.kind;
                    if (pk == JunctionMeasures.LkYellow2)
                    {
                        Add(la - 0.12f - PH, la - 0.12f + PH, lb - 0.12f - PH, lb - 0.12f + PH, 2, yHi, yLo, -1, true);
                        Add(la + 0.12f - PH, la + 0.12f + PH, lb + 0.12f - PH, lb + 0.12f + PH, 2, yHi, yLo, -1, true);
                    }
                    else if (pk == JunctionMeasures.LkYellow) Add(la - PH, la + PH, lb - PH, lb + PH, 2, yHi, yLo, -1, true);
                    else if (pk == JunctionMeasures.LkBroken) Add(la - PH, la + PH, lb - PH, lb + PH, 1, wHi, wLo, -1, true);
                    else Add(la - PH, la + PH, lb - PH, lb + PH, 2, wHi, wLo, -1, true);
                }
                else if (m.style == MkGlyph) glyphs = true;
            }
            // inside the drawn ribbon only
            int w = 0;
            for (int i = 0; i < mcols.Count; i++)
            {
                var c = mcols[i];
                c.loA = Mathf.Max(c.loA, latLA); c.hiA = Mathf.Min(c.hiA, latRA);
                c.loB = Mathf.Max(c.loB, latLB); c.hiB = Mathf.Min(c.hiB, latRB);
                if (c.hiA - c.loA < 0.005f && c.hiB - c.loB < 0.005f) continue;
                // (road forks 12-05, rule 1) a mark's own line that has left this ribbon is not drawn as the hairline
                // its clamp leaves along the pavement edge (the gore's ramp-side line past the host's shoulder: the
                // owner's thin broken line out of the wedge); the ramp's own ribbon paints it from there
                if (LineModel.ForkLinesOn && c.extra && c.kind == 2 && c.hiA - c.loA < 0.04f && c.hiB - c.loB < 0.04f) { MarkStats.slivers++; continue; }
                if (c.hiA < c.loA) c.hiA = c.loA;
                if (c.hiB < c.loB) c.hiB = c.loB;
                mcols[w++] = c;
            }
            mcols.RemoveRange(w, mcols.Count - w);
            mcols.Sort((x, y) => (x.loA + x.hiA + x.loB + x.hiB).CompareTo(y.loA + y.hiA + y.loB + y.hiB));
            w = 0;
            for (int i = 0; i < mcols.Count; i++)
            {
                var c = mcols[i];
                if (w > 0)
                {
                    var p = mcols[w - 1];
                    if (c.loA < p.hiA - 0.002f || c.loB < p.hiB - 0.002f)
                    {
                        if (p.kind == 2 && c.kind == 2)
                        {
                            // (road forks 12-05, rule 2) two solid lines that lie on each other at ONE end of the span
                            // and have parted by the other are a V from one point: each keeps its own column, sharing a
                            // boundary where they meet - their union filled the gore between them for the whole span
                            // (owner 12-05: a filled wedge with a notch)
                            bool ovA = c.loA < p.hiA - 0.002f, ovB = c.loB < p.hiB - 0.002f;
                            if (LineModel.ForkLinesOn && ovA != ovB)
                            {
                                float lo = ovA ? Mathf.Max(p.loA, c.loA) : Mathf.Max(p.loB, c.loB), hi = ovA ? Mathf.Min(p.hiA, c.hiA) : Mathf.Min(p.hiB, c.hiB);
                                if (lo <= hi + 1e-4f)
                                {
                                    float mid = 0.5f * (lo + hi);
                                    if (ovA) { p.hiA = mid; c.loA = mid; } else { p.hiB = mid; c.loB = mid; }
                                    mcols[w - 1] = p; mcols[w++] = c;
                                    MarkStats.vSplit++;
                                    continue;
                                }
                            }
                            p.loA = Mathf.Min(p.loA, c.loA); p.loB = Mathf.Min(p.loB, c.loB);
                            p.hiA = Mathf.Max(p.hiA, c.hiA); p.hiB = Mathf.Max(p.hiB, c.hiB);
                            mcols[w - 1] = p;
                        }
                        else if (p.extra && !c.extra) mcols[w - 1] = c;
                        continue;
                    }
                }
                mcols[w++] = c;
            }
            mcols.RemoveRange(w, mcols.Count - w);

            var along = B.P - A.P;
            along = along.sqrMagnitude > 1e-8f ? along.normalized * ColumnOverlapM : Vector2.zero;
            float plus = PlusOf(e);
            float pA = plus + LineModel.ShiftAt(e, A.s), pB = plus + LineModel.ShiftAt(e, B.s);
            int quads = 0;
            float cA = latLA, cB = latLB;
            for (int i = 0; i <= mcols.Count; i++)
            {
                bool last = i == mcols.Count;
                float nA = last ? latRA : mcols[i].loA, nB = last ? latRB : mcols[i].loB;
                if (nA - cA > 1e-3f || nB - cB > 1e-3f)
                    quads += Pave(bk, e, A, B, latLA, latRA, latLB, latRB, cA, cB, Mathf.Max(cA, nA), Mathf.Max(cB, nB), v0, v1, tex, pA, pB, along, glyphs);
                if (last) break;
                var c = mcols[i];
                switch (c.kind)
                {
                    case 1:
                    {
                        float pL = (tex.bandHi + 0.75f) / tw, pR = (tex.bandLo + 0.25f) / tw; LfBand(tex.bandLo, tex.bandHi, tw, ref pL, ref pR);   // (LINEFIX)
                        TrueBand(tex.W, pL, pR, Mathf.Max(c.hiA - c.loA, c.hiB - c.loB), 0, out pL, out pR);   // (round D, CityMeshes.Joints.cs)
                        quads += StripDashed(bk, A, B, latLA, latRA, latLB, latRB, c.loA, c.loB, c.hiA, c.hiB, c.uL, c.uR, pL, pR, v0, v1);
                        break;
                    }
                    case 3:
                    {
                        float dL = (tex.bandHi + 0.75f) / tw, dR = (tex.bandLo + 0.25f) / tw; LfBand(tex.bandLo, tex.bandHi, tw, ref dL, ref dR);   // (LINEFIX)
                        TrueBand(tex.W, dL, dR, Mathf.Max(c.hiA - c.loA, c.hiB - c.loB), 0, out dL, out dR);   // (round D)
                        quads += Dotted(bk, A, B, latLA, latRA, latLB, latRB, c.loA, c.loB, c.hiA, c.hiB, wHi, wLo, dL, dR, v0, v1, along);
                        break;
                    }
                    default:
                        Strip(bk, A, B, latLA, latRA, latLB, latRB, c.loA, c.loB, c.hiA, c.hiB, c.uL, c.uR, v0, v1);
                        quads++;
                        break;
                }
                cA = Mathf.Max(cA, c.hiA); cB = Mathf.Max(cB, c.hiB);
            }
            RibbonColumnSpans++; RibbonStrips += quads;
            return quads;
        }

        /// <summary>A wide dotted white column: 3 ft of paint in every 12 ft
        /// of chain distance, pavement between.</summary>
        static int Dotted(Bucket bk, in Section A, in Section B, float lLA, float lRA, float lLB, float lRB,
                          float aL, float bL, float aR, float bR, float uLineL, float uLineR, float uPaveL, float uPaveR, float v0, float v1, Vector2 along)
        {
            if (JointStripsOn) { aL -= ColumnOverlapM; bL -= ColumnOverlapM; aR += ColumnOverlapM; bR += ColumnOverlapM; }   // (round D) no T-junction beside the dots
            float aS = A.s;
            Vector3 qAL = ColAt(A, lLA, lRA, aL, aS, along), qBL = ColAt(B, lLB, lRB, bL, aS, along),
                    qBR = ColAt(B, lLB, lRB, bR, aS, along), qAR = ColAt(A, lLA, lRA, aR, aS, along);
            float dA = v0 * RoadVTile, dB = v1 * RoadVTile;
            float lo = Mathf.Min(dA, dB), hi = Mathf.Max(dA, dB);
            breaks.Clear(); breaks.Add(0f);
            if (hi - lo > 1e-4f)
                for (float k = Mathf.Floor(lo / DWPeriod); k * DWPeriod <= hi; k += 1f)
                    for (int q = 0; q < 2; q++)
                    {
                        float d = k * DWPeriod + (q == 0 ? 0f : DWDash);
                        if (d > lo + 1e-4f && d < hi - 1e-4f) breaks.Add((d - dA) / (dB - dA));
                    }
            breaks.Add(1f);
            breaks.Sort();
            int quads = 0;
            for (int i = 0; i + 1 < breaks.Count; i++)
            {
                float ta = breaks[i], tb = breaks[i + 1];
                if (tb - ta < 1e-5f) continue;
                float dm = Mathf.Lerp(dA, dB, 0.5f * (ta + tb));
                float ph = dm / DWPeriod - Mathf.Floor(dm / DWPeriod);
                bool dash = ph < DWDash / DWPeriod;
                float uL = dash ? uLineL : uPaveL, uR = dash ? uLineR : uPaveR;
                float va = Mathf.Lerp(v0, v1, ta), vb = Mathf.Lerp(v0, v1, tb);
                if (!dash && opPlain != null) OpPlainQuad(Vector3.Lerp(qAL, qBL, ta), Vector3.Lerp(qAL, qBL, tb), Vector3.Lerp(qAR, qBR, tb), Vector3.Lerp(qAR, qBR, ta)); else   // (ROADS-1220) the one surface
                bk.Quad(Vector3.Lerp(qAL, qBL, ta), Vector3.Lerp(qAL, qBL, tb), Vector3.Lerp(qAR, qBR, tb), Vector3.Lerp(qAR, qBR, ta),
                    new Vector2(uL, va), new Vector2(uL, vb), new Vector2(uR, vb), new Vector2(uR, va));
                quads++;
            }
            return quads;
        }

        /// <summary>Pavement from (cA, cB) to (nA, nB): the texture's own
        /// texels where they are paint-free there (u = (plus - lat) / W, the
        /// full quad's mapping), else its widest paint-free run; cut around the
        /// glyph pieces that lie in it.</summary>
        static int Pave(Bucket bk, CityMap.Edge e, in Section A, in Section B, float lLA, float lRA, float lLB, float lRB,
                        float cA, float cB, float nA, float nB, float v0, float v1, LineModel.Layout tex, float pA, float pB, Vector2 along, bool glyphs)
        {
            float W = tex.W, tw = tex.texW;
            bool ident = pA - nA >= -1e-3f && pA - cA <= W + 1e-3f && pB - nB >= -1e-3f && pB - cB <= W + 1e-3f
                         && PaintFree(tex, pA - nA, pA - cA) && PaintFree(tex, pB - nB, pB - cB);
            float bL = (tex.bandHi + 0.75f) / tw, bR = (tex.bandLo + 0.25f) / tw; LfBand(tex.bandLo, tex.bandHi, tw, ref bL, ref bR);   // (LINEFIX)
            float aS = A.s;
            float uClean0 = float.NegativeInfinity, uClean1 = float.PositiveInfinity; if (ident) LfPaveClean(tex, Mathf.Min(pA - nA, pB - nB), Mathf.Max(pA - cA, pB - cB), ref uClean0, ref uClean1);   // (LINEFIX-4)
            Vector3 qAL = ColAt(A, lLA, lRA, cA, aS, along), qBL = ColAt(B, lLB, lRB, cB, aS, along),
                    qBR = ColAt(B, lLB, lRB, nB, aS, along), qAR = ColAt(A, lLA, lRA, nA, aS, along);
            // the point at (t, lat) in this column, and its pavement u
            Vector3 P(float t, float lat, out float u)
            {
                float lo = Mathf.Lerp(cA, cB, t), hi = Mathf.Lerp(nA, nB, t);
                float f = hi - lo > 1e-4f ? Mathf.Clamp01((lat - lo) / (hi - lo)) : 0.5f;
                if (ident) u = Mathf.Clamp((Mathf.Lerp(pA, pB, t) - Mathf.Lerp(lo, hi, f)) / W, uClean0, uClean1);
                else if (JointStripsOn && hi - lo < (bL - bR) * W * 0.98f)
                {
                    // (round D, CityMeshes.Joints.cs) a column narrower than the band: the band's middle at its own scale
                    float mid = 0.5f * (bL + bR), half = 0.5f * Mathf.Max(0f, hi - lo) / W;
                    u = Mathf.Lerp(mid + half, mid - half, f);
                }
                else u = Mathf.Lerp(bL, bR, f);
                return Vector3.Lerp(Vector3.Lerp(qAL, qBL, t), Vector3.Lerp(qAR, qBR, t), f);
            }
            int quads = 0;
            // (ROADSALL, 12-23) a planned road's column far wider than the band of texels (two lanes with a pocket's mark in the span): the band there and back at its own scale, as often as it needs
            bool wideCol = !ident && opPlain == null && e.plan != null && SlTrueOn && Mathf.Max(nA - cA, nB - cB) > 1.25f * (bL - bR) * W;
            void Tiled(float ta, float tb, float la, float lb, float ra, float rb, float va, float vb)
            {
                float band = (bL - bR) * W; int n = Mathf.Max(1, Mathf.CeilToInt(Mathf.Max(ra - la, rb - lb) / Mathf.Max(0.3f, band) - 1e-3f)); float dA = (ra - la) / n, dB = (rb - lb) / n;
                for (int i = 0; i < n; i++)
                {
                    float uA = Mathf.Max(bR, bL - dA / W), uB = Mathf.Max(bR, bL - dB / W); bool back = (i & 1) == 1; Vector3 a = P(ta, la + dA * i, out _), b = P(tb, lb + dB * i, out _), c = P(tb, lb + dB * (i + 1), out _), d = P(ta, la + dA * (i + 1), out _);
                    bk.Quad(a, b, c, d, new Vector2(back ? uA : bL, va), new Vector2(back ? uB : bL, vb), new Vector2(back ? bL : uB, vb), new Vector2(back ? bL : uA, va)); quads++;
                }
            }
            // the glyph pieces in this column
            subT.Clear();
            bool hit = false;
            if (glyphs)
            {
                float lo = Mathf.Min(cA, cB), hi = Mathf.Max(nA, nB);
                foreach (var m in spanMarks)
                {
                    if (m.style != MkGlyph) continue;
                    bool mine = false;
                    foreach (var pc in m.pieces)
                    {
                        float x0 = float.MaxValue, x1 = float.MinValue, y0 = float.MaxValue, y1 = float.MinValue;
                        foreach (var v in pc) { x0 = Mathf.Min(x0, v.x); x1 = Mathf.Max(x1, v.x); y0 = Mathf.Min(y0, v.y); y1 = Mathf.Max(y1, v.y); }
                        if (x1 <= lo || x0 >= hi || y1 <= A.s || y0 >= B.s) continue;
                        mine = true; break;
                    }
                    if (!mine) continue;
                    hit = true;
                    foreach (float b in m.bps)
                        if (b > A.s + 1e-4f && b < B.s - 1e-4f) subT.Add((b - A.s) / (B.s - A.s));
                }
            }
            if (!hit)
            {
                if (wideCol) { Tiled(0f, 1f, cA, cB, nA, nB, v0, v1); return quads; }
                Vector3 a = P(0f, cA, out float ua), b = P(1f, cB, out float ub), c = P(1f, nB, out float uc), d = P(0f, nA, out float ud);
                if (opPlain != null) { OpPlainQuad(a, b, c, d); return 1; }   // (ROADS-1220) plain pavement: the one surface
                bk.Quad(a, b, c, d, new Vector2(ua, v0), new Vector2(ub, v1), new Vector2(uc, v1), new Vector2(ud, v0));
                return 1;
            }
            subT.Add(0f); subT.Add(1f);
            subT.Sort();
            float wU = 0f, yU = -1f;
            {
                int jw = LineOfKind(tex, LineModel.KEdgeM);
                if (jw < 0) jw = 0;
                wU = (tex.x0[jw] + tex.x1[jw] + 1f) * 0.5f / tw;
                // the medians pass: a yellow glyph (the nose hatch) takes the solid yellow line's texels
                int jy = LineOfKind(tex, LineModel.KYellow);
                // (road-surface round 2) a fitted one-way's yellow glyph: its texture's yellow left edge line
                if (jy < 0 && !tex.twoWay && RoadSurfaceOn && JunctionMeasures.FitOf(e.index) != null) jy = LineOfKind(tex, LineModel.KEdgeP);
                if (jy < 0 && !tex.twoWay) foreach (var m9 in spanMarks) if (m9.zone == SpSplitZone) { jy = LineOfKind(tex, LineModel.KEdgeP); break; }   // (ROADSALL) SplitLineMarks
                if (jy >= 0) yU = (tex.x0[jy] + tex.x1[jy] + 1f) * 0.5f / tw;
            }
            for (int i = 0; i + 1 < subT.Count; i++)
            {
                float ta = subT[i], tb = subT[i + 1];
                if (tb - ta < 1e-5f) continue;
                float sa = Mathf.Lerp(A.s, B.s, ta), sb = Mathf.Lerp(A.s, B.s, tb), sm = 0.5f * (sa + sb);
                float loA = Mathf.Lerp(cA, cB, ta), hiA = Mathf.Lerp(nA, nB, ta), loB = Mathf.Lerp(cA, cB, tb), hiB = Mathf.Lerp(nA, nB, tb);
                float va = Mathf.Lerp(v0, v1, ta), vb = Mathf.Lerp(v0, v1, tb);
                ivs.Clear();
                foreach (var m in spanMarks)
                {
                    if (m.style != MkGlyph) continue;
                    float pu = m.yellow && yU >= 0f ? yU : wU;
                    foreach (var pc in m.pieces)
                    {
                        float y0 = float.MaxValue, y1 = float.MinValue;
                        foreach (var v in pc) { y0 = Mathf.Min(y0, v.y); y1 = Mathf.Max(y1, v.y); }
                        if (sm < y0 || sm > y1) continue;
                        // (ROADSALL, 12-23) a slanted crosswalk's rows break once for corners within 2 cm of each other (CrosswalkMarks' kb): a bar beginning a centimetre past the
                        // break was not there for the whole row, and only 5 cm of it at the far end (n14295: half a crosswalk gone, a row of hairs left)
                        // (and its slanted end is a point at its first corner: the bar is as wide as its second one, or it was a wedge over the whole row)
                        float ra9 = sa, rb9 = sb; if (CrossPlanOn) { float e0 = y0, e1 = y1; if (pc.Length == 4) { float s0 = float.MaxValue, s1 = float.MinValue; int lo9 = 0, hi9 = 0; for (int q = 1; q < 4; q++) { if (pc[q].y < pc[lo9].y) lo9 = q; if (pc[q].y > pc[hi9].y) hi9 = q; } for (int q = 0; q < 4; q++) { if (q != lo9) s0 = Mathf.Min(s0, pc[q].y); if (q != hi9) s1 = Mathf.Max(s1, pc[q].y); } if (s0 - y0 < 0.04f && s1 - s0 > 0.3f) e0 = s0; if (y1 - s1 < 0.04f && s1 - s0 > 0.3f) e1 = s1; } if (ra9 < e0 && e0 - ra9 < 0.065f) ra9 = e0; if (rb9 > e1 && rb9 - e1 < 0.065f) rb9 = e1; if (rb9 - ra9 < 1e-3f) { ra9 = sa; rb9 = sb; } }
                        if (!Cross(pc, ra9, out float a0, out float a1) || !Cross(pc, rb9, out float b0, out float b1)) continue;
                        if (m.line != null) { PwSeat(m.line, P(ta, loA, out _), P(ta, hiA, out _), loA, hiA, ref a0, ref a1); PwSeat(m.line, P(tb, loB, out _), P(tb, hiB, out _), loB, hiB, ref b0, ref b1); }
                        a0 = Mathf.Max(a0, loA); a1 = Mathf.Min(a1, hiA); b0 = Mathf.Max(b0, loB); b1 = Mathf.Min(b1, hiB);
                        if (OnePaintOn && m.line != null && sb - sa < 0.5f && (a0 - a1 > 0.3f || b0 - b1 > 0.3f)) continue;   // (MEDIANS 145) a row of an inch or two where the columns jump by a lane's width: the line lies in this column at one end only, and was drawn as a hair across the lane
                        if (a1 - a0 < 1e-3f && b1 - b0 < 1e-3f) continue;
                        if (a1 < a0) a1 = a0;
                        if (b1 < b0) b1 = b0;
                        ivs.Add((a0, a1, b0, b1, pu));
                    }
                }
                ivs.Sort((x, y) => (x.la0 + x.lb0).CompareTo(y.la0 + y.lb0));
                // one band where pieces touch or overlap
                int w = 0;
                for (int j = 0; j < ivs.Count; j++)
                {
                    var c = ivs[j];
                    if (w > 0)
                    {
                        var p = ivs[w - 1];
                        if (c.la0 <= p.la1 + 2e-3f && c.lb0 <= p.lb1 + 2e-3f)
                        { ivs[w - 1] = (Mathf.Min(p.la0, c.la0), Mathf.Max(p.la1, c.la1), Mathf.Min(p.lb0, c.lb0), Mathf.Max(p.lb1, c.lb1), p.u); continue; }
                        if (c.la0 < p.la1 - 2e-3f || c.lb0 < p.lb1 - 2e-3f) continue;   // crossing pieces: the first one wins
                    }
                    ivs[w++] = c;
                }
                ivs.RemoveRange(w, ivs.Count - w);
                float ca = loA, cb = loB;
                for (int j = 0; j <= ivs.Count; j++)
                {
                    bool end = j == ivs.Count;
                    float na = end ? hiA : ivs[j].la0, nb = end ? hiB : ivs[j].lb0;
                    if (wideCol && (na - ca > 1e-3f || nb - cb > 1e-3f)) Tiled(ta, tb, ca, cb, na, nb, va, vb);
                    else if (na - ca > 1e-3f || nb - cb > 1e-3f)
                    {
                        Vector3 a = P(ta, ca, out float ua), b = P(tb, cb, out float ub), c = P(tb, nb, out float uc), d = P(ta, na, out float ud);
                        if (opPlain != null) OpPlainQuad(a, b, c, d); else   // (ROADS-1220) the one surface
                        bk.Quad(a, b, c, d, new Vector2(ua, va), new Vector2(ub, vb), new Vector2(uc, vb), new Vector2(ud, va));
                        quads++;
                    }
                    if (end) break;
                    var iv = ivs[j];
                    {
                        Vector3 a = P(ta, iv.la0, out _), b = P(tb, iv.lb0, out _), c = P(tb, iv.lb1, out _), d = P(ta, iv.la1, out _);
                        bk.Quad(a, b, c, d, new Vector2(iv.u, va), new Vector2(iv.u, vb), new Vector2(iv.u, vb), new Vector2(iv.u, va));
                        quads++;
                    }
                    ca = iv.la1; cb = iv.lb1;
                }
            }
            return quads;
        }

        /// <summary>A convex polygon's cross-section at s (x = lateral, y = s).</summary>
        public static bool Cross(Vector2[] poly, float s, out float lo, out float hi)
        {
            lo = float.MaxValue; hi = float.MinValue;
            for (int i = 0; i < poly.Length; i++)
            {
                var a = poly[i]; var b = poly[(i + 1) % poly.Length];
                if (Mathf.Abs(a.y - b.y) < 1e-5f)
                {
                    if (Mathf.Abs(s - a.y) < 1e-3f) { lo = Mathf.Min(lo, Mathf.Min(a.x, b.x)); hi = Mathf.Max(hi, Mathf.Max(a.x, b.x)); }
                    continue;
                }
                if (s < Mathf.Min(a.y, b.y) - 1e-3f || s > Mathf.Max(a.y, b.y) + 1e-3f) continue;
                float t = Mathf.Clamp01((s - a.y) / (b.y - a.y));
                float x = a.x + (b.x - a.x) * t;
                lo = Mathf.Min(lo, x); hi = Mathf.Max(hi, x);
            }
            return hi >= lo;
        }
    }
}
