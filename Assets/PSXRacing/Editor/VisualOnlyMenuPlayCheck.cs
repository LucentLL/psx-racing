using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.UI;
using PSXRacing;
using PSXRacing.LifeSim;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// PAUSE > OPTIONS > GAMEPLAY > DAMAGE, FOUND AND TURNED IN A CAREER RACE (owner, 2026-12-26: "I still can't enable "visual
    /// only" car damage"). In a debug career, as his: the row is drawn, whole, on the page that opens first; a controller, the
    /// keyboard, the mouse and a finger each turn it, and the drive under way follows at once.
    /// Run through CrashPlayCheck.Run with PSX_VISUAL_ONLY_CHECK=menu. With a graphics device it takes pictures of the screen.
    /// </summary>
    public class VisualOnlyMenuPlayCheckRunner : MonoBehaviour
    {
        static void Check(bool ok, string what, object got = null) => CrashPlayCheck.Check(ok, what, got);
        Gamepad pad; Keyboard keys; Mouse mouse; Touchscreen touch;
        CollisionResponder resp;
        string shots;
        InputSettings.BackgroundBehavior backgroundWas; InputSettings.EditorInputBehaviorInPlayMode behaviourWas;

        static IEnumerator Frames(int n) { for (int i = 0; i < n; i++) yield return null; }
        static string Sel() { var go = EventSystem.current != null ? EventSystem.current.currentSelectedGameObject : null; return go != null ? go.name : "nothing"; }
        static GameObject Find(string name) { foreach (var t in FindObjectsByType<RectTransform>()) if (t.gameObject.activeInHierarchy && t.name == name) return t.gameObject; return null; }

        void Update() => CrashPlayCheck.Unseen();

        IEnumerator Start()
        {
            DontDestroyOnLoad(gameObject);
            shots = Path.Combine(Path.GetDirectoryName(Application.dataPath), "Screenshots", "visualonly");
            Directory.CreateDirectory(shots);
            backgroundWas = InputSystem.settings.backgroundBehavior; behaviourWas = InputSystem.settings.editorInputBehaviorInPlayMode;
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            InputSystem.settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
            yield return Guarded(Body());
            InputSystem.settings.backgroundBehavior = backgroundWas; InputSystem.settings.editorInputBehaviorInPlayMode = behaviourWas;
            Time.timeScale = 1f;
            RaceHandoff.ClearAll();
            CrashPlayCheck.Finish();
            EditorApplication.Exit(CrashPlayCheck.failures == 0 ? 0 : 1);
        }

        IEnumerator Guarded(IEnumerator body)
        {
            while (true)
            {
                object cur = null; bool more;
                try { more = body.MoveNext(); if (more) cur = body.Current; }
                catch (System.Exception e) { more = false; Check(false, "THREW: " + e.GetType().Name + " - " + e.Message); Debug.LogException(e); }
                if (!more) yield break;
                if (cur is IEnumerator nested) yield return Guarded(nested); else yield return cur;
            }
        }

        IEnumerator Press(GamepadButton b)
        {
            InputSystem.QueueStateEvent(pad, new GamepadState().WithButton(b));
            string stood = Sel();
            for (int held = 0; held < 3 && (held == 0 || Sel() == stood); held++) yield return null;
            InputSystem.QueueStateEvent(pad, new GamepadState());
            yield return Frames(4);
        }
        IEnumerator Type(Key k)
        {
            InputSystem.QueueStateEvent(keys, new KeyboardState(k));
            string stood = Sel();
            for (int held = 0; held < 3 && (held == 0 || Sel() == stood); held++) yield return null;
            InputSystem.QueueStateEvent(keys, new KeyboardState());
            yield return Frames(4);
        }

        static Vector2 Mid(GameObject go)
        {
            Canvas.ForceUpdateCanvases();
            var c = new Vector3[4]; ((RectTransform)go.transform).GetWorldCorners(c);
            return (c[0] + c[2]) * 0.5f;
        }
        static bool Whole(GameObject go)
        {
            var c = new Vector3[4]; ((RectTransform)go.transform).GetWorldCorners(c);
            return c[0].x >= -1f && c[0].y >= -1f && c[2].x <= Screen.width + 1f && c[2].y <= Screen.height + 1f;
        }

        IEnumerator Point(bool finger, Vector2 px)
        {
            if (finger) InputSystem.QueueStateEvent(touch, new TouchState { touchId = 5, phase = UnityEngine.InputSystem.TouchPhase.Began, position = px });
            else
            {
                InputSystem.QueueStateEvent(mouse, new MouseState { position = px });
                yield return Frames(2);
                InputSystem.QueueStateEvent(mouse, new MouseState { position = px }.WithButton(MouseButton.Left, true));
            }
            yield return Frames(3);
            if (finger) InputSystem.QueueStateEvent(touch, new TouchState { touchId = 5, phase = UnityEngine.InputSystem.TouchPhase.Ended, position = px });
            else InputSystem.QueueStateEvent(mouse, new MouseState { position = px });
            yield return Frames(6);
        }

        static string Says() { var go = Find("Btn_DAMAGE"); var v = go != null ? go.transform.Find("Value") : null; return v != null ? v.GetComponent<Text>().text : "no row"; }
        /// <summary>The row, the save and the hits of the drive under way all say the same.</summary>
        bool All(string want) => Says() == want && VisualOnly.Drives(resp) == (want == "VISUAL ONLY") && DebugCarOps.DamageOff(LifeSimManager.State) == (want == "OFF");
        string Got() => "row " + Says() + ", hits " + (VisualOnly.Drives(resp) ? "to look at" : "real") + ", cursor " + Sel();

        IEnumerator Body()
        {
            for (int i = 0; i < 25; i++) yield return null;
            var rm = RaceManager.Instance;
            var car = rm != null ? rm.playerCar : null;
            Check(car != null, "there is a player car");
            if (car == null) yield break;
            resp = car.GetComponent<CollisionResponder>();
            float w = 0f;
            while (rm.State != RaceManager.RaceState.Racing && w < 15f) { w += Time.deltaTime; yield return null; }
            var s = LifeSimManager.State;
            if (string.IsNullOrEmpty(s.playerName)) s.playerName = "VISUAL";
            var spec = CarCatalog.Get(RaceHandoff.CarSpecId) ?? CarCatalog.All[0];
            var owned = CarMarket.MakeOwnedCar(s, spec, 80, 40000f, spec.price);
            owned.id = "vo#menu"; owned.faults.Clear();
            if (s.FindCar(owned.id) == null) s.cars.Add(owned);
            s.activeCar = owned.id; RaceHandoff.CarId = owned.id;
            s.damageVisualOnly = false; s.dbgNoDamage = false;
            resp.Damage = null; resp.ResetDamage(); CrashStopGap.Arm(car);
            Check(rm.State == RaceManager.RaceState.Racing && s.debugMode && resp.Damage != null && resp.Damage.Banks, "a career race under way, in a debug career");
            pad = InputSystem.AddDevice<Gamepad>(); keys = InputSystem.AddDevice<Keyboard>(); mouse = InputSystem.AddDevice<Mouse>(); touch = InputSystem.AddDevice<Touchscreen>();
            yield return Frames(5);

            // ---- the controller, all the way from the road ----
            yield return Press(GamepadButton.Start);
            yield return Frames(6);
            Check(PauseMenu.IsOpen && Find("Btn_options") != null, "START: the pause menu", Sel());
            string way = "START";
            for (int i = 0; i < 14 && Sel() != "Btn_options"; i++) { yield return Press(GamepadButton.DpadDown); way += ", down"; }
            Check(Sel() == "Btn_options", "down to OPTIONS", way);
            yield return Press(GamepadButton.South); way += ", A (OPTIONS)";
            yield return Frames(6);
            var panel = FindObjectsByType<SettingsPanel>().FirstOrDefault(p => p.IsOpen);
            Check(panel != null && panel.Tab == SettingsTab.Gameplay, "OPTIONS opens on GAMEPLAY", panel != null ? panel.Tab.ToString() : "shut");
            if (panel == null) yield break;
            var row = Find("Btn_DAMAGE");
            var rows = FindObjectsByType<RectTransform>().Where(t => row != null && t.gameObject.activeInHierarchy && t.parent == row.transform.parent && (t.name.StartsWith("Btn_") || t.name.StartsWith("Slider_")))
                                                     .OrderByDescending(t => t.position.y).Select(t => t.name.Substring(t.name.IndexOf('_') + 1)).ToList();
            Check(row != null && Whole(row) && panel.PageAt == 0, "the row DAMAGE is drawn, whole, on GAMEPLAY's first page",
                  "page 1 of " + panel.PageCount + "; from the top: " + string.Join(", ", rows) + "; screen " + Screen.width + "x" + Screen.height);
            if (row == null) yield break;
            yield return Shoot("options_full");
            for (int i = 0; i < 12 && Sel() != "Btn_DAMAGE"; i++) { yield return Press(GamepadButton.DpadDown); way += ", down"; }
            Check(Sel() == "Btn_DAMAGE" && All("FULL"), "the controller's cursor stands on it", way);
            yield return Press(GamepadButton.South);
            Check(All("VISUAL ONLY"), "A: VISUAL ONLY, for the drive under way too", Got());
            yield return Shoot("options_visual");
            yield return Press(GamepadButton.South);
            Check(All("OFF"), "A again: OFF (a debug career has it)", Got());
            yield return Press(GamepadButton.South);
            Check(All("FULL"), "and FULL", Got());

            // ---- the keyboard ----
            yield return Type(Key.UpArrow);
            string up = Sel();
            yield return Type(Key.DownArrow);
            Check(up != "Btn_DAMAGE" && Sel() == "Btn_DAMAGE", "the arrow keys leave it and come back", up + ", " + Sel());
            yield return Type(Key.Enter);
            Check(All("VISUAL ONLY"), "ENTER: VISUAL ONLY", Got());
            yield return Type(Key.Enter); yield return Type(Key.Enter);
            Check(All("FULL"), "twice more: FULL", Got());

            // ---- the mouse, a finger ----
            yield return Point(false, Mid(Find("Btn_DAMAGE")));
            Check(All("VISUAL ONLY"), "a click: VISUAL ONLY", Got());
            yield return Point(true, Mid(Find("Btn_DAMAGE")));
            Check(All("OFF"), "a tap: the next one", Got());
            yield return Point(true, Mid(Find("Btn_DAMAGE"))); yield return Point(true, Mid(Find("Btn_DAMAGE")));
            Check(All("VISUAL ONLY"), "two more taps: VISUAL ONLY", Got());

            // ---- the bench's own button, his way to it: OPTIONS > SETTINGS > DEBUG BENCH > RULES ----
            yield return Point(true, Mid(Find("Btn_DAMAGE")));
            yield return Point(true, Mid(Find("Btn_DAMAGE")));
            Check(All("FULL"), "(two taps: FULL again)", Got());
            yield return Point(false, Mid(Find("Tab_SETTINGS")));
            var openBench = Find("Btn_DEBUG BENCH");
            Check(openBench != null, "OPTIONS > SETTINGS has DEBUG BENCH");
            if (openBench == null) yield break;
            yield return Point(false, Mid(openBench));
            yield return Frames(4);
            var rules = FindObjectsByType<Text>().FirstOrDefault(t => t.gameObject.activeInHierarchy && t.text.StartsWith("RULES") && t.GetComponentInParent<Button>() != null);
            Check(rules != null, "the bench has RULES");
            if (rules == null) yield break;
            yield return Point(false, Mid(rules.GetComponentInParent<Button>().gameObject));
            string button = "dbg_rule_" + DebugCarOps.RuleDamage;
            string Word() { var go = Find(button); return go != null ? go.GetComponentInChildren<Text>().text : "no button"; }
            string said = Word() + (VisualOnly.Drives(resp) ? " (look)" : " (real)");
            for (int i = 0; i < 4; i++)
            {
                if (i == 3) yield return Point(true, Mid(Find(button))); else yield return Point(false, Mid(Find(button)));
                said += ", " + Word() + (VisualOnly.Drives(resp) ? " (look)" : " (real)");
            }
            Check(said == "VEHICLE DAMAGE:  ON (real), VEHICLE DAMAGE:  VISUAL ONLY (look), VEHICLE DAMAGE:  OFF (real), VEHICLE DAMAGE:  ON (real), VEHICLE DAMAGE:  VISUAL ONLY (look)",
                  "RULES > VEHICLE DAMAGE, pressed four times in the running drive, the last by a finger: the drive under way follows each press", said);
            yield return Shoot("bench_visual");

            // ---- back on the road, and into a barrier at 100 mph ----
            for (int i = 0; i < 5 && PauseMenu.IsOpen; i++) { yield return Press(GamepadButton.East); yield return Frames(4); }
            Check(!PauseMenu.IsOpen && Time.timeScale == 1f && VisualOnly.Drives(resp) && resp.Damage.Failed == DamageRules.FailNone, "B back to the road: the race goes on, VISUAL ONLY");
            var stuck = car.GetComponentInChildren<StuckRecovery>(true); if (stuck != null) stuck.enabled = false;
            var strip = new GameObject("DamageStrip") { layer = car.roadLayer };
            strip.transform.position = new Vector3(0f, 4000f, 0f);
            strip.AddComponent<BoxCollider>().size = new Vector3(3000f, 2f, 3000f);
            var wall = new GameObject("Wall"); wall.transform.position = new Vector3(-600f, 4002.2f, 24f);
            wall.AddComponent<BoxCollider>().size = new Vector3(12f, 2.4f, 1f);
            float power = car.faultAccelMult, pull = car.hitSteerPull;
            car.TeleportTo(new Vector3(-600f, 4001.6f, 0f), Quaternion.identity);
            for (int i = 0; i < 10; i++) yield return new WaitForFixedUpdate();
            car.SetRolling(44.7f);
            for (int i = 0; i < 150; i++) yield return new WaitForFixedUpdate();
            var L = resp.Damage;
            Check(L.incidents.Count > 0 && L.incidents.All(i => i.look && i.injury == CrashFates.None) && L.Failed == DamageRules.FailNone && !rm.PlayerOut && rm.State == RaceManager.RaceState.Racing && InjuryFx.Active == null &&
                  car.faultAccelMult == power && car.hitSteerPull == pull, "a barrier at 100 mph after the bench's button: hits to look at, the race goes on",
                  L.incidents.Count + " hits, hardest " + L.incidents.Select(i => i.dv).DefaultIfEmpty().Max().ToString("0.0") + " m/s, fail " + L.Failed + ", power " + car.faultAccelMult.ToString("0.00"));
            foreach (var d in new InputDevice[] { pad, keys, mouse, touch }) InputSystem.RemoveDevice(d);
        }

        /// <summary>The whole screen as he sees it (CarOutPlayCheck's way).</summary>
        IEnumerator Shoot(string name)
        {
            if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null) yield break;
            yield return null;
            var cam = Camera.main; if (cam == null) yield break;
            const int W = 1920, H = 1080;
            var rt = new RenderTexture(W, H, 24); var was = cam.targetTexture;
            var moved = new List<(Canvas c, RenderMode m, Camera w, float d)>();
            cam.targetTexture = rt;
            foreach (var c in FindObjectsByType<Canvas>(FindObjectsInactive.Exclude).Where(c => c.isRootCanvas && c.isActiveAndEnabled && c.renderMode == RenderMode.ScreenSpaceOverlay))
            { moved.Add((c, c.renderMode, c.worldCamera, c.planeDistance)); c.renderMode = RenderMode.ScreenSpaceCamera; c.worldCamera = cam; c.planeDistance = cam.nearClipPlane + 0.05f; }
            Canvas.ForceUpdateCanvases();
            cam.Render();
            var prev = RenderTexture.active; RenderTexture.active = rt;
            var tex = new Texture2D(W, H, TextureFormat.RGB24, false); tex.ReadPixels(new Rect(0, 0, W, H), 0, 0); tex.Apply();
            RenderTexture.active = prev; cam.targetTexture = was;
            foreach (var (c, m, wc, d) in moved) { c.renderMode = m; c.worldCamera = wc; c.planeDistance = d; }
            File.WriteAllBytes(Path.Combine(shots, name + ".png"), tex.EncodeToPNG());
            CrashPlayCheck.Note("picture " + name);
            Destroy(tex); rt.Release(); Destroy(rt);
        }
    }

    // Named as the file, so the file's MonoScript binds this class and the runner above has none (as DamagePlayCheck).
    public static class VisualOnlyMenuPlayCheck { }
}
