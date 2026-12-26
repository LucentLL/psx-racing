using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// CarController.WeakEngineDrag before and after, for PHYSICS: a sound car, x0.77, x0.48 and x0.29 of the push; pulling away on the flat and
    /// up a 5 % hill, 0 to 60, the top speed, the engine's braking. The sound car must be the same to the bit: place, speed, spin, engine speed
    /// and gear at every step. Not play mode: the game's own car, its FixedUpdate and Physics.Simulate called by hand (as GripSim does), a new car
    /// for every drive. Its faults and engine heat are not there: the push is set by hand, and a career car without a fault is asked for its own.
    /// -executeMethod PSXRacing.EditorTools.WeakDragCheck.Run -quit; writes PSXRacing_weak_drag.txt (PSX_VISIT_OUT: there).
    /// </summary>
    public static class WeakDragCheck
    {
        const float Dt = 1f / 60f;
        static readonly StringBuilder log = new StringBuilder(); static int fails;
        static void Line(string s) { log.AppendLine(s); Debug.Log("[WeakDrag] " + s); }
        static void Check(bool ok, string what, string got) { if (!ok) fails++; Line((ok ? "  ok    " : "  FAIL  ") + what + "  [" + got + "]"); }
        static int Bits(float f) => BitConverter.SingleToInt32Bits(f);

        class Drive { public readonly List<int> bits = new List<int>(); public readonly List<float> speed = new List<float>(); public float met, kmh, best, to60 = -1f; }

        /// <summary>One drive from a standstill, or rolling at this speed. A wheel in the air for good, or a car off its line, would be no drive at all.</summary>
        static Drive One(CarSpec spec, bool hill, float power, bool cured, float foot, float seconds, float rolling)
        {
            CarController.WeakEngineDragOn = cured;
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);   // (nothing of the drive before is left in the physics)
            BumpStopShots.world = new GameObject("WeakDragWorld");
            var slope = Quaternion.Euler(hill ? -Mathf.Atan(0.05f) * Mathf.Rad2Deg : 0f, 0f, 0f);
            var car = BumpStopShots.MakeCar(spec, 0, new Vector3(0f, 0.02f, 0f), 0f);
            var road = new GameObject("Road") { layer = car.roadLayer }; road.transform.SetParent(BumpStopShots.world.transform);
            road.transform.rotation = slope; var box = road.AddComponent<BoxCollider>(); box.size = new Vector3(200f, 2f, 12000f); box.center = new Vector3(0f, -1f, 5900f);
            car.transform.SetPositionAndRotation(slope * car.transform.position, slope); car.Body.position = car.transform.position; car.Body.rotation = slope;
            Physics.SyncTransforms();
            car.manualMode = false; car.heatAccelMult = 1f;
            var d = new Drive();
            void Step(float pedal, float push, bool lever)
            {
                car.throttleInput = pedal; car.brakeInput = 0f; car.steerInput = 0f; car.handbrakeInput = lever; car.faultAccelMult = push;
                BumpStopShots.CarFixed.Invoke(car, null); Physics.Simulate(Dt);
            }
            for (int f = 0; f < 90; f++) Step(0f, power, true);   // it settles on its lever
            if (rolling > 0f) for (int f = 0; f < 9000 && car.speedKmh < rolling; f++) Step(1f, 1f, false);   // up to speed as a sound car, then the test
            Vector3 p0 = car.Body.position; int n = Mathf.RoundToInt(seconds / Dt);
            for (int f = 0; f < n; f++)
            {
                Step(foot, power, false);
                Vector3 p = car.Body.position, v = car.Body.linearVelocity, w = car.Body.angularVelocity; float kmh = v.magnitude * 3.6f;
                foreach (float x in new[] { p.x, p.y, p.z, v.x, v.y, v.z, w.x, w.y, w.z, car.currentRPM }) d.bits.Add(Bits(x));
                d.bits.Add(car.currentGear); d.speed.Add(kmh); d.best = Mathf.Max(d.best, kmh); d.kmh = kmh;
                if (d.to60 < 0f && kmh >= 96.56f) d.to60 = (f + 1) * Dt;
            }
            d.met = Vector3.Distance(p0, car.Body.position); if (Vector3.Dot(car.Body.position - p0, slope * Vector3.forward) < 0f) d.met = -d.met;
            if (!car.anyWheelGrounded || Mathf.Abs(car.Body.position.x) > 30f) Check(false, "the car is on its line at the end", car.Body.position.ToString());
            UnityEngine.Object.DestroyImmediate(BumpStopShots.world); BumpStopShots.world = null;
            return d;
        }

        static string Apart(Drive a, Drive b)
        {
            int at = -1; for (int i = 0; i < a.bits.Count && at < 0; i++) if (a.bits[i] != b.bits[i]) at = i / 11;
            if (at < 0) return "";
            float most = 0f; for (int i = 0; i < a.speed.Count; i++) most = Mathf.Max(most, Mathf.Abs(a.speed[i] - b.speed[i]));
            return "first apart at step " + at + ", at most " + most.ToString("0.000000") + " km/h";
        }

        public static void Run()
        {
            log.Clear(); fails = 0;
            var modeWas = Physics.simulationMode; float dtWas = Time.fixedDeltaTime; bool was = CarController.WeakEngineDragOn;
            try
            {
                Physics.simulationMode = SimulationMode.Script; Time.fixedDeltaTime = Dt;
                Factor(); Table();
            }
            catch (Exception e) { fails++; Line("FAIL " + e); }
            finally { CarController.WeakEngineDragOn = was; Physics.simulationMode = modeWas; Time.fixedDeltaTime = dtWas; }
            Line(fails == 0 ? "THE SOUND CAR IS THE SAME TO THE BIT" : fails + " FAIL");
            string to = Environment.GetEnvironmentVariable("PSX_VISIT_OUT"); if (string.IsNullOrEmpty(to)) to = Path.GetDirectoryName(Application.dataPath);
            Directory.CreateDirectory(to);
            File.WriteAllText(Path.Combine(to, "PSXRacing_weak_drag.txt"), log.ToString());
        }

        /// <summary>The factor itself over every pedal and a range of drags, and the push of a career car with nothing wrong.</summary>
        static void Factor()
        {
            CarController.WeakEngineDragOn = true; int asked = 0, other = 0;
            for (int p = 0; p <= 1000; p++) for (int b = -200; b <= 200; b++)
            { float f = b * 23.7f, g = f; g *= CarController.WeakEngineDrag(p / 1000f, 1f); asked++; if (Bits(f) != Bits(g)) other++; }
            Check(other == 0, "the drag of a sound car, times the factor", other + " of " + asked + " changed a bit");
            var agg = LifeSim.FaultCatalog.Aggregate_(new LifeSim.OwnedCar { specId = "toyota_mr2_1600_g__86" });
            Check(Bits(agg.accelMult) == Bits(1f), "a career car without a fault has the whole push", agg.accelMult.ToString("R"));
        }

        static void Table()
        {
            Func<Drive, string> away = d => d.met.ToString("0.0") + " m " + d.kmh.ToString("0.0") + " km/h", end = d => d.kmh.ToString("0.0") + " km/h", most = d => d.best.ToString("0.0") + " km/h";
            var rows = new List<(string what, bool hill, float foot, float s, float roll, Func<Drive, string> say)>
            {
                ("pulling away, flat, 0.6 of the pedal, 3 s", false, 0.6f, 3f, 0f, away),
                ("pulling away, 5 % up, 0.6 of the pedal, 3 s", true, 0.6f, 3f, 0f, away),
                ("pulling away, 5 % up, the whole pedal, 3 s", true, 1f, 3f, 0f, away),
                ("0 to 60 mph and the top speed, whole pedal", false, 1f, 90f, 0f, d => (d.to60 > 0f ? d.to60.ToString("0.00") + " s" : "never") + ", " + d.best.ToString("0.0") + " km/h"),
                ("what 0.6 of the pedal reaches in 60 s", false, 0.6f, 60f, 0f, most),
                ("off the pedal at 100 km/h, 3 s later", false, 0f, 3f, 100f, end),
                ("a tenth of the pedal from 100 km/h, 3 s later", false, 0.1f, 3f, 100f, end),
            };
            foreach (var id in new[] { "toyota_mr2_1600_g__86", "mitsubishi_3000gt_sl__j___96", "dodge_charger_super_bee_426_hemi__71" })
            {
                var spec = CarCatalog.All.First(s => s.id == id);
                Line(""); Line(spec.name + "                                     without  ->  with the cure");
                foreach (float w in new[] { 1f, 0.77f, 0.48f, 0.29f })
                    foreach (var r in rows)
                    {
                        var a = One(spec, r.hill, w, false, r.foot, r.s, r.roll); var b = One(spec, r.hill, w, true, r.foot, r.s, r.roll);
                        string line = "x" + w.ToString("0.00") + "  " + r.what.PadRight(48) + r.say(a) + "  ->  " + r.say(b);
                        if (w < 1f && r.foot > 0f) { Line("        " + line); continue; }
                        // The bench itself: twice without the cure. If those two differ, a difference says nothing.
                        string bench = Apart(a, One(spec, r.hill, w, false, r.foot, r.s, r.roll)), got = Apart(a, b);
                        Check(got == "" && bench == "", line, (got == "" ? "every bit the same in " + a.speed.Count + " steps" : got) + (bench == "" ? "" : "; THE BENCH DOES NOT REPEAT: " + bench));
                    }
            }
        }
    }
}
