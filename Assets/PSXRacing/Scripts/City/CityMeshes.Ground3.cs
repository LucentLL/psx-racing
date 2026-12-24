using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.City
{
    // ======================================================================
    //  GROUND-1224 (PSX_CITY_GROUND3=1, default OFF: the next city bake). The owner, 12-24, slide 6: "Sections off road still
    //  regularly have sharp angles and random patches (often with concrete, too)".
    //
    //  WHAT MADE THEM (tools/city/ground_map.py over the tiles of his race routes):
    //    1. LOOSE SLABS. A surveyed driveway joins the street by its mouth (SurveyDrive). Where the mouth is refused - the
    //       junction's fan is too near, the road is further off than a mouth reaches, the plan has none - the driveway stayed: a
    //       slab of concrete in the middle of the lawn. Now the mouth is first slid along the driveway's own frontage to where one
    //       may stand; a driveway that still meets no street, no walk, no lot and no other paving that does is not laid.
    //    2. CHOPPED YARDS. Where the survey says nothing the game guesses an asphalt yard in every commercial parcel, and it
    //       asked the survey per 64 m cell: a parcel the survey covers in part kept squares and single triangles of asphalt in the
    //       cells it left out. Now the line between the two wanders and is cut clean, and a scrap of a yard is lawn.
    //    3. THE CHEQUER. A median's verdict is given by whole 8 m cells (G2MedOverride). In Uptown, where a block of buildings
    //       stands between a street's two carriageways, that cut squares of lawn out of the paved block. There the outlines decide.
    //  Real paving stays: lots, walks, pads, every driveway that is joined to anything.
    // ======================================================================
    public static partial class CityMeshes
    {
        public static bool Ground3On = System.Environment.GetEnvironmentVariable("PSX_CITY_GROUND3") == "1";

        public static class G3Stats
        {
            public static int slid, loose, joined; public static float looseM2;
            public static void Reset() { slid = loose = joined = 0; looseM2 = 0f; }
            public static string Line() => $"ground3 {(Ground3On ? "ON" : "off")}: {slid} mouths slid along their frontage, {loose} loose driveways not laid ({looseM2:0} m2), {joined} asked and joined";
        }

        // ---- 1. the loose slabs ----------------------------------------------
        static CityMap g3For; static sbyte[] g3Joined;                                 // per lot: 0 not asked, 1 joined, -1 loose
        static Dictionary<int, List<int>> g3MouthsOf;                                  // per lot: its mouths
        /// <summary>Two pieces of paving this near are one (a survey polygon is cut along parcels), and a walk's or a road's edge this near is met.</summary>
        const float G3JoinM = 0.9f;

        static void G3Bind(CityMap map)
        {
            if (g3For == map && g3Joined != null && g3Joined.Length == map.lots.Length) return;
            g3For = map; g3Joined = new sbyte[map.lots.Length]; g3MouthsOf = new Dictionary<int, List<int>>();
            for (int i = 0; svMouths != null && i < svMouths.Length; i++)
            {
                if (!g3MouthsOf.TryGetValue(svMouths[i].poly, out var l)) g3MouthsOf[svMouths[i].poly] = l = new List<int>(2);
                l.Add(i);
            }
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
                if (joined || G3MeetsRoad(map, A)) { joined = true; break; }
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
                            if (!G3RingsMeet(A.ring, B.ring)) continue;
                            seen.Add(o);
                            if (B.survey != 2) { joined = true; break; }   // (a lot, a private walk)
                            group.Add(o);
                        }
                    }
            }
            foreach (int g in group) if (joined || g3Joined[g] == 0) g3Joined[g] = (sbyte)(joined ? 1 : -1);
            if (joined) G3Stats.joined++;
            else foreach (int g in group) { G3Stats.loose++; G3Stats.looseM2 += SvRingArea(map.lots[g].ring); }
            return !joined;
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
        static bool G3SlideMouth(CityMap map, Trims trims, in SurveyMouth m, CityMap.Edge e, ref float s, ref float hw)
        {
            float lo = 0f, hi = e.length;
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
            s = Mathf.Clamp(s, lo + half, hi - half); hw = half; G3Stats.slid++;
            return true;
        }

        // ---- 2. the chopped yards ---------------------------------------------
        // Where the survey is silent the guess stands, but not up to a ruler line on the 64 m grid any more: the line between them wanders (a
        // contour of the cells' coverage, warped by some metres) and is cut through the lattice like the wood's edge; and what is left of a yard
        // between that line, trees, roads, buildings and lots is dropped where it is a scrap. (Measured on the county's overhead photos: a cut yard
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
            return r * Mathf.Lerp(Mathf.Lerp(C(i, j), C(i + 1, j), gx), Mathf.Lerp(C(i, j + 1), C(i + 1, j + 1), gx), gz);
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

        sealed class G3Par { public int x0, z0, nx, nz; public int[] lab; public List<bool> yard; }
        static readonly Dictionary<int, G3Par> g3Par = new Dictionary<int, G3Par>(); static CityMap g3ParFor;
        public struct G3Patch { public Vector2 at; public float m2; public int parcel, kind; public bool yard; }

        /// <summary>Is a point of yard parcel <paramref name="pi"/> yard: on the guess's side of the line, and in no scrap? (The caller has looked at the ring, the holes and the trees.)</summary>
        static bool G3YardAt(CityMap map, int pi, Vector2 p)
        {
            var g = G3ParcelOf(map, pi, null);
            if (g == null) return true;    // (no surveyed cell near it: all guessed, as ever)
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
            for (int j = 0; j < g.nz; j++) for (int i = 0; i < g.nx; i++) { var q = new Vector2((g.x0 + i + 0.5f) * G3Cell, (g.z0 + j + 0.5f) * G3Cell); if (G3Cov(map, q) < 0.5f && G3Open(map, pc, q)) g.lab[j * g.nx + i] = -1; }
            var st = new List<int>();
            for (int k0 = 0; k0 < g.lab.Length; k0++)
            {
                if (g.lab[k0] != -1) continue;
                int id = g.yard.Count; st.Clear(); st.Add(k0); g.lab[k0] = id;
                for (int h = 0; h < st.Count; h++)
                {
                    int k = st[h], i = k % g.nx, j = k / g.nx;
                    if (i > 0 && g.lab[k - 1] == -1) { g.lab[k - 1] = id; st.Add(k - 1); }
                    if (i + 1 < g.nx && g.lab[k + 1] == -1) { g.lab[k + 1] = id; st.Add(k + 1); }
                    if (j > 0 && g.lab[k - g.nx] == -1) { g.lab[k - g.nx] = id; st.Add(k - g.nx); }
                    if (j + 1 < g.nz && g.lab[k + g.nx] == -1) { g.lab[k + g.nx] = id; st.Add(k + g.nx); }
                }
                float m2 = st.Count * G3Cell * G3Cell; g.yard.Add(m2 >= G3YardMinM2);
                if (list != null) { int m = st[st.Count / 2]; list.Add(new G3Patch { at = new Vector2((g.x0 + m % g.nx + 0.5f) * G3Cell, (g.z0 + m / g.nx + 0.5f) * G3Cell), m2 = m2, parcel = pi, kind = pc.kind, yard = m2 >= G3YardMinM2 }); }
            }
            return g3Par[pi] = g;
        }

        /// <summary>Open ground of a yard parcel: in its ring, no hole, no wood, no road, no building, no lot of the map's or the survey's.</summary>
        static bool G3Open(CityMap map, Parcel pc, Vector2 p)
        {
            if (!G2InPoly(pc.ring, p) || (G2YardRule[pc.kind] != 1 && CityCanopy.Fraction(p.x, p.y) >= G2CanopyThr)) return false;
            if (map.NearestRoadPoint(p, 24f, false, out int ei, out float s, out float d) && ei >= 0 && d < map.edges[ei].width * 0.5f + 1f) return false;
            int tx = Mathf.FloorToInt(p.x / TileSize), tz = Mathf.FloorToInt(p.y / TileSize);
            long key = ((long)tx << 32) ^ (uint)tz;
            if (parcelTiles.TryGetValue(key, out var pl)) foreach (int k in pl) if (parcels[k].hole && G2InPoly(parcels[k].ring, p)) return false;
            var fl = map.FootprintsInTile(tx, tz); if (fl != null) foreach (int fi in fl) { var f = map.footprints[fi]; if (!f.replaced && f.pts != null && (f.centre - p).sqrMagnitude < f.hu * f.hu + f.hv * f.hv + 1f && G2InPoly(f.pts, p)) return false; }
            var ll = LotsInTile(map, tx, tz);
            if (ll != null) foreach (int li in ll) { var L = map.lots[li]; if (p.x >= L.box.x && p.x <= L.box.z && p.y >= L.box.y && p.y <= L.box.w && InRing(L.ring, p)) return false; }
            return true;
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
                   $"median kind {MedianCellKind(map, c)} accepted {MedCellAccepted()}, block {G3BlockNotMedian(map, c)}, nearest road {(road ? $"e{ei} '{map.edges[ei].name}' {d:0.0} m one-way {map.edges[ei].oneway}" : "none")}";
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
