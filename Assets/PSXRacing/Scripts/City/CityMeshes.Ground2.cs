using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.City
{
    // ======================================================================
    //  THE GROUND ALONG REAL OUTLINES (city-ground, 2026-12-03; the owner's
    //  Charlotte list: "ground around city [I see large angular patches of
    //  grass/concrete that aren't accurate]").
    //
    //  THE CAUSE. The ground was one quad per 8 m lattice cell, grass or
    //  concrete by its centre (PavedRule): concrete inside a 1 km disc round
    //  Trade & Tryon and within 20 m of the CORNERS of any building that is
    //  not a house, plus a walk street's frontage. Every shop, school,
    //  church and warehouse stood on a stair-stepped concrete patch of 8 m
    //  squares, Uptown was a stair-stepped disc, and its parks, lawns and
    //  the I-277 / I-77 infields inside the disc were concrete.
    //
    //  NOW (the default since PC96; PSX_CITY_GROUND=0 = the old cells; a city-bake switch):
    //    - a building that is not a house stands in a narrow concrete APRON
    //      along its own walls (the footprint's edges, or its box when the
    //      footprint is a plain rectangle), as wide as its kind measured off
    //      the state aerials (G2Apron*);
    //    - a walk street's frontage is a band along the street (the walk and
    //      G2FrontageM behind it), mitred at its bends, not a row of cells;
    //    - the mapped lots stay the lots' own asphalt (LotCell, unchanged);
    //    - everything else is grass - Uptown has no disc: a block is paved
    //      by its streets' frontage, its buildings' aprons and its lots, and
    //      a park, a churchyard or an interchange infield is green;
    //    - the medians keep their own rules (cell by cell, as before:
    //      InTwinMedian, MedianCellKind - the c7roads and medians passes).
    //  A cell a class boundary crosses is cut along the boundary's lines
    //  (CutPiecesAlong, as the lots are cut) and each piece takes its class
    //  by its middle: no staircase, the same lattice heights and corners,
    //  world-planar UVs as before. PavedAt (verges, fills, skirts) reads the
    //  same classes at its own point.
    // ======================================================================
    public static partial class CityMeshes
    {
        /// <summary>The ground along real outlines. ON by default since the coordinator's merge (12-03,
        /// PC96): PSX_CITY_GROUND=0 builds the 8 m cells as before (in the bake signature; a city bake
        /// either way). Measured 12-03 on 24 tiles: tile build 155 -> 164 ms mean, ground vertices
        /// 9,983 -> 12,922; editor drive frame time within 0.4 ms either way (one run each).</summary>
        public static bool Ground2On = System.Environment.GetEnvironmentVariable("PSX_CITY_GROUND") != "0";

        /// <summary>The apron past a wall, metres, by the building's kind (CityLowRise data).</summary>
        public static float G2ApronShop = 4f, G2ApronWork = 3f, G2ApronSchool = 6f, G2ApronWorship = 2f,
                            G2ApronHomes = 1.5f, G2ApronOther = 3f, G2ApronUptown = 3f;
        /// <summary>The asphalt YARD past a wall (the apron inside it stays concrete): a shop's, a works'
        /// and an office's or other building's ground the maps do not draw as a lot - the aerials say these
        /// parcels are mostly paved (the measured fit: 25 / 25 / 20 m). 0: none (schools, churches,
        /// apartments, Uptown).</summary>
        public static float G2YardShop = 25f, G2YardWork = 25f, G2YardOther = 20f;
        /// <summary>Round 1's box yards (a band round the building's box): off - the yards are the parcels'.</summary>
        public static bool G2YardBox = false;
        /// <summary>Uptown's core (within this of the Square): its buildings' apron is the plaza width.</summary>
        public static float G2UptownCoreM = 600f, G2ApronUptownCore = 3f;
        /// <summary>Uptown's wider aprons (plazas, walks to the door) within this of the Square.</summary>
        public static float G2UptownM = 1100f;
        /// <summary>How far past a walk's back a walk street's frontage is paved.</summary>
        public static float G2FrontageM = 0f;
        /// <summary>...and in Uptown (within <see cref="G2UptownM"/>): walk to building face, plazas.</summary>
        public static float G2FrontageUptownM = 7f;

        struct G2Rect { public Vector2[][] sides; public Vector2[] ring; public Vector2 a, u, n; public float len, w, ext, x0, z0, x1, z1; public byte src; }
        static readonly List<G2Rect> g2Rects = new List<G2Rect>(2048);
        const float G2GridCell = 8f; const int G2GridMargin = 4;   // 32 m round the tile
        const int G2GridN = GroundRes + 2 * G2GridMargin;
        static readonly List<int>[] g2Grid = new List<int>[G2GridN * G2GridN];
        static float g2GridX0, g2GridZ0;
        static readonly List<Vector2[]> g2CellRects = new List<Vector2[]>(32);
        static readonly List<Vector2[]> g2SegPool = new List<Vector2[]>(16); static int g2SegPoolN;
        static readonly Dictionary<long, sbyte> g2MedCache = new Dictionary<long, sbyte>(1024);
        static readonly HashSet<int> g2Segs = new HashSet<int>();
        static bool g2CutNow;

        /// <summary>The last builds' counts (the ground audit prints them).</summary>
        public static class G2Stats
        {
            public static int tiles, rects, cellsCut, cellsMedian, pieces; public static long ticks;
            public static void Reset() { tiles = rects = cellsCut = cellsMedian = pieces = 0; ticks = 0; }
            public static string Line() => $"ground2: {tiles} tiles, {rects} outline rects, {cellsCut} cells cut along outlines into {pieces} pieces, {cellsMedian} median cells, {ticks * 1000.0 / System.Diagnostics.Stopwatch.Frequency:0} ms";
        }

        /// <summary>The apron width of footprint <paramref name="fi"/>: 0 for a house or nothing to pave round.</summary>
        public static float G2ApronOf(CityMap map, int fi)
        {
            var f = map.footprints[fi];
            if (f.GroundHouse || f.gable || f.replaced || f.part) return 0f;
            float du = Vector2.Distance(f.centre, map.uptown);
            if (du < G2UptownCoreM) return G2ApronUptownCore;
            if (du < G2UptownM) return G2ApronUptown;
            if (SurveyGroundAt(map, f.centre)) return SurveyApronM;
            byte kind = 0;
            if (f.feetUse) kind = f.feetUse0; else if (lrOf != null && lrOf.TryGetValue(fi, out var info)) kind = info.kind;
            switch (kind)
            {
                case LrShop: return G2ApronShop;
                case LrWork: return G2ApronWork;
                case LrSchool: return G2ApronSchool;
                case LrWorship: return G2ApronWorship;
                case LrHomes: return G2ApronHomes;
                default: return G2ApronOther;
            }
        }

        /// <summary>The asphalt yard width of footprint <paramref name="fi"/> (0: none).</summary>
        public static float G2YardOf(CityMap map, int fi)
        {
            var f = map.footprints[fi];
            if (f.GroundHouse || f.gable || f.replaced || f.part) return 0f;
            if (Vector2.Distance(f.centre, map.uptown) < G2UptownM) return 0f;
            byte kind = 0;
            if (f.feetUse) kind = f.feetUse0; else if (lrOf != null && lrOf.TryGetValue(fi, out var info)) kind = info.kind;
            switch (kind)
            {
                case LrShop: return G2YardShop;
                case LrWork: return G2YardWork;
                case LrSchool: case LrWorship: case LrHomes: return 0f;
                default: return G2YardOther;
            }
        }

        /// <summary>The kind the census groups a footprint by (the data's, 0 none).</summary>
        public static byte LowRiseKindOf(int fi) => lrOf != null && lrOf.TryGetValue(fi, out var info) ? info.kind : (byte)0;

        static void G2Add(Vector2 a, Vector2 b, float w, float extA, float extB, byte src)
        {
            var d = b - a; float len = d.magnitude;
            if (len < 0.05f || w <= 0f) return;
            var u = d / len; var n = new Vector2(-u.y, u.x);
            var r = new G2Rect { a = a, u = u, n = n, len = len, w = w, ext = 0f, src = src };
            var p0 = a - u * extA; var p1 = b + u * extB;
            r.ring = new[] { p0 - n * w, p1 - n * w, p1 + n * w, p0 + n * w };
            r.sides = new[] { new[] { r.ring[0], r.ring[1] }, new[] { r.ring[1], r.ring[2] }, new[] { r.ring[2], r.ring[3] }, new[] { r.ring[3], r.ring[0] } };
            // (ext kept per end in the ring; the inside test reads the ring's own frame)
            r.a = p0; r.len = len + extA + extB;
            r.x0 = r.z0 = float.MaxValue; r.x1 = r.z1 = float.MinValue;
            foreach (var q in r.ring) { r.x0 = Mathf.Min(r.x0, q.x); r.z0 = Mathf.Min(r.z0, q.y); r.x1 = Mathf.Max(r.x1, q.x); r.z1 = Mathf.Max(r.z1, q.y); }
            if (r.x1 < g2GridX0 || r.z1 < g2GridZ0 || r.x0 > g2GridX0 + G2GridN * G2GridCell || r.z0 > g2GridZ0 + G2GridN * G2GridCell) return;
            int idx = g2Rects.Count;
            g2Rects.Add(r);
            int gx0 = Mathf.Max(0, Mathf.FloorToInt((r.x0 - g2GridX0) / G2GridCell)), gx1 = Mathf.Min(G2GridN - 1, Mathf.FloorToInt((r.x1 - g2GridX0) / G2GridCell));
            int gz0 = Mathf.Max(0, Mathf.FloorToInt((r.z0 - g2GridZ0) / G2GridCell)), gz1 = Mathf.Min(G2GridN - 1, Mathf.FloorToInt((r.z1 - g2GridZ0) / G2GridCell));
            for (int gz = gz0; gz <= gz1; gz++)
                for (int gx = gx0; gx <= gx1; gx++)
                {
                    ref var l = ref g2Grid[gz * G2GridN + gx];
                    if (l == null) l = new List<int>(8);
                    l.Add(idx);
                }
        }

        static bool G2In(in G2Rect r, Vector2 p)
        {
            if (p.x < r.x0 || p.x > r.x1 || p.y < r.z0 || p.y > r.z1) return false;
            var q = p - r.a;
            float s = Vector2.Dot(q, r.u), t = Vector2.Dot(q, r.n);
            return s >= 0f && s <= r.len && t >= -r.w && t <= r.w;
        }

        /// <summary>Once per tile (BuildGround): the outline rectangles round
        /// the tile and 32 m past it - every non-house footprint's apron and
        /// every walk street's frontage band.</summary>
        static void PrepareGround2(CityMap map, Vector2 min, Vector2 max)
        {
            long t0 = System.Diagnostics.Stopwatch.GetTimestamp();
            g2Rects.Clear(); g2MedCache.Clear(); g2Polys.Clear(); g2PolyBox.Clear();
            foreach (var l in g2Grid) l?.Clear();
            g2GridX0 = min.x - G2GridMargin * G2GridCell; g2GridZ0 = min.y - G2GridMargin * G2GridCell;
            G2PrepareParcels(map);   // round 2: the parcels the yards are paved in (CityMeshes.Parcels.cs)
            var lo = new Vector2(g2GridX0, g2GridZ0); var hi = lo + Vector2.one * (G2GridN * G2GridCell);
            // the aprons
            int tx = Mathf.FloorToInt((min.x + 1f) / TileSize), tz = Mathf.FloorToInt((min.y + 1f) / TileSize);
            for (int dx = -1; dx <= 1; dx++)
                for (int dz = -1; dz <= 1; dz++)
                {
                    var list = map.FootprintsInTile(tx + dx, tz + dz);
                    if (list == null) continue;
                    foreach (int fi in list)
                    {
                        var f = map.footprints[fi];
                        float w = G2ApronOf(map, fi), yd = G2YardBox ? G2YardOf(map, fi) : 0f;
                        if (w <= 0f || f.pts == null || f.pts.Length < 3) continue;
                        float reach = Mathf.Max(f.hu, f.hv) + Mathf.Max(w, yd) + 1f;
                        if (f.centre.x + reach < lo.x || f.centre.x - reach > hi.x || f.centre.y + reach < lo.y || f.centre.y - reach > hi.y) continue;
                        float boxA = 4f * f.hu * f.hv;
                        if (G2CoreGapM > 0f && Vector2.Distance(f.centre, map.uptown) < G2UptownCoreM)
                        {
                            // Uptown's core: each wall's apron reaches across to the building it faces when that is
                            // within G2CoreGapM (the plazas and passages between towers), else the plain apron
                            G2CoreAprons(map, fi, w);
                            G2AddPoly(f.pts);
                        }
                        else if (boxA > 1f && Mathf.Abs(PolyArea2(f.pts)) >= 0.92f * boxA)
                        {
                            // a plain rectangle: its box, the apron round it
                            var u = f.u; var a = f.centre - u * f.hu; var b = f.centre + u * f.hu;
                            G2Add(a, b, f.hv + w, w, w, 1);
                            if (yd > w) G2Add(a, b, f.hv + yd, yd, yd, 3);
                        }
                        else
                        {
                            for (int k = 0; k < f.pts.Length; k++)
                                G2Add(f.pts[k], f.pts[(k + 1) % f.pts.Length], w, w, w, 1);
                            // the yard round its box (one rect: a notch in the outline is yard anyway)
                            if (yd > w) G2Add(f.centre - f.u * f.hu, f.centre + f.u * f.hu, f.hv + yd, yd, yd, 3);
                            // the footprint itself is paved too (under the walls: so the bands' inner lines cut nothing)
                            G2AddPoly(f.pts);
                        }
                    }
                }
            // the frontage
            if (WalksOn && (G2FrontageM > 0f || G2FrontageUptownM > 0f))
            {
                EnsureWalkCache(map);
                g2Segs.Clear();
                map.EdgeSegsInRect(lo - Vector2.one * 24f, hi + Vector2.one * 24f, g2Segs);
                foreach (int packed in g2Segs)
                {
                    var e = map.edges[packed >> 12];
                    if (!WalkEdge(map, e) || Cs3Residential(map, e)) continue;
                    if (SurveyNoWalkRun(map, e)) continue;   // (INTEG-3) no walk on either side in the walk plan: no frontage band
                    int seg = packed & 0xFFF;
                    if (seg + 1 >= e.pts.Length) continue;
                    bool up = Vector2.Distance(0.5f * (e.pts[seg] + e.pts[seg + 1]), map.uptown) < G2UptownM;
                    if (up && Ground3On) { if (KeepPavingOn) up = G3FrontageKept(map, e, packed >> 12, seg); else { G3Frontage(map, e, seg, true); up = false; } }   // (GROUND-1224) paved behind the walk where a building stands there, not all along
                    float w = e.width * 0.5f + (KerbReturnOn && !up ? -0.3f : WalkW) + (up ? G2FrontageUptownM : G2FrontageM);   // (MEDIANS-1222) the walk is its own solid, round the corners too: the band under it stood out past every kerb return as a pale slab
                    if (e.plan != null)
                    {
                        // (LANES-4) the band lies about the PLANNED pavement: about the map's line at the rule's width it stopped
                        // inside a wide road's walk, or stood out as a pale slab beside a narrow one
                        var ab = e.pts[seg + 1] - e.pts[seg]; float lab = ab.magnitude; if (lab < 1e-3f) continue;
                        var lf = new Vector2(-ab.y, ab.x) / lab;
                        if (Outline145On && !up && CityParts.Here(0.5f * (e.pts[seg] + e.pts[seg + 1]))) { OlBand(e, seg, lf); continue; }
                        float p0 = e.plan.P(e.s[seg]), m0 = e.plan.M(e.s[seg]), p1 = e.plan.P(e.s[seg + 1]), m1 = e.plan.M(e.s[seg + 1]);
                        w = 0.5f * Mathf.Max(p0 + m0, p1 + m1) + (KerbReturnOn && !up ? -0.3f : WalkW) + (up ? G2FrontageUptownM : G2FrontageM);
                        G2Add(e.pts[seg] + lf * (0.5f * (p0 - m0)), e.pts[seg + 1] + lf * (0.5f * (p1 - m1)), w, G2Mitre(e, seg, w), G2Mitre(e, seg + 1, w), 2);
                        continue;
                    }
                    G2Add(e.pts[seg], e.pts[seg + 1], w, G2Mitre(e, seg, w), G2Mitre(e, seg + 1, w), 2);
                }
            }
            G2PaveSpots(lo, hi);   // (GROUND 12-28) corners the photo shows paved to the wall (CityMeshes.PavedSpots.cs)
            G2Stats.tiles++; G2Stats.rects += g2Rects.Count;
            G2Stats.ticks += System.Diagnostics.Stopwatch.GetTimestamp() - t0;
        }

        /// <summary>Uptown's core: the gap to a facing building this narrow is paved wall to wall.</summary>
        public static float G2CoreGapM = 30f;

        /// <summary>The core aprons of footprint <paramref name="fi"/>: per wall, out to the facing building
        /// when one of five rays from the wall meets one within <see cref="G2CoreGapM"/>, else <paramref name="w"/>.</summary>
        static void G2CoreAprons(CityMap map, int fi, float w) => G2CoreAprons(map, fi, w, null);

        /// <summary>With <paramref name="test"/>: no rects, true when the point lies in one of them (the trees).</summary>
        static bool G2CoreAprons(CityMap map, int fi, float w, Vector2? test)
        {
            var f = map.footprints[fi];
            int tx = Mathf.FloorToInt(f.centre.x / TileSize), tz = Mathf.FloorToInt(f.centre.y / TileSize);
            float sgn = PolyArea2(f.pts) >= 0f ? 1f : -1f;   // anticlockwise: the outside is on the right
            for (int k = 0; k < f.pts.Length; k++)
            {
                Vector2 a = f.pts[k], b = f.pts[(k + 1) % f.pts.Length], d = b - a;
                float L = d.magnitude; if (L < 0.05f) continue;
                var u = d / L; var nOut = new Vector2(u.y, -u.x) * sgn;
                int hits = 0; float far = 0f;
                for (int s = 1; s <= 5; s++)
                {
                    var o = a + d * (s / 6f) + nOut * 0.1f;
                    float h = G2RayToFootprint(map, fi, tx, tz, o, nOut, G2CoreGapM);
                    if (h < G2CoreGapM) { hits++; far = Mathf.Max(far, h); }
                }
                float wd = hits >= 1 ? Mathf.Max(w, far + 0.4f) : w;
                if (test.HasValue)
                {
                    var q = test.Value - a; float s = Vector2.Dot(q, u), tt = Vector2.Dot(q, nOut);
                    if (s >= -w - 0.5f && s <= L + w + 0.5f && Mathf.Abs(tt) <= w + 0.5f) return true;
                    if (wd > w && s >= -0.5f && s <= L + 0.5f && tt >= -0.5f && tt <= wd + 0.5f) return true;
                    continue;
                }
                if (wd <= w) { G2Add(a, b, w, w, w, 1); continue; }
                // one-sided, wall outward to wd (the plain apron round the ends as before)
                G2Add(a + nOut * (0.5f * wd), b + nOut * (0.5f * wd), 0.5f * wd + 0.05f, 0f, 0f, 1);
                G2Add(a, b, w, w, w, 1);
            }
            return false;
        }

        /// <summary>How far a ray from <paramref name="o"/> along <paramref name="dir"/> runs before it meets
        /// a wall of another non-house footprint (<paramref name="max"/> if none).</summary>
        static float G2RayToFootprint(CityMap map, int self, int tx, int tz, Vector2 o, Vector2 dir, float max)
        {
            float best = max;
            for (int dx = -1; dx <= 1; dx++)
                for (int dz = -1; dz <= 1; dz++)
                {
                    var l = map.FootprintsInTile(tx + dx, tz + dz);
                    if (l == null) continue;
                    foreach (int fj in l)
                    {
                        if (fj == self) continue;
                        var g = map.footprints[fj];
                        if (g.part || g.replaced || g.pts == null || g.GroundHouse || g.gable) continue;
                        float reach = Mathf.Max(g.hu, g.hv) * 1.5f + max;
                        if ((g.centre - o).sqrMagnitude > reach * reach) continue;
                        for (int k = 0; k < g.pts.Length; k++)
                        {
                            Vector2 p = g.pts[k], q = g.pts[(k + 1) % g.pts.Length], e = q - p;
                            float den = dir.x * e.y - dir.y * e.x;
                            if (Mathf.Abs(den) < 1e-6f) continue;
                            var w0 = p - o;
                            float tRay = (w0.x * e.y - w0.y * e.x) / den, tSeg = (w0.x * dir.y - w0.y * dir.x) / den;
                            if (tRay > 0f && tRay < best && tSeg >= 0f && tSeg <= 1f) best = tRay;
                        }
                    }
                }
            return best;
        }

        /// <summary>A band's extension past polyline vertex <paramref name="i"/>:
        /// the mitre of the turn there (capped at the half width), a quarter of
        /// it at the polyline's ends (a node: the cross street's band meets it).</summary>
        static float G2Mitre(CityMap.Edge e, int i, float w)
        {
            if (i <= 0 || i >= e.pts.Length - 1) return 0.25f * w;
            var d0 = (e.pts[i] - e.pts[i - 1]).normalized; var d1 = (e.pts[i + 1] - e.pts[i]).normalized;
            float c = Mathf.Clamp(Vector2.Dot(d0, d1), -1f, 1f);
            float half = 0.5f * Mathf.Acos(c);
            return Mathf.Min(w, w * Mathf.Tan(half)) + 0.05f;
        }

        static float PolyArea2(Vector2[] p)
        {
            float s = 0f;
            for (int i = 0, j = p.Length - 1; i < p.Length; j = i++) s += p[j].x * p[i].y - p[i].x * p[j].y;
            return 0.5f * s;
        }

        static readonly List<Vector2[]> g2Polys = new List<Vector2[]>(256);

        /// <summary>Is a plan point in any apron or frontage band (or under a
        /// building the bands ring)?</summary>
        static bool G2Inside(Vector2 p) => G2ClassAt(p) != 0;

        /// <summary>The class at a plan point: 1 concrete (an apron, a frontage band, a building the
        /// bands ring), 2 asphalt (a yard), 0 grass.</summary>
        static int G2ClassAt(Vector2 p)
        {
            int gx = Mathf.FloorToInt((p.x - g2GridX0) / G2GridCell), gz = Mathf.FloorToInt((p.y - g2GridZ0) / G2GridCell);
            bool yard = false;
            if ((uint)gx < G2GridN && (uint)gz < G2GridN)
            {
                var l = g2Grid[gz * G2GridN + gx];
                if (l != null)
                    foreach (int i in l)
                    {
                        if (i < 0) { if (G2InPolyBox(-i - 1, p)) return 1; continue; }
                        var r = g2Rects[i];
                        if (r.src == 3) { if (!yard && G2In(r, p)) yard = true; continue; }
                        if (G2In(r, p)) return 1;
                    }
                return yard || G2InYard(p) ? 2 : 0;
            }
            for (int i = 0; i < g2Rects.Count; i++)
                if (G2In(g2Rects[i], p)) { if (g2Rects[i].src != 3) return 1; yard = true; }
            for (int i = 0; i < g2Polys.Count; i++) if (G2InPolyBox(i, p)) return 1;
            return yard ? 2 : 0;
        }

        static readonly List<Vector4> g2PolyBox = new List<Vector4>(256);
        static bool G2InPolyBox(int k, Vector2 p)
        {
            var b = g2PolyBox[k];
            return p.x >= b.x && p.x <= b.z && p.y >= b.y && p.y <= b.w && G2InPoly(g2Polys[k], p);
        }
        static void G2AddPoly(Vector2[] pts)
        {
            float x0 = float.MaxValue, z0 = float.MaxValue, x1 = float.MinValue, z1 = float.MinValue;
            foreach (var q in pts) { x0 = Mathf.Min(x0, q.x); z0 = Mathf.Min(z0, q.y); x1 = Mathf.Max(x1, q.x); z1 = Mathf.Max(z1, q.y); }
            int k = g2Polys.Count;
            g2Polys.Add(pts); g2PolyBox.Add(new Vector4(x0, z0, x1, z1));
            int gx0 = Mathf.Max(0, Mathf.FloorToInt((x0 - g2GridX0) / G2GridCell)), gx1 = Mathf.Min(G2GridN - 1, Mathf.FloorToInt((x1 - g2GridX0) / G2GridCell));
            int gz0 = Mathf.Max(0, Mathf.FloorToInt((z0 - g2GridZ0) / G2GridCell)), gz1 = Mathf.Min(G2GridN - 1, Mathf.FloorToInt((z1 - g2GridZ0) / G2GridCell));
            for (int gz = gz0; gz <= gz1; gz++)
                for (int gx = gx0; gx <= gx1; gx++)
                {
                    ref var l = ref g2Grid[gz * G2GridN + gx];
                    if (l == null) l = new List<int>(8);
                    l.Add(-k - 1);
                }
        }

        static bool G2InPoly(Vector2[] poly, Vector2 p)
        {
            bool c = false;
            for (int i = 0, j = poly.Length - 1; i < poly.Length; j = i++)
            {
                var a = poly[i]; var b = poly[j];
                if ((a.y > p.y) != (b.y > p.y) && p.x < (b.x - a.x) * (p.y - a.y) / (b.y - a.y) + a.x) c = !c;
            }
            return c;
        }

        /// <summary>Does the side a-b of a rect, where it crosses the cell,
        /// part two classes anywhere (sampled at five points along its piece
        /// in the cell, 5 cm either side)? A side that lies inside another
        /// band or a building cuts nothing.</summary>
        static bool G2SideParts(Vector2 a, Vector2 b, float cx0, float cz0, float cx1, float cz1)
        {
            // clip the segment to the cell (Liang-Barsky)
            var d = b - a; float t0 = 0f, t1 = 1f;
            if (!G2Clip(-d.x, a.x - cx0, ref t0, ref t1) || !G2Clip(d.x, cx1 - a.x, ref t0, ref t1) ||
                !G2Clip(-d.y, a.y - cz0, ref t0, ref t1) || !G2Clip(d.y, cz1 - a.y, ref t0, ref t1)) return false;
            float len = d.magnitude; if (len < 1e-4f) return false;
            var n = new Vector2(-d.y, d.x) / len * 0.05f;
            for (int k = 0; k < 5; k++)
            {
                var p = a + d * Mathf.Lerp(t0, t1, (k + 0.5f) / 5f);
                if (G2ClassAt(p + n) != G2ClassAt(p - n)) return true;
            }
            return false;
        }
        static bool G2Clip(float p, float q, ref float t0, ref float t1)
        {
            if (Mathf.Abs(p) < 1e-9f) return q >= 0f;
            float r = q / p;
            if (p < 0f) { if (r > t1) return false; if (r > t0) t0 = r; }
            else { if (r < t0) return false; if (r < t1) t1 = r; }
            return true;
        }

        /// <summary>The medians' own verdict on a lattice cell: -1 none (the
        /// outlines decide), 0 grass, 1 concrete - PavedRule's median clauses,
        /// asked where an apron or a frontage reaches the cell or a
        /// concrete-topped median might be.</summary>
        static int G2MedOverride(CityMap map, int ix, int iz)
        {
            long k = LatticeKey(ix, iz);
            if (g2MedCache.TryGetValue(k, out sbyte got)) return got;
            var c = new Vector2((ix + 0.5f) * LatticeCell, (iz + 0.5f) * LatticeCell);
            bool near = G2AnyRectAt(c) || G2CellNearYard(c.x - 4f, c.y - 4f, c.x + 4f, c.y + 4f);
            int r = -1;
            if (near && MedianRunsOn && InTwinMedian(map, c) && !(Ground3On && G3BlockNotMedian(map, c))) r = 0;
            if (MedianGrassOn && (near || r == 0 || MedBucketConcrete(map, c)))
            {
                int mk = MedianCellKind(map, c);
                if (mk != 0 && MedCellAccepted()) r = mk == 2 ? 1 : 0;
            }
            g2MedCache[k] = (sbyte)r;
            if (r >= 0) G2Stats.cellsMedian++;
            return r;
        }

        static bool G2AnyRectAt(Vector2 c)
        {
            int gx = Mathf.FloorToInt((c.x - g2GridX0) / G2GridCell), gz = Mathf.FloorToInt((c.y - g2GridZ0) / G2GridCell);
            if ((uint)gx >= G2GridN || (uint)gz >= G2GridN) return true;
            var l = g2Grid[gz * G2GridN + gx];
            return l != null && l.Count > 0;
        }

        /// <summary>The rects whose sides cross the cell (world box) into
        /// <see cref="g2CellRects"/>; their count.</summary>
        static int G2CellRects(float cx0, float cz0, float cx1, float cz1)
        {
            g2CellRects.Clear(); g2SegPoolN = 0;
            var c = new Vector2(0.5f * (cx0 + cx1), 0.5f * (cz0 + cz1));
            int gx = Mathf.FloorToInt((c.x - g2GridX0) / G2GridCell), gz = Mathf.FloorToInt((c.y - g2GridZ0) / G2GridCell);
            if ((uint)gx >= G2GridN || (uint)gz >= G2GridN) return 0;
            // a yard parcel's edges through the cell, and the canopy's contour where a yard may reach
            var sl = g2SGrid[gz * G2GridN + gx];
            if (sl != null)
                foreach (int si in sl)
                {
                    var sg = g2PSegs[si];
                    if (SegHitsBox(sg[0], sg[1], cx0, cz0, cx1, cz1) && G2SideParts(sg[0], sg[1], cx0, cz0, cx1, cz1)) g2CellRects.Add(sg);
                }
            if (G2CellNearYard(cx0, cz0, cx1, cz1)) { G2CanopyContour(cx0, cz0, cx1, cz1); if (Ground3On && surveyMapFor != null) G3CovContour(surveyMapFor, cx0, cz0, cx1, cz1); }
            var l = g2Grid[gz * G2GridN + gx];
            if (l == null) return g2CellRects.Count;
            foreach (int i in l)
            {
                if (i < 0) continue;   // a footprint: its walls lie inside its own aprons
                var r = g2Rects[i];
                if (r.x1 < cx0 || r.x0 > cx1 || r.z1 < cz0 || r.z0 > cz1) continue;
                var ring = r.ring;
                for (int s = 0; s < 4; s++)
                    if (SegHitsBox(ring[s], ring[(s + 1) & 3], cx0, cz0, cx1, cz1) && G2SideParts(ring[s], ring[(s + 1) & 3], cx0, cz0, cx1, cz1)) { g2CellRects.Add(r.sides[s]); }
            }
            return g2CellRects.Count;
        }

        /// <summary>The canopy's contour at <see cref="G2CanopyThr"/> through the cell (marching squares on
        /// CityCanopy.Fraction at its corners: one or two straight pieces, a smooth line across cells),
        /// added to the cell's cuts where it parts two classes.</summary>
        static void G2CanopyContour(float cx0, float cz0, float cx1, float cz1)
        {
            float t = G2CanopyThr;
            float a = G4Canopy(cx0, cz0) - t, b = G4Canopy(cx1, cz0) - t, cc = G4Canopy(cx1, cz1) - t, d = G4Canopy(cx0, cz1) - t;
            int idx = (a >= 0 ? 1 : 0) | (b >= 0 ? 2 : 0) | (cc >= 0 ? 4 : 0) | (d >= 0 ? 8 : 0);
            if (idx == 0 || idx == 15) return;
            // the crossing on each edge (bottom, right, top, left)
            Vector2 E(int e)
            {
                switch (e)
                {
                    case 0: return new Vector2(Mathf.Lerp(cx0, cx1, a / (a - b)), cz0);
                    case 1: return new Vector2(cx1, Mathf.Lerp(cz0, cz1, b / (b - cc)));
                    case 2: return new Vector2(Mathf.Lerp(cx1, cx0, cc / (cc - d)), cz1);
                    default: return new Vector2(cx0, Mathf.Lerp(cz1, cz0, d / (d - a)));
                }
            }
            var es = new List<int>(4);
            if ((a >= 0) != (b >= 0)) es.Add(0);
            if ((b >= 0) != (cc >= 0)) es.Add(1);
            if ((cc >= 0) != (d >= 0)) es.Add(2);
            if ((d >= 0) != (a >= 0)) es.Add(3);
            for (int k = 0; k + 1 < es.Count; k += 2)
            {
                Vector2 p0 = E(es[k]), p1 = E(es[k + 1]);
                // pad the ends a hair past the cell so the cut runs edge to edge
                var dd = (p1 - p0); if (dd.sqrMagnitude < 1e-6f) continue;
                dd = dd.normalized * 0.01f;
                if (g2SegPoolN >= g2SegPool.Count) g2SegPool.Add(new Vector2[2]);
                var sg = g2SegPool[g2SegPoolN++]; sg[0] = p0 - dd; sg[1] = p1 + dd;
                if (Ground4On ? G4Parts(sg[0], sg[1]) : G2SideParts(sg[0], sg[1], cx0, cz0, cx1, cz1)) g2CellRects.Add(sg);
            }
        }

        /// <summary>BuildGround's question for a cell under the new ground:
        /// its class when it is one class (false: grass), and whether it must
        /// be cut (<see cref="g2CutNow"/>, the rects in <see cref="g2CellRects"/>).</summary>
        static bool G2CellPaved(CityMap map, int ix, int iz)
        {
            g2CutNow = false;
            int mo = G2MedOverride(map, ix, iz);
            if (mo >= 0) return mo == 1;
            float cx0 = ix * LatticeCell, cz0 = iz * LatticeCell;
            if (G2CellRects(cx0, cz0, cx0 + LatticeCell, cz0 + LatticeCell) > 0) { g2CutNow = true; G2Stats.cellsCut++; return false; }
            int cls = G2ClassAt(new Vector2(cx0 + 0.5f * LatticeCell, cz0 + 0.5f * LatticeCell));
            if (cls == 2) { g2CutNow = true; return false; }   // a whole yard cell: the asphalt, by the classified path
            return cls == 1;
        }

        /// <summary>The new ground at a plan point (PavedAt's question).</summary>
        static bool G2PavedAt(CityMap map, float x, float z)
        {
            int mo = G2MedOverride(map, Mathf.FloorToInt(x / LatticeCell), Mathf.FloorToInt(z / LatticeCell));
            if (mo >= 0) return mo == 1;
            return G2Inside(new Vector2(x, z));
        }

        /// <summary>For the ground audit: the class the new ground gives a
        /// plan point (needs the tile prepared: <see cref="G2PrepareForTools"/>).</summary>
        public static bool G2PavedForTools(CityMap map, float x, float z) => G2PavedAt(map, x, z);
        /// <summary>For the ground audit: 0 grass, 1 concrete, 2 asphalt yard (the medians' verdict first).</summary>
        public static int G2ClassForTools(CityMap map, float x, float z)
        {
            int mo = G2MedOverride(map, Mathf.FloorToInt(x / LatticeCell), Mathf.FloorToInt(z / LatticeCell));
            if (mo >= 0) return mo;
            return G2ClassAt(new Vector2(x, z));
        }
        /// <summary>For the ground audit: prepare the outline rects of tile (tx, tz) without building it.</summary>
        public static void G2PrepareForTools(CityMap map, Trims trims, Dictionary<long, List<CityBuildings.B>> buildings, int tx, int tz)
        {
            CityHouses.Bind(map, trims, buildings);
            var min = new Vector2(tx * TileSize, tz * TileSize);
            PrepareGround2(map, min, min + Vector2.one * TileSize);
        }
        /// <summary>For the ground audit: the old rule's class of the lattice cell under a point (uncached).</summary>
        public static bool OldPavedForTools(CityMap map, float x, float z) =>
            PavedRule(map, new Vector2((Mathf.Floor(x / LatticeCell) + 0.5f) * LatticeCell, (Mathf.Floor(z / LatticeCell) + 0.5f) * LatticeCell));

        /// <summary>For the ground audit: the old rule's causes at a cell centre: 1 the Uptown disc,
        /// 2 the 20 m building halo, 4 a walk street's frontage.</summary>
        public static int OldCausesForTools(CityMap map, Vector2 c) =>
            (Vector2.Distance(c, map.uptown) < 1000f ? 1 : 0) | (map.AnyFootprintNear(c, 20f, nonHouseOnly: true) ? 2 : 0) | (WalkFrontage(map, c) ? 4 : 0);
        /// <summary>For the ground audit: the medians' own verdict on a cell (-1 none, 0 grass, 1 concrete).</summary>
        public static int G2MedForTools(CityMap map, int ix, int iz) => G2MedOverride(map, ix, iz);
        /// <summary>For the ground audit: does this street pave a frontage band?</summary>
        public static bool FrontageEdgeForTools(CityMap map, CityMap.Edge e) { EnsureWalkCache(map); return WalkEdge(map, e) && !Cs3Residential(map, e); }

        /// <summary>Cut the pieces in <see cref="lotOut"/> (tile frame) along
        /// every rect side through the cell.</summary>
        static void G2CutLotOut(float cx0, float cz0, float cx1, float cz1, Vector2 o2)
        {
            foreach (var sg in g2CellRects) CutPiecesAlong(sg, cx0, cz0, cx1, cz1, o2);
        }

        /// <summary>Emit the cut pieces (consumed), each by the class at its
        /// middle; a driveway in the cell is cut out of either class as before.</summary>
        static void G2EmitClassified(List<List<Vector3>> pieces, Vector3 o, float cx0, float cz0, float cx1, float cz1)
        {
            g2Grass.Clear(); g2Paved.Clear(); g2Yard.Clear();
            foreach (var piece in pieces)
            {
                var m = Vector3.zero; foreach (var q in piece) m += q; m /= piece.Count;
                int cls = G2ClassAt(new Vector2(m.x + o.x, m.z + o.z));
                if (cls == 0 && GroundGapFixOn && LotEntWideAt(lotEntMapFor, m.x + o.x, m.z + o.z)) cls = 1;   // (round L2) the way's apron, not grass
                if (cls != 2 && GroundLotGapsOn && lotMapFor != null && !SurveyGroundAt(lotMapFor, new Vector2(m.x + o.x, m.z + o.z)) && LotGapPaveAt(lotMapFor, m.x + o.x, m.z + o.z)) cls = 2;   // (round L2) a strip between lots: their asphalt
                if (cls == 2 && OutlineProfileOn && lotMapFor != null && CityParts.Here(new Vector2(m.x + o.x, m.z + o.z)) && G2Sliver(lotMapFor, new Vector2(m.x + o.x, m.z + o.z))) cls = 1;
                (cls == 1 ? g2Paved : cls == 2 ? g2Yard : g2Grass).Add(piece);
            }
            pieces.Clear();
            G2Stats.pieces += g2Grass.Count + g2Paved.Count + g2Yard.Count;
            // a yard: the lots' asphalt (world-planar at 12 m, as a lot's), flush on the lattice
            var ab = buckets[(int)SlotOf(JunctionProfile, Surface.AsphaltOld)];
            foreach (var piece in g2Yard) { EmitFlat(ab, piece, o, false); FreePoly(piece); }
            g2Yard.Clear();
            if (DrivesInCell(cx0, cz0, cx1, cz1))
            {
                drvCur.Clear(); drvCur.AddRange(g2Grass); EmitDrivePieces(drvCur, GroundBucket(false), false, o);
                drvCur.Clear(); drvCur.AddRange(g2Paved); EmitDrivePieces(drvCur, GroundBucket(true), true, o);
            }
            else
            {
                foreach (var piece in g2Grass) { EmitGroundPiece(GroundBucket(false), piece, false, o); FreePoly(piece); }
                foreach (var piece in g2Paved) { EmitGroundPiece(GroundBucket(true), piece, true, o); FreePoly(piece); }
            }
            g2Grass.Clear(); g2Paved.Clear();
        }
        /// <summary>(GROUND 12-29, with PSX_CITY_OUTLINEPROFILE=1; Good Samaritan Way at -2880,4215) What a yard has left between the concrete of a walk and that of a plaza, less than
        /// ten feet wide: concrete as its neighbor. As asphalt it was a row of dark scraps in the sidewalk.</summary>
        const float SliverHalfM = 1.5f;
        static bool G2Sliver(CityMap map, Vector2 p)
        {
            int At(Vector2 q) { int l = StripLotAt(map, q); return l == 1 ? 2 : l == 2 ? 1 : G2ClassAt(q); }
            for (int k = 0; k < 4; k++)
            {
                float a = k * 0.25f * Mathf.PI; var d = new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * SliverHalfM; int u = At(p + d), v = u == 2 ? 2 : At(p - d);
                if (u != 2 && v != 2 && (u == 1 || v == 1)) return true;
            }
            return false;
        }
        static readonly List<List<Vector3>> g2Grass = new List<List<Vector3>>(16), g2Paved = new List<List<Vector3>>(16), g2Yard = new List<List<Vector3>>(16);

        /// <summary>A cell no lot touches, cut along the outlines through it.</summary>
        static void G2CutCell(TileMeshes tm, Vector3 p00, Vector3 p01, Vector3 p11, Vector3 p10)
        {
            long t0 = System.Diagnostics.Stopwatch.GetTimestamp();
            var o = tm.origin; var o2 = new Vector2(o.x, o.z);
            float cx0 = p00.x + o.x, cz0 = p00.z + o.z, cx1 = p11.x + o.x, cz1 = p11.z + o.z;
            for (int tri = 0; tri < 2; tri++)
            {
                foreach (var pp in lotOut) FreePoly(pp);
                lotOut.Clear();
                var first = NewPoly();
                if (tri == 0) { first.Add(p00); first.Add(p10); first.Add(p11); }
                else { first.Add(p00); first.Add(p11); first.Add(p01); }
                lotOut.Add(first);
                G2CutLotOut(cx0, cz0, cx1, cz1, o2);
                G2EmitClassified(lotOut, o, cx0, cz0, cx1, cz1);
            }
            G2Stats.ticks += System.Diagnostics.Stopwatch.GetTimestamp() - t0;
        }
    }
}
