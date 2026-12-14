using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEngine;
using PSXRacing.City;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// MERGES AND SPLITS, AS BUILT (round A, 12-08; the owner on PC108: "wavy lines on merging highways"). The reading
    /// behind CitySanity.PartMerges (Y1-Y3). Like the line gate it reads only what the game draws: every road tile round
    /// a merge or split is built with the road tap on and read back through <see cref="LgCollect"/> (each ribbon span's
    /// outer quad as pavement, each paint column as a painted piece). Nothing here asks the line model where an edge or a
    /// line should be.
    ///
    /// THE PLACES: every node with three arms, all one-way, two arriving and one leaving (a merge) or one arriving and
    /// two leaving (a split). The two arms on the same side of the node are the LEGS (left / right of travel), the third
    /// the TRUNK. Each leg and the trunk is walked away from the node through plain 2-arm continuations, up to
    /// <see cref="MgReachM"/> and never closer than <see cref="MgJunctionClearM"/> to the next node of 3+ arms.
    ///
    /// THE SECTIONS: every <see cref="MgStepM"/> along (left leg + trunk) and (right leg + trunk), a cross-line through
    /// the OSM line's point, square to it. On it: the drawn pavement of the three arms' pieces (and of every emitter the
    /// tap does not name: gores, pockets, patches) that is CONTIGUOUS with the point - its left and right ends are the
    /// merge's outer pavement edges there - and every painted line of those pieces that crosses it.
    ///
    ///   Y1  the outer pavement edge (left: left leg -> trunk; right: right leg -> trunk; the merge's own ribbons and
    ///       gores, one section's slit taken out) and the outermost solid line inside it, each walked through the node as
    ///       one line in the WORLD frame and sampled every metre. Its SWING at a point is its offset from the chord
    ///       between the points h m before and after (h = 4, 8, 16, 32). A line that leaves its chord to one side and,
    ///       within 2h, to the other has stepped or S-jogged sideways by the sum of the two offsets; each must be over
    ///       what two curves of the road's minimum radius give (h^2 / 2R at the posted or class speed, + 3 cm), so a
    ///       reversal of two real curves, a taper longer than 2h and a single bend never count. A step where one
    ///       piece's edge ends and the next begins is the same swing at h = 4. Counted per place and per side at
    ///       >= 0.3 m, >= 1 m, >= 1.8 m. (The first draft ported the line gate's S-jog rule; see MgSwing for why it
    ///       was replaced after the first 37-place run.)
    ///   Y1k the same two lines' ANGLE POINTS (the gate's KINK measure, |2 turn(4 m) - turn(8 m)|, read again over
    ///       8 m and 16 m chords so a curve's facets drop out): counted at 3 deg and more (a corner a driver sees) and
    ///       at the gate's own limit (0.75 deg at 45 mph and above, 2 deg below).
    /// THE PLACE'S OWN STRETCH: a case counts where it lies on a leg or within <see cref="MgTrunkOwnM"/> of the node on
    /// the trunk (the lines are read <see cref="MgTrunkReadM"/> on along the trunk so a swing across the node is seen
    /// whole); further along the trunk is the next place's, or a joint's (round D's K1).
    ///   Y2  a painted lane that is no lane: between two neighbouring painted lines (inside the outer solid lines; a
    ///       broken line carried across its gaps; not between two solid lines of a section that has other lines - a
    ///       gore, a painted median -, not left of a yellow edge line) more than 5.5 m of pavement, for 10 m and more,
    ///       that is not a taper (narrowing along travel at the speed's rate, 25:1 at a ramp terminal, or opening at
    ///       8:1): lanes that run together with no line, a lane twice as wide as its neighbours.
    ///   Y3  paint drawn twice: two painted lines of the merge's pieces running side by side within 0.45 m (not a gore's
    ///       V closing: the gap must hold within 1.5 cm a section, under 0.5 deg), over 6 m and more.
    /// Writes city_sanity_merges.csv (one row per place) and city_sanity_merges_events.csv (every Y1 / Y2 / Y3 case with
    /// its world x / z).
    ///   PSX_MERGES_NODES=2302,2273   only these nodes (and a full section dump of each: city_sanity_merges_dump.tsv)
    ///   PSX_MERGES_BOX=x0,z0,x1,z1   only the nodes in this box
    ///   PSX_MERGES_PART=k/n          part k of n (0-based; nodes ordered by tile row): a whole-city run in holds
    ///   PSX_MERGES_PARTS=a-b/n       parts a..b of n in ONE editor run, each written as it ends (CitySanity.PartMerges)
    ///   PSX_MERGES_TAG=name          names the run's files (city_sanity_merges_{tag}.csv ...)
    /// </summary>
    public static partial class CityAudit
    {
        public const float MgReachM = 150f, MgStepM = 2f, MgJunctionClearM = 12f, MgRayM = 28f, MgLevelM = 1.5f;
        public const float MgLaneMinM = 2.4f, MgLaneWideM = 5.5f, MgShoulderMaxM = 4.6f, MgDoubleM = 0.45f;
        /// <summary>A lane that runs to the pavement's edge with no edge line may hold a shoulder or parking beside it:
        /// it is "wide" only past the widest lane and the widest shoulder together.</summary>
        public const float MgLaneWideAtEdgeM = MgLaneWideM + MgShoulderMaxM;
        public const float MgTrunkOwnM = 30f, MgTrunkReadM = 60f, MgKinkSeenDeg = 3f;

        sealed class MgPlace
        {
            public int node; public bool merge; public CityMap.Edge legL, legR, trunk; public string kind; public Vector2 at;
            public float y1L, y1R, y1LD, y1RD; public string y1LWhat = "", y1RWhat = ""; public int unreadL, unreadR;
            public float kL, kR; public int kSeen, kGate, slits;
            public int y2e, y2w, y2t, y2s; public float y3m; public int lanesIn, lanesOut, noPave;
            public float reachL, reachR, reachT;
        }
        struct MgSeg { public CityMap.Edge e; public bool fromA; public float d0; }
        struct MgSt
        {
            public float u; public CityMap.Edge e; public float s, y; public Vector2 c, tt, nl; public float xL, xR; public int h0, hn;
        }
        struct MgHit { public float x; public byte tk; public bool yellow, broken; public int edge; }
        sealed class MgTrack { public int j0, j1, hits, brokenHits, yellowHits, edgeMHits, edgePHits; public bool edgeM, edgeP; public float lastX; public int lastJ; public float[] x; public List<(int j, float x)> at = new List<(int, float)>(8); public bool solid, yellow; }
        struct MgSep { public float x; public byte type; public bool yellow, edgeM, edgeP; }   // type 0 pavement edge, 1 solid line, 2 broken line
        struct MgBand { public float a, b; public byte ta, tb; public bool ya; public int track; public float lim; }
        sealed class MgLane { public int j0, j1; public List<float> a = new List<float>(64), b = new List<float>(64), lim = new List<float>(64); public bool bothSolid = true; }
        struct MgEvent { public string cls, what; public int node; public double x, z; public float m, d; }

        static readonly List<MgEvent> mgEvents = new List<MgEvent>();
        static CityMeshes.Trims mgTrims; static CityMap mgTrimsMap;
        static Dictionary<long, List<long>> mgPaintGrid;
        static readonly CultureInfo MgInv = CultureInfo.InvariantCulture;

        /// <summary>Walk an arm away from a node through plain one-way 2-arm continuations.</summary>
        static float MgWalk(CityMap map, CityMap.Edge first, int node, float reach, List<MgSeg> into)
        {
            into.Clear();
            var cur = first; int at = node; float len = 0f;
            for (int k = 0; k < 32; k++)
            {
                bool fromA = cur.a == at;
                into.Add(new MgSeg { e = cur, fromA = fromA, d0 = len });
                len += cur.length;
                if (len >= reach) return reach;
                int far = fromA ? cur.b : cur.a;
                var arms = map.nodeEdges[far];
                if (arms.Count != 2) return Mathf.Max(0f, len - (arms.Count >= 3 ? MgJunctionClearM : 0f));
                var nx = map.edges[arms[0] == cur.index ? arms[1] : arms[0]];
                if (nx == cur || nx.a == nx.b || !nx.oneway || (nx.a == far) != fromA) return len;
                cur = nx; at = far;
            }
            return Mathf.Min(len, reach);
        }

        static bool MgAt(List<MgSeg> segs, float d, out CityMap.Edge e, out float s)
        {
            e = null; s = 0f;
            for (int i = segs.Count - 1; i >= 0; i--)
            {
                if (d < segs[i].d0 - 1e-4f) continue;
                e = segs[i].e;
                float dd = Mathf.Min(d - segs[i].d0, e.length);
                s = segs[i].fromA ? dd : e.length - dd;
                return true;
            }
            return false;
        }

        /// <summary>The drawn pavement contiguous with a point along its cross-line: lateral extents to the left (+)
        /// and right (-) of travel. False where nothing of the merge's pieces is drawn within 3.5 m of the point.</summary>
        static readonly List<(float a, float b, bool own)> mgIv = new List<(float, float, bool)>(64);
        /// <summary>(12-13 night) THE OUTER EDGE IS THE MERGE'S OWN RIBBONS' (the default; PSX_MERGES_EDGE=old: as before).
        /// A gore's quads belong to no edge, so they were always taken with the run - right between the merge's two
        /// legs, wrong on a leg's OUTER side, where the gore of the NEXT merge lies against it: the "outer pavement
        /// edge" then hopped onto the neighbouring road's edge (n3651: I-77's, 3.4 m out, read as a 3.9 m step). Now a
        /// gore still joins the merge's ribbons into one run, but the run's ends are its own ribbons' ends.</summary>
        static bool mgEdgeOwn = true;
        static bool mgTriOwn;
        static bool MgCover(Vector2 c, Vector2 tt, Vector2 nl, float y, HashSet<int> allowed, out float xR, out float xL)
        {
            xR = xL = float.NaN;
            mgIv.Clear();
            float x0 = Mathf.Min(c.x - nl.x * MgRayM, c.x + nl.x * MgRayM), x1 = Mathf.Max(c.x - nl.x * MgRayM, c.x + nl.x * MgRayM);
            float z0 = Mathf.Min(c.y - nl.y * MgRayM, c.y + nl.y * MgRayM), z1 = Mathf.Max(c.y - nl.y * MgRayM, c.y + nl.y * MgRayM);
            int cx0 = Mathf.FloorToInt(x0 / LgPolyCell), cx1 = Mathf.FloorToInt(x1 / LgPolyCell), cz0 = Mathf.FloorToInt(z0 / LgPolyCell), cz1 = Mathf.FloorToInt(z1 / LgPolyCell);
            mgSeen.Clear();
            for (int cx = cx0; cx <= cx1; cx++)
                for (int cz = cz0; cz <= cz1; cz++)
                {
                    if (!lgPolyGrid.TryGetValue(((long)cx << 32) ^ (uint)cz, out var l)) continue;
                    foreach (int id in l)
                    {
                        var q = lgPolys[id];
                        // the merge's own ribbons and its gores: a median's slab, a pocket or a fan beside it is not its edge
                        if (q.edge == -1 || q.edge == -3 || (q.edge >= 0 && !allowed.Contains(q.edge))) continue;
                        if (Mathf.Abs(q.y - y) > MgLevelM) continue;
                        if (!mgSeen.Add(id)) continue;
                        mgTriOwn = q.edge >= 0;
                        MgTri(c, tt, nl, q.x0, q.z0, q.x1, q.z1, q.x2, q.z2);
                        if (q.x3 != q.x2 || q.z3 != q.z2) MgTri(c, tt, nl, q.x0, q.z0, q.x2, q.z2, q.x3, q.z3);
                    }
                }
            if (mgIv.Count == 0) return false;
            mgIv.Sort((p, q) => p.a.CompareTo(q.a));
            // merge, then the run holding 0 (or the nearest within 3.5 m)
            float bestA = 0f, bestB = 0f, bestD = float.MaxValue; float ra = mgIv[0].a, rb = mgIv[0].b;
            float oa = mgIv[0].own ? mgIv[0].a : float.NaN, ob = mgIv[0].own ? mgIv[0].b : float.NaN, bestOa = float.NaN, bestOb = float.NaN;
            void Close()
            {
                float d = ra <= 0f && rb >= 0f ? 0f : Mathf.Min(Mathf.Abs(ra), Mathf.Abs(rb));
                if (d < bestD) { bestD = d; bestA = ra; bestB = rb; bestOa = oa; bestOb = ob; }
            }
            for (int i = 1; i < mgIv.Count; i++)
            {
                if (mgIv[i].a <= rb + 0.06f)
                {
                    if (mgIv[i].b > rb) rb = mgIv[i].b;
                    if (mgIv[i].own) { if (float.IsNaN(oa) || mgIv[i].a < oa) oa = mgIv[i].a; if (float.IsNaN(ob) || mgIv[i].b > ob) ob = mgIv[i].b; }
                    continue;
                }
                Close(); ra = mgIv[i].a; rb = mgIv[i].b;
                oa = mgIv[i].own ? mgIv[i].a : float.NaN; ob = mgIv[i].own ? mgIv[i].b : float.NaN;
            }
            Close();
            if (bestD > 3.5f) return false;
            xR = bestA; xL = bestB;
            if (mgEdgeOwn)
            {
                // the run's own ribbons' ends (a run of gore alone is not the merge's pavement)
                if (float.IsNaN(bestOa) || float.IsNaN(bestOb)) { xR = xL = float.NaN; return false; }
                xR = bestOa; xL = bestOb;
            }
            return true;
        }
        static readonly HashSet<int> mgSeen = new HashSet<int>();
        static void MgTri(Vector2 c, Vector2 tt, Vector2 nl, float ax, float az, float bx, float bz, float cx, float cz)
        {
            float a0 = (ax - c.x) * tt.x + (az - c.y) * tt.y, a1 = (bx - c.x) * tt.x + (bz - c.y) * tt.y, a2 = (cx - c.x) * tt.x + (cz - c.y) * tt.y;
            if ((a0 > 0f && a1 > 0f && a2 > 0f) || (a0 < 0f && a1 < 0f && a2 < 0f)) return;
            float b0 = (ax - c.x) * nl.x + (az - c.y) * nl.y, b1 = (bx - c.x) * nl.x + (bz - c.y) * nl.y, b2 = (cx - c.x) * nl.x + (cz - c.y) * nl.y;
            float lo = float.MaxValue, hi = float.MinValue;
            void Cut(float pa, float pb, float qa, float qb)
            {
                if ((pa > 0f && qa > 0f) || (pa < 0f && qa < 0f)) return;
                float den = qa - pa;
                if (Mathf.Abs(den) < 1e-7f) { lo = Mathf.Min(lo, Mathf.Min(pb, qb)); hi = Mathf.Max(hi, Mathf.Max(pb, qb)); return; }
                float x = pb + (qb - pb) * (-pa / den);
                if (x < lo) lo = x; if (x > hi) hi = x;
            }
            Cut(a0, b0, a1, b1); Cut(a1, b1, a2, b2); Cut(a2, b2, a0, b0);
            if (hi - lo < 1e-4f || hi < -MgRayM || lo > MgRayM) return;
            mgIv.Add((Mathf.Max(lo, -MgRayM), Mathf.Min(hi, MgRayM), mgTriOwn));
        }

        /// <summary>Per edge, per painted piece: is it part of a LINE - a chain of pieces running on into each other
        /// (the next starting where one ends, within 6 cm along and 0.2 m across) 6 m long or more? A shorter chain is a
        /// dash, a dot or a short mark.</summary>
        static bool[][] mgRunsOn;
        static readonly Dictionary<int, List<int>> mgByStart = new Dictionary<int, List<int>>(256);

        static void MgBuildPaintGrid(bool[] need)
        {
            mgPaintGrid = new Dictionary<long, List<long>>(1 << 14);
            mgRunsOn = new bool[lgPieces.Length][];
            for (int ei = 0; ei < lgPieces.Length; ei++)
            {
                var pl = lgPieces[ei];
                if (pl == null || !need[ei]) continue;
                var on = mgRunsOn[ei] = new bool[pl.Count];
                mgByStart.Clear();
                // chains of pieces that run on into each other (union-find); a chain 6 m long or more is a line
                var par = new int[pl.Count]; var clen = new float[pl.Count];
                for (int i = 0; i < pl.Count; i++) { par[i] = i; clen[i] = pl[i].glyph ? 0f : pl[i].sB - pl[i].sA; }
                int Find(int x) { while (par[x] != x) { par[x] = par[par[x]]; x = par[x]; } return x; }
                mgByStart.Clear();
                for (int i = 0; i < pl.Count; i++)
                {
                    if (pl[i].glyph) continue;
                    int key = Mathf.RoundToInt(pl[i].sA * 10f);
                    if (!mgByStart.TryGetValue(key, out var l)) mgByStart[key] = l = new List<int>(4);
                    l.Add(i);
                }
                for (int i = 0; i < pl.Count; i++)
                {
                    if (pl[i].glyph) continue;
                    int key = Mathf.RoundToInt(pl[i].sB * 10f);
                    for (int dk = -1; dk <= 1; dk++)
                    {
                        if (!mgByStart.TryGetValue(key + dk, out var l)) continue;
                        foreach (int j in l)
                        {
                            if (j == i || Mathf.Abs(pl[j].sA - pl[i].sB) >= 0.06f || Mathf.Abs(pl[j].latA - pl[i].latB) >= 0.2f) continue;
                            int ra = Find(i), rb = Find(j);
                            if (ra != rb) { par[rb] = ra; clen[ra] += clen[rb]; }
                        }
                    }
                }
                for (int i = 0; i < pl.Count; i++) if (!pl[i].glyph) on[i] = clen[Find(i)] >= 6f;
                for (int i = 0; i < pl.Count; i++)
                {
                    var pc = pl[i];
                    if (pc.glyph) continue;
                    int cx0 = (int)Math.Floor(Math.Min(pc.ax, pc.bx) / LgPolyCell), cx1 = (int)Math.Floor(Math.Max(pc.ax, pc.bx) / LgPolyCell);
                    int cz0 = (int)Math.Floor(Math.Min(pc.az, pc.bz) / LgPolyCell), cz1 = (int)Math.Floor(Math.Max(pc.az, pc.bz) / LgPolyCell);
                    if (cx1 - cx0 > 8 || cz1 - cz0 > 8) continue;
                    long id = ((long)ei << 24) | (uint)i;
                    for (int cx = cx0; cx <= cx1; cx++)
                        for (int cz = cz0; cz <= cz1; cz++)
                        {
                            long k = ((long)cx << 32) ^ (uint)cz;
                            if (!mgPaintGrid.TryGetValue(k, out var l)) mgPaintGrid[k] = l = new List<long>(16);
                            l.Add(id);
                        }
                }
            }
        }

        static readonly HashSet<long> mgSeenP = new HashSet<long>();
        /// <summary>The painted lines of the merge's pieces crossing a section, lateral ascending (right to left).</summary>
        static void MgHits(Vector2 c, Vector2 tt, Vector2 nl, float y, float xR, float xL, HashSet<int> allowed, List<MgHit> into)
        {
            float lo = xR - 0.6f, hi = xL + 0.6f;
            var p0 = c + nl * lo; var p1 = c + nl * hi;
            int cx0 = Mathf.FloorToInt(Mathf.Min(p0.x, p1.x) / LgPolyCell), cx1 = Mathf.FloorToInt(Mathf.Max(p0.x, p1.x) / LgPolyCell);
            int cz0 = Mathf.FloorToInt(Mathf.Min(p0.y, p1.y) / LgPolyCell), cz1 = Mathf.FloorToInt(Mathf.Max(p0.y, p1.y) / LgPolyCell);
            mgSeenP.Clear();
            int start = into.Count;
            for (int cx = cx0; cx <= cx1; cx++)
                for (int cz = cz0; cz <= cz1; cz++)
                {
                    if (!mgPaintGrid.TryGetValue(((long)cx << 32) ^ (uint)cz, out var l)) continue;
                    foreach (long id in l)
                    {
                        int ei = (int)(id >> 24);
                        if (!allowed.Contains(ei) || !mgSeenP.Add(id)) continue;
                        var pc = lgPieces[ei][(int)(id & 0xFFFFFF)];
                        if (Mathf.Abs(0.5f * (pc.yA + pc.yB) - y) > MgLevelM) continue;
                        float aA = (float)((pc.ax - c.x) * tt.x + (pc.az - c.y) * tt.y), aB = (float)((pc.bx - c.x) * tt.x + (pc.bz - c.y) * tt.y);
                        if ((aA > 0f && aB > 0f) || (aA < 0f && aB < 0f) || Mathf.Abs(aB - aA) < 1e-5f) continue;
                        float bA = (float)((pc.ax - c.x) * nl.x + (pc.az - c.y) * nl.y), bB = (float)((pc.bx - c.x) * nl.x + (pc.bz - c.y) * nl.y);
                        float x = bA + (bB - bA) * (-aA / (aB - aA));
                        if (x < lo || x > hi) continue;
                        bool broken = pc.tk == LineModel.KWhiteDash || pc.tk == LineModel.KYellowDash || !mgRunsOn[ei][(int)(id & 0xFFFFFF)];
                        into.Add(new MgHit { x = x, tk = pc.tk, yellow = pc.yellow, broken = broken, edge = ei });
                    }
                }
            into.Sort(start, into.Count - start, MgHitCmp);
            // one line of one piece read twice (a seam between two spans or tiles)
            for (int i = into.Count - 1; i > start; i--)
                if (into[i].edge == into[i - 1].edge && into[i].x - into[i - 1].x < 0.02f) into.RemoveAt(i);
        }
        static readonly Comparer<MgHit> MgHitCmp = Comparer<MgHit>.Create((p, q) => p.x.CompareTo(q.x));

        /// <summary>The line gate's S-jog rule (LgShape, SJOG) on one world line sampled every metre; no excuses.
        /// Returns the widest failing jog's W (0: none), its D and where; unread counts jogs over 7.4 m.</summary>
        static float MgJog(List<Vector2> r, int own0, int own1, Func<int, (CityMap.Edge e, float s)> at, CityMap map, out float dAt, out Vector2 pAt, out int unread, out string what)
        {
            dAt = 0f; pAt = default; unread = 0; what = "";
            int n = r.Count;
            if (n < 12) return 0f;
            var h = new double[n];
            double prevH = 0;
            for (int i = 0; i < n; i++)
            {
                int a = Math.Max(0, i - 2), b = Math.Min(n - 1, i + 2);
                double ang = Math.Atan2(r[b].y - r[a].y, r[b].x - r[a].x) * 180.0 / Math.PI;
                if (i > 0) { while (ang - prevH > 180) ang -= 360; while (ang - prevH < -180) ang += 360; }
                h[i] = ang; prevH = ang;
            }
            var tp = new List<int>(16) { 0 };
            {
                const double eta = 0.35;
                int ext = 0; int dir = 0;
                for (int i = 1; i < n; i++)
                {
                    if (dir == 0) { if (Math.Abs(h[i] - h[0]) > eta) { dir = h[i] > h[0] ? 1 : -1; ext = i; } continue; }
                    if (dir > 0 ? h[i] > h[ext] : h[i] < h[ext]) ext = i;
                    else if (Math.Abs(h[i] - h[ext]) > eta) { tp.Add(ext); dir = -dir; ext = i; }
                }
                tp.Add(n - 1);
            }
            float worst = 0f;
            for (int k = 0; k + 2 < tp.Count; k++)
            {
                int i0 = tp[k], i1 = tp[k + 1], i2 = tp[k + 2];
                double p1 = h[i1] - h[i0], p2 = h[i2] - h[i1];
                if (p1 * p2 >= 0) continue;
                double a1 = Math.Abs(p1), a2 = Math.Abs(p2);
                if (Math.Min(a1, a2) < 0.45 * Math.Max(a1, a2)) continue;
                double hb = h[i0], thr = 0.1 * a1;
                int ja = i0; while (ja < i1 && Math.Abs(h[ja + 1] - hb) < thr) ja++;
                double hEnd = h[i2];
                int jb = i2; while (jb > i1 && Math.Abs(h[jb - 1] - hEnd) < 0.1 * a2) jb--;
                double D = Math.Max(1, jb - ja);
                double W = 0;
                for (int i = ja; i < jb; i++) W += Math.Sin((h[i] - hb) * Math.PI / 180.0);
                W = Math.Abs(W);
                if (W < LineGateRules.JogMinM || i1 < own0 || i1 > own1) continue;
                if (W > LineGateRules.JogMaxM) { unread++; continue; }
                var (e, s) = at(i1);
                float mph = LineGateRules.Mph(e); float rate = LineGateRules.TaperRate(mph);
                bool terminal = LgAtRampTerminal(map, e.index, s);
                if (terminal) rate = Mathf.Min(rate, LineGateRules.TerminalRate);
                double need = rate * W;
                if (D >= LineGateRules.TaperTol * need) continue;
                float cMph = e.advisoryMph > 0 ? Mathf.Min(mph, e.advisoryMph) : mph;
                double rMin = LineGateRules.MinRadiusM(cMph);
                double r1 = (i1 - ja) / Math.Max(1e-6, a1 * Math.PI / 180.0), r2 = (jb - i1) / Math.Max(1e-6, a2 * Math.PI / 180.0);
                if (Math.Max(a1, a2) >= 8.0 && r1 >= rMin && r2 >= rMin) continue;
                if (W > worst)
                {
                    worst = (float)W; dAt = (float)D; pAt = r[i1];
                    what = string.Format(MgInv, "swings {0:0.0} deg and back, {1:0.00} m sideways in {2:0} m (needs {3:0} m at {4:0} mph, {5}:1)", Math.Max(a1, a2), W, D, need, mph, rate.ToString("0", MgInv));
                }
            }
            return worst;
        }

        /// <summary>Y1's measure (it replaced the gate's S-jog port after the first 37-place run, 12-08: that rule could
        /// not read a swing whose entry heading was itself a bump - 32 "jogs over 7.4 m" at 37 places - and read one
        /// section's slit as a jog). On a world line sampled every metre: the SWING at a point is its signed offset
        /// from the chord between the points h metres before and after it (h = 4, 8, 16, 32 m). A line that leaves its
        /// chord to one side and, within 2h, to the other has stepped or S-jogged sideways by the sum of the two
        /// offsets. A pair counts only when each offset is over what two curves of the road's minimum radius would
        /// give (h^2 / 2R, AASHTO's at the posted or class speed) plus 3 cm: a reversal made of two real curves, a
        /// taper longer than 2h or a single bend never counts. Returns the largest sum (m) with its middle inside
        /// [own0, own1], the distance between the two points, and where.</summary>
        static float MgSwing(List<Vector2> r, int own0, int own1, Func<int, (CityMap.Edge e, float s)> at, out float dAt, out Vector2 pAt, out string what)
        {
            dAt = 0f; pAt = default; what = "";
            int n = r.Count; float worst = 0f;
            var dev = new float[n];
            for (int h = 4; h <= 32; h *= 2)
            {
                if (n < 2 * h + 3) break;
                for (int i = h; i < n - h; i++)
                {
                    var a = r[i - h]; var c = r[i + h] - a; float m = c.magnitude;
                    dev[i] = m > 1e-4f ? (c.x * (r[i].y - a.y) - c.y * (r[i].x - a.x)) / m : 0f;
                }
                for (int i = h; i < n - h; i++)
                {
                    if (dev[i] <= 0f) continue;
                    var (e, _) = at(i);
                    float mph = LineGateRules.Mph(e); if (e.advisoryMph > 0) mph = Mathf.Min(mph, e.advisoryMph);
                    float tol = h * h / (2f * LineGateRules.MinRadiusM(mph)) + 0.03f;
                    if (dev[i] <= tol) continue;
                    for (int j = Mathf.Max(h, i - 2 * h); j <= Mathf.Min(n - h - 1, i + 2 * h); j++)
                    {
                        if (dev[j] >= -tol) continue;
                        int mid = (i + j) / 2;
                        if (mid < own0 || mid > own1) continue;
                        float sum = dev[i] - dev[j];
                        if (sum <= worst) continue;
                        worst = sum; dAt = Mathf.Abs(i - j); pAt = r[mid];
                        what = string.Format(MgInv, "leaves its {0} m chord {1:0.00} m to one side and {2:0.00} m to the other within {3} m ({4:0.00} m sideways; two curves of the {5:0} mph minimum radius give {6:0.00} m each)", 2 * h, dev[i], -dev[j], Mathf.Abs(i - j), sum, mph, tol - 0.03f);
                    }
                }
            }
            return worst;
        }

        static void MgResample(List<Vector2> pts, List<int> src, List<Vector2> into, List<int> intoSrc)
        {
            into.Clear(); intoSrc.Clear();
            if (pts.Count < 2) return;
            double acc = 0, next = 1;
            into.Add(pts[0]); intoSrc.Add(src[0]);
            for (int i = 1; i < pts.Count; i++)
            {
                var a = pts[i - 1]; var b = pts[i];
                double d = Vector2.Distance(a, b);
                if (d < 1e-6) continue;
                while (acc + d >= next)
                {
                    float f = (float)((next - acc) / d);
                    into.Add(Vector2.LerpUnclamped(a, b, f)); intoSrc.Add(f < 0.5f ? src[i - 1] : src[i]);
                    next += 1;
                }
                acc += d;
            }
        }

        /// <summary>The line gate's KINK measure on one world line sampled every metre: angle points (local maxima,
        /// 6 m apart at least) inside [i0, i1]. Returns the sharpest (deg) and where; seen counts those of
        /// <see cref="MgKinkSeenDeg"/> and more, gate those over the gate's limit for the road's speed.</summary>
        static float MgKinks(List<Vector2> r, int i0, int i1, Func<int, (CityMap.Edge e, float s)> at, out Vector2 pAt, out int seen, out int gate, List<(Vector2 p, float k)> into)
        {
            pAt = default; seen = 0; gate = 0;
            int n = r.Count;
            float worst = 0f; int last = -100;
            double Turn(int i, int b)
            {
                double ax = r[i].x - r[i - b].x, az = r[i].y - r[i - b].y, bx = r[i + b].x - r[i].x, bz = r[i + b].y - r[i].y;
                return Math.Atan2(ax * bz - az * bx, ax * bx + az * bz) * 180.0 / Math.PI;
            }
            double K(int i, int b) => i - 2 * b >= 0 && i + 2 * b <= n - 1 ? Math.Abs(2 * Turn(i, b) - Turn(i, 2 * b)) : double.NaN;
            double KMin(int i)
            {
                double k = K(i, 4);
                if (double.IsNaN(k)) k = K(i, 2);
                if (double.IsNaN(k)) return 0;
                for (int bb = 8; bb <= 16; bb *= 2) { double q = K(i, bb); if (!double.IsNaN(q)) k = Math.Min(k, q); }
                return k;
            }
            for (int i = Math.Max(4, i0); i <= Math.Min(n - 5, i1); i++)
            {
                double k = KMin(i);
                if (k < 0.75) continue;
                bool peak = true;
                for (int q = Math.Max(4, i - 3); q <= Math.Min(n - 5, i + 3) && peak; q++) if (q != i && KMin(q) > k + 1e-9) peak = false;
                if (!peak || i - last < 6) continue;
                var (e, _) = at(i);
                float lim = LineGateRules.KinkDeg(LineGateRules.Mph(e));
                if (k <= lim && k < MgKinkSeenDeg) continue;
                last = i;
                if (k > lim) gate++;
                if (k >= MgKinkSeenDeg) { seen++; into?.Add((r[i], (float)k)); }
                if (k > worst) { worst = (float)k; pAt = r[i]; }
            }
            return worst;
        }

        // ================================================================
        //  The run
        // ================================================================
        /// <summary>Y1-Y3 over the city (or PSX_MERGES_NODES / _BOX / _PART). line: a note; report: one SANITY line.</summary>
        public static void MergeSanity(Action<string> line, Action<string, int, string> report, string root, string partOverride = null, string tagOverride = null)
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            var map = CityMap.Get();
            if (map == null) { line("SANITY Y1 FAILED: charlotte_city.bytes missing"); return; }
            string tag = tagOverride ?? Environment.GetEnvironmentVariable("PSX_MERGES_TAG");
            string suffix = string.IsNullOrWhiteSpace(tag) ? "" : "_" + tag.Trim();
            // (12-13/14) the zone probe also traces every zone decision at the listed nodes' edges (why a node has no zone)
            if (mgTrims == null && Environment.GetEnvironmentVariable("PSX_MERGES_ZONEPROBE") == "1" && !string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("PSX_MERGES_NODES")))
            {
                var wantT = new HashSet<int>();
                foreach (var q in Environment.GetEnvironmentVariable("PSX_MERGES_NODES").Split(',', ' ', ';', '+')) if (int.TryParse(q.Trim(), out int wn)) wantT.Add(wn);
                var tr = new HashSet<int>();
                foreach (var e in map.edges) if (wantT.Contains(e.a) || wantT.Contains(e.b)) tr.Add(e.index);
                CityMeshes.ZoneTraceEdges = tr; CityMeshes.ZoneTrace.Clear();
            }
            if (mgTrims == null || mgTrimsMap != map) { mgTrims = CityMeshes.ComputeTrims(map); mgTrimsMap = map; }
            var t = mgTrims;
            lgMap = map; lgTrims = t;
            lgPieces = new List<LgPiece>[map.edges.Length]; lgSpans = new List<LgSpan>[map.edges.Length]; lgByEdge = new List<int>[map.edges.Length];
            lgGhosts.Clear(); lgFans.Clear(); lgStrands.Clear(); lgFails.Clear(); lgHandOverAt.Clear();
            lgPolys.Clear(); lgPolyGrid.Clear(); lgFanTap = null; lgBarV.Clear(); lgCurbV.Clear(); lgOverlapSeen.Clear();
            lgTiles = 0; lgQuads = 0; lgPaintQuads = 0; lgGlyphQuads = 0; lgTapNotes = 0; lgUntappedTris = 0;
            mgEvents.Clear();

            // ---- the places ----
            var places = new List<MgPlace>(3000);
            for (int n = 0; n < map.nodes.Length; n++)
            {
                var arms = map.nodeEdges[n];
                if (arms == null || arms.Count != 3) continue;
                CityMap.Edge i0 = null, i1 = null, o0 = null, o1 = null; bool ok = true; int nin = 0, nout = 0;
                foreach (int ei in arms)
                {
                    var e = map.edges[ei];
                    if (e.a == e.b || !e.oneway) { ok = false; break; }
                    if (e.b == n) { if (nin == 0) i0 = e; else i1 = e; nin++; } else { if (nout == 0) o0 = e; else o1 = e; nout++; }
                }
                if (!ok || !((nin == 2 && nout == 1) || (nin == 1 && nout == 2))) continue;
                bool merge = nin == 2;
                var trunk = merge ? o0 : i0; var la = merge ? i0 : o0; var lb = merge ? i1 : o1;
                var nodeP = map.nodes[n];
                var td = merge ? trunk.TangentAt(0f) : trunk.TangentAt(trunk.length);
                var nl = new Vector2(-td.y, td.x);
                Vector2 Away(CityMap.Edge e) => e.PointAt(e.a == n ? Mathf.Min(15f, e.length) : Mathf.Max(0f, e.length - 15f));
                float xa = Vector2.Dot(Away(la) - (Vector2)nodeP, nl), xb = Vector2.Dot(Away(lb) - (Vector2)nodeP, nl);
                var p = new MgPlace { node = n, merge = merge, trunk = trunk, legL = xa >= xb ? la : lb, legR = xa >= xb ? lb : la, at = nodeP };
                int links = (la.link ? 1 : 0) + (lb.link ? 1 : 0);
                bool fw = !trunk.link && (trunk.cls >= 5 || (!la.link && la.cls >= 5) || (!lb.link && lb.cls >= 5));
                p.kind = (merge ? "merge " : "split ") + (trunk.link ? "ramps" : fw ? (links == 0 ? "freeway+freeway" : "freeway+ramp") : (links == 0 ? "carriageways" : links == 1 ? "street+ramp" : "street+2 ramps"));
                places.Add(p);
            }
            int all = places.Count;
            mgEdgeOwn = Environment.GetEnvironmentVariable("PSX_MERGES_EDGE") != "old";
            string only = Environment.GetEnvironmentVariable("PSX_MERGES_NODES"), box = Environment.GetEnvironmentVariable("PSX_MERGES_BOX"), part = partOverride ?? Environment.GetEnvironmentVariable("PSX_MERGES_PART");
            HashSet<int> dumpNodes = null;
            if (!string.IsNullOrWhiteSpace(only))
            {
                dumpNodes = new HashSet<int>();
                foreach (var q in only.Split(new[] { ',', ' ', ';' }, StringSplitOptions.RemoveEmptyEntries)) if (int.TryParse(q, out int v)) dumpNodes.Add(v);
                places.RemoveAll(p => !dumpNodes.Contains(p.node));
            }
            if (!string.IsNullOrWhiteSpace(box))
            {
                var q = box.Split(',');
                float bx0 = float.Parse(q[0], MgInv), bz0 = float.Parse(q[1], MgInv), bx1 = float.Parse(q[2], MgInv), bz1 = float.Parse(q[3], MgInv);
                places.RemoveAll(p => p.at.x < bx0 || p.at.x > bx1 || p.at.y < bz0 || p.at.y > bz1);
            }
            float T = CityMeshes.TileSize;
            places.Sort((a, b) =>
            {
                int az = Mathf.FloorToInt(a.at.y / T), bz = Mathf.FloorToInt(b.at.y / T);
                if (az != bz) return az.CompareTo(bz);
                int ax = Mathf.FloorToInt(a.at.x / T), bx = Mathf.FloorToInt(b.at.x / T);
                return ax != bx ? ax.CompareTo(bx) : a.node.CompareTo(b.node);
            });
            string partNote = "";
            if (!string.IsNullOrWhiteSpace(part) && part.Contains("/"))
            {
                var q = part.Split('/');
                int k = int.Parse(q[0], MgInv), nP = Mathf.Max(1, int.Parse(q[1], MgInv));
                int lo = (int)((long)places.Count * k / nP), hi = (int)((long)places.Count * (k + 1) / nP);
                places = places.GetRange(lo, hi - lo);
                partNote = $" (PSX_MERGES_PART {part}: places {lo}..{hi - 1})";
            }

            // ---- their pieces and tiles ----
            var segL = new List<MgSeg>(8); var segR = new List<MgSeg>(8); var segT = new List<MgSeg>(8);
            var need = new bool[map.edges.Length];
            var seenT = new HashSet<long>(); var tiles = new List<(int tx, int tz)>();
            void AddTiles(List<MgSeg> segs, float reach)
            {
                for (float d = 0f; d <= reach + 0.01f; d += 8f)
                {
                    if (!MgAt(segs, d, out var e, out float s)) break;
                    need[e.index] = true;
                    var pt = e.PointAt(s);
                    float rr = MgRayM + 2f;
                    int x0 = Mathf.FloorToInt((pt.x - rr) / T), x1 = Mathf.FloorToInt((pt.x + rr) / T), z0 = Mathf.FloorToInt((pt.y - rr) / T), z1 = Mathf.FloorToInt((pt.y + rr) / T);
                    for (int tx = x0; tx <= x1; tx++) for (int tz = z0; tz <= z1; tz++) if (seenT.Add(((long)tx << 32) ^ (uint)tz)) tiles.Add((tx, tz));
                }
            }
            foreach (var p in places)
            {
                p.reachL = MgWalk(map, p.legL, p.node, MgReachM, segL); p.reachR = MgWalk(map, p.legR, p.node, MgReachM, segR); p.reachT = MgWalk(map, p.trunk, p.node, MgReachM, segT);
                AddTiles(segL, p.reachL); AddTiles(segR, p.reachR); AddTiles(segT, p.reachT);
            }
            tiles.Sort((a, b) => a.tz != b.tz ? a.tz.CompareTo(b.tz) : a.tx.CompareTo(b.tx));
            line($"MERGES '{tag}': graph {map.graphHash:x8}; {all} merges and splits of one-way roads in the city, {places.Count} read{partNote}; {tiles.Count} road tiles to build");
            {
                var zr = new StringBuilder();
                foreach (var kv in CityMeshes.ZoneRejects) zr.Append(zr.Length > 0 ? "; " : "").Append(kv.Key).Append(' ').Append(kv.Value);
                line($"  merge zones built {CityMeshes.Zones.Count}; branches turned away: {zr}");
                // (12-13) every zone, for the neighbours' check: a re-lay at one node must not drop another node's zone
                var zl = new StringBuilder();
                foreach (var z in CityMeshes.Zones) zl.Append(z.node).Append(' ').Append(z.branch).Append(' ').Append(z.host).Append(' ').Append(z.style).Append(' ').Append(z.k).Append((char)10);
                File.WriteAllText(Path.Combine(root, "city_sanity_merges_zones" + suffix + ".txt"), zl.ToString());
                // (12-13, the nose round) PSX_MERGES_ZONEPROBE=1 with PSX_MERGES_NODES: each listed node's zones as the model
                // has them (the nose, the widths, the taper) and the host's extents sampled through the zone
                if (Environment.GetEnvironmentVariable("PSX_MERGES_ZONEPROBE") == "1" && !string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("PSX_MERGES_NODES")))
                {
                    var want = new HashSet<int>();
                    foreach (var q in Environment.GetEnvironmentVariable("PSX_MERGES_NODES").Split(',', ' ', ';', '+')) if (int.TryParse(q.Trim(), out int wn)) want.Add(wn);
                    var zp = new StringBuilder(); char NL = (char)10;
                    foreach (var z in CityMeshes.Zones)
                    {
                        if (!want.Contains(z.node)) continue;
                        zp.Append($"ZONE n{z.node} branch e{z.branch} host e{z.host} other e{z.other} {(z.merge ? "merge" : "split")} style {z.style} k {z.k} side {z.side}/{z.sideOther} theta {z.theta:0.0} D {z.D:0.0} wN {z.wN:0.00} target {z.target:0.00} ls {z.ls:0.0} xf {z.xf:0.0} lt {z.lt:0.0} ltRule {z.ltRule:0.0} lReq {z.lReq:0.0} need {z.need:0.0} avail {z.avail:0.0} clamp '{z.clamp}' brLaneW {z.brLaneW:0.00} fil {z.filTheta:0.0}deg R{z.filR:0.0} T{z.filT:0.0} D{z.filD:0.00} '{z.filSkip}' b2b {z.backToBack} mismatch {z.sideMismatch} v {z.vHost:0}/{z.vRamp:0} cut e{z.cutEdge}@{z.sCut:0.0} endHost e{z.endHost}@{z.endHostS:0.0}").Append(NL);
                        float[] xs = { z.D + 4f, z.D + 0.5f, z.D - 0.5f, z.D - 2f, z.D - 6f, z.D - 12f, z.D * 0.5f, 2f, -2f, -10f, -30f, -60f, -100f };
                        foreach (float x in xs)
                        {
                            if (!z.HostAt(map, x, out var H, out float sH, out int sideH)) { zp.Append($"  x {x:0.0}: no host").Append(NL); continue; }
                            LineModel.ExtentsNoAux(H, sH, out float m0, out float p0); LineModel.Extents(H, sH, out float m1, out float p1);
                            float no = sideH > 0 ? p0 : m0, with = sideH > 0 ? p1 : m1;
                            zp.Append($"  x {x:0.0}: e{H.index}@{sH:0.0} side {sideH} lanes {H.lanes} extent no-aux {no:0.00} with {with:0.00} (aux {with - no:0.00}) AuxWidth {LineModel.AuxWidth(H, sH, sideH):0.00} line shift {LineModel.AuxLineShift(H, sH, sideH):0.00} other side {(sideH > 0 ? m1 : p1):0.00} shl {H.shl:0.00} shr {H.shr:0.00}");
                            if (H.lmEase != null) foreach (var ez in H.lmEase) if (ez.aux && (ez.side > 0) == (sideH > 0)) zp.Append($" | aux zone {ez.auxZone} arm {ez.auxArm} D {ez.auxD:0.0} wN {ez.auxWN:0.00} W {ez.auxW:0.00} ls {ez.auxLs:0.0} xf {ez.auxXF:0.0} lt {ez.auxLt:0.0} = {LineModel.AuxAt(H, ez, sH):0.00}");
                            zp.Append(NL);
                        }
                        // (12-13, past midnight) every ease on the trunk's first pieces: the lane model's own eases beside the zone's
                        foreach (float xe in new[] { -2f, -100f })
                        {
                            if (!z.HostAt(map, xe, out var HE, out float sE, out int sdE) || HE.lmEase == null) continue;
                            zp.Append($"  eases on e{HE.index} (x {xe:0}, zone side {sdE}, length {HE.length:0.0}, lanes {HE.lanes}):").Append(NL);
                            foreach (var q in HE.lmEase)
                                zp.Append($"    side {q.side} fromA {q.fromA} d0 {q.d0:0.0} len {q.len:0.0} dw {q.dw:0.00} dwOther {q.dwOther:0.00} span {q.span:0.00} narrow {q.narrow} twoRole {q.twoRole} relay {q.relay} shift {q.shift} widen {q.widen} centreOnly {q.centreOnly} coin {q.coin} narrowFlip {q.narrowFlip} aux {q.aux} tag {q.tag} partner {(q.partner == null ? "-" : string.Join("/", System.Array.ConvertAll(q.partner, v => v.ToString("0.00"))))}").Append(NL);
                        }
                        var CE = map.edges[z.cutEdge];
                        foreach (float ds in new[] { -6f, -2f, 0f, 2f, 6f })
                        {
                            float sc = Mathf.Clamp(z.sCut + ds, 0f, CE.length); LineModel.Extents(CE, sc, out float cm, out float cp);
                            zp.Append($"  ramp e{CE.index}@{sc:0.0}: minus {cm:0.00} plus {cp:0.00} lanes {CE.lanes} shl {CE.shl:0.00} shr {CE.shr:0.00} innerSide {z.innerSide}").Append(NL);
                        }
                    }
                    zp.Append("ZONE TRACE (every zone decision at the listed nodes' edges)").Append(NL).Append(CityMeshes.ZoneTrace.ToString());
                    File.WriteAllText(Path.Combine(root, "city_sanity_merges_zoneprobe" + suffix + ".txt"), zp.ToString());
                }
            }
            line("  the mirror taper: " + (CityMeshes.MergeMirrorLog.Count == 0 ? "no zone" : string.Join("; ", CityMeshes.MergeMirrorLog)) + " (mode " + CityMeshes.MergeMirrorMode + ")");
            line("  one pavement through a merge: " + (CityMeshes.MergeAgeLog.Count == 0 ? "no ramp" : string.Join("; ", CityMeshes.MergeAgeLog)));
            line("  the trunk's own wobble: " + (CityMeshes.MergeSmoothLog.Count == 0 ? "no node" : string.Join("; ", CityMeshes.MergeSmoothLog)));
            line("  the second lane on a taper: " + (CityMeshes.MergeOpenLog.Count == 0 ? "no node" : string.Join("; ", CityMeshes.MergeOpenLog)));
            line("  the outer pavement edge: " + (mgEdgeOwn ? "the merge's own ribbons' (12-13 night; PSX_MERGES_EDGE=old for the definition before: a gore's quads on a leg's outer side counted, so the edge could hop onto a neighbouring road's)" : "OLD DEFINITION (PSX_MERGES_EDGE=old): gore quads count on a leg's outer side too"));
            line("  the nose: one taper at " + (CityMeshes.MergeNoseZones.Count == 0 ? "no zone" : "n" + string.Join(", n", new SortedSet<int>(CityMeshes.MergeNoseZones))) + " (mode " + CityMeshes.MergeNoseMode + ")" + (CityMeshes.MergeNoseLeft.Count > 0 ? "; " + string.Join("; ", CityMeshes.MergeNoseLeft) : ""));
            line("  the fix: " + LineModel.MergeReport() + (MergeFix.On && CityMeshes.MergeThroughNodes.Count > 0 ? "; through pair from the lane data at n" + string.Join(", n", CityMeshes.MergeThroughNodes) : ""));
            if (MergeFix.On && CityMeshes.MergeAlignBranches.Count > 0)
            {
                // a branch laid beside its host runs in to the node under the host's lanes: is there a merge zone to carry them?
                var zoned = new HashSet<long>();
                foreach (var z in CityMeshes.Zones) zoned.Add(((long)z.node << 32) ^ (uint)z.branch);
                int noZone = 0; var nz = new StringBuilder();
                foreach (var (nd, ed) in CityMeshes.MergeAlignBranches)
                    if (!zoned.Contains(((long)nd << 32) ^ (uint)ed)) { noZone++; if (noZone <= 40) nz.Append(" n").Append(nd); }
                line($"  branches laid {CityMeshes.MergeAlignBranches.Count}; with NO merge zone at their node (the run in to the node is then drawn) {noZone}:{nz}");
            }
            if (MergeFix.On)
            {
                // the tiles the alignment touches (every moved edge, and 40 m round it), for the line gate's PSX_LG_TILES A/B
                var tl = new StringBuilder(); var seenA = new HashSet<long>();
                foreach (int ei in CityMeshes.MergeAlignEdges)
                {
                    var e = map.edges[ei];
                    for (float s = 0f; ; s += 4f)
                    {
                        var pt = e.PointAt(Mathf.Min(s, e.length));
                        int x0 = Mathf.FloorToInt((pt.x - 40f) / T), x1 = Mathf.FloorToInt((pt.x + 40f) / T), z0 = Mathf.FloorToInt((pt.y - 40f) / T), z1 = Mathf.FloorToInt((pt.y + 40f) / T);
                        for (int tx = x0; tx <= x1; tx++) for (int tz = z0; tz <= z1; tz++) if (seenA.Add(((long)tx << 32) ^ (uint)tz)) tl.Append(tx).Append(' ').Append(tz).Append((char)10);
                        if (s >= e.length) break;
                    }
                }
                // and 170 m round every node whose through pair the lane data changed (its trims change with no edge moved)
                foreach (int nd in CityMeshes.MergeThroughNodes)
                {
                    var pn = map.nodes[nd];
                    for (int tx = Mathf.FloorToInt((pn.x - 170f) / T); tx <= Mathf.FloorToInt((pn.x + 170f) / T); tx++)
                        for (int tz = Mathf.FloorToInt((pn.y - 170f) / T); tz <= Mathf.FloorToInt((pn.y + 170f) / T); tz++)
                            if (seenA.Add(((long)tx << 32) ^ (uint)tz)) tl.Append(tx).Append(' ').Append(tz).Append((char)10);
                }
                File.WriteAllText(Path.Combine(root, "city_sanity_merges_tiles.txt"), tl.ToString());
                File.WriteAllLines(Path.Combine(root, "city_sanity_merges_align_log.txt"), CityMeshes.MergeAlignLog);
                line($"  {CityMeshes.MergeAlignEdges.Count} edges moved ({string.Join(" ", CityMeshes.MergeAlignEdges.ConvertAll(i => "e" + i + ":" + map.edges[i].length.ToString("0.00")))}), {seenA.Count} tiles (city_sanity_merges_tiles.txt)");
            }

            var noBld = new Dictionary<long, List<CityBuildings.B>>();
            bool tapWas = CityMeshes.RecordTap;
            CityMeshes.RecordTap = true;
            try
            {
                foreach (var (tx, tz) in tiles)
                {
                    var tm = CityMeshes.Build(map, t, noBld, tx, tz);
                    if (tm == null) continue;
                    lgTiles++;
                    LgCollect(map, tx, tz, tm, null, default, 0f);
                    foreach (var m in new[] { tm.ground, tm.roads, tm.barriers, tm.kerbs, tm.water, tm.banks, tm.buildings, tm.buildingCollider, tm.lampPosts })
                        if (m != null) UnityEngine.Object.DestroyImmediate(m);
                    if (lgTiles % 250 == 0) Debug.Log($"[Merges] {lgTiles} of {tiles.Count} tiles, {clock.Elapsed.TotalSeconds:0} s");
                }
            }
            finally { CityMeshes.RecordTap = tapWas; }
            double buildS = clock.Elapsed.TotalSeconds;
            MgBuildPaintGrid(need);
            line($"  built {lgTiles} tiles in {buildS:0} s ({(lgTiles > 0 ? 1000.0 * buildS / lgTiles : 0):0} ms a tile); {lgQuads} ribbon quads read ({lgPaintQuads} paint)");

            // ---- judge ----
            StringBuilder dump = dumpNodes != null ? new StringBuilder("node\tside\tj\tu\tedge\ts\tcx\tcz\txR\txL\tRx\tRz\tLx\tLz\thits (x:kind)\tbands\ty\n") : null;
            var csv = new StringBuilder("node,x,z,kind,merge,legL,legR,trunk,name,reachL,reachR,reachT,Y1L_m,Y1L_D,Y1R_m,Y1R_D,Y1_unread,Y2e,Y2w,Y2t,Y2s,Y3_m,lanes_in,lanes_out,no_pavement_sections,Y1kL_deg,Y1kR_deg,Y1k_seen,Y1k_gate,Y1L_what,Y1R_what\n");
            var allowed = new HashSet<int>();
            var st = new List<MgSt>(256); var hits = new List<MgHit>(2048);
            var seenEv = new HashSet<long>();
            foreach (var p in places)
            {
                MgWalk(map, p.legL, p.node, MgReachM, segL); MgWalk(map, p.legR, p.node, MgReachM, segR); MgWalk(map, p.trunk, p.node, MgReachM, segT);
                allowed.Clear();
                foreach (var sg in segL) allowed.Add(sg.e.index); foreach (var sg in segR) allowed.Add(sg.e.index); foreach (var sg in segT) allowed.Add(sg.e.index);
                for (int side = 0; side < 2; side++)
                {
                    var segs = side == 0 ? segL : segR; float reach = side == 0 ? p.reachL : p.reachR;
                    MgSections(p, segs, reach, segT, p.reachT, allowed, st, hits);
                    MgJudgeSide(map, p, side, st, hits, seenEv, dump);
                }
                var nm = string.IsNullOrEmpty(p.trunk.name) ? (string.IsNullOrEmpty(p.legL.name) ? p.legR.name : p.legL.name) : p.trunk.name;
                csv.Append(p.node).Append(',').Append(p.at.x.ToString("0.0", MgInv)).Append(',').Append(p.at.y.ToString("0.0", MgInv)).Append(',')
                   .Append(p.kind).Append(',').Append(p.merge ? 1 : 0).Append(',').Append(p.legL.index).Append(',').Append(p.legR.index).Append(',').Append(p.trunk.index).Append(',')
                   .Append('"').Append((nm ?? "").Replace("\"", "'")).Append("\",")
                   .Append(p.reachL.ToString("0", MgInv)).Append(',').Append(p.reachR.ToString("0", MgInv)).Append(',').Append(p.reachT.ToString("0", MgInv)).Append(',')
                   .Append(p.y1L.ToString("0.00", MgInv)).Append(',').Append(p.y1LD.ToString("0", MgInv)).Append(',').Append(p.y1R.ToString("0.00", MgInv)).Append(',').Append(p.y1RD.ToString("0", MgInv)).Append(',')
                   .Append(p.unreadL + p.unreadR).Append(',').Append(p.y2e).Append(',').Append(p.y2w).Append(',').Append(p.y2t).Append(',').Append(p.y2s).Append(',')
                   .Append(p.y3m.ToString("0", MgInv)).Append(',').Append(p.lanesIn).Append(',').Append(p.lanesOut).Append(',').Append(p.noPave).Append(',')
                   .Append(p.kL.ToString("0.0", MgInv)).Append(',').Append(p.kR.ToString("0.0", MgInv)).Append(',').Append(p.kSeen).Append(',').Append(p.kGate).Append(',')
                   .Append('"').Append(p.y1LWhat).Append("\",\"").Append(p.y1RWhat).Append("\"\n");
            }

            // ---- the lines ----
            int sides = 0, s03 = 0, s1 = 0, s18 = 0, n03 = 0, n1 = 0, n18 = 0, unread = 0;
            int y2e = 0, y2w = 0, y2t = 0, y2s = 0, y2n = 0, y3n = 0; float y3m = 0f, worst = 0f; MgPlace worstP = null;
            int kPlaces = 0, kSeen = 0, kGate = 0, kGatePlaces = 0; float kWorst = 0f; MgPlace kWorstP = null;
            var byKind = new SortedDictionary<string, int[]>();
            foreach (var p in places)
            {
                sides += 2; unread += p.slits;
                float m = Mathf.Max(p.y1L, p.y1R);
                if (p.y1L >= 0.3f) s03++; if (p.y1R >= 0.3f) s03++; if (p.y1L >= 1f) s1++; if (p.y1R >= 1f) s1++; if (p.y1L >= 1.8f) s18++; if (p.y1R >= 1.8f) s18++;
                if (m >= 0.3f) n03++; if (m >= 1f) n1++; if (m >= 1.8f) n18++;
                if (m > worst) { worst = m; worstP = p; }
                kSeen += p.kSeen; kGate += p.kGate; if (p.kSeen > 0) kPlaces++; if (p.kGate > 0) kGatePlaces++;
                if (Mathf.Max(p.kL, p.kR) > kWorst) { kWorst = Mathf.Max(p.kL, p.kR); kWorstP = p; }
                y2e += p.y2e; y2w += p.y2w; y2t += p.y2t; y2s += p.y2s; if (p.y2e + p.y2w + p.y2t + p.y2s > 0) y2n++;
                if (p.y3m >= 6f) { y3n++; y3m += p.y3m; }
                if (!byKind.TryGetValue(p.kind, out var k)) byKind[p.kind] = k = new int[7];
                k[0]++; if (m >= 0.3f) k[1]++; if (m >= 1f) k[2]++; if (m >= 1.8f) k[3]++; if (p.y2e + p.y2w + p.y2t + p.y2s > 0) k[4]++; if (p.y3m >= 6f) k[5]++; if (p.kSeen > 0) k[6]++;
            }
            report("Y1", n03, string.Format(MgInv,
                "merges and splits whose outer pavement edge (the merge's own ribbons) or outer solid line steps or S-jogs >= 0.3 m sideways on the place's own stretch, as drawn in the world frame (the swing off 8 / 16 / 32 / 64 m chords to one side and then the other, each over what two curves of the road's minimum radius give); >= 1 m {0}, >= 1.8 m {1}; by side {2} / {3} / {4} of {5} sides at {6} places; worst {7:0.00} m at n{8} ({9:0},{10:0}); single-section slits taken out {11}",
                n1, n18, s03, s1, s18, sides, places.Count, worst, worstP != null ? worstP.node : -1, worstP != null ? worstP.at.x : 0f, worstP != null ? worstP.at.y : 0f, unread));
            report("Y1k", kPlaces, string.Format(MgInv,
                "merges and splits whose outer pavement edge or outer solid line turns {0:0} deg or more at a point on the place's own stretch (the gate's KINK measure, no excuses): {1} such angle points; over the gate's own limit (0.75 deg at 45 mph and above, 2 deg below) {2} at {3} places; sharpest {4:0.0} deg at n{5}",
                MgKinkSeenDeg, kSeen, kGate, kGatePlaces, kWorst, kWorstP != null ? kWorstP.node : -1));
            report("Y2", y2e + y2w + y2t + y2s, string.Format(MgInv,
                "stretches of 10 m and more where a painted lane is over 5.5 m wide with no line to split it and no taper, at {0} places (unmarked width: lanes run together, a lane twice as wide as its neighbours); the first draft's lane-end classes Y2e / Y2t / Y2s are not judged ({1} {3} {4}; see the file header)",
                y2n, y2e, y2w, y2t, y2s));
            report("Y3", y3n, string.Format(MgInv, "merges and splits with 6 m or more of paint drawn twice (two lines of its pieces side by side within 0.45 m, not a gore's closing V); {0:0} m in all", y3m));
            foreach (var kv in byKind)
                line(string.Format(MgInv, "  {0}: {1} places; Y1 >= 0.3 m {2}, >= 1 m {3}, >= 1.8 m {4}; Y1k {7}; Y2 {5}; Y3 {6}", kv.Key, kv.Value[0], kv.Value[1], kv.Value[2], kv.Value[3], kv.Value[4], kv.Value[5], kv.Value[6]));
            File.WriteAllText(Path.Combine(root, "city_sanity_merges" + suffix + ".csv"), csv.ToString());
            var ev = new StringBuilder("class,node,x,z,m,d,what\n");
            foreach (var e in mgEvents)
                ev.Append(e.cls).Append(',').Append(e.node).Append(',').Append(e.x.ToString("0.0", MgInv)).Append(',').Append(e.z.ToString("0.0", MgInv)).Append(',')
                  .Append(e.m.ToString("0.00", MgInv)).Append(',').Append(e.d.ToString("0", MgInv)).Append(",\"").Append(e.what).Append("\"\n");
            File.WriteAllText(Path.Combine(root, "city_sanity_merges_events" + suffix + ".csv"), ev.ToString());
            if (dump != null) File.WriteAllText(Path.Combine(root, "city_sanity_merges_dump" + suffix + ".tsv"), dump.ToString());
            line($"  merges CSV: city_sanity_merges{suffix}.csv, events city_sanity_merges_events{suffix}.csv ({mgEvents.Count}); judged in {clock.Elapsed.TotalSeconds - buildS:0} s");
            lgPieces = null; lgSpans = null; lgPolys.Clear(); lgPolyGrid.Clear(); mgPaintGrid = null; mgRunsOn = null;
        }

        /// <summary>The sections along one leg and on along the trunk, in travel order (u &lt; 0 before the node).</summary>
        static void MgSections(MgPlace p, List<MgSeg> leg, float reachLeg, List<MgSeg> trunk, float reachTrunk, HashSet<int> allowed, List<MgSt> st, List<MgHit> hits)
        {
            st.Clear(); hits.Clear();
            void Add(List<MgSeg> segs, float d, float u)
            {
                if (!MgAt(segs, d, out var e, out float s)) return;
                var tt = e.TangentAt(s);
                var x = new MgSt { u = u, e = e, s = s, c = e.PointAt(s), tt = tt, nl = new Vector2(-tt.y, tt.x), y = e.YAt(s), h0 = hits.Count };
                if (MgCover(x.c, x.tt, x.nl, x.y, allowed, out x.xR, out x.xL)) MgHits(x.c, x.tt, x.nl, x.y, x.xR, x.xL, allowed, hits);
                x.hn = hits.Count - x.h0;
                st.Add(x);
            }
            var up = p.merge ? leg : trunk; float upReach = p.merge ? reachLeg : reachTrunk;
            var dn = p.merge ? trunk : leg; float dnReach = p.merge ? reachTrunk : reachLeg;
            int nUp = Mathf.FloorToInt(upReach / MgStepM), nDn = Mathf.FloorToInt(dnReach / MgStepM);
            for (int k = nUp; k >= 1; k--) Add(up, k * MgStepM, -k * MgStepM);
            for (int k = 1; k <= nDn; k++) Add(dn, k * MgStepM, k * MgStepM);
        }

        static float MgOff(Vector2 a, Vector2 b, Vector2 q) { var c = b - a; float m = c.magnitude; return m > 1e-4f ? (c.x * (q.y - a.y) - c.y * (q.x - a.x)) / m : 0f; }

        static void MgEvent1(HashSet<long> seen, string cls, int node, Vector2 at, float m, float d, string what, ref int counter)
        {
            long key = ((long)cls.GetHashCode() << 40) ^ ((long)Mathf.FloorToInt(at.x / 6f) << 20) ^ (uint)Mathf.FloorToInt(at.y / 6f);
            if (!seen.Add(key)) return;
            counter++;
            mgEvents.Add(new MgEvent { cls = cls, node = node, x = at.x, z = at.y, m = m, d = d, what = what });
        }

        static void MgJudgeSide(CityMap map, MgPlace p, int side, List<MgSt> st, List<MgHit> hits, HashSet<long> seenEv, StringBuilder dump)
        {
            int n = st.Count;
            if (n < 6) return;
            // one section's slit (a seam between two pieces read as the pavement's end at that one cross-line: the edge
            // 0.4 m or more off BOTH neighbours' median) is not an edge: taken out, counted (csv: slits)
            for (int pass = 0; pass < 2; pass++)
                for (int j = 1; j + 1 < n; j++)
                {
                    float a = pass == 0 ? st[j - 1].xL : st[j - 1].xR, b = pass == 0 ? st[j].xL : st[j].xR, c = pass == 0 ? st[j + 1].xL : st[j + 1].xR;
                    if (float.IsNaN(a) || float.IsNaN(b) || float.IsNaN(c)) continue;
                    float med = Mathf.Max(Mathf.Min(a, b), Mathf.Min(Mathf.Max(a, b), c));
                    if (Mathf.Abs(b - med) < 0.4f) continue;
                    var sj = st[j]; if (pass == 0) sj.xL = med; else sj.xR = med; st[j] = sj;
                    p.slits++;
                }
            // ---------------- Y1: the outer pavement edge and the outermost solid line ----------------
            var pts = new List<Vector2>(n); var src = new List<int>(n); var r = new List<Vector2>(n * 2 + 8); var rs = new List<int>(n * 2 + 8);
            float worst = 0f, worstD = 0f; string worstWhat = ""; Vector2 worstAt = default; int unread = 0;
            // the place's own stretch (see the header): read on to MgTrunkReadM along the trunk, counted to MgTrunkOwnM
            bool Read(float u) => p.merge ? u <= MgTrunkReadM : u >= -MgTrunkReadM;
            bool Own(float u) => p.merge ? u <= MgTrunkOwnM : u >= -MgTrunkOwnM;
            float worstK = 0f; var kinks = new List<(Vector2 p, float k)>(4);
            for (int pass = 0; pass < 2; pass++)
            {
                pts.Clear(); src.Clear();
                for (int j = 0; j < n; j++)
                {
                    var s = st[j];
                    if (!Read(s.u)) continue;
                    if (float.IsNaN(s.xL)) { if (pass == 0) p.noPave++; continue; }
                    float x;
                    if (pass == 0) x = side == 0 ? s.xL : s.xR;
                    else
                    {
                        x = float.NaN;
                        for (int q = 0; q < s.hn; q++)
                        {
                            var hq = hits[s.h0 + q];
                            if (hq.broken) continue;
                            if (side == 0) { if (hq.x >= s.xL - MgShoulderMaxM && (float.IsNaN(x) || hq.x > x)) x = hq.x; }
                            else if (hq.x <= s.xR + MgShoulderMaxM && (float.IsNaN(x) || hq.x < x)) x = hq.x;
                        }
                        if (float.IsNaN(x)) continue;
                    }
                    pts.Add(s.c + s.nl * x); src.Add(j);
                }
                // a single point 0.4 m or more off the line through its neighbours (a stray mark, a seam's slit) is dropped
                for (int q = pts.Count - 2; q >= 1; q--)
                {
                    var a = pts[q - 1]; var c = pts[q + 1] - a; float m = c.magnitude;
                    if (m < 1e-3f || m > 9f) continue;
                    if (Mathf.Abs((c.x * (pts[q].y - a.y) - c.y * (pts[q].x - a.x)) / m) >= 0.4f
                        && (q < 2 || q + 2 >= pts.Count || Mathf.Abs(MgOff(pts[q - 2], pts[q + 2], pts[q - 1])) < 0.2f)) { pts.RemoveAt(q); src.RemoveAt(q); }
                }
                MgResample(pts, src, r, rs);
                int own0 = -1, own1 = -1;
                for (int i = 0; i < r.Count; i++) if (Own(st[rs[i]].u)) { if (own0 < 0) own0 = i; own1 = i; }
                if (own0 < 0) continue;
                kinks.Clear();
                float kk = MgKinks(r, own0, own1, i => (st[rs[i]].e, st[rs[i]].s), out var kAt, out int kSeen, out int kGate, kinks);
                p.kSeen += kSeen; p.kGate += kGate; if (kk > worstK) worstK = kk;
                foreach (var (kp, kv) in kinks)
                {
                    int dummyK = 0;
                    MgEvent1(seenEv, pass == 0 ? (side == 0 ? "Y1k edge L" : "Y1k edge R") : (side == 0 ? "Y1k line L" : "Y1k line R"), p.node, kp, kv, 0f, string.Format(MgInv, "turns {0:0.0} deg at a point", kv), ref dummyK);
                }
                float w = MgSwing(r, own0, own1, i => (st[rs[i]].e, st[rs[i]].s), out float d, out var at, out string what); int ur = 0;
                unread += ur;
                if (w > worst) { worst = w; worstD = d; worstAt = at; worstWhat = (pass == 0 ? "pavement edge " : "outer solid line ") + what; }
                if (w >= 0.3f)
                {
                    int dummy = 0;
                    MgEvent1(seenEv, pass == 0 ? (side == 0 ? "Y1 edge L" : "Y1 edge R") : (side == 0 ? "Y1 line L" : "Y1 line R"), p.node, at, w, d, what, ref dummy);
                }
            }
            if (side == 0) { p.y1L = worst; p.y1LD = worstD; p.y1LWhat = worstWhat; p.unreadL = unread; p.kL = worstK; }
            else { p.y1R = worst; p.y1RD = worstD; p.y1RWhat = worstWhat; p.unreadR = unread; p.kR = worstK; }

            // ---------------- the painted lines as tracks ----------------
            var tracks = new List<MgTrack>(16); var open = new List<MgTrack>(16);
            // (12-09) THE WALK'S OWN DRIFT. Between a nose and its node the branch's walk crosses its host's lanes at the
            // map's angle, so every line there slides sideways in the walk's frame (0.17 m a metre at n2302) and a
            // broken or dotted line's next piece, 9 to 14 m on, fell outside the link's tolerance: lines that are
            // painted read as missing (Y2 1 -> 4 at n2302 on 12-08). The slide of one section is the median step of
            // the lines hit in it AND in the section before; hits are linked in the frame with that slide taken out.
            var drift = new float[n]; var stepBuf = new List<float>(8);
            for (int j = 1; j < n; j++)
            {
                stepBuf.Clear();
                var s1 = st[j]; var s0 = st[j - 1];
                for (int q = 0; q < s1.hn; q++)
                {
                    float x = hits[s1.h0 + q].x, bestD = 0.6f; bool got = false;
                    for (int r0 = 0; r0 < s0.hn; r0++) { float d = x - hits[s0.h0 + r0].x; if (Mathf.Abs(d) < Mathf.Abs(bestD)) { bestD = d; got = true; } }
                    if (got) stepBuf.Add(bestD);
                }
                stepBuf.Sort();
                drift[j] = drift[j - 1] + (stepBuf.Count > 0 ? stepBuf[stepBuf.Count / 2] : 0f);
            }
            for (int j = 0; j < n; j++)
            {
                var s = st[j];
                for (int q = 0; q < s.hn; q++)
                {
                    var hq = hits[s.h0 + q];
                    MgTrack best = null; float bd = float.MaxValue;
                    foreach (var tr in open)
                    {
                        if (tr.lastJ == j || j - tr.lastJ > 9) continue;
                        float tol = 0.3f + 0.05f * (j - tr.lastJ) * MgStepM;
                        float dd = Mathf.Abs((hq.x - drift[j]) - (tr.lastX - drift[tr.lastJ]));
                        if (dd <= tol && dd < bd) { bd = dd; best = tr; }
                    }
                    if (best == null) { best = new MgTrack { j0 = j }; tracks.Add(best); open.Add(best); }
                    best.at.Add((j, hq.x)); best.lastJ = j; best.lastX = hq.x; best.j1 = j; best.hits++;
                    if (hq.broken) best.brokenHits++; if (hq.yellow) best.yellowHits++;
                    if (hq.tk == LineModel.KEdgeM) best.edgeMHits++; else if (hq.tk == LineModel.KEdgeP) best.edgePHits++;
                }
                open.RemoveAll(tr => j - tr.lastJ > 9);
            }
            tracks.RemoveAll(tr => tr.hits < 2);
            foreach (var tr in tracks)
            {
                tr.x = new float[tr.j1 - tr.j0 + 1];
                for (int k = 0; k + 1 < tr.at.Count; k++)
                {
                    var (ja, xa) = tr.at[k]; var (jb, xb) = tr.at[k + 1];
                    for (int j = ja; j <= jb; j++) tr.x[j - tr.j0] = jb == ja ? xa : Mathf.Lerp(xa, xb, (j - ja) / (float)(jb - ja));
                }
                tr.solid = tr.brokenHits * 2 < tr.hits && tr.hits >= 0.7f * (tr.j1 - tr.j0 + 1);
                tr.yellow = tr.yellowHits * 2 > tr.hits;
                tr.edgeM = tr.edgeMHits * 2 > tr.hits; tr.edgeP = tr.edgePHits * 2 > tr.hits;
            }

            // ---------------- Y3: paint drawn twice ----------------
            {
                int dbl = 0; float prevSep = float.NaN, prevX = float.NaN; int prevJ = -100; Vector2 first = default; bool any = false;
                for (int j = 0; j < n; j++)
                {
                    var s = st[j];
                    if (!Own(s.u)) continue;
                    for (int q = 0; q + 1 < s.hn; q++)
                    {
                        var a = hits[s.h0 + q]; var b = hits[s.h0 + q + 1];
                        float sep = b.x - a.x;
                        if (sep > MgDoubleM) continue;
                        float xm = 0.5f * (a.x + b.x);
                        // side by side: the same gap as at the last doubled section near it (a gore's V closes instead)
                        if (j - prevJ <= 4 && Mathf.Abs(xm - prevX) < 0.6f && Mathf.Abs(sep - prevSep) <= 0.015f * (j - prevJ))
                        {
                            dbl++;
                            if (!any) { any = true; first = s.c + s.nl * xm; }
                        }
                        prevSep = sep; prevX = xm; prevJ = j;
                    }
                }
                float m = (dbl + (dbl > 0 ? 1 : 0)) * MgStepM;
                if (m >= 6f)
                {
                    int dummy = 0; int before = mgEvents.Count;
                    MgEvent1(seenEv, "Y3", p.node, first, m, 0f, "two painted lines side by side within 0.45 m", ref dummy);
                    if (mgEvents.Count > before) p.y3m += m;
                }
            }

            // ---------------- Y2: a lane over 5.5 m wide with no line to split it and no taper ----------------
            // (the first draft followed every painted lane section to section and judged how each ended: Y2e / Y2t / Y2s.
            //  On the first 37 places it gave 232 cases, most of them gore wedges and shoulders read as lanes; replaced
            //  before any baseline by the one case that reads cleanly: unmarked width.)
            // Each section: the painted lines present (the tracks above, a broken line carried across its gaps), inside
            // the outer SOLID lines; a gap between two neighbouring lines over 5.5 m is a wide lane there - unless both
            // are solid and the section has other lines (a gore or a painted median), or it lies left of a yellow line.
            var bands = new List<MgBand>[n]; var seps = new List<MgSep>(16);
            var wideW = new float[n]; var wideX = new float[n];
            for (int j = 0; j < n; j++)
            {
                var s = st[j];
                var bl = bands[j] = new List<MgBand>(8);
                if (float.IsNaN(s.xL)) continue;
                // (12-09) a leg between its nose and the node has no ribbon of its own (the host carries its lanes): its
                // walk there runs askew under the host's lines, which are read on the host's own walk
                bool ownLine = s.hn == 0;
                for (int q = 0; q < s.hn && !ownLine; q++) ownLine = hits[s.h0 + q].edge == s.e.index;
                if (!ownLine) continue;
                seps.Clear();
                foreach (var tr in tracks)
                {
                    if (j < tr.j0 || j > tr.j1) continue;
                    float x = tr.x[j - tr.j0];
                    if (x <= s.xR - 0.3f || x >= s.xL + 0.3f) continue;
                    seps.Add(new MgSep { x = x, type = (byte)(tr.solid ? 1 : 2), yellow = tr.yellow, edgeM = tr.edgeM, edgeP = tr.edgeP });
                }
                if (seps.Count < 2) continue;
                seps.Sort((a, b) => a.x.CompareTo(b.x));
                int i0 = 0; while (i0 < seps.Count && seps[i0].type != 1) i0++;
                int i1 = seps.Count - 1; while (i1 >= 0 && seps[i1].type != 1) i1--;
                if (i1 <= i0) continue;
                for (int i = i0; i < i1; i++)
                {
                    var a = seps[i]; var b = seps[i + 1];
                    float w = b.x - a.x;
                    if (w < MgLaneMinM) continue;
                    if (a.type == 1 && b.type == 1 && i1 - i0 > 1) continue;
                    if (a.type == 1 && a.yellow) continue;
                    bl.Add(new MgBand { a = a.x, b = b.x, ta = a.type, tb = b.type, ya = a.yellow, track = -1, lim = MgLaneWideM });
                    if (w > MgLaneWideM && w > wideW[j]) { wideW[j] = w; wideX[j] = 0.5f * (a.x + b.x); }
                }
            }
            if (side == 0)
            {
                int jNode = 0; while (jNode < n && st[jNode].u < 0f) jNode++;
                p.lanesIn = bands[Mathf.Max(0, jNode - 15)].Count; p.lanesOut = bands[Mathf.Min(n - 1, jNode + 15)].Count;
            }
            // the stretches: sections in a row (one may miss) whose wide lane's middle holds within 2.5 m; 10 m and more;
            // not a taper (narrowing along travel at the speed's rate - 25:1 at a ramp terminal - or opening at 8:1)
            for (int j = 0; j < n;)
            {
                if (wideW[j] <= 0f) { j++; continue; }
                int last = j;
                for (int k = j + 1; k < n && k - last <= 2; k++)
                    if (wideW[k] > 0f) { if (Mathf.Abs(wideX[k] - wideX[last]) > 2.5f) break; last = k; }
                float len = (last - j + 1) * MgStepM, wMax = 0f;
                for (int k = j; k <= last; k++) wMax = Mathf.Max(wMax, wideW[k]);
                int jm = (j + last) / 2;
                var eM = st[jm].e;
                float mph = LineGateRules.Mph(eM), rate = LineGateRules.TaperRate(mph);
                if (LgAtRampTerminal(map, eM.index, st[jm].s)) rate = Mathf.Min(rate, LineGateRules.TerminalRate);
                float dw = wideW[last] - wideW[j];
                bool taper = Mathf.Abs(dw) >= 0.5f && len >= LineGateRules.TaperTol * (dw < 0f ? rate : 8f) * Mathf.Abs(dw);
                if (len >= 10f && !taper && Own(st[jm].u))
                {
                    int km = jm; while (km <= last && wideW[km] <= 0f) km++;
                    if (km > last) km = j;
                    MgEvent1(seenEv, "Y2w", p.node, st[km].c + st[km].nl * wideX[km], wMax, len,
                             string.Format(MgInv, "a painted lane up to {0:0.0} m wide for {1:0} m with no line to split it and no taper ({2:0.0} m at its start, {3:0.0} m at its end along travel)", wMax, len, wideW[j], wideW[last]), ref p.y2w);
                }
                j = last + 1;
            }

            if (dump != null)
            {
                for (int j = 0; j < n; j++)
                {
                    var s = st[j];
                    var R = s.c + s.nl * s.xR; var L = s.c + s.nl * s.xL;
                    dump.Append(p.node).Append('\t').Append(side == 0 ? 'L' : 'R').Append('\t').Append(j).Append('\t').Append(s.u.ToString("0", MgInv)).Append('\t').Append(s.e.index).Append('\t').Append(s.s.ToString("0.0", MgInv)).Append('\t')
                        .Append(s.c.x.ToString("0.00", MgInv)).Append('\t').Append(s.c.y.ToString("0.00", MgInv)).Append('\t').Append(s.xR.ToString("0.00", MgInv)).Append('\t').Append(s.xL.ToString("0.00", MgInv)).Append('\t')
                        .Append(R.x.ToString("0.00", MgInv)).Append('\t').Append(R.y.ToString("0.00", MgInv)).Append('\t').Append(L.x.ToString("0.00", MgInv)).Append('\t').Append(L.y.ToString("0.00", MgInv)).Append('\t');
                    for (int q = 0; q < s.hn; q++)
                    {
                        var hq = hits[s.h0 + q];
                        dump.Append(hq.x.ToString("0.00", MgInv)).Append(':').Append(hq.yellow ? 'y' : 'w').Append(hq.broken ? 'b' : 's').Append(hq.tk).Append('/').Append(hq.edge).Append(' ');
                    }
                    dump.Append('\t');
                    foreach (var b in bands[j]) dump.Append('[').Append(b.a.ToString("0.0", MgInv)).Append(' ').Append(b.b.ToString("0.0", MgInv)).Append(']');
                    dump.Append('\t').Append(s.e.YAt(s.s).ToString("0.00", MgInv));   // the road's own solved height there
                    dump.Append('\n');
                }
            }
        }
    }
}
