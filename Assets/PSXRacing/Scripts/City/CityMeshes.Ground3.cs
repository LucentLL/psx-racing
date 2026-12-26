using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.City
{
    // ======================================================================
    //  GROUND-1224 (PSX_CITY_GROUND3 = 1 / 0; the default: Ground3On, below. It shapes baked tiles). The owner, 12-24, slide 6: "Sections off road still
    //  regularly have sharp angles and random patches (often with concrete, too)".
    //
    //  WHAT MADE THEM (tools/city/ground_map.py over the tiles of his race routes):
    //    1. LOOSE SLABS. A surveyed driveway joins the street by its mouth (SurveyDrive). Where the mouth is refused - the
    //       junction's fan is too near, the road is further off than a mouth reaches, the plan has none - the driveway stayed: a
    //       slab of concrete in the middle of the lawn. Now the mouth is first slid along the driveway's own frontage to where one
    //       may stand; else its end is led on to the back of the walk. What still meets nothing - no street, no walk, no lot, no wall
    //       and no other paving that does - is not laid.
    //    2. CHOPPED YARDS. Where the survey says nothing the game guesses an asphalt yard in every commercial parcel, and it
    //       asked the survey per 64 m cell: a parcel the survey covers in part kept squares and single triangles of asphalt in the
    //       cells it left out. Now the line between the two wanders and is cut clean, and a scrap of a yard is lawn.
    //    3. THE CHEQUER. A median's verdict is given by whole 8 m cells (G2MedOverride). In Uptown, where a block of buildings
    //       stands between a street's two carriageways, that cut squares of lawn out of the paved block. There the outlines decide.
    //    4. UPTOWN'S BANDS. Within 1.1 km of the Square a 7 m band of concrete lay behind every walk, building or none, and stopped square in the
    //       grass. Now it lies along the walls it leads to.
    //    5. SIX PLACES that an overhead photo has settled stay as they were (g3SettledYards, g3SettledBlocks).
    //  Real paving stays: lots, walks, pads, every driveway that is joined to anything.
    // ======================================================================
    public static partial class CityMeshes
    {
        public static bool Ground3On = System.Environment.GetEnvironmentVariable("PSX_CITY_GROUND3") != "0";

        public static class G3Stats
        {
            public static int slid, loose, joined, led, atWall; public static float looseM2;
            public static void Reset() { slid = loose = joined = led = atWall = 0; looseM2 = 0f; }
            public static string Line() => $"ground3 {(Ground3On ? "ON" : "off")}: {slid} mouths slid along their frontage, {led} driveways led on to the walk, {atWall} slabs at a wall kept, {loose} loose driveways not laid ({looseM2:0} m2), {joined} asked and joined";
        }

        // ---- 1. the loose slabs ----------------------------------------------
        static CityMap g3For; static sbyte[] g3Joined;                                 // per lot: 0 not asked, 1 joined, -1 loose
        static Dictionary<int, List<int>> g3MouthsOf;                                  // per lot: its mouths
        static Dictionary<int, Vector2[]> g3Was;                                       // per driveway led on: its ring before (what is asked of a lot must not hang on the order of the tiles)
        static Vector2[] G3Ring(CityMap map, int li) => g3Was.TryGetValue(li, out var r) ? r : map.lots[li].ring;
        /// <summary>Two pieces of paving this near are one (a survey polygon is cut along parcels), and a walk's or a road's edge this near is met.</summary>
        const float G3JoinM = 0.9f;

        static void G3Bind(CityMap map)
        {
            if (g3For == map && g3Joined != null && g3Joined.Length == map.lots.Length) return;
            g3For = map; g3Joined = new sbyte[map.lots.Length]; g3MouthsOf = new Dictionary<int, List<int>>(); g3Was = new Dictionary<int, Vector2[]>();
            for (int i = 0; svMouths != null && i < svMouths.Length; i++)
            {
                if (!g3MouthsOf.TryGetValue(svMouths[i].poly, out var l)) g3MouthsOf[svMouths[i].poly] = l = new List<int>(2);
                l.Add(i);
            }
        }

        /// <summary>Every driveway in or just beside the tile asked before its lots are gathered: one led on may reach over the tile's edge.</summary>
        static void G3LeadIn(CityMap map, Trims trims, int tx, int tz, Vector2 min, Vector2 max)
        {
            if (map.surveyLotsFrom < 0 || surveyMapFor != map) return;
            for (int dx = -1; dx <= 1; dx++) for (int dz = -1; dz <= 1; dz++)
            {
                var l = LotsInTile(map, tx + dx, tz + dz); if (l == null) continue;
                foreach (int li in l.ToArray()) { var b = map.lots[li].box; if (b.z > min.x - 14f && b.x < max.x + 14f && b.w > min.y - 14f && b.y < max.y + 14f) G3LooseDrive(map, trims, li); }
            }
        }

        /// <summary>(tools) What G3LooseDrive knows of a driveway.</summary>
        static string G3Why(CityMap map, int li)
        {
            if (g3Joined == null || svMouths == null) return ""; string t = $"ring {map.lots[li].ring.Length} points {SvRingArea(map.lots[li].ring):0} m2 joined {g3Joined[li]} wall {G3AtWall(map, map.lots[li])} led {g3Was.ContainsKey(li)}";
            if (g3MouthsOf.TryGetValue(li, out var ms)) foreach (int m in ms) t += $", mouth {m} state {svDriveState[m]} e{svMouths[m].edge} s {svMouths[m].s:0} reach {svMouths[m].reach:0.0}";
            return t;
        }

        /// <summary>Is surveyed driveway <paramref name="li"/> a slab that meets nothing? (Any other lot: false.)</summary>
        public static bool G3LooseDrive(CityMap map, Trims trims, int li)
        {
            if (map.surveyLotsFrom < 0 || surveyMapFor != map || li < map.surveyLotsFrom || map.lots[li].survey != 2) return false;
            G3Bind(map);
            if (g3Joined[li] != 0) return g3Joined[li] < 0;
            // the whole group of driveways that touch each other, until one of them meets something
            var group = new List<int> { li }; var seen = new HashSet<int> { li }; bool joined = false;
            for (int h = 0; h < group.Count && !joined; h++)
            {
                int a = group[h]; var A = map.lots[a];
                if (g3Joined[a] > 0) { joined = true; break; }
                if (g3MouthsOf.TryGetValue(a, out var ms)) foreach (int m in ms) if (SurveyDrive(map, trims, m) != null) { joined = true; break; }
                if (joined || (ms != null ? G3MouthMeets(map, ms) : G3MeetsRoad(map, A))) { joined = true; break; }
                var b = A.box;
                for (int tx = Mathf.FloorToInt((b.x - 1f) / TileSize); tx <= Mathf.FloorToInt((b.z + 1f) / TileSize) && !joined; tx++)
                    for (int tz = Mathf.FloorToInt((b.y - 1f) / TileSize); tz <= Mathf.FloorToInt((b.w + 1f) / TileSize) && !joined; tz++)
                    {
                        var l = LotsInTile(map, tx, tz); if (l == null) continue;
                        foreach (int o in l)
                        {
                            if (seen.Contains(o)) continue;
                            var B = map.lots[o];
                            if (B.box.z < b.x - G3JoinM || B.box.x > b.z + G3JoinM || B.box.w < b.y - G3JoinM || B.box.y > b.w + G3JoinM) continue;
                            if (!G3RingsMeet(G3Ring(map, a), G3Ring(map, o))) continue;
                            seen.Add(o);
                            if (B.survey != 2) { joined = true; break; }   // (a lot, a private walk)
                            group.Add(o);
                        }
                    }
            }
            // (GROUND-1224) a real driveway that lacks its last metres to the walk gets them; the curb stays whole there (the corner's fan has it)
            group.Sort();
            if (!joined) foreach (int g in group) if (G3Connect(map, g)) { joined = true; G3Stats.led++; break; }
            // ...and a slab at a house's wall is its patio or its garage's apron: it stays
            if (!joined) foreach (int g in group) if (G3AtWall(map, map.lots[g])) { joined = true; G3Stats.atWall++; break; }
            foreach (int g in group) if (joined || g3Joined[g] == 0) g3Joined[g] = (sbyte)(joined ? 1 : -1);
            if (joined) G3Stats.joined++;
            else foreach (int g in group) { G3Stats.loose++; G3Stats.looseM2 += SvRingArea(map.lots[g].ring); }
            return !joined;
        }

        /// <summary>The nearest mouth of driveway <paramref name="li"/> that could not be built: its end is led on to the back of the walk (or the
        /// pavement's edge where there is none), as wide as it is. False: no mouth, too far, or its end is no plain end.</summary>
        static bool G3Connect(CityMap map, int li)
        {
            const float MostM = 13f;
            if (!g3MouthsOf.TryGetValue(li, out var ms)) return false;
            var L = map.lots[li]; int bm = -1; float gap = MostM, to = 0f;
            foreach (int k in ms)
            {
                var m = svMouths[k]; var e = map.edges[m.edge]; float s = Mathf.Clamp(m.s, 0f, e.length); if (e.tunnel || e.ElevatedAt(s)) continue;
                LineModel.Extents(e, s, out float eM, out float eP); float v = (m.side > 0 ? eP : eM) + Mathf.Max(0f, PlannedWalkW(map, e, m.side, s)) - 0.3f;
                if (m.reach - v < gap) { gap = m.reach - v; bm = k; to = v; }
            }
            if (bm < 0 || gap < 0.05f) return false;
            var M = svMouths[bm]; var E = map.edges[M.edge]; float s0 = Mathf.Clamp(M.s, 0f, E.length); var P = E.PointAt(s0); var N = LineModel.SectionLeft(E, s0) * (M.side > 0 ? 1f : -1f); var T = new Vector2(N.y, -N.x) * (M.side > 0 ? 1f : -1f);
            int n = L.ring.Length; var u = new float[n]; var w = new float[n]; float lo = float.MaxValue;
            for (int i = 0; i < n; i++) { var d = L.ring[i] - P; u[i] = Vector2.Dot(d, T); w[i] = Vector2.Dot(d, N); if (Mathf.Abs(u[i]) < 25f) lo = Mathf.Min(lo, w[i]); }
            if (lo > to + MostM || lo <= to) return false;
            // the end that looks at the street: one run of the ring's points
            int from = -1, count = 0, runs = 0; bool F(int i) => w[i] < lo + 1.4f && Mathf.Abs(u[i]) < 25f;
            for (int i = 0; i < n; i++) if (F(i) && !F((i + n - 1) % n)) { runs++; from = i; }
            if (runs != 1) return false;
            while (count < n && F((from + count) % n)) count++;
            int last = (from + count - 1) % n; float ua = u[from], ub = u[last]; float dir = count > 1 ? Mathf.Sign(ub - ua) : M.side > 0 ? 1f : -1f;
            float mid = 0.5f * (ua + ub), half = Mathf.Clamp(0.5f * Mathf.Abs(ub - ua), 1.35f, 3.2f);
            Vector2 A = P + T * (mid - dir * half) + N * to, B = P + T * (mid + dir * half) + N * to;
            // (over nobody's house, lot or water on the way)
            for (int k = 1; k < 4; k++) { var q = Vector2.Lerp(0.5f * (L.ring[from] + L.ring[last]), 0.5f * (A + B), k / 4f); if (G3Footprint(map, q, 0f)) return false; }
            var ring = new List<Vector2>(n + 2); for (int i = 0; i < n; i++) { int k = (from + i) % n; if (i == 0) { ring.Add(L.ring[k]); if (count == 1) { ring.Add(A); ring.Add(B); } } else if (i == count - 1) { ring.Add(A); ring.Add(B); ring.Add(L.ring[k]); } else if (i > count - 1) ring.Add(L.ring[k]); }
            float x0 = Mathf.Min(L.box.x, Mathf.Min(A.x, B.x)), z0 = Mathf.Min(L.box.y, Mathf.Min(A.y, B.y)), x1 = Mathf.Max(L.box.z, Mathf.Max(A.x, B.x)), z1 = Mathf.Max(L.box.w, Mathf.Max(A.y, B.y));
            g3Was[li] = L.ring; L.ring = ring.ToArray(); L.box = new Vector4(x0, z0, x1, z1);
            // (a tile the end reaches into knows the lot now too)
            for (int tx = Mathf.FloorToInt(x0 / TileSize); tx <= Mathf.FloorToInt(x1 / TileSize); tx++) for (int tz = Mathf.FloorToInt(z0 / TileSize); tz <= Mathf.FloorToInt(z1 / TileSize); tz++)
            {
                long key = LotTileKey(tx, tz); if (!lotsByTile.TryGetValue(key, out var l)) lotsByTile[key] = l = new List<int>(2); if (!l.Contains(li)) l.Add(li);
            }
            return true;
        }

        static bool G3Footprint(CityMap map, Vector2 p, float near)
        {
            int tx = Mathf.FloorToInt(p.x / TileSize), tz = Mathf.FloorToInt(p.y / TileSize);
            for (int dx = -1; dx <= 1; dx++) for (int dz = -1; dz <= 1; dz++)
            {
                var fl = map.FootprintsInTile(tx + dx, tz + dz); if (fl == null) continue;
                foreach (int fi in fl)
                {
                    var f = map.footprints[fi]; if (f.replaced || f.pts == null || f.pts.Length < 3) continue; float R = Mathf.Sqrt(f.hu * f.hu + f.hv * f.hv) + near + 0.5f; if ((f.centre - p).sqrMagnitude > R * R) continue;
                    if (G2InPoly(f.pts, p)) return true;
                    if (near > 0f) for (int i = 0, j = f.pts.Length - 1; i < f.pts.Length; j = i++) if (G3SegD2(p, f.pts[j], f.pts[i]) < near * near) return true;
                }
            }
            return false;
        }
        static bool G3AtWall(CityMap map, CityMap.Lot L) { foreach (var p in L.ring) if (G3Footprint(map, p, 1.6f)) return true; return false; }

        /// <summary>Does a driveway that has mouths of its own already reach the walk (or the pavement) of the street one of them is on?</summary>
        static bool G3MouthMeets(CityMap map, List<int> ms)
        {
            foreach (int k in ms)
            {
                var m = svMouths[k]; var e = map.edges[m.edge]; float s = Mathf.Clamp(m.s, 0f, e.length); if (e.tunnel || e.ElevatedAt(s)) continue;
                LineModel.Extents(e, s, out float eM, out float eP); if (m.reach <= (m.side > 0 ? eP : eM) + Mathf.Max(0f, PlannedWalkW(map, e, m.side, s)) + 0.1f) return true;
            }
            return false;
        }

        /// <summary>Does the ring come to a road's pavement or the back of its walk (a car or a foot gets on to it)?</summary>
        static bool G3MeetsRoad(CityMap map, CityMap.Lot L)
        {
            for (int i = 0, j = L.ring.Length - 1; i < L.ring.Length; j = i++)
            {
                Vector2 a = L.ring[j], b = L.ring[i]; int n = Mathf.Clamp(Mathf.CeilToInt((b - a).magnitude / 1.5f), 1, 40);
                for (int k = 0; k < n; k++)
                {
                    var p = Vector2.Lerp(a, b, (float)k / n);
                    if (!map.NearestRoadPoint(p, 30f, false, out int ei, out float s, out float d) || ei < 0) continue;
                    var e = map.edges[ei]; if (e.ElevatedAt(s)) continue;
                    LineModel.Extents(e, s, out float eM, out float eP);
                    int side = Vector2.Dot(p - e.PointAt(s), LineModel.SectionLeft(e, s)) > 0f ? 1 : -1;
                    if (d <= (side > 0 ? eP : eM) + Mathf.Max(0f, PlannedWalkW(map, e, side, s)) + 0.4f) return true;
                }
            }
            return false;
        }

        static bool G3RingsMeet(Vector2[] A, Vector2[] B)
        {
            foreach (var p in A) if (InRing(B, p)) return true;
            foreach (var p in B) if (InRing(A, p)) return true;
            const float J2 = G3JoinM * G3JoinM;
            for (int i = 0, j = A.Length - 1; i < A.Length; j = i++)
                for (int k = 0, l = B.Length - 1; k < B.Length; l = k++)
                    if (G3SegD2(A[i], B[l], B[k]) < J2 || G3SegD2(B[k], A[j], A[i]) < J2) return true;
            return false;
        }
        static float G3SegD2(Vector2 p, Vector2 a, Vector2 b)
        {
            var d = b - a; float l2 = d.sqrMagnitude, t = l2 > 1e-8f ? Mathf.Clamp01(Vector2.Dot(p - a, d) / l2) : 0f;
            return (p - a - d * t).sqrMagnitude;
        }

        /// <summary>A mouth the junction's fan refuses: the nearest place along the driveway's own frontage (the plan's s0 to s1) where one
        /// may stand, no narrower than a car needs. True: <paramref name="s"/> and <paramref name="hw"/> are it.</summary>
        static bool G3SlideMouth(CityMap map, Trims trims, int mi, CityMap.Edge e, ref float s, ref float hw)
        {
            const float MostM = 12f; G3Bind(map); var m = svMouths[mi]; float lo = 0f, hi = e.length;
            // a car park that another street mouth already serves needs no second one: one entrance less is truer than one through a planted strip
            if (map.lots[m.poly].survey == 1 && g3MouthsOf.TryGetValue(m.poly, out var ms))
                foreach (int k in ms)
                {
                    if (k == mi) continue; if (k < mi) return false;   // (the first of them may slide)
                    var o = svMouths[k]; var oe = map.edges[o.edge]; float os = Mathf.Clamp(o.s, 0f, oe.length); if (oe.tunnel || oe.ElevatedAt(os)) continue;
                    float w = Mathf.Max(1.2f, o.half) + CityHouses.FlareM + 1f; bool clear2 = true;
                    for (int q = 0; q < 2; q++) { int nd = q == 0 ? oe.a : oe.b; if (trims.patch[nd] && map.nodeEdges[nd].Count >= 3 && (q == 0 ? os : oe.length - os) < trims.TrimAt(oe, nd) + w) clear2 = false; }
                    if (clear2) return false;
                }
            for (int k = 0; k < 2; k++)
            {
                int nd = k == 0 ? e.a : e.b;
                if (!trims.patch[nd] || map.nodeEdges[nd].Count < 3) continue;
                float clear = trims.TrimAt(e, nd) + CityHouses.FlareM + 1f;
                if (k == 0) lo = Mathf.Max(lo, clear); else hi = Mathf.Min(hi, e.length - clear);
            }
            lo = Mathf.Max(lo, Mathf.Min(m.s0, m.s1)); hi = Mathf.Min(hi, Mathf.Max(m.s0, m.s1));   // (on its own frontage)
            float half = Mathf.Min(hw, 0.5f * (hi - lo));
            if (half < 1.35f) return false;
            float to = Mathf.Clamp(s, lo + half, hi - half); if (Mathf.Abs(to - s) > MostM) return false;
            s = to; hw = half; G3Stats.slid++;
            return true;
        }

        // ---- 2. the chopped yards ---------------------------------------------
        // Where the survey is silent the guess stands, but not up to a ruler line on the 64 m grid any more: the line between them wanders (a
        // contour of the cells' coverage, warped by some metres) and is cut through the lattice like the wood's edge; and what is left of a yard
        // between that line, trees, roads, buildings and lots is dropped where it is a scrap or touches no road, wall or lot. (Measured on the county's overhead photos: a cut yard
        // is paved or gravel past the cut in 6 of 8 places, so it is kept; the two that were lawn are scraps of 164 and 227 m2.)
        const float G3Cell = 4f;
        /// <summary>A guessed yard smaller than this is a scrap (m2).</summary>
        public static float G3YardMinM2 = 250f;

        static float G3Noise(float x, float y)
        {
            float H(int a, int b) { uint h = (uint)(a * 374761393 + b * 668265263); h = (h ^ (h >> 13)) * 1274126177u; return ((h ^ (h >> 16)) & 0xFFFF) / 65535f; }
            int i = Mathf.FloorToInt(x), j = Mathf.FloorToInt(y); float u = x - i, v = y - j; u = u * u * (3f - 2f * u); v = v * v * (3f - 2f * v);
            return Mathf.Lerp(Mathf.Lerp(H(i, j), H(i + 1, j), u), Mathf.Lerp(H(i, j + 1), H(i + 1, j + 1), u), v) - 0.5f;
        }

        /// <summary>Has the county looked here: 1 in the middle of its cells, 0 outside, a wandering 0.5 between.</summary>
        static float G3Cov(CityMap map, Vector2 p)
        {
            if (!SurveyGroundOn || !SurveyLotsOn || map == null) return 0f;
            float r = Mathf.Clamp01(((p - map.uptown).magnitude + 14f * G3Noise(p.x / 23f, p.y / 23f) - G2UptownM) / 40f + 0.5f);
            if (r <= 0f) return 0f;
            float x = p.x + 26f * G3Noise(p.x / 47f + 11f, p.y / 47f) + 9f * G3Noise(p.x / 15f, p.y / 15f + 5f), z = p.y + 26f * G3Noise(p.x / 47f, p.y / 47f + 31f) + 9f * G3Noise(p.x / 15f + 7f, p.y / 15f);
            float gx = x / svCell - 0.5f, gz = z / svCell - 0.5f; int i = Mathf.FloorToInt(gx), j = Mathf.FloorToInt(gz); gx -= i; gz -= j;
            float C(int a, int b) => SurveyCoveredAt(map, new Vector2((a + 0.5f) * svCell, (b + 0.5f) * svCell)) ? 1f : 0f;
            float cov = r * Mathf.Lerp(Mathf.Lerp(C(i, j), C(i + 1, j), gx), Mathf.Lerp(C(i, j + 1), C(i + 1, j + 1), gx), gz);
            for (int k = 0; k < g3SettledYards.Length; k++) if (G4YardLine(k)) { var q = g3SettledYards[k]; cov -= 0.45f * Mathf.Clamp01(2f - 1.25f * (new Vector2(p.x - q.x, p.y - q.y)).magnitude / q.z); }   // (GROUND-143) a yard a photo has confirmed: the same wandering line, further out
            return cov;
        }

        /// <summary>That line through a lattice cell, added to the cell's cuts where it parts two classes (as G2CanopyContour does the wood's).</summary>
        static void G3CovContour(CityMap map, float cx0, float cz0, float cx1, float cz1)
        {
            float a = G3Cov(map, new Vector2(cx0, cz0)) - 0.5f, b = G3Cov(map, new Vector2(cx1, cz0)) - 0.5f, c = G3Cov(map, new Vector2(cx1, cz1)) - 0.5f, d = G3Cov(map, new Vector2(cx0, cz1)) - 0.5f;
            bool A = a >= 0f, B = b >= 0f, C = c >= 0f, D = d >= 0f; if (A == B && B == C && C == D) return;
            Vector2 e0 = default, e1 = default, e2 = default, e3 = default; int n = 0;
            void E(Vector2 q) { if (n == 0) e0 = q; else if (n == 1) e1 = q; else if (n == 2) e2 = q; else e3 = q; n++; }
            if (A != B) E(new Vector2(Mathf.Lerp(cx0, cx1, a / (a - b)), cz0)); if (B != C) E(new Vector2(cx1, Mathf.Lerp(cz0, cz1, b / (b - c))));
            if (C != D) E(new Vector2(Mathf.Lerp(cx1, cx0, c / (c - d)), cz1)); if (D != A) E(new Vector2(cx0, Mathf.Lerp(cz1, cz0, d / (d - a))));
            for (int k = 0; k + 1 < n; k += 2)
            {
                Vector2 p0 = k == 0 ? e0 : e2, p1 = k == 0 ? e1 : e3, dd = p1 - p0; float len = dd.magnitude; if (len < 0.05f) continue;
                dd /= len; var side = new Vector2(-dd.y, dd.x) * 0.8f; bool parts = false;
                for (int q = 0; q < 5 && !parts; q++) { var m = Vector2.Lerp(p0, p1, (q + 0.5f) / 5f); parts = G2ClassAt(m + side) != G2ClassAt(m - side); }
                if (!parts) continue;
                if (g2SegPoolN >= g2SegPool.Count) g2SegPool.Add(new Vector2[2]);
                var sg = g2SegPool[g2SegPoolN++]; sg[0] = p0 - dd * 0.01f; sg[1] = p1 + dd * 0.01f; g2CellRects.Add(sg);
            }
        }

        // ---- settled by a photo ------------------------------------------------
        // Six places where the overhead photo (NC OneMap 2023) shows paving that neither the map nor the survey has, and the rules below would take
        // away what is there today: they stay as they were. Yards: x, z, radius. Blocks: a point in the block, whose street sides keep their paved band.
        static readonly Vector3[] g3SettledYards = { new Vector3(-2288f, 3475f, 40f), new Vector3(-3832f, 4363f, 32f), new Vector3(-2829f, 6278f, 50f) };
        static readonly Vector2[] g3SettledBlocks = { new Vector2(-1843f, 4360f), new Vector2(-2374f, 5287f), new Vector2(-1989f, 4910f) };
        /// <summary>A yard of today that a photo has confirmed (the survey's cells alone, no wandering line).</summary>
        static bool G3SettledYard(CityMap map, Vector2 p)
        {
            for (int k = 0; k < g3SettledYards.Length; k++) { var q = g3SettledYards[k]; if (!G4YardLine(k) && (p.x - q.x) * (p.x - q.x) + (p.y - q.y) * (p.y - q.y) < q.z * q.z) return !SurveyGroundAt(map, p); }
            return false;
        }
        /// <summary>Does a point behind a walk belong to a settled block (no road between them)?</summary>
        static bool G3SettledBlock(CityMap map, Vector2 p)
        {
            foreach (var q in g3SettledBlocks)
            {
                var d = q - p; float m = d.magnitude; if (m > 130f) continue; d /= Mathf.Max(m, 0.01f); bool same = true;
                for (float t = 0f; t < m && same; t += 2f) same = !map.NearestRoadPoint(p + d * t, 1.5f, false, out int e, out _, out _) || e < 0;
                if (same) return true;
            }
            return false;
        }

        sealed class G3Par { public int x0, z0, nx, nz; public int[] lab; public List<bool> yard; }
        static readonly Dictionary<int, G3Par> g3Par = new Dictionary<int, G3Par>(); static CityMap g3ParFor;
        public struct G3Patch { public Vector2 at; public float m2; public int parcel, kind; public bool yard; }

        /// <summary>Is a point of yard parcel <paramref name="pi"/> yard: on the guess's side of the line, and in no scrap? (The caller has looked at the ring, the holes and the trees.)</summary>
        static bool G3YardAt(CityMap map, int pi, Vector2 p)
        {
            var g = G3ParcelOf(map, pi, null);
            if (g == null) return true;    // (no surveyed cell near it: all guessed, as ever)
            if (G3SettledYard(map, p)) return true;   // (its edge ran along the survey's 64 m cells: ruled lines)
            if (G3Cov(map, p) >= 0.5f) return false;
            int i = Mathf.FloorToInt(p.x / G3Cell) - g.x0, j = Mathf.FloorToInt(p.y / G3Cell) - g.z0, best = 0; float bd = 9f;
            // (a point beside a wall or under a tree's edge lies in a blocked cell: the nearest patch's)
            for (int dj = -1; dj <= 1; dj++) for (int di = -1; di <= 1; di++)
            {
                int a = i + di, b = j + dj; if (a < 0 || b < 0 || a >= g.nx || b >= g.nz) continue;
                int l = g.lab[b * g.nx + a]; if (l <= 0) continue;
                float d = new Vector2((g.x0 + a + 0.5f) * G3Cell - p.x, (g.z0 + b + 0.5f) * G3Cell - p.y).magnitude / G3Cell; if (di == 0 && dj == 0) d = 0f;
                if (d < bd) { bd = d; best = l; }
            }
            return best > 0 && g.yard[best];
        }

        static G3Par G3ParcelOf(CityMap map, int pi, List<G3Patch> list)
        {
            if (g3ParFor != map) { g3ParFor = map; g3Par.Clear(); }
            if (list == null && g3Par.TryGetValue(pi, out var g)) return g;
            var pc = parcels[pi]; bool any = false;
            for (float x = pc.box.x - 32f; x < pc.box.z + 64f && !any; x += 32f) for (float z = pc.box.y - 32f; z < pc.box.w + 64f && !any; z += 32f) any = SurveyCoveredAt(map, new Vector2(x, z));
            if (!any) { g3Par[pi] = null; return null; }
            g = new G3Par { x0 = Mathf.FloorToInt(pc.box.x / G3Cell), z0 = Mathf.FloorToInt(pc.box.y / G3Cell), yard = new List<bool> { false } };
            g.nx = Mathf.FloorToInt(pc.box.z / G3Cell) - g.x0 + 1; g.nz = Mathf.FloorToInt(pc.box.w / G3Cell) - g.z0 + 1; g.lab = new int[g.nx * g.nz];
            // (-1 open, -2 a road or a lot, -3 a building: what a yard belongs to)
            for (int j = 0; j < g.nz; j++) for (int i = 0; i < g.nx; i++) { var q = new Vector2((g.x0 + i + 0.5f) * G3Cell, (g.z0 + j + 0.5f) * G3Cell); int o = G3Open(map, pc, q); g.lab[j * g.nx + i] = o >= 2 ? -o : o == 1 && G3Cov(map, q) < 0.5f ? -1 : 0; }
            var st = new List<int>();
            for (int k0 = 0; k0 < g.lab.Length; k0++)
            {
                if (g.lab[k0] != -1) continue;
                int id = g.yard.Count; bool met = false; st.Clear(); st.Add(k0); g.lab[k0] = id;
                for (int h = 0; h < st.Count; h++)
                {
                    int k = st[h], i = k % g.nx, j = k / g.nx;
                    for (int q = 0; q < 9 && !met; q++) { int a = i + q % 3 - 1, b = j + q / 3 - 1; if (a >= 0 && b >= 0 && a < g.nx && b < g.nz && g.lab[b * g.nx + a] <= -2) met = true; }
                    if (i > 0 && g.lab[k - 1] == -1) { g.lab[k - 1] = id; st.Add(k - 1); }
                    if (i + 1 < g.nx && g.lab[k + 1] == -1) { g.lab[k + 1] = id; st.Add(k + 1); }
                    if (j > 0 && g.lab[k - g.nx] == -1) { g.lab[k - g.nx] = id; st.Add(k - g.nx); }
                    if (j + 1 < g.nz && g.lab[k + g.nx] == -1) { g.lab[k + g.nx] = id; st.Add(k + g.nx); }
                }
                float m2 = st.Count * G3Cell * G3Cell; // (a court: a scrap that buildings close in is what they stand round, whatever its size)
                int wall = 0, rim = 0; foreach (int k in st) for (int q = 0; q < 4; q++) { int a = k % g.nx + (q == 0 ? 1 : q == 1 ? -1 : 0), b = k / g.nx + (q == 2 ? 1 : q == 3 ? -1 : 0); int l = a < 0 || b < 0 || a >= g.nx || b >= g.nz ? 0 : g.lab[b * g.nx + a]; if (l == id) continue; rim++; if (l == -3) wall++; }
                met &= m2 >= G3YardMinM2 || wall >= 0.5f * rim;
                g.yard.Add(met);
                if (list != null) { int m = st[st.Count / 2]; list.Add(new G3Patch { at = new Vector2((g.x0 + m % g.nx + 0.5f) * G3Cell, (g.z0 + m / g.nx + 0.5f) * G3Cell), m2 = m2, parcel = pi, kind = pc.kind, yard = met }); }
            }
            return g3Par[pi] = g;
        }

        /// <summary>1 open ground of a yard parcel: in its ring, no hole, no wood; 2 a road, a lot of the map's or the survey's; 3 a building; else 0.</summary>
        static int G3Open(CityMap map, Parcel pc, Vector2 p)
        {
            if (!G2InPoly(pc.ring, p) || (G2YardRule[pc.kind] != 1 && G4Canopy(p.x, p.y) >= G2CanopyThr)) return 0;
            if (map.NearestRoadPoint(p, 24f, false, out int ei, out float s, out float d) && ei >= 0 && d < map.edges[ei].width * 0.5f + 1f) return 2;
            int tx = Mathf.FloorToInt(p.x / TileSize), tz = Mathf.FloorToInt(p.y / TileSize);
            long key = ((long)tx << 32) ^ (uint)tz;
            if (parcelTiles.TryGetValue(key, out var pl)) foreach (int k in pl) if (parcels[k].hole && G2InPoly(parcels[k].ring, p)) return 0;
            var fl = map.FootprintsInTile(tx, tz); if (fl != null) foreach (int fi in fl) { var f = map.footprints[fi]; if (!f.replaced && f.pts != null && (f.centre - p).sqrMagnitude < f.hu * f.hu + f.hv * f.hv + 1f && G2InPoly(f.pts, p)) return 3; }
            var ll = LotsInTile(map, tx, tz);
            if (ll != null) foreach (int li in ll) { var L = map.lots[li]; if (p.x >= L.box.x && p.x <= L.box.z && p.y >= L.box.y && p.y <= L.box.w && InRing(L.ring, p)) return 2; }
            return 1;
        }

        /// <summary>Every patch of every yard parcel the survey reaches (tools).</summary>
        public static List<G3Patch> G3Patches(CityMap map)
        {
            EnsureParcels(); var list = new List<G3Patch>(); if (parcels == null) return list;
            for (int pi = 0; pi < parcels.Length; pi++) { var pc = parcels[pi]; if (!pc.hole && G2YardRule[pc.kind] != 0 && (!G2YardNeedsBuilding || ParcelHasBuilding(map, pi))) G3ParcelOf(map, pi, list); }
            return list;
        }

        /// <summary>For the ground tools, with the tile just built: why a lattice cell is what it is.</summary>
        public static string G3Ask(CityMap map, Vector2 p)
        {
            var c = new Vector2((Mathf.Floor(p.x / LatticeCell) + 0.5f) * LatticeCell, (Mathf.Floor(p.y / LatticeCell) + 0.5f) * LatticeCell);
            bool road = map.NearestRoadPoint(c, 60f, true, out int ei, out float s, out float d) && ei >= 0;
            return $"({c.x:0},{c.y:0}): {(c - map.uptown).magnitude:0} m from the Square, cell {G2MedOverride(map, Mathf.FloorToInt(p.x / LatticeCell), Mathf.FloorToInt(p.y / LatticeCell))}, class {G2ClassAt(c)}, twin median {InTwinMedian(map, c)}, " +
                   $"median kind {MedianCellKind(map, c)} accepted {MedCellAccepted()}, block {G3BlockNotMedian(map, c)}, nearest road {(road ? $"e{ei} '{map.edges[ei].name}' {d:0.0} m one-way {map.edges[ei].oneway}" : "none")}{G3AskMore(map, c)}";
        }

        static string G3AskMore(CityMap map, Vector2 c)
        {
            var t = new System.Text.StringBuilder($", canopy {CityCanopy.Fraction(c.x, c.y):0.00}, surveyed {G3Cov(map, c):0.00}, yard {G2InYard(c)}, parcels");
            long key = ((long)Mathf.FloorToInt(c.x / TileSize) << 32) ^ (uint)Mathf.FloorToInt(c.y / TileSize);
            if (parcels != null && parcelTiles.TryGetValue(key, out var pl)) foreach (int k in pl) if (G2InPoly(parcels[k].ring, c)) t.Append($" {k}(kind {parcels[k].kind}{(parcels[k].hole ? ", hole" : "")})");
            t.Append(", lots"); var ll = LotsInTile(map, Mathf.FloorToInt(c.x / TileSize), Mathf.FloorToInt(c.y / TileSize)); if (ll != null) foreach (int li in ll) if (InRing(map.lots[li].ring, c)) t.Append($" {li}(survey {map.lots[li].survey})");
            return t.ToString();
        }

        // ---- 4. Uptown's frontage ----------------------------------------------
        /// <summary>Paving that is there for its own sake: a building's apron or a surveyed slab; with <paramref name="lots"/> a car park too
        /// (no frontage band: no tile's order may matter). The survey draws the planted strip before a car park where there is one, so only a
        /// ribbon narrower than our walk's own error is closed there.</summary>
        static bool G3Paved(CityMap map, Vector2 p, bool lots)
        {
            int gx = Mathf.FloorToInt((p.x - g2GridX0) / G2GridCell), gz = Mathf.FloorToInt((p.y - g2GridZ0) / G2GridCell);
            if ((uint)gx < G2GridN && (uint)gz < G2GridN && g2Grid[gz * G2GridN + gx] is List<int> l) foreach (int i in l) if (i >= 0 && g2Rects[i].src == 1 && G2In(g2Rects[i], p)) return true;
            var ls = LotsInTile(map, Mathf.FloorToInt(p.x / TileSize), Mathf.FloorToInt(p.y / TileSize)); if (ls == null) return false;
            foreach (int li in ls)
            {
                var L = map.lots[li]; if (L.survey != 2 && !lots) continue; var b = L.box; if (p.x < b.x || p.x > b.z || p.y < b.y || p.y > b.w || !InRing(L.ring, p)) continue;
                bool hole = false; foreach (var h in L.holes) if (InRing(h, p)) { hole = true; break; }
                if (!hole) return true;
            }
            return false;
        }

        /// <summary>The paved band behind an Uptown walk (G2FrontageUptownM), one side at a time: only along the walls it leads to. A wall within
        /// reach of the band paves it; a gap of a passage's width between two walls is closed; each stretch ends square to the street.</summary>
        static void G3Frontage(CityMap map, CityMap.Edge e, int seg, bool close)
        {
            const float StepM = 3f; const int Gap = 4;
            Vector2 a = e.pts[seg], b = e.pts[seg + 1], d = b - a; float len = d.magnitude; if (len < 0.5f) return;
            var u = d / len; var left = new Vector2(-u.y, u.x); int n = Mathf.Max(1, Mathf.CeilToInt(len / StepM)); float st = len / n; var hit = new bool[n]; var laid = new bool[n]; var dist = new float[n];
            // (between the towers of the core the forecourt is paved as far as the wall, wherever the wall stands: a ribbon of grass there is no lawn)
            bool core = Vector2.Distance(0.5f * (a + b), map.uptown) < G2UptownCoreM; float PastM = core ? 9f : 2.5f;
            for (int side = -1; side <= 1; side += 2)
            {
                float ext = e.plan == null ? e.width * 0.5f : side > 0 ? 0.5f * (e.plan.P(e.s[seg]) + e.plan.P(e.s[seg + 1])) : 0.5f * (e.plan.M(e.s[seg]) + e.plan.M(e.s[seg + 1]));
                float off = ext + WalkW, reach = G2FrontageUptownM + PastM; var nn = left * side; var gv = GvSide(map, e.index, side)?[seg];
                for (int i = 0; i < n; i++)
                {
                    var o = a + u * ((i + 0.5f) * st) + nn * off; int tx = Mathf.FloorToInt(o.x / TileSize), tz = Mathf.FloorToInt(o.y / TileSize);
                    dist[i] = G2RayToFootprint(map, -1, tx, tz, o, nn, reach); hit[i] = dist[i] < reach || G3Footprint(map, o, 0f) || G3SettledBlock(map, o); laid[i] = false;
                    if (hit[i] && gv != null && gv[i]) { hit[i] = false; dist[i] = reach; }   // (GROUND-144) planted before the wall, says the photo
                }
                for (int i = 0; i < n; i++)
                {
                    if (!hit[i]) continue;
                    int j = i; while (j + 1 < n) { int k = j + 1; while (k < n && !hit[k]) k++; if (k >= n || k - j - 1 > Gap) break; j = k; }
                    if ((j - i + 1) * st >= 4f || i == 0 || j == n - 1)
                    {
                        float deep = G2FrontageUptownM; if (core) for (int k = i; k <= j; k++) if (dist[k] < reach) deep = Mathf.Max(deep, dist[k] + 0.4f);
                        float w = off + deep, half = 0.5f * (deep + 0.4f); var mid = nn * (off - 0.4f + half);
                        G2Add(a + u * (i * st) + mid, a + u * ((j + 1) * st) + mid, half, i == 0 ? G2Mitre(e, seg, w) : 0.5f, j == n - 1 ? G2Mitre(e, seg + 1, w) : 0.5f, 2);
                        for (int k = i; k <= j; k++) laid[k] = true;
                    }
                    i = j;
                }
                // a plaza (or a building's apron) less than four metres behind the walk, a car park less than two and a half: no ribbon of grass between
                for (int i = 0; i < n && close; i++)
                {
                    float far = 0f; int j = i;
                    for (; j < n && !laid[j]; j++)
                    {
                        var o = a + u * ((j + 0.5f) * st) + nn * off; float at = 0f; for (float t = 0.6f; t < 4f && at <= 0f; t += 0.8f) if (G3Paved(map, o + nn * t, t < 2.4f)) at = t;
                        if (at <= 0f) break; far = Mathf.Max(far, at);
                    }
                    if (far <= 0f) continue;
                    float h = 0.5f * (far + 0.8f); var m = nn * (off - 0.4f + h);
                    G2Add(a + u * (i * st) + m, a + u * (j * st) + m, h, i == 0 ? 0.5f : 0f, j == n ? 0.5f : 0f, 2); i = j - 1;
                }
            }
        }

        // ---- 4b. what was paved stays paved (GROUND-143, 12-25) -------------------
        /// <summary>(GROUND-143) PSX_CITY_KEEPPAVING = 1 / 2 / 0; the default is here. Rule 4 left lawn wherever no wall stands, and in a paved Uptown that was a ragged strip across
        /// a plaza, a wedge beside a walk, a green zigzag on a corner. 1: PC141's band lies again behind every walk, no grass opens it. 2: the band, open where a planted
        /// strip lies before a surveyed car park (4 ft wide and 20 ft long at least; never beside a junction, a slab, a plaza or a second road). 0: rule 4. Open land is
        /// NOT told from a plaza by the survey (it draws no paving at (-2263,5130), which is all plaza): no grass there.</summary>
        static readonly string g3Keep = System.Environment.GetEnvironmentVariable("PSX_CITY_KEEPPAVING");
        public static bool KeepPavingOn = g3Keep != "0", KeepStripsOn = g3Keep == "2";
        static CityMap g3GrassFor; static readonly Dictionary<int, bool[][]> g3Grass = new Dictionary<int, bool[][]>();
        const float G3GrassMinW = 1.2f, G3GrassMinRun = 6f, G3GrassCornerM = 16f;

        /// <summary>Per piece of the street's line, per 3 m of it: grass behind this side's walk? Of the map and the survey alone, over the whole edge: every tile gets the same answer.</summary>
        static bool[][] G3GrassOf(CityMap map, int ei, int side)
        {
            if (g3GrassFor != map) { g3GrassFor = map; g3Grass.Clear(); }
            int key = ei * 2 + (side > 0 ? 1 : 0); if (g3Grass.TryGetValue(key, out var R)) return R;
            var e = map.edges[ei]; int m = e.pts.Length - 1; R = new bool[m][]; bool ja = map.nodeEdges[e.a].Count >= 3, jb = map.nodeEdges[e.b].Count >= 3;
            var gv = GvSide(map, ei, side); var at = new List<(int seg, int i, float st, float w)>();   // the open stations in order; w: how deep the grass is
            void Close()
            {
                float run = 0f, area = 0f; foreach (var q in at) { run += q.st; area += q.st * q.w; }
                if (run >= G3GrassMinRun && area >= 6f) foreach (var q in at) R[q.seg][q.i] = true;
                at.Clear();
            }
            for (int seg = 0; seg < m; seg++)
            {
                Vector2 a = e.pts[seg], b = e.pts[seg + 1], d = b - a; float len = d.magnitude; if (len < 0.5f) { R[seg] = System.Array.Empty<bool>(); continue; }
                var u = d / len; var nn = new Vector2(-u.y, u.x) * side; int n = Mathf.Max(1, Mathf.CeilToInt(len / 3f)); float st = len / n; R[seg] = new bool[n];
                float ext = e.plan == null ? e.width * 0.5f : side > 0 ? 0.5f * (e.plan.P(e.s[seg]) + e.plan.P(e.s[seg + 1])) : 0.5f * (e.plan.M(e.s[seg]) + e.plan.M(e.s[seg + 1]));
                for (int i = 0; i < n; i++)
                {
                    float s = e.s[seg] + (i + 0.5f) * st; var o = a + u * ((i + 0.5f) * st) + nn * (ext + WalkW);
                    float w = 0f; bool open = KeepStripsOn && !(ja && s < G3GrassCornerM) && !(jb && e.length - s < G3GrassCornerM) && !e.tunnel && !e.ElevatedAt(s) && G3GrassAt(map, ei, o, nn, out w) && w >= G3GrassMinW;
                    if (!open && gv != null && gv[seg][i] && !e.tunnel && !e.ElevatedAt(s)) { open = true; w = G2FrontageUptownM; }   // (GROUND-144) the photo: a park, a churchyard, a cemetery
                    if (open) at.Add((seg, i, st, w)); else Close();
                }
            }
            Close(); if (gv != null) GvThin(map, e, side, R); return g3Grass[key] = R;
        }

        /// <summary>Does a planted strip lie here between the walk and a surveyed car park? How deep.</summary>
        static bool G3GrassAt(CityMap map, int ei, Vector2 o, Vector2 nn, out float w)
        {
            w = 0f; int tx = Mathf.FloorToInt(o.x / TileSize), tz = Mathf.FloorToInt(o.y / TileSize);
            if (!SurveyCoveredAt(map, o + nn) || !SurveyCoveredAt(map, o + nn * 6f) || G3Footprint(map, o, 0f) || G3SettledBlock(map, o)) return false;
            if (G2RayToFootprint(map, -1, tx, tz, o, nn, G2FrontageUptownM + 2.5f) < G2FrontageUptownM + 2.49f) return false;
            for (float t = 2.5f; t < 9f; t += 3f) if (map.NearestRoadPoint(o + nn * t, 3.5f, false, out int e2, out _, out _) && e2 >= 0 && e2 != ei) return false;
            for (w = 0.3f; w < G2FrontageUptownM; w += 0.35f)
            {
                int k = G3SurveyKind(map, o + nn * w); if (k >= 0) return k == 1;      // (a slab, a private walk, a plaza: the ground before it is paved)
            }
            return false;                                                                // (nothing in the survey: that is a plaza as often as a lawn)
        }

        /// <summary>What lot lies at a plan point: -1 none, else its survey kind (0 the map's own). The car parks' outlines never change; of the others only that one is there matters.</summary>
        static int G3SurveyKind(CityMap map, Vector2 p)
        {
            var ls = LotsInTile(map, Mathf.FloorToInt(p.x / TileSize), Mathf.FloorToInt(p.y / TileSize)); if (ls == null) return -1; int best = -1;
            foreach (int li in ls)
            {
                var L = map.lots[li]; if (L.filler) continue; var b = L.box; if (p.x < b.x || p.x > b.z || p.y < b.y || p.y > b.w || !InRing(L.ring, p)) continue;
                bool hole = false; foreach (var h in L.holes) if (InRing(h, p)) { hole = true; break; }
                if (!hole) { if (L.survey != 1) return L.survey; best = 1; }
            }
            return best;
        }

        /// <summary>The band of one piece of street with KeepPavingOn. True: no grass on either side, the band of PC141 as it was (the caller lays it).</summary>
        static bool G3FrontageKept(CityMap map, CityMap.Edge e, int ei, int seg)
        {
            G3Frontage(map, e, seg, false);     // (the forecourts between the towers, as deep as the wall)
            bool any = false; for (int side = -1; side <= 1; side += 2) foreach (bool g in G3GrassOf(map, ei, side)[seg]) any |= g;
            Vector2 a = e.pts[seg], b = e.pts[seg + 1], d = b - a; float len = d.magnitude; bool bit = GroundVotesOn && len < 0.5f;
            // (GROUND-144) a piece of a hand's breadth in a bend has no station of its own: it is what the pieces before and behind it are (else a thread of concrete across the lawn)
            bool Bit(int side) { var G = G3GrassOf(map, ei, side); bool was = false; for (int k = seg - 1; k >= 0; k--) if (G[k].Length > 0) { if (!G[k][G[k].Length - 1]) return false; was = true; break; } for (int k = seg + 1; k < G.Length; k++) if (G[k].Length > 0) return G[k][0]; return was; }
            if (bit) any = Bit(-1) || Bit(1); if (!any || len < 1e-4f) return true; var u = d / len; var left = new Vector2(-u.y, u.x);
            for (int side = -1; side <= 1; side += 2)
            {
                var R = bit ? new[] { Bit(side) } : G3GrassOf(map, ei, side)[seg]; int n = R.Length; float st = len / n;
                float ext = e.plan == null ? e.width * 0.5f : side > 0 ? 0.5f * (e.plan.P(e.s[seg]) + e.plan.P(e.s[seg + 1])) : 0.5f * (e.plan.M(e.s[seg]) + e.plan.M(e.s[seg + 1]));
                float off = ext + WalkW, w = off + G2FrontageUptownM, half = 0.5f * (G2FrontageUptownM + 0.4f); var mid = left * (side * (off - 0.4f + half));
                for (int i = 0; i < n; i++)
                {
                    if (R[i]) continue; int j = i; while (j + 1 < n && !R[j + 1]) j++;
                    G2Add(a + u * (i * st) + mid, a + u * ((j + 1) * st) + mid, half, i == 0 ? G2Mitre(e, seg, w) : 0f, j == n - 1 ? G2Mitre(e, seg + 1, w) : 0f, 2); i = j;
                }
            }
            return false;
        }

        // ---- 3. the chequer ----------------------------------------------------
        /// <summary>A median cell in the paved part of Uptown: only where the two carriageways are a median's width apart does it make lawn of paving.</summary>
        const float G3MedianMaxM = 26f;
        static bool G3BlockNotMedian(CityMap map, Vector2 c)
        {
            if ((c - map.uptown).sqrMagnitude > G2UptownM * G2UptownM) return false;
            if (!map.NearestRoadPoint(c, 30f, true, out int e1, out float s1, out float d1) || e1 < 0) return false;
            var p1 = map.edges[e1].PointAt(s1); var dir = c - p1; if (dir.sqrMagnitude < 1f) return false; dir.Normalize();
            for (float k = 2f; k <= 40f; k += 2f)
                if (map.NearestRoadPoint(c + dir * k, 2.5f, true, out int e2, out _, out _) && e2 >= 0 && e2 != e1) return d1 + k > G3MedianMaxM;
            return false;
        }
    }
}
