using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.City
{
    /// <summary>
    /// THE BARE ASPHALT (SMALL BUILDINGS 15, agent BLDGCLT, 2026-12-23; PSX_CITY_SMALLBLDG3 letter s). A shop's, an office's or a plant's yard and
    /// a mapped lot whose stalls OpenStreetMap does not draw lay as a black sheet of 20 to 80 m from the kerb to the wall. This pass goes over
    /// the tile's own asphalt after the strips have their rows and the mapped lots their cars, and rules what is left the way such a lot is
    /// ruled: bays of two rows of 5.49 m on one aisle of 7.3 m, along the street in front, back to back, the first row by the street with its
    /// noses to it. Not a stall on an entrance's way, a driveway, a filling station's forecourt, a mapped or a painted stall or the aisle before
    /// one, or where the ground is not drawn asphalt; no row shorter than four. A quarter of them hold a car near a building, one in nine far off.
    /// </summary>
    public static partial class CityMeshes
    {
        /// <summary>PSX_CITY_LOTFILL=0: the bare asphalt stays bare (a tool's "before").</summary>
        public static bool Sb15FillOn = System.Environment.GetEnvironmentVariable("PSX_CITY_LOTFILL") != "0";
        public static int Sb15Stalls, Sb15Cars, Sb15Areas, Sb15Vans;
        const float Sb15Cell = 8f;
        const int Sb15N = 32, Sb15TileCars = 60;

        // what stands on this tile's asphalt already: painted stalls with the aisle before them (centre, along the row, half sizes)
        struct Sb15Box { public Vector2 c, u; public float hu, hv; }
        static readonly List<Sb15Box> sb15Taken = new List<Sb15Box>(256);
        static readonly Dictionary<int, List<int>> sb15Grid = new Dictionary<int, List<int>>();
        static int Sb15Key(Vector2 p) => Mathf.FloorToInt((p.x - fdMin.x) / 16f) * 64 + Mathf.FloorToInt((p.y - fdMin.y) / 16f);

        static void Sb15Begin() { sb15Taken.Clear(); sb15Grid.Clear(); }

        /// <summary>A painted stall (its middle, its nose's way) and the aisle it is entered from.</summary>
        static void Sb15Take(Vector2 m, Vector2 nose)
        {
            if (!Sb15FillOn) return;
            var b = new Sb15Box { c = m - nose * (Sb10AisleM * 0.5f), u = new Vector2(-nose.y, nose.x), hu = StallW * 0.5f, hv = (StallD + Sb10AisleM) * 0.5f };
            int i = sb15Taken.Count; sb15Taken.Add(b);
            int k = Sb15Key(m); if (!sb15Grid.TryGetValue(k, out var l)) sb15Grid[k] = l = new List<int>(8);
            l.Add(i);
        }

        /// <summary>The stalls the last tile built has (a tool's plan): the middle of each, the way its nose points.</summary>
        public static IEnumerable<(Vector2 c, Vector2 n)> Sb15TakenNow()
        {
            foreach (var b in sb15Taken) { var nose = new Vector2(b.u.y, -b.u.x); yield return (b.c + nose * (Sb10AisleM * 0.5f), nose); }
        }

        /// <summary>Is p on a stall painted this tile, or on the aisle before it?</summary>
        static bool Sb15Taken(Vector2 p, float pad)
        {
            int cx = Mathf.FloorToInt((p.x - fdMin.x) / 16f), cz = Mathf.FloorToInt((p.y - fdMin.y) / 16f);
            for (int dx = -1; dx <= 1; dx++)
                for (int dz = -1; dz <= 1; dz++)
                    if (sb15Grid.TryGetValue((cx + dx) * 64 + cz + dz, out var l))
                        foreach (int i in l)
                        {
                            var b = sb15Taken[i]; Vector2 q = p - b.c;
                            if (Mathf.Abs(Vector2.Dot(q, b.u)) < b.hu + pad && Mathf.Abs(q.x * -b.u.y + q.y * b.u.x) < b.hv + pad) return true;
                        }
            return false;
        }

        /// <summary>Asphalt of a lot or yard at p that nothing rules yet (the coarse look).</summary>
        static bool Sb15Bare(CityMap map, Vector2 p)
        {
            int li = LotPavementAt(map, p);
            if (li < 0) { if (G2ClassAt(p) != 2) return false; }
            else if (map.lots[li].runFoot != null && InStallBand(map.lots[li], p)) return false;
            return map.FootprintClear(p, 1f) && !CityStations.Near(map, p, 1f);
        }

        /// <summary>A mapped stall within reach of the box m (its long side along v): on it, or its aisle under it.</summary>
        static bool Sb15ByMapped(CityMap map, Vector2 m, Vector2 u, Vector2 v)
        {
            if (map.lots == null) return false;
            for (int k = 0; k < 8; k++)
            {
                Vector2 q = m + (k < 4 ? v * ((k & 1) == 0 ? 4.6f : 8.6f) * (k < 2 ? 1f : -1f) : u * ((k & 1) == 0 ? 3.4f : 6.8f) * (k < 6 ? 1f : -1f));
                int li = LotPavementAt(map, q);
                if (li >= 0 && map.lots[li].runFoot != null && InStallBand(map.lots[li], q)) return true;
            }
            return false;
        }

        static void Sb15Fill(CityMap map, TileMeshes tm)
        {
            Sb15Rows(map, tm);
            foreach (var v in sb15Vans) if (Sb10ParkOn) Sb15Van(map, tm, v);
            sb15Vans.Clear();
            foreach (var v in sb15Along) if (Sb10ParkOn) Sb15Along(map, tm, v);
            sb15Along.Clear();
        }

        static void Sb15Rows(CityMap map, TileMeshes tm)
        {
            if (!Sb15FillOn || !SmallBldg3StripOn || !SmallBldg2On) return;
            var bare = new bool[Sb15N * Sb15N]; int any = 0;
            for (int z = 0; z < Sb15N; z++)
                for (int x = 0; x < Sb15N; x++)
                    if (Sb15Bare(map, fdMin + new Vector2((x + 0.5f) * Sb15Cell, (z + 0.5f) * Sb15Cell))) { bare[z * Sb15N + x] = true; any++; }
            if (any < 5) return;
            var seen = new bool[bare.Length]; var cells = new List<int>(64); var queue = new Queue<int>();
            Bucket paint = null; float uM = 0.5f * (stallU0 + stallU1); int cars = 0;
            for (int s0 = 0; s0 < bare.Length; s0++)
            {
                if (!bare[s0] || seen[s0]) continue;
                cells.Clear(); queue.Enqueue(s0); seen[s0] = true;
                while (queue.Count > 0)
                {
                    int c = queue.Dequeue(); cells.Add(c); int x = c % Sb15N, z = c / Sb15N;
                    for (int k = 0; k < 4; k++)
                    {
                        int nx = x + (k == 0 ? 1 : k == 1 ? -1 : 0), nz = z + (k == 2 ? 1 : k == 3 ? -1 : 0);
                        if (nx < 0 || nz < 0 || nx >= Sb15N || nz >= Sb15N) continue;
                        int j = nz * Sb15N + nx; if (bare[j] && !seen[j]) { seen[j] = true; queue.Enqueue(j); }
                    }
                }
                if (cells.Count < 5) continue;
                // the street this asphalt lies along: the best class near one of its cells
                int be = -1; float bs = 0f, bq = 0f; Vector2 near = Vector2.zero;
                for (int k = 0; k < cells.Count; k += Mathf.Max(1, cells.Count / 40))
                {
                    Vector2 p = fdMin + new Vector2((cells[k] % Sb15N + 0.5f) * Sb15Cell, (cells[k] / Sb15N + 0.5f) * Sb15Cell);
                    if (!map.NearestRoadPoint(p, 60f, true, out int ei, out float s, out float d)) continue;
                    var e = map.edges[ei]; if (e.tunnel || e.bridge || e.cls >= 7) continue;
                    float q = (e.cls >= 3 ? 3f : e.cls == 2 ? 2f : 1f) / (d + 12f);
                    if (q > bq) { bq = q; be = ei; bs = s; near = p; }
                }
                if (be < 0) continue;
                Vector2 rp = map.edges[be].PointAt(bs), t = map.edges[be].TangentAt(bs).normalized, n = new Vector2(-t.y, t.x);
                if (Vector2.Dot(near - rp, n) < 0f) n = -n;   // (from the street into the lot)
                float a0 = float.MaxValue, a1 = float.MinValue, d0 = float.MaxValue, d1 = float.MinValue;
                foreach (int c in cells)
                {
                    Vector2 p = fdMin + new Vector2((c % Sb15N + 0.5f) * Sb15Cell, (c / Sb15N + 0.5f) * Sb15Cell) - rp;
                    float a = Vector2.Dot(p, t), d = Vector2.Dot(p, n); a0 = Mathf.Min(a0, a); a1 = Mathf.Max(a1, a); d0 = Mathf.Min(d0, d); d1 = Mathf.Max(d1, d);
                }
                a0 -= Sb15Cell; a1 += Sb15Cell; d0 -= Sb15Cell; d1 += Sb15Cell;
                // the first row starts where the asphalt does behind the street's walk: tried by the half metre, the start that holds most
                int N = Mathf.Min(150, Mathf.FloorToInt((a1 - a0) / StallW)); if (N < 4) continue;
                float M = 2f * StallD + Sb10AisleM, best = -1f, phase = 0f; int bc = 0;
                for (float ph = 0f; ph < M; ph += 1.5f)
                {
                    int c0 = 0;
                    for (float d = d0 + ph; d < d1; d += M)
                        for (int i = 1; i < N; i += 3)
                        {
                            float a = a0 + (i + 0.5f) * StallW;
                            if (Sb15BareAt(map, rp + t * a + n * (d + StallD * 0.5f)) && Sb15BareAt(map, rp + t * a + n * (d + StallD + Sb10AisleM * 0.5f))) c0++;
                            if (Sb15BareAt(map, rp + t * a + n * (d + StallD * 1.5f + Sb10AisleM))) c0++;
                        }
                    if (c0 > bc) { bc = c0; best = ph; }
                }
                if (best < 0f) continue;
                phase = best; Sb15Areas++;
                var ok = new bool[N];
                for (float d = d0 + phase - M; d < d1; d += M)
                    for (int row = 0; row < 2; row++)
                    {
                        // row 0: noses to the street, entered from the aisle behind; row 1 across the aisle, the other way round
                        float mid = row == 0 ? d + StallD * 0.5f : d + StallD * 1.5f + Sb10AisleM; Vector2 nose = row == 0 ? -n : n; int count = 0;
                        for (int i = 0; i < N; i++) ok[i] = Sb15StallOk(map, rp + t * (a0 + (i + 0.5f) * StallW) + n * mid, t, nose);
                        for (int i = 0; i < N;)
                        {
                            int j = i; while (j < N && ok[j]) j++;
                            if (j - i < 4) for (int k = i; k < j; k++) ok[k] = false; else count += j - i;
                            i = Mathf.Max(j, i + 1);
                        }
                        if (count == 0) continue;
                        if (paint == null)
                        {
                            EnsureLots(map); if (stallSlot < 0) return;
                            var worn = buckets[(int)SlotOf(stallSlot, Surface.AsphaltOld)]; var fresh = buckets[(int)SlotOf(stallSlot, Surface.AsphaltNew)];
                            paint = worn.Count > 0 || fresh.Count == 0 ? worn : fresh;
                        }
                        Vector2 r0 = rp + t * a0 + n * (mid - StallD * 0.5f + 0.05f);
                        bool keep = Bucket.NoCollide; Bucket.NoCollide = true;
                        for (int i = 0; i <= N; i++)
                            if ((i > 0 && ok[i - 1]) || (i < N && ok[i])) Sb10Line(map, tm, paint, r0 + t * (i * StallW), n, t, StallD - 0.1f, uM);
                        Bucket.NoCollide = keep;
                        for (int i = 0; i < N; i++)
                        {
                            if (!ok[i]) continue;
                            Vector2 m = rp + t * (a0 + (i + 0.5f) * StallW) + n * mid;
                            Sb15Take(m, nose); Sb15Stalls++; Sb10StallCount++;
                            if (!Sb10ParkOn || cars >= Sb15TileCars) continue;
                            uint coin = Sb4Hash(m, 1511u) & 1023u;
                            if (coin >= 270u || (coin >= 110u && !map.AnyFootprintNear(m, 32f, nonHouseOnly: true))) continue;
                            if (Sb10Park(map, tm, m, nose)) { cars++; Sb15Cars++; Sb10YardCars++; }
                        }
                    }
            }
        }

        static bool Sb15BareAt(CityMap map, Vector2 p)
        {
            int x = Mathf.FloorToInt((p.x - fdMin.x) / 1f), z = Mathf.FloorToInt((p.y - fdMin.y) / 1f);
            return x >= 1 && z >= 1 && x < TileSize - 1 && z < TileSize - 1 && Sb15Bare(map, p);
        }

        static bool Sb15StallOk(CityMap map, Vector2 m, Vector2 t, Vector2 nose)
        {
            if (m.x < fdMin.x + 3f || m.y < fdMin.y + 3f || m.x > fdMin.x + TileSize - 3f || m.y > fdMin.y + TileSize - 3f || !Sb15Bare(map, m)) return false;
            if (Sb15Taken(m, 0.6f) || Sb15Taken(m + nose * 2.4f, 0.3f) || Sb15Taken(m - nose * (StallD * 0.5f + 2f), 0f) || Sb15ByMapped(map, m, t, nose)) return false;
            if (CityStations.Near(map, m, 3f)) return false;
            float lo = float.MaxValue, hi = float.MinValue;
            for (int k = 0; k < 6; k++)
            {
                if (!Sb10Asphalt(map, m + t * ((k & 1) == 0 ? -1.3f : 1.3f) + nose * ((k >> 1) - 1) * 2.55f, false, out float y)) return false;
                lo = Mathf.Min(lo, y); hi = Mathf.Max(hi, y);
            }
            // the aisle it is entered from (it may be another row's: the mapped lots' own aisles are kept clear above)
            return hi - lo < 0.5f && Sb10Asphalt(map, m - nose * (StallD * 0.5f + 3.6f), false, out _);
        }

        // ---- a plant's gate: a van backed up to a loading door
        static readonly List<Vector4> sb15Vans = new List<Vector4>();
        /// <summary>From LgPlantWall: a loading door at p, its wall's normal n.</summary>
        static void Sb15VanAt(Vector2 p, Vector2 n) { if (SmallBldg3StripOn && Sb15FillOn) sb15Vans.Add(new Vector4(p.x, p.y, n.x, n.y)); }
        static void Sb15Van(CityMap map, TileMeshes tm, Vector4 v)
        {
            Vector2 n = new Vector2(v.z, v.w), m = new Vector2(v.x, v.y) + n * 3.6f;
            if ((Sb4Hash(m, 1521u) & 3u) == 0u) return;   // (one door in four stands free)
            for (int k = 0; k < 4; k++) if (!Sb10Asphalt(map, m + n * (k * 1.8f - 2.4f), false, out _)) return;
            if (Sb15Taken(m, 1f)) return;
            if (Sb10Park(map, tm, m, n, 10)) { Sb15Vans++; Sb10YardCars++; }
        }

        // ---- before a plant's wall, where its yard is too shallow for a row of stalls: cars parked along it, none before a door
        static readonly List<Vector4> sb15Along = new List<Vector4>();
        static void Sb15CarAlong(Vector2 p, Vector2 n) { if (SmallBldg3StripOn && Sb15FillOn) sb15Along.Add(new Vector4(p.x, p.y, n.x, n.y)); }
        static void Sb15Along(CityMap map, TileMeshes tm, Vector4 v)
        {
            Vector2 n = new Vector2(v.z, v.w), t = new Vector2(-n.y, n.x), m = new Vector2(v.x, v.y) + n * 2.05f; uint h = Sb4Hash(m, 1531u);
            if ((h & 15u) >= 7u || Sb15Taken(m, 1.2f) || Sb15Taken(m + t * 2f, 0.6f) || Sb15Taken(m - t * 2f, 0.6f)) return;
            for (int k = 0; k < 4; k++) if (!Sb10Asphalt(map, m + t * ((k & 1) == 0 ? -2.3f : 2.3f) + n * (k < 2 ? -0.7f : 0.9f), false, out _)) return;
            if (!Sb10Asphalt(map, m + n * 4.2f, false, out _)) return;   // (and a way past it)
            if (Sb10Park(map, tm, m, (h & 16u) == 0u ? t : -t)) { Sb15ByWall++; Sb10YardCars++; }
        }
        public static int Sb15ByWall;

        // =====================================================================
        //  A PORCH'S STEPS STAND BEFORE ITS DOOR (letter h)
        // =====================================================================
        static float sb15PorchX; static Vector2 sb15PorchAl;
        /// <summary>Where along the porch's front its door is (0 the middle, as before): the porch's opening and steps go there.</summary>
        static float Sb15PorchX(Vector2 m, Vector2 along, Vector2 n, float W, float pw, bool hasDoor)
        {
            sb15PorchAl = along;
            if (!Sb3Here) return 0f;
            float x;
            if (hasDoor)
            {
                if (float.IsNaN(sb5DoorAt.x) || Mathf.Abs(Vector2.Dot(sb5DoorAt - m, n)) > 1f) return 0f;
                x = Vector2.Dot(sb5DoorAt - m, along);
            }
            else
            {
                int bays = W < HouseMinWinWallM ? 0 : Mathf.Max(1, Mathf.RoundToInt(W / HouseBayM));
                if (bays < 2) return 0f;
                x = -W * 0.5f + (bays / 2) * (W / bays);
            }
            float lim = pw * 0.5f - 1.25f;
            return lim <= 0f || Mathf.Abs(x) > pw * 0.5f ? 0f : Mathf.Clamp(x, -lim, lim);
        }

        public static string Sb15Counts => $"bare asphalt: {Sb15Areas} areas, {Sb15Stalls} stalls, {Sb15Cars} cars, {Sb15Vans} vans at loading doors, {Sb15ByWall} cars along a plant's wall";
    }
}
