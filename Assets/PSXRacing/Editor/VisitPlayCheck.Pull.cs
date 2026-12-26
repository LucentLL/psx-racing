using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using PSXRacing.City;
using PSXRacing.LifeSim;
using PSXRacing.Town;

namespace PSXRacing.EditorTools
{
    /// <summary>Everything that acts on the car, once a physics step (VisitPlayCheck, PSX_VISIT_PULL=1): the box, the pedals, what each
    /// wheel carries and stands on, what the body touches, the engine's push with and without the car's faults, the engine's drag, the hill.</summary>
    public class PullProbe : MonoBehaviour
    {
        const BindingFlags Any = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        public CarController car;
        public readonly StringBuilder rows = new StringBuilder();
        public readonly Dictionary<string, int> touched = new Dictionary<string, int>();
        public float push, pushSound, drag, hill, against; public int steps, pushedBack;
        readonly Dictionary<string, FieldInfo> fields = new Dictionary<string, FieldInfo>();
        string now = ""; float nowPush; float t0 = -1f;

        T F<T>(string name)
        {
            if (!fields.TryGetValue(name, out var f)) fields[name] = f = typeof(CarController).GetField(name, Any);
            return (T)f.GetValue(car);
        }

        public static string Head => "t,ahead_kmh,gear,clutch,rpm,throttle,brake,handbrake,parked,onmark,wheelspin,uphill_deg,push_sound_N,push_N,engine_drag_N,hill_N,rolling_N,left_N,load_fl,load_fr,load_rl,load_rr,grip_fl,grip_fr,grip_rl,grip_rr,locked,on_fl,on_fr,on_rl,on_rr,touch,touch_N";

        void FixedUpdate()
        {
            if (car == null) return;
            if (t0 < 0f) t0 = Time.time;
            float ratio = car.currentGear == -1 ? -car.reverseRatio : car.gearRatios[Mathf.Clamp(car.currentGear, 1, car.gearRatios.Length) - 1];
            float over = ratio * car.finalDrive * car.drivetrainEfficiency / car.wheelRadius, pedal = car.throttleInput;
            pushSound = car.GetTorqueAtRPM(car.currentRPM) * pedal * over;
            push = pushSound * car.faultAccelMult * car.heatAccelMult;
            float norm = Mathf.Clamp01((car.currentRPM - car.idleRPM) / Mathf.Max(car.redlineRPM - car.idleRPM, 1f));
            drag = pedal < 0.99f && Mathf.Abs(car.forwardSpeed) > 0.5f ? CarController.EngineBrakeTorque(car.engineBrakePeakNm, norm, pedal, car.engineBrakeFracIdle, car.engineBrakeFracRedline) * over : 0f;
            hill = car.massKg * 9.81f * car.transform.forward.y;
            float left = push - drag - hill - car.rollingResistance * Mathf.Clamp01(Mathf.Abs(car.forwardSpeed));
            steps++; if (pedal > 0.3f && left < 0f) pushedBack++;
            var load = F<float[]>("wheelLoad"); var grip = F<float[]>("wheelGrip"); var locked = F<bool[]>("wheelLocked"); var at = F<Vector3[]>("wheelLocalPos");
            string C(float v, string f) => v.ToString(f, System.Globalization.CultureInfo.InvariantCulture);
            rows.Append(C(Time.time - t0, "0.00")).Append(',').Append(C(car.forwardSpeed * 3.6f, "0.00")).Append(',').Append(car.currentGear).Append(',')
                .Append(C(Mathf.Clamp01(Mathf.Abs(car.forwardSpeed) / car.clutchEngageSpeed), "0.00")).Append(',').Append(C(car.currentRPM, "0")).Append(',')
                .Append(C(pedal, "0.00")).Append(',').Append(C(car.brakeInput, "0.00")).Append(',').Append(car.handbrakeInput ? 1 : 0).Append(',').Append(car.Parked ? 1 : 0).Append(',').Append(car.OnMark ? 1 : 0).Append(',')
                .Append(C(car.wheelSpin, "0.00")).Append(',').Append(C(Mathf.Asin(car.transform.forward.y) * Mathf.Rad2Deg, "0.0")).Append(',')
                .Append(C(pushSound, "0")).Append(',').Append(C(push, "0")).Append(',').Append(C(drag, "0")).Append(',').Append(C(hill, "0")).Append(',').Append(C(car.rollingResistance, "0")).Append(',').Append(C(left, "0"));
            for (int i = 0; i < 4; i++) rows.Append(',').Append(C(load[i], "0"));
            for (int i = 0; i < 4; i++) rows.Append(',').Append(C(grip[i], "0.00"));
            rows.Append(',').Append(string.Concat(locked.Select(l => l ? '1' : '0')));
            for (int i = 0; i < 4; i++)
                rows.Append(',').Append(Physics.Raycast(car.transform.TransformPoint(at[i]) + car.transform.up * 0.3f, -car.transform.up, out var hit, 2.5f, (1 << 0) | (1 << CityWorld.RoadLayer) | (1 << CityWorld.SolidLayer), QueryTriggerInteraction.Ignore) ? hit.collider.name.Replace(',', ' ') : "nothing");
            rows.Append(',').Append(now).Append(',').Append(C(nowPush, "0")).Append('\n');
            now = ""; nowPush = 0f;
        }

        void Touch(Collision c)
        {
            string n = c.collider.name.Replace(',', ' ');
            touched[n] = touched.TryGetValue(n, out int k) ? k + 1 : 1;
            float f = Vector3.Dot(c.impulse, car.transform.forward) / Time.fixedDeltaTime;
            now += (now.Length > 0 ? " + " : "") + n; nowPush += f; against = Mathf.Min(against, f);
        }
        void OnCollisionEnter(Collision c) => Touch(c);
        void OnCollisionStay(Collision c) => Touch(c);
    }

    public partial class PhoneFootCheckRunner
    {
        /// <summary>The same place on the street, one car after another: without its faults, with a set rolled for its miles, with the worst set.</summary>
        IEnumerator SellersPull()
        {
            yield return There(S.newspaper[0]);
            if (CityVisit.Here == null) { Done(); yield break; }
            var here = CityVisit.Here; var car = CityMode.Instance.player;
            yield return Out();
            FloorsLoseTheirNeighbour();
            var v = Viewings.ByKey(S, Viewings.KeyOf(S.newspaper[0]));
            v.driveAsked = true; v.driveRefused = false; v.testDrove = false; v.car.fuel = 60f;
            ((ISpotHost)here).TestDrive(v);
            yield return Until(() => CityVisit.Driving && !(bool)Of(here, "busy"), 20f);
            Vector3 at = car.transform.position; var way = car.transform.rotation;
            var under = typeof(CityVisit).GetMethod("Under", Any, null, new[] { typeof(OwnedCar) }, null);
            var probe = car.gameObject.AddComponent<PullProbe>();
            foreach (var (spec, miles) in new[] { ("toyota_mr2_1600_g__86", 199930f), ("mitsubishi_3000gt_sl__j___96", 46864f), ("dodge_charger_super_bee_426_hemi__71", 328925f) })
            {
                var sheet = CarCatalog.Get(spec);
                if (sheet == null) { Check(false, spec + " is in the catalog"); continue; }
                string origin = string.IsNullOrEmpty(sheet.origin) ? "jpn" : sheet.origin;
                var rolls = Enumerable.Range(0, 400).Select(_ => FaultCatalog.RollUsedFaults(45, miles, origin)).OrderBy(Power).ToList();
                PhoneFootPlayCheck.log.AppendLine("  note " + sheet.name + ": 400 sellers, power left: worst " + Power(rolls[0]).ToString("0.00") + ", every tenth under " + Power(rolls[40]).ToString("0.00") + ", half under " + Power(rolls[200]).ToString("0.00"));
                foreach (var (set, faults) in new[] { ("no faults", new List<CarFault>()), ("half of all", rolls[200]), ("every tenth", rolls[40]), ("the worst", rolls[0]) })
                    foreach (float pedal in new[] { 0.6f, 1f })
                    {
                        var one = new OwnedCar { id = v.car.id, specId = spec, displayName = sheet.name, odoMiles = miles, fuel = 60f, engine = 45, tires = 45, carHP = 45, paint = 45, faults = faults };
                        CoolingModel.Seed(one, 45);
                        under.Invoke(here, new object[] { one });
                        yield return Put(car, at + Vector3.up * 0.2f, way, 1.5f);
                        probe.car = null; probe.rows.Clear(); probe.touched.Clear(); probe.steps = probe.pushedBack = 0; probe.against = 0f; probe.car = car;
                        Vector3 from = car.transform.position, nose = car.transform.forward;
                        InputSystem.QueueStateEvent(pad, new GamepadState { rightTrigger = pedal });
                        yield return new WaitForSeconds(3f);
                        float came = Vector3.Dot(car.transform.position - from, nose), kmh = car.speedKmh, ps = probe.pushSound, p = probe.push, d = probe.drag, hl = probe.hill;
                        probe.car = null;
                        InputSystem.QueueStateEvent(pad, new GamepadState { leftTrigger = 1f });
                        yield return new WaitForSeconds(1.5f);
                        InputSystem.QueueStateEvent(pad, new GamepadState());
                        string name = spec + "_" + set.Replace(' ', '_') + "_" + Mathf.RoundToInt(pedal * 100f);
                        File.WriteAllText(Path.Combine(PhoneFootPlayCheck.Shots, name + ".csv"), PullProbe.Head + "\n" + probe.rows);
                        string sum = came.ToString("0.0") + " m, " + kmh.ToString("0.0") + " km/h after 3 s; push " + p.ToString("0") + " N (sound " + ps.ToString("0") + "), engine drag " + d.ToString("0") + ", hill " + hl.ToString("0") + "; " +
                                     probe.pushedBack + " of " + probe.steps + " steps with less push than drag; body touches " + (probe.touched.Count == 0 ? "nothing" : string.Join(", ", probe.touched.Select(k => k.Key + " x" + k.Value))) +
                                     "; faults " + (faults.Count == 0 ? "none" : string.Join(", ", faults.Select(f => f.id)));
                        Check(came > 5f, sheet.name + ", " + set + " x" + Power(faults).ToString("0.00") + ", throttle " + pedal.ToString("0.0") + ": it moves off", sum);
                    }
            }
            Destroy(probe);
            Done();
        }

        /// <summary>WoodFloor.Steps when the neighbours' ground is dropped between two of its slices: at every slice in turn. No fault, and the
        /// floor is asked for again.</summary>
        void FloorsLoseTheirNeighbour()
        {
            var trees = CityMeshTrees.Instance; var map = CityWorld.Active != null ? CityWorld.Active.Map : null;
            if (trees == null || map == null) { Check(false, "the wood's floor: a city with trees"); return; }
            trees.FloorsAgain();
            var jobs = (IList)typeof(CityMeshTrees).GetField("floorJobs", Any).GetValue(trees);
            var ground = typeof(CityMeshTrees).GetMethod("GroundOf", Any);
            int floors = 0, cuts = 0, lost = 0, broke = 0; string first = null;
            var v = new List<Vector3>(); var n = new List<Vector3>(); var uv = new List<Vector2>(); var c = new List<Color32>(); var t = new List<int>();
            for (int j = 0; j < jobs.Count && floors < 6; j++)
            {
                var job = jobs[j]; int tx = (int)Of(job, "tx"), tz = (int)Of(job, "tz");
                var models = (List<CityTrees.Tree>)Of(job, "models"); var cards = (List<CityTrees.Tree>)Of(job, "cards");
                for (int cut = 0; cut < 400; cut++)
                {
                    var stand = new List<GameObject>();
                    MeshRenderer Copy(int x, int z)
                    {
                        var mr = ground.Invoke(trees, new object[] { x, z }) as MeshRenderer;
                        if (mr == null) return null;
                        var go = new GameObject("GroundCopy"); go.transform.position = mr.transform.position;
                        go.AddComponent<MeshFilter>().sharedMesh = Instantiate(mr.GetComponent<MeshFilter>().sharedMesh);
                        var r = go.AddComponent<MeshRenderer>(); r.sharedMaterials = mr.sharedMaterials; stand.Add(go);
                        return r;
                    }
                    int slices = 0, fives = 0; bool dropped = false, over = false;
                    try
                    {
                        var run = WoodFloor.Steps(map, tx, tz, Copy, models, cards, v, n, uv, c, t);
                        while (run.MoveNext())
                        {
                            slices++;
                            if (run.Current != 5 || fives++ != cut) continue;
                            dropped = true;
                            var last = stand[stand.Count - 1]; DestroyImmediate(last.GetComponent<MeshFilter>().sharedMesh); DestroyImmediate(last); stand.RemoveAt(stand.Count - 1);
                        }
                        over = !dropped;
                        if (dropped && WoodFloor.Missing == 0) lost++;
                    }
                    catch (Exception e) { broke++; first ??= tx + "_" + tz + ", slice " + slices + ": " + e.GetType().Name; }
                    foreach (var g in stand) { DestroyImmediate(g.GetComponent<MeshFilter>().sharedMesh); DestroyImmediate(g); }
                    if (over) break;
                    cuts++;
                }
                floors++;
            }
            trees.FloorsAgain();
            Check(floors > 0 && cuts > 0 && broke == 0, "the wood's floor: a neighbour's ground dropped between its slices", floors + " floors, " + cuts + " cuts, " + broke + " broke" + (first != null ? " (" + first + ")" : "") + ", " + lost + " not asked for again");
        }

        static float Power(List<CarFault> faults) => faults.Aggregate(1f, (m, f) => m * FaultCatalog.Effect(f.id).accelMult);
    }
}
