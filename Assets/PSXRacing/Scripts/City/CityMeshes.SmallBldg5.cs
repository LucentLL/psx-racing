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
            Vector2 to = (Sb9To(centre, hwMap.edges[ei].PointAt(s)) - centre).normalized;
            float dU = Vector2.Dot(to, u), dV = Vector2.Dot(to, v);
            if (Mathf.Abs(dV) < Mathf.Abs(dU)) return;
            sb5GarW = era == EraModern && 2f * hu >= 4.9f + 5.6f ? 4.9f : 2.7f;   // the door, an entrance and a window beside it
            // (round 9: at the end of the house's own driveway - it stood at either end by a coin, over lawn, and on houses with none)
            if (!sb9Drive) return;
            float lim = hu - 0.6f - sb5GarW * 0.5f, dT = Vector2.Dot(sb9Target - centre, u);
            float mid = Mathf.Abs(dT) > lim - 1.2f ? lim * Mathf.Sign(dT) : dT;
            sb5GarA = mid - sb5GarW * 0.5f - 0.16f; sb5GarB = mid + sb5GarW * 0.5f + 0.16f;
            sb5GarN = v * Mathf.Sign(dV); sb5GarU = u; sb5GarC = centre; sb5GarTop = floor - sb10Rise + 2.45f;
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
        static float Sb5Key(Vector2 p, float ws) => Sb3Here || flatNow != null ? (float)((Sb4Hash(p, 367u + 977u * (uint)Mathf.Max(0, Mathf.RoundToInt(ws + 500f))) >> 5) % 13u) : 0f;

        /// <summary>Does a street run in front of this wall (within 26 m, squarely enough to be looked at from it)? The corner house's
        /// second front, which the nearest-street rule missed.</summary>
        static bool Sb5StreetBefore(Vector2 mid, Vector2 n)
        {
            if (!Sb3Here || hwMap == null) return false;
            if (!hwMap.NearestRoadPoint(mid + n * 12f, 14f, true, out int ei, out float s, out _)) return false;
            Vector2 d = hwMap.edges[ei].PointAt(s) - mid;
            return d.sqrMagnitude > 0.01f && Vector2.Dot(d.normalized, n) > 0.7f;
        }

        // ---- round 9: which street a house fronts on, and a front door for every house ----
        // (r8's pictures of the mill village: houses between two streets had their door on the back one; gable ends under 5.2 m and
        // every house on a plan of its own - an L, a T - had no door anywhere)
        static Vector2 sb9At = new Vector2(float.NaN, 0f), sb9Q;
        static bool sb9Ok, sb9Drive;
        static Vector2 sb9Target;   // where its driveway ends
        /// <summary>The point on its street the house being drawn faces (its own driveway's, Sb9Begin), else <paramref name="q"/>.</summary>
        static Vector2 Sb9To(Vector2 c, Vector2 q) => Sb3Here && sb9Ok && c == sb9At ? sb9Q : q;

        // the front end of a narrow house: its door and its one window side by side
        static bool sb9End;
        static Vector2 sb9EndN, sb9WinAt, sb9DoorAt;
        static float sb9WinHalf, sb9EndFloor;
        public static int Sb9Drives, Sb9Ends, Sb9PolyDoors, Sb9PolyNone;

        /// <summary>Before a gabled box's walls: its street - the one its driveway runs to, else the nearest - and, on a front end
        /// of one bay, the places of the door and the window.</summary>
        static void Sb9Begin(Vector2 c, Vector2 u, Vector2 v, float hu, float hv, float floor, float eave)
        {
            sb9At = c; sb9Ok = sb9Drive = false; sb9End = false;
            if (!Sb3Here || hwMap == null || proxyBuild || float.IsNaN(floor) || houseUnitRow) return;
            if (!Sb9Street(c, u, v, hu, hv)) return;
            Vector2 d = sb9Q - c; float dU = Vector2.Dot(d, u);
            if (Mathf.Abs(dU) <= Mathf.Abs(Vector2.Dot(d, v))) return;
            Vector2 n = u * Mathf.Sign(dU);
            Sb9Lay(c + n * hu, v, n, 2f * hv, floor, eave);
        }

        /// <summary>sb9Q for the box at <paramref name="c"/>: straight out to the mouth of the driveway that ends at it, else the
        /// nearest street's point within 60 m.</summary>
        static bool Sb9Street(Vector2 c, Vector2 u, Vector2 v, float hu, float hv)
        {
            float best = 1.5f; sb9Ok = sb9Drive = false;
            foreach (var d in tileDrives)
            {
                if (d.toLot) continue;
                Vector2 r = d.target - c;
                float o = Mathf.Max(Mathf.Abs(Vector2.Dot(r, u)) - hu, Mathf.Abs(Vector2.Dot(r, v)) - hv);
                if (o >= best) continue;
                Vector2 n = d.nrm.normalized; float k = Vector2.Dot(d.foot - c, n);
                if (Mathf.Abs(k) < 2f) continue;
                best = o; sb9Q = c + n * k; sb9Ok = sb9Drive = true; sb9Target = d.target;
            }
            if (sb9Ok) { Sb9Drives++; return true; }
            if (!hwMap.NearestRoadPoint(c, 60f, true, out int ei, out float s, out _)) return false;
            sb9Q = hwMap.edges[ei].PointAt(s); sb9Ok = true;
            return true;
        }

        /// <summary>The door and the window of a front wall of one bay (its middle <paramref name="m"/>, running along
        /// <paramref name="al"/>, facing <paramref name="n"/>, <paramref name="W"/> wide), with even gaps: sb9DoorAt, sb9WinAt.</summary>
        static void Sb9Lay(Vector2 m, Vector2 al, Vector2 n, float W, float floor, float eave)
        {
            int bays = W < HouseMinWinWallM ? 0 : Mathf.Max(1, Mathf.RoundToInt(W / HouseBayM));
            if (bays != 1 || W < 3.9f) return;
            const float dw = 0.635f;   // half the door's surround
            float free = W - 2f * (Sb2CornerW + dw), win = Mathf.Min(W * (HouseWinU1 - HouseWinU0), free - 2f * Sb2CasingW - 3f * 0.26f);
            if (win < 0.9f) return;
            float gap = (free - win - 2f * Sb2CasingW) / 3f, sd = (Sb4Hash(m, 379u) & 1u) == 0u ? 1f : -1f, h = W * 0.5f - Sb2CornerW - gap;
            Vector2 door = m + al * (sd * (h - dw));
            if (!Sb9Foot(door, al, floor, eave)) return;
            sb9DoorAt = door; sb9WinAt = m - al * (sd * (h - Sb2CasingW - win * 0.5f)); sb9WinHalf = win * 0.5f;
            sb9EndN = n; sb9EndFloor = floor; sb9End = true;
            Sb9Ends++;
        }

        /// <summary>Is there height for a door at <paramref name="p"/> between the drawn ground (or the floor) and the eave?</summary>
        static bool Sb9Foot(Vector2 p, Vector2 al, float floor, float eave)
        {
            float foot = floor;
            for (int k = -2; k <= 2; k++) { var q = p + al * (0.2375f * k); foot = Mathf.Max(foot, LatticeY(hwMap, q.x, q.y) + 0.04f); }
            return foot + 2.05f <= eave - 0.2f;
        }

        /// <summary>One window of a wall that starts at <paramref name="a"/>: beside the door on a front end of one bay (Sb9Lay).</summary>
        static bool Sb9Bay(Vector2 a, Vector2 dir, int bays, float ws, Vector2 n, ref float xm, ref float half)
        {
            if (!sb9End || bays != 1 || !Sb3Here || ws > sb9EndFloor + 2.3f || Vector2.Dot(n, sb9EndN) < 0.95f || Mathf.Abs(Vector2.Dot(sb9WinAt - a, n)) > 0.06f) return false;
            xm = Vector2.Dot(sb9WinAt - a, dir); half = sb9WinHalf;
            return true;
        }

        /// <summary>A house on a plan of its own (not a box): the wall its front door goes in, chosen before the walls are drawn - of
        /// those that face its street, a wide one well forward. False: none has room for a door.</summary>
        static bool Sb9PolyBegin(CityMap.Footprint f, System.Collections.Generic.List<Vector2> poly, float floor, float eave)
        {
            sb9At = f.centre; sb9Ok = false; sb9End = false; sb9Poly = false;
            if (!Sb3Here || hwMap == null || proxyBuild || skylineBuild || float.IsNaN(floor)) return false;
            Vector2 u = f.u.sqrMagnitude > 0.5f ? f.u.normalized : Vector2.right, v = new Vector2(-u.y, u.x);
            if (!Sb9Street(f.centre, u, v, f.hu, f.hv)) return false;
            Vector2 to = (sb9Q - f.centre).normalized;
            int at = -1; float best = float.MinValue;
            for (int i = 0; i < poly.Count; i++)
            {
                Vector2 a = poly[i], d = poly[(i + 1) % poly.Count] - a; float W = d.magnitude;
                if (W < 3.9f) continue;
                Vector2 n = new Vector2(d.y, -d.x) / W, al = d / W;
                if (Vector2.Dot(n, to) < 0.6f) continue;
                int bays = Mathf.Max(1, Mathf.RoundToInt(W / HouseBayM));
                Vector2 m = a + d * 0.5f, p = bays >= 2 ? a + al * ((bays / 2) * (W / bays)) : m;
                if (!Sb9Foot(p, al, floor, eave)) continue;
                float sc = Mathf.Min(W, 9f) + 0.9f * Vector2.Dot(m - f.centre, to);
                if (sc > best) { best = sc; at = i; }
            }
            if (at < 0) { Sb9PolyNone++; return false; }
            Vector2 a1 = poly[at], d1 = poly[(at + 1) % poly.Count] - a1; float W1 = d1.magnitude;
            sb9PolyN = new Vector2(d1.y, -d1.x) / W1; sb9PolyAl = d1 / W1; sb9PolyM = a1 + d1 * 0.5f; sb9PolyW = W1;
            int b1 = Mathf.Max(1, Mathf.RoundToInt(W1 / HouseBayM));
            if (b1 >= 2) sb9DoorAt = a1 + sb9PolyAl * ((b1 / 2) * (W1 / b1));
            else { Sb9Lay(a1 + d1 * 0.5f, sb9PolyAl, sb9PolyN, W1, floor, eave); if (!sb9End) { Sb9PolyNone++; return false; } }
            sb9Poly = true;
            return true;
        }
        static bool sb9Poly;
        static Vector2 sb9PolyN, sb9PolyAl, sb9PolyM;
        static float sb9PolyW;

        /// <summary>That door, once the walls stand.</summary>
        static void Sb9PolyDoor(TileMeshes tm, float y0, float floor, float eave)
        {
            if (sb9Poly)
            {
                HouseDoorAt(tm, sb9DoorAt, sb9PolyN, sb9PolyAl, y0, floor, eave); sb5DoorAt = sb9DoorAt; Sb9PolyDoors++;
                sb10Porch = false; Sb10Shrubs(tm, sb9PolyM, sb9PolyN, sb9PolyAl, sb9PolyW, false);   // SMALL BUILDINGS 10
            }
            sb9Poly = false; sb9End = false;
        }

        /// <summary>A porch's floor: painted boards from the wall (<paramref name="a0"/>..<paramref name="a1"/>) out to its edge.</summary>
        static void Sb9Boards(TileMeshes tm, Vector2 a0, Vector2 a1, Vector2 n, float depth, float y)
        {
            var keep = Bucket.Tint; Bucket.Tint = new Color32(TintByte(0.66f), TintByte(0.68f), TintByte(0.70f), 0);
            float W = Vector2.Distance(a0, a1); Vector2 al = (a1 - a0) / W; float ud = depth / Sb2SidU;
            for (float x = 0f; x < W - 0.01f; x += Sb2SidV)
            {
                float x1 = Mathf.Min(W, x + Sb2SidV), v1 = Sb2SidV0 + (x1 - x) / Sb2SidV * (Sb2SidV1 - Sb2SidV0);
                Vector2 p = a0 + al * x, q = a0 + al * x1;
                Sb2Face(Sb2B, L(p, y, tm), L(q, y, tm), L(q + n * depth, y, tm), L(p + n * depth, y, tm), Vector3.up,
                        new Vector2(0f, Sb2SidV0), new Vector2(0f, v1), new Vector2(ud, v1), new Vector2(ud, Sb2SidV0));
            }
            Bucket.Tint = keep;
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

        /// <summary>Counted, with the first forty places in the log: a box the size of a house within 45 m of a street that got no front door.</summary>
        static void Sb9DoorCheck(Vector2 c, float hu, float hv, float walls)
        {
            if (hwMap == null || float.IsNaN(walls) || houseUnitRow || walls < 2.35f || 4f * hu * hv < 40f || !HouseNearStreet(c)) return;
            if (Sb9NoDoor++ < 40) sb9NoDoorAt.Append($" ({c.x:0},{c.y:0} {2f * hu:0.0}x{2f * hv:0.0} m, walls {walls:0.0})");
        }
        public static int Sb9NoDoor;
        static readonly System.Text.StringBuilder sb9NoDoorAt = new System.Text.StringBuilder();
        public static string Sb9NoDoorAt => sb9NoDoorAt.ToString();

        /// <summary>Round 9: how much higher a one-storey house's eave (and its roof) stands. The map's one-storey house (3.6 m, 5,819 of
        /// the city's 26,079) had its eave 2.45 m over the lawn, a garage's height: the windows touched the soffit and no porch roof fitted
        /// under it. A house stands on a crawl space or a slab: 2.9 m. Not the sheds (under 2.35 m or 40 m2). The far copy too.</summary>
        static float Sb9Lift(CityMap.Footprint f)
        {
            if (!SmallBldg3On || !SmallBldg2On || (skylineBuild && !proxyBuild)) return 0f;
            float e = f.h * 0.68f;
            return e < 2.35f || e >= 2.9f || 4f * f.hu * f.hv < 40f ? 0f : 2.9f - e;
        }

        /// <summary>A house whose END faces its street has its front door there, not on the long side wall. False: no room for a
        /// door on that end beside its window (the long wall's door stays).</summary>
        static bool Sb5DoorOnGable(TileMeshes tm, Vector2 centre, Vector2 u, Vector2 v, float hu, float hv, float sg, float y0, float floor, float eave)
        {
            float W = 2f * hv;
            int bays = W < HouseMinWinWallM ? 0 : Mathf.Max(1, Mathf.RoundToInt(W / HouseBayM));
            float x;
            if (bays >= 2) x = -hv + (bays / 2) * (W / bays);
            else if (sb9End) x = Vector2.Dot(sb9DoorAt - centre, v);   // (round 9: Sb9Lay gave it its place beside the window)
            else return false;
            Vector2 n = u * sg, mid = centre + n * hu + v * x;
            if (!Sb9Foot(mid, v, floor, eave)) return false;
            int before = tm.props.Count;
            HouseDoorAt(tm, mid, n, v, y0, floor, eave);
            if (tm.props.Count > before) { sb4DoorSteps = tm.props.Count - 1; sb4DoorPieces = sb4FlightPieces; }   // (a porch over it takes them away)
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

        // ---- round 9: the covered walk's slab ----
        /// <summary>The first bay (of the whole front) of the run being drawn.</summary>
        static int sb9Bay0;
        struct Sb9WalkRun { public Vector2 a, c, n; public float floor; }
        static readonly System.Collections.Generic.List<Sb9WalkRun> sb9Walks = new System.Collections.Generic.List<Sb9WalkRun>();
        static readonly float[] sb9WalkD = { 0.3f, 0.9f, 1.5f, 2.1f, Sb9WalkDeepM };
        /// <summary>The walk reaches past the canopy's columns (their middle 2.15 m out), a kerb's height over the lot.</summary>
        const float Sb9WalkDeepM = 2.65f, Sb9WalkUpM = 0.165f;
        public static float Sb9WalkLen;

        /// <summary>The covered walk along a..c gets its slab at the end of the tile's build (<see cref="Sb9FlushWalks"/>).</summary>
        static void Sb9QueueWalk(Vector2 a, Vector2 c, Vector2 n, float floor)
        {
            if (inBuild && !skylineBuild && !proxyBuild) sb9Walks.Add(new Sb9WalkRun { a = a, c = c, n = n, floor = floor });
        }

        static readonly System.Collections.Generic.List<(Vector2 m, Vector2 n, Vector2 t, float half)> sb9Ent = new System.Collections.Generic.List<(Vector2, Vector2, Vector2, float)>();
        static readonly System.Collections.Generic.List<CityHouses.Driveway> sb9Drv = new System.Collections.Generic.List<CityHouses.Driveway>(16);
        static void Sb9EntrancesBy(CityMap map, Vector2 c, float r)
        {
            sb9Ent.Clear();
            // (12-23: and none across a driveway's first 12 m: 25 of them met the walk's side, 17 to 35 cm high)
            if (CityHouses.DrivewaysOn)
            {
                sb9Drv.Clear(); CityHouses.DrivewaysNearBound(map, c - Vector2.one * (r + 12f), c + Vector2.one * (r + 12f), sb9Drv);
                foreach (var d in sb9Drv) if (!d.toLot) sb9Ent.Add((d.foot, d.nrm, new Vector2(-d.nrm.y, d.nrm.x), 0.5f * (d.quad[1] - d.quad[0]).magnitude));
            }
            if (map.lotEntrances == null) return;
            foreach (var en in map.lotEntrances)
            {
                var e = map.edges[en.edge]; var q = e.PointAt(Mathf.Clamp(en.s, 0f, e.length)) - c; if (q.sqrMagnitude > (r + 20f) * (r + 20f)) continue;
                LotEntFrame(e, en.s, en.side, out var m, out var n, out var t); sb9Ent.Add((m, n, t, en.half));
            }
        }
        /// <summary>In the first 12 m of a lot's entrance, over its width.</summary>
        static bool Sb9InEntrance(Vector2 p)
        {
            foreach (var g in sb9Ent) { var q = p - g.m; float d = Vector2.Dot(q, g.n); if (d > -1f && d < 12f && Mathf.Abs(Vector2.Dot(q, g.t)) < g.half + 0.3f) return true; }
            return false;
        }

        /// <summary>The slabs: r8 stood the canopy's columns on the lot's asphalt, outside the lot's own kerb. A concrete walk from the
        /// shops out past the columns, its top a 6 in kerb over the lot and with the lot's fall, a face down to the lot along its edge
        /// and at its ends. It covers the lot's kerb where that runs under the canopy. None over a street or its walk, past the tile's
        /// drawn ground, or where the lot stands higher than the shops' floor. Floors and doors stay as they are.</summary>
        static void Sb9FlushWalks(CityMap map, TileMeshes tm)
        {
            if (!SmallBldg3StripOn || !SmallBldg2On || skylineBuild || proxyBuild) { sb9Walks.Clear(); return; }
            if (sb9Walks.Count == 0) { Sb10Lots(map, tm); return; }   // (SMALL BUILDINGS 12: cars in a mapped lot of a tile without a strip)
            var bk = buckets[(int)Slot.Pavement].Count > 0 ? buckets[(int)Slot.Pavement] : buckets[(int)Slot.Concrete].Count > 0 ? buckets[(int)Slot.Concrete] : null;
            bool keepNc = Bucket.NoCollide; Bucket.NoCollide = false;
            const float TexM = 6f, InM = 0.05f, SinkM = 0.05f;
            Vector2 UV(Vector2 w) => new Vector2(w.x / TexM, w.y / TexM);
            if (bk != null)   // (no new submesh for it: no new draw)
            foreach (var w in sb9Walks)
            {
                float len = Vector2.Distance(w.a, w.c);
                if (len < 0.5f) continue;
                Sb9EntrancesBy(map, (w.a + w.c) * 0.5f, len * 0.5f + 20f);
                Vector2 dir = (w.c - w.a) / len, n = w.n;
                Vector3 N = new Vector3(n.x, 0f, n.y), D = new Vector3(dir.x, 0f, dir.y);
                int k = Mathf.Max(1, Mathf.CeilToInt(len / 1.5f));
                float Top(Vector2 p)
                {
                    float hi = float.NegativeInfinity;
                    foreach (float d in sb9WalkD)
                    {
                        Vector2 q = p + n * d;
                        if (Sb9InEntrance(q)) return float.NaN;   // (12-23: no kerb across a lot's entrance)
                        float g = Sb12D(map, q, out bool drawn), lat = LatticeY(map, q.x, q.y);
                        if (!drawn || d > 2f && g > lat + 0.06f) return float.NaN;   // (the tile's edge; a street's walk, an island)
                        hi = Mathf.Max(hi, Mathf.Max(g + 0.01f, lat + Sb9WalkUpM));
                    }
                    if (hi > w.floor + 0.21f) return float.NaN;
                    Vector2 o = p + n * Sb9WalkDeepM;
                    if (map.NearestRoadPoint(o, 30f, false, out int ei, out _, out float rd) && rd < map.edges[ei].width * 0.5f + 1f) return float.NaN;
                    return Mathf.Max(hi, Mathf.Min(w.floor, hi + 0.30f));
                }
                float Foot(Vector2 q, float top) => Mathf.Min(Sb12D(map, q), top) - SinkM;
                void End(Vector2 p, float top, Vector3 f)
                {
                    Vector2 e0 = p - n * InM, e1 = p + n * Sb9WalkDeepM; float y0 = Foot(p + n * 0.3f, top), y1 = Foot(e1, top), u1 = (Sb9WalkDeepM + InM) / TexM;
                    bk.Face(L(e0, y0, tm), L(e0, top, tm), L(e1, top, tm), L(e1, y1, tm), f,
                            new Vector2(0f, (top - y0) / TexM), Vector2.zero, new Vector2(u1, 0f), new Vector2(u1, (top - y1) / TexM));
                }
                Vector2 p0 = w.a; float t0 = Top(p0); bool on = false;
                for (int j = 1; j <= k; j++)
                {
                    Vector2 p1 = Vector2.Lerp(w.a, w.c, j / (float)k); float t1 = Top(p1);
                    bool here = !float.IsNaN(t0) && !float.IsNaN(t1);
                    if (here)
                    {
                        if (!on) { End(p0, t0, -D); Sb12Slabs++; }
                        Vector2 a0 = p0 - n * InM, a1 = p0 + n * Sb9WalkDeepM, c0 = p1 - n * InM, c1 = p1 + n * Sb9WalkDeepM;
                        bk.Up(L(a0, t0, tm), L(a1, t0, tm), L(c1, t1, tm), L(c0, t1, tm), UV(a0), UV(a1), UV(c1), UV(c0));
                        float f0 = Foot(a1, t0), f1 = Foot(c1, t1), u0 = (j - 1) * len / k / TexM, u1 = j * len / k / TexM;
                        bk.Face(L(a1, f0, tm), L(a1, t0, tm), L(c1, t1, tm), L(c1, f1, tm), N,
                                new Vector2(u0, (t0 - f0) / TexM), new Vector2(u0, 0f), new Vector2(u1, 0f), new Vector2(u1, (t1 - f1) / TexM));
                        Sb9WalkLen += len / k;
                    }
                    else if (on) End(p0, t0, D);
                    on = here; p0 = p1; t0 = t1;
                }
                if (on) End(p0, t0, D);
            }
            Bucket.NoCollide = keepNc;
            Sb10Lots(map, tm);   // SMALL BUILDINGS 10: the lot before them
            sb9Walks.Clear();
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
