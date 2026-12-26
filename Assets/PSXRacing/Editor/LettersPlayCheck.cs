using System.Collections;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using PSXRacing.LifeSim;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// THE LETTERS' SHEET IN A RACE (2026-12-26): how often it is laid out anew while he drives, and what the glass and the result
    /// look like. PSX_LETTERS=0: the small sheet, as before; else the large one. Pictures and lines into PSX_PERFOUT.
    /// </summary>
    public static class LettersPlayCheck
    {
        public static void Run()
        {
            int index = -1;
            for (int i = 0; i < TrackCatalog.Count; i++) if (TrackCatalog.At(i).id == "EmeraldIsle") index = i;
            EditorSceneManager.OpenScene(EditorBuildSettings.scenes[TrackCatalog.SceneIndex(index)].path);
            RaceHandoff.ClearAll();
            RaceHandoff.FromLifeSim = true;
            RaceHandoff.TrackIndex = index;
            var cars = CarCatalog.All;
            RaceHandoff.CarSpecId = cars[0].id;
            RaceHandoff.OpponentSpecIds = cars[1].id + ";" + cars[2].id;
            RaceHandoff.OpponentSkills = "1.0;0.95";
            EditorSettings.enterPlayModeOptionsEnabled = true;
            EditorSettings.enterPlayModeOptions = EnterPlayModeOptions.DisableDomainReload;
            EditorApplication.playModeStateChanged += OnState;
            EditorApplication.EnterPlaymode();
        }

        static void OnState(PlayModeStateChange s)
        {
            if (s != PlayModeStateChange.EnteredPlayMode) return;
            EditorApplication.playModeStateChanged -= OnState;
            new GameObject("LettersPlayCheck").AddComponent<LettersPlayCheckRunner>();
        }
    }

    public class LettersPlayCheckRunner : MonoBehaviour
    {
        static string Tag => System.Environment.GetEnvironmentVariable("PSX_LETTERS") == "0" ? "small" : "large";
        static bool Big => System.Environment.GetEnvironmentVariable("PSX_LETTERS_BIG") == "1";
        static void Say(string s) => Debug.Log("[letters] " + Tag + ": " + s);
        int from;
        void Part(string what)
        {
            var sheet = MenuKit.Font.material.mainTexture;
            Say(what + ": laid out anew " + (MenuKit.LettersAnew - from) + " times, sheet " + sheet.width + "x" + sheet.height + ", " + Time.realtimeSinceStartup.ToString("0") + " s");
            from = MenuKit.LettersAnew;
        }

        IEnumerator Start()
        {
            DontDestroyOnLoad(gameObject);
            yield return null;
            yield return new WaitForFixedUpdate();
            var rm = RaceManager.Instance;
            var car = rm != null ? rm.playerCar : null;
            var path = rm != null ? rm.path : null;
            if (car == null || path == null || path.finishIndex <= 0) { Say("FAIL no race here"); EditorApplication.Exit(1); yield break; }
            Part("loading");
            // (a hidden editor's window is small, and so are its letters: the glass stands on a camera of his window's size from here on)
            Glass();
            yield return null; yield return null;
            Part("the glass at " + W + "x" + H + " (the window is " + Screen.width + "x" + Screen.height + ")");
            float until = Time.realtimeSinceStartup + 90f;
            while (rm.State == RaceManager.RaceState.Countdown && Time.realtimeSinceStartup < until) { Glass(); yield return null; }
            Part("the countdown");
            // a minute on the road, each stretch from another place at another speed (the glass writes all the time)
            float began = Time.time, stop = Time.realtimeSinceStartup + 420f;
            for (int leg = 0; leg < 6 && Time.realtimeSinceStartup < stop; leg++)
            {
                int at = Mathf.RoundToInt(path.finishIndex * (0.08f + 0.13f * leg));
                car.TeleportTo(path.GetPoint(at) + Vector3.up * 0.4f, path.GetRotation(at));
                var p = rm.GetProgress(car);
                if (p != null) p.nearestIdx = at;
                yield return new WaitForFixedUpdate();
                car.SetRolling(18f + 7f * leg);
                float t = Time.time + 10f;
                while (Time.time < t && rm.State == RaceManager.RaceState.Racing && Time.realtimeSinceStartup < stop) { Glass(); yield return null; }
                if (leg == 3) Shot("hud");
            }
            Part((Time.time - began).ToString("0") + " s of the race");
            {
                int at = Mathf.Max(2, path.finishIndex - 8);
                car.TeleportTo(path.GetPoint(at) + Vector3.up * 0.4f, path.GetRotation(at));
                var p = rm.GetProgress(car);
                if (p != null) p.nearestIdx = at;
                yield return new WaitForFixedUpdate();
                car.SetRolling(30f);
            }
            until = Time.realtimeSinceStartup + 60f;
            while (rm.State != RaceManager.RaceState.Finished && Time.realtimeSinceStartup < until) { Glass(); yield return null; }
            float after = Time.time + 6f, latest = Time.realtimeSinceStartup + 120f;
            while (Time.time < after && Time.realtimeSinceStartup < latest) { Glass(); yield return null; }
            Shot("result");
            yield return null;
            Part("the finish and its result (" + rm.State + ")");
            EditorApplication.Exit(0);
        }

        const int W = 2572, H = 1447;
        Camera glass;
        RenderTexture rt;

        /// <summary>The window's letters alone, as they stand on the glass: every canvas on a camera that sees nothing else, over plain gray.</summary>
        void Glass()
        {
            if (glass == null)
            {
                glass = new GameObject("LettersCamera").AddComponent<Camera>();
                DontDestroyOnLoad(glass.gameObject);
                glass.clearFlags = CameraClearFlags.SolidColor;
                glass.backgroundColor = new Color(0.32f, 0.34f, 0.36f, 1f);
                glass.cullingMask = 1 << 5 | 1;
                glass.nearClipPlane = 0.1f;
                glass.farClipPlane = 2f;
                glass.allowHDR = false;
                glass.transform.position = new Vector3(0f, -4000f, 0f);
                rt = new RenderTexture(W, H, 24, RenderTextureFormat.ARGB32);
                glass.targetTexture = rt;
                glass.enabled = false;
            }
            // the driver's glass is drawn into the game's own picture, 480 lines in a hidden editor and his window's in the game: its
            // letters as large as there (the layout does not fit then, the letters asked for are his). Only without pictures.
            if (Big)
                foreach (var c in FindObjectsByType<Canvas>(FindObjectsInactive.Include))
                    if (c.isRootCanvas && c.renderMode == RenderMode.ScreenSpaceCamera && c.worldCamera != glass)
                    {
                        var sc = c.GetComponent<UnityEngine.UI.CanvasScaler>();
                        if (sc != null && sc.uiScaleMode == UnityEngine.UI.CanvasScaler.ScaleMode.ConstantPixelSize && sc.scaleFactor < H / 480f - 0.01f) sc.scaleFactor = H / 480f;
                    }
            foreach (var c in FindObjectsByType<Canvas>(FindObjectsInactive.Exclude))
                if (c.isRootCanvas && c.enabled && c.renderMode == RenderMode.ScreenSpaceOverlay)
                {
                    // (its scaler goes by the editor's window, not by this picture: the letters would be the small window's, blown up)
                    float k = c.scaleFactor * H / Mathf.Max(1, Screen.height);
                    var scaler = c.GetComponent<UnityEngine.UI.CanvasScaler>();
                    if (scaler != null) scaler.enabled = false;
                    c.renderMode = RenderMode.ScreenSpaceCamera; c.worldCamera = glass; c.planeDistance = 1f;
                    c.scaleFactor = k;
                }
        }

        void Shot(string what)
        {
            Glass();
            Canvas.ForceUpdateCanvases();
            glass.Render();
            var prev = RenderTexture.active;
            RenderTexture.active = rt;
            var tex = new Texture2D(W, H, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, W, H), 0, 0);
            RenderTexture.active = prev;
            string file = Path.Combine(System.Environment.GetEnvironmentVariable("PSX_PERFOUT") ?? ".", "letters_" + what + "_" + Tag + ".png");
            File.WriteAllBytes(file, tex.EncodeToPNG());
            Say("picture " + file);
            DestroyImmediate(tex);
        }
    }
}
