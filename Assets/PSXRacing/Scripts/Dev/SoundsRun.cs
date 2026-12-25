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
            foreach (LogType l in Enum.GetValues(typeof(LogType))) Application.SetStackTraceLogType(l, StackTraceLogType.None);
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
            if (mix == "2") yield return Levels(Venues[0]);
            if (mix == "1" || mix == "2") yield return MixTwo(Venues[0]);
            else for (int i = 0; i < Venues.Length; i++) yield return Drive(Venues[i], i == 0);
            Say(failures == 0 ? "SOUNDS CHECK OK" : "SOUNDS CHECK FAILED (" + failures + ")");
#if UNITY_EDITOR
            UnityEditor.EditorApplication.Exit(failures == 0 ? 0 : 1);
#endif
        }

        // an exception ends a coroutine without a word: said here, and the run ends by itself instead of standing there
        static float quiet; static int threw;
        void OnEnable() { quiet = 0f; threw = 0; Application.logMessageReceived += Threw; }
        void OnDisable() { Application.logMessageReceived -= Threw; }
        static void Threw(string what, string stack, LogType t) { if (t == LogType.Exception && threw++ < 5) Check(false, "an exception: " + what); }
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
            int ch = c.channels, n = Mathf.Min(c.samples, c.frequency * 4); var x = new float[n * ch]; double sum = 0;
            if (!c.GetData(x, 0)) { Say("    no data of " + c.name); return power[(c, cut)] = 0f; }
            double fs = c.frequency, K = Math.Tan(Math.PI * 1681.974450955533 / fs), Vh = Math.Pow(10, 3.999843853973347 / 20), Vb = Math.Pow(Vh, 0.4996667741545416), Q = 0.7071752369554196, a0 = 1 + K / Q + K * K;
            double b0 = (Vh + Vb * K / Q + K * K) / a0, b1 = 2 * (K * K - Vh) / a0, b2 = (Vh - Vb * K / Q + K * K) / a0, a1 = 2 * (K * K - 1) / a0, a2 = (1 - K / Q + K * K) / a0;
            double k2 = Math.Tan(Math.PI * 38.13547087602444 / fs), q2 = 0.5003270373238773, d0 = 1 + k2 / q2 + k2 * k2, c1 = 2 * (k2 * k2 - 1) / d0, c2 = (1 - k2 / q2 + k2 * k2) / d0;
            if (cut < 99)
            {
                double w = Math.Min(3.0, 2 * Math.PI * 200 * Math.Pow(1.12, cut) / fs), al = Math.Sin(w) / 1.6, cw = Math.Cos(w), g0 = 1 + al, g = (1 - cw) / 2 / g0, h1 = -2 * cw / g0, h2 = (1 - al) / g0;
                for (int o = 0; o < ch; o++)
                {
                    double x1 = 0, x2 = 0, y1 = 0, y2 = 0;
                    for (int i = 0; i < n; i++) { double v = x[i * ch + o], y = g * (v + 2 * x1 + x2) - h1 * y1 - h2 * y2; x2 = x1; x1 = v; y2 = y1; y1 = y; x[i * ch + o] = (float)y; }
                }
            }
            for (int o = 0; o < ch; o++)
            {
                double x1 = 0, x2 = 0, y1 = 0, y2 = 0, z1 = 0, z2 = 0;
                for (int i = 0; i < n; i++)
                {
                    double v = x[i * ch + o], y = b0 * v + b1 * x1 + b2 * x2 - a1 * y1 - a2 * y2, z = y - 2 * y1 + y2 - c1 * z1 - c2 * z2;
                    x2 = x1; x1 = v; y2 = y1; y1 = y; z2 = z1; z1 = z; sum += z * z;
                }
            }
            return power[(c, cut)] = (float)(sum / n);
        }

        float Loud(AudioSource s)
        {
            if (s == null || s.clip == null || s.volume <= 0f || !s.isActiveAndEnabled) return 0f;
            float d = Vector3.Distance(s.transform.position, ear.position), far = s.rolloffMode == AudioRolloffMode.Linear ? 1f - Mathf.InverseLerp(s.minDistance, s.maxDistance, d) : Mathf.Min(1f, s.minDistance / Mathf.Max(0.01f, d));
            float v = s.volume * Mathf.Lerp(1f, far, s.spatialBlend);
            return v * v * Power(s.clip);
        }
        static float Lufs(float p) => p <= 1e-9f ? -90f : -0.691f + 10f * Mathf.Log10(p);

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
        enum Part { Engine, Exhaust, Intake, Turbo, Screech, Road, Ground, Drone, Wind, Rest, COUNT }
        static Part PartOf(AudioSource s)
        {
            string n = s.name;
            if (n.StartsWith("snd_scr_") || n == "snd_skid") return Part.Screech;
            if (n == "snd_roll_dirt") return Part.Ground;
            if (n.StartsWith("snd_roll")) { var lp = s.GetComponent<AudioLowPassFilter>(); return lp != null && lp.enabled && lp.cutoffFrequency < 300f ? Part.Drone : Part.Road; }
            if (n.StartsWith("snd_wind")) return Part.Wind;
            if (n.StartsWith("snd_turbo") || n.StartsWith("snd_blower")) return Part.Turbo;
            if (n.Contains("aggress") || n == "snd_crackle") return Part.Exhaust;
            if (n.Contains("intake")) return Part.Intake;
            return s.transform.parent != null && s.transform.parent.name.StartsWith("snd_") ? Part.Engine : Part.Rest;
        }

        float Heard(AudioSource s)
        {
            if (s == null || s.clip == null || s.volume <= 0f || !s.isPlaying) return 0f;
            var lp = s.GetComponent<AudioLowPassFilter>(); int cut = 99;
            if (lp != null && lp.enabled && lp.cutoffFrequency < 18000f) cut = Mathf.RoundToInt(Mathf.Log(Mathf.Max(200f, lp.cutoffFrequency / Mathf.Max(0.2f, s.pitch)) / 200f, 1.12f));
            return Mathf.Pow(s.volume * Fall(s), 2f) * Power(s.clip, cut);
        }
        float Fall(AudioSource s)
        {
            float d = Vector3.Distance(s.transform.position, ear.position), far = s.rolloffMode == AudioRolloffMode.Linear ? 1f - Mathf.InverseLerp(s.minDistance, s.maxDistance, d) : Mathf.Min(1f, s.minDistance / Mathf.Max(0.01f, d));
            return Mathf.Lerp(1f, far, s.spatialBlend);
        }

        sealed class Row
        {
            public string what; public ChaseCamera.View view; public int weight; public bool now; public float kmh, rpm, use, slide, says; public int voices, given;
            public readonly float[] mean = new float[(int)Part.COUNT], most = new float[(int)Part.COUNT];
            public float P(Part p) => mean[(int)p];
            /// <summary>Engine and exhaust, what the road is held under.</summary>
            public float Motor => P(Part.Engine) + P(Part.Exhaust);
            public float Outside => P(Part.Exhaust) + P(Part.Road) + P(Part.Ground) + P(Part.Wind) + P(Part.Turbo);
            public float All { get { float a = 0f; foreach (var m in mean) a += m; return a; } }
        }
        readonly List<Row> rows = new List<Row>();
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

        int weightNow;
        /// <summary>One line of the table: from the pad's end at a speed, 1.7 s to settle, then measured. "free" lets go of the car as it begins.</summary>
        IEnumerator Level(string what, GameObject pad, ChaseCamera.View v, int weight, bool now, float kmh, float s, bool free, Action settle, Action drive)
        {
            SoundTable.On = now; ChaseCamera.PreviewView(v);
            if (weight != weightNow) { weightNow = weight; car.ApplySpec(car.activeSpec, new CarTune.Stages { weight = weight }); }
            car.throttleInput = car.brakeInput = car.steerInput = 0f; car.handbrakeInput = false;
            car.TeleportTo(pad.transform.position + new Vector3(0f, 1.3f, -200f), Quaternion.identity); hold = kmh;
            for (float t = 0f; t < 1.7f; t += Time.deltaTime) { settle(); yield return null; }
            var l = FindAnyObjectByType<AudioListener>(); ear = l != null ? l.transform : car.transform;
            var r = new Row { what = what, view = v, weight = weight, now = now }; var loops = car.GetComponentsInChildren<AudioSource>(true); var sum = new double[(int)Part.COUNT]; float time = 0f;
            if (free) hold = 0f;
            while (time < s)
            {
                drive(); yield return null; float dt = Time.deltaTime; time += dt; r.kmh += car.speedKmh * dt; r.rpm += car.currentRPM * dt; r.says += SoundTable.EngineNow * dt;
                foreach (var c in car.wheelContacts) { r.use = Mathf.Max(r.use, c.use); r.slide = Mathf.Max(r.slide, c.slide); }
                var one = new float[(int)Part.COUNT]; foreach (var a in loops) if (a != null && (a.loop || a.name == "snd_crackle")) one[(int)PartOf(a)] += Heard(a);
                for (int i = 0; i < one.Length; i++) { sum[i] += one[i] * dt; r.most[i] = Mathf.Max(r.most[i], one[i]); }
            }
            for (int i = 0; i < sum.Length; i++) r.mean[i] = (float)(sum[i] / time);
            r.kmh /= time; r.rpm /= time; r.says /= time;
            foreach (var a in FindObjectsByType<AudioSource>()) if (a.isPlaying && a.volume > 0.0005f) { r.voices++; if (a.isVirtual) r.given++; }
            hold = 0f; rows.Add(r); Say(Line(r));
        }

        static string N(float p) { float l = Lufs(p); return l < -60f ? "    - " : l.ToString("0.0", Inv).PadLeft(6); }
        static string Line(Row r)
        {
            var b = new StringBuilder($"{r.what,-22} {r.view,-8}{(r.weight > 0 ? "gut " + r.weight : "stock"),-6}{(r.now ? "new" : "OLD"),-4}{r.kmh,4:0} km/h {r.rpm,5:0} ");
            for (int i = 0; i < r.mean.Length; i++) b.Append(N(r.mean[i])).Append(' ');
            return b.Append($"| motor {N(r.Motor)}  all {N(r.All)}  road+ground under motor {Lufs(r.Motor) - Lufs(r.P(Part.Road) + r.P(Part.Ground)),5:0.0} dB  screech at most {N(r.most[(int)Part.Screech])}  voices {r.voices}, given up {r.given}").ToString();
        }
        Row At(string what, ChaseCamera.View v, int weight = 0, bool now = true) => rows.Find(r => r.what == what && r.view == v && r.weight == weight && r.now == now);

        IEnumerator Levels(int venue)
        {
            Prime(venue); foreach (var c in CarCatalog.All) if (c.id == "nismo_skyline_gt_r_r_tune__r34___99") RaceHandoff.CarSpecId = c.id;   // (the car of the reckoned table)
            Say("=== THE LEVELS, high over " + TrackCatalog.At(venue).name); placeId = TrackCatalog.At(venue).id;
            SceneManager.LoadScene(TrackCatalog.SceneIndex(venue)); yield return Secs(2f);
            for (float e = Time.realtimeSinceStartup + 90f; Time.realtimeSinceStartup < e && (PlayerCarInput.Active == null || !PlayerCarInput.Active.inputEnabled);) yield return null;
            var input = PlayerCarInput.Active; car = input != null ? input.Car : null; Check(car != null, "the player's car stands there"); if (car == null) yield break;
            input.inputEnabled = false; input.enabled = false; car.allowReverse = false; roll = car.GetComponent<RollAudio>(); tyres = car.GetComponent<TireAudio>(); var ai = car.GetComponent<AIDriver>(); if (ai != null) Destroy(ai);
            Say($"    {car.activeSpec.name}, engine {EngineVoiceLibrary.Resolve(car.activeSpec)}, new mix by default {SoundTable.On}"); Check(SoundTable.On, "the LAB row is on by default");
            Vector3 up = car.transform.position + Vector3.up * 400f; var road = Pad(up, car.roadLayer); var gravel = Pad(up + Vector3.right * 500f, 0);
            Say("LUFS, reckoned. mean of the measured time:       " + string.Join(" ", Array.ConvertAll((Part[])Enum.GetValues(typeof(Part)), p => p == Part.COUNT ? "" : p.ToString().PadLeft(6))));
            const ChaseCamera.View Close = ChaseCamera.View.Close, Chase = ChaseCamera.View.Chase, Hood = ChaseCamera.View.Hood, Seat = ChaseCamera.View.Cockpit;
            // which camera, which weight stage, new or OLD
            var full = new (ChaseCamera.View v, int w, bool now)[] { (Close, 0, true), (Chase, 0, true), (Hood, 0, true), (Seat, 0, true), (Close, 0, false), (Hood, 0, false), (Seat, 0, false), (Seat, 1, true), (Seat, 4, true) };
            var some = new (ChaseCamera.View v, int w, bool now)[] { (Close, 0, true), (Hood, 0, true), (Seat, 0, true), (Close, 0, false), (Seat, 0, false), (Seat, 4, true) };
            const string A = "full throttle 110", B = "cruise 97", C = "corner over the limit", D = "handbrake 70", E = "gravel 72";
            Action flat = () => { car.throttleInput = 1f; car.brakeInput = 0f; car.steerInput = 0f; }, easy = () => { car.throttleInput = 0.3f; car.brakeInput = 0f; car.steerInput = 0f; }, half = () => { car.throttleInput = 0.6f; car.brakeInput = 0f; car.steerInput = 0f; };
            foreach (var f in full) yield return Level(A, road, f.v, f.w, f.now, 110f, 1.5f, false, flat, flat);
            foreach (var f in full) yield return Level(B, road, f.v, f.w, f.now, 97f, 1.5f, false, easy, easy);
            foreach (var f in some) yield return Level(C, road, f.v, f.w, f.now, 85f, 2.2f, true, easy, () => { car.throttleInput = 0.8f; car.steerInput = 1f; });
            int lv = RollAudio.Levers; var lever = new StringBuilder(); float leverSeat = 0f, leverClose = 0f; var pull = PackSounds.Of(PackSounds.ClassOf(car), "pull");
            foreach (var f in some)
            {
                yield return Level(D, road, f.v, f.w, f.now, 70f, 2.0f, true, easy, () => { car.throttleInput = 0f; car.steerInput = 0.6f; car.handbrakeInput = true; });
                var shots = Snd("snd_roll_shots"); float g = (f.now ? SoundTable.Gain(SoundTable.Src.Lever) : f.v == Seat ? 0.75f : 0.4f) * (shots != null ? Fall(shots) : 1f), p = pull != null ? g * g * Power(pull) : 0f;
                lever.Append($"  {f.v} {(f.w > 0 ? "gut " + f.w + " " : "")}{(f.now ? "new" : "OLD")} {N(p)}"); if (f.now && f.w == 0) { if (f.v == Seat) leverSeat = p; if (f.v == Close) leverClose = p; }
            }
            Say("the lever's pull (" + (pull != null ? pull.name : "no clip") + "):" + lever); Check(RollAudio.Levers - lv >= some.Length, "the lever was heard each time (" + (RollAudio.Levers - lv) + ")");
            foreach (var f in some) yield return Level(E, gravel, f.v, f.w, f.now, 72f, 1.5f, false, half, half);

            // ---- what he asked for
            Say("--- the owner's points");
            float Under(Row r) => r == null ? -99f : Lufs(r.Motor) - Lufs(r.P(Part.Road) + r.P(Part.Ground));
            foreach (var w in new[] { A, B }) foreach (var v in new[] { Close, Chase, Hood, Seat }) Check(Under(At(w, v)) >= 8f, $"{w}, {v}: the road is {Under(At(w, v)):0.0} dB under engine and exhaust (8 or more)");
            foreach (var v in new[] { Close, Hood, Seat }) Check(Under(At(E, v)) >= 8f, $"{E}, {v}: the ground is {Under(At(E, v)):0.0} dB under them (8 or more)");
            Check(At(E, Close).P(Part.Ground) > 1e-5f && At(A, Close).P(Part.Road) > 1e-5f, "and both are there at all");
            float ex = Lufs(At(A, Close).P(Part.Exhaust)) - Lufs(At(A, Hood).P(Part.Exhaust)), al = Lufs(At(A, Close).All) - Lufs(At(A, Hood).All);
            Check(ex >= 8f, $"the exhaust is {ex:0.0} dB lower from the hood than close behind (8 or more)"); Check(al > 0f, $"and all together {al:0.0} dB");
            foreach (var v in new[] { Close, Hood, Seat }) Check(Lufs(At(C, v).most[(int)Part.Screech]) > -24f, $"over the limit the tires are heard, {v}: {N(At(C, v).most[(int)Part.Screech])} at most (OLD, close: {N(At(C, Close, 0, false).most[(int)Part.Screech])})");
            Check(Lufs(At(D, Close).most[(int)Part.Screech]) > -24f, $"the handbrake's locked wheels are heard: {N(At(D, Close).most[(int)Part.Screech])} at most");
            if (pull != null) Check(Lufs(leverSeat) - Lufs(leverClose) >= 8f, $"the lever is {Lufs(leverSeat) - Lufs(leverClose):0.0} dB louder in the seat than close behind (8 or more)");
            foreach (var w in new[] { A, B }) foreach (int g in new[] { 1, 4 }) { float o = Lufs(At(w, Seat, g).Outside) - Lufs(At(w, Seat).Outside), m = Lufs(At(w, Seat, g).All) - Lufs(At(w, Seat).All); Check(o >= 3f && m < 4f, $"{w}, the seat gutted (stage {g}): the outside {o:+0.0;-0.0} dB (3 or more), all together {m:+0.0;-0.0} dB (under 4)"); }
            foreach (var r in rows) if (r.now && r.weight == 0 && (r.what == A || r.what == B)) Check(Mathf.Abs(r.says - Lufs(r.Motor)) < 4f, $"{r.what}, {r.view}: the rule thinks the engine at {r.says:0.0}, measured {Lufs(r.Motor):0.0} (4 dB apart at most)");

            // ---- more sounds than voices: who falls silent
            SoundTable.On = true; ChaseCamera.PreviewView(Close); if (weightNow != 0) { weightNow = 0; car.ApplySpec(car.activeSpec, new CarTune.Stages()); }
            var crowd = new GameObject("SoundsRunCrowd"); crowd.transform.SetParent(car.transform, false); var noise = PackSounds.One("roll_high");
            for (int i = 0; i < 100; i++) { var a = crowd.AddComponent<AudioSource>(); a.clip = noise; a.loop = true; a.spatialBlend = 0f; a.volume = 0.8f; SoundMix.Route(a); a.time = noise.length * i / 101f; a.Play(); }
            car.TeleportTo(up + new Vector3(0f, 0.8f, -200f), Quaternion.identity); hold = 97f; for (float t = 0f; t < 2.5f; t += Time.deltaTime) { easy(); yield return null; }
            int takes = 0, lost = 0, rank = 128, fell = 0; foreach (var a in car.GetComponentsInChildren<AudioSource>()) if (a.isPlaying && a.volume > 0.0005f) { if (a.gameObject == crowd) { if (a.isVirtual) fell++; } else if (PartOf(a) == Part.Engine) { takes++; rank = a.priority; if (a.isVirtual) lost++; } }
            hold = 0f; string who = $"100 loud sounds more: {fell} of them without a voice, of the engine's {takes} takes {lost} (their priority {rank})";
            if (fell == 0) Say("    " + who + ": this machine gives no answer without a sound device"); else if (rank < 128) Check(takes > 0 && lost == 0, who); else Say("    " + who + ": no promise in this version");
            Destroy(crowd); Destroy(road); Destroy(gravel);

            var csv = new StringBuilder("what,camera,weight,mix,kmh,rpm"); for (int i = 0; i < (int)Part.COUNT; i++) csv.Append("," + (Part)i); csv.AppendLine(",motor,all,screech at most,engine now says,voices,given up");
            foreach (var r in rows) { csv.Append(string.Format(Inv, "{0},{1},{2},{3},{4:0},{5:0}", r.what, r.view, r.weight, r.now ? "new" : "old", r.kmh, r.rpm)); foreach (var m in r.mean) csv.Append(string.Format(Inv, ",{0:0.0}", Lufs(m))); csv.AppendLine(string.Format(Inv, ",{0:0.0},{1:0.0},{2:0.0},{3:0.0},{4},{5}", Lufs(r.Motor), Lufs(r.All), Lufs(r.most[(int)Part.Screech]), r.says, r.voices, r.given)); }
            File.WriteAllText(Out + "/levels.csv", csv.ToString()); Say("levels.csv written, " + rows.Count + " rows");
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
