using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using UnityEngine;
using PSXRacing;
using PSXRacing.LifeSim;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// THE QUESTION BEFORE SOMETHING BOOKED IS SKIPPED (life148-1228; the owner, 2026-12-28: "There should be a confirmation
    /// prompt before skipping Events or obligations like Car Meets or Work Shift"). His own case first (SAT MORNING, the
    /// ROOKIE CUP's first race, SLEEP), then every kind of thing the calendar knows, what each costs, and what is NOT asked;
    /// eight weeks of a full calendar slept through, holding what was asked against what the rules then took; and a walk
    /// through the source: no button that moves the clock without the question in front of it.
    /// </summary>
    public static partial class LifeSimSelfTest
    {
        static void RunSkipAskTests()
        {
            Guard(nameof(TestSkipAsk), TestSkipAsk);
            Guard(nameof(TestSkipAskWeeks), TestSkipAskWeeks);
            Guard(nameof(TestSkipAskDoors), TestSkipAskDoors);
            SkipPrompt.Asked = null; SkipAsk.ForgetYes(); CarMeets.ArrivedDay = 0; Duty.lastNotice = null;
        }

        static string SkText(List<SkipAsk.Miss> l) => l.Count == 0 ? "nothing" : string.Join(" | ", l.Select(m => m.name + " (" + m.when + "): " + m.cost));

        /// <summary>The clock put to a block without living up to it.</summary>
        static void SkAt(LifeState s, int day, int slot) { s.day = day; s.slotIndex = slot; }

        /// <summary>A member of this club from the first day, its board dealt.</summary>
        internal static ClubStanding SkMember(LifeState s, ClubDef c)
        {
            var st = Clubs.StandingOf(s, c);
            if (st == null) { s.clubs.Add(st = new ClubStanding { id = c.id }); }
            if (st.board == null || st.board.Count == 0)
            {
                st.board = new List<RankEntry>();
                typeof(Clubs).GetMethod("DealBoard", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic).Invoke(null, new object[] { st, c });
            }
            st.member = true; st.from = 0;
            return st;
        }

        static void TestSkipAsk()
        {
            Line("before anything booked is skipped - what is asked, and what it says it costs:");
            if (!CarCatalog.Ready) { Check(false, "the catalog loads"); return; }
            SkipAsk.ForgetYes(); CarMeets.ArrivedDay = 0;
            var s = EvCareer(EvCivic79);
            s.playerJob = "";
            var ev = Events.ById("rookie");
            bool up = Events.SignUp(s, ev, out string said);
            Check(up, "signed up for the rookie cup", said);
            if (!up) return;
            var e = s.evEntries[s.evEntries.Count - 1];
            int d1 = Events.RaceDay(ev, e.edition, 0), d2 = Events.RaceDay(ev, e.edition, 1);

            // HIS PICTURE: Saturday MORNING, race 1 of 2, SLEEP.
            SkAt(s, d1, LifeRules.MorningSlot);
            var l = SkipAsk.In(s, LifeRules.SleepBlocks(s));
            Check(l.Count == 1 && l[0].kind == SkipAsk.Event, "SAT MORNING of race 1: one thing would be missed", SkText(l));
            Check(SkipAsk.Title(l, SkipPrompt.Sleeping(s).ask) == "SLEEP THROUGH ROOKIE - RACE 1 OF 2?", "and the question is his own", SkipAsk.Title(l, SkipPrompt.Sleeping(s).ask));
            string cost = l.Count > 0 ? l[0].cost : "";
            Check(cost.Contains("racing rep -" + Events.NoShowRacingRep) && cost.Contains(MenuKit.Money(ev.bonus)) && cost.Contains("Race 2 is still yours") && !cost.Contains("entry fee") && cost.Contains("race is gone. Race 2"),
                  "it costs what the rules take: rep, the bonus for winning both; race 2 stays his and so does its entry", cost);
            Check(SkipAsk.In(s, 1, SkipAsk.Event).Count == 0, "running the race is not missing it");
            var home = new GameObject("skipask_home") { hideFlags = HideFlags.HideAndDontSave };
            try
            {
                var was = LifeSimManager.State;
                var line = typeof(LifeHomeScreen).GetMethod("DriveLine", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
                var state = typeof(LifeHomeScreen).GetProperty("S", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic);
                Check(line != null && state != null, "(the DRIVE button's line is still where this test looks for it)");
                LifeSimManager.StartNewGame("SKIPASK", 25, LifeRules.DefaultJobIndex);
                var g = LifeSimManager.State;
                g.playerJob = ""; g.money = 20000; g.evEntries = s.evEntries; SkAt(g, d1, LifeRules.MorningSlot);
                string says = line != null ? (string)line.Invoke(home.AddComponent<LifeHomeScreen>(), null) : "";
                Check(says == "EVENT NOW: ROOKIE - RACE 1 OF 2", "DRIVE no longer says NOTHING BOOKED under the race of that same block", says);
            }
            finally { Object.DestroyImmediate(home); }

            // the last race of an entry that ran none
            e.place[0] = Events.NoShow;
            SkAt(s, d2, LifeRules.MorningSlot);
            l = SkipAsk.In(s, 1);
            Check(l.Count == 1 && l[0].cost.Contains(MenuKit.Money(e.fee) + " entry fee is gone.") && !l[0].cost.Contains(MenuKit.Money(ev.bonus)),
                  "race 2 after a missed race 1: the entry is gone, and no bonus is spoken of that is lost already", SkText(l));
            e.place[0] = 1;
            l = SkipAsk.In(s, 1);
            Check(l.Count == 1 && l[0].cost.Contains(MenuKit.Money(ev.bonus)) && !l[0].cost.Contains("entry fee"), "and after a win in race 1 it is the bonus", SkText(l));
            e.place[1] = 3;
            Check(SkipAsk.In(s, 1).Count == 0, "a race that has been run is asked about no more");
            e.place[0] = e.place[1] = Events.Pending;

            // nothing booked, nothing asked
            SkAt(s, d1 + 3, LifeRules.MorningSlot);
            Check(SkipAsk.In(s, 6).Count == 0, "a whole TUESDAY with nothing in it: never a question", SkText(SkipAsk.In(s, 6)));

            // a race he wrote in himself
            Check(LifeRules.Book(s, s.day, LifeRules.NoonSlot, 0, false), "a race of his own booked for NOON");
            Check(SkipAsk.In(s, 1).Count == 0 && SkipAsk.In(s, 2).Count == 1, "the block before it is free, the one it is in is not", SkText(SkipAsk.In(s, 2)));
            SkAt(s, s.day, LifeRules.NoonSlot);
            Check(SkipAsk.In(s, 1, SkipAsk.Race).Count == 0 && SkipAsk.In(s, 1).Count == 1 && SkipAsk.In(s, 1)[0].cost.Contains("Nothing to pay"), "it costs nothing but the race", SkText(SkipAsk.In(s, 1)));
            s.bookings.Clear();

            // the shift: its first block, its last, the second miss
            s.playerJob = LifeRules.DeliveryJobName; s.jobFrom = 0; s.dutyFrom = 0;
            int mon = d1 + 2;
            Check(LifeRules.WeekCol(mon) == WorkSchedule.Mon, "(that day is a MONDAY)", LifeRules.DateLabel(mon));
            SkAt(s, mon, LifeRules.AfternoonSlot);
            l = SkipAsk.In(s, LifeRules.SleepBlocks(s));
            Check(l.Count == 1 && l[0].kind == SkipAsk.Shift && l[0].partly && l[0].cost.Contains("evening"), "a nap in the shift's first block: asked, and that he can still clock on", SkText(l));
            l = SkipAsk.In(s, 2);
            Check(l.Count == 1 && !l[0].partly && l[0].cost.Contains("warning"), "both blocks: the first miss is a warning", SkText(l));
            SkAt(s, mon, LifeRules.EveningSlot);
            l = SkipAsk.In(s, 1);
            Check(l.Count == 1 && !l[0].partly, "from its second block too", SkText(l));
            s.dutyLog.Add(new DutyRecord { day = mon - 4, slot = LifeRules.AfternoonSlot, kind = Duty.KindShift, outcome = Duty.Missed, club = "", note = "" });
            l = SkipAsk.In(s, 1);
            Check(l.Count == 1 && l[0].cost.Contains("laid off") && l[0].cost.Contains("second missed shift"), "the second miss in 14 days: laid off, and it says so", SkText(l));
            Check(SkipAsk.In(s, 1, SkipAsk.Shift).Count == 0, "going to work is not missing it");
            s.workedToday = true;
            Check(SkipAsk.In(s, 1).Count == 0, "nor is a shift that has been worked");
            s.workedToday = false; s.dutyLog.Clear();
            SkAt(s, mon, LifeRules.NoonSlot);
            Check(SkipAsk.In(s, 1).Count == 0, "NOON before the shift is his own");
            s.fate.injuredFrom = mon - 1; s.fate.injuredUntil = mon + 1; SkAt(s, mon, LifeRules.EveningSlot);
            Check(!CrashFates.ExcusedOn(s, mon) || SkipAsk.In(s, 1).Count == 0, "hurt and excused: nobody asks about a shift that costs nothing");
            s.fate.injuredFrom = s.fate.injuredUntil = 0;

            // the clubs and the open meet
            s.playerJob = "";
            int fri = d1 - 1;
            SkAt(s, fri, LifeRules.NightSlot);
            l = SkipAsk.In(s, LifeRules.SleepBlocks(s));
            Check(l.Count == 1 && l[0].kind == SkipAsk.Lot && l[0].cost.Contains("costs nothing") && l[0].cost.Contains("SAT"), "FRI NIGHT: the car meet, which costs nothing, and when the next one is", SkText(l));
            CarMeets.ArrivedDay = fri;
            Check(SkipAsk.In(s, 1).Count == 0, "he has been to it tonight: go home unasked");
            CarMeets.ArrivedDay = 0;
            var c = Clubs.ById("american");
            var st = SkMember(s, c);
            l = SkipAsk.In(s, 1);
            Check(l.Count == 1 && l[0].kind == SkipAsk.Meet && l[0].name == "THE AMERICAN CLUB MEET" && l[0].cost.StartsWith("Strike 1 of 2"), "a member: his club's meet instead of it, once, and the strike", SkText(l));
            Check(SkipAsk.In(s, 1, SkipAsk.Meet + ":american").Count == 0 && SkipAsk.In(s, 1, SkipAsk.Meet + ":euro").Count == 1, "being there for one club excuses him from that one only");
            SkAt(s, fri + 7, LifeRules.NightSlot);
            s.dutyLog.Add(new DutyRecord { day = fri, slot = LifeRules.NightSlot, kind = Duty.KindMeet, outcome = Duty.Missed, club = "american", note = "" });
            l = SkipAsk.In(s, 1);
            Check(l.Count == 1 && l[0].cost.Contains("you are out of the club"), "the second miss puts him out, and it says so", SkText(l));
            s.dutyLog.Clear(); st.member = false;

            // the dyno, and a call-out's last day
            SkAt(s, d1 + 3, LifeRules.MorningSlot);
            if (Dyno.Up)
            {
                DynoShop.Book(s, s.ActiveCar, Duty.Ord(s.day, LifeRules.NoonSlot));
                Check(SkipAsk.In(s, 1).Count == 0 && SkipAsk.In(s, 2).Count == 1 && SkipAsk.In(s, 2)[0].kind == SkipAsk.Dyno, "the dyno he booked", SkText(SkipAsk.In(s, 2)));
                SkAt(s, s.day, LifeRules.NoonSlot);
                Check(SkipAsk.In(s, 1, SkipAsk.Dyno).Count == 0, "and going there is not missing it");
                DynoShop.Forget(s);
            }
            s.blChallenge = new RankChallenge { alias = "GHOST", deadlineDay = s.day, openedDay = s.day - 3, youLegs = 1 };
            SkAt(s, s.day, LifeRules.NoonSlot);
            Check(SkipAsk.In(s, 1).Count == 0, "a call-out on its last day: NOON costs nothing yet");
            SkAt(s, s.day, LifeRules.NightSlot);
            l = SkipAsk.In(s, LifeRules.SleepBlocks(s));
            Check(l.Count == 1 && l[0].kind == SkipAsk.CallOut && l[0].cost.Contains("2 races"), "the night that ends it does: two races count as lost", SkText(l));
            s.blChallenge = new RankChallenge();

            // two at once, the words, and the yes that stands while the clock does
            SkAt(s, d1, LifeRules.MorningSlot);
            Check(LifeRules.Book(s, d1, LifeRules.NoonSlot, 0, false), "(a race of his own on the event's day)");
            l = SkipAsk.In(s, 2);
            Check(l.Count == 2 && SkipAsk.Title(l, "SLEEP THROUGH {0}?") == "SLEEP THROUGH 2 THINGS ON THE CALENDAR?" && SkipAsk.Short(l) == "ROOKIE - RACE 1 OF 2 + 1 MORE", "two things: counted in the question, named in the list", SkText(l));
            s.bookings.Clear();
            int asked = 0; System.Action yes = null;
            SkipPrompt.Asked = (list, d, go) => { asked++; yes = () => { SkipAsk.SaidYes(s, d.group, list); go(); }; };
            bool on = SkipPrompt.On; SkipPrompt.On = true;
            try
            {
                int went = 0;
                void Drive() { if (SkipPrompt.Ask(s, 1, SkipPrompt.Driving("THE DRIVE", "GO"), Drive)) return; went++; }
                Drive();
                Check(asked == 1 && went == 0, "the press waits for the answer");
                yes();
                Check(asked == 1 && went == 1, "yes: it goes, and is not asked a second time on the way");
                Drive();
                Check(asked == 1 && went == 2, "nor at the next door of the same trip");
                void Look() { if (SkipPrompt.Ask(s, 1, SkipPrompt.Takes("THE INSPECTION", "INSPECT", "bench"), Look)) return; went++; }
                Look();
                Check(asked == 2 && went == 2, "another errand in the same block is another question");
                SkAt(s, d2, LifeRules.MorningSlot);
                Drive();
                Check(asked == 3 && went == 2, "and when the clock has moved the drive is asked about again");
                SkAt(s, d1 + 3, LifeRules.MorningSlot);
                Drive();
                Check(asked == 3 && went == 3, "nothing booked: it just goes");
            }
            finally { SkipPrompt.Asked = null; SkipPrompt.On = on; }
        }

        /// <summary>
        /// Eight weeks with everything on the calendar, slept, napped and driven through. What the rules then wrote down as
        /// missed must have been in the list beforehand, all of it; and what was in the list (as whole things) must have
        /// come true.
        /// </summary>
        static void TestSkipAskWeeks()
        {
            Line("before anything booked is skipped - eight full weeks held against the rules:");
            if (!CarCatalog.Ready) { Check(false, "the catalog loads"); return; }
            CarMeets.ArrivedDay = 0;
            int steps = 0, questions = 0;
            var unasked = new List<string>(); var untrue = new List<string>();
            for (int run = 0; run < 6; run++)
            {
                var s = EvCareer(EvCivic79, 900000);
                s.racingRep = 100f; s.streetRep = 100f; s.jobFrom = 0; s.dutyFrom = 0;
                foreach (var c in Clubs.All) SkMember(s, c);
                var rng = new System.Random(148 + run);
                var asked = new HashSet<string>();
                int end = s.day + 56;
                while (s.day < end && steps < 20000)
                {
                    foreach (var ev in Events.All) if (rng.Next(6) == 0) Events.SignUp(s, ev, out _, 0, true);
                    // (a drop and a lay-off end what is owed: taken back, so that the calendar stays full)
                    foreach (var c in Clubs.All) SkMember(s, c);
                    s.laidOff = false;
                    if (Dyno.Up && !DynoShop.Booked(s) && rng.Next(4) == 0) DynoShop.Book(s, s.ActiveCar, Duty.NowOrd(s) + 1 + rng.Next(8));
                    int before = Duty.NowOrd(s), log = s.dutyLog.Count;
                    var had = new HashSet<DutyRecord>(s.dutyLog);
                    var pend = SkPending(s);
                    int dyno = DynoShop.Booked(s) ? Duty.Ord(DynoShop.Of(s).day, DynoShop.Of(s).slot) : -1;
                    bool sleep = rng.Next(3) > 0;
                    int blocks = sleep ? LifeRules.SleepBlocks(s) : 1;
                    var list = SkipAsk.In(s, blocks);
                    questions += list.Count > 0 ? 1 : 0;
                    if (sleep) LifeRules.Sleep(s); else LifeRules.SpendActivitySlot(s, LifeRules.ActDrive);
                    steps++;
                    int now = Duty.NowOrd(s);
                    if (now - before != blocks) untrue.Add("the clock moved " + (now - before) + ", not " + blocks);
                    var fact = new HashSet<string>();
                    foreach (var r in s.dutyLog) if (!had.Contains(r) && r.IsMiss) fact.Add((r.kind == Duty.KindShift ? SkipAsk.Shift : r.kind == Duty.KindMeet ? SkipAsk.Meet + ":" + r.club : SkipAsk.ClubRace + ":" + r.club));
                    foreach (var p in pend) if (p.Value < now) fact.Add(p.Key);
                    if (dyno >= 0 && dyno < now) { fact.Add(SkipAsk.Dyno); DynoShop.Tidy(s); }
                    var whole = new HashSet<string>(list.Where(m => !m.partly && m.kind != SkipAsk.Lot && m.kind != SkipAsk.CallOut).Select(m => m.key));
                    foreach (var f in fact) if (!whole.Contains(f)) unasked.Add(LifeRules.DateLabel(before / 6) + " " + LifeRules.SlotNames[before % 6] + ": " + f);
                    foreach (var w in whole) if (!fact.Contains(w)) untrue.Add(LifeRules.DateLabel(before / 6) + " " + LifeRules.SlotNames[before % 6] + ": " + w);
                }
            }
            Check(steps > 800 && questions > 200, "(the weeks were full)", steps + " presses, " + questions + " questions");
            Check(unasked.Count == 0, "nothing was missed that had not been asked about", string.Join(", ", unasked.Take(4)) + " (" + unasked.Count + ")");
            Check(untrue.Count == 0, "and nothing asked about was not missed", string.Join(", ", untrue.Take(4)) + " (" + untrue.Count + ")");
            Duty.lastNotice = null;
        }

        /// <summary>The event races still to run: their key and their block.</summary>
        static Dictionary<string, int> SkPending(LifeState s)
        {
            var d = new Dictionary<string, int>();
            foreach (var e in s.evEntries)
            {
                var ev = Events.ById(e.id);
                if (ev == null || e.closed || e.withdrawn) continue;
                for (int r = 0; r < ev.races.Length; r++)
                    if (Events.PlaceOf(e, r) == Events.Pending && Events.RaceOrd(ev, e.edition, r) >= Duty.NowOrd(s)) d[SkipAsk.Event + ":" + e.Key + ":" + r] = Events.RaceOrd(ev, e.edition, r);
            }
            return d;
        }

        /// <summary>
        /// Every call in the source that moves the clock, and the question in front of it. A new button that sleeps, inspects,
        /// rides or races without asking fails here by name; what may stay silent is listed with its reason.
        /// </summary>
        static void TestSkipAskDoors()
        {
            Line("before anything booked is skipped - no way past the question:");
            string root = Path.Combine(Application.dataPath, "PSXRacing/Scripts");
            var movers = new Regex(@"LifeRules\.Sleep\(S\)|SleepToDawn\(S\)|EventGap\.(Drive|Patch|RestOnce|WaitOut)\(S,|LifeRules\.SpendShift\(|SpendActivitySlot\(S,|Inspection\.Enter\(|Inspection\.BookPro\(|HomeCalls\.TaxiTo\(|HomeCalls\.TaxiToPlace\(|HomeCalls\.SwapAndDriveHome\(|HomeCalls\.LeaveAndCabHome\(|Room\.MoveHouse\(|Viewings\.Arrive\(|DynoShop\.Arrive\(|Workbench\.DoRepairStep\(|Workbench\.DoCheck\(|\bBooked\(err|RaceHandoff\.Solo = true|Events\.Begin\(S|Clubs\.BeginRace\(S|Blacklist\.BeginLeg\(S\)|DragVisit\.Ask\(");
            var guard = new Regex(@"AskTime\(|SkipPrompt\.Ask\(|TimedInspect\(|\bTimed\(|BookIt\(|AskShift\(|BenchAsk\(");
            var silent = new (string file, string line, string why)[]
            {
                ("LifeHomeScreen.cs", "LifeRules.ActMeet", "the night at the meet is over: he was there"),
                ("LifeHomeScreen.cs", "LifeRules.ActErrand", "Booked: the order itself was asked about (BookIt)"),
                ("LifeHomeScreen.cs", "LifeRules.SpendActivitySlot(S, LifeRules.ActDrive);", "Booked, and the unpaid drive's own question"),
                ("NewGameIntro.cs", "RaceHandoff.Solo", "the first drive of a new career: nothing can be booked yet"),
                ("PizzaRun.cs", "RaceHandoff.Solo", "a run of the shift: asked when he clocked on"),
                ("TapePlayback.cs", "RaceHandoff.Solo", "a tape is watched, not driven"),
                ("ArcadeFrontEnd.cs", "", "no career, no clock"),
                ("CityFrontEnd.cs", "", "no career, no clock"),
                ("LifeHomeScreen.cs", "foreach (var c in due) Clubs.BeginRace(S, c);", "at the club's line already, in the wrong car"),
                ("LifeHomeScreen.cs", "RaceHandoff.Solo = true;", "a test drive takes no block of its own (ApplyRaceResult)"),
                ("TownWorld.cs", "PizzaRun.ShiftOn) LifeRules.SpendShift(s)", "END SHIFT: asked when he clocked on"),
                ("TownWorld.cs", "LifeRules.SpendShift(s);", "the first run of a shift: AskShift in front of Take"),
                ("Workbench.cs", "Inspection.Enter(s, car)", "the bench's own clock: BenchAsk in front of the step"),
                ("LifeHomeScreen.GarageRoom.cs", "Inspection.Enter(S, car);", "InspectFrom: TimedInspect on the button that calls it"),
                ("LifeHomeScreen.Spares.cs", "going on\")", "his own bench at home: no time is spent"),
                ("LifeHomeScreen.PartPage.cs", "ENGINE BACK TO STOCK", "his own bench at home: no time is spent"),
                ("LifeHomeScreen.PartPage.cs", "Booked(err, ok);", "PsOrdered: the order was asked about (BookIt)"),
                ("LifeHomeScreen.WorkOrder.cs", "Booked(err == null ? null", "WorkPlace: the same; his own work at home takes no block"),
            };
            var open = new List<string>(); int found = 0;
            foreach (var f in Directory.GetFiles(root, "*.cs", SearchOption.AllDirectories))
            {
                string rel = f.Replace('\\', '/');
                if (rel.Contains("/Dev/") || rel.EndsWith("/LifeRules.cs") || rel.EndsWith("/Inspection.cs")) continue;
                var lines = File.ReadAllLines(f);
                for (int i = 0; i < lines.Length; i++)
                {
                    string t = lines[i].Trim();
                    if (t.StartsWith("//") || t.StartsWith("///") || !movers.IsMatch(t) || Regex.IsMatch(t, @"^(public|static|void|string|internal|private)\b")) continue;
                    found++;
                    if (silent.Any(x => rel.EndsWith("/" + x.file) && lines[i].Contains(x.line))) continue;
                    bool ok = guard.IsMatch(lines[i]);
                    // back to the head of the function it stands in
                    for (int k = i - 1; !ok && k >= 0 && k > i - 60; k--)
                    {
                        ok = guard.IsMatch(lines[k]);
                        if (Regex.IsMatch(lines[k], @"^        (public |internal |private |static )*[\w<>\[\]\.]+ \w+\(.*\)\s*$")) break;
                    }
                    if (!ok) open.Add(Path.GetFileName(f) + ":" + (i + 1) + " " + t.Substring(0, Mathf.Min(60, t.Length)));
                }
            }
            Check(found > 30, "(the source was read)", found + " places that move the clock");
            Check(open.Count == 0, "each has the question in front of it", string.Join(" | ", open.Take(6)) + " (" + open.Count + ")");
        }
    }
}
