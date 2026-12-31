using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.City
{
    // ======================================================================
    //  THE PLANTING STRIP (GROUND, 12-26; the owner's sheets of South Boulevard and Little Rock: "the medians, completely different" -
    //  and beside them our sidewalk lay at the curb where the photo has 8 ft of grass between the two).
    //
    //  The county survey has the strip's width beside every street, every 10 m; the walk plan never carried it. tools/city/walk_strip.py evens
    //  strip and walk out along each stretch and writes Resources/charlotte_walkstrip.bytes ("PWST" v2: decisions only, staged like the walk plan).
    //
    //  HOW IT IS BUILT. The walk builder's width of a walk (PrepareWalks, KrCorner, PlannedWalkW) is now strip AND walk: the curb, one flat
    //  face behind it as wide as both, and everything behind (the verge, the lots, the walls) starts at that face's back. So what a car
    //  drives on has not one triangle more there. The lawn lies on that face (WsLawn), from the curb's back to the walk, half an inch proud; it is in the ground's mesh,
    //  and that mesh is the collision: a car does roll on it, and its triangles count (measured: under 1 % more over the first eight tiles). A
    //  driveway, a lot's entrance and a crosswalk's landing are left out of it: there the concrete goes through from the curb to the walk, a
    //  driveway with its flares.
    //
    //  Where strip and walk do not fit (another road's pavement, a building), the walk lies at the curb as before, eased over at 1 in 4.
    //  A strip under 3 ft is none. Uptown and its dressed streets keep their walks (the survey says nothing there, SurveySide).
    //  PSX_CITY_WALKSTRIP=1 (off: the tiles as they were).
    // ======================================================================
    public static partial class CityMeshes
    {
        public static readonly bool WalkStripOn = System.Environment.GetEnvironmentVariable("PSX_CITY_WALKSTRIP") == "1";
        /// <summary>The least strip worth its grass; the walk's jog from one strip to another, metres out per metre along; the flare of a
        /// driveway at the curb; two paved crossings nearer than this have no lawn between them; the lawn's height over the face it lies on.</summary>
        const float WsMinM = 0.6f, WsEaseM = 0.25f, WsTaper = 0.25f, WsFlareM = 0.9f, WsGapM = 3.2f, WsLiftM = 0.010f, WsCurbTopM = 0.17f, WsProbeM = 1.2f, WsLandM = 9f;

        static byte[] wsD, wsPave; static int wsFor = -1; static bool wsTried;
        public static float WsLawnM2; public static int WsNoRoom;

        /// <summary>The crosswalks of the places whose paint is laid as traced from the photo (CityMeshes.PaintPlan.cs): from, to, half their width. The signals' own are not painted there.</summary>
        static readonly List<(Vector2 a, Vector2 b, float half)> wsTraced = new List<(Vector2, Vector2, float)>();

        static bool WsLoaded(CityMap map)
        {
            if (!WalkStripOn || !SurveyLoaded(map)) return false;
            if (wsTried) return wsD != null && wsFor == map.edges.Length;
            wsTried = true; var ta = Resources.Load<TextAsset>("charlotte_walkstrip"); if (ta == null) { Debug.LogWarning("[WalkStrip] Resources/charlotte_walkstrip.bytes missing (tools/city/walk_strip.py): the walks stay at the curb"); return false; }
            try
            {
                using (var r = new System.IO.BinaryReader(new System.IO.MemoryStream(ta.bytes)))
                {
                    if (new string(r.ReadChars(4)) != "PWST" || r.ReadInt32() != 3) throw new System.Exception("not PWST v3");
                    int ne = r.ReadInt32(); if (ne != swEdges) throw new System.Exception($"{ne} streets, the walk plan has {swEdges}");
                    var d = new byte[swW0.Length * 4]; var pc = new byte[ne];
                    for (int e = 0; e < ne; e++)
                    {
                        int n = r.ReadUInt16(); float s0 = r.ReadSingle(); if (n != swN[e] || Mathf.Abs(s0 - swS0[e]) > 0.01f) throw new System.Exception($"street {e} is sampled differently from the walk plan");
                        if (n > 0) r.Read(d, swOff[e] * 4, n * 4); pc[e] = r.ReadByte();
                    }
                    wsTraced.Clear(); for (int n = r.ReadInt32(); n > 0; n--) { Vector2 V() => new Vector2(r.ReadSingle(), r.ReadSingle()) * CityMap.LayoutScale; var a = V(); wsTraced.Add((a, V(), r.ReadSingle())); }
                    wsD = d; wsPave = pc; wsFor = ne;
                }
            }
            catch (System.Exception ex) { Debug.LogWarning("[WalkStrip] charlotte_walkstrip.bytes not used: " + ex.Message); wsD = null; return false; }
            Debug.Log($"[WalkStrip] on: {wsFor} streets"); return wsFor == map.edges.Length;
        }

        /// <summary>The planned strip and walk on this side at arc s (the walk builder's view, SurveyWalkScope); false: nothing said, the walk as before.</summary>
        static bool WsAt(CityMap map, CityMap.Edge e, int side, float s, out float strip, out float walk)
        {
            strip = walk = 0f; if (!WalkStripOn || !WsLoaded(map) || SurveySide(map, e, side) < 0 || CurbOnly(map, e)) return false;
            return WsRead(e, side, s, out strip, out walk);
        }

        /// <summary>The file's word alone, no question whether the walk builder lays a walk there.</summary>
        static bool WsRead(CityMap.Edge e, int side, float s, out float strip, out float walk)
        {
            strip = walk = 0f; int n = swN[e.index]; if (n == 0) return false; int off = swOff[e.index] * 4, c = side > 0 ? 0 : 1; float x = Mathf.Clamp((s - swS0[e.index]) / SwStep, 0f, n - 1); int k = Mathf.Min((int)x, n - 1), k1 = Mathf.Min(k + 1, n - 1); float f = x - k;
            float w0 = wsD[off + k * 4 + 2 + c] * 0.1f, w1 = wsD[off + k1 * 4 + 2 + c] * 0.1f; if (w0 <= 0f && w1 <= 0f) return false;
            float s0 = wsD[off + k * 4 + c] * 0.1f, s1 = wsD[off + k1 * 4 + c] * 0.1f; if (w0 <= 0f) { w0 = w1; s0 = s1; } if (w1 <= 0f) { w1 = w0; s1 = s0; }
            // (from one width to the next in the middle third of the 10 m between two samples, not all the way: the joints stay short. But a walk leaves the curb, and comes
            // back to it, over the whole 10 m; one that turns away from it at a right angle, over 8 ft, does not)
            bool eases = (s0 <= 0f) != (s1 <= 0f) && Mathf.Max(s0, s1) < 2.5f; if (!eases) f = Mathf.Clamp01((f - 0.33f) * 3f); strip = Mathf.Lerp(s0, s1, f); walk = Mathf.Lerp(w0, w1, f); if (strip < (eases ? WsEaseM : WsMinM)) strip = 0f; return true;
        }

        // ------------------------------------------------------------------ the bank behind the walk
        /// <summary>(GROUND 12-30, PSX_CITY_WALKBANK=1, with the strips) The land beside a street lies level for RoadsideRules.CityCutBandM (28 ft) past the pavement before a bank climbs, so that no triangle of the 26 ft
        /// ground grid cuts the pavement. A walk behind a planted strip reaches as far out as that itself, and the grid came up through its outer 3 ft in teeth (University City Boulevard, 6 in of earth on the walk).
        /// The level part goes on behind the walk now: as far as the same rule needs for the walk's back, which stands higher over the grid (sink, curb, the walk's own 2 percent, less 3 in to spare).</summary>
        public static readonly bool WalkBankOn = System.Environment.GetEnvironmentVariable("PSX_CITY_WALKBANK") == "1";
        /// <summary>How much further from the pavement a cut's bank starts on this side; 0 without a planted strip.</summary>
        public static float WalkBankShift(CityMap map, CityMap.Edge e, int side, float s, float bandM)
        {
            if (!WalkBankOn || !WalkStripOn || !WsLoaded(map) || !WsRead(e, side, s, out float st, out float wk) || st <= 0f) return 0f;
            float w = st + wk, over = CityElevation.CorridorSink + 0.14f + 0.02f * w - 0.07f; return Mathf.Max(0f, w + RoadsideRules.CityLatticeReachM - Mathf.Sqrt(12f * RoadsideRules.CityLatticeReachM * over) - bandM);
        }

        /// <summary>SurveyWalkW's answer with the strip: strip and walk where the old rule lays a walk at all (w &gt;= WalkMinM), else its own.</summary>
        static float WsTotalW(CityMap map, CityMap.Edge e, int side, float s, float w) => WalkStripOn && w >= WalkMinM && WsAt(map, e, side, s, out float st, out float wk) ? st + wk : w;

        /// <summary>What a surveyed lot keeps off a walk's back. Where the walk lies behind a surveyed strip its back is the survey's too, and what lies between it
        /// and the asphalt is in the lot's own outline: no lawn is put there (it ran across the lots' mouths).</summary>
        static float StripPast(CityMap map, CityMap.Edge e, int side, float s) => WalkStripOn && WsAt(map, e, side, s, out float st, out _) && st > 0f ? 0f : StripPastWalkM;

        // ------------------------------------------------------------------ along a street (PrepareWalks)
        static float[] wsL = new float[128], wsR = new float[128];
        static float[] WsArr(int side) => side < 0 ? wsL : wsR;
        static void WsClear(int n) { if (wsL.Length < n) { wsL = new float[n * 2]; wsR = new float[n * 2]; } System.Array.Clear(wsL, 0, n); System.Array.Clear(wsR, 0, n); }

        /// <summary>The width that fits at a section: strip and walk (w, already clear of other roads' pavement), or the walk alone at the curb.</summary>
        static float WsFit(CityMap map, Trims trims, CityMap.Edge e, int side, float s, Vector2 p, Vector2 outw, float y, float w)
        {
            if (!WsAt(map, e, side, s, out float st, out float wk) || st <= 0f || w <= wk + 0.05f) return w;
            if (w >= st + wk - 0.05f || w - wk >= WsMinM)
                if (!WalkOnPavement(map, trims, p, outw, w, y, e.index) && !map.AnyFootprintNear(p + outw * (w - 0.4f), 0.3f)) return w;
            WsNoRoom++; return wk;
        }

        /// <summary>(tools) PSX_CITY_WALKSTRIP_TELL=street: what each of its sections was planned and what it got.</summary>
        static readonly int WsTellEdge = int.TryParse(System.Environment.GetEnvironmentVariable("PSX_CITY_WALKSTRIP_TELL"), out int wsTe) ? wsTe : -1;
        static void WsTell(CityMap map, Trims trims, CityMap.Edge e, int side, float s, Vector2 p, Vector2 outw, float y, float w0, float w)
        {
            bool at = WsAt(map, e, side, s, out float st, out float wk);
            Debug.Log($"[WsTell] e{e.index} side {(side > 0 ? "L" : "R")} s {s:0.0} ({p.x:0.0},{p.y:0.0}): planned {(at ? $"{st:0.00}+{wk:0.00}" : "nothing")}, clear {w0:0.00}, kept {w:0.00}; on pavement {WalkOnPavement(map, trims, p, outw, w0, y, e.index)}, building {map.AnyFootprintNear(p + outw * (w0 - 0.4f), 0.3f)}");
        }

        /// <summary>The strips of the edge's sections, from the widths kept: what is over the walk's own width is grass; the walk goes from one strip to
        /// another, and to the curb where it has no room, at 1 in 4 at most.</summary>
        static void WsPlanSide(CityMap map, CityMap.Edge e, int side, float[] arr, int n)
        {
            var st = WsArr(side); bool any = false;
            for (int k = 0; k < n; k++) { st[k] = 0f; if (arr[k] < WalkMinM || !WsAt(map, e, side, sections[k].s, out float want, out float wk) || want <= 0f) continue; st[k] = Mathf.Max(0f, arr[k] - wk); any |= st[k] > 0f; }
            if (!any) return;
            for (int pass = 0; pass < 2; pass++)
                for (int q = 1; q < n; q++)
                {
                    int k = pass == 0 ? q : n - 1 - q, b = pass == 0 ? k - 1 : k + 1; if (arr[k] < WalkMinM || arr[b] < WalkMinM) continue;
                    float most = st[b] + WsTaper * Mathf.Max(0.05f, Mathf.Abs(sections[k].s - sections[b].s)); if (st[k] <= most) continue; arr[k] -= st[k] - most; st[k] = most;
                }
        }

        /// <summary>A span whose middle would lie on another road with its strip: the walk at the curb at both its ends.</summary>
        static void WsNarrow(CityMap map, Trims trims, CityMap.Edge e, int side, float[] arr, int k, Vector2 p, Vector2 outw, float y)
        {
            var st = WsArr(side); if (st[k - 1] <= 0f && st[k] <= 0f || !WalkOnPavement(map, trims, p, outw, Mathf.Max(arr[k - 1], arr[k]), y, e.index)) return;
            WsNoRoom++; for (int j = k - 1; j <= k; j++) { arr[j] -= st[j]; st[j] = 0f; }
        }

        /// <summary>The strips at a span's two ends, after its widths were squared or cut (EmitWalkSpanCore).</summary>
        static void WsSpan(int i, int side, float wA, float wB, out float stA, out float stB)
        {
            stA = stB = 0f; if (!WalkStripOn || wA <= 0f || wB <= 0f) return; var arr = WalkArr(side); var st = WsArr(side); float a = arr[i - 1], b = arr[i];
            stA = wA == a ? st[i - 1] : wA == b ? st[i] : 0f; stB = wB == b ? st[i] : wB == a ? st[i - 1] : 0f;
        }

        // ------------------------------------------------------------------ round a corner (KrCorner)
        /// <summary>Strip and walk of the arm at the junction's row; the strip 0 where its walk lies at the curb.</summary>
        static void WsArm(CityMap map, Trims trims, CityMap.Edge e, in FanCorner k, float want, out float st, out float wk)
        {
            st = 0f; wk = want; if (!WalkStripOn || want < WalkMinM) return; int side = k.side; float s = Mathf.Clamp(e.a == k.node ? trims.atA[e.index] : e.length - trims.atB[e.index], 0f, e.length);
            var r = SurveyWalkScope(() => WsAt(map, e, side, s, out float a, out float b) ? new Vector2(a, b) : new Vector2(0f, want)); st = r.x; wk = r.y;
        }
        /// <summary>The strip at every point of a corner's side (w the widths kept, f the places along, 0 to 1): eased from the one arm's to the other's as the widths are.</summary>
        static float[] WsCorner(float[] w, float[] f, float st0, float wk0, float st1, float wk1)
        {
            if (st0 <= 0f && st1 <= 0f) return null; var s = new float[w.Length];
            for (int q = 0; q < w.Length; q++)
            {
                float t = LineModel.Smooth(f[q]), st = Mathf.Lerp(st0, st1, t), wk = Mathf.Lerp(wk0, wk1, t); if (w[q] < WalkMinM || wk < WalkMinM * 0.8f) continue;
                s[q] = w[q] >= st + wk ? st * w[q] / (st + wk) : Mathf.Max(0f, w[q] - wk);   // (a tight return's back gathers in a point, farther out: the strip in proportion)
            }
            return s;
        }

        static float[] WsCornerIn(float[] w, List<float> st, List<float> wk)
        {
            var s = new float[w.Length]; for (int q = 0; q < w.Length; q++) { if (w[q] < WalkMinM || wk[q] < WalkMinM * 0.8f) continue; s[q] = w[q] >= st[q] + wk[q] ? st[q] * w[q] / (st[q] + wk[q]) : Mathf.Max(0f, w[q] - wk[q]); }
            return s;
        }
        /// <summary>A junction of several nodes has whole streets inside it (Mallard Creek Road between the two ends of its median at Medical Plaza: 236 ft), and its corner's walk ran along them
        /// with the two outer streets' widths. Beside such a street the survey's own strip and walk hold; the walk comes back to the curb at 1 in 4 at most. False: nothing of the kind here.</summary>
        static bool WsInside(CityMap map, Trims trims, int node, List<FanCorner> ring, CornerWalk c, Vector3 origin, float[] at, float st0, float wk0, float st1, float wk1, out float[] st, out float[] wk)
        {
            st = wk = null; if (!WalkStripOn) return false; var set = WsNodesOf(trims, node); if (set == null) return false; List<int> inner = null; OlRec rec = default; bool far = TracedOn && olOf.TryGetValue(node, out rec) && rec.b.res.far != null;   // (a road as one surface: its arms run inside it for hundreds of feet)
            foreach (int m in set) foreach (int ei in map.nodeEdges[m]) { var e = map.edges[ei]; if ((!set.Contains(e.a) || !set.Contains(e.b)) && !far || e.length < 20f || e.link && !far || e.tunnel || e.a == e.b) continue; if (inner == null) inner = new List<int>(4); if (!inner.Contains(ei)) inner.Add(ei); }
            if (far) foreach (int ei in rec.b.inside) { var e = map.edges[ei]; if (e.length < 20f || e.tunnel || e.a == e.b) continue; if (inner == null) inner = new List<int>(4); if (!inner.Contains(ei)) inner.Add(ei); }   // (GROUND 12-31: a piece between two plain points of the street belongs to no junction, and the walk was guessed along it)
            bool tell = WsTellEdge >= 0 && (set.Contains(map.edges[WsTellEdge].a) || set.Contains(map.edges[WsTellEdge].b)); if (tell) Debug.Log($"[WsTell] n{node} cluster {string.Join(",", set)} inner {(inner == null ? "none" : string.Join(",", inner))}; {at.Length} points");
            if (inner == null) return false; int n = at.Length; st = new float[n]; wk = new float[n]; bool any = false; st[0] = st0; wk[0] = wk0; st[n - 1] = st1; wk[n - 1] = wk1; var along = far ? new bool[n] : null; var curb = far ? new bool[n] : null;
            for (int q = 1; q + 1 < n; q++)
            {
                float t = LineModel.Smooth(at[q] / at[n - 1]); st[q] = Mathf.Lerp(st0, st1, t); wk[q] = Mathf.Lerp(wk0, wk1, t); var p = new Vector2(ring[q].pos.x + origin.x, ring[q].pos.z + origin.z); var ow = GroupOut(ring, c, q); float best = far ? 16f : 2.5f; bool none = false;
                foreach (int ei in inner)
                {
                    var e = map.edges[ei]; float d2 = float.MaxValue, s = 0f, lat = 0f; Vector2 dir = default;
                    for (int k = 0; k + 1 < e.pts.Length; k++) { Vector2 a = e.pts[k], ab = e.pts[k + 1] - a; float l2 = ab.sqrMagnitude; if (l2 < 1e-6f) continue; float f = Mathf.Clamp01(Vector2.Dot(p - a, ab) / l2); float dd = (p - a - ab * f).sqrMagnitude; if (dd >= d2) continue; d2 = dd; float l = Mathf.Sqrt(l2); s = e.s[k] + f * l; dir = ab / l; lat = dir.x * (p.y - a.y) - dir.y * (p.x - a.x); }
                    if (tell && q % 5 == 0) { LineModel.Extents(e, s, out float tM, out float tP); Debug.Log($"[WsTell]  {q} ({p.x:0.0},{p.y:0.0}) e{ei} s {s:0.0} lat {lat:0.0} edge {tM:0.0}/{tP:0.0} out {Vector2.Dot(ow, new Vector2(-dir.y, dir.x) * (lat > 0f ? 1 : -1)):0.00} at {(SurveyWalkScope(() => WsAt(map, e, lat > 0f ? 1 : -1, s, out float tx, out float ty) ? $"{tx:0.0}+{ty:0.0}" : "nothing"))}"); }
                    if ((far ? d2 - lat * lat > 9f : s < 2f || s > e.length - 2f) || e.ElevatedAt(s)) continue; int side = lat > 0f ? 1 : -1; if (Vector2.Dot(ow, new Vector2(-dir.y, dir.x) * side) < 0.8f) continue; if (far) along[q] = true;
                    LineModel.Extents(e, s, out float eM, out float eP); float off = far ? Mathf.Abs(lat) : Mathf.Abs(Mathf.Abs(lat) - (side > 0 ? eP : eM)); if (off >= best) continue;   // (one surface: its edge is the survey's, not the street's own; the nearest street that runs along)
                    var r = SurveyWalkScope(() => { float x = 0f, y = 0f; return (far ? WsLoaded(map) && WsRead(e, side, s, out x, out y) : WalkSide(map, e, side) && WsAt(map, e, side, s, out x, out y)) ? new Vector2(x, y) : Vector2.zero; }); if (r.y < WalkMinM) { if (far) { best = off; none = true; } continue; } best = off; none = false; st[q] = r.x; wk[q] = r.y; any |= r.x > 0f;
                }
                if (far && (none || wk[q] < WalkMinM)) { st[q] = 0f; wk[q] = CurbOnlyW; curb[q] = any = true; }   // (no walk there in the survey: the curb runs on alone)
            }
            if (far)   // (GROUND 12-31) at a driveway the walk goes straight on and stops at its paving; round the driveway's own two corners runs the curb alone
                for (int pass = 0; pass < 2; pass++)
                {
                    float left = 0f; for (int z = 1; z + 1 < n; z++)
                    {
                        int q = pass == 0 ? z : n - 1 - z, b = pass == 0 ? q - 1 : q + 1; var p = new Vector2(ring[q].pos.x + origin.x, ring[q].pos.z + origin.z); if (OlMouth(node, p)) { left = 14f; curb[q] = true; continue; }
                        left -= Mathf.Abs(at[q] - at[b]); if (left <= 0f) continue; if (along[q]) { left = 0f; continue; } curb[q] = true; st[q] = 0f; wk[q] = CurbOnlyW; any = true;
                    }
                }
            if (!any) return false;
            for (int pass = 0; pass < 2; pass++) for (int z = 1; z + 1 < n; z++) { int q = pass == 0 ? z : n - 1 - z, b = pass == 0 ? q - 1 : q + 1; if (curb != null && (curb[q] || curb[b])) continue; st[q] = Mathf.Min(st[q], st[b] + WsTaper * Mathf.Max(0.05f, Mathf.Abs(at[q] - at[b]))); }
            WsInsides++; return true;
        }
        public static int WsInsides;
        /// <summary>The nodes one junction outline covers with this one (a set of the surveyed outlines, else the cluster), or null.</summary>
        static HashSet<int> WsNodesOf(Trims trims, int node)
        {
            if (Outline145On && olOf.TryGetValue(node, out var rec) && rec.b.nodes.Count > 1) return new HashSet<int>(rec.b.nodes); if (spExtOf != null && spExtOf.TryGetValue(node, out var x) && x.nodes.Count > 1) return x.nodes; var cl = trims.ClusterOfNode(node); return cl == null ? null : new HashSet<int>(cl.nodes);
        }

        /// <summary>How far from the pavement a corner's sidewalk may reach near a point: the widest strip and walk of the streets round it.</summary>
        public static float CornerWalkReach(CityMap map, Vector2 p, float least)
        {
            float most = least; wsSegs.Clear(); map.EdgeSegsInRect(p - Vector2.one * 30f, p + Vector2.one * 30f, wsSegs);
            foreach (int packed in wsSegs) { var e = map.edges[packed >> 12]; int si = packed & 0xFFF; if (e.tunnel || e.link) continue; for (int side = -1; side <= 1; side += 2) if (WalkBand(map, e, side, e.s[si], out _, out float b)) most = Mathf.Max(most, b + 0.4f); }
            return most;
        }
        /// <summary>Is there a lawn of a strip (or of an island) at this place of a tile that is laid?</summary>
        public static bool LawnAt(float x, float z)
        {
            if (!WalkStripOn) return false; lock (lawnTopsOf) return lawnTopsOf.TryGetValue(LotTileKey(Mathf.FloorToInt(x / TileSize), Mathf.FloorToInt(z / TileSize)), out var d) && d.ContainsKey(LotTileKey(Mathf.FloorToInt(x / LawnCellM), Mathf.FloorToInt(z / LawnCellM)));
        }

        // ------------------------------------------------------------------ what crosses the strip
        struct WsCut { public float a, b, flare; }
        static readonly List<WsCut> wsCuts = new List<WsCut>(8); static readonly List<float> wsAt = new List<float>(32);
        /// <summary>Set while a span or corner with a strip looks for the driveways that cross it (CurbCutWings): they are asked for at the curb, not halfway
        /// to a back that now lies past the apron's reach.</summary>
        static bool wsNow;
        /// <summary>The strips at the two ends of the piece being laid (LayWalk: where the slab's joints start).</summary>
        static float wsTexA, wsTexB;
        static float WsProbe(float w) => wsNow ? Mathf.Min(0.5f * w, WsProbeM) : w * 0.5f;

        /// <summary>The crossings of a stretch of curb (metres along it): the driveways found for its curb (wingCutU) and the crosswalks' landings.</summary>
        static void WsFindCuts(CityMap map, Trims trims, Vector3 o, Vector3 eA, Vector3 eB, Vector2 outA, Vector2 outB, float len, float pvA = float.NaN, float pvB = float.NaN, float pvC = float.NaN)
        {
            wsCuts.Clear(); if (len < 1e-3f) return;
            // (a corner paved from the curb back, as surveyed: metres along this stretch from pvA to pvB; and from pvC on)
            if (pvB > pvA) wsCuts.Add(new WsCut { a = pvA, b = pvB, flare = 0.15f }); if (!float.IsNaN(pvC)) wsCuts.Add(new WsCut { a = pvC, b = float.PositiveInfinity, flare = 0.15f });
            if (CurbWingsOn) for (int q = 0; q + 1 < wingCutU.Count; q += 2) wsCuts.Add(new WsCut { a = wingCutU[q], b = wingCutU[q + 1], flare = WsFlareM });
            bool Land(float u) { float t = u / len; var p = Vector3.LerpUnclamped(eA, eB, t); var q = Vector2.Lerp(outA, outB, Mathf.Clamp01(t)).normalized; return WsLanding(new Vector2(p.x + o.x, p.z + o.z) + q * WsProbeM, q); }
            var mid = 0.5f * (eA + eB); if (WsLandingsNear(map, trims, new Vector2(mid.x + o.x, mid.z + o.z), 0.5f * len + 14f) || crMidOn)
            {
                const float step = 0.25f, over = 3f; bool was = false; float from = float.NegativeInfinity; int n = Mathf.CeilToInt((len + 2f * over) / step);
                for (int k = 0; k <= n; k++)
                {
                    float u = -over + k * step; bool on = Land(u); if (on == was) continue;
                    float x = float.NegativeInfinity; if (k > 0) { float lo = u - step, hi = u; for (int b = 0; b < 4; b++) { float m = 0.5f * (lo + hi); if (Land(m) == was) lo = m; else hi = m; } x = 0.5f * (lo + hi); }
                    if (on) from = x; else wsCuts.Add(new WsCut { a = from, b = x, flare = 0.15f }); was = on;
                }
                if (was) wsCuts.Add(new WsCut { a = from, b = float.PositiveInfinity, flare = 0.15f });
            }
            if (wsCuts.Count < 2) return; wsCuts.Sort((x, y) => x.a.CompareTo(y.a));
            for (int q = 1; q < wsCuts.Count; )
            {
                var p = wsCuts[q - 1]; var c = wsCuts[q]; if (c.a - p.b > WsGapM) { q++; continue; }
                wsCuts[q - 1] = new WsCut { a = p.a, b = Mathf.Max(p.b, c.b), flare = Mathf.Max(p.flare, c.flare) }; wsCuts.RemoveAt(q);
            }
        }

        /// <summary>A step of a crosswalk's line on past the pavement's drawn edge, as its bars are laid (CitySignals.CpFanPaint: each bar at its own place along the road, sMid + k * lat): from a, the
        /// way d, len metres, half the crosswalk's width.</summary>
        struct WsLandRec { public Vector2 a, d; public float len, half; }
        static readonly List<WsLandRec> wsLand = new List<WsLandRec>(), wsLandAll = new List<WsLandRec>();
        static IReadOnlyList<CitySignals.Crosswalk> wsLandFor; static Dictionary<long, List<int>> wsLandIn;
        /// <summary>Where a crosswalk's line stands lat metres left of the road's own line.</summary>
        static Vector2 WsBar(CityMap.Edge e, float sMid, float k, float lat)
        {
            float s = sMid + k * lat, c = Mathf.Clamp(s, 0f, e.length); var t = e.TangentAt(c); return e.PointAt(c) + t * (s - c) + new Vector2(-t.y, t.x) * lat;
        }
        /// <summary>The crosswalks whose landings may lie near a point (wsLand).</summary>
        static bool WsLandingsNear(CityMap map, Trims trims, Vector2 p, float r)
        {
            wsLand.Clear(); var all = CitySignals.Crosswalks(map, trims); if (all == null || all.Count == 0) return false;
            if (wsLandFor != all || wsLandIn == null)
            {
                wsLandFor = all; wsLandIn = new Dictionary<long, List<int>>(); wsLandAll.Clear(); const float step = 1.5f;
                void Rec(Vector2 a, Vector2 d, float half) { int at = wsLandAll.Count; wsLandAll.Add(new WsLandRec { a = a, d = d, len = step, half = half }); long k = LotTileKey(Mathf.FloorToInt(a.x / 32f), Mathf.FloorToInt(a.y / 32f)); if (!wsLandIn.TryGetValue(k, out var l2)) wsLandIn[k] = l2 = new List<int>(16); l2.Add(at); }
                if (WsLoaded(map)) foreach (var (a, b, half) in wsTraced)
                {
                    if (!PpZoneAt(0.5f * (a + b))) continue; var d = (b - a).normalized; for (int q = -2; q < 4; q++) { Rec(b + d * (q * step), d, half); Rec(a - d * (q * step), -d, half); }
                }
                foreach (var cw in all)
                {
                    if (PpZoneAt(WsBar(map.edges[cw.edge], 0.5f * (cw.sNear + cw.sFar), cw.k, 0f))) continue;   // (its bars are not laid: PpSignals)
                    var e = map.edges[cw.edge]; float m = 0.5f * (cw.sNear + cw.sFar); LineModel.Extents(e, Mathf.Clamp(m, 0f, e.length), out float eM, out float eP);
                    for (int side = -1; side <= 1; side += 2)
                        for (int q = CurbRampOn ? -3 : 0; q < 10; q++)   // (a crosswalk's end may lie behind the curb: looked for from 6 m before it)
                        {
                            float from = (side > 0 ? eP : eM) - 1.5f + q * step; Vector2 a = WsBar(e, m, cw.k, side * from), d = WsBar(e, m, cw.k, side * (from + step)) - a; float l = d.magnitude; if (l < 0.05f) continue; int at = wsLandAll.Count;
                            wsLandAll.Add(new WsLandRec { a = a, d = d / l, len = l, half = 0.5f * Mathf.Abs(cw.sFar - cw.sNear) / Mathf.Sqrt(1f + cw.k * cw.k) }); long k = LotTileKey(Mathf.FloorToInt(a.x / 32f), Mathf.FloorToInt(a.y / 32f)); if (!wsLandIn.TryGetValue(k, out var l2)) wsLandIn[k] = l2 = new List<int>(16); l2.Add(at);
                        }
                }
            }
            r += 4f;
            for (int x = Mathf.FloorToInt((p.x - r) / 32f); x <= Mathf.FloorToInt((p.x + r) / 32f); x++)
                for (int z = Mathf.FloorToInt((p.y - r) / 32f); z <= Mathf.FloorToInt((p.y + r) / 32f); z++)
                    if (wsLandIn.TryGetValue(LotTileKey(x, z), out var l)) foreach (int i in l) if ((wsLandAll[i].a - p).sqrMagnitude < r * r) wsLand.Add(wsLandAll[i]);
            return wsLand.Count > 0;
        }
        /// <summary>Does a crosswalk land here: its width and half a foot either side, where its line crosses the curb (outw the way out there, zero: whichever way it runs)?</summary>
        static bool WsLanding(Vector2 p, Vector2 outw)
        {
            if (crMidOn && Mathf.Abs(Vector2.Dot(p - crMidC, crMidT)) < CrHalfM + CrFlareM * 0.7f && Mathf.Abs(Vector2.Dot(p - crMidC, crMidN)) < WsLandM) return true;   // (a corner's own ramp, CityMeshes.CurbRamps.cs)
            foreach (var c in wsLand)
            {
                var d = p - c.a; float along = Vector2.Dot(d, c.d); if (along < -0.05f || along > c.len + 0.05f || Mathf.Abs(d.x * c.d.y - d.y * c.d.x) > c.half + 0.15f) continue; if (outw == Vector2.zero || Vector2.Dot(outw, c.d) > (CurbRampOn ? CrGraze : 0.4f)) return true;
            }
            return false;
        }

        // ------------------------------------------------------------------ a corner paved from the curb to the walk's back
        /// <summary>Has the survey this street's corner paved, at its end on this node and this side (the walk builder's: +1 left)?</summary>
        static bool WsPavedCorner(CityMap map, CityMap.Edge e, int node, int side) => WalkStripOn && WsLoaded(map) && (wsPave[e.index] & ((e.a == node ? 1 : 4) << (side > 0 ? 0 : 1))) != 0;
        /// <summary>Such a corner is paved along the street as far as the crosswalk there: metres along the street (a: from its A end up to there; b: from there on to its B end), NaN: none.</summary>
        static void WsPavedEnds(CityMap map, Trims trims, CityMap.Edge e, int side, out float a, out float b)
        {
            a = b = float.NaN;
            for (int end = 0; end < 2; end++)
            {
                int n = end == 0 ? e.a : e.b; if (!WsPavedCorner(map, e, n, side)) continue; float to = end == 0 ? trims.TrimAt(e, n) : e.length - trims.TrimAt(e, n);
                foreach (var cw in CitySignals.Crosswalks(map, trims))
                {
                    if (cw.edge != e.index || cw.node != n) continue; LineModel.Extents(e, Mathf.Clamp(cw.sNear, 0f, e.length), out float eM, out float eP); float lat = side > 0 ? eP : -eM, lo = Mathf.Min(cw.sNear, cw.sFar) + cw.k * lat - 0.15f, hi = Mathf.Max(cw.sNear, cw.sFar) + cw.k * lat + 0.15f;
                    to = end == 0 ? Mathf.Max(to, hi) : Mathf.Min(to, lo); break;
                }
                if (end == 0) a = to; else b = to;
            }
        }
        /// <summary>Round the corner itself (metres along its curb): from the street that has it paved (1: the first, 2: the last) up to the first crosswalk that lands there. Both have (3): from the first
        /// crosswalk to the last, the lawn of a street with a strip runs up to them; all of it where only one lands, or none, unless one street has no strip: then up to that crosswalk.</summary>
        static void WsPavedSide(CityMap map, Trims trims, List<FanCorner> ring, in CornerWalk cw, Vector3 o, out float from, out float to)
        {
            int nR = ring.Count; float all = 0f; for (int j = cw.g0; j != cw.g1; j = (j + 1) % nR) all += Flat(ring[(j + 1) % nR].pos - ring[j].pos); from = float.NegativeInfinity; to = float.PositiveInfinity; if (all < 0.5f || cw.bare == 3) return;
            // (GROUND 12-31) the whole side of a road laid as one surface is one such "corner", up to 600 ft long: half of it was paved because the street at its far end has no strip (North Tryon at 4,650 to 4,690 m). Its strip follows the walk plan; what is paved is the last bit beyond a crosswalk.
            bool olLong = TracedOn && all > 30f && OlTraced(map, new Vector2(ring[cw.g0].pos.x + o.x, ring[cw.g0].pos.z + o.z));
            var c = 0.5f * (ring[cw.g0].pos + ring[cw.g1].pos); if (!WsLandingsNear(map, trims, new Vector2(c.x + o.x, c.z + o.z), all + 4f)) { if (olLong) from = to = float.NaN; else if (cw.pave == 1) to = 0.5f * all; else if (cw.pave == 2) from = 0.5f * all; return; } float u = 0f, a0 = -1f, b0 = -1f, a1 = -1f, b1 = -1f; bool was = false;
            for (int j = cw.g0; j != cw.g1; j = (j + 1) % nR)
            {
                int jn = (j + 1) % nR; var a = ring[j].pos; var b = ring[jn].pos; float l = Flat(b - a); if (l < 1e-3f) continue; Vector2 oa = GroupOut(ring, cw, j), ob = GroupOut(ring, cw, jn); int k = Mathf.Max(1, Mathf.CeilToInt(l / 0.25f));
                for (int q = 0; q < k; q++)
                {
                    float f = (q + 0.5f) / k; var p = Vector3.Lerp(a, b, f); var ou = Vector2.Lerp(oa, ob, f).normalized; bool on = WsLanding(new Vector2(p.x + o.x, p.z + o.z) + ou * WsProbeM, ou); float at = u + l * f;
                    if (on) { if (!was) { if (a0 < 0f) a0 = at; a1 = at; } if (a1 == a0) b0 = at; b1 = at; } was = on;
                }
                u += l;
            }
            if (cw.pave == 1) to = a0 < 0f ? 0.5f * all : b0; else if (cw.pave == 2) from = a0 < 0f ? 0.5f * all : a1;
            else if (a0 >= 0f && (cw.bare != 0 || a1 > a0)) { if ((cw.bare & 1) == 0 && !Before(ring[cw.g0])) from = a0; if ((cw.bare & 2) == 0 && !Before(ring[cw.g1])) to = b1; }
            if (olLong && ((cw.pave == 1 && (a0 < 0f || b0 > 15f)) || (cw.pave == 2 && (a0 < 0f || all - a1 > 15f)) || (cw.pave == 3 && to - from > 15f))) from = to = float.NaN;
            // (its own street's crosswalk lands before the corner begins: that street's side is paved from there on)
            bool Before(FanCorner k) { if (k.edge < 0) return false; var e = map.edges[k.edge]; WsPavedEnds(map, trims, e, k.side, out float a, out float b); float t = trims.TrimAt(e, k.node); return e.a == k.node ? a > t + 0.5f : b < e.length - t - 0.5f; }
        }

        // ------------------------------------------------------------------ the lawns' tops, for what grows and stands on them
        /// <summary>A lawn laid or lifted over the land's own grid (a strip's, one that spans its curbs: CityMeshes.LotStep.cs): its height in cells of 0.4 m, per tile. Plants and signs were seated on the grid.</summary>
        static readonly Dictionary<long, Dictionary<long, float>> lawnTopsOf = new Dictionary<long, Dictionary<long, float>>(); static readonly Queue<long> lawnTiles = new Queue<long>(); static Dictionary<long, float> lawnTops;
        const float LawnCellM = 0.4f; public static int LawnPlants; public static float LawnPlantMostM;
        static void LawnTopsBegin(int tx, int tz)
        {
            if (!WalkStripOn && !LawnIsleOn) return; lock (lawnTopsOf) { long k = LotTileKey(tx, tz); if (!lawnTopsOf.ContainsKey(k)) lawnTiles.Enqueue(k); lawnTopsOf[k] = lawnTops = new Dictionary<long, float>(); while (lawnTiles.Count > 12) lawnTopsOf.Remove(lawnTiles.Dequeue()); }
        }
        static void LawnTopPut(float x, float z, float y)
        {
            if (lawnTops == null) return; long k = LotTileKey(Mathf.FloorToInt(x / LawnCellM), Mathf.FloorToInt(z / LawnCellM)); lock (lawnTopsOf) if (!lawnTops.TryGetValue(k, out float was) || was < y) lawnTops[k] = y;
        }
        /// <summary>The ground a plant or a sign stands on: the grid's height y, or the lawn's that lies over it there.</summary>
        public static float OnLawn(float x, float z, float y)
        {
            if (!WalkStripOn && !LawnIsleOn) return y;
            lock (lawnTopsOf)
            {
                if (!lawnTopsOf.TryGetValue(LotTileKey(Mathf.FloorToInt(x / TileSize), Mathf.FloorToInt(z / TileSize)), out var d) || !d.TryGetValue(LotTileKey(Mathf.FloorToInt(x / LawnCellM), Mathf.FloorToInt(z / LawnCellM)), out float top) || top <= y || top > y + 1.2f) return y;
                LawnPlants++; LawnPlantMostM = Mathf.Max(LawnPlantMostM, top - y); LawnTold?.Add(new Vector3(x, top, z)); return top;
            }
        }
        /// <summary>(tools) every plant's and sign's place that was asked for and lifted, with the lawn's height there.</summary>
        public static List<Vector3> LawnTold;
        public static void LawnPlantsSay(int tx, int tz) { if (LawnPlants > 0) Debug.Log($"[LawnIsle] tile {tx}_{tz}: {LawnPlants} plants and signs stand on a lifted lawn, up to {LawnPlantMostM / 0.0254f:0.0} in higher than before"); LawnPlants = 0; LawnPlantMostM = 0f; }

        // ------------------------------------------------------------------ for what stands beside the road
        /// <summary>The sidewalk beside a street at arc s, from a to b metres out of its drawn edge (a: the planting strip); side as the walk builder has it, +1 left of travel.</summary>
        public static bool WalkBand(CityMap map, CityMap.Edge e, int side, float s, out float a, out float b)
        {
            a = b = 0f; if (!WalkStripOn || e.link || e.tunnel) return false;
            var r = SurveyWalkScope(() =>
            {
                if (!WalkSide(map, e, side)) return Vector2.zero; float w = SurveyWalkW(map, e, side, s, Cs3WalkW(map, e)); if (w < WalkMinM) return Vector2.zero;
                return WsAt(map, e, side, s, out float st, out float wk) ? new Vector2(st, st + wk) : new Vector2(0f, w);
            });
            a = r.x; b = r.y; return b > 0f;
        }
        /// <summary>The sidewalk beside a street from 6 m before s to 6 m past it (it is laid in chords, so it may lie a little nearer or farther than at s itself): the
        /// strip where it is narrowest and widest, and the walk's back where it is farthest. False: no strip along here.</summary>
        public static bool WalkBandNear(CityMap map, CityMap.Edge e, int side, float s, out float aMin, out float aMax, out float bMax)
        {
            aMin = float.MaxValue; aMax = bMax = 0f; if (!WalkStripOn || e.link || e.tunnel) return false;
            for (int q = -2; q <= 2; q++) { float at = Mathf.Clamp(s + 3f * q, 0f, e.length); if (!WalkBand(map, e, side, at, out float a, out float b)) { aMin = 0f; continue; } aMin = Mathf.Min(aMin, a); aMax = Mathf.Max(aMax, a); bMax = Mathf.Max(bMax, b); }
            return aMax > 0f;
        }
        static readonly HashSet<int> wsSegs = new HashSet<int>();
        /// <summary>Does this point stand on a sidewalk that lies behind a strip (all: on any street's sidewalk), or closer than keep to it?</summary>
        public static bool WsOnWalk(CityMap map, Vector2 p, float keep, bool all = false)
        {
            if (!WalkStripOn) return false; wsSegs.Clear(); map.EdgeSegsInRect(p - Vector2.one * 24f, p + Vector2.one * 24f, wsSegs);
            foreach (int packed in wsSegs)
            {
                var e = map.edges[packed >> 12]; int si = packed & 0xFFF; if (e.tunnel || e.link) continue; Vector2 a = e.pts[si], ab = e.pts[si + 1] - a; float l2 = ab.sqrMagnitude, tq = l2 > 1e-8f ? Vector2.Dot(p - a, ab) / l2 : 0f; if (tq < 0f || tq > 1f) continue; float at = e.s[si] + Mathf.Sqrt(l2) * tq;
                float lat = Cross2(ab, p - a) / Mathf.Max(1e-4f, Mathf.Sqrt(l2)); int side = lat > 0f ? 1 : -1; LineModel.Extents(e, at, out float eM, out float eP); float off = Mathf.Abs(lat) - (side > 0 ? eP : eM); if (off < (all ? 0f : 0.3f) || off > 9f) continue;
                for (int q = -1; q <= 1; q++) if (WalkBand(map, e, side, Mathf.Clamp(at + 3f * q, 0f, e.length), out float wa, out float wb) && (wa > 0f || all) && off > wa - keep && off < wb + keep) return true;
            }
            return false;
        }
        /// <summary>RoadsideOccupancy: nothing stands on a sidewalk that lies behind its strip (its clear-zone bit).</summary>
        internal static void WsMark(RoadsideOccupancy o, CityMap map, CityMap.Edge e, float s0, float s1)
        {
            for (int side = -1; side <= 1; side += 2)
            {
                if (!WalkBand(map, e, side, 0.5f * (s0 + s1), out float a, out float b) || a <= 0f) continue;
                Vector2 At(float s) { LineModel.Extents(e, s, out float eM, out float eP); return e.PointAt(s) + LineModel.SectionLeft(e, s) * (side * ((side > 0 ? eP : eM) + 0.5f * (a + b))); }
                o.MarkCapsule(At(s0), At(s1), 0.5f * (b - a) + 0.3f + RoadsideOccupancy.CellPadM, RoadsideOccupancy.Clear);
            }
        }
        /// <summary>Does a driveway, a lot's entrance or a crosswalk's landing cross within r of this point beside the road?</summary>
        public static bool WsCrossed(CityMap map, Trims trims, Vector2 p, float r)
        {
            if (WsLandingsNear(map, trims, p, 20f)) for (int k = 0; k < 5; k++) if (WsLanding(p + new Vector2(k == 1 ? r : k == 2 ? -r : 0f, k == 3 ? r : k == 4 ? -r : 0f), Vector2.zero)) return true;
            for (int k = 0; k < 5; k++) if (ApronAt(map, p.x + (k == 1 ? r : k == 2 ? -r : 0f), p.y + (k == 3 ? r : k == 4 ? -r : 0f))) return true;
            return false;
        }

        // ------------------------------------------------------------------ the lawn
        /// <summary>A point x metres out from the drawn edge on the walk's cross-section p, a hair proud (at the curb's height as far as its top reaches).</summary>
        static Vector3 WsPt(Vector3 e, Vector3[] p, float x)
        {
            var d = p[3] - e; d.y = 0f; float w = d.magnitude, nose = Flat(p[2] - e); if (w < 1e-3f) return new Vector3(e.x, p[3].y, e.z); var q = e + d * (x / w);
            q.y = (x <= nose || w - nose < 0.02f ? p[2].y : Mathf.LerpUnclamped(p[2].y, p[3].y, (x - nose) / (w - nose))) + WsLiftM; return q;
        }
        /// <summary>How much of the strip is paved at u, from the curb out (0 none, 1 all), read a hair to the side the piece lies on.</summary>
        static float WsPaved(float u, float on)
        {
            u += on * 1e-3f; float most = 0f;
            foreach (var c in wsCuts) { float d = u < c.a ? c.a - u : u > c.b ? u - c.b : 0f; most = Mathf.Max(most, 1f - d / Mathf.Max(0.01f, c.flare)); }
            return Mathf.Clamp01(most);
        }
        /// <summary>The lawn on one laid piece of the walk's face (pa to pb, u0 to u1 metres along), from the curb's back to the strip's width (sa, sb), less
        /// what crosses it.</summary>
        static void WsLawn(Vector3 eA, Vector3 eB, Vector3[] pa, Vector3[] pb, float sa, float sb, float u0, float u1, float roll, Vector3 o)
        {
            if ((sa <= 0f && sb <= 0f) || u1 - u0 < 1e-3f) return; float curb = Mathf.Lerp(WsCurbTopM, RNoseOut + 0.05f, roll);
            wsAt.Clear(); wsAt.Add(u0); wsAt.Add(u1); void Add(float u) { if (u > u0 + 0.01f && u < u1 - 0.01f) wsAt.Add(u); }
            foreach (var c in wsCuts) { Add(c.a - c.flare); Add(c.a); Add(c.b); Add(c.b + c.flare); }
            wsAt.Sort(); var bk = GroundBucket(false); bool nc = Bucket.NoCollide; Bucket.NoCollide = true;
            Vector3 P(float f, float x) => Vector3.Lerp(WsPt(eA, pa, x), WsPt(eB, pb, x), f); Vector2 U(Vector3 p) => GroundUV(false, p.x + o.x, p.z + o.z);
            for (int q = 1; q < wsAt.Count; q++)
            {
                float a = wsAt[q - 1], b = wsAt[q]; if (b - a < 5e-3f) continue; float ca = WsPaved(a, 1f), cb = WsPaved(b, -1f); if (ca >= 0.999f && cb >= 0.999f) continue;
                float fa = (a - u0) / (u1 - u0), fb = (b - u0) / (u1 - u0), xa1 = Mathf.Lerp(sa, sb, fa), xb1 = Mathf.Lerp(sa, sb, fb), xa0 = Mathf.Lerp(Mathf.Min(curb, xa1), xa1, ca), xb0 = Mathf.Lerp(Mathf.Min(curb, xb1), xb1, cb);
                if (xa1 - xa0 < 0.02f && xb1 - xb0 < 0.02f) continue;
                Vector3 A0 = P(fa, xa0), A1 = P(fa, xa1), B1 = P(fb, xb1), B0 = P(fb, xb0); bk.Up(A0, A1, B1, B0, U(A0), U(A1), U(B1), U(B0));
                WsLawnM2 += 0.5f * (xa1 - xa0 + xb1 - xb0) * Flat(B1 - A1);
                int nu = Mathf.Max(1, Mathf.CeilToInt(Flat(B1 - A1) / 0.3f)), nv = Mathf.Max(1, Mathf.CeilToInt(Mathf.Max(xa1 - xa0, xb1 - xb0) / 0.3f));
                for (int x = 0; x <= nu; x++) for (int z = 0; z <= nv; z++) { var g = Vector3.Lerp(Vector3.Lerp(A0, B0, (float)x / nu), Vector3.Lerp(A1, B1, (float)x / nu), (float)z / nv); LawnTopPut(g.x + o.x, g.z + o.z, g.y + o.y); }
            }
            Bucket.NoCollide = nc;
        }
    }
}
