using UnityEngine;

namespace PSXRacing.City
{
    /// <summary>
    /// SMALL BUILDINGS 3 (agent BLDGCLT, 2026-12-21 round 4; PSX_CITY_SMALLBLDG3=1, OFF unless "1"; meant with
    /// PSX_CITY_SMALLBLDG2=1). On top of the houses of round 2:
    ///   - THE PACK HOUSE'S LOTS (CityBuildings.PickProp: 62 % of the suburban frontage got the store pack's one
    ///     house model, house_simple - the same house, wide flat boards and a black slab garage door, street after
    ///     street; round 2's code never reached it because it is a prefab, not a generated house): drawn instead by
    ///     the generator as a front-gable house on the same lot (11.7 x 16.4 m, 1.5-2 storeys), so it gets the
    ///     windows, trim, roof and variety of the rest; CityWorld no longer stands the prefab there.
    ///   - WINGS: a one-storey ell on the back of about two houses in five (a side of the back wall, 3.5-5 m out,
    ///     its own gable roof running into the house's), so neighbours stop being the same box; trees keep off it.
    /// OFF: not one vertex or prefab changes.
    /// </summary>
    public static partial class CityMeshes
    {
        public static bool SmallBldg3On = System.Environment.GetEnvironmentVariable("PSX_CITY_SMALLBLDG3") == "1";
        static bool Sb3Here => SmallBldg3On && Sb2Here;
        public static int Sb3Wings, Sb3PropHouses;

        /// <summary>Is a frontage lot of this kind the pack house the generator now draws?</summary>
        static bool Sb3PropHouse(byte kind)
        {
            if (!SmallBldg3On || kind != CityProps.House) return false;
            Sb3PropHouses++;
            return true;
        }

        /// <summary>A one-storey ell behind the house (the side away from its street), at one end of the back wall.</summary>
        static void Sb3Wing(TileMeshes tm, Vector2 centre, Vector2 u, float hu, float hv, float y0, float eave, float floor)
        {
            uint h = HouseHash(Mathf.RoundToInt(centre.x * 2f), Mathf.RoundToInt(centre.y * 2f), 301u);
            if ((h & 0xFF) >= 102u || hu < 3.5f) return;   // two in five
            Vector2 v = new Vector2(-u.y, u.x);
            if (!hwMap.NearestRoadPoint(centre, 80f, true, out int ei, out float s, out _)) return;
            Vector2 toRoad = hwMap.edges[ei].PointAt(s) - centre;
            // the back: the long side away from the street (a house whose end faces the street: no wing)
            float dv = Vector2.Dot(toRoad, v), du = Vector2.Dot(toRoad, u);
            if (Mathf.Abs(du) > Mathf.Abs(dv)) return;
            Vector2 back = v * (dv > 0f ? -1f : 1f);
            float ww = Mathf.Clamp(hu * 0.38f, 1.9f, 3.0f);                    // half its width
            float wd = 3.5f + ((h >> 8) & 3u) * 0.5f;                            // its depth
            float end = (((h >> 10) & 1u) == 0u ? 1f : -1f) * (hu - ww - 0.4f);
            Vector2 a0 = centre + u * end + back * hv;                           // the middle of its root on the back wall
            Vector2 wc = a0 + back * (wd * 0.5f);
            // stay off every street, driveway and the lot's neighbours' boxes
            for (int i = -1; i <= 1; i += 2)
                for (int j = 0; j <= 1; j++)
                {
                    Vector2 p = a0 + u * (ww * i) + back * (wd * j + 0.5f * j);
                    if (hwMap.NearestRoadPoint(p, 30f, false, out int e2, out _, out float d2) && d2 < hwMap.edges[e2].width * 0.5f + 3f) return;
                    if (OnDriveway(p, 1.0f)) return;
                    foreach (var bx in tm.houseBoxes)
                    {
                        Vector2 q = p - bx.c; Vector2 bv = new Vector2(-bx.u.y, bx.u.x);
                        if (Mathf.Abs(Vector2.Dot(q, bx.u)) < bx.hu + 0.5f && Mathf.Abs(Vector2.Dot(q, bv)) < bx.hv + 0.5f) return;
                    }
                }
            float e2v = Mathf.Min(eave, floor + 2.9f);
            if (e2v < floor + 2.3f) return;
            // its ridge no higher than the house's eave + 0.3 (it runs into the back wall under the main roof)
            float slope = Mathf.Clamp((eave + 0.3f - e2v) / ww, 0.25f, 0.55f);
            var keep = Bucket.Tint;
            Bucket.Tint = HouseTintOf(centre);
            houseFloorY = floor; houseBrickAt = centre;
            // its three walls (the root is the house's back wall)
            Vector2 c0 = a0 - u * ww, c1 = a0 + u * ww, c2 = c1 + back * wd, c3 = c0 + back * wd;
            Vector2 side = u;   // c1..c2 faces +u, c3..c0 faces -u, c2..c3 faces back
            HouseWall(tm, c1, c2, y0, e2v, side);
            HouseWall(tm, c2, c3, y0, e2v, back);
            HouseWall(tm, c3, c0, y0, e2v, -side);
            houseFloorY = float.NaN;
            // its roof: the ridge along its depth, buried in the house at the root, a gable at its end
            HouseRoofRect(tm, wc, back, wd * 0.5f, ww, e2v, slope, 0.3f, EndBuried, EndGable, 0.6f, 0f);
            Bucket.Tint = keep;
            tm.houseBoxes.Add((wc, back, wd * 0.5f + 0.3f, ww + 0.3f));
            Sb3Wings++;
        }
    }
}
