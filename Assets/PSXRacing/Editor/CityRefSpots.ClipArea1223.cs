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
    /// <summary>
    /// (MEDIANS-1222) THE GROUND THE ROUNDING LOSES, over the whole city: every tile with a road built with PSX_CITY_CLIPAREA off, and, where the two sums of a
    /// piece's area disagree, built again with it on. The two tiles' upward faces are laid side by side on a 0.2 m raster wherever a triangle differs:
    ///   HOLE    nothing within 25 cm under the new face and nothing over it before: a hole today, closed
    ///   UNDER   the same where something lies more than a metre above it (a bank, a deck): nobody sees it
    ///   OFFROAD a piece of ground that lay on another surface and is cut away now
    ///   NEWHOLE a face of today's with nothing in its place: must be none
    ///   STEP / NEWSTEP the same where something lies deeper down (a cutting, a bank's foot)
    ///   NEWUNDER the same under a bank or a deck: ground that the bank has replaced
    ///   DOUBLE  two faces within 3 cm of each other that were not there before: must be none
    ///   ONROAD  a new face of something else over a lane that was free: must be none
    ///   SAME    the same surface, cut into other triangles.
    /// Out: clip_TAG[_pK].tsv, a row a place (cells within 1 m). PSX_MC_DIR, PSX_MC_TAG, PSX_MC_PART=k/n, PSX_MC_NEAR=x,z,r;x,z,r...
    /// </summary>
    public static partial class CityRefSpots
    {
        public static void RunClipAreaCensus()
        {
            var inv = CultureInfo.InvariantCulture; int code = 0; string dir = FcEnv("PSX_MC_DIR") ?? "Screenshots/City/medians", tag = FcEnv("PSX_MC_TAG") ?? "x"; Directory.CreateDirectory(dir);
            var go = new GameObject("~cliparea"); CityMeshes.ToolsGroundOnly = FcEnv("PSX_MC_LEAN") != "0"; bool was = CityMeshes.ClipAreaOn; McWhole = true;
            try
            {
                var map = CityMap.Get(); var world = go.AddComponent<CityWorld>(); world.EnsureRing(new Vector3(0f, 0f, 0f), 0); world.DropAll(); var trims = world.NodeTrims; var noBld = new Dictionary<long, List<CityBuildings.B>>();
                float T = CityMeshes.TileSize; string part = FcEnv("PSX_MC_PART"); int pk = 0, pn = 1; if (part != null) { var q = part.Split('/'); pk = int.Parse(q[0]); pn = int.Parse(q[1]); }
                var nears = new List<Vector3>(); if (FcEnv("PSX_MC_NEAR") != null) foreach (var w in FcEnv("PSX_MC_NEAR").Split(';')) { var q = w.Split(','); nears.Add(new Vector3(float.Parse(q[0], inv), float.Parse(q[1], inv), float.Parse(q[2], inv))); }
                var race = new HashSet<int>(); foreach (var r in map.routes) foreach (int e in r.edges) race.Add(e);
                if (FcEnv("PSX_MC_RACE") != null) foreach (var l in File.ReadAllLines(FcEnv("PSX_MC_RACE"))) if (int.TryParse(l, out int re)) race.Add(Math.Abs(re));   // (the stages, loops and checkpoint races of tools/city: routes.py)
                var tiles = new SortedSet<(int tz, int tx)>(); bool rail = FcEnv("PSX_MC_RAIL") == "1"; var trk = new HashSet<(int, int)>(); if (rail) { var seg = new List<(Vector2 a, Vector2 b)>(); CityRail.TracksNear(Vector2.one * -60000f, Vector2.one * 60000f, seg); foreach (var (a, b) in seg) { int m = Mathf.Max(1, Mathf.CeilToInt((b - a).magnitude / 4f)); for (int i = 0; i <= m; i++) { var q = Vector2.Lerp(a, b, (float)i / m); for (int dj = -2; dj <= 2; dj++) for (int di = -2; di <= 2; di++) trk.Add((Mathf.FloorToInt(q.x / 10f) + di, Mathf.FloorToInt(q.y / 10f) + dj)); } } Console.WriteLine($"[CA] {seg.Count} pieces of track"); } int chinks = 0; float chinkM2 = 0f; var chinkAt = new List<string>();   // (rail: only the tiles where a road runs within 20 m of a track)
                foreach (var e in map.edges)
                {
                    if (e.tunnel) continue;
                    for (float s = 0f; ; s += 16f)
                    {
                        var p = e.PointAt(Mathf.Min(s, e.length)); int tz = Mathf.FloorToInt(p.y / T), tx = Mathf.FloorToInt(p.x / T);
                        if (rail && !trk.Contains((Mathf.FloorToInt(p.x / 10f), Mathf.FloorToInt(p.y / 10f)))) { if (s >= e.length) break; continue; }
                        if (((tz / 3) % pn + pn) % pn == pk && (nears.Count == 0 || nears.Any(w => (p - new Vector2(w.x, w.y)).sqrMagnitude < w.z * w.z))) tiles.Add((tz, tx));
                        if (s >= e.length) break;
                    }
                }
                Console.WriteLine($"[CA] {tiles.Count} tiles");
                var cache = new Dictionary<long, McTile>(); var heard = new Dictionary<long, (int n, float m2)>(); object gate = new object(); int built = 0, again = 0; var clock = System.Diagnostics.Stopwatch.StartNew();
                McTile Make(int tx, int tz) { var tm = CityMeshes.Build(map, trims, noBld, tx, tz); built++; if (tm == null) return null; var t = McRead(tm); McDrop(tm); return t; }
                McTile At(float x, float z)
                {
                    int tx = Mathf.FloorToInt(x / T), tz = Mathf.FloorToInt(z / T); long key = ((long)tx << 32) ^ (uint)tz; if (cache.TryGetValue(key, out var t)) return t;
                    int n = 0; float m = 0f; CityMeshes.ClipAreaTrace = (p, a) => { if (a >= 0.01f) lock (gate) { n++; m += a; } }; CityMeshes.ClipAreaOn = false; t = Make(tx, tz); CityMeshes.ClipAreaTrace = null; heard[key] = (n, m); cache[key] = t; return t;
                }
                (int, int, int, int, int, int, int, int, int, int) Key(McTri q)
                {
                    // the triangle whatever its first corner: to the millimetre
                    int M(float v) => Mathf.RoundToInt(v * 1000f); var l = new[] { (M(q.a.x), M(q.a.y), M(q.a.z)), (M(q.b.x), M(q.b.y), M(q.b.z)), (M(q.c.x), M(q.c.y), M(q.c.z)) }; Array.Sort(l);
                    return (q.slot, l[0].Item1, l[0].Item2, l[0].Item3, l[1].Item1, l[1].Item2, l[1].Item3, l[2].Item1, l[2].Item2, l[2].Item3);
                }
                var o = new StringBuilder("kind\tx\tz\ty\tm2\tcls\tedge\ts\tpast\troute\tname\tslot\tbelow\tslotBelow\tabove\tslotAbove\n"); var sum = new Dictionary<string, (int n, float m2, int race, float raceM2)>(); int row = int.MinValue, lost = 0; float lostM2 = 0f; const float R = 0.2f;
                foreach (var (tz, tx) in tiles)
                {
                    if (tz != row) { row = tz; foreach (var k in cache.Keys.ToList()) if ((int)(uint)(k & 0xffffffff) < tz - 2) cache.Remove(k); Console.WriteLine($"[CA] row {tz}: {built} built, {again} differ, {clock.Elapsed.TotalSeconds:0} s"); }
                    long key = ((long)tx << 32) ^ (uint)tz; var A = At((tx + 0.5f) * T, (tz + 0.5f) * T);
                    var (hn, hm) = heard[key]; if (A == null || hn == 0) continue; lost += hn; lostM2 += hm; again++;
                    CityMeshes.RailInRoadTrace = (p, a) => { lock (gate) { chinks++; chinkM2 += a; if (a >= 0.02f) chinkAt.Add(string.Format(inv, "{0:0.0}:{1:0.0} {2:0.00}", p.x, p.z, a)); } }; CityMeshes.ClipAreaOn = true; var B = Make(tx, tz); CityMeshes.ClipAreaOn = false; CityMeshes.RailInRoadTrace = null; if (B == null) continue;
                    McTile AtB(float x, float z) => Mathf.FloorToInt(x / T) == tx && Mathf.FloorToInt(z / T) == tz ? B : At(x, z);
                    var ha = new Dictionary<(int, int, int, int, int, int, int, int, int, int), int>(); foreach (var q in A.tri) { var k = Key(q); ha.TryGetValue(k, out int c); ha[k] = c + 1; }
                    var onlyB = new List<McTri>(); foreach (var q in B.tri) { var k = Key(q); if (ha.TryGetValue(k, out int c) && c > 0) ha[k] = c - 1; else onlyB.Add(q); }
                    var onlyA = new List<McTri>(); foreach (var q in A.tri) { var k = Key(q); if (ha.TryGetValue(k, out int c) && c > 0) { ha[k] = c - 1; onlyA.Add(q); } }
                    var cells = new Dictionary<(string kind, int i, int j), (float y, short cls, int slot, float below, int slotBelow, float above, int slotAbove)>();
                    // what lies under and over a point with no ground of its own: is it open to the sky, and how deep does one look
                    void Look(Func<float, float, McTile> at, float X, float Z, float y, out float below, out int slotB, out float above, out int slotA)
                    {
                        below = -99f; above = 99f; slotB = slotA = -1; if (McTopAll(at, X, Z, y - 60f, y - 0.25f, out float yb, out var tb, out _)) { below = yb - y; slotB = tb.slot; } if (McTopAll(at, X, Z, y + 1f, y + 60f, out float ya, out var ta, out _)) { above = ya - y; slotA = ta.slot; }
                    }
                    void Raster(McTri q, bool isB)
                    {
                        float x0 = Mathf.Min(q.a.x, Mathf.Min(q.b.x, q.c.x)), x1 = Mathf.Max(q.a.x, Mathf.Max(q.b.x, q.c.x)), z0 = Mathf.Min(q.a.z, Mathf.Min(q.b.z, q.c.z)), z1 = Mathf.Max(q.a.z, Mathf.Max(q.b.z, q.c.z));
                        float d = (q.b.z - q.c.z) * (q.a.x - q.c.x) + (q.c.x - q.b.x) * (q.a.z - q.c.z); if (Mathf.Abs(d) < 1e-7f) return;
                        for (int j = Mathf.CeilToInt(z0 / R); j * R <= z1; j++) for (int i = Mathf.CeilToInt(x0 / R); i * R <= x1; i++)
                            {
                                float lx = i * R, lz = j * R, u = ((q.b.z - q.c.z) * (lx - q.c.x) + (q.c.x - q.b.x) * (lz - q.c.z)) / d, w = ((q.c.z - q.a.z) * (lx - q.c.x) + (q.a.x - q.c.x) * (lz - q.c.z)) / d; if (u < 0f || w < 0f || u + w > 1f) continue;
                                float y = u * q.a.y + w * q.b.y + (1f - u - w) * q.c.y, X = lx + A.o.x + 0.0003f, Z = lz + A.o.z + 0.0003f; string kind; float below = -99f, above = 99f; int sb = -1, sa = -1;
                                if (isB)
                                {
                                    if (!McTopAll(At, X, Z, y - 0.25f, y + 1f, out _, out _, out _)) { Look(At, X, Z, y, out below, out sb, out above, out sa); kind = above < 99f ? "UNDER" : below < -90f ? "HOLE" : "STEP"; }
                                    else
                                    {
                                        bool two = McTopAll(AtB, X, Z, y + 0.0015f, y + 0.03f, out _, out _, out _) || McTopAll(AtB, X, Z, y - 0.03f, y - 0.0015f, out _, out _, out _);
                                        if (two) two = !(McTopAll(At, X, Z, y + 0.0015f, y + 0.03f, out _, out _, out _) || McTopAll(At, X, Z, y - 0.03f, y - 0.0015f, out _, out _, out _));
                                        kind = two ? "DOUBLE" : "SAME"; if (q.cls != McAsphalt && McTopAll(At, X, Z, y - 0.25f, y + 1f, out float yr, out var tr, out _) && tr.cls == McAsphalt && y > yr + 0.001f) kind = "ONROAD";
                                    }
                                }
                                else if (!McTopAll(AtB, X, Z, y - 0.25f, y + 1f, out float yb, out var tb, out _)) { Look(AtB, X, Z, y, out below, out sb, out above, out sa); kind = above < 99f ? "NEWUNDER" : below < -90f ? "NEWHOLE" : "NEWSTEP"; }
                                else kind = tb.slot != q.slot && McTopAll(At, X, Z, y - 0.25f, y + 1f, out float ya, out var ta, out _) && ta.slot == q.slot && ya > yb + 0.001f ? "OFFROAD" : "SAME";
                                cells[(kind, i, j)] = (y, q.cls, q.slot, below, sb, above, sa);
                            }
                    }
                    foreach (var q in onlyB) Raster(q, true); foreach (var q in onlyA) Raster(q, false);
                    // places: cells of a kind within a metre
                    foreach (var g in cells.GroupBy(c => c.Key.kind))
                    {
                        var left = g.ToDictionary(c => (c.Key.i, c.Key.j), c => c.Value); if (g.Key == "SAME") { sum.TryGetValue("SAME", out var s0); sum["SAME"] = (s0.n + 1, s0.m2 + left.Count * R * R, s0.race, s0.raceM2); continue; }
                        while (left.Count > 0)
                        {
                            var first = left.First(); var st = new Stack<(int, int)>(); st.Push(first.Key); left.Remove(first.Key); var got = new List<(int i, int j)>();
                            while (st.Count > 0) { var (i, j) = st.Pop(); got.Add((i, j)); for (int dj = -5; dj <= 5; dj++) for (int di = -5; di <= 5; di++) if (left.Remove((i + di, j + dj))) st.Push((i + di, j + dj)); }
                            var mid = g.First(c => c.Key.i == got[got.Count / 2].i && c.Key.j == got[got.Count / 2].j).Value; string Sl(int k) => k < 0 ? "-" : k == 1000 ? "Rail" : k == 1001 ? "Water" : ((CityMeshes.Slot)k).ToString();
                            float cx = (float)got.Average(q => q.i) * R + A.o.x, cz = (float)got.Average(q => q.j) * R + A.o.z, m2 = got.Count * R * R; CaRoad(map, race, new Vector2(cx, cz), out int e, out float s, out float past, out bool onRace);
                            sum.TryGetValue(g.Key, out var s1); sum[g.Key] = (s1.n + 1, s1.m2 + m2, s1.race + (onRace ? 1 : 0), s1.raceM2 + (onRace ? m2 : 0f));
                            o.Append(string.Format(inv, "{0}\t{1:0.0}\t{2:0.0}\t{3:0.00}\t{4:0.00}\t{5}\t{6}\t{7:0.0}\t{8:0.0}\t{9}\t{10}\t{11}\t{12:0.00}\t{13}\t{14:0.0}\t{15}\n", g.Key, cx, cz, first.Value.y, m2, first.Value.cls, e, s, past, onRace ? 1 : 0, e >= 0 ? map.edges[e].name : "", Sl(mid.slot), mid.below, Sl(mid.slotBelow), mid.above, Sl(mid.slotAbove)));
                        }
                    }
                }
                string name = $"clip_{tag}{(part != null ? "_p" + pk : "")}"; File.WriteAllText(Path.Combine(dir, name + ".tsv"), o.ToString());
                string S = string.Format(inv, "{0} tiles, {1} of them differ; pieces of 0.01 m2 and more the old sum threw away while cutting: {2}, {3:0} m2 ({4:0} s)\n", tiles.Count, again, lost, lostM2, clock.Elapsed.TotalSeconds);
                foreach (var k in sum.OrderBy(k => k.Key)) S += string.Format(inv, "{0}: {1} places, {2:0.0} m2; on race routes {3}, {4:0.0} m2\n", k.Key, k.Value.n, k.Value.m2, k.Value.race, k.Value.raceM2);
                S += string.Format(inv, "chinks of bank earth under a road left out: {0}, {1:0.0} m2; of 0.02 m2 and more: {2}\n", chinks, chinkM2, string.Join(" | ", chinkAt.Take(60))); File.WriteAllText(Path.Combine(dir, name + ".txt"), S); Console.WriteLine("[CA] " + S); Debug.Log("[CA] " + S);
            }
            catch (Exception ex) { Debug.LogError("[CA] FAILED " + ex); code = 1; }
            CityMeshes.ClipAreaOn = was; CityMeshes.ClipAreaTrace = null; McWhole = false; UnityEngine.Object.DestroyImmediate(go); if (Application.isBatchMode) UnityEditor.EditorApplication.Exit(code);
        }

        static readonly HashSet<int> caScratch = new HashSet<int>();
        /// <summary>The road nearest to a plan point: how far past its edge the point lies (under nought: on it), and whether a race runs there within 40 m.</summary>
        static void CaRoad(CityMap map, HashSet<int> race, Vector2 p, out int edge, out float s, out float past, out bool onRace)
        {
            edge = -1; s = 0f; past = float.MaxValue; onRace = false; caScratch.Clear(); map.EdgeSegsInRect(p - Vector2.one * 40f, p + Vector2.one * 40f, caScratch); var seen = new HashSet<int>();
            foreach (int pk in caScratch)
            {
                int ei = pk >> 12; if (!seen.Add(ei)) continue; var e = map.edges[ei]; if (e.tunnel) continue; float best = float.MaxValue, bs = 0f;
                for (float t = 0f; t <= e.length; t += 2f) { float d = (e.PointAt(t) - p).sqrMagnitude; if (d < best) { best = d; bs = t; } }
                var q = e.PointAt(bs); var tg = e.TangentAt(bs); LineModel.Extents(e, bs, out float l, out float r); float side = tg.x * (p.y - q.y) - tg.y * (p.x - q.x); float pp = Mathf.Sqrt(best) - (side > 0f ? l : r);
                if (pp < past) { past = pp; edge = ei; s = bs; } if (pp < 25f && race.Contains(ei)) onRace = true;
            }
        }
    }
}
