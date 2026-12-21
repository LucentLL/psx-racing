using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;
using PSXRacing.City;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// ROADS-1C: PAINT INVARIANCE. PSX_CITY_ONEPAVE is meant to change the plain asphalt only. This builds each tile of a
    /// box OLD (switch off) and NEW (on) and compares the PAINTED geometry itself, read from the built roads mesh: every
    /// driving-sheet triangle of a road profile's slot is clipped, in its UV space, to the paint rectangles of that slot's
    /// own texture (the census's texel classes: white, yellow), the painted pieces mapped back to the world and rasterised
    /// on a 1 cm lattice. Per tile: painted area OLD / NEW, cells painted on one side only, of those the ones with no cell
    /// of the other side within 1 cm, the largest distance of such a cell to the other side (searched to 1 m), the count
    /// of separate paint pieces (4 cm lattice, a proxy for line ends: two a piece) and the worst places.
    ///   -executeMethod PSXRacing.EditorTools.CityRefSpots.RunPaintInvariance
    ///   PSX_PI_BOX = "x0,z0,x1,z1" (game metres), PSX_PI_DIR (out). Out: pi.tsv (a row a tile), pi.txt (totals, worst places).
    /// </summary>
    public static partial class CityRefSpots
    {
        struct PiRect { public float u0, u1, v0, v1; public byte col; }
        static readonly Dictionary<int, List<PiRect>> piRects = new Dictionary<int, List<PiRect>>(); static long piGhostTris;

        static List<PiRect> PiRectsOf(int slot)
        {
            if (piRects.TryGetValue(slot, out var l)) return l;
            l = new List<PiRect>(); var t = FcTexOf(slot);
            if (t.w > 1)
            {
                // runs per column, then columns with the same runs merged
                var runs = new List<(int y0, int y1, byte c)>[t.w];
                for (int x = 0; x < t.w; x++)
                {
                    var r = new List<(int, int, byte)>();
                    for (int y = 0; y < t.h; y++)
                    {
                        byte c = t.cls[y * t.w + x]; if (c == 0) continue;
                        int y1 = y; while (y1 + 1 < t.h && t.cls[(y1 + 1) * t.w + x] == c) y1++;
                        r.Add((y, y1, c)); y = y1;
                    }
                    runs[x] = r;
                }
                for (int x = 0; x < t.w; x++)
                {
                    if (runs[x].Count == 0) continue;
                    int x1 = x; while (x1 + 1 < t.w && runs[x1 + 1].SequenceEqual(runs[x])) x1++;
                    foreach (var r in runs[x]) l.Add(new PiRect { u0 = (float)x / t.w, u1 = (float)(x1 + 1) / t.w, v0 = (float)r.y0 / t.h, v1 = (float)(r.y1 + 1) / t.h, col = r.c });
                    x = x1;
                }
            }
            piRects[slot] = l; return l;
        }

        static List<Vector2> PiClip(List<Vector2> poly, int axis, float k, bool keepBelow)
        {
            var o = new List<Vector2>(poly.Count + 2);
            for (int i = 0; i < poly.Count; i++)
            {
                var a = poly[i]; var b = poly[(i + 1) % poly.Count];
                float da = (axis == 0 ? a.x : a.y) - k, db = (axis == 0 ? b.x : b.y) - k; if (!keepBelow) { da = -da; db = -db; }
                if (da <= 0f) o.Add(a);
                if ((da < 0f && db > 0f) || (da > 0f && db < 0f)) o.Add(Vector2.Lerp(a, b, da / (da - db)));
            }
            return o;
        }

        /// <summary>The painted cells (1 cm, tile-local) of one built tile: key = x | z (cm), value = colour.</summary>
        static Dictionary<long, byte> PiPaint(CityMeshes.TileMeshes tm)
        {
            var cells = new Dictionary<long, byte>(1 << 20);
            if (tm.roads == null || tm.roadSlots == null) return cells;
            var v = tm.roads.vertices; var uv = tm.roads.uv; if (uv == null || uv.Length != v.Length) return cells;
            int subs = Mathf.Min(tm.roads.subMeshCount, tm.roadSlots.Length);
            var tri = new List<Vector2>(3);
            for (int sub = 0; sub < subs; sub++)
            {
                int slot = (int)tm.roadSlots[sub];
                if (!CityMeshes.RoadSlot(slot, out int prof, out _) || prof == CityMeshes.JunctionProfile) continue;
                var rects = PiRectsOf(slot); if (rects.Count == 0) continue;
                var tr = tm.roads.GetTriangles(sub);
                for (int i = 0; i + 2 < tr.Length; i += 3)
                {
                    Vector3 A = v[tr[i]], B = v[tr[i + 1]], C = v[tr[i + 2]];
                    var n = Vector3.Cross(B - A, C - A); if (n.y <= 0f || n.y * n.y < 0.25f * n.sqrMagnitude) continue;
                    Vector2 ua = uv[tr[i]], ub = uv[tr[i + 1]], uc = uv[tr[i + 2]];
                    float det = (ub.x - ua.x) * (uc.y - ua.y) - (uc.x - ua.x) * (ub.y - ua.y); if (Mathf.Abs(det) < 1e-12f) continue;
                    float umin = Mathf.Min(ua.x, Mathf.Min(ub.x, uc.x)), umax = Mathf.Max(ua.x, Mathf.Max(ub.x, uc.x));
                    float vmin = Mathf.Min(ua.y, Mathf.Min(ub.y, uc.y)), vmax = Mathf.Max(ua.y, Mathf.Max(ub.y, uc.y));
                    // A PAVEMENT STRIP (GapOf: its band reaches 0.75 texel into the paint on each side): the paint at its
                    // edges is the pale hairline beside a line (census class i), not a line. Its band less 0.75 texel a side
                    // holds no paint: not counted (both sides alike). A line's strip or a full quad keeps paint inside that.
                    {
                        var tx = FcTexOf(slot); float m = 0.76f / Mathf.Max(1, tx.w), s0 = umin + m, s1 = umax - m; bool inner = false;
                        if (s1 <= s0) { float um = 0.5f * (umin + umax); s0 = um - 1e-5f; s1 = um + 1e-5f; }   // a band under 1.5 texel: its middle
                        if (s1 > s0)
                            foreach (var r in rects)
                            {
                                for (int ku = Mathf.FloorToInt(s0 - r.u1); ku <= Mathf.CeilToInt(s1 - r.u0) && !inner; ku++)
                                    if (r.u1 + ku > s0 && r.u0 + ku < s1) inner = true;
                                if (inner) break;
                            }
                        if (!inner) { piGhostTris++; continue; }
                    }
                    foreach (var r in rects)
                    {
                        for (int ku = Mathf.FloorToInt(umin - r.u1) + 1; ku <= Mathf.CeilToInt(umax - r.u0) - 1 + 1; ku++)
                            for (int kv = Mathf.FloorToInt(vmin - r.v1) + 1; kv <= Mathf.CeilToInt(vmax - r.v0); kv++)
                            {
                                float u0 = r.u0 + ku, u1 = r.u1 + ku, v0 = r.v0 + kv, v1 = r.v1 + kv;
                                if (u1 <= umin || u0 >= umax || v1 <= vmin || v0 >= vmax) continue;
                                tri.Clear(); tri.Add(ua); tri.Add(ub); tri.Add(uc);
                                var p = PiClip(tri, 0, u0, false); if (p.Count < 3) continue;
                                p = PiClip(p, 0, u1, true); if (p.Count < 3) continue;
                                p = PiClip(p, 1, v0, false); if (p.Count < 3) continue;
                                p = PiClip(p, 1, v1, true); if (p.Count < 3) continue;
                                // back to the world (affine: the triangle's own barycentrics)
                                var w = new Vector2[p.Count];
                                for (int q = 0; q < p.Count; q++)
                                {
                                    float l1 = ((p[q].x - ua.x) * (uc.y - ua.y) - (uc.x - ua.x) * (p[q].y - ua.y)) / det;
                                    float l2 = ((ub.x - ua.x) * (p[q].y - ua.y) - (p[q].x - ua.x) * (ub.y - ua.y)) / det;
                                    var P = A + (B - A) * l1 + (C - A) * l2; w[q] = new Vector2(P.x, P.z);
                                }
                                PiFill(w, r.col, cells);
                            }
                    }
                }
            }
            return cells;
        }

        static void PiFill(Vector2[] poly, byte col, Dictionary<long, byte> cells)
        {
            const float c = 0.01f;
            float x0 = float.MaxValue, x1 = float.MinValue, z0 = float.MaxValue, z1 = float.MinValue;
            foreach (var p in poly) { x0 = Mathf.Min(x0, p.x); x1 = Mathf.Max(x1, p.x); z0 = Mathf.Min(z0, p.y); z1 = Mathf.Max(z1, p.y); }
            int i0 = Mathf.FloorToInt(x0 / c), i1 = Mathf.FloorToInt(x1 / c), j0 = Mathf.FloorToInt(z0 / c), j1 = Mathf.FloorToInt(z1 / c);
            var xs = new List<float>(8);
            for (int j = j0; j <= j1; j++)
            {
                float z = (j + 0.5f) * c; xs.Clear();
                for (int k = 0; k < poly.Length; k++)
                {
                    var a = poly[k]; var b = poly[(k + 1) % poly.Length];
                    if ((a.y <= z && b.y > z) || (b.y <= z && a.y > z)) xs.Add(a.x + (z - a.y) / (b.y - a.y) * (b.x - a.x));
                }
                xs.Sort();
                for (int k = 0; k + 1 < xs.Count; k += 2)
                {
                    int ia = Mathf.CeilToInt(xs[k] / c - 0.5f), ib = Mathf.FloorToInt(xs[k + 1] / c - 0.5f);
                    for (int i = ia; i <= ib; i++) cells[PiKey(i, j)] = col;
                }
            }
        }
        static long PiKey(int i, int j) => ((long)(i + (1 << 24)) << 32) | (uint)(j + (1 << 24));
        static int PiI(long k) => (int)(k >> 32) - (1 << 24);
        static int PiJ(long k) => (int)(k & 0xffffffff) - (1 << 24);

        static int PiPieces(Dictionary<long, byte> cells)
        {
            var coarse = new HashSet<long>(); foreach (var k in cells.Keys) coarse.Add(PiKey(Mathf.FloorToInt(PiI(k) / 4f), Mathf.FloorToInt(PiJ(k) / 4f)));
            var seen = new HashSet<long>(); int n = 0; var st = new Stack<long>();
            foreach (var k in coarse)
            {
                if (!seen.Add(k)) continue; n++; st.Push(k);
                while (st.Count > 0)
                {
                    var q = st.Pop(); int i = PiI(q), j = PiJ(q);
                    for (int dj = -1; dj <= 1; dj++) for (int di = -1; di <= 1; di++) { var nk = PiKey(i + di, j + dj); if (coarse.Contains(nk) && seen.Add(nk)) st.Push(nk); }
                }
            }
            return n;
        }

        public static void RunPaintInvariance()
        {
            int code = 0; var inv = CultureInfo.InvariantCulture; var log = new StringBuilder(); var tsv = new StringBuilder("tile\tox\toz\tarea_old_m2\tarea_new_m2\tonly_old_m2\tonly_new_m2\tfar_old_cells\tfar_new_cells\tmax_dist_m\tpieces_old\tpieces_new\n");
            string dir = FcEnv("PSX_PI_DIR") ?? "pi"; Directory.CreateDirectory(dir);
            var go = new GameObject("~cityPI"); bool was = CityMeshes.OnePaveOn;
            try
            {
                var map = CityMap.Get(); PSXRacingBuilder.EnsureCityTextures();
                var world = go.AddComponent<CityWorld>(); world.EnsureRing(Vector3.zero, 0); world.DropAll();
                var trims = world.NodeTrims; var noBld = new Dictionary<long, List<CityBuildings.B>>();
                var q = (FcEnv("PSX_PI_BOX") ?? "-3200,2500,-1700,4000").Split(','); float T = CityMeshes.TileSize;
                float bx0 = float.Parse(q[0], inv), bz0 = float.Parse(q[1], inv), bx1 = float.Parse(q[2], inv), bz1 = float.Parse(q[3], inv);
                double aO = 0, aN = 0, dO = 0, dN = 0; long fO = 0, fN = 0; int pO = 0, pN = 0, tiles = 0; float maxD = 0f;
                var worst = new List<(int n, Vector2 at, string side)>();
                for (int tz = Mathf.FloorToInt(bz0 / T); tz <= Mathf.FloorToInt(bz1 / T); tz++)
                    for (int tx = Mathf.FloorToInt(bx0 / T); tx <= Mathf.FloorToInt(bx1 / T); tx++)
                    {
                        Dictionary<long, byte> O = null, N = null; Vector3 org = default;
                        foreach (bool on in new[] { false, true })
                        {
                            CityMeshes.OnePaveOn = on; CityMeshes.OnePaveReset();
                            var tm = CityMeshes.Build(map, trims, noBld, tx, tz); if (tm == null) continue;
                            org = tm.origin; var cells = PiPaint(tm);
                            string spot = FcEnv("PSX_PI_SPOT");
                            if (spot != null && tm.roads != null)
                            {
                                // every profile-slot triangle within r of the spot: slot, corners (world), UVs
                                var s3 = spot.Split(','); float sx = float.Parse(s3[0], inv) - org.x, sz = float.Parse(s3[1], inv) - org.z, sr = float.Parse(s3[2], inv);
                                var v = tm.roads.vertices; var uvv = tm.roads.uv;
                                for (int sub = 0; sub < Mathf.Min(tm.roads.subMeshCount, tm.roadSlots.Length); sub++)
                                {
                                    int slot = (int)tm.roadSlots[sub]; if (!CityMeshes.RoadSlot(slot, out int prof, out _)) continue;
                                    var tr = tm.roads.GetTriangles(sub);
                                    for (int ti = 0; ti + 2 < tr.Length; ti += 3)
                                    {
                                        var cen = (v[tr[ti]] + v[tr[ti + 1]] + v[tr[ti + 2]]) / 3f;
                                        if ((new Vector2(cen.x - sx, cen.z - sz)).magnitude > sr) continue;
                                        log.Append(string.Format(inv, "{0}\tslot {1} prof {2}", on ? "NEW" : "OLD", slot, prof));
                                        for (int k = 0; k < 3; k++) { var p = v[tr[ti + k]]; var u = uvv[tr[ti + k]]; log.Append(string.Format(inv, "\t({0:0.000},{1:0.000}) uv({2:0.0000},{3:0.0000})", p.x + org.x, p.z + org.z, u.x, u.y)); }
                                        log.AppendLine();
                                    }
                                }
                            }
                            if (on) N = cells; else O = cells;
                            foreach (var f in typeof(CityMeshes.TileMeshes).GetFields()) if (f.FieldType == typeof(Mesh) && f.GetValue(tm) is Mesh m && m != null) UnityEngine.Object.DestroyImmediate(m);
                        }
                        if (O == null || N == null || (O.Count == 0 && N.Count == 0)) continue;
                        tiles++;
                        long onlyO = 0, onlyN = 0, farO = 0, farN = 0; float tMax = 0f;
                        var bins = new Dictionary<long, int>();
                        foreach (var pass in new[] { (O, N, "OLD only"), (N, O, "NEW only") })
                        {
                            var (A, B, name) = pass; int sampled = 0;
                            foreach (var kv in A)
                            {
                                if (B.TryGetValue(kv.Key, out byte bc) && bc == kv.Value) continue;
                                if (name == "OLD only") onlyO++; else onlyN++;
                                int i = PiI(kv.Key), j = PiJ(kv.Key); bool near = false;
                                for (int dj = -1; dj <= 1 && !near; dj++) for (int di = -1; di <= 1; di++) if (B.TryGetValue(PiKey(i + di, j + dj), out byte c2) && c2 == kv.Value) { near = true; break; }
                                if (near) continue;
                                if (name == "OLD only") farO++; else farN++;
                                long bk = ((long)Mathf.FloorToInt(i / 100f) << 32) ^ (uint)Mathf.FloorToInt(j / 100f) ^ (name == "NEW only" ? 1L << 62 : 0L);
                                bins[bk] = bins.TryGetValue(bk, out int bn) ? bn + 1 : 1;
                                if (sampled++ % 7 != 0) continue;   // the distance on a seventh of them
                                float d = 1.01f;
                                for (int r = 2; r <= 100 && d > 1f; r++)
                                {
                                    for (int t = -r; t <= r && d > 1f; t++)
                                        foreach (var (di, dj) in new[] { (t, -r), (t, r), (-r, t), (r, t) })
                                            if (B.TryGetValue(PiKey(i + di, j + dj), out byte c3) && c3 == kv.Value) { d = Mathf.Sqrt(di * di + dj * dj) * 0.01f; break; }
                                }
                                tMax = Mathf.Max(tMax, d);
                            }
                        }
                        foreach (var b in bins) if (b.Value >= 50) worst.Add((b.Value, new Vector2(org.x + ((int)((b.Key & ~(1L << 62)) >> 32) + 0.5f), org.z + ((int)(uint)(b.Key & 0xffffffff) + 0.5f)), (b.Key & (1L << 62)) != 0 ? "NEW only" : "OLD only"));
                        int po = PiPieces(O), pn = PiPieces(N);
                        aO += O.Count * 1e-4; aN += N.Count * 1e-4; dO += onlyO * 1e-4; dN += onlyN * 1e-4; fO += farO; fN += farN; pO += po; pN += pn; maxD = Mathf.Max(maxD, tMax);
                        tsv.Append(string.Format(inv, "{0}_{1}\t{2:0}\t{3:0}\t{4:0.000}\t{5:0.000}\t{6:0.0000}\t{7:0.0000}\t{8}\t{9}\t{10:0.00}\t{11}\t{12}\n", tx, tz, org.x, org.z, O.Count * 1e-4, N.Count * 1e-4, onlyO * 1e-4, onlyN * 1e-4, farO, farN, tMax, po, pn));
                        Debug.Log($"[PI] tile {tx}_{tz}: {O.Count} | {N.Count} cells, only {onlyO} | {onlyN}, far {farO} | {farN}, max {tMax:0.00} m, pieces {po} | {pn}");
                    }
                log.AppendLine(string.Format(inv, "PAINT INVARIANCE {0:yyyy-MM-dd HH:mm}: box {1}; {2} tiles with paint; 1 cm lattice", DateTime.Now, FcEnv("PSX_PI_BOX") ?? "default", tiles));
                log.AppendLine(string.Format(inv, "  painted area OLD {0:0.00} m2, NEW {1:0.00} m2 ({2:+0.00;-0.00} %)", aO, aN, aO > 0 ? (aN - aO) * 100 / aO : 0));
                log.AppendLine(string.Format(inv, "  painted on one side only: OLD-only {0:0.000} m2, NEW-only {1:0.000} m2; of it more than 1 cm from the other side's paint: {2} | {3} cells ({4:0.000} | {5:0.000} m2)", dO, dN, fO, fN, fO * 1e-4, fN * 1e-4));
                log.AppendLine(string.Format(inv, "  the largest distance of such a cell to the other side's paint (sampled, searched to 1 m; 1.01 = none within 1 m): {0:0.00} m", maxD));
                log.AppendLine(string.Format(inv, "  paint pieces (4 cm lattice; ends = about two a piece): OLD {0}, NEW {1}", pO, pN));
                log.AppendLine("  worst 1 m squares (cells more than 1 cm off):");
                foreach (var w in worst.OrderByDescending(w => w.n).Take(25)) log.AppendLine(string.Format(inv, "    {0,6} cells {1} at ({2:0.0}, {3:0.0})", w.n, w.side, w.at.x, w.at.y));
                log.AppendLine("PI OK");
            }
            catch (Exception ex) { log.AppendLine("PI FAILED " + ex); Debug.LogException(ex); code = 1; }
            finally { CityMeshes.OnePaveOn = was; CityMeshes.OnePaveReset(); UnityEngine.Object.DestroyImmediate(go); }
            File.WriteAllText(Path.Combine(dir, "pi.tsv"), tsv.ToString()); File.WriteAllText(Path.Combine(dir, "pi.txt"), log.ToString());
            Debug.Log("[PI]\n" + log);
            if (Application.isBatchMode) EditorApplication.Exit(code);
        }
    }
}
