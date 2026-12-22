using UnityEngine;

namespace PSXRacing.City
{
    /// <summary>
    /// SMALL BUILDINGS 5 (agent BLDGCLT, 2026-12-21): the faults a reader found in tonight's houses (REVIEW136's list; round 2's
    /// code), mended for the next bake behind the same switch, PSX_CITY_SMALLBLDG3:
    ///   - a garage door was laid over the front wall's windows and door, whose frames now stand proud of it: the garage's
    ///     place is decided before the walls, no window is cut where it stands, the front door takes a bay beside it, and a
    ///     house too short for a two-car door and its entrance gets a one-car door;
    ///   - at night a house's windows were all lit or all dark (the light's key is the texture repeat and a 23 m cell):
    ///     each window reads its own repeat of the same sheet;
    ///   - the cheap flat back window stood on the second street side of a corner house;
    ///   - soffits and porch ceilings wore a stretched corner of the shingle sheet: painted boards;
    ///   - townhouse and gable-porch doors were still the old painted cell: the panelled door in its surround;
    ///   - corner boards came a centimetre through the roof;
    ///   - every trim face was in the cars' collider: trim is drawn, never collided (the walls behind it are).
    /// (The black slot beside a pair of windows' post: Sb2Window, round 4.)
    /// </summary>
    public static partial class CityMeshes
    {
        // ---- the garage's place on the front wall, decided before the walls (EmitGableHouse) ----
        static bool sb5Gar, sb5LastGar;   // (LastGar: the house just drawn had one, at the same A, B: the lot house's porch)
        static Vector2 sb5GarN, sb5GarU, sb5GarC;
        static float sb5GarA, sb5GarB, sb5GarTop, sb5GarW;

        /// <summary>HouseBoxParts' own garage rule (its hash, its eras), asked before the walls are drawn.</summary>
        static void Sb5GarageBegin(Vector2 centre, Vector2 u, Vector2 v, float hu, float hv, float floor)
        {
            sb5Gar = false;
            if (!Sb3Here || !HousePartsOn || houseUnitRow || hwMap == null || float.IsNaN(floor) || 2f * hu < 10f) return;
            int era = HouseEraOf(centre);
            if (era == EraPrewar) return;
            uint h = HouseHash(Mathf.RoundToInt(centre.x * 2f), Mathf.RoundToInt(centre.y * 2f), 53u);
            if (((h >> 16) & 3u) == 0u || !hwMap.NearestRoadPoint(centre, 45f, true, out int ei, out float s, out _)) return;
            Vector2 to = (hwMap.edges[ei].PointAt(s) - centre).normalized;
            float dU = Vector2.Dot(to, u), dV = Vector2.Dot(to, v);
            if (Mathf.Abs(dV) < Mathf.Abs(dU)) return;
            sb5GarW = era == EraModern && 2f * hu >= 4.9f + 5.6f ? 4.9f : 2.7f;   // the door, an entrance and a window beside it
            float mid = (((h >> 18) & 1u) == 0u ? 1f : -1f) * (hu - 0.6f - sb5GarW * 0.5f);
            sb5GarA = mid - sb5GarW * 0.5f - 0.16f; sb5GarB = mid + sb5GarW * 0.5f + 0.16f;
            sb5GarN = v * Mathf.Sign(dV); sb5GarU = u; sb5GarC = centre; sb5GarTop = floor + 2.45f;
            sb5Gar = true;
        }

        /// <summary>Would an opening p0..p1 (sill <paramref name="ws"/>) on the wall facing <paramref name="n"/> stand behind the garage door?</summary>
        static bool Sb5InGarage(Vector2 p0, Vector2 p1, float ws, Vector2 n)
        {
            if (!sb5Gar || ws > sb5GarTop || Vector2.Dot(n, sb5GarN) < 0.9f) return false;
            float a = Vector2.Dot(p0 - sb5GarC, sb5GarU), b = Vector2.Dot(p1 - sb5GarC, sb5GarU);
            if (a > b) { float t = a; a = b; b = t; }
            return b + 0.16f > sb5GarA && a - 0.16f < sb5GarB;
        }

        /// <summary>The bay line (along u from the centre) the front door takes: the one nearest the middle clear of the garage door;
        /// NaN when none is.</summary>
        static float Sb5DoorLine(float hu, int bays, Vector2 n)
        {
            float W = 2f * hu, mid = -hu + (bays / 2) * (W / bays);
            if (!sb5Gar || Vector2.Dot(n, sb5GarN) < 0.9f) return mid;
            float best = float.NaN, bestD = float.MaxValue;
            for (int k = 1; k < bays; k++)
            {
                float x = -hu + k * (W / bays);
                if (x + 0.70f > sb5GarA && x - 0.70f < sb5GarB) continue;
                float d = Mathf.Abs(x - mid);
                if (d < bestD) { bestD = d; best = x; }
            }
            return best;
        }

        /// <summary>A whole number for a window's U: the same picture of the repeating sheet, its own key for the night's lights.</summary>
        static float Sb5Key(Vector2 p) => Sb3Here ? (float)((Sb4Hash(p, 367u) >> 5) % 13u) : 0f;

        /// <summary>Does a street run in front of this wall (within 26 m, squarely enough to be looked at from it)? The corner house's
        /// second front, which the nearest-street rule missed.</summary>
        static bool Sb5StreetBefore(Vector2 mid, Vector2 n)
        {
            if (!Sb3Here || hwMap == null) return false;
            if (!hwMap.NearestRoadPoint(mid + n * 12f, 14f, true, out int ei, out float s, out _)) return false;
            Vector2 d = hwMap.edges[ei].PointAt(s) - mid;
            return d.sqrMagnitude > 0.01f && Vector2.Dot(d.normalized, n) > 0.7f;
        }

        /// <summary>The underside of an eave, a rake or a porch roof: painted boards (else the roof sheet's stretched corner, as it was).</summary>
        static void HouseUnder(Bucket roof, TileMeshes tm, Vector3 a, Vector3 b, Vector3 c, Vector3 d)
        {
            if (!Sb3Here) { roof.Down(a, b, c, d, new Vector2(0f, 0f), new Vector2(0.1f, 0f), new Vector2(0.1f, 0.1f), new Vector2(0f, 0.1f)); return; }
            var keep = Bucket.Tint; Bucket.Tint = Sb2White;
            Sb2Trim(tm, a, b, c, d, Vector3.down);
            Bucket.Tint = keep;
        }
    }
}
