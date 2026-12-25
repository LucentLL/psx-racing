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

        static void Say(string s) { log.AppendLine(s); Debug.Log("[SoundsCheck] " + s); File.WriteAllText(Out + "/report.txt", log.ToString()); }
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
            if (Environment.GetEnvironmentVariable("PSX_SC_MIX") != "1") yield return Menu();
            if (Environment.GetEnvironmentVariable("PSX_SC_MIX") == "1") yield return MixTwo(Venues[0]);
            else for (int i = 0; i < Venues.Length; i++) yield return Drive(Venues[i], i == 0);
            Say(failures == 0 ? "SOUNDS CHECK OK" : "SOUNDS CHECK FAILED (" + failures + ")");
#if UNITY_EDITOR
            UnityEditor.EditorApplication.Exit(failures == 0 ? 0 : 1);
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
        readonly Dictionary<AudioClip, float> power = new Dictionary<AudioClip, float>();
        static readonly System.Globalization.CultureInfo Inv = System.Globalization.CultureInfo.InvariantCulture;

        /// <summary>Mean square of a clip's first four seconds through BS.1770's two filters, its channels summed.</summary>
        float Power(AudioClip c)
        {
            if (power.TryGetValue(c, out float was)) return was;
            int ch = c.channels, n = Mathf.Min(c.samples, c.frequency * 4); var x = new float[n * ch]; double sum = 0;
            if (!c.GetData(x, 0)) { Say("    no data of " + c.name); return power[c] = 0f; }
            double fs = c.frequency, K = Math.Tan(Math.PI * 1681.974450955533 / fs), Vh = Math.Pow(10, 3.999843853973347 / 20), Vb = Math.Pow(Vh, 0.4996667741545416), Q = 0.7071752369554196, a0 = 1 + K / Q + K * K;
            double b0 = (Vh + Vb * K / Q + K * K) / a0, b1 = 2 * (K * K - Vh) / a0, b2 = (Vh - Vb * K / Q + K * K) / a0, a1 = 2 * (K * K - 1) / a0, a2 = (1 - K / Q + K * K) / a0;
            double k2 = Math.Tan(Math.PI * 38.13547087602444 / fs), q2 = 0.5003270373238773, d0 = 1 + k2 / q2 + k2 * k2, c1 = 2 * (k2 * k2 - 1) / d0, c2 = (1 - k2 / q2 + k2 * k2) / d0;
            for (int o = 0; o < ch; o++)
            {
                double x1 = 0, x2 = 0, y1 = 0, y2 = 0, z1 = 0, z2 = 0;
                for (int i = 0; i < n; i++)
                {
                    double v = x[i * ch + o], y = b0 * v + b1 * x1 + b2 * x2 - a1 * y1 - a2 * y2, z = y - 2 * y1 + y2 - c1 * z1 - c2 * z2;
                    x2 = x1; x1 = v; y2 = y1; y1 = y; z2 = z1; z1 = z; sum += z * z;
                }
            }
            return power[c] = (float)(sum / n);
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
