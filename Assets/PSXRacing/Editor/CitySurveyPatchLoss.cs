using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using PSXRacing.City;
using UnityEditor;
using UnityEngine;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// (PATCH-5) NOTHING LOST AT A PATCH. Every patch disc (PSX_SPL_PLACES: the plan's nodes tsv; PSX_SPL_R, default 30 m):
    /// the tiles under it are built as play builds them, and every bucket write is recorded with its writer (as
    /// SurveyRoadInvariance.RunWalkArea). The upward plan area of each kind of paved piece - drive concrete, walks, paved
    /// ground (frontage, aprons), kerbs - is summed per disc OUTSIDE the patch's outline (+1.5 m). Run ON first (it also
    /// writes the outlines, PSX_SPL_OUTLINES), then OFF (PSX_CITY_SURVEYPATCH=0, reading them): equal = nothing lost.
    /// PSX_SPL_OUT = report tsv. PSX_SPL_MAXMIN = stop after this many minutes (default 40).
    /// -executeMethod PSXRacing.EditorTools.CitySurveyPatchLoss.Run
    /// </summary>
    public static class CitySurveyPatchLoss
    {
        static readonly string[] Cats = { "drive", "walk", "paved", "kerb" };
        struct Tri { public Vector2 c; public float a; public byte cat; }
        static List<Tri> cur;
        static readonly Dictionary<string, int> catOfWho = new Dictionary<string, int>();

        static int CatOf(string who)
        {
            if (who.Contains("DrivewayCell") || who.Contains("EmitDrivePieces")) return 0;
            if (who.Contains("EmitWalkSpanCore") || who.Contains("LayWalk") || who.Contains("EmitCornerWalk")) return 1;
            if (who.Contains("Ground2") || who.Contains("Apron")) return 2;
            if ((who.Contains("Curb") || who.Contains("Kerb") || who.Contains("Cs2")) && !who.Contains("Lid")) return 3;
            return -1;
        }

        static void Rec(object bucket, List<int> tl, int t0)
        {
            var v = CityMeshes.ProvVerts(bucket); if (v == null || tl == null || t0 >= tl.Count) return;
            var st = new System.Diagnostics.StackTrace(1, false); var sb = new StringBuilder(); int got = 0;
            for (int k = 0; k < st.FrameCount && got < 6; k++)
            {
                var m = st.GetFrame(k).GetMethod(); string tn = m?.DeclaringType?.Name ?? "";
                if (tn == "Bucket" || tn == "CitySurveyPatchLoss") continue;
                sb.Append(tn).Append('.').Append(m?.Name ?? "?").Append(' '); got++;
            }
            string who = sb.ToString();
            if (!catOfWho.TryGetValue(who, out int cat)) catOfWho[who] = cat = CatOf(who);
            if (cat < 0) return;
            var o = CityMeshes.ProvTileOrigin;
            for (int i = t0; i + 2 < tl.Count; i += 3)
            {
                if (tl[i] >= v.Count || tl[i + 1] >= v.Count || tl[i + 2] >= v.Count) continue;
                var A = v[tl[i]] + o; var B = v[tl[i + 1]] + o; var C = v[tl[i + 2]] + o;
                var n = Vector3.Cross(B - A, C - A); if (n.y <= 0f || n.y * n.y < 0.25f * n.sqrMagnitude) continue;
                cur.Add(new Tri { c = new Vector2((A.x + B.x + C.x) / 3f, (A.z + B.z + C.z) / 3f), a = 0.5f * n.y, cat = (byte)cat });
            }
        }

        static bool InPoly(List<Vector2> p, Vector2 q)
        {
            bool c = false;
            for (int i = 0, j = p.Count - 1; i < p.Count; j = i++)
                if ((p[i].y > q.y) != (p[j].y > q.y) && q.x < (p[j].x - p[i].x) * (q.y - p[i].y) / (p[j].y - p[i].y) + p[i].x) c = !c;
            return c;
        }
        static float DistToPoly(List<Vector2> p, Vector2 q)
        {
            float best = float.MaxValue;
            for (int i = 0, j = p.Count - 1; i < p.Count; j = i++)
            {
                var a = p[j]; var ab = p[i] - a; float l2 = ab.sqrMagnitude; float t = l2 < 1e-8f ? 0f : Mathf.Clamp01(Vector2.Dot(q - a, ab) / l2);
                best = Mathf.Min(best, (a + ab * t - q).magnitude);
            }
            return best;
        }

        public static void Run()
        {
            var inv = CultureInfo.InvariantCulture; int code = 0;
            string outPath = Environment.GetEnvironmentVariable("PSX_SPL_OUT") ?? "spl.tsv";
            string olPath = Environment.GetEnvironmentVariable("PSX_SPL_OUTLINES") ?? "spl_outlines.txt";
            float R = float.TryParse(Environment.GetEnvironmentVariable("PSX_SPL_R"), NumberStyles.Float, inv, out float rr) ? rr : 30f;
            float maxMin = float.TryParse(Environment.GetEnvironmentVariable("PSX_SPL_MAXMIN"), NumberStyles.Float, inv, out float mm) ? mm : 40f;
            var go = new GameObject("~citySPL"); var sw = System.Diagnostics.Stopwatch.StartNew();
            try
            {
                var map = CityMap.Get(); PSXRacingBuilder.EnsureCityTextures();
                var world = go.AddComponent<CityWorld>(); world.EnsureRing(Vector3.zero, 0); world.DropAll();
                var trims = world.NodeTrims; var noBld = new Dictionary<long, List<CityBuildings.B>>();
                bool on = CityMeshes.SurveyPatchOn;
                // the places and (ON) their outlines; OFF reads them
                var places = new List<(int node, Vector2 p)>();
                foreach (var line in File.ReadAllLines(Environment.GetEnvironmentVariable("PSX_SPL_PLACES")))
                {
                    var f = line.Split('\t'); if (f.Length < 5 || !int.TryParse(f[0], out int nd)) continue;
                    places.Add((nd, new Vector2(float.Parse(f[3], inv), float.Parse(f[4], inv))));
                }
                var outl = new Dictionary<int, List<Vector2>>();
                if (on)
                {
                    CityMeshes.SurfaceTrims(map, trims);   // solves the patches
                    var ob = new StringBuilder();
                    foreach (var pl in places)
                    {
                        var b = JunctionSurfaces.AtNode(pl.node); if (b == null || !b.survey) continue;
                        var l = new List<Vector2>(); foreach (var q in b.res.outline) l.Add(q + b.origin); outl[pl.node] = l;
                        ob.Append(pl.node); foreach (var q in l) ob.Append('\t').Append(q.x.ToString("0.00", inv)).Append(',').Append(q.y.ToString("0.00", inv)); ob.Append('\n');
                    }
                    File.WriteAllText(olPath, ob.ToString());
                }
                else
                    foreach (var line in File.ReadAllLines(olPath))
                    {
                        var f = line.Split('\t'); var l = new List<Vector2>();
                        for (int i = 1; i < f.Length; i++) { var xy = f[i].Split(','); l.Add(new Vector2(float.Parse(xy[0], inv), float.Parse(xy[1], inv))); }
                        outl[int.Parse(f[0])] = l;
                    }
                // place by place (the plan's order), each tile built once; stopped between places at the time limit
                var builtSet = new HashSet<long>(); var done = new HashSet<int>();
                var all = new List<Tri>(1 << 20); cur = all; CityMeshes.ProvHook = Rec;
                int built = 0; bool cut = false;
                foreach (var pl in places)
                {
                    if (sw.Elapsed.TotalMinutes > maxMin) { cut = true; break; }
                    int tx0 = Mathf.FloorToInt((pl.p.x - R) / CityMeshes.TileSize), tx1 = Mathf.FloorToInt((pl.p.x + R) / CityMeshes.TileSize);
                    int tz0 = Mathf.FloorToInt((pl.p.y - R) / CityMeshes.TileSize), tz1 = Mathf.FloorToInt((pl.p.y + R) / CityMeshes.TileSize);
                    for (int tx = tx0; tx <= tx1; tx++) for (int tz = tz0; tz <= tz1; tz++)
                    {
                        long k = ((long)tx << 32) ^ (uint)tz; if (!builtSet.Add(k)) continue;
                        CityMeshes.Build(map, trims, noBld, tx, tz); built++;
                    }
                    done.Add(pl.node);
                }
                int tilesTotal = builtSet.Count;                CityMeshes.ProvHook = null;
                // per place: each kind's area in the disc, outside the outline + 1.5 m
                var grid = new Dictionary<long, List<int>>(); float G = 16f;
                for (int i = 0; i < all.Count; i++) { long gk = ((long)Mathf.FloorToInt(all[i].c.x / G) << 32) ^ (uint)Mathf.FloorToInt(all[i].c.y / G); if (!grid.TryGetValue(gk, out var gl)) grid[gk] = gl = new List<int>(); gl.Add(i); }
                var sb = new StringBuilder("node\tx\tz\t" + string.Join("\t", Cats) + "\n");
                foreach (var pl in places)
                {
                    if (!done.Contains(pl.node) || !outl.TryGetValue(pl.node, out var ol)) continue;
                    var sum = new float[Cats.Length];
                    for (int gx = Mathf.FloorToInt((pl.p.x - R) / G); gx <= Mathf.FloorToInt((pl.p.x + R) / G); gx++)
                        for (int gz = Mathf.FloorToInt((pl.p.y - R) / G); gz <= Mathf.FloorToInt((pl.p.y + R) / G); gz++)
                        {
                            if (!grid.TryGetValue(((long)gx << 32) ^ (uint)gz, out var gl)) continue;
                            foreach (int i in gl)
                            {
                                var t = all[i]; if ((t.c - pl.p).sqrMagnitude > R * R) continue;
                                if (InPoly(ol, t.c) || DistToPoly(ol, t.c) < 1.5f) continue;
                                sum[t.cat] += t.a;
                            }
                        }
                    sb.Append(pl.node).Append('\t').Append(pl.p.x.ToString("0.0", inv)).Append('\t').Append(pl.p.y.ToString("0.0", inv));
                    foreach (float s in sum) sb.Append('\t').Append(s.ToString("0.00", inv)); sb.Append('\n');
                }
                sb.Append($"# {(on ? "ON" : "OFF")}: {places.Count} places, {done.Count} done, {built} tiles built{(cut ? " (STOPPED at the time limit)" : "")}, {sw.Elapsed.TotalMinutes:0.0} min\n");
                File.WriteAllText(outPath, sb.ToString());
            }
            catch (Exception ex) { File.WriteAllText(outPath, "SPL FAILED " + ex); code = 1; }
            finally { CityMeshes.ProvHook = null; UnityEngine.Object.DestroyImmediate(go); }
            if (Application.isBatchMode) EditorApplication.Exit(code);
        }
    }
}
