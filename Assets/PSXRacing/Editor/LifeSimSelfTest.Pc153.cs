using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEngine;
using PSXRacing.LifeSim;

namespace PSXRacing.EditorTools
{
    /// <summary>The owner's second list of 2026-12-31 (PC152): the magazine answers (13), the results after a race (6), the player's page (7 to 9), the
    /// icons (12). PSX_PC152_SAVE = a COPY of his career.</summary>
    public static partial class LifeSimSelfTest
    {
        public static void RunPc153()
        {
            log = new StringBuilder();
            failures = 0;
            var editionWas = Edition.Simulated;
            Edition.Simulate(EditionKind.All);
            try { RunPc153Tests(); }
            finally { LifeSimManager.UseCareerSave(); Edition.Simulate(editionWas); }
            Line(failures == 0 ? "PC153 SELF-TEST OK" : "PC153 SELF-TEST FAILED (" + failures + ")");
            Debug.Log(log.ToString());
            File.WriteAllText(Path.Combine(Application.dataPath, "../PSXRacing_selftest_pc153.txt"), log.ToString());
        }

        static void RunPc153Tests()
        {
            LifeSimManager.UseScratchSave("selftest.pc153");
            BenchWorld(50f);
            Guard(nameof(TestMagazineAnswers), TestMagazineAnswers);
            Guard(nameof(TestDriverFile), TestDriverFile);
            Guard(nameof(TestDeskIcons), TestDeskIcons);
        }

        static void TestMagazineAnswers()
        {
            Line("A MAGAZINE ANSWERS (owner, 12-31, slide 13: in print the same minute, without a word)");
            var saving = RaceFootage.Saving; bool lettersWas = RaceFootage.Letters;
            RaceFootage.Saving = () => { };
            RaceFootage.Letters = true;
            try
            {
                LifeState World() { var w = new LifeState { playerName = "ROBIN", day = LifeRules.NewGameDay + 40 }; FootageShots.Use(w); return w; }
                Tapes.Header File(string id) => Tapes.Shelf().Find(x => x.id == id);

                // ---- one they want ----
                var s = World();
                float rep = s.racingRep; int money = s.money, sentOn = s.day;
                var u = RaceFootage.Send(s, File("legal"), out string why);
                Check(u != null && RaceFootage.Waits(u) && s.racingRep == rep, "sent: with them, and no rep yet", why);
                Check(u.answerDay >= sentOn + RaceFootage.AnswerFrom && u.answerDay <= sentOn + RaceFootage.AnswerTo, "the answer comes in 2 to 4 days", u.answerDay - sentOn);
                Check(RaceFootage.Burn(s, File("legal"), out why) == null && why.Contains("LAP CHART") && why.Contains("No CD"), "it cannot go to CD while they have it", why);
                Check(RaceFootage.OnSite(s, RaceFootage.LegalMagId, s.day).Count == 0 && RaceFootage.Unseen(s) == null, "not on their site, nothing to tell yet");
                int mails = s.mail.Count, lines = s.calendarLog.Count;
                for (s.day = sentOn + 1; s.day < u.answerDay; s.day++) RaceFootage.Tick(s);
                Check(RaceFootage.Waits(u) && s.mail.Count == mails, "before the day: silence");
                RaceFootage.Tick(s);
                Check(!u.waiting && u.level == RaceFootage.Cover && u.gain == 3 && s.racingRep == rep + 3, "on the day: the cover, racing rep +3", "level " + u.level + ", +" + u.gain);
                Check(s.mail.Count == mails + 1 && s.mail[mails].subject == "LAP CHART RAN YOUR RACE" && HomeMail.From(s.mail[mails]) == "LAP CHART" && s.mail[mails].body.Contains("rep +3"), "a letter says so, with the rep", s.mail[mails].body);
                Check(s.calendarLog.Count == lines + 1 && s.calendarLog[lines].Contains("RACING REP +3"), "and the diary", s.calendarLog[lines]);
                Check(RaceFootage.Unseen(s) == u, "the house shows it once");
                Check(s.money == money, "no money for it");
                Check(File("legal").usedLevel == RaceFootage.Cover && File("legal").way == Tapes.Way.Magazine, "the file knows it too");
                var on = RaceFootage.OnSite(s, RaceFootage.LegalMagId, s.day);
                Check(on.Count == 1 && RaceFootage.FileOf(on[0], null)?.id == "legal", "it stands on their site and the recording is there to play");
                Check(RaceFootage.Burn(s, File("legal"), out why) == null, "still no CD", why);
                Check(RaceFootage.Drop(s, File("legal")) && File("legal") == null && RaceFootage.FileOf(u, null) != null, "he deletes the file: gone from the folder, their site still plays it");
                int next = TrackRecords.LastDay(TrackRecords.MonthKey(s.day)) + 1;
                Check(RaceFootage.OnSite(s, RaceFootage.LegalMagId, next).Count == 0, "next month's site is open again");
                s.day = next; RaceFootage.Tick(s);
                Check(RaceFootage.FileOf(u, null) == null, "and the file put aside is gone");

                // ---- one they do not want ----
                s = World();
                float street = s.streetRep;
                u = RaceFootage.Send(s, File("mess"), out why);
                Check(u != null, "a race with crashes can be sent too: nobody says beforehand", why);
                s.day = u.answerDay; RaceFootage.Tick(s);
                Check(RaceFootage.Refused(u) && u.gain == 0 && s.streetRep == street && s.mail.Last().subject == "LOW BEAM DID NOT RUN YOUR RACE", "they say no: no rep", s.mail.Last().body);
                Check(RaceFootage.Burn(s, File("mess"), out why) == null && why.Contains("did not run"), "and it cannot be burned after that", why);
                Check(RaceFootage.OnSite(s, RaceFootage.StreetMagId, s.day).Count == 0, "their site does not have it");

                // ---- a career that slept over it, and saved in between ----
                s = World();
                u = RaceFootage.Send(s, File("good"), out why);
                var t = JsonUtility.FromJson<LifeState>(JsonUtility.ToJson(s));
                var v = t.footage.Find(x => x.file == "good");
                Check(v != null && v.waiting && v.answerDay == u.answerDay && v.want == u.want, "saved and loaded: the same answer on the same day");
                t.day += 9; RaceFootage.Tick(t); RaceFootage.Tick(t);
                Check(!v.waiting && t.mail.Count(m => RaceFootage.MagOfMail(m) != null) == 1, "nine days later: one answer, not nine");
                Check(RaceFootage.OnSite(t, RaceFootage.StreetMagId, t.day).Count == (v.level > 0 ? 1 : 0), "in the month it was answered");

                // ---- PC151's: in print since the minute it was sent ----
                var old = new FootageUse { way = 2, mag = RaceFootage.LegalMagId, day = t.day, level = 2, head = "X", title = "Y", roots = new List<string> { "legal" } };
                t.footage.Add(old);
                Check(RaceFootage.OnSite(t, RaceFootage.LegalMagId, t.day).Contains(old) && RaceFootage.Unseen(t) != old && RaceFootage.FileOf(old, null)?.id == "legal", "one from before stays in print, plays, and is not announced");

                // ---- how often ----
                int no = 0, n = 0;
                for (int i = 0; i < 400; i++)
                {
                    var h = File("clean"); h.id = "dice" + i; h.roots.Clear();
                    s = new LifeState { playerName = "ROBIN", day = 200 };
                    var w = RaceFootage.Send(s, h, out why);
                    if (w == null) { Check(false, "sent", why); break; }
                    n++; if (w.want == 0) no++;
                }
                Line("  a small story (" + RaceFootage.LevelWord(RaceFootage.Level(File("clean"))) + "): turned down " + no + " of " + n);
                Check(no > 80 && no < 240, "a small story is turned down now and then, not always", no + "/" + n);

                // ---- the pages ----
                Playing(World());
                s = LifeSimManager.State;
                s.cars.Add(new OwnedCar { id = "c1", specId = CarCatalog.All[0].id, displayName = CarCatalog.All[0].name }); s.activeCar = "c1";
                u = RaceFootage.Send(s, File("legal"), out why); s.day = u.answerDay; RaceFootage.Tick(s);
                using (var p = new PageHand("main", new Vector2(2572, 1447)))
                {
                    Check(p.Get<string>("tab") == "magnote" && p.Has("MAG_SITE"), "home: their answer is the first page", p.Get<string>("tab"));
                    p.Press("MAG_DONE");
                    Check(p.Get<string>("tab") == "main" && RaceFootage.Unseen(s) == null, "GO ON: the house, and it does not come again", p.Get<string>("tab"));
                }
            }
            finally { RaceFootage.Saving = saving; RaceFootage.Letters = lettersWas; FootageShots.Done(); }
        }
    }
}
