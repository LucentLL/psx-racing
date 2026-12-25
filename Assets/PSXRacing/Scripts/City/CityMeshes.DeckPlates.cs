using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

namespace PSXRacing.City
{
    /// <summary>
    /// ONE DECK UNDER A SINGLE-POINT INTERCHANGE (PC143). Tyvola Road over I-77, Brookshire Boulevard
    /// over I-85 and Freedom Drive over I-85 each cross on ONE slab in life: the four corners between
    /// the street and the ramps are filled, one wall runs round the outside, and nothing stands on it.
    /// The city drew the ribbons and the junction's fan only. What lay between them was open: a notch at
    /// a corner (both roads' walls stand down over a gore whose slab ends short of the corner), a
    /// triangle between two ramps, a square between the carriageways at the joint - and round every one
    /// of them walls, in the middle of the crossing.
    ///
    /// Each plate is an outline drawn by hand over the game's own pavement, corner by corner against
    /// NC OneMap's photo. Inside it
    ///   FLOOR  whatever no ribbon and no fan covers is slab: metre cells, each corner at the drawn
    ///          pavement's height, between them the surface eased over the opening (Laplace), an inch
    ///          under the pavement where the two meet, the soffit under it;
    ///   WALLS  the plate is pavement for the concrete gate (ConPaveAt): a wall with pavement or plate on
    ///          both sides is not built; a wall with open air outside stays;
    ///   RIM    an outline side marked 1 carries a parapet of its own.
    /// The union strips and the gores that lie in it are the plate's floor too. On; PSX_CITY_DECKPLATE=0: as before.
    /// </summary>
    public static partial class CityMeshes
    {
        public static bool DeckPlateOn = System.Environment.GetEnvironmentVariable("PSX_CITY_DECKPLATE") != "0";

        /// <summary>name, level (m), "bare" = no floor of its own, only no wall in it; then x, z, 1 = a parapet from this corner to the next.</summary>
        const string DeckPlateTable = @"
= Tyvola Road over I-77 | 106.4
-6581.7 -2362.4 1; -6565.9 -2366.7 1; -6543.6 -2368.6 0; -6543.7 -2371.4 0; -6553.3 -2379.5 0; -6554.2 -2383.7 0
-6546.6 -2387.0 0; -6547.7 -2392.8 0; -6543.1 -2394.3 0; -6545.2 -2401.7 0; -6548.0 -2401.4 0; -6550.8 -2407.0 0
-6553.3 -2407.9 0; -6553.0 -2416.8 0; -6555.4 -2423.8 1; -6579.3 -2407.4 1; -6606.6 -2409.7 0; -6606.8 -2407.5 0
-6595.5 -2399.5 0; -6597.3 -2395.5 0; -6610.2 -2390.6 0; -6608.4 -2378.7 0; -6610.2 -2378.1 0; -6608.8 -2375.2 0
-6606.7 -2375.5 0; -6604.7 -2370.1 0; -6585.7 -2375.5 0; -6583.4 -2373.0 0; -6583.8 -2364.2 0
= Tyvola Road, the island east of it | 106.4 | bare
-6548.4 -2392.8 0; -6520.9 -2399.8 0; -6519.8 -2410.1 0; -6548.5 -2401.4 0
= Brookshire Boulevard over I-85 | 131.3
-5566.7 8641.5 0; -5566.5 8644.0 0; -5562.0 8650.0 0; -5559.9 8650.3 0; -5551.7 8642.0 0; -5538.8 8632.4 0
-5528.0 8620.8 0; -5512.4 8606.7 0; -5504.0 8600.1 0; -5508.0 8593.0 0; -5509.3 8591.7 0; -5511.4 8593.2 0
-5520.2 8598.3 0; -5528.0 8606.6 0; -5536.5 8613.8 0; -5550.3 8624.3 0; -5559.0 8634.0 0
= Brookshire Boulevard, the turn lanes west of it | 131.3 | bare
-5586.4 8667.7 0; -5581.2 8666.0 0; -5562.6 8650.3 0; -5566.5 8641.0 0; -5568.6 8642.8 0
= Brookshire Boulevard, the turn lanes east of it | 131.3 | bare
-5510.5 8593.8 0; -5507.1 8594.5 0; -5479.4 8571.4 0; -5482.4 8570.7 0
= Freedom Drive over I-85 | 140.5
-7178.3 7055.2 0; -7167.7 7064.1 0; -7156.8 7052.6 0; -7151.0 7053.5 0; -7132.9 7035.4 0; -7118.3 7022.3 0
-7116.0 7019.6 0; -7116.3 7017.4 0; -7113.2 7012.2 0; -7109.6 7004.8 0; -7109.5 7001.9 0; -7122.6 6990.9 0
-7145.9 7018.7 0; -7153.3 7025.5 0
";
        class DeckPlate
        {
            public string name; public float y; public bool bare; public Vector2[] p; public bool[] wall; public Vector2 mn, mx;
            public bool Has(Vector2 q)
            {
                if (q.x < mn.x || q.x > mx.x || q.y < mn.y || q.y > mx.y) return false;
                bool c = false;
                for (int i = 0, j = p.Length - 1; i < p.Length; j = i++)
                    if ((p[i].y > q.y) != (p[j].y > q.y) && q.x < (p[j].x - p[i].x) * (q.y - p[i].y) / (p[j].y - p[i].y) + p[i].x) c = !c;
                return c;
            }
        }
        static List<DeckPlate> deckPlates;
        static List<DeckPlate> DeckPlates()
        {
            if (deckPlates != null) return deckPlates;
            var list = new List<DeckPlate>(); string text = DeckPlateTable;
#if UNITY_EDITOR
            var file = System.Environment.GetEnvironmentVariable("PSX_DECKPLATE_FILE");   // (tools) outlines under work
            if (!string.IsNullOrEmpty(file)) text = System.IO.File.ReadAllText(file);
#endif
            var inv = CultureInfo.InvariantCulture; DeckPlate now = null; var ps = new List<Vector2>(); var ws = new List<bool>();
            void Close()
            {
                if (now == null || ps.Count < 3) return;
                now.p = ps.ToArray(); now.wall = ws.ToArray(); now.mn = now.mx = ps[0];
                foreach (var q in ps) { now.mn = Vector2.Min(now.mn, q); now.mx = Vector2.Max(now.mx, q); }
                float a = 0f; for (int i = 0, j = ps.Count - 1; i < ps.Count; j = i++) a += ps[j].x * ps[i].y - ps[i].x * ps[j].y;
                if (a < 0f)   // anticlockwise; a side's flag goes with the side
                {
                    System.Array.Reverse(now.p); int n = ps.Count; var w = new bool[n];
                    for (int i = 0; i < n; i++) w[i] = ws[((n - 2 - i) % n + n) % n];
                    now.wall = w;
                }
                list.Add(now);
            }
            foreach (var raw in text.Split('\n'))
            {
                var ln = raw.Trim(); if (ln.Length == 0 || ln[0] == '#') continue;
                if (ln[0] == '=') { Close(); ps.Clear(); ws.Clear(); var h = ln.Substring(1).Split('|'); now = new DeckPlate { name = h[0].Trim(), y = float.Parse(h[1], inv), bare = h.Length > 2 }; continue; }
                foreach (var pt in ln.Split(';'))
                {
                    var q = pt.Split(new[] { ' ', '\t' }, System.StringSplitOptions.RemoveEmptyEntries); if (q.Length < 2) continue;
                    ps.Add(new Vector2(float.Parse(q[0], inv), float.Parse(q[1], inv))); ws.Add(q.Length > 2 && q[2] == "1");
                }
            }
            Close();
            return deckPlates = list;
        }

        const float PlateLevelM = 2.5f, PlateDeepM = 0.04f, PlateLandM = 0.20f;
        /// <summary>Is the plan point on a plate, at its level?</summary>
        static DeckPlate PlateAt(Vector2 q, float y)
        {
            DeckPlate bare = null;
            foreach (var pl in DeckPlates()) if (Mathf.Abs(y - pl.y) < PlateLevelM && pl.Has(q)) { if (!pl.bare) return pl; bare = pl; }
            return bare;
        }
        /// <summary>(tools) Is the plan point on a plate?</summary>
        public static bool OnDeckPlate(Vector2 q, float y) => DeckPlateOn && PlateAt(q, y) != null;
        /// <summary>Does the plate floor this piece (its corners in world space: every one on the plate)?</summary>
        static bool PlateFloors(Vector3 a, Vector3 b, Vector3 c, Vector3 d)
        {
            if (!DeckPlateOn) return false;
            var pl = PlateAt(new Vector2(0.25f * (a.x + b.x + c.x + d.x), 0.25f * (a.z + b.z + c.z + d.z)), 0.25f * (a.y + b.y + c.y + d.y));
            return pl != null && !pl.bare && pl.Has(new Vector2(a.x, a.z)) && pl.Has(new Vector2(b.x, b.z)) && pl.Has(new Vector2(c.x, c.z)) && pl.Has(new Vector2(d.x, d.z));
        }

        /// <summary>The paint on the plate: past the joint (PlatePaintM from the outline) no edge line and no yellow line runs across the crossing, in the photos
        /// the white dashes only; a line beside the outline's own parapet stays.</summary>
        const float PlatePaintM = 2.5f;
        static void PlateLines(in Section c, LineModel.Layout lay, List<LineModel.LineAt> into)
        {
            for (int i = into.Count - 1; i >= 0; i--)
            {
                if (lay.kind[into[i].k] == LineModel.KWhiteDash) continue; var q = c.P + c.right * into[i].lat; float y = 0.5f * (c.L.y + c.R.y);
                foreach (var pl in DeckPlates())
                {
                    if (Mathf.Abs(y - pl.y) >= PlateLevelM || !pl.Has(q)) continue;
                    if (PlateEdgeM(pl, q) > PlatePaintM) { into.RemoveAt(i); break; }
                }
            }
        }

        static float plateFloorM2, plateWallM;
        /// <summary>The plates' floors and rims in this tile (a cell belongs to the tile its centre is in, a rim piece to the one its middle is in).</summary>
        static void BuildDeckPlates(CityMap map, Trims trims, TileMeshes tm, Vector2 min, Vector2 max)
        {
            if (!DeckPlateOn) return;
            foreach (var pl in DeckPlates())
                if (!pl.bare && pl.mx.x >= min.x - 2f && pl.mn.x <= max.x + 2f && pl.mx.y >= min.y - 2f && pl.mn.y <= max.y + 2f) BuildDeckPlate(map, trims, tm, min, max, pl);
        }

        static void BuildDeckPlate(CityMap map, Trims trims, TileMeshes tm, Vector2 min, Vector2 max, DeckPlate pl)
        {
            conMap = map; conTrims = trims;
            ConGather(pl.mn, pl.mx);
            bool Pave(Vector2 q, out float y) => PlatePave(q, pl.y, out y);
            // the lattice: metre points over the plate and two round it
            int x0 = Mathf.FloorToInt(pl.mn.x) - 2, z0 = Mathf.FloorToInt(pl.mn.y) - 2, nx = Mathf.CeilToInt(pl.mx.x) + 3 - x0, nz = Mathf.CeilToInt(pl.mx.y) + 3 - z0;
            var h = new float[nx * nz]; var st = new byte[nx * nz];   // 1 on pavement, 2 plate without any
            var inside = new bool[nx * nz];
            for (int j = 0; j < nz; j++) for (int i = 0; i < nx; i++) inside[j * nx + i] = pl.Has(new Vector2(x0 + i, z0 + j));
            float sum = 0f; int cnt = 0;
            for (int j = 0; j < nz; j++)
                for (int i = 0; i < nx; i++)
                {
                    bool near = false;
                    for (int dj = -1; dj <= 1 && !near; dj++) for (int di = -1; di <= 1 && !near; di++) { int a = i + di, b = j + dj; if (a >= 0 && b >= 0 && a < nx && b < nz && inside[b * nx + a]) near = true; }
                    if (!near) continue;
                    int k = j * nx + i;
                    if (Pave(new Vector2(x0 + i, z0 + j), out float y)) { h[k] = y; st[k] = 1; sum += y; cnt++; } else st[k] = 2;
                }
            if (cnt == 0) return;
            // the open points: first the nearest pavement's height, then eased (Laplace, over-relaxed)
            var open = new List<int>(); for (int k = 0; k < st.Length; k++) if (st[k] == 2) { open.Add(k); h[k] = float.NaN; }
            for (int pass = 0, left = open.Count; left > 0 && pass < 80; pass++)
            {
                var set = new List<(int k, float y)>();
                foreach (int k in open)
                {
                    if (!float.IsNaN(h[k])) continue;
                    float s = 0f; int n = 0; int i = k % nx, j = k / nx;
                    for (int dj = -1; dj <= 1; dj++) for (int di = -1; di <= 1; di++) { int a = i + di, b = j + dj; if (a < 0 || b < 0 || a >= nx || b >= nz) continue; int o = b * nx + a; if (st[o] != 0 && !float.IsNaN(h[o])) { s += h[o]; n++; } }
                    if (n > 0) set.Add((k, s / n));
                }
                if (set.Count == 0) break;
                foreach (var (k, y) in set) h[k] = y; left -= set.Count;
            }
            foreach (int k in open) if (float.IsNaN(h[k])) h[k] = sum / cnt;
            for (int it = 0; it < 300; it++)
            {
                float worst = 0f;
                foreach (int k in open)
                {
                    float s = 0f; int n = 0; int i = k % nx, j = k / nx;
                    if (i > 0 && st[k - 1] != 0) { s += h[k - 1]; n++; }
                    if (i < nx - 1 && st[k + 1] != 0) { s += h[k + 1]; n++; }
                    if (j > 0 && st[k - nx] != 0) { s += h[k - nx]; n++; }
                    if (j < nz - 1 && st[k + nx] != 0) { s += h[k + nx]; n++; }
                    if (n == 0) continue;
                    float d = 1.6f * (s / n - h[k]); h[k] += d; worst = Mathf.Max(worst, Mathf.Abs(d));
                }
                if (worst < 2e-4f) break;
            }
            if (DeckLevelOn) PlateLevel(pl, h, st, nx, nz, x0, z0, tm.origin);   // one level first, then the floor under it
            float At(Vector2 q)
            {
                float fx = Mathf.Clamp(q.x - x0, 0f, nx - 1.001f), fz = Mathf.Clamp(q.y - z0, 0f, nz - 1.001f); int i = (int)fx, j = (int)fz; fx -= i; fz -= j; int k = j * nx + i;
                float w00 = (1f - fx) * (1f - fz), w10 = fx * (1f - fz), w01 = (1f - fx) * fz, w11 = fx * fz, s = 0f, w = 0f;
                void Add(int o, float g) { if (st[o] != 0) { s += g * h[o]; w += g; } }
                Add(k, w00); Add(k + 1, w10); Add(k + nx, w01); Add(k + nx + 1, w11);
                return w > 1e-4f ? s / w : pl.y;
            }
            // the outline in triangles, for the cells it crosses
            var tris = PlateEars(pl.p);
            // the slab the junction's own fan wears here (one concrete, one world-planar texture)
            var sf = Surface.ConcreteOld;
            foreach (int nf in conFans) if (pl.Has(fanPolys[nf].centre)) { var fs = FanSurface(map, trims, nf); if (fs == Surface.ConcreteNew || fs == Surface.ConcreteOld) { sf = fs; break; } }
            var bk = buckets[(int)SlotOf(JunctionProfile, sf)]; var con = buckets[(int)Slot.Concrete];
            var o3 = tm.origin; var poly = new List<Vector3>(8); var tmp = new List<Vector3>(8); var low = Vector3.down * RoadsideRules.EdgeDropM; var dk = Vector3.down * CityElevation.DeckThick;
            void Lay(List<Vector3> q)
            {
                int n = 0; for (int i = 0; i < q.Count; i++) { var a = q[i]; var b = q[(i + 1) % q.Count]; if (Mathf.Abs(a.x - b.x) + Mathf.Abs(a.z - b.z) > 1e-4f) q[n++] = a; }
                if (n < 3) return; q.RemoveRange(n, q.Count - n);
                for (int i = 0; i < n; i++) { var g = new Vector2(q[i].x, q[i].z); q[i] = new Vector3(q[i].x, At(g) - Low(g), q[i].z) - o3; }
                if (PolyArea(q) < 1e-4f) return; plateFloorM2 += PolyArea(q);
                int v0 = bk.v.Count, c0 = con.v.Count;
                foreach (var p in q) { bk.v.Add(p + low); bk.uv.Add(new Vector2((p.x + o3.x) / 12f, (p.z + o3.z) / 12f)); con.v.Add(p + dk); con.uv.Add(new Vector2((p.x + o3.x) * 0.25f, (p.z + o3.z) * 0.25f)); }
                for (int k = 1; k + 1 < n; k++) { bk.t.Add(v0); bk.t.Add(v0 + k + 1); bk.t.Add(v0 + k); con.t.Add(c0); con.t.Add(c0 + k); con.t.Add(c0 + k + 1); }
            }
            // which cells have a bare spot (their corners and a third-metre lattice between them). The floor lies under the whole plate, an inch
            // under the pavement in those cells and round them, PlateDeepM where pavement covers it all: a sliver no sample saw, or a wedge a
            // road's outline has and its ribbon does not, shows slab and not the freeway
            var bareC = new bool[nx * nz]; var rimC = new bool[nx * nz]; var deep = new float[nx * nz];
            for (int j = 0; j + 1 < nz; j++)
                for (int i = 0; i + 1 < nx; i++)
                {
                    int k = j * nx + i; bool rim = rimC[k] = PlateRimIn(pl, x0 + i + 0.5f, z0 + j + 0.5f);
                    if (!rim && !inside[k]) continue;
                    for (int b = 0; b <= 3 && !bareC[k]; b++) for (int a = 0; a <= 3 && !bareC[k]; a++)
                    {
                        if ((a == 0 || a == 3) && (b == 0 || b == 3) && st[k + (a == 3 ? 1 : 0) + (b == 3 ? nx : 0)] == 1) continue;
                        var q = new Vector2(x0 + i + a / 3f, z0 + j + b / 3f);
                        if ((!rim || pl.Has(q)) && !Pave(q, out _)) bareC[k] = true;
                    }
                }
            for (int j = 0; j < nz; j++)
                for (int i = 0; i < nx; i++)
                {
                    bool bare = false;   // a point: any bare cell within one of it
                    for (int b = -2; b <= 1 && !bare; b++) for (int a = -2; a <= 1 && !bare; a++) if (i + a >= 0 && j + b >= 0 && i + a < nx && j + b < nz && bareC[(j + b) * nx + i + a]) bare = true;
                    deep[j * nx + i] = bare ? 0f : PlateDeepM;
                }
            float Low(Vector2 q)
            {
                float fx = Mathf.Clamp(q.x - x0, 0f, nx - 1.001f), fz = Mathf.Clamp(q.y - z0, 0f, nz - 1.001f); int i = (int)fx, j = (int)fz; fx -= i; fz -= j; int k = j * nx + i;
                return (deep[k] * (1f - fx) + deep[k + 1] * fx) * (1f - fz) + (deep[k + nx] * (1f - fx) + deep[k + nx + 1] * fx) * fz;
            }
            // the land under it: a bank that rises over the slab (the fill between two approaches) is taken down under it
            var gr = buckets[(int)Slot.Ground];
            for (int v = 0; v < gr.v.Count; v++)
            {
                var p = gr.v[v]; var q = new Vector2(p.x + o3.x, p.z + o3.z); if (!pl.Has(q)) continue;
                float yp = At(q) - o3.y; if (p.y > yp - PlateLandM && p.y < yp + 1.5f) { p.y = yp - PlateLandM; gr.v[v] = p; }
            }
            for (int j = 0; j + 1 < nz; j++)
                for (int i = 0; i + 1 < nx; i++)
                {
                    float cx = x0 + i + 0.5f, cz = z0 + j + 0.5f;
                    if (cx < min.x || cx >= max.x || cz < min.y || cz >= max.y) continue;
                    int k = j * nx + i; bool whole = !rimC[k]; if (whole && !inside[k]) continue;
                    float ax = x0 + i, az = z0 + j;
                    if (whole)
                    {
                        poly.Clear(); poly.Add(new Vector3(ax, 0f, az)); poly.Add(new Vector3(ax + 1f, 0f, az)); poly.Add(new Vector3(ax + 1f, 0f, az + 1f)); poly.Add(new Vector3(ax, 0f, az + 1f));
                        Lay(poly); continue;
                    }
                    for (int t = 0; t + 2 < tris.Count; t += 3)
                    {
                        poly.Clear(); for (int c = 0; c < 3; c++) { var q = pl.p[tris[t + c]]; poly.Add(new Vector3(q.x, 0f, q.y)); }
                        ClipHalfPlane(poly, new Vector2(ax, az), new Vector2(ax + 1f, az), true, tmp); ClipHalfPlane(tmp, new Vector2(ax + 1f, az), new Vector2(ax + 1f, az + 1f), true, poly);
                        ClipHalfPlane(poly, new Vector2(ax + 1f, az + 1f), new Vector2(ax, az + 1f), true, tmp); ClipHalfPlane(tmp, new Vector2(ax, az + 1f), new Vector2(ax, az), true, poly);
                        if (poly.Count >= 3) Lay(poly);
                    }
                }
            // the rim
            int N = pl.p.Length;
            Vector2 Nrm(int i) { var d = pl.p[(i + 1) % N] - pl.p[i]; d.Normalize(); return new Vector2(-d.y, d.x); }   // to the left of an anticlockwise side: inward
            for (int i = 0; i < N; i++)
            {
                if (!pl.wall[i]) continue;
                Vector2 a = pl.p[i], b = pl.p[(i + 1) % N]; var n = Nrm(i); int pv = (i + N - 1) % N, nx2 = (i + 1) % N;
                Vector2 ia = pl.wall[pv] ? (n + Nrm(pv)).normalized : n, ib = pl.wall[nx2] ? (n + Nrm(nx2)).normalized : n;
                float len = Vector2.Distance(a, b); int parts = Mathf.Max(1, Mathf.CeilToInt(len / 4f)); float v = 0f;
                for (int q = 0; q < parts; q++)
                {
                    float t0 = (float)q / parts, t1 = (float)(q + 1) / parts; Vector2 p0 = Vector2.Lerp(a, b, t0), p1 = Vector2.Lerp(a, b, t1), m = 0.5f * (p0 + p1);
                    float v1 = v + len / parts / RoadVTile;
                    if (m.x >= min.x && m.x < max.x && m.y >= min.y && m.y < max.y)
                    {
                        ConCtx("plate-rim", -1, 0, -1, true); conHold = true;
                        EmitRail(new Vector3(p0.x, At(p0), p0.y) - o3, new Vector3(p1.x, At(p1), p1.y) - o3, q == 0 ? ia : n, q == parts - 1 ? ib : n, CityElevation.DeckThick,
                                 q == 0 && !pl.wall[pv], q == parts - 1 && !pl.wall[nx2], v, v1);
                        conHold = false; plateWallM += len / parts;
                    }
                    v = v1;
                }
            }
        }

        // ---------------------------------------------------------------- one level
        /// <summary>The ribbons and fans that cross on a plate were drawn each at its own height: where two overlap the upper one ended in a step up to a
        /// hand high in the middle of the crossing. In life it is one slab. Past the outline (PlateLevelInM, blended over PlateLevelRampM) every pavement
        /// there comes to the eased height of the whole, a tenth of its own difference kept, so that the order of two sheets stays and the step goes; paint
        /// keeps its height over its road. PSX_CITY_DECKLEVEL=0: as before.</summary>
        public static bool DeckLevelOn = System.Environment.GetEnvironmentVariable("PSX_CITY_DECKLEVEL") == "1";
        const float PlateKeep = 0.1f, PlateLevelInM = 1f, PlateLevelRampM = 3f;
        static float PlateEdgeM(DeckPlate pl, Vector2 q)
        {
            float d = float.MaxValue;
            for (int a = 0, b = pl.p.Length - 1; a < pl.p.Length; b = a++) { var v = pl.p[a] - pl.p[b]; float t = Mathf.Clamp01(Vector2.Dot(q - pl.p[b], v) / Mathf.Max(1e-6f, v.sqrMagnitude)); d = Mathf.Min(d, (pl.p[b] + v * t - q).magnitude); }
            return d;
        }
        static void PlateLevel(DeckPlate pl, float[] h, byte[] st, int nx, int nz, int x0, int z0, Vector3 o)
        {
            var S = (float[])h.Clone(); var u = new float[S.Length];
            for (int it = 0; it < 40; it++)
            {
                for (int j = 0; j < nz; j++) for (int i = 0; i < nx; i++)
                {
                    int k = j * nx + i; if (st[k] == 0) { u[k] = S[k]; continue; } float s = 0f; int n = 0;
                    for (int dj = -1; dj <= 1; dj++) for (int di = -1; di <= 1; di++) { int a = i + di, b = j + dj; if (a < 0 || b < 0 || a >= nx || b >= nz || st[b * nx + a] == 0) continue; s += S[b * nx + a]; n++; }
                    u[k] = s / n;
                }
                (S, u) = (u, S);
            }
            float Sm(Vector2 q)
            {
                float fx = Mathf.Clamp(q.x - x0, 0f, nx - 1.001f), fz = Mathf.Clamp(q.y - z0, 0f, nz - 1.001f); int i = (int)fx, j = (int)fz; fx -= i; fz -= j; int k = j * nx + i; float s = 0f, w = 0f;
                void Add(int c, float g) { if (st[c] != 0) { s += g * S[c]; w += g; } }
                Add(k, (1f - fx) * (1f - fz)); Add(k + 1, fx * (1f - fz)); Add(k + nx, (1f - fx) * fz); Add(k + nx + 1, fx * fz); return w > 1e-4f ? s / w : pl.y;
            }
            float Keep(Vector2 q) { float t = Mathf.Clamp01((PlateEdgeM(pl, q) - PlateLevelInM) / PlateLevelRampM); return Mathf.Lerp(1f, PlateKeep, t * t * (3f - 2f * t)); }
            for (int b = 0; b < (int)Slot.COUNT; b++)
            {
                if (b != (int)Slot.Concrete && !RoadSlot(b, out _, out _)) continue; var bk = buckets[b]; if (bk == null) continue;
                for (int v = 0; v < bk.v.Count; v++)
                {
                    var p = bk.v[v]; var q = new Vector2(p.x + o.x, p.z + o.z); float y = p.y + o.y; if (Mathf.Abs(y - pl.y) > PlateLevelM || !pl.Has(q)) continue; float s = Sm(q); if (Mathf.Abs(y - s) > 0.6f) continue;
                    // the sheet it belongs to (paint lies a few mm over it)
                    float own = y, best = 0.012f;
                    foreach (int ei in conEdges) { var ol = OutlineOf(conMap, conTrims, ei); if (ol.L == null || q.x < ol.minX || q.x > ol.maxX || q.y < ol.minZ || q.y > ol.maxZ || !OnOutline(ol, q, out float yl)) continue; float d = Mathf.Abs(yl - y); if (d < best) { best = d; own = yl; } }
                    foreach (int nf in conFans) { var fan = fanPolys[nf]; if ((q - fan.centre).sqrMagnitude > fan.reach * fan.reach || !OnFan(fan, q, out float yf)) continue; float d = Mathf.Abs(yf - y); if (d < best) { best = d; own = yf; } }
                    p.y = s + Keep(q) * (own - s) + (y - own) - o.y; bk.v[v] = p;
                }
            }
            for (int j = 0; j < nz; j++) for (int i = 0; i < nx; i++) { int k = j * nx + i; if (st[k] == 0) continue; var q = new Vector2(x0 + i, z0 + j); if (pl.Has(q)) h[k] = S[k] + Keep(q) * (h[k] - S[k]); }
        }
        /// <summary>(tools) The pavements at a point of a plate: every ribbon and fan with its height.</summary>
        public static string PlateLayers(CityMap map, Trims trims, Vector2 q)
        {
            conMap = map; conTrims = trims; ConGather(q - Vector2.one, q + Vector2.one); var w = new System.Text.StringBuilder(); var inv = CultureInfo.InvariantCulture;
            foreach (int ei in conEdges) { var ol = OutlineOf(map, trims, ei); if (ol.L != null && OnOutline(ol, q, out float y)) w.Append(string.Format(inv, " e{0} {1:0.000}", ei, y)); }
            foreach (int nf in conFans) if (OnFan(fanPolys[nf], q, out float y)) w.Append(string.Format(inv, " n{0} {1:0.000}", nf, y));
            return w.ToString();
        }
        /// <summary>(tools) The plates that have a floor: name, level, corners.</summary>
        public static IEnumerable<(string name, float y, Vector2 mn, Vector2 mx, System.Func<Vector2, bool> has)> Plates() { foreach (var pl in DeckPlates()) if (!pl.bare) yield return (pl.name, pl.y, pl.mn, pl.mx, pl.Has); }

        /// <summary>The pavement the ribbons and fans gathered by <see cref="ConGather"/> draw at the point, at the plate's level.</summary>
        static bool PlatePave(Vector2 q, float y, out float yPave)
        {
            yPave = 0f; bool on = false;
            foreach (int ei in conEdges)
            {
                var ol = OutlineOf(conMap, conTrims, ei);
                if (ol.L == null || q.x < ol.minX || q.x > ol.maxX || q.y < ol.minZ || q.y > ol.maxZ || !OnOutline(ol, q, out float yl) || Mathf.Abs(yl - y) > PlateLevelM) continue;
                if (!on || yl < yPave) yPave = yl; on = true;   // under the lowest of two that overlap
            }
            foreach (int nf in conFans)
            {
                var fan = fanPolys[nf]; if ((q - fan.centre).sqrMagnitude > fan.reach * fan.reach) continue;
                if (!OnFan(fan, q, out float yf) || Mathf.Abs(yf - y) > PlateLevelM) continue;
                if (!on || yf < yPave) yPave = yf; on = true;
            }
            return on;
        }

        /// <summary>Does the outline cross the metre cell about (cx, cz)?</summary>
        static bool PlateRimIn(DeckPlate pl, float cx, float cz)
        {
            for (int i = 0, j = pl.p.Length - 1; i < pl.p.Length; j = i++)
            {
                Vector2 a = pl.p[j], d = pl.p[i] - a; float t0 = 0f, t1 = 1f; bool hit = true;
                for (int ax = 0; ax < 2 && hit; ax++)
                {
                    float o = ax == 0 ? a.x : a.y, v = ax == 0 ? d.x : d.y, lo = (ax == 0 ? cx : cz) - 0.5f, hi = lo + 1f;
                    if (Mathf.Abs(v) < 1e-6f) { if (o < lo || o > hi) hit = false; continue; }
                    float u0 = (lo - o) / v, u1 = (hi - o) / v; if (u0 > u1) (u0, u1) = (u1, u0);
                    t0 = Mathf.Max(t0, u0); t1 = Mathf.Min(t1, u1); if (t0 > t1) hit = false;
                }
                if (hit) return true;
            }
            return false;
        }

        /// <summary>An anticlockwise outline in triangles (ears).</summary>
        static List<int> PlateEars(Vector2[] p)
        {
            var left = new List<int>(p.Length); for (int i = 0; i < p.Length; i++) left.Add(i);
            var t = new List<int>(); float X(Vector2 a, Vector2 b, Vector2 c) => (b.x - a.x) * (c.y - a.y) - (b.y - a.y) * (c.x - a.x);
            for (int guard = 0; left.Count > 3 && guard < 999; guard++)
            {
                bool cut = false;
                for (int i = 0; i < left.Count && !cut; i++)
                {
                    int a = left[(i + left.Count - 1) % left.Count], b = left[i], c = left[(i + 1) % left.Count];
                    if (X(p[a], p[b], p[c]) <= 1e-6f) continue;
                    bool clean = true;
                    foreach (int k in left) if (k != a && k != b && k != c && X(p[a], p[b], p[k]) >= 0f && X(p[b], p[c], p[k]) >= 0f && X(p[c], p[a], p[k]) >= 0f) { clean = false; break; }
                    if (!clean) continue;
                    t.Add(a); t.Add(b); t.Add(c); left.RemoveAt(i); cut = true;
                }
                if (!cut) break;
            }
            if (left.Count == 3) t.AddRange(left);
            return t;
        }
    }
}
