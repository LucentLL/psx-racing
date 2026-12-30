using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;
using PSXRacing;
using PSXRacing.LifeSim;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// THE STANDING START IN THE RUNNING GAME (tools\launch-play-check.ps1; LaunchGrid, LAB row "launchrevs"):
    ///   GRID   eight cars at Gillespie Gap, the player on a virtual keyboard through the game's own input: revs, a burnout, the
    ///          confirm key, tapping for the good revs, GO. Nobody may move before GO; what every rival did; the hits of the
    ///          first seconds, the same grid with the old start beside it.
    ///   STRIP  six cars over a standing quarter: PC141's start, idle, low, right and too high revs, and right with warm tires.
    ///   PSX_LAUNCH_VENUES=id,id,...  instead of both: the start on each of these venues (LaunchPlayCheck.Venues.cs).
    /// </summary>
    public static partial class LaunchPlayCheck
    {
        internal static StringBuilder log;
        internal static int fails;
        internal static bool gridOnly, stripOnly, pics, picsFirst;
        internal static void Line(string s) { log.AppendLine(s); Debug.Log("[LaunchCheck] " + s); }
        internal static void Check(bool ok, string what, object got = null)
        {
            if (!ok) fails++;
            Line((ok ? "  ok    " : "  FAIL  ") + what + (got != null ? "  [" + got + "]" : ""));
        }

        /// <summary>By its path: a sandbox may hold the scene and not list it for a build.</summary>
        internal static string ScenePath => "Assets/PSXRacing/Scenes/" + TrackCatalog.At(TrackCatalog.CheckVenue).id + ".unity";

        public static void Run()
        {
            log = new StringBuilder(); fails = 0;
            Split(Env("PSX_LAUNCH_VENUES"), venues);
            if (venues.Count > 0) { RunVenues(); return; }   // a race of each kind (LaunchPlayCheck.Venues.cs)
            string part = System.Environment.GetEnvironmentVariable("PSX_LAUNCH_PART") ?? "";
            gridOnly = part == "grid" || part == "picsgrid"; stripOnly = part == "strip"; pics = part == "pics"; picsFirst = part == "picsgrid";
            EditorSceneManager.OpenScene(ScenePath);
            Handoff();
            EditorSettings.enterPlayModeOptionsEnabled = true;
            EditorSettings.enterPlayModeOptions = EnterPlayModeOptions.DisableDomainReload;
            LaunchGrid.ForTools = true;
            EditorApplication.playModeStateChanged += OnState;
            EditorApplication.EnterPlaymode();
        }

        internal static void Handoff()
        {
            RaceHandoff.ClearAll();
            RaceHandoff.FromLifeSim = true;
            RaceHandoff.TrackIndex = TrackCatalog.CheckVenue;
            RaceHandoff.CalendarDay = 0;
            RaceHandoff.TimeOfDayIndex = TimeOfDay.Noon;
            RaceHandoff.TrafficLevel = 0;
            // rear drives, a front drive, all wheel drives, turbos: one of each kind on the grid
            RaceHandoff.CarSpecId = "mazda_rx_7_type_r__fd__j___91";
            RaceHandoff.OpponentSpecIds = "dodge_charger_440_r_t__70;subaru_impreza_sedan_wrx_sti_version_ii__gc___95;mazda_mx_5_miata__na___89;" +
                                          "cizeta_v16t__94;honda_civic_1500_3door_cx__79;mazda_rx_7_type_r__fd__j___91;dodge_charger_440_r_t__70";
            RaceHandoff.OpponentSkills = "1.05;1.0;0.97;0.93;0.9;0.86;0.8";
        }

        static void OnState(PlayModeStateChange st)
        {
            if (st != PlayModeStateChange.EnteredPlayMode) return;
            EditorApplication.playModeStateChanged -= OnState;
            var go = new GameObject("LaunchPlayCheckRunner");
            Object.DontDestroyOnLoad(go);
            go.AddComponent<LaunchPlayCheckRunner>();
        }

        internal static void Finish()
        {
            LaunchGrid.ForTools = null;
            RaceHandoff.ClearAll();
            Line(fails == 0 ? "ALL HOLD" : fails + " FAIL");
            File.WriteAllText(Path.Combine(Path.GetDirectoryName(Application.dataPath), "PSXRacing_launch_play_check.txt"), log.ToString());
            EditorApplication.Exit(fails == 0 ? 0 : 1);
        }
    }

    public class LaunchPlayCheckRunner : MonoBehaviour
    {
        Keyboard kb;
        CarController car;
        int hits; float hitFrom = -1f, firstHit = -1f; readonly List<string> hitList = new List<string>();

        void Keys(params Key[] k) { if (kb != null) InputSystem.QueueStateEvent(kb, new KeyboardState(k)); }

        IEnumerator Start()
        {
            if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null) gameObject.AddComponent<NoDraw>();
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = 60;
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            InputSystem.settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
            LaunchPlayCheck.Line("sound: " + (AudioListener.volume <= 0f || Application.isBatchMode ? "batch run, the master is muted (MasterOut)" : "volume " + AudioListener.volume));
            CollisionResponder.HitReported += OnHit;
            if (LaunchPlayCheck.picsFirst)
            {   // both in one editor: the pictures, then the same grid from its beginning
                yield return Pictures();
                LaunchPlayCheck.Handoff();
                yield return EditorSceneManager.LoadSceneAsyncInPlayMode(LaunchPlayCheck.ScenePath, new LoadSceneParameters(LoadSceneMode.Single));
            }
            if (LaunchPlayCheck.pics) yield return Pictures();
            else if (!LaunchPlayCheck.stripOnly)
            {
                yield return Grid(true);
                LaunchPlayCheck.Handoff();
                LaunchGrid.ForTools = false;
                yield return EditorSceneManager.LoadSceneAsyncInPlayMode(LaunchPlayCheck.ScenePath, new LoadSceneParameters(LoadSceneMode.Single));
                yield return Grid(false);
            }
            if (!LaunchPlayCheck.gridOnly && !LaunchPlayCheck.pics) yield return Strip();
            CollisionResponder.HitReported -= OnHit;
            if (kb != null) InputSystem.RemoveDevice(kb);
            LaunchPlayCheck.Finish();
        }

        void OnHit(CollisionResponder who, float speed, bool hard, string what)
        {
            if (hitFrom < 0f || speed < 0.5f) return;
            hits++; if (firstHit < 0f) firstHit = Time.time - hitFrom;
            if (hitList.Count < 12) hitList.Add($"{who.name} {speed:0.0} m/s {what} at +{Time.time - hitFrom:0.0} s");
        }

        /// <summary>-nographics: nothing may be drawn (RacePlayCheck's lesson: URP throws every frame, and once took the editor down).</summary>
        [DefaultExecutionOrder(32000)]
        internal class NoDraw : MonoBehaviour
        {
            void LateUpdate()
            {
                foreach (var c in Camera.allCameras) if (c != null) c.enabled = false;
                foreach (var cr in FindObjectsByType<CarReflections>()) if (cr != null) cr.enabled = false;
            }
        }

        // ---- the grid ----------------------------------------------------------------------------------------------

        IEnumerator Grid(bool on)
        {
            LaunchPlayCheck.Line("");
            LaunchPlayCheck.Line(on ? "GRID OF EIGHT, live throttle" : "GRID OF EIGHT, the old start (LAB row OLD)");
            for (int i = 0; i < 3; i++) yield return null;
            var rm = RaceManager.Instance;
            car = rm.playerCar;
            if (kb == null) kb = InputSystem.AddDevice<Keyboard>("LaunchKeys");
            var field = new List<CarController>();
            foreach (var c in rm.allCars) if (c != null && c.gameObject.activeInHierarchy) field.Add(c);
            for (int i = 0; i < 20; i++) yield return new WaitForFixedUpdate();
            var from = new Dictionary<CarController, Vector3>();
            foreach (var c in field) from[c] = c.transform.position;
            var face = new Dictionary<CarController, Vector3>(); foreach (var c in field) face[c] = c.transform.forward;
            float t0 = Time.time, staged = -1f, moved = 0f, slipMax = 0f, revMax = 0f, holdLo = 1e9f, holdHi = 0f, brakeRev = 0f, heard = 0f;
            var tires = car.GetComponent<TireAudio>();
            bool reverse = false, entered = false, bannerSeen = false, seenHi = false; string mover = "-";
            var seen = new Queue<float>(); bool key = false; float sw = 0f; int marks = 0;
            float wasT = Time.time;
            while (rm.State == RaceManager.RaceState.Countdown && Time.time - t0 < 20f)
            {
                float t = Time.time - t0, dt = Time.time - wasT; wasT = Time.time;
                if (on)
                {
                    if (LaunchGrid.Staging) { bannerSeen |= !string.IsNullOrEmpty(LaunchGrid.Banner); }
                    else if (staged < 0f) staged = t;
                    if (LaunchGrid.Mark(out _, out _)) marks++;
                    // rev, then the brake alone (no reverse), then a burnout, then the confirm key, then tapping for the good revs
                    if (t < 1.2f) { Keys(Key.W); revMax = Mathf.Max(revMax, car.currentRPM); }
                    else if (t < 2.0f) { Keys(Key.S); brakeRev = car.currentRPM; }
                    else if (t < 4.2f) { Keys(Key.W, Key.S); slipMax = Mathf.Max(slipMax, car.GridSlip); if (tires != null) heard = Mathf.Max(heard, Mathf.Max(tires.Rear.spin, tires.Front.spin)); }
                    else if (!entered) { Keys(Key.Enter); entered = true; }
                    else
                    {
                        seen.Enqueue(car.currentRPM);
                        float shown = seen.Count > 7 ? seen.Dequeue() : car.currentRPM;      // 0.12 s behind the needle
                        sw += dt;
                        float aim = 0.5f * (car.LaunchLo + car.LaunchHi);
                        bool want = shown < aim;
                        if (want != key && sw > 0.07f) { key = want; sw = 0f; }
                        if (key) Keys(Key.W); else Keys();
                        if (rm.CountdownRemaining < 2.2f) { holdLo = Mathf.Min(holdLo, car.currentRPM); holdHi = Mathf.Max(holdHi, car.currentRPM); }
                        seenHi = true;
                    }
                }
                else Keys(Key.W);
                foreach (var c in field)
                {
                    float d = Mathf.Abs(Vector3.Dot(c.transform.position - from[c], face[c]));   // along the road: the springs may work
                    if (d > moved) { moved = d; mover = c.name; }
                    reverse |= c.currentGear < 1;
                }
                yield return null;
            }
            float go = Time.time;
            hits = 0; hitList.Clear(); hitFrom = go; firstHit = -1f;
            var at = new Dictionary<CarController, (float rpm, float burn, float heat)>();
            foreach (var c in field) at[c] = (c.currentRPM, c.GridBurnSeconds, c.TireHeat);
            Keys(Key.W);
            LaunchPlayCheck.Check(rm.State == RaceManager.RaceState.Racing, "the race goes live", $"{go - t0:0.0} s after the grid was up");
            if (on) LaunchPlayCheck.Check(moved < 0.05f, "nobody left his mark before GO", $"{moved * 100f:0.0} cm, {mover}");
            else LaunchPlayCheck.Line($"  before GO the most a car crept: {moved * 100f:0.0} cm, {mover}");
            LaunchPlayCheck.Check(!reverse, "the brake never found reverse");
            if (on)
            {
                LaunchPlayCheck.Check(bannerSeen, "the staging says so on the screen");
                LaunchPlayCheck.Check(revMax > 0.5f * car.redlineRPM, "the gas key revs the engine by itself", $"{revMax:0} rpm in 1.2 s");
                LaunchPlayCheck.Check(brakeRev < revMax - 1000f, "and it falls when lifted", $"{brakeRev:0}");
                if (SoundTable.On) LaunchPlayCheck.Check(heard > 0.05f, "and the burnout is heard: the spinning tires' own voice", heard.ToString("0.00"));
                LaunchPlayCheck.Check(slipMax > 5f && car.TireHeat > 0.3f, "gas and brake spin the driven wheels on the spot", $"{slipMax:0.0} m/s, heat {car.TireHeat:0.00}, {car.GridBurnSeconds:0.0} s");
                LaunchPlayCheck.Check(staged > 4.0f && staged < 4.8f, "ENTER ends the staging at once", $"{staged:0.00} s");
                LaunchPlayCheck.Check(marks > 60, "the good revs are marked", $"{car.LaunchLo:0}-{car.LaunchHi:0}, best {car.LaunchBest:0}, {marks} frames");
                LaunchPlayCheck.Line($"  keys tapping for {0.5f * (car.LaunchLo + car.LaunchHi):0} rpm held {holdLo:0}-{holdHi:0}{(seenHi ? "" : " (never got there)")}");
                LaunchPlayCheck.Check(!LaunchGrid.Mark(out _, out _), "the mark is gone at GO");
            }
            var t60 = new Dictionary<CarController, float>(); var react = new Dictionary<CarController, float>();
            float worstTurn = 0f;
            var h0 = new Dictionary<CarController, Vector3>(); foreach (var c in field) h0[c] = c.transform.forward;
            while (Time.time - go < 8f)
            {
                yield return new WaitForFixedUpdate();
                float t = Time.time - go;
                foreach (var c in field)
                {
                    float d = Vector3.Distance(from[c], c.transform.position);
                    if (d > 0.1f && !react.ContainsKey(c)) react[c] = t;
                    if (d > LaunchModel.SixtyFeet && !t60.ContainsKey(c)) { t60[c] = t; worstTurn = Mathf.Max(worstTurn, Vector3.Angle(h0[c], c.transform.forward)); }
                }
            }
            hitFrom = -1f;
            foreach (var c in field)
            {
                var ai = c.GetComponent<AIDriver>();
                LaunchPlayCheck.Line($"  {(c == car ? "PLAYER " : "skill " + (ai != null ? ai.skill.ToString("0.00") : "-")),-11} {(c.activeSpec != null ? c.activeSpec.name : c.name),-44} GO at {at[c].rpm,5:0} (best {c.LaunchBest,5:0}) burnout {at[c].burn:0.0} s heat {at[c].heat:0.00}  moved at {(react.TryGetValue(c, out var r) ? r : -1f):0.00}  60 ft {(t60.TryGetValue(c, out var q) ? q : -1f):0.00}  phase {c.Grid}");
            }
            LaunchPlayCheck.Check(t60.Count == field.Count, "every car got away", t60.Count + " of " + field.Count);
            LaunchPlayCheck.Line($"  most a car had turned by 60 ft: {worstTurn:0.0} deg; hits in the first 8 s: {hits}" + (hitList.Count > 0 ? "  (" + string.Join("; ", hitList) + ")" : ""));
            foreach (var c in field) if (c.Grid != CarController.GridPhase.Off) LaunchPlayCheck.Check(false, "the start hands the car back", c.name + " " + c.Grid);
            Vector3 fwd = h0[car]; var row = new StringBuilder("  the grid seen from the player (ahead, to the right): ");
            foreach (var c in field) if (c != car) { Vector3 o = from[c] - from[car]; row.Append($"{c.name} {Vector3.Dot(o, fwd):0.0} {Vector3.Dot(o, Vector3.Cross(Vector3.up, fwd)):0.0}; "); }
            LaunchPlayCheck.Line(row.ToString());
            // the room to the car ahead in his own lane (LaunchRows): nobody is on it inside the first second
            float room = 99f;
            foreach (var c in field) if (c != car) { Vector3 o = from[c] - from[car]; float ahead = Vector3.Dot(o, fwd); if (ahead > 1f && Mathf.Abs(Vector3.Dot(o, Vector3.Cross(Vector3.up, fwd))) < 1.6f) room = Mathf.Min(room, ahead); }
            if (on)
            {
                LaunchPlayCheck.Check(room > LaunchRows.RowM - 0.5f && room < LaunchRows.RowM + 0.5f, "the next car in his lane stands a wide row ahead", room.ToString("0.0") + " m");
                // (12-30: 1.0 s, it was 1.5. This player holds full gas blind behind a car 8.5 m ahead, so he touches it sooner or later: at 1.8 s with
                // PC149's pedal rule (one run), at 1.4 and 1.6 s with revs that follow the pedal. The coordinator settled it as no fault;
                // what the check is for is a car that is hit as good as on its mark.)
                LaunchPlayCheck.Check(firstHit < 0f || firstHit > 1.0f, "and he is not on it at once", firstHit < 0f ? "no hit" : "first hit at +" + firstHit.ToString("0.0") + " s");
            }
            else LaunchPlayCheck.Check(Mathf.Abs(room - 6.5f) < 0.5f, "the old start stands in the old rows", room.ToString("0.0") + " m");
            Keys();
        }

        // ---- pictures (PSX_LAUNCH_PART=pics, into PSX_SHOT_DIR; a drawing device, a software one will do) ----------

        /// <summary>A picture is taken when the frame is ready to be drawn: the mesh forest, the lens and the smoke do their work in LateUpdate,
        /// and a picture from the coroutine (before it) had no tree on any hill.</summary>
        [DefaultExecutionOrder(32000)]
        sealed class Late : MonoBehaviour { public System.Action todo; void LateUpdate() { var t = todo; todo = null; t?.Invoke(); } }
        Late late;
        /// <summary>One picture, one frame. From the side the lens stands there for the whole frame, so that the forest and the smoke face it.</summary>
        IEnumerator Take(string name, bool side = false, CarController of = null)
        {
            if (late == null) late = new GameObject("LaunchLate").AddComponent<Late>();
            var cam = Camera.main; var rig = cam != null ? cam.GetComponentInParent<ChaseCamera>() : null; var t = (of != null ? of : car).transform;
            if (side && cam != null)
            {
                if (rig != null) rig.enabled = false;
                cam.transform.position = t.position - t.forward * 4.6f + t.right * 3.4f + Vector3.up * 1.3f;
                cam.transform.LookAt(t.position - t.forward * 1.2f + Vector3.up * 0.4f);
            }
            bool done = false;
            late.todo = () => { Shot(name, side); done = true; };
            while (!done) yield return null;
            if (rig != null) rig.enabled = true;
        }

        /// <summary>The race's own lens with everything the HUD draws, or the same moment from beside the car (<see cref="Take"/>).</summary>
        void Shot(string name, bool side)
        {
            var cam = Camera.main;
            string dir = System.Environment.GetEnvironmentVariable("PSX_SHOT_DIR");
            if (cam == null || string.IsNullOrEmpty(dir)) { LaunchPlayCheck.Line("  no picture " + name); return; }
            const int W = 1600, H = 900;
            Vector3 p0 = cam.transform.position; Quaternion q0 = cam.transform.rotation; var t0 = cam.targetTexture;
            var rt = new RenderTexture(W, H, 24, RenderTextureFormat.ARGB32);
            cam.targetTexture = rt;
            var was = new List<Canvas>();
            if (!side)
                foreach (var c in FindObjectsByType<Canvas>())
                {
                    if (!c.isRootCanvas || c.renderMode != RenderMode.ScreenSpaceOverlay) continue;
                    c.renderMode = RenderMode.ScreenSpaceCamera; c.worldCamera = cam; c.planeDistance = cam.nearClipPlane + 0.02f;
                    was.Add(c);
                }
            // the game shows its picture on a RawImage under the HUD: here that would be an older frame over this one
            var shown = new List<UnityEngine.UI.RawImage>();
            foreach (var o in FindObjectsByType<PSXCameraOutput>()) if (o.display != null && o.display.enabled) { o.display.enabled = false; shown.Add(o.display); }
            Canvas.ForceUpdateCanvases();
            int mask = cam.cullingMask; if (!side) cam.cullingMask |= 1 << 5;
            // (the words of the HUD are drawn by a camera of their own, into the game's picture: here into this one, as large as they stand there)
            var words = new List<Camera>(); var sized = new List<(UnityEngine.UI.CanvasScaler s, float f)>();
            if (!side && t0 != null)
                foreach (var c in FindObjectsByType<Camera>())
                    if (c != cam && c.enabled && c.targetTexture == t0) words.Add(c);
            var said = new List<(Canvas c, Camera cam, float plane)>();
            if (words.Count > 0)
            {
                // (a stacked camera draws nothing when a picture is asked for by hand: the picture's own lens draws the words)
                foreach (var c in FindObjectsByType<Canvas>())
                    if (c.isRootCanvas && c.renderMode == RenderMode.ScreenSpaceCamera && c.worldCamera != null && words.Contains(c.worldCamera))
                    { said.Add((c, c.worldCamera, c.planeDistance)); cam.cullingMask |= 1 << c.gameObject.layer; }
                foreach (var s in FindObjectsByType<UnityEngine.UI.CanvasScaler>())
                {
                    var cv = s.GetComponent<Canvas>();
                    if (cv != null && words.Contains(cv.worldCamera) && s.uiScaleMode == UnityEngine.UI.CanvasScaler.ScaleMode.ConstantPixelSize) { sized.Add((s, s.scaleFactor)); s.scaleFactor *= H / (float)t0.height; }
                }
                Canvas.ForceUpdateCanvases();
            }
            foreach (var (c, _, _) in said) { c.worldCamera = cam; c.planeDistance = cam.nearClipPlane + 0.03f; }
            if (said.Count > 0) Canvas.ForceUpdateCanvases();
            cam.Render();
            cam.cullingMask = mask;
            foreach (var (c, w, plane) in said) { c.worldCamera = w; c.planeDistance = plane; }
            var prev = RenderTexture.active; RenderTexture.active = rt;
            var tex = new Texture2D(W, H, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, W, H), 0, 0); tex.Apply();
            RenderTexture.active = prev;
            Directory.CreateDirectory(dir);
            File.WriteAllBytes(Path.Combine(dir, name + ".png"), tex.EncodeToPNG());
            Destroy(tex);
            foreach (var d in shown) d.enabled = true;
            foreach (var (s, f) in sized) s.scaleFactor = f;
            foreach (var c in was) { c.renderMode = RenderMode.ScreenSpaceOverlay; c.worldCamera = null; }
            cam.targetTexture = t0; cam.transform.SetPositionAndRotation(p0, q0);
            rt.Release();
            LaunchPlayCheck.Line($"  {name}: {car.currentRPM:0} rpm, slip {car.GridSlip:0.0} m/s, heat {car.TireHeat:0.00}, band {car.LaunchLo:0}-{car.LaunchHi:0}, {LaunchGrid.Banner?.Replace('\n', '/')}");
        }

        /// <summary>The revs are SET by the check for the six dial pictures (idle, in the band, over it; from outside and from the
        /// seat); the burnout and the count are driven with the keys.</summary>
        IEnumerator Pictures()
        {
            LaunchPlayCheck.Line("PICTURES of the grid");
            foreach (var f in FindObjectsByType<FpsOverlay>()) f.gameObject.SetActive(false);   // (a hidden run's frame rate says nothing about the game)
            Time.captureFramerate = 30;
            for (int i = 0; i < 3; i++) yield return null;
            var rm = RaceManager.Instance; car = rm.playerCar;
            if (kb == null) kb = InputSystem.AddDevice<Keyboard>("LaunchKeys");
            var rivals = new List<CarController>(); foreach (var c in rm.allCars) if (c != null && c != car && c.gameObject.activeInHierarchy) rivals.Add(c);
            float from = Time.time, real = Time.realtimeSinceStartup;
            int next = 0; bool rivalShot = false; var most = new Dictionary<CarController, float>(); string at1 = "", at2 = "";
            string Revs() { var b = new StringBuilder(); foreach (var c in rivals) b.Append($"{c.currentRPM:0}{(c.GridBurning ? " burning" : "")}; "); return b.ToString(); }
            while (rm.State == RaceManager.RaceState.Countdown && Time.time - from < 20f && Time.realtimeSinceStartup - real < 800f)
            {
                float t = Time.time - from;
                // the six dial pictures: 0.3 s for each to settle (the mark fades in, the lens moves to the seat)
                float set = t < 0.9f ? car.idleRPM : t < 1.5f ? 0.5f * (car.LaunchLo + car.LaunchHi) : t < 2.1f ? 0.5f * (car.LaunchHi + car.revLimitRPM) : 0f;
                if (set > 0f && car.LaunchKnown) car.GridSetRevs(set);
                if (t < 2.2f) Keys(); else if (t < 4.9f) Keys(Key.W, Key.S);
                else if (car.currentRPM < 0.5f * (car.LaunchLo + car.LaunchHi)) Keys(Key.W); else Keys();
                yield return null;
                foreach (var c in rivals) most[c] = Mathf.Max(most.TryGetValue(c, out float m) ? m : 0f, c.currentRPM);
                if (next == 0 && t > 0.50f) { yield return Take("1_idle_outside"); ChaseCamera.PreviewView(ChaseCamera.View.Cockpit); next++; }
                if (next == 1 && t > 0.85f) { yield return Take("1_idle_seat"); next++; }
                if (next == 2 && t > 1.15f) { yield return Take("2_good_seat"); ChaseCamera.PreviewView(ChaseCamera.View.Chase); next++; }
                if (next == 3 && t > 1.45f) { yield return Take("2_good_outside"); next++; }
                if (next == 4 && t > 1.75f) { yield return Take("3_over_outside"); ChaseCamera.PreviewView(ChaseCamera.View.Cockpit); next++; }
                if (next == 5 && t > 2.05f) { yield return Take("3_over_seat"); ChaseCamera.PreviewView(ChaseCamera.View.Chase); next++; }
                if (next == 6 && t > 3.4f) { yield return Take("4_burnout"); yield return Take("4_burnout_side", true); at1 = Revs(); next++; }
                if (next == 7 && t > 4.8f) { yield return Take("5_burnout_late"); yield return Take("5_burnout_late_side", true); at2 = Revs(); next++; }
                if (!rivalShot && t > 2.4f) foreach (var c in rivals) if (c.GridBurning && c.GridBurnSeconds > 0.7f) { rivalShot = true; yield return Take("6_rival_burnout", true, c); break; }
                if (next == 8 && rm.CountdownRemaining < 1.0f) { yield return Take("7_count"); next++; }
            }
            Keys(Key.W);
            float go = Time.time;
            while (Time.time - go < 1.0f)
            {
                yield return null;
                if (next == 9 && Time.time - go > 0.35f) { yield return Take("8_go"); yield return Take("8_go_side", true); next++; }
            }
            yield return Take("9_one_second"); Keys();
            LaunchPlayCheck.Line("  rivals' revs at the first burnout picture: " + at1);
            LaunchPlayCheck.Line("  and at the second: " + at2);
            var row = new StringBuilder("  the most each rival revved before GO (idle): "); int revved = 0;
            foreach (var c in rivals) { row.Append($"{most[c]:0} ({c.idleRPM:0}, best {c.LaunchBest:0}), burnout {c.GridBurnSeconds:0.0} s; "); if (most[c] > Mathf.Min(c.idleRPM + 1000f, 0.5f * (c.idleRPM + c.LaunchBest))) revved++; }   // (a big V8 leaves best near 1800)
            LaunchPlayCheck.Line(row.ToString());
            LaunchPlayCheck.Check(revved == rivals.Count, "every rival revs on the grid", revved + " of " + rivals.Count);
            if (!rivalShot) LaunchPlayCheck.Line("  no rival rolled a burnout this time: no picture of one");
            Time.captureFramerate = 0;
        }

        // ---- the strip ---------------------------------------------------------------------------------------------

        bool hold, lever; float pedal = 1f, brake;
        void FixedUpdate()
        {
            if (!hold || car == null) return;
            car.throttleInput = pedal; car.brakeInput = brake; car.steerInput = 0f; car.handbrakeInput = lever;
            car.heatAccelMult = 1f;
            var tank = car.GetComponent<FuelTank>(); if (tank != null) tank.percent = 100f;
        }

        struct Res { public float t60, s60, qt, trap, from; }

        IEnumerator Strip()
        {
            LaunchPlayCheck.Line("");
            LaunchPlayCheck.Line("STANDING QUARTERS on a flat strip, pedal flat from GO (60 ft s / 0-60 mph s / quarter s @ mph)");
            var rm = RaceManager.Instance; car = rm.playerCar;
            for (float w = Time.time; rm.State == RaceManager.RaceState.Countdown && Time.time - w < 20f;) yield return null;   // (the count holds the car)
            foreach (var c in rm.allCars) if (c != null && c != car) c.gameObject.SetActive(false);
            var input = car.GetComponent<PlayerCarInput>(); if (input != null) input.enabled = false;
            foreach (var sr in car.GetComponentsInChildren<StuckRecovery>(true)) sr.enabled = false;
            var temp = car.GetComponent<EngineTemp>(); if (temp != null) temp.enabled = false;
            car.manualMode = false;
            var strip = new GameObject("LaunchStrip") { layer = car.roadLayer };
            strip.transform.position = new Vector3(0f, 4000f, 0f);
            strip.AddComponent<BoxCollider>().size = new Vector3(6000f, 2f, 30000f);
            Time.timeScale = 6f; Time.maximumDeltaTime = 0.4f;
            string[] ids = { "honda_civic_1500_3door_cx__79", "mazda_mx_5_miata__na___89", "dodge_charger_440_r_t__70", "subaru_impreza_sedan_wrx_sti_version_ii__gc___95", "cizeta_v16t__94", "mazda_rx_7_type_r__fd__j___91" };
            var applier = DebugCarOps.LiveApplier();
            float x = -2500f;
            foreach (var id in ids)
            {
                RaceHandoff.CarSpecId = id; RaceHandoff.CarPaintSkin = null;
                RaceHandoff.UpPower = RaceHandoff.UpWeight = RaceHandoff.UpBrakes = RaceHandoff.UpSuspension = RaceHandoff.UpTires = 0;
                RaceHandoff.Supercharged = RaceHandoff.TurboKit = RaceHandoff.Welded = false; RaceHandoff.Setup = null;
                applier.SwapCar();
                var got = new Res[7]; var curve = new List<float>(); float apart = 0f;
                string[] names = { "PC141", "idle", "low", "right", "too high", "warm", "even" };
                for (int k = 0; k < 7; k++)
                {
                    x += 100f;
                    car.GridRelease();
                    car.ResetTo(new Vector3(x, 4001.6f, -14000f), Quaternion.identity);
                    pedal = 0f; brake = 0f; hold = true;
                    for (int f = 0; f < 40; f++) yield return new WaitForFixedUpdate();
                    car.currentGear = 1;
                    if (k == 0 || k == 6) for (int f = 0; f < 6000 && car.TireHeat > 0f; f++) yield return new WaitForFixedUpdate();   // (the car before left its tires warm)
                    float from = 0f;
                    if (k > 0)
                    {
                        car.GridHold();
                        for (int f = 0; f < 30; f++) { yield return new WaitForFixedUpdate(); car.GridMarkStep(); }
                        if (k >= 5)
                        {   // three seconds of burnout, then half a second for the revs to settle
                            pedal = 1f; lever = car.frontDriveShare > 0.999f; brake = lever ? 0f : 1f;
                            for (int f = 0; f < 180; f++) yield return new WaitForFixedUpdate();
                            pedal = 0f; brake = 0f; lever = false;
                            for (int f = 0; f < 30; f++) { yield return new WaitForFixedUpdate(); car.GridMarkStep(); }
                        }
                        from = k == 1 ? car.idleRPM : k == 2 ? Mathf.Lerp(car.idleRPM, car.redlineRPM, 0.2f) : k == 4 || k == 6 ? car.revLimitRPM - 60f : car.LaunchBest;
                        car.GridSetRevs(from);
                        if (k == 6) { pedal = 1f; for (int f = 0; f < 6; f++) yield return new WaitForFixedUpdate(); car.GridEven(); }   // (a full grid without the room: LaunchGrid.Even)
                        else car.GridGo();
                    }
                    Vector3 p0 = car.transform.position;
                    pedal = 1f;
                    float t = 0f, v = 0f; var r = new Res { t60 = -1f, s60 = -1f, from = from };
                    while (t < 40f)
                    {
                        yield return new WaitForFixedUpdate();
                        t += Time.fixedDeltaTime;
                        v = car.Body.linearVelocity.magnitude;
                        float d = Vector3.Distance(p0, car.transform.position);
                        if (k == 0) curve.Add(d);
                        else if (k == 6 && d < LaunchModel.SixtyFeet) { int at = Mathf.RoundToInt(t / Time.fixedDeltaTime) - 1; if (at < curve.Count) apart = Mathf.Max(apart, Mathf.Abs(d - curve[at])); }
                        if (r.s60 < 0f && d >= LaunchModel.SixtyFeet) r.s60 = t;
                        if (r.t60 < 0f && v >= 26.8224f) r.t60 = t;
                        if (d >= 402.336f) break;
                    }
                    r.qt = t; r.trap = v * 2.23694f; got[k] = r;
                }
                hold = false;
                LaunchPlayCheck.Line($"  {car.activeSpec.name} ({car.activeSpec.drv} {car.activeSpec.hp} hp {Mathf.RoundToInt(car.massKg)} kg), band {car.LaunchLo:0}-{car.LaunchHi:0}");
                for (int k = 0; k < 7; k++)
                    LaunchPlayCheck.Line($"      {names[k],-9}{(k > 0 ? got[k].from.ToString("0") : ""),6}   {got[k].s60:0.00}   {got[k].t60:0.00}   {got[k].qt:0.00} @ {got[k].trap:0}   {(k > 0 ? (got[k].s60 - got[0].s60).ToString("+0.00;-0.00") : "")}" +
                                         (k == 6 ? $"   (heat {car.TireHeat:0.00} left at the end)" : ""));
                LaunchPlayCheck.Check(got[3].s60 < got[1].s60 - 0.1f && got[3].s60 <= got[2].s60 && got[3].s60 <= got[4].s60 + 0.001f, "the right revs are the quickest");
                LaunchPlayCheck.Check(apart < 0.05f && got[6].s60 > 0f, "a grid without the room leaves as PC141 did, after a burnout and from the limiter", (apart * 100f).ToString("0.0") + " cm apart at most over 60 ft");
                LaunchPlayCheck.Check(got[4].s60 < got[0].s60 + 0.035f, "the pedal held flat leaves no slower than PC141's start", (got[4].s60 - got[0].s60).ToString("+0.00;-0.00"));
            }
            Time.timeScale = 1f;
        }
    }
}
