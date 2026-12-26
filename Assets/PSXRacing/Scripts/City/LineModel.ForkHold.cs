using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.City
{
    /// <summary>
    /// A ROAD KEEPS ITS LANES UP TO ITS FORK (LANES-144, 2026-12-25; I-485 West's lanes at Wilkinson Boulevard, n1938). Three lanes ran at a fork into 2 + 1, and the last 95 m before it had two edge lines 6 to 7 m apart
    /// and no lane line at all: the joint rule eases the wide road down to its ONE through partner, on the side the map's record names, while the ramp's own lane opens beside it on another taper - at n1938 even on the other
    /// side (two lanes went away on the right, the two-lane ramp leaves on the left). A lane that leaves on a ramp ends for nobody. So where one roadway becomes two, or two become one, and the two together have at least its
    /// lanes, it keeps its full width and its lane lines to the node; the left arm's lanes lie flush on its left-hand lanes, the right arm's on its right-hand ones (lane edge to lane edge, as JointSplitHold does for the
    /// roads the joint fit filled), and each arm eases back onto its own line over the shifting taper. Which arm is the left one is told by where the two lie 25 m on, never by the record.
    /// PSX_CITY_FORKHOLD: unset or 0 off; 1 the nodes of <see cref="ForkHoldNodes"/>; all; or a list of nodes.
    /// </summary>
    public static partial class LineModel
    {
        static readonly string forkHoldMode = (System.Environment.GetEnvironmentVariable("PSX_CITY_FORKHOLD") ?? "1").Trim().ToLowerInvariant();
        public static bool ForkHoldOn => forkHoldMode.Length > 0 && forkHoldMode != "0";
        /// <summary>The places the count found thinner than their lanes and no worse with the hold, each looked at from above (n315 was worse and is not here; on the export <see cref="BranchDropGraph"/>).</summary>
        static readonly int[] ForkHoldNodes =
        {
            237, 266, 298, 351, 392, 450, 582, 583, 643, 708, 1898, 1938, 1988, 2065, 2112, 2456, 2653, 2667, 2727, 2958,
            3583, 3696, 4819, 4921, 5380, 5382, 5387, 5455, 5564, 5644, 5647, 7195, 7278, 7503, 9130, 9696, 9766, 9886, 10062, 10271
        };
        static HashSet<int> forkHoldSet;
        /// <summary>A held fork's arm keeps its move over a joint where its width changes (as SHIFTRUN does).</summary>
        static bool forkHoldRun;
        public static int ForkHolds; public static readonly List<string> ForkHoldLog = new List<string>();
        static bool ForkHoldNode(CityMap map, int n)
        {
            if (forkHoldMode == "all") return true;
            if (forkHoldSet == null)
            {
                forkHoldSet = new HashSet<int>(); if (forkHoldMode == "1") foreach (int k in ForkHoldNodes) forkHoldSet.Add(k); else foreach (var q in forkHoldMode.Split(',', ' ', ';')) if (int.TryParse(q, out int k)) forkHoldSet.Add(k);
            }
            return forkHoldSet.Contains(n) && (forkHoldMode != "1" || map.listHash == BranchDropGraph);
        }

        /// <summary>BuildEases' hook, before every other rule of a joint: true where the pair (e, o) at n is a held fork's trunk and its through arm; both arms are then laid on the trunk's lanes and the trunk is not eased.</summary>
        static bool ForkHoldAt(CityMap map, List<Ease>[] add, System.Func<CityMap.Edge, int, int> partner, CityMap.Edge e, CityMap.Edge o, int n)
        {
            if (!ForkHoldOn || !ForkHoldNode(map, n)) return false;
            var arms = map.nodeEdges[n]; if (arms == null || arms.Count != 3) return false;
            int nIn = 0; foreach (int i in arms) { var x = map.edges[i]; if (!JfOk(x) || x.cls < 4 && !x.link) return false; if (x.b == n) nIn++; }
            if (nIn != 1 && nIn != 2) return false;
            bool fork = nIn == 1; CityMap.Edge w = null, p = null, q = null;
            foreach (int i in arms) { var x = map.edges[i]; if ((x.b == n) == fork) w = x; else if (p == null) p = x; else q = x; }
            if (w == null || q == null || w != e && w != o) return false;
            var through = w == e ? o : e; int nW = JfLanes(w); if (JfLanes(through) >= nW || JfLanes(p) + JfLanes(q) < nW) return false;
            // which arm lies to the left (of travel), 25 m from the node
            float sW = fork ? w.length : 0f; var at = w.PointAt(sW); var t = w.TangentAt(sW); var left = new Vector2(-t.y, t.x);
            float Lat(CityMap.Edge x) { float d = Mathf.Min(25f, x.length * 0.9f); return Vector2.Dot(x.PointAt(fork ? d : x.length - d) - at, left); }
            float lp = Lat(p), lq = Lat(q); if (Mathf.Abs(lp - lq) < 0.3f) return false;
            var L = lp > lq ? p : q; var R = lp > lq ? q : p;
            float dl = (w.lmPlus - w.shl) - (L.lmPlus - L.shl), dr = -((w.lmMinus - w.shr) - (R.lmMinus - R.shr));
            // the map draws an arm from the trunk's middle outwards, so its own line runs away from the lanes it was moved onto. The move is over where that line is out by 1.6 times the move (the arm then leaves in one bend between
            // the trunk's direction and its own; the whole shifting taper on top of the map's own bend made an S of the short ramps, n4068, seen 12-25); where that is far off, by the move itself (the arm stays beside the trunk's
            // lanes until its own line has reached them). Both over the plain joints of the arms: a ramp that parts slowly runs past its first piece (n2947: a bump in the bridge's edge at the end of a 53 m piece).
            float wL = Mathf.Max(FloorOf(L), Mathf.Abs(dl) * ShiftRate(L)), wR = Mathf.Max(FloorOf(R), Mathf.Abs(dr) * ShiftRate(R)), move = Mathf.Abs(dl) + Mathf.Abs(dr), s16 = 0f, s10 = 0f;
            bool Along(CityMap.Edge x, float d, out Vector2 at2)
            {
                int near = n; at2 = default;
                for (int guard = 0; guard < 12 && d > x.length; guard++) { int far = x.a == near ? x.b : x.a, pi = partner(x, far); if (pi < 0) return false; d -= x.length; x = map.edges[pi]; near = far; if (x.a == x.b) return false; }
                if (d > x.length) return false; at2 = x.PointAt(x.a == near ? d : x.length - d); return true;
            }
            for (float s = 5f; s <= Mathf.Max(wL, wR); s += 2.5f)
            {
                if (!Along(L, s, out var pl) || !Along(R, s, out var pr)) break; float sep = Vector2.Distance(pl, pr);
                if (s10 <= 0f && sep >= move) s10 = s; if (sep >= 1.6f * move) { s16 = s; break; }
            }
            float s0 = s16 > 0f && s16 <= 2.5f * s10 ? s16 : s10; if (s0 > 0f) s0 = Mathf.Max(20f, s0);
            forkHoldRun = true;
            if (Mathf.Abs(dl) >= 0.02f) PropagateShift(map, add, partner, L, n, dl, s0 > 0f ? Mathf.Min(wL, s0) : wL, 0f, 0);
            if (Mathf.Abs(dr) >= 0.02f) PropagateShift(map, add, partner, R, n, dr, s0 > 0f ? Mathf.Min(wR, s0) : wR, 0f, 0);
            forkHoldRun = false;
            BranchDropHeldAt[n] = Mathf.Max(Mathf.Abs(dl), Mathf.Abs(dr)); ForkHolds++; HeldJoins++;
            ForkHoldLog.Add($"n{n} {(fork ? "fork" : "join")} e{w.index} {nW} lanes: left e{L.index} {JfLanes(L)} moved {dl:+0.00;-0.00}, right e{R.index} {JfLanes(R)} moved {dr:+0.00;-0.00} m, over {(s0 > 0f ? s0 : -1f):0} m");
            return true;
        }
    }
}
