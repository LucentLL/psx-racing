using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEngine;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// THE PLATE FAR FROM THE MAP'S MIDDLE (12-26). At the drag strip, 23 km out, every second picture showed gray patches on the
    /// rear plate of an undamaged car: the shell's own blank plate through ours. A float holds 2 mm there. This puts one car at
    /// several places of the Charlotte map, looks at it with the chase camera from poses a hand apart, and counts the pixels
    /// of the plate that show something else than the plate (against the same picture with the plate's depth pulled 15 cm nearer).
    /// PSX_PLATEFAR_CARS (keys), PSX_PLATEFAR_OUT (folder), PSX_PLATEFAR_N (poses), PSX_PLATEFAR_MM (extra gaps to try, "0,4"; "u20000" = depth offset units in place of a gap).
    /// </summary>
    public static class PlateFar
    {
        static string Env(string k, string d) { var v = System.Environment.GetEnvironmentVariable(k); return string.IsNullOrEmpty(v) ? d : v; }

        public static void Run()
        {
            var log = new StringBuilder(); void L(string s) { log.AppendLine(s); Debug.Log("[PlateFar] " + s); }
            string root = Directory.GetParent(Application.dataPath).FullName, dir = Env("PSX_PLATEFAR_OUT", Path.Combine(root, "Screenshots", "platefar"));
            Directory.CreateDirectory(dir);
            try
            {
                TitleScreen.Skip = true;
                var vdef = TrackCatalog.All.FirstOrDefault(d => d.id == Env("PSX_CB_VENUE", "EmeraldIsle"));
                if (vdef == null || !PSXScreenshotTool.Open(vdef, out var cam, out var player)) { L("FAIL venue"); return; }
                PCLook.On(log);
                foreach (var c in Object.FindObjectsByType<Canvas>(FindObjectsSortMode.None)) c.enabled = false;
                TimeOfDay.Apply(TimeOfDay.Noon, GameObject.Find("Sun")?.GetComponent<Light>());
                var globals = Object.FindFirstObjectByType<PSXGlobals>(); if (globals != null) globals.Apply();
                ChaseCamera.PreviewView(ChaseCamera.View.Chase);
                var ci = player.GetComponentInChildren<CockpitInterior>(true); if (ci != null) ci.Show(false, false);
                var body = player.GetComponent<CarBody>(); var lights = player.GetComponent<CarLights>(); var t = player.transform; var home = t.position;
                L($"near {cam.nearClipPlane}, far {cam.farClipPlane}, field of view {cam.fieldOfView}, {SystemInfo.graphicsDeviceName}, {SystemInfo.graphicsDeviceType}");
                var places = new (string name, Vector3 at)[] { ("home", home), ("uptown", new Vector3(-3782f, 210f, 4455f)), ("17km", new Vector3(9000f, 210f, 17000f)), ("strip", new Vector3(11935f, 190f, 19614f)) };
                int n = int.Parse(Env("PSX_PLATEFAR_N", "12"));
                foreach (string key in Env("PSX_PLATEFAR_CARS", "rally_coupe_98").Split(','))
                {
                    var def = CarModelLibrary.Load(key); if (def == null || def.key != key) { L("FAIL no shell " + key); continue; }
                    CrashBody.Apply(body.bodyFilter, Matrix4x4.identity, null);
                    body.Apply(def, Mathf.Min(1, Mathf.Max(0, def.SkinCount - 1)));
                    if (lights != null) { lights.shellDef = def; lights.PreviewBuild(false); }
                    var plate = lights.GetComponentsInChildren<Transform>(true).FirstOrDefault(x => x.name == "PlateFace"); if (plate == null) { L("FAIL no plate"); continue; }
                    var pf = plate.GetComponent<MeshRenderer>(); var seat = plate.localPosition;
                    // how far the plate stands off what is behind it, in the engine's own numbers
                    var m = body.bodyFilter.sharedMesh; var to = plate.worldToLocalMatrix * body.bodyFilter.transform.localToWorldMatrix; var vs = m.vertices; var tr = m.triangles;
                    var near = new List<string>(); float least = float.MaxValue;
                    for (int i = 0; i < tr.Length; i += 3)
                    {
                        Vector3 a = to.MultiplyPoint3x4(vs[tr[i]]), b = to.MultiplyPoint3x4(vs[tr[i + 1]]), c = to.MultiplyPoint3x4(vs[tr[i + 2]]);
                        if (Mathf.Max(a.x, Mathf.Max(b.x, c.x)) < -0.4f || Mathf.Min(a.x, Mathf.Min(b.x, c.x)) > 0.4f || Mathf.Max(a.y, Mathf.Max(b.y, c.y)) < -0.4f || Mathf.Min(a.y, Mathf.Min(b.y, c.y)) > 0.4f) continue;
                        float z = Mathf.Min(a.z, Mathf.Min(b.z, c.z)), far = Mathf.Max(a.z, Mathf.Max(b.z, c.z)); if (far < -0.05f || z > 0.03f) continue;
                        least = Mathf.Min(least, z); if (near.Count < 6) near.Add($"{z * 1000f:0.0}..{far * 1000f:0.0}");
                    }
                    L($"== {key}: plate at {t.InverseTransformPoint(plate.position):F4} in the car, scale of the body {body.bodyRoot.localScale:F4}; surfaces behind it, mm (+ = behind): {string.Join(", ", near)}; nearest {least * 1000f:0.0}; shader {pf.sharedMaterial.shader.name}, queue {pf.sharedMaterial.renderQueue}");
                    foreach (var (name, at) in places)
                        foreach (string mm in Env("PSX_PLATEFAR_MM", "0").Split(','))
                        {
                            bool units = mm.StartsWith("u"); float given = float.Parse(units ? mm.Substring(1) : mm, System.Globalization.CultureInfo.InvariantCulture), extra = units ? 0f : given * 0.001f;
                            float wasU = pf.sharedMaterial.GetFloat("_ZOffU"); if (units) pf.sharedMaterial.SetFloat("_ZOffU", -given);
                            plate.localPosition = seat - plate.localRotation * Vector3.forward * extra;
                            var rng = new System.Random(5); float R(float a, float b) => a + (float)rng.NextDouble() * (b - a);
                            float sum = 0f, worst = 0f; int flawed = 0; int worstAt = 0; Texture2D keep = null;
                            for (int k = 0; k < n; k++)
                            {
                                t.SetPositionAndRotation(at + new Vector3(R(-2f, 2f), R(-0.1f, 0.1f), R(-2f, 2f)), Quaternion.Euler(R(-1f, 1f), R(0f, 360f), R(-1f, 1f)));
                                cam.fieldOfView = 60f; cam.transform.position = t.TransformPoint(new Vector3(R(-0.1f, 0.1f), 1.75f, -6.6f)); cam.transform.rotation = Quaternion.LookRotation(t.TransformPoint(new Vector3(0f, 0.9f, 1f)) - cam.transform.position);
                                var whole = PCLook.Shot(cam, 1920, 1080); float atU = pf.sharedMaterial.GetFloat("_ZOffU");
                                // (against the same picture with the plate's depth pulled 15 cm nearer: nothing behind it can win there, and the light is the same)
                                pf.sharedMaterial.SetFloat("_ZOffU", -400000f); var bare = PCLook.Shot(cam, 1920, 1080); pf.sharedMaterial.SetFloat("_ZOffU", atU);
                                float x0 = 1f, x1 = 0f, y0 = 1f, y1 = 0f;
                                for (int c = 0; c < 4; c++) { var q = cam.WorldToViewportPoint(plate.TransformPoint(new Vector3((c & 1) - 0.5f, (c >> 1) - 0.5f, 0f) * 0.86f)); x0 = Mathf.Min(x0, q.x); x1 = Mathf.Max(x1, q.x); y0 = Mathf.Min(y0, q.y); y1 = Mathf.Max(y1, q.y); }
                                Color32[] p = whole.GetPixels32(), o = bare.GetPixels32(); int bad = 0, all = 0;
                                for (int y = (int)(y0 * 1080f) + 1; y < (int)(y1 * 1080f); y++) for (int x = (int)(x0 * 1920f) + 1; x < (int)(x1 * 1920f); x++)
                                    { int i = y * 1920 + x; all++; if (Mathf.Abs(p[i].r - o[i].r) + Mathf.Abs(p[i].g - o[i].g) + Mathf.Abs(p[i].b - o[i].b) > 60) bad++; }
                                float share = 100f * bad / Mathf.Max(1, all); sum += share; if (share > 1f) flawed++;
                                if (keep == null || share > worst) { worst = share; worstAt = k; if (keep != null) Object.DestroyImmediate(keep); keep = Cut(whole, (x0 + x1) * 0.5f, (y0 + y1) * 0.5f); }
                                Object.DestroyImmediate(whole); Object.DestroyImmediate(bare);
                            }
                            File.WriteAllBytes(Path.Combine(dir, $"{key}_{name}_{mm}mm.png"), keep.EncodeToPNG()); Object.DestroyImmediate(keep);
                            L($"PLATEFAR|{key}|{name}|{(units ? mm : "+" + mm + " mm")}|not the plate {sum / n:0.0} % on average|pictures with a flaw {flawed} of {n}|worst {worst:0.0} % (pose {worstAt})");
                            if (units) pf.sharedMaterial.SetFloat("_ZOffU", wasU);
                        }
                    plate.localPosition = seat; t.SetPositionAndRotation(home, Quaternion.identity);
                }
            }
            catch (System.Exception e) { L("FAIL " + e); }
            finally { L("PLATE FAR DONE"); File.WriteAllText(Path.Combine(dir, "platefar.txt"), log.ToString()); TitleScreen.Skip = false; }
        }

        static Texture2D Cut(Texture2D from, float cx, float cy)
        {
            const int W = 200, H = 140; int x = Mathf.Clamp((int)(cx * from.width) - W / 2, 0, from.width - W), y = Mathf.Clamp((int)(cy * from.height) - H / 2, 0, from.height - H);
            var a = new Texture2D(W, H, TextureFormat.RGB24, false); a.SetPixels(from.GetPixels(x, y, W, H)); a.Apply(); return a;
        }
    }
}
