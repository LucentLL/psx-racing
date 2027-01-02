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
    /// CREATE YOUR OWN, played on a scratch career: NEW GAME, WHO ARE YOU?, the creator with every group at every screen (nothing on anything else, no
    /// clipped text, the pad reaches every control), how long it takes to open and to change a piece, UNDO, BACK, DONE, the career, OPTIONS, and that the
    /// same person comes back out of the save.
    ///   Unity.exe -batchmode -psx-mute -projectPath &lt;box&gt; -executeMethod PSXRacing.EditorTools.CreatorPageCheck.Run     (no -quit; it ends itself)
    ///   PSX_PERSON_OUT = the folder; PSX_PERSON_SAVES = copies of older careers to load
    /// </summary>
    public static class CreatorPageCheck
    {
        internal static StringBuilder log; internal static int failures; internal static string Out;

        public static void Run()
        {
            if (Environment.GetEnvironmentVariable("PSX_CREATOR_WHEEL") == "1") { DriverShots.Run(); LifeSimSelfTest.RunShops154(); } log = new StringBuilder(); failures = 0; EditionParking.RecoverIfNeeded();
            Out = Environment.GetEnvironmentVariable("PSX_PERSON_OUT"); if (string.IsNullOrEmpty(Out)) Out = Path.Combine(Path.GetDirectoryName(Application.dataPath), "Screenshots", "creator153"); Directory.CreateDirectory(Out);
            LifeSimManager.UseScratchSave("CREATORPAGE"); TitleScreen.Skip = true; NewGameIntro.ForTools = true;
            EditorSceneManager.OpenScene(EditorBuildSettings.scenes[0].path);
            EditorSettings.enterPlayModeOptionsEnabled = true; EditorSettings.enterPlayModeOptions = EnterPlayModeOptions.DisableDomainReload;
            EditorApplication.playModeStateChanged += OnState; EditorApplication.EnterPlaymode();
        }

        static void OnState(PlayModeStateChange s)
        {
            if (s != PlayModeStateChange.EnteredPlayMode) return;
            EditorApplication.playModeStateChanged -= OnState; new GameObject("CreatorPageRunner").AddComponent<CreatorPageRunner>();
        }

        internal static void Line(string s) { log.AppendLine(s); Debug.Log("[creator] " + s); File.WriteAllText(Path.Combine(Out, "creator_page.txt"), log.ToString()); }
        internal static void Say(bool ok, string what, object got = null) { if (!ok) failures++; Line("  " + (ok ? "ok   " : "FAIL ") + what + (got != null ? "  [" + got + "]" : "")); }
    }

    public sealed class CreatorPageRunner : MonoBehaviour
    {
        static void Say(bool ok, string what, object got = null) => CreatorPageCheck.Say(ok, what, got);
        static void Line(string s) => CreatorPageCheck.Line(s);
        static IEnumerator Frames(int n) { for (int i = 0; i < n; i++) yield return null; }
        static readonly (string name, int w, int h)[] Sizes = { ("16x9", 1920, 1080), ("4x3", 1440, 1080), ("phone", 1998, 891) };
        float bornAt; bool over; Camera eye; RenderTexture glass; Gamepad pad; int clipped;

        void Awake() { bornAt = Time.realtimeSinceStartup; DontDestroyOnLoad(gameObject); Application.logMessageReceived += Heard; }
        void OnDestroy() { Application.logMessageReceived -= Heard; }
        void Heard(string what, string where, LogType t)
        {
            if (t == LogType.Error && (what.Contains("CLIP") || what.Contains("OVERLAP") || what.Contains("OFF SCREEN"))) { clipped++; Line("    " + what); }
            else if (t == LogType.Exception || what.StartsWith("People:")) Say(false, what, where.Length > 300 ? where.Substring(0, 300) : where);
        }
        void Update() { if (!over && Time.realtimeSinceStartup - bornAt > 1200f) { Say(false, "finished in time"); Done(); } }

        void Done()
        {
            if (over) return; over = true; TitleScreen.Skip = false; NewGameIntro.ForTools = false; MenuKit.ScreenSizeOverride = Vector2.zero;
            Line(CreatorPageCheck.failures == 0 ? "CREATOR PAGE: ALL GOOD." : CreatorPageCheck.failures + " FAILURE(S)."); LifeSimManager.UseCareerSave(); EditorApplication.Exit(CreatorPageCheck.failures == 0 ? 0 : 1);
        }

        static Selectable Any(Transform under, string obj) { if (under != null) foreach (var b in under.GetComponentsInChildren<Selectable>()) if (b.name == obj || b.name == "Btn_" + obj) return b; return null; }
        static void Hit(Transform under, string obj) { var b = Any(under, obj) as Button; if (b == null) Say(false, "a button " + obj); else b.onClick.Invoke(); }
        static string Cursor() { var g = EventSystem.current != null ? EventSystem.current.currentSelectedGameObject : null; return g == null ? "nothing" : g.name; }
        static Transform Wizard() { var g = GameObject.Find("Wizard"); return g != null ? g.transform : null; }
        static Transform Hall => GameObject.Find("HomeCanvas").transform;
        static PersonCreator Page() => FindFirstObjectByType<PersonCreator>();
        static bool Stands(PersonCreator c) => c.Stage.Who != null && c.Stage.Who.fig.id == Wear.Id && !c.Stage.Dressing && Wear.Dressed;
        static IEnumerator Settle(PersonCreator c) { float t = Time.realtimeSinceStartup; do yield return null; while (!Stands(c) && Time.realtimeSinceStartup - t < 15f); yield return Frames(3); t = Time.realtimeSinceStartup; while (c.Stage.Homing && Time.realtimeSinceStartup - t < 2f) yield return null; if (c.Stage.Homing) Say(false, "he turns to the front within 2 s"); if (!Stands(c)) Say(false, "he stands there within 15 s"); }
        IEnumerator Press(GamepadButton b) { InputSystem.QueueStateEvent(pad, new GamepadState().WithButton(b)); yield return Frames(3); InputSystem.QueueStateEvent(pad, new GamepadState()); yield return Frames(3); }
        static float MB() { GC.Collect(); return (UnityEngine.Profiling.Profiler.GetTotalAllocatedMemoryLong() + UnityEngine.Profiling.Profiler.GetAllocatedMemoryForGraphicsDriver()) / 1048576f; }

        IEnumerator Start()
        {
            PersonLook.On = true; PeopleLife.Look = true; Say(Wear.Ready, "the wardrobe is in the kit"); if (!Wear.Ready) { Done(); yield break; }
            try { pad = InputSystem.AddDevice<Gamepad>(); } catch (Exception e) { Line("no virtual pad: " + e.Message); }
            string parts = Environment.GetEnvironmentVariable("PSX_CREATOR_PARTS") ?? "necks,groups,work"; if (parts.Contains("necks")) yield return Necks(); if (parts.Contains("groups")) for (int i = 0; i < Sizes.Length; i++) { yield return Open(Sizes[i]); if (over) yield break; yield return Groups(Sizes[i]); }
            if (parts.Contains("work")) { yield return Work(); yield return House(); } Done();
        }

        IEnumerator Open((string name, int w, int h) size, bool house = false)
        {
            Line(size.name + " " + size.w + " x " + size.h); MenuKit.ScreenSizeOverride = new Vector2(size.w, size.h); SceneManager.LoadScene(0); yield return Frames(25);
            if (!house) { var root = Wizard(); Say(root != null, "the wizard is up"); if (root == null) { Done(); yield break; } }
            if (glass != null) glass.Release(); glass = new RenderTexture(size.w, size.h, 24, RenderTextureFormat.ARGB32);
            var g = new GameObject("PageEye"); eye = g.AddComponent<Camera>(); eye.enabled = false; eye.orthographic = true; eye.clearFlags = CameraClearFlags.SolidColor; eye.backgroundColor = Color.black; eye.targetTexture = glass;
            foreach (var c in FindObjectsByType<Canvas>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
            {
                if (!c.isRootCanvas || c.renderMode != RenderMode.ScreenSpaceOverlay) continue; c.renderMode = RenderMode.ScreenSpaceCamera; c.worldCamera = eye; c.planeDistance = 10f;
                var cs = c.GetComponent<CanvasScaler>(); if (cs != null) { cs.uiScaleMode = CanvasScaler.ScaleMode.ConstantPixelSize; cs.scaleFactor = size.h / MenuKit.DesignHeight; }
            }
            Canvas.ForceUpdateCanvases(); foreach (var c in FindObjectsByType<Canvas>(FindObjectsInactive.Exclude, FindObjectsSortMode.None)) MenuKit.Resharpen(c); yield return Frames(3);
        }

        void Photo(string name)
        {
            Canvas.ForceUpdateCanvases(); eye.Render(); var had = RenderTexture.active; RenderTexture.active = glass; var t = new Texture2D(glass.width, glass.height, TextureFormat.RGB24, false);
            t.ReadPixels(new Rect(0, 0, glass.width, glass.height), 0, 0); t.Apply(); RenderTexture.active = had; File.WriteAllBytes(Path.Combine(CreatorPageCheck.Out, name + ".png"), t.EncodeToPNG()); Destroy(t); Line("    picture " + name + ".png");
        }

        /// <summary>Every group at one screen, with the most rows it can have.</summary>
        IEnumerator Groups((string name, int w, int h) size)
        {
            var root = Wizard(); Hit(root, "NEXT: PICK A CAR"); yield return Frames(6); var ready = root.Find("Person"); Say(Any(ready, "CREATE YOUR OWN") != null, "WHO ARE YOU? has CREATE YOUR OWN"); clipped = 0; LifeHomePreview.ReportClippedText(eye, "ready/" + size.name, size.w, size.h); Say(clipped == 0, "no clipped text on it", clipped); if (size.name != "phone") Photo("ready_" + size.name);
            float before = MB(); int f = Time.frameCount; yield return Frames(3); f = Time.frameCount; float t0 = Time.realtimeSinceStartup; double most = 0, press; { var w = System.Diagnostics.Stopwatch.StartNew(); Hit(ready, "CREATE YOUR OWN"); press = w.Elapsed.TotalMilliseconds; } var c = Page(); Say(c != null, "the creator is up"); if (c == null) yield break;
            while (!Stands(c) && Time.realtimeSinceStartup - t0 < 15f) { yield return null; most = Math.Max(most, Time.unscaledDeltaTime * 1000.0); } Line("    he stands " + ((Time.realtimeSinceStartup - t0) * 1000f).ToString("F0") + " ms after the press (" + (Time.frameCount - f) + " frames), the press " + press.ToString("F0") + " ms, longest frame " + most.ToString("F0") + " ms"); yield return Frames(4);
            Line("    memory: " + before.ToString("F0") + " MB before, " + MB().ToString("F0") + " MB with the page, his pictures " + Wear.PicturesMB.ToString("F1") + " MB; " + c.Stage.Who.fig.mesh.GetIndexCount(0) / 3 + " triangles");
            var page = c.transform; Hit(page, "Tab 0"); yield return Frames(3); while (c.Look.hat == "") { Hit(page, "ready"); yield return Settle(c); }
            string[] names = { "looks", "face", "hair", "top", "bottom", "shoes", "hat", "extra", "body" };
            for (int g = 0; g < 9; g++)
            {
                Hit(page, "Tab " + g); yield return Frames(2); Say(c.Group == g && (g == 0 || Cursor() == "Tab " + g), "group " + names[g], Cursor());
                // (as many rows as it can have: a beard and glasses on the face, two colors on the piece)
                if (g == 1) { Hit(page, "beard"); yield return Frames(2); if (c.Look.glasses == "") { Hit(page, "Piece " + Wear.Glasses); yield return Frames(2); } }
                int slot = g == 3 ? Wear.Top : g == 4 ? Wear.Bottom : g == 5 ? Wear.Shoes : g == 6 ? Wear.Hat : g == 7 ? Wear.Extra : -1; if (slot >= 0) for (int k = 0; k < 20 && (c.Look.Piece(slot) == "" || !Wear.Find(c.Look.Piece(slot)).two); k++) { Hit(page, "Piece " + slot); yield return null; }
                yield return Settle(c); yield return new WaitForSecondsRealtime(0.7f); clipped = 0; LifeHomePreview.ReportClippedText(eye, names[g] + "/" + size.name, size.w, size.h); Say(clipped == 0, "no clipped text", clipped); Apart(page, size); Reach(page); if (size.name == "16x9" || size.name == "4x3" && g % 2 == 1 || size.name == "phone" && (g == 1 || g == 3)) Photo("creator_" + size.name + "_" + names[g]);
                if (g == 8) { for (int q = 0; q < Wear.Silhouettes.Length && size.name == "16x9"; q++) { Hit(page, "silhouette"); yield return Settle(c); Photo("shape_" + q); }
                    for (int q = 1; q < PersonCreator.Parts.Count; q++) { Hit(page, "part"); yield return Settle(c); clipped = 0; LifeHomePreview.ReportClippedText(eye, "body " + q + "/" + size.name, size.w, size.h); Say(clipped == 0, "body page " + q + ": no clipped text", clipped); Apart(page, size); Reach(page); if (size.name == "16x9" && q != 2 || size.name == "phone" && q == 6) Photo("body_" + q + "_" + size.name); } Hit(page, "part"); yield return Frames(2); }
                if (g == 3) { foreach (var b in page.GetComponentsInChildren<Button>()) if (b.name == "dye2 19") { b.onClick.Invoke(); break; } yield return Frames(3); Say(Any(page, "mix0") != null && Cursor() == "mix0", "MIX opens the three sliders", Cursor()); clipped = 0; LifeHomePreview.ReportClippedText(eye, "mix/" + size.name, size.w, size.h); Say(clipped == 0, "no clipped text", clipped); Apart(page, size); Reach(page); if (size.name == "16x9") Photo("creator_" + size.name + "_mix"); Hit(page, "mixback"); yield return Frames(2); Say(Any(page, "Piece 2") != null, "and THE DYES AGAIN goes back"); }
            }
        }

        /// <summary>Nothing on anything else, nothing off the screen: the stage and every control of the page.</summary>
        void Apart(Transform page, (string name, int w, int h) size)
        {
            Rect On(RectTransform r) { var c = new Vector3[4]; r.GetWorldCorners(c); Vector2 a = RectTransformUtility.WorldToScreenPoint(eye, c[0]), b = RectTransformUtility.WorldToScreenPoint(eye, c[2]); return Rect.MinMaxRect(a.x + 0.6f, a.y + 0.6f, b.x - 0.6f, b.y - 0.6f); }
            Rect Words(Text t) { var r = On(t.rectTransform); float k = eye.pixelHeight / MenuKit.DesignHeight, w = Mathf.Min(r.width, t.preferredWidth * k), h = Mathf.Min(r.height, t.preferredHeight * k); float x = t.alignment == TextAnchor.MiddleCenter ? r.center.x - w * 0.5f : t.alignment == TextAnchor.MiddleRight ? r.xMax - w : r.xMin; float y = t.alignment == TextAnchor.UpperLeft ? r.yMax - h : r.center.y - h * 0.5f; return new Rect(x, y, w, h); }
            var parts = new List<(string, Rect)> { ("the stage", On((RectTransform)page.Find("PersonStage"))) }; foreach (var s in page.GetComponentsInChildren<Selectable>()) parts.Add((s.name, On((RectTransform)s.transform)));
            foreach (var t in page.GetComponentsInChildren<Text>()) if (t.text != "" && t.GetComponentInParent<Selectable>() == null && t.GetComponentInParent<PersonStage>() == null && t.transform.parent.name != "PersonStage") parts.Add(("\"" + t.text + "\"", Words(t)));
            var screen = new Rect(-0.5f, -0.5f, size.w + 1f, size.h + 1f); string bad = ""; int n = 0;
            for (int i = 0; i < parts.Count; i++) { if (!screen.Contains(parts[i].Item2.min) || !screen.Contains(parts[i].Item2.max)) bad += " " + parts[i].Item1 + " off the screen;"; for (int j = i + 1; j < parts.Count; j++, n++) if (parts[i].Item2.Overlaps(parts[j].Item2)) bad += " " + parts[i].Item1 + " on " + parts[j].Item1 + ";"; }
            Say(bad == "", parts.Count + " parts, nothing on anything else", bad == "" ? n + " pairs" : bad.Length > 400 ? bad.Substring(0, 400) : bad);
        }

        /// <summary>Every control of the page can be reached with the pad from where the cursor is.</summary>
        void Reach(Transform page)
        {
            var all = new List<Selectable>(); foreach (var s in page.GetComponentsInChildren<Selectable>()) if (s.interactable && s.navigation.mode != Navigation.Mode.None) all.Add(s); var g = EventSystem.current.currentSelectedGameObject; var from = g != null ? g.GetComponent<Selectable>() : null; if (from == null) { Say(false, "a cursor on the page"); return; }
            var seen = new HashSet<Selectable> { from }; var next = new Queue<Selectable>(); next.Enqueue(from); while (next.Count > 0) { var s = next.Dequeue(); foreach (var q in new[] { s.navigation.selectOnUp, s.navigation.selectOnDown, s.navigation.selectOnLeft, s.navigation.selectOnRight }) if (q != null && q.interactable && seen.Add(q)) next.Enqueue(q); }
            string lost = ""; foreach (var s in all) if (!seen.Contains(s)) lost += " " + s.name; Say(lost == "", "the pad reaches all " + all.Count + " controls", lost);
        }

        /// <summary>Where the head meets the clothes: every face in an open collar, a high one and a T-shirt, from two sides, as large as the page shows a face.</summary>
        IEnumerator Necks()
        {
            yield return Open(Sizes[0]); var root = Wizard(); Hit(root, "NEXT: PICK A CAR"); yield return Frames(6); Hit(root.Find("Person"), "CREATE YOUR OWN"); yield return Frames(2); var c = Page(); yield return Settle(c); var faces = Wear.Rack(Wear.Face); const int Px = 210;
            foreach (var top in new[] { "top_076", "top_005", "top_008", "top_014", "top_015" })
            {
                var sheet = new Texture2D(Px * 9, Px * 4, TextureFormat.RGB24, false);
                for (int i = 0; i < faces.Count; i++)
                {
                    var l = c.Look; l.face = faces[i].id; l.top = top; l.hair = i % 2 == 0 ? "hair_buzz" : "hair_shaved"; l.hat = l.glasses = l.extra = l.beard = ""; l.topColor = l.topSecondary = ""; l.skinColor = i % 3 == 2 ? Wear.Tones[i % Wear.Tones.Length] : ""; l.frame = i % 3; c.Stage.Dress(); yield return Settle(c);
                    for (int k = 0; k < 2; k++)
                    {
                        c.Stage.Head(0.5f, 180f - (k == 0 ? 28f : -65f)); yield return Frames(3); var from = c.Stage.Picture; var had = RenderTexture.active; RenderTexture.active = from; int side = Mathf.Min(from.width, from.height) * 3 / 4; var t = new Texture2D(side, side, TextureFormat.RGB24, false); t.ReadPixels(new Rect((from.width - side) / 2, SystemInfo.graphicsUVStartsAtTop ? from.height / 8 : from.height / 8, side, side), 0, 0); t.Apply(); RenderTexture.active = had;
                        for (int y = 0; y < Px; y++) for (int x = 0; x < Px; x++) sheet.SetPixel(i % 9 * Px + x, (3 - i / 9 - 2 * k) * Px + y, t.GetPixelBilinear((x + 0.5f) / Px, (y + 0.5f) / Px)); Destroy(t);
                    }
                    c.Stage.Head(0f, 180f);
                }
                sheet.Apply(); File.WriteAllBytes(Path.Combine(CreatorPageCheck.Out, "necks_" + top + ".png"), sheet.EncodeToPNG()); Destroy(sheet); Line("    picture necks_" + top + ".png");
            }
        }

        IEnumerator Work()
        {
            yield return Open(Sizes[0]); var root = Wizard(); Hit(root, "NEXT: PICK A CAR"); yield return Frames(6); var ready = root.Find("Person"); Hit(ready, "CREATE YOUR OWN"); yield return Frames(2); var c = Page(); yield return Settle(c); var page = c.transform;
            Line("how long a change takes (this machine, the software renderer: the card is faster)"); double still = 0; for (int i = 0; i < 30; i++) { yield return null; still += Time.unscaledDeltaTime * 1000.0 / 30; } Line("    a frame at rest " + still.ToString("F1") + " ms");
            foreach (var (g, key) in new[] { (1, "Piece 0"), (2, "Piece 1"), (3, "Piece 2"), (4, "Piece 3"), (5, "Piece 4"), (6, "Piece 5") })
            {
                Hit(page, "Tab " + g); yield return Frames(3); var rack = Wear.Rack(g - 1); double most = 0, sum = 0, press = 0, own = 0; int n = Mathf.Min(rack.Count, 12);
                for (int i = 0; i < n; i++) { GC.Collect(); yield return null; int gc = GC.CollectionCount(0); var w = System.Diagnostics.Stopwatch.StartNew(); Hit(page, key); press = Math.Max(press, w.Elapsed.TotalMilliseconds); do { yield return null; if (GC.CollectionCount(0) == gc) most = Math.Max(most, Time.unscaledDeltaTime * 1000.0); gc = GC.CollectionCount(0); } while (!Stands(c)); sum += w.Elapsed.TotalMilliseconds; own = Math.Max(own, Wear.DressMs); }
                Line("    " + key + ": he wears it " + (sum / n).ToString("F0") + " ms after the press; the press " + press.ToString("F1") + " ms, putting him together " + own.ToString("F1") + " ms, longest frame " + most.ToString("F0") + " ms"); Say(most - still < 50, "no frame over 50 ms more than at rest");
            }
            Hit(page, "Tab 8"); yield return Frames(3); var h = Any(page, "height") as Slider; Say(h != null, "the height slider"); { double most = 0; int seen = 0; var had = c.Stage.Who.fig.mesh; for (int i = 0; i < 40; i++) { h.value = Mathf.Lerp(150, 205, i / 39f); yield return null; most = Math.Max(most, Time.unscaledDeltaTime * 1000.0); if (c.Stage.Who.fig.mesh != had) { had = c.Stage.Who.fig.mesh; seen++; } } yield return Settle(c); Line("    height pulled from 150 to 205 cm in 40 frames: " + seen + " bodies seen, longest frame " + most.ToString("F0") + " ms"); Say(seen > 10 && c.Look.height == 205, "he grows while it is pulled", c.Look.height); }
            Say(c.Stage.Who.fig.crown > 2.0f, "205 cm tall", c.Stage.Who.fig.crown.ToString("F2") + " m"); Photo("body_205"); string tall = c.Look.Json; Hit(page, "UNDO"); yield return Settle(c); Say(c.Look.height != 205, "UNDO takes the whole pull back", c.Look.height);
            // the sliders by pad: RIGHT moves it a step, the cursor stays
            { var s = (Slider)Any(page, "weight"); EventSystem.current.SetSelectedGameObject(s.gameObject); int was = c.Look.weight; ExecuteEvents.Execute(s.gameObject, new AxisEventData(EventSystem.current) { moveDir = MoveDirection.Right, selectedObject = s.gameObject }, ExecuteEvents.moveHandler); yield return Frames(3); Say(c.Look.weight == was + 1 && Cursor() == "weight", "RIGHT on a slider is one step", was + " -> " + c.Look.weight + ", " + Cursor()); }
            // (two people as a career of PC153 has them written down: beside the pictures of that build)
            foreach (var (name, row) in new[] { ("man", "\"frame\":0,\"height\":182,\"weight\":6,\"face\":\"face_041\",\"hair\":\"hair_014\",\"top\":\"top_019\",\"bottom\":\"bottom_014\",\"shoes\":\"shoes_019\",\"hat\":\"hat_017\",\"glasses\":\"glasses_014\",\"beard\":\"beard\",\"hairColor\":\"#372824\""), ("woman", "\"frame\":1,\"height\":167,\"weight\":0,\"face\":\"face_012\",\"hair\":\"hair_043\",\"top\":\"top_014\",\"bottom\":\"bottom_001\",\"shoes\":\"shoes_014\",\"hat\":\"\",\"glasses\":\"glasses_014\",\"beard\":\"\",\"hairColor\":\"#3a2524\"") })
            { string had = c.Look.Json; JsonUtility.FromJsonOverwrite(Wear.Read("{\"version\":5," + row + "}").Json, c.Look); foreach (int g in new[] { 1, 3 }) { Hit(page, "Tab " + g); c.Stage.Dress(); yield return Settle(c); yield return new WaitForSecondsRealtime(0.7f); Photo("old_" + name + (g == 1 ? "_near" : "_full")); } JsonUtility.FromJsonOverwrite(had, c.Look); c.Stage.Dress(); yield return Settle(c); }
            Line("shuffle"); string cut = ""; var looks = new HashSet<string>(); for (int i = 0; i < 24; i++) { Hit(page, "SHUFFLE"); yield return Settle(c); looks.Add(c.Look.Json); if (c.Look.Json.Contains("NPC")) cut += " " + c.Look.Json; if (Mathf.Abs(Mathf.DeltaAngle(c.Stage.Yaw, PersonStage.FrontDeg)) > 3f) Say(false, "SHUFFLE shows the front", c.Stage.Yaw); if (i % 3 == 0) Photo("shuffle_" + i / 3); } Say(looks.Count == 24, "24 times somebody else", looks.Count); Say(cut == "", "nothing of the 20-character pack", cut);
            for (int i = 0; i < 5; i++) { Hit(page, "UNDO"); yield return Frames(2); } yield return Settle(c); Say(looks.Contains(c.Look.Json), "UNDO five times: one of them again");
            if (pad != null) { int g = c.Group; yield return Press(GamepadButton.RightShoulder); Say(c.Group == (g + 1) % 9, "RB: the next group", c.Group); yield return Press(GamepadButton.LeftShoulder); Say(c.Group == g, "LB: back", c.Group); yield return Press(GamepadButton.East); yield return Frames(3); Say(Page() == null && ready.gameObject.activeInHierarchy && Cursor() == "Btn_CREATE YOUR OWN", "B: the ready people again, nothing kept", Cursor()); Hit(ready, "CREATE YOUR OWN"); yield return Frames(3); c = Page(); page = c.transform; yield return Settle(c); }
            Line("done"); Hit(page, "SHUFFLE"); yield return Settle(c); string mine = c.Look.Json; Photo("mine"); Hit(page, "DONE"); yield return Frames(5); var ask = root.Find("License"); Say(Page() == null && ask != null, "DONE: the license question"); Say(!LifeSimManager.HasSave, "no career yet");
            Hit(ask, "<  BACK"); yield return Frames(5); c = Page(); Say(c != null && c.Look.Json == mine, "its BACK: my person, as I left him"); if (c != null) { yield return Settle(c); Hit(c.transform, "DONE"); yield return Frames(5); ask = root.Find("License"); }
            Hit(ask, "YES"); yield return Frames(3); Hit(ask, "YES, SKIP IT"); yield return Frames(20); var S = LifeSimManager.State; Say(S.person.Made && S.person.wear == mine && S.person.Figure == Wear.Id && S.person.Chosen, "the career keeps him", S.person.wear); Say(PersonLook.Mine == Wear.Id, "he is the one at the wheel", PersonLook.Mine);
        }

        IEnumerator House()
        {
            Line("the career, saved and read again"); { string his = (Environment.GetEnvironmentVariable("PSX_PERSON_SAVES") ?? "").Split(';')[0]; if (his != "") LifeSimManager.State.cars.Add(JsonUtility.FromJson<LifeState>(File.ReadAllText(his)).cars[0]); }   // (past WHAT ARE YOU DRIVING?)
            string mine = LifeSimManager.State.person.wear; LifeSimManager.Save(); string text = PlayerPrefs.GetString(LifeSimManager.SaveKey); LifeSimManager.Reload(); Say(LifeSimManager.State.saveVersion == LifeSimManager.CodeVersion && LifeSimManager.State.person.wear == mine, "the same person", LifeSimManager.State.saveVersion);
            LifeHomeScreen.PendingTab = "options"; yield return Open(Sizes[0], true); { float t = Time.realtimeSinceStartup; while (!Wear.Dressed && Time.realtimeSinceStartup - t < 10f) yield return null; } yield return Frames(6); Say(Wear.Dressed, "OPTIONS shows his face"); Photo("options_made");
            Hit(Hall, "WHO ARE YOU?"); yield return Frames(4); var c = Page(); Say(c != null && c.Look.Json == mine, "OPTIONS opens the creator with him"); if (c != null) { yield return Settle(c); Hit(c.transform, "Tab 3"); yield return Frames(2); Hit(c.transform, "Piece 2"); yield return Settle(c); string other = c.Look.Json; Photo("options_creator"); MenuKit.ScreenSizeOverride = new Vector2(Sizes[1].w, Sizes[1].h); yield return Frames(90); c = Page(); Say(c != null && c.Look.Json == other, "another window shape: the page is still up with him as he was"); MenuKit.ScreenSizeOverride = new Vector2(Sizes[0].w, Sizes[0].h); yield return Frames(90); c = Page(); if (c != null) { yield return Settle(c); Hit(c.transform, "<  BACK"); yield return Frames(4); Say(LifeSimManager.State.person.wear == mine, "BACK keeps the one he was"); var p = Hall.Find("Person"); Say(p != null, "the ready people"); Hit(p, "CHANGE YOUR OWN"); yield return Frames(4); c = Page(); yield return Settle(c); Hit(c.transform, "Tab 3"); yield return Frames(2); Hit(c.transform, "Piece 2"); yield return Settle(c); other = c.Look.Json; Hit(c.transform, "DONE"); yield return Frames(6); Say(LifeSimManager.State.person.wear == other && Page() == null && Hall.Find("Person") == null, "DONE keeps the new one, the house again", Cursor()); } }
            Line("a look of PC153"); { const string was = "{\"version\":5,\"frame\":1,\"height\":171,\"weight\":5,\"face\":\"face_043\",\"hair\":\"hair_080\",\"top\":\"top_011\",\"bottom\":\"bottom_068\",\"shoes\":\"shoes_015\",\"hat\":\"\",\"glasses\":\"glasses_014\",\"extra\":\"extra_087\",\"beard\":\"\",\"skinColor\":\"#b77c59\",\"hairColor\":\"#422922\",\"topColor\":\"#395646\"}"; var l = Wear.Read(was); int off = 0; for (int k = 0; k < Wear.Dials; k++) off += Mathf.Abs(l.Dial(k));
                Say(l.face == "face_043" && l.hair == "hair_080" && l.top == "top_011" && l.bottom == "bottom_068" && l.shoes == "shoes_015" && l.glasses == "glasses_014" && l.extra == "extra_087" && l.topColor == "#395646" && l.skinColor == "#b77c59" && l.height == 171 && l.weight == 5 && l.frame == 1 && l.figure == 0 && off == 0, "keeps every piece, color and its old body", l.Json); }
            { var all = new List<string>(PlaceShops.Stock); string none = ""; foreach (var id in all) if (Wear.Find(id) == null) none += " " + id; Say(none == "", "the clothing shop's " + all.Count + " pieces are all in the wardrobe", none); string bad = ""; foreach (var id in all) { if (!Wear.Hang(id, true, out var h) || h == null || h.size.y < 0.02f || h.size.y > 1.3f || h.size.x > 0.9f || float.IsNaN(h.size.x)) bad += " " + id + (h != null ? h.size.ToString("F2") : ""); if (h != null) Destroy(h.mesh); } Wear.ShopShut(); Say(bad == "", "each of them hangs on its rail", bad); string counts = ""; for (int w = 0; w < 4; w++) { var st = new LifeState { day = 1 + w * 7 }; var n = new int[8]; foreach (var id in all) if (PlaceShops.Shown(st, id)) n[Closet.SlotOf(id)]++; counts += " " + string.Join("/", n); } Line("    on the rails, four weeks:" + counts); }
            Line("texts that are not ours"); foreach (var bad in new[] { "", "{", "nonsense", "{\"face\":\"face_999\",\"hair\":\"\",\"top\":\"top_NPC01\",\"height\":900,\"weight\":-4000,\"frame\":17,\"skinColor\":\"red\",\"beard\":\"cat\"}" }) { var l = Wear.Read(bad); string s = ""; for (int k = 0; k < 5; k++) if (Wear.Find(l.Piece(k)) == null) s += " slot " + k; Say(l != null && s == "" && l.height >= 150 && l.height <= 205, "read: " + bad, s + " " + l.height); }
            foreach (var f in (Environment.GetEnvironmentVariable("PSX_PERSON_SAVES") ?? "").Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries))
            {
                string old = File.ReadAllText(f); var plain = JsonUtility.FromJson<LifeState>(old); LifeSimManager.UseScratchSave("CREATOROLD"); PlayerPrefs.SetString(LifeSimManager.SaveKey, old); var s = LifeSimManager.HasSave ? LifeSimManager.State : null;
                Say(s != null && s.money == plain.money && s.cars.Count == plain.cars.Count && s.day == plain.day && s.person.wear == "" && !s.person.Made && s.saveVersion == LifeSimManager.CodeVersion, Path.GetFileName(f) + " loads as it was, nobody made", s != null ? "day " + s.day + ", " + s.cars.Count + " cars, figure " + s.person.Figure : "nothing");
            }
        }
    }
}
