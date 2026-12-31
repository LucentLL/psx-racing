using System;
using System.Collections;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using PSXRacing.LifeSim;
using PSXRacing.OnFoot;
using PSXRacing.Town;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// TONY'S CEILING LIGHTS in pictures (ShopLamps; the way in is GO TO WORK): door and counter at night, at dusk and at
    /// noon, each with the row off and on, and the window from the street at night. -executeMethod
    /// PSXRacing.EditorTools.ShopLampShots.Run with -Quit; PSX_LAMP_OUT = the folder; PSX_LAMP_TRY = "0.3,0.6": the night's
    /// two views once more at these strengths. RunWindow: the shop from the street at night (ShopWindow), three views, each
    /// with that row off and on, and what a whole frame costs either way (the card, not the software renderer; PSX_LAMP_COST=0:
    /// pictures only). Both start play mode: no -quit. On a scratch save.
    /// </summary>
    public static class ShopLampShots
    {
        internal const string Town = "Assets/PSXRacing/Scenes/Town.unity";
        internal static readonly (string name, int slot, int hour)[] Sets = { ("night", 5, TimeOfDay.Night), ("dusk", 4, TimeOfDay.Dusk), ("noon", 2, -1) };
        internal static StringBuilder log; internal static int failures; internal static string Out; internal static bool window;

        public static void Run() => Begin(false);
        public static void RunWindow() => Begin(true);

        static void Begin(bool street)
        {
            window = street;
            log = new StringBuilder(); failures = 0;
            Out = Environment.GetEnvironmentVariable("PSX_LAMP_OUT"); if (string.IsNullOrEmpty(Out)) Out = Path.Combine(Path.GetDirectoryName(Application.dataPath), "Screenshots", "shoplamps");
            Directory.CreateDirectory(Out);
            LifeSimManager.UseScratchSave("ShopLampShots"); LifeSimManager.StartNewGame("Lamp Check", 24, LifeRules.DefaultJobIndex);
            var S = LifeSimManager.State; S.money = 9000; S.health = 100f; RaceHandoff.ClearAll(); ShopScreen.On = false; ShopTalk.On = false; PhoneLine.On = false;
            Ready(0);
            EditorSceneManager.OpenScene(Town);
            EditorSettings.enterPlayModeOptionsEnabled = true; EditorSettings.enterPlayModeOptions = EnterPlayModeOptions.DisableDomainReload;
            EditorApplication.playModeStateChanged += OnState; EditorApplication.EnterPlaymode();
        }

        static void OnState(PlayModeStateChange s)
        {
            if (s != PlayModeStateChange.EnteredPlayMode) return;
            EditorApplication.playModeStateChanged -= OnState;
            var go = new GameObject("ShopLampShotsRunner"); UnityEngine.Object.DontDestroyOnLoad(go); go.AddComponent<ShopLampShotsRunner>();
        }

        /// <summary>A clear day whose block has the wanted hour, and the way to work.</summary>
        internal static void Ready(int k)
        {
            var S = LifeSimManager.State; var set = Sets[k]; int day = 100;
            for (int d = 100; d < 460; d++) if (Seasons.WeatherFor(d) == Weather.Clear && (set.hour < 0 || TimeOfDay.ForSlot(set.slot, d) == set.hour)) { day = d; break; }
            S.day = day; S.slotIndex = set.slot; LifeSimManager.Save(); PizzaRun.GoingToWork = true; RaceHandoff.TimeOfDayIndex = TimeOfDay.ForSlot(set.slot, day);
            log.AppendLine(set.name + ": " + LifeRules.LogDate(day) + " " + LifeRules.SlotNames[set.slot] + " " + TimeOfDay.Label(TimeOfDay.ForSlot(set.slot, day)));
        }

        internal static void Say(bool ok, string what, object got = null) { if (!ok) failures++; string l = "  " + (ok ? "ok   " : "FAIL ") + what + (got != null ? "  [" + got + "]" : ""); log.AppendLine(l); Debug.Log("[lamps]" + l); }

        internal static void End()
        {
            log.AppendLine(failures == 0 ? "SHOP LAMPS: ALL GOOD." : failures + " FAILURE(S)."); File.WriteAllText(Path.Combine(Out, "shoplamps.txt"), log.ToString()); Debug.Log(log.ToString()); EditorApplication.Exit(failures == 0 ? 0 : 1);
        }
    }

    public sealed class ShopLampShotsRunner : MonoBehaviour
    {
        static void Say(bool ok, string what, object got = null) => ShopLampShots.Say(ok, what, got);
        static IEnumerator Frames(int n) { for (int i = 0; i < n; i++) yield return null; }
        IEnumerator Until(Func<bool> ok, float seconds) { float end = Time.realtimeSinceStartup + seconds; while (!ok() && Time.realtimeSinceStartup < end) yield return null; yield return Frames(3); }
        float stopAt;
        void Update() { if (stopAt > 0f && Time.realtimeSinceStartup > stopAt) { stopAt = -1f; Say(false, "finished in time"); ShopLampShots.End(); } }

        IEnumerator Start()
        {
            if (ShopLampShots.window) { yield return FromTheStreet(); yield break; }
            stopAt = Time.realtimeSinceStartup + 780f; float bright = ShopLamps.Intensity;
            Say(ShopLamps.On && LabSwitches.Find("tonyslights").Default, "a fresh start with no choice of his: the lights are ON, in the field and in the row", "saved choice " + LabSwitches.SavedChoice("tonyslights"));
            for (int k = 0; k < ShopLampShots.Sets.Length; k++)
            {
                string set = ShopLampShots.Sets[k].name;
                if (k > 0) { ShopLampShots.Ready(k); EditorSceneManager.LoadSceneInPlayMode(ShopLampShots.Town, new LoadSceneParameters(LoadSceneMode.Single)); yield return Frames(2); }
                yield return Until(() => FindFirstObjectByType<TownWorld>() != null && ForecourtMode.OnFoot, 150f); yield return Frames(20);
                var lamps = FindFirstObjectByType<ShopLamps>();
                Say(ForecourtMode.OnFoot && lamps != null && lamps.Panels == 5 && lamps.Lamps == 3, set + ": he stands inside; five panels, three lamps", lamps != null ? lamps.Panels + ", " + lamps.Lamps : "none");
                if (lamps == null || !ForecourtMode.OnFoot) break;
                Vector3 o = GameObject.Find("Pizzeria").transform.position; Vector3 P(float x, float z) => o + new Vector3(x, 0f, z);
                for (int view = 0; view < 2; view++)
                {
                    if (view == 0) Stand(P(2.15f, 8.0f), P(3.05f, 0f)); else Stand(P(3.05f, 3.1f), P(2.95f, 0.9f));
                    string name = set + (view == 0 ? "_door" : "_counter");
                    ShopLamps.On = false; yield return new WaitForSecondsRealtime(1.2f); yield return Shot(name + "_off");
                    ShopLamps.On = true; yield return new WaitForSecondsRealtime(1.2f); yield return Shot(name + "_on");
                    Say(Mathf.Approximately(lamps.Level, set == "noon" ? 0f : 1f), name + ": the lights are " + (set == "noon" ? "out" : "on"), lamps.Level);
                    if (k == 0) foreach (var t in (Environment.GetEnvironmentVariable("PSX_LAMP_TRY") ?? "").Split(','))
                        if (float.TryParse(t, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float v)) { ShopLamps.Intensity = v; yield return new WaitForSecondsRealtime(0.8f); yield return Shot(name + "_try" + t); ShopLamps.Intensity = bright; }
                }
                if (k > 0) continue;
                Stand(P(2.7f, 13.5f), P(2.7f, 0f)); yield return new WaitForSecondsRealtime(1.5f); yield return Shot(set + "_street");
                Say(lamps.Level == 0f, "from the street: out, the lamp table is the cars'", lamps.Level);
            }
            stopAt = -1f; ShopLampShots.End();
        }

        /// <summary>Before the window, across the street, and from far down the road: dark and open, a picture and the cost of each.</summary>
        IEnumerator FromTheStreet()
        {
            stopAt = Time.realtimeSinceStartup + 780f;
            Say(ShopWindow.On == LabSwitches.Find("tonyswindow").Default, "a fresh start with no choice of his: the field is what the row says", (ShopWindow.On ? "ON" : "OFF") + ", saved choice " + LabSwitches.SavedChoice("tonyswindow"));
            ShopWindow.On = true;
            yield return Until(() => FindFirstObjectByType<TownWorld>() != null && ForecourtMode.OnFoot, 150f); yield return Frames(20);
            var lamps = FindFirstObjectByType<ShopLamps>(); var win = FindFirstObjectByType<ShopWindow>();
            Say(ForecourtMode.OnFoot && win != null && win.Open, "night: the shop is open", win != null ? win.Pieces + " pieces, " + win.Copies + " materials, made in " + win.SwitchMs.ToString("F1") + " ms, people " + PSXRacing.People.Person.All.Count : "none");
            if (win == null || !ForecourtMode.OnFoot) { stopAt = -1f; ShopLampShots.End(); yield break; }
            Vector3 o = GameObject.Find("Pizzeria").transform.position; Vector3 P(float x, float z) => o + new Vector3(x, 0f, z);
            var views = new[] { ("near", P(2.7f, 13.5f), P(2.7f, 0f)), ("across", P(-3f, 27f), P(2.2f, 5f)), ("far", P(-62f, 24f), P(2.7f, 9f)), ("inside", P(2.15f, 8.0f), P(3.05f, 0f)) };
            foreach (var (name, at, look) in views)
            {
                Stand(at, look);
                ShopWindow.On = false; yield return new WaitForSecondsRealtime(1.5f); yield return Shot("window_" + name + "_off");
                ShopWindow.On = true; yield return new WaitForSecondsRealtime(1.5f); yield return Shot("window_" + name + "_on");
                Say(win.Open && (lamps.Level > 0f) == (name == "inside"), name + ": open; the three lamps " + (name == "inside" ? "on" : "out"), lamps.Level);
                if (Environment.GetEnvironmentVariable("PSX_LAMP_COST") != "0") yield return Cost(name);
            }
            stopAt = -1f; ShopLampShots.End();
        }

        /// <summary>One whole frame of the game and its picture at 1080 lines, waited for: dark, open, open, dark, six times.</summary>
        static IEnumerator Cost(string name)
        {
            var ms = new[] { new System.Collections.Generic.List<double>(), new System.Collections.Generic.List<double>() }; var calls = new long[2];
            var cam = Camera.main; var rt = new RenderTexture(1920, 1080, 24, RenderTextureFormat.ARGB32); var dot = new Texture2D(1, 1, TextureFormat.RGB24, false);
            using (var pass = Unity.Profiling.ProfilerRecorder.StartNew(Unity.Profiling.ProfilerCategory.Render, "SetPass Calls Count"))
                for (int round = 0; round < 12; round++)
                {
                    int way = (round & 3) == 1 || (round & 3) == 2 ? 1 : 0; ShopWindow.On = way == 1; yield return Frames(8);
                    for (int k = 0; k < 60; k++)
                    {
                        var sw = System.Diagnostics.Stopwatch.StartNew(); yield return null;
                        var was = cam.targetTexture; cam.targetTexture = rt; cam.Render(); var on = RenderTexture.active; RenderTexture.active = rt; dot.ReadPixels(new Rect(0, 0, 1, 1), 0, 0); RenderTexture.active = on; cam.targetTexture = was;
                        ms[way].Add(sw.Elapsed.TotalMilliseconds); calls[way] = pass.LastValue;
                    }
                }
            ShopWindow.On = true; rt.Release(); Destroy(rt); Destroy(dot); foreach (var l in ms) l.Sort();
            double At(int w, double q) => ms[w][(int)((ms[w].Count - 1) * q)];
            ShopLampShots.log.AppendLine("  COST " + name + ", editor, 1920x1080, a whole frame waited for: dark " + At(0, .1).ToString("F2") + " / " + At(0, .5).ToString("F2") + " ms (fast tenth / middle), open " + At(1, .1).ToString("F2") + " / " + At(1, .5).ToString("F2") +
                "; open against dark " + (At(1, .1) - At(0, .1)).ToString("+0.00;-0.00") + " / " + (At(1, .5) - At(0, .5)).ToString("+0.00;-0.00") + " ms; set-pass calls " + calls[0] + " -> " + calls[1]);
        }

        static void Stand(Vector3 at, Vector3 look)
        {
            var w = FindFirstObjectByType<FirstPersonWalk>(FindObjectsInactive.Include); w.enabled = true; var cc = w.GetComponent<CharacterController>(); cc.enabled = false; var to = look - at; to.y = 0f;
            if (Physics.Raycast(at + Vector3.up * 1.2f, Vector3.down, out var hit, 4f, ~(1 << 2), QueryTriggerInteraction.Ignore)) at.y = hit.point.y + 0.08f;
            w.transform.SetPositionAndRotation(at, Quaternion.LookRotation(to, Vector3.up)); w.SnapYawToTransform(); cc.enabled = true;
        }

        static IEnumerator Shot(string name)
        {
            yield return null;
            var cam = Camera.main; var rt = new RenderTexture(1920, 1080, 24, RenderTextureFormat.ARGB32); var was = cam.targetTexture;
            cam.targetTexture = rt; cam.Render(); cam.Render(); cam.targetTexture = was;
            var t = new Texture2D(1920, 1080, TextureFormat.RGB24, false); var act = RenderTexture.active; RenderTexture.active = rt; t.ReadPixels(new Rect(0, 0, 1920, 1080), 0, 0); t.Apply(); RenderTexture.active = act;
            File.WriteAllBytes(Path.Combine(ShopLampShots.Out, name + ".png"), t.EncodeToPNG()); rt.Release(); Destroy(rt); Destroy(t);
        }
    }
}
