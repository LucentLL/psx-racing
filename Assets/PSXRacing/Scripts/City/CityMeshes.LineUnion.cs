using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.City
{
    // ======================================================================
    //  ROAD LINES 12-04: THE LINE UNION (owner 12-04: "I still see stray road lines. I see merging roads where
    //  road lines don't make sense, that would never pass DOT"; 11-03: "a driver cannot merge through a solid
    //  line ... roads that intersect should meet at dashed line").
    //
    //  PAINT ONLY. Every road ribbon paints its lines from texture columns (EmitRibbon: one quad, U 0..1 across, or
    //  a row of strips). This pass is their ONE LAST STAGE: it runs once at the end of a tile's build, after every
    //  emitter and LaneClip, before the meshes are made, over the ribbon triangles of every driving-surface slot. A
    //  triangle whose U crosses a line column and that lies near ANOTHER road is cut, in U, at the column's
    //  boundaries and, along the road, every 0.9 m (the UVs are carried by the triangle's own barycentrics: nothing
    //  moves, no texel stretches). PASS 1 records every solid paint piece (an edge line, a one-way's yellow edge) of
    //  every ribbon on the tile; PASS 2 judges each piece against the line model of every other road there and
    //  against that road's DRAWN solid paint from pass 1:
    //    FOREIGN  it lies inside a travelled lane of another drawn road at its level (more than 0.45 m in from
    //             both of that lane's own lines; not on a branch's clipped stretch or a zone's cut): not drawn (the
    //             piece takes the texture's paint-free band).
    //    SEAM     a SOLID line of a one-way road with the pavement of another one-way road travelling the same way
    //             right beyond it (0.8 m), at its level (0.3 m), and that road's own drawn solid line ON it (within
    //             0.7 m): one line for two. MUTCD 3B.04 / 3B.09: the lesser road's (fewer lanes; a link) goes, the
    //             greater road's becomes the DOTTED WHITE extension line (0.9 m marks, 2.7 m gaps; the edge line's
    //             own width and texels, a yellow edge's marks drawn from the white edge column).
    //    OPEN     the same, but that road has no drawn solid line within 4 m and its TRAVELLED LANE lies 1.5 m
    //             beyond: an open merge path (its lane runs on into this road's through this line: Wendover). The
    //             line becomes the dotted white extension line. PSX_CITY_LINEUNION_OPEN=0: not.
    //    Kept: two lines 0.7 - 4 m apart (a gore's V: the solid channelizing lines to the nose), every lane line,
    //             every line with no other road beside it.
    //  Lane graph, pavement, heights, kerbs and junction outlines are not touched: only U of paint pieces.
    //  DEFAULT OFF: PSX_CITY_LINEUNION=1 builds it (LAB row "LINE UNION"); unset or 0 = the paint as it was.
    // ======================================================================
    public static partial class CityMeshes
    {
        /// <summary>A debug dump of every judged piece within LuDebugR of LuDebugAt (null: off).</summary>
        public static System.Text.StringBuilder LuDebug; public static Vector2 LuDebugAt, LuDebugAt2 = new Vector2(1e9f, 1e9f); public static float LuDebugR = 40f;
        public static bool LuDbg(Vector2 p) => LuDebug != null && ((p - LuDebugAt).sqrMagnitude < LuDebugR * LuDebugR || (p - LuDebugAt2).sqrMagnitude < LuDebugR * LuDebugR);
        static int luWhyF;
        /// <summary>A solid line with a same-way road's TRAVELLED LANE right beyond it and no line of that road within
        /// 4 m (an open merge path: Wendover) is dotted too. PSX_CITY_LINEUNION_OPEN=0: not (r3 without the lane test
        /// dotted a gore's channelizing line at fwy n2948).</summary>
        public static bool LuOpenOn = System.Environment.GetEnvironmentVariable("PSX_CITY_LINEUNION_OPEN") != "0";
        /// <summary>DEFAULT OFF (12-04: NOT MET at 18 of the 24 pictured places, see HANDOFF): PSX_CITY_LINEUNION=1 builds it.</summary>
        /// <summary>PSX_CITY_LINEUNION_OWNER=0: no owner pass (the paint pass alone, as round 1).</summary>
        public static bool LuOwnerOn = System.Environment.GetEnvironmentVariable("PSX_CITY_LINEUNION_OWNER") != "0";
        public static bool LineUnionOn = System.Environment.GetEnvironmentVariable("PSX_CITY_LINEUNION") == "1";
        public const float LuStepM = 0.9f, LuLaneInM = 0.45f, LuLevelM = 1.0f, LuSeamLevelM = 0.3f, LuSeamProbeM = 0.8f;
        /// <summary>Totals since load: ribbon triangles looked at, cut; paint pieces blanked as FOREIGN, as the lesser
        /// side of a SEAM, dotted as an OPEN path (LuAcross); pieces turned to dotted (marks kept, gaps blanked); triangles added; ms.</summary>
        public static long LuTested, LuCut, LuForeign, LuSeamLesser, LuAcross, LuDotMarks, LuDotGaps, LuTrisAdded;
        public static double LuMs;
        /// <summary>The last tile's: paint metres changed by kind (for the census).</summary>
        public static float LuTileForeignM, LuTileSeamM, LuTileAcrossM;

        /// <summary>The ribbon spans of the tile under build (every build, tap or not): slot, first vertex, end, edge.</summary>
        static readonly List<(int slot, int v0, int v1, int edge)> luSpans = new List<(int, int, int, int)>(1024);
        static void LuBegin() { luSpans.Clear(); }
        static void LuSpan(int slot, int v0, int v1, int edge) { if (v1 > v0) luSpans.Add((slot, v0, v1, edge)); }

        /// <summary>(roads 11-30) For the checks: a ramp's arc lies in a merge zone's cut (no ribbon is drawn there).</summary>
        public static bool ZoneCutAt(CityMap.Edge e, float s) => ZoneCutOwner(e, s) != null;

        // the polygon scratch: positions and UVs
        sealed class LuPoly { public readonly List<Vector3> p = new List<Vector3>(8); public readonly List<Vector2> uv = new List<Vector2>(8); public void Clear() { p.Clear(); uv.Clear(); } }
        static readonly Stack<LuPoly> luPool = new Stack<LuPoly>();
        static LuPoly LuNew() { var q = luPool.Count > 0 ? luPool.Pop() : new LuPoly(); q.Clear(); return q; }
        static void LuFree(LuPoly q) { luPool.Push(q); }
        static readonly List<LuPoly> luA = new List<LuPoly>(32), luB = new List<LuPoly>(32);
        static readonly List<(LuPoly poly, int col, int act)> luPieces = new List<(LuPoly, int, int)>(64);
        static readonly HashSet<int> luSegs = new HashSet<int>(), luNb = new HashSet<int>();
        static readonly List<int> luNbList = new List<int>(16), luPk = new List<int>(64);
        static readonly List<LineModel.LineAt> luLines = new List<LineModel.LineAt>(16);
        const int ActKeep = 0, ActBlank = 1, ActWhite = 2;

        /// <summary>Split a polygon by f(vertex) = value - cut: the part below into lo, the part at or above into hi.</summary>
        static void LuSplit(LuPoly src, bool byV, float cut, LuPoly lo, LuPoly hi)
        {
            int n = src.p.Count;
            for (int i = 0; i < n; i++)
            {
                int j = (i + 1) % n;
                float fi = (byV ? src.uv[i].y * RoadVTile : src.uv[i].x) - cut, fj = (byV ? src.uv[j].y * RoadVTile : src.uv[j].x) - cut;
                if (fi < 0f) { lo.p.Add(src.p[i]); lo.uv.Add(src.uv[i]); } else { hi.p.Add(src.p[i]); hi.uv.Add(src.uv[i]); }
                if ((fi < 0f) != (fj < 0f))
                {
                    float t = fi / (fi - fj);
                    var pp = Vector3.Lerp(src.p[i], src.p[j], t); var uu = Vector2.Lerp(src.uv[i], src.uv[j], t);
                    lo.p.Add(pp); lo.uv.Add(uu); hi.p.Add(pp); hi.uv.Add(uu);
                }
            }
        }

        /// <summary>The nearest station of F to q over the segments the triangle's query returned (luPk), or all of F's.</summary>
        static bool LuProject(CityMap.Edge F, Vector2 q, out float s, out float lat)
        {
            s = 0f; lat = 0f; float best = float.MaxValue;
            bool any = false;
            for (int i = 0; i < luPk.Count; i++)
            {
                int pk = luPk[i];
                if ((pk >> 12) != F.index) continue;
                any = true;
                int k = pk & 0xFFF;
                if (k + 1 >= F.pts.Length) continue;
                var a = F.pts[k]; var ab = F.pts[k + 1] - a; float l2 = ab.sqrMagnitude;
                if (l2 < 1e-8f) continue;
                float t = Mathf.Clamp01(Vector2.Dot(q - a, ab) / l2);
                float d = (a + ab * t - q).sqrMagnitude;
                if (d < best) { best = d; s = F.s[k] + t * Mathf.Sqrt(l2); }
            }
            if (!any)
                for (int k = 0; k + 1 < F.pts.Length; k++)
                {
                    var a = F.pts[k]; var ab = F.pts[k + 1] - a; float l2 = ab.sqrMagnitude;
                    if (l2 < 1e-8f) continue;
                    float t = Mathf.Clamp01(Vector2.Dot(q - a, ab) / l2);
                    float d = (a + ab * t - q).sqrMagnitude;
                    if (d < best) { best = d; s = F.s[k] + t * Mathf.Sqrt(l2); }
                }
            if (best == float.MaxValue) return false;
            var tg = F.TangentAt(s); var p = F.PointAt(s);
            float lon = Vector2.Dot(q - p, tg);
            if (Mathf.Abs(lon) > 0.75f) return false;   // off the edge's end
            lat = Vector2.Dot(q - p, new Vector2(-tg.y, tg.x));
            return true;
        }

        /// <summary>LineModel.LinesAt, cached per tile at 0.5 m stations (a taper moves a line 5 mm in 0.25 m).</summary>
        static readonly Dictionary<long, LineModel.LineAt[]> luLinesCache = new Dictionary<long, LineModel.LineAt[]>(4096);
        static LineModel.LineAt[] LuLinesAt(CityMap.Edge F, float s)
        {
            int q = Mathf.RoundToInt(s * 2f);
            long key = ((long)F.index << 32) ^ (uint)q;
            if (luLinesCache.TryGetValue(key, out var arr)) return arr;
            LineModel.LinesAt(F, Mathf.Clamp(q * 0.5f, 0f, F.length), luLines);
            arr = luLines.ToArray();
            luLinesCache[key] = arr;
            return arr;
        }
        static bool LuDrawnAt(CityMap.Edge F, Trims trims, float s) =>
            s >= trims.atA[F.index] - 0.05f && s <= F.length - trims.atB[F.index] + 0.05f;

        /// <summary>The rank of a road where two run together: lanes first, then a mainline over a link, then the index.</summary>
        static bool LuGreater(CityMap.Edge E, CityMap.Edge F)
        {
            if (E.lanes != F.lanes) return E.lanes > F.lanes;
            if (E.link != F.link) return !E.link;
            if (E.cls != F.cls) return E.cls < F.cls;
            return E.index < F.index;
        }

        public const float LuAbutM = 0.7f, LuOpenM = 4f, LuSustainM = 8f;
        /// <summary>Pass 1's solid paint pieces of every ribbon on the tile: 1 m cells of (owner, plan centre).</summary>
        static readonly Dictionary<long, List<(int owner, Vector2 p)>> luPaint = new Dictionary<long, List<(int, Vector2)>>(1024);
        static readonly Stack<List<(int, Vector2)>> luPaintPool = new Stack<List<(int, Vector2)>>();
        static void LuPaintAdd(int owner, Vector2 p)
        {
            long k = ((long)Mathf.FloorToInt(p.x) << 32) ^ (uint)Mathf.FloorToInt(p.y);
            if (!luPaint.TryGetValue(k, out var l)) luPaint[k] = l = luPaintPool.Count > 0 ? luPaintPool.Pop() : new List<(int, Vector2)>(4);
            l.Add((owner, p));
        }
        /// <summary>(pass 2) broken-line pieces: 1 m cells of (owner, slot*64+column, plan centre).</summary>
        static readonly Dictionary<long, List<(int owner, int col, Vector2 p)>> luDash = new Dictionary<long, List<(int, int, Vector2)>>(1024);
        public const float LuDupeM = 1.3f;
        /// <summary>PSX_CITY_LINEUNION_DUPES=1: the same-road duplicate rule. OFF by default: it never fired at the 36 pictured
        /// places, and with it on the line gate's lane-drop SHIFT and painted-line KINK rose (lines converging in a
        /// taper are within 1.3 m and one was cut off).</summary>
        public static bool LuDupesOn = System.Environment.GetEnvironmentVariable("PSX_CITY_LINEUNION_DUPES") == "1";
        public static long LuDupes;
        static void LuDashAdd(int owner, int col, Vector2 p)
        {
            long k = ((long)Mathf.FloorToInt(p.x) << 32) ^ (uint)Mathf.FloorToInt(p.y);
            if (!luDash.TryGetValue(k, out var l)) luDash[k] = l = new List<(int, int, Vector2)>(4);
            l.Add((owner, col, p));
        }
        /// <summary>A broken line of the same road, in another column, within LuDupeM: two broken lines for one lane
        /// boundary. The lower column (texture order) stays; this one goes if its column is the higher.</summary>
        static bool LuDupe(int owner, int col, Vector2 p)
        {
            int x0 = Mathf.FloorToInt(p.x - LuDupeM), x1 = Mathf.FloorToInt(p.x + LuDupeM), z0 = Mathf.FloorToInt(p.y - LuDupeM), z1 = Mathf.FloorToInt(p.y + LuDupeM);
            for (int x = x0; x <= x1; x++)
                for (int z = z0; z <= z1; z++)
                    if (luDash.TryGetValue(((long)x << 32) ^ (uint)z, out var l))
                        foreach (var q in l)
                            if (q.Item1 == owner && q.Item2 != col && q.Item2 < col && (q.Item3 - p).sqrMagnitude < LuDupeM * LuDupeM) { LuDupes++; return true; }
            return false;
        }
        static void LuPaintClear() { foreach (var l in luDash.Values) l.Clear(); luDash.Clear(); foreach (var l in luPaint.Values) { l.Clear(); luPaintPool.Push(l); } luPaint.Clear(); }
        /// <summary>The distance from p to the nearest solid paint piece of edge F within r, or r.</summary>
        static float LuNearestPaint(int F, Vector2 p, float r)
        {
            float best = r * r;
            int x0 = Mathf.FloorToInt(p.x - r), x1 = Mathf.FloorToInt(p.x + r), z0 = Mathf.FloorToInt(p.y - r), z1 = Mathf.FloorToInt(p.y + r);
            for (int x = x0; x <= x1; x++)
                for (int z = z0; z <= z1; z++)
                    if (luPaint.TryGetValue(((long)x << 32) ^ (uint)z, out var l))
                        foreach (var q in l) if (q.Item1 == F) { float d = (q.Item2 - p).sqrMagnitude; if (d < best) best = d; }
            return Mathf.Sqrt(best);
        }
        /// <summary>At E's station s, E's line at lateral latE lies on F's facing edge: F's outermost line on that
        /// side (the line model's, unclipped) is within LuAbutM of it (a branch clipped against E whose own line lies
        /// apart is a gore's V, not a seam). Past E's
        /// ends: true (a joint is not a gore).</summary>
        static bool LuAbuts(CityMap.Edge E, CityMap.Edge F, float s, float latE, Trims trims)
        {
            if (s < 0f || s > E.length) return true;
            var t = E.TangentAt(s); var p = E.PointAt(s) + new Vector2(-t.y, t.x) * latE;
            if (!LuProject(F, p, out float sF, out float latF)) return false;
            if (!LuDrawnAt(F, trims, sF)) return false;
            var ln = LuLinesAt(F, sF);
            if (ln.Length < 2) return false;
            float lf = latF < 0.5f * (ln[0].lat + ln[ln.Length - 1].lat) ? ln[0].lat : ln[ln.Length - 1].lat;
            return Mathf.Abs(latF - lf) < LuAbutM;
        }

        /// <summary>The action for one piece of paint of column kind k at world plan c, height y, of edge E.</summary>
        static int LuJudge(CityMap map, Trims trims, CityMap.Edge E, byte kind, bool twoWayTex, Vector2 c, float y, float mAlong, out int why)
        {
            why = 0;
            bool solid = kind == LineModel.KEdgeP || kind == LineModel.KEdgeM || (kind == LineModel.KYellow && !twoWayTex);
            // the column's colour: a one-way texture paints its left edge line (KEdgeP) yellow
            bool yellowCol = kind == LineModel.KYellow || kind == LineModel.KYellowDash || (kind == LineModel.KEdgeP && !twoWayTex);
            int markAct = yellowCol ? ActWhite : ActKeep;
            // 1. FOREIGN: inside another drawn road's travelled lane
            foreach (int fi in luNbList)
            {
                var F = map.edges[fi];
                if (!LuProject(F, c, out float sF, out float latF)) continue;
                if (!LuDrawnAt(F, trims, sF)) continue;
                if (Mathf.Abs(F.YAt(sF) - y) > LuLevelM) continue;
                if (ZoneCutAt(F, sF)) continue;   // a ramp over its zone's cut: the host's aux lane owns the place
                if (ClipAt(F, sF) != null) continue;   // a branch's clipped stretch: its lane runs on into its host (a seam, below)
                var lb = LuLinesAt(F, sF);
                for (int q = 0; q + 1 < lb.Length; q++)
                {
                    float l0 = lb[q].lat, l1 = lb[q + 1].lat;
                    if (l1 - l0 < 2.4f) continue;
                    if (latF > l0 + LuLaneInM && latF < l1 - LuLaneInM) { why = 1; luWhyF = fi; return ActBlank; }
                }
            }
            // 2. SEAM: a solid line with a same-way one-way road's pavement right beyond it
            if (solid && E.oneway)
            {
                float sE = LuSOn(E, c);
                var tE = E.TangentAt(sE); var leftE = new Vector2(-tE.y, tE.x);
                float latE = Vector2.Dot(c - E.PointAt(sE), leftE);
                var outN = latE >= 0f ? leftE : -leftE;
                var q = c + outN * LuSeamProbeM;
                foreach (int fi in luNbList)
                {
                    var F = map.edges[fi];
                    if (!F.oneway) continue;
                    if (!LuProject(F, q, out float sF, out float latF)) continue;
                    if (!LuDrawnAt(F, trims, sF) || ZoneCutAt(F, sF)) continue;
                    if (Vector2.Dot(tE, F.TangentAt(sF)) < 0.85f) continue;
                    if (Mathf.Abs(F.YAt(sF) - y) > LuSeamLevelM) continue;
                    LineModel.Extents(F, sF, out float eM, out float eP);
                    if (latF < -eM + 0.1f || latF > eP - 0.1f) continue;
                    // F's own DRAWN solid paint near this line: on it (within LuAbutM) - the two pavements abut here, one
                    // line for two; none within LuOpenM - an open merge path (F's lane runs on into E's through this
                    // line); between - two lines apart, a gore's V: they stay the solid channelizing lines to the nose
                    float dF = LuNearestPaint(fi, c, LuOpenM);
                    if (dF >= LuAbutM && dF < LuOpenM) continue;
                    luWhyF = fi;
                    if (dF >= LuOpenM && !LuOpenOn) continue;
                    if (dF >= LuOpenM)
                    {
                        // an open merge path only where F's TRAVELLED LANE (its own lines, unclipped) lies right beyond the
                        // line, not its shoulder or a gore beside it
                        // (1.5 m beyond: F's own unpainted line may lie up to 1 m off E's)
                        bool inLane = false;
                        if (LuProject(F, c + outN * 1.5f, out float sL, out float latL))
                        {
                            var lq = LuLinesAt(F, sL);
                            for (int qq = 0; qq + 1 < lq.Length && !inLane; qq++)
                                if (lq[qq + 1].lat - lq[qq].lat >= 2.4f && latL > lq[qq].lat + LuLaneInM && latL < lq[qq + 1].lat - LuLaneInM) inLane = true;
                        }
                        if (!inLane) continue;
                    }
                    if (dF >= LuOpenM && !LuOwns(E, F)) { why = 4; return ActBlank; }
                    if (dF >= LuOpenM) { why = 5; return ((int)Mathf.Floor(mAlong / LuStepM) & 3) == 0 ? markAct : ActBlank; }                    if (!LuOwns(E, F)) { why = 4; return ActBlank; }   // the non-owner's inner line facing the owner: not drawn while they abut
                    why = 2;
                    return ((int)Mathf.Floor(mAlong / LuStepM) & 3) == 0 ? markAct : ActBlank;
                }
            }
            return ActKeep;
        }

        static float LuSOn(CityMap.Edge E, Vector2 c)
        {
            if (LuProject(E, c, out float sp, out _)) return sp;
            float best = float.MaxValue, s = 0f;
            for (int k = 0; k + 1 < E.pts.Length; k++)
            {
                var a = E.pts[k]; var ab = E.pts[k + 1] - a; float l2 = ab.sqrMagnitude;
                if (l2 < 1e-8f) continue;
                float t = Mathf.Clamp01(Vector2.Dot(c - a, ab) / l2);
                float d = (a + ab * t - c).sqrMagnitude;
                if (d < best) { best = d; s = E.s[k] + t * Mathf.Sqrt(l2); }
            }
            return s;
        }

        static int[] luOwner = new int[4096];

        /// <summary>The pass (see the file's comment). Before the road mesh is made.</summary>
        static void LineUnion(CityMap map, Trims trims, TileMeshes tm)
        {
            LuTileForeignM = LuTileSeamM = LuTileAcrossM = 0f;
            if (!LineUnionOn || luSpans.Count == 0) return;
            var clock = System.Diagnostics.Stopwatch.StartNew();
            luLinesCache.Clear(); LuPaintClear();
            if (LuOwnerOn) LuOwnerPass(map, tm);   // pass 2 (12-04): one owner per shared pavement (CityMeshes.LineUnionOwner.cs)
            var o = tm.origin;
            for (int pass = 0; pass < 2; pass++)
            for (int slot = (int)Slot.RoadFirst; slot < (int)Slot.COUNT; slot++)
            {
                if (!RoadSlot(slot, out int prof, out _)) continue;
                if (prof == JunctionProfile || prof < 0 || prof >= RoadProfiles.ProfileCount) continue;
                var bk = buckets[slot];
                if (bk.t.Count == 0) continue;
                var lay = LineModel.LayoutOf(prof);
                if (lay == null || lay.x0 == null || lay.x0.Length == 0) continue;
                int nCol = lay.x0.Length; float tw = lay.texW;
                // the paint-free band's middle and every column's U range and middle
                float uBand = (lay.bandLo + lay.bandHi + 1) * 0.5f / tw;
                float bandHalf = (lay.bandHi - lay.bandLo + 1) * 0.5f / tw;
                int jWhite = -1;
                for (int j = 0; j < nCol; j++) if (lay.kind[j] == LineModel.KEdgeM) { jWhite = j; break; }   // the right edge line: white on every profile
                int nv = bk.v.Count;
                if (luOwner.Length < nv) luOwner = new int[Mathf.NextPowerOfTwo(nv)];
                for (int i = 0; i < nv; i++) luOwner[i] = -1;
                bool any = false;
                foreach (var sp in luSpans) if (sp.slot == slot) { any = true; for (int i = sp.v0; i < sp.v1 && i < nv; i++) luOwner[i] = sp.edge; }
                if (!any) continue;
                int tCount = bk.t.Count;
                for (int ti = 0; ti + 2 < tCount; ti += 3)
                {
                    int ia = bk.t[ti], ib = bk.t[ti + 1], ic = bk.t[ti + 2];
                    if (ia >= nv || ib >= nv || ic >= nv) continue;
                    int ow = luOwner[ia];
                    if (ow < 0 || luOwner[ib] != ow || luOwner[ic] != ow) continue;
                    float u0 = Mathf.Min(bk.uv[ia].x, Mathf.Min(bk.uv[ib].x, bk.uv[ic].x)), u1 = Mathf.Max(bk.uv[ia].x, Mathf.Max(bk.uv[ib].x, bk.uv[ic].x));
                    bool hits = false;
                    for (int j = 0; j < nCol && !hits; j++) { float cl = lay.x0[j] / tw, ch = (lay.x1[j] + 1) / tw; if (u1 > cl && u0 < ch) hits = true; }
                    if (!hits) continue;
                    var A = bk.v[ia]; var B = bk.v[ib]; var C = bk.v[ic];
                    var mn = new Vector2(Mathf.Min(A.x, Mathf.Min(B.x, C.x)) + o.x, Mathf.Min(A.z, Mathf.Min(B.z, C.z)) + o.z);
                    var mx = new Vector2(Mathf.Max(A.x, Mathf.Max(B.x, C.x)) + o.x, Mathf.Max(A.z, Mathf.Max(B.z, C.z)) + o.z);
                    luSegs.Clear(); luNb.Clear(); luNbList.Clear(); luPk.Clear();
                    map.EdgeSegsInRect(mn - Vector2.one * 14f, mx + Vector2.one * 14f, luSegs);
                    luPk.AddRange(luSegs);
                    var tc = 0.5f * (mn + mx); float tr = 0.5f * (mx - mn).magnitude;
                    foreach (int pk in luSegs)
                    {
                        int fi = pk >> 12;
                        if (fi == ow || luNb.Contains(fi)) continue;
                        var F = map.edges[fi];
                        if (F.a == F.b || F.tunnel) { luNb.Add(fi); continue; }
                        // near enough for its pavement to reach the triangle: its half width and 6 m (aux lanes, shoulders)
                        int k = pk & 0xFFF;
                        if (k + 1 >= F.pts.Length) continue;
                        var a = F.pts[k]; var ab = F.pts[k + 1] - a; float l2 = ab.sqrMagnitude;
                        float t = l2 > 1e-8f ? Mathf.Clamp01(Vector2.Dot(tc - a, ab) / l2) : 0f;
                        if ((a + ab * t - tc).magnitude > 0.5f * F.width + 6f + tr) continue;
                        luNb.Add(fi); luNbList.Add(fi);
                    }
                    // (pass 2) a strip at one column's texels is looked at with no road beside it too: the same road's
                    // two broken lines drawn 1 m apart (a lane line and its aux line) are judged against each other
                    bool oneCol = u1 - u0 <= 3f / tw;
                    if (luNbList.Count == 0 && !oneCol) continue;
                    if (pass == 1) LuTested++;
                    var E = map.edges[ow];
                    // cut: at each column's two U bounds, then the column pieces every LuStepM along
                    luA.Clear();
                    var first = LuNew();
                    first.p.Add(A); first.p.Add(B); first.p.Add(C);
                    first.uv.Add(bk.uv[ia]); first.uv.Add(bk.uv[ib]); first.uv.Add(bk.uv[ic]);
                    luA.Add(first);
                    luPieces.Clear();
                    for (int j = 0; j < nCol; j++)
                    {
                        float cl = lay.x0[j] / tw, ch = (lay.x1[j] + 1) / tw;
                        if (!(u1 > cl && u0 < ch)) continue;
                        luB.Clear();
                        foreach (var pl in luA)
                        {
                            var lo = LuNew(); var hi = LuNew();
                            LuSplit(pl, false, cl, lo, hi);
                            if (lo.p.Count >= 3) luB.Add(lo); else LuFree(lo);
                            if (hi.p.Count >= 3)
                            {
                                var mid = LuNew(); var hi2 = LuNew();
                                LuSplit(hi, false, ch, mid, hi2);
                                LuFree(hi);
                                if (hi2.p.Count >= 3) luB.Add(hi2); else LuFree(hi2);
                                if (mid.p.Count >= 3) luPieces.Add((mid, j, ActKeep)); else LuFree(mid);
                            }
                            else LuFree(hi);
                            LuFree(pl);
                        }
                        luA.Clear(); luA.AddRange(luB);
                    }
                    // the column pieces, cut along the road every LuStepM, and judged
                    bool change = false;
                    int np0 = luPieces.Count;
                    var judged = new List<(LuPoly poly, int col, int act, int why)>(np0 * 4);
                    for (int k = 0; k < np0; k++)
                    {
                        var (pc, col, _) = luPieces[k];
                        float m0 = float.MaxValue, m1 = float.MinValue;
                        foreach (var w in pc.uv) { m0 = Mathf.Min(m0, w.y * RoadVTile); m1 = Mathf.Max(m1, w.y * RoadVTile); }
                        var rest = pc;
                        float cut = (Mathf.Floor(m0 / LuStepM) + 1f) * LuStepM;
                        while (true)
                        {
                            LuPoly part = rest;
                            LuPoly next = null;
                            if (cut < m1 - 1e-4f)
                            {
                                var lo = LuNew(); var hi = LuNew();
                                LuSplit(rest, true, cut, lo, hi);
                                LuFree(rest);
                                part = lo; next = hi;
                            }
                            if (part.p.Count >= 3)
                            {
                                Vector3 cen = Vector3.zero; float mm = 0f;
                                for (int q = 0; q < part.p.Count; q++) { cen += part.p[q]; mm += part.uv[q].y * RoadVTile; }
                                cen /= part.p.Count; mm /= part.p.Count;
                                if (pass == 0)
                                {
                                    // pass 1: the solid paint only (an edge line; a one-way's yellow edge)
                                    byte kd = lay.kind[col];
                                    if (kd == LineModel.KEdgeP || kd == LineModel.KEdgeM || (kd == LineModel.KYellow && !lay.twoWay)) LuPaintAdd(ow, new Vector2(cen.x + o.x, cen.z + o.z));
                                    else if (kd == LineModel.KWhiteDash || kd == LineModel.KYellowDash) LuDashAdd(ow, slot * 64 + col, new Vector2(cen.x + o.x, cen.z + o.z));
                                    LuFree(part);
                                    if (next == null || next.p.Count < 3) { if (next != null) LuFree(next); break; }
                                    rest = next; cut += LuStepM;
                                    continue;
                                }
                                luWhyF = -1;
                                int act; int why;
                                byte kdj = lay.kind[col];
                                if (LuDupesOn && (kdj == LineModel.KWhiteDash || kdj == LineModel.KYellowDash) && LuDupe(ow, slot * 64 + col, new Vector2(cen.x + o.x, cen.z + o.z))) { act = ActBlank; why = 6; }
                                else act = LuJudge(map, trims, E, lay.kind[col], lay.twoWay, new Vector2(cen.x + o.x, cen.z + o.z), cen.y, mm, out why);
                                if (LuDbg(new Vector2(cen.x + o.x, cen.z + o.z)))
                                    LuDebug.Append(string.Format(System.Globalization.CultureInfo.InvariantCulture, "{0:0.0}\t{1:0.0}\te{2}\tslot {3}\tcol {4} kind {5}\tact {6} why {7}\tF e{8}\tm {9:0.0}\n", cen.x + o.x, cen.z + o.z, ow, slot, col, lay.kind[col], act, why, luWhyF, mm));
                                if (act != ActKeep) change = true;
                                judged.Add((part, col, act, why));
                            }
                            else LuFree(part);
                            if (next == null || next.p.Count < 3) { if (next != null) LuFree(next); break; }
                            rest = next; cut += LuStepM;
                        }
                    }
                    if (!change)
                    {
                        foreach (var pl in luA) LuFree(pl);
                        foreach (var jd in judged) LuFree(jd.poly);
                        luA.Clear();
                        continue;
                    }
                    // rewrite: every piece as new vertices; the triangle's slot takes the first, the rest are added
                    LuCut++;
                    bool firstTri = true;
                    void Emit(LuPoly pl, float du)
                    {
                        int v0 = bk.v.Count;
                        for (int q = 0; q < pl.p.Count; q++) { bk.v.Add(pl.p[q]); bk.uv.Add(new Vector2(pl.uv[q].x + du, pl.uv[q].y)); }
                        for (int q = 1; q + 1 < pl.p.Count; q++)
                        {
                            if (firstTri) { bk.t[ti] = v0; bk.t[ti + 1] = v0 + q; bk.t[ti + 2] = v0 + q + 1; firstTri = false; continue; }
                            int t0 = bk.t.Count; bk.t.Add(v0); bk.t.Add(v0 + q); bk.t.Add(v0 + q + 1); LuTrisAdded++;
                            ProvHook?.Invoke(bk, bk.t, t0);
                        }
                    }
                    int vNew0 = bk.v.Count;
                    foreach (var pl in luA) { Emit(pl, 0f); LuFree(pl); }
                    luA.Clear();
                    foreach (var jd in judged)
                    {
                        int col = jd.col;
                        float cMid = (lay.x0[col] + lay.x1[col] + 1) * 0.5f / tw;
                        float du = 0f;
                        if (jd.act == ActBlank && (lay.x1[col] - lay.x0[col] + 1) * 0.5f / tw <= bandHalf + 1e-5f) du = uBand - cMid;
                        else if (jd.act == ActWhite && jWhite >= 0) du = (lay.x0[jWhite] + lay.x1[jWhite] + 1) * 0.5f / tw - cMid;
                        if (jd.act != ActKeep)
                        {
                            float len = 0f; float a0 = float.MaxValue, a1 = float.MinValue;
                            foreach (var w in jd.poly.uv) { a0 = Mathf.Min(a0, w.y); a1 = Mathf.Max(a1, w.y); }
                            len = (a1 - a0) * RoadVTile;
                            if (jd.why == 1) { LuForeign++; LuTileForeignM += len; }
                            else if (jd.why == 2 || jd.why == 5) { if (jd.act == ActBlank) LuDotGaps++; else LuDotMarks++; LuTileSeamM += len; if (jd.why == 5) LuAcross++; }
                            else if (jd.why == 3) { LuAcross++; LuTileAcrossM += len; }
                            else if (jd.why == 4) { LuSeamLesser++; LuTileSeamM += len; }
                        }
                        Emit(jd.poly, du);
                        LuFree(jd.poly);
                    }
                    if (firstTri) { bk.t[ti] = bk.t[ti + 1] = bk.t[ti + 2] = ia; }   // nothing emitted (cannot happen): a degenerate
                    if (tm.tap != null && bk.v.Count > vNew0) tm.tap.pieces.Add(new RoadTap.Piece { slot = slot, bucketV = vNew0, count = bk.v.Count - vNew0, owner = ow });
                }
            }
            LuMs += clock.Elapsed.TotalMilliseconds;
        }
    }
}
