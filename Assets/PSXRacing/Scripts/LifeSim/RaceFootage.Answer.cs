using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace PSXRacing.LifeSim
{
    /// <summary>
    /// THE MAGAZINE ANSWERS (owner, 2026-12-31: "I tried to send my race footage to Lap Chart magazine, but instead of getting a response I was asked to
    /// watch or delete. I should be able to see the footage on their website for the month, if it was selected (it may not be, still don't get to burn and
    /// sell it). It would be nice to get a notification that it was selected and a notification of REP increase").
    ///
    /// Any race of his can be sent; nobody says beforehand what they think of it. The use is noted that minute, so the disc is closed from then on. Two to
    /// four days later (<see cref="Tick"/>, the day's rollover) they answer: by the story in it (<see cref="Level"/>), one cover a month, and a small story has to
    /// be lucky. The rep comes with the answer. It stands on their site for the calendar month it ran in, and plays there; a file he throws away in that time
    /// is put aside for them (<see cref="Drop"/>).
    ///
    /// Switch: PSX_MAGLETTERS=1 / 0 (LAB "magletters"). Off = in print the same minute, as PC151 had it. What is on its way is answered all the same.
    /// </summary>
    public static partial class RaceFootage
    {
        public const bool LettersStartOn = true;
        static int letters = -1;
        public static bool Letters
        {
            get
            {
                if (letters < 0) letters = (Environment.GetEnvironmentVariable("PSX_MAGLETTERS") is string v && v.Length > 0 ? v == "1" : LettersStartOn) ? 1 : 0;
                return letters == 1;
            }
            set => letters = value ? 1 : 0;
        }

        /// <summary>The soonest and the latest day of an answer, counted from the day it was sent.</summary>
        public const int AnswerFrom = 2, AnswerTo = 4;
        /// <summary>How often (in 100) a magazine has room for a race that is worth a mention, and for one worth a page. A cover always has.</summary>
        public const int RoomMention = 60, RoomPage = 90;

        /// <summary>Sent and not answered.</summary>
        public static bool Waits(FootageUse u) => u != null && u.way == (int)Tapes.Way.Magazine && u.waiting;
        /// <summary>They said no.</summary>
        public static bool Refused(FootageUse u) => u != null && u.way == (int)Tapes.Way.Magazine && !u.waiting && u.level <= 0;
        /// <summary>The day it was in print from: the answer's, or (an older career) the day it was sent.</summary>
        public static int RanOn(FootageUse u) => u.answerDay > 0 ? u.answerDay : u.day;

        /// <summary>What they will give it: its story, and whether there is room. The same however often it is asked.</summary>
        static int Chosen(Tapes.Header h)
        {
            int l = Level(h), dice = (int)(Hash("room:" + h.id) % 100u);
            return l == Mention && dice >= RoomMention ? 0 : l == Page && dice >= RoomPage ? Mention : l;
        }

        /// <summary>SEND IT IN. The use as it stands with them, or null and why not.</summary>
        public static FootageUse Send(LifeState s, Tapes.Header h, out string why)
        {
            why = Refuse(s, h);
            if (why != null) return null;
            Tapes.KeepOriginals(new List<Tapes.Header> { h });
            var u = Note(s, h, Tapes.Way.Magazine, MagOf(h), 0);
            u.waiting = true;
            u.file = h.id;
            u.car = h.playerIndex >= 0 && h.playerIndex < h.cars.Count ? h.cars[h.playerIndex].specId ?? "" : "";
            u.want = Chosen(h);
            u.answerDay = s.day + AnswerFrom + (int)(Hash("day:" + h.id) % (uint)(AnswerTo - AnswerFrom + 1));
            u.head = Headline(h);
            u.no = Level(h) <= 0 ? NoThanks(h) : "A good one, and there was no room left for it this month. Send us the next one.";
            s.calendarLog.Add(LifeRules.LogDate(s.day) + ": sent a race to " + MagName(u.mag) + " (" + h.venueName + ")");
            Saving();
            CloseFiles(s, u);
            return u;
        }

        /// <summary>The day has turned: whoever has something of his long enough answers. The caller saves.</summary>
        public static void Tick(LifeState s)
        {
            if (s == null || s.footage == null) return;
            bool any = false;
            foreach (var u in s.footage) if (Waits(u) && s.day >= u.answerDay) { Answer(s, u); any = true; }
            if (any || LifeRules.DayOfMonth(s.day) == 1) ClearAside(s);
        }

        static void Answer(LifeState s, FootageUse u)
        {
            u.waiting = false;
            u.answerDay = s.day;
            u.level = Mathf.Clamp(u.want, 0, Cover);
            if (u.level == Cover) { u.level = 0; u.level = CoverOf(s, u.mag, s.day) != null ? Page : Cover; }   // (one cover a month)
            bool legal = u.mag == LegalMagId;
            string name = MagName(u.mag), subject, body;
            if (u.level > 0)
            {
                float before = legal ? s.racingRep : s.streetRep, after = Mathf.Min(100f, before + CredOf(s, u.mag, u.level));
                if (legal) s.racingRep = after; else s.streetRep = after;
                u.gain = LifeRules.RepShown(after) - LifeRules.RepShown(before);
                string rep = u.gain > 0 ? RepWord(u.mag) + " +" + u.gain : "";
                subject = name + " RAN YOUR RACE";
                body = "\"" + u.head + "\"\n" + u.title + ".\n\nIt got " + LevelWord(u.level) + ", and it is on our site for all of " + MonthOf(s.day) + "." +
                       (u.gain > 0 ? "\n\nPeople " + (legal ? "at the track" : "on the street") + " have seen it: " + rep.ToLowerInvariant() + "." : "");
                s.calendarLog.Add(LifeRules.LogDate(s.day) + ": " + name + " ran your race (" + u.title + "), " + LevelWord(u.level) + (rep.Length > 0 ? " \u00b7 " + rep : ""));
            }
            else
            {
                subject = name + " DID NOT RUN YOUR RACE";
                body = u.title + ".\n\n\"" + u.no + "\"";
                s.calendarLog.Add(LifeRules.LogDate(s.day) + ": " + name + " did not run your race (" + u.title + ")");
            }
            if (s.mail == null) s.mail = new List<MailItem>();
            s.mail.Add(new MailItem { day = s.day, subject = subject, body = body, read = false, expiresDay = s.day + 14 });
            Restamp(s, u);
        }

        public static string RepWord(string mag) => mag == LegalMagId ? "RACING REP" : "STREET REP";

        static string MonthOf(int day) { string m = LifeRules.MonthNames[LifeRules.MonthOf(day) - 1]; return m.Substring(0, 1) + m.Substring(1).ToLowerInvariant(); }

        /// <summary>The magazine a letter is from, or null.</summary>
        public static string MagOfMail(MailItem m)
        {
            string t = m?.subject ?? "";
            foreach (string id in new[] { StreetMagId, LegalMagId })
                if (t == MagName(id) + " RAN YOUR RACE" || t == MagName(id) + " DID NOT RUN YOUR RACE") return id;
            return null;
        }

        /// <summary>An answer he has not been shown yet, the oldest first.</summary>
        public static FootageUse Unseen(LifeState s) => s?.footage?.Find(u => u != null && u.answerDay > 0 && !u.waiting && !u.seen);

        /// <summary>What of his a magazine shows this month, the cover first, then the newest.</summary>
        public static List<FootageUse> OnSite(LifeState s, string mag, int day)
        {
            var list = new List<FootageUse>();
            if (s?.footage == null) return list;
            int month = TrackRecords.MonthKey(day);
            foreach (var u in s.footage) if (u != null && u.mag == mag && !u.waiting && u.level > 0 && TrackRecords.MonthKey(RanOn(u)) == month) list.Add(u);
            list.Sort((a, b) => a.level != b.level ? b.level.CompareTo(a.level) : RanOn(b).CompareTo(RanOn(a)));
            return list;
        }

        // ---------------- the file they show ----------------

        /// <summary>Files he deleted while a magazine had them (not in the folder any more).</summary>
        static string AsideDir => Path.Combine(Tapes.Dir, "Sent");

        static bool Made(FootageUse u, Tapes.Header h) =>
            !string.IsNullOrEmpty(u.file) ? h.id == u.file : u.roots.Count == h.Roots.Count && u.roots.TrueForAll(h.Roots.Contains);

        /// <summary>The recording a use was made with, from the folder or from what was put aside; null when there is none any more.</summary>
        public static Tapes.Header FileOf(FootageUse u, List<Tapes.Header> shelf)
        {
            if (u == null || u.roots == null) return null;
            var h = (shelf ?? Tapes.Shelf()).Find(x => Made(u, x));
            return h ?? Aside().Find(x => Made(u, x));
        }

        static List<Tapes.Header> Aside()
        {
            var list = new List<Tapes.Header>();
            try
            {
                if (!Directory.Exists(AsideDir)) return list;
                foreach (string path in Directory.GetFiles(AsideDir, "*.tape"))
                    using (var fs = File.OpenRead(path))
                    {
                        var h = Tapes.ReadHeader(fs, out _);
                        if (h == null) continue;
                        h.path = path;
                        list.Add(h);
                    }
            }
            catch (Exception e) { Debug.LogWarning("[Footage] aside: " + e.Message); }
            return list;
        }

        static bool StillShown(LifeState s, FootageUse u) =>
            Waits(u) || u.way == (int)Tapes.Way.Magazine && u.level > 0 && TrackRecords.MonthKey(RanOn(u)) == TrackRecords.MonthKey(s.day);

        /// <summary>DELETE in the folder. One a magazine has or shows this month goes out of the folder and stays with them.</summary>
        public static bool Drop(LifeState s, Tapes.Header h)
        {
            var u = h != null && s?.footage != null ? s.footage.Find(x => x != null && x.roots != null && StillShown(s, x) && Made(x, h)) : null;
            if (u == null) return Tapes.Remove(h);
            try
            {
                Directory.CreateDirectory(AsideDir);
                string to = Path.Combine(AsideDir, Path.GetFileName(h.path));
                if (File.Exists(to)) File.Delete(to);
                File.Move(h.path, to);
                RaceStill.Moved(h.path, to);
                return true;
            }
            catch (Exception e) { Debug.LogWarning("[Footage] aside: " + e.Message); return false; }
        }

        /// <summary>What was put aside for a month that is over goes. Only this career's own.</summary>
        static void ClearAside(LifeState s)
        {
            foreach (var h in Aside())
            {
                var u = s.footage.Find(x => x != null && x.roots != null && Made(x, h));
                if (u != null && !StillShown(s, u)) Tapes.Remove(h);
            }
        }

        /// <summary>The answer into the files that say it is with them.</summary>
        static void Restamp(LifeState s, FootageUse u)
        {
            string me = MarkOf(s);
            foreach (var x in Tapes.Shelf())
            {
                if (x.way != Tapes.Way.Magazine || x.usedBy != me || !x.Roots.Exists(u.roots.Contains)) continue;
                x.usedDay = u.answerDay;
                x.usedLevel = u.level;
                Tapes.Stamp(x);
            }
        }
    }
}
