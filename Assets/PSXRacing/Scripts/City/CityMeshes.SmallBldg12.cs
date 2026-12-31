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
            sb15AlongAt.Clear();
            foreach (var v in sb15Along) if (Sb10ParkOn) Sb15Along(map, tm, v);
            sb15Along.Clear();
            Sb19Shallow(map, tm);
            Sb18LotLamps(map, tm);
            if (Sb18Map != null)
                for (int i = 0; i < Sb18Map.Length; i++) Sb18Map[i] = Sb18Ground(map, fdMin + new Vector2((i % 128) * 2f + 1f, (i / 128) * 2f + 1f));
        }
        /// <summary>(a tool's map) 128 x 128 letters of the tile being built, two metres each; null: not wanted.</summary>
        public static char[] Sb18Map;

        // =====================================================================
        //  (round 18, letter s) A LOT'S OWN LAMPS: 400 W sodium at 8.5 m on every lot of more than 40 stalls, about 30 m apart, where the noses
        //  of two rows meet. The night's light is one field for all lamps (no slot, no draw), the posts stand in the tile's own lamp mesh.
        // =====================================================================
        public static int Sb18Lamps;
        const float LotLampH = 8.5f, LotLampM = 28f;
        static readonly List<Vector4> sb18At = new List<Vector4>();
        static void Sb18LotLamps(CityMap map, TileMeshes tm)
        {
            if (!SmallBldg3StripOn || !Sb15FillOn) return;
            sb18At.Clear();
            foreach (var (c, n) in Sb15TakenNow()) sb18At.Add(new Vector4(c.x, c.y, n.x, n.y));
            var ll = map.lots != null && LotsOn ? LotsInTile(map, Mathf.FloorToInt((fdMin.x + 1f) / TileSize), Mathf.FloorToInt((fdMin.y + 1f) / TileSize)) : null;
            if (ll != null)
                foreach (int li in ll)
                {
                    var lot = map.lots[li]; if (lot.aisleOnly || lot.runFoot == null) continue;
                    for (int r = 0; r < lot.runFoot.Length; r++)
                    {
                        Vector2 u = lot.runU != null ? lot.runU[r] : lot.u, v = new Vector2(-u.y, u.x);
                        for (int i = 0; i < lot.runN[r]; i++) { Vector2 m = lot.runFoot[r] + u * ((i + 0.5f) * StallW) + v * (StallD * 0.5f); if (WayHere(m)) continue; sb18At.Add(new Vector4(m.x, m.y, v.x, v.y)); }
                    }
                }
            int N = sb18At.Count; if (N < 41) return;
            const int G = 32; var cnt = new int[G * G]; float inv = G / (float)TileSize;
            foreach (var q in sb18At) { int x = Mathf.FloorToInt((q.x - fdMin.x) * inv), z = Mathf.FloorToInt((q.y - fdMin.y) * inv); if (x >= 0 && z >= 0 && x < G && z < G) cnt[z * G + x]++; }
            for (int i = 0; i < N; i++)
            {
                var q = sb18At[i]; Vector2 n = new Vector2(q.z, q.w), t = new Vector2(-n.y, n.x), p = new Vector2(q.x, q.y) + n * (StallD * 0.5f + 0.05f) + t * (StallW * 0.5f);
                if (p.x < fdMin.x + 4f || p.y < fdMin.y + 4f || p.x > fdMin.x + TileSize - 4f || p.y > fdMin.y + TileSize - 4f) continue;
                bool near = false;
                foreach (var l in tm.lamps)
                {
                    if (l.kind == LampDeck || l.kind == LampWall) continue;
                    float dx = tm.origin.x + l.foot.x - p.x, dz = tm.origin.z + l.foot.z - p.y, R = l.kind == LampLot ? LotLampM : 21f;
                    if (dx * dx + dz * dz < R * R) { near = true; break; }
                }
                if (near) continue;
                int cx = Mathf.FloorToInt((p.x - fdMin.x) * inv), cz = Mathf.FloorToInt((p.y - fdMin.y) * inv), sum = 0;
                for (int dz = -4; dz <= 4; dz++) for (int dx = -4; dx <= 4; dx++) { int x = cx + dx, z = cz + dz; if (x >= 0 && z >= 0 && x < G && z < G) sum += cnt[z * G + x]; }
                if (sum < 41) continue;
                if (!map.FootprintClear(p, 7f) || CityStations.Near(map, p, 6f) || Sb15Taken(p, -0.25f)) continue;
                if (map.NearestRoadPoint(p, 40f, false, out int ei, out _, out float rd) && rd < map.edges[ei].width * 0.5f + 3.2f) continue;
                // never in a stall, nor on the aisle any stall (painted by us or mapped) is entered from
                bool inWay = false;
                foreach (var w in sb18At)
                {
                    float wx = p.x - w.x, wz = p.y - w.y, a = wx * w.z + wz * w.w, b = Mathf.Abs(wz * w.z - wx * w.w);
                    if (b < StallW * 0.5f - 0.15f && a < StallD * 0.5f - 0.15f && a > -StallD * 0.5f - 6.5f) { inWay = true; break; }
                }
                if (inWay) continue;
                float y = Sb12D(map, p, out bool drawn); if (!drawn) continue;
                // both ways where a second row stands nose to nose with this one, else over its own row only
                bool two = false; Vector2 other = p + n * (StallD * 0.5f);
                foreach (var w in sb18At) if ((w.x - other.x) * (w.x - other.x) + (w.y - other.y) * (w.y - other.y) < 4f && w.z * n.x + w.w * n.y < -0.9f) { two = true; break; }
                for (int k = 0; k < (two ? 2 : 1); k++)
                {
                    Vector2 a = k == 0 ? -n : n, h = p + a * 1.3f;
                    Vector3 foot = new Vector3(p.x, y - LampSinkM, p.y) - tm.origin, head = new Vector3(h.x, y + LotLampH, h.y) - tm.origin;
                    tm.lamps.Add(new Lamp { foot = foot, head = head, height = LotLampH + LampSinkM, kind = LampLot, breakaway = k > 0 });
                    EmitLamp(foot, head, -a);
                }
                Sb18Lamps++;
            }
        }
        /// <summary>(a tool's plan) Every stall the tile last built has, mapped ones too: its middle, its nose's way.</summary>
        public static IEnumerable<Vector4> Sb18StallsNow() => sb18At;
        /// <summary>(a tool's map) What the ground of the tile last built is at p, one letter: why a yard has no stalls.</summary>
        public static char Sb18Ground(CityMap map, Vector2 p)
        {
            if (p.x < fdMin.x || p.y < fdMin.y || p.x >= fdMin.x + TileSize || p.y >= fdMin.y + TileSize) return ' ';
            if (!map.FootprintClear(p, 0f)) return '#';
            if (map.NearestRoadPoint(p, 40f, false, out int ei, out _, out float rd) && rd < map.edges[ei].width * 0.5f) return '=';
            int li = LotPavementAt(map, p); int k = G2ClassAt(p);
            if (li < 0 && k != 2) return k <= 0 ? '.' : (char)('0' + Mathf.Min(k, 9));
            if (!map.FootprintClear(p, 1f)) return 'f';
            if (OnDriveway(p, 0.8f)) return 'd';
            if (LotEntOnWay(map, p, 0.6f)) return 'e';
            if (!Sb10Asphalt(map, p, false, out _))
            {
                float y = Sb12D(map, p, out bool drawn);
                if (!drawn) return 'n';                                       // (nothing of this tile's drawn there)
                if (y > LatticeY(map, p.x, p.y) + 0.06f) return 'h';          // (it lies higher than the ground: a walk, an island)
                if (li >= 0 && map.lots[li].runFoot != null && InStallBand(map.lots[li], p)) return 'b';
                return li >= 0 ? 'l' : 'x';
            }
            return li >= 0 ? 'L' : 'A';
        }
        /// <summary>A lamp of a parking lot: a street's davit in every way but where it stands.</summary>
        public const byte LampLot = 7;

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
                    if (!FrontStreet(map, p, 60f, out int ei, out float s, out float d)) continue;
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

        /// <summary>(round 19) A mapped yard too shallow for a row of stalls and its aisle (slide 21: 5 to 12 m between a plant and its street):
        /// the staff's cars stand along its edge by the building, one behind the other, a box truck among them, with a way past. From the lot's
        /// own ring, so the tiles that share it agree (the building often stands in the next one).</summary>
        static void Sb19Shallow(CityMap map, TileMeshes tm)
        {
            if (!SmallBldg3StripOn || !SmallBldg2On || !Sb10ParkOn || map.lots == null || !LotsOn) return;
            var ll = LotsInTile(map, Mathf.FloorToInt((fdMin.x + 1f) / TileSize), Mathf.FloorToInt((fdMin.y + 1f) / TileSize)); if (ll == null) return;
            foreach (int li in ll)
            {
                var lot = map.lots[li]; if (lot.aisleOnly || lot.filler || (lot.runFoot != null && lot.runFoot.Length > 0) || lot.ring == null) continue;
                int here = 0;
                for (int e = 0; e < lot.ring.Length && here < 12; e++)
                {
                    Vector2 a = lot.ring[e], c = lot.ring[(e + 1) % lot.ring.Length]; float len = Vector2.Distance(a, c); if (len < 11f) continue;
                    Vector2 t = (c - a) / len, n = new Vector2(-t.y, t.x), mid = (a + c) * 0.5f;
                    if (LotPavementAt(map, mid + n * 1.2f) != li) n = -n;   // (into the lot)
                    // where nine metres and more lie before it: noses to the building, a narrow way behind them (no lines: a works yard)
                    int S = Mathf.Min(24, Mathf.FloorToInt((len - 1f) / 2.75f)), can = 0; float y0 = 0.5f * (len - S * 2.75f) + 1.375f; int fits = 0;
                    for (int i = 0; i < S; i++)
                    {
                        Vector2 p = a + t * (y0 + i * 2.75f), m = p + n * 3.1f; bool ok = map.AnyFootprintNear(p - n * 2f, 5f, nonHouseOnly: true) && !Sb15Taken(m, 0.8f) && !CityStations.Near(map, m, 3f);
                        for (int k = 0; k < 6 && ok; k++) ok = Sb10Asphalt(map, m + t * ((k & 1) == 0 ? -1.1f : 1.1f) + n * ((k >> 1) == 0 ? -2.1f : (k >> 1) == 1 ? 2.3f : 5.4f), false, out _);
                        if (ok) { can++; fits |= 1 << i; }
                    }
                    if (can >= 3)
                    {
                        int trucks = 0;
                        for (int i = 0; i < S && here < 12; i++)
                        {
                            Vector2 p = a + t * (y0 + i * 2.75f); uint h = Sb4Hash(p, 1543u);
                            if ((fits & 1 << i) == 0 || (h & 15u) >= 10u) continue;
                            bool truck = trucks < 2 && (h >> 5) % 5u == 0u; Vector2 m = p + n * (truck ? 3.9f : 3.1f);
                            if (truck && !Sb10Asphalt(map, m + n * 6f, false, out _)) truck = false;
                            if (!Sb10Park(map, tm, m, truck ? n : -n, truck ? 10 : -1)) continue;
                            sb15AlongAt.Add(new Vector3(m.x, m.y, 2.6f)); here++; Sb15ByWall++; Sb10YardCars++; if (truck) { trucks++; Sb15Vans++; }
                        }
                    }
                    int N = Mathf.FloorToInt((len - 1f) / 6.4f); float x0 = 0.5f * (len - N * 6.4f) + 3.2f;
                    for (int i = 0; i < N && here < 12; i++)
                    {
                        Vector2 p = a + t * (x0 + i * 6.4f); uint h = Sb4Hash(p, 1541u);
                        if ((h & 15u) >= 12u || !map.AnyFootprintNear(p - n * 2f, 5f, nonHouseOnly: true)) continue;
                        bool truck = i > 0 && i < N - 1 && (h >> 5) % 6u == 0u; float half = truck ? 3.2f : 2.3f;
                        for (int k0 = 0; k0 < 5; k0++)
                        {
                            Vector2 m = p + n * (1.25f + 0.5f * k0); bool ok = true;
                            for (int k = 0; k < 6 && ok; k++) ok = Sb10Asphalt(map, m + t * ((k % 3 - 1) * half) + n * (k < 3 ? -0.9f : 1.0f), false, out _);
                            if (!ok || !Sb10Asphalt(map, m + n * 3.2f, false, out _)) continue;
                            if (Sb15Taken(m, 1.2f) || Sb15Taken(m + t * half, 0.6f) || Sb15Taken(m - t * half, 0.6f) || CityStations.Near(map, m, 3f)) break;
                            bool hit = false; foreach (var o in sb15AlongAt) if ((new Vector2(o.x, o.y) - m).magnitude < half + o.z + 0.6f) hit = true;
                            if (hit) break;
                            if (Sb10Park(map, tm, m, (h & 16u) == 0u ? t : -t, truck ? 10 : -1)) { sb15AlongAt.Add(new Vector3(m.x, m.y, half)); here++; Sb15ByWall++; Sb10YardCars++; if (truck) Sb15Vans++; }
                            break;
                        }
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
            if (m.x < fdMin.x + 3f || m.y < fdMin.y + 3f || m.x > fdMin.x + TileSize - 3f || m.y > fdMin.y + TileSize - 3f || !Sb15Bare(map, m) || WayHere(m) || TracedStallsOn && TsZone(m)) return false;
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
            // (round 19) the yard's asphalt does not reach the wall everywhere (a strip of ground lies along it): the truck stands as near as it can
            bool room = false;
            for (int t = 0; t < 8 && !room; t++, m += room ? Vector2.zero : n * 0.7f)
            {
                room = true;
                for (int k = 0; k < 4 && room; k++) room = Sb10Asphalt(map, m + n * (k * 1.8f - 2.4f), false, out _);
                if (room) break;
            }
            if (!room || Sb15Taken(m, 1f)) return;
            if (Sb10Park(map, tm, m, n, 10)) { Sb15Vans++; Sb10YardCars++; }
        }

        // ---- before a plant's wall, where its yard is too shallow for a row of stalls: cars parked along it, none before a door
        static readonly List<Vector4> sb15Along = new List<Vector4>();
        static void Sb15CarAlong(Vector2 p, Vector2 n) { if (SmallBldg3StripOn && Sb15FillOn) sb15Along.Add(new Vector4(p.x, p.y, n.x, n.y)); }
        static void Sb15Along(CityMap map, TileMeshes tm, Vector4 v)
        {
            Vector2 n = new Vector2(v.z, v.w), t = new Vector2(-n.y, n.x), m = new Vector2(v.x, v.y) + n * 2.05f; uint h = Sb4Hash(m, 1531u);
            if ((h & 15u) >= 11u) return;
            // (round 19) one in six a box truck; and out from the wall to where the yard's asphalt starts (slide 21: a strip of ground lies between)
            bool truck = (h >> 5) % 6u == 0u; float half = truck ? 3.4f : 2.3f;
            for (int d = 0; d < 15; d++, m += n * 0.5f)
            {
                bool ok = true;
                for (int k = 0; k < 6 && ok; k++) ok = Sb10Asphalt(map, m + t * ((k % 3 - 1) * half) + n * (k < 3 ? -0.8f : 1.0f), false, out _);
                if (!ok || !Sb10Asphalt(map, m + n * 3.6f, false, out _)) continue;   // (and a way past it)
                if (Sb15Taken(m, 1.2f) || Sb15Taken(m + t * half, 0.6f) || Sb15Taken(m - t * half, 0.6f)) return;
                foreach (var o in sb15AlongAt) if ((new Vector2(o.x, o.y) - m).magnitude < half + o.z + 0.8f) return;
                if (Sb10Park(map, tm, m, (h & 16u) == 0u ? t : -t, truck ? 10 : -1)) { sb15AlongAt.Add(new Vector3(m.x, m.y, half)); Sb15ByWall++; Sb10YardCars++; if (truck) Sb15Vans++; }
                return;
            }
        }
        static readonly List<Vector3> sb15AlongAt = new List<Vector3>();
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

        public static string Sb15Counts => $"bare asphalt: {Sb15Areas} areas, {Sb15Stalls} stalls, {Sb15Cars} cars, {Sb15Vans} vans at loading doors, {Sb18Lamps} lamps in the lots, {LgWallLamps} on plants' walls, {Sb15ByWall} cars along a plant's wall";
    }
}
