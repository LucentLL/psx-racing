using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using PSXRacing.City;
using UnityEditor;
using UnityEngine;

namespace PSXRacing.EditorTools
{
    public static partial class CityRefSpots
    {
        /// <summary>
        /// (JUNCTION-1217) -executeMethod PSXRacing.EditorTools.CityRefSpots.RunJunction17. One editor job, phases in PSX_J17_PHASES:
        ///   line    what lies OVER the rails where a track crosses a tile line (the grass strip of slide 25): both tiles built, every drawn
        ///           sheet over the ballast within 2.5 m of the line named (PSX_J17_LINES = how many crossings at most, deep cuts first);
        ///   houses  the buildings a drawn track runs through;
        ///   frames  the eyes of PSX_J17_EYES = "id,eyeX,eyeZ,lookX,lookZ,up[,lookUp];..." (heights over the road or the track there).
        /// PSX_J17_DIR, PSX_J17_TAG name the output.
        /// </summary>
        public static void RunJunction17()
        {
            int code = 0; var inv = CultureInfo.InvariantCulture; var log = new StringBuilder();
            string dir = System.Environment.GetEnvironmentVariable("PSX_J17_DIR") ?? "j17", tag = System.Environment.GetEnvironmentVariable("PSX_J17_TAG") ?? "NEW";
            string phases = System.Environment.GetEnvironmentVariable("PSX_J17_PHASES") ?? "frames";
            Directory.CreateDirectory(dir);
            var go = new GameObject("~cityJ17");
            try
            {
                var map = CityMap.Get(); PSXRacingBuilder.EnsureCityTextures();
                var world = go.AddComponent<CityWorld>(); world.EnsureRing(Vector3.zero, 0); world.DropAll();
                var trims = world.NodeTrims; var bld = world.Buildings;
                CityRail.SolveAll(map, trims, bld);
                float T = CityMeshes.TileSize;
                var built = new Dictionary<(int, int), CityMeshes.TileMeshes>(); var railV = new Dictionary<(int, int), (Vector3[], int[])>();
                CityMeshes.TileMeshes TileOf(int tx, int tz)
                {
                    if (built.TryGetValue((tx, tz), out var tm)) return tm;
                    if (built.Count > 24) { foreach (var q in built.Values) if (q != null) { Object.DestroyImmediate(q.roads); if (q.ground != null) Object.DestroyImmediate(q.ground); } built.Clear(); railV.Clear(); }
                    return built[(tx, tz)] = CityMeshes.Build(map, trims, bld, tx, tz);
                }
                if (phases.Contains("line"))
                {
                    int most = int.TryParse(System.Environment.GetEnvironmentVariable("PSX_J17_LINES"), out int ml) ? ml : 60;
                    var at = new List<(float deep, CityRail.Way w, int i, Vector2 p, Vector2 d)>();
                    foreach (var w in CityRail.Ways)
                    {
                        if (!w.Drawn || w.tunnel || w.p == null || w.st == null || w.kind == CityRail.KTram) continue;
                        for (int i = 0; i < w.n; i++)
                        {
                            if (w.st[i] != CityRail.StDress || w.st[i + 1] != CityRail.StDress) continue;
                            Vector2 a = w.p[i], b = w.p[i + 1];
                            bool xx = Mathf.FloorToInt(a.x / T) != Mathf.FloorToInt(b.x / T), zz = Mathf.FloorToInt(a.y / T) != Mathf.FloorToInt(b.y / T);
                            if (!xx && !zz) continue;
                            float t = xx ? (T * Mathf.Max(Mathf.Floor(a.x / T), Mathf.Floor(b.x / T)) - a.x) / (b.x - a.x) : (T * Mathf.Max(Mathf.Floor(a.y / T), Mathf.Floor(b.y / T)) - a.y) / (b.y - a.y);
                            float deep = CityElevation.BaseY(a.x, a.y) - w.tor[i];
                            at.Add((deep, w, i, Vector2.Lerp(a, b, t), (b - a).normalized));
                        }
                    }
                    log.AppendLine($"RAIL AT THE TILE LINES: {at.Count} places, {at.Count(q => q.deep > 1f)} of them in a cut of 1 m or more");
                    int bad = 0, done = 0; var names = new Dictionary<string, int>();
                    // the owner's place first, then the deepest cuts, then an even sample of the rest
                    var his = new Vector2(-3530f, 7168f);
                    foreach (var q in at.OrderBy(q => (q.p - his).magnitude < 80f ? 0 : 1).ThenByDescending(q => q.deep).Take(most))
                    {
                        done++;
                        int ax = Mathf.FloorToInt((q.p.x - q.d.x * 1.2f) / T), az = Mathf.FloorToInt((q.p.y - q.d.y * 1.2f) / T), bx = Mathf.FloorToInt((q.p.x + q.d.x * 1.2f) / T), bz = Mathf.FloorToInt((q.p.y + q.d.y * 1.2f) / T);
                        var found = new Dictionary<string, (float lo, float hi, float y, int n)>();
                        foreach (var (tx, tz) in new[] { (ax, az), (bx, bz) })
                        {
                            var tm = TileOf(tx, tz); if (tm == null) continue;
                            void Sheet(Mesh m, CityMeshes.Slot[] slots, string nm)
                            {
                                if (m == null) return;
                                var v = m.vertices; var o = new Vector3(tx * T, 0f, tz * T);
                                for (int sm = 0; sm < m.subMeshCount; sm++)
                                {
                                    var tr = m.GetTriangles(sm); string key = $"tile {tx} {tz} {nm}:{(slots != null && sm < slots.Length ? slots[sm].ToString() : sm.ToString())}";
                                    for (int k = 0; k + 2 < tr.Length; k += 3)
                                    {
                                        Vector3 A = v[tr[k]] + tm.origin, B = v[tr[k + 1]] + tm.origin, C = v[tr[k + 2]] + tm.origin;
                                        if (Mathf.Min(A.x, Mathf.Min(B.x, C.x)) > q.p.x + 4f || Mathf.Max(A.x, Mathf.Max(B.x, C.x)) < q.p.x - 4f || Mathf.Min(A.z, Mathf.Min(B.z, C.z)) > q.p.y + 4f || Mathf.Max(A.z, Mathf.Max(B.z, C.z)) < q.p.y - 4f) continue;
                                        float den = (B.z - C.z) * (A.x - C.x) + (C.x - B.x) * (A.z - C.z); if (Mathf.Abs(den) < 1e-7f) continue;
                                        for (float s = -2.5f; s <= 2.501f; s += 0.1f)
                                            for (int l = -2; l <= 2; l++)
                                            {
                                                var p = q.p + q.d * s + new Vector2(-q.d.y, q.d.x) * (l * 0.45f);
                                                float w1 = ((B.z - C.z) * (p.x - C.x) + (C.x - B.x) * (p.y - C.z)) / den, w2 = ((C.z - A.z) * (p.x - C.x) + (A.x - C.x) * (p.y - C.z)) / den, w3 = 1f - w1 - w2;
                                                if (w1 < -1e-4f || w2 < -1e-4f || w3 < -1e-4f) continue;
                                                float y = w1 * A.y + w2 * B.y + w3 * C.y - q.w.tor[q.i];
                                                if (y < -0.10f || y > 3.5f) continue;
                                                string k2 = key;
                                                if (!found.TryGetValue(k2, out var f)) f = (s, s, y, 0);
                                                found[k2] = (Mathf.Min(f.lo, s), Mathf.Max(f.hi, s), Mathf.Max(f.y, y), f.n + 1);
                                            }
                                    }
                                }
                            }
                            Sheet(tm.roads, tm.roadSlots, "roads"); Sheet(tm.ground, tm.groundSlots, "ground"); Sheet(tm.kerbs, null, "kerbs");
                        }
                        // ... and where nothing of the track is drawn at all: 20 cm steps along each rail, the railhead within 8 cm of the line
                        int gone = 0; float g0 = 9f, g1 = -9f;
                        for (float s = -2.5f; s <= 2.501f; s += 0.2f)
                            for (int l = -1; l <= 1; l += 2)
                            {
                                bool seen = false; var p0 = q.p + q.d * s + new Vector2(-q.d.y, q.d.x) * (l * (CityRail.Gauge * 0.5f + CityRail.HeadW * 0.5f));
                                foreach (var (tx, tz) in new[] { (ax, az), (bx, bz) })
                                {
                                    var tm = TileOf(tx, tz); if (tm == null || tm.rail == null || seen) continue;
                                    var v = railV.TryGetValue((tx, tz), out var rv) ? rv : railV[(tx, tz)] = (tm.rail.vertices, tm.rail.triangles);
                                    var loc = new Vector2(p0.x - tm.origin.x, p0.y - tm.origin.z);
                                    for (int k = 0; k + 2 < v.Item2.Length && !seen; k += 3)
                                    {
                                        Vector3 A = v.Item1[v.Item2[k]], B = v.Item1[v.Item2[k + 1]], C = v.Item1[v.Item2[k + 2]];
                                        if (Mathf.Abs(A.x - loc.x) > 30f || Mathf.Abs(A.z - loc.y) > 30f || Mathf.Abs(A.y - q.w.tor[q.i]) > 0.6f) continue;
                                        for (float jx = -0.03f; jx <= 0.031f && !seen; jx += 0.03f)
                                        {
                                            var pl = loc + new Vector2(-q.d.y, q.d.x) * jx;
                                            float den = (B.z - C.z) * (A.x - C.x) + (C.x - B.x) * (A.z - C.z); if (Mathf.Abs(den) < 1e-7f) continue;
                                            float w1 = ((B.z - C.z) * (pl.x - C.x) + (C.x - B.x) * (pl.y - C.z)) / den, w2 = ((C.z - A.z) * (pl.x - C.x) + (A.x - C.x) * (pl.y - C.z)) / den, w3 = 1f - w1 - w2;
                                            if (w1 < -1e-3f || w2 < -1e-3f || w3 < -1e-3f) continue;
                                            if (Mathf.Abs(w1 * A.y + w2 * B.y + w3 * C.y - q.w.tor[q.i]) < 0.12f) seen = true;
                                        }
                                    }
                                }
                                if (!seen) { gone++; g0 = Mathf.Min(g0, s); g1 = Mathf.Max(g1, s); }
                            }
                        if (gone > 0) found["rail:MISSING"] = (g0, g1, 0f, gone);
                        if (found.Count == 0) continue;
                        bad++;
                        log.AppendLine(string.Format(inv, "  w{0} i{1} ({2:0.0}, {3:0.0}) cut {4:0.0} m:", q.w.id, q.i, q.p.x, q.p.y, q.deep));
                        foreach (var kv in found) { log.AppendLine(string.Format(inv, "      {0}: along {1:0.0} .. {2:0.0} m of the line, up to {3:+0.00;-0.00} m over the railhead, {4} probes", kv.Key, kv.Value.lo, kv.Value.hi, kv.Value.y, kv.Value.n)); string nn = kv.Key.Substring(kv.Key.LastIndexOf(' ') + 1); names.TryGetValue(nn, out int c0); names[nn] = c0 + 1; }
                    }
                    log.AppendLine($"  looked at {done}; something over the track at {bad}: " + string.Join(", ", names.Select(k => k.Key + " " + k.Value)));
                }
                if (phases.Contains("along"))
                {
                    // every 25 cm of each track within r of a point (PSX_J17_ALONG = "x,z,r"): which sheets stand over the bed's top, and where
                    // no ballast is drawn
                    var af = (System.Environment.GetEnvironmentVariable("PSX_J17_ALONG") ?? "").Split(','); var ac = new Vector2(float.Parse(af[0], inv), float.Parse(af[1], inv)); float ar = float.Parse(af[2], inv);
                    var tri = new List<(Vector3 a, Vector3 b, Vector3 c, string nm)>();
                    for (int tz = Mathf.FloorToInt((ac.y - ar) / T); tz <= Mathf.FloorToInt((ac.y + ar) / T); tz++)
                        for (int tx = Mathf.FloorToInt((ac.x - ar) / T); tx <= Mathf.FloorToInt((ac.x + ar) / T); tx++)
                        {
                            var tm = TileOf(tx, tz); if (tm == null) continue;
                            void Take(Mesh m, CityMeshes.Slot[] slots, string nm)
                            {
                                if (m == null) return; var v = m.vertices;
                                for (int sm = 0; sm < m.subMeshCount; sm++)
                                {
                                    var tr = m.GetTriangles(sm); string key = $"{tx} {tz} {nm}:{(slots != null && sm < slots.Length ? slots[sm].ToString() : sm.ToString())}";
                                    for (int k = 0; k + 2 < tr.Length; k += 3)
                                    {
                                        Vector3 A = v[tr[k]] + tm.origin, B = v[tr[k + 1]] + tm.origin, C = v[tr[k + 2]] + tm.origin;
                                        if (Mathf.Min(A.x, Mathf.Min(B.x, C.x)) > ac.x + ar || Mathf.Max(A.x, Mathf.Max(B.x, C.x)) < ac.x - ar || Mathf.Min(A.z, Mathf.Min(B.z, C.z)) > ac.y + ar || Mathf.Max(A.z, Mathf.Max(B.z, C.z)) < ac.y - ar) continue;
                                        tri.Add((A, B, C, key));
                                    }
                                }
                            }
                            Take(tm.roads, tm.roadSlots, "roads"); Take(tm.ground, tm.groundSlots, "ground"); Take(tm.kerbs, null, "kerbs"); Take(tm.rail, null, "rail"); Take(tm.barriers, null, "barriers");
                        }
                    foreach (var w in CityRail.Ways)
                    {
                        if (!w.Drawn || w.tunnel || w.p == null || w.st == null) continue;
                        for (int i = 0; i < w.n; i++)
                        {
                            if ((w.p[i] - ac).magnitude > ar) continue;
                            for (float t = 0f; t < 1f; t += 0.1f)
                            {
                                var c = Vector2.Lerp(w.p[i], w.p[i + 1], t); float tor = Mathf.Lerp(w.tor[i], w.tor[i + 1], t); var say = new SortedSet<string>(); bool stone = false;
                                foreach (float l in new[] { -0.9f, -0.35f, 0.35f, 0.9f })
                                {
                                    var p = c + w.nrm[i] * l;
                                    foreach (var (A, B, C, nm) in tri)
                                    {
                                        if (p.x < Mathf.Min(A.x, Mathf.Min(B.x, C.x)) || p.x > Mathf.Max(A.x, Mathf.Max(B.x, C.x)) || p.y < Mathf.Min(A.z, Mathf.Min(B.z, C.z)) || p.y > Mathf.Max(A.z, Mathf.Max(B.z, C.z))) continue;
                                        float den = (B.z - C.z) * (A.x - C.x) + (C.x - B.x) * (A.z - C.z); if (Mathf.Abs(den) < 1e-7f) continue;
                                        float w1 = ((B.z - C.z) * (p.x - C.x) + (C.x - B.x) * (p.y - C.z)) / den, w2 = ((C.z - A.z) * (p.x - C.x) + (A.x - C.x) * (p.y - C.z)) / den, w3 = 1f - w1 - w2;
                                        if (w1 < -1e-4f || w2 < -1e-4f || w3 < -1e-4f) continue;
                                        float y = w1 * A.y + w2 * B.y + w3 * C.y - tor;
                                        if (nm.Contains("rail:")) { if (Mathf.Abs(y + CityRail.TorOverBed) < 0.06f) stone = true; continue; }
                                        if (y > -CityRail.TorOverBed + 0.01f && y < 3.5f) say.Add(string.Format(inv, "{0} {1:+0.0;-0.0} [{2:0.0},{3:0.00},{4:0.0} {5:0.0},{6:0.00},{7:0.0} {8:0.0},{9:0.00},{10:0.0}]", nm, y, A.x, A.y, A.z, B.x, B.y, B.z, C.x, C.y, C.z));
                                    }
                                }
                                if (say.Count > 0 || !stone) log.AppendLine(string.Format(inv, "  w{0} i{1}+{2:0.0} st{3}/{4} ({5:0.0}, {6:0.0}) tor {7:0.00}{8}: {9}", w.id, i, t, w.st[i], w.st[i + 1], c.x, c.y, tor, stone ? "" : " NO BALLAST", string.Join(", ", say)));
                            }
                        }
                    }
                }
                if (phases.Contains("houses"))
                {
                    // the buildings on a drawn track: whose footprint the track's bed (1.9 m either side) cuts
                    var hit = new Dictionary<CityHouses.House, (string way, Vector2 at)>(); var foot = new HashSet<(int, int)>(); var footAt = new List<string>();
                    CityHouses.Bind(map, trims, bld); var hOf = new Dictionary<(int, int), List<CityHouses.House>>();
                    foreach (var w in CityRail.Ways)
                    {
                        if (!w.Drawn || w.tunnel || w.p == null) continue;
                        for (int i = 0; i <= w.n; i++) if (w.st[i] != CityRail.StNone) for (int l = -1; l <= 1; l++)
                        {
                            var p = w.p[i] + w.nrm[i] * (l * 1.9f);
                            var tk = (Mathf.FloorToInt(p.x / T), Mathf.FloorToInt(p.y / T));
                            if (!hOf.TryGetValue(tk, out var bl)) hOf[tk] = bl = new List<CityHouses.House>(CityHouses.HousesOf(map, trims, bld, tk.Item1, tk.Item2));
                            foreach (var b in bl) if (!hit.ContainsKey(b) && CityHouses.BoxDist(b, p) <= 0f) hit[b] = ($"w{w.id} i{i} st{w.st[i]}", p);
                            if (l == 0 && !map.FootprintClear(p, 1.9f) && foot.Add((Mathf.RoundToInt(p.x / 40f), Mathf.RoundToInt(p.y / 40f)))) footAt.Add(string.Format(inv, "  a real building: w{0} i{1} st{2} ({3:0}, {4:0})", w.id, i, w.st[i], p.x, p.y));
                        }
                    }
                    string[] kn = { "a block or shop (frontage or real)", "a real house (gabled)", "a real house (polygon)", "a frontage house", "a fill house", "the prefab house", "a trailer", "a filling station's lot" };
                    log.AppendLine($"BUILDINGS ON A TRACK: {hit.Count} (" + string.Join(", ", hit.Keys.GroupBy(h => h.kind).OrderBy(g => g.Key).Select(g => $"{(g.Key < kn.Length ? kn[g.Key] : g.Key.ToString())} {g.Count()}")) + $"); places a real footprint lies on a track: {foot.Count}");
                    foreach (var kv in hit.OrderBy(k => k.Key.kind).ThenBy(k => k.Value.at.x).Take(300)) log.AppendLine(string.Format(inv, "  kind {0} {1} at ({2:0.0}, {3:0.0})", kv.Key.kind, kv.Value.way, kv.Value.at.x, kv.Value.at.y));
                    foreach (var s in footAt.Take(200)) log.AppendLine(s);
                }
                if (phases.Contains("frames"))
                {
                    Noon();
                    foreach (var item in (System.Environment.GetEnvironmentVariable("PSX_J17_EYES") ?? "").Split(new[] { ';' }, System.StringSplitOptions.RemoveEmptyEntries))
                    {
                        var f = item.Split(','); var ep = new Vector2(float.Parse(f[1], inv), float.Parse(f[2], inv)); var lp = new Vector2(float.Parse(f[3], inv), float.Parse(f[4], inv));
                        float up = float.Parse(f[5], inv), lu = f.Length > 6 ? float.Parse(f[6], inv) : 0.3f;
                        float Gy(Vector2 q) => map.NearestRoadPoint(q, 12f, false, out int ei, out float s, out float dd) && dd < map.edges[ei].width * 0.5f + 0.5f ? map.edges[ei].YAt(s) : CityMeshes.SharedGroundAt(map, trims, bld, q.x, q.y);
                        var eye = new Vector3(ep.x, Gy(ep) + up, ep.y); var lk = new Vector3(lp.x, Gy(lp) + lu, lp.y);
                        world.EnsureRing(eye, 1);
                        ShootW(dir, f[0] + "_" + tag, eye, Quaternion.LookRotation(lk - eye), 0f, 1920, 1080);
                        world.DropAll();
                        log.AppendLine(string.Format(inv, "  frame {0}: eye ({1:0.0}, {2:0.00}, {3:0.0})", f[0], eye.x, eye.y, eye.z));
                    }
                }
                log.AppendLine("RAIL NET: " + string.Join(" | ", CityRail.NetLog));
                log.AppendLine("J17 OK");
            }
            catch (System.Exception ex) { log.AppendLine("J17 FAILED " + ex); Debug.LogException(ex); code = 1; }
            finally { Object.DestroyImmediate(go); }
            File.WriteAllText(Path.Combine(dir, "j17_" + tag + ".txt"), log.ToString());
            Debug.Log("[J17]\n" + log);
            if (Application.isBatchMode) EditorApplication.Exit(code);
        }
    }
}
