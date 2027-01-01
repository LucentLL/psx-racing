using System.Collections;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using PSXRacing;
using PSXRacing.LifeSim;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// MENUS-1222, clicked through in the running game, headless: from the notice to the drive in one press each time.
    ///   A. an event's race is on: the hub's row -> GO TO EVENT -> its start line; the calendar's block -> its page -> BACK;
    ///      the EVENTS list -> its page -> DRIVE THERE -> the street
    ///   B. the shift is on: JOB -> DRIVE TO WORK -> the street
    ///   C. a club's meet is on: its page -> DRIVE TO THE MEET -> the street
    ///   D. CHANGE PLATE: keys, delete, save, the car wears it
    ///   E. BILLS: a card opens, BACK returns to the cards
    /// Its own scratch career, never the player's save. -> PSXRacing_menugo_play_check.txt
    /// </summary>
    public static class MenuGoPlayCheck
    {
        internal static StringBuilder log;
        internal static int failures;

        public static void Run()
        {
            log = new StringBuilder();
            failures = 0;
            var scenes = EditorBuildSettings.scenes;
            if (scenes.Length == 0 || !File.Exists(scenes[0].path))
            {
                Check(false, "the LifeHome scene is built");
                Finish();
                EditorApplication.Exit(1);
                return;
            }
            LifeSimManager.UseScratchSave("menugo");
            LifeSimManager.StartNewGame("Menu Check", 24, LifeRules.DefaultJobIndex);
            var S = LifeSimManager.State;
            S.money = 50000;
            S.health = 100f;
            S.debugMode = true;
            var spec = CarCatalog.All.FirstOrDefault(c => !c.IsRaceCar && !c.IsRallyCar && c.origin == "jpn" &&
                                                          CarSpec.ToHp(c.hp) <= 170 && PSXRacing.OnFoot.CarShell.DefFor(c) != null);
            if (spec == null) { Check(false, "a Japanese car under 170 hp"); Finish(); EditorApplication.Exit(1); return; }
            var car = CarMarket.MakeOwnedCar(S, spec, 92, 3000f, spec.price);
            car.fuel = 95f;
            S.activeCar = car.id;
            var jp = Clubs.ById("japanese");
            Clubs.Invite(S, jp, "check");
            Clubs.Join(S, jp);
            Check(Events.SignUp(S, Events.ById("rookie"), out string la), "signed up for the ROOKIE CUP", la);
            BarsTellOnlyWhatIsKnown();
            S.jobFrom = Duty.Ord(400, 0);
            S.day = 2; S.slotIndex = LifeRules.MorningSlot;
            Duty.lastNotice = null;
            LifeSimManager.Save();

            RaceHandoff.ClearAll();
            EditorSceneManager.OpenScene(scenes[0].path);
            EditorSettings.enterPlayModeOptionsEnabled = true;
            EditorSettings.enterPlayModeOptions = EnterPlayModeOptions.DisableDomainReload;
            EditorApplication.playModeStateChanged += OnState;
            EditorApplication.EnterPlaymode();
        }

        /// <summary>PSX_MENU_THEN=selftest: the whole LifeSim self-test after the click-through, in the same start.</summary>
        internal static void ThenSelfTest(PlayModeStateChange s)
        {
            if (s != PlayModeStateChange.EnteredEditMode) return;
            EditorApplication.playModeStateChanged -= ThenSelfTest;
            try { LifeSimSelfTest.Run(); } catch (System.Exception e) { Debug.LogError("[Menus1222] the self-test stopped: " + e); }
            EditorApplication.Exit(failures == 0 ? 0 : 1);
        }

        internal static void ThenParts(PlayModeStateChange s)
        {
            if (s != PlayModeStateChange.EnteredEditMode) return;
            EditorApplication.playModeStateChanged -= ThenParts;
            PartsShopPlayCheck.Run();
        }

        /// <summary>One start for the merged branch: the menus' pictures, the parts shop's, then both click-throughs.</summary>
        public static void PicturesThenPlay()
        {
            if (System.Environment.GetEnvironmentVariable("PSX_MENU_THEN") == "parts")
                try { PartsShopPreview.Capture(); } catch (System.Exception e) { Debug.LogError("[PartsShop] pictures stopped: " + e); }
            MenuKit.ScreenSizeOverride = Vector2.zero;
            try { HomePcPreview.CaptureMenus1222(); } catch (System.Exception e) { Debug.LogError("[Menus1222] pictures stopped: " + e); }
            MenuKit.ScreenSizeOverride = Vector2.zero;
            // PSX_MENU_ALSO=<Class.Method>;<Class.Method>: more picture tools and tests of these editor tools, in the same start
            foreach (var one in (System.Environment.GetEnvironmentVariable("PSX_MENU_ALSO") ?? "").Split(';'))
            {
                int dot = one.LastIndexOf('.');
                if (dot <= 0) continue;
                float t0 = Time.realtimeSinceStartup;
                try
                {
                    var m = typeof(MenuGoPlayCheck).Assembly.GetType("PSXRacing.EditorTools." + one.Substring(0, dot))?.GetMethod(one.Substring(dot + 1), System.Type.EmptyTypes);
                    if (m == null) Debug.LogError("[Menus1222] no method " + one);
                    else m.Invoke(null, null);
                }
                catch (System.Exception e) { Debug.LogError("[Menus1222] " + one + " stopped: " + (e.InnerException ?? e)); }
                Debug.Log("[Menus1222] " + one + " took " + Mathf.RoundToInt(Time.realtimeSinceStartup - t0) + " s");
                MenuKit.ScreenSizeOverride = Vector2.zero;
            }
            if (System.Environment.GetEnvironmentVariable("PSX_MENU_SELFTEST") == "1") LifeSimSelfTest.Run();
            Run();
        }

        static void OnState(PlayModeStateChange s)
        {
            if (s != PlayModeStateChange.EnteredPlayMode) return;
            EditorApplication.playModeStateChanged -= OnState;
            new GameObject("MenuGoRunner").AddComponent<MenuGoRunner>();
        }

        /// <summary>A known fault reads FAULT; one nobody has found leaves every bar as on the same car without it.</summary>
        static void BarsTellOnlyWhatIsKnown()
        {
            foreach (var id in new[] { "cooling_fail", "radiator_leak", "valve_cover_gasket", "alternator", "tire_wear", "panel_rust", "paint_fade" })
            {
                OwnedCar Car(bool ill)
                {
                    var c = new OwnedCar { id = "bars", displayName = "Bars" };
                    if (ill) c.faults.Add(new CarFault { id = id, label = id, hidden = true });
                    CoolingModel.Seed(c, 70f);
                    return c;
                }
                var well = Car(false);
                var sick = Car(true);
                bool any = false;
                foreach (CarBars.Part p in System.Enum.GetValues(typeof(CarBars.Part))) any |= CarBars.Fault(sick, p);
                Check(!any && Mathf.Abs(CarBars.Cooling(sick) - CarBars.Cooling(well)) < 0.5f, id + ", not found: the bars say nothing", CarBars.Cooling(sick) + " / " + CarBars.Cooling(well));
                sick.faults[0].hidden = false;
                int bars = 0;
                foreach (CarBars.Part p in System.Enum.GetValues(typeof(CarBars.Part))) if (CarBars.Fault(sick, p)) bars++;
                Check(bars == 1, id + ", found: one bar reads FAULT", bars);
            }
        }

        internal static void Check(bool ok, string what, object got = null)
        {
            if (!ok) failures++;
            Line("  " + (ok ? "ok   " : "FAIL ") + what + (got != null ? "  [" + got + "]" : ""));
        }

        internal static void Section(string s) => Line("--- " + s);

        /// <summary>Every line goes to the file at once: a run that is cut off still shows how far it came.</summary>
        internal static void Line(string s)
        {
            log.AppendLine(s);
            Save(log + "(NOT FINISHED)\n");
        }

        static void Save(string s) =>
            File.WriteAllText(Path.Combine(Path.GetDirectoryName(Application.dataPath), "PSXRacing_menugo_play_check.txt"), s);

        internal static void Finish()
        {
            log.AppendLine(failures == 0 ? "MENUS: FROM THE NOTICE TO THE DRIVE, ALL PLAYED." : failures + " FAILURE(S).");
            Save(log.ToString());
            Debug.Log(log.ToString());
        }
    }

    /// <summary>
    /// What stands where SHOW FPS writes (FpsOverlay.PlaceOn: its place, the one under a camera hole, on a drive the city's too). Every graphic on
    /// screen is measured in its own canvas, so it holds for a page, the race HUD and a picture camera alike.
    /// A ground the line lies on whole is no touch; a word, a button, a frame's edge is.
    /// </summary>
    internal static class FpsPlaceCheck
    {
        /// <summary>null = free. Else the first few things in the way.</summary>
        /// <remarks>The places at the edges are looked at on every device and page: on a phone a message may send the line
        /// there at any time. The upright one counts while the line is in it.</remarks>
        internal static string Touches(bool drive = false) => Hits((w, h) =>
            System.Enum.GetValues(typeof(FpsOverlay.Spot)).Cast<FpsOverlay.Spot>()
                  .Where(s => s == FpsOverlay.Spot.City ? drive : s != FpsOverlay.Spot.Upright || FpsOverlay.SpotNow(w, h) == s)
                  .Select(s => (s.ToString(), FpsOverlay.PlaceOn(w, h, s))));

        /// <summary>
        /// THE RACE HUD, THING AGAINST THING (12-23). The place name lay under the MENU button from PC133 on and no check
        /// saw it: the menu tools look at menu pages, Touches at the FPS line's own places, and DriveHudPreview measures
        /// stand-ins (map, MENU, wheel, dials) without the HUD's texts. The two are on different canvases - the name on the
        /// frame's, MENU on the device's - so here every one is measured as a share of its own canvas. null = all clear.
        /// </summary>
        internal static string Pairs()
        {
            var hud = Object.FindFirstObjectByType<RaceHUD>();
            if (hud == null) return "no race HUD";
            var things = new System.Collections.Generic.List<(string name, Rect at)>();
            void Add(string name, Graphic g)
            {
                if (g == null || !g.isActiveAndEnabled || g.canvas == null || !g.canvas.enabled || g is Text e && string.IsNullOrEmpty(e.text)) return;
                things.Add((name, Share(g is Text t ? Written(t) : g.rectTransform.rect, g.rectTransform)));
            }
            Add("the name \"" + (hud.lapText != null ? hud.lapText.text : "") + "\"", hud.lapText);
            Add("the timer", hud.timeText);
            Add("the line under it", hud.lastLapText);
            Add("the position", hud.posText);
            foreach (var b in Object.FindObjectsByType<Button>()) if (b.name == "Btn_MENU") Add("MENU", b.targetGraphic);
            var map = Object.FindFirstObjectByType<HudMinimap>();
            if (map != null) Add("the map", map.GetComponentsInChildren<Graphic>().FirstOrDefault(x => x.name == "Fade"));
            var foot = Object.FindFirstObjectByType<OnFoot.FootScreen>();
            if (foot != null) Add("the walker's header", (Text)typeof(OnFoot.FootScreen).GetField("headerText", Any).GetValue(foot));
            if (things.Count < (OnFoot.ForecourtMode.OnFoot ? 2 : 4)) return "only " + things.Count + " things on the HUD";
            var hits = new System.Collections.Generic.List<string>();
            for (int i = 0; i < things.Count; i++)
                for (int k = i + 1; k < things.Count; k++)
                    if (things[i].at.Overlaps(things[k].at)) hits.Add(things[i].name + " and " + things[k].name);
            return hits.Count == 0 ? null : string.Join(", ", hits);
        }

        /// <summary>A rectangle as a share of the canvas it is on: 0..1 across the screen on any of them.</summary>
        internal static Rect Share(Rect r, RectTransform of)
        {
            var root = (RectTransform)of.GetComponentInParent<Canvas>().rootCanvas.transform;
            var full = root.rect;
            r = On(r, of, root);
            return new Rect((r.x - full.x) / full.width, (r.y - full.y) / full.height, r.width / full.width, r.height / full.height);
        }

        static string Hits(System.Func<float, float, System.Collections.Generic.IEnumerable<(string name, Rect at)>> places)
        {
            var hits = new System.Collections.Generic.List<string>();
            foreach (var g in Object.FindObjectsByType<Graphic>())
            {
                if (!g.isActiveAndEnabled || g.color.a < 0.05f || g.canvas == null || !g.canvas.enabled || g.canvasRenderer.cull) continue;
                var root = g.canvas.rootCanvas;
                if (root.renderMode == RenderMode.WorldSpace || g.GetComponentInParent<FpsOverlay>() != null) continue;
                if (g.canvasRenderer.GetInheritedAlpha() < 0.05f || g is Text empty && string.IsNullOrEmpty(empty.text)) continue;
                var screen = ((RectTransform)root.transform).rect;
                var r = On(g is Text t ? Written(t) : g.rectTransform.rect, g.rectTransform, root.transform);
                foreach (var (spot, at) in places(screen.width, screen.height))
                {
                    var p = at;
                    p.position += screen.min;
                    if (!p.Overlaps(r)) continue;
                    bool ground = !(g is Text) && r.xMin <= p.xMin && r.xMax >= p.xMax && r.yMin <= p.yMin && r.yMax >= p.yMax && g.GetComponent<Selectable>() == null;
                    if (ground) continue;
                    hits.Add(g.name + (g is Text w ? " \"" + w.text + "\"" : "") + " (" + spot + ")");
                    break;
                }
            }
            return hits.Count == 0 ? null : hits.Count + ": " + string.Join(", ", hits.Take(4));
        }

        const BindingFlags Any = BindingFlags.NonPublic | BindingFlags.Instance;

        /// <summary>The city's line with a sample in it, until the display next writes itself.</summary>
        internal static void CitySample()
        {
            foreach (var o in Object.FindObjectsByType<FpsOverlay>())
                ((Text)typeof(FpsOverlay).GetField("cityText", Any).GetValue(o)).text = "CITY 25 tiles  112 colliders  build max 12.3 ms  1284 draws  321 SetPass";
        }

        /// <summary>The display itself in a picture of the edit-mode tools, where the game's own is not running (a sample reading).</summary>
        internal static void Stage(Camera cam)
        {
            if (cam == null || cam.targetTexture == null) return;
            var o = new GameObject("FpsOverlay (picture)").AddComponent<FpsOverlay>();
            typeof(FpsOverlay).GetMethod("Build", Any).Invoke(o, null);
            var line = (Text)typeof(FpsOverlay).GetField("text", Any).GetValue(o);
            line.text = "60 FPS  16.6 ms  worst 17 ms  60 CAP";
            line.color = new Color(0.55f, 1f, 0.55f);
            line.name = "Line (picture)";
            var canvas = o.GetComponent<Canvas>();
            canvas.enabled = true;
            canvas.renderMode = RenderMode.ScreenSpaceCamera; canvas.worldCamera = cam; canvas.planeDistance = 9.5f;
            var scaler = o.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ConstantPixelSize;
            scaler.scaleFactor = Mathf.Sqrt(cam.targetTexture.width / 1280f * (cam.targetTexture.height / 720f));
            Canvas.ForceUpdateCanvases();
            typeof(FpsOverlay).GetMethod("Place", Any).Invoke(o, null);   // (the canvas has its shape only now)
            Canvas.ForceUpdateCanvases();
            MenuKit.Resharpen(canvas);
        }

        /// <summary>What is written, not the box it is written in.</summary>
        internal static Rect Written(Text t)
        {
            var b = t.rectTransform.rect;
            float w = t.horizontalOverflow == HorizontalWrapMode.Overflow ? t.preferredWidth : Mathf.Min(b.width, t.preferredWidth);
            float h = t.verticalOverflow == VerticalWrapMode.Overflow ? t.preferredHeight : Mathf.Min(b.height, t.preferredHeight);
            int col = (int)t.alignment % 3, row = (int)t.alignment / 3;
            return new Rect(col == 0 ? b.xMin : col == 1 ? b.center.x - w * 0.5f : b.xMax - w, row == 0 ? b.yMax - h : row == 1 ? b.center.y - h * 0.5f : b.yMin, w, h);
        }

        static Rect On(Rect r, Transform of, Transform root)
        {
            Vector2 lo = new Vector2(float.MaxValue, float.MaxValue), hi = -lo;
            for (int i = 0; i < 4; i++)
            {
                Vector2 p = root.InverseTransformPoint(of.TransformPoint(new Vector3((i & 1) == 0 ? r.xMin : r.xMax, i < 2 ? r.yMin : r.yMax)));
                lo = Vector2.Min(lo, p); hi = Vector2.Max(hi, p);
            }
            return Rect.MinMaxRect(lo.x, lo.y, hi.x, hi.y);
        }
    }

    public class MenuGoRunner : MonoBehaviour
    {
        const BindingFlags Any = BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance;
        static void Check(bool ok, string what, object got = null) => MenuGoPlayCheck.Check(ok, what, got);
        static LifeState S => LifeSimManager.State;
        LifeHomeScreen screen;

        object Get(string name) => typeof(LifeHomeScreen).GetField(name, Any)?.GetValue(screen);
        void Set(string name, object v)
        {
            var f = typeof(LifeHomeScreen).GetField(name, Any);
            if (f == null) Check(false, "LifeHomeScreen has a field " + name);
            else f.SetValue(screen, v);
        }
        void Call(string name, params object[] args)
        {
            var m = typeof(LifeHomeScreen).GetMethod(name, Any);
            if (m == null) Check(false, "LifeHomeScreen has a method " + name);
            else m.Invoke(screen, args);
        }

        static Button Find(string name) =>
            // (the whole name first: "Key_D" is also how "Key_DASH" begins)
            Object.FindObjectsByType<Button>().Where(b => b != null && b.isActiveAndEnabled && b.gameObject.name.StartsWith(name)).OrderBy(b => b.gameObject.name == name ? 0 : 1).FirstOrDefault();

        /// <summary>Press the button of this name, as the player would; false = it is not there or it is dead.</summary>
        bool Press(string name, string what)
        {
            var b = Find(name);
            Check(b != null && b.interactable, what, b == null ? "no button " + name : b.interactable ? name : name + " is dead");
            if (b == null || !b.interactable) return false;
            b.onClick.Invoke();
            return true;
        }

        /// <summary>This text is on the screen, whole.</summary>
        static void Shown(string text, string what)
        {
            var t = Object.FindObjectsByType<Text>().FirstOrDefault(x => x.isActiveAndEnabled && x.text.Contains(text));
            Check(t != null, what, t != null ? "\"" + t.text + "\"" : "no \"" + text + "\"");
        }

        IEnumerator Frames(int n = 4) { for (int i = 0; i < n; i++) yield return null; }

        IEnumerator WaitScene(int idx, float seconds = 150f)
        {
            float t0 = Time.realtimeSinceStartup;
            while (SceneManager.GetActiveScene().buildIndex != idx && Time.realtimeSinceStartup - t0 < seconds) yield return null;
            yield return Frames(20);
        }

        IEnumerator Home(string tab)
        {
            SceneManager.LoadScene(0);
            yield return WaitScene(0);
            screen = null;
            float t0 = Time.realtimeSinceStartup;
            while (screen == null && Time.realtimeSinceStartup - t0 < 20f) { screen = Object.FindAnyObjectByType<LifeHomeScreen>(); yield return null; }
            yield return Frames(10);
            Set("tab", tab);
            Call("LookAtNow");
            Call("Rebuild");
            yield return Frames();
        }

        /// <summary>Texts on screen whose letters were cut for another scale than the canvas has (they look soft).</summary>
        static string Soft()
        {
            var last = typeof(TextGenerator).GetField("m_LastSettings", BindingFlags.NonPublic | BindingFlags.Instance);
            if (last == null) return "no m_LastSettings";
            int all = 0; var soft = new System.Collections.Generic.List<string>();
            foreach (var t in Object.FindObjectsByType<Text>())
            {
                if (!t.isActiveAndEnabled || t.canvas == null || string.IsNullOrEmpty(t.text) || t.cachedTextGenerator.characterCount == 0) continue;
                all++;
                float cut = ((TextGenerationSettings)last.GetValue(t.cachedTextGenerator)).scaleFactor;
                if (Mathf.Abs(cut - t.pixelsPerUnit) > 0.01f * t.pixelsPerUnit) soft.Add(t.text + " " + cut.ToString("0.00") + "/" + t.pixelsPerUnit.ToString("0.00"));
            }
            if (all == 0) return "no text on screen";
            return soft.Count == 0 ? null : soft.Count + " of " + all + ": " + string.Join(", ", soft.Take(4));
        }

        /// <summary>The distance on the race HUD in both units, and a picture of the HUD alone for each (Screenshots\menus1222\hud_*.png).</summary>
        IEnumerator HudDistances()
        {
            bool was = SpeedUnits.Mph;
            var map = Object.FindFirstObjectByType<HudMinimap>();
            var field = typeof(HudMinimap).GetField("distText", BindingFlags.Instance | BindingFlags.NonPublic);
            foreach (bool mph in new[] { true, false })
            {
                SpeedUnits.Mph = mph;
                float t = Time.realtimeSinceStartup;
                while (Time.realtimeSinceStartup - t < 0.8f) yield return null;
                var text = map != null ? field.GetValue(map) as Text : null;
                string says = text != null ? text.text : "no minimap";
                Check(mph ? says.EndsWith(" mi") || says.EndsWith(" ft") : says.EndsWith(" km") || says.EndsWith(" m"),
                      "the distance under the race map with " + SpeedUnits.Label, says);
                string shot = null;
                try { shot = HudPicture(mph ? "hud_mph" : "hud_kmh"); }
                catch (System.Exception ex) { shot = "no picture: " + ex.Message; }
                MenuGoPlayCheck.Section("  " + shot);
                yield return null;
            }
            SpeedUnits.Mph = was;
        }

        static string HudPicture(string name)
        {
            using (var rig = new PictureRig(1920, 1080)) return rig.Take(name);
        }

        /// <summary>
        /// The race as a PC and as a phone show it: the game's own picture in the screen's shape, the touch panel up on the
        /// phone, SHOW FPS where it stands; then the pause menu and its SYSTEM page. The last ones carry a sample of the line
        /// that is only there in the city. (race_*, pause_*, system_*.png)
        /// </summary>
        IEnumerator RacePictures()
        {
            var picture = Object.FindFirstObjectByType<PSXCameraOutput>();
            var pause = Object.FindFirstObjectByType<PauseMenu>();
            var touch = TouchControls.Instance;
            Check(picture != null && pause != null && touch != null, "the race has its picture, its menu and its touch panel");
            if (picture == null || pause == null || touch == null) yield break;
            var rebuild = typeof(PSXCameraOutput).GetMethod("Rebuild", Any);
            var open = typeof(PauseMenu).GetMethod("SetOpen", Any);
            float min = picture.minAspect, max = picture.maxAspect;
            bool shown = touch.Visible;
            foreach (var (on, w, h, thumbs) in new[] { ("pc", 1920, 1080, false), ("phone", 2400, 1080, true) })
            {
                picture.minAspect = picture.maxAspect = w / (float)h;
                rebuild.Invoke(picture, null);
                touch.SetVisible(thumbs);
                FpsOverlay.PhoneForTools = thumbs;
                MenuKit.ScreenSizeOverride = new Vector2(w, h);
                using (var rig = new PictureRig(w, h))
                {
                    yield return Frames(12);
                    MenuGoPlayCheck.Line("    " + rig.Take("race_" + on, true));
                    yield return Names(rig, on);
                    FpsPlaceCheck.CitySample();
                    MenuGoPlayCheck.Line("    " + rig.Take("race_" + on + "_city", true));
                    open.Invoke(pause, new object[] { true });
                    yield return Frames(6);
                    MenuGoPlayCheck.Line("    " + rig.Take("pause_" + on, true));
                    pause.OpenSettings(SettingsTab.System);
                    rig.Adopt();
                    yield return Frames(6);
                    MenuGoPlayCheck.Line("    " + rig.Take("system_" + on, true));
                    open.Invoke(pause, new object[] { false });
                    yield return Frames(4);
                }
            }
            MenuKit.ScreenSizeOverride = Vector2.zero;
            FpsOverlay.PhoneForTools = null;
            touch.SetVisible(shown);
            picture.minAspect = min; picture.maxAspect = max;
            rebuild.Invoke(picture, null);
            yield return Frames();
        }

        /// <summary>The name beside MENU, in every camera view and with the longest things that are ever written there; the
        /// longest two in pictures (race_*_long, race_*_street). Then the same sum for other screens.</summary>
        IEnumerator Names(PictureRig rig, string on)
        {
            var hud = Object.FindFirstObjectByType<RaceHUD>();
            var say = typeof(RaceHUD).GetMethod("SetName", Any);
            var wasSaid = typeof(RaceHUD).GetField("nameSaid", Any).GetValue(hud);
            var view = ChaseCamera.Current;
            foreach (ChaseCamera.View v in System.Enum.GetValues(typeof(ChaseCamera.View)))
            {
                if (v == ChaseCamera.View.TopDown) continue;   // (a drag strip's)
                ChaseCamera.PreviewView(v);
                yield return Frames(4);
                Canvas.ForceUpdateCanvases();
                string hit = FpsPlaceCheck.Pairs();
                Check(hit == null, on + ", " + v + ": nothing on the race HUD lies on anything else", hit);
            }
            ChaseCamera.PreviewView(view);
            var map = City.CityMap.Get();
            string street = map == null ? "" : map.edges.Select(e => e.name ?? "").OrderByDescending(n => n.Length).First();
            string run = TrackCatalog.All.Select(t => t.dragLabel ?? "").OrderByDescending(n => n.Length).First();
            var names = new[] { ("long", "LITTLE SWITZERLAND"), ("street", street), ("", run), ("", "LAP 3/3  CP 12/12"), ("", "CHECKPOINT 12/12"), ("", "DROP 12.5 mi") }.Where(n => n.Item2 != "").ToArray();
            foreach (var (tag, said) in names)
            {
                say.Invoke(hud, new object[] { said });
                yield return Frames(3);
                Canvas.ForceUpdateCanvases();
                Check(hud.lapText.text.StartsWith(said.Substring(0, 6)), on + ": the name is the test's", hud.lapText.text);
                string hit = FpsPlaceCheck.Pairs();
                Check(hit == null, on + ": \"" + said + "\" is clear of MENU, the timer and the map: \"" + hud.lapText.text + "\" in " + hud.lapText.fontSize, hit);
                if (tag != "") MenuGoPlayCheck.Line("    " + rig.Take("race_" + on + "_" + tag, true));
            }
            say.Invoke(hud, new[] { wasSaid });
            // other windows, in the units of a frame of 480 lines and of the 240 of the old picture
            // - and there every name the city has
            var every = names.Select(n => n.Item2).Concat(map == null ? new string[0] : map.edges.Select(e => e.name ?? "")).Concat(TrackCatalog.All.Select(t => t.dragLabel ?? ""))
                             .Where(n => n != "").Distinct().ToArray();
            int smaller = 0, cutShort = 0;
            string tight = null, least = "";
            foreach (var (w, h) in new[] { (1280, 720), (3840, 2160), (2560, 1080), (3440, 1440), (1920, 1200), (1280, 960), (1024, 768), (2400, 1080) })
                foreach (float lines in new[] { 480f, 240f })
                {
                    var frame = new Vector2(lines * w / h, lines);
                    float left = RaceHUD.NameLeft(on == "phone", frame);
                    foreach (string said in every)
                    {
                        string shown = RaceHUD.NameFit(said, left, frame, s => RaceHUD.NameWide(hud.lapText, s), out int size);
                        float end = left + RaceHUD.NameWide(hud.lapText, shown) * size / RaceHUD.NameSize;
                        // (30: half of the timer with ten minutes on it)
                        if (end > frame.x * 0.5f - 30f || size < RaceHUD.NameLeast(lines) || shown.Length < Mathf.Min(4, said.Length))
                            tight = (tight == null ? "" : tight + ", ") + w + "x" + h + " at " + lines + " lines \"" + shown + "\" size " + size + " to " + end.ToString("0") + " of " + (frame.x * 0.5f).ToString("0");
                        if (size < RaceHUD.NameSize) smaller++;
                        // (more than Boulevard as Blvd: a word is gone)
                        if (shown.Split(' ').Length < said.Split(new[] { " / " }, System.StringSplitOptions.None)[0].Split(' ').Length) { cutShort++; if (cutShort <= 6) least += (least == "" ? "" : ", ") + "\"" + said + "\" as \"" + shown + "\" at " + w + "x" + h + "/" + lines; }
                    }
                }
            Check(tight == null, on + ": all " + every.Length + " names are clear of the timer on eight other window shapes, 480 and 240 lines", tight);
            MenuGoPlayCheck.Line("    in smaller letters " + smaller + " of " + every.Length * 16 + "; without their last words " + cutShort + ": " + least);
            yield return Frames(3);
        }

        /// <summary>
        /// THE HOUSE ON A PHONE: the FPS line upright at the top edge; a message comes up and the line has stepped aside in
        /// the same frame, and is back when it has gone; on the computer's pages, where the tabs are at the top, it is at the
        /// left edge. (home_phone*.png, menu_ of the running game, not of the edit-mode tool)
        /// </summary>
        IEnumerator PhoneHouse()
        {
            bool model = PcModel.On;
            PcModel.On = false;     // (a handheld's own default)
            MenuKit.ScreenSizeOverride = new Vector2(2400, 1080);
            FpsOverlay.PhoneForTools = true;
            yield return Home("main");  // (a scene that loads takes the picture's camera with it)
            using (var rig = new PictureRig(2400, 1080))
            {
                yield return Frames();
                Call("Rebuild");
                Set("toastExpires", 0f);
                yield return Frames(8);
                Check(FpsOverlayPrefs.Enabled, "SHOW FPS is on");
                Check(LineIs() == FpsOverlay.Spot.Upright, "a phone's page: the FPS line reads upright at the top edge", LineIs());
                MenuGoPlayCheck.Line("    " + rig.Take("home_phone"));
                Call("Toast", "THE CAB SETS YOU DOWN AT DELMAR AUTO - $18 THERE AND BACK");
                yield return null;      // (here a frame's end cannot be waited for: this is the next one, before its LateUpdate)
                Check(LineIs() == FpsOverlay.Spot.Fps, "a message comes up: the line has stepped aside in the same frame", LineIs());
                MenuGoPlayCheck.Line("    " + rig.Take("home_phone_message"));
                Set("toastExpires", 0f);
                yield return Frames(3);
                Check(LineIs() == FpsOverlay.Spot.Upright, "the message has gone: the line is back", LineIs());
                Set("tab", "computer");
                Call("Rebuild");
                yield return Frames(3);
                Check(LineIs() == FpsOverlay.Spot.Fps, "the computer, its tabs at the top edge: the line is at the left edge", LineIs());
                MenuGoPlayCheck.Line("    " + rig.Take("home_phone_computer"));
                Set("tab", "main");
                Call("Rebuild");
                yield return Frames(3);
                Check(LineIs() == FpsOverlay.Spot.Upright, "and upright again on MAIN", LineIs());
            }
            FpsOverlay.PhoneForTools = null;
            MenuKit.ScreenSizeOverride = Vector2.zero;
            PcModel.On = model;
            yield return Home("main");
        }

        /// <summary>YOUR OWN STREET, ON FOOT: the walker's header (place, money, day) lay under the same button, on a phone
        /// too - the wheel is put away there and MENU goes to the corner. (hud_afoot_*.png)</summary>
        IEnumerator HomeAfoot()
        {
            OnFoot.HomeWalk.Enter();
            yield return WaitScene(PSXRacing.Town.TownLayout.HomeSceneIndex);
            float t0 = Time.realtimeSinceStartup;
            while (!OnFoot.ForecourtMode.OnFoot && Time.realtimeSinceStartup - t0 < 30f) yield return null;
            Check(OnFoot.ForecourtMode.OnFoot, "on foot in your own street", SceneManager.GetActiveScene().name);
            if (!OnFoot.ForecourtMode.OnFoot) { yield return Home("main"); yield break; }   // (a project whose scene list has no Town: the old garage)
            var panel = Object.FindFirstObjectByType<OnFoot.FootTouchPanel>();
            var picture = Object.FindFirstObjectByType<PSXCameraOutput>();
            var rebuild = typeof(PSXCameraOutput).GetMethod("Rebuild", Any);
            yield return PlaceNames();
            foreach (var (on, w, h, thumbs) in new[] { ("pc", 1920, 1080, false), ("phone", 2400, 1080, true), ("4to3", 1024, 768, false) })
            {
                picture.minAspect = picture.maxAspect = w / (float)h;
                rebuild.Invoke(picture, null);
                MenuKit.ScreenSizeOverride = new Vector2(w, h);
                FpsOverlay.PhoneForTools = thumbs;
                if (panel != null) typeof(OnFoot.FootTouchPanel).GetMethod("SetVisible", Any).Invoke(panel, new object[] { thumbs });
                yield return Frames(6);
                using (var rig = new PictureRig(w, h))
                {
                    yield return Frames(12);
                    Check(PauseMenu.InCorner, on + ", on foot: MENU is in the corner");
                    MenuGoPlayCheck.Line("    " + rig.Take("hud_afoot_" + on));
                    yield return LongestHeader(on, rig);
                }
            }
            FpsOverlay.PhoneForTools = null;
            MenuKit.ScreenSizeOverride = Vector2.zero;
            yield return Home("main");
        }

        static Text Header(OnFoot.FootScreen foot) => (Text)typeof(OnFoot.FootScreen).GetField("headerText", Any).GetValue(foot);

        /// <summary>
        /// THE HEADER SAYS WHERE HE STANDS (it said FORECOURT in his own street): the walker is put down at every place the
        /// scene knows and the header is read there; then the main street, and home again. (hud_afoot_pump.png)
        /// </summary>
        IEnumerator PlaceNames()
        {
            var world = Object.FindFirstObjectByType<PSXRacing.Town.TownWorld>();
            var foot = Object.FindFirstObjectByType<OnFoot.FootScreen>();
            var mode = Object.FindFirstObjectByType<OnFoot.ForecourtMode>();
            var walker = ((GameObject)typeof(OnFoot.ForecourtMode).GetField("walker", Any).GetValue(mode)).transform;
            string street = PSXRacing.Town.TownLayout.StreetName, town = City.CityMode.Instance.VenueName;
            string Shop(PSXRacing.Town.TownVenue.Kind k) => PSXRacing.Town.TownVenue.TitleOf(k);
            Check(Header(foot).text.StartsWith(street + " "), "at your own door the header says the street", Header(foot).text);
            var stands = new System.Collections.Generic.List<(string name, string at, Vector3 p)>();
            void Add(string name, string at, params Transform[] ts) { foreach (var t in ts) if (t != null) stands.Add((name, at, t.position)); }
            Add("FORECOURT", "a pump", GasPump.All.Select(p => p.transform).ToArray());
            Add("FORECOURT", "the store's door", OnFoot.StoreDoor.All.Select(d => d.transform).ToArray());
            Add(Shop(PSXRacing.Town.TownVenue.Kind.Dealer), "a car of the dealer's", world.dealerSpots);
            Add(Shop(PSXRacing.Town.TownVenue.Kind.Dealer), "the dealer's door", world.dealerDoor);
            Add(Shop(PSXRacing.Town.TownVenue.Kind.Junkyard), "a wreck", world.yardSpots);
            Add(Shop(PSXRacing.Town.TownVenue.Kind.Junkyard), "the yard's gate", world.yardGate);
            Add(Shop(PSXRacing.Town.TownVenue.Kind.Pizzeria), "the pizzeria", world.pizzaHooks);
            Add(Shop(PSXRacing.Town.TownVenue.Kind.Mechanic), "the mechanic's door", world.mechanicDoor);
            Add(Shop(PSXRacing.Town.TownVenue.Kind.PaintShop), "the paint shop's door", world.paintDoor);
            Add(CarMeets.PlaceName, "a stall of the meet", world.meetSpots);
            Add(street, "a neighbour's door", world.dropDoors);
            Vector2 a = world.roadPoints[0], b = world.roadPoints[1];
            for (int i = 1; i < 12; i++) { var m = Vector2.Lerp(a, b, i / 12f); if (Mathf.Abs(m.x) < 140f) stands.Add((town, "the main street at " + m.x.ToString("0"), new Vector3(m.x, 1f, m.y))); }
            Vector3 home = walker.position;
            string wrong = null;
            var body = walker.GetComponent<CharacterController>();
            foreach (var (name, at, p) in stands)
            {
                body.enabled = false;
                walker.position = p + Vector3.up * 0.3f;
                body.enabled = true;
                yield return Frames(3);
                string said = Header(foot).text;
                if (!said.StartsWith(Glyphs.Safe(name) + " ")) wrong = (wrong == null ? "" : wrong + ", ") + at + ": \"" + said + "\", not " + name;
            }
            Check(wrong == null, "the header names the place at all " + stands.Count + " stands: " + string.Join(", ", stands.GroupBy(s => s.name).Select(g => g.Key + " " + g.Count())), wrong);
            // on past the end of the main street, the road in, and up your street: one name after the other, no third one between
            string order = "";
            Vector2 end = world.roadPoints[world.roadRuns[0] + world.roadRuns[1] - 1];
            for (int i = 0; i <= 60; i++)
            {
                var m = Vector2.Lerp(Vector2.zero, end, i / 60f);
                string n = new PSXRacing.Town.TownPlaces(world, town, "FORECOURT").At(new Vector3(m.x, 0f, m.y));
                if (!order.EndsWith(n)) order += (order == "" ? "" : " > ") + n;
            }
            Check(order == town + " > " + street, "walking home along the road", order);

            var pump = GasPump.All.FirstOrDefault(p => p != null);
            if (pump != null)
            {
                body.enabled = false;
                walker.position = pump.transform.position + new Vector3(4f, 0f, -4f);
                walker.rotation = Quaternion.LookRotation(new Vector3(-1f, 0f, 1f));
                body.enabled = true;
                MenuKit.ScreenSizeOverride = new Vector2(1920, 1080);
                using (var rig = new PictureRig(1920, 1080))
                {
                    yield return Frames(20);
                    MenuGoPlayCheck.Line("    " + rig.Take("hud_afoot_pump") + ": " + Header(foot).text);
                }
            }
            body.enabled = false;
            walker.position = home;
            body.enabled = true;
            yield return Frames(3);
            Check(Header(foot).text.StartsWith(street + " "), "home again: the street", Header(foot).text);
        }

        /// <summary>The widest line the header can hold on this screen: the longest name, a million and more, the widest day.
        /// It ends on the screen and lies on nothing. (hud_afoot_*_long.png)</summary>
        IEnumerator LongestHeader(string on, PictureRig rig)
        {
            var foot = Object.FindFirstObjectByType<OnFoot.FootScreen>();
            var text = Header(foot);
            string was = text.text;
            string Widest(System.Collections.Generic.IEnumerable<string> of) => of.OrderByDescending(s => RaceHUD.NameWide(text, Glyphs.Safe(s))).First();
            var names = new PSXRacing.Town.TownPlaces(Object.FindFirstObjectByType<PSXRacing.Town.TownWorld>(), City.CityMode.Instance.VenueName, "FORECOURT").Names();
            text.text = Widest(names) + "   ·   " + MenuKit.Money(1888888) + "   ·   " + Widest(Enumerable.Range(0, 366).Select(d => LifeRules.DateLabel(d).ToUpperInvariant())) + "   ·   " + Widest(LifeRules.SlotNames);
            yield return Frames(3);
            Canvas.ForceUpdateCanvases();
            var at = FpsPlaceCheck.Share(FpsPlaceCheck.Written(text), text.rectTransform);
            Check(at.xMin >= 0f && at.xMax <= 0.98f, on + ": the widest of " + names.Count + " names, sum and day stays on the screen: \"" + text.text + "\"", "to " + (at.xMax * 100f).ToString("0") + " % of the width");
            MenuGoPlayCheck.Line("    " + rig.Take("hud_afoot_" + on + "_long"));
            text.text = was;
        }

        /// <summary>Where the running game's own FPS line stands (its place on the canvas, not what the rule says).</summary>
        static FpsOverlay.Spot LineIs()
        {
            var o = Object.FindFirstObjectByType<FpsOverlay>();
            var line = (Text)typeof(FpsOverlay).GetField("text", Any).GetValue(o);
            if (Mathf.Abs(line.rectTransform.localEulerAngles.z) < 1f) return FpsOverlay.Spot.Upright;
            return line.rectTransform.anchorMax.y > 0.5f ? FpsOverlay.Spot.Fps : FpsOverlay.Spot.FpsUnderHole;
        }

        /// <summary>The overlay canvases on a camera of a given size, until it is disposed of.</summary>
        sealed class PictureRig : System.IDisposable
        {
            readonly GameObject go;
            readonly RenderTexture rt;
            readonly Camera cam;
            readonly System.Collections.Generic.List<Canvas> changed = new System.Collections.Generic.List<Canvas>();

            internal PictureRig(int w, int h)
            {
                go = new GameObject("HudPictureCamera");
                rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32);
                go.transform.position = new Vector3(0f, -9000f, 0f);
                cam = go.AddComponent<Camera>();
                cam.clearFlags = CameraClearFlags.SolidColor;
                cam.backgroundColor = new Color(0.25f, 0.27f, 0.30f, 1f);
                cam.nearClipPlane = 0.1f; cam.farClipPlane = 10f;
                cam.targetTexture = rt;
                Adopt();
            }

            /// <summary>What has come up since (the settings menu makes its canvas when it is opened).</summary>
            internal void Adopt()
            {
                foreach (var c in Object.FindObjectsByType<Canvas>())
                {
                    if (!c.isRootCanvas || !c.isActiveAndEnabled || c.renderMode != RenderMode.ScreenSpaceOverlay) continue;
                    c.renderMode = RenderMode.ScreenSpaceCamera; c.worldCamera = cam; c.planeDistance = 1f;
                    changed.Add(c);
                }
            }

            internal string Take(string name, bool drive = false)
            {
                if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null) return "no graphics device";
                string dir = Path.Combine(Path.GetDirectoryName(Application.dataPath), "Screenshots", "menus1222");
                Directory.CreateDirectory(dir);
                string path = Path.Combine(dir, name + ".png");
                Canvas.ForceUpdateCanvases();
                foreach (var c in changed) MenuKit.Resharpen(c);
                Canvas.ForceUpdateCanvases();
                string touch = FpsPlaceCheck.Touches(drive);
                Check(touch == null, "nothing of " + name + " stands where the FPS line does", touch);
                if (name.StartsWith("race_") || name.StartsWith("hud_"))
                {
                    string pairs = FpsPlaceCheck.Pairs();
                    Check(pairs == null, "nothing on the race HUD of " + name + " lies on anything else", pairs);
                }
                var request = new UnityEngine.Rendering.RenderPipeline.StandardRequest { destination = rt };
                if (!UnityEngine.Rendering.RenderPipeline.SupportsRenderRequest(cam, request)) return "the pipeline takes no request";
                UnityEngine.Rendering.RenderPipeline.SubmitRenderRequest(cam, request);
                var prev = RenderTexture.active;
                RenderTexture.active = rt;
                var tex = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false);
                tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
                tex.Apply();
                RenderTexture.active = prev;
                File.WriteAllBytes(path, tex.EncodeToPNG());
                Object.Destroy(tex);
                return path + " (" + changed.Count + " canvases)";
            }

            public void Dispose()
            {
                foreach (var c in changed) if (c != null) { c.renderMode = RenderMode.ScreenSpaceOverlay; c.worldCamera = null; }
                Object.Destroy(go);
                rt.Release();
                Object.Destroy(rt);
            }
        }

        IEnumerator IsStreet(string what)
        {
            int town = PSXRacing.Town.TownLayout.HomeSceneIndex;
            yield return WaitScene(town);
            Check(SceneManager.GetActiveScene().buildIndex == town && RaceHandoff.FreeRoam, what + ": in the car, in your own street", SceneManager.GetActiveScene().name);
        }

        IEnumerator Start()
        {
            DontDestroyOnLoad(gameObject);
            yield return Frames(30);
            var rookie = Events.ById("rookie");
            // PSX_MENUGO_FROM=counter: only F on (the mechanic's counter, the toolbox, GET UNDER IT), no road is loaded;
            // =race,counter: the first race's pictures before that; =race: those only; =afoot: only the walk in the town
            string from = System.Environment.GetEnvironmentVariable("PSX_MENUGO_FROM");
            if (from == "counter")
            {
                yield return Home("main");
                goto Counter;
            }
            if (from == "afoot")
            {
                yield return Home("main");
                goto Afoot;
            }

            MenuGoPlayCheck.Section("A. SAT 2 MORNING: the ROOKIE CUP is on");
            yield return Home("main");
            if (Press("Btn_ROOKIE", "the hub's row names the race")) yield return Frames();
            Check((string)Get("tab") == "prerace" && Find("Btn_now_go_event") != null && Find("Btn_now_drive_event") != null, "its page has GO TO EVENT and DRIVE THERE", Get("tab"));
            int venue = Events.VenueOf(rookie, 0);
            if (Press("Btn_now_go_event", "GO TO EVENT, one press"))
            {
                yield return WaitScene(TrackCatalog.SceneIndex(venue));
                Check(SceneManager.GetActiveScene().buildIndex == TrackCatalog.SceneIndex(venue), "the event's road loads", SceneManager.GetActiveScene().name);
                Check(RaceHandoff.EventKey == "rookie#0" && RaceHandoff.EventRace == 0 && RaceHandoff.TrafficLevel == TrafficLevels.None &&
                      TimeOfDay.InSlot(RaceHandoff.TimeOfDayIndex, LifeRules.MorningSlot), "with the event's key, hour and closed roads", RaceHandoff.EventKey);
                float t1 = Time.realtimeSinceStartup;
                while (Time.realtimeSinceStartup - t1 < 2f) yield return null;
                yield return HudDistances();
                yield return RacePictures();
                RaceHandoff.FinishPos = 2; RaceHandoff.FieldSize = 8; RaceHandoff.MetersDriven = 3000f; RaceHandoff.RaceTimeSeconds = 240f;
                RaceHandoff.ResultReady = true;
                yield return Home("main");
                Check(Events.PlaceOf(Events.EntryFor(S, rookie, 0), 0) == 2, "the result is banked at the house: P2");
            }
            MenuGoPlayCheck.Section("A2. the house on a phone, with SHOW FPS on");
            yield return PhoneHouse();
            Afoot:
            MenuGoPlayCheck.Section("A3. on foot in your own street: the header beside MENU, and the name of the place");
            yield return HomeAfoot();
            if (from == "afoot") goto Done;
            if (from == "race,counter") goto Counter;
            if (from == "race") goto Done;

            // the second race, from the calendar and from the list
            int day2 = Events.RaceDay(rookie, 0, 1), slot2 = Events.RaceSlot(rookie, 1);
            Call("LookAt", day2, slot2);
            Set("tab", "main");
            Call("Rebuild");
            yield return Frames();
            if (Press("Btn_EVENT_PAGE", "the calendar's block of race 2 opens the event"))
            {
                yield return Frames();
                Check((string)Get("tab") == "events" && (string)Get("evView") == "rookie", "on the event's page", Get("tab") + "/" + Get("evView"));
                Check(Find("Btn_now_go_event") == null, "no GO TO EVENT before the day");
                Call("GoBack");
                yield return Frames();
                Check((string)Get("tab") == "main", "BACK goes to the calendar", Get("tab"));
            }
            S.day = day2; S.slotIndex = slot2;
            LifeSimManager.Save();
            yield return Home("events");
            if (Press("Btn_EVENT_rookie", "the EVENTS list opens it")) yield return Frames();
            if (Press("Btn_now_drive_event", "DRIVE THERE, one press")) yield return IsStreet("the event");

            MenuGoPlayCheck.Section("B. TUE AFTERNOON: the shift is on");
            S.jobFrom = S.dutyFrom = 0;
            int tue = S.day + 1;
            while (LifeRules.WeekCol(tue) != 2) tue++;
            S.day = tue; S.slotIndex = LifeRules.AfternoonSlot;
            foreach (var c in S.cars) c.fuel = 95f;
            LifeSimManager.Save();
            yield return Home("main");
            if (Press("Btn_JOB", "the hub's JOB tile")) yield return Frames();
            Check((string)Get("tab") == "jobs" && (int)Get("pagerPages") <= 1, "THE JOB is one screen", Get("pagerPages"));
            Check(Find("Btn_now_go_work") != null && Find("Btn_now_drive_work") == null, "GO TO WORK, and no drive to it (PhoneFootPlayCheck.RunDesk goes)");

            MenuGoPlayCheck.Section("C. the JAPANESE CLUB's meet is on");
            var jp = Clubs.ById("japanese");
            while (!jp.MeetOn(S.day)) S.day++;
            S.slotIndex = jp.meetSlot;
            LifeSimManager.Save();
            yield return Home("club");
            Set("clubView", "japanese");
            Call("Rebuild");
            yield return Frames();
            if (Press("Btn_now_drive_meet", "DRIVE TO THE MEET, one press")) yield return IsStreet("the meet");

            MenuGoPlayCheck.Section("D. CHANGE PLATE");
            yield return Home("main");
            Set("garageCarId", S.ActiveCar.id);
            Set("tab", "plate");
            Call("Rebuild");
            yield return Frames();
            Check((int)Get("pagerPages") <= 1, "one screen", Get("pagerPages"));
            Check(Soft() == null, "every letter is cut for the size it is shown at", Soft());
            Set("tab", "carmenu");
            Call("Rebuild");
            yield return Frames();
            Check(Soft() == null, "and on the car's page", Soft());
            Set("tab", "plate");
            Call("Rebuild");
            yield return Frames();
            if (Press("Btn_PLATE_CLEAR", "CLEAR")) yield return Frames();
            foreach (var k in new[] { "Key_R", "Key_E", "Key_D", "Key_DASH", "Key_8", "Key_9" }) { Press(k, "key " + k); yield return Frames(2); }
            if (Press("Btn_PLATE_DELETE", "DELETE")) yield return Frames();
            if (Press("Btn_PLATE_SAVE_PLATE", "SAVE")) yield return Frames();
            Check(S.ActiveCar.plate == "RED-8", "the car wears RED-8", S.ActiveCar.plate);

            // ... and typed on a keyboard: the letters go straight in, Backspace, a mouse click on a key, ENTER saves, Escape leaves it as it was
            var bg = InputSystem.settings.backgroundBehavior;
            var ed = InputSystem.settings.editorInputBehaviorInPlayMode;
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            InputSystem.settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
            Keyboard kbd = null;
            try { kbd = InputSystem.AddDevice<Keyboard>(); } catch (System.Exception e) { Check(false, "a keyboard for the check", e.Message); }
            if (kbd != null)
            {
                IEnumerator Tap(Key k)
                {
                    InputSystem.QueueStateEvent(kbd, new KeyboardState(k)); yield return Frames(3);
                    InputSystem.QueueStateEvent(kbd, new KeyboardState()); yield return Frames(3);
                }
                IEnumerator Open()
                {
                    Set("plateDraft", null);
                    Set("tab", "plate");
                    Call("Rebuild");
                    yield return Frames();
                }
                yield return Open();
                if (Press("Btn_PLATE_CLEAR", "CLEAR")) yield return Frames(2);
                foreach (char c in "go 42x") { InputSystem.QueueTextEvent(kbd, c); yield return Frames(2); }
                Check((string)Get("plateDraft") == "GO 42X", "typed: GO 42X", Get("plateDraft"));
                yield return Tap(Key.Backspace);
                Check((string)Get("plateDraft") == "GO 42", "Backspace: GO 42", Get("plateDraft"));
                Press("Key_7", "a click on the key 7");
                yield return Frames(2);
                yield return Tap(Key.Enter);
                Check(S.ActiveCar.plate == "GO 427" && (string)Get("tab") == "carmenu", "ENTER saves: the car wears GO 427", S.ActiveCar.plate + ", " + Get("tab"));
                yield return Open();
                InputSystem.QueueTextEvent(kbd, 'z');
                yield return Frames(2);
                yield return Tap(Key.Escape);
                Check(S.ActiveCar.plate == "GO 427" && (string)Get("tab") == "carmenu", "Escape cancels: still GO 427", S.ActiveCar.plate + ", " + Get("tab"));
                InputSystem.RemoveDevice(kbd);
            }
            InputSystem.settings.backgroundBehavior = bg;
            InputSystem.settings.editorInputBehaviorInPlayMode = ed;

            MenuGoPlayCheck.Section("E. BILLS");
            Set("tab", "bills");
            Call("Rebuild");
            yield return Frames();
            Check((int)Get("pagerPages") <= 1, "one screen", Get("pagerPages"));
            if (Press("Btn_BILL_ins", "the insurance card opens"))
            {
                yield return Frames();
                Check((string)Get("billsView") == "ins", "its details", Get("billsView"));
                Call("GoBack");
                yield return Frames();
                Check((string)Get("tab") == "bills" && (string)Get("billsView") == "", "BACK is the cards", Get("tab") + "/" + Get("billsView"));
            }
            Counter:
            MenuGoPlayCheck.Section("F. the mechanic's counter in town: a known fault and the parts are ordered there");
            var mech = Places.ById("mechanic");
            var mine = S.ActiveCar;
            CarFault fault = null;
            foreach (var stat in new[] { "engine", "carHP", "paint", "tires" })
            {
                var f = FaultCatalog.RollWearFault(mine, stat, false, "wear", "jpn");
                if (f == null || !FaultCatalog.GetQuote(S, mine, f, FaultCatalog.Venue.Mechanic).available) continue;
                fault = f;
                break;
            }
            Check(fault != null, "a fault the mechanic mends", fault?.label);
            if (fault != null && mech != null)
            {
                fault.hidden = false; fault.diagnosed = true;
                mine.faults.Add(fault);
                mine.standAt = "mechanic";
                HomeCalls.TaxiToPlace(S, mech, "service");
                Set("garageCarId", mine.id);
                Set("tab", "service");
                Call("Rebuild");
                yield return Frames();
                Check((int)Get("pagerPages") <= 1, "the counter is one screen", Get("pagerPages"));
                if (Press("Btn_parts_door", "PARTS + TUNING at the counter"))
                {
                    yield return Frames();
                    Check((string)Get("tab") == "tune", "the parts shop", Get("tab"));
                    Call("GoBack");
                    yield return Frames();
                    Check((string)Get("tab") == "service", "BACK is the counter", Get("tab"));
                }
                if (Press("Btn_REPAIRS", "REPAIR WHAT IS WRONG"))
                {
                    yield return Frames();
                    Check((string)Get("tab") == "repairs", "the known faults", Get("tab"));
                    Call("GoBack");
                    yield return Frames();
                    Check((string)Get("tab") == "service", "BACK is the counter", Get("tab"));
                    Press("Btn_REPAIRS", "and in again");
                    yield return Frames();
                    int cash = S.money;
                    var order = FindObjectsByType<Button>().FirstOrDefault(b => b.isActiveAndEnabled && b.interactable && b.GetComponentsInChildren<Text>().Any(t => t.text.StartsWith("MECH ")));
                    Check(order != null, "MECH can be pressed at the counter");
                    if (order != null)
                    {
                        order.onClick.Invoke();
                        yield return Frames();
                        Check(S.money < cash && S.pendingParts.Exists(p => p.carId == mine.id && p.faultId == fault.id), "the repair is ordered and paid", (cash - S.money) + " $");
                    }
                }
                // ---- the tools the counter sells (none is sold at home)
                Set("tab", "service");
                Call("Rebuild");
                yield return Frames();
                S.tools.Remove(Toolbox.Lamp);
                if (Press("Btn_tools_door", "TOOLS FOR SALE at the counter"))
                {
                    yield return Frames();
                    Check((int)Get("pagerPages") <= 1, "every tool on one screen", Get("pagerPages"));
                    int cash = S.money;
                    Press("Btn_BUY_TOOL_" + Toolbox.Lamp, "a tool is bought");
                    yield return Frames();
                    Check(Toolbox.Owned(S, Toolbox.Lamp) && S.money < cash, "paid and owned", (cash - S.money) + " $");
                    Call("GoBack");
                    yield return Frames();
                    Check((string)Get("tab") == "service" && (string)Get("serviceView") == "", "BACK is the counter", Get("tab") + "/" + Get("serviceView"));
                }
                HomeCalls.TaxiVisitOrd = -1;
                S.tools.Remove(Toolbox.Lamp);
                Set("tab", "toolbox");
                Call("Rebuild");
                yield return Frames();
                {
                    var drive = Find("Btn_TOOLS_DRIVE");
                    Check(drive != null && !drive.interactable && drive.GetComponentsInChildren<Text>().Any(t => t.text.Contains("DELMAR")), "with the car in the shop DRIVE THERE is grey and says why");
                }
                // the car is back
                S.pendingParts.RemoveAll(p => p.carId == mine.id);
                mine.standAt = "";
                Call("Rebuild");
                yield return Frames();
                {
                    int cash = S.money;
                    var card = Find("Btn_TOOL_" + Toolbox.Lamp);
                    if (card != null && card.interactable) card.onClick.Invoke();
                    yield return Frames();
                    Check(!Toolbox.Owned(S, Toolbox.Lamp) && S.money == cash && Find("Btn_BUY_TOOL_") == null, "at home the toolbox sells nothing");
                    if (Press("Btn_TOOLS_DRIVE", "DRIVE THERE")) yield return Frames();
                    Check((string)Get("tab") == "drive", "is the page to drive out by", Get("tab"));
                }
            }

            MenuGoPlayCheck.Section("H. GET UNDER IT on a car for sale: a find lowers the price");
            if (S.newspaper.Count > 0)
            {
                // Every step is its button, at 1920x1080, with a picture of each page. Given: the car's one hidden fault, a
                // seller who allows the stands, and a look that finds it (three dice).
                MenuKit.ScreenSizeOverride = new Vector2(1920, 1080);
                yield return Home("main");
                var listing = S.newspaper[0];
                var v = Viewings.Open(S, listing, "paper");
                v.car.faults.Clear();
                var oil = FaultCatalog.MakeById("oil_leak", "jpn");
                oil.hidden = true;
                v.car.faults.Add(oil);
                v.offerPrice = Viewings.Reprice(v);
                if (!S.tools.Contains(Toolbox.Jack)) S.tools.Add(Toolbox.Jack);   // (his own jack and stands, in the trunk)
                v.visitDay = S.day;
                S.activeViewing = v.key;
                Set("tab", "viewing");
                Call("Rebuild");
                yield return Frames();
                int asked = v.offerPrice;
                Check(asked >= 500 && asked == v.askPrice, "the seller asks the advert's price: nobody has found anything yet", MenuKit.Money(asked) + " for the " + v.car.displayName);
                Shown(MenuKit.Money(asked), "and the page shows it");
                Shown("AT A PRIVATE SELLER'S", "the header says where he is");
                MenuGoPlayCheck.Line("    " + HudPicture("under_1_seller"));
                if (Press("Btn_VIEW_UNDER", "GET UNDER IT")) yield return Frames();
                Check((string)Get("tab") == "inspect", "is the inspection of his car", Get("tab"));
                Shown("AT A PRIVATE SELLER'S", "still in his driveway");
                if (Press("Btn_ENGINE", "ENGINE")) yield return Frames();
                if (Press("Btn_OIL PAN", "OIL PAN, with the car on its wheels")) yield return Frames();
                Check(oil.hidden && v.offerPrice == asked, "opening it told nothing and cost him nothing", v.offerPrice);
                if (Press("Btn_ASK FOR STANDS", "ASK FOR STANDS")) yield return Frames();
                if (v.standsRefused)
                {
                    v.standsRefused = false; v.leverage = Mathf.Max(0, v.leverage - 1);   // (the dice said no: this seller allows it)
                    Call("Rebuild");
                    yield return Frames();
                    if (Press("Btn_PUT IT ON", "PUT IT ON STANDS")) yield return Frames();
                }
                Check(Toolbox.RaiseOf(S, v.car) != Toolbox.Raise.Ground, "the car is up", Toolbox.RaiseOf(S, v.car));
                var dice = Workbench.D100;
                Workbench.D100 = () => 1;
                if (Press("Btn_INSPECT", "INSPECT")) yield return Frames();
                Workbench.D100 = dice;
                int now = v.offerPrice;
                Check(!oil.hidden && now < asked && now > 0, "the leak is found and the seller has come down", MenuKit.Money(asked) + " > " + MenuKit.Money(now));
                Shown("The seller comes down " + MenuKit.Money(asked - now) + ", to " + MenuKit.Money(now), "the page says by how much, and to what");
                MenuGoPlayCheck.Line("    " + HudPicture("under_2_find"));
                if (Press("Btn_DONE HERE", "DONE HERE")) yield return Frames();
                if (Press("Btn_FINISH INSPECTION", "FINISH INSPECTION")) yield return Frames();
                Check((string)Get("tab") == "viewing", "is the seller's page again", Get("tab"));
                Shown(MenuKit.Money(now), "with the lower price");
                Shown("BUY IT  " + MenuKit.Money(now), "and that is what the car now costs");
                MenuGoPlayCheck.Line("    " + HudPicture("under_3_seller_after"));
                S.activeViewing = "";
                MenuKit.ScreenSizeOverride = Vector2.zero;
                yield return Home("main");
            }


            MenuGoPlayCheck.Section("G. BACK from a club's page");
            Set("tab", "club");
            Set("clubView", "japanese");
            Call("Rebuild");
            yield return Frames();
            Call("GoBack");
            yield return Frames();
            Check((string)Get("tab") == "club" && (string)Get("clubView") == "", "is the list of clubs", Get("tab") + "/" + Get("clubView"));

            Done:
            MenuGoPlayCheck.Finish();
            LifeSimManager.UseCareerSave();
            // PSX_MENU_THEN=parts: the parts shop's own check in the same start (it ends the editor itself)
            if (System.Environment.GetEnvironmentVariable("PSX_MENU_THEN") == "parts")
            {
                EditorApplication.playModeStateChanged += MenuGoPlayCheck.ThenParts;
                EditorApplication.ExitPlaymode();
                yield break;
            }
            if (System.Environment.GetEnvironmentVariable("PSX_MENU_THEN") == "selftest")
            {
                EditorApplication.playModeStateChanged += MenuGoPlayCheck.ThenSelfTest;
                EditorApplication.ExitPlaymode();
                yield break;
            }
            EditorApplication.Exit(MenuGoPlayCheck.failures == 0 ? 0 : 1);
        }
    }
}
