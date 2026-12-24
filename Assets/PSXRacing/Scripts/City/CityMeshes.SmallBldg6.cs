using UnityEngine;

namespace PSXRacing.City
{
    /// <summary>
    /// SMALL BUILDINGS 10 (agent BLDGCLT, 2026-12-22): what the street references of ordinary Charlotte showed that ours lacked
    /// (measured: DONE.md, REAL AGAINST OURS). Behind the houses' letter of PSX_CITY_SMALLBLDG3; off, nothing changes.
    ///   LAWNS     the lot climbs from the back of the sidewalk to the house (CityHouses.LawnUp).
    ///   FLOORS    a house stands on a crawl space or a slab, not in its lawn: the floor 0.18 to 0.8 m up by its age, the garage
    ///             door still at the drive, steps at the door and the porch - two flights with a landing where one is too steep.
    ///   SHRUBS    a row of azaleas and inkberries along the foundation, clear of the steps, the garage and the driveway.
    ///   FRONTAGE  brick ranches on the wide residential roads in place of shop boxes (CityBuildings.Precompute).
    /// The ground and the tiles change: this needs a CITY BAKE.
    /// </summary>
    public static partial class CityMeshes
    {
        /// <summary>The shrubs share the median plants' mesh: a proof that a building's height moves no median turns them off (Editor/BldgSimDump.cs).</summary>
        public static bool Sb10ShrubsOn = true;
        public static int Sb10Raised, Sb10Shrub, Sb10Flights2;
        public static string Sb10Counts => $"raised floors {Sb10Raised} shrubs {Sb10Shrub} two-flight steps {Sb10Flights2}";

        /// <summary>How far the floor of the house being drawn stands over its pad (0: at grade).</summary>
        static float sb10Rise;
        /// <summary>Where the siding begins, from the floor: 0.2 m over a floor at grade, a board's width under one on a crawl space.</summary>
        static float Sb10BandUp => sb10Rise > 0.25f ? -0.10f : 0.2f;

        /// <summary>The floor's height over the pad for the house at <paramref name="c"/> with walls <paramref name="walls"/> m high:
        /// a mill house or a bungalow on piers 0.55 to 0.8 m, a ranch 0.32 to 0.52 (one in four on a slab), a newer house 0.25 to
        /// 0.45, a big one 0.18. Not a shed, a garage or a block of units. The far copies too: a roof never moves as a tile loads.</summary>
        static float Sb10Rise(CityMap map, Vector2 c, float hu, float hv, float walls)
        {
            sb10Rise = 0f;
            float area = 4f * hu * hv;
            if (!SmallBldg3On || !SmallBldg2On || (skylineBuild && !proxyBuild) || area < 40f || walls < 2.35f) return 0f;
            uint h = Sb4Hash(c, 401u); float r = (h & 0xFFu) / 255f, d = Vector2.Distance(c, map.uptown);
            sb10Rise = area > 320f ? 0.18f : d < 3800f ? 0.55f + 0.25f * r : d < 8000f ? (((h >> 8) & 3u) == 0u ? 0.18f : 0.32f + 0.20f * r) : 0.25f + 0.20f * r;
            Sb10Raised++;
            return sb10Rise;
        }

        // =====================================================================
        //  STEPS OVER A METRE: TWO FLIGHTS
        // =====================================================================
        /// <summary>From <paramref name="top"/> to a lawn 0.95 to 1.95 m lower: a flight, and before it a second one half as high, on a
        /// masonry block in the house's brick. False: not that high there, no room, no masonry.</summary>
        static bool Sb10TwoFlights(TileMeshes tm, Vector2 mid, Vector2 n, Vector2 along, float top)
        {
            const float run = 1.2f;
            if (!SmallBldg3On || !HmReady() || !Sb4Has(CityPropKit.StepsBrickRail) || !Sb4Has(CityPropKit.StepsConcrete5Rail)) return false;
            float g = float.MaxValue;
            for (int k = 0; k <= 4; k++) { Vector2 q = mid + n * (run * 0.5f * k); g = Mathf.Min(g, LatticeY(hwMap, q.x, q.y)); }
            float rise = top - g;
            if (rise <= 0.95f || rise > 1.95f || !HouseStepOffRoad(mid, n, along, 2f * run + 0.1f, 0.8f) || OnDriveway(mid + n * (2f * run), 0.6f)) return false;
            float half = rise * 0.5f, y = top - half;
            if (!Sb4FlightPiece(tm, mid, n, top, half, true)) return false;
            Vector2 a0 = mid - along * 0.75f, a1 = mid + along * 0.75f, f0 = a0 + n * run, f1 = a1 + n * run;
            Sb5Foundation(tm, f0, f1, g - 0.1f, y, n); Sb5Foundation(tm, a0, f0, g - 0.1f, y, -along); Sb5Foundation(tm, f1, a1, g - 0.1f, y, along);
            Sb4FlightPiece(tm, mid + n * run, n, y, half, true);
            sb4FlightPieces = 2;
            Sb10Flights2++;
            return true;
        }

        // =====================================================================
        //  SHRUBS ALONG THE FOUNDATION
        // =====================================================================
        /// <summary>The porch of the house being drawn, if it has one: its middle on the wall, its length and depth.</summary>
        static bool sb10Porch, sb10Later;
        static Vector2 sb10PorchM, sb10PorchN;
        static float sb10PorchW, sb10PorchD;

        /// <summary>The front wall of a gabled box, and the shrubs along it (and before its porch).</summary>
        static void Sb10BoxShrubs(TileMeshes tm, Vector2 c, Vector2 u, Vector2 v, float hu, float hv)
        {
            if (hwMap == null || proxyBuild || skylineBuild || houseUnitRow || !sb9Ok || 4f * hu * hv < 40f) return;
            Vector2 d = sb9Q - c; float dU = Vector2.Dot(d, u), dV = Vector2.Dot(d, v);
            if (Mathf.Abs(dV) >= Mathf.Abs(dU)) Sb10Shrubs(tm, c + v * (Mathf.Sign(dV) * hv), v * Mathf.Sign(dV), u, 2f * hu, sb5Gar);
            else Sb10Shrubs(tm, c + u * (Mathf.Sign(dU) * hu), u * Mathf.Sign(dU), v, 2f * hv, false);
        }

        /// <summary>A row of shrubs a metre apart, 0.6 m off the wall through <paramref name="m"/> (or off the porch before it), one kind
        /// for the most part, the ends a little fuller. The cards of the medians' beds: no collider, no new material.</summary>
        static void Sb10Shrubs(TileMeshes tm, Vector2 m, Vector2 n, Vector2 al, float W, bool gar)
        {
            if (!Sb10ShrubsOn || !MedianPlantsOn || hwMap == null || !HouseNearStreet(houseBrickAt)) return;
            uint h = Sb4Hash(m, 409u);
            if ((h & 15u) >= (HouseEraOf(m) == EraPrewar ? 10u : 13u)) return;
            bool porch = sb10Porch && Vector2.Dot(sb10PorchN, n) > 0.95f;
            float half = W * 0.5f - 0.3f, px = porch ? Vector2.Dot(sb10PorchM - m, al) : 0f, sx = porch ? sb15PorchX * Mathf.Sign(Vector2.Dot(sb15PorchAl, al)) : 0f;
            float door = float.IsNaN(sb5DoorAt.x) || Vector2.Dot(sb5DoorAt - m, n) < -0.2f ? float.NaN : Vector2.Dot(sb5DoorAt - m, al);
            int cells = Mathf.Max(2, Mathf.RoundToInt(2f * half / 1.05f));
            for (int i = 0; i <= cells; i++)
            {
                uint r = Sb4Hash(m + al * (i * 1.7f), 419u);
                if (i > 0 && i < cells && (r & 7u) == 0u) continue;
                float x = Mathf.Lerp(-half, half, i / (float)cells) + (((r >> 3) & 15u) / 15f - 0.5f) * 0.3f, off = 0.62f;
                if (porch && Mathf.Abs(x - px) < sb10PorchW * 0.5f + 0.5f)
                {
                    if (Mathf.Abs(x - px - sx) < 1.35f) continue;          // the porch's steps
                    off += sb10PorchD;
                }
                else if (Mathf.Abs(x - door) < 1.35f) continue;            // the door's (NaN: no door on this wall)
                Vector2 p = m + al * x + n * off;
                if (gar && Vector2.Dot(n, sb5GarN) > 0.9f) { float g = Vector2.Dot(p - sb5GarC, sb5GarU); if (g > sb5GarA - 0.45f && g < sb5GarB + 0.45f) continue; }
                if (OnDriveway(p, 0.5f)) continue;
                if (hwMap.NearestRoadPoint(p, 30f, false, out int ei, out _, out float rd) && rd < hwMap.edges[ei].width * 0.5f + 2.2f) continue;
                bool azalea = (((h >> 5) & 1u) == 0u) != (((r >> 7) & 3u) == 0u);
                float s = (azalea ? 0.50f : 0.44f) + 0.14f * (((r >> 9) & 15u) / 15f); if (i == 0 || i == cells) s *= 1.2f;
                CityUnderstory.Card(mpV, mpN, mpUV, mpT, L(p, LatticeY(hwMap, p.x, p.y), tm), azalea ? CityUnderstory.CellAzalea : CityUnderstory.CellInkberry, s, (r >> 13) % 180u);
                Sb10Shrub++;
            }
        }
    }
}
