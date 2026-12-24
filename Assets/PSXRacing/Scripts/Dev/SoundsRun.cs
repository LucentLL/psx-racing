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
            foreach (var f in new[] { "passes.csv", "blocks.csv", "blocks.bin" }) File.Delete(Out + "/" + f);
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
            yield return Menu();
            for (int i = 0; i < Venues.Length; i++) yield return Drive(Venues[i], i == 0);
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
                float share = RollAudio.RoadShare(car.wheelContacts); offS += (1f - share) * Time.deltaTime; speedMost = Mathf.Max(speedMost, car.speedKmh);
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
            yield return Watch("out onto the ground beside the road", 7f, () => { car.throttleInput = 0.5f; car.brakeInput = 0f; car.steerInput = RollAudio.RoadShare(car.wheelContacts) > 0.3f ? 0.25f : 0f; });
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
        // Every frame into passes.csv: each voice's level, pitch, place and speeds, and what its source really puts out
        // left and right (AudioSource.GetOutputData, before the muted listener), beside the player's own engine; a few
        // times a second a block of both for the loudness (blocks.bin: float32, engine L, engine R, passing L, passing R).
        bool tapping; static int mostAtOnce; string placeId; Transform ear; Vector3 earWas; float nextBlock;
        const int Small = 512, Block = 4096;
        readonly float[] a = new float[Small], big = new float[Block]; readonly float[][] mix = { new float[Block], new float[Block], new float[Block], new float[Block] };
        readonly List<AudioSource> engine = new List<AudioSource>(); CarController engineOf;
        static readonly System.Globalization.CultureInfo Inv = System.Globalization.CultureInfo.InvariantCulture;

        float Rms(AudioSource s, int ch) { s.GetOutputData(a, ch); double q = 0; foreach (var x in a) q += x * x; return Mathf.Sqrt((float)(q / Small)); }

        void Tap()
        {
            if (!tapping || Time.deltaTime <= 0f) return;
            if (ear == null) { var l = FindAnyObjectByType<AudioListener>(); if (l == null) return; ear = l.transform; earWas = ear.position; }
            Vector3 ve = (ear.position - earWas) / Time.deltaTime; earWas = ear.position;
            if (engineOf != car)
            {
                engineOf = car; engine.Clear();
                foreach (var s in car.GetComponentsInChildren<AudioSource>(true))
                    if (s.clip != null && s.loop && !s.name.StartsWith("snd_roll") && s.clip.name.IndexOf("skid", StringComparison.OrdinalIgnoreCase) < 0 && s.clip.name.IndexOf("wind", StringComparison.OrdinalIgnoreCase) < 0) engine.Add(s);
                Say("    the car's own loops measured beside them: " + string.Join(", ", engine.ConvertAll(x => x.clip.name)));
            }
            float eL = 0f, eR = 0f;
            foreach (var s in engine) if (s != null && s.volume > 0f && s.isActiveAndEnabled) { float l = Rms(s, 0), r = Rms(s, 1); eL += l * l; eR += r * r; }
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
                row.AppendLine(string.Format(Inv, "{0},{1:0.0000},{2:0.0000},{3},{4},{5:0.00000},{6:0.000},{7:0.00},{8:0.000},{9:0.000},{10:0.0},{11:0.0000},{12:0.000000},{13:0.000000},{14:0.000000},{15:0.000000},{16:0}",
                    placeId, Time.time, Time.deltaTime, i, of != null ? of.GetHashCode() : 0, s.volume, s.pitch, m, Vector3.Dot(ear.right, u), Vector3.Dot(ear.forward, u), vs.magnitude * 3.6f, dop, Rms(s, 0), Rms(s, 1), Mathf.Sqrt(eL), Mathf.Sqrt(eR), car.speedKmh));
            }
            mostAtOnce = Mathf.Max(mostAtOnce, at);
            if (row.Length > 0) File.AppendAllText(Out + "/passes.csv", row.ToString());
            if (at == 0 || Time.unscaledTime < nextBlock) return;
            nextBlock = Time.unscaledTime + 0.15f;
            foreach (var m in mix) Array.Clear(m, 0, Block);
            foreach (var s in engine) if (s != null && s.volume > 0f && s.isActiveAndEnabled) Add(s, 0);
            for (int i = 0; i < 3; i++) { var s = TrafficRoll.Source(i, out _); if (s != null && s.volume > 0f) Add(s, 2); }
            var bytes = new byte[Block * 4 * 4]; for (int k = 0; k < 4; k++) Buffer.BlockCopy(mix[k], 0, bytes, k * Block * 4, Block * 4);
            using (var f = new FileStream(Out + "/blocks.bin", FileMode.Append)) f.Write(bytes, 0, bytes.Length);
            File.AppendAllText(Out + "/blocks.csv", string.Format(Inv, "{0},{1:0.0000},{2:0},{3}\n", placeId, Time.time, car.speedKmh, AudioSettings.outputSampleRate));
        }

        void Add(AudioSource s, int to) { for (int c = 0; c < 2; c++) { s.GetOutputData(big, c); var m = mix[to + c]; for (int k = 0; k < Block; k++) m[k] += big[k]; } }

        // ---- a rough field and a jump ---------------------------------------------------------------------------
        const float FieldL = 460f, FieldW = 24f;

        /// <summary>ISO 8608's rough ground: class F (16384e-6 m3 at 0.1 waves a metre), waves of 20 to 0.7 m, a flat run-in.</summary>
        static float Rough(float x, float z)
        {
            if (z < 0f) return 0f;
            float h = 0f; const float n0 = 0.05f, n1 = 1.4f; const int N = 54; float dn = (n1 - n0) / N;
            for (int i = 0; i < N; i++)
            {
                float n = n0 + (i + 0.5f) * dn, g = 16384e-6f * Mathf.Pow(n / 0.1f, -2f), ph = (i * 2.39996f) % 6.2832f, side = Mathf.Sin(i * 5.17f) * 0.9f * n * 6.2832f;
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
            var field = Ground(Rough, up, FieldL, 0.2f);
            foreach (float kmh in new[] { 30f, 80f, 130f }) yield return Tow(field, $"a rough field at {kmh:0} km/h", kmh, 9f, true);
            var jump = Ground(Ramp, up + Vector3.right * 80f, 200f, 0.25f);
            yield return Tow(jump, "one jump (a ramp of 0.8 m in 8 m) at 80 km/h", 80f, 6f, false);
            Destroy(field); Destroy(jump);
        }

        /// <summary>The car held at a speed and in its lane (only that: the wheels, springs and the fall are the game's).</summary>
        IEnumerator Tow(GameObject ground, string what, float kmh, float s, bool rough)
        {
            Say("--- " + what);
            Vector3 o = ground.transform.position; var body = car.Body;
            car.TeleportTo(o + new Vector3(0f, 0.9f, -24f), Quaternion.identity); car.throttleInput = car.brakeInput = car.steerInput = 0f; car.handbrakeInput = false;
            yield return Secs(1.2f);
            float v = kmh / 3.6f, t = -1f, last = -9f, gapMin = 99f, air = 0f, airMost = 0f, inAir = 0f, dirtMost = 0f; int th = RollAudio.Thumps, first = th, airKnocks = 0, hitsRaw = 0; float hardest = 0f; var hits = new StringBuilder(); bool went = false;
            Action<float, int> raw = (m, w) => { if (t > 0f) hitsRaw++; }; car.Bottomed += raw;
            while (t < s && car.transform.position.z - o.z < (rough ? FieldL - 6f : 190f))
            {
                yield return new WaitForFixedUpdate();
                float dt = Time.fixedDeltaTime; t += dt; if (t >= 0f && !went) { went = true; th = first = RollAudio.Thumps; }
                Vector3 lv = body.linearVelocity; float x = car.transform.position.x - o.x; lv.z = v; lv.x = Mathf.Lerp(lv.x, -x, 0.15f); body.linearVelocity = lv;
                float yaw = Mathf.DeltaAngle(0f, car.transform.eulerAngles.y); var av = body.angularVelocity; av.y = Mathf.Lerp(av.y, -yaw * Mathf.Deg2Rad * 3f, 0.3f); body.angularVelocity = av;
                car.throttleInput = 0.3f;
                bool up = true; for (int i = 0; i < 4; i++) up &= !car.wheelContacts[i].grounded;
                if (t > 0f) { air = up ? air + dt : 0f; airMost = Mathf.Max(airMost, air); if (up) inAir += dt; dirtMost = Mathf.Max(dirtMost, roll.DirtGain); }
                if (went && RollAudio.Thumps != th)
                {
                    int n = RollAudio.Thumps - th; th = RollAudio.Thumps; if (n > 1) gapMin = 0f; else if (last > -1f) gapMin = Mathf.Min(gapMin, t - last); last = t;
                    if (up) airKnocks++; hardest = Mathf.Max(hardest, RollAudio.LastKnock); hits.Append($" {t:0.00}s/{RollAudio.LastKnock:0.0}");
                }
            }
            car.Bottomed -= raw;
            int k = RollAudio.Thumps - first; float ran = Mathf.Max(0.1f, t);
            Say($"    {k} knocks in {ran:0.0} s = {k / ran:0.00} a second, shortest pause {(gapMin > 90f ? "-" : gapMin.ToString("0.00") + " s")}, hardest {hardest:0.0} m/s; the car struck its stops {hitsRaw} times, was off the ground {inAir:0.0} s (longest {airMost:0.00} s); earth at most {Db(dirtMost)}; at (time / m/s):{hits}");
            Check(airKnocks == 0, "no knock in the air"); Check(gapMin >= RollAudio.KnockPause - 0.04f, "a pause between two knocks"); Check(k / ran <= 3f, "at most three a second");
            if (!rough) Check(k >= 1 && k <= 3 && airMost > 0.2f, "it flew, and its landing is heard");
        }

        // ---- the pause menu and the replay ----------------------------------------------------------------------
        List<AudioSource> Mine()
        {
            var l = new List<AudioSource>();
            foreach (var s in car.GetComponentsInChildren<AudioSource>(true)) if (s.name.StartsWith("snd_roll")) l.Add(s);
            for (int i = 0; i < 3; i++) { var s = TrafficRoll.Source(i, out _); if (s != null) l.Add(s); }
            return l;
        }

        float LoudestOfMine() { float m = 0f; foreach (var s in Mine()) if (s.loop && s.volume > 0f && s.isPlaying) m = Mathf.Max(m, Mathf.Max(Rms(s, 0), Rms(s, 1))); return m; }

        IEnumerator Stops()
        {
            Say("--- the pause menu, the replay");
            var path = FindAnyObjectByType<TrackPath>(); int wp = Mathf.Min(40, path.Count - 2); Vector3 p = path.GetPoint(wp), f = Vector3.ProjectOnPlane(path.GetPoint(wp + 1) - p, Vector3.up).normalized;
            car.ResetTo(p, Quaternion.LookRotation(f)); yield return Secs(1f);
            var ai = car.gameObject.AddComponent<AIDriver>(); ai.path = path; ai.skill = 0.6f; ai.ReseedPath();
            yield return Secs(9f);
            float was = LoudestOfMine(); Say($"    driving at {car.speedKmh:0} km/h: road {Db(roll.RoadGain)}, the loudest of the new loops puts out {Db(was)}"); Check(roll.RoadGain > 0.01f, "the tyres are heard before the pause");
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
