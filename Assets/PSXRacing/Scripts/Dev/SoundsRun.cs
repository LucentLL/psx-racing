using System;
using System.Collections;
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
            int th = RollAudio.Thumps, onRoad = RollAudio.RoadThumps, st = RollAudio.Stones, lv = RollAudio.Levers; float t = 0f, next = 0f, road = 0f, dirt = 0f, offS = 0f; int n = 0;
            Say("--- " + what);
            while (t < s)
            {
                drive?.Invoke();
                yield return null;
                t += Time.deltaTime; n++; road += roll.RoadGain; dirt += roll.DirtGain;
                float share = RollAudio.RoadShare(car.wheelContacts); offS += (1f - share) * Time.deltaTime; speedMost = Mathf.Max(speedMost, car.speedKmh);
                if (t >= next) { next += 1f; Say($"{t,6:0.0} s  {car.speedKmh,5:0} km/h  road {Db(roll.RoadGain)}  dirt {Db(roll.DirtGain)}  wheels on road {share * 100,3:0} %  knocks {RollAudio.Thumps - th} (last {RollAudio.LastKnock:0.0} m/s)  traffic heard {TrafficRoll.Heard}  stones {RollAudio.Stones - st}  lever {RollAudio.Levers - lv}"); }
            }
            Say($"    {what}: {t:0} s, knocks {(RollAudio.Thumps - th) * 60f / t:0.0} a minute ({RollAudio.RoadThumps - onRoad} on the road, {RollAudio.Thumps - th - RollAudio.RoadThumps + onRoad} off it), stones {RollAudio.Stones - st}, lever {RollAudio.Levers - lv}, off the road {offS:0.0} s, mean road {Db(road / Mathf.Max(1, n))}, dirt {Db(dirt / Mathf.Max(1, n))}");
        }

        static void Traffic()
        {
            var ts = TrafficSystem.Instance; var ct = City.CityTraffic.Instance;
            int now = (ts != null ? ts.Obstacles.Count : 0) + (ct != null ? ct.RollCount : 0);
            Say($"traffic: {TrafficRoll.Heard} cars had a voice, loudest {Db(TrafficRoll.Loudest)}, {(ts != null ? "race traffic, level " + ts.Level : ct != null ? "the city's own" : "NONE HERE")}, {now} on the road now");
            Check((ts != null || ct != null) && TrafficRoll.Heard > 0 && TrafficRoll.Loudest > 0.05f, "traffic is heard going by");
        }

        static string Db(float g) => g < 1e-3f ? "  off  " : (20f * Mathf.Log10(g)).ToString("0.0").PadLeft(5) + "dB";

        IEnumerator Drive(int venue, bool all)
        {
            Prime(venue); speedMost = 0f; TrafficRoll.Heard = 0; TrafficRoll.Loudest = 0f;
            Say("=== " + TrackCatalog.At(venue).name);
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
            yield return Watch("the race AI drives the stage", 70f, null);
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
        }
    }
}
