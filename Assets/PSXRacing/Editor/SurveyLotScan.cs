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
    /// DRIVES-1221 round 4: EVERY MOUTH OF MANY TILES, on the tiles' FINISHED meshes (the ground and road colliders a car
    /// meets, after every pass), switch OFF and ON. No physics engine: the surface is read off the triangles and a car with
    /// the game's own spring and damper law (one ray a wheel, 0.02 s steps) is run over it at 18 km/h, in from the lane with
    /// the mouth on its right and out forwards - so it also runs in the console generator (tools/citysim).
    ///   -executeMethod PSXRacing.EditorTools.SurveyLotScan.Run
    ///   PSX_SS_DIR (out), PSX_SS_TILES (how many tiles, default 60), PSX_SS_SEED, PSX_SS_AT "x,z;x,z" (tiles added)
    /// A mouth counts only where its tile and the neighbours its path needs are built (the whole ring is). It reports per
    /// kind: the hardest kick, wheels in the air, holes and doubled sheets in the graded rectangle, triangles.
    /// It is a MODEL of the drive, not the drive: the gate is the real car in play mode (SurveyLotSuite, step d).
    /// </summary>
    public static class SurveyLotScan
    {
        static readonly CultureInfo inv = CultureInfo.InvariantCulture;
        const float T = CityMeshes.TileSize;

        /// <summary>The surfaces of the tiles built, gridded in 1 m cells round one place.</summary>
        sealed class Surf
        {
            readonly Dictionary<long, List<int>> g = new Dictionary<long, List<int>>(); readonly List<Vector3> v = new List<Vector3>(); readonly List<bool> road = new List<bool>();
            readonly Vector2 lo, hi;
            public Surf(Vector2 c, float r) { lo = c - Vector2.one * r; hi = c + Vector2.one * r; }
            static long K(int x, int z) => ((long)x << 32) ^ (uint)z;
            public int Count => road.Count;
            public void Add(Mesh m, Vector3 o, bool isRoad)
            {
                if (m == null) return; var mv = m.vertices;
                for (int s = 0; s < m.subMeshCount; s++)
                {
                    var t = m.GetTriangles(s);
                    for (int k = 0; k + 2 < t.Length; k += 3)
                    {
                        Vector3 a = mv[t[k]] + o, b = mv[t[k + 1]] + o, c = mv[t[k + 2]] + o;
                        float x0 = Mathf.Min(a.x, Mathf.Min(b.x, c.x)), x1 = Mathf.Max(a.x, Mathf.Max(b.x, c.x)), z0 = Mathf.Min(a.z, Mathf.Min(b.z, c.z)), z1 = Mathf.Max(a.z, Mathf.Max(b.z, c.z));
                        if (x1 < lo.x || x0 > hi.x || z1 < lo.y || z0 > hi.y) continue;
                        // a ray from above meets the side that looks up
                        double ny = ((double)b.z - a.z) * ((double)c.x - a.x) - ((double)b.x - a.x) * ((double)c.z - a.z); if (ny <= 1e-9) continue;
                        int i = road.Count; v.Add(a); v.Add(b); v.Add(c); road.Add(isRoad);
                        for (int gx = Mathf.FloorToInt(Mathf.Max(x0, lo.x)); gx <= Mathf.FloorToInt(Mathf.Min(x1, hi.x)); gx++)
                            for (int gz = Mathf.FloorToInt(Mathf.Max(z0, lo.y)); gz <= Mathf.FloorToInt(Mathf.Min(z1, hi.y)); gz++)
                            { if (!g.TryGetValue(K(gx, gz), out var l)) g[K(gx, gz)] = l = new List<int>(8); l.Add(i); }
                    }
                }
            }
            /// <summary>The highest surface under <paramref name="yMax"/>; how many lie within 3 mm of it.</summary>
            public bool Top(double x, double z, double yMax, out double y, out bool onRoad, out int near)
            {
                y = double.MinValue; onRoad = false; near = 0; if (!g.TryGetValue(K((int)Math.Floor(x), (int)Math.Floor(z)), out var l)) return false;
                hits.Clear();
                foreach (int i in l)
                {
                    Vector3 a = v[3 * i], b = v[3 * i + 1], c = v[3 * i + 2]; double d = ((double)b.z - c.z) * ((double)a.x - c.x) + ((double)c.x - b.x) * ((double)a.z - c.z); if (Math.Abs(d) < 1e-9) continue;
                    // (world coordinates in floats: 2 mm at 16 km; a hair either side belongs to the triangle, as a physics ray takes it)
                    double tol = 0.003 / Math.Sqrt(Math.Abs(d)); double l1 = (((double)b.z - c.z) * (x - c.x) + ((double)c.x - b.x) * (z - c.z)) / d, l2 = (((double)c.z - a.z) * (x - c.x) + ((double)a.x - c.x) * (z - c.z)) / d, l3 = 1 - l1 - l2;
                    if (l1 < -tol || l2 < -tol || l3 < -tol) continue;
                    double yy = l1 * a.y + l2 * b.y + l3 * c.y; if (yy > yMax) continue; hits.Add(yy); if (yy > y) { y = yy; onRoad = road[i]; }
                }
                foreach (var h in hits) if (y - h < 0.003) near++;
                return hits.Count > 0;
            }
            readonly List<double> hits = new List<double>(16);
        }

        struct Ride { public double kick, at; public int air, steps, blind; }

        /// <summary>The car of SurveyLotSuite's drive (1280 kg, the reference springs and dampers) over the surface along a path.</summary>
        static Ride Drive(Surf S, List<Vector2> p, double yRef)
        {
            const double M = 1280, L = 2.55, TR = 1.47, kf = 47100, kr = 35300, cf = 4000, cr = 3400, dt = 0.02, G = 9.81, arbF = 16000, arbR = 12000;
            double Iyy = M * 1.25 * 1.25, Ixx = M * 0.55 * 0.55, sp = 18 / 3.6, stat = M * G / 4, sag = 0.5 * (stat / kf + stat / kr);
            var cum = new double[p.Count]; for (int i = 1; i < p.Count; i++) cum[i] = cum[i - 1] + Vector2.Distance(p[i - 1], p[i]);
            Vector2 At(double s) { int i = 1; while (i < p.Count - 1 && cum[i] < s) i++; double f = (s - cum[i - 1]) / Math.Max(1e-9, cum[i] - cum[i - 1]); return p[i - 1] + (p[i] - p[i - 1]) * (float)f; }
            var r = new Ride(); double y = double.NaN, vy = 0, pit = 0, vp = 0, rol = 0, vr = 0, last = yRef; var prev = new[] { sag, sag, sag, sag }; bool first = true; var gy = new double[4]; var cmp = new double[4];
            for (double s = L; s < cum[p.Count - 1] - 0.2; s += sp * dt)
            {
                Vector2 fr = At(s), re = At(Math.Max(0, s - L)), h = (fr - re).normalized, rt = new Vector2(h.y, -h.x); bool blind = false;
                for (int w = 0; w < 4; w++)
                {
                    var q = (w < 2 ? fr : re) + rt * (float)((w % 2 == 0 ? -1 : 1) * TR / 2);
                    if (!S.Top(q.x, q.y, last + 0.9, out gy[w], out _, out _)) { gy[w] = -100; blind = true; }
                }
                if (blind) r.blind++;
                if (first) { if (blind) continue; y = (gy[0] + gy[1] + gy[2] + gy[3]) / 4; pit = (gy[0] + gy[1] - gy[2] - gy[3]) / 2 / L; rol = (gy[1] + gy[3] - gy[0] - gy[2]) / 2 / TR; first = false; }
                double F = 0, Tp = 0, Tr = 0; int down = 0;
                for (int w = 0; w < 4; w++)
                {
                    double lx = w < 2 ? L / 2 : -L / 2, lr = (w % 2 == 0 ? -1 : 1) * TR / 2, comp = sag + gy[w] - (y + pit * lx + rol * lr); cmp[w] = Math.Max(0, comp);
                    if (comp <= 0) { prev[w] = 0; continue; }
                    down++; double cv = Math.Max(-4, Math.Min(4, (comp - prev[w]) / dt)); prev[w] = comp; double k = w < 2 ? kf : kr, c = w < 2 ? cf : cr, pre = stat - k * sag, spr = k * comp + pre; if (pre > 0) spr = Math.Min(spr, 200000 * comp);
                    double f = Math.Min(Math.Max(0, spr + c * cv), stat * 5); F += f; Tp += f * lx; Tr += f * lr;
                }
                for (int a = 0; a < 2; a++) if (cmp[2 * a] > 0 && cmp[2 * a + 1] > 0) Tr -= (cmp[2 * a] - cmp[2 * a + 1]) * (a == 0 ? arbF : arbR) * TR;
                double nv = vy + (F / M - G) * dt, kick = Math.Abs(nv - vy) / dt / G; vy = nv; y += vy * dt; vp += Tp / Iyy * dt; pit += vp * dt; vr += Tr / Ixx * dt; rol += vr * dt; last = y;
                if (r.steps > 12) { if (kick > r.kick) { r.kick = kick; r.at = s; } if (down < 4) r.air++; }
                r.steps++;
            }
            return r;
        }

        struct M { public string kind; public Vector2 F, n; public float hw, len; public int edge; public float s; }

        static List<M> MouthsOf(CityMap map, CityMeshes.Trims trims, Vector2 min, bool on)
        {
            var L = new List<M>(); var max = min + Vector2.one * T; var dl = new List<CityHouses.Driveway>();
            CityHouses.DrivewaysNearBound(map, min, max, dl);
            foreach (var d in dl)
            {
                if (d.toLot || d.foot.x < min.x || d.foot.x >= max.x || d.foot.y < min.y || d.foot.y >= max.y) continue;
                string k = d.owner >= 0 ? "the game's own driveway" : map.lots[CityMeshes.SurveyMouthForTools((int)(-1 - d.owner)).poly].survey == 2 ? "survey driveway" : "survey lot";
                L.Add(new M { kind = k, F = d.foot, n = d.nrm, hw = 0.5f * Vector2.Distance(d.quad[0], d.quad[1]), len = d.len, edge = d.edge, s = d.s });
            }
            if (map.lotEntrances != null)
                foreach (var en in map.lotEntrances)
                {
                    var e = map.edges[en.edge]; float s = Mathf.Clamp(en.s, 0f, e.length); var p = e.PointAt(s); if (p.x < min.x - 30f || p.x > max.x + 30f || p.y < min.y - 30f || p.y > max.y + 30f || e.ElevatedAt(s)) continue;
                    LineModel.Extents(e, s, out float eM, out float eP); var n = LineModel.SectionLeft(e, s) * en.side; var F = p + n * (en.side > 0 ? eP : eM);
                    if (F.x < min.x || F.x >= max.x || F.y < min.y || F.y >= max.y) continue; L.Add(new M { kind = "map lot entrance", F = F, n = n, hw = en.half, len = 6f, edge = en.edge, s = s });
                }
            return L;
        }

        public static void Run()
        {
            string dir = Environment.GetEnvironmentVariable("PSX_SS_DIR") ?? "scan"; Directory.CreateDirectory(dir); int code = 0; var log = new StringBuilder();
            int want = int.Parse(Environment.GetEnvironmentVariable("PSX_SS_TILES") ?? "60", inv), seed = int.Parse(Environment.GetEnvironmentVariable("PSX_SS_SEED") ?? "1221", inv);
            var csv = new StringBuilder("state,kind,x,z,edge,cls,name,half,len,near_border,kick_in,air_in,kick_out,air_out,blind,holes,doubles\n");
            try
            {
                var map = CityMap.Get(); PSXRacingBuilder.EnsureCityTextures();
                CityMeshes.SetSurveyLotsForTools(map, true); var trims = CityMeshes.ComputeTrims(map);
                var tiles = new List<Vector2Int>(); var seen = new HashSet<long>();
                void Add(Vector2 p) { int tx = Mathf.FloorToInt(p.x / T), tz = Mathf.FloorToInt(p.y / T); if (seen.Add(((long)tx << 32) ^ (uint)tz)) tiles.Add(new Vector2Int(tx, tz)); }
                foreach (var q in (Environment.GetEnvironmentVariable("PSX_SS_AT") ?? "").Split(';')) { var f = q.Split(','); if (f.Length == 2) Add(new Vector2(float.Parse(f[0], inv), float.Parse(f[1], inv))); }
                var rnd = new System.Random(seed); int guard = 0;
                while (tiles.Count < want && guard++ < 20000 && CityMeshes.SurveyMouthCount > 0) { var m = CityMeshes.SurveyMouthForTools(rnd.Next(CityMeshes.SurveyMouthCount)); var e = map.edges[m.edge]; Add(e.PointAt(Mathf.Clamp(m.s, 0f, e.length))); }
                var res = new Dictionary<string, List<double[]>>();
                foreach (bool on in new[] { false, true })
                {
                    CityMeshes.SetSurveyLotsForTools(map, on); CityMeshes.MouthStats.Reset(); long tris = 0; var clk = System.Diagnostics.Stopwatch.StartNew();
                    var go = new GameObject("~scan"); var world = go.AddComponent<CityWorld>(); world.EnsureRing(new Vector3((tiles[0].x + 0.5f) * T, 0f, (tiles[0].y + 0.5f) * T), 0); world.DropAll();
                    foreach (var t in tiles)
                    {
                        var min = new Vector2(t.x * T, t.y * T);
                        world.EnsureRing(new Vector3((t.x + 0.5f) * T, 0f, (t.y + 0.5f) * T), 1);
                        var meshes = new List<(Mesh m, Vector3 o, bool road)>();
                        foreach (var mc in go.GetComponentsInChildren<MeshCollider>(true))
                        {
                            var sm = mc.sharedMesh; if (sm == null || (sm.name != "ground" && sm.name != "roads")) continue;
                            meshes.Add((sm, mc.transform.position, sm.name == "roads"));
                        }
                        foreach (var x in meshes) if ((new Vector2(x.o.x, x.o.z) - min).sqrMagnitude < 1f) for (int s = 0; s < x.m.subMeshCount; s++) tris += (long)x.m.GetIndexCount(s) / 3;
                        foreach (var m in MouthsOf(map, trims, min, on))
                        {
                            var S = new Surf(m.F, 26f); foreach (var x in meshes) S.Add(x.m, x.o, x.road);
                            var e = map.edges[m.edge]; double yR = e.YAt(m.s); var tr = new Vector2(-m.n.y, m.n.x); var lane = m.F - m.n * Mathf.Min(1.8f, e.HalfMax * 0.5f);
                            var pin = new List<Vector2>(); for (float k = -13f; k <= -7f; k += 1f) pin.Add(lane + tr * k);
                            var c0 = lane - tr * 7f + m.n * 7f; for (int k = 1; k <= 24; k++) { float a = k / 24f * Mathf.PI * 0.5f; pin.Add(c0 - m.n * 7f * Mathf.Cos(a) + tr * 7f * Mathf.Sin(a)); }
                            var te = pin[pin.Count - 1]; float run = m.kind.Contains("driveway") ? 3f : 8f; for (float k = 1f; k <= run; k += 1f) pin.Add(te + m.n * k);
                            var pout = new List<Vector2>(); for (float k = run + 7f; k >= 2f - 5.2f; k -= 1f) pout.Add(m.F + m.n * k);
                            var a0 = Drive(S, pin, yR); var a1 = Drive(S, pout, yR);
                            // holes and doubled sheets round the mouth, off the road
                            int holes = 0, dbl = 0; var rr = new System.Random(7);
                            for (int k = 0; k < 1500; k++) { var q = m.F + m.n * (float)(0.05 + rr.NextDouble() * 5.0) + tr * (float)((rr.NextDouble() * 2 - 1) * (m.hw + 3f)); if (!S.Top(q.x, q.y, yR + 3, out _, out _, out int nr)) holes++; else if (nr > 1) dbl++; }
                            float bd = Mathf.Min(Mathf.Min(m.F.x - min.x, min.x + T - m.F.x), Mathf.Min(m.F.y - min.y, min.y + T - m.F.y));
                            string key = (on ? "ON  " : "OFF ") + m.kind; if (!res.TryGetValue(key, out var rl)) res[key] = rl = new List<double[]>();
                            rl.Add(new double[] { a0.kick, a1.kick, a0.air + a1.air, holes, dbl, a0.blind + a1.blind });
                            csv.AppendLine(string.Format(inv, "{0},{1},{2:0.0},{3:0.0},{4},{5},{6},{7:0.00},{8:0.0},{9},{10:0.00},{11},{12:0.00},{13},{14},{15},{16}", on ? "ON" : "OFF", m.kind, m.F.x, m.F.y, m.edge, e.cls, (e.name ?? "").Replace(',', ' '), m.hw, m.len, bd < 8f ? 1 : 0, a0.kick, a0.air, a1.kick, a1.air, a0.blind + a1.blind, holes, dbl));
                        }
                        world.DropAll();
                    }
                    UnityEngine.Object.DestroyImmediate(go);
                    log.AppendLine(string.Format(inv, "{0}: {1} tiles (and their neighbours), ground + road triangles of the tiles {2}, {3:0} s; {4}", on ? "ON " : "OFF", tiles.Count, tris, clk.Elapsed.TotalSeconds, on ? CityMeshes.MouthStats.Line() : ""));
                }
                double Q(IEnumerable<double> v, double q) { var a = v.OrderBy(x => x).ToArray(); return a.Length == 0 ? 0 : a[Math.Min(a.Length - 1, (int)(q * a.Length))]; }
                log.AppendLine("A MODEL car at 18 km/h over the finished meshes (not the game's own drive). kick in g: median / 90 % / worst; pass = under 0.5 g both ways and no wheel in the air");
                foreach (var kv in res.OrderBy(k => k.Key))
                {
                    var l = kv.Value; int pass = l.Count(x => x[0] < 0.5 && x[1] < 0.5 && x[2] == 0);
                    log.AppendLine(string.Format(inv, "{0,-28} {1,5} mouths | in {2:0.00} / {3:0.00} / {4:0.00} | out {5:0.00} / {6:0.00} / {7:0.00} | a wheel in the air at {8} | pass {9} ({10:0} %) | with holes {11}, doubled sheets {12}, blind {13}", kv.Key, l.Count,
                        Q(l.Select(x => x[0]), .5), Q(l.Select(x => x[0]), .9), Q(l.Select(x => x[0]), 1), Q(l.Select(x => x[1]), .5), Q(l.Select(x => x[1]), .9), Q(l.Select(x => x[1]), 1), l.Count(x => x[2] > 0), pass, 100.0 * pass / l.Count, l.Count(x => x[3] > 0), l.Count(x => x[4] > 15), l.Count(x => x[5] > 0)));
                }
                log.AppendLine("SCAN OK");
            }
            catch (Exception ex) { log.AppendLine("SCAN FAILED " + ex); Debug.LogException(ex); code = 1; }
            File.WriteAllText(Path.Combine(dir, "scan_report.txt"), log.ToString()); File.WriteAllText(Path.Combine(dir, "scan_mouths.csv"), csv.ToString());
            Debug.Log("[SCAN]\n" + log); Console.WriteLine(log.ToString());
            if (Application.isBatchMode) UnityEditor.EditorApplication.Exit(code);
        }
    }
}
