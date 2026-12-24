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
                    CityMeshes.WalkStats.Reset(); CityMeshes.SurveyWalkStats.Reset();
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
                        if (!on && (pl.id == "n16227" || pl.id == "n7842" || pl.id == "n18230")) SlabFinder(pl.id, pl.p, y, log, inv);
                        world.DropAll();
                        if (!on) log.AppendLine(string.Format(inv, "{0}\tnode {1}\t({2:0.0},{3:0.0})\tr {4:0.0}\ty {5:0.00}\teye arm e{6}", pl.id, pl.node, pl.p.x, pl.p.y, pl.r, y, best));
                    }
                    log.AppendLine((on ? "ON " : "OFF") + " tiles of the shot places: " + CityMeshes.WalkStats.Line());
                    log.AppendLine(string.Format(inv, "     walk spans squared off against the curb alone {0}, corners laid as a curb return (no surveyed walk on either arm) {1}", CityMeshes.SurveyWalkStats.squareEnds, CityMeshes.SurveyWalkStats.curbCorners));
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

        /// <summary>(round 3, item 3) The game's own house driveways on listed edges: PSX_SW_DRIVE_EDGES (one edge index
        /// per line), PSX_SW_DIR. Writes sw_drives.tsv: edge, s, foot x, z, to a lot.</summary>
        public static void RunSurveyDriveDump()
        {
            int code = 0; var inv = CultureInfo.InvariantCulture; var sb = new StringBuilder("edge\ts\tx\tz\ttoLot\n");
            string dir = Environment.GetEnvironmentVariable("PSX_SW_DIR") ?? "sw";
            Directory.CreateDirectory(dir);
            var go = new GameObject("~citySWd");
            try
            {
                var map = CityMap.Get(); PSXRacingBuilder.EnsureCityTextures();
                var world = go.AddComponent<CityWorld>(); world.EnsureRing(Vector3.zero, 0); world.DropAll();
                var list = new List<PSXRacing.City.CityHouses.Driveway>();
                int nE = 0;
                foreach (var ln in File.ReadAllLines(Environment.GetEnvironmentVariable("PSX_SW_DRIVE_EDGES")))
                {
                    if (!int.TryParse(ln.Trim(), out int ei) || ei < 0 || ei >= map.edges.Length) continue;
                    var e = map.edges[ei]; var mid = e.PointAt(e.length * 0.5f);
                    world.EnsureRing(new Vector3(mid.x, 0f, mid.y), 1);
                    Vector2 mn = new Vector2(float.MaxValue, float.MaxValue), mx = new Vector2(float.MinValue, float.MinValue);
                    foreach (var q in e.pts) { mn = Vector2.Min(mn, q); mx = Vector2.Max(mx, q); }
                    PSXRacing.City.CityHouses.DrivewaysNearBound(map, mn - Vector2.one * 40f, mx + Vector2.one * 40f, list);
                    foreach (var d in list) if (d.edge == ei) sb.AppendLine(string.Format(inv, "{0}\t{1:0.0}\t{2:0.00}\t{3:0.00}\t{4}", ei, d.s, d.foot.x, d.foot.y, d.toLot ? 1 : 0));
                    world.DropAll(); nE++;
                }
                sb.AppendLine("# edges " + nE);
            }
            catch (Exception ex) { sb.AppendLine("# FAILED " + ex); code = 1; }
            finally { UnityEngine.Object.DestroyImmediate(go); }
            File.WriteAllText(Path.Combine(dir, "sw_drives.tsv"), sb.ToString());
            if (Application.isBatchMode) EditorApplication.Exit(code);
        }

        /// <summary>(round 3, item 2) Every renderer whose bounds reach 20-160 m over the place's road within 70 m of it.</summary>
        static void SlabFinder(string id, Vector2 p, float y, StringBuilder log, IFormatProvider inv)
        {
            int n = 0;
            foreach (var r in UnityEngine.Object.FindObjectsByType<Renderer>(FindObjectsInactive.Exclude))
            {
                var b = r.bounds;
                if (b.max.y < y + 20f || b.min.y > y + 160f) continue;
                float dx = Mathf.Max(0f, Mathf.Abs(p.x - b.center.x) - b.extents.x), dz = Mathf.Max(0f, Mathf.Abs(p.y - b.center.z) - b.extents.z);
                if (dx > 70f || dz > 70f) continue;
                // a mesh reaching up from the ground (a tower, a tree) is not a slab: report its bottom too
                var mf = r.GetComponent<MeshFilter>(); string mesh = mf != null && mf.sharedMesh != null ? mf.sharedMesh.name + " " + mf.sharedMesh.vertexCount + "v" : r.GetType().Name;
                string path = r.name; var t = r.transform.parent; int g = 0; while (t != null && g++ < 4) { path = t.name + "/" + path; t = t.parent; }
                log.AppendLine(string.Format(inv, "  SLAB? {0}: {1} | mesh {2} | material {3} | layer {4} | bounds y {5:0.0}..{6:0.0} (road {7:0.0}), x {8:0.0}..{9:0.0}, z {10:0.0}..{11:0.0} | shadows {12}",
                    id, path, mesh, r.sharedMaterial != null ? r.sharedMaterial.name + " / " + (r.sharedMaterial.shader != null ? r.sharedMaterial.shader.name : "-") : "-", LayerMask.LayerToName(r.gameObject.layer),
                    b.min.y, b.max.y, y, b.min.x, b.max.x, b.min.z, b.max.z, r.shadowCastingMode));
                if (++n >= 40) break;
            }
            log.AppendLine(string.Format(inv, "  SLAB? {0}: {1} renderers reach 20-160 m over the road within 70 m", id, n));
        }

        /// <summary>PSX_SW_TOPY: the plan camera's height over the place (default 150 m, the census's).</summary>
        static float SwTopY() => float.TryParse(Environment.GetEnvironmentVariable("PSX_SW_TOPY"), NumberStyles.Float, CultureInfo.InvariantCulture, out float v) ? v : 150f;

        /// <summary>km of walk (planned width 1 m or more) and of curb (a walk side of any width) by class, with the survey's
        /// walk km on the edge sides it knows.</summary>
        static void Census(CityMap map, bool on, StringBuilder log, IFormatProvider inv)
        {
            var walk = new double[6]; var curb = new double[6]; var walkK = new double[6]; var curbK = new double[6]; var surv = new double[6]; var known = new double[6];
            int agree = 0, disagree = 0, sAgree = 0, sDis = 0, ends = 0, endsSurvey = 0;
            var extra = new double[6]; var miss = new double[6]; var kerbFar = new double[6]; double exNode = 0, exRun = 0;   // (ROADSALL) both directions
            var drawnAt = new Dictionary<(int, int), List<Vector2>>(); var missAt = new List<(int cls, int why, double km, Vector2 p, int e, float s, int side)>();   // (a missing walk may be the one another road draws)
            const float step = 10f;
            foreach (var e in map.edges)
            {
                if (e.tunnel || e.a == e.b || e.cls > 5) continue;
                int n = Mathf.Max(1, Mathf.FloorToInt(e.length / step));
                float s0 = n > 1 ? (e.length - (n - 1) * step) * 0.5f : e.length * 0.5f;
                double km = e.length / 1000.0 / n;
                for (int side = -1; side <= 1; side += 2)
                {
                    bool prevW = false, prevS = false;
                    float swSide = CityMeshes.SurveyWidthForTools(map, e, side);
                    for (int k = 0; k < n; k++)
                    {
                        float s = s0 + k * step;
                        float w = CityMeshes.PlannedWalkW(map, e, side, s);
                        bool gw = w >= 1f;
                        if (gw) walk[e.cls] += km;
                        if (w > 0f) curb[e.cls] += km;
                        if (k > 0 && gw != prevW) ends++;
                        prevW = gw;
                        LineModel.Extents(e, s, out float eMi, out float ePl); var tg = e.TangentAt(s); var wp = e.PointAt(s) + new Vector2(-tg.y, tg.x) * (side > 0 ? ePl + 1.5f : -eMi - 1.5f);
                        if (gw) { var key = (Mathf.FloorToInt(wp.x / 12f), Mathf.FloorToInt(wp.y / 12f)); if (!drawnAt.TryGetValue(key, out var dl)) drawnAt[key] = dl = new List<Vector2>(); dl.Add(wp); }
                        float sv = CityMeshes.SurveyAtForTools(map, e, side, s);
                        if (sv < 0f) continue;
                        bool sw = sv > 0f;
                        if (k > 0 && sw != prevS) endsSurvey++;
                        prevS = sw;
                        known[e.cls] += km;
                        if (sw) surv[e.cls] += km;
                        if (gw) walkK[e.cls] += km;
                        if (w > 0f) curbK[e.cls] += km;
                        if (gw == sw) sAgree++; else sDis++;
                        if (gw && !sw) { extra[e.cls] += km; if (Mathf.Min(s, e.length - s) <= CityMeshes.SurveyJunctionKeepM) exNode += km; else exRun += km; }
                        if (sw && !gw) { miss[e.cls] += km; missAt.Add((e.cls, CityMeshes.WalkWhyNotForTools(map, e, side, s), km, wp, e.index, s, side)); }
                        if (w > 0f && !sw) { bool near = false; for (float d = -60f; d <= 60f && !near; d += 10f) near = CityMeshes.SurveyAtForTools(map, e, 1, Mathf.Clamp(s + d, 0f, e.length)) > 0f || CityMeshes.SurveyAtForTools(map, e, -1, Mathf.Clamp(s + d, 0f, e.length)) > 0f; if (!near) kerbFar[e.cls] += km; }
                    }
                    // the round-2 measure: one verdict per edge side, read at its middle
                    if (swSide >= 0f) { bool gm = CityMeshes.PlannedWalkW(map, e, side, e.length * 0.5f) >= 1f; if (gm == (swSide > 0f)) agree++; else disagree++; }
                }
            }
            log.AppendLine((on ? "ON " : "OFF") + " (km of road SIDE; walk = a planned walk of 1 m or more, curb = any walk side incl. the curb alone; survey-known sides only in the second half)");
            for (int c = 0; c < 6; c++)
                log.AppendLine(string.Format(inv, "  class {0}: walk {1:0} km, curb {2:0} km | on surveyed sides ({3:0} km): survey walk {4:0} km, game walk {5:0} km, game curb {6:0} km",
                    c, walk[c], curb[c], known[c], surv[c], walkK[c], curbK[c]));
            double W = 0, C = 0, K = 0, S = 0, WK = 0, CK = 0; for (int c = 0; c < 6; c++) { W += walk[c]; C += curb[c]; K += known[c]; S += surv[c]; WK += walkK[c]; CK += curbK[c]; }
            log.AppendLine(string.Format(inv, "  all: walk {0:0} km, curb {1:0} km | surveyed sides {2:0} km: survey walk {3:0} km, game walk {4:0} km, game curb {5:0} km; sides where the game's walk agrees with the survey {6} of {7} ({8:0.0} %)",
                W, C, K, S, WK, CK, agree, agree + disagree, 100.0 * agree / Math.Max(1, agree + disagree)));
            double X = 0, M = 0, F = 0; for (int c = 0; c < 6; c++) { X += extra[c]; M += miss[c]; F += kerbFar[c]; }
            log.AppendLine(string.Format(inv, "  a walk drawn where the survey has none: {0:0} km (within 30 m of a junction {1:0}, elsewhere {2:0}); a surveyed walk not drawn: {3:0} km; a kerb drawn with no surveyed walk within 60 m along the piece on either side: {4:0} km", X, exNode, exRun, M, F));
            log.AppendLine("    by class (drawn without survey / survey not drawn / kerb far from any walk): " + string.Join("; ", System.Linq.Enumerable.Select(System.Linq.Enumerable.Range(0, 6), c => string.Format(inv, "{0}: {1:0} / {2:0} / {3:0}", c, extra[c], miss[c], kerbFar[c]))));
            log.AppendLine(string.Format(inv, "  per 10 m sample on surveyed sides: the game's walk agrees with the survey {0} of {1} ({2:0.0} %); walk ends along edges (a walk starting or stopping between samples): game {3}, survey {4}",
                sAgree, sAgree + sDis, 100.0 * sAgree / Math.Max(1, sAgree + sDis), ends, endsSurvey));
            // (ROADSALL) the surveyed walks not drawn, by cause; one that another road draws within 9 m of the same place is not missing
            var why = new[] { "drawn by the road beside it", "the inner side of a divided road (its median, or the walk across the road)", "a motorway, ramp or link", "a street the game gives no walk (class, name or country rule)", "the surveyed walk there is under 1 m or the rule left the kerb alone" };
            var tab = new double[5, 6]; var tsv = new StringBuilder("edge\ts\tside\tcls\twhy\tx\tz\tkm\n");
            foreach (var m in missAt)
            {
                int cx = Mathf.FloorToInt(m.p.x / 12f), cz = Mathf.FloorToInt(m.p.y / 12f); bool twin = false;
                for (int ix = cx - 1; ix <= cx + 1 && !twin; ix++) for (int iz = cz - 1; iz <= cz + 1 && !twin; iz++) if (drawnAt.TryGetValue((ix, iz), out var dl)) foreach (var q in dl) if ((q - m.p).sqrMagnitude < 81f) { twin = true; break; }
                int w = twin ? 0 : m.why; tab[w, m.cls] += m.km; tsv.AppendLine(string.Format(inv, "{0}\t{1:0}\t{2}\t{3}\t{4}\t{5:0.0}\t{6:0.0}\t{7:0.0000}", m.e, m.s, m.side, m.cls, w, m.p.x, m.p.y, m.km));
            }
            for (int w = 0; w < 5; w++) { double sum = 0; for (int c = 0; c < 6; c++) sum += tab[w, c]; log.AppendLine(string.Format(inv, "    surveyed, not drawn: {0}: {1:0} km (class 0-5: {2})", why[w], sum, string.Join(" / ", System.Linq.Enumerable.Select(System.Linq.Enumerable.Range(0, 6), c => tab[w, c].ToString("0", inv))))); }
            if (on) File.WriteAllText(Path.Combine(Environment.GetEnvironmentVariable("PSX_SW_DIR") ?? "sw", "walk_missing.tsv"), tsv.ToString());
            if (on) Census1c(map, log, inv);
        }

        /// <summary>(1c) what assumes a walk, with the switch ON: crosswalk ends, Uptown street-tree stations and the main
        /// streets' furniture sides where the planned walk is under 1 m.</summary>
        static void Census1c(CityMap map, StringBuilder log, IFormatProvider inv)
        {
            var trims = CityMeshes.ComputeTrims(map);
            // (INTEG-1221) each state's OWN crosswalks (DOT lays them only where the arm has a walk now): ends on no walk
            int cwEnds = 0, cwNoWalk = 0, cwNoWalkOff = 0, cwEndsOff = 0; var cwList = new List<string>(); var offEnds = new Dictionary<long, bool>(); var cwWhy = new SortedDictionary<string, int>();
            bool wasOn = CityMeshes.SurveyWalksOn;
            for (int st = 0; st < 2; st++)
            {
                CityMeshes.SurveyWalksOn = st == 1 ? wasOn : false; CityMeshes.Curbs3Reset(); CitySignals.DotReset();
                foreach (var c in CitySignals.Crosswalks(map, trims))
                {
                    var e = map.edges[c.edge];
                    for (int side = -1; side <= 1; side += 2)
                    {
                        bool no = CityMeshes.PlannedWalkW(map, e, side, c.sNear) < 1f;
                        long key = ((((long)c.edge << 1) | (e.b == c.node ? 1L : 0L)) << 1) | (side > 0 ? 1L : 0L);
                        if (st == 1)
                        {
                            cwEnds++; if (!no) continue; cwNoWalk++;
                            // (INTEG-2) why: the same end OFF, and what the walk was there
                            string why = !offEnds.TryGetValue(key, out bool offNo) ? "a crosswalk ON only (not laid OFF)"
                                       : offNo ? "no walk OFF either (same as today)" : "WALK OFF, NONE ON";
                            if (!cwWhy.ContainsKey(why)) cwWhy[why] = 0; cwWhy[why]++;
                            if (why.StartsWith("WALK") && cwList.Count < 80) cwList.Add(string.Format(inv, "    {0}: e{1} n{2} side {3} other-end arms {14} rural {15} cls {4} sNear {5:0.0} len {6:0.0} arms {7} ctl {8} today {9:0.0} planned {10:0.0} survey {11:0.0} ({12:0},{13:0})",
                                why, c.edge, c.node, side, e.cls, c.sNear, e.length, map.nodeEdges[c.node].Count, map.nodeControl != null && c.node < map.nodeControl.Length ? map.nodeControl[c.node] : -1,
                                CityMeshes.TodayWalkW(map, e, side), CityMeshes.PlannedWalkW(map, e, side, c.sNear), CityMeshes.SurveyAtForTools(map, e, side, c.sNear), map.nodes[c.node].x, map.nodes[c.node].y, map.nodeEdges[c.node == e.a ? e.b : e.a].Count, CityMeshes.SurveyRuralForTools(map, e)));
                        }
                        else { cwEndsOff++; if (no) cwNoWalkOff++; offEnds[key] = no; }
                    }
                }
            }
            CityMeshes.SurveyWalksOn = wasOn; CityMeshes.Curbs3Reset(); CitySignals.DotReset();
            log.AppendLine(string.Format(inv, "  crosswalk ends: OFF {0} of which {1} on no walk; ON {2} of which {3} on no walk", cwEndsOff, cwNoWalkOff, cwEnds, cwNoWalk));
            CityMeshes.SurveyKeepCountForTools(map, out int keepB, out int keepA);
            log.AppendLine(string.Format(inv, "  junction keep (today's walk within {0:0} m of a 3+-arm node): arm sides with a survey verdict and a walk today {1}; kept by the INTEG-2 rule (a surveyed walk on that side within {2:0} m) {3}", CityMeshes.SurveyJunctionKeepM, keepB, CityMeshes.SurveyKeepReachM, keepA));
            int trees = 0, treesNoWalk = 0, treesNoWalkOff = 0; double mainNoWalkM = 0, mainM = 0, mainNoWalkOffM = 0;
            foreach (var e in map.edges)
            {
                int dress = CityMeshes.StreetDressOf(map, e);
                if (dress == 0) continue;
                if (CityMeshes.StreetTreePlan(map, trims, e, out float lo, out float st, out int nT))
                    for (int k = 0; k < nT; k++)
                        for (int side = -1; side <= 1; side += 2)
                        {
                            trees++;
                            if (CityMeshes.PlannedWalkW(map, e, side, lo + (k + 0.5f) * st) < 1f) treesNoWalk++;
                            if (OffPlanned(map, e, side, lo + (k + 0.5f) * st) < 1f) treesNoWalkOff++;
                        }
                if (e.name != null && (e.name.EndsWith("Tryon Street") || e.name.EndsWith("Trade Street")))
                    for (int side = -1; side <= 1; side += 2)
                        for (float s = 5f; s < e.length; s += 10f) { mainM += 10f; if (CityMeshes.PlannedWalkW(map, e, side, s) < 1f) mainNoWalkM += 10f; if (OffPlanned(map, e, side, s) < 1f) mainNoWalkOffM += 10f; }
            }
            log.AppendLine(string.Format(inv, "  1c ON: crosswalk ends (both sides of every crosswalk arm) {0}: on no walk {1} (OFF {2}); Uptown street-tree stations (per side) {3}: on no walk {4} (OFF {7}); Tryon/Trade furniture sides {5:0} m: without a walk {6:0} m (OFF {8:0} m)",
                cwEnds, cwNoWalk, cwNoWalkOff, trees, treesNoWalk, mainM, mainNoWalkM, treesNoWalkOff, mainNoWalkOffM));
            foreach (var kv in cwWhy) log.AppendLine(string.Format(inv, "  crosswalk ends on no walk ON, by cause: {0}: {1}", kv.Key, kv.Value));
            log.AppendLine("  crosswalk ends on no walk ON (first 40):");
            foreach (var l in cwList) log.AppendLine(l);
        }

        static float OffPlanned(CityMap map, CityMap.Edge e, int side, float s)
        {
            bool was = CityMeshes.SurveyWalksOn; CityMeshes.SurveyWalksOn = false;
            try { return CityMeshes.PlannedWalkW(map, e, side, s); } finally { CityMeshes.SurveyWalksOn = was; }
        }
    }
}


