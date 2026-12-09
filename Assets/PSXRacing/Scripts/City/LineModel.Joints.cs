using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.City
{
    /// <summary>
    /// ROUND D (12-08; the owner on PC108's Uptown Loop: "I also still see inconsistent road paths/lines"; the
    /// route sweep at u01750: "where the concrete bridge deck meets the asphalt, the right lane's solid edge line
    /// kinks sharply left by close to a lane width and then swings back right"): JOINTS ALONG ONE CARRIAGEWAY.
    /// PSX_CITY_JOINTFIX (=1 on, =0 off, unset: <see cref="JointFixDefault"/>; the LAB row "jointfix", built in).
    ///
    /// CAUSE 1, THE LANE COUNT THAT DIPS OR BUMPS. OSM tags lanes per way, and a carriageway is cut into ways at
    /// every bridge, speed sign and ramp. A short way whose count differs from BOTH its neighbours' (I-277 after
    /// the 12th Street on-ramp: the 49 m deck lanes=4, the next 65 m lanes=3, then the split into 2 + 2) made the
    /// line model end a lane and open it again inside a few car lengths: each taper squeezed into the room its
    /// wide run has (LineModel.RoomAlong: 13:1 at 50 mph where MUTCD's W S needs 50:1), the edge line swinging a
    /// lane in and out. No road is built that way: a lane that ends needs L = W S (W S^2 / 60 under 45 mph) to
    /// end and as much to open again.
    ///
    /// THE FIT (at load, after the lane fit and before the line model's offsets: the graph is untouched, and
    /// everything that reads an edge's lanes - ribbon, paint, shoulders, barriers, decks, traffic, the AI line -
    /// follows). Along every chain of one-way pieces through plain two-arm nodes:
    ///   DIP   a run of pieces with fewer lanes than the piece before AND what follows (the next piece; at the
    ///         chain's end, the lanes of the legs it splits into; at its head, the lanes that merge into it),
    ///         shorter than the tapers it would need (one lane's taper each end; one in all where one end is a
    ///         merge or split): the lane runs on - the run takes the lower of the two counts, the lanes it had
    ///         keep their place and the new one lies on the side the neighbour has it.
    ///   BUMP  a run with more lanes than both, shorter than its two tapers: the lane is not opened - the run
    ///         takes the higher of the two counts, losing the lane on the side its neighbour lacks it.
    ///   The taper: MUTCD's W S (W S^2 / 60 under 45 mph) on a freeway, an expressway or a ramp; the turn bay's
    ///   8:1 to 15:1 on a surface street (its extra lane is a bay: two bays 150 m apart stay two bays).
    /// A run whose neighbours carry the lane on different sides is left (counted). One real lane-count change at
    /// a plain joint is needed either side: a single piece between a merge and a split is the merge's and the
    /// split's own business (round A).
    /// </summary>
    public static partial class LineModel
    {
        /// <summary>The shipping default (OFF until K1 / K2, the line gate and the pictures pass).</summary>
        public const bool JointFixDefault = false;
        /// <summary>A field: a tool may flip it, then reload the map and re-solve the trims.</summary>
        public static bool JointFix = System.Environment.GetEnvironmentVariable("PSX_CITY_JOINTFIX") == "1"
            || (System.Environment.GetEnvironmentVariable("PSX_CITY_JOINTFIX") != "0" && JointFixDefault);
        public static bool JointFixOn => JointFix;
        /// <summary>PSX_CITY_JOINTFIX_DIPS=0 / _BUMPS=0: that part off (the A/B of one part).</summary>
        static readonly bool jfDips = System.Environment.GetEnvironmentVariable("PSX_CITY_JOINTFIX_DIPS") != "0",
                             jfBumps = System.Environment.GetEnvironmentVariable("PSX_CITY_JOINTFIX_BUMPS") != "0";

        public static readonly List<string> JointFixLog = new List<string>();
        public static int JointFitDips, JointFitBumps, JointFitEdges, JointFitSides, JointFitNoProfile, JointFitChains, JointFitLong, JointFitBays;
        public static float JointFitM;
        /// <summary>The edges whose lane count the fit changed, and the merge / split nodes whose trunk it changed
        /// (round A reads them: a trunk that now carries the sum of its legs).</summary>
        public static readonly HashSet<int> JointFitEdgeSet = new HashSet<int>();
        public static readonly HashSet<int> JointFitEndNodes = new HashSet<int>();

        /// <summary>One line for the sanity check: what the fix did on this map.</summary>
        public static string JointFixReport() => !JointFixOn ? "off"
            : string.Format(System.Globalization.CultureInfo.InvariantCulture,
                "lane fit along one-way chains: {0} dips filled, {1} bumps taken out ({2} edges, {3:0} m) in {4} chains with a lane-count change; left: {5} runs whose neighbours carry the lane on different sides, {6} no profile for the count, {7} dips / bumps long enough for their tapers, {8} turn bays (the bay rules draw them); tapers at plain joints (last trims solve): {9} raised toward MUTCD's length (+{10:0} m in all; {11} of them bay tapers), {12} still short of it for room; splits whose changed trunk holds its lanes to the node {13}",
                JointFitDips, JointFitBumps, JointFitEdges, JointFitM, JointFitChains, JointFitSides, JointFitNoProfile, JointFitLong, JointFitBays,
                JointTapersRaised, JointTapersAddedM, JointTapersBay, JointTapersShort, JointSplitHolds);

        /// <summary>The least speed-change lane a ramp's lane keeps beside a freeway before it may taper away.</summary>
        public const float JointSpeedChangeM = 150f;

        static bool JfOk(CityMap.Edge e) =>
            e != null && e.oneway && e.a != e.b && !e.roundabout && e.profile >= 0 && e.profile < RoadProfiles.All.Length && RoadProfiles.All[e.profile].oneway;
        static int JfLanes(CityMap.Edge e) => RoadProfiles.All[e.profile].lanes;

        static int JfNext(CityMap map, CityMap.Edge e)
        {
            var l = map.nodeEdges[e.b];
            if (l == null || l.Count != 2) return -1;
            int o = l[0] == e.index ? l[1] : l[0];
            if (o == e.index) return -1;
            var x = map.edges[o];
            return JfOk(x) && x.a == e.b ? o : -1;
        }
        static int JfPrev(CityMap map, CityMap.Edge e)
        {
            var l = map.nodeEdges[e.a];
            if (l == null || l.Count != 2) return -1;
            int o = l[0] == e.index ? l[1] : l[0];
            if (o == e.index) return -1;
            var x = map.edges[o];
            return JfOk(x) && x.b == e.a ? o : -1;
        }

        /// <summary>Are the edge's lanes [fromLeft, fromLeft + count) all turn-only in its line set (bit 0 the leftmost)?
        /// None asked: yes.</summary>
        static bool JfTurnOnly(CityMap.Edge e, int fromLeft, int count)
        {
            if (count <= 0) return true;
            if (!e.hasLset || fromLeft < 0) return false;
            int bits = e.lsTurnOnly & 0xFF;
            for (int q = fromLeft; q < fromLeft + count; q++) if ((bits & (1 << q)) == 0) return false;
            return true;
        }

        /// <summary>The lanes that merge into a chain's head (every other arm a one-way piece arriving), or -1.</summary>
        static int JfSupply(CityMap map, CityMap.Edge head)
        {
            var l = map.nodeEdges[head.a];
            if (l == null || l.Count < 3) return -1;
            int sum = 0;
            foreach (int o in l)
            {
                if (o == head.index) continue;
                var x = map.edges[o];
                if (!JfOk(x) || x.b != head.a) return -1;
                sum += JfLanes(x);
            }
            return sum;
        }
        /// <summary>The lanes of the legs a chain's tail splits into (every other arm a one-way piece leaving), or -1.</summary>
        static int JfDemand(CityMap map, CityMap.Edge tail)
        {
            var l = map.nodeEdges[tail.b];
            if (l == null || l.Count < 3) return -1;
            int sum = 0;
            foreach (int o in l)
            {
                if (o == tail.index) continue;
                var x = map.edges[o];
                if (!JfOk(x) || x.a != tail.b) return -1;
                sum += JfLanes(x);
            }
            return sum;
        }

        /// <summary>CityMap's loader calls this after the lane fit and before <see cref="Init"/> reads the offsets.</summary>
        public static void ApplyJointFit(CityMap map, float[] taprOff)
        {
            JointFixLog.Clear(); JointFitEdgeSet.Clear(); JointFitEndNodes.Clear();
            JointFitDips = JointFitBumps = JointFitEdges = JointFitSides = JointFitNoProfile = JointFitChains = JointFitLong = JointFitBays = 0; JointFitM = 0f;
            if (!JointFixOn || map == null || map.edges == null || map.nodeEdges == null || taprOff == null) return;
            var E = map.edges;
            var seen = new bool[E.Length];
            var chain = new List<int>(32);
            for (int i0 = 0; i0 < E.Length; i0++)
            {
                if (seen[i0] || !JfOk(E[i0])) continue;
                int cur = i0;
                for (int guard = 0; guard < 4000; guard++)
                {
                    int prev = JfPrev(map, E[cur]);
                    if (prev < 0 || prev == i0 || seen[prev]) break;
                    cur = prev;
                }
                chain.Clear();
                for (int guard = 0; guard < 4000 && cur >= 0 && !seen[cur]; guard++) { chain.Add(cur); seen[cur] = true; cur = JfNext(map, E[cur]); }
                if (chain.Count >= 2) JfChain(map, taprOff, chain);
            }
            if (JointFitEdges > 0) Debug.Log("[city] joint fit (PSX_CITY_JOINTFIX): " + JointFixReport());
        }

        static void JfChain(CityMap map, float[] taprOff, List<int> chain)
        {
            var E = map.edges;
            int k = chain.Count;
            bool any = false;
            for (int i = 1; i < k; i++) if (JfLanes(E[chain[i]]) != JfLanes(E[chain[0]])) { any = true; break; }
            if (!any) return;
            JointFitChains++;
            int su = JfSupply(map, E[chain[0]]), sd = JfDemand(map, E[chain[k - 1]]);
            const float w = RoadProfiles.LaneM;
            for (int pass = 0; pass < 6; pass++)
            {
                bool changed = false;
                int i = 0;
                while (i < k)
                {
                    int n = JfLanes(E[chain[i]]);
                    int j = i;
                    float len = E[chain[i]].length, mph = SpeedMph(E[chain[i]]);
                    while (j + 1 < k && JfLanes(E[chain[j + 1]]) == n) { j++; len += E[chain[j]].length; mph = Mathf.Max(mph, SpeedMph(E[chain[j]])); }
                    bool realL = i > 0, realR = j < k - 1;
                    int L = realL ? JfLanes(E[chain[i - 1]]) : (su >= 0 ? su : n);
                    int R = realR ? JfLanes(E[chain[j + 1]]) : (sd >= 0 ? sd : n);
                    int runStart = i, runEnd = j;
                    i = j + 1;
                    if (!realL && !realR) continue;
                    bool dip = L > n && R > n, bump = L < n && R < n;
                    if (!dip && !bump) continue;
                    if ((dip && !jfDips) || (bump && !jfBumps)) continue;
                    int target = dip ? Mathf.Min(L, R) : Mathf.Max(L, R);
                    int dn = Mathf.Abs(target - n);
                    // the side: from a real neighbour (the one that has the target count first)
                    CityMap.Edge first = E[chain[runStart]], last = E[chain[runEnd]];
                    int kL = -1, kR = -1; bool sidesOk = true, bay = true;
                    for (int q = 0; q < 2; q++)
                    {
                        bool left = q == 0;
                        if (left ? !realL : !realR) continue;
                        var D = left ? E[chain[runStart - 1]] : E[chain[runEnd + 1]];
                        var P = left ? first : last;
                        int m = JfLanes(D);
                        float oD = taprOff[D.index], oP = taprOff[P.index];
                        // how far the neighbour's lane band reaches past this run's on each side (dip), or falls short (bump)
                        float dLm = (oD + m * w * 0.5f) - (oP + n * w * 0.5f), dRm = (oP - n * w * 0.5f) - (oD - m * w * 0.5f);
                        if (!dip) { dLm = -dLm; dRm = -dRm; }
                        int xL = Mathf.RoundToInt(dLm / w), xR = Mathf.RoundToInt(dRm / w);
                        if (Mathf.Abs(dLm - xL * w) > 0.6f || Mathf.Abs(dRm - xR * w) > 0.6f || xL < 0 || xR < 0) { sidesOk = false; break; }
                        // of the neighbour's xL + xR lanes more (fewer), this run takes dn: one-sided, or the whole difference
                        int tL, tR;
                        if (xL + xR == dn) { tL = xL; tR = xR; }
                        else if (xL == 0 && xR >= dn) { tL = 0; tR = dn; }
                        else if (xR == 0 && xL >= dn) { tL = dn; tR = 0; }
                        else { sidesOk = false; break; }
                        if (kL < 0) { kL = tL; kR = tR; }
                        else if (kL != tL || kR != tR) { sidesOk = false; break; }
                        // a dip's lanes are the neighbour's: turn bays there? (its lanes next to this run's band)
                        if (dip) bay &= JfTurnOnly(D, xL - tL, tL) && JfTurnOnly(D, m - xR, tR);
                    }
                    if (!sidesOk || kL < 0) { if (pass == 0) JointFitSides++; continue; }
                    // a bump's lanes are its own: turn bays?
                    if (bump) { bay = true; for (int q = runStart; q <= runEnd; q++) bay &= JfTurnOnly(E[chain[q]], 0, kL) && JfTurnOnly(E[chain[q]], n - kR, kR); }
                    // A TURN BAY (the line set's turn-only lanes) is a bay however short: it opens on the bay taper (8:1 to
                    // 15:1) and the bay rules draw it; it is never taken out, and two bays are joined only where the gap
                    // between them is shorter than their two bay tapers. Any other lane ends and opens on MUTCD's taper
                    // (W S, W S^2 / 60 under 45 mph) on a freeway, an expressway or a ramp, on the bay taper on a street.
                    if (bump && bay) { if (pass == 0) JointFitBays++; continue; }
                    bool fast = !bay && (first.cls >= 4 || first.link);
                    float rate = fast ? (mph >= 42.5f ? mph : mph * mph / 60f) : BayTaperRate(mph);
                    float need = dn * w * rate * (realL && realR ? 2f : 1f);
                    // beside a FREEWAY's merge or split the lane that ends there is a ramp's: it needs its speed-change lane
                    // (Green Book tables 10-3 / 10-5: some 150 m and more at these speeds) before its taper - a lane the
                    // map opens again sooner than that is the ramp's own lane running on (I-277 after the Mint Street
                    // ramp: 213 m tagged lanes=3 between the 3 + 2 merge and the 4-lane deck)
                    if (dip && fast && first.cls >= 5 && !(realL && realR)) need += JointSpeedChangeM;
                    if (len >= need) { if (pass == 0) JointFitLong++; continue; }
                    // every piece must have a profile for the count
                    bool fits = true;
                    for (int q = runStart; q <= runEnd; q++)
                    {
                        var e = E[chain[q]];
                        int pi = RoadProfiles.IndexFor(e.cls, e.link, true, target, false);
                        if (pi < 0 || pi >= RoadProfiles.All.Length || RoadProfiles.All[pi].lanes != target || !RoadProfiles.All[pi].oneway) { fits = false; break; }
                    }
                    if (!fits) { if (pass == 0) JointFitNoProfile++; continue; }
                    // a dip adds kL lanes on the left and kR on the right; a bump takes them off
                    float dOff = (dip ? 1f : -1f) * (kL - kR) * w * 0.5f;
                    for (int q = runStart; q <= runEnd; q++)
                    {
                        var e = E[chain[q]];
                        int pi = RoadProfiles.IndexFor(e.cls, e.link, true, target, false);
                        var pr = RoadProfiles.All[pi];
                        int was = JfLanes(e);
                        e.profile = pi; e.width = pr.Width; e.shl = pr.shl; e.shr = pr.shr; e.lanes = pr.lanes;
                        if (e.hasLset)
                        {
                            e.lsNF = (byte)pr.lanes; e.lsNB = 0; e.lsCentre = 0;
                            // the turn-only bits count from the left lane
                            int bits = e.lsTurnOnly & 0xFF;
                            bits = dip ? bits << kL : bits >> kL;
                            // a gap between two bays filled: the lane is the bays' turn lane
                            if (dip && bay) { for (int q2 = 0; q2 < kL; q2++) bits |= 1 << q2; for (int q2 = pr.lanes - kR; q2 < pr.lanes; q2++) bits |= 1 << q2; }
                            e.lsTurnOnly = (ushort)((e.lsTurnOnly & 0xFF00) | (bits & ((1 << pr.lanes) - 1) & 0xFF));
                        }
                        taprOff[e.index] += dOff;
                        JointFitEdgeSet.Add(e.index);
                        JointFitEdges++; JointFitM += e.length;
                        if (JointFixLog.Count < 400)
                            JointFixLog.Add(string.Format(System.Globalization.CultureInfo.InvariantCulture,
                                "{0} e{1} '{2}' way {3} {4:0} m ({5:0},{6:0}): {7} -> {8} lanes ({9} L {10} R; run {11:0} m of {12:0} m needed at {13:0} mph; before {14}, after {15})",
                                dip ? "DIP" : "BUMP", e.index, e.name, e.wayId, e.length, e.pts[0].x, e.pts[0].y, was, pr.lanes, kL, kR, len, need, mph,
                                realL ? L.ToString() : "merge " + L, realR ? R.ToString() : "split " + R));
                    }
                    if (!realL) JointFitEndNodes.Add(first.a);
                    if (!realR) { JointFitEndNodes.Add(last.b); if (target == sd) JfSplitRecord(map, last); }
                    if (dip) JointFitDips++; else JointFitBumps++;
                    changed = true;
                }
                if (!changed) break;
            }
        }

        // ================================================================
        //  THE SPLIT A FILLED RUN ENDS AT: THE TRUNK HOLDS ITS LANES TO THE NODE
        // ================================================================
        // I-277 before the US 74 split (n610): the 65 m tagged lanes=3 now carry the deck's four lanes, and the
        // split is 4 -> 2 + 2. The join rule there (BuildEases, both edges step) eased the trunk's two left lanes
        // away over the 90 m class floor before the node, the 2-lane link then starting from nothing: the fault
        // moved from the deck to the split. A trunk the fit changed, whose lanes now equal its two legs' at a
        // split, keeps its full width to the node; the through leg is shifted flush onto its lanes on the held
        // side (the join's own shift, as before) and the leg that leaves on the other side is shifted so that its
        // LANES lie on the trunk's lanes there (lane to lane, not edge to edge: a ramp's shoulder is narrower),
        // each easing back onto its own line over MUTCD's shifting taper. The same device as the lane that
        // leaves on a branch (BranchDropAt), at the nodes the fit made balanced only.
        // PSX_CITY_JOINTFIX_HOLD=0: off (round A's merge / split pass may own these nodes instead).
        static readonly bool jfHold = System.Environment.GetEnvironmentVariable("PSX_CITY_JOINTFIX_HOLD") != "0";
        public static int JointSplitHolds;
        public static readonly List<string> JointSplitHoldLog = new List<string>();

        /// <summary>At load: the changed trunk's lane-count record at its split end says which side the lanes
        /// leave on (the leg that is not the straight continuation), so the join holds the other side.</summary>
        static void JfSplitRecord(CityMap map, CityMap.Edge trunk)
        {
            if (!jfHold || map.tapr == null) return;
            var l = map.nodeEdges[trunk.b];
            if (l == null || l.Count != 3) return;
            var tw = trunk.TangentAt(trunk.length);
            CityMap.Edge thru = null, br = null; float best = -2f;
            foreach (int o in l)
            {
                if (o == trunk.index) continue;
                var x = map.edges[o];
                float d = Vector2.Dot(tw, x.TangentAt(0f));
                if (d > best) { best = d; br = thru; thru = x; } else br = x;
            }
            if (thru == null || br == null) return;
            var tb = br.TangentAt(Mathf.Min(br.length, 20f)) + br.TangentAt(0f);
            int side = Vector2.Dot(tb, new Vector2(-tw.y, tw.x)) >= 0f ? 1 : -1;      // the branch's side: +1 the trunk's plus (left)
            var rec = new Tapr { edge = trunk.index, end = 1, side = (byte)(side > 0 ? 0 : 1), src = 4, flags = 2 | 4, dw = JfLanes(br) * RoadProfiles.LaneM, len = 0f, room = 0f, off = 0f };
            var list = new List<Tapr>(map.tapr.Length + 1);
            bool put = false;
            foreach (var t in map.tapr)
            {
                if (t.edge == trunk.index && t.end == 1 && (t.flags & 16) == 0) { if (!put) { list.Add(rec); put = true; } continue; }
                list.Add(t);
            }
            if (!put) list.Add(rec);
            map.tapr = list.ToArray();
        }

        /// <summary>BuildEases' hook (before BranchDropAt, at both of its calls): true where W is a trunk the fit
        /// changed, arriving at a split it now balances; the leaving leg on <paramref name="wSide"/> is shifted
        /// lane to lane and W keeps its width.</summary>
        static bool JointSplitHold(CityMap map, List<Ease>[] add, System.Func<CityMap.Edge, int, int> partner,
                                   CityMap.Edge W, CityMap.Edge N, int n, int wSide)
        {
            if (!JointFixOn || !jfHold || !W.oneway || W.b != n || !JointFitEdgeSet.Contains(W.index) || !JointFitEndNodes.Contains(n)) return false;
            var arms = map.nodeEdges[n];
            if (arms == null || arms.Count != 3 || !JfOk(N) || N.a != n) return false;
            var tw = W.TangentAt(W.length);
            var toSide = new Vector2(-tw.y, tw.x) * wSide;
            CityMap.Edge br = null;
            foreach (int oi in arms)
            {
                var o = map.edges[oi];
                if (o == W || o == N) continue;
                if (!JfOk(o) || o.a != n) return false;
                var to = o.TangentAt(Mathf.Min(o.length, 20f)) + o.TangentAt(0f);
                if (Vector2.Dot(to.normalized, tw) < 0.5f || Vector2.Dot(to, toSide) <= 0f) return false;   // ahead, on the side the lanes leave
                br = o;
            }
            if (br == null || JfLanes(W) != JfLanes(N) + JfLanes(br)) return false;
            // lane to lane: the leg's outer lane edge onto the trunk's (both run a -> b in travel)
            float wLane = wSide > 0 ? W.lmPlus - W.shl : W.lmMinus - W.shr, bLane = wSide > 0 ? br.lmPlus - br.shl : br.lmMinus - br.shr;
            float shift = wSide * (wLane - bLane);
            if (Mathf.Abs(shift) >= 0.02f)
                PropagateShift(map, add, partner, br, n, shift, Mathf.Max(FloorOf(br), Mathf.Abs(shift) * ShiftRate(br)), 0f, 0);
            BranchDropHeldAt[n] = Mathf.Max(Mathf.Abs(shift), BranchDropHeldAt.TryGetValue(n, out float was) ? was : 0f);
            JointSplitHolds++;
            if (JointSplitHoldLog.Count < 200)
                JointSplitHoldLog.Add(string.Format(System.Globalization.CultureInfo.InvariantCulture,
                    "n{0} ({1:0},{2:0}): e{3} '{4}' {5} lanes held to the node; through e{6} {7} lanes, leg e{8} {9} lanes shifted {10:+0.00;-0.00} m",
                    n, map.nodes[n].x, map.nodes[n].y, W.index, W.name, JfLanes(W), N.index, JfLanes(N), br.index, JfLanes(br), shift));
            return true;
        }

        // ================================================================
        //  CAUSE 2, THE TAPER WRITTEN AT HALF ITS ROOM
        // ================================================================
        // Where a lane count really changes at a plain joint, the wide arm eases over the exporter's own length
        // (section TAPR). That length was written as min(MUTCD, half the wide run) in places - "the record was
        // written at L/2" (J1b) - also where the run's other end tapers nothing: a lane of 3.66 m ending over 25 m
        // of a 49 m run (7:1 at 50 mph; the line gate's largest SHIFT / SJOG cause city-wide is "taper"). Under
        // PSX_CITY_JOINTFIX the taper at a PLAIN two-arm joint takes MUTCD's length (W S from 45 mph, W S^2 / 60
        // below, the class floor, the least radius: FlooredLength) - a turn bay the bay taper (8:1 to 15:1) - within
        // its room: the whole wide run on that side; half of it where the run's far end narrows on the same side
        // too (two tapers share it); the run less 30 m of full-width lane (at least half the run) where it ends at
        // a junction, a merge or a split. Never shorter than before. A merge, a split and a junction are not joints
        // (LengthFor's other paths, round A's).
        // OPT-IN (PSX_CITY_JOINTFIX_TAPERS=1): on the Uptown box it took K1 97 -> 91 and the gate's SJOG 78 -> 74 but raised
        // CONT 123 -> 129 (a lane line starting where a 200 m taper reaches full width reads as "ends with the pavement's
        // width unchanged"); the 3.0 m rule below was added for that and is NOT measured yet. It changes some 1,300
        // tapers city-wide, so it stays off until a whole-city line gate has seen it.
        static readonly bool jfTapers = System.Environment.GetEnvironmentVariable("PSX_CITY_JOINTFIX_TAPERS") == "1";

        /// <summary>LinesAt's hook (Shift): a line with no partner in the narrow layout - the line of the lane a
        /// taper opens or ends - was painted only where the taper is at full width. Over MUTCD's longer taper the
        /// last half metre of width takes tens of metres, so the line started long after its lane was a lane (and
        /// the line gate read a line ending "with the pavement's width unchanged"). It is painted from where the
        /// lane is 3.0 m wide (the least lane; a one-lane taper only).</summary>
        public const float JointLaneMinM = 3.0f;
        static bool JointLaneLineAt(in Ease z, float r) =>
            JointFixOn && jfTapers && !z.relay && !z.shift && z.dw <= RoadProfiles.LaneM + 0.5f && r <= z.dw - JointLaneMinM;
        public static int JointTapersRaised, JointTapersShort, JointTapersBay;
        /// <summary>The full-width length a lane keeps before a junction, a merge or a split its run ends at.</summary>
        public const float JointTaperStoreM = 30f;
        public static float JointTapersAddedM;
        /// <summary>The edges a raised taper runs over (the last trims solve).</summary>
        public static readonly HashSet<int> JointTaperEdgeSet = new HashSet<int>();

        /// <summary>The wide run's length from a joint on a side (w's frame: +1 plus), through plain joints while
        /// the next piece is as wide there; farNarrows: the run ends at a plain joint whose next piece is NARROWER
        /// on that side (its own taper lies on this run too).</summary>
        static float JfRoom(CityMap map, CityMap.Edge w, int fromNode, int side, out bool farNarrows, out bool farJunction)
        {
            farNarrows = false; farJunction = false;
            float total = 0f;
            var cur = w; int from = fromNode, sd = side;
            for (int guard = 0; guard < 24; guard++)
            {
                total += cur.length;
                int far = cur.a == from ? cur.b : cur.a;
                var l = map.nodeEdges[far];
                if (l == null || l.Count != 2) { farJunction = l != null && l.Count > 2; break; }
                int pi = l[0] == cur.index ? l[1] : l[0];
                if (pi == cur.index) break;
                var p = map.edges[pi];
                if (p.a == p.b) break;
                int sideT = cur.a == from ? sd : -sd;          // the side in the travel frame (away from the joint)
                int pSide = p.a == far ? sideT : -sideT;
                float c1 = sd > 0 ? cur.lmPlus : cur.lmMinus, p1 = pSide > 0 ? p.lmPlus : p.lmMinus;
                if (Mathf.Abs(c1 - p1) > 0.05f) { farNarrows = p1 < c1; break; }
                cur = p; from = far; sd = pSide;
            }
            return total;
        }

        /// <summary>Is the outermost lane of a one-way edge on a side (+1 plus = its left) a turn-only lane?</summary>
        static bool JfOuterTurnOnly(CityMap.Edge e, int side)
        {
            if (!e.oneway || !e.hasLset || e.profile < 0 || e.profile >= RoadProfiles.All.Length) return false;
            int n = RoadProfiles.All[e.profile].lanes;
            int bit = side > 0 ? 0 : n - 1;
            return ((e.lsTurnOnly & 0xFF) & (1 << bit)) != 0;
        }

        /// <summary>LengthFor's hook: the length of the taper on the wide arm w at <paramref name="node"/> on a
        /// side (w's frame), given the length the record (or the default) gives now.</summary>
        static float JointTaperLength(CityMap.Edge w, int node, int side, float dw, float cur, int taprFlags)
        {
            if (!JointFixOn || !jfTapers || taprMap == null || w == null || dw <= 0.05f) return cur;
            var map = taprMap;
            if (node < 0 || node >= map.nodeEdges.Length || map.nodeEdges[node] == null || map.nodeEdges[node].Count != 2) return cur;
            bool bay = (taprFlags & 1) != 0 || JfOuterTurnOnly(w, side);
            float want = bay ? Mathf.Max(BayCrossMinM, dw * BayTaperRate(SpeedMph(w))) : FlooredLength(w, dw);
            if (want <= cur + 0.5f) return cur;
            float room = JfRoom(map, w, node, side, out bool farNarrows, out bool farJunction);
            if (farNarrows) room *= 0.5f;
            // a run that ends at a junction, a merge or a split keeps its lane at full width over the last 30 m
            // (the stop bar's lanes, the lane handed to a ramp), or over half of a run shorter than 60 m (as before)
            else if (farJunction) room = Mathf.Max(0.5f * room, room - JointTaperStoreM);
            float len = Mathf.Max(cur, Mathf.Min(want, room));
            if (len > cur + 0.5f)
            {
                JointTapersRaised++; JointTapersAddedM += len - cur;
                if (bay) JointTapersBay++;
                if (len < want - 0.5f) JointTapersShort++;
                // the pieces the longer taper runs over (the tiles of the A/B)
                var c = w; int from = node; float acc = 0f;
                for (int guard = 0; guard < 24; guard++)
                {
                    JointTaperEdgeSet.Add(c.index);
                    acc += c.length;
                    if (acc >= len) break;
                    int far = c.a == from ? c.b : c.a;
                    var l = map.nodeEdges[far];
                    if (l == null || l.Count != 2) break;
                    int pi = l[0] == c.index ? l[1] : l[0];
                    if (pi == c.index) break;
                    c = map.edges[pi]; from = far;
                }
            }
            return len;
        }
    }
}
