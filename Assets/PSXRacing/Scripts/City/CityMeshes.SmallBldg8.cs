using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.City
{
    /// <summary>
    /// SMALL BUILDINGS 12 (agent BLDGCLT, 2026-12-23), after the five street-photo places from the driver's seat:
    ///   letter s  - the covered walks' slabs, the painted stalls and the parked cars get a read of the drawn ground of their own. They
    ///               hung on another round's switch (PSX_CITY_FLOORFIX_DRAWN), off in every build, so none was ever drawn. A bake now
    ///               says how many it drew and FAILS when any of them is none (<see cref="Sb12BakeCheck"/>);
    ///             - cars in every mapped lot's stalls, more of them near a building;
    ///             - a store's front is every wall of the side that looks at its best street or lot, not one edge of its plan;
    ///   letter h  - the mill villages' small frame houses (NoDa, Belmont, Villa Heights, Optimist Park; Hoskins): one storey under a
    ///               steep hip or gable with one or two front gables, a porch across the whole front;
    ///             - the old districts by place, not by one distance from the Square;
    ///             - no condenser on a side that faces a street.
    /// </summary>
    public static partial class CityMeshes
    {
        // =====================================================================
        //  THE DRAWN GROUND (letter s)
        // =====================================================================
        /// <summary>The tile's drawn ground at p for the walks, the stalls and the cars: the highest drawn surface up to 3 m over the
        /// model, else the model (<paramref name="drawn"/> false). It never moves a floor (that is FrontD, another round's switch).</summary>
        static float Sb12D(CityMap map, Vector2 p, out bool drawn)
        {
            drawn = false;
            float m = FrontY(map, p);
            if (!inBuild || skylineBuild || proxyBuild || !SmallBldg3StripOn) return m;
            if (!FdTop(p, m + FdOverM, out float y)) return m;
            drawn = true;
            return y;
        }
        static float Sb12D(CityMap map, Vector2 p) => Sb12D(map, p, out _);

        /// <summary>Must this tile's drawn ground be gathered before its lots' kerbs are laid (letter s)? A shop's footprint or a mapped lot.</summary>
        static bool Sb12Gather(CityMap map, Dictionary<long, List<CityBuildings.B>> buildings, int tx, int tz)
        {
            if (!SmallBldg3StripOn || skylineBuild || proxyBuild) return false;
            if (LotsOn && map.lots != null) { EnsureLots(map); var l = LotsInTile(map, tx, tz); if (l != null && l.Count > 0) return true; }
            return FloorDrawnTileWants(map, buildings, tx, tz);
        }

        // =====================================================================
        //  WHAT A BAKE DREW
        // =====================================================================
        public static int Sb12Slabs;
        public static void Sb12Reset() { Sb12Slabs = 0; Sb9WalkLen = 0f; Sb10Fronts = Sb10StallCount = Sb10YardCars = Sb10LotCars = Sb15Stalls = Sb15Cars = Sb15Areas = Sb15Vans = Sb15ByWall = 0; Sb12MillHouses = Sb12MillPorches = Sb12MillGableN = 0; }

        /// <summary>The bake's one line, and whether it holds: with letter s on and <paramref name="tiles"/> tiles built (a bake of the
        /// city, not a handful), no slab, no stall or no parked car at all is a fault, not a result.</summary>
        public static bool Sb12BakeCheck(int tiles, out string line)
        {
            line = $"lots: {Sb12Slabs} covered-walk slabs ({Sb9WalkLen:0} m), {Sb10StallCount} stalls painted before {Sb10Fronts} fronts, {Sb10YardCars + Sb10LotCars} parked cars ({Sb10LotCars} in mapped lots); {Sb15Counts}; " +
                   $"mill houses {Sb12MillHouses} ({Sb12MillPorches} porches across the front, {Sb12MillGableN} front gables); PSX_CITY_SMALLBLDG3 letters h {(SmallBldg3On ? 1 : 0)} s {(SmallBldg3StripOn ? 1 : 0)}";
            if (!SmallBldg3StripOn || !SmallBldg2On || tiles < 1500) return true;
            bool ok = Sb12Slabs > 0 && Sb10StallCount > 0 && (!Sb10ParkOn || Sb10YardCars + Sb10LotCars > 0);
            if (!ok) line = "LOTS FAILED (letter s is on and one of them is none after " + tiles + " tiles) " + line;
            return ok;
        }

        // =====================================================================
        //  CARS IN THE MAPPED LOTS (letter s)
        // =====================================================================
        const int Sb12TileCars = 64;

        /// <summary>Cars in the stalls OSM's lots have (their lines are the lots' own): two in five by a building, one in five further
        /// out, thinned evenly over the tile where it has very many. None on a stall that is not drawn asphalt, at an entrance, on a
        /// driveway or by a street (<see cref="Sb10Asphalt"/>): a stall is never an aisle.</summary>
        static void Sb12LotCars(CityMap map, TileMeshes tm, ref int cars)
        {
            if (map.lots == null || !LotsOn) return;
            var ll = LotsInTile(map, Mathf.FloorToInt((fdMin.x + 1f) / TileSize), Mathf.FloorToInt((fdMin.y + 1f) / TileSize));
            if (ll == null) return;
            int n = 0;
            for (int pass = 0; pass < 2; pass++)
            {
                float keep = pass == 0 ? 0f : Mathf.Min(1f, (Sb12TileCars - cars) / Mathf.Max(1f, n * 0.27f));
                if (pass == 1 && keep <= 0f) return;
                foreach (int li in ll)
                {
                    var lot = map.lots[li];
                    if (lot.aisleOnly || lot.runFoot == null) continue;
                    for (int r = 0; r < lot.runFoot.Length; r++)
                    {
                        Vector2 u = lot.runU != null ? lot.runU[r] : lot.u, v = new Vector2(-u.y, u.x);
                        for (int i = 0; i < lot.runN[r]; i++)
                        {
                            Vector2 m = lot.runFoot[r] + u * ((i + 0.5f) * StallW) + v * (StallD * 0.5f);
                            if (m.x < fdMin.x + 2f || m.y < fdMin.y + 2f || m.x > fdMin.x + TileSize - 2f || m.y > fdMin.y + TileSize - 2f) continue;
                            if (pass == 0) { n++; continue; }
                            uint coin = Sb4Hash(m, 1019u) & 1023u;
                            if (cars >= Sb12TileCars + 6 || coin >= 430f * keep) continue;
                            if (coin >= 200f * keep && !map.AnyFootprintNear(m, 30f, nonHouseOnly: true)) continue;
                            bool ok = true;
                            for (int k = 0; k < 4 && ok; k++) ok = Sb10Asphalt(map, m + u * ((k & 1) == 0 ? -0.9f : 0.9f) + v * (k < 2 ? -2.2f : 2.2f), true, out _);
                            if (ok && Sb10Park(map, tm, m, v)) { cars++; Sb10LotCars++; }
                        }
                    }
                }
            }
        }

        // =====================================================================
        //  WHICH WALLS ARE A STORE'S FRONT (letter s)
        // =====================================================================
        static readonly List<byte> sb12Front = new List<byte>();   // per edge of the plan: 0 back or side, 1 the front, 2 a side that looks at a street
        static readonly List<Vector2> sb12N = new List<Vector2>();
        static readonly List<float> sb12Score = new List<float>();
        public static int Sb12FrontWalls, Sb12StreetSides, Sb12FrontStores;

        /// <summary>What the wall a..c (normal n, L long) sees: its length by the street in front of it (its class over its distance) and
        /// by the lot before it. 0 where another building stands within 7 m of it, or nothing public is in front.</summary>
        static float Sb12Sees(CityMap map, Vector2 a, Vector2 c, Vector2 n, float L, out float street)
        {
            street = 0f;
            Vector2 m = (a + c) * 0.5f;
            if (!map.FootprintClear(m + n * 4.5f, 0.6f) && !map.FootprintClear(Vector2.Lerp(a, c, 0.25f) + n * 4.5f, 0.6f)) return 0f;
            float best = 0f;
            for (int k = 0; k < 6; k++)
            {
                float d = k == 0 ? 9f : k == 1 ? 24f : k == 2 ? 42f : k == 3 ? 64f : k == 4 ? 90f : 120f, r = 7f + d * 0.16f;
                Vector2 p = m + n * d;
                if (k > 0 && !map.FootprintClear(m + n * (d - 6f), 0.3f)) break;   // (another building stands in the view)
                if (!map.NearestRoadPoint(p, r + 14f, true, out int ei, out float s, out float rd)) continue;
                if (CityHouses.HouseStayOn && !CityHouses.StayStreet(map, p, r + 14f, ref ei, ref s, ref rd)) continue;   // (a side street of a redone lap gives no shop a second front)
                var e = map.edges[ei];
                if (e.cls >= 5 || e.tunnel || e.bridge || e.ElevatedAt(s)) continue;
                Vector2 q = e.PointAt(s) - m; float dq = q.magnitude;
                if (dq < 1f || Vector2.Dot(q / dq, n) < 0.80f) continue;
                best = L * (e.cls >= 3 ? 3f : e.cls == 2 ? 2f : 1f) / (dq + 18f);
                street = dq - e.width * 0.5f;
                break;
            }
            // the lot customers come from
            float lot = 0f;
            for (int k = 0; k < 3; k++) if (LotsOn && map.lots != null && LotPavementAt(map, m + n * (7f + 9f * k)) >= 0) lot += L * 0.035f;
            return best + lot;
        }

        /// <summary>The walls of a one-storey store's plan that are its FRONT: every wall that looks the way of the best street or lot
        /// (a big store's front has jogs: it was one edge of eight, the rest blank), and the sides toward another street. The same in a
        /// tile and in its far copy. False: nothing in front of any of them (the caller's own choice stands).</summary>
        static bool Sb12Fronts(CityMap map, List<Vector2> poly)
        {
            sb12Front.Clear(); sb12N.Clear(); sb12Score.Clear();
            var st = new float[poly.Count];
            for (int i = 0; i < poly.Count; i++)
            {
                Vector2 d = poly[(i + 1) % poly.Count] - poly[i]; float L = d.magnitude;
                Vector2 n = L > 0.01f ? new Vector2(d.y, -d.x) / L : Vector2.zero;
                sb12N.Add(n); sb12Front.Add(0);
                sb12Score.Add(L >= 5f ? Sb12Sees(map, poly[i], poly[(i + 1) % poly.Count], n, L, out st[i]) : 0f);
            }
            int bi = -1; float bs = 0.05f;
            for (int i = 0; i < poly.Count; i++)
            {
                if (sb12Score[i] <= 0f) continue;
                float sum = 0f;
                for (int j = 0; j < poly.Count; j++) if (Vector2.Dot(sb12N[i], sb12N[j]) > 0.94f) sum += sb12Score[j];
                if (sum > bs * 1.0001f) { bs = sum; bi = i; }
            }
            if (bi < 0) return false;
            Vector2 bn = sb12N[bi];
            Sb12FrontStores++;
            for (int i = 0; i < poly.Count; i++)
            {
                float L = Vector2.Distance(poly[i], poly[(i + 1) % poly.Count]);
                if (Vector2.Dot(sb12N[i], bn) > 0.90f && L >= 4.5f && (sb12Score[i] > 0f || L < 5f)) { sb12Front[i] = 1; Sb12FrontWalls++; }
                else if (L >= 9f && sb12Score[i] > 0f && st[i] > 0f && st[i] < 135f) { sb12Front[i] = 2; Sb12StreetSides++; }
            }
            return true;
        }

        // =====================================================================
        //  THE OLD DISTRICTS BY PLACE (letter h)
        // =====================================================================
        /// <summary>Distance (km) and bearing (0 north, 90 east) of c from the Square.</summary>
        static bool Sb12Polar(Vector2 c, out float km, out float brg)
        {
            km = brg = 0f;
            Vector2 up;
            if (hwMap != null) up = hwMap.uptown; else if (HmReady()) up = hmUptown; else return false;
            Vector2 d = c - up; km = d.magnitude / 1000f; brg = (Mathf.Atan2(d.x, d.y) * Mathf.Rad2Deg + 360f) % 360f;
            return true;
        }

        /// <summary>Charlotte's neighbourhoods of before the war past 3.8 km, where one circle cut through them: NoDa to 36th Street
        /// and beyond, Plaza Midwood to the country club, Chantilly, Eastover, Myers Park, Biddleville and Washington Heights, Enderly
        /// Park - and Hoskins, a mill village on its own.</summary>
        static bool Sb12Old(float km, float brg)
        {
            if (km < 3.8f) return true;
            if (brg >= 30f && brg < 66f) return km < 4.95f;      // NoDa / North Charlotte
            if (brg >= 66f && brg < 100f) return km < 4.5f;      // Plaza Midwood
            if (brg >= 100f && brg < 116f) return km < 4.1f;     // Chantilly, Commonwealth
            if (brg >= 116f && brg < 140f) return km < 4.3f;     // Eastover
            if (brg >= 140f && brg < 188f) return km < 5.6f;     // Myers Park
            if (brg >= 255f && brg < 300f) return km < 4.2f;     // Enderly Park, Wesley Heights' far side
            if (brg >= 300f && brg < 336f) return km < 4.3f || Sb12Hoskins(km, brg);   // Biddleville, Washington Heights
            return false;
        }
        static bool Sb12Hoskins(float km, float brg) => brg >= 303f && brg < 320f && km >= 4.7f && km < 5.7f;

        /// <summary>In one of the mill villages: Belmont and Optimist Park, Villa Heights, North Charlotte (NoDa), Hoskins.</summary>
        static bool Sb12MillPlace(Vector2 c) =>
            Sb12Polar(c, out float km, out float brg) &&
            ((brg >= 30f && brg < 92f && km >= 1.3f && km < 2.8f) || (brg >= 30f && brg < 72f && km >= 2.8f && km < 4.95f) || Sb12Hoskins(km, brg));

        // =====================================================================
        //  A MILL HOUSE (letter h)
        // =====================================================================
        /// <summary>The box being drawn is a mill village's small frame house; its roof a hip; how many front gables.</summary>
        static bool sb12Mill, sb12MillHip;
        static int sb12MillG;
        public static int Sb12MillHouses, Sb12MillPorches, Sb12MillGableN;

        /// <summary>One storey (3.05 m walls) under a steep roof: about four in five of the small houses there, by the footprint alone
        /// (no year in the data: 481 of the city's 93,424 buildings carry one). Eave and ridge changed for a tile and its far copy alike.</summary>
        static void Sb12MillBegin(CityMap.Footprint f, float hu, float hv, float floor, ref float eave, ref float top)
        {
            sb12Mill = false;
            if (!SmallBldg3On || !SmallBldg2On || (skylineBuild && !proxyBuild) || f.h > 5.75f) return;
            float A = 4f * hu * hv;
            if (A < 55f || A > 200f || hv < 2.6f || hu > hv * 2.3f || !Sb12MillPlace(f.centre)) return;
            uint h = Sb4Hash(f.centre, 1201u);
            if ((h & 255u) >= 212u) return;
            float slope = 0.68f + 0.04f * ((h >> 8) & 3u), rise = Mathf.Min(slope * hv, 3.5f);
            eave = floor + 3.05f; top = eave + rise;
            sb12Mill = true; sb12MillHip = ((h >> 10) & 15u) < 9u;
            uint g = (h >> 14) & 7u;
            sb12MillG = hu > 5.2f ? (g < 4u ? 2 : g < 7u ? 1 : 0) : (g < 6u ? 1 : 0);
            Sb12MillHouses++;
        }

        /// <summary>The front gables: each a small gable standing at the eave of the front slope, run back into the main roof, with a
        /// louvred vent (or a small attic window) in it.</summary>
        static void Sb12MillGables(TileMeshes tm, Vector2 c, Vector2 n, Vector2 along, float half, float off, float eave, float ridge, float slope, bool hip, bool gableEnd)
        {
            if (!sb12Mill || gableEnd || sb12MillG == 0) return;
            uint h = Sb4Hash(c, 1207u);
            float ex = Mathf.Min(EaveOverM, 0.6f / Mathf.Max(slope, 0.3f));
            float gw = Mathf.Clamp(half * (sb12MillG == 2 ? 0.27f : 0.36f), 1.0f, 2.0f), gs = Mathf.Min(slope * 1.12f, 0.95f);
            float yB = eave - ex * slope + 0.05f;
            float R2 = yB + gs * gw;
            if (R2 > ridge - 0.45f) { gs = Mathf.Max(0.45f, (ridge - 0.45f - yB) / gw); R2 = yB + gs * gw; }
            float face = off + ex - 0.10f;                               // just behind the gutter line
            float back = (R2 - eave) / slope;                            // where the main slope reaches its ridge, in from the wall
            float len = face - off + back;
            if (back < 0.3f || back > off - 0.05f) return;
            // (on a hip the front slope narrows toward the ridge: the gable's own ends must stay on it)
            float room = half - (hip ? gw + 0.35f : gw + 0.25f);
            if (room < 0f) return;
            for (int k = 0; k < sb12MillG; k++)
            {
                float at = sb12MillG == 2 ? (k == 0 ? -1f : 1f) * Mathf.Min(room, half * 0.52f) : (((h >> 3) & 3u) == 0u ? 0f : ((h >> 5) & 1u) == 0u ? 1f : -1f) * Mathf.Min(room, half * 0.42f);
                Vector2 m = c + along * at;
                HouseRoofRect(tm, m + n * (face - len * 0.5f), n, len * 0.5f, gw, yB, gs, 0.18f, EndBuried, EndGable, 0.25f, 0f);
                // the vent: two dark louvres in a white frame
                var keep = Bucket.Tint; Vector2 w = m + n * face; float yv = yB + (R2 - yB) * 0.30f, hv2 = Mathf.Min(0.62f, (R2 - yB) * 0.42f), wv = Mathf.Min(0.24f, gw * 0.2f);
                Bucket.Tint = Sb2White;
                Sb2Board(tm, w - along * (wv + 0.07f), w + along * (wv + 0.07f), yv - 0.07f, yv + hv2 + 0.07f, n, 0.03f, true, true);
                Bucket.Tint = new Color32(46, 48, 50, 0);
                Vector2 o = n * 0.036f; Vector3 N = new Vector3(n.x, 0f, n.y);
                for (int s = 0; s < 3; s++)
                {
                    float y0 = yv + hv2 * (s / 3f) + 0.02f, y1 = yv + hv2 * ((s + 1) / 3f) - 0.03f;
                    Sb2Trim(tm, L(w - along * wv + o, y0, tm), L(w + along * wv + o, y0, tm), L(w + along * wv + o, y1, tm), L(w - along * wv + o, y1, tm), N);
                }
                Bucket.Tint = keep;
                Sb12MillGableN++;
            }
        }

        // =====================================================================
        //  THE CONDENSER (letter h)
        // =====================================================================
        /// <summary>Does the house's side toward <paramref name="nS"/> look at a street: one within 20 m of its wall (a corner house's second
        /// front), or within 55 m over open ground (round 15: the house in the fork of N Tryon Street, seen from down both roads)?
        /// <paramref name="p"/>: a spot at that wall.</summary>
        static bool Sb12SideOnStreet(Vector2 p, Vector2 nS)
        {
            if (hwMap == null) return false;
            // (round 15: looked for along five sight lines, not at the nearest road alone: a house in the fork of N Tryon Street and its slip road had
            // the bigger road at its corner "nearer" than the one its condenser looked at)
            for (int r = -2; r <= 2; r++)
            {
                float w = r * 25f * Mathf.Deg2Rad, cs = Mathf.Cos(w), sn = Mathf.Sin(w); var dir = new Vector2(nS.x * cs - nS.y * sn, nS.x * sn + nS.y * cs);
                for (float d = 5f; d <= 45f; d += 4f)
                {
                    Vector2 o = p + dir * d;
                    if (!hwMap.FootprintClear(o, 0.4f)) break;
                    if (hwMap.NearestRoadPoint(o, 9f, false, out int e0, out _, out float d0) && d0 < hwMap.edges[e0].width * 0.5f + 1f && !hwMap.edges[e0].tunnel) return true;
                }
            }
            for (int k = 0; k < 3; k++)
            {
                Vector2 o = p + nS * (3f + 7f * k);
                if (!hwMap.NearestRoadPoint(o, 9f + 1.5f * k, false, out int ei, out float s, out _)) continue;
                Vector2 q = hwMap.edges[ei].PointAt(s) - p;
                float a = Vector2.Dot(q, nS), b = Mathf.Abs(q.x * nS.y - q.y * nS.x);
                if (a > 1f && a > b * 0.7f) return true;
            }
            for (int k = 0; k < 4; k++)
            {
                Vector2 o = p + nS * (24f + 9f * k);
                if (!hwMap.FootprintClear(p + nS * (5f + 6f * k), 1f) || !hwMap.FootprintClear(p + nS * (11f + 6f * k), 1f)) return false;   // (a neighbour hides it)
                if (hwMap.NearestRoadPoint(o, 12f, false, out int e2, out float s2, out _))
                {
                    Vector2 q = hwMap.edges[e2].PointAt(s2) - p; float a = Vector2.Dot(q, nS), b = Mathf.Abs(q.x * nS.y - q.y * nS.x);
                    if (a > b) return true;
                }
            }
            return false;
        }

        // =====================================================================
        //  THE GENERATED SHOP BOXES (CityBuildings.Precompute's frontage loop)
        // =====================================================================
        const float Sb12BoxBackM = 55f;
        static Dictionary<(int, int), List<(Vector2 p, byte v)>> sb12Boxes;
        static int sb12Paved, sb12Built, sb12Rule, sb12NoSurvey;
        public static string Sb12BoxReport => !SmallBldg3StripOn || !SmallBldg2On ? "" : $" shop boxes (tools/city/box_survey.py): {sb12Paved} left out on surveyed paving, {sb12Built} kept on a surveyed building, {sb12NoSurvey} without a survey, {sb12Rule} of them left out before a mapped store within {Sb12BoxBackM:0} m;";

        public static void Sb12BoxBegin()
        {
            sb12Paved = sb12Built = sb12Rule = sb12NoSurvey = 0;
            if (sb12Boxes != null || !SmallBldg3StripOn || !SmallBldg2On) return;
            sb12Boxes = new Dictionary<(int, int), List<(Vector2, byte)>>();
            var t = Resources.Load<TextAsset>("charlotte_boxes"); if (t == null) return;
            var b = t.bytes;
            for (int o = 0; o + 9 <= b.Length; o += 9)
            {
                var p = new Vector2(System.BitConverter.ToInt32(b, o) * 0.1f, System.BitConverter.ToInt32(b, o + 4) * 0.1f);
                var k = (Mathf.FloorToInt(p.x / 8f), Mathf.FloorToInt(p.y / 8f));
                if (!sb12Boxes.TryGetValue(k, out var l)) sb12Boxes[k] = l = new List<(Vector2, byte)>(2);
                l.Add((p, b[o + 8]));
            }
        }

        /// <summary>Does the made-up shop at c stand on a real car park? The survey's verdict on its plan (Resources/charlotte_boxes.bytes), and
        /// where there is none a mapped building that is no house behind it (away from the road) within <see cref="Sb12BoxBackM"/>.</summary>
        public static bool Sb12BoxOut(CityMap map, Vector2 c, Vector2 nrm, float bw, float bd)
        {
            if (!SmallBldg3StripOn || !SmallBldg2On || sb12Boxes == null) return false;
            int cx = Mathf.FloorToInt(c.x / 8f), cz = Mathf.FloorToInt(c.y / 8f); byte v = 0; float best = 25f;
            for (int dz = -1; dz <= 1; dz++)
                for (int dx = -1; dx <= 1; dx++)
                    if (sb12Boxes.TryGetValue((cx + dx, cz + dz), out var l))
                        foreach (var q in l) { float d = (q.p - c).sqrMagnitude; if (d < best) { best = d; v = q.v; } }
            if (v == 1) { sb12Paved++; return true; }
            if (v == 2) { sb12Built++; return false; }
            sb12NoSurvey++;
            var tan = new Vector2(-nrm.y, nrm.x);
            for (int s = -1; s <= 1; s++)
                for (float d = bd * 0.5f; d <= Sb12BoxBackM; d += 5f)
                    if (map.AnyFootprintNear(c + tan * (0.4f * bw * s) + nrm * d, 2f, true)) { sb12Rule++; return true; }
            return false;
        }
    }
}
