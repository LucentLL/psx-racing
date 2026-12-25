using UnityEngine;
using UnityEngine.UI;

namespace PSXRacing.LifeSim
{
    /// <summary>
    /// R1c-B INSURANCE's pages (see Insurance): the per-car policies and the
    /// record on BILLS, the health plan on THE JOB page (and at hire in the
    /// new-game wizard), and FILE A CLAIM or PAY IT YOURSELF for a crash repair
    /// at Delmar or Crestline on a fully covered car.
    /// </summary>
    public partial class LifeHomeScreen
    {
        /// <summary>The wizard's health plan (Insurance.Plans key; "" = none).</summary>
        static string wizPlan = "standard";

        /// <summary>"NISSAN SKYLINE '89": the badge and the year, so two of a make read apart.</summary>
        static string PolicyName(OwnedCar c)
        {
            string n = LifeRules.ShortName(c);
            var p = (c.displayName ?? "").Split(' ');
            string last = p.Length > 2 ? p[p.Length - 1] : "";
            return (last.StartsWith("'") || last.StartsWith("`")) && last.Length <= 4 ? n + " " + last : n;
        }

        // =================== the health plan ===================
        /// <summary>The wizard's job card: the plan picked at hire.</summary>
        float WizardPlanRows(RectTransform list, float cy, float rowRoom = -1f)
        {
            if (!Insurance.HealthOn) return cy;
            float w = Mathf.Max(list.rect.width - 40f, MenuKit.HalfWidth * 2f - 200f);   // (the list's own rect is not laid out yet here: the four buttons came out 104 wide, STANDARD touched both ends of its own)
            if (rowRoom > 0f) w = Mathf.Min(w, rowRoom);   // (round COMPUTER 3: NEXT stands beside the row on a short canvas)
            MenuKit.Label(list, "HEALTH PLAN WITH THE JOB  (out of each paycheck)", MenuKit.Small, new Vector2(0f, 1f),
                new Vector2(20f, cy), TextAnchor.MiddleLeft, MenuKit.Dim, w);
            cy -= 36f;
            // ONE row of four buttons and the picked plan's terms under them. Four
            // wrapped paragraphs ran under the NEXT button on a 4:3 screen (11-13).
            var keys = new[] { "", "basic", "standard", "premium" };
            var bgs = new Image[keys.Length];
            float gap = 8f, bw = Mathf.Min(150f, (w - gap * (keys.Length - 1)) / keys.Length);
            Text terms = null;
            for (int i = 0; i < keys.Length; i++)
            {
                string key = keys[i];
                var p = Insurance.PlanByKey(key);
                int idx = i;
                bool on = key == (wizPlan ?? "");
                var btn = MenuKit.Button(list, p != null ? p.name : "NONE", new Vector2(0f, 1f),
                    new Vector2(20f + i * (bw + gap), cy), new Vector2(bw, 40f), () =>
                    {
                        for (int j = 0; j < bgs.Length; j++)
                            if (bgs[j] != null) bgs[j].color = j == idx ? GoBg : MenuKit.BtnBg;
                        wizPlan = key;
                        if (terms != null) terms.text = Insurance.PlanTerms(Insurance.PlanByKey(key));
                    }, MenuKit.Tiny, on ? GoBg : (Color?)null);
                bgs[i] = btn.GetComponent<Image>();
            }
            cy -= 48f;
            // As wide as the button row and no wider: NEXT sits bottom-right, beside it.
            float rowW = keys.Length * bw + (keys.Length - 1) * gap;
            terms = MenuKit.Para(list, Insurance.PlanTerms(Insurance.PlanByKey(wizPlan ?? "")), MenuKit.Tiny,
                new Vector2(0f, 1f), new Vector2(20f, cy), out float th, TextAnchor.UpperLeft, Color.white, rowW);
            // room for the longest plan's terms, whichever is picked now
            return cy - Mathf.Max(th, 46f) - 6f;
        }

        // =================== FILE A CLAIM ===================
        string claimCarId = "", claimFaultId = "", claimBack = "service";
        int claimVenue = (int)FaultCatalog.Venue.Mechanic;

        void OpenClaim(OwnedCar car, CarFault f, FaultCatalog.Venue v)
        {
            claimCarId = car.id; claimFaultId = f.id; claimVenue = (int)v;
            claimBack = string.IsNullOrEmpty(tab) || tab == "claim" ? "service" : tab;
            tab = "claim";
            Rebuild();
        }

        void BuildClaim()
        {
            float y = -14f;
            var car = S.FindCar(claimCarId);
            var f = Workbench.KnownRow(car, claimFaultId);
            var v = (FaultCatalog.Venue)claimVenue;
            if (HomeMenu.On && f != null) { BuildClaimCards(car, f, v); return; }   // MENUS-1222: LifeHomeScreen.SmallPages.cs
            PageHeader(ref y, "FILE A CLAIM?");
            float bw = Mathf.Min(380f, (ColW - 12f) * 0.5f);
            if (car == null || f == null)
            {
                Paragraph("There is nothing to claim for any more.", ref y);
                MenuKit.Button(body, "BACK", new Vector2(0.5f, 1f), new Vector2(MenuKit.ColLeft(ColL, bw), y),
                    new Vector2(bw, 48f), () => { tab = claimBack; Rebuild(); }, 18);
                return;
            }
            var q = FaultCatalog.GetQuote(S, car, f, v);
            var pay = Insurance.RepairPay(S, car, q.price, f.hitId);
            int add = Insurance.PointsIfFiled(S, car, f.hitId, pay.insurerPaid);
            int now = Insurance.MonthlyTotal(S), after = Insurance.MonthlyTotal(S, add);
            string shop = v == FaultCatalog.Venue.Dealer ? CarWhere.DealerName : CarWhere.MechanicName;
            // (the old page: LAB homemenu OFF)
            DutyRow("THE CAR", LifeRules.ShortName(car), ref y, MenuKit.Accent);
            DutyRow("THE REPAIR", f.label, ref y);
            DutyRow(shop + " QUOTE", MenuKit.Money(q.price), ref y);
            DutyRow("YOUR POLICY", Insurance.CoverName(S, car), ref y);
            DutyRow("THE POLICY PAYS", MenuKit.Money(pay.insurerPaid), ref y, MenuKit.Good);
            DutyRow("YOU PAY", MenuKit.Money(pay.playerOwes) + (pay.deductible > 0 ? " - THE DEDUCTIBLE" : ""), ref y);
            DutyRow("YOUR RECORD", add > 0 ? "+" + add + (add == 1 ? " POINT" : " POINTS") + " FOR 3 YEARS" : "NO NEW POINTS",
                ref y, add > 0 ? MenuKit.Bad : MenuKit.Good);
            DutyRow("INSURANCE A MONTH", MenuKit.Money(now) + " NOW, " + MenuKit.Money(after) + " AFTER", ref y,
                after > now ? MenuKit.Bad : (Color?)null);
            y -= 8f;

            bool canClaim = q.available && S.money >= pay.playerOwes;
            bool canPay = q.available && S.money >= q.price;
            var fc = f;
            MenuKit.Button(body, "FILE A CLAIM - YOU PAY " + MenuKit.Money(pay.playerOwes), new Vector2(0.5f, 1f),
                new Vector2(MenuKit.ColLeft(ColL, bw), y), new Vector2(bw, 48f),
                canClaim ? (UnityEngine.Events.UnityAction)(() =>
                {
                    string err = Insurance.OrderRepairOnClaim(S, car, fc, v);
                    tab = claimBack;
                    Booked(err, fc.label + " booked on a claim");
                }) : null, 17, canClaim ? GoBg : MenuKit.BtnBgDisabled);
            MenuKit.Button(body, "PAY IT YOURSELF - " + MenuKit.Money(q.price), new Vector2(0.5f, 1f),
                new Vector2(MenuKit.ColLeft(ColL + bw + 12f, bw), y), new Vector2(bw, 48f),
                canPay ? (UnityEngine.Events.UnityAction)(() =>
                {
                    string err = LifeRules.OrderRepair(S, car, fc, v);
                    tab = claimBack;
                    Booked(err, fc.label + " booked");
                }) : null, 17, canPay ? (Color?)null : MenuKit.BtnBgDisabled);
            y -= 58f;
            MenuKit.Button(body, "BACK", new Vector2(0.5f, 1f), new Vector2(MenuKit.ColLeft(ColL, bw), y),
                new Vector2(bw, 44f), () => { tab = claimBack; Rebuild(); }, 17);
            y -= 54f;
            Paragraph(pay.note + " A claim the policy pays puts points on your driving record for three years, " +
                      "and every point raises the premium on every car you insure - a small repair can cost " +
                      "less paid yourself.", ref y);
        }
    }
}
