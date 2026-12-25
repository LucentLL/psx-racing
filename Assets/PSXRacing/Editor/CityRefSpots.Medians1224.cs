using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using PSXRacing.City;
using UnityEngine;

namespace PSXRacing.EditorTools
{
    // (MEDIANS-1224, the owner's slide 9 of 12-24) "Why do some bridge medians not extend fully across bridge?"
    public static partial class CityRefSpots
    {
        /// <summary>PSX_BM_NAME (part of a road's name), PSX_BM_BOX x0,z0,x1,z1: every edge on structure there, its shared medians and its deck pairs.</summary>
        public static void BridgeMedianDump()
        {
            var ci = CultureInfo.InvariantCulture; string F(float v) => v.ToString("0.0", ci);
            var map = CityMap.Get(); var trims = CityMeshes.ComputeTrims(map); string name = System.Environment.GetEnvironmentVariable("PSX_BM_NAME") ?? "";
            var bx = (System.Environment.GetEnvironmentVariable("PSX_BM_BOX") ?? "-99999,-99999,99999,99999").Split(','); var B = new float[4]; for (int i = 0; i < 4; i++) B[i] = float.Parse(bx[i], ci);
            foreach (var e in map.edges)
            {
                if (e.stElev == null || !(e.name ?? "").Contains(name)) continue; var p = e.PointAt(0.5f * e.length); if (p.x < B[0] || p.y < B[1] || p.x > B[2] || p.y > B[3]) continue;
                var sb = new StringBuilder(); int n = e.stS.Length;
                for (int i = 0; i < n;) { if (!e.stElev[i]) { i++; continue; } int j = i; while (j + 1 < n && e.stElev[j + 1]) j++; var q = e.PointAt(0.5f * (e.stS[i] + e.stS[j])); sb.Append($" deck {F(e.stS[i])}..{F(e.stS[j])} at ({F(q.x)},{F(q.y)})"); i = j + 1; }
                if (sb.Length == 0 && name == "") continue;
                var t = e.PointAt(Mathf.Min(e.length, 0.5f * e.length + 1f)) - p;
                string ex = CitySignData.ExitAt(map.nodes[e.b], out var X) ? $" ENDS AT EXIT {X.number} {X.route} {X.dest1}" : "";
                Debug.Log($"[BM]{ex} e{e.index} '{e.name}' cls {e.cls}{(e.link ? " link" : "")} L {F(e.length)} mid ({F(p.x)},{F(p.y)}) dir ({F(t.x)},{F(t.y)}) {sb}");
                if (trims.unions[e.index] != null) foreach (var r in trims.unions[e.index]) Debug.Log($"[BM]    run side {r.side} {F(r.s0)}..{F(r.s1)} {r.median} {(r.owner ? "OWNER" : "partner")} nb e{r.nb} pair {r.pair}{(r.approach ? " approach" : "")}{(r.fill ? " fill" : "")} open {r.open0}/{r.open1} split {r.split0}/{r.split1}");
                foreach (var d in map.deckPairs) if (d.a == e.index || d.b == e.index) Debug.Log($"[BM]    pair e{d.a}/e{d.b} {d.kind} gap {F(d.gap)} min {F(d.gapMin)} over {F(d.overlap)} union {d.union} '{d.why}' {d.median} G {F(d.G)} a {F(d.a0)}..{F(d.a1)} b {F(d.b0)}..{F(d.b1)}{(d.solved ? " solved" : "")}");
            }
        }

        /// <summary>PSX_BW_DIR: every shared bridge strip in Charlotte (its owner's run over the deck), what stands on it and how wide it is along the way: bw_runs_TAG.tsv.</summary>
        public static void BridgeRunList()
        {
            var ci = CultureInfo.InvariantCulture; string F(float v) => v.ToString("0.0", ci); string dir = System.Environment.GetEnvironmentVariable("PSX_BW_DIR"), tag = System.Environment.GetEnvironmentVariable("PSX_BW_TAG") ?? "x";
            var map = CityMap.Get(); var trims = CityMeshes.ComputeTrims(map); var sb = new StringBuilder("edge\tside\ts0\ts1\tm\tkind\ttable\tdraws\tsolid\twhy\tgap\topen0\topen1\twmin\twmean\twmax\tm>=1.2\tx\tz\tnb\tcls\tname\twidths\n"); int n = 0;
            foreach (var e in map.edges)
            {
                var l = trims.unions[e.index]; if (l == null) continue;
                foreach (var r in l)
                {
                    if (!r.owner || r.approach || r.pair < 0) continue; var d = map.deckPairs[r.pair]; var w = new List<float>(); for (float s = r.s0; s <= r.s1 + 0.01f; s += 1f) if (CityMeshes.UnionStripAt(map, trims, r, s, out _, out _, out float x)) w.Add(x); if (w.Count == 0) continue;
                    var q = e.PointAt(0.5f * (r.s0 + r.s1)); n++; int st = Mathf.Max(1, w.Count / 12);
                    sb.Append(string.Format(ci, "{0}\t{1}\t{2:0.0}\t{3:0.0}\t{4:0.0}\t{5}\t{6}\t{7}\t{8}\t{9}\t{10:0.0}\t{11}\t{12}\t{13:0.0}\t{14:0.0}\t{15:0.0}\t{16}\t{17:0.0}\t{18:0.0}\t{19}\t{20}{21}\t{22}\t{23}\n", e.index, r.side, r.s0, r.s1, r.s1 - r.s0, d.kind, d.median, r.median, CityMeshes.UnionDrawsSolid(r) ? 1 : 0, d.why, d.gap, r.open0 ? 1 : 0, r.open1 ? 1 : 0, w.Min(), w.Average(), w.Max(), w.Count(x => x >= 1.2f), q.x, q.y, r.nb, e.cls, e.link ? "L" : "", e.name, string.Join(" ", w.Where((x, i) => i % st == 0).Select(F))));
                }
            }
            File.WriteAllText(Path.Combine(dir, "bw_runs_" + tag + ".tsv"), sb.ToString()); Debug.Log($"[BW] {n} bridge strips listed"); if (Application.isBatchMode) UnityEditor.EditorApplication.Exit(0);
        }

        /// <summary>PSX_BP_AT x,z: the ground across a road's side there, every 2 m from the road's edge outward: the drawn ground, the raw land, the track beds.</summary>
        public static void BankProbe()
        {
            var ci = CultureInfo.InvariantCulture; var q = System.Environment.GetEnvironmentVariable("PSX_BP_AT").Split(','); var at = new Vector2(float.Parse(q[0], ci), float.Parse(q[1], ci)); var map = CityMap.Get(); var trims = CityMeshes.ComputeTrims(map); var bld = new Dictionary<long, List<CityBuildings.B>>(); CityRail.SolveAll(map, trims, bld);
            CityMap.Edge E = null; float bs = 0f, bd = 1e9f; foreach (var e in map.edges) { if (e.tunnel || e.cls < 4 || e.link) continue; CityElevation.ProjectOn(e, at, out float s); float d = Vector2.Distance(e.PointAt(s), at); if (d < bd) { bd = d; bs = s; E = e; } }
            var p0 = E.PointAt(bs); var dir = (at - p0).normalized; Debug.Log($"[BP] e{E.index} '{E.name}' s {bs:0} at ({p0.x:0},{p0.y:0}) y {E.YAt(bs):0.00}; the spot is {bd:0} m off its line"); var sb = new StringBuilder();
            for (float d = 0f; d < bd + 40f; d += 2f) { var p = p0 + dir * d; sb.Append(string.Format(ci, " {0:0}:{1:0.0}/{2:0.0}{3}", d, CityMeshes.SharedGroundAt(map, trims, bld, p.x, p.y) - E.YAt(bs), CityElevation.GroundY(map, p.x, p.y) - E.YAt(bs), CityRail.OnBed(map, trims, bld, p) ? "BED" : "")); }
            Debug.Log("[BP] metres off the line : drawn ground / terms, over the road's height:" + sb); foreach (var w in CityRail.Ways) { if (!w.Drawn || w.p == null) continue; for (int i = 0; i < w.p.Length; i++) if ((w.p[i] - at).sqrMagnitude < 100f) { Debug.Log($"[BP] a track within 10 m: kind {w.kind} solved {w.solved}, its station {i} at ({w.p[i].x:0},{w.p[i].y:0})"); break; } }
            if (Application.isBatchMode) UnityEditor.EditorApplication.Exit(0);
        }

        /// <summary>PSX_SP_EDGES=a,b,..: which tile draws which span of a road (every tile it touches and their neighbours built one by one), and each tile's own cross-sections of it.</summary>
        public static void SpanProbe()
        {
            var ci = CultureInfo.InvariantCulture; var map = CityMap.Get(); var trims = CityMeshes.ComputeTrims(map); var noBld = new Dictionary<long, List<CityBuildings.B>>(); float T = CityMeshes.TileSize;
            foreach (var tok in System.Environment.GetEnvironmentVariable("PSX_SP_EDGES").Split(','))
            {
                var e = map.edges[int.Parse(tok, ci)]; var tiles = new SortedSet<(int, int)>(); for (float s = 0f; s <= e.length; s += 1f) { var p = e.PointAt(s); for (int k = -1; k <= 1; k++) for (int j = -1; j <= 1; j++) tiles.Add((Mathf.FloorToInt((p.x + k * 20f) / T), Mathf.FloorToInt((p.y + j * 20f) / T))); }
                Debug.Log($"[SP] e{e.index} '{e.name}' L {e.length.ToString("0.0", ci)}, tile size {T}");
                foreach (var (tx, tz) in tiles)
                {
                    CityMeshes.AuditView.BeginRecord(); var tm = CityMeshes.Build(map, trims, noBld, tx, tz); var l = CityMeshes.AuditView.Spans.Where(q => q.edge == e.index).OrderBy(q => q.s0).ToList(); CityMeshes.AuditView.EndRecord();
                    var sec = new List<CityMeshes.AuditView.SectionView>(); CityMeshes.AuditView.SectionsOf(e.index, sec); Debug.Log($"[SP]   tile {tx},{tz}: draws {string.Join(" ", l.Select(q => q.s0.ToString("0.0", ci) + ".." + q.s1.ToString("0.0", ci)))} | sections {string.Join(" ", sec.Select(q => q.s.ToString("0.0", ci)))} | {(tm == null ? "NO TILE" : "")}"); if (tm != null) McDrop(tm);
                }
            }
            if (Application.isBatchMode) UnityEditor.EditorApplication.Exit(0);
        }

        // ------------------------------------------------------------------
        //  THE COUNT. Every metre of every bridge deck, both sides, read off the built tiles: a line 0.45 m over the road from 0.6 m
        //  inside the carriageway's drawn edge outward. WALL: it meets a wall within 6 m or before the next road. SHARED: it meets one
        //  between this road and the next one beside it (at most 20 m off, at most 1.2 m higher or lower). JOINED: the next road's
        //  pavement begins where this one's ends (lanes that merge or part). OPEN: the next road lies beyond a strip and nothing stands
        //  between them. FALL: no road beside it and no wall. A stretch is 2 m or more of one kind; its ends say what stands there.
        // ------------------------------------------------------------------
        sealed class BwTile { public Vector3 o; public Vector3[] v; public List<int>[] cell; }
        static BwTile BwRead(CityMeshes.TileMeshes tm)
        {
            var l = new List<Vector3>(1 << 14); var t = new BwTile { o = tm.origin, cell = new List<int>[McN * McN] };
            foreach (var m in new[] { tm.barriers, tm.guardrails })
            {
                if (m == null) continue; var v = m.vertices;
                for (int s = 0; s < m.subMeshCount; s++)
                {
                    var ix = m.GetTriangles(s);
                    for (int i = 0; i + 2 < ix.Length; i += 3)
                    {
                        Vector3 a = v[ix[i]], b = v[ix[i + 1]], c = v[ix[i + 2]]; float y0 = Mathf.Min(a.y, Mathf.Min(b.y, c.y)), y1 = Mathf.Max(a.y, Mathf.Max(b.y, c.y)); if (y1 - y0 < 0.02f) continue; int id = l.Count; l.Add(a); l.Add(b); l.Add(c);
                        int i0 = Mathf.Clamp(Mathf.FloorToInt(Mathf.Min(a.x, Mathf.Min(b.x, c.x)) / McCell), 0, McN - 1), i1 = Mathf.Clamp(Mathf.FloorToInt(Mathf.Max(a.x, Mathf.Max(b.x, c.x)) / McCell), 0, McN - 1), j0 = Mathf.Clamp(Mathf.FloorToInt(Mathf.Min(a.z, Mathf.Min(b.z, c.z)) / McCell), 0, McN - 1), j1 = Mathf.Clamp(Mathf.FloorToInt(Mathf.Max(a.z, Mathf.Max(b.z, c.z)) / McCell), 0, McN - 1);
                        for (int j = j0; j <= j1; j++) for (int k = i0; k <= i1; k++) (t.cell[j * McN + k] ?? (t.cell[j * McN + k] = new List<int>(8))).Add(id);
                    }
                }
            }
            t.v = l.ToArray(); return t;
        }
        /// <summary>The first wall on the line from A to B (world), as metres from A; -1 none.</summary>
        static float BwHit(BwTile t, Vector3 A, Vector3 B)
        {
            if (t == null) return -1f; A -= t.o; B -= t.o; float L = new Vector2(B.x - A.x, B.z - A.z).magnitude, best = float.MaxValue; int n = Mathf.Max(1, Mathf.CeilToInt(L)); int last = -1;
            for (int k = 0; k <= n; k++)
            {
                var q = Vector3.Lerp(A, B, (float)k / n); int ci = Mathf.FloorToInt(q.x / McCell), cj = Mathf.FloorToInt(q.z / McCell);
                for (int dj = -1; dj <= 1; dj++) for (int di = -1; di <= 1; di++)
                    {
                        int i = Mathf.Clamp(ci + di, 0, McN - 1), j = Mathf.Clamp(cj + dj, 0, McN - 1), c = j * McN + i; if (c == last || t.cell[c] == null) continue;
                        foreach (int id in t.cell[c])
                        {
                            // the triangle cut by the line's own height: a segment in plan
                            Vector3 a = t.v[id], b = t.v[id + 1], d = t.v[id + 2]; float ya = a.y - Yat(a), yb = b.y - Yat(b), yd = d.y - Yat(d); Vector2 p0 = default, p1 = default; int m = 0;
                            void E(Vector3 u, Vector3 w, float yu, float yw) { if ((yu < 0f) == (yw < 0f) || m > 1) return; var r = Vector3.Lerp(u, w, yu / (yu - yw)); if (m++ == 0) p0 = new Vector2(r.x, r.z); else p1 = new Vector2(r.x, r.z); }
                            E(a, b, ya, yb); E(b, d, yb, yd); E(d, a, yd, ya); if (m < 2) continue;
                            var o = new Vector2(A.x, A.z); var dir = new Vector2(B.x - A.x, B.z - A.z); var e = p1 - p0; float den = dir.x * e.y - dir.y * e.x; if (Mathf.Abs(den) < 1e-9f) continue; var w0 = p0 - o; float f = (w0.x * e.y - w0.y * e.x) / den, g = (w0.x * dir.y - w0.y * dir.x) / den;
                            if (f >= 0f && f <= 1f && g >= -1e-3f && g <= 1.001f) best = Mathf.Min(best, f * L);
                        }
                    }
            }
            return best == float.MaxValue ? -1f : best;
            float Yat(Vector3 p) { var d = new Vector2(B.x - A.x, B.z - A.z); float f = d.sqrMagnitude < 1e-6f ? 0f : Mathf.Clamp01(Vector2.Dot(new Vector2(p.x - A.x, p.z - A.z), d) / d.sqrMagnitude); return Mathf.Lerp(A.y, B.y, f); }
        }

        struct BwS { public int e, side; public float s, w; public char k; public Vector2 p; public int nb; public bool opp; }

        /// <summary>PSX_BW_DIR, PSX_BW_TAG, PSX_BW_NEAR=x,z,r, PSX_BW_PART=k/n, PSX_MC_RACE (race edges).</summary>
        public static void BridgeWallCensus()
        {
            var inv = CultureInfo.InvariantCulture; int code = 0; string dir = FcEnv("PSX_BW_DIR") ?? "Screenshots/City/medians", tag = FcEnv("PSX_BW_TAG") ?? "x"; Directory.CreateDirectory(dir); var go = new GameObject("~bridgewalls"); CityMeshes.ToolsGroundOnly = true;
            try
            {
                var map = CityMap.Get(); var world = go.AddComponent<CityWorld>(); world.EnsureRing(Vector3.zero, 0); world.DropAll(); var trims = world.NodeTrims; var noBld = new Dictionary<long, List<CityBuildings.B>>(); float T = CityMeshes.TileSize;
                Vector3 near = Vector3.zero; if (FcEnv("PSX_BW_NEAR") != null) { var q = FcEnv("PSX_BW_NEAR").Split(','); near = new Vector3(float.Parse(q[0], inv), float.Parse(q[1], inv), float.Parse(q[2], inv)); }
                int pk = 0, pn = 1; if (FcEnv("PSX_BW_PART") != null) { var q = FcEnv("PSX_BW_PART").Split('/'); pk = int.Parse(q[0]); pn = int.Parse(q[1]); }
                var race = new HashSet<int>(); foreach (var r in map.routes) foreach (int x in r.edges) race.Add(x); if (FcEnv("PSX_MC_RACE") != null) foreach (var l in File.ReadAllLines(FcEnv("PSX_MC_RACE"))) if (int.TryParse(l, out int re)) race.Add(Math.Abs(re));
                // the decks' metres, by tile
                var by = new SortedDictionary<(int tz, int tx), List<(int e, float s)>>();
                foreach (var e in map.edges)
                {
                    if (e.stElev == null || e.tunnel || e.a == e.b) continue; float lo = trims.atA[e.index], hi = e.length - trims.atB[e.index];
                    for (float s = 0.5f; s < e.length; s += 1f)
                    {
                        if (s < lo || s > hi || !e.ElevatedAt(s)) continue; var p = e.PointAt(s); if (near.z > 0f && (p - new Vector2(near.x, near.y)).sqrMagnitude > near.z * near.z) continue;
                        int tz = Mathf.FloorToInt(p.y / T), tx = Mathf.FloorToInt(p.x / T); if (((tz / 3) % pn + pn) % pn != pk) continue; if (!by.TryGetValue((tz, tx), out var l)) by[(tz, tx)] = l = new List<(int, float)>(); l.Add((e.index, s));
                    }
                }
                Console.WriteLine($"[BW] {by.Count} tiles with a deck, {by.Values.Sum(l => l.Count)} m of road on decks"); var cache = new Dictionary<(int, int), BwTile>(); var clock = System.Diagnostics.Stopwatch.StartNew(); int built = 0, done = 0; var S = new List<BwS>(); var scratch = new HashSet<int>();
                BwTile At(int tx, int tz) { if (cache.TryGetValue((tz, tx), out var t)) return t; var tm = CityMeshes.Build(map, trims, noBld, tx, tz); built++; t = null; if (tm != null) { t = BwRead(tm); McDrop(tm); } cache[(tz, tx)] = t; return t; }
                float Hit(Vector3 a, Vector3 b)
                {
                    float best = -1f; const float O = 30f; int x0 = Mathf.FloorToInt((Mathf.Min(a.x, b.x) - O) / T), x1 = Mathf.FloorToInt((Mathf.Max(a.x, b.x) + O) / T), z0 = Mathf.FloorToInt((Mathf.Min(a.z, b.z) - O) / T), z1 = Mathf.FloorToInt((Mathf.Max(a.z, b.z) + O) / T);   // (a road piece belongs to the tile that holds its middle and may reach over the border)
                   
                    for (int z = z0; z <= z1; z++) for (int x = x0; x <= x1; x++) { float h = BwHit(At(x, z), a, b); if (h >= 0f && (best < 0f || h < best)) best = h; } return best;
                }
                bool Kerbed(int ei, int side, float s) { var l = trims.unions?[ei]; if (l != null) foreach (var u in l) if (u.side == side && u.Covers(s, 0.6f) && u.median == DeckPairs.Median.Raised && CityMeshes.UnionDrawsSolid(u.owner || u.mirror == null ? u : u.mirror)) return true; return false; }
                int rowNow = int.MinValue;
                foreach (var kv in by)
                {
                    if (kv.Key.tz != rowNow) { rowNow = kv.Key.tz; foreach (var k in cache.Keys.Where(k => k.Item1 < rowNow - 1).ToList()) cache.Remove(k); }
                    At(kv.Key.tx, kv.Key.tz); if (++done % 40 == 0) Console.WriteLine($"[BW] {done} of {by.Count} tiles, {built} built, {clock.Elapsed.TotalSeconds:0} s");
                    foreach (var (ei, s) in kv.Value)
                    {
                        var e = map.edges[ei]; var p = e.PointAt(s); var tan = e.TangentAt(s); var rt = new Vector2(-tan.y, tan.x); CityMeshes.LaneExtents(map, trims, e, s, out float hL, out float hR); if (hL + hR < 0.5f) continue; float y = e.YAt(s) + 0.45f;
                        for (int side = -1; side <= 1; side += 2)
                        {
                            float lat = side > 0 ? hR : -hL; var n = rt * side; var P = p + rt * lat; var r = new BwS { e = ei, side = side, s = s, p = P, nb = -1 };
                            // the next road on this side
                            scratch.Clear(); map.EdgeSegsInRect(P - Vector2.one * 24f, P + Vector2.one * 24f, scratch); float bw = float.MaxValue; Vector2 bQ = default; float bY = 0f; bool on = false; var seen = new HashSet<int>();
                            foreach (int seg in scratch)
                            {
                                var o = map.edges[seg >> 12]; if (o == e || o.tunnel || !seen.Add(o.index)) continue; CityElevation.ProjectOn(o, P, out float t); if (t < trims.atA[o.index] - 0.01f && trims.atA[o.index] > 0.5f || t > o.length - trims.atB[o.index] + 0.01f && trims.atB[o.index] > 0.5f) { if (!map.nodeEdges[e.a].Contains(o.index) && !map.nodeEdges[e.b].Contains(o.index)) { } else continue; }
                                var po = o.PointAt(t); if (Mathf.Abs(Vector2.Dot(P - po, o.TangentAt(t))) > 1f) continue; if (Mathf.Abs(o.YAt(t) - e.YAt(s)) > 1.2f) continue; var to = o.TangentAt(t); if (Mathf.Abs(Vector2.Dot(to, tan)) < 0.8f) continue;
                                CityMeshes.LaneExtents(map, trims, o, t, out float oL, out float oR); if (oL + oR < 0.5f) continue; float c = Vector2.Dot(P - po, new Vector2(-to.y, to.x)); if (c <= oR + 0.02f && c >= -oL - 0.02f) { on = true; r.nb = o.index; break; }
                                if (Vector2.Dot(po - P, n) <= 0f) continue; float w = c > 0f ? c - oR : -oL - c; if (w < bw) { bw = w; bQ = P + (po - P).normalized * w; bY = o.YAt(t); r.nb = o.index; r.opp = o.oneway && e.oneway ? Vector2.Dot(to, tan) < 0f : false; }
                            }
                            var A = P - n * 0.6f; var a3 = new Vector3(A.x, y, A.y);
                            if (on || CityMeshes.OnDeckPlate(P + n * 0.5f, e.YAt(s))) { r.k = 'J'; r.w = 0f; }
                            else if (bw < 20f)
                            {
                                r.w = bw; var B = bQ + (bQ - P).normalized * (bw > 0.05f ? 0.6f : 0f); if (bw <= 0.05f) B = P + n * 0.6f; float h = Hit(a3, new Vector3(B.x, bY + 0.45f, B.y)); r.k = h >= 0f ? (h < 1.6f ? 'W' : 'S') : bw < 0.35f ? 'J' : 'O'; if (r.k == 'O' && Kerbed(ei, side, s)) r.k = 'C';
                            }
                            else { r.nb = -1; var B = P + n * 6f; float h = Hit(a3, new Vector3(B.x, y, B.y)); r.k = h >= 0f ? 'W' : 'F'; }
                            S.Add(r);
                        }
                    }
                }
                // stretches
                var tsv = new StringBuilder("kind\tm\twmin\twmean\twmax\tx\tz\tedge\tside\ts0\ts1\tnext\tway\tbefore\tafter\trace\tcls\tname\n"); var sum = new Dictionary<string, (int n, float m, int rn, float rm)>(); int blunt = 0, bluntRace = 0; var metres = S.GroupBy(q => q.k).ToDictionary(g => g.Key, g => g.Count());
                foreach (var g in S.GroupBy(q => (q.e, q.side)).OrderBy(g => g.Key.e))
                {
                    var l = g.OrderBy(q => q.s).ToList(); var e = map.edges[g.Key.e];
                    for (int i = 0; i < l.Count;)
                    {
                        int j = i; while (j + 1 < l.Count && l[j + 1].k == l[i].k && l[j + 1].s - l[j].s < 1.5f) j++;
                        char k = l[i].k; string Next(int a, int b, float at) => b < 0 || b >= l.Count || Mathf.Abs(l[b].s - l[a].s) > 1.5f ? (at < 1.6f || at > e.length - 1.6f ? "node" : "deck end") : l[b].k.ToString();
                        if ((k == 'O' || k == 'F') && j - i + 1 >= 2)
                        {
                            string b0 = Next(i, i - 1, l[i].s), b1 = Next(j, j + 1, l[j].s); var mid = l[(i + j) / 2]; bool rc = race.Contains(e.index); int m = j - i + 1; int bl = (b0 == "W" ? 1 : 0) + (b1 == "W" ? 1 : 0); blunt += bl; if (rc) bluntRace += bl;
                            float w0 = l.Skip(i).Take(m).Min(q => q.w), w1 = l.Skip(i).Take(m).Max(q => q.w), wm = l.Skip(i).Take(m).Average(q => q.w); string kind = k == 'F' ? "FALL" : w1 < 1.5f ? "OPEN<1.5m" : l[i].opp ? "OPEN opposed" : "OPEN same way";
                            sum.TryGetValue(kind, out var c); sum[kind] = (c.n + 1, c.m + m, c.rn + (rc ? 1 : 0), c.rm + (rc ? m : 0));
                            tsv.Append(string.Format(inv, "{0}\t{1}\t{2:0.0}\t{3:0.0}\t{4:0.0}\t{5:0.0}\t{6:0.0}\t{7}\t{8}\t{9:0.0}\t{10:0.0}\t{11}\t{12}\t{13}\t{14}\t{15}\t{16}{17}\t{18}\n", kind, m, w0, wm, w1, mid.p.x, mid.p.y, e.index, g.Key.side, l[i].s - 0.5f, l[j].s + 0.5f, mid.nb, mid.opp ? "opposed" : "same", b0, b1, rc ? 1 : 0, e.cls, e.link ? "L" : "", e.name));
                        }
                        i = j + 1;
                    }
                }
                string name = "bw_" + tag + (pn > 1 ? "_p" + pk : ""); File.WriteAllText(Path.Combine(dir, name + ".tsv"), tsv.ToString());
                string R = string.Format(inv, "{0} tiles with a deck, {1} built, {2:0} s; metres of deck side by kind: {3}\n", by.Count, built, clock.Elapsed.TotalSeconds, string.Join(", ", metres.OrderBy(k => k.Key).Select(k => k.Key + " " + k.Value)));
                foreach (var k in sum.OrderBy(k => k.Key)) R += string.Format(inv, "{0}: {1} stretches, {2:0} m; on race routes {3}, {4:0} m\n", k.Key, k.Value.n, k.Value.m, k.Value.rn, k.Value.rm); R += $"walls that end against an open stretch on the deck: {blunt}; on race routes {bluntRace}\n"; File.WriteAllText(Path.Combine(dir, name + ".txt"), R); Console.WriteLine(R);
            }
            catch (Exception ex) { Debug.LogError("[BW] FAILED " + ex); code = 1; }
            UnityEngine.Object.DestroyImmediate(go); if (Application.isBatchMode) UnityEditor.EditorApplication.Exit(code);
        }
        /// <summary>(MEDIANS-143) CityMeshes.ApproachStripTable into PSX_BW_DIR\approaches.tsv.</summary>
        public static void ApproachTable()
        {
            int code = 0; try { var map = CityMap.Get(); var t = CityMeshes.ApproachStripTable(map, CityMeshes.ComputeTrims(map)); File.WriteAllText(Path.Combine(System.Environment.GetEnvironmentVariable("PSX_BW_DIR") ?? ".", "approaches.tsv"), t); var tr2 = CityMeshes.ComputeTrims(map); File.WriteAllText(Path.Combine(System.Environment.GetEnvironmentVariable("PSX_BW_DIR") ?? ".", "seams.tsv"), CityMeshes.SeamTable(map, tr2)); Console.WriteLine("[AS] " + (t.Split('\n').Length - 2) + " approaches"); }
            catch (Exception ex) { Debug.LogError("[AS] FAILED " + ex); code = 1; } if (Application.isBatchMode) UnityEditor.EditorApplication.Exit(code);
        }
    }
}
