using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// CRASHES: NO CATAPULT beyond the arrivals of OntoCar.cs: everything else in which a racer's body meets another car. Real
    /// landings from above, racers door to door, moving targets, corners, head on, pile-ups, a slow roll over another car, and
    /// ramps and crests, where nothing may change to the last bit. The SweepSafe check's group "cata"; each row OFF | ON, 32 starts.
    ///   PSX_CATA_ONLY: rows whose name holds one of these words; PSX_CATA_SHOW=1: tell the highest car's first touch
    /// </summary>
    public partial class SweepSafeRunner
    {
        /// <summary>IS THE MOVE TO THE FIRST TOUCH SEEN? How far what is DRAWN (a child of the car, read after every script has placed it) goes from one picture to the next, at 60, 144 and 240 pictures a second; and whether child and car agree again in the next frame.</summary>
        IEnumerator Drawn()
        {
            Say("DRAWN CAR, 60 physics steps a second: he comes down on a wreck and on a barrier; far = the longest way what is drawn goes between two pictures against the way his speed makes; back = the longest way backwards while he still goes forward; aside = how long and how far it stood from the body; left = what was not back in its place in the next frame");
            float was = Time.captureDeltaTime;
            foreach (int hz in new[] { 60, 144, 240 }) foreach (string kind in new[] { "wreck", "barrier", "oncoming" }) foreach (float mph in new[] { 60f, 100f }) foreach (bool on in new[] { false, true })
                {
                  float ratio = 0f, backs = 0f, stood = 0f, lefts = 0f; int most = 0, moved = 0; string row = ""; for (int phase = 0; phase < 8; phase++) {
                    Time.captureDeltaTime = 1f / hz; Rows(true, true); Switch("NoLaunchOn", true); Switch("NoCatapultOn", on); Flat(); int met0 = (int)(typeof(CarController).GetField("MeetCount", Any)?.GetValue(null) ?? 0); float v = mph * Mph, T = 0.25f, g = 9.81f, up = kind == "barrier" ? 0.4f : 0.6f, v2 = kind == "oncoming" ? 15f : 0f;
                    if (kind == "barrier") Prism("Barrier", Jersey, 0.25f, 400f); else { var go = new GameObject("Wreck") { layer = 2 }; go.transform.position = new Vector3(0f, 0f, 2.2f + v2 * T); var b = go.AddComponent<BoxCollider>(); b.center = new Vector3(0f, 0.715f, 0f); b.size = new Vector3(1.75f, 1.33f, 4.4f); var r = go.AddComponent<Rigidbody>(); r.mass = 1400f; r.interpolation = RigidbodyInterpolation.Interpolate; r.collisionDetectionMode = CarController.TrafficSweep; Weigh(go); r.linearVelocity = Vector3.back * v2; made.Add(go); }
                    var a = Car(new Vector3(0f, 0.02f + up - 0.5f * g * T * T, -2.3f - v * (T + phase / 480f)), Quaternion.identity, Vector3.forward * v + Vector3.up * g * T, false, 0); a.throttle = 0f; a.rb.interpolation = RigidbodyInterpolation.Interpolate;
                    var shell = new GameObject("Shell").transform; shell.SetParent(a.transform, false); shell.localPosition = new Vector3(0f, 0.3f, 0.1f); Vector3 seat = shell.localPosition; DrawnEye.Of = shell; DrawnEye.At.Clear(); if (DrawnEye.One == null) DrawnEye.One = new GameObject("Eye") { hideFlags = HideFlags.HideAndDontSave }.AddComponent<DrawnEye>(); Physics.SyncTransforms();
                    var z = new List<(float z, float vz, float off)>(); float left = 0f; for (int i = 0; i < hz * 2 / 3; i++) { yield return null; left = Mathf.Max(left, (shell.localPosition - seat).magnitude); if (DrawnEye.At.Count > 0) { var q = DrawnEye.At[DrawnEye.At.Count - 1]; z.Add((q.z, a.rb.linearVelocity.z, q.w)); } }
                    int far = 2, from = Mathf.Max(3, hz / 20); float back = 0f; for (int i = from; i < z.Count; i++) { if (far == 2 || z[i].z - z[i - 1].z > z[far].z - z[far - 1].z) far = i; if (z[i].vz > 0.5f) back = Mathf.Max(back, z[i - 1].z - z[i].z); }
                    int asides = z.Count(q => q.off > 0.0005f); int c = asides > 0 ? z.FindIndex(q => q.off > 0.0005f) : far;
                    int met = (int)(typeof(CarController).GetField("MeetCount", Any)?.GetValue(null) ?? 0) - met0; if (met > 0) { moved++; row += $" [{phase}: {string.Join(" ", Enumerable.Range(Mathf.Max(1, c - 2), 7).Where(i => i < z.Count).Select(i => F((z[i].z - z[i - 1].z) * 100f)))}]"; }
                    ratio = Mathf.Max(ratio, (z[far].z - z[far - 1].z) / (v / hz)); backs = Mathf.Max(backs, back); stood = Mathf.Max(stood, z.Max(q => q.off)); most = Mathf.Max(most, asides); lefts = Mathf.Max(lefts, left);
                    DrawnEye.Of = null; yield return Clear(); }
                  Say($"  {hz,3} pictures, {kind,-8} {mph,3:0} mph, {(on ? "ON " : "OFF")}: put ahead in {moved} of 8; the longest way in a picture {F(ratio * 100f)} % of what his speed makes; back {F(backs * 100f)} cm; stands aside at most {F(stood * 100f)} cm in {most} pictures; not back in the next frame {F(lefts * 100f)} cm{(Env("PSX_CATA_SHOW") == "1" ? " |" + row : "")}");
                }
            Time.captureDeltaTime = was;
        }

        /// <summary>HOW A CAR SLIDES AFTER A CRASH ON ITS WHEELS: square into a wreck, a hand's width and a yard beside its middle, and into a barrier; how far it goes, how far it turns, how long until it stands, and the speed it loses in the hit.</summary>
        IEnumerator SlideAfter()
        {
            Say("AFTER A CRASH ON THE WHEELS: 32 starts a row (4 of the game's cars, 8 places in the step), each in both orders of the pair, nobody touches a pedal after it; OFF | ON; way = from the first touch to where he stands, middle and most; turn = degrees, middle and most; hit = mph lost in the four steps of the hit, middle and most; wreck = its way, middle and most");
            float Mid(List<float> l) { var o = l.OrderBy(q => q).ToList(); return o[o.Count / 2]; }
            foreach (string what in new[] { "wreck", "barrier" }) foreach (float beside in what == "wreck" ? new[] { 0f, 0.1f, 0.9f } : new[] { 0f }) foreach (float mph in new[] { 40f, 60f, 80f, 100f, 120f })
                {
                    var way = new Dictionary<bool, List<float>> { { false, new List<float>() }, { true, new List<float>() } }; Dictionary<bool, List<float>> New() => new Dictionary<bool, List<float>> { { false, new List<float>() }, { true, new List<float>() } }; var turn = New(); var hit = New(); var stood = New(); var it = New(); var high = New();
                    foreach (bool on in new[] { false, true, true, false })
                    {
                        Rows(true, true); Switch("NoLaunchOn", true); Switch("NoCatapultOn", on); Flat(); float v = mph * Mph; var me = new List<(Ear e, Rigidbody w, Vector3 w0)>(); var own = new List<BoxCollider>(); var other = new List<BoxCollider>();
                        for (int k = 0; k < 32; k++)
                        {
                            float X = (k - 16) * 26f; Rigidbody r = null; if (what == "wreck") { var go = new GameObject("Wreck") { layer = 2 }; go.transform.position = new Vector3(X, 0f, 2.2f); var b = go.AddComponent<BoxCollider>(); b.center = new Vector3(0f, 0.715f, 0f); b.size = new Vector3(1.75f, 1.33f, 4.4f); r = go.AddComponent<Rigidbody>(); r.mass = 1400f; r.interpolation = RigidbodyInterpolation.Interpolate; r.collisionDetectionMode = CarController.TrafficSweep; Weigh(go); made.Add(go); }
                            var a = Car(new Vector3(X + beside, 0.02f, -2.3f - v * (0.2f + (k / 4) / 480f)), Quaternion.identity, Vector3.forward * v, false, k); a.throttle = 0f; me.Add((a, r, r != null ? r.position : Vector3.zero));
                        }
                        if (what == "barrier") Prism("Barrier", Jersey, 0.25f, 900f);
                        Physics.SyncTransforms(); int n = me.Count; var from = new Vector3[n]; var at = new int[n]; var lost = new float[n]; var rest = new float[n]; var yaw = new float[n]; var last = new float[n]; var top = new float[n]; var speeds = new List<float>[n]; for (int i = 0; i < n; i++) { at[i] = -1; speeds[i] = new List<float>(); last[i] = me[i].e.transform.eulerAngles.y; }
                        for (int st = 0; st < 720; st++)
                        {
                            yield return new WaitForFixedUpdate();
                            for (int i = 0; i < n; i++)
                            {
                                var e = me[i].e; speeds[i].Add(e.rb.linearVelocity.magnitude); if (at[i] < 0 && e.touched > 0) { at[i] = st; from[i] = e.rb.position; yaw[i] = 0f; }
                                float y = e.rb.rotation.eulerAngles.y; yaw[i] += Mathf.DeltaAngle(last[i], y); last[i] = y; if (at[i] < 0) continue; if (st == at[i] + 3) lost[i] = speeds[i][Mathf.Max(0, at[i] - 2)] - speeds[i][st];
                                if (speeds[i][st] > 0.3f) rest[i] = (st - at[i]) / 60f; top[i] = Mathf.Max(top[i], e.rb.position.y);
                            }
                        }
                        for (int i = 0; i < n; i++) { if (at[i] < 0) continue; Vector3 d = me[i].e.rb.position - from[i]; d.y = 0f; way[on].Add(d.magnitude * Ft); turn[on].Add(Mathf.Abs(yaw[i])); hit[on].Add(lost[i] / Mph); stood[on].Add(rest[i]); high[on].Add(top[i] * Ft); if (me[i].w != null) { Vector3 q = me[i].w.position - me[i].w0; q.y = 0f; it[on].Add(q.magnitude * Ft); } }
                        yield return Clear();
                    }
                    string P(Dictionary<bool, List<float>> d, string f0) => d[false].Count == 0 ? "-" : $"{F(Mid(d[false]), f0)}/{F(d[false].Max(), f0)} | {F(Mid(d[true]), f0)}/{F(d[true].Max(), f0)}";
                    Say($"  {what,-8} {beside * 100f,3:0} cm beside {mph,4:0} mph: way {P(way, "0")} ft, turn {P(turn, "0")} deg, hit {P(hit, "0.0")} mph, stands after {P(stood, "0.0")} s, wreck {P(it, "0")} ft, highest {F(high[false].Max())} | {F(high[true].Max())} ft, touched {way[false].Count} | {way[true].Count}");
                }
        }

        IEnumerator Cata()
        {
            if (Env("PSX_CATA_ONLY") == "drawn") { yield return Drawn(); yield break; }
            if (Env("PSX_CATA_ONLY") == "slide") { yield return SlideAfter(); yield break; }
            var words = Env("PSX_CATA_ONLY").Split(',').Where(w => w != "").ToArray(); string field = Env("PSX_FORCE_SWITCH") == "" ? "NoCatapultOn" : Env("PSX_FORCE_SWITCH");
            Say("NO CATAPULT, THE REST: 32 starts a row in both orders of the pair, OFF | ON; high = the car's middle over where it started; in it = deeper than 6 in in the other at the end; same = every car ends at the same place to the last bit");
            var rows = new List<(string what, float mph, float up)>();
            foreach (float h in new[] { 1.5f, 2.5f, 4f }) foreach (float m in new[] { 0f, 10f, 30f, 60f, 100f }) rows.Add(("falls on it from above", m, h));
            // (the speed in the row is how much FASTER he is: "90 mph" = he does 140. PSX_CATA_FASTER=20,30,40 / PSX_CATA_HIGH=40,60,80: other rows)
            var faster = Env("PSX_CATA_FASTER") == "" ? new[] { 30f, 60f, 90f } : Env("PSX_CATA_FASTER").Split(',').Select(q => float.Parse(q, System.Globalization.CultureInfo.InvariantCulture)).ToArray(); var high = Env("PSX_CATA_HIGH") == "" ? new[] { 0f, 0.4f, 0.6f, 0.8f } : Env("PSX_CATA_HIGH").Split(',').Select(q => float.Parse(q, System.Globalization.CultureInfo.InvariantCulture) / 100f).ToArray();
            foreach (string other in (Env("PSX_CATA_OTHER") == "" ? "50" : Env("PSX_CATA_OTHER")).Split(',')) foreach (float h in high) foreach (float m in faster) rows.Add(("onto a racer that drives " + other + " mph", m, h));
            foreach (float h in Env("PSX_CATA_HIGH") == "" ? new[] { 0.4f, 0.6f, 0.8f } : high) foreach (float m in Env("PSX_CATA_HIGH") == "" ? new[] { 100f, 160f } : new[] { 100f }) rows.Add(("head on, one of them up", m, h));
            // the edge between the rule and the engine's own sweep, 5 mph a step: only when asked for
            if (Env("PSX_CATA_ONLY").Contains("edge")) foreach (float h in new[] { 0.4f, 0.6f, 0.8f }) for (float m = 100f; m <= 130f; m += 5f) rows.Add(("head on, one of them up, edge", m, h));
            foreach (float d in new[] { 15f, 30f, 45f, 60f, 90f }) foreach (float m in new[] { 60f, 100f }) rows.Add(("it stands turned " + F(d, "0") + " degrees", m, 0.6f));
            // a hit in the door, all wheels on the road (main, 12-26: "a car hit in the door must still be pushed and may lean, but not roll like a toy"): PSX_CATA_DOOR=40,60
            if (Env("PSX_CATA_DOOR") != "") foreach (float d in new[] { 90f, 60f, 45f }) foreach (string m in Env("PSX_CATA_DOOR").Split(',')) rows.Add(("it stands turned " + F(d, "0") + " degrees (door)", float.Parse(m, System.Globalization.CultureInfo.InvariantCulture), 0f));
            foreach (float m in new[] { 60f, 100f }) { rows.Add(("spinning, into a wreck", m, 0f)); rows.Add(("spinning, into a wreck", m, 0.6f)); }
            foreach (float m in new[] { 60f, 100f, 130f }) { rows.Add(("door to door", m, 0f)); rows.Add(("door to door, rolling road", m, 0f)); }
            foreach (float m in new[] { 60f, 100f }) { rows.Add(("pile-up of six", m, 0f)); rows.Add(("pile-up of six, the first up", m, 0.6f)); }
            foreach (float m in new[] { 60f, 100f }) { rows.Add(("a car close behind him", m, 0.6f)); rows.Add(("a wall beside him", m, 0.6f)); }
            foreach (float m in new[] { 3f, 8f, 15f }) rows.Add(("creeps over a hood", m, 0.6f));
            foreach (float m in new[] { 10f, 40f }) rows.Add(("rolls sideways onto it", m, 0.8f));
            foreach (float m in new[] { 40f, 80f, 120f }) { rows.Add(("ramp and jump, nobody there", m, 0f)); rows.Add(("crest, nobody there", m, 0f)); }
            bool book = Env("PSX_CATA_SHOW") == "2"; var books = new Dictionary<Ear, Book>();
            foreach (var (what, mph, up) in rows)
            {
                string told = "";
                if (words.Length > 0 && !words.Any(w => what.Contains(w))) continue; if (Env("PSX_CATA_ROW") != "" && Env("PSX_CATA_ROW") != F(mph, "0") + "@" + F(up * 100f, "0")) continue; var res = new List<(int thrown, int over3, int roof, int inIt, int through, float top, float left, int acts, Vector3[] end, string who, int beaten)>();
                float Stat(string n) => (float)(typeof(CarController).GetField(n, Any)?.GetValue(null) ?? 0f); typeof(CarController).GetField("HighLow", Any)?.SetValue(null, 9f); typeof(CarController).GetField("HighTop", Any)?.SetValue(null, 0f);
                int noRoom0 = (int)(typeof(CarController).GetField("NoRoomCount", Any)?.GetValue(null) ?? 0);
                // (PSX_CATA_PARTS=1,2,4: ON again with that part of the rule left out; PSX_CATA_DRAWS=3: three draws of starts)
                var skipF = typeof(GhostContactFilter).GetField("Skip", Any); var skips = Env("PSX_CATA_PARTS").Split(',').Where(q => q != "").Select(int.Parse).ToArray(); int draws = Env("PSX_CATA_DRAWS") == "" ? 1 : int.Parse(Env("PSX_CATA_DRAWS"));
                var arms = new List<(bool on, int skip, int draw)> { (false, 0, 0), (true, 0, 0) }; if (skips.Length == 0) { arms.Add((true, 0, 0)); arms.Add((false, 0, 0)); }
                if (skipF != null && skips.Length > 0) { for (int d = 1; d < draws; d++) { arms.Add((false, 0, d)); arms.Add((true, 0, d)); } foreach (int s in skips) for (int d = 0; d < draws; d++) arms.Add((true, s, d)); }
                // THE ENGINE GIVES FREED NUMBERS OUT BACKWARDS: in every second arm the wreck comes before the car in the pair, and a slow roll over it ends
                // differently, rule or no rule (12-26: ON with every part left out 18 of 96 cars over 1 ft, OFF 1 of 96). So every arm runs in an even and in an odd place.
                if (skips.Length > 0) { var kinds = arms.ToList(); arms.Clear(); for (int i = 0; i < kinds.Count; i += 2) { var x = kinds[i]; if (i + 1 < kinds.Count) { var y = kinds[i + 1]; arms.AddRange(new[] { x, y, y, x }); } else arms.AddRange(new[] { x, x }); } }
                var tops = new Dictionary<(bool, int, int), List<float>>(); var wents = new Dictionary<(bool, int, int), int>(); var overs = new Dictionary<(bool, int, int), int[]>(); var lefts = new Dictionary<(bool, int, int), List<float>>(); int place = -1; var leans = new Dictionary<(bool, int, int), (List<float>, List<float>)>();
                foreach (var (on, skip, draw) in arms)
                {
                    place++;
                    skipF?.SetValue(null, skip);
                    Rows(true, true); Switch("NoLaunchOn", true); Switch(field, on); rnd = new System.Random(57 + draw * 1000); int before = Acts(); float v = mph * Mph, T = 0.1f; bool ramp = what.StartsWith("ramp"), crest = what.StartsWith("crest"), waves = what.EndsWith("rolling road"), pile = what.StartsWith("pile"), door = what.StartsWith("door");
                    float H(float z) => ramp ? (z < 0f ? 0f : z < 9f ? z * 0.21f : 0f) : crest ? 2.5f * Mathf.Exp(-z * z / 900f) : waves ? 0.35f * Mathf.Sin(z * 0.11f) + 0.12f * Mathf.Sin(z * 0.31f) : 0f;
                    if (ramp || crest || waves) Sheet("Roads", Enumerable.Range(0, 40).Select(i => i * 12f - 40f).ToArray(), (x, z) => H(z), -300f, 420f, ramp ? 1.5f : 3f, 8); else Flat();
                    var me = new List<(Ear e, int no)>(); var pairs = new List<(Ear a, BoxCollider b)>(); var own = new List<(BoxCollider c, int no)>();
                    Ear Racer(Vector3 at, Quaternion q, Vector3 vel, bool rival, int no, int k) { var e = Car(at, q, vel, rival, no); e.throttle = door ? 0.6f : 0f; if (book) { var bo = e.gameObject.AddComponent<Book>(); bo.rb = e.rb; bo.car = e.car; bo.ear = e; e.gameObject.AddComponent<BookOpen>().b = bo; books[e] = bo; } me.Add((e, k)); own.Add((e.box, k)); return e; }
                    BoxCollider Still(Vector3 at, float yaw, int k) { var go = new GameObject("Wreck") { layer = 2 }; go.transform.SetPositionAndRotation(at, Quaternion.Euler(0f, yaw, 0f)); var b = go.AddComponent<BoxCollider>(); b.center = new Vector3(0f, 0.715f, 0f); b.size = new Vector3(1.75f, 1.33f, 4.4f); var r = go.AddComponent<Rigidbody>(); r.mass = 1400f; r.interpolation = RigidbodyInterpolation.Interpolate; r.collisionDetectionMode = CarController.TrafficSweep; Weigh(go); made.Add(go); own.Add((b, k)); return b; }
                    if (book) Raw.First(); books.Clear();
                    for (int k = 0; k < 32; k++)
                    {
                        float X = k * 12f, g = 9.81f, late = (k / 4) / 480f, run = v * (T + late); Vector3 f = Vector3.forward, u = Vector3.up; var flat = Quaternion.identity;
                        Vector3 Before(float height, float extra) => new Vector3(X, 0.02f + height - (height > 0.05f ? 0.5f * g * T * T : 0f), -2.3f - extra); Vector3 lift = up > 0.05f ? u * (g * T) : Vector3.zero;
                        if (what.StartsWith("falls")) { float t = Mathf.Sqrt(2f * (up - 1.38f + 0.02f + (up < 1.6f ? 0.4f : 0f)) / g); var b = Still(new Vector3(X, 0f, 0f), 0f, k); pairs.Add((Racer(new Vector3(X + R(-0.6f, 0.6f), up + 0.4f, R(-1.5f, 1.5f) - v * t), Quaternion.Euler(R(-6f, 6f), R(-10f, 10f), R(-6f, 6f)), f * v, false, k, k), b)); }
                        else if (what.StartsWith("onto a racer")) { float w = float.Parse(what.Split(' ')[5], System.Globalization.CultureInfo.InvariantCulture) * Mph; var b = Racer(new Vector3(X, 0.02f, 2.3f + w * T - w * (T + late)), flat, f * w, true, k + 1, k); pairs.Add((Racer(Before(up, (v + w) * (T + late) - w * T), flat, f * (v + w) + lift, false, k, k), b.box)); }
                        else if (what.StartsWith("head on")) { var b = Racer(new Vector3(X + 0.3f, 0.02f, 2.3f + 0.5f * run), Quaternion.Euler(0f, 180f, 0f), -f * v * 0.5f, true, k + 1, k); pairs.Add((Racer(Before(up, 0.5f * run), flat, f * v * 0.5f + lift, false, k, k), b.box)); }
                        else if (what.StartsWith("it stands")) { float yaw = float.Parse(what.Split(' ')[3], System.Globalization.CultureInfo.InvariantCulture); var b = Still(new Vector3(X + R(-1f, 1f), 0f, 3.4f), yaw, k); pairs.Add((Racer(Before(up, run), flat, f * v + lift, false, k, k), b)); }
                        else if (what.StartsWith("spinning")) { var b = Still(new Vector3(X, 0f, 3.2f), 0f, k); var a = Racer(Before(up, run + 1f), Quaternion.Euler(0f, R(-90f, 90f), 0f), f * v + lift, false, k, k); a.rb.angularVelocity = u * R(-4f, 4f); pairs.Add((a, b)); }
                        else if (door) { float w = 1.80f + R(0.02f, 0.3f), z = -200f; var b = Racer(new Vector3(X + w, H(z) + 0.05f, z + R(-2f, 2f)), flat, f * v - Vector3.right * R(0f, 2f), true, k + 1, k); pairs.Add((Racer(new Vector3(X, H(z) + 0.05f, z), flat, f * v + Vector3.right * R(0f, 2f), false, k, k), b.box)); }
                        else if (pile) { if (k >= 16) break; var b = Still(new Vector3(X * 2f, 0f, 2.2f), R(-60f, 60f), k); float gapSum = 0f; for (int i = 0; i < 6; i++) { if (i > 0) gapSum += R(5.5f, 9f); var e = Racer(new Vector3(X * 2f + R(-0.5f, 0.5f), i == 0 ? 0.02f + up - (up > 0f ? 0.05f : 0f) : 0.02f, -2.3f - run - gapSum), Quaternion.Euler(0f, R(-6f, 6f), 0f), f * v + (i == 0 ? lift : Vector3.zero), i > 0, k + i, k); e.car.brakeInput = i == 0 ? 0f : 0.7f; if (i == 0) pairs.Add((e, b)); } }
                        else if (what.StartsWith("a car close") || what.StartsWith("a wall beside"))
                        {
                            var b = Still(new Vector3(X, 0f, 2.2f), 0f, k); var a = Racer(Before(up, run), flat, f * v + lift, false, k, k); pairs.Add((a, b));
                            if (what.StartsWith("a car")) { var c = Racer(Before(0f, run + 4.6f + R(0f, 0.5f)), flat, f * v, true, k + 1, k); c.car.brakeInput = 1f; } else { a.rb.linearVelocity += Vector3.right * 1.5f; if (k % 2 == 0) Block("Wall", new Vector3(X + 1.35f, 1f, 0f), new Vector3(0.6f, 2f, 40f)); }
                        }
                        else if (what.StartsWith("creeps")) { var b = Still(new Vector3(X, 0f, 2.2f), 0f, k); var a = Racer(new Vector3(X, 1.38f - 0.2f + 0.02f, -1.2f + (k / 4) * 0.2f), Quaternion.Euler(R(-3f, 3f), 0f, 0f), f * v, false, k, k); a.throttle = 0.2f; pairs.Add((a, b)); }
                        else if (what.StartsWith("rolls")) { var b = Still(new Vector3(X + 2.6f, 0f, 0f), 0f, k); var a = Racer(new Vector3(X - 0.4f, up, R(-1f, 1f)), Quaternion.Euler(0f, 0f, -40f - R(0f, 40f)), f * v * 0.3f + Vector3.right * v, false, k, k); a.rb.angularVelocity = f * -R(3f, 7f); pairs.Add((a, b)); }
                        else { float z = -v * 0.5f - 6f; pairs.Add((Racer(new Vector3(X, H(z) + 0.02f, z), flat, f * v, (k & 1) == 1, k, k), null)); }
                    }
                    for (int x = 0; x < own.Count; x++) for (int y = x + 1; y < own.Count; y++) if (own[x].no != own[y].no) Physics.IgnoreCollision(own[x].c, own[y].c, true);
                    foreach (var (a, b) in pairs) if (b != null) { var o = b; a.through = q => { var d = o.transform.InverseTransformPoint(q.rb.worldCenterOfMass) - o.center; return Mathf.Abs(d.x) < 0.45f && Mathf.Abs(d.z) < 1.2f && Mathf.Abs(d.y) < 0.4f; }; }
                    var com0 = me.Select(q => q.e.rb.worldCenterOfMass.y).ToArray(); var top = new float[me.Count]; var most = new float[me.Count]; Physics.SyncTransforms();
                    // (is it the rubbing? the same scene with cars and wrecks that slide without any)
                    if (Env("PSX_CATA_SLICK") == "1") foreach (var c in Object.FindObjectsByType<BoxCollider>(FindObjectsInactive.Exclude)) if (c.attachedRigidbody != null) c.sharedMaterial = new PhysicsMaterial("Slick") { dynamicFriction = 0f, staticFriction = 0f, bounciness = c.sharedMaterial != null ? c.sharedMaterial.bounciness : 0f, frictionCombine = PhysicsMaterialCombine.Minimum, bounceCombine = c.sharedMaterial != null ? c.sharedMaterial.bounceCombine : PhysicsMaterialCombine.Average };
                    var raw = new Dictionary<(int, int), List<Raw.C>>(); var idOf = new Dictionary<EntityId, int>(); if (book) { Raw.Second(); Raw.Drain(); for (int i = 0; i < me.Count; i++) idOf[me[i].e.box.GetEntityId()] = i; }
                    var racers = new HashSet<BoxCollider>(me.Select(q => q.e.box)); var lies = pairs.Where(q => q.b != null && !racers.Contains(q.b)).Select(q => q.b.transform).Distinct().ToArray(); var tip = new float[lies.Length]; var lay = lies.Select(q => q.position).ToArray();
                    for (int s = 0; s < 150; s++) { yield return new WaitForFixedUpdate(); for (int i = 0; i < lies.Length; i++) tip[i] = Mathf.Max(tip[i], Vector3.Angle(lies[i].up, Vector3.up)); if (book) foreach (var q in Raw.Drain()) foreach (var id in new[] { q.a, q.b }) if (idOf.TryGetValue(id, out int c)) { var key = (c, books[me[c].e].pages.Count - 1); if (!raw.TryGetValue(key, out var l)) raw[key] = l = new List<Raw.C>(); l.Add(q); } for (int i = 0; i < me.Count; i++) { var r = me[i].e.rb; top[i] = Mathf.Max(top[i], r.worldCenterOfMass.y - com0[i]); if (s > 2) most[i] = Mathf.Max(most[i], r.linearVelocity.y); } }
                    int w0 = System.Array.IndexOf(top, top.Max()); int inIt = pairs.Count(p => p.b != null && Deep(p.a, new Collider[] { p.b }) > 0.15f);
                    { var key = (on, skip, place & 1); if (!tops.ContainsKey(key)) { tops[key] = new List<float>(); lefts[key] = new List<float>(); wents[key] = 0; } wents[key] += pairs.Count(p => p.a.went); if (!overs.TryGetValue(key, out var ov)) overs[key] = ov = new int[4]; ov[1] += tip.Count(q => q > 90f); ov[3] += lies.Count(q => Vector3.Angle(q.up, Vector3.up) > 60f); if (!leans.TryGetValue(key, out var le)) leans[key] = le = (new List<float>(), new List<float>()); le.Item1.AddRange(tip); le.Item2.AddRange(lies.Select((q, i) => new Vector2(q.position.x - lay[i].x, q.position.z - lay[i].z).magnitude * Ft)); var first1 = new HashSet<Ear>(pairs.Select(p => p.a)); foreach (var q in me) { int z = first1.Contains(q.e) ? 0 : 1; if (q.e.tilt > 90f) ov[z]++; if (Vector3.Angle(q.e.rb.rotation * Vector3.up, Vector3.up) > 60f) ov[2 + z]++; } tops[key].AddRange(top.Select(q => q * Ft)); lefts[key].AddRange(me.Select(q => q.e.rb.linearVelocity.magnitude / Mph)); }
                    res.Add((most.Count(q => q > 6f), top.Count(q => q * Ft > 3f), me.Count(q => q.e.tilt > 90f), inIt, pairs.Count(p => p.a.went), top.Max() * Ft, Med(pairs.Select(p => p.a.rb.linearVelocity.magnitude)) / Mph, Acts() - before, me.Select(q => q.e.rb.position).ToArray(), $"{me[w0].e.name}: first {me[w0].e.first}", pairs.Count(p => p.a.touched == 0)));
                    if (book && (on || top.Max() * Ft < 3f)) foreach (int c in Enumerable.Range(0, me.Count).OrderByDescending(i => top[i]).Take(2))
                        {
                            var p = books[me[c].e].pages; var ks = Enumerable.Range(3, p.Count - 5).OrderByDescending(i => p[i].dvy).Take(3).OrderBy(i => i).ToArray(); told += $"\n        {(on ? "ON " : "OFF")} {me[c].e.name} start {me[c].no}, {F(top[c] * Ft)} ft, its three hardest kicks up:";
                            // the whole rise: every step from the touch to the top; b = the bodies' pushes, w = the wheels, r = the rest (rubbing); * = the rule changed a contact
                            {
                                int s1 = 3; while (s1 < p.Count - 2 && !raw.ContainsKey((c, s1))) s1++; int sT = s1; for (int i = s1; i < p.Count - 1; i++) if (p[i].comY > p[sT].comY) sT = i;
                                var me1 = me[c].e.box.GetEntityId(); told += "\n          the rise:"; for (int i = Mathf.Max(3, s1 - 1); i <= Mathf.Min(sT, s1 + 70); i++)
                                {
                                    float w = p[i].up[0] + p[i].up[1] + p[i].up[2] + p[i].up[3]; raw.TryGetValue((c, i), out var l1); bool hit = l1 != null && l1.Any(q => q.max >= 0f && ((q.n - q.n2).magnitude > 0.005f || Mathf.Abs(q.gap - q.gap2) > 0.001f));
                                    if (Mathf.Abs(p[i].dvy + 0.1635f) < 0.05f && !hit) continue;   // (free fall)
                                    string with = l1 == null ? "" : string.Join("+", l1.GroupBy(q => q.a == me1 ? q.b : q.a).Select(g => { var q = g.OrderBy(z => z.gap2).First(); bool mine = q.a == me1; float ny = (mine != q.ccd ? 1f : -1f) * q.n2.y; return (idOf.TryGetValue(g.Key, out int o) ? me[o].e.name.Split('_').Last().Substring(0, 3) + me[o].no : q.at.y < 0.02f ? "road" : "wreck") + (q.ccd ? "~" : "") + F(ny, "0.00"); }));
                                    told += $" {i}{(hit ? "*" : "")}:{F(p[i].vy)}>{F(p[i].vy + p[i].dvy)}(b{F(p[i].up[4])} w{F(w)} r{F(p[i].up[5])} n{F(-p[i].pitch, "0")} {with})";
                                }
                            }
                            foreach (int s in ks) { told += $"\n          step {s}: middle {F(p[s].comY, "0.00")} m, speed {F(p[s].speed)}, up {F(p[s].vy)} -> {F(p[s].vy + p[s].dvy)}, body gave {F(p[s].up[4])}, wheels {F(p[s].up[0] + p[s].up[1] + p[s].up[2] + p[s].up[3])}, nose {F(-p[s].pitch, "0")} roll {F(p[s].roll, "0")} deg | {p[s].body}"; if (raw.TryGetValue((c, s), out var l)) foreach (var q in l.OrderBy(q => q.gap).Take(6)) { var id = me[c].e.box.GetEntityId(); told += $"\n              with {(idOf.TryGetValue(q.a == id ? q.b : q.a, out int o) ? me[o].e.name + " " + F(me[o].e.rb.mass, "0") + " kg" : "something else")}: {Raw.Tell(q, id, me[c].e.rb.mass)}"; } }
                        }
                    yield return Clear();
                }
                int noRoom = (int)(typeof(CarController).GetField("NoRoomCount", Any)?.GetValue(null) ?? 0) - noRoom0; 
                // OFF in the first and the last place, ON between them: each once in an even and once in an odd place; "same" compares like with like
                { var x = res[0]; var y = res[3]; var u = res[2]; var w = res[1]; res = new[] { (x: x, y: y), (x: u, y: w) }.Select(q => (q.x.thrown + q.y.thrown, q.x.over3 + q.y.over3, q.x.roof + q.y.roof, q.x.inIt + q.y.inIt, q.x.through + q.y.through, Mathf.Max(q.x.top, q.y.top), (q.x.left + q.y.left) * 0.5f, q.x.acts + q.y.acts, q.x.end.Concat(q.y.end).ToArray(), q.x.top >= q.y.top ? q.x.who : q.y.who, q.x.beaten + q.y.beaten)).ToList(); }
                var a0 = res[0]; var b0 = res[1]; int same = a0.end.Zip(b0.end, (p, q) => p.x == q.x && p.y == q.y && p.z == q.z ? 1 : 0).Sum(); string P(System.Func<int, string> s) => s(0) + "|" + s(1);
                Say($"  {what,-34} {mph,3:0} mph {up * 100f,3:0} cm up  thrown {P(i => $"{res[i].thrown,2}")}  over 3 ft {P(i => $"{res[i].over3,2}")}  highest {P(i => $"{F(res[i].top),5}")} ft  roof {P(i => $"{res[i].roof,2}")}  in it {P(i => $"{res[i].inIt,2}")}  through {P(i => $"{res[i].through,2}")}  never touched {P(i => $"{res[i].beaten,2}")}  mph after {P(i => F(res[i].left, "0"))}  the rules acted {P(i => res[i].acts.ToString())}  no room {noRoom}  of the height met {F(Stat("HighLow") * 100f, "0")} to {F(Stat("HighTop") * 100f, "0")} %  under the road {P(i => $"{res[i].end.Count(q => q.y < -0.6f)}")}  same {same} of {a0.end.Length}");
                skipF?.SetValue(null, 0);
                foreach (var q in tops.OrderBy(q => q.Key.Item1).ThenBy(q => q.Key.Item2).ThenBy(q => q.Key.Item3)) { var l = q.Value.OrderBy(z => z).ToList(); Say($"        {(q.Key.Item1 ? q.Key.Item2 == 0 ? "ON, whole     " : "ON without " + q.Key.Item2.ToString().PadRight(3) : "OFF           ")} {(q.Key.Item3 == 0 ? "even" : "odd ")} place, {l.Count} cars, driven through {wents[q.Key]}, turned over: he {overs[q.Key][0]}, the other {overs[q.Key][1]}, still over or on the side after 2.5 s: {overs[q.Key][2]}, {overs[q.Key][3]}, the hit one leans {F(Med(leans[q.Key].Item1), "0")} (most {F(leans[q.Key].Item1.DefaultIfEmpty(0f).Max(), "0")}) deg and is pushed {F(Med(leans[q.Key].Item2), "0")} ft: half under {F(l[l.Count / 2], "0.0")} ft, over 1 ft {l.Count(z => z > 1f),2}, 2 ft {l.Count(z => z > 2f),2}, 3 ft {l.Count(z => z > 3f),2}, the highest {string.Join(" ", l.AsEnumerable().Reverse().Take(6).Select(z => F(z)))}, mph after {F(Med(lefts[q.Key]))}"); }
                if (told != "") Say(told.TrimStart('\n'));
                if (Env("PSX_CATA_SHOW") == "1") Say($"        highest OFF {a0.who}\n        highest ON  {b0.who}");
            }
        }
    }

    /// <summary>Reads what is drawn, after every script has placed it.</summary>
    [DefaultExecutionOrder(20000)]
    public class DrawnEye : MonoBehaviour
    {
        public static Transform Of; public static DrawnEye One; public static readonly List<Vector4> At = new List<Vector4>();
        void LateUpdate() { if (Of != null) { Vector3 p = Of.position, body = Of.parent.TransformPoint(new Vector3(0f, 0.3f, 0.1f)); At.Add(new Vector4(p.x, p.y, p.z, (p - body).magnitude)); } }
    }
}
