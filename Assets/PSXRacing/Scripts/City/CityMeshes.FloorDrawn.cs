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
    //  THE RULE (PSX_CITY_FLOORFIX_DRAWN=1; default OFF = PC108's model). A shop front's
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
        /// <summary>Round B2: shop fronts' floors read off the tile's drawn surfaces, PSX_CITY_FLOORFIX_DRAWN=1. DEFAULT OFF
        /// (= PC108's model, exactly) by the brief's gate until the head's own whole-city numbers and its pictures pass
        /// (round B2 fix round, 12-08: not yet measured on this head). Not readonly: the sanity check and the shots build both.</summary>
        public static bool FloorDrawnOn = System.Environment.GetEnvironmentVariable("PSX_CITY_FLOORFIX_DRAWN") == "1";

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
            public static int tiles, pads, padRuns, padsTooTall, padsEdge, padsNoPaving;
            /// <summary>(Round B2 fix) steep fronts (the door at the walk leaves the high end buried past SteepBuryM), those given the balanced floor;
            /// shop runs whose plinth was read off the drawn surface, those left without one (wholly under it).</summary>
            public static int steep, steepSplit, plinthDrawnRuns, plinthDrawnNone;
            public static double maxGatherMs, maxChunkMs, padM2, padMaxFace, padLatM2;
            public static void Reset() { gatherTicks = readTicks = tris = reads = drawn = model = 0; tiles = pads = padRuns = padsTooTall = padsEdge = padsNoPaving = 0; steep = steepSplit = plinthDrawnRuns = plinthDrawnNone = 0; maxGatherMs = maxChunkMs = padM2 = padMaxFace = padLatM2 = 0; }
            public static string Line()
            {
                double f = 1000.0 / System.Diagnostics.Stopwatch.Frequency;
                return $"drawn frontage reads: {tiles} tiles gathered ({tris} triangles) in {gatherTicks * f:0} ms (max {maxGatherMs:0.0} ms a tile, the longest step {maxChunkMs:0.0} ms), {reads} reads in {readTicks * f:0} ms: {drawn} on a drawn surface, {model} on the model (outside the tile or over nothing); " +
                       $"steep fronts (PSX_CITY_FLOORFIX_STEEP {(FloorSteepOn ? "ON" : "OFF")}: the door at the walk leaves the high end buried over {SteepBuryM:0.00} m) {steep}, given the balanced floor (PC108 stood them higher) {steepSplit}; " +
                       $"shop runs' plinths read off the drawn surface {plinthDrawnRuns}, left out (wholly under it) {plinthDrawnNone}; " +
                       $"raised walks (PSX_CITY_FLOORFIX_PADS {(FloorPadsOn ? "ON" : "OFF")}): {pads} bays in {padRuns} runs, {padM2:0} m2 ({padLatM2:0} m2 over the ground mesh's lattice: round L's G1 rises by at most that), tallest face {padMaxFace:0.00} m, {padsTooTall} steep bays left buried (a face over {PadMaxFaceM:0.0} m), {padsEdge} left buried at a tile's edge or over nothing drawn, {padsNoPaving} on a tile with no paved ground (left stepped)";
            }
        }

        /// <summary>The building floors cached (FrontFloor) under which setting of the switch: a run that builds both
        /// (the sanity check, the shots) reads each with its own.</summary>
        static bool floorCacheDrawn;
        static void FloorCacheSwitch()
        {
            if (floorCacheDrawn == FloorDrawnOn) return;
            floorCache.Clear();
            floorCacheDrawn = FloorDrawnOn;
        }

        /// <summary>The ground a wall's plinth stands over at plan point p (<see cref="PlinthBelowFloor"/>): the tile's
        /// drawn surface (round B2: a plinth only where the ground in front really falls below the floor), else - the
        /// switch off, outside the tile - the lattice as PC108 read it.</summary>
        static float PlinthGround(CityMap map, Vector2 p)
        {
            float g = FrontGround(map, p.x, p.y);
            if (!fdTile || !inBuild || skylineBuild || proxyBuild) return g;
            return FdTop(p, FrontY(map, p) + FdOverM, out float y) ? y : g;
        }

        static List<int>[] FdNewGrid()
        {
            var g = new List<int>[FdN * FdN];
            for (int i = 0; i < g.Length; i++) g[i] = new List<int>(4);
            return g;
        }

        /// <summary>The building phase of a tile begins: the frontage reads gather its surfaces.</summary>
        static void FloorDrawnBegin(Vector2 tileMin)
        {
            fdTile = FloorFixOn && FloorDrawnOn;
            fdGathered = false; fdGathering = false;
            fdMin = tileMin;
            padQueue.Clear();
            sb9Walks.Clear();
        }

        /// <summary>Triangles gathered a step of the time-sliced build (about 2-3 ms in the editor; the city perf
        /// probe's big step is 8 ms).</summary>
        const int FdChunkTris = 12000;
        static bool fdGathering;
        static int fdSlot, fdPass, fdK, fdIsland;
        static long fdTileTicks;

        /// <summary>TileSteps, before BuildBuildings (city faults B2): the tile's drawn surfaces gathered a chunk a
        /// step, on a tile with a building that is not a house (a frontage to read); elsewhere nothing.</summary>
        static IEnumerable<int> FloorDrawnGatherSteps(CityMap map, Dictionary<long, List<CityBuildings.B>> buildings, int tx, int tz)
        {
            FloorDrawnBegin(new Vector2(tx * TileSize, tz * TileSize));
            if (!(fdTile && FloorDrawnTileWants(map, buildings, tx, tz)) && !Sb12Gather(map, buildings, tx, tz)) yield break;   // (SMALL BUILDINGS 12: the lots' own read)
            FdGatherReset();
            while (!FdGatherChunk(FdChunkTris)) { yield return 0; stepPhase = 6; stepItem = -2; stepPart = 40; }
            stepItem = -1; stepPart = 0;
        }

        /// <summary>Does this tile stand a building whose floor reads its frontage (a non-house footprint, a fill box)?</summary>
        static bool FloorDrawnTileWants(CityMap map, Dictionary<long, List<CityBuildings.B>> buildings, int tx, int tz)
        {
            var list = map.FootprintsInTile(tx, tz);
            if (list != null)
                foreach (int fi in list)
                {
                    var f = map.footprints[fi];
                    if (f.propKind == 0 && !f.hidden && f.style != 3 && !f.gable && f.landmark == 0) return true;
                }
            long key = ((long)tx << 24) ^ (tz & 0xFFFFFF);
            if (buildings != null && buildings.TryGetValue(key, out var bl))
                foreach (var b in bl) if (b.kind == 0 && !b.gable) return true;
            return false;
        }

        /// <summary>Per gathered triangle: is it the ground mesh's lattice (its Ground or Pavement slot: what round L's G1
        /// counts as ground lying under another surface)? The raised walks' bound on G1.</summary>
        static readonly List<bool> fdLat = new List<bool>(1 << 13);
        static bool fdAddLat;

        static void FdGatherReset()
        {
            fdTris.Clear(); fdLat.Clear();
            foreach (var l in fdGrid) l.Clear();
            fdSlot = 0; fdPass = 0; fdK = 0; fdIsland = 0; fdTileTicks = 0;
            fdGathering = true;
        }

        /// <summary>This tile's drawn surfaces (the ground mesh's slots, the road mesh's - its lots - and the lot
        /// islands still to be flushed), the faces that look up, gridded in 4 m cells: up to <paramref name="budget"/>
        /// triangles more; true when all are in.</summary>
        static bool FdGatherChunk(int budget)
        {
            long t0 = System.Diagnostics.Stopwatch.GetTimestamp();
            var o = tileOrigin;
            int done = 0;
            for (; fdSlot < buckets.Length; fdSlot++, fdPass = 0, fdK = 0)
            {
                var sl = (Slot)fdSlot;
                bool want = sl == Slot.Ground || sl == Slot.Pavement || sl == Slot.Sidewalk || sl == Slot.MedianBed || sl == Slot.WalkPaver || sl == Slot.Concrete || RoadSlot(fdSlot, out _, out _);
                if (!want) continue;
                var bk = buckets[fdSlot];
                fdAddLat = sl == Slot.Ground || sl == Slot.Pavement;
                for (; fdPass < 2; fdPass++, fdK = 0)
                {
                    var tl = fdPass == 0 ? bk.t : bk.tn;
                    if (tl == null) continue;
                    for (; fdK + 2 < tl.Count; fdK += 3)
                    {
                        if (done >= budget) { FdChunkEnd(t0, false); return false; }
                        FdAdd(bk.v[tl[fdK]] + o, bk.v[tl[fdK + 1]] + o, bk.v[tl[fdK + 2]] + o);
                        done++;
                    }
                }
            }
            // the lot islands' tops (laid into the ground at the end of the build)
            fdAddLat = true;
            for (; fdIsland < islandTops.Count; fdIsland++)
            {
                var piece = islandTops[fdIsland];
                for (int k = 1; k + 1 < piece.Count; k++) FdAdd(piece[0] + o, piece[k + 1] + o, piece[k] + o);
            }
            FdChunkEnd(t0, true);
            return true;
        }

        static void FdChunkEnd(long t0, bool last)
        {
            long dt = System.Diagnostics.Stopwatch.GetTimestamp() - t0;
            fdTileTicks += dt;
            FloorDrawnStats.gatherTicks += dt;
            double f = 1000.0 / System.Diagnostics.Stopwatch.Frequency;
            FloorDrawnStats.maxChunkMs = System.Math.Max(FloorDrawnStats.maxChunkMs, dt * f);
            if (!last) return;
            fdGathered = true; fdGathering = false;
            FloorDrawnStats.tiles++;
            FloorDrawnStats.maxGatherMs = System.Math.Max(FloorDrawnStats.maxGatherMs, fdTileTicks * f);
        }

        /// <summary>The whole gather at once (a read before the steps gathered it: a build outside TileSteps' order).</summary>
        static void FdGather()
        {
            if (!fdGathering) FdGatherReset();
            while (!FdGatherChunk(int.MaxValue)) { }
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
            fdLat.Add(fdAddLat);
            int gx0 = Mathf.Clamp((int)(x0 / FdCell), 0, FdN - 1), gx1 = Mathf.Clamp((int)(x1 / FdCell), 0, FdN - 1);
            int gz0 = Mathf.Clamp((int)(z0 / FdCell), 0, FdN - 1), gz1 = Mathf.Clamp((int)(z1 / FdCell), 0, FdN - 1);
            for (int gz = gz0; gz <= gz1; gz++)
                for (int gx = gx0; gx <= gx1; gx++) fdGrid[gz * FdN + gx].Add(idx);
            FloorDrawnStats.tris++;
        }

        /// <summary>The highest drawn surface of this tile over p at or under yMax (false: none, or p outside the tile).</summary>
        static bool FdTop(Vector2 p, float yMax, out float y) => FdTop(p, yMax, out y, out _);

        /// <summary>... and whether that surface is the ground mesh's lattice (<see cref="fdLat"/>).</summary>
        static bool FdTop(Vector2 p, float yMax, out float y, out bool lat)
        {
            y = float.NegativeInfinity; lat = false;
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
                y = yy; hit = true; lat = fdLat[idx / 3];
            }
            return hit;
        }

        /// <summary>The frontage a shop front's door opens on at plan point p: the tile's drawn surface there
        /// (round B2), else - outside the tile, over nothing drawn, the far skyline, a proxy, the switch off -
        /// PC108's model (<see cref="FrontY"/>).</summary>
        static float FrontD(CityMap map, Vector2 p) => FrontD(map, p, out _);

        /// <summary><see cref="FrontD(CityMap, Vector2)"/>; <paramref name="drawn"/>: read off the tile's drawn surface (not the model).</summary>
        static float FrontD(CityMap map, Vector2 p, out bool drawn)
        {
            drawn = false;
            float m = FrontY(map, p);
            if (!fdTile || !inBuild || skylineBuild || proxyBuild) return m;
            long t0 = System.Diagnostics.Stopwatch.GetTimestamp();
            bool hit = FdTop(p, m + FdOverM, out float y);
            FloorDrawnStats.readTicks += System.Diagnostics.Stopwatch.GetTimestamp() - t0;
            FloorDrawnStats.reads++;
            if (hit) { FloorDrawnStats.drawn++; drawn = true; return y; }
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
        /// proxy. NOT read by any build (the review's D8): only the editor's diagnostic (Editor/FloorSurfaceDiag.cs) prints
        /// it beside the drawn surface, as a candidate model. A shop front's read outside the tile, over nothing drawn, in the
        /// far skyline or a proxy is PC108's <see cref="FrontY"/> (<see cref="FrontD(CityMap, Vector2, out bool)"/>).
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

        // ------------------------------------------------------------------
        //  THE RAISED WALK (round B2; the brief: "where a strip centre's lot
        //  slopes along the front, the walk in front may follow the bay floors
        //  (a raised walk with a curb to the lot is the real form)"). A bay whose
        //  lot rises along it more than a step takes - its door at the lot, its
        //  high end buried past PadNeedM - stands instead at the HIGHEST lot in
        //  front of it, on a level concrete walk PadDeepM deep (under its 1.3 m
        //  canopy and past it), with a face down to the lot along its edge and
        //  down to the lot or the next bay's walk at its ends: the strip centre's
        //  stepped walk on a hill. In the ground mesh's concrete (its Pavement
        //  slot, the paved frontage round it: no new draw; the ground's
        //  collider: a car meets its face as it meets a curb).
        //  Never a face over PadMaxFaceM (a loading dock, not a walk): that bay
        //  stays stepped as PC108 drew it.
        // ------------------------------------------------------------------
        /// <summary>Round B2: the raised walks, OPT-IN (PSX_CITY_FLOORFIX_PADS=1); default OFF - the steep bays stay stepped,
        /// their high ends buried by their own slope. Measured whole city ON (v4/v5): floating bays 99 OLD -> 35, but bays
        /// sunk > 0.5 m 30 (PC108) -> 245: B1 reads each bay's frontage up to its run's ends, where a raised walk steps
        /// to its neighbour's level, so one of the two bays at every step reads the other's walk (a step in the walk
        /// is a step at the shop's foot either way); not shipped until the step is drawn as the check can pass it. WITHHELD from
        /// every build (the review's D5): no LAB row, the bake never sets it - the editor checks' switch only.</summary>
        public static bool FloorPadsOn = System.Environment.GetEnvironmentVariable("PSX_CITY_FLOORFIX_PADS") == "1";
        const float PadDeepM = 2.0f;
        /// <summary>A bay whose high end would stay buried more than this stands on a raised walk.</summary>
        const float PadNeedM = 0.12f;
        public const float PadMaxFaceM = 1.0f;
        /// <summary>The walk starts this far inside the wall (no seam at the shop's foot) and its faces go this far into the lot.</summary>
        const float PadInM = 0.05f, PadSinkM = 0.05f;
        static readonly float[] padDepths = { 0.3f, 0.7f, FrontOutM, 1.5f, PadDeepM };

        struct PadSpec { public Vector2 ra, rc, n; public float top, lt, rt; public int fronts; }
        /// <summary>The raised walks the tile's buildings asked for, drawn at the very end of its build
        /// (<see cref="FloorDrawnFlushPads"/>): after the ground's closing pass, the islands, the lot curbs and the
        /// lane clip, none of which reads them (a walk laid among them gave a sheet an open edge to close and could
        /// move a lot island's curb into another slot), just before the ground mesh is made.</summary>
        static readonly List<PadSpec> padQueue = new List<PadSpec>(16);

        /// <summary>TileSteps, before the ground mesh (city faults B2): the queued raised walks into the ground's
        /// concrete (a bay takes one only on a tile already drawing paved ground: no new submesh, so no new draw).</summary>
        static void FloorDrawnFlushPads(CityMap map, TileMeshes tm)
        {
            Sb9FlushWalks(map, tm);   // SMALL BUILDINGS 5: the strip centres' covered walks (their switch on)
            if (padQueue.Count == 0) return;
            foreach (var p in padQueue) EmitPad(tm, map, p.ra, p.rc, p.n, p.top, p.lt, p.rt, p.fronts);
            padQueue.Clear();
        }

        /// <summary>A raised walk in front of [pa, pc]: its top, the highest drawn surface under it (along the wall
        /// every half metre, 0.3 to 2 m out); false where its face would stand over <see cref="PadMaxFaceM"/>, or where
        /// any of it is not this tile's drawn surface (outside the tile, over nothing drawn: no walk across a tile's edge,
        /// whose far side the tile cannot read).</summary>
        static bool PadFits(CityMap map, Vector2 pa, Vector2 pc, Vector2 n, out float top)
        {
            float len = Vector2.Distance(pa, pc);
            int k = Mathf.Max(2, Mathf.CeilToInt(len * 2f));
            top = float.NegativeInfinity;
            float low = float.PositiveInfinity;
            foreach (float d in padDepths)
                for (int j = 0; j <= k; j++)
                {
                    float y = FrontD(map, Vector2.Lerp(pa, pc, j / (float)k) + n * d, out bool drawn);
                    if (!drawn) { FloorDrawnStats.padsEdge++; return false; }
                    top = Mathf.Max(top, y);
                    if (d == PadDeepM) low = Mathf.Min(low, y);
                }
            if (top - low > PadMaxFaceM) { FloorDrawnStats.padsTooTall++; return false; }
            return true;
        }

        /// <summary>The raised walk in front of the run [ra, rc] (<paramref name="fronts"/> bays) at <paramref name="top"/>:
        /// the level slab, its face along the lot, its ends down to the lot or to a lower neighbour's walk
        /// (<paramref name="leftTop"/> / <paramref name="rightTop"/>: the neighbouring runs' walks, NaN none; a higher
        /// neighbour draws the step itself). The walk's own texture, V in metres from its curb's nose (no stretch).</summary>
        static void EmitPad(TileMeshes tm, CityMap map, Vector2 ra, Vector2 rc, Vector2 n, float top, float leftTop, float rightTop, int fronts)
        {
            float len = Vector2.Distance(ra, rc);
            if (len < 0.05f) return;
            // the ground's own concrete (the paved frontage a strip centre's bays face: the diag's commonest surface in front
            // of them), in its slot of the ground mesh - not the street walks' slot, which the line gate reads as curbs
            var bk = buckets[(int)Slot.Pavement];
            bool keepNc = Bucket.NoCollide; Bucket.NoCollide = false;
            Vector2 dir = (rc - ra) / len;
            const float TexM = 6f;   // GroundUV's paved repeat
            Vector2 a0 = ra - n * PadInM, a1 = ra + n * PadDeepM, c1 = rc + n * PadDeepM, c0 = rc - n * PadInM;
            Vector2 UVp(Vector2 w) => new Vector2(w.x / TexM, w.y / TexM);
            bk.Up(L(a0, top, tm), L(a1, top, tm), L(c1, top, tm), L(c0, top, tm), UVp(a0), UVp(a1), UVp(c1), UVp(c0));
            float lowest = top;
            // the face along the lot, every metre or so, its foot a little into the lot (U along, V down from the top: no stretch)
            int k = Mathf.Max(1, Mathf.CeilToInt(len / 1.5f));
            var o3 = new Vector3(n.x, 0f, n.y);
            float yPrev = Mathf.Min(FrontD(map, a1), top) - PadSinkM;
            for (int j = 1; j <= k; j++)
            {
                Vector2 p = Vector2.Lerp(a1, c1, (j - 1) / (float)k), q = Vector2.Lerp(a1, c1, j / (float)k);
                float yq = Mathf.Min(FrontD(map, q), top) - PadSinkM;
                float up = (j - 1) / (float)k * len / TexM, uq = j / (float)k * len / TexM;
                bk.Face(L(p, yPrev, tm), L(p, top, tm), L(q, top, tm), L(q, yq, tm), o3,
                        new Vector2(up, (top - yPrev) / TexM), new Vector2(up, 0f), new Vector2(uq, 0f), new Vector2(uq, (top - yq) / TexM));
                lowest = Mathf.Min(lowest, Mathf.Min(yPrev, yq));
                yPrev = yq;
            }
            // the ends: down to a lower neighbour's walk, or to the lot
            for (int side = 0; side < 2; side++)
            {
                float nb = side == 0 ? leftTop : rightTop;
                if (!float.IsNaN(nb) && nb >= top - 0.005f) continue;   // the higher (or level) neighbour's step, or none
                Vector2 e0 = side == 0 ? a0 : c0, e1 = side == 0 ? a1 : c1;
                var f3 = side == 0 ? new Vector3(-dir.x, 0f, -dir.y) : new Vector3(dir.x, 0f, dir.y);
                const int ke = 3;
                float deep = PadDeepM + PadInM;
                float yA = float.IsNaN(nb) ? Mathf.Min(FrontD(map, e0 + n * (PadInM + 0.3f)), top) - PadSinkM : nb;
                for (int j = 1; j <= ke; j++)
                {
                    Vector2 p = Vector2.Lerp(e0, e1, (j - 1) / (float)ke), q = Vector2.Lerp(e0, e1, j / (float)ke);
                    float yB = float.IsNaN(nb) ? Mathf.Min(FrontD(map, q), top) - PadSinkM : nb;
                    float dp = (j - 1) / (float)ke * deep / TexM, dq = j / (float)ke * deep / TexM;
                    bk.Face(L(p, yA, tm), L(p, top, tm), L(q, top, tm), L(q, yB, tm), f3,
                            new Vector2(dp, (top - yA) / TexM), new Vector2(dp, 0f), new Vector2(dq, 0f), new Vector2(dq, (top - yB) / TexM));
                    lowest = Mathf.Min(lowest, Mathf.Min(yA, yB));
                    yA = yB;
                }
            }
            Bucket.NoCollide = keepNc;
            // (the bound on round L's G1: the ground mesh's lattice now lying under the walk, sampled every half metre)
            for (float sx = 0.25f; sx < len; sx += 0.5f)
                for (float sy = 0.25f; sy < PadDeepM; sy += 0.5f)
                    if (FdTop(ra + dir * sx + n * sy, top + 0.05f, out _, out bool lat) && lat) FloorDrawnStats.padLatM2 += 0.25;
            FloorDrawnStats.pads += fronts; FloorDrawnStats.padRuns++;
            FloorDrawnStats.padM2 += len * (PadDeepM + PadInM);
            FloorDrawnStats.padMaxFace = System.Math.Max(FloorDrawnStats.padMaxFace, top - lowest - PadSinkM);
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

        /// <summary>The lowest frontage along [a, c] at <paramref name="outM"/> out of the wall, every metre at most;
        /// <paramref name="allDrawn"/>: every read lay on the tile's drawn surface (none fell back to the model).</summary>
        static float FrontLowD(CityMap map, Vector2 a, Vector2 c, Vector2 n, float outM, out bool allDrawn)
        {
            float len = Vector2.Distance(a, c);
            int k = Mathf.Max(2, Mathf.CeilToInt(len));
            float lo = float.PositiveInfinity;
            allDrawn = true;
            for (int j = 0; j <= k; j++)
            {
                lo = Mathf.Min(lo, FrontD(map, Vector2.Lerp(a, c, j / (float)k) + n * outM, out bool dr));
                allDrawn &= dr;
            }
            return lo;
        }

        /// <summary>A plinth's margin where the run's frontage is the drawn surface itself (the review's D7: none wholly under it).</summary>
        const float PlinthDrawnMarginM = 0.03f;

        /// <summary>Does a shop run need its stone plinth: can the ground in front show under its floor? Off the model (PC108,
        /// the switch off, a read outside the tile) as PC108: its lowest 1 m out under the floor + 0.10 m. Off the tile's drawn
        /// surface (round B2 fix, the review's D7): its lowest under the floor + a few cm, 1 m out or at the wall's foot (the
        /// ground may fall toward the wall under the 1 m read: a slit under the glass, never) - a plinth wholly under the
        /// walk or lot is not drawn.</summary>
        static bool PlinthUnderRun(CityMap map, Vector2 a, Vector2 c, Vector2 n, float rf)
        {
            float lo = FrontLowD(map, a, c, n, FrontOutM, out bool allDrawn);
            if (!FloorDrawnOn || !fdTile || !allDrawn) return lo < rf + 0.10f;
            FloorDrawnStats.plinthDrawnRuns++;
            if (lo < rf + PlinthDrawnMarginM) return true;
            float foot = FrontLowD(map, a, c, n, 0.05f, out bool footDrawn);
            if (!footDrawn || foot < rf + PlinthDrawnMarginM) return true;
            FloorDrawnStats.plinthDrawnNone++;
            return false;
        }
    }
}
