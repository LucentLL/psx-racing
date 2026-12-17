using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// TREES-1217 ON THE STAGES: (1) the scenes as they stand (RunOld: the pack's conifers), (2) each stage built again
    /// and seen from the same eyes (BuildAndShoot: the owner's round-2 conifers, and the same scene's crossed cards),
    /// with a census of every trunk beside the road whose foot hangs in the air, and the owner's slide 8.
    ///   PSX_T1217_STAGES=ChimneyRock,BeechGap,MtMitchell,LakeLure   PSX_T1217_NOBUILD=1 (shoot only)
    /// Output: Screenshots/trees1217/stage_*.png, stage_log_&lt;old|new&gt;.txt, eyes.txt
    /// </summary>
    public static class Trees1217Stage
    {
        static string Dir => Path.Combine(Directory.GetParent(Application.dataPath).FullName, "Screenshots", "trees1217");
        static string[] Stages => (System.Environment.GetEnvironmentVariable("PSX_T1217_STAGES") ?? "ChimneyRock,BeechGap,MtMitchell,LakeLure").Split(',');

        public static void RunOld() => Exit(Pass("old", false));
        public static void Swap() => Exit(Pass("swap", false));
        /// <summary>White pine and hemlock at their own sites, pack | owner's, beside the beeches, and the high stage's spruce and fir.</summary>
        public static void Species()
        {
            Directory.CreateDirectory(Dir);
            var log = new StringBuilder("TREES-1217 SPECIES " + System.DateTime.Now.ToString("yyyy-MM-dd HH:mm") + "\n"); int code = 0;
            try
            {
                if (PSXRacingBuilder.HasPsxLit()) PSXRacingBuilder.RepairPackNeedles();
                foreach (var (stage, sp) in new[] { ("BeechGap", "EasternWhitePine"), ("BeechGap", "EasternHemlock"), ("MtMitchell", "RedSpruce"), ("MtMitchell", "FraserFir") })
                {
                    TrackCatalog.TrackDef def = null; foreach (var d in TrackCatalog.Scened) if (d.id == stage) def = d;
                    if (!PSXScreenshotTool.Open(def, out var cam, out var player)) continue;
                    var forest = Object.FindAnyObjectByType<MeshForest>(); var path = Object.FindAnyObjectByType<TrackPath>(); var dress = Object.FindAnyObjectByType<SeasonDress>(); var sun = NightLookShots.FindSun();
                    var output = Object.FindAnyObjectByType<PSXCameraOutput>(); if (output != null) output.height = 1080;
                    int n = path.Count; var score = new float[n]; var first = new Vector3[n];
                    for (int i = 0; i < forest.inst.Length; i++)
                    {
                        var vr = forest.variants[(int)forest.instScaleVar[i].y];
                        if (vr == null || !vr.conifer || vr.leafDress == null || vr.leafDress[2] == null || vr.leafDress[2].name != "NM_Fir_Needles_" + sp || vr.height * forest.instScaleVar[i].x < 12f) continue;
                        Vector3 p = forest.inst[i];
                        for (int w = 20; w < n - 40; w += 3)
                        {
                            var q = path.GetPoint(w); float dx = p.x - q.x, dz = p.z - q.z; float d2 = dx * dx + dz * dz;
                            if (d2 < 81f || d2 > 34f * 34f) continue;
                            var f = path.GetPoint(w + 2) - q; float along = (dx * f.x + dz * f.z) / Mathf.Max(0.1f, new Vector2(f.x, f.z).magnitude);
                            if (along < 8f) continue;
                            score[w] += 1f; first[w] += p;
                        }
                    }
                    int at = 20; for (int w = 0; w < n; w++) if (score[w] > score[at]) at = w;
                    if (score[at] < 1f) { log.Append(sp + ": none near the road\n"); continue; }
                    var aim = first[at] / score[at]; var p0 = path.GetPoint(at);
                    var eye = p0 + Vector3.up * 1.7f; var rot = Quaternion.LookRotation(Vector3.ProjectOnPlane(aim - p0, Vector3.up).normalized + Vector3.up * 0.16f);
                    if (player != null) player.transform.position = p0 - Vector3.ProjectOnPlane(aim - p0, Vector3.up).normalized * 60f;
                    log.Append($"{stage} {sp}: {score[at]:0} within 34 m ahead of wp {at}\n");
                    foreach (string mode in new[] { "pack", "own" })
                    {
                        if (mode == "own")
                        {
                            foreach (var v in forest.variants) if (v != null) PSXRacingBuilder.SwapConifer(v);
                            // (the forest's GPU lists hold the meshes of the variants: the component starts again)
                            var go = forest.gameObject; var copy = Object.Instantiate(go, go.transform.parent); Object.DestroyImmediate(go); forest = copy.GetComponent<MeshForest>();
                        }
                        RaceHandoff.CalendarDay = 0; TimeOfDay.Apply(TimeOfDay.Noon, sun);
                        var globals = Object.FindAnyObjectByType<PSXGlobals>(); if (globals != null) globals.Apply();
                        if (dress != null) dress.Apply((int)Season.Summer);
                        cam.transform.SetPositionAndRotation(eye, rot); SunShadows.RenderFor(cam);
                        MeshForest.MeshTreesOn = true; forest.DrawNow(cam);
                        PSXScreenshotTool.ShotAs(cam, $"trees1217/species_{sp}_{mode}", eye, rot);
                    }
                }
            }
            catch (System.Exception e) { log.Append("EXCEPTION " + e + "\n"); code = 1; }
            File.WriteAllText(Path.Combine(Dir, "species_log.txt"), log.ToString()); Debug.Log(log.ToString());
            Exit(code);
        }
        public static void BuildAndShoot() => Exit(Pass("new", System.Environment.GetEnvironmentVariable("PSX_T1217_NOBUILD") != "1"));
        static void Exit(int code) { if (Application.isBatchMode) EditorApplication.Exit(code); }

        static int Pass(string tag, bool build)
        {
            Directory.CreateDirectory(Dir);
            var log = new StringBuilder("TREES-1217 STAGES " + tag + " " + System.DateTime.Now.ToString("yyyy-MM-dd HH:mm") + "\n");
            int code = 0;
            foreach (var id in Stages)
            {
                try
                {
                    TrackCatalog.TrackDef def = null;
                    foreach (var d in TrackCatalog.Scened) if (d.id == id) def = d;
                    if (def == null) { log.Append("no venue " + id + "\n"); code = 1; continue; }
                    if (build)
                    {
                        var t0 = System.DateTime.Now;
                        PSXRacingBuilder.BuildOneForLab(def);
                        string blog = Path.Combine(Path.GetDirectoryName(Application.dataPath), "PSXRacing_lab_build_log.txt");
                        if (File.Exists(blog)) File.Copy(blog, Path.Combine(Dir, "buildlog_" + id + ".txt"), true);
                        log.Append($"built {id} in {(System.DateTime.Now - t0).TotalMinutes:0.0} min\n");
                        AssetDatabase.SaveAssets();
                    }
                    Shoot(def, tag, log);
                }
                catch (System.Exception e) { log.Append(id + " EXCEPTION " + e + "\n"); Debug.LogException(e); code = 1; }
                File.WriteAllText(Path.Combine(Dir, "stage_log_" + tag + ".txt"), log.ToString());
            }
            Debug.Log(log.ToString());
            return code;
        }

        static string MeshName(MeshForest f, int v) { var m = f.variants[v] != null ? f.variants[v].lods[0] : null; return m != null ? m.name : "v" + v; }

        static void Shoot(TrackCatalog.TrackDef def, string tag, StringBuilder log)
        {
            if (!PSXScreenshotTool.Open(def, out var cam, out var player)) { log.Append(def.id + ": scene did not open\n"); return; }
            var output = Object.FindFirstObjectByType<PSXCameraOutput>();
            if (output != null) output.height = 1080;
            TexturePrefs.Enhanced = true;
            var forest = Object.FindAnyObjectByType<MeshForest>();
            var path = Object.FindFirstObjectByType<TrackPath>();
            var dress = Object.FindAnyObjectByType<SeasonDress>();
            var sun = NightLookShots.FindSun();
            if (forest == null || path == null) { log.Append(def.id + ": no forest or path\n"); return; }
            if (tag == "swap") { int k = 0; foreach (var v in forest.variants) if (v != null && PSXRacingBuilder.SwapConifer(v)) k++; log.Append($"{def.id}: {k} conifer forms swapped to the owner's\n"); }
            Physics.SyncTransforms();
            int n = path.Count;

            // ---- the road's cells, then every plant beside it ----
            var grid = new Dictionary<long, List<int>>();
            long Key(float x, float z) => ((long)Mathf.FloorToInt(x / 32f) << 32) ^ (uint)Mathf.FloorToInt(z / 32f);
            for (int i = 0; i < n; i++) { var p = path.GetPoint(i); long k = Key(p.x, p.z); if (!grid.TryGetValue(k, out var l)) grid[k] = l = new List<int>(); l.Add(i); }
            int Near(Vector3 p, out float dist)
            {
                int best = -1; float bd = float.MaxValue;
                for (int dz = -1; dz <= 1; dz++) for (int dx = -1; dx <= 1; dx++)
                        if (grid.TryGetValue(Key(p.x + dx * 32f, p.z + dz * 32f), out var l))
                            foreach (int i in l) { var q = path.GetPoint(i); float d = (q.x - p.x) * (q.x - p.x) + (q.z - p.z) * (q.z - p.z); if (d < bd) { bd = d; best = i; } }
                dist = Mathf.Sqrt(bd);
                return best;
            }
            var conifers = new int[n]; var snags = new Dictionary<string, int>();
            int conN = 0, asked = 0; var air = new List<(float gap, int wp, Vector3 pos, string what, bool right)>();
            var air2 = new Dictionary<string, int>();
            for (int i = 0; i < forest.inst.Length; i++)
            {
                int v = (int)forest.instScaleVar[i].y;
                var vr = v >= 0 && v < forest.variants.Length ? forest.variants[v] : null;
                if (vr == null) continue;
                string nm = MeshName(forest, v);
                bool con = vr.conifer;
                bool woody = con || nm.Contains("beech_tree") || nm.Contains("maple_bush") || nm.Contains("cherry") || nm.Contains("Poplar");
                if (!woody) continue;
                if (con) { conN++; snags[nm] = (snags.TryGetValue(nm, out int c) ? c : 0) + 1; }
                var pos = forest.transform.localToWorldMatrix.MultiplyPoint3x4((Vector3)forest.inst[i]);
                int wp = Near(pos, out float dist);
                if (wp < 0 || dist > 30f) continue;
                if (con && dist < 26f) conifers[wp]++;
                if (dist > 16f) continue;
                // the foot: the highest ground no more than a metre over it
                asked++;
                float best = float.NegativeInfinity;
                foreach (var h in Physics.RaycastAll(pos + Vector3.up * 1.2f, Vector3.down, 6f, ~0, QueryTriggerInteraction.Ignore))
                {
                    if (h.collider.attachedRigidbody != null) continue;
                    string hn = h.collider.name;
                    if (hn.Contains("Trunk") || hn.Contains("Tree") || hn.Contains("Rail") || hn.Contains("Fence")) continue;
                    best = Mathf.Max(best, h.point.y);
                }
                float gap = float.IsNegativeInfinity(best) ? 9f : pos.y - best;
                if (gap < 0.35f) continue;
                var q0 = path.GetPoint(wp); var q1 = path.GetPoint(Mathf.Min(n - 1, wp + 1));
                bool right = Vector3.Cross(Vector3.up, q1 - q0).x * (pos.x - q0.x) + Vector3.Cross(Vector3.up, q1 - q0).z * (pos.z - q0.z) > 0f;
                air.Add((gap, wp, pos, nm, right));
                string cls = con ? "conifer" : nm.Contains("maple_bush") || nm.Contains("cherry") ? "bush" : nm.Contains("beech_tree_00") ? "young beech" : "canopy tree";
                air2[cls] = (air2.TryGetValue(cls, out int c2) ? c2 : 0) + 1;
            }
            air.Sort((a, b) => b.gap.CompareTo(a.gap));
            log.Append($"\n{def.id} {tag}: {forest.inst.Length} plants, {conN} conifer models (built {MeshForest.ConiferModelsBuilt}); trunks within 16 m of the road's centre {asked}, FOOT IN THE AIR by 0.35 m or more {air.Count}");
            foreach (var kv in air2) log.Append($", {kv.Key} {kv.Value}");
            log.Append("\n  conifers:"); foreach (var kv in snags) log.Append($" {kv.Key} {kv.Value};");
            log.Append('\n');
            for (int i = 0; i < Mathf.Min(8, air.Count); i++) log.Append($"  {air[i].gap:0.0} m: {air[i].what} at wp {air[i].wp} ({air[i].wp * path.spacing / 1000f:0.00} km, {(air[i].right ? "right" : "left")}) ({air[i].pos.x:0.0}, {air[i].pos.y:0.0}, {air[i].pos.z:0.0})\n");

            // ---- the eyes: chosen once (old), then the same ----
            string eyesPath = Path.Combine(Dir, "eyes_" + def.id + ".txt");
            var eyes = new List<(string name, int wp)>();
            if (tag == "old" || !File.Exists(eyesPath))
            {
                int at = -1, sum = -1;
                for (int i = 40; i < n - 60; i += 4)
                {
                    int s = 0; for (int k = 2; k < 40 && i + k < n; k++) s += conifers[i + k];
                    if (s > sum) { sum = s; at = i; }
                }
                if (at >= 0) eyes.Add(("conifers", at));
                // slide 8: a red bush in front of a cut on the right, 1 to 3 km in (0'57 on the clock)
                if (def.id == "ChimneyRock")
                {
                    foreach (var a in air) if (a.right && a.what.Contains("maple_bush") && a.wp * path.spacing > 900f && a.wp * path.spacing < 3200f) { eyes.Add(("slide8", Mathf.Max(0, a.wp - Mathf.RoundToInt(11f / path.spacing)))); break; }
                    if (eyes.Count < 2 && air.Count > 0) eyes.Add(("slide8", Mathf.Max(0, air[0].wp - Mathf.RoundToInt(11f / path.spacing))));
                }
                else if (air.Count > 0) eyes.Add(("floating", Mathf.Max(0, air[0].wp - Mathf.RoundToInt(11f / path.spacing))));
                var sb = new StringBuilder(); foreach (var e in eyes) sb.Append(e.name + " " + e.wp + "\n");
                File.WriteAllText(eyesPath, sb.ToString());
            }
            else foreach (var line in File.ReadAllLines(eyesPath)) { var p = line.Split(' '); if (p.Length == 2) eyes.Add((p[0], int.Parse(p[1]))); }

            void Look(Vector3 eye, Quaternion rot, int season)
            {
                RaceHandoff.CalendarDay = 0;
                TimeOfDay.Apply(TimeOfDay.Noon, sun);
                var globals = Object.FindAnyObjectByType<PSXGlobals>();
                if (globals != null) globals.Apply();
                NightGlow.PreviewAll(false);
                if (dress != null) dress.Apply(season);
                cam.transform.SetPositionAndRotation(eye, rot);
                SunShadows.RenderFor(cam);
                MeshForest.MeshTreesOn = true; forest.DrawNow(cam);
            }
            // SCOUT: the red bushes in the air on the right of the road, each from a chase car's eye (which one is slide 8?)
            if (System.Environment.GetEnvironmentVariable("PSX_T1217_SCOUT") == "1")
            {
                int k = 0, lastWp = -99;
                air.Sort((a, b) => a.wp.CompareTo(b.wp));
                foreach (var a in air)
                {
                    float km = a.wp * path.spacing / 1000f;
                    if (!a.right || !a.what.Contains("maple_bush") || a.gap > 5f || km < 0.5f || a.wp - lastWp < 4 || k >= 40) continue;
                    lastWp = a.wp; k++;
                    int w0 = Mathf.Max(0, a.wp - Mathf.RoundToInt(9f / path.spacing));
                    var s0 = path.GetPoint(w0); var s1 = path.GetPoint(Mathf.Min(n - 1, w0 + Mathf.Max(1, Mathf.RoundToInt(8f / path.spacing))));
                    var f0 = Vector3.ProjectOnPlane(s1 - s0, Vector3.up).normalized;
                    var ey = s0 + Vector3.up * 1.9f + Vector3.Cross(Vector3.up, f0) * 1.6f;
                    var rr = Quaternion.LookRotation(Quaternion.AngleAxis(12f, Vector3.up) * f0 + Vector3.up * 0.05f);
                    if (player != null) player.transform.position = s0 - f0 * 60f;
                    Look(ey, rr, (int)Season.Fall);
                    PSXScreenshotTool.ShotAs(cam, $"trees1217/scout/{def.id}_{k:00}_wp{a.wp}", ey, rr);
                    log.Append($"  scout {k}: {a.what} {a.gap:0.0} m in the air at {km:0.00} km\n");
                }
                return;
            }
            foreach (var e in eyes)
            {
                // "chaseN <wp>": the scout's eye at the plant at that waypoint (slide 8's places, OLD = the scout's frame)
                if (e.name.StartsWith("chase"))
                {
                    int w0 = Mathf.Max(0, e.wp - Mathf.RoundToInt(9f / path.spacing));
                    var s0 = path.GetPoint(w0); var s1 = path.GetPoint(Mathf.Min(n - 1, w0 + Mathf.Max(1, Mathf.RoundToInt(8f / path.spacing))));
                    var f0 = Vector3.ProjectOnPlane(s1 - s0, Vector3.up).normalized;
                    var ey = s0 + Vector3.up * 1.9f + Vector3.Cross(Vector3.up, f0) * 1.6f;
                    var rr = Quaternion.LookRotation(Quaternion.AngleAxis(12f, Vector3.up) * f0 + Vector3.up * 0.05f);
                    if (player != null) player.transform.position = s0 - f0 * 60f;
                    Look(ey, rr, (int)Season.Fall);
                    PSXScreenshotTool.ShotAs(cam, $"trees1217/stage_{def.id}_{e.name}_wp{e.wp}_{tag}", ey, rr);
                    continue;
                }
                var p0 = path.GetPoint(e.wp); var p1 = path.GetPoint(Mathf.Min(n - 1, e.wp + Mathf.Max(1, Mathf.RoundToInt(8f / path.spacing))));
                var fwd = Vector3.ProjectOnPlane(p1 - p0, Vector3.up).normalized;
                var eye = p0 + Vector3.up * 1.7f + Vector3.Cross(Vector3.up, fwd) * 1.6f;
                var rot = Quaternion.LookRotation(Quaternion.AngleAxis(e.name == "conifers" ? 0f : 24f, Vector3.up) * fwd + Vector3.up * 0.07f);
                if (player != null) player.transform.position = p0 - fwd * 60f;
                foreach (int season in e.name == "conifers" ? new[] { (int)Season.Summer, (int)Season.Winter } : new[] { (int)Season.Fall })
                {
                    foreach (bool models in tag != "old" && e.name == "conifers" ? new[] { true, false } : new[] { true })
                    {
                        MeshForest.ConiferModelsLive = models;
                        Look(eye, rot, season);
                        PSXScreenshotTool.ShotAs(cam, $"trees1217/stage_{def.id}_{e.name}_{(season == (int)Season.Winter ? "winter" : season == (int)Season.Fall ? "fall" : "summer")}_{(models ? tag : "cards")}", eye, rot);
                    }
                    MeshForest.ConiferModelsLive = true;
                }
                if (e.name != "conifers") continue;
                // the cost of a frame here: summer, 1920x1080, the render waited for
                Look(eye, rot, (int)Season.Summer);
                var rt = new RenderTexture(1920, 1080, 24, RenderTextureFormat.ARGB32); var was = cam.targetTexture; cam.targetTexture = rt;
                var px = new Texture2D(1, 1, TextureFormat.RGBA32, false);
                var ms = new List<double>();
                for (int i = 0; i < 44; i++)
                {
                    var sw = System.Diagnostics.Stopwatch.StartNew();
                    forest.DrawNow(cam); cam.Render();
                    RenderTexture.active = rt; px.ReadPixels(new Rect(0, 0, 1, 1), 0, 0); px.Apply(); RenderTexture.active = null;
                    if (i >= 4) ms.Add(sw.Elapsed.TotalMilliseconds);
                }
                ms.Sort();
                MeshForest.StatsOn = true; MeshForest.StatsReset();
                for (int i = 0; i < 12; i++) { forest.DrawNow(cam); cam.Render(); }
                UnityEngine.Rendering.AsyncGPUReadback.WaitAllRequests();
                int sf = Mathf.Max(1, MeshForest.StatFrames);
                log.Append($"  COST at wp {e.wp}: median {ms[ms.Count / 2]:0.00} ms, best quarter {ms[ms.Count / 4]:0.00}; {MeshForest.SumTris / sf / 1e6:0.00} M tris, {MeshForest.SumPlants / sf:0} plants; buffers {forest.GpuBytes / 1048576f:0} MB; {MeshForest.StatsBreakdown()}\n");
                MeshForest.StatsOn = false;
                cam.targetTexture = was; Object.DestroyImmediate(rt); Object.DestroyImmediate(px);
            }
        }
    }
}
