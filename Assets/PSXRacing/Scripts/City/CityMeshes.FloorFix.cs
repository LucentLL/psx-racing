using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.City
{
    // ======================================================================
    //  BUILDING FLOORS AT THE FRONTAGE (city faults round B, 2026-12-07; the
    //  owner on PC107's Uptown Loop: "Stores entrances are halfway
    //  underground").
    //
    //  THE CAUSE. Every procedural building that is not a house stood on the
    //  LOWEST ground under its corners (EmitFootprint, BuildBuildings' fill
    //  boxes): its shopfront, its strip-centre bays and its storeys start from
    //  that floor, while the lot, walk and plaza in front of it lie on the
    //  real slope (the lattice). On a slope the street wall was buried by the
    //  whole fall across the plan: the lot climbed up the shop glass.
    //
    //  THE RULE (DEFAULT ON from PC108, PSX_CITY_FLOORFIX=0 the old floors; the
    //  fix round had set it OFF because floating rose, 454 | 475 > 0.15 m, the
    //  strip-centre bays 101 | 155; the coordinator turned it on 12-07 night on
    //  the whole class, B1 12,788 | 2,200, and the clean crack re-shoot):
    //    the FLOOR    is the drawn ground in front of the entrance walls - the
    //                 walls that face the nearest street (a strip centre's:
    //                 its lot), read 1 m out on the lattice the lot / walk /
    //                 plaza is laid on - its highest there, so no entrance is
    //                 buried. The walls still run down to the LOWEST ground
    //                 (y0), so none stands over air.
    //    a SHOPFRONT  whose walk rises along it STEPS: each shop front (the
    //                 lettered atlas' 6 m fronts, a strip centre's 7.5 m
    //                 bays) takes its own floor - its door at the walk, never
    //                 more than StepBuryM of its glass buried at its high end -
    //                 a stone plinth under it, the wall's own atlas over the
    //                 lower ones to the band's line; neighbours within
    //                 StepJoinM are one run (one floor, one canopy).
    //    the PARTS    of a building take their outline's floor (its tiers
    //                 stack); the floor is read off the plan as mapped, so
    //                 every tile, the far skyline and the proxies agree (no
    //                 jump at the hand-over). Houses keep their pads; the
    //                 landmark heroes, parking decks and churches are
    //                 unchanged; a building facing no street keeps the old
    //                 floor.
    //
    //  THE CHECK: Editor/CitySanity.Buildings.cs (SANITY B1) reads FloorAudit:
    //  every entrance wall a tile build draws, with the floor it drew there.
    // ======================================================================
    public static partial class CityMeshes
    {
        /// <summary>The frontage floors, DEFAULT ON from PC108 (coordinator 12-07 night: whole city B1 12,788 -> 2,200,
        /// sunk > 0.15 m 12,441 -> 1,824, the D1 crack fix re-shot clean; floating > 0.15 m 454 -> 475 is round B2's);
        /// PSX_CITY_FLOORFIX=0: every building on its lowest corner, as before. Not readonly: the sanity check and the
        /// shots build both in one run.</summary>
        public static bool FloorFixOn = System.Environment.GetEnvironmentVariable("PSX_CITY_FLOORFIX") != "0";

        /// <summary>How far out of a wall its frontage is read (the walk, lot or plaza its door opens on).</summary>
        public const float FrontOutM = 1.0f;
        /// <summary>A shop front's floor buries at most this much of its glass at its high end.</summary>
        public const float StepBuryM = 0.10f;
        /// <summary>Neighbouring fronts this close in floor are one run (the run takes the higher: a door
        /// lifted by at most this over <see cref="DoorFloatMaxM"/>).</summary>
        const float StepJoinM = 0.03f;
        /// <summary>A frontage lower than the lowest corner pulls the floor down at most this far.</summary>
        const float FrontDropMaxM = 1.5f;

        // ------------------------------------------------------------------
        //  THE AUDIT (Editor/CitySanity.Buildings.cs)
        // ------------------------------------------------------------------
        public struct FloorRec
        {
            /// <summary>The footprint's index, or (a fill box) -1 - its hash.</summary>
            public int id;
            public byte kind;
            public bool core;
            /// <summary>The wall in world plan, a to c, and its outward normal.</summary>
            public Vector2 a, c, n;
            /// <summary>The stretch of it this floor is drawn on (0..1 along a to c); t0 == t1: one door.</summary>
            public float t0, t1;
            /// <summary>The floor drawn there: a shop front's sill, a ground-floor bay's door, a wall's storeys' base.</summary>
            public float floor;
            /// <summary>The wall's foot there (the lowest it is drawn).</summary>
            public float foot;
            /// <summary>The same two under the old rule (PSX_CITY_FLOORFIX=0) for the same wall: the
            /// lowest corner's ground (a ground-floor bay: its own floor under the old band line).
            /// One NEW build gives both; CitySanity's verify tiles build the old one and compare.</summary>
            public float floorOld, footOld;
        }
        public const byte FloorKindShopsCore = 0, FloorKindShopsCov = 1, FloorKindGf = 2, FloorKindBrick = 3,
                          FloorKindMid = 4, FloorKindTower = 5, FloorKindFillShop = 6, FloorKindFillPlain = 7;
        public static readonly string[] FloorKindNames =
        {
            "shops core (lettered)", "shops coverage (bays)", "uptown ground-floor bays", "brick low (street wall)",
            "midrise (street wall)", "tower glass (street wall)", "fill box shopfront", "fill box plain front",
        };
        /// <summary>Non-null: every entrance wall a tile build draws goes in here.</summary>
        public static List<FloorRec> FloorAudit;
        static int floorAuditId = int.MinValue;
        static bool floorAuditCore;
        static byte floorAuditShopKind;
        static float floorOldCur, footOldCur;
        /// <summary>GfBegin's band line under the old floor (the audit's old bay floors).</summary>
        static float gfSplitOld;
        static CityMap fixMap;

        static void AuditFloor(byte kind, Vector2 a, Vector2 c, Vector2 n, float t0, float t1, float floor, float foot) =>
            AuditFloor(kind, a, c, n, t0, t1, floor, foot, floorOldCur, footOldCur);

        static void AuditFloor(byte kind, Vector2 a, Vector2 c, Vector2 n, float t0, float t1, float floor, float foot, float floorOld, float footOld)
        {
            if (FloorAudit == null || skylineBuild || proxyBuild || floorAuditId == int.MinValue) return;
            FloorAudit.Add(new FloorRec { id = floorAuditId, kind = kind, core = floorAuditCore, a = a, c = c, n = n, t0 = t0, t1 = t1, floor = floor, foot = foot, floorOld = floorOld, footOld = footOld });
        }

        /// <summary>The audit's building: set before its walls are drawn (with
        /// its floor and foot under the old rule), cleared at the next.</summary>
        static void AuditBegin(CityMap map, int id, bool core, byte shopKind, float floorOld, float footOld)
        {
            fixMap = map;
            floorAuditId = id; floorAuditCore = core; floorAuditShopKind = shopKind;
            floorOldCur = floorOld; footOldCur = footOld;
        }
        static void AuditEnd() => floorAuditId = int.MinValue;

        /// <summary>A shopfront's fronts (the lettered atlas: four 6 m fronts a 24 m repeat; a strip centre: its 7.5 m bays).</summary>
        static int ShopFrontCount(float wallW, bool bays) =>
            bays ? Mathf.Max(1, Mathf.RoundToInt(wallW / CovBayM)) : 4 * (int)Mathf.Max(1f, Mathf.Round(wallW / FacadeMeters[3].x));

        /// <summary>The old shopfront (one floor along the wall), recorded front by front like the new one.</summary>
        static void AuditShopFronts(Vector2 a, Vector2 c, Vector2 n, bool bays, float floor, float foot)
        {
            if (FloorAudit == null || floorAuditId == int.MinValue) return;
            int nf = ShopFrontCount(Vector2.Distance(a, c), bays);
            byte kind = bays ? FloorKindShopsCov : floorAuditShopKind;
            for (int i = 0; i < nf; i++) AuditFloor(kind, a, c, n, (float)i / nf, (float)(i + 1) / nf, floor, foot);
        }

        // ------------------------------------------------------------------
        //  THE FRONTAGE
        // ------------------------------------------------------------------
        static readonly Dictionary<long, float> natFront = new Dictionary<long, float>(8192);
        static readonly Dictionary<int, float> floorCache = new Dictionary<int, float>(4096);
        static CityMap floorCacheMap;

        /// <summary>The drawn ground at a plan point where no house's lot is
        /// graded and no junction fan reaches: the lattice's plane over the
        /// natural ground at its corners (CityHouses.NatAt, LatticeY) - the same
        /// number in a tile, the far skyline and a proxy.</summary>
        public static float FrontGround(CityMap map, float x, float z)
        {
            if (floorCacheMap != map) { floorCache.Clear(); natFront.Clear(); floorCacheMap = map; }
            float fx = x / LatticeCell, fz = z / LatticeCell;
            int ix = Mathf.FloorToInt(fx), iz = Mathf.FloorToInt(fz);
            float tx = fx - ix, tz = fz - iz;
            float h00 = NatCorner(map, ix, iz), h11 = NatCorner(map, ix + 1, iz + 1);
            if (tx >= tz) { float h10 = NatCorner(map, ix + 1, iz); return h00 + tx * (h10 - h00) + tz * (h11 - h10); }
            float h01 = NatCorner(map, ix, iz + 1);
            return h00 + tz * (h01 - h00) + tx * (h11 - h01);
        }

        /// <summary>PSX_CITY_FLOORFIX_WALK=0: the frontage is the lattice alone (a walk's slab, 10-25 cm over it, not seen).</summary>
        public static bool FloorFixWalkOn = System.Environment.GetEnvironmentVariable("PSX_CITY_FLOORFIX_WALK") != "0";

        /// <summary>The frontage a door opens on at a plan point: the lattice, or
        /// where a street's sidewalk is laid there (a walk street, within its
        /// walk's width of the drawn edge) the walk's slab - the curb's top over
        /// the road at the crown's height, about (the edge is under the crown
        /// by its crossfall, the walk rises 2 % from the curb: a door a few cm
        /// proud of it, never under it).</summary>
        public static float FrontY(CityMap map, Vector2 p)
        {
            float g = FrontGround(map, p.x, p.y);
            if (!FloorFixWalkOn) return g;
            if (!map.NearestRoadPoint(p, 14f, true, out int ei, out float s, out _)) return g;
            var e = map.edges[ei];
            if (e.tunnel || e.bridge || e.ElevatedAt(s)) return g;
            float off = OffRoadModel(e, null, s, p);
            if (off < -0.3f || off > 10f) return g;
            // the street's side as drawn: a walk's slab (a walk street), else the shoulder an inch under the edge;
            // past it the verge falls 1V:4H to the land (a street on fill: its side stands over the lattice)
            bool walk = WalksOn && WalkEdge(map, e);
            float w = walk ? WalkWOf(map, e) : 0f;
            float top = e.YAt(s) + (walk ? WalkFrontM : -0.03f);
            float side = top - Mathf.Max(0f, off - w - VergeShoulderM) * 0.25f;
            return Mathf.Max(g, side);
        }
        /// <summary>A sidewalk's slab over its street's crown, as a door meets it.</summary>
        const float WalkFrontM = 0.12f;

        static float NatCorner(CityMap map, int ix, int iz)
        {
            long k = LatticeKey(ix, iz);
            if (natFront.TryGetValue(k, out float y)) return y;
            y = CityElevation.GroundY(map, ix * LatticeCell, iz * LatticeCell);
            if (natFront.Count > 250000) natFront.Clear();
            natFront[k] = y;
            return y;
        }

        /// <summary>Footprint fi's floor under the frontage rule (NaN: it faces
        /// no street or lot - the old floor stands). A part takes its
        /// outline's.</summary>
        public static float FrontFloor(CityMap map, int fi)
        {
            if (floorCacheMap != map) { floorCache.Clear(); natFront.Clear(); floorCacheMap = map; }
            FloorCacheSwitch();
            var f = map.footprints[fi];
            int key = f.part && f.outline >= 0 && f.outline < map.footprints.Length ? f.outline : fi;
            if (floorCache.TryGetValue(key, out float v)) return v;
            v = FrontFloorOf(map, map.footprints[key], key);
            floorCache[key] = v;
            return v;
        }

        static float FrontFloorOf(CityMap map, CityMap.Footprint f, int fi)
        {
            if (!EntranceWall(map, fi, out var wa, out var wc)) return float.NaN;
            var wd = wc - wa;
            return FrontHigh(map, wa, wc, new Vector2(wd.y, -wd.x).normalized);
        }

        /// <summary>The entrance wall the frontage rule reads for footprint fi (outward normal (d.y, -d.x)
        /// of d = wc - wa): a strip centre's wall facing its lot, any other building's wall facing its
        /// nearest street best. False: none (the old floor stands). The shots frame the same wall.</summary>
        public static bool EntranceWall(CityMap map, int fi, out Vector2 wa, out Vector2 wc)
        {
            wa = wc = default;
            var f = map.footprints[fi];
            var pts = f.pts;
            if (pts == null || pts.Length < 3) return false;
            // a strip centre faces its lot (EmitFootprint's shopfront rule), every other building its nearest street
            bool shop = f.style == 4 && f.minH <= 0.05f && f.h > ShopFloorH + 1.5f;
            bool cov = shop && (!map.footprintBounds.Contains(f.centre) || LrIs(fi, LcStrip));
            Vector2 q;
            // (a big building's street can be more than 70 m from its middle: the reach grows with its plan)
            float reach = 70f + Mathf.Max(f.hu, f.hv);
            if (cov && NearestLotPoint(map, f.centre, 90f, out q)) { }
            else if (map.NearestRoadPoint(f.centre, reach, true, out int ei, out float s, out _)) q = map.edges[ei].PointAt(s);
            else return false;
            var to = q - f.centre;
            if (to.sqrMagnitude < 1e-4f) return false;
            to.Normalize();
            // the entrance: the ONE wall facing that way best (the shopfront's own rule) - a building square to a
            // corner has two walls half facing it, and the higher one's ground would leave the other's shops under
            // a tall band of wall
            int n = pts.Length, best = -1;
            float bestDot = 0.5f;
            for (int i = 0; i < n; i++)
            {
                Vector2 d = pts[(i + 1) % n] - pts[i];
                float len = d.magnitude;
                if (len < 2f) continue;
                float dt = Vector2.Dot(new Vector2(d.y, -d.x) / len, to);
                if (dt > bestDot) { bestDot = dt; best = i; }
            }
            if (best < 0) return false;
            wa = pts[best]; wc = pts[(best + 1) % n];
            return true;
        }

        /// <summary>The highest frontage along a wall, every metre at most.</summary>
        static float FrontHigh(CityMap map, Vector2 a, Vector2 c, Vector2 n)
        {
            float len = Vector2.Distance(a, c);
            int k = Mathf.Max(2, Mathf.CeilToInt(len));
            float hi = float.NegativeInfinity;
            for (int j = 0; j <= k; j++)
            {
                var p = Vector2.Lerp(a, c, j / (float)k) + n * FrontOutM;
                hi = Mathf.Max(hi, FrontY(map, p));
            }
            return hi;
        }

        /// <summary>The floor EmitFootprint stands footprint fi on under the rule,
        /// given its old one (the beacons' tower heights read it): a house or a
        /// landmark keeps the old.</summary>
        public static float FrontFloorFor(CityMap map, int fi, float oldFloor)
        {
            var f = map.footprints[fi];
            var gf = f.part && f.outline >= 0 && f.outline < map.footprints.Length ? map.footprints[f.outline] : f;
            if (f.style == 3 || f.landmark != 0 || gf.landmark != 0) return oldFloor;
            // (read, never cached: whatever stage of the load asks, the tiles' and the skyline's own floors stay theirs)
            FloorCacheSwitch();
            int key = f.part && f.outline >= 0 && f.outline < map.footprints.Length ? f.outline : fi;
            float ff = floorCacheMap == map && floorCache.TryGetValue(key, out float v) ? v : FrontFloorOf(map, map.footprints[key], key);
            return float.IsNaN(ff) ? oldFloor : Mathf.Max(ff, oldFloor - FrontDropMaxM);
        }

        /// <summary>EmitFootprint: the floor at the frontage, the roof with it,
        /// the walls down to the lower of the two grounds.</summary>
        static void FrontFloorApply(CityMap map, int fi, ref float y0, ref float top, ref float floorP)
        {
            float ff = FrontFloor(map, fi);
            if (float.IsNaN(ff)) return;
            ff = Mathf.Max(ff, floorP - FrontDropMaxM);
            top += ff - floorP;
            y0 = Mathf.Min(y0, ff - BuildingSink);
            floorP = ff;
        }

        /// <summary>A fill box's floor: its front wall's frontage (NaN: none to read).</summary>
        static float BoxFrontFloor(CityMap map, Vector2 a, Vector2 c, Vector2 n)
        {
            if (Vector2.Distance(a, c) < 2f) return float.NaN;
            return FrontHigh(map, a, c, n);
        }

        /// <summary>A shop front's door stands at most this far over the walk at it (the B1 check's 0.15 m,
        /// less the few cm the drawn surface can lie under the rule's ground).</summary>
        public const float DoorFloatMaxM = 0.12f;

        /// <summary>One shop front's floor (fix round, the review's D2): its DOOR (the front's middle) at the
        /// walk there - never more than <see cref="DoorFloatMaxM"/> over it - and, where the front's rise
        /// allows, its high end buried by no more than <see cref="StepBuryM"/>; on a steeper front the high
        /// end is buried by its own slope (a sill under the walk), never the door lifted over it.</summary>
        static float StepFloor(CityMap map, Vector2 pa, Vector2 pc, Vector2 n, out float door, out float hi)
        {
            // (round B2, CityMeshes.FloorDrawn.cs: the tile's drawn surface in front, where it draws one)
            hi = FrontHighD(map, pa, pc, n);
            var m = (pa + pc) * 0.5f + n * FrontOutM;
            door = FrontD(map, m, out bool dDrawn);
            float mid = door;
            // (round B2: the walk under the whole doorway, its lowest - the middle +- 0.5 m every quarter metre - where it
            // slopes across the door: the door never stands a step over any of it. Only the tile's drawn reads count (the
            // model a read falls back to outside the tile is no walk), and a read more than DoorGapM under the middle's
            // is a gap in the walk or a lower surface beside it, not the walk under the door)
            if (FloorDrawnOn && dDrawn)
            {
                var along = (pc - pa).normalized * 0.25f;
                for (int q = 1; q <= 2; q++)
                    for (int sg = -1; sg <= 1; sg += 2)
                    {
                        float y = FrontD(map, m + along * (q * sg), out bool dr);
                        if (dr && y > mid - DoorGapM) door = Mathf.Min(door, y);
                    }
            }
            float f = Mathf.Min(Mathf.Max(door, hi - StepBuryM), door + DoorFloatMaxM);
            // (round B2 fix, the review's D2) a STEEP front - the door at the walk (at most DoorFloatMaxM over it) still leaves
            // its high end buried past SteepBuryM (B1's tolerance: a rise of more than about 0.27 m from the door, the review's
            // "~0.3 m"), the door read off the drawn surface: a strip centre's bay at the bottom of its lot's dip or slope, the
            // uphill glass in the lot. Where PC108 stood that front higher (its model frontage) it takes the BALANCED floor -
            // halfway between the walk at the door's middle and the high end, so the door and the high end are off the surface
            // by the same - never under the door-at-the-walk floor and never over PC108's own: no front buried deeper than the
            // door-at-the-walk rule leaves it, none floating higher than PC108 stood it, and a front PC108 stood within B1's
            // 0.15 m both ways stays within it. (Its door may stand more than DoorRunCapM over the walk: then it is a run of
            // its own.) PSX_CITY_FLOORFIX_STEEP=0: the door at the walk whatever the rise (the round's first NEW, 9ae435f6).
            if (FloorDrawnOn && FloorSteepOn && dDrawn && hi - f > SteepBuryM)
            {
                FloorDrawnStats.steep++;
                float fP = StepFloorModel(map, pa, pc, n);
                if (fP > f) { f = Mathf.Min(fP, Mathf.Max(f, 0.5f * (mid + hi))); FloorDrawnStats.steepSplit++; }
            }
            return f;
        }

        /// <summary>(Round B2 fix, the review's D2) a steep front takes the balanced floor where PC108 stood it higher;
        /// PSX_CITY_FLOORFIX_STEEP=0: its door at the walk whatever its rise (the round's first NEW, 9ae435f6).</summary>
        public static bool FloorSteepOn = System.Environment.GetEnvironmentVariable("PSX_CITY_FLOORFIX_STEEP") != "0";
        /// <summary>A front whose high end the door-at-the-walk floor leaves buried more than this (SANITY B1's tolerance) is steep.</summary>
        const float SteepBuryM = 0.15f;

        /// <summary>PC108's floor for one shop front (its StepFloor on the model frontage, before any run lifted it).</summary>
        static float StepFloorModel(CityMap map, Vector2 pa, Vector2 pc, Vector2 n)
        {
            float hiM = FrontHigh(map, pa, pc, n);
            float dM = FrontY(map, (pa + pc) * 0.5f + n * FrontOutM);
            return Mathf.Min(Mathf.Max(dM, hiM - StepBuryM), dM + DoorFloatMaxM);
        }

        /// <summary>The lowest frontage along a stretch of wall, every metre at most.</summary>
        static float FrontLow(CityMap map, Vector2 a, Vector2 c, Vector2 n)
        {
            float len = Vector2.Distance(a, c);
            int k = Mathf.Max(2, Mathf.CeilToInt(len));
            float lo = float.PositiveInfinity;
            for (int j = 0; j <= k; j++) lo = Mathf.Min(lo, FrontY(map, Vector2.Lerp(a, c, j / (float)k) + n * FrontOutM));
            return lo;
        }

        // ------------------------------------------------------------------
        //  THE STEPPED SHOPFRONT
        // ------------------------------------------------------------------
        struct StepRun { public int i0, i1; public float rf, rTop; public bool plinth, pad; }
        static readonly List<float> stepFloors = new List<float>(64), stepDoors = new List<float>(64);
        static readonly List<bool> stepPad = new List<bool>(64);
        /// <summary>(Round B2) a run's floor stands at most this far over the walk at any of its doors (B1's 0.15 m).</summary>
        const float DoorRunCapM = 0.13f;
        /// <summary>(Round B2) a doorway read this far under the door's middle is a gap or a lower surface, not its walk.</summary>
        const float DoorGapM = 0.15f;
        static readonly List<StepRun> stepRuns = new List<StepRun>(32);
        static readonly List<int> stepRunOf = new List<int>(64);
        static readonly List<float> stepCols = new List<float>(64);
        static readonly List<float> stackA = new List<float>(8), stackB = new List<float>(8);
        static readonly List<float> zipL = new List<float>(16), zipR = new List<float>(16);

        /// <summary>EmitWallStyled's retail wall under the rule. The shop band
        /// from the building's floor (<paramref name="floor"/>), its fronts
        /// stepped where the walk in front of them rises, a stone plinth under a
        /// run where the ground can show below it, a plain stone fascia over a
        /// lower run up to the wall's band line (no cut window rows), the wall's
        /// atlas over that line in one piece. (Fix round, the review's D1.) The
        /// wall is drawn in COLUMNS - the wall's own panel columns and every
        /// run's (a strip centre: every bay's) ends - so every piece meets the
        /// band line at the same vertices, and where two runs meet each side's
        /// pieces carry the other side's heights on that edge: shared vertices,
        /// no T-junction, no dotted crack of sky through the wall. The other
        /// walls as before (their atlas from the foot to the band's line, then on up).</summary>
        static void EmitRetailWallFix(TileMeshes tm, Vector2 a, Vector2 c, float y0, float y1, Vector2 outward,
                                      bool shopFront, Slot wallSlot, int baysSeed, float floor)
        {
            float split = Mathf.Min(floor + ShopFloorH, y1);
            if (!shopFront || fixMap == null)
            {
                if (shopFront) { EmitRetailWallOld(tm, a, c, y0, y1, outward, wallSlot, baysSeed, floor); return; }
                float ya = PlinthBelowFloor(fixMap, tm, a, c, outward, y0, floor);
                if (sb3One && baysSeed >= 0) { Sb3StripWall(tm, a, c, ya, y1, outward, baysSeed, floor); return; }   // SMALL BUILDINGS 3, round 7: a one-storey strip has no office windows
                if (split > ya + 0.05f) EmitFacadeQuad(tm, wallSlot, a, c, ya, split, outward);
                if (y1 > split + 0.2f) EmitFacadeQuad(tm, wallSlot, a, c, split, y1, outward);
                return;
            }
            float wallW = Vector2.Distance(a, c);
            if (wallW < 0.05f) return;
            bool bays = baysSeed >= 0;
            int nf = ShopFrontCount(wallW, bays);
            stepFloors.Clear(); stepDoors.Clear(); stepPad.Clear();
            for (int i = 0; i < nf; i++)
            {
                Vector2 pa = Vector2.Lerp(a, c, (float)i / nf), pc = Vector2.Lerp(a, c, (float)(i + 1) / nf);
                float f = StepFloor(fixMap, pa, pc, outward, out float door, out float hi);
                // (round B2) a strip centre's bay whose lot rises along it more than a step takes: a RAISED WALK in front
                // of it at its floor - the walk's highest - with a curb face down to the lot (CityMeshes.FloorDrawn.cs)
                bool pad = false;
                if (bays && FloorPadsOn && fdTile && inBuild && !skylineBuild && hi - f > PadNeedM)
                {
                    if (buckets[(int)Slot.Pavement].Count == 0) FloorDrawnStats.padsNoPaving++;
                    else if (PadFits(fixMap, pa, pc, outward, out float padTop)) { pad = true; f = padTop; }
                }
                stepFloors.Add(f); stepDoors.Add(door); stepPad.Add(pad);
            }
            // the runs: neighbouring fronts within StepJoinM share one floor (the higher), a raised walk's with raised walks'
            // only, and (round B2) never a door lifted past DoorRunCapM over the walk at it
            stepRuns.Clear(); stepRunOf.Clear();
            float lowF = float.PositiveInfinity, bandTop = split;
            for (int r0 = 0; r0 < nf;)
            {
                int r1 = r0 + 1; float rf = stepFloors[r0];
                float cap = stepPad[r0] || !FloorDrawnOn ? float.MaxValue : stepDoors[r0] + DoorRunCapM;
                while (r1 < nf && stepPad[r1] == stepPad[r0] && Mathf.Abs(stepFloors[r1] - stepFloors[r0]) < StepJoinM)
                {
                    float nrf = Mathf.Max(rf, stepFloors[r1]);
                    float ncap = stepPad[r1] || !FloorDrawnOn ? cap : Mathf.Min(cap, stepDoors[r1] + DoorRunCapM);
                    if (nrf > ncap) break;
                    rf = nrf; cap = ncap; r1++;
                }
                Vector2 ra = Vector2.Lerp(a, c, (float)r0 / nf), rc = Vector2.Lerp(a, c, (float)r1 / nf);
                // the plinth only where the ground in front can show under the run's floor (the review's D6: one wholly
                // under the walk is not drawn; 0.10 m of margin for the drawn surface lying under the rule's ground - and
                // (round B2 fix, the review's D7) a few cm where it IS the drawn surface); a raised walk's run has none
                bool plinth = !stepPad[r0] && PlinthUnderRun(fixMap, ra, rc, outward, rf);
                stepRuns.Add(new StepRun { i0 = r0, i1 = r1, rf = rf, rTop = Mathf.Min(rf + ShopFloorH, y1), plinth = plinth, pad = stepPad[r0] });
                for (int i = r0; i < r1; i++) stepRunOf.Add(stepRuns.Count - 1);
                lowF = Mathf.Min(lowF, rf);
                bandTop = Mathf.Max(bandTop, Mathf.Min(rf + ShopFloorH, y1));
                r0 = r1;
            }
            float yFoot = Mathf.Min(y0, lowF - BuildingSink);
            // the columns: the wall's own panel columns (the atlas over the band line), every run's ends, every bay's
            stepCols.Clear();
            int nxW = PanelCount(wallW);
            for (int i = 0; i <= nxW; i++) stepCols.Add((float)i / nxW);
            if (bays) { for (int i = 1; i < nf; i++) stepCols.Add((float)i / nf); }
            else foreach (var r in stepRuns) if (r.i0 > 0) stepCols.Add((float)r.i0 / nf);
            stepCols.Sort();
            for (int i = stepCols.Count - 1; i > 0; i--)
                if (stepCols[i] - stepCols[i - 1] < 1e-4f) stepCols.RemoveAt(stepCols[i] >= 1f ? i - 1 : i);

            var stoneBk = buckets[(int)Slot.FacadeGlass];
            var shopBk = buckets[(int)Slot.Shops];
            var keep = Bucket.Tint; bool keepOn = Bucket.FacOn;
            for (int j = 0; j + 1 < stepCols.Count; j++)
            {
                float sa = stepCols[j], sb = stepCols[j + 1];
                int q = RunAtS((sa + sb) * 0.5f, nf);
                var run = stepRuns[q];
                int ql = j > 0 ? RunAtS((stepCols[j - 1] + sa) * 0.5f, nf) : q;
                int qr = j + 2 < stepCols.Count ? RunAtS((sb + stepCols[j + 2]) * 0.5f, nf) : q;
                List<float> xl = null, xr = null;
                if (ql != q) { RunStack(ql, yFoot, bandTop, stackA); xl = stackA; }
                if (qr != q) { RunStack(qr, yFoot, bandTop, stackB); xr = stackB; }
                float rTopD = RunTopDrawn(run, bandTop);
                // the plinth and the fascia over a lower run: stone (column 7 in the facade bucket: no draw)
                if (run.plinth || bandTop > rTopD)
                {
                    PartsTint(StoneGrey * 0.82f, false);
                    float u0 = sa * wallW * 0.5f, u1 = sb * wallW * 0.5f;
                    if (run.plinth) WallPiece(stoneBk, tm, a, c, sa, sb, yFoot, run.rf, outward, u0, u1, PartV(yFoot), PartV(run.rf), xl, xr);
                    if (bandTop > rTopD) WallPiece(stoneBk, tm, a, c, sa, sb, rTopD, bandTop, outward, u0, u1, PartV(rTopD), PartV(bandTop), xl, xr);
                    Bucket.Tint = keep; Bucket.FacOn = keepOn;
                }
                // the shop front: the lettered atlas' fronts (a 24 m repeat of four) or a strip centre's bay (each its own look)
                if (bays && Sb3Strips) { }   // SMALL BUILDINGS 3: a storefront in depth, a run at a time (below)
                else if (bays)
                {
                    int bi = Mathf.Clamp(Mathf.FloorToInt((sa + sb) * 0.5f * nf), 0, nf - 1);
                    uint h = (uint)(baysSeed * 73856093) ^ (uint)(bi * 19349663);
                    h ^= h >> 13; h *= 0x5bd1e995; h ^= h >> 15;
                    bool door = (h & 3) != 0;
                    float bu0 = door ? 0.5f : 0.25f, bu1 = bu0 + 0.25f, bv1 = door ? 0.45f : 1f;
                    WallPiece(shopBk, tm, a, c, sa, sb, run.rf, rTopD, outward,
                              Mathf.Lerp(bu0, bu1, sa * nf - bi), Mathf.Lerp(bu0, bu1, sb * nf - bi), 0f, bv1, xl, xr);
                }
                else WallPiece(shopBk, tm, a, c, sa, sb, run.rf, rTopD, outward, sa * nf * 0.25f, sb * nf * 0.25f, 0f, 1f, xl, xr);
            }
            // the wall over the band line: one piece in the same columns
            if (sb3One && bays) Sb3Fascia(tm, a, c, bandTop, y1, outward, baysSeed, floor);   // SMALL BUILDINGS 3, round 7: the sign band of a one-storey strip
            else if (y1 > bandTop + 0.01f) UpperColumns(tm, wallSlot, a, c, wallW, bandTop, y1, outward);
            // (round B2) the raised walks in front of the runs that stand on one (CityMeshes.FloorDrawn.cs)
            for (int q = 0; q < stepRuns.Count; q++)
            {
                var r = stepRuns[q];
                if (!r.pad) continue;
                float lt = q > 0 && stepRuns[q - 1].pad ? stepRuns[q - 1].rf : float.NaN;
                float rt = q + 1 < stepRuns.Count && stepRuns[q + 1].pad ? stepRuns[q + 1].rf : float.NaN;
                // (drawn at the end of the tile's build, after every pass that reads the ground's sheets: FloorDrawnFlushPads)
                padQueue.Add(new PadSpec { ra = Vector2.Lerp(a, c, (float)r.i0 / nf), rc = Vector2.Lerp(a, c, (float)r.i1 / nf), n = outward, top = r.rf, lt = lt, rt = rt, fronts = r.i1 - r.i0 });
            }
            // each run's canopy and sign band, and the audit's fronts
            sb3Seed = baysSeed; sb3BandY = bandTop;
            if (bays && Sb3Strips) Sb5CanopyLevels();   // SMALL BUILDINGS 5: one canopy height over the walk's steps
            foreach (var r in stepRuns)
            {
                Vector2 ra = Vector2.Lerp(a, c, (float)r.i0 / nf), rc = Vector2.Lerp(a, c, (float)r.i1 / nf);
                sb9Bay0 = r.i0;   // SMALL BUILDINGS 5: the run's first bay, for the shops' names
                if (bays && Sb3Strips) { Sb3Storefront(tm, ra, rc, r.rf, RunTopDrawn(r, bandTop), outward, baysSeed); sb4Strip = sb3One; sb5RunAt++; }   // (round 7: the covered walk and its signs on a one-storey strip only)
                EmitStorefront(tm, ra, rc, r.rf, r.rTop, y1, outward);
                sb4Strip = false;
                float foot = r.plinth ? yFoot : r.rf;
                for (int i = r.i0; i < r.i1; i++) AuditFloor(bays ? FloorKindShopsCov : floorAuditShopKind, a, c, outward, (float)i / nf, (float)(i + 1) / nf, r.rf, foot);
            }
        }

        static int RunAtS(float s, int nf) => stepRunOf[Mathf.Clamp(Mathf.FloorToInt(s * nf), 0, nf - 1)];

        /// <summary>A run's shop top as drawn: the band line itself when within 2 cm of it (no sliver of a gap).</summary>
        static float RunTopDrawn(StepRun r, float bandTop) => bandTop - r.rTop < 0.02f ? bandTop : r.rTop;

        /// <summary>The heights a run's column has on its edges up to the band line (its pieces' ends).</summary>
        static void RunStack(int q, float yFoot, float bandTop, List<float> s)
        {
            var r = stepRuns[q];
            s.Clear();
            if (r.plinth) s.Add(yFoot);
            s.Add(r.rf);
            float t = RunTopDrawn(r, bandTop);
            s.Add(t);
            if (bandTop > t) s.Add(bandTop);
        }

        /// <summary>The wall over a stepped shopfront's band line, in <see cref="stepCols"/>: the facade atlas
        /// as <see cref="EmitFacadeQuad"/> lays it (whole repeats along the wall, V in the building's floors,
        /// the wall's structure frame, a tower's crown band), its columns the shopfront's.</summary>
        static void UpperColumns(TileMeshes tm, Slot style, Vector2 a, Vector2 c, float wallW, float ya, float yb, Vector2 outward)
        {
            if (style == Slot.FacadeHouse && HouseWallsOn) { EmitFacadeQuad(tm, style, a, c, ya, yb, outward); return; }
            var bk = buckets[(int)style];
            if (style == Slot.FacadeGlass)
            {
                var lk = FacadeLooks[facLook];
                float ur = Mathf.Max(1f, Mathf.Round(wallW / lk.uM));
                float rep = facFloorH * lk.floors;
                Bucket.FacOn = true;
                Bucket.FacA = new Vector2(a.x - tm.origin.x, a.y - tm.origin.z);
                Bucket.FacDir = (c - a) / wallW;
                Bucket.FacLen = wallW;
                Bucket.FacZ = (Mathf.Max(yb, facWallTop) - facBase) / facFloorH;
                Bucket.FacW = FacadeStructPack(facCornerA, facCornerB);
                var keep = Bucket.Tint;
                float cy = facCrownY;
                if (yb <= cy + 0.3f) UpperRows(bk, tm, a, c, ya, yb, outward, ur, rep, facBase);
                else if (ya < cy - 0.3f)
                {
                    FacadeCrown(false); UpperRows(bk, tm, a, c, ya, cy, outward, ur, rep, facBase);
                    FacadeCrown(true); UpperRows(bk, tm, a, c, cy, yb, outward, ur, rep, facBase);
                }
                else { FacadeCrown(true); UpperRows(bk, tm, a, c, ya, yb, outward, ur, rep, facBase); }
                Bucket.Tint = keep;
                Bucket.FacOn = false;
                return;
            }
            var fm = FacadeMeters[(int)style - (int)Slot.FacadeTower];
            float u = Mathf.Max(1f, Mathf.Round(wallW / fm.x));
            float v = Mathf.Max(1f, Mathf.Round((yb - ya) / fm.y));
            // v from 0 at the band line to v at the top (EmitFacadeQuad's other looks): the rows in V units
            UpperRows(bk, tm, a, c, ya, yb, outward, u, (yb - ya) / v, ya);
        }

        /// <summary>Rows of <see cref="PanelCount"/> over [ya, yb] in the columns <see cref="stepCols"/>: u = uR x the
        /// column's place along the wall, v = (y - vBase) / rep.</summary>
        static void UpperRows(Bucket bk, TileMeshes tm, Vector2 a, Vector2 c, float ya, float yb, Vector2 outward, float uR, float rep, float vBase)
        {
            int ny = PanelCount(yb - ya);
            for (int k = 0; k < ny; k++)
            {
                float y0 = Mathf.Lerp(ya, yb, (float)k / ny), y1 = Mathf.Lerp(ya, yb, (float)(k + 1) / ny);
                for (int j = 0; j + 1 < stepCols.Count; j++)
                    bk.Wall(L(Vector2.Lerp(a, c, stepCols[j]), 0f, tm), L(Vector2.Lerp(a, c, stepCols[j + 1]), 0f, tm), y0, y1, outward,
                            uR * stepCols[j], uR * stepCols[j + 1], (y0 - vBase) / rep, (y1 - vBase) / rep);
            }
        }

        /// <summary>One piece of a wall: [sa, sb] of the way from a to c by [ya, yb], its UV affine (ua / ub at its
        /// ends, va / vb at its foot / top), with the heights of <paramref name="xl"/> / <paramref name="xr"/> that lie
        /// strictly inside (ya, yb) added on its left / right edge - the neighbouring run's vertices on that line, so
        /// the two sides share them. Without any it is the plain quad; with them a ladder of triangles between its
        /// two edges (none degenerate: each has two corners on one edge and one on the other).</summary>
        static void WallPiece(Bucket bk, TileMeshes tm, Vector2 a, Vector2 c, float sa, float sb, float ya, float yb, Vector2 outward,
                              float ua, float ub, float va, float vb, List<float> xl, List<float> xr)
        {
            if (yb - ya < 1e-4f || sb - sa < 1e-6f) return;
            Vector2 pa = Vector2.Lerp(a, c, sa), pb = Vector2.Lerp(a, c, sb);
            zipL.Clear(); zipR.Clear();
            zipL.Add(ya); zipR.Add(ya);
            if (xl != null) foreach (float h in xl) if (h > ya + 1e-4f && h < yb - 1e-4f) zipL.Add(h);
            if (xr != null) foreach (float h in xr) if (h > ya + 1e-4f && h < yb - 1e-4f) zipR.Add(h);
            zipL.Add(yb); zipR.Add(yb);
            if (zipL.Count == 2 && zipR.Count == 2) { bk.Wall(L(pa, 0f, tm), L(pb, 0f, tm), ya, yb, outward, ua, ub, va, vb); return; }
            float kv = (vb - va) / (yb - ya);
            var o3 = new Vector3(outward.x, 0f, outward.y);
            int i = 0, j = 0;
            while (i < zipL.Count - 1 || j < zipR.Count - 1)
            {
                bool left = j >= zipR.Count - 1 || (i < zipL.Count - 1 && zipL[i + 1] <= zipR[j + 1]);
                Vector3 p, q, r; Vector2 up, uq, ur;
                if (left)
                {
                    p = L(pa, zipL[i], tm); q = L(pa, zipL[i + 1], tm); r = L(pb, zipR[j], tm);
                    up = new Vector2(ua, va + (zipL[i] - ya) * kv); uq = new Vector2(ua, va + (zipL[i + 1] - ya) * kv); ur = new Vector2(ub, va + (zipR[j] - ya) * kv);
                    i++;
                }
                else
                {
                    p = L(pb, zipR[j], tm); q = L(pb, zipR[j + 1], tm); r = L(pa, zipL[i], tm);
                    up = new Vector2(ub, va + (zipR[j] - ya) * kv); uq = new Vector2(ub, va + (zipR[j + 1] - ya) * kv); ur = new Vector2(ua, va + (zipL[i] - ya) * kv);
                    j++;
                }
                // Tri(p, q, r) draws (p, r, q), facing Cross(r - p, q - p) (Wall's last triangle faces outward the same way)
                if (Vector3.Dot(Vector3.Cross(r - p, q - p), o3) >= 0f) bk.Tri(p, q, r, up, uq, ur);
                else bk.Tri(p, r, q, up, ur, uq);
            }
        }

        /// <summary>The old retail shopfront wall from an explicit floor (no map to read the frontage on).</summary>
        static void EmitRetailWallOld(TileMeshes tm, Vector2 a, Vector2 c, float y0, float y1, Vector2 outward, Slot wallSlot, int baysSeed, float floor)
        {
            float split = Mathf.Min(floor + ShopFloorH, y1);
            FloorPlinth(tm, a, c, y0, floor, outward);
            if (baysSeed >= 0) EmitBays(tm, a, c, floor, split, outward, baysSeed);
            else
            {
                float reps = Mathf.Max(1f, Mathf.Round(Vector2.Distance(a, c) / FacadeMeters[3].x));
                EmitPanels(tm, Slot.Shops, a, c, floor, split, outward, reps, 1f);
            }
            EmitStorefront(tm, a, c, floor, split, y1, outward);
            AuditShopFronts(a, c, outward, baysSeed >= 0, floor, y0);
            if (y1 > split + 0.2f) EmitFacadeQuad(tm, wallSlot, a, c, split, y1, outward);
        }

        /// <summary>A wall that is not a shopfront, where its ground falls below the
        /// building's floor: a stone plinth from its foot to the floor and the
        /// atlas from the floor (its storeys whole); returns where the atlas
        /// starts (the foot, as before, where the ground is at the floor).</summary>
        static float PlinthBelowFloor(CityMap map, TileMeshes tm, Vector2 a, Vector2 c, Vector2 n, float y0, float floor)
        {
            if (map == null || skylineBuild || proxyBuild || floor - y0 < BuildingSink + 0.05f) return y0;
            float len = Vector2.Distance(a, c);
            if (len < 0.5f) return y0;
            int k = Mathf.Max(2, Mathf.CeilToInt(len / 2f));
            float lo = float.PositiveInfinity;
            for (int j = 0; j <= k; j++)
            {
                var p = Vector2.Lerp(a, c, j / (float)k) + n * 0.5f;
                lo = Mathf.Min(lo, PlinthGround(map, p));   // (round B2: the drawn surface where the tile draws one)
            }
            if (lo > floor - 0.10f) return y0;
            // a base course, not a blank wall: where the ground falls more than a plinth's height below the
            // floor the storeys go on down to it (a hillside building's lower floor, its windows), as before
            if (floor - lo > PlinthMaxM) return y0;
            FloorPlinth(tm, a, c, y0, floor, n);
            return floor;
        }
        /// <summary>The tallest stone plinth a wall that is not a shopfront takes under its floor.</summary>
        const float PlinthMaxM = 1.2f;

        /// <summary>A stone plinth (column 7's stone under the building's tint: the facade bucket, no draw) from y0
        /// to y1, in the wall's own panel columns (EmitPanels'), so the atlas over it meets it at shared vertices.</summary>
        static void FloorPlinth(TileMeshes tm, Vector2 a, Vector2 c, float y0, float y1, Vector2 outward)
        {
            if (y1 - y0 < 0.02f) return;
            float len = Vector2.Distance(a, c);
            if (len < 0.05f) return;
            var keep = Bucket.Tint; bool keepOn = Bucket.FacOn;
            PartsTint(StoneGrey * 0.82f, false);
            var bk = buckets[(int)Slot.FacadeGlass];
            int nx = PanelCount(len);
            float v0 = PartV(y0), v1 = PartV(y1);
            for (int i = 0; i < nx; i++)
            {
                float s0 = (float)i / nx, s1 = (float)(i + 1) / nx;
                bk.Wall(L(Vector2.Lerp(a, c, s0), 0f, tm), L(Vector2.Lerp(a, c, s1), 0f, tm), y0, y1, outward, s0 * len * 0.5f, s1 * len * 0.5f, v0, v1);
            }
            Bucket.Tint = keep; Bucket.FacOn = keepOn;
        }

        /// <summary>The audit's street wall of a building that is not a shop: the
        /// wall facing its nearest street (the shopfront's rule), -1 none.</summary>
        static int AuditFrontWall(CityMap map, Vector2 centre, List<Vector2> poly)
        {
            if (FloorAudit == null || floorAuditId == int.MinValue) return -1;
            if (!map.NearestRoadPoint(centre, 70f, true, out int ei, out float s, out _)) return -1;
            var to = (map.edges[ei].PointAt(s) - centre).normalized;
            int best = -1; float bestDot = 0.5f;
            for (int i = 0; i < poly.Count; i++)
            {
                var d = poly[(i + 1) % poly.Count] - poly[i];
                if (d.sqrMagnitude < 4f) continue;
                var nn = new Vector2(d.y, -d.x).normalized;
                float dt = Vector2.Dot(nn, to);
                if (dt > bestDot) { bestDot = dt; best = i; }
            }
            return best;
        }

        static byte AuditKindOf(CityMap.Footprint f) => f.style == 0 ? FloorKindTower : f.style == 1 ? FloorKindMid : FloorKindBrick;
    }
}
