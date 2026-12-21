using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// BLACK-1220 job (the owner's black sheet over Lake Lure, slide 1 of 12-20 and slide 3 of 12-19): the stage as it stands
    /// in the sandbox, fall, noon, the PC profile with the far crowns stood up, from the game's CHASE pose.
    ///   SWEEP    PSX_B20_FROM / PSX_B20_TO / PSX_B20_STEP (route metres): one chase frame each, psx_b20_(id)_c(m)_(tag).jpg
    ///   ISOLATE  PSX_B20_ISO = "m:x0:y0:x1:y1" (a frame and a box in it, 0..1 from the top left): renderers turned off by
    ///            halves until the one that darkens the box is left; its name, mesh, material and the triangles in the box.
    ///   OFF      PSX_B20_OFF = "name,name": those objects turned off before the sweep (a NEW-by-hand test).
    /// Writes PSXRacing_black1220.txt.  -executeMethod PSXRacing.EditorTools.Black1220Shots.Run
    /// </summary>
    public static class Black1220Shots
    {
        static StringBuilder sb;
        static string rep, outDir;
        static void Say(string s) { if (sb == null) { rep = Path.Combine(Path.GetDirectoryName(Application.dataPath), "PSXRacing_black1220_iso.txt"); sb = new StringBuilder(); outDir = Path.Combine(Path.GetDirectoryName(Application.dataPath), "Screenshots"); } sb.AppendLine(s); Debug.Log("[Black1220] " + s); File.WriteAllText(rep, sb.ToString()); }
        static string Env(string k) => Environment.GetEnvironmentVariable(k) ?? "";
        static float F(string s, float d) => float.TryParse(s, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float v) ? v : d;

        public static void Run()
        {
            string root = Path.GetDirectoryName(Application.dataPath);
            rep = Path.Combine(root, "PSXRacing_black1220.txt"); sb = new StringBuilder();
            outDir = Path.Combine(root, "Screenshots"); Directory.CreateDirectory(outDir);
            string id = Env("PSX_B20_ID") == "" ? "LakeLure" : Env("PSX_B20_ID");
            string tag = Env("PSX_B20_TAG") == "" ? "OLD" : Env("PSX_B20_TAG");
            try
            {
                Environment.SetEnvironmentVariable("PSX_PROFILE", "PC");
                typeof(PlatformProfile).GetField("pc", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)?.SetValue(null, -1);
                var s = FarForestShots.Open(id);
                if (s == null) { Say("no scene " + id); return; }
                FarForestShots.Pose(s, 800f, out var e0, out _, out _, out _);
                FarForestShots.Condition(s, "fall", "noon", e0);
                FoliageLook.Dressed();
                FoliageLook.On = false; FoliageLook.On = true; FarCrowns.Sync();
                Say($"{id} {tag}: pc {PlatformProfile.PC}, far crowns {FarCrowns.Last}, standing {FarCrowns.Standing}, dress {SeasonDress.AppliedDress}");
                foreach (var n in Env("PSX_B20_OFF").Split(','))
                {
                    if (n.Trim() == "") continue;
                    int k = 0;
                    foreach (var r in UnityEngine.Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None))
                        if (r.gameObject.name == n.Trim()) { r.enabled = false; k++; }
                    Say($"off: {n} ({k} renderers)");
                }
                if (Env("PSX_B20_WIREDUMP") == "1")
                {
                    // every renderer drawn on PSX/Lit's wire variant (PSX_FURNITURE): what its TEXCOORD1 holds
                    foreach (var r in UnityEngine.Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None))
                    {
                        bool fur = false; foreach (var mt in r.sharedMaterials) if (mt != null && mt.IsKeywordEnabled("PSX_FURNITURE")) fur = true;
                        if (!fur) continue;
                        var mesh = r.GetComponent<MeshFilter>()?.sharedMesh;
                        if (mesh == null) { Say($"furniture renderer {r.name}: no mesh"); continue; }
                        var u1 = new List<Vector2>(); if (mesh.isReadable) mesh.GetUVs(1, u1);
                        float ymin = 1e9f, ymax = -1e9f; int big = 0;
                        foreach (var u in u1) { ymin = Mathf.Min(ymin, u.y); ymax = Mathf.Max(ymax, u.y); if (u.y > 0.05f) big++; }
                        string path = r.name; for (var t = r.transform.parent; t != null; t = t.parent) path = t.name + "/" + path;
                        Say($"furniture renderer {path}: mesh {mesh.name} {mesh.vertexCount} v, readable {mesh.isReadable}, index {mesh.indexFormat}, uv1 dim {mesh.GetVertexAttributeDimension(UnityEngine.Rendering.VertexAttribute.TexCoord1)} fmt {mesh.GetVertexAttributeFormat(UnityEngine.Rendering.VertexAttribute.TexCoord1)}, uv1.y {ymin:F4}..{ymax:F4}, {big} over 0.05, static {r.gameObject.isStatic}, bounds {r.bounds.center:F0} {r.bounds.size:F0}");
                    }
                }
                if (Env("PSX_B20_BATCH") == "1")
                {
                    // as the player build does (Standalone static batching on): every static renderer combined
                    int nb = 0;
                    foreach (var go in UnityEngine.SceneManagement.SceneManager.GetActiveScene().GetRootGameObjects())
                    {
                        var list = new List<GameObject>();
                        foreach (var r in go.GetComponentsInChildren<MeshRenderer>(false))
                            if (r.gameObject.isStatic && r.enabled) list.Add(r.gameObject);
                        if (list.Count == 0) continue;
                        StaticBatchingUtility.Combine(list.ToArray(), go);
                        nb += list.Count;
                    }
                    int inB = 0; foreach (var r in UnityEngine.Object.FindObjectsByType<MeshRenderer>(FindObjectsSortMode.None)) if (r.isPartOfStaticBatch) inB++;
                    Say($"static batching as the build: {nb} static renderers offered, {inB} in a batch");
                }
                int h = (int)F(Env("PSX_B20_H"), 540f);
                FarForestShots.H = h;
                float from = F(Env("PSX_B20_FROM"), -1f), to = F(Env("PSX_B20_TO"), -1f), step = F(Env("PSX_B20_STEP"), 10f);
                if (from >= 0f && to > from)
                    for (float m = from; m <= to; m += step) Grab(s, m, $"psx_b20_{id}_c{m:00000}_{tag}");
                foreach (var spec in Env("PSX_B20_SHOTS").Split(';'))
                {
                    // "m" or "m:H" - a single frame at a larger size
                    var q = spec.Split(':'); if (q[0].Trim() == "") continue;
                    float m = F(q[0], 0f); FarForestShots.H = q.Length > 1 ? (int)F(q[1], h) : 1080;
                    Grab(s, m, $"psx_b20_{id}_big{m:00000}_{tag}");
                    FarForestShots.H = h;
                }
                if (Env("PSX_B20_ISO") != "") Isolate(s, Env("PSX_B20_ISO"), id, tag);
            }
            catch (Exception e) { Say("THREW " + e); }
            Say("DONE " + DateTime.Now.ToString("HH:mm:ss"));
        }

        static void Grab(FarForestShots.Scene s, float m, string name)
        {
            FarForestShots.Pose(s, m, out var eye, out var rot, out var fov, out var shift);
            var tex = FarForestShots.Render(s, eye, rot, fov, shift);
            if (tex == null) { Say("render failed " + name); return; }
            File.WriteAllBytes(Path.Combine(outDir, name + ".jpg"), tex.EncodeToJPG(90));
            UnityEngine.Object.DestroyImmediate(tex);
            Say($"{name}: eye {eye:F1} fwd {(rot * Vector3.forward):F2}");
        }

        /// <summary>The mean luma of a box of the frame (0..1 from the top left).</summary>
        static float BoxLuma(FarForestShots.Scene s, Vector3 eye, Quaternion rot, float fov, float shift, Rect box, string save = null)
        {
            var tex = FarForestShots.Render(s, eye, rot, fov, shift);
            if (tex == null) return -1f;
            int x0 = Mathf.RoundToInt(box.xMin * tex.width), x1 = Mathf.RoundToInt(box.xMax * tex.width);
            int y0 = Mathf.RoundToInt((1f - box.yMax) * tex.height), y1 = Mathf.RoundToInt((1f - box.yMin) * tex.height);
            double sum = 0; int n = 0;
            var px = tex.GetPixels(x0, y0, Mathf.Max(1, x1 - x0), Mathf.Max(1, y1 - y0));
            foreach (var c in px) { sum += 0.299 * c.r + 0.587 * c.g + 0.114 * c.b; n++; }
            if (save != null) File.WriteAllBytes(Path.Combine(outDir, save + ".jpg"), tex.EncodeToJPG(90));
            UnityEngine.Object.DestroyImmediate(tex);
            return n > 0 ? (float)(sum / n) : -1f;
        }

        internal static void Isolate(FarForestShots.Scene s, string spec, string id, string tag)
        {
            if (outDir == null) Say("isolate " + spec);
            var q = spec.Split(':');
            float m = F(q[0], 0f);
            var box = Rect.MinMaxRect(F(q[1], 0f), F(q[2], 0f), F(q[3], 1f), F(q[4], 1f));
            FarForestShots.Pose(s, m, out var eye, out var rot, out var fov, out var shift);
            float baseL = BoxLuma(s, eye, rot, fov, shift, box, $"psx_b20_{id}_iso{m:00000}_{tag}");
            var cands = new List<Renderer>();
            foreach (var r in UnityEngine.Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None))
                if (r.enabled && r.gameObject.activeInHierarchy && !(r is ParticleSystemRenderer)) cands.Add(r);
            Say($"isolate at {m:0} m box {box}: base luma {baseL:F3}, {cands.Count} renderers");
            // everything off: how bright the box is without any renderer (the sky and the forest)
            foreach (var r in cands) r.enabled = false;
            float noneL = BoxLuma(s, eye, rot, fov, shift, box);
            foreach (var r in cands) r.enabled = true;
            Say($"  all renderers off: luma {noneL:F3}");
            if (noneL < baseL + 0.03f) { Say("  the box is not darkened by a renderer (the forest or the sky draws it)"); return; }
            var set = cands;
            while (set.Count > 1)
            {
                var half = set.GetRange(0, set.Count / 2);
                foreach (var r in half) r.enabled = false;
                float l = BoxLuma(s, eye, rot, fov, shift, box);
                foreach (var r in half) r.enabled = true;
                bool inHalf = l > baseL + 0.5f * (noneL - baseL);
                Say($"  {half.Count} of {set.Count} off: luma {l:F3} -> {(inHalf ? "in that half" : "in the other")}");
                set = inHalf ? half : set.GetRange(half.Count, set.Count - half.Count);
            }
            var c = set[0];
            var mf = c.GetComponent<MeshFilter>();
            var mesh = mf != null ? mf.sharedMesh : null;
            string path = c.name; for (var t = c.transform.parent; t != null; t = t.parent) path = t.name + "/" + path;
            Say($"  CULPRIT: {path} ({c.GetType().Name}), mesh {(mesh != null ? mesh.name + " " + mesh.vertexCount + " verts" : "none")}, " +
                $"materials {string.Join(",", Array.ConvertAll(c.sharedMaterials, x => x == null ? "null" : x.name + "[" + x.shader?.name + " " + string.Join(" ", x.shaderKeywords) + "]"))}, static {c.gameObject.isStatic}, batched {c.isPartOfStaticBatch}");
            c.enabled = false;
            BoxLuma(s, eye, rot, fov, shift, box, $"psx_b20_{id}_iso{m:00000}_{tag}_without");
            c.enabled = true;
            if (mesh == null || !mesh.isReadable) { Say("  mesh not readable"); return; }
            // its triangles that cover the box's centre ray, CPU side, and the vertex data of each
            var cam = s.cam; cam.transform.SetPositionAndRotation(eye, rot); cam.fieldOfView = fov;
            var vs = mesh.vertices; var uv1 = new List<Vector2>(); mesh.GetUVs(1, uv1); var nr = mesh.normals;
            Vector2 ctr = box.center; var ray = cam.ViewportPointToRay(new Vector3(ctr.x, 1f - ctr.y, 0f));
            var tr = c.transform; int hits = 0;
            for (int sm = 0; sm < mesh.subMeshCount; sm++)
            {
                var t = mesh.GetTriangles(sm);
                for (int i = 0; i + 2 < t.Length; i += 3)
                {
                    Vector3 a = tr.TransformPoint(vs[t[i]]), b = tr.TransformPoint(vs[t[i + 1]]), d = tr.TransformPoint(vs[t[i + 2]]);
                    float e = Mathf.Max((a - b).magnitude, Mathf.Max((b - d).magnitude, (d - a).magnitude));
                    if (e > 15f && hits < 12)
                    {
                        hits++;
                        string U(int k) => uv1.Count > k ? uv1[k].ToString("F3") : "-";
                        Say($"   long tri sm{sm} idx {t[i]},{t[i + 1]},{t[i + 2]}: {a:F1} {b:F1} {d:F1} edge {e:0} m uv1 {U(t[i])} {U(t[i + 1])} {U(t[i + 2])}");
                    }
                }
            }
            Say($"  {hits} long (>15 m) triangles listed (CPU, as stored); ray {ray.origin:F1} -> {ray.direction:F2}");
        }
    }
}
