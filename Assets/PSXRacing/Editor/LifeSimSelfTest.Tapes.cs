using System.Collections.Generic;
using System.IO;
using UnityEngine;
using PSXRacing.LifeSim;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// THE TAPES (2026-11-16, <see cref="Tapes"/>): the file round-trips a
    /// recording within the quantization, refuses what it cannot read (a
    /// newer version, a cut-off file, something that is not a tape), the
    /// shelf finds what was written and forgets what was sold, and the
    /// clerk's price only ever goes up with a better tape.
    /// </summary>
    public static partial class LifeSimSelfTest
    {
        /// <summary>
        /// A RECORDING OUTLIVES ITS CARS (owner, 2026-12-26: "some of the cars are driving backwards"). Every car of the
        /// catalog, recorded with a shell turned 0 and with one turned 180, in two parts of a cut recording too: played with the
        /// shell it has today, its drawn nose points the way it goes. Then the owner's own recordings, where PSX_REPLAY_TAPES
        /// names a folder of COPIES of them. And the wheels of a recording from before 12-22 roll on.
        /// </summary>
        static void TestTapeFacing()
        {
            Line("recordings and the cars of today:");
            Vector3 Nose(RaceReplay.Frame f, float recorded, float yaw, bool faced) =>
                f.rot * (faced ? RaceReplay.Turned(f.lean, recorded, yaw) : f.lean) * Quaternion.Inverse(Quaternion.Euler(0f, yaw, 0f)) * Vector3.forward;
            List<RaceReplay.Frame> Drive(float recorded, int n, List<float> t, float t0)
            {
                var l = new List<RaceReplay.Frame>();
                for (int k = 0; k < n; k++)
                {
                    float a = k / 15f * 0.35f;
                    if (t != null) t.Add(t0 + k / 15f);
                    // (one sample in eight as a hard hit leaves it: thrown about by up to 40 degrees)
                    var tilt = k % 8 == 5 ? Quaternion.Euler(20f, 0f, 40f) : Quaternion.Euler(Mathf.Sin(a * 9f) * 3f, 0f, Mathf.Cos(a * 7f) * 5f);
                    l.Add(new RaceReplay.Frame
                    {
                        pos = new Vector3(Mathf.Sin(a) * 90f, 5f, Mathf.Cos(a) * 90f), rot = Quaternion.Euler(0f, 90f + a * Mathf.Rad2Deg, 0f),
                        lean = tilt * Quaternion.Euler(0f, recorded, 0f), forwardSpeed = 31.5f, speedKmh = 113.4f,
                    });
                }
                return l;
            }
            int cars = 0, turned = 0, wasBack = 0, none = 0; float worst = 0f; string bad = "";
            foreach (var spec in CarCatalog.All)
            {
                var def = CarModelLibrary.LoadFor(spec);
                if (def == null) { none++; continue; }
                cars++;
                if (Mathf.Abs(Mathf.DeltaAngle(def.bodyYaw, 0f)) > 90f) turned++;
                foreach (float recorded in new[] { 0f, 180f })
                {
                    var f = Drive(recorded, 60, null, 0f);
                    float turn = RaceReplay.OneTurn(f, new List<float>(new float[60]), null);
                    float off = 0f; bool back = false;
                    for (int k = 0; k + 1 < f.Count; k++)
                    {
                        if (k % 8 == 5) continue;
                        Vector3 way = f[k + 1].pos - f[k].pos; way.y = 0f;
                        Vector3 nose = Nose(f[k], turn, def.bodyYaw, true); nose.y = 0f;
                        off = Mathf.Max(off, Vector3.Angle(nose, way));
                        Vector3 raw = Nose(f[k], turn, def.bodyYaw, false); raw.y = 0f;
                        back |= Vector3.Angle(raw, way) > 90f;
                    }
                    if (back) wasBack++;
                    worst = Mathf.Max(worst, off);
                    if (Mathf.Abs(Mathf.DeltaAngle(turn, recorded)) > 0.5f || off > 10f) bad += " " + spec.id + "@" + recorded.ToString("0");
                }
            }
            Check(cars > 100 && bad == "", "every car of the catalog, recorded with a shell turned 0 and 180, goes nose first (within 10 degrees)",
                  $"{cars} cars ({turned} of them with a turned model, {none} without a model), worst {worst:0.0} deg; as PC144 drew them {wasBack} of {cars * 2} went backwards{bad}");
            Check(wasBack == cars, "(and without the cure each of them did in one of the two)", wasBack);

            // a cut recording whose second part was made with another shell
            var t2 = new List<float>(); var both = Drive(180f, 40, t2, 0f);
            float join = t2[t2.Count - 1];
            var tail = new List<float>(); both.AddRange(Drive(0f, 25, tail, join)); t2.AddRange(tail);
            float one = RaceReplay.OneTurn(both, t2, new List<float> { join });
            float parts = 0f;
            for (int k = 0; k < both.Count; k++) if (k % 40 % 8 != 5) parts = Mathf.Max(parts, Vector3.Angle(both[k].rot * Vector3.forward, Vector3.ProjectOnPlane(Nose(both[k], one, 0f, true), Vector3.up)));
            Check(one == 180f && parts < 10f, "a cut recording, its parts made with two shells: both face the way they go", one + ", " + parts.ToString("0.0") + " deg");
            Check(RaceReplay.RecordedTurn(both, 0, both.Count) == 180f && RaceReplay.RecordedTurn(both, 40, both.Count) == 180f, "and it holds one turn afterwards");

            // the wheels: folded as the old recorder wrote them, and whole
            var tw = new List<float>(); var whole = new List<RaceReplay.Frame>(); var folded = new List<RaceReplay.Frame>();
            float Fold(float a) { a = Mathf.DeltaAngle(0f, a); return a > 90f ? 180f - a : a < -90f ? -180f - a : a; }
            float roll = 0f;
            for (int k = 0; k < 300; k++)
            {
                float v = 1.2f + 1.0f * Mathf.Sin(k * 0.05f);
                if (k > 0) roll += v / 15f / 0.32f * Mathf.Rad2Deg;
                tw.Add(k / 15f);
                var f = new RaceReplay.Frame { forwardSpeed = v, roll0 = Mathf.DeltaAngle(0f, -roll), roll1 = Mathf.DeltaAngle(0f, roll), roll2 = Mathf.DeltaAngle(0f, -roll - 40f), roll3 = Mathf.DeltaAngle(0f, roll + 40f) };
                whole.Add(f);
                f.roll0 = Fold(-roll); f.roll1 = Fold(roll); f.roll2 = Fold(-roll - 40f); f.roll3 = Fold(roll + 40f);
                folded.Add(f);
            }
            bool did = RaceReplay.UnfoldWheels(folded, tw, 0.32f), left = RaceReplay.UnfoldWheels(whole, tw, 0.32f);
            int wrong = 0;
            for (int k = 1; k < 300; k++)
            {
                // (the step from one sample to the next is what shows: it goes the road's way)
                if (Mathf.Abs(Mathf.DeltaAngle(folded[k].roll1 - folded[k - 1].roll1, whole[k].roll1 - whole[k - 1].roll1)) > 1f) wrong++;
                if (Mathf.Abs(Mathf.DeltaAngle(folded[k].roll0 - folded[k - 1].roll0, whole[k].roll0 - whole[k - 1].roll0)) > 1f) wrong++;
            }
            Check(did && !left && wrong <= 598 / 50, "the wheels of an old recording roll on instead of rocking; a later one is left as it is", wrong + " of 598 steps wrong");

            string dir = System.Environment.GetEnvironmentVariable("PSX_REPLAY_TAPES");
            if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) { Line("    (PSX_REPLAY_TAPES names no folder of copies: the owner's recordings were NOT read)"); return; }
            foreach (var path in Directory.GetFiles(dir, "*.tape"))
            {
                var h = Tapes.Load(path, out var t, out var fr, out string why);
                Check(h != null, Path.GetFileName(path) + " reads", why);
                if (h == null) continue;
                for (int c = 0; c < h.cars.Count; c++)
                {
                    var def = CarModelLibrary.LoadFor(CarCatalog.Get(h.cars[c].specId));
                    float yaw = def != null ? def.bodyYaw : 0f;
                    float turn = RaceReplay.OneTurn(fr[c], t, h.cuts);
                    int n = 0, now = 0, before = 0; var offs = new List<float>();
                    for (int k = 0; k + 1 < t.Count; k++)
                    {
                        Vector3 way = fr[c][k + 1].pos - fr[c][k].pos; way.y = 0f;
                        if (way.magnitude < 5f * (t[k + 1] - t[k]) || t[k + 1] <= t[k]) continue;     // (faster than 18 km/h)
                        n++;
                        Vector3 a = Nose(fr[c][k], turn, yaw, true), b = Nose(fr[c][k], turn, yaw, false); a.y = b.y = 0f;
                        float off = Vector3.Angle(a, way);
                        offs.Add(off);
                        if (off < 10f) now++;
                        if (Vector3.Angle(b, way) < 10f) before++;
                    }
                    offs.Sort();
                    Check(n > 0 && offs[n / 2] < 10f && now > n * 0.8f, $"{h.venueId}: {h.cars[c].name}: nose first",
                          n == 0 ? "never moves" : $"recorded {turn:0}, model {yaw:0}; within 10 deg of its way in {100f * now / n:0.0}% of {n} moving samples (PC144: {100f * before / n:0.0}%), middle {offs[n / 2]:0.0} deg");
                }
            }
        }

        /// <summary>Only the tapes, for a shared sandbox: no scene. Writes PSXRacing_selftest_tapes.txt.</summary>
        public static void RunTapes()
        {
            log = new System.Text.StringBuilder();
            failures = 0;
            bool homeMenuWas = HomeMenu.On;
            HomeMenu.On = false;      // (as Run: the shelf of tapes; with the folder on the computer a montage leaves its sources alone)
            try
            {
                Guard(nameof(TestTapes), TestTapes);
                Guard(nameof(TestTapeHits), TestTapeHits);
                Guard(nameof(TestTapeFacing), TestTapeFacing);
            }
            finally { HomeMenu.On = homeMenuWas; }
            Line(failures == 0 ? "TAPES SELF-TEST OK" : "TAPES SELF-TEST FAILED (" + failures + ")");
            File.WriteAllText(Path.Combine(Application.dataPath, "../PSXRacing_selftest_tapes.txt"), log.ToString());
        }

        /// <summary>
        /// THE DAMAGE ON A TAPE (12-30, <see cref="TapeHits"/>): a field of eight, the player's car with rows and dents of its own, hits
        /// on every car. All of it comes back as it was written, to the last digit; a tape without it is the file it always was; one whose
        /// damage is cut off or garbled still plays; the footage block written anew leaves it alone.
        /// </summary>
        static void TestTapeHits()
        {
            Line("the damage on a tape:");
            var rnd = new System.Random(1230);
            float R(float a, float b) => a + (b - a) * (float)rnd.NextDouble();
            Vector3 V(float s) => new Vector3(R(-s, s), R(-s, s), R(-s, s));
            List<Dent> D(int n)
            {
                var l = new List<Dent>();
                for (int i = 0; i < n; i++) l.Add(new Dent { p = V(2.2f), d = V(1f).normalized, depth = R(0.01f, 0.4f), a = R(0.1f, 2f), b = R(0.1f, 0.5f), reach = R(0f, 1f), seed = R(0f, 16f), kind = i % 3, tint = 0x1000000 | rnd.Next(0xffffff) });
                return l;
            }
            const int cars = 8, hz = 15, n = 180 * hz;
            var times = new List<float>(); var frames = new List<List<RaceReplay.Frame>>();
            var h = new Tapes.Header { id = "hits", venueId = "ChimneyRock", venueName = "Chimney Rock", day = 3, playerIndex = 2, ownerId = "career", ownerName = "HIM" };
            for (int c = 0; c < cars; c++) { frames.Add(new List<RaceReplay.Frame>(n)); h.cars.Add(new Tapes.Car { specId = "car" + c, name = "CAR " + c, player = c == 2 }); }
            for (int k = 0; k < n; k++)
            {
                times.Add(k / (float)hz);
                for (int c = 0; c < cars; c++) frames[c].Add(new RaceReplay.Frame { pos = new Vector3(k * 1.7f + R(0f, 0.1f), 5f + R(0f, 0.05f), c * 4f + R(0f, 0.1f)), rot = Quaternion.Euler(R(-1f, 1f), 90f + R(-3f, 3f), 0f), lean = Quaternion.identity, rpm = R(3000f, 6500f), speedKmh = 91f + R(-1f, 1f) });
            }
            byte[] Bytes() { using (var ms = new MemoryStream()) { Tapes.Write(ms, h, times, frames); return ms.ToArray(); } }
            byte[] Part(TapeHits t) { using (var ms = new MemoryStream()) { using (var w = new BinaryWriter(ms, System.Text.Encoding.UTF8, true)) TapeHits.Write(w, t); return ms.ToArray(); } }
            TapeHits Back(byte[] b) { using (var r = new BinaryReader(new MemoryStream(b))) return TapeHits.Read(r, cars); }

            byte[] plain = Bytes();
            // ---- a race of three minutes: he takes eight hits, the seven others two each
            var hits = new TapeHits();
            for (int c = 0; c < cars; c++)
            {
                var one = new TapeHits.Car { index = c, bodyOnly = c != 2 };
                if (c == 2)
                {
                    one.seed = 7.7f;
                    one.before = new OwnedCar { paint = 61.5f, dirt = 0.42f };
                    var f = new CarFault { id = DamageModel.PanelId, stage = 2f, severity = 1.5f, mag = 3.3f, hitMps = 5.1f, hitId = 71, zone1 = DamageModel.ZFront, hitSide = -1, patched = true, hidden = false };
                    f.glassWas.Add(new GlassWas { stage = 1, side = 1, hitId = 55, dv = 2.5f });
                    one.before.faults.Add(f);
                    one.before.faults.Add(new CarFault { id = VisualOnly.LampId, stage = 1f, hitId = 72, zone1 = DamageModel.ZRear, hitSide = 1, corner1 = 4, bar = 2 });
                    one.before.history.Add(new CarEvent { hitId = 71, zone1 = DamageModel.ZFront, corner1 = 1, dents = D(3) });
                    for (int i = 0; i < 6; i++) one.heat.Add(new DamageLook.Warm { t = 100f + i, celsius = 85f + 3f * i, coolant = i == 5 ? -1f : 90f - i });
                    var way = new CrashDebris.Flight { bit = 4 };
                    for (int i = 0; i < 60; i++) way.way.Add(new CrashDebris.Pose { t = 50f + i * 0.04f, p = new Vector3(900f + i * 0.3f, 6f + 0.02f * i * (60 - i) / 10f, 4f), q = Quaternion.Euler(i * 9f, i * 3f, 0f) });
                    one.flights.Add(way);
                }
                for (int i = 0; i < (c == 2 ? 8 : 2); i++)
                {
                    var inc = new Incident { t0 = 10f + 20f * i + c, hitId = rnd.Next(1, int.MaxValue), kind = i == 7 ? DamageModel.KWheel : DamageModel.KHit, zone = 1 + i % 5, side = i % 3 - 1, corner = i % 5 - 1, dv = R(2f, 14f), look = i % 2 == 0, dents = i == 7 ? null : D(1 + i % 2) };
                    inc.outcome.paintLoss = 1f;
                    foreach (string id in new[] { DamageModel.PanelId, DamageModel.LampId, DamageModel.BarId, WheelScuff.Ids[1] })
                        if (rnd.Next(2) == 0) inc.outcome.rows.Add(new Row { id = id, stage = 1 + rnd.Next(3), zone = inc.zone, side = inc.side, corner = inc.corner, bar = rnd.Next(4), mag = R(0f, 8f) });
                    one.hits.Add(inc);
                }
                hits.cars.Add(one);
            }
            h.hits = hits;
            byte[] full = Bytes(), part = Part(hits);
            Check(full.Length > plain.Length && full.Length - plain.Length < 5000, "eight cars, 22 hits, a panel that flew: what it adds to the file", $"{full.Length - plain.Length} bytes to {plain.Length} ({part.Length} before packing)");

            List<float> t2; List<List<RaceReplay.Frame>> f2; string why;
            Tapes.Header a, b0;
            using (var ms = new MemoryStream(full)) a = Tapes.Read(ms, out t2, out f2, out why);
            Check(a != null && a.hits != null && a.hits.cars.Count == cars && a.hits.Hits == 22, "it comes back with the tape", why);
            if (a == null || a.hits == null) return;
            var again = Part(a.hits);
            var twice = Part(Back(again));
            Check(again.Length == part.Length && System.Linq.Enumerable.SequenceEqual(again, twice), "written again it is the same, and so on", again.Length + " bytes");
            string Say(TapeHits t)
            {
                var s = new System.Text.StringBuilder();
                foreach (var c in t.cars)
                {
                    s.Append(c.index).Append(c.bodyOnly).Append(c.seed.ToString("R")).Append(c.before != null ? JsonUtility.ToJson(c.before) : "-");
                    foreach (var i in c.hits)
                    {
                        s.Append($"{i.t0:R} {i.hitId} {i.dv:R} {i.kind} {i.zone} {i.side} {i.corner} {i.look} {i.outcome.Any}|");
                        foreach (var r in i.outcome.rows) s.Append($"{r.id} {r.stage} {r.zone} {r.side} {r.corner} {r.bar} {r.mag:R}|");
                        if (i.dents != null) foreach (var d in i.dents) s.Append(JsonUtility.ToJson(d)).Append(CrashBody.Signature(new List<Dent> { d }));
                    }
                    foreach (var w in c.heat) s.Append($"{w.t:R} {Mathf.RoundToInt(w.celsius)} {Mathf.RoundToInt(w.coolant)}|");
                }
                return s.ToString();
            }
            Check(Say(a.hits) == Say(hits), "every row, every dent, every time to the last digit", Say(hits).Length + " letters compared");
            var fly = a.hits.cars[2].flights; float off = 0f;
            if (fly.Count == 1)
                foreach (var p in hits.cars[2].flights[0].way)
                {
                    var l = fly[0].way; int k = 0; while (k + 2 < l.Count && l[k + 1].t <= p.t) k++;
                    off = Mathf.Max(off, (Vector3.Lerp(l[k].p, l[k + 1].p, Mathf.InverseLerp(l[k].t, l[k + 1].t, p.t)) - p.p).magnitude);
                }
            Check(fly.Count == 1 && off < 0.05f, "the panel's way within a hand", $"{(fly.Count == 1 ? fly[0].way.Count : 0)} points for 60, off by {off:0.000} m");
            using (var ms = new MemoryStream(plain)) b0 = Tapes.Read(ms, out var t3, out var f3, out _);
            Check(b0 != null && b0.hits == null, "a tape without it reads and has none");
            bool same = t2.Count == n;
            for (int c = 0; c < cars && same; c++) for (int k = 0; k < n && same; k += 7) same = (f2[c][k].pos - frames[c][k].pos).magnitude < 1e-3f;
            Check(same, "and the samples in front of it are untouched");

            // ---- cut off, garbled
            int threw = 0, read = 0;
            for (int cut = 0; cut < part.Length; cut += 3) { var x = new byte[cut]; System.Array.Copy(part, x, cut); try { if (Back(x) != null) read++; } catch (System.Exception) { threw++; } }
            Check(threw == 0 && read == 0, "cut off anywhere it is not there, and nothing throws", threw + " threw, " + read + " read");
            for (int i = 0; i < 400; i++) { var x = (byte[])part.Clone(); for (int k = 0; k < 6; k++) x[9 + rnd.Next(x.Length - 9)] = (byte)rnd.Next(256); try { Back(x); } catch (System.Exception) { threw++; } }
            Check(threw == 0, "garbled it throws nothing either");
            // (a tape whose wait before the countdown is not played: its hits come that much sooner)
            var early = Back(part).cars[2]; float was = early.hits[0].t0, warm = early.heat[0].t, flew = early.flights[0].way[0].t;
            typeof(TapeHits).GetMethod("Shift", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static).Invoke(null, new object[] { early, 2.5f });
            Check(Mathf.Abs(was - early.hits[0].t0 - 2.5f) < 1e-3f && Mathf.Abs(warm - early.heat[0].t - 2.5f) < 1e-3f && Mathf.Abs(flew - early.flights[0].way[0].t - 2.5f) < 1e-3f, "with 2.5 s cut from its start everything comes 2.5 s sooner");
            var later = (byte[])part.Clone(); later[4] = 9;
            Check(Back(later) == null, "one a later build writes another way is passed over");

            // ---- sold or sent in: the footage block is written anew
            string dir = Path.Combine(Path.GetTempPath(), "psx_tapehits_selftest");
            try
            {
                if (Directory.Exists(dir)) Directory.Delete(dir, true);
                Directory.CreateDirectory(dir);
                string p = Path.Combine(dir, "hits.tape");
                File.WriteAllBytes(p, full);
                Tapes.Header s0; using (var fs = File.OpenRead(p)) s0 = Tapes.ReadHeader(fs, out _);
                s0.path = p; s0.way = Tapes.Way.Disc; s0.usedDay = 9; s0.usedBy = "THE SHOP";
                bool did = Tapes.Stamp(s0);
                var s1 = Tapes.Load(p, out _, out _, out string w1);
                Check(did && s1 != null && s1.way == Tapes.Way.Disc && s1.usedBy == "THE SHOP" && s1.hits != null && Say(s1.hits) == Say(hits), "after the footage block was written anew it is still there", w1);
            }
            finally { try { if (Directory.Exists(dir)) Directory.Delete(dir, true); } catch (System.Exception) { } }
        }

        static void TestTapes()
        {
            Line("tapes:");
            // Two cars, 20 s at 15 Hz, one of them lapping a 60 m circle with
            // every visual state moving.
            const int hz = 15, n = 20 * hz + 1;
            var times = new List<float>();
            var frames = new List<List<RaceReplay.Frame>> { new List<RaceReplay.Frame>(), new List<RaceReplay.Frame>() };
            for (int k = 0; k < n; k++)
            {
                float t = k / (float)hz;
                times.Add(t);
                float a = t * 0.7f;
                for (int c = 0; c < 2; c++)
                {
                    var f = new RaceReplay.Frame
                    {
                        pos = new Vector3(Mathf.Cos(a) * 60f + c * 3f, 410.25f + Mathf.Sin(a * 3f), Mathf.Sin(a) * 60f - 1234.5f),
                        rot = Quaternion.Euler(Mathf.Sin(a) * 4f, -a * Mathf.Rad2Deg, Mathf.Cos(a * 2f) * 3f),
                        lean = Quaternion.Euler(Mathf.Sin(a * 5f) * 2f, 0f, Mathf.Cos(a * 5f) * 3f),
                        rpm = 3000f + 2500f * Mathf.Sin(a * 2f),
                        speedKmh = 120f + 40f * Mathf.Sin(a),
                        forwardSpeed = (120f + 40f * Mathf.Sin(a)) / 3.6f,
                        throttle = 0.5f + 0.5f * Mathf.Sin(a * 3f),
                        brake = Mathf.Clamp01(-Mathf.Sin(a * 3f)),
                        steerDeg = 12f * Mathf.Sin(a * 4f),
                        roll0 = Mathf.DeltaAngle(0f, t * 977f), roll1 = Mathf.DeltaAngle(0f, t * 981f),
                        roll2 = Mathf.DeltaAngle(0f, t * 963f), roll3 = Mathf.DeltaAngle(0f, t * 959f),
                        slipF = 0.05f * Mathf.Sin(a), slipR = 0.08f * Mathf.Sin(a),
                        slideF = 0.3f + 0.3f * Mathf.Sin(a), slideR = 0.6f + 0.5f * Mathf.Sin(a),
                        gear = (sbyte)(1 + k % 5), lap = (byte)(1 + k / 100), place = (byte)(1 + c),
                        flags = (byte)(RaceReplay.FlagGrounded | RaceReplay.FlagOnRoad | (k % 7 == 0 ? RaceReplay.FlagDrifting : 0) | RaceReplay.FlagSeat),
                        hub0 = 0.3f, bodyPos = Vector3.up,
                    };
                    frames[c].Add(f);
                }
            }
            var h = new Tapes.Header
            {
                id = "selftest", venueId = "ChimneyRock", venueName = "Chimney Rock", day = 320, clock = 21.7f,
                hour = TimeOfDay.Night, weather = (int)Weather.Rain, result = "P1 OF 2", finishPos = 1, fieldSize = 2,
                margin = 0.31f, nearMisses = 2, crashes = 1, topKmh = 188f, won = true, playerIndex = 0,
            };
            h.cars.Add(new Tapes.Car { specId = "spec_a", paint = "skin_3", name = "MIDSHIP COUPE", player = true });
            h.cars.Add(new Tapes.Car { specId = "spec_b", paint = "", name = "ROADSTER 99" });

            byte[] bytes;
            using (var ms = new MemoryStream()) { Tapes.Write(ms, h, times, frames); bytes = ms.ToArray(); }
            Check(bytes.Length > 64 && bytes.Length < 2 * n * 57 + 4096, "a 20 s two-car tape is small", bytes.Length + " bytes");

            Tapes.Header back;
            List<float> t2; List<List<RaceReplay.Frame>> f2; string why;
            using (var ms = new MemoryStream(bytes)) back = Tapes.Read(ms, out t2, out f2, out why);
            Check(back != null, "it reads back", why);
            if (back == null) return;
            Check(back.version == Tapes.Version && back.venueId == "ChimneyRock" && back.day == 320 &&
                  Mathf.Abs(back.clock - 21.7f) < 1e-4f && back.hour == TimeOfDay.Night && back.weather == (int)Weather.Rain &&
                  back.result == "P1 OF 2" && back.won && back.nearMisses == 2 && back.crashes == 1 &&
                  Mathf.Abs(back.margin - 0.31f) < 1e-4f && back.cars.Count == 2 && back.cars[0].player &&
                  back.cars[0].paint == "skin_3" && back.cars[1].name == "ROADSTER 99",
                  "the label and the facts come back as written");
            Check(t2.Count == n && f2.Count == 2 && f2[0].Count == n && f2[1].Count == n, "every sample of every car", t2.Count);

            float dPos = 0f, dRot = 0f, dLean = 0f, dSpeed = 0f, dRpm = 0f, dSteer = 0f, dRoll = 0f, dPedal = 0f, dSlide = 0f;
            bool exact = true, seatGone = true;
            for (int c = 0; c < 2; c++)
                for (int k = 0; k < n; k++)
                {
                    var a = frames[c][k]; var b = f2[c][k];
                    dPos = Mathf.Max(dPos, (a.pos - b.pos).magnitude);
                    dRot = Mathf.Max(dRot, Quaternion.Angle(a.rot, b.rot));
                    dLean = Mathf.Max(dLean, Quaternion.Angle(a.lean, b.lean));
                    dSpeed = Mathf.Max(dSpeed, Mathf.Abs(a.speedKmh - b.speedKmh));
                    dRpm = Mathf.Max(dRpm, Mathf.Abs(a.rpm - b.rpm));
                    dSteer = Mathf.Max(dSteer, Mathf.Abs(a.steerDeg - b.steerDeg));
                    dRoll = Mathf.Max(dRoll, Mathf.Abs(Mathf.DeltaAngle(a.roll2, b.roll2)));
                    dPedal = Mathf.Max(dPedal, Mathf.Abs(a.throttle - b.throttle), Mathf.Abs(a.brake - b.brake));
                    dSlide = Mathf.Max(dSlide, Mathf.Abs(a.slideR - b.slideR));
                    if (a.gear != b.gear || a.lap != b.lap || a.place != b.place ||
                        (a.flags & ~RaceReplay.FlagSeat) != b.flags) exact = false;
                    if ((b.flags & RaceReplay.FlagSeat) != 0) seatGone = false;
                    if (Mathf.Abs(t2[k] - times[k]) > 1e-6f) exact = false;
                }
            Check(dPos < 1e-3f, "positions within a millimetre", dPos.ToString("0.00000") + " m");
            Check(dRot < 0.05f && dLean < 0.05f, "the body and its lean within 0.05 degrees",
                  dRot.ToString("0.000") + " / " + dLean.ToString("0.000") + " deg");
            Check(dSpeed <= 0.051f && dRpm <= 0.51f && dSteer <= 0.0051f && dPedal <= 0.0021f && dSlide <= 0.0051f,
                  "speed, revs, steer, pedals and slide within their steps",
                  dSpeed.ToString("0.000") + " km/h, " + dRpm.ToString("0.0") + " rpm, " + dSteer.ToString("0.0000") + " deg");
            Check(dRoll < 0.01f, "the wheels' roll within 0.01 degrees", dRoll.ToString("0.0000"));
            Check(exact, "gear, lap, place, flags and the clock exactly");
            Check(seatGone, "no seat flag on a tape (the body would sit at the origin)");

            // A tape from a newer build is refused by name, not misread.
            var newer = (byte[])bytes.Clone();
            newer[4] = (byte)(Tapes.Version + 1); newer[5] = 0;
            using (var ms = new MemoryStream(newer))
            {
                var r = Tapes.Read(ms, out _, out _, out string w2);
                Check(r == null && w2 != null && w2.Contains("NEWER"), "a newer version is refused", w2);
            }
            // A tape cut short is refused, the header alone still reads.
            var cut = new byte[bytes.Length * 6 / 10];
            System.Array.Copy(bytes, cut, cut.Length);
            using (var ms = new MemoryStream(cut))
            {
                var r = Tapes.Read(ms, out var tc, out _, out string w3);
                Check(r == null && tc == null && w3 != null, "a truncated tape is refused", w3);
            }
            using (var ms = new MemoryStream(cut))
                Check(Tapes.ReadHeader(ms, out _) != null, "but its label still reads (the shelf can show it)");
            using (var ms = new MemoryStream(new byte[] { 1, 2, 3, 4, 5, 6, 7, 8 }))
            {
                var r = Tapes.ReadHeader(ms, out string w4);
                Check(r == null && w4 == "NOT A TAPE", "something that is not a tape is not read", w4);
            }

            // The price only goes up with a better tape.
            var b0 = new Tapes.Header { fieldSize = 4, finishPos = 3, margin = 5f, duration = 90f, topKmh = 150f };
            int p0 = Tapes.Price(b0);
            Tapes.Header Mod(System.Action<Tapes.Header> m)
            {
                var x = new Tapes.Header { fieldSize = b0.fieldSize, finishPos = b0.finishPos, margin = b0.margin,
                                           duration = b0.duration, topKmh = b0.topKmh };
                m(x);
                return x;
            }
            int pWin = Tapes.Price(Mod(x => { x.won = true; x.finishPos = 1; }));
            int pClose = Tapes.Price(Mod(x => x.margin = 0.2f));
            int pMiss = Tapes.Price(Mod(x => x.nearMisses = 3));
            int pCrash = Tapes.Price(Mod(x => x.crashes = 1));
            int pFast = Tapes.Price(Mod(x => x.topKmh = 230f));
            int pShort = Tapes.Price(Mod(x => x.duration = 20f));
            Check(p0 >= 5 && pWin > p0 && pClose > p0 && pMiss > p0 && pCrash > p0 && pFast > p0 && pShort < p0,
                  "a win, a close finish, near misses, a crash and speed each raise the price; a short tape lowers it",
                  "base $" + p0 + ", win $" + pWin + ", close $" + pClose + ", 3 misses $" + pMiss +
                  ", crash $" + pCrash + ", 230 km/h $" + pFast + ", 20 s $" + pShort);
            int pBest = Tapes.Price(Mod(x => { x.won = true; x.finishPos = 1; x.margin = 0.1f; x.nearMisses = 10; x.crashes = 3; x.topKmh = 400f; x.fieldSize = 9; }));
            Check(pBest <= 600, "the best tape there is stays a 1999 price", "$" + pBest);

            // The shelf: write, list, load, sell (a folder of the test's own,
            // never the player's).
            string dir = Path.Combine(Path.GetTempPath(), "psx_tapes_selftest");
            string was = Tapes.DirOverride;
            try
            {
                if (Directory.Exists(dir)) Directory.Delete(dir, true);
                Directory.CreateDirectory(dir);
                Tapes.DirOverride = dir;
                Check(Tapes.Shelf().Count == 0 && Tapes.Count() == 0, "an empty shelf is empty");
                File.WriteAllBytes(Path.Combine(dir, "selftest.tape"), bytes);
                File.WriteAllBytes(Path.Combine(dir, "junk.tape"), new byte[] { 9, 9, 9 });
                var shelf = Tapes.Shelf();
                Check(shelf.Count == 1 && shelf[0].venueName == "Chimney Rock", "the shelf lists the tape and skips the junk", shelf.Count);
                if (shelf.Count == 1)
                {
                    var loaded = Tapes.Load(shelf[0].path, out var lt, out var lf, out string w5);
                    Check(loaded != null && lt.Count == n && lf.Count == 2, "a shelved tape loads whole", w5);
                    Check(Tapes.Remove(shelf[0]) && Tapes.Shelf().Count == 0, "a sold tape leaves the shelf");
                }

                // THE MONTAGE: two clips of one tape joined, the join a cut,
                // the original taped over, the price a little over the tape's.
                File.WriteAllBytes(Path.Combine(dir, "a.tape"), bytes);
                var src = Tapes.Shelf();
                if (src.Count == 1)
                {
                    var a = src[0];
                    int srcPrice = Tapes.Price(a);
                    var other = new Tapes.Header { venueId = "BlueRidge", playerIndex = 0 };
                    other.cars.Add(new Tapes.Car { specId = "spec_a" }); other.cars.Add(new Tapes.Car { specId = "spec_b" });
                    Check(Tapes.SameRace(a, a) && !Tapes.SameRace(a, other), "a montage is one road and one field");
                    var clips = new List<Tapes.Clip>
                    {
                        new Tapes.Clip { tape = a, tIn = 2f, tOut = 8f },
                        new Tapes.Clip { tape = a, tIn = 12f, tOut = 17f },
                    };
                    var m = Tapes.Montage(clips, out string wm);
                    Check(m != null, "two clips join onto a new tape", wm);
                    if (m != null)
                    {
                        var mm = Tapes.Load(m.path, out var mt, out var mf, out string wl);
                        Check(mm != null && mm.montage && mm.cuts.Count == 1 && Mathf.Abs(mm.cuts[0] - 6f) < 0.07f,
                              "it is a montage with one cut, where the second clip starts", mm != null && mm.cuts.Count > 0 ? mm.cuts[0].ToString("0.00") : wl);
                        Check(mm != null && Mathf.Abs(mm.duration - 11f) < 0.15f, "six seconds and five, end to end",
                              mm != null ? mm.duration.ToString("0.00") + " s" : "");
                        if (mm != null && mt != null)
                        {
                            // The first sample after the cut is the second clip's first.
                            int kc = mt.FindIndex(x => x >= mm.cuts[0] - 1e-4f);
                            int ks = Mathf.RoundToInt(12f * hz);
                            bool seated = kc >= 0 && kc + 1 < mt.Count && (mf[0][kc + 1].pos - frames[0][ks].pos).magnitude < 0.01f;
                            bool clockUp = true;
                            for (int k = 1; k < mt.Count; k++) if (mt[k] < mt[k - 1]) clockUp = false;
                            Check(seated && clockUp, "after the cut the cars stand where the second clip starts, the clock never runs back");
                        }
                        Check(Tapes.Price(m) == Mathf.RoundToInt(srcPrice * Tapes.MontageBonus) && Tapes.Price(m) > srcPrice,
                              "it sells for a little more than the tape", "$" + srcPrice + " -> $" + Tapes.Price(m));
                        Check(!File.Exists(a.path) && Tapes.Shelf().Count == 1, "the tape it was cut from is taped over");
                    }
                }
            }
            finally
            {
                Tapes.DirOverride = was;
                try { if (Directory.Exists(dir)) Directory.Delete(dir, true); } catch (System.Exception) { }
            }
        }
    }
}
