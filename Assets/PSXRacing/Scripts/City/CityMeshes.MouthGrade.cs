using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.City
{
    // ======================================================================
    //  DRIVES-1221 round 4 (PSX_CITY_SURVEYLOTS on): every driveway's and lot
    //  entrance's mouth GRADED into one surface (MouthGrade.cs, which says how
    //  and why). This file is the tile build's side of it: which mouths reach
    //  the tile, the triangles round them out of the builder's buckets, and
    //  the graded ones back in.
    //
    //  Which mouths: the survey's (CityMeshes.SurveyLots), the game's own
    //  driveways outside the survey's coverage (CityHouses), the map's and the
    //  derived lot entrances (map.lotEntrances) - today's kick at all of them
    //  has the one cause. A mouth is graded by every tile its rectangle
    //  reaches, each its own triangles, by numbers all of them compute alike
    //  (the line model's road edge, the lattice).
    //  PSX_CITY_MOUTHGRADE=0: the mouths as the passes before left them (tools).
    // ======================================================================
    public static partial class CityMeshes
    {
        public static bool MouthGradeOn = System.Environment.GetEnvironmentVariable("PSX_CITY_MOUTHGRADE") != "0";

        public static class MouthStats
        {
            public static int mouths, notGraded, cross, noRoad; public static long inTris, outTris, hidden, ticks; public static float maxCut, maxFill, depth;
            public static void Reset() { mouths = notGraded = cross = noRoad = 0; inTris = outTris = hidden = ticks = 0; maxCut = maxFill = depth = 0f; }
            public static string Line() => $"mouths graded {mouths} (crossing a tile's border {cross}, road drawn by another tile {noRoad}), nothing to grade {notGraded}; ground triangles {inTris} -> {outTris}, hidden sheets left out {hidden}; " +
                $"mean depth {(mouths > 0 ? depth / mouths : 0f):0.0} m, largest move {maxCut:0.00} / +{maxFill:0.00} m; {ticks * 1000.0 / System.Diagnostics.Stopwatch.Frequency:0} ms";
        }

        struct MouthRec { public Vector2 F, n, t; public float hw; public int edge; public float s; public int side; public bool lot; public float[] ea, ev, ey; public float wb; }   // (ea, ev, ey set: the mouth of a road laid as one surface, its end as the surface has it)
        static readonly List<CityHouses.Driveway> mouthDrives = new List<CityHouses.Driveway>(64);
        static readonly List<MouthRec> mouthRecs = new List<MouthRec>(64);
        static readonly List<MouthGrade.Tri> mgWork = new List<MouthGrade.Tri>(4096), mgNext = new List<MouthGrade.Tri>(4096), mgIn = new List<MouthGrade.Tri>(2048), mgRoad = new List<MouthGrade.Tri>(2048);
        static readonly List<int> mgKeepT = new List<int>(4096);
        static readonly MouthGrade mouthGrader = new MouthGrade();
        /// <summary>(tools) Set: every mouth graded is written here.</summary>
        public static System.Text.StringBuilder MouthLog;
        static CityMap entIdxFor; static CityMap.LotEntrance[] entIdxOf; static Dictionary<long, List<int>> entByTile;
        /// <summary>(GROUND-143) PSX_CITY_MOUTHTOE = 1 / 0; the default is here. A mouth's grade runs on to where the slope behind the walk meets the land,
        /// and a steep one is laid as a straight grade, up to <see cref="MouthFarM"/> long (a throat is up to 17 m deep: no stall stands in it).</summary>
        public static bool MouthToeOn = System.Environment.GetEnvironmentVariable("PSX_CITY_MOUTHTOE") != "0";
        const float MouthFarM = 17f;
        static float MouthMaxM => MouthToeOn ? MouthFarM : MouthGrade.MaxDepthM;
        static float MouthReachM => MouthMaxM + 6f;
        /// <summary>The bucket index the grade gives the render-only trim (the drawn curbs, structBucket).</summary>
        const int MgStruct = 100001;

        static void MouthEntIndex(CityMap map)
        {
            if (entIdxFor == map && ReferenceEquals(entIdxOf, map.lotEntrances)) return;
            entIdxFor = map; entIdxOf = map.lotEntrances; entByTile = new Dictionary<long, List<int>>();
            if (map.lotEntrances == null) return;
            for (int i = 0; i < map.lotEntrances.Length; i++)
            {
                var en = map.lotEntrances[i]; var e = map.edges[en.edge]; var p = e.PointAt(Mathf.Clamp(en.s, 0f, e.length)); float r = e.HalfMax + MouthReachM + en.half;
                for (int tx = Mathf.FloorToInt((p.x - r) / TileSize); tx <= Mathf.FloorToInt((p.x + r) / TileSize); tx++)
                    for (int tz = Mathf.FloorToInt((p.y - r) / TileSize); tz <= Mathf.FloorToInt((p.y + r) / TileSize); tz++)
                    { long k = LotTileKey(tx, tz); if (!entByTile.TryGetValue(k, out var l)) entByTile[k] = l = new List<int>(4); l.Add(i); }
            }
        }

        static void GatherMouths(CityMap map, Vector2 min)
        {
            mouthRecs.Clear(); mouthDrives.Clear();
            var max = min + new Vector2(TileSize, TileSize);
            if (CityHouses.DrivewaysOn) CityHouses.DrivewaysNearBound(map, min - Vector2.one * MouthReachM, max + Vector2.one * MouthReachM, mouthDrives);
            void Add(Vector2 F, Vector2 n, float hw, int edge, float s, bool lot)
            {
                var e = map.edges[edge]; if (hw < 0.5f || e.ElevatedAt(s)) return;
                // its rectangle against the tile
                var t = new Vector2(-n.y, n.x); float w = hw + MouthGrade.WingM + 0.2f; float x0 = float.MaxValue, x1 = float.MinValue, z0 = float.MaxValue, z1 = float.MinValue;
                for (int k = 0; k < 4; k++) { var q = F + n * (k < 2 ? -1f : MouthMaxM) + t * ((k & 1) == 0 ? -w : w); x0 = Mathf.Min(x0, q.x); x1 = Mathf.Max(x1, q.x); z0 = Mathf.Min(z0, q.y); z1 = Mathf.Max(z1, q.y); }
                if (x1 < min.x || x0 > max.x || z1 < min.y || z0 > max.y) return;
                foreach (var m in mouthRecs) if (m.edge == edge && Mathf.Abs(m.s - s) < 1.0f && Vector2.Dot(m.n, n) > 0.5f && Mathf.Abs(m.hw - hw) < 1.5f) return;   // the same mouth from two lists
                int side = Vector2.Dot(n, LineModel.SectionLeft(e, s)) > 0f ? 1 : -1;
                mouthRecs.Add(new MouthRec { F = F, n = n, t = t, hw = hw, edge = edge, s = s, side = side, lot = lot });
            }
            foreach (var d in mouthDrives)
            {
                if (d.toLot) continue; if (TracedOn && OlTraced(map, d.foot)) { OlTracedDriveMouth(map, d); continue; }   // (GROUND 12-31)
                Add(d.foot, d.nrm, 0.5f * (d.quad[1] - d.quad[0]).magnitude, d.edge, d.s, false);
            }
            if (TracedOn) OlTracedMouths(map, min, max);   // (GROUND 12-31)
            if (map.lotEntrances == null || !LotsOn) return;
            MouthEntIndex(map);
            int tx0 = Mathf.RoundToInt(min.x / TileSize), tz0 = Mathf.RoundToInt(min.y / TileSize);
            if (!entByTile.TryGetValue(LotTileKey(tx0, tz0), out var el)) return;
            foreach (int i in el)
            {
                if (LotEntHiddenEntrance(map, i)) continue;
                var en = map.lotEntrances[i]; var e = map.edges[en.edge]; float s = Mathf.Clamp(en.s, 0f, e.length);
                LineModel.Extents(e, s, out float eM, out float eP); var n = LineModel.SectionLeft(e, s) * en.side;
                if (TracedOn && OlTraced(map, e.PointAt(s) + n * (en.side > 0 ? eP : eM))) continue;   // (GROUND 12-31) an old way in beside a road laid as the survey drew it is not paved, so no slope is laid for it either (a patch of asphalt ended in the lawn: Tryon S 5,697 and S 5,753, Albemarle S 800)
                Add(e.PointAt(s) + n * (en.side > 0 ? eP : eM), n, en.half, en.edge, s, true);
            }
        }

        /// <summary>(GROUND-143) How far out the slope laid behind the walk meets the land: a lot entrance's throat by its own rule (LotEntRamp), a
        /// driveway's bank at the fill's slope, down or up. Of the line model and the land alone: every tile gets the same.</summary>
        static float MouthToe(CityMap map, CityMap.Edge e, in MouthRec r, MouthGrade.Mouth m)
        {
            float toe = 0f, v0 = m.walkBack > 0f ? m.walkBack : 0.3f;
            for (int q = -1; q <= 1; q++)
            {
                float a = q * r.hw; MouthGrade.ModelEdge(m, a, out double ev, out double ey); var s0 = r.F + r.t * a + r.n * ((float)ev + v0); float y0 = (float)ey + (m.walkBack > 0f ? 0.02f * m.walkBack : 0f);
                float sh = 0f, cf = 0f, sl = RoadsideRules.CityFillSlope; bool up = LatticeY(map, s0.x, s0.y) > y0;
                if (r.lot) { float want = float.NaN; LotEntRamp(map, s0, r.n, y0, LotEntRampMaxM, ref sh, ref cf, ref want); if (!float.IsNaN(want)) sl = Mathf.Abs(want); }
                for (float d = 0.25f; d <= LotEntRampMaxM; d += 0.25f)
                {
                    float fall = sh > 0f ? 0.5f * sl * Mathf.Min(d, sh) + sl * Mathf.Max(0f, d - sh) : sl * d, land = LatticeY(map, s0.x + r.n.x * d, s0.y + r.n.y * d);
                    if (up ? y0 + fall >= land : y0 - fall <= land) { if (d > 0.3f) toe = Mathf.Max(toe, v0 + d + 0.25f); break; }
                }
            }
            return toe;
        }

        /// <summary>Is the bucket one of the ground's (the grade moves it)? The road's own slots are read; a lot's asphalt
        /// lies in one of them, on the lattice.</summary>
        static bool MouthGroundSlot(int s) => s == (int)Slot.Ground || s == (int)Slot.Pavement || s == (int)Slot.Sidewalk || s == (int)Slot.WalkPaver || s == (int)Slot.MedianBed;

        /// <summary>True where this tile's mouths were graded (their sheets changed after the road weld).</summary>
        static bool GradeMouths(CityMap map, Trims trims, TileMeshes tm, Vector2 min)
        {
            if (!SurveyLotsOn || !MouthGradeOn) return false;
            int before = MouthStats.mouths;
            long clk = System.Diagnostics.Stopwatch.GetTimestamp();
            GatherMouths(map, min);
            if (mouthRecs.Count == 0) return false;
            var o = tm.origin; var o2 = new Vector2(o.x, o.z);
            // the mouths' rectangles on an 8 m grid of the tile and a margin
            const float Cell = 8f; const int Mg = 4; int N = (int)(TileSize / Cell) + 2 * Mg; var hit = new bool[N * N];
            foreach (var m in mouthRecs)
            {
                float w = m.hw + MouthGrade.WingM + 0.2f; float x0 = float.MaxValue, x1 = float.MinValue, z0 = float.MaxValue, z1 = float.MinValue;
                for (int k = 0; k < 4; k++) { var q = m.F - o2 + m.n * (k < 2 ? -3.5f : MouthMaxM) + m.t * ((k & 1) == 0 ? -w : w); x0 = Mathf.Min(x0, q.x); x1 = Mathf.Max(x1, q.x); z0 = Mathf.Min(z0, q.y); z1 = Mathf.Max(z1, q.y); }
                for (int gz = Mathf.Max(0, Mathf.FloorToInt(z0 / Cell) + Mg); gz <= Mathf.Min(N - 1, Mathf.FloorToInt(z1 / Cell) + Mg); gz++)
                    for (int gx = Mathf.Max(0, Mathf.FloorToInt(x0 / Cell) + Mg); gx <= Mathf.Min(N - 1, Mathf.FloorToInt(x1 / Cell) + Mg); gx++) hit[gz * N + gx] = true;
            }
            mgWork.Clear(); mgRoad.Clear();
            for (int bi = 0; bi < buckets.Length; bi++)
            {
                bool ground = MouthGroundSlot(bi), road = !ground && RoadSlot(bi, out _, out _);
                if (ground || road) MouthTake(map, buckets[bi], bi, road, hit, N, Mg, Cell, o);
            }
            MouthTake(map, structBucket, MgStruct, false, hit, N, Mg, Cell, o);
            if (mgWork.Count > 0)
            {
                var max = new Vector2(TileSize, TileSize);
                foreach (var r in mouthRecs)
                {
                    var e = map.edges[r.edge]; var m = new MouthGrade.Mouth { F = r.F - o2, n = r.n, t = r.t, hw = r.hw, lotBackSlot = (int)Slot.Pavement, firstRoadSlot = (int)Slot.RoadFirst };
                    if (r.ea != null) { m.walkBack = r.wb; m.ea = r.ea; m.ev = r.ev; m.ey = r.ey; }
                    else { m.walkBack = Mathf.Max(PlannedWalkW(map, e, r.side, r.s), TodayWalkW(map, e, r.side)); MouthEdge(map, trims, e, r, m, o2); }
                    m.land = (a, v) => { var q = r.F + r.n * v + r.t * a; return LatticeY(map, q.x, q.y); };
                    // a building in the way: the grade ends short of it
                    float md = MouthMaxM;
                    for (float v = MouthGrade.MinDepthM; v <= MouthMaxM; v += 1f)
                        if (!map.FootprintClear(r.F + r.n * v, 0.8f + 0.5f * r.hw) || CityHouses.ProcBuildingNear(map, r.F + r.n * v, 0.8f)) { md = v - 0.5f; break; }
                    // another road's pavement in the way: short of its verge
                    float yR = r.ey != null ? r.ey[r.ey.Length / 2] : e.YAt(r.s); for (float v = MouthGrade.MinDepthM; v <= md; v += 1f) if (OnPavement(map, trims, r.F + r.n * v, yR, r.edge, r.edge)) { md = v - 2f; break; }
                    m.maxDepth = md;
                    if (MouthToeOn) { m.limit = MouthFarM; m.steepOn = true; m.toe = MouthToe(map, e, r, m); }
                    float w = r.hw + MouthGrade.WingM + 0.1f;
                    for (int k = 0; k < 4; k++) { var q = m.F + r.n * (k < 2 ? -0.2f : 9f) + r.t * ((k & 1) == 0 ? -w : w); if (q.x < 0f || q.y < 0f || q.x > max.x || q.y > max.y) m.crossTile = true; }
                    // what reaches its rectangle, and the road beside it
                    mgIn.Clear(); mgNext.Clear(); var c = m.F + r.n * (0.5f * MouthMaxM); float rr = 0.5f * MouthMaxM + w + 1f;
                    foreach (var T in mgWork) if (MouthNear(T, c, rr)) mgIn.Add(T); else mgNext.Add(T);
                    if (mgIn.Count == 0) continue;
                    int nIn = mgIn.Count; float rw = w + 4f;
                    foreach (var T in mgRoad) if (MouthNear(T, m.F, rw)) mgIn.Add(T);
                    int n0 = mgNext.Count;
                    mouthGrader.lap = SeamLapOn; mouthGrader.trace = MouthLog != null; mouthGrader.traced = "";
                    bool done = mouthGrader.Grade(m, mgIn, mgNext);
                    if (MouthLog != null) MouthLog.AppendLine($"mouth at {r.F.x:0.0},{r.F.y:0.0} out {r.n.x:0.00},{r.n.y:0.00} half {r.hw:0.0} e{r.edge} s {r.s:0.0} {(r.lot ? "lot" : "drive")}: graded {done}, depth {mouthGrader.depth:0.0} of {md:0.0}, walk back {m.walkBack:0.0}, over a tile's edge {m.crossTile}, {mouthGrader.note}{mouthGrader.traced}");
                    if (!done) { MouthStats.notGraded++; continue; }
                    // the road was read, not changed: its triangles come back out of the list
                    int wr = n0; for (int k = n0; k < mgNext.Count; k++) if (mgNext[k].kind != 3) mgNext[wr++] = mgNext[k];
                    mgNext.RemoveRange(wr, mgNext.Count - wr);
                    mgWork.Clear(); mgWork.AddRange(mgNext);
                    MouthStats.mouths++; MouthStats.inTris += nIn; MouthStats.outTris += wr - n0; MouthStats.hidden += mouthGrader.hidden; MouthStats.depth += mouthGrader.depth;
                    if (m.crossTile) MouthStats.cross++; if (!mouthGrader.roadDrawn) MouthStats.noRoad++;
                    MouthStats.maxCut = Mathf.Min(MouthStats.maxCut, mouthGrader.maxCut); MouthStats.maxFill = Mathf.Max(MouthStats.maxFill, mouthGrader.maxFill);
                }
                // back into the buckets
                mgVert.Clear(); mgVertN.Clear();
                foreach (var T in mgWork)
                {
                    var bk = T.slot == MgStruct ? structBucket : buckets[T.slot]; var nT = Vector3.Cross(T.b - T.a, T.c - T.a).normalized;
                    int i0 = MouthVert(bk, T.slot, T.a, T.ua, nT), i1 = MouthVert(bk, T.slot, T.b, T.ub, nT), i2 = MouthVert(bk, T.slot, T.c, T.uc, nT);
                    bk.t.Add(i0); bk.t.Add(i1); bk.t.Add(i2);
                }
                mgVert.Clear(); mgVertN.Clear();
            }
            MouthStats.ticks += System.Diagnostics.Stopwatch.GetTimestamp() - clk;
            return MouthStats.mouths > before;
        }
        /// <summary>The road weld once more after the grade (it cuts the lots' asphalt again). PSX_CITY_MOUTHWELD=0: not (tools).</summary>
        static readonly bool MouthWeldOn = System.Environment.GetEnvironmentVariable("PSX_CITY_MOUTHWELD") != "0";

        static readonly Dictionary<(int, Vector3, Vector2), int> mgVert = new Dictionary<(int, Vector3, Vector2), int>(4096); static readonly List<(int v, Vector3 n)> mgVertN = new List<(int v, Vector3 n)>(4096);
        /// <summary>A vertex of the graded triangles, shared where place and texture are one and the faces lie within 10 degrees
        /// (three of its own a triangle was three times the vertices, and every triangle shaded flat).</summary>
        static int MouthVert(Bucket bk, int slot, Vector3 p, Vector2 uv, Vector3 n)
        {
            var key = (slot, p, uv); if (mgVert.TryGetValue(key, out int at) && Vector3.Dot(mgVertN[at].n, n) > 0.985f) return mgVertN[at].v;
            int v = bk.v.Count; bk.v.Add(p); bk.uv.Add(uv);
            if (bk.col != null) bk.col.Add(Bucket.Tint); if (bk.fac != null) bk.fac.Add(Vector4.zero);
            mgVert[key] = mgVertN.Count; mgVertN.Add((v, n)); return v;
        }

        /// <summary>The road's edge by the line model round a mouth, in its frame (along increasing).</summary>
        static void MouthEdge(CityMap map, Trims trims, CityMap.Edge e, in MouthRec r, MouthGrade.Mouth m, Vector2 o2)
        {
            int na = Mathf.CeilToInt((r.hw + MouthGrade.WingM + 1f) / 0.25f); var tan = e.TangentAt(r.s); float dir = Vector2.Dot(tan, r.t) >= 0f ? 1f : -1f;
            var ea = new List<float>(2 * na + 1); var ev = new List<float>(2 * na + 1); var ey = new List<float>(2 * na + 1);
            for (int i = -na; i <= na; i++)
            {
                float s = r.s + dir * i * 0.25f; if (s < 0f || s > e.length) continue;
                LineModel.Extents(e, s, out float eM, out float eP); var q = e.PointAt(s) + LineModel.SectionLeft(e, s) * (r.side > 0 ? eP : -eM) - r.F;
                float a = Vector2.Dot(q, r.t), v = Vector2.Dot(q, r.n); if (ea.Count > 0 && a <= ea[ea.Count - 1] + 0.02f) continue;
                ea.Add(a); ev.Add(v); ey.Add(e.YAt(s) + MtDy(map, trims, e, s, r.side > 0 ? 1f : 0f));
            }
            m.ea = ea.ToArray(); m.ev = ev.ToArray(); m.ey = ey.ToArray();
        }

        static bool MouthNear(in MouthGrade.Tri T, Vector2 c, float r) =>
            Mathf.Min(T.a.x, Mathf.Min(T.b.x, T.c.x)) < c.x + r && Mathf.Max(T.a.x, Mathf.Max(T.b.x, T.c.x)) > c.x - r &&
            Mathf.Min(T.a.z, Mathf.Min(T.b.z, T.c.z)) < c.y + r && Mathf.Max(T.a.z, Mathf.Max(T.b.z, T.c.z)) > c.y - r;

        /// <summary>The bucket's triangles over a marked cell: out of it into the grade's list (the road's own: copied, to
        /// be read).</summary>
        static void MouthTake(CityMap map, Bucket bk, int slot, bool road, bool[] hit, int N, int Mg, float cell, Vector3 o)
        {
            if (bk == null || bk.t.Count == 0) return;
            var tl = bk.t; bool taken = false; mgKeepT.Clear(); bool lotSlot = road && slot < (int)Slot.Sidewalk && !(MouthLaneOn && RoadSlot(slot, out int pfM, out _) && pfM != JunctionProfile);
            for (int k = 0; k + 2 < tl.Count; k += 3)
            {
                int i0 = tl[k], i1 = tl[k + 1], i2 = tl[k + 2]; Vector3 a = bk.v[i0], b = bk.v[i1], c = bk.v[i2];
                int gx0 = Mathf.Clamp(Mathf.FloorToInt(Mathf.Min(a.x, Mathf.Min(b.x, c.x)) / cell) + Mg, 0, N - 1), gx1 = Mathf.Clamp(Mathf.FloorToInt(Mathf.Max(a.x, Mathf.Max(b.x, c.x)) / cell) + Mg, 0, N - 1);
                int gz0 = Mathf.Clamp(Mathf.FloorToInt(Mathf.Min(a.z, Mathf.Min(b.z, c.z)) / cell) + Mg, 0, N - 1), gz1 = Mathf.Clamp(Mathf.FloorToInt(Mathf.Max(a.z, Mathf.Max(b.z, c.z)) / cell) + Mg, 0, N - 1);
                bool near = false; for (int gz = gz0; gz <= gz1 && !near; gz++) for (int gx = gx0; gx <= gx1; gx++) if (hit[gz * N + gx]) { near = true; break; }
                byte kind = 1; bool take = near;
                if (near)
                {
                    bool onLand = slot != MgStruct && MouthOnLand(map, a + o) && MouthOnLand(map, b + o) && MouthOnLand(map, c + o);
                    if (slot == MgStruct)
                    {
                        // the drawn curbs only: nothing that stands (a mast's foot, a pier, a girder)
                        float yR = LatticeY(map, a.x + o.x, a.z + o.z); kind = 2;
                        take = Mathf.Max(a.y, Mathf.Max(b.y, c.y)) < yR + 0.75f && Mathf.Max(a.y, Mathf.Max(b.y, c.y)) - Mathf.Min(a.y, Mathf.Min(b.y, c.y)) < 0.3f;
                    }
                    else if (road) { if (lotSlot && onLand) kind = 0; else if (lotSlot && MouthThroat(map, (a + b + c) / 3f + o)) kind = 1; else { kind = 3; take = false; mgRoad.Add(MouthTri(bk, i0, i1, i2, slot, 3)); } }
                    else kind = (byte)(onLand && (slot == (int)Slot.Ground || slot == (int)Slot.Pavement) ? 0 : 1);
                }
                if (take) { mgWork.Add(MouthTri(bk, i0, i1, i2, slot, kind)); taken = true; }
                else { mgKeepT.Add(i0); mgKeepT.Add(i1); mgKeepT.Add(i2); }
            }
            if (taken) { tl.Clear(); tl.AddRange(mgKeepT); }
        }

        /// <summary>The asphalt behind a lot entrance's walk (its throat, <see cref="LotEntThroatBucket"/>): a strip of the ground laid
        /// in the lots' slot over the lattice, not the road's pavement - read as road it stayed a 7 cm step at the walk's back.</summary>
        static bool MouthThroat(CityMap map, Vector3 w)
        {
            Bucket none = null; if (!LotEntThroatBucket(map, w, ref none) && !(SoftEdgeOn && StripLotAt(map, new Vector2(w.x, w.z)) == 1)) return false;
            var q = new Vector2(w.x, w.z);
            foreach (var rec in fanFloors) if (rec.ring != null && q.x >= rec.x0 && q.x <= rec.x1 && q.y >= rec.z0 && q.y <= rec.z1 && InRing(rec.ring, q)) return false;   // a junction's own
            return true;
        }

        /// <summary>(LANES 12-26) A lot's asphalt and a throat lie in the junctions' slots, a street's own strips never do. Where a street runs wider than the lots'
        /// plan knows, its outer strip lay "in a lot" and was taken for a throat: the drawn edge was read at its inner side and the gutter plate on it cut away in
        /// wedges (Little Rock Road, east curb). PSX_CITY_MOUTHLANE=1 (off: the tiles as before).</summary>
        static readonly bool MouthLaneOn = System.Environment.GetEnvironmentVariable("PSX_CITY_MOUTHLANE") == "1";

        static bool MouthOnLand(CityMap map, Vector3 w) => Mathf.Abs(w.y - LatticeY(map, w.x, w.z)) < 0.004f;
        static MouthGrade.Tri MouthTri(Bucket bk, int i0, int i1, int i2, int slot, byte kind) =>
            new MouthGrade.Tri { a = bk.v[i0], b = bk.v[i1], c = bk.v[i2], ua = bk.uv[i0], ub = bk.uv[i1], uc = bk.uv[i2], slot = slot, kind = kind };
    }
}
