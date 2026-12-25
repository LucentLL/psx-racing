using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.SceneManagement;
using PSXRacing.LifeSim;

namespace PSXRacing
{
    /// <summary>
    /// SOUNDS-1224 IN THE RUNNING GAME, WITHOUT A SPEAKER: the home menu under a made-up keyboard, then a drive of the
    /// player's car on a stage with the race AI at the wheel, then off the road, the lever, and back to OLD. It writes
    /// down what would be heard: every half second the speed and the tyres' levels, and how often each sound played.
    /// Only from Editor/SoundsPlayCheck.cs, in a muted run, on a career of its own.
    /// </summary>
    public sealed class SoundsRun : MonoBehaviour
    {
        public static string Out;
        /// <summary>The stages, in order: the first with everything, a road or a city race with the race AI only, "Charlotte" standing in the street.</summary>
        public static int[] Venues = new int[0];
        static readonly StringBuilder log = new StringBuilder();
        static int failures;

        static void Say(string s) { quiet = 0f; log.AppendLine(s); Debug.Log("[SoundsCheck] " + s); File.WriteAllText(Out + "/report.txt", log.ToString()); }
        static void Check(bool ok, string what) { if (!ok) failures++; Say((ok ? "ok    " : "FAIL  ") + what); }
        static IEnumerator Secs(float s) { float e = Time.realtimeSinceStartup + s; while (Time.realtimeSinceStartup < e) yield return null; }

        public static void Begin()
        {
            log.Clear(); failures = 0;
            Directory.CreateDirectory(Out);
            foreach (var f in new[] { "passes.csv" }) File.Delete(Out + "/" + f);
            // (without the graphics card every frame reports its render textures: the words, not the stacks)
            foreach (LogType l in Enum.GetValues(typeof(LogType))) Application.SetStackTraceLogType(l, l == LogType.Exception ? StackTraceLogType.ScriptOnly : StackTraceLogType.None);
            var go = new GameObject("SoundsRun");
            DontDestroyOnLoad(go);
            go.AddComponent<SoundsRun>();
        }

        IEnumerator Start()
        {
            Say("sounds check, " + DateTime.Now.ToString("yyyy-MM-dd HH:mm") + ", clips " + (PackSounds.Here ? "staged" : "NOT staged") + ", muted " + MasterOut.Muted);
            Check(PackSounds.Here, "the clips are here");
            yield return Secs(3f);
            string mix = Environment.GetEnvironmentVariable("PSX_SC_MIX");
            if (mix != "1" && mix != "2") yield return Menu();
            if (mix == "2")
            {
                yield return Part("the levels", Levels(Venues[0]));
                yield return Part("the crowded race", Crowd(Venues[0]));
                WriteForHim(); SayTwice();
                // (the rest of an evening's checks, if there is time: 25 minutes are the whole run's)
                if (Time.realtimeSinceStartup - began < 600f) yield return Part("the lap", MixTwo(Venues[0])); else Say("the lap with the race AI: left out, no time");
                Say("exceptions in the whole run: the game's " + threw + ", the editor's own " + others); Check(threw == 0, "no exception in the game");
            }
            else if (mix == "1") yield return MixTwo(Venues[0]);
            else for (int i = 0; i < Venues.Length; i++) yield return Drive(Venues[i], i == 0);
            Say(failures == 0 ? "SOUNDS CHECK OK" : "SOUNDS CHECK FAILED (" + failures + ")");
#if UNITY_EDITOR
            UnityEditor.EditorApplication.Exit(failures == 0 ? 0 : 1);
#endif
        }

        // an exception ends a coroutine without a word: said here, and the run ends by itself instead of standing there
        static float quiet, began; static int threw, others;
        IEnumerator Part(string what, IEnumerator e) => SoundsJudge.Safe(e, x => Check(false, what + " broke off: " + x.GetType().Name + ": " + x.Message + " " + (x.StackTrace ?? "").Split('\n')[0].Trim()));
        void OnEnable() { quiet = 0f; threw = others = 0; began = Time.realtimeSinceStartup; Application.logMessageReceived += Threw; if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null) UnityEngine.Rendering.RenderPipelineManager.beginContextRendering += Blind; }
        void OnDisable() { Application.logMessageReceived -= Threw; UnityEngine.Rendering.RenderPipelineManager.beginContextRendering -= Blind; }
        // (without a card Unity 6000.5 crashes when it draws particles, rain for one: nothing is drawn there at all)
        static void Blind(UnityEngine.Rendering.ScriptableRenderContext c, List<Camera> cams) { foreach (var k in cams) if (k != null) k.cullingMask = 0; }
        static void Threw(string what, string stack, LogType t)
        {
            if (t != LogType.Exception) return;
            bool ours = stack.Contains("PSXRacing."); if (ours) threw++; else others++;   // (the editor's own search index throws one at each start)
            if (threw + others <= 8) Say((ours ? "EXCEPTION " : "an exception of the editor's own: ") + what + " | " + stack.Replace("\n", " | "));
        }
        void Update()
        {
            quiet += Mathf.Min(Time.unscaledDeltaTime, 2f); if (quiet < 240f) return;   // (a stage that loads for minutes is one frame)
            Check(false, "nothing more came for four minutes: it hangs, or an exception ended it"); Say("SOUNDS CHECK FAILED (" + failures + ")");
#if UNITY_EDITOR
            UnityEditor.EditorApplication.Exit(1);
#endif
        }

        // ---- the menu -----------------------------------------------------------------------------------------
        static string P() { var p = UiSounds.Played; return $"move {p[0]}, back {p[1]}, click {p[2]}, off {p[3]}, money {p[4]}"; }

        IEnumerator Tap(Keyboard kb, Key k)
        {
            InputSystem.QueueStateEvent(kb, new KeyboardState(k)); yield return null; yield return null;
            InputSystem.QueueStateEvent(kb, new KeyboardState()); yield return null; yield return null;
        }

        IEnumerator Menu()
        {
            Check(FindAnyObjectByType<UiSounds>() != null, "the menus' listener is there");
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
#if UNITY_EDITOR
            InputSystem.settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
#endif
            var kb = InputSystem.AddDevice<Keyboard>("SoundsCheckKeys");
            kb.MakeCurrent();
            Say("menu, scene " + SceneManager.GetActiveScene().name + ": " + P());
            for (int i = 0; i < 6; i++) { yield return Tap(kb, i < 4 ? Key.DownArrow : Key.RightArrow); yield return Secs(0.15f); }
            var sel = EventSystem.current != null ? EventSystem.current.currentSelectedGameObject : null;
            Say("after six arrow keys the cursor is on " + (sel != null ? sel.name : "nothing") + ": " + P());
            Check(UiSounds.Played[0] >= 3, "the cursor ticks");
            int c = UiSounds.Played[2] + UiSounds.Played[1] + UiSounds.Played[4];
            yield return Tap(kb, Key.Enter); yield return Secs(0.5f);
            Say("after ENTER on it: " + P());
            Check(UiSounds.Played[2] + UiSounds.Played[1] + UiSounds.Played[4] == c + 1, "one press, one sound");
            // the pointer's way: a press and a click on a button, as the event system gives them
            var b = FindAnyObjectByType<UnityEngine.UI.Button>();
            if (b != null) Say("a button of the page: " + b.name);
            InputSystem.RemoveDevice(kb);
        }

        // ---- the drive ----------------------------------------------------------------------------------------
        static void Prime(int venue)
        {
            RaceHandoff.ClearAll(); RaceHandoff.ClearResult();
            RaceHandoff.FromLifeSim = true; RaceHandoff.TrackIndex = venue; RaceHandoff.TimeOfDayIndex = TimeOfDay.Morning; RaceHandoff.CalendarDay = LifeRules.NewGameDay; RaceHandoff.TrafficLevel = TrafficLevels.Heavy;
            var cars = CarCatalog.All; int b = Mathf.Clamp(20, 0, cars.Count - 5);
            RaceHandoff.CarSpecId = cars[b].id; RaceHandoff.OpponentSpecIds = cars[b + 1].id; RaceHandoff.OpponentSkills = "0.9";
            if (TrackCatalog.At(venue).IsRoam) { RaceHandoff.FreeRoam = true; RaceHandoff.OpponentSpecIds = ""; }
        }

        CarController car; RollAudio roll;
        float speedMost;

        IEnumerator Watch(string what, float s, Action drive)
        {
            int th = RollAudio.Thumps, st = RollAudio.Stones, lv = RollAudio.Levers; float t = 0f, next = 0f, road = 0f, dirt = 0f, offS = 0f; int n = 0;
            Say("--- " + what);
            while (t < s)
            {
                drive?.Invoke();
                yield return null;
                Tap();
                t += Time.deltaTime; n++; road += roll.RoadGain; dirt += roll.DirtGain;
                float share = RollAudio.RoadShare(car); offS += (1f - share) * Time.deltaTime; speedMost = Mathf.Max(speedMost, car.speedKmh);
                if (t >= next) { next += 1f; Say($"{t,6:0.0} s  {car.speedKmh,5:0} km/h  road {Db(roll.RoadGain)}  dirt {Db(roll.DirtGain)}  wheels on road {share * 100,3:0} %  knocks {RollAudio.Thumps - th} (last {RollAudio.LastKnock:0.0} m/s)  traffic heard {TrafficRoll.Heard}  stones {RollAudio.Stones - st}  lever {RollAudio.Levers - lv}"); }
            }
            Say($"    {what}: {t:0} s, knocks {(RollAudio.Thumps - th) * 60f / t:0.0} a minute, stones {RollAudio.Stones - st}, lever {RollAudio.Levers - lv}, off the road {offS:0.0} s, mean road {Db(road / Mathf.Max(1, n))}, dirt {Db(dirt / Mathf.Max(1, n))}");
        }

        static void Traffic()
        {
            var ts = TrafficSystem.Instance; var ct = City.CityTraffic.Instance;
            int now = (ts != null ? ts.Obstacles.Count : 0) + (ct != null ? ct.RollCount : 0);
            Say($"traffic: at most {mostAtOnce} heard at once, {TrafficRoll.Heard} cars had a voice, loudest {Db(TrafficRoll.Loudest)}, {(ts != null ? "race traffic, level " + ts.Level : ct != null ? "the city's own" : "NONE HERE")}, {now} on the road now");
            Check((ts != null || ct != null) && TrafficRoll.Heard > 0 && TrafficRoll.Loudest > 0.05f, "traffic is heard going by");
        }

        static string Db(float g) => g < 1e-3f ? "  off  " : (20f * Mathf.Log10(g)).ToString("0.0").PadLeft(5) + "dB";

        IEnumerator Drive(int venue, bool all)
        {
            Prime(venue); speedMost = 0f; TrafficRoll.Heard = 0; TrafficRoll.Loudest = 0f;
            Say("=== " + TrackCatalog.At(venue).name); placeId = TrackCatalog.At(venue).id;
            SceneManager.LoadScene(TrackCatalog.SceneIndex(venue));
            yield return Secs(2f);
            float e = Time.realtimeSinceStartup + (all ? 60f : 150f);   // (the city streams in)
            while (Time.realtimeSinceStartup < e && (PlayerCarInput.Active == null || !PlayerCarInput.Active.inputEnabled)) yield return null;
            var input = PlayerCarInput.Active;
            car = input != null ? input.Car : null;
            Check(car != null, "the player's car stands in " + SceneManager.GetActiveScene().name);
            if (car == null) yield break;
            input.inputEnabled = false; input.enabled = false; car.allowReverse = false;
            roll = car.GetComponent<RollAudio>();
            Check(roll != null, "it has its tyres' voice (" + (car.activeSpec != null ? car.activeSpec.name : "?") + ", doors of " + PackSounds.ClassOf(car) + ")");
            if (roll == null) yield break;
            Check(FindObjectsByType<RollAudio>(FindObjectsInactive.Include).Length == 1, "and only it");
            yield return Watch("standing", 2f, () => { car.throttleInput = 0f; car.brakeInput = 1f; });
            Check(roll.RoadGain < 0.001f, "a standing car's tyres are silent");
            tapping = true; mostAtOnce = 0;

            if (TrackCatalog.At(venue).IsRoam)
            {
                yield return Watch("standing in the street", 45f, () => { car.throttleInput = 0f; car.brakeInput = 1f; });
                Traffic();
                yield break;
            }
            var path = FindAnyObjectByType<TrackPath>();
            var old = car.GetComponent<AIDriver>(); if (old != null) Destroy(old);
            yield return null;
            var ai = car.gameObject.AddComponent<AIDriver>(); ai.path = path; ai.skill = 0.85f; ai.ReseedPath();
            yield return Watch("the race AI drives the stage", all ? 60f : 50f, null);
            Check(speedMost > 80f, $"it drove ({speedMost:0} km/h at most)");
            Traffic();
            Destroy(ai); yield return null;
            if (!all) yield break;
            yield return Watch("off the throttle", 3f, () => { car.throttleInput = 0f; car.brakeInput = 0f; });

            // off the road, by hand
            yield return Watch("out onto the ground beside the road", 7f, () => { car.throttleInput = 0.5f; car.brakeInput = 0f; car.steerInput = RollAudio.RoadShare(car) > 0.3f ? 0.25f : 0f; });
            yield return Watch("full throttle there", 4f, () => { car.throttleInput = 1f; car.steerInput = 0.4f; });
            int lv = RollAudio.Levers;
            yield return Watch("the lever, pulled twice", 3f, () => { car.throttleInput = 0f; car.steerInput = 0f; float t = Time.time % 1.5f; car.handbrakeInput = t < 0.7f; });
            Check(RollAudio.Levers - lv >= 3, "the lever is heard up and down");
            PackSounds.On = false;
            yield return Watch("OLD (the LAB row off)", 2f, () => { car.handbrakeInput = false; car.throttleInput = 0.4f; });
            Check(roll.RoadGain + roll.DirtGain < 0.001f, "OLD: none of it");
            PackSounds.On = true;
            tapping = false;
            yield return Fields();
            yield return Stops();
        }

        // ---- the passing cars, measured ------------------------------------------------------------------------
        // Every frame into passes.csv: each voice's level, pitch, place and speeds, and how loud it is beside the player's own
        // engine and tyres. A muted run gives no sound data back (AudioSource.GetOutputData is all zeros), so the loudness is
        // reckoned: the clip's own (K-weighted) x the source's volume x its fall-off to the ear. Not in it: the engine's filters.
        bool tapping; static int mostAtOnce; string placeId; Transform ear; Vector3 earWas;
        readonly List<AudioSource> engine = new List<AudioSource>(); CarController engineOf;
        readonly Dictionary<(AudioClip, int), float> power = new Dictionary<(AudioClip, int), float>();
        static readonly System.Globalization.CultureInfo Inv = System.Globalization.CultureInfo.InvariantCulture;

        /// <summary>Mean square of a clip's first four seconds through BS.1770's two filters, its channels summed; "cut" = behind
        /// a low pass (the cabin's walls) at 200 Hz x 1.12 to that power, none = 99.</summary>
        float Power(AudioClip c, int cut = 99)
        {
            if (power.TryGetValue((c, cut), out float was)) return was;
            if (c.loadState != AudioDataLoadState.Loaded) { c.LoadAudioData(); if (c.loadState != AudioDataLoadState.Loaded) return 0f; }   // (not there yet: asked again, not remembered)
            var x = new float[Mathf.Min(c.samples, c.frequency * 4) * c.channels];
            if (!c.GetData(x, 0)) { Say("    no data of " + c.name); mute.Add(c); return power[(c, cut)] = 0f; }
            return power[(c, cut)] = SoundsJudge.Power(x, c.channels, c.frequency, cut);
        }

        float Loud(AudioSource s)
        {
            if (s == null || s.clip == null || s.volume <= 0f || !s.isActiveAndEnabled) return 0f;
            float d = Vector3.Distance(s.transform.position, ear.position), far = s.rolloffMode == AudioRolloffMode.Linear ? 1f - Mathf.InverseLerp(s.minDistance, s.maxDistance, d) : Mathf.Min(1f, s.minDistance / Mathf.Max(0.01f, d));
            float v = s.volume * Mathf.Lerp(1f, far, s.spatialBlend);
            return v * v * Power(s.clip);
        }
        static float Lufs(float p) => SoundsJudge.Lufs(p);

        void Tap()
        {
            if (!tapping || Time.deltaTime <= 0f) return;
            if (ear == null) { var l = FindAnyObjectByType<AudioListener>(); if (l == null) return; ear = l.transform; earWas = ear.position; }
            Vector3 ve = (ear.position - earWas) / Time.deltaTime; earWas = ear.position;
            if (engineOf != car)
            {
                engineOf = car; engine.Clear();
                foreach (var s in car.GetComponentsInChildren<AudioSource>(true))
                    if (s.clip != null && s.loop && !s.name.StartsWith("snd_roll") && s.clip.name.IndexOf("skid", StringComparison.OrdinalIgnoreCase) < 0 && s.clip.name.IndexOf("scrape", StringComparison.OrdinalIgnoreCase) < 0 && s.clip.name.IndexOf("wind", StringComparison.OrdinalIgnoreCase) < 0) engine.Add(s);
                Say($"    beside them: {engine.Count} loops of the car's own engine");
            }
            float e = 0f, o = 0f; foreach (var s in engine) e += Loud(s);
            foreach (var s in car.GetComponentsInChildren<AudioSource>(true)) if (s.loop && s.name.StartsWith("snd_roll")) o += Loud(s);
            int at = 0; var row = new StringBuilder();
            for (int i = 0; i < 3; i++)
            {
                var s = TrafficRoll.Source(i, out var of);
                if (s == null) continue;
                if (s.volume > 0.001f) at++;
                if (s.volume <= 0f && of == null) continue;
                Vector3 d = s.transform.position - ear.position; float m = d.magnitude; Vector3 u = d / Mathf.Max(0.01f, m), vs = of != null ? of.linearVelocity : Vector3.zero;
                // FMOD's rule: 343 m/s, both speeds along the line between them
                float dop = (343f + Vector3.Dot(ve, u)) / (343f + Vector3.Dot(vs, u));
                row.AppendLine(string.Format(Inv, "{0},{1:0.0000},{2:0.0000},{3},{4},{5:0.00000},{6:0.000},{7:0.00},{8:0.000},{9:0.000},{10:0.0},{11:0.0000},{12:0.0},{13:0.0},{14:0.0},{15:0.00},{16:0}",
                    placeId, Time.time, Time.deltaTime, i, of != null ? of.GetHashCode() : 0, s.volume, s.pitch, m, Vector3.Dot(ear.right, u), Vector3.Dot(ear.forward, u), vs.magnitude * 3.6f, dop, Lufs(Loud(s)), Lufs(e), Lufs(o), car.throttleInput, car.speedKmh));
            }
            mostAtOnce = Mathf.Max(mostAtOnce, at);
            if (row.Length > 0) File.AppendAllText(Out + "/passes.csv", row.ToString());
        }

        // ---- a rough field and a jump ---------------------------------------------------------------------------
        const float FieldL = 460f, FieldW = 24f;

        /// <summary>Ground by ISO 8608: class E, "poor" (4096e-6 m3 at 0.1 waves a metre) or F, "very poor" (16384e-6), waves of 20 to 0.7 m, a flat run-in.</summary>
        static float roughness;
        static float Rough(float x, float z)
        {
            if (z < 0f) return 0f;
            float h = 0f; const float n0 = 0.05f, n1 = 1.4f; const int N = 54; float dn = (n1 - n0) / N;
            for (int i = 0; i < N; i++)
            {
                float n = n0 + (i + 0.5f) * dn, g = roughness * Mathf.Pow(n / 0.1f, -2f), ph = (i * 2.39996f) % 6.2832f, side = Mathf.Sin(i * 5.17f) * 0.9f * n * 6.2832f;
                h += Mathf.Sqrt(2f * g * dn) * Mathf.Sin(6.2832f * n * z + ph + side * x);
            }
            return h * Mathf.Clamp01(z / 10f);
        }

        static float Ramp(float x, float z) => z > 60f && z < 68f ? (z - 60f) / 8f * 0.8f : 0f;

        static GameObject Ground(Func<float, float, float> h, Vector3 at, float len, float step)
        {
            int nx = 49, nz = Mathf.RoundToInt((len + 30f) / step) + 1; var v = new Vector3[nx * nz]; var t = new int[(nx - 1) * (nz - 1) * 6]; int k = 0; double q = 0;
            for (int j = 0; j < nz; j++) for (int i = 0; i < nx; i++) { float x = (i / (nx - 1f) - 0.5f) * FieldW, z = j * step - 30f, y = h(x, z); v[j * nx + i] = new Vector3(x, y, z); q += y * y; }
            for (int j = 0; j < nz - 1; j++) for (int i = 0; i < nx - 1; i++) { int b = j * nx + i; t[k++] = b; t[k++] = b + nx; t[k++] = b + 1; t[k++] = b + 1; t[k++] = b + nx; t[k++] = b + nx + 1; }
            var me = new Mesh { indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 }; me.vertices = v; me.triangles = t; me.RecalculateBounds();
            var go = new GameObject("SoundsRunGround"); go.transform.position = at; go.AddComponent<MeshCollider>().sharedMesh = me;
            Say($"    ground made: {len:0} m, height {Mathf.Sqrt((float)(q / v.Length)) * 100f:0.0} cm RMS");
            return go;
        }

        IEnumerator Fields()
        {
            Vector3 up = car.transform.position + Vector3.up * 400f;
            roughness = 4096e-6f; var field = Ground(Rough, up, FieldL, 0.2f);
            foreach (float kmh in new[] { 30f, 80f, 130f }) yield return Tow(field, $"a rough field (ISO 8608 class E) at {kmh:0} km/h", kmh, 9f, true);
            roughness = 16384e-6f; var worse = Ground(Rough, up + Vector3.left * 80f, FieldL, 0.2f);
            foreach (float kmh in new[] { 30f, 80f, 130f }) yield return Tow(worse, $"a very rough one (class F) at {kmh:0} km/h", kmh, 9f, true);
            var jump = Ground(Ramp, up + Vector3.right * 80f, 200f, 0.25f);
            yield return Tow(jump, "one jump (a ramp of 0.8 m in 8 m) at 80 km/h", 80f, 6f, false);
            Destroy(field); Destroy(worse); Destroy(jump);
        }

        /// <summary>The car held at a speed, in its lane and from rolling over (only that: the wheels, springs and the fall are the game's).</summary>
        IEnumerator Tow(GameObject ground, string what, float kmh, float s, bool rough)
        {
            Say("--- " + what);
            Vector3 o = ground.transform.position; var body = car.Body;
            car.TeleportTo(o + new Vector3(0f, 0.9f, -24f), Quaternion.identity); car.throttleInput = car.brakeInput = car.steerInput = 0f; car.handbrakeInput = false;
            yield return Secs(1.2f);
            float v = kmh / 3.6f, t = -1f, last = -9f, gapMin = 99f, air = 0f, airMost = 0f, inAir = 0f, dirtMost = 0f, tilt = 0f; int th = RollAudio.Thumps, first = th, airKnocks = 0, hitsRaw = 0; float hardest = 0f; var hits = new StringBuilder(); bool went = false;
            Action<float, int> raw = (m, w) => { if (t > 0f) hitsRaw++; }; car.Bottomed += raw;
            while (t < s && car.transform.position.z - o.z < (rough ? FieldL - 6f : 190f))
            {
                yield return new WaitForFixedUpdate();
                float dt = Time.fixedDeltaTime; t += dt; if (t >= 0f && !went) { went = true; th = first = RollAudio.Thumps; }
                Vector3 lv = body.linearVelocity; float x = car.transform.position.x - o.x; lv.z = v; lv.x = Mathf.Lerp(lv.x, -x, 0.15f); body.linearVelocity = lv;
                float yaw = Mathf.DeltaAngle(0f, car.transform.eulerAngles.y); var av = body.angularVelocity; av.y = Mathf.Lerp(av.y, -yaw * Mathf.Deg2Rad * 3f, 0.3f);
                Vector3 lean = Vector3.Cross(car.transform.up, Vector3.up); if (lean.magnitude > 0.17f) { av.x = Mathf.Lerp(av.x, lean.x * 4f, 0.3f); av.z = Mathf.Lerp(av.z, lean.z * 4f, 0.3f); }   // (past 10 degrees)
                body.angularVelocity = av; tilt = Mathf.Max(tilt, Vector3.Angle(car.transform.up, Vector3.up));
                car.throttleInput = 0.3f;
                bool up = true; for (int i = 0; i < 4; i++) up &= !car.wheelContacts[i].grounded;
                if (t > 0f) { air = up ? air + dt : 0f; airMost = Mathf.Max(airMost, air); if (up) inAir += dt; dirtMost = Mathf.Max(dirtMost, roll.DirtGain); }
                if (went && RollAudio.Thumps != th)
                {
                    int n = RollAudio.Thumps - th; th = RollAudio.Thumps; if (n > 1) gapMin = 0f; else if (last > -1f) gapMin = Mathf.Min(gapMin, t - last); last = t;
                    if (air > 0.05f) airKnocks++; hardest = Mathf.Max(hardest, RollAudio.LastKnock); hits.Append($" {t:0.00}s/{RollAudio.LastKnock:0.0}");
                }
            }
            car.Bottomed -= raw;
            int k = RollAudio.Thumps - first; float ran = Mathf.Max(0.1f, t);
            Say($"    {k} knocks in {ran:0.0} s = {k / ran:0.00} a second, shortest pause {(gapMin > 90f ? "-" : gapMin.ToString("0.00") + " s")}, hardest {hardest:0.0} m/s; the car struck its stops {hitsRaw} times, was off the ground {inAir:0.0} s (longest {airMost:0.00} s); leaned {tilt:0} degrees at most; earth at most {Db(dirtMost)}; at (time / m/s):{hits}");
            Check(airKnocks == 0, "no knock in the air"); Check(gapMin >= RollAudio.KnockPause - 0.04f, "a pause between two knocks"); Check(k / ran <= 3f, "at most three a second");
            if (!rough) Check(k >= 1 && k <= 3 && airMost > 0.2f, "it flew, and its landing is heard");
        }

        // ---- SOUND MIX 2 (12-25): the tyres by their slip, the cameras' table, the gutted cabin, the LAB row ------------
        TireAudio tyres;
        float cruiseS, cruiseHeard, limitS, limitHeard, eng;
        static string K(Screech s) => $"{Db(s.scrub)} {Db(s.slide)} {Db(s.lockUp)} {Db(s.spin)}";
        AudioSource Snd(string name) { foreach (var s in car.GetComponentsInChildren<AudioSource>(true)) if (s.name == name) return s; return null; }

        IEnumerator Hear(string what, float s, Action drive, Action<float> each = null)
        {
            Say("--- " + what); Screech f = default, r = default; float next = 0f, loudest = 0f;
            for (float t = 0f; t < s; t += Time.deltaTime)
            {
                drive?.Invoke(); yield return null; each?.Invoke(t);
                float use = 0f, slide = 0f; foreach (var c in car.wheelContacts) { use = Mathf.Max(use, c.use); slide = Mathf.Max(slide, c.slide); }
                f.scrub = Mathf.Max(f.scrub, tyres.Front.scrub); f.slide = Mathf.Max(f.slide, tyres.Front.slide); f.lockUp = Mathf.Max(f.lockUp, tyres.Front.lockUp); f.spin = Mathf.Max(f.spin, tyres.Front.spin);
                r.scrub = Mathf.Max(r.scrub, tyres.Rear.scrub); r.slide = Mathf.Max(r.slide, tyres.Rear.slide); r.lockUp = Mathf.Max(r.lockUp, tyres.Rear.lockUp); r.spin = Mathf.Max(r.spin, tyres.Rear.spin);
                float l = Mathf.Sqrt(tyres.Front.Sum * tyres.Front.Sum + tyres.Rear.Sum * tyres.Rear.Sum); loudest = Mathf.Max(loudest, l);
                if (use < 0.6f && slide < 0.1f) { cruiseS += Time.deltaTime; if (l > 0.02f) cruiseHeard += Time.deltaTime; }
                if (use > 0.9f && car.speedKmh > 40f && RollAudio.RoadShare(car) > 0.9f) { limitS += Time.deltaTime; if (l > 0.02f) limitHeard += Time.deltaTime; }
                if (t >= next) { next += 2f; Say($"{t,6:0.0} s {car.speedKmh,5:0} km/h  gas {car.throttleInput:0.0} brake {car.brakeInput:0.0}  use {use:0.00} slide {slide,4:0.0}  engine {SoundTable.EngineNow,6:0.0}  road {Db(roll.RoadGain)} dirt {Db(roll.DirtGain)}  front scrub, slide, lock, spin {K(tyres.Front)}  rear {K(tyres.Rear)}"); }
            }
            int real = 0, all = 0; foreach (var a in FindObjectsByType<AudioSource>()) if (a.isPlaying) { all++; if (a.volume > 0.0005f) real++; }
            most = (f, r, loudest); Say($"    sources playing {all}, of them not at zero {real}"); Say("    loudest: front " + K(f) + "  rear " + K(r) + "  all " + Db(loudest));
        }
        (Screech f, Screech r, float all) most;

        IEnumerator Cameras(string what)
        {
            var was = ChaseCamera.Current; float hoodE = 0f, chaseE = 0f;
            foreach (ChaseCamera.View v in new[] { ChaseCamera.View.Chase, ChaseCamera.View.Close, ChaseCamera.View.Hood, ChaseCamera.View.Bumper, ChaseCamera.View.Roof, ChaseCamera.View.Cockpit })
            {
                ChaseCamera.PreviewView(v); for (float t = 0f; t < 1.2f; t += Time.deltaTime) { car.throttleInput = 1f; yield return null; }
                float ex = 0f, en = 0f, ink = 0f; foreach (var s in car.GetComponentsInChildren<AudioSource>(true)) if (s.name.Contains("aggress") || s.name.Contains("intake") || s.name.Contains("_on") || s.name.Contains("_off")) { if (s.name.Contains("aggress")) ex += s.volume * s.volume; else if (s.name.Contains("intake")) ink += s.volume * s.volume; else en += s.volume * s.volume; }
                if (v == ChaseCamera.View.Hood) hoodE = ex; if (v == ChaseCamera.View.Close) chaseE = ex;
                var lp = Snd("snd_roll_low") != null ? Snd("snd_roll_low").GetComponent<AudioLowPassFilter>() : null;
                Say($"    {what} {v,-8} place {SoundTable.Now,-8} weight {SoundTable.Weight}  {car.speedKmh,4:0} km/h  engine takes {Db(Mathf.Sqrt(en))} exhaust {Db(Mathf.Sqrt(ex))} intake {Db(Mathf.Sqrt(ink))}  heard {SoundTable.EngineNow:0.0}  road {Db(roll.RoadGain)}  wall {(lp != null && lp.enabled ? lp.cutoffFrequency.ToString("0") + " Hz" : "none")}");
                if (SoundTable.On) Check(SoundTable.Now.ToString() == v.ToString(), "the table's place follows the camera");
            }
            if (chaseE > 0f) Check(SoundTable.On ? hoodE < chaseE * 0.25f : Mathf.Abs(hoodE / chaseE - 1f) < 0.6f, SoundTable.On ? "the exhaust is far lower from the hood than from close behind" : "OLD: the same exhaust on the hood");
            ChaseCamera.PreviewView(was);
        }

        IEnumerator MixTwo(int venue)
        {
            Prime(venue); Say("=== SOUND MIX 2 on " + TrackCatalog.At(venue).name); placeId = TrackCatalog.At(venue).id;
            SceneManager.LoadScene(TrackCatalog.SceneIndex(venue)); yield return Secs(2f);
            for (float e = Time.realtimeSinceStartup + 90f; Time.realtimeSinceStartup < e && (PlayerCarInput.Active == null || !PlayerCarInput.Active.inputEnabled);) yield return null;
            var input = PlayerCarInput.Active; car = input != null ? input.Car : null; Check(car != null, "the player's car stands there"); if (car == null) yield break;
            input.inputEnabled = false; input.enabled = false; car.allowReverse = false; roll = car.GetComponent<RollAudio>(); tyres = car.GetComponent<TireAudio>();
            Check(SoundTable.On, "the row is on by default"); Check(tyres != null && roll != null, "tyres and roll are there (" + car.activeSpec.name + ", " + EngineVoiceLibrary.Resolve(car.activeSpec) + ", weight stage " + car.activeTune.weight + ")");
            var path = FindAnyObjectByType<TrackPath>(); var old = car.GetComponent<AIDriver>(); if (old != null) Destroy(old); yield return null;
            yield return Hear("a burnout from the line", 3f, () => { car.throttleInput = 1f; car.brakeInput = 0f; });
            Say("    (spin heard: " + (most.f.spin + most.r.spin > 0.02f) + ")");
            foreach (var n in new[] { "snd_scr_scrub_front", "snd_scr_slide_front", "snd_scr_lock_front", "snd_scr_scrub_rear", "snd_scr_slide_rear", "snd_scr_lock_rear" }) { var s = Snd(n); Check(s != null && s.clip != null && s.clip.name.StartsWith("scr_") && s.isPlaying && s.outputAudioMixerGroup != null, n + " plays the pack's " + (s != null && s.clip != null ? s.clip.name : "nothing")); }
            var ai = car.gameObject.AddComponent<AIDriver>(); ai.path = path; ai.skill = 1f; ai.ReseedPath();
            yield return Hear("the race AI at its hardest", 60f, null);
            Say($"    {limitS:0.0} s near the limit on the road, heard in {limitHeard:0.0}; {cruiseS:0.0} s far from it, heard in {cruiseHeard:0.0}");
            Check(limitS < 1f || limitHeard > 0.85f * limitS, "near the limit the tyres are heard"); Check(cruiseHeard < 0.1f * cruiseS + 0.5f, "far from it they are not");
            yield return Cameras("stock"); var spec = car.activeSpec; car.ApplySpec(spec, new CarTune.Stages { weight = 1 }); yield return Cameras("gutted 1"); car.ApplySpec(spec, new CarTune.Stages { weight = 4 }); yield return Cameras("gutted 4"); car.ApplySpec(spec, new CarTune.Stages());
            SoundTable.On = false; yield return Cameras("OLD"); float gone = 0f; foreach (var s in car.GetComponentsInChildren<AudioSource>(true)) if (s.name.StartsWith("snd_scr_")) gone = Mathf.Max(gone, s.volume); Check(gone == 0f, "OLD: the new screech is silent"); SoundTable.On = true;
            Destroy(ai); yield return null;
            int wp = Mathf.Min(40, path.Count - 2);
            void Put(float kmh) { Vector3 p = path.GetPoint(wp), f = Vector3.ProjectOnPlane(path.GetPoint(wp + 1) - p, Vector3.up).normalized; car.ResetTo(p, Quaternion.LookRotation(f)); car.GetComponent<Rigidbody>().linearVelocity = f * (kmh / 3.6f); }
            Put(90f); car.steerInput = 0f; yield return Hear("full brakes from 90 km/h", 3f, () => { car.throttleInput = 0f; car.brakeInput = 1f; });
            Check(most.f.lockUp + most.r.lockUp + most.f.scrub + most.r.scrub > 0.02f, "hard braking is heard");
            Put(70f); yield return Hear("the handbrake in a turn at 70 km/h", 3f, () => { car.throttleInput = 0f; car.brakeInput = 0f; car.steerInput = 0.6f; car.handbrakeInput = true; });
            Check(most.r.lockUp + most.r.slide > 0.05f, "the rear tyres are heard"); car.handbrakeInput = false; car.steerInput = 0f;
        }

        // ---- THE LEVELS, SOURCE BY SOURCE -------------------------------------------------------------------------------
        // What the mix is judged by, in the running game: the player's car held at one speed on a flat pad high over the stage
        // (the same gear, revs and ground for every camera), every loop's loudness reckoned from its clip, its volume, its distance
        // and the cabin's walls. The engine's own filters, the mixer and the ear's space are not in it: compare rows, not absolutes.
        static SoundsJudge.Part PartOf(AudioSource s)
        {
            string n = s.name;
            if (n.StartsWith("snd_scr_") || n == "snd_skid") return SoundsJudge.Part.Screech;
            if (n == "snd_roll_dirt") return SoundsJudge.Part.Ground;
            if (n.StartsWith("snd_roll")) { var lp = s.GetComponent<AudioLowPassFilter>(); return lp != null && lp.enabled && lp.cutoffFrequency < 300f ? SoundsJudge.Part.Drone : SoundsJudge.Part.Road; }
            if (n.StartsWith("snd_wind")) return SoundsJudge.Part.Wind;
            if (n.StartsWith("snd_turbo") || n.StartsWith("snd_blower")) return SoundsJudge.Part.Turbo;
            if (n.Contains("aggress") || n == "snd_crackle") return SoundsJudge.Part.Exhaust;
            if (n.Contains("intake")) return SoundsJudge.Part.Intake;
            return s.transform.parent != null && s.transform.parent.name.StartsWith("snd_") ? SoundsJudge.Part.Engine : SoundsJudge.Part.Rest;
        }

        // (clips that give no data, the music's for one: it stays compressed in memory. Its voice counts all the same, at -16 LUFS)
        readonly HashSet<AudioClip> mute = new HashSet<AudioClip>();
        float HeardOrGuessed(AudioSource s) { float p = Heard(s); return p <= 0f && mute.Contains(s.clip) ? Mathf.Pow(s.volume * Fall(s), 2f) * 0.0295f : p; }

        float Heard(AudioSource s)
        {
            if (s == null || s.clip == null || s.volume <= 0f || !s.isPlaying) return 0f;
            var lp = s.GetComponent<AudioLowPassFilter>();
            return Mathf.Pow(s.volume * Fall(s), 2f) * Power(s.clip, lp != null && lp.enabled ? SoundsJudge.CutOf(lp.cutoffFrequency / Mathf.Max(0.2f, s.pitch)) : 99);
        }
        float Fall(AudioSource s)
        {
            float d = Vector3.Distance(s.transform.position, ear.position), far = s.rolloffMode == AudioRolloffMode.Linear ? 1f - Mathf.InverseLerp(s.minDistance, s.maxDistance, d) : Mathf.Min(1f, s.minDistance / Mathf.Max(0.01f, d));
            return Mathf.Lerp(1f, far, s.spatialBlend);
        }
        void Listen() { ear = car.transform; foreach (var l in FindObjectsByType<AudioListener>()) if (l.isActiveAndEnabled) { ear = l.transform; break; } }

        readonly List<SoundsJudge.Row> rows = new List<SoundsJudge.Row>();
        readonly Dictionary<string, float> lever = new Dictionary<string, float>(), leverOld = new Dictionary<string, float>();
        int asked = -1, lostVoices;
        float hold;   // km/h the car is held at along the pad, 0 = it is free

        void FixedUpdate()
        {
            if (hold <= 0f || car == null || car.Body == null) return;
            var b = car.Body; Vector3 v = b.linearVelocity; v.z = hold / 3.6f; v.x *= 0.8f; b.linearVelocity = v;
            var a = b.angularVelocity; a.y = Mathf.Lerp(a.y, -Mathf.DeltaAngle(0f, car.transform.eulerAngles.y) * Mathf.Deg2Rad * 3f, 0.3f); b.angularVelocity = a;
        }

        static GameObject Pad(Vector3 at, int layer)
        {
            var go = new GameObject("SoundsRunPad") { layer = layer }; go.transform.position = at + Vector3.down * 0.5f;
            go.AddComponent<BoxCollider>().size = new Vector3(400f, 1f, 460f); return go;
        }

        // ---- does anything play twice? The same clip on two sources of one owner; "in step" = as loud, as fast and at the same place in it
        readonly SortedDictionary<string, (int seen, int step, string at)> twice = new SortedDictionary<string, (int seen, int step, string at)>();
        void Twice(IEnumerable<AudioSource> all, string where)
        {
            var by = new Dictionary<(string, AudioClip), List<AudioSource>>();
            foreach (var a in all) if (a != null && a.isPlaying && a.clip != null && a.volume > 0.001f) { var c = a.GetComponentInParent<CarController>(); var k = (c == null ? "scene" : c == car ? "own car" : "rival " + c.name, a.clip); if (!by.TryGetValue(k, out var l)) by[k] = l = new List<AudioSource>(); l.Add(a); }
            foreach (var g in by) for (int i = 1; i < g.Value.Count; i++)
            {
                AudioSource x = g.Value[0], y = g.Value[i]; bool step = Mathf.Abs(x.time - y.time) < 0.08f && Mathf.Abs(x.pitch - y.pitch) < 0.01f * Mathf.Abs(x.pitch) && Mathf.Abs(Db20(x.volume) - Db20(y.volume)) < 6f && Vector3.Distance(x.transform.position, y.transform.position) < 6f;
                string k = g.Key.Item1 + ": " + g.Key.Item2.name + " on " + x.name + " and " + y.name; twice.TryGetValue(k, out var t); twice[k] = (t.seen + 1, t.step + (step ? 1 : 0), t.at ?? where);
            }
        }
        static float Db20(float v) => 20f * Mathf.Log10(Mathf.Max(1e-4f, v));
        void SayTwice()
        {
            int step = 0; Say("--- the same clip on two sources of one owner: " + twice.Count + " pairs"); foreach (var t in twice) { if (t.Value.step > 2) step++; Say($"    {(t.Value.step > 2 ? "IN STEP" : "apart  ")} {t.Key}: seen {t.Value.seen} times, in step {t.Value.step}, first at {t.Value.at}"); }
            Check(step == 0, "no sound plays twice in step (" + step + " pairs)");
        }
        void Single(string where)
        {
            int ears = 0; foreach (var l in FindObjectsByType<AudioListener>()) if (l.isActiveAndEnabled) ears++;
            var names = new Dictionary<string, int>(); foreach (var a in car.GetComponentsInChildren<AudioSource>(true)) { string n = (a.transform.parent != null ? a.transform.parent.name + "/" : "") + a.name; names[n] = names.TryGetValue(n, out int k) ? k + 1 : 1; }
            var more = new StringBuilder(); foreach (var n in names) if (n.Value > 1) more.Append(n.Key + " x" + n.Value + ", ");
            Check(ears == 1, where + ": one ear (" + ears + ")"); Check(car.GetComponentsInChildren<EngineAudio>(true).Length <= 1 && car.GetComponentsInChildren<RollAudio>(true).Length == 1 && car.GetComponentsInChildren<TireAudio>(true).Length == 1, where + ": one engine sound, one rolling, one tire sound on the car");
            Say("    sources of the same name on the car: " + (more.Length > 0 ? more.ToString() : "none"));
        }

        int weightNow;
        /// <summary>One line of the table: from the pad's end at a speed, 1.7 s to settle, then measured. "free" lets go of the car as it begins.</summary>
        IEnumerator Level(string what, GameObject pad, (string view, int weight, bool now, bool was142) f, float kmh, float s, bool free, Action settle, Action drive)
        {
            SoundTable.On = f.now; SoundTable.CornerOn = !f.was142; ChaseCamera.PreviewView((ChaseCamera.View)Enum.Parse(typeof(ChaseCamera.View), f.view));
            if (f.weight != weightNow) { weightNow = f.weight; car.ApplySpec(car.activeSpec, new CarTune.Stages { weight = f.weight }); }
            car.throttleInput = car.brakeInput = car.steerInput = 0f; car.handbrakeInput = false;
            car.TeleportTo(pad.transform.position + new Vector3(0f, 1.3f, -200f), Quaternion.identity); hold = kmh; car.manualMode = true;
            int gear = car.GearForSpeed(kmh / 3.6f); if (what == SoundsJudge.Cruise) gear = Mathf.Min(gear + 2, car.gearRatios.Length); car.ShiftTo(gear);
            for (float t = 0f; t < 1.7f; t += Time.deltaTime) { settle(); yield return null; }
            Listen(); var r = new SoundsJudge.Row { what = what, view = f.view, weight = f.weight, now = f.now, was142 = f.was142 }; const int P = (int)SoundsJudge.Part.COUNT;
            var loops = car.GetComponentsInChildren<AudioSource>(true); var sum = new double[P]; var one = new float[P]; float time = 0f;
            if (free) hold = 0f;
            while (time < s)
            {
                drive(); yield return null; float dt = Time.deltaTime; time += dt; r.kmh += car.speedKmh * dt; r.rpm += car.currentRPM * dt; r.says += SoundTable.EngineNow * dt; r.brake = Mathf.Max(r.brake, car.brakeInput);
                foreach (var c in car.wheelContacts) { r.use = Mathf.Max(r.use, c.use); r.slide = Mathf.Max(r.slide, c.slide); }
                Array.Clear(one, 0, P); foreach (var a in loops) if (a != null && (a.loop || a.name == "snd_crackle")) one[(int)PartOf(a)] += Heard(a);
                Twice(loops, what + ", " + f.view + (f.was142 ? ", 142" : f.now ? "" : ", old"));
                for (int i = 0; i < P; i++) { sum[i] += one[i] * dt; r.most[i] = Mathf.Max(r.most[i], one[i]); }
            }
            for (int i = 0; i < P; i++) r.mean[i] = (float)(sum[i] / time);
            r.kmh /= time; r.rpm /= time; r.says /= time; hold = 0f; rows.Add(r); Say(SoundsJudge.Line(r));
        }

        IEnumerator Ready(int venue, string what)
        {
            Say("=== " + what + ", " + TrackCatalog.At(venue).name); placeId = TrackCatalog.At(venue).id; car = null; ear = null; hold = 0f; weightNow = 0;
            SceneManager.LoadScene(TrackCatalog.SceneIndex(venue)); yield return Secs(2f);
            for (float e = Time.realtimeSinceStartup + 120f; Time.realtimeSinceStartup < e && (PlayerCarInput.Active == null || !PlayerCarInput.Active.inputEnabled);) yield return null;
            var input = PlayerCarInput.Active; car = input != null ? input.Car : null; Check(car != null, "the player's car stands there"); if (car == null) yield break;
            input.inputEnabled = false; input.enabled = false; car.allowReverse = false; roll = car.GetComponent<RollAudio>(); tyres = car.GetComponent<TireAudio>(); var ai = car.GetComponent<AIDriver>(); if (ai != null) Destroy(ai);
            Say($"    {car.activeSpec.name}, engine {EngineVoiceLibrary.Resolve(car.activeSpec)}"); Check(roll != null && tyres != null, "it has its tires' voices"); if (roll != null && tyres != null) Single(what);
        }

        IEnumerator Levels(int venue)
        {
            Prime(venue); RaceHandoff.CarSpecId = Known("nismo_skyline_gt_r_r_tune__r34___99", RaceHandoff.CarSpecId);   // (the car of the reckoned table)
            Check(SoundTable.On, "the LAB row SOUND MIX 2 is on by default");
            yield return Ready(venue, "THE LEVELS, high over the stage"); if (car == null || roll == null) yield break;
            Vector3 up = car.transform.position + Vector3.up * 400f; var road = Pad(up, car.roadLayer); var dirt = Pad(up + Vector3.right * 500f, 0); Say(SoundsJudge.Head());
            const string Close = SoundsJudge.Close, Chase = SoundsJudge.Chase, Hood = SoundsJudge.Hood, Seat = SoundsJudge.Seat;
            var views = new (string, int, bool, bool)[] { (Close, 0, true, false), (Chase, 0, true, false), (Hood, 0, true, false), (Seat, 0, true, false), (Close, 0, false, false), (Hood, 0, false, false), (Seat, 0, false, false) };
            var gut = new (string, int, bool, bool)[] { (Seat, 1, true, false), (Seat, 3, true, false), (Seat, 4, true, false) };
            // the corners three times: new, PC142's tires, PC141
            var three = new List<(string, int, bool, bool)>(views) { (Chase, 0, false, false), (Close, 0, true, true), (Chase, 0, true, true), (Hood, 0, true, true), (Seat, 0, true, true) };
            Action Foot(float gas, float steer) => () => { car.throttleInput = gas; car.brakeInput = 0f; car.steerInput = steer; };
            // his first remark first: a hard corner with no foot on the brake
            foreach (var f in three) yield return Level(SoundsJudge.CornerGas, road, f, 85f, 2.0f, true, Foot(0.4f, 0f), Foot(0.8f, 1f));
            foreach (var f in three) yield return Level(SoundsJudge.CornerLight, road, f, 85f, 2.0f, true, Foot(0.3f, 0f), Foot(0.25f, 1f));
            foreach (var f in views) yield return Level(SoundsJudge.Full, road, f, 110f, 1.4f, false, Foot(1f, 0f), Foot(1f, 0f));
            foreach (var f in views) yield return Level(SoundsJudge.Dirt, dirt, f, 72f, 1.4f, false, Foot(1f, 0f), Foot(1f, 0f));
            foreach (var f in views) yield return Level(SoundsJudge.DirtLight, dirt, f, 72f, 1.4f, false, Foot(0.3f, 0f), Foot(0.3f, 0f));
            int lv = RollAudio.Levers, pulls = 0; var pull = PackSounds.Of(PackSounds.ClassOf(car), "pull");
            foreach (var f in new (string view, int weight, bool now, bool was142)[] { (Close, 0, true, false), (Hood, 0, true, false), (Seat, 0, true, false), (Close, 0, false, false), (Hood, 0, false, false), (Seat, 0, false, false), (Close, 0, true, true), (Hood, 0, true, true), (Seat, 0, true, true) })
            {
                yield return Level(SoundsJudge.Hand, road, f, 70f, 1.6f, true, Foot(0.3f, 0f), () => { car.throttleInput = 0f; car.brakeInput = 0f; car.steerInput = 0.6f; car.handbrakeInput = true; }); pulls++;
                var shots = Snd("snd_roll_shots"); float g = (f.now ? SoundTable.Gain(SoundTable.Src.Lever) : f.view == Seat ? 0.75f : 0.4f) * (shots != null ? Fall(shots) : 1f);
                (f.now ? lever : leverOld)[f.view] = pull != null ? g * g * Power(pull) : 0f;
            }
            car.handbrakeInput = false; Say($"the lever's pull ({(pull != null ? pull.name : "no clip")}): close {SoundsJudge.N(lever[Close])}, hood {SoundsJudge.N(lever[Hood])}, seat {SoundsJudge.N(lever[Seat])}; OLD {SoundsJudge.N(leverOld[Close])}, {SoundsJudge.N(leverOld[Hood])}, {SoundsJudge.N(leverOld[Seat])}");
            Check(RollAudio.Levers - lv >= pulls, "the lever played each time (" + (RollAudio.Levers - lv) + " of " + pulls + ")");
            foreach (var f in views) yield return Level(SoundsJudge.Cruise, road, f, 97f, 1.4f, false, Foot(0.3f, 0f), Foot(0.3f, 0f));
            foreach (var f in gut) { yield return Level(SoundsJudge.Cruise, road, f, 97f, 1.4f, false, Foot(0.3f, 0f), Foot(0.3f, 0f)); yield return Level(SoundsJudge.Full, road, f, 110f, 1.4f, false, Foot(1f, 0f), Foot(1f, 0f)); }
            SoundTable.On = SoundTable.CornerOn = true; Destroy(road); Destroy(dirt);
            File.WriteAllText(Out + "/levels.csv", SoundsJudge.Csv(rows)); Say("--- the owner's points");
            foreach (var p in SoundsJudge.Points(rows, lever)) Check(p.Key, p.Value);
            SayTwice(); WriteForHim();   // (already here: what comes after can break off)
        }

        static string Known(string id, string or) { foreach (var c in CarCatalog.All) if (c.id == id) return id; return or; }

        // ---- the worst place: seven rivals, traffic, rain, the player in the car with the most engine takes
        IEnumerator Crowd(int venue)
        {
            Prime(venue); RaceHandoff.CarSpecId = Known("mazda_rx_7_type_rs__fd___98", RaceHandoff.CarSpecId); RaceHandoff.WeatherOverride = (int)Weather.Rain;
            CarSpec mine = null; foreach (var c in CarCatalog.All) if (c.id == RaceHandoff.CarSpecId) mine = c;
            UnityEngine.Random.InitState(1225); Check(ArcadeMode.FillField(mine, RaceField.MaxFor(TrackCatalog.At(venue)) - 1), "seven rivals are drawn");
            SoundTable.On = true; ChaseCamera.PreviewView(ChaseCamera.View.Close); yield return Ready(venue, "THE CROWDED RACE, rain"); if (car == null) yield break;
            var ai = car.gameObject.AddComponent<AIDriver>(); ai.path = FindAnyObjectByType<TrackPath>(); ai.skill = 1f; ai.ReseedPath(); car.manualMode = false; twice.Clear();
            var worst = new List<SoundsJudge.Voice>(); int most = 0; float at = 0f, next = 0f;
            for (float t = 0f; t < 45f; t += Time.deltaTime)
            {
                yield return null; if (t < next) continue; next = t + 0.25f; Listen();
                var now = new List<SoundsJudge.Voice>(); var every = FindObjectsByType<AudioSource>(); Twice(every, "the crowded race");
                foreach (var s in every)
                    if (s.isPlaying && s.clip != null && s.volume > 0.0005f) { float p = HeardOrGuessed(s); if (p > 1e-9f) now.Add(new SoundsJudge.Voice { who = Whose(s), name = s.name, priority = s.priority, loud = p }); }
                if (now.Count > most) { most = now.Count; worst = now; at = t; }
            }
            var by = new SortedDictionary<string, int>(); foreach (var v in worst) by[v.who] = by.TryGetValue(v.who, out int n) ? n + 1 : 1;
            var gone = SoundsJudge.GivenUp(worst, SoundsJudge.Voices); asked = most; lostVoices = gone.Count;
            var list = new StringBuilder(); foreach (var k in by) list.Append(k.Key + " " + k.Value + ", ");
            Say($"    {FindObjectsByType<CarController>().Length} cars; the most sounds at once: {most} of {SoundsJudge.Voices} voices, {at:0} s after the start: {list}without a voice {gone.Count}");
            foreach (var v in gone) Say($"        gives up: {v.who} {v.name}, priority {v.priority}, {SoundsJudge.N(v.loud)}");
            Check(most > 20, "the race was full of sound"); Check(!gone.Exists(v => v.who == "own engine" || v.who == "own tires" || v.who == "music"), "the player's engine, his tires and the music keep their voices (of the engine " + worst.FindAll(v => v.who == "own engine").Count + ", tires " + worst.FindAll(v => v.who == "own tires").Count + ", music " + worst.FindAll(v => v.who == "music").Count + " asked)");
            Destroy(ai);
        }

        string Whose(AudioSource s)
        {
            var c = s.GetComponentInParent<CarController>(); string n = s.name;
            if (c == car && c != null) { var p = PartOf(s); return p == SoundsJudge.Part.Screech ? "own tires" : p <= SoundsJudge.Part.Turbo ? "own engine" : "own car's rest"; }
            return c != null ? "rivals" : n.StartsWith("snd_traffic") ? "traffic" : n.Contains("rain") || n.Contains("hiss") || n.Contains("puddle") ? "rain" : s.priority <= 1 || n.IndexOf("music", StringComparison.OrdinalIgnoreCase) >= 0 ? "music" : "the rest";
        }

        void WriteForHim()
        {
            var t = SoundsJudge.ForHim(rows, lever, leverOld, asked, lostVoices);
            File.WriteAllText(Out + "/for_him.html", SoundsJudge.Html(t, "Sound mix, measured in the running game", "0 dB = as loud as the engine with its exhaust. -10 dB sounds about half as loud. Measured from the volumes the game sets, not with a microphone: nobody has listened to it yet."));
            Say("--- the table for him (for_him.html)"); foreach (var l in SoundsJudge.Text(t).Split('\n')) if (l.Length > 0) Say("    " + l);
        }

        // ---- the pause menu and the replay ----------------------------------------------------------------------
        List<AudioSource> Mine()
        {
            var l = new List<AudioSource>();
            foreach (var s in car.GetComponentsInChildren<AudioSource>(true)) if (s.name.StartsWith("snd_roll")) l.Add(s);
            for (int i = 0; i < 3; i++) { var s = TrafficRoll.Source(i, out _); if (s != null) l.Add(s); }
            return l;
        }

        IEnumerator Stops()
        {
            Say("--- the pause menu, the replay");
            var path = FindAnyObjectByType<TrackPath>(); int wp = Mathf.Min(40, path.Count - 2); Vector3 p = path.GetPoint(wp), f = Vector3.ProjectOnPlane(path.GetPoint(wp + 1) - p, Vector3.up).normalized;
            car.ResetTo(p, Quaternion.LookRotation(f)); yield return Secs(1f);
            var ai = car.gameObject.AddComponent<AIDriver>(); ai.path = path; ai.skill = 0.6f; ai.ReseedPath();
            yield return Secs(9f);
            Say($"    driving at {car.speedKmh:0} km/h: road {Db(roll.RoadGain)}"); Check(roll.RoadGain > 0.01f, "the tyres are heard before the pause");
            var menu = FindAnyObjectByType<PauseMenu>(); var set = typeof(PauseMenu).GetMethod("SetOpen", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            Check(menu != null && set != null, "the pause menu is there");
            if (menu != null && set != null)
            {
                set.Invoke(menu, new object[] { true }); yield return null; yield return null;
                var mine = Mine(); var at = mine.ConvertAll(x => x.timeSamples); int th = RollAudio.Thumps, st = RollAudio.Stones, lv = RollAudio.Levers, he = TrafficRoll.Heard;
                yield return Secs(1f);
                int moved = 0; for (int i = 0; i < mine.Count; i++) if (mine[i] != null && mine[i].timeSamples != at[i]) moved++;
                Check(PauseMenu.IsOpen && AudioListener.pause && moved == 0, $"the pause menu: all {mine.Count} new sources stand still ({moved} moved)");
                Check(th == RollAudio.Thumps && st == RollAudio.Stones && lv == RollAudio.Levers && he == TrafficRoll.Heard, "and nothing new begins");
                set.Invoke(menu, new object[] { false }); yield return Secs(0.6f);
                Check(!AudioListener.pause && roll.RoadGain > 0.01f, "after it the tyres go on");
            }
            var rr = RaceReplay.Instance; Destroy(ai);
            if (rr != null && rr.Available)
            {
                rr.Begin(); yield return Secs(1.5f);
                int th = RollAudio.Thumps, st = RollAudio.Stones, lv = RollAudio.Levers, he = TrafficRoll.Heard; float most = 0f;
                for (float t = 0f; t < 4f; t += Time.unscaledDeltaTime) { yield return null; foreach (var s in Mine()) if (s.loop) most = Mathf.Max(most, s.volume); }
                Check(RaceReplay.Playing && most <= 0f, $"a replay: every new loop is silent (loudest {most:0.0000})");
                Check(th == RollAudio.Thumps && st == RollAudio.Stones && lv == RollAudio.Levers && he == TrafficRoll.Heard, "and nothing new begins");
                rr.End(); yield return null;
            }
            else Check(false, "a replay can be played");
        }
    }
}
