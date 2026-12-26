using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using UnityEditor;
using UnityEngine;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// THE CAR CARD (physics-1225). What a car is made of, as text, one value a line: how many of each component, the body, its
    /// colliders, every simple field of its controller, body and responder, how high it stands, and the physics settings of
    /// the scene. Written of a car in a RUNNING RACE of the game (PSX_CARCARD=folder: every car, once it stands on the grid)
    /// and of the curb-and-flip check's test car, so the two can be laid side by side. (A test car with two controllers
    /// had been measured for five hours before anybody counted.)
    /// </summary>
    [InitializeOnLoad]
    public static class CarCard
    {
        const BindingFlags All = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
        static readonly System.Type[] Read = { typeof(CarController), typeof(CarBody), typeof(CollisionResponder), typeof(StuckRecovery), typeof(AIDriver) };

        static CarCard()
        {
            if (!string.IsNullOrEmpty(System.Environment.GetEnvironmentVariable("PSX_CARCARD"))) EditorApplication.update += Watch;
        }

        static float since = -1f; static bool done;
        static void Watch()
        {
            if (done || !EditorApplication.isPlaying) return;
            var cars = Object.FindObjectsByType<CarController>(FindObjectsInactive.Exclude);
            if (cars.Length < 2) { since = -1f; return; }
            if (since < 0f) { since = Time.time; return; }
            if (Time.time - since < 2f || cars.Any(c => c.Body.linearVelocity.magnitude > 0.3f) && Time.time - since < 6f) return;
            done = true; string dir = System.Environment.GetEnvironmentVariable("PSX_CARCARD"); Directory.CreateDirectory(dir);
            var sc = UnityEngine.SceneManagement.SceneManager.GetActiveScene(); string sf = sc.path, from = $"{Path.GetFileName(sf)} of {(File.Exists(sf) ? File.GetLastWriteTime(sf).ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture) : "?")} in {Path.GetFileName(Path.GetDirectoryName(Application.dataPath))}, a running race";
            foreach (var c in cars) File.WriteAllLines(Path.Combine(dir, $"game_{(c.GetComponent<AIDriver>() != null ? "rival" : "player")}_{new string(c.name.Where(char.IsLetterOrDigit).ToArray())}.txt"), Of(c.gameObject).Prepend("card.date=" + System.DateTime.Now.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture)).Prepend("card.from=" + from));
            Debug.Log($"[CARCARD] {cars.Length} cars written to {dir}");
        }

        /// <summary>What must be there once at most; null when all is well.</summary>
        public static string Doubled(GameObject root)
        {
            var bad = new List<string>();
            void Once<T>() where T : Component { int n = root.GetComponentsInChildren<T>(true).Length; if (n > 1) bad.Add($"{n} {typeof(T).Name}"); }
            Once<CarController>(); Once<CarBody>(); Once<CollisionResponder>(); Once<CollisionAudio>(); Once<Rigidbody>(); Once<AIDriver>(); Once<StuckRecovery>(); Once<AudioListener>();
            int w = root.GetComponentsInChildren<WheelCollider>(true).Length; if (w > 0) bad.Add($"{w} WheelCollider");
            if (root.GetComponentsInChildren<CarController>(true).Length == 0) bad.Add("no CarController");
            int solid = root.GetComponentsInChildren<Collider>(true).Count(c => !c.isTrigger); if (solid != 1) bad.Add($"{solid} solid colliders");
            return bad.Count == 0 ? null : string.Join(", ", bad);
        }

        static string N(float f) => f.ToString("0.#####", CultureInfo.InvariantCulture);
        static string V(Vector3 v) => $"{N(v.x)} {N(v.y)} {N(v.z)}";
        static string Say(object o)
        {
            switch (o)
            {
                case null: return "-";
                case float f: return N(f);
                case bool b: return b ? "true" : "false";
                case int i: return i.ToString(CultureInfo.InvariantCulture);
                case System.Enum e: return e.ToString();
                case Vector2 v: return $"{N(v.x)} {N(v.y)}";
                case Vector3 v: return V(v);
                case Quaternion q: return $"{N(q.x)} {N(q.y)} {N(q.z)} {N(q.w)}";
                case float[] a: return string.Join(" ", a.Select(N));
                case bool[] a: return string.Join(" ", a.Select(b => b ? "true" : "false"));
                case int[] a: return string.Join(" ", a);
                case Vector3[] a: return string.Join(" | ", a.Select(V));
                case AnimationCurve c: return string.Join(" | ", c.keys.Select(k => $"{N(k.time)} {N(k.value)} {N(k.inTangent)} {N(k.outTangent)}"));
                default: return null;   // (nothing simple: not on the card)
            }
        }

        public static List<string> Of(GameObject root)
        {
            var l = new List<string>(); var rb = root.GetComponent<Rigidbody>(); var car = root.GetComponent<CarController>();
            foreach (var g in root.GetComponentsInChildren<Component>(true).Where(c => c != null).GroupBy(c => c.GetType().Name).OrderBy(g => g.Key)) l.Add($"count.{g.Key}={g.Count()}");
            l.Add("layer=" + root.layer);
            l.Add("rb.mass=" + N(rb.mass)); l.Add("rb.inertia=" + V(rb.inertiaTensor)); l.Add("rb.inertiaRotation=" + Say(rb.inertiaTensorRotation)); l.Add("rb.centre=" + V(rb.centerOfMass));
            l.Add("rb.drag=" + N(rb.linearDamping)); l.Add("rb.angularDrag=" + N(rb.angularDamping)); l.Add("rb.maxAngular=" + N(rb.maxAngularVelocity)); l.Add("rb.maxDepenetration=" + N(rb.maxDepenetrationVelocity));
            l.Add("rb.iterations=" + rb.solverIterations + " " + rb.solverVelocityIterations); l.Add("rb.mode=" + rb.collisionDetectionMode); l.Add("rb.interpolation=" + rb.interpolation); l.Add("rb.gravity=" + Say(rb.useGravity)); l.Add("rb.constraints=" + rb.constraints);
            foreach (var c in root.GetComponentsInChildren<Collider>(true))
            {
                var m = c.sharedMaterial; string pm = m == null ? "none" : $"{N(m.dynamicFriction)} {N(m.staticFriction)} {N(m.bounciness)} {m.frictionCombine} {m.bounceCombine}";
                l.Add($"collider.{c.GetType().Name}{(c.isTrigger ? ".trigger" : "")}={(c is BoxCollider b ? $"centre {V(b.center)} size {V(b.size)}" : "")} material {pm} offset {N(c.contactOffset)} modify {Say(c.hasModifiableContacts)} layer {c.gameObject.layer}");
            }
            if (car != null && car.wheelHubs != null) for (int i = 0; i < car.wheelHubs.Length; i++) if (car.wheelHubs[i] != null) l.Add($"hub.{i}={V(car.wheelHubs[i].localPosition)}");
            foreach (var t in Read)
            {
                var o = root.GetComponent(t); if (o == null) continue;
                foreach (var f in Fields(t)) { string s = Say(f.GetValue(o)); if (s != null) l.Add($"{t.Name}.{f.Name}={s}"); }
            }
            // how it stands: the floor of its box over the road, and what each wheel carries
            var box = root.GetComponentsInChildren<BoxCollider>(true).FirstOrDefault(b => !b.isTrigger);
            if (box != null)
            {
                Vector3 floor = root.transform.TransformPoint(box.center - Vector3.up * box.size.y * 0.5f);
                l.Add("stands.floorOverRoad=" + (Physics.Raycast(floor + Vector3.up * 0.3f, Vector3.down, out var h, 3f, ~((1 << 2) | (1 << 9)), QueryTriggerInteraction.Ignore) ? N(floor.y - h.point.y) : "no ground"));
                l.Add("stands.carZeroOverRoad=" + (Physics.Raycast(root.transform.position + Vector3.up * 0.5f, Vector3.down, out h, 3f, ~((1 << 2) | (1 << 9)), QueryTriggerInteraction.Ignore) ? N(root.transform.position.y - h.point.y) : "no ground"));
            }
            l.Add("stands.speed=" + N(rb.linearVelocity.magnitude));
            l.Add("physics.step=" + N(Time.fixedDeltaTime)); l.Add("physics.gravity=" + V(Physics.gravity)); l.Add("physics.contactOffset=" + N(Physics.defaultContactOffset)); l.Add("physics.bounceThreshold=" + N(Physics.bounceThreshold));
            l.Add("physics.maxDepenetration=" + N(Physics.defaultMaxDepenetrationVelocity)); l.Add("physics.iterations=" + Physics.defaultSolverIterations + " " + Physics.defaultSolverVelocityIterations); l.Add("physics.maxAngular=" + N(Physics.defaultMaxAngularSpeed));
            l.Add("physics.backfaces=" + Say(Physics.queriesHitBackfaces)); l.Add("physics.reuse=" + Say(Physics.reuseCollisionCallbacks)); l.Add("physics.patchFriction=" + Say(Physics.improvedPatchFriction)); l.Add("physics.autoSync=" + Say(Physics.autoSyncTransforms));
            l.Add("physics.ignore=" + string.Join(" ", from a in Enumerable.Range(0, 32) from b in Enumerable.Range(a, 32 - a) where Physics.GetIgnoreLayerCollision(a, b) select a + "-" + b));
            return l;
        }

        static IEnumerable<FieldInfo> Fields(System.Type t) => t.GetFields(All).Where(f => !f.Name.Contains("k__BackingField") || true).OrderBy(f => f.Name, System.StringComparer.Ordinal);
        static bool Stored(FieldInfo f) => !f.IsInitOnly && !f.IsNotSerialized && (f.IsPublic || f.GetCustomAttribute<SerializeField>() != null);

        /// <summary>The set-up of the game's car (what a scene stores and the race writes: public or serialised fields) put on another.</summary>
        public static void Put(Component to, IEnumerable<string> card)
        {
            var t = to.GetType(); string head = t.Name + ".";
            foreach (var line in card)
            {
                if (!line.StartsWith(head)) continue; int e = line.IndexOf('='); var f = t.GetField(line.Substring(head.Length, e - head.Length), All); string v = line.Substring(e + 1);
                if (f == null || !Stored(f) || v == "-") continue; float P(string s) => float.Parse(s, CultureInfo.InvariantCulture); float[] Many(string s) => s.Split(new[] { ' ' }, System.StringSplitOptions.RemoveEmptyEntries).Select(P).ToArray();
                Vector3 V3(string s) { var a = Many(s); return new Vector3(a[0], a[1], a[2]); }
                if (f.FieldType == typeof(float)) f.SetValue(to, P(v));
                else if (f.FieldType == typeof(int)) f.SetValue(to, int.Parse(v, CultureInfo.InvariantCulture));
                else if (f.FieldType == typeof(bool)) f.SetValue(to, v == "true");
                else if (f.FieldType.IsEnum) f.SetValue(to, System.Enum.Parse(f.FieldType, v));
                else if (f.FieldType == typeof(Vector3)) f.SetValue(to, V3(v));
                else if (f.FieldType == typeof(Vector2)) { var a = Many(v); f.SetValue(to, new Vector2(a[0], a[1])); }
                else if (f.FieldType == typeof(float[])) f.SetValue(to, Many(v));
                else if (f.FieldType == typeof(Vector3[])) f.SetValue(to, v.Length == 0 ? new Vector3[0] : v.Split('|').Select(V3).ToArray());
                else if (f.FieldType == typeof(AnimationCurve)) f.SetValue(to, new AnimationCurve(v.Split('|').Select(Many).Where(a => a.Length == 4).Select(a => new Keyframe(a[0], a[1], a[2], a[3])).ToArray()));
            }
        }

        /// <summary>A car with the game's own set-up and nothing to look at: the builder's order (PSXRacingBuilder.BuildOneCar),
        /// the values of a card, no model, no sound, no lights. Checked against the card by Differ.</summary>
        public static GameObject Build(string name, List<string> card, Vector3 at, Quaternion rot, PhysicsMaterial pm)
        {
            float[] Many(string s) => s.Split(new[] { ' ' }, System.StringSplitOptions.RemoveEmptyEntries).Select(x => float.Parse(x, CultureInfo.InvariantCulture)).ToArray();
            Vector3 V3(string s) { var a = Many(s); return new Vector3(a[0], a[1], a[2]); }
            var go = new GameObject(name) { layer = int.Parse(Value(card, "layer")) }; go.SetActive(false); go.transform.SetPositionAndRotation(at, rot);
            var rb = go.AddComponent<Rigidbody>(); rb.mass = Many(Value(card, "rb.mass"))[0]; rb.interpolation = (RigidbodyInterpolation)System.Enum.Parse(typeof(RigidbodyInterpolation), Value(card, "rb.interpolation"));
            rb.collisionDetectionMode = Value(card, "count.AIDriver") != null ? CollisionDetectionMode.ContinuousSpeculative : CollisionDetectionMode.ContinuousDynamic;   // (as the builder bakes it; the controller changes it as it drives)
            string solid = card.First(l => l.StartsWith("collider.BoxCollider=")); int c = solid.IndexOf("centre ") + 7, s0 = solid.IndexOf(" size "), m = solid.IndexOf(" material ");
            var box = go.AddComponent<BoxCollider>(); box.center = V3(solid.Substring(c, s0 - c)); box.size = V3(solid.Substring(s0 + 6, m - s0 - 6)); 
            // (its friction and bounce as the card has them; pm only for a card without)
            var f = solid.Substring(m + 10).Split(' '); box.sharedMaterial = f[0] == "none" ? pm : new PhysicsMaterial("CarPhys") { dynamicFriction = Many(f[0])[0], staticFriction = Many(f[1])[0], bounciness = Many(f[2])[0], frictionCombine = (PhysicsMaterialCombine)System.Enum.Parse(typeof(PhysicsMaterialCombine), f[3]), bounceCombine = (PhysicsMaterialCombine)System.Enum.Parse(typeof(PhysicsMaterialCombine), f[4]) };
            var car = go.AddComponent<CarController>(); Put(car, card);
            // the card was taken on the grid, with a foot on the brake (0.3 to 0.4) and the player's handbrake up: every test car drove
            // like that until 09:35 on 12-25. The pedals are the test's, not the card's.
            car.throttleInput = car.brakeInput = car.steerInput = 0f; car.handbrakeInput = false;
            var hubs = new Transform[4]; for (int i = 0; i < 4; i++) { hubs[i] = new GameObject("Hub" + i).transform; hubs[i].SetParent(go.transform, false); hubs[i].localPosition = V3(Value(card, "hub." + i)); }
            car.wheelHubs = hubs; car.wheelMeshes = hubs.Select(h => { var t = new GameObject("Spin").transform; t.SetParent(h, false); return t; }).ToArray();
            var shell = go.AddComponent<CarBody>(); shell.car = car; shell.box = box; Put(shell, card); shell.applyGeometry = false;
            string hub = Value(card, "CarBody.hubMax"); var hf = typeof(CarBody).GetField("hubMax", All); if (hf != null && hub != null && hub != "-") hf.SetValue(shell, Many(hub));
            var r = go.AddComponent<CollisionResponder>(); Put(r, card);
            if (Value(card, "count.AIDriver") != null) { var ai = go.AddComponent<AIDriver>(); ai.enabled = false; }   // (a rival, without its head: the hands are the test's)
            go.SetActive(true); return go;
        }

        /// <summary>A card from its file, for a test car. REFUSED when its handling is not the game's: from 07:45 to 15:40 on 2026-12-25 every
        /// test car drove with side damping 4.5, downforce 0.35 and front brakes 0.6, because the race its card was read from
        /// ran on a stage file of August. A card that differs on purpose names its reason in PSX_CARD_REASON.</summary>
        public static List<string> Load(string file)
        {
            var card = File.ReadAllLines(file).ToList(); var bad = new List<string>();
            void Same(string key, float want) { string v = Value(card, "CarController." + key); if (v == null || !float.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out float f) || Mathf.Abs(f - want) > 0.0005f) bad.Add($"{key} {v ?? "missing"}, the game has {N(want)}"); }
            Same("lateralDampGrip", CarController.DefaultLateralDampGrip); Same("lateralDampMaxG", CarController.DefaultLateralDampMaxG);
            Same("downforceWeightFractionAtVmax", CarController.DefaultDownforceWeightFraction); Same("brakeFrontShare", CarController.DefaultBrakeFrontShare);
            string scrape = Value(card, "CollisionResponder.maxScrapeDecel"); if (scrape != "4") bad.Add($"maxScrapeDecel {scrape ?? "missing"}, the game has 4 (CollisionResponder)");   // (the August stages carry 6.5: seen only when a new race's cards were laid beside them)
            if (Value(card, "card.from") == null) bad.Add("no word of the stage it was read from");
            string why = System.Environment.GetEnvironmentVariable("PSX_CARD_REASON");
            if (bad.Count > 0 && string.IsNullOrEmpty(why)) throw new System.InvalidOperationException($"CARD REFUSED, {Path.GetFileName(file)}: {string.Join("; ", bad)}. (PSX_CARD_REASON names why, if it is meant so)");
            return card;
        }

        /// <summary>For the head of every report: where the cards come from and the three values the cars drive with.</summary>
        public static string Head(string dir)
        {
            var all = Directory.GetFiles(dir, "game_*.txt").OrderBy(f => f).Select(Load).ToList(); string Of1(string key) => string.Join("/", all.Select(c => Value(c, key) ?? "?").Distinct()); string why = System.Environment.GetEnvironmentVariable("PSX_CARD_REASON");
            return $"cars: side damping {Of1("CarController.lateralDampGrip")} (at most {Of1("CarController.lateralDampMaxG")} g), downforce share {Of1("CarController.downforceWeightFractionAtVmax")}, front brake share {Of1("CarController.brakeFrontShare")}; cards from {Of1("card.from")}, {Of1("card.date")}" + (string.IsNullOrEmpty(why) ? "" : "; REASON: " + why);
        }

        public static string Value(IEnumerable<string> card, string key) { foreach (var l in card) if (l.StartsWith(key + "=")) return l.Substring(key.Length + 1); return null; }

        /// <summary>The lines in which two cards differ (numbers by more than the given share).</summary>
        public static List<string> Differ(List<string> game, List<string> test, float share = 0.01f)
        {
            Dictionary<string, string> D(List<string> l) { var d = new Dictionary<string, string>(); foreach (var s in l) { if (s.StartsWith("card.")) continue; int e = s.IndexOf('='); if (e > 0) d[s.Substring(0, e)] = s.Substring(e + 1); } return d; }
            var a = D(game); var b = D(test); var o = new List<string>();
            foreach (var k in a.Keys.Union(b.Keys).OrderBy(k => k, System.StringComparer.Ordinal))
            {
                a.TryGetValue(k, out string x); b.TryGetValue(k, out string y); if (x == y) continue;
                if (x != null && y != null)
                {
                    var p = x.Split(' '); var q = y.Split(' ');
                    if (p.Length == q.Length && p.Zip(q, (s, t) => s == t || float.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out float f) && float.TryParse(t, NumberStyles.Float, CultureInfo.InvariantCulture, out float g) && Mathf.Abs(f - g) <= Mathf.Max(0.002f, share * Mathf.Max(Mathf.Abs(f), Mathf.Abs(g)))).All(ok => ok)) continue;
                }
                o.Add($"{k}: game {x ?? "nothing"}, test {y ?? "nothing"}");
            }
            return o;
        }
    }
}
