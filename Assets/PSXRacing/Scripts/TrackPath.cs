using UnityEngine;

namespace PSXRacing
{
    /// <summary>
    /// Baked centerline of the circuit: evenly spaced waypoints with tangents.
    /// Waypoint 0 is the start/finish line. Used by AI, lap tracking, and respawn.
    /// </summary>
    public class TrackPath : MonoBehaviour
    {
        public Vector3[] waypoints;
        public float[] curvatures;      // 1/turn-radius at each waypoint
        public float spacing = 4f;
        public float roadWidth = 12f;
        /// <summary>
        /// THE ROAD'S CROSS-SECTION, per waypoint, in the direction of travel:
        /// the left and right tarmac edge's height over the centre line as a
        /// cross slope ((y_edge - y_centre) / half width; a 2% crown is -0.02 /
        /// -0.02, a right-hand bend banked 6% +0.06 / -0.06). Baked by the
        /// builder from the stage's bank file (PSXRacingBuilder.Bank); null on
        /// a flat road (every circuit, the city, a stage built with
        /// PSX_STAGE_BANK=0). Reordered with the waypoints, and swapped when
        /// the path is turned round: the left of travel becomes the right.
        /// </summary>
        public float[] bankL, bankR;
        /// <summary>The real roads that meet a mountain stage, in plan, for the minimap: every road's points one after another
        /// and how many each takes (PSXRacingBuilder.StageSideRoads; empty elsewhere).</summary>
        public Vector2[] sideRoadPts;
        /// <summary>
        /// A STRETCH WITH ITS REAL CROSS-SECTION (PSXRacingBuilder.WideRoad; null on every other path): per waypoint, in the
        /// direction of travel, the pavement left and right of the line to the first curb or median (0: the road's own half
        /// width), how far each direction's traffic lane lies from where the one road width puts it, how far the middle of
        /// the race's own lanes does, and flags (1 in the stretch, 2 no oncoming car here, 4 divided by a median).
        /// </summary>
        public float[] wideL, wideR, laneF, laneB, ownMid;
        public byte[] wideFlag;
        public int[] sideRoadRuns;

        /// <summary>A straight strip: the waypoint list has ENDS. Every index
        /// walk clamps instead of wrapping, or an AI that reaches the shutdown
        /// area turns round and drives back up the strip at the field.</summary>
        public bool drag;
        /// <summary>A point-to-point STAGE: has ends exactly like a strip, but
        /// is a real winding road — so everything that keys off "the list has
        /// ends" asks <see cref="HasEnds"/>, and everything that is really
        /// about DRAG RACING (the top-down view, trap-speed talk, staging
        /// abreast) keeps asking <see cref="drag"/>.</summary>
        public bool pointToPoint;
        /// <summary>Waypoint the traps sit at. -1 on a circuit, where the race
        /// is decided by lap count instead.</summary>
        public int finishIndex = -1;
        /// <summary>What the HUD calls the distance, e.g. "1/4 MILE". Baked
        /// rather than derived from the metres, because 402.336 m rounds to
        /// several things and none of them is what a drag racer says.</summary>
        public string dragLabel = "";

        /// <summary>The waypoint list has ends: index walks clamp, the race is
        /// decided at a distance, and there is no lap.</summary>
        public bool HasEnds => drag || pointToPoint;

        /// <summary>Which way round this path is being driven. Set once, at
        /// load, by whoever turned it round; read by anything that has to
        /// PRINT the direction rather than follow it.</summary>
        public bool reversed;

        /// <summary>A SPRINT ON THIS LOOP finishes at this waypoint, after
        /// crossing waypoint 0 once; -1 for a lap race. Set at load by
        /// RaceHandoffApplier.ApplySprint, never baked - the scene is the
        /// loop's and serves both.</summary>
        [System.NonSerialized] public int sprintFinish = -1;
        /// <summary>CHECKPOINTS on a run with ends (a deck run): waypoint
        /// indices a car must pass, in order, within a few metres and on the
        /// same floor, before its progress may count past them - so a U-turn
        /// on the third level is not a lap of nine. Null on every other path.
        /// See RaceManager.HoldAtGate.</summary>
        [System.NonSerialized] public int[] gates;

        /// <summary>CHECKPOINT RACES (Checkpoints/RoutedPath): an AI's own routed road carries its facts PER WAYPOINT,
        /// which AIDriver reads instead of the race-wide lane switches (TrafficSystem.TwoWay / RaceLanesCentre and
        /// <see cref="roadWidth"/>). Null on every other path, so fixed-line races are unchanged. Never serialized:
        /// built at runtime, never in a scene.</summary>
        [System.NonSerialized] public int[] edgeAt;
        /// <summary>+1: the plan drives edgeAt[i] a->b, -1 b->a.</summary>
        [System.NonSerialized] public sbyte[] dirAt;
        [System.NonSerialized] public float[] sAt;
        /// <summary>Metres from the waypoint to the pavement edge, left and right of the travel direction.</summary>
        [System.NonSerialized] public float[] halfL, halfR;
        [System.NonSerialized] public bool[] oneWayAt;
        /// <summary>The middle of the travel direction's lanes, metres right of the waypoint (0 on a one-way).</summary>
        [System.NonSerialized] public float[] ownLaneOff;
        /// <summary>Within 25 m of a junction turn: no offsets, no planned mistakes.</summary>
        [System.NonSerialized] public bool[] junction;
        /// <summary>The per-waypoint facts exist for this path.</summary>
        public bool Routed => oneWayAt != null && waypoints != null && oneWayAt.Length == waypoints.Length;

        /// <summary>
        /// Make waypoint <paramref name="start"/> the first one, on a loop:
        /// a sprint that starts part-way round the circuit gets the lap line,
        /// the grid and every "from the start" count at its own start. The
        /// order of the road is unchanged; only where the list begins moves.
        /// Nothing on a route with ends: its ends are real.
        /// </summary>
        public void RotateInPlace(int start)
        {
            if (waypoints == null || HasEnds) return;
            int n = waypoints.Length;
            start = ((start % n) + n) % n;
            if (start == 0) return;
            var wp = new Vector3[n];
            var cv = curvatures != null && curvatures.Length == n ? new float[n] : null;
            bool bank = HasBank;
            var bl = bank ? new float[n] : null;
            var br = bank ? new float[n] : null;
            for (int i = 0; i < n; i++)
            {
                wp[i] = waypoints[(i + start) % n];
                if (cv != null) cv[i] = curvatures[(i + start) % n];
                if (bank) { bl[i] = bankL[(i + start) % n]; br[i] = bankR[(i + start) % n]; }
            }
            waypoints = wp;
            if (cv != null) curvatures = cv;
            if (bank) { bankL = bl; bankR = br; }
            if (HasWide)
            {
                T[] Turn<T>(T[] a) { var o = new T[n]; for (int i = 0; i < n; i++) o[i] = a[(i + start) % n]; return o; }
                wideL = Turn(wideL); wideR = Turn(wideR); laneF = Turn(laneF); laneB = Turn(laneB); ownMid = Turn(ownMid); wideFlag = Turn(wideFlag);
            }
        }

        /// <summary>
        /// TURN THE CIRCUIT ROUND.
        ///
        /// A reverse venue has no scene of its own — it races in its forward
        /// twin's, because the road, the barriers, the kerbs, the scenery and
        /// the elevation are the same physical objects standing in the same
        /// places, and the only thing that differs is the order you meet them
        /// in. That order is this list.
        ///
        /// WAYPOINT 0 DOES NOT MOVE. On a loop the list is reversed and then
        /// rotated so the old first point is still the first point, which keeps
        /// the start/finish line, the fuel-stop opening and the lap counter
        /// exactly where they were baked — a start line is a painted band
        /// across a road and does not care which way you cross it.
        ///
        /// THE GRID IS NOT ON THAT LIST, and this note used to claim it was.
        /// A car is not a band of paint: it has a nose, it is baked facing the
        /// forward tangent, and turning the list round moves the direction of
        /// travel at waypoint 0 through 180 degrees without touching a single
        /// transform. Every car on a reverse venue therefore started facing
        /// back down the road — and on the wrong side of the line, because the
        /// grid is laid by walking BACKWARDS from waypoint 0 and those points
        /// are the first few metres AFTER it once the list is turned round.
        /// RaceHandoffApplier.StageReversedGrid restages the field, and is the
        /// other half of this method. On a
        /// route with ENDS the whole list simply flips, because the far end of
        /// a mountain stage IS the new start, and the climb becomes a descent.
        ///
        /// The curvature array rides along unchanged in VALUE because
        /// BuildWaypoints measures it with Vector3.Angle, which is unsigned: a
        /// corner is as tight from either side. Only its order moves.
        /// </summary>
        public void ReverseInPlace()
        {
            if (waypoints == null || waypoints.Length < 2 || reversed) return;
            int n = waypoints.Length;
            var wp = new Vector3[n];
            var cv = curvatures != null && curvatures.Length == n ? new float[n] : null;
            // The cross-section turns round with the road: what was the right
            // edge is now on the left of travel.
            bool bank = HasBank;
            var bl = bank ? new float[n] : null;
            var br = bank ? new float[n] : null;

            for (int i = 0; i < n; i++)
            {
                // Loop: 0 stays put and the rest walk backwards round it.
                // Ends:  a straight flip, first point to last.
                int src = HasEnds ? (n - 1 - i) : (i == 0 ? 0 : n - i);
                wp[i] = waypoints[src];
                if (cv != null) cv[i] = curvatures[src];
                if (bank) { bl[i] = bankR[src]; br[i] = bankL[src]; }
            }
            waypoints = wp;
            if (cv != null) curvatures = cv;
            if (bank) { bankL = bl; bankR = br; }
            if (HasWide)
            {
                // left and right change places, and so do the two directions' lanes. The line itself stays: on the divided part it
                // runs on what is now the oncoming side, so no car comes the other way there
                float[] l = new float[n], r = new float[n], f = new float[n], b = new float[n], m = new float[n]; var g = new byte[n];
                for (int i = 0; i < n; i++)
                {
                    int src = HasEnds ? (n - 1 - i) : (i == 0 ? 0 : n - i);
                    l[i] = wideR[src]; r[i] = wideL[src]; f[i] = -laneB[src]; b[i] = -laneF[src]; g[i] = wideFlag[src];
                    bool div = (g[i] & 4) != 0, gap = (g[i] & 2) != 0; if (g[i] != 0) g[i] = (byte)((div ? 1 | 2 | 4 : 1) | (gap ? 8 : 0));   // 8: the lane with the race has no pavement of its own here
                    m[i] = div ? -roadWidth * 0.25f : Mathf.Clamp(f[i], -4f, 4f);
                }
                wideL = l; wideR = r; laneF = f; laneB = b; ownMid = m; wideFlag = g;
            }
            reversed = true;
        }

        public bool HasWide => wideFlag != null && waypoints != null && wideFlag.Length == waypoints.Length && wideL != null && wideL.Length == wideFlag.Length;
        /// <summary>The cross-section at these waypoints anew (StageMends: a laid stretch whose lines were led into the lap in one curve): room
        /// left and right, the lanes of the two directions, the middle of the race's own. By place, whichever way round the list stands.</summary>
        public void SetLanes(Vector3[] at, Vector4[] lanes, float[] own)
        {
            if (!HasWide || at == null || lanes == null || own == null || lanes.Length != at.Length || own.Length != at.Length || at.Length == 0) return;
            int n = waypoints.Length, i = 0;
            for (int k = 0; k < at.Length; k++)
            {
                bool Here(int j) { Vector3 d = waypoints[j] - at[k]; return d.x * d.x + d.z * d.z < 0.04f && Mathf.Abs(d.y) < 1f; }
                int a = Wrap(i + 1), b = Wrap(i - 1); if (Here(a)) i = a; else if (Here(b)) i = b; else { int f = -1; for (int j = 0; j < n && f < 0; j++) if (Here(j)) f = j; if (f < 0) continue; i = f; }
                var w = lanes[k]; if (wideFlag[i] == 0) wideFlag[i] = 1;
                if (!reversed) { wideL[i] = w.x; wideR[i] = w.y; laneF[i] = w.z; laneB[i] = w.w; ownMid[i] = own[k]; }
                else { wideL[i] = w.y; wideR[i] = w.x; laneF[i] = -w.w; laneB[i] = -w.z; if ((wideFlag[i] & 4) == 0) ownMid[i] = Mathf.Clamp(-w.w, -4f, 4f); }
            }
        }
        /// <summary>The flags of <see cref="wideFlag"/> at a waypoint (0 off the stretch).</summary>
        public int WideFlags(int i) => HasWide ? wideFlag[Wrap(i)] : 0;
        /// <summary>The pavement to one side of the line at a waypoint: the road's half width, or the stretch's own.</summary>
        public float HalfAt(int i, float side)
        {
            float half = roadWidth * 0.5f; if (!HasWide) return half;
            float w = side >= 0f ? wideR[Wrap(i)] : wideL[Wrap(i)]; return w > 0f ? w : half;
        }
        static float Along(float[] a, float at, int n, bool ends)
        {
            int i = Mathf.FloorToInt(at); float t = at - i; int j = i + 1;
            if (ends) { i = Mathf.Clamp(i, 0, n - 1); j = Mathf.Clamp(j, 0, n - 1); } else { i = ((i % n) + n) % n; j = ((j % n) + n) % n; }
            return a[i] + (a[j] - a[i]) * t;
        }
        /// <summary>Metres a direction's traffic lane lies right of where one road width puts it, at s metres.</summary>
        public float LaneShift(float s, int dir) => HasWide ? Along(dir > 0 ? laneF : laneB, s / spacing, waypoints.Length, HasEnds) : 0f;
        /// <summary>The same for the middle of the race's own lanes, at a waypoint.</summary>
        public float OwnShift(int i) => HasWide ? ownMid[Wrap(i)] : 0f;

        /// <summary>Has this path a baked cross-section (<see cref="bankL"/>)?</summary>
        public bool HasBank => bankL != null && bankR != null && waypoints != null
                               && bankL.Length == waypoints.Length && bankR.Length == waypoints.Length;

        /// <summary>The road surface's slope ACROSS the road at waypoint
        /// <paramref name="i"/>, <paramref name="lateral"/> metres right of the
        /// centre line (negative = left): dy per metre going right, in the
        /// direction of travel. 0 on a flat path.</summary>
        public float CrossSlopeRight(int i, float lateral)
        {
            if (!HasBank) return 0f;
            int k = Wrap(i);
            return lateral >= 0f ? bankR[k] : -bankL[k];
        }

        public int Count => waypoints != null ? waypoints.Length : 0;
        public float TotalLength => Count * spacing;

        public Vector3 GetPoint(int i) => waypoints[Wrap(i)];

        /// <summary>Index normaliser: modulo on a circuit, clamp on a route
        /// with ends.</summary>
        public int Wrap(int i) => HasEnds
            ? Mathf.Clamp(i, 0, Count - 1)
            : ((i % Count) + Count) % Count;

        public Vector3 GetTangent(int i)
        {
            // Step BACKWARD off the end of a strip rather than forward into the
            // clamp. On a drag strip Wrap clamps, so at the last waypoint the
            // two samples were the SAME point and this handed back Vector3.zero
            // -- a heading of nowhere, from a method every caller assumes is
            // unit length. It reaches GetRotation (LookRotation of a zero
            // vector), the AI's lateral basis, respawn, and the obstacle audit,
            // where a zero right-vector measured every barrier at the end of
            // both strips as lying across the centreline: six phantom
            // "invisible walls" in a report whose whole job is to find real ones.
            int a = Wrap(i), b = Wrap(i + 1);
            if (a == b) { b = a; a = Wrap(i - 1); }
            Vector3 d = waypoints[b] - waypoints[a];
            return d.sqrMagnitude > 1e-8f ? d.normalized : Vector3.forward;
        }

        public Quaternion GetRotation(int i) => Quaternion.LookRotation(GetTangent(i), Vector3.up);

        /// <summary>Find nearest waypoint index, searching a window around a hint for speed.</summary>
        public int NearestIndex(Vector3 pos, int hint = -1, int window = 25)
        {
            int best = 0;
            float bestDist = float.MaxValue;
            if (hint >= 0)
            {
                for (int o = -window; o <= window; o++)
                {
                    int i = Wrap(hint + o);
                    float d = (waypoints[i] - pos).sqrMagnitude;
                    if (d < bestDist) { bestDist = d; best = i; }
                }
            }
            else
            {
                for (int i = 0; i < Count; i++)
                {
                    float d = (waypoints[i] - pos).sqrMagnitude;
                    if (d < bestDist) { bestDist = d; best = i; }
                }
            }
            return best;
        }

        /// <summary>Max curvature over the next few waypoints (for AI corner speed).</summary>
        public float MaxCurvatureAhead(int from, int count)
        {
            float max = 0f;
            for (int o = 0; o < count; o++)
            {
                float c = curvatures[Wrap(from + o)];
                if (c > max) max = c;
            }
            return max;
        }
    }
}
