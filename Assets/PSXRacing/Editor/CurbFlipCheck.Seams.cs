using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// CURBS AND FLIPS, A REAL STAGE (physics-1225, "r4 seams"): the colliders of a baked stage, as a list of meshes and
    /// places (PSX_CURBFLIP_STAGE names the list, its meshes lie in Assets/Stage/&lt;name&gt;), and many cars along its road:
    /// on their wheels, landing, sliding on their floor, and off the road over the verge. Counted: the steps in which a car
    /// loses a lot of its level speed to the GROUND, per mile, and whether the ground there is really steep enough for it.
    /// </summary>
    public partial class CurbFlipRunner
    {
        /// <summary>Every step in which a car lost level speed, with the ground it lost it to.</summary>
        class SeamProbe : MonoBehaviour
        {
            public Rigidbody rb; public CarController car; public CurbFlipProbe p; public float miles, bent; public bool on, rival; public string what; public int seed;
            public readonly List<(float dv, string by, int layer, Vector3 n, Vector3 at, Vector3 push, float slope, float mph, float bill)> hits = new List<(float, string, int, Vector3, Vector3, Vector3, float, float, float)>();
            Vector3 was; bool has; float big; string by = "-"; int layer; Vector3 n, at, push;
            // hits the damage file (or a rival's book) opens at 17 m/s and more though the car never felt them: "structural
            // FAIL (retire-line hit): hit under, delta-V 0.0, closing 18.4 m/s" ended two of the owner's races on 12-24
            class Ghost { public float t, closing; public string by; public Vector3 n, v; public bool ledger, rival; } readonly List<Ghost> open = new List<Ghost>();
            public int ghostLedger, ghostRival; public string ghost;
            void Open(Collision c)
            {
                if (!on || c.contactCount == 0) return; Vector3 sum = Vector3.zero, a = Vector3.zero;
                for (int i = 0; i < c.contactCount; i++) { var cp = c.GetContact(i); a += cp.normal; if (cp.impulse.sqrMagnitude > 1e-8f) sum += cp.normal; }
                bool pushed = sum.sqrMagnitude > 1e-4f || c.impulse.sqrMagnitude > 1e-8f; if (sum.sqrMagnitude < 1e-4f) sum = a; if (sum.sqrMagnitude < 1e-4f) return;
                Vector3 m = sum.normalized; float cl = Mathf.Abs(Vector3.Dot(c.relativeVelocity, m)); if (cl < AIDriver.RetireHitMps) return;
                open.Add(new Ghost { t = p.t, closing = cl, by = c.collider.name, n = m, v = was, ledger = true, rival = pushed && Mathf.Abs(m.y) <= 0.7f && cl >= 0.5f * c.relativeVelocity.magnitude });
            }
            void Close()
            {
                for (int i = open.Count - 1; i >= 0; i--)
                {
                    var g = open[i]; if (p.t - g.t < 0.2f) continue; open.RemoveAt(i); Vector3 v = rb.linearVelocity; v.y = 0f; if ((v - g.v).magnitude > 3f || p.dvMax > 6f) continue;
                    ghostLedger++; if (g.rival) ghostRival++; ghost = $"closing {g.closing:0.0} m/s by {g.by} n{g.n.ToString("0.00")}, speed {g.v.magnitude:0.0} then {v.magnitude:0.0} m/s";
                }
            }
            void OnCollisionEnter(Collision c) { Open(c); Look(c); }
            void OnCollisionStay(Collision c) { Look(c); }
            void Look(Collision c)
            {
                Vector3 lvl = c.impulse; lvl.y = 0f; if (c.contactCount == 0 || lvl.magnitude <= big) return;
                var w = c.GetContact(0); for (int i = 1; i < c.contactCount; i++) if (c.GetContact(i).impulse.sqrMagnitude > w.impulse.sqrMagnitude) w = c.GetContact(i);
                big = lvl.magnitude; by = c.collider.name; layer = c.collider.gameObject.layer; n = w.normal; at = w.point; push = c.impulse / rb.mass;
            }
            void FixedUpdate()
            {
                Vector3 v = rb.linearVelocity; v.y = 0f; Close();
                if (on && has)
                {
                    miles += v.magnitude * Time.fixedDeltaTime / 1609.344f;
                    float dv = was.magnitude - v.magnitude;
                    if (dv > 4f)
                    {
                        // how steep the ground is where it was hit, looked at from over the spot and half a metre further on
                        float slope = 0f; Vector3 d = was.normalized; float y0 = at.y;
                        if (Physics.Raycast(at + Vector3.up * 0.6f - d * 0.05f, Vector3.down, out var a, 3f, (1 << 0) | (1 << 8)) && Physics.Raycast(at + Vector3.up * 0.9f + d * 0.45f, Vector3.down, out var b, 3f, (1 << 0) | (1 << 8)))
                            slope = Mathf.Atan2(b.point.y - a.point.y, 0.5f) * Mathf.Rad2Deg;
                        hits.Add((dv, by, layer, n, at, push, slope, was.magnitude / Mph, p.bill));
                    }
                }
                was = v; has = true; big = 0f; by = "-"; push = Vector3.zero; layer = -1;
            }
        }

        /// <summary>Which hits end the race, by the game's own ledger: every real one still does ("race over ... now ..." in each
        /// row), a contact that took nothing off the car does not. The owner's two of 2026-12-24: "hit side, delta-V 0.0,
        /// closing 19.8" (I-85 University Ramps, 14:16) and "hit under, delta-V 0.0, closing 18.4" (Independence, Wendover
        /// Ramps, 14:14): a car that scrapes along a wall of many pieces, one that rides over the edge of a ground sheet.</summary>
        IEnumerator R4Ended()
        {
            Physics.IgnoreLayerCollision(2, 2, true);
            void Floor(float X) => Sheet("Roads", new[] { X - 30f, X - 10f, X, X + 10f, X + 30f }, -80f, 320f, 4f, (x, z) => 0f, 8, slide);
            CurbFlipProbe Put(string what, float X, float mph, float yaw, float dx, int k, float back)
            { var p = Car("ended", new Vector3(X + dx, 0f, -back - k * 0.11f), yaw, mph * Mph, (k & 2) != 0, (k & 1) == 0 ? 0.22f : 0.14f, q => 0f); jobs.Add(new Job { what = what, p = p, mph = 0f, hold = 0.25f }); return p; }
            var arms = new[] { "OLD", "NEW" };
            foreach (float mph in new[] { 40f, 60f, 90f, 150f })
                yield return Arms(arms, 2.4f, () =>
                {
                    float back = 12f + mph * Mph * 0.35f;
                    { float X = laneX; laneX += 70f; Floor(X); Prism("WallColl", Jersey, new Vector3(X, 0f, 10f), Vector3.forward, Vector3.right, 25f, 9, wallPhys); for (int k = 0; k < 24; k++) Put($"square into a Jersey barrier, {mph:0} mph", X, mph, 0f, 0f, k, back); }
                    { float X = laneX; laneX += 70f; Floor(X); Block("Trunk", new Vector3(X, 1.5f, 10f), new Vector3(0.5f, 3f, 0.5f), 0f); for (int k = 0; k < 24; k++) Put($"into a trunk, {mph:0} mph", X, mph, 0f, (k % 5 - 2) * 0.3f, k, back); }
                    { float X = laneX; laneX += 70f; Floor(X); Block("Wall", new Vector3(X + 6f, 1.5f, 60f), new Vector3(1f, 3f, 200f), 0f); for (int k = 0; k < 24; k++) Put($"into a wall at 45 deg, {mph:0} mph", X, mph, 45f, -4f - mph * Mph * 0.2f, k, 0f); }
                });
            foreach (float mph in new[] { 60f, 90f, 120f })
                yield return Arms(arms, 3f, () =>
                {
                    foreach (var (what, off, gap) in new[] { ("flush", 0f, 0f), ("3 cm out of line", 0.03f, 0.05f) })
                        foreach (float deg in new[] { 2f, 6f })
                        {
                            float X = laneX; laneX += 70f; Floor(X); for (int i = 0; i < 60; i++) Block("Wall", new Vector3(X + 1.6f + (i % 2) * off, 0.6f, i * 4f), new Vector3(0.2f, 1.2f, 4f - gap), 0f);
                            for (int k = 0; k < 16; k++) Put($"along a wall of pieces 4 m long, {what}, {deg:0} deg, {mph:0} mph", X, mph, deg, 0f, k, 4f);
                        }
                    {
                        // the road ends 5 cm over the ground sheet beside it, and both are of many cells
                        float X = laneX; laneX += 120f; Sheet("Roads", new[] { X - 30f, X - 10f, X }, -80f, 320f, 4f, (x, z) => 0f, 8, slide); Sheet("Ground", new[] { X - 0.4f, X + 6f, X + 14f, X + 60f }, -80f, 320f, 3f, (x, z) => (x < X + 1f ? -0.05f : -0.12f) + 0.10f * Mathf.Sin(z * 0.6f + x), 0, slide);
                        for (int k = 0; k < 16; k++) Put($"off the road's edge onto rough ground, 10 deg, {mph:0} mph", X, mph, 10f, -3f, k, 4f);
                    }
                });
            Physics.IgnoreLayerCollision(2, 2, false);
        }

        /// <summary>A steel rail at 10 to 90 degrees and 60 to 130 mph: how many races end, by the car, by the driver and for a
        /// rival, old rules and new, and what the hit costs. A rail gives (DamageRules.RailGiveM); concrete is beside it.</summary>
        IEnumerator R4Rail()
        {
            // what is a rail: the city's W-beam, a stage run drawn as one; not a dry stone wall, not a retaining wall
            var root = new GameObject("Walls"); bool Is(string solid, string mesh, int run, string mat)
            {
                var d = new GameObject("Wall" + run); d.transform.SetParent(root.transform); d.AddComponent<MeshRenderer>().sharedMaterials = new[] { new Material(Shader.Find("Unlit/Color")) { name = mat } };
                var g = new GameObject(solid) { layer = 9 }; g.transform.SetParent(root.transform); var mc = g.AddComponent<MeshCollider>(); mc.sharedMesh = new Mesh { name = mesh }; return DamageRules.IsRail(mc);
            }
            bool ok = Is("WallColl", "Stage_CollGuard3_0", 3, "Stage_Guardrail") && Is("WallColl", "Stage_CollGuard14_2", 14, "Stage_TimberRail") && !Is("WallColl", "Stage_CollGuard4_0", 4, "Stage_Wall") &&
                      !Is("WallColl", "Stage_CollGuard5_0", 5, "Stage_BridgeCurb") && !Is("WallColl", "Stage_RetainColl3_0", 6, "Stage_Guardrail") && !Is("Barriers", "Barriers", 7, "Concrete") && Is("Guardrail", "Guardrail", 8, "W");
            L.AppendLine($"  a rail is known from a wall: {ok}; the share of a hit it leaves: {F(DamageRules.RailShare, "0.000")}"); if (!ok) CurbFlipCheck.failures++; Destroy(root);
            Physics.IgnoreLayerCollision(2, 2, true);
            string only = System.Environment.GetEnvironmentVariable("PSX_CURBFLIP_ROW") ?? "";   // "old", "new" or "concrete": that table only (8 minutes a run)
            foreach (var arm in new[] { ("OLD", "Guardrail"), ("NEW", "Guardrail"), ("NEW", "Barriers"), ("OLD", "Barriers") })
            {
                if (only != "" && !only.Split(',').Contains(arm.Item2 == "Guardrail" ? (arm.Item1 == "OLD" ? "old" : "new") : arm.Item1 == "OLD" ? "old concrete" : "concrete")) continue;
                Arm(arm.Item1); L.AppendLine($"  {(arm.Item1 == "OLD" ? "PC142, " + (arm.Item2 == "Guardrail" ? "steel rail" : "concrete barrier") : arm.Item2 == "Guardrail" ? "new, steel rail" : "new, concrete barrier")}: of 24 cars, the car is out / the driver is in hospital or worse / a rival retires; the hit in the book, m/s; thrown up; tilt; speed after");
                foreach (float deg in new[] { 10f, 25f, 45f, 90f })
                    foreach (float mph in new[] { 60f, 80f, 100f, 130f })
                    {
                        Sheet("Roads", Enumerable.Range(-9, 26).Select(i => i * 10f).ToArray(), -60f, 330f, 6f, (x, z) => 0f, 8, slide);
                        if (arm.Item2 == "Guardrail") Prism("Guardrail", WBeam, new Vector3(0f, 0f, 135f), Vector3.right, Vector3.forward, 190f, 9, wallPhys); else Prism("Barriers", Jersey, new Vector3(0.25f, 0f, 135f), Vector3.right, Vector3.forward, 190f, 9, wallPhys);
                        for (int k = 0; k < 24; k++)
                        {
                            float v = mph * Mph; Vector3 dir = Quaternion.Euler(0f, deg, 0f) * Vector3.forward;
                            var p = Car("rail", new Vector3(-((v * (0.4f + (k / 2) / 720f) + 2.6f) * dir.x + 1f), 0f, 0f), deg, v, (k & 2) != 0, (k & 1) == 0 ? 0.22f : 0.14f, q => 0f); p.wallX = 0f;
                            jobs.Add(new Job { what = "", p = p, mph = 0f, ang = deg, hold = 0.25f });
                        }
                        yield return Drive(2f);
                        var s = jobs.Select(j => j.p).ToList(); int over = s.Count(p => p.CarOut || p.DriverOut);
                        L.AppendLine($"      {deg,2:0} deg {mph,3:0} mph   races over {over,2} of 24   car {s.Count(p => p.CarOut),2} driver {s.Count(p => p.DriverOut),2} rival {s.Count(p => p.RivalOut),2}   book {F(s.Min(p => p.BookDv)),4} to {F(s.Max(p => p.BookDv)),4} (median {F(Med(s.Select(p => p.BookDv)))})   up {F(s.Max(p => p.peak) * Ft)} ft, tilt {F(s.Max(p => p.tilt), "0")}, after {F(Med(s.Select(p => p.endV.magnitude)) / Mph, "0")} mph, over the rail {s.Count(p => p.reach > 1f)}");
                        foreach (var g in made) if (g != null) Destroy(g); made.Clear(); jobs.Clear(); laneX = 0f; yield return null; yield return null;
                    }
            }
            Arm("NEW"); Physics.IgnoreLayerCollision(2, 2, false);
        }

        static Vector3[] line; static Vector3[] LoadStage(string listFile, List<GameObject> made, PhysicsMaterial pm)
        {
            var pts = new List<Vector3>(); string name = Path.GetFileNameWithoutExtension(listFile); int miss = 0, n = 0;
            Vector3 V(string s) { var a = s.Split(' ').Select(x => float.Parse(x, CultureInfo.InvariantCulture)).ToArray(); return new Vector3(a[0], a[1], a[2]); }
            foreach (var row in File.ReadAllLines(listFile))
            {
                var c = row.Split('|'); if (c[0] == "W") { pts.Add(V(c[1])); continue; }
                var m = AssetDatabase.LoadAssetAtPath<Mesh>("Assets/Stage/" + name + "/" + c[3]); if (m == null) { miss++; continue; }
                var q = c[5].Split(' ').Select(x => float.Parse(x, CultureInfo.InvariantCulture)).ToArray();
                var go = new GameObject(c[2]) { layer = int.Parse(c[1]) }; go.transform.SetPositionAndRotation(V(c[4]), new Quaternion(q[0], q[1], q[2], q[3])); go.transform.localScale = V(c[6]);
                var mc = go.AddComponent<MeshCollider>(); mc.sharedMesh = m; mc.convex = c[7] == "1"; if (go.layer == 9) mc.sharedMaterial = pm; made.Add(go); n++;
            }
            CurbFlipCheck.log.AppendLine($"  {name}: {n} colliders, {miss} without their mesh, {pts.Count} points of the driving line, {F(Enumerable.Range(1, pts.Count - 1).Sum(i => Vector3.Distance(pts[i], pts[i - 1])) / 1609.344f)} miles");
            return pts.ToArray();
        }

        IEnumerator R4Seams()
        {
            string list = System.Environment.GetEnvironmentVariable("PSX_CURBFLIP_STAGE");
            if (string.IsNullOrEmpty(list) || !File.Exists(list)) { L.AppendLine("  no stage list: left out"); yield break; }
            var watch = System.Diagnostics.Stopwatch.StartNew(); Application.SetStackTraceLogType(LogType.Log, StackTraceLogType.None);
            Physics.IgnoreLayerCollision(2, 2, true);
            var stage = new List<GameObject>(); line = LoadStage(list, stage, wallPhys); yield return null; yield return null;
            int ground = (1 << 0) | (1 << 8);
            float G(Vector3 p) => Physics.Raycast(p + Vector3.up * 1.5f, Vector3.down, out var h, 60f, ground) ? h.point.y : p.y - 0.3f;
            string row = System.Environment.GetEnvironmentVariable("PSX_CURBFLIP_ROW") ?? "";
            // what a car does: wheels = on its wheels along the line; landing = let fall 1.2 m at 7 m/s; floor = its springs
            // gone, sliding on its floor; verge = off the road at 12 degrees on its wheels; roll = lying on its roof
            var ways = new[] { "wheels", "landing", "floor", "verge", "verge landing", "roof" }.Where(w => row == "" || row.Split(',').Contains(w)).ToArray();
            var all = new Dictionary<string, List<SeamProbe>>();
            int step = int.TryParse(System.Environment.GetEnvironmentVariable("PSX_CURBFLIP_STEP"), out int st0) ? st0 : 12; int per = 60;
            string arms = System.Environment.GetEnvironmentVariable("PSX_CURBFLIP_ARMS");
            foreach (var arm in string.IsNullOrEmpty(arms) ? new[] { "OLD", "NEW", "no floor" } : arms.Split(','))
                foreach (var way in ways)
                    foreach (float mph in way == "wheels" ? new[] { 60f, 100f, 130f } : new[] { 60f, 100f })
                    {
                        Arm(arm); var key = $"{way}, {mph:0} mph"; var got = new List<SeamProbe>(); if (!all.ContainsKey(arm + "|" + key)) all[arm + "|" + key] = got;
                        for (int from = 8; from < line.Length - 40; from += step * per)
                        {
                            for (int k = 0; k < per; k++)
                            {
                                int i = from + k * step; if (i >= line.Length - 40) break;
                                Vector3 at = line[i], fwd = line[i + 1] - line[i]; if (fwd.sqrMagnitude < 0.01f || (line[i + 2] - line[i + 1]).magnitude > 30f) continue;
                                fwd.Normalize(); Vector3 right = Vector3.Cross(Vector3.up, fwd).normalized; float side = ((i * 7) % 5 - 2) * 0.8f;
                                float g = G(at + right * side); at = at + right * side; at.y = g;
                                float yaw = Mathf.Atan2(fwd.x, fwd.z) * Mathf.Rad2Deg + (way.StartsWith("verge") ? ((i & 1) == 0 ? 12f : -12f) : 0f);
                                var pr = Car(key, at, yaw, mph * Mph, (i / step & 2) != 0, (i / step & 1) == 0 ? 0.22f : 0.14f, G);
                                Quaternion rot = Quaternion.AngleAxis(way.StartsWith("verge") ? ((i & 1) == 0 ? 12f : -12f) : 0f, Vector3.up) * Quaternion.LookRotation(fwd); if (way == "roof") rot = rot * Quaternion.Euler(0f, 0f, 180f);
                                float up = way.Contains("landing") ? 1.2f : way == "roof" ? 1.75f : way == "floor" ? 0.02f - pr.box.center.y + pr.box.size.y * 0.5f : 0.05f;
                                pr.transform.SetPositionAndRotation(at + Vector3.up * up, rot); pr.rb.position = at + Vector3.up * up; pr.rb.rotation = rot;
                                pr.rb.linearVelocity = rot * Vector3.forward * mph * Mph + (way.Contains("landing") ? Vector3.down * 7f : Vector3.zero);
                                if (way == "floor") { pr.car.restLength = 0.05f; pr.car.springRateFront = pr.car.springRateRear = 1f; }
                                var sp = pr.gameObject.AddComponent<SeamProbe>(); sp.rb = pr.rb; sp.car = pr.car; sp.p = pr; sp.what = key; sp.rival = (i / step & 2) != 0; sp.seed = i; got.Add(sp);
                                int at0 = i; bool steer = way == "wheels" || way == "landing";
                                jobs.Add(new Job { what = key, p = pr, mph = steer ? mph : 0f, hold = 0.1f, hands = (c, t) =>
                                {
                                    sp.on = pr.on; if (!steer) return;
                                    int j = at0; float best = 1e9f; for (int q = at0; q < Mathf.Min(line.Length, at0 + 60); q++) { float d = (line[q] - pr.rb.position).sqrMagnitude; if (d < best) { best = d; j = q; } }
                                    at0 = j; Vector3 to = pr.transform.InverseTransformPoint(line[Mathf.Min(line.Length - 1, j + 4 + Mathf.RoundToInt(pr.rb.linearVelocity.magnitude * 0.12f))]);
                                    pr.car.steerInput = Mathf.Clamp(Mathf.Atan2(to.x, Mathf.Max(1f, to.z)) * 3.5f, -1f, 1f);
                                } });
                            }
                            yield return Drive(2.2f);
                            foreach (var j in jobs) { j.p.on = false; var s = j.p.GetComponent<SeamProbe>(); s.on = false; j.p.gameObject.SetActive(false); }
                            jobs.Clear(); made.Clear(); yield return null;
                        }
                    }
            L.AppendLine("  " + F((float)watch.Elapsed.TotalSeconds, "0") + " s of driving");
            foreach (var kv in all.OrderBy(k => k.Key.Split('|')[1]))
            {
                var s = kv.Value; float mi = s.Sum(x => x.miles); var parts = kv.Key.Split('|');
                // ground = the road, the kerbs, the verge, the bank's top; steep = the ground itself climbs over 20 degrees there
                var gr = s.SelectMany(x => x.hits.Where(h => h.layer == 0 || h.layer == 8)).ToList(); var fl = gr.Where(h => h.slope < 20f).ToList(); var st = gr.Where(h => h.slope >= 20f).ToList(); var wl = s.SelectMany(x => x.hits.Where(h => h.layer == 9)).ToList(); var no = s.SelectMany(x => x.hits.Where(h => h.layer < 0)).ToList();
                string C(List<(float dv, string by, int layer, Vector3 n, Vector3 at, Vector3 push, float slope, float mph, float bill)> l) => $"{l.Count,4} over 9 mph, {l.Count(h => h.dv > 10f),3} over 22, worst {(l.Count == 0 ? "0" : F(l.Max(h => h.dv) / Mph, "0")),3}";
                L.AppendLine($"  {parts[1],-24} {parts[0],-9} {F(mi, "0.0"),5} miles | flat ground {C(fl)} = one car in {(fl.Count(h => h.dv > 10f) == 0 ? "-" : F(mi / fl.Count(h => h.dv > 10f), "0.00"))} miles | steep ground {C(st)} | walls {C(wl)} | no touch {no.Count} | tilt over 90: {s.Count(x => x.p.tilt > 90f)} of {s.Count} (player's kind {s.Count(x => x.p.tilt > 90f && !x.rival)}, rivals {s.Count(x => x.p.tilt > 90f && x.rival)}, over 45: {s.Count(x => x.p.tilt > 45f)}), up {F(s.Max(x => x.p.rise) * Ft)} ft, through the ground {s.Count(x => x.p.thru)} | race over then {s.Count(x => x.p.OverThen)}, now {s.Count(x => x.p.OverNow)}{(s.Any(x => x.p.OverThen && !x.p.OverNow) ? " (let off: took at most " + F(s.Where(x => x.p.OverThen && !x.p.OverNow).Max(x => x.p.OverTook)) + ", lost at most " + F(s.Where(x => x.p.OverThen && !x.p.OverNow).Max(x => x.p.lostLevel)) + ")" : "")} | hits of 38 mph and more nobody felt: {s.Sum(x => x.ghostLedger)}{(s.Any(x => x.ghost != null) ? " e.g. " + s.First(x => x.ghost != null).ghost : "")}");
                foreach (var h in fl.OrderByDescending(h => h.dv).Take(parts[0] == "OLD" ? 3 : 4)) L.AppendLine($"        {F(h.mph, "0")} mph, lost {F(h.dv / Mph, "0")} mph to {h.by} at {h.at.ToString("0.0")} n{h.n.ToString("0.00")} push {h.push.ToString("0.0")}, ground there climbs {F(h.slope, "0")} deg, bill {F(h.bill)}");
            }
            foreach (var l in all.Values) foreach (var s in l) if (s != null) Destroy(s.gameObject);
            foreach (var g in stage) Destroy(g); Physics.IgnoreLayerCollision(2, 2, false); Arm("NEW"); yield return null;
        }
    }
}
