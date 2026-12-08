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
        // side. Every arm of a junction FAN centres its own lanes on its own way line (DividerLat), so where the
        // two arms of a straight-through road split their lanes differently (F2B2 -> F1B3, F2B3 -> F3B2) or one
        // carries a lane more (F1B1 -> F1B2), the centre line and every lane line jump sideways inside the box:
        // 159 centre-line jogs over 0.5 m city-wide (126 of 1.8 m or more), the drivers' lanes pointing into the
        // oncoming ones across the box.
        //
        // THROUGH ALIGNMENT: at every fan, each straight-through pair of two-way arms with one centre line each
        // and lanes of one width has its yellows lined up at the box. The jog is split between the two arms where
        // both have room (half each: a lane's jog is half a lane on each, the curbs move least), else taken by the
        // arm that has room. Each arm's WHOLE cross-section (pavement, every line, the lanes' centre) moves by its
        // share with a SHIFT ease (the median tapers' kind, so everything that reads the line model follows: the
        // ribbon and its paint, the fans and curb returns at their trims, stop bars at the drawn yellow (round J's
        // BARS), the traffic lanes, the AI and race lines, the signal approaches):
        //   * held at full shift from the mouth over the approach (ThruHoldM: the stop bar and the arrows stand
        //     where the lanes run straight), then
        //   * eased back onto the arm's own line over MUTCD's length (3B.12-3B.13: L = W S^2/60 to 40 mph, W S
        //     from 45; the urban floor 30.5 m; FlooredLength), BEYOND the box.
        // Every lane keeps its width (3.66 m) and every approach its lanes at its stop bar; the lane a direction
        // has more on one side of the box now lies on the OUTSIDE (a lane that turns there) instead of pointing
        // into the oncoming lanes. The shift is zero at the far mouth of the run (the next junction's own pairs
        // are judged as they were), never runs onto a bridge or tunnel, and only runs on through mitred 2-arm
        // joints of the same width (RoomAlong's rule).
        // Not handled (counted, ThruLog): a centre turn lane on either arm (c2: a TWLTL opening at the box needs a
        // two-sided taper, not a shift), a one-way arm, lanes of different widths, a jog over 2 x ThruMaxArmM, an
        // arm in two straight pairs, short inner roads between two fans, and runs with no room for the taper.

        /// <summary>The trims of the solve being built (CityMeshes sets it before BuildEases): the fans, their
        /// arms' trims and the paved clusters' internal edges.</summary>
        public static CityMeshes.Trims ThroughTrims;

        /// <summary>The full shift is held this far past the mouth (the stop bar, the lane-use arrows and the
        /// queue: the driver's line runs straight into and across the box, the taper is further back), shortened
        /// where the run is short but never under <see cref="ThruHoldMinM"/> (a taper that ends at the stop bar is
        /// the diagonal yellow of the owner's shot 1).</summary>
        public const float ThruHoldM = 30f, ThruHoldMinM = 10f;
        /// <summary>No arm moves by more than this (its curbs and walks move with it: a full lane, 3.66 m, opened grass
        /// strips and moved lamps in the first pictures at E 7th St / N McDowell St): a lane's jog is shared, half each
        /// where both arms have room, at worst 3.0 / 0.66 m (S Mint St at W Morehead St, his best match: 2.76 / 1.01).</summary>
        public const float ThruMaxArmM = 3.0f;
        /// <summary>A jog this small is left alone (the check counts over 0.5 m).</summary>
        public const float ThruMinM = 0.3f;
        /// <summary>A road shorter than this between two junction nodes is an inner road of a split junction
        /// (round J's strips, CitySignals' 40 m cluster): never aligned.</summary>
        public const float ThruInnerM = 40f;

        /// <summary>For the audit (the last BuildEases): straight two-way pairs seen at fans, aligned (half each /
        /// one arm), already within ThruMinM, and left by reason.</summary>
        public static int ThruPairs, ThruAligned, ThruHalf, ThruOneArm, ThruSmall, ThruLeftCentreLane, ThruLeftOneWay,
                          ThruLeftWidths, ThruLeftBig, ThruLeftShared, ThruLeftInner, ThruLeftRoom, ThruLeftUnmarked, ThruEdges, ThruPartial;
        public static float ThruMaxShiftM, ThruSumShiftM, ThruMs, ThruShortHold, ThruUnfloored;
        public static readonly List<string> ThruLog = new List<string>();

        /// <summary>A through shift's tag (negative, unique per node: never a join's EaseTag).</summary>
        public static long ThruTag(int node) => -(5000000L + node);
        /// <summary>(JunctionMeasures tags its eases -(7000000 + edge): the range is one million nodes.)</summary>
        public static bool IsThruTag(long tag) => tag <= -5000000L && tag > -6000000L;

        /// <summary>MUTCD's lane-shift length per metre across (3B.12-3B.13, the brief's rule): S^2/60 below 45 mph,
        /// S from 45 (S in mph; the ratio is unit-free).</summary>
        static float ThruRate(CityMap.Edge e) { float mph = SpeedMph(e); return mph < 45f ? mph * mph / 60f : mph; }

        /// <summary>The through alignment's own shift at s (+ left of a->b): the arrow groups allow a lane that
        /// runs at full width under this constant shift (CityMeshes.Marks Group).</summary>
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
            $"({ThruHalf} on both arms, {ThruOneArm} on one arm; {ThruEdges} edges shifted, max {ThruMaxShiftM:0.00} m, {ThruShortHold:0} tapers with a shortened hold, {ThruUnfloored:0} at MUTCD's length under the 30.5 m floor), " +
            $"already within {ThruMinM} m {ThruSmall}; left: centre turn lane {ThruLeftCentreLane}, one-way {ThruLeftOneWay}, unmarked {ThruLeftUnmarked}, " +
            $"lane widths differ {ThruLeftWidths}, over {2f * ThruMaxArmM:0.0} m {ThruLeftBig}, arm in two pairs {ThruLeftShared}, inner road {ThruLeftInner}, " +
            $"no room for the taper {ThruLeftRoom}, half aligned (one arm's taper had no room) {ThruPartial}; {ThruMs:0.0} ms";

        /// <summary>The centre yellow's lateral at s in the frame of TRAVEL (+ right of travel; flip: the edge is
        /// travelled a -> b), NaN when the edge draws none or more than one centre line.</summary>
        static float ThruYellow(CityMap.Edge e, float s, bool flip, List<LineAt> tmp)
        {
            LinesAt(e, s, tmp);
            var lay = LayoutOf(e);
            float lo = float.MaxValue, hi = float.MinValue;
            foreach (var l in tmp)
            {
                if (l.k < 0 || l.k >= lay.kind.Length) continue;
                byte kd = lay.kind[l.k];
                if (kd != KYellow && kd != KYellowDash) continue;
                float x = flip ? -l.lat : l.lat;
                lo = Mathf.Min(lo, x); hi = Mathf.Max(hi, x);
            }
            if (lo > hi) return float.NaN;
            if (hi - lo > 0.6f) return float.NaN;     // two centre lines apart: a centre lane, not one double yellow
            return 0.5f * (lo + hi);
        }

        /// <summary>The width of one lane on an edge's line set (pavement less shoulders over its lanes).</summary>
        static float ThruLaneW(CityMap.Edge e)
        {
            int n = e.hasLset ? e.lsNF + e.lsNB + (e.lsCentre == 2 ? 1 : 0) : Mathf.Max(1, e.lanes);
            float band = ((e.lmPlus != 0f || e.lmMinus != 0f) ? e.lmPlus + e.lmMinus : e.width) - e.shl - e.shr;
            return n > 0 ? band / n : band;
        }

        /// <summary>The run a shift at node <paramref name="n"/> may use on <paramref name="e"/>: on through mitred
        /// 2-arm joints (a shift moves the whole cross-section, so it runs on where the width changes too: both sides
        /// of that joint move together and its own step is untouched - LineModel's SHIFTRUN rule), never onto a
        /// bridge or tunnel or a one-way piece; less the near mouth's trim and the far fan's trim (the next junction
        /// is judged as it was). farNode / farEdge: where it stops.</summary>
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
                if (pi < 0) { total -= t.TrimAt(cur, far); break; }      // a fan (its mouth) or a dead end
                var p = map.edges[pi];
                if (p == cur || p.a == p.b || p.bridge || p.tunnel || p.oneway != cur.oneway || map.nodeEdges[far].Count != 2) break;
                total += p.length;
                cur = p; from = far;
            }
            return total - t.TrimAt(e, n);
        }

        /// <summary>The CLEAN stretches of the run from node <paramref name="n"/> along <paramref name="e"/> (the same walk
        /// as <see cref="ThruRoom"/>): distances from the mouth (x = from, y = to) where no painted line and neither
        /// pavement edge moves sideways (under 2 cm per 2 m) - a taper laid there is the only move the road makes (a taper
        /// over a bay's or a relay's own move added the two: the line gate read 5.9 m in 45 m). Up to
        /// <paramref name="room"/>.</summary>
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
                havePrev = false;   // a joint: the next edge's laterals are in its own frame (its first sample is not compared)
            }
            if (runFrom >= 0f && prevD - runFrom > 0.5f) res.Add(new Vector2(runFrom, prevD));
            return res;
        }

        /// <summary>The longest clean stretch after the least hold, within [0, room] (metres).</summary>
        static float ThruCleanLongest(List<Vector2> clean, float room)
        {
            float best = 0f;
            foreach (var w in clean)
            {
                float a = Mathf.Max(w.x, ThruHoldMinM), b = Mathf.Min(w.y, room);
                if (b - a > best) best = b - a;
            }
            return best;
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

        /// <summary>Where the taper of a shift of <paramref name="w"/> goes: the first clean stretch after the least hold
        /// (within the plan's share of its run) long enough for MUTCD's length; its start is the hold (up to
        /// <see cref="ThruHoldM"/> where the stretch allows), its length the floored one where it fits.</summary>
        static bool ThruWindow(in ThruPlan p, CityMap.Edge e, float room, float w, out float start, out float len)
        {
            start = -1f; len = 0f;
            float need = w * ThruRate(e), fl = FlooredLength(e, w);
            if (p.clean == null) return false;
            foreach (var win in p.clean)
            {
                float a = Mathf.Max(win.x, ThruHoldMinM), b = Mathf.Min(win.y, room);
                if (b - a < need - 0.01f) continue;
                len = Mathf.Max(need, Mathf.Min(fl, b - a));
                start = Mathf.Max(a, Mathf.Min(ThruHoldM, b - len));
                return true;
            }
            return false;
        }

        /// <summary>Called at the end of BuildEases with the switch on: every fan's straight-through pairs lined up
        /// (see above). Reads the lines as the eases so far draw them (LinesAt), adds tagged shift eases.</summary>
        static void BuildThroughShifts(CityMap map, System.Func<CityMap.Edge, int, int> partner)
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            ThruPairs = ThruAligned = ThruHalf = ThruOneArm = ThruSmall = ThruLeftCentreLane = ThruLeftOneWay = ThruLeftWidths = 0;
            ThruLeftBig = ThruLeftShared = ThruLeftInner = ThruLeftRoom = ThruLeftUnmarked = ThruEdges = ThruPartial = 0;
            ThruMaxShiftM = 0f; ThruSumShiftM = 0f; ThruShortHold = 0f; ThruUnfloored = 0f; ThruLog.Clear();
            var t = ThroughTrims;
            if (t == null || t.patch == null || t.mitre == null) { ThruMs = 0f; return; }
            var arms = new List<ThruArm>(8);
            var tmp = new List<LineAt>(16);
            var plans = new List<ThruPlan>(512);
            int pairN = 0;
            void Log(string s) { if (ThruLog.Count < 600) ThruLog.Add(s); }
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
                // an arm straight on to two others (a skewed 5-way): neither pair is aligned
                for (int i = 0; i < arms.Count; i++)
                    for (int k = i + 1; k < arms.Count; k++)
                        if (Vector2.Dot(arms[i].d, arms[k].d) <= -0.94f)
                        { var ai = arms[i]; ai.pairs++; arms[i] = ai; var ak = arms[k]; ak.pairs++; arms[k] = ak; }
                for (int i = 0; i < arms.Count; i++)
                    for (int k = i + 1; k < arms.Count; k++)
                    {
                        var A = arms[i]; var B = arms[k];
                        if (Vector2.Dot(A.d, B.d) > -0.94f) continue;       // straight on, within 20 deg (the check's rule)
                        if (A.e.oneway || B.e.oneway) { if (!(A.e.oneway && B.e.oneway)) ThruLeftOneWay++; continue; }
                        ThruPairs++;
                        if (A.pairs > 1 || B.pairs > 1) { ThruLeftShared++; continue; }
                        // travel A -> B: A arrives (a -> b when its b end is n), B leaves (a -> b from its a end)
                        bool flipA = A.e.b == n, flipB = B.e.a == n;
                        if ((A.e.hasLset && A.e.lsCentre == 2) || (B.e.hasLset && B.e.lsCentre == 2)) { ThruLeftCentreLane++; continue; }
                        float ya = ThruYellow(A.e, A.s, flipA, tmp), yb = ThruYellow(B.e, B.s, flipB, tmp);
                        if (float.IsNaN(ya) || float.IsNaN(yb)) { ThruLeftUnmarked++; continue; }
                        float delta = yb - ya;                                   // travel-right metres
                        if (Mathf.Abs(delta) <= ThruMinM) { ThruSmall++; continue; }
                        string nm = A.e.name == B.e.name ? A.e.name : A.e.name + " / " + B.e.name;
                        if (Mathf.Abs(ThruLaneW(A.e) - ThruLaneW(B.e)) > 0.1f)
                        { ThruLeftWidths++; Log($"n{n} '{nm}' jog {delta:+0.00;-0.00}: lane widths {ThruLaneW(A.e):0.00} / {ThruLaneW(B.e):0.00} m"); continue; }
                        if (Mathf.Abs(delta) > 2f * ThruMaxArmM) { ThruLeftBig++; Log($"n{n} '{nm}' jog {delta:+0.00;-0.00}: over {2f * ThruMaxArmM:0.0} m"); continue; }
                        // a short road between two junction nodes: an inner road of a split junction (its lines are
                        // the strips' business, round J), never shifted
                        bool InnerRoad(CityMap.Edge e) => e.length < ThruInnerM && map.nodeEdges[e.a].Count >= 3 && map.nodeEdges[e.b].Count >= 3;
                        if (InnerRoad(A.e) || InnerRoad(B.e)) { ThruLeftInner++; continue; }
                        float roomA = ThruRoom(map, partner, t, A.e, n, out int fnA, out int feA);
                        float roomB = ThruRoom(map, partner, t, B.e, n, out int fnB, out int feB);
                        float jog = Mathf.Abs(delta);
                        // what each arm can take: its room over MUTCD's rate (the brief's L = W S^2/60, W S from 45 mph),
                        // never more than a lane. A run shifted from both its ends (another fan's pair at its far end) is
                        // shared - settled after every node is planned (below); here the whole room
                        // (and the taper only where nothing else moves: the arm's longest clean stretch after the hold)
                        var cleanA = ThruClean(map, partner, t, A.e, n, roomA, tmp);
                        var cleanB = ThruClean(map, partner, t, B.e, n, roomB, tmp);
                        float capA = Mathf.Min(ThruMaxArmM, ThruCleanLongest(cleanA, roomA) / ThruRate(A.e));
                        float capB = Mathf.Min(ThruMaxArmM, ThruCleanLongest(cleanB, roomB) / ThruRate(B.e));
                        int lanesA = A.e.hasLset ? A.e.lsNF + A.e.lsNB : A.e.lanes, lanesB = B.e.hasLset ? B.e.lsNF + B.e.lsNB : B.e.lanes;
                        float shareA, shareB;
                        // a lane more on one arm: that arm takes the whole jog where it can (the through lanes of the
                        // narrower road keep their place; the added lane lies on one side - the owner's rule for bays)
                        if (lanesA > lanesB && capA >= jog) { shareA = 1f; shareB = 0f; }
                        else if (lanesB > lanesA && capB >= jog) { shareA = 0f; shareB = 1f; }
                        // else half each where both can, else in proportion to what each can take
                        else if (capA >= 0.5f * jog && capB >= 0.5f * jog) { shareA = 0.5f; shareB = 0.5f; }
                        else if (capA + capB >= jog) { shareA = capA / (capA + capB); shareB = 1f - shareA; }
                        else
                        {
                            ThruLeftRoom++;
                            Log($"n{n} '{nm}' jog {delta:+0.00;-0.00}: no room (A e{A.e.index} {roomA:0} m: {capA:0.00} m at {ThruRate(A.e):0.0}:1, B e{B.e.index} {roomB:0} m: {capB:0.00} m at {ThruRate(B.e):0.0}:1)");
                            continue;
                        }
                        // A moves +share*delta (toward B's yellow), B moves -share*delta; travel-right -> edge (+ left of a->b)
                        int pairId = pairN++;
                        if (shareA > 0f) plans.Add(new ThruPlan { edge = A.e.index, node = n, farNode = fnA, farEdge = feA, room = roomA, trim = t.TrimAt(A.e, n),
                                                                  shiftEdge = (flipA ? -1f : 1f) * shareA * delta, what = nm, pair = pairId, clean = cleanA });
                        if (shareB > 0f) plans.Add(new ThruPlan { edge = B.e.index, node = n, farNode = fnB, farEdge = feB, room = roomB, trim = t.TrimAt(B.e, n),
                                                                  shiftEdge = (flipB ? -1f : 1f) * -shareB * delta, what = nm, pair = pairId, clean = cleanB });
                    }
            }
            // a run shifted from both its ends shares its room (each shift is zero where the other's hold begins)
            var planAt = new Dictionary<long, int>();
            var add = new List<Ease>[map.edges.Length];
            var placed = new int[pairN]; var planned = new int[pairN];
            foreach (var p in plans) planned[p.pair]++;
            // a run shifted from both ends: each end its share of the room, in proportion to its length. A pair one of
            // whose tapers then has no room is dropped whole (half a jog is still a jog, with a taper more), and the
            // shares settled once more without it
            var dropped = new bool[pairN];
            float RoomOf(ThruPlan p, out float need)
            {
                need = Mathf.Abs(p.shiftEdge) * ThruRate(map.edges[p.edge]);   // MUTCD's length (the least)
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
                    if (!ThruWindow(p, map.edges[p.edge], rm, Mathf.Abs(p.shiftEdge), out _, out _))
                    {
                        dropped[p.pair] = true;
                        Log($"n{p.node} '{p.what}' e{p.edge} {p.shiftEdge:+0.00;-0.00}: run {p.room:0} m (its share {rm:0} m) has no clean stretch of {nd:0} m after the hold (pass {pass + 1})");
                    }
                }
            }
            planAt.Clear();
            for (int i = 0; i < plans.Count; i++) if (!dropped[plans[i].pair]) planAt[((long)plans[i].edge << 32) | (uint)plans[i].node] = i;
            // the last check before anything is laid: a pair whose taper still has no room is left as it was (whole)
            foreach (var p in plans)
                if (!dropped[p.pair] && !ThruWindow(p, map.edges[p.edge], RoomOf(p, out _), Mathf.Abs(p.shiftEdge), out _, out _)) dropped[p.pair] = true;
            foreach (var p in plans)
            {
                if (dropped[p.pair]) continue;
                var e = map.edges[p.edge];
                float w = Mathf.Abs(p.shiftEdge);
                float room = RoomOf(p, out float need);
                // the taper in the first clean stretch after the least hold (the floored length where it fits); the
                // hold is everything before it
                if (!ThruWindow(p, e, room, w, out float hold, out float len)) continue;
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
            ThruMs = (float)clock.Elapsed.TotalMilliseconds;
        }
    }
}
