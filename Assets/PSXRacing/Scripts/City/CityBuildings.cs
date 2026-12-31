using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.City
{
    /// <summary>
    /// Where the city's PROCEDURAL buildings stand, decided once at load from
    /// road frontage — plus which real footprints trade their extruded prism
    /// for one of the owner's skyscraper models. Deterministic by
    /// construction: every choice hashes off (edge index, slot index), so the
    /// same tile always builds the same street, on every device.
    ///
    /// Inside <see cref="CityMap.footprintBounds"/> (the 8 x 8 km core that
    /// OpenStreetMap has buildings for) the frontage pass stands down: the
    /// real buildings are the buildings, and CityMeshes extrudes them. Out
    /// here the shape of the city comes from three dials against distance-
    /// to-uptown: midrise to ~2.6 km, low suburbia thinning out toward the
    /// 485 belt — and CityMeshes.BuildHouses fills the blocks between the
    /// arterials with gabled boxes.
    /// </summary>
    public static class CityBuildings
    {
        public struct B
        {
            public Vector2 pos;     // footprint centre
            public float yaw;       // radians, facing the road
            public float w, d, h;   // metres
            public byte style;      // material slot selector (see CityMeshes)
            /// <summary>0 = procedural box (CityMeshes emits it).
            /// Anything else is a CityProps prefab kind — the mesh pass skips
            /// it and CityWorld instantiates the model instead.</summary>
            public byte kind;
            /// <summary>A pitched roof rather than a flat one: a house.</summary>
            public bool gable;
            /// <summary>Non-unit for a prefab fitted onto a real footprint —
            /// a pack tower stretched to the lot it stands on. Zero means one.</summary>
            public Vector3 scale;
            /// <summary>SMALL BUILDINGS 12: a pack tower its corrected height took away (CityMeshes.Feet.cs): no model stands here, but the lots,
            /// yards, lamps and signs keep reading its place, so the ground is the same with the correction and without.</summary>
            public bool gone;
        }

        public const float TileSize = 256f;

        static long TileKey(int tx, int tz) => ((long)tx << 24) ^ (tz & 0xFFFFFF);

        public static Dictionary<long, List<B>> Precompute(CityMap map)
        {
            var byTile = new Dictionary<long, List<B>>();
            var occupied = new HashSet<long>();      // 18 m occupancy cells
            var scratch = new HashSet<int>();
            int placed = 0;
            // LOW-RISE CLASSES (CityMeshes.LowRise.cs): the real buildings' classes and heights, before anything reads them
            CityMeshes.LowRiseApply(map);
            CityMeshes.FeetApply(map);   // SMALL BUILDINGS 10 (letter f): the import's feet read as metres
            CityMeshes.FlatUseApply(map);   // SMALL BUILDINGS 14 (letter a): flats the export took for shops
            CityMeshes.KindsApply(map);   // SMALL BUILDINGS 17 (letter k): what the other "shops" are
            CityMeshes.FlatsApply(map);   // SMALL BUILDINGS 11: the complexes of flats
            CityMeshes.LgKnownApply(map);   // SMALL BUILDINGS 13 (letter l)
            CityMeshes.Sb3StripHeights(map);   // SMALL BUILDINGS 3 (PSX_CITY_SMALLBLDG3=s): a strip centre is one storey
            CityMeshes.DfApply(map);   // THE PARKING DECKS (PSX_CITY_DECKKIT): a mapped deck is no shop and no office
            LeftOut.Clear(); CityMeshes.Sb12BoxBegin();
            int frontRemoved = 0, frontLowered = 0, frontHomes = 0;

            // city fuel r1: the filling stations' lots claim their cells
            // before anything else stands (a restaurant, a store, a house)
            int stationCells = ClaimStations(map, occupied);
            // Restaurants first, so their lots claim occupancy before the
            // frontage loop fills the street with houses.
            int landmarks = PlaceLandmarks(map, byTile, occupied, scratch);
            int towers = SubstituteTowers(map, byTile);

            // THE HOUSES STAY (PSX_CITY_HOUSESTAY): the listed tiles take today's houses, their streets place none there
            CityHouses.StayFront(map, (b, left) =>
            {
                if (b.kind == 0) occupied.Add((((long)Mathf.FloorToInt(b.pos.x / 18f)) << 24) ^ (Mathf.FloorToInt(b.pos.y / 18f) & 0xFFFFFF)); else ClaimCells(occupied, b.pos, b.w, b.d);
                var into = left ? LeftOut : byTile; long key = TileKey(Mathf.FloorToInt(b.pos.x / TileSize), Mathf.FloorToInt(b.pos.y / TileSize));
                if (!into.TryGetValue(key, out var list)) into[key] = list = new List<B>(24); list.Add(b); if (!left) placed++;
            });

            foreach (var e in map.edges)
            {
                if (e.link) continue;                       // no frontage on a ramp
                if (e.cls >= 5) continue;                   // or on a freeway mainline
                if (e.cls == 4 && e.oneway) continue;       // or an expressway carriageway
                if (e.length < 30f) continue;

                for (int side = -1; side <= 1; side += 2)
                {
                    float at = 14f + Hash01(e.index, side + 7, 1) * 12f;
                    int slot = 0;
                    while (at < e.length - 14f)
                    {
                        slot++;
                        var p = e.PointAt(at);
                        float distUp = Vector2.Distance(p, map.uptown);

                        float bw, bd, bh;
                        byte style;
                        Pick(e, distUp, e.index, slot * 2 + (side + 1) / 2,
                             out bw, out bd, out bh, out style, out float keepP, out bool gable);

                        // A slot can trade its procedural box for a real model:
                        // houses (and the odd trailer) own the outer suburbs,
                        // the pizzeria pack's mid-rises salt the shop streets.
                        byte kind = PickProp(e, distUp, e.index,
                            slot * 2 + (side + 1) / 2, ref bw, ref bd, ref bh);

                        // SMALL BUILDINGS 10 (PSX_CITY_SMALLBLDG3=h): a wide road is not a shopping street by its lanes. Of the
                        // suburbs' 200 km of four lanes and more 76 in 100 metres run past no commercial, retail or industrial land
                        // (E Woodlawn, Sharon, Sardis, Park Road): brick ranches stand there, well back, not shop boxes.
                        bool sb10Ranch = CityMeshes.SmallBldg3On && !gable && distUp >= 2600f && e.cls <= 3 && !CityProps.IsHome(kind) && Sb10Homes(map, e, at, side);
                        if (sb10Ranch)
                        {
                            float q1 = Hash01(e.index, slot * 2 + (side + 1) / 2, 21), q2 = Hash01(e.index, slot * 2 + (side + 1) / 2, 22), q3 = Hash01(e.index, slot * 2 + (side + 1) / 2, 23);
                            kind = 0; gable = true; bh = 4.3f + q3 * 1.0f; bw = 11.5f + q1 * 5.5f; bd = 7.8f + q2 * 2.4f; frontHomes++;
                        }

                        float step = bw + 6f + Hash01(e.index, slot, 3) * 10f;

                        if (Hash01(e.index, slot, 4) > keepP) { at += step; continue; }
                        if (e.ElevatedAt(at)) { at += step; continue; }

                        var tan = e.TangentAt(at);
                        var nrm = new Vector2(-tan.y, tan.x) * side;
                        float setback = e.HalfMax + 4f + bd * 0.5f
                                      + Hash01(e.index, slot, 5) * 5f;
                        // (SMALL BUILDINGS 10: a front yard: 13 to 18 m on the wide roads, 7 to 10.5 m on a house street, as measured from the air)
                        if (CityMeshes.SmallBldg3On && gable && kind == 0)
                            setback = e.HalfMax + bd * 0.5f + (sb10Ranch ? 13f + Hash01(e.index, slot, 5) * 5f : 7f + Hash01(e.index, slot, 5) * 3.5f);
                        var c = p + nrm * setback;

                        // The real buildings own the core.
                        if (map.footprintBounds.Contains(c) || CityHouses.StayTile(c)) { at += step; continue; }
                        // ...and, outside it, their own sites (coverage: a campus, a shopping centre's lot)
                        if (CityHouses.OnRealSite(map, c, Mathf.Max(bw, bd) * 0.6f + 4f)) { at += step; continue; }
                        // LOW-RISE CLASSES (PSX_CITY_LRFRONTAGE): never a block on a house street - none within
                        // 60 m of a mapped house - and one or two storeys out here
                        if (FrontageRuleOn && kind == 0 && !gable && distUp >= 900f)
                        {
                            if (HouseNear(map, c, HouseClearM)) { frontRemoved++; at += step; continue; }
                            if (bh > TwoStoreyM) { bh = 6.2f + Hash01(e.index, slot, 6) * 1.3f; frontLowered++; }
                        }

                        // never inside another road's corridor
                        scratch.Clear();
                        float r = CityElevation.MaxCorridorHalf + bw * 0.5f + 4f;
                        map.EdgeSegsInRect(new Vector2(c.x - r, c.y - r), new Vector2(c.x + r, c.y + r), scratch);
                        bool blocked = false;
                        foreach (var packed in scratch)
                        {
                            int oi = packed >> 12, si = packed & 0xFFF;
                            var o = map.edges[oi];
                            Vector2 a = o.pts[si], dseg = o.pts[si + 1] - a;
                            float L2 = dseg.sqrMagnitude;
                            float t = L2 > 1e-8f ? Mathf.Clamp01(Vector2.Dot(c - a, dseg) / L2) : 0f;
                            float dd = Vector2.Distance(c, a + dseg * t);
                            float need = o.HalfMax + 3.5f + Mathf.Max(bw, bd) * 0.55f;
                            if (dd < need) { blocked = true; break; }
                        }
                        if (blocked) { at += step; continue; }

                        // not in the water
                        scratch.Clear();
                        map.WaterSegsInRect(new Vector2(c.x - 18f, c.y - 18f), new Vector2(c.x + 18f, c.y + 18f), scratch);
                        if (scratch.Count > 0) { at += step; continue; }
                        // nor in a ravine's carved channel, nor out in a lake (WP-04b)
                        if (map.NearRavine(c, CityMeshes.RavineClearM) || map.InLake(c)) { at += step; continue; }

                        // one building per 18 m occupancy cell; a real model
                        // claims every cell under its lot
                        if (kind == 0)
                        {
                            long occ = (((long)Mathf.FloorToInt(c.x / 18f)) << 24) ^ (Mathf.FloorToInt(c.y / 18f) & 0xFFFFFF);
                            if (!occupied.Add(occ)) { at += step; continue; }
                        }
                        else if (!ClaimCells(occupied, c, bw, bd)) { at += step; continue; }

                        var b = new B
                        {
                            pos = c,
                            yaw = Mathf.Atan2(-nrm.x, -nrm.y),   // face back toward the road
                            w = bw, d = bd, h = bh, style = style, kind = kind, gable = gable && kind == 0,
                        };
                        int tx = Mathf.FloorToInt(c.x / TileSize), tz = Mathf.FloorToInt(c.y / TileSize);
                        long key = TileKey(tx, tz);
                        FrontageLog?.Add(string.Format(System.Globalization.CultureInfo.InvariantCulture, "{0:0.0}\t{1:0.0}\t{2:0.0}\t{3:0.0}\t{4:0.000}\t{5:0.0}\t{6}\t{7}\t{8}\t{9}\t{10}", c.x, c.y, bw, bd, b.yaw, bh, style, kind, b.gable ? 1 : 0, e.cls, e.name));
                        // SMALL BUILDINGS 12 (letter s): a made-up shop on a real store's car park
                        if (!b.gable && !CityProps.IsHome(kind) && CityMeshes.Sb12BoxOut(map, c, nrm, bw, bd))
                        {
                            if (!LeftOut.TryGetValue(key, out var gone)) LeftOut[key] = gone = new List<B>(4);
                            gone.Add(b); CityHouses.StayLog?.Add((b, true)); at += step; continue;
                        }
                        if (!byTile.TryGetValue(key, out var list)) byTile[key] = list = new List<B>(24);
                        list.Add(b); CityHouses.StayLog?.Add((b, false));
                        placed++;

                        at += step;
                    }
                }
            }
            FrontageReport = $"frontage boxes: {placed} placed;{CityMeshes.Sb12BoxReport} low-rise rule (PSX_CITY_LRFRONTAGE {(FrontageRuleOn ? "on" : "off")}): {frontRemoved} removed within {HouseClearM:0} m of a mapped house, {frontLowered} lowered to two storeys";
            Debug.Log($"[City] buildings placed: {placed} (+{landmarks} restaurants, {towers} pack towers on real lots, {map.footprints.Length} footprints; {map.stations.Length} filling stations claimed {stationCells} cells); {FrontageReport}");
            return byTile;
        }

        /// <summary>SMALL BUILDINGS 10: is this side of the road homes' land? No commercial, retail or industrial parcel 12 or 30 m behind the pavement.</summary>
        static bool Sb10Homes(CityMap map, CityMap.Edge e, float at, int side)
        {
            var t = e.TangentAt(at); var n = new Vector2(-t.y, t.x) * side; var p = e.PointAt(at);
            return CityMeshes.ParcelKindForTools(map, p + n * (e.HalfMax + 12f), out _) == 0 && CityMeshes.ParcelKindForTools(map, p + n * (e.HalfMax + 30f), out _) == 0;
        }

        /// <summary>PSX_CITY_LRFRONTAGE=0: the frontage boxes as they were (a 3-storey block among ranches).</summary>
        public static bool FrontageRuleOn = System.Environment.GetEnvironmentVariable("PSX_CITY_LRFRONTAGE") != "0";
        public static string FrontageReport = "";
        /// <summary>Not null: Precompute writes one line per generated building into it (Editor/BldgSimDump.cs).</summary>
        public static List<string> FrontageLog;
        /// <summary>SMALL BUILDINGS 12: the generated shop boxes that stood on a real car park (CityMeshes.Sb12BoxOut), by tile: not drawn, their places kept.</summary>
        public static readonly Dictionary<long, List<B>> LeftOut = new Dictionary<long, List<B>>();
        const float HouseClearM = 60f, TwoStoreyM = 7.6f;

        /// <summary>A mapped house (OSM: a style-3 or gabled footprint) within <paramref name="r"/> m of p.</summary>
        static bool HouseNear(CityMap map, Vector2 p, float r)
        {
            int x0 = Mathf.FloorToInt((p.x - r - 40f) / CityMap.FootCell), x1 = Mathf.FloorToInt((p.x + r + 40f) / CityMap.FootCell);
            int z0 = Mathf.FloorToInt((p.y - r - 40f) / CityMap.FootCell), z1 = Mathf.FloorToInt((p.y + r + 40f) / CityMap.FootCell);
            for (int tz = z0; tz <= z1; tz++)
                for (int tx = x0; tx <= x1; tx++)
                {
                    var list = map.FootprintsInTile(tx, tz);
                    if (list == null) continue;
                    foreach (int fi in list)
                    {
                        var f = map.footprints[fi];
                        if (!f.GroundHouse && !f.gable) continue;   // (SMALL BUILDINGS 12: a corrected height moves no box, so no ground)
                        float reach = r + Mathf.Max(f.hu, f.hv);
                        if ((f.centre - p).sqrMagnitude < reach * reach) return true;
                    }
                }
            return false;
        }

        /// <summary>
        /// The owner's skyscraper pack, stood on the real lots that fit it.
        ///
        /// Uptown was all pack towers before the footprints arrived; now a
        /// square-ish footprint between 20 and 70 m across and 30 to 130 m
        /// tall has a fair chance of wearing the nearest model, scaled onto
        /// the lot (never more than 40% either way — a tower stretched past
        /// that reads as a stretched tower). The rest stay extruded prisms,
        /// which is what a downtown looks like: a few detailed landmarks in a
        /// crowd of plainer slabs. Deterministic per footprint index.
        /// </summary>
        static int SubstituteTowers(CityMap map, Dictionary<long, List<B>> byTile)
        {
            int n = 0;
            for (int i = 0; i < map.footprints.Length; i++)
            {
                var f = map.footprints[i];
                // Uptown B2: never a building drawn by its OSM parts, one of
                // them, or a named landmark (lib/parts.mjs's table)
                if (f.noSwap || f.hidden || f.part) continue;
                if (CityDecks.ForFootprint(i) != null) continue;   // a listed parking deck is drawn as one
                // (a height that was feet: no pack tower any more, but the ground stays as it was laid for one: CityMap.Footprint.propGround)
                float fh = f.feetH0 > 0f ? f.feetH0 : f.h;
                if ((f.wasStyle == 255 ? f.style : f.wasStyle) > 1 || f.gable) continue;
                // skyline tops (2026-10-16; owner: "City should reflect actual
                // Charlotte buildings"): a tower of 40 m and more stays its
                // own OSM massing with the rooftop kit, never a pack model
                if (fh < 30f || fh >= CityMeshes.RoofKitMinH) continue;
                float wide = f.hv * 2f, deep = f.hu * 2f;
                if (wide < 20f || deep > 72f || deep / wide > 1.35f) continue;
                if (Hash01(i, 0, 31) > 0.55f) continue;

                byte best = 0; float bestErr = float.MaxValue; Vector3 bestScale = Vector3.one;
                for (int k = 0; k < CityProps.TowerCount; k++)
                {
                    var def = CityProps.Defs[(byte)(CityProps.Tower0 + k)];
                    float sx = wide / def.w, sz = deep / def.d, sy = fh / def.h;
                    if (sx < 0.72f || sx > 1.4f || sz < 0.72f || sz > 1.4f || sy < 0.72f || sy > 1.4f) continue;
                    float err = Mathf.Abs(Mathf.Log(sx)) + Mathf.Abs(Mathf.Log(sz)) + Mathf.Abs(Mathf.Log(sy)) * 1.5f;
                    if (err < bestErr) { bestErr = err; best = (byte)(CityProps.Tower0 + k); bestScale = new Vector3(sx, sy, sz); }
                }
                if (best == 0) continue;
                bool gone = f.feetH0 > 0f || f.deck > 0;   // (a parking deck is never an office tower's model, its ground stays: CityMeshes.DfApply)
                if (gone) f.propGround = best; else f.propKind = best;
                var b = new B
                {
                    pos = f.centre,
                    yaw = Mathf.Atan2(f.u.x, f.u.y),
                    w = wide, d = deep, h = f.h, style = 0, kind = best, scale = bestScale, gone = gone,
                };
                int tx = Mathf.FloorToInt(f.centre.x / TileSize), tz = Mathf.FloorToInt(f.centre.y / TileSize);
                long key = TileKey(tx, tz);
                if (!byTile.TryGetValue(key, out var list)) byTile[key] = list = new List<B>(24);
                list.Add(b);
                if (!gone) n++;
            }
            return n;
        }

        /// <summary>
        /// A real model in a slot the procedural pass was about to fill. The
        /// footprint is swapped for the prefab's so every test downstream — the
        /// corridor check, the water check, the occupancy grid — measures the
        /// actual lot.
        /// </summary>
        static byte PickProp(CityMap.Edge e, float distUp, int a, int b,
                             ref float w, ref float d, ref float h)
        {
            byte kind = 0;
            if (distUp > 2600f && e.lanes < 4)
            {
                // the suburbs: half the frontage becomes real houses, and past
                // 5 km the odd lot is a trailer instead
                float r = Hash01(a, b, 15);
                if (distUp > 5000f && r < 0.15f)
                    kind = (byte)(CityProps.Trailer0 + (int)(Hash01(a, b, 17) * 2.999f));
                else if (r < 0.62f)
                    kind = CityProps.House;
            }
            else if (distUp > 900f && distUp < 2600f && e.lanes >= 4)
            {
                // shop streets in the midrise band: the pizzeria pack's blocks
                if (Hash01(a, b, 18) < 0.30f)
                    kind = (byte)(CityProps.Block0 + (int)(Hash01(a, b, 19) * 7.999f));
            }
            if (kind != 0 && CityProps.Defs.TryGetValue(kind, out var def))
            {
                w = def.w; d = def.d; h = def.h;
                return kind;
            }
            return 0;
        }

        /// <summary>City fuel r1: every 18 m occupancy cell a filling station's
        /// lot, driveways or aisle touch (sampled every 4 m along and across
        /// each, so a turned lot claims its own cells, not its box's).</summary>
        static int ClaimStations(CityMap map, HashSet<long> occupied)
        {
            int n = 0;
            foreach (var st in map.stations)
                foreach (var o in st.claims)
                {
                    var b = new Vector2(-o.a.y, o.a.x);
                    int na = Mathf.Max(1, Mathf.CeilToInt(2f * o.ha / 4f)), nb = Mathf.Max(1, Mathf.CeilToInt(2f * o.hb / 4f));
                    for (int j = 0; j <= nb; j++)
                        for (int i = 0; i <= na; i++)
                        {
                            var p = o.c + o.a * (-o.ha + 2f * o.ha * i / na) + b * (-o.hb + 2f * o.hb * j / nb);
                            if (occupied.Add(((long)Mathf.FloorToInt(p.x / 18f) << 24) ^ (Mathf.FloorToInt(p.y / 18f) & 0xFFFFFF))) n++;
                        }
                }
            return n;
        }

        /// <summary>Claim every 18 m occupancy cell under a w×d lot centred at
        /// c. All-or-nothing: on any collision nothing is claimed and the slot
        /// is skipped, so a model never interpenetrates a neighbour.</summary>
        static bool ClaimCells(HashSet<long> occupied, Vector2 c, float w, float d)
        {
            float half = Mathf.Max(w, d) * 0.5f;
            int x0 = Mathf.FloorToInt((c.x - half) / 18f), x1 = Mathf.FloorToInt((c.x + half) / 18f);
            int y0 = Mathf.FloorToInt((c.y - half) / 18f), y1 = Mathf.FloorToInt((c.y + half) / 18f);
            for (int y = y0; y <= y1; y++)
                for (int x = x0; x <= x1; x++)
                    if (occupied.Contains(((long)x << 24) ^ (y & 0xFFFFFF))) return false;
            for (int y = y0; y <= y1; y++)
                for (int x = x0; x <= x1; x++)
                    occupied.Add(((long)x << 24) ^ (y & 0xFFFFFF));
            return true;
        }

        /// <summary>
        /// The restaurants: a handful of drive-thrus and pizzerias on big
        /// surface streets around the belt, spaced out like a real chain map.
        /// Deterministic — the edge list is stable and every choice hashes off
        /// the edge index — so every player's Charlotte has the same food.
        /// </summary>
        static int PlaceLandmarks(CityMap map, Dictionary<long, List<B>> byTile,
                                  HashSet<long> occupied, HashSet<int> scratch)
        {
            var sites = new List<Vector2>();
            byte next = CityProps.Burger;
            const int Want = 10;

            foreach (var e in map.edges)
            {
                if (sites.Count >= Want) break;
                if (e.link || e.cls >= 4 || e.lanes < 4 || e.length < 90f) continue;

                float at = e.length * (0.35f + Hash01(e.index, 1, 22) * 0.3f);
                var p = e.PointAt(at);
                float distUp = Vector2.Distance(p, map.uptown);
                if (distUp < 1200f || distUp > 9500f) continue;
                if (Hash01(e.index, 0, 21) > 0.35f) continue;
                if (e.ElevatedAt(at)) continue;

                bool near = false;
                foreach (var s in sites)
                    if (Vector2.Distance(s, p) < 1500f) { near = true; break; }
                if (near) continue;

                var def = CityProps.Defs[next];
                int side = Hash01(e.index, 2, 23) < 0.5f ? -1 : 1;
                var tan = e.TangentAt(at);
                var nrm = new Vector2(-tan.y, tan.x) * side;
                float setback = e.HalfMax + 6f + def.d * 0.5f;
                var c = p + nrm * setback;

                // a real building already on the lot wins (and a filling station's forecourt)
                if (map.AnyFootprintNear(c, Mathf.Max(def.w, def.d) * 0.6f + 4f)) continue;
                if (CityStations.Near(map, c, Mathf.Max(def.w, def.d) * 0.6f + 4f)) continue;

                // same corridor test the frontage loop applies, on the real lot
                scratch.Clear();
                float r = CityElevation.MaxCorridorHalf + def.w * 0.5f + 4f;
                map.EdgeSegsInRect(new Vector2(c.x - r, c.y - r), new Vector2(c.x + r, c.y + r), scratch);
                bool blocked = false;
                foreach (var packed in scratch)
                {
                    int oi = packed >> 12, si = packed & 0xFFF;
                    var o = map.edges[oi];
                    Vector2 a2 = o.pts[si], dseg = o.pts[si + 1] - a2;
                    float L2 = dseg.sqrMagnitude;
                    float t = L2 > 1e-8f ? Mathf.Clamp01(Vector2.Dot(c - a2, dseg) / L2) : 0f;
                    float dd = Vector2.Distance(c, a2 + dseg * t);
                    float need = o.HalfMax + 3.5f + Mathf.Max(def.w, def.d) * 0.55f;
                    if (dd < need && o != e) { blocked = true; break; }
                    // its own street only has to clear the lot's near edge
                    if (o == e && dd < o.HalfMax + 2f + def.d * 0.45f) { blocked = true; break; }
                }
                if (blocked) continue;

                scratch.Clear();
                map.WaterSegsInRect(new Vector2(c.x - 24f, c.y - 24f), new Vector2(c.x + 24f, c.y + 24f), scratch);
                if (scratch.Count > 0) continue;
                if (map.NearRavine(c, CityMeshes.RavineClearM + Mathf.Max(def.w, def.d) * 0.5f) || map.InLake(c)) continue;

                if (!ClaimCells(occupied, c, def.w, def.d)) continue;

                var b = new B
                {
                    pos = c,
                    yaw = Mathf.Atan2(-nrm.x, -nrm.y),
                    w = def.w, d = def.d, h = def.h, style = 3, kind = next,
                };
                int tx = Mathf.FloorToInt(c.x / TileSize), tz = Mathf.FloorToInt(c.y / TileSize);
                long key = TileKey(tx, tz);
                if (!byTile.TryGetValue(key, out var list)) byTile[key] = list = new List<B>(24);
                list.Add(b);
                sites.Add(p);
                next = next == CityProps.Burger ? CityProps.Pizzeria : CityProps.Burger;
            }
            return sites.Count;
        }

        static void Pick(CityMap.Edge e, float distUp, int a, int b,
            out float w, out float d, out float h, out byte style, out float keepP, out bool gable)
        {
            float r1 = Hash01(a, b, 11), r2 = Hash01(a, b, 12), r3 = Hash01(a, b, 13);
            gable = false;
            if (distUp < 900f)
            {
                // uptown: towers, denser on bigger streets
                w = 16f + r1 * 14f; d = 14f + r2 * 12f;
                float t = r3 * r3;                     // most towers modest, a few tall
                h = 22f + t * 95f;
                style = (byte)(r1 < 0.55f ? 0 : 1);    // glass / mid facade
                keepP = 0.92f;
            }
            else if (distUp < 2600f)
            {
                w = 12f + r1 * 12f; d = 10f + r2 * 8f;
                h = 7f + r3 * r3 * 22f;
                style = (byte)(r2 < 0.5f ? 1 : 2);     // mid / brick
                keepP = 0.8f;
            }
            else
            {
                // the suburbs: a low box on a big road is a shop; on a small
                // one it is a house with a roof
                w = 9f + r1 * 9f; d = 7f + r2 * 6f;
                h = 3.6f + r3 * 4.5f;
                style = (byte)(r1 < 0.25f ? 2 : 3);    // brick / shop-street low
                keepP = Mathf.Clamp01(1.25f - distUp / 9000f) * (e.lanes >= 4 ? 0.75f : 0.55f);
                if (e.lanes < 4) { gable = true; h = 4.4f + r3 * 1.6f; w = 9f + r1 * 5f; d = 7.5f + r2 * 3f; }
            }
            // ground-floor retail takes over on big surface streets in the core
            if (distUp < 1800f && e.lanes >= 4 && h < 26f && Hash01(a, b, 14) < 0.5f)
                style = 3;
        }

        /// <summary>
        /// Ground height a prefab lot should SEAT at: the highest point of the
        /// DRAWN ground under its footprint. A model cannot stretch its walls
        /// into a bank the way the procedural boxes do; the high point wins and
        /// the baked foundation skirt covers whatever the low side exposes.
        /// </summary>
        public static float SeatY(CityMap map, Vector2 pos, float w, float d, float yaw) => SeatY(map, pos, w, d, yaw, out _);

        /// <summary>
        /// <see cref="SeatY(CityMap, Vector2, float, float, float)"/>, and the
        /// LOWEST point of the drawn ground under the lot in
        /// <paramref name="low"/> (how far the skirt must reach).
        ///
        /// Read off the ground LATTICE (CityMeshes.LatticeAt: the triangles the
        /// tile draws, 8 m cells), not off GroundY at five points. GroundY is
        /// the continuous field the lattice samples at its corners, so between
        /// corners it bulges above and dips below the drawn ground (R1's 3DEP
        /// terrain, WP-14's grading beside a road corridor), and a house
        /// seated on a bulge the lattice never drew stood on air. The drawn surface is
        /// piecewise planar, so its extremes over the lot are at the lot's
        /// corners and edge crossings or at a lattice corner inside it: the
        /// corners, the edge midpoints, the centre, and every lattice corner
        /// inside the footprint are sampled.
        /// </summary>
        public static float SeatY(CityMap map, Vector2 pos, float w, float d, float yaw, out float low)
        {
            float cy = Mathf.Cos(yaw), sy = Mathf.Sin(yaw);
            Vector2 fwd = new Vector2(sy, cy);
            Vector2 rgt = new Vector2(cy, -sy);
            float hi = float.MinValue; low = float.MaxValue;
            for (int iz = -1; iz <= 1; iz++)
                for (int ix = -1; ix <= 1; ix++)
                {
                    var c = pos + rgt * (w * 0.5f * ix) + fwd * (d * 0.5f * iz);
                    float g = CityMeshes.LatticeAt(map, c.x, c.y);
                    if (g > hi) hi = g;
                    if (g < low) low = g;
                }
            // every lattice corner inside the lot
            float cell = CityMeshes.TileSize / CityMeshes.GroundRes;
            float r = 0.5f * Mathf.Sqrt(w * w + d * d);
            int x0 = Mathf.CeilToInt((pos.x - r) / cell), x1 = Mathf.FloorToInt((pos.x + r) / cell);
            int z0 = Mathf.CeilToInt((pos.y - r) / cell), z1 = Mathf.FloorToInt((pos.y + r) / cell);
            for (int z = z0; z <= z1; z++)
                for (int x = x0; x <= x1; x++)
                {
                    var q = new Vector2(x * cell, z * cell) - pos;
                    if (Mathf.Abs(Vector2.Dot(q, rgt)) > w * 0.5f || Mathf.Abs(Vector2.Dot(q, fwd)) > d * 0.5f) continue;
                    float g = CityMeshes.LatticeAt(map, x * cell, z * cell);
                    if (g > hi) hi = g;
                    if (g < low) low = g;
                }
            return hi;
        }

        /// <summary>
        /// Where a prop lot is seated, the one rule CityWorld stands it by and
        /// the house audit measures it by: <paramref name="seat"/> the ground
        /// height its pivot sits <see cref="CityProps.Def.sink"/> under, and
        /// the lowest drawn ground under it. False where the ground falls
        /// further than the foundation skirt reaches (the lot is left empty).
        /// </summary>
        public static bool PropSeat(CityMap map, B b, CityProps.Def def, out float seat, out float low)
        {
            float hi = SeatY(map, b.pos, b.w, b.d, b.yaw, out low);
            // leftover item 6: a home stands on its own graded pad, sitting
            // into its high corner by as much as its own plinth stands over
            // the pivot there (the house's 0.59 m course stays over the
            // grass) and a little more where a neighbour's pad rises behind
            // it, so its low side shows that much less foundation
            seat = CityHouses.PadsOn && CityProps.IsHome(b.kind)
                 ? CityHouses.PropSeatOn(map, b.pos, low, hi, CityHouses.SeatBuryM(def)) : hi;
            return hi - low <= CityProps.MaxFallM(def);
        }

        /// <summary>The seat the city used before 2026-09-30 (the highest
        /// GroundY of the centre and four corners), for the before/after
        /// probe (CitySignalShots) only.</summary>
        public static float SeatYGroundField(CityMap map, Vector2 pos, float w, float d, float yaw)
        {
            float cy = Mathf.Cos(yaw), sy = Mathf.Sin(yaw);
            Vector2 hw = new Vector2(cy, -sy) * (w * 0.5f);
            Vector2 hd = new Vector2(sy, cy) * (d * 0.5f);
            float g = CityElevation.GroundY(map, pos.x, pos.y);
            foreach (var c in new[] { pos + hw + hd, pos - hw + hd, pos - hw - hd, pos + hw - hd })
                g = Mathf.Max(g, CityElevation.GroundY(map, c.x, c.y));
            return g;
        }

        static float Hash01(int x, int y, int salt)
        {
            unchecked
            {
                uint h = (uint)(x * 374761393 + y * 668265263 + salt * 2246822519) + 1442695041u;
                h = (h ^ (h >> 13)) * 1274126177u;
                h ^= h >> 16;
                return (h & 0xFFFFFF) / 16777215f;
            }
        }
    }
}
