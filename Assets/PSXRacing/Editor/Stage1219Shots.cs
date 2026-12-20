using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// STAGE-1219 job (the owner's slide 3, Bat Cave on Lake Lure): for each venue in PSX_1219_IDS, the stage built again
    /// (unless PSX_1219_BUILD=0), then
    ///   SPOTS  PSX_1219_SPOTS = "name:x:z:back;..." (a side road's mouth in world x z): the driver's eye in his lane
    ///          'back' metres before the mouth, looking at it, and a frame from the far lane the other way;
    ///   DRIVE  PSX_1219_EVERY = metres: the driver's eye every so many metres down the whole stage, 45 m ahead;
    ///   LONG   every triangle within 90 m of a spot with an edge over 25 m on a mesh that is not ground, road or water,
    ///          by object and material (a stretched or broken face shows here before it is seen).
    /// Writes PSXRacing_stage1219.txt and Screenshots\psx_s19_(venue)_(name)_(tag).png; PSX_1219_TAG names the build.
    ///   -executeMethod PSXRacing.EditorTools.Stage1219Shots.Run
    /// </summary>
    public static class Stage1219Shots
    {
        public static void Run()
        {
            string root = Path.GetDirectoryName(Application.dataPath), rep = Path.Combine(root, "PSXRacing_stage1219.txt");
            var sb = new StringBuilder();
            void Say(string s) { sb.AppendLine(s); Debug.Log("[Stage1219] " + s); File.WriteAllText(rep, sb.ToString()); }
            string Env(string k) => Environment.GetEnvironmentVariable(k) ?? "";
            string tag = Env("PSX_1219_TAG") == "" ? "NEW" : Env("PSX_1219_TAG");
            try
            {
                foreach (var raw in Env("PSX_1219_IDS").Split(','))
                {
                    string id = raw.Trim(); if (id == "") continue;
                    TrackCatalog.TrackDef def = null;
                    foreach (var d in TrackCatalog.Scened) if (d.id == id) def = d;
                    if (def == null) { Say("no venue " + id); continue; }
                    Say($"=== {id} {tag} {DateTime.Now:HH:mm:ss}");
                    if (Env("PSX_1219_BUILD") != "0")
                    {
                        typeof(PSXRacingBuilder).GetMethod("ConfigureTextureImporters", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)?.Invoke(null, null);
                        PSXRacingBuilder.LabBundleReset();
                        PSXRacingBuilder.BuildOneForLab(def);
                        UnityEditor.AssetDatabase.SaveAssets();
                        string blog = Path.Combine(root, "PSXRacing_lab_build_log.txt");
                        if (File.Exists(blog))
                        {
                            File.Copy(blog, Path.Combine(root, "PSXRacing_lab_build_log_" + id + "_" + tag + ".txt"), true);
                            foreach (var l in File.ReadAllLines(blog))
                                if (l.Contains("no room") || l.Contains("furniture") || l.Contains("rail run") || l.Contains("RAIL") || l.Contains("ide road") || l.Contains("1219"))
                                    Say("  " + l.Trim());
                        }
                        Say($"built {DateTime.Now:HH:mm:ss}");
                    }
                    if (Env("PSX_1219_SHOTPC") == "1")
                    {
                        // the pictures as the owner's PC draws them (the far crown shells stand only on the PC profile); the
                        // build above ran without it
                        Environment.SetEnvironmentVariable("PSX_PROFILE", "PC");
                        typeof(PlatformProfile).GetField("pc", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)?.SetValue(null, -1);
                    }
                    if (Env("PSX_1219_FRAMES") != "0") Frames(def, tag, Say);
                    if (Env("PSX_1219_FOLD") == "1") Fold(id, Say);
                    if (Env("PSX_1219_SHOTPC") == "1")
                    {
                        Environment.SetEnvironmentVariable("PSX_PROFILE", null);
                        typeof(PlatformProfile).GetField("pc", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)?.SetValue(null, -1);
                    }
                }
            }
            catch (Exception e) { Say("THREW " + e); }
            Say("DONE " + DateTime.Now.ToString("HH:mm:ss"));
        }

        static void Frames(TrackCatalog.TrackDef def, string tag, Action<string> say)
        {
            // the owner's day: fall, noon, clear, the far crowns stood up (FoliageLook), no HUD
            var sc = FarForestShots.Open(def.id);
            if (sc == null) { say("no scene " + def.id); return; }
            var cam = sc.cam;
            FarForestShots.Condition(sc, Environment.GetEnvironmentVariable("PSX_1219_DRESS") ?? "fall", "noon", sc.path.GetPoint(0));
            StandCrowns(sc, say);
            var tp = sc.path;
            var mf = UnityEngine.Object.FindFirstObjectByType<MeshForest>();
            if (int.TryParse(Environment.GetEnvironmentVariable("PSX_1219_H"), out int ph) && ph > 0) PSXScreenshotTool.HeightOverride = ph;
            float keep = cam.fieldOfView; cam.fieldOfView = 62f;
            int n = tp.Count;
            int Near(Vector3 p) { int best = 0; float bd = float.MaxValue; for (int i = 0; i < n; i++) { var q = tp.GetPoint(i); float d = (q.x - p.x) * (q.x - p.x) + (q.z - p.z) * (q.z - p.z); if (d < bd) { bd = d; best = i; } } return best; }
            int Cl(int i) => Mathf.Clamp(i, 0, n - 1);
            Vector3 Fwd(int i) { var f = tp.GetPoint(Cl(i + 2)) - tp.GetPoint(Cl(i - 2)); f.y = 0; return f.normalized; }
            void Snap(string name, Vector3 at, Vector3 look)
            {
                var rot = Quaternion.LookRotation(look - at);
                cam.transform.SetPositionAndRotation(at, rot);
                if (mf != null) mf.DrawNow(cam);
                PSXScreenshotTool.Shot(cam, "s19_" + def.id + "_" + name + "_" + tag, at, rot);
            }
            foreach (var s in (Environment.GetEnvironmentVariable("PSX_1219_SPOTS") ?? "").Split(';'))
            {
                var q = s.Split(':'); if (q.Length < 4 || !def.id.StartsWith(q[0].Split('.')[0])) continue;
                string name = q[0].Contains(".") ? q[0].Substring(q[0].IndexOf('.') + 1) : q[0];
                var I = System.Globalization.CultureInfo.InvariantCulture;
                var m = new Vector3(float.Parse(q[1], I), 0f, float.Parse(q[2], I)); float back = float.Parse(q[3], I);
                int k = Near(m); m.y = tp.GetPoint(k).y;
                int b = Cl(k - Mathf.RoundToInt(back / tp.spacing)), a = Cl(k + Mathf.RoundToInt(back / tp.spacing));
                Vector3 rb = Vector3.Cross(Vector3.up, Fwd(b)), ra = Vector3.Cross(Vector3.up, Fwd(a));
                Vector3 eye = tp.GetPoint(b) + rb * (tp.roadWidth * 0.25f) + Vector3.up * 1.45f;
                Snap(name + "_drive", eye, m + Vector3.up * 3.5f);
                if (tag.StartsWith("NEW")) { FarShellFold.On = false; Snap(name + "_drive_foldOLD", eye, m + Vector3.up * 3.5f); FarShellFold.On = true; }
                Vector3 eye2 = tp.GetPoint(a) - ra * (tp.roadWidth * 0.25f) + Vector3.up * 1.45f;
                Snap(name + "_back", eye2, m + Vector3.up * 3.5f);
                Snap(name + "_up", m - Fwd(k) * 35f + Vector3.up * 30f, m);
                say($"spot {name}: mouth ({m.x:0.0},{m.z:0.0}) nearest wp {k} ({k * tp.spacing:0} m), eye wp {b}");
                Long(m, 90f, say);
            }
            if (float.TryParse(Environment.GetEnvironmentVariable("PSX_1219_EVERY"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float every) && every > 1f)
            {
                int step = Mathf.Max(1, Mathf.RoundToInt(every / tp.spacing)), ahead = Mathf.RoundToInt(45f / tp.spacing);
                for (int i = 2; i + ahead < n; i += step)
                {
                    Vector3 r = Vector3.Cross(Vector3.up, Fwd(i)), r2 = Vector3.Cross(Vector3.up, Fwd(i + ahead));
                    Snap("d" + Mathf.RoundToInt(i * tp.spacing).ToString("00000"), tp.GetPoint(i) + r * (tp.roadWidth * 0.25f) + Vector3.up * 1.45f,
                         tp.GetPoint(i + ahead) + r2 * (tp.roadWidth * 0.25f) + Vector3.up * 0.9f);
                }
            }
            cam.fieldOfView = keep;
            say($"{tag} frames of {def.id} {DateTime.Now:HH:mm:ss}");
        }

        /// <summary>
        /// SLIDE 3's SHEET: in the fall at noon, the far crown shells stood up (FoliageLook, FarCrowns) and, from the chase
        /// camera every 40 m of the route, the shell triangles OLD drew from their chunk's origin (one or two vertices nearer
        /// than the rise, 1400 m, the rest past it) whose origin lies within 600 m in front of the eye. The worst eyes and
        /// PSX_1219_FOLDM (route metres) drawn with the row "shellfold" OLD and NEW: psx_s19_(venue)_fold(m)_(OLD|NEW).png.
        /// </summary>
        static void Fold(string id, Action<string> say)
        {
            var s = FarForestShots.Open(id);
            if (s == null) { say("fold: no scene " + id); return; }
            int h0 = FarForestShots.H; FarForestShots.H = 720;
            FarForestShots.Pose(s, 100f, out var e0, out _, out _, out _);
            FarForestShots.Condition(s, "fall", "noon", e0);
            StandCrowns(s, say);
            var lands = new List<(Vector3 o, Vector3[] w, int[] t)>();
            // the land chunks FarCrowns lifts (its own choice: the Horizon layer, a crowned material, no fringe card)
            int hz = LayerMask.NameToLayer(StageCulling.HorizonLayerName);
            foreach (var r in UnityEngine.Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Exclude))
            {
                var mt = r.sharedMaterial;
                if (r.gameObject.layer != hz || mt == null || !mt.HasProperty("_HorizonShell") || mt.GetFloat("_HorizonCrowns") < 0.5f || mt.GetFloat("_HorizonFringe") > 0.5f) continue;
                var land = r.GetComponent<MeshFilter>()?.sharedMesh;
                if (land == null || !land.isReadable) continue;
                var v = land.vertices; var w = new Vector3[v.Length];
                for (int i = 0; i < v.Length; i++) w[i] = r.transform.TransformPoint(v[i]);
                lands.Add((r.transform.position, w, land.triangles));
            }
            say($"fold: {lands.Count} crowned land chunks");
            const float Rise = 1400f;
            var score = new List<(int n, float m)>();
            float len = s.path.Count * s.path.spacing;
            for (float m = 40f; m < len - 40f; m += 40f)
            {
                FarForestShots.Pose(s, m, out var eye, out var rot, out _, out _);
                Vector3 fwd = rot * Vector3.forward; int n = 0;
                foreach (var (o, w, t) in lands)
                {
                    if ((o - eye).magnitude > 1500f || Vector3.Dot(o - eye, fwd) < 0f) continue;
                    for (int i = 0; i + 2 < t.Length; i += 3)
                    {
                        int near = 0;
                        for (int k = 0; k < 3; k++) if ((w[t[i + k]] - eye).magnitude < Rise) near++;
                        if (near > 0 && near < 3) n++;
                    }
                }
                score.Add((n, m));
            }
            int withAny = 0; foreach (var q in score) if (q.n > 0) withAny++;
            score.Sort((a, b) => b.n.CompareTo(a.n));
            say($"fold: {score.Count} chase eyes every 40 m; {withAny} see a chunk origin within 1500 m ahead with OLD slivers from it; worst: " +
                string.Join(", ", score.GetRange(0, Mathf.Min(6, score.Count)).ConvertAll(q => $"{q.m:0} m ({q.n})")));
            var ms = new List<float>();
            for (int k = 0; k < Mathf.Min(3, score.Count); k++) if (score[k].n > 0) ms.Add(score[k].m);
            foreach (var p in (Environment.GetEnvironmentVariable("PSX_1219_FOLDM") ?? "").Split(','))
                if (float.TryParse(p, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float fm)) ms.Add(fm);
            string dir = Path.Combine(Path.GetDirectoryName(Application.dataPath), "Screenshots");
            foreach (float m in ms)
            {
                FarForestShots.Pose(s, m, out var eye, out var rot, out var fov, out var shift);
                foreach (bool on in new[] { false, true })
                {
                    FarShellFold.On = on;
                    var tx = FarForestShots.Render(s, eye, rot, fov, shift);
                    File.WriteAllBytes(Path.Combine(dir, $"psx_s19_{id}_fold{m:00000}_{(on ? "NEW" : "OLD")}.png"), tx.EncodeToPNG());
                    UnityEngine.Object.DestroyImmediate(tx);
                }
                say($"fold: frames at {m:0} m");
            }
            FarShellFold.On = true; FarForestShots.H = h0;
        }

        /// <summary>The far crown shells stood up as the game does on a mountain stage in a leafy dress (FoliageLook on, the
        /// row flipped so FarCrowns builds), and what decided it.</summary>
        static void StandCrowns(FarForestShots.Scene s, Action<string> say)
        {
            FoliageLook.Dressed();
            FoliageLook.On = false; FoliageLook.On = true; FarCrowns.Sync();
            say($"far crowns {FarCrowns.Last}; look on {FoliageLook.On}, stage {FoliageLook.Stage}, active {FoliageLook.Active}, dress {SeasonDress.AppliedDress}, " +
                $"pc {PlatformProfile.PC}, horizon far {(s.sc != null ? s.sc.horizonFarClip : -1f):0}, far canopy {LookChoices.FarCanopy}, shells standing {FarCrowns.Standing}");
        }

        /// <summary>Every long triangle near a place, on a mesh that is not ground, road or water.</summary>
        static void Long(Vector3 c, float r, Action<string> say)
        {
            var seen = new Dictionary<string, int>(); var lines = new List<string>();
            foreach (var mr in UnityEngine.Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None))
            {
                if (!mr.enabled || !mr.gameObject.activeInHierarchy) continue;
                var mfl = mr.GetComponent<MeshFilter>(); var mesh = mfl != null ? mfl.sharedMesh : null;
                if (mesh == null || !mesh.isReadable) continue;
                if ((mr.bounds.ClosestPoint(c) - c).magnitude > r) continue;
                string nm = mr.name;
                var vs = mesh.vertices; var tr = mr.transform;
                for (int sm = 0; sm < mesh.subMeshCount; sm++)
                {
                    var t = mesh.GetTriangles(sm);
                    string mat = sm < mr.sharedMaterials.Length && mr.sharedMaterials[sm] != null ? mr.sharedMaterials[sm].name : "?";
                    for (int i = 0; i + 2 < t.Length; i += 3)
                    {
                        Vector3 a = tr.TransformPoint(vs[t[i]]), b = tr.TransformPoint(vs[t[i + 1]]), d = tr.TransformPoint(vs[t[i + 2]]);
                        if ((a - c).magnitude > r && (b - c).magnitude > r && (d - c).magnitude > r) continue;
                        float e = Mathf.Max((a - b).magnitude, Mathf.Max((b - d).magnitude, (d - a).magnitude));
                        if (e < 25f) continue;
                        // a ground, road or water face is long by its nature: only those standing up (a span over 6 m in height) count
                        float hy = Mathf.Max(a.y, Mathf.Max(b.y, d.y)) - Mathf.Min(a.y, Mathf.Min(b.y, d.y));
                        if (hy < 6f) continue;
                        string key = nm + " / " + mat;
                        seen.TryGetValue(key, out int k0); seen[key] = k0 + 1;
                        if (k0 < 3) lines.Add($"    {key}: {a:F1} {b:F1} {d:F1} (edge {e:0} m, height {hy:0.0} m, idx {t[i]},{t[i + 1]},{t[i + 2]} of {vs.Length})");
                    }
                }
            }
            say($"  LONG STANDING TRIANGLES within {r:0} m: {seen.Count} meshes");
            foreach (var kv in seen) say($"   {kv.Key}: {kv.Value}");
            foreach (var l in lines) say(l);
        }
    }
}
