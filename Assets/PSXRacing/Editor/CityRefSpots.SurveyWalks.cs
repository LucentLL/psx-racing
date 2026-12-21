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
    /// TRUTH-1220 round 2: PSX_CITY_SURVEYWALKS OFF | ON (CityMeshes.SurveyWalks). Batch:
    ///   Unity -batchmode -executeMethod PSXRacing.EditorTools.CityRefSpots.RunSurveyWalkShots
    ///   PSX_SW_DIR=out dir, PSX_SW_SAMPLE=tsv (id kind node x z r; census_sample24.tsv), PSX_SW_IDS=comma list (optional).
    /// Per place and state: the plan from above at the census plan view's scale (orthographic r*1.05, 1280x720, north
    /// up: the actual-vs-game sheets' frame) and a driver's eye 22 m back on the widest arm. And the city in numbers per
    /// state: km of walk and of curb by road class, against the survey's km on the edges the survey covers.
    /// </summary>
    public static partial class CityRefSpots
    {
        public static void RunSurveyWalkShots()
        {
            int code = 0; var inv = CultureInfo.InvariantCulture; var log = new StringBuilder();
            string dir = Environment.GetEnvironmentVariable("PSX_SW_DIR") ?? "sw", sample = Environment.GetEnvironmentVariable("PSX_SW_SAMPLE");
            var ids = new HashSet<string>((Environment.GetEnvironmentVariable("PSX_SW_IDS") ?? "").Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries));
            Directory.CreateDirectory(dir);
            var go = new GameObject("~citySW");
            bool was = CityMeshes.SurveyWalksOn;
            try
            {
                var map = CityMap.Get(); PSXRacingBuilder.EnsureCityTextures();
                var world = go.AddComponent<CityWorld>(); world.EnsureRing(Vector3.zero, 0); world.DropAll();
                var places = new List<(string id, int node, Vector2 p, float r)>();
                foreach (var ln in File.ReadAllLines(sample))
                {
                    var q = ln.Split('\t'); if (q.Length < 6 || q[0] == "id") continue;
                    if (ids.Count > 0 && !ids.Contains(q[0])) continue;
                    places.Add((q[0], int.Parse(q[2], inv), new Vector2(float.Parse(q[3], inv), float.Parse(q[4], inv)), float.Parse(q[5], inv)));
                }
                Noon();
                foreach (bool on in new[] { false, true })
                {
                    CityMeshes.SurveyWalksOn = on; CityMeshes.Curbs3Reset();
                    string st = on ? "_on" : "_off";
                    Census(map, on, log, inv);
                    foreach (var pl in places)
                    {
                        float y = 0f; int best = -1; float bw = -1f;
                        if (pl.node >= 0 && pl.node < map.nodes.Length)
                            foreach (int ei in map.nodeEdges[pl.node]) { var e = map.edges[ei]; if (e.a == e.b || e.length < 5f) continue; if (e.width > bw) { bw = e.width; best = ei; } }
                        if (best < 0 && map.NearestRoadPoint(pl.p, 40f, false, out int ne2, out _, out _)) best = ne2;
                        Vector3 eye = Vector3.zero, look = Vector3.zero;
                        if (best >= 0)
                        {
                            var e = map.edges[best]; bool fromA = pl.node < 0 || e.a == pl.node;
                            float s0 = fromA ? 0f : e.length; y = e.YAt(s0);
                            float back = Mathf.Min(22f, e.length - 1f); float sb = fromA ? back : e.length - back;
                            var ep = e.PointAt(sb); var tow = (pl.p - ep).sqrMagnitude > 1e-4f ? (pl.p - ep).normalized : Vector2.up;
                            var right = new Vector2(tow.y, -tow.x); ep += right * (e.oneway ? 0f : e.width * 0.22f);
                            eye = new Vector3(ep.x, e.YAt(sb) + 1.15f, ep.y); look = new Vector3(pl.p.x, y + 0.2f, pl.p.y);
                        }
                        world.EnsureRing(new Vector3(pl.p.x, 0f, pl.p.y), 1);
                        Shoot(dir, pl.id + st + "_top", new Vector3(pl.p.x, y + SwTopY(), pl.p.y), Quaternion.Euler(90f, 0f, 0f), pl.r * 1.05f, 1280, 720);
                        if (best >= 0) Shoot(dir, pl.id + st + "_eye", eye, Quaternion.LookRotation(look - eye), 0f, 1280, 720);
                        world.DropAll();
                        if (!on) log.AppendLine(string.Format(inv, "{0}\tnode {1}\t({2:0.0},{3:0.0})\tr {4:0.0}\ty {5:0.00}\teye arm e{6}", pl.id, pl.node, pl.p.x, pl.p.y, pl.r, y, best));
                    }
                }
                File.WriteAllText(Path.Combine(dir, "sw_report.txt"), log.ToString());   // (E3 first; F after)
                // (F) PSX_SW_SAMPLE2: more places, the plan view only, the switch OFF (the game as it ships), first
                string sample2 = Environment.GetEnvironmentVariable("PSX_SW_SAMPLE2");
                if (!string.IsNullOrEmpty(sample2) && File.Exists(sample2))
                {
                    CityMeshes.SurveyWalksOn = false; CityMeshes.Curbs3Reset();
                    string d2 = Path.Combine(dir, "f"); Directory.CreateDirectory(d2);
                    var clock = System.Diagnostics.Stopwatch.StartNew(); int done = 0;
                    foreach (var ln in File.ReadAllLines(sample2))
                    {
                        var q = ln.Split('\t'); if (q.Length < 6 || q[0] == "id") continue;
                        var p = new Vector2(float.Parse(q[3], inv), float.Parse(q[4], inv)); float r = float.Parse(q[5], inv);
                        float y = map.NearestRoadPoint(p, 30f, false, out int ye, out float ys, out _) ? map.edges[ye].YAt(ys) : 0f;
                        world.EnsureRing(new Vector3(p.x, 0f, p.y), 1);
                        Shoot(d2, q[0] + "_off_top", new Vector3(p.x, y + SwTopY(), p.y), Quaternion.Euler(90f, 0f, 0f), r * 1.05f, 1280, 720);
                        world.DropAll(); done++;
                        if (done % 25 == 0) Debug.Log($"[SW] F {done} places, {clock.Elapsed.TotalSeconds:0} s");
                    }
                    log.AppendLine(string.Format(inv, "F: {0} plan views in {1:0} s", done, clock.Elapsed.TotalSeconds));
                }
                log.AppendLine("SW OK");
            }
            catch (Exception ex) { log.AppendLine("SW FAILED " + ex); Debug.LogException(ex); code = 1; }
            finally
            {
                CityMeshes.SurveyWalksOn = was; CityMeshes.Curbs3Reset();
                UnityEngine.Object.DestroyImmediate(go);
            }
            File.WriteAllText(Path.Combine(dir, "sw_report.txt"), log.ToString());
            Debug.Log("[SW]\n" + log);
            if (Application.isBatchMode) EditorApplication.Exit(code);
        }

        /// <summary>PSX_SW_TOPY: the plan camera's height over the place (default 150 m, the census's).</summary>
        static float SwTopY() => float.TryParse(Environment.GetEnvironmentVariable("PSX_SW_TOPY"), NumberStyles.Float, CultureInfo.InvariantCulture, out float v) ? v : 150f;

        /// <summary>km of walk (planned width 1 m or more) and of curb (a walk side of any width) by class, with the survey's
        /// walk km on the edge sides it knows.</summary>
        static void Census(CityMap map, bool on, StringBuilder log, IFormatProvider inv)
        {
            var walk = new double[6]; var curb = new double[6]; var walkK = new double[6]; var curbK = new double[6]; var surv = new double[6]; var known = new double[6];
            int agree = 0, disagree = 0;
            foreach (var e in map.edges)
            {
                if (e.tunnel || e.a == e.b || e.cls > 5) continue;
                for (int side = -1; side <= 1; side += 2)
                {
                    float w = CityMeshes.PlannedWalkW(map, e, side);
                    double km = e.length / 1000.0;
                    if (w >= 1f) walk[e.cls] += km;
                    if (w > 0f) curb[e.cls] += km;
                    float sw = CityMeshes.SurveyWidthForTools(map, e, side);
                    if (sw < 0f) continue;
                    known[e.cls] += km;
                    if (sw > 0f) surv[e.cls] += km;
                    if (w >= 1f) walkK[e.cls] += km;
                    if (w > 0f) curbK[e.cls] += km;
                    if ((w >= 1f) == (sw > 0f)) agree++; else disagree++;
                }
            }
            log.AppendLine((on ? "ON " : "OFF") + " (km of road SIDE; walk = a planned walk of 1 m or more, curb = any walk side incl. the curb alone; survey-known sides only in the second half)");
            for (int c = 0; c < 6; c++)
                log.AppendLine(string.Format(inv, "  class {0}: walk {1:0} km, curb {2:0} km | on surveyed sides ({3:0} km): survey walk {4:0} km, game walk {5:0} km, game curb {6:0} km",
                    c, walk[c], curb[c], known[c], surv[c], walkK[c], curbK[c]));
            double W = 0, C = 0, K = 0, S = 0, WK = 0, CK = 0; for (int c = 0; c < 6; c++) { W += walk[c]; C += curb[c]; K += known[c]; S += surv[c]; WK += walkK[c]; CK += curbK[c]; }
            log.AppendLine(string.Format(inv, "  all: walk {0:0} km, curb {1:0} km | surveyed sides {2:0} km: survey walk {3:0} km, game walk {4:0} km, game curb {5:0} km; sides where the game's walk agrees with the survey {6} of {7} ({8:0.0} %)",
                W, C, K, S, WK, CK, agree, agree + disagree, 100.0 * agree / Math.Max(1, agree + disagree)));
        }
    }
}

