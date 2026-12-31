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
        static Vector2 railTileMin, railLo, railHi;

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
            CityRail.DrawnSurfaceY = RailDrawnSurfaceY; CityRail.DrawnTopY = RailDrawnTopY; CityRail.GroundTopY = RailGroundTopY; CityRail.DeckFloor = RailDeckFloor;
            CityRail.CutGround = RailCutGround; CityRail.CutThrough = RailCutThrough; CityRail.EarthQuad = RailEarthQuad; railMap = map; CityRail.WallSolid = RailWallSolid;
            CityRail.InRoadK = null; CityRail.OutOfRoad = null;
            Vector2 lo = min, hi = max; OlGrown(map, ref lo, ref hi); CityRail.GrownLo = lo; CityRail.GrownHi = hi; railLo = lo; railHi = hi;   // (GROUND 12-31)
            if (CityRail.Wall2On) CityRail.OutlineAt = OlPavedAt; if (CityRail.Round3) { RailBuildK(map, trims, lo, hi); CityRail.InRoadK = RailInK; CityRail.OutOfRoad = RailOutOfK; }
            railEarth[0].v.Clear(); railEarth[0].uv.Clear(); railEarth[0].t.Clear(); railEarth[1].v.Clear(); railEarth[1].uv.Clear(); railEarth[1].t.Clear();
            RailDebugDump("BEFORE THE TRACK");
            try { tm.rail = CityRail.BuildTile(map, trims, buildings, tm, min, max); RailEarthIn(map, trims, min, max); RailDebugDump("AFTER THE TRACK"); }
            finally
            {
                CityRail.RoadSurfaceY = null; CityRail.DrawnSurfaceY = null; CityRail.DrawnTopY = null; CityRail.GroundTopY = null; CityRail.DeckFloor = null; CityRail.CutGround = null; CityRail.CutThrough = null; CityRail.EarthQuad = null; CityRail.WallSolid = null; CityRail.InRoadK = null; CityRail.OutOfRoad = null;
                railRoadTris.Clear(); foreach (var l in railRoadGrid) l.Clear();
                railGroundTris.Clear(); railGroundPaved.Clear(); foreach (var l in railGroundGrid) l.Clear();
            }
        }

        /// <summary>Tools (RAIL-1219): a line of plan points (x0, z0, dirX, dirZ, t0, t1, step); the tile that holds its start lists,
        /// before and after the track is built, what every bucket draws over each point (bucket: height), into the log.</summary>
        public static float[] RailDebugLine; public static System.Text.StringBuilder RailDebugLog;
        static void RailDebugDump(string when)
        {
            var L = RailDebugLine; if (L == null || L.Length < 7 || RailDebugLog == null) return;
            if (L[0] < railTileMin.x || L[0] >= railTileMin.x + TileSize || L[1] < railTileMin.y || L[1] >= railTileMin.y + TileSize) return;
            var inv = System.Globalization.CultureInfo.InvariantCulture; var o = tileOrigin;
            RailDebugLog.Append(when + "\n");
            for (float t = L[4]; t <= L[5] + 1e-3f; t += L[6])
            {
                float px = L[0] + L[2] * t - o.x, pz = L[1] + L[3] * t - o.z;
                RailDebugLog.Append(string.Format(inv, "  t {0:0.00}:", t));
                void One(Bucket bk, string name)
                {
                    if (bk == null) return;
                    for (int pass = 0; pass < 2; pass++)
                    {
                        var tl = pass == 0 ? bk.t : bk.tn; if (tl == null) continue;
                        for (int k = 0; k + 2 < tl.Count; k += 3)
                        {
                            Vector3 A = bk.v[tl[k]], B = bk.v[tl[k + 1]], C = bk.v[tl[k + 2]];
                            float d = (B.z - C.z) * (A.x - C.x) + (C.x - B.x) * (A.z - C.z); if (Mathf.Abs(d) < 1e-7f) continue;
                            float u = ((B.z - C.z) * (px - C.x) + (C.x - B.x) * (pz - C.z)) / d, v = ((C.z - A.z) * (px - C.x) + (A.x - C.x) * (pz - C.z)) / d;
                            if (u < 0f || v < 0f || u + v > 1f) continue;
                            RailDebugLog.Append(string.Format(inv, " {0} {1:0.00}", name, u * A.y + v * B.y + (1f - u - v) * C.y));
                        }
                    }
                }
                for (int si = 0; si < buckets.Length; si++) One(buckets[si], si == (int)Slot.Sidewalk ? "WALK" : si == (int)Slot.Ground ? "ground" : si == (int)Slot.Pavement ? "paved" : si == (int)Slot.Concrete ? "CONCRETE" : "s" + si);
                One(kerbBucket, "KERB"); One(bankBucket, "bank"); One(structBucket, "STRUCT");
                RailDebugLog.Append("\n");
            }
            if (when.StartsWith("AFTER")) RailDebugLog.Append(CityRail.ThruBandsNear(new Vector2(L[0], L[1]), 14f));
        }

        // ---- (RAIL-1215 round 4) THE ROAD IS UNTOUCHED: the roads' plan ----------------------------------------
        /// <summary>The plan of every grounded road near the tile, from the map: quads between stations 2 m apart along each edge, as wide as
        /// the road (its width, or its drawn extents where they are wider) and RailRoadKeepM more each side, junction zones and the
        /// trimmed ends included. Inside it the track's work cuts nothing and lays nothing: no earth, no slope, no ballast, no tie.</summary>
        struct KQ { public Vector2 a, b, c, d; public float y, x0, z0, x1, z1; }
        static readonly List<KQ> railK = new List<KQ>(1024);
        static readonly Dictionary<long, List<int>> railKGrid = new Dictionary<long, List<int>>();
        static readonly List<int> railKCand = new List<int>(16);
        public const float RailRoadKeepM = 0.3f;   // (round 5) 0 was tried (ties and stone to the map's own road edge) and withdrawn: the drawn pavement is wider than the map's half-width, the earth came 0.3 m onto it and the rays found a 7.2 cm step on the road at one crossing
        static Vector2 KCorner(in KQ q, int i) => i == 0 ? q.a : i == 1 ? q.b : q.c;   // a triangle, anticlockwise

        static void RailAddK(Vector2 a, Vector2 b, Vector2 c, float y, Vector2 min, Vector2 max, float M)
        {
            float area = (b.x - a.x) * (c.y - a.y) - (c.x - a.x) * (b.y - a.y);
            if (Mathf.Abs(area) < 1e-4f) return;
            if (area < 0f) { var tmp = b; b = c; c = tmp; }
            var q = new KQ { a = a, b = b, c = c, d = c, y = y };
            q.x0 = Mathf.Min(a.x, Mathf.Min(b.x, c.x)); q.x1 = Mathf.Max(a.x, Mathf.Max(b.x, c.x));
            q.z0 = Mathf.Min(a.y, Mathf.Min(b.y, c.y)); q.z1 = Mathf.Max(a.y, Mathf.Max(b.y, c.y));
            if (q.x1 < min.x - M || q.x0 > max.x + M || q.z1 < min.y - M || q.z0 > max.y + M) return;
            int idx = railK.Count; railK.Add(q);
            for (int cx = Mathf.FloorToInt(q.x0 / LCell); cx <= Mathf.FloorToInt(q.x1 / LCell); cx++)
                for (int cz = Mathf.FloorToInt(q.z0 / LCell); cz <= Mathf.FloorToInt(q.z1 / LCell); cz++)
                {
                    long key = LKey(cx, cz);
                    if (!railKGrid.TryGetValue(key, out var l)) railKGrid[key] = l = new List<int>(8);
                    l.Add(idx);
                }
        }

        static readonly Dictionary<long, List<OlRec>> olCells = new Dictionary<long, List<OlRec>>(); static List<OlRec> olCellsOf;
        /// <summary>(GROUND 12-30) Does this point lie on a surveyed crossing's pavement, by the outline file alone (every tile the same)? A crossing on a bridge does not count.</summary>
        static bool OlPavedAt(CityMap map, Vector2 p)
        {
            if (!Outline145On || !(OlLoad(map) is List<OlRec> all)) return false; const float C = 64f; long Key(int x, int z) => ((long)x << 32) ^ (uint)z;
            if (olCellsOf != all)
            {
                olCells.Clear(); olCellsOf = all;
                foreach (var x in all)
                {
                    bool up = false; foreach (var a in x.b.res.arms) { var e = map.edges[a.id]; up |= e.tunnel || e.bridge || e.ElevatedAt(x.b.nodes.Contains(e.a) ? 0f : e.length); }
                    if (up || x.ring == null || x.ring.Count < 3) continue; Vector2 lo = x.ring[0], hi = lo; foreach (var q in x.ring) { lo = Vector2.Min(lo, q); hi = Vector2.Max(hi, q); } lo += x.b.origin; hi += x.b.origin;
                    for (int i = Mathf.FloorToInt(lo.x / C); i <= Mathf.FloorToInt(hi.x / C); i++) for (int k = Mathf.FloorToInt(lo.y / C); k <= Mathf.FloorToInt(hi.y / C); k++) { if (!olCells.TryGetValue(Key(i, k), out var l)) olCells[Key(i, k)] = l = new List<OlRec>(); l.Add(x); }
                }
            }
            if (olCells.TryGetValue(Key(Mathf.FloorToInt(p.x / C), Mathf.FloorToInt(p.y / C)), out var c)) foreach (var x in c) if (InPoly(x.ring, p - x.b.origin)) return true;
            return false;
        }

        static void RailBuildK(CityMap map, Trims trims, Vector2 min, Vector2 max)
        {
            railK.Clear(); foreach (var l in railKGrid.Values) l.Clear();
            const float M = 30f;
            lSegs.Clear(); lEdges.Clear();
            map.EdgeSegsInRect(min - Vector2.one * M, max + Vector2.one * M, lSegs);
            foreach (int pk in lSegs) lEdges.Add(pk >> 12);
            foreach (int ei in lEdges)
            {
                var e = map.edges[ei];
                if (e.a == e.b || e.tunnel || e.length < 0.5f) continue;
                lStations.Clear();
                for (float s = 0f; s < e.length; s += LaneClipStepM) lStations.Add(s);
                for (int k = 1; k + 1 < e.pts.Length; k++) lStations.Add(e.s[k]);
                lStations.Add(e.length);
                lStations.Sort();
                bool havePrev = false; Vector2 pL = default, pR = default; float pY = 0f;
                for (int i = 0; i < lStations.Count; i++)
                {
                    float s = lStations[i];
                    if (i > 0 && s - lStations[i - 1] < 0.05f) continue;
                    if (e.bridge || e.ElevatedAt(s)) { havePrev = false; continue; }
                    // the road's own width (the map's: what the solve calls on the pavement, what the lane rays test) and RailRoadKeepM. Not the
                    // drawn extents: with those a light rail in a street's median stood inside the plan and lost its bed (33 rail heads 0.54 m
                    // in the air in the sample)
                    // (RAIL-1217: narrowed to the drawn pavement the rays found earth up to 0.4 m high on eight roads: a branch's ribbon is drawn
                    // narrower than the road that lies there. The crossing's panels run out to this width instead)
                    float hl = e.PaveHalf + RailRoadKeepM, hr = hl;
                    if (CityRail.Wall2On && e.plan != null) { LineModel.Extents(e, s, out float wM, out float wP); hl = Mathf.Min(e.PaveHalf, Mathf.Max(0f, wP) + 0.4f) + RailRoadKeepM; hr = Mathf.Min(e.PaveHalf, Mathf.Max(0f, wM) + 0.4f) + RailRoadKeepM; }   // (GROUND 12-30) each side its own width: a plan to one side of the line laid a road over the tracks
                    var t = e.TangentAt(Mathf.Max(0f, s - 0.01f)) + e.TangentAt(Mathf.Min(e.length, s + 0.01f));
                    t = t.sqrMagnitude > 1e-8f ? t.normalized : e.TangentAt(s);
                    var left = new Vector2(-t.y, t.x);
                    var p = e.PointAt(s);
                    if (i == 0) p -= t * RailRoadKeepM; else if (i == lStations.Count - 1) p += t * RailRoadKeepM;
                    Vector2 L = p + left * hl, R = p - left * hr;
                    float y = e.YAt(s);
                    // two triangles a quad (a quad between two close stations on a bend can cross itself: a triangle cannot)
                    if (havePrev) { RailAddK(pL, L, R, 0.5f * (pY + y), min, max, M); RailAddK(pL, R, pR, 0.5f * (pY + y), min, max, M); }
                    pL = L; pR = R; pY = y; havePrev = true;
                }
            }
            // (GROUND 12-30, PSX_CITY_RAILCROSS) and the pavement of the surveyed junctions, wider than the map's street: at its rim the bed ran on 8 in under the road and the rails were gone for 10 ft
            if (CityRail.CrossOn) foreach (var jb in JunctionSurfaces.All)
            {
                if (!jb.survey || !jb.Solved || jb.origin.x + jb.max.x < min.x - M || jb.origin.x + jb.min.x > max.x + M || jb.origin.y + jb.max.y < min.y - M || jb.origin.y + jb.min.y > max.y + M) continue;
                bool up = false; foreach (int ei in jb.inside) up |= map.edges[ei].bridge || map.edges[ei].tunnel; foreach (var kv in jb.rowOf) { var e = map.edges[kv.Key]; up |= e.tunnel || e.ElevatedAt(jb.nodes.Contains(e.a) ? 0f : e.length); }
                if (up) continue; var r = jb.res; for (int k = 0; k + 2 < r.tris.Count; k += 3) { int i0 = r.tris[k], i1 = r.tris[k + 1], i2 = r.tris[k + 2]; RailAddK(jb.origin + r.fillVerts[i0], jb.origin + r.fillVerts[i1], jb.origin + r.fillVerts[i2], (r.fillY[i0] + r.fillY[i1] + r.fillY[i2]) / 3f, min, max, M); }
            }
        }

        /// <summary>The road quad p lies in (-1 none).</summary>
        static int RailKAt(Vector2 p)
        {
            if (!railKGrid.TryGetValue(LKey(Mathf.FloorToInt(p.x / LCell), Mathf.FloorToInt(p.y / LCell)), out var l)) return -1;
            foreach (int idx in l)
            {
                var q = railK[idx];
                if (p.x < q.x0 || p.x > q.x1 || p.y < q.z0 || p.y > q.z1) continue;
                bool inside = true;
                for (int j = 0; j < 3 && inside; j++) { var u = KCorner(q, j); var w = KCorner(q, (j + 1) % 3); inside = (w.x - u.x) * (p.y - u.y) - (w.y - u.y) * (p.x - u.x) >= 0f; }
                if (inside) return idx;
            }
            return -1;
        }
        static bool RailInK(Vector2 p) => RailKAt(p) >= 0;

        static void RailKCands(float x0, float z0, float x1, float z1)
        {
            railKCand.Clear();
            for (int cx = Mathf.FloorToInt(x0 / LCell); cx <= Mathf.FloorToInt(x1 / LCell); cx++)
                for (int cz = Mathf.FloorToInt(z0 / LCell); cz <= Mathf.FloorToInt(z1 / LCell); cz++)
                {
                    if (!railKGrid.TryGetValue(LKey(cx, cz), out var l)) continue;
                    foreach (int idx in l)
                    {
                        var q = railK[idx];
                        if (q.x1 < x0 || q.x0 > x1 || q.z1 < z0 || q.z0 > z1 || railKCand.Contains(idx)) continue;
                        railKCand.Add(idx);
                    }
                }
        }

        /// <summary>A plan polygon's parts outside the roads' plan (anticlockwise in, anticlockwise out; heights ride along the cuts).</summary>
        static List<List<Vector3>> RailOutOfK(List<Vector3> poly)
        {
            var pieces = new List<List<Vector3>>(4) { poly };
            float x0 = float.MaxValue, z0 = float.MaxValue, x1 = float.MinValue, z1 = float.MinValue;
            foreach (var v in poly) { x0 = Mathf.Min(x0, v.x); x1 = Mathf.Max(x1, v.x); z0 = Mathf.Min(z0, v.z); z1 = Mathf.Max(z1, v.z); }
            RailKCands(x0, z0, x1, z1);
            if (railKCand.Count == 0) return pieces;
            var cands = railKCand.ToArray();
            foreach (int ki in cands)
            {
                var q = railK[ki];
                var next = new List<List<Vector3>>(pieces.Count + 2);
                foreach (var pc in pieces)
                {
                    var rest = pc;
                    for (int j = 0; j < 3 && rest.Count >= 3; j++)
                    {
                        var outPart = HalfPlane(rest, KCorner(q, j), KCorner(q, (j + 1) % 3), false);
                        if (outPart.Count >= 3 && LcArea(outPart) > 1e-4f) next.Add(outPart);
                        rest = HalfPlane(rest, KCorner(q, j), KCorner(q, (j + 1) % 3), true);
                    }
                }
                pieces = next;
                if (pieces.Count == 0) break;
            }
            return pieces;
        }

        // the parts of a bucket's triangles that the corridor's cut would take INSIDE the roads' plan: kept, and put back after the cut
        class RailKept { public readonly List<Vector3> p = new List<Vector3>(256); public readonly List<Vector2> u = new List<Vector2>(256); public readonly List<int> src = new List<int>(96); }
        static readonly RailKept railKeptT = new RailKept(), railKeptN = new RailKept();

        static void RailKeepRoadParts(Bucket bk, List<int> tl, RailKept keep)
        {
            keep.p.Clear(); keep.u.Clear(); keep.src.Clear();
            if (tl == null || railK.Count == 0) return;
            var o = tileOrigin;
            for (int k = 0; k + 2 < tl.Count; k += 3)
            {
                int i0 = tl[k], i1 = tl[k + 1], i2 = tl[k + 2];
                Vector3 a = bk.v[i0] + o, b = bk.v[i1] + o, c = bk.v[i2] + o;
                float x0 = Mathf.Min(a.x, Mathf.Min(b.x, c.x)), x1 = Mathf.Max(a.x, Mathf.Max(b.x, c.x));
                float z0 = Mathf.Min(a.z, Mathf.Min(b.z, c.z)), z1 = Mathf.Max(a.z, Mathf.Max(b.z, c.z));
                lCand.Clear(); lStampN++;
                for (int cx = Mathf.FloorToInt(x0 / LCell); cx <= Mathf.FloorToInt(x1 / LCell); cx++)
                    for (int cz = Mathf.FloorToInt(z0 / LCell); cz <= Mathf.FloorToInt(z1 / LCell); cz++)
                    {
                        if (!lGrid.TryGetValue(LKey(cx, cz), out var l)) continue;
                        foreach (int bi in l)
                        {
                            if (lStamp[bi] == lStampN) continue;
                            lStamp[bi] = lStampN;
                            var q = lBands[bi];
                            if (q.x1 < x0 || q.x0 > x1 || q.z1 < z0 || q.z0 > z1) continue;
                            lCand.Add(bi);
                        }
                    }
                if (lCand.Count == 0) continue;
                RailKCands(x0, z0, x1, z1);
                if (railKCand.Count == 0) continue;
                float ax = 0.5f * ((b.x - a.x) * (c.z - a.z) - (c.x - a.x) * (b.z - a.z));
                float a3 = 0.5f * Vector3.Cross(b - a, c - a).magnitude;
                if (Mathf.Abs(ax) < 0.25f * a3 || Mathf.Abs(ax) < 1e-4f) continue;   // a steep face: the cut keeps it whole
                Vector2 ua = bk.uv[i0], ub = bk.uv[i1], uc = bk.uv[i2];
                float den = (b.z - c.z) * (a.x - c.x) + (c.x - b.x) * (a.z - c.z);
                var kc = railKCand.ToArray();
                // the cut takes from each band what is left of the triangle; what it takes inside a road quad is kept (each part once)
                var left = new List<List<Vector3>>(2) { new List<Vector3>(3) { a, b, c } };
                foreach (int bi in lCand)
                {
                    var q = lBands[bi];
                    var nextLeft = new List<List<Vector3>>(left.Count + 2);
                    foreach (var pc in left)
                    {
                        var inside = pc;
                        for (int j = 0; j < 4 && inside.Count >= 3; j++) inside = HalfPlane(inside, Corner(q, j), Corner(q, (j + 1) & 3), true);
                        if (inside.Count < 3 || LcArea(inside) < 1e-4f) { nextLeft.Add(pc); continue; }
                        float yIn = float.MinValue; foreach (var v in inside) yIn = Mathf.Max(yIn, v.y);
                        if (yIn < q.y - LaneClipBelowM) { nextLeft.Add(pc); continue; }
                        var rest = pc;
                        for (int j = 0; j < 4 && rest.Count >= 3; j++)
                        {
                            var outPart = HalfPlane(rest, Corner(q, j), Corner(q, (j + 1) & 3), false);
                            if (outPart.Count >= 3 && LcArea(outPart) > 1e-4f) nextLeft.Add(outPart);
                            rest = HalfPlane(rest, Corner(q, j), Corner(q, (j + 1) & 3), true);
                        }
                        // `inside` is what this band takes: its parts in the roads' plan
                        var took = new List<List<Vector3>>(2) { inside };
                        foreach (int ki in kc)
                        {
                            var kq = railK[ki];
                            var nextTook = new List<List<Vector3>>(took.Count + 2);
                            foreach (var tk in took)
                            {
                                var part = tk;
                                for (int j = 0; j < 3 && part.Count >= 3; j++) part = HalfPlane(part, KCorner(kq, j), KCorner(kq, (j + 1) % 3), true);
                                if (part.Count < 3 || LcArea(part) < 1e-4f) { nextTook.Add(tk); continue; }
                                for (int m = 1; m + 1 < part.Count; m++)
                                {
                                    for (int vi = 0; vi < 3; vi++)
                                    {
                                        var v = vi == 0 ? part[0] : vi == 1 ? part[m] : part[m + 1];
                                        float w0 = ((b.z - c.z) * (v.x - c.x) + (c.x - b.x) * (v.z - c.z)) / den;
                                        float w1 = ((c.z - a.z) * (v.x - c.x) + (a.x - c.x) * (v.z - c.z)) / den;
                                        keep.p.Add(v - o); keep.u.Add(ua * w0 + ub * w1 + uc * (1f - w0 - w1));
                                    }
                                    keep.src.Add(i0);
                                }
                                var restK = tk;
                                for (int j = 0; j < 3 && restK.Count >= 3; j++)
                                {
                                    var outPart = HalfPlane(restK, KCorner(kq, j), KCorner(kq, (j + 1) % 3), false);
                                    if (outPart.Count >= 3 && LcArea(outPart) > 1e-4f) nextTook.Add(outPart);
                                    restK = HalfPlane(restK, KCorner(kq, j), KCorner(kq, (j + 1) % 3), true);
                                }
                            }
                            took = nextTook;
                            if (took.Count == 0) break;
                        }
                    }
                    left = nextLeft;
                    if (left.Count == 0) break;
                }
            }
        }

        static void RailPutBack(Bucket bk, List<int> tl, RailKept keep)
        {
            if (tl == null) return;
            for (int k = 0; k + 2 < keep.p.Count; k += 3)
            {
                int baseV = bk.v.Count, src = keep.src[k / 3];
                for (int vi = 0; vi < 3; vi++)
                {
                    bk.v.Add(keep.p[k + vi]); bk.uv.Add(keep.u[k + vi]);
                    if (bk.col != null) bk.col.Add(bk.col[src]);
                    if (bk.fac != null) bk.fac.Add(bk.fac[src]);
                }
                tl.Add(baseV); tl.Add(baseV + 1); tl.Add(baseV + 2);
                RailKeptTris++;
            }
            keep.p.Clear(); keep.u.Clear(); keep.src.Clear();
        }
        /// <summary>Total since load (tools): triangles of ground put back inside the roads' plan after the corridor's cut.</summary>
        public static long RailKeptTris;

        /// <summary>The corridor's cut of one bucket: what it would take inside the roads' plan is kept and put back.</summary>
        static void RailCutBucket(Bucket bk, string name)
        {
            if (bk == null || bk.v.Count == 0) return;
            RailKeepRoadParts(bk, bk.t, railKeptT);
            RailKeepRoadParts(bk, bk.tn, railKeptN);
            ClipBucket(bk, name);
            RailPutBack(bk, bk.t, railKeptT);
            RailPutBack(bk, bk.tn, railKeptN);
        }

        // ---- (RAIL-1215 round 3) THE GROUND COMES TO THE TRACK ------------------------------------------------
        /// <summary>(round 4) Does a paved lot's slab (the map's lots: a yard, a car park) lie at p? The slab is the lattice ground there, drawn
        /// as pavement; the track's solve lays its line on it (CityRail.SmoothBase).</summary>
        public static bool RailOnLotSlab(CityMap map, Vector2 p) => LotsOn && map != null && map.lots != null && LotPavementAt(map, p) >= 0;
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
            var min = railLo; var max = railHi;   // (the tile's square; GROUND 12-31: and the traced roads this tile draws past it)
            // ClipList cuts what stands at or over (band level - LaneClipBelowM)
            foreach (var b in bands) AddBand(b.a, b.b, b.c, b.d, b.y + LaneClipBelowM, min, max);
            if (lBands.Count == 0) return;
            long before = LaneClipDropped + LaneClipCut;
            lCeiling = false; lKeepSteep = true;
            try {
            { var cs = new[] { Slot.Ground, Slot.Pavement, Slot.Sidewalk, Slot.MedianBed, Slot.WalkPaver }; for (int ci = 0; ci < cs.Length; ci++) if ((RailCutMask & (1 << ci)) != 0) RailCutBucket(buckets[(int)cs[ci]], "rail:" + cs[ci]); }
            // (the kerb bucket is the faces UNDER the pavement's edge: they close the road's edge over the formation, and the lane clip drops a steep face whole, which opened the edge beside the corridor: left alone)
            if ((RailCutMask & 32) != 0) RailCutBucket(bankBucket, "rail:banks");
            // a yard's or a lot's slab (drawn in the junction slab's driving-surface slots) standing over the formation, where the map has
            // no road near: cut too. A lane is never cut.
            lBands.Clear(); foreach (var l in lGrid.Values) l.Clear();
            foreach (var b in bands) if (b.yard) AddBand(b.a, b.b, b.c, b.d, b.y + LaneClipBelowM, min, max);
            if (lBands.Count > 0)
                for (int si = 0; si < buckets.Length; si++)
                    if (RoadSlot(si, out int prof, out _) && prof == JunctionProfile)
                    {
                        // (ROADS-1B) with PSX_CITY_ONEPAVE a road's plain asphalt lies in this slot too: what the cut would take inside
                        // the roads' plan (railK) is kept and put back, as for the ground; a yard's or a lot's slab outside it is cut as before
                        if (OnePaveOn) { long k0 = RailKeptTris; RailCutBucket(buckets[si], "rail:yard slab"); OpYardKeptTris += RailKeptTris - k0; OpYardNote(bands, RailKeptTris - k0); }
                        else ClipBucket(buckets[si], "rail:yard slab");
                    }
            } finally { lKeepSteep = false; }
            RailCutTris += LaneClipDropped + LaneClipCut - before;
            lBands.Clear(); foreach (var l in lGrid.Values) l.Clear();
            railGroundGathered = false; railRoadGathered = false;
        }

        /// <summary>(RAIL-1217, the owner: rails "should just maintain size and go through the roads, islands, etc") THE CROSSING'S PANELS GO THROUGH
        /// WHAT STANDS OVER THEM: every raised surface and every kerb face of the tile inside a panel's plan, standing over the rails, is
        /// cut out of it along the panel's edges (upright faces too), the strip along the road's edge with it. The panels close the plan.
        /// Driving surfaces are never touched.</summary>
        static void RailCutThrough(List<CityRail.Band> bands)
        {
            OpCrossNote(bands);   // (ROADS-1B) where the level crossings are (tools)
            var keep = new List<int>(); var o = tileOrigin;
            // (RAIL-1219, slide 8: "curbs go over tracks") THE STREET'S KERB IS ON THE STRUCTURE MESH (CityMeshes.Walks draws its face and top
            // there): it was in none of the buckets cut here, so it stood 0.15 m over the rails through the panels and across the bed's
            // first metre. Now it is cut with the rest (inside a band, standing over the rails, at most 1.2 m over them: a deck's girders
            // overhead are far above that)
            var cs = new[] { buckets[(int)Slot.Ground], buckets[(int)Slot.Pavement], buckets[(int)Slot.Sidewalk], buckets[(int)Slot.MedianBed], buckets[(int)Slot.WalkPaver], kerbBucket, bankBucket, CityRail.Fix19 ? structBucket : null };
            foreach (var bk in cs)
            {
                if (bk == null || bk.v.Count == 0) continue;
                for (int pass = 0; pass < 2; pass++)
                {
                    var tl = pass == 0 ? bk.t : bk.tn; if (tl == null) continue;
                    foreach (var b in bands)
                    {
                        float by = TracedOn && bk == structBucket ? b.y - 0.1f : b.y;   // (GROUND 12-31) the gutter's plate lies a finger under the rails and stayed on the panels
                        var c4 = new[] { b.a, b.b, b.c, b.d }; float ar = 0f;
                        for (int k = 0; k < 4; k++) ar += c4[k].x * c4[(k + 1) & 3].y - c4[(k + 1) & 3].x * c4[k].y;
                        if (Mathf.Abs(ar) < 0.02f) continue;
                        if (ar < 0f) { var t = c4[1]; c4[1] = c4[3]; c4[3] = t; }
                        float x0 = Mathf.Min(Mathf.Min(c4[0].x, c4[1].x), Mathf.Min(c4[2].x, c4[3].x)) - o.x, x1 = Mathf.Max(Mathf.Max(c4[0].x, c4[1].x), Mathf.Max(c4[2].x, c4[3].x)) - o.x;
                        float z0 = Mathf.Min(Mathf.Min(c4[0].y, c4[1].y), Mathf.Min(c4[2].y, c4[3].y)) - o.z, z1 = Mathf.Max(Mathf.Max(c4[0].y, c4[1].y), Mathf.Max(c4[2].y, c4[3].y)) - o.z;
                        for (int k = 0; k < 4; k++) c4[k] -= new Vector2(o.x, o.z);
                        keep.Clear(); bool changed = false; int nT = tl.Count;
                        for (int k = 0; k + 2 < nT; k += 3)
                        {
                            int i0 = tl[k], i1 = tl[k + 1], i2 = tl[k + 2]; Vector3 A = bk.v[i0], B = bk.v[i1], C = bk.v[i2];
                            bool far = Mathf.Max(A.x, Mathf.Max(B.x, C.x)) < x0 || Mathf.Min(A.x, Mathf.Min(B.x, C.x)) > x1 || Mathf.Max(A.z, Mathf.Max(B.z, C.z)) < z0 || Mathf.Min(A.z, Mathf.Min(B.z, C.z)) > z1 || Mathf.Max(A.y, Mathf.Max(B.y, C.y)) < by || Mathf.Min(A.y, Mathf.Min(B.y, C.y)) > b.y + 1.2f;
                            if (!far)
                            {
                                var ins = new List<Vector3>(3) { A, B, C };
                                for (int j = 0; j < 4 && ins.Count >= 3; j++) ins = HalfPlane(ins, c4[j], c4[(j + 1) & 3], true);
                                float yIn = float.MinValue; foreach (var v in ins) yIn = Mathf.Max(yIn, v.y);
                                far = ins.Count < 3 || RailArea3(ins) < 1e-4f || yIn < by;
                            }
                            if (far) { keep.Add(i0); keep.Add(i1); keep.Add(i2); continue; }
                            changed = true; RailThruCut++; if (b.yard) RailKerbCut++;
                            var rest = new List<Vector3>(3) { A, B, C };
                            Vector3 e0 = B - A, e1 = C - A; float d00 = Vector3.Dot(e0, e0), d01 = Vector3.Dot(e0, e1), d11 = Vector3.Dot(e1, e1), den = Mathf.Max(1e-12f, d00 * d11 - d01 * d01);
                            for (int j = 0; j < 4 && rest.Count >= 3; j++)
                            {
                                var outP = HalfPlane(rest, c4[j], c4[(j + 1) & 3], false);
                                if (outP.Count >= 3 && RailArea3(outP) > 1e-4f)
                                {
                                    int b0 = bk.v.Count;
                                    foreach (var v in outP)
                                    {
                                        var r = v - A; float d20 = Vector3.Dot(r, e0), d21 = Vector3.Dot(r, e1), w1 = (d11 * d20 - d01 * d21) / den, w2 = (d00 * d21 - d01 * d20) / den;
                                        bk.v.Add(v); bk.uv.Add(bk.uv[i0] * (1f - w1 - w2) + bk.uv[i1] * w1 + bk.uv[i2] * w2);
                                        if (bk.col != null) bk.col.Add(bk.col[i0]); if (bk.fac != null) bk.fac.Add(bk.fac[i0]);
                                    }
                                    for (int m = 1; m + 1 < outP.Count; m++) { keep.Add(b0); keep.Add(b0 + m); keep.Add(b0 + m + 1); }
                                }
                                rest = HalfPlane(rest, c4[j], c4[(j + 1) & 3], true);
                            }
                        }
                        if (changed) { tl.Clear(); tl.AddRange(keep); }
                    }
                }
            }
            railGroundGathered = false; railRoadGathered = false;
        }
        static float RailArea3(List<Vector3> p) { var s = Vector3.zero; for (int m = 1; m + 1 < p.Count; m++) s += Vector3.Cross(p[m] - p[0], p[m + 1] - p[0]); return 0.5f * s.magnitude; }
        /// <summary>Total since load (tools): triangles cut for a crossing's panels; of them (RAIL-1219) for the kerb bands at the
        /// pavement's edge.</summary>
        public static long RailThruCut, RailKerbCut;

        /// <summary>One quad of the track's earthwork (world corners) laid into the tile's ground: its grass, or its paving where the
        /// ground there is paved; the ground's world-planar texture, the ground's collider.</summary>
        const float RailPavedBankM = 1.2f;
        static void RailEarthQuad(Vector3 a, Vector3 b, Vector3 c, Vector3 d)
        {
            if (!CityRail.EarthWatched((a + b + c + d) * 0.25f)) { RailEarthQuadIn(a, b, c, d); return; }
            int t0 = railEarth[0].t.Count + railEarth[1].t.Count; RailEarthQuadIn(a, b, c, d); var m = (a + b + c + d) * 0.25f; int masked = RsMaskOn && RsMasked(m - tileOrigin) ? 1 : 0;
            Debug.Log(string.Format(System.Globalization.CultureInfo.InvariantCulture, "[earthquad] tile {0:0},{1:0} mid ({2:0.0}, {3:0.0}) y {4:0.00}/{5:0.00}/{6:0.00}/{7:0.00} a ({8:0.0}, {9:0.0}) d ({10:0.0}, {11:0.0}) tris {12} roads near {13} mask on {14} masked {15}", railTileMin.x, railTileMin.y, m.x, m.z, a.y, b.y, c.y, d.y, a.x, a.z, d.x, d.z, (railEarth[0].t.Count + railEarth[1].t.Count - t0) / 3, railKCand.Count, RsMaskOn, masked));
        }
        static void RailEarthQuadIn(Vector3 a, Vector3 b, Vector3 c, Vector3 d)
        {
            RailEarthQuads++;
            var min = railTileMin; var max = min + new Vector2(TileSize, TileSize);
            float x0 = Mathf.Min(Mathf.Min(a.x, b.x), Mathf.Min(c.x, d.x)), x1 = Mathf.Max(Mathf.Max(a.x, b.x), Mathf.Max(c.x, d.x));
            float z0 = Mathf.Min(Mathf.Min(a.z, b.z), Mathf.Min(c.z, d.z)), z1 = Mathf.Max(Mathf.Max(a.z, b.z), Mathf.Max(c.z, d.z));
            if (x1 < min.x || x0 > max.x || z1 < min.y || z0 > max.y) return;
            bool inTile = x0 >= min.x && x1 <= max.x && z0 >= min.y && z1 <= max.y;
            RailKCands(x0, z0, x1, z1);
            // (round 4) A SLOPE TAKES THE MATERIAL OF THE GROUND AT ITS TOP EDGE (no green slope in a paved lot): the map's answer 0.3 m
            // beyond the quad's highest corner; a level quad (the formation's floor) by its middle
            railEarthPaved = -1;
            {
                float yLo = Mathf.Min(Mathf.Min(a.y, b.y), Mathf.Min(c.y, d.y)), yHi = Mathf.Max(Mathf.Max(a.y, b.y), Mathf.Max(c.y, d.y));
                if (yHi - yLo > 0.15f && railMap != null)
                {
                    var cen0 = (a + b + c + d) * 0.25f;
                    var top = a.y >= yHi ? a : b.y >= yHi ? b : c.y >= yHi ? c : d;
                    var outw = new Vector2(top.x - cen0.x, top.z - cen0.z);
                    if (outw.sqrMagnitude > 1e-4f) { outw = outw.normalized * 0.3f; railEarthPaved = PavedAt(railMap, top.x + outw.x, top.z + outw.y) ? 1 : 0; }
                    // (JUNCTION-1217, slide 26) a high bank is planted, whatever the map calls the ground at its top: a stripe of paving ran
                    // down the cut under Beatties Ford Road
                    if (yHi - yLo > RailPavedBankM && CityRail.HousesClearOn) railEarthPaved = 0;
                }
            }
            if (inTile && railKCand.Count == 0)
            {
                var cen = (a + b + c + d) * 0.25f;
                bool paved = railEarthPaved >= 0 ? railEarthPaved == 1 : railMap != null && PavedAt(railMap, cen.x, cen.z);
                var o = tileOrigin;
                railEarth[paved ? 1 : 0].Up(a - o, b - o, c - o, d - o, GroundUV(paved, a.x, a.z), GroundUV(paved, b.x, b.z), GroundUV(paved, c.x, c.z), GroundUV(paved, d.x, d.z));
                return;
            }
            RailEarthTri(a, b, c, min, max); RailEarthTri(a, c, d, min, max);
        }

        /// <summary>One triangle of earth: only what lies in this tile's own square (each tile lays the earth of every corridor that reaches
        /// into it) and OUTSIDE the roads' plan; where a part ends at the roads' plan, a face from it up (or down) to what is drawn
        /// there: the road's edge is closed, nothing shows under it.</summary>
        static void RailEarthTri(Vector3 a, Vector3 b, Vector3 c, Vector2 min, Vector2 max)
        {
            float ar = (b.x - a.x) * (c.z - a.z) - (c.x - a.x) * (b.z - a.z);
            if (Mathf.Abs(ar) < 1e-4f) return;
            if (ar < 0f) { var t = b; b = c; c = t; }
            var poly = new List<Vector3>(3) { a, b, c };
            poly = HalfPlane(poly, new Vector2(min.x, min.y), new Vector2(max.x, min.y), true);
            if (poly.Count >= 3) poly = HalfPlane(poly, new Vector2(max.x, min.y), new Vector2(max.x, max.y), true);
            if (poly.Count >= 3) poly = HalfPlane(poly, new Vector2(max.x, max.y), new Vector2(min.x, max.y), true);
            if (poly.Count >= 3) poly = HalfPlane(poly, new Vector2(min.x, max.y), new Vector2(min.x, min.y), true);
            if (poly.Count < 3 || LcArea(poly) < 1e-4f) return;
            var pieces = RailOutOfK(poly);
            bool nearRoad = railKCand.Count > 0;
            // the triangle's plane (a wall's foot stands on it)
            float den = (b.x - a.x) * (c.z - a.z) - (c.x - a.x) * (b.z - a.z);
            float gx = ((b.y - a.y) * (c.z - a.z) - (c.y - a.y) * (b.z - a.z)) / den, gz = ((c.y - a.y) * (b.x - a.x) - (b.y - a.y) * (c.x - a.x)) / den;
            var o = tileOrigin;
            foreach (var pc in pieces)
            {
                if (ClipAreaOn && nearRoad && RailInRoad(pc)) { RailInRoadTrace?.Invoke(pc[0], LcArea(pc)); continue; }
                var cen = Vector3.zero; foreach (var v in pc) cen += v; cen /= pc.Count;
                bool paved = railEarthPaved >= 0 ? railEarthPaved == 1 : railMap != null && PavedAt(railMap, cen.x, cen.z);
                var bk = railEarth[paved ? 1 : 0];
                for (int m = 1; m + 1 < pc.Count; m++)
                    bk.Tri(pc[0] - o, pc[m] - o, pc[m + 1] - o, GroundUV(paved, pc[0].x, pc[0].z), GroundUV(paved, pc[m].x, pc[m].z), GroundUV(paved, pc[m + 1].x, pc[m + 1].z));
                if (!nearRoad) continue;
                for (int i = 0; i < pc.Count; i++)
                {
                    Vector3 P = pc[i], Q = pc[(i + 1) % pc.Count];
                    var dxz = new Vector2(Q.x - P.x, Q.z - P.z);
                    float len = dxz.magnitude;
                    if (len < 0.05f) continue;
                    var n = new Vector2(dxz.y, -dxz.x) / len;   // outward of an anticlockwise polygon
                    var mid = new Vector2(0.5f * (P.x + Q.x), 0.5f * (P.z + Q.z));
                    int ki = RailKAt(mid + n * 0.05f);
                    if (ki < 0) continue;
                    float fall = railK[ki].y;
                    float sP = RailRoadSideY(new Vector2(P.x, P.z) + n * 0.06f, P.y, fall), sQ = RailRoadSideY(new Vector2(Q.x, Q.z) + n * 0.06f, Q.y, fall);
                    if (Mathf.Abs(sP - P.y) < 0.03f && Mathf.Abs(sQ - Q.y) < 0.03f) continue;
                    const float lean = 0.25f;
                    Vector3 Pe = new Vector3(P.x - n.x * lean, 0f, P.z - n.y * lean), Qe = new Vector3(Q.x - n.x * lean, 0f, Q.z - n.y * lean);
                    Pe.y = a.y + gx * (Pe.x - a.x) + gz * (Pe.z - a.z); Qe.y = a.y + gx * (Qe.x - a.x) + gz * (Qe.z - a.z);
                    Vector3 Pk = new Vector3(P.x, sP > P.y ? sP - 0.012f : sP, P.z), Qk = new Vector3(Q.x, sQ > Q.y ? sQ - 0.012f : sQ, Q.z);
                    // (round 5) the face at the road's edge in the paved ground's material, never grass
                    railEarth[1].Up(Pe - o, Qe - o, Qk - o, Pk - o, GroundUV(true, Pe.x, Pe.z), GroundUV(true, Qe.x, Qe.z), GroundUV(true, Qk.x, Qk.z), GroundUV(true, Pk.x, Pk.z));
                    RailRoadFaces++;
                }
            }
        }
        /// <summary>(MEDIANS-1222) A small piece of earth with the roads' plan on every side: a chink between two of the plan's bands, under the asphalt. The old sum of a piece's
        /// area lost these with the good ones; its faces up to the road's edge would stand as a small grey triangle on the lane (Killian Farm Road).</summary>
        public static System.Action<Vector3, float> RailInRoadTrace;
        static bool RailInRoad(List<Vector3> pc)
        {
            if (LcArea(pc) > 0.5f) return false;
            for (int i = 0; i < pc.Count; i++)
            {
                Vector3 P = pc[i], Q = pc[(i + 1) % pc.Count]; var d = new Vector2(Q.x - P.x, Q.z - P.z); float len = d.magnitude; if (len < 0.02f) continue;
                if (RailKAt(new Vector2(0.5f * (P.x + Q.x), 0.5f * (P.z + Q.z)) + new Vector2(d.y, -d.x) / len * 0.05f) < 0) return false;
            }
            return true;
        }
        /// <summary>(MEDIANS-1222) What a car meets at a track's retaining wall (CityRail.Walls.cs): in the barriers' mesh, behind the drawn face.</summary>
        static void RailWallSolid(Vector2 a, Vector2 b, float a0, float a1, float b0, float b1, Vector2 outw)
        {
            var o = tileOrigin; barrierBucket.WallSloped(new Vector3(a.x - o.x, 0f, a.y - o.z), new Vector3(b.x - o.x, 0f, b.y - o.z), a0 - o.y, a1 - o.y, b0 - o.y, b1 - o.y, outw, 0f, Vector2.Distance(a, b) / 5.33f, 0f, Mathf.Max(0.05f, a1 - a0) / 5.33f);
        }
        static void RailDeckFloor(Vector3 a, Vector3 b, Vector3 c, Vector3 d)
        {
            var o = tileOrigin;
            railEarth[1].Up(a - o, b - o, c - o, d - o, GroundUV(true, a.x, a.z), GroundUV(true, b.x, b.z), GroundUV(true, c.x, c.z), GroundUV(true, d.x, d.z));
        }
        static int railEarthPaved = -1;
        /// <summary>Total since load (tools): faces laid between the earth and a road's edge.</summary>
        public static long RailRoadFaces;

        /// <summary>What is drawn just inside the roads' plan at p (the road, its median, its verge strip): its height near `near`.</summary>
        static float RailRoadSideY(Vector2 p, float near, float fall)
        {
            float g = RailDrawnSurfaceY(p, near + CityRail.CutMaxM);
            return float.IsNaN(g) ? fall : g;
        }

        /// <summary>The tile's earthwork as laid (0 the ground's grass, 1 its paving), before it goes into the ground.</summary>
        static readonly Bucket[] railEarth = { new Bucket(), new Bucket() };

        /// <summary>NO EARTH ON A LANE: the earthwork goes through the lane clip (the same bands, the same subtraction as the ground went
        /// through: whatever of it stands in a lane's plan at or over the lane's surface is cut off at the lane's edge), then into
        /// the tile's ground.</summary>
        static void RailEarthIn(CityMap map, Trims trims, Vector2 min, Vector2 max)
        {
            if (railEarth[0].v.Count == 0 && railEarth[1].v.Count == 0) return;
            // (round 4) no clip here: the earth is not laid inside the roads' plan in the first place (RailEarthTri)
            for (int k = 0; k < 2; k++)
            {
                var src = railEarth[k]; var dst = GroundBucket(k == 1);
                int o = dst.v.Count;
                dst.v.AddRange(src.v); dst.uv.AddRange(src.uv);
                for (int i = 0; i < src.t.Count; i++) dst.t.Add(src.t[i] + o);
                if (src.tn != null) { for (int i = 0; i < src.tn.Count; i++) dst.t.Add(src.tn[i] + o); src.tn.Clear(); }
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
        static float RailGroundTopY(Vector2 p, float ceiling) { railNoRoads = true; try { return RailDrawnTopY(p, ceiling, out _); } finally { railNoRoads = false; } }
        static bool railNoRoads;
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
                if (y > ceiling || (railNoRoads && railGroundPaved[idx / 3])) continue;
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
