using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using PSXRacing.City;
using PSXRacing.LifeSim;

namespace PSXRacing
{
    /// <summary>
    /// The one door into a venue's scene (2026-10-24, one build again): a
    /// Charlotte scene waits for the city's data (<see cref="CharlotteData"/>,
    /// its own download since the editions were united), behind a loading
    /// screen, when the background fetch the game started at boot
    /// has not finished yet. Every other scene loads at once, exactly as
    /// SceneManager.LoadScene did.
    ///
    /// THE SCREEN COMES FIRST (loadheights, 2026-12-24; the owner on PC140's free roam: "it took a very long time to
    /// load (even before loading bar appeared)"). The city's roads were worked out inside the scene's first Awake - one
    /// frame of 40 to 90 s with the menu still standing - and only then did anything say LOADING. Now a Charlotte scene
    /// puts its loading screen up on the next frame, whatever happens after it; the map, its road heights (from the
    /// build's file, or worked out: <see cref="CityHeights"/>), the junctions, the buildings and the signs are made
    /// behind it a part at a time, so the bar moves; and the scene is loaded last, with all of that waiting for it.
    /// The screen goes when the scene has drawn (or when the race's own screen, the same one, is up: RaceFlow).
    ///
    /// The scene that asked is let go at once, as LoadScene would have: no menu hears a button behind the bar.
    /// </summary>
    public static class SceneGate
    {
        /// <summary>The city's loading screen is up (the music reads it: MusicWhen).</summary>
        public static bool Waiting { get; private set; }

        /// <summary>Load the scene at build index <paramref name="idx"/>; a Charlotte scene behind its loading screen.</summary>
        public static void Load(int idx)
        {
            if (!IsCity(idx)) { SceneManager.LoadScene(idx); return; }
            if (Waiting) return;   // one is on its way
            SceneLeave.Settle("scene " + idx);   // (the city that asked goes piece by piece, not by the scene manager's hook)
            Waiting = true;
            var go = new GameObject("CharlotteGate");
            Object.DontDestroyOnLoad(go);
            go.AddComponent<Loader>().Begin(idx);
        }

        /// <summary>Is the scene at <paramref name="idx"/> one that builds
        /// Charlotte: the free-roam city, or any city venue's scene (by the
        /// catalog's rule, <see cref="TrackCatalog.TrackDef.city"/>).</summary>
        public static bool IsCity(int idx)
        {
            string path = SceneUtility.GetScenePathByBuildIndex(idx);
            if (!string.IsNullOrEmpty(path) && System.IO.Path.GetFileNameWithoutExtension(path) == "Charlotte") return true;
            for (int i = 0; i < TrackCatalog.Count; i++)
                if (TrackCatalog.All[i].city && TrackCatalog.SceneIndex(i) == idx) return true;
            return false;
        }

        /// <summary>The screen's two lines: the place, and what is about to happen there.</summary>
        static void Lines(int idx, out string title, out string sub)
        {
            var def = TrackCatalog.At(RaceHandoff.TrackIndex);
            if (def == null || TrackCatalog.SceneIndex(RaceHandoff.TrackIndex) != idx)
            {
                def = null;
                for (int i = 0; i < TrackCatalog.Count && def == null; i++) if (TrackCatalog.SceneIndex(i) == idx) def = TrackCatalog.All[i];
            }
            title = def != null && !string.IsNullOrEmpty(def.name) ? def.name.ToUpperInvariant() : "CHARLOTTE";
            if (RaceHandoff.DragSeat != 0) { title = DragRun.Place; sub = "TEST AND TUNE"; return; }   // (the open city, but this is where he is going)
            sub = RaceHandoff.TitleScreen ? "" : TapePlayback.Active ? (LifeSim.RaceFootage.Up ? "FOOTAGE" : "TAPE") : RaceHandoff.Delivery ? "DELIVERY" : RaceHandoff.FreeRoam ? (Town.CityVisit.Active ? Town.CityVisit.Title : null) ?? "FREE ROAM" : "";
        }

        sealed class Loader : MonoBehaviour
        {
            /// <summary>Frames the new scene draws behind the screen before it goes.</summary>
            const int FramesBehind = 3;
            int idx;
            Image fill;
            Text status;
            Camera cam;
            float shown;
            /// <summary>PSX_GATE_ASYNC=0: the scene and the trees are read in one frame, as before.</summary>
            static readonly bool AsyncOn = System.Environment.GetEnvironmentVariable("PSX_GATE_ASYNC") != "0";
            ThreadPriority priorityWas; bool priorityMine;

            // what each line of the screen took, and its longest frame, for the log
            readonly System.Collections.Generic.List<string> order = new System.Collections.Generic.List<string>();
            readonly System.Collections.Generic.Dictionary<string, (float sum, float worst)> took = new System.Collections.Generic.Dictionary<string, (float, float)>();
            string line = "", lineThen = ""; float then = -1f;
            void Update()
            {
                // a frame's time belongs to the line that stood on the screen when it began
                float now = Time.realtimeSinceStartup;
                if (then >= 0f && lineThen != "")
                {
                    if (!took.TryGetValue(lineThen, out var t)) order.Add(lineThen);
                    took[lineThen] = (t.sum + now - then, Mathf.Max(t.worst, now - then));
                }
                then = now; lineThen = line;
            }
            string Took()
            {
                var sb = new System.Text.StringBuilder();
                foreach (var l in order) sb.Append(sb.Length > 0 ? "; " : "").Append($"{l} {took[l].sum:0.0} s (longest frame {took[l].worst:0.00})");
                return sb.ToString();
            }

            public void Begin(int scene)
            {
                idx = scene;
                float t0 = Time.realtimeSinceStartup;
                // (the new game's story has its own black card up from the wizard to the first drive)
                if (NewGameIntro.Instance == null)
                {
                    Lines(idx, out string title, out string sub);
                    RaceFlow.BuildLoadScreen(transform, title, sub, out fill, out status);
                }
                // the scene that asked goes now, into an empty one with a camera that draws nothing but its colour
                cam = gameObject.AddComponent<Camera>();
                cam.clearFlags = CameraClearFlags.SolidColor;
                cam.backgroundColor = MenuKit.Bg;
                cam.cullingMask = 0;
                cam.depth = -100f;
                var empty = SceneManager.CreateScene("CharlotteLoading");
                SceneManager.SetActiveScene(empty);
                for (int i = SceneManager.sceneCount - 1; i >= 0; i--)
                {
                    var s = SceneManager.GetSceneAt(i);
                    if (s != empty && s.isLoaded) SceneManager.UnloadSceneAsync(s);
                }
                Show(0.01f, "READING THE MAP");
                StartCoroutine(Run(t0));
            }

            void Show(float done, string line)
            {
                this.line = line;
                shown = Mathf.Max(shown, Mathf.Clamp01(done));   // it never runs back
                if (fill != null) fill.rectTransform.anchorMax = new Vector2(Mathf.Max(0.004f, shown), 1f);
                if (status != null) status.text = line;
            }

            IEnumerator Run(float t0)
            {
                // the screen is drawn before anything else is done
                yield return null;
                yield return null;
                float tScreen = Time.realtimeSinceStartup - t0;
                if (AsyncOn)
                {
                    // the trees' kit comes in on the loading thread while the map is read here
                    priorityWas = Application.backgroundLoadingPriority; priorityMine = true;
                    Application.backgroundLoadingPriority = ThreadPriority.High;
                    CityMeshTrees.RequestKit();
                }
                CharlotteData.Request();
                while (!CharlotteData.Ready && !CharlotteData.Failed)
                {
                    Show(0.02f * CharlotteData.Progress, $"FETCHING THE CITY  {Mathf.RoundToInt(CharlotteData.Progress * 100f)}%");
                    yield return null;
                }
                // (the city's own traffic drives in free roam's scene, not in the races' - CityTraffic.Attach)
                var parts = CityWorld.Prepare(System.IO.Path.GetFileNameWithoutExtension(SceneUtility.GetScenePathByBuildIndex(idx)) == "Charlotte");
                int n = 0; float worst = 0f;
                while (true)
                {
                    float f0 = Time.realtimeSinceStartup;
                    bool more = false;
                    try { more = parts.MoveNext(); }
                    catch (System.Exception e) { Debug.LogException(e); }   // the scene's own load tries again, and says what is missing
                    worst = Mathf.Max(worst, Time.realtimeSinceStartup - f0);
                    if (!more) break;
                    n++;
                    Show(CityHeights.Progress, CityHeights.Doing);
                    yield return null;
                }
                float tMap = Time.realtimeSinceStartup - t0;
                while (CityTreeKit.Arriving) { Show(0.9f, "BRINGING IN THE TREES"); yield return null; }
                Show(0.91f, "SETTING OUT THE CITY");
                yield return null;
                // the scene's own files are read beside the screen; it is let in once they are here
                var op = AsyncOn ? SceneManager.LoadSceneAsync(idx) : null;
                if (op != null)
                {
                    op.allowSceneActivation = false;
                    while (op.progress < 0.9f) { Show(0.91f + 0.04f * op.progress / 0.9f, "SETTING OUT THE CITY"); yield return null; }
                    Show(0.95f, "OPENING THE ROADS");
                    yield return null;
                    op.allowSceneActivation = true;
                }
                else SceneManager.LoadScene(idx);
                yield return null;
                while (SceneManager.GetActiveScene().buildIndex != idx) yield return null;
                float tScene = Time.realtimeSinceStartup - t0;
                if (cam != null) cam.enabled = false;   // the scene has its own
                Show(1f, "READY");
                for (int i = 0; i < FramesBehind && !RaceFlow.Covering; i++) yield return null;
                Debug.Log($"[SceneGate] Charlotte behind its loading screen: screen up after {tScreen:0.00} s, the map ready at {tMap:0.0} s ({n} parts, the longest {worst:0.0} s), the scene at {tScene:0.0} s; road heights {(CityHeights.FromFile ? "from the file" : "worked out: " + CityHeights.Why)}. {Took()}");
                Destroy(gameObject);
            }

            void OnDestroy() { Waiting = false; if (priorityMine) Application.backgroundLoadingPriority = priorityWas; }
        }
    }
}
