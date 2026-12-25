using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// WHO HEARS A CRASH (physics-1225, "r4 listen"). The contact filter may take the points out of a contact's first message, and
    /// a listener that reads only the first message then hears nothing: for one commit a car that ran square into concrete at
    /// 80 mph made no sound and retired no rival. So every kind of hit at three speeds, player and rival, old rules and new,
    /// and for every listener how often it was called in the first quarter second of the crash. Fails when one that heard the
    /// hit under the old rules hears nothing, or when one is called more often than it ever was and more than once.
    /// </summary>
    public partial class CurbFlipRunner
    {
        class Ear : MonoBehaviour
        {
            public CollisionResponder resp; public CarController car; public CollisionAudio voice; public CurbFlipProbe p;
            public float t0 = -1f; public int detail, reported; int sound0, shake0; public int sound = -1, shake; public float pushMps, bill, strike; public int book; public bool outRace;
            void OnEnable() { CollisionResponder.HitDetail += Detail; CollisionResponder.HitReportedOn += Report; }
            void OnDisable() { CollisionResponder.HitDetail -= Detail; CollisionResponder.HitReportedOn -= Report; }
            bool Mine(CollisionResponder r) { if (r != resp) return false; Start0(); return Time.time - t0 <= 0.25f; }
            void Start0() { if (t0 < 0f) t0 = Time.time; }
            // the same contact told twice (its collider again, and no parting between) is a fault; nose then tail is not
            public int again; public readonly List<bool> hards = new List<bool>(); public readonly List<string> told = new List<string>(); readonly HashSet<Collider> holding = new HashSet<Collider>();
            void Detail(CollisionResponder r, Collision c, float mps, bool hard, Vector3 n) { if (!Mine(r)) return; detail++; hards.Add(hard); if (!holding.Add(c.collider)) again++; told.Add($"{(Time.time - t0) * 1000f:0} ms {c.collider.name} {mps:0.0} m/s at ({transform.InverseTransformPoint(c.GetContact(0).point).z:0.0} m from the middle)"); }
            void OnCollisionExit(Collision c) { holding.Remove(c.collider); }
            void Report(CollisionResponder r, float mps, bool hard, Collider c) { if (Mine(r)) reported++; }
            void OnCollisionEnter(Collision c) { Push(c); }
            void OnCollisionStay(Collision c) { Push(c); }
            void Push(Collision c) { float m = c.impulse.magnitude / car.Body.mass; if (m > 0.5f) Start0(); if (t0 >= 0f && Time.time - t0 <= 0.25f) pushMps += m; }
            void FixedUpdate() { if (t0 >= 0f && sound < 0 && Time.time - t0 > 0.25f) Close(); }
            public void Close()
            {
                if (sound >= 0) return; if (voice.Impacts > 0 && car.Impacts == 0 && broken == null) { try { voice.PlayImpact(5f); car.RegisterImpact(1f); object Get(object o, string f) => o.GetType().GetField(f, System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)?.GetValue(o); broken = $"no shake told: hard hits {resp.HardHits}, now {Time.time:0.00}, sound at {Get(resp, "lastImpactTime")}, scrub at {Get(resp, "lastScrubTime")}, its car is {Get(resp, "car") ?? "nothing"} (ours {car}), the hits were hard {string.Join(",", hards)}, called by hand it counts {car.Impacts}, " + string.Join(", ", told); } catch (System.Exception x) { broken = x.ToString(); } }
                sound = voice.Impacts; shake = car.Impacts;
                var l = resp.Damage; if (l != null) { var hits = l.incidents.Where(i => t0 >= 0f && i.t0 <= t0 + 0.25f && i.dv >= 1f).ToList(); book = hits.Count; bill = hits.Select(i => i.dv).DefaultIfEmpty(0f).Max(); }
                strike = resp.WorstBottom; outRace = p.rivalKind ? p.RivalOut : p.CarOut;
            }
        }

        static string broken;
        static readonly string[] Ears = { "book", "sound", "shake", "wheel/pad", "log", "out" };
        IEnumerator R4Listen()
        {
            var res = new SortedDictionary<string, Dictionary<string, List<Ear>>>(System.StringComparer.Ordinal); var keep = new List<GameObject>(); var speeds = new[] { 30f, 60f, 100f };
            Ear Listen(string what, CurbFlipProbe p, bool rival)
            {
                p.rivalKind = rival; var e = p.gameObject.AddComponent<Ear>(); e.p = p; e.car = p.car; e.resp = p.resp; e.voice = p.gameObject.GetComponent<CollisionAudio>(); if (e.voice == null) e.voice = p.gameObject.AddComponent<CollisionAudio>();
                // as in the game a rival has a driver and no book until it is really hit (DAMAGE-1224's RivalBook opens one)
                if (rival && System.Environment.GetEnvironmentVariable("PSX_CURBFLIP_RIVALBOOK") == "1") { p.resp.Damage = null; p.book = null; var ai = p.gameObject.AddComponent<AIDriver>(); ai.enabled = false; }
                AudioField.SetValue(p.resp, e.voice); jobs.Add(new Job { what = what + (rival ? ", rival" : ", player"), p = p, mph = 0f, hold = 0.25f }); return e;
            }
            foreach (string arm in new[] { "OLD", "NEW" })
                foreach (bool cars in new[] { false, true })
                {
                    Arm(arm); Physics.IgnoreLayerCollision(2, 2, !cars); int nr = 0;
                    foreach (float mph in speeds)
                    {
                        float v = mph * Mph; string at = $", {mph,3:0} mph";
                        void Road(float X) => Sheet("Roads", new[] { X - 30f, X - 10f, X, X + 10f, X + 30f }, -80f, 200f, 4f, (x, z) => 0f, 8, slide);
                        if (cars)
                        {
                            for (int k = 0; k < 12; k++)
                            {
                                float X = laneX; laneX += 14f; Sheet("Roads", new[] { X - 7f, X, X + 7f }, -80f, 120f, 4f, (x, z) => 0f, 8, slide);
                                var hit = Car("standing", new Vector3(X, 0f, 12f), 0f, 0f, (k & 2) != 0, 0.18f, q => 0f); Listen("8 car run into" + at, hit, (k & 2) != 0);
                                Listen("7 into a standing car" + at, Car("ramming", new Vector3(X + (k % 3 - 1) * 0.3f, 0f, 12f - 4.6f - v * (0.3f + k / 720f)), 0f, v, (k & 1) != 0, 0.18f, q => 0f), (k & 1) != 0);
                            }
                            continue;
                        }
                        float back = v * 0.35f + 3f;
                        void Row(string what, float X, float yaw, float dx, float z, float y = 0f)
                        { for (int k = 0; k < 24; k++) { bool rival = (k & 1) != 0; Vector3 d = Quaternion.Euler(0f, yaw, 0f) * Vector3.forward; var p = Car("ear", new Vector3(X + dx, 0f, z) - d * (k * v / 1440f), yaw, v, rival, (k & 2) == 0 ? 0.22f : 0.14f, q => 0f); if (y > 0f) { p.transform.position += Vector3.up * y; p.rb.position = p.transform.position; } Listen(what + at, p, rival); } }
                        { float X = laneX; laneX += 70f; Road(X); Prism("Barriers", Jersey, new Vector3(X, 0f, 10f), Vector3.forward, Vector3.right, 25f, 9, wallPhys); Row("1 concrete, square", X, 0f, 0f, 10f - back); }
                        { float X = laneX; laneX += 70f; Road(X); Prism("Barriers", Jersey, new Vector3(X + 8f, 0f, 60f), Vector3.right, Vector3.forward, 120f, 9, wallPhys); Row("2 concrete, 25 deg", X, 25f, 8f - 1.6f - v * 0.35f * Mathf.Sin(25f * Mathf.Deg2Rad), 0f); }
                        { float X = laneX; laneX += 70f; Road(X); Prism("Guardrail", WBeam, new Vector3(X + 8f, 0f, 60f), Vector3.right, Vector3.forward, 120f, 9, wallPhys); Row("3 steel rail, 25 deg", X, 25f, 8f - 1.6f - v * 0.35f * Mathf.Sin(25f * Mathf.Deg2Rad), 0f); }
                        { float X = laneX; laneX += 70f; Road(X); Block("Trunk", new Vector3(X, 1.5f, 10f), new Vector3(0.5f, 3f, 0.5f), 0f); Row("4 trunk", X, 0f, 0f, 10f - back); }
                        { float X = laneX; laneX += 260f; Sheet("Roads", new[] { X - 80f, X - 20f, X - 7f, X }, -40f, 60f, 6f, (x, z) => 0f, 8, slide); Sheet("Ground", new[] { X, X + 0.22f, X + 0.40f, X + 6f, X + 40f, X + 150f }, -40f, 60f, 4f, (x, z) => x <= X ? 0f : x < X + 0.3f ? 0.11f : 0.15f, 0, slide); Row("5 curb 6 in, square", X, 90f, -back, 0f); }
                        { float X = laneX; laneX += 70f; Road(X); Row("6 floor, dropped 3 m", X, 0f, 0f, -20f, 3f); }
                        nr++;
                    }
                    yield return Drive(1.6f);
                    foreach (var j in jobs)
                    {
                        var e = j.p.GetComponent<Ear>(); e.Close(); e.enabled = false;
                        if (!res.TryGetValue(j.what, out var d)) res[j.what] = d = new Dictionary<string, List<Ear>>(); if (!d.TryGetValue(arm, out var l)) d[arm] = l = new List<Ear>(); l.Add(e);
                        j.p.on = false; j.p.gameObject.SetActive(false); keep.Add(j.p.gameObject);
                    }
                    foreach (var g in made) if (g != null && g.GetComponent<CurbFlipProbe>() == null) Destroy(g); made.Clear(); jobs.Clear(); laneX = 0f; yield return null; yield return null;
                }
            L.AppendLine("  calls in the first 0.25 s of the crash, fewest-most over the cars, PC142 | new   (" + string.Join(", ", Ears) + "); a * marks a listener that fell silent or is called twice");
            int[] Of(Ear e) => new[] { e.book, e.sound, e.shake, e.reported, e.detail, e.outRace ? 1 : 0 };
            foreach (var r in res)
            {
                char what = r.Key[0]; var o = r.Value["OLD"]; var n = r.Value["NEW"]; string line = $"      {r.Key,-40} "; bool bad = false;
                for (int i = 0; i < Ears.Length; i++)
                {
                    int k = i; var a = o.Select(e => Of(e)[k]).ToArray(); var b = n.Select(e => Of(e)[k]).ToArray();
                    int oh = a.Count(x => x > 0), nh = b.Count(x => x > 0); // silent: it did not hear a car that was pushed (or whose wheels struck their stops) by as much as the old rules' median
                    int deaf = n.Count(e => Of(e)[k] == 0 && (e.pushMps >= 2f || (k < 2 && what == '5'))); bool silent = i < 5 && oh > 0 && deaf > n.Count / 6, twice = i < 5 && n.Any(e => e.again > 0) && b.Max() > 1; bad |= silent || twice;
                    line += i < 5 ? $"{Ears[i]} {a.Min()}-{a.Max()} | {b.Min()}-{b.Max()}{(silent ? " *SILENT " + deaf + " of " + n.Count : twice ? " *TWICE" : "")}   " : $"out {oh} | {nh} of {n.Count}";
                }
                var two = n.FirstOrDefault(e => e.told.Count > 1); L.AppendLine(line + (two != null ? "   e.g. " + string.Join(", then ", two.told) : "") + $"   push {F(Med(o.Select(e => e.pushMps)))} | {F(Med(n.Select(e => e.pushMps)))}  bill {F(Med(o.Select(e => e.bill)))} | {F(Med(n.Select(e => e.bill)))} m/s, wheel stop struck {F(Med(o.Select(e => e.strike)))} | {F(Med(n.Select(e => e.strike)))}"); if (bad) CurbFlipCheck.failures++;
            }
            if (!string.IsNullOrEmpty(broken)) L.AppendLine("      the test itself: " + broken); foreach (var g in keep) if (g != null) Destroy(g); Arm("NEW"); Physics.IgnoreLayerCollision(2, 2, false); yield return null; yield return null;
        }
        static readonly System.Reflection.FieldInfo AudioField = typeof(CollisionResponder).GetField("audioVoices", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
    }
}
