using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.Rendering.RenderGraphModule;
using UnityEngine.Rendering.Universal;

namespace PSXRacing
{
    /// <summary>
    /// A PAUSED GAME STANDS STILL (owner, 2026-12-23, PC137: "The game seems to live in an active, but suspended
    /// state when paused. Lights flicker, shadows dance, hud jiggles. I feel like replays are the same way, rather
    /// than being recordings.").
    ///
    /// A pause is Time.timeScale 0. That stops the cars, the physics, the particles and every shader's _Time, and
    /// nothing else: Update and LateUpdate run on, the frame is drawn anew each time, and whatever read the REAL
    /// clock, counted frames or drew a random number per frame kept moving the picture. What did, and where each is
    /// held now (every one with its own switch, so a measuring run can put one back at a time):
    ///
    ///  - SHADOWS DANCE: URP's ambient occlusion (the dark where cars, walls and trees meet the ground) takes a new
    ///    noise texture and two new random offsets EVERY frame (ScreenSpaceAmbientOcclusionPass, blue noise), so its
    ///    grain crawls for ever. The draw is a function of the race's clock now, so it stands when that stands, on the
    ///    very frame that was driven, and a moment in a replay has the grain it had: <see cref="HoldNoise"/>, here.
    ///  - HUD JIGGLES: the chase rig fed its own result back into itself with a step of zero seconds, so the lens
    ///    wandered by the last bits of its floats; five kilometres from the origin one such bit is half a millimetre
    ///    and the HUD hangs a metre in front of the lens. ChaseCamera works every paused frame out of the SAME
    ///    state now: <see cref="HoldCamera"/>.
    ///  - THE SKY: the clouds' map marched on with a stopped wind, a new jitter each frame: <see cref="HoldClouds"/>.
    ///  - THE REST: what eases on the real clock (headlight pools' height, a lamp's birth, the street field's blend,
    ///    the minimap's zoom, tile fades) reads <see cref="time"/> / <see cref="delta"/>, a real clock that stops
    ///    with the game's: <see cref="HoldEases"/>.
    ///
    /// The picture is still drawn every frame: no screenshot is held. A LAB row or a setting changed in the pause
    /// shows at once, and <see cref="Settle"/> lets the eases and the clouds run for a moment so they arrive too.
    /// PSX_PAUSESTILL=0: the pause as PC137 had it.
    /// </summary>
    public static class PictureClock
    {
        /// <summary>All of it (PSX_PAUSESTILL=0: off).</summary>
        public static bool On = System.Environment.GetEnvironmentVariable("PSX_PAUSESTILL") != "0";
        public static bool HoldCamera = true, HoldNoise = true, HoldClouds = true, HoldEases = true;

        /// <summary>The game's clock stands this frame (the same answer all frame long: a pause opened in some
        /// Update counts from the next frame).</summary>
        public static bool Stopped => On && Application.isPlaying && Time.deltaTime <= 0f && Time.timeScale <= 0f;

        /// <summary>Stopped, and nothing is being let through (see <see cref="Settle"/>).</summary>
        public static bool Standing { get; private set; }

        static float held, settleUntil = -1f;
        static bool standingEases;

        /// <summary>Time.unscaledTime less every second the picture stood still. For eases only: a time out, a network
        /// or a disk wait stays on the real clock.</summary>
        public static float time => Time.unscaledTime - held;
        public static float delta => standingEases ? 0f : Time.unscaledDeltaTime;
        /// <summary>For what follows the CAR and not a switch (the blur's speed, the map's zoom, the drops' flow): it stands
        /// for the whole of a pause, <see cref="Settle"/> or not. A LAB row flipped in a pause let these slide on to where
        /// they were going: flipped and flipped back, 0.6 % of the picture was another (12-23).</summary>
        public static float raceDelta => HoldEases && Stopped ? 0f : Time.unscaledDeltaTime;

        /// <summary>Something the player changed in a pause (a row, a setting, a seek in a paused replay): let the
        /// eases and the clouds run for <paramref name="seconds"/>, then the picture stands again.</summary>
        public static void Settle(float seconds = 1.5f, string why = "changed by the player")
        {
            settleUntil = Mathf.Max(settleUntil, Time.unscaledTime + seconds);
            if (Standing) { Settles++; SettledBy = why; }
        }
        /// <summary>For the measuring run: how often a standing picture was let move, and by what last.</summary>
        public static int Settles;
        public static string SettledBy = "";

        /// <summary>The clock of pieces that ARRIVE and fade up once (a streamed tile, a lamp's new halo): it runs on in a
        /// pause, or they would wait at nothing until the game goes on. They do not let anything else move: tiles arrive for
        /// a minute of a pause in the city, and each one had the blur, the paint and the lamps' eases run on for 1.5 s
        /// (measured 12-23: 1.7 % of the picture over 8 levels in the first 5 s of a pause).</summary>
        public static float Arrivals => Time.unscaledTime;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Boot()
        {
            Standing = standingEases = false; held = 0f; settleUntil = -1f; ao = null;
            var go = new GameObject("PictureClock") { hideFlags = HideFlags.HideInHierarchy };
            Object.DontDestroyOnLoad(go);
            go.AddComponent<Driver>();
            RenderPipelineManager.beginCameraRendering -= Begin;
            RenderPipelineManager.endCameraRendering -= End;
            RenderPipelineManager.beginCameraRendering += Begin;
            RenderPipelineManager.endCameraRendering += End;
        }

        [DefaultExecutionOrder(-32000)]
        sealed class Driver : MonoBehaviour
        {
            int lab = -1, w, h;
            void Update()
            {
                bool stopped = Stopped;
                if (stopped)
                {
                    // the settings page covers the screen: whatever is changed there arrives behind it
                    if (SettingsPanel.AnyOpen || LabSwitches.Version != lab || Screen.width != w || Screen.height != h) Settle();
                    // the picture's own test keys (F8 the forest, ...)
                    var kb = Keyboard.current;
                    if (kb != null)
                        for (var k = Key.F1; k <= Key.F12; k++)
                            if (kb[k].wasPressedThisFrame) { Settle(); break; }
                }
                lab = LabSwitches.Version; w = Screen.width; h = Screen.height;
                Standing = stopped && Time.unscaledTime >= settleUntil;
                standingEases = Standing && HoldEases;
                if (standingEases) held += Time.unscaledDeltaTime;
            }
        }

        // ------------------------------------------------------------------
        //  THE OCCLUSION'S NOISE
        // ------------------------------------------------------------------
        // URP draws two UnityEngine.Random numbers and steps a texture index per camera per frame while it records
        // the pass; both are set before each camera from the race's clock (RaceReplay.SceneTime, in 240ths of a second):
        // another grain each frame while it runs, the same one while it stands and each time the same moment is played.
        // The game's own random sequence is put back after the camera.
        static Random.State was;
        static int depth;
        static readonly List<ScriptableRendererFeature> aoFeatures = new List<ScriptableRendererFeature>();
        static RenderPipelineAsset ao;
        static FieldInfo aoPass, aoIndex;
        static bool aoWarned;

        static void Begin(ScriptableRenderContext ctx, Camera cam)
        {
            ReplayShaders(cam);
            if (!On || !HoldNoise || !Application.isPlaying) { depth = 0; return; }
            if (depth++ > 0) return;
            was = Random.state;
            int grain = (int)((long)System.Math.Round(RaceReplay.SceneTime * 240.0) & 0xFFFFFF);
            Random.InitState(unchecked(grain * (int)2654435761u));
            FixIndex(grain);
        }

        static void End(ScriptableRenderContext ctx, Camera cam)
        {
            if (depth <= 0) return;
            if (--depth == 0) Random.state = was;
        }

        static readonly object[] turns = MakeTurns();   // (boxed once: this runs for every camera of every frame)
        static object[] MakeTurns() { var o = new object[64]; for (int i = 0; i < o.Length; i++) o[i] = i; return o; }

        static void FixIndex(int grain)
        {
            try
            {
                var rp = GraphicsSettings.currentRenderPipeline;
                if (rp != ao)
                {
                    ao = rp; aoFeatures.Clear();
                    const BindingFlags F = BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance;
                    if (rp is UniversalRenderPipelineAsset urp &&
                        typeof(UniversalRenderPipelineAsset).GetField("m_RendererDataList", F)?.GetValue(urp) is ScriptableRendererData[] list)
                        foreach (var d in list)
                            if (d != null)
                                foreach (var f in d.rendererFeatures)
                                    if (f != null && f.GetType().Name == "ScreenSpaceAmbientOcclusion")
                                    {
                                        aoFeatures.Add(f);
                                        aoPass = f.GetType().GetField("m_SSAOPass", F);
                                    }
                }
                for (int i = 0; i < aoFeatures.Count; i++)
                {
                    var p = aoFeatures[i] != null && aoPass != null ? aoPass.GetValue(aoFeatures[i]) : null;
                    if (p == null) continue;
                    if (aoIndex == null) aoIndex = p.GetType().GetField("m_BlueNoiseTextureIndex", BindingFlags.NonPublic | BindingFlags.Instance);
                    if (aoIndex != null) aoIndex.SetValue(p, turns[grain & 63]);
                    else if (!aoWarned) { aoWarned = true; Debug.LogWarning("[PictureClock] the occlusion's noise index was not found: its texture still turns in a pause"); }
                }
            }
            catch (System.Exception e)
            {
                if (!aoWarned) { aoWarned = true; Debug.LogWarning("[PictureClock] the occlusion's noise is not held: " + e.Message); }
            }
        }

        // ------------------------------------------------------------------
        //  THE SHADERS' CLOCK IN A REPLAY
        // ------------------------------------------------------------------
        /// <summary>What moves by itself in a shader (waves, falling rain and snow, the runs on the glass, the towers'
        /// beacons, the stars) goes by _Time, the game's clock: in a replay it showed the moment it was WATCHED. While
        /// one plays _Time is the race's own (RaceReplay.SceneTime), so the wave at the car's side is the wave that
        /// was there, and the same one each time it is played.</summary>
        public static bool ReplayTime = System.Environment.GetEnvironmentVariable("PSX_REPLAYTIME") != "0";
        /// <summary>What _Time.y is in the picture: a moment handed to a shader to count from is written in this.</summary>
        public static float ShaderTime => On && ReplayTime && RaceReplay.Playing ? (float)RaceReplay.SceneTime : Time.time;
        static TimePass timePass;

        static void ReplayShaders(Camera cam)
        {
            if (!On || !ReplayTime || !RaceReplay.Playing || cam == null || cam.cameraType != CameraType.Game) return;
            var data = cam.GetUniversalAdditionalCameraData();
            if (data == null || data.renderType != CameraRenderType.Base || data.scriptableRenderer == null) return;
            if (timePass == null) timePass = new TimePass();
            data.scriptableRenderer.EnqueuePass(timePass);
        }

        sealed class TimePass : ScriptableRenderPass
        {
            class Data { public float t; }
            static readonly int T = Shader.PropertyToID("_Time"), S = Shader.PropertyToID("_SinTime"), C = Shader.PropertyToID("_CosTime"), P = Shader.PropertyToID("_TimeParameters");
            // (after the shadows: the pipeline writes the clock again behind them)
            public TimePass() { renderPassEvent = RenderPassEvent.AfterRenderingShadows; }

            public override void RecordRenderGraph(RenderGraph graph, ContextContainer frame)
            {
                using (var b = graph.AddUnsafePass<Data>("Replay's clock", out var d))
                {
                    d.t = ShaderTime;
                    b.AllowPassCulling(false);
                    b.AllowGlobalStateModification(true);
                    b.SetRenderFunc(static (Data x, UnsafeGraphContext c) =>
                    {
                        float t = x.t;
                        c.cmd.SetGlobalVector(T, new Vector4(t / 20f, t, t * 2f, t * 3f));
                        c.cmd.SetGlobalVector(S, new Vector4(Mathf.Sin(t / 8f), Mathf.Sin(t / 4f), Mathf.Sin(t / 2f), Mathf.Sin(t)));
                        c.cmd.SetGlobalVector(C, new Vector4(Mathf.Cos(t / 8f), Mathf.Cos(t / 4f), Mathf.Cos(t / 2f), Mathf.Cos(t)));
                        c.cmd.SetGlobalVector(P, new Vector4(t, Mathf.Sin(t), Mathf.Cos(t), 0f));
                    });
                }
            }
        }

        /// <summary>For the log: the features found and whether the index is reachable.</summary>
        public static string Describe() => $"on {On}, stopped {Stopped}, standing {Standing}; occlusion features {aoFeatures.Count}, noise index {(aoIndex != null ? "held" : "not reached")}; real time held {held:0.0} s";
    }
}
