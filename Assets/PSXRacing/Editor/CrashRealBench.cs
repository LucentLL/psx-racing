using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.Profiling;
using UnityEditorInternal;
using UnityEngine;
using PSXRacing;
using PSXRacing.LifeSim;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// REAL CRASHES, SEEN (DAMAGE-1224; play mode, the graphics card). The player's R33 and a traffic saloon, built as
    /// TrafficSystem builds one, meet on Emerald Drive by their own speed; nothing is placed by hand but where they
    /// start. Each car from the same place beside it before and after:
    ///   corner   the R33 at 40 mph into the front corner of the standing saloon
    ///   scrape   the R33 at 36 mph down the saloon's side
    ///   wallR33  the R33 between a concrete block and the saloon; wallsaloon the other way round
    ///   nose     the R33 square into a concrete wall at 20, 30 and 45 mph; nosex the stand-in the same way. From where the
    ///            shape was drawn while it was made (off the engine), with the frame times of each hit
    ///   fast     100 mph, 25 degrees into a long wall, the race goes on (PHYSICS, 12-25); fastx the stand-in
    ///   tail     the saloon at 30 mph into the standing R33's tail, and into its left door; tailx the stand-in
    ///   panels   the stand-in with every panel (CarModelBaker.CutKey): struck once, then again harder
    /// then what a crash costs: frames with the row off and on, and the row's own time on the main thread.
    /// PSX_CB_OUT = the pictures and the report (PSXRacing_crashbench_real.txt); PSX_CB_CASES narrows it.
    ///   -executeMethod PSXRacing.EditorTools.CrashReal.Run
    /// </summary>
    public static class CrashReal
    {
        internal static CarModelDef cut;

        public static void Run()
        {
            string venue = System.Environment.GetEnvironmentVariable("PSX_CB_VENUE");
            if (string.IsNullOrEmpty(venue)) venue = "EmeraldIsle";
            if (!TrackCatalog.TryIndexOf(venue, out int v)) v = TrackCatalog.CheckVenue;
            // the Type X cut along its own gaps; without its files the first stand-in
            string key = File.Exists("Assets/PSXRacing/Art/Car/Models/" + CarModelBaker.NoseKey + "/" + CarModelBaker.NoseKey + "_parts.json") ? CarModelBaker.NoseKey : CarModelBaker.CutKey;
            string dir = "Assets/PSXRacing/Art/Car/Models/" + key;
            if (File.Exists(dir + "/" + key + "_parts.json"))
            {
                foreach (var f in Directory.GetFiles(dir, "*.obj"))
                {
                    var im = AssetImporter.GetAtPath(f.Replace('\\', '/')) as ModelImporter;
                    if (im != null && !im.isReadable) { im.isReadable = true; im.SaveAndReimport(); }
                }
                CarModelBaker.BakeTestCars(key);
                cut = CarModelBaker.LoadTestCar(key);
                // it wears the Type X's own sheet: its material mask fits (dull plastic and metal, no sky in them)
                if (key == CarModelBaker.NoseKey && cut != null && cut.skinMaterials != null)
                    foreach (var m in cut.skinMaterials) CarMatMask.Set(m, CarMatMask.For("fastback_96"));
            }
            LifeSimManager.UseScratchSave("crashreal");
            UnityEditor.SceneManagement.EditorSceneManager.OpenScene(EditorBuildSettings.scenes[TrackCatalog.SceneIndex(v)].path);
            RaceHandoff.ClearAll();
            RaceHandoff.FromLifeSim = true;
            RaceHandoff.TrackIndex = v;
            RaceHandoff.CalendarDay = 0;
            RaceHandoff.TimeOfDayIndex = TimeOfDay.Noon;
            RaceHandoff.Solo = true;
            var spec = CarCatalog.All.FirstOrDefault(x => CarModelLibrary.KeyFor(x) == "gtr_97");
            if (spec != null) RaceHandoff.CarSpecId = spec.id;
            CrashShape.On = true;
            EditorSettings.enterPlayModeOptionsEnabled = true;
            EditorSettings.enterPlayModeOptions = EnterPlayModeOptions.DisableDomainReload;
            EditorApplication.playModeStateChanged += OnState;
            EditorApplication.EnterPlaymode();
        }

        static void OnState(PlayModeStateChange st)
        {
            if (st != PlayModeStateChange.EnteredPlayMode) return;
            EditorApplication.playModeStateChanged -= OnState;
            new GameObject("CrashRealRunner").AddComponent<CrashRealRunner>();
        }
    }

    /// <summary>The processor time this thread itself has used, ms: its cycles by Windows' count, over the clock's own rate. The
    /// rate is the best of twenty short spins (a spin somebody interrupted reads too few).</summary>
    static class OwnTime
    {
        [System.Runtime.InteropServices.DllImport("kernel32.dll")] static extern bool QueryThreadCycleTime(System.IntPtr thread, out ulong cycles);
        [System.Runtime.InteropServices.DllImport("kernel32.dll")] static extern System.IntPtr GetCurrentThread();
        static double Cycles() { QueryThreadCycleTime(GetCurrentThread(), out ulong c); return c; }
        public static System.Func<double> Start()
        {
            double rate = 0;
            for (int i = 0; i < 20; i++)
            {
                var sw = System.Diagnostics.Stopwatch.StartNew(); double c = Cycles();
                while (sw.Elapsed.TotalMilliseconds < 2.0) { }
                rate = System.Math.Max(rate, (Cycles() - c) / sw.Elapsed.TotalMilliseconds);
            }
            if (rate <= 0) return null;
            Debug.Log($"[CrashReal] the thread clock runs at {rate / 1e6:0.00} GHz");
            return () => Cycles() / rate;
        }
    }

    /// <summary>How busy the whole machine is, 0..100, since the last asking: a time measured on a full machine says little by itself.</summary>
    static class MachineLoad
    {
        [System.Runtime.InteropServices.DllImport("kernel32.dll")] static extern bool GetSystemTimes(out long idle, out long kernel, out long user);
        static long i0, k0, u0;
        public static float Since()
        {
            if (!GetSystemTimes(out long i, out long k, out long u)) return -1f;
            long all = k - k0 + (u - u0), idle = i - i0;      // (kernel time has the idle time in it)
            i0 = i; k0 = k; u0 = u;
            return all > 0 ? 100f * (all - idle) / all : -1f;
        }
    }

    /// <summary>What TrafficSystem.Wreck does to a car at its first real blow: gravity, and the box down to the tyres.</summary>
    public class CrashRealWreck : MonoBehaviour
    {
        public BoxCollider box; public Vector3 centre, size; public Rigidbody rb;
        public bool wrecked;
        public float at = -1f, closing;
        void OnCollisionEnter(Collision c)
        {
            if (c.rigidbody == null && c.collider.name != "Block") return;
            closing = Mathf.Max(closing, c.relativeVelocity.magnitude);
            if (at < 0f) at = Time.time;
            if (wrecked) return;
            wrecked = true; box.center = centre; box.size = size; rb.useGravity = true;
        }
    }

    public partial class CrashRealRunner : MonoBehaviour
    {
        const int W = 1916, H = 1027;
        /// <summary>-nographics: the crashes and their numbers, no pictures.</summary>
        static bool Blind => SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null;
        readonly StringBuilder rep = new StringBuilder();
        int fails;
        string dir;
        CarController car; CollisionResponder resp; Rigidbody rb; BoxCollider box; CarBody body; CarLights lights;
        Camera cam;
        bool still = true;
        Vector3 F, R, P;          // the spot: along the road, to its right, the road's surface
        GameObject other; CrashRealWreck wreck; Rigidbody orb; CarModelDef sedan;
        GameObject block;

        void Say(string s) { rep.AppendLine(s); Debug.Log("[CrashReal] " + s); File.WriteAllText(Path.Combine(dir, "PSXRacing_crashbench_real.txt"), rep.ToString()); }
        void Check(bool ok, string s) { if (!ok) fails++; Say((ok ? "  ok   " : "  FAIL ") + s); }

        void FixedUpdate()
        {
            if (car == null) return;
            car.throttleInput = 0f; car.steerInput = 0f;
            car.brakeInput = still ? 1f : 0f; car.handbrakeInput = still;
        }

        IEnumerator Start()
        {
            DontDestroyOnLoad(gameObject);
            dir = System.Environment.GetEnvironmentVariable("PSX_CB_OUT");
            if (string.IsNullOrEmpty(dir)) dir = Path.Combine(Path.GetDirectoryName(Application.dataPath), "Screenshots", "crashreal");
            Directory.CreateDirectory(dir);
            yield return CrashBench.Flat(Body(), e => { fails++; Say("THREW: " + e); });
            Say(fails == 0 ? "REAL CRASHES: ALL HOLD." : fails + " FAILURE(S).");
            EditorApplication.Exit(fails == 0 ? 0 : 1);
        }

        bool Want(string id) { var s = System.Environment.GetEnvironmentVariable("PSX_CB_CASES"); return string.IsNullOrEmpty(s) || s.Split(',').Contains(id); }

        IEnumerator Body()
        {
            float until = Time.realtimeSinceStartup + 4f;
            while (Time.realtimeSinceStartup < until) yield return null;
            CrashShape.On = true; CarParts.On = true;
            CrashCost.Cpu = OwnTime.Start();
            StartCoroutine(Colliders());
            DamageRules.FailOn = false;      // (a car that cannot go on is towed home, and the road with it)
            CrashShape.Flip();
            var rm = RaceManager.Instance;
            var applier = DebugCarOps.LiveApplier();
            if (rm == null || rm.playerCar == null || rm.path == null || applier == null) { fails++; Say("FAIL no race"); yield break; }
            // no loading screen, no look over the grid, no start: the cars stand where this puts them
            foreach (var rf in FindObjectsByType<RaceFlow>(FindObjectsSortMode.None)) DestroyImmediate(rf);
            RaceManager.HoldCountdown = () => true;
            CrashFates.InjuryOn = false;      // (a driver hurt at 45 mph is taken home, and the car with him: 12-25)
            yield return null;
            foreach (var c in FindObjectsByType<Canvas>(FindObjectsSortMode.None)) c.enabled = false;
            foreach (var ts in FindObjectsByType<TrafficSystem>(FindObjectsSortMode.None)) ts.gameObject.SetActive(false);
            var s = LifeSimManager.State;
            var spec = CarCatalog.All.First(x => CarModelLibrary.KeyFor(x) == "gtr_97");
            var owned = CarMarket.MakeOwnedCar(s, spec, 92, 40000f, spec.price);
            // (an id of its own each run: the damage files of an earlier run wait in the sandbox for the car of that name, and
            // were booked onto this one, 12-25: it stood there with last run's nose)
            DamageBank.DropFiles("crashreal#1");
            owned.id = "crashreal#" + System.DateTime.Now.ToString("HHmmss"); owned.faults.Clear();
            s.activeCar = owned.id;
            RaceHandoff.CarSpecId = spec.id; RaceHandoff.CarId = owned.id;
            applier.SwapCar();
            for (int f = 0; f < 4; f++) yield return null;
            Bind();
            if (body.Def.key != "gtr_97") { fails++; Say("FAIL the player drives " + body.Def.key); yield break; }
            cam = Camera.main;
            if (cam == null) { fails++; Say("FAIL no camera"); yield break; }
            foreach (var m in cam.GetComponents<MonoBehaviour>()) if (m is ChaseCamera) m.enabled = false;
            foreach (var ci in car.GetComponentsInChildren<CockpitInterior>(true)) ci.Show(false, false);
            foreach (var c in Camera.allCameras) c.enabled = false;
            cam.nearClipPlane = 0.05f;
            if (!Blind) PCLook.On(rep);
            sedan = CarModelLibrary.Load("sedan_98");
            if (!Spot(rm.path)) { fails++; Say("FAIL no straight, level road here"); yield break; }
            Time.captureFramerate = 60;
            Say($"{spec.name} {rb.mass:0} kg and a {sedan.key} of 1400 kg; both can bend {CrashBody.Rest(body.bodyFilter.sharedMesh).isReadable}/{sedan.bodyMesh.isReadable}");

            yield return FleetCases();
            if (Want("corner")) yield return Corner(17.9f, true, "corner");
            if (Want("scrape")) yield return Scrape();
            if (Want("glass")) yield return Glass();
            if (Want("rail")) yield return Rail();
            if (Want("wallr33")) yield return Wall(true);
            if (Want("wallsaloon")) yield return Wall(false);
            Say($"  (warm-up: {CrashWarm.Told}; rehearsed: {CrashWarm.Rehearsed}; panels: {CrashWarm.PanelsTold})");
            if (WantOff("noseoff")) yield return Nose(false, false);
            if (Want("nose")) yield return Nose(false);
            if (Want("cost")) yield return Cost();
            if (WantOff("nosexoff")) yield return Nose(true, false);
            if (Want("nosex")) yield return Nose(true);
            if (Want("fast")) yield return Fast(false);
            if (Want("fastx")) yield return Fast(true);
            if (Want("tail")) yield return Struck(false);
            if (Want("tailx")) yield return Struck(true);
            if (Want("panels")) yield return Panels();
            Clear();
        }

        /// <summary>A mesh collider on either car would be cooked anew with each shape: there is none, and this says so of the cars as they stand.</summary>
        IEnumerator Colliders()
        {
            while (other == null) yield return null;
            yield return null;
            int n = car.GetComponentsInChildren<MeshCollider>(true).Length + (other != null ? other.GetComponentsInChildren<MeshCollider>(true).Length : 0);
            Check(n == 0, $"mesh colliders on the two cars (each new shape would cook them): {n}");
        }

        void Bind()
        {
            car = RaceManager.Instance.playerCar;
            resp = car.GetComponent<CollisionResponder>(); rb = car.GetComponent<Rigidbody>(); box = car.GetComponent<BoxCollider>();
            body = car.GetComponent<CarBody>(); lights = car.GetComponentInChildren<CarLights>(true);
            var input = car.GetComponent<PlayerCarInput>(); if (input != null) input.enabled = false;
            foreach (var sr in car.GetComponentsInChildren<StuckRecovery>(true)) sr.enabled = false;
        }

        /// <summary>The straightest, most level 70 m of the road.</summary>
        bool Spot(TrackPath path)
        {
            float best = float.MaxValue; int at = -1, n = Mathf.CeilToInt(35f / path.spacing);
            for (int i = n; i < path.Count - n; i++)
            {
                Vector3 a = path.GetPoint(i - n), m = path.GetPoint(i), b = path.GetPoint(i + n);
                float bad = Vector3.Cross((b - a).normalized, m - a).magnitude + 1.5f * Mathf.Abs(b.y - a.y) + Mathf.Abs(m.y - (a.y + b.y) * 0.5f);
                if (bad < best) { best = bad; at = i; }
            }
            if (at < 0) return false;
            F = path.GetTangent(at); F.y = 0f; F.Normalize(); R = Vector3.Cross(Vector3.up, F);
            P = Road(path.GetPoint(at) + R * (path.roadWidth * 0.25f));
            Say($"on the road at waypoint {at} of {path.Count}, 70 m off straight and level by {best:0.00} m");
            return true;
        }

        static Vector3 Road(Vector3 p)
        {
            float top = float.NegativeInfinity;
            foreach (var h in Physics.RaycastAll(p + Vector3.up * 8f, Vector3.down, 30f, ~(1 << 2), QueryTriggerInteraction.Ignore))
                if (h.rigidbody == null && h.point.y > top && h.point.y < p.y + 2f) top = h.point.y;
            if (top > float.NegativeInfinity) p.y = top;
            return p;
        }

        void Clear()
        {
            if (other != null) DestroyImmediate(other);
            if (block != null) DestroyImmediate(block);
            foreach (var d in FindObjectsByType<CrashDebris>(FindObjectsSortMode.None)) DestroyImmediate(d.gameObject);
        }

        /// <summary>The saloon as TrafficSystem.Build makes a car: it floats on its lane until something hits it.</summary>
        void Saloon(Vector3 at, Vector3 facing)
        {
            var go = new GameObject("Traffic_" + sedan.key);
            go.SetActive(false);
            go.transform.SetPositionAndRotation(Road(at), Quaternion.LookRotation(facing, Vector3.up));
            PSXRacing.OnFoot.CarShell.Spawn(go.transform, sedan, 0, out _, solid: false);
            var b = go.AddComponent<BoxCollider>();
            float bw = sedan.colliderSize.x * CarModelLibrary.WidthScale(sedan, 0), top = sedan.colliderCenter.y + sedan.colliderSize.y * 0.5f, bottom = Mathf.Max(sedan.colliderCenter.y - sedan.colliderSize.y * 0.5f, 0.22f);
            b.center = new Vector3(0f, (top + bottom) * 0.5f, 0f); b.size = new Vector3(bw, top - bottom, sedan.colliderSize.z);
            orb = go.AddComponent<Rigidbody>();
            orb.mass = 1400f; orb.interpolation = RigidbodyInterpolation.Interpolate; orb.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative; orb.useGravity = false;
            foreach (var t in go.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = 2;
            var l = go.AddComponent<CarLights>();
            l.box = b; l.shellDef = sedan; l.shellZ = -sedan.colliderCenter.z;
            wreck = go.AddComponent<CrashRealWreck>();
            wreck.box = b; wreck.rb = orb; wreck.centre = new Vector3(0f, (top + 0.01f) * 0.5f, 0f); wreck.size = new Vector3(bw, top - 0.01f, sedan.colliderSize.z);
            go.SetActive(true);
            other = go;
        }

        /// <summary>A concrete block beside the road, as long as a car and a half.</summary>
        void Block(Vector3 middle, Vector3 along, float length = 7f)
        {
            block = GameObject.CreatePrimitive(PrimitiveType.Cube);
            block.name = "Block";
            block.transform.SetPositionAndRotation(Road(middle) + Vector3.up * 0.5f, Quaternion.LookRotation(along, Vector3.up));
            block.transform.localScale = new Vector3(0.6f, 1.0f, length);
            foreach (var m in Resources.FindObjectsOfTypeAll<Material>())
                if (m != null && m.name.ToLowerInvariant().Contains("concrete")) { block.GetComponent<MeshRenderer>().sharedMaterial = m; Say("  (the block wears " + m.name + ")"); break; }
        }

        /// <summary>The R33 whole again, standing here.</summary>
        IEnumerator Stand(Vector3 at, Vector3 facing, bool whole = true)
        {
            car.TeleportTo(Road(at) + Vector3.up * 0.12f, Quaternion.LookRotation(facing, Vector3.up));
            rb.linearVelocity = Vector3.zero; rb.angularVelocity = Vector3.zero;
            still = true;
            if (whole)
            {
                if (resp.Damage != null) DamageLedger.FoldNow(resp.Damage);
                DamageBank.DropFiles(RaceHandoff.CarId);      // (its history goes below, and with it the guard against booking a file twice)
                resp.Damage = null; resp.Ledger = null;
                resp.ResetDamage();
                car.faultAccelMult = 1f;
                var own = LifeSimManager.State.cars.FirstOrDefault(c => c.id == RaceHandoff.CarId);
                if (own != null) { own.faults.Clear(); if (own.history != null) own.history.Clear(); }
                CrashStopGap.Arm(car);
                if (resp.Damage != null) resp.Damage.DrawOverride = () => { var d = new float[DamageModel.Dice]; for (int i = 0; i < d.Length; i++) d[i] = 0.1f; return d; };
            }
            for (int i = 0; i < 40; i++) yield return new WaitForFixedUpdate();
            for (int i = 0; i < 20; i++) yield return null;
            if (whole)
            {
                var own = LifeSimManager.State.cars.FirstOrDefault(c => c.id == RaceHandoff.CarId);
                bool bent = CrashBody.VersionOf(body.bodyFilter) != 0;
                Check(!bent, "it stands there whole" + (bent ? "" : "."));
                if (bent) Say($"    its body: {CrashBody.Tell(body.bodyFilter)}; the book is {resp.Damage?.CarId} ({string.Join("; ", resp.Damage != null ? resp.Damage.incidents.Select(Show) : new string[0])}); the car {own?.id}: rows " +
                              (own == null ? "NO CAR" : string.Join(", ", own.faults.Select(f => f.id + " s" + f.stage + " z" + f.zone1 + " side " + f.hitSide)) + $", history {(own.history != null ? own.history.Count : 0)}; cars " + string.Join(", ", LifeSimManager.State.cars.Select(c => c.id + ":" + (c.faults != null ? c.faults.Count : 0)))));
            }
        }

        /// <summary>From a place beside the car, in its own (level) frame.</summary>
        bool told;
        void Picture(string name, Transform t, Vector3 eye, Vector3 at, float fov, params GameObject[] away)
        {
            if (Blind) return;
            var hid = new List<Renderer>();
            foreach (var g in away) if (g != null) foreach (var r in g.GetComponentsInChildren<Renderer>()) if (r.enabled) { r.enabled = false; hid.Add(r); }
            // (the damage, not the tires: the Viper's rear half stood in its own smoke, on the undamaged car as well)
            float smoke = 0f; foreach (var w in car.wheelContacts) smoke = Mathf.Max(smoke, w.slide);
            foreach (var r in FindObjectsByType<MeshRenderer>(FindObjectsInactive.Exclude))
                if (r.enabled && r.name.EndsWith(" Smoke")) { if (smoke > 0.5f && !told) { told = true; Say($"  (smoke hidden: {string.Join(" ", car.wheelContacts.Select(w => $"slide {w.slide:0.0}/{w.longSlide:0.0}"))} at {rb.linearVelocity.magnitude:0.00} m/s, throttle {car.throttleInput:0.0}, brake {car.brakeInput:0.0}, gear {car.currentGear}, {car.currentRPM:0} rpm)"); } r.enabled = false; hid.Add(r); }
            Vector3 f = t.forward; f.y = 0f;
            var q = Quaternion.LookRotation(f.normalized, Vector3.up);
            Vector3 o = Road(t.position), e = o + q * eye, a = o + q * at;
            cam.fieldOfView = fov;
            cam.transform.SetPositionAndRotation(e, Quaternion.LookRotation(a - e, Vector3.up));
            PCLook.Trees(cam);
            var tex = PCLook.Shot(cam, W, H);
            File.WriteAllBytes(Path.Combine(dir, name + ".png"), tex.EncodeToPNG());
            DestroyImmediate(tex);
            foreach (var r in hid) if (r != null) r.enabled = true;
        }

        static readonly Vector3 FL = new Vector3(-3.0f, 1.45f, 4.5f), FR = new Vector3(3.0f, 1.45f, 4.5f), At = new Vector3(0f, 0.55f, 0.55f), SL = new Vector3(-4.6f, 1.45f, -1.2f), SR = new Vector3(4.6f, 1.45f, -1.2f), Mid = new Vector3(0f, 0.6f, 0f);

        void Wide(string name, params GameObject[] away)
        {
            // both cars from the verge
            var t = new GameObject("eye").transform;
            t.SetPositionAndRotation((car.transform.position + (other != null ? other.transform.position : car.transform.position)) * 0.5f, Quaternion.LookRotation(F, Vector3.up));
            Picture(name, t, new Vector3(-6.5f, 2.1f, 4.0f), new Vector3(0f, 0.5f, 0f), 44f, away);
            DestroyImmediate(t.gameObject);
        }

        IEnumerator Run(float seconds, float speed, Vector3 dir2)
        {
            CrashCost.Reset();
            frames.Clear();
            still = false;
            MachineLoad.Since();
            slowFrames.Clear();
            bool prof = System.Environment.GetEnvironmentVariable("PSX_CB_PROFILE") == "1";
            if (prof) { ProfilerDriver.ClearAllFrames(); ProfilerDriver.profileEditor = false; ProfilerDriver.enabled = true; }
            for (int i = 0; i < Mathf.RoundToInt(seconds * 60f); i++)
            {
                double t0 = Time.realtimeSinceStartupAsDouble, c0 = CrashCost.Cpu != null ? CrashCost.Cpu() : 0.0, r0 = CrashCost.Total;
                int g0 = System.GC.CollectionCount(0);
                float s0 = rb.linearVelocity.magnitude;
                yield return null;
                double ms = (Time.realtimeSinceStartupAsDouble - t0) * 1000.0;
                frames.Add(ms);
                if (ms > 14.0) slowFrames.Add((ms, $"frame {i}: {ms:0} ms by the clock, {(CrashCost.Cpu != null ? CrashCost.Cpu() - c0 : 0.0):0.0} of the main thread's own, {CrashCost.Total - r0:0.00} of it the crash's; garbage {System.GC.CollectionCount(0) - g0}; {s0:0.0} -> {rb.linearVelocity.magnitude:0.0} m/s"));
            }
            load = MachineLoad.Since();
            if (prof)
            {
                ProfilerDriver.enabled = false;
                yield return null;
                try { WhoHadIt(); } catch (System.Exception e) { Say("  the profile could not be read: " + e.Message); }
                ProfilerDriver.ClearAllFrames();
            }
            still = true;
            rb.linearVelocity = Vector3.zero; rb.angularVelocity = Vector3.zero;
            if (orb != null) { orb.linearVelocity = Vector3.zero; orb.angularVelocity = Vector3.zero; }
            for (int i = 0; i < 40; i++) yield return null;
        }
        /// <summary>PSX_CB_PROFILE=1: every frame over 40 ms, and all in it that took a twentieth of it (main thread).</summary>
        void WhoHadIt()
        {
            for (int f = ProfilerDriver.firstFrameIndex; f <= ProfilerDriver.lastFrameIndex; f++)
            {
                using (var v = ProfilerDriver.GetHierarchyFrameDataView(f, 0, HierarchyFrameDataView.ViewModes.MergeSamplesWithTheSameName, HierarchyFrameDataView.columnTotalTime, false))
                {
                    if (v == null || !v.valid || v.frameTimeMs < 40f) continue;
                    Say($"    PROFILE, a frame of {v.frameTimeMs:0} ms:");
                    void Down(int id, int deep)
                    {
                        var kids = new List<int>();
                        v.GetItemChildren(id, kids);
                        foreach (int k in kids.OrderByDescending(q => v.GetItemColumnDataAsFloat(q, HierarchyFrameDataView.columnTotalTime)))
                        {
                            float t = v.GetItemColumnDataAsFloat(k, HierarchyFrameDataView.columnTotalTime), s = v.GetItemColumnDataAsFloat(k, HierarchyFrameDataView.columnSelfTime);
                            if (t < v.frameTimeMs * 0.05f || deep > 24) break;
                            Say($"      {new string(' ', deep * 2)}{v.GetItemName(k)}  {t:0.0} (itself {s:0.0}, {v.GetItemColumnDataAsFloat(k, HierarchyFrameDataView.columnCalls):0} calls)");
                            Down(k, deep + 1);
                        }
                    }
                    Down(v.GetRootItemID(), 0);
                }
            }
        }
        readonly List<double> frames = new List<double>();
        readonly List<(double ms, string what)> slowFrames = new List<(double, string)>();      // (the long frames, and who had them)
        float load;      // (the whole machine's, over the last run)

        static string Show(Incident i) =>
            (i.kind == DamageModel.KWheel ? "wheel " : "") + DamageModel.ZoneName(i.zone) + (i.corner >= 0 ? " " + DamageModel.CornerNames[i.corner] : i.side < 0 ? " L" : i.side > 0 ? " R" : "") +
            $" dv {i.dv:0.0} b{i.band}{(i.glancing ? " glancing" : "")}{(i.rubbed ? " rubbed" : "")} [" + string.Join(",", i.outcome.rows.Select(r => r.id + r.stage)) + "] dents " +
            (i.dents == null ? "-" : string.Join(" ", i.dents.Select(d => $"{(d.kind == 1 ? "CRUSH " : "")}{d.depth:0.00} m at ({d.p.x:0.00},{d.p.y:0.00},{d.p.z:0.00}) push ({d.d.x:0.0},{d.d.y:0.0},{d.d.z:0.0}) patch {d.a:0.00}x{d.b:0.00}")));

        float Report(string id, bool needOther = true)
        {
            var L = resp.Damage;
            var cb = body.bodyFilter.GetComponent<CrashBody>();
            Say($"  met at {(wreck != null ? wreck.closing : 0f):0.0} m/s");
            Say("  the player's: " + (L != null ? string.Join("; ", L.incidents.Select(Show)) + $"; crushes {L.Crushes}" : "NO LEDGER") + $"; bent {(cb != null && cb.Showing ? cb.Work.deepest : 0f):0.00} m");
            var ct = other != null ? other.GetComponent<CrashTraffic>() : null;
            var ob = ct != null && ct.Body != null ? ct.Body.GetComponent<CrashBody>() : null;
            Say("  the saloon:   " + (ct != null ? string.Join("; ", ct.Incidents.Select(Show)) : "no book") + $"; bent {(ob != null && ob.Showing ? ob.Work.deepest : 0f):0.00} m");
            Say($"  the row on the main thread: {CrashCost.Total:0.00} ms in {CrashCost.Frames} frames, the worst frame {CrashCost.Worst:0.00} ms by the clock, {CrashCost.WorstCpu:0.00} ms of its own processor time, {CrashCost.Waited:0.00} ms spent waiting for a worker (the last shape handed over in {CrashBody.LastSendMs:0.00} = {CrashBody.Steps}; mesh read {CrashBody.LastReadMs:0.0}); beside it: work {CrashBody.LastJobMs:0.0} ms, once per model {CrashBody.LastPrepMs:0} ms");
            foreach (var slow in CrashCost.Slow) Say("    over 0.5: " + slow);
            Say("  bent after the blow: " + string.Join("; ", CrashCost.Shown) + $"; the workers were late {CrashCost.Late} times");
            if (cb == null || !cb.Showing) Say("  NOT BENT, the player's: " + CrashBody.Tell(body.bodyFilter));
            if (needOther && (ob == null || !ob.Showing)) Say("  NOT BENT, the saloon: " + (ct != null ? CrashBody.Tell(ct.Body) : "no book"));
            // (CrashBody.SidesBend off: a car struck in its doors alone keeps the old dents)
            bool oldDoor = !CrashBody.SidesBend && L != null && L.incidents.Any(i => i.dents != null && i.dents.Count > 0) && L.incidents.All(i => i.dents == null || i.dents.All(d => d.kind == 0 && Mathf.Abs(d.d.x) > 0.7f));
            Check((oldDoor || cb != null && cb.Showing) && (!needOther || ob != null && ob.Showing), id + ": the crash bent " + (needOther ? "both bodies" : "the player's body") + (oldDoor ? " (the player's keeps the old dents)" : ""));
            return cb != null && cb.Showing ? cb.Work.deepest : 0f;
        }

        // ---- the R33 at 40 mph into the standing saloon, left front on left front
        IEnumerator Corner(float v, bool pictures, string id)
        {
            Clear();
            float d = 0.62f * box.size.x;
            Saloon(P, -F);
            yield return Stand(P - F * 13f + R * d, F);
            if (pictures)
            {
                Say($"CORNER: the R33 at {v:0.0} m/s ({v * 2.237f:0} mph) into the standing saloon, left front on left front");
                Picture(id + "_r33_1before", car.transform, FL, At, 34f, other); Picture(id + "_saloon_1before", other.transform, FL, At, 34f, car.gameObject);
            }
            rb.linearVelocity = F * v;
            yield return Run(3.0f, v, F);
            if (!pictures) yield break;
            Report(id);
            Picture(id + "_r33_2after", car.transform, FL, At, 34f, other); Picture(id + "_saloon_2after", other.transform, FL, At, 34f, car.gameObject);
            Wide(id + "_3both");
        }

        // ---- the windscreen: a nose into a wall touches no glass, a roll does
        IEnumerator Glass()
        {
            Clear();
            Vector3 eye = new Vector3(-1.9f, 1.95f, 3.4f), at = new Vector3(0f, 0.98f, 0.45f);
            Block(P + F * 0.3f, R);
            foreach (float mph in new[] { 20f, 30f, 45f })
            {
                float v = mph * 0.44704f;
                yield return Stand(P - F * 14f, F);
                Say($"GLASS: the R33's nose square into a concrete block at {v:0.0} m/s ({mph:0} mph)");
                rb.linearVelocity = F * v;
                yield return Run(2.0f, v, F);
                Report("glass nose " + mph, false);
                yield return Panes("glass_nose" + mph, eye, at, block);
                Check(DamageGlass.Level(car.GetComponent<DamageLook>().Now.panes.x) is 0 or 4, $"glass: a nose hit at {mph:0} mph leaves no star in the windscreen " + car.GetComponent<DamageLook>().Now.panes);
            }
            Clear();
            // the saloon's nose into its left door
            float la = (sedan.colliderSize.z + box.size.x) * 0.5f;
            Saloon(P - R * (la + 3.0f), R);
            yield return Stand(P, F);
            Say("GLASS: the saloon's nose into the R33's left door at 15.6 m/s (35 mph)");
            orb.linearVelocity = R * 15.6f;
            yield return Run(2.5f, 15.6f, R);
            Report("glass side");
            yield return Panes("glass_side", new Vector3(-3.6f, 1.6f, 2.2f), new Vector3(0f, 0.85f, 0.1f), other);
            Clear();
            yield return Stand(P - F * 9f, F);
            Say("GLASS: the R33 comes down on its roof at 9 m/s (20 mph), rolling");
            car.TeleportTo(Road(P - F * 9f) + Vector3.up * 2.3f, Quaternion.LookRotation(F, Vector3.up) * Quaternion.Euler(0f, 0f, 140f));
            rb.linearVelocity = F * 9f + Vector3.down * 2.5f; rb.angularVelocity = F * 2.2f;
            yield return Run(3.0f, 9f, F);
            yield return Stand(P, F, false);
            Report("glass roll", false);
            yield return Panes("glass_roll", eye, at);
            yield return Driver("glass_roll_4driver");
            Check(DamageGlass.Level(car.GetComponent<DamageLook>().Now.panes.x) is 1 or 2 or 3, "glass: a roll leaves a star or a web in it " + car.GetComponent<DamageLook>().Now.panes);
        }

        /// <summary>What the driver sees, from his own seat, as the game places that view.</summary>
        IEnumerator Driver(string id)
        {
            var ci = car.GetComponentInChildren<CockpitInterior>(true);
            if (ci == null || Blind) yield break;
            var had = ChaseCamera.Current;
            ChaseCamera.PreviewView(ChaseCamera.View.Cockpit);
            ci.Show(true, true);
            for (int i = 0; i < 20; i++) yield return null;
            var t = car.transform;
            Vector3 eye = ChaseCamera.MountOffset(ChaseCamera.View.Cockpit, box.center, box.size, body.Def, body.LengthScale, body.BodyLift, ci.RHD) + ci.EyeShift;
            float near = cam.nearClipPlane;
            cam.fieldOfView = ChaseCamera.FOVFor(ChaseCamera.View.Cockpit, 58f, 0f, 1f, 16f / 9f);
            cam.nearClipPlane = CockpitInterior.NearClipFor(ci.Current.scale, 0f);
            cam.transform.SetPositionAndRotation(t.TransformPoint(eye), t.rotation * Quaternion.Euler(ChaseCamera.MountPitch(ChaseCamera.View.Cockpit), 0f, 0f));
            var tex = PCLook.Shot(cam, W, H);
            File.WriteAllBytes(Path.Combine(dir, id + ".png"), tex.EncodeToPNG());
            DestroyImmediate(tex);
            cam.nearClipPlane = near;
            ci.Show(false, false);
            ChaseCamera.PreviewView(had);
            for (int i = 0; i < 5; i++) yield return null;
        }

        // ---- square into a wall: how far each speed goes, and does the picture stop
        static bool WantOff(string id) => ("," + System.Environment.GetEnvironmentVariable("PSX_CB_CASES") + ",").Contains("," + id + ",");      // (only when named)
        IEnumerator Nose(bool x, bool on = true)      // (on false: what a crash costs without any of this)
        {
            Clear();
            if (x && CrashReal.cut == null) { Say("NOSE: no stand-in here"); yield break; }
            var was = body.Def;
            if (x)
            {
                body.Apply(CrashReal.cut, 0);
                if (lights != null) lights.shellDef = CrashReal.cut;
                foreach (var ci in car.GetComponentsInChildren<CockpitInterior>(true)) ci.Show(false, false);
            }
            string id = x ? "nosex" : "nose";
            Vector3 eye = new Vector3(1.5f, 1.75f, 3.1f), at = new Vector3(0.05f, 0.85f, 1.35f), eye2 = new Vector3(-2.4f, 1.35f, 2.9f), at2 = new Vector3(-0.75f, 0.65f, 1.45f), eye3 = new Vector3(1.0f, 0.95f, 3.9f), at3 = new Vector3(0.45f, 0.55f, 1.7f), eye4 = new Vector3(-3.4f, 1.95f, 5.6f), at4 = new Vector3(0f, 0.7f, 0f);
            Block(P + F * 0.3f, R);
            // (each speed several times: on a full machine one time says little, coordinator 12-25; 1 for a run that only wants pictures)
            int times = int.TryParse(System.Environment.GetEnvironmentVariable("PSX_CB_REPEAT"), out int r0) && r0 > 0 ? r0 : 5;
            CrashShape.On = on;
            var own = new List<double>(); var clock = new List<double>(); var frame = new List<double>(); var loads = new List<double>();
            double Mid2(List<double> l) { var q = l.OrderBy(z => z).ToList(); return q[q.Count / 2]; }
            string All(List<double> l, string f) => string.Join(" ", l.Select(z => z.ToString(f)));
            foreach (float mph in new[] { 20f, 30f, 45f })
            for (int k = 1; k <= times; k++)
            {
                if (k == 1) { own.Clear(); clock.Clear(); frame.Clear(); loads.Clear(); }
                float v = mph * 0.44704f;
                yield return Stand(P - F * 14f, F);
                var cp = CarParts.Find(body.bodyFilter);
                if (x) Check(cp == null || cp.Gone == 0 && cp.Hanging == 0, "every panel is on it");
                if (mph == 20f && k == 1) { Picture(id + "_0whole_far", car.transform, eye4, at4, 46f, block); Picture(id + "_0whole_hood", car.transform, eye, at, 36f, block); Picture(id + "_0whole_side", car.transform, eye2, at2, 30f, block); }
                Say($"NOSE: the {body.Def.key} square into a concrete wall at {v:0.0} m/s ({mph:0} mph), {k} of {times}, the row {(on ? "ON" : "OFF")}");
                CarParts.Told = new List<string>();
                rb.linearVelocity = F * v;
                yield return Run(2.0f, v, F);
                var told = CarParts.Told; CarParts.Told = null;
                if (on) Report(id + " " + mph, false);
                var sorted = frames.OrderBy(q => q).ToList();
                Say($"  frames: median {sorted[sorted.Count / 2]:0.0} ms, the three worst {string.Join(", ", sorted.AsEnumerable().Reverse().Take(3).Select(q => q.ToString("0.0")))} ms");
                foreach (var z in slowFrames.OrderByDescending(z => z.ms).Take(4).OrderBy(z => z.what.Length)) Say("    long: " + z.what);
                Say($"  the crash's worst frame {CrashCost.WorstCpu:0.00} ms of its own, {CrashCost.Waited:0.00} ms standing for a worker; the machine {load:0} % busy");
                own.Add(CrashCost.WorstCpu); clock.Add(CrashCost.Worst); frame.Add(sorted[sorted.Count - 1]); loads.Add(load);
                if (k < times) continue;
                Say($"  {id} {mph:0} mph, {times} crashes, medians: {Mid2(own):0.00} ms own time in the crash's worst frame ({All(own, "0.00")}), {Mid2(clock):0.00} by the clock ({All(clock, "0.00")}); the longest whole frame {Mid2(frame):0} ms ({All(frame, "0")}); the machine {Mid2(loads):0} % busy ({All(loads, "0")})");
                if (on) Check(Mid2(own) < 2.0, $"{id} {mph:0}: the crash takes less than 2 ms of the main thread's own time in its worst frame, median of {times}: {Mid2(own):0.00} ms");
                if (!on) continue;
                for (int i = 0; i < 30; i++) yield return null;
                string to = id + "_" + mph;
                if (x)
                {
                    // (coordinator, 12-25: at 20 everything stays on, at 30 the bumper hangs, from 35 to 40 it is gone, a fender from about 45)
                    foreach (var t in told.Distinct()) Say("    " + t);
                    cp = CarParts.Find(body.bodyFilter);
                    int hang = cp != null ? cp.Hanging : 0, off = cp != null ? cp.Gone : 0, wings = CarParts.FenderL | CarParts.FenderR;
                    Say($"  hanging {Names(hang)}; gone {Names(off)}");
                    Check((hang & wings) == 0, $"{to}: no fender swings");
                    if (mph == 20f) Check(off == 0 && (hang & CarParts.BumperF) == 0, to + ": everything is still on it");
                    if (mph == 30f) Check(off == 0 && (hang & CarParts.BumperF) != 0, to + ": the bumper hangs, nothing is gone");
                    if (mph == 45f) Check((off & CarParts.BumperF) != 0 && (off & wings) == wings, to + ": the bumper and the fenders are gone");
                }
                Picture(to + "_far", car.transform, eye4, at4, 46f, block);
                if (mph == 45f) Picture(to + "_chase", car.transform, new Vector3(0f, 1.95f, -6.4f), new Vector3(0f, 0.85f, 0f), 50f, block);
                Picture(to + "_hood", car.transform, eye, at, 36f, block); Picture(to + "_side", car.transform, eye2, at2, 30f, block); Picture(to + "_front", car.transform, eye3, at3, 32f, block);
                Picture(to + "_square", car.transform, new Vector3(0f, 0.9f, 5.2f), new Vector3(0f, 0.6f, 1.6f), 32f, block);
            }
            CrashShape.On = true;
            Clear();
            if (x) { body.Apply(was, 0); if (lights != null) lights.shellDef = was; }
        }

        // ---- the hit he will see often: 100 mph, 25 degrees into the guardrail, and on
        IEnumerator Fast(bool x)
        {
            Clear();
            if (x && CrashReal.cut == null) { Say("FAST: no stand-in here"); yield break; }
            var was = body.Def;
            if (x)
            {
                body.Apply(CrashReal.cut, 0);
                if (lights != null) lights.shellDef = CrashReal.cut;
                foreach (var ci in car.GetComponentsInChildren<CockpitInterior>(true)) ci.Show(false, false);
            }
            string id = x ? "fast_x" : "fast_r33";
            Block(P + R * 0.9f + F * 8f, F, 28f);
            var go = Quaternion.AngleAxis(25f, Vector3.up) * F; var rg = Vector3.Cross(Vector3.up, go);
            yield return Stand(P + R * 0.6f - F * 2f - go * (box.size.z * 0.5f + 7f) - rg * (box.size.x * 0.5f), go);
            Say($"FAST: the {body.Def.key} at 44.7 m/s (100 mph), 25 degrees into a long concrete wall");
            CarParts.Told = new List<string>();
            rb.linearVelocity = go * 44.7f;
            yield return Run(1.6f, 44.7f, go);
            Say($"  it goes on at {rb.linearVelocity.magnitude:0.0} m/s, its nose {Vector3.SignedAngle(F, Vector3.ProjectOnPlane(car.transform.forward, Vector3.up), Vector3.up):0} degrees off the wall's line, up {Vector3.Dot(car.transform.up, Vector3.up):0.00}");
            Report(id, false);
            Panels();
            Clear();
            yield return Stand(P - F * 3f, F, false);
            for (int i = 0; i < 30; i++) yield return null;
            Picture(id + "_far", car.transform, new Vector3(3.4f, 1.95f, 5.6f), new Vector3(0f, 0.7f, 0f), 46f);
            Picture(id + "_corner", car.transform, new Vector3(2.4f, 1.35f, 2.9f), new Vector3(0.75f, 0.65f, 1.45f), 30f);
            Picture(id + "_flank", car.transform, new Vector3(4.6f, 1.1f, 0f), new Vector3(0f, 0.65f, 0f), 44f);
            Picture(id + "_chase", car.transform, new Vector3(0f, 1.95f, -6.4f), new Vector3(0f, 0.85f, 0f), 50f);
            Picture(id + "_glass", car.transform, new Vector3(1.5f, 1.75f, 3.1f), new Vector3(0.05f, 0.95f, 0.9f), 36f);
            Clear();
            if (x) { body.Apply(was, 0); if (lights != null) lights.shellDef = was; }

            void Panels()
            {
                foreach (var t in CarParts.Told.Distinct()) Say("    " + t);
                CarParts.Told = null;
                var cp = CarParts.Find(body.bodyFilter);
                Say($"  hanging {Names(cp != null ? cp.Hanging : 0)}; gone {Names(cp != null ? cp.Gone : 0)}");
            }
        }

        static string Names(int m) => m == 0 ? "none" : string.Join(", ", CrashReal.cut.openingParts.Concat(CrashReal.cut.looseParts).Where(p => (CarParts.BitOf(p.name) & m) != 0).Select(p => p.name));

        // ---- struck from behind and in the door, by the saloon
        IEnumerator Struck(bool x)
        {
            Clear();
            if (x && CrashReal.cut == null) { Say("TAIL: no stand-in here"); yield break; }
            var was = body.Def;
            if (x)
            {
                body.Apply(CrashReal.cut, 0);
                if (lights != null) lights.shellDef = CrashReal.cut;
                foreach (var ci in car.GetComponentsInChildren<CockpitInterior>(true)) ci.Show(false, false);
            }
            string id = x ? "x" : "r33";
            for (int k = 0; k < 2; k++)
            {
                bool side = k == 1;
                Clear();
                Vector3 to = side ? R : F;
                float v = 13.4f;
                yield return Stand(P, F);
                Saloon(P - to * (side ? 7f : 9.5f) + (side ? F * 0.2f : R * 0.25f), to);
                for (int i = 0; i < 10; i++) yield return null;
                Say($"{(side ? "SIDE" : "TAIL")}: the saloon at {v:0.0} m/s ({v * 2.237f:0} mph) into the standing {body.Def.key}'s {(side ? "left door" : "tail")}");
                orb.linearVelocity = to * v;
                yield return Run(2.4f, 0f, F);
                Report((side ? "side " : "tail ") + id);
                for (int i = 0; i < 30; i++) yield return null;
                string n = (side ? "side_" : "tail_") + id;
                if (side)
                {
                    Picture(n + "_close", car.transform, new Vector3(-3.2f, 1.45f, 1.7f), new Vector3(-0.6f, 0.65f, 0f), 42f, other);
                    Picture(n + "_flat", car.transform, new Vector3(-4.6f, 1.1f, 0f), new Vector3(0f, 0.65f, 0f), 44f, other);
                    Picture(n + "_far", car.transform, new Vector3(-4.6f, 2.0f, -5.0f), new Vector3(0f, 0.7f, 0f), 46f, other);
                }
                else
                {
                    Picture(n + "_close", car.transform, new Vector3(-1.8f, 1.45f, -4.0f), new Vector3(0f, 0.7f, -1.6f), 40f, other);
                    Picture(n + "_flat", car.transform, new Vector3(0f, 0.95f, -5.0f), new Vector3(0f, 0.65f, -1.6f), 32f, other);
                    Picture(n + "_far", car.transform, new Vector3(0f, 1.95f, -6.4f), new Vector3(0f, 0.85f, 0f), 50f, other);
                }
                Picture(n + "_saloon", other.transform, FL, At, 36f, car.gameObject);
            }
            Clear();
            if (x) { body.Apply(was, 0); if (lights != null) lights.shellDef = was; }
        }

        IEnumerator Panes(string id, Vector3 eye, Vector3 at, params GameObject[] away)
        {
            var look = car.GetComponent<DamageLook>();
            DamageGlass.OldRule = true;
            for (int i = 0; i < 30; i++) yield return null;
            Say($"  {id}: the panes by the old rule {look.Now.panes} struck at {look.Now.hitW}");
            Picture(id + "_1old", car.transform, eye, at, 34f, away);
            DamageGlass.OldRule = false;
            for (int i = 0; i < 30; i++) yield return null;
            Say($"  {id}: by the new one {look.Now.panes} struck at {look.Now.hitW}");
            Picture(id + "_2new", car.transform, eye, at, 34f, away);
            Picture(id + "_3side", car.transform, new Vector3(-3.9f, 1.5f, 1.2f), new Vector3(0f, 0.85f, 0.1f), 36f, away);
        }

        // ---- down its side
        IEnumerator Scrape()
        {
            Clear();
            Saloon(P + R * 0.6f, F);
            var go = Quaternion.AngleAxis(7f, Vector3.up) * F;
            yield return Stand(P + R * 0.6f - R * (box.size.x * 0.5f + sedan.colliderSize.x * 0.5f + 0.75f) - F * 6.6f, go);      // (meets it at its doors, not at its nose)
            Say("SCRAPE: the R33 at 16 m/s (36 mph), 7 degrees off, along the standing saloon's left side");
            Picture("scrape_r33_1before", car.transform, FR, At, 34f, other); Picture("scrape_saloon_1before", other.transform, SL, Mid, 38f, car.gameObject);
            CrashShape.Press.Told = new List<string>();
            rb.linearVelocity = go * 16f;
            yield return Run(2.5f, 16f, go);
            foreach (var t in CrashShape.Press.Told.Where(x => !x.Contains("from (0.0,1.0,0.0)")).Take(50)) Say("    " + t);      // (not the road under them)
            CrashShape.Press.Told = null;
            Report("scrape");
            Check(Rubbed(resp.Damage != null ? resp.Damage.incidents : null, false) && Rubbed(other.GetComponent<CrashTraffic>() != null ? other.GetComponent<CrashTraffic>().Incidents : null, true),
                  "scrape: both are booked as rubbed, a light panel row each, and the saloon has a groove");
            Picture("scrape_r33_2after", car.transform, FR, At, 34f, other); Picture("scrape_saloon_2after", other.transform, SL, Mid, 38f, car.gameObject);
            yield return Stand(P + R * 0.6f - R * (box.size.x * 0.5f + sedan.colliderSize.x * 0.5f + 0.9f), F, false);
            Wide("scrape_3both");
            Picture("scrape_r33_3close", car.transform, new Vector3(2.6f, 1.15f, 1.6f), new Vector3(0.7f, 0.55f, 0.1f), 36f, other);
            Picture("scrape_saloon_3close", other.transform, new Vector3(-2.6f, 1.15f, 1.6f), new Vector3(-0.7f, 0.55f, 0.1f), 36f, car.gameObject);
        }

        /// <summary>A rubbed incident with its light panel row (and a groove).</summary>
        static bool Rubbed(List<Incident> l, bool groove) =>
            l != null && l.Any(i => i.rubbed && i.outcome.rows.Any(r => r.id == DamageModel.PanelId) && (!groove || i.dents != null && i.dents.Any(d => d.kind == CrashShape.Groove)));

        // ---- along a wall: at speed it marks the side, at walking pace it does not
        IEnumerator Rail()
        {
            foreach (float v in new[] { 20f, 2.5f })
            {
                Clear();
                Block(P + R * 0.9f, F);
                var go = Quaternion.AngleAxis(5f, Vector3.up) * F;
                yield return Stand(P + R * 0.9f - R * (0.3f + box.size.x * 0.5f + 0.40f) - F * 5.4f, go);
                Say($"RAIL: the R33 at {v:0.0} m/s ({v * 2.237f:0} mph), 5 degrees off, along a concrete block seven metres long");
                rb.linearVelocity = go * v;
                yield return Run(v > 10f ? 1.5f : 3.0f, v, go);
                var L = resp.Damage;
                Say("  the player's: " + (L != null ? string.Join("; ", L.incidents.Select(Show)) : "NO LEDGER"));
                Say($"  the row on the main thread: worst frame {CrashCost.Worst:0.00} ms by the clock, {CrashCost.WorstCpu:0.00} ms of its own");
                foreach (var slow in CrashCost.Slow) Say("    over 0.5: " + slow);
                bool r = L != null && Rubbed(L.incidents, false);
                if (v > 10f)
                {
                    Check(r, "rail at speed: rubbed, with a light panel row");
                    Picture("rail_r33_2after", car.transform, FR, At, 34f, block);
                    Picture("rail_r33_3close", car.transform, new Vector3(2.6f, 1.15f, 1.6f), new Vector3(0.7f, 0.55f, 0.1f), 36f, block);
                }
                else Check(L != null && !L.incidents.Any(i => i.rubbed), "rail at walking pace: no scrape row");
            }
        }

        // ---- between a block and a car
        IEnumerator Wall(bool victimR33)
        {
            Clear();
            string id = victimR33 ? "wall_r33" : "wall_saloon";
            float hv = (victimR33 ? box.size.x : sedan.colliderSize.x) * 0.5f, la = (victimR33 ? sedan.colliderSize.z : box.size.z) * 0.5f;
            Vector3 at = P + R * 0.5f;
            Block(at + R * (hv + 0.12f + 0.3f), F);
            Vector3 from = at - R * (hv + la + 3.2f);
            Say($"SQUEEZE: the {(victimR33 ? "R33" : "saloon")} between a concrete block and the {(victimR33 ? "saloon" : "R33")}'s nose at 13 m/s (29 mph)");
            if (victimR33) { Saloon(from, R); yield return Stand(at, F); }
            else { Saloon(at, F); yield return Stand(from, R); }
            var v = victimR33 ? car.gameObject : other; var a = victimR33 ? other : car.gameObject;
            Picture(id + "_1before_struck_side", v.transform, FL, Mid, 38f, a); Picture(id + "_1before_wall_side", v.transform, FR, Mid, 38f, a, block);
            (victimR33 ? orb : rb).linearVelocity = R * 13f;
            yield return Run(2.5f, 13f, R);
            Report(id);
            int crushes = victimR33 ? resp.Damage != null ? resp.Damage.Crushes : 0 : other.GetComponent<CrashTraffic>() != null ? other.GetComponent<CrashTraffic>().Incidents.Count(i => i.dents != null && i.dents.Any(x => x.kind == 1)) : 0;
            Check(crushes > 0, id + ": found as a crush, not only as a hit");
            Picture(id + "_2after_struck_side", v.transform, FL, Mid, 38f, a); Picture(id + "_2after_wall_side", v.transform, FR, Mid, 38f, a, block);
            Wide(id + "_3both");
        }

        // ---- the stand-in: a bumper hangs, then it is gone
        IEnumerator Panels()
        {
            Clear();
            if (CrashReal.cut == null) { Say("PANELS: no stand-in here"); yield break; }
            body.Apply(CrashReal.cut, 0);
            if (lights != null) lights.shellDef = CrashReal.cut;
            foreach (var ci in car.GetComponentsInChildren<CockpitInterior>(true)) ci.Show(false, false);
            Saloon(P + F * 9f, -F);
            yield return Stand(P + R * 0.8f, F);
            Say($"  (warm-up: {CrashWarm.Told}; rehearsed: {CrashWarm.Rehearsed}; panels: {CrashWarm.PanelsTold})");
            Say("PANELS: " + CrashReal.cut.key + "; the saloon rolls into its nose, over its left half, 11 m/s (25 mph)");
            Picture("panels_1before", car.transform, FL, At, 34f, other);
            Picture("panels_1before_nose", car.transform, new Vector3(-1.5f, 0.95f, 4.3f), new Vector3(0f, 0.45f, 1.6f), 34f, other);
            for (int k = 0; k < 2; k++)
            {
                orb.linearVelocity = -F * (k == 0 ? 11f : 20f);
                CrashCost.Reset();
                CarParts.Told = new List<string>();
                yield return Run(k == 0 ? 2.0f : 2.6f, 0f, F);
                Report("panels " + (k + 1), false);
                foreach (var t in CarParts.Told.Distinct()) Say("    " + t);
                CarParts.Told = null;
                var cp = CarParts.Find(body.bodyFilter);
                int hang = cp != null ? cp.Hanging : 0, off = cp != null ? cp.Gone : 0;
                Say($"  hanging {Names(hang)}; gone {Names(off)}; on the road {CrashDebris.Count}");
                if (k == 0) Check((off | hang & CarParts.LoosePanels) == 0, "struck once at 25 mph: dented, and everything is still on it");
                else Check((off & CarParts.BumperF) != 0 && CrashDebris.Count > 0, "struck again, harder: the front bumper is gone and lies on the road");
                Picture(k == 0 ? "panels_2hanging" : "panels_3gone", car.transform, FL, At, 34f, other);
                Picture(k == 0 ? "panels_2hanging_nose" : "panels_3gone_nose", car.transform, new Vector3(-1.5f, 0.95f, 4.3f), new Vector3(0f, 0.45f, 1.6f), 34f, other);
                Wide(k == 0 ? "panels_2hanging_wide" : "panels_3gone_wide");
                var lies = k == 1 ? FindObjectsByType<CrashDebris>(FindObjectsSortMode.None).FirstOrDefault() : null;
                if (lies != null)
                {
                    // from behind the lost panel to the car it came off
                    var own = new Bounds(lies.middle, lies.size);
                    Vector3 mid = lies.transform.TransformPoint(own.center), low = mid;
                    for (int q = 0; q < 8; q++)
                    {
                        var p = lies.transform.TransformPoint(own.center + Vector3.Scale(own.extents, new Vector3((q & 1) * 2 - 1, (q & 2) - 1, (q & 4) / 2 - 1)));
                        if (p.y < low.y) low = p;
                    }
                    Vector3 to = car.transform.position - mid; to.y = 0f;
                    Say($"    {lies.name} lies {to.magnitude:0.0} m from the car, its lowest corner {low.y - Road(low).y:0.00} m over the road, size {own.size.x:0.0} x {own.size.y:0.0} x {own.size.z:0.0}");
                    var t = new GameObject("eye").transform;
                    t.SetPositionAndRotation(mid, Quaternion.LookRotation(to.normalized, Vector3.up));
                    Picture("panels_4on_the_road", t, new Vector3(-1.6f, 1.5f, -3.0f), new Vector3(0f, 0.25f, 0.9f), 46f, other);
                    // the panel itself, from before and from behind it
                    t.SetPositionAndRotation(mid, Quaternion.LookRotation(Vector3.ProjectOnPlane(lies.transform.forward, Vector3.up).normalized, Vector3.up));
                    Picture("panels_5its_outside", t, new Vector3(-1.2f, 1.1f, 2.6f), new Vector3(0f, 0.2f, 0f), 42f, other, car.gameObject);
                    Picture("panels_6its_inside", t, new Vector3(1.2f, 1.1f, -2.6f), new Vector3(0f, 0.2f, 0f), 42f, other, car.gameObject);
                    DestroyImmediate(t.gameObject);
                }
                if (k == 0)
                {
                    Say("  again at 20 m/s (45 mph), over the whole nose");
                    DestroyImmediate(other);
                    Saloon(P + F * 12f, -F);
                    yield return Stand(P + R * 0.25f, F, false);
                }
            }
        }

        // ---- does the picture stop?
        IEnumerator Cost()
        {
            Say("COST: the corner crash again, chase view at 1920 x 1080, no frame limit (editor; frame times on the clock)");
            int vs = QualitySettings.vSyncCount, cap = Application.targetFrameRate;
            var ft = new FrameTiming[1];
            var rt = new RenderTexture(1920, 1080, 24);
            var offs = new List<double>(); var ons = new List<double>(); var gOff = new List<double>(); var gOn = new List<double>(); double wOff = 0, wOn = 0, rowWorst = 0, rowCpu = 0;
            for (int k = 0; k < 4; k++)
            {
                bool on = k % 2 == 1;
                CrashShape.On = on;
                Clear();
                Saloon(P, -F);
                yield return Stand(P - F * 13f + R * (0.62f * box.size.x), F);
                cam.fieldOfView = 50f;
                rb.linearVelocity = F * 17.9f;
                still = false;
                CrashCost.Reset();
                int gc = System.GC.CollectionCount(0);
                var l = new List<double>(); var gp = new List<double>(); int hit = -1, held = 0;
                if (!Blind) cam.targetTexture = rt;
                for (int i = 0; i < 6000 && (hit < 0 || i <= hit + 200); i++)
                {
                    if (QualitySettings.vSyncCount != 0 || Application.targetFrameRate != -1) { held++; QualitySettings.vSyncCount = 0; Application.targetFrameRate = -1; }
                    cam.transform.position = car.transform.TransformPoint(new Vector3(0f, 1.95f, -6.4f)); cam.transform.LookAt(car.transform.TransformPoint(new Vector3(0f, 0.85f, 0f)));
                    double t0 = Time.realtimeSinceStartupAsDouble;
                    if (!Blind) cam.Render();
                    yield return null;
                    l.Add((Time.realtimeSinceStartupAsDouble - t0) * 1000.0);
                    FrameTimingManager.CaptureFrameTimings();
                    gp.Add(FrameTimingManager.GetLatestTimings(1, ft) > 0 ? ft[0].gpuFrameTime : 0.0);
                    if (hit < 0 && wreck.at >= 0f) hit = i;
                }
                cam.targetTexture = null;
                double Mid(IEnumerable<double> x) { var s = x.Where(q => q > 0.0).OrderBy(q => q).ToList(); return s.Count == 0 ? 0.0 : s[s.Count / 2]; }
                if (hit < 0) { Say("  row " + (on ? "ON" : "off") + ": no hit in " + l.Count + " frames"); continue; }
                var part = l.Skip(hit).ToList(); var gpart = gp.Skip(hit).ToList();
                (on ? gOn : gOff).AddRange(gpart.Where(q => q > 0.0));
                double worst = part.Max();
                Say($"  row {(on ? "ON " : "off")}: before the hit {Mid(l.Skip(Mathf.Max(0, hit - 60)).Take(Mathf.Min(60, hit))):0.00} ms (card {Mid(gp.Skip(Mathf.Max(0, hit - 60)).Take(Mathf.Min(60, hit))):0.00}); the hit's frame {part[0]:0.0}, then {string.Join(", ", part.Skip(1).Take(3).Select(q => q.ToString("0.0")))}; 200 after it: median {Mid(part):0.00} ms (card {Mid(gpart):0.00}), over 8 ms {part.Count(q => q > 8.0)} times; the limit came back {held} times; worst {worst:0.0} ms (frame {part.IndexOf(worst)} after the hit), garbage runs {System.GC.CollectionCount(0) - gc}" +
                    (on ? $"; the row itself {CrashCost.Total:0.00} ms in {CrashCost.Frames} frames, worst {CrashCost.Worst:0.00} ms by the clock, {CrashCost.WorstCpu:0.00} ms of its own" : ""));
                if (on) foreach (var slow in CrashCost.Slow) Say("    over 0.5: " + slow);
                (on ? ons : offs).AddRange(part);
                if (on) { rowWorst = System.Math.Max(rowWorst, CrashCost.Worst); rowCpu = System.Math.Max(rowCpu, CrashCost.WorstCpu); }
                if (on) wOn = System.Math.Max(wOn, worst); else wOff = System.Math.Max(wOff, worst);
            }
            CrashShape.On = true; QualitySettings.vSyncCount = vs; Application.targetFrameRate = cap;
            DestroyImmediate(rt);
            double M(List<double> x) { if (x.Count == 0) return 0.0; x.Sort(); return x[x.Count / 2]; }
            Say($"  over two crashes each: median {M(offs):0.00} off, {M(ons):0.00} on; card {M(gOff):0.00} off, {M(gOn):0.00} on (0: not measured); worst {wOff:0.0} off, {wOn:0.0} on");
            Say($"  by the clock the worst frame of three gave {rowWorst:0.00} ms to the crash (other programs' time counts in it)");
            Check(rowCpu <= 1.0, $"no frame gives more than 1 ms of the main thread's own time to the crash: the worst of three was {rowCpu:0.00} ms");
            still = true;
            for (int i = 0; i < 30; i++) yield return null;
        }
    }
}
