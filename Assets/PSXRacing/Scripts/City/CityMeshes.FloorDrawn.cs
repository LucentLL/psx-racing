using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.City
{
    // ======================================================================
    //  STOREFRONT FLOORS FROM THE DRAWN SURFACE (city faults round B2,
    //  2026-12-07 night; the owner on PC107: "Stores entrances are halfway
    //  underground"; PC108 stood them at the frontage).
    //
    //  THE CAUSE OF WHAT PC108 LEFT. PC108's shop fronts step with the ground
    //  in front of them, but read that ground off a MODEL - the lattice's
    //  plane over the natural ground at its corners, and a walk street's slab
    //  at the crown + 0.12 falling 1V:4H past the walk - not off what the tile
    //  draws there. The tile draws more: the walk's BACKING runs level from
    //  the walk's back (0.2 m over the lane edge) for up to 5-10 m over a
    //  lattice the road corridor holds 0.10 m under the tarmac (the model fell
    //  away under it: a door 0.2-0.5 m under the walk it opens on), a house's
    //  lot graded level, a lot's islands, a junction's fan floor - and where
    //  the drawn surface lay under the model a door stood a step over its lot
    //  (the strip-centre bays: floating 101 -> 155).
    //
    //  THE RULE (PSX_CITY_FLOORFIX_DRAWN; =0 PC108's model). A shop front's
    //  floor - its door, the bury at its high end, the plinth under it - is
    //  read off THE TILE'S OWN DRAWN SURFACES in front of it: every ground,
    //  walk, paver, lot and road triangle the tile has laid by the time its
    //  buildings are built (and the lot islands it lays at the end), the
    //  highest under the model + 3 m, 1 m out of the wall, every metre - the
    //  surface SANITY B1 measures the floors against. Outside the tile (the
    //  neighbour draws it) or over nothing drawn: the model, as PC108. The
    //  building's own floor (its storeys, its roof: what the far skyline and
    //  the proxies stand it on) is PC108's, so nothing jumps at the hand-over.
    //  The shopfronts are drawn by the tiles alone (the skyline and the
    //  proxies draw none), so a tile's steps are its own.
    // ======================================================================
    public static partial class CityMeshes
    {
        /// <summary>Round B2: shop fronts' floors read off the tile's drawn surfaces (default ON when its numbers pass);
        /// PSX_CITY_FLOORFIX_DRAWN=0: PC108's model. Not readonly: the sanity check and the shots build both.</summary>
        public static bool FloorDrawnOn = System.Environment.GetEnvironmentVariable("PSX_CITY_FLOORFIX_DRAWN") != "0";

        const float FdCell = 4f;
        const int FdN = (int)(TileSize / FdCell);
        /// <summary>How far over the model a drawn surface may lie and still be the frontage (a deck or a bridge overhead is not).</summary>
        const float FdOverM = 3f;
        static readonly List<Vector3> fdTris = new List<Vector3>(1 << 15);
        static readonly List<int>[] fdGrid = FdNewGrid();
        static bool fdGathered, fdTile;
        static Vector2 fdMin;

        /// <summary>What the reads cost and found (the sanity check prints them).</summary>
        public static class FloorDrawnStats
        {
            public static long gatherTicks, readTicks, tris, reads, drawn, model;
            public static int tiles;
            public static double maxGatherMs;
            public static void Reset() { gatherTicks = readTicks = tris = reads = drawn = model = 0; tiles = 0; maxGatherMs = 0; }
            public static string Line()
            {
                double f = 1000.0 / System.Diagnostics.Stopwatch.Frequency;
                return $"drawn frontage reads: {tiles} tiles gathered ({tris} triangles) in {gatherTicks * f:0} ms (max {maxGatherMs:0.0} ms a tile), {reads} reads in {readTicks * f:0} ms: {drawn} on a drawn surface, {model} on the model (outside the tile or over nothing)";
            }
        }

        static List<int>[] FdNewGrid()
        {
            var g = new List<int>[FdN * FdN];
            for (int i = 0; i < g.Length; i++) g[i] = new List<int>(4);
            return g;
        }

        /// <summary>A tile's building phase begins (BuildBuildings): the next frontage read gathers its surfaces.</summary>
        static void FloorDrawnBegin(Vector2 tileMin)
        {
            fdTile = FloorFixOn && FloorDrawnOn;
            fdGathered = false;
            fdMin = tileMin;
        }

        /// <summary>This tile's drawn surfaces (the ground mesh's slots, the road mesh's - its lots - and the lot
        /// islands still to be flushed), the faces that look up, gridded in 4 m cells.</summary>
        static void FdGather()
        {
            long t0 = System.Diagnostics.Stopwatch.GetTimestamp();
            fdGathered = true;
            fdTris.Clear();
            foreach (var l in fdGrid) l.Clear();
            var o = tileOrigin;
            for (int si = 0; si < buckets.Length; si++)
            {
                var sl = (Slot)si;
                bool want = sl == Slot.Ground || sl == Slot.Pavement || sl == Slot.Sidewalk || sl == Slot.MedianBed || sl == Slot.WalkPaver || sl == Slot.Concrete || RoadSlot(si, out _, out _);
                if (!want) continue;
                var bk = buckets[si];
                for (int pass = 0; pass < 2; pass++)
                {
                    var tl = pass == 0 ? bk.t : bk.tn;
                    if (tl == null) continue;
                    for (int k = 0; k + 2 < tl.Count; k += 3) FdAdd(bk.v[tl[k]] + o, bk.v[tl[k + 1]] + o, bk.v[tl[k + 2]] + o);
                }
            }
            // the lot islands' tops (laid into the ground at the end of the build)
            foreach (var piece in islandTops)
                for (int k = 1; k + 1 < piece.Count; k++) FdAdd(piece[0] + o, piece[k + 1] + o, piece[k] + o);
            long dt = System.Diagnostics.Stopwatch.GetTimestamp() - t0;
            FloorDrawnStats.gatherTicks += dt; FloorDrawnStats.tiles++;
            FloorDrawnStats.maxGatherMs = System.Math.Max(FloorDrawnStats.maxGatherMs, dt * 1000.0 / System.Diagnostics.Stopwatch.Frequency);
        }

        static void FdAdd(Vector3 a, Vector3 b, Vector3 c)
        {
            float x0 = Mathf.Min(a.x, Mathf.Min(b.x, c.x)) - fdMin.x, x1 = Mathf.Max(a.x, Mathf.Max(b.x, c.x)) - fdMin.x;
            float z0 = Mathf.Min(a.z, Mathf.Min(b.z, c.z)) - fdMin.y, z1 = Mathf.Max(a.z, Mathf.Max(b.z, c.z)) - fdMin.y;
            if (x1 < 0f || z1 < 0f || x0 >= TileSize || z0 >= TileSize) return;
            // a face that looks up (SANITY B1's: a curb's, a wall's face is not a floor)
            float nx = (b.y - a.y) * (c.z - a.z) - (b.z - a.z) * (c.y - a.y);
            float ny = (b.z - a.z) * (c.x - a.x) - (b.x - a.x) * (c.z - a.z);
            float nz = (b.x - a.x) * (c.y - a.y) - (b.y - a.y) * (c.x - a.x);
            float mag = Mathf.Sqrt(nx * nx + ny * ny + nz * nz);
            if (mag < 1e-6f || Mathf.Abs(ny) < 0.25f * mag) return;
            int idx = fdTris.Count;
            fdTris.Add(a); fdTris.Add(b); fdTris.Add(c);
            int gx0 = Mathf.Clamp((int)(x0 / FdCell), 0, FdN - 1), gx1 = Mathf.Clamp((int)(x1 / FdCell), 0, FdN - 1);
            int gz0 = Mathf.Clamp((int)(z0 / FdCell), 0, FdN - 1), gz1 = Mathf.Clamp((int)(z1 / FdCell), 0, FdN - 1);
            for (int gz = gz0; gz <= gz1; gz++)
                for (int gx = gx0; gx <= gx1; gx++) fdGrid[gz * FdN + gx].Add(idx);
            FloorDrawnStats.tris++;
        }

        /// <summary>The highest drawn surface of this tile over p at or under yMax (false: none, or p outside the tile).</summary>
        static bool FdTop(Vector2 p, float yMax, out float y)
        {
            y = float.NegativeInfinity;
            float lx = p.x - fdMin.x, lz = p.y - fdMin.y;
            if (lx < 0f || lz < 0f || lx >= TileSize || lz >= TileSize) return false;
            if (!fdGathered) FdGather();
            bool hit = false;
            foreach (int idx in fdGrid[(int)(lz / FdCell) * FdN + (int)(lx / FdCell)])
            {
                Vector3 a = fdTris[idx], b = fdTris[idx + 1], c = fdTris[idx + 2];
                float d = (b.z - c.z) * (a.x - c.x) + (c.x - b.x) * (a.z - c.z);
                if (Mathf.Abs(d) < 1e-9f) continue;
                float l1 = ((b.z - c.z) * (p.x - c.x) + (c.x - b.x) * (p.y - c.z)) / d;
                float l2 = ((c.z - a.z) * (p.x - c.x) + (a.x - c.x) * (p.y - c.z)) / d;
                float l3 = 1f - l1 - l2;
                const float e = -1e-4f;
                if (l1 < e || l2 < e || l3 < e) continue;
                float yy = l1 * a.y + l2 * b.y + l3 * c.y;
                if (yy > yMax || yy <= y) continue;
                y = yy; hit = true;
            }
            return hit;
        }

        /// <summary>The frontage a shop front's door opens on at plan point p: the tile's drawn surface there
        /// (round B2), else - outside the tile, over nothing drawn, the far skyline, a proxy, the switch off -
        /// PC108's model (<see cref="FrontY"/>).</summary>
        static float FrontD(CityMap map, Vector2 p)
        {
            float m = FrontY(map, p);
            if (!fdTile || !inBuild || skylineBuild || proxyBuild) return m;
            long t0 = System.Diagnostics.Stopwatch.GetTimestamp();
            bool hit = FdTop(p, m + FdOverM, out float y);
            FloorDrawnStats.readTicks += System.Diagnostics.Stopwatch.GetTimestamp() - t0;
            FloorDrawnStats.reads++;
            if (hit) { FloorDrawnStats.drawn++; return y; }
            FloorDrawnStats.model++;
            return m;
        }

        /// <summary>
        /// PC108's model (<see cref="FrontY"/>) with the walk's BACKING (CityMeshes.WalkBack.cs): behind a walk
        /// street's walk the tile lays the ground level with the walk's back - to where the land comes back up to
        /// it within <see cref="WalkBackFillM"/>, else for <see cref="WalkBackLevelM"/> where the land stays near
        /// it (within <see cref="WalkBackNearM"/>), at least <see cref="WalkBackMinM"/> where it falls away - and
        /// only then banks down 1V:4H; PC108's model banked down from the walk's back + 0.6 m (the plain verge).
        /// Read off the natural lattice (<see cref="FrontGround"/>), the same number in a tile, the far skyline and a
        /// proxy. Where the tile's drawn surface is not at hand (outside the tile) this is the shop fronts' read.
        /// </summary>
        public static float FrontYB(CityMap map, Vector2 p)
        {
            float g = FrontGround(map, p.x, p.y);
            if (!FloorFixWalkOn) return g;
            if (!map.NearestRoadPoint(p, 14f + WalkBackFillM, true, out int ei, out float s, out _)) return g;
            var e = map.edges[ei];
            if (e.tunnel || e.bridge || e.ElevatedAt(s)) return g;
            float off = OffRoadModel(e, null, s, p);
            if (off < -0.3f || off > 4.2f + WalkBackFillM + 4f) return g;
            bool walk = WalksOn && WalkEdge(map, e);
            float w = walk ? WalkWOf(map, e) : 0f;
            float top = e.YAt(s) + (walk ? WalkFrontM : -0.03f);
            float level = VergeShoulderM;
            if (walk && WalkBackOn && off > w)
            {
                // the backing's run out of the walk's back, along the way out to p (WalkBackFill on the natural lattice)
                RoadsideOccupancy.RoadEdgeAt(e, null, Mathf.Clamp(s, 0f, e.length), out var c, out var right, out float hl, out float hr);
                float lat = Vector2.Dot(p - c, right);
                var outw = lat >= 0f ? right : -right;
                var s0 = c + outw * ((lat >= 0f ? hr : hl) + w);
                float deep = float.NaN; level = float.NaN;
                for (float ee = 0f; ee <= WalkBackFillM + 1e-3f; ee += 0.5f)
                {
                    var q = s0 + outw * ee;
                    float l = FrontGround(map, q.x, q.y);
                    if (l >= top) { level = ee; break; }
                    if (float.IsNaN(deep) && l < top - WalkBackNearM) deep = ee;
                }
                if (float.IsNaN(level)) level = float.IsNaN(deep) ? WalkBackLevelM : Mathf.Clamp(deep, WalkBackMinM, WalkBackLevelM);
            }
            float side = top - Mathf.Max(0f, off - w - level) * 0.25f;
            return Mathf.Max(g, side);
        }

        /// <summary><see cref="FrontHigh"/> / <see cref="FrontLow"/> on <see cref="FrontD"/>: a shop front's frontage, every metre at most.</summary>
        static float FrontHighD(CityMap map, Vector2 a, Vector2 c, Vector2 n)
        {
            float len = Vector2.Distance(a, c);
            int k = Mathf.Max(2, Mathf.CeilToInt(len));
            float hi = float.NegativeInfinity;
            for (int j = 0; j <= k; j++) hi = Mathf.Max(hi, FrontD(map, Vector2.Lerp(a, c, j / (float)k) + n * FrontOutM));
            return hi;
        }

        static float FrontLowD(CityMap map, Vector2 a, Vector2 c, Vector2 n)
        {
            float len = Vector2.Distance(a, c);
            int k = Mathf.Max(2, Mathf.CeilToInt(len));
            float lo = float.PositiveInfinity;
            for (int j = 0; j <= k; j++) lo = Mathf.Min(lo, FrontD(map, Vector2.Lerp(a, c, j / (float)k) + n * FrontOutM));
            return lo;
        }
    }
}
