using System.IO;
using UnityEngine;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// PLATES-1220, slide 3 ("License plate light isn't illuminating the license plate"): a few shells at NIGHT (PSXGlobals
    /// night 1, so _PSXNight really is 1: the 12-19 sheet set the global and PSXGlobals.Apply put it back to day) from a
    /// chase camera 6 m behind on a 2560 x 1440 frame and from 2.6 m. Uses only what both the old (base b3f85d4b) and the
    /// new plate code have, so the same tool shoots OLD (sandbox with the base files) and NEW. PSX_PLATES_TAG names the
    /// set. Screenshots/plates1220/night/&lt;tag&gt;_&lt;key&gt;_&lt;eye&gt;.png.
    /// </summary>
    public static class PlateNightShots
    {
        public static void Run()
        {
            string tag = System.Environment.GetEnvironmentVariable("PSX_PLATES_TAG");
            if (string.IsNullOrEmpty(tag)) tag = "NEW";
            string outDir = Path.Combine(Directory.GetParent(Application.dataPath).FullName, "Screenshots", "plates1220", "night");
            Directory.CreateDirectory(outDir);
            UnityEditor.SceneManagement.EditorSceneManager.NewScene(UnityEditor.SceneManagement.NewSceneSetup.EmptyScene, UnityEditor.SceneManagement.NewSceneMode.Single);
            var sun = new GameObject("Sun").AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.intensity = 0.02f;
            sun.transform.rotation = Quaternion.Euler(45f, 150f, 0f);
            RenderSettings.fog = false;
            var globals = sun.gameObject.AddComponent<PSXGlobals>();
            globals.sun = sun;
            globals.fogNear = 400f; globals.fogFar = 900f;
            globals.ambient = new Color(0.012f, 0.013f, 0.020f);
            globals.night = 1f;
            globals.SendMessage("Apply", SendMessageOptions.DontRequireReceiver);
            var lit = Shader.Find("PSX/Lit");
            if (lit != null)
            {
                var floor = GameObject.CreatePrimitive(PrimitiveType.Plane);
                floor.transform.localScale = new Vector3(6f, 1f, 6f);
                floor.GetComponent<MeshRenderer>().sharedMaterial = new Material(lit) { color = new Color(0.30f, 0.30f, 0.31f) };
            }
            var cam = new GameObject("Cam").AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.01f, 0.012f, 0.02f);
            cam.nearClipPlane = 0.05f; cam.farClipPlane = 200f;
            bool keep = PlateLamps.On;
            PlateLamps.On = true;
            foreach (var key in new[] { "skyline_r32", "civic_eg", "crown_victoria", "rx7_fd" })
            {
                var def = CarModelLibrary.Load(key);
                if (def == null || def.bodyMesh == null) { Debug.Log("[Plates1220] no shell " + key); continue; }
                var go = new GameObject("Shell_" + key);
                OnFoot.CarShell.Spawn(go.transform, def, 0, out _, solid: false);
                var lights = go.AddComponent<CarLights>();
                lights.shellDef = def;
                lights.shellZ = -def.colliderCenter.z;
                float tail = def.tailLamp.z - def.colliderCenter.z;
                globals.night = 1f;
                globals.SendMessage("Apply", SendMessageOptions.DontRequireReceiver);
                lights.PreviewBuild(lit: true, brake: false);
                cam.fieldOfView = 50f;
                Shot(cam, Path.Combine(outDir, tag + "_" + key + "_chase6m.png"), new Vector3(0f, 1.45f, tail - 6f), new Vector3(0f, 0.85f, tail + 1.5f), 2560, 1440);
                cam.fieldOfView = 28f;
                Shot(cam, Path.Combine(outDir, tag + "_" + key + "_near.png"), new Vector3(0f, 1.0f, tail - 2.6f), new Vector3(0f, 0.55f, tail), 960, 720);
                Object.DestroyImmediate(go);
            }
            PlateLamps.On = keep;
            Debug.Log("[Plates1220] night shots " + tag + " done");
        }

        static void Shot(Camera cam, string path, Vector3 pos, Vector3 lookAt, int w, int h)
        {
            cam.transform.SetPositionAndRotation(pos, Quaternion.LookRotation(lookAt - pos));
            var rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32);
            rt.Create();
            var request = new UnityEngine.Rendering.RenderPipeline.StandardRequest();
            if (UnityEngine.Rendering.RenderPipeline.SupportsRenderRequest(cam, request))
            {
                request.destination = rt;
                UnityEngine.Rendering.RenderPipeline.SubmitRenderRequest(cam, request);
                var prev = RenderTexture.active;
                RenderTexture.active = rt;
                var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
                tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
                tex.Apply();
                RenderTexture.active = prev;
                File.WriteAllBytes(path, tex.EncodeToPNG());
                Object.DestroyImmediate(tex);
            }
            rt.Release();
            Object.DestroyImmediate(rt);
        }
    }
}
