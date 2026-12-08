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
    //  THE RULE (PSX_CITY_FLOORFIX, default ON; 0 = the old floor, the A/B):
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
        /// <summary>PSX_CITY_FLOORFIX=0: every building on its lowest corner, as
        /// before (the A/B). Not readonly: the sanity check and the shots build
        /// both in one run.</summary>
        public static bool FloorFixOn = System.Environment.GetEnvironmentVariable("PSX_CITY_FLOORFIX") != "0";

        /// <summary>How far out of a wall its frontage is read (the walk, lot or plaza its door opens on).</summary>
        public const float FrontOutM = 1.0f;
        /// <summary>A shop front's floor buries at most this much of its glass at its high end.</summary>
        public const float StepBuryM = 0.10f;
        /// <summary>Neighbouring fronts this close in floor are one run.</summary>
        const float StepJoinM = 0.05f;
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
            var f = map.footprints[fi];
            int key = f.part && f.outline >= 0 && f.outline < map.footprints.Length ? f.outline : fi;
            if (floorCache.TryGetValue(key, out float v)) return v;
            v = FrontFloorOf(map, map.footprints[key], key);
            floorCache[key] = v;
            return v;
        }

        static float FrontFloorOf(CityMap map, CityMap.Footprint f, int fi)
        {
            var pts = f.pts;
            if (pts == null || pts.Length < 3) return float.NaN;
            // a strip centre faces its lot (EmitFootprint's shopfront rule), every other building its nearest street
            bool shop = f.style == 4 && f.minH <= 0.05f && f.h > ShopFloorH + 1.5f;
            bool cov = shop && (!map.footprintBounds.Contains(f.centre) || LrIs(fi, LcStrip));
            Vector2 q;
            // (a big building's street can be more than 70 m from its middle: the reach grows with its plan)
            float reach = 70f + Mathf.Max(f.hu, f.hv);
            if (cov && NearestLotPoint(map, f.centre, 90f, out q)) { }
            else if (map.NearestRoadPoint(f.centre, reach, true, out int ei, out float s, out _)) q = map.edges[ei].PointAt(s);
            else return float.NaN;
            var to = q - f.centre;
            if (to.sqrMagnitude < 1e-4f) return float.NaN;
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
            if (best < 0) return float.NaN;
            Vector2 wa = pts[best], wc = pts[(best + 1) % n], wd = wc - wa;
            return FrontHigh(map, wa, wc, new Vector2(wd.y, -wd.x).normalized);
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

        /// <summary>One shop front's floor: the frontage at its door (its
        /// middle), never more than <see cref="StepBuryM"/> under its highest.</summary>
        static float StepFloor(CityMap map, Vector2 pa, Vector2 pc, Vector2 n)
        {
            float hi = FrontHigh(map, pa, pc, n);
            var m = (pa + pc) * 0.5f + n * FrontOutM;
            return Mathf.Max(FrontY(map, m), hi - StepBuryM);
        }

        // ------------------------------------------------------------------
        //  THE STEPPED SHOPFRONT
        // ------------------------------------------------------------------
        static readonly List<float> stepFloors = new List<float>(64);

        /// <summary>EmitWallStyled's retail wall under the rule: the shop band
        /// from the building's floor (<paramref name="floor"/>), its fronts
        /// stepped where the walk in front of them rises, a stone plinth under
        /// each, the atlas over the lower ones; the other walls as before
        /// (their atlas from the foot to the band's line, then on up).</summary>
        static void EmitRetailWallFix(TileMeshes tm, Vector2 a, Vector2 c, float y0, float y1, Vector2 outward,
                                      bool shopFront, Slot wallSlot, int baysSeed, float floor)
        {
            float split = Mathf.Min(floor + ShopFloorH, y1);
            if (!shopFront || fixMap == null)
            {
                if (shopFront) { EmitRetailWallOld(tm, a, c, y0, y1, outward, wallSlot, baysSeed, floor); return; }
                float ya = PlinthBelowFloor(fixMap, tm, a, c, outward, y0, floor);
                if (split > ya + 0.05f) EmitFacadeQuad(tm, wallSlot, a, c, ya, split, outward);
                if (y1 > split + 0.2f) EmitFacadeQuad(tm, wallSlot, a, c, split, y1, outward);
                return;
            }
            float wallW = Vector2.Distance(a, c);
            bool bays = baysSeed >= 0;
            int nf = ShopFrontCount(wallW, bays);
            stepFloors.Clear();
            for (int i = 0; i < nf; i++)
                stepFloors.Add(StepFloor(fixMap, Vector2.Lerp(a, c, (float)i / nf), Vector2.Lerp(a, c, (float)(i + 1) / nf), outward));
            // the wall's band line: the highest run's top (the building's floor's, at least)
            float bandTop = split;
            foreach (float s in stepFloors) bandTop = Mathf.Max(bandTop, Mathf.Min(s + ShopFloorH, y1));
            int r0 = 0;
            while (r0 < nf)
            {
                int r1 = r0 + 1; float rf = stepFloors[r0];
                while (r1 < nf && Mathf.Abs(stepFloors[r1] - stepFloors[r0]) < StepJoinM) { rf = Mathf.Max(rf, stepFloors[r1]); r1++; }
                Vector2 ra = Vector2.Lerp(a, c, (float)r0 / nf), rc = Vector2.Lerp(a, c, (float)r1 / nf);
                float rTop = Mathf.Min(rf + ShopFloorH, y1);
                // the plinth: stone from the wall's foot to the run's floor (underground where the walk is at its floor)
                FloorPlinth(tm, ra, rc, Mathf.Min(y0, rf - BuildingSink), rf, outward);
                if (rTop > rf + 0.05f)
                {
                    if (bays) EmitBaysRange(tm, a, c, nf, r0, r1, rf, rTop, outward, baysSeed);
                    else EmitPanelsU(tm, Slot.Shops, ra, rc, rf, rTop, outward, r0 * 0.25f, r1 * 0.25f, 0f, 1f);
                }
                // the wall over a lower run, to the band's line
                if (bandTop > rTop + 0.02f) EmitFacadeQuad(tm, wallSlot, ra, rc, rTop, bandTop, outward);
                EmitStorefront(tm, ra, rc, rf, rTop, y1, outward);
                for (int i = r0; i < r1; i++) AuditFloor(bays ? FloorKindShopsCov : floorAuditShopKind, a, c, outward, (float)i / nf, (float)(i + 1) / nf, rf, Mathf.Min(y0, rf - BuildingSink));
                r0 = r1;
            }
            if (y1 > bandTop + 0.2f) EmitFacadeQuad(tm, wallSlot, a, c, bandTop, y1, outward);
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
                lo = Mathf.Min(lo, FrontGround(map, p.x, p.y));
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

        /// <summary>A stone plinth (column 7's stone under the building's tint: the facade bucket, no draw) from y0 to y1.</summary>
        static void FloorPlinth(TileMeshes tm, Vector2 a, Vector2 c, float y0, float y1, Vector2 outward)
        {
            if (y1 - y0 < 0.02f) return;
            float len = Vector2.Distance(a, c);
            if (len < 0.05f) return;
            var keep = Bucket.Tint; bool keepOn = Bucket.FacOn;
            PartsTint(StoneGrey * 0.82f, false);
            buckets[(int)Slot.FacadeGlass].Wall(L(a, 0f, tm), L(c, 0f, tm), y0, y1, outward, 0f, len * 0.5f, PartV(y0), PartV(y1));
            Bucket.Tint = keep; Bucket.FacOn = keepOn;
        }

        /// <summary><see cref="EmitPanels"/> with its U range given (a run of the lettered atlas' fronts).</summary>
        static void EmitPanelsU(TileMeshes tm, Slot slot, Vector2 a, Vector2 c, float y0, float y1, Vector2 outward,
                                float u0, float u1, float v0, float v1)
        {
            var bk = buckets[(int)slot];
            int nx = PanelCount(Vector2.Distance(a, c));
            int ny = PanelCount(y1 - y0);
            for (int j = 0; j < ny; j++)
            {
                float t0 = (float)j / ny, t1 = (float)(j + 1) / ny;
                float ya = Mathf.Lerp(y0, y1, t0), yb = Mathf.Lerp(y0, y1, t1);
                for (int i = 0; i < nx; i++)
                {
                    float s0 = (float)i / nx, s1 = (float)(i + 1) / nx;
                    Vector2 pa = Vector2.Lerp(a, c, s0), pc = Vector2.Lerp(a, c, s1);
                    bk.Wall(L(pa, 0f, tm), L(pc, 0f, tm), ya, yb, outward,
                            Mathf.Lerp(u0, u1, s0), Mathf.Lerp(u0, u1, s1), Mathf.Lerp(v0, v1, t0), Mathf.Lerp(v0, v1, t1));
                    if (i == 0 && j == 0)
                    {
                        var nrm = bk.LastNormal();
                        if (Vector3.Dot(nrm, new Vector3(outward.x, 0f, outward.y)) < 0f) tm.wallFacingErrors++;
                    }
                }
            }
        }

        /// <summary><see cref="EmitBays"/> for bays i0..i1 of the wall's n (each its own look by its index, as there).</summary>
        static void EmitBaysRange(TileMeshes tm, Vector2 a, Vector2 c, int n, int i0, int i1, float y0, float y1, Vector2 outward, int seed)
        {
            var bk = buckets[(int)Slot.Shops];
            for (int i = i0; i < i1; i++)
            {
                Vector2 pa = Vector2.Lerp(a, c, (float)i / n), pc = Vector2.Lerp(a, c, (float)(i + 1) / n);
                uint h = (uint)(seed * 73856093) ^ (uint)(i * 19349663);
                h ^= h >> 13; h *= 0x5bd1e995; h ^= h >> 15;
                if ((h & 3) != 0) bk.Wall(L(pa, 0f, tm), L(pc, 0f, tm), y0, y1, outward, 0.5f, 0.75f, 0f, 0.45f);
                else bk.Wall(L(pa, 0f, tm), L(pc, 0f, tm), y0, y1, outward, 0.25f, 0.5f, 0f, 1f);
            }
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
