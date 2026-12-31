using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text;
using PSXRacing.LifeSim;
using PSXRacing.People;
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
    /// NEW GAME's WHO ARE YOU?, played on a scratch career: the name, the page (every figure once, by pad, keys and buttons), back and forth, the license
    /// question, the car pick; what the career then holds, that nothing of the stage is left, and that a career from before the field loads. Pictures at
    /// 16:9, 4:3 and a phone's shape, and a sheet of all figures as the stage draws them.
    ///   Unity.exe -batchmode -psx-mute -projectPath &lt;box&gt; -executeMethod PSXRacing.EditorTools.PersonPageCheck.Run     (no -quit; it ends itself)
    ///   PSX_PERSON_OUT = the folder; PSX_PEOPLELOOK=0: the figures as painted; PSX_PERSON_SAVES = copies of older careers to load
    /// </summary>
    public static class PersonPageCheck
    {
        internal static StringBuilder log; internal static int failures; internal static string Out;

        public static void Run()
        {
            log = new StringBuilder(); failures = 0; EditionParking.RecoverIfNeeded();
            Out = Environment.GetEnvironmentVariable("PSX_PERSON_OUT"); if (string.IsNullOrEmpty(Out)) Out = Path.Combine(Path.GetDirectoryName(Application.dataPath), "Screenshots", "person151"); Directory.CreateDirectory(Out);
            LifeSimManager.UseScratchSave("PERSONPAGE"); TitleScreen.Skip = true; NewGameIntro.ForTools = true;   // (black behind the wizard, as he has it)
            EditorSceneManager.OpenScene(EditorBuildSettings.scenes[0].path);
            EditorSettings.enterPlayModeOptionsEnabled = true; EditorSettings.enterPlayModeOptions = EnterPlayModeOptions.DisableDomainReload;
            EditorApplication.playModeStateChanged += OnState; EditorApplication.EnterPlaymode();
        }

        static void OnState(PlayModeStateChange s)
        {
            if (s != PlayModeStateChange.EnteredPlayMode) return;
            EditorApplication.playModeStateChanged -= OnState; new GameObject("PersonPageRunner").AddComponent<PersonPageRunner>();
        }

        internal static void Line(string s) { log.AppendLine(s); Debug.Log("[person page] " + s); }
        internal static void Say(bool ok, string what, object got = null) { if (!ok) failures++; Line("  " + (ok ? "ok   " : "FAIL ") + what + (got != null ? "  [" + got + "]" : "")); }
    }

    public sealed class PersonPageRunner : MonoBehaviour
    {
        static void Say(bool ok, string what, object got = null) => PersonPageCheck.Say(ok, what, got);
        static void Line(string s) => PersonPageCheck.Line(s);
        static IEnumerator Frames(int n) { for (int i = 0; i < n; i++) yield return null; }
        static readonly (string name, int w, int h)[] Sizes = { ("16x9", 1920, 1080), ("4x3", 1440, 1080), ("phone", 1998, 891) };
        float bornAt; bool over; Camera eye; RenderTexture glass; Gamepad pad; int clipped;

        void Awake() { bornAt = Time.realtimeSinceStartup; DontDestroyOnLoad(gameObject); Application.logMessageReceived += Heard; }
        void OnDestroy() { Application.logMessageReceived -= Heard; }
        void Heard(string what, string where, LogType t) { if (t == LogType.Error && (what.Contains("CLIP") || what.Contains("OVERLAP") || what.Contains("OFF SCREEN"))) { clipped++; PersonPageCheck.log.AppendLine("    " + what); } }
        void Update() { if (!over && Time.realtimeSinceStartup - bornAt > 900f) { Say(false, "finished in time"); Done(); } }

        void Done()
        {
            if (over) return; over = true; TitleScreen.Skip = false; NewGameIntro.ForTools = false; PersonLook.On = false; MenuKit.ScreenSizeOverride = Vector2.zero;
            Line(PersonPageCheck.failures == 0 ? "PERSON PAGE: ALL GOOD." : PersonPageCheck.failures + " FAILURE(S)."); File.WriteAllText(Path.Combine(PersonPageCheck.Out, "person_page.txt"), PersonPageCheck.log.ToString());
            LifeSimManager.UseCareerSave(); EditorApplication.Exit(PersonPageCheck.failures == 0 ? 0 : 1);
        }

        static Button Named(Transform under, string obj) { if (under != null) foreach (var b in under.GetComponentsInChildren<Button>()) if (b.name == "Btn_" + obj) return b; return null; }
        static string Cursor() { var g = EventSystem.current != null ? EventSystem.current.currentSelectedGameObject : null; return g == null ? "nothing" : g.name; }
        static Transform Wizard() { var g = GameObject.Find("Wizard"); return g != null ? g.transform : null; }
        static int Loaded() { int n = 0; foreach (var m in Resources.FindObjectsOfTypeAll<Mesh>()) if (m != null && m.name.StartsWith("Person ")) n++; return n; }

        IEnumerator Press(GamepadButton b) { InputSystem.QueueStateEvent(pad, new GamepadState().WithButton(b)); yield return Frames(3); InputSystem.QueueStateEvent(pad, new GamepadState()); yield return Frames(3); }

        IEnumerator Start()
        {
            PersonLook.On = true; PeopleLife.Look = Environment.GetEnvironmentVariable("PSX_PEOPLELOOK") != "0"; Say(PeopleKit.Ready, "the kit is staged"); if (!PeopleKit.Ready) { Done(); yield break; }
            try { pad = InputSystem.AddDevice<Gamepad>(); } catch (Exception e) { Line("no virtual pad: " + e.Message); }
            for (int i = 0; i < Sizes.Length; i++) { yield return Open(Sizes[i]); if (over) yield break; yield return Look(Sizes[i], i == 0); }
            yield return Walk(); Old(); Done();
        }

        /// <summary>The home scene again, laid out for this screen: no career, so the wizard is up.</summary>
        IEnumerator Open((string name, int w, int h) size)
        {
            Line(size.name + " " + size.w + " x " + size.h); MenuKit.ScreenSizeOverride = new Vector2(size.w, size.h); SceneManager.LoadScene(0); yield return Frames(25);
            var root = Wizard(); Say(root != null, "the wizard is up"); if (root == null) { Done(); yield break; }
            if (glass != null) glass.Release(); glass = new RenderTexture(size.w, size.h, 24, RenderTextureFormat.ARGB32);
            var g = new GameObject("PageEye"); eye = g.AddComponent<Camera>(); eye.enabled = false; eye.orthographic = true; eye.clearFlags = CameraClearFlags.SolidColor; eye.backgroundColor = Color.black; eye.targetTexture = glass;
            foreach (var c in FindObjectsByType<Canvas>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
            {
                if (!c.isRootCanvas || c.renderMode != RenderMode.ScreenSpaceOverlay) continue;
                c.renderMode = RenderMode.ScreenSpaceCamera; c.worldCamera = eye; c.planeDistance = 10f;
                var cs = c.GetComponent<CanvasScaler>(); if (cs != null) { cs.uiScaleMode = CanvasScaler.ScaleMode.ConstantPixelSize; cs.scaleFactor = size.h / MenuKit.DesignHeight; }
            }
            Canvas.ForceUpdateCanvases(); foreach (var c in FindObjectsByType<Canvas>(FindObjectsInactive.Exclude, FindObjectsSortMode.None)) MenuKit.Resharpen(c); yield return Frames(3);
        }

        void Photo(string name)
        {
            Canvas.ForceUpdateCanvases(); eye.Render(); var had = RenderTexture.active; RenderTexture.active = glass; var t = new Texture2D(glass.width, glass.height, TextureFormat.RGB24, false);
            t.ReadPixels(new Rect(0, 0, glass.width, glass.height), 0, 0); t.Apply(); RenderTexture.active = had; File.WriteAllBytes(Path.Combine(PersonPageCheck.Out, name + ".png"), t.EncodeToPNG()); Destroy(t); Line("    picture " + name + ".png");
        }

        /// <summary>The page at one screen: what is on it, that nothing lies on anything else or off the screen, and its picture.</summary>
        IEnumerator Look((string name, int w, int h) size, bool all)
        {
            var root = Wizard(); if (all) Photo("name_" + size.name); var next = Named(root, "NEXT: PICK A CAR"); Say(next != null, "NEXT on the name page"); if (next == null) yield break;
            Say(next.GetComponentInChildren<Text>().text == "NEXT", "its caption promises no car yet", next.GetComponentInChildren<Text>().text); next.onClick.Invoke(); yield return Frames(6);
            var page = root.Find("Person"); Say(page != null && page.gameObject.activeInHierarchy, "WHO ARE YOU? is up"); if (page == null) yield break;
            var stage = page.GetComponentInChildren<PersonStage>(); Say(stage != null && stage.Who != null && stage.Who.fig.id == PersonLook.Default, "somebody stands there from the start", stage != null && stage.Who != null ? stage.Who.fig.id : 0);
            Say(Cursor() == "Btn_NEXT", "the cursor is on NEXT", Cursor()); Say(root.Find("License") == null && !LifeSimManager.HasSave, "no question yet, no career yet");
            clipped = 0; LifeHomePreview.ReportClippedText(eye, "person/" + size.name, size.w, size.h); Say(clipped == 0, "no clipped text", clipped); Apart(page, size);
            Say(stage.Picture != null && stage.Picture.height > size.h * 0.6f, "the stage is drawn at its size on the screen", stage.Picture != null ? stage.Picture.width + " x " + stage.Picture.height : "none"); Photo("person_" + size.name);
        }

        void Apart(Transform page, (string name, int w, int h) size)
        {
            Rect On(RectTransform r) { var c = new Vector3[4]; r.GetWorldCorners(c); Vector2 a = RectTransformUtility.WorldToScreenPoint(eye, c[0]), b = RectTransformUtility.WorldToScreenPoint(eye, c[2]); return Rect.MinMaxRect(a.x, a.y, b.x, b.y); }
            Rect Words(Text t) { var r = On(t.rectTransform); float k = eye.pixelHeight / MenuKit.DesignHeight, w = t.preferredWidth * k, h = t.preferredHeight * k; float x = t.alignment == TextAnchor.MiddleCenter ? r.center.x - w * 0.5f : r.xMin; return new Rect(x, r.center.y - h * 0.5f, w, h); }
            var parts = new List<(string, Rect)>(); foreach (Transform c in page) { if (c.name == "PersonStage" || c.name == "Heads" || c.GetComponent<Button>() != null) parts.Add((c.name, On((RectTransform)c))); else { var t = c.GetComponent<Text>(); if (t != null) parts.Add(("\"" + t.text + "\"", Words(t))); } }
            var screen = new Rect(-0.5f, -0.5f, size.w + 1f, size.h + 1f); string bad = ""; int n = 0;
            for (int i = 0; i < parts.Count; i++)
            {
                if (!screen.Contains(parts[i].Item2.min) || !screen.Contains(parts[i].Item2.max)) bad += " " + parts[i].Item1 + " off the screen;";
                for (int j = i + 1; j < parts.Count; j++, n++) if (parts[i].Item2.Overlaps(parts[j].Item2)) bad += " " + parts[i].Item1 + " on " + parts[j].Item1 + ";";
            }
            Say(bad == "", parts.Count + " parts, nothing on anything else", bad == "" ? n + " pairs" : bad);
        }

        /// <summary>Every figure once, every way to step, back and forth, then the career.</summary>
        IEnumerator Walk()
        {
            yield return Open(Sizes[0]); var root = Wizard(); Named(root, "NEXT: PICK A CAR").onClick.Invoke(); yield return Frames(4);
            var page = root.Find("Person"); var stage = page.GetComponentInChildren<PersonStage>(); var next = Named(page, "NEXT"); var list = PeopleCast.Select; int at = Array.IndexOf(list, PersonLook.Default);
            Line("every figure"); const int CellW = 200, CellH = 300, Across = 9; var sheet = new Texture2D(CellW * Across, CellH * ((list.Length + Across - 1) / Across), TextureFormat.RGB24, false); double worst = 0, sum = 0; string cut = "", dark = "";
            for (int i = 0; i < list.Length; i++)
            {
                var watch = System.Diagnostics.Stopwatch.StartNew(); Named(page, ">").onClick.Invoke(); double ms = watch.Elapsed.TotalMilliseconds; worst = Math.Max(worst, ms); sum += ms; at = (at + 1) % list.Length; yield return Frames(3);
                if (stage.Who == null || stage.Who.fig.id != list[at]) { Say(false, "figure " + list[at] + " stands there", stage.Who != null ? stage.Who.fig.id : 0); continue; }
                var px = Copy(stage.Picture, out int w, out int h); float top = 0f, sides = 0f, mid = 0f; for (int x = 0; x < w; x++) top = Mathf.Max(top, px[(h - 3) * w + x].maxColorComponent); for (int y = h / 6; y < h; y++) sides = Mathf.Max(sides, Mathf.Max(px[y * w + 2].maxColorComponent, px[y * w + w - 3].maxColorComponent));
                for (int y = h / 3; y < h * 2 / 3; y++) for (int x = w * 45 / 100; x < w * 55 / 100; x++) mid += px[y * w + x].maxColorComponent; mid /= (h * 2 / 3 - h / 3) * (w * 55 / 100 - w * 45 / 100);
                if (top > 0.25f || sides > 0.25f) cut += " " + list[at]; if (mid < 0.06f) dark += " " + list[at] + " (" + mid.ToString("F2") + ")";
                int cx = at % Across * CellW, cy = sheet.height - (at / Across + 1) * CellH; for (int y = 0; y < CellH; y++) for (int x = 0; x < CellW; x++) { float k = (float)h / CellH; int sx = Mathf.Clamp(Mathf.RoundToInt(w * 0.5f + (x - CellW * 0.5f) * k), 0, w - 1), sy = Mathf.Clamp(Mathf.RoundToInt(y * k), 0, h - 1); sheet.SetPixel(cx + x, cy + y, px[sy * w + sx]); }
            }
            sheet.Apply(); File.WriteAllBytes(Path.Combine(PersonPageCheck.Out, "all_figures.png"), sheet.EncodeToPNG()); Destroy(sheet);
            Say(cut == "", "nobody is cut by the stage's edge", cut); Say(dark == "", "nobody is lost in the dark", dark); Line("    a step takes " + (sum / list.Length).ToString("F1") + " ms, at worst " + worst.ToString("F1") + " ms"); Say(Loaded() <= 4, "one figure is loaded at a time (meshes)", Loaded());

            // the paint of the pack beside ours, in the same light: hair, beards and dark cloth keep their depth
            {
                const int Px = 460; var ids = new[] { 1, 10, 2, 47, 65, 75, 14, 16 }; bool look = PeopleLife.Look; var pair = new Texture2D(Px * 4, Px * ids.Length, TextureFormat.RGB24, false);
                for (int i = 0; i < ids.Length; i++) for (int k = 0; k < 4; k++)
                { PeopleLife.Look = k % 2 == 1; stage.Show(ids[i]); stage.Head(0.46f, k < 2 ? FrontOf(28f) : FrontOf(75f)); yield return Frames(3); var px = Copy(stage.Picture, out int w, out int h); for (int y = 0; y < Px; y++) for (int x = 0; x < Px; x++) { float g = (float)h / Px; pair.SetPixel(k * Px + x, pair.height - (i + 1) * Px + y, px[Mathf.Clamp((int)(y * g), 0, h - 1) * w + Mathf.Clamp((int)(w * 0.5f + (x - Px * 0.5f) * g), 0, w - 1)]); } }
                pair.Apply(); File.WriteAllBytes(Path.Combine(PersonPageCheck.Out, "heads_pack_and_ours.png"), pair.EncodeToPNG()); Destroy(pair); PeopleLife.Look = look; stage.Head(0f, PersonStage.FrontDeg); stage.Show(list[at]); yield return Frames(3);
            }

            Line("the ways to step"); int Now() => stage.Who != null ? stage.Who.fig.id : 0; int Near(int d) => list[((Array.IndexOf(list, Now()) + d) % list.Length + list.Length) % list.Length];
            foreach (var (dir, d) in new[] { (MoveDirection.Right, 1), (MoveDirection.Left, -1), (MoveDirection.Left, -1) })
            { int want = Near(d); EventSystem.current.SetSelectedGameObject(next.gameObject); ExecuteEvents.Execute(next.gameObject, new AxisEventData(EventSystem.current) { moveDir = dir, selectedObject = next.gameObject }, ExecuteEvents.moveHandler); yield return Frames(3); Say(Now() == want && Cursor() == "Btn_NEXT", dir + " on NEXT steps and the cursor stays", Now()); }
            Say(next.navigation.selectOnDown != null && next.navigation.selectOnDown.name == "Btn_<  BACK", "DOWN from NEXT is BACK"); Say(Named(page, "<  BACK").navigation.selectOnUp == next, "UP from BACK is NEXT");
            var line = page.Find("Heads"); Say(line != null && line.childCount == 7, "three heads on either side of his"); if (line != null) { int want = Near(2); line.GetChild(5).GetComponent<Button>().onClick.Invoke(); yield return Frames(3); Say(Now() == want, "a head goes there", Now()); Photo("person_16x9_two_on"); }
            if (pad != null)
            {
                foreach (var (b, d) in new[] { (GamepadButton.RightShoulder, 1), (GamepadButton.LeftShoulder, -1), (GamepadButton.DpadRight, 1) }) { int want = Near(d); yield return Press(b); Say(Now() == want, b + " steps once", Now()); }
                float was = stage.Yaw; InputSystem.QueueStateEvent(pad, new GamepadState { rightStick = new Vector2(1f, 0f) }); yield return Frames(20); InputSystem.QueueStateEvent(pad, new GamepadState()); yield return Frames(2); Say(Mathf.Abs(stage.Yaw - was) > 5f, "the right stick turns him", (stage.Yaw - was).ToString("F0") + " deg");
            }
            { float was = stage.Yaw; var e = new PointerEventData(EventSystem.current) { delta = new Vector2(120f, 0f) }; stage.OnBeginDrag(e); stage.OnDrag(e); stage.OnEndDrag(e); yield return Frames(4); Say(Mathf.Abs(stage.Yaw - was) > 8f, "a drag turns him", (stage.Yaw - was).ToString("F0") + " deg"); Photo("person_16x9_turned"); }

            Line("back and forth"); int mine = Now(); Named(page, "<  BACK").onClick.Invoke(); yield return Frames(4); Say(root.Find("Person") == null && GameObject.Find("PersonStageRig") == null && Loaded() == 0, "BACK: the name page, nothing of the stage left", Loaded()); Say(Cursor() == "Btn_NEXT: PICK A CAR", "the cursor is on its NEXT", Cursor());
            Named(root, "NEXT: PICK A CAR").onClick.Invoke(); yield return Frames(4); page = root.Find("Person"); stage = page.GetComponentInChildren<PersonStage>(); Say(Now() == mine, "he is still there", Now());
            if (pad != null) { yield return Press(GamepadButton.East); Say(root.Find("Person") == null, "B goes back too"); Named(root, "NEXT: PICK A CAR").onClick.Invoke(); yield return Frames(4); page = root.Find("Person"); stage = page.GetComponentInChildren<PersonStage>(); }
            Named(page, "NEXT").onClick.Invoke(); yield return Frames(4); var ask = root.Find("License"); Say(ask != null && !page.gameObject.activeSelf, "the license question, the page away"); Photo("license_16x9");
            Named(ask, "<  BACK").onClick.Invoke(); yield return Frames(4); Say(root.Find("License") == null && page.gameObject.activeInHierarchy && Now() == mine && Cursor() == "Btn_NEXT", "its BACK: the same person, the cursor on NEXT", Cursor()); Say(!LifeSimManager.HasSave, "still no career");
            Named(page, "NEXT").onClick.Invoke(); yield return Frames(4); ask = root.Find("License"); Named(ask, "YES").onClick.Invoke(); yield return Frames(3); Named(ask, "YES, SKIP IT").onClick.Invoke(); yield return Frames(20);
            var S = LifeSimManager.State; Say(S != null && S.person != null && S.person.Chosen && S.person.Figure == mine && S.person.shoes == PersonLook.KeyOf(mine), "the career keeps him, part by part", S != null ? JsonUtility.ToJson(S.person) : "none");
            Say(PersonLook.Mine == mine && PeopleCast.Job(PeopleCast.Clerk) != mine && !PeopleCast.Shuffled(PeopleCast.Meet, 5).Contains(mine), "nobody else at the places looks like him"); Say(GameObject.Find("CarPick") != null, "WHAT ARE YOU DRIVING? is up"); Say(GameObject.Find("PersonStageRig") == null && Loaded() == 0, "nothing of the stage is left", Loaded()); Photo("carpick_16x9");
        }

        static float FrontOf(float aside) => 180f - aside;
        static Color[] Copy(RenderTexture from, out int w, out int h)
        {
            var had = RenderTexture.active; RenderTexture.active = from; var t = new Texture2D(from.width, from.height, TextureFormat.RGB24, false); t.ReadPixels(new Rect(0, 0, from.width, from.height), 0, 0); t.Apply(); RenderTexture.active = had; w = from.width; h = from.height; var px = t.GetPixels(); Destroy(t); return px;
        }

        /// <summary>A career from before the field: the same text without it.</summary>
        static void Old()
        {
            Line("careers"); string now = JsonUtility.ToJson(LifeSimManager.State), key = PersonLook.KeyOf(LifeSimManager.State.person.Figure); int a = now.IndexOf("\"person\":{", StringComparison.Ordinal), b = a < 0 ? -1 : now.IndexOf('}', a); Say(a > 0 && b > a, "the record is one block of the save", a); if (a < 0) return;
            string before = now.Remove(a, b - a + 2); var s = JsonUtility.FromJson<LifeState>(before); Say(s != null && s.person != null && !s.person.Chosen && s.person.Figure == PersonLook.Default && s.playerName == LifeSimManager.State.playerName, "one without it loads, unasked, with the default figure", s != null && s.person != null ? s.person.Figure : 0);
            // copies of real careers from before the field (PSX_PERSON_SAVES = files, split by ;), through the game's own way in
            foreach (var file in (Environment.GetEnvironmentVariable("PSX_PERSON_SAVES") ?? "").Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries))
            {
                string text = File.ReadAllText(file); var plain = JsonUtility.FromJson<LifeState>(text); LifeSimManager.UseScratchSave("PERSONOLD"); PlayerPrefs.SetString(LifeSimManager.SaveKey, text);
                var g = LifeSimManager.HasSave ? LifeSimManager.State : null; Say(g != null && g.playerName == plain.playerName && g.money == plain.money && g.cars.Count == plain.cars.Count && g.day == plain.day && !g.person.Chosen && g.person.Figure == PersonLook.Default,
                    Path.GetFileName(file) + " loads as it was, unasked, with the default figure", g != null ? "day " + g.day + ", " + g.cars.Count + " cars" : "nothing");
                if (g == null) continue; LifeSimManager.Save(); var again = JsonUtility.FromJson<LifeState>(PlayerPrefs.GetString(LifeSimManager.SaveKey)); Say(again.money == plain.money && again.cars.Count == plain.cars.Count && !again.person.Chosen, "    and saved again it is the same career");
            }
            var odd = JsonUtility.FromJson<LifeState>(now.Replace(key, "c1-jacket-7")); Say(odd != null && odd.person.Figure == PersonLook.Default, "a key of a later build is the default figure", odd != null ? odd.person.body : "none");
        }
    }
}
