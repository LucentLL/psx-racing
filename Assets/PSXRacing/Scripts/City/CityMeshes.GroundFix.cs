using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.City
{
    // ======================================================================
    //  ONE GROUND (city faults 12-07; the owner, PC107 Uptown Loop: "you can
    //  see through the ground to drawn layers underneath...that's wasted
    //  resources and faulting map-making"). BuildGround laid every 8 m
    //  lattice cell of a tile, grass or concrete, under every road, junction
    //  fan, walk, lot corridor and building too, and a lot piece cut under a
    //  fan or a ribbon went back into that lattice: ground drawn under
    //  another surface (held 10 cm or more under it), never seen, drawn.
    //
    //  THE RULE (GroundUnderDrop, once per tile, after every surface is in and
    //  before the ground mesh is made): what the tile itself draws AND
    //  collides over the lattice - every road slot (ribbons, fans, lots,
    //  stalls, corridors, throats), the walks, the median beds, the pavers,
    //  within 5 cm under to 60 cm over the lattice's top - and the outline of
    //  each plain building this tile owns (on the ground: no part, outline,
    //  deck, model, house or replacement) are rasterised at 0.5 m; the
    //  covered mask is shrunk by one sample (0.5 m: no edge of a road or wall
    //  opens a gap) and kept off every raised stretch (its half width + 3 m:
    //  the land under a bridge's end and an approach on fill stay as they
    //  were); a lattice triangle (the Ground or Pavement slot) whose
    //  every sample is in what is left is not drawn. Nothing is cut, so no
    //  triangle is added; wherever the lattice goes, a car stands on the
    //  road's own collider (only collided triangles cover) or inside walls.
    //  PSX_CITY_GROUNDFIX=0: as before; =roads: the roads alone (buildings'
    //  ground kept).
    // ======================================================================
    public static partial class CityMeshes
    {
        // (fix round 12-07: default OFF - G2, the ground seen in gaps, was not down)
        // (round L2 FIX ROUND, 12-08, the review's L2-1: the 0.5 m drop opened slots and cracks its own sample check could not
        // see. The drop now takes a lattice triangle only when its WHOLE plan is covered - GfExactCovered clips it against the
        // covering triangles - and the kerb corners are a sub-switch (PSX_CITY_GROUNDFIX_CORNERS=1). The default is
        // GroundFixPlatformDefault: ON for the PC / editor bake, OFF on a phone, which builds every tile live (the drop's cost
        // there is not measured). PSX_CITY_GROUNDFIX=0 = off, =1 on anywhere, =roads the roads alone.)
        // (round L2 fix round 2, 12-08: DEFAULT OFF on every platform. The tile-frame checks read 0 (GVOID, GVOIDp), but the
        // rendered OLD | ON frames at the review's places show sky-coloured dots along the seams between the walk, the road,
        // the kerb and the grass pieces: 32 pixels at entrance 478, 8 at the strip by lot 2187, 1 at entrance 1474. The seams are
        // closed to a few micrometres in the tile's own frame, and open by a fraction of a millimetre when the GPU moves the tile
        // 3-16 km to its world place in float32 (the city shaders are not camera-relative). OLD shows the lattice's grass
        // through them; with the lattice gone, the sky shows. So the drop waits behind its LAB row (PSX_CITY_GROUNDFIX=1)
        // until those seams are welded or the city draws camera-relative.)
        const bool GroundFixPlatformDefault = false;
        public static bool GroundFixOn = GroundFixEnvOn();
        public static bool GroundFixBuildings = System.Environment.GetEnvironmentVariable("PSX_CITY_GROUNDFIX") != "roads";
        static bool GroundFixEnvOn()
        {
            string e = System.Environment.GetEnvironmentVariable("PSX_CITY_GROUNDFIX");
            return string.IsNullOrEmpty(e) ? GroundFixPlatformDefault : e != "0";
        }
        /// <summary>(round L2 fix round) The drop's exact test (GfExactCovered) after the 0.5 m samples; =0 only to measure the
        /// old rule's holes (PSX_CITY_GROUNDFIX_EXACT=0).</summary>
        public static bool GroundFixExact = System.Environment.GetEnvironmentVariable("PSX_CITY_GROUNDFIX_EXACT") != "0";
        /// <summary>(round L2 fix round) A lot's kerb turns its convex corners (EmitLotCurbCorners): a sub-switch, OFF unless
        /// PSX_CITY_GROUNDFIX_CORNERS=1 - its pieces go in the walk slot, which the line gate reads (MEDIAN), and the
        /// whole-city gate has not been run with them.</summary>
        public static bool GroundCornersOn => GroundFixOn && System.Environment.GetEnvironmentVariable("PSX_CITY_GROUNDFIX_CORNERS") == "1";

        /// <summary>The lattice triangles seen and dropped since the last reset, and the time it took (and the
        /// longest single step of the sliced build: a live tile build's spike).</summary>
        public static class GroundFixStats
        {
            public static long trisIn, trisDropped, ticks, maxStepTicks, steps;
            /// <summary>(round L2 fix round) Lattice triangles the 0.5 m samples would have dropped that the exact test kept
            /// (some of their plan has nothing over it), their plan area, and the tests that gave up (too many pieces).</summary>
            public static long exactKept, exactGaveUp; public static double exactKeptM2;
            public static void Reset() { trisIn = trisDropped = ticks = maxStepTicks = steps = exactKept = exactGaveUp = 0; exactKeptM2 = 0; }
            public static double Ms => ticks * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
            public static double MaxStepMs => maxStepTicks * 1000.0 / System.Diagnostics.Stopwatch.Frequency;
        }

        // ---- NO GRASS BETWEEN THE WALK AND THE LOT (round L2, the owner's shot 2: "you can see through the ground to
        //      drawn layers underneath" - the green sliver at the corridor / walk corner) -------------------------------
        /// <summary>
        /// A lot entrance's way (its corridor from the pavement's edge to the lot, a link between two lots) is paved
        /// across the WALK'S CUT, not only the throat: the ground pieces and verge strips within the way's half width
        /// + the curb cut's taper (LotEntTaperM, 1 m) either side, from the pavement's edge to half a metre past where
        /// the way meets the lot, take the concrete of the apron instead of grass - the grass that showed between the
        /// corridor's asphalt, the walk's back and the apron's concrete. Material only: no vertex moves, no triangle is
        /// added or dropped (the kerbs and the curb cut read ApronAt, untouched). PSX_CITY_GROUNDFIX on and
        /// PSX_CITY_GROUNDFIX_GAPS not "0".
        /// </summary>
        public static bool GroundGapFixOn => GroundFixOn && System.Environment.GetEnvironmentVariable("PSX_CITY_GROUNDFIX_GAPS") != "0";
        /// <summary>(round L2) the way's apron concrete across the walk's cut: OFF unless PSX_CITY_GROUNDFIX_APRON=1 - measured
        /// (Hold 2, 12-08): the entrances' green slivers 1,939.6 -> 1,849.4 m2 only, and it turned grass under the throats'
        /// asphalt strips into concrete there (asphalt over concrete within 2 cm 1,492 -> 1,812 entrances).</summary>
        static readonly bool GroundApronOn = System.Environment.GetEnvironmentVariable("PSX_CITY_GROUNDFIX_APRON") == "1";
        static Dictionary<long, List<Vector2[]>> gfWideByTile;
        static CityMap gfWideFor; static int gfWideN = -1;
        static readonly object gfWideLock = new object();

        /// <summary>Is the plan point within a lot entrance's way widened to the walk's cut (see above)?</summary>
        static bool LotEntWideAt(CityMap map, float x, float z)
        {
            if (!GroundApronOn || !LotEntOn || !LotsOn || lotEntMapFor != map || lotEntWays.Count == 0) return false;
            if (gfWideFor != map || gfWideN != lotEntWays.Count || gfWideByTile == null)
                lock (gfWideLock)
                    if (gfWideFor != map || gfWideN != lotEntWays.Count || gfWideByTile == null)
                    {
                        var by = new Dictionary<long, List<Vector2[]>>();
                        foreach (var w in lotEntWays)
                        {
                            var t = new Vector2(-w.n.y, w.n.x);
                            float hw = w.half + LotEntTaperM;
                            var Q = new[] { w.mouth - t * hw, w.mouth + t * hw, w.mouth + w.n * (w.gap + 0.5f) + t * hw, w.mouth + w.n * (w.gap + 0.5f) - t * hw };
                            float x0 = Mathf.Min(Mathf.Min(Q[0].x, Q[1].x), Mathf.Min(Q[2].x, Q[3].x)), x1 = Mathf.Max(Mathf.Max(Q[0].x, Q[1].x), Mathf.Max(Q[2].x, Q[3].x));
                            float z0 = Mathf.Min(Mathf.Min(Q[0].y, Q[1].y), Mathf.Min(Q[2].y, Q[3].y)), z1 = Mathf.Max(Mathf.Max(Q[0].y, Q[1].y), Mathf.Max(Q[2].y, Q[3].y));
                            for (int tx = Mathf.FloorToInt(x0 / TileSize); tx <= Mathf.FloorToInt(x1 / TileSize); tx++)
                                for (int tz = Mathf.FloorToInt(z0 / TileSize); tz <= Mathf.FloorToInt(z1 / TileSize); tz++)
                                {
                                    long k = LotTileKey(tx, tz);
                                    if (!by.TryGetValue(k, out var l)) by[k] = l = new List<Vector2[]>(4);
                                    l.Add(Q);
                                }
                        }
                        gfWideByTile = by; gfWideFor = map; gfWideN = lotEntWays.Count;
                    }
            if (!gfWideByTile.TryGetValue(LotTileKey(Mathf.FloorToInt(x / TileSize), Mathf.FloorToInt(z / TileSize)), out var list)) return false;
            foreach (var Q in list)
            {
                bool inside = true; float s0 = 0f;
                for (int c = 0; c < 4 && inside; c++)
                {
                    var a = Q[c]; var b = Q[(c + 1) % 4];
                    float s = (b.x - a.x) * (z - a.y) - (b.y - a.y) * (x - a.x);
                    if (c == 0) s0 = s; else if (s * s0 < 0f) inside = false;
                }
                if (inside) return true;
            }
            return false;
        }

        // ---- NO KERBED STRIP BETWEEN TWO LOTS (round L2: the owner's "Parking lots with curbs that block the exit" at the
        //      Plaza Midwood block - lots 2187 and 1876 a 1.5 m strip of grass apart, a kerb facing a kerb across it) -------
        /// <summary>(round L2) the strip rule below: OFF unless PSX_CITY_GROUNDFIX_LOTGAPS=1 (and the ground fix on) - its
        /// paving goes into the road mesh's lot slot, which the line gate reads: on 110 tiles it raised KINK 58 -> 59 (two
        /// pavement-edge turns of 0.80-0.84 deg against the 0.75 deg limit, Lawyers Road and North Tryon Street).</summary>
        public static bool GroundLotGapsOn => GroundFixOn && System.Environment.GetEnvironmentVariable("PSX_CITY_GROUNDFIX_LOTGAPS") == "1";

        /// <summary>A strip of ground narrower than this between two lots' asphalt (or a lot's own across an inlet) is paved
        /// and loses its kerbs.</summary>
        /// (PSX_CITY_GROUNDFIX_LOTGAPM: metres, default 2 - the measured rule; the Plaza Midwood strip between lots 2187 and
        /// 1876 is 2.6 m ring to ring and needs 3, NOT measured)
        static readonly float LotGapM = float.TryParse(System.Environment.GetEnvironmentVariable("PSX_CITY_GROUNDFIX_LOTGAPM"),
            System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float lgm) && lgm > 0f ? lgm : 2.0f;

        /// <summary>Is there a lot's asphalt within <see cref="LotGapM"/> out from a lot's edge at <paramref name="m"/>
        /// (beyond the kerb's own 0.8 m), with no building in between?</summary>
        static bool LotAcrossNarrowGap(CityMap map, Vector2 m, Vector2 outw)
        {
            for (float d = 1.2f; d <= LotGapM + 1e-3f; d += 0.4f)
                if (LotPavementAt(map, m + outw * d) >= 0)
                    return map.FootprintClear(m + outw * (0.5f * d), 0.5f);
            return false;
        }

        /// <summary>For the tools: <see cref="LotAcrossNarrowGap"/>.</summary>
        public static bool LotGapForTools(CityMap map, Vector2 m, Vector2 outw) { EnsureLots(map); return LotAcrossNarrowGap(map, m, outw); }

        /// <summary>Is a ground piece's middle in a strip under 2 m wide between lots' asphalt (on both sides along one of
        /// four directions), clear of buildings? It is then paved with the lots' asphalt.</summary>
        static bool LotGapPaveAt(CityMap map, float x, float z)
        {
            if (!LotsOn || map.lots == null) return false;
            var p = new Vector2(x, z);
            float h = 0.5f * LotGapM;
            for (int k = 0; k < 4; k++)
            {
                float a = k * 0.25f * Mathf.PI;
                var dir = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
                if (LotPavementAt(map, p + dir * h) >= 0 && LotPavementAt(map, p - dir * h) >= 0)
                    return map.FootprintClear(p, 0.6f);
            }
            return false;
        }

        const int GfN = 512;
        const float GfStep = TileSize / GfN;
        const float GfBelowM = 0.05f, GfAboveM = 0.60f;
        /// <summary>The lattice's top at each 0.5 m sample of the tile (NaN: none), and the cover (1 covered, 3 deep).</summary>
        static float[] gfLat;
        static byte[] gfCov;
        /// <summary>A building's triangle drawn over the sample (any height over the lattice).</summary>
        static bool[] gfBld;
        static readonly List<int> gfKeep = new List<int>(4096);

        /// <summary>(round L2, 12-07: the owner's "wasted resources", the review's 119 ms step in Uptown) the drop
        /// of a LIVE tile build (the time-sliced build: a phone, or a PC without a current bake) in steps of at most
        /// this many milliseconds of work each - the same four phases (the lattice, what covers it, the shrink, the
        /// drop) cut into runs of triangles, rows and outlines with the clock read between them; the result is the
        /// same to the triangle (only where the build yields moves). PSX_CITY_GROUNDFIX_STEPMS: the budget.</summary>
        public static float GroundFixStepMs = float.TryParse(System.Environment.GetEnvironmentVariable("PSX_CITY_GROUNDFIX_STEPMS"),
            System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float gfms) && gfms > 0f ? gfms : 4f;

        static long gfStepT0, gfBudgetTicks;
        /// <summary>Has this step used its budget? (Read between runs of work, never inside one.)</summary>
        static bool GfOver() => System.Diagnostics.Stopwatch.GetTimestamp() - gfStepT0 > gfBudgetTicks;
        /// <summary>A step ends: its time to the stats; the next one starts now.</summary>
        static void GfStepEnd()
        {
            long now = System.Diagnostics.Stopwatch.GetTimestamp(), dt = now - gfStepT0;
            GroundFixStats.ticks += dt;
            if (dt > GroundFixStats.maxStepTicks) GroundFixStats.maxStepTicks = dt;
            GroundFixStats.steps++;
            gfStepT0 = now;
        }
        /// <summary>A step starts (after the build's yield: the frame between is not this step's).</summary>
        static void GfStepStart() => gfStepT0 = System.Diagnostics.Stopwatch.GetTimestamp();

        /// <summary>The drop as the time-sliced build's steps (CityWorld's few milliseconds a frame).</summary>
        static IEnumerable<int> GroundUnderDropSteps(CityMap map, TileMeshes tm, int tx, int tz)
        {
            gfBudgetTicks = (long)(GroundFixStepMs * 0.001 * System.Diagnostics.Stopwatch.Frequency);
            gfStepT0 = System.Diagnostics.Stopwatch.GetTimestamp();
            var g = buckets[(int)Slot.Ground]; var pv = buckets[(int)Slot.Pavement];
            if (g.t.Count + pv.t.Count == 0) { GfStepEnd(); yield break; }
            // 1. the lattice's top
            if (gfLat == null) { gfLat = new float[GfN * GfN]; gfCov = new byte[GfN * GfN]; gfBld = new bool[GfN * GfN]; }
            for (int i = 0; i < gfLat.Length; i++) gfLat[i] = float.NaN;
            System.Array.Clear(gfCov, 0, gfCov.Length);
            GfCoverReset(map, tm.origin);
            gfBaseG = Mathf.Min(groundBaseV[0], g.v.Count); gfBaseP = Mathf.Min(groundBaseV[1], pv.v.Count);
            gfK = 0; while (!GfRasterRun(g, 0, gfBaseG, true)) { GfStepEnd(); yield return 0; GfStepStart(); }
            gfK = 0; while (!GfRasterRun(pv, 0, gfBaseP, true)) { GfStepEnd(); yield return 0; GfStepStart(); }
            // 2. what covers it
            gfK = 0; while (!GfRasterRun(g, 3, gfBaseG, false)) { GfStepEnd(); yield return 0; GfStepStart(); }
            gfK = 0; while (!GfRasterRun(pv, 3, gfBaseP, false)) { GfStepEnd(); yield return 0; GfStepStart(); }
            foreach (var s in RoadAndStructureSlots)
            {
                if (s == Slot.Concrete) continue;
                gfK = 0; while (!GfRasterRun(buckets[(int)s], 1, int.MaxValue, true)) { GfStepEnd(); yield return 0; GfStepStart(); }
            }
            foreach (var s in new[] { Slot.Sidewalk, Slot.MedianBed, Slot.WalkPaver })
            {
                gfK = 0; while (!GfRasterRun(buckets[(int)s], 1, int.MaxValue, true)) { GfStepEnd(); yield return 0; GfStepStart(); }
            }
            if (GroundFixBuildings)
            {
                System.Array.Clear(gfBld, 0, gfBld.Length);
                foreach (var s in BuildingSlots) { gfK = 0; while (!GfRasterRun(buckets[(int)s], 2, int.MaxValue, true)) { GfStepEnd(); yield return 0; GfStepStart(); } }
                var list = map.FootprintsInTile(tx, tz);
                if (list != null)
                {
                    gfK = 0; gfRow = -1;
                    while (!GfFootprintsRun(map, tm, list)) { GfStepEnd(); yield return 0; GfStepStart(); }
                }
            }
            gfSegList.Clear();
            {
                var o0 = tm.origin;
                gfSegs.Clear();
                map.EdgeSegsInRect(new Vector2(o0.x - 40f, o0.z - 40f), new Vector2(o0.x + TileSize + 40f, o0.z + TileSize + 40f), gfSegs);
                gfSegList.AddRange(gfSegs);
                gfSegList.Sort();
            }
            gfK = 0; while (!GfKeepNearDecksRun(map, tm)) { GfStepEnd(); yield return 0; GfStepStart(); }
            // 3. deep: covered, and every neighbour covered
            gfK = 1; while (!GfDeepRun()) { GfStepEnd(); yield return 0; GfStepStart(); }
            // 4. the lattice triangles wholly over deep samples are not drawn
            gfK = 0; gfKeep.Clear(); gfDropped = 0; while (!GfDropRun(g, gfBaseG)) { GfStepEnd(); yield return 0; GfStepStart(); }
            gfK = 0; gfKeep.Clear(); gfDropped = 0; while (!GfDropRun(pv, gfBaseP)) { GfStepEnd(); yield return 0; GfStepStart(); }
            GfStepEnd();
        }
        static int gfK, gfRow, gfDropped;

        /// <summary>Raster the bucket's triangles from gfK on until the step's budget is spent: false (and gfK
        /// where it stopped) when it was, true when the bucket is done.</summary>
        static bool GfRasterRun(Bucket bk, int mode, int baseV, bool lattice)
        {
            var v = bk.v; var tl = bk.t;
            for (; gfK + 2 < tl.Count; gfK += 3)
            {
                if (gfK > 0 && GfOver()) return false;   // (every triangle: a warehouse roof is tens of thousands of samples)
                int a = tl[gfK], b = tl[gfK + 1], c = tl[gfK + 2];
                bool isLat = a < baseV && b < baseV && c < baseV;
                if (isLat != lattice) continue;
                GfTri(v[a], v[b], v[c], mode);
            }
            return true;
        }

        /// <summary>GfFootprints in runs: an outline's rows from gfRow, outlines from gfK.</summary>
        static bool GfFootprintsRun(CityMap map, TileMeshes tm, List<int> list)
        {
            var o = tm.origin;
            for (; gfK < list.Count; gfK++, gfRow = -1)
            {
                var f = map.footprints[list[gfK]];
                if (f.pts == null || f.pts.Length < 3 || f.hidden || f.part || f.replaced || f.propKind != 0 || f.landmark != 0 ||
                    f.minH > 0.01f || f.h < 2.5f || f.GroundHouse || f.gable) continue;
                if (CityDecks.ForFootprint(list[gfK]) != null) continue;
                float x0 = float.MaxValue, z0 = float.MaxValue, x1 = float.MinValue, z1 = float.MinValue;
                foreach (var p in f.pts) { x0 = Mathf.Min(x0, p.x); x1 = Mathf.Max(x1, p.x); z0 = Mathf.Min(z0, p.y); z1 = Mathf.Max(z1, p.y); }
                int i0 = Mathf.Max(0, Mathf.CeilToInt((x0 - o.x) / GfStep - 0.5f)), i1 = Mathf.Min(GfN - 1, Mathf.FloorToInt((x1 - o.x) / GfStep - 0.5f));
                int j0 = Mathf.Max(0, Mathf.CeilToInt((z0 - o.z) / GfStep - 0.5f)), j1 = Mathf.Min(GfN - 1, Mathf.FloorToInt((z1 - o.z) / GfStep - 0.5f));
                if (gfRow < j0) { gfRow = j0; gfFoot.Add(list[gfK]); }   // (the exact test's outlines: once, at the outline's first row)
                for (; gfRow <= j1; gfRow++)
                {
                    if (((gfRow - j0) & 1) == 1 && GfOver()) return false;
                    for (int i = i0; i <= i1; i++)
                    {
                        int k = gfRow * GfN + i;
                        if (float.IsNaN(gfLat[k]) || !gfBld[k]) continue;
                        if (InRing(f.pts, new Vector2(o.x + (i + 0.5f) * GfStep, o.z + (gfRow + 0.5f) * GfStep))) gfCov[k] = 1;
                    }
                }
                if (GfOver()) { gfK++; gfRow = -1; return gfK >= list.Count; }
            }
            return true;
        }

        static readonly List<int> gfSegList = new List<int>(256);
        /// <summary>GfKeepNearDecks in runs of road segments from gfK (the same segments, the same discs).</summary>
        static bool GfKeepNearDecksRun(CityMap map, TileMeshes tm)
        {
            var o = tm.origin;
            for (; gfK < gfSegList.Count; gfK++)
            {
                if (gfK > 0 && GfOver()) return false;
                int packed = gfSegList[gfK];
                var e = map.edges[packed >> 12]; int si = packed & 0xFFF;
                if (si + 1 >= e.pts.Length) continue;
                float s0 = e.s[si], s1 = e.s[si + 1];
                float r = e.HalfMax + 3f;
                int n = Mathf.Max(1, Mathf.CeilToInt((s1 - s0) / 2f));
                for (int k = 0; k <= n; k++)
                {
                    float s = s0 + (s1 - s0) * k / n;
                    if (!e.bridge && !e.ElevatedAt(s)) continue;
                    var p = e.PointAt(s);
                    int i0 = Mathf.Max(0, Mathf.FloorToInt((p.x - r - o.x) / GfStep)), i1 = Mathf.Min(GfN - 1, Mathf.CeilToInt((p.x + r - o.x) / GfStep));
                    int j0 = Mathf.Max(0, Mathf.FloorToInt((p.y - r - o.z) / GfStep)), j1 = Mathf.Min(GfN - 1, Mathf.CeilToInt((p.y + r - o.z) / GfStep));
                    for (int j = j0; j <= j1; j++)
                        for (int i = i0; i <= i1; i++)
                        {
                            float dx = o.x + (i + 0.5f) * GfStep - p.x, dz = o.z + (j + 0.5f) * GfStep - p.y;
                            if (dx * dx + dz * dz <= r * r) gfCov[j * GfN + i] = 0;
                        }
                }
            }
            return true;
        }

        /// <summary>The shrink (phase 3) in runs of rows from gfK.</summary>
        static bool GfDeepRun()
        {
            for (; gfK < GfN - 1; gfK++)
            {
                if ((gfK & 7) == 0 && GfOver()) return false;
                int j = gfK;
                for (int i = 1; i < GfN - 1; i++)
                {
                    int k = j * GfN + i;
                    if (gfCov[k] == 0) continue;
                    if (gfCov[k - 1] != 0 && gfCov[k + 1] != 0 && gfCov[k - GfN] != 0 && gfCov[k + GfN] != 0 &&
                        gfCov[k - GfN - 1] != 0 && gfCov[k - GfN + 1] != 0 && gfCov[k + GfN - 1] != 0 && gfCov[k + GfN + 1] != 0)
                        gfCov[k] |= 2;
                }
            }
            return true;
        }

        /// <summary>GfDrop in runs of triangles from gfK (the kept list grows; the bucket's list is replaced at the end).</summary>
        static bool GfDropRun(Bucket bk, int baseV)
        {
            var v = bk.v; var tl = bk.t;
            for (; gfK + 2 < tl.Count; gfK += 3)
            {
                if (gfK > 0 && GfOver()) return false;   // (every triangle: a warehouse roof is tens of thousands of samples)
                bool isLat = tl[gfK] < baseV && tl[gfK + 1] < baseV && tl[gfK + 2] < baseV;
                Vector3 a = v[tl[gfK]], b = v[tl[gfK + 1]], c = v[tl[gfK + 2]];
                if (isLat && GfDeepUnder(a, b, c)) { gfDropped++; continue; }
                gfKeep.Add(tl[gfK]); gfKeep.Add(tl[gfK + 1]); gfKeep.Add(tl[gfK + 2]);
            }
            GroundFixStats.trisIn += tl.Count / 3;
            if (gfDropped > 0) { GroundFixStats.trisDropped += gfDropped; tl.Clear(); tl.AddRange(gfKeep); }
            return true;
        }
        static int gfPhase;

        static void GroundUnderDrop(CityMap map, TileMeshes tm, int tx, int tz) { for (int p = 0; p < 4; p++) GroundUnderDrop(map, tm, tx, tz, p); }

        static void GroundUnderDrop(CityMap map, TileMeshes tm, int tx, int tz, int phase)
        {
            long t0 = System.Diagnostics.Stopwatch.GetTimestamp();
            try { GfPhase(map, tm, tx, tz, phase); }
            finally
            {
                long dt = System.Diagnostics.Stopwatch.GetTimestamp() - t0;
                GroundFixStats.ticks += dt;
                if (dt > GroundFixStats.maxStepTicks) GroundFixStats.maxStepTicks = dt;
            }
        }

        static int gfBaseG, gfBaseP;
        static bool gfSkip;

        static void GfPhase(CityMap map, TileMeshes tm, int tx, int tz, int phase)
        {
            var g = buckets[(int)Slot.Ground]; var pv = buckets[(int)Slot.Pavement];
            if (phase == 0) gfSkip = g.t.Count + pv.t.Count == 0;
            if (gfSkip) return;
            if (phase == 0)
            {
                if (gfLat == null) { gfLat = new float[GfN * GfN]; gfCov = new byte[GfN * GfN]; gfBld = new bool[GfN * GfN]; }
                for (int i = 0; i < gfLat.Length; i++) gfLat[i] = float.NaN;
                System.Array.Clear(gfCov, 0, gfCov.Length);
                GfCoverReset(map, tm.origin);
                // 1. the lattice's top: the triangles BuildGround made (every corner among the vertices it laid; a
                //    verge, a closing piece or an island top laid later is a surface over it, not the lattice)
                gfBaseG = Mathf.Min(groundBaseV[0], g.v.Count); gfBaseP = Mathf.Min(groundBaseV[1], pv.v.Count);
                GfRaster(g, 0, gfBaseG, true); GfRaster(pv, 0, gfBaseP, true);
                return;
            }
            if (phase == 1)
            {
                // 2. what covers it: the roads' slots (collided), the walks, beds and pavers, and the verges
                GfRaster(g, 3, gfBaseG, false); GfRaster(pv, 3, gfBaseP, false);
                foreach (var s in RoadAndStructureSlots) if (s != Slot.Concrete) GfRaster(buckets[(int)s], 1);
                GfRaster(buckets[(int)Slot.Sidewalk], 1);
                GfRaster(buckets[(int)Slot.MedianBed], 1);
                GfRaster(buckets[(int)Slot.WalkPaver], 1);
                if (GroundFixBuildings)
                {
                    // a plain building's outline covers only where the building is DRAWN over it (a wall cut back
                    // off the walk, a setback, a building not drawn at all: the lattice stays)
                    System.Array.Clear(gfBld, 0, gfBld.Length);
                    foreach (var s in BuildingSlots) GfRaster(buckets[(int)s], 2);
                    GfFootprints(map, tm, tx, tz);
                }
                GfKeepNearDecks(map, tm);
                return;
            }
            if (phase == 2)
            {
                // 3. deep: covered, and every neighbour covered (samples on the tile's rim never are)
                for (int j = 1; j < GfN - 1; j++)
                    for (int i = 1; i < GfN - 1; i++)
                    {
                        int k = j * GfN + i;
                        if (gfCov[k] == 0) continue;
                        if (gfCov[k - 1] != 0 && gfCov[k + 1] != 0 && gfCov[k - GfN] != 0 && gfCov[k + GfN] != 0 &&
                            gfCov[k - GfN - 1] != 0 && gfCov[k - GfN + 1] != 0 && gfCov[k + GfN - 1] != 0 && gfCov[k + GfN + 1] != 0)
                            gfCov[k] |= 2;
                    }
                return;
            }
            // 4. the lattice triangles wholly over deep samples are not drawn
            GfDrop(g, gfBaseG); GfDrop(pv, gfBaseP);
        }

        static void GfRaster(Bucket bk, int mode) => GfRaster(bk, mode, int.MaxValue, true);

        /// <summary>The bucket's collided triangles: <paramref name="lattice"/> those whose every corner is
        /// under <paramref name="baseV"/> (the lattice's own), else the rest.</summary>
        static void GfRaster(Bucket bk, int mode, int baseV, bool lattice)
        {
            var v = bk.v; var tl = bk.t;
            for (int k = 0; k + 2 < tl.Count; k += 3)
            {
                int a = tl[k], b = tl[k + 1], c = tl[k + 2];
                bool isLat = a < baseV && b < baseV && c < baseV;
                if (isLat != lattice) continue;
                GfTri(v[a], v[b], v[c], mode);
            }
        }

        /// <summary>The samples ((i + 0.5) x 0.5 m, tile frame) inside a triangle's plan:
        /// mode 0 the lattice's top there, mode 1 covered where the triangle lies
        /// 5 cm under to 60 cm over that top.</summary>
        static void GfTri(Vector3 a, Vector3 b, Vector3 c, int mode)
        {
            // (round L2 fix round) the covering triangle itself, for the exact test (a building's: any height over the lattice)
            if (mode == 1 || mode == 3) GfAddCover(a, b, c, mode == 3 ? -0.0005f : -GfBelowM, GfAboveM);
            else if (mode == 2) GfAddCover(a, b, c, -GfBelowM, float.MaxValue, true);
            float minx = Mathf.Min(a.x, Mathf.Min(b.x, c.x)), maxx = Mathf.Max(a.x, Mathf.Max(b.x, c.x));
            float minz = Mathf.Min(a.z, Mathf.Min(b.z, c.z)), maxz = Mathf.Max(a.z, Mathf.Max(b.z, c.z));
            int i0 = Mathf.Max(0, Mathf.CeilToInt(minx / GfStep - 0.5f)), i1 = Mathf.Min(GfN - 1, Mathf.FloorToInt(maxx / GfStep - 0.5f));
            int j0 = Mathf.Max(0, Mathf.CeilToInt(minz / GfStep - 0.5f)), j1 = Mathf.Min(GfN - 1, Mathf.FloorToInt(maxz / GfStep - 0.5f));
            if (i0 > i1 || j0 > j1) return;
            float d = (b.z - c.z) * (a.x - c.x) + (c.x - b.x) * (a.z - c.z);
            if (Mathf.Abs(d) < 1e-7f) return;
            float inv = 1f / d;
            for (int j = j0; j <= j1; j++)
            {
                float pz = (j + 0.5f) * GfStep;
                for (int i = i0; i <= i1; i++)
                {
                    float px = (i + 0.5f) * GfStep;
                    float w0 = ((b.z - c.z) * (px - c.x) + (c.x - b.x) * (pz - c.z)) * inv;
                    if (w0 < -1e-5f) continue;
                    float w1 = ((c.z - a.z) * (px - c.x) + (a.x - c.x) * (pz - c.z)) * inv;
                    if (w1 < -1e-5f) continue;
                    float w2 = 1f - w0 - w1;
                    if (w2 < -1e-5f) continue;
                    float y = w0 * a.y + w1 * b.y + w2 * c.y;
                    int k = j * GfN + i;
                    if (mode == 0) { float l = gfLat[k]; if (float.IsNaN(l) || y > l) gfLat[k] = y; }
                    else if (mode == 1 || mode == 3)
                    {
                        // (mode 3, a verge or another ground piece over the lattice: at its level or over it, so the
                        // ground seen does not drop where the lattice goes - half a millimetre for the float)
                        float l = gfLat[k];
                        if (!float.IsNaN(l) && y >= l - (mode == 3 ? 0.0005f : GfBelowM) && y <= l + GfAboveM) gfCov[k] = 1;
                    }
                    else
                    {
                        float l = gfLat[k];
                        if (!float.IsNaN(l) && y >= l - GfBelowM) gfBld[k] = true;
                    }
                }
            }
        }

        static readonly HashSet<int> gfSegs = new HashSet<int>();
        /// <summary>Near a deck (a raised stretch of any road, its half width + 3 m round) the lattice stays as it
        /// was: the land under a bridge's end, an approach on fill, and the drive audit's FALL HOLES rule (a road
        /// surface with nothing under it near a structure is a hole) all read it there.</summary>
        static void GfKeepNearDecks(CityMap map, TileMeshes tm)
        {
            var o = tm.origin;
            gfSegs.Clear();
            map.EdgeSegsInRect(new Vector2(o.x - 40f, o.z - 40f), new Vector2(o.x + TileSize + 40f, o.z + TileSize + 40f), gfSegs);
            foreach (int packed in gfSegs)
            {
                var e = map.edges[packed >> 12]; int si = packed & 0xFFF;
                if (si + 1 >= e.pts.Length) continue;
                float s0 = e.s[si], s1 = e.s[si + 1];
                float r = e.HalfMax + 3f;
                int n = Mathf.Max(1, Mathf.CeilToInt((s1 - s0) / 2f));
                for (int k = 0; k <= n; k++)
                {
                    float s = s0 + (s1 - s0) * k / n;
                    if (!e.bridge && !e.ElevatedAt(s)) continue;
                    var p = e.PointAt(s);
                    int i0 = Mathf.Max(0, Mathf.FloorToInt((p.x - r - o.x) / GfStep)), i1 = Mathf.Min(GfN - 1, Mathf.CeilToInt((p.x + r - o.x) / GfStep));
                    int j0 = Mathf.Max(0, Mathf.FloorToInt((p.y - r - o.z) / GfStep)), j1 = Mathf.Min(GfN - 1, Mathf.CeilToInt((p.y + r - o.z) / GfStep));
                    for (int j = j0; j <= j1; j++)
                        for (int i = i0; i <= i1; i++)
                        {
                            float dx = o.x + (i + 0.5f) * GfStep - p.x, dz = o.z + (j + 0.5f) * GfStep - p.y;
                            if (dx * dx + dz * dz <= r * r) gfCov[j * GfN + i] = 0;
                        }
                }
            }
        }

        /// <summary>The plain buildings this tile owns (by centre, as BuildFootprints): their outlines cover.</summary>
        static void GfFootprints(CityMap map, TileMeshes tm, int tx, int tz)
        {
            var list = map.FootprintsInTile(tx, tz);
            if (list == null) return;
            var o = tm.origin;
            foreach (int fi in list)
            {
                var f = map.footprints[fi];
                if (f.pts == null || f.pts.Length < 3 || f.hidden || f.part || f.replaced || f.propKind != 0 || f.landmark != 0 ||
                    f.minH > 0.01f || f.h < 2.5f || f.GroundHouse || f.gable) continue;
                if (CityDecks.ForFootprint(fi) != null) continue;   // a parking deck stands open on its columns
                gfFoot.Add(fi);   // (the exact test's outlines)
                float x0 = float.MaxValue, z0 = float.MaxValue, x1 = float.MinValue, z1 = float.MinValue;
                foreach (var p in f.pts) { x0 = Mathf.Min(x0, p.x); x1 = Mathf.Max(x1, p.x); z0 = Mathf.Min(z0, p.y); z1 = Mathf.Max(z1, p.y); }
                int i0 = Mathf.Max(0, Mathf.CeilToInt((x0 - o.x) / GfStep - 0.5f)), i1 = Mathf.Min(GfN - 1, Mathf.FloorToInt((x1 - o.x) / GfStep - 0.5f));
                int j0 = Mathf.Max(0, Mathf.CeilToInt((z0 - o.z) / GfStep - 0.5f)), j1 = Mathf.Min(GfN - 1, Mathf.FloorToInt((z1 - o.z) / GfStep - 0.5f));
                for (int j = j0; j <= j1; j++)
                    for (int i = i0; i <= i1; i++)
                    {
                        int k = j * GfN + i;
                        if (float.IsNaN(gfLat[k]) || !gfBld[k]) continue;
                        if (InRing(f.pts, new Vector2(o.x + (i + 0.5f) * GfStep, o.z + (j + 0.5f) * GfStep))) gfCov[k] = 1;
                    }
            }
        }

        static void GfDrop(Bucket bk, int baseV)
        {
            var v = bk.v; var tl = bk.t;
            gfKeep.Clear();
            int dropped = 0;
            for (int k = 0; k + 2 < tl.Count; k += 3)
            {
                bool isLat = tl[k] < baseV && tl[k + 1] < baseV && tl[k + 2] < baseV;
                Vector3 a = v[tl[k]], b = v[tl[k + 1]], c = v[tl[k + 2]];
                if (isLat && GfDeepUnder(a, b, c)) { dropped++; continue; }
                gfKeep.Add(tl[k]); gfKeep.Add(tl[k + 1]); gfKeep.Add(tl[k + 2]);
            }
            GroundFixStats.trisIn += tl.Count / 3;
            if (dropped == 0) return;
            GroundFixStats.trisDropped += dropped;
            tl.Clear(); tl.AddRange(gfKeep);
        }

        /// <summary>May the lattice triangle go? Its 0.5 m samples are a FILTER only (every sample inside it, or for a sliver
        /// with none the samples nearest its corners and middle, deep under a cover); the decision is the exact test
        /// (round L2 fix round, the review's L2-1): the triangle's WHOLE plan covered (GfExactCovered).</summary>
        static bool GfDeepUnder(Vector3 a, Vector3 b, Vector3 c)
        {
            if (!GfDeepSamples(a, b, c)) return false;
            if (!GroundFixExact) return true;
            if (GfExactCovered(a, b, c)) return true;
            GroundFixStats.exactKept++;
            GroundFixStats.exactKeptM2 += 0.5 * System.Math.Abs((double)(b.x - a.x) * (c.z - a.z) - (double)(b.z - a.z) * (c.x - a.x));
            return false;
        }

        // ---- THE EXACT TEST (round L2 fix round; the review's L2-1: the 0.5 m samples dropped lattice triangles whose few
        //      samples were covered even where the rest of the triangle had nothing over it - a 1.17 m x 7 cm slot 5.5 m into
        //      lot 2122's way, 3-5 mm cracks along the curb-cut seams at entrances 152, 2738 and 478) ------------------------
        // The covering triangles phase 2 rasterised (the road slots, the walks, beds and pavers, the ground pieces over the
        // lattice), each with its height window over the lattice, in 4 m cells of the tile; the plain buildings' outlines.
        // A lattice triangle goes only when what is left of its plan after taking away every cover that lies within its
        // window over it (convex pieces, cut exactly in double precision) is nothing but the arithmetic's dust (no piece 1 um thick),
        // or lies wholly inside a plain building's outline with the building drawn over it. A cover only partly in its window
        // takes nothing away (the triangle stays: conservative); so does a test that runs out of pieces.
        const int GfCN = 64;
        const float GfCStep = TileSize / GfCN;
        static readonly List<Vector3> gfCv = new List<Vector3>(1 << 16);
        static readonly List<Vector2> gfCw = new List<Vector2>(1 << 14);
        static List<int>[] gfCell;
        static int[] gfCStamp = new int[1 << 14];
        static int gfCStampNo;
        static readonly List<int> gfFoot = new List<int>(64);
        static Vector3 gfOrigin;
        static CityMap gfMapNow;

        /// <summary>The cover is a building's drawn triangle (taken only for what is left inside a plain building's outline).</summary>
        static readonly List<bool> gfCb = new List<bool>(1 << 14);

        static void GfCoverReset(CityMap map, Vector3 origin)
        {
            gfCv.Clear(); gfCw.Clear(); gfCb.Clear(); gfFoot.Clear(); gfOrigin = origin; gfMapNow = map;
            if (gfCell == null) { gfCell = new List<int>[GfCN * GfCN]; for (int i = 0; i < gfCell.Length; i++) gfCell[i] = new List<int>(8); }
            else for (int i = 0; i < gfCell.Length; i++) gfCell[i].Clear();
            if (gfCellB == null) { gfCellB = new List<int>[GfCN * GfCN]; for (int i = 0; i < gfCellB.Length; i++) gfCellB[i] = new List<int>(8); }
            else for (int i = 0; i < gfCellB.Length; i++) gfCellB[i].Clear();
        }
        /// <summary>The buildings' covers in their own 4 m cells (the roads' pass never walks them).</summary>
        static List<int>[] gfCellB;

        static void GfAddCover(Vector3 a, Vector3 b, Vector3 c, float lo, float hi, bool building = false)
        {
            if (gfCell == null) return;
            float d = (b.x - a.x) * (c.z - a.z) - (b.z - a.z) * (c.x - a.x);
            if (Mathf.Abs(d) < 1e-6f) return;   // a face standing up covers nothing in plan
            float minx = Mathf.Min(a.x, Mathf.Min(b.x, c.x)), maxx = Mathf.Max(a.x, Mathf.Max(b.x, c.x));
            float minz = Mathf.Min(a.z, Mathf.Min(b.z, c.z)), maxz = Mathf.Max(a.z, Mathf.Max(b.z, c.z));
            if (maxx < 0f || maxz < 0f || minx > TileSize || minz > TileSize) return;
            int id = gfCw.Count;
            gfCv.Add(a); gfCv.Add(b); gfCv.Add(c); gfCw.Add(new Vector2(lo, hi)); gfCb.Add(building);
            int i0 = Mathf.Clamp(Mathf.FloorToInt(minx / GfCStep), 0, GfCN - 1), i1 = Mathf.Clamp(Mathf.FloorToInt(maxx / GfCStep), 0, GfCN - 1);
            int j0 = Mathf.Clamp(Mathf.FloorToInt(minz / GfCStep), 0, GfCN - 1), j1 = Mathf.Clamp(Mathf.FloorToInt(maxz / GfCStep), 0, GfCN - 1);
            var grid = building ? gfCellB : gfCell;
            for (int j = j0; j <= j1; j++) for (int i = i0; i <= i1; i++) grid[j * GfCN + i].Add(id);
        }

        const int GfMaxPieces = 48, GfMaxVerts = 48;
        // (round L2 fix round 2, 12-08: 0.1 mm let hairline seams through - the road / walk / throat seams the drop's own
        // GVOID check found 0.5-5 mm long along its 2 cm lines where they cross at a shallow angle, 0.06-0.2 mm across, 937
        // of its 2 cm points with nothing under them on 480 tiles. A seam between two drawn meshes is real at a float's
        // step: 1.5-15 um in a tile's frame. The double clipping's own noise is about 1e-13 m. So a piece 1 um thick or more
        // keeps the lattice under it: only the arithmetic's dust is dropped.)
        const double GfThinM = 1e-6;   // a piece thinner than 1 um is the double clipping's dust (2 x area / perimeter)
        const double GfDustM2 = 1e-11; // ... or smaller than 1e-11 m2 (a 2 um x 5 um crumb)
        static readonly double[][] gfPx = GfPool(), gfPz = GfPool(), gfQx = GfPool(), gfQz = GfPool();
        static readonly int[] gfPn = new int[GfMaxPieces], gfQn = new int[GfMaxPieces];
        static readonly double[] gfAx = new double[GfMaxVerts], gfAz = new double[GfMaxVerts], gfBx = new double[GfMaxVerts], gfBz = new double[GfMaxVerts];
        static readonly double[] gfCx = new double[GfMaxVerts], gfCz = new double[GfMaxVerts];
        static double[][] GfPool() { var p = new double[GfMaxPieces][]; for (int i = 0; i < p.Length; i++) p[i] = new double[GfMaxVerts]; return p; }

        /// <summary>The part of the convex polygon (sx, sz, n) on the inside (or outside) of the line p -> q of a triangle
        /// whose turn is <paramref name="s"/> (+1 / -1); -1 when it would need more corners than the pool holds.</summary>
        static int GfClipHalf(double[] sx, double[] sz, int n, double px, double pz, double qx, double qz, double s, bool inside, double[] dx, double[] dz)
        {
            int m = 0;
            double ex = qx - px, ez = qz - pz;
            for (int i = 0; i < n; i++)
            {
                int k = i + 1 == n ? 0 : i + 1;
                double fu = s * (ex * (sz[i] - pz) - ez * (sx[i] - px));
                double fw = s * (ex * (sz[k] - pz) - ez * (sx[k] - px));
                if (!inside) { fu = -fu; fw = -fw; }
                bool iu = fu >= 0.0, iw = fw >= 0.0;
                if (iu)
                {
                    if (m >= GfMaxVerts) return -1;
                    dx[m] = sx[i]; dz[m] = sz[i]; m++;
                }
                if (iu != iw)
                {
                    double t = fu / (fu - fw);
                    double nx = sx[i] + (sx[k] - sx[i]) * t, nz = sz[i] + (sz[k] - sz[i]) * t;
                    if (m > 0 && System.Math.Abs(dx[m - 1] - nx) < 1e-9 && System.Math.Abs(dz[m - 1] - nz) < 1e-9) continue;
                    if (m >= GfMaxVerts) return -1;
                    dx[m] = nx; dz[m] = nz; m++;
                }
            }
            return m;
        }

        /// <summary>Is the polygon more than float dust (area, and 2 x area / perimeter at least <see cref="GfThinM"/>)?</summary>
        static bool GfSolid(double[] x, double[] z, int n)
        {
            if (n < 3) return false;
            double a2 = 0.0, per = 0.0;
            for (int i = 0; i < n; i++)
            {
                int k = i + 1 == n ? 0 : i + 1;
                a2 += x[i] * z[k] - x[k] * z[i];
                double ex = x[k] - x[i], ez = z[k] - z[i];
                per += System.Math.Sqrt(ex * ex + ez * ez);
            }
            double area = 0.5 * System.Math.Abs(a2);
            return area > GfDustM2 && per > 0.0 && 2.0 * area / per >= GfThinM;
        }

        /// <summary>The height of the plane through a, b, c at (x, z) (the plan triangle must not be flat).</summary>
        static double GfPlaneY(Vector3 a, Vector3 b, Vector3 c, double x, double z)
        {
            double d = ((double)b.z - c.z) * ((double)a.x - c.x) + ((double)c.x - b.x) * ((double)a.z - c.z);
            double w0 = (((double)b.z - c.z) * (x - c.x) + ((double)c.x - b.x) * (z - c.z)) / d;
            double w1 = (((double)c.z - a.z) * (x - c.x) + ((double)a.x - c.x) * (z - c.z)) / d;
            return w0 * a.y + w1 * b.y + (1.0 - w0 - w1) * c.y;
        }

        static bool GfExactCovered(Vector3 a, Vector3 b, Vector3 c)
        {
            if (gfCell == null) return false;
            double dT = ((double)b.z - c.z) * ((double)a.x - c.x) + ((double)c.x - b.x) * ((double)a.z - c.z);
            if (System.Math.Abs(dT) < 1e-12) return true;   // flat in plan: it covers nothing, its going opens nothing
            int np = 1;
            gfPx[0][0] = a.x; gfPz[0][0] = a.z; gfPx[0][1] = b.x; gfPz[0][1] = b.z; gfPx[0][2] = c.x; gfPz[0][2] = c.z; gfPn[0] = 3;
            float minx = Mathf.Min(a.x, Mathf.Min(b.x, c.x)), maxx = Mathf.Max(a.x, Mathf.Max(b.x, c.x));
            float minz = Mathf.Min(a.z, Mathf.Min(b.z, c.z)), maxz = Mathf.Max(a.z, Mathf.Max(b.z, c.z));
            np = GfSubtract(a, b, c, np, false, minx, maxx, minz, maxz);
            if (np < 0) { GroundFixStats.exactGaveUp++; return false; }
            if (np == 0) return true;
            // what is left: wholly inside a plain building's outline, and covered there by the building's own drawn
            // triangles (any height over the lattice), cut exactly as above
            if (!GroundFixBuildings || gfFoot.Count == 0 || gfMapNow == null) return false;
            for (int p = 0; p < np; p++)
                if (!GfPieceInOutline(gfPx[p], gfPz[p], gfPn[p])) return false;
            np = GfSubtract(a, b, c, np, true, minx, maxx, minz, maxz);
            if (np < 0) { GroundFixStats.exactGaveUp++; return false; }
            return np == 0;
        }

        /// <summary>The pieces (gfPx / gfPz / gfPn, <paramref name="np"/> of them) less every cover of the kind
        /// (<paramref name="building"/>) over the triangle's box that lies in its height window over the lattice triangle
        /// a, b, c; the pieces left (-1: more pieces or corners than the pool holds).</summary>
        static int GfSubtract(Vector3 a, Vector3 b, Vector3 c, int np, bool building, float minx, float maxx, float minz, float maxz)
        {
            int i0 = Mathf.Clamp(Mathf.FloorToInt(minx / GfCStep), 0, GfCN - 1), i1 = Mathf.Clamp(Mathf.FloorToInt(maxx / GfCStep), 0, GfCN - 1);
            int j0 = Mathf.Clamp(Mathf.FloorToInt(minz / GfCStep), 0, GfCN - 1), j1 = Mathf.Clamp(Mathf.FloorToInt(maxz / GfCStep), 0, GfCN - 1);
            if (gfCStamp.Length < gfCw.Count) gfCStamp = new int[Mathf.NextPowerOfTwo(gfCw.Count + 1)];
            if (++gfCStampNo == int.MaxValue) { System.Array.Clear(gfCStamp, 0, gfCStamp.Length); gfCStampNo = 1; }
            for (int j = j0; j <= j1 && np > 0; j++)
                for (int i = i0; i <= i1 && np > 0; i++)
                {
                    var cell = (building ? gfCellB : gfCell)[j * GfCN + i];
                    for (int q = 0; q < cell.Count && np > 0; q++)
                    {
                        int id = cell[q];
                        if (gfCStamp[id] == gfCStampNo) continue;
                        gfCStamp[id] = gfCStampNo;
                        if (gfCb[id] != building) continue;
                        Vector3 A = gfCv[3 * id], B = gfCv[3 * id + 1], C = gfCv[3 * id + 2];
                        if (Mathf.Max(A.x, Mathf.Max(B.x, C.x)) < minx || Mathf.Min(A.x, Mathf.Min(B.x, C.x)) > maxx ||
                            Mathf.Max(A.z, Mathf.Max(B.z, C.z)) < minz || Mathf.Min(A.z, Mathf.Min(B.z, C.z)) > maxz) continue;
                        double s = ((double)B.x - A.x) * ((double)C.z - A.z) - ((double)B.z - A.z) * ((double)C.x - A.x) >= 0.0 ? 1.0 : -1.0;
                        double lo = gfCw[id].x - 1e-4, hi = gfCw[id].y + 1e-4;
                        int nq = 0;
                        for (int p = 0; p < np; p++)
                        {
                            double[] sx = gfPx[p], sz = gfPz[p]; int n = gfPn[p];
                            // the cover's part over this piece: in its window everywhere? (linear: its corners say)
                            int m1 = GfClipHalf(sx, sz, n, A.x, A.z, B.x, B.z, s, true, gfAx, gfAz);
                            int m2 = m1 >= 3 ? GfClipHalf(gfAx, gfAz, m1, B.x, B.z, C.x, C.z, s, true, gfBx, gfBz) : m1;
                            int m3 = m2 >= 3 ? GfClipHalf(gfBx, gfBz, m2, C.x, C.z, A.x, A.z, s, true, gfCx, gfCz) : m2;
                            if (m1 < 0 || m2 < 0 || m3 < 0) return -1;
                            bool takes = m1 >= 3 && m2 >= 3 && m3 >= 3 && GfSolid(gfCx, gfCz, m3);
                            if (takes)
                                for (int v = 0; v < m3 && takes; v++)
                                {
                                    double dy = GfPlaneY(A, B, C, gfCx[v], gfCz[v]) - GfPlaneY(a, b, c, gfCx[v], gfCz[v]);
                                    if (dy < lo || dy > hi) takes = false;
                                }
                            if (!takes)
                            {
                                if (nq >= GfMaxPieces) return -1;
                                System.Array.Copy(sx, gfQx[nq], n); System.Array.Copy(sz, gfQz[nq], n); gfQn[nq] = n; nq++;
                                continue;
                            }
                            // the piece less the cover: outside edge 1; inside 1, outside 2; inside 1 and 2, outside 3
                            double[] cx = sx, cz = sz; int cn = n;
                            for (int e = 0; e < 3; e++)
                            {
                                Vector3 P = e == 0 ? A : e == 1 ? B : C, Q = e == 0 ? B : e == 1 ? C : A;
                                if (nq >= GfMaxPieces) return -1;
                                int mo = GfClipHalf(cx, cz, cn, P.x, P.z, Q.x, Q.z, s, false, gfQx[nq], gfQz[nq]);
                                if (mo < 0) return -1;
                                if (GfSolid(gfQx[nq], gfQz[nq], mo)) { gfQn[nq] = mo; nq++; }
                                if (e == 2) break;
                                double[] tx = e == 0 ? gfAx : gfBx, tz = e == 0 ? gfAz : gfBz;
                                int mi = GfClipHalf(cx, cz, cn, P.x, P.z, Q.x, Q.z, s, true, tx, tz);
                                if (mi < 0) return -1;
                                cx = tx; cz = tz; cn = mi;
                                if (cn < 3) break;
                            }
                        }
                        // swap
                        for (int p = 0; p < nq; p++)
                        {
                            var t1 = gfPx[p]; gfPx[p] = gfQx[p]; gfQx[p] = t1;
                            var t2 = gfPz[p]; gfPz[p] = gfQz[p]; gfQz[p] = t2;
                            gfPn[p] = gfQn[p];
                        }
                        np = nq;
                    }
                }
            return np;
        }

        /// <summary>Is the convex piece (tile frame) wholly inside one of the tile's plain buildings' outlines (every corner
        /// in, no corner of the outline strictly inside the piece)? (Covered there only by the building's own drawn
        /// triangles, GfSubtract: no 0.5 m sample decides.)</summary>
        static bool GfPieceInOutline(double[] px, double[] pz, int n)
        {
            double a2 = 0.0;
            for (int i = 0; i < n; i++) { int k = i + 1 == n ? 0 : i + 1; a2 += px[i] * pz[k] - px[k] * pz[i]; }
            double turn = a2 >= 0.0 ? 1.0 : -1.0;
            double minx = double.MaxValue, minz = double.MaxValue, maxx = double.MinValue, maxz = double.MinValue;
            for (int i = 0; i < n; i++) { minx = System.Math.Min(minx, px[i]); maxx = System.Math.Max(maxx, px[i]); minz = System.Math.Min(minz, pz[i]); maxz = System.Math.Max(maxz, pz[i]); }
            bool inOne = false;
            foreach (int fi in gfFoot)
            {
                var f = gfMapNow.footprints[fi];
                bool all = true;
                for (int i = 0; i < n && all; i++)
                    if (!InRing(f.pts, new Vector2((float)(px[i] + gfOrigin.x), (float)(pz[i] + gfOrigin.z)))) all = false;
                if (!all) continue;
                bool cornerIn = false;
                foreach (var r in f.pts)
                {
                    double rx = r.x - gfOrigin.x, rz = r.y - gfOrigin.z;
                    if (rx <= minx || rx >= maxx || rz <= minz || rz >= maxz) continue;
                    bool strictly = true;
                    for (int i = 0; i < n && strictly; i++)
                    {
                        int k = i + 1 == n ? 0 : i + 1;
                        double cr = turn * ((px[k] - px[i]) * (rz - pz[i]) - (pz[k] - pz[i]) * (rx - px[i]));
                        if (cr <= 1e-9) strictly = false;
                    }
                    if (strictly) { cornerIn = true; break; }
                }
                if (!cornerIn) { inOne = true; break; }
            }
            return inOne;
        }

        /// <summary>The 0.5 m filter: every sample inside the triangle (or, a sliver with none, the samples at its corners and
        /// middle) deep under a covering surface. Never the decision alone (GfDeepUnder).</summary>
        static bool GfDeepSamples(Vector3 a, Vector3 b, Vector3 c)
        {
            float minx = Mathf.Min(a.x, Mathf.Min(b.x, c.x)), maxx = Mathf.Max(a.x, Mathf.Max(b.x, c.x));
            float minz = Mathf.Min(a.z, Mathf.Min(b.z, c.z)), maxz = Mathf.Max(a.z, Mathf.Max(b.z, c.z));
            if (minx < 0f || minz < 0f || maxx > TileSize || maxz > TileSize) return false;
            int i0 = Mathf.Max(0, Mathf.CeilToInt(minx / GfStep - 0.5f)), i1 = Mathf.Min(GfN - 1, Mathf.FloorToInt(maxx / GfStep - 0.5f));
            int j0 = Mathf.Max(0, Mathf.CeilToInt(minz / GfStep - 0.5f)), j1 = Mathf.Min(GfN - 1, Mathf.FloorToInt(maxz / GfStep - 0.5f));
            float d = (b.z - c.z) * (a.x - c.x) + (c.x - b.x) * (a.z - c.z);
            int inside = 0;
            if (Mathf.Abs(d) > 1e-7f && i0 <= i1 && j0 <= j1)
            {
                float inv = 1f / d;
                for (int j = j0; j <= j1; j++)
                {
                    float pz = (j + 0.5f) * GfStep;
                    for (int i = i0; i <= i1; i++)
                    {
                        float px = (i + 0.5f) * GfStep;
                        float w0 = ((b.z - c.z) * (px - c.x) + (c.x - b.x) * (pz - c.z)) * inv;
                        if (w0 < -1e-5f) continue;
                        float w1 = ((c.z - a.z) * (px - c.x) + (a.x - c.x) * (pz - c.z)) * inv;
                        if (w1 < -1e-5f) continue;
                        if (1f - w0 - w1 < -1e-5f) continue;
                        if ((gfCov[j * GfN + i] & 2) == 0) return false;
                        inside++;
                    }
                }
            }
            if (inside > 0) return true;
            // a sliver between samples: its corners' and middle's nearest samples
            var m = (a + b + c) / 3f;
            foreach (var p in new[] { a, b, c, m })
            {
                int i = Mathf.Clamp(Mathf.FloorToInt(p.x / GfStep), 0, GfN - 1), j = Mathf.Clamp(Mathf.FloorToInt(p.z / GfStep), 0, GfN - 1);
                if ((gfCov[j * GfN + i] & 2) == 0) return false;
            }
            return true;
        }
    }
}
