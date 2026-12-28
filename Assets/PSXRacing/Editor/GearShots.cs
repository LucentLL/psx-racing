using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using PSXRacing.LifeSim;
using PSXRacing.OnFoot;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// UNDER THE CAR (LAB "undercar"), in the running game: the owner's 180SX shape at home, on the lift, on stands, with a wheel off,
    /// on its roof and steered. Every place is photographed with the row OFF and ON from where a player can stand, and measured:
    ///   * driving and standing on its wheels: OFF and ON give the same picture, and nothing of the kit is loaded;
    ///   * rays from below: how much of the footprint lets the sky through the car (OFF beside ON);
    ///   * no part of the kit inside a tire, over steering and travel;
    ///   * the frame before and after the floor changes over; the cost of every step of the load.
    ///   PSX_UNDERCAR is left unset (the check flips the row). Writes Screenshots/undercar/*.png and PSXRacing_undercar.txt.
    /// </summary>
    public static class GearShots
    {
        internal static readonly StringBuilder log = new StringBuilder();
        internal static int failures;
        internal const string Key = "fastback_96";
        /// <summary>PSX_GEAR_HOUR: the hour of the day (TimeOfDay's number), else the afternoon. The pictures carry it in their name.</summary>
        internal static int Hour => int.TryParse(System.Environment.GetEnvironmentVariable("PSX_GEAR_HOUR"), out int h) ? h : TimeOfDay.Afternoon;

        public static void Run()
        {
            log.Clear(); failures = 0;
            var spec = CarCatalog.All.FirstOrDefault(s => { var d = CarModelLibrary.LoadFor(s); return d != null && d.key == Key; });
            var scenes = EditorBuildSettings.scenes;
            string path = "Assets/PSXRacing/Scenes/Town.unity";
            if (spec == null || !File.Exists(path)) { Check(false, "a catalog car on " + Key + " and the town"); Finish(); EditorApplication.Exit(1); return; }
            LifeSimManager.StartNewGame("Under Check", 24, 0);
            var S = LifeSimManager.State;
            S.cars.Clear(); S.activeCar = null; S.garageSlots = 6; S.money = 100000;
            CarMarket.MakeOwnedCar(S, spec, 80, 60000f, 4000);
            CarMarket.MakeOwnedCar(S, spec, 80, 61000f, 4000);
            S.ActiveCar.fuel = 80f;
            Toolbox.Buy(S, Toolbox.Lift);
            LifeSimManager.Save();
            var car = S.ActiveCar;
            RaceHandoff.ClearAll();
            RaceHandoff.FromLifeSim = true; RaceHandoff.FreeRoam = true; RaceHandoff.ArriveOnFoot = true; RaceHandoff.NoCar = false;
            RaceHandoff.TimeOfDayIndex = Hour;
            RaceHandoff.CarId = car.id; RaceHandoff.CarSpecId = car.specId; RaceHandoff.StartFuelPct = car.fuel;
            LifeHomeScreen.FillCarRequestFor(S, car);
            log.AppendLine($"UNDER THE CAR: {spec.name}, {SystemInfo.graphicsDeviceName}, car HD {CarHD.Want}");
            EditorSceneManager.OpenScene(path);
            EditorSettings.enterPlayModeOptionsEnabled = true;
            EditorSettings.enterPlayModeOptions = EnterPlayModeOptions.DisableDomainReload;
            EditorApplication.playModeStateChanged += OnState;
            EditorApplication.EnterPlaymode();
        }

        static void OnState(PlayModeStateChange s)
        {
            if (s != PlayModeStateChange.EnteredPlayMode) return;
            EditorApplication.playModeStateChanged -= OnState;
            new GameObject("GearShotsRunner").AddComponent<GearShotsRunner>();
        }

        internal static void Check(bool ok, string what, object got = null)
        {
            if (!ok) failures++;
            Say("  " + (ok ? "ok   " : "FAIL ") + what + (got != null ? "  [" + got + "]" : ""));
        }
        internal static string Report => Path.Combine(Path.GetDirectoryName(Application.dataPath), "PSXRacing_undercar.txt");
        internal static void Say(string s) { log.AppendLine(s); Debug.Log("[UNDERCAR] " + s); File.WriteAllText(Report, log.ToString()); }
        internal static void Finish() => Say(failures == 0 ? "UNDER THE CAR OK" : "UNDER THE CAR FAILED (" + failures + ")");
    }

    public class GearShotsRunner : MonoBehaviour
    {
        const BindingFlags Any = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
        static void Check(bool ok, string what, object got = null) => GearShots.Check(ok, what, got);
        static void Say(string s) => GearShots.Say(s);
        GarageWorld home;
        CarController car;
        CarBody cb;
        InspectionGear gear;

        void Awake() { DontDestroyOnLoad(gameObject); end = Time.realtimeSinceStartup + 1700f; }
        float end;
        void Update() { if (Time.realtimeSinceStartup > end) { Check(false, "hard stop"); GearShots.Finish(); EditorApplication.Exit(1); } }

        IEnumerator Start()
        {
            var it = Body();
            float stop = Time.realtimeSinceStartup + 1500f;
            while (true)
            {
                bool more;
                try { more = it.MoveNext(); } catch (System.Exception e) { Check(false, "threw", e); break; }
                if (!more) break;
                if (Time.realtimeSinceStartup > stop) { Check(false, "timeout"); break; }
                yield return it.Current;
            }
            GearShots.Finish();
            EditorApplication.Exit(GearShots.failures == 0 ? 0 : 1);
        }

        // (nested steps are run inline, so that an exception anywhere is caught above)
        IEnumerator Body()
        {
            InspectionGear.On = false;
            float t0 = Time.realtimeSinceStartup;
            while (!HomeArrival.Settled && Time.realtimeSinceStartup - t0 < 60f) yield return null;
            for (int i = 0; i < 8; i++) yield return null;
            home = FindAnyObjectByType<GarageWorld>();
            car = home != null ? home.liveCar : null;
            Check(car != null && home.embedded, "at home on foot, the car with the keys in the garage");
            if (car == null) yield break;
            cb = car.GetComponent<CarBody>();
            gear = car.GetComponent<InspectionGear>();
            Check(cb.Def.key == GearShots.Key && gear != null && !gear.Inspecting, "the live car is " + GearShots.Key, cb.Def.key);
            var bay = home.bays[0];
            Vector3 mid = bay.position, f = bay.forward, r = bay.right;

            // ---- on its wheels: nothing changes ----
            Time.timeScale = 0f;
            for (int i = 0; i < 3; i++) yield return null;
            Vector3 eye = mid + f * 3.1f + r * 1.5f + Vector3.up * 1.6f, at = mid + Vector3.up * 0.5f;
            var a = Shot("ground_off", eye, at);
            InspectionGear.On = true;
            for (int i = 0; i < 6; i++) yield return null;
            var b = Shot("ground_on", eye, at);
            var gap = Differ(a, b);
            Check(gap.worst <= 2, "standing on its wheels the picture is the same OFF and ON", $"worst step {gap.worst}, {gap.share:P2} of the pixels differ");
            Check(gear.Motion == null && FindObjectsByType<InspectionKit>(FindObjectsInactive.Include, FindObjectsSortMode.None).Length == 0, "on its wheels nothing of the kit is made");
            Time.timeScale = 1f;

            // ---- the lift, the row OFF: today's picture ----
            InspectionGear.On = false;
            var states = (IList)typeof(GarageWorld).GetField("bayStates", Any).GetValue(home);
            var stType = typeof(GarageWorld).GetNestedType("BayState", Any);
            object live = null, parked = null;
            foreach (var s in states)
            {
                if ((bool)stType.GetField("live").GetValue(s)) live = s;
                else if (stType.GetField("shell").GetValue(s) as Transform != null) parked = s;
            }
            var raise = typeof(GarageWorld).GetMethod("SetRaise", Any);
            void Raise(object s, Toolbox.Raise to, bool now) => raise.Invoke(home, new object[] { s, to, now });
            float High(object s) => (float)stType.GetField("height").GetValue(s);
            Check(live != null && parked != null, "a live car in the garage and one of its kind on the lawn");
            Raise(live, Toolbox.Raise.Lift, true);
            for (int i = 0; i < 4; i++) yield return null;
            LiftShots("lift_off", mid, f, r);
            Rays("lift OFF", cb.bodyFilter.transform, new[] { cb.bodyFilter });

            // ---- the row goes ON with the car up there: the change-over ----
            InspectionGear.On = true;
            float prep0 = Time.realtimeSinceStartup;
            int frames = 0;
            var sw = new System.Diagnostics.Stopwatch();
            var steps = new StringBuilder();
            while (!gear.Inspecting && frames < 600)
            {
                yield return null;
                sw.Restart(); gear.Refresh(); sw.Stop();
                if (sw.Elapsed.TotalMilliseconds > 0.3) steps.Append($" {sw.Elapsed.TotalMilliseconds:0.0}");
                frames++;
            }
            Check(gear.Inspecting, "the row switched ON with the car on the lift: the parts come", $"{frames} frames, {Time.realtimeSinceStartup - prep0:0.0} s; steps over 0.3 ms:{steps}");
            for (int i = 0; i < 4; i++) yield return null;
            LiftShots("lift_on", mid, f, r);
            var kit = gear.GetComponentInChildren<InspectionKit>();
            Rays("lift ON", cb.bodyFilter.transform, kit.GetComponentsInChildren<MeshFilter>().Append(Shell()).ToArray());
            Report(kit);
            Tires("on the lift, wheels hanging");

            // ---- down and up again: the frames either side of the change ----
            Raise(live, Toolbox.Raise.Ground, true);
            for (int i = 0; i < 6; i++) yield return null;
            Check(!gear.Inspecting && !cb.bodyRenderer.forceRenderingOff && !kit.gameObject.activeInHierarchy, "back on its wheels the car is the driving car");
            Vector3 low = mid + f * 3.4f + r * 2.1f + Vector3.up * 1.62f;
            var before = Shot("switch_before", low, mid + Vector3.up * 0.35f);
            typeof(GarageWorld).GetMethod("SetRaise", Any).Invoke(home, new object[] { live, Toolbox.Raise.Lift, false });
            int guard = 0;
            while (!gear.Inspecting && guard++ < 200) yield return null;
            var after = Shot("switch_after", low, mid + Vector3.up * 0.35f);
            gap = Differ(before, after);
            Say($"  the change-over: car {High(live) * 100f:0.0} cm up when the floor changed, {gap.share:P1} of the picture differs, worst step {gap.worst}");
            while (High(live) < 1.4f && guard++ < 2000) yield return null;

            // ---- stands ----
            Raise(live, Toolbox.Raise.Ground, true);
            for (int i = 0; i < 4; i++) yield return null;
            foreach (bool on in new[] { false, true })
            {
                InspectionGear.On = on;
                Raise(live, Toolbox.Raise.Stands, true);
                for (int i = 0; i < 40 && gear.Inspecting != on; i++) yield return null;
                for (int i = 0; i < 3; i++) yield return null;
                string w = on ? "on" : "off";
                Shot("stands_front_" + w, mid + f * 3.6f + r * 1.2f + Vector3.up * 1.0f, mid + f * 0.9f + Vector3.up * 0.55f);
                Shot("stands_side_" + w, mid + f * 1.5f - r * 1.7f + Vector3.up * 0.95f, mid + f * 1.2f + Vector3.up * 0.65f);
            }
            Raise(live, Toolbox.Raise.Ground, true);
            for (int i = 0; i < 4; i++) yield return null;

            // ---- a wheel off: the yard's shell on blocks, out on the drive ----
            var yard = home.bays.Length > 1 ? home.bays[1] : bay;
            var blocks = typeof(GarageWorld).GetField("toolMaterial", Any).GetValue(home) as Material;
            foreach (int which in new[] { 1, 4 })
                foreach (bool on in new[] { false, true })
                {
                    InspectionGear.On = on;
                    var spec = CarCatalog.Get(LifeSimManager.State.ActiveCar.specId);
                    var shell = CarShell.Spawn(yard, cb.Def, 0, out _, missingWheels: which, blockMat: blocks, widthMm: spec.widthMm, spec: spec);
                    var g = shell.GetComponent<InspectionGear>();
                    for (int i = 0; i < 60 && (g == null || g.Inspecting != on); i++) yield return null;
                    for (int i = 0; i < 3; i++) yield return null;
                    var hub = shell.TransformPoint(new Vector3(-0.73f, 0.32f, which == 1 ? 1.24f : -1.24f));
                    string w = (which == 1 ? "front" : "rear") + (on ? "_on" : "_off");
                    Shot("wheeloff_" + w, hub - shell.right * 1.25f + shell.forward * (which == 1 ? 0.55f : -0.55f) + Vector3.up * 0.75f, hub);
                    Destroy(shell.gameObject);
                    yield return null;
                }

            // ---- on its roof on the drive ----
            InspectionGear.On = true;
            var rb = car.Body;
            foreach (var m in car.GetComponents<MonoBehaviour>()) if (m is CarBodyLean) m.enabled = false;
            car.enabled = false;
            rb.isKinematic = true;
            Vector3 roofAt = yard.position + Vector3.up * 1.27f;
            var over = Quaternion.LookRotation(yard.forward, Vector3.down);
            rb.interpolation = RigidbodyInterpolation.None;
            rb.position = roofAt; rb.rotation = over;
            car.transform.SetPositionAndRotation(roofAt, over);
            for (int i = 0; i < 60 && !gear.Inspecting; i++) yield return null;
            Check(gear.Inspecting, "on its roof the running gear shows");
            foreach (var (steer, squash, tag) in new[] { (-34f, 0f, "left_hanging"), (34f, car.BumpLimit(0) + CarController.BumpMargin, "right_at_the_stop"), (34f, 0.11f, "right_pressed"), (0f, 0.06f, "straight") })
            {
                Wheels(steer, squash);
                for (int i = 0; i < 2; i++) { yield return null; Wheels(steer, squash); }
                // (at the car's own hard stop the wheels ride past what the kit can follow: measured and written down, not a pass;
                //  whether the game gets there while the parts show is what the rolls below find out)
                Tires("on its roof, steer " + steer + ", " + tag, squash > 0.2f);
                Say("    the wheels ride " + string.Join(", ", Enumerable.Range(0, 4).Select(i => $"{Ride(i) * 1000f:0} mm (kit {gear.Motion.GetWheel(i).travelM * 1000f:0})")));
                Vector3 c = yard.position, yf = yard.forward, yr = yard.right;
                Shot("roof_front_" + tag, c + yf * 2.9f + yr * 1.5f + Vector3.up * 1.62f, c + yf * 1.0f + Vector3.up * 0.9f);
                if (steer == 0f)
                {
                    Shot("roof_side", c - yr * 2.6f + Vector3.up * 1.62f, c + Vector3.up * 0.9f);
                    Shot("roof_rear", c - yf * 3.0f + yr * 1.4f + Vector3.up * 1.62f, c - yf * 0.9f + Vector3.up * 0.9f);
                }
            }
            InspectionGear.On = false;
            for (int i = 0; i < 3; i++) yield return null;
            Check(!gear.Inspecting && gear.Motion == null, "the row switched OFF: the parts are gone from memory");
            Shot("roof_side_off", yard.position - yard.right * 2.6f + Vector3.up * 1.62f, yard.position + Vector3.up * 0.9f);
            InspectionGear.On = true;
            for (int i = 0; i < 60 && !gear.Inspecting; i++) yield return null;
            var back = yard.position + Vector3.up * 0.35f;
            rb.position = back; rb.rotation = yard.rotation;
            car.transform.SetPositionAndRotation(back, yard.rotation);
            gear.Refresh();
            Check(!gear.Inspecting && !cb.bodyRenderer.forceRenderingOff, "set upright again it is the driving car in the same frame");

            // ---- a real roll, by the game's own physics: how far do the wheels ride while the parts show, and do they follow? ----
            car.enabled = true;
            foreach (var m in car.GetComponents<MonoBehaviour>()) if (m is CarBodyLean) m.enabled = true;
            // (a fixed step per frame: the software renderer's own 12 frames a second would miss the landing)
            float most = -1f, off = 0f; int shown = 0, all = 0, over35 = 0; string peak = "";
            var drawn = gameObject.AddComponent<GearDrawn>(); drawn.gear = gear; drawn.ride = Ride;
            Time.captureDeltaTime = 0.02f;
            foreach (var (tilt, spin, side, fall) in new[] { (75f, 3.5f, 3f, 0f), (-80f, -5f, -4f, 0f), (150f, 2f, 1f, 0f), (80f, -2.5f, 2f, 5f), (-80f, 2.5f, -2f, 5f), (72f, -1f, 0f, 7f), (-72f, 1f, 0f, 7f), (78f, -4f, 6f, 3f) })
            {
                rb.isKinematic = false;
                var up = yard.position + yard.forward * 6f + Vector3.up * 1.3f;
                var turn = yard.rotation * Quaternion.Euler(0f, 0f, tilt);
                rb.position = up; rb.rotation = turn; car.transform.SetPositionAndRotation(up, turn);
                rb.linearVelocity = yard.forward * 6f - yard.right * side + Vector3.down * fall; rb.angularVelocity = yard.forward * spin;
                for (int k = 0; k < 110; k++)
                {
                    yield return null; all++;
                    if (!gear.Inspecting) continue;
                    shown++;
                    for (int i = 0; i < 4; i++)
                    {
                        float h = Ride(i), lag = Mathf.Abs(h - gear.Motion.GetWheel(i).travelM);
                        if (h > gear.Motion.Rise) over35++;
                        if (h > most) { most = h; peak = $"start {tilt:0} deg, frame {k}, wheel {i}, up {car.transform.up.y:0.00}"; }
                        off = Mathf.Max(off, lag);
                    }
                }
            }
            Time.captureDeltaTime = 0f;
            Say($"  eight rolls: the parts showed in {shown} of {all} frames; highest wheel {most * 1000f:0} mm over its rest ({peak}); past the kit's {gear.Motion.Rise * 1000f:0} mm {over35} times; wheel and hub at most {off * 1000f:0} mm apart");
            Say($"    as drawn (after everything has moved): {drawn.frames} frames, highest wheel {drawn.most * 1000f:0} mm, past the kit's reach in {drawn.past} frames");
            Check(drawn.frames > 100 && drawn.off < 0.01f, "in the rolls every hub is drawn within 10 mm of its wheel", $"{drawn.off * 1000f:0.0} mm at most");
            Destroy(drawn);
            Shot("rolled", car.transform.position + yard.forward * 2.6f + yard.right * 2.2f + Vector3.up * 1.2f, car.transform.position);
            rb.isKinematic = true;

            // ---- the page with the wheels off ----
            foreach (bool on in new[] { false, true })
            {
                InspectionGear.On = on;
                var v = new GameObject("GearViewer").AddComponent<CarViewer>();
                yield return ViewerShot(v, on);
                Destroy(v.gameObject);
                yield return null;
            }

            // ---- other cars know nothing of it ----
            InspectionGear.On = true;
            var other = CarModelLibrary.Load("civic_eg");
            var o = CarShell.Spawn(yard, other, 0, out _, missingWheels: 1, blockMat: blocks);
            Check(o.GetComponent<InspectionGear>() == null, "a car without a kit gets nothing");
            Destroy(o.gameObject);

            // ---- garbage and time of a shown car ----
            Raise(live, Toolbox.Raise.Ground, true);
            var gp = ((Transform)stType.GetField("shell").GetValue(parked)).GetComponent<InspectionGear>();
            Raise(parked, Toolbox.Raise.Stands, true);
            for (int i = 0; i < 60 && !gp.Inspecting; i++) yield return null;
            Check(gp.Inspecting, "the parked one on the lawn on stands shows its parts too");
            var lawn = ((Transform)stType.GetField("bay").GetValue(parked));
            Shot("lawn_stands_on", lawn.position + lawn.forward * 3.2f + lawn.right * 1.6f + Vector3.up * 1.3f, lawn.position + Vector3.up * 0.6f);
            long was = System.GC.GetAllocatedBytesForCurrentThread();
            sw.Restart();
            for (int i = 0; i < 1000; i++) gp.Refresh();
            sw.Stop();
            long bytes = System.GC.GetAllocatedBytesForCurrentThread() - was;
            Check(bytes == 0, "a shown car makes no garbage", $"{bytes} bytes in 1000 updates, {sw.Elapsed.TotalMilliseconds / 1000.0:0.000} ms each");
        }

        IEnumerator ViewerShot(CarViewer v, bool on)
        {
            var spec = CarCatalog.Get(LifeSimManager.State.ActiveCar.specId);
            v.Show(spec);
            v.SetVisible(true);
            v.SetWheelsOff(true);
            for (int i = 0; i < 40; i++) { v.RenderNow(); yield return null; }
            var rt = v.Picture;
            if (rt == null) { Say("  (no picture from the viewer)"); yield break; }
            Save("page_wheels_" + (on ? "on" : "off"), rt);
        }

        MeshFilter Shell() => cb.bodyFilter.transform.Find("InspectionShell").GetComponent<MeshFilter>();

        void LiftShots(string tag, Vector3 mid, Vector3 f, Vector3 r)
        {
            // where a man stands under it: his eyes at 1.62
            Shot(tag + "_front", mid + f * 2.9f + r * 0.35f + Vector3.up * 1.55f, mid + f * 0.7f + Vector3.up * 2.0f);
            Shot(tag + "_under", mid + f * 0.2f + r * 0.15f + Vector3.up * 1.2f, mid + f * 1.6f + Vector3.up * 2.1f);
            Shot(tag + "_rear", mid - f * 2.6f - r * 0.5f + Vector3.up * 1.45f, mid - f * 0.6f + Vector3.up * 2.05f);
            Shot(tag + "_middle", mid + f * 1.0f - r * 0.45f + Vector3.up * 1.0f, mid - f * 0.9f + Vector3.up * 2.05f);
            Shot(tag + "_tank", mid - f * 0.5f + r * 0.1f + Vector3.up * 1.1f, mid - f * 1.55f + r * 0.1f + Vector3.up * 2.1f);
        }

        /// <summary>How far wheel i rides over its parked place, metres, in the kit's frame.</summary>
        float Ride(int i)
        {
            var k = gear.GetComponentInChildren<InspectionKit>().transform;
            return (k.InverseTransformPoint(car.wheelHubs[i].position).y - gear.Motion.Socket(i).y) * k.lossyScale.y;
        }

        void Wheels(float steer, float squash)
        {
            var ty = typeof(CarController);
            var ground = (bool[])ty.GetField("wheelGrounded", Any).GetValue(car);
            var travel = (float[])ty.GetField("suspensionCompression", Any).GetValue(car);
            for (int i = 0; i < 4; i++) { ground[i] = squash > 0f; travel[i] = squash; }
            ty.GetField("steerAngleDeg", Any).SetValue(car, steer);
            ty.GetMethod("UpdateWheelVisuals", Any).Invoke(car, new object[] { 0.02f });
            gear.Refresh();
        }

        /// <summary>The sky through the car: rays from below (straight and leaning), one side of a triangle only, as it is drawn.</summary>
        void Rays(string what, Transform frame, MeshFilter[] solids)
        {
            var root = new GameObject("rays");
            var cols = new List<MeshCollider>();
            foreach (var m in solids)
            {
                var go = new GameObject(m.name);
                go.transform.SetParent(root.transform, false);
                go.transform.SetPositionAndRotation(m.transform.position, m.transform.rotation);
                go.transform.localScale = m.transform.lossyScale;
                var c = go.AddComponent<MeshCollider>();
                c.sharedMesh = m.sharedMesh; cols.Add(c);
            }
            Physics.SyncTransforms();
            var t = car.transform;
            var spots = new StringBuilder();
            int n = 0, open = 0; var where = new Dictionary<string, int>();
            var dirs = new[] { Vector3.up, new Vector3(0.35f, 1f, 0f), new Vector3(-0.35f, 1f, 0f), new Vector3(0f, 1f, 0.35f), new Vector3(0f, 1f, -0.35f) };
            foreach (var d in dirs)
                for (float x = -0.68f; x <= 0.681f; x += 0.04f)
                    for (float z = -1.95f; z <= 1.951f; z += 0.05f)
                    {
                        var ray = new Ray(t.TransformPoint(new Vector3(x, 0.45f, z) - d * 0.8f), t.TransformDirection(d));
                        n++;
                        bool hit = false;
                        foreach (var c in cols) if (c.Raycast(ray, out _, 3f)) { hit = true; break; }
                        if (hit) continue;
                        open++;
                        if (open <= 24) spots.Append($" ({x:0.00} {z:0.00} lean {d.x:0.00} {d.z:0.00})");
                        string k = $"z {Mathf.Round(z * 2f) / 2f:0.0} x {(Mathf.Abs(x) < 0.4f ? "middle" : "side")}";
                        where.TryGetValue(k, out int q); where[k] = q + 1;
                    }
            Say($"  sky through the car, {what}: {open} of {n} rays ({100f * open / n:0.0} %) " + string.Join(", ", where.OrderByDescending(k => k.Value).Take(8).Select(k => k.Key + ": " + k.Value)) + spots);
            // how wide is the gap at the tail? half a millimetre a step
            foreach (float x in new[] { -0.56f, -0.36f, 0.56f })
            {
                float lo = 9f, hi = -9f;
                for (float z = -1.70f; z <= -1.60f; z += 0.0005f)
                {
                    var ray = new Ray(t.TransformPoint(new Vector3(x, -0.35f, z)), t.up);
                    bool hit = false;
                    foreach (var c in cols) if (c.Raycast(ray, out _, 3f)) { hit = true; break; }
                    if (!hit) { lo = Mathf.Min(lo, z); hi = Mathf.Max(hi, z); }
                }
                Say(hi < lo ? $"    tail, x {x:0.00}: closed" : $"    tail, x {x:0.00}: open from z {lo:0.0000} to {hi:0.0000} = {(hi - lo) * 1000f:0.0} mm");
            }
            foreach (var m in cols) m.enabled = false;
            Destroy(root);
        }

        void Report(InspectionKit kit)
        {
            var mf = kit.GetComponentsInChildren<MeshFilter>();
            long tris = 0, tex = 0; var seen = new HashSet<Texture>();
            foreach (var m in mf) tris += m.sharedMesh.GetIndexCount(0) / 3;
            foreach (var r in kit.GetComponentsInChildren<Renderer>())
                foreach (int id in r.sharedMaterial.GetTexturePropertyNameIDs())
                {
                    var x = r.sharedMaterial.GetTexture(id);
                    if (x != null && seen.Add(x)) tex += UnityEngine.Profiling.Profiler.GetRuntimeMemorySizeLong(x);
                }
            int stamped = PSXTexDecode.StampTree(kit.gameObject);
            Say($"  the kit: {tris} triangles in {mf.Length} parts, textures {tex / 1048576f:0.0} MB; the 16-bit stamp changes {stamped} of its materials");
            var hubs = car.wheelMeshes;
            string[] n = { "FL", "FR", "RL", "RR" };
            for (int i = 0; i < 4; i++)
            {
                var h = kit.GetComponentsInChildren<Transform>().First(x => x.name == "RG_Hub_" + n[i]);
                Check(Vector3.Distance(h.position, hubs[i].position) < 0.02f, "hub " + n[i] + " sits in its wheel", $"{Vector3.Distance(h.position, hubs[i].position) * 1000f:0.0} mm");
            }
        }

        /// <summary>Parts of the kit whose points lie in the rubber of a tire (between the rim's lip and the tread).</summary>
        void Tires(string when, bool measureOnly = false)
        {
            var kit = gear.GetComponentInChildren<InspectionKit>();
            var found = new Dictionary<string, float>();
            var v = new List<Vector3>();
            for (int i = 0; i < 4; i++)
            {
                var w = cb.wheelFilters[i];
                var bs = w.sharedMesh.bounds;
                float R = Mathf.Max(bs.extents.y, bs.extents.z), half = bs.extents.x;
                foreach (var m in kit.GetComponentsInChildren<MeshFilter>())
                {
                    m.sharedMesh.GetVertices(v);
                    var to = w.transform.worldToLocalMatrix * m.transform.localToWorldMatrix;
                    foreach (var p in v)
                    {
                        var q = to.MultiplyPoint3x4(p) - bs.center;
                        float rad = new Vector2(q.y, q.z).magnitude;
                        if (rad < R * 0.74f || rad > R - 0.004f || Mathf.Abs(q.x) > half - 0.004f) continue;
                        float deep = Mathf.Min(half - Mathf.Abs(q.x), R - rad);
                        found.TryGetValue(m.name, out float d); found[m.name] = Mathf.Max(d, deep);
                    }
                }
            }
            string list = string.Join(", ", found.OrderByDescending(k => k.Value).Select(k => $"{k.Key} {k.Value * 1000f:0} mm"));
            if (measureOnly) { Say($"  LIMIT parts in a tire: {when}  [{(found.Count == 0 ? "none" : list)}]"); return; }
            Check(found.Count == 0, "no part in a tire: " + when, found.Count == 0 ? null : list);
        }

        static (int worst, float share) Differ(Texture2D a, Texture2D b)
        {
            if (a == null || b == null) return (255, 1f);
            var p = a.GetPixels32(); var q = b.GetPixels32();
            int worst = 0, n = 0;
            for (int i = 0; i < p.Length; i++)
            {
                int d = Mathf.Max(Mathf.Abs(p[i].r - q[i].r), Mathf.Max(Mathf.Abs(p[i].g - q[i].g), Mathf.Abs(p[i].b - q[i].b)));
                if (d > worst) worst = d;
                if (d > 2) n++;
            }
            return (worst, (float)n / p.Length);
        }

        static string Dir { get { string d = Path.Combine(Path.GetDirectoryName(Application.dataPath), "Screenshots", "undercar"); Directory.CreateDirectory(d); return d; } }

        Texture2D Shot(string name, Vector3 eye, Vector3 at)
        {
            var cam = Camera.main;
            if (cam == null) { Say("  no camera for " + name); return null; }
            var t = cam.transform;
            Vector3 p = t.position; var q = t.rotation; float fov = cam.fieldOfView, near = cam.nearClipPlane;
            t.SetPositionAndRotation(eye, Quaternion.LookRotation(at - eye, Vector3.up));
            cam.fieldOfView = 62f; cam.nearClipPlane = 0.05f;
            var rt = new RenderTexture(1600, 900, 24, RenderTextureFormat.ARGB32);
            rt.Create();
            var req = new UnityEngine.Rendering.RenderPipeline.StandardRequest { destination = rt };
            UnityEngine.Rendering.RenderPipeline.SubmitRenderRequest(cam, req);
            var tex = Save(name, rt);
            t.SetPositionAndRotation(p, q); cam.fieldOfView = fov; cam.nearClipPlane = near;
            rt.Release(); Destroy(rt);
            return tex;
        }

        static Texture2D Save(string name, RenderTexture rt)
        {
            var prev = RenderTexture.active;
            RenderTexture.active = rt;
            var tex = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
            tex.Apply();
            RenderTexture.active = prev;
            File.WriteAllBytes(Path.Combine(Dir, (GearShots.Hour == TimeOfDay.Afternoon ? "" : "h" + GearShots.Hour + "_") + name + ".png"), tex.EncodeToPNG());
            return tex;
        }
    }

    /// <summary>Reads wheel and hub at the very end of a frame, as the picture has them (the wheels move in the physics step, the kit in LateUpdate at 900).</summary>
    [DefaultExecutionOrder(32000)]
    sealed class GearDrawn : MonoBehaviour
    {
        public InspectionGear gear; public System.Func<int, float> ride;
        public float most = -1f, off; public int frames, past;
        void LateUpdate()
        {
            if (gear == null || !gear.Inspecting) return;
            frames++; bool over = false;
            for (int i = 0; i < 4; i++)
            {
                float h = ride(i);
                most = Mathf.Max(most, h); over |= h > gear.Motion.Rise + 0.0005f;
                off = Mathf.Max(off, Mathf.Abs(h - gear.Motion.GetWheel(i).travelM));
            }
            if (over) past++;
        }
    }
}
