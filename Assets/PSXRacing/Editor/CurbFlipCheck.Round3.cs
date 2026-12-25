using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// CURBS AND FLIPS, ROUND 3 (physics-1225): several versions of the rules over the same cases in one run.
    ///   r3 which rule  the cases where the new rules did worse than the old ones, with one rule at a time taken out
    ///   r3 banks       square and slanting into banks: how much of the climb the wheel's stop may give in a tick
    ///   r3 hills       hills, dips, long ramps, jumps and landings: they must stay as they are
    /// </summary>
    public partial class CurbFlipRunner
    {
        /// <summary>One version of the rules: "OLD", "NEW", "no chin" (NEW without it), "rise 1.0" (NEW with that limit).</summary>
        static void Arm(string a)
        {
            Rules(a != "OLD"); CarController.StopRiseMps = 1.5f;
            if (a == "no chin") GhostContactFilter.ChinRule = false;
            if (a == "no bank") GhostContactFilter.BankRule = false;
            GhostContactFilter.BankFromY = 0.927f; GhostContactFilter.BankFullY = 0.743f;   // 22 to 42 degrees
            if (a.StartsWith("from ")) { float d = float.Parse(a.Substring(5)); GhostContactFilter.BankFromY = Mathf.Cos(d * Mathf.Deg2Rad); GhostContactFilter.BankFullY = Mathf.Cos((d + 13f) * Mathf.Deg2Rad); }
            if (a == "no floor") GhostContactFilter.FloorRule = false;
            if (a.StartsWith("22-")) GhostContactFilter.BankFullY = Mathf.Cos(float.Parse(a.Substring(3)) * Mathf.Deg2Rad);
            if (a == "no built") GhostContactFilter.BuiltRule = false;
            GhostContactFilter.BuiltUpMps = a.StartsWith("built ") ? float.Parse(a.Substring(6), System.Globalization.CultureInfo.InvariantCulture) : 1f;
            if (a == "no stop") CarController.StopFaces = false;
            if (a == "no cap") GhostContactFilter.OutOfSolidCap = false;
            if (a == "no net") CarFlight.NetOn = false;
            if (a == "no late") DamageLedger.LateOpen = false;
            if (a == "no sweep") CarController.RivalSweep = false;
            CarController.AirMode = a == "OLD" || a == "air swept" ? 0 : a == "air all" ? 2 : 1;
            if (a.StartsWith("rise ")) CarController.StopRiseMps = float.Parse(a.Substring(5), System.Globalization.CultureInfo.InvariantCulture);
        }

        /// <summary>It lost more than 22 mph of its level speed in one step and the damage file bills less than half of that.</summary>
        static bool Free(CurbFlipProbe p) => p.lostLevel > 10f && p.bill < 0.5f * p.lostLevel;

        /// <summary>Builds and drives one scene per arm; the rows are the cars' names, a line per arm under each.</summary>
        IEnumerator Arms(string[] arms, float seconds, System.Action build)
        {
            var res = new Dictionary<string, Dictionary<string, List<CurbFlipProbe>>>(); var keep = new List<GameObject>();
            foreach (var a in arms)
            {
                Arm(a); build(); yield return Drive(seconds);
                foreach (var j in jobs)
                {
                    if (!res.TryGetValue(j.what, out var d)) res[j.what] = d = new Dictionary<string, List<CurbFlipProbe>>();
                    if (!d.TryGetValue(a, out var l)) d[a] = l = new List<CurbFlipProbe>(); l.Add(j.p);
                    j.p.on = false; j.p.gameObject.SetActive(false); keep.Add(j.p.gameObject);
                }
                foreach (var g in made) if (g != null && g.GetComponent<CurbFlipProbe>() == null) Destroy(g);
                made.Clear(); jobs.Clear(); laneX = 0f; yield return null; yield return null;
            }
            foreach (var r in res)
            {
                L.AppendLine($"  {r.Key}  ({r.Value.First().Value.Count} cars)");
                foreach (var a in r.Value)
                {
                    var s = a.Value; var up = s.OrderByDescending(p => p.peak).First();
                    L.AppendLine($"      {a.Key,-9} up {F(s.Max(p => p.peak) * Ft),5} ft (median {F(Med(s.Select(p => p.peak)) * Ft),5})  climb {F(s.Max(p => p.vyMax) * Ft, "0"),3} ft/s  tilt {F(s.Max(p => p.tilt), "0"),3} deg  in the air {F(Med(s.Select(p => p.airS)), "0.00")} s  " +
                                 $"lost in a step {F(s.Max(p => p.dvMax) / Mph, "0"),2} mph ({s.Count(p => p.jolts > 0)} over 22, {s.Count(Free)} not billed)  no hit {s.Count(p => p.touches == 0),2} race over {s.Count(p => p.OverThen),2} now {s.Count(p => p.OverNow),2}{(s.Any(p => p.OverThen && !p.OverNow) ? " (let off: took at most " + F(s.Where(p => p.OverThen && !p.OverNow).Max(p => p.OverTook)) + ")" : "")} rolled {s.Count(p => p.tilt > 90f),2}  bill {F(s.Min(p => p.bill)),4} to {F(s.Max(p => p.bill)),4} ({s.Count(p => p.bill >= 28f)} dead)  after {F(Med(s.Select(p => p.endV.magnitude)) / Mph, "0"),3} mph  box in the ground {F(s.Max(p => p.sink) * 100f, "0"),3} cm  hardest touch up {F(up.shove * Ft)} ft/s by {up.shoveBy}{(s.Any(p => p.low < -1.2f) ? "  THROUGH THE GROUND " + s.Count(p => p.low < -1.2f) : "")}");
                }
                if (r.Value.Any(a => a.Value.Any(p => p.OverThen && !p.OverNow && (p.bill >= 5f || p.OverTook >= DamageRules.FailPushMps)))) { CurbFlipCheck.failures++; L.AppendLine("      FAIL: a real hit no longer ends the race"); }
                if (r.Value.TryGetValue("NEW", out var nw))
                {
                    if (nw.Count(Free) > 0) { L.Append("      a loss of speed the damage file never sees:\n" + nw.First(Free).Jolt()); if (!r.Value.TryGetValue("OLD", out var ow) || nw.Count(Free) > ow.Count(Free)) CurbFlipCheck.failures++; }
                    if (nw.Any(p => p.low < -1.2f)) CurbFlipCheck.failures++;
                    var w = nw.OrderByDescending(p => p.peak).First(); if (w.peak * Ft > 6f) L.Append(w.Climb());
                    if (r.Value.TryGetValue("OLD", out var od)) { var j = nw.OrderByDescending(p => p.dvMax).First(); if (j.dvMax > od.Max(p => p.dvMax) * 1.3f + 4f || (j.dvMax > 15f && (r.Key.Contains("curb") || r.Key.Contains("ramp")))) L.Append(j.Jolt()); }
                }
            }
            foreach (var g in keep) if (g != null) Destroy(g);
            Arm("NEW"); yield return null; yield return null;
        }

        IEnumerator R3Which()
        {
            Physics.IgnoreLayerCollision(2, 2, true);
            var arms = new[] { "OLD", "NEW", "no floor", "no late" };
            // along and into: the wall's foot at x = 0, the cars of both kinds from the left
            void Into(string what, float mph, float deg, bool flat)
            {
                Sheet("Roads", Enumerable.Range(-8, 24).Select(i => i * 10f).ToArray(), -60f, 330f, 6f, (x, z) => 0f, 8, slide);
                if (what == "guardrail") Prism("Guardrail", WBeam, new Vector3(0f, 0f, 135f), Vector3.right, Vector3.forward, 190f, 9, wallPhys);
                else Prism("WallColl", Jersey, new Vector3(0.25f, 0f, 135f), Vector3.right, Vector3.forward, 190f, 9, wallPhys);
                for (int k = 0; k < 24; k++)
                {
                    float v = mph * Mph; Vector3 dir = Quaternion.Euler(0f, deg, 0f) * Vector3.forward;
                    float need = (v * (0.4f + (k / 2) / 720f) + 2.6f) * dir.x + 1f;
                    var p = Car(what, new Vector3(-need, 0f, 0f), deg, v, false, (k & 1) == 0 ? 0.22f : 0.14f, q => 0f); p.wallX = 0f;
                    jobs.Add(new Job { what = $"{what}, {mph:0} mph, {deg:0} deg", p = p, mph = 0f, ang = deg, hold = 0.25f });
                }
            }
            foreach (var (w, mph, deg) in new[] { ("guardrail", 150f, 25f), ("guardrail", 100f, 25f), ("guardrail", 100f, 10f), ("jersey", 130f, 20f), ("jersey", 150f, 90f) })
                yield return Arms(arms, 2f, () => Into(w, mph, deg, true));
            // the owner's curb, square on at 90, the low car
            yield return Arms(arms, 2.4f, () =>
            {
                Sheet("Roads", new[] { -80f, -40f, -20f, -7f, 0f }, -40f, 60f, 6f, (x, z) => 0f, 8, slide);
                float G(Vector3 p) => p.x <= 0f ? 0f : p.x < 0.22f ? p.x * 0.5f : p.x < 0.40f ? Mathf.Lerp(0.11f, 0.15f, (p.x - 0.22f) / 0.18f) : 0.15f;
                var xs = new List<float> { 0f, 0.22f, 0.40f }; for (float d = 4f; d <= 160f; d += 8f) xs.Add(d);
                Sheet("Ground", xs.ToArray(), -40f, 60f, 4f, (x, z) => G(new Vector3(x, 0f, 0f)), 0, slide);
                for (int k = 0; k < 24; k++) { float v = 90f * Mph; var p = Car("curb", new Vector3(-(v * (0.5f + k / 1440f) + 3.6f), 0f, 0f), 90f, v, false, 0.14f, G); jobs.Add(new Job { what = "6 in curb, 90 mph square, the low car", p = p, mph = 0f, ang = 90f, hold = 0.25f }); }
            });
            Physics.IgnoreLayerCollision(2, 2, false);
        }

        void Bank(float high, float deg, float mph, float a)
        {
            float run = high / Mathf.Tan(deg * Mathf.Deg2Rad); float G(Vector3 p) => p.x <= 0f ? 0f : p.x < run ? high * p.x / run : high;
            Sheet("Roads", new[] { -80f, -40f, -20f, -7f, 0f }, -80f, 200f, 6f, (x, z) => 0f, 8, slide);
            var xs = new List<float> { 0f, run * 0.5f, run }; for (float d = 6f; d <= 160f; d += 8f) xs.Add(run + d);
            Sheet("Ground", xs.ToArray(), -80f, 200f, 4f, (x, z) => G(new Vector3(x, 0f, 0f)), 0, slide);
            Vector3 dir = Quaternion.Euler(0f, a, 0f) * Vector3.forward; float v = mph * Mph;
            for (int k = 0; k < 16; k++)
            {
                var p = Car("bank", new Vector3(-((v * (0.5f + (k / 2) / 480f) + 2.6f) * dir.x + 1f), 0f, 0f), a, v, false, (k & 1) == 0 ? 0.22f : 0.14f, G);
                jobs.Add(new Job { what = $"bank {deg:0} deg, {high:0} m high, {mph:0} mph, {(a > 80f ? "square" : "at 30 deg")}", p = p, mph = 0f, ang = a, hold = 0.25f });
            }
        }

        IEnumerator R3Banks()
        {
            Physics.IgnoreLayerCollision(2, 2, true);
            string row = System.Environment.GetEnvironmentVariable("PSX_CURBFLIP_ROW") ?? "";   // "1" or "4": that height only (a run is short); "fade" compares
            foreach (float high in new[] { 1f, 4f }.Where(h => row == "" || row == "fade" || row == h.ToString("0")))
                foreach (float deg in row == "fade" ? new[] { 28f, 32f, 35f, 38f } : new[] { 15f, 20f, 25f, 30f, 35f, 45f })
                    foreach (var (mph, a) in new[] { (60f, 90f), (90f, 90f), (90f, 30f) })
                    {
                        if (high > 2f && a < 80f) continue;
                        yield return Arms(row == "fade" ? new[] { "OLD", "NEW", "22-39", "22-37" } : new[] { "OLD", "NEW" }, 3f, () => Bank(high, deg, mph, a));
                    }
            Physics.IgnoreLayerCollision(2, 2, false);
        }

        /// <summary>Everything a road may do to a car: old and new must print the same.</summary>
        /// <summary>Stands the car on its own ground, tilted as the ground is there (Car() puts it at height 0, level).</summary>
        static CurbFlipProbe OnRoad(CurbFlipProbe p)
        {
            Vector3 at = p.transform.position, f = Vector3.forward;
            float a = p.groundY(at - f * 1.3f), b = p.groundY(at + f * 1.3f);
            at.y = p.groundY(at) + 0.02f; var rot = Quaternion.LookRotation(new Vector3(0f, b - a, 2.6f));
            p.transform.SetPositionAndRotation(at, rot); p.rb.position = at; p.rb.rotation = rot; p.rb.linearVelocity = rot * f * p.rb.linearVelocity.magnitude;
            return p;
        }

        static string[] HillArms => (System.Environment.GetEnvironmentVariable("PSX_CURBFLIP_ARMS") ?? "") == "" ? new[] { "OLD", "NEW" } : System.Environment.GetEnvironmentVariable("PSX_CURBFLIP_ARMS").Split(',');
        IEnumerator R3Hills()
        {
            Physics.IgnoreLayerCollision(2, 2, true);
            // "many": 16 cars of each kind a row instead of 6 of the player's, so that a roll in a row says something
            bool many = System.Environment.GetEnvironmentVariable("PSX_CURBFLIP_ROW") == "many"; int cars = many ? 16 : 6; var whose = many ? new[] { false, true } : new[] { false };
            // a grade of s that begins and ends over a curve of c metres; height along z
            float Ramp(float z, float s, float c, float len) { float a = Mathf.Clamp(z, 0f, c); float y = s * a * a / (2f * c); if (z > c) y += s * (Mathf.Min(z, len) - c); if (z > len) { float b = Mathf.Min(z - len, c); y += s * b - s * b * b / (2f * c); } return y; }
            var kinds = new (string what, System.Func<float, float> y)[]
            {
                ("foot of a 12 % grade, 12 m curve", z => Ramp(z - 60f, 0.12f, 12f, 80f)),
                ("foot of a 20 % grade, 20 m curve", z => Ramp(z - 60f, 0.20f, 20f, 60f)),
                ("sag -8 to +8 %, no curve at all", z => Mathf.Abs(z - 80f) * 0.08f),
                ("crest +8 to -8 %, no curve at all", z => -Mathf.Abs(z - 80f) * 0.08f),
                ("humps 1 m high, 40 m long", z => 0.5f - 0.5f * Mathf.Cos(Mathf.Max(0f, z) / 40f * 2f * Mathf.PI)),
                ("jump ramp 15 %, 20 m, then down 1.5 m", z => z < 60f ? 0f : z < 80f ? (z - 60f) * 0.15f : 1.5f),
            };
            foreach (var kind in kinds)
                yield return Arms(HillArms, 4.5f, () =>
                {
                    foreach (float mph in new[] { 40f, 70f, 100f, 130f })
                    {
                        float X = laneX; laneX += 40f; float G(Vector3 p) => kind.y(p.z);
                        Sheet("Roads", new[] { X - 12f, X - 4f, X, X + 4f, X + 12f }, -40f, 420f, 4f, (x, z) => kind.y(z), 8, slide);
                        foreach (bool rival in whose) for (int k = 0; k < cars; k++) jobs.Add(new Job { what = $"{kind.what}, {mph:0} mph{(rival ? ", rivals" : "")}", p = OnRoad(Car("hill", new Vector3(X, 0f, -20f - k * 0.13f), 0f, mph * Mph, rival, (k & 1) == 0 ? 0.22f : 0.14f, G)), mph = mph, hold = 0.25f });
                    }
                });
            // over a ledge onto flat ground, a down slope and an up slope, at speed (flat to z = 40, then drop metres lower)
            foreach (float slope in new[] { 0f, -0.25f, 0.25f })
                yield return Arms(HillArms, 3f, () =>
                {
                    foreach (float drop in new[] { 0.5f, 1f, 2f, 3f })
                    {
                        float X = laneX; laneX += 40f; float d0 = drop; float G(Vector3 p) => p.z < 40f ? 0f : (p.z - 40f) * slope - d0;
                        Sheet("Roads", new[] { X - 12f, X - 4f, X, X + 4f, X + 12f }, -60f, 40f, 4f, (x, z) => 0f, 8, slide);
                        Sheet("Roads", new[] { X - 12f, X - 4f, X, X + 4f, X + 12f }, 40f, 420f, 4f, (x, z) => (z - 40f) * slope - d0, 8, slide);
                        foreach (bool rival in whose) for (int k = 0; k < cars; k++)
                        {
                            float v = 60f * Mph;
                            var p = Car("drop", new Vector3(X, 0f, 40f - v * 0.6f - k * 0.13f), 0f, v, rival, (k & 1) == 0 ? 0.22f : 0.14f, G);
                            jobs.Add(new Job { what = $"off a ledge of {F(drop)} m at 60 mph onto {(slope == 0f ? "the flat" : slope < 0f ? "a 14 deg down slope" : "a 14 deg up slope")}{(rival ? ", rivals" : "")}", p = p, mph = 0f, hold = 0.25f });
                        }
                    }
                });
            Physics.IgnoreLayerCollision(2, 2, false);
        }
    }
}
