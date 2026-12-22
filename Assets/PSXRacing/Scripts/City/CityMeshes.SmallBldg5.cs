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
        /// (REVIEW136: by its sill's height too - the light's key holds no height, so the windows of two storeys, one over the other,
        /// were always lit or dark together.)
        static float Sb5Key(Vector2 p, float ws) => Sb3Here ? (float)((Sb4Hash(p, 367u + 977u * (uint)Mathf.Max(0, Mathf.RoundToInt(ws + 500f))) >> 5) % 13u) : 0f;

        /// <summary>Does a street run in front of this wall (within 26 m, squarely enough to be looked at from it)? The corner house's
        /// second front, which the nearest-street rule missed.</summary>
        static bool Sb5StreetBefore(Vector2 mid, Vector2 n)
        {
            if (!Sb3Here || hwMap == null) return false;
            if (!hwMap.NearestRoadPoint(mid + n * 12f, 14f, true, out int ei, out float s, out _)) return false;
            Vector2 d = hwMap.edges[ei].PointAt(s) - mid;
            return d.sqrMagnitude > 0.01f && Vector2.Dot(d.normalized, n) > 0.7f;
        }

        // ---- round 6: what r6's pictures showed ----
        /// <summary>The canopy's height over each run of the strip centre being drawn (stepRuns), the run being drawn, the height just drawn.</summary>
        static readonly System.Collections.Generic.List<float> sb5CanY = new System.Collections.Generic.List<float>();
        static int sb5RunAt = -1;
        static float sb5CanopyY = float.NaN;

        /// <summary>One canopy height for neighbouring runs whose floors lie within 1.2 m (the highest one's): the walk steps down
        /// under a level canopy, as it does at a real strip centre; past that the canopy steps too.</summary>
        static void Sb5CanopyLevels()
        {
            sb5CanY.Clear(); sb5RunAt = -1; sb5CanopyY = float.NaN;
            for (int i = 0; i < stepRuns.Count;)
            {
                float lo = stepRuns[i].rf, hi = lo, y = float.MinValue; int j = i;
                for (; j < stepRuns.Count; j++)
                {
                    float l2 = Mathf.Min(lo, stepRuns[j].rf), h2 = Mathf.Max(hi, stepRuns[j].rf);
                    if (h2 - l2 > 1.2f) break;
                    lo = l2; hi = h2;
                    y = Mathf.Max(y, Mathf.Min(stepRuns[j].rf + 3.05f, stepRuns[j].rTop - 0.95f));
                }
                for (; i < j; i++) sb5CanY.Add(y);
            }
        }

        /// <summary>The front door of the house being drawn (its foot's place on the wall), and whether it is on a gable end.</summary>
        static Vector2 sb5DoorAt = new Vector2(float.NaN, 0f);
        static bool sb5GableDoor;
        public static int Sb5GableDoors, Sb5OutDoors, Sb5LowPorches;

        /// <summary>A house whose END faces its street has its front door there, not on the long side wall. False: no room for a
        /// door on that end beside its window (the long wall's door stays).</summary>
        static bool Sb5DoorOnGable(TileMeshes tm, Vector2 centre, Vector2 u, Vector2 v, float hu, float hv, float sg, float y0, float floor, float eave)
        {
            float W = 2f * hv;
            int bays = W < HouseMinWinWallM ? 0 : Mathf.Max(1, Mathf.RoundToInt(W / HouseBayM));
            float x;
            if (bays >= 2) x = -hv + (bays / 2) * (W / bays);
            else if (bays == 1 && W >= 5.2f)
            {
                float win = W * (HouseWinU1 - HouseWinU0) * 0.5f + Sb2CasingW;
                x = (win + hv - Sb2CornerW) * 0.5f * ((Sb4Hash(centre, 379u) & 1u) == 0u ? 1f : -1f);
            }
            else return false;
            Vector2 n = u * sg, mid = centre + n * hu + v * x;
            int before = tm.props.Count;
            HouseDoorAt(tm, mid, n, v, y0, floor, eave);
            if (tm.props.Count > before) sb4DoorSteps = tm.props.Count - 1;   // (a porch over it takes them away)
            sb5DoorAt = mid; sb5GableDoor = true;
            Sb5GableDoors++;
            return true;
        }

        /// <summary>A house box too low for a storey of windows (a garage or a shed on its lot) stood as a blank box: the wall that
        /// looks at the street gets a garage door as tall as fits, the side walls seen from the street a small window.</summary>
        static void Sb5Outbuilding(TileMeshes tm, Vector2 centre, Vector2 u, Vector2 v, float hu, float hv, float floor, float eave)
        {
            if (!Sb3Here || hwMap == null || float.IsNaN(floor) || houseUnitRow) return;
            float avail = eave - floor;
            if (avail >= HouseMinStoreyM || avail < 1.85f) return;
            if (!hwMap.NearestRoadPoint(centre, 45f, true, out int ei, out float s, out _)) return;
            Vector2 to = (hwMap.edges[ei].PointAt(s) - centre).normalized;
            int at = -1; float best = 0.2f;
            for (int k = 0; k < 4; k++)
            {
                Vector2 nk = k == 0 ? v : k == 1 ? u : k == 2 ? -v : -u; float wk = 2f * ((k & 1) == 0 ? hu : hv);
                float d = Vector2.Dot(nk, to);
                if (wk >= 3.0f && d > best) { best = d; at = k; }
            }
            if (at < 0) return;
            var keep = Bucket.Tint;
            for (int k = 0; k < 4; k++)
            {
                Vector2 n = k == 0 ? v : k == 1 ? u : k == 2 ? -v : -u, al = (k & 1) == 0 ? u : v;
                float W = 2f * ((k & 1) == 0 ? hu : hv);
                Vector2 m = centre + n * ((k & 1) == 0 ? hv : hu);
                if (k == at)
                {
                    float gw = W >= 6.0f ? 4.9f : Mathf.Min(2.7f, W - 0.4f);
                    Vector2 a = m - al * (gw * 0.5f), c = m + al * (gw * 0.5f);
                    float foot = float.MaxValue;
                    for (int i = 0; i <= 4; i++) { var p = Vector2.Lerp(a, c, i / 4f); foot = Mathf.Min(foot, LatticeY(hwMap, p.x, p.y)); }
                    foot = Mathf.Max(foot, floor - 0.6f) - 0.05f;
                    float H = Mathf.Min(2.2f, eave - 0.2f - foot);
                    if (H < 1.7f) continue;
                    Sb2GarageDoor(tm, a, c, foot, n, al, H);
                    Sb5OutDoors++;
                }
                else if (W >= 2.8f && Sb2SeenFromStreet(n))
                {
                    float ws = floor + 0.95f, we = Mathf.Min(floor + 1.7f, eave - 0.22f);
                    if (we < ws + 0.5f || LatticeY(hwMap, m.x, m.y) > ws - 0.15f) continue;
                    Sb2FlatWindow(tm, m - al * 0.4f, m + al * 0.4f, ws, we, n);
                }
            }
            Bucket.Tint = keep;
        }

        /// <summary>A house's (or a porch deck's) foundation in the house's own brick or stone (its chimney's), not the roof
        /// concrete, which read as dark pebbles. False: no masonry here.</summary>
        static bool Sb5Foundation(TileMeshes tm, Vector2 a, Vector2 c, float y0, float y1, Vector2 n)
        {
            if (!Sb3Here || !HmReady()) return false;
            var m = HouseMixOf(houseBrickAt);
            var keep = Bucket.Tint; bool on = Bucket.FacOn; Bucket.FacOn = false; Bucket.Tint = m.chimTint;
            HmPlain(tm, m.chim, a, c, y0, y1, n, y1, 0f);
            Bucket.Tint = keep; Bucket.FacOn = on;
            return true;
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
