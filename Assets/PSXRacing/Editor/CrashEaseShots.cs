using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using PSXRacing;
using PSXRacing.LifeSim;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// ONE HIT, PICTURE BY PICTURE (physics-1226, LAB row CRASHES: NO CATAPULT). His real car, shell, wheels, cabin, mirrors, shadow
    /// and camera, on a strip with a grid a yard wide. It drives on its wheels, hops (over nothing) and is at the top of the hop when it
    /// meets a wreck (60 cm up, 100 mph) or a barrier (40 cm up, 100 and 45 mph): the crashes the row changes. Hood, cockpit and chase,
    /// at 60 and at 144 pictures a second, the row OFF and ON, from the same start. The pictures are taken after every script has
    /// placed its things (order 20000), as the screen gets them. The report holds the places that are drawn: shell, a wheel's hub, the
    /// cabin, the camera, against the body.
    /// PSX_EASE_OUT = folder of the pictures; PSX_EASE_BLIND=1 = places only (no graphics card needed).
    /// </summary>
    public static class CrashEaseShots
    {
        internal static readonly StringBuilder log = new StringBuilder();
        internal static string Out => System.Environment.GetEnvironmentVariable("PSX_EASE_OUT") ?? "";
        internal static bool Blind => System.Environment.GetEnvironmentVariable("PSX_EASE_BLIND") == "1" || SystemInfo.graphicsDeviceType == GraphicsDeviceType.Null;

        public static void Run()
        {
            var scenes = EditorBuildSettings.scenes; int s = TrackCatalog.SceneIndex(TrackCatalog.CheckVenue);
            if (s < 0 || s >= scenes.Length || !File.Exists(scenes[s].path)) { log.AppendLine("FAIL the venue is not built"); Finish(1); return; }
            LifeSimManager.UseScratchSave("easeshots"); EditorSceneManager.OpenScene(scenes[s].path); RaceHandoff.ClearAll();
            RaceHandoff.FromLifeSim = true; RaceHandoff.TrackIndex = TrackCatalog.CheckVenue; RaceHandoff.CalendarDay = 0; RaceHandoff.TimeOfDayIndex = TimeOfDay.Noon; RaceHandoff.Solo = true;
            if (CarCatalog.All.Count > 0) RaceHandoff.CarSpecId = CarCatalog.All[0].id;
            EditorSettings.enterPlayModeOptionsEnabled = true; EditorSettings.enterPlayModeOptions = EnterPlayModeOptions.DisableDomainReload;
            EditorApplication.playModeStateChanged += OnState; EditorApplication.EnterPlaymode();
        }

        static void OnState(PlayModeStateChange st)
        {
            if (st != PlayModeStateChange.EnteredPlayMode) return;
            EditorApplication.playModeStateChanged -= OnState;
            if (new GameObject("CrashEaseShots").AddComponent<CrashEaseShotsRunner>() == null) { log.AppendLine("FAIL Unity does not take the runner"); Finish(1); }
        }

        internal static void Finish(int code)
        {
            Time.captureDeltaTime = 0f; if (Out != "") { Directory.CreateDirectory(Out); File.WriteAllText(Path.Combine(Out, "places.txt"), log.ToString()); }
            Debug.Log(log.ToString()); LifeSimManager.UseCareerSave(); EditorApplication.Exit(code);
        }
    }

    [DefaultExecutionOrder(20000)]
    public class CrashEaseShotsRunner : MonoBehaviour
    {
        const float Mph = 0.44704f, StripY = 4001f, X = -600f;
        CarController car; CollisionResponder resp; RaceHandoffApplier applier; Camera cam; Transform shell; CockpitInterior cabin;
        bool drive, taking; float hold; string shot = ""; int frame, hit; readonly List<string> rows = new List<string>(); float lastZ;
        static void Say(string t) => CrashEaseShots.log.AppendLine(t);

        void FixedUpdate()
        {
            if (car == null) return;
            float vf = Vector3.Dot(car.Body.linearVelocity, car.transform.forward); car.throttleInput = drive ? Mathf.Clamp01(0.35f + (hold - vf) * 0.6f) : 0f; car.brakeInput = 0f; car.steerInput = 0f; car.handbrakeInput = false;
            var tank = car.GetComponent<FuelTank>(); if (tank != null) tank.percent = 100f;
        }

        IEnumerator Start()
        {
            DontDestroyOnLoad(gameObject); var body = Body(); int code = 0;
            var stack = new Stack<IEnumerator>(); stack.Push(body);
            while (stack.Count > 0)
            {
                object cur = null; bool more;
                try { more = stack.Peek().MoveNext(); if (more) cur = stack.Peek().Current; }
                catch (System.Exception e) { Say("FAIL it threw: " + e); Debug.LogException(e); code = 1; break; }
                if (!more) { stack.Pop(); continue; }
                if (cur is IEnumerator nested) { stack.Push(nested); continue; }
                yield return cur;
            }
            CrashEaseShots.Finish(code);
        }

        static GameObject Mesh3(string name, Vector3[] v, int[] t, Material m, int layer)
        {
            // every face its own corners: flat faces, as a barrier has them
            var mesh = new Mesh { name = name, indexFormat = IndexFormat.UInt32 }; mesh.vertices = t.Select(i => v[i]).ToArray(); mesh.uv = mesh.vertices.Select(p => new Vector2(p.x, p.z + p.y)).ToArray(); mesh.triangles = Enumerable.Range(0, t.Length).ToArray(); mesh.RecalculateNormals(); mesh.RecalculateBounds();
            var go = new GameObject(name) { layer = layer }; go.AddComponent<MeshFilter>().sharedMesh = mesh; go.AddComponent<MeshRenderer>().sharedMaterial = m; return go;
        }

        static Material Grid(Color ground, Color line)
        {
            var tex = new Texture2D(64, 64, TextureFormat.RGB24, true) { wrapMode = TextureWrapMode.Repeat, anisoLevel = 8 };
            for (int y = 0; y < 64; y++) for (int x = 0; x < 64; x++) tex.SetPixel(x, y, x < 3 || y < 3 ? line : ground * (0.94f + 0.12f * ((x * 7 + y * 13) % 8) / 8f)); tex.Apply();
            var m = new Material(Shader.Find("Universal Render Pipeline/Lit")); m.SetTexture("_BaseMap", tex); m.SetFloat("_Smoothness", 0.1f); return m;
        }

        IEnumerator Body()
        {
            for (int i = 0; i < 40; i++) yield return null;
            var rm = RaceManager.Instance; car = rm != null ? rm.playerCar : null; applier = DebugCarOps.LiveApplier(); if (car == null || applier == null) { Say("FAIL no car"); yield break; }
            resp = car.GetComponent<CollisionResponder>(); cam = Camera.main;
            foreach (var mb in car.GetComponentsInChildren<MonoBehaviour>(true)) if (mb is PlayerCarInput || mb is StuckRecovery || mb is EngineTemp) mb.enabled = false;
            car.manualMode = false;
            var strip = new GameObject("Strip") { layer = car.roadLayer }; strip.transform.position = new Vector3(0f, StripY - 1f, 0f); strip.AddComponent<BoxCollider>().size = new Vector3(3000f, 2f, 30000f);
            var road = Mesh3("StripDrawn", new[] { new Vector3(X - 60f, StripY, -2000f), new Vector3(X - 60f, StripY, 2000f), new Vector3(X + 60f, StripY, 2000f), new Vector3(X + 60f, StripY, -2000f) }, new[] { 0, 1, 2, 0, 2, 3 }, Grid(new Color(0.33f, 0.33f, 0.34f), new Color(0.75f, 0.75f, 0.7f)), car.roadLayer);
            Say("ONE HIT, PICTURE BY PICTURE. car " + RaceHandoff.CarSpecId + ", " + car.Body.mass.ToString("0") + " kg, interpolation " + car.Body.interpolation + "; places in cm along his way, against the body's own place: shell, front wheel's hub, cabin; camera = how far it stands behind the shell, m");
            float standY = 0f; car.TeleportTo(new Vector3(X, StripY + 0.6f, -900f), Quaternion.identity); for (int i = 0; i < 90; i++) yield return new WaitForFixedUpdate(); standY = car.Body.position.y; Say("stands " + (standY - StripY).ToString("0.000") + " m over the strip");
            foreach (var (what, mph, up) in new[] { ("wreck", 100f, 0.6f), ("barrier", 100f, 0.4f), ("barrier", 45f, 0.4f) })
                foreach (int hz in new[] { 60, 144 })
                {
                    // the start in the step at which the rule has the most to do, found without pictures
                    float best = -1f, phase = 0f; taking = false;
                    RowOn(true); for (int p = 0; p < 8; p++) { most = 0f; yield return Hit(what, mph, up, p / 480f, hz); if (most > best) { best = most; phase = p / 480f; } }
                    Say($"{what} {mph} mph, {hz} pictures: start {phase * 480f:0} of 8, what is drawn stands aside {best * 100f:0.0} cm at most");
                    foreach (var view in new[] { ChaseCamera.View.Hood, ChaseCamera.View.Cockpit, ChaseCamera.View.Chase })
                        foreach (bool on in new[] { false, true })
                        {
                            RowOn(on); ChaseCamera.SetView(view); taking = true; shot = $"{what}{mph:0}_{hz}_{view}_{(on ? "ON" : "OFF")}"; rows.Clear(); most = 0f; yield return Hit(what, mph, up, phase, hz); taking = false;
                            Say("  " + shot + ", hit in picture " + hit); foreach (var r in rows) Say("    " + r);
                        }
                }
            Say("done");
        }

        float most; Transform thing;

        /// <summary>By name, so that this tool also compiles beside scripts without the crash row.</summary>
        static readonly System.Reflection.PropertyInfo aside = typeof(CarController).GetProperty("DrawnOffset");
        static void RowOn(bool on) => (typeof(CarController).GetField("NoCatapultOn") ?? throw new System.InvalidOperationException("these scripts have no crash row")).SetValue(null, on);

        IEnumerator Hit(string what, float mph, float up, float phase, int hz)
        {
            Time.captureDeltaTime = 1f / 60f; float v = mph * Mph, g = 9.81f, vy = Mathf.Sqrt(2f * g * up), rise = vy / g;
            drive = false; applier.SwapCar(); for (int i = 0; i < 5; i++) yield return null; car.manualMode = false; foreach (var mb in car.GetComponentsInChildren<MonoBehaviour>(true)) if (mb is PlayerCarInput || mb is StuckRecovery || mb is EngineTemp) mb.enabled = false;
            var cb = car.GetComponent<CarBody>(); shell = cb.bodyRoot; cabin = car.GetComponentInChildren<CockpitInterior>(true); var box = car.GetComponent<BoxCollider>(); float nose = box.center.z + box.size.z * 0.5f;
            GameObject other;
            if (what == "wreck")
            {
                other = new GameObject("Wreck") { layer = 2 }; other.transform.position = new Vector3(X, StripY + 0.3f, -(box.center.z - box.size.z * 0.5f));   // its tail at z = 0
                var body = Instantiate(shell.gameObject); foreach (var mb in body.GetComponentsInChildren<MonoBehaviour>(true)) DestroyImmediate(mb); body.transform.SetParent(other.transform, false); body.transform.localPosition = shell.localPosition; body.transform.localRotation = shell.localRotation; body.transform.localScale = shell.localScale;
                var b = other.AddComponent<BoxCollider>(); b.center = box.center; b.size = box.size; other.transform.position += Vector3.down * (0.3f + box.center.y - box.size.y * 0.5f - 0.02f);
                var r = other.AddComponent<Rigidbody>(); r.mass = 1400f; r.interpolation = RigidbodyInterpolation.Interpolate; r.collisionDetectionMode = CarController.TrafficSweep;
            }
            else
            {
                var prof = new[] { new Vector2(-0.25f, 0f), new Vector2(0.25f, 0f), new Vector2(0.25f, 0.075f), new Vector2(0.12f, 0.33f), new Vector2(0.075f, 0.81f), new Vector2(-0.075f, 0.81f), new Vector2(-0.12f, 0.33f), new Vector2(-0.25f, 0.075f) }; int n = prof.Length; var vs = new List<Vector3>(); var ts = new List<int>();
                foreach (float x in new[] { -60f, 60f }) foreach (var q in prof) vs.Add(new Vector3(X + x, StripY + q.y, 0.25f + q.x)); for (int i = 0; i < n; i++) { int j = (i + 1) % n; ts.AddRange(new[] { i, j, n + j, i, n + j, n + i }); }
                other = Mesh3("Barrier", vs.ToArray(), ts.ToArray(), Grid(new Color(0.62f, 0.61f, 0.57f), new Color(0.5f, 0.49f, 0.46f)), TreeTrunks.SolidLayer); other.GetComponent<MeshRenderer>().shadowCastingMode = ShadowCastingMode.TwoSided; other.AddComponent<MeshCollider>().sharedMesh = other.GetComponent<MeshFilter>().sharedMesh;
            }
            thing = other.transform;
            // one second on its wheels, then the hop: its top is at the thing's face
            float hopZ = -nose - v * (rise + phase); car.TeleportTo(new Vector3(X, StripY + 0.45f, hopZ - v * 1.5f), Quaternion.identity); car.SetRolling(v); car.Body.linearVelocity = Vector3.forward * v; hold = v; drive = true; Time.captureDeltaTime = 1f / hz; Physics.SyncTransforms();
            while (car.Body.position.z < hopZ - v / 60f) yield return new WaitForFixedUpdate();
            { var p = car.Body.position; float late = (hopZ - p.z) / v; car.Body.linearVelocity = new Vector3(0f, vy - g * (late - 1f / 60f), v); car.Body.angularVelocity = Vector3.zero; }
            frame = 0; hit = -1; lastZ = float.NaN; float until = Time.time + rise + 0.3f; following = true; while (Time.time < until) yield return null; following = false;
            Destroy(other); drive = false; yield return null;
        }
        bool following; float vWas;

        void LateUpdate()
        {
            if (!following || car == null || shell == null) return;
            frame++; Vector3 at = car.transform.position; float vz = car.Body.linearVelocity.z; Vector3 off = aside == null ? Vector3.zero : (Vector3)aside.GetValue(car); most = Mathf.Max(most, off.magnitude);
            if (hit < 0 && frame > 1 && vWas - vz > 2f) hit = frame; vWas = vz; if (!taking) return;
            var b = car.GetComponent<BoxCollider>(); float gap = -(at.z + b.center.z + b.size.z * 0.5f), way = hold * Time.captureDeltaTime; if (gap > way * 6f || hit > 0 && frame > hit + 6) return;
            var hub = car.wheelHubs[0]; float drawn = shell.position.z; rows.Add($"picture {frame,3}: body {at.z * 100f,8:0.0}, drawn this far since the last {(float.IsNaN(lastZ) ? "   -" : ((drawn - lastZ) * 100f).ToString("0.0")),5}, shell {(drawn - at.z) * 100f,6:0.0}, hub {(hub.position.z - at.z) * 100f,6:0.0}, cabin {(cabin != null ? ((cabin.transform.position.z - at.z) * 100f).ToString("0.0") : "-"),6}, camera {drawn - cam.transform.position.z,6:0.00}, aside {off.z * 100f,6:0.0}, speed {vz / Mph,5:0} mph, up {(at.y - StripY) * 100f,4:0} cm"); lastZ = drawn;
            if (!CrashEaseShots.Blind) Png(shot + "_" + frame.ToString("000"));
        }

        void Png(string name)
        {
            const int w = 960, h = 540; var rt = RenderTexture.GetTemporary(w, h, 24, RenderTextureFormat.ARGB32); StreetLights.Push(cam.transform.position, cam.transform.forward);
            var req = new RenderPipeline.StandardRequest { destination = rt }; if (RenderPipeline.SupportsRenderRequest(cam, req)) RenderPipeline.SubmitRenderRequest(cam, req);
            var prev = RenderTexture.active; RenderTexture.active = rt; var tex = new Texture2D(w, h, TextureFormat.RGB24, false); tex.ReadPixels(new Rect(0, 0, w, h), 0, 0); tex.Apply(); RenderTexture.active = prev; RenderTexture.ReleaseTemporary(rt);
            Directory.CreateDirectory(CrashEaseShots.Out); File.WriteAllBytes(Path.Combine(CrashEaseShots.Out, name + ".png"), tex.EncodeToPNG()); Destroy(tex);
        }
    }
}
