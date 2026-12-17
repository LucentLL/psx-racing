using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// CODEXTREES-1217: Codex's revised mountain conifers judged in the game's light, species by species, in the standing
    /// stage scenes: the model there now (the pack's) | Codex's (swapped in memory, PSXRacingBuilder.SwapConifer), from the
    /// road at 15, 40 and 100 m from the same trees, noon and low sun, summer. White pine and hemlock on Little Switzerland
    /// (Beech Gap if none stand by its road), red spruce and Fraser fir on Mount Mitchell.
    ///   -executeMethod PSXRacing.EditorTools.CodexTreesShots.Stages
    /// Output: Screenshots/codextrees/&lt;species&gt;_&lt;d&gt;m_&lt;noon|low&gt;_&lt;pack|own&gt;.png, log.txt (triangles per form, pack | own)
    /// </summary>
    public static class CodexTreesShots
    {
        static string Dir => Path.Combine(Directory.GetParent(Application.dataPath).FullName, "Screenshots", "codextrees");
        static long Tris(Mesh m) { if (m == null) return 0; long t = 0; for (int s = 0; s < m.subMeshCount; s++) t += m.GetIndexCount(s) / 3; return t; }

        public static void Stages()
        {
            Directory.CreateDirectory(Dir);
            var log = new StringBuilder("CODEXTREES-1217 " + System.DateTime.Now.ToString("yyyy-MM-dd HH:mm") + "\n"); int code = 0;
            var pending = new List<string> { "EasternWhitePine", "EasternHemlock", "RedSpruce", "FraserFir" };
            var sites = new[] { ("LittleSwitzerland", new[] { "EasternWhitePine", "EasternHemlock" }), ("MtMitchell", new[] { "RedSpruce", "FraserFir" }), ("BeechGap", new[] { "EasternWhitePine", "EasternHemlock", "RedSpruce", "FraserFir" }) };
            try
            {
                if (PSXRacingBuilder.HasPsxLit()) PSXRacingBuilder.RepairPackNeedles();
                foreach (var (stage, want) in sites)
                {
                    var here = new List<string>(); foreach (var s in want) if (pending.Contains(s)) here.Add(s);
                    if (here.Count == 0) continue;
                    var only = System.Environment.GetEnvironmentVariable("PSX_CX_STAGES"); if (!string.IsNullOrEmpty(only) && System.Array.IndexOf(only.Split(','), stage) < 0) continue;
                    TrackCatalog.TrackDef def = null; foreach (var d in TrackCatalog.Scened) if (d.id == stage) def = d;
                    if (def == null || !PSXScreenshotTool.Open(def, out var cam, out var player)) { log.Append(stage + ": did not open\n"); continue; }
                    var forest = Object.FindAnyObjectByType<MeshForest>(); var path = Object.FindAnyObjectByType<TrackPath>(); var dress = Object.FindAnyObjectByType<SeasonDress>(); var sun = NightLookShots.FindSun();
                    var output = Object.FindAnyObjectByType<PSXCameraOutput>(); if (output != null) output.height = 1080;
                    if (forest == null || path == null) { log.Append(stage + ": no forest / path\n"); continue; }
                    int n = path.Count;
                    // the eyes: per species, the road point with the most tall trees of it 9-34 m ahead and aside; then the road points 15 / 40 / 100 m from them
                    var shots = new List<(string sp, float d, Vector3 eye, Quaternion rot)>();
                    foreach (var sp in here)
                    {
                        var score = new float[n]; var first = new Vector3[n];
                        for (int i = 0; i < forest.inst.Length; i++)
                        {
                            var vr = forest.variants[(int)forest.instScaleVar[i].y];
                            if (vr == null || !vr.conifer || vr.leafDress == null || vr.leafDress[2] == null || vr.leafDress[2].name != "NM_Fir_Needles_" + sp || vr.height * forest.instScaleVar[i].x < 10f) continue;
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
                        if (score[at] < 4f) { log.Append($"{stage} {sp}: too few near the road ({score[at]:0})\n"); continue; }
                        pending.Remove(sp);
                        var aim = first[at] / score[at];
                        log.Append($"{stage} {sp}: {score[at]:0} within 34 m of wp {at}, aim ({aim.x:0}, {aim.y:0}, {aim.z:0})\n");
                        foreach (float dist in new[] { 15f, 40f, 100f })
                        {
                            int bw = -1; float be = 1e9f;
                            for (int w = 0; w < n; w++)
                            {
                                var q = path.GetPoint(w); float hd = new Vector2(q.x - aim.x, q.z - aim.z).magnitude;
                                float err = Mathf.Abs(hd - dist) + (w > at ? 5f : 0f);   // (from behind the site: the way the driver comes)
                                if (err < be) { be = err; bw = w; }
                            }
                            var eye = path.GetPoint(bw) + Vector3.up * 1.7f;
                            var tgt = aim + Vector3.up * Mathf.Min(9f, dist * 0.35f);
                            shots.Add((sp, dist, eye, Quaternion.LookRotation(tgt - eye)));
                        }
                    }
                    if (shots.Count == 0) continue;
                    if (player != null) player.transform.position = shots[0].eye + Vector3.down * 400f;
                    foreach (string mode in new[] { "pack", "own" })
                    {
                        if (mode == "own")
                        {
                            foreach (var v in forest.variants)
                            {
                                if (v == null) continue;
                                long t0 = Tris(v.lods[0]), t1 = Tris(v.lods[1]), t2 = Tris(v.lods[2]); string nm = v.lods[0] != null ? v.lods[0].name : "?";
                                if (PSXRacingBuilder.SwapConifer(v)) log.Append($"  swap {nm} {t0}/{t1}/{t2} -> {v.lods[0].name} {Tris(v.lods[0])}/{Tris(v.lods[1])}/{Tris(v.lods[2])}\n");
                            }
                            // (the forest's GPU lists hold the meshes of the variants: the component starts again)
                            var go = forest.gameObject; var copy = Object.Instantiate(go, go.transform.parent); Object.DestroyImmediate(go); forest = copy.GetComponent<MeshForest>();
                        }
                        foreach (var hr in new[] { TimeOfDay.Noon, TimeOfDay.Sunset })
                        {
                            RaceHandoff.CalendarDay = 0; TimeOfDay.Apply(hr, sun);
                            var globals = Object.FindAnyObjectByType<PSXGlobals>(); if (globals != null) globals.Apply();
                            if (dress != null) dress.Apply((int)Season.Summer);
                            foreach (var s in shots)
                            {
                                cam.transform.SetPositionAndRotation(s.eye, s.rot); SunShadows.RenderFor(cam);
                                MeshForest.MeshTreesOn = true; forest.DrawNow(cam);
                                PSXScreenshotTool.ShotAs(cam, $"codextrees/{s.sp}_{s.d:0}m_{(hr == TimeOfDay.Sunset ? "low" : "noon")}_{mode}", s.eye, s.rot);
                            }
                        }
                    }
                }
                foreach (var sp in pending) log.Append(sp + ": NOT SHOT (no site)\n");
            }
            catch (System.Exception e) { log.Append("EXCEPTION " + e + "\n"); code = 1; }
            File.WriteAllText(Path.Combine(Dir, "log.txt"), log.ToString()); Debug.Log(log.ToString());
            if (Application.isBatchMode) EditorApplication.Exit(code);
        }
    }
}
