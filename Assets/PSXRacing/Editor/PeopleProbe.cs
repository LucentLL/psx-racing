using System;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// Measures the rooms the people are to stand in (people151, 2026-12-30): every piece of Tony's with its box in the world, the
    /// floor and what stands on it on a 10 cm grid, a plan and a few looks at a walker's eye height.
    ///   Unity -batchmode -projectPath &lt;sandbox&gt; -executeMethod PSXRacing.EditorTools.PeopleProbe.Run -quit ; PSX_PEOPLE_OUT = where to
    /// </summary>
    public static class PeopleProbe
    {
        internal static string Out => Environment.GetEnvironmentVariable("PSX_PEOPLE_OUT") ?? "Screenshots/people151";

        public static void Run()
        {
            Directory.CreateDirectory(Out);
            var log = new StringBuilder();
            EditorSceneManager.OpenScene(PSXRacingBuilder.TownScenePath, OpenSceneMode.Single);
            Physics.SyncTransforms();
            var shop = GameObject.Find("Pizzeria");
            if (shop == null) { File.WriteAllText(Out + "/probe.txt", "no Pizzeria"); return; }
            log.AppendLine($"shop at {shop.transform.position:0.000} turn {shop.transform.eulerAngles:0.0} scale {shop.transform.lossyScale:0.000}");
            foreach (var r in shop.GetComponentsInChildren<MeshRenderer>(true))
            {
                var b = r.bounds; var mf = r.GetComponent<MeshFilter>(); var m = mf != null ? mf.sharedMesh : null;
                log.AppendLine($"{r.name}\t{b.min.x:0.00} {b.min.y:0.00} {b.min.z:0.00}\t{b.max.x:0.00} {b.max.y:0.00} {b.max.z:0.00}\t{(m != null ? m.triangles.Length / 3 : 0)}\t{(r.sharedMaterial != null ? r.sharedMaterial.name + " / " + r.sharedMaterial.shader.name + " / " + (r.sharedMaterial.mainTexture != null ? r.sharedMaterial.mainTexture.name : "-") : "-")}\t{(r.GetComponent<Collider>() != null ? "solid" : "")}\t{r.gameObject.layer}");
            }
            foreach (var t in UnityEngine.Object.FindObjectsByType<Transform>(FindObjectsSortMode.None)) if (t.name.StartsWith("Pizza")) log.AppendLine($"anchor {t.name} {t.position:0.00} looks {t.forward:0.00}");
            // the floor from 2.2 m down, 10 cm apart: its height in cm
            var box = WorldKit.BoundsOf(shop);
            log.AppendLine($"box {box.min:0.00} {box.max:0.00}; heights in cm from 2.2 m, x along, z down");
            for (float z = box.max.z; z >= box.min.z; z -= 0.1f)
            {
                var line = new StringBuilder($"{z:0.0}:");
                for (float x = box.min.x; x <= box.max.x; x += 0.1f) line.Append(Physics.Raycast(new Vector3(x, 2.2f, z), Vector3.down, out var h, 3f, ~(1 << 2), QueryTriggerInteraction.Ignore) ? " " + Mathf.RoundToInt(h.point.y * 100f) : " -");
                log.AppendLine(line.ToString());
            }
            File.WriteAllText(Out + "/probe.txt", log.ToString());
            var c = box.center;
            Shot("plan", new Vector3(c.x, 2.45f, c.z), Vector3.down, Vector3.forward, 0f, Mathf.Max(box.size.z, box.size.x * 9f / 16f) * 0.5f, 1600, 900);
            var d = shop.transform;
            for (int i = 0; i < 4; i++) { var f = Quaternion.Euler(4f, i * 90f, 0f) * Vector3.forward; Shot("in_" + i * 90, new Vector3(-3.3f, 1.72f, -24.5f), f, Vector3.up, 60f, 0f, 1280, 720); }
            Debug.Log("[people] probe written to " + Out);
        }

        internal static void Shot(string name, Vector3 at, Vector3 look, Vector3 up, float fov, float half, int w, int h)
        {
            var go = new GameObject("PeopleProbeCam"); var cam = go.AddComponent<Camera>();
            cam.transform.SetPositionAndRotation(at, Quaternion.LookRotation(look, up));
            cam.nearClipPlane = 0.08f; cam.farClipPlane = 600f; cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = new Color(0.63f, 0.72f, 0.83f);
            if (half > 0f) { cam.orthographic = true; cam.orthographicSize = half; } else cam.fieldOfView = fov;
            var rt = new RenderTexture(w, h, 24); cam.targetTexture = rt; cam.Render();
            RenderTexture.active = rt; var tex = new Texture2D(w, h, TextureFormat.RGB24, false); tex.ReadPixels(new Rect(0, 0, w, h), 0, 0); tex.Apply(); RenderTexture.active = null; cam.targetTexture = null;
            File.WriteAllBytes(Path.Combine(Out, name + ".png"), tex.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(tex); UnityEngine.Object.DestroyImmediate(rt); UnityEngine.Object.DestroyImmediate(go);
        }
    }
}
