using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.City
{
    /// <summary>
    /// HOUSES ROUND 2 (2026-11-11, the owner's top priority: "replacing these
    /// very unrealistic generic textures with windows going through roofs").
    /// Round 1 (CityMeshes.HouseWalls.cs) laid the windows out; this gives
    /// every house a pitched roof and the residential blocks their units.
    ///
    /// 1. PSX_CITY_HOUSEROOFS (on): NO FLAT-ROOFED HOUSE. A house polygon the
    ///    exporter did not gable (over 10 corners: 1,074 of them) was drawn
    ///    with a flat roof (EarcutInto); a low residential block of any plan
    ///    too. Now the plan is split into rectangles on its own two axes (its
    ///    corners' coordinates are the grid, so a rectangle's sides are its
    ///    walls), the biggest rectangles first, overlapping where the arms of an
    ///    L or a T cross; each rectangle takes a roof along its long axis -
    ///    a gable or a hip at an outside end, and at an end inside the plan its
    ///    ridge runs on into the other roof (a cross gable). A flat ceiling at
    ///    the eave under it closes what the rectangles miss. The gabled boxes
    ///    take a hip by era and hash (the brick ranches of the 1950s-60s about
    ///    half, the streetcar suburbs a quarter).
    /// 2. PSX_CITY_HOUSEUNITS (on): a residential block drawn in siding (the
    ///    owner's N Graham St condos, OSM ways 589068963-969, and every block
    ///    like them) is a row of UNITS: each wall of 9 m or more divided into
    ///    units of about 6.5 m, a window pair a storey each; on the walls that
    ///    face the street every second unit steps forward 0.5 m (side returns
    ///    in siding) under its own front gable rising over the main eave (an
    ///    attic window in it), and every unit has its door and stoop. Half the
    ///    blocks (by hash) keep the brick ground storey, its windows the atlas
    ///    column's at their own size (two bays a unit), the band 2.9 m at most.
    /// Everything rides the existing buckets (FacadeHouse, FacadeGlass,
    /// RoofTiles, RoofFlat): no new slot, material or draw call.
    /// </summary>
    public static partial class CityMeshes
    {
        public static bool HouseRoofsOn = System.Environment.GetEnvironmentVariable("PSX_CITY_HOUSEROOFS") != "0";
        public static bool HouseUnitsOn = System.Environment.GetEnvironmentVariable("PSX_CITY_HOUSEUNITS") != "0";

        /// <summary>Counters for the audit / the cost line (reset by the caller).</summary>
        public static int HouseFlatLeft, HousePolyRoofs, HousePolyRects, HousePolyFallback, HouseHipRoofs, HouseUnitsLaid, HouseCrossGables;

        // ---- the era of the house being emitted (distance from Uptown) ----
        const int EraPrewar = 0, EraRanch = 1, EraModern = 2;
        static int houseEra = EraPrewar;

        /// <summary>Charlotte's house eras by distance from Uptown: the
        /// streetcar suburbs (Dilworth, Plaza Midwood, Elizabeth: under 3.8 km),
        /// the post-war brick ranches (Shamrock, Eastway, Sedgefield: to 8 km),
        /// the subdivisions after 1980 beyond.</summary>
        static int HouseEraOf(Vector2 c)
        {
            if (hwMap == null) return SmallBldg3On && proxyBuild && Sb12Polar(c, out float k0, out float b0) && Sb12Old(k0, b0) ? EraPrewar : EraModern;
            float d = Vector2.Distance(c, hwMap.uptown);
            if (SmallBldg3On && Sb12Polar(c, out float km, out float brg) && Sb12Old(km, brg)) return EraPrewar;   // SMALL BUILDINGS 12: the old districts by place
            return d < 3800f ? EraPrewar : d < 8000f ? EraRanch : EraModern;
        }

        /// <summary>Gable or hip for a house roof: hips on about a quarter of
        /// the old houses (foursquares), half the ranches, a third of the new.</summary>
        static bool HouseHipOf(Vector2 c, int era)
        {
            uint h = HouseHash(Mathf.RoundToInt(c.x * 2f), Mathf.RoundToInt(c.y * 2f), 41u);
            float share = era == EraPrewar ? 0.25f : era == EraRanch ? 0.55f : 0.33f;
            return (h & 0xFFFF) / 65536f < share;
        }

        // =====================================================================
        //  ONE ROOF ON A RECTANGLE
        // =====================================================================
        const int EndGable = 0, EndHip = 1, EndBuried = 2;

        /// <summary>A pitched roof over the rectangle centred <paramref name="c"/>,
        /// ridge along <paramref name="u"/> (half length <paramref name="hu"/>),
        /// half width <paramref name="hv"/>, rising from <paramref name="eave"/>
        /// at <paramref name="slope"/> (rise over run), overhanging the long
        /// walls <paramref name="over"/>. Each end (-u, +u): a GABLE (rake
        /// overhang, the gable triangle in plain siding on the wall line), a
        /// HIP, or BURIED (the ridge runs on <paramref name="extN"/> /
        /// <paramref name="extP"/> into another roof, no triangle).</summary>
        static void HouseRoofRect(TileMeshes tm, Vector2 c, Vector2 u, float hu, float hv, float eave, float slope, float over,
                                  int endN, int endP, float extN, float extP)
        {
            var roof = Sb2Roof;
            var sidingTint = Bucket.Tint;
            if (HouseRoofTintOn) Bucket.Tint = houseRoofTone;   // ROUND 3: the shingles' tone (alpha 255 marks a house roof)
            Vector2 v = new Vector2(-u.y, u.x);
            float R = eave + slope * hv, yE = eave - over * slope;
            float kS = Mathf.Sqrt(1f + slope * slope);
            // ridge ends (rN, rP: distance along u from c) and eave-line ends (aN, aP)
            float rN = RidgeEnd(endN, hu, hv, extN), rP = RidgeEnd(endP, hu, hv, extP);
            float aN = EaveEnd(endN, hu, over, extN), aP = EaveEnd(endP, hu, over, extP);
            float vE = (hv + over) * kS / RoofTileM;
            for (int side = -1; side <= 1; side += 2)
            {
                Vector2 q0 = c - u * rN, q1 = c + u * rP;
                Vector2 e1 = c + u * aP + v * ((hv + over) * side), e0 = c - u * aN + v * ((hv + over) * side);
                roof.Up(L(q0, R, tm), L(q1, R, tm), L(e1, yE, tm), L(e0, yE, tm),
                        new Vector2(-rN / RoofTileM, 0f), new Vector2(rP / RoofTileM, 0f), new Vector2(aP / RoofTileM, vE), new Vector2(-aN / RoofTileM, vE));
                // the soffit under the overhang along the long wall
                if (over > 0.01f && !houseNoSoffit)
                {
                    // (ROUND 3: not along a buried extension - it ran out past the far wall as a dark sliver)
                    float sN = endN == EndBuried ? hu : aN, sP = endP == EndBuried ? hu : aP;
                    Vector2 w0 = c - u * sN + v * (hv * side), w1 = c + u * sP + v * (hv * side);
                    Vector2 f0 = c - u * sN + v * ((hv + over) * side), f1 = c + u * sP + v * ((hv + over) * side);
                    HouseUnder(roof, tm, L(w0, eave, tm), L(w1, eave, tm), L(f1, yE, tm), L(f0, yE, tm));
                }
            }
            if (Sb2Here && !houseNoSoffit && rN + rP > 0.3f) Sb2RidgeCap(tm, c - u * rN, c + u * rP, R, v, slope);   // SMALL BUILDINGS 2
            for (int end = -1; end <= 1; end += 2)
            {
                int kind = end < 0 ? endN : endP;
                float rE = end < 0 ? rN : rP, aE = end < 0 ? aN : aP;
                Vector2 apex = c + u * (rE * end);
                if (kind == EndHip)
                {
                    // the hip's end: a triangle from the ridge's end down to the end's eave line
                    Vector2 eL = c + u * (aE * end) + v * (hv + over), eR = c + u * (aE * end) - v * (hv + over);
                    float run = Mathf.Max(aE - rE, 0.01f);
                    float vH = Mathf.Sqrt(run * run + (R - yE) * (R - yE)) / RoofTileM;
                    TriFace(roof, L(apex, R, tm), L(eL, yE, tm), L(eR, yE, tm),
                            new Vector2(0f, 0f), new Vector2((hv + over) / RoofTileM, vH), new Vector2(-(hv + over) / RoofTileM, vH), true);
                    if (over > 0.01f && !houseNoSoffit)
                    {
                        Vector2 w0 = c + u * (hu * end) + v * hv, w1 = c + u * (hu * end) - v * hv;
                        Vector2 o0 = c + u * ((hu + over) * end) + v * hv, o1 = c + u * ((hu + over) * end) - v * hv;
                        HouseUnder(roof, tm, L(w0, eave, tm), L(w1, eave, tm), L(o1, yE, tm), L(o0, yE, tm));
                    }
                }
                else if (kind == EndGable)
                {
                    // the rake soffits, then the gable triangle on the wall line
                    for (int side = -1; side <= 1 && !houseNoSoffit; side += 2)
                    {
                        Vector2 r0 = c + u * (hu * end), r1 = c + u * (aE * end);
                        Vector2 o0 = r0 + v * (hv * side), o1 = r1 + v * (hv * side);
                        HouseUnder(roof, tm, L(r0, R, tm), L(r1, R, tm), L(o1, eave, tm), L(o0, eave, tm));
                    }
                    Vector2 g0 = c + u * (hu * end) + v * hv, g1 = c + u * (hu * end) - v * hv;
                    var rt = Bucket.Tint; Bucket.Tint = sidingTint;
                    EmitGableTri(buckets[(int)Slot.FacadeHouse], tm, g0, c + u * (hu * end), g1, eave, R, u * end);
                    Bucket.Tint = rt;
                }
            }
            Bucket.Tint = sidingTint;
            // SMALL BUILDINGS 2: the roof's edge - fascia and gutter on each eave line (a downspout at one
            // end), a rake board up each gable's edges; a house a street comes within 45 m of
            if (Sb2Here && over > 0.01f && !houseNoSoffit && HouseNearStreet(c))
            {
                uint hs = HouseHash(Mathf.RoundToInt(c.x * 2f), Mathf.RoundToInt(c.y * 2f), 223u);
                for (int side = -1; side <= 1; side += 2)
                {
                    Vector2 e1 = c + u * aP + v * ((hv + over) * side), e0 = c - u * aN + v * ((hv + over) * side);
                    bool atN = ((hs >> (side + 1)) & 1u) == 0u;
                    // (the spout at an end that is not buried in another roof)
                    if (atN && endN == EndBuried) atN = false; else if (!atN && endP == EndBuried) atN = true;
                    bool spout = !(endN == EndBuried && endP == EndBuried);
                    Vector2 n2 = v * side;
                    if (atN) Sb2Eave(tm, e0, e1, yE, n2, spout, over, Mathf.Max(0f, aN - hu) + 0.12f);
                    else Sb2Eave(tm, e1, e0, yE, n2, spout, over, Mathf.Max(0f, aP - hu) + 0.12f);
                }
                for (int end = -1; end <= 1; end += 2)
                {
                    int kind = end < 0 ? endN : endP;
                    float rE = end < 0 ? rN : rP, aE = end < 0 ? aN : aP;
                    if (kind == EndHip)
                    {
                        Vector2 eL = c + u * (aE * end) + v * (hv + over), eR = c + u * (aE * end) - v * (hv + over);
                        Sb2Eave(tm, eL, eR, yE, u * end, false, over);
                    }
                    else if (kind == EndGable)
                    {
                        Vector2 apex = c + u * (rE * end);
                        for (int side = -1; side <= 1; side += 2)
                            Sb2Rake(tm, c + u * (aE * end) + v * ((hv + over) * side), yE, apex, R, u * end);
                    }
                }
            }
            // (BLDGCLT round 9: a house set further back had a roof as thin as paper over open air: the fascia's face alone)
            else if (Sb3Here && over > 0.01f && hwMap != null && hwMap.NearestRoadPoint(c, 95f, true, out _, out _, out _))
            {
                Bucket.Tint = Sb2White;
                void Fascia(Vector2 a, Vector2 b, float ya, float yb, Vector2 n) =>
                    Sb2Trim(tm, L(a, ya - 0.19f, tm), L(b, yb - 0.19f, tm), L(b, yb + 0.01f, tm), L(a, ya + 0.01f, tm), new Vector3(n.x, 0f, n.y));
                for (int side = -1; side <= 1; side += 2)
                    Fascia(c - u * aN + v * ((hv + over) * side), c + u * aP + v * ((hv + over) * side), yE, yE, v * side);
                for (int end = -1; end <= 1; end += 2)
                {
                    int kind = end < 0 ? endN : endP;
                    if (kind == EndBuried) continue;
                    Vector2 m = c + u * ((end < 0 ? aN : aP) * end), o = v * (hv + over);
                    if (kind == EndHip) { Fascia(m - o, m + o, yE, yE, u * end); continue; }
                    Fascia(m - o, m, yE, R, u * end); Fascia(m, m + o, R, yE, u * end);
                }
                Bucket.Tint = sidingTint;
            }
        }

        // ---- ROUND 3: roof tones by era (PSX_CITY_HOUSEROOFTINT) ----
        public static bool HouseRoofTintOn = System.Environment.GetEnvironmentVariable("PSX_CITY_HOUSEROOFTINT") != "0";
        static Color32 houseRoofTone = new Color32(128, 128, 128, 255);
        /// <summary>Shingle tones as multipliers of the grey shingle: charcoal, weathered grey, brown,
        /// near-black; green and red standing-seam metal on a few old houses.</summary>
        static readonly Vector3[] RoofTones =
        {
            new Vector3(0.60f, 0.60f, 0.63f), new Vector3(1.02f, 1.00f, 0.96f), new Vector3(0.95f, 0.74f, 0.56f),
            new Vector3(0.45f, 0.47f, 0.52f), new Vector3(0.55f, 0.85f, 0.62f), new Vector3(1.10f, 0.52f, 0.44f),
        };
        static void HouseRoofToneFor(Vector2 c, int era)
        {
            uint h = HouseHash(Mathf.RoundToInt(c.x * 2f), Mathf.RoundToInt(c.y * 2f), 61u);
            float r = (h & 0xFFFF) / 65536f;
            int i = era == EraPrewar && r < 0.07f ? 4 : era == EraPrewar && r < 0.13f ? 5 : (int)((h >> 16) % 4u);
            var k = RoofTones[i];
            houseRoofTone = new Color32(TintByte(k.x), TintByte(k.y), TintByte(k.z), 255);
        }

        static float RidgeEnd(int kind, float hu, float hv, float ext) =>
            kind == EndHip ? Mathf.Max(0f, hu - hv) : kind == EndBuried ? hu + ext : hu + RakeOverM;
        static float EaveEnd(int kind, float hu, float over, float ext) =>
            kind == EndHip ? hu + over : kind == EndBuried ? hu + ext : hu + RakeOverM;

        /// <summary>A triangle facing up (<paramref name="up"/>) or down, whatever its corners' order.</summary>
        static void TriFace(Bucket bk, Vector3 a, Vector3 b, Vector3 c, Vector2 ua, Vector2 ub, Vector2 uc, bool up)
        {
            float area = (b.x - a.x) * (c.z - a.z) - (c.x - a.x) * (b.z - a.z);
            // Bucket.Tri(a, b, c) emits (a, c, b): it faces up when (a, b, c) has a positive area (as Up)
            if ((area >= 0f) == up) bk.Tri(a, b, c, ua, ub, uc);
            else bk.Tri(a, c, b, ua, uc, ub);
        }

        // =====================================================================
        //  THE GABLED BOX (real house footprints, frontage gables, the fill)
        // =====================================================================
        /// <summary>EmitGableHouse's roof when PSX_CITY_HOUSEROOFS is on: a gable
        /// or a hip (by era and hash; a block of units always a gable) with the
        /// eaves round it.</summary>
        static void HouseBoxRoof(TileMeshes tm, Vector2 centre, Vector2 u, float hu, float hv, float eave, float ridge, float floor)
        {
            houseEra = HouseEraOf(centre);
            if (!houseUnitRow) HouseRoofToneFor(centre, houseEra);   // (a block's tone was set by HouseBlockBegin, its front gables use it)
            float slope = (ridge - eave) / Mathf.Max(hv, 0.5f);
            float ex = Mathf.Min(EaveOverM, 0.6f / Mathf.Max(slope, 0.3f));   // never more than 0.6 m drop (round 1)
            bool hip = houseUnitRow ? hv > 8f : sb12Mill ? sb12MillHip : HouseHipOf(centre, houseEra);
            int k = hip ? EndHip : EndGable;
            if (hip) HouseHipRoofs++;
            houseNoSoffit = HousePartsOn && !houseUnitRow && !HouseNearStreet(centre);   // ROUND 3 distance rule: no soffits on a house 45 m+ from any street
            HouseRoofRect(tm, centre, u, hu, hv, eave, slope, ex, k, k, 0f, 0f);
            houseNoSoffit = false;
            if (HousePartsOn && !houseUnitRow && !proxyBuild && hwMap != null && !float.IsNaN(floor))
                HouseBoxParts(tm, centre, u, hu, hv, eave, ridge, floor, hip, slope);
        }

        // =====================================================================
        //  HOUSE PARTS BY ERA (PSX_CITY_HOUSEPARTS)
        // =====================================================================
        public static bool HousePartsOn = System.Environment.GetEnvironmentVariable("PSX_CITY_HOUSEPARTS") != "0";
        public static int HousePorches, HouseChimneys;

        /// <summary>A gabled box's parts: a brick chimney through the roof (most
        /// old houses and ranches, a third of the new), and on the streetcar
        /// suburbs' houses a front porch - a deck on the floor, white posts, a
        /// shed roof under the eave, a step - on the wall that faces the street.
        /// A porch is entered in the tile's house boxes, so the trees keep
        /// their distance from it as from the house.</summary>
        static void HouseBoxParts(TileMeshes tm, Vector2 centre, Vector2 u, float hu, float hv, float eave, float ridge, float floor, bool hip, float slope)
        {
            uint h = HouseHash(Mathf.RoundToInt(centre.x * 2f), Mathf.RoundToInt(centre.y * 2f), 53u);
            Vector2 v = new Vector2(-u.y, u.x);
            // ---- the chimney ----
            float chShare = houseEra == EraModern ? 0.33f : 0.7f;
            if ((h & 0xFF) / 256f < chShare && hu > 2.5f && hv > 2f)
            {
                float endU = (((h >> 8) & 1u) == 0u ? 1f : -1f) * Mathf.Max(0f, hu - 1.3f);
                float sideV = (((h >> 9) & 1u) == 0u ? 1f : -1f) * hv * 0.3f;
                float cw = houseEra == EraRanch ? 1.1f : 0.75f, cd = 0.6f;
                // the roof's height under it (its lowest corner), the top over the ridge
                float lo = float.MaxValue;
                for (int a = -1; a <= 1; a += 2)
                    for (int b = -1; b <= 1; b += 2)
                    {
                        float uu = Mathf.Abs(endU + a * cw * 0.5f), vv = Mathf.Abs(sideV + b * cd * 0.5f);
                        float d = Mathf.Max(0f, hv - vv);
                        if (hip) d = Mathf.Min(d, Mathf.Max(0f, hu - uu));
                        lo = Mathf.Min(lo, eave + slope * d);
                    }
                Vector2 cc = centre + u * endU + v * sideV;
                HouseChimney(tm, cc, u, v, cw * 0.5f, cd * 0.5f, lo - 0.3f, ridge + 0.6f);
                HouseChimneys++;
            }
            // ROUND 3, the distance rule: a house no street comes within 45 m of (the eye is on the
            // streets) keeps its roof and chimney, not the small parts
            if (!hwMap.NearestRoadPoint(centre, 45f, true, out int ei, out float s, out _)) { HouseFarSkips++; return; }
            Vector2 toRoad = (Sb9To(centre, hwMap.edges[ei].PointAt(s)) - centre).normalized;
            float dU = Vector2.Dot(toRoad, u), dV = Vector2.Dot(toRoad, v);
            bool longFront = Mathf.Abs(dV) >= Mathf.Abs(dU);
            Sb4HouseExtras(tm, centre, u, v, hu, hv, eave, slope, hip, longFront, dU, dV);   // SMALL BUILDINGS 4: condenser, vents, dish
            if (sb12Mill) { if (longFront) Sb12MillGables(tm, centre, v * Mathf.Sign(dV), u, hu, hv, eave, ridge, slope, hip, false); else Sb12MillGables(tm, centre, u * Mathf.Sign(dU), v, hv, hu, eave, ridge, slope, hip, !hip); }   // SMALL BUILDINGS 12
            // ---- dormers: half the old houses tall enough for an attic, on the street-side slope ----
            if (houseEra == EraPrewar && !hip && ((h >> 14) & 1u) == 0u && hv >= 3.6f && hu >= 4f && slope >= 0.4f && eave - floor >= 3.4f)
            {
                float sd = longFront ? Mathf.Sign(dV) : (((h >> 15) & 1u) == 0u ? 1f : -1f);
                int nd = hu >= 6.5f ? 2 : 1;
                for (int k = 0; k < nd; k++)
                    HouseDormer(tm, centre, u, v, sd, nd == 1 ? 0f : (k == 0 ? -0.4f : 0.4f) * hu, hv, eave, slope);
            }
            // ---- the garage door: ranches (one car) and the new houses (two), at one end of the street wall ----
            if (Sb3Here) { if (sb5Gar) HouseGarageDoor(tm, centre + sb5GarN * hv, sb5GarN, u, hu, floor - sb10Rise, sb5GarW, 1f, (sb5GarA + sb5GarB) * 0.5f); }   // SMALL BUILDINGS 3, round 9: where Sb5GarageBegin put it
            else if (houseEra != EraPrewar && longFront && 2f * hu >= 10f && ((h >> 16) & 3u) != 0u)
                HouseGarageDoor(tm, centre + v * (Mathf.Sign(dV) * hv), v * Mathf.Sign(dV), u, hu, floor,
                                sb5Gar ? sb5GarW : houseEra == EraModern ? 4.9f : 2.7f, ((h >> 18) & 1u) == 0u ? 1f : -1f);
            // ---- the porch (the streetcar suburbs' houses) ----
            if (houseEra != EraPrewar || (((h >> 12) & 3u) == 0u && !sb12Mill)) return;   // three in four of the old houses
            Vector2 n, along; float W, off;
            if (longFront) { n = v * Mathf.Sign(dV); along = u; W = 2f * hu; off = hv; }
            else { n = u * Mathf.Sign(dU); along = v; W = 2f * hv; off = hu; }
            int porches = HousePorches;
            HousePorch(tm, centre + n * off, n, along, W, eave, floor, longFront || sb5GableDoor);   // (round 1's door is on the long wall)
            if (sb12Mill && HousePorches == porches) HousePorch(tm, centre + n * off, n, along, W, eave, floor, longFront || sb5GableDoor, 1.55f);   // (SMALL BUILDINGS 12: a shallower one by a near street)
            if (sb12Mill && HousePorches > porches) Sb12MillPorches++;
        }

        public static int HouseDormers, HouseGarages, HouseFarSkips, HouseShutterPairs;
        static bool houseNoSoffit;
        public static int HouseStepsWithheld;

        /// <summary>ROUND 3 (the drive audit: 14 collider hits in Wesley Heights court lanes):
        /// does a part reaching <paramref name="out_"/> m out from the wall point
        /// <paramref name="m"/> (facing <paramref name="n"/>, <paramref name="half"/> m either side)
        /// stay 1 m clear of every street's pavement (links too)? No map: yes.</summary>
        static bool HouseStepOffRoad(Vector2 m, Vector2 n, Vector2 along, float out_, float half)
        {
            if (hwMap == null) return true;
            for (int i = -1; i <= 1; i++)
                for (int j = 0; j <= 2; j++)
                {
                    Vector2 p = m + along * (half * i) + n * (out_ * j * 0.5f);
                    if (hwMap.NearestRoadPoint(p, 30f, false, out int ei, out _, out float d) && d < hwMap.edges[ei].width * 0.5f + 1.0f)
                    { HouseStepsWithheld++; return false; }
                }
            return true;
        }

        /// <summary>A gabled dormer on the main roof's <paramref name="side"/> slope at
        /// <paramref name="at"/> along the ridge: a front wall with a whole window, two
        /// cheek triangles down to the roof, its own small gable roof run back into the main one.</summary>
        static void HouseDormer(TileMeshes tm, Vector2 c, Vector2 u, Vector2 v, float side, float at, float hv, float eave, float slope)
        {
            const float hw = 0.95f, rise = 1.1f;
            float d = hv * 0.75f;                        // the front line, out from the ridge line
            float yF = eave + slope * (hv - d), e2 = yF + rise;
            float d2 = hv - (e2 - eave) / slope;         // where the main roof reaches the dormer's eave
            if (d2 < 0.4f || d - d2 < 0.6f) return;
            Vector2 n = v * side, mid = c + u * at + n * d;
            var bk = buckets[(int)Slot.FacadeHouse];
            Vector2 a = mid - u * hw, b = mid + u * hw;
            // front: plain siding, the window cell in it
            HousePlain(tm, a, b, yF - 0.15f, e2, n, 2f * hw / HouseRepU, true);
            Vector2 wm = mid + n * 0.03f;
            if (Sb2Here)
            {
                // SMALL BUILDINGS 2: the sash 3 cm out, a casing 6 cm out round it
                int cell = Sb2SashOf(c); var kt = Bucket.Tint; Bucket.Tint = Sb2White;
                Sb2Face(Sb2B, L(wm - u * 0.45f, yF + 0.15f, tm), L(wm + u * 0.45f, yF + 0.15f, tm), L(wm + u * 0.45f, e2 - 0.12f, tm), L(wm - u * 0.45f, e2 - 0.12f, tm), new Vector3(n.x, 0f, n.y),
                        new Vector2(Sb2CellU0(cell), Sb2CellV0), new Vector2(Sb2CellU1(cell), Sb2CellV0), new Vector2(Sb2CellU1(cell), Sb2CellV1), new Vector2(Sb2CellU0(cell), Sb2CellV1));
                Sb2Board(tm, mid - u * 0.55f, mid - u * 0.45f, yF + 0.05f, e2 - 0.04f, n, 0.06f, false, true);
                Sb2Board(tm, mid + u * 0.45f, mid + u * 0.55f, yF + 0.05f, e2 - 0.04f, n, 0.06f, false, true);
                Sb2Board(tm, mid - u * 0.45f, mid + u * 0.45f, yF + 0.05f, yF + 0.15f, n, 0.06f, true, true);
                Sb2Board(tm, mid - u * 0.45f, mid + u * 0.45f, e2 - 0.12f, e2 - 0.04f, n, 0.06f, true, true);
                Bucket.Tint = kt;
            }
            else
            bk.Wall(L(wm - u * 0.45f, 0f, tm), L(wm + u * 0.45f, 0f, tm), yF + 0.15f, e2 - 0.12f, n, HouseWinU0, HouseWinU1, HouseWinV0, HouseWinV1);
            HouseWinLaid++;
            // cheeks: (front, yF) (front, e2) (back, e2), both faces
            for (int k = -1; k <= 1; k += 2)
            {
                Vector2 f0 = mid + u * (hw * k), b0 = c + u * (at + hw * k) + n * d2;
                Vector3 p0 = L(f0, yF - 0.15f, tm), p1 = L(f0, e2, tm), p2 = L(b0, e2, tm);
                Vector2 t0 = new Vector2(0f, HousePlainV0), t1 = new Vector2(0f, HousePlainV0 + 0.45f), t2 = new Vector2((d - d2) / HouseRepU, HousePlainV0 + 0.45f);
                bk.Tri(p0, p1, p2, t0, t1, t2); bk.Tri(p0, p2, p1, t0, t2, t1);
            }
            HouseRoofRect(tm, c + u * at + n * ((d + d2) * 0.5f), n, (d - d2) * 0.5f, hw, e2, 0.7f, 0.15f, EndBuried, EndGable, 0.3f, 0f);
            HouseDormers++;
        }

        /// <summary>A garage door (the siding's plain rows, white: its laps read as the panels) on
        /// the wall through <paramref name="m"/> facing <paramref name="n"/>, at the
        /// <paramref name="end"/> end, its foot on the drawn ground.</summary>
        static void HouseGarageDoor(TileMeshes tm, Vector2 m, Vector2 n, Vector2 along, float hu, float floor, float gw, float end, float at = float.NaN)
        {
            Vector2 mid = m + along * (float.IsNaN(at) ? end * (hu - 0.6f - gw * 0.5f) : at) + n * 0.04f;
            Vector2 a = mid - along * (gw * 0.5f), c = mid + along * (gw * 0.5f);
            float foot = float.MaxValue;
            for (int k = 0; k <= 4; k++) { var p = Vector2.Lerp(a, c, k / 4f); foot = Mathf.Min(foot, LatticeY(hwMap, p.x, p.y)); }
            foot = Mathf.Max(foot, floor - 0.6f) - 0.05f;
            var keep = Bucket.Tint;
            if (Sb2Here) { Sb2GarageDoor(tm, a, c, foot, n, along); Bucket.Tint = keep; HouseGarages++; return; }   // SMALL BUILDINGS 2
            Bucket.Tint = new Color32(TintByte(1.15f), TintByte(1.13f), TintByte(1.08f), 0);
            var bk = buckets[(int)Slot.FacadeHouse];
            bk.Wall(L(a, 0f, tm), L(c, 0f, tm), foot, foot + 2.2f, n, 0f, gw / HouseRepU * 2f, HousePlainV0, HousePlainV0 + 0.45f);
            // its frame: a dark band round the head (a plain strip under a dark tint)
            Bucket.Tint = new Color32(TintByte(0.35f), TintByte(0.35f), TintByte(0.36f), 0);
            Vector2 a2 = a - along * 0.08f + n * 0.01f, c2 = c + along * 0.08f + n * 0.01f;
            bk.Wall(L(a2, 0f, tm), L(c2, 0f, tm), foot + 2.2f, foot + 2.32f, n, 0f, 0.1f, HousePlainV0, HousePlainV0 + 0.02f);
            Bucket.Tint = keep;
            HouseGarages++;
        }

        /// <summary>A front door's paint (the glazed cell under it): red, black, green, navy, white, wood.</summary>
        static Color32 HouseDoorTint(Vector2 p)
        {
            uint h = HouseHash(Mathf.RoundToInt(p.x * 2f), Mathf.RoundToInt(p.y * 2f), 71u);
            Vector3[] k = { new Vector3(1.1f, 0.35f, 0.3f), new Vector3(0.3f, 0.3f, 0.32f), new Vector3(0.35f, 0.6f, 0.4f),
                            new Vector3(0.35f, 0.42f, 0.7f), new Vector3(1.15f, 1.15f, 1.12f), new Vector3(0.85f, 0.6f, 0.4f) };
            var c = k[h % (uint)k.Length];
            return new Color32(TintByte(c.x), TintByte(c.y), TintByte(c.z), 0);
        }

        /// <summary>Shutters either side of each window of a band (ROUND 3, house walls only):
        /// dark quads 3 cm proud, the siding's plain rows under a shutter colour.</summary>
        static void HouseShutters(TileMeshes tm, Vector2 a, Vector2 c, float ws, float we, Vector2 outward, int bays)
        {
            if (!HousePartsOn || houseUnitInner || houseUnitRow || bays < 1 || hwMap == null) return;
            uint h = HouseHash(Mathf.RoundToInt(houseBrickAt.x * 2f), Mathf.RoundToInt(houseBrickAt.y * 2f), 83u);
            if ((h & 3u) >= 2u) return;   // half the houses
            if (!HouseNearStreet(houseBrickAt)) return;
            Vector3[] k = { new Vector3(0.28f, 0.30f, 0.30f), new Vector3(0.30f, 0.50f, 0.36f), new Vector3(0.30f, 0.36f, 0.62f), new Vector3(0.75f, 0.32f, 0.28f) };
            var col = k[(h >> 2) % 4u];
            var keep = Bucket.Tint;
            Bucket.Tint = new Color32(TintByte(col.x), TintByte(col.y), TintByte(col.z), 0);
            var bk = buckets[(int)Slot.FacadeHouse];
            float W = Vector2.Distance(a, c); Vector2 dir = (c - a) / W, o = outward * 0.03f;
            float bw = W / bays, half = bw * (HouseWinU1 - HouseWinU0) * 0.5f, sw = Mathf.Min(0.45f, half * 0.55f);
            if (Sb2Here) { half += Sb2CasingW; o = outward * 0.045f; }   // SMALL BUILDINGS 2: beside the casing, proud of it
            for (int i = 0; i < bays; i++)
            {
                Vector2 m = a + dir * (bw * (i + 0.5f)) + o;
                { float xe = 0f, he = 0f; if (Sb9Bay(a, dir, bays, ws, outward, ref xe, ref he)) continue; }   // (round 9: no room for shutters between a door and a window)
                if (Sb5InGarage(m - dir * half, m + dir * half, ws, outward)) continue;   // SMALL BUILDINGS 5: no window there, no shutters
                for (int sgn = -1; sgn <= 1; sgn += 2)
                {
                    Vector2 p0 = m + dir * (sgn * (half + 0.03f)), p1 = m + dir * (sgn * (half + 0.03f + sw));
                    bk.Wall(L(p0, 0f, tm), L(p1, 0f, tm), ws, we, outward, 0f, sw / HouseRepU, HousePlainV0, HousePlainV0 + (we - ws) / HouseRepU);
                }
                HouseShutterPairs++;
            }
            Bucket.Tint = keep;
        }

        static Vector2 hnsAt = new Vector2(float.NaN, 0f);
        static bool hnsVal;
        /// <summary>A street within 45 m of the house centred at <paramref name="c"/> (cached for its walls).</summary>
        static bool HouseNearStreet(Vector2 c)
        {
            if (c == hnsAt) return hnsVal;
            hnsAt = c;
            hnsVal = hwMap != null && hwMap.NearestRoadPoint(c, 45f, true, out _, out _, out _);
            return hnsVal;
        }

        /// <summary>A brick chimney: the atlas's brick column (a pier between its
        /// windows, so no window shows), a concrete cap.</summary>
        static void HouseChimney(TileMeshes tm, Vector2 c, Vector2 u, Vector2 v, float hu, float hv, float y0, float y1)
        {
            if (hmActive && !skylineBuild) HmChimney(tm, c, u, v, hu, hv, y0, y1);   // HOUSE MIX: the house's own brick or stone
            else
            {
            var keepTint = Bucket.Tint; int keepLook = houseBrickLook;
            houseBrickLook = HouseBrickLooks[(int)(FacadeHash(c) % (uint)HouseBrickLooks.Length)];
            PickFacade(c, 2, 2, 2, default, y0, 3f);
            HouseBrickLookSet(c);
            Bucket.FacOn = false;
            var lk = FacadeLooks[houseBrickLook];
            int bays = HouseLookBays(houseBrickLook);
            float pu = 1f / bays, du = 0.02f, dv = (y1 - y0) / (3.0f * lk.floors);   // one floor row (1/floors) is a 3 m storey on a house
            HouseBrickBox(tm, c, u, v, hu, hv, y0, y1, pu - du, pu + du, 0.02f, 0.02f + dv);
            Bucket.Tint = keepTint; houseBrickLook = keepLook;
            }
            var st = buckets[(int)Slot.RoofFlat];
            Vector2 p0 = c + u * (hu + 0.05f) + v * (hv + 0.05f), p1 = c - u * (hu + 0.05f) + v * (hv + 0.05f);
            Vector2 p2 = c - u * (hu + 0.05f) - v * (hv + 0.05f), p3 = c + u * (hu + 0.05f) - v * (hv + 0.05f);
            st.Up(L(p0, y1 + 0.08f, tm), L(p1, y1 + 0.08f, tm), L(p2, y1 + 0.08f, tm), L(p3, y1 + 0.08f, tm),
                  new Vector2(0f, 0f), new Vector2(0.1f, 0f), new Vector2(0.1f, 0.1f), new Vector2(0f, 0.1f));
            st.Wall(L(p0, 0f, tm), L(p1, 0f, tm), y1, y1 + 0.08f, v, 0f, 0.1f, 0f, 0.01f);
            st.Wall(L(p2, 0f, tm), L(p3, 0f, tm), y1, y1 + 0.08f, -v, 0f, 0.1f, 0f, 0.01f);
            st.Wall(L(p1, 0f, tm), L(p2, 0f, tm), y1, y1 + 0.08f, -u, 0f, 0.1f, 0f, 0.01f);
            st.Wall(L(p3, 0f, tm), L(p0, 0f, tm), y1, y1 + 0.08f, u, 0f, 0.1f, 0f, 0.01f);
        }

        /// <summary>A box's four walls on the facade atlas's bucket (the tint and
        /// column already set), u0..u1 and v0..v1 of the column on every face.</summary>
        static void HouseBrickBox(TileMeshes tm, Vector2 c, Vector2 u, Vector2 v, float hu, float hv, float y0, float y1, float u0, float u1, float v0, float v1)
        {
            var bk = buckets[(int)Slot.FacadeGlass];
            Vector2 p0 = c + u * hu + v * hv, p1 = c - u * hu + v * hv, p2 = c - u * hu - v * hv, p3 = c + u * hu - v * hv;
            bk.Wall(L(p1, 0f, tm), L(p0, 0f, tm), y0, y1, v, u0, u1, v0, v1);
            bk.Wall(L(p3, 0f, tm), L(p2, 0f, tm), y0, y1, -v, u0, u1, v0, v1);
            bk.Wall(L(p2, 0f, tm), L(p1, 0f, tm), y0, y1, -u, u0, u1, v0, v1);
            bk.Wall(L(p0, 0f, tm), L(p3, 0f, tm), y0, y1, u, u0, u1, v0, v1);
        }

        /// <summary>The front porch on the wall through <paramref name="m"/>
        /// (facing <paramref name="n"/>, <paramref name="W"/> long): a deck on
        /// the floor 2.2 m deep, white posts, a shed roof meeting the wall
        /// between the ground storey's window heads and the next storey's sills,
        /// a step at its front. None where that band is too tight or the floor
        /// stands more than 1.4 m over the ground.</summary>
        static void HousePorch(TileMeshes tm, Vector2 m, Vector2 n, Vector2 along, float W, float eave, float floor, bool hasDoor, float depth = 2.2f)
        {
            const float post = 0.09f; float pSlope = 0.25f;
            float pw = sb12Mill ? Mathf.Min(W - 0.1f, 14f) : Mathf.Min(W - 0.6f, 9f);
            if (pw < 3f) return;
            if (!HouseStepOffRoad(m, n, along, depth + 1.3f, pw * 0.5f + 0.25f)) return;   // (ROUND 3: deck, roof and step clear of every street)
            // the ground under it
            float gLo = float.MaxValue;
            for (int i = 0; i <= 2; i++)
                for (int j = 0; j <= 1; j++)
                {
                    var p = m + along * (pw * (i * 0.5f - 0.5f)) + n * (depth * j + 0.1f);
                    gLo = Mathf.Min(gLo, LatticeY(hwMap, p.x, p.y));
                }
            if (floor - gLo > (Sb3Here ? 1.9f : 1.4f) || floor < gLo - 0.3f) return;   // (SMALL BUILDINGS 10: over a crawl space on a sloped lawn)
            // the band its roof meets the wall in (HouseWall's storeys, as laid)
            float avail = eave - floor;
            int storeys = Mathf.Max(1, Mathf.FloorToInt(avail / houseStoreyM + 0.0001f));
            float pitch = Mathf.Min(avail / storeys, houseStoreyM > HouseMinStoreyM ? 3.4f : 3.3f);
            float winH = Mathf.Clamp(pitch * 0.5f, 1.0f, 1.55f);
            float sill = Mathf.Min((pitch - winH - HouseHeadClearM) * 0.6f + 0.15f, 0.95f);
            float bandLo = floor + sill + winH + 0.12f, bandHi = storeys > 1 ? floor + pitch + sill - 0.1f : eave - 0.1f;
            float hW = Mathf.Min(bandHi, floor + 3.1f);
            float hF = hW - pSlope * (depth + 0.25f);
            if (Sb3Here && hF < floor + 2.25f) { pSlope = 0.13f; hF = hW - pSlope * (depth + 0.25f); if (hW >= bandLo && hF >= floor + 2.2f) Sb5LowPorches++; }   // SMALL BUILDINGS 5: a one-storey house's porch, its roof flatter
            if (hW < bandLo || hF < floor + (Sb3Here ? 2.2f : 2.25f)) return;
            if (hasDoor) Sb4PorchTakesDoor(tm);   // SMALL BUILDINGS 4: the door's own steps would stand inside the deck
            sb10Porch = true; sb10PorchM = m; sb10PorchN = n; sb10PorchW = pw; sb10PorchD = depth;   // SMALL BUILDINGS 10: the shrubs stand before it
            sb15PorchX = Sb15PorchX(m, along, n, W, pw, hasDoor);   // SMALL BUILDINGS 15: the steps before the door
            var st = buckets[(int)Slot.RoofFlat];
            Vector2 a0 = m - along * (pw * 0.5f), a1 = m + along * (pw * 0.5f);
            Vector2 f0 = a0 + n * depth, f1 = a1 + n * depth;
            float yDeck = floor + 0.01f, yFoot = gLo - 0.15f;   // (over the door's own stoop, which it hides)
            // the deck and its skirt (concrete), on the floor
            if (Sb3Here) Sb9Boards(tm, a0, a1, n, depth, yDeck);   // SMALL BUILDINGS 3, round 9: grey boards (the roof's concrete read as black gravel)
            else
            st.Up(L(a0, yDeck, tm), L(a1, yDeck, tm), L(f1, yDeck, tm), L(f0, yDeck, tm),
                  new Vector2(0f, 0f), new Vector2(pw / RoofFlatM, 0f), new Vector2(pw / RoofFlatM, depth / RoofFlatM), new Vector2(0f, depth / RoofFlatM));
            float hS = (yDeck - yFoot) / RoofFlatM;
            if (Sb5Foundation(tm, f0, f1, yFoot, yDeck, n))   // SMALL BUILDINGS 5: the deck's skirt in the house's brick
            {
                Sb5Foundation(tm, a0, f0, yFoot, yDeck, -along); Sb5Foundation(tm, f1, a1, yFoot, yDeck, along);
            }
            else
            {
            st.Wall(L(f0, 0f, tm), L(f1, 0f, tm), yFoot, yDeck, n, 0f, pw / RoofFlatM, 0f, hS);
            st.Wall(L(a0, 0f, tm), L(f0, 0f, tm), yFoot, yDeck, -along, 0f, depth / RoofFlatM, 0f, hS);
            st.Wall(L(f1, 0f, tm), L(a1, 0f, tm), yFoot, yDeck, along, 0f, depth / RoofFlatM, 0f, hS);
            }
            // the posts: white, the siding's plain rows
            var keep = Bucket.Tint;
            if (!Sb4PorchFront(tm, m, n, along, pw, depth, yDeck, hW, pSlope))   // SMALL BUILDINGS 4: turned or square posts, piers, rails
            {
            Bucket.Tint = new Color32(TintByte(1.12f), TintByte(1.12f), TintByte(1.1f), 0);
            var sb = buckets[(int)Slot.FacadeHouse];
            int np = pw > 6f ? 4 : 3;
            for (int k = 0; k < np; k++)
            {
                Vector2 pc = Vector2.Lerp(a0 + along * 0.2f, a1 - along * 0.2f, k / (float)(np - 1)) + n * (depth - 0.2f);
                float top = hW - pSlope * (depth - 0.2f);
                Vector2 q0 = pc + along * post + n * post, q1 = pc - along * post + n * post, q2 = pc - along * post - n * post, q3 = pc + along * post - n * post;
                sb.Wall(L(q1, 0f, tm), L(q0, 0f, tm), yDeck, top, n, 0f, 0.03f, HousePlainV0, HousePlainV0 + 0.4f);
                sb.Wall(L(q3, 0f, tm), L(q2, 0f, tm), yDeck, top, -n, 0f, 0.03f, HousePlainV0, HousePlainV0 + 0.4f);
                sb.Wall(L(q2, 0f, tm), L(q1, 0f, tm), yDeck, top, -along, 0f, 0.03f, HousePlainV0, HousePlainV0 + 0.4f);
                sb.Wall(L(q0, 0f, tm), L(q3, 0f, tm), yDeck, top, along, 0f, 0.03f, HousePlainV0, HousePlainV0 + 0.4f);
            }
            // a beam over the posts (the same white), under the roof's edge
            {
                float yb = hW - pSlope * (depth - 0.2f);
                Vector2 b0 = a0 + n * (depth - 0.2f + post + 0.01f), b1 = a1 + n * (depth - 0.2f + post + 0.01f);
                sb.Wall(L(b0, 0f, tm), L(b1, 0f, tm), yb - 0.25f, yb, n, 0f, pw / HouseRepU, HousePlainV0, HousePlainV0 + 0.08f);
            }
            }
            Bucket.Tint = keep;
            // the shed roof (and its underside), 0.25 m past the posts and the deck's ends
            var roof = Sb2Roof;
            var keepT = Bucket.Tint; if (HouseRoofTintOn) Bucket.Tint = houseRoofTone;
            Vector2 r0 = a0 - along * 0.25f, r1 = a1 + along * 0.25f;
            Vector2 e0 = r0 + n * (depth + 0.25f), e1 = r1 + n * (depth + 0.25f);
            float vr = (depth + 0.25f) * 1.03f / RoofTileM, ur = (pw + 0.5f) / RoofTileM;
            roof.Up(L(r0, hW, tm), L(r1, hW, tm), L(e1, hF, tm), L(e0, hF, tm),
                    new Vector2(0f, 0f), new Vector2(ur, 0f), new Vector2(ur, vr), new Vector2(0f, vr));
            HouseUnder(roof, tm, L(r0, hW - 0.01f, tm), L(r1, hW - 0.01f, tm), L(e1, hF - 0.01f, tm), L(e0, hF - 0.01f, tm));
            Bucket.Tint = keepT;
            // its step at the middle of the front, and (on a gable end) its door
            HouseStoop(tm, m + n * depth + along * sb15PorchX, n, along, yDeck, yFoot);
            if (!hasDoor)
            {
                int bays = W < HouseMinWinWallM ? 0 : Mathf.Max(1, Mathf.RoundToInt(W / HouseBayM));
                if (bays >= 2) HouseDoorAt(tm, m + along * (-W * 0.5f + (bays / 2) * (W / bays)), n, along, yFoot, floor, eave);
            }
            tm.houseBoxes.Add((m + n * (depth * 0.5f), along, pw * 0.5f + 0.25f, depth * 0.5f + 0.1f));
            HousePorches++;
        }

        /// <summary>A concrete step 1.5 m wide, 1.0 m out from <paramref name="mid"/>, its top at <paramref name="top"/>.</summary>
        static void HouseStoop(TileMeshes tm, Vector2 mid, Vector2 n, Vector2 along, float top, float y0)
        {
            if (top <= y0 + 0.05f || !HouseStepOffRoad(mid, n, along, 1.0f, 0.75f)) return;
            if (Sb4Flight(tm, mid, n, along, top)) return;   // SMALL BUILDINGS 4: a flight of steps
            var st = buckets[(int)Slot.RoofFlat];
            Vector2 s0 = mid - along * 0.75f, s1 = mid + along * 0.75f;
            Vector2 o0 = s0 + n * 1.0f, o1 = s1 + n * 1.0f;
            st.Up(L(s0, top, tm), L(s1, top, tm), L(o1, top, tm), L(o0, top, tm),
                  new Vector2(0f, 0f), new Vector2(0.19f, 0f), new Vector2(0.19f, 0.13f), new Vector2(0f, 0.13f));
            float hgt = (top - y0) / RoofFlatM;
            st.Wall(L(o0, 0f, tm), L(o1, 0f, tm), y0, top, n, 0f, 0.19f, 0f, hgt);
            st.Wall(L(s0, 0f, tm), L(o0, 0f, tm), y0, top, -along, 0f, 0.13f, 0f, hgt);
            st.Wall(L(o1, 0f, tm), L(s1, 0f, tm), y0, top, along, 0f, 0.13f, 0f, hgt);
        }

        // =====================================================================
        //  THE HOUSE POLYGON (over 10 corners) AND THE LOW BLOCK OF ANY PLAN
        // =====================================================================
        /// <summary>Does this footprint take a pitched roof on the polygon path
        /// (a house, or a block drawn in siding)?</summary>
        static bool HousePolyPitched(CityMap.Footprint f, bool block, bool polySiding) =>
            HouseRoofsOn && !skylineBuild && f.style == 3 && f.roof == 0 && (!block || polySiding);

        /// <summary>The eave of a pitched house polygon (the gabled box's
        /// proportion: 0.68 of its height, a block's 0.76), and the roof's
        /// slope for its era, the rise kept under 3.5 m (a block's 4.5).</summary>
        static float HousePolyEave(CityMap.Footprint f, float floor, bool block)
        {
            houseEra = HouseEraOf(f.centre);
            HouseRoofToneFor(f.centre, houseEra);
            // the plan's rectangles first (fitPoly: the plan as cut), so the slope
            // and a block's depth come from its widest arm, not its box
            HpDecompose(f, fitPoly);
            float hvMax = 1f;
            foreach (var r in hpRects) hvMax = Mathf.Max(hvMax, Mathf.Min(r.y - r.x, r.w - r.z) * 0.5f);
            if (hpRects.Count == 0) hvMax = Mathf.Max(f.hv, 1f);
            float s = block ? 0.5f : houseEra == EraRanch ? 0.38f : houseEra == EraPrewar ? 0.55f : 0.5f;
            houseMainSlope = Mathf.Min(s, (block ? 4.5f : 3.5f) / hvMax);
            if (f.flats != 0) houseMainSlope = Mathf.Clamp((1f - FlatsEave) * f.h / hvMax, 0.2f, 0.5f);   // SMALL BUILDINGS 11: a low roof
            hpHalfDepth = hvMax;
            return floor + Mathf.Max(2.4f, f.h * (f.flats != 0 ? FlatsEave : block ? 0.76f : 0.68f)) + (block ? 0f : Sb9Lift(f));
        }

        /// <summary>The rectangles (s0, s1, t0, t1 on the footprint's axes from its centre) of the plan being emitted.</summary>
        static readonly List<Vector4> hpRects = new List<Vector4>(6);
        static float hpHalfDepth = 6f;

        /// <summary>Split <paramref name="poly"/> into rectangles (see the class) into <see cref="hpRects"/>.</summary>
        static void HpDecompose(CityMap.Footprint f, List<Vector2> poly)
        {
            hpRects.Clear();
            Vector2 o = f.centre, u = f.u.sqrMagnitude > 0.5f ? f.u.normalized : Vector2.right, v = new Vector2(-u.y, u.x);
            int n = poly.Count;
            if (n < 3) return;
            if (hpPts.Length < n) hpPts = new Vector2[n * 2];
            for (int k = 0; k < n; k++) { var d = poly[k] - o; hpPts[k] = new Vector2(Vector2.Dot(d, u), Vector2.Dot(d, v)); }
            float[] tols = { 0.5f, 1.0f, 1.6f, 2.5f };
            foreach (float tol in tols)
            {
                HpLines(n, true, tol, hpS); HpLines(n, false, tol, hpT);
                if (hpS.Count <= HpMaxLines && hpT.Count <= HpMaxLines) break;
            }
            int nI = hpS.Count - 1, nJ = hpT.Count - 1;
            if (nI < 1 || nJ < 1 || nI > HpMaxLines || nJ > HpMaxLines) return;
            float total = 0f;
            for (int i = 0; i < nI; i++)
                for (int j = 0; j < nJ; j++)
                {
                    var m = new Vector2((hpS[i] + hpS[i + 1]) * 0.5f, (hpT[j] + hpT[j + 1]) * 0.5f);
                    bool inside = HpInside(n, m);
                    hpIn[i * nJ + j] = inside; hpCov[i * nJ + j] = false;
                    if (inside) total += (hpS[i + 1] - hpS[i]) * (hpT[j + 1] - hpT[j]);
                }
            for (int pick = 0; pick < 5; pick++)
            {
                HpPrefix(nI, nJ);
                float best = 0f; int b0 = 0, b1 = 0, c0 = 0, c1 = 0;
                for (int i0 = 0; i0 < nI; i0++)
                    for (int i1 = i0 + 1; i1 <= nI; i1++)
                    {
                        float ds = hpS[i1] - hpS[i0];
                        if (ds < HpMinRectM) continue;
                        for (int j0 = 0; j0 < nJ; j0++)
                            for (int j1 = j0 + 1; j1 <= nJ; j1++)
                            {
                                if (HpSumIn(i0, i1, j0, j1, nJ) != (i1 - i0) * (j1 - j0)) break;   // a wider j1 only adds outside cells
                                float dt = hpT[j1] - hpT[j0];
                                if (dt < HpMinRectM) continue;
                                float sc = HpSumUnc(i0, i1, j0, j1, nJ) + 0.01f * ds * dt;
                                if (sc > best) { best = sc; b0 = i0; b1 = i1; c0 = j0; c1 = j1; }
                            }
                    }
                if (best <= 0f || (best < Mathf.Max(3f, 0.05f * total) && hpRects.Count > 0)) break;
                for (int i = b0; i < b1; i++) for (int j = c0; j < c1; j++) hpCov[i * nJ + j] = true;
                hpRects.Add(new Vector4(hpS[b0], hpS[b1], hpT[c0], hpT[c1]));
            }
        }

        static readonly List<float> hpS = new List<float>(24), hpT = new List<float>(24), hpVals = new List<float>(64);
        static readonly List<Vector2> hpPoly = new List<Vector2>(64);
        static Vector2[] hpPts = new Vector2[64];
        static bool[] hpIn = new bool[256], hpCov = new bool[256];
        static float[] hpPre = new float[289];
        static int[] hpPreIn = new int[289];
        const int HpMaxLines = 15;
        const float HpMinRectM = 2.0f;

        /// <summary>The pitched roof over a house polygon (see the class).</summary>
        static void HousePolyRoof(TileMeshes tm, CityMap.Footprint f, List<Vector2> poly, float eave, bool block)
        {
            HousePolyRoofs++;
            Vector2 o = f.centre, u = f.u.sqrMagnitude > 0.5f ? f.u.normalized : Vector2.right, v = new Vector2(-u.y, u.x);
            float slope = houseMainSlope;
            float over = Mathf.Min(EaveOverM, 0.6f / Mathf.Max(slope, 0.3f));
            // the flat ceiling at the eave: closes what the roofs leave (an angled wall's corner)
            hpPoly.Clear(); hpPoly.AddRange(poly);
            EarcutInto(buckets[(int)Slot.RoofFlat], hpPoly, eave - 0.02f, tm.origin, RoofFlatM);
            var tintKeep = Bucket.Tint;
            Bucket.Tint = HouseTintOf(f.centre);   // the gable triangles' siding
            bool hip = !block && HouseHipOf(f.centre, houseEra);
            int mainKind = hip ? EndHip : EndGable;
            if (hip) HouseHipRoofs++;
            int rects = 0;
            foreach (var r in hpRects)   // (HousePolyEave split the plan)
            {
                HouseRectRoof(tm, poly, o, u, v, r.x, r.y, r.z, r.w, eave, slope, over, mainKind, rects == 0);
                rects++;
            }
            if (rects == 0)
            {
                // no rectangle 2 m wide fits: a hip over the plan's box (a tiny or a ragged plan)
                HousePolyFallback++;
                HouseRoofRect(tm, o, u, Mathf.Max(f.hu, 0.5f), Mathf.Max(f.hv, 0.5f), eave, slope, over, EndHip, EndHip, 0f, 0f);
            }
            HousePolyRects += rects;
            Bucket.Tint = tintKeep;
        }

        /// <summary>One rectangle (s0..s1 along u, t0..t1 along v) of a house
        /// polygon: its roof along its long axis; an end outside the plan is the
        /// house's gable or hip, an end inside runs on into the neighbour's roof
        /// by its half width (a cross gable) where the plan holds it, else a hip.</summary>
        static void HouseRectRoof(TileMeshes tm, List<Vector2> poly, Vector2 o, Vector2 u, Vector2 v,
                                  float s0, float s1, float t0, float t1, float eave, float slope, float over, int mainKind, bool main)
        {
            float ds = s1 - s0, dt = t1 - t0;
            Vector2 c = o + u * ((s0 + s1) * 0.5f) + v * ((t0 + t1) * 0.5f);
            Vector2 ru = ds >= dt ? u : v, rv = new Vector2(-ru.y, ru.x);
            float hu = Mathf.Max(ds, dt) * 0.5f, hv = Mathf.Min(ds, dt) * 0.5f;
            int kN = mainKind, kP = mainKind; float xN = 0f, xP = 0f;
            for (int end = -1; end <= 1; end += 2)
            {
                Vector2 p = c + ru * (hu * end);
                bool outside = true;
                for (int k = -1; k <= 1 && outside; k++)
                    outside = !PolyContains(poly, p + ru * (0.4f * end) + rv * (hv * 0.6f * k));
                if (outside)
                {
                    // an outside end another rectangle's roof covers (the corner of an L): a hip, so the
                    // two roofs meet in a hip and a valley, never a gable standing in the other roof
                    Vector2 q = p - ru * (0.3f * end) - o;
                    float qs = Vector2.Dot(q, u), qt = Vector2.Dot(q, v);
                    foreach (var r in hpRects)
                        if (qs > r.x + 0.05f && qs < r.y - 0.05f && qt > r.z + 0.05f && qt < r.w - 0.05f &&
                            !(Mathf.Abs(r.x - s0) < 0.01f && Mathf.Abs(r.y - s1) < 0.01f && Mathf.Abs(r.z - t0) < 0.01f && Mathf.Abs(r.w - t1) < 0.01f))
                        { if (end < 0) kN = EndHip; else kP = EndHip; break; }
                    continue;
                }
                // inside the plan: a cross gable buried in the neighbour (where it is under a roof), else a hip
                // (ROUND 3: the extension's corners too - one past a far wall was the L-corner sliver)
                bool held = PolyContains(poly, p + ru * (hv * end)) && PolyContains(poly, p + ru * (hv * end) + rv * (hv * 0.95f))
                            && PolyContains(poly, p + ru * (hv * end) - rv * (hv * 0.95f));
                if (end < 0) { kN = held ? EndBuried : EndHip; xN = held ? hv : 0f; }
                else { kP = held ? EndBuried : EndHip; xP = held ? hv : 0f; }
            }
            HouseRoofRect(tm, c, ru, hu, hv, eave, slope, over, kN, kP, xN, xP);
        }

        static bool HpInside(int n, Vector2 q)
        {
            bool inside = false;
            for (int i = 0, j = n - 1; i < n; j = i++)
                if ((hpPts[i].y > q.y) != (hpPts[j].y > q.y) &&
                    q.x < (hpPts[j].x - hpPts[i].x) * (q.y - hpPts[i].y) / (hpPts[j].y - hpPts[i].y) + hpPts[i].x) inside = !inside;
            return inside;
        }

        /// <summary>The grid lines on one axis: the corners' coordinates,
        /// sorted, each run within <paramref name="tol"/> merged to its mean
        /// (the outermost kept exact).</summary>
        static void HpLines(int n, bool sAxis, float tol, List<float> outL)
        {
            hpVals.Clear();
            for (int k = 0; k < n; k++) hpVals.Add(sAxis ? hpPts[k].x : hpPts[k].y);
            hpVals.Sort();
            outL.Clear();
            int i = 0;
            while (i < hpVals.Count)
            {
                int j = i; float sum = 0f;
                while (j < hpVals.Count && hpVals[j] - hpVals[i] <= tol) { sum += hpVals[j]; j++; }
                outL.Add(sum / (j - i));
                i = j;
            }
            if (outL.Count > 0) { outL[0] = hpVals[0]; outL[outL.Count - 1] = hpVals[hpVals.Count - 1]; }
        }

        static void HpPrefix(int nI, int nJ)
        {
            int W = nJ + 1;
            for (int i = 0; i <= nI; i++) { hpPre[i * W] = 0f; hpPreIn[i * W] = 0; }
            for (int j = 0; j <= nJ; j++) { hpPre[j] = 0f; hpPreIn[j] = 0; }
            for (int i = 1; i <= nI; i++)
                for (int j = 1; j <= nJ; j++)
                {
                    int cI = (i - 1) * nJ + (j - 1);
                    float a = hpIn[cI] && !hpCov[cI] ? (hpS[i] - hpS[i - 1]) * (hpT[j] - hpT[j - 1]) : 0f;
                    hpPre[i * W + j] = a + hpPre[(i - 1) * W + j] + hpPre[i * W + j - 1] - hpPre[(i - 1) * W + j - 1];
                    hpPreIn[i * W + j] = (hpIn[cI] ? 1 : 0) + hpPreIn[(i - 1) * W + j] + hpPreIn[i * W + j - 1] - hpPreIn[(i - 1) * W + j - 1];
                }
        }
        static float HpSumUnc(int i0, int i1, int j0, int j1, int nJ)
        {
            int W = nJ + 1;
            return hpPre[i1 * W + j1] - hpPre[i0 * W + j1] - hpPre[i1 * W + j0] + hpPre[i0 * W + j0];
        }
        static int HpSumIn(int i0, int i1, int j0, int j1, int nJ)
        {
            int W = nJ + 1;
            return hpPreIn[i1 * W + j1] - hpPreIn[i0 * W + j1] - hpPreIn[i1 * W + j0] + hpPreIn[i0 * W + j0];
        }

        // =====================================================================
        //  UNIT ROWS (PSX_CITY_HOUSEUNITS)
        // =====================================================================
        /// <summary>The block being emitted is a row of units; the unit's own
        /// walls are being laid (no second split).</summary>
        static bool houseUnitRow, houseUnitInner;
        /// <summary>The nearest street's point (houseStreetOk), the main roof's
        /// slope, the block's half depth.</summary>
        static Vector2 houseStreetPt;
        static bool houseStreetOk;
        static float houseMainSlope = 0.45f, houseBlockHalfDepth = 6f;
        const float UnitM = 6.5f, UnitStepM = 0.5f, UnitMinWallM = 9f;

        /// <summary>A residential block drawn in siding begins: its brick base
        /// (half the blocks by hash; every one with the switch off, as round 1),
        /// its storeys, its street, its units.</summary>
        static void HouseBlockBegin(CityMap.Footprint f, Vector2 centre, float slope, float halfDepth = -1f)
        {
            bool brick = !HouseUnitsOn || ((FacadeHash(centre) >> 3) & 1u) == 0u;
            houseBrickLook = brick ? HouseBrickLooks[(int)(FacadeHash(centre) % (uint)HouseBrickLooks.Length)] : -1;
            houseBrickBase = brick; houseStoreyM = 2.8f; houseBrickAt = centre;
            houseUnitRow = HouseUnitsOn && !skylineBuild && !proxyBuild;
            // HOUSE MIX: a block is not a house (no wall class; its siding in its own colour as before)
            hmActive = false;
            if (HouseMixOn && HouseTintOn) Bucket.Tint = HousePickTint(centre);
            houseBlockHalfDepth = Mathf.Max(2f, halfDepth > 0f ? halfDepth : f.hv);
            houseMainSlope = slope;
            HouseRoofToneFor(centre, EraModern);
            if (f.flats != 0) FlatsBegin(f);   // SMALL BUILDINGS 11 (CityMeshes.Flats.cs)
            houseStreetOk = false;
            if (houseUnitRow && hwMap != null && hwMap.NearestRoadPoint(centre, 90f, true, out int ei, out float s, out _))
            {
                houseStreetPt = hwMap.edges[ei].PointAt(s);
                houseStreetOk = true;
            }
        }

        static void HouseBlockEnd() { houseUnitRow = false; houseStreetOk = false; houseUnitInner = false; }

        /// <summary>A block's wall laid as units (see the class); false: not a
        /// unit wall (too short, not a block), the caller lays it whole.</summary>
        static bool HouseUnitWall(TileMeshes tm, Vector2 a, Vector2 c, float y0, float y1, Vector2 outward)
        {
            if (!houseUnitRow || houseUnitInner) return false;
            float W = Vector2.Distance(a, c);
            if (W < UnitMinWallM || y1 - y0 < 4f) return false;
            Vector2 dir = (c - a) / W, mid = (a + c) * 0.5f;
            // a street wall: a street within 35 m in front of it (each wall its own: a corner block has two)
            bool street;
            if (hwMap != null && hwMap.NearestRoadPoint(mid + outward * 2f, 35f, true, out int sei, out float ss, out _))
                street = Vector2.Dot(outward, (hwMap.edges[sei].PointAt(ss) - mid).normalized) > 0.5f;
            else street = houseStreetOk && Vector2.Dot(outward, (houseStreetPt - mid).normalized) > 0.35f;
            int n = Mathf.Max(2, Mathf.RoundToInt(W / UnitM));
            float wu = W / n;
            houseUnitInner = true;
            try
            {
                for (int k = 0; k < n; k++)
                {
                    Vector2 ak = a + dir * (wu * k), ck = a + dir * (wu * (k + 1));
                    bool step = street && (k & 1) == 1 && HouseStepOffRoad((a + dir * (wu * (k + 0.5f))), outward, dir, UnitStepM + 0.3f, wu * 0.5f + 0.3f);   // (ROUND 3: never toward a lane)
                    Vector2 off = step ? outward * UnitStepM : Vector2.zero;
                    HouseWall(tm, ak + off, ck + off, y0, y1, outward);
                    HouseUnitsLaid++;
                    if (step)
                    {
                        float ur = UnitStepM / HouseRepU;
                        HousePlain(tm, ak, ak + off, y0, y1, -dir, ur, true);
                        HousePlain(tm, ck, ck + off, y0, y1, dir, ur, true);
                        HouseCrossGable(tm, ak + off, ck + off, outward, y1);
                    }
                    if (street && (step || flatNow == null)) HouseDoorAt(tm, (ak + ck) * 0.5f + off, outward, dir, y0, houseFloorY, y1);
                }
            }
            finally { houseUnitInner = false; }
            return true;
        }

        /// <summary>A unit's front gable: its triangle on the unit's (stepped)
        /// front from the main eave, its two roof planes running back until the
        /// main roof swallows the ridge, an attic window in the triangle.</summary>
        static void HouseCrossGable(TileMeshes tm, Vector2 a, Vector2 c, Vector2 outward, float eave)
        {
            float wu = Vector2.Distance(a, c), hv = wu * 0.5f;
            float sMain = Mathf.Max(houseMainSlope, 0.15f);
            float sU = Mathf.Min(0.7f, 0.9f * sMain * houseBlockHalfDepth / hv);
            if (sU < 0.25f) return;
            float rise = sU * hv;
            // back from the stepped front: through the step, to where the main roof stands over the ridge
            float back = Mathf.Min(rise / sMain + UnitStepM + 0.3f, houseBlockHalfDepth + UnitStepM);
            Vector2 mid = (a + c) * 0.5f;
            Vector2 cen = mid - outward * (back * 0.5f);
            HouseRoofRect(tm, cen, outward, back * 0.5f, hv, eave, sU, 0.3f, EndBuried, EndGable, 0f, 0f);
            HouseCrossGables++;
            // the attic window (the siding's window cell, whole) in the triangle
            if (rise > 1.5f)
            {
                var bk = buckets[(int)Slot.FacadeHouse];
                Vector2 dir = (c - a) / wu;
                float wy0 = eave + 0.3f, wy1 = Mathf.Min(eave + rise * 0.62f, wy0 + 0.9f);
                float half = Mathf.Min(0.45f, (rise - (wy1 - eave)) / sU * 0.9f);   // inside the slopes at its head
                if (half > 0.25f && wy1 > wy0 + 0.4f)
                {
                    Vector2 p = mid + outward * 0.03f;
                    bk.Wall(L(p - dir * half, 0f, tm), L(p + dir * half, 0f, tm), wy0, wy1, outward, HouseWinU0, HouseWinU1, HouseWinV0, HouseWinV1);
                    HouseWinLaid++;
                }
            }
        }

        /// <summary>The bays a house brick column shows in one repeat (its windows
        /// centred in each): 4 of the old brick, 3 of the red-brown sash, 4 of the
        /// mottled and the tan.</summary>
        static int HouseLookBays(int look) => look == LookRedSash ? 3 : 4;

        /// <summary>A front door (the siding's window cell, whole, 0.95 x 2.05 m,
        /// 3 cm proud) centred at <paramref name="mid"/> on a wall facing
        /// <paramref name="n"/>, its foot on the floor or the drawn ground, and a
        /// concrete stoop 1.5 m wide and 1.0 m out from the floor to the walls' foot.</summary>
        static void HouseDoorAt(TileMeshes tm, Vector2 mid, Vector2 n, Vector2 along, float y0, float floor, float eave)
        {
            if (!HouseDoorOn || hwMap == null || float.IsNaN(floor)) return;
            Vector2 m = mid + n * 0.03f;
            Vector2 a = m - along * 0.475f, c = m + along * 0.475f;
            var bk = buckets[(int)Slot.FacadeHouse];
            float foot = floor;
            for (int k = 0; k <= 4; k++) { var p = Vector2.Lerp(a, c, k / 4f); foot = Mathf.Max(foot, LatticeY(hwMap, p.x, p.y) + 0.04f); }
            if (foot + 2.05f > eave - 0.2f) return;
            var dk = Bucket.Tint; if (HousePartsOn) Bucket.Tint = HouseDoorTint(mid);   // ROUND 3: its paint
            if (Sb3Here) Sb2Door(tm, mid, n, along, foot, Bucket.Tint);   // SMALL BUILDINGS 5: the panelled door here too
            else
            bk.Wall(L(a, 0f, tm), L(c, 0f, tm), foot, foot + 2.05f, n, HouseWinU0, HouseWinU1, HouseWinV0, HouseWinV1);
            Bucket.Tint = dk;
            if (!HouseStepOffRoad(mid, n, along, 1.0f, 0.75f)) return;   // (ROUND 3: no stoop in a street)
            float top = floor - 0.02f;
            if (top <= y0 + 0.05f) return;
            if (Sb4Flight(tm, mid, n, along, top)) return;   // SMALL BUILDINGS 4
            var st = buckets[(int)Slot.RoofFlat];
            Vector2 s0 = mid - along * 0.75f, s1 = mid + along * 0.75f;
            Vector2 o0 = s0 + n * 1.0f, o1 = s1 + n * 1.0f;
            st.Up(L(s0, top, tm), L(s1, top, tm), L(o1, top, tm), L(o0, top, tm),
                  new Vector2(0f, 0f), new Vector2(0.19f, 0f), new Vector2(0.19f, 0.13f), new Vector2(0f, 0.13f));
            float hgt = (top - y0) / RoofFlatM;
            st.Wall(L(o0, 0f, tm), L(o1, 0f, tm), y0, top, n, 0f, 0.19f, 0f, hgt);
            st.Wall(L(s0, 0f, tm), L(o0, 0f, tm), y0, top, -along, 0f, 0.13f, 0f, hgt);
            st.Wall(L(o1, 0f, tm), L(s1, 0f, tm), y0, top, along, 0f, 0.13f, 0f, hgt);
        }
    }
}
