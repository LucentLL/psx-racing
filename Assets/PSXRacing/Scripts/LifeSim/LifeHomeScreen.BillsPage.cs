using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.LifeSim
{
    /// <summary>
    /// BILLS on one screen (MENUS-1222; owner 12-22, slide 17: "Bills tab doesn't need to be seven pages. Could have
    /// importance status displayed like Bank Account, Mortgage/Rent, etc with more details when selected. Player should
    /// get overall details of what they need to know and pay monthly from the first level"): what he has, what the 1st
    /// takes and whether it is covered, how the last 1st went; then one card a group with its amount, its day and a
    /// status that reads by colour and by word, the pressing ones first. A card opens the group: every car's cover and
    /// deductible on one screen, the houses, the loans.
    /// </summary>
    public partial class LifeHomeScreen
    {
        struct BillGroup
        {
            public string view, icon, name, amount, per, line, pill;
            public Color pillBg;
            /// <summary>Its place: the smallest first.</summary>
            public float order;
        }

        /// <summary>How the last 1st went, from the diary: +1 paid, -1 missed, 0 none yet; its amount and day in words.</summary>
        int LastBills(out string amount, out string when)
        {
            amount = when = "";
            for (int i = S.calendarLog.Count - 1; i >= 0; i--)
            {
                string l = S.calendarLog[i] ?? "";
                int paid = l.IndexOf(": bills paid"), missed = l.IndexOf(": MISSED BILLS");
                if (paid < 0 && missed < 0) continue;
                when = l.Substring(0, Mathf.Max(paid, missed));
                int d = l.IndexOf('$');
                if (d >= 0)
                {
                    int e = d + 1;
                    while (e < l.Length && (char.IsDigit(l[e]) || l[e] == ',')) e++;
                    amount = l.Substring(d, e - d);
                }
                return missed >= 0 ? -1 : 1;
            }
            return 0;
        }

        List<BillGroup> BillGroups(int days, int last)
        {
            var list = new List<BillGroup>();
            bool fresh = last > 0 && days > 21;   // the 1st is just behind: this month is paid
            string due = fresh ? "PAID, NEXT IN " + days + " DAYS" : DueWords(days);
            Color dueBg = fresh ? StGoodBg : days <= 5 ? StSoonBg : StWaitBg;
            void Monthly(string view, string icon, string name, int amount, string line, string none)
            {
                bool owed = amount > 0;
                list.Add(new BillGroup
                {
                    view = view, icon = icon, name = name, amount = MenuKit.Money(amount), per = "A MONTH", line = owed ? line : none,
                    pill = owed ? due : "NOTHING DUE", pillBg = owed ? dueBg : StNoneBg, order = owed ? 1000f - Mathf.Min(amount, 9000f) * 0.1f : 3000f,
                });
            }
            string house = LifeRules.HousingLabel(S.housingType);
            int dash = house.IndexOf('—');
            Monthly("rent", "house", "RENT", LifeRules.MonthlyHousing(S), (dash > 0 ? house.Substring(0, dash).Trim() : house) + ", ROOM FOR " + Room.GarageSlots(S) + " CARS", "NO RENT");

            int full = 0, n = S.cars.Count;
            if (Insurance.On) foreach (var c in S.cars) if (c != null && Insurance.CoverOf(S, c) == Insurance.Full) full++;
            Monthly("ins", "shield", "CAR INSURANCE", LifeRules.MonthlyInsurance(S),
                n + (n == 1 ? " CAR" : " CARS") + (Insurance.On ? ":  " + full + " FULL, " + (n - full) + " LIABILITY" : ""), "NO CAR, NO POLICY");

            int carMonth = 0, carN = 0, carLeft = 0, planMonth = 0, planN = 0;
            if (S.carLoans != null) foreach (var l in S.carLoans) if (l != null && l.monthsRemaining > 0) { carMonth += l.monthlyPayment; carN++; carLeft += l.monthlyPayment * l.monthsRemaining; }
            if (S.bankLoans != null) foreach (var l in S.bankLoans) if (l != null && l.monthsRemaining > 0) { planMonth += l.monthlyPayment; planN++; }
            Monthly("loans", "car", "CAR LOANS", carMonth, carN + (carN == 1 ? " LOAN, " : " LOANS, ") + MenuKit.Money(carLeft) + " LEFT", "EVERY CAR IS PAID FOR");
            Monthly("plans", "loan", "PAYMENT PLANS", planMonth, planN + (planN == 1 ? " PLAN, " : " PLANS, ") + MenuKit.Money(Insurance.DebtLeft(S)) + " LEFT", "NO HOSPITAL BILLS OPEN");

            if (Insurance.HealthOn && WorkSchedule.Employed(S))
            {
                var p = Insurance.PlanOf(S);
                list.Add(new BillGroup
                {
                    view = "health", icon = "health", name = "HEALTH PLAN", amount = MenuKit.Money(Insurance.PaycheckPremium(S)), per = "A PAYCHECK",
                    line = p != null ? p.name + " PLAN, OUT OF YOUR PAY" : "YOU PAY EVERY HOSPITAL BILL",
                    pill = !S.healthAsked ? "PICK ONE" : p != null ? "PAID BY PAYCHECK" : "NO PLAN",
                    pillBg = !S.healthAsked ? StSoonBg : p != null ? StGoodBg : StNoneBg, order = !S.healthAsked ? 0f : p != null ? 2000f : 2900f,
                });
            }
            string tier = CarMarket.CreditTier(S.creditScore).name;
            list.Add(new BillGroup
            {
                view = "bank", icon = "bank", name = "BANK AND CREDIT", amount = S.creditScore.ToString(), per = "CREDIT SCORE",
                line = S.missedPayments == 0 ? "NEVER MISSED A PAYMENT" : S.missedPayments + (S.missedPayments == 1 ? " MISSED PAYMENT" : " MISSED PAYMENTS"),
                pill = last < 0 ? "LAST BILL MISSED" : tier, pillBg = last < 0 || S.creditScore < 550 ? StBadBg : S.creditScore < 660 ? StSoonBg : StGoodBg,
                order = last < 0 ? 1f : 2500f,
            });
            // The pressing ones first; the same rank keeps the order it was listed in.
            var sorted = new List<BillGroup>();
            foreach (var g in list)
            {
                int at = sorted.Count;
                while (at > 0 && sorted[at - 1].order > g.order) at--;
                sorted.Insert(at, g);
            }
            return sorted;
        }

        static string DueWords(int days) => days == 1 ? "DUE TOMORROW" : "DUE IN " + days + " DAYS";
        int DaysToFirst => LifeRules.DaysInMonth(S.day) - LifeRules.DayOfMonth(S.day) + 1;

        void BuildBills()
        {
            if (Insurance.On) Insurance.Sync(S);
            switch (billsView)
            {
                case "rent": BuildBillRent(); return;
                case "ins": if (Insurance.On) { BuildBillInsurance(); return; } break;
                case "loans": BuildBillLoans(true); return;
                case "plans": BuildBillLoans(false); return;
                case "health": BuildHealthPlan(); return;
                case "bank": BuildBillBank(); return;
            }
            float y = CdTop, x = ColL, w = ColW, room = CdTop - CdFloor;
            int days = DaysToFirst;
            int due = LifeRules.MonthlyTotalDue(S);
            int last = LastBills(out string lastAmount, out string lastWhen);

            // ---- the month at a glance ----
            float h = Mathf.Clamp(room * 0.27f, 112f, 140f);
            const float G = 10f;
            float a = w * 0.27f, c = w * 0.23f, b = w - a - c - 2f * G;
            float cy = y - (h - 96f) * 0.5f;
            CdPanel("Have", x, y, a, h);
            CdName("YOU HAVE", x + 16f, cy, a - 32f);
            EvLine(MenuKit.Money(S.money), 40, x + 16f, cy - 24f, a - 32f, 46f, S.money < 0 ? MenuKit.Bad : Color.white);
            int net = Mathf.RoundToInt(S.pendingSalary * (1f - LifeRules.PaycheckTaxRate));
            net -= Insurance.TakeFromPaycheck(S, net);
            EvLine(net > 0 ? "+ " + MenuKit.Money(net) + " PAY ON FRIDAY" : "NO PAY WAITING", 20, x + 16f, cy - 72f, a - 32f, 24f,
                net > 0 ? MenuKit.Good : MenuKit.Dim, TextAnchor.MiddleLeft, false);

            bool can = S.money >= due;
            float bx = x + a + G;
            CdFrame("Due", bx, y, b, h, can ? MenuKit.Accent : StBadBg, CdAmberBg);
            CdName("DUE ON " + LifeRules.LogDate(S.day + days), bx + 18f, cy, b * 0.5f);
            CdPill(null, days == 1 ? "TOMORROW" : "IN " + days + " DAYS", bx + b - 16f, cy, days <= 5 ? StSoonBg : StWaitBg);
            string total = MenuKit.Money(due);
            float totalW = Mathf.Ceil(EvTextW(total, 48, true) * EvSq) + 8f;
            EvLine(total, 48, bx + 18f, cy - 26f, totalW, 50f, Color.white);
            CdPill(null, due == 0 ? "NOTHING DUE" : can ? "COVERED: " + MenuKit.Money(S.money - due) + " LEFT" : "SHORT BY " + MenuKit.Money(due - S.money),
                bx + b - 16f, cy - 36f, can ? StGoodBg : StBadBg, 32f, b - totalW - 50f);
            EvLine("TAKEN FROM YOUR MONEY ON THE DAY, ALL AT ONCE", 20, bx + 18f, cy - 74f, b - 36f, 24f, EvSilver, TextAnchor.MiddleLeft, false, null, 0.86f);

            float lx = bx + b + G;
            CdPanel("Last", lx, y, c, h);
            float lastPill = CdPill(null, last > 0 ? "PAID" : last < 0 ? "MISSED" : "NONE YET", lx + c - 14f, cy, last > 0 ? StGoodBg : last < 0 ? StBadBg : StNoneBg, 28f, c * 0.5f);
            CdName("LAST BILL", lx + 16f, cy, c - lastPill - 38f);
            EvLine(last == 0 ? "-" : lastAmount, 34, lx + 16f, cy - 30f, c - 32f, 42f, Color.white);
            EvLine(last == 0 ? "THE FIRST ONE IS AHEAD" : last > 0 ? "ON " + lastWhen + ", IN FULL" : "ON " + lastWhen + ": CREDIT -40", 20, lx + 16f, cy - 72f, c - 32f, 24f,
                last < 0 ? MenuKit.Bad : MenuKit.Dim, TextAnchor.MiddleLeft, false);
            y -= h + G;

            // ---- the groups, the pressing ones first ----
            var groups = BillGroups(days, last);
            const int Cols = 3;
            int rows = Mathf.CeilToInt(groups.Count / (float)Cols);
            float cw = (w - (Cols - 1) * G) / Cols, ch = Mathf.Min((y - CdFloor - (rows - 1) * G) / rows, 210f);
            for (int i = 0; i < groups.Count; i++)
                BillCard(groups[i], x + (i % Cols) * (cw + G), y - (i / Cols) * (ch + G), cw, ch);
        }

        void BillCard(BillGroup g, float x, float y, float w, float h)
        {
            string view = g.view;
            var b = CdButton("Btn_BILL_" + view, x, y, w, h, CdPressBg, () => { billsView = view; armKey = null; Rebuild(); });
            const float Pad = 16f;
            float l = -w * 0.5f, cy = -(h - 124f) * 0.4f;
            CdIcon(b.transform, g.icon, l + Pad, cy, 44f, new Color(0.11f, 0.11f, 0.115f, 1f), MenuKit.Accent);
            EvLine(g.name, 24, l + Pad + 56f, cy - 6f, w - 2f * Pad - 56f - 24f, 32f, Color.white, TextAnchor.MiddleLeft, true, b.transform);
            CdChevron(b.transform, l + w - 14f, cy - 6f, 32f);
            cy -= 48f;
            float aw = Mathf.Ceil(EvTextW(g.amount, 36, true) * EvSq) + 8f;
            EvLine(g.amount, 36, l + Pad, cy, aw, 42f, Color.white, TextAnchor.MiddleLeft, true, b.transform);
            float pw = CdPill(b.transform, g.pill, l + w - Pad, cy - 7f, g.pillBg, 28f, w - 2f * Pad - aw - 8f);
            float room = w - 2f * Pad - aw - pw - 14f;
            if (room > 60f) EvLine(g.per, 20, l + Pad + aw + 2f, cy - 6f, room, 32f, MenuKit.Dim, TextAnchor.MiddleLeft, false, b.transform);
            cy -= 44f;
            EvLine(g.line, 20, l + Pad, cy, w - 2f * Pad, 26f, EvSilver, TextAnchor.MiddleLeft, false, b.transform, 0.88f);
        }

        // =================== a group's details ===================

        /// <summary>Every car's policy: its cover and its deductible, each changed by a press.</summary>
        void BuildBillInsurance()
        {
            float y = CdTop;
            int pts = Insurance.Points(S);
            CdHead("shield", "CAR INSURANCE",
                pts > 0 ? "RECORD: " + pts + (pts == 1 ? " POINT, +" : " POINTS, +") + Mathf.RoundToInt(Insurance.Surcharge(pts) * 100f) + "% ON EVERY CAR  ·  THE NEXT ONE COMES OFF " +
                          LifeRules.DateLabel(Insurance.NextClearDay(S))
                        : "CLEAN RECORD  ·  LIABILITY IS THE STATE MINIMUM; FULL ALSO PAYS FOR YOUR OWN CAR",
                MenuKit.Money(Insurance.MonthlyTotal(S)) + " A MONTH", DueWords(DaysToFirst), DaysToFirst <= 5 ? StSoonBg : StWaitBg, ref y);
            var cars = S.cars.FindAll(c => c != null);
            if (cars.Count == 0) { CdPara(null, "No car, no policy.", ColL, y, ColW, EvSilver, 22); return; }
            const float G = 10f, Bh = 40f;
            int cols = cars.Count > 8 ? 3 : cars.Count > 1 ? 2 : 1, rows = Mathf.CeilToInt(cars.Count / (float)cols);
            float w = cols == 1 ? Mathf.Min(ColW, 760f) : (ColW - (cols - 1) * G) / cols;
            float h = Mathf.Clamp((y - CdFloor - (rows - 1) * G) / rows, 76f, 104f);
            var dead = new Color(0.13f, 0.13f, 0.135f, 1f);
            for (int i = 0; i < cars.Count; i++)
            {
                var c = cars[i];
                float x = ColL + (i % cols) * (w + G), cy = y - (i / cols) * (h + G);
                bool loan = Insurance.HasLoan(S, c), full = Insurance.CoverOf(S, c) == Insurance.Full;
                CdPanel("Policy_" + i, x, cy, w, h);
                float top = cy - (h - 28f - 4f - Bh) * 0.5f, pw = w * 0.26f;
                CarSwatch(body, "CarPaint", x + 14f, top - 4f, 30f, 20f, PaintOf(CarCatalog.Get(c.specId), c), 5f);
                EvLine(c.displayName, 22, x + 52f, top, w - pw - 72f, 28f, Color.white);
                EvLine(MenuKit.Money(Insurance.MonthlyPremium(S, c)) + " /MO", 22, x + w - pw - 14f, top, pw, 28f, MenuKit.Accent, TextAnchor.MiddleRight);
                float bw = (w - 28f - 8f) * 0.58f, dw = w - 28f - 8f - bw, by = top - 32f;
                var b = CdButton("Btn_COVER_" + c.id, x + 14f, by, bw, Bh, loan ? dead : full ? new Color(0.12f, 0.34f, 0.19f, 1f) : CdPressBg,
                    loan ? null : (UnityEngine.Events.UnityAction)(() =>
                    {
                        Insurance.SetCover(S, c, full ? Insurance.Liability : Insurance.Full);
                        LifeSimManager.Save(); Rebuild();
                    }), 8f);
                EvLine(loan ? "FULL, HELD BY THE LOAN" : full ? "FULL COVERAGE" : "LIABILITY " + Insurance.MinimumLimits, 20, -bw * 0.5f + 10f, 0f, bw - 20f, Bh,
                    loan ? EvSilver : Color.white, TextAnchor.MiddleCenter, true, b.transform);
                var d = CdButton("Btn_DED_" + c.id, x + 14f + bw + 8f, by, dw, Bh, full ? CdPressBg : dead,
                    full ? (UnityEngine.Events.UnityAction)(() =>
                    {
                        c.insDeductible = Insurance.NextDeductible(c);
                        LifeSimManager.Save(); Rebuild();
                    }) : null, 8f);
                EvLine(full ? "DEDUCTIBLE " + MenuKit.Money(Insurance.DeductibleOf(c)) : "NO DEDUCTIBLE", 20, -dw * 0.5f + 8f, 0f, dw - 16f, Bh,
                    full ? Color.white : MenuKit.Dim, TextAnchor.MiddleCenter, true, d.transform);
            }
        }

        /// <summary>The house he lives in and the others, side by side; MOVE HERE asks once more.</summary>
        void BuildBillRent()
        {
            float y = CdTop;
            CdHead("house", "RENT", "ROOM FOR " + Room.GarageSlots(S) + " CARS HERE: " + Room.RungSlots(S.housingType) + " IN THE GARAGE, " + Room.YardSpots + " IN THE YARD",
                MenuKit.Money(LifeRules.MonthlyHousing(S)) + " A MONTH", DueWords(DaysToFirst), DaysToFirst <= 5 ? StSoonBg : StWaitBg, ref y);
            const float G = 10f;
            var all = LifeRules.Housing;
            float w = (ColW - (all.Length - 1) * G) / all.Length, h = Mathf.Min(y - CdFloor, 330f);
            for (int i = 0; i < all.Length; i++)
            {
                var o = all[i];
                bool mine = o.key == S.housingType;
                float x = ColL + i * (w + G);
                if (mine) CdFrame("House_" + i, x, y, w, h, MenuKit.Good, CdPanelBg);
                else CdPanel("House_" + i, x, y, w, h);
                int dash = o.label.IndexOf('—');
                float px = x + 18f, pw = w - 36f, cy = y - 14f;
                CdIcon(null, "house", px, cy, 52f, mine ? StGoodBg : new Color(0.20f, 0.20f, 0.21f, 1f), Color.white);
                EvLine(dash > 0 ? o.label.Substring(0, dash).Trim() : o.label, 24, px + 64f, cy, pw - 64f, 28f, Color.white);
                EvLine(dash > 0 ? o.label.Substring(dash + 1).Trim() : "", 20, px + 64f, cy - 28f, pw - 64f, 24f, EvSilver, TextAnchor.MiddleLeft, false);
                cy -= 62f;
                EvLine(MenuKit.Money(o.rent) + " A MONTH", 32, px, cy, pw, 40f, MenuKit.Accent);
                cy -= 42f;
                EvLine("ROOM FOR " + Room.SlotsAt(S, o.key) + " CARS", 22, px, cy, pw, 28f, Color.white);
                cy -= 30f;
                if (mine) { CdPill(null, "YOU LIVE HERE", px + CdPillW("YOU LIVE HERE"), y - h + 50f, StGoodBg, 32f); continue; }
                if (!Room.MoveOn) continue;
                EvLine("MOVING COSTS " + MenuKit.Money(Room.MoveCost(o.key)), 20, px, cy, pw, 26f, EvSilver, TextAnchor.MiddleLeft, false);
                string key = o.key, why = Room.MoveRefusal(S, key), arm = "move:" + key;
                bool armed = armKey == arm && why == null;
                CdAction("Btn_MOVE_" + key, armed ? "PRESS AGAIN TO MOVE" : "MOVE HERE", why != null ? why.ToUpperInvariant() : null, x + 12f, y - h + 72f, w - 24f, 60f,
                    armed ? StBadBg : new Color(0.20f, 0.36f, 0.55f, 1f), why != null ? null : (UnityEngine.Events.UnityAction)(() =>
                    {
                        if (armKey != arm) { armKey = arm; Rebuild(); return; }
                        void Move()
                        {
                            armKey = null;
                            string err = Room.MoveHouse(S, key);
                            LifeSimManager.Save(); Rebuild();
                            Toast(err ?? "moved - the rent is " + MenuKit.Money(Room.RentOf(key)) + " from the 1st");
                        }
                        if (!AskTime("THE MOVE", "MOVE ANYWAY", Move)) Move();
                    }), null, 22);
            }
        }

        /// <summary>Every loan (or payment plan) with what it takes a month and what is left on it.</summary>
        void BuildBillLoans(bool cars)
        {
            float y = CdTop;
            var rows = new List<(string name, int month, int months, int left, float apr)>();
            int sum = 0;
            if (cars && S.carLoans != null)
                foreach (var l in S.carLoans)
                {
                    if (l == null || l.monthsRemaining <= 0) continue;
                    var c = S.FindCar(l.carId);
                    rows.Add((c != null ? PolicyName(c) : "A CAR YOU NO LONGER HAVE", l.monthlyPayment, l.monthsRemaining, l.monthlyPayment * l.monthsRemaining, l.apr));
                    sum += l.monthlyPayment;
                }
            if (!cars && S.bankLoans != null)
                foreach (var l in S.bankLoans)
                {
                    if (l == null || l.monthsRemaining <= 0) continue;
                    rows.Add(("HOSPITAL BILL", l.monthlyPayment, l.monthsRemaining, l.monthlyPayment * l.monthsRemaining, 0f));
                    sum += l.monthlyPayment;
                }
            CdHead(cars ? "car" : "loan", cars ? "CAR LOANS" : "PAYMENT PLANS",
                cars ? "A CAR WITH A LOAN STAYS ON FULL COVERAGE" : "WHAT YOU COULD NOT PAY AT ONCE, SPLIT OVER " + Insurance.PlanMonths + " MONTHS",
                MenuKit.Money(sum) + " A MONTH", sum > 0 ? DueWords(DaysToFirst) : "NOTHING DUE", sum == 0 ? StNoneBg : DaysToFirst <= 5 ? StSoonBg : StWaitBg, ref y);
            if (rows.Count == 0)
            {
                CdPanel("None", ColL, y, ColW, 96f);
                CdIcon(null, "check", ColL + 16f, y - 18f, 60f, StGoodBg, Color.white);
                EvLine(cars ? "EVERY CAR IS PAID FOR" : "NO BILL ON A PAYMENT PLAN", 28, ColL + 96f, y, ColW - 120f, 96f, Color.white);
                return;
            }
            const float G = 10f;
            int cols = rows.Count > 4 ? 2 : 1, n = Mathf.CeilToInt(rows.Count / (float)cols);
            float w = (ColW - (cols - 1) * G) / cols, h = Mathf.Clamp((y - CdFloor - (n - 1) * G) / n, 74f, 100f);
            for (int i = 0; i < rows.Count; i++)
            {
                var r = rows[i];
                float x = ColL + (i % cols) * (w + G), top = y - (i / cols) * (h + G);
                CdPanel("Loan_" + i, x, top, w, h);
                float cy = top - (h - 58f) * 0.5f, half = w * 0.62f;
                EvLine(r.name, 24, x + 16f, cy, half - 24f, 30f, Color.white);
                EvLine(r.months + (r.months == 1 ? " MONTH LEFT  ·  " : " MONTHS LEFT  ·  ") + MenuKit.Money(r.left) + (r.apr > 0f ? "  ·  " + (r.apr * 100f).ToString("0.#") + "% APR" : ""),
                    20, x + 16f, cy - 32f, half - 24f, 26f, EvSilver, TextAnchor.MiddleLeft, false);
                EvLine(MenuKit.Money(r.month) + " A MONTH", 28, x + half, cy - 10f, w - half - 16f, 38f, MenuKit.Accent, TextAnchor.MiddleRight);
            }
        }

        /// <summary>The credit score on its scale, what moves it, and the last lines about money.</summary>
        void BuildBillBank()
        {
            float y = CdTop;
            var tier = CarMarket.CreditTier(S.creditScore);
            Color bg = S.creditScore < 550 ? StBadBg : S.creditScore < 660 ? StSoonBg : StGoodBg;
            CdHead("bank", "BANK AND CREDIT", "YOU HAVE " + MenuKit.Money(S.money) + (S.pendingSalary > 0 ? "  ·  " + MenuKit.Money(S.pendingSalary) + " BANKED FOR FRIDAY, BEFORE TAX" : ""),
                S.creditScore.ToString(), tier.name, bg, ref y);
            CdPanel("Score", ColL, y, ColW, 96f);
            float bx = ColL + 20f, bw = ColW - 40f;
            const float Lo = 300f, Hi = 850f;
            var marks = new (int from, string name, Color ink)[]
            {
                (300, "BAD", StBadBg), (550, "POOR", new Color(0.62f, 0.34f, 0.10f, 1f)), (600, "FAIR", StSoonBg),
                (660, "GOOD", new Color(0.16f, 0.48f, 0.24f, 1f)), (720, "EXCELLENT", StGoodBg),
            };
            for (int i = 0; i < marks.Length; i++)
            {
                float a = (marks[i].from - Lo) / (Hi - Lo), b = ((i + 1 < marks.Length ? marks[i + 1].from : Hi) - Lo) / (Hi - Lo);
                PcRect(body, "Band", bx + a * bw + 1f, y - 40f, (b - a) * bw - 2f, 16f, marks[i].ink);
                EvLine(marks[i].name, 20, bx + a * bw + 1f, y - 62f, (b - a) * bw - 2f, 26f, EvSilver, TextAnchor.MiddleCenter, false);
            }
            float at = Mathf.Clamp01((S.creditScore - Lo) / (Hi - Lo));
            PcRect(body, "Mark", bx + at * bw - 2f, y - 34f, 4f, 28f, Color.white);
            EvLine(S.creditScore.ToString(), 24, Mathf.Clamp(bx + at * bw - 50f, bx, bx + bw - 100f), y - 5f, 100f, 28f, Color.white, TextAnchor.MiddleCenter);
            y -= 96f + CdGap;
            float half2 = (ColW - CdGap) * 0.5f, h = Mathf.Min(y - CdFloor, 260f), low = y - h;
            CdPanel("Moves", ColL, y, half2, h);
            CdName("WHAT MOVES IT", ColL + 16f, y - 10f, half2 - 32f);
            var say = new (string, string, Color)[]
            {
                ("THE 1ST PAID IN FULL", "+2", MenuKit.Good), ("THE 1ST MISSED", "-40", MenuKit.Bad),
                ("PAYMENTS MISSED SO FAR", S.missedPayments.ToString(), S.missedPayments > 0 ? MenuKit.Bad : MenuKit.Good),
                ("ON TOP OF A LOAN'S RATE", (tier.aprAdj > 0f ? "+" : "") + (tier.aprAdj * 100f).ToString("0.#") + "%", tier.aprAdj > 0f ? MenuKit.Bad : MenuKit.Good),
            };
            float ry = y - 40f, rh = Mathf.Min(44f, (h - 50f) / say.Length);
            foreach (var (name, value, ink) in say)
            {
                EvLine(name, 22, ColL + 16f, ry, half2 * 0.72f, rh, Color.white, TextAnchor.MiddleLeft, false);
                EvLine(value, 26, ColL + half2 * 0.72f, ry, half2 * 0.28f - 16f, rh, ink, TextAnchor.MiddleRight);
                ry -= rh;
            }
            float rx = ColL + half2 + CdGap;
            CdPanel("Lately", rx, y, half2, h);
            CdName("LATELY", rx + 16f, y - 10f, half2 - 32f);
            ry = y - 40f;
            int shown = 0;
            for (int i = S.calendarLog.Count - 1; i >= 0 && ry - 28f > low + 4f; i--)
            {
                string l = Shown.Of(S.calendarLog[i]);
                if (string.IsNullOrEmpty(l) || l.IndexOf('$') < 0) continue;
                EvLine(l.ToUpperInvariant(), 20, rx + 16f, ry, half2 - 32f, 26f, l.IndexOf("MISSED") >= 0 ? MenuKit.Bad : EvSilver, TextAnchor.MiddleLeft, false);
                ry -= 30f;
                shown++;
            }
            if (shown == 0) EvLine("NOTHING YET", 22, rx + 16f, ry, half2 - 32f, 28f, MenuKit.Dim, TextAnchor.MiddleLeft, false);
        }
    }
}
