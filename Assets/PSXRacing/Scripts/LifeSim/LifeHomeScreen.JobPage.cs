using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.LifeSim
{
    /// <summary>
    /// THE JOB on one screen (MENUS-1222; owner 12-22, slide 16: "Job menu doesn't need six pages"): the job, its hours
    /// and where the player stands on the first card, the shift that is on now with the way to it (or the next one), what
    /// it pays, what is banked, the misses and the work rep on four tiles, the week as seven boxes, and three doors -
    /// the health plan, the rules, the clubs - for what is not needed every day.
    /// </summary>
    public partial class LifeHomeScreen
    {
        /// <summary>What THE JOB page shows: "" the page, "rules", "health".</summary>
        string jobView = "";
        /// <summary>What BILLS shows: "" the page, or a group ("rent", "ins", "loans", "plans", "health", "bank").</summary>
        string billsView = "";

        /// <summary>A page that is not up forgets its open card.</summary>
        void CardViewsForget()
        {
            stripOut = stripCar = stripNamed = false;
            if (tab != "jobs") jobView = "";
            if (tab != "bills") billsView = "";
            if (tab != "service") serviceView = "";
            if (tab != "paint") { paintView = ""; paintAsked = false; bodyList = null; }
            if (tab != "junkyard") yardView = "";
            if (tab != "repairs" && tab != "claim") repairsFrom = "";
            if (tab != "market" && tab != "buy" && tab != "viewing") marketFrom = "";
        }

        /// <summary>The classifieds opened by a car's own SELL / LIST AD: BACK returns to that car, not to the phone.</summary>
        string marketFrom = "";

        /// <summary>REPAIRS (the known faults, LifeHomeScreen.Parts.cs) opened at a shop's counter: BACK returns to it.</summary>
        string repairsFrom = "";

        void OpenRepairs(OwnedCar car, string from)
        {
            garageCarId = car.id;
            repairsFrom = from;
            tab = "repairs";
            Rebuild();
        }

        /// <summary>B / Escape / BACK from a card's own view goes to the page it was opened on.</summary>
        bool CardViewsBack()
        {
            if (tab == "jobs" && jobView != "") { focusAfterRebuild = "JOB_" + jobView; jobView = ""; armKey = null; Rebuild(); return true; }
            if (tab == "bills" && billsView != "") { focusAfterRebuild = "BILL_" + billsView; billsView = ""; armKey = null; Rebuild(); return true; }
            if (tab == "service" && serviceView != "") { serviceView = ""; Rebuild(); return true; }
            if (tab == "paint" && paintView != "") { paintView = ""; paintAsked = false; focusAfterRebuild = "BODY_WORK"; Rebuild(); return true; }
            if (tab == "junkyard" && yardView != "") { yardView = ""; Rebuild(); return true; }
            // a club's page to the list of clubs (one opened from the phone goes back to the phone)
            if (tab == "club" && clubView != "" && !(HomeMenu.On && phoneDoor == "club")) { focusAfterRebuild = "CLUB_" + clubView; clubView = ""; confirmLeaveClub = false; Rebuild(); return true; }
            return false;
        }

        /// <summary>The next shift still to be worked: its day and block; false when there is none in a week.</summary>
        bool NextShift(out int day, out int slot)
        {
            for (day = S.day; day < S.day + 8; day++)
            {
                slot = WorkSchedule.StartOn(S, day);
                if (slot < 0 || WorkSchedule.IsOff(S, day)) continue;
                if (day == S.day && (S.workedToday || S.slotIndex >= slot + WorkSchedule.SpanFrom(slot))) continue;
                if (Duty.Ord(day, slot) < S.jobFrom) continue;
                return true;
            }
            slot = -1;
            return false;
        }

        /// <summary>A shift is on, and he can be at Tony's counter without the way there.</summary>
        bool ShiftAtCounter => PhoneLine.On && TrackCatalog.TownSceneIndex > 0 && WorkSchedule.Employed(S) && WorkSchedule.CanClockOn(S) && S.cars.Exists(c => CarStays(c) == null);

        /// <summary>The shift that is on, as a now card: which car stands at the curb, and he is at the computer. (Owner, 12-30: "When working
        /// shift, should start at the restaurant, not drive to it": no DRIVE THERE beside it.) Without a counter to start at: the drive.</summary>
        NowThing ShiftNow()
        {
            bool atCounter = PhoneLine.On && TrackCatalog.TownSceneIndex > 0;
            string until = WorkSchedule.HoursLine(Mathf.Max(0, WorkSchedule.StartAt(S, S.day, S.slotIndex)));
            until = until.Substring(until.LastIndexOf(" - ", System.StringComparison.Ordinal) + 3);
            return new NowThing
            {
                key = "work",
                tag = "YOUR SHIFT IS ON NOW",
                title = S.playerJob + "  ·  TONY'S",
                line = "UNTIL " + until + (atCounter && Town.ShopScreen.On ? "  ·  ORDERS AT THE COMPUTER" : "  ·  CLOCK ON AT THE COUNTER"),
                refusal = c => CarStays(c), fits = "READY",
                goLabel = "GO TO WORK", goUnder = Town.ShopScreen.On ? "YOU START AT THE COMPUTER" : "YOU START AT THE COUNTER", go = atCounter ? StartWork : (System.Action)null,
                driveLabel = "GO TO WORK", driveUnder = "THE ARROW POINTS TO TONY'S", drive = atCounter ? (System.Action)null : StartTown,
            };
        }

        static string InDays(int n) => n <= 0 ? "TODAY" : n == 1 ? "TOMORROW" : "IN " + n + " DAYS";

        void BuildJobs()
        {
            if (jobView == "rules") { BuildJobRules(); return; }
            if (jobView == "health") { BuildHealthPlan(); return; }
            float y = CdTop, w = ColW, x = ColL;
            float spare = Mathf.Max(0f, CdTop - CdFloor - 414f);   // what a taller column has over the phone's
            if (!WorkSchedule.Employed(S))
            {
                CdPanel("NoJob", x, y, w, 112f);
                CdIcon(null, "pizza", x + 16f, y - 16f, 80f, StNoneBg, Color.white);
                EvLine("NO JOB", 32, x + 116f, y - 16f, w - 140f, 40f, Color.white);
                EvLine("Not on anybody's roster.", 22, x + 116f, y - 58f, w - 140f, 30f, EvSilver, TextAnchor.MiddleLeft, false);
                y -= 122f;
                JobDoors(x, y, w, 58f);
                return;
            }

            // ---- the job, and the shift: on now (the way to it), or the next one ----
            var shifts = WorkSchedule.ShiftsFor(S.playerJob);
            string hours = shifts.Length > 0 ? WorkSchedule.HoursLine(shifts[0].slot) : "";
            string status = WorkSchedule.StatusWord(S);
            int misses = WorkSchedule.MissesInWindow(S, S.day);
            Color stBg = S.laidOff ? (S.callBackOffered ? StSoonBg : StBadBg) : misses > 0 ? StSoonBg : StGoodBg;
            bool onNow = WorkSchedule.CanClockOn(S);
            bool anyCar = S.cars.Exists(c => CarStays(c) == null);
            if (onNow && anyCar)
            {
                NowCard(ShiftNow(), x, ref y, w);
            }
            else
            {
                float h = NowCardH(w), rw = w < 820f ? w * 0.42f : w * 0.36f, lw = w - rw - CdGap;
                CdPanel("Job", x, y, lw, h);
                float d = Mathf.Min(h - 32f, 80f);
                CdIcon(null, "pizza", x + 16f, y - (h - d) * 0.5f, d, MenuKit.Accent, EvInk);
                float tx = x + d + 32f, tw = lw - d - 46f, ty = y - (h - 92f) * 0.5f;
                float pw = CdPill(null, status, x + lw - 14f, ty, stBg, 28f);
                CdName("YOUR JOB", tx, ty, tw - pw - 10f);
                EvLine(S.playerJob + "  ·  TONY'S", 28, tx, ty - 28f, tw, 36f, Color.white);
                EvLine(WorkSchedule.DaysLine(S.playerJob) + "  ·  " + hours, 22, tx, ty - 64f, tw, 28f, EvSilver, TextAnchor.MiddleLeft, false);
                float rx = x + lw + CdGap;
                string medical = CrashFates.WorkRefusal(S);
                if (S.laidOff && S.callBackOffered)
                    CdAction("Btn_JOB_BACK", "TAKE THE SHIFTS BACK", "TONY'S CALLED: THERE IS AN OPENING", rx, y, rw, h, MenuKit.Accent, () =>
                    {
                        string line = WorkSchedule.AcceptCallBack(S);
                        LifeSimManager.Save(); Rebuild();
                        if (line != null) Toast(line);
                    }, null, 28);
                else if (S.laidOff)
                    JobState(rx, y, rw, h, "LAID OFF", "TONY'S CALLS WHEN THERE IS AN OPENING", "SINCE " + LifeRules.LogDate(S.layoffDay), StBadBg);
                else if (medical != null)
                    JobState(rx, y, rw, h, "MEDICAL LEAVE", medical, "NO MISS COUNTED", StWaitBg);
                else if (onNow)
                    CdAction("Btn_JOB_WALK", "WALK TO WORK", "NO CAR CAN GO: WORK THE SHIFT ON FOOT", rx, y, rw, h, MenuKit.Accent, DoWork, null, 30);
                else if (NextShift(out int nd, out int ns))
                    JobState(rx, y, rw, h,
                        (nd == S.day ? "TODAY" : LifeRules.WeekDayNames[LifeRules.WeekCol(nd)] + " " + LifeRules.LogDate(nd)) + "  ·  " + WorkSchedule.HoursLine(ns),
                        nd == S.day ? "GO TO WORK OPENS HERE WHEN IT STARTS" : S.workedToday ? "TODAY'S SHIFT IS WORKED" : "NOTHING TO WORK TODAY",
                        "NEXT SHIFT  ·  " + InDays(nd - S.day), nd == S.day ? StSoonBg : StWaitBg);
                else JobState(rx, y, rw, h, "NO SHIFT AHEAD", "", "NEXT SHIFT", StNoneBg);
                y -= h + CdGap;
            }

            // ---- four numbers ----
            const float G = 10f;
            float th = 88f + spare * 0.28f, cw = (w - 3f * G) / 4f;
            int due = Mathf.RoundToInt(S.basePay * S.payMultiplier);
            JobTile(0, x, y, cw, th, "cash", "A NIGHT PAYS", MenuKit.Money(due), "ON AVERAGE, MOSTLY TIPS", Color.white);
            JobTile(1, x, y, cw, th, "calendar", "PAY WAITING", MenuKit.Money(S.pendingSalary),
                "PAID FRIDAY, LESS " + Mathf.RoundToInt(LifeRules.PaycheckTaxRate * 100f) + "% TAX", S.pendingSalary > 0 ? MenuKit.Good : Color.white);
            JobTile(2, x, y, cw, th, "warning", "MISSED SHIFTS", misses + " OF " + WorkSchedule.LayoffMisses,
                "IN " + WorkSchedule.LayoffWindowDays + " DAYS;  " + WorkSchedule.LayoffMisses + " = LAID OFF", misses > 0 ? MenuKit.Bad : MenuKit.Good);
            int rep = Mathf.RoundToInt(S.workRep);
            JobTile(3, x, y, cw, th, "star", "WORK REP", rep + " OF 100", null, rep >= 50 ? MenuKit.Good : rep >= 10 ? MenuKit.Accent : MenuKit.Bad, S.workRep / 100f);   // (a new hire has 25: no alarm)
            y -= th + CdGap;

            // ---- the week ----
            CdName("THIS WEEK", x, y, 200f);
            bool open = LifeRules.ShopOpen(S);
            CdPill(null, open ? "TONY'S IS OPEN NOW" : "TONY'S IS CLOSED NOW", x + w, y + 1f, open ? StGoodBg : StNoneBg, 26f);
            y -= 32f;
            float fh = 54f + spare * 0.08f, bh = y - (CdFloor + fh + CdGap);
            const float Bg = 8f;
            float bw = (w - 6f * Bg) / 7f;
            int start = LifeRules.WeekStart(S.day);
            for (int i = 0; i < 7; i++)
            {
                int d = start + i;
                float bx = x + i * (bw + Bg);
                bool today = d == S.day;
                int st = d >= 1 ? WorkSchedule.StartOn(S, d) : -1;
                string word = "OFF";
                Color bg = CdPanelBg, ink = MenuKit.Dim;
                if (st >= 0)
                {
                    word = ShiftStatus(d, st).Item1;
                    if (word.StartsWith("NOW")) word = "NOW";
                    if (word.StartsWith("BEFORE")) word = "OFF";
                    // a day gone by with nothing written down is over, not due
                    if (word == "DUE" && Duty.Ord(d, st + WorkSchedule.SpanFrom(st)) <= Duty.NowOrd(S)) word = "OFF";
                    if (word != "OFF")
                    {
                        ink = word == "NOW" ? EvInk : Color.white;
                        bg = word == "WORKED" || word == "WORKING" ? StGoodBg : word == "MISSED" ? StBadBg : word == "NOW" ? StSoonBg
                           : word == "DUE" ? StWaitBg : StNoneBg;
                    }
                }
                if (today) CdFrame("Day_" + i, bx, y, bw, bh, MenuKit.Accent, bg);
                else CdPanel("Day_" + i, bx, y, bw, bh, bg);
                float by = y - Mathf.Max(4f, (bh - 84f) * 0.5f);
                EvLine((d >= 1 ? LifeRules.WeekDayNames[i] + " " + LifeRules.DayOfMonth(d) : LifeRules.WeekDayNames[i]) + (today && bw > 150f ? "  TODAY" : ""),
                    20, bx + 8f, by, bw - 16f, 26f, today && word == "OFF" ? MenuKit.Accent : ink, TextAnchor.MiddleCenter);
                EvLine(word, 28, bx + 6f, by - 26f, bw - 12f, 34f, ink, TextAnchor.MiddleCenter);
                if (word != "OFF") EvLine(WorkSchedule.HoursLine(st), 20, bx + 6f, by - 58f, bw - 12f, 24f, ink, TextAnchor.MiddleCenter, false);
            }
            JobDoors(x, CdFloor + fh, w, fh);
        }

        /// <summary>The right of the job card when there is nothing to press: a tag, a line in large letters, a small one.</summary>
        void JobState(float x, float y, float w, float h, string big, string small, string tag, Color bg)
        {
            CdPanel("JobState", x, y, w, h);
            float cy = y - (h - 92f) * 0.5f;
            CdPill(null, tag, x + 14f + Mathf.Min(CdPillW(tag), w - 28f), cy, bg, 28f, w - 28f);
            EvLine(big, 28, x + 14f, cy - 30f, w - 28f, 36f, Color.white);
            EvLine(small, 20, x + 14f, cy - 66f, w - 28f, 24f, EvSilver, TextAnchor.MiddleLeft, false, null, 0.86f);
        }

        void JobTile(int i, float x, float y, float w, float h, string icon, string name, string value, string under, Color ink, float bar = -1f)
        {
            float tx = x + i * (w + 10f);
            CdPanel("JobTile_" + i, tx, y, w, h);
            float cy = y - (h - 80f) * 0.5f;
            CdGlyph(null, icon, tx + 12f, cy, 24f, MenuKit.Accent);
            EvLine(name, 20, tx + 42f, cy, w - 54f, 24f, EvSilver);
            EvLine(value, 30, tx + 12f, cy - 24f, w - 24f, 34f, ink);
            if (bar >= 0f) CdBar(null, tx + 12f, cy - 64f, w - 24f, 10f, bar, ink);
            else EvLine(under, 20, tx + 12f, cy - 56f, w - 24f, 24f, MenuKit.Dim, TextAnchor.MiddleLeft, false, null, 0.86f);
        }

        /// <summary>The page's three doors.</summary>
        void JobDoors(float x, float y, float w, float h)
        {
            float cw = (w - 20f) / 3f;
            var plan = Insurance.PlanOf(S);
            bool health = Insurance.HealthOn && WorkSchedule.Employed(S);
            int n = Clubs.Mine(S).Count, k = 0;
            void Door(string name, string icon, string caption, string pill, Color pillBg, System.Action go)
            {
                float bx = x + k++ * (cw + 10f);
                var b = CdButton(name, bx, y, cw, h, CdPressBg, () => go());
                float l = -cw * 0.5f;
                CdGlyph(b.transform, icon, l + 12f, -(h - 28f) * 0.5f, 28f, MenuKit.Accent);
                float pw = pill != null ? CdPill(b.transform, pill, l + cw - 34f, -(h - 26f) * 0.5f, pillBg, 26f) + 6f : 0f;
                EvLine(caption, 22, l + 50f, 0f, cw - 50f - 34f - pw, h, Color.white, TextAnchor.MiddleLeft, true, b.transform);
                CdChevron(b.transform, l + cw - 10f, 0f, h);
            }
            if (health)
                Door("Btn_JOB_health", "health", "HEALTH PLAN", !S.healthAsked ? "PICK ONE" : plan != null ? plan.name : "NONE",
                    !S.healthAsked ? StSoonBg : plan != null ? StGoodBg : StBadBg, () => { jobView = "health"; Rebuild(); });
            if (WorkSchedule.Employed(S))
                Door("Btn_JOB_rules", "rules", "HOW THE JOB WORKS", null, StNoneBg, () => { jobView = "rules"; Rebuild(); });
            Door("Btn_JOB_clubs", "people", n > 0 ? "YOUR CLUBS" : "CAR CLUBS", n > 0 ? n.ToString() : null, StWaitBg,
                () => { tab = "club"; clubView = ""; Rebuild(); });
        }

        void BuildJobRules()
        {
            float y = CdTop, x = ColL, w = ColW;
            CdHead("rules", "HOW THE JOB WORKS", "TONY'S  ·  " + WorkSchedule.RosterShort(S.playerJob), null, null, StNoneBg, ref y);
            var rows = new (string icon, string head, string text)[]
            {
                ("clock", "THE SHIFTS ARE FIXED", "Clock on at Tony's counter during a shift, and only then. Come late and you work what is left of it."),
                ("cash", "YOU LIVE ON TIPS", "Each delivery pays at the door: hotter, sooner and tidier pays more. The week's pay lands on Friday, less tax."),
                ("warning", "MISS " + WorkSchedule.LayoffMisses + " AND YOU ARE LAID OFF", "The first miss inside " + WorkSchedule.LayoffWindowDays +
                    " days is a warning. The next one means no shifts and no pay."),
                ("house", "TONY'S CALLS YOU BACK", "When there is an opening, " + WorkSchedule.CallBackMinDays + " to " + WorkSchedule.CallBackMaxDays +
                    " days later, this page has the button to take your shifts back, with the misses wiped."),
            };
            float h = Mathf.Min((y - CdFloor - 3f * CdGap) / 4f, 104f);
            foreach (var r in rows)
            {
                CdPanel("Rule", x, y, w, h);
                CdIcon(null, r.icon, x + 14f, y - (h - 48f) * 0.5f, 48f, new Color(0.20f, 0.20f, 0.21f, 1f), MenuKit.Accent);
                float cy = y - (h - 56f) * 0.5f;
                EvLine(r.head, 24, x + 78f, cy, w - 96f, 30f, Color.white);
                EvLine(r.text, 20, x + 78f, cy - 30f, w - 96f, 26f, EvSilver, TextAnchor.MiddleLeft, false, null, 0.92f);
                y -= h + CdGap;
            }
        }

        /// <summary>A card view's own head: its icon, its name, a line under it, an amount and a pill on the right.</summary>
        void CdHead(string icon, string name, string line, string amount, string pill, Color pillBg, ref float y)
        {
            const float H = 72f;
            CdPanel("Head", ColL, y, ColW, H);
            CdIcon(null, icon, ColL + 14f, y - 10f, 52f, MenuKit.Accent, EvInk);
            float right = ColR - 16f, rw = 0f;
            if (pill != null) rw = CdPill(null, pill, right, y - 22f, pillBg) + 14f;
            if (amount != null)
            {
                float aw = Mathf.Ceil(EvTextW(amount, 34, true) * EvSq) + 8f;
                EvLine(amount, 34, right - rw - aw, y - 14f, aw, 44f, Color.white, TextAnchor.MiddleRight);
                rw += aw + 14f;
            }
            float tw = right - rw - (ColL + 82f);
            EvLine(name, 28, ColL + 82f, y - 6f, tw, 36f, MenuKit.Accent);
            EvLine(line, 20, ColL + 82f, y - 41f, tw, 24f, EvSilver, TextAnchor.MiddleLeft, false, null, 0.90f);
            y -= H + CdGap;
        }

        // =================== the health plan (from THE JOB and from BILLS) ===================

        void BuildHealthPlan()
        {
            float y = CdTop, x = ColL, w = ColW;
            var plan = Insurance.PlanOf(S);
            bool ask = !S.healthAsked;
            CdHead("health", "HEALTH PLAN", ask ? "TONY'S OFFERS THREE PLANS WITH THE JOB: PICK ONE" : "PICKED WHEN TONY'S HIRED YOU  ·  A CLAIM IT PAYS RAISES ITS PREMIUM FOR THREE YEARS",
                plan != null ? MenuKit.Money(Insurance.PaycheckPremium(S)) + " A PAYCHECK" : null,
                ask ? "PICK ONE" : plan != null ? plan.name : "NONE", ask ? StSoonBg : plan != null ? StGoodBg : StBadBg, ref y);
            var keys = new[] { "", "basic", "standard", "premium" };
            const float G = 10f;
            float cw = (w - 3f * G) / 4f, h = Mathf.Min(y - CdFloor, 330f);
            for (int i = 0; i < keys.Length; i++)
            {
                string key = keys[i];
                var p = Insurance.PlanByKey(key);
                bool mine = !ask && (plan != null ? plan.key == key : key == "");
                float cx = x + i * (cw + G);
                if (mine) CdFrame("Plan_" + i, cx, y, cw, h, MenuKit.Good, CdPanelBg);
                else CdPanel("Plan_" + i, cx, y, cw, h);
                float px = cx + 16f, pw = cw - 32f, cy = y - 12f;
                EvLine(p != null ? p.name : "NO PLAN", 26, px, cy, mine ? pw - CdPillW("YOURS") - 8f : pw, 32f, mine ? MenuKit.Good : Color.white);
                cy -= 34f;
                EvLine(MenuKit.Money(Insurance.PaycheckPremium(S, p)), 38, px, cy, pw, 46f, MenuKit.Accent);
                cy -= 46f;
                EvLine("OUT OF EACH PAYCHECK", 20, px, cy, pw, 24f, MenuKit.Dim, TextAnchor.MiddleLeft, false, null, 0.86f);
                cy -= 32f;
                void Fact(string a, string b)
                {
                    EvLine(a, 20, px, cy, pw * 0.60f, 26f, EvSilver, TextAnchor.MiddleLeft, false, null, 0.86f);
                    EvLine(b, 22, px + pw * 0.60f, cy, pw * 0.40f, 26f, Color.white, TextAnchor.MiddleRight);
                    cy -= 28f;
                }
                if (p == null) Fact("A HOSPITAL BILL", "ALL YOURS");
                else
                {
                    Fact("YOU PAY FIRST", MenuKit.Money(p.deductible));
                    Fact("THEN YOUR SHARE", Mathf.RoundToInt(p.copay * 100f) + "%");
                    Fact("NEVER MORE THAN", MenuKit.Money(p.cap));
                }
                if (ask)
                {
                    const float Bh = 50f;
                    var b = CdButton("Btn_PLAN_" + i, cx + 10f, y - h + Bh + 10f, cw - 20f, Bh, MenuKit.Accent, () =>
                    {
                        Insurance.ChoosePlan(S, key);
                        LifeSimManager.Save(); Rebuild();
                        Toast(p != null ? "SIGNED UP: " + p.name + " PLAN" : "NO HEALTH PLAN");
                    });
                    EvLine("TAKE IT", 24, -(cw - 20f) * 0.5f + 8f, 0f, cw - 36f, Bh, EvInk, TextAnchor.MiddleCenter, true, b.transform);
                }
                else if (mine) CdPill(null, "YOURS", cx + cw - 14f, y - 14f, StGoodBg);
            }
        }
    }
}
