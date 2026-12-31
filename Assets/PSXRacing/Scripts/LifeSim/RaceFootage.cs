using System;
using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.LifeSim
{
    /// <summary>One use of a recording: burned to a disc or run by a magazine. Saved with the career.</summary>
    [Serializable]
    public class FootageUse
    {
        /// <summary>Every recording the used file is made of; a file that shares one of them is closed.</summary>
        public List<string> roots = new List<string>();
        /// <summary>1 = a disc, 2 = a magazine (Tapes.Way).</summary>
        public int way;
        public int day;
        /// <summary>The magazine's place id, and what it gave the story (1 a mention, 2 a page, 3 the cover).</summary>
        public string mag = "";
        public int level;
        public string title = "", head = "";
        // ---- the magazine's answer (v42, RaceFootage.Answer.cs) ----
        /// <summary>Sent and not answered yet; what they will say, and the words of a no.</summary>
        public bool waiting;
        public int want;
        public string no = "";
        /// <summary>The day the answer comes, then the day it came. 0 = from before there were answers.</summary>
        public int answerDay;
        /// <summary>The rep it brought; the recording's id; the answer was shown to the player.</summary>
        public int gain;
        public string file = "", car = "";
        public bool seen;
    }

    /// <summary>A burned disc on the desk. The price is the recording's on the day it was burned.</summary>
    [Serializable]
    public class FootageDisc
    {
        public string id = "", title = "";
        public int price, day;
    }

    /// <summary>
    /// RACE FOOTAGE (owner, 2026-12-25: "There can be a folder for saved race footage. No longer have VHS tapes stored in
    /// garage. Player can burn them on CD to sell, or upload footage to racing magazine websites for street cred; choose a
    /// path, because you can't double dip").
    ///
    /// The recordings are the files the tapes were (<see cref="Tapes"/>), beside the save and shown to every career. Each
    /// goes ONE of two ways, once:
    ///   - BURN TO CD: the price is the one the tape had (Tapes.Price, by what the cameras saw), paid when the disc is sold
    ///     at the video store; the disc lies on the desk until then;
    ///   - UPLOAD to a magazine: street cred by the STORY in it (<see cref="Story"/>). A pass, a car door to door, a slide,
    ///     a close finish and a win make a story; a crash or a spin on camera takes from it. LOW BEAM runs street racing
    ///     (LifeState.streetRep), LAP CHART the sanctioned events (racingRep); the race itself says which it was.
    /// The file stays to be watched either way.
    ///
    /// ONCE, in two places: the career keeps its uses (LifeState.footage) and the file carries what became of it (the EXT5
    /// block). Either one closes it, so a copy, a save brought back from a backup and a new career all find it closed. A cut
    /// one carries the recordings it came from; one use closes every file that shares one of them.
    ///
    /// WHOSE: a recording belongs to the career that drove it; another one can watch it. An older file does not say whose it
    /// is: the first career that uses it has it.
    ///
    /// Switch: PSX_FOOTAGE=1 / 0 (the LAB's row "footage"). Off = the shelf and the video counter as before.
    /// </summary>
    public static partial class RaceFootage
    {
        /// <summary>The row as the game is delivered.</summary>
        public const bool StartsOn = true;   // 12-26: the pages by pad, finger and keys, a real race watched back, and the self-test with the row off are through
        static int on = -1;
        public static bool On
        {
            get
            {
                if (on < 0) on = (Environment.GetEnvironmentVariable("PSX_FOOTAGE") is string v && v.Length > 0 ? v == "1" : StartsOn) ? 1 : 0;
                return on == 1;
            }
            set => on = value ? 1 : 0;
        }
        /// <summary>The row is on and the computer has a desk with the folder on it. Without one (the desk's own LAB rows) the
        /// shelf stays: no recording is ever out of reach.</summary>
        public static bool Up => On && Tapes.Enabled && DeskSet.On && PcWindows.On && PcSites.On && HomeMenu.On;

        public const string StreetMagId = "lowbeam", LegalMagId = "lapchart";

        // ---------------- the numbers, all of them ----------------

        public const int Mention = 1, Page = 2, Cover = 3;
        /// <summary>Street cred by the story's size and the player's standing on the street. A cover never pays more than a
        /// win does there (LifeRules: 6, 4, 2 and 2).</summary>
        static readonly int[][] StreetCred = { new[] { 0, 0, 0, 0 }, new[] { 1, 1, 1, 1 }, new[] { 2, 2, 1, 1 }, new[] { 4, 3, 2, 2 } };
        /// <summary>The sanctioned side: a win there pays 5, a third place 2.</summary>
        static readonly int[] LegalCred = { 0, 1, 2, 3 };

        /// <summary>How much of a story there is in it.</summary>
        public static int Story(Tapes.Header h)
        {
            if (h == null) return 0;
            if (h.montage) return h.story;
            int pass = 0, door = 0, slide = 0, air = 0, near = 0, crash = 0, spin = 0;
            if (h.clips != null && h.clips.Count > 0)
                foreach (var c in h.clips)
                {
                    if (c.Has(TapeClip.Pass)) pass++;
                    if (c.Has(TapeClip.Door)) door++;
                    if (c.Has(TapeClip.Slide)) slide++;
                    if (c.Has(TapeClip.Air)) air++;
                    if (c.Has(TapeClip.NearMiss)) near++;
                    if (c.Has(TapeClip.Crash)) crash++;
                    if (c.Has(TapeClip.Spin)) spin++;
                }
            else { crash = h.crashes; near = h.nearMisses; }   // an older recording: nobody noted what the cameras saw
            if (h.fieldSize < 2) return Mathf.Min(1, slide) + Mathf.Min(1, air) - 2 * crash - spin;
            int g = h.won ? 2 : h.finishPos > 0 && h.finishPos <= 3 && h.fieldSize >= 4 ? 1 : 0;
            if (h.margin < 0.5f) g++;
            g += 2 * Mathf.Min(2, pass) + Mathf.Min(1, door) + Mathf.Min(1, slide) + Mathf.Min(1, air) + Mathf.Min(1, near);
            return g - 2 * Mathf.Min(2, crash) - Mathf.Min(2, spin);
        }

        /// <summary>What the magazine would give it: 0 nothing, 1 a mention, 2 a full page, 3 the cover. A drive alone and a
        /// practice are a mention at most.</summary>
        public static int Level(Tapes.Header h)
        {
            int g = Story(h), l = g <= 0 ? 0 : g <= 2 ? Mention : g <= 4 ? Page : Cover;
            return h != null && (h.fieldSize < 2 || h.kind == Tapes.RaceKind.Solo || h.kind == Tapes.RaceKind.Practice) ? Mathf.Min(l, Mention) : l;
        }

        /// <summary>The same with this month's covers counted: a magazine has one a month, the next is a full page.</summary>
        public static int LevelNow(LifeState s, Tapes.Header h)
        {
            int l = Level(h);
            return l == Cover && CoverOf(s, MagOf(h), s.day) != null ? Page : l;
        }

        public static FootageUse CoverOf(LifeState s, string mag, int day)
        {
            if (s == null || s.footage == null) return null;
            int month = TrackRecords.MonthKey(day);
            return s.footage.Find(u => u != null && u.mag == mag && u.level == Cover && TrackRecords.MonthKey(RanOn(u)) == month);
        }

        /// <summary>The magazine that takes this sort of race.</summary>
        public static string MagOf(Tapes.Header h) => h != null && h.kind == Tapes.RaceKind.Sanctioned ? LegalMagId : StreetMagId;

        public static string MagName(string id) => id == LegalMagId ? "LAP CHART" : "LOW BEAM";

        public static string LevelWord(int level) => level == Cover ? "the cover" : level == Page ? "a full page" : level == Mention ? "a mention" : "nothing";

        /// <summary>What an upload adds at the player's standing now.</summary>
        public static int CredOf(LifeState s, string mag, int level)
        {
            level = Mathf.Clamp(level, 0, Cover);
            return mag == LegalMagId ? LegalCred[level] : StreetCred[level][Mathf.Clamp(LifeRules.StreetTier(s.streetRep).idx, 0, 3)];
        }

        // ---------------- whose it is ----------------

        public static string NewMark() => Guid.NewGuid().ToString("N").Substring(0, 12);

        static uint Hash(string s)
        {
            uint a = 2166136261;
            foreach (char c in s ?? "") a = unchecked((a ^ c) * 16777619);
            return a;
        }

        /// <summary>The mark of a career from before there were marks: its name's, the same every time it is read.</summary>
        public static string MarkOfOld(string name) => "old-" + Hash((name ?? "").Trim().ToUpperInvariant()).ToString("x8");

        public static string MarkOf(LifeState s)
        {
            if (s == null) return "";
            if (string.IsNullOrEmpty(s.careerId)) s.careerId = MarkOfOld(s.playerName);
            return s.careerId;
        }

        static string NameOf(LifeState s) => s == null || string.IsNullOrEmpty(s.playerName) ? "" : s.playerName;

        /// <summary>A race just saved: who drove it and what sort of race it was.</summary>
        public static void Sign(Tapes.Header h)
        {
            var s = LifeSimManager.Loaded;
            if (h == null || s == null) return;
            h.ownerId = MarkOf(s);
            h.ownerName = NameOf(s);
            h.kind = KindNow(s, h.fieldSize);
        }

        static Tapes.RaceKind KindNow(LifeState s, int field)
        {
            if (!string.IsNullOrEmpty(RaceHandoff.EventKey))
            {
                var e = Events.ByKey(s, RaceHandoff.EventKey);
                var ev = e != null ? Events.ById(e.id) : null;
                return ev != null && !ev.street ? Tapes.RaceKind.Sanctioned : Tapes.RaceKind.Street;
            }
            if (RaceHandoff.Solo || field < 2) return Tapes.RaceKind.Solo;
            return RaceHandoff.IsPractice ? Tapes.RaceKind.Practice : Tapes.RaceKind.Street;
        }

        /// <summary>A montage: every recording it is made of, their owner, and their best story. With one recording of
        /// another career in it, it is that career's.</summary>
        public static void SignCut(Tapes.Header h, List<Tapes.Header> sources)
        {
            if (h == null) return;
            string me = MarkOf(LifeSimManager.Loaded);
            int best = -99;
            foreach (var x in sources)
            {
                foreach (string r in x.Roots) if (!h.roots.Contains(r)) h.roots.Add(r);
                if (x.ownerId.Length > 0 && (h.ownerId.Length == 0 || x.ownerId != me)) { h.ownerId = x.ownerId; h.ownerName = x.ownerName; }
                if (h.kind == Tapes.RaceKind.Unknown || x.kind == Tapes.RaceKind.Street) h.kind = x.kind;
                best = Mathf.Max(best, Story(x));
                if (x.way != Tapes.Way.Open) { h.way = x.way; h.usedDay = x.usedDay; h.usedBy = x.usedBy; h.usedLevel = x.usedLevel; }
            }
            h.story = Mathf.Clamp(best, -99, 99);
        }

        public static bool Foreign(LifeState s, Tapes.Header h) => h != null && !string.IsNullOrEmpty(h.ownerId) && h.ownerId != MarkOf(s);

        // ---------------- once ----------------

        /// <summary>The career's own note of a use that closes this file.</summary>
        public static FootageUse UseOf(LifeState s, Tapes.Header h)
        {
            if (s == null || s.footage == null || h == null) return null;
            var mine = h.Roots;
            foreach (var u in s.footage)
                if (u != null && u.roots != null)
                    foreach (string r in u.roots) if (mine.Contains(r)) return u;
            return null;
        }

        /// <summary>What it was used for, by the save or by the file.</summary>
        public static Tapes.Way WayOf(LifeState s, Tapes.Header h)
        {
            var u = UseOf(s, h);
            return u != null ? (Tapes.Way)u.way : h != null ? h.way : Tapes.Way.Open;
        }

        /// <summary>LAB off, the old counter: any career sells any tape on the shelf, as it always did, but not one that went a way already.</summary>
        public static bool OldCounterTakes(LifeState s, Tapes.Header h) => WayOf(s, h) == Tapes.Way.Open;

        /// <summary>Why it can be neither burned nor uploaded, or null. Said on the page, in place of the choice.</summary>
        public static string Closed(LifeState s, Tapes.Header h)
        {
            if (h == null) return "The file is gone.";
            if (Foreign(s, h))
                return (h.ownerName.Length > 0 ? h.ownerName : "Somebody else") + " drove this one, in another career. You can watch it. Only that career can sell it or send it in.";
            var u = UseOf(s, h);
            var way = u != null ? (Tapes.Way)u.way : h.way;
            if (way == Tapes.Way.Open) return null;
            var roots = h.Roots;
            bool whole = u == null || (u.roots.Count == roots.Count && u.roots.TrueForAll(roots.Contains));
            string what = whole ? "This one" : "Footage from this race", day = DayOf(u != null ? u.day : h.usedDay);
            if (way == Tapes.Way.Magazine && u != null)
            {
                string mag = MagName(u.mag.Length > 0 ? u.mag : MagOf(h));
                if (Waits(u)) return what + " is with " + mag + " since " + day + ". They will write to you. No CD of it any more.";
                if (Refused(u)) return mag + " did not run " + (whole ? "this one" : "footage from this race") + ". No CD of it any more.";
                day = DayOf(RanOn(u));
            }
            return way == Tapes.Way.Disc ? what + " went to CD on " + day + "."
                                         : what + " ran in " + MagName(u != null && u.mag.Length > 0 ? u.mag : MagOf(h)) + " on " + day + ".";
        }

        /// <summary>Writes the career. The self-test puts its own here: a test never writes the career that happens to be open.</summary>
        public static Action Saving = LifeSimManager.Save;

        static string Refuse(LifeState s, Tapes.Header h)
        {
            if (s == null) return "No career is open.";
            if (LifeSimManager.ReadOnly) return "This career is open for reading only.";
            return Closed(s, h);
        }

        static FootageUse Note(LifeState s, Tapes.Header h, Tapes.Way way, string mag, int level)
        {
            if (s.footage == null) s.footage = new List<FootageUse>();
            var u = new FootageUse { way = (int)way, day = s.day, mag = mag, level = level, title = TitleOf(h), roots = new List<string>(h.Roots) };
            s.footage.Add(u);
            return u;
        }

        /// <summary>The use into every file that shares a recording with the used one. After the save: the save alone holds too.</summary>
        static void CloseFiles(LifeState s, FootageUse u)
        {
            foreach (var x in Tapes.Shelf())
            {
                if (x.way != Tapes.Way.Open || !x.Roots.Exists(u.roots.Contains)) continue;
                x.way = (Tapes.Way)u.way;
                x.usedDay = u.day;
                x.usedLevel = u.level;
                x.usedBy = MarkOf(s);
                if (x.ownerId.Length == 0) { x.ownerId = MarkOf(s); x.ownerName = NameOf(s); }
                Tapes.Stamp(x);
            }
        }

        /// <summary>BURN TO CD. The disc on the desk, or null and why not.</summary>
        public static FootageDisc Burn(LifeState s, Tapes.Header h, out string why)
        {
            why = Refuse(s, h);
            if (why != null) return null;
            Tapes.KeepOriginals(new List<Tapes.Header> { h });
            var u = Note(s, h, Tapes.Way.Disc, "", 0);
            var d = new FootageDisc { id = h.id, title = u.title, price = Tapes.Price(h), day = s.day };
            if (s.discs == null) s.discs = new List<FootageDisc>();
            s.discs.Add(d);
            s.calendarLog.Add(LifeRules.LogDate(s.day) + ": burned a race to CD (" + h.venueName + ")");
            Saving();
            CloseFiles(s, u);
            return d;
        }

        /// <summary>UPLOAD. The story as it ran and what it brought, or null and why not (a story nobody wants closes nothing).</summary>
        public static FootageUse Publish(LifeState s, Tapes.Header h, out int gain, out string why)
        {
            gain = 0;
            why = Refuse(s, h);
            if (why != null) return null;
            string mag = MagOf(h);
            int level = LevelNow(s, h);
            if (level <= 0) { why = NoThanks(h); return null; }
            Tapes.KeepOriginals(new List<Tapes.Header> { h });
            int cred = CredOf(s, mag, level);
            var u = Note(s, h, Tapes.Way.Magazine, mag, level);
            u.head = Headline(h);
            float before = mag == LegalMagId ? s.racingRep : s.streetRep, after = Mathf.Min(100f, before + cred);
            if (mag == LegalMagId) s.racingRep = after; else s.streetRep = after;
            gain = Mathf.RoundToInt(after - before);
            s.calendarLog.Add(LifeRules.LogDate(s.day) + ": " + MagName(mag) + " ran your race (" + h.venueName + "), " + LevelWord(level));
            Saving();
            CloseFiles(s, u);
            return u;
        }

        /// <summary>LAB off, the old counter: a tape sold there is used like a burned one (its file goes with it). Before the save.</summary>
        public static FootageUse NoteOldSale(LifeState s, Tapes.Header h) => Note(s, h, Tapes.Way.Disc, "", 0);
        public static void CloseAfter(LifeState s, FootageUse u) { if (u != null) CloseFiles(s, u); }

        /// <summary>The video store takes a disc.</summary>
        public static bool Sell(LifeState s, FootageDisc d)
        {
            if (s == null || d == null || LifeSimManager.ReadOnly || s.discs == null || !s.discs.Remove(d)) return false;
            s.money += d.price;
            s.calendarLog.Add(LifeRules.LogDate(s.day) + ": sold a race CD (" + d.title + ") at the video store, " + MenuKit.Money(d.price));
            Saving();
            return true;
        }

        // ---------------- the words ----------------

        static string Place(Tapes.Header h) => h.fieldSize < 2 ? "solo run" : h.finishPos > 0 ? Ordinal(h.finishPos) + " of " + h.fieldSize : "";

        static string Ordinal(int n) => n + (n % 100 / 10 == 1 ? "th" : n % 10 == 1 ? "st" : n % 10 == 2 ? "nd" : n % 10 == 3 ? "rd" : "th");

        static readonly char[] Digits = "0123456789".ToCharArray();

        /// <summary>A road's name as one writes it: "BEECH GAP - NC 215" is "Beech Gap NC 215".</summary>
        public static string RoadOf(Tapes.Header h)
        {
            var words = (h.venueName ?? "").Replace(" \u2014 ", " ").Replace(" - ", " ").Split(' ');
            for (int i = 0; i < words.Length; i++)
            {
                string w = words[i];
                if (w.Length < 2 || w.IndexOfAny(Digits) >= 0 || w == "US" || w == "NC" || w == "SC" || w == "II" || w == "III" || w != w.ToUpperInvariant()) continue;
                var c = w.ToLowerInvariant().ToCharArray();
                for (int k = 0; k < c.Length; k++) if (char.IsLetter(c[k]) && (k == 0 || !char.IsLetterOrDigit(c[k - 1]) && c[k - 1] != '\'')) c[k] = char.ToUpperInvariant(c[k]);
                words[i] = new string(c);
            }
            return string.Join(" ", words);
        }

        /// <summary>"Jun 12".</summary>
        public static string DayOf(int day)
        {
            string d = LifeRules.LogDate(day);
            return d.Length < 4 ? d : d.Substring(0, 1) + d.Substring(1, 2).ToLowerInvariant() + d.Substring(3);
        }

        /// <summary>The file's name, first half: the road and the place. "Gillespie Gap, 2nd of 4".</summary>
        public static string TitleOf(Tapes.Header h)
        {
            string p = h.montage ? "highlights" : Place(h);
            return RoadOf(h) + (p.Length > 0 ? ", " + p : "");
        }

        /// <summary>The second half: the car and the date. "KURAI 240, Jun 12 199X".</summary>
        public static string UnderOf(Tapes.Header h)
        {
            string car = LifeHomeScreen.ShortCar(h.PlayerCarName), date = DayOf(h.day) + " " + LifeRules.YearOnScreen(LifeRules.DateOf(h.day));
            return car.Length > 0 ? car + ", " + date : date;
        }

        static int Pick(Tapes.Header h, int n) => (int)(Hash(h.id) % (uint)n);

        static bool Any(Tapes.Header h, ushort tag) => h.clips != null && h.clips.Exists(c => c.Has(tag));

        static bool Wrecked(Tapes.Header h) =>
            h.clips != null && h.clips.Count > 0 ? Any(h, TapeClip.Crash) || Any(h, TapeClip.Spin) : h.crashes > 0;

        /// <summary>The magazine does not want it, in its own words. It judges the race, never the one who sent it.</summary>
        public static string NoThanks(Tapes.Header h)
        {
            bool legal = MagOf(h) == LegalMagId, bent = Wrecked(h);
            string[] say = legal
                ? bent ? new[] { "More bodywork than racing in this one. Not for our pages, but the video store loves those.",
                                 "We print results, not repairs. Try the video store with it." }
                       : new[] { "A tidy race, and a quiet one. No report in it for us this time.",
                                 "Nothing happened that our readers would turn a page for. The next one, maybe." }
                : bent ? new[] { "We watched it twice. That's a wreck, not a race. The video store pays for wrecks.",
                                 "Too much bent metal, not enough street. Somebody will want it on CD, though." }
                       : new[] { "We watched it twice. Good road, but there's no story in it for us.",
                                 "Quiet night, huh? Nothing in it we could write up. Keep them coming." };
            return say[Pick(h, say.Length)];
        }

        /// <summary>The headline it runs under: the best thing in it.</summary>
        public static string Headline(Tapes.Header h)
        {
            string at = RoadOf(h).ToUpperInvariant();
            if (h.fieldSize > 1 && h.margin < 0.5f)
                return (h.won ? "WON BY " : "SETTLED BY ") + h.margin.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture) + " SECONDS";
            if (Any(h, TapeClip.Pass)) return Pick(h, 2) == 0 ? "THE PASS AT " + at : "ONE MOVE, AND IT STUCK";
            if (Any(h, TapeClip.Door)) return "DOOR TO DOOR AT " + at;
            if (h.won) return "FIRST ONE HOME AT " + at;
            if (Any(h, TapeClip.Slide)) return "SIDEWAYS AT " + at;
            return "SEEN AT " + at;
        }

        /// <summary>What an upload does for the player, before he chooses: no number.</summary>
        public static string Promise(LifeState s, string mag, int level)
        {
            bool legal = mag == LegalMagId;
            if ((legal ? s.racingRep : s.streetRep) >= 100f)   // (the choice is final: do not promise what cannot come)
                return legal ? "Everybody at the track knows your name already. No more racing rep, no money."
                             : "Everybody on the street knows your name already. No more street rep, no money.";
            switch (level)
            {
                case Cover: return legal ? "Everybody at the track sees your car. Racing rep, no money." : "The whole street sees your car. Street rep, no money.";
                case Page: return legal ? "People at the track will know your name. Racing rep, no money." : "People on the street will talk about you. Street rep, no money.";
                default: return legal ? "A few more people at the track will know your name. A little racing rep, no money."
                                      : "A few more people on the street will know your name. A little street rep, no money.";
            }
        }
    }
}
