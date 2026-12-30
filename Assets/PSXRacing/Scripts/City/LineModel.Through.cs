using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.City
{
    public static partial class LineModel
    {
        // ================================================================
        //  ROUND J2 (12-07, PSX_CITY_JTHRU): THE LINES RUN ON ACROSS THE BOX
        // ================================================================
        // The owner on PC107's Uptown Loop (12-07): "still so many intersections that don't make any logical
        // sense" - his first shot: the double yellow ends at the stop bar and the far one starts metres to the
        // side. Every arm of a junction FAN centres its own lanes on its own way line (DividerLat), so the centre
        // line and the lane lines can jump sideways inside the box.
        //
        // FIX ROUND (12-08, after the adversarial review D1-D14). What a jog IS decides what is done:
        //   * OPPOSED BAYS (each approach has a lane more than its departure, beside the yellow): the jog is the
        //     real layout - the through lanes line up curb to curb and the two left-turn lanes face each other.
        //     Lining the yellows up there sent through lanes into the far curb (review D1). Left as drawn; the
        //     inner lane that lands on the oncoming lanes is marked LEFT ONLY (arrows, ONLY, a solid lane line)
        //     where OSM's turn:lanes says nothing and the node has a left.
        //   * A lane that ends across the box at the curb side (the far arm has a lane fewer) is marked RIGHT
        //     ONLY where the node has a right (MUTCD's lane trap: a turn lane, not a lane into a curb).
        //   * A pure misalignment (the yellows apart, and lining them up lands MORE approach lanes on their own
        //     departure lanes, none fewer in either direction, no lane newly into a curb or an oncoming lane):
        //     the arms' cross-sections are shifted - held from the mouth, eased back beyond the box over the line
        //     gate's own MUTCD length, inside a stretch where nothing else moves for 42 m either side (the gate
        //     reads two moves of one line with less flat between as one).
        // The jog and every landing are read in WORLD space (review D4): each arm's drawn lines at its mouth,
        // extended along that arm's own heading to the node's row (the line through the node square to the
        // pair's axis) - an OSM jog of the way lines inside the box counts, as the drivers see it.

        /// <summary>The trims of the solve being built (CityMeshes sets it before BuildEases, only with the switch
        /// on, and clears it after: review D13).</summary>
        public static CityMeshes.Trims ThroughTrims;

        /// <summary>The full shift is held this far past the mouth (the stop bar, the lane-use arrows and the
        /// queue see straight lines), shortened where the run is short but never under <see cref="ThruHoldMinM"/>.</summary>
        public const float ThruHoldM = 30f, ThruHoldMinM = 10f;
        /// <summary>No arm moves by more than this (its curbs and walks move with it).</summary>
        public const float ThruMaxArmM = 3.0f;
        /// <summary>A jog this small is left alone (the brief's "within 0.3 m"); a pair whose arms can take all but
        /// this much is lined up to within it.</summary>
        public const float ThruMinM = 0.3f;
        /// <summary>A road shorter than this between two junction nodes is an inner road of a split junction.</summary>
        public const float ThruInnerM = 40f;
        /// <summary>The line gate's SHIFT reading runs on over a flat of up to 40 samples (1 m): a taper laid
        /// with less flat than this between it and another move of the same line is read as one move (review D3).</summary>
        public const float ThruGapM = 42f;
        /// <summary>A synthesized turn-only lane's solid lane line runs this far back from the stop end.</summary>
        public const float ThruLsM = 45f;
        /// <summary>(resumed fix round, review D6) an arm with a building (not a house) within this of either pavement
        /// edge along its shifted stretch is not shifted: the walk moves with the curb and the building does not, so a
        /// walk moved away from the frontage opens a grass strip and one moved toward it runs into the wall.</summary>
        public const float ThruFrontM = 8f;
        /// <summary>PSX_CITY_JTHRU_FRONT=0: arms beside a frontage shift as before (the guard off).</summary>
        public static bool ThruFrontOn = System.Environment.GetEnvironmentVariable("PSX_CITY_JTHRU_FRONT") != "0";

        /// <summary>For the audit (the last BuildEases).</summary>
        public static int ThruPairs, ThruAligned, ThruHalf, ThruOneArm, ThruSmall, ThruLeftCentreLane, ThruLeftOneWay,
                          ThruLeftWidths, ThruLeftBig, ThruLeftShared, ThruLeftInner, ThruLeftRoom, ThruLeftUnmarked, ThruEdges, ThruPartial,
                          ThruLeftLanes, ThruLeftOpposed, ThruTurnLeft, ThruTurnRight, ThruTurnApproaches, ThruResidual,
                          ThruTurnNoBad, ThruTurnOneLane, ThruTurnOsmN, ThruTurnNoSide, ThruTurnAllTurn, ThruFrontArms, ThruLeftFront;
        public static float ThruMaxShiftM, ThruSumShiftM, ThruMs, ThruShortHold, ThruUnfloored;
        public static readonly List<string> ThruLog = new List<string>();

        /// <summary>Lanes the through pass marks turn-only (OSM's turn:lanes silent): key (edge &lt;&lt; 1 | 1 when the
        /// approach runs a -&gt; b), value = LEFT bits | RIGHT bits &lt;&lt; 8 (bit i = OSM lane i, 0 the leftmost in travel).</summary>
        public static readonly Dictionary<long, int> ThruTurnAdd = new Dictionary<long, int>();
        /// <summary>The synthesized turn-only lanes of an approach (LEFT | RIGHT &lt;&lt; 8), 0 with the switch off.</summary>
        public static int ThruTurnBits(CityMap.Edge e, bool forward) =>
            JunctionFix.ThruOn && ThruTurnAdd.TryGetValue(((long)e.index << 1) | (forward ? 1L : 0L), out int b) ? b : 0;

        /// <summary>A through shift's tag (negative, unique per node: never a join's EaseTag).</summary>
        public static long ThruTag(int node) => -(5000000L + node);
        public static bool IsThruTag(long tag) => tag <= -5000000L && tag > -6000000L;

        /// <summary>The line gate's taper rate (LineGateRules.TaperRate on LineGateRules.Mph, the same speed table as
        /// SpeedMph): S from 42.5 mph, S^2/60 below.</summary>
        static float ThruRate(CityMap.Edge e) { float mph = SpeedMph(e); return mph >= 42.5f ? mph : mph * mph / 60f; }

        /// <summary>The through alignment's own shift at s (+ left of a->b).</summary>
        public static float ThruShiftAt(CityMap.Edge e, float s)
        {
            var ez = e.lmEase;
            if (ez == null) return 0f;
            float sh = 0f;
            for (int i = 0; i < ez.Length; i++) if (ez[i].shift && IsThruTag(ez[i].tag)) sh += Reduction(e, ez[i], s);
            return sh;
        }

        public static string ThruReport() =>
            $"through alignment (PSX_CITY_JTHRU {(JunctionFix.ThruOn ? 1 : 0)}): {ThruPairs} straight two-way pairs at fans; aligned {ThruAligned} " +
            $"({ThruHalf} on both arms, {ThruOneArm} on one arm, {ThruResidual} to within {ThruMinM} m; {ThruEdges} edges shifted, max {ThruMaxShiftM:0.00} m, {ThruShortHold:0} tapers with a shortened hold, {ThruUnfloored:0} under the 30.5 m floor), " +
            $"already within {ThruMinM} m {ThruSmall}; left: LANES WORSE IF LINED UP {ThruLeftLanes} (opposed bays {ThruLeftOpposed}), centre turn lane {ThruLeftCentreLane}, one-way {ThruLeftOneWay}, unmarked {ThruLeftUnmarked}, " +
            $"lane widths differ {ThruLeftWidths}, over {2f * ThruMaxArmM:0.0} m {ThruLeftBig}, arm in two pairs {ThruLeftShared}, inner road {ThruLeftInner}, " +
            $"no room for the taper {ThruLeftRoom} (of them beside a building frontage {ThruLeftFront}; arms kept still for a frontage {ThruFrontArms}, guard {(ThruFrontOn ? "on" : "off")}), half aligned {ThruPartial}; turn-only lanes marked where OSM is silent: {ThruTurnLeft} LEFT, {ThruTurnRight} RIGHT on {ThruTurnApproaches} approaches (directions with a lane into an oncoming lane or a curb left unmarked: one lane {ThruTurnOneLane}, OSM lanes not the drawn ones {ThruTurnOsmN}, no such turn at the node {ThruTurnNoSide}, every lane would turn {ThruTurnAllTurn}); {ThruMs:0.0} ms";

        // ---------------------------------------------------------------- world-space reading
        static readonly List<LineAt> thruTmp = new List<LineAt>(16);
        static readonly List<(float x, byte kind)> twA = new List<(float, byte)>(16), twB = new List<(float, byte)>(16),
                                                   twR1 = new List<(float, byte)>(16), twR2 = new List<(float, byte)>(16);
        static readonly List<Vector2> tbA = new List<Vector2>(8), tbS = new List<Vector2>(8), tbO = new List<Vector2>(8);
        static readonly List<float> tPts = new List<float>(16);

        /// <summary>The drawn lines of arm <paramref name="e"/> at its mouth <paramref name="s"/>, metres right of travel
        /// off the arm's own way line (flip: travelled a -> b), each moved by <paramref name="add"/> (the approach arm's
        /// carry onto the far arm's frame, <see cref="ThruCarry"/>). extra: a shift of the whole section (+ left of
        /// a->b) to try. Sorted by x.</summary>
        static void ThruWorld(CityMap.Edge e, float s, bool flip, float add, float extra, List<(float x, byte kind)> into)
        {
            into.Clear();
            LinesAt(e, s, thruTmp);
            var lay = LayoutOf(e);
            foreach (var l in thruTmp)
            {
                if (l.k < 0 || l.k >= lay.kind.Length) continue;
                float lat = l.lat + extra;
                into.Add(((flip ? -lat : lat) + add, lay.kind[l.k]));
            }
            into.Sort((a, b) => a.x.CompareTo(b.x));
        }

        /// <summary>WHERE THE NEAR ARM'S WAY LINE ARRIVES at the far mouth, metres right of the far arm's way line
        /// (review D4, as built): the near way line at its mouth pA (travel heading tA) carried across the box along
        /// the arc that turns it uniformly to the far arm's heading tB over the distance between the mouths - a straight
        /// carry where the arms are in line, the road's own bend where they are not (a tangent carried straight to the
        /// node reads a bend with unequal trims as a jog of (a^2 - b^2) / 2R). An OSM jog of the way lines inside the box
        /// (the node off the line the arms run on) is what remains.</summary>
        public static float ThruCarry(Vector2 pA, Vector2 tA, Vector2 pB, Vector2 tB)
        {
            float L = (pB - pA).magnitude;
            if (L < 0.01f) return 0f;
            float phi = Vector2.SignedAngle(tA, tB) * Mathf.Deg2Rad;
            var nA = new Vector2(-tA.y, tA.x);
            Vector2 end;
            float sh = Mathf.Sin(phi * 0.5f);
            if (Mathf.Abs(sh) < 1e-5f) end = pA + tA * L;
            else
            {
                // the circular arc whose chord is L turning by phi (signed radius: + a left bend, - a right one)
                float r = L / (2f * sh);
                end = pA + tA * (r * Mathf.Sin(phi)) + nA * (r * (1f - Mathf.Cos(phi)));
            }
            var rB = new Vector2(tB.y, -tB.x);
            return Vector2.Dot(end - pB, rB);
        }

        /// <summary>The carry for travel from arm (eA, sA, away dA) into arm (eB, sB, away dB).</summary>
        static float ThruCarryOf(CityMap.Edge eA, float sA, Vector2 dA, CityMap.Edge eB, float sB, Vector2 dB) =>
            ThruCarry(eA.PointAt(sA), -dA, eB.PointAt(sB), dB);

        static float ThruYellowW(List<(float x, byte kind)> xs)
        {
            float lo = float.MaxValue, hi = float.MinValue;
            foreach (var q in xs) if (q.kind == KYellow || q.kind == KYellowDash) { lo = Mathf.Min(lo, q.x); hi = Mathf.Max(hi, q.x); }
            if (lo > hi || hi - lo > 0.6f) return float.NaN;     // none, or two centre lines apart (a centre lane)
            return 0.5f * (lo + hi);
        }

        /// <summary>One direction's lane bands (gaps of 2.4 m or more between its lines), from the yellow outward.</summary>
        static void ThruBands(List<(float x, byte kind)> xs, float y, bool right, List<Vector2> into)
        {
            into.Clear(); tPts.Clear();
            foreach (var q in xs) if (right ? q.x >= y - 0.01f : q.x <= y + 0.01f) tPts.Add(q.x);
            tPts.Add(y); tPts.Sort();
            for (int i = 0; i + 1 < tPts.Count; i++) if (tPts[i + 1] - tPts[i] >= 2.4f) into.Add(new Vector2(tPts[i], tPts[i + 1]));
            if (!right) into.Reverse();
        }

        /// <summary>Where one direction's approach lanes land on the far arm (travel frame, + right).</summary>
        struct ThruSide { public int lanes, thr, onc, curb, strad, turn, oncBits, curbBits, thrBits; public float off; public int Bad => onc + curb + strad; }

        /// <summary>turn / osmN: OSM's turn-only lanes of the approach (counted only where OSM's lanes are the bands).</summary>
        static ThruSide ThruLand(List<(float x, byte kind)> xa, List<(float x, byte kind)> xb, int turn, int osmN)
        {
            var r = new ThruSide();
            float ya = ThruYellowW(xa), yb = ThruYellowW(xb);
            if (float.IsNaN(ya) || float.IsNaN(yb) || xa.Count < 2 || xb.Count < 2) { r.lanes = -1; return r; }
            ThruBands(xa, ya, true, tbA); ThruBands(xb, yb, true, tbS); ThruBands(xb, yb, false, tbO);
            float bLo = xb[0].x, bHi = xb[xb.Count - 1].x;
            r.lanes = tbA.Count;
            if (osmN != tbA.Count) turn = 0;
            for (int i = 0; i < tbA.Count; i++)
            {
                if (((turn >> i) & 1) != 0) { r.turn++; continue; }
                float c = 0.5f * (tbA[i].x + tbA[i].y);
                if (c < bLo || c > bHi) { r.curb++; r.curbBits |= 1 << i; continue; }
                bool found = false;
                foreach (var b in tbS)
                    if (c >= b.x && c <= b.y)
                    {
                        found = true;
                        float off = Mathf.Abs(c - 0.5f * (b.x + b.y));
                        if (off <= 1f) { r.thr++; r.thrBits |= 1 << i; r.off += off; } else r.strad++;
                        break;
                    }
                if (found) continue;
                foreach (var b in tbO) if (c >= b.x && c <= b.y) { found = true; r.onc++; r.oncBits |= 1 << i; break; }
                if (!found) r.strad++;
            }
            return r;
        }

        /// <summary>Both directions of a pair: [0] A -> B (A's lines carried by cAB into B's frame), [1] B -> A (B's
        /// carried by cBA into A's). flipA / flipB: travelled a -> b going A -> B.</summary>
        static void ThruEval(CityMap.Edge Ae, float As, bool flipA, CityMap.Edge Be, float Bs, bool flipB, float cAB, float cBA,
                             float exA, float exB, int tAB, int nAB, int tBA, int nBA, out ThruSide ab, out ThruSide ba)
        {
            ThruWorld(Ae, As, flipA, cAB, exA, twA); ThruWorld(Be, Bs, flipB, 0f, exB, twB);
            ab = ThruLand(twA, twB, tAB, nAB);
            ThruWorld(Be, Bs, !flipB, cBA, exB, twR1); ThruWorld(Ae, As, !flipA, 0f, exA, twR2);
            ba = ThruLand(twR1, twR2, tBA, nBA);
        }

        /// <summary>Lining up is better: no direction loses a through lane or gains a lane into a curb or an
        /// oncoming lane, and fewer lanes land badly (or the same, each nearer its lane's middle).</summary>
        static bool ThruBetter(in ThruSide b0, in ThruSide b1, in ThruSide a0, in ThruSide a1)
        {
            if (a0.lanes < 0 || a1.lanes < 0 || b0.lanes < 0 || b1.lanes < 0) return false;
            if (a0.thr < b0.thr || a1.thr < b1.thr) return false;
            if (a0.curb > b0.curb || a1.curb > b1.curb || a0.onc > b0.onc || a1.onc > b1.onc) return false;
            int bb = b0.Bad + b1.Bad, ba = a0.Bad + a1.Bad;
            if (ba != bb) return ba < bb;
            return a0.off + a1.off < b0.off + b1.off - 0.2f;
        }

        /// <summary>OSM's turn-only lanes of an approach arriving at node n (CityMeshes.TurnOnly: turn:lanes or a TAPR
        /// bay), only where the tagged way ends at n (CityTraffic's rule). osmN: OSM's lanes that way.</summary>
        static int ThruOsmTurn(CityMap map, CityMap.Edge e, int n, out int osmN)
        {
            osmN = 0;
            if (!e.hasLset) return 0;
            CityMeshes.TurnOnly(e, out int fwd, out int bwd, out int nF, out int nB, out _);
            bool forward = e.b == n;
            osmN = forward ? nF : nB;
            int bits = forward ? fwd : bwd;
            if (bits == 0) return 0;
            if (e.wayId != 0) foreach (int oi in map.nodeEdges[n]) if (oi != e.index && map.edges[oi].wayId == e.wayId) return 0;
            return bits;
        }

        /// <summary>Does the node offer an approach (travel tIn) a left and a right that it may enter (CityTraffic's
        /// NodeTurns: 35-150 deg; a one-way arm only when it leaves the node)?</summary>
        static void ThruTurns(CityMap map, int n, int inEdge, int outEdge, Vector2 tIn, out bool hasLeft, out bool hasRight)
        {
            hasLeft = hasRight = false;
            foreach (int ei in map.nodeEdges[n])
            {
                var o = map.edges[ei];
                if (ei == inEdge || ei == outEdge || o.a == o.b) continue;
                bool away = o.a == n;
                if (!away && o.oneway) continue;
                var tan = o.TangentAt(away ? 0f : o.length);
                var dO = away ? tan : -tan;
                float ang = Vector2.SignedAngle(tIn, dO), aa = Mathf.Abs(ang);
                if (aa < 35f || aa > 150f) continue;
                if (ang > 0f) hasLeft = true; else hasRight = true;
            }
        }

        /// <summary>The width of one lane on an edge's line set (pavement less shoulders over its lanes).</summary>
        static float ThruLaneW(CityMap.Edge e)
        {
            int n = e.hasLset ? e.lsNF + e.lsNB + (e.lsCentre == 2 ? 1 : 0) : Mathf.Max(1, e.lanes);
            float band = ((e.lmPlus != 0f || e.lmMinus != 0f) ? e.lmPlus + e.lmMinus : e.width) - e.shl - e.shr;
            return n > 0 ? band / n : band;
        }

        /// <summary>The run a shift at node <paramref name="n"/> may use on <paramref name="e"/> (through mitred 2-arm
        /// joints, never onto a bridge, tunnel or one-way piece), less the near and far trims.</summary>
        static float ThruRoom(CityMap map, System.Func<CityMap.Edge, int, int> partner, CityMeshes.Trims t, CityMap.Edge e, int n,
                              out int farNode, out int farEdge)
        {
            farNode = -1; farEdge = -1;
            if (e.bridge || e.tunnel) return 0f;
            float total = e.length;
            var cur = e; int from = n;
            for (int guard = 0; guard < 16; guard++)
            {
                int far = cur.a == from ? cur.b : cur.a;
                farNode = far; farEdge = cur.index;
                int pi = partner(cur, far);
                if (pi < 0) { total -= t.TrimAt(cur, far); break; }
                var p = map.edges[pi];
                if (p == cur || p.a == p.b || p.bridge || p.tunnel || p.oneway != cur.oneway || map.nodeEdges[far].Count != 2) break;
                total += p.length;
                cur = p; from = far;
            }
            return total - t.TrimAt(e, n);
        }

        /// <summary>The CLEAN stretches of the run (distances from the mouth, x = from, y = to) where no painted line
        /// and neither pavement edge moves sideways (under 2 cm per 2 m). Up to <paramref name="room"/>.</summary>
        static List<Vector2> ThruClean(CityMap map, System.Func<CityMap.Edge, int, int> partner, CityMeshes.Trims t, CityMap.Edge e, int n,
                                       float room, List<LineAt> tmp)
        {
            var res = new List<Vector2>(4);
            float trim = t.TrimAt(e, n);
            var prevLat = new List<float>(16); var curLat = new List<float>(16);
            float prevM = 0f, prevP = 0f, prevD = 0f, runFrom = -1f;
            bool havePrev = false;
            var cur = e; int from = n; float baseD = 0f;
            for (int guard = 0; guard < 16; guard++)
            {
                bool fromA = cur.a == from;
                for (float x = 0f; ; x += 2f)
                {
                    float xx = Mathf.Min(x, cur.length);
                    float d = baseD + xx - trim;
                    if (d >= 0f && d <= room + 1e-3f)
                    {
                        float s = fromA ? xx : cur.length - xx;
                        LinesAt(cur, s, tmp);
                        curLat.Clear();
                        foreach (var l in tmp) curLat.Add(l.lat);
                        Extents(cur, s, out float eM, out float eP);
                        bool moving = false;
                        if (havePrev)
                        {
                            if (curLat.Count != prevLat.Count) moving = true;
                            else for (int i = 0; i < curLat.Count && !moving; i++) if (Mathf.Abs(curLat[i] - prevLat[i]) > 0.02f) moving = true;
                            if (Mathf.Abs(eM - prevM) > 0.02f || Mathf.Abs(eP - prevP) > 0.02f) moving = true;
                        }
                        if (!moving) { if (runFrom < 0f) runFrom = havePrev ? prevD : d; }
                        else if (runFrom >= 0f) { if (prevD - runFrom > 0.5f) res.Add(new Vector2(runFrom, prevD)); runFrom = -1f; }
                        prevLat.Clear(); prevLat.AddRange(curLat); prevM = eM; prevP = eP; prevD = d; havePrev = true;
                    }
                    if (d > room || xx >= cur.length) break;
                }
                if (baseD + cur.length - trim > room) break;
                int far = fromA ? cur.b : cur.a;
                int pi = partner(cur, far);
                if (pi < 0) break;
                var p = map.edges[pi];
                if (p == cur || p.a == p.b || p.bridge || p.tunnel || p.oneway != cur.oneway || map.nodeEdges[far].Count != 2) break;
                baseD += cur.length; cur = p; from = far;
                havePrev = false;
            }
            if (runFrom >= 0f && prevD - runFrom > 0.5f) res.Add(new Vector2(runFrom, prevD));
            return res;
        }

        /// <summary>Where a taper of <paramref name="w"/> goes: the first clean stretch after the least hold, with
        /// <see cref="ThruGapM"/> of flat between it and any other move (none needed at the mouth or the far
        /// mouth), long enough for the gate's MUTCD length; its start is the hold (up to <see cref="ThruHoldM"/>).</summary>
        static bool ThruWindow(List<Vector2> clean, CityMap.Edge e, float room, float w, out float start, out float len)
        {
            start = -1f; len = 0f;
            float need = w * ThruRate(e), fl = FlooredLength(e, w);
            if (clean == null) return false;
            foreach (var win in clean)
            {
                bool fromMouth = win.x <= 0.5f, toEnd = win.y >= room - 0.5f;
                float a = Mathf.Max(fromMouth ? win.x : win.x + ThruGapM, ThruHoldMinM);
                float b = Mathf.Min(toEnd ? win.y : win.y - ThruGapM, room);
                if (b - a < need - 0.01f) continue;
                len = Mathf.Max(need, Mathf.Min(fl, b - a));
                start = Mathf.Max(a, Mathf.Min(ThruHoldM, b - len));
                return true;
            }
            return false;
        }

        /// <summary>The longest taper room after the hold, with the gate's flat margins.</summary>
        static float ThruCleanLongest(List<Vector2> clean, float room)
        {
            float best = 0f;
            foreach (var win in clean)
            {
                bool fromMouth = win.x <= 0.5f, toEnd = win.y >= room - 0.5f;
                float a = Mathf.Max(fromMouth ? win.x : win.x + ThruGapM, ThruHoldMinM);
                float b = Mathf.Min(toEnd ? win.y : win.y - ThruGapM, room);
                if (b - a > best) best = b - a;
            }
            return best;
        }

        /// <summary>(review D6) Is there a building (not a house: a lawn takes a moved walk) within
        /// <see cref="ThruFrontM"/> of either pavement edge of the run from the mouth at <paramref name="n"/> out to
        /// <paramref name="upTo"/> metres (through mitred 2-arm joints, as the shift runs)? Probes every 4 m.</summary>
        static bool ThruFronted(CityMap map, System.Func<CityMap.Edge, int, int> partner, CityMeshes.Trims t, CityMap.Edge e, int n, float upTo)
        {
            if (map.footprints == null || map.footprints.Length == 0) return false;
            float trim = t.TrimAt(e, n), r = 0.5f * ThruFrontM;
            var cur = e; int from = n; float baseD = 0f;
            for (int guard = 0; guard < 16; guard++)
            {
                bool fromA = cur.a == from;
                for (float x = 0f; ; x += 4f)
                {
                    float xx = Mathf.Min(x, cur.length);
                    float d = baseD + xx - trim;
                    if (d >= -2f && d <= upTo)
                    {
                        float s = fromA ? xx : cur.length - xx;
                        var p = cur.PointAt(s); var tan = cur.TangentAt(s); var nl = new Vector2(-tan.y, tan.x);
                        Extents(cur, s, out float eM, out float eP);
                        if (ThruBuildingNear(map, p + nl * (eP + r), r) || ThruBuildingNear(map, p - nl * (eM + r), r)) return true;
                    }
                    if (d > upTo || xx >= cur.length) break;
                }
                if (baseD + cur.length - trim > upTo) break;
                int far = fromA ? cur.b : cur.a;
                int pi = partner(cur, far);
                if (pi < 0) break;
                var pe = map.edges[pi];
                if (pe == cur || pe.a == pe.b || map.nodeEdges[far].Count != 2) break;
                baseD += cur.length; cur = pe; from = far;
            }
            return false;
        }

        /// <summary>A building that is not a house (style 3 or a gable) with a wall within r of p, or p inside it.</summary>
        static bool ThruBuildingNear(CityMap map, Vector2 p, float r)
        {
            int cx = Mathf.FloorToInt(p.x / CityMap.FootCell), cz = Mathf.FloorToInt(p.y / CityMap.FootCell);
            float r2 = r * r;
            for (int dx = -1; dx <= 1; dx++)
                for (int dz = -1; dz <= 1; dz++)
                {
                    var list = map.FootprintsInTile(cx + dx, cz + dz);
                    if (list == null) continue;
                    foreach (int fi in list)
                    {
                        var f = map.footprints[fi];
                        if (f.replaced || f.GroundHouse || f.gable || f.pts == null || f.pts.Length < 3) continue;
                        float reach = r + Mathf.Sqrt(f.hu * f.hu + f.hv * f.hv) + 1f;
                        if ((f.centre - p).sqrMagnitude > reach * reach) continue;
                        var pts = f.pts;
                        bool inside = false;
                        for (int a = pts.Length - 1, b = 0; b < pts.Length; a = b++)
                        {
                            Vector2 dd = pts[b] - pts[a];
                            float L2 = dd.sqrMagnitude;
                            float tt = L2 > 1e-8f ? Mathf.Clamp01(Vector2.Dot(p - pts[a], dd) / L2) : 0f;
                            if ((pts[a] + dd * tt - p).sqrMagnitude < r2) return true;
                            if ((pts[b].y > p.y) != (pts[a].y > p.y) && p.x < (pts[a].x - pts[b].x) * (p.y - pts[b].y) / (pts[a].y - pts[b].y) + pts[b].x) inside = !inside;
                        }
                        if (inside) return true;
                    }
                }
            return false;
        }

        static void ThruPropagate(CityMap map, List<Ease>[] add, System.Func<CityMap.Edge, int, int> partner,
                                  CityMap.Edge e, int fromNode, float shift, float len, float d0, long tag, int depth)
        {
            (add[e.index] ??= new List<Ease>(2)).Add(new Ease { shift = true, fromA = e.a == fromNode, dw = shift, len = len, d0 = d0, tag = tag });
            if (d0 + e.length >= len || depth >= 12) return;
            int far = e.a == fromNode ? e.b : e.a;
            int pi = partner(e, far);
            if (pi < 0) return;
            var p = map.edges[pi];
            if (p == e || p.a == p.b) return;
            float ps = ((e.a == fromNode) == (p.a == far)) ? shift : -shift;
            ThruPropagate(map, add, partner, p, far, ps, len, d0 + e.length, tag, depth + 1);
        }

        struct ThruArm { public CityMap.Edge e; public float s; public Vector2 d; public int pairs; }
        struct ThruPlan { public int edge, node, farNode, farEdge, pair; public float shiftEdge, room, trim; public string what; public List<Vector2> clean; }
        struct ThruSeenPair { public int n; public CityMap.Edge A, B; public float sA, sB; public Vector2 dA, dB; }
        static readonly List<ThruSeenPair> thruSeen = new List<ThruSeenPair>(4096);

        /// <summary>Called at the end of BuildEases with the switch on (see above).</summary>
        static void BuildThroughShifts(CityMap map, System.Func<CityMap.Edge, int, int> partner)
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            ThruPairs = ThruAligned = ThruHalf = ThruOneArm = ThruSmall = ThruLeftCentreLane = ThruLeftOneWay = ThruLeftWidths = 0;
            ThruLeftBig = ThruLeftShared = ThruLeftInner = ThruLeftRoom = ThruLeftUnmarked = ThruEdges = ThruPartial = 0;
            ThruLeftLanes = ThruLeftOpposed = ThruTurnLeft = ThruTurnRight = ThruTurnApproaches = ThruResidual = 0;
            ThruTurnNoBad = ThruTurnOneLane = ThruTurnOsmN = ThruTurnNoSide = ThruTurnAllTurn = ThruFrontArms = ThruLeftFront = 0;
            ThruMaxShiftM = 0f; ThruSumShiftM = 0f; ThruShortHold = 0f; ThruUnfloored = 0f; ThruLog.Clear(); ThruTurnAdd.Clear(); thruSeen.Clear();
            var t = ThroughTrims;
            if (t == null || t.patch == null || t.mitre == null) { ThruMs = 0f; return; }
            var arms = new List<ThruArm>(8);
            var tmp = new List<LineAt>(16);
            var plans = new List<ThruPlan>(256);
            int pairN = 0;
            void Log(string s) { if (ThruLog.Count < 800) ThruLog.Add(s); }
            for (int n = 0; n < map.nodes.Length; n++)
            {
                if (!t.patch[n] || t.mitre[n] || (t.bulb != null && t.bulb[n])) continue;
                int deg = 0;
                foreach (int ei in map.nodeEdges[n]) { var e0 = map.edges[ei]; if (e0.a != e0.b) deg++; }
                if (deg < 3) continue;
                arms.Clear();
                foreach (int ei in map.nodeEdges[n])
                {
                    var e = map.edges[ei];
                    if (e.a == e.b || t.Internal(ei) || CityMeshes.IsJcl(map, ei)) continue;
                    if (e.length - t.atA[ei] - t.atB[ei] < 0.6f) continue;
                    bool atA = e.a == n;
                    float s = atA ? t.atA[ei] : e.length - t.atB[ei];
                    var tan = e.TangentAt(s);
                    arms.Add(new ThruArm { e = e, s = s, d = atA ? tan : -tan });
                }
                if (arms.Count < 2) continue;
                for (int i = 0; i < arms.Count; i++)
                    for (int k = i + 1; k < arms.Count; k++)
                        if (Vector2.Dot(arms[i].d, arms[k].d) <= -0.94f)
                        { var ai = arms[i]; ai.pairs++; arms[i] = ai; var ak = arms[k]; ak.pairs++; arms[k] = ak; }
                var N = map.nodes[n];
                for (int i = 0; i < arms.Count; i++)
                    for (int k = i + 1; k < arms.Count; k++)
                    {
                        var A = arms[i]; var B = arms[k];
                        if (Vector2.Dot(A.d, B.d) > -0.94f) continue;       // straight on, within 20 deg (the check's rule)
                        if (CityMeshes.SlRule.Contains(A.e.index) && CityMeshes.SlRule.Contains(B.e.index)) continue;   // (LANES 145) both stand where the survey has them
                        if (A.e.oneway || B.e.oneway) { if (!(A.e.oneway && B.e.oneway)) ThruLeftOneWay++; continue; }
                        ThruPairs++;
                        if (A.pairs > 1 || B.pairs > 1) { ThruLeftShared++; continue; }
                        if ((A.e.hasLset && A.e.lsCentre == 2) || (B.e.hasLset && B.e.lsCentre == 2)) { ThruLeftCentreLane++; continue; }
                        // the drawn yellows as built (review D4): A's carried across the box into B's frame
                        bool flipA = A.e.b == n, flipB = B.e.a == n;
                        float cAB = ThruCarryOf(A.e, A.s, A.d, B.e, B.s, B.d), cBA = ThruCarryOf(B.e, B.s, B.d, A.e, A.s, A.d);
                        ThruWorld(A.e, A.s, flipA, cAB, 0f, twA); ThruWorld(B.e, B.s, flipB, 0f, 0f, twB);
                        float ya = ThruYellowW(twA), yb = ThruYellowW(twB);
                        if (float.IsNaN(ya) || float.IsNaN(yb)) { ThruLeftUnmarked++; continue; }
                        thruSeen.Add(new ThruSeenPair { n = n, A = A.e, B = B.e, sA = A.s, sB = B.s, dA = A.d, dB = B.d });
                        float delta = yb - ya;                                   // travel-right metres
                        if (Mathf.Abs(delta) <= ThruMinM) { ThruSmall++; continue; }
                        string nm = A.e.name == B.e.name ? A.e.name : A.e.name + " / " + B.e.name;
                        if (Mathf.Abs(ThruLaneW(A.e) - ThruLaneW(B.e)) > 0.1f)
                        { ThruLeftWidths++; Log($"n{n} '{nm}' jog {delta:+0.00;-0.00}: lane widths {ThruLaneW(A.e):0.00} / {ThruLaneW(B.e):0.00} m"); continue; }
                        if (Mathf.Abs(delta) > 2f * ThruMaxArmM) { ThruLeftBig++; Log($"n{n} '{nm}' jog {delta:+0.00;-0.00}: over {2f * ThruMaxArmM:0.0} m"); continue; }
                        bool InnerRoad(CityMap.Edge e) => e.length < ThruInnerM && map.nodeEdges[e.a].Count >= 3 && map.nodeEdges[e.b].Count >= 3;
                        if (InnerRoad(A.e) || InnerRoad(B.e)) { ThruLeftInner++; continue; }
                        // travel-right metres per metre of edge shift (+ left of a->b)
                        float gA = flipA ? -1f : 1f, gB = flipB ? -1f : 1f;
                        // WHAT LINING UP DOES TO THE LANES (review D1): both directions, as drawn now and with the
                        // yellows lined up (the landing depends only on the arms' relative move)
                        int tAB = ThruOsmTurn(map, A.e, n, out int nAB), tBA = ThruOsmTurn(map, B.e, n, out int nBA);
                        ThruEval(A.e, A.s, flipA, B.e, B.s, flipB, cAB, cBA, 0f, 0f, tAB, nAB, tBA, nBA, out var b0, out var b1);
                        ThruEval(A.e, A.s, flipA, B.e, B.s, flipB, cAB, cBA, delta / gA, 0f, tAB, nAB, tBA, nBA, out var a0, out var a1);
                        if (!ThruBetter(b0, b1, a0, a1))
                        {
                            ThruLeftLanes++;
                            bool opposed = b0.oncBits != 0 && b1.oncBits != 0 && (b0.oncBits & 1) != 0 && (b1.oncBits & 1) != 0;
                            if (opposed) ThruLeftOpposed++;
                            Log($"n{n} '{nm}' jog {delta:+0.00;-0.00}: lanes worse if lined up{(opposed ? " (opposed bays: the jog is the layout)" : "")} - " +
                                $"A>B thr/onc/curb/strad {b0.thr}/{b0.onc}/{b0.curb}/{b0.strad} -> {a0.thr}/{a0.onc}/{a0.curb}/{a0.strad}, B>A {b1.thr}/{b1.onc}/{b1.curb}/{b1.strad} -> {a1.thr}/{a1.onc}/{a1.curb}/{a1.strad}");
                            continue;
                        }
                        float roomA = ThruRoom(map, partner, t, A.e, n, out int fnA, out int feA);
                        float roomB = ThruRoom(map, partner, t, B.e, n, out int fnB, out int feB);
                        float jog = Mathf.Abs(delta);
                        var cleanA = ThruClean(map, partner, t, A.e, n, roomA, tmp);
                        var cleanB = ThruClean(map, partner, t, B.e, n, roomB, tmp);
                        float capA = Mathf.Min(ThruMaxArmM, ThruCleanLongest(cleanA, roomA) / ThruRate(A.e));
                        float capB = Mathf.Min(ThruMaxArmM, ThruCleanLongest(cleanB, roomB) / ThruRate(B.e));
                        // (review D6) an arm with a building frontage along the stretch its shift could use stays still
                        bool frontA = false, frontB = false;
                        if (ThruFrontOn)
                        {
                            if (capA > 0f && ThruFronted(map, partner, t, A.e, n, Mathf.Min(roomA, ThruHoldM + Mathf.Min(capA, jog) * ThruRate(A.e) + 1f))) { capA = 0f; frontA = true; ThruFrontArms++; }
                            if (capB > 0f && ThruFronted(map, partner, t, B.e, n, Mathf.Min(roomB, ThruHoldM + Mathf.Min(capB, jog) * ThruRate(B.e) + 1f))) { capB = 0f; frontB = true; ThruFrontArms++; }
                        }
                        int lanesA = A.e.hasLset ? A.e.lsNF + A.e.lsNB : A.e.lanes, lanesB = B.e.hasLset ? B.e.lsNF + B.e.lsNB : B.e.lanes;
                        float shareA, shareB;
                        if (lanesA > lanesB && capA >= jog) { shareA = 1f; shareB = 0f; }
                        else if (lanesB > lanesA && capB >= jog) { shareA = 0f; shareB = 1f; }
                        else if (capA >= 0.5f * jog && capB >= 0.5f * jog) { shareA = 0.5f; shareB = 0.5f; }
                        else if (capA + capB >= jog - ThruMinM + 1e-3f)
                        {
                            // a short arm (S Mint St at W Morehead St, review D2): what both can take, the rest
                            // (under ThruMinM) left - "within 0.3 m sideways"
                            float tot = Mathf.Min(capA + capB, jog);
                            shareA = tot / jog * capA / Mathf.Max(1e-3f, capA + capB); shareB = tot / jog - shareA;
                            if (tot < jog - 1e-3f) ThruResidual++;
                        }
                        else
                        {
                            ThruLeftRoom++;
                            if (frontA || frontB) ThruLeftFront++;
                            Log($"n{n} '{nm}' jog {delta:+0.00;-0.00}: no room (A e{A.e.index} {roomA:0} m: {capA:0.00} m at {ThruRate(A.e):0.0}:1{(frontA ? " beside a building frontage" : "")}, B e{B.e.index} {roomB:0} m: {capB:0.00} m at {ThruRate(B.e):0.0}:1{(frontB ? " beside a building frontage" : "")})");
                            continue;
                        }
                        // A moves +shareA*delta (travel-right, toward B's yellow), B moves -shareB*delta: in each
                        // arm's own edge frame by its world gain
                        int pairId = pairN++;
                        if (shareA > 0f) plans.Add(new ThruPlan { edge = A.e.index, node = n, farNode = fnA, farEdge = feA, room = roomA, trim = t.TrimAt(A.e, n),
                                                                  shiftEdge = shareA * delta / gA, what = nm, pair = pairId, clean = cleanA });
                        if (shareB > 0f) plans.Add(new ThruPlan { edge = B.e.index, node = n, farNode = fnB, farEdge = feB, room = roomB, trim = t.TrimAt(B.e, n),
                                                                  shiftEdge = -shareB * delta / gB, what = nm, pair = pairId, clean = cleanB });
                        Log($"n{n} '{nm}' jog {delta:+0.00;-0.00}: lined up (A e{A.e.index} {shareA * jog:0.00} m, B e{B.e.index} {shareB * jog:0.00} m) - " +
                            $"A>B thr/onc/curb/strad {b0.thr}/{b0.onc}/{b0.curb}/{b0.strad} -> {a0.thr}/{a0.onc}/{a0.curb}/{a0.strad}, B>A {b1.thr}/{b1.onc}/{b1.curb}/{b1.strad} -> {a1.thr}/{a1.onc}/{a1.curb}/{a1.strad}");
                    }
            }
            // a run shifted from both ends shares its room in proportion to need; a pair one of whose tapers then has
            // no room is dropped whole, and the shares settled once more without it
            var planAt = new Dictionary<long, int>();
            var add = new List<Ease>[map.edges.Length];
            var placed = new int[pairN]; var planned = new int[pairN];
            foreach (var p in plans) planned[p.pair]++;
            var dropped = new bool[pairN];
            float RoomOf(ThruPlan p, out float need)
            {
                need = Mathf.Abs(p.shiftEdge) * ThruRate(map.edges[p.edge]);
                if (p.farEdge >= 0 && p.farNode >= 0 && planAt.TryGetValue(((long)p.farEdge << 32) | (uint)p.farNode, out int qi))
                {
                    var q = plans[qi];
                    float needQ = Mathf.Abs(q.shiftEdge) * ThruRate(map.edges[q.edge]);
                    return p.room * need / Mathf.Max(1e-3f, need + needQ);
                }
                return p.room;
            }
            for (int pass = 0; pass < 2; pass++)
            {
                planAt.Clear();
                for (int i = 0; i < plans.Count; i++) if (!dropped[plans[i].pair]) planAt[((long)plans[i].edge << 32) | (uint)plans[i].node] = i;
                foreach (var p in plans)
                {
                    if (dropped[p.pair]) continue;
                    float rm = RoomOf(p, out float nd);
                    if (!ThruWindow(p.clean, map.edges[p.edge], rm, Mathf.Abs(p.shiftEdge), out _, out _))
                    {
                        dropped[p.pair] = true;
                        Log($"n{p.node} '{p.what}' e{p.edge} {p.shiftEdge:+0.00;-0.00}: run {p.room:0} m (its share {rm:0} m) has no clean stretch of {nd:0} m after the hold with {ThruGapM:0} m clear (pass {pass + 1})");
                    }
                }
            }
            planAt.Clear();
            for (int i = 0; i < plans.Count; i++) if (!dropped[plans[i].pair]) planAt[((long)plans[i].edge << 32) | (uint)plans[i].node] = i;
            foreach (var p in plans)
                if (!dropped[p.pair] && !ThruWindow(p.clean, map.edges[p.edge], RoomOf(p, out _), Mathf.Abs(p.shiftEdge), out _, out _)) dropped[p.pair] = true;
            foreach (var p in plans)
            {
                if (dropped[p.pair]) continue;
                var e = map.edges[p.edge];
                float w = Mathf.Abs(p.shiftEdge);
                float room = RoomOf(p, out _);
                if (!ThruWindow(p.clean, e, room, w, out float hold, out float len)) continue;
                if (hold < ThruHoldM - 0.01f) ThruShortHold++;
                if (len < FlooredLength(e, w) - 0.01f) ThruUnfloored++;
                ThruPropagate(map, add, partner, e, p.node, p.shiftEdge, len, -(p.trim + hold), ThruTag(p.node), 0);
                ThruMaxShiftM = Mathf.Max(ThruMaxShiftM, w); ThruSumShiftM += w;
                placed[p.pair]++;
            }
            for (int q = 0; q < pairN; q++)
            {
                if (placed[q] == 0) { ThruLeftRoom++; continue; }
                if (placed[q] < planned[q]) { ThruPartial++; continue; }
                ThruAligned++;
                if (planned[q] == 2) ThruHalf++; else ThruOneArm++;
            }
            for (int i = 0; i < add.Length; i++)
            {
                if (add[i] == null) continue;
                var e = map.edges[i];
                var ez = e.lmEase;
                if (ez == null) e.lmEase = add[i].ToArray();
                else
                {
                    var nz = new Ease[ez.Length + add[i].Count];
                    System.Array.Copy(ez, nz, ez.Length);
                    for (int k = 0; k < add[i].Count; k++) nz[ez.Length + k] = add[i][k];
                    e.lmEase = nz;
                }
                ThruEdges++;
            }
            ThruTurnPass(map);
            ThruMs = (float)clock.Elapsed.TotalMilliseconds;
        }

        /// <summary>From the final lines (every shift laid): in each direction of each marked straight pair, the
        /// approach's inner lanes that land on the far arm's ONCOMING lanes are LEFT ONLY where the node has a
        /// left, its outer lanes that land past the far curb RIGHT ONLY where it has a right (OSM's turn:lanes
        /// silent; at least one lane still runs on through). The marks (CityMeshes.ThroughTurnMarks) and the traffic
        /// (CityTraffic.TurnOnlyLanes) read them.</summary>
        static void ThruTurnPass(CityMap map)
        {
            foreach (var p in thruSeen)
                for (int dir = 0; dir < 2; dir++)
                {
                    var In = dir == 0 ? p.A : p.B; var Out = dir == 0 ? p.B : p.A;
                    float sIn = dir == 0 ? p.sA : p.sB, sOut = dir == 0 ? p.sB : p.sA;
                    Vector2 dIn = dir == 0 ? p.dA : p.dB, dOut = dir == 0 ? p.dB : p.dA;
                    float c = ThruCarryOf(In, sIn, dIn, Out, sOut, dOut);
                    ThruWorld(In, sIn, In.b == p.n, c, 0f, twA); ThruWorld(Out, sOut, Out.a == p.n, 0f, 0f, twB);
                    int turn = ThruOsmTurn(map, In, p.n, out int osmN);
                    var r = ThruLand(twA, twB, turn, osmN);
                    if (r.lanes < 0 || (r.oncBits == 0 && r.curbBits == 0)) { ThruTurnNoBad++; continue; }
                    if (r.lanes < 2) { ThruTurnOneLane++; continue; }
                    if (r.lanes != osmN) { ThruTurnOsmN++; continue; }
                    ThruTurns(map, p.n, In.index, Out.index, -dIn, out bool hasL, out bool hasR);
                    int left = 0, right = 0;
                    if (hasL) for (int i = 0; i < r.lanes && ((r.oncBits >> i) & 1) != 0; i++) left |= 1 << i;
                    if (hasR) for (int i = r.lanes - 1; i >= 0 && ((r.curbBits >> i) & 1) != 0; i--) right |= 1 << i;
                    right &= ~left;
                    if (left == 0 && right == 0) { ThruTurnNoSide++; continue; }
                    if ((r.thrBits & ~(left | right)) == 0) { ThruTurnAllTurn++; continue; }     // every lane would turn: not a lane trap
                    bool forward = In.b == p.n;
                    long key = ((long)In.index << 1) | (forward ? 1L : 0L);
                    ThruTurnAdd.TryGetValue(key, out int was);
                    int now = was | left | (right << 8);
                    if (now == was) continue;
                    if (was == 0) ThruTurnApproaches++;
                    for (int i = 0; i < 8; i++) { if (((left >> i) & 1) != 0 && ((was >> i) & 1) == 0) ThruTurnLeft++; if (((right >> i) & 1) != 0 && ((was >> (i + 8)) & 1) == 0) ThruTurnRight++; }
                    ThruTurnAdd[key] = now;
                }
        }
    }
}
