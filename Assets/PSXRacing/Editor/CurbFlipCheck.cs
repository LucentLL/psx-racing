using System.Collections;
using System.Collections.Generic;
using System.Globalization;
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
    /// CURBS AND FLIPS (physics-1225, play mode, no baked scene needed). The owner, 2026-12-25: "a lot of AI cars flip
    /// randomly only open road for no apparent reason" and "my car launches unrealistically high on a collision (like
    /// 40ft into the air when hitting a curb)". A bare field of road strips in an empty scene; on each one real car
    /// (CarController, CollisionResponder, the body box, the ghost filter, the collision mode its role is built with) is
    /// let go at a speed and an angle and left alone, throttle holding the speed, steering straight. Measured for every
    /// car: the highest its body origin came over the ground under it, its fastest climb, its largest tilt, and which
    /// collider gave the hardest upward shove.
    /// Run: -executeMethod PSXRacing.EditorTools.CurbFlipCheck.Run (writes PSXRacing_curb_flip.txt; exit 1 on a FAIL).
    /// PSX_CURBFLIP_ONLY=text runs the groups whose name holds it, PSX_CURBFLIP_SKIP=a;b all but those whose name begins so.
    /// </summary>
    public static class CurbFlipCheck
    {
        internal static StringBuilder log;
        internal static int failures;

        [MenuItem("PSX Racing/Check Curbs And Flips (play mode)")]
        public static void Run()
        { if (!string.IsNullOrEmpty(System.Environment.GetEnvironmentVariable("PSX_CURBFLIP_CARDS"))) CarCard.Head(System.Environment.GetEnvironmentVariable("PSX_CURBFLIP_CARDS"));   // (throws, and the editor ends, when a card is refused)
            log = new StringBuilder(); failures = 0;
            if (!CurbFlipRunner.OpenPlace()) EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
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
        public float low, airS, slowest = 1e9f; public int touches; public System.Func<Vector3, float> groundY; public float startY; public bool on; public float t;
        public float[] load = new float[2]; public float v0 = -1f; public System.Func<CurbFlipProbe, bool> through; public bool went; public float over = -100f, wallZ = float.NaN;
        public float bill, rise, standY = float.NaN, thruY; public Vector3 riseAt, thruAt; public bool thru; bool wasUnder;
        public float wallX = float.NaN, reach = -100f; public float sink, vyBack, dropV; public BoxCollider box; readonly List<string> trace = new List<string>(); public string fell; float shoveNow; string shoveNowBy = "-";
        public float penMax; float vyWas; Vector3 vWas; public Vector3 endV;
        float vyMaxAt;
        /// <summary>The steps round the hardest climb.</summary>
        /// <summary>The steps around the largest change of speed in one step.</summary>
        public float lostLevel; public int jolts; public float dvMaxAt; public string Jolt() { var o = new StringBuilder("      the largest loss in a step:\n"); int a = Mathf.RoundToInt(dvMaxAt * 60f); for (int i = Mathf.Max(0, a - 6); i < trace.Count && i < a + 3; i++) o.AppendLine(trace[i]); return o.ToString(); }
        public string Climb() { var o = new StringBuilder(); int a = Mathf.RoundToInt(vyMaxAt * 60f); for (int i = Mathf.Max(0, a - 14); i < trace.Count && i < a + 2; i++) o.AppendLine(trace[i]); return o.ToString(); }
        void Upd(Collision c)
        {
            if (!on) return;
            if (c.contactCount == 0) return;
            if (c.impulse.sqrMagnitude > 1f) touches++;

            float up = Mathf.Abs(c.impulse.y) / rb.mass * Mathf.Sign(Vector3.Dot(c.impulse, c.GetContact(0).normal)) * Mathf.Sign(c.GetContact(0).normal.y);
            for (int i = 0; i < c.contactCount; i++) penMax = Mathf.Max(penMax, -c.GetContact(i).separation);
            shoveNow = up; { var worst = c.GetContact(0); for (int i = 1; i < c.contactCount; i++) if (c.GetContact(i).impulse.sqrMagnitude > worst.impulse.sqrMagnitude) worst = c.GetContact(i);
              shoveNowBy = c.collider.name + " x" + c.contactCount + " n(" + worst.normal.ToString("0.00") + ") sep " + (worst.separation * 100f).ToString("0.0") + " cm, at " + transform.InverseTransformPoint(worst.point).ToString("0.00") + " in the car, push " + (c.impulse / rb.mass).ToString("0.0"); }
            if (up > shove) { shove = up; shoveBy = c.collider.name; shoveN = c.GetContact(0).normal; shoveAt = t; }
        }
        void OnCollisionEnter(Collision c) { Bill(c, true); Upd(c); }
        void OnCollisionStay(Collision c) { Bill(c, false); Upd(c); }
        // what the damage file bills, step by step as DamageLedger.OnContact does it: the first step of a contact opens the
        // pulse (its closing speed, along what pushed), the next 0.15 s or so add their pushes, and the closing speed caps it
        class Pulse { public float t0, jn, closing; public Vector3 n; }
        readonly Dictionary<Collider, Pulse> pulses = new Dictionary<Collider, Pulse>(); readonly HashSet<Collider> blind = new HashSet<Collider>();
        /// <summary>Contacts whose first step had no points (the damage file opens nothing for them).</summary>
        public int blindEnters;
        /// <summary>The race would have ended (closing 17 m/s) by a contact that had not pushed yet; that never did.</summary>
        public DamageLedger book;
        /// <summary>Over by the ledger's closing speed or by what the hit took off, as the rule was on 12-24 (whatever pushed).</summary>
        public bool OverThen => book != null && book.incidents.Exists(i => i.kind == DamageModel.KHit && (i.dv >= DamageRules.FailMps || i.closing >= DamageRules.FailMps));
        public bool OverNow => book != null && book.incidents.Exists(i => i.kind == DamageModel.KHit && i.fail == DamageRules.FailHit);
        /// <summary>The car cannot go on (any structural FAIL of its book, dice included), its belted driver goes to hospital or
        /// worse, a rival in its place retires: by the game's own code, with the rules of the run.</summary>
        public CollisionResponder resp; public bool rivalKind;
        public bool CarOut => book != null && book.incidents.Exists(i => i.fail != DamageRules.FailNone);
        public bool DriverOut => book != null && book.incidents.Exists(i => LifeSim.CrashFates.Score(i.kind, i.zone, i.corner, i.dv * i.felt, i.quarters, i.narrow, i.fail, new LifeSim.CrashFates.Occupant { belted = true, health = 70f }) >= LifeSim.CrashFates.HospitalAt);
        public bool RivalOut => resp != null && (resp.WorstHit >= AIDriver.RetireHitMps || resp.DamageScore >= AIDriver.RetireDamage);
        public float BookDv => book == null ? 0f : book.incidents.Select(i => i.dv).DefaultIfEmpty(0f).Max();
        /// <summary>The most a hit that was at the line took off it.</summary>
        public float OverTook => book == null ? 0f : book.incidents.Where(i => i.kind == DamageModel.KHit && i.closing >= DamageRules.FailMps).Select(i => i.dv).DefaultIfEmpty(0f).Max();
        public bool endedAtOnce; readonly List<Pulse> unfelt = new List<Pulse>(); public bool EndedForNothing => unfelt.Exists(u => u.jn < DamageRules.FailPushMps * rb.mass) && !(bill >= DamageRules.FailPushMps);
        void Bill(Collision c, bool enter)
        {
            if (!on || c.collider == null) return;
            if (enter && c.contactCount == 0) { blindEnters++; if (DamageLedger.LateOpen) blind.Add(c.collider); return; }
            if (c.contactCount == 0) return;
            if (!enter && blind.Remove(c.collider)) enter = true;
            if (!enter && DamageLedger.LateOpen && c.impulse.magnitude > DamageLedger.TurnHitMps * rb.mass && (!pulses.TryGetValue(c.collider, out var was) || Mathf.Abs(Vector3.Dot(c.impulse, was.n)) < 0.6f * c.impulse.magnitude)) enter = true;
            if (enter)
            {
                blind.Remove(c.collider);
                Vector3 sum = Vector3.zero, all = Vector3.zero;
                for (int i = 0; i < c.contactCount; i++) { var cp = c.GetContact(i); all += cp.normal; if (cp.impulse.sqrMagnitude > 1e-8f) sum += cp.normal; }
                if (sum.sqrMagnitude < 1e-4f) sum = all; if (sum.sqrMagnitude < 1e-4f) return;
                var p = new Pulse { t0 = t, n = sum.normalized }; p.closing = Mathf.Abs(Vector3.Dot(c.relativeVelocity, p.n)); if (DamageLedger.LateOpen && c.rigidbody == null) p.closing = Mathf.Max(p.closing, Mathf.Abs(Vector3.Dot(car.StepVelocity, p.n))); p.jn = Mathf.Abs(Vector3.Dot(c.impulse, p.n));
                if (p.closing * DamageModel.CapFactor < 1f) return;
                // the damage file ends the race on a closing speed of 17 m/s: here before the contact has pushed at all
                if (p.closing >= AIDriver.RetireHitMps && p.jn < DamageRules.FailPushMps * rb.mass) { endedAtOnce = true; unfelt.Add(p); }
                pulses[c.collider] = p; bill = Mathf.Max(bill, Mathf.Min(p.jn / rb.mass, p.closing * DamageModel.CapFactor)); return;
            }
            if (!pulses.TryGetValue(c.collider, out var o) || t - o.t0 > DamageModel.PulseSeconds) return;
            o.jn += Mathf.Abs(Vector3.Dot(c.impulse, o.n)); bill = Mathf.Max(bill, Mathf.Min(o.jn / rb.mass, o.closing * DamageModel.CapFactor));
        }
        void FixedUpdate()
        {
            if (!on) return;
            t += Time.fixedDeltaTime;
            var p = rb.position; float g = groundY(p);
            peak = Mathf.Max(peak, p.y - g - startY); low = Mathf.Min(low, p.y - g - startY);
            // over the place it last stood on (a jump off a bank is no launch), and under the ground
            if (car.anyWheelGrounded || float.IsNaN(standY)) standY = p.y;
            if (p.y - standY > rise) { rise = p.y - standY; riseAt = p; }
            bool under = p.y - g < -1.5f; if (under && wasUnder && !thru) { thru = true; thruAt = p; } wasUnder = under;
            vyMax = Mathf.Max(vyMax, rb.linearVelocity.y);
            tilt = Mathf.Max(tilt, Vector3.Angle(transform.up, Vector3.up));
            if (t > 0.04f && (rb.linearVelocity - vWas).magnitude > 10f) jolts++;
            if (t > 0.04f && (rb.linearVelocity - vWas).magnitude > dvMax) { dvMax = (rb.linearVelocity - vWas).magnitude; dvMaxAt = t; }
            if (t > 0.04f) { Vector3 was = vWas, now = rb.linearVelocity; was.y = now.y = 0f; lostLevel = Mathf.Max(lostLevel, (now - was).magnitude); }
            vWas = rb.linearVelocity;
            // how deep the lowest corner of the box is under the ground there
            if (box != null)
                for (int i = 0; i < 4; i++)
                {
                    Vector3 c = transform.TransformPoint(box.center + Vector3.Scale(box.size * 0.5f, new Vector3((i & 1) == 0 ? -1f : 1f, -1f, i < 2 ? -1f : 1f)));
                    sink = Mathf.Max(sink, groundY(c) - c.y);
                    if (!float.IsNaN(wallX)) reach = Mathf.Max(reach, c.x - wallX);
                }
            // a landing: the hardest fall, and the climb after it
            dropV = Mathf.Max(dropV, -vWas.y); if (dropV > 1.5f && rb.linearVelocity.y > 0f) vyBack = Mathf.Max(vyBack, rb.linearVelocity.y);
            if (v0 < 0f) v0 = rb.linearVelocity.magnitude;
            for (int i = 0; i < 4; i++) if (car.wheelContacts[i].grounded) load[i / 2] = Mathf.Max(load[i / 2], car.wheelContacts[i].load / (rb.mass * 9.81f * 0.25f));
            if (!went && through != null && through(this)) went = true;
            if (rb.linearVelocity.y >= vyMax) vyMaxAt = t;
            {
                Vector3 e = transform.eulerAngles, vv = rb.linearVelocity;
                trace.Add($"      {t:0.00} s at ({p.x:0.00}, {p.y - g:0.00} over ground, {p.z:0.00}) v ({vv.x:0.0}, {vv.y:0.0}, {vv.z:0.0}) pitch {Mathf.DeltaAngle(0f, e.x):0} roll {Mathf.DeltaAngle(0f, e.z):0} wheels {(car.anyWheelGrounded ? "on" : "off")} sink {sink * 100f:0} cm shove {shoveNow:0.0} by {shoveNowBy}");
                if (fell == null && p.y - g - startY < -1.2f) fell = string.Join("\n", trace.GetRange(Mathf.Max(0, trace.Count - 26), Mathf.Min(26, trace.Count)));
            }
            shoveNow = 0f; shoveNowBy = "-";
            if (!car.anyWheelGrounded) airS += Time.fixedDeltaTime;
            slowest = Mathf.Min(slowest, rb.linearVelocity.magnitude);
            endV = rb.linearVelocity;
        }
    }

    public partial class CurbFlipRunner : MonoBehaviour
    {
        static StringBuilder L => CurbFlipCheck.log;
        static string F(float v, string f = "0.0") => v.ToString(f, CultureInfo.InvariantCulture);
        const float Mph = 0.44704f, Ft = 3.28084f;
        PhysicsMaterial carPhys, wallPhys, slide;
        readonly List<GameObject> made = new List<GameObject>();
        float laneX;

        class Job { public string what; public CurbFlipProbe p; public float mph, ang; public bool rival; public float hold; public System.Action<CarController, float> hands; }
        readonly List<Job> jobs = new List<Job>();

        IEnumerator Start()
        {
            Application.runInBackground = true; QualitySettings.vSyncCount = 0;
            Time.fixedDeltaTime = 1f / 60f; Time.captureDeltaTime = 1f / 60f;
            CarController.StaticGripOn = CarController.StaticGripOn;
            carPhys = Mat(0.06f, 0.05f); wallPhys = Mat(0.05f, 0.05f); slide = Mat(0.04f, 0f);
            string only = System.Environment.GetEnvironmentVariable("PSX_CURBFLIP_ONLY");
            string skip = System.Environment.GetEnvironmentVariable("PSX_CURBFLIP_SKIP");
            bool On(string g) => (string.IsNullOrEmpty(only) || g.Contains(only)) && (string.IsNullOrEmpty(skip) || !System.Array.Exists(skip.Split(';'), s => g.StartsWith(s)));
            var watch = System.Diagnostics.Stopwatch.StartNew();
            var g1 = new (string, IEnumerator)[]
            {
                ("card", CardCheck()),
                ("pl census", PlCensus()),
                ("pl off road", PlOffRoad()),
                ("pl ram", PlRam()),
                ("curb chamfered (city)", Curbs("curb chamfered (city)", new[] { new Vector2(0f, 0f), new Vector2(0.22f, 0.11f), new Vector2(0.40f, 0.15f) })),
                ("curb plumb 6 in", Curbs("curb plumb 6 in", new[] { new Vector2(0f, 0f), new Vector2(0.012f, 0.13f), new Vector2(0.045f, 0.15f) })),
                ("curb plumb 9 in", Curbs("curb plumb 9 in", new[] { new Vector2(0f, 0f), new Vector2(0.01f, 0.22f), new Vector2(0.03f, 0.23f) })),
                ("bank toe 45 deg 1 m", Curbs("bank toe 45 deg 1 m", new[] { new Vector2(0f, 0f), new Vector2(1f, 1f), new Vector2(3f, 1.1f) })),
                ("straight road", Straights()),
                ("inside a solid", Inside()),
                ("passing close", Passing()),
                ("hit from behind", Rammed()),
                ("head on", HeadOn()),
                ("dropped", Dropped()),
                ("hard steering", Steering()),
                ("barrier", Barriers()),
                ("put back", PutBack()),
                ("r2 scrape", R2Scrape()),
                ("r2 through", R2Through()),
                ("r2 slope", R2Slope()),
                ("r3 which rule", R3Which()),
                ("r3 banks", R3Banks()),
                ("r3 solids", R3Solids()),
                ("r3 hills", R3Hills()),
                ("r4 ended", R4Ended()),
                ("r4 rail", R4Rail()),
                ("r4 listen", R4Listen()),
                ("r4 tiles", R4Tiles()),
                ("r4 seams", R4Seams()),
                ("r2 cost", R2Cost()),
                ("r2 curb feel", R2Feel()),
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

        static Dictionary<string, List<string>> cardsRead;
        /// <summary>The game's cars (PSX_CURBFLIP_CARDS: the folder CarCard wrote in a running race): the player's or a rival's,
        /// the one whose floor lies highest over its own zero or lowest.</summary>
        static List<string> Cards(bool rival, bool high)
        {
            string key = (rival ? "rival" : "player") + (high ? " high" : " low"); cardsRead ??= new Dictionary<string, List<string>>(); if (cardsRead.TryGetValue(key, out var got)) return got;
            string dir = System.Environment.GetEnvironmentVariable("PSX_CURBFLIP_CARDS"); if (string.IsNullOrEmpty(dir)) throw new System.InvalidOperationException("PSX_CURBFLIP_CARDS: no cards of the game's cars");
            var all = Directory.GetFiles(dir, "game_*.txt").OrderBy(f => f).Select(CarCard.Load).ToList();
            float Floor(List<string> c) { string s = c.First(l => l.StartsWith("collider.BoxCollider=")); var n = s.Substring(s.IndexOf("centre ") + 7).Split(' '); return float.Parse(n[1], CultureInfo.InvariantCulture) - 0.5f * float.Parse(n[5], CultureInfo.InvariantCulture); }
            // (any car of the field may be the player's or a rival's: the card gives the body, the seat gives the driver)
            if (cardsRead.Count == 0) L.AppendLine("  " + CarCard.Head(dir)); got = (high ? all.OrderByDescending(Floor) : all.OrderBy(Floor)).First().Where(l => !l.StartsWith("count.AIDriver")).ToList(); if (rival) got.Insert(0, "count.AIDriver=1");
            L.AppendLine($"  the {key} car: floor {F(Floor(got) * 100f)} cm over its zero, mass {CarCard.Value(got, "rb.mass")} kg, springs {CarCard.Value(got, "CarController.springRateFront")} / {CarCard.Value(got, "CarController.springRateRear")} N/m, floor over the road on the grid {CarCard.Value(got, "stands.floorOverRoad")} m");
            return cardsRead[key] = got;
        }

        /// <summary>The test car beside the card it was made from, standing on a flat road for four seconds.</summary>
        IEnumerator CardCheck()
        {
            var kinds = new[] { (false, true), (false, false), (true, true), (true, false) }; var cars = new List<(string k, List<string> card, GameObject go)>();
            foreach (var (rival, high) in kinds) { float X = laneX; laneX += 30f; Sheet("Roads", new[] { X - 10f, X, X + 10f }, -20f, 20f, 5f, (x, z) => 0f, 8, slide); var p = Car("card", new Vector3(X, 0f, 0f), 0f, 0f, rival, high ? 0.22f : 0.14f, q => 0f); cars.Add(((rival ? "rival" : "player") + (high ? " high" : " low"), Cards(rival, high), p.gameObject)); }
            yield return new WaitForSeconds(4f);
            foreach (var (k, card, go) in cars)
            {
                var d = CarCard.Differ(card, CarCard.Of(go)); var phys = d.Where(s => !s.StartsWith("count.") && !s.StartsWith("CarBody.")).ToList();
                L.AppendLine($"  {k}: {card.Count} lines on the card, {d.Count} differ, {phys.Count} of them of the body, its controller and the physics"); foreach (var s in d) L.AppendLine("      " + (s.Length > 260 ? s.Substring(0, 260) + " ..." : s));
                CarCard.Value(card, "x"); File.WriteAllLines(Path.Combine(Path.GetDirectoryName(Application.dataPath), $"card_test_{k.Replace(' ', '_')}.txt"), CarCard.Of(go));
            }
            foreach (var g in made) if (g != null) Destroy(g); made.Clear(); laneX = 0f; yield return null;
        }

        /// <summary>One car as the builder makes it (BuildOneCar), without its paint: the physics is all here.</summary>
        CurbFlipProbe Car(string name, Vector3 at, float yaw, float mps, bool rival, float bottom, System.Func<Vector3, float> groundY)
        {
            // the game's own car: the card of one that stood on the grid of a running race (CarCard), the higher floor of them
            // or the lower; the mode of its collisions is the player's or a rival's as asked
            var card = Cards(rival, bottom > 0.18f);
            var go = CarCard.Build(name, card, at + Vector3.up * 0.02f, Quaternion.Euler(0f, yaw, 0f), carPhys);
            var rb = go.GetComponent<Rigidbody>(); var box = go.GetComponent<BoxCollider>(); var car = go.GetComponent<CarController>(); var resp = go.GetComponent<CollisionResponder>();
            string twice = CarCard.Doubled(go); if (twice != null) { L.AppendLine("  *** THE TEST CAR IS NOT THE GAME'S: " + twice); CurbFlipCheck.failures++; File.WriteAllText(Path.Combine(Path.GetDirectoryName(Application.dataPath), "PSXRacing_curb_flip.txt"), L.ToString()); CurbFlipCheck.Finish(); throw new System.InvalidOperationException(twice); }
            // (the game's own damage ledger, one that pays nothing: would this hit end the race?)
            resp.Damage = new DamageLedger(car, resp, false, made.Count + 1);
            var p = go.AddComponent<CurbFlipProbe>(); p.book = resp.Damage; p.resp = resp; p.rb = rb; p.car = car; p.groundY = groundY; p.startY = 0f; p.box = box;
            car.SetRolling(mps);
            made.Add(go);
            return p;
        }

        /// <summary>A traffic car as TrafficSystem.Build makes it: a box on a body that is told its speed every step.</summary>
        class Mover : MonoBehaviour { public Rigidbody rb; public Vector3 v; public bool hit; void OnCollisionEnter(Collision c) { if (c.impulse.sqrMagnitude > 1f) hit = true; } void FixedUpdate() { if (!hit) rb.linearVelocity = v; } }
        Mover Traffic(Vector3 at, float yaw, float mps)
        {
            var go = new GameObject("Traffic") { layer = 2 }; go.transform.SetPositionAndRotation(at, Quaternion.Euler(0f, yaw, 0f));
            var box = go.AddComponent<BoxCollider>(); box.center = new Vector3(0f, 0.95f, 0f); box.size = new Vector3(1.8f, 1.1f, 4.6f);
            var rb = go.AddComponent<Rigidbody>(); rb.mass = 1400f; rb.useGravity = false; rb.interpolation = RigidbodyInterpolation.Interpolate;
            rb.collisionDetectionMode = CarController.TrafficSweep;
            var m = go.AddComponent<Mover>(); m.rb = rb; m.v = go.transform.forward * mps; rb.linearVelocity = m.v; made.Add(go);
            return m;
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
                    j.hands?.Invoke(j.p.car, t);
                    if (!j.p.on && t >= j.hold) { j.p.on = true; j.p.startY = Mathf.Min(0.1f, j.p.rb.position.y - j.p.groundY(j.p.rb.position)); }   // (a car let go over a falling road may still be in the air)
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
            Job worst = null;
            foreach (var j in jobs) if (j.p.peak * Ft > failFt && (worst == null || j.p.vyMax > worst.p.vyMax)) worst = j;
            if (worst != null) { L.AppendLine($"  worst: {worst.what} {(worst.rival ? "rival" : "player")} {F(worst.mph, "0")} mph {F(worst.ang, "0")} deg"); L.Append(worst.p.Climb()); }
            foreach (var j in jobs)
            {
                var p = j.p; bool bad = p.peak * Ft > failFt || (p.tilt > 90f && !j.what.StartsWith("on its side")) || p.low < -1.2f;
                if (bad) CurbFlipCheck.failures++;
                L.AppendLine($"  {(bad ? "FAIL" : "ok  ")}{(p.low < -1.2f ? " THROUGH THE GROUND" : "")} {j.what,-44} {(j.rival ? "rival " : "player")} {F(j.mph, "0"),3} mph {F(j.ang, "0"),3} deg: up {F(p.peak * Ft),5} ft, climb {F(p.vyMax * Ft),5} ft/s, tilt {F(p.tilt, "0"),3} deg, air {F(p.airS, "0.00")} s, " +
                             $"slowest {F(p.slowest / Mph, "0"),3} mph, end {F(p.endV.magnitude / Mph, "0"),3} mph, hardest shove up {F(p.shove * Ft)} ft/s by {p.shoveBy} n({F(p.shoveN.x, "0.00")},{F(p.shoveN.y, "0.00")},{F(p.shoveN.z, "0.00")}) at {F(p.shoveAt, "0.00")} s, deepest {F(p.penMax * 100f)} cm, touches {p.touches}, box under the ground {F(p.sink * 100f)} cm");
                if (p.fell != null) L.AppendLine(p.fell);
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
                Table($"  -- body floor {F(bottom * 100f, "0")} cm over the car's own zero", 12f);   // (the 150 mph crest is a real jump of 9.5 ft)
                Clear(); yield return null; yield return null;
            }
        }

        /// <summary>Two cars that pass each other WITHOUT touching: nothing may push either of them.</summary>
        IEnumerator Passing()
        {
            foreach (var (what, v1, v2) in new[] { ("oncoming", 80f, -50f), ("oncoming", 110f, -80f), ("overtaking", 110f, 60f), ("level, drifting apart", 90f, 92f) })
                foreach (float gap in new[] { 0.1f, 0.3f, 0.6f, 1.0f })
                    foreach (var (r1, r2) in new[] { (true, true), (false, true) })
                    {
                        float X = laneX; laneX += 60f;
                        Sheet("Roads", new[] { X - 9f, X - 3f, X, X + 3f, X + 9f }, -40f, 330f, 6f, (x, z) => 0f, 8, slide);
                        float a = v1 * Mph, b = v2 * Mph, meet = v2 < 0f || v1 > v2 + 5f ? 1.2f : 0f;
                        var p = Car("passer", new Vector3(X, 0f, 0f), 0f, a, r1, 0.22f, q => 0f);
                        var o = Car("other", new Vector3(X - 1.72f - gap, 0f, (a - b) * meet), v2 < 0f ? 180f : 0f, Mathf.Abs(b), r2, 0.22f, q => 0f);
                        jobs.Add(new Job { what = what + " " + F(Mathf.Abs(v2), "0") + " mph, gap " + F(gap * 39.37f, "0") + " in", p = p, mph = v1, rival = r1, hold = 0.25f });
                        jobs.Add(new Job { what = "   the other one", p = o, mph = Mathf.Abs(v2), rival = r2, hold = 0.25f });
                    }
            foreach (bool rival in new[] { false, true })
                foreach (var (v1, v2) in new[] { (60f, -45f), (90f, -60f), (120f, -70f), (110f, 45f) })
                    foreach (float gap in new[] { 0.1f, 0.3f, 0.6f, 1.0f })
                    {
                        float X = laneX; laneX += 60f;
                        Sheet("Roads", new[] { X - 9f, X - 3f, X, X + 3f, X + 9f }, -40f, 330f, 6f, (x, z) => 0f, 8, slide);
                        float a = v1 * Mph, b = v2 * Mph;
                        var p = Car("passer", new Vector3(X, 0f, 0f), 0f, a, rival, 0.22f, q => 0f);
                        Traffic(new Vector3(X - 1.76f - gap, 0f, (a - b) * 1.2f), b < 0f ? 180f : 0f, Mathf.Abs(b));
                        jobs.Add(new Job { what = "traffic at " + F(v2, "0") + " mph, gap " + F(gap * 39.37f, "0") + " in", p = p, mph = v1, rival = rival, hold = 0.25f });
                    }
            yield return Drive(2.6f);
            foreach (var j in jobs) if (j.p.touches > 0 || j.p.dvMax > 1.5f) { CurbFlipCheck.failures++; L.AppendLine($"  FAIL PUSHED WITHOUT A TOUCH {j.what}: {F(j.p.dvMax * Ft)} ft/s in one step, touches {j.p.touches}"); }
            Table("  -- nobody touches anybody", 1f);
            Clear(); yield return null;
        }

        /// <summary>The sweep must still catch what IS hit: head-on and from behind, a car and a traffic car, no passing through.</summary>
        IEnumerator HeadOn()
        {
            foreach (bool rival in new[] { false, true })
                foreach (var (v1, v2) in new[] { (60f, -45f), (90f, -60f), (120f, -70f), (150f, -80f), (90f, 45f), (150f, 45f), (120f, 0f) })
                    foreach (float off in new[] { 0f, 0.9f, 1.5f })
                    {
                        float X = laneX; laneX += 60f;
                        Sheet("Roads", new[] { X - 29f, X - 3f, X, X + 3f, X + 29f }, -40f, 330f, 6f, (x, z) => 0f, 8, slide);
                        float a = v1 * Mph, b = v2 * Mph;
                        var p = Car("driver", new Vector3(X, 0f, 0f), 0f, a, rival, 0.22f, q => 0f);
                        Traffic(new Vector3(X - off, 0f, (a - b) * 0.9f + 4.5f), b < 0f ? 180f : 0f, Mathf.Abs(b));
                        jobs.Add(new Job { what = "traffic at " + F(v2, "0") + " mph, " + F(off * 39.37f, "0") + " in off centre", p = p, mph = v1, rival = rival, hold = 0.25f });
                    }
            yield return Drive(2.6f);
            foreach (var j in jobs) if (j.p.touches == 0) { CurbFlipCheck.failures++; L.AppendLine($"  FAIL WENT THROUGH {j.what} at {F(j.mph, "0")} mph"); }
            Table("  -- every one of these must touch", 8f);
            Clear(); yield return null;
        }

        /// <summary>Hard landings on flat road: how deep the box goes in, how it comes back up (the chin rule must not make them soft).</summary>
        IEnumerator Dropped()
        {
            foreach (float bottom in new[] { 0.22f, 0.14f })
                foreach (float pitch in new[] { 0f, 8f, -8f })
                    foreach (float mph in new[] { 0f, 80f })
                        foreach (float h in new[] { 0.5f, 1f, 1.5f, 3f })
                        {
                            float X = laneX; laneX += 60f;
                            Sheet("Roads", new[] { X - 29f, X - 3f, X, X + 3f, X + 29f }, -40f, 330f, 6f, (x, z) => 0f, 8, slide);
                            var p = Car("drop", new Vector3(X, h, 0f), 0f, 0f, false, bottom, q => 0f);
                            p.transform.rotation = Quaternion.Euler(pitch, 0f, 0f); p.rb.rotation = p.transform.rotation; p.rb.linearVelocity = new Vector3(0f, 0f, mph * Mph);
                            jobs.Add(new Job { what = "drop " + F(h) + " m, nose " + (pitch > 0f ? "down" : pitch < 0f ? "up" : "level") + ", floor " + F(bottom * 39.37f, "0") + " in", p = p, mph = mph, hold = 0f });
                        }
            yield return Drive(2.5f);
            foreach (var j in jobs) j.p.low = 0f;
            foreach (var j in jobs) L.AppendLine($"  drop {j.what,-40} {F(j.mph, "0")} mph: came down {F(j.p.dropV * Ft)} ft/s, box under the road {F(j.p.sink * 100f)} cm, back up {F(j.p.vyBack * Ft)} ft/s, hardest step {F(j.p.dvMax * Ft)} ft/s");
            Table("  -- let go over a flat road", 12f);
            Clear(); yield return null;
        }

        /// <summary>What the rules must leave alone: a Jersey barrier and a rock face, scraped along and driven into. Per
        /// car: how far its lower edge gets in past the foot of the wall, and the speed it keeps.</summary>
        IEnumerator Barriers()
        {
            foreach (var (what, prof) in new[]
            {
                ("jersey barrier", new[] { new Vector2(0f, 0f), new Vector2(0.004f, 0.075f), new Vector2(0.18f, 0.33f), new Vector2(0.23f, 0.81f), new Vector2(0.38f, 0.812f) }),
                ("rock face 70 deg", new[] { new Vector2(0f, 0f), new Vector2(1.1f, 3f), new Vector2(4f, 3.2f) }),
            })
            {
                foreach (float bottom in new[] { 0.22f, 0.14f })
                    foreach (bool rival in new[] { false, true })
                        foreach (float mph in new[] { 40f, 60f, 90f, 120f })
                            foreach (float a in new[] { 1f, 3f, 8f, 20f, 45f })
                            {
                                float X = laneX; laneX += 90f;
                                Sheet("Roads", new[] { X - 40f, X - 20f, X - 7f, X }, -80f, 330f, 6f, (x, z) => 0f, 8, slide);
                                var xs = new float[prof.Length]; for (int i = 0; i < xs.Length; i++) xs[i] = X + prof[i].x;
                                var pr = prof; Sheet("WallColl", xs, -80f, 330f, 6f, (x, z) => pr[System.Array.IndexOf(xs, x)].y, 9, wallPhys);
                                Vector3 dir = Quaternion.Euler(0f, a, 0f) * Vector3.forward;
                                // its front corner reaches the wall 0.4 s after the start
                                float need = mph * Mph * 0.4f * dir.x + 2.2f * dir.x + 0.86f * dir.z + 0.05f;
                                var p = Car(what, new Vector3(X - need, 0f, 0f), a, mph * Mph, rival, bottom, q => 0f); p.wallX = X;
                                jobs.Add(new Job { what = what + ", floor " + F(bottom * 39.37f, "0") + " in", p = p, mph = mph, ang = a, rival = rival, hold = 0.25f });
                            }
                yield return Drive(2.4f);
                foreach (var j in jobs) L.AppendLine($"  wall {j.what,-32} {(j.rival ? "rival " : "player")} {F(j.mph, "0"),3} mph {F(j.ang, "0"),2} deg: in past the foot {F(j.p.reach * 100f, "0"),3} cm, keeps {F(j.p.endV.magnitude / Mph, "0"),3} mph, slowest {F(j.p.slowest / Mph, "0"),3} mph, hardest step {F(j.p.dvMax * Ft, "0")} ft/s");
                Table("  -- " + what, 3f);
                Clear(); yield return null; yield return null;
            }
        }

        static void Row(bool ok, string what) { if (!ok) CurbFlipCheck.failures++; L.AppendLine("  " + (ok ? "ok   " : "FAIL ") + what); }

        /// <summary>His "death" of 12-24: a car that falls 100 m and is put back on the road has not landed; and a car
        /// under the ground is known for what it is, a car in a jump is not.</summary>
        IEnumerator PutBack()
        {
            Sheet("Roads", new[] { -20f, -7f, 0f, 7f, 20f }, -60f, 60f, 6f, (x, z) => 0f, 8, slide);
            var p = Car("faller", new Vector3(0f, -4f, 0f), 0f, 0f, false, 0.22f, q => 0f); p.rb.linearVelocity = Vector3.zero;
            var real = Car("lander", new Vector3(10f, 12f, 0f), 0f, 0f, false, 0.22f, q => 0f); real.rb.linearVelocity = Vector3.zero;
            var A = new DamageLedger(p.car, p.GetComponent<CollisionResponder>(), false, 1); p.GetComponent<CollisionResponder>().Damage = A;
            var B = new DamageLedger(real.car, real.GetComponent<CollisionResponder>(), false, 1); real.GetComponent<CollisionResponder>().Damage = B;
            var sr = new GameObject("Recovery"); made.Add(sr); sr.SetActive(false); var r = sr.AddComponent<StuckRecovery>();
            var carF = typeof(StuckRecovery).GetField("car", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);
            var hole = typeof(StuckRecovery).GetMethod("ThroughTheGround", BindingFlags.Instance | BindingFlags.NonPublic);
            bool found = false, jumpCalled = false; float at = -1f, t = 0f;
            carF.SetValue(r, p.car);
            while (t < 4.4f) { yield return new WaitForFixedUpdate(); t += Time.fixedDeltaTime; if (!found && (bool)hole.Invoke(r, null)) { found = true; at = t; } }
            Row(found && at < 1.5f, $"a car under the road is found in {F(at, "0.00")} s, {F(-p.rb.position.y)} m down, falling at {F(-p.rb.linearVelocity.y)} m/s by now");
            float fell = -p.rb.linearVelocity.y;
            p.car.TeleportTo(new Vector3(0f, 0.05f, 0f), Quaternion.identity);
            var jump = Car("jumper", new Vector3(-10f, 8f, 0f), 0f, 0f, false, 0.22f, q => 0f); carF.SetValue(r, jump.car);
            for (t = 0f; t < 2f; t += Time.fixedDeltaTime) { yield return new WaitForFixedUpdate(); jumpCalled |= (bool)hole.Invoke(r, null); }
            Row(!jumpCalled, "a car in a jump of 8 m is not taken for one under the ground");
            float worst = 0f; foreach (var i in A.incidents) worst = Mathf.Max(worst, i.dv);
            Row(worst < 3f, $"put back after falling at {F(fell)} m/s: hardest hit booked {F(worst)} m/s (his log had 44.8)");
            float landed = 0f; foreach (var i in B.incidents) landed = Mathf.Max(landed, i.dv);
            Row(landed > 6f, $"a real fall of 12 m is still booked: {F(landed)} m/s");
            Clear(); yield return null;
        }

        /// <summary>His crash of 12-24: a slow car hit from behind at up to 110 mph, on the ground, beside a bank or a wall.</summary>
        IEnumerator Rammed()
        {
            foreach (string side in new[] { "open ground", "wall beside", "bank beside", "on its side" })
                foreach (float mph in new[] { 50f, 80f, 110f })
                    foreach (float off in new[] { 0f, 0.6f, 1.2f })
                        foreach (bool rival in new[] { false, true })
                        {
                            float X = laneX; laneX += 160f; string s = side;
                            float Y(float x) => s == "bank beside" ? Mathf.Clamp(x - X - 1.4f, 0f, 6f) * 0.9f : 0f;
                            var xs = new List<float> { X - 60f, X - 30f, X - 10f, X - 3f, X, X + 1.4f, X + 4f, X + 7.4f, X + 20f, X + 60f };
                            Sheet("Ground", xs.ToArray(), -90f, 190f, 5f, (x, z) => Y(x), 0, slide);
                            if (side == "wall beside") { var w = new GameObject("WallColl") { layer = 9 }; var bc = w.AddComponent<BoxCollider>(); bc.size = new Vector3(0.4f, 1.1f, 280f); w.transform.position = new Vector3(X + 1.3f, 0.55f, 50f); bc.sharedMaterial = wallPhys; made.Add(w); }
                            var p = Car("slow", new Vector3(X, side == "on its side" ? 1.0f : 0f, 0f), 0f, 4f, false, 0.22f, q => Y(q.x));
                            if (side == "on its side") { p.transform.rotation = Quaternion.Euler(0f, 0f, 90f); p.rb.rotation = p.transform.rotation; }
                            var o = Car("ram", new Vector3(X - off, 0f, -mph * Mph * 0.6f - 4.4f), 0f, mph * Mph, rival, 0.22f, q => Y(q.x));
                            jobs.Add(new Job { what = side + ", hit " + F(off * 39.37f, "0") + " in off centre", p = p, mph = 9f, ang = mph, hold = 0.1f });
                            jobs.Add(new Job { what = "   the car that hit it", p = o, mph = mph, rival = rival, hold = 0.1f });
                        }
            yield return Drive(4f);
            Table("  -- (deg column = the speed of the car behind, mph)", 12f);
            Clear(); yield return null;
        }

        /// <summary>Nothing but the driver's hands: full lock one way and the other, a handbrake flick, and the same over a road edge 5 in proud of the ground.</summary>
        IEnumerator Steering()
        {
            foreach (bool edge in new[] { false, true })
            {
                foreach (string how in new[] { "swerve left-right", "full lock held", "handbrake flick" })
                    foreach (float bottom in new[] { 0.22f, 0.14f })
                        foreach (bool rival in new[] { false, true })
                            foreach (float mph in new[] { 40f, 60f, 80f, 110f })
                            {
                                float X = laneX; laneX += 330f; string h = how;
                                float Y(float x) => edge && Mathf.Abs(x - X) > 5f ? -0.13f : 0f;
                                Sheet("Roads", edge ? new[] { X - 5f, X, X + 5f } : new[] { X - 150f, X - 60f, X - 5f, X, X + 5f, X + 60f, X + 150f }, -60f, 260f, 5f, (x, z) => 0f, 8, slide);
                                if (edge) Sheet("Ground", new[] { X - 150f, X - 60f, X - 20f, X - 5f, X, X + 5f, X + 20f, X + 60f, X + 150f }, -60f, 260f, 5f, (x, z) => -0.13f, 0, slide);
                                var p = Car(how, new Vector3(X, 0f, 0f), 0f, mph * Mph, rival, bottom, q => Y(q.x));
                                jobs.Add(new Job { what = how + (edge ? " over a 5 in road edge" : " on the flat") + ", floor " + F(bottom * 39.37f, "0") + " in", p = p, mph = mph, rival = rival, hold = 0.25f,
                                    hands = (c, t) => { float w = t - 0.3f; c.steerInput = w < 0f ? 0f : h[0] == 's' ? (Mathf.Repeat(w, 1.4f) < 0.7f ? 1f : -1f) : 1f; c.handbrakeInput = h[0] == 'h' && w > 0.1f && w < 0.7f; if (h[0] == 'h' && w > 1.2f) c.steerInput = -1f; } });
                            }
                yield return Drive(4f);
                Table(edge ? "  -- a road 10 m wide, 5 in over the ground beside it" : "  -- flat road", 3f);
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
