using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using PSXRacing.City;
using UnityEngine;

namespace PSXRacing.EditorTools
{
    /// <summary>(MEDIANS-145, the owner's report on PC145: "two trash cans and benches not level in the ground") THE WALK'S FURNITURE, COUNTED IN FINISHED TILES: every bench, bin, planter and statue, and the street
    /// lamps and street trees, each with the ground drawn under its feet. PSX_FU_TILES (folders with ; between, the first that has the tile), PSX_FU_DIR, PSX_FU_TAG, PSX_FU_ALL=1 (every tile of the folder;
    /// else those along the dressed streets) -> furniture_TAG.tsv and one line of counts.</summary>
    public static partial class CityRefSpots
    {
        sealed class FuItem
        {
            public string kind; public Vector3 foot; public float yaw, half; public Vector2[] feet; public Vector3 up = Vector3.up; public int tx, tz, edge = -1, idx; public bool left, oneway, split;
            public float lo = float.NaN, hi = float.NaN, mid = float.NaN, near = 99f; public string under = "", nearKind = "";
        }
        sealed class FuTile { public List<Vector3> v = new List<Vector3>(); public List<string> k = new List<string>(); public Dictionary<int, List<int>> at = new Dictionary<int, List<int>>(); public Vector3 o; }
        const float FuCell = 8f;

        public static void RunFurniture()
        {
            var inv = CultureInfo.InvariantCulture; int code = 0; string dir = FcEnv("PSX_FU_DIR") ?? "furn", tag = FcEnv("PSX_FU_TAG") ?? "x"; var dirs = (FcEnv("PSX_FU_TILES") ?? "").Split(';'); Directory.CreateDirectory(dir); var clock = System.Diagnostics.Stopwatch.StartNew(); float T = CityMeshes.TileSize;
            try
            {
                var map = CityMap.Get(); long Key(int x, int z) => ((long)x << 32) ^ (uint)z; var want = new SortedSet<(int, int)>();
                if (FcEnv("PSX_FU_ALL") == "1") { foreach (var d in dirs) foreach (var f in Directory.GetFiles(d, "t*.bin")) { var q = Path.GetFileNameWithoutExtension(f).Substring(1); int u = q.IndexOf('_', 1); if (u > 0 && int.TryParse(q.Substring(0, u), NumberStyles.Integer, inv, out int x) && int.TryParse(q.Substring(u + 1), NumberStyles.Integer, inv, out int z)) want.Add((x, z)); } }
                else foreach (var e in map.edges) if (CityMeshes.StreetDressOf(map, e) != CityMeshes.DressNone) for (float s = 0f; ; s += 20f) { var p = e.PointAt(Mathf.Min(s, e.length)); for (int i = -1; i <= 1; i++) for (int j = -1; j <= 1; j++) want.Add((Mathf.FloorToInt((p.x + i * 25f) / T), Mathf.FloorToInt((p.y + j * 25f) / T))); if (s >= e.length) break; }
                string Of(int x, int z) { foreach (var d in dirs) if (File.Exists(CityTileCache.PathOf(d, x, z))) return d; return null; }
                var items = new List<FuItem>(); int read = 0, bad = 0; string badWhy = null;
                foreach (var (x, z) in want)
                {
                    string d = Of(x, z); if (d == null) continue; var r = CityTileCache.Read(d, x, z, false); read++; if (r.error != null || r.tm == null) { bad++; badWhy = r.error; r.Release(); continue; } var o = r.tm.origin; int idx = 0;
                    foreach (var q in r.tm.props)
                    {
                        idx++; if (q.kind > CityPropKit.PlanterSquare && (q.kind < CityPropKit.StatueA || q.kind > CityPropKit.StatueA + 3)) continue; var it = new FuItem { kind = q.kind == CityPropKit.Bench ? "bench" : q.kind == CityPropKit.Bin ? "bin" : q.kind == CityPropKit.PlanterSquare ? "planter" : "statue", foot = q.pos + o, yaw = q.yaw, tx = x, tz = z, idx = idx - 1 };
                        var rot = CityPropKit.RotOf(q); it.up = rot * Vector3.up; float hx = q.kind == CityPropKit.Bench ? 0.75f : q.kind == CityPropKit.Bin ? 0.2f : q.kind == CityPropKit.PlanterSquare ? 0.5f : 0.9f, hz = q.kind == CityPropKit.Bench ? 0.2f : hx; it.half = hx; it.feet = new Vector2[4]; for (int k = 0; k < 4; k++) { var w = rot * new Vector3((k & 1) == 0 ? -hx : hx, 0f, (k & 2) == 0 ? -hz : hz); it.feet[k] = new Vector2(w.x, w.z); } items.Add(it);
                    }
                    foreach (var l in r.tm.lamps) items.Add(new FuItem { kind = l.kind == CityMeshes.LampTwin ? "lamp_twin" : l.kind == CityMeshes.LampAcorn ? "lamp_acorn" : l.kind == CityMeshes.LampDeck ? "lamp_deck" : l.kind == CityMeshes.LampWall ? "lamp_wall" : l.kind == CityMeshes.LampLot ? "lamp_lot" : "lamp_arm", foot = l.foot + o + (l.kind == CityMeshes.LampTwin || l.kind == CityMeshes.LampAcorn ? Vector3.zero : Vector3.up * CityMeshes.LampSinkM), tx = x, tz = z, half = 0.15f, feet = new[] { Vector2.zero } });
                    foreach (var q in r.tm.streetTrees) items.Add(new FuItem { kind = "tree", foot = q.foot + o, tx = x, tz = z, half = 0.4f, edge = q.edge, feet = new[] { Vector2.zero } });
                    r.Release();
                }
                Debug.Log($"[Furniture] {tag}: {read} tiles read ({bad} unreadable{(badWhy != null ? ": " + badWhy : "")}), {items.Count} things; {clock.Elapsed.TotalSeconds:0} s");
                // whose they are: the road whose drawn edge is nearest, and on which side of its travel
                var segs = new HashSet<int>();
                foreach (var it in items)
                {
                    var p = new Vector2(it.foot.x, it.foot.z); segs.Clear(); map.EdgeSegsInRect(p - Vector2.one * 30f, p + Vector2.one * 30f, segs); float best = 1e9f; int own = it.edge; float bs = 0f;
                    foreach (int pk in segs)
                    {
                        var e = map.edges[pk >> 12]; int si = pk & 0xFFF; if (e.tunnel || si + 1 >= e.pts.Length || (own >= 0 && e.index != own)) continue; bool furn = it.kind == "bench" || it.kind == "bin" || it.kind == "planter"; if (furn && CityMeshes.StreetDressOf(map, e) != CityMeshes.DressMain) continue;
                        Vector2 a = e.pts[si], d = e.pts[si + 1] - a; float l2 = d.sqrMagnitude; if (l2 < 1e-6f) continue; float t = Mathf.Clamp01(Vector2.Dot(p - a, d) / l2), s = e.s[si] + t * Mathf.Sqrt(l2); LineModel.Extents(e, s, out float em, out float ep); var c = a + d * t; var lf = new Vector2(-d.y, d.x).normalized; float lat = Vector2.Dot(p - c, lf), off = Vector2.Distance(p, c) - (lat >= 0f ? ep : em);
                        if (Mathf.Abs(off) < best) { best = Mathf.Abs(off); it.edge = e.index; it.left = lat >= 0f; bs = s; }
                    }
                    if (it.edge < 0) continue; var oe = map.edges[it.edge]; it.oneway = oe.oneway; if (!oe.oneway) continue;
                    // the other half: a one-way piece the other way round within 45 m on that side
                    var P = oe.PointAt(bs); var D = oe.TangentAt(bs); var L = new Vector2(-D.y, D.x); segs.Clear(); map.EdgeSegsInRect(P - Vector2.one * 45f, P + Vector2.one * 45f, segs);
                    foreach (int pk in segs) { var e = map.edges[pk >> 12]; int si = pk & 0xFFF; if (e.index == oe.index || !e.oneway || e.link || e.tunnel || si + 1 >= e.pts.Length || e.name != oe.name) continue; Vector2 a = e.pts[si], d = e.pts[si + 1] - a; if (d.sqrMagnitude < 1e-6f || Vector2.Dot(d.normalized, D) > -0.8f) continue; float den = Vector2.Dot(d, D); float t = Vector2.Dot(P - a, D) / den; if (t < -0.05f || t > 1.05f) continue; float lat = Vector2.Dot(a + d * t - P, L); if (lat > 2f && lat < 45f) { it.split = true; break; } }
                }
                // things in the same place
                var grid = new Dictionary<long, List<int>>(); long Cell(float x, float z) => Key(Mathf.FloorToInt(x / 2f), Mathf.FloorToInt(z / 2f)); for (int i = 0; i < items.Count; i++) { long k = Cell(items[i].foot.x, items[i].foot.z); if (!grid.TryGetValue(k, out var l)) grid[k] = l = new List<int>(); l.Add(i); }
                int pairs = 0, touch = 0; var pw = new StreamWriter(Path.Combine(dir, $"pairs_{tag}.tsv")) { NewLine = "\n" }; pw.WriteLine("m\ta\tb\tx\tz\ttile_a\ttile_b\tedge_a\tedge_b");
                for (int i = 0; i < items.Count; i++) { var a = items[i]; int cx = Mathf.FloorToInt(a.foot.x / 2f), cz = Mathf.FloorToInt(a.foot.z / 2f); for (int dx = -1; dx <= 1; dx++) for (int dz = -1; dz <= 1; dz++) if (grid.TryGetValue(Key(cx + dx, cz + dz), out var l)) foreach (int j in l) { if (j == i) continue; var b = items[j]; float g = Vector2.Distance(new Vector2(a.foot.x, a.foot.z), new Vector2(b.foot.x, b.foot.z)); if (g < a.near) { a.near = g; a.nearKind = b.kind; } if (j > i && g < 1.5f) { pairs++; if (g < a.half + b.half) touch++; pw.WriteLine(string.Format(inv, "{0:0.00}\t{1}\t{2}\t{3:0.0}\t{4:0.0}\t{5},{6}\t{7},{8}\t{9}\t{10}", g, a.kind, b.kind, a.foot.x, a.foot.z, a.tx, a.tz, b.tx, b.tz, a.edge, b.edge)); } } }
                pw.Close();
                // the ground under the feet: only for the walks' own things (lamps off the dressed streets stand on open land)
                var feetOf = items.Where(q => !(q.kind == "lamp_arm")).ToList(); var cache = new Dictionary<long, FuTile>(); int made = 0;
                FuTile At(int x, int z)
                {
                    long key = Key(x, z); if (cache.TryGetValue(key, out var ft)) return ft; if (cache.Count > 40) cache.Clear(); string d = Of(x, z); if (d == null) return cache[key] = null; var a = CityTileCache.Apply(CityTileCache.Read(d, x, z, false)); if (a == null) return cache[key] = null; made++; ft = new FuTile { o = a.origin };
                    void Add(Mesh m, string name, CityMeshes.Slot[] sl)
                    {
                        if (m == null) return; var vs = m.vertices; for (int s = 0; s < m.subMeshCount; s++) { string nm = sl != null && s < sl.Length ? name + ":" + (CityMeshes.RoadSlot((int)sl[s], out _, out _) ? "asphalt" : sl[s].ToString()) : name; var ix = m.GetTriangles(s);
                            for (int i = 0; i + 2 < ix.Length; i += 3) { Vector3 p = vs[ix[i]], q = vs[ix[i + 1]], r = vs[ix[i + 2]]; var n = Vector3.Cross(q - p, r - p); if (n.y <= 0.2f * n.magnitude) continue; int f = ft.k.Count; ft.k.Add(nm); ft.v.Add(p + ft.o); ft.v.Add(q + ft.o); ft.v.Add(r + ft.o);
                                int x0 = Mathf.FloorToInt(Mathf.Min(p.x, Mathf.Min(q.x, r.x)) / FuCell), x1 = Mathf.FloorToInt(Mathf.Max(p.x, Mathf.Max(q.x, r.x)) / FuCell), z0 = Mathf.FloorToInt(Mathf.Min(p.z, Mathf.Min(q.z, r.z)) / FuCell), z1 = Mathf.FloorToInt(Mathf.Max(p.z, Mathf.Max(q.z, r.z)) / FuCell); for (int gx = x0; gx <= x1; gx++) for (int gz = z0; gz <= z1; gz++) { int k = (gx + 512) * 4096 + gz + 512; if (!ft.at.TryGetValue(k, out var l)) ft.at[k] = l = new List<int>(); l.Add(f); } } }
                    }
                    Add(a.ground, "ground", a.groundSlots); Add(a.roads, "road", a.roadSlots); Add(a.kerbs, "curb", null); Add(a.banks, "bank", null); foreach (var m in new[] { a.ground, a.roads, a.barriers, a.kerbs, a.water, a.banks, a.buildings, a.buildingCollider, a.lampPosts }) if (m != null) UnityEngine.Object.DestroyImmediate(m); return cache[key] = ft;
                }
                float Under(float x, float z, float y, out string what)
                {
                    float top = float.NaN; what = "nothing"; int tx = Mathf.FloorToInt(x / T), tz = Mathf.FloorToInt(z / T); float fx = x - tx * T, fz = z - tz * T;
                    for (int i = fx < 12f ? -1 : 0; i <= (fx > T - 12f ? 1 : 0); i++) for (int j = fz < 12f ? -1 : 0; j <= (fz > T - 12f ? 1 : 0); j++)
                    {
                        var t = At(tx + i, tz + j); if (t == null || !t.at.TryGetValue((Mathf.FloorToInt((x - t.o.x) / FuCell) + 512) * 4096 + Mathf.FloorToInt((z - t.o.z) / FuCell) + 512, out var l)) continue;
                        foreach (int f in l) { Vector3 a = t.v[3 * f], b = t.v[3 * f + 1], c = t.v[3 * f + 2]; float d = (b.x - a.x) * (c.z - a.z) - (c.x - a.x) * (b.z - a.z); if (Mathf.Abs(d) < 1e-7f) continue; float u = ((x - a.x) * (c.z - a.z) - (c.x - a.x) * (z - a.z)) / d, w = ((b.x - a.x) * (z - a.z) - (x - a.x) * (b.z - a.z)) / d; if (u < -1e-4f || w < -1e-4f || u + w > 1.0001f) continue; float h = a.y + u * (b.y - a.y) + w * (c.y - a.y); if (Mathf.Abs(h - y) > 1.2f || (!float.IsNaN(top) && h <= top)) continue; top = h; what = t.k[f]; }
                    }
                    return top;
                }
                foreach (var it in feetOf.OrderBy(q => q.tx).ThenBy(q => q.tz))
                {
                    var set = new SortedSet<string>(); foreach (var f in it.feet) { float y = it.foot.y - (it.up.x * f.x + it.up.z * f.y) / it.up.y, g = Under(it.foot.x + f.x, it.foot.z + f.y, y, out string w); set.Add(w); if (float.IsNaN(g)) { it.lo = -9f; continue; } float dh = y - g; if (float.IsNaN(it.lo) || dh < it.lo) it.lo = dh; if (float.IsNaN(it.hi) || dh > it.hi) it.hi = dh; } it.under = string.Join("+", set);
                }
                using (var w = new StreamWriter(Path.Combine(dir, $"furniture_{tag}.tsv")))
                {
                    w.NewLine = "\n"; w.WriteLine("kind\tx\tz\ty\tyaw\ttile\tidx\tedge\tname\tside\toneway\ttwo_halves\tlow_m\thigh_m\tunder\tnear_m\tnear_kind"); foreach (var it in items) w.WriteLine(string.Format(inv, "{0}\t{1:0.00}\t{2:0.00}\t{3:0.000}\t{4:0.0}\t{5},{6}\t{7}\t{8}\t{9}\t{10}\t{11}\t{12}\t{13:0.000}\t{14:0.000}\t{15}\t{16:0.00}\t{17}", it.kind, it.foot.x, it.foot.z, it.foot.y, it.yaw, it.tx, it.tz, it.idx, it.edge, it.edge >= 0 ? map.edges[it.edge].name : "", it.left ? "left" : "right", it.oneway ? 1 : 0, it.split ? 1 : 0, it.lo, it.hi, it.under, it.near, it.nearKind));
                }
                foreach (var g in items.GroupBy(q => q.kind).OrderBy(q => q.Key)) { var l = g.ToList(); Debug.Log($"[Furniture] {tag}: {g.Key}: {l.Count}; left of a one-way road {l.Count(q => q.oneway && q.left)}, of them between two halves {l.Count(q => q.split && q.left)}; not on a walk {l.Count(q => q.under != "" && !OnWalk(q.under))}; a foot more than 3 cm off the ground {l.Count(q => q.lo < -0.03f || q.hi > 0.03f)}, more than 10 cm {l.Count(q => q.lo < -0.10f || q.hi > 0.10f)}"); }
                Debug.Log($"[Furniture] {tag}: {pairs} pairs closer than 1.5 m, {touch} of them standing in each other; {made} tiles laid out; {clock.Elapsed.TotalSeconds:0} s");
            }
            catch (Exception ex) { Debug.LogError("[Furniture] " + ex); code = 1; }
            UnityEditor.EditorApplication.Exit(code);
        }
        static bool OnWalk(string under) { foreach (var q in under.Split('+')) if (q != "ground:Sidewalk" && q != "ground:WalkPaver") return false; return true; }
    }
}
