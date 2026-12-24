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
    /// PATCH-1: PSX_CITY_SURVEYPATCH ON | OFF at sample places (edit mode, tiles built live: PSX_TILECACHE=0). Batch:
    ///   Unity -batchmode -executeMethod PSXRacing.EditorTools.CityRefSpots.RunSurveyPatchShots
    ///   PSX_SP_DIR = out dir; PSX_SP_PLACES = tsv (id kind node x z r); PSX_SP_EYES=0: plan views only.
    /// Per place and state: the plan from above at the census plan view's frame (orthographic r*1.05, 1280x720, north up,
    /// PSX_SW_TOPY m up, default 40), a driver's eye from 32 m out on every arm (its inbound lane, looking at the node),
    /// and THE SURFACE AS A CAR READS IT: for every pair of arms a smooth path (a cubic from one arm's lane 35 m out,
    /// through the node, to the other's) read on the road collider every 0.25 m: rays without road, the largest step,
    /// and the vertical acceleration at 50 km/h (the height smoothed over 2.5 m, a car's wheelbase). And what stands
    /// on the patch (ON's outline, the same cells OFF): anything not road more than 0.2 m over the road.
    /// </summary>
    public static partial class CityRefSpots
    {
        public static void RunSurveyPatchShots() { int code = SurveyPatchShotsOnce(); if (Application.isBatchMode) EditorApplication.Exit(code); }
        static int SurveyPatchShotsOnce()
        {
            int code = 0; var inv = CultureInfo.InvariantCulture; var log = new StringBuilder();
            string dir = Environment.GetEnvironmentVariable("PSX_SP_DIR") ?? "sp", placesF = Environment.GetEnvironmentVariable("PSX_SP_PLACES");
            bool eyes = Environment.GetEnvironmentVariable("PSX_SP_EYES") != "0";
            Directory.CreateDirectory(dir);
            var go = new GameObject("~citySP");
            bool was = CityMeshes.SurveyPatchOn;
            try
            {
                var map = CityMap.Get(); PSXRacingBuilder.EnsureCityTextures();
                var world = go.AddComponent<CityWorld>(); world.EnsureRing(Vector3.zero, 0); world.DropAll();
                var places = new List<(string id, string kind, int node, Vector2 p, float r)>();
                foreach (var ln in File.ReadAllLines(placesF))
                {
                    var q = ln.Split('\t'); if (q.Length < 6 || q[0] == "id") continue;
                    places.Add((q[0], q[1], int.Parse(q[2], inv), new Vector2(float.Parse(q[3], inv), float.Parse(q[4], inv)), float.Parse(q[5], inv)));
                }
                Noon();
                // (PATCH-7) P7_HD=1: the driver's eye as the PC game draws it (PCLook: HD sets, mesh trees, occlusion, 1920 x 1080); the
                // plan views stay as they were (the survey is laid over them)
                bool pcPic = Environment.GetEnvironmentVariable("P7_HD") == "1", pcOn = false;
                void Eye(string name, Vector3 pos, Quaternion rot)
                {
                    if (!pcPic) { Shoot(dir, name, pos, rot, 0f, 1280, 720); return; }
                    if (!pcOn) { pcOn = true; PCLook.On(log); }
                    var cg = new GameObject("~pcCam"); var cam = cg.AddComponent<Camera>(); cam.transform.SetPositionAndRotation(pos, rot);
                    cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = new Color(0.72f, 0.78f, 0.86f); cam.nearClipPlane = 0.3f; cam.farClipPlane = FarM; cam.fieldOfView = FovDeg;
                    try { PCLook.Trees(cam, world); var tx = PCLook.Shot(cam, 1920, 1080); File.WriteAllBytes(Path.Combine(dir, name + ".png"), tx.EncodeToPNG()); UnityEngine.Object.DestroyImmediate(tx); }
                    finally { UnityEngine.Object.DestroyImmediate(cg); }
                }
                var polyOf = new Dictionary<int, List<Vector2>>();
                foreach (bool on in new[] { true, false })
                {
                    CityMeshes.SurveyPatchOn = on; CityMeshes.OnePaveReset();
                    string st = on ? "_on" : "_off";
                    log.AppendLine(on ? "== ON (PSX_CITY_SURVEYPATCH=1)" : "== OFF");
                    var clock = System.Diagnostics.Stopwatch.StartNew();
                    foreach (var pl in places)
                    {
                        int n = pl.node; var np = map.nodes[n];
                        float y = map.nodeY != null ? map.nodeY[n] : 0f;
                        world.EnsureRing(new Vector3(pl.p.x, y, pl.p.y), 1);
                        Physics.SyncTransforms();
                        if (RoadYAt(np, y + 5f, out float ry)) y = ry;
                        Shoot(dir, pl.id + st + "_top", new Vector3(pl.p.x, y + SwTopY(), pl.p.y), Quaternion.Euler(90f, 0f, 0f), pl.r * 1.05f, 1280, 720);
                        var b = JunctionSurfaces.AtNode(n);
                        bool patched = b != null && b.survey;
                        if (on)
                        {
                            log.AppendLine(string.Format(inv, "{0} {1} n{2}: {3}", pl.id, pl.kind, n, patched ? "PATCHED " + (CityMeshes.SpInfo.TryGetValue(n, out var inf) ? inf : "") : "old builder" + (b != null ? " (" + b.name + ")" : "") + (CityMeshes.SpWhy.TryGetValue(n, out var wy) ? ": " + wy : "")));
                            if (CityMeshes.SpDiag.TryGetValue(n, out var dg)) log.Append(dg);
                            if (patched)
                                foreach (var jn in CitySignals.All(map, world.NodeTrims))
                                    if (jn.approaches != null)
                                        foreach (var ap in jn.approaches)
                                            if (ap.node == n && b.rowOf.TryGetValue(ap.edge, out float rw2))
                                            { var ee = map.edges[ap.edge]; float dd = ee.a == n ? ap.sStop : ee.length - ap.sStop; log.AppendLine(string.Format(inv, "  bar e{0}: {1:0.0} m from the node, row {2:0.0} m, signal {3}, ctl {4} -> {5}", ap.edge, dd, rw2, jn.signal, ap.ctl, (jn.signal || ap.ctl == 2) ? (dd < rw2 ? "drawn on the patch" : "on its ribbon") : "no bar")); }
                            if (patched) { var poly = new List<Vector2>(); foreach (var q in b.res.outline) poly.Add(q + b.origin); polyOf[n] = poly; }
                        }
                        // the arms: out direction, a lane point 32 m / 35 m out (the inbound lane's side)
                        var arms = new List<(CityMap.Edge e, Vector2 dir)>();
                        foreach (int ei in map.nodeEdges[n]) { var e = map.edges[ei]; if (e.a == e.b || e.length < 6f) continue; arms.Add((e, e.a == n ? e.TangentAt(0f) : -e.TangentAt(e.length))); }
                        Vector2 Lane(CityMap.Edge e, float dOut, bool inbound, out Vector2 tangentIn)
                        {
                            bool fwd = e.a == n; float d = Mathf.Min(dOut, e.length - 1f); float s = fwd ? d : e.length - d;
                            var tOut = fwd ? e.TangentAt(s) : -e.TangentAt(s); tangentIn = -tOut;
                            var travel = inbound ? -tOut : tOut; var right = new Vector2(travel.y, -travel.x);
                            float lane = e.oneway ? 0f : Mathf.Min(1.8f, e.width * 0.22f);
                            return e.PointAt(s) + right * lane;
                        }
                        if (eyes)
                            for (int k = 0; k < arms.Count; k++)
                            {
                                var ep = Lane(arms[k].e, 32f, true, out _);
                                RoadYAt(ep, y + 5f, out float ey);
                                var eye = new Vector3(ep.x, ey + 1.15f, ep.y); var look = new Vector3(np.x, y + 0.2f, np.y);
                                Eye(pl.id + st + "_eye" + k, eye, Quaternion.LookRotation(look - eye));
                                if (pcPic && arms[k].e.length > 20f)
                                {   // and 15 m out, where a driver sees the corner's edge and the lines ahead of him
                                    var e2 = Lane(arms[k].e, 15f, true, out _); RoadYAt(e2, y + 5f, out float y2); var ey2 = new Vector3(e2.x, y2 + 1.15f, e2.y);
                                    Eye(pl.id + st + "_near" + k, ey2, Quaternion.LookRotation(new Vector3(np.x, y + 0.1f, np.y) - ey2));
                                }
                            }
                        // the surface as a car reads it
                        for (int i = 0; i < arms.Count; i++)
                            for (int j = 0; j < arms.Count; j++)
                            {
                                if (i == j || (arms[i].e.oneway && arms[i].e.a == n) || (arms[j].e.oneway && arms[j].e.b == n)) continue;
                                if (Vector2.Dot(arms[i].dir, arms[j].dir) > 0.2f && arms.Count > 3) continue;   // a U-ish turn: not a path a car takes at 50
                                var P0 = Lane(arms[i].e, 35f, true, out var T0); var P1 = Lane(arms[j].e, 35f, false, out var T1);
                                T1 = -T1;   // out along j
                                float chord = (P1 - P0).magnitude;
                                var hs = new List<float>(); int gaps = 0; float step = 0f; float prev = float.NaN;
                                int N = Mathf.CeilToInt(chord * 1.3f / 0.25f);
                                var pts = new List<Vector2>(N + 1);
                                for (int k = 0; k <= N; k++)
                                {
                                    float u = k / (float)N, u2 = u * u, u3 = u2 * u;
                                    pts.Add((2f * u3 - 3f * u2 + 1f) * P0 + (u3 - 2f * u2 + u) * T0 * chord + (-2f * u3 + 3f * u2) * P1 + (u3 - u2) * T1 * chord);
                                }
                                // resample to 0.25 m along the path
                                var path = new List<Vector2> { pts[0] }; float acc = 0f;
                                for (int k = 1; k < pts.Count; k++) { acc += (pts[k] - pts[k - 1]).magnitude; if (acc >= 0.25f) { path.Add(pts[k]); acc = 0f; } }
                                foreach (var q in path)
                                {
                                    if (!RoadYAt(q, y + 5f, out float h)) { gaps++; hs.Add(float.NaN); prev = float.NaN; continue; }
                                    if (!float.IsNaN(prev)) step = Mathf.Max(step, Mathf.Abs(h - prev));
                                    prev = h; hs.Add(h);
                                }
                                // vertical acceleration at 50 km/h: heights smoothed over 2.5 m (11 readings), second difference over 1 m
                                float v = 50f / 3.6f, worstA = 0f; int at = -1;
                                var sm = new float[hs.Count];
                                for (int k = 0; k < hs.Count; k++)
                                {
                                    float s = 0f; int c = 0;
                                    for (int q = k - 5; q <= k + 5; q++) if (q >= 0 && q < hs.Count && !float.IsNaN(hs[q])) { s += hs[q]; c++; }
                                    sm[k] = c == 11 ? s / c : float.NaN;
                                }
                                for (int k = 4; k + 4 < sm.Length; k++)
                                {
                                    if (float.IsNaN(sm[k - 4]) || float.IsNaN(sm[k]) || float.IsNaN(sm[k + 4])) continue;
                                    float a = v * v * (sm[k + 4] - 2f * sm[k] + sm[k - 4]) / (1f * 1f);
                                    if (Mathf.Abs(a) > Mathf.Abs(worstA)) { worstA = a; at = k; }
                                }
                                var wa = at >= 0 ? path[at] : Vector2.zero;
                                log.AppendLine(string.Format(inv, "  {0}{1} path e{2}->e{3}: {4} readings, {5} without road, largest step {6:0.000} m, vertical acc at 50 km/h {7:+0.00;-0.00} g at {8:0.0} m from the node",
                                    pl.id, st, arms[i].e.index, arms[j].e.index, path.Count, gaps, step, worstA / 9.81f, (wa - np).magnitude));
                            }
                        // what stands on the patch
                        if (polyOf.TryGetValue(n, out var pp))
                        {
                            int cells = 0, stand = 0; var names = new Dictionary<string, int>();
                            for (float x = -45f; x <= 45f; x += 0.5f)
                                for (float z = -45f; z <= 45f; z += 0.5f)
                                {
                                    var q = np + new Vector2(x, z);
                                    if (!JunctionOutline.InPoly(pp, q)) continue;
                                    if (!RoadYAt(q, y + 5f, out float rq)) continue;
                                    cells++;
                                    if (Physics.Raycast(new Vector3(q.x, rq + 30f, q.y), Vector3.down, out var h, 60f, ~0, QueryTriggerInteraction.Ignore)
                                        && h.collider.gameObject.layer != CityWorld.RoadLayer && h.point.y > rq + 0.2f)
                                    { stand++; string nm = h.collider.name; names.TryGetValue(nm, out int c); names[nm] = c + 1; }
                                }
                            var sb = new StringBuilder(); foreach (var kv in names) sb.Append($" {kv.Key} x{kv.Value};");
                            log.AppendLine(string.Format(inv, "  {0}{1} standing on the patch's outline: {2} of {3} cells{4}", pl.id, st, stand, cells, sb));
                        }
                        world.DropAll();
                    }
                    log.AppendLine(string.Format(inv, "  ({0} places in {1:0} s)", places.Count, clock.Elapsed.TotalSeconds));
                    if (on)
                    {
                        var s = new StringBuilder("  SURVEY PATCH, whole city: patched");
                        for (int k = 0; k < CityMeshes.SpTaken.Length; k++) s.Append($" {CityMeshes.SpKindOf(k)} {CityMeshes.SpTaken[k]};");
                        s.Append(string.Format(inv, " solved in {0:0.0} s (of it the fill {2:0.0} s); arms whose row stands at the disc edge (not steady): {1}", CityMeshes.SpMs / 1000.0, CityMeshes.SpAtEdge, CityMeshes.SpFillMs / 1000.0));
                        s.Append(string.Format(inv, "; at the patched nodes: {0} stop lines ({1} inside a patch, beyond the ribbon), {2} crosswalks ({3} reaching into a patch); glyph pieces drawn on patches so far {4} (skipped {5}), stop bars drawn on patches {7}; hold-paint {6}", CityMeshes.JoStops, CityMeshes.JoStopsInside, CityMeshes.JoWalks, CityMeshes.JoWalksInside, CityMeshes.SpGlyphPieces, CityMeshes.SpGlyphSkipped, CityMeshes.SpHoldPaint ? "ON" : "off", CityMeshes.SpBars));
                        s.Append(string.Format(inv, "; rows held before a stop line or paint: {0} ({1} with only the ribbon clear); rows met square without a blend: {2} (largest {3:0.00} m)", CityMeshes.SpCapped, CityMeshes.SpCapRelaxed, CityMeshes.SpJogs, CityMeshes.SpJogMax));
                        log.AppendLine(s.ToString());
                        foreach (var kv in CityMeshes.SpFallback) log.AppendLine($"    fallback [{kv.Key}] {kv.Value}   e.g. {(CityMeshes.SpExample.TryGetValue(kv.Key, out var ex) ? ex : "")}");
                        int tris = 0, nb = 0; foreach (var bb in JunctionSurfaces.All) if (bb.survey && bb.Solved) { tris += bb.res.tris.Count / 3; nb++; }
                        foreach (var kv in CityMeshes.SpDiag) log.Append("  [diag n" + kv.Key + "]\n" + kv.Value);
                        log.AppendLine($"  patches {nb}, fill triangles {tris} ({(nb > 0 ? tris / (float)nb : 0f):0.0} a patch)");
                        // every patched node, for the tables
                        var all = new StringBuilder("node\tkind\tx\tz\tinfo\n");
                        foreach (var bb in JunctionSurfaces.All) if (bb.survey && bb.Solved) { var p = map.nodes[bb.ownerNode]; all.Append(string.Format(inv, "{0}\t{1}\t{2:0.0}\t{3:0.0}\t{4}\n", bb.ownerNode, CityMeshes.SpKindOf(bb.surveyKind), p.x, p.y, CityMeshes.SpInfo.TryGetValue(bb.ownerNode, out var ii) ? ii : "")); }
                        File.WriteAllText(Path.Combine(dir, "sp_patched.tsv"), all.ToString());
                    }
                    File.WriteAllText(Path.Combine(dir, "sp_report.txt"), log.ToString());
                }
                log.AppendLine("SP OK");
            }
            catch (Exception ex) { log.AppendLine("SP FAILED " + ex); Debug.LogException(ex); code = 1; }
            finally
            {
                CityMeshes.SurveyPatchOn = was; CityMeshes.OnePaveReset();
                UnityEngine.Object.DestroyImmediate(go);
            }
            File.WriteAllText(Path.Combine(dir, "sp_report.txt"), log.ToString());
            Debug.Log("[SP]\n" + log);
            return code;
        }

        static bool RoadYAt(Vector2 p, float yHint, out float y)
        {
            y = 0f;
            if (!Physics.Raycast(new Vector3(p.x, yHint + 30f, p.y), Vector3.down, out var h, 80f, 1 << CityWorld.RoadLayer, QueryTriggerInteraction.Ignore)) return false;
            y = h.point.y; return true;
        }
    }
}
