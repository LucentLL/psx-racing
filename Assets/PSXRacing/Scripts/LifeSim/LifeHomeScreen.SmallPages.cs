using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.LifeSim
{
    /// <summary>
    /// MENUS-1222, the sweep: FILE A CLAIM? as the choice it is (two cards side by side: what the insurer's way costs, what
    /// paying it yourself costs), and OPTIONS as three cards. The old bodies stay for the old menu (LAB).
    /// </summary>
    public partial class LifeHomeScreen
    {
        void BuildClaimCards(OwnedCar car, CarFault f, FaultCatalog.Venue v)
        {
            const float G = 12f;
            StripName("INSURANCE");
            var q = FaultCatalog.GetQuote(S, car, f, v);
            var pay = Insurance.RepairPay(S, car, q.price, f.hitId);
            int add = Insurance.PointsIfFiled(S, car, f.hitId, pay.insurerPaid);
            int now = Insurance.MonthlyTotal(S), after = Insurance.MonthlyTotal(S, add);
            string shop = v == FaultCatalog.Venue.Dealer ? CarWhere.DealerName : CarWhere.MechanicName;
            float y = CdTop;

            // the damage and its price
            float hh = CdTight ? 78f : 92f;
            CdPanel("ClaimHead", ColL, y, ColW, hh);
            float qw = Mathf.Ceil(EvTextW(MenuKit.Money(q.price), 40, true) * EvSq) + 6f;
            CdGlyph(body, "warning", ColL + 16f, y - (hh - 52f) * 0.5f, 52f, MenuKit.Accent);
            EvLine(f.label.ToUpperInvariant(), 28, ColL + 84f, y - (hh - 64f) * 0.5f, ColW - qw - 130f, 36f, Color.white);
            EvLine(LifeRules.ShortName(car).ToUpperInvariant() + "  ·  " + shop.ToUpperInvariant() + "  ·  " + Insurance.CoverName(S, car).ToUpperInvariant(), 20,
                ColL + 84f, y - (hh - 64f) * 0.5f - 38f, ColW - qw - 130f, 26f, EvSilver, TextAnchor.MiddleLeft, false, null, 0.86f);
            EvLine(MenuKit.Money(q.price), 40, ColR - 18f - qw, y, qw, hh, MenuKit.Accent, TextAnchor.MiddleRight, true, null, 0.9f);
            y -= hh + G;

            // the two ways
            bool canClaim = q.available && S.money >= pay.playerOwes, canPay = q.available && S.money >= q.price;
            float noteH = CdTight ? 58f : 64f, w = (ColW - G) * 0.5f, h = Mathf.Min(y - CdFloor - noteH - G, 330f);
            string no = !q.available ? "NOT DONE THERE" : "YOU HAVE " + MenuKit.Money(S.money);
            void Way(int i, string title, string icon, int cost, List<(string k, string val, Color ink)> lines, string name, string label, bool can, Color bg, UnityEngine.Events.UnityAction act)
            {
                float x = ColL + i * (w + G), bh = CdTight ? 54f : 64f;
                CdPanel("Claim_" + i, x, y, w, h);
                CdGlyph(body, icon, x + 14f, y - 10f, 34f, MenuKit.Accent);
                EvLine(title, 24, x + 58f, y - 10f, w * 0.55f, 34f, Color.white);
                string money = MenuKit.Money(cost);
                EvLine(money, 32, x + w * 0.62f, y - 8f, w * 0.38f - 16f, 38f, Color.white, TextAnchor.MiddleRight, true, null, 0.9f);
                float ly = y - 56f, lh = Mathf.Min((h - 56f - bh - 24f) / 3f, 38f);
                foreach (var l in lines)
                {
                    CdRule(x + 14f, ly, w - 28f);
                    EvLine(l.k, 20, x + 16f, ly, w * 0.46f, lh, EvSilver, TextAnchor.MiddleLeft, false, null, 0.86f);
                    EvLine(l.val, 20, x + w * 0.48f, ly, w * 0.52f - 16f, lh, l.ink, TextAnchor.MiddleRight, true, null, 0.86f);
                    ly -= lh;
                }
                CdAction(name, label, can ? null : no, x + 12f, y - h + bh + 12f, w - 24f, bh, bg, can ? act : null, null, 24);
            }
            Way(0, "THE POLICY PAYS", "shield", pay.playerOwes, new List<(string, string, Color)>
            {
                ("THE INSURER PAYS", MenuKit.Money(pay.insurerPaid), MenuKit.Good),
                ("YOUR RECORD", add > 0 ? "+" + add + (add == 1 ? " POINT" : " POINTS") + ", 3 YEARS" : "NO NEW POINTS", add > 0 ? MenuKit.Bad : MenuKit.Good),
                ("INSURANCE A MONTH", MenuKit.Money(now) + (after != now ? ", THEN " + MenuKit.Money(after) : ", THE SAME"), after > now ? MenuKit.Bad : Color.white),
            }, "Btn_CLAIM_FILE", "FILE A CLAIM", canClaim, MenuKit.Accent, () =>
            {
                string err = Insurance.OrderRepairOnClaim(S, car, f, v);
                tab = claimBack;
                Booked(err, f.label + " booked on a claim");
            });
            Way(1, "YOU PAY IT", "cash", q.price, new List<(string, string, Color)>
            {
                ("THE INSURER PAYS", "NOTHING", Color.white),
                ("YOUR RECORD", "NO NEW POINTS", MenuKit.Good),
                ("INSURANCE A MONTH", MenuKit.Money(now) + ", THE SAME", Color.white),
            }, "Btn_CLAIM_PAY", "PAY IT YOURSELF", canPay, new Color(0.20f, 0.36f, 0.55f, 1f), () =>
            {
                string err = LifeRules.OrderRepair(S, car, f, v);
                tab = claimBack;
                Booked(err, f.label + " booked");
            });
            y -= h + G;
            CdPara(null, pay.note + " Points stay for three years and raise the premium on every car you insure: a small repair can cost less paid yourself.",
                ColL + 4f, y, ColW - 8f, EvSilver);
        }

        /// <summary>OPTIONS for a career without DEBUG: the settings, the test switch, a new career.</summary>
        void BuildOptionsCards()
        {
            const float G = 12f;
            StripName("OPTIONS");
            float y = CdTop, h = Mathf.Min(y - CdFloor, 250f), w0 = Mathf.Round(ColW * 0.44f), w = (ColW - w0 - 2f * G) * 0.5f;
            void Card(string name, string icon, string title, string says, float x, float cw, Color bg, UnityEngine.Events.UnityAction act)
            {
                var b = CdButton(name, x, y, cw, h, bg, act);
                float l = -cw * 0.5f;
                CdIcon(b.transform, icon, l + 18f, -18f, 60f, new Color(0.13f, 0.13f, 0.135f, 1f), MenuKit.Accent);
                EvLine(title, 28, l + 18f, -92f, cw - 36f, 36f, Color.white, TextAnchor.MiddleLeft, true, b.transform);
                CdPara(b.transform, says, l + 18f, -134f, cw - 36f, EvSilver);
            }
            Card("Btn_options", "rules", "GAME SETTINGS", "Picture, sound, controls, cameras, driving help and the LAB switches.", ColL, w0, CdAmberBg, () => OpenSettings((SettingsTab)0));
            Card("Btn_NEW GAME (ERASE SAVE)", "flag", "NEW GAME", "Erases this career. It asks once more.", ColL + w0 + G, w, CdPressBg, () =>
            {
                confirmNewGame = true;
                focusAfterRebuild = "YES — START OVER";
                Rebuild();
            });
            Card("Btn_DEBUG", "wrench", "DEBUG MODE", "For testing: $999,999 and six more garage slots on this save.", ColL + w0 + w + 2f * G, w, new Color(0.20f, 0.13f, 0.26f, 1f), () =>
            {
                LifeRules.EnableDebug(S);
                LifeSimManager.Save();
                Rebuild();
                Toast("DEBUG MODE ON — " + MenuKit.Money(S.money) + ", " + S.garageSlots + " garage slots, top credit");
            });
        }
    }
}
