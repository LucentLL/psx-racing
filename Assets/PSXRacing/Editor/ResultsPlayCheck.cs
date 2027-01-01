using System.Collections;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using PSXRacing.LifeSim;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// THE RESULTS AND THE MAGAZINE'S PICTURE, IN A RACE THAT WAS DRIVEN (PC153 slides 6 and 13). On a copy of a career (PSX_PC152_SAVE, never written back):
    /// the page before the second race of its ROOKIE CUP, GO TO RACE, an autopilot in his car to the flag, the footage saved with T, the results with ENTER,
    /// home with ENTER; there the balance must be the page's. Pictures in PSX_RESULTS_OUT (results.png is the whole screen, 1920x1080).
    ///   Unity -batchmode -projectPath P -executeMethod PSXRacing.EditorTools.ResultsPlayCheck.Run   (no -quit)
    /// </summary>
    public static class ResultsPlayCheck
    {
        internal static StringBuilder log; internal static int failures;
        internal static string Env(string k, string d) { var v = System.Environment.GetEnvironmentVariable(k); return string.IsNullOrEmpty(v) ? d : v; }
        internal static string Out => Env("PSX_RESULTS_OUT", Path.Combine(Path.GetDirectoryName(Application.dataPath), "Screenshots", "results"));

        public static void Run()
        {
            log = new StringBuilder(); failures = 0; ShaderUtil.allowAsyncCompilation = false;   // (as in the exe: the first picture is not taken before its shader is there)
            Directory.CreateDirectory(Out);
            Tapes.DirOverride = Path.Combine(Out, "tapes");
            if (Directory.Exists(Tapes.DirOverride)) Directory.Delete(Tapes.DirOverride, true);
            LifeSimManager.UseScratchSave("resultsplay");
            LifeSimManager.StartNewGame("ROBIN", 25, LifeRules.DefaultJobIndex);
            var s = JsonUtility.FromJson<LifeState>(File.ReadAllText(Env("PSX_PC152_SAVE", "")));
            typeof(LifeSimManager).GetField("state", BindingFlags.NonPublic | BindingFlags.Static).SetValue(null, s);
            LifeSimManager.MigrateToDriverFile(s);   // (as loading it in the game does)
            var e = s.evEntries.Find(x => x.id == "rookie"); var ev = Events.ById("rookie");
            s.day = Events.RaceDay(ev, e.edition, 1); s.slotIndex = Events.RaceSlot(ev, 1); s.dutyFrom = Duty.Ord(s.day, s.slotIndex);
            s.ActiveCar.fuel = Mathf.Max(s.ActiveCar.fuel, 60f);
            Duty.lastNotice = null;
            LifeSimManager.Save();
            RaceHandoff.ClearAll();
            // (a box that has not drawn this road on the card before: its shaders side by side while the race goes on, not one after the other before the first
            // frame; Picture waits for them)
            EditorSettings.asyncShaderCompilation = true; ShaderUtil.allowAsyncCompilation = true;
            // the road of this race has to be in the list of scenes (a test box carries a few of them only)
            scenesWere = EditorBuildSettings.scenes;
            string road = "Assets/PSXRacing/Scenes/" + TrackCatalog.SceneIdOf(Events.VenueOf(ev, 1)) + ".unity";
            Say("the road: " + road + (File.Exists(road) ? "" : ", NOT HERE"));
            var list = scenesWere.ToList(); if (!list.Exists(x => x.path == road)) { list.Add(new EditorBuildSettingsScene(road, true)); EditorBuildSettings.scenes = list.ToArray(); }
            EditorSceneManager.OpenScene(EditorBuildSettings.scenes[0].path);
            EditorSettings.enterPlayModeOptionsEnabled = true; EditorSettings.enterPlayModeOptions = EnterPlayModeOptions.DisableDomainReload;
            EditorApplication.playModeStateChanged += OnState; EditorApplication.EnterPlaymode();
        }

        static EditorBuildSettingsScene[] scenesWere;

        static void OnState(PlayModeStateChange s)
        {
            if (s != PlayModeStateChange.EnteredPlayMode) return;
            EditorApplication.playModeStateChanged -= OnState;
            var go = new GameObject("ResultsPlayRunner"); Object.DontDestroyOnLoad(go); go.AddComponent<ResultsPlayRunner>();
        }

        internal static void Say(string t) { log.AppendLine("  " + t); Debug.Log("[RESULTSPLAY] " + t); File.WriteAllText(Path.Combine(Out, "results.txt"), log.ToString()); }
        internal static void Check(bool ok, string what, object got = null) { if (!ok) failures++; Say((ok ? "ok   " : "FAIL ") + what + (got != null ? "  [" + got + "]" : "")); }
        internal static void Finish()
        {
            Say(failures == 0 ? "RESULTS PLAY PASS" : "RESULTS PLAY FAIL: " + failures);
            if (scenesWere != null) EditorBuildSettings.scenes = scenesWere;
            LifeSimManager.DeleteSave(); LifeSimManager.UseCareerSave(); Tapes.DirOverride = null;
            EditorApplication.Exit(failures == 0 ? 0 : 1);
        }
    }

    public class ResultsPlayRunner : MonoBehaviour
    {
        const BindingFlags Any = BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance | BindingFlags.Static;
        static void Say(string t) => ResultsPlayCheck.Say(t);
        static void Check(bool ok, string what, object got = null) => ResultsPlayCheck.Check(ok, what, got);
        int thrown; Keyboard kb;

        void OnEnable() => Application.logMessageReceived += Heard;
        void OnDisable() => Application.logMessageReceived -= Heard;
        void Heard(string what, string stack, LogType type) { if (type == LogType.Exception && thrown++ < 5) Say("thrown: " + what + " " + (stack ?? "").Split('\n')[0]); }
        void Update() => AudioListener.pause = true;

        static LifeHomeScreen Home => FindFirstObjectByType<LifeHomeScreen>();
        static Button Find(string label) => FindObjectsByType<Button>(FindObjectsSortMode.None).FirstOrDefault(b => b.isActiveAndEnabled && b.IsInteractable() && b.GetComponentsInChildren<Text>().Any(t => t.text.Contains(label)));
        static bool Press(string label)
        {
            var b = Find(label); if (b == null) return false;
            ExecuteEvents.Execute(b.gameObject, new BaseEventData(EventSystem.current), ExecuteEvents.submitHandler); return true;
        }
        IEnumerator Key(Key k)
        {
            InputSystem.QueueStateEvent(kb, new KeyboardState(k)); yield return null; yield return null;
            InputSystem.QueueStateEvent(kb, new KeyboardState()); yield return null; yield return null;
        }
        /// <summary>Until nothing is being compiled any more: asked three times, a frame drawn in between can want another one.</summary>
        static IEnumerator Shaders()
        {
            float t = Time.realtimeSinceStartup;
            for (int i = 0; i < 3; i++) { yield return new WaitForSecondsRealtime(0.5f); while (ShaderUtil.anythingCompiling && Time.realtimeSinceStartup - t < 240f) yield return null; }
            if (Time.realtimeSinceStartup - t > 3f) Say("waited " + (Time.realtimeSinceStartup - t).ToString("0") + " s for shaders");
        }
        static IEnumerator Wait(System.Func<bool> until, float seconds) { float t = Time.realtimeSinceStartup; while (!until() && Time.realtimeSinceStartup - t < seconds) yield return null; }
        IEnumerator AtHome() { yield return Wait(() => SceneManager.GetActiveScene().buildIndex == 0 && Home != null, 240f); for (int i = 0; i < 25; i++) yield return null; Check(Home != null, "he is home", SceneManager.GetActiveScene().name); }

        IEnumerator Start()
        {
            // (without a window in front the keys of a check are dropped, unless these two say otherwise)
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            InputSystem.settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
            kb = InputSystem.AddDevice<Keyboard>(); kb.MakeCurrent();
            var body = Body();
            while (true)
            {
                object cur = null; bool more;
                try { more = body.MoveNext(); if (more) cur = body.Current; }
                catch (System.Exception e) { more = false; Check(false, "THREW: " + e.Message); Debug.LogException(e); }
                if (!more) break;
                yield return cur;
            }
            Time.timeScale = 1f;
            Check(thrown == 0, "nothing thrown", thrown);
            InputSystem.RemoveDevice(kb);
            ResultsPlayCheck.Finish();
        }

        IEnumerator Body()
        {
            yield return AtHome();
            if (ResultsPlayCheck.Env("PSX_SHOPS", "") == "only") { yield return Shops(); yield break; }
            var home = Home; var s = LifeSimManager.State;
            typeof(LifeHomeScreen).GetField("raceFromLine", Any).SetValue(home, true);
            typeof(LifeHomeScreen).GetField("tab", Any).SetValue(home, "prerace");
            typeof(LifeHomeScreen).GetMethod("Rebuild", Any, null, System.Type.EmptyTypes, null).Invoke(home, null);
            yield return null; yield return null;
            string Page() => string.Join(" | ", FindObjectsByType<Text>(FindObjectsSortMode.None).Where(t => t.isActiveAndEnabled).Select(t => t.text));
            var start = FindObjectsByType<Button>(FindObjectsSortMode.None).FirstOrDefault(b => b.isActiveAndEnabled && b.IsInteractable() && b.GetComponentsInChildren<Text>().Any(t => t.text.StartsWith("START")));
            bool went = start != null;
            Say("buttons: " + string.Join(", ", FindObjectsByType<Button>(FindObjectsSortMode.None).Where(b => b.isActiveAndEnabled).Select(b => b.name)));
            if (went) ExecuteEvents.Execute(start.gameObject, new BaseEventData(EventSystem.current), ExecuteEvents.submitHandler);
            for (int i = 0; i < 5; i++) yield return null;
            if (Find("RACE ANYWAY") != null) Press("RACE ANYWAY");
            for (int i = 0; i < 5; i++) yield return null;
            if (string.IsNullOrEmpty(RaceHandoff.EventKey))
            {   // the button is another one here: the same launch by its name
                Say("the page says: " + Page());
                var due = Events.DueNow(s); Say("due: " + due.Valid + (due.Valid ? " " + due.ev.id + " race " + (due.race + 1) + ", car: " + Events.CarRefusal(due.ev, s.ActiveCar, due.entry) : "") + " at slot " + s.slotIndex);
                typeof(LifeHomeScreen).GetMethod("StartEventRace", Any).Invoke(home, new object[] { due });
                for (int i = 0; i < 5; i++) yield return null;
                if (Find("RACE ANYWAY") != null) Press("RACE ANYWAY");
                for (int i = 0; i < 5; i++) yield return null;
                went = !string.IsNullOrEmpty(RaceHandoff.EventKey);
                if (!went) Say("after it: " + Page());
            }
            Check(went, "the race page has its start", went ? RaceHandoff.EventKey + " race " + (RaceHandoff.EventRace + 1) : string.Join(" | ", FindObjectsByType<Text>(FindObjectsSortMode.None).Where(t => t.isActiveAndEnabled).Select(t => t.text).Take(40)));
            if (!went) yield break;
            yield return Wait(() => RaceManager.Instance != null && RaceManager.Instance.playerCar != null && SceneManager.GetActiveScene().buildIndex != 0, 300f);
            var rm = RaceManager.Instance;
            Check(rm != null, "the race stands", SceneManager.GetActiveScene().name + ", " + Screen.width + "x" + Screen.height);
            if (rm == null) yield break;
            var car = rm.playerCar;
            yield return Wait(() => rm.State != RaceManager.RaceState.Countdown, 480f);
            var input = car.GetComponent<PlayerCarInput>(); if (input != null) { input.inputEnabled = false; input.enabled = false; }
            var auto = car.gameObject.AddComponent<AIDriver>(); auto.path = rm.path; auto.skill = float.Parse(ResultsPlayCheck.Env("PSX_RESULTS_SKILL", "1.02"), System.Globalization.CultureInfo.InvariantCulture); car.allowReverse = false;
            yield return Shaders();   // (so that the still of the race is not one of half the world)
            Time.timeScale = float.Parse(ResultsPlayCheck.Env("PSX_RESULTS_SCALE", "3"), System.Globalization.CultureInfo.InvariantCulture);
            float g0 = Time.time, r0 = Time.realtimeSinceStartup;
            Vector3 from = car.transform.position;
            yield return Wait(() => Time.time - g0 > 45f, 120f);
            float went45 = Vector3.Distance(from, car.transform.position);
            Check(went45 > 150f, "he drives", went45.ToString("0") + " m from the line after 45 s");   // (a box whose road has no ground: no use waiting)
            if (went45 <= 150f) yield break;

            // ---- his own page over the pause menu, in the middle of the race ----
            float scale = Time.timeScale; string had = JsonUtility.ToJson(LifeSimManager.State);
            yield return Key(UnityEngine.InputSystem.Key.Escape); yield return null;
            Check(PauseMenu.IsOpen && Find("PROFILE") != null, "ESC stops the race, PROFILE is in the menu", PauseMenu.IsOpen);
            Press("PROFILE"); yield return null; yield return null;
            Check(ProfileOver.IsOpen && FindObjectsByType<Text>(FindObjectsSortMode.None).Any(t => t.isActiveAndEnabled && t.text == "TROPHIES"), "his page opens over it");
            Vector3 stood = car.transform.position;
            yield return Key(UnityEngine.InputSystem.Key.E); yield return new WaitForSecondsRealtime(0.5f);
            Check((car.transform.position - stood).magnitude < 0.01f, "the race stands still meanwhile");
            yield return Key(UnityEngine.InputSystem.Key.Escape);
            Check(!ProfileOver.IsOpen && PauseMenu.IsOpen, "ESC leaves the page, not the menu");
            yield return Key(UnityEngine.InputSystem.Key.Escape);
            Check(!PauseMenu.IsOpen, "the next ESC goes on with the race");
            string has = JsonUtility.ToJson(LifeSimManager.State); int d = 0; while (d < had.Length && d < has.Length && had[d] == has[d]) d++;
            Check(has == had, "nothing of his career changed by looking", has == had ? "" : had.Substring(Mathf.Max(0, d - 60), Mathf.Min(110, had.Length - Mathf.Max(0, d - 60))) + "   >>>   " + has.Substring(Mathf.Max(0, d - 60), Mathf.Min(110, has.Length - Mathf.Max(0, d - 60))));
            Time.timeScale = scale;
            yield return Wait(() => rm.State == RaceManager.RaceState.Finished || Time.time - g0 > 900f, 1500f);
            Check(rm.State == RaceManager.RaceState.Finished, "at the flag", "P" + RaceHandoff.FinishPos + " of " + rm.allCars.Count + " after " + (Time.time - g0).ToString("0") + " s of the race, " + (Time.realtimeSinceStartup - r0).ToString("0") + " s here");
            if (rm.State != RaceManager.RaceState.Finished) yield break;
            Time.timeScale = 1f;

            // ---- the choice about the recording: SAVE, and its picture ----
            float f0 = Time.time;
            yield return Wait(() => RaceStill.Taken > 0, 12f);
            Check(RaceStill.Taken > 0, "a still of the race was taken", RaceStill.Taken + ", the longest frame of it " + RaceStill.WorstMs.ToString("0.0") + " ms");
            yield return Key(UnityEngine.InputSystem.Key.T);
            var shelf = Tapes.Shelf();   // (it is packed and written beside the game: looked for until it is there)
            for (int i = 0; i < 60 && !(shelf.Count > 0 && File.Exists(RaceStill.FileOf(shelf[0].path))); i++) { yield return new WaitForSecondsRealtime(0.25f); shelf = Tapes.Shelf(); }
            bool still = shelf.Count > 0 && File.Exists(RaceStill.FileOf(shelf[0].path));
            Check(still, "saved with T, its picture lies beside it", shelf.Count > 0 ? Path.GetFileName(shelf[0].path) : "nothing saved");
            if (still) File.Copy(RaceStill.FileOf(shelf[0].path), Path.Combine(ResultsPlayCheck.Out, "still.jpg"), true);
            // some of the field come in
            yield return Wait(() => Time.time - f0 > float.Parse(ResultsPlayCheck.Env("PSX_RESULTS_WAIT", "9"), System.Globalization.CultureInfo.InvariantCulture), 60f);

            // ---- the results, over the race ----
            var size = new Vector2(1920, 1080);
            MenuKit.ScreenSizeOverride = size;
            int money = LifeSimManager.State.money;
            string before = JsonUtility.ToJson(LifeSimManager.State);
            InputSystem.QueueStateEvent(kb, new KeyboardState(UnityEngine.InputSystem.Key.R)); float worst = 0f, usual = Time.unscaledDeltaTime;
            for (int i = 0; i < 12; i++) { yield return null; worst = Mathf.Max(worst, Time.unscaledDeltaTime); if (i == 1) InputSystem.QueueStateEvent(kb, new KeyboardState()); }
            Check(RaceResults.Open, "R opens the results", "longest frame of the twelve " + (worst * 1000f).ToString("0") + " ms, the one before " + (usual * 1000f).ToString("0") + " ms");
            Check(SceneManager.GetActiveScene().buildIndex != 0 && JsonUtility.ToJson(LifeSimManager.State) == before, "and the career is still as it was");
            Check(Find("MENU") == null, "and the race's MENU button is away from its title");
            yield return Shaders();
            yield return Picture("results.png", (int)size.x, (int)size.y);
            var words = FindObjectsByType<RaceResults>(FindObjectsSortMode.None).SelectMany(r => r.GetComponentsInChildren<Text>()).Select(t => t.text).ToList();
            Say("the page: " + string.Join(" | ", words));
            int at = words.IndexOf("NEW BALANCE");
            string says = at >= 0 && at + 1 < words.Count ? words[at + 1] : "";
            MenuKit.ScreenSizeOverride = Vector2.zero;

            // ---- home ----
            if (!RaceResults.Open) yield break;
            yield return new WaitForSecondsRealtime(0.5f);
            yield return Key(UnityEngine.InputSystem.Key.Enter);
            yield return AtHome();
            Check(MenuKit.Money(LifeSimManager.State.money) == says, "at home the balance is the page's", MenuKit.Money(money) + " to " + MenuKit.Money(LifeSimManager.State.money) + ", the page said " + says);
            Check(!RaceResults.Open, "and the page is gone");

            // ---- his own page, after a race that was counted ----
            home = Home; s = LifeSimManager.State; var file = DriverFile.Of(s);
            Say("the race in his file: " + JsonUtility.ToJson(file));
            Check(file.races == 1 && file.miles > 1f && file.topMph > 30f && file.tracks.Count >= 1, "the race is in his file", file.miles.ToString("0.0") + " miles, " + file.topMph.ToString("0") + " mph, hits caused " + file.caused + ", taken " + file.taken + ", walls " + file.walls);
            MenuKit.ScreenSizeOverride = new Vector2(2560, 1440);
            void Open(string tab, int view)
            {
                typeof(LifeHomeScreen).GetField("tab", Any).SetValue(home, tab); typeof(LifeHomeScreen).GetField("pfView", Any).SetValue(home, view);
                typeof(LifeHomeScreen).GetMethod("Rebuild", Any, null, System.Type.EmptyTypes, null).Invoke(home, null);
            }
            for (int v = 0; v < 4; v++)
            {
                Open("profile", v); yield return null;
                if (v == 0)
                {
                    var stage = FindFirstObjectByType<PSXRacing.People.PersonStage>();
                    yield return Wait(() => stage == null || stage.Who != null, 20f);
                    Check(stage != null && stage.Who != null, "he stands on his page");
                }
                yield return Shaders();
                yield return Picture("profile_" + v + ".png", 2560, 1440);
            }

            // ---- the magazine: this recording, its own still, the answer some days later ----
            var tape = Tapes.Shelf().FirstOrDefault(); string why = "nothing on the shelf";
            var use = tape != null ? RaceFootage.Send(s, tape, out why) : null;
            Check(use != null, "sent to a magazine", why);
            if (use != null)
            {
                Say("it wants it as " + use.want + (use.want == 0 ? ", for the picture as 2" : "")); if (use.want == 0) use.want = 2;
                s.day = use.answerDay; RaceFootage.Tick(s); Duty.lastNotice = null;
                Open("main", 0); yield return Shaders();
                Check((string)typeof(LifeHomeScreen).GetField("tab", Any).GetValue(home) == "magnote", "their answer is the first page");
                yield return Picture("magazine.png", 2560, 1440);
            }
            if (ResultsPlayCheck.Env("PSX_SHOPS", "") == "1") yield return Shops();
            MenuKit.ScreenSizeOverride = Vector2.zero;
        }

        /// <summary>The two shops, from the street: looked at, tried on, bought (PSX_SHOPS = 1 after the race, "only" without it); then with the pad and with a finger.</summary>
        IEnumerator Shops()
        {
            var home = Home; var s = LifeSimManager.State; MenuKit.ScreenSizeOverride = new Vector2(2560, 1440);
            void Open(string tab, int view)
            {
                typeof(LifeHomeScreen).GetField("tab", Any).SetValue(home, tab); typeof(LifeHomeScreen).GetMethod("Rebuild", Any, null, System.Type.EmptyTypes, null).Invoke(home, null);
            }
            PlaceShops.ClothesOn = PlaceShops.WheelsOn = true; var l = PSXRacing.People.Wear.Start(3); l.hat = l.glasses = l.extra = ""; s.person = PSXRacing.People.PersonLook.Of(l, 8); Closet.Fill(s); s.relations = null;
            foreach (string shop in new[] { PlaceShops.ClothesId, PlaceShops.WheelsId })
            {
                bool clothes = shop == PlaceShops.ClothesId; PSXRacing.Town.TownReturn.Pending = true; PSXRacing.Town.TownReturn.VenueName = Places.ById(shop).name; Open(PlaceShops.PageOf(shop), 0); yield return null; yield return null;
                var wall = FindFirstObjectByType<LifeHomeScreen.ClothesWall>(); float t0 = Time.realtimeSinceStartup, slow = 0f; while (wall != null && !wall.Loaded && Time.realtimeSinceStartup - t0 < 60f) { yield return null; slow = Mathf.Max(slow, Time.unscaledDeltaTime); }
                Check(clothes ? wall != null && wall.Loaded : FindFirstObjectByType<LifeHomeScreen.WheelWall>() != null, Places.ById(shop).name + " is open", clothes ? wall.Count + " pieces in " + (Time.realtimeSinceStartup - t0).ToString("0.0") + " s, longest frame " + (slow * 1000f).ToString("0") + " ms" : "");
                yield return Shaders(); yield return Picture(shop + "_in.png", 2560, 1440);
                Button It(string part) => FindObjectsByType<Button>(FindObjectsSortMode.None).FirstOrDefault(b => b.isActiveAndEnabled && b.name.StartsWith("Btn_SHOP_") && b.name.Contains(part));
                var thing = It(clothes ? "top_014" : ":gold"); Check(thing != null, "the thing is there"); if (thing == null) continue;
                EventSystem.current.SetSelectedGameObject(thing.gameObject); for (int i = 0; i < 90; i++) yield return null; yield return Shaders(); yield return Picture(shop + "_try.png", 2560, 1440);
                int cash = s.money; ExecuteEvents.Execute(thing.gameObject, new BaseEventData(EventSystem.current), ExecuteEvents.submitHandler); yield return null; var buy = It("BUY"); Check(EventSystem.current.currentSelectedGameObject == buy?.gameObject, "a press on it goes to BUY");
                if (buy != null) ExecuteEvents.Execute(buy.gameObject, new BaseEventData(EventSystem.current), ExecuteEvents.submitHandler); for (int i = 0; i < 40; i++) yield return null;
                Check(s.money < cash && (clothes ? Closet.Has(s, "top_014") && PSXRacing.People.Wear.Read(s.person.wear).top == "top_014" : s.ActiveCar.wheelKey.EndsWith(":gold") && s.wheelRack.Count > 0), "bought: paid, and " + (clothes ? "worn" : "on the car"), cash - s.money); yield return Picture(shop + "_bought.png", 2560, 1440);
            }
            PSXRacing.Town.TownReturn.Clear();

            // ---- the pad ----
            MenuKit.ScreenSizeOverride = Vector2.zero; PSXRacing.Town.TownReturn.Pending = true; PSXRacing.Town.TownReturn.VenueName = PlaceShops.ClothesName; Open(PlaceShops.ClothesPage, 0); for (int i = 0; i < 20; i++) yield return null;
            var pad = InputSystem.AddDevice<Gamepad>(); string On() { var g = EventSystem.current.currentSelectedGameObject; return g != null ? g.name : "-"; }
            IEnumerator Push(GamepadButton b) { InputSystem.QueueStateEvent(pad, new GamepadState().WithButton(b)); for (int i = 0; i < 3; i++) yield return null; InputSystem.QueueStateEvent(pad, new GamepadState()); for (int i = 0; i < 3; i++) yield return null; }
            var seen = new System.Collections.Generic.List<string>(); foreach (var b in new[] { GamepadButton.DpadDown, GamepadButton.DpadDown, GamepadButton.DpadRight, GamepadButton.DpadRight, GamepadButton.DpadDown, GamepadButton.DpadRight }) { yield return Push(b); seen.Add(On()); }
            Check(seen.FindAll(x => x.StartsWith("Btn_SHOP_")).Distinct().Count() >= 4, "the pad walks along the racks", string.Join(", ", seen)); string thingOn = On(); yield return Push(GamepadButton.South); string bar = On(); Check(thingOn.StartsWith("Btn_SHOP_") && (bar == "Btn_SHOP_BUY" || bar == "Btn_SHOP_COLOR_0"), "A goes down to its bar", thingOn + " to " + bar);
            int paid = s.money, had = s.closet.Count; yield return Push(GamepadButton.South); for (int i = 0; i < 10; i++) yield return null; Check(bar != "Btn_SHOP_BUY" || s.money < paid && s.closet.Count == had + 1, "A again buys it", paid - s.money); yield return Push(GamepadButton.East); for (int i = 0; i < 20; i++) yield return null;
            string left = (string)typeof(LifeHomeScreen).GetField("tab", Any).GetValue(home); Check(Home != home || left != PlaceShops.ClothesPage, "B leaves the shop", left + ", " + SceneManager.GetActiveScene().name); InputSystem.RemoveDevice(pad);
            // ---- a finger ----
            yield return AtHome(); home = Home; s = LifeSimManager.State; PSXRacing.Town.TownReturn.Pending = true; PSXRacing.Town.TownReturn.VenueName = PlaceShops.ClothesName; Open(PlaceShops.ClothesPage, 0); for (int i = 0; i < 30; i++) yield return null;
            var touch = InputSystem.AddDevice<Touchscreen>(); int finger = 40;
            IEnumerator Tap(string name) { var b = FindObjectsByType<Button>(FindObjectsSortMode.None).FirstOrDefault(x => x.isActiveAndEnabled && x.name == name); if (b == null) { Say("no " + name); yield break; } var rt = (RectTransform)b.transform; Vector2 px = rt.TransformPoint(rt.rect.center); finger++; InputSystem.QueueStateEvent(touch, new TouchState { touchId = finger, phase = UnityEngine.InputSystem.TouchPhase.Began, position = px }); for (int i = 0; i < 3; i++) yield return null; InputSystem.QueueStateEvent(touch, new TouchState { touchId = finger, phase = UnityEngine.InputSystem.TouchPhase.Ended, position = px }); for (int i = 0; i < 6; i++) yield return null; }
            paid = s.money; had = s.closet.Count; yield return Tap("Btn_SHOP_bottom_080"); string cargo = string.Join(" | ", FindObjectsByType<Text>(FindObjectsSortMode.None).Where(t => t.isActiveAndEnabled && t.text.Length > 3).Select(t => t.text)); Check(cargo.Contains("CARGO PANTS"), "a finger takes the cargo pants"); yield return Tap("Btn_SHOP_COLOR_2"); yield return Tap("Btn_SHOP_BUY"); for (int i = 0; i < 10; i++) yield return null;
            Check(s.money == paid - PlaceShops.Price(s, "bottom_080") && s.closet.Count == had + 1 && s.closet[had].first == PlaceShops.Colors("bottom_080")[2].hex, "and buys them in the third color", paid - s.money); InputSystem.RemoveDevice(touch); PSXRacing.Town.TownReturn.Clear();
        }

        /// <summary>The whole screen: the race as the game shows it, its grade and all, and every page over it.</summary>
        static IEnumerator Picture(string name, int W, int H)
        {
            if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null) { Say("no graphics, no picture"); yield break; }
            var outp = FindFirstObjectByType<PSXCameraOutput>();
            var eye = outp != null ? outp.GetComponent<Camera>() : null;
            var race = new RenderTexture(W, H, 32, RenderTextureFormat.Default); race.Create();
            Texture shown = null;
            if (eye != null)
            {
                // the game's own frames, a few of them, into a picture of this size (a render on request has no trees: theirs are queued for the frame)
                shown = outp.display.texture;
                var had = eye.targetTexture;
                var eyes = FindObjectsByType<Camera>(FindObjectsSortMode.None).Where(c => had != null && c.targetTexture == had).ToList();
                foreach (var c in eyes) { c.targetTexture = race; c.ResetAspect(); }
                for (int i = 0; i < 5; i++) yield return null;
                yield return Shaders();
                foreach (var c in eyes) if (c != null) { c.targetTexture = had; c.ResetAspect(); }
            }
            var cam = new GameObject("ScreenEye").AddComponent<Camera>();
            cam.transform.position = Vector3.down * 5000f; cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = Color.black; cam.cullingMask = 1 << 5; cam.farClipPlane = 3f; cam.allowHDR = false;
            RenderTexture Draw(System.Collections.Generic.List<Canvas> which)
            {
                var rt = new RenderTexture(W, H, 24, RenderTextureFormat.ARGB32); rt.Create(); cam.targetTexture = rt;
                var was = which.Select(c => (c, c.renderMode, c.worldCamera, c.planeDistance)).ToList();
                foreach (var c in which) { c.renderMode = RenderMode.ScreenSpaceCamera; c.worldCamera = cam; c.planeDistance = 1f; }
                Canvas.ForceUpdateCanvases(); cam.Render();
                foreach (var (c, m, w, d) in was) { c.planeDistance = d; c.worldCamera = w; c.renderMode = m; }
                return rt;
            }
            cam.cullingMask = ~0;
            var all = FindObjectsByType<Canvas>(FindObjectsSortMode.None).Where(c => c.isRootCanvas && c.isActiveAndEnabled && c.renderMode == RenderMode.ScreenSpaceOverlay).OrderBy(c => c.sortingOrder).ToList();
            Say("canvases on: " + string.Join(", ", all.Select(c => c.name + " " + c.sortingOrder)));
            var game = outp != null && outp.display != null ? outp.display.canvas.rootCanvas : null;
            RenderTexture under = race;
            if (game != null)
            {
                all.Remove(game);
                var fit = outp.display.GetComponent<AspectRatioFitter>(); float asp = fit != null ? fit.aspectRatio : 0f; if (fit != null) fit.aspectRatio = W / (float)H;
                outp.display.texture = race; under = Draw(new System.Collections.Generic.List<Canvas> { game }); outp.display.texture = shown; if (fit != null) fit.aspectRatio = asp; game.enabled = false;
            }
            Save(under, name.Replace(".png", "_race.png"));
            var floor = MenuKit.Canvas(null, "RaceUnder", -1000);
            var raw = new GameObject("Race", typeof(RectTransform)).AddComponent<RawImage>(); raw.transform.SetParent(floor.transform, false); raw.texture = under;
            raw.rectTransform.anchorMin = Vector2.zero; raw.rectTransform.anchorMax = Vector2.one; raw.rectTransform.offsetMin = raw.rectTransform.offsetMax = Vector2.zero;
            all.Insert(0, floor);
            Save(Draw(all), name);
            if (game != null) game.enabled = true;
            DestroyImmediate(floor.gameObject); cam.targetTexture = null; DestroyImmediate(cam.gameObject);
        }

        static void Save(RenderTexture rt, string name)
        {
            var was = RenderTexture.active; RenderTexture.active = rt;
            var tex = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false); tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0); tex.Apply(); RenderTexture.active = was;
            File.WriteAllBytes(Path.Combine(ResultsPlayCheck.Out, name), tex.EncodeToPNG()); DestroyImmediate(tex);
        }
    }
}
