using System.Collections;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// WET-LOOK-1217 r3: the paint in the BONNET VIEW of the running game (the owner's slides 2, 12, 13: the bonnet flat
    /// grey while the roof mirrors the trees in the chase view). Lake Lure race, a coupe_03 car, clear noon; the car is
    /// parked at 9.65 km to go (forest) and at 11.6 (open); views CHASE > HOOD > COCKPIT > CHASE, a frame and the
    /// panorama's globals each; in HOOD also OLD | NEW (WetLook.PaintAlways). Silent: run with -psx-mute.
    ///   -executeMethod PSXRacing.EditorTools.HoodPaintPlayCheck.Run  -> Screenshots/wetlook/play_*.png, play.txt
    /// </summary>
    public static class HoodPaintPlayCheck
    {
        internal static readonly StringBuilder log = new StringBuilder();
        internal static string outDir;

        public static void Run()
        {
            log.Clear();
            outDir = Path.Combine(Directory.GetParent(Application.dataPath).FullName, "Screenshots", "wetlook");
            Directory.CreateDirectory(outDir);
            int index = -1;
            for (int i = 0; i < TrackCatalog.Count; i++) if (TrackCatalog.At(i).id == "LakeLure") index = i;
            var scenes = EditorBuildSettings.scenes;
            int s = index >= 0 ? TrackCatalog.SceneIndex(index) : -1;
            if (s < 0) { log.AppendLine("no LakeLure"); Done(); return; }
            EditorSceneManager.OpenScene(scenes[s].path);
            RaceHandoff.ClearAll();
            RaceHandoff.FromLifeSim = true;
            RaceHandoff.TrackIndex = index;
            RaceHandoff.TimeOfDayIndex = TimeOfDay.Noon;
            RaceHandoff.WeatherOverride = (int)Weather.Clear;
            foreach (var c in CarCatalog.All)
                if (CarModelLibrary.KeyFor(c) == "coupe_03") { RaceHandoff.CarSpecId = c.id; log.AppendLine("car " + c.name); break; }
            EditorSettings.enterPlayModeOptionsEnabled = true;
            EditorSettings.enterPlayModeOptions = EnterPlayModeOptions.DisableDomainReload;
            EditorApplication.playModeStateChanged += OnState;
            EditorApplication.EnterPlaymode();
        }

        static void OnState(PlayModeStateChange st)
        {
            if (st != PlayModeStateChange.EnteredPlayMode) return;
            EditorApplication.playModeStateChanged -= OnState;
            new GameObject("HoodPaintRunner").AddComponent<HoodPaintRunner>();
        }

        internal static void Done()
        {
            File.WriteAllText(Path.Combine(outDir ?? ".", "play.txt"), log.ToString());
            Debug.Log("[HoodPaint]\n" + log);
            EditorApplication.Exit(0);
        }
    }

    public class HoodPaintRunner : MonoBehaviour
    {
        IEnumerator Start()
        {
            var log = HoodPaintPlayCheck.log;
            float t0 = Time.realtimeSinceStartup;
            CarController car = null;
            while (Time.realtimeSinceStartup - t0 < 40f)
            {
                foreach (var cc in FindObjectsByType<CarController>(FindObjectsSortMode.None))
                    if (cc.GetComponent<AIDriver>() == null) car = cc;
                if (car != null && Time.realtimeSinceStartup - t0 > 6f) break;
                yield return null;
            }
            if (car == null) { log.AppendLine("no player car"); HoodPaintPlayCheck.Done(); yield break; }
            var tp = FindFirstObjectByType<TrackPath>();
            var rb = car.GetComponent<Rigidbody>();
            foreach (var (where, togo) in new[] { ("forest", 9650f), ("open", 11600f) })
            {
                int fin = tp.finishIndex > 0 ? tp.finishIndex : tp.Count - 1;
                int i = Mathf.Clamp(fin - Mathf.RoundToInt(togo / tp.spacing), 0, tp.Count - 2);
                var fwd = tp.waypoints[i + 1] - tp.waypoints[i]; fwd.y = 0f; fwd.Normalize();
                var pos = tp.waypoints[i] + Vector3.Cross(Vector3.up, fwd) * 1.8f + Vector3.up * 0.6f;
                car.TeleportTo(pos, Quaternion.LookRotation(fwd));
                if (rb != null) { rb.linearVelocity = Vector3.zero; rb.angularVelocity = Vector3.zero; rb.isKinematic = true; }
                foreach (var v in new[] { ChaseCamera.View.Chase, ChaseCamera.View.Hood, ChaseCamera.View.Cockpit, ChaseCamera.View.Chase })
                {
                    ChaseCamera.PreviewView(v);
                    for (int k = 0; k < 40; k++) yield return null;
                    var sb = new StringBuilder($"{where} {v}: envOn {Shader.GetGlobalFloat("_PSXEnvOn")} eye {Shader.GetGlobalVector("_PSXEnvEye")} rad0 {Shader.GetGlobalVector("_PSXEnvRad0")} rad1 {Shader.GetGlobalVector("_PSXEnvRad1")} paintWorld {Shader.GetGlobalVector("_PSXPaintWorld")}; cameras:");
                    foreach (var c in Camera.allCameras) sb.Append($" [{c.name} depth {c.depth} mask {c.cullingMask:X} rt {(c.targetTexture != null ? c.targetTexture.name : "-")}]");
                    var ch = FindFirstObjectByType<ChaseCamera>();
                    sb.Append($" chase {(ch != null ? ch.isActiveAndEnabled + " target " + (ch.targetCar != null ? ch.targetCar.name : "none") : "none")}");
                    log.AppendLine(sb.ToString());
                    if (v == ChaseCamera.View.Hood)
                    {
                        WetLook.PaintAlways = false; WetLook.Push();
                        for (int k = 0; k < 3; k++) yield return null;
                        Save($"play_{where}_hood_OLD");
                        WetLook.PaintAlways = true; WetLook.Push();
                        for (int k = 0; k < 3; k++) yield return null;
                        Save($"play_{where}_hood_NEW");
                    }
                    else Save($"play_{where}_{v}");
                }
            }
            HoodPaintPlayCheck.Done();
        }

        static void Save(string name)
        {
            var cam = Camera.main;
            var ch = FindFirstObjectByType<ChaseCamera>();
            if (ch != null) cam = ch.GetComponent<Camera>();
            var shown = FindFirstObjectByType<PSXCameraOutput>();
            var rt = new RenderTexture(1280, 720, 24, RenderTextureFormat.ARGB32);
            var req = new RenderPipeline.StandardRequest { destination = rt };
            if (RenderPipeline.SupportsRenderRequest(cam, req)) RenderPipeline.SubmitRenderRequest(cam, req);
            else { var k = cam.targetTexture; cam.targetTexture = rt; cam.Render(); cam.targetTexture = k; }
            var prev = RenderTexture.active; RenderTexture.active = rt;
            var t = new Texture2D(1280, 720, TextureFormat.RGB24, false);
            t.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0); t.Apply();
            RenderTexture.active = prev; rt.Release(); Object.Destroy(rt);
            File.WriteAllBytes(Path.Combine(HoodPaintPlayCheck.outDir, name + ".png"), t.EncodeToPNG());
            Object.Destroy(t);
        }
    }
}
