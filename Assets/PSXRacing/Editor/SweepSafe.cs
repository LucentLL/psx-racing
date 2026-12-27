using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// IS IT SAFE TO SWEEP THE RIVALS? (physics-1225, branch rivalsweep-1225) The same starts three times: as today (rivals and
    /// traffic ContinuousSpeculative), with the row RIVALS: NO GHOST BUMPS, with the traffic's row as well. The game's own cars
    /// (CarCard). Nobody may go through anything, nobody may stay stuck in anything, nobody who touches nothing may be pushed.
    /// Groups: walls, pairs, passing, curb, landing, late, cost (PSX_SWEEPSAFE_ONLY).
    /// </summary>
    public static class SweepSafe
    {
        public static void Run()
        { if (!string.IsNullOrEmpty(System.Environment.GetEnvironmentVariable("PSX_CURBFLIP_CARDS"))) CarCard.Head(System.Environment.GetEnvironmentVariable("PSX_CURBFLIP_CARDS"));   // (throws, and the editor ends, when a card is refused)
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            EditorSettings.enterPlayModeOptionsEnabled = true; EditorSettings.enterPlayModeOptions = EnterPlayModeOptions.DisableDomainReload;
            new GameObject("runner").AddComponent<SweepSafeRunner>(); EditorApplication.EnterPlaymode();
        }
    }

    public partial class SweepSafeRunner : MonoBehaviour
    {
        const float Mph = 0.44704f, Ft = 3.28084f; const int Ground = (1 << 0) | (1 << 8);
        static string F(float f, string s = "0.0") => f.ToString(s, CultureInfo.InvariantCulture);
        static string Env(string k) => System.Environment.GetEnvironmentVariable(k) ?? "";
        static float Med(IEnumerable<float> v) { var a = v.OrderBy(x => x).ToArray(); return a.Length == 0 ? float.NaN : a[a.Length / 2]; }

        public class Ear : MonoBehaviour
        {
            public Rigidbody rb; public CarController car; public CollisionResponder resp; public BoxCollider box; public float y0, peak, tilt, spin, far, hardFar, dv, v0, throttle = -1f; public int touched, foreign, ghosts; public string by = "", first = ""; public Vector3 firstAt, firstN; public System.Func<Ear, bool> through; public bool went; public System.Action<Ear> hands; public float t; Vector3 was; bool has;
            void OnCollisionEnter(Collision c) => Hear(c); void OnCollisionStay(Collision c) => Hear(c);
            void Hear(Collision c)
            {
                bool ground = c.rigidbody == null && c.gameObject.layer != 9; bool any = false;
                for (int i = 0; i < c.contactCount; i++)
                {
                    var k = c.GetContact(i); if (k.separation < 0.02f) any = true; float m = k.impulse.magnitude / rb.mass; if (m < 0.05f) continue;
                    if (k.separation > 0.02f) { ghosts++; far = Mathf.Max(far, k.separation); if (m > hardFar) { hardFar = m; by = $"{c.collider.name} gap {F(k.separation * 1000f, "0")} mm, n({F(k.normal.x, "0.00")},{F(k.normal.y, "0.00")},{F(k.normal.z, "0.00")}), {F(m)} m/s"; } }
                }
                if (!ground) { foreign++; if (any) touched++; if (first == "" && c.contactCount > 0) { int b = 0; for (int i = 1; i < c.contactCount; i++) if (c.GetContact(i).impulse.sqrMagnitude > c.GetContact(b).impulse.sqrMagnitude) b = i; var k = c.GetContact(b); if (k.impulse.magnitude > 0.05f * rb.mass) { firstAt = transform.InverseTransformPoint(k.point); firstN = k.normal; first = $"on the car {F(firstAt.x, "0.00")} right {F(firstAt.y, "0.00")} up {F(firstAt.z, "0.00")} ahead, n({F(k.normal.x, "0.00")},{F(k.normal.y, "0.00")},{F(k.normal.z, "0.00")}) push {F(k.impulse.magnitude / rb.mass)} m/s"; } } }
            }
            void FixedUpdate()
            {
                t += Time.fixedDeltaTime; if (has) dv = Mathf.Max(dv, (rb.linearVelocity - was).magnitude); was = rb.linearVelocity; has = true;
                peak = Mathf.Max(peak, rb.position.y - y0); tilt = Mathf.Max(tilt, Vector3.Angle(transform.up, Vector3.up)); if (!went && through != null && through(this)) went = true;
                if (throttle >= 0f) car.throttleInput = throttle; hands?.Invoke(this);
            }
        }
        /// <summary>Every step of a car, and what touched it.</summary>
        public class Tracer : MonoBehaviour
        {
            public Rigidbody rb; public BoxCollider box; public readonly List<string> lines = new List<string>(); public readonly List<Vector3> way = new List<Vector3>(); public int first = -1; string touch = "";
            void OnCollisionEnter(Collision c) => Hear(c); void OnCollisionStay(Collision c) => Hear(c);
            void Hear(Collision c) { if (c.gameObject.layer == 9 && first < 0) first = lines.Count; for (int i = 0; i < c.contactCount; i++) { var k = c.GetContact(i); touch += $" {c.collider.name} n({F(k.normal.x, "0.00")},{F(k.normal.y, "0.00")},{F(k.normal.z, "0.00")}) at z {F(k.point.z, "0.00")} y {F(k.point.y, "0.00")} gap {F(k.separation * 100f)} cm push {F(k.impulse.magnitude / rb.mass)};"; } }
            /// <summary>The step after the first touch that changed his way the most: in a scrape the bad one is seldom the first.</summary>
            public int Worst() { int at = Mathf.Max(1, first); for (int i = at; i < way.Count; i++) if ((way[i] - way[i - 1]).sqrMagnitude > (way[at] - way[at - 1]).sqrMagnitude) at = i; return at; }
            void FixedUpdate() { if (lines.Count > 400) return; Vector3 p = rb.position, v = rb.linearVelocity; way.Add(v); Vector3 e = transform.eulerAngles; float nose = -99f; for (int i = 0; i < 4; i++) nose = Mathf.Max(nose, transform.TransformPoint(box.center + Vector3.Scale(box.size * 0.5f, new Vector3((i & 1) == 0 ? -1f : 1f, -1f, (i & 2) == 0 ? -1f : 1f))).z); lines.Add($"middle z {F(p.z, "0.00")} y {F(p.y, "0.00")}, foremost corner z {F(nose, "0.00")}, speed toward {F(v.z)} up {F(v.y)} along {F(v.x)}, roll {F(Mathf.DeltaAngle(0f, e.z), "0")} pitch {F(Mathf.DeltaAngle(0f, e.x), "0")} yaw {F(e.y, "0")} | just touched:{touch}{typeof(CarController).GetField("Told", Any)?.GetValue(rb.GetComponent<CarController>())}"); touch = ""; }
        }
        /// <summary>A traffic car as TrafficSystem.Build makes it: a box on a body that is told its speed every step until it is hit.</summary>
        public class Mover : MonoBehaviour { public Rigidbody rb; public BoxCollider box; public Vector3 v; public bool hit; public float dv; bool down; void OnCollisionEnter(Collision c) { if (c.impulse.sqrMagnitude > 1f) hit = true; } void FixedUpdate() { if (!down && hit && (rb.linearVelocity - v).magnitude > 1.5f) { down = true; Wreck(rb, box); } if (!hit) rb.linearVelocity = v; else dv = Mathf.Max(dv, (rb.linearVelocity - v).magnitude); } }

        /// <summary>What both traffic systems do in the step after a knock of more than 1.5 m/s: the car gets its weight back and its box goes down to
        /// 1 cm above the road. (Without it a car that was hit stayed weightless here and turned over from the smallest push: all counts of hit cars that
        /// were at a light from before 12-26 18:00 are too high.)</summary>
        static void Wreck(Rigidbody rb, BoxCollider box) { rb.useGravity = true; float top = box.center.y + box.size.y * 0.5f; box.center = new Vector3(box.center.x, (top + 0.01f) * 0.5f, box.center.z); box.size = new Vector3(box.size.x, top - 0.01f, box.size.z); }

        readonly StringBuilder log = new StringBuilder(); string outFile; readonly List<GameObject> made = new List<GameObject>(); (string name, List<string> card)[] cards; System.Random rnd = new System.Random(1); float R(float a, float b) => a + (float)rnd.NextDouble() * (b - a);
        PhysicsMaterial wall, road; string[] armsNow = { }; static bool Braking => Env("PSX_SWEEPSAFE_BRAKE") == "1";
        void Say(string s) { bool first = log.Length == 0; log.AppendLine(s); if (first) File.WriteAllText(outFile, s + "\n"); else File.AppendAllText(outFile, s + "\n"); }
        static void Rows((string tag, bool rivals, bool traffic) arm) { Rows(arm.rivals, arm.traffic); bool push = arm.tag.StartsWith("push"), cata = arm.tag == "cata"; Deep(arm.tag == "deep"); if (cata) Switch("NoCatapultOn", true); if (AllThree) Switch("NoCatapultOn", cata); if (Env("PSX_SWEEPSAFE_LOW") != "") Switch("LowPushOn", cata); if (cata) Switch("NoLaunchOn", true); if (arm.tag == "launch" || arm.tag == "deep" || push) Switch("NoLaunchOn", true); Depen = push ? float.Parse(arm.tag.Substring(4), CultureInfo.InvariantCulture) : 0f; }
        static void Rows(bool rivals, bool traffic)
        {
            void Set(string f, bool v) { var x = typeof(CarController).GetField(f); if (x == null) throw new System.InvalidOperationException("these scripts have no " + f); x.SetValue(null, v); }
            Set("RivalSweepOn", rivals); Set("TrafficSweepOn", traffic); if (typeof(CarController).GetField("NoLaunchOn") != null) Set("NoLaunchOn", false); if (typeof(CarController).GetField("NoCatapultOn") != null) Set("NoCatapultOn", false);
        }

        /// <summary>PSX_FORCE_SWITCH=Depen3: row OFF = as the game is, row ON = the physics may push a car out of a solid at 3 m/s at most (the engine's own limit is 10). 12-25, the open barrier noses at I-77.</summary>
        internal static float Depen;
        Ear Car(Vector3 at, Quaternion rot, Vector3 vel, bool rival, int no)
        {
            var (cn, card) = cards[no % cards.Length]; if (!rival) card = card.Where(x => !x.StartsWith("count.AIDriver")).ToList();
            var go = CarCard.Build(cn, card, at, rot, null); string twice = CarCard.Doubled(go); if (twice != null) throw new System.InvalidOperationException("not the game's car: " + twice);
            var e = go.AddComponent<Ear>(); e.rb = go.GetComponent<Rigidbody>(); e.car = go.GetComponent<CarController>(); e.resp = go.GetComponent<CollisionResponder>(); e.box = go.GetComponent<BoxCollider>(); e.y0 = 0f; e.v0 = vel.magnitude;
            e.throttle = Braking ? 0f : 0.3f + 0.7f * (no * 37 % 100) / 100f; if (Braking) e.car.brakeInput = 1f;   // (a driver's foot: 0.3 to 1, or hard on the brake)
            e.car.SetRolling(vel.magnitude); e.rb.linearVelocity = vel; if (Depen > 0f) e.rb.maxDepenetrationVelocity = Depen; made.Add(go); return e;
        }
        Mover Traffic(Vector3 at, float yaw, float mps)
        {
            var go = new GameObject("Traffic") { layer = 2 }; go.transform.SetPositionAndRotation(at, Quaternion.Euler(0f, yaw, 0f)); var box = go.AddComponent<BoxCollider>(); box.center = new Vector3(0f, 0.95f, 0f); box.size = new Vector3(1.8f, 1.1f, 4.6f);
            var rb = go.AddComponent<Rigidbody>(); rb.mass = 1400f; rb.useGravity = false; rb.interpolation = RigidbodyInterpolation.Interpolate; rb.collisionDetectionMode = (CollisionDetectionMode)(typeof(CarController).GetProperty("TrafficSweep")?.GetValue(null) ?? CollisionDetectionMode.ContinuousSpeculative);
            var m = go.AddComponent<Mover>(); m.rb = rb; m.box = box; m.v = go.transform.forward * mps; rb.linearVelocity = m.v; Weigh(go); made.Add(go); return m;
        }
        GameObject Sheet(string name, float[] xs, System.Func<float, float, float> h, float z0, float z1, float step, int layer)
        {
            var v = new List<Vector3>(); var t = new List<int>(); int nz = Mathf.RoundToInt((z1 - z0) / step), nx = xs.Length; for (int j = 0; j <= nz; j++) for (int i = 0; i < nx; i++) { float z = z0 + j * step; v.Add(new Vector3(xs[i], h(xs[i], z), z)); }
            for (int j = 0; j < nz; j++) for (int i = 0; i + 1 < nx; i++) { int a = j * nx + i, b = a + 1, c = a + nx, d = c + 1; t.Add(a); t.Add(c); t.Add(b); t.Add(b); t.Add(c); t.Add(d); }
            return Hull(name, v, t, layer);
        }
        GameObject Hull(string name, List<Vector3> v, List<int> t, int layer) { var m = new Mesh { indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 }; m.SetVertices(v); m.SetTriangles(t, 0); var g = new GameObject(name) { layer = layer }; var mc = g.AddComponent<MeshCollider>(); mc.sharedMesh = m; mc.sharedMaterial = layer == 9 ? wall : null; made.Add(g); return g; }
        /// <summary>A closed profile drawn along x at z = Z (the car comes from -z): the shape of a city barrier or a rail.</summary>
        GameObject Prism(string name, Vector2[] o, float Z, float half)
        {
            var v = new List<Vector3>(); var t = new List<int>(); int n = o.Length; int pieces = Mathf.RoundToInt(half / 5f);
            for (int i = 0; i < n; i++) for (int k = 0; k < pieces; k++) { float s0 = Mathf.Lerp(-half, half, k / (float)pieces), s1 = Mathf.Lerp(-half, half, (k + 1) / (float)pieces); int j = (i + 1) % n, b = v.Count; Vector3 P(int q, float s) => new Vector3(s, o[q].y, Z + o[q].x); v.Add(P(i, s0)); v.Add(P(j, s0)); v.Add(P(j, s1)); v.Add(P(i, s1)); t.AddRange(new[] { b, b + 2, b + 1, b, b + 3, b + 2 }); }
            // every face must look outward: a mesh is solid from its front only. Seen from the car, from above and from under it
            // (the first run of 12-25 had them all turned in, and a ray from the car found the far side: its rows are void)
            var g = Hull(name, v, t, 9); Physics.SyncTransforms(); float ym = o.Min(p => p.y), yM = o.Max(p => p.y), zm = o.Min(p => p.x), zM = o.Max(p => p.x), mid = (o.Where(p => p.y > yM - 0.02f).Min(p => p.x) + o.Where(p => p.y > yM - 0.02f).Max(p => p.x)) * 0.5f;
            bool A(Vector3 from, Vector3 dir, float near) => Physics.Raycast(from, dir, out var h, 30f, 1 << 9) && Mathf.Abs(h.distance - near) < 0.24f && Vector3.Dot(h.normal, dir) < (name == "Kerb" ? -0.4f : -0.5f);
            if (!A(new Vector3(3f, yM - 0.05f, Z - 10f), Vector3.forward, 10f + zm) || !A(new Vector3(3f, yM - 0.05f, Z + 10f), Vector3.back, 10f - zM) && name == "Rail" || !A(new Vector3(3f, 10f, Z + mid), Vector3.down, 10f - yM) || ym > 0.1f && !A(new Vector3(3f, -10f, Z + mid), Vector3.up, 10f + ym)) throw new System.InvalidOperationException("a face of " + name + " looks inward");
            return g;
        }
        GameObject Block(string name, Vector3 at, Vector3 size, float yaw = 0f) { var g = new GameObject(name) { layer = 9 }; g.transform.SetPositionAndRotation(at, Quaternion.Euler(0f, yaw, 0f)); var b = g.AddComponent<BoxCollider>(); b.size = size; b.sharedMaterial = wall; made.Add(g); return g; }
        IEnumerator Clear() { foreach (var g in made) if (g != null) Destroy(g); made.Clear(); yield return null; yield return null; }
        IEnumerator Steps(float s) { Physics.SyncTransforms(); for (int i = 0; i < Mathf.RoundToInt(s * 60f); i++) yield return new WaitForFixedUpdate(); }

        static readonly Vector2[] Jersey = { new Vector2(-0.25f, 0f), new Vector2(0.25f, 0f), new Vector2(0.25f, 0.075f), new Vector2(0.12f, 0.33f), new Vector2(0.075f, 0.81f), new Vector2(-0.075f, 0.81f), new Vector2(-0.12f, 0.33f), new Vector2(-0.25f, 0.075f) };
        static readonly Vector2[] WBeam = { new Vector2(0.025f, 0.48f), new Vector2(0.08f, 0.48f), new Vector2(0.08f, 0.79f), new Vector2(0.025f, 0.79f) };

        IEnumerator Start()
        {
            Application.runInBackground = true; QualitySettings.vSyncCount = 0; Time.fixedDeltaTime = 1f / 60f; Time.captureDeltaTime = 1f / 60f; AudioListener.volume = 0f; outFile = Env("PSX_SWEEPSAFE_OUT");
            wall = new PhysicsMaterial("wall") { dynamicFriction = 0.06f, staticFriction = 0.06f, bounciness = 0.05f, frictionCombine = PhysicsMaterialCombine.Minimum, bounceCombine = PhysicsMaterialCombine.Minimum };
            cards = Directory.GetFiles(Env("PSX_CURBFLIP_CARDS"), "game_*.txt").OrderBy(f => f).Select(f => (Path.GetFileNameWithoutExtension(f).Substring(5), CarCard.Load(f).Where(s => !s.StartsWith("count.AIDriver")).Prepend("count.AIDriver=1").ToList())).ToArray();
            Say("IS IT SAFE TO SWEEP THE RIVALS? scripts: " + Env("PSX_SWEEPSAFE_WHAT")); Say(CarCard.Head(Env("PSX_CURBFLIP_CARDS"))); string only = Env("PSX_SWEEPSAFE_ONLY"); bool Want(string g) => only == "" || only.Split(',').Contains(g);
            var arms = new (string tag, bool rivals, bool traffic)[] { ("today", false, false), ("rivals", true, false), ("both", true, true) }; string which = Env("PSX_SWEEPSAFE_ARMS"); if (which != "") arms = arms.Append(("launch", true, true)).Append(("cata", true, true)).Append(("deep", true, true)).Append(("push3", true, true)).Append(("push2", true, true)).Append(("push1", true, true)).Where(a => which.Split(',').Contains(a.Item1)).ToArray(); armsNow = arms.Select(a => a.Item1).ToArray();
            if (Want("onto") && only != "") yield return Onto(); if (Want("cata") && only != "") yield return Cata(); if (Want("carry") && only != "") yield return Carry(); if (Want("force")) yield return Force(); if (Want("travel")) yield return Travel(); if (Want("slow")) yield return Slow(); if (Want("slide")) yield return Slide(); if (Want("same")) yield return Same(); if (Want("shapes")) yield return Shapes(); if (Want("rail")) yield return Rail(); if (Want("walls")) yield return Walls(arms); if (Want("curb")) yield return Curb(arms); if (Want("landing")) yield return Landing(arms); if (Want("late")) yield return Late(arms); if (Want("cost")) yield return Cost(arms); if (Want("railcost")) yield return RailCost(arms); if (Want("corner")) yield return Corner(arms); if (Want("pairs")) yield return Pairs(arms); if (Want("passing")) yield return Passing(arms);
            Say($"in the whole run: pushes turned to a face {(int)(typeof(GhostContactFilter).GetField("OwnSideCount", Any)?.GetValue(null) ?? 0)}, steps stood down between two barriers {(int)(typeof(GhostContactFilter).GetField("SlotCount", Any)?.GetValue(null) ?? 0)}");
            Say("done"); EditorApplication.Exit(0);
        }

        /// <summary>How deep a car's box sits in a wall when all is over, m.</summary>
        static float Deep(Ear e, IEnumerable<Collider> solids) { float d = 0f; foreach (var s in solids) if (s != null && Physics.ComputePenetration(e.box, e.transform.position, e.transform.rotation, s, s.transform.position, s.transform.rotation, out _, out float p)) d = Mathf.Max(d, p); return d; }

        /// <summary>Braking rows that are worse with the row on and stand by the coordinator's word, each with its reason and what cures it.</summary>
        static readonly Dictionary<(string, float, float), string> Accepted = new Dictionary<(string, float, float), string>
        {
            { ("guardrail", 100f, 45f), "12-26, 1 of 32 on its roof, 5.1 ft (OFF 0, 1.9 ft): the push sits on the beam's upper edge, the row PUSHED AT BUMPER HEIGHT is to cure it" },
        };

        /// <summary>What the row did so far: pushes made level, pushes on his floor, turned to a face, crashes moved to the first touch, steps stood down.</summary>
        static int[] Did() => new[] { (typeof(GhostContactFilter), "SlantCount"), (typeof(GhostContactFilter), "FloorCount"), (typeof(GhostContactFilter), "OwnSideCount"), (typeof(CarController), "MeetCount"), (typeof(GhostContactFilter), "SlotCount") }.Select(x => (int)(x.Item1.GetField(x.Item2, Any)?.GetValue(null) ?? 0)).ToArray();

        IEnumerator Walls((string tag, bool rivals, bool traffic)[] arms)
        {
            Physics.IgnoreLayerCollision(2, 2, true); Say("WALLS: 100 cars a row (4 of the game's cars, 25 places in the step); a rival; through = its middle is past the wall and not over it");
            foreach (string what in Env("PSX_SWEEPSAFE_WALLS") != "" ? Env("PSX_SWEEPSAFE_WALLS").Split(',') : new[] { "concrete barrier", "single sheet wall", "guardrail", "bridge parapet", "rock face", "trunk", "parked car" })
                foreach (float mph in Env("PSX_SWEEPSAFE_MPH") != "" ? Env("PSX_SWEEPSAFE_MPH").Split(',').Select(q => float.Parse(q, CultureInfo.InvariantCulture)).ToArray() : new[] { 100f, 150f })
                    foreach (float deg in what == "trunk" || what == "parked car" ? new[] { 90f } : Env("PSX_SWEEPSAFE_DEG") != "" ? Env("PSX_SWEEPSAFE_DEG").Split(',').Select(q => float.Parse(q, CultureInfo.InvariantCulture)).ToArray() : new[] { 90f, 30f })
                        foreach (var arm in arms.Where(a => a.tag != "both"))
                        {
                            Rows(arm); rnd = new System.Random(7); const float Z = 0f; bool lane = what == "trunk" || what == "parked car"; float w = lane ? 60f : 700f;
                            Sheet("Roads", Enumerable.Range(0, 29).Select(i => -w * 1.05f + i * w * 2.1f / 28f).ToArray(), (x, z) => 0f, -160f, what == "bridge parapet" ? 0.4f : what.StartsWith("curb with wall") ? -float.Parse(what.Split(' ')[3], CultureInfo.InvariantCulture) : 160f, what == "bridge parapet" ? 6.17f : what.StartsWith("curb with wall") ? 4f : 8f, 8);
                            float top = 3f, back = 0.6f; var solids = new List<Collider>();
                            if (what == "concrete barrier") { solids.Add(Prism("Barrier", Jersey, Z, w).GetComponent<Collider>()); top = 0.75f; }
                            if (what == "guardrail end" || what == "barrier end") { bool beam = what[0] == 'g'; var g = Prism(beam ? "Rail" : "Barrier", beam ? WBeam : Jersey, Z, w * 0.5f); g.transform.position += Vector3.right * (w * 0.5f + 4f); solids.Add(g.GetComponent<Collider>()); top = 0.72f;
                                // the end is closed, as the city builds it since PC144: a face toward the road's traffic
                                var o = beam ? WBeam : Jersey; var m = o.Aggregate(Vector2.zero, (x, y) => x + y) / o.Length; var cv = o.Append(m).Select(p => new Vector3(4f, p.y, Z + p.x)).ToList(); var ct = new List<int>();
                                for (int i = 0; i < o.Length; i++) { int j = (i + 1) % o.Length; bool back2 = Vector3.Cross(cv[j] - cv[i], cv[o.Length] - cv[i]).x > 0f; ct.AddRange(back2 ? new[] { i, o.Length, j } : new[] { i, j, o.Length }); }
                                solids.Add(Hull(beam ? "Rail" : "Barrier", cv, ct, 9).GetComponent<Collider>()); Physics.SyncTransforms(); if (!Physics.Raycast(new Vector3(-6f, m.y, Z + m.x), Vector3.right, out var ch, 20f, 1 << 9) || Mathf.Abs(ch.distance - 10f) > 0.05f) Say("    *** the end is open"); }
                            if (what == "noise wall") { solids.Add(Prism("NoiseWalls", new[] { new Vector2(0f, -0.3f), new Vector2(0.3f, -0.3f), new Vector2(0.3f, 4.5f), new Vector2(0f, 4.5f) }, Z, w).GetComponent<Collider>()); top = 4.4f; }
                            if (what == "building front") { solids.Add(Prism("Buildings", new[] { new Vector2(0f, -0.5f), new Vector2(12f, -0.5f), new Vector2(12f, 9f), new Vector2(0f, 9f) }, Z, w).GetComponent<Collider>()); top = 8.9f; }
                            if (what == "row of parked cars") { for (int k = -40; k < 40; k++) solids.Add(Block("Parked", new Vector3(k * 5.6f, 0.8f, Z + 0.9f), new Vector3(4.6f, 1.25f, 1.8f)).GetComponent<Collider>()); top = 1.3f; back = 1.8f; }
                            if (what == "posts and wires") { for (int k = 0; k < 40; k++) solids.Add(Block("Post", new Vector3(k * 2f - 40f, 0.6f, Z), new Vector3(0.1f, 1.2f, 0.1f)).GetComponent<Collider>()); top = 1.1f; }
                            if (what == "guardrail") { solids.Add(Prism("Rail", WBeam, Z, w).GetComponent<Collider>()); top = 0.72f; }
                            if (what.StartsWith("stage rail")) { float th = what.EndsWith("end") ? 0.3f : 1.2f; solids.Add(Prism("StageRail", new[] { new Vector2(0f, -0.3f), new Vector2(th, -0.3f), new Vector2(th, 1.7f), new Vector2(0f, 1.7f) }, Z, w).GetComponent<Collider>()); top = 1.6f; }
                            if (what == "bridge parapet") { solids.Add(Block("Parapet", new Vector3(0f, 0.45f, Z + 0.15f), new Vector3(w * 2f, 0.9f, 0.3f)).GetComponent<Collider>()); top = 0.85f; }
                            if (what == "single sheet wall") { var v = new List<Vector3>(); var t = new List<int>(); for (float x = -w; x < w - 1f; x += 10f) { int b = v.Count; v.Add(new Vector3(x, -0.5f, Z)); v.Add(new Vector3(x + 10f, -0.5f, Z)); v.Add(new Vector3(x + 10f, 3.5f, Z)); v.Add(new Vector3(x, 3.5f, Z)); t.AddRange(new[] { b, b + 3, b + 1, b + 1, b + 3, b + 2 }); } solids.Add(Hull("Wall", v, t, 9).GetComponent<Collider>()); }
                            float gap = 0f; if (what.StartsWith("curb with wall"))
                            {
                                gap = float.Parse(what.Split(' ')[3], CultureInfo.InvariantCulture); solids.Add(Block("Wall", new Vector3(0f, 1.5f, Z + 0.15f), new Vector3(w * 2f, 3f, 0.3f)).GetComponent<Collider>()); var o = new[] { new Vector2(Z - gap, 0f), new Vector2(Z - gap + 0.22f, 0.11f), new Vector2(Z - gap + 0.4f, 0.15f), new Vector2(Z + 9f, 0.15f) };
                                var v = new List<Vector3>(); var t = new List<int>(); for (float x = -w; x < w - 1f; x += 10f) for (int j = 0; j < 3; j++) { int b = v.Count; v.Add(new Vector3(x, o[j].y, o[j].x)); v.Add(new Vector3(x, o[j + 1].y, o[j + 1].x)); v.Add(new Vector3(x + 10f, o[j + 1].y, o[j + 1].x)); v.Add(new Vector3(x + 10f, o[j].y, o[j].x)); t.AddRange(new[] { b, b + 1, b + 2, b, b + 2, b + 3 }); } Hull("Ground", v, t, 0);
                            }
                            if (what == "rock face") { var r2 = new System.Random(3); int n = Mathf.RoundToInt(w * 2f / 2.5f); var v = new List<Vector3>(); var t = new List<int>(); for (int j = 0; j < 4; j++) for (int i = 0; i <= n; i++) v.Add(new Vector3(-w + i * 2.5f, new[] { -0.6f, 1.1f, 2.6f, 6f }[j], Z + j * 0.55f + (float)r2.NextDouble() * 0.7f)); for (int j = 0; j < 3; j++) for (int i = 0; i < n; i++) { int a = j * (n + 1) + i, b = a + 1, c = a + n + 1, d = c + 1; t.AddRange(new[] { a, c, b, b, c, d }); } solids.Add(Hull("Rock", v, t, 9).GetComponent<Collider>()); top = 5f; back = 3.2f; }
                            if (what == "trunk") for (int k = 0; k < 5; k++) { var g = new GameObject("Trunk") { layer = 9 }; var c = g.AddComponent<CapsuleCollider>(); c.radius = 0.22f; c.height = 7f; g.transform.position = new Vector3(k * 20f - 40f, 3f, Z); c.sharedMaterial = wall; made.Add(g); solids.Add(c); }
                            if (what == "parked car") for (int k = 0; k < 5; k++) solids.Add(Block("Parked", new Vector3(k * 20f - 40f, 0.8f, Z), new Vector3(1.8f, 1.25f, 4.6f)).GetComponent<Collider>());
                            // (the last word on which way a face looks: a ray from the car's side must meet it)
                            Physics.SyncTransforms(); if (!lane && what != "posts and wires" && !Physics.Raycast(new Vector3(5f, 0.6f, -10f), Vector3.forward, 20f, 1 << 9)) { foreach (var s in solids) if (s is MeshCollider mc) { var m = mc.sharedMesh; m.triangles = Enumerable.Range(0, m.triangles.Length / 3).SelectMany(i => new[] { m.triangles[i * 3], m.triangles[i * 3 + 2], m.triangles[i * 3 + 1] }).ToArray(); mc.sharedMesh = null; mc.sharedMesh = m; } Physics.SyncTransforms(); if (!Physics.Raycast(new Vector3(5f, 0.6f, -10f), Vector3.forward, 20f, 1 << 9)) Say("    *** no face toward the car: " + what); }
                            var l = new List<Ear>(); float vv = mph * Mph;
                            int N = Env("PSX_SWEEPSAFE_THIN") == "2" || Env("PSX_SWEEPSAFE_THIN") == "1" && !(mph >= 100f && deg >= 11f && deg <= 30f) ? 32 : 100;   // (main, 12-26: the full number where it failed before)
                            for (int k = 0; k < N; k++)
                            {
                                var rot = Quaternion.Euler(0f, 90f - deg, 0f); Vector3 dir = rot * Vector3.forward; float off = lane ? (k % 5) * 20f - 40f + ((k / 5) % 5 - 2) * 0.35f : 0f, run = vv * 0.35f + 3f + (k / 4) / (N / 4f) * vv / 60f;
                                var e = Car(new Vector3(off, 0.02f, Z) - dir * run + (lane ? Vector3.zero : Vector3.right * (what == "guardrail end" || what == "barrier end" ? (k % 20) * 0.3f : (k % 20) * 3f - 30f)), rot, dir * vv, true, k); l.Add(e); if (Env("PSX_SWEEPSAFE_TRACE") != "") { var tr = e.gameObject.AddComponent<Tracer>(); tr.rb = e.rb; tr.box = e.box; }
                                if (what == "trunk") e.through = q => { foreach (var s in solids) { if (Mathf.Abs(s.transform.position.x - q.rb.position.x) > 1f) continue; var p = q.transform.InverseTransformPoint(new Vector3(s.transform.position.x, q.rb.worldCenterOfMass.y, Z)); if (Mathf.Abs(p.x) < 0.5f && Mathf.Abs(p.z) < 1.5f) return true; } return false; };
                                else if (what == "parked car") e.through = q => solids.Any(s => Mathf.Abs(q.rb.position.x - s.transform.position.x) < 0.85f && Mathf.Abs(q.rb.position.z - Z) < 1.6f && q.box.bounds.min.y < 1.1f);
                                else e.through = q => q.rb.position.z > Z + back && q.box.bounds.min.y < top && q.rb.position.y > -1.5f && q.rb.position.z < Z + back + 3f;
                            }
                            int own0 = (int)(typeof(GhostContactFilter).GetField("OwnSideCount", Any)?.GetValue(null) ?? 0), slot0 = (int)(typeof(GhostContactFilter).GetField("SlotCount", Any)?.GetValue(null) ?? 0); yield return Steps(2.6f);
                            if (int.TryParse(Env("PSX_SWEEPSAFE_TRACE"), out int tn)) foreach (var e in l.Where(e => e.went || e.tilt > 90f || !lane && e.rb.position.z > Z + back || deg < 60f && (e.resp.WorstHit >= 17f || e.peak * Ft > 2f)).OrderByDescending(e => e.peak).Take(tn)) { var tr = e.GetComponent<Tracer>(); Say($"    {arm.tag} {(e.went ? "THROUGH" : e.tilt > 90f ? "rolled" : e.rb.position.z > Z + back ? "over" : "worst hit " + F(e.resp.WorstHit))} {F(e.peak * Ft)} ft {e.name}:"); if (deg < 60f) { int bad = Env("PSX_SWEEPSAFE_FIRST") == "1" ? tr.first : tr.Worst(); foreach (var s in tr.lines.Select((q, i) => i + (i == bad ? " <<" : "") + ": " + q).Skip(Mathf.Max(0, bad - 6)).Take(12)) Say("      " + s); continue; } foreach (var s in tr.lines.Skip(Mathf.Max(0, tr.first - 2)).Take(16)) Say("      " + s); }
                            var deep = l.Select(e => Deep(e, solids)).ToList(); int over = lane ? 0 : l.Count(e => !e.went && e.rb.position.z > Z + back);
                            Say($"  {what,-18} {mph,3:0} mph {deg,2:0} deg  {arm.tag,-6}  THROUGH {l.Count(e => e.went),3}  over it {over,3}  never touched {l.Count(e => e.touched == 0),3}  stuck deeper than 6 in {deep.Count(d => d > 0.15f),2} (deepest {F(deep.Max() * 100f, "0")} cm)  retired {l.Count(e => e.resp.WorstHit >= 17f),3}  on its roof {l.Count(e => e.tilt > 90f),3}  highest {F(l.Max(e => e.peak) * Ft)} ft  speed after {F(Med(l.Select(e => e.rb.linearVelocity.magnitude)) / Mph, "0")} mph  own side {(int)(typeof(GhostContactFilter).GetField("OwnSideCount", Any)?.GetValue(null) ?? 0) - own0}  stand-down {(int)(typeof(GhostContactFilter).GetField("SlotCount", Any)?.GetValue(null) ?? 0) - slot0}" + (arm.tag == "cata" && Env("PSX_SWEEPSAFE_BRAKE") != "" && Accepted.TryGetValue((what, mph, deg), out string why) ? "  ACCEPTED: " + why : ""));
                            yield return Clear();
                        }
            Physics.IgnoreLayerCollision(2, 2, false);
        }

        /// <summary>The rail closely: a rival as today, a rival swept, and the player's car as it has always been.</summary>
        /// <summary>WHERE A CAR CAN BE CAUGHT: a corner of two walls, and two barriers that run together. How high, on its roof, how long it stands in a solid (body less 8 cm), and does it come out again in reverse.</summary>
        IEnumerator Corner((string tag, bool rivals, bool traffic)[] arms)
        {
            Physics.IgnoreLayerCollision(2, 2, true); Say("CORNER AND WEDGE: 100 cars a row (4 of the game's cars); 3 s on the throttle, then 3 s in reverse; in a solid = the body, 8 cm smaller all round, meets one"); var hits = new Collider[4];
            foreach (string what in Env("PSX_SWEEPSAFE_CORNERS") == "" ? new[] { "corner of two walls", "corner of two barriers", "wedge of two barriers" } : Env("PSX_SWEEPSAFE_CORNERS").Split(',')) foreach (float mph in Env("PSX_SWEEPSAFE_MPH") != "" ? Env("PSX_SWEEPSAFE_MPH").Split(',').Select(q => float.Parse(q, CultureInfo.InvariantCulture)).ToArray() : new[] { 20f, 50f, 90f })
                    foreach (var arm in arms.Where(a => a.tag != "both"))
                    {
                        foreach (int seed in Env("PSX_SWEEPSAFE_SEEDS") != "" ? Env("PSX_SWEEPSAFE_SEEDS").Split(',').Select(int.Parse).ToArray() : new[] { 11 }) {
                        var did0 = Did(); Rows(arm); rnd = new System.Random(seed); Sheet("Roads", Enumerable.Range(0, 41).Select(i => -160f + i * 8f).ToArray(), (x, z) => 0f, -160f, 160f, 8f, 8); var solids = new List<Collider>(); bool wedge = what.StartsWith("wedge"); float lean = wedge && float.TryParse(what.Split(' ').Last(), NumberStyles.Float, CultureInfo.InvariantCulture, out float full) ? full * 0.5f : 6f;
                        GameObject Side(float yaw, Vector3 at) { foreach (var q in solids) q.gameObject.SetActive(false); /* (Prism looks at its own faces with rays) */ var g = what.EndsWith("walls") ? Block("Wall", new Vector3(0f, 1.5f, 0.15f), new Vector3(80f, 3f, 0.3f)) : Prism("Barrier", Jersey, 0f, 40f); g.transform.SetPositionAndRotation(at + Quaternion.Euler(0f, yaw, 0f) * g.transform.position, Quaternion.Euler(0f, yaw, 0f) * g.transform.rotation); solids.Add(g.GetComponent<Collider>()); return g; }
                        if (wedge) { float o = 0.9f + Mathf.Tan(lean * Mathf.Deg2Rad) * 20f; Side(lean - 90f, new Vector3(-o, 0f, -20f)); Side(90f - lean, new Vector3(o, 0f, -20f)); } else { Side(45f, Vector3.zero); Side(-45f, Vector3.zero); }
                        foreach (var q in solids) q.gameObject.SetActive(true); Physics.SyncTransforms(); var l = new List<Ear>(); float v = mph * Mph; for (int k = 0; k < 100; k++) { float yaw = wedge ? R(-6f, 6f) : R(-30f, 30f); var rot = Quaternion.Euler(0f, yaw, 0f); l.Add(Car(new Vector3(wedge ? R(-0.8f, 0.8f) : 0f, 0.02f, wedge ? -34f : -4f) - rot * Vector3.forward * (v * 0.4f + R(0f, 1.5f)), rot, rot * Vector3.forward * v, k % 2 == 0, k)); if (Env("PSX_SWEEPSAFE_TRACE") != "") { var tr = l[k].gameObject.AddComponent<Tracer>(); tr.rb = l[k].rb; tr.box = l[k].box; } }
                        var stay = new int[100]; var most = new int[100]; var at3 = new Vector3[100]; int end = 0; var mouth = Env("PSX_SWEEPSAFE_MOUTH") != "" ? new string[100] : null; float mouthZ = mouth == null ? 0f : float.Parse(Env("PSX_SWEEPSAFE_MOUTH"), CultureInfo.InvariantCulture);
                        string acted = ""; var did1 = Did();
                        for (int s = 0; s < 360; s++)
                        {
                            yield return new WaitForFixedUpdate(); if (Env("PSX_SWEEPSAFE_WHEN") != "" && s % 20 == 19) { var d = Did(); acted += " " + string.Join("/", d.Zip(did1, (x, y) => x - y).Take(4)); did1 = d; } if (s == 180) for (int k = 0; k < 100; k++) at3[k] = l[k].rb.position; if (s >= 180) foreach (var e in l) { e.throttle = 0f; e.car.throttleInput = 0f; e.car.brakeInput = 1f; }
                            if (mouth != null) for (int k = 0; k < 100; k++) if (mouth[k] == null && l[k].rb.position.z > mouthZ) { var b0 = l[k].rb; Vector3 a0 = b0.rotation.eulerAngles, v0 = b0.linearVelocity, w0 = b0.angularVelocity; float S(float x) => x > 180f ? x - 360f : x; mouth[k] = string.Join(",", new[] { s, v0.z / Mph, v0.x / Mph, v0.y, b0.position.x, b0.position.y, S(a0.x), S(a0.y), S(a0.z), w0.x, w0.y, w0.z }.Select(x => ((float)x).ToString("0.###", CultureInfo.InvariantCulture))); }
                            for (int k = 0; k < 100; k++) { var b = l[k].box; bool on = Physics.OverlapBoxNonAlloc(b.transform.TransformPoint(b.center), b.size * 0.5f - Vector3.one * 0.08f, hits, b.transform.rotation, 1 << 9, QueryTriggerInteraction.Ignore) > 0; stay[k] = on ? stay[k] + 1 : 0; most[k] = Mathf.Max(most[k], stay[k]); }
                        }
                        if (int.TryParse(Env("PSX_SWEEPSAFE_TRACE"), out int tn)) foreach (var e in l.Where(e => e.tilt > 90f).OrderByDescending(e => e.peak).Take(tn)) { var tr = e.GetComponent<Tracer>(); int bad = tr.Worst(); Say($"    {arm.tag} rolled {F(e.peak * Ft)} ft {e.name} (car {l.IndexOf(e)}), from step {bad - 3}:"); foreach (var q in tr.lines.Skip(Mathf.Max(0, bad - 3)).Take(16)) Say("      " + q); }
                        if (mouth != null) File.AppendAllLines(outFile + ".mouth.csv", Enumerable.Range(0, 100).Select(k => $"{arm.tag},{seed},{k},{(l[k].tilt > 90f ? 1 : 0)},{(l[k].peak * Ft).ToString("0.00", CultureInfo.InvariantCulture)},{mouth[k]}"));
                        end = stay.Count(x => x > 0); var out2 = Enumerable.Range(0, 100).Select(k => (l[k].rb.position - at3[k]).magnitude).ToList();
                        Say($"  {what,-23} {mph,3:0} mph  {arm.tag,-6}  in a solid {most.Count(x => x > 0),3}, longest {F(most.Max() / 60f)} s, at the end {end,3}  |  over 3 ft {l.Count(e => e.peak * Ft > 3f),3}, highest {F(l.Max(e => e.peak) * Ft)} ft, on its roof {l.Count(e => e.tilt > 90f),3}  |  in reverse {F(Med(out2) * Ft, "0")} ft in the middle, under 3 ft {out2.Count(x => x * Ft < 3f),3}  |  seed {seed}  level, floor, face, first touch, stood down: {string.Join(" ", Did().Zip(did0, (x, y) => x - y))}{(acted == "" ? "" : "\n    by 20 steps (level/floor/face/touch):" + acted)}");
                        yield return Clear(); }
                    }
            Physics.IgnoreLayerCollision(2, 2, false);
        }

        IEnumerator Rail()
        {
            Physics.IgnoreLayerCollision(2, 2, true); Say("THE GUARDRAIL CLOSELY: 100 cars a cell; B = behind the rail at the end, whatever way, T = through, R = on its roof, U = over 6 ft, X = race over; | rival today | rival swept | the player's car (today and with the rows) |");
            foreach (string what in Env("PSX_SWEEPSAFE_RAILS") == "" ? new[] { "guardrail" } : Env("PSX_SWEEPSAFE_RAILS").Split(','))
                { float[] Nums(string k, float[] d) => Env(k) == "" ? d : Env(k).Split(',').Select(x => float.Parse(x, CultureInfo.InvariantCulture)).ToArray(); int many = Env("PSX_SWEEPSAFE_RAILCARS") == "" ? 100 : int.Parse(Env("PSX_SWEEPSAFE_RAILCARS")); foreach (float mph in Nums("PSX_SWEEPSAFE_RAILMPH", new[] { 40f, 60f, 80f, 100f }))
                    foreach (float deg in Nums("PSX_SWEEPSAFE_RAILDEG", new[] { 5f, 10f, 15f, 20f, 30f }))
                    {
                        string row = "", how = "";
                        foreach (string arm in armsNow.Where(a => a != "both").Append("player"))
                        {
                            Rows((arm, arm == "rivals" || arm == "launch" || arm == "cata" || arm == "deep" || arm.StartsWith("push"), false)); Sheet("Roads", Enumerable.Range(0, 29).Select(i => -735f + i * 52.5f).ToArray(), (x, z) => 0f, -160f, 160f, 8f, 8); Prism("Rail", what == "guardrail" ? WBeam : Jersey, 0f, 700f); var l = new List<Ear>(); float vv = mph * Mph, top = what == "guardrail" ? 0.72f : 0.75f;
                            for (int k = 0; k < many; k++) { var rot = Quaternion.Euler(0f, 90f - deg, 0f); Vector3 dir = rot * Vector3.forward; float run = Mathf.Min(vv * 0.35f, 40f) + 2.6f / Mathf.Max(0.12f, Mathf.Sin(deg * Mathf.Deg2Rad)) + (k / 4) / (many / 4f) * vv / 60f; var e = Car(new Vector3((k % 20) * 3f - 230f, 0.02f, 0f) - dir * run, rot, dir * vv, arm != "player", k); e.through = q => q.rb.position.z > 0.6f && q.box.bounds.min.y < top && q.rb.position.z < 4f && q.rb.position.y > -1.5f; l.Add(e); }
                            yield return Steps(2.8f); row += $" | B {l.Count(e => e.rb.position.z > 0.6f),2} T {l.Count(e => e.went),2} R {l.Count(e => e.tilt > 90f),2} U {l.Count(e => e.peak * Ft > 6f),2} X {l.Count(e => e.resp.WorstHit >= 17f),2}, up {F(l.Max(e => e.peak) * Ft),4} ft, left {F(Med(l.Select(e => e.rb.linearVelocity.magnitude)) / Mph, "0"),3} mph"; foreach (var e in l.Where(e => e.tilt > 90f).Take(3)) how += $"\n        {arm}, rolled, {e.name}: first {e.first}"; yield return Clear();
                        }
                        Say($"  {what,-17} {mph,3:0} mph {deg,2:0} deg{row} |{how}");
                    } }
            Physics.IgnoreLayerCollision(2, 2, false);
        }

        (Ear a, Ear b, Mover m) Pair(string who, Vector3 pa, float yawA, float va, Vector3 pb, float yawB, float vb, int no)
        {
            Vector3 Fw(float y) => Quaternion.Euler(0f, y, 0f) * Vector3.forward; var a = Car(pa, Quaternion.Euler(0f, yawA, 0f), Fw(yawA) * va, who.StartsWith("rival"), no); a.throttle = 0f;
            if (who.EndsWith("traffic")) return (a, null, Traffic(new Vector3(pb.x, 0f, pb.z), yawB, vb)); var b = Car(pb, Quaternion.Euler(0f, yawB, 0f), Fw(yawB) * vb, who.EndsWith("rival"), no + 1); b.throttle = 0f; return (a, b, null);
        }
        void Alone(List<(Ear a, Ear b, Mover m)> l) { var all = new List<(BoxCollider c, int no)>(); for (int i = 0; i < l.Count; i++) { all.Add((l[i].a.box, i)); all.Add((l[i].b != null ? l[i].b.box : l[i].m.box, i)); } for (int x = 0; x < all.Count; x++) for (int y = x + 1; y < all.Count; y++) if (all[x].no != all[y].no) Physics.IgnoreCollision(all[x].c, all[y].c, true); }
        GameObject Flat() => Sheet("Roads", Enumerable.Range(0, 40).Select(i => i * 12f - 40f).ToArray(), (x, z) => 0f, -260f, 260f, 8f, 8);

        IEnumerator Pairs((string tag, bool rivals, bool traffic)[] arms)
        {
            Say("CAR AGAINST CAR: 100 pairs a row (offsets 0, 1, 3, 5 ft); through = one car's middle inside the other's body");
            foreach (string who in Env("PSX_SWEEPSAFE_ACROSS") != "" ? new[] { "rival-player", "rival-traffic" } : new[] { "rival-rival", "rival-player", "rival-traffic", "player-traffic" })
                foreach (var (what, v1, v2) in new[] { ("head on, closing 100 mph", 60f, -40f), ("head on, closing 200 mph", 110f, -90f), ("into its tail, closing 100 mph", 130f, 30f), ("into it standing, 100 mph", 100f, 0f), ("across its path, 100 mph", 100f, 45f) }.Where(q => Env("PSX_SWEEPSAFE_ACROSS") == "").Concat(Env("PSX_SWEEPSAFE_ACROSS").Split(',').Where(q => q != "").Select(q => ("across " + q, float.Parse(q.Split('/')[0]), float.Parse(q.Split('/')[1])))))   // ("100/45": he 100 mph, the other one across at 45)
                    foreach (var arm in arms)
                    {
                        if (!who.Contains("traffic") && arm.tag == "both") continue; if (who == "player-traffic" && arm.tag == "rivals") continue;
                        Rows(arm); Flat(); var l = new List<(Ear a, Ear b, Mover m)>(); bool across = what.StartsWith("across");
                        for (int k = 0; k < (across && Env("PSX_SWEEPSAFE_ACROSS") != "" ? 144 : 100); k++)
                        {
                            float X = (k % 36) * 10f, a = v1 * Mph, b = v2 * Mph, off = new[] { 0f, 0.3f, 0.9f, 1.5f }[k % 4] * ((k & 4) == 0 ? 1f : -1f), t = 0.35f + (k / 4 % 36) / (Env("PSX_SWEEPSAFE_ACROSS") != "" ? 36f : 25f) / 60f; Vector3 meet = new Vector3(X, 0.02f, (k / 36) * 60f - 60f);
                            var p = across ? Pair(who, meet - Vector3.forward * (a * t + 3f), 0f, a, meet - Vector3.right * (b * t + 2.6f) + Vector3.forward * off, 90f, b, k) : Pair(who, meet - Vector3.forward * (a * t + 2.3f), 0f, a, meet - Vector3.forward * (b * t - 2.3f) + Vector3.right * off, b < 0f ? 180f : 0f, Mathf.Abs(b), k);
                            var o = p.b != null ? p.b.box : p.m.box; p.a.through = q => { var d = o.transform.InverseTransformPoint(q.rb.worldCenterOfMass) - o.center; return Mathf.Abs(d.x) < 0.45f && Mathf.Abs(d.z) < 1.2f && Mathf.Abs(d.y) < 0.4f; }; l.Add(p);
                        }
                        bool trace = Env("PSX_SWEEPSAFE_TRACE") == "1"; if (trace) foreach (var p in l) foreach (var g in new[] { p.a.gameObject, p.b != null ? p.b.gameObject : p.m.gameObject }) { var w = g.AddComponent<Tracer>(); w.rb = g.GetComponent<Rigidbody>(); w.box = g.GetComponent<BoxCollider>(); }
                        Alone(l); yield return Steps(1.8f); var deep = l.Select(p => Deep(p.a, new Collider[] { p.b != null ? p.b.box : p.m.box })).ToList(); var ears = l.SelectMany(p => p.b != null ? new[] { p.a, p.b } : new[] { p.a }).ToList();
                        Say($"  {who,-15} {what,-31} {arm.tag,-6}  THROUGH {l.Count(p => p.a.went),3}  never touched {l.Count(p => p.a.touched == 0),3}  stuck deeper than 6 in {deep.Count(d => d > 0.15f),2}  retired {ears.Count(e => e.resp.WorstHit >= 17f),3} of {ears.Count}  on its roof {ears.Count(e => e.tilt > 90f),3}  highest {F(ears.Max(e => e.peak) * Ft)} ft, over 6 ft {ears.Count(e => e.peak * Ft > 6f)}");
                        if (trace && arm.tag == "cata")
                        {
                            var over = Enumerable.Range(0, l.Count).Where(i => l[i].a.tilt > 90f).ToList(); Say("      over: " + string.Join(" ", over.Select(i => $"{i}({l[i].a.name[..Mathf.Min(9, l[i].a.name.Length)]} side {i % 8})")));
                            foreach (int i in over.Take(2)) foreach (var g in new[] { l[i].a.gameObject, l[i].b != null ? l[i].b.gameObject : l[i].m.gameObject })
                            {
                                var w = g.GetComponent<Tracer>(); int f = Mathf.Max(0, w.lines.FindIndex(s => s.Contains("just touched: ") && (s.Contains("Traffic") || s.Contains("player_") || s.Contains("rival_"))) - 1); Say($"      pair {i}, {g.name}"); foreach (int j in Enumerable.Range(0, 11).Concat(new[] { 14, 18, 22, 28, 34, 40, 50, 60 })) if (f + j < w.lines.Count) Say($"        {j,3} {w.lines[f + j]}");
                            }
                        }
                        yield return Clear();
                    }
        }

        string Heights(List<Ear> s) => $"pushed without a touch {s.Count(e => e.touched == 0 && e.ghosts > 0),3}, hardest {F(s.Where(e => e.touched == 0).Select(e => e.hardFar).DefaultIfEmpty(0f).Max()),5} m/s  |  over 3 ft {s.Count(e => e.peak * Ft > 3f),3}, 6 ft {s.Count(e => e.peak * Ft > 6f),3}, 15 ft {s.Count(e => e.peak * Ft > 15f),3}, 30 ft {s.Count(e => e.peak * Ft > 30f),3}, highest {F(s.Max(e => e.peak) * Ft),5} ft  |  on its roof {s.Count(e => e.tilt > 90f),3}  retired {s.Count(e => e.resp.WorstHit >= 17f),3}";
        IEnumerator Passing((string tag, bool rivals, bool traffic)[] arms)
        {
            Say("PASSING CLOSE, nobody steers into anybody: 100 pairs a row, 2 to 36 in apart, side by side; both cars counted (a traffic car is not)");
            foreach (string who in new[] { "player-rival", "player-traffic", "rival-rival", "rival-traffic" })
                foreach (var (what, v1, v2) in new[] { ("oncoming, closing 190 mph", 110f, -80f), ("oncoming, closing 120 mph", 75f, -45f), ("overtaking 60 at 110 mph", 110f, 60f), ("overtaking 30 at 90 mph", 90f, 30f), ("side by side at 95 mph", 95f, 93f) })
                    foreach (var arm in arms)
                    {
                        if (!who.Contains("traffic") && arm.tag == "both") continue; if (who == "player-traffic" && arm.tag == "rivals") continue;
                        Rows(arm); Flat(); rnd = new System.Random(11); var l = new List<(Ear a, Ear b, Mover m)>();
                        for (int k = 0; k < 100; k++)
                        {
                            float X = (k % 36) * 10f, a = v1 * Mph, b = v2 * Mph, gap = R(0.05f, 0.9f), t = 0.7f + R(0f, 1f) / 60f; Vector3 meet = new Vector3(X, 0.02f, (k / 36) * 60f - 60f);
                            l.Add(Pair(who, meet - Vector3.forward * (Mathf.Abs(a - b) < 5f ? 60f : a * t), 0f, a, meet - Vector3.forward * (Mathf.Abs(a - b) < 5f ? 60f - R(-3f, 3f) : b * t) + Vector3.right * (1.80f + gap), b < 0f ? 180f : 0f, Mathf.Abs(b), k));
                        }
                        Alone(l); yield return Steps(2.6f); var ears = l.SelectMany(p => p.b != null ? new[] { p.a, p.b } : new[] { p.a }).ToList(); var w = ears.OrderByDescending(e => e.touched == 0 ? e.hardFar : 0f).First();
                        Say($"  {who,-15} {what,-27} {arm.tag,-6}  {Heights(ears)}{(w.hardFar > 0.5f && w.touched == 0 ? "\n        hardest: " + w.by : "")}"); yield return Clear();
                    }
        }

        IEnumerator Curb((string tag, bool rivals, bool traffic)[] arms)
        {
            Say("THE PLAYER'S CAR AT A 6 IN CURB WITH ANOTHER CAR AT HIS SIDE: 200 a row, he climbs the curb at 3 to 45 degrees, 30 to 100 mph; his car alone is counted");
            foreach (string other in new[] { "nobody", "rival", "traffic" })
                foreach (var arm in arms)
                {
                    if (other == "nobody" && arm.tag != "today" || other == "rival" && arm.tag == "both" || other == "traffic" && arm.tag == "rivals") continue;
                    Rows(arm); rnd = new System.Random(23); var l = new List<(Ear a, Ear b, Mover m)>(); var me = new List<Ear>();
                    // (four curbs, 400 ft apart; the road, then 15 cm up, then grass)
                    for (int s = 0; s < 4; s++) { float x0 = s * 130f; Sheet("Roads", new[] { x0 - 60f, x0 - 40f, x0 - 20f, x0 - 7f, x0 }, (x, z) => 0f, -300f, 420f, 6f, 8); Sheet("Ground", new[] { x0, x0 + 0.012f, x0 + 0.045f, x0 + 3f, x0 + 10f, x0 + 20f, x0 + 34f, x0 + 48f, x0 + 60f }, (x, z) => x - x0 < 0.005f ? 0f : x - x0 < 0.02f ? 0.13f : 0.15f, -300f, 420f, 4f, 0); }
                    for (int k = 0; k < 200; k++)
                    {
                        float x0 = (k % 4) * 130f, deg = R(3f, 45f), v = R(30f, 100f) * Mph; var rot = Quaternion.Euler(0f, deg, 0f); Vector3 dir = rot * Vector3.forward, side = rot * Vector3.right; float run = Mathf.Min(v * R(0.35f, 0.5f), 45f / Mathf.Max(0.2f, dir.x));
                        Vector3 at = new Vector3(x0 - 1f, 0.02f, (k / 4) * 9f - 225f) - dir * run; var a = Car(at, rot, dir * v, false, k); a.throttle = 0.5f; me.Add(a); if (other == "nobody") continue;
                        // the other: on his free side, 0 to 20 in off, level or up to a length behind or ahead, a little faster, some leaning on him
                        float gap = R(-0.02f, 0.5f), lean = (k & 1) == 0 ? R(0f, 2f) : 0f; Vector3 pb = at - side * (1.80f + Mathf.Max(0.02f, gap)) + dir * R(-4.5f, 2f); float vb = v + R(-3f, 7f);
                        if (other == "rival") { var b = Car(pb, rot, dir * vb + side * lean, true, k + 1); b.throttle = 0.5f; l.Add((a, b, null)); } else { var m = Traffic(new Vector3(pb.x, 0f, pb.z), deg, vb); l.Add((a, null, m)); }
                    }
                    if (l.Count > 0) Alone(l); else Physics.IgnoreLayerCollision(2, 2, true); yield return Steps(3.2f); Physics.IgnoreLayerCollision(2, 2, false); var w = me.OrderByDescending(e => e.peak).First();
                    Say($"  with {other,-8} {arm.tag,-6}  over 3 ft {me.Count(e => e.peak * Ft > 3f),3}, 6 ft {me.Count(e => e.peak * Ft > 6f),3}, 15 ft {me.Count(e => e.peak * Ft > 15f),3}, 30 ft {me.Count(e => e.peak * Ft > 30f),3}, highest {F(w.peak * Ft),5} ft ({w.name}, tilt {F(w.tilt, "0")})  |  pushes over a gap {me.Count(e => e.ghosts > 0),3}, hardest {F(me.Max(e => e.hardFar))} m/s {me.OrderByDescending(e => e.hardFar).First().by}  |  on its roof {me.Count(e => e.tilt > 90f),3}  retired {me.Count(e => e.resp.WorstHit >= 17f),3}"); yield return Clear();
                }
        }

        IEnumerator Landing((string tag, bool rivals, bool traffic)[] arms)
        {
            Physics.IgnoreLayerCollision(2, 2, true); Say("LANDINGS: 200 rivals a row, let fall at 50 to 110 mph, nose -8 to 12 degrees, leaning up to 8, turned up to 8, on a road of 4 m triangles");
            foreach (var (what, h0, h1, slope) in new[] { ("1 to 3 ft, level", 0.3f, 0.9f, 0f), ("3 to 6 ft, level", 0.9f, 1.8f, 0f), ("6 to 12 ft, level", 1.8f, 3.6f, 0f), ("3 to 6 ft, uphill 6 %", 0.9f, 1.8f, 0.06f), ("3 to 6 ft, downhill 8 %", 0.9f, 1.8f, -0.08f), ("3 to 6 ft, rolling road", 0.9f, 1.8f, 9f) })
                foreach (var arm in arms.Where(a => a.tag != "both"))
                {
                    Rows(arm); rnd = new System.Random(31); float H(float x, float z) => slope > 1f ? 0.5f * Mathf.Sin(z * 0.11f) + 0.25f * Mathf.Sin(z * 0.29f) : slope * z; Sheet("Roads", Enumerable.Range(0, 61).Select(i => i * 4f - 120f).ToArray(), H, -60f, 420f, 4f, 8);
                    var l = new List<Ear>(); for (int k = 0; k < 200; k++) { float v = R(50f, 110f) * Mph, yaw = R(-8f, 8f), z = R(-30f, 20f), x = R(-60f, 60f); var e = Car(new Vector3(x, H(x, z) + R(h0, h1), z), Quaternion.Euler(R(-8f, 12f), yaw * R(0f, 1f), R(-8f, 8f)), Quaternion.Euler(0f, yaw * 0.5f, 0f) * Vector3.forward * v + Vector3.down * R(0f, 2f) + Vector3.up * Mathf.Max(0f, slope > 1f ? 0f : slope) * v, true, k); e.y0 = -1e5f; l.Add(e); }
                    yield return Steps(3f);
                    Say($"  {what,-24} {arm.tag,-6}  on its roof {l.Count(e => e.tilt > 90f),3}  over 45 degrees {l.Count(e => e.tilt > 45f),3}  under the road {l.Count(e => e.rb.position.y < H(e.rb.position.x, e.rb.position.z) - 0.3f),2}  retired {l.Count(e => e.resp.WorstHit >= 17f),3}  pushes over a gap {l.Count(e => e.ghosts > 0),3}  speed after {F(Med(l.Select(e => e.rb.linearVelocity.magnitude)) / Mph, "0")} mph (at the start {F(Med(l.Select(e => e.v0)) / Mph, "0")})"); yield return Clear();
                }
            Physics.IgnoreLayerCollision(2, 2, false);
        }

        IEnumerator Late((string tag, bool rivals, bool traffic)[] arms)
        {
            Physics.IgnoreLayerCollision(2, 2, true); Say("A TILE THAT COMES UP LATE: 200 rivals a row run over its border while it is missing and fall 0.05 to 0.45 s, then it is there");
            foreach (var arm in arms.Where(a => a.tag != "both"))
            {
                Rows(arm); rnd = new System.Random(41); var xs = Enumerable.Range(0, 61).Select(i => i * 4f - 120f).ToArray(); Sheet("Roads", xs, (x, z) => 0f, -120f, 0f, 4f, 8); var l = new List<Ear>(); var next = new List<(float at, GameObject go)>();
                for (int k = 0; k < 200; k++) { float v = R(50f, 110f) * Mph; l.Add(Car(new Vector3(R(-60f, 60f), 0.02f, -v * 0.3f - 3f), Quaternion.identity, Vector3.forward * v, true, k)); }
                // (one tile for all; it comes when the slowest has been over the hole for a moment: each car has its own depth)
                Physics.SyncTransforms(); for (int i = 0; i < 34; i++) yield return new WaitForFixedUpdate(); var low = l.Select(e => e.rb.position.y).ToList(); Sheet("Roads", xs, (x, z) => 0f, 0f, 420f, 4f, 8); yield return Steps(2.6f);
                Say($"  {arm.tag,-6}  when it comes the cars are {F(low.Min() * -100f, "0")} to {F(low.Max() * -100f, "0")} cm down  |  fell through {l.Count(e => e.rb.position.y < -0.6f),3}  on its roof {l.Count(e => e.tilt > 90f),3}  over 3 ft {l.Count(e => e.peak * Ft > 3f),3}, highest {F(l.Max(e => e.peak) * Ft)} ft  retired {l.Count(e => e.resp.WorstHit >= 17f),3}"); yield return Clear();
            }
            Physics.IgnoreLayerCollision(2, 2, false);
        }

        /// <summary>
        /// What the crash rules cost on the main thread with eight racers close to a rail or a barrier: all FixedUpdates of the cars (they hold the look ahead) and
        /// the engine's own step (it calls the contact rules), each arm in turn, at 100 mph and 5 degrees, set back every 40 steps.
        /// </summary>
        IEnumerator RailCost((string tag, bool rivals, bool traffic)[] arms)
        {
            Say("COST NEAR A RAIL, 8 racers, 100 mph, 5 degrees, ms a step: the cars' own FixedUpdate and the engine's step; 6 rounds of 240 steps, each arm in turn");
            var was = UnityEngine.LowLevel.PlayerLoop.GetCurrentPlayerLoop(); var now = was; now.subSystemList = (UnityEngine.LowLevel.PlayerLoopSystem[])was.subSystemList.Clone(); var clock = new System.Diagnostics.Stopwatch(); int told = 0;
            int f = System.Array.FindIndex(now.subSystemList, x => x.type == typeof(UnityEngine.PlayerLoop.FixedUpdate)); var parts = now.subSystemList[f].subSystemList.ToList(); int at0 = parts.FindIndex(x => x.type == typeof(UnityEngine.PlayerLoop.FixedUpdate.ScriptRunBehaviourFixedUpdate));
            parts.Insert(at0 + 1, new UnityEngine.LowLevel.PlayerLoopSystem { type = typeof(Ear), updateDelegate = () => { clock.Stop(); told++; } }); parts.Insert(at0, new UnityEngine.LowLevel.PlayerLoopSystem { type = typeof(Mover), updateDelegate = () => clock.Restart() });
            now.subSystemList[f].subSystemList = parts.ToArray(); UnityEngine.LowLevel.PlayerLoop.SetPlayerLoop(now); Physics.simulationMode = SimulationMode.Script; var watch = new System.Diagnostics.Stopwatch();
            foreach (string what in new[] { "open road", "guardrail", "concrete barrier" })
            {
                var cars = arms.ToDictionary(a => a.tag, a => new List<double>()); var step = arms.ToDictionary(a => a.tag, a => new List<double>()); var did = arms.ToDictionary(a => a.tag, a => new int[5]); int touched = 0;
                for (int round = 0; round < 6; round++)
                    foreach (var arm in arms)
                    {
                        Rows(arm); rnd = new System.Random(5); const float w = 700f; Sheet("Roads", Enumerable.Range(0, 29).Select(i => -w * 1.05f + i * w * 2.1f / 28f).ToArray(), (x, z) => 0f, -160f, 160f, 8f, 8); if (what == "guardrail") Prism("Rail", WBeam, 0f, w); if (what == "concrete barrier") Prism("Barrier", Jersey, 0f, w);
                        var rot = Quaternion.Euler(0f, 85f, 0f); Vector3 v = rot * Vector3.forward * (100f * Mph); var run = new List<(Ear e, Vector3 p)>(); for (int k = 0; k < 8; k++) { Vector3 p = new Vector3(k * 7f - 60f, 0.02f, -1.6f - 0.12f * (k % 4)); run.Add((Car(p, rot, v, k > 0, k), p)); }
                        Physics.SyncTransforms(); var before = Did();
                        for (int s = 0; s < 240; s++)
                        {
                            yield return new WaitForFixedUpdate(); if (s % 40 > 2) cars[arm.tag].Add(clock.Elapsed.TotalMilliseconds);
                            if (s % 40 == 0) { foreach (var (e, p) in run) { e.rb.position = p; e.rb.rotation = rot; e.transform.SetPositionAndRotation(p, rot); e.rb.linearVelocity = v; e.rb.angularVelocity = Vector3.zero; } Physics.SyncTransforms(); }
                            watch.Restart(); Physics.Simulate(1f / 60f); watch.Stop(); if (s % 40 > 2) step[arm.tag].Add(watch.Elapsed.TotalMilliseconds);
                        }
                        touched += run.Count(x => x.e.touched > 0); did[arm.tag] = did[arm.tag].Zip(Did().Zip(before, (x, y) => x - y), (x, y) => x + y).ToArray(); yield return Clear();
                    }
                foreach (var a in arms) { string M(List<double> l) { l.Sort(); return $"median {l[l.Count / 2]:0.000}  95 of 100 under {l[(int)(l.Count * 0.95)]:0.000}"; } Say($"  {what,-17} {a.tag,-6}  cars {M(cars[a.tag])}  |  engine {M(step[a.tag])}  |  level, floor, face, first touch, stood down: {string.Join(" ", did[a.tag])}"); }
                Say($"    cars that touched it, all rounds: {touched} of {48 * arms.Length}; clock read {told} times");
            }
            UnityEngine.LowLevel.PlayerLoop.SetPlayerLoop(was); Physics.simulationMode = SimulationMode.FixedUpdate;
        }

        IEnumerator Cost((string tag, bool rivals, bool traffic)[] arms)
        {
            Say("COST of one physics step on the city's own colliders (own_c7_592), 1 player, 7 rivals and 20 traffic cars close together; the solver alone, 5 rounds of 240 steps, each arm in turn");
            var tiles = TileCatchRunner.Load(Path.Combine(Env("PSX_CURBFLIP_TILES"), "own_c7_592.bin"), false, new StringBuilder()); var line = File.ReadAllLines(Path.Combine(Env("PSX_CURBFLIP_TILES"), "own_c7_592.txt")).Where(s => s.Length > 3 && s[0] != '#').Select(s => s.Split(' ').Select(x => float.Parse(x, CultureInfo.InvariantCulture)).ToArray()).Select(a => new Vector3(a[0], a[1], a[2])).ToArray(); Physics.SyncTransforms(); yield return null; yield return null;
            var ms = arms.ToDictionary(a => a.tag, a => new List<double>()); var watch = new System.Diagnostics.Stopwatch(); var look = new List<double>(); Physics.simulationMode = SimulationMode.Script;
            for (int round = 0; round < 5; round++)
                foreach (var arm in arms)
                {
                    Rows(arm); var run = new List<(Rigidbody rb, Vector3 p, Quaternion q, Vector3 v)>();
                    for (int k = 0; k < 28; k++) { int i = 26 + k * 2 % 50; Vector3 f = (line[i + 1] - line[i]).normalized, r = Vector3.Cross(Vector3.up, f).normalized, at = line[i] + r * ((k % 2) * 2.4f - 1.2f); if (!Physics.Raycast(at + Vector3.up * 2f, Vector3.down, out var h, 6f, Ground)) continue; var rot = Quaternion.LookRotation(Vector3.ProjectOnPlane(f, h.normal), h.normal); if (k < 8) { var e = Car(h.point + h.normal * 0.02f, rot, rot * Vector3.forward * 36f, k > 0, k); run.Add((e.rb, e.transform.position, rot, rot * Vector3.forward * 36f)); } else { var m = Traffic(h.point, 0f, 0f); m.transform.rotation = rot; m.v = rot * Vector3.forward * 18f; run.Add((m.rb, h.point, rot, m.v)); } }
                    var tellOf = typeof(CarController).GetMethod("TellStand", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic); var tell = tellOf == null ? new System.Action[0] : run.Select(q => q.rb.GetComponent<CarController>()).Where(c => c != null).Select(c => (System.Action)System.Delegate.CreateDelegate(typeof(System.Action), c, tellOf)).ToArray();
                    Physics.SyncTransforms();
                    for (int s = 0; s < 240; s++)
                    {
                        yield return new WaitForFixedUpdate(); if (s % 40 == 0) { foreach (var (rb, p, q, v) in run) { rb.position = p; rb.rotation = q; rb.transform.SetPositionAndRotation(p, q); if (!rb.isKinematic) { rb.linearVelocity = v; rb.angularVelocity = Vector3.zero; } var m = rb.GetComponent<Mover>(); if (m != null) m.hit = false; } Physics.SyncTransforms(); }
                        watch.Restart(); Physics.Simulate(1f / 60f); watch.Stop(); if (s % 40 > 2) ms[arm.tag].Add(watch.Elapsed.TotalMilliseconds); if (arm.tag == "launch" && s % 40 > 2) { watch.Restart(); foreach (var a in tell) a(); watch.Stop(); look.Add(watch.Elapsed.TotalMilliseconds); }
                    }
                    yield return Clear();
                }
            Physics.simulationMode = SimulationMode.FixedUpdate;
            foreach (var a in arms) { var o = ms[a.tag].OrderBy(x => x).ToList(); Say($"  {a.tag,-6}  median {o[o.Count / 2]:0.000} ms, 95 of 100 under {o[(int)(o.Count * 0.95)]:0.000} ms, 99 of 100 under {o[(int)(o.Count * 0.99)]:0.000} ms, mean {o.Average():0.000} ms, the longest {o[o.Count - 1]:0.0} and {o[o.Count - 2]:0.0} ms ({o.Count} steps)"); }
            if (look.Count > 0) { look.Sort(); Say($"  the curb row's own look ahead for 8 cars, once a step: median {look[look.Count / 2]:0.0000} ms, 99 of 100 under {look[(int)(look.Count * 0.99)]:0.0000} ms"); }
            foreach (var t in tiles) Destroy(t);
        }
    }
}
