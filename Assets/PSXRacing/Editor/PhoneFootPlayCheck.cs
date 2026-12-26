using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.UI;
using PSXRacing.Devices;
using PSXRacing.LifeSim;
using PSXRacing.OnFoot;
using PSXRacing.Town;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// THE PHONE ON FOOT, PLAYED in the real street (LAB "phoneover"), headless and silent:
    ///   1. into his own house by the menu's way; P takes the phone out, he stands still, ESC puts it away and does not pause;
    ///   2. in the garage: the mechanic, dialed and answered; START pauses over the talk and ESC gives the talk back; 0 hangs up;
    ///   3. a shop rings while he stands there; P, the estimate, hung up, he walks on;
    ///   4. the truck takes a car while he talks: the street is loaded again without it;
    ///   5. at the pizza shop: an answer that leads home has to wait, the talk goes on;
    ///   6. as close as he can get to a wall in the garage, in the house and at Tony's, and beside a car, at three window shapes:
    ///      the whole handset is in the picture (counted, pixel by pixel) and nothing lies over it.
    /// The row "phoneover" is as the game starts it: this check does not switch it on.
    ///   Unity.exe -batchmode -psx-mute -projectPath &lt;sandbox&gt; -executeMethod PSXRacing.EditorTools.PhoneFootPlayCheck.Run   (no -quit; it photographs)
    ///   -> PSXRacing_phonefoot_play_check.txt, Screenshots/phone1225/foot_*.png
    /// </summary>
    public static class PhoneFootPlayCheck
    {
        internal static StringBuilder log;
        internal static int failures;
        internal static string Root => Path.GetDirectoryName(Application.dataPath);
        internal static string Shots => Path.Combine(Root, "Screenshots", "phone1225");

        public static void Run()
        {
            log = new StringBuilder();
            failures = 0;
            var scenes = EditorBuildSettings.scenes;
            if (scenes.Length == 0 || !File.Exists(scenes[0].path) || TownLayout.HomeSceneIndex <= 0) { Check(false, "the LifeHome and Town scenes are built"); Finish(); EditorApplication.Exit(1); return; }
            Directory.CreateDirectory(Shots);
            HomeMenu.On = true;
            ShopTalk.On = true;
            ShopTalk.FullDayOverride = 0;
            ShopTalk.Ringing = null;
            bool asStarted = PhoneLine.On;
            Check(asStarted && LabSwitches.Find("phoneover").Default, "the phone over the screen is ON as the game starts", "LAB row: " + (LabSwitches.Find("phoneover").Default ? "ON" : "OFF") + ", code: " + (asStarted ? "ON" : "OFF") + ", PSX_PHONEOVER: " + (Environment.GetEnvironmentVariable("PSX_PHONEOVER") ?? "not set"));
            PhoneLine.On = true;   // (so that the rest still tells something when it was not)
            Debug.Log("[phone on foot] " + PhoneModelImport.Apply());
            LifeSimManager.UseScratchSave("PhoneFootPlayCheck");   // (a new game is started and saved: under its own key)
            LifeSimManager.StartNewGame("Foot Check", 24, LifeRules.DefaultJobIndex);
            var S = LifeSimManager.State;
            S.day = 40; S.slotIndex = 1; S.money = 9000; S.health = 100f; S.jobFrom = Duty.Ord(400, 0);
            var spec = CarCatalog.All.First(c => !c.IsRaceCar && !c.IsRallyCar && c.origin == "jpn" && CarShell.DefFor(c) != null && c.price < 25000);
            S.cars.Clear();
            for (int i = 0; i < 3; i++)
            {
                var car = CarMarket.MakeOwnedCar(S, spec, 85, 60000f, spec.price);
                if (!S.cars.Contains(car)) S.cars.Add(car);
                car.faults.Clear();
                car.fuel = 95f; car.tires = car.engine = car.coolant = 90f;
            }
            S.activeCar = S.cars[0].id;
            foreach (var id in new[] { "ball_joint", "alternator" }) { var f = FaultCatalog.MakeById(id, "jpn"); f.hidden = false; f.diagnosed = true; S.cars[1].faults.Add(f); }
            HomeCalls.Tow(S, S.cars[1], "mechanic");
            CarMarket.RefreshListings(S);
            Duty.lastNotice = null;
            Places.lastHeard = null;
            LifeSimManager.Save();
            RaceHandoff.ClearAll();
            LifeHomeScreen.PendingTab = "garagewalk";   // (MY CARS' own way into the house)
            EditorSceneManager.OpenScene(scenes[0].path);
            EditorSettings.enterPlayModeOptionsEnabled = true;
            EditorSettings.enterPlayModeOptions = EnterPlayModeOptions.DisableDomainReload;
            EditorApplication.playModeStateChanged += OnState;
            EditorApplication.EnterPlaymode();
        }

        static void OnState(PlayModeStateChange s)
        {
            if (s != PlayModeStateChange.EnteredPlayMode) return;
            EditorApplication.playModeStateChanged -= OnState;
            var go = new GameObject("PhoneFootCheckRunner");
            UnityEngine.Object.DontDestroyOnLoad(go);
            go.AddComponent<PhoneFootCheckRunner>();
        }

        internal static void Check(bool ok, string what, object got = null)
        {
            if (!ok) failures++;
            string line = "  " + (ok ? "ok   " : "FAIL ") + what + (got != null ? "  [" + got + "]" : "");
            log.AppendLine(line);
            Debug.Log("[phone on foot]" + line);
        }

        internal static void Finish()
        {
            log.AppendLine(failures == 0 ? "THE PHONE ON FOOT: ALL PLAYED." : failures + " FAILURE(S).");
            File.WriteAllText(Path.Combine(Root, "PSXRacing_phonefoot_play_check.txt"), log.ToString());
            Debug.Log(log.ToString());
        }
    }

    public class PhoneFootCheckRunner : MonoBehaviour
    {
        static void Check(bool ok, string what, object got = null) => PhoneFootPlayCheck.Check(ok, what, got);
        static LifeState S => LifeSimManager.State;
        const BindingFlags Any = BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance;
        Gamepad pad;
        Keyboard keys;
        LifeHomeScreen menu;
        float stopAt;
        InputSettings.BackgroundBehavior backgroundWas;
        InputSettings.EditorInputBehaviorInPlayMode behaviourWas;

        static IEnumerator Frames(int n) { for (int i = 0; i < n; i++) yield return null; }
        T Get<T>(string name) => (T)typeof(LifeHomeScreen).GetField(name, Any).GetValue(menu);
        void Call(string name) => typeof(LifeHomeScreen).GetMethod(name, Any).Invoke(menu, null);
        PhoneOver Over { get { var o = Get<PhoneOver>("over"); return o != null && o.Up ? o : null; } }
        static FirstPersonWalk Walk => FindFirstObjectByType<FirstPersonWalk>();
        static FootScreen Line => ForecourtMode.Instance != null ? ForecourtMode.Instance.Screen : null;
        static string Told(FootScreen s) => s == null ? "" : (string)typeof(FootScreen).GetField("toast", Any).GetValue(s) ?? "";

        IEnumerator Press(GamepadButton b)
        {
            InputSystem.QueueStateEvent(pad, new GamepadState().WithButton(b));
            yield return Frames(3);
            InputSystem.QueueStateEvent(pad, new GamepadState());
            yield return Frames(4);
        }
        IEnumerator Type(Key k)
        {
            InputSystem.QueueStateEvent(keys, new KeyboardState(k));
            yield return Frames(3);
            InputSystem.QueueStateEvent(keys, new KeyboardState());
            yield return Frames(4);
        }
        IEnumerator Until(Func<bool> ok, float seconds)
        {
            float end = Time.realtimeSinceStartup + seconds;
            while (!ok() && Time.realtimeSinceStartup < end) yield return null;
            yield return Frames(3);
        }
        static bool At(PhoneStep s) => PhoneLine.Now != null && PhoneLine.Now.step == s;

        void Update() { if (stopAt > 0f && Time.realtimeSinceStartup > stopAt) { Check(false, "finished in time"); Done(); } }

        /// <summary>He is stood at a place (no walk): what he would be looking at there.</summary>
        static IEnumerator Stand(Vector3 at, Vector3 look)
        {
            var w = Walk;
            var cc = w.GetComponent<CharacterController>();
            cc.enabled = false;
            var to = look - at; to.y = 0f;
            if (Physics.Raycast(at + Vector3.up * 1.2f, Vector3.down, out var hit, 4f, ~(1 << 2), QueryTriggerInteraction.Ignore)) at.y = hit.point.y + 0.08f;
            w.transform.SetPositionAndRotation(at, Quaternion.LookRotation(to, Vector3.up));
            w.SnapYawToTransform();
            cc.enabled = true;
            yield return new WaitForSecondsRealtime(0.8f);
        }

        IEnumerator Arrived(string what)
        {
            yield return Until(() => ForecourtMode.OnFoot && HomeArrival.Settled && FindFirstObjectByType<PhoneInHand>() != null, 150f);
            yield return Frames(20);
            var hand = FindFirstObjectByType<PhoneInHand>();
            Check(ForecourtMode.OnFoot && hand != null, what);
            menu = hand != null ? hand.GetComponentInChildren<LifeHomeScreen>() : null;
        }

        IEnumerator Start()
        {
            stopAt = Time.realtimeSinceStartup + 2700f;   // (the street, loaded twice, in software; the pictures by the walls)
            yield return Arrived("on foot at his own house, the phone on him");
            if (menu == null) { Done(); yield break; }
            backgroundWas = InputSystem.settings.backgroundBehavior;
            behaviourWas = InputSystem.settings.editorInputBehaviorInPlayMode;
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            InputSystem.settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
            pad = InputSystem.AddDevice<Gamepad>();
            keys = InputSystem.AddDevice<Keyboard>();
            yield return Frames(5);

            // ---- 1. out and away ----
            Check(PhoneLine.Here, "there is a phone here");
            Check(FindFirstObjectByType<PhoneInHand>().AtHome, "and he is at home", Line.place);
            yield return Type(Key.P);
            Check(Over != null && At(PhoneStep.PickUp), "P: the phone is in his hand", PhoneLine.Now);
            Check(Walk == null || !Walk.enabled, "he stands still");
            Check(!FindFirstObjectByType<FootInteractor>(FindObjectsInactive.Include).enabled && !Line.show, "nothing else is on offer");
            yield return Type(Key.Escape);
            Check(Over == null && PhoneLine.Now == null && !PauseMenu.IsOpen, "ESC puts it away, and pauses nothing");
            Check(Walk.enabled && Line.show, "he walks on");

            // ---- 2. the garage, the mechanic ----
            var g = FindFirstObjectByType<GarageWorld>();
            var bay = g.bays[0];
            yield return Stand(bay.position + bay.right * 1.9f + bay.forward * 1.7f, bay.position - bay.forward * 0.6f);
            var hold = GameObject.Find("GarageCanvas") != null ? GameObject.Find("GarageCanvas").GetComponent<Canvas>() : null;
            yield return Shot("foot_garage_hint", 1920, 1080, hold);
            yield return Press(GamepadButton.Select);
            Check(Over != null, "the pad's VIEW: the phone, in the garage");
            yield return Shot("foot_garage_numbers", 1920, 1080);
            typeof(LifeHomeScreen).GetMethod("OverDial", Any).Invoke(menu, new object[] { "mechanic", "", "" });
            yield return Until(() => At(PhoneStep.Talk), 14f);
            Check(At(PhoneStep.Talk) && Get<Talk>("talk") != null, "the mechanic answers", Get<Talk>("talk")?.Said);
            yield return Shot("foot_garage_talk", 1920, 1080);
            yield return Shot("foot_garage_talk_43", 1440, 1080);
            yield return Press(GamepadButton.Start);
            Check(PauseMenu.IsOpen && Over != null, "START pauses, over the talk");
            yield return Type(Key.Escape);
            Check(!PauseMenu.IsOpen && Over != null && At(PhoneStep.Talk), "ESC goes on: the talk is still there", PhoneLine.Now);
            yield return Type(Key.Digit0);
            Check(Over != null && At(PhoneStep.PickUp) && !Walk.enabled, "0: hung up, the numbers again, as he came from them", PhoneLine.Now);
            yield return Type(Key.Digit0);
            Check(Over == null && Walk.enabled, "0 again: put away, he walks on");

            // ---- 3. it rings ----
            yield return Until(() => !PhoneLine.Busy, 2f);
            var car = S.cars[1];
            ShopTalk.Look(S, ShopTalk.StartLook(S, car, Places.ById("mechanic"), false));
            var m = new PhoneMessage { place = "mechanic", carId = car.id, kind = ShopTalk.MsgEstimate, ord = Duty.NowOrd(S) };
            ShopTalk.Book(S).messages.Clear();
            ShopTalk.Book(S).messages.Add(m);
            ShopTalk.Ringing = m;
            yield return Until(() => At(PhoneStep.Bell), 3f);
            Check(At(PhoneStep.Bell) && Over != null, "a shop calls: it rings in the garage", PhoneLine.Now);
            yield return Shot("foot_garage_rings", 1920, 1080);
            yield return Type(Key.P);
            yield return Until(() => At(PhoneStep.Talk), 6f);
            Check(At(PhoneStep.Talk) && m.heard, "P: picked up, the estimate", Get<Talk>("talk")?.Said);
            Check(PhoneLine.On, "the row is still on");
            yield return Shot("foot_garage_estimate", 1920, 1080);
            if (PhoneLine.Now != null) PhoneLine.HangUp();
            yield return Frames(6);
            Check(Over == null && Walk.enabled, "hung up, he walks on");

            // ---- 3b. close to things ----
            yield return Beside("garage_wall", bay.position + bay.right * 1.9f + bay.forward * 1.7f, false, null);
            yield return Beside("garage_car", bay.position, true, null);
            if (g.beds.Length > 0) yield return Beside("house_wall", g.beds[0].position, false, null);
            else Check(false, "the house has a bed to stand by");

            // ---- 4. the truck ----
            int before = CarWhere.HomeOrder(S).Count;
            yield return Type(Key.P);
            string no = HomeCalls.Tow(S, S.cars[2], "mechanic");   // (the truck's own pages are PhonePlayCheck's)
            Check(no == null && Over != null, "the truck takes a car while he is on the phone", no);
            var old = menu;
            yield return Type(Key.Escape);
            yield return Until(() => old == null, 60f);
            yield return Arrived("the street is loaded again");
            if (menu == null) { Done(); yield break; }
            yield return Frames(30);
            Check(CarWhere.HomeOrder(S).Count == before - 1 && Told(Line).Length > 0, "without the car, and he is told", Told(Line));

            // ---- 5. at the pizza shop ----
            var town = FindFirstObjectByType<TownWorld>();
            var hook = town.pizzaHooks[town.pizzaHooks.Length - 1];
            yield return Stand(new Vector3(hook.position.x, 1f, hook.position.z), hook.position - hook.forward * 3f);
            yield return Stand(new Vector3(hook.position.x, 1f, hook.position.z) - hook.forward * 0.7f, hook.position - hook.forward * 3f);   // (the header names a place after a few steps)
            Check(!FindFirstObjectByType<PhoneInHand>().AtHome, "at the pizza shop he is out", Line.place);
            yield return Type(Key.P);
            typeof(LifeHomeScreen).GetMethod("OverDial", Any).Invoke(menu, new object[] { "event:rookie", PhoneLine.AboutEvent, "rookie" });
            yield return Until(() => At(PhoneStep.Talk), 14f);
            Check(At(PhoneStep.Talk), "a call from there: an organizer", Get<Talk>("talk")?.Said);
            var said = new List<string>();
            foreach (var b in Over.Body.GetComponentsInChildren<Button>())
                if (b.name.StartsWith("Btn_talk_")) said.Add(string.Join(" ", b.GetComponentsInChildren<Text>().Select(t => t.text).Where(t => t.Length > 1)));
            Check(said.Count > 2 && said.Distinct().Count() == said.Count, "with three cars of one model every answer reads differently", string.Join(" | ", said));
            yield return Shot("foot_pizza_talk", 1920, 1080);
            typeof(LifeHomeScreen).GetMethod("PhoneDoor", Any).Invoke(menu, new object[] { "market" });
            yield return Frames(4);
            Check(Over != null && At(PhoneStep.Talk) && Get<string>("tab") != "market", "what leads home has to wait, the talk goes on");
            yield return Type(Key.Digit0);
            yield return Type(Key.Digit0);
            Check(Over == null && Walk.enabled, "hung up and put away in the shop, he walks on");
            yield return Beside("pizza_wall", hook.position - hook.forward * 0.7f, false, hook);
            Done();
        }

        // ------------------------------------------------------------------
        //  close to a wall, beside a car
        // ------------------------------------------------------------------

        static bool OfACar(Collider c)
        {
            if (c.GetComponentInParent<CarController>() != null) return true;
            for (var t = c.transform; t != null; t = t.parent) if (t.name.IndexOf("shell", StringComparison.OrdinalIgnoreCase) >= 0 || t.name.IndexOf("OwnedCar", StringComparison.OrdinalIgnoreCase) >= 0) return true;
            return Get2(c.transform);
        }
        /// <summary>One of the cars standing in the bays (GarageWorld keeps them to itself).</summary>
        static bool Get2(Transform t)
        {
            var g = FindFirstObjectByType<GarageWorld>();
            if (g == null) return false;
            foreach (var st in (IEnumerable)typeof(GarageWorld).GetField("bayStates", Any).GetValue(g))
            {
                var shell = (Transform)st.GetType().GetField("shell").GetValue(st);
                if (shell != null && t.IsChildOf(shell)) return true;
            }
            return false;
        }

        /// <summary>The nearest place where he can stand right against a wall (or a car): as close as his own body lets him, and free.</summary>
        static bool Close(Vector3 from, bool car, out Vector3 at, out Vector3 normal, out string what)
        {
            var cc = Walk.GetComponent<CharacterController>();
            float gap = cc.radius + cc.skinWidth + 0.005f, best = float.MaxValue;
            at = normal = Vector3.zero; what = "nothing found";
            for (float r = 0f; r <= (car ? 0f : 1.5f); r += 0.75f)
                for (int i = 0; i < 24; i++)
                {
                    var d = Quaternion.Euler(0f, i * 15f, 0f) * Vector3.forward;
                    var o = from + Vector3.up * (car ? 0.65f : 1.1f) + (r > 0f ? Quaternion.Euler(0f, i * 45f, 0f) * Vector3.forward * r : Vector3.zero);
                    if (car) { o += d * 4f; d = -d; }   // (from outside, toward it)
                    // (a wall: the first thing that way; a car: the first of a car that way, the garage's own walls are nearer)
                    var hit = Physics.RaycastAll(o, d, car ? 4f : 9f, ~(1 << 2), QueryTriggerInteraction.Ignore).Where(x => x.collider != cc && (!car || OfACar(x.collider))).OrderBy(x => x.distance).FirstOrDefault();
                    if (hit.collider == null || OfACar(hit.collider) != car) continue;
                    var n = hit.normal; n.y = 0f;
                    if (n.sqrMagnitude < 0.5f) continue;
                    n.Normalize();
                    // a wall goes on upward to over his eyes; a car does not have to
                    if (!car && (!Physics.Raycast(hit.point + n * 0.3f + Vector3.up * 0.7f, -n, out var up, 0.45f, ~(1 << 2), QueryTriggerInteraction.Ignore) || Mathf.Abs(up.distance - 0.3f) > 0.06f)) continue;
                    var p = hit.point + n * gap;
                    if (!Physics.Raycast(new Vector3(p.x, hit.point.y + 0.2f, p.z), Vector3.down, out var floor, 3f, ~(1 << 2), QueryTriggerInteraction.Ignore)) continue;
                    p.y = floor.point.y;
                    if (Physics.OverlapCapsule(p + Vector3.up * 0.42f, p + Vector3.up * 1.45f, cc.radius, ~(1 << 2), QueryTriggerInteraction.Ignore).Any(c => c != cc)) continue;
                    if (hit.distance + r >= best) continue;
                    best = hit.distance + r; at = p; normal = n; what = hit.collider.name;
                }
            return best < float.MaxValue;
        }

        IEnumerator Beside(string name, Vector3 from, bool car, Transform within)
        {
            if (!Close(from, car, out var at, out var n, out var what)) { Check(false, name + ": a place to stand against", what); yield break; }
            // the wall at his right hand, where the handset is; then straight in front of him
            foreach (var (view, turn) in new[] { ("right", -55f), ("front", 0f) })
            {
                var look = Quaternion.Euler(0f, turn, 0f) * -n;
                yield return Stand(at, at + look);
                var w = Walk.transform;
                var off = w.position - at; off.y = 0f;
                Check(off.magnitude < 0.12f, name + " " + view + ": he stands against it", what + ", moved " + off.magnitude.ToString("0.00") + " m");
                yield return Type(Key.P);
                yield return Until(() => Over != null, 2f);
                yield return new WaitForSecondsRealtime(0.8f);
                Check(Over != null, name + " " + view + ": the phone is out");
                if (Over == null) continue;
                Check(OverIt(out var above), name + " " + view + ": the game draws it after the world, and nothing lies over it", above);
                yield return Shot("foot_" + name + "_" + view, 1920, 1080);
                if (view == "right")
                {
                    yield return Shot("foot_" + name + "_" + view + "_his", 2572, 1447);
                    yield return Shot("foot_" + name + "_" + view + "_43", 1440, 1080);
                }
                yield return Type(Key.Digit0);
                yield return Until(() => Over == null, 2f);
                Check(Over == null && Walk.enabled, name + " " + view + ": put away, he walks on");
            }
        }

        static Rect OnScreen(RectTransform r)
        {
            var c = new Vector3[4];
            r.GetWorldCorners(c);   // (an overlay canvas: pixels of the window)
            return Rect.MinMaxRect(c.Min(p => p.x), c.Min(p => p.y), c.Max(p => p.x), c.Max(p => p.y));
        }

        /// <summary>As it stands in the game, before any picture is taken: an overlay, and no other overlay with something to see over the handset.</summary>
        bool OverIt(out string above)
        {
            var o = Over;
            var pic = (RawImage)typeof(PhoneOver).GetField("picture", Any).GetValue(o);
            var at = OnScreen(pic.rectTransform);
            var over = new List<string>();
            foreach (var g in FindObjectsByType<Graphic>(FindObjectsSortMode.None))
            {
                var c = g.canvas;
                if (c == null || !g.isActiveAndEnabled || g.canvasRenderer.cull || g.color.a * g.canvasRenderer.GetInheritedAlpha() < 0.01f) continue;
                var top = c.rootCanvas;
                if (!top.enabled || top.renderMode != RenderMode.ScreenSpaceOverlay) continue;
                if (top == o.Canvas ? g == pic || g.depth <= pic.depth : top.sortingOrder < o.Canvas.sortingOrder) continue;
                if (g is Text t && string.IsNullOrEmpty(t.text)) continue;
                if (OnScreen(g.rectTransform).Overlaps(at)) over.Add(top.name + "/" + g.name);
            }
            above = o.Canvas.renderMode + ", order " + o.Canvas.sortingOrder + ", over it: " + (over.Count == 0 ? "nothing" : string.Join(", ", over));
            return o.Canvas.renderMode == RenderMode.ScreenSpaceOverlay && over.Count == 0;
        }

        static readonly float[] Lin = Enumerable.Range(0, 256).Select(i => Mathf.GammaToLinearSpace(i / 255f)).ToArray();

        /// <summary>One camera's picture, now, as the pipeline draws it.</summary>
        static Color32[] Draw(Camera cam, int w, int h)
        {
            var rt = RenderTexture.GetTemporary(w, h, 24, RenderTextureFormat.ARGB32);
            var target = cam.targetTexture;
            cam.targetTexture = rt;
            Canvas.ForceUpdateCanvases();
            var req = new UnityEngine.Rendering.RenderPipeline.StandardRequest { destination = rt };
            if (UnityEngine.Rendering.RenderPipeline.SupportsRenderRequest(cam, req)) UnityEngine.Rendering.RenderPipeline.SubmitRenderRequest(cam, req); else cam.Render();
            var prev = RenderTexture.active;
            RenderTexture.active = rt;
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
            tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
            RenderTexture.active = prev;
            cam.targetTexture = target;
            RenderTexture.ReleaseTemporary(rt);
            var px = tex.GetPixels32();
            Destroy(tex);
            return px;
        }

        /// <summary>
        /// What the player sees with the phone (or the canvases named) over it, at this size. The world is drawn first and the menus
        /// after it, over it, as the game draws an overlay: by a camera of their own far from everything, on black and on white, which
        /// gives how much of the world shows through. (A canvas hung before the world's own camera is cut by a wall nearer than it.)
        /// </summary>
        IEnumerator Shot(string name, int w, int h, params Canvas[] ui)
        {
            var sizeWas = MenuKit.ScreenSizeOverride;
            MenuKit.ScreenSizeOverride = new Vector2(w, h);
            var o = Over;
            bool phone = ui.Length == 0 && o != null;
            if (phone) { o.Place(); Call("OverDraw"); ui = new[] { o.Canvas }; }
            yield return new WaitForSecondsRealtime(0.5f);
            var cam = Camera.main;
            var world = Draw(cam, w, h);
            var go = new GameObject("PictureUiCamera");
            go.transform.position = new Vector3(0f, -3000f, 0f);
            var own = go.AddComponent<Camera>();
            own.enabled = false; own.clearFlags = CameraClearFlags.SolidColor; own.nearClipPlane = 0.1f; own.farClipPlane = 5f; own.allowHDR = own.allowMSAA = false;
            var data = UnityEngine.Rendering.Universal.CameraExtensions.GetUniversalAdditionalCameraData(own);
            data.renderPostProcessing = false; data.renderShadows = false;
            var undo = new List<Action>();
            foreach (var c in ui)
            {
                if (c == null) continue;
                var canvas = c;
                var scaler = c.GetComponent<CanvasScaler>();
                var mode = c.renderMode;
                var modeS = scaler.uiScaleMode;
                float f = scaler.scaleFactor;
                c.renderMode = RenderMode.ScreenSpaceCamera; c.worldCamera = own; c.planeDistance = 1f;
                scaler.uiScaleMode = CanvasScaler.ScaleMode.ConstantPixelSize;
                scaler.scaleFactor = c.name == "PhoneOverCanvas" ? h / MenuKit.DesignHeight : Mathf.Sqrt(w / 1280f * (h / 720f));
                undo.Add(() => { canvas.renderMode = mode; canvas.worldCamera = null; scaler.uiScaleMode = modeS; scaler.scaleFactor = f; });
            }
            if (o != null) o.RenderNow();
            Color32[] Over2(Color back) { own.backgroundColor = back; own.targetTexture = null; return Draw(own, w, h); }
            var black = Over2(Color.black);
            var white = Over2(Color.white);
            var all = new Color32[world.Length];
            byte Mix(byte b, byte wh, byte under) => (byte)Mathf.Clamp(Mathf.RoundToInt(Mathf.LinearToGammaSpace(Lin[b] + Mathf.Clamp01(Lin[wh] - Lin[b]) * Lin[under]) * 255f), 0, 255);
            for (int i = 0; i < all.Length; i++)
                all[i] = black[i].r == white[i].r && black[i].g == white[i].g && black[i].b == white[i].b ? black[i]
                       : new Color32(Mix(black[i].r, white[i].r, world[i].r), Mix(black[i].g, white[i].g, world[i].g), Mix(black[i].b, white[i].b, world[i].b), 255);
            if (phone) Whole(name, o, own, cam, all, world, w, h, Over2);
            var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
            for (int i = 0; i < all.Length; i++) all[i].a = 255;
            tex.SetPixels32(all);
            tex.Apply();
            File.WriteAllBytes(Path.Combine(PhoneFootPlayCheck.Shots, name + ".png"), tex.EncodeToPNG());
            Destroy(tex);
            foreach (var u in undo) u();
            Destroy(go);
            MenuKit.ScreenSizeOverride = sizeWas;
            if (o != null && o.Up) { o.Place(); Call("OverDraw"); }
            yield return Frames(3);
            PhoneFootPlayCheck.log.AppendLine("  picture " + name + ".png");
        }

        /// <summary>
        /// THE WHOLE HANDSET: every pixel of it as its own camera drew it must be there again in the finished picture. Its outline comes
        /// from the handset alone (no words, no dark), its size from the handset's own picture, so that an edge of the window, a panel or
        /// anything else over it is missed pixels. For comparison: how much of it the way of before (the canvas 5 cm behind the near
        /// plane of the world's camera) loses to a near wall.
        /// </summary>
        void Whole(string name, PhoneOver o, Camera own, Camera cam, Color32[] all, Color32[] world, int w, int h, Func<Color, Color32[]> draw)
        {
            var pic = (RawImage)typeof(PhoneOver).GetField("picture", Any).GetValue(o);
            var dim = (Image)typeof(PhoneOver).GetField("dim", Any).GetValue(o);
            var rt = (RenderTexture)typeof(PhoneOver).GetField("rt", Any).GetValue(o);
            var words = o.Body.gameObject.AddComponent<CanvasGroup>();
            words.alpha = 0f; dim.enabled = false;
            var b = draw(Color.black);
            var wh = draw(Color.white);
            words.alpha = 1f; DestroyImmediate(words); dim.enabled = true;
            // its own picture: how much of it is handset, and none of it at the edge
            var prev = RenderTexture.active;
            RenderTexture.active = rt;
            var tex = new Texture2D(rt.width, rt.height, TextureFormat.RGBA32, false);
            tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
            RenderTexture.active = prev;
            var mine = tex.GetPixels32();
            int rw = rt.width, rh = rt.height, solid = 0, edge = 0;
            Destroy(tex);
            for (int i = 0; i < mine.Length; i++)
            {
                if (mine[i].a < 250) continue;
                solid++;
                int x = i % rw, y = i / rw;
                if (x == 0 || y == 0 || x == rw - 1 || y == rh - 1) edge++;
            }
            float scale = h / MenuKit.DesignHeight;
            float want = (float)solid / mine.Length * pic.rectTransform.rect.width * pic.rectTransform.rect.height * scale * scale;
            int there = 0, seen = 0;
            var spot = new List<int>();
            for (int i = 0; i < b.Length; i++)
            {
                if (Mathf.Abs(b[i].r - wh[i].r) + Mathf.Abs(b[i].g - wh[i].g) + Mathf.Abs(b[i].b - wh[i].b) > 6) continue;
                there++;
                spot.Add(i);
                if (Mathf.Abs(b[i].r - all[i].r) + Mathf.Abs(b[i].g - all[i].g) + Mathf.Abs(b[i].b - all[i].b) <= 8) seen++;
            }
            float part = want > 0f ? seen / want : 0f;
            // the way of before
            var c = o.Canvas;
            float was = c.planeDistance;
            c.worldCamera = cam; c.planeDistance = cam.nearClipPlane + 0.05f;
            var before = Draw(cam, w, h);
            c.worldCamera = own; c.planeDistance = was;
            int lost = 0;
            foreach (int i in spot) if (Mathf.Abs(before[i].r - world[i].r) + Mathf.Abs(before[i].g - world[i].g) + Mathf.Abs(before[i].b - world[i].b) <= 4) lost++;
            // and whether the world's camera looks through the wall he stands at: what it sees nearest, at the edges of the picture
            float near = float.MaxValue;
            float aspectWas = cam.aspect;
            cam.aspect = (float)w / h;
            for (int y = 0; y <= 4; y++) for (int x = 0; x <= 8; x++)
            {
                var dir = cam.ViewportPointToRay(new Vector3(x / 8f, y / 4f, 0f)).direction;
                if (Physics.Raycast(cam.transform.position, dir, out var hit, 5f, ~(1 << 2), QueryTriggerInteraction.Ignore) && !(hit.collider is CharacterController)) near = Mathf.Min(near, hit.distance * Vector3.Dot(dir, cam.transform.forward));
            }
            cam.aspect = aspectWas;
            Check(part > 0.985f && part < 1.02f && edge == 0, name + ": the handset is whole", (part * 100f).ToString("0.0") + " % of it at " + w + "x" + h + ", " + edge + " pixels at its own picture's edge; the old way of taking the picture loses " + (100f * lost / Mathf.Max(1, there)).ToString("0") + " %; nearest thing " + (near < 100f ? near.ToString("0.00") : "over 5") + " m, the camera begins at " + cam.nearClipPlane.ToString("0.00") + " m");
        }

        void Done()
        {
            if (stopAt < 0f) return;
            stopAt = -1f;
            StopAllCoroutines();
            if (pad != null) InputSystem.RemoveDevice(pad);
            if (keys != null)
            {
                InputSystem.RemoveDevice(keys);
                InputSystem.settings.backgroundBehavior = backgroundWas;
                InputSystem.settings.editorInputBehaviorInPlayMode = behaviourWas;
            }
            ShopTalk.FullDayOverride = -1;
            PhoneFootPlayCheck.Finish();
            EditorApplication.Exit(PhoneFootPlayCheck.failures == 0 ? 0 : 1);
        }
    }
}
