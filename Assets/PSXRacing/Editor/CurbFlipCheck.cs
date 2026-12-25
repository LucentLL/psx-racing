using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// CURBS AND FLIPS (physics-1225, play mode, no baked scene needed). The owner, 2026-12-25: "a lot of AI cars flip
    /// randomly only open road for no apparent reason" and "my car launches unrealistically high on a collision (like
    /// 40ft into the air when hitting a curb)". A bare field of road strips in an empty scene; on each one real car
    /// (CarController, CollisionResponder, the body box, the ghost filter, the collision mode its role is built with) is
    /// let go at a speed and an angle and left alone, throttle holding the speed, steering straight. Measured for every
    /// car: the highest its body origin came over the ground under it, its fastest climb, its largest tilt, and which
    /// collider gave the hardest upward shove.
    /// Run: -executeMethod PSXRacing.EditorTools.CurbFlipCheck.Run (writes PSXRacing_curb_flip.txt; exit 1 on a FAIL).
    /// PSX_CURBFLIP_ONLY=text runs the groups whose name holds it.
    /// </summary>
    public static class CurbFlipCheck
    {
        internal static StringBuilder log;
        internal static int failures;

        [MenuItem("PSX Racing/Check Curbs And Flips (play mode)")]
        public static void Run()
        {
            log = new StringBuilder(); failures = 0;
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            EditorSettings.enterPlayModeOptionsEnabled = true;
            EditorSettings.enterPlayModeOptions = EnterPlayModeOptions.DisableDomainReload;
            EditorApplication.playModeStateChanged += OnState;
            EditorApplication.EnterPlaymode();
        }

        static void OnState(PlayModeStateChange st)
        {
            if (st != PlayModeStateChange.EnteredPlayMode) return;
            EditorApplication.playModeStateChanged -= OnState;
            new GameObject("CurbFlipRunner").AddComponent<CurbFlipRunner>();
        }

        internal static void Finish()
        {
            log.AppendLine(failures == 0 ? "CURBS AND FLIPS: ALL BEHAVE." : failures + " FAILURE(S).");
            File.WriteAllText(Path.Combine(Path.GetDirectoryName(Application.dataPath), "PSXRacing_curb_flip.txt"), log.ToString());
            Debug.Log("[CurbFlip]\n" + log);
            EditorApplication.Exit(failures == 0 ? 0 : 1);
        }
    }

    /// <summary>What one test car did (its own component: the collision callbacks come to it).</summary>
    public class CurbFlipProbe : MonoBehaviour
    {
        public Rigidbody rb; public CarController car;
        public float peak, vyMax, tilt, shove, dvMax; public string shoveBy = "-"; public Vector3 shoveN; public float shoveAt = -1f;
        public float airS, slowest = 1e9f; public System.Func<Vector3, float> groundY; public float startY; public bool on; public float t;
        public float penMax; float vyWas; Vector3 vWas; public Vector3 endV;
        void Upd(Collision c)
        {
            if (!on) return;
            float up = Mathf.Abs(c.impulse.y) / rb.mass * Mathf.Sign(Vector3.Dot(c.impulse, c.GetContact(0).normal)) * Mathf.Sign(c.GetContact(0).normal.y);
            for (int i = 0; i < c.contactCount; i++) penMax = Mathf.Max(penMax, -c.GetContact(i).separation);
            if (up > shove) { shove = up; shoveBy = c.collider.name; shoveN = c.GetContact(0).normal; shoveAt = t; }
        }
        void OnCollisionEnter(Collision c) => Upd(c);
        void OnCollisionStay(Collision c) => Upd(c);
        void FixedUpdate()
        {
            if (!on) return;
            t += Time.fixedDeltaTime;
            var p = rb.position; float g = groundY(p);
            peak = Mathf.Max(peak, p.y - g - startY);
            vyMax = Mathf.Max(vyMax, rb.linearVelocity.y);
            tilt = Mathf.Max(tilt, Vector3.Angle(transform.up, Vector3.up));
            if (t > 0.04f) dvMax = Mathf.Max(dvMax, (rb.linearVelocity - vWas).magnitude);
            vWas = rb.linearVelocity;
            if (!car.anyWheelGrounded) airS += Time.fixedDeltaTime;
            slowest = Mathf.Min(slowest, rb.linearVelocity.magnitude);
            endV = rb.linearVelocity;
        }
    }

    public class CurbFlipRunner : MonoBehaviour
    {
        static StringBuilder L => CurbFlipCheck.log;
        static string F(float v, string f = "0.0") => v.ToString(f, CultureInfo.InvariantCulture);
        const float Mph = 0.44704f, Ft = 3.28084f;
        PhysicsMaterial carPhys, wallPhys, slide;
        readonly List<GameObject> made = new List<GameObject>();
        float laneX;

        class Job { public string what; public CurbFlipProbe p; public float mph, ang; public bool rival; public float hold; }
        readonly List<Job> jobs = new List<Job>();

        IEnumerator Start()
        {
            Application.runInBackground = true; QualitySettings.vSyncCount = 0;
            Time.fixedDeltaTime = 1f / 60f; Time.captureDeltaTime = 1f / 60f;
            CarController.StaticGripOn = CarController.StaticGripOn;
            carPhys = Mat(0.06f, 0.05f); wallPhys = Mat(0.05f, 0.05f); slide = Mat(0.04f, 0f);
            string only = System.Environment.GetEnvironmentVariable("PSX_CURBFLIP_ONLY");
            bool On(string g) => string.IsNullOrEmpty(only) || g.Contains(only);
            var watch = System.Diagnostics.Stopwatch.StartNew();
            var g1 = new (string, IEnumerator)[]
            {
                ("curb chamfered (city)", Curbs("curb chamfered (city)", new[] { new Vector2(0f, 0f), new Vector2(0.22f, 0.11f), new Vector2(0.40f, 0.15f) })),
                ("curb plumb 6 in", Curbs("curb plumb 6 in", new[] { new Vector2(0f, 0f), new Vector2(0.012f, 0.13f), new Vector2(0.045f, 0.15f) })),
                ("curb plumb 9 in", Curbs("curb plumb 9 in", new[] { new Vector2(0f, 0f), new Vector2(0.01f, 0.22f), new Vector2(0.03f, 0.23f) })),
                ("bank toe 45 deg 1 m", Curbs("bank toe 45 deg 1 m", new[] { new Vector2(0f, 0f), new Vector2(1f, 1f), new Vector2(3f, 1.1f) })),
                ("straight road", Straights()),
                ("inside a solid", Inside()),
            };
            foreach (var (name, run) in g1)
            {
                if (!On(name)) continue;
                L.AppendLine("== " + name);
                yield return StartCoroutine(run);
                File.WriteAllText(Path.Combine(Path.GetDirectoryName(Application.dataPath), "PSXRacing_curb_flip.txt"), L.ToString());
            }
            L.AppendLine("wall time " + F((float)watch.Elapsed.TotalSeconds) + " s");
            CurbFlipCheck.Finish();
        }

        static PhysicsMaterial Mat(float f, float b) => new PhysicsMaterial("m" + f) { dynamicFriction = f, staticFriction = f, bounciness = b, frictionCombine = PhysicsMaterialCombine.Minimum, bounceCombine = PhysicsMaterialCombine.Minimum };

        GameObject Solid(string name, List<Vector3> v, List<int> tr, int layer, PhysicsMaterial pm)
        {
            var m = new Mesh { name = name, indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            m.SetVertices(v); m.SetTriangles(tr, 0); m.RecalculateNormals(); m.RecalculateBounds();
            var go = new GameObject(name) { layer = layer };
            var mc = go.AddComponent<MeshCollider>(); mc.sharedMesh = m; mc.sharedMaterial = pm;
            made.Add(go);
            return go;
        }

        /// <summary>A sheet over plan x (across) and z (along), height by y(x, z), cells of the given steps.</summary>
        GameObject Sheet(string name, float[] xs, float z0, float z1, float dz, System.Func<float, float, float> y, int layer, PhysicsMaterial pm)
        {
            var v = new List<Vector3>(); var t = new List<int>();
            int nz = Mathf.Max(1, Mathf.RoundToInt((z1 - z0) / dz)), nx = xs.Length;
            for (int j = 0; j <= nz; j++) { float z = Mathf.Lerp(z0, z1, j / (float)nz); for (int i = 0; i < nx; i++) v.Add(new Vector3(xs[i], y(xs[i], z), z)); }
            for (int j = 0; j < nz; j++) for (int i = 0; i + 1 < nx; i++)
                { int a = j * nx + i, b = a + 1, c = a + nx, d = c + 1; t.Add(a); t.Add(c); t.Add(b); t.Add(b); t.Add(c); t.Add(d); }
            return Solid(name, v, t, layer, pm);
        }

        static readonly FieldInfo HubMaxF = typeof(CarBody).GetField("hubMax", BindingFlags.NonPublic | BindingFlags.Instance);

        /// <summary>One car as the builder makes it (BuildOneCar), without its paint: the physics is all here.</summary>
        CurbFlipProbe Car(string name, Vector3 at, float yaw, float mps, bool rival, float bottom, System.Func<Vector3, float> groundY)
        {
            var go = new GameObject(name) { layer = 2 };
            go.transform.SetPositionAndRotation(at + Vector3.up * 0.02f, Quaternion.Euler(0f, yaw, 0f));
            var rb = go.AddComponent<Rigidbody>(); rb.mass = 1280f; rb.interpolation = RigidbodyInterpolation.Interpolate;
            rb.collisionDetectionMode = rival ? CollisionDetectionMode.ContinuousSpeculative : CollisionDetectionMode.ContinuousDynamic;
            var box = go.AddComponent<BoxCollider>(); box.size = new Vector3(1.72f, 1.2f, 4.3f); box.center = new Vector3(0f, bottom + 0.6f, 0.02f); box.sharedMaterial = carPhys;
            var shell = go.AddComponent<CarBody>(); shell.applyGeometry = false; HubMaxF.SetValue(shell, new[] { 0.35f, 0.35f, 0.35f, 0.35f });
            var car = go.AddComponent<CarController>();
            car.brakeFrontShare = CarController.DefaultBrakeFrontShare; car.brakeDemandG = CarController.DefaultBrakeDemandG;
            car.steerRateDeg = CarController.DefaultSteerRateDeg; car.maxSteerLowSpeedDeg = CarController.DefaultMaxSteerLowSpeedDeg;
            car.maxSteerHighSpeedDeg = CarController.DefaultMaxSteerHighSpeedDeg; car.steerSpeedFalloff = CarController.DefaultSteerSpeedFalloff;
            car.tireMuFront = CarController.DefaultTireMuFront; car.tireMuRear = CarController.DefaultTireMuRear;
            car.lateralDampGrip = CarController.DefaultLateralDampGrip; car.lateralDampDrift = CarController.DefaultLateralDampDrift; car.lateralDampMaxG = CarController.DefaultLateralDampMaxG;
            go.AddComponent<CollisionResponder>();
            var p = go.AddComponent<CurbFlipProbe>(); p.rb = rb; p.car = car; p.groundY = groundY; p.startY = 0f;
            car.SetRolling(mps);
            made.Add(go);
            return p;
        }

        IEnumerator Drive(float seconds)
        {
            // (the first quarter second settles the springs; then the watch is on)
            float t = 0f;
            while (t < seconds)
            {
                foreach (var j in jobs)
                {
                    if (j.p == null) continue;
                    float v = Vector3.Dot(j.p.rb.linearVelocity, j.p.transform.forward);
                    j.p.car.throttleInput = v < j.mph * Mph ? 0.6f : 0f; j.p.car.brakeInput = 0f; j.p.car.steerInput = 0f;
                    if (!j.p.on && t >= j.hold) { j.p.on = true; j.p.startY = j.p.rb.position.y - j.p.groundY(j.p.rb.position); }
                }
                yield return new WaitForFixedUpdate();
                t += Time.fixedDeltaTime;
            }
        }

        void Clear()
        {
            foreach (var g in made) if (g != null) Destroy(g);
            made.Clear(); jobs.Clear(); laneX = 0f;
        }

        void Table(string head, float failFt)
        {
            L.AppendLine(head);
            foreach (var j in jobs)
            {
                var p = j.p; bool bad = p.peak * Ft > failFt || p.tilt > 90f;
                if (bad) CurbFlipCheck.failures++;
                L.AppendLine($"  {(bad ? "FAIL" : "ok  ")} {j.what,-44} {(j.rival ? "rival " : "player")} {F(j.mph, "0"),3} mph {F(j.ang, "0"),3} deg: up {F(p.peak * Ft),5} ft, climb {F(p.vyMax * Ft),5} ft/s, tilt {F(p.tilt, "0"),3} deg, air {F(p.airS, "0.00")} s, " +
                             $"slowest {F(p.slowest / Mph, "0"),3} mph, end {F(p.endV.magnitude / Mph, "0"),3} mph, hardest shove up {F(p.shove * Ft)} ft/s by {p.shoveBy} n({F(p.shoveN.x, "0.00")},{F(p.shoveN.y, "0.00")},{F(p.shoveN.z, "0.00")}) at {F(p.shoveAt, "0.00")} s, deepest {F(p.penMax * 100f)} cm");
            }
        }

        /// <summary>A road 14 m wide, then the profile (out, up) and the walk behind it, driven at from the road.</summary>
        IEnumerator Curbs(string name, Vector2[] prof)
        {
            float[] mphs = { 20f, 40f, 60f, 90f }, angs = { 5f, 15f, 30f, 45f, 90f };
            foreach (float bottom in new[] { 0.22f, 0.14f })
            {
                foreach (bool rival in new[] { false, true })
                    foreach (float mph in mphs)
                        foreach (float a in angs)
                        {
                            float X = laneX; laneX += 260f;
                            float len = 160f;
                            // road x from X-60 to X, the curb line at x = X, the walk to X+90
                            Sheet("Roads", new[] { X - 60f, X - 40f, X - 20f, X - 7f, X }, -len, len, 6f, (x, z) => 0f, 8, slide);
                            var xs = new List<float>(); var ys = new List<float>();
                            foreach (var q in prof) { xs.Add(X + q.x); ys.Add(q.y); }
                            float top = prof[prof.Length - 1].y;
                            for (float d = 2f; d <= 90f; d += 8f) { if (X + d <= xs[xs.Count - 1]) continue; xs.Add(X + d); ys.Add(top); }
                            var xa = xs.ToArray(); var ya = ys;
                            Sheet("Ground", xa, -len, len, 4f, (x, z) => ya[System.Array.IndexOf(xa, x)], 0, slide);
                            float G(Vector3 p) { float o = p.x - X; if (o <= 0f) return 0f; for (int i = 1; i < prof.Length; i++) if (o < prof[i].x) return Mathf.Lerp(prof[i - 1].y, prof[i].y, Mathf.InverseLerp(prof[i - 1].x, prof[i].x, o)); return top; }
                            float v = mph * Mph, yaw = a;                       // yaw a from +z toward +x: a deg to the curb line
                            Vector3 dir = Quaternion.Euler(0f, yaw, 0f) * Vector3.forward;
                            // released so that its nose is 0.45 s from the curb, at least
                            float need = (v * 0.5f + 2.6f) * dir.x + 1.0f;
                            Vector3 at = new Vector3(X - need, 0f, -Mathf.Min(60f, need / Mathf.Max(dir.x, 0.05f) * 0.5f));
                            var p0 = Car(name, at, yaw, v, rival, bottom, G);
                            jobs.Add(new Job { what = name + " floor " + F(bottom * Ft * 12f, "0") + " in", p = p0, mph = mph, ang = a, rival = rival, hold = 0.25f });
                        }
                yield return Drive(3f);
                Table($"  -- body floor {F(bottom * 100f, "0")} cm over the car's own zero", 3f);
                Clear(); yield return null; yield return null;
            }
        }

        /// <summary>Straight roads with what a tile or a stage puts under a car: seams, strips over each other, ground just under the road, crests, sags.</summary>
        IEnumerator Straights()
        {
            var rnd = new System.Random(5);
            var kinds = new (string what, System.Func<float, float> y, float groundUnder, bool lap)[]
            {
                ("flat, 24 m strips end to end", z => 0f, 0f, false),
                ("flat, strips lapped 1.5 cm", z => 0f, 0f, true),
                ("ground 4 cm under the road, rough", z => 0f, 0.04f, false),
                ("rolling road, ground 4 cm under", z => 1.6f * Mathf.Sin(z / 28f), 0.04f, false),
                ("sag -8% to +8%, ground 4 cm under", z => Mathf.Abs(z - 120f) * 0.08f, 0.04f, false),
                ("crest +8% to -8%", z => -Mathf.Abs(z - 120f) * 0.08f, 0.04f, false),
            };
            foreach (float bottom in new[] { 0.22f, 0.14f })
            {
                foreach (var k in kinds)
                    foreach (bool rival in new[] { false, true })
                        foreach (float mph in new[] { 60f, 90f, 120f, 150f })
                        {
                            float X = laneX; laneX += 60f;
                            float z = -10f; int n = 0;
                            while (z < 330f)
                            {
                                float lift = k.lap && (n & 1) == 1 ? 0.015f : 0f; float z0 = z - (k.lap ? 0.6f : 0f), z1 = z + 24f;
                                Sheet("Roads", new[] { X - 5.5f, X - 1.8f, X, X + 1.8f, X + 5.5f }, z0, z1, 4f, (x, zz) => k.y(zz) + lift, 8, slide);
                                z = z1; n++;
                            }
                            if (k.groundUnder > 0f)
                            {
                                var xs = new List<float>(); for (float x = -24f; x <= 24f; x += 3f) xs.Add(X + x);
                                Sheet("Ground", xs.ToArray(), -10f, 338f, 3f, (x, zz) => k.y(zz) - k.groundUnder - 0.03f * (float)rnd.NextDouble(), 0, slide);
                            }
                            var kk = k;
                            var p = Car(k.what, new Vector3(X + 1.4f, k.y(0f), 0f), 0f, mph * Mph, rival, bottom, q => kk.y(q.z));
                            jobs.Add(new Job { what = k.what + " floor " + F(bottom * Ft * 12f, "0") + " in", p = p, mph = mph, rival = rival, hold = 0.25f });
                        }
                yield return Drive(4.4f);
                Table($"  -- body floor {F(bottom * 100f, "0")} cm over the car's own zero", 8f);
                Clear(); yield return null; yield return null;
            }
        }

        /// <summary>A car whose box stands in something: how fast the solver throws it out.</summary>
        IEnumerator Inside()
        {
            foreach (float deep in new[] { 0.05f, 0.15f, 0.3f, 0.6f })
                foreach (string kind in new[] { "slab under its floor", "slab under its nose", "in another car", "mesh ground through its floor" })
                {
                    float X = laneX; laneX += 60f;
                    Sheet("Roads", new[] { X - 20f, X - 7f, X, X + 7f, X + 20f }, -40f, 40f, 4f, (x, z) => 0f, 8, slide);
                    var p = Car(kind, new Vector3(X, 0f, 0f), 0f, 0f, false, 0.22f, q => 0f);
                    if (kind == "in another car") { var q2 = Car("other", new Vector3(X + 1.72f - deep, 0f, 0.4f), 0f, 0f, true, 0.22f, q => 0f); }
                    else if (kind.StartsWith("mesh")) Sheet("Ground", new[] { X - 6f, X - 3f, X, X + 3f, X + 6f }, -6f, 6f, 3f, (x, z) => 0.2f + deep, 9, slide);
                    else
                    {
                        var b = new GameObject("Slab") { layer = 9 }; var bc = b.AddComponent<BoxCollider>(); made.Add(b);
                        bc.size = new Vector3(3f, 1f, kind.EndsWith("nose") ? 1f : 6f); b.transform.position = new Vector3(X, 0.2f + deep - 0.5f, kind.EndsWith("nose") ? 2f : 0f);
                    }
                    jobs.Add(new Job { what = kind + " " + F(deep * 100f, "0") + " cm", p = p, mph = 0f, hold = 0f });
                }
            yield return Drive(2.5f);
            Table("  -- standing cars", 3f);
            Clear(); yield return null;
        }
    }
}
