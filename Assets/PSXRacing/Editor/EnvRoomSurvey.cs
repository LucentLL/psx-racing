using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// WEIGHS THE ROOM PACKS (envpacks-1224): every piece's size, triangles and materials, a picture of each, and the pack's own demo
    /// scene from inside, all in the game's shading (PSX/Room on the game's light). The packs are staged by tools/env-rooms.ps1 into
    /// Assets/StoreAssets/FANNC (gitignored); without them this prints MISSING and changes nothing.
    /// -executeMethod PSXRacing.EditorTools.EnvRoomSurvey.Run, env PSX_ENV_OUT = the folder for the pictures, PSX_ENV_PACKS = names.
    /// </summary>
    public static class EnvRoomSurvey
    {
        public const string PackRoot = "Assets/StoreAssets/FANNC";
        static readonly Dictionary<Material, Material> made = new Dictionary<Material, Material>();

        /// <summary>The pack's built-in material as a PSX/Room one (in memory).</summary>
        public static Material Room(Material src)
        {
            if (src == null) return null;
            if (made.TryGetValue(src, out var m) && m != null) return m;
            m = new Material(Shader.Find("PSX/Room")) { name = src.name };
            Texture T(string p) => src.HasProperty(p) ? src.GetTexture(p) : null;
            float F(string p, float d) => src.HasProperty(p) ? src.GetFloat(p) : d;
            m.SetTexture("_MainTex", T("_MainTex"));
            m.SetColor("_Color", src.HasProperty("_Color") ? src.GetColor("_Color") : Color.white);
            if (src.HasProperty("_MainTex")) { m.SetTextureScale("_MainTex", src.GetTextureScale("_MainTex")); m.SetTextureOffset("_MainTex", src.GetTextureOffset("_MainTex")); }
            if (T("_BumpMap") != null) m.SetTexture("_BumpMap", T("_BumpMap"));
            if (T("_MetallicGlossMap") != null) { m.SetTexture("_MetalTex", T("_MetallicGlossMap")); m.SetFloat("_MetalOn", 1f); m.SetFloat("_Gloss", F("_GlossMapScale", 1f)); }
            else { m.SetFloat("_Metallic", F("_Metallic", 0f)); m.SetFloat("_Gloss", F("_Glossiness", 0.5f)); }
            if (T("_OcclusionMap") != null) m.SetTexture("_AOTex", T("_OcclusionMap"));
            int mode = Mathf.RoundToInt(F("_Mode", 0f));
            if (mode == 1) m.SetFloat("_Cutoff", F("_Cutoff", 0.5f));
            if (mode >= 2)
            {
                // see-through: cut out where the picture has an alpha of its own, else the game's glass
                var t = T("_MainTex");
                if (t != null) m.SetFloat("_Cutoff", 0.35f);
                else { m.shader = Shader.Find("PSX/LitTransparent"); m.SetColor("_Color", new Color(0.55f, 0.62f, 0.66f, 0.18f)); m.renderQueue = 3000; }
            }
            if (src.IsKeywordEnabled("_EMISSION") && m.HasProperty("_EmitColor"))
            {
                var e = src.GetColor("_EmissionColor");
                m.SetVector("_EmitColor", new Vector4(Mathf.Min(e.r, 2f), Mathf.Min(e.g, 2f), Mathf.Min(e.b, 2f), 1f));
                if (T("_EmissionMap") != null) m.SetTexture("_EmitTex", T("_EmissionMap"));
            }
            made[src] = m;
            return m;
        }

        static void Dress(GameObject go)
        {
            foreach (var r in go.GetComponentsInChildren<Renderer>(true)) r.sharedMaterials = r.sharedMaterials.Select(Room).ToArray();
        }

        static void Light(float sun)
        {
            Shader.SetGlobalVector("_PSXLightDir", new Vector4(-0.42f, 0.78f, -0.46f, 0f).normalized);
            Shader.SetGlobalVector("_PSXLightColor", new Color(1f, 0.95f, 0.86f) * sun);
            Shader.SetGlobalVector("_PSXAmbient", new Color(0.42f, 0.42f, 0.45f));
            Shader.SetGlobalVector("_PSXSkyAmbient", new Color(0.62f, 0.62f, 0.64f));
            Shader.SetGlobalVector("_PSXFogColor", new Color(0.1f, 0.1f, 0.1f));
            Shader.SetGlobalFloat("_PSXFogNear", 5000f); Shader.SetGlobalFloat("_PSXFogFar", 9000f);
            Shader.SetGlobalFloat("_PSXToneOn", 0f); Shader.SetGlobalFloat("_PSXEnvOn", 0f); Shader.SetGlobalFloat("_PSXEmitWrite", 0f);
        }

        public static void Shoot(Camera cam, string file, int w, int h, int ss = 2)
        {
            if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null) return;   // (weights only)
            var rt = new RenderTexture(w * ss, h * ss, 24, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            cam.aspect = (float)w / h;
            var req = new UnityEngine.Rendering.RenderPipeline.StandardRequest { destination = rt };
            UnityEngine.Rendering.RenderPipeline.SubmitRenderRequest(cam, req);
            var small = new RenderTexture(w, h, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            rt.filterMode = FilterMode.Bilinear;
            Graphics.Blit(rt, small);
            RenderTexture.active = small;
            var t = new Texture2D(w, h, TextureFormat.RGB24, false);
            t.ReadPixels(new Rect(0, 0, w, h), 0, 0); t.Apply();
            RenderTexture.active = null;
            Directory.CreateDirectory(Path.GetDirectoryName(file));
            File.WriteAllBytes(file, t.EncodeToJPG(92));
            Object.DestroyImmediate(t); rt.Release(); small.Release(); Object.DestroyImmediate(rt); Object.DestroyImmediate(small);
        }

        public static void Run()
        {
            string outDir = System.Environment.GetEnvironmentVariable("PSX_ENV_OUT") ?? "Screenshots/envrooms";
            var packs = (System.Environment.GetEnvironmentVariable("PSX_ENV_PACKS") ?? "Showroom,Service,Underground").Split(',');
            var log = new StringBuilder();
            foreach (var p in packs)
            {
                try { Pack(p, outDir, log); } catch (System.Exception e) { log.AppendLine($"FAILED {p}: {e}"); }
                Directory.CreateDirectory(outDir);
                File.WriteAllText($"{outDir}/survey.txt", log.ToString());
            }
        }

        /// <summary>Every piece's finest shape as a plain text mesh (v / g material / f), to look at and plan with outside Unity.</summary>
        public static void Dump()
        {
            string outDir = System.Environment.GetEnvironmentVariable("PSX_ENV_OUT") ?? "Screenshots/envrooms";
            foreach (var pack in (System.Environment.GetEnvironmentVariable("PSX_ENV_PACKS") ?? "Showroom,Service,Underground").Split(','))
            {
                Directory.CreateDirectory($"{outDir}/{pack}");
                foreach (var guid in AssetDatabase.FindAssets("t:Prefab", new[] { $"{PackRoot}/{pack}/Prefabs" }))
                {
                    var src = AssetDatabase.LoadAssetAtPath<GameObject>(AssetDatabase.GUIDToAssetPath(guid));
                    var go = (GameObject)Object.Instantiate(src);
                    go.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
                    var drop = new HashSet<Renderer>();
                    foreach (var lg in go.GetComponentsInChildren<LODGroup>()) { var l = lg.GetLODs(); for (int i = 1; i < l.Length; i++) foreach (var r in l[i].renderers) drop.Add(r); }
                    var sb = new StringBuilder(); int b0 = 1;
                    foreach (var r in go.GetComponentsInChildren<MeshRenderer>())
                    {
                        var mf = r.GetComponent<MeshFilter>(); if (drop.Contains(r) || mf == null || mf.sharedMesh == null) continue;
                        using (var data = MeshUtility.AcquireReadOnlyMeshData(mf.sharedMesh))
                        {
                            var d = data[0];
                            var v = new Unity.Collections.NativeArray<Vector3>(d.vertexCount, Unity.Collections.Allocator.Temp); d.GetVertices(v);
                            var uv = new Unity.Collections.NativeArray<Vector2>(d.vertexCount, Unity.Collections.Allocator.Temp); if (d.HasVertexAttribute(UnityEngine.Rendering.VertexAttribute.TexCoord0)) d.GetUVs(0, uv);
                            var M = r.transform.localToWorldMatrix;
                            for (int i = 0; i < v.Length; i++) { var q = M.MultiplyPoint3x4(v[i]); sb.Append(FormattableString.Invariant($"v {q.x:F3} {q.y:F3} {q.z:F3}\nt {uv[i].x:F4} {uv[i].y:F4}\n")); }
                            for (int s = 0; s < d.subMeshCount; s++)
                            {
                                var m = r.sharedMaterials[Mathf.Min(s, r.sharedMaterials.Length - 1)];
                                sb.Append("g " + (m != null ? m.name : "none") + "\n");
                                var ix = new Unity.Collections.NativeArray<int>(d.GetSubMesh(s).indexCount, Unity.Collections.Allocator.Temp); d.GetIndices(ix, s);
                                for (int i = 0; i + 2 < ix.Length; i += 3) sb.Append($"f {b0 + ix[i]} {b0 + ix[i + 1]} {b0 + ix[i + 2]}\n");
                            }
                            b0 += v.Length;
                        }
                    }
                    File.WriteAllText($"{outDir}/{pack}/{src.name}.txt", sb.ToString());
                    Object.DestroyImmediate(go);
                }
            }
            // which map each material shows
            var mt = new StringBuilder();
            foreach (var g in AssetDatabase.FindAssets("t:Material", new[] { PackRoot }))
            {
                var m = AssetDatabase.LoadAssetAtPath<Material>(AssetDatabase.GUIDToAssetPath(g));
                var t = m.HasProperty("_MainTex") ? m.GetTexture("_MainTex") : null; var c = m.HasProperty("_Color") ? m.GetColor("_Color") : Color.white;
                mt.AppendLine($"{AssetDatabase.GetAssetPath(m)}\t{(t != null ? AssetDatabase.GetAssetPath(t) : "")}\t{c.r:F3},{c.g:F3},{c.b:F3},{c.a:F3}\t{m.GetTextureScale("_MainTex").x:F3},{m.GetTextureScale("_MainTex").y:F3}");
            }
            File.WriteAllText($"{outDir}/materials.txt", mt.ToString());
            Debug.Log("[EnvRooms] DUMP DONE");
        }

        static int Tris(Mesh m) { int n = 0; for (int i = 0; m != null && i < m.subMeshCount; i++) n += (int)m.GetIndexCount(i) / 3; return n; }

        static void Pack(string pack, string outDir, StringBuilder log)
        {
            string dir = $"{PackRoot}/{pack}";
            if (!AssetDatabase.IsValidFolder(dir)) { log.AppendLine($"MISSING {dir}"); return; }
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            Light(0.75f);
            var camGO = new GameObject("cam"); var cam = camGO.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = new Color(0.16f, 0.17f, 0.19f); cam.nearClipPlane = 0.02f; cam.farClipPlane = 500f; cam.fieldOfView = 26f; cam.enabled = false;
            log.AppendLine($"=== {pack}");
            foreach (var guid in AssetDatabase.FindAssets("t:Prefab", new[] { dir + "/Prefabs" }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                var go = (GameObject)Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(path));
                go.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
                int tris = 0, draws = 0, verts = 0;
                var b = new Bounds(); bool any = false; var mats = new List<string>();
                foreach (var r in go.GetComponentsInChildren<Renderer>())
                {
                    var mf = r.GetComponent<MeshFilter>(); var mesh = mf != null ? mf.sharedMesh : null;
                    tris += Tris(mesh); verts += mesh != null ? mesh.vertexCount : 0; draws += r.sharedMaterials.Length;
                    foreach (var m in r.sharedMaterials) mats.Add(m == null ? "none" : m.name);
                    if (any) b.Encapsulate(r.bounds); else { b = r.bounds; any = true; }
                }
                string n = Path.GetFileNameWithoutExtension(path);
                log.AppendLine($"PIECE {pack}/{n} tris {tris} verts {verts} draws {draws} min {b.min:F2} max {b.max:F2} size {b.size:F2} mats {string.Join("|", mats)}");
                Dress(go);
                float d = b.extents.magnitude / Mathf.Sin(13f * Mathf.Deg2Rad) * 1.02f + 0.05f;
                var dirv = Quaternion.Euler(22f, 215f, 0f) * Vector3.forward;
                cam.transform.position = b.center - dirv * d; cam.transform.rotation = Quaternion.LookRotation(dirv);
                Shoot(cam, $"{outDir}/{pack}/piece/{n}.jpg", 300, 240);
                Object.DestroyImmediate(go);
            }
            // the demo scene
            var sg = AssetDatabase.FindAssets("t:Scene", new[] { dir }).FirstOrDefault();
            if (sg == null) return;
            EditorSceneManager.OpenScene(AssetDatabase.GUIDToAssetPath(sg), OpenSceneMode.Single);
            Light(0.75f);
            var rs = Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
            long T = 0; int D = 0; var all = new Bounds(); bool f = true; var ms = new HashSet<Material>(); var tex = new HashSet<Texture>();
            foreach (var r in rs)
            {
                var mf = r.GetComponent<MeshFilter>(); if (mf == null || mf.sharedMesh == null) continue;
                T += Tris(mf.sharedMesh); D += r.sharedMaterials.Length;
                foreach (var m in r.sharedMaterials) if (m != null) { ms.Add(m); foreach (var id in m.GetTexturePropertyNameIDs()) { var t = m.GetTexture(id); if (t != null) tex.Add(t); } }
                if (f) { all = r.bounds; f = false; } else all.Encapsulate(r.bounds);
                r.sharedMaterials = r.sharedMaterials.Select(Room).ToArray();
            }
            long mem = 0; foreach (var t in tex) mem += UnityEngine.Profiling.Profiler.GetRuntimeMemorySizeLong(t);
            log.AppendLine($"SCENE {pack} renderers {rs.Length} draws {D} tris {T} materials {ms.Count} textures {tex.Count} ({mem / 1e6:F0} MB here) bounds {all.min:F1} .. {all.max:F1}");
            var sc = Object.FindObjectsByType<Camera>(FindObjectsInactive.Include, FindObjectsSortMode.None).FirstOrDefault();
            camGO = new GameObject("cam2"); cam = camGO.AddComponent<Camera>(); cam.enabled = false;
            cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = new Color(0.55f, 0.66f, 0.8f); cam.nearClipPlane = 0.05f; cam.farClipPlane = 600f; cam.fieldOfView = 58f;
            if (sc != null) { cam.transform.SetPositionAndRotation(sc.transform.position, sc.transform.rotation); Shoot(cam, $"{outDir}/{pack}/scene_cam.jpg", 1600, 900); }
            // from straight above, the roof cut away at three heights
            cam.orthographic = true; cam.orthographicSize = Mathf.Max(all.extents.z, all.extents.x * 9f / 16f) * 1.03f;
            cam.transform.rotation = Quaternion.LookRotation(Vector3.down, Vector3.forward);
            foreach (float cut in new[] { 2.4f, 20f })
            {
                cam.transform.position = new Vector3(all.center.x, all.min.y + cut, all.center.z); cam.nearClipPlane = 0f; cam.farClipPlane = cut + 10f;
                Shoot(cam, $"{outDir}/{pack}/plan_{cut:F0}.jpg", 1920, 1080);
            }
            cam.orthographic = false; cam.nearClipPlane = 0.05f; cam.farClipPlane = 600f;
            log.AppendLine($"PLAN {pack} centre {all.center:F2} half height {cam.orthographicSize:F2} m (1080 px), north = +z");
            // eye height, a grid over the plan
            int k = 0;
            for (int gx = 1; gx <= 4; gx++)
                for (int gz = 1; gz <= 3; gz++)
                {
                    var p = new Vector3(Mathf.Lerp(all.min.x, all.max.x, gx / 5f), 0f, Mathf.Lerp(all.min.z, all.max.z, gz / 4f));
                    p.y = 1.7f;
                    foreach (float yaw in new[] { 35f, 215f })
                    {
                        cam.transform.SetPositionAndRotation(p, Quaternion.Euler(3f, yaw, 0f));
                        Shoot(cam, $"{outDir}/{pack}/eye_{k:D2}_{(int)yaw}.jpg", 960, 540);
                    }
                    log.AppendLine($"EYE {k:D2} {p:F1}"); k++;
                }
        }
    }
}
