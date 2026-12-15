using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.City
{
    /// <summary>
    /// CITY RAIL (2026-12-04, CityRail.cs): the tile build's hook. The track is built after the roads, the
    /// junctions and the culverts, so a level crossing's rails can read the DRAWN road surface of this tile
    /// (its driving-surface buckets: the crossfall, the junction slab) and lie flush on it.
    /// </summary>
    public static partial class CityMeshes
    {
        const float RailCell = 16f;
        const int RailCells = (int)(TileSize / RailCell);
        static readonly List<Vector3> railRoadTris = new List<Vector3>(4096);
        static readonly List<int>[] railRoadGrid = NewRailGrid();
        static bool railRoadGathered;
        static Vector2 railTileMin;

        static List<int>[] NewRailGrid()
        {
            var g = new List<int>[RailCells * RailCells];
            for (int i = 0; i < g.Length; i++) g[i] = new List<int>(8);
            return g;
        }

        static void BuildRail(CityMap map, Trims trims, Dictionary<long, List<CityBuildings.B>> buildings, TileMeshes tm, Vector2 min, Vector2 max)
        {
            tm.rail = null;
            if (!CityRail.On) return;
            railRoadGathered = false; railGroundGathered = false;
            railTileMin = min;
            CityRail.RoadSurfaceY = RailRoadSurfaceY;
            CityRail.DrawnSurfaceY = RailDrawnSurfaceY; CityRail.DrawnTopY = RailDrawnTopY;
            CityRail.CutGround = RailCutGround; CityRail.EarthQuad = RailEarthQuad; railMap = map;
            railEarth[0].v.Clear(); railEarth[0].uv.Clear(); railEarth[0].t.Clear(); railEarth[1].v.Clear(); railEarth[1].uv.Clear(); railEarth[1].t.Clear();
            try { tm.rail = CityRail.BuildTile(map, trims, buildings, tm, min, max); RailEarthIn(map, trims, min, max); }
            finally
            {
                CityRail.RoadSurfaceY = null; CityRail.DrawnSurfaceY = null; CityRail.DrawnTopY = null; CityRail.CutGround = null; CityRail.EarthQuad = null;
                railRoadTris.Clear(); foreach (var l in railRoadGrid) l.Clear();
                railGroundTris.Clear(); railGroundPaved.Clear(); foreach (var l in railGroundGrid) l.Clear();
            }
        }

        // ---- (RAIL-1215 round 3) THE GROUND COMES TO THE TRACK ------------------------------------------------
        static CityMap railMap;
        /// <summary>Tools (the hole detector's experiment): which of the six cuts run (bit 0 ground, 1 paved ground, 2 walks, 3 median beds, 4 walk pavers, 5 banks).</summary>
        public static int RailCutMask = 0x3F;
        /// <summary>Totals since load (tools): ground triangles the track's corridors dropped or cut, earth quads laid.</summary>
        public static long RailCutTris, RailEarthQuads;

        /// <summary>The track's corridors (plan quads, each with its formation's level) cut out of the tile's ground, paved ground, walks,
        /// median beds, walk pavers, kerbs and banks wherever they stand over that level: the lane clip's own subtraction
        /// (CityMeshes.LaneClip.cs), with the track's bands in place of the lanes'. Driving surfaces and structures are not touched.
        /// The reads after this see the cut ground.</summary>
        static void RailCutGround(List<CityRail.Band> bands)
        {
            if (bands == null || bands.Count == 0) return;
            lBands.Clear(); foreach (var l in lGrid.Values) l.Clear();
            var min = railTileMin; var max = min + new Vector2(TileSize, TileSize);
            // ClipList cuts what stands at or over (band level - LaneClipBelowM)
            foreach (var b in bands) AddBand(b.a, b.b, b.c, b.d, b.y + LaneClipBelowM, min, max);
            if (lBands.Count == 0) return;
            long before = LaneClipDropped + LaneClipCut;
            lCeiling = false; lKeepSteep = true;
            try {
            { var cs = new[] { Slot.Ground, Slot.Pavement, Slot.Sidewalk, Slot.MedianBed, Slot.WalkPaver }; for (int ci = 0; ci < cs.Length; ci++) if ((RailCutMask & (1 << ci)) != 0) ClipBucket(buckets[(int)cs[ci]], "rail:" + cs[ci]); }
            // (the kerb bucket is the faces UNDER the pavement's edge: they close the road's edge over the formation, and the lane clip drops a steep face whole, which opened the edge beside the corridor: left alone)
            if ((RailCutMask & 32) != 0) ClipBucket(bankBucket, "rail:banks");
            // a yard's or a lot's slab (drawn in the junction slab's driving-surface slots) standing over the formation, where the map has
            // no road near: cut too. A lane is never cut.
            lBands.Clear(); foreach (var l in lGrid.Values) l.Clear();
            foreach (var b in bands) if (b.yard) AddBand(b.a, b.b, b.c, b.d, b.y + LaneClipBelowM, min, max);
            if (lBands.Count > 0)
                for (int si = 0; si < buckets.Length; si++)
                    if (RoadSlot(si, out int prof, out _) && prof == JunctionProfile) ClipBucket(buckets[si], "rail:yard slab");
            } finally { lKeepSteep = false; }
            RailCutTris += LaneClipDropped + LaneClipCut - before;
            lBands.Clear(); foreach (var l in lGrid.Values) l.Clear();
            railGroundGathered = false; railRoadGathered = false;
        }

        /// <summary>One quad of the track's earthwork (world corners) laid into the tile's ground: its grass, or its paving where the
        /// ground there is paved; the ground's world-planar texture, the ground's collider.</summary>
        static void RailEarthQuad(Vector3 a, Vector3 b, Vector3 c, Vector3 d)
        {
            var cen = (a + b + c + d) * 0.25f;
            bool paved = railMap != null && PavedAt(railMap, cen.x, cen.z);
            var o = tileOrigin;
            railEarth[paved ? 1 : 0].Up(a - o, b - o, c - o, d - o, GroundUV(paved, a.x, a.z), GroundUV(paved, b.x, b.z), GroundUV(paved, c.x, c.z), GroundUV(paved, d.x, d.z));
            RailEarthQuads++;
        }

        /// <summary>The tile's earthwork as laid (0 the ground's grass, 1 its paving), before it goes into the ground.</summary>
        static readonly Bucket[] railEarth = { new Bucket(), new Bucket() };

        /// <summary>NO EARTH ON A LANE: the earthwork goes through the lane clip (the same bands, the same subtraction as the ground went
        /// through: whatever of it stands in a lane's plan at or over the lane's surface is cut off at the lane's edge), then into
        /// the tile's ground.</summary>
        static void RailEarthIn(CityMap map, Trims trims, Vector2 min, Vector2 max)
        {
            if (railEarth[0].v.Count == 0 && railEarth[1].v.Count == 0) return;
            if (LaneClipOn)
            {
                lBands.Clear(); foreach (var l in lGrid.Values) l.Clear();
                lSegs.Clear(); lEdges.Clear();
                map.EdgeSegsInRect(min - Vector2.one * 12f, max + Vector2.one * 12f, lSegs);
                foreach (int pk in lSegs) lEdges.Add(pk >> 12);
                foreach (int ei in lEdges) RailPavementBands(map, trims, map.edges[ei], min, max);
                if (lBands.Count > 0)
                {
                    long before = LaneClipDropped + LaneClipCut;
                    lCeiling = false;
                    ClipBucket(railEarth[0], "rail:earth"); ClipBucket(railEarth[1], "rail:earth paved");
                    RailEarthLaneTris += LaneClipDropped + LaneClipCut - before;
                }
                lBands.Clear(); foreach (var l in lGrid.Values) l.Clear();
            }
            for (int k = 0; k < 2; k++)
            {
                var src = railEarth[k]; var dst = GroundBucket(k == 1);
                int o = dst.v.Count;
                dst.v.AddRange(src.v); dst.uv.AddRange(src.uv);
                for (int i = 0; i < src.t.Count; i++) dst.t.Add(src.t[i] + o);
                src.v.Clear(); src.uv.Clear(); src.t.Clear();
            }
        }
        /// <summary>The lane clip's bands (LaneBands, CityMeshes.LaneClip.cs: the same stations, the same skips) over the WHOLE pavement, its
        /// shoulders too: no earth on any part of a road's surface.</summary>
        static void RailPavementBands(CityMap map, Trims trims, CityMap.Edge e, Vector2 min, Vector2 max)
        {
            if (e.a == e.b) return;
            float s0 = trims.atA[e.index], s1 = e.length - trims.atB[e.index];
            if (s1 - s0 < 1f) return;
            lStations.Clear();
            for (float s = s0; s < s1; s += LaneClipStepM) lStations.Add(s);
            for (int k = 1; k + 1 < e.pts.Length; k++) if (e.s[k] > s0 + 0.05f && e.s[k] < s1 - 0.05f) lStations.Add(e.s[k]);
            lStations.Add(s1);
            lStations.Sort();
            bool havePrev = false; Vector2 pL = default, pR = default; float pY = 0f;
            for (int i = 0; i < lStations.Count; i++)
            {
                float s = lStations[i];
                if (i > 0 && s - lStations[i - 1] < 0.05f) continue;
                if (ClipAt(e, s) != null || ZoneCutOwner(e, s) != null) { havePrev = false; continue; }
                LineModel.Extents(e, s, out float eM, out float eP);
                if (eP + eM < 1f) { havePrev = false; continue; }
                var t = e.TangentAt(Mathf.Max(0f, s - 0.01f)) + e.TangentAt(Mathf.Min(e.length, s + 0.01f));
                t = t.sqrMagnitude > 1e-8f ? t.normalized : e.TangentAt(s);
                var left = new Vector2(-t.y, t.x);
                var p = e.PointAt(s);
                Vector2 L = p + left * (eP + 0.05f), R = p - left * (eM + 0.05f);
                float y = e.YAt(s);
                if (havePrev) AddBand(pL, L, R, pR, Mathf.Min(pY, y), min, max);
                pL = L; pR = R; pY = y; havePrev = true;
            }
        }
        /// <summary>Total since load (tools): earthwork triangles the lane clip dropped or cut.</summary>
        public static long RailEarthLaneTris;

        // ---- (RAIL-1215) THE DRAWN GROUND: what the track stands on ------------------------------------------
        static readonly List<Vector3> railGroundTris = new List<Vector3>(16384);
        const float RailGroundCell = 8f;
        const int RailGroundCells = (int)(TileSize / RailGroundCell);
        static readonly List<int>[] railGroundGrid = NewRailGroundGrid();
        static List<int>[] NewRailGroundGrid()
        {
            var g = new List<int>[RailGroundCells * RailGroundCells];
            for (int i = 0; i < g.Length; i++) g[i] = new List<int>(16);
            return g;
        }
        static bool railGroundGathered;
        /// <summary>Per gathered triangle: a paved surface a rail can lie IN (a driving surface, a walk).</summary>
        static readonly List<bool> railGroundPaved = new List<bool>(8192);

        /// <summary>Everything of this tile a track could stand on, as the tile has drawn it when the track is built: the
        /// ground bucket (the lattice, the verges beside the roads, the lots), the paved yards, the walks, the median beds,
        /// the driving surfaces and the kerbs' tops. World plan, gridded, gathered once on the first ask.</summary>
        static void RailGatherGround()
        {
            railGroundGathered = true;
            railGroundTris.Clear(); railGroundPaved.Clear();
            foreach (var l in railGroundGrid) l.Clear();
            for (int si = 0; si < buckets.Length; si++)
            {
                bool ground = si == (int)Slot.Ground || si == (int)Slot.Pavement || si == (int)Slot.Sidewalk || si == (int)Slot.MedianBed || si == (int)Slot.WalkPaver;
                bool road = RoadSlot(si, out _, out _);
                if (!ground && !road) continue;
                // (round 3) a walk is not pavement the rails lie in: the track keeps the road's level through it and the walk is cut to the track
                RailAddBucket(buckets[si], road || (!CityRail.Round3 && (si == (int)Slot.Sidewalk || si == (int)Slot.WalkPaver)));
            }
            RailAddBucket(kerbBucket, false);
        }

        static void RailAddBucket(Bucket bk, bool paved)
        {
            for (int pass = 0; pass < 2; pass++)
            {
                var tl = pass == 0 ? bk.t : bk.tn;
                if (tl == null) continue;
                for (int k = 0; k + 2 < tl.Count; k += 3)
                {
                    Vector3 a = bk.v[tl[k]] + tileOrigin, b = bk.v[tl[k + 1]] + tileOrigin, c = bk.v[tl[k + 2]] + tileOrigin;
                    float area = (b.x - a.x) * (c.z - a.z) - (c.x - a.x) * (b.z - a.z);
                    if (Mathf.Abs(area) < 1e-4f) continue;   // a face, not a top
                    int idx = railGroundTris.Count;
                    railGroundTris.Add(a); railGroundTris.Add(b); railGroundTris.Add(c); railGroundPaved.Add(paved);
                    int x0 = Mathf.Clamp(Mathf.FloorToInt((Mathf.Min(a.x, Mathf.Min(b.x, c.x)) - railTileMin.x) / RailGroundCell), 0, RailGroundCells - 1);
                    int x1 = Mathf.Clamp(Mathf.FloorToInt((Mathf.Max(a.x, Mathf.Max(b.x, c.x)) - railTileMin.x) / RailGroundCell), 0, RailGroundCells - 1);
                    int z0 = Mathf.Clamp(Mathf.FloorToInt((Mathf.Min(a.z, Mathf.Min(b.z, c.z)) - railTileMin.y) / RailGroundCell), 0, RailGroundCells - 1);
                    int z1 = Mathf.Clamp(Mathf.FloorToInt((Mathf.Max(a.z, Mathf.Max(b.z, c.z)) - railTileMin.y) / RailGroundCell), 0, RailGroundCells - 1);
                    for (int gz = z0; gz <= z1; gz++)
                        for (int gx = x0; gx <= x1; gx++) railGroundGrid[gz * RailGroundCells + gx].Add(idx);
                }
            }
        }

        /// <summary>The HIGHEST drawn surface of this tile over plan point p that does not stand above `ceiling` (so a deck
        /// overhead is not the ground), or NaN: none here (outside this tile, a hole).</summary>
        static float RailDrawnSurfaceY(Vector2 p, float ceiling) => RailDrawnTopY(p, ceiling, out _);

        /// <summary>The same, and the highest PAVED surface (a driving surface, a walk) under the ceiling there (NaN none).</summary>
        static float RailDrawnTopY(Vector2 p, float ceiling, out float pavedY)
        {
            pavedY = float.NaN;
            if (!railGroundGathered) RailGatherGround();
            // (round 2) a point up to EdgeReadM past the tile's edge reads the ground AT the edge (2 cm inside): the drawn ground is one
            // surface across tiles and a tile cannot read its neighbour's; so a toe or a tile-edge station just outside still stands on
            // drawn ground, and two tiles reading a point ON their common line read the same
            {
                float lx = p.x - railTileMin.x, lz = p.y - railTileMin.y, far = CityRail.EdgeReadM;
                if (lx < -far || lz < -far || lx > TileSize + far || lz > TileSize + far) return float.NaN;
                p = new Vector2(railTileMin.x + Mathf.Clamp(lx, 0.02f, TileSize - 0.02f), railTileMin.y + Mathf.Clamp(lz, 0.02f, TileSize - 0.02f));
            }
            int gx = Mathf.FloorToInt((p.x - railTileMin.x) / RailGroundCell), gz = Mathf.FloorToInt((p.y - railTileMin.y) / RailGroundCell);
            if (gx < 0 || gz < 0 || gx >= RailGroundCells || gz >= RailGroundCells) return float.NaN;
            float best = float.NaN;
            foreach (int idx in railGroundGrid[gz * RailGroundCells + gx])
            {
                Vector3 a = railGroundTris[idx], b = railGroundTris[idx + 1], c = railGroundTris[idx + 2];
                float d = (b.z - c.z) * (a.x - c.x) + (c.x - b.x) * (a.z - c.z);
                if (Mathf.Abs(d) < 1e-8f) continue;
                float l1 = ((b.z - c.z) * (p.x - c.x) + (c.x - b.x) * (p.y - c.z)) / d;
                float l2 = ((c.z - a.z) * (p.x - c.x) + (a.x - c.x) * (p.y - c.z)) / d;
                float l3 = 1f - l1 - l2;
                const float eps = -1e-4f;
                if (l1 < eps || l2 < eps || l3 < eps) continue;
                float y = l1 * a.y + l2 * b.y + l3 * c.y;
                if (y > ceiling) continue;
                if (float.IsNaN(best) || y > best) best = y;
                if (railGroundPaved[idx / 3] && (float.IsNaN(pavedY) || y > pavedY)) pavedY = y;
            }
            return best;
        }

        /// <summary>This tile's driving surfaces, in world plan, gridded (gathered once, on the first ask).</summary>
        static void RailGatherRoads()
        {
            railRoadGathered = true;
            railRoadTris.Clear();
            foreach (var l in railRoadGrid) l.Clear();
            for (int si = 0; si < buckets.Length; si++)
            {
                if (!RoadSlot(si, out _, out _)) continue;
                var bk = buckets[si];
                for (int pass = 0; pass < 2; pass++)
                {
                    var tl = pass == 0 ? bk.t : bk.tn;
                    if (tl == null) continue;
                    for (int k = 0; k + 2 < tl.Count; k += 3)
                    {
                        Vector3 a = bk.v[tl[k]] + tileOrigin, b = bk.v[tl[k + 1]] + tileOrigin, c = bk.v[tl[k + 2]] + tileOrigin;
                        float area = (b.x - a.x) * (c.z - a.z) - (c.x - a.x) * (b.z - a.z);
                        if (Mathf.Abs(area) < 1e-4f) continue;   // a slab's side, not its top
                        int idx = railRoadTris.Count;
                        railRoadTris.Add(a); railRoadTris.Add(b); railRoadTris.Add(c);
                        int x0 = Mathf.Clamp(Mathf.FloorToInt((Mathf.Min(a.x, Mathf.Min(b.x, c.x)) - railTileMin.x) / RailCell), 0, RailCells - 1);
                        int x1 = Mathf.Clamp(Mathf.FloorToInt((Mathf.Max(a.x, Mathf.Max(b.x, c.x)) - railTileMin.x) / RailCell), 0, RailCells - 1);
                        int z0 = Mathf.Clamp(Mathf.FloorToInt((Mathf.Min(a.z, Mathf.Min(b.z, c.z)) - railTileMin.y) / RailCell), 0, RailCells - 1);
                        int z1 = Mathf.Clamp(Mathf.FloorToInt((Mathf.Max(a.z, Mathf.Max(b.z, c.z)) - railTileMin.y) / RailCell), 0, RailCells - 1);
                        for (int gz = z0; gz <= z1; gz++)
                            for (int gx = x0; gx <= x1; gx++) railRoadGrid[gz * RailCells + gx].Add(idx);
                    }
                }
            }
        }

        /// <summary>The drawn driving surface of this tile over plan point p NEAREST the height `near`, within
        /// CityRail.FlushReachM of it, or NaN (none here). Never the highest: a deck overhead is a driving surface too.</summary>
        static float RailRoadSurfaceY(Vector2 p, float near)
        {
            if (!railRoadGathered) RailGatherRoads();
            int gx = Mathf.FloorToInt((p.x - railTileMin.x) / RailCell), gz = Mathf.FloorToInt((p.y - railTileMin.y) / RailCell);
            if (gx < 0 || gz < 0 || gx >= RailCells || gz >= RailCells) return float.NaN;
            float best = float.NaN;
            foreach (int idx in railRoadGrid[gz * RailCells + gx])
            {
                Vector3 a = railRoadTris[idx], b = railRoadTris[idx + 1], c = railRoadTris[idx + 2];
                float d = (b.z - c.z) * (a.x - c.x) + (c.x - b.x) * (a.z - c.z);
                if (Mathf.Abs(d) < 1e-8f) continue;
                float l1 = ((b.z - c.z) * (p.x - c.x) + (c.x - b.x) * (p.y - c.z)) / d;
                float l2 = ((c.z - a.z) * (p.x - c.x) + (a.x - c.x) * (p.y - c.z)) / d;
                float l3 = 1f - l1 - l2;
                const float eps = -1e-4f;
                if (l1 < eps || l2 < eps || l3 < eps) continue;
                float y = l1 * a.y + l2 * b.y + l3 * c.y;
                if (CityRail.FlushHighest) { if (float.IsNaN(best) || y > best) best = y; }
                else if (float.IsNaN(best) || Mathf.Abs(y - near) < Mathf.Abs(best - near)) best = y;
            }
            if (CityRail.FlushHighest) return best;
            return !float.IsNaN(best) && Mathf.Abs(best - near) <= CityRail.FlushReachM ? best : float.NaN;
        }
    }
}
