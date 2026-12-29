using System.Collections.Generic;
using System.Diagnostics;
using System.Reflection;
using UnityEngine;
using UnityEngine.SceneManagement;
using Debug = UnityEngine.Debug;

namespace PSXRacing
{
    /// <summary>
    /// THE FIRST CRASH COSTS NO MORE THAN THE SECOND (DAMAGE-1224, LAB "crashbody"). Measured on 12-25: the first contact of a
    /// drive took 11 ms of the main thread, the same contact later 0.4 to 1.2. The difference is code met for the first time
    /// (a Mono build compiles it there and then, the wrappers of the engine's own calls with it). So all of it is met before:
    ///   <see cref="Once"/>      beside the game: the crash code and whatever it calls is compiled on a worker;
    ///   <see cref="Rehearse"/>  behind the loading screen, once: two boxes really collide in a physics scene of their own, and
    ///                      the books, the dents, the bent mesh, the look and the traffic's side of it run for them;
    ///   <see cref="Panels"/>    the same for the first model with panels of its own: they are made, let go and bent.
    /// Nothing of it is seen, heard, saved or left behind but one empty scene, which goes with the next one loaded.
    /// </summary>
    public static class CrashWarm
    {
        static bool done, rehearsed, panels;
        /// <summary>For a bench.</summary>
        public static string Told = "not run", Rehearsed = "not run", PanelsTold = "not run";

        static readonly System.Type[] Ours =
        {
            typeof(CrashShape), typeof(CrashTraffic), typeof(CrashContact), typeof(CrashBody), typeof(CrashWork), typeof(CrashSource), typeof(DentField), typeof(DentRules),
            typeof(CrashDebris), typeof(CrashGlass), typeof(CrashCost), typeof(CrashWorker), typeof(CarParts), typeof(DamageLedger), typeof(DamageModel), typeof(DamageRules),
            typeof(DamageGlass), typeof(DamageLook), typeof(SrsBag), typeof(LifeSim.Paint), typeof(CarCovers),
        };

        // ================= the grid, behind the loading screen =================
        static readonly HashSet<CrashSource> grid = new HashSet<CrashSource>();
        static int gridCars, gridScene, leftAtFirst; static float heldFrom = -1f;
        /// <summary>So much longer the loading screen may stand for the player's car and the grid (coordinator, 12-29), s.</summary>
        const float HoldMost = 1.5f;

        /// <summary>A car of the player's or the grid's asked for its shell.</summary>
        internal static void OnTheGrid(CrashSource s)
        {
            int scene = SceneManager.GetActiveScene().handle.GetHashCode();
            if (scene != gridScene) { gridScene = scene; grid.Clear(); gridCars = 0; heldFrom = -1f; }
            grid.Add(s); gridCars++;
        }

        /// <summary>The screen could lift now. True: a shell of the grid is not ready and the time is not up. What is left then goes on beside the
        /// race. One line in the log says how it went.</summary>
        public static bool Hold(out int left)
        {
            left = 0;
            if (!CrashShape.On || grid.Count == 0) return false;
            double wait = 0.0, work = 0.0;
            foreach (var s in grid)
            {
                if (!s.ready && s.failed == null) { left++; continue; }
                wait = System.Math.Max(wait, s.waitedMs); work = System.Math.Max(work, s.prepMs);
            }
            float now = Time.realtimeSinceStartup;
            if (heldFrom < 0f) { heldFrom = now; leftAtFirst = left; }
            if (left > 0 && now - heldFrom < HoldMost) { CrashWorker.Hurry(true); return true; }
            CrashWorker.Hurry(false);
            Debug.Log($"[CrashWarm] the grid: {gridCars} cars, {grid.Count} shells ({gridCars - grid.Count} shared), each made once; longest wait in line {wait:0} ms, longest work {work:0} ms; " +
                      $"{leftAtFirst} not ready when the screen could lift, held {now - heldFrom:0.00} s, {left} go on beside the race");
            grid.Clear(); gridCars = 0; heldFrom = -1f;
            return false;
        }

        /// <summary>The compiling, on a worker (nothing to do in an IL2CPP build).</summary>
        public static void Once()
        {
            if (done || !Application.isPlaying) return;
            done = true;
#if ENABLE_MONO
            // (compiling a method also starts its class: that belongs on this thread, for a class may ask the engine something then)
            foreach (var t in Ours) Start(t);
            CrashWorker.Do(Compile, CrashWorker.Player);
#endif
        }

#if ENABLE_MONO
        const BindingFlags All = BindingFlags.Static | BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;

        static void Start(System.Type t)
        {
            if (t.ContainsGenericParameters) return;
            try { System.Runtime.CompilerServices.RuntimeHelpers.RunClassConstructor(t.TypeHandle); } catch (System.Exception) { }
            foreach (var q in t.GetNestedTypes(All)) Start(q);
        }

        static void Compile()
        {
            long t0 = Stopwatch.GetTimestamp();
            int own = 0, called = 0;
            var seen = new HashSet<System.IntPtr>();
            var ours = new HashSet<System.Type>();
            void Mine(System.Type t) { if (t.ContainsGenericParameters) return; ours.Add(t); foreach (var q in t.GetNestedTypes(All)) Mine(q); }
            foreach (var t in Ours) Mine(t);
            bool Make(MethodBase m)
            {
                if (m == null || m.IsAbstract || m.ContainsGenericParameters || m.DeclaringType == null || m.DeclaringType.ContainsGenericParameters) return false;
                if (!seen.Add(m.MethodHandle.Value)) return false;
                m.MethodHandle.GetFunctionPointer();
                return true;
            }
            foreach (var t in ours)
            {
                var l = new List<MethodBase>(t.GetMethods(All));
                l.AddRange(t.GetConstructors(All));
                foreach (var m in l)
                {
                    try { if (Make(m)) own++; } catch (System.Exception) { continue; }
                    byte[] il = null;
                    try { il = m.GetMethodBody()?.GetILAsByteArray(); } catch (System.Exception) { }
                    if (il == null) continue;
                    foreach (int token in Calls(il))
                        try
                        {
                            var c = m.Module.ResolveMethod(token);
                            // (a class of the game or the engine with a start of its own is left alone: this is not its thread)
                            if (c.DeclaringType == null || ours.Contains(c.DeclaringType) || c.DeclaringType.TypeInitializer != null && c.DeclaringType.Assembly != typeof(object).Assembly) continue;
                            if (Make(c)) called++;
                        }
                        catch (System.Exception) { }
                }
            }
            Told = $"{own} methods and {called} they call compiled in {(Stopwatch.GetTimestamp() - t0) * 1000.0 / Stopwatch.Frequency:0} ms beside the game";
        }

        /// <summary>The methods a method's body calls, as tokens.</summary>
        static IEnumerable<int> Calls(byte[] il)
        {
            int i = 0;
            while (i < il.Length)
            {
                int op = il[i++], size;
                bool call = false;
                if (op == 0xFE)
                {
                    if (i >= il.Length) yield break;
                    op = il[i++];
                    call = op == 0x06 || op == 0x07;
                    size = call || op == 0x15 || op == 0x16 || op == 0x1C ? 4 : op >= 0x09 && op <= 0x0E ? 2 : op == 0x12 || op == 0x19 ? 1 : 0;
                }
                else if (op == 0x45)
                {
                    if (i + 4 > il.Length) yield break;
                    size = 4 + 4 * System.BitConverter.ToInt32(il, i);
                }
                else
                {
                    call = op == 0x28 || op == 0x6F || op == 0x73;
                    size = call || op == 0x20 || op == 0x22 || op == 0x27 || op == 0x29 || op >= 0x38 && op <= 0x44 || op >= 0x70 && op <= 0x75 || op == 0x79 || op >= 0x7B && op <= 0x81 ||
                           op == 0x8C || op == 0x8D || op == 0x8F || op >= 0xA3 && op <= 0xA5 || op == 0xC2 || op == 0xC6 || op == 0xD0 || op == 0xDD ? 4
                         : op == 0x21 || op == 0x23 ? 8
                         : op >= 0x0E && op <= 0x13 || op == 0x1F || op >= 0x2B && op <= 0x37 || op == 0xDE ? 1 : 0;
                }
                if (size < 0 || i + size > il.Length) yield break;
                if (call) yield return System.BitConverter.ToInt32(il, i);
                i += size;
            }
        }
#endif

        // ================= the rehearsal =================
        sealed class Feeler : MonoBehaviour
        {
            public System.Action<Collision, bool> felt;
            void OnCollisionEnter(Collision c) => felt?.Invoke(c, true);
            void OnCollisionStay(Collision c) => felt?.Invoke(c, false);
        }

        static readonly Vector3 Half = new Vector3(0.3f, 0.3f, 1.5f), Far = new Vector3(0f, -4000f, 0f);

        static GameObject Stand(string name, Scene scene, Vector3 at, Mesh body, Material paint, bool moves)
        {
            var go = new GameObject("CrashWarm " + name);
            go.SetActive(false);
            go.transform.position = Far + at;
            go.AddComponent<BoxCollider>().size = Half * 2f;
            if (moves)
            {
                var rb = go.AddComponent<Rigidbody>();
                rb.mass = 1400f; rb.useGravity = false;
                go.AddComponent<MeshFilter>().sharedMesh = body;
                var r = go.AddComponent<MeshRenderer>();
                r.sharedMaterial = paint; r.forceRenderingOff = true;
                go.AddComponent<Feeler>();
            }
            SceneManager.MoveGameObjectToScene(go, scene);
            go.SetActive(true);
            return go;
        }

        /// <summary>The box as a mesh, a few triangles a side.</summary>
        static Mesh Box()
        {
            var v = new List<Vector3>(); var n = new List<Vector3>(); var uv = new List<Vector2>(); var t = new List<int>();
            for (int f = 0; f < 6; f++)
            {
                Vector3 N = Vector3.zero; N[f / 2] = f % 2 == 0 ? 1f : -1f;
                Vector3 U = Vector3.zero; U[(f / 2 + 1) % 3] = 1f;
                Vector3 V = Vector3.Cross(N, U);
                int i = v.Count;
                for (int k = 0; k < 4; k++)
                {
                    float a = k == 1 || k == 2 ? 1f : -1f, b = k > 1 ? 1f : -1f;
                    v.Add(Vector3.Scale(N + U * a + V * b, Half)); n.Add(N); uv.Add(new Vector2(0.5f + a * 0.1f, 0.5f + b * 0.1f));
                }
                t.AddRange(new[] { i, i + 1, i + 2, i, i + 2, i + 3 });
            }
            var m = new Mesh { name = "CrashWarm", hideFlags = HideFlags.DontSave };
            m.SetVertices(v); m.SetNormals(n); m.SetUVs(0, uv); m.SetTriangles(t, 0);
            m.RecalculateTangents(); m.RecalculateBounds();
            return m;
        }

        /// <summary>Behind the loading screen, once a session: a crash from the first touch to the bent body, with no car in it.</summary>
        public static void Rehearse(CarModelDef def)
        {
            if (rehearsed || def == null || !Application.isPlaying) return;
            rehearsed = true;
            var sw = Stopwatch.StartNew();
            float blow = CrashShape.LastBlow;
            double budget = CrashBody.FrameMs;
            var things = new List<GameObject>();
            Mesh box = null;
            int felt = 0;
            try
            {
                CrashBody.FrameMs = 1e6;
                box = Box();
                var paint = def.skinMaterials != null && def.skinMaterials.Length > 0 ? def.skinMaterials[0] : null;
                // (its own scene, so its own physics: no step of it touches the road. It stays, empty, until the next scene is loaded:
                // taking it away by hand would tell the game that a stage had been left)
                var scene = SceneManager.CreateScene("CrashWarm", new CreateSceneParameters(LocalPhysicsMode.Physics3D));
                var car = Stand("car", scene, Vector3.zero, box, paint, true); things.Add(car);
                var other = Stand("other", scene, new Vector3(-0.72f, 0f, -1f), box, paint, true); things.Add(other);
                things.Add(Stand("wall", scene, new Vector3(0.62f, 0f, 0f), null, null, false));
                var book = DamageLedger.ForRehearsal(car.GetComponent<Rigidbody>(), Half);
                var traffic = other.AddComponent<CrashTraffic>();
                float now = Time.time;
                car.GetComponent<Feeler>().felt = (c, enter) => { felt++; CrashCost.In("rehearsal"); book.OnContact(c, enter, now); CrashCost.Out(); };
                other.GetComponent<Feeler>().felt = (c, enter) => { felt++; CrashCost.In("rehearsal"); traffic.Rehearse(c, enter, now, Half); CrashCost.Out(); };
                // it is struck from the side at 27 mph, pressed on the wall, and the other one scrapes along it
                other.GetComponent<Rigidbody>().linearVelocity = new Vector3(12f, 0f, 15f);
                var physics = scene.GetPhysicsScene();
                for (int i = 0; i < 14; i++) { now += 0.02f; physics.Simulate(0.02f); }
                // the look, and the body's own shape: at once, and by the way it goes in a drive
                traffic.Show(true); traffic.Show(false);
                LifeSim.Paint.SwatchOf(def, 0);
                CrashShape.TintOf(null);
                var dents = new List<Dent>();
                CrashShape.DentsOf(null, book.incidents, float.PositiveInfinity, Half, dents);
                if (dents.Count == 0) dents.Add(new Dent { p = new Vector3(-Half.x, 0f, 0f), d = Vector3.right, a = 0.3f, b = 0.3f, depth = 0.1f });
                CrashBody.Rehearse(car.GetComponent<MeshFilter>(), dents);
                var piece = CrashDebris.Throw(car.transform, car.GetComponent<Rigidbody>(), other.transform);
                if (piece != null) things.Add(piece.gameObject);
            }
            catch (System.Exception e) { UnityEngine.Debug.LogWarning("[CrashWarm] " + e); }
            finally
            {
                foreach (var g in things) if (g != null) Object.DestroyImmediate(g);
                CrashSource.Forget(box);
                if (box != null) Object.DestroyImmediate(box);
                CrashShape.LastBlow = blow;
                CrashBody.FrameMs = budget;
            }
            Rehearsed = $"{felt} contacts, {sw.Elapsed.TotalMilliseconds:0} ms";
            UnityEngine.Debug.Log("[CrashWarm] rehearsed a crash: " + Rehearsed);
        }

        /// <summary>...and for the first model whose panels come off.</summary>
        public static void Panels(CarModelDef def)
        {
            if (panels || def == null || !Application.isPlaying) return;
            var sw = Stopwatch.StartNew();
            float blow = CrashShape.LastBlow;
            var go = new GameObject("CrashWarm panels");
            try
            {
                CrashShape.LastBlow = -100f;
                go.transform.position = Far;
                panels = CarParts.Rehearse(go, def);
            }
            catch (System.Exception e) { panels = true; UnityEngine.Debug.LogWarning("[CrashWarm] " + e); }
            finally
            {
                Object.DestroyImmediate(go);
                CrashShape.LastBlow = blow;
            }
            if (!panels) return;
            PanelsTold = $"{def.key}, {sw.Elapsed.TotalMilliseconds:0} ms";
            UnityEngine.Debug.Log("[CrashWarm] rehearsed its panels: " + PanelsTold);
        }
    }
}
