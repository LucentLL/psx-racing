using System; using System.IO; using System.Collections.Generic; using System.Globalization; using System.Linq; using System.Text;
using UnityEngine;
using PSXRacing.City;
namespace PSXRacing.EditorTools
{
    public static partial class CityRefSpots
    {
        /// <summary>(MEDIANS-1224) The raised medians that run over a bridge deck, by union run, and what lies in the strip.</summary>
        public static void DeckIslands()
        {
            var inv = CultureInfo.InvariantCulture; int code = 0; string dir = FcEnv("PSX_BW_DIR"), tag = FcEnv("PSX_BW_TAG") ?? "x"; var go = new GameObject("di");
            try
            {
                var map = CityMap.Get(); var world = go.AddComponent<CityWorld>(); world.EnsureRing(Vector3.zero, 0); world.DropAll(); var trims = world.NodeTrims; var noBld = new Dictionary<long, List<CityBuildings.B>>();
                var race = new HashSet<int>(); foreach (var r in map.routes) foreach (int x in r.edges) race.Add(x);
                var o = new StringBuilder("edge\tside\tnb\ts0\ts1\tdeckm\tgap0\tgapm\tgap1\tkind\tsolid\trace\tx\tz\tname\n");
                for (int ei = 0; ei < map.edges.Length; ei++)
                {
                    var l = trims.unions?[ei]; if (l == null) continue; var e = map.edges[ei];
                    foreach (var u in l)
                    {
                        if (!u.owner) continue; float dm = 0f, g0 = 1e9f, g1 = 0f, gs = 0f, sm = 0f; int n = 0;
                        for (float s = u.s0 + 0.5f; s < u.s1; s += 1f)
                        {
                            if (!e.ElevatedAt(s)) continue; dm += 1f; var p = e.PointAt(s); var q = map.edges[u.nb]; CityElevation.ProjectOn(q, p, out float t);
                            CityMeshes.LaneExtents(map, trims, e, s, out float hL, out float hR); CityMeshes.LaneExtents(map, trims, q, t, out float oL, out float oR);
                            var pq = q.PointAt(t); var tq = q.TangentAt(t); float c = Vector2.Dot(p - pq, new Vector2(-tq.y, tq.x)); float g = (p - pq).magnitude - (u.side > 0 ? hR : hL) - (c > 0f ? oR : oL); g0 = Mathf.Min(g0, g); g1 = Mathf.Max(g1, g); gs += g; sm += s; n++;
                        }
                        if (n < 2) continue; var m = e.PointAt(sm / n);
                        o.Append(string.Format(inv, "{0}\t{1}\t{2}\t{3:0.0}\t{4:0.0}\t{5:0}\t{6:0.0}\t{7:0.0}\t{8:0.0}\t{9}\t{10}\t{11}\t{12:0}\t{13:0}\t{14}\n", ei, u.side, u.nb, u.s0, u.s1, dm, g0, gs / n, g1, u.median, CityMeshes.UnionDrawsSolid(u) ? 1 : 0, race.Contains(ei) ? 1 : 0, m.x, m.y, e.name));
                    }
                }
                File.WriteAllText(Path.Combine(dir, "bridgewall_" + tag + ".txt"), typeof(CityMeshes).GetField("bridgeWallLog", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static).GetValue(null) + " | " + string.Join(" ", ((Dictionary<int, List<int>>)typeof(CityMeshes).GetField("bridgeOwnOf", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static).GetValue(null)).Select(k => k.Key + ":" + string.Join(",", k.Value))));
                File.WriteAllText(Path.Combine(dir, "deckislands_" + tag + ".tsv"), o.ToString());
                var L = new StringBuilder();
                foreach (var w in (FcEnv("PSX_DI_AT") ?? "").Split(';'))
                {
                    if (w.Length == 0) continue; var c = w.Split(','); var P = new Vector2(float.Parse(c[0], inv), float.Parse(c[1], inv)); const float T = CityMeshes.TileSize;
                    L.Append("AT " + w + "\n");
                    for (int dz = -1; dz <= 1; dz++) for (int dx = -1; dx <= 1; dx++)
                    {
                    var tm = CityMeshes.Build(map, trims, noBld, Mathf.FloorToInt(P.x / T) + dx, Mathf.FloorToInt(P.y / T) + dz); if (tm == null) continue; L.Append($" tile {dx},{dz}\n");
                    void Look(string nm, Mesh m, CityMeshes.Slot[] sl)
                    {
                        if (m == null) return; var v = m.vertices;
                        for (int s = 0; s < m.subMeshCount; s++)
                        {
                            var ix = m.GetTriangles(s);
                            for (int i = 0; i + 2 < ix.Length; i += 3)
                            {
                                Vector3 a = v[ix[i]] + tm.origin, b = v[ix[i + 1]] + tm.origin, d = v[ix[i + 2]] + tm.origin; float den = (b.z - d.z) * (a.x - d.x) + (d.x - b.x) * (a.z - d.z); if (Mathf.Abs(den) < 1e-6f) continue;
                                float u = ((b.z - d.z) * (P.x - d.x) + (d.x - b.x) * (P.y - d.z)) / den, t = ((d.z - a.z) * (P.x - d.x) + (a.x - d.x) * (P.y - d.z)) / den; if (u < 0f || t < 0f || u + t > 1f) continue;
                                L.Append(string.Format(inv, "  {0}/{1} y {2:0.000} {3} tri ({4:0.0},{5:0.00},{6:0.0}) ({7:0.0},{8:0.00},{9:0.0}) ({10:0.0},{11:0.00},{12:0.0})\n", nm, sl != null ? sl[s].ToString() : s.ToString(), u * a.y + t * b.y + (1 - u - t) * d.y, Vector3.Cross(b - a, d - a).y > 0 ? "up" : "down", a.x, a.y, a.z, b.x, b.y, b.z, d.x, d.y, d.z));
                            }
                        }
                    }
                    Look("roads", tm.roads, tm.roadSlots); Look("ground", tm.ground, tm.groundSlots); Look("kerbs", tm.kerbs, null); Look("bar", tm.barriers, null);
                    }
                }
                File.WriteAllText(Path.Combine(dir, "deckstack_" + tag + ".txt"), L.ToString()); Console.WriteLine("[DI] done");
            }
            catch (Exception ex) { Debug.LogError("[DI] FAILED " + ex); code = 1; }
            UnityEngine.Object.DestroyImmediate(go); if (Application.isBatchMode) UnityEditor.EditorApplication.Exit(code);
        }
        /// <summary>(MEDIANS-143) Every end of a shared strip that stops on its deck before the deck does: how far short, on either road, and what
        /// runs lie there. PSX_DE_EDGES=1,2,..: these edges' runs and structure ends in full.</summary>
        public static void DeckRunEnds()
        {
            var inv = CultureInfo.InvariantCulture; int code = 0; string dir = FcEnv("PSX_BW_DIR"), tag = FcEnv("PSX_BW_TAG") ?? "x"; var go = new GameObject("de");
            try
            {
                var map = CityMap.Get(); var world = go.AddComponent<CityWorld>(); world.EnsureRing(Vector3.zero, 0); world.DropAll(); var trims = world.NodeTrims;
                var o = new StringBuilder("edge\tnb\tend\tmedian\tsolid\topen\tapproach\trun0\trun1\tlen\tshortA\tshortB\tx\tz\tname\n");
                float Short(CityMap.Edge e, float s, int dir2) { float d = 0f; while (d < 12f) { float q = s + dir2 * (d + 0.1f); if (q < 0f || q > e.length) return d + 100f; if (!e.ElevatedAt(q)) return d; d += 0.1f; } return 99f; }
                for (int ei = 0; ei < map.edges.Length; ei++)
                {
                    var l = trims.unions?[ei]; if (l == null) continue; var e = map.edges[ei];
                    foreach (var u in l)
                    {
                        if (!u.owner) continue;
                        for (int end = 0; end < 2; end++)
                        {
                            float s = end == 0 ? u.s0 : u.s1; int d = end == 0 ? -1 : 1; if (!e.ElevatedAt(Mathf.Clamp(s - d * 0.3f, 0f, e.length))) continue;
                            float a = Short(e, s, d); var p = e.PointAt(s); CityMap.Edge q = null; float t = 0f, best = 1e9f; foreach (int yi in u.across ?? new[] { u.nb }) { var c = map.edges[yi]; CityElevation.ProjectOn(c, p, out float tc); float dd = (p - c.PointAt(tc)).magnitude; if (dd < best) { best = dd; q = c; t = tc; } }
                            float b = q == null ? -1f : Short(q, t, Vector2.Dot(e.TangentAt(s) * d, q.TangentAt(t)) > 0f ? 1 : -1);
                            if (a < 0.15f && b < 0.15f) continue;
                            o.Append(string.Format(inv, "{0}\t{1}\t{2}\t{3}\t{4}\t{5}\t{6}\t{7:0.0}\t{8:0.0}\t{9:0.0}\t{10:0.0}\t{11:0.0}\t{12:0.0}\t{13:0.0}\t{14}\n", ei, q?.index, end, u.median, CityMeshes.UnionDrawsSolid(u) ? 1 : 0, (end == 0 ? u.open0 : u.open1) ? 1 : 0, u.approach ? 1 : 0, u.s0, u.s1, e.length, a, b, p.x, p.y, e.name));
                        }
                    }
                }
                File.WriteAllText(Path.Combine(dir, "deckends_" + tag + ".tsv"), o.ToString());
                foreach (var w in (FcEnv("PSX_DE_EDGES") ?? "").Split(','))
                {
                    if (w.Length == 0) continue; var e = map.edges[int.Parse(w)]; var st = new StringBuilder(); for (int i = 0; i < (e.stS?.Length ?? 0); i++) st.Append(string.Format(inv, " {0:0.0}:{1}", e.stS[i], e.stElev[i] ? 1 : 0));
                    Console.WriteLine(string.Format(inv, "[DE] e{0} '{1}' n{2}->n{3} len {4:0.0} trims {5:0.0} {6:0.0} half {7:0.0} stations{8}", e.index, e.name, e.a, e.b, e.length, trims.atA[e.index], trims.atB[e.index], e.HalfMax, st));
                    if (trims.unions?[e.index] != null) foreach (var u in trims.unions[e.index]) Console.WriteLine(string.Format(inv, "[DE]   {0}{1} nb e{2} side {3} {4:0.0}..{5:0.0} {6} open {7}{8} pair {9} across {10}", u.owner ? "OWNER" : "partner", u.approach ? " approach" : "", u.nb, u.side, u.s0, u.s1, u.median, u.open0 ? 1 : 0, u.open1 ? 1 : 0, u.pair, string.Join("/", u.across ?? new int[0])));
                    foreach (var pr in map.deckPairs) if (pr.a == e.index || pr.b == e.index) Console.WriteLine(string.Format(inv, "[DE]   pair e{0}/e{1} {2} {3} union {4} gap {5:0.0} a {6:0.0}..{7:0.0} b {8:0.0}..{9:0.0}", pr.a, pr.b, pr.kind, pr.median, pr.union, pr.gap, pr.a0, pr.a1, pr.b0, pr.b1));
                }
                Console.WriteLine("[DE] done");
            }
            catch (Exception ex) { Debug.LogError("[DE] FAILED " + ex); code = 1; }
            UnityEngine.Object.DestroyImmediate(go); if (Application.isBatchMode) UnityEditor.EditorApplication.Exit(code);
        }
        /// <summary>(MEDIANS-143) The strip between two roads on one bridge, metre by metre from 12 m before to 12 m after each shared run while both
        /// roads are still on the deck: is there a surface in its middle (HOLE), and do two lie within 12 mm of each other (TWICE: they flicker)?</summary>
        public static void DeckStripHoles()
        {
            var inv = CultureInfo.InvariantCulture; int code = 0; string dir = FcEnv("PSX_BW_DIR"), tag = FcEnv("PSX_BW_TAG") ?? "x"; var go = new GameObject("dh");
            try
            {
                var map = CityMap.Get(); var world = go.AddComponent<CityWorld>(); world.EnsureRing(Vector3.zero, 0); world.DropAll(); var trims = world.NodeTrims; var noBld = new Dictionary<long, List<CityBuildings.B>>(); const float T = CityMeshes.TileSize;
                Vector3 near = Vector3.zero; if (FcEnv("PSX_BW_NEAR") != null) { var q = FcEnv("PSX_BW_NEAR").Split(','); near = new Vector3(float.Parse(q[0], inv), float.Parse(q[1], inv), float.Parse(q[2], inv)); }
                var P = new List<(long tile, int e, int nb, float s, Vector3 a, Vector3 b, int med, bool inRun)>();
                for (int ei = 0; ei < map.edges.Length; ei++)
                {
                    var l = trims.unions?[ei]; if (l == null) continue; var e = map.edges[ei]; var done = new HashSet<int>();
                    foreach (var u in l)
                    {
                        if (!u.owner) continue;
                        for (int k = Mathf.CeilToInt(Mathf.Max(0f, u.s0 - 12f)); k <= Mathf.Min(e.length, u.s1 + 12f); k++)
                        {
                            float s = k; if (!e.ElevatedAt(s) || s < 0.3f || s > e.length - 0.3f || !done.Add(k * 2 + (u.side > 0 ? 1 : 0))) continue;
                            var p = e.PointAt(s); if (near.z > 0f && (p - new Vector2(near.x, near.y)).sqrMagnitude > near.z * near.z) continue;
                            if (!CityMeshes.UnionStripAt(map, trims, u, s, out var a, out var b, out float w) || w < 0.6f || w > 9f || Mathf.Abs(a.y - b.y) > 1f) continue;
                            CityMap.Edge q = null; float t = 0f, best = 1e9f; foreach (int yi in u.across ?? new[] { u.nb }) { var c = map.edges[yi]; CityElevation.ProjectOn(c, p, out float tc); float dd = (p - c.PointAt(tc)).magnitude; if (dd < best) { best = dd; q = c; t = tc; } }
                            if (q == null || !q.ElevatedAt(t)) continue; var m = 0.5f * (a + b); bool inRun = false; foreach (var r in l) if (r.side == u.side && s >= r.s0 - 0.05f && s <= r.s1 + 0.05f) inRun = true;
                            P.Add((((long)Mathf.FloorToInt(m.z / T) << 32) ^ (uint)Mathf.FloorToInt(m.x / T), ei, q.index, s, a, b, (int)u.median, inRun));
                        }
                    }
                }
                Console.WriteLine($"[DH] {P.Count} m of strip on {P.Select(x => x.tile).Distinct().Count()} tiles");
                var res = new Dictionary<(int e, int s, int nb), (string kind, float x, float z, float y, string what)>(); int built = 0; float holes = 0, twice = 0;
                foreach (var g in P.GroupBy(x => x.tile).OrderBy(x => x.Key))
                {
                    int tz = (int)(g.Key >> 32), tx = (int)(uint)g.Key; var tm = CityMeshes.Build(map, trims, noBld, tx, tz); built++; if (tm == null || tm.roads == null) continue; var v = tm.roads.vertices; var tri = new List<(Vector3, Vector3, Vector3, int)>();
                    float x0 = g.Min(p => p.a.x) - 12f, x1 = g.Max(p => p.a.x) + 12f, z0 = g.Min(p => p.a.z) - 12f, z1 = g.Max(p => p.a.z) + 12f;
                    for (int s = 0; s < tm.roads.subMeshCount; s++) { var ix = tm.roads.GetTriangles(s); for (int i = 0; i + 2 < ix.Length; i += 3) { Vector3 a = v[ix[i]] + tm.origin, b = v[ix[i + 1]] + tm.origin, c = v[ix[i + 2]] + tm.origin; if (Mathf.Max(a.x, b.x, c.x) < x0 || Mathf.Min(a.x, b.x, c.x) > x1 || Mathf.Max(a.z, b.z, c.z) < z0 || Mathf.Min(a.z, b.z, c.z) > z1) continue; var n = Vector3.Cross(b - a, c - a); if (n.y > 0.7f * n.magnitude) tri.Add((a, b, c, (int)tm.roadSlots[s])); } }
                    foreach (var p in g)
                    {
                        string kind = null, what = ""; Vector3 at = 0.5f * (p.a + p.b);
                        for (int h = 0; h < 3; h++)
                        {
                            var q = Vector3.Lerp(p.a, p.b, h == 0 ? 0.5f : h == 1 ? 0.3f : 0.7f); if (Mathf.FloorToInt(q.x / T) != tx || Mathf.FloorToInt(q.z / T) != tz) continue; float top = float.MinValue, sec = float.MinValue; int st = -1, ss = -1;
                            foreach (var (A, B, C, sl) in tri)
                            {
                                float den = (B.z - C.z) * (A.x - C.x) + (C.x - B.x) * (A.z - C.z); if (Mathf.Abs(den) < 1e-6f) continue; float w0 = ((B.z - C.z) * (q.x - C.x) + (C.x - B.x) * (q.z - C.z)) / den, w1 = ((C.z - A.z) * (q.x - C.x) + (A.x - C.x) * (q.z - C.z)) / den; if (w0 < 0f || w1 < 0f || w0 + w1 > 1f) continue;
                                float y = w0 * A.y + w1 * B.y + (1f - w0 - w1) * C.y; if (y > q.y + 1.4f || y < q.y - 0.7f) continue; if (y > top) { sec = top; ss = st; top = y; st = sl; } else if (y > sec) { sec = y; ss = sl; }
                            }
                            if (h == 0 && top == float.MinValue) { kind = "HOLE"; break; }
                            if (top - sec < 0.012f) { kind = "TWICE"; what = $"{(CityMeshes.Slot)st}+{(CityMeshes.Slot)ss} {(top - sec) * 1000f:0}mm"; at = q; }
                        }
                        if (kind == null) continue; if (kind == "HOLE") holes++; else twice++;
                        res[(p.e, Mathf.RoundToInt(p.s), p.nb)] = (kind + (p.inRun ? "" : "*") + " " + (DeckPairs.Median)p.med, at.x, at.z, at.y, what);
                    }
                }
                var o = new StringBuilder("kind\tm\te\tnb\ts0\ts1\tx\tz\ty\twhat\tname\n"); int nh = 0, nt = 0;
                foreach (var g in res.GroupBy(k => (k.Key.e, k.Value.kind)))
                {
                    var S = g.OrderBy(k => k.Key.s).ToList(); int i0 = 0;
                    for (int i = 1; i <= S.Count; i++)
                        if (i == S.Count || S[i].Key.s > S[i - 1].Key.s + 2)
                        {
                            var m = S[(i0 + i - 1) / 2]; if (g.Key.kind[0] == 'H') nh++; else nt++;
                            o.Append(string.Format(inv, "{0}\t{1}\t{2}\t{3}\t{4}\t{5}\t{6:0.0}\t{7:0.0}\t{8:0.00}\t{9}\t{10}\n", g.Key.kind, S[i - 1].Key.s - S[i0].Key.s + 1, g.Key.e, m.Key.nb, S[i0].Key.s, S[i - 1].Key.s, m.Value.x, m.Value.z, m.Value.y, m.Value.what, map.edges[g.Key.e].name)); i0 = i;
                        }
                }
                File.WriteAllText(Path.Combine(dir, "deckholes_" + tag + ".tsv"), o.ToString()); Console.WriteLine($"[DH] {built} tiles; HOLE {nh} places {holes} m, TWICE {nt} places {twice} m");
            }
            catch (Exception ex) { Debug.LogError("[DH] FAILED " + ex); code = 1; }
            UnityEngine.Object.DestroyImmediate(go); if (Application.isBatchMode) UnityEditor.EditorApplication.Exit(code);
        }
        /// <summary>Of every raised median on a deck: is its concrete top what one sees at a quarter, half and three quarters of it, and do two
        /// pavements lie on each other there (within 3 cm)?</summary>
        public static void DeckIslandsSeen()
        {
            var inv = CultureInfo.InvariantCulture; int code = 0; string dir = FcEnv("PSX_BW_DIR"), tag = FcEnv("PSX_BW_TAG") ?? "x"; var go = new GameObject("dis");
            try
            {
                var map = CityMap.Get(); var world = go.AddComponent<CityWorld>(); world.EnsureRing(Vector3.zero, 0); world.DropAll(); var trims = world.NodeTrims; var noBld = new Dictionary<long, List<CityBuildings.B>>(); const float T = CityMeshes.TileSize;
                var tiles = new Dictionary<(int, int), List<(Vector3 a, Vector3 b, Vector3 c, bool con)>>(); var o = new StringBuilder("edge\tnb\tx\tz\tseen\tdouble\tof\tname\n"); int runs = 0, seenRuns = 0, dblRuns = 0;
                List<(Vector3, Vector3, Vector3, bool)> At(Vector2 P)
                {
                    var k = (Mathf.FloorToInt(P.x / T), Mathf.FloorToInt(P.y / T)); if (tiles.TryGetValue(k, out var l)) return l; l = new List<(Vector3, Vector3, Vector3, bool)>(); tiles[k] = l; var tm = CityMeshes.Build(map, trims, noBld, k.Item1, k.Item2); if (tm == null || tm.roads == null) return l; var v = tm.roads.vertices;
                    for (int s = 0; s < tm.roads.subMeshCount; s++) { bool con = tm.roadSlots[s] == CityMeshes.Slot.Concrete; var ix = tm.roads.GetTriangles(s); for (int i = 0; i + 2 < ix.Length; i += 3) { Vector3 a = v[ix[i]] + tm.origin, b = v[ix[i + 1]] + tm.origin, c = v[ix[i + 2]] + tm.origin; var n = Vector3.Cross(b - a, c - a); if (n.y > 0.7f * n.magnitude) l.Add((a, b, c, con)); } }
                    return l;
                }
                for (int ei = 0; ei < map.edges.Length; ei++)
                {
                    var l = trims.unions?[ei]; if (l == null) continue; var e = map.edges[ei];
                    foreach (var u in l)
                    {
                        if (!u.owner || u.median != DeckPairs.Median.Raised || !CityMeshes.UnionDrawsSolid(u)) continue; int seen = 0, dbl = 0, of = 0; Vector2 M = default;
                        for (int q = 1; q <= 3; q++)
                        {
                            float s = Mathf.Lerp(u.s0, u.s1, q * 0.25f); if (!e.ElevatedAt(s)) continue; of++; var p = e.PointAt(s); var r = map.edges[u.nb]; CityElevation.ProjectOn(r, p, out float t); var pr = r.PointAt(t); var tr = r.TangentAt(t);
                            CityMeshes.LaneExtents(map, trims, e, s, out float hL, out float hR); CityMeshes.LaneExtents(map, trims, r, t, out float oL, out float oR); float c = Vector2.Dot(p - pr, new Vector2(-tr.y, tr.x)), d = (p - pr).magnitude, a0 = u.side > 0 ? hR : hL, b0 = c > 0f ? oR : oL;
                            var P = Vector2.Lerp(p, pr, d > 0.1f ? Mathf.Clamp01((a0 + 0.5f * (d - a0 - b0)) / d) : 0.5f); M = P; float yD = e.YAt(s); float top = float.MinValue, second = float.MinValue; bool con = false;
                            foreach (var (A, B, C, k) in At(P))
                            {
                                float den = (B.z - C.z) * (A.x - C.x) + (C.x - B.x) * (A.z - C.z); if (Mathf.Abs(den) < 1e-6f) continue; float w0 = ((B.z - C.z) * (P.x - C.x) + (C.x - B.x) * (P.y - C.z)) / den, w1 = ((C.z - A.z) * (P.x - C.x) + (A.x - C.x) * (P.y - C.z)) / den; if (w0 < 0f || w1 < 0f || w0 + w1 > 1f) continue;
                                float y = w0 * A.y + w1 * B.y + (1f - w0 - w1) * C.y; if (Mathf.Abs(y - yD) > 1.5f) continue; if (y > top) { second = top; top = y; con = k; } else if (y > second) second = y;
                            }
                            if (con) seen++; if (top - second < 0.03f) dbl++;
                        }
                        if (of == 0) continue; runs++; if (seen > 0) seenRuns++; if (dbl > 0) dblRuns++; o.Append(string.Format(inv, "{0}\t{1}\t{2:0}\t{3:0}\t{4}\t{5}\t{6}\t{7}\n", ei, u.nb, M.x, M.y, seen, dbl, of, e.name));
                    }
                }
                File.WriteAllText(Path.Combine(dir, "deckseen_" + tag + ".tsv"), o.ToString()); Console.WriteLine($"[DS] {runs} raised medians on decks, concrete seen on {seenRuns}, two pavements on each other at {dblRuns}");
            }
            catch (Exception ex) { Debug.LogError("[DS] FAILED " + ex); code = 1; }
            UnityEngine.Object.DestroyImmediate(go); if (Application.isBatchMode) UnityEditor.EditorApplication.Exit(code);
        }
    }
}
