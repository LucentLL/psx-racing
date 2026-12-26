using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using PSXRacing.LifeSim;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// RACE FOOTAGE (v37, owner 2026-12-25; <see cref="RaceFootage"/>): each recording goes one way, once. The files are
    /// written by the test into a folder of its own, those of an older build byte for byte as that build wrote them; the
    /// player's own recordings and career are never touched. Runs without Unity too: tools/records-check.ps1 -What footage.
    /// </summary>
    public static partial class LifeSimSelfTest
    {
        internal static void RunFootageRules()
        {
            Guard(nameof(TestFootageStory), TestFootageStory);
            Guard(nameof(TestFootageOnce), TestFootageOnce);
            Guard(nameof(TestFootageOldFiles), TestFootageOldFiles);
            Guard(nameof(TestFootageCuts), TestFootageCuts);
            Guard(nameof(TestFootageCareers), TestFootageCareers);
            Guard(nameof(TestFootageMonth), TestFootageMonth);
            Guard(nameof(TestFootageMigration), TestFootageMigration);
            Guard(nameof(TestFootageRealFiles), TestFootageRealFiles);
            Guard(nameof(TestFootageRowOff), TestFootageRowOff);
            Guard(nameof(TestFootageRealSave), TestFootageRealSave);
        }

        static LifeState FootCareer(string name = "Robin", string mark = "", float street = 10f) =>
            new LifeState { day = LifeRules.NewGameDay, money = 1000, streetRep = street, racingRep = 10f, playerName = name, careerId = mark == "" ? RaceFootage.NewMark() : mark };

        static TapeClip FootClip(ushort tags, int value, TapeClip.Kind kind = TapeClip.Kind.Checkpoint) => new TapeClip { kind = kind, tags = tags, value = value, kmh = 140f };

        static Tapes.Header FootHead(string id, int pos, int field, float margin, params TapeClip[] clips)
        {
            var h = new Tapes.Header { id = id, venueId = "GillespieGap", venueName = "Gillespie Gap", day = LifeRules.NewGameDay, clock = 21f, hour = TimeOfDay.Night,
                result = "P" + pos + " OF " + field, finishPos = pos, fieldSize = field, margin = margin, won = pos == 1 && field > 1, topKmh = 180f, playerIndex = 0, kind = Tapes.RaceKind.Street };
            for (int i = 0; i < Mathf.Max(1, field); i++) h.cars.Add(new Tapes.Car { specId = "car" + i, name = i == 0 ? "KURAI 240" : "RIVAL " + i, player = i == 0 });
            if (clips.Length > 0)
            {
                h.course = new RaceCourse { laps = 1 };
                h.course.points.Add(new RacePoint { index = 0, halfWidth = 5f, heading = Vector3.forward });
                h.clips.AddRange(clips);
            }
            return h;
        }

        static readonly TapeClip FootStart = FootClip(0, 0, TapeClip.Kind.Start);
        /// <summary>A pass, two cars door to door, a slide, second by 0.40 s: the coordinator's table's third row.</summary>
        static Tapes.Header FootGood(string id) => FootHead(id, 2, 4, 0.4f, FootStart, FootClip(TapeClip.Door, 22), FootClip((ushort)(TapeClip.Pass | TapeClip.Slide), 51), FootClip(0, 11), FootClip(TapeClip.Door, 24));
        static Tapes.Header FootClean(string id) => FootHead(id, 1, 4, 3f, FootStart, FootClip(TapeClip.Led, 20), FootClip(TapeClip.Led, 21), FootClip(TapeClip.Led, 20), FootClip(TapeClip.Led, 22));
        static Tapes.Header FootMess(string id) => FootHead(id, 3, 4, 9f, FootStart, FootClip(TapeClip.Crash, -26), FootClip(TapeClip.Slide, 24), FootClip(TapeClip.Spin, -12), FootClip(TapeClip.NearMiss, 25));

        /// <summary>Twenty seconds of it on disk, in the test's folder.</summary>
        static Tapes.Header FootWrite(Tapes.Header h)
        {
            var times = new List<float>();
            var frames = new List<List<RaceReplay.Frame>>();
            for (int c = 0; c < h.cars.Count; c++) frames.Add(new List<RaceReplay.Frame>());
            for (int k = 0; k <= 300; k++)
            {
                times.Add(k / 15f);
                for (int c = 0; c < h.cars.Count; c++) frames[c].Add(new RaceReplay.Frame { pos = new Vector3(k, 0f, c * 3f), rot = Quaternion.identity, lean = Quaternion.identity, speedKmh = 100f + k % 40 });
            }
            h.path = Path.Combine(Tapes.Dir, h.id + ".tape");
            using (var fs = File.Create(h.path)) Tapes.Write(fs, h, times, frames);
            return FootRead(h.id);
        }

        static Tapes.Header FootRead(string id) => Tapes.Shelf().Find(x => x.id == id);

        static int footSaves;
        static System.Action footOnSave;

        /// <summary>In a folder of the test's own, which is gone afterwards, and with no career written.</summary>
        static void FootDir(System.Action run)
        {
            string dir = Path.Combine(Path.GetTempPath(), "psx_footage_selftest"), was = Tapes.DirOverride;
            var saving = RaceFootage.Saving;
            try
            {
                footSaves = 0; footOnSave = null;
                RaceFootage.Saving = () => { footSaves++; footOnSave?.Invoke(); };
                if (Directory.Exists(dir)) Directory.Delete(dir, true);
                Directory.CreateDirectory(dir);
                Tapes.DirOverride = dir;
                run();
            }
            finally
            {
                Tapes.DirOverride = was;
                RaceFootage.Saving = saving;
                try { if (Directory.Exists(dir)) Directory.Delete(dir, true); } catch (System.Exception) { }
            }
        }

        static void TestFootageStory()
        {
            Line("race footage - what each way brings:");
            var s = FootCareer();
            Tapes.Header clean = FootClean("a"), mess = FootMess("b"), good = FootGood("c");
            Check(RaceFootage.Level(clean) == RaceFootage.Mention && RaceFootage.Level(mess) == 0 && RaceFootage.Level(good) == RaceFootage.Cover,
                  "a clean win is a mention, a messy race nothing, a good fight the cover", RaceFootage.Story(clean) + ", " + RaceFootage.Story(mess) + ", " + RaceFootage.Story(good));
            Check(Tapes.Price(clean) > Tapes.Price(mess) && Tapes.Price(good) > Tapes.Price(mess) && Tapes.Price(mess) >= 5,
                  "and on CD all three are worth money", "$" + Tapes.Price(clean) + ", $" + Tapes.Price(mess) + ", $" + Tapes.Price(good));
            int[] win = { 6, 4, 2, 2 };
            float[] rep = { 10f, 30f, 60f, 90f };
            bool under = true, grows = true;
            for (int i = 0; i < 4; i++)
            {
                s.streetRep = rep[i];
                int m = RaceFootage.CredOf(s, RaceFootage.StreetMagId, 1), p = RaceFootage.CredOf(s, RaceFootage.StreetMagId, 2), c = RaceFootage.CredOf(s, RaceFootage.StreetMagId, 3);
                under &= c <= win[i] && RaceFootage.CredOf(s, RaceFootage.StreetMagId, 0) == 0;
                grows &= m >= 1 && p >= m && c >= p;
            }
            Check(under && grows, "a cover never brings more than a win at the same standing, and no size of story less than a smaller one");
            Check(RaceFootage.CredOf(s, RaceFootage.LegalMagId, 3) == 3, "a sanctioned cover brings less than a sanctioned win", RaceFootage.CredOf(s, RaceFootage.LegalMagId, 3));
            var solo = FootHead("d", 1, 1, 99f, FootStart, FootClip(TapeClip.Slide, 30), FootClip(TapeClip.Air, 30));
            Check(RaceFootage.Level(solo) == RaceFootage.Mention, "a drive alone is a mention at most");
            var practice = FootGood("e"); practice.kind = Tapes.RaceKind.Practice;
            Check(RaceFootage.Level(practice) == RaceFootage.Mention, "a practice is a mention at most");
            Check(RaceFootage.MagOf(good) == RaceFootage.StreetMagId && RaceFootage.MagOf(new Tapes.Header { kind = Tapes.RaceKind.Sanctioned }) == RaceFootage.LegalMagId &&
                  RaceFootage.MagOf(new Tapes.Header()) == RaceFootage.StreetMagId, "street races go to one magazine, sanctioned ones to the other, an older recording to the street's");
            string said = RaceFootage.NoThanks(mess);
            Check(said.Length > 20 && said == RaceFootage.NoThanks(mess) && !said.ToLowerInvariant().Contains("you") , "a magazine that does not want it says why, the same each time, and not about the player", said);
            Check(RaceFootage.UnderOf(good).EndsWith(" 199X"), "its year is the game's: 199X", RaceFootage.UnderOf(good));
            string Say(float street, float racing, string mag) => RaceFootage.Promise(new LifeState { streetRep = street, racingRep = racing }, mag, RaceFootage.Cover);
            Check(Say(100f, 0f, RaceFootage.StreetMagId).Contains("already") && !Say(100f, 0f, RaceFootage.LegalMagId).Contains("already") && Say(0f, 100f, RaceFootage.LegalMagId).Contains("already") && !Say(99f, 0f, RaceFootage.StreetMagId).Contains("already"),
                "with all the rep there is, the page promises no more", Say(100f, 0f, RaceFootage.StreetMagId));
            string Road(string n) => RaceFootage.RoadOf(new Tapes.Header { venueName = n });
            Check(Road("BEECH GAP \u2014 NC 215") == "Beech Gap NC 215" && Road("UPTOWN LOOP \u2014 I-277") == "Uptown Loop I-277" && Road("LAKE LURE - US 64/74A") == "Lake Lure US 64/74A" && Road("INDEPENDENCE SPRINT - US 74") == "Independence Sprint US 74" && Road("Gillespie Gap") == "Gillespie Gap" && Road("SAM'S HILL") == "Sam's Hill",
                  "a road is written, not shouted", Road("BEECH GAP - NC 215"));
            Check(RaceFootage.TitleOf(good) == "Gillespie Gap, 2nd of 4" && RaceFootage.UnderOf(good).StartsWith("KURAI 240, ") && RaceFootage.TitleOf(solo) == "Gillespie Gap, solo run",
                  "a file is named by itself: road, place, car, date", RaceFootage.TitleOf(good) + " | " + RaceFootage.UnderOf(good));
        }

        static void TestFootageOnce()
        {
            Line("race footage - one way, once:");
            FootDir(() =>
            {
                var s = FootCareer();
                var h = FootWrite(FootGood("one"));
                int price = Tapes.Price(h), money = s.money;
                float rep = s.streetRep;
                bool order = false;
                footOnSave = () => order = s.footage.Count == 1 && s.discs.Count == 1 && FootRead("one").way == Tapes.Way.Open;
                var d = RaceFootage.Burn(s, h, out string why);
                footOnSave = null;
                Check(order && footSaves == 1, "the use and the disc are in one save, written before the file is touched", footSaves + " save");
                Check(d != null && why == null && d.price == price && s.discs.Count == 1 && s.money == money, "a burn puts a disc on the desk at the tape's old price, and no money yet", why ?? "$" + price);
                h = FootRead("one");
                Check(h != null && h.way == Tapes.Way.Disc && h.duration > 19f, "the file is still there to watch, and says it went to CD");
                Check(Tapes.Load(h.path, out var t, out var f, out string w) != null && t.Count == 301 && f.Count == 4 && Mathf.Abs(f[0][300].pos.x - 300f) < 0.01f, "every picture of it is still on it", w);
                Check(RaceFootage.Publish(s, h, out int gain, out why) == null && gain == 0 && why != null && s.streetRep == rep, "a magazine cannot have it any more", why);
                Check(RaceFootage.Burn(s, h, out why) == null && s.discs.Count == 1, "nor can it be burned twice", why);
                Check(RaceFootage.Sell(s, d) && s.money == money + price && s.discs.Count == 0, "the video store pays when it gets the disc");
                Check(!RaceFootage.Sell(s, d) && s.money == money + price, "and pays once");
                Check(RaceFootage.Burn(s, FootRead("one"), out why) == null, "a sold disc does not open the file again", why);

                var g = FootWrite(FootGood("two"));
                var u = RaceFootage.Publish(s, g, out gain, out why);
                Check(u != null && u.level == RaceFootage.Cover && gain == 4 && s.streetRep == rep + 4f && s.money == money + price, "an upload brings street rep and no money", why ?? "+" + gain + ", " + (u != null ? u.head : ""));
                Check(RaceFootage.Burn(s, FootRead("two"), out why) == null && s.discs.Count == 0, "and closes the CD", why);

                // the copy made in the explorer, the save brought back, the file brought back
                File.Copy(g.path, Path.Combine(Tapes.Dir, "copy.tape"));
                Check(Tapes.Shelf().TrueForAll(x => RaceFootage.Closed(s, x) != null), "a copy of a used file is used");
                var fresh = FootWrite(FootGood("two"));
                Check(fresh.way == Tapes.Way.Open && RaceFootage.Closed(s, fresh) != null, "the file as it was before: the save remembers");
                var back = FootCareer("Robin", s.careerId);
                Check(RaceFootage.Closed(back, FootRead("one")) != null, "the save as it was before: the file remembers");

                var m = FootWrite(FootMess("three"));
                Check(RaceFootage.Publish(s, m, out gain, out why) == null && gain == 0 && why == RaceFootage.NoThanks(m) && RaceFootage.Closed(s, FootRead("three")) == null,
                      "a story nobody wants closes nothing", why);
                Check(RaceFootage.Burn(s, m, out why) != null, "and can still be burned", why);
                string json = JsonUtilitySafe(s);
                if (json != null)
                {
                    var r = JsonUtility.FromJson<LifeState>(json);
                    Check(r.footage.Count == s.footage.Count && r.discs.Count == 1 && r.discs[0].price == s.discs[0].price && r.careerId == s.careerId &&
                          RaceFootage.UseOf(r, FootWrite(FootGood("two"))) != null, "the save keeps the uses, the discs and the career's mark");
                }
            });
        }

        /// <summary>Null where there is no engine to do it (tools/records-check.ps1 -What footage).</summary>
        static string JsonUtilitySafe(LifeState s)
        {
            try { return JsonUtility.ToJson(s); }
            catch (System.Exception e) { Line("    (not here: " + e.GetType().Name + ", the save's text needs Unity)"); return null; }
        }

        static void TestFootageOldFiles()
        {
            Line("race footage - the tapes of an older build:");
            FootDir(() =>
            {
                // as PC143 wrote them: no owner, no kind, no use, and so no block at the end
                var h = FootGood("old1"); h.kind = Tapes.RaceKind.Unknown;
                var a = FootWrite(h);
                h = FootHead("old2", 3, 8, 23.8f); h.kind = Tapes.RaceKind.Unknown; h.crashes = 4; h.topKmh = 198.8f;
                var b = FootWrite(h);
                byte[] was = File.ReadAllBytes(a.path), wasB = File.ReadAllBytes(b.path);
                Check(!System.Text.Encoding.ASCII.GetString(was).Contains("EXT5") && a.blockAt < 0, "they carry no footage block");
                var shelf = Tapes.Shelf();
                Check(shelf.Count == 2, "every one of them is in the folder", shelf.Count);
                var s = FootCareer();
                Check(shelf.TrueForAll(x => RaceFootage.Closed(s, x) == null && !RaceFootage.Foreign(s, x)), "and open to the career that looks");
                int n = Tapes.KeepOriginals(shelf), again = Tapes.KeepOriginals(shelf);
                string kept = Path.Combine(Tapes.OriginalsDir, "old1.tape");
                Check(n == 2 && again == 0 && File.ReadAllBytes(kept).SequenceEqual(was), "a copy of each is kept beside them, once, byte for byte", n + ", " + again);
                Check(Tapes.Shelf().Count == 2 && Tapes.Count() == 2, "the copies are not in the folder's list");
                Check(File.ReadAllBytes(a.path).SequenceEqual(was) && File.ReadAllBytes(b.path).SequenceEqual(wasB), "looking changes no file");

                var date = new System.DateTime(2026, 12, 1, 8, 0, 0, System.DateTimeKind.Utc);
                File.SetLastWriteTimeUtc(a.path, date);
                Check(RaceFootage.Burn(s, FootRead("old1"), out string why) != null, "one is burned", why);
                byte[] now = File.ReadAllBytes(a.path);
                Check(now.Length > was.Length && now.Take(was.Length).SequenceEqual(was), "its own bytes stay, the note of its use stands behind them", was.Length + " -> " + now.Length);
                Check(File.GetLastWriteTimeUtc(a.path) == date, "and its place in the folder stays (its date)");
                Check(File.ReadAllBytes(kept).SequenceEqual(was), "the kept original is as it was");
                a = FootRead("old1");
                Check(a.ownerId == s.careerId && a.way == Tapes.Way.Disc, "it belongs to the career that used it now");
                b = FootRead("old2");
                Check(b.ownerId == "" && File.ReadAllBytes(b.path).SequenceEqual(wasB), "the other one is still nobody's and untouched");
                Check(RaceFootage.Level(b) == 0 && RaceFootage.NoThanks(b).Length > 0 && Tapes.Price(b) > 5, "an old one with crashes: no magazine, still a CD", "$" + Tapes.Price(b));

                // stamped twice: one block, not two
                a.usedLevel = 1;
                Check(Tapes.Stamp(a) && System.Text.Encoding.ASCII.GetString(File.ReadAllBytes(a.path)).Split(new[] { "EXT5" }, System.StringSplitOptions.None).Length == 2 && FootRead("old1").usedLevel == 1,
                      "written again, the note replaces itself");
                Check(!Directory.GetFiles(Tapes.Dir).Any(x => x.EndsWith(".new")), "no half-written file is left");
            });
        }

        /// <summary>PSX_FOOTAGE_REAL = a folder with COPIES of real recordings of an older build: each of them is burned, and
        /// must come out with every picture it had.</summary>
        static void TestFootageRealFiles()
        {
            string from = System.Environment.GetEnvironmentVariable("PSX_FOOTAGE_REAL");
            if (string.IsNullOrEmpty(from) || !Directory.Exists(from)) return;
            Line("race footage - real files of an older build:");
            FootDir(() =>
            {
                foreach (string f in Directory.GetFiles(from, "*.tape")) File.Copy(f, Path.Combine(Tapes.Dir, Path.GetFileName(f)));
                var s = FootCareer();
                foreach (var h in Tapes.Shelf())
                {
                    byte[] was = File.ReadAllBytes(h.path);
                    var before = Tapes.Load(h.path, out var t0, out var f0, out string w0);
                    int price = Tapes.Price(h);
                    var d = RaceFootage.Burn(s, h, out string why);
                    var after = Tapes.Load(h.path, out var t1, out var f1, out string w1);
                    bool same = before != null && after != null && t0.Count == t1.Count && f0.Count == f1.Count;
                    for (int c = 0; same && c < f0.Count; c++)
                        for (int k = 0; k < f0[c].Count; k++) if (f0[c][k].pos != f1[c][k].pos || f0[c][k].rot != f1[c][k].rot) same = false;
                    Check(d != null && d.price == price && same && after.way == Tapes.Way.Disc && File.ReadAllBytes(Path.Combine(Tapes.OriginalsDir, Path.GetFileName(h.path))).SequenceEqual(was),
                          "burned: " + RaceFootage.TitleOf(h) + " (" + RaceFootage.UnderOf(h) + "), v" + h.version + ", $" + price + ", magazine: " + RaceFootage.LevelWord(RaceFootage.Level(h)), why ?? w1 ?? (t1 != null ? t1.Count + " pictures" : w0));
                }
            });
        }

        /// <summary>The same folder with the LAB row OFF: his recordings are on the shelf as they were, and nothing is written.</summary>
        static void TestFootageRowOff()
        {
            string from = System.Environment.GetEnvironmentVariable("PSX_FOOTAGE_REAL");
            if (string.IsNullOrEmpty(from) || !Directory.Exists(from)) return;
            Line("race footage - the LAB row off, real files of an older build:");
            bool was = RaceFootage.On;
            FootDir(() =>
            {
                try
                {
                    RaceFootage.On = false;
                    var bytes = new Dictionary<string, byte[]>();
                    foreach (string f in Directory.GetFiles(from, "*.tape"))
                    {
                        string to = Path.Combine(Tapes.Dir, Path.GetFileName(f));
                        File.Copy(f, to);
                        bytes[to] = File.ReadAllBytes(to);
                    }
                    var shelf = Tapes.Shelf();
                    Check(!RaceFootage.Up && shelf.Count == bytes.Count && Tapes.Count() == bytes.Count, "every tape is on the shelf", shelf.Count);
                    Check(shelf.TrueForAll(h => Tapes.Price(h) > 5 && Tapes.Load(h.path, out var t, out var f, out _) != null && t.Count > 0), "each has its price and plays", string.Join(", ", shelf.ConvertAll(h => "$" + Tapes.Price(h))));
                    Check(Directory.GetFiles(Tapes.Dir, "*", SearchOption.AllDirectories).Length == bytes.Count && bytes.All(b => File.ReadAllBytes(b.Key).SequenceEqual(b.Value)), "not a byte of them is changed, nothing is added");
                }
                finally { RaceFootage.On = was; }
            });
        }

        /// <summary>PSX_FOOTAGE_SAVE = a COPY of a real save of an older build: read by the game's own load, under a key of the
        /// test's, with the LAB row on and off. What it became is written beside the copy (.on.json, .off.json).</summary>
        static void TestFootageRealSave()
        {
            string from = System.Environment.GetEnvironmentVariable("PSX_FOOTAGE_SAVE");
            if (string.IsNullOrEmpty(from) || !File.Exists(from)) return;
            Line("race footage - a real save of an older build:");
            string raw = File.ReadAllText(from);
            bool was = RaceFootage.On;
            try
            {
                foreach (bool on in new[] { true, false })
                {
                    RaceFootage.On = on;
                    string row = on ? "[row on] " : "[row off] ";
                    LifeSimManager.UseScratchSave("selftest.footage");
                    PlayerPrefs.SetString(LifeSimManager.SaveKey, raw);
                    var old = JsonUtility.FromJson<LifeState>(raw);
                    var s = LifeSimManager.Reload();
                    var kept = LifeSimManager.BackupKeys();
                    Check(old.saveVersion < 37 && s.saveVersion == new LifeState().saveVersion && LifeSimManager.Trouble == LifeSimManager.SaveTrouble.None && !LifeSimManager.ReadOnly,
                          row + "it loads and comes up to date", "v" + old.saveVersion + " -> v" + s.saveVersion);
                    Check(kept.Count == 1 && kept[0].Contains(".bak.v" + old.saveVersion + ".") && LifeSimManager.ReadCopy(kept[0]) == raw, row + "the old save is kept whole", kept.Count > 0 ? kept[0] : "none");
                    Check(s.careerId == RaceFootage.MarkOfOld(old.playerName) && s.footage.Count == 0 && s.discs.Count == 0, row + "it has its mark, no use and no disc", s.careerId);
                    var x = JsonUtility.FromJson<LifeState>(JsonUtility.ToJson(s));
                    x.saveVersion = old.saveVersion; x.careerId = old.careerId;
                    string a = JsonUtility.ToJson(old), b = JsonUtility.ToJson(x);
                    Check(a == b, row + "and nothing else is changed", a == b ? a.Length + " letters" : FirstDifference(a, b));
                    LifeSimManager.Save();
                    string now = PlayerPrefs.GetString(LifeSimManager.SaveKey);
                    File.WriteAllText(from + (on ? ".on.json" : ".off.json"), now);
                    s = LifeSimManager.Reload();
                    Check(LifeSimManager.BackupKeys().Count == 1 && s.money == old.money && s.day == old.day && s.cars.Count == old.cars.Count, row + "saved and read again, no second copy", s.cars.Count + " cars, day " + s.day);
                }
            }
            finally
            {
                RaceFootage.On = was;
                LifeSimManager.UseScratchSave("selftest.footage");   // (empties it)
                LifeSimManager.UseCareerSave();
            }
        }

        static void TestFootageCuts()
        {
            Line("race footage - what is cut from a race goes with it:");
            bool was = RaceFootage.On, flex = Tapes.FlexOn, desk = DeskSet.On, wins = PcWindows.On, sites = PcSites.On, menu = HomeMenu.On;
            FootDir(() =>
            {
                try
                {
                    RaceFootage.On = true; DeskSet.On = true;
                    PcWindows.On = true; PcSites.On = true; HomeMenu.On = true;   // (the suite runs with the house menu off)
                    if (!RaceFootage.Up) { Check(false, "the folder is on for this group"); return; }
                    Tapes.Header Cut(string id, params string[] from)
                    {
                        var h = FootHead(id, 2, 4, 0.4f); h.montage = true; h.basePrice = 200;
                        RaceFootage.SignCut(h, from.Select(FootRead).ToList());
                        return FootWrite(h);
                    }
                    foreach (string id in new[] { "a", "b", "c" }) FootWrite(FootGood(id));
                    Cut("ab", "a", "b"); Cut("bc", "b", "c"); Cut("abc", "ab", "c");
                    Check(FootRead("ab").Roots.SequenceEqual(new[] { "a", "b" }) && FootRead("abc").Roots.OrderBy(x => x).SequenceEqual(new[] { "a", "b", "c" }), "a cut one names every race it is made of, a cut of a cut too");
                    Check(RaceFootage.Level(FootRead("ab")) == RaceFootage.Cover, "its story is the best one in it");
                    var s = FootCareer();
                    Check(RaceFootage.Burn(s, FootRead("a"), out string why) != null, "race a goes to CD", why);
                    Check(RaceFootage.Publish(s, FootRead("ab"), out int gain, out why) == null && gain == 0, "the cut with a in it cannot go to a magazine", why);
                    Check(RaceFootage.Publish(s, FootRead("abc"), out gain, out why) == null, "nor the cut of the cut", why);
                    Check(FootRead("ab").way == Tapes.Way.Disc && FootRead("abc").way == Tapes.Way.Disc && FootRead("bc").way == Tapes.Way.Open, "their files say so; the cut without a is open");
                    Check(RaceFootage.Publish(s, FootRead("bc"), out gain, out why) != null, "that one is sent in", why);
                    Check(RaceFootage.Burn(s, FootRead("b"), out why) == null && RaceFootage.Burn(s, FootRead("c"), out why) == null && s.discs.Count == 1, "and with it both races it came from are used", why);
                }
                finally { RaceFootage.On = was; DeskSet.On = desk; PcWindows.On = wins; PcSites.On = sites; HomeMenu.On = menu; Tapes.FlexOn = flex; }
            });
        }

        static void TestFootageCareers()
        {
            Line("race footage - whose it is:");
            FootDir(() =>
            {
                LifeState robin = FootCareer("Robin"), dana = FootCareer("Dana"), robin2 = FootCareer("Robin");
                Check(robin.careerId.Length > 8 && robin.careerId != robin2.careerId, "two careers of one name are two careers");
                var h = FootGood("dana1"); h.ownerId = dana.careerId; h.ownerName = "Dana";
                h = FootWrite(h);
                Check(h.ownerId == dana.careerId && h.ownerName == "Dana" && h.kind == Tapes.RaceKind.Street, "the file says who drove it and what sort of race it was");
                string said = RaceFootage.Closed(robin, h);
                Check(said != null && said.StartsWith("Dana") && said.Contains("watch"), "another career can watch it and is told whose it is", said);
                Check(RaceFootage.Burn(robin, h, out _) == null && RaceFootage.Publish(robin, h, out _, out _) == null && FootRead("dana1").way == Tapes.Way.Open, "but can neither sell nor send it, and changes nothing by trying");
                Check(RaceFootage.OldCounterTakes(robin, h), "with the LAB row off he sells it at the old counter, as every career could");
                Check(RaceFootage.Burn(dana, FootRead("dana1"), out string why) != null, "Dana can", why);
                Check(!RaceFootage.OldCounterTakes(robin, FootRead("dana1")) && !RaceFootage.OldCounterTakes(dana, FootRead("dana1")), "and then nobody sells it there again");
                var free = FootGood("free"); free.kind = Tapes.RaceKind.Unknown;
                free = FootWrite(free);
                Check(RaceFootage.Publish(robin, free, out _, out why) != null, "one that says nothing goes to the first who uses it", why);
                Check(RaceFootage.Closed(dana, FootRead("free")).StartsWith("Robin"), "and is his from then on", RaceFootage.Closed(dana, FootRead("free")));
            });
        }

        static void TestFootageMonth()
        {
            Line("race footage - one cover a month:");
            FootDir(() =>
            {
                var s = FootCareer();
                for (int i = 1; i <= 4; i++) FootWrite(FootGood("m" + i));
                var legal = FootGood("legal"); legal.kind = Tapes.RaceKind.Sanctioned; FootWrite(legal);
                var u1 = RaceFootage.Publish(s, FootRead("m1"), out int g1, out _);
                Check(RaceFootage.LevelNow(s, FootRead("m2")) == RaceFootage.Page, "the second one is a full page, and the player is told before he sends it");
                var u2 = RaceFootage.Publish(s, FootRead("m2"), out int g2, out _);
                Check(u1.level == RaceFootage.Cover && u2.level == RaceFootage.Page && g1 == 4 && g2 == 2, "the first is the cover, the second a page", "+" + g1 + ", +" + g2);
                float street = s.streetRep, racing = s.racingRep;
                var u3 = RaceFootage.Publish(s, FootRead("legal"), out int g3, out _);
                Check(u3.level == RaceFootage.Cover && g3 == 3 && s.racingRep == racing + 3f && s.streetRep == street, "the other magazine has its own cover, and its own rep", "+" + g3);
                s.day += 31;
                var u4 = RaceFootage.Publish(s, FootRead("m3"), out _, out _);
                Check(u4.level == RaceFootage.Cover && RaceFootage.CoverOf(s, RaceFootage.StreetMagId, s.day) == u4, "a new month, a new cover");
                s.streetRep = 100f; s.day += 31;
                Check(RaceFootage.Publish(s, FootRead("m4"), out int g4, out _) != null && g4 == 0 && s.streetRep == 100f, "at the top there is nothing to add");
            });
        }

        static void TestFootageMigration()
        {
            Line("race footage - an older save:");
            var s = new LifeState { saveVersion = 36, playerName = "Robin", careerId = "", footage = null, discs = null, money = 777, streetRep = 33f, day = 40 };
            LifeSimManager.MigrateToFootage(s);
            Check(s.saveVersion == 37 && s.careerId == RaceFootage.MarkOfOld("Robin") && s.footage != null && s.discs != null && s.money == 777 && s.streetRep == 33f,
                  "a v36 save gets its mark and nothing else changes", s.careerId);
            var again = new LifeState { saveVersion = 36, playerName = "Robin", careerId = "" };
            LifeSimManager.MigrateToFootage(again);
            Check(again.careerId == s.careerId, "a backup of it is the same career");
            foreach (int v in new[] { 24, 35, 36 })
            {
                var x = new LifeState { saveVersion = v, playerName = "Dana", careerId = "" };
                LifeSimManager.MigrateToFootage(x);
                Check(x.saveVersion == 37 && x.careerId.Length > 0, "from v" + v + ": no other step is needed");
            }
            s.footage.Add(new FootageUse { roots = new List<string> { "kept" }, way = 1 });
            LifeSimManager.MigrateToFootage(s);
            Check(s.footage.Count == 1 && s.careerId == again.careerId, "run twice, nothing is lost");
            LifeSimManager.MigrateToFootage(null);
            Check(true, "a null is let pass");
        }
    }
}
