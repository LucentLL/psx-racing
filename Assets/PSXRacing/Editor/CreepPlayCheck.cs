using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using PSXRacing;
using PSXRacing.LifeSim;
using PSXRacing.OnFoot;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// THE AUTOMATIC THAT CREEPS, AND EVERYTHING THAT WANTS A CAR AT REST (12-30), in the town, by a pad's own triggers: rolled up to a pump at a
    /// walk, stopped on the brake, the foot up: it stays, the pump and the door are offered; out: it stays; in again: it stays; out while it still
    /// rolls: it stops; a menu; the hands taken off (a cutscene, a clerk's window); put down somewhere else (a tow, R); the stop a delivery asks for.
    ///   -executeMethod PSXRacing.EditorTools.CreepPlayCheck.Run -nographics -> PSXRacing_creep_play_check.txt
    /// </summary>
    public static class CreepPlayCheck
    {
        internal static StringBuilder log = new StringBuilder();
        internal static int failures;

        public static void Run()
        {
            log.Clear(); failures = 0;
            LifeSimManager.UseScratchSave("creepcheck");
            LifeSimManager.StartNewGame("Creep Check", 24, 0);
            var S = LifeSimManager.State;
            S.cars.Clear(); S.activeCar = null; S.money = 5000;
            string id = System.Environment.GetEnvironmentVariable("PSX_CREEP_CAR");
            CarMarket.MakeOwnedCar(S, CarCatalog.Get(string.IsNullOrEmpty(id) ? "sileighty__98" : id), 80, 60000f, 4000);
            S.ActiveCar.fuel = 20f;
            LifeSimManager.Save();
            var car = S.ActiveCar;
            RaceHandoff.ClearAll();
            RaceHandoff.FromLifeSim = true; RaceHandoff.FreeRoam = true; RaceHandoff.TimeOfDayIndex = TimeOfDay.Afternoon;
            RaceHandoff.CarId = car.id; RaceHandoff.CarSpecId = car.specId; RaceHandoff.StartFuelPct = car.fuel;
            LifeHomeScreen.FillCarRequestFor(S, car);
            EditorSceneManager.OpenScene(EditorBuildSettings.scenes[TrackCatalog.TownSceneIndex].path);
            EditorSettings.enterPlayModeOptionsEnabled = true;
            EditorSettings.enterPlayModeOptions = EnterPlayModeOptions.DisableDomainReload;
            EditorApplication.playModeStateChanged += OnState;
            EditorApplication.EnterPlaymode();
        }

        static void OnState(PlayModeStateChange s)
        {
            if (s != PlayModeStateChange.EnteredPlayMode) return;
            EditorApplication.playModeStateChanged -= OnState;
            new GameObject("CreepCheckRunner").AddComponent<CreepCheckRunner>();
        }

        internal static void Check(bool ok, string what, string got = null)
        {
            if (!ok) failures++;
            log.AppendLine("  " + (ok ? "ok   " : "FAIL ") + what + (got != null ? "  [" + got + "]" : ""));
        }

        internal static void Finish()
        {
            log.AppendLine(failures == 0 ? "IT CREEPS AND IT STAYS." : failures + " FAILURE(S).");
            File.WriteAllText(Path.Combine(Path.GetDirectoryName(Application.dataPath), "PSXRacing_creep_play_check.txt"), log.ToString());
            Debug.Log(log.ToString());
        }
    }

    public class CreepCheckRunner : MonoBehaviour
    {
        static void Check(bool ok, string what, string got = null) => CreepPlayCheck.Check(ok, what, got);
        static string N(float v, string f = "0.00") => v.ToString(f, System.Globalization.CultureInfo.InvariantCulture);
        CarController car; PlayerCarInput input; ForecourtMode fm; Gamepad pad;
        void Foot(float gas, float brake) => InputSystem.QueueStateEvent(pad, new GamepadState { rightTrigger = gas, leftTrigger = brake });
        IEnumerator FootFor(float gas, float brake, float s) { for (float t = Time.time; Time.time - t < s;) { Foot(gas, brake); yield return null; } }
        float From(Vector3 at) { var d = car.transform.position - at; d.y = 0f; return d.magnitude; }

        IEnumerator Start()
        {
            DontDestroyOnLoad(gameObject);
            var run = All();
            while (true)
            {
                object now;
                try { if (!run.MoveNext()) break; now = run.Current; }
                catch (System.Exception e) { Check(false, "it runs through", e.ToString().Split('\n')[0]); break; }
                yield return now;
            }
            CreepPlayCheck.Finish();
            EditorApplication.Exit(CreepPlayCheck.failures == 0 ? 0 : 1);
        }

        /// <summary>Put down at a place, driven to a walk, both feet off.</summary>
        IEnumerator Walk(Vector3 at, Quaternion way, float secs)
        {
            Foot(0f, 0f); car.TeleportTo(at, way); car.currentGear = 1; yield return FootFor(0f, 0.28f, 0.8f);
            for (float t = Time.time; Time.time - t < 6f && car.forwardSpeed < 1.6f;) { Foot(0.35f, 0f); yield return null; }
            yield return FootFor(0f, 0f, secs);
        }

        IEnumerator All()
        {
            for (int i = 0; i < 30; i++) yield return null;
            fm = ForecourtMode.Instance; car = fm != null ? fm.playerCar : null;
            Check(car != null, "the town has a forecourt and a car"); if (car == null) yield break;
            input = car.GetComponent<PlayerCarInput>();
            InputSystem.settings.backgroundBehavior = InputSettings.BackgroundBehavior.IgnoreFocus;
            InputSystem.settings.editorInputBehaviorInPlayMode = InputSettings.EditorInputBehaviorInPlayMode.AllDeviceInputAlwaysGoesToGameView;
            pad = InputSystem.AddDevice<Gamepad>("CreepPad"); pad.MakeCurrent();
            for (float t = Time.realtimeSinceStartup; !input.inputEnabled && Time.realtimeSinceStartup - t < 20f;) yield return null;
            Check(input.inputEnabled && !car.manualMode && CarController.ConverterOn, "the player has the car, an automatic, the row is on", (car.activeSpec != null ? car.activeSpec.id : "?"));

            // a pump with 9 m of free, even ground before it
            GasPump pump = null; Vector3 stand = default; Quaternion way = default; const float Run = 9f;
            bool Clear(Vector3 p, Quaternion q, out Vector3 ground)
            {
                ground = p;
                if (!Physics.Raycast(p + Vector3.up * 5f, Vector3.down, out var h, 20f, ~(1 << 2), QueryTriggerInteraction.Ignore) || h.normal.y < 0.98f) return false;
                ground = h.point + Vector3.up * 0.4f;
                foreach (var c in Physics.OverlapBox(h.point + Vector3.up * 0.9f, new Vector3(1f, 0.6f, 2.3f), q, ~(1 << 2), QueryTriggerInteraction.Ignore)) if (!c.transform.IsChildOf(car.transform)) return false;
                return true;
            }
            foreach (var p in FindObjectsByType<GasPump>(FindObjectsSortMode.None).OrderBy(p => (p.transform.position - car.transform.position).sqrMagnitude))
            {
                foreach (float d in new[] { 2.6f, 3f, 3.4f })
                    foreach (var dir in new[] { p.transform.right, -p.transform.right, p.transform.forward, -p.transform.forward })
                        foreach (float turn in new[] { 1f, -1f })
                        {
                            if (pump != null) break;
                            var ahead = Vector3.Cross(dir, Vector3.up) * turn; var q = Quaternion.LookRotation(ahead); var at = p.transform.position + dir * d; bool ok = true;
                            for (float s = 0f; s <= Run && ok; s += 2f) ok = Clear(at - ahead * s, q, out _);
                            if (ok && Clear(at, q, out stand)) { pump = p; way = q; }
                        }
                if (pump != null) break;
            }
            Check(pump != null, "a pump with room to roll up to"); if (pump == null) yield break;
            Vector3 fwd = way * Vector3.forward, start = stand - fwd * Run;

            // 1. rolled up at a walk, both feet off, stopped on the brake beside the pump, the foot up
            yield return Walk(start, way, 0.5f);
            float least = 99f; for (float t = Time.time; Time.time - t < 12f && Vector3.Dot(stand - car.transform.position, fwd) > 0.7f;) { Foot(0f, 0f); yield return null; least = Mathf.Min(least, car.forwardSpeed); }
            Check(Vector3.Dot(stand - car.transform.position, fwd) <= 0.75f && least > 0.5f, "both feet off it rolls up to the pump by itself", "slowest " + N(least) + " m/s");
            for (float t = Time.time; Time.time - t < 4f && Mathf.Abs(car.forwardSpeed) > 0.1f;) { Foot(0f, 0.28f); yield return null; }
            var rest = car.transform.position; yield return FootFor(0f, 0f, 4f);
            Check(From(rest) < 0.1f, "stopped on the brake, the foot up at once: it stays for 4 s", N(From(rest)) + " m, gear " + car.currentGear);
            Check(GasPump.AtPump && ForecourtMode.OfferFuel, "the pump finds the car at rest and is offered", ForecourtMode.Prompt ?? "no prompt");
            // (what a delivery and a clerk's window ask for: under 0.8 m/s, 4.5 and 1.5 km/h for a while)
            Check(car.Body.linearVelocity.magnitude < 0.05f, "and it stands as a delivery's stop asks for", N(car.Body.linearVelocity.magnitude) + " m/s");

            // 2. out, away on foot, and in again
            // (beside a pump the door is the pump's own offer, not the get-out button's)
            Out(); for (float t = Time.time; !ForecourtMode.OnFoot && Time.time - t < 8f;) { Foot(0f, 0f); yield return null; }
            Check(ForecourtMode.OnFoot, "he is out"); yield return FootFor(0f, 0f, 6f); Check(From(rest) < 0.1f, "on foot for 6 s: the car stays", N(From(rest)) + " m");
            // (the pad's triggers do not reach it either)
            yield return FootFor(1f, 0f, 2f); Check(From(rest) < 0.1f, "the trigger pulled on foot: it stays", N(From(rest)) + " m");
            yield return In(); yield return FootFor(0f, 0f, 4f); Check(!ForecourtMode.OnFoot && From(rest) < 0.1f, "in again, both feet off: it stays", N(From(rest)) + " m, engine on " + !car.Unattended);
            yield return FootFor(0.35f, 0f, 1.2f); Check(car.forwardSpeed > 0.8f, "and the gas moves it", N(car.forwardSpeed) + " m/s");

            // 3. out while it still rolls at a walk
            yield return Walk(start, way, 1.5f); float v = car.forwardSpeed; rest = car.transform.position;
            Out();
            yield return FootFor(0f, 0f, 3f); var stopped = car.transform.position; float ran = From(rest); yield return FootFor(0f, 0f, 5f);
            Check(v > 0.8f && ran < 2.5f && From(stopped) < 0.1f, "out while it rolls: it stops and stays", N(v) + " m/s, stopped after " + N(ran) + " m, then " + N(From(stopped)) + " m in 5 s");
            yield return In(); yield return FootFor(0f, 0f, 3f); Check(From(stopped) < 0.1f, "in again: it stays", N(From(stopped)) + " m");

            // 4. a menu while it rolls
            yield return Walk(start, way, 1f); var pm = FindAnyObjectByType<PauseMenu>(); Check(pm != null, "(there is a pause menu)");
            if (pm != null)
            {
                pm.ToolOpen(true); yield return null; yield return null; rest = car.transform.position;
                for (float t = Time.realtimeSinceStartup; Time.realtimeSinceStartup - t < 3f;) { Foot(0f, 0f); yield return null; }
                Check(From(rest) < 0.05f, "a menu open: it stands", N(From(rest)) + " m"); pm.ToolOpen(false); yield return null;
            }

            // 5. the hands taken off while it rolls: a clerk's window or a cutscene (inputEnabled), a film (the component off)
            yield return Walk(start, way, 1f); input.inputEnabled = false; yield return FootFor(0f, 0f, 3f); stopped = car.transform.position; yield return FootFor(0f, 0f, 4f);
            Check(From(stopped) < 0.1f, "the hands taken off while it rolls: it stops and stays", N(From(stopped)) + " m"); input.inputEnabled = true;
            yield return FootFor(0f, 0f, 3f); Check(From(stopped) < 0.1f, "and stays when he has it back", N(From(stopped)) + " m");
            yield return Walk(start, way, 1f); car.throttleInput = 0f; input.enabled = false; yield return new WaitForSeconds(0.3f); float v0 = car.forwardSpeed; yield return new WaitForSeconds(3f);
            Check(car.forwardSpeed < v0 - 0.05f || car.forwardSpeed < 0.3f, "a film takes the wheel: nothing pushes it on", N(v0) + " to " + N(car.forwardSpeed) + " m/s"); input.enabled = true;

            // 6. put down somewhere else out of a drive (a tow, R): it stands until he touches the gas
            yield return Walk(start, way, 1f); car.TeleportTo(start, way); yield return FootFor(0f, 0f, 0.6f); rest = car.transform.position; yield return FootFor(0f, 0f, 4f);
            Check(From(rest) < 0.1f, "put down after a drive, both feet off: it stands", N(From(rest)) + " m");
            InputSystem.RemoveDevice(pad);
        }

        void Out() => fm.StartCoroutine((IEnumerator)typeof(ForecourtMode).GetMethod("GetOut", BindingFlags.NonPublic | BindingFlags.Instance).Invoke(fm, null));

        IEnumerator In()
        {
            if (!ForecourtMode.OnFoot) yield break;
            fm.StartCoroutine((IEnumerator)typeof(ForecourtMode).GetMethod("GetIn", BindingFlags.NonPublic | BindingFlags.Instance).Invoke(fm, null));
            for (float t = Time.time; (ForecourtMode.OnFoot || !input.inputEnabled) && Time.time - t < 8f;) { Foot(0f, 0f); yield return null; }
        }
    }
}
