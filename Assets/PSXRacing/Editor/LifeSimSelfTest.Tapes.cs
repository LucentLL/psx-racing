using System.Collections.Generic;
using System.IO;
using UnityEngine;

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
