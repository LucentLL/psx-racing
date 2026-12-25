using PSXRacing.City;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace PSXRacing
{
    /// <summary>
    /// perf3-1225 (owner 12-24: "Charlotte FPS bogged occasionally"): ONE HEAVY JOB A FRAME IN CHARLOTTE.
    ///
    /// The longest city frames are not one big job but several in one frame (three hidden Uptown drives, 23,209
    /// frames). A tile stands up (4.5 ms, up to 13.6), and in that same frame the far buildings take their share (up
    /// to 2 ms) and the skyline re-reads which towers are live and lays the roof lights on the new tile's roofs (4 to
    /// 11 ms on the Uptown tiles, at the same tiles in all three drives). This moves the last two to the next frame
    /// without a new tile; nothing is left out.
    ///
    /// NO POP-IN: a tile that has just stood up fades in from nothing, so the towers that are live are the same ones
    /// until its fade is whole (CityWorld counts that by itself), and a frame in which a tile was dropped is never
    /// put off. The tiles stand at least a tile away when they come in; a tile built under a car, the loading screen
    /// and the course's preload are left alone.
    ///
    /// Outside Scripts/City on purpose: the baked city's fingerprint does not see it, so no new bake.
    /// LAB "framepace", default OFF. PSX_FRAMEPACE=1.
    /// </summary>
    [DefaultExecutionOrder(-30000)]
    public sealed class CityFramePace : MonoBehaviour
    {
        public static bool On = System.Environment.GetEnvironmentVariable("PSX_FRAMEPACE") == "1";
        /// <summary>Far-building shares and skyline re-reads moved off a tile's frame since the start (tools).</summary>
        public static int FarMoved { get; private set; }
        public static int SkyMoved { get; private set; }

        /// <summary>A row of tiles coming in frame after frame: the re-read waits this long at most.</summary>
        const int HoldFrames = 4;

        static CityFramePace me;
        CitySkyline sky;
        int versionAtStart, stood, held;
        bool inUpdate, suppressed, owed;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            SceneManager.sceneLoaded -= Loaded;
            SceneManager.sceneLoaded += Loaded;
            Ensure();
        }

        static void Loaded(Scene s, LoadSceneMode m) => Ensure();

        static void Ensure()
        {
            if (me != null || !Application.isPlaying) return;
            var go = new GameObject("CityFramePace") { hideFlags = HideFlags.HideAndDontSave };
            DontDestroyOnLoad(go);
            me = go.AddComponent<CityFramePace>();
        }

        void OnEnable() => CityWorld.TileBuilt += TileUp;
        void OnDisable()
        {
            CityWorld.TileBuilt -= TileUp;
            Free();
        }

        void Free()
        {
            if (!suppressed) return;
            CityProxies.Suppress = false;
            suppressed = false;
        }

        void Update()
        {
            Free();
            stood = 0;
            inUpdate = false;
            var w = CityWorld.Active;
            if (!On || w == null) { sky = null; owed = false; held = 0; return; }
            if (sky != w.Skyline) { sky = w.Skyline; owed = false; held = 0; }
            if (sky != null) versionAtStart = sky.LiveVersion;
            inUpdate = !RaceFlow.Covering && !w.CourseLoading;
        }

        // (raised inside CityWorld.Update, before the far buildings' share of that same frame)
        void TileUp(CityWorld.TileTiming t)
        {
            if (!inUpdate || t.treeFrame) return;
            stood++;
            if (CityProxies.Suppress) return;
            CityProxies.Suppress = true;   // (its Step alone reads it now: LateUpdate gives it back before Refresh does)
            suppressed = true;
            FarMoved++;
        }

        void LateUpdate()
        {
            Free();
            inUpdate = false;
            if (sky == null) return;
            int moved = sky.LiveVersion - versionAtStart;
            // only new tiles changed the count (a drop or a whole fade counts too, and those are re-read at once)
            if (stood > 0 && moved == stood && held < HoldFrames)
            {
                sky.LiveVersion = versionAtStart;
                owed = true; held++; SkyMoved++;
                return;
            }
            if (owed && moved == 0) sky.LiveVersion++;
            owed = false; held = 0;
        }
    }
}
