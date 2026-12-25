using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// CURBS AND FLIPS, ROUND 2 (physics-1225): what the cures must NOT do, OLD and NEW rules in one run (all rows of one
    /// table are driven twice, first with every rule of physics-1225 off, then with all of them on).
    ///   r2 scrape     along and into a Jersey barrier and a rock face: no launch, no sticking, the speed loss of before
    ///   r2 through    150 mph into a barrier, a guardrail, a trunk, a parked car, another car: nothing is passed through
    ///   r2 cost       ms a physics step with 8 rivals and 60 traffic cars
    ///   r2 curb feel  the city's own curb and a 4 in median nose: a curb is still a curb
    /// Each case runs from several starts a fraction of a step apart: what a wheel's ray or a sweep meets depends on that.
    /// </summary>
    public partial class CurbFlipRunner
    {
        static void Rules(bool on)
        {
            CarController.RivalSweep = CarController.StopFaces = DamageLedger.LateOpen = DamageRules.FailNeedsPush = DamageRules.RailOn = on;
            GhostContactFilter.OutOfSolidCap = GhostContactFilter.ChinRule = GhostContactFilter.BankRule = GhostContactFilter.BuiltRule = GhostContactFilter.FloorRule = CarFlight.NetOn = on;
        }

        class Sum { public List<CurbFlipProbe> n = new List<CurbFlipProbe>(); }
        static float Med(IEnumerable<float> v) { var a = v.OrderBy(x => x).ToArray(); return a.Length == 0 ? 0f : a[a.Length / 2]; }

        /// <summary>A closed solid with the given outline (across, up), counter-clockwise, laid along an axis.</summary>
        GameObject Prism(string name, Vector2[] o, Vector3 at, Vector3 across, Vector3 along, float half, int layer, PhysicsMaterial pm)
        {
            var v = new List<Vector3>(); var t = new List<int>(); int n = o.Length;
            Vector3 P(int i, float s) => at + across * o[i].x + Vector3.up * o[i].y + along * s;
            int pieces = Mathf.Max(1, Mathf.RoundToInt(half / 5f)); float hand = Vector3.Dot(Vector3.Cross(across, Vector3.up), along);
            void Tri(int a, int b, int c) { if (hand > 0f) { t.Add(a); t.Add(c); t.Add(b); } else { t.Add(a); t.Add(b); t.Add(c); } }
            for (int i = 0; i < n; i++)
                for (int k = 0; k < pieces; k++)
                {
                    float s0 = Mathf.Lerp(-half, half, k / (float)pieces), s1 = Mathf.Lerp(-half, half, (k + 1) / (float)pieces);
                    int b = v.Count, j = (i + 1) % n; v.Add(P(i, s0)); v.Add(P(j, s0)); v.Add(P(j, s1)); v.Add(P(i, s1));
                    Tri(b, b + 1, b + 2); Tri(b, b + 2, b + 3);
                }
            // outward, whatever the axes: the first face looks away from the outline's middle
            Vector3 mid = Vector3.zero; foreach (var q in v) mid += q; mid /= v.Count;
            Vector3 nn = Vector3.Cross(v[t[1]] - v[t[0]], v[t[2]] - v[t[0]]); Vector3 face = (v[0] + v[1] + v[2] + v[3]) * 0.25f - mid; face -= along * Vector3.Dot(face, along);
            if (Vector3.Dot(nn, face) < 0f) for (int i = 0; i < t.Count; i += 3) (t[i + 1], t[i + 2]) = (t[i + 2], t[i + 1]);
            return Solid(name, v, t, layer, pm);
        }

        // the city's Jersey (81 cm, half a metre thick) and its W-beam's collider (5.5 cm thick, 48 to 79 cm up)
        static readonly Vector2[] Jersey = { new Vector2(-0.25f, 0f), new Vector2(0.25f, 0f), new Vector2(0.25f, 0.075f), new Vector2(0.12f, 0.33f), new Vector2(0.075f, 0.81f), new Vector2(-0.075f, 0.81f), new Vector2(-0.12f, 0.33f), new Vector2(-0.25f, 0.075f) };
        static readonly Vector2[] WBeam = { new Vector2(0.025f, 0.48f), new Vector2(0.08f, 0.48f), new Vector2(0.08f, 0.79f), new Vector2(0.025f, 0.79f) };

        // =================================================================
        IEnumerator R2Scrape()
        {
            Physics.IgnoreLayerCollision(2, 2, true);   // (the cars of one table drive through each other)
            foreach (string what in new[] { "jersey", "rock face 70 deg" })
            {
                var res = new Dictionary<string, Sum>();
                foreach (bool neu in new[] { false, true })
                {
                    Rules(neu);
                    Sheet("Roads", new[] { -60f, -40f, -20f, -7f, 0f }, -40f, 330f, 6f, (x, z) => 0f, 8, slide);
                    if (what == "jersey") Prism("WallColl", Jersey, new Vector3(0.25f, 0f, 145f), Vector3.right, Vector3.forward, 185f, 9, wallPhys);
                    else Sheet("WallColl", new[] { 0f, 1.1f, 4f }, -40f, 330f, 6f, (x, z) => x < 0.5f ? 0f : x < 2f ? 3f : 3.2f, 9, wallPhys);
                    foreach (bool rival in new[] { false, true })
                        foreach (float mph in new[] { 60f, 100f, 130f })
                            foreach (float a in new[] { 1f, 3f, 6f, 10f, 20f })
                                foreach (float bottom in new[] { 0.22f, 0.14f })
                                    for (int k = 0; k < 6; k++)
                                    {
                                        Vector3 dir = Quaternion.Euler(0f, a, 0f) * Vector3.forward;
                                        float need = mph * Mph * (0.4f + k / 360f) * dir.x + 2.2f * dir.x + 0.86f * dir.z + 0.05f;
                                        var p = Car("scrape", new Vector3(-need, 0f, 0f), a, mph * Mph, rival, bottom, q => 0f); p.wallX = 0f;
                                        string key = $"{(rival ? "rival " : "player")} {F(mph, "0"),3} mph {F(a, "0"),2} deg|{neu}";
                                        if (!res.TryGetValue(key, out var s)) res[key] = s = new Sum(); s.n.Add(p);
                                        jobs.Add(new Job { what = key, p = p, mph = mph, ang = a, rival = rival, hold = 0.25f });
                                    }
                    yield return Drive(2.4f);
                    foreach (var j in jobs) { j.p.on = false; j.p.gameObject.SetActive(false); }
                    jobs.Clear(); foreach (var g in made) if (g != null && g.GetComponent<CurbFlipProbe>() == null) Destroy(g);
                    yield return null; yield return null;
                }
                L.AppendLine($"  -- {what}: 12 cars a row; worst height | worst tilt | speed kept (median) | slowest (lowest) | deepest past the foot, cm");
                foreach (var key in res.Keys.Where(k => k.EndsWith("False")).Select(k => k.Split('|')[0]))
                {
                    var o = res[key + "|False"].n; var w = res[key + "|True"].n;
                    string One(List<CurbFlipProbe> s) => $"{F(s.Max(p => p.peak) * Ft),5} ft {F(s.Max(p => p.tilt), "0"),3} deg  keeps {F(Med(s.Select(p => p.endV.magnitude)) / Mph, "0"),3}  low {F(s.Min(p => p.slowest) / Mph, "0"),3} mph  in {F(s.Max(p => p.reach) * 100f, "0"),3} cm";
                    float kept0 = Med(o.Select(p => p.endV.magnitude)), kept1 = Med(w.Select(p => p.endV.magnitude));
                    bool bad = w.Max(p => p.peak) * Ft > 3f || w.Max(p => p.tilt) > 60f || kept1 < kept0 - 4f || w.Min(p => p.slowest) < o.Min(p => p.slowest) - 5f;
                    if (bad) CurbFlipCheck.failures++;
                    L.AppendLine($"  {(bad ? "FAIL" : "ok  ")} {key}  OLD {One(o)}  | NEW {One(w)}");
                }
                Clear(); yield return null; yield return null;
            }
            Physics.IgnoreLayerCollision(2, 2, false);
        }

        // =================================================================
        IEnumerator R2Through()
        {
            const float V = 150f; const int Tries = 20;
            foreach (bool neu in new[] { false, true })
            {
                Rules(neu); string tag = neu ? "NEW" : "OLD";
                foreach (string what in new[] { "jersey", "guardrail", "trunk", "parked car", "standing traffic car", "guardrail at 25 deg" })
                    foreach (bool rival in new[] { false, true })
                    {
                        bool slant = what.EndsWith("25 deg"); bool moving = what.StartsWith("standing");
                        Physics.IgnoreLayerCollision(2, 2, !moving);
                        float Z = 60f; var list = new List<CurbFlipProbe>(); var others = new List<Mover>();
                        Sheet("Roads", Enumerable.Range(-3, 90).Select(i => i * 10f).ToArray(), -40f, 260f, 6f, (x, z) => 0f, 8, slide);
                        // (a wheel's grass line under the rail: the ground goes on behind every one of them)
                        for (int k = 0; k < Tries; k++)
                        {
                            float X = moving ? k * 12f : 0f, off = what == "jersey" || what.StartsWith("guardrail") ? 0f : ((k % 5) - 2) * 0.3f;
                            float v = V * Mph, start = -(k / (float)Tries) * v / 60f;
                            CurbFlipProbe p;
                            if (slant)
                            {
                                Vector3 dir = Quaternion.Euler(0f, 25f, 0f) * Vector3.forward;
                                p = Car("driver", new Vector3(-20f, 0f, 0f) + dir * start, 25f, v, rival, k % 2 == 0 ? 0.22f : 0.14f, q => 0f);
                                p.through = q => q.rb.position.x > 0.9f && q.box.bounds.min.y < 0.70f; p.wallX = 0f;
                            }
                            else p = Car("driver", new Vector3(X, 0f, start + Z - 40f), 0f, v, rival, k % 2 == 0 ? 0.22f : 0.14f, q => 0f);
                            float ox = X + off;
                            if (what == "jersey" || what == "guardrail") { float top = what == "jersey" ? 0.75f : 0.72f; p.through = q => q.rb.position.z > Z + 0.6f && q.box.bounds.min.y < top; p.wallZ = Z; }
                            if (what == "trunk") p.through = q => { var l = q.transform.InverseTransformPoint(new Vector3(ox, q.rb.worldCenterOfMass.y, Z)); return Mathf.Abs(l.x) < 0.5f && Mathf.Abs(l.z) < 1.5f; };
                            if (what == "parked car") p.through = q => Mathf.Abs(q.rb.position.x - ox) < 0.85f && Mathf.Abs(q.rb.position.z - Z) < 2.2f && q.box.bounds.min.y < 1.2f;
                            if (what == "trunk" && k < 5) { var g = new GameObject("Trunk") { layer = 9 }; var c = g.AddComponent<CapsuleCollider>(); c.radius = 0.22f; c.height = 7f; g.transform.position = new Vector3(ox, 3f, Z); c.sharedMaterial = wallPhys; made.Add(g); }
                            if (what == "parked car" && k < 5) { var g = new GameObject("Parked") { layer = 9 }; var c = g.AddComponent<BoxCollider>(); c.size = new Vector3(1.8f, 1.25f, 4.6f); g.transform.position = new Vector3(ox, 0.8f, Z); c.sharedMaterial = wallPhys; made.Add(g); }
                            if (moving) { var m = Traffic(new Vector3(ox, 0f, Z), 0f, 0f); others.Add(m); p.through = q => { var d = m.transform.InverseTransformPoint(q.rb.worldCenterOfMass); return Mathf.Abs(d.x) < 0.8f && Mathf.Abs(d.z) < 1.4f && Mathf.Abs(d.y - 0.95f) < 0.6f; }; }
                            list.Add(p); jobs.Add(new Job { what = what, p = p, mph = V, rival = rival, hold = 0f });
                        }
                        if (what == "trunk" || what == "parked car")
                        {
                            // five obstacles 30 cm apart would stand in each other's way: every car meets only its own
                            var solids = made.Where(g => g != null && (g.name == "Trunk" || g.name == "Parked")).Select(g => g.GetComponent<Collider>()).ToList();
                            for (int k = 0; k < Tries; k++) foreach (var c in solids) if (Mathf.Abs(c.transform.position.x - ((k % 5) - 2) * 0.3f) > 0.01f) Physics.IgnoreCollision(list[k].box, c, true);
                        }
                        if (what == "jersey") Prism("WallColl", Jersey, new Vector3(0f, 0f, Z), Vector3.forward, Vector3.right, 25f, 9, wallPhys);
                        if (what == "guardrail") Prism("Guardrail", WBeam, new Vector3(0f, 0f, Z), Vector3.forward, Vector3.right, 25f, 9, wallPhys);
                        if (slant) Prism("Guardrail", WBeam, Vector3.forward * 100f, Vector3.right, Vector3.forward, 140f, 9, wallPhys);
                        yield return Drive(1.6f);
                        int n = list.Count(p => p.went), none = list.Count(p => p.touches == 0);
                        bool bad = n > 0; if (bad && neu) CurbFlipCheck.failures++;
                        L.AppendLine($"  {(bad ? (neu ? "FAIL" : "(old)") : "ok  ")} {tag} {(rival ? "rival " : "player")} 150 mph into {what,-22}: through {n,2} of {list.Count}, no touch {none,2}, bill {F(list.Min(p => p.bill))} to {F(list.Max(p => p.bill))}, highest {F(list.Max(p => p.peak) * Ft)} ft, tilt {F(list.Max(p => p.tilt), "0")} deg, end speed {F(Med(list.Select(p => p.endV.magnitude)) / Mph, "0")} mph (fastest {F(list.Max(p => p.endV.magnitude) / Mph, "0")})");
                        foreach (var p in list) if (p.went && neu) { L.AppendLine(p.Climb()); break; }
                        Physics.IgnoreLayerCollision(2, 2, false); Clear(); yield return null; yield return null;
                    }
                // two cars head on, 150 mph each
                foreach (var (r1, r2, who) in new[] { (false, true, "player and rival"), (true, true, "two rivals") })
                {
                    Sheet("Roads", Enumerable.Range(-3, 90).Select(i => i * 10f).ToArray(), -40f, 260f, 6f, (x, z) => 0f, 8, slide);
                    var list = new List<CurbFlipProbe>(); float v = V * Mph;
                    for (int k = 0; k < Tries; k++)
                    {
                        float X = k * 14f, off = ((k % 5) - 2) * 0.3f, start = -(k / (float)Tries) * v / 60f;
                        var a = Car("a", new Vector3(X, 0f, start), 0f, v, r1, 0.22f, q => 0f); var b = Car("b", new Vector3(X + off, 0f, 80f), 180f, v, r2, 0.14f, q => 0f);
                        a.through = q => { Vector3 d = q.rb.worldCenterOfMass - b.rb.worldCenterOfMass; float up = d.y; d.y = 0f; return d.magnitude < 1.3f && Mathf.Abs(up) < 0.8f; };
                        list.Add(a); jobs.Add(new Job { what = who, p = a, mph = V, rival = r1, hold = 0f }); jobs.Add(new Job { what = who, p = b, mph = V, rival = r2, hold = 0f });
                    }
                    yield return Drive(1.4f);
                    int n = list.Count(p => p.went), none = list.Count(p => p.touches == 0);
                    if ((n > 0 || none > 0) && neu) CurbFlipCheck.failures++;
                    L.AppendLine($"  {(n > 0 || none > 0 ? (neu ? "FAIL" : "(old)") : "ok  ")} {tag} head on, 150 mph each, {who,-18}: through {n,2} of {Tries}, no touch {none,2}, highest {F(list.Max(p => p.peak) * Ft)} ft, end speed {F(Med(list.Select(p => p.endV.magnitude)) / Mph, "0")} mph (fastest {F(list.Max(p => p.endV.magnitude) / Mph, "0")})");
                    Clear(); yield return null; yield return null;
                }
            }
            Rules(true);
        }

        // =================================================================
        /// <summary>REVIEW, 12-25: the bank rule must not turn a slope into a wall. Head on and at 30 degrees into slopes of
        /// 15 to 60 degrees, and let fall onto them: height, speed lost in the worst single step, what the damage file bills
        /// (28 and more is a death), how deep the box goes in.</summary>
        IEnumerator R2Slope()
        {
            Physics.IgnoreLayerCollision(2, 2, true); const int Phases = 8;
            foreach (float high in new[] { 1f, 4f })
            {
                L.AppendLine($"  -- a slope {F(high, "0")} m high, {Phases * 2} cars a row: height worst | tilt | lost in one step, worst | damage file, worst (deaths) | speed after, median | box under the ground, worst | through");
                foreach (float deg in new[] { 15f, 20f, 25f, 30f, 35f, 40f, 45f, 60f })
                {
                    float run = high / Mathf.Tan(deg * Mathf.Deg2Rad); var res = new Dictionary<string, Sum>();
                    float G(Vector3 p) => p.x <= 0f ? 0f : p.x < run ? high * p.x / run : high;
                    foreach (bool neu in new[] { false, true })
                    {
                        Rules(neu);
                        Sheet("Roads", new[] { -80f, -40f, -20f, -7f, 0f }, -80f, 200f, 6f, (x, z) => 0f, 8, slide);
                        var xs = new List<float> { 0f, run * 0.5f, run }; for (float d = 6f; d <= 160f; d += 8f) xs.Add(run + d);
                        Sheet("Ground", xs.ToArray(), -80f, 200f, 4f, (x, z) => G(new Vector3(x, 0f, 0f)), 0, slide);
                        foreach (string how in new[] { "square", "30 deg", "falling" })
                            foreach (float mph in new[] { 60f, 90f })
                                for (int k = 0; k < Phases * 2; k++)
                                {
                                    bool rival = (k & 1) == 1; float v = mph * Mph, a = how == "30 deg" ? 30f : 90f, phase = (k / 2) / (60f * Phases);
                                    Vector3 dir = Quaternion.Euler(0f, a, 0f) * Vector3.forward; CurbFlipProbe p;
                                    if (how == "falling")
                                    {
                                        // over the slope's middle after 0.35 s, falling 2 m by then
                                        float y0 = high * 0.5f + 1.2f + 0.6f;
                                        p = Car(how, new Vector3(run * 0.5f - 2.2f - v * (0.35f + phase), y0, 0f), 90f, v, rival, 0.18f, G);
                                    }
                                    else p = Car(how, new Vector3(-((v * (0.5f + phase) + 2.6f) * dir.x + 1f), 0f, 0f), a, v, rival, (k & 2) == 0 ? 0.22f : 0.14f, G);
                                    string key = $"{F(deg, "0"),2} deg slope, {how,-7} {F(mph, "0")} mph|{neu}";
                                    if (!res.TryGetValue(key, out var s)) res[key] = s = new Sum(); s.n.Add(p);
                                    jobs.Add(new Job { what = key, p = p, mph = 0f, ang = a, rival = rival, hold = how == "falling" ? 0f : 0.25f });
                                }
                        yield return Drive(2.4f);
                        foreach (var j in jobs) { j.p.on = false; j.p.gameObject.SetActive(false); }
                        jobs.Clear(); foreach (var g in made) if (g != null && g.GetComponent<CurbFlipProbe>() == null) Destroy(g);
                        yield return null; yield return null;
                    }
                    foreach (var key in res.Keys.Where(k => k.EndsWith("False")).Select(k => k.Split('|')[0]))
                    {
                        var o = res[key + "|False"].n; var w = res[key + "|True"].n;
                        string One(List<CurbFlipProbe> s) => $"{F(s.Max(p => p.peak) * Ft),4} ft {F(s.Max(p => p.tilt), "0"),3} deg  -{F(s.Max(p => p.dvMax) / Mph, "0"),2} mph  bill {F(s.Max(p => p.bill)),4} ({s.Count(p => p.bill >= 28f),2})  after {F(Med(s.Select(p => p.endV.magnitude)) / Mph, "0"),2} mph  in {F(s.Max(p => p.sink) * 100f, "0"),3} cm  thr {s.Count(p => p.low < -1.2f)}";
                        // no worse than the slope itself was: not one death more, no car deeper in the ground, none through it
                        bool bad = w.Count(p => p.bill >= 28f) > o.Count(p => p.bill >= 28f) || w.Any(p => p.low < -1.2f) || w.Max(p => p.sink) > o.Max(p => p.sink) + 0.15f || (!key.Contains("falling") && w.Max(p => p.peak) * Ft > 6f);
                        if (bad) CurbFlipCheck.failures++;
                        L.AppendLine($"  {(bad ? "FAIL" : "ok  ")} {key}  OLD {One(o)}  | NEW {One(w)}");
                    }
                    Clear(); yield return null; yield return null;
                }
            }
            Physics.IgnoreLayerCollision(2, 2, false); Rules(true);
        }

        // =================================================================
        IEnumerator R2Cost()
        {
            var ms = new[] { new List<float>(), new List<float>() }; var ask = new[] { new List<float>(), new List<float>() }; var w = new System.Diagnostics.Stopwatch();
            for (int block = 0; block < 8; block++)
            {
                bool neu = (block & 1) == 1; Rules(neu);
                Sheet("Roads", new[] { -60f, -30f, -10f, 0f, 10f, 30f, 60f }, -60f, 900f, 5f, (x, z) => 0f, 8, slide);
                Sheet("Ground", new[] { -60f, -40f, -20f, 0f, 20f, 40f, 60f }, -60f, 900f, 4f, (x, z) => -0.05f, 0, slide);
                Prism("WallColl", Jersey, new Vector3(-6.2f, 0f, 420f), Vector3.right, Vector3.forward, 480f, 9, wallPhys);
                for (int i = 0; i < 8; i++) jobs.Add(new Job { what = "rival", p = Car("rival", new Vector3(-3.5f + (i & 1) * 3.3f, 0f, i * 6f), 0f, 54f, true, 0.22f, q => 0f), mph = 120f, rival = true, hold = 0.25f });
                for (int i = 0; i < 60; i++) Traffic(new Vector3(3.4f + (i % 4) * 3.6f, 0f, (i / 4) * 24f), i % 4 < 2 ? 0f : 180f, 22f);
                yield return Drive(0.4f);
                Physics.simulationMode = SimulationMode.Script;
                for (float t = 0f; t < 4f; t += 1f / 60f)
                {
                    foreach (var j in jobs) { j.p.car.throttleInput = 0.6f; j.p.car.steerInput = 0f; }
                    CarController.AskTimed = true; CarController.AskTicks = 0L; yield return new WaitForFixedUpdate();
                    ask[neu ? 1 : 0].Add(CarController.AskTicks * 1000f / System.Diagnostics.Stopwatch.Frequency); CarController.AskTimed = false;
                    w.Restart(); Physics.Simulate(1f / 60f); w.Stop(); ms[neu ? 1 : 0].Add((float)w.Elapsed.TotalMilliseconds);
                }
                Physics.simulationMode = SimulationMode.FixedUpdate;
                Clear(); yield return null; yield return null;
            }
            string One(List<float> a) { a.Sort(); return $"median {F(a[a.Count / 2], "0.000")} ms, 99 % {F(a[(int)(a.Count * 0.99f)], "0.000")} ms"; }
            L.AppendLine($"  8 rivals at 120 mph and 60 traffic cars, PhysX alone, {ms[0].Count} steps each:  OLD {One(ms[0])}  | NEW {One(ms[1])}");
            L.AppendLine($"  what the eight cars ask before each step (rays, sweeps, overlaps):  OLD {One(ask[0])}  | NEW {One(ask[1])}");
            if (ask[1][ask[1].Count / 2] - ask[0][ask[0].Count / 2] > 0.2f) CurbFlipCheck.failures++;
            Rules(true);
        }

        // =================================================================
        IEnumerator R2Feel()
        {
            Physics.IgnoreLayerCollision(2, 2, true);
            const int Phases = 12;
            foreach (var (what, prof) in new[] { ("6 in city curb", new[] { Vector2.zero, new Vector2(0.22f, 0.11f), new Vector2(0.40f, 0.15f) }), ("4 in median nose", new[] { Vector2.zero, new Vector2(0.18f, 0.06f), new Vector2(0.45f, 0.10f) }) })
            {
                var res = new Dictionary<string, Sum>(); float top = prof[prof.Length - 1].y;
                float G(Vector3 p) { float o = p.x; if (o <= 0f) return 0f; for (int i = 1; i < prof.Length; i++) if (o < prof[i].x) return Mathf.Lerp(prof[i - 1].y, prof[i].y, Mathf.InverseLerp(prof[i - 1].x, prof[i].x, o)); return top; }
                foreach (bool neu in new[] { false, true })
                {
                    Rules(neu);
                    Sheet("Roads", new[] { -80f, -40f, -20f, -7f, 0f }, -40f, 200f, 6f, (x, z) => 0f, 8, slide);
                    var xs = new List<float>(prof.Select(q => q.x)); for (float d = 4f; d <= 160f; d += 8f) xs.Add(d); var xa = xs.ToArray();
                    Sheet("Ground", xa, -40f, 200f, 4f, (x, z) => G(new Vector3(x, 0f, 0f)), 0, slide);
                    foreach (bool rival in new[] { false, true })
                        foreach (float mph in new[] { 20f, 45f, 70f, 90f })
                            foreach (float a in new[] { 90f, 30f })
                                foreach (float bottom in new[] { 0.22f, 0.14f })
                                    for (int k = 0; k < Phases; k++)
                                    {
                                        float v = mph * Mph; Vector3 dir = Quaternion.Euler(0f, a, 0f) * Vector3.forward;
                                        float need = (v * (0.5f + k / (60f * Phases)) + 2.6f) * dir.x + 1.0f;
                                        var p = Car(what, new Vector3(-need, 0f, 0f), a, v, rival, bottom, G);
                                        string key = $"{(rival ? "rival " : "player")} {F(mph, "0"),3} mph {(a > 80f ? "square" : "30 deg")}, floor {F(bottom * 39.37f, "0")} in|{neu}";
                                        if (!res.TryGetValue(key, out var s)) res[key] = s = new Sum(); s.n.Add(p);
                                        jobs.Add(new Job { what = key, p = p, mph = 0f, ang = a, rival = rival, hold = 0.25f });
                                    }
                    yield return Drive(2.4f);
                    foreach (var j in jobs) { j.p.on = false; j.p.gameObject.SetActive(false); }
                    jobs.Clear(); foreach (var g in made) if (g != null && g.GetComponent<CurbFlipProbe>() == null) Destroy(g);
                    yield return null; yield return null;
                }
                L.AppendLine($"  -- {what}, {Phases} starts a row: height worst (median) | tilt worst | climb worst | speed lost, median | front / rear wheel load, x static, median | air, median");
                foreach (var key in res.Keys.Where(k => k.EndsWith("False")).Select(k => k.Split('|')[0]))
                {
                    var o = res[key + "|False"].n; var w = res[key + "|True"].n;
                    string One(List<CurbFlipProbe> s) => $"{F(s.Max(p => p.peak) * Ft),4} ({F(Med(s.Select(p => p.peak)) * Ft),3}) ft {F(s.Max(p => p.tilt), "0"),3} deg {F(s.Max(p => p.vyMax) * Ft, "0"),2} ft/s  lost {F(Med(s.Select(p => p.v0 - p.endV.magnitude)) / Mph),4} mph  load {F(Med(s.Select(p => p.load[0]))),4} / {F(Med(s.Select(p => p.load[1]))),4}  air {F(Med(s.Select(p => p.airS)), "0.00")} s";
                    bool bad = w.Max(p => p.peak) * Ft > 5f || w.Max(p => p.tilt) > 60f || Med(w.Select(p => p.load[0])) < 1.5f;
                    if (bad) CurbFlipCheck.failures++;
                    L.AppendLine($"  {(bad ? "FAIL" : "ok  ")} {key}  OLD {One(o)}  | NEW {One(w)}");
                }
                Clear(); yield return null; yield return null;
            }
            Physics.IgnoreLayerCollision(2, 2, false);
            Rules(true);
        }
    }
}
