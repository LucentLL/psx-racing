using System.Collections.Generic;
using System.Globalization;
using System.Text;
using UnityEngine;
using PSXRacing;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// THE FOUR NUMBERS OF THE OWNER'S REPORT (airace2, 2026-12-25: the AI racers "regularly drive off the road, drivers slow,
    /// or get stuck behind traffic"), per race, the same for the old rules and the new:
    ///   held       - seconds the rivals sat behind a traffic car in its lane at its speed (RacePlayCheckRunner.SamplePasses);
    ///   give       - seconds they were off the gas or on the brake for traffic by any rule, and of those behind a car with no
    ///                line round it (follow). (Tryon, medium, 1 December: give 97 to 115 s a rival in a 300 s race, held 0 to 16.)
    ///   free lifts - times a rival came off the throttle or braked for a third of a second with nothing to do it for: the
    ///                speed its plan allowed over its own by 2 m/s, nothing in its line for 60 m, no slide, no recovery;
    ///   off        - times a rival had every wheel that touched the ground off the pavement, at speed;
    ///   unplanned  - retirements that were not the race's planned mistake (PSX_RACE_NOPLAN=1 leaves only those).
    /// With them what they must not be bought with: metres driven, contacts, damage, head-ons.
    /// A plain class the runner ticks, as AIRaceStats.
    /// </summary>
    public class StreetRaceStats
    {
        class S
        {
            public float lift, liftS, off, offS, offCool, raceS, air; public int lifts, offs, airs;
            public bool liftCounted, offCounted, airCounted;
        }
        readonly Dictionary<CarController, S> of = new Dictionary<CarController, S>();
        readonly Dictionary<string, int> liftWhy = new Dictionary<string, int>();
        /// <summary>Seconds behind a car with no line round it, by what shut each side.</summary>
        readonly Dictionary<string, float> shutS = new Dictionary<string, float>();
        readonly List<string> offAt = new List<string>(), liftAt = new List<string>();
        RaceManager rm;
        CarController player;
        float t0;

        // ---- the pace, traced: every car four times a second (street_trace\<race>.csv in the project's folder; pace.py in the scratch
        // folder, or a spreadsheet: speed on a free road, time to the same place, the gap to the player's car) ----
        readonly StringBuilder trace = new StringBuilder("t,car,player,skill,style,s,kmh,free\n");
        float traceAt;
        const float TraceEveryS = 0.25f;
        /// <summary>Contacts of a rival with the player's car (one a second for the same rival), the ones from behind him, and the
        /// hardest; from 1.5 m/s.</summary>
        int playerContacts, playerRammed; float playerWorst;
        readonly Dictionary<CarController, float> contactAt = new Dictionary<CarController, float>();
        readonly List<string> contactLines = new List<string>();
        public void PlayerContact(CarController rival, float speed)
        {
            if (rival == null || rival == player || player == null || speed < 1.5f) return;
            if (contactAt.TryGetValue(rival, out float at) && Time.time - at < 1f) { contactAt[rival] = Time.time; playerWorst = Mathf.Max(playerWorst, speed); return; }
            contactAt[rival] = Time.time; playerContacts++; playerWorst = Mathf.Max(playerWorst, speed);
            Vector3 lo = player.transform.InverseTransformPoint(rival.transform.position);
            bool ram = lo.z < -1.5f && rival.forwardSpeed > player.forwardSpeed;
            if (ram) playerRammed++;
            var ai = rival.GetComponent<AIDriver>();
            if (contactLines.Count < 24)
                contactLines.Add($"{rival.name} at {Time.time - t0:0}s wp {(ai != null ? ai.PathIndex : -1)}, {speed:0.0} m/s, it was {lo.z:+0.0;-0.0} m along and {lo.x:+0.0;-0.0} across from him, " +
                                 $"{rival.forwardSpeed * 3.6f:0} against his {player.forwardSpeed * 3.6f:0} km/h{(ram ? " - FROM BEHIND" : "")}");
        }

        const float LiftMinS = 0.33f, OffMinS = 0.1f, OffFromMps = 6f, AirMinS = 0.45f, ClearAheadM = 60f;

        /// <summary>(step8Ms in the report: what eight drivers cost a physics step, in the editor - compare rules, not games)</summary>
        public void Begin(RaceManager r, CarController p) { rm = r; player = p; t0 = Time.time; AIDriver.CostOn = true; AIDriver.DriveMs = 0; AIDriver.DriveSteps = 0; System.Array.Clear(AIDriver.DriveHist, 0, AIDriver.DriveHist.Length); }

        public void Tick()
        {
            if (rm == null || rm.path == null) return;
            float dt = Time.fixedDeltaTime;
            if (Time.time >= traceAt)
            {
                traceAt = Time.time + TraceEveryS;
                var inv = CultureInfo.InvariantCulture;
                foreach (var c in rm.allCars)
                {
                    if (c == null || c.Body == null) continue;
                    var ai = c.GetComponent<AIDriver>(); var p = rm.GetProgress(c);
                    if (ai == null || p == null || p.finished || p.retired) continue;
                    bool free = ai.DebugLift <= 0.05f && ai.DebugTrafficBrake <= 0f && !AnythingAhead(c);
                    trace.Append((Time.time - t0).ToString("0.00", inv)).Append(',').Append(c.name.Replace(',', ' ')).Append(',').Append(c == player ? 1 : 0).Append(',')
                         .Append(ai.skill.ToString("0.00", inv)).Append(',').Append(ai.StreetName).Append(',').Append(p.progress.ToString("0.0", inv)).Append(',')
                         .Append((c.forwardSpeed * 3.6f).ToString("0.0", inv)).Append(',').Append(free ? 1 : 0).Append('\n');
                }
            }
            foreach (var c in rm.allCars)
            {
                if (c == null || c == player || c.Body == null) continue;
                var ai = c.GetComponent<AIDriver>(); var p = rm.GetProgress(c);
                if (ai == null || p == null || p.finished || p.retired || !ai.driving) continue;
                if (!of.TryGetValue(c, out var s)) of[c] = s = new S();
                s.raceS += dt;
                if (Time.time - ai.DebugShutAt <= dt * 1.01f)
                {
                    string k = (ai.DebugShutOncoming ? "behind an oncoming car: " : "") + "left " + (string.IsNullOrEmpty(ai.DebugShutL) ? "?" : ai.DebugShutL) + ", right " + (string.IsNullOrEmpty(ai.DebugShutR) ? "?" : ai.DebugShutR);
                    shutS[k] = (shutS.TryGetValue(k, out float sh) ? sh : 0f) + dt;
                }
                float v = c.forwardSpeed;

                // ---- lifts with a free road (after the grid has pulled away) ----
                bool lifting = Time.time - t0 > 4f && v > 8f && (c.throttleInput < 0.5f || c.brakeInput > 0.05f)
                               && ai.DebugTarget > v + 2f && ai.DebugBendSpeed > v + 2f
                               && !ai.MakingMistake && !ai.DebugBackingUp
                               && Mathf.Abs(c.chassisSlipAngle) < 0.12f && Mathf.Abs(c.rearSlipAngle) < 0.12f;
                if (lifting && s.lift <= 0f && AnythingAhead(c)) lifting = false;
                if (lifting)
                {
                    s.lift += dt;
                    if (s.lift >= LiftMinS)
                    {
                        s.liftS += s.liftCounted ? dt : s.lift;
                        if (!s.liftCounted)
                        {
                            s.liftCounted = true; s.lifts++;
                            string why = ai.DebugLift > 0.05f || ai.DebugTrafficBrake > 0f ? ai.DebugGiveWhy ?? "give" : ai.DebugWide > 0.6f ? "running wide" : "no rule";
                            liftWhy[why] = (liftWhy.TryGetValue(why, out int n) ? n : 0) + 1;
                            if (liftAt.Count < 24) liftAt.Add($"{c.name} wp {ai.PathIndex} {v * 3.6f:0} of {ai.DebugTarget * 3.6f:0} km/h th {c.throttleInput:0.0} br {c.brakeInput:0.0} {why}");
                        }
                    }
                }
                else { s.lift = 0f; s.liftCounted = false; }

                // ---- every wheel off the pavement ----
                int ground = 0, tar = 0;
                foreach (var w in c.wheelContacts) if (w.grounded) { ground++; if (w.onRoad) tar++; }
                s.offCool -= dt;
                if (ground >= 2 && tar == 0 && Mathf.Abs(v) > OffFromMps)
                {
                    s.off += dt; s.offS += dt;
                    if (s.off >= OffMinS && !s.offCounted && s.offCool <= 0f)
                    {
                        s.offCounted = true; s.offs++;
                        if (offAt.Count < 24)
                            offAt.Add($"{c.name} at {Time.time - t0:0}s wp {ai.PathIndex} {v * 3.6f:0} km/h lat {ai.DebugRoadLat:+0.0;-0.0}{(ai.MistakeRecent ? " (planned)" : "")}");
                    }
                }
                else if (ground >= 2) { if (s.offCounted) s.offCool = 1.5f; s.off = 0f; s.offCounted = false; }

                // ---- off the ground altogether (the flips and the throws, physics-1225's to cure: here only so that they are seen) ----
                if (ground == 0) { s.air += dt; if (s.air >= AirMinS && !s.airCounted) { s.airCounted = true; s.airs++; } }
                else { s.air = 0f; s.airCounted = false; }
            }
        }

        /// <summary>A car of either stream or a rival in this car's line within 60 m up the road.</summary>
        bool AnythingAhead(CarController c)
        {
            bool In(Rigidbody rb)
            {
                if (rb == null || rb == c.Body || !rb.gameObject.activeInHierarchy) return false;
                Vector3 lo = c.transform.InverseTransformPoint(rb.position);
                return lo.z > 0f && lo.z < ClearAheadM && Mathf.Abs(lo.x) < 2.6f + lo.z * 0.06f && Mathf.Abs(lo.y) < 6f;
            }
            var ts = TrafficSystem.Instance;
            if (ts != null) foreach (var rb in ts.Obstacles) if (In(rb)) return true;
            foreach (var o in rm.allCars) if (o != null && o != c && In(o.Body)) return true;
            return false;
        }

        /// <summary>The race's line: notes for the places, one STREET line for the table.</summary>
        public string Report(float heldS, float giveS, int unplanned, int retired, int rivals, float raced, float fieldMeanM, float leadM, int trafficHits, int hardTrafficHits,
                             int headOns, int carHits, float damage)
        {
            float lifts = 0f, liftS = 0f, offs = 0f, offS = 0f, airs = 0f, wide = 0f; int flashes = 0, far = 0;
            var who = new StringBuilder();
            foreach (var kv in of)
            {
                var s = kv.Value; var ai = kv.Key != null ? kv.Key.GetComponent<AIDriver>() : null;
                lifts += s.lifts; liftS += s.liftS; offs += s.offs; offS += s.offS; airs += s.airs;
                if (ai == null) continue;
                wide += ai.GatherS; flashes += ai.Flashes; far += ai.FarLines;
                who.Append($"{(who.Length > 0 ? "; " : "")}{kv.Key.name} {(ai.StreetName.Length > 0 ? ai.StreetName : "-")} off {s.offs} lifts {s.lifts} gathered {ai.GatherS:0.0}s flashed {ai.Flashes} far {ai.FarLines}");
            }
            RacePlayCheck.Note("STREET RACE, rival by rival: " + who);
            int waits = 0, carries = 0, leans = 0, forced = 0; float tail = 0f, waited = 0f, carriedS = 0f, longest = 0f;
            foreach (var c in rm.allCars) { var ai = c != null ? c.GetComponent<AIDriver>() : null; if (ai != null) { waits += ai.RejoinWaits; waited += ai.RejoinWaitedS; longest = Mathf.Max(longest, ai.RejoinLongestS); forced += ai.RejoinForced; carries += ai.Carries; tail += ai.TailKeptS; leans += ai.LeansEnded; carriedS += ai.CarriedS; } }
            RacePlayCheck.Note($"  put back on the road: {waits} waited for a gap, {waited:0.0} s in all, the longest {longest:0.0} s, {forced} set down with somebody coming after all; carried over missing ground {carries} times, {carriedS:0.0} s; door to door ended by giving way {leans} times; kept off a racer's tail {tail:0.0} s");
            RacePlayCheck.Note($"  contacts with the player's car: {playerContacts}, from behind him {playerRammed}, worst {playerWorst:0.0} m/s{(contactLines.Count > 0 ? ": " + string.Join(" | ", contactLines) : "")}");
            try
            {
                string dir = System.IO.Path.Combine(System.IO.Path.GetDirectoryName(Application.dataPath), "street_trace");
                System.IO.Directory.CreateDirectory(dir);
                string sk = System.Environment.GetEnvironmentVariable("PSX_RACE_SKILL");
                System.IO.File.WriteAllText(System.IO.Path.Combine(dir, $"{TrackCatalog.At(RaceHandoff.TrackIndex).id}_{RacePlayCheck.current.traffic}_{RacePlayCheck.current.seed}{(string.IsNullOrEmpty(sk) ? "" : "_k" + sk)}_{(RacePlayCheck.current.arm ?? "-").Split('@')[0]}.csv"), trace.ToString());
            }
            catch (System.Exception e) { RacePlayCheck.Note("  no trace written: " + e.Message); }
            if (offAt.Count > 0) RacePlayCheck.Note("  off the pavement: " + string.Join(" | ", offAt));
            if (liftAt.Count > 0) RacePlayCheck.Note("  lifts with a free road: " + string.Join(" | ", liftAt));
            var why = new List<string>(); foreach (var kv in liftWhy) why.Add(kv.Key + " " + kv.Value);
            if (why.Count > 0) RacePlayCheck.Note("  ...by rule: " + string.Join(", ", why));
            var shut = new List<KeyValuePair<string, float>>(shutS); shut.Sort((a, b) => b.Value.CompareTo(a.Value));
            var sh2 = new List<string>(); float follow = 0f;
            for (int i = 0; i < shut.Count; i++) { follow += shut[i].Value; if (i < 14) sh2.Add($"{shut[i].Key} {shut[i].Value:0.0}s"); }
            if (sh2.Count > 0) RacePlayCheck.Note("  no line round the car ahead, by what shut each side: " + string.Join(" | ", sh2));
            string F(float x, string f = "0") => x.ToString(f, CultureInfo.InvariantCulture);
            // a fixed row (tools/race-street-check.ps1 adds it up): name=value, no spaces in a value
            return $"STREET venue={TrackCatalog.At(RaceHandoff.TrackIndex).id} traffic={(string.IsNullOrEmpty(RacePlayCheck.current.traffic) ? "HOUR" : RacePlayCheck.current.traffic)} " +
                   $"seed={RacePlayCheck.current.seed} arm={RacePlayCheck.current.arm ?? "-"} raced={F(raced)} rivals={rivals} heldS={F(heldS)} giveS={F(giveS)} followS={F(follow)} freeLifts={F(lifts)} freeLiftSecs={F(liftS, "0.0")} " +
                   $"offRoad={F(offs)} offRoadSecs={F(offS, "0.0")} unplanned={unplanned} retired={retired} meanM={F(fieldMeanM)} leadM={F(leadM)} trafficHits={trafficHits} hardTrafficHits={hardTrafficHits} " +
                   $"headOns={headOns} carHits={carHits} playerHits={playerContacts} playerRammed={playerRammed} damage={F(damage)} airborne={F(airs)} gatheredS={F(wide, "0.0")} flashes={flashes} farLines={far} step8Cut={(AIDriver.DriveTrimmedMs() * 8).ToString("0.000", System.Globalization.CultureInfo.InvariantCulture)} step8Ms={F(AIDriver.DriveSteps > 0 ? (float)(AIDriver.DriveMs / AIDriver.DriveSteps * 8.0) : 0f, "0.000")}";
        }
    }
}
