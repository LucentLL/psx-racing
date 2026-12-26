using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// CarController.WeakEngineDrag before and after, for PHYSICS: a sound car, x0.77, x0.48 and x0.29 of the push; pulling away on the flat and
    /// up a 5 % hill, 0 to 60, the top speed, the engine's braking. The sound car must be the same to the bit. No card, no picture.
    /// -executeMethod PSXRacing.EditorTools.WeakDragCheck.Run; writes PSXRacing_weak_drag.txt (PSX_VISIT_OUT: there).
    /// </summary>
    public static class WeakDragCheck
    {
        internal static readonly StringBuilder log = new StringBuilder(); internal static int fails;
        internal static void Line(string s) { log.AppendLine(s); Debug.Log("[WeakDrag] " + s); }
        internal static void Check(bool ok, string what, string got) { if (!ok) fails++; Line((ok ? "  ok    " : "  FAIL  ") + what + "  [" + got + "]"); }

        public static void Run()
        {
            log.Clear(); fails = 0;
            EditorSceneManager.OpenScene(LaunchPlayCheck.ScenePath);
            LaunchPlayCheck.Handoff();
            EditorSettings.enterPlayModeOptionsEnabled = true;
            EditorSettings.enterPlayModeOptions = EnterPlayModeOptions.DisableDomainReload;
            EditorApplication.playModeStateChanged += OnState;
            EditorApplication.EnterPlaymode();
        }

        static void OnState(PlayModeStateChange st)
        {
            if (st != PlayModeStateChange.EnteredPlayMode) return;
            EditorApplication.playModeStateChanged -= OnState;
            var go = new GameObject("WeakDragRunner");
            UnityEngine.Object.DontDestroyOnLoad(go);
            go.AddComponent<WeakDragRunner>();
        }

        internal static void Finish()
        {
            CarController.WeakEngineDragOn = false; Time.timeScale = 1f;
            RaceHandoff.ClearAll();
            Line(fails == 0 ? "THE SOUND CAR IS THE SAME TO THE BIT" : fails + " FAIL");
            string to = Environment.GetEnvironmentVariable("PSX_VISIT_OUT"); if (string.IsNullOrEmpty(to)) to = Path.GetDirectoryName(Application.dataPath);
            Directory.CreateDirectory(to);
            File.WriteAllText(Path.Combine(to, "PSXRacing_weak_drag.txt"), log.ToString());
            EditorApplication.Exit(fails == 0 ? 0 : 1);
        }
    }

    public class WeakDragRunner : MonoBehaviour
    {
        CarController car; bool hold; float pedal, power = 1f;
        readonly List<float> trace = new List<float>();
        float met, kmh, best, to60;

        void FixedUpdate()
        {
            if (!hold || car == null) return;
            car.throttleInput = pedal; car.brakeInput = 0f; car.steerInput = 0f; car.handbrakeInput = false;
            car.faultAccelMult = power; car.heatAccelMult = 1f;
            var tank = car.GetComponent<FuelTank>(); if (tank != null) tank.percent = 100f;
        }

        void LateUpdate() { foreach (var c in Camera.allCameras) if (c != null) c.enabled = false; }   // (nothing is drawn without a card)

        /// <summary>One drive from a standstill, or rolling at this speed: the metres, the speed at the end, the best speed, 0 to 60.</summary>
        IEnumerator Drive(bool hill, float with, bool cured, float foot, float seconds, float rolling = 0f)
        {
            CarController.WeakEngineDragOn = cured;
            var slope = hill ? Quaternion.Euler(-Mathf.Atan(0.05f) * Mathf.Rad2Deg, 0f, 0f) : Quaternion.identity;
            var from = hill ? new Vector3(6000f, 3000f, 0f) + slope * new Vector3(0f, 1.6f, -14000f) : new Vector3(0f, 3001.6f, -14000f);
            power = with; pedal = 0f; hold = true;
            car.ResetTo(from, slope);
            for (int f = 0; f < 6000 && car.TireHeat > 0f; f++) yield return new WaitForFixedUpdate();   // (the drive before left its tires warm)
            car.ResetTo(from, slope);
            for (int f = 0; f < 40; f++) yield return new WaitForFixedUpdate();
            car.ResetTo(car.transform.position, slope);
            if (rolling > 0f)
            {
                pedal = 1f; power = 1f;   // up to speed as a sound car, then the test
                for (int f = 0; f < 9000 && car.speedKmh < rolling; f++) yield return new WaitForFixedUpdate();
                power = with;
            }
            else car.currentGear = 1;
            Vector3 p0 = car.transform.position; pedal = foot; trace.Clear(); best = 0f; to60 = -1f;
            int n = Mathf.RoundToInt(seconds / Time.fixedDeltaTime);
            for (int f = 0; f < n; f++)
            {
                yield return new WaitForFixedUpdate();
                float v = car.speedKmh; trace.Add(v); best = Mathf.Max(best, v);
                if (to60 < 0f && v >= 96.56f) to60 = (f + 1) * Time.fixedDeltaTime;
            }
            met = Vector3.Distance(p0, car.transform.position); kmh = car.speedKmh; hold = false;
        }

        IEnumerator Start()
        {
            Application.targetFrameRate = 60; QualitySettings.vSyncCount = 0;
            var rm = RaceManager.Instance; car = rm.playerCar;
            for (float w = Time.time; rm.State == RaceManager.RaceState.Countdown && Time.time - w < 20f;) yield return null;
            foreach (var c in rm.allCars) if (c != null && c != car) c.gameObject.SetActive(false);
            var input = car.GetComponent<PlayerCarInput>(); if (input != null) input.enabled = false;
            foreach (var sr in car.GetComponentsInChildren<StuckRecovery>(true)) sr.enabled = false;
            var temp = car.GetComponent<EngineTemp>(); if (temp != null) temp.enabled = false;
            car.manualMode = false;
            var flat = new GameObject("Flat") { layer = car.roadLayer }; flat.transform.position = new Vector3(0f, 2999f, 0f);
            flat.AddComponent<BoxCollider>().size = new Vector3(400f, 2f, 30000f);
            var hill = new GameObject("Hill") { layer = car.roadLayer }; hill.transform.SetPositionAndRotation(new Vector3(6000f, 3000f, 0f), Quaternion.Euler(-Mathf.Atan(0.05f) * Mathf.Rad2Deg, 0f, 0f));
            var box = hill.AddComponent<BoxCollider>(); box.size = new Vector3(400f, 2f, 30000f); box.center = new Vector3(0f, -1f, 0f);
            Time.timeScale = 6f; Time.maximumDeltaTime = 0.4f;
            var applier = LifeSim.DebugCarOps.LiveApplier();
            foreach (var id in new[] { "toyota_mr2_1600_g__86", "mitsubishi_3000gt_sl__j___96", "dodge_charger_super_bee_426_hemi__71" })
            {
                RaceHandoff.CarSpecId = id; RaceHandoff.CarPaintSkin = null; RaceHandoff.Setup = null;
                applier.SwapCar();
                yield return null;
                WeakDragCheck.Line("");
                WeakDragCheck.Line(car.activeSpec.name + ", " + Mathf.RoundToInt(car.massKg) + " kg                                     before  ->  after");
                foreach (float w in new[] { 1f, 0.77f, 0.48f, 0.29f })
                {
                    var rows = new List<(string what, bool hill, float foot, float s, float roll, Func<string> say)>
                    {
                        ("pulling away, flat, 0.6 of the pedal, 3 s", false, 0.6f, 3f, 0f, () => met.ToString("0.0") + " m " + kmh.ToString("0.0") + " km/h"),
                        ("pulling away, 5 % up, 0.6 of the pedal, 3 s", true, 0.6f, 3f, 0f, () => met.ToString("0.0") + " m " + kmh.ToString("0.0") + " km/h"),
                        ("pulling away, 5 % up, the whole pedal, 3 s", true, 1f, 3f, 0f, () => met.ToString("0.0") + " m " + kmh.ToString("0.0") + " km/h"),
                        ("0 to 60 mph and the top speed, whole pedal", false, 1f, 90f, 0f, () => (to60 > 0f ? to60.ToString("0.00") + " s" : "never") + ", " + best.ToString("0.0") + " km/h"),
                        ("what 0.6 of the pedal reaches in 60 s", false, 0.6f, 60f, 0f, () => best.ToString("0.0") + " km/h"),
                        ("off the pedal at 100 km/h, 3 s later", false, 0f, 3f, 100f, () => kmh.ToString("0.0") + " km/h"),
                        ("a tenth of the pedal from 100 km/h, 3 s later", false, 0.1f, 3f, 100f, () => kmh.ToString("0.0") + " km/h"),
                    };
                    foreach (var r in rows)
                    {
                        yield return Drive(r.hill, w, false, r.foot, r.s, r.roll); string before = r.say(); var t0 = trace.ToArray();
                        yield return Drive(r.hill, w, true, r.foot, r.s, r.roll); string after = r.say();
                        float apart = 0f; for (int i = 0; i < Mathf.Min(t0.Length, trace.Count); i++) apart = Mathf.Max(apart, Mathf.Abs(t0[i] - trace[i]));
                        string line = "x" + w.ToString("0.00") + "  " + r.what.PadRight(48) + before + "  ->  " + after;
                        if (w >= 1f || r.foot > 0.99f || r.foot <= 0f) WeakDragCheck.Check(apart == 0f, line, apart == 0f ? "the same at every step" : apart.ToString("0.000000") + " km/h apart at most");
                        else WeakDragCheck.Line("        " + line);
                    }
                }
            }
            WeakDragCheck.Finish();
        }
    }
}
