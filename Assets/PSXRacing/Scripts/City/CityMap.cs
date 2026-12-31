using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace PSXRacing.City
{
    /// <summary>
    /// The Charlotte road network, parsed from Resources/charlotte_city.bytes
    /// (baked by tools/city/export_osm.mjs straight out of OpenStreetMap).
    ///
    /// This is DATA, not scene: ~25,000 edges between ~20,000 real junction
    /// nodes, the creeks, ravines and lakes (county and USGS lines with their
    /// beds from 3DEP since WP-04b), every grade separation with OSM's
    /// word on which road is on top, the water spans, the three race routes
    /// and (from charlotte_bld.bytes) 32,000 building footprints — all in
    /// real metres around the I-485 centroid (x east, z north). CityWorld
    /// streams tile meshes out of it; nothing here touches a GameObject.
    ///
    /// Binary rather than JSON since the graph grew fivefold: a 2.5 MB blob
    /// reads in a few hundred milliseconds through a BinaryReader where the
    /// equivalent JSON would be 9 MB and a second and a half of parsing on a
    /// phone. The exporter writes exactly the layout the reader below walks;
    /// the magic + version at the top is what turns a mismatch into an error
    /// message instead of a graph of garbage.
    ///
    /// Version 2 (Charlotte refinement WP-02) is a SECTION TABLE: {tag,
    /// offset, length} per section, then META NODE NAME EDGE PNTS WATR WBED
    /// XING SPAN ROUT GHSH (WBED, the water's beds, is optional: WP-04b).
    /// The reader takes the sections it knows by tag and
    /// skips any other, so a later export can add one (lanes, controls,
    /// station heights) without breaking this build. GHSH is the GRAPH HASH
    /// (<see cref="GraphHashOf"/>): derived data keyed by (edge, s) carries
    /// it, and data made for another graph is refused. The layout is written
    /// down once, in tools/city/lib/citydata.mjs.
    ///
    /// The one scale knob is <see cref="LayoutScale"/>: it multiplies graph
    /// GEOMETRY only, at parse time. Road widths, lane widths and building
    /// sizes are section-currency (the car is real-size at any layout scale)
    /// and are never multiplied.
    /// </summary>
    public class CityMap
    {
        public const float LayoutScale = 1.0f;
        const uint MagicCity = 0x43585350;   // "PSXC"
        const uint MagicBld = 0x444C4250;    // "PBLD"
        /// <summary>The PSXC version this reader expects.</summary>
        public const int CityVersion = 2;
        /// <summary>A section tag as the u32 the table stores (its four ASCII
        /// bytes, little-endian).</summary>
        static uint Tag(string t) => (uint)(t[0] | t[1] << 8 | t[2] << 16 | t[3] << 24);

        // ---- runtime graph ------------------------------------------------
        public class Edge
        {
            public int index;
            public int a, b;
            public string name;
            /// <summary>0 local street … 5 motorway (a link keeps its base class).</summary>
            public int cls;
            public bool link;
            public bool oneway;      // pts run in the direction of travel
            public bool bridge;      // OSM bridge=yes: the whole edge is a deck
            public bool tunnel;
            public bool turnLane;    // two-way with a centre turn lane
            public bool roundabout;
            public int lanes;
            public int layer;        // OSM stacking level; decides over/under
            public int profile;      // RoadProfiles.All index
            public float width;      // full paved width, metres (section scale)
            public float shl, shr;   // paved shoulders, left / right of travel
            public int speedKmh;
            /// <summary>Section ADVS (road-logic-bends, 2026-10-29): the OSM way's
            /// posted advisory speed (maxspeed:advisory), mph; 0 when untagged.
            /// <see cref="CityCurves"/> keeps it and derives every other curve's.</summary>
            public int advisoryMph;
            public uint wayId;
            /// <summary>Section BRST (plan B1; 0 in older data, and on every
            /// edge not tagged bridge=yes): the OSM man_made=bridge outline
            /// holding this bridge (the way id, or a relation's | 0x80000000).
            /// Two edges with one structId are ONE structure (<see cref="DeckPairs"/>).</summary>
            public uint structId;
            /// <summary>THE LINE SET (section LSET, roads pass L2;
            /// tools/city/lib/lineset.mjs): lanes in the a->b direction and
            /// against it, the centre (0 none, 1 double yellow, 2 TWLTL), flags
            /// (1 marked - owner Q1: local streets are not -, 2 / 4 a turn bay
            /// for forward / backward traffic, 8 lane_markings=yes, 16 =no, 32
            /// unpaved), turn-only lanes (bits 0-7 forward, 8-15 backward; bit
            /// 0 the leftmost), the sub-class and bike lanes. hasLset false: an
            /// older file, or a row that does not fit the profile - the profile's
            /// own lines are drawn (<see cref="LineModel.LayoutOf(Edge)"/>).</summary>
            public bool hasLset;
            public byte lsNF, lsNB, lsCentre, lsFlags, lsSub, lsBike;
            /// <summary>(LANES-5) the centre lane (lsCentre 2) is a PAINTED MEDIAN: one solid yellow line each side and yellow
            /// diagonals between them, no arrows. Set only by the lane plan (PSX_CITY_SURVEYLANES), from a photograph.</summary>
            public bool lsHatch;
            public ushort lsTurnOnly;

            public Vector2[] pts;    // plan polyline, metres
            public float[] s;        // cumulative arc length per pt
            public float length;

            /// <summary>CHAIN CONTINUITY (WP-11): the road's texture V at arc
            /// position s is (vOff + vDir * s) / RoadVTile, running on along the
            /// chain of mitred through joints, so the dash phase carries across
            /// way splits, decks and tile seams; and the surface age is chosen
            /// once per chain from ageSeed (the chain head's first point). Set by
            /// CityMeshes.ComputeTrims; until then V restarts per edge.</summary>
            public float vOff, vDir = 1f;
            public Vector2 ageSeed;
            public bool hasAgeSeed;

            // Elevation stations, every ~StationStep metres along the edge
            // (solved once at load by CityElevation).
            public float[] stS;      // arc position of each station
            public float[] stY;      // road surface height
            public bool[] stElev;    // true where the road is ON STRUCTURE
                                     // (bridge/overpass): deck mesh, no ground pin
            /// <summary>How much the grade INCREASES at each station (a sag;
            /// never negative), end stations carrying their node's worst arm
            /// pair — measured by CityElevation.MeasureSags. The ground
            /// lattice is straight between its corners and the road bends
            /// here, so the land near a sag is sunk by <see cref="SagAt"/>.</summary>
            public float[] stSag;
            /// <summary>Stations SEATED on a host road: a branch running inside
            /// its host's pavement takes the host's height there, and no raise
            /// may lift it off. Null on an edge with none. See
            /// CityElevation.SeatBranches.</summary>
            public bool[] stSeat;
            public bool SeatedAt(int station) => stSeat != null && stSeat[station];

            /// <summary>THE MEASURED PROFILE (section RPRF, leftover item 1,
            /// 2026-10-03; tools/city/lib/roadprofile.mjs): the road's height
            /// at its own stations from USGS 3DEP lidar, designed offline to
            /// AASHTO curvature (world y). Null on an edge without one (tier 3,
            /// an older file). <see cref="mGround"/>: false where bare earth
            /// could not see the road (a deck, a tunnel, a water span, an
            /// abutment) and the profile was drawn across.</summary>
            public float[] mY;
            public bool[] mGround;
            /// <summary>The measured profile at arc position s (linear between
            /// its own stations, laid evenly over the edge's length).</summary>
            public float MeasuredYAt(float at)
            {
                int n = mY.Length;
                float f = length > 1e-4f ? Mathf.Clamp01(at / length) * (n - 1) : 0f;
                int k = Mathf.Min(n - 2, Mathf.FloorToInt(f));
                if (k < 0) return mY[0];
                return Mathf.LerpUnclamped(mY[k], mY[k + 1], f - k);
            }
            /// <summary>Was the measured profile ON THE GROUND at arc s (the
            /// nearest of its stations)?</summary>
            public bool MeasuredGroundAt(float at)
            {
                int n = mGround.Length;
                int k = length > 1e-4f ? Mathf.Clamp(Mathf.RoundToInt(Mathf.Clamp01(at / length) * (n - 1)), 0, n - 1) : 0;
                return mGround[k];
            }

            /// <summary>How far either side of the centreline the land is
            /// graded to the road. Wider than the pavement so the verge and
            /// the median between two carriageways come out level.</summary>
            public float CorridorHalf => HalfMax + 6.5f;   // off the OSM line on the further side (the line model)

            /// <summary>
            /// THE PAVEMENT EDGE, the one accessor every roadside reader goes
            /// through (WP-14): metres from the OSM centreline out to the drawn
            /// ribbon's edge on <paramref name="side"/> (+1 right of the points'
            /// direction, -1 left; <see cref="SideOf"/>) at arc position
            /// <paramref name="at"/>, from the LINE MODEL (WP-11b, plan A8): a
            /// lane added on ONE side moves the ribbon off its OSM line on that
            /// side, and a taper eases only that side. The roadside section
            /// (CityElevation.Ground and its section), InCut, the land and ground
            /// probes and the play check's run-off all follow it.
            /// </summary>
            public float PaveEdgeM(float at, int side)
            {
                // round 3 (medians): along OSM's normal, which every reader lays it on
                LineModel.ExtentsAlongOsm(this, at, out float eMinus, out float ePlus);
                return side > 0 ? eMinus : ePlus;
            }

            /// <summary>THE LINE MODEL (WP-11b, <see cref="LineModel"/>): the
            /// lanes' centre off the OSM line (+ = left of a->b: TAPR's offset),
            /// the ribbon's full extents either side of the OSM line (plus =
            /// left of a->b, minus = right; the lanes centred on lmOff, each
            /// side with its own shoulder), and the eased one-sided tapers at
            /// its ends (null: none; set by CityMeshes.ComputeTrims).</summary>
            public float lmOff, lmPlus, lmMinus;
            public LineModel.Ease[] lmEase;
            /// <summary>The furthest the ribbon reaches off its OSM line on
            /// either side: the clearance bound for placement that does not
            /// care which side.</summary>
            public float HalfMax => plan != null ? plan.max : lmPlus == 0f && lmMinus == 0f ? width * 0.5f : Mathf.Max(lmPlus, lmMinus);
            /// <summary>(LANES-4, PSX_CITY_SURVEYLANES) THE PLANNED PAVEMENT (CityMeshes.SurveyLanes.cs): where the lane plan
            /// puts this edge's two pavement edges and its lanes, along its length. Null: the rule's edges (the switch off, or
            /// an edge the survey does not cover). Every builder beside a road asks one of these, never the rule's width:
            /// <see cref="PaveEdgeM"/> / LineModel.Extents at an arc, <see cref="HalfMax"/> the furthest reach,
            /// <see cref="PaveHalf"/> for a reader of the ribbon's half width.</summary>
            public CityMeshes.EdgePlan plan;
            /// <summary>The ribbon's half width as a clearance: the plan's furthest edge on a planned edge, else half the
            /// rule's width (exactly the value its readers had).</summary>
            public float PaveHalf => plan != null ? plan.max : width * 0.5f;
            /// <summary>(LANES-4, 12-22) the same at one place: the plan's edge AT arc s, or where the road meets a node. A width read
            /// for one crossing or one junction must be the width there, not the widest the road is anywhere along itself: a side street
            /// was held level across a major road's widest place and had to make its whole curve in what was left.</summary>
            public float PaveHalfAt(float s) => plan != null ? Mathf.Max(plan.P(s), plan.M(s)) : width * 0.5f;
            public float HalfAtNode(int node) => plan != null ? Mathf.Max(plan.AtEnd(a == node, true), plan.AtEnd(a == node, false)) : HalfMax;

            /// <summary>Which side of segment <paramref name="seg"/> a plan
            /// point is on: +1 right of the points' direction, -1 left.</summary>
            public int SideOf(int seg, Vector2 p)
            {
                Vector2 d = pts[seg + 1] - pts[seg], r = p - pts[seg];
                return d.x * r.y - d.y * r.x > 0f ? -1 : 1;
            }
            /// <summary><see cref="SideOf"/> at an arc position.</summary>
            public int SideAt(float at, Vector2 p) => SideOf(SegmentAt(Mathf.Clamp(at, 0f, length), out _), p);

            public Vector2 PointAt(float at)
            {
                at = Mathf.Clamp(at, 0f, length);
                int i = SegmentAt(at, out float t);
                return Vector2.LerpUnclamped(pts[i], pts[i + 1], t);
            }

            public Vector2 TangentAt(float at)
            {
                int i = SegmentAt(Mathf.Clamp(at, 0f, length), out _);
                Vector2 d = pts[i + 1] - pts[i];
                float m = d.magnitude;
                return m > 1e-5f ? d / m : Vector2.up;
            }

            public int SegmentAt(float at, out float t)
            {
                int lo = 0, hi = s.Length - 2;
                while (lo < hi)
                {
                    int mid = (lo + hi + 1) >> 1;
                    if (s[mid] <= at) lo = mid; else hi = mid - 1;
                }
                float seg = s[lo + 1] - s[lo];
                t = seg > 1e-6f ? (at - s[lo]) / seg : 0f;
                return lo;
            }

            /// <summary>THE DRAWN PROFILE (2026-10-25, the owner: "every bump in
            /// the road is angular ... no harsh angles to adjust height,
            /// ever"; CityElevation.VSmooth). The solve's stations are joined by
            /// straight lines, so every station was a grade break. After the
            /// solve has settled, a presentation pass rounds every break with a
            /// vertical curve and leaves the curve here as KNOTS (arc position,
            /// height), close enough that no two segments differ by more than
            /// ~0.45% of grade. Null: the edge needed nothing, and
            /// <see cref="YAt"/> reads the stations. The solve itself never
            /// sees these (they are cleared when it starts, and set after it
            /// has settled).</summary>
            public float[] vS, vY;

            /// <summary>Road surface height at an arc position: the drawn
            /// profile (<see cref="vS"/>) when the presentation pass gave the
            /// edge one, else the solved stations.</summary>
            public float YAt(float at)
            {
                if (vS == null) return StationYAt(at);
                at = Mathf.Clamp(at, 0f, length);
                int lo = 0, hi = vS.Length - 2;
                while (lo < hi)
                {
                    int mid = (lo + hi + 1) >> 1;
                    if (vS[mid] <= at) lo = mid; else hi = mid - 1;
                }
                float seg = vS[lo + 1] - vS[lo];
                float t = seg > 1e-6f ? (at - vS[lo]) / seg : 0f;
                return Mathf.LerpUnclamped(vY[lo], vY[lo + 1], Mathf.Clamp01(t));
            }

            /// <summary>Every knot of the drawn profile strictly inside
            /// (s0 + pad, s1 - pad), into <paramref name="into"/>: a ribbon
            /// sampled at these (and its stations) is the drawn profile
            /// exactly. Adds nothing on an edge without one.</summary>
            public void ProfileKnots(List<float> into, float s0, float s1, float pad)
            {
                if (vS == null) return;
                for (int i = 1; i + 1 < vS.Length; i++)
                    if (vS[i] > s0 + pad && vS[i] < s1 - pad) into.Add(vS[i]);
            }

            /// <summary>The solved stations' height at an arc position,
            /// straight between them: what the solve reads, and the base the
            /// drawn profile is measured from.</summary>
            public float StationYAt(float at)
            {
                at = Mathf.Clamp(at, 0f, length);
                int lo = 0, hi = stS.Length - 2;
                if (hi < 0) return stY.Length > 0 ? stY[0] : 0f;
                while (lo < hi)
                {
                    int mid = (lo + hi + 1) >> 1;
                    if (stS[mid] <= at) lo = mid; else hi = mid - 1;
                }
                float seg = stS[lo + 1] - stS[lo];
                float t = seg > 1e-6f ? (at - stS[lo]) / seg : 0f;
                return Mathf.LerpUnclamped(stY[lo], stY[lo + 1], t);
            }

            /// <summary>
            /// The sag allowance at an arc position: how far a lattice corner
            /// pinned here must sit below the tarmac (beyond the plain sink)
            /// so that no straight lattice chord through a sag within
            /// <see cref="CityElevation.SagChordM"/> rises above the road.
            ///
            /// For one break of dg at distance d, a chord of length C with an
            /// end here overshoots the bent road by at most dg * d (C - d) / C,
            /// and interpolating that allowance between the corners of any
            /// chord or lattice triangle no longer than C covers the overshoot
            /// at every point between them (breaks superpose). Zero on a
            /// straight grade and over a crest.
            /// </summary>
            public float SagAt(float at)
            {
                if (stSag == null || stSag.Length == 0) return 0f;
                at = Mathf.Clamp(at, 0f, length);
                int lo = 0, hi = stS.Length - 2;
                while (lo < hi)
                {
                    int mid = (lo + hi + 1) >> 1;
                    if (stS[mid] <= at) lo = mid; else hi = mid - 1;
                }
                float c = CityElevation.SagChordM, sum = 0f;
                for (int i = lo; i >= 0; i--)
                {
                    float d = at - stS[i];
                    if (d >= c) break;
                    if (stSag[i] > 0f) sum += stSag[i] * d * (c - d) / c;
                }
                for (int i = lo + 1; i < stS.Length; i++)
                {
                    float d = stS[i] - at;
                    if (d >= c) break;
                    if (stSag[i] > 0f) sum += stSag[i] * d * (c - d) / c;
                }
                return sum;
            }

            public bool ElevatedAt(float at)
            {
                if (stS == null || stS.Length == 0) return false;
                at = Mathf.Clamp(at, 0f, length);
                int lo = 0, hi = stS.Length - 2;
                if (hi < 0) return stElev[0];
                while (lo < hi)
                {
                    int mid = (lo + hi + 1) >> 1;
                    if (stS[mid] <= at) lo = mid; else hi = mid - 1;
                }
                return stElev[lo] || stElev[Mathf.Min(lo + 1, stElev.Length - 1)];
            }
        }

        public class Water
        {
            public string name;
            public float width;
            /// <summary>WATR's kind: 0 a creek (a water sheet, and every road
            /// over it is a water span), 1 a lake (a closed ring), 2 a RAVINE
            /// (WP-04b: a small stream the ground is carved for, with no water
            /// and no span; a road over one keeps its embankment). Ravines
            /// live in their own spatial hash (<see cref="RavineSegsInRect"/>),
            /// so everything that avoids water still sees only creeks and
            /// lakes.</summary>
            public int kind;
            public bool lake, ravine;
            public Vector2[] pts;
            /// <summary>Arc length at each point (for the bed).</summary>
            public float[] s;
            public float length;
            public float surfaceY; // solved by CityElevation (flat per lake)
            /// <summary>Section WBED (WP-04b; null in older data): the bed,
            /// metres ASL, every <see cref="bedStep"/> m along
            /// <see cref="pts"/> from its first point (the last sample at its
            /// end); a lake's single value is its level. CityElevation turns
            /// it into <see cref="bedY"/>, metres above the datum.</summary>
            public float[] bedASL;
            public float bedStep;
            public float[] bedY;
            public Vector2 bbMin, bbMax;
            /// <summary>A lake's edges by band of <see cref="LakeRowM"/> of z,
            /// for <see cref="LakeContains"/>.</summary>
            public int[][] rowEdges;
        }

        /// <summary>A grade separation: <c>over</c> crosses above
        /// <c>under</c> at <c>at</c>. <c>forced</c> means OSM said so (a
        /// layer, bridge or tunnel tag); the rest were decided by class.</summary>
        public struct Crossing { public int over, under; public Vector2 at; public bool forced; }
        public struct WaterSpan { public int edge; public float s0, s1; }

        /// <summary>A race route through the graph: an ordered chain of edges,
        /// each driven forward (+1) or backward (-1) along its own points.</summary>
        public class Route
        {
            public string id, name;
            public bool loop, oneway;
            public float roadWidth;
            public int speedKmh;
            public float lengthM, startM, finishM;
            public int[] edges;
            public sbyte[] dirs;
        }

        /// <summary>One real building from OSM, as the tile builder wants it:
        /// a counter-clockwise footprint, a height, a facade style and the
        /// oriented box round it (for the roof ridge and the collider).</summary>
        public class Footprint
        {
            public Vector2[] pts;      // counter-clockwise in map view
            public float h;
            public byte style;         // 0 glass, 1 mid, 2 brick, 3 house, 4 shops
            public bool gable;
            /// <summary>PBLD v2 (Uptown B1): what OSM says the facade is.
            /// use 0 unknown, 1 office, 2 residential, 3 civic; mat 0
            /// untagged, 1 glass, 2 brick, 3 stone/concrete, 4 metal, 5 wood;
            /// colour.a 255 only where building:colour was tagged.</summary>
            public byte use, mat;
            /// <summary>Facade structure (2026-10-16): the measured rhythm of
            /// its walls (ref_looks.py --rhythm): 0 unknown, 1 vertical,
            /// 2 horizontal, 3 a punched grid.</summary>
            public byte rhythm;
            public Color32 colour;
            /// <summary>PBLD v3 (Uptown B2): OSM building:part. A HIDDEN
            /// outline is drawn by its parts (it stays for occupancy, its h
            /// raised to the tallest part); a PART stands from
            /// <see cref="minH"/> to h above its <see cref="outline"/>'s
            /// ground and wears that outline's look; NOSWAP keeps parts,
            /// their outlines and the landmarks out of the pack-tower swap.
            /// roof 0 flat, 1 pyramidal, 2 dome, 3 round (barrel), 4 skillion,
            /// 5 gabled (ridge along the long axis); roofH its height, roofDir
            /// the skillion's fall (compass degrees, -1 across the short
            /// axis). landmark: the exporter's neutral table (lib/parts.mjs),
            /// 0 none.</summary>
            public bool hidden, part, noSwap;
            public byte roof, landmark;
            public float minH, roofH;
            public short roofDir = -1;
            public int outline = -1;
            /// <summary>A block of flats (CityMeshes.Flats.cs): 0 none, else its complex's walls; the complex's place.</summary>
            public byte flats;
            public Vector2 flatsAt;
            /// <summary>Its class before a corrected height changed it (CityMeshes.Feet.cs; 255: never changed), and whether that
            /// correction gave it its use. The roads, kerbs, walks, lots and lawns go on reading the building as it was: a height
            /// never moves a road.</summary>
            public byte wasStyle = 255;
            public bool feetUse;
            /// <summary>The use its row had before that (0 none): what its apron and its yard go on being laid for (CityMeshes.Ground2.cs).</summary>
            public byte feetUse0;
            /// <summary>A house to the GROUND (walks, kerbs, yards, pads): <see cref="style"/> 3 before any corrected height.</summary>
            public bool GroundHouse => (wasStyle == 255 ? style : wasStyle) == 3;
            /// <summary>Its height before the correction (0: never changed), and the pack tower that height would have stood on its lot
            /// (CityBuildings.SubstituteTowers): gone with the height, but the ground under it stays laid as for one.</summary>
            public float feetH0;
            public byte propGround;
            public bool GroundProp => propKind != 0 || propGround != 0;
            /// <summary>A parking deck's covered storeys (CityMeshes.DfApply, PSX_CITY_DECKKIT); 0: not one, or drawn as before.</summary>
            public byte deck;
            public Vector2 centre;     // OBB centre
            public Vector2 u;          // OBB long axis, unit
            public float hu, hv;       // OBB half extents along u and across it
            /// <summary>A CityProps tower stands on this lot instead of an
            /// extruded prism (CityBuildings decides). 0 = none.</summary>
            public byte propKind;
            /// <summary>City fuel r1: a filling station's model stands IN PLACE
            /// of this box (OSM's own canopy or kiosk, CityStations.Install):
            /// hidden as well, and unlike an outline drawn by its parts it is
            /// not there at all - no prism, no lot pad, no wall to keep clear
            /// of, no window lit after dark.</summary>
            public bool replaced;
        }

        public string attribution;
        /// <summary>The graph hash the file carries (section GHSH), checked
        /// against <see cref="GraphHashOf"/> at parse; see
        /// <see cref="GraphHashMatches"/>.</summary>
        public uint graphHash;
        /// <summary>THE LISTS' NUMBERS (12-25). The hand lists of junctions and streets, the height order, the refuges and the track files name nodes
        /// and edges by the numbers of ONE export. An export that only puts streets BEHIND those (tools/city/reopened_ways.json) keeps every number, and
        /// the file proves it: the hash of its first <see cref="ListsEdges"/> edges is still that export's. Then these three are that export's; for any
        /// other map they are the map's own.</summary>
        public uint listHash; public int listEdges, listNodes;
        /// <summary>SECTION BEND (12-26): the file was made from another one by moving the lines of some streets onto the road (tools of LANES 145; numbers, ends' owners and
        /// order untouched). Whole graph's hash of that file and of this one, then the same for the first <see cref="ListsEdges"/> streets. GHSH keeps the old number, so
        /// everything made for the streets' numbers still holds; what is measured in meters along a moved street is up to a few meters off there.</summary>
        uint[] bend;
        const uint ListsHash = 0xb2aa3453u; const int ListsEdges = 25560, ListsNodes = 20567;
        /// <summary>The same first 25,560 streets in the file with 25,574 (12-25): each has its own number and its own two nodes, but eight dead ends that go on now
        /// (25121, 25204, 25279, 25402, 25411, 25421, 25422, 25454) end up to 0.85 m elsewhere, and the hash counts their lengths. One list names one of them (the strip on 25421, 24 m along it, which checks its own place).
        /// Without this second number every list was dead on that file: refuges, medians, street mouths, forks, race tracks.</summary>
        const uint ListsHashOn = 0xaa75d3b5u;
        /// <summary>False when the recomputed hash disagreed with GHSH (logged
        /// as an error at parse; CityAudit fails on it).</summary>
        public bool GraphHashMatches { get; private set; }
        public Vector2 uptown;
        public Vector2[] nodes;
        public float[] nodeY;
        public int[] nodeControl;         // 0 none, 1 yield, 2 stop, 4 signal
        public Edge[] edges;
        public List<int>[] nodeEdges;     // edges touching each node
        /// <summary>Section TAPR's lane-count changes (null in older data):
        /// the line model's taper lengths.</summary>
        public LineModel.Tapr[] tapr;
        /// <summary>Section SPLT's splits (null in older data): the line
        /// model's median tapers.</summary>
        public LineModel.Split[] splt;
        /// <summary>A tagged control node (section TAGN): its OSM node id, the
        /// way it was found on, its kind (4 signal, 2 stop, 1 give way) and
        /// where it lies on the graph now (edge index, arc position).</summary>
        public struct Tagged { public ulong nodeId; public uint wayId; public byte kind; public int edge; public float s; }
        /// <summary>Section TAGN's control nodes (null in older data): one per
        /// (node, way), so a junction node two ways share is listed twice.</summary>
        public Tagged[] tagged;
        public Water[] waters;
        public Crossing[] crossings;
        public WaterSpan[] wspans;
        /// <summary>Section BRST (plan B1; null in older data): the water
        /// spans (by index into <see cref="wspans"/>) whose middle is within
        /// 15 m of an OSM tunnel=culvert line - a creek OSM says is PIPED under
        /// the road (owner Q8). Empty from plan B2 on: such a creek has no
        /// span any more (<see cref="creekCulverts"/>), and a span left is a
        /// bridge. The culvert's way.</summary>
        /// <summary>Roads pass L8 (section TURN; null in older data): a
        /// turning circle or loop OSM tags at a dead end - the node, the kind
        /// (0 circle, 1 loop) and the bulb's radius.</summary>
        public struct Turn { public int node; public byte kind; public float r; }
        public Turn[] turns;
        /// <summary>Roads pass L8 (section LOTS; null in older data): a surface
        /// parking lot - its ring (anticlockwise, the road bands taken out),
        /// its plan box (x0, z0, x1, z1), the stall rows' direction u, and its
        /// stall runs (each run's first separator foot and stall count; the
        /// separators stand 2.74 m apart along u and run 5.49 m along u's left).
        /// Leftover item 4 (LOTS v2): each run has its own direction
        /// <see cref="runU"/> (the stall rows stand along their OSM aisle,
        /// so one lot holds several), and a lot has HOLES - its OSM inner
        /// rings and the buildings inside it (kind 0: the ground shows) and
        /// its islands (kind 1: raised curbed grass, at a row's end against
        /// the lot's edge or where OSM maps one).</summary>
        public sealed class Lot
        {
            public Vector2[] ring; public Vector4 box; public Vector2 u; public Vector2[] runFoot; public byte[] runN;
            public Vector2[] runU;
            public Vector2[][] holes = System.Array.Empty<Vector2[]>();
            public byte[] holeKind = System.Array.Empty<byte>();
            /// <summary>A lot made of an OSM parking aisle alone (no lot polygon
            /// within reach): paved, no stalls.</summary>
            public bool aisleOnly;
            /// <summary>(DRIVES-1221, PSX_CITY_SURVEYLOTS) 0 the game's own; 1 the county's surveyed commercial paving
            /// (the lots' asphalt), 2 a surveyed driveway (the ground's pavement concrete).</summary>
            public byte survey;
            /// <summary>(GROUND-143) a filler of the lot plan (tools/city/soft_lots.py): the needle of grass between two pieces of paving; paved only where grass would lie.</summary>
            public bool filler;
        }
        public Lot[] lots;
        /// <summary>(DRIVES-1221) The survey's paving polygons are <see cref="lots"/> from here on; -1 none.</summary>
        public int surveyLotsFrom = -1;
        /// <summary>Roads pass L8 (section LENT): a lot's entrance - the street
        /// edge, the arc position, the side (+1 left of a->b) and half width.</summary>
        public struct LotEntrance { public int edge; public float s; public sbyte side; public float half; }
        public LotEntrance[] lotEntrances;
        /// <summary>Section FRNT (road-logic topology, 2026-10-29;
        /// tools/city/lib/frontier.mjs): per node, why the DATA stops there
        /// while the real road goes on - 1 outside the beltway box the
        /// arterials were fetched by, 2 minor streets not fetched there, 4 it
        /// goes on as a way the exporter drops (toll lanes, unnamed service,
        /// private), 8 a one-way into what the map lacks; 0 = none. Null in
        /// older data. Traffic leaves the map at a frontier instead of
        /// stopping at the end of the data; the census counts it as the
        /// data's edge.</summary>
        public byte[] nodeFrontier;
        public bool Frontier(int n) => nodeFrontier != null && n >= 0 && n < nodeFrontier.Length && nodeFrontier[n] != 0;
        /// <summary>Edges carrying a measured profile (section RPRF; 0 in
        /// older data). See <see cref="Edge.mY"/>.</summary>
        public int measuredEdges;
        public bool[] culvertSpan;
        public uint[] culvertWay;
        /// <summary>Section CULV (plan B2, owner Q8; null in older data): the
        /// road crossings of a creek OSM pipes under the road. Such a crossing
        /// has no span (no deck, no parapets: the road keeps its embankment);
        /// the creek line runs on under the road's fill, as a ravine's does,
        /// <see cref="CityElevation"/> holds the road over the pipe's cover and
        /// <see cref="CityCulverts"/> stands each end where the fill meets the
        /// channel. Layout: tools/city/lib/citydata.mjs.</summary>
        public CulvertCrossing[] creekCulverts;
        public struct CulvertCrossing
        {
            /// <summary>The OSM culvert line's way id.</summary>
            public uint way;
            /// <summary>The creek (index into <see cref="waters"/>) and its
            /// arc at the crossing; the road and its arc there.</summary>
            public int water, edge;
            public float ws, s;
            /// <summary>The half length along the road it is held over the
            /// pipe's cover; the creek's bed at the crossing (metres ASL).</summary>
            public float halfAlong, bedASL;
        }
        /// <summary>Section BRST's twin-deck overrides by way pair
        /// (<see cref="DeckPairs.WayKey"/>): true FORCE one structure, false
        /// NEVER. Null when none.</summary>
        public Dictionary<long, bool> deckOverrides;
        /// <summary>THE TWIN-DECK TABLE (plan B1, <see cref="DeckPairs.Build"/>
        /// at load): every pair of parallel decks and whether they are one
        /// structure; each edge's pairs and its unions (indices into
        /// <see cref="deckPairs"/>; null for an edge in none).</summary>
        public DeckPairs.Pair[] deckPairs;
        public int[][] deckPairsOf, deckUnionsOf;
        public Route[] routes;
        public Footprint[] footprints = new Footprint[0];
        /// <summary>Where footprint data exists. Inside it the procedural
        /// frontage pass stands down: the real buildings are the buildings.</summary>
        public Rect footprintBounds;

        /// <summary>City fuel r1: the filling stations (charlotte_fuel.bytes,
        /// <see cref="CityStations"/>), installed at the end of
        /// <see cref="Parse"/>: their lots, driveways and aisles are in
        /// <see cref="lots"/> from <see cref="stationLotsFrom"/> on, their curb
        /// cuts in <see cref="lotEntrances"/>, the boxes they replace hidden.
        /// Placed stations only; empty without the file.</summary>
        public CityStations.Station[] stations = System.Array.Empty<CityStations.Station>();
        /// <summary>The first of <see cref="lots"/> a station added (every OSM
        /// lot is before it); -1 with none.</summary>
        public int stationLotsFrom = -1;
        /// <summary>The stations' file was made for another graph (its curb
        /// cuts were re-found from their world positions; logged at load).</summary>
        public bool stationsStale;

        // ---- spatial hash over edge SEGMENTS ------------------------------
        public const float Cell = 64f;
        /// <summary>The roads' (edge, segment) pairs by 64 m cell. A
        /// <see cref="CellIndex"/> since WP-04: as a List per cell (about
        /// 100,000 of them) it held several MB of the heap, which paid for the
        /// water's own index.</summary>
        readonly CellIndex segCells = new CellIndex(Cell);
        // Entries pack (edge << 12 | segment) — supports 4096 segments per edge.
        static long CellKey(int cx, int cz) => ((long)cx << 24) ^ (cz & 0xFFFFFF);
        public static int PackSeg(int edge, int seg) => (edge << 12) | seg;

        /// <summary>The water's (water, segment) pairs by cell: creeks and
        /// lake shores on <see cref="Cell"/>, ravines on
        /// <see cref="RavineCell"/> (WP-04b).</summary>
        readonly CellIndex waterCells = new CellIndex(Cell);
        readonly CellIndex ravineCells = new CellIndex(RavineCell);

        /// <summary>
        /// A frozen cell -> entries index, built once from (cell, entry) pairs:
        /// one exact-size dictionary from a cell to its slot, and each slot's
        /// entries as a range of one flat array. STABLE: a cell's entries come
        /// back in the order they were added, as they did from the List per
        /// cell this replaced (the ground sums what it finds in that order).
        /// </summary>
        sealed class CellIndex
        {
            readonly float cell;
            List<long> keys = new List<long>(1024);
            List<int> vals = new List<int>(1024);
            Dictionary<long, int> slots = new Dictionary<long, int>();
            int[] starts = { 0 };
            int[] entries = System.Array.Empty<int>();
            public CellIndex(float cell) { this.cell = cell; }
            public int CellCount => starts.Length - 1;
            public int EntryCount => entries.Length;
            public void Add(long key, int val) { keys.Add(key); vals.Add(val); }
            public void Freeze()
            {
                int n = keys.Count;
                var slotOf = new int[n];
                var counts = new List<int>(n / 2 + 1);
                slots = new Dictionary<long, int>();
                for (int i = 0; i < n; i++)
                {
                    if (!slots.TryGetValue(keys[i], out int s)) { s = counts.Count; slots[keys[i]] = s; counts.Add(0); }
                    slotOf[i] = s;
                    counts[s]++;
                }
                starts = new int[counts.Count + 1];
                for (int s = 0; s < counts.Count; s++) starts[s + 1] = starts[s] + counts[s];
                var cursor = (int[])starts.Clone();
                entries = new int[n];
                for (int i = 0; i < n; i++) entries[cursor[slotOf[i]]++] = vals[i];
                slots.TrimExcess();
                keys = null; vals = null;
            }
            public void Query(Vector2 min, Vector2 max, HashSet<int> outSegs)
            {
                int x0 = Mathf.FloorToInt(min.x / cell), x1 = Mathf.FloorToInt(max.x / cell);
                int z0 = Mathf.FloorToInt(min.y / cell), z1 = Mathf.FloorToInt(max.y / cell);
                for (int cx = x0; cx <= x1; cx++)
                    for (int cz = z0; cz <= z1; cz++)
                        if (slots.TryGetValue(CellKey(cx, cz), out int s))
                            for (int i = starts[s], end = starts[s + 1]; i < end; i++) outSegs.Add(entries[i]);
            }
            /// <summary>The same, keeping only road segments whose box meets
            /// the rectangle (<see cref="CityMap.EdgeSegsNear"/>).</summary>
            public void Query(Vector2 min, Vector2 max, HashSet<int> outSegs, CityMap map)
            {
                int x0 = Mathf.FloorToInt(min.x / cell), x1 = Mathf.FloorToInt(max.x / cell);
                int z0 = Mathf.FloorToInt(min.y / cell), z1 = Mathf.FloorToInt(max.y / cell);
                for (int cx = x0; cx <= x1; cx++)
                    for (int cz = z0; cz <= z1; cz++)
                        if (slots.TryGetValue(CellKey(cx, cz), out int s))
                            for (int i = starts[s], end = starts[s + 1]; i < end; i++)
                                if (map.SegMeets(entries[i], min, max)) outSegs.Add(entries[i]);
            }
        }
        /// <summary>Ravines hash on coarser cells: 1,545 small streams on
        /// 64 m cells were 29,000 lists; only the ground carve and
        /// <see cref="NearRavine"/> ask.</summary>
        public const float RavineCell = 128f;
        /// <summary>The lakes' indices in <see cref="waters"/>.</summary>
        public int[] lakes = new int[0];
        /// <summary>WP-25: the lakes (and the 1,231 ponds) whose
        /// bounds reach each <see cref="LakeCell"/> cell, so the ground
        /// function and <see cref="InLake"/> test the few near a point
        /// instead of every one.</summary>
        readonly Dictionary<long, int[]> lakeCells = new Dictionary<long, int[]>();
        public const float LakeCell = 256f;
        static readonly int[] NoLakes = new int[0];
        /// <summary>The lakes whose bounds reach p's <see cref="LakeCell"/>
        /// cell (a superset of those containing p).</summary>
        public int[] LakesAt(Vector2 p) =>
            lakeCells.TryGetValue(FootKey(Mathf.FloorToInt(p.x / LakeCell), Mathf.FloorToInt(p.y / LakeCell)), out var l) ? l : NoLakes;
        /// <summary>Band height of a lake's edge index.</summary>
        public const float LakeRowM = 32f;
        readonly Dictionary<long, List<int>> footCells = new Dictionary<long, List<int>>();
        public const float FootCell = 256f;   // one bucket per tile
        static long FootKey(int tx, int tz) => ((long)tx << 24) ^ (tz & 0xFFFFFF);
        /// <summary>How far each footprint's farthest corner stands from the
        /// centre it is bucketed by (parallel to <see cref="footprints"/>),
        /// the most of that over each bucket, and over the whole map (186.9 m
        /// on charlotte_bld: a building that big, centred in the NEXT bucket,
        /// still covers this one). Measured off the corners themselves, not
        /// the oriented box, because a degenerate footprint's box falls back
        /// to a 1 m square at its first corner. Set once in BuildHashes, for
        /// <see cref="FootprintClear"/>.</summary>
        float[] footReach = new float[0];
        readonly Dictionary<long, float> footCellReach = new Dictionary<long, float>();
        float footMaxReach;

        static CityMap loaded;
        /// <summary>(JUNCTION-1219) The map once it is wholly loaded and solved; null while the first load is still running.</summary>
        public static CityMap Loaded => loaded;
        /// <summary>The parsed map, loaded once per process. Synchronous
        /// Resources.Load of a TextAsset's bytes — the one loading path this
        /// project trusts on WebGL.</summary>
        public static CityMap Get()
        {
            while (!Step()) { }
            return loaded;
        }

        /// <summary>(loadheights 12-24) The load, a part at a time, for a loading screen (<see cref="SceneGate"/>): true once
        /// the map is there (or its data is missing: <see cref="Loaded"/> is null then). <see cref="Get"/> runs whatever
        /// is left of it at once, so a caller in between is served as before. The parts and their order are the same
        /// either way, and so is every bit of the result.</summary>
        public static bool Step()
        {
            if (loaded != null) return true;
            // (12-26) asked for from inside its own load: null, as before, but the load goes on. (Until then the call ended the
            // running load and the next one began it anew, within the first: a bake loaded the city 84 times and never ended.)
            if (stepping) { if (!steppingSaid) { steppingSaid = true; Debug.LogWarning("[City] the map was asked for while it is being loaded, the caller gets none: " + System.Environment.StackTrace); } return true; }
            if (loading == null) loading = LoadSteps();
            bool more = false; stepping = true;
            try { more = loading.MoveNext(); }
            finally { stepping = false; if (!more) loading = null; }
            return !more;
        }
        static bool stepping, steppingSaid;
        /// <summary>The map whose heights are being worked out (its graph is whole), for a rule that needs its map and is called from there; null otherwise.</summary>
        internal static CityMap InWork { get; private set; }
        static System.Collections.IEnumerator loading;
        static System.Collections.IEnumerator LoadSteps()
        {
            var ta = CharlotteData.Load("charlotte_city");
            if (ta == null) { Debug.LogError("charlotte_city.bytes missing from Resources — run tools/city/export_osm.mjs"); yield break; }
            var bld = CharlotteData.Load("charlotte_bld");
            CityMap map = null;
            var parts = ParseSteps(ta.bytes, bld != null ? bld.bytes : null, m => map = m);
            while (parts.MoveNext()) yield return null;
            loaded = map;
            Resources.UnloadAsset(ta);
            if (bld != null) Resources.UnloadAsset(bld);
        }

        /// <summary>What the last <see cref="Parse"/> cost, milliseconds: the
        /// bytes into the graph, footprints and hashes; and the elevation
        /// solve after it. For the FPS overlay's budget and CityBudgetProbe.</summary>
        public static float LastParseMs { get; private set; }
        public static float LastSolveMs { get; private set; }

        public static CityMap Parse(byte[] city, byte[] bld)
        {
            CityMap map = null;
            var parts = ParseSteps(city, bld, m => map = m);
            while (parts.MoveNext()) { }
            return map;
        }

        /// <summary>The graph out of its file: every section, and the graph's hash checked.</summary>
        static System.Collections.IEnumerator ReadGraphSteps(byte[] city, Action<CityMap> done)
        {
            var map = new CityMap();
            using (var r = new BinaryReader(new MemoryStream(city)))
            {
                if (r.ReadUInt32() != MagicCity) throw new Exception("charlotte_city.bytes: bad magic");
                int version = r.ReadInt32();
                if (version != CityVersion) throw new Exception("charlotte_city.bytes: version " + version + " (reader expects " + CityVersion + ": re-export with tools/city/export_osm.mjs)");
                // The section table. Unknown tags are skipped; a missing one
                // is an error, as is a section read short or long.
                int nsec = r.ReadInt32();
                var table = new Dictionary<uint, (int offset, int length)>(nsec);
                for (int i = 0; i < nsec; i++)
                {
                    uint tag = r.ReadUInt32();
                    int off = r.ReadInt32(), len = r.ReadInt32();
                    if (off < 0 || len < 0 || (long)off + len > city.Length) throw new Exception("charlotte_city.bytes: a section runs past the end");
                    table[tag] = (off, len);
                }
                bool Has(string t) => table.ContainsKey(Tag(t));
                void Open(string t)
                {
                    if (!table.TryGetValue(Tag(t), out var sec)) throw new Exception("charlotte_city.bytes: no " + t + " section");
                    r.BaseStream.Position = sec.offset;
                }
                void Close(string t)
                {
                    var sec = table[Tag(t)];
                    if (r.BaseStream.Position != sec.offset + sec.length)
                        throw new Exception("charlotte_city.bytes: section " + t + " read " + (r.BaseStream.Position - sec.offset) + " of " + sec.length + " bytes");
                }

                Open("META");
                map.attribution = r.ReadString();
                map.uptown = new Vector2(r.ReadSingle(), r.ReadSingle()) * LayoutScale;
                Close("META");

                Open("NODE");
                int nn = r.ReadInt32();
                map.nodes = new Vector2[nn];
                map.nodeControl = new int[nn];
                for (int i = 0; i < nn; i++)
                {
                    map.nodes[i] = new Vector2(r.ReadSingle(), r.ReadSingle()) * LayoutScale;
                    map.nodeControl[i] = r.ReadByte();
                }
                Close("NODE");

                Open("NAME");
                int ns = r.ReadInt32();
                var names = new string[ns];
                for (int i = 0; i < ns; i++) names[i] = r.ReadString();
                Close("NAME");

                // EDGE holds each edge's record and its point COUNT; the
                // points themselves are in PNTS, every edge's in edge order.
                Open("EDGE");
                int ne = r.ReadInt32();
                var pointCount = new int[ne];
                map.edges = new Edge[ne];
                map.nodeEdges = new List<int>[nn];
                for (int i = 0; i < nn; i++) map.nodeEdges[i] = new List<int>(3);
                for (int i = 0; i < ne; i++)
                {
                    var e = new Edge { index = i };
                    e.a = r.ReadInt32(); e.b = r.ReadInt32();
                    e.name = names[r.ReadInt32()];
                    e.cls = r.ReadByte();
                    int flags = r.ReadByte();
                    e.link = (flags & 1) != 0;
                    e.oneway = (flags & 2) != 0;
                    e.bridge = (flags & 4) != 0;
                    e.tunnel = (flags & 8) != 0;
                    e.turnLane = (flags & 16) != 0;
                    e.roundabout = (flags & 32) != 0;
                    e.lanes = Mathf.Max(1, r.ReadByte());
                    e.layer = r.ReadSByte();
                    r.ReadSingle();                       // the exporter's width: superseded by the profile
                    e.shl = r.ReadSingle(); e.shr = r.ReadSingle();
                    e.speedKmh = r.ReadByte();
                    e.wayId = r.ReadUInt32();
                    e.profile = RoadProfiles.IndexFor(e.cls, e.link, e.oneway, e.lanes, e.turnLane);
                    var prof = RoadProfiles.All[e.profile];
                    e.width = prof.Width;
                    e.shl = prof.shl; e.shr = prof.shr;
                    pointCount[i] = r.ReadUInt16();
                    map.edges[i] = e;
                    if (e.a >= 0 && e.a < nn) map.nodeEdges[e.a].Add(i);
                    if (e.b >= 0 && e.b < nn) map.nodeEdges[e.b].Add(i);
                }
                Close("EDGE");

                Open("PNTS");
                int totalPts = r.ReadInt32();
                long sumPts = 0;
                for (int i = 0; i < ne; i++) sumPts += pointCount[i];
                if (sumPts != totalPts) throw new Exception("charlotte_city.bytes: PNTS holds " + totalPts + " points, the edges " + sumPts);
                for (int i = 0; i < ne; i++)
                {
                    var e = map.edges[i];
                    int np = pointCount[i];
                    e.pts = new Vector2[np];
                    e.s = new float[np];
                    for (int p = 0; p < np; p++)
                        e.pts[p] = new Vector2(r.ReadSingle(), r.ReadSingle()) * LayoutScale;
                    float acc = 0f;
                    for (int p = 1; p < np; p++)
                    {
                        acc += Vector2.Distance(e.pts[p - 1], e.pts[p]);
                        e.s[p] = acc;
                    }
                    e.length = acc;
                }
                Close("PNTS");

                Open("WATR");
                int nw = r.ReadInt32();
                map.waters = new Water[nw];
                for (int i = 0; i < nw; i++)
                {
                    var w = new Water();
                    w.name = names[r.ReadInt32()];
                    float wid = r.ReadSingle();
                    w.kind = r.ReadByte();
                    w.lake = w.kind == 1; w.ravine = w.kind == 2;
                    // a ravine is a channel a metre or two wide; a creek at
                    // least four, as before
                    w.width = w.ravine ? Mathf.Max(1f, wid) : Mathf.Max(4f, wid);
                    int np = r.ReadInt32();
                    w.pts = new Vector2[np];
                    var mn = new Vector2(float.MaxValue, float.MaxValue);
                    var mx = new Vector2(float.MinValue, float.MinValue);
                    for (int p = 0; p < np; p++)
                    {
                        w.pts[p] = new Vector2(r.ReadSingle(), r.ReadSingle()) * LayoutScale;
                        mn = Vector2.Min(mn, w.pts[p]); mx = Vector2.Max(mx, w.pts[p]);
                    }
                    w.bbMin = mn; w.bbMax = mx;
                    w.s = new float[np];
                    for (int p = 1; p < np; p++) w.s[p] = w.s[p - 1] + Vector2.Distance(w.pts[p - 1], w.pts[p]);
                    w.length = np > 0 ? w.s[np - 1] : 0f;
                    map.waters[i] = w;
                }
                Close("WATR");

                // WBED (WP-04b): the beds, if this export has them. Layout in
                // tools/city/lib/citydata.mjs: u32 n | f32 base | f32 scale |
                // per water { u32 m; f32 step; u16 first; (m-1) x i16 step }.
                if (Has("WBED"))
                {
                    Open("WBED");
                    int nb = r.ReadInt32();
                    if (nb != nw) throw new Exception("charlotte_city.bytes: WBED has " + nb + " beds for " + nw + " waters");
                    float bedBase = r.ReadSingle(), bedScale = r.ReadSingle();
                    for (int i = 0; i < nw; i++)
                    {
                        int m = r.ReadInt32();
                        float step = r.ReadSingle() * LayoutScale;
                        var bed = new float[m];
                        int u = 0;
                        for (int k = 0; k < m; k++)
                        {
                            u = k == 0 ? r.ReadUInt16() : u + r.ReadInt16();
                            bed[k] = bedBase + u * bedScale;
                        }
                        map.waters[i].bedASL = m > 0 ? bed : null;
                        map.waters[i].bedStep = step;
                    }
                    Close("WBED");
                }

                Open("XING");
                int nc = r.ReadInt32();
                map.crossings = new Crossing[nc];
                for (int i = 0; i < nc; i++)
                    map.crossings[i] = new Crossing
                    {
                        over = r.ReadInt32(), under = r.ReadInt32(),
                        at = new Vector2(r.ReadSingle(), r.ReadSingle()) * LayoutScale,
                        forced = r.ReadByte() != 0,
                    };
                Close("XING");

                Open("SPAN");
                int nws = r.ReadInt32();
                map.wspans = new WaterSpan[nws];
                for (int i = 0; i < nws; i++)
                    map.wspans[i] = new WaterSpan
                    {
                        edge = r.ReadInt32(),
                        s0 = r.ReadSingle() * LayoutScale,
                        s1 = r.ReadSingle() * LayoutScale,
                    };
                Close("SPAN");

                Open("ROUT");
                int nr = r.ReadInt32();
                map.routes = new Route[nr];
                for (int i = 0; i < nr; i++)
                {
                    var rt = new Route();
                    rt.id = r.ReadString(); rt.name = r.ReadString();
                    rt.loop = r.ReadByte() != 0; rt.oneway = r.ReadByte() != 0;
                    rt.roadWidth = r.ReadSingle(); rt.speedKmh = r.ReadByte();
                    rt.lengthM = r.ReadSingle() * LayoutScale;
                    rt.startM = r.ReadSingle() * LayoutScale;
                    rt.finishM = r.ReadSingle() * LayoutScale;
                    int n = r.ReadInt32();
                    rt.edges = new int[n]; rt.dirs = new sbyte[n];
                    for (int k = 0; k < n; k++) { rt.edges[k] = r.ReadInt32(); rt.dirs[k] = r.ReadSByte(); }
                    map.routes[i] = rt;
                }
                Close("ROUT");

                Open("GHSH");
                map.graphHash = r.ReadUInt32();
                Close("GHSH");
                map.bend = null;
                if (Has("BEND")) { Open("BEND"); map.bend = new[] { r.ReadUInt32(), r.ReadUInt32(), r.ReadUInt32(), r.ReadUInt32() }; Close("BEND"); }
                ListsOf(map);   // (LANES-144) here and not at the end: the line model (LineModel.Init below) already asks its lists. At the end, Beatties Ford Road's 18 pieces had been drawn without theirs

                // TAPR (WP-10; read by the line model, WP-11b): every lane-count
                // change, then every edge's ribbon offset off its OSM line.
                // Layout: tools/city/export_osm.mjs, section TAPR.
                float[] taprOff = null;
                if (Has("TAPR"))
                {
                    Open("TAPR");
                    int nt = r.ReadInt32();
                    map.tapr = new LineModel.Tapr[nt];
                    for (int i = 0; i < nt; i++)
                        map.tapr[i] = new LineModel.Tapr
                        {
                            edge = r.ReadInt32(), end = r.ReadByte(), side = r.ReadByte(), src = r.ReadByte(), flags = r.ReadByte(),
                            dw = r.ReadSingle(), len = r.ReadSingle() * LayoutScale,
                            room = r.ReadSingle() * LayoutScale, off = r.ReadSingle(),
                        };
                    int no = r.ReadInt32();
                    taprOff = new float[ne];
                    for (int i = 0; i < no; i++)
                    {
                        int ei = r.ReadInt32();
                        float o0 = r.ReadSingle(), o1 = r.ReadSingle();
                        r.ReadSingle(); r.ReadSingle();   // t0, t1: since the WP-10 review the offset holds along the edge
                        if (ei >= 0 && ei < ne) taprOff[ei] = 0.5f * (o0 + o1);
                    }
                    Close("TAPR");
                }
                // TAGN (WP-10): the OSM control nodes (signals, stops, give
                // ways) resolved on the RAW ways, and where they lie now:
                // (edge, s). Read by CitySignals. Layout: export_osm.mjs, TAGN.
                if (Has("TAGN"))
                {
                    Open("TAGN");
                    int ntg = r.ReadInt32();
                    map.tagged = new Tagged[ntg];
                    for (int i = 0; i < ntg; i++)
                    {
                        uint lo = r.ReadUInt32(), hi = r.ReadUInt32();
                        var t = new Tagged { nodeId = ((ulong)hi << 32) | lo, wayId = r.ReadUInt32(), kind = r.ReadByte() };
                        r.ReadSingle();                   // the raw distance along the way
                        t.edge = r.ReadInt32();
                        t.s = r.ReadSingle() * LayoutScale;
                        map.tagged[i] = t;
                    }
                    Close("TAGN");
                }
                if (Has("SPLT"))
                {
                    Open("SPLT");
                    int nsp = r.ReadInt32();
                    map.splt = new LineModel.Split[nsp];
                    for (int i = 0; i < nsp; i++)
                        map.splt[i] = new LineModel.Split
                        {
                            node = r.ReadInt32(), u = r.ReadInt32(), a = r.ReadInt32(), b = r.ReadInt32(),
                            offA = r.ReadSingle() * LayoutScale, offB = r.ReadSingle() * LayoutScale, rate = r.ReadSingle(),
                        };
                    Close("SPLT");
                }
                // BRST (plan B1): the bridges' OSM outlines, the water spans a
                // culvert claims (owner Q8), the twin-deck overrides. Layout:
                // tools/city/lib/citydata.mjs.
                if (Has("BRST"))
                {
                    Open("BRST");
                    int nb = r.ReadInt32();
                    for (int i = 0; i < nb; i++)
                    {
                        int ei = r.ReadInt32(); uint id = r.ReadUInt32();
                        if (ei >= 0 && ei < ne) map.edges[ei].structId = id;
                    }
                    int nc2 = r.ReadInt32();
                    map.culvertSpan = new bool[map.wspans.Length];
                    map.culvertWay = new uint[map.wspans.Length];
                    for (int i = 0; i < nc2; i++)
                    {
                        int si = r.ReadInt32(); uint way = r.ReadUInt32(); r.ReadSingle();
                        if (si >= 0 && si < map.wspans.Length) { map.culvertSpan[si] = true; map.culvertWay[si] = way; }
                    }
                    int no2 = r.ReadInt32();
                    for (int i = 0; i < no2; i++)
                    {
                        uint wa = r.ReadUInt32(), wb = r.ReadUInt32(); bool force = r.ReadByte() != 0;
                        (map.deckOverrides ??= new Dictionary<long, bool>())[DeckPairs.WayKey(wa, wb)] = force;
                    }
                    Close("BRST");
                }
                // CULV (plan B2, owner Q8): the creeks piped under a road
                if (Has("CULV"))
                {
                    Open("CULV");
                    int nbc = r.ReadInt32();
                    map.creekCulverts = new CulvertCrossing[nbc];
                    for (int i = 0; i < nbc; i++)
                        map.creekCulverts[i] = new CulvertCrossing
                        {
                            way = r.ReadUInt32(), water = r.ReadInt32(), ws = r.ReadSingle() * LayoutScale,
                            edge = r.ReadInt32(), s = r.ReadSingle() * LayoutScale, halfAlong = r.ReadSingle() * LayoutScale, bedASL = r.ReadSingle(),
                        };
                    Close("CULV");
                }
                // LSET (roads pass L2): what MUTCD paints on each edge. A row
                // whose lanes do not add up to the profile's is not used.
                if (Has("LSET"))
                {
                    Open("LSET");
                    int nls = r.ReadInt32();
                    int bad = 0;
                    for (int i = 0; i < nls; i++)
                    {
                        byte nF = r.ReadByte(), nB = r.ReadByte(), centre = r.ReadByte(), fl = r.ReadByte();
                        ushort to = r.ReadUInt16(); byte sub = r.ReadByte(), bike = r.ReadByte();
                        if (i >= ne) continue;
                        var le = map.edges[i];
                        var pr = RoadProfiles.All[le.profile];
                        bool fits = pr.oneway ? (nB == 0 && centre == 0 && nF == pr.lanes)
                                              : (nF >= 1 && nB >= 1 && centre <= 2 && nF + nB + (centre == 2 ? 1 : 0) == pr.lanes);
                        le.lsFlags = fl; le.lsTurnOnly = to; le.lsSub = sub; le.lsBike = bike;
                        if (fits) { le.hasLset = true; le.lsNF = nF; le.lsNB = nB; le.lsCentre = centre; }
                        else
                        {
                            bad++;
                            RoadProfiles.DefaultSplit(pr, out int dF, out int dB, out int dC);
                            le.hasLset = true; le.lsNF = (byte)dF; le.lsNB = (byte)dB; le.lsCentre = (byte)dC;
                        }
                    }
                    Close("LSET");
                    if (bad > 0) Debug.LogWarning($"[City] LSET: {bad} rows do not fit their profile's lanes - drawn with the profile's own split");
                }
                // the road-lines round (PSX_CITY_ROADLINES): the ways whose tags carry seven lanes take the
                // seven-lane profile and their own line set (LineModel.LaneFit.cs) before the line model starts
                yield return null;
                LineModel.AddNamedSplits(map);   // (CROSSING 144) a road whose two halves carry another name splits too
                LineModel.ApplyLaneFit(map);
                // round D (12-08, PSX_CITY_JOINTFIX): a one-way chain's short lane-count dips and bumps taken out
                // (LineModel.Joints.cs) before the line model reads the offsets
                LineModel.ApplyJointFit(map, taprOff);
                // (LANES-1, PSX_CITY_SURVEYLANES=1) the lane plan's lane drops (CityMeshes.SurveyLanes.cs)
                if (CityMeshes.SurveyLanesOn) CityMeshes.SurveyLanesParse(map, taprOff);   // (ROADSALL: the one switch, so a changed default turns both halves)
                yield return null;   // (skyline 12-24: a frame of the loading screen, here and below)
                LineModel.Init(map, taprOff);
                yield return null;
                if (CityMeshes.SurveyLanesOn) { var plan = CityMeshes.SurveyPlanEdges(map); while (plan.MoveNext()) yield return null; }   // (LANES-4) the planned pavement edges, before anything reads a width
                // roads pass L8: the turning circles, the parking lots, their entrances
                if (Has("TURN"))
                {
                    Open("TURN");
                    int nt = r.ReadInt32();
                    var tl = new List<Turn>(nt);
                    for (int i = 0; i < nt; i++)
                    {
                        int node = r.ReadInt32(); byte kind = r.ReadByte(); float rad = r.ReadSingle();
                        if (node >= 0 && node < map.nodes.Length) tl.Add(new Turn { node = node, kind = kind, r = rad * LayoutScale });
                    }
                    map.turns = tl.ToArray();
                    Close("TURN");
                }
                if (Has("LOTS"))
                {
                    Open("LOTS");
                    // leftover item 4: LOTS v2 sets the count's top bit (per-run
                    // directions, holes and islands, aisle-only lots)
                    uint nlRaw = r.ReadUInt32();
                    bool v2 = (nlRaw & 0x80000000u) != 0;
                    int nl = (int)(nlRaw & 0x7FFFFFFFu);
                    map.lots = new Lot[nl];
                    for (int i = 0; i < nl; i++)
                    {
                        var o = new Vector2(r.ReadSingle(), r.ReadSingle());
                        int np = r.ReadUInt16();
                        var lot = new Lot { ring = new Vector2[np] };
                        float x0 = float.MaxValue, z0 = float.MaxValue, x1 = float.MinValue, z1 = float.MinValue;
                        for (int k = 0; k < np; k++)
                        {
                            var q = (o + new Vector2(r.ReadInt16() * 0.05f, r.ReadInt16() * 0.05f)) * LayoutScale;
                            lot.ring[k] = q;
                            x0 = Mathf.Min(x0, q.x); z0 = Mathf.Min(z0, q.y); x1 = Mathf.Max(x1, q.x); z1 = Mathf.Max(z1, q.y);
                        }
                        lot.box = new Vector4(x0, z0, x1, z1);
                        var u = new Vector2(r.ReadInt16() / 32767f, r.ReadInt16() / 32767f);
                        lot.u = u.sqrMagnitude > 1e-6f ? u.normalized : Vector2.right;
                        int nRuns = r.ReadUInt16();
                        lot.runFoot = new Vector2[nRuns]; lot.runN = new byte[nRuns]; lot.runU = new Vector2[nRuns];
                        for (int k = 0; k < nRuns; k++)
                        {
                            lot.runFoot[k] = (o + new Vector2(r.ReadInt16() * 0.05f, r.ReadInt16() * 0.05f)) * LayoutScale;
                            lot.runN[k] = r.ReadByte();
                            lot.runU[k] = lot.u;
                            if (v2)
                            {
                                var ru = new Vector2(r.ReadInt16() / 32767f, r.ReadInt16() / 32767f);
                                if (ru.sqrMagnitude > 1e-6f) lot.runU[k] = ru.normalized;
                            }
                        }
                        if (v2)
                        {
                            lot.aisleOnly = r.ReadByte() != 0;
                            int nh = r.ReadUInt16();
                            lot.holes = new Vector2[nh][]; lot.holeKind = new byte[nh];
                            for (int h = 0; h < nh; h++)
                            {
                                lot.holeKind[h] = r.ReadByte();
                                int hp = r.ReadUInt16();
                                var hr = new Vector2[hp];
                                for (int k = 0; k < hp; k++) hr[k] = (o + new Vector2(r.ReadInt16() * 0.05f, r.ReadInt16() * 0.05f)) * LayoutScale;
                                lot.holes[h] = hr;
                            }
                        }
                        map.lots[i] = lot;
                    }
                    Close("LOTS");
                }
                if (Has("LENT"))
                {
                    Open("LENT");
                    int nn2 = r.ReadInt32();
                    var el = new List<LotEntrance>(nn2);
                    for (int i = 0; i < nn2; i++)
                    {
                        int edge = r.ReadInt32(); float s = r.ReadSingle(); sbyte side = r.ReadSByte(); float half = r.ReadSingle();
                        if (edge >= 0 && edge < ne) el.Add(new LotEntrance { edge = edge, s = s * LayoutScale, side = side, half = half });
                    }
                    map.lotEntrances = el.ToArray();
                    Close("LENT");
                }
                if (Has("FRNT"))
                {
                    Open("FRNT");
                    int nf = r.ReadInt32();
                    map.nodeFrontier = new byte[map.nodes.Length];
                    for (int i = 0; i < nf; i++)
                    {
                        int node = r.ReadInt32(); byte why = r.ReadByte();
                        if (node >= 0 && node < map.nodeFrontier.Length) map.nodeFrontier[node] = why;
                    }
                    Close("FRNT");
                }
                // ADVS (road-logic-bends): the OSM-posted advisory speeds
                if (Has("ADVS"))
                {
                    Open("ADVS");
                    int na = r.ReadInt32();
                    for (int i = 0; i < na; i++)
                    {
                        int ei = r.ReadInt32(); int mph = r.ReadByte();
                        if (ei >= 0 && ei < ne) map.edges[ei].advisoryMph = mph;
                    }
                    Close("ADVS");
                }
                CityCurves.Reset();
                // RPRF (leftover item 1): the measured road profiles, tiers 1-2
                if (Has("RPRF"))
                {
                    Open("RPRF");
                    int np = r.ReadInt32();
                    for (int k = 0; k < np; k++)
                    {
                        int ei = r.ReadInt32(); int n = r.ReadUInt16();
                        var y = new float[n]; var g = new bool[n];
                        int q = r.ReadInt16();
                        y[0] = q * 0.01f;
                        for (int i = 1; i < n; i++)
                        {
                            int d = r.ReadSByte();
                            if (d == -128) d = r.ReadInt16();
                            q += d; y[i] = q * 0.01f;
                        }
                        for (int i = 0; i < n; i++) g[i] = true;
                        int runs = r.ReadByte();
                        for (int j = 0; j < runs; j++)
                        {
                            int i0 = r.ReadUInt16(), i1 = r.ReadUInt16();
                            for (int i = i0; i <= i1 && i < n; i++) g[i] = false;
                        }
                        if (ei >= 0 && ei < ne && n >= 2) { map.edges[ei].mY = y; map.edges[ei].mGround = g; map.measuredEdges++; }
                    }
                    Close("RPRF");
                }
            }
            uint computed = GraphHashOf(map.edges);
            map.GraphHashMatches = computed == map.graphHash || map.bend != null && map.bend[0] == map.graphHash && map.bend[1] == computed;
            if (!map.GraphHashMatches)
                Debug.LogError($"[City] charlotte_city.bytes: GHSH says {map.graphHash:x8}, the graph hashes to {computed:x8} - the file is damaged or was written by a different exporter");
            { uint h0 = map.listHash; ListsOf(map); if (h0 != map.listHash) Debug.LogError($"[City] the lists' hash was {h0:x8} while the line model was built and is {map.listHash:x8} now"); }
            done(map);
        }

        static void ListsOf(CityMap map)
        {
            map.listHash = map.graphHash; map.listEdges = map.edges.Length; map.listNodes = map.nodes.Length;
            if (map.edges.Length <= ListsEdges || map.nodes.Length < ListsNodes) return; uint h = GraphHashOf(map.edges, ListsEdges);
            if (map.bend != null && map.bend[3] == h) h = map.bend[2];   // the same streets with the same numbers, only their lines were moved onto the road
            if (h != ListsHash && h != ListsHashOn) Debug.LogError($"[City] the first {ListsEdges} streets of this file hash to {h:x8}: NO list with street or node numbers holds for it (refuges, medians, mouths, forks, race tracks)");
            else { map.listHash = ListsHash; map.listEdges = ListsEdges; map.listNodes = ListsNodes; }
        }

        /// <summary>The whole load of a map from its bytes, in parts: a frame of a loading screen may go between any two.</summary>
        static System.Collections.IEnumerator ParseSteps(byte[] city, byte[] bld, Action<CityMap> done)
        {
            var parseClock = System.Diagnostics.Stopwatch.StartNew();
            // (loadheights 12-24) the solved heights the build shipped are read beside the graph
            CityHeights.Begin();
            CityHeights.Say(0.02f, "READING THE MAP");
            CityMap map = null; int gp = 0;
            var graph = ReadGraphSteps(city, m => map = m);
            while (graph.MoveNext()) { parseClock.Stop(); CityHeights.Say(0.115f - 0.09f / ++gp, "READING THE MAP"); yield return null; parseClock.Start(); }
            parseClock.Stop(); CityHeights.Say(0.12f, "READING THE MAP"); yield return null; parseClock.Start();

            // round A (12-08, PSX_CITY_MERGEFIX): the legs of every merge and split of one-way roads laid tangent to
            // their trunk and beside each other (CityMeshes.MergeAlign.cs), before any index, the twin decks and the
            // elevation solve read the lines (the graph hash above is the file's own)
            if (bld != null) map.ParseFootprints(bld);
            if (bld != null) map.footprints = CityMeshes.FlatsAppend(map.footprints);   // SMALL BUILDINGS 11 (letter a): the blocks of flats the export leaves out
            if (MergeFix.On) CityMeshes.MergeAlign(map);
            parseClock.Stop(); CityHeights.Say(0.2f, "READING THE MAP"); yield return null; parseClock.Start();
            map.BuildHashes();
            // the twin-deck table (plan B1): from the graph, before the solve
            // that holds each pair to one height
            DeckPairs.Build(map);
            // city fuel r1: the filling stations join the lots, the curb cuts
            // and the footprints here, once, so every reader of the map - the
            // tiles, the houses' pads, the roadside mask, the buildings' claims,
            // the audits - sees them
            CityStations.Install(map);
            LastParseMs = (float)parseClock.Elapsed.TotalMilliseconds;
            CityHeights.Stage?.Invoke(map, "parsed");
            // (loadheights 12-24) everything from here to the junction trims is the same every load: the build worked it
            // out and shipped it (Scripts/CityHeights.cs). No file, or not this build's: worked out here, as below.
            CityHeights.Say(0.25f, "READING THE ROAD HEIGHTS");
            yield return null;
            var read = new bool[1];
            var file = CityHeights.Load(map, read, 0.25f, 0.6f);
            while (file.MoveNext()) yield return null;
            if (read[0])
            {
                LastSolveMs = (float)CityHeights.ReadMs;
                Debug.Log($"[City] parsed in {LastParseMs:0} ms, road heights and junctions read in {LastSolveMs:0} ms; twin decks: {DeckPairs.LastReport}; {CityElevation.TwinHoldReport}");
                done(map);
                yield break;
            }
            // (dividers round 3b) the divider plan's methods compile on a worker beside the
            // solve, so the plan's first build after it carries no JIT (Mono only)
            CityMeshes.PrewarmDividers();
            var clock = System.Diagnostics.Stopwatch.StartNew();
            InWork = map; var solve = CityElevation.SolveSteps(map);
            while (solve.MoveNext()) { clock.Stop(); yield return null; clock.Start(); }
            LastSolveMs = (float)clock.Elapsed.TotalMilliseconds;
            CityHeights.Stage?.Invoke(map, "solved");
            Debug.Log($"[City] parsed in {LastParseMs:0} ms, elevation solved in {clock.ElapsedMilliseconds} ms ({CityElevation.SeatedStationCount} ramp stations seated on their mainlines, found in {CityElevation.SeatPrepMs} ms); twin decks: {DeckPairs.LastReport}; {CityElevation.TwinHoldReport}");
            // (lot entrances, 11-15) every lot a way in: the data's entrances paved through to their lots, the rest derived
            CityMeshes.InstallLotEntrances(map);
            // (DRIVES-1221, PSX_CITY_SURVEYLOTS=1) the county's surveyed driveways and commercial paving join the lots
            CityMeshes.InstallSurveyLots(map); if (CityMeshes.TracedStallsOn) CityMeshes.TsInstall(map);   // (GROUND 12-31) no made-up parking row beside a traced street (CityMeshes.TracedStalls.cs)
            CityHeights.Stage?.Invoke(map, "lots");
            done(map); InWork = null;
        }

        // ---- the graph hash --------------------------------------------
        static uint[] crcTable;
        static uint Crc(uint c, uint v)
        {
            for (int k = 0; k < 4; k++, v >>= 8) c = crcTable[(c ^ v) & 0xFF] ^ (c >> 8);
            return c;
        }

        /// <summary>
        /// THE GRAPH HASH: CRC-32 (zlib's, the IEEE polynomial) of the
        /// little-endian stream  u32 edge count | per edge u32 a, u32 b,
        /// u32 length in cm  - the length summed in DOUBLE precision from the
        /// edge's stored float points, sqrt(dx*dx + dz*dz) per segment, and
        /// rounded half up. The exporter (tools/city/lib/citydata.mjs
        /// graphHash) writes the same number into section GHSH; derived data
        /// keyed by (edge, s) is stamped with it, so a graph whose edges,
        /// ends or lengths moved refuses data made for the old one.
        /// </summary>
        public static uint GraphHashOf(Edge[] edges, int first = -1)
        {
            if (crcTable == null)
            {
                var t = new uint[256];
                for (uint n = 0; n < 256; n++)
                {
                    uint c = n;
                    for (int k = 0; k < 8; k++) c = (c & 1) != 0 ? 0xEDB88320u ^ (c >> 1) : c >> 1;
                    t[n] = c;
                }
                crcTable = t;
            }
            uint h = 0xFFFFFFFFu;
            int count = first < 0 ? edges.Length : first; h = Crc(h, (uint)count);
            for (int ei = 0; ei < count; ei++)
            {
                var e = edges[ei];
                double len = 0.0;
                var P = e.pts;
                for (int k = 1; k < P.Length; k++)
                {
                    // the file's floats (LayoutScale multiplies geometry at parse)
                    double dx = (double)(P[k].x / LayoutScale) - (double)(P[k - 1].x / LayoutScale);
                    double dz = (double)(P[k].y / LayoutScale) - (double)(P[k - 1].y / LayoutScale);
                    double sq = dx * dx;
                    sq += dz * dz;
                    len += Math.Sqrt(sq);
                }
                h = Crc(h, (uint)e.a);
                h = Crc(h, (uint)e.b);
                h = Crc(h, (uint)Math.Floor(len * 100.0 + 0.5));
            }
            return ~h;
        }

        void ParseFootprints(byte[] bytes)
        {
            using (var r = new BinaryReader(new MemoryStream(bytes)))
            {
                if (r.ReadUInt32() != MagicBld) { Debug.LogError("charlotte_bld.bytes: bad magic"); return; }
                int version = r.ReadInt32();
                if (version < 1 || version > 3) { Debug.LogError("charlotte_bld.bytes: version " + version); return; }
                float x0 = r.ReadSingle(), z0 = r.ReadSingle(), x1 = r.ReadSingle(), z1 = r.ReadSingle();
                footprintBounds = Rect.MinMaxRect(x0 * LayoutScale, z0 * LayoutScale, x1 * LayoutScale, z1 * LayoutScale);
                int n = r.ReadInt32();
                footprints = new Footprint[n];
                for (int i = 0; i < n; i++)
                {
                    var f = new Footprint();
                    int sb = r.ReadByte();
                    f.style = (byte)(sb & 0x7F);
                    f.gable = (sb & 0x80) != 0;
                    f.h = r.ReadSingle();
                    if (version >= 2)
                    {
                        int lb = r.ReadByte();
                        f.use = (byte)(lb & 3);
                        f.mat = (byte)((lb >> 2) & 7);
                        f.rhythm = (byte)((lb >> 5) & 3);
                        if ((lb & 0x80) != 0) f.colour = new Color32(r.ReadByte(), r.ReadByte(), r.ReadByte(), 255);
                    }
                    if (version >= 3)
                    {
                        int xb = r.ReadByte();
                        f.hidden = (xb & 1) != 0; f.part = (xb & 2) != 0; f.noSwap = (xb & 4) != 0;
                        f.roof = (byte)((xb >> 3) & 7);
                        if ((xb & 0x80) != 0)
                        {
                            f.minH = r.ReadUInt16() * 0.1f;
                            f.roofH = r.ReadUInt16() * 0.1f;
                            f.roofDir = r.ReadInt16();
                            f.landmark = r.ReadByte();
                            f.outline = r.ReadInt32();
                        }
                    }
                    int np = r.ReadByte();
                    f.pts = new Vector2[np];
                    for (int p = 0; p < np; p++)
                        f.pts[p] = new Vector2(r.ReadSingle(), r.ReadSingle()) * LayoutScale;
                    OrientedBox(f);
                    footprints[i] = f;
                }
            }
        }

        /// <summary>Smallest-area box aligned with one of the footprint's own
        /// edges — a gable ridge runs along its long axis and the collider
        /// is this box. Edge-aligned is exact for rectangles, which nearly
        /// every house is, and close enough for the rest.</summary>
        public static void BoxOf(Footprint f) => OrientedBox(f);
        static void OrientedBox(Footprint f)
        {
            float bestArea = float.MaxValue;
            int n = f.pts.Length;
            int tries = Mathf.Min(n, 12);
            for (int i = 0; i < tries; i++)
            {
                Vector2 d = f.pts[(i + 1) % n] - f.pts[i];
                float m = d.magnitude;
                if (m < 0.2f) continue;
                d /= m;
                Vector2 v = new Vector2(-d.y, d.x);
                float u0 = float.MaxValue, u1 = float.MinValue, v0 = float.MaxValue, v1 = float.MinValue;
                foreach (var p in f.pts)
                {
                    float pu = Vector2.Dot(p, d), pv = Vector2.Dot(p, v);
                    if (pu < u0) u0 = pu; if (pu > u1) u1 = pu;
                    if (pv < v0) v0 = pv; if (pv > v1) v1 = pv;
                }
                float area = (u1 - u0) * (v1 - v0);
                if (area < bestArea)
                {
                    bestArea = area;
                    float hu = (u1 - u0) * 0.5f, hv = (v1 - v0) * 0.5f;
                    Vector2 c = d * ((u0 + u1) * 0.5f) + v * ((v0 + v1) * 0.5f);
                    // the long axis is u, always
                    if (hu >= hv) { f.u = d; f.hu = hu; f.hv = hv; }
                    else { f.u = v; f.hu = hv; f.hv = hu; }
                    f.centre = c;
                }
            }
            if (bestArea == float.MaxValue)
            {
                f.centre = f.pts[0]; f.u = Vector2.right; f.hu = f.hv = 1f;
            }
        }

        void BuildHashes()
        {
            foreach (var e in edges)
            {
                for (int i = 0; i + 1 < e.pts.Length; i++)
                {
                    int packed = PackSeg(e.index, i);
                    ForCellsOnSeg(e.pts[i], e.pts[i + 1], Cell, (cx, cz) => segCells.Add(CellKey(cx, cz), packed));
                }
            }
            segCells.Freeze();
            var lakeList = new List<int>();
            for (int w = 0; w < waters.Length; w++)
            {
                var wt = waters[w];
                var cells = wt.ravine ? ravineCells : waterCells;
                float cell = wt.ravine ? RavineCell : Cell;
                for (int i = 0; i + 1 < wt.pts.Length; i++)
                {
                    int packed = PackSeg(w, i);
                    ForCellsOnSeg(wt.pts[i], wt.pts[i + 1], cell, (cx, cz) => cells.Add(CellKey(cx, cz), packed));
                }
                if (wt.lake)
                {
                    lakeList.Add(w);
                    BuildLakeRows(wt);
                }
                // A lake's INSIDE is no longer registered cell by cell: with
                // Lake Wylie at 2,800 shoreline points that was a point-in-
                // polygon test on each of 39,000 cells at load (0.9 s) and
                // 25,000 lists (WP-04b). LakeContains answers from the
                // lake's own edge bands instead; the shore segments are in
                // the hash as before.
            }
            lakes = lakeList.ToArray();
            {
                var cells = new Dictionary<long, List<int>>();
                foreach (int li in lakes)
                {
                    var wt = waters[li];
                    int x0 = Mathf.FloorToInt(wt.bbMin.x / LakeCell), x1 = Mathf.FloorToInt(wt.bbMax.x / LakeCell);
                    int z0 = Mathf.FloorToInt(wt.bbMin.y / LakeCell), z1 = Mathf.FloorToInt(wt.bbMax.y / LakeCell);
                    for (int cx = x0; cx <= x1; cx++)
                        for (int cz = z0; cz <= z1; cz++)
                        {
                            long k = FootKey(cx, cz);
                            if (!cells.TryGetValue(k, out var l)) cells[k] = l = new List<int>(2);
                            l.Add(li);
                        }
                }
                lakeCells.Clear();
                foreach (var kv in cells) lakeCells[kv.Key] = kv.Value.ToArray();
            }
            waterCells.Freeze();
            ravineCells.Freeze();
            footReach = new float[footprints.Length];
            footMaxReach = 0f;
            for (int i = 0; i < footprints.Length; i++)
            {
                var f = footprints[i];
                long k = FootKey(Mathf.FloorToInt(f.centre.x / FootCell), Mathf.FloorToInt(f.centre.y / FootCell));
                if (!footCells.TryGetValue(k, out var list)) footCells[k] = list = new List<int>(32);
                list.Add(i);
                float far2 = 0f;
                foreach (var q in f.pts) far2 = Mathf.Max(far2, (q - f.centre).sqrMagnitude);
                // A gabled house is DRAWN (and collided) as its oriented box,
                // whose corners can stand further out than any corner of the
                // polygon (an L-shape's notch): FootprintClear tests that box,
                // so the reach has to cover it too.
                if (f.gable) far2 = Mathf.Max(far2, f.hu * f.hu + f.hv * f.hv);
                float reach = Mathf.Sqrt(far2);
                footReach[i] = reach;
                footMaxReach = Mathf.Max(footMaxReach, reach);
                footCellReach[k] = footCellReach.TryGetValue(k, out float cellReach) ? Mathf.Max(cellReach, reach) : reach;
            }
        }

        static void ForCellsOnSeg(Vector2 a, Vector2 b, Action<int, int> visit) => ForCellsOnSeg(a, b, Cell, visit);

        static void ForCellsOnSeg(Vector2 a, Vector2 b, float cell, Action<int, int> visit)
        {
            int x0 = Mathf.FloorToInt(Mathf.Min(a.x, b.x) / cell), x1 = Mathf.FloorToInt(Mathf.Max(a.x, b.x) / cell);
            int z0 = Mathf.FloorToInt(Mathf.Min(a.y, b.y) / cell), z1 = Mathf.FloorToInt(Mathf.Max(a.y, b.y) / cell);
            for (int cx = x0; cx <= x1; cx++)
                for (int cz = z0; cz <= z1; cz++)
                    visit(cx, cz);
        }

        /// <summary>Visit every (edge, segment) whose segment's cells overlap
        /// the world-space rectangle, deduplicated per edge-segment.</summary>
        public void EdgeSegsInRect(Vector2 min, Vector2 max, HashSet<int> outSegs) => segCells.Query(min, max, outSegs);

        /// <summary><see cref="EdgeSegsInRect"/> less every segment whose own
        /// box misses the rectangle (a segment wholly beyond it in x or z),
        /// in the same order. For point queries that ignore a segment further
        /// than the rectangle's half size (the ground's corridors, the
        /// squeeze): the same answer from a fraction of the candidates. A
        /// 64 m cell hands a 100 m ground query up to 192 m square of
        /// segments, and WP-11's arcs put twice the segments in each
        /// (review 2026-09-30: tile p95 +50%).</summary>
        public void EdgeSegsNear(Vector2 min, Vector2 max, HashSet<int> outSegs) => segCells.Query(min, max, outSegs, this);

        /// <summary>Does segment (edge, seg) of <paramref name="packed"/> have
        /// its plan box within the rectangle?</summary>
        internal bool SegMeets(int packed, Vector2 min, Vector2 max)
        {
            var P = edges[packed >> 12].pts;
            int si = packed & 0xFFF;
            Vector2 a = P[si], b = P[si + 1];
            return !(Mathf.Max(a.x, b.x) < min.x || Mathf.Min(a.x, b.x) > max.x || Mathf.Max(a.y, b.y) < min.y || Mathf.Min(a.y, b.y) > max.y);
        }

        public void WaterSegsInRect(Vector2 min, Vector2 max, HashSet<int> outSegs) => waterCells.Query(min, max, outSegs);

        /// <summary>The (ravine, segment) pairs whose cells overlap the
        /// rectangle (WP-04b). Ravines are kept out of
        /// <see cref="WaterSegsInRect"/>: they carve the ground, but nothing
        /// that avoids water (lamps, lots, houses, the map) should treat a
        /// dry ravine as a creek.</summary>
        public void RavineSegsInRect(Vector2 min, Vector2 max, HashSet<int> outSegs) => ravineCells.Query(min, max, outSegs);

        static void BuildLakeRows(Water w)
        {
            int n = w.pts.Length;
            int rows = Mathf.Max(1, Mathf.FloorToInt((w.bbMax.y - w.bbMin.y) / LakeRowM) + 1);
            var lists = new List<int>[rows];
            for (int i = 0; i < n; i++)
            {
                int j = (i + 1) % n;
                float y0 = Mathf.Min(w.pts[i].y, w.pts[j].y), y1 = Mathf.Max(w.pts[i].y, w.pts[j].y);
                int r0 = Mathf.Clamp(Mathf.FloorToInt((y0 - w.bbMin.y) / LakeRowM), 0, rows - 1);
                int r1 = Mathf.Clamp(Mathf.FloorToInt((y1 - w.bbMin.y) / LakeRowM), 0, rows - 1);
                for (int r = r0; r <= r1; r++) (lists[r] ??= new List<int>(4)).Add(i);
            }
            w.rowEdges = new int[rows][];
            for (int r = 0; r < rows; r++) w.rowEdges[r] = lists[r] != null ? lists[r].ToArray() : System.Array.Empty<int>();
        }

        /// <summary>Is the point inside the lake's ring? The even-odd rule,
        /// over only the edges of the point's band (<see cref="LakeRowM"/>):
        /// the same answer as <see cref="PointInPoly"/> without walking the
        /// whole shore.</summary>
        public static bool LakeContains(Water w, Vector2 p)
        {
            if (!w.lake || p.x < w.bbMin.x || p.x > w.bbMax.x || p.y < w.bbMin.y || p.y > w.bbMax.y) return false;
            var rows = w.rowEdges;
            if (rows == null) return PointInPoly(w.pts, p);
            int r = Mathf.Clamp(Mathf.FloorToInt((p.y - w.bbMin.y) / LakeRowM), 0, rows.Length - 1);
            bool inside = false;
            var pts = w.pts;
            int n = pts.Length;
            foreach (int i in rows[r])
            {
                var a = pts[i]; var b = pts[(i + 1) % n];
                if ((a.y > p.y) != (b.y > p.y) && p.x < (b.x - a.x) * (p.y - a.y) / (b.y - a.y) + a.x) inside = !inside;
            }
            return inside;
        }

        /// <summary>Is the point in any lake?</summary>
        public bool InLake(Vector2 p)
        {
            foreach (int li in LakesAt(p)) if (LakeContains(waters[li], p)) return true;
            return false;
        }

        static readonly HashSet<int> ravineScratch = new HashSet<int>();
        /// <summary>Is a ravine's line within <paramref name="r"/> metres of
        /// the point? For the procedural lots and houses, which should not
        /// stand in a carved channel.</summary>
        public bool NearRavine(Vector2 p, float r)
        {
            ravineScratch.Clear();
            RavineSegsInRect(p - Vector2.one * r, p + Vector2.one * r, ravineScratch);
            foreach (int packed in ravineScratch)
            {
                var w = waters[packed >> 12];
                int si = packed & 0xFFF;
                if (si + 1 >= w.pts.Length) continue;
                Vector2 a = w.pts[si], d = w.pts[si + 1] - a;
                float L2 = d.sqrMagnitude;
                float t = L2 > 1e-8f ? Mathf.Clamp01(Vector2.Dot(p - a, d) / L2) : 0f;
                if (Vector2.Distance(p, a + d * t) < r) return true;
            }
            return false;
        }

        /// <summary>The footprints whose centre lies in a 256 m tile, or
        /// null. Ownership by centre, so no building is built twice.</summary>
        public List<int> FootprintsInTile(int tx, int tz) =>
            footCells.TryGetValue(FootKey(tx, tz), out var list) ? list : null;

        /// <summary>Is any real building within <paramref name="r"/> metres
        /// of a point? Asked by the procedural passes before they put a house
        /// or a drive-thru on top of one.</summary>
        public bool AnyFootprintNear(Vector2 p, float r, bool nonHouseOnly = false)
        {
            // coverage (2026-10-06): real footprints stand outside the core box too
            if (footprints.Length == 0) return false;
            int x0 = Mathf.FloorToInt((p.x - r) / FootCell), x1 = Mathf.FloorToInt((p.x + r) / FootCell);
            int z0 = Mathf.FloorToInt((p.y - r) / FootCell), z1 = Mathf.FloorToInt((p.y + r) / FootCell);
            float r2 = r * r;
            for (int cx = x0; cx <= x1; cx++)
                for (int cz = z0; cz <= z1; cz++)
                {
                    if (!footCells.TryGetValue(FootKey(cx, cz), out var list)) continue;
                    foreach (var fi in list)
                    {
                        var f = footprints[fi];
                        if (nonHouseOnly && (f.GroundHouse || f.gable)) continue;
                        if (f.replaced) continue;   // a filling station stands there instead
                        float reach = r + Mathf.Max(f.hu, f.hv);
                        if ((f.centre - p).sqrMagnitude < reach * reach)
                        {
                            foreach (var q in f.pts) if ((q - p).sqrMagnitude < r2) return true;
                            if (PointInPoly(f.pts, p)) return true;
                        }
                    }
                }
            return false;
        }

        /// <summary>
        /// Is a point outside every real building AND at least
        /// <paramref name="r"/> metres from every one of their walls? Asked by
        /// the street lamps (CityMeshes.TryLamp), 2026-09-21, after the review
        /// of the night pass found posts standing inside or flush against
        /// downtown buildings: West 6th, West 4th, East 7th, West 3rd.
        ///
        /// <see cref="AnyFootprintNear"/> is NOT that question, twice over, and
        /// is left alone because its callers (the procedural houses, the paved
        /// verge, the drive-thrus) are signed off on its answers:
        ///   * it opens only the 256 m buckets under p ± r, and a footprint
        ///     lives in the bucket of its CENTRE, so a building centred just
        ///     over a bucket line is never asked even when its wall is a metre
        ///     away (every tile seam downtown);
        ///   * it measures to the CORNERS, so a foot 0-0.3 m off the middle of
        ///     a long facade, nowhere near a corner, passed.
        /// Here the buckets opened are those under p ± (r + the farthest any
        /// footprint reaches from its centre), a bucket is skipped when even
        /// its own farthest-reaching footprint cannot get within r, a
        /// footprint when its centre is further than r + its reach, and what
        /// is left is measured to every EDGE. Per call that is the one or two
        /// buckets AnyFootprintNear opened plus a neighbour only where a big
        /// building can reach across: bounded, no scan over all 32,000 (the
        /// tile builds while the car drives). Measured offline on uptown: 20
        /// footprints looked at per call, 63 with the map-wide reach alone,
        /// and the answer matched a brute-force scan at 3,000 random points.
        /// </summary>
        public bool FootprintClear(Vector2 p, float r)
        {
            if (footprints.Length == 0) return true;
            float wide = r + footMaxReach, r2 = r * r;
            int x0 = Mathf.FloorToInt((p.x - wide) / FootCell), x1 = Mathf.FloorToInt((p.x + wide) / FootCell);
            int z0 = Mathf.FloorToInt((p.y - wide) / FootCell), z1 = Mathf.FloorToInt((p.y + wide) / FootCell);
            for (int cx = x0; cx <= x1; cx++)
                for (int cz = z0; cz <= z1; cz++)
                {
                    long k = FootKey(cx, cz);
                    if (!footCellReach.TryGetValue(k, out float cellReach)) continue;
                    // every centre in the bucket is at least this far from p
                    float dx = Mathf.Max(0f, Mathf.Max(cx * FootCell - p.x, p.x - (cx + 1) * FootCell));
                    float dz = Mathf.Max(0f, Mathf.Max(cz * FootCell - p.y, p.y - (cz + 1) * FootCell));
                    float cellR = r + cellReach;
                    if (dx * dx + dz * dz >= cellR * cellR) continue;
                    foreach (int fi in footCells[k])
                    {
                        var f = footprints[fi];
                        if (f.replaced) continue;   // a filling station stands there instead
                        float reach = r + footReach[fi];
                        if ((f.centre - p).sqrMagnitude >= reach * reach) continue;
                        var pts = f.pts;
                        for (int a = pts.Length - 1, b = 0; b < pts.Length; a = b++)
                        {
                            Vector2 d = pts[b] - pts[a];
                            float L2 = d.sqrMagnitude;
                            float t = L2 > 1e-8f ? Mathf.Clamp01(Vector2.Dot(p - pts[a], d) / L2) : 0f;
                            if ((pts[a] + d * t - p).sqrMagnitude < r2) return false;
                        }
                        if (PointInPoly(pts, p)) return false;
                        // A GABLED house is not drawn as its polygon: BuildFootprints
                        // emits it as the oriented box (EmitGableHouse), and the
                        // Buildings collider is that box. For an L-shaped house the
                        // notch is wall and collider, however clear of the polygon it
                        // is - found by the second review (edge 490 near
                        // (-3177.5, 2106.4): 5 m from the polygon, inside the walls).
                        // The uncut box is tested: FitHouse can only shrink it, so
                        // this is the conservative side.
                        if (f.gable)
                        {
                            Vector2 q = p - f.centre;
                            Vector2 v = new Vector2(-f.u.y, f.u.x);
                            float ou = Mathf.Max(0f, Mathf.Abs(Vector2.Dot(q, f.u)) - f.hu);
                            float ov = Mathf.Max(0f, Mathf.Abs(Vector2.Dot(q, v)) - f.hv);
                            if (ou * ou + ov * ov < r2) return false;
                        }
                    }
                }
            return true;
        }

        public Route RouteById(string id)
        {
            if (routes == null || string.IsNullOrEmpty(id)) return null;
            foreach (var r in routes) if (r.id == id) return r;
            return null;
        }

        readonly HashSet<int> nearScratch = new HashSet<int>();

        /// <summary>
        /// Nearest point on the road network, for respawn and the HUD street
        /// name. Returns false only when nothing is within <paramref name="r"/>.
        /// Ramps are skipped when <paramref name="skipLinks"/> — a beached car
        /// belongs back on a street, not on a slip road's nose.
        /// </summary>
        public bool NearestRoadPoint(Vector2 p, float r, bool skipLinks,
            out int edgeIdx, out float arcS, out float dist)
        {
            edgeIdx = -1; arcS = 0f; dist = float.MaxValue;
            nearScratch.Clear();
            EdgeSegsInRect(new Vector2(p.x - r, p.y - r), new Vector2(p.x + r, p.y + r), nearScratch);
            foreach (var packed in nearScratch)
            {
                int ei = packed >> 12, si = packed & 0xFFF;
                var e = edges[ei];
                if (skipLinks && e.link) continue;
                Vector2 a = e.pts[si], b = e.pts[si + 1];
                Vector2 d = b - a;
                float L2 = d.sqrMagnitude;
                float t = L2 > 1e-8f ? Mathf.Clamp01(Vector2.Dot(p - a, d) / L2) : 0f;
                Vector2 q = a + d * t;
                float dd = Vector2.Distance(p, q);
                if (dd < dist)
                {
                    dist = dd;
                    edgeIdx = ei;
                    arcS = e.s[si] + Mathf.Sqrt(L2) * t;
                }
            }
            return edgeIdx >= 0 && dist <= r;
        }

        public static bool PointInPoly(Vector2[] poly, Vector2 p)
        {
            bool inside = false;
            for (int i = 0, j = poly.Length - 1; i < poly.Length; j = i++)
            {
                if ((poly[i].y > p.y) != (poly[j].y > p.y) &&
                    p.x < (poly[j].x - poly[i].x) * (p.y - poly[i].y) / (poly[j].y - poly[i].y) + poly[i].x)
                    inside = !inside;
            }
            return inside;
        }
    }
}
