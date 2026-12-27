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
    ///   unplanned  - retirements that were not the race's planned mistake (PSX_RACE_NOPLAN=1 leaves only those);
    ///   stand      - seconds under 15 km/h, more than 3 s at a time, with something within 30 m ahead (StreetRaceStats.Stand.cs part
    ///                below). "held" never counted it: Little Switzerland at MEDIUM read held 0 with six cars standing in a hairpin.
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
        /// <summary>Who drove what, and where the gates of a checkpoint race lie along it: for the time lost against the same car
        /// alone (the scratch folder's losses.py).</summary>
        string CarsAndGates()
        {
            var inv = CultureInfo.InvariantCulture;
            var sb = new StringBuilder("car,player,spec,skill,vmax_kmh,ceiling_kmh\n");
            float his = player != null ? player.BuildTopSpeedMps : 0f;
            foreach (var c in rm.allCars)
            {
                var ai = c != null ? c.GetComponent<AIDriver>() : null; if (ai == null) continue;
                float top = ai.AsHim || (AIDriver.FlatOutOn && !ai.OldRules) ? AIDriver.FlatOutCap(ai.skill, his, c.BuildTopSpeedMps) : AIDriver.TargetSpeedCap(ai.skill, his);
                sb.Append(c.name).Append(',').Append(c == player ? 1 : 0).Append(',').Append(c.activeSpec != null ? c.activeSpec.id : "").Append(',').Append(ai.skill.ToString("0.000", inv)).Append(',')
                  .Append((c.BuildTopSpeedMps * 3.6f).ToString("0", inv)).Append(',').Append((Mathf.Min(top, c.BuildTopSpeedMps) * 3.6f).ToString("0", inv)).Append('\n');
            }
            var cp = CheckpointRace.Active;
            var legs = cp != null ? typeof(CheckpointRace).GetField("legM", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)?.GetValue(cp) as float[] : null;
            if (legs != null) { float at = 0f; for (int k = 1; k < legs.Length; k++) { at += legs[k]; sb.Append("GATE,").Append(k).Append(',').Append(cp.gates[k].name).Append(',').Append(at.ToString("0.0", inv)).Append('\n'); } }
            return sb.ToString();
        }
        readonly StringBuilder trace = new StringBuilder("t,car,player,skill,style,s,kmh,free,at,lat,gas,brake,rule,aim,round,pick\n");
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
        public void Begin(RaceManager r, CarController p) { rm = r; player = p; t0 = Time.time; AIDriver.CostOn = true; AIDriver.WidePassS = 0f; AIDriver.TailsLetGo = 0; AIDriver.DriveMs = 0; AIDriver.DriveSteps = 0; AIDriver.LimitMet = 0; AIDriver.KeptRight = 0; AIDriver.NoseBackUps = 0; AIDriver.SidePushesHeld = 0f; AIDriver.DropInSpared = 0f; AIDriver.DropInFront = 0f; AIDriver.RoomsMade = 0; AIDriver.RoomEased = 0f; AIDriver.LanesHeld = AIDriver.LanesHeldBeside = AIDriver.LaneHoldMax = 0f; AIDriver.LaneHolds = AIDriver.LaneHoldsHim = AIDriver.DodgesTurned = 0; System.Array.Clear(AIDriver.DriveHist, 0, AIDriver.DriveHist.Length); }

        public void Tick()
        {
            if (rm == null || rm.path == null) return;
            float dt = Time.fixedDeltaTime;
            if (Time.time >= traceAt)
            {
                traceAt = Time.time + TraceEveryS;
                var inv = CultureInfo.InvariantCulture;
                Pace();
                LookRound();
                foreach (var c in rm.allCars)
                {
                    if (c == null || c.Body == null) continue;
                    var ai = c.GetComponent<AIDriver>(); var p = rm.GetProgress(c);
                    if (ai == null || p == null || p.finished || p.retired) { CloseStand(c); continue; }
                    Stand(c, ai);
                    if (c != player) Door(c, ai);
                    where.TryGetValue(c, out var at);
                    bool free = ai.DebugLift <= 0.05f && ai.DebugTrafficBrake <= 0f && !AnythingAhead(c);
                    trace.Append((Time.time - t0).ToString("0.00", inv)).Append(',').Append(c.name.Replace(',', ' ')).Append(',').Append(c == player ? 1 : 0).Append(',')
                         .Append(ai.skill.ToString("0.00", inv)).Append(',').Append(ai.StreetName).Append(',').Append(p.progress.ToString("0.0", inv)).Append(',')
                         .Append((c.forwardSpeed * 3.6f).ToString("0.0", inv)).Append(',').Append(free ? 1 : 0).Append(',')
                         .Append(at.s.ToString("0.0", inv)).Append(',').Append(at.lat.ToString("0.00", inv)).Append(',').Append(c.throttleInput.ToString("0.00", inv)).Append(',')
                         .Append(c.brakeInput.ToString("0.00", inv)).Append(',').Append(ai.DebugGiveWhy ?? "").Append(',')
                         .Append(ai.DebugAimLine.ToString("0.00", inv)).Append(',').Append(ai.DebugAimRb != null ? ai.DebugAimRb.name.Replace(',', ' ') : "").Append(',')
                         .Append(float.IsNaN(ai.DebugAimPick) ? "" : ai.DebugAimPick.ToString("0.00", inv)).Append('\n');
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

        // ---- STANDING, and what the first one saw (12-25) ----
        const float StandMps = 15f / 3.6f, StandMinS = 3f, StandAheadM = 30f, StandFromS = 5f, SeenM = 90f, SeenAcrossM = 2.9f, TrafficNearM = 60f;
        const int LooksKept = 64;   // 16 s at four a second
        struct Place { public float s, lat; }
        struct Look { public float t, s, v, gas, brake, gap, dist, across, theirs; public bool any, oncoming; public string what, theirWhy, rule, left, right; }
        class St { public readonly List<Look> last = new List<Look>(); public float since = -1f, atS; public int n, ahead; }
        class Ev { public string car; public bool him; public float t, dur, s; public Look saw; public bool hasSaw; }
        readonly Dictionary<CarController, Place> where = new Dictionary<CarController, Place>();
        readonly Dictionary<CarController, St> stand = new Dictionary<CarController, St>();
        readonly List<Ev> stands = new List<Ev>();
        readonly List<TrafficSystem.DebugCar> cars = new List<TrafficSystem.DebugCar>();
        /// <summary>The traffic within 60 m of a racer, four times a second (the file with _traffic behind its name): the racers alone could not say what stood first.</summary>
        readonly StringBuilder traffic = new StringBuilder("t,car,id,way,at,lat,kmh,gap,ahead_kmh,rule,temper\n");

        // WAS THE RACE STARVED (12-25: ten programs on the same processors): race seconds a real second, and in the worst 10 s of it;
        // and pictures a race second, for the rules that run once a picture. Under 1 the race is thrown away.
        float realFrom = -1f, gameFrom, winReal, winGame, paceWorst = 99f; int framesFrom;
        void Pace()
        {
            float real = Time.realtimeSinceStartup;
            if (realFrom < 0f) { realFrom = winReal = real; gameFrom = winGame = Time.time; framesFrom = Time.frameCount; return; }
            if (real - winReal < 10f) return;
            paceWorst = Mathf.Min(paceWorst, (Time.time - winGame) / (real - winReal)); winReal = real; winGame = Time.time;
        }
        string PaceReport()
        {
            var inv = CultureInfo.InvariantCulture; float real = Mathf.Max(Time.realtimeSinceStartup - realFrom, 0.01f), game = Mathf.Max(Time.time - gameFrom, 0.01f);
            return $"pace={(game / real).ToString("0.00", inv)} paceWorst={Mathf.Min(paceWorst, game / real).ToString("0.00", inv)} pics={((Time.frameCount - framesFrom) / game).ToString("0", inv)}";
        }

        /// <summary>INTO A DOOR (12-25): four times a second, does the line this rival steers for come nearer than touching to a racer beside it
        /// that it does not touch now. Asked of the line itself, so it does not matter which rule should have answered.</summary>
        int doors, doorsHim; readonly List<string> doorAt = new List<string>();
        void Door(CarController c, AIDriver ai)
        {
            if (!where.TryGetValue(c, out var me) || c.forwardSpeed < 5f) return;
            foreach (var kv in where)
            {
                var o = kv.Key; if (o == c) continue;
                float dz = Up(me.s, kv.Value.s), off = kv.Value.lat - me.lat, w = 1.75f;
                if (Mathf.Abs(dz) > 4.6f || Mathf.Abs(off) < w || Mathf.Abs(off) > 6f || Mathf.Abs(c.transform.position.y - o.transform.position.y) > 3f) continue;
                float aim = ai.DebugAimLine - me.lat;
                if (aim > 0f != off > 0f || Mathf.Abs(aim) < Mathf.Abs(off) - w + 0.1f) continue;
                doors++; if (o == player) doorsHim++;
                if (doorAt.Count < 16 && (o == player || doorAt.Count < 8)) doorAt.Add($"{c.name} at {Time.time - t0:0.0} s toward {o.name}: {Mathf.Abs(off) - w:0.0} m between them, aims {Mathf.Abs(aim):0.0} m over, rule {ai.DebugGiveWhy ?? "none"}");
            }
        }

        Place PlaceOf(Vector3 pos)
        {
            int i = rm.path.NearestIndex(pos); Vector3 t = rm.path.GetTangent(i), d = pos - rm.path.GetPoint(i);
            return new Place { s = i * rm.path.spacing + Vector3.Dot(d, t), lat = Vector3.Dot(d, Vector3.Cross(Vector3.up, t).normalized) };
        }

        float Up(float from, float to)
        {
            float d = to - from, total = rm.path.TotalLength;
            if (!rm.path.HasEnds) { if (d > total * 0.5f) d -= total; else if (d < -total * 0.5f) d += total; }
            return d;
        }

        void LookRound()
        {
            var inv = CultureInfo.InvariantCulture;
            where.Clear();
            foreach (var c in rm.allCars) if (c != null && c.gameObject.activeInHierarchy) where[c] = PlaceOf(c.transform.position);
            cars.Clear();
            var ts = TrafficSystem.Instance; if (ts == null) return;
            ts.DebugCars(cars);
            for (int i = 0; i < cars.Count; i++)
            {
                var o = cars[i]; if (o.rb == null) continue;
                if (o.wrecked) { var w = PlaceOf(o.rb.position); o.s = w.s; o.latNow = w.lat; o.speed = o.rb.linearVelocity.magnitude; cars[i] = o; }
                bool near = false;
                foreach (var c in where.Keys) if ((c.transform.position - o.rb.position).sqrMagnitude < TrafficNearM * TrafficNearM) { near = true; break; }
                if (!near) continue;
                traffic.Append((Time.time - t0).ToString("0.00", inv)).Append(',').Append(o.rb.name).Append(',').Append(o.rb.GetHashCode()).Append(',').Append(o.dir).Append(',')
                       .Append(o.s.ToString("0.0", inv)).Append(',').Append(o.latNow.ToString("0.00", inv)).Append(',').Append((o.speed * 3.6f).ToString("0.0", inv)).Append(',')
                       .Append((o.gap < 999f ? o.gap : 999f).ToString("0.0", inv)).Append(',').Append((o.leaderV * 3.6f).ToString("0.0", inv)).Append(',').Append(o.why).Append(',').Append(o.temper).Append('\n');
            }
        }

        /// <summary>The nearest thing up the road in this car's way: traffic of either stream, a wreck, a racer.</summary>
        Look Ahead(CarController c, AIDriver ai)
        {
            var me = where[c];
            var l = new Look { t = Time.time - t0, s = me.s, v = c.forwardSpeed, gas = c.throttleInput, brake = c.brakeInput, gap = SeenM, rule = ai.DebugGiveWhy ?? "none" };
            if (Time.time - ai.DebugShutAt < 0.3f) { l.left = ai.DebugShutL; l.right = ai.DebugShutR; }
            foreach (var o in cars)
            {
                if (o.rb == null) continue;
                float d = Up(me.s, o.s); if (d < 0.5f || d >= l.gap || Mathf.Abs(o.latNow - me.lat) > SeenAcrossM) continue;
                l.any = true; l.gap = d; l.across = o.latNow - me.lat; l.theirs = o.speed; l.oncoming = o.dir < 0; l.what = o.rb.name; l.theirWhy = o.why;
                l.dist = Vector3.Distance(c.transform.position, o.rb.position);
            }
            foreach (var kv in where)
            {
                if (kv.Key == c) continue;
                float d = Up(me.s, kv.Value.s); if (d < 0.5f || d >= l.gap || Mathf.Abs(kv.Value.lat - me.lat) > SeenAcrossM) continue;
                l.any = true; l.gap = d; l.across = kv.Value.lat - me.lat; l.theirs = kv.Key.forwardSpeed; l.oncoming = false; l.what = kv.Key.name; l.theirWhy = "";
                l.dist = Vector3.Distance(c.transform.position, kv.Key.transform.position);
            }
            return l;
        }

        void Stand(CarController c, AIDriver ai)
        {
            if (!where.ContainsKey(c)) return;
            if (!stand.TryGetValue(c, out var st)) stand[c] = st = new St();
            var l = Ahead(c, ai);
            st.last.Add(l); if (st.last.Count > LooksKept) st.last.RemoveAt(0);
            if (Time.time - t0 > StandFromS && Mathf.Abs(l.v) < StandMps)
            {
                if (st.since < 0f) { st.since = l.t; st.atS = l.s; st.n = st.ahead = 0; }
                st.n++; if (l.any && l.dist <= StandAheadM) st.ahead++;
                if (l.t - st.since > StandMinS && !Open(c, st)) Begin(c, st);
            }
            else CloseStand(c);
        }

        bool Open(CarController c, St st) { foreach (var e in stands) if (e.car == c.name && e.t == st.since) return true; return false; }

        /// <summary>It has stood 3 s: when it began to brake for this, and what was ahead of it then.</summary>
        void Begin(CarController c, St st)
        {
            var e = new Ev { car = c.name, him = c == player, t = st.since, s = st.atS };
            int i = st.last.FindIndex(x => x.t >= st.since);
            while (i > 0 && (st.last[i - 1].brake > 0.05f || st.last[i - 1].gas < 0.3f)) i--;
            if (i >= 0) { e.saw = st.last[i]; e.hasSaw = true; }
            stands.Add(e);
        }

        void CloseStand(CarController c)
        {
            if (c == null || !stand.TryGetValue(c, out var st) || st.since < 0f) return;
            float end = Time.time - t0;
            for (int i = stands.Count - 1; i >= 0; i--)
                if (stands[i].car == c.name && stands[i].t == st.since)
                {
                    if (st.ahead * 2 < st.n) stands.RemoveAt(i); else stands[i].dur = end - st.since;   // (nothing ahead of it for most of it: that is another fault)
                    break;
                }
            st.since = -1f;
        }

        /// <summary>The report's part: seconds standing (rivals, him), and for each jam the first car of it and what it saw.</summary>
        string StandReport()
        {
            foreach (var c in rm.allCars) CloseStand(c);
            stands.Sort((a, b) => a.t.CompareTo(b.t));
            float sum = 0f, him = 0f, longest = 0f; int n = 0; string who = "";
            foreach (var e in stands) { if (e.him) { him += e.dur; continue; } sum += e.dur; n++; if (e.dur > longest) { longest = e.dur; who = $"{e.car} at {e.t:0} s, {e.s:0} m"; } }
            RacePlayCheck.Note($"STANDING (under 15 km/h for more than 3 s, something within 30 m ahead): rivals {sum:0} s in {n} times, the longest {longest:0.0} s{(who.Length > 0 ? " (" + who + ")" : "")}; the player's car {him:0} s");
            for (int i = 0; i < stands.Count; i++)
            {
                var e = stands[i]; bool first = true;
                // (a jam: whoever stood within 15 s and 150 m of an earlier one stands behind that one)
                for (int k = 0; k < i && first; k++) if (e.t < stands[k].t + Mathf.Max(stands[k].dur, 15f) && Mathf.Abs(Up(stands[k].s, e.s)) < 150f) first = false;
                if (!first) { RacePlayCheck.Note($"    behind it: {e.car} {e.t:0.0} s, {e.s:0} m, {e.dur:0.0} s"); continue; }
                var l = e.saw;
                RacePlayCheck.Note($"  FIRST TO STAND: {e.car} from {e.t:0.0} s at {e.s:0} m for {e.dur:0.0} s; it came off the gas at {l.t:0.0} s, {l.v * 3.6f:0} km/h, rule {l.rule}" +
                    (l.any ? $": {l.what} {l.gap:0} m ahead (centre to centre), {Mathf.Abs(l.across):0.0} m to its {(l.across < 0f ? "left" : "right")}, {(l.oncoming ? "ONCOMING" : "going its way")} at {l.theirs * 3.6f:0} km/h" +
                             (string.IsNullOrEmpty(l.theirWhy) ? "" : $" (its rule: {l.theirWhy})") : ": nothing within 90 m in its way") +
                    (l.left != null || l.right != null ? $"; a line round it: left {l.left ?? "?"}, right {l.right ?? "?"}" : ""));
            }
            RacePlayCheck.Note($"  STEERED FOR A LINE INTO THE CAR BESIDE: {doors * TraceEveryS:0.0} s in all, {doorsHim * TraceEveryS:0.0} s into the player's car{(doorAt.Count > 0 ? ": " + string.Join(" | ", doorAt) : "")}");
            int home = 0; foreach (var c in rm.allCars) { var p = c != null && c != player ? rm.GetProgress(c) : null; if (p != null && p.finished) home++; }
            RacePlayCheck.Note($"  KEEP RIGHT FOR ONCOMING CARS {(AIDriver.KeepRightOn ? "ON" : "off")}: the line right of {AIDriver.LimitMet} oncoming cars lay left of the lane's limit, {AIDriver.KeptRight} of them became a line; {AIDriver.NoseBackUps} back-ups nose to nose");
            if (AIDriver.DropInOn) RacePlayCheck.Note($"  DROP IN WITHOUT STOPPING: the brake held back for {AIDriver.DropInSpared:0} s, {AIDriver.DropInFront:0.0} s of it on past a car that was braking");
            if (AIDriver.LaneLookOn) RacePlayCheck.Note($"  LOOK BEFORE CHANGING LANES: a line held back {AIDriver.LaneHolds} times ({AIDriver.LaneHoldsHim} for the player's car), {AIDriver.LanesHeld:0.0} s in all, {AIDriver.LanesHeldBeside:0.0} s of it for a car beside, the longest {AIDriver.LaneHoldMax:0.0} s; {AIDriver.DodgesTurned} dodge steps sent to the other side");
            if (AIDriver.MakeRoomOn) RacePlayCheck.Note($"  LET EACH OTHER BACK IN: {AIDriver.RoomsMade} times, {AIDriver.RoomEased:0.0} s off the gas for it");
            RacePlayCheck.Note($"  PASS WITH ROOM {(AIDriver.WidePassOn ? "on" : "off")}: {AIDriver.WidePassS:0.0} s on a wider line, {AIDriver.TailsLetGo} tails let go of (the stand-in for him counted in)");
            if (AIDriver.SideLookOn) RacePlayCheck.Note($"  LEAVE ROOM did not push behind a slower car for {AIDriver.SidePushesHeld:0.0} s");
            var inv = CultureInfo.InvariantCulture;
            return $"standS={sum.ToString("0", inv)} standN={n} standMaxS={longest.ToString("0.0", inv)} standHimS={him.ToString("0", inv)} home={home} doorS={(doors * TraceEveryS).ToString("0.0", inv)} doorHimS={(doorsHim * TraceEveryS).ToString("0.0", inv)} holdS={AIDriver.LanesHeld.ToString("0.0", inv)} {PaceReport()}";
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
                string file = $"{TrackCatalog.At(RaceHandoff.TrackIndex).id}_{RacePlayCheck.current.traffic}_{RacePlayCheck.current.seed}{(string.IsNullOrEmpty(sk) ? "" : "_k" + sk)}_{(RacePlayCheck.current.arm ?? "-").Split('@')[0]}";
                System.IO.File.WriteAllText(System.IO.Path.Combine(dir, file + ".csv"), trace.ToString());
                System.IO.File.WriteAllText(System.IO.Path.Combine(dir, file + "_traffic.csv"), traffic.ToString());
                System.IO.File.WriteAllText(System.IO.Path.Combine(dir, file + "_cars.csv"), CarsAndGates());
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
            string standing = StandReport();
            string F(float x, string f = "0") => x.ToString(f, CultureInfo.InvariantCulture);
            // a fixed row (tools/race-street-check.ps1 adds it up): name=value, no spaces in a value
            return $"STREET venue={TrackCatalog.At(RaceHandoff.TrackIndex).id} traffic={(string.IsNullOrEmpty(RacePlayCheck.current.traffic) ? "HOUR" : RacePlayCheck.current.traffic)} " +
                   $"seed={RacePlayCheck.current.seed} arm={RacePlayCheck.current.arm ?? "-"} raced={F(raced)} rivals={rivals} heldS={F(heldS)} {standing} giveS={F(giveS)} followS={F(follow)} freeLifts={F(lifts)} freeLiftSecs={F(liftS, "0.0")} " +
                   $"offRoad={F(offs)} offRoadSecs={F(offS, "0.0")} unplanned={unplanned} retired={retired} meanM={F(fieldMeanM)} leadM={F(leadM)} trafficHits={trafficHits} hardTrafficHits={hardTrafficHits} " +
                   $"headOns={headOns} carHits={carHits} playerHits={playerContacts} playerRammed={playerRammed} damage={F(damage)} airborne={F(airs)} gatheredS={F(wide, "0.0")} flashes={flashes} farLines={far} step8Cut={(AIDriver.DriveTrimmedMs() * 8).ToString("0.000", System.Globalization.CultureInfo.InvariantCulture)} step8Ms={F(AIDriver.DriveSteps > 0 ? (float)(AIDriver.DriveMs / AIDriver.DriveSteps * 8.0) : 0f, "0.000")}";
        }
    }
}
