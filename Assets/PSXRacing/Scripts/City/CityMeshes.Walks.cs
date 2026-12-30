using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.City
{
    // ======================================================================
    //  STREETS PASS 4 (2026-10-28; the owner on the Tryon Sprint start, NFS
    //  2015 as the bar: "the roads not connecting (I see grass as meeting
    //  points) and sidewalks/parking lots/concretes just feel sloppy").
    //
    //  THE CAUSE. A city street met its land exactly as a rural road does:
    //  an inch down, a 0.6 m shoulder, then 1V:4H to the lattice (EmitSide's
    //  verge), every piece of it grass or concrete by the 8 m lattice cell it
    //  falls in (PavedCell: within 1 km of the Square, or with a non-house
    //  footprint within 20 m of the cell's centre). At a junction the curb
    //  return (plan A10, R 7.5-15 m) carried that same verge round its arc,
    //  and the land INSIDE the corner - between the two streets' edges and
    //  the arc, about 0.21 R^2, 12-48 m2 - was bare lattice: grass wherever
    //  the corner cell's centre stood more than 20 m from a commercial
    //  building, which outside the core is most corners. Nothing was
    //  missing from the road; the corner was a lawn by rule.
    //
    //  WALKS. An urban street side (WalkSide) is edged by a 6 in (0.15 m)
    //  concrete curb and a 2.4 m sidewalk with a control joint every 1.5 m
    //  (Slot.Sidewalk, the pack's concrete_pt_4), and its verge starts at
    //  the back of the walk. The curb is a mountable profile (13.5 cm up
    //  over 10 cm, then the rounded top to 0.15 m at 25 cm): a wheel ray
    //  climbs it over a quarter of a metre, never a slot, and the body box
    //  (0.22 m up on the default car) clears it. At a junction the walk turns
    //  the corner as one piece: the curb follows the curb return, and the
    //  whole corner between it and the two back-of-walk lines is concrete,
    //  fanned from the property corner P where those lines meet; the verges
    //  behind run T1'-P-T2', mitred on P's bisector (CornerWalk). A walk ends
    //  in a ramp - width and curb to nothing over its last span - wherever
    //  its side stops being a plain verge (a deck, a rail, a squeeze, a
    //  branch, a lot that crowds it, a corner that cannot take one).
    //
    //  Out of every lane by construction: the walk starts at the drawn edge
    //  and goes out; a section whose way out meets another road's pavement
    //  (ClearRun) narrows it, below 1.2 m it ramps out.
    //
    //  PSX_CITY_WALKS=0: the verges as before (the A/B).
    // ======================================================================
    public static partial class CityMeshes
    {
        /// <summary>PSX_CITY_WALKS=0 turns the curbs and sidewalks off (the before).
        /// Not readonly: the street shots photograph both in one run.</summary>
        public static bool WalksOn = System.Environment.GetEnvironmentVariable("PSX_CITY_WALKS") != "0";

        /// <summary>A sidewalk's width behind the curb (AASHTO/CDOT: 5-10 ft).</summary>
        public const float WalkW = 2.4f;
        /// <summary>Narrower than this (another road's pavement crowding it) the walk ramps out.</summary>
        const float WalkMinM = 1.2f;
        /// <summary>The curb: 6 in.</summary>
        public const float CurbH = 0.15f;
        /// <summary>The curb's face: from an inch under the edge to this height, this far out.</summary>
        const float CurbFaceOut = 0.10f, CurbFaceH = 0.11f;
        /// <summary>The rounded top: on to CurbH this far out of the edge.</summary>
        const float CurbNoseOut = 0.25f;
        /// <summary>A walk drains to the gutter: it rises 2% away from the curb.</summary>
        const float WalkCrossFall = 0.02f;
        /// <summary>The walk keeps this clear of another road's pavement.</summary>
        const float WalkPadM = 0.3f;
        /// <summary>One repeat of the walk's texture: three 1.5 m panels.</summary>
        const float WalkTexM = 4.5f;
        /// <summary>Every street this close to the Square is urban.</summary>
        const float UrbanCoreM = 2200f;
        /// <summary>Else a street with a non-house building this close to it.</summary>
        const float UrbanFootM = 40f;
        /// <summary>A corner's property point P no further than this from either back-of-walk end.</summary>
        const float CornerMaxM = 22f;

        /// <summary>The last builds' walk counts (the street shots print them).</summary>
        public static class WalkStats
        {
            public static float walkM;
            public static int spans, ramps, cornersPoly, cornersStrip, cornersNone, sideMismatch;
            /// <summary>Walk sections kept out of a divided road's median (Five Points).</summary>
            public static int medianSkips;
            /// <summary>Round 2: where (one per edge side or corner, world plan +
            /// the median's road name), for the spot checks.</summary>
            public static readonly Dictionary<long, string> medianSkipAt = new Dictionary<long, string>();
            /// <summary>Median nose cross-sections graded flush (Five Points round 2).</summary>
            public static int noseFlush;
            /// <summary>Walk spans cut square where a branch leaves (Five Points round 3).</summary>
            public static int branchStops;
            /// <summary>The median test's cost (MedianAt: calls, Stopwatch ticks).</summary>
            public static int medianCalls; public static long medianTicks;
            public static float MedianMs => medianTicks * 1000f / System.Diagnostics.Stopwatch.Frequency;
            /// <summary>Why corners were left as verges: shape, arm, width, acute, strip, P, paved, lane, median.</summary>
            public static readonly int[] noneWhy = new int[10];
            public static void Reset() { walkM = 0f; spans = ramps = cornersPoly = cornersStrip = cornersNone = sideMismatch = medianSkips = noseFlush = branchStops = medianCalls = 0; medianTicks = 0; medianSkipAt.Clear(); System.Array.Clear(noneWhy, 0, noneWhy.Length); lotCurbM = 0f; }
            public static string Line() =>
                $"walks {walkM:0} m in {spans} spans ({ramps} ramp ends), corners {cornersPoly} fanned from P + {cornersStrip} strips, {cornersNone} left as verges (shape/arm/width/acute/strip/P/paved/lane/median {noneWhy[1]}/{noneWhy[2]}/{noneWhy[3]}/{noneWhy[4]}/{noneWhy[5]}/{noneWhy[6]}/{noneWhy[7]}/{noneWhy[8]}/{noneWhy[9]}), {sideMismatch} side mismatches, {medianSkips} sections kept out of medians ({medianSkipAt.Count} places), {noseFlush} median-nose verge sections graded flush, {branchStops} walk spans stopped at a branch, median test {medianCalls} calls {MedianMs:0.0} ms, lot curbs {lotCurbM:0} m";
        }

        static CityMap walkMapFor;
        static sbyte[] walkEdgeCache, walkTwinCache, medTwinCache;

        // ------------------------------------------------------------------
        //  THE MEDIAN SURFACE (the medians pass, 2026-11-02). The owner on
        //  Beatties Ford: "a blunt raised sidewalk-coloured island" where the
        //  real median is a planted strip. The paving came from the street's
        //  own frontage (WalkFrontage): both carriageways paved the cells of
        //  the median between them, and each segment end paved a disc of
        //  w/2 + 9.4 m - at a split node a 19 m disc over the nose, laid by
        //  the undivided road. Per cell, a narrow median then read as a
        //  patchwork. Decided per ROAD SIDE now: a divided carriageway's
        //  median side (one-way, its twin on the left: the side WalkSide
        //  already gives no walk) paves no frontage, an end at a split node
        //  paves no disc, and the verge strips on that side are grass from
        //  end to end - or concrete on the few medians known to be concrete-
        //  topped (MedianConcreteWays). Barriered roads (their own divider
        //  work) and the Uptown core (paved edge to edge) are left as they
        //  were. The ground's collider and the tyres' grip do not read the
        //  slot (CarController: road layer or not), so nothing drives
        //  differently.
        // ------------------------------------------------------------------
        /// <summary>PSX_CITY_MEDIAN_GRASS=0: the median paved by the cell, as
        /// before (the A/B). Not readonly: the medians gate counts both.</summary>
        public static bool MedianGrassOn = System.Environment.GetEnvironmentVariable("PSX_CITY_MEDIAN_GRASS") != "0";
        /// <summary>OSM ways whose median is concrete-topped (aerials,
        /// 2026-11-02): Beatties Ford Road at the bend by 35.3086,-80.8610.</summary>
        static readonly HashSet<uint> MedianConcreteWays = new HashSet<uint> { 1177770770u, 1547382551u };

        /// <summary>The surface of a road side that faces a median: 0 not a
        /// median side (the cell decides), 1 grass, 2 concrete.</summary>
        public static int MedianSurfaceOf(CityMap map, CityMap.Edge e, int side)
        {
            // (road-surface round 2) THE MEDIAN KIND FROM THE MEASURE: a carriageway that ends at a measured median end
            // has that median's kind along its ribbon (grass or concrete), so the two hand over as one median
            if (RoadSurfaceOn && side > 0 && e.oneway) { int mk = JunctionMeasures.MedianKind(e.index); if (mk != 0) return mk; }
            if (!MedianGrassOn || !e.oneway || e.link || e.cls > 3 || Barriered(e) || e.a == e.b) return 0;
            // round 5b (review r5 #5): only an accepted (drawn) refuge pair's
            // carriageways - every other median, a reverted pair's included,
            // keeps live's surface
            if (LineModel.RefugeOf(e.index) == null) return 0;
            // round 2: a refuge island's carriageway knows its median side (its
            // widen ease's side) - HasTwin's one midpoint test missed short
            // island edges, which then paved their island by the cell
            int inner = RefugeInnerSide(e);
            if (inner != 0) { if (side != inner) return 0; }
            else if (side <= 0) return 0;
            // inside the paved Uptown disc (PavedCell: 1 km) a median stays as paved as the ground beside it
            if (Vector2.Distance(e.PointAt(e.length * 0.5f), map.uptown) < 1050f) return 0;
            if (inner == 0)
            {
                EnsureWalkCache(map);
                ref sbyte c = ref medTwinCache[e.index];
                if (c == 0) c = (sbyte)(HasTwin(map, e, 0.5f) || HasTwin(map, e, 0.25f) || HasTwin(map, e, 0.75f) ? 1 : -1);
                if (c < 0) return 0;
            }
            return MedianConcreteWays.Contains(e.wayId) ? 2 : 1;
        }

        /// <summary>The side (+1 plus, -1 minus) a refuge island's widen ease
        /// lies on (LineModel round 2), 0: not an island carriageway.</summary>
        static int RefugeInnerSide(CityMap.Edge e)
        {
            var ez = e.lmEase;
            if (ez == null) return 0;
            foreach (var z in ez) if (z.widen && !z.measure && z.tag != ApronTag && z.tag != SlipWidenTag && z.tag != LineModel.NoseFilletTag) return z.side > 0 ? 1 : -1;   // a branch apron is no island (nor a measured edge's widen)
            return 0;
        }

        static readonly HashSet<int> medCellSegs = new HashSet<int>();
        static readonly List<(CityMap.Edge e, Vector2 dir, float lat)> medCands = new List<(CityMap.Edge, Vector2, float)>(16);
        // Round 3 (the review's perf finding): MedianCellKind ran a 60 m
        // segment query and a pair loop for every lattice cell of every tile
        // outside Uptown. Now the qualifying carriageway segments are listed
        // once per 64 m bucket (its box + the 30 m reach), and a bucket with
        // no two of one name running opposite ways - nearly all of the city -
        // answers 0 at once.
        const float MedBucketM = 64f;
        static CityMap medBucketsFor;
        static readonly Dictionary<long, int[]> medBuckets = new Dictionary<long, int[]>();
        static readonly int[] medNone = new int[0];
        /// <summary>The medians gate: the pair the last MedianCellKind call chose.</summary>
        public static int MedCellA = -1, MedCellB = -1;

        /// <summary>The medians gate's timing: forget the bucket table.</summary>
        public static void MedBucketsReset() { medBuckets.Clear(); medBucketsFor = null; }

        /// <summary>Does a cell's bucket list a concrete-topped median's carriageway?</summary>
        static bool MedBucketConcrete(CityMap map, Vector2 c)
        {
            var segs = MedBucket(map, Mathf.FloorToInt(c.x / MedBucketM), Mathf.FloorToInt(c.y / MedBucketM));
            foreach (int packed in segs) if (MedianConcreteWays.Contains(map.edges[packed >> 12].wayId)) return true;
            return false;
        }

        static int[] MedBucket(CityMap map, int bx, int bz)
        {
            if (medBucketsFor != map) { medBuckets.Clear(); medBucketsFor = map; }
            long key = ((long)bx << 32) ^ (uint)bz;
            if (medBuckets.TryGetValue(key, out var got)) return got;
            var lo = new Vector2(bx * MedBucketM - 30f, bz * MedBucketM - 30f);
            var hi = new Vector2((bx + 1) * MedBucketM + 30f, (bz + 1) * MedBucketM + 30f);
            medCellSegs.Clear();
            map.EdgeSegsInRect(lo, hi, medCellSegs);
            var keep = new List<int>();
            foreach (int packed in medCellSegs)
            {
                var o = map.edges[packed >> 12];
                if (!o.oneway || o.link || o.cls > 3 || o.a == o.b || string.IsNullOrEmpty(o.name) || Barriered(o)) continue;
                int seg = packed & 0xFFF;
                if (seg + 1 >= o.pts.Length || (o.pts[seg + 1] - o.pts[seg]).sqrMagnitude < 1e-4f) continue;
                keep.Add(packed);
            }
            // any two of one name running opposite ways?
            bool pair = false;
            for (int i = 0; i < keep.Count && !pair; i++)
            {
                var A = map.edges[keep[i] >> 12]; int sa = keep[i] & 0xFFF;
                var da = (A.pts[sa + 1] - A.pts[sa]).normalized;
                for (int j = i + 1; j < keep.Count; j++)
                {
                    var B = map.edges[keep[j] >> 12];
                    if (B.name != A.name) continue;
                    int sb = keep[j] & 0xFFF;
                    if (Vector2.Dot((B.pts[sb + 1] - B.pts[sb]).normalized, da) <= -0.7f) { pair = true; break; }
                }
            }
            var arr = pair ? keep.ToArray() : medNone;
            medBuckets[key] = arr;
            return arr;
        }

        /// <summary>THE MEDIAN CELL (round 2): is a lattice cell's centre in
        /// the median of a divided arterial - projecting square onto a
        /// one-way of some name on one side and onto one of the same name
        /// running the other way on the other, both within 30 m, their lines
        /// at most 45 m apart, not Barriered, no link, outside the paved
        /// Uptown disc? 0 no, 1 grass, 2 concrete (MedianConcreteWays). The
        /// cell itself decides, so a carriageway's frontage on its OUTER side
        /// is never touched.</summary>
        public static int MedianCellKind(CityMap map, Vector2 c)
        {
            MedCellA = MedCellB = -1;
            if (Vector2.Distance(c, map.uptown) < 1050f) return 0;
            var segs = MedBucket(map, Mathf.FloorToInt(c.x / MedBucketM), Mathf.FloorToInt(c.y / MedBucketM));
            if (segs.Length == 0) return 0;
            // the nearest qualifying carriageway A, then the nearest of A's name
            // running the other way with the cell on ITS OWN same side - i.e.
            // geometrically on the other side of the cell (both see the
            // median on their left in right-hand traffic)
            medCands.Clear();
            foreach (int packed in segs)
            {
                var o = map.edges[packed >> 12];
                int seg = packed & 0xFFF;
                Vector2 a = o.pts[seg], ab = o.pts[seg + 1] - a;
                float l2 = ab.sqrMagnitude;
                float u = Vector2.Dot(c - a, ab) / l2;
                if (u < 0f || u > 1f) continue;
                var dir = ab / Mathf.Sqrt(l2);
                float lat = dir.x * (c.y - a.y) - dir.y * (c.x - a.x);      // + : c on o's left
                if (Mathf.Abs(lat) > 30f) continue;
                medCands.Add((o, dir, lat));
            }
            // the closest such pair (by the gap between their lines)
            float best = 45f; int kind = 0;
            for (int i = 0; i < medCands.Count; i++)
                for (int j = i + 1; j < medCands.Count; j++)
                {
                    var A = medCands[i]; var B = medCands[j];
                    if (B.e.name != A.e.name || Vector2.Dot(B.dir, A.dir) > -0.7f || (B.lat > 0f) != (A.lat > 0f)) continue;
                    float gap = Mathf.Abs(A.lat) + Mathf.Abs(B.lat);
                    if (gap > best) continue;
                    best = gap; kind = MedianConcreteWays.Contains(A.e.wayId) || MedianConcreteWays.Contains(B.e.wayId) ? 2 : 1;
                    MedCellA = A.e.index; MedCellB = B.e.index;
                }
            return kind;
        }

        /// <summary>PavedCell's rule (uncached): the Uptown disc, a 20 m
        /// non-house building, a walk street's frontage - and, with the median
        /// surface on, a median cell is its median's surface whatever stands
        /// or fronts nearby.</summary>
        public static bool PavedRule(CityMap map, Vector2 c)
        {
            if (Vector2.Distance(c, map.uptown) < 1000f) return true;
            bool old = map.AnyFootprintNear(c, 20f, nonHouseOnly: true) || WalkFrontage(map, c);
            // (c7roads, MEDIANRUNS) a cell between a divided road's two carriageways is its median, not a building's
            // forecourt: the 78 slabs were 8 m lattice cells paved for a building 20 m off, lying on the median's grass
            if (old && MedianRunsOn && InTwinMedian(map, c)) old = false;
            if (!MedianGrassOn) return old;
            // round 3 (perf): a cell the old rule leaves unpaved can only change
            // where a concrete-topped median might be (its bucket lists one)
            if (!old && !MedBucketConcrete(map, c)) return false;
            int mk = MedianCellKind(map, c);
            // round 5b: a median cell only between an accepted refuge pair's carriageways
            if (mk != 0 && !MedCellAccepted()) mk = 0;
            return mk != 0 ? mk == 2 : old;
        }

        /// <summary>(c7roads) Is the plan point in a divided road's median: on the left of its nearest one-way
        /// named carriageway (the median side), with the same road's opposing carriageway the next road met
        /// going on across, within 40 m.</summary>
        static bool InTwinMedian(CityMap map, Vector2 c)
        {
            if (!map.NearestRoadPoint(c, 30f, true, out int e1, out float s1, out float d1) || e1 < 0) return false;
            var E1 = map.edges[e1];
            if (!E1.oneway || string.IsNullOrEmpty(E1.name)) return false;
            var p1 = E1.PointAt(s1);
            var dir = c - p1;
            if (dir.sqrMagnitude < 1f) return false;
            dir.Normalize();
            var t1 = E1.TangentAt(s1);
            if (Vector2.Dot(new Vector2(-t1.y, t1.x), dir) < 0.3f) return false;
            for (float k = 2f; k <= 40f; k += 2f)
            {
                if (!map.NearestRoadPoint(c + dir * k, 2.5f, true, out int e2, out float s2, out _) || e2 < 0 || e2 == e1) continue;
                var E2 = map.edges[e2];
                return E2.oneway && E2.name == E1.name && Vector2.Dot(E2.TangentAt(s2), t1) < -0.7f;
            }
            return false;
        }

        /// <summary>Round 5b: is the pair the last MedianCellKind call chose
        /// an accepted (drawn) refuge pair's carriageway?</summary>
        static bool MedCellAccepted() =>
            (MedCellA >= 0 && LineModel.RefugeOf(MedCellA) != null) || (MedCellB >= 0 && LineModel.RefugeOf(MedCellB) != null);

        static void EnsureWalkCache(CityMap map)
        {
            if (walkMapFor == map && walkEdgeCache != null && walkEdgeCache.Length == map.edges.Length) return;
            walkMapFor = map;
            walkEdgeCache = new sbyte[map.edges.Length];
            walkTwinCache = new sbyte[map.edges.Length];
            medTwinCache = new sbyte[map.edges.Length];
        }

        /// <summary>Does this street get curbs and sidewalks? A surface
        /// street (local to primary, no ramp, tunnel or bridge), at least a
        /// two-lane width (an alley or a drive keeps its verge), in the city:
        /// near the Square or with a non-house building beside it.</summary>
        public static bool WalkEdge(CityMap map, CityMap.Edge e)
        {
            if (!WalksOn) return false;
            EnsureWalkCache(map);   // (before the class return: WalkSide and the medians read walkTwinCache / medTwinCache, which only this allocates)
            if (Curbs3On) return CurbClassOf(map, e) != CurbNone;   // (curbs 3) the street's class: CityMeshes.Curbs3
            ref sbyte c = ref walkEdgeCache[e.index];
            if (c == 0) c = (sbyte)(WalkEdgeUncached(map, e) ? 1 : -1);
            return c > 0;
        }

        static bool WalkEdgeUncached(CityMap map, CityMap.Edge e)
        {
            if (e.link || e.cls > 3 || e.tunnel || e.bridge || e.a == e.b) return false;
            if (e.width < (e.oneway ? 4f : 6f)) return false;
            for (int k = 1; k <= 3; k++)
            {
                var p = e.PointAt(e.length * k * 0.25f);
                if (Vector2.Distance(p, map.uptown) < UrbanCoreM) return true;
                if (map.AnyFootprintNear(p, UrbanFootM, nonHouseOnly: true)) return true;
            }
            return false;
        }

        /// <summary>Does this SIDE of a street get a walk? Side +1 is the
        /// left of travel (CornerFill's armOut): on a one-way carriageway of a
        /// divided road it faces the median, which keeps its verge.</summary>
        public static bool WalkSide(CityMap map, CityMap.Edge e, int side)
        {
            if (!WalkEdge(map, e)) return false;
            if (!e.oneway || side < 0) return true;
            ref sbyte c = ref walkTwinCache[e.index];
            if (c == 0) c = (sbyte)(HasTwin(map, e) || SpAnyTwin(map, e) ? 1 : -1);
            return c < 0;
        }

        /// <summary>PSX_CITY_MEDIAN_NOWALK=0: a cross street's walk is laid
        /// into a divided road's median gap again (the before; Five Points,
        /// 2026-11-03).</summary>
        public static bool MedianNoWalkOn = System.Environment.GetEnvironmentVariable("PSX_CITY_MEDIAN_NOWALK") != "0";

        /// <summary>How far out from a walk's curb line the median test reads.</summary>
        const float MedianProbeOutM = 1.5f;
        /// <summary>The widest median a cross street's walk is kept out of.</summary>
        const float MedianMaxSideM = 15f;
        /// <summary>Publish-1b (the ship review): a walk is kept out of a
        /// median only at its NOSE - the probe no further in from either
        /// carriageway's drawn end at a junction than this (MedianAt's dTip;
        /// negative = in the junction's gap). Five Points' links lie in the
        /// gap; South Blvd x Scaleybark and E 9th x N Davidson read "in a
        /// median" alongside it, near the 15 m side limit, and lost their
        /// walks in a sawtooth.</summary>
        const float MedianNoseM = 3f;
        /// <summary>Kept sections this many or fewer between two skipped
        /// ones are skipped too (one run, no ramp-end pair inside it).</summary>
        const int MedianFillSecs = 2;
        /// <summary>Per section of the side PrepareWalks is on: 0 takes no
        /// walk anyway, 1 a walk candidate, 2 kept out of a median.</summary>
        static byte[] walkMed = new byte[128];
#if UNITY_EDITOR
        static string[] walkMedName = new string[128];
#endif

        /// <summary>
        /// Publish-1b: the median skip is all-or-nothing per contiguous run
        /// of an edge side, and only a run that reaches the edge's end (no
        /// walk candidate between it and k = 0 or k = n - 1) stays skipped -
        /// the walk then simply stops at the median's nose, one ramp end like
        /// any walk at a junction. A run with walk on both sides of it is a
        /// probe flickering at a limit mid-walk: it keeps its walk, so no
        /// kept/skipped alternation leaves a sawtooth of ramp-end pairs.
        /// </summary>
        static void MedianSkipRuns(int n)
        {
            // fill short kept gaps between skipped sections (status-0 sections are neutral)
            int lastSkip = -1, keptSince = 0;
            for (int k = 0; k < n; k++)
            {
                if (walkMed[k] == 2)
                {
                    if (lastSkip >= 0 && keptSince > 0 && keptSince <= MedianFillSecs)
                        for (int j = lastSkip + 1; j < k; j++) if (walkMed[j] == 1) { walkMed[j] = 2;
#if UNITY_EDITOR
                            walkMedName[j] = walkMedName[k];
#endif
                        }
                    lastSkip = k; keptSince = 0;
                }
                else if (walkMed[k] == 1) keptSince++;
            }
            // a run with walk candidates on both sides keeps its walk
            for (int k = 0; k < n; )
            {
                if (walkMed[k] != 2) { k++; continue; }
                int r0 = k, r1 = k;
                for (int j = k + 1; j < n && walkMed[j] != 1; j++) if (walkMed[j] == 2) r1 = j;
                bool before = false, after = false;
                for (int j = 0; j < r0 && !before; j++) before = walkMed[j] == 1;
                for (int j = r1 + 1; j < n && !after; j++) after = walkMed[j] == 1;
                if (before && after)
                    for (int j = r0; j <= r1; j++) if (walkMed[j] == 2) walkMed[j] = 1;
                k = r1 + 1;
            }
        }

        /// <summary>
        /// FIVE POINTS (2026-11-03, owner: "every time I drive through this
        /// intersection I am launched into the air because a curb juts up from
        /// the ground"). Is the plan point inside a divided road's median -
        /// on the LEFT of two one-way carriageways of one name running
        /// opposite ways, each within <see cref="MedianMaxSideM"/>? A median
        /// keeps its verge (WalkSide); but a cross street drawn THROUGH the
        /// median gap (W 5th / Rozzelles Ferry's 5-6 m links between Trade's
        /// and Beatties Ford's carriageway ends) laid its sidewalk, curb and
        /// the verge behind it across the median's nose, inside the junction:
        /// a 15-27 cm kerbed hump beside the lines Trade -&gt; Beatties Ford and
        /// the turns take. Read past a carriageway's end by up to 3 m, where
        /// the nose meets the gap.
        /// </summary>
        static bool InDividedMedian(CityMap map, Trims trims, Vector2 q, float y) => MedianAt(map, trims, q, y, out _, out _, out _);

        /// <summary>
        /// <see cref="InDividedMedian"/>, and (round 2) how far the point lies
        /// in from the median's NOSE: the nearer drawn end of either
        /// carriageway at a junction (its trim), negative past it, in the
        /// junction's gap. Round 2 guards (the review): a carriageway counts
        /// only within <see cref="RoadsideRules.CarBandM"/> of the walk's (or
        /// verge's) height <paramref name="y"/> and not on a deck or in a
        /// tunnel there, so a street passing UNDER a divided freeway keeps its
        /// sidewalk (y NaN: no height test).
        /// </summary>
        static bool MedianAt(CityMap map, Trims trims, Vector2 q, float y, out float dTip, out string name, out float yMid)
        {
            dTip = float.PositiveInfinity; name = null; yMid = float.NaN; medianTipNode = -1; medianPlaneY = float.NaN;
            long tick0 = System.Diagnostics.Stopwatch.GetTimestamp();
            WalkStats.medianCalls++;
            try {
            if (!MedPairBucket(map, q)) return false;   // no two carriageways of one name near: nearly all of the city
            walkTwinSegs.Clear();
            map.EdgeSegsInRect(q - Vector2.one * MedianMaxSideM, q + Vector2.one * MedianMaxSideM, walkTwinSegs);
            medianHits.Clear();
            foreach (int packed in walkTwinSegs)
            {
                var o = map.edges[packed >> 12];
                if (!o.oneway || string.IsNullOrEmpty(o.name) || o.link || o.a == o.b || o.tunnel) continue;
                int seg = packed & 0xFFF;
                if (seg + 1 >= o.pts.Length) continue;
                Vector2 a = o.pts[seg], b = o.pts[seg + 1], ab = b - a;
                float l2 = ab.sqrMagnitude;
                if (l2 < 1e-4f) continue;
                float L = Mathf.Sqrt(l2);
                var t = ab / L;
                float u = Vector2.Dot(q - a, t);
                // beside this segment, or past the carriageway's own end by at most 3 m
                bool first = seg == 0, last = seg + 2 >= o.pts.Length;
                if ((u < 0f && (!first || u < -3f)) || (u > L && (!last || u > L + 3f))) continue;
                float lat = Vector2.Dot(q - a, new Vector2(-t.y, t.x));   // + = left of travel
                if (lat <= 0f || lat > MedianMaxSideM) continue;
                float sq = o.s[seg] + u;
                if (!float.IsNaN(y))
                {
                    float sc = Mathf.Clamp(sq, 0f, o.length);
                    if (o.bridge || o.ElevatedAt(sc) || Mathf.Abs(o.YAt(sc) - y) > RoadsideRules.CarBandM) continue;
                }
                if (!medianHits.TryGetValue(o.index, out var prev) || lat < prev.lat) medianHits[o.index] = (lat, t, o.name, sq);
            }
            bool found = false;
            foreach (var A in medianHits)
                foreach (var B in medianHits)
                {
                    if (A.Key >= B.Key || A.Value.name != B.Value.name || Vector2.Dot(A.Value.t, B.Value.t) >= -0.5f) continue;
                    var oa = map.edges[A.Key]; var ob = map.edges[B.Key];
                    float yA = oa.YAt(Mathf.Clamp(A.Value.s, 0f, oa.length)), yB = ob.YAt(Mathf.Clamp(B.Value.s, 0f, ob.length));
                    yMid = 0.5f * (yA + yB);
                    if (!found)
                    {
                        // round 4: the median's own surface here - the two edges'
                        // heights in proportion to the distance from each
                        float dA = Mathf.Max(0f, A.Value.lat - oa.HalfMax), dB = Mathf.Max(0f, B.Value.lat - ob.HalfMax);
                        medianPlaneY = dA + dB > 0.01f ? yA + (yB - yA) * dA / (dA + dB) : yMid;
                    }
                    found = true; name = A.Value.name;
                    if (trims == null) continue;
                    for (int k = 0; k < 2; k++)
                    {
                        var o = map.edges[k == 0 ? A.Key : B.Key];
                        float sq = k == 0 ? A.Value.s : B.Value.s;
                        if (map.nodeEdges[o.a].Count > 2 && sq - trims.atA[o.index] < dTip) { dTip = sq - trims.atA[o.index]; medianTipNode = o.a; }
                        if (map.nodeEdges[o.b].Count > 2 && o.length - trims.atB[o.index] - sq < dTip) { dTip = o.length - trims.atB[o.index] - sq; medianTipNode = o.b; }
                    }
                }
            return found;
            } finally { WalkStats.medianTicks += System.Diagnostics.Stopwatch.GetTimestamp() - tick0; }
        }

        /// <summary>MedianAt's prefilter (round 2, the review's perf note): per
        /// 64 m bucket (+ the median reach), are there two one-way
        /// carriageways of one name running opposite ways at all?</summary>
        static bool MedPairBucket(CityMap map, Vector2 q)
        {
            if (medPairFor != map) { medPairBuckets.Clear(); medPairFor = map; }
            int bx = Mathf.FloorToInt(q.x / MedBucketM), bz = Mathf.FloorToInt(q.y / MedBucketM);
            long key = ((long)bx << 32) ^ (uint)bz;
            if (medPairBuckets.TryGetValue(key, out bool got)) return got;
            float r = MedianMaxSideM + 3f;
            medCellSegs.Clear();
            map.EdgeSegsInRect(new Vector2(bx * MedBucketM - r, bz * MedBucketM - r), new Vector2((bx + 1) * MedBucketM + r, (bz + 1) * MedBucketM + r), medCellSegs);
            medPairScratch.Clear();
            bool pair = false;
            foreach (int packed in medCellSegs)
            {
                var o = map.edges[packed >> 12];
                if (!o.oneway || string.IsNullOrEmpty(o.name) || o.link || o.a == o.b || o.tunnel) continue;
                int seg = packed & 0xFFF;
                if (seg + 1 >= o.pts.Length) continue;
                var d = o.pts[seg + 1] - o.pts[seg];
                if (d.sqrMagnitude < 1e-4f) continue;
                d.Normalize();
                foreach (var (nm, dd) in medPairScratch) if (nm == o.name && Vector2.Dot(dd, d) < -0.5f) { pair = true; break; }
                if (pair) break;
                medPairScratch.Add((o.name, d));
            }
            medPairBuckets[key] = pair;
            return pair;
        }
        static CityMap medPairFor;
        static readonly Dictionary<long, bool> medPairBuckets = new Dictionary<long, bool>();
        static readonly List<(string, Vector2)> medPairScratch = new List<(string, Vector2)>(64);

        static readonly Dictionary<int, (float lat, Vector2 t, string name, float s)> medianHits = new Dictionary<int, (float, Vector2, string, float)>();

        /// <summary>How far in from a median's nose its verges are graded flush
        /// with the road, and over how much more they ease back to the swale.</summary>
        const float NoseFlushM = 3f, NoseBlendM = 3f;

        /// <summary>
        /// FIVE POINTS ROUND 2 (2026-11-03): the median's NOSE where it sits in
        /// a junction's gap, graded flush. With the walk gone from Trade's
        /// nose its verges fell straight into the swale between the two
        /// carriageways - 22 cm under the road a metre in from the tip, 35-55
        /// further in - and a left turn's wheels (W 5th WB -> Trade SB) read a
        /// 0.32 m step there. A verge cross-section on a median whose point a
        /// metre out lies within <see cref="NoseFlushM"/> of the nose (or in
        /// the gap past it) is held at the road's edge drop, easing back to
        /// its graded profile over <see cref="NoseBlendM"/>: the nose reads as
        /// the road's own level. PSX_CITY_NOSE_FLUSH=0: as before.
        /// </summary>
        public static bool NoseFlushOn = System.Environment.GetEnvironmentVariable("PSX_CITY_NOSE_FLUSH") != "0";
        /// <summary>Round 4: the nose levelled both ways, with no edge drop in the
        /// junction's gap (CityMeshes.SolveStripAt). PSX_CITY_NOSE_LEVEL=0: round 2's
        /// lift-only grading at the edge's drop.</summary>
        public static bool NoseLevelOn = System.Environment.GetEnvironmentVariable("PSX_CITY_NOSE_LEVEL") != "0";

        /// <summary>The junction node of the nose MedianAt last measured dTip to (-1 none).</summary>
        static int medianTipNode = -1;
        /// <summary>Round 4: the height of the median's plane at MedianAt's last
        /// point (its two carriageways' heights, by distance from each edge).</summary>
        static float medianPlaneY = float.NaN;
        /// <summary>The median's plane at <paramref name="q"/>, NaN outside a median.</summary>
        static float MedianPlaneAt(CityMap map, Trims trims, Vector2 q, float y) =>
            MedianAt(map, trims, q, y, out _, out _, out _) ? medianPlaneY : float.NaN;

        static float NoseFlushAt(CityMap map, Trims trims, Vector2 edgeW, Vector2 outw, float yEdge, out float yMid)
        {
            yMid = float.NaN;
            // round 4: the scope is per NOSE (its junction node in or out), not
            // per point - a nose straddling the circle is graded whole or not
            // at all; the point prefilter only skips what no nose in scope reaches
            if (!NoseFlushOn || !InR23Scope(edgeW, NoseFlushM + NoseBlendM + MedianMaxSideM)) return 0f;
            if (!MedianAt(map, trims, edgeW + outw, yEdge, out float dTip, out _, out yMid)) return 0f;
            if (medianTipNode < 0 || !InR23Scope(map.nodes[medianTipNode])) return 0f;
            if (dTip <= NoseFlushM) return 1f;
            if (dTip >= NoseFlushM + NoseBlendM) return 0f;
            return 1f - LineModel.Smooth((dTip - NoseFlushM) / NoseBlendM);
        }

        static readonly HashSet<int> walkTwinSegs = new HashSet<int>();

        /// <summary>A one-way carriageway with its other carriageway (same
        /// name, one-way, the other way) within 45 m on its left.</summary>
        static bool HasTwin(CityMap map, CityMap.Edge e, float at = 0.5f)
        {
            if (string.IsNullOrEmpty(e.name) || e.length < 1f) return false;
            float sm = e.length * at;
            var p = e.PointAt(sm); var t = e.TangentAt(sm);
            var left = new Vector2(-t.y, t.x);
            walkTwinSegs.Clear();
            map.EdgeSegsInRect(p - Vector2.one * 45f, p + Vector2.one * 45f, walkTwinSegs);
            foreach (int packed in walkTwinSegs)
            {
                var o = map.edges[packed >> 12];
                if (o.index == e.index || !o.oneway || o.name != e.name) continue;
                int seg = packed & 0xFFF;
                if (seg + 1 >= o.pts.Length) continue;
                Vector2 a = o.pts[seg], b = o.pts[seg + 1], ab = b - a;
                float l2 = ab.sqrMagnitude;
                if (l2 < 1e-4f) continue;
                float u = Mathf.Clamp01(Vector2.Dot(p - a, ab) / l2);
                var q = a + ab * u;
                float lat = Vector2.Dot(q - p, left);
                if (lat > 1f && lat < 45f && Vector2.Dot(ab / Mathf.Sqrt(l2), t) < -0.7f) return true;
            }
            return false;
        }

        // ------------------------------------------------------------------
        //  Per edge: the walk's width at every section, per side (0 = none)
        // ------------------------------------------------------------------
        static float[] walkL = new float[128], walkR = new float[128];
        static int walkEdgeNow = -1;
        static float[] WalkArr(int side) => side < 0 ? walkL : walkR;

        /// <summary>Is span i's side a plain verge (what EmitSide draws last)?</summary>
        static bool WalkableSpan(int i, int side)
        {
            if (i < 1 || i >= sections.Count || i >= spanFlags.Count) return false;
            var f = spanFlags[i];
            if (f.elev || f.skip) return false;
            var sf = f[side];
            if (sf.union || sf.rail || sf.cut || sf.gap || sf.median) return false;
            return sections[i - 1].Strip(side) < 0f && sections[i].Strip(side) < 0f;
        }

        /// <summary>
        /// The walk's width at each of the edge's sections, both sides,
        /// after the side flags: the edge's sections (BuildSections) and
        /// flags (DecideSideFlagsSteps) are this tile's. A section takes a
        /// walk when every span touching it is a plain verge, its way out is
        /// clear of other pavement for the width, and - at the edge's ends -
        /// the node carries the walk on (a corner that takes one, a plain
        /// continuation of another walk street). Else 0, and the span beside
        /// it is the ramp.
        /// </summary>
        static IEnumerable<int> PrepareWalks(CityMap map, Trims trims, TileMeshes tm, CityMap.Edge e, Vector2 min, Vector2 max)
        {
            int n = sections.Count;
            if (walkL.Length < n) { walkL = new float[n * 2]; walkR = new float[n * 2]; }
            if (walkMed.Length < n) { walkMed = new byte[n * 2];
#if UNITY_EDITOR
                walkMedName = new string[n * 2];
#endif
            }
            System.Array.Clear(walkL, 0, n); System.Array.Clear(walkR, 0, n); if (WalkStripOn) WsClear(n);
            walkEdgeNow = e.index;
            Cs3ResetPlan(min, max);   // (inlet 2) this edge's inlets are planned on its first walk span
            walkStopLo[0] = walkStopLo[1] = float.NegativeInfinity; walkStopHi[0] = walkStopHi[1] = float.PositiveInfinity;
            if (!WalkEdge(map, e)) yield break;
            var o = tm.origin;
            if (BranchWalkStopOn)
            {
                if (InR23Scope(map.nodes[e.a])) BranchWalkStops(map, trims, tm, e, e.a);
                if (InR23Scope(map.nodes[e.b])) BranchWalkStops(map, trims, tm, e, e.b);
            }
            const float near = 30f;
            for (int side = -1; side <= 1; side += 2)
            {
                bool inner = false; if (!WalkSide(map, e, side)) { inner = MouthPlanOn && MedianSolidOn && side > 0 && e.oneway && WalkSide(map, e, -1); if (!inner) continue; }   // (MEDIANS-1222) a kerbed street's wide median has its kerb too (MsLeaves: grass or a light rail between the halves)
                var arr = WalkArr(side);
                // pass 1: which sections could take a walk (1), and which of
                // those stand in a divided road's median gap at its nose (2)
                for (int k = 0; k < n; k++)
                {
                    walkMed[k] = 0;
                    if ((k & 7) == 7) yield return 0;   // WP-09: eight sections a step
                    var S = sections[k];
                    var ed = S.Edge(side);
                    float wx = ed.x + o.x, wz = ed.z + o.z;
                    if (wx < min.x - near || wx > max.x + near || wz < min.y - near || wz > max.y + near) continue;
                    if (k > 0 && !WalkableSpan(k, side)) { WkWhy(e, S.s, side, "no walk, span before not a plain verge"); continue; }
                    if (k + 1 < n && !WalkableSpan(k + 1, side)) { WkWhy(e, S.s, side, "no walk, span after not a plain verge"); continue; }
                    // Five Points round 2: no walk along a branch apron's wide part
                    // (its ramp end stood on the merging branch's corner)
                    if (ApronWidenAt(e, S.s, side) > ApronWalkM) { WkWhy(e, S.s, side, "no walk, branch apron"); continue; }
                    // Five Points round 3: none past where a branch leaves this side
                    if (S.s > walkStopHi[side < 0 ? 0 : 1] + 0.01f || S.s < walkStopLo[side < 0 ? 0 : 1] - 0.01f) { WkWhy(e, S.s, side, "no walk, past a branch"); continue; }
                    if (MedianSolidOn && (MsStripAt(new Vector2(wx, wz) + S.Out(side) * 0.35f, ed.y) || (MouthPlanOn && side > 0 && e.oneway && MsOwns(e, S.s)))) continue;   // (MEDIANS-1222) the median pass lays the land there: a street that turns back beside itself kept its own kerb along the island's pavement
                    walkMed[k] = 1; if (inner) { if (!MsLeaves(e, S.s) || SurveyWalkW(map, e, -1, S.s, Cs3WalkW(map, e)) < CurbOnlyMinM) walkMed[k] = 0; continue; }
                    // Five Points: a median keeps its verge, a cross street's side in the gap too
                    if (MedianNoWalkOn && MedianAt(map, trims, new Vector2(wx, wz) + S.Out(side) * MedianProbeOutM, ed.y, out float dTip, out string mName, out _)
                        && dTip <= MedianNoseM)
                    {
                        walkMed[k] = 2;
#if UNITY_EDITOR
                        walkMedName[k] = mName;
#endif
                    }
                }
                if (MedianNoWalkOn && !inner) MedianSkipRuns(n);
                // pass 2: the walk at each kept section
                for (int k = 0; k < n; k++)
                {
                    if ((k & 7) == 7) yield return 0;
                    if (walkMed[k] == 0) continue;
                    var S = sections[k];
                    var ed = S.Edge(side);
                    float wx = ed.x + o.x, wz = ed.z + o.z;
                    var outw = S.Out(side);
                    var pw = new Vector2(wx, wz);
                    if (walkMed[k] == 2)
                    {
                        WalkStats.medianSkips++;
#if UNITY_EDITOR
                        long mk = ((long)e.index << 1) | (side > 0 ? 1L : 0L);
                        if (!WalkStats.medianSkipAt.ContainsKey(mk)) WalkStats.medianSkipAt[mk] = $"e{e.index} '{e.name}' side {(side > 0 ? "L" : "R")} at ({wx:0.0},{wz:0.0}) y {ed.y:0.00} in the median of '{walkMedName[k]}'";
#endif
                        continue;
                    }
                    if (inner) { float wk = WalkClear(map, trims, pw, outw, ed.y + CurbH, LpMedianW(map, e, S.s)); if (wk >= CurbOnlyMinM && !WalkOnPavement(map, trims, pw, outw, wk, ed.y, e.index)) arr[k] = wk; continue; }
                    if (k == 0 || k == n - 1)
                    {
                        int node = k == 0 ? e.a : e.b;
                        if (!WalkEndKeeps(map, trims, e, node, side, pw)) continue;
                    }
                    float w = WalkClear(map, trims, pw, outw, ed.y + CurbH, SurveyWalkW(map, e, side, S.s, Cs3WalkW(map, e)));   // (curbs 3) a roll curb alone is CurbOnlyW; (truth-1220) the survey's width here
                    if (WalkStripOn) { float w0 = w; w = WsFit(map, trims, e, side, S.s, pw, outw, ed.y, w); if (WsTellEdge == e.index) WsTell(map, trims, e, side, S.s, pw, outw, ed.y, w0, w); }
                    if (w < SurveyWalkMin(map, e, side, S.s, Cs3WalkMin(map, e)) || WalkOnPavement(map, trims, pw, outw, w, ed.y, e.index)) { WkWhy(e, S.s, side, $"no walk, width {w:0.00} of {SurveyWalkW(map, e, side, S.s, Cs3WalkW(map, e)):0.00}, on pavement {WalkOnPavement(map, trims, pw, outw, w, ed.y, e.index)}"); continue; }
                    arr[k] = w;
                }
                if (WalkStripOn && !inner) WsPlanSide(map, e, side, arr, n);
                // and between the sections: a span whose walk would lie on
                // another road at its middle takes none (both ends ramp)
                for (int k = 1; k < n; k++)
                {
                    if (arr[k - 1] <= 0f && arr[k] <= 0f) continue;
                    var A = sections[k - 1]; var B = sections[k];
                    var em = 0.5f * (A.Edge(side) + B.Edge(side));
                    var om = (A.Out(side) + B.Out(side)).normalized;
                    if (WalkStripOn && !inner) WsNarrow(map, trims, e, side, arr, k, new Vector2(em.x + o.x, em.z + o.z), om, em.y);   // (the walk at the curb there, before none at all)
                    if (WalkOnPavement(map, trims, new Vector2(em.x + o.x, em.z + o.z), om, Mathf.Max(arr[k - 1], arr[k]), em.y, e.index))
                        { WkWhy(e, sections[k].s, side, "no walk, on pavement at the span's middle"); arr[k - 1] = arr[k] = 0f; }
                }
            }
        }
        /// <summary>Tools: PSX_WALK_TELL=piece[,piece]: why a section of that street has no walk.</summary>
        static readonly HashSet<string> wkTell = new HashSet<string>((System.Environment.GetEnvironmentVariable("PSX_WALK_TELL") ?? "").Split(new[] { ',' }, System.StringSplitOptions.RemoveEmptyEntries));
        static void WkWhy(CityMap.Edge e, float s, int side, string why) { if (wkTell.Count > 0 && wkTell.Contains(e.index.ToString())) Debug.Log($"[WalkTell] street {e.index} at {s:0.0} m side {side}: {why}"); }
        /// <summary>Tools: which driveway, entrance or opening lowers the curb of this span.</summary>
        static void WkWhyCut(CityMap map, CityMap.Edge e, float s, int side, Vector2 a, Vector2 b, Vector2 outw, float w)
        {
            for (int k = 0; k <= 4; k++)
            {
                var q = Vector2.Lerp(a, b, k / 4f) + outw.normalized * w * 0.5f; string by = DriveApronAt(q.x, q.y) ? " driveway" : ""; int file = copnFile != null ? copnFile.Count : 0;
                if (apronQuads != null) for (int i = 0; i < apronQuads.Length; i++) if (apronQuads[i] != null && CoIn(apronQuads[i], q)) by += map.lotEntrances != null && i < map.lotEntrances.Length ? $" lot entrance {i} (street {map.lotEntrances[i].edge} at {map.lotEntrances[i].s:0.0} m)" : i >= apronQuads.Length - file ? $" photo opening {i - apronQuads.Length + file}" : $" lot mouth {i}";
                WkWhy(e, s, side, $"curb lowered, at {q.x:0.0},{q.y:0.0}:{(by == "" ? " not here" : by)}");
            }
        }

        /// <summary>
        /// WALKS STOP WHERE A BRANCH LEAVES (Five Points round 3, 2026-11-03).
        /// A one-way branch clipped onto its host at a shallow angle is drawn
        /// from the point where its outer edge leaves the host's edge line -
        /// which, at 20 degrees, lies a metre or more BEFORE the node, on the
        /// host's previous edge. That edge knew nothing of the branch: its walk
        /// ran on to the node over the branch's first metre, a kerb 11 cm over
        /// the slip's pavement under the right wheels (West Trade NB -> the
        /// W 5th slip at n13203, R1a). Now an edge's walk on that side stops
        /// square at that point (a sample-free cut inside the span). Applies to
        /// a branch whose drawn end lies on this edge's drawn edge (within
        /// <see cref="BranchStopTolM"/>), not past the node. PSX_CITY_BRANCH_WALKSTOP=0: as before.
        /// </summary>
        public static bool BranchWalkStopOn = System.Environment.GetEnvironmentVariable("PSX_CITY_BRANCH_WALKSTOP") != "0";
        const float BranchStopTolM = 0.3f;
        static readonly float[] walkStopLo = new float[2], walkStopHi = new float[2];

        static void BranchWalkStops(CityMap map, Trims trims, TileMeshes tm, CityMap.Edge e, int node)
        {
            var arms = map.nodeEdges[node];
            if (arms == null || trims.patch[node] || sections.Count < 2) return;
            var o = tm.origin;
            foreach (int bi in arms)
            {
                if (bi == e.index) continue;
                var b = map.edges[bi];
                if (b.a == b.b || trims.BranchAt(b, node) < 0 || trims.BranchAt(b, node) == e.index) continue;
                var ol = OutlineOf(map, trims, bi);
                if (ol == null || ol.L == null || ol.L.Length < 2) continue;
                int at = b.a == node ? 0 : ol.L.Length - 1;
                // the branch's drawn end: its outer vertex there (collapsed: both the same)
                var pL = new Vector2(ol.L[at].x, ol.L[at].z); var pR = new Vector2(ol.R[at].x, ol.R[at].z);
                if (Vector2.Distance(pL, pR) > 0.5f) continue;   // not collapsed onto its host
                var q = 0.5f * (pL + pR);
                float best = BranchStopTolM; int bestSide = 0; float bestS = 0f;
                for (int side = -1; side <= 1; side += 2)
                    for (int k = 1; k < sections.Count; k++)
                    {
                        var A3 = sections[k - 1].Edge(side) + o; var B3 = sections[k].Edge(side) + o;
                        Vector2 A = new Vector2(A3.x, A3.z), B = new Vector2(B3.x, B3.z), ab = B - A;
                        float l2 = ab.sqrMagnitude;
                        float t = l2 > 1e-8f ? Mathf.Clamp01(Vector2.Dot(q - A, ab) / l2) : 0f;
                        float d = Vector2.Distance(q, A + ab * t);
                        if (d < best) { best = d; bestSide = side; bestS = Mathf.Lerp(sections[k - 1].s, sections[k].s, t); }
                    }
                if (bestSide == 0) continue;
                // only a point along this edge, short of the node
                float sEnd = node == e.b ? sections[sections.Count - 1].s : sections[0].s;
                if (Mathf.Abs(sEnd - bestS) < 0.05f) continue;
                int si = bestSide < 0 ? 0 : 1;
                if (node == e.b) walkStopHi[si] = Mathf.Min(walkStopHi[si], bestS);
                else walkStopLo[si] = Mathf.Max(walkStopLo[si], bestS);
            }
        }

        /// <summary>How wide a walk fits out from an edge point: the clear run
        /// to another road's pavement less <see cref="WalkPadM"/>.</summary>
        static float WalkClear(CityMap map, Trims trims, Vector2 p, Vector2 outw, float y, float want)
        {
            GatherNear(map, p, p, want + WalkPadM + 1f);
            float run = ClearRun(map, trims, p, outw, y, want + WalkPadM, out float otherY);
            if (float.IsNaN(otherY)) return want;
            return Mathf.Min(want, run + VergeClearPadM - WalkPadM);
        }

        /// <summary>
        /// Would a walk out from this edge point lie on any pavement - another
        /// road's ribbon or a junction's fan, at its level? Read at the walk's
        /// middle, its back and its curb's nose. ClearRun does not meet
        /// pavement its ray STARTS on, so a walk from an edge drawn inside
        /// another road (a split, a clipped mouth) passed it: GRASS ON TOP of
        /// a link's lane at W 5th, a curb in East 7th Street's.
        /// </summary>
        static bool WalkOnPavement(CityMap map, Trims trims, Vector2 p, Vector2 outw, float w, float y, int own)
        {
            return OnPavement(map, trims, p + outw * (0.5f * w), y, own, own) || OnPavement(map, trims, p + outw * (w - 0.05f), y, own, own);
        }

        /// <summary>Is the plan point on a drawn road ribbon or fan within a
        /// car's height of <paramref name="y"/>?</summary>
        static bool OnPavement(CityMap map, Trims trims, Vector2 q, float y, int skipA = -1, int skipB = -1, bool fans = true)
        {
            GatherNear(map, q, q, 1f);
            GatherPavement(map, trims);
            foreach (int ei in nearEdges)
            {
                if (ei == skipA || ei == skipB) continue;   // its own ribbon: the walk starts at its edge
                var ol = OutlineOf(map, trims, ei);
                float h = OutlineHeightAt(ol, q);
                if (!float.IsNaN(h) && Mathf.Abs(h - y) < RoadsideRules.CarBandM) return true;
            }
            if (fans)
            foreach (int n in nearFans)
                if (OnFan(FanPolyOf(map, trims, n), q, out float fy) && Mathf.Abs(fy - y) < RoadsideRules.CarBandM) return true;
            return false;
        }

        /// <summary>Does the walk carry on at this end of the edge?</summary>
        static bool WalkEndKeeps(CityMap map, Trims trims, CityMap.Edge e, int node, int side, Vector2 edgePt)
        {
            var arms = map.nodeEdges[node];
            if (arms.Count < 2) return false;
            if (!trims.patch[node] && !(KerbReturnOn && trims.ClusterOfNode(node) != null))
            {
                // a plain continuation (or a through road past a clipped
                // branch, whose side there is a gap): walks on if every road
                // here is a walk street
                foreach (int ai in arms) if (!WalkEdge(map, map.edges[ai])) return SpWalkRunsOn(map, e, node, side) || (Outline145On && CityParts.Here(map.nodes[node]) && PanPatchAt(node) && CornerKindAt(map, trims, node, e.index, side, edgePt) != 0);   // (GROUND 12-30) a node on the rim of a surveyed outline (a slip lane leaves there): the outline's own side says whether a walk goes on; without it the walk stopped for two feet and lay there as a wedge to the curb (Harris Boulevard, University City Boulevard)
                return true;
            }
            return CornerKindAt(map, trims, node, e.index, side, edgePt) != 0;
        }

        static readonly Dictionary<long, sbyte> cornerKindCache = new Dictionary<long, sbyte>();
        static readonly List<FanCorner> walkRing = new List<FanCorner>(24);

        /// <summary>The kind of walk corner (0 none, 1 fanned from P, 2 a
        /// strip round the ring) on this side of this arm at its fan, asked
        /// by the arm. The fan's own build asks <see cref="CornerWalkOf"/>
        /// of the ring it draws: one function, so both agree.</summary>
        static int CornerKindAt(CityMap map, Trims trims, int node, int edge, int side, Vector2 edgePt)
        {
            long key = ((long)node << 24) ^ ((long)edge << 1) ^ (side > 0 ? 1L : 0L);
            if (cornerKindCache.TryGetValue(key, out var kv)) return kv;
            int kind = 0;
            if (KerbReturnOn || (!(trims.bulb != null && trims.bulb[node]) && trims.ClusterOfNode(node) == null))
            {
                FanCorners(map, trims, node, Vector3.zero, walkRing);
                for (int i = 0; i < walkRing.Count; i++)
                {
                    var k = walkRing[i];
                    if (k.edge != edge || k.side != side || k.arc) continue;
                    if (Vector2.Distance(new Vector2(k.pos.x, k.pos.z), edgePt) > 0.5f) WalkStats.sideMismatch++;
                    // (truth-1220) a corner is the junction's: the road's view (the fan's verges and outline never follow PSX_CITY_SURVEYWALKS)
                    int ii = i; kind = RoadView(() => { int kd = CornerWalkOf(map, trims, node, walkRing, ii, Vector3.zero, out var cwk); return kd != 0 && cwk.wj != null && cwk.wj[walkRing[ii].mouthNext ? cwk.wj.Length - 1 : 0] <= 0f ? 0 : kd; });
                    break;
                }
            }
            cornerKindCache[key] = (sbyte)kind;
            return kind;
        }

        /// <summary>One junction corner's walk: the ring's indices from the
        /// first arm's corner (g0) to the next arm's (g1), the arms' outward
        /// normals and walk widths there, and P.</summary>
        struct CornerWalk
        {
            public int g0, g1;
            public Vector2 n0, n1;
            public float w0, w1;
            public Vector2 P;
            /// <summary>(MEDIANS-1222, KerbReturns) the strip's width at every ring point of the group; null: w0 to w1.</summary>
            public float[] wj;
            /// <summary>... and the way out of the pavement there (null: the ring's own normals).</summary>
            public Vector2[] oj;
            /// <summary>... and the side itself in its own steps (wj and oj are its points'; null: the ring's).</summary>
            public List<FanCorner> rg;
            /// <summary>(12-26, CityMeshes.WalkStrip.cs) the planting strip's width at every point of wj; null: none.</summary>
            public float[] sj;
            /// <summary>... and which of its two streets has this corner paved from the curb back (1 the first, 2 the last).</summary>
            public int pave;
            /// <summary>... and which of them has no strip at all (its walk lies at the curb).</summary>
            public int bare;
        }

        /// <summary>The arm's outward unit at its fan corner k: the ribbon's
        /// own cross-line there (RightAt), pointing off the pavement.</summary>
        static Vector2 ArmOut(CityMap map, Trims trims, FanCorner k, Vector3 origin)
        {
            var arm = map.edges[k.edge];
            float at = arm.a == k.node ? trims.atA[arm.index] : arm.length - trims.atB[arm.index];
            var right = RightAt(map, trims, arm, at, out _);
            var c = arm.PointAt(at);
            var d = new Vector2(k.pos.x + origin.x - c.x, k.pos.z + origin.z - c.y);
            return Vector2.Dot(right, d) >= 0f ? right : -right;
        }

        /// <summary>
        /// The walk round the corner at ring index i (either arm's corner of
        /// it): 0 none, 1 one concrete fan from P (two streets at 60-150
        /// degrees with room for the curb return's walk), 2 a strip of walk
        /// round the ring (a straight-on side, phi of 150 degrees or more).
        /// </summary>
        static int CornerWalkOf(CityMap map, Trims trims, int node, List<FanCorner> ring, int i, Vector3 origin, out CornerWalk cw)
        {
            int kind = CornerWalkOfRule(map, trims, node, ring, i, origin, out cw);
            return KerbReturnOn ? KrCorner(map, trims, node, ring, i, origin, kind, ref cw) : kind;   // (MEDIANS-1222) a kerbed street's kerb goes round every corner (CityMeshes.KerbReturns.cs)
        }
        static int CornerWalkOfRule(CityMap map, Trims trims, int node, List<FanCorner> ring, int i, Vector3 origin, out CornerWalk cw)
        {
            cw = default;
            int nR = ring.Count;
            if (nR < 3) return 0;
            int g0, g1;
            var k = ring[i];
            if (k.arc) return 0;
            if (k.mouthNext)
            {
                // the corner group ends here: back over its arc to the arm before
                g1 = i; g0 = (i + nR - 1) % nR;
                int guard = 0;
                while (ring[g0].arc && guard++ < nR) g0 = (g0 + nR - 1) % nR;
            }
            else
            {
                g0 = i; g1 = (i + 1) % nR;
                int guard = 0;
                while (ring[g1].arc && guard++ < nR) g1 = (g1 + 1) % nR;
            }
            var k0 = ring[g0]; var k1 = ring[g1];
            noneWhyNow = 1;
            if (k0.arc || k1.arc || k0.mouthNext || !k1.mouthNext || g0 == g1) return 0;
            if (k0.edge < 0 || k1.edge < 0 || k0.edge == k1.edge) return 0;
            noneWhyNow = 2;
            if (!WalkSide(map, map.edges[k0.edge], k0.side) || !WalkSide(map, map.edges[k1.edge], k1.side)) return 0;
            cw.g0 = g0; cw.g1 = g1;
            cw.n0 = ArmOut(map, trims, k0, origin);
            cw.n1 = ArmOut(map, trims, k1, origin);
            var p0 = new Vector2(k0.pos.x + origin.x, k0.pos.z + origin.z);
            var p1 = new Vector2(k1.pos.x + origin.x, k1.pos.z + origin.z);
            // round 2 (the review): the corner walk takes the arm ends' median
            // test too - a corner in a divided road's median gap keeps its verge
            // as the arm's own end does, so the two never disagree
            if (MedianNoWalkOn)
            {
                noneWhyNow = 9;
                for (int ci = 0; ci < 2; ci++)
                {
                    var kc = ci == 0 ? k0 : k1;
                    var pc = (ci == 0 ? p0 : p1) + (ci == 0 ? cw.n0 : cw.n1) * MedianProbeOutM;
                    if (!MedianAt(map, trims, pc, kc.pos.y + origin.y, out float dTip, out string mName, out _) || dTip > MedianNoseM) continue;
#if UNITY_EDITOR
                    long mk = -1L - (((long)node << 8) | (uint)(g0 & 0xFF));
                    if (!WalkStats.medianSkipAt.ContainsKey(mk)) WalkStats.medianSkipAt[mk] = $"corner node {node} e{k0.edge}-e{k1.edge} at ({pc.x:0.0},{pc.y:0.0}) y {kc.pos.y + origin.y:0.00} in the median of '{mName}'";
#endif
                    return 0;
                }
            }
            cw.w0 = WalkClear(map, trims, p0, cw.n0, k0.pos.y + CurbH, Cs3WalkW(map, map.edges[k0.edge]));
            cw.w1 = WalkClear(map, trims, p1, cw.n1, k1.pos.y + CurbH, Cs3WalkW(map, map.edges[k1.edge]));
            noneWhyNow = 3;
            if (cw.w0 < Cs3WalkMin(map, map.edges[k0.edge]) || cw.w1 < Cs3WalkMin(map, map.edges[k1.edge])) return 0;
            noneWhyNow = 1;
            for (int j = g0; j != g1; j = (j + 1) % ring.Count)
                if (ChordRailed(map, trims, node, ring[j], ring[(j + 1) % ring.Count], origin)) return 0;   // a deck edge or a drop: its face and rail stand
            // every chord's walk off any other road (a link collapsed into the
            // fan's mouth is no corner of the ring, and its lanes ran under it)
            noneWhyNow = 7;
            for (int j = g0; j != g1; j = (j + 1) % ring.Count)
            {
                int jn = (j + 1) % ring.Count;
                var ka = ring[j]; var kb = ring[jn];
                var oa = j == g0 ? cw.n0 : GroupOut(ring, cw, j); var ob = jn == g1 ? cw.n1 : GroupOut(ring, cw, jn);
                for (int t4 = 1; t4 <= 3; t4++)
                {
                    float t = t4 * 0.25f;
                    var pq = Vector3.Lerp(ka.pos, kb.pos, t);
                    var oq = Vector2.Lerp(oa, ob, t).normalized;
                    var q = new Vector2(pq.x + origin.x, pq.z + origin.z);
                    float wq = Mathf.Min(cw.w0, cw.w1);
                    if (OnPavement(map, trims, q + oq * (0.5f * wq), pq.y, k0.edge, k1.edge, fans: false)) { if (JoLogOn) JoWhy7(map, trims, node, q + oq * (0.5f * wq), pq.y, k0.edge, k1.edge, j - g0); return 0; }   // ribbons only: the fans refused 99 of 135 uptown corners
                }
            }
            // the curb out of every arm's lanes where they run on through the fan
            noneWhyNow = 8;
            bool spN = SpPatchNode(trims, node);   // (PATCH-7) a survey patch's edge is the curb line, whatever lanes the old junction ran through there
            if (!spN && CurbInLanes(map, trims, node, ring, g0, g1, origin)) return 0;
            // (curbs 3) two roll-curb streets: a curb return with the lawn behind it, never a paved fan
            if (CurbOnly(map, map.edges[k0.edge]) && CurbOnly(map, map.edges[k1.edge])) { noneWhyNow = 5; return StripFits(ring, ref cw, origin, spN) ? 2 : 0; }
            // (truth-1220) neither arm end has a surveyed walk: the curb return alone, at the curb's width
            if (SurveyCurbOnlyEnd(map, map.edges[k0.edge], node, k0.side) && SurveyCurbOnlyEnd(map, map.edges[k1.edge], node, k1.side))
            {
                cw.w0 = Mathf.Min(cw.w0, CurbOnlyW); cw.w1 = Mathf.Min(cw.w1, CurbOnlyW); noneWhyNow = 5;
                if (!StripFits(ring, ref cw, origin, spN)) return 0;
                System.Threading.Interlocked.Increment(ref SurveyWalkStats.curbCorners); return 2;
            }
            float c = Vector2.Dot(cw.n0, cw.n1);
            noneWhyNow = 5;
            if (c >= 0.866f) return StripFits(ring, ref cw, origin, spN) ? 2 : 0;
            noneWhyNow = 4;
            if (c < -0.5f) return 0;
            noneWhyNow = 6;
            // P: where the two back-of-walk lines meet
            var b0 = p0 + cw.n0 * cw.w0; var b1 = p1 + cw.n1 * cw.w1;
            var d0 = new Vector2(-cw.n0.y, cw.n0.x); var d1 = new Vector2(-cw.n1.y, cw.n1.x);
            float den = d0.x * d1.y - d0.y * d1.x;
            if (Mathf.Abs(den) < 0.25f) return StripFits(ring, ref cw, origin, spN) ? 2 : 0;
            var w = b1 - b0;
            float u = (w.x * d1.y - w.y * d1.x) / den;
            var P = b0 + d0 * u;
            cw.P = P;
            // a curb return wider than ~3.4 walk widths cuts the corner past the
            // back-of-walk lines: P stands on the junction's own pavement, and
            // the walk follows the return as a strip instead
            if (OnPavement(map, trims, P, 0.5f * (k0.pos.y + k1.pos.y), k0.edge, k1.edge)) { noneWhyNow = 7; return StripFits(ring, ref cw, origin, spN) ? 2 : 0; }
            // P lies toward the junction from both ends (the curb return is
            // longer than the walk is wide), not far, and off other pavement
            var toJ0 = new Vector2(k1.pos.x - k0.pos.x, k1.pos.z - k0.pos.z);
            if (Vector2.Distance(P, b0) > CornerMaxM || Vector2.Distance(P, b1) > CornerMaxM) return StripFits(ring, ref cw, origin, spN) ? 2 : 0;
            if (Vector2.Dot(P - b0, toJ0) < -0.05f || Vector2.Dot(P - b1, -toJ0) < -0.05f) return StripFits(ring, ref cw, origin, spN) ? 2 : 0;
            if (!CornerClear(map, trims, b0, P, k0.pos.y + CurbH) || !CornerClear(map, trims, b1, P, k1.pos.y + CurbH))
                return StripFits(ring, ref cw, origin, spN) ? 2 : 0;
            int mid = MidArc(ring, g0, g1);
            if (mid >= 0)
            {
                var km = ring[mid];
                var pm = new Vector2(km.pos.x + origin.x, km.pos.z + origin.z);
                if (!CornerClear(map, trims, pm, P, km.pos.y + CurbH)) return StripFits(ring, ref cw, origin, spN) ? 2 : 0;
            }
            return 1;
        }

        /// <summary>Why the last CornerWalkOf returned 0 (WalkStats.noneWhy).</summary>
        static int noneWhyNow;

        /// <summary>How finely an arm's lanes are read through its fan.</summary>
        const float LaneStepM = 0.5f;

        /// <summary>
        /// Would a corner's curb (its foot along the ring from g0 to g1) stand
        /// inside any arm's lanes where they run on through the fan to the node,
        /// more than <see cref="WalkPadM"/> in? An arm's lanes reach from its trim
        /// to the node at the line model's extents (the lane paint's, and what the
        /// drive audit sweeps), and a ring chord cut the bend of an arm curving
        /// inside the fan: East 7th Street's e7270 into e16550 at node 8855, the
        /// corner one 31 m chord, its curb up to 0.8 m into the outer lane (the
        /// drive audit's INVISIBLE sweep at (-1220, 4202)). Such a corner keeps
        /// its verge, and the arms' walks ramp out before it.
        /// </summary>
        static bool CurbInLanes(CityMap map, Trims trims, int node, List<FanCorner> ring, int g0, int g1, Vector3 origin)
        {
            var cl = KerbReturnOn ? trims.ClusterOfNode(node) : null;
            if (cl != null) { foreach (int m in cl.nodes) if (CurbInLanesOf(map, trims, m, ring, g0, g1, origin)) return true; return false; }   // (MEDIANS-1222) a divided road's junction: every member's arms
            return CurbInLanesOf(map, trims, node, ring, g0, g1, origin);
        }
        static bool CurbInLanesOf(CityMap map, Trims trims, int node, List<FanCorner> ring, int g0, int g1, Vector3 origin)
        {
            int nR = ring.Count;
            foreach (int ai in map.nodeEdges[node])
            {
                var arm = map.edges[ai];
                if (arm.a == arm.b) continue;
                float trim = trims.TrimAt(arm, node);
                if (trim < LaneStepM) continue;
                bool atA = arm.a == node;
                for (float d = 0f; d < trim + 1e-3f; d += LaneStepM)   // metres in from the node
                {
                    float s = Mathf.Clamp(atA ? d : arm.length - d, 0f, arm.length);
                    var p = arm.PointAt(s);
                    var right = LineModel.SectionLeft(arm, s);
                    LineModel.Extents(arm, s, out float eMinus, out float ePlus);
                    for (int j = g0; j != g1; j = (j + 1) % nR)
                    {
                        int jn = (j + 1) % nR;
                        var a = new Vector2(ring[j].pos.x + origin.x, ring[j].pos.z + origin.z);
                        var ch = new Vector2(ring[jn].pos.x + origin.x, ring[jn].pos.z + origin.z) - a;
                        float den = right.x * ch.y - right.y * ch.x;
                        if (Mathf.Abs(den) < 1e-6f) continue;   // the chord runs along this cross-line
                        var w = a - p;
                        float u = (w.x * right.y - w.y * right.x) / den;   // along the chord
                        if (u < 0f || u > 1f) continue;
                        float lat = (w.x * ch.y - w.y * ch.x) / den;       // along the cross-line
                        if (lat > -eMinus + WalkPadM && lat < ePlus - WalkPadM) { if (KrTrace != null) krLane = string.Format(System.Globalization.CultureInfo.InvariantCulture, "(e{0} {1:0.0} in from the node, {2:0.00} into it)", ai, d, lat < 0f ? lat + eMinus : ePlus - lat); return true; }
                    }
                }
            }
            return false;
        }

        static int MidArc(List<FanCorner> ring, int g0, int g1)
        {
            int nR = ring.Count, cnt = (g1 - g0 + nR) % nR;
            return cnt >= 2 ? (g0 + cnt / 2) % nR : -1;
        }

        /// <summary>Nothing paved between a and b at walk height.</summary>
        static bool CornerClear(CityMap map, Trims trims, Vector2 a, Vector2 b, float y)
        {
            var d = b - a; float len = d.magnitude;
            if (len < 0.05f) return true;
            GatherNear(map, a, b, 1f);
            ClearRun(map, trims, a, d / len, y, len, out float otherY);
            return float.IsNaN(otherY);
        }

        /// <summary>The outward unit at ring corner j of a corner group: the
        /// arms' own at its two ends, the chords' bisector on the arc.</summary>
        static Vector2 GroupOut(List<FanCorner> ring, in CornerWalk cw, int j)
        {
            if (j == cw.g0) return cw.n0;
            if (j == cw.g1) return cw.n1;
            int nR = ring.Count;
            if (cw.oj != null) return cw.oj[(j - cw.g0 + nR) % nR];
            var a = ring[(j + nR - 1) % nR].pos; var k = ring[j].pos; var b = ring[(j + 1) % nR].pos;
            Vector2 c0 = new Vector2(k.x - a.x, k.z - a.z), c1 = new Vector2(b.x - k.x, b.z - k.z);
            // the perimeter runs anticlockwise: outward is each chord's right
            Vector2 m0 = c0.sqrMagnitude > 1e-6f ? new Vector2(c0.y, -c0.x).normalized : Vector2.zero;
            Vector2 m1 = c1.sqrMagnitude > 1e-6f ? new Vector2(c1.y, -c1.x).normalized : Vector2.zero;
            var m = m0 + m1;
            return m.sqrMagnitude > 1e-6f ? m.normalized : (cw.n0 + cw.n1).normalized;
        }

        /// <summary>The walk width at ring corner j: the ends' widths, eased along the group.</summary>
        static float GroupW(List<FanCorner> ring, in CornerWalk cw, int j)
        {
            int nR = ring.Count, cnt = (cw.g1 - cw.g0 + nR) % nR;
            if (cw.wj != null) return cw.wj[(j - cw.g0 + nR) % nR];
            if (cnt <= 0) return cw.w0;
            float t = (float)((j - cw.g0 + nR) % nR) / cnt;
            return Mathf.Lerp(cw.w0, cw.w1, t);
        }

        /// <summary>A strip of walk round the ring keeps its own direction
        /// all the way (no offset chord turns back on itself).</summary>
        static bool RingStripFits(List<FanCorner> ring, in CornerWalk cw, Vector3 origin)
        {
            if (cw.rg != null) return true;   // (MEDIANS-1222: KrCorner's strip never turns on itself)
            int nR = ring.Count;
            for (int j = cw.g0; j != cw.g1; j = (j + 1) % nR)
            {
                int jn = (j + 1) % nR;
                var a = ring[j].pos; var b = ring[jn].pos;
                var oa = GroupOut(ring, cw, j) * GroupW(ring, cw, j);
                var ob = GroupOut(ring, cw, jn) * GroupW(ring, cw, jn);
                var ch = new Vector2(b.x - a.x, b.z - a.z);
                var och = ch + ob - oa;
                if (Vector2.Dot(ch, och) <= 0.05f * ch.sqrMagnitude) return false;
            }
            return true;
        }

        // ------------------------------------------------------------------
        //  Drawing
        // ------------------------------------------------------------------
        static readonly Vector3[] walkProfA = new Vector3[4], walkProfB = new Vector3[4];

        /// <summary>A walk's cross-section at a drawn edge point (tile-local,
        /// at tarmac height): the curb's foot an inch under the edge, the
        /// face's top, the nose, the back of the walk. Collapsed onto the
        /// foot where the width is 0 (a ramp's end).</summary>
        static void WalkProfile(Vector3 e, Vector2 outw, float w, Vector3[] p, float curb = 1f, float roll = 0f)
        {
            // (curbs2, 11-11) roll is the rolled share: 0 the vertical curb, 1 the rolled (CityMeshes.Curbs2)
            if (Curbs2On) { Cs2Profile(e, outw, w, p, curb, roll); return; }
            float yFoot = e.y - RoadsideRules.EdgeDropM;
            if (w <= 0f) { p[0] = p[1] = p[2] = p[3] = new Vector3(e.x, yFoot, e.z); return; }
            var o = new Vector3(outw.x, 0f, outw.y);
            // (launch 7) the rolled curb (CurbCutWings' note): the face and nose further out
            roll *= Mathf.Clamp01(w / WalkMinM);
            float faceOut = Mathf.Lerp(CurbFaceOut, WalkRollFaceOut, roll), noseOut = Mathf.Lerp(CurbNoseOut, WalkRollNoseOut, roll);
            p[0] = new Vector3(e.x, yFoot, e.z);
            p[1] = e + o * faceOut; p[1].y = e.y + Mathf.Max(CurbFaceH * curb, -0.5f * RoadsideRules.EdgeDropM);
            p[2] = e + o * noseOut; p[2].y = e.y + CurbH * curb;
            p[3] = e + o * w; p[3].y = e.y + CurbH * curb + WalkCrossFall * (w - CurbNoseOut);
        }

        /// <summary>A curb cut's lip over the gutter (a driveway or a lot
        /// entrance's apron): 2 cm of the 15.</summary>
        const float CurbCutShare = 0.15f;
        /// <summary>How finely a walk span is read for curb cuts.</summary>
        const float CurbCutStepM = 1.0f;
        static readonly List<float> cutT = new List<float>(64);
        static readonly List<float> cutC = new List<float>(64);
        /// <summary>(curbs 3) Beside cutT / cutC: the backing's share at each read - 0 on a driveway's or lot's
        /// apron an UNCUT roll curb crosses (the plain verge there: the apron's concrete from the curb's back
        /// down to the driveway, as before the curb), easing to 1 over Cs3ApronEaseM. 1 everywhere on a cut curb.</summary>
        static readonly List<float> cutA = new List<float>(64);
        const float Cs3ApronEaseM = 3.0f;

        // ------------------------------------------------------------------
        //  CURB CUT WINGS (launch spots 7, 2026-11-05). A deliberate 50 km/h
        //  clip 2 m onto the outer walk lifted a wheel for 0.12-0.57 s at
        //  Beatties Ford SB, N Wendover, E Woodlawn and Tyvola Road, while
        //  the same clip onto the curbed median (CurbMedianProfile: the same
        //  foot, face and nose) lifted none. The curb was not the cause: the
        //  wheel climbed it in 3 m without leaving the ground. The cause was
        //  the CURB CUTS: at every driveway and lot apron the whole walk
        //  section (curb and slab) dropped from 15 cm to the 2 cm lip within
        //  one 1 m read (CurbCutStepM), a 13 cm step down at 13%+ and back
        //  up at the far side - every driveway a pothole for a wheel on the
        //  walk (the profiles under the wheel: 15 -> 3 cm within 0.4-0.8 m,
        //  the wheel off over each). The cut now keeps its 2 cm lip across
        //  the apron (a car turning in still meets 2 cm, and the walk's back
        //  still meets the driveway behind it) and eases back to the full
        //  curb over CurbCutWingM outside it: a smoothstep, under 4% (3 m,
        //  under 7%, still lifted a wheel at 50 km/h on E Woodlawn, where a
        //  cut follows the mount within 2 m). Read every half metre and past
        //  the span's ends, so a cut near a span's end still gets its wing
        //  in this span. A walk's RAMP END (its width to 0 at a junction
        //  mouth) rose from the foot to 15 cm within one section span, a 10%
        //  climb in 1.5-2 m (Beatties Ford SB past Mill Road): it eases in
        //  over the same wing. And the walk's curb along a street is ROLLED
        //  (a mountable curb: the same 15 cm, its dark face over 22 cm, the
        //  nose 40 cm out, not 10 and 25): a wheel stepping off it at a
        //  shallow angle dropped 13 cm across 10 cm, faster than it could
        //  follow (Beatties Ford SB, off the walk 4 m after climbing on past
        //  Mill Road). It eases back to the steep curb over the 8 m before a
        //  junction (WalkBackEndEase), where the corner's curb return meets
        //  it, and below a walk 1.2 m wide (a ramp end). The curbed median
        //  (CurbMedianProfile) keeps its own curb. PSX_CITY_CURBWINGS=0:
        //  all three as before.
        // ------------------------------------------------------------------
        public static bool CurbWingsOn = System.Environment.GetEnvironmentVariable("PSX_CITY_CURBWINGS") != "0";
        /// <summary>A cut's wing: lip to full curb along the walk, outside the apron.</summary>
        const float CurbCutWingM = 5.0f;
        /// <summary>(ROADSALL-63) With the surveyed drives (one every 8 m on a street of small lots) a 5 m wing leaves no kerb between two of
        /// them. On the small streets a dropped kerb then comes back up over this much on each side. The big streets (class 2 and up: where a car
        /// rides up on the walk at speed: all of launch spots 7) keep the 5 m, and so does a walk's ramp end.</summary>
        const float SurveyCutWingM = 2.5f; static float cutWingNow = CurbCutWingM;
        static float CutWingOf(CityMap map, int edge) => map.surveyLotsFrom >= 0 && edge >= 0 && edge < map.edges.Length && map.edges[edge].cls <= 1 ? SurveyCutWingM : CurbCutWingM;
        /// <summary>The walk's ROLLED curb along a street (not at a corner): the 11 cm
        /// face over 22 cm, the nose at 15 cm 40 cm out (the steep one: 10 and 25 cm).</summary>
        const float WalkRollFaceOut = 0.22f, WalkRollNoseOut = 0.40f;
        /// <summary>How finely a walk span (and its wings past the ends) is read for cuts.</summary>
        const float CurbWingStepM = 0.5f;
        static readonly List<float> wingCutU = new List<float>(64); static readonly List<float> wingCutW = new List<float>(32);   // (ROADSALL-63) and each cut's own wing
        /// <summary>(ROADSALL-63) Is the plan point on the mouth of a surveyed CAR PARK? Beside it the curb comes up over LotEntTaperM, as beside every lot entrance today.</summary>
        static bool SurveyLotMouthAt(CityMap map, float x, float z)
        {
            if (map.surveyLotsFrom < 0 || svMouths == null) return false; var q = new Vector2(x, z);
            foreach (var d in tileDrives)
            {
                if (d.owner >= 0 || q.x < d.min.x || q.x > d.max.x || q.y < d.min.y || q.y > d.max.y) continue; int i = (int)(-1 - d.owner);
                if (i < svMouths.Length && map.lots[svMouths[i].poly].survey == 1 && (CityHouses.InConvex(d.quad, q, 0f) || CityHouses.InConvex(d.flare, q, 0f))) return true;
            }
            return false;
        }
        /// <summary>The walk's ramp ends (a section of width 0 beside one with a walk)
        /// within a wing of the span, as metres from its start (EmitWalkSpan fills it).</summary>
        static readonly List<float> wingRampU = new List<float>(8);

        /// <summary>Fills cutT/cutC for a walk span (steps + 1 samples): the
        /// curb's share at each, the lip on an apron, easing to 1 over the
        /// wing off it. True where any sample is cut.</summary>
        static bool CurbCutWings(CityMap map, Vector3 o, Vector3 eA, Vector3 eB, Vector2 outA, Vector2 outB, float wA, float wB, float len, int steps)
        {
            wingCutU.Clear(); wingCutW.Clear();
            float wMax = Mathf.Max(wA, wB);
            if (len < 1e-3f) { cutT.Add(0f); cutC.Add(1f); cutA.Add(1f); cutT.Add(1f); cutC.Add(1f); cutA.Add(1f); return false; }
            // the aprons along the span and a wing past either end (the line extended)
            bool CutAt(float u)
            {
                float t = u / len, tc = Mathf.Clamp01(t);
                float w = t < 0f || t > 1f ? wMax : Mathf.Lerp(wA, wB, tc);
                if (w <= 0f) return false;
                var ou = Vector2.Lerp(outA, outB, tc).normalized;
                var ep = Vector3.LerpUnclamped(eA, eB, t);
                if (wsNow) w = 2f * WsProbe(w);   // (a planting strip: asked for at the curb)
                float ax = ep.x + o.x + ou.x * w * 0.5f, az = ep.z + o.z + ou.y * w * 0.5f;
                return ApronAt(map, ax, az) || (CurbOpeningAt != null && CurbOpeningAt(map, ax, az));
            }
            float WingAt(float u)
            {
                float t = u / len, tc = Mathf.Clamp01(t), w = t < 0f || t > 1f ? wMax : Mathf.Lerp(wA, wB, tc); var ou = Vector2.Lerp(outA, outB, tc).normalized; var ep = Vector3.LerpUnclamped(eA, eB, t); if (wsNow) w = 2f * WsProbe(w);
                return SurveyLotMouthAt(map, ep.x + o.x + ou.x * w * 0.5f, ep.z + o.z + ou.y * w * 0.5f) ? Mathf.Max(0.1f, LotEntTaperM) : cutWingNow;
            }
            // wingCutU: the apron's intervals along the span [u0, u1], their
            // ends found to 6 cm (both spans either side of a joint find the
            // same ends, so the walk meets itself there)
            bool lapHere = SeamLapOn && CityParts.Here(new Vector2(eA.x + o.x, eA.z + o.z)); int n = Mathf.CeilToInt((len + 2f * CurbCutWingM) / CurbWingStepM);
            float pitch = (len + 2f * CurbCutWingM) / n, uPrev = -CurbCutWingM;
            bool prev = CutAt(uPrev), open = prev;
            if (open) { wingCutU.Add(float.NegativeInfinity); wingCutW.Add(WingAt(uPrev)); }
            for (int k = 1; k <= n; k++)
            {
                float u = -CurbCutWingM + k * pitch;
                bool cut = CutAt(u);
                if (cut != prev)
                {
                    float lo = uPrev, hi = u;
                    for (int b = lapHere ? 8 : 3; b > 0; b--) { float mid = 0.5f * (lo + hi); if (CutAt(mid) == prev) lo = mid; else hi = mid; }   // (GROUND 145: to 2 mm, or the two lengths meet with a hair's step)
                    wingCutU.Add(0.5f * (lo + hi)); if (cut) wingCutW.Add(WingAt(u));
                    open = cut;
                }
                // (GROUND 145) an opening beside a car park's mouth is one cut: read at its first half metre alone, one length of walk took the 5 m wing and the next the mouth's
                // short one, and the walk stood 4 in higher on one side of the joint. The shortest wing of the whole cut counts, for every length that sees it.
                if (lapHere && cut && wingCutW.Count > 0) wingCutW[wingCutW.Count - 1] = Mathf.Min(wingCutW[wingCutW.Count - 1], WingAt(u));
                prev = cut; uPrev = u;
            }
            if (open) wingCutU.Add(float.PositiveInfinity);
            // (GROUND 145) a cut that goes on past what is read here is followed to its end for its wing, or the next length of walk knows a shorter one
            if (lapHere && wingCutU.Count > 0)
            {
                const float More = 12f;
                if (float.IsNegativeInfinity(wingCutU[0])) for (float u = -CurbCutWingM - CurbWingStepM; u > -CurbCutWingM - More && CutAt(u); u -= CurbWingStepM) wingCutW[0] = Mathf.Min(wingCutW[0], WingAt(u));
                if (open) for (float u = len + CurbCutWingM + CurbWingStepM; u < len + CurbCutWingM + More && CutAt(u); u += CurbWingStepM) wingCutW[wingCutW.Count - 1] = Mathf.Min(wingCutW[wingCutW.Count - 1], WingAt(u));
            }
            if (wingCutU.Count == 0 && wingRampU.Count == 0) { for (int j = 0; j <= steps; j++) { cutT.Add((float)j / steps); cutC.Add(1f); cutA.Add(1f); } return false; }
            bool any = false;
            for (int j = 0; j <= steps; j++)
            {
                float t = (float)j / steps, u = t * len, d = float.MaxValue, dA = float.MaxValue, dR = float.MaxValue;
                for (int q = 0; q + 1 < wingCutU.Count; q += 2)
                {
                    float u0 = wingCutU[q], u1 = wingCutU[q + 1];
                    float dd = u < u0 ? u0 - u : u > u1 ? u - u1 : 0f;
                    // (curbs 3) a roll curb is not cut at an apron (a car drives over it): only its backing gives way there
                    if (cs3NoCutNow) dA = Mathf.Min(dA, dd); else d = Mathf.Min(d, map.surveyLotsFrom < 0 ? dd : dd / wingCutW[q >> 1]);   // (with the surveyed lots: in wings, not metres)
                }
                // a walk's ramp end (its width to 0, at a junction mouth) eases in the same way
                foreach (float ru in wingRampU) dR = Mathf.Min(dR, Mathf.Abs(ru - u));
                if (map.surveyLotsFrom < 0) { d = Mathf.Min(d, dR); dR = float.MaxValue; }
                float c = d == float.MaxValue ? 1f : Mathf.Lerp(CurbCutShare, 1f, LineModel.Smooth(map.surveyLotsFrom < 0 ? d / CurbCutWingM : d));
                if (dR != float.MaxValue) c = Mathf.Min(c, Mathf.Lerp(CurbCutShare, 1f, LineModel.Smooth(dR / CurbCutWingM)));
                // a ramp end's zero width keeps the full share (it is collapsed onto the foot)
                if (Mathf.Lerp(wA, wB, t) <= 0f) c = 1f;
                float ak = dA == float.MaxValue ? 1f : LineModel.Smooth(dA / Cs3ApronEaseM);
                any |= c < 0.999f || ak < 0.999f;
                cutT.Add(t); cutC.Add(c); cutA.Add(ak);
            }
            if (any) System.Threading.Interlocked.Increment(ref CurbWingSpans);
            // keep only the reads the curve needs (within 2% of the share, 3 mm of
            // the curb, of a straight line between kept ones): read every half metre
            // and laid every half metre, the wings added a quarter to the walk tiles'
            // ground triangles
            if (any && cutT.Count > 2)
            {
                int n2 = cutT.Count, a = 0;
                wingKeep.Clear(); wingKeep.Add(0);
                while (a < n2 - 1)
                {
                    int b = a + 1;
                    for (; b + 1 < n2; b++)
                    {
                        bool fits = true;
                        for (int k = a + 1; k <= b && fits; k++)
                        {
                            float u = (cutT[k] - cutT[a]) / (cutT[b + 1] - cutT[a]);
                            fits = Mathf.Abs(cutC[k] - Mathf.Lerp(cutC[a], cutC[b + 1], u)) <= CurbWingTol
                                && Mathf.Abs(cutA[k] - Mathf.Lerp(cutA[a], cutA[b + 1], u)) <= 2.5f * CurbWingTol;
                        }
                        if (!fits) break;
                    }
                    wingKeep.Add(b); a = b;
                }
                for (int k = 0; k < wingKeep.Count; k++) { cutT[k] = cutT[wingKeep[k]]; cutC[k] = cutC[wingKeep[k]]; cutA[k] = cutA[wingKeep[k]]; }
                cutT.RemoveRange(wingKeep.Count, n2 - wingKeep.Count); cutC.RemoveRange(wingKeep.Count, n2 - wingKeep.Count); cutA.RemoveRange(wingKeep.Count, n2 - wingKeep.Count);
            }
            return any;
        }
        const float CurbWingTol = 0.02f;

        // (GROUND 145, with PSX_CITY_SEAMLAP) two lengths of walk that meet beside a driveway each find its cut along their own line, and where the curb bends the two
        // lines part by an inch: the curb's height then differed by a sixteenth across the whole walk, and the ground under it showed through as a row of dots
        // (South Boulevard north of Magnolia). The first length's height at the joint holds for the second.
        static readonly Dictionary<(int, int, float), float> jointC = new Dictionary<(int, int, float), float>(1024);
        public static int JointEven, JointApart;
        static void JointShare(int edge, int side, float s, float w, int j)
        {
            if (w <= 0f) return; if (!jointC.TryGetValue((edge, side, s), out float c)) { jointC[(edge, side, s)] = cutC[j]; return; }
            float d = Mathf.Abs(c - cutC[j]); if (d > 0.12f) { JointApart++; return; } if (d > 1e-5f) { JointEven++; cutC[j] = c; }
        }
        static readonly List<int> wingKeep = new List<int>(64);
        /// <summary>Walk spans laid with a cut and its wings (tile builds, repeats counted).</summary>
        public static int CurbWingSpans;

        static readonly float[] walkBandV = { 0f, CurbFaceOut / WalkTexM, CurbNoseOut / WalkTexM };

        /// <summary>The curb and the walk between two cross-sections, U along
        /// (<paramref name="uA"/>, <paramref name="uB"/>: metres / WalkTexM),
        /// V across from the curb's foot.</summary>
        static void LayWalk(Bucket bk, Vector3[] pa, Vector3[] pb, float wA, float wB, float uA, float uB)
        {
            for (int q = 0; q < 3; q++)
            {
                float vA0 = walkBandV[q], vB0 = walkBandV[q];
                float vA1 = q < 2 ? walkBandV[q + 1] : wA / WalkTexM, vB1 = q < 2 ? walkBandV[q + 1] : wB / WalkTexM;
                if (Curbs2On)
                {
                    // (curbs2) V across by the profile's own lengths: the face and nose keep the slab's texel size
                    vA0 = BandV(pa, q); vA1 = q < 2 ? BandV(pa, q + 1) : BandV(pa, 2) + Mathf.Max(0f, wA - Flat(pa[2] - pa[0])) / WalkTexM;
                    vB0 = BandV(pb, q); vB1 = q < 2 ? BandV(pb, q + 1) : BandV(pb, 2) + Mathf.Max(0f, wB - Flat(pb[2] - pb[0])) / WalkTexM;
                }
                if (q == 2 && !walkPaverNow) { vA0 -= wsTexA / WalkTexM; vA1 -= wsTexA / WalkTexM; vB0 -= wsTexB / WalkTexM; vB1 -= wsTexB / WalkTexM; }   // (12-26) a planting strip: the slab's joints lie from the walk's own edge
                if (wA <= 0f) { vA0 = vA1 = 0f; }
                if (wB <= 0f) { vB0 = vB1 = 0f; }
                // the curbs pass (11-05): the face in the slab's joint texels, darker
                if (q == 0 && CurbFaceDarkOn && !Curbs2On) CurbFaceQuad(bk, pa[0], pa[1], pb[1], pb[0], uA, uB);
                else if (q == 2 && walkPaverNow)
                // (street dress) Tryon and Trade: the slab behind the curb is brick pavers
                PaverBucket.Up(pa[q], pa[q + 1], pb[q + 1], pb[q],
                      new Vector2(uA, vA0) * PaverUV, new Vector2(uA, vA1) * PaverUV, new Vector2(uB, vB1) * PaverUV, new Vector2(uB, vB0) * PaverUV);
                else
                bk.Up(pa[q], pa[q + 1], pb[q + 1], pb[q],
                      new Vector2(uA, vA0), new Vector2(uA, vA1), new Vector2(uB, vB1), new Vector2(uB, vB0));
                LogWalkQuad(" walk band" + q, pa[q], pa[q + 1], pb[q + 1], pb[q]);
            }
            if (Curbs2On && wA > 0f && wB > 0f) Cs2RenderFace(pa, pb, uA, uB);   // (curbs2) the plumb curb drawn over the chamfer
        }

        static float Flat(Vector3 d) => new Vector2(d.x, d.z).magnitude;
        /// <summary>(curbs2) V at profile point k: metres along the profile from the foot / WalkTexM.</summary>
        static float BandV(Vector3[] p, int k)
        {
            float v = 0f;
            for (int j = 1; j <= k && j < 3; j++) v += Vector3.Distance(p[j - 1], p[j]);
            return v / WalkTexM;
        }

        /// <summary>The probes' record of a walk quad (groundLog, world space).</summary>
        static void LogWalkQuad(string what, Vector3 a, Vector3 b, Vector3 c, Vector3 d)
        {
            if (groundLog == null) return;
            var o = tileOrigin;
            groundLog.Add((groundTag + what, a + o, b + o, c + o));
            groundLog.Add((groundTag + what, a + o, c + o, d + o));
        }

        /// <summary>The back of a walk as a verge's start: EmitStrip lays a
        /// verge from an inch under the point it is given, so the point is
        /// the walk's back an inch up. Width 0: the drawn edge itself.</summary>
        static Vector3 WalkBack(Vector3 e, Vector2 outw, float w, float curb = 1f, float roll = 0f)
        {
            if (Curbs2On) return Cs2Back(e, outw, w, curb, roll);
            if (w <= 0f) return e;
            var b = e + new Vector3(outw.x, 0f, outw.y) * w;
            b.y = e.y + CurbH * curb + WalkCrossFall * (w - CurbNoseOut) + RoadsideRules.EdgeDropM;
            return b;
        }

        static Bucket WalkBucket => buckets[(int)Slot.Sidewalk];

        // ------------------------------------------------------------------
        //  THE REFUGE ISLAND'S KERB (the medians pass round 3). Round 2 drew
        //  the slim islands as flush grass a car drove straight across; the
        //  real ones on Beatties Ford are raised, kerbed, with a rounded nose.
        //  On a profiled carriageway's island side each span lays the walk's
        //  own curb (foot an inch under the edge, the 11 cm face, the rounded
        //  top to CurbH: the Sidewalk slot, so the ground collider carries it
        //  like every other curb) and the island's top from the curb to the
        //  axis, where the other carriageway's half meets it - grass, or
        //  concrete on the concrete-topped medians. The width is the drawn
        //  inner edge's distance from the axis, so the kerb follows the nose:
        //  it stays at full height while the top narrows to nothing at the
        //  tip, a vertical face wrapping the end. PSX_CITY_REFUGE=0: none.
        // ------------------------------------------------------------------
        public static int IslandKerbSpans; public static float IslandKerbM;
        static readonly Vector3[] islProfA = new Vector3[4], islProfB = new Vector3[4];

        static void IslandProfile(Vector3 e, Vector2 outw, float w, Vector3[] p, float hm = 1f)
        {
            var o = new Vector3(outw.x, 0f, outw.y);
            float face = Mathf.Min(CurbFaceOut, 0.4f * w), nose = Mathf.Min(CurbNoseOut, 0.8f * w);
            // the tip: the kerb rises over its first 25 cm of width, so a section
            // where the island has not begun (the node) lies flat on the road
            // (the drive audit's lane probes met a 15 cm sliver on the axis there).
            // Round 4: hm, the end ramps (a fan end, a flush tip) on top
            float hf = Mathf.Clamp01(w / 0.25f) * Mathf.Clamp01(hm);
            p[0] = new Vector3(e.x, e.y - RoadsideRules.EdgeDropM, e.z);
            p[1] = e + o * face; p[1].y = e.y + CurbFaceH * hf;
            p[2] = e + o * nose; p[2].y = e.y + CurbH * hf;
            p[3] = e + o * w; p[3].y = e.y + CurbH * hf;
        }

        // Round 4 (review r3 risks): THE KERB'S ENDS. Where a carriageway's
        // end at its split node is cut back by a junction fan further than the
        // island's tip, the kerb began already wide - an open 15 cm end facing
        // traffic; it now ramps up from the road over KerbEndRampM from the
        // drawn end. At a nose whose centre lane could not be hatched
        // (CityMeshes.NoseFlushTip) the tip stays flush: the kerb rises only
        // over the KerbFlushTipM past the tip, so no lane runs into it unmarked.
        public const float KerbEndRampM = 1.5f, KerbFlushTipM = 4f;
        public static int KerbFanEnds, KerbFlushTips;
        /// <summary>Round 5 (review r4 #6): the highest kerb top at a fan end's drawn end section (goal 0: it ramps from the road).</summary>
        public static float KerbFanEndMaxH;

        static bool IslandKerbSpan(CityMap map, Trims trims, TileMeshes tm, CityMap.Edge e, int side, Vector3 eA, Vector3 eB, Vector2 outA, Vector2 outB, float sA, float sB)
        {
            var r = LineModel.RefugeOf(e.index);
            if (r == null || RefugeInnerSide(e) != side) return false;
            // round 5 (review r4 #1): a flush painted median has no kerb and no
            // raised fill - the side's ordinary flat strip floors any gap (the
            // Statesville strip stood on the partner's lane). The gate also
            // refuses any kerbed pair whose inner edge crosses the axis.
            if (r.half <= 0f) return false;
            EnsureMarks(map, trims);
            var o = tm.origin;
            // the drawn end at a refuge node, when a fan cuts it back past the tip
            float tA = (e.a == r.node || e.a == r.far) ? trims.TrimAt(e, e.a) : 0f, tB = (e.b == r.node || e.b == r.far) ? trims.TrimAt(e, e.b) : 0f;
            bool fanA = tA > LineModel.RefugeTipM + 0.05f, fanB = tB > LineModel.RefugeTipM + 0.05f;
            // which axis end is a flush tip (r.node at u 0, r.far at axLen)
            bool flushS = NoseFlushTip.Contains(r.node), flushE = NoseFlushTip.Contains(r.far);
            float W(Vector3 p, float s, out float hm)
            {
                r.Local(new Vector2(p.x + o.x, p.z + o.z), out float u, out float lat);
                hm = 1f;
                if (fanA) hm = Mathf.Min(hm, LineModel.Smooth((s - tA) / KerbEndRampM));
                if (fanB) hm = Mathf.Min(hm, LineModel.Smooth((e.length - tB - s) / KerbEndRampM));
                if (flushS) hm = Mathf.Min(hm, LineModel.Smooth((u - r.x0s) / KerbFlushTipM));
                if (flushE) hm = Mathf.Min(hm, LineModel.Smooth((r.axLen - r.x0e - u) / KerbFlushTipM));
                // past the tips there is no island (the two pavements meet on the axis)
                if (u < r.x0s - 0.05f || u > r.axLen - r.x0e + 0.05f) return 0f;
                return Mathf.Max(0f, lat);
            }
            float wA = W(eA, sA, out float hA), wB = W(eB, sB, out float hB);
            if (wA < 0.02f && wB < 0.02f) return false;
            if ((fanA && sA <= tA + 0.05f) || (fanB && sB >= e.length - tB - 0.05f))
            {
                KerbFanEnds++;
                if (fanA && sA <= tA + 0.05f) KerbFanEndMaxH = Mathf.Max(KerbFanEndMaxH, CurbH * Mathf.Clamp01(wA / 0.25f) * Mathf.Clamp01(hA));
                if (fanB && sB >= e.length - tB - 0.05f) KerbFanEndMaxH = Mathf.Max(KerbFanEndMaxH, CurbH * Mathf.Clamp01(wB / 0.25f) * Mathf.Clamp01(hB));
            }
            IslandProfile(eA, outA, wA, islProfA, hA);
            IslandProfile(eB, outB, wB, islProfB, hB);
            float uA = sA / WalkTexM, uB = sB / WalkTexM;
            // the curb: face and rounded top, the walk's texels
            for (int q = 0; q < 2; q++)
                if (q == 0 && CurbFaceDarkOn) CurbFaceQuad(WalkBucket, islProfA[0], islProfA[1], islProfB[1], islProfB[0], uA, uB);   // (curbs 11-05) the dark face
                else
                WalkBucket.Up(islProfA[q], islProfA[q + 1], islProfB[q + 1], islProfB[q],
                              new Vector2(uA, walkBandV[q]), new Vector2(uA, walkBandV[q + 1]), new Vector2(uB, walkBandV[q + 1]), new Vector2(uB, walkBandV[q]));
            // the top to the axis
            bool conc = MedianSurfaceOf(map, e, side) == 2;
            Vector3 a = islProfA[2], b = islProfA[3], c = islProfB[3], d = islProfB[2];
            if (!conc && RefugeDressOn)
            {
                // (the arterials pass) the median dress on a refuge island: concrete where it is
                // narrow and for the pocket's length from each tip, a bed between, grass where wide
                r.Local(new Vector2(eA.x + o.x, eA.z + o.z), out float ua, out _);
                r.Local(new Vector2(eB.x + o.x, eB.z + o.z), out float ub, out _);
                float dTip = Mathf.Min(Mathf.Min(ua, ub) - r.x0s, r.axLen - r.x0e - Mathf.Max(ua, ub));
                int top = 2f * Mathf.Min(wA, wB) < MedianConcreteMaxW || dTip < MedianPocketM ? MedianTopConcrete
                        : 2f * Mathf.Max(wA, wB) < MedianBedMaxW ? MedianTopBed : MedianTopGrass;
                MedianTopBucket(top).Up(a, b, c, d, MedianTopUV(top, a.x + o.x, a.z + o.z), MedianTopUV(top, b.x + o.x, b.z + o.z),
                                        MedianTopUV(top, c.x + o.x, c.z + o.z), MedianTopUV(top, d.x + o.x, d.z + o.z));
                RefugeDressSpans++;
            }
            else
            GroundBucket(conc).Up(a, b, c, d, GroundUV(conc, a.x + o.x, a.z + o.z), GroundUV(conc, b.x + o.x, b.z + o.z),
                                  GroundUV(conc, c.x + o.x, c.z + o.z), GroundUV(conc, d.x + o.x, d.z + o.z));
            IslandKerbSpans++; IslandKerbM += Vector3.Distance(eA, eB);
            return true;
        }

        /// <summary>Span i's side has a walk at both ends (no ramp): its curb hides the inch under the edge.</summary>
        static bool FullWalkSpan(CityMap.Edge e, int i, int side) =>
            walkEdgeNow == e.index && i >= 1 && i < sections.Count && WalkArr(side)[i - 1] > 0f && WalkArr(side)[i] > 0f;

        /// <summary>
        /// EmitSide's plain-verge span with a walk at either end: the curb and
        /// walk, then the verge from the walk's back. False where the span
        /// has no walk (the verge as before).
        /// </summary>
        static bool EmitWalkSpan(CityMap map, Trims trims, TileMeshes tm, CityMap.Edge e, int i, int side,
                                 Vector3 eA, Vector3 eB, Vector2 outA, Vector2 outB, float sA, float sB, StripShape verge)
        {
            // (street dress) a dressed Uptown street's slab is brick pavers
            walkPaverNow = StreetDressOn && StreetDressOf(map, e) == DressMain;
            cs2Granite = StreetDressOn && Cs2GraniteDress(StreetDressOf(map, e));   // (curbs2) Uptown's grey granite curb
            bool laid; bool swv = SurveyWalkEnter();   // (truth-1220) the walk builder alone reads PSX_CITY_SURVEYWALKS
            try { laid = EmitWalkSpanCore(map, trims, tm, e, i, side, eA, eB, outA, outB, sA, sB, verge); } finally { SurveyWalkExit(swv); }
            walkPaverNow = false;
            return laid;
        }

        static bool EmitWalkSpanCore(CityMap map, Trims trims, TileMeshes tm, CityMap.Edge e, int i, int side,
                                 Vector3 eA, Vector3 eB, Vector2 outA, Vector2 outB, float sA, float sB, StripShape verge)
        {
            if (walkEdgeNow != e.index || i < 1 || i >= sections.Count) return false;
            var arr = WalkArr(side);
            float wA = arr[i - 1], wB = arr[i];
            if (wkTell.Count > 0) WkWhy(e, sA, side, $"span to {sB:0.0} m, walk {wA:0.00} to {wB:0.00} m wide, edge {eA.x + tm.origin.x:0.0},{eA.z + tm.origin.z:0.0} to {eB.x + tm.origin.x:0.0},{eB.z + tm.origin.z:0.0}");
            if (wA <= 0f && wB <= 0f) return false;
            SurveySquareEnds(ref wA, ref wB);   // (truth-1220) a walk meets the curb alone square, not in a tapered pad
            {
                // Five Points round 3: the walk ends square where a branch leaves
                // (or joins) this side, not in a ramp across the branch's start
                int si = side < 0 ? 0 : 1;
                float s0 = sections[i - 1].s, s1 = sections[i].s, tLo = 0f, tHi = 1f;
                if (s1 - s0 > 0.02f)
                {
                    if (wA > 0f && walkStopHi[si] > s0 + 0.01f && walkStopHi[si] < s1 - 0.01f) { tHi = (walkStopHi[si] - s0) / (s1 - s0); wB = wA; }
                    if (wB > 0f && walkStopLo[si] > s0 + 0.01f && walkStopLo[si] < s1 - 0.01f) { tLo = (walkStopLo[si] - s0) / (s1 - s0); wA = wB; }
                }
                if (tLo > 0f || tHi < 1f)
                {
                    Vector3 a0 = eA, b0 = eB; Vector2 oa0 = outA, ob0 = outB; float ua = sA, ub = sB;
                    eA = Vector3.Lerp(a0, b0, tLo); eB = Vector3.Lerp(a0, b0, tHi);
                    outA = Vector2.Lerp(oa0, ob0, tLo).normalized; outB = Vector2.Lerp(oa0, ob0, tHi).normalized;
                    sA = Mathf.Lerp(ua, ub, tLo); sB = Mathf.Lerp(ua, ub, tHi);
                    WalkStats.branchStops++;
                }
            }
            WsSpan(i, side, wA, wB, out float stA, out float stB); bool strip = stA > 0f || stB > 0f;   // (12-26) the planting strip (CityMeshes.WalkStrip.cs)
            float len = Vector2.Distance(new Vector2(eA.x, eA.z), new Vector2(eB.x, eB.z));
            // the curbs pass (11-05): the ground behind the walk is its backing (CityMeshes.WalkBack)
            // (curbs 3) behind a roll curb alone too: the lawn level from the curb's back, then its bank to the land.
            // (The plain verge fell away at 4% from the roll's crest: driven at Bilmark Ave, CityCurbDrive 11-15, square on
            // at 40 km/h every wheel left it for 0.23 s and at 45 deg 80 km/h for 0.15 s, where 11-11's rolled walk gave 0 / 0.02 s.)
            float wMin = Cs3WalkMin(map, e);
            verge.backing = true;
            walkBackEdge = e.index;
            cs3NoCutNow = Cs3NoCut(map, e);
            // CURB CUTS: where the walk crosses a lot entrance's apron or a
            // driveway's (ApronAt), its curb drops to a lip, so a car turns
            // in over 2 cm, not 15; read every metre, eased over one
            cutT.Clear(); cutC.Clear(); cutA.Clear();
            var o = tm.origin;
            int steps = Mathf.Clamp(Mathf.CeilToInt(len / (CurbWingsOn ? CurbWingStepM : CurbCutStepM)), 1, 63);
            bool anyCut = false;
            if (CurbWingsOn)
            {
                // (launch 7) the walk's ramp ends near the span: its curb rose from the foot to
                // 15 cm within one section span (1.5-2 m), a 10% climb a clipping wheel met as a kick
                wingRampU.Clear();
                float sSpan = sB - sA;
                if (Mathf.Abs(sSpan) > 1e-3f)
                    for (int k = 0; k < sections.Count; k++)
                    {
                        if (arr[k] > 0f || !((k > 0 && arr[k - 1] > 0f) || (k + 1 < sections.Count && arr[k + 1] > 0f))) continue;
                        float ru = (sections[k].s - sA) / sSpan * len;
                        if (ru > -CurbCutWingM && ru < len + CurbCutWingM) wingRampU.Add(ru);
                    }
                if (CurbStartOn && Mathf.Abs(sSpan) > 1e-3f)   // (12-30, CityMeshes.CurbStart.cs) and where the next piece of the street has no curb
                    for (int k = 0; k < 2; k++)
                    {
                        int q = k == 0 ? 0 : sections.Count - 1; if (arr[q] <= 0f) continue; float ru = (sections[q].s - sA) / sSpan * len; if (ru <= -CurbCutWingM || ru >= len + CurbCutWingM || !CsJointEnd(map, e, k == 0 ? e.a : e.b, side)) continue; wingRampU.Add(ru); CsCurbEnds++;
                    }
                cutWingNow = CutWingOf(map, e.index);
                wsNow = strip; anyCut = CurbCutWings(map, o, eA, eB, outA, outB, wA, wB, len, steps); wsNow = false;
                if (anyCut && wkTell.Count > 0) WkWhyCut(map, e, sA, side, new Vector2(eA.x + o.x, eA.z + o.z), new Vector2(eB.x + o.x, eB.z + o.z), outA, wA);
            }
            else
            for (int j = 0; j <= steps; j++)
            {
                float t = (float)j / steps;
                float w = Mathf.Lerp(wA, wB, t);
                var ou = Vector2.Lerp(outA, outB, t).normalized;
                var ep = Vector3.Lerp(eA, eB, t);
                bool cut = !cs3NoCutNow && w > 0f && ApronAt(map, ep.x + o.x + ou.x * w * 0.5f, ep.z + o.z + ou.y * w * 0.5f);
                anyCut |= cut;
                cutT.Add(t); cutC.Add(cut ? CurbCutShare : 1f); cutA.Add(1f);
            }
            cs3NoCutNow = false;
            if (!anyCut) { cutT.Clear(); cutC.Clear(); cutA.Clear(); cutT.Add(0f); cutC.Add(1f); cutA.Add(1f); cutT.Add(1f); cutC.Add(1f); cutA.Add(1f); }
            if (SeamLapOn) { if (CityParts.Here(new Vector2(eA.x + o.x, eA.z + o.z))) JointShare(e.index, side, sA, wA, 0); if (CityParts.Here(new Vector2(eB.x + o.x, eB.z + o.z))) JointShare(e.index, side, sB, wB, cutC.Count - 1); }
            if (strip)
            {
                WsPavedEnds(map, trims, e, side, out float pvA, out float pvB); float per = Mathf.Abs(sB - sA) > 1e-3f ? len / (sB - sA) : 0f; bool turned = per < 0f; if (turned) (pvA, pvB) = (pvB, pvA);
                WsFindCuts(map, trims, o, eA, eB, outA, outB, len, per == 0f || float.IsNaN(pvA) ? float.NaN : float.NegativeInfinity, per == 0f || float.IsNaN(pvA) ? float.NaN : (pvA - sA) * per, per == 0f || float.IsNaN(pvB) ? float.NaN : (pvB - sA) * per);
            }
            // (inlet 2, 11-15) a rolled street's curb rises to a vertical face at each inlet: the breaks its transition needs
            if (Curbs2On && Inlet2On) Cs3SplitSpan(map, trims, tm, e, side, sA, sB);
            bool ramp = CrSplit(map, trims, o, eA, eB, outA, outB, wA, wB, len);   // (12-26) a crosswalk's curb ramp (CityMeshes.CurbRamps.cs)
            Cs3AuditDrives(map, e, side, o, eA, eB, outA, sA, sB, wA, wB);   // (tools) the driveway mouths this span crosses
            for (int j = 1; j < cutT.Count; j++)
            {
                float t0 = cutT[j - 1], t1 = cutT[j];
                var pA = Vector3.Lerp(eA, eB, t0); var pB = Vector3.Lerp(eA, eB, t1);
                var oA = Vector2.Lerp(outA, outB, t0).normalized; var oB = Vector2.Lerp(outA, outB, t1).normalized;
                float w0 = Mathf.Lerp(wA, wB, t0), w1 = Mathf.Lerp(wA, wB, t1);
                // a ramp end keeps its zero width: the lerp only reaches it at the end
                if (j == 1 && wA <= 0f) w0 = 0f;
                if (j == cutT.Count - 1 && wB <= 0f) w1 = 0f;
                float rl0 = WalkRollAt(map, e, Mathf.Lerp(sA, sB, t0)), rl1 = WalkRollAt(map, e, Mathf.Lerp(sA, sB, t1));
                // (inlet 2) the inlet share at either end: the roll eased to the pan and vertical curb (CityMeshes.Curbs3)
                float k0 = 0f, k1 = 0f;
                if (Curbs2On && Inlet2On && cs3Plan.Count > 0 && w0 > 0f && w1 > 0f) { k0 = Cs3K(side, Mathf.Lerp(sA, sB, t0)); k1 = Cs3K(side, Mathf.Lerp(sA, sB, t1)); }
                if (strip) { wsTexA = Mathf.Lerp(stA, stB, t0); wsTexB = Mathf.Lerp(stA, stB, t1); }
                float r0 = ramp ? cutR[j - 1] : 0f, r1 = ramp ? cutR[j] : 0f; bool rp = r0 > 0f || r1 > 0f;
                Vector3 backA, backB;
                if (k0 > 0f || k1 > 0f)
                {
                    Cs3Profile(pA, oA, w0, walkProfA, out var qa, cutC[j - 1], rl0, k0);
                    Cs3Profile(pB, oB, w1, walkProfB, out var qb, cutC[j], rl1, k1);
                    if (rp) { CrProfile(pA, oA, w0, walkProfA, r0); CrProfile(pB, oB, w1, walkProfB, r1); }
                    Cs3LayPiece(WalkBucket, pA, oA, qa, walkProfA, pB, oB, qb, walkProfB, rl0, rl1, Mathf.Lerp(sA, sB, t0) / WalkTexM, Mathf.Lerp(sA, sB, t1) / WalkTexM);
                    backA = walkProfA[3] + Vector3.up * RoadsideRules.EdgeDropM; backB = walkProfB[3] + Vector3.up * RoadsideRules.EdgeDropM;
                }
                else
                {
                    WalkProfile(pA, oA, w0, walkProfA, cutC[j - 1], rl0);
                    WalkProfile(pB, oB, w1, walkProfB, cutC[j], rl1);
                    cs2FaceR = Mathf.Max(rl0, rl1); if (rp) { CrProfile(pA, oA, w0, walkProfA, r0); CrProfile(pB, oB, w1, walkProfB, r1); cs2FaceR = 1f; }
                    LayWalk(WalkBucket, walkProfA, walkProfB, w0, w1, Mathf.Lerp(sA, sB, t0) / WalkTexM, Mathf.Lerp(sA, sB, t1) / WalkTexM);
                    if (rp) CrDress(pA, pB, oA, oB, w0, w1, walkProfA, walkProfB, cutC[j - 1], cutC[j], r0, r1, Mathf.Max(rl0, rl1), Mathf.Lerp(sA, sB, t0) / WalkTexM, Mathf.Lerp(sA, sB, t1) / WalkTexM, o);
                    backA = WalkBack(pA, oA, w0, cutC[j - 1], rl0); backB = WalkBack(pB, oB, w1, cutC[j], rl1);
                }
                wsTexA = wsTexB = 0f; if (strip) WsLawn(pA, pB, walkProfA, walkProfB, Mathf.Lerp(stA, stB, t0), Mathf.Lerp(stA, stB, t1), t0 * len, t1 * len, Mathf.Max(rl0, rl1), o);
                bool panOnly = LineModel.PanCurbOn && Curbs2On && !(w0 >= wMin && w1 >= wMin) && w0 >= CurbOnlyMinM && w1 >= CurbOnlyMinM && !(e.oneway && side > 0);   // (LANES 12-25) a curb without a sidewalk has its gutter too, as at every corner it meets
                if (panOnly || (Curbs2On && w0 >= wMin && w1 >= wMin))
                {
                    // (not where a ramp end narrows the walk: it turns across the junction mouth)
                    // (curbs2) the gutter pan on the road under the vertical curb, and the tallies
                    // (Uptown inside the loop: granite curb straight off the asphalt, no concrete pan - S Tryon at road level)
                    // (and not in the last metres before a junction, where the arm's drawn edge runs on
                    //  past the corner's curb return into the mouth: Lexington Ave's crosswalk)
                    bool panA = Cs2PanClearOfJunction(map, e, Mathf.Lerp(sA, sB, t0), side), panB = Cs2PanClearOfJunction(map, e, Mathf.Lerp(sA, sB, t1), side); float u0 = t0, u1 = t1;
                    if (LineModel.PanCurbOn && PanChainNow && panA != panB)
                    {   // (LANES 12-25) the last piece before a junction is cut where the junction's own gutter takes over; dropped whole, it left up to 2.5 m of curb without one, and the gutter ran out on both sides of it
                        float tin = panA ? t0 : t1, tout = panA ? t1 : t0; for (int z = 0; z < 8; z++) { float tq = 0.5f * (tin + tout); if (Cs2PanClearOfJunction(map, e, Mathf.Lerp(sA, sB, tq), side)) tin = tq; else tout = tq; }
                        if (panA) u1 = tin; else u0 = tin; panA = panB = Mathf.Abs(u1 - u0) * Mathf.Abs(sB - sA) > 0.05f;
                    }
                    if (!(StreetDressOn && Cs2GraniteDress(StreetDressOf(map, e))) && panA && panB)
                    {
                        if (PanChainNow) { bool nearA = map.nodeEdges[e.a].Count >= 3, nearB = map.nodeEdges[e.b].Count >= 3; bool Mouth(float s) => (nearA && s - sections[0].s < PanJunctionClearM + 0.6f) || (nearB && sections[sections.Count - 1].s - s < PanJunctionClearM + 0.6f); panCa = j == 1 && (PanOn(e, i, true) || Mouth(Mathf.Lerp(sA, sB, u0)) || (i == 1 && PanOverJoint(map, e, e.a, side))); panCb = j == cutT.Count - 1 && (PanOn(e, i, false) || Mouth(Mathf.Lerp(sA, sB, u1)) || (i == sections.Count - 1 && PanOverJoint(map, e, e.b, side)));
                            if (CurbStartOn)
                            {   // (12-30, CityMeshes.CurbStart.cs) what another tile lays is not seen here: the street's own width there, or the junction's place, says it
                                bool Away(int node) { var p = map.nodes[node]; return p.x < panMin.x || p.x >= panMax.x || p.y < panMin.y || p.y >= panMax.y; } bool MouthA(float s) => nearA && s - sections[0].s < PanJunctionClearM + 0.6f && Away(e.a); bool MouthB(float s) => nearB && sections[sections.Count - 1].s - s < PanJunctionClearM + 0.6f && Away(e.b); float s0 = Mathf.Lerp(sA, sB, u0), s1 = Mathf.Lerp(sA, sB, u1);
                                panTa = j == 1 && ((PanOn(e, i, true) && arr[i - 2] >= CurbOnlyMinM) || MouthA(s0) || MouthB(s0) || (i == 1 && PanOverJoint(map, e, e.a, side))); panTb = j == cutT.Count - 1 && ((PanOn(e, i, false) && arr[i + 1] >= CurbOnlyMinM) || MouthA(s1) || MouthB(s1) || (i == sections.Count - 1 && PanOverJoint(map, e, e.b, side)));
                                // (12-30, second round) and where it stops for a junction's own pavement the junction's gutter takes over, also when the street's sections run on beyond that line (Harris Boulevard before North Tryon: a gutter that ran out to nothing over its last ten feet)
                                if (CityParts.Here(e.PointAt(s0)) && !Cs2PanClearOfJunction(map, e, s0 - 0.06f, side)) panCa = true; if (CityParts.Here(e.PointAt(s1)) && !Cs2PanClearOfJunction(map, e, s1 + 0.06f, side)) panCb = true;
                                if (PanTell != null) PanTell($"pan of e{e.index} side {side} span {i} of {sections.Count} part {j} of {cutT.Count - 1}: s {s0:0.00}..{s1:0.00}, last section {sections[sections.Count - 1].s:0.00}, on {(panCa ? 1 : 0)}{(panCb ? 1 : 0)} other tile {(panTa ? 1 : 0)}{(panTb ? 1 : 0)}, walk {w0:0.00} {w1:0.00}");
                            } }
                        float f0 = u0 == t0 ? 0f : (u0 - t0) / (t1 - t0), f1 = u1 == t1 ? 1f : (u1 - t0) / (t1 - t0); Cs2Gutter(i, Vector3.Lerp(pA, pB, f0), Vector3.Lerp(pA, pB, f1), f0 == 0f ? oA : Vector2.Lerp(oA, oB, f0).normalized, f1 == 1f ? oB : Vector2.Lerp(oA, oB, f1).normalized, Mathf.Lerp(sA, sB, u0) / 8f, Mathf.Lerp(sA, sB, u1) / 8f, rl0, rl1); if (panOnly) PanCurbM += Vector2.Distance(new Vector2(pA.x, pA.z), new Vector2(pB.x, pB.z));
                    }
                    float lm = Vector2.Distance(new Vector2(pA.x, pA.z), new Vector2(pB.x, pB.z));
                    if (rl0 + rl1 > 1f && k0 + k1 <= 1f) Curbs2Stats.rolledM += lm; else Curbs2Stats.verticalM += lm;
                }
                // the backing fades out with the walk's ramp: at a ramp's end (no walk) it is the verge
                // the next span lays from the same edge point, so the two strips meet
                // (and at a junction end, where the corner's own strips meet it, CityMeshes.WalkBack)
                verge.backA = Mathf.Clamp01(w0 / wMin) * WalkBackEndEase(map, e, Mathf.Lerp(sA, sB, t0)) * cutA[j - 1];
                verge.backB = Mathf.Clamp01(w1 / wMin) * WalkBackEndEase(map, e, Mathf.Lerp(sA, sB, t1)) * cutA[j];
                EmitStrip(map, trims, tm, backA, backB, oA, oB, verge);
            }
            if (Curbs2On) Cs2RecordSpan(e, side, eA, eB, outA, outB, sA, sB, wA, wB, anyCut);
            WalkStats.walkM += len; WalkStats.spans++;
            if (wA <= 0f || wB <= 0f) WalkStats.ramps++;
            // (street dress) the street trees' grates on this span, and the trees for CityTrees
            if (StreetDressOn && !anyCut) DressSpan(map, trims, tm, e, side, eA, eB, outA, outB, sA, sB, wA, wB);
            return true;
        }

        /// <summary>
        /// A junction corner's walk (the fan's perimeter loop, ring in tile
        /// space): the curb round the return, the walk to P (kind 1) or a
        /// strip round the ring (kind 2), and the verges behind it.
        /// </summary>
        static void EmitCornerWalk(CityMap map, Trims trims, TileMeshes tm, List<FanCorner> ring, int kind, in CornerWalk cw)
        {
            // (street dress) a corner on a dressed Uptown street is paved as that street is
            walkPaverNow = StreetDressOn && (StreetDressOf(map, map.edges[ring[cw.g0].edge]) == DressMain || StreetDressOf(map, map.edges[ring[cw.g1].edge]) == DressMain);
            cs2Granite = StreetDressOn && (Cs2GraniteDress(StreetDressOf(map, map.edges[ring[cw.g0].edge])) || Cs2GraniteDress(StreetDressOf(map, map.edges[ring[cw.g1].edge])));
            EmitCornerWalkCore(map, trims, tm, ring, kind, cw);
            walkPaverNow = false;
        }

        static void EmitCornerWalkCore(CityMap map, Trims trims, TileMeshes tm, List<FanCorner> ring, int kind, in CornerWalk cw)
        {
            var o = tm.origin;
            var bk = WalkBucket;
            int nR = ring.Count;
            var verge = new StripShape { shoulder = VergeShoulderM, maxRun = VergeMaxRunM, noFins = true };
            if (groundLog != null) groundTag = $"corner walk kind {kind} node {ring[cw.g0].node} e{ring[cw.g0].edge}-e{ring[cw.g1].edge}";
            // (curbs2) the corner's class: rolled only where every walk street at its node is
            float cr = Curbs2On && RolledNode(map, ring[cw.g0].node) ? 1f : 0f;
            // (a profile keeps its nose within 0.8 of its width, so the corner's curb ring is that much wider)
            float noseW = Curbs2On ? Mathf.Lerp(CurbChamferOn ? CNoseOut : VNoseOut, RNoseOut, cr) / 0.8f + 0.01f : CurbNoseOut + 0.01f;
            cs2FaceR = cr;
            if (PanChainNow) { foreach (int gq in new[] { cw.g0, cw.g1 }) panEnds.Add(new Vector2(ring[gq].pos.x, ring[gq].pos.z)); }
            if (kind == 2 && cw.wj != null) { KrLay(map, trims, tm, ring, cw, cr, verge); return; }
            if (kind == 2)
            {
                float u = 0f;
                for (int j = cw.g0; j != cw.g1; j = (j + 1) % nR)
                {
                    int jn = (j + 1) % nR;
                    var a = ring[j].pos; var b = ring[jn].pos;
                    var oa = GroupOut(ring, cw, j); var ob = GroupOut(ring, cw, jn);
                    float wa = GroupW(ring, cw, j), wb = GroupW(ring, cw, jn);
                    float len = Vector2.Distance(new Vector2(a.x, a.z), new Vector2(b.x, b.z));
                    WalkProfile(a, oa, wa, walkProfA, 1f, cr);
                    WalkProfile(b, ob, wb, walkProfB, 1f, cr);
                    LayWalk(bk, walkProfA, walkProfB, wa, wb, u / WalkTexM, (u + len) / WalkTexM);
                    if (Curbs2On && wa >= WalkMinM && wb >= WalkMinM) Cs2CornerPan(a, b, oa, ob, u / WalkTexM, (u + len) / WalkTexM, cr);   // (curbs2 r2) the pan round the return
                    EmitStrip(map, trims, tm, WalkBack(a, oa, wa, 1f, cr), WalkBack(b, ob, wb, 1f, cr), oa, ob, verge);
                    u += len;
                }
                WalkStats.cornersStrip++;
                return;
            }

            // kind 1: the curb round the return, nose to nose ...
            var k0 = ring[cw.g0]; var k1 = ring[cw.g1];
            float u2 = 0f;
            Vector3 prevNose = default; float prevU = 0f;
            var P3 = new Vector3(cw.P.x - o.x, 0f, cw.P.y - o.z);
            var B0 = WalkBack(k0.pos, cw.n0, cw.w0, 1f, cr); B0.y -= RoadsideRules.EdgeDropM;
            var B1 = WalkBack(k1.pos, cw.n1, cw.w1, 1f, cr); B1.y -= RoadsideRules.EdgeDropM;
            P3.y = 0.5f * (B0.y + B1.y);
            // (street dress) the fan to P in the pavers on a dressed street (the curb stays the slab's)
            var slab = walkPaverNow ? PaverBucket : bk;
            float texM = walkPaverNow ? PaverTexM : WalkTexM;
            Vector2 UV(Vector3 p) => new Vector2((p.x + o.x) / texM, (p.z + o.z) / texM);
            bool fanned = CurbRampOn && CityParts.Here(cw.P) && CrFan(map, trims, ring, cw, cr, P3, slab, texM, bk, o);
            if (!fanned) for (int j = cw.g0; ; j = (j + 1) % nR)
            {
                var kp = ring[j].pos;
                WalkProfile(kp, GroupOut(ring, cw, j), noseW, walkProfB, 1f, cr);
                if (j != cw.g0)
                {
                    float len = Vector2.Distance(new Vector2(prevNose.x, prevNose.z), new Vector2(walkProfB[2].x, walkProfB[2].z));
                    // the curb's two bands (foot to face top, face top to nose)
                    for (int q = 0; q < 2; q++)
                    {
                        if (q == 0 && CurbFaceDarkOn && !Curbs2On) CurbFaceQuad(bk, walkProfA[0], walkProfA[1], walkProfB[1], walkProfB[0], prevU / WalkTexM, (u2 + len) / WalkTexM);   // (curbs 11-05) the dark face
                        else
                        bk.Up(walkProfA[q], walkProfA[q + 1], walkProfB[q + 1], walkProfB[q],
                              new Vector2(prevU / WalkTexM, walkBandV[q]), new Vector2(prevU / WalkTexM, walkBandV[q + 1]),
                              new Vector2((u2 + len) / WalkTexM, walkBandV[q + 1]), new Vector2((u2 + len) / WalkTexM, walkBandV[q]));
                        LogWalkQuad(" curb band" + q, walkProfA[q], walkProfA[q + 1], walkProfB[q + 1], walkProfB[q]);
                    }
                    if (Curbs2On) Cs2RenderFace(walkProfA, walkProfB, prevU / WalkTexM, (u2 + len) / WalkTexM);   // (curbs2) the plumb curb drawn
                    if (Curbs2On) Cs2CornerPan(ring[(j - 1 + nR) % nR].pos, kp, GroupOut(ring, cw, (j - 1 + nR) % nR), GroupOut(ring, cw, j), prevU / WalkTexM, (u2 + len) / WalkTexM, cr);   // (curbs2 r2) the pan round the return
                    // ... and the walk from the nose back to P
                    UpTri(slab, P3, walkProfA[2], walkProfB[2], UV(P3), UV(walkProfA[2]), UV(walkProfB[2]));
                    u2 += len;
                }
                System.Array.Copy(walkProfB, walkProfA, 4);
                prevNose = walkProfB[2]; prevU = u2;
                if (j == cw.g1) break;
            }
            // the two ends: from each arm's nose out to its back-of-walk point, to P
            WalkProfile(k0.pos, cw.n0, noseW, walkProfA, 1f, cr);
            if (fanned && crEndR[0] > 0f) CrFanEnd(0, k0.pos, cw.n0, cw.w0, cr, P3, B0, slab, bk, texM, o); else   // (12-28) a curb ramp across the joint (CityMeshes.CurbRamps.cs)
            UpTri(slab, P3, B0, walkProfA[2], UV(P3), UV(B0), UV(walkProfA[2]));
            WalkProfile(k1.pos, cw.n1, noseW, walkProfB, 1f, cr);
            if (fanned && crEndR[1] > 0f) CrFanEnd(1, k1.pos, cw.n1, cw.w1, cr, P3, B1, slab, bk, texM, o); else
            UpTri(slab, P3, walkProfB[2], B1, UV(P3), UV(walkProfB[2]), UV(B1));
            // the verges behind: T0' to P to T1', mitred on P's bisector
            var bis = cw.n0 + cw.n1;
            bis = bis.sqrMagnitude > 1e-6f ? bis.normalized : cw.n0;
            var up = Vector3.up * RoadsideRules.EdgeDropM;
            EmitStrip(map, trims, tm, B0 + up, P3 + up, cw.n0, bis, verge);
            EmitStrip(map, trims, tm, P3 + up, B1 + up, bis, cw.n1, verge);
            WalkStats.cornersPoly++;
        }

        // ------------------------------------------------------------------
        //  THE FRONTAGE. Past the walk the land was grass or concrete by the
        //  8 m lattice cell (PavedCell), so a walk street outside the core
        //  ran past a checkerboard of grass squares - the corners' "grass
        //  triangles" were mostly those cells. A cell whose centre is within
        //  a walk street's frontage (the walk and FrontageM behind it) is
        //  paved: the street's land reads as one paved frontage, and the
        //  lawns start behind it.
        // ------------------------------------------------------------------
        /// <summary>How far past a walk's back the frontage is paved.</summary>
        const float FrontageM = 7f;
        static readonly HashSet<int> frontSegs = new HashSet<int>();

        /// <summary>The medians gate (2026-11-02): the lattice cells whose
        /// centre lies in a median - left of a divided carriageway that is a
        /// median side (MedianSurfaceOf), past its pavement and short of its
        /// twin's, every 4 m along it - and how many PavedCell's rule paves
        /// with the per-side rule off and on; and the cells on the same
        /// edges' OUTER side (to 20 m past the pavement) whose paving
        /// changes (the frontage, which must stay). Uncached; restores
        /// MedianGrassOn.</summary>
        public static string MedianCellCensus(CityMap map)
        {
            bool was = MedianGrassOn;
            MedianGrassOn = true;
            EnsureWalkCache(map);
            var med = new HashSet<long>(); var outer = new Dictionary<long, int>();
            var segs = new HashSet<int>();
            int edgesMed = 0, edgesConcrete = 0;
            foreach (var e in map.edges)
            {
                // round 3: a refuge carriageway's median side is its island's side, not always the left
                int ms = RefugeInnerSide(e); if (ms == 0) ms = 1;
                int surf = MedianSurfaceOf(map, e, ms);
                if (surf == 0) continue;
                if (surf == 2) edgesConcrete++;
                else edgesMed++;
                for (float s = 2f; s < e.length - 1f; s += 4f)
                {
                    var p = e.PointAt(s); var t = e.TangentAt(s); var left = new Vector2(-t.y, t.x) * ms;
                    // the twin's near edge on the left, as HasTwin finds it
                    float twin = float.MaxValue;
                    segs.Clear();
                    map.EdgeSegsInRect(p - Vector2.one * 45f, p + Vector2.one * 45f, segs);
                    foreach (int packed in segs)
                    {
                        var o = map.edges[packed >> 12];
                        if (o.index == e.index || !o.oneway || o.name != e.name) continue;
                        int seg = packed & 0xFFF;
                        if (seg + 1 >= o.pts.Length) continue;
                        Vector2 a = o.pts[seg], ab = o.pts[seg + 1] - a;
                        float l2 = ab.sqrMagnitude;
                        if (l2 < 1e-4f || Vector2.Dot(ab / Mathf.Sqrt(l2), t) > -0.7f) continue;
                        var q = a + ab * Mathf.Clamp01(Vector2.Dot(p - a, ab) / l2);
                        float lat = Vector2.Dot(q - p, left);
                        if (lat > 1f && lat < 45f) twin = Mathf.Min(twin, lat - o.PaveHalf);
                    }
                    float hw = e.PaveHalf;
                    if (twin < float.MaxValue)
                        for (float l = hw + 0.5f; l < twin; l += 2f)
                        {
                            var c = p + left * l;
                            med.Add(LatticeKey(Mathf.FloorToInt(c.x / LatticeCell), Mathf.FloorToInt(c.y / LatticeCell)));
                        }
                    for (float l = hw + 0.5f; l < hw + 20f; l += 2f)
                    {
                        var c = p - left * l;
                        outer[LatticeKey(Mathf.FloorToInt(c.x / LatticeCell), Mathf.FloorToInt(c.y / LatticeCell))] = e.index;
                    }
                }
            }
            foreach (var k in med) outer.Remove(k);
            int medOff = 0, medOn = 0, medUnclassed = 0, medUnclassedPaved = 0, outChanged = 0, conc = 0, concOn = 0;
            var notes = new System.Text.StringBuilder();
            foreach (var k in med)
            {
                var c = CellCentre(k);
                MedianGrassOn = false; bool off = PavedRule(map, c);
                MedianGrassOn = true; bool on = PavedRule(map, c);
                int mk = MedianCellKind(map, c);
                if (off) medOff++;
                if (on) medOn++;
                if (mk == 2) { conc++; if (on) concOn++; }
                if (mk == 0) { medUnclassed++; if (on) { medUnclassedPaved++; if (notes.Length < 900) notes.Append($" {c.x:0},{c.y:0};"); } }
            }
            int outOther = 0, outSameOwn = 0, outSame = 0;
            var notes2 = new System.Text.StringBuilder();
            foreach (var kv in outer)
            {
                var c = CellCentre(kv.Key);
                MedianGrassOn = false; bool off = PavedRule(map, c);
                MedianGrassOn = true; bool on = PavedRule(map, c);
                if (off == on) continue;
                outChanged++;
                // round 3, explained by class: the cell is the median of ANOTHER
                // road's pair (it is in a median - correct), of the same road's
                // pair with this edge one of the two (the census's outer side
                // is wrong for this edge), or of a same-named pair elsewhere
                MedianCellKind(map, c);
                var own = map.edges[kv.Value];
                string pn = MedCellA >= 0 ? map.edges[MedCellA].name : "";
                if (pn != own.name) outOther++;
                else if (MedCellA == own.index || MedCellB == own.index) outSameOwn++;
                else { outSame++; if (notes2.Length < 1500) notes2.Append($" {c.x:0},{c.y:0} e{own.index} by e{MedCellA}/e{MedCellB} '{pn}';"); }
                if (notes.Length < 900) notes.Append($" OUT {c.x:0},{c.y:0};");
            }
            MedianGrassOn = was;
            return $"MEDIAN CELLS: {med.Count} lattice cells in medians beside {edgesMed} grass-median carriageway sides and {edgesConcrete} concrete-listed: " +
                   $"paved {medOff} with the median surface OFF, {medOn} ON ({concOn} of {conc} concrete-listed median cells paved - goal all; {medUnclassedPaved} of {medUnclassed} cells the cell test does not call a median still paved by frontage/buildings); " +
                   $"{outer.Count} outer-side cells of the same edges, {outChanged} of them changed (goal 0: the frontage stays): {outOther} are in ANOTHER road's median (a median cell - correct), {outSameOwn} in the median of this very edge (the census's outer side is wrong there), {outSame} in a same-named pair's median elsewhere\n  same-named elsewhere:{notes2}\n  samples (unclassed paved / OUT changed):{notes}";
        }

        /// <summary>Is a cell in the median of a road of this name (a one-way
        /// of that name within 30 m on each side, opposite ways)?</summary>
        static bool MedianNameAt(CityMap map, Vector2 c, string name)
        {
            var segs = new HashSet<int>();
            map.EdgeSegsInRect(c - Vector2.one * 30f, c + Vector2.one * 30f, segs);
            int left = 0, right = 0;
            foreach (int packed in segs)
            {
                var o = map.edges[packed >> 12];
                if (o.name != name || !o.oneway) continue;
                int seg = packed & 0xFFF;
                if (seg + 1 >= o.pts.Length) continue;
                Vector2 a = o.pts[seg], ab = o.pts[seg + 1] - a;
                float l2 = ab.sqrMagnitude;
                if (l2 < 1e-4f) continue;
                float u = Vector2.Dot(c - a, ab) / l2;
                if (u < 0f || u > 1f) continue;
                if (ab.x * (c.y - a.y) - ab.y * (c.x - a.x) > 0f) left++; else right++;
            }
            return left > 0 && right > 0;
        }

        static Vector2 CellCentre(long key)
        {
            int ix = (int)(key >> 32), iz = (int)(key & 0xFFFFFFFF);
            return new Vector2((ix + 0.5f) * LatticeCell, (iz + 0.5f) * LatticeCell);
        }

        /// <summary>Is a lattice cell's centre on a walk street's frontage?</summary>
        static bool WalkFrontage(CityMap map, Vector2 c)
        {
            if (!WalksOn) return false;
            EnsureWalkCache(map);
            float reach = WalkW + FrontageM + 10f;
            frontSegs.Clear();
            map.EdgeSegsInRect(c - Vector2.one * reach, c + Vector2.one * reach, frontSegs);
            foreach (int packed in frontSegs)
            {
                var e = map.edges[packed >> 12];
                if (!WalkEdge(map, e) || Cs3Residential(map, e)) continue;   // (curbs 3) a house street's frontage is lawn
                if (SurveyNoWalkRun(map, e)) continue;   // (INTEG-3) the walk plan: no walk on either side, no frontage
                int seg = packed & 0xFFF;
                if (seg + 1 >= e.pts.Length) continue;
                Vector2 a = e.pts[seg], b = e.pts[seg + 1], ab = b - a;
                float l2 = ab.sqrMagnitude;
                float uRaw = l2 > 1e-4f ? Vector2.Dot(c - a, ab) / l2 : 0f;
                float u = Mathf.Clamp01(uRaw);
                if (Vector2.Distance(c, a + ab * u) < (e.plan != null ? PlannedEdge(e, e.SideOf(seg, c) > 0 ? -1 : 1, e.s[seg] + Mathf.Sqrt(l2) * u) : e.width * 0.5f) + WalkW + FrontageM) { frontageBy = e.index; return true; }
            }
            return false;
        }
        /// <summary>The medians gate's diagnostics: the edge that paved the
        /// last cell WalkFrontage paved.</summary>
        static int frontageBy = -1;

        // ------------------------------------------------------------------
        //  LOT CURBS. A lot was cut flush into the lattice (L8: no lift),
        //  so where it met the land behind it there was nothing - an OSM
        //  outline in asphalt on grass. Its ring now carries a curb wherever
        //  it is not the street's frontage (the walk and its apron are there),
        //  a building's wall or another lot: a 6 in concrete kerb on the land
        //  side, its face from under the lot's edge, its back tucked under
        //  the lattice, a 0.65 m ridge a wheel rides over.
        //  PSX_CITY_LOTCURBS=0: none.
        // ------------------------------------------------------------------
        public static bool LotCurbsOn = System.Environment.GetEnvironmentVariable("PSX_CITY_LOTCURBS") != "0";
        static readonly float[] lotCurbU = { -0.02f, 0.10f, 0.25f, 0.55f };
        static readonly float[] lotCurbH = { -0.02f, 0.13f, 0.15f, -0.03f };
        static readonly Vector3[] lotCurbA = new Vector3[4], lotCurbB = new Vector3[4];
        public static float lotCurbM;

        static void EmitLotCurbs(CityMap map, TileMeshes tm, Vector2 min)
        {
            if (!WalksOn || !LotCurbsOn || !LotsOn || map.lots == null) return;
            var o = tm.origin;
            var bk = WalkBucket;
            foreach (int li in tileLots)
            {
                var lot = map.lots[li];
                if (lot.aisleOnly || lot.ring == null || lot.ring.Length < 3) continue;
                var r = lot.ring;
                int n = r.Length;
                float area = 0f;
                for (int i = 0; i < n; i++) { var p = r[i]; var q = r[(i + 1) % n]; area += p.x * q.y - q.x * p.y; }
                float sgn = area > 0f ? 1f : -1f;   // anticlockwise: the lot on the left, the land on the right
                float uAcc = 0f;
                for (int i = 0; i < n; i++)
                {
                    Vector2 a = r[i], b = r[(i + 1) % n];
                    var d = b - a; float len = d.magnitude;
                    if (len < 0.05f) continue;
                    var outw = new Vector2(d.y, -d.x) / len * sgn;
                    int k = Mathf.Max(1, Mathf.CeilToInt(len / 4f));
                    for (int j = 0; j < k; j++)
                    {
                        var pa = a + d * ((float)j / k); var pb = a + d * ((float)(j + 1) / k);
                        var m = 0.5f * (pa + pb);
                        float uA = uAcc + len * j / k, uB = uAcc + len * (j + 1) / k;
                        if (m.x < min.x || m.x >= min.x + TileSize || m.y < min.y || m.y >= min.y + TileSize) continue;
                        bool laid = LotCurbLaid(map, li, r, sgn, i, j, m, outw), near = laid && lotCurbNear;
                        if (lotCurbLog != null && lot.survey == 1) lotCurbLog.Add((li, i * 1000 + j, m, len / k, laid || LotCurbHere(map, li, m, outw) ? 0 : lotCurbWhy));
                        if (!laid) continue;
                        // (DRIVES-1221) a surveyed lot's 4 m kerb piece stops short of a mouth at either end too (judged by its
                        // middle alone, a piece beside a mouth ran on across it: a kerb in the way in)
                        if (lot.survey != 0)
                        {
                            var la = pa + outw * 0.8f; var lb = pb + outw * 0.8f;
                            if (ApronAt(map, la.x, la.y) || ApronAt(map, lb.x, lb.y)) continue;
                        }
                        if (groundLog != null) groundTag = $"lot curb lot {li}";
                        // (ROADSALL-62) with the surveyed lots: the kerb stands only where the lot's asphalt does (not on in the grass of the
                        // roadside strip the asphalt was cut along: slivers of it showed there), and where the ground bows up between
                        // a piece's two ends it goes in metres, not drowned in the grass in the middle
                        int parts = 1; bool strip = false;
                        if (map.surveyLotsFrom >= 0)
                        {
                            var ka = pa + outw * 0.1f; var kb = pb + outw * 0.1f; float ya = LatticeY(map, ka.x, ka.y), yb = LatticeY(map, kb.x, kb.y), bow = 0f;
                            for (int t = 1; t < 4; t++) { var kc = Vector2.Lerp(ka, kb, 0.25f * t); bow = Mathf.Max(bow, LatticeY(map, kc.x, kc.y) - Mathf.Lerp(ya, yb, 0.25f * t)); }
                            if ((lot.survey & 1) != 0 && tileStrips.Count > 0) for (int t = 0; t <= 4 && !strip; t++) strip = OnRoadStrip(Vector2.Lerp(pa, pb, 0.25f * t) - outw * 0.3f);
                            if (bow > 0.03f || strip) parts = Mathf.Max(1, Mathf.CeilToInt(len / k));
                        }
                        bool byFiller = SoftEdgeOn && (lot.filler || FillerAlong(map, pa, pb, outw)); if (byFiller || near) parts = Mathf.Max(parts, Mathf.CeilToInt(len / k / 0.5f));   // (GROUND-143)
                        Vector2 pa0 = pa, pb0 = pb; float uA0 = uA, uB0 = uB;
                        for (int part = 0; part < parts; part++)
                        {
                        if (parts > 1) { pa = Vector2.Lerp(pa0, pb0, (float)part / parts); pb = Vector2.Lerp(pa0, pb0, (part + 1f) / parts); uA = Mathf.Lerp(uA0, uB0, (float)part / parts); uB = Mathf.Lerp(uA0, uB0, (part + 1f) / parts); }
                        if (strip && OnRoadStrip(0.5f * (pa + pb) - outw * 0.3f)) continue;
                        if (byFiller && LandPaved(map, li, 0.5f * (pa + pb), outw)) continue;   // (GROUND-143) paved on: no curb between, and none left standing in the lot
                        if (near) { var lw = 0.5f * (pa + pb) + outw * 0.75f - new Vector2(o.x, o.z); if (!LawnDrawn(lw)) { var al = (pb - pa).normalized * 1.6f; if (!LawnDrawn(lw + al) || !LawnDrawn(lw - al)) continue; } }   // (GROUND 145) only where lawn is drawn behind it: crumbs of curb stood in a gas station's lot
                        if (lot.filler && LotClass(map, li, 0.5f * (pa + pb) - outw * 0.12f, true) != 1) continue;
                        if (Ground4On && !lot.filler && G4Scrap(map, li, 0.5f * (pa + pb) - outw * 0.3f)) continue;   // (GROUND-143) no curb round a scrap that is not laid
                        for (int q = 0; q < 4; q++)
                        {
                            var qa = pa + outw * lotCurbU[q]; var qb = pb + outw * lotCurbU[q];
                            lotCurbA[q] = new Vector3(qa.x - o.x, LatticeY(map, qa.x, qa.y) + lotCurbH[q], qa.y - o.z);
                            lotCurbB[q] = new Vector3(qb.x - o.x, LatticeY(map, qb.x, qb.y) + lotCurbH[q], qb.y - o.z);
                        }
                        for (int q = 0; q < 3; q++)
                            bk.Up(lotCurbA[q], lotCurbA[q + 1], lotCurbB[q + 1], lotCurbB[q],
                                  new Vector2(uA / WalkTexM, lotCurbU[q] / WalkTexM), new Vector2(uA / WalkTexM, lotCurbU[q + 1] / WalkTexM),
                                  new Vector2(uB / WalkTexM, lotCurbU[q + 1] / WalkTexM), new Vector2(uB / WalkTexM, lotCurbU[q] / WalkTexM));
                        for (int q = 0; q < 3; q++) LogWalkQuad(" band" + q, lotCurbA[q], lotCurbA[q + 1], lotCurbB[q + 1], lotCurbB[q]);
                        lotCurbM += len / k / parts;
                        }
                    }
                    uAcc += len;
                }
                // (round L2, the ground fix's gaps: CityMeshes.GroundFix.cs) THE KERB TURNS ITS CORNERS: where the ring turns
                // outward (a convex corner of the lot) the two kerb pieces ended square at the corner and the ground showed in
                // the wedge between them (round L's G2, "at a lot's edge"); the kerb now runs on round the corner, its profile
                // swept about the corner point
                if (GroundCornersOn) EmitLotCurbCorners(map, li, r, sgn, o, min, bk);   // (fix round: a sub-switch, PSX_CITY_GROUNDFIX_CORNERS=1)
            }
        }

        /// <summary>(GROUND 145) Is the face on top at this place of the tile (from its origin) lawn? Read from the faces drawn so far.</summary>
        static bool LawnDrawn(Vector2 p)
        {
            float top = float.MinValue; bool lawn = false;
            for (int s = 0; s < buckets.Length; s++)
            {
                if (!RoadSlot(s, out _, out _) && !MouthGroundSlot(s)) continue; var bk = buckets[s]; if (bk == null) continue; var V = bk.v; var T = bk.t;
                for (int k = 0; k + 2 < T.Count; k += 3)
                {
                    Vector3 a = V[T[k]], b = V[T[k + 1]], c = V[T[k + 2]]; if (a.x < p.x && b.x < p.x && c.x < p.x || a.x > p.x && b.x > p.x && c.x > p.x || a.z < p.y && b.z < p.y && c.z < p.y || a.z > p.y && b.z > p.y && c.z > p.y) continue;
                    float d = (b.x - a.x) * (c.z - a.z) - (b.z - a.z) * (c.x - a.x); if (Mathf.Abs(d) < 1e-7f) continue; float w1 = ((p.x - a.x) * (c.z - a.z) - (p.y - a.z) * (c.x - a.x)) / d, w2 = ((b.x - a.x) * (p.y - a.z) - (b.z - a.z) * (p.x - a.x)) / d;
                    if (w1 < -1e-4f || w2 < -1e-4f || w1 + w2 > 1.0002f) continue; float h = a.y + w1 * (b.y - a.y) + w2 * (c.y - a.y); if (h > top) { top = h; lawn = s == (int)Slot.Ground; }
                }
            }
            return lawn;
        }

        static void EmitLotCurbCorners(CityMap map, int li, Vector2[] r, float sgn, Vector3 o, Vector2 min, Bucket bk)
        {
            int n = r.Length;
            for (int i = 0; i < n; i++)
            {
                Vector2 v = r[i], pv = r[(i + n - 1) % n], nx = r[(i + 1) % n];
                if (v.x < min.x || v.x >= min.x + TileSize || v.y < min.y || v.y >= min.y + TileSize) continue;
                var d0 = v - pv; var d1 = nx - v;
                float l0 = d0.magnitude, l1 = d1.magnitude;
                if (l0 < 0.05f || l1 < 0.05f) continue;
                float cr = d0.x * d1.y - d0.y * d1.x;
                if (cr * sgn <= 1e-6f * l0 * l1) continue;   // a convex corner of the lot only (its outward normals part)
                var o0 = new Vector2(d0.y, -d0.x) / l0 * sgn; var o1 = new Vector2(d1.y, -d1.x) / l1 * sgn;
                // the two pieces that meet here: both laid?
                int k0 = Mathf.Max(1, Mathf.CeilToInt(l0 / 4f)), k1 = Mathf.Max(1, Mathf.CeilToInt(l1 / 4f));
                var m0 = v - d0 * (0.5f / k0); var m1 = v + d1 * (0.5f / k1);
                if (!LotCurbLaid(map, li, r, sgn, (i + n - 1) % n, k0 - 1, m0, o0)) continue; bool near = lotCurbNear; if (!LotCurbLaid(map, li, r, sgn, i, 0, m1, o1)) continue;
                if ((near || lotCurbNear) && !LawnDrawn(v + (o0 + o1).normalized * 0.75f - new Vector2(o.x, o.z))) continue;   // (GROUND 145)
                if (map.surveyLotsFrom >= 0 && (map.lots[li].survey & 1) != 0 && tileStrips.Count > 0 && OnRoadStrip(v - (o0 + o1).normalized * 0.3f)) continue;   // (ROADSALL-62)
                if (Ground4On && G4Scrap(map, li, v - (o0 + o1).normalized * 0.3f)) continue;
                float ang = Vector2.SignedAngle(o0, o1);
                int steps = Mathf.Max(1, Mathf.CeilToInt(Mathf.Abs(ang) / 30f));
                for (int s = 0; s < steps; s++)
                {
                    for (int e = 0; e < 2; e++)
                    {
                        float a = ang * (s + e) / steps * Mathf.Deg2Rad;
                        var nr = new Vector2(o0.x * Mathf.Cos(a) - o0.y * Mathf.Sin(a), o0.x * Mathf.Sin(a) + o0.y * Mathf.Cos(a));
                        var dst = e == 0 ? lotCurbA : lotCurbB;
                        for (int q = 0; q < 4; q++)
                        {
                            var c = v + nr * lotCurbU[q];
                            dst[q] = new Vector3(c.x - o.x, LatticeY(map, c.x, c.y) + lotCurbH[q], c.y - o.z);
                        }
                    }
                    for (int q = 0; q < 3; q++)
                        bk.Up(lotCurbA[q], lotCurbA[q + 1], lotCurbB[q + 1], lotCurbB[q],
                              new Vector2(0f, lotCurbU[q] / WalkTexM), new Vector2(0f, lotCurbU[q + 1] / WalkTexM),
                              new Vector2(0.2f / WalkTexM, lotCurbU[q + 1] / WalkTexM), new Vector2(0.2f / WalkTexM, lotCurbU[q] / WalkTexM));
                }
                LotCornerStats++;
            }
        }
        /// <summary>(round L2) lot kerb corners turned (the count since the last reset of the tools).</summary>
        public static int LotCornerStats;

        static readonly HashSet<int> lotCurbSegs = new HashSet<int>();

        /// <summary>A lot's edge takes a curb here: not on a street's
        /// frontage (any road's pavement, walk and apron within reach), not
        /// along a building, not against another lot.</summary>
        static bool LotCurbHere(CityMap map, int li, Vector2 m, Vector2 outw)
        {
            var land = m + outw * 0.8f;
            lotCurbSoft = false; lotCurbNear = false; bool sv = map.lots[li].survey == 1, soft = false; lotCurbWhy = 1;
            if (ApronAt(map, land.x, land.y) || (Outline145On && OlPaved(land))) return false;
            lotCurbWhy = 2;
            if (map.AnyFootprintNear(m, 1.5f)) return false;
            lotCurbWhy = 3;
            // (DRIVES-1221) a surveyed lot's edge against the ground's own paving (a yard the land use paves) is a seam, not a kerb
            if (map.lots[li].survey != 0 && PavedAt(map, land.x, land.y)) return false;
            lotCurbSegs.Clear(); lotCurbWhy = 4;
            const float reach = 30f;
            map.EdgeSegsInRect(m - Vector2.one * reach, m + Vector2.one * reach, lotCurbSegs);
            // (city faults 12-07, the LOT FIX, CityMeshes.LotEntrances.cs) the street judged from its DRAWN edge and
            // walk as well (whichever is wider: a kerb only goes, never comes); and a lot the pass left with no way in
            // keeps no kerb within 8 m of a street's walk - never a ring shut all round with a street that near
            bool fix = LotFixOn;
            // (round L2) no 8 m opening for a lot left with no way in any more: its street's curb is not cut, so it was no
            // way in, and its kerb ended mid-edge (a stub); a lot within 60 m of a street gets a real driveway instead
            float open = 3f;
            foreach (int packed in lotCurbSegs)
            {
                var e = map.edges[packed >> 12];
                int seg = packed & 0xFFF;
                if (seg + 1 >= e.pts.Length) continue;
                Vector2 a = e.pts[seg], b = e.pts[seg + 1], ab = b - a;
                float l2 = ab.sqrMagnitude;
                float u = l2 > 1e-4f ? Mathf.Clamp01(Vector2.Dot(m - a, ab) / l2) : 0f;
                float dist = Vector2.Distance(m, a + ab * u);
                float street = (e.plan != null ? PlannedEdge(e, e.SideOf(seg, m) > 0 ? -1 : 1, e.s[seg] + Mathf.Sqrt(l2) * u) : e.width * 0.5f) + WalkW;
                if (dist < street + 3f) { if (!sv || dist < street + 1f) return false; soft = true; }
                if (fix && !e.tunnel && dist < 30f)
                {
                    float sAt = Mathf.Clamp(e.s[seg] + Mathf.Sqrt(l2) * u, 0f, e.length);
                    if (e.ElevatedAt(sAt)) continue;
                    int side = ab.x * (m.y - a.y) - ab.y * (m.x - a.x) > 0f ? 1 : -1;
                    LineModel.Extents(e, sAt, out float eMinus, out float ePlus);
                    float walk = WalkSide(map, e, side) ? Cs3WalkW(map, e) : 0f;
                    float beyond = e.link || e.cls >= 5 ? 3f : open;
                    if (dist < (side > 0 ? ePlus : eMinus) + walk + beyond) { if (!sv || dist < (side > 0 ? ePlus : eMinus) + walk + 1f) return false; soft = true; }
                }
            }
            lotCurbWhy = 5;
            foreach (int lj in tileLots)
            {
                if (lj == li || map.lots[lj].filler) continue;   // (GROUND-143: a filler is cut out of the kerb by the half metre)
                // (DRIVES-1221) the box first: a surveyed tile holds hundreds of lots (the same answer, sooner)
                var bj = map.lots[lj].box;
                if (land.x < bj.x || land.x > bj.z || land.y < bj.y || land.y > bj.w) continue;
                var r = map.lots[lj].ring;
                if (r != null && InRing(r, land)) return false;
            }
            // (round L2, the ground fix's gaps, CityMeshes.GroundFix.cs) no kerb facing a lot's asphalt across a strip of
            // ground under 2 m (two lots the map drew a hand apart, a lot's own narrow inlet): the strip is paved instead
            // (LotGapPaveAt) - the kerbs that faced each other there shut one lot off from the next (the owner's shot 2)
            // (not while the lot entrance pass works: its kept result, charlotte_lotent*.bytes, is the same either way)
            lotCurbWhy = 6;
            if (GroundLotGapsOn && !lotEntPassRunning && LotAcrossNarrowGap(map, m, outw)) return false;
            lotCurbWhy = 7;
            if (soft) { if (LotCurbNearOn && !lotEntPassRunning && CityParts.Here(m)) return lotCurbNear = true; lotCurbSoft = true; return false; }
            return true;
        }

        /// <summary>(ROADSALL-18) the last refusal of a surveyed lot's kerb was the street's nearness alone, 1 to 3 m past its
        /// walk: nothing stands or passes there.</summary>
        static bool lotCurbSoft, lotCurbNear;   // (Near: laid only because of PSX_CITY_LOTCURBNEAR)
        /// <summary>(GROUND 145) PSX_CITY_LOTCURBNEAR=1: a surveyed lot keeps its curb along the strip of grass behind a walk, 3 ft wide and more (off: from 10 ft on). A shop on Little Rock Road lost the curb of its islands when the walk moved to its surveyed place.</summary>
        static readonly bool LotCurbNearOn = System.Environment.GetEnvironmentVariable("PSX_CITY_LOTCURBNEAR") != "0";
        /// <summary>(tools) which test refused last: 1 a mouth's apron, 2 a building, 3 the ground's own paving, 4 the street,
        /// 5 another lot, 6 a narrow strip to another lot's asphalt, 7 the street's nearness alone; and every surveyed lot's pieces
        /// of the tiles built while the log is not null (lot, edge * 1000 + piece, middle, length, 0 laid or why not).</summary>
        static int lotCurbWhy;
        public static List<(int lot, int piece, Vector2 at, float len, int why)> lotCurbLog;
        const float LotCurbBridgeM = 16f;

        /// <summary>(ROADSALL-18) Is the kerb laid on piece <paramref name="j"/> of the ring's edge <paramref name="i"/>? As
        /// LotCurbHere says; and a surveyed lot's edge that runs along a street right at the limit does not break its kerb into
        /// pieces (n1547): up to 16 m refused for the street's nearness alone, between two pieces that are laid, are laid too.
        /// The way in is the surveyed mouth's (an apron refuses as before).</summary>
        static bool LotCurbLaid(CityMap map, int li, Vector2[] r, float sgn, int i, int j, Vector2 m, Vector2 outw)
        {
            if (LotCurbHere(map, li, m, outw)) return true;
            if (!lotCurbSoft) return false;
            float run = 0f; int n = r.Length;
            for (int dir = -1; dir <= 1; dir += 2)
            {
                int ei = i, pj = j; bool met = false;
                for (int guard = 0; guard < 64; guard++)
                {
                    float len = (r[(ei + 1) % n] - r[ei]).magnitude; int k = Mathf.Max(1, Mathf.CeilToInt(len / 4f));
                    if (guard > 0 || dir < 0) run += len / k;   // the piece asked about counts once
                    if (run > LotCurbBridgeM) return false;
                    pj += dir;
                    if (pj < 0 || pj >= k)
                    {
                        int hop = 0;
                        do { ei = (ei + dir + n) % n; len = (r[(ei + 1) % n] - r[ei]).magnitude; } while (len < 0.05f && ++hop < n);
                        k = Mathf.Max(1, Mathf.CeilToInt(len / 4f)); pj = dir > 0 ? 0 : k - 1;
                    }
                    Vector2 a = r[ei], d = r[(ei + 1) % n] - a;
                    if (LotCurbHere(map, li, a + d * ((pj + 0.5f) / k), new Vector2(d.y, -d.x) / len * sgn)) { met = true; break; }
                    if (!lotCurbSoft) return false;
                }
                if (!met) return false;
            }
            return true;
        }

        /// <summary>A triangle facing up whatever order its corners come in.</summary>
        static void UpTri(Bucket bk, Vector3 a, Vector3 b, Vector3 c, Vector2 ua, Vector2 ub, Vector2 uc)
        {
            var n = Vector3.Cross(b - a, c - a);
            if (n.sqrMagnitude < 1e-10f) return;
            if (groundLog != null) groundLog.Add((groundTag + " walk tri", a + tileOrigin, b + tileOrigin, c + tileOrigin));
            // Tri(a, b, c) draws (a, c, b), whose normal is Cross(c - a, b - a)
            if (n.y > 0f) bk.Tri(a, c, b, ua, uc, ub);
            else bk.Tri(a, b, c, ua, ub, uc);
        }
    }
}
