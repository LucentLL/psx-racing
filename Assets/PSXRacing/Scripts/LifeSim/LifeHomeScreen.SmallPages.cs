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
        /// <summary>
        /// COLOURWORKS on one screen: where it is paid, every colour as a tile (the picked one is on the car beside the page),
        /// and one button with the price. The SPRAY button used to be on a second page on a phone.
        /// </summary>
        void BuildPaintCards(OwnedCar car, CarModelDef def, int worn, int show)
        {
            if (BodyShop.On && paintView == "body") { BuildBodyWork(car, def, worn); return; }   // life148: LifeHomeScreen.BodyWork.cs
            if (PaintMix.On && PaintMix.Can(def)) { BuildPaintMix(car, def, worn, show); return; }   // paint-1224 (LAB "paintmix")
            const float G = 8f;
            StripName(colorCall != "" ? "ON THE PHONE: " + (Places.ById(colorCall)?.name ?? "") : CarWhere.PaintShopName(S, car).ToUpperInvariant());
            StripExit();
            var booth = Paint.InBooth(S, car);
            string elsewhere = CarWhere.RefuseWork(S, car, CarWhere.VenuePaint);
            int price = Clubs.PaintPrice(S, car, Paint.Cost(car));
            float y = CdTop, bh = CdTight ? 62f : 72f;
            if (colorCall == "") CounterPanel(ref y, car, CarWhere.VenuePaint);

            // the one button, at the foot
            bool can = S.money >= price && booth == null && elsewhere == null;
            bool dents = BodyShop.Dented(S, car);   // life148: told before it is painted over
            string label = booth != null ? "IN THE BOOTH  ·  " + CarWhere.ReadyLabel(S, car).ToUpperInvariant()
                : (show == worn ? "REFINISH IT IN " : "SPRAY IT ") + Paint.LabelOf(def, show) + "  ·  " + MenuKit.Money(price);
            string under = booth != null ? "IT COMES BACK " + Paint.LabelOf(def, Paint.IndexOf(def, booth.paintSkin) >= 0 ? Paint.IndexOf(def, booth.paintSkin) : worn) + ", WASHED, PANELS LIKE NEW"
                : elsewhere != null ? (elsewhere.StartsWith("car is") ? "THE " : "") + elsewhere.ToUpperInvariant()
                : S.money < price ? "YOU HAVE " + MenuKit.Money(S.money)
                : dents ? "THE DENTS STAY IN IT  ·  SEE THE BODY WORK FIRST"
                : "THEY KEEP IT OVERNIGHT  ·  BACK WASHED, PANELS LIKE NEW";
            if (!ColorCallFoot(car, price, CdFloor + bh, bh)) CdAction("Btn_SPRAY", label, under, ColL, CdFloor + bh, BodyDoor(car, CdFloor + bh, bh), bh, MenuKit.Accent, can && dents ? () => OpenBody(car, true) : can ? BookIt(car, () =>
            {
                string err = Paint.Respray(S, car, show);
                if (err == null) paintPick = -1;
                Booked(err, "BOOKED IN — " + Paint.LabelOf(def, show));
            }) : null, null, 26);

            // the paint on the car now
            CdName("ON THE CAR: " + Paint.LabelOf(def, worn), ColL, y, ColW * 0.55f);
            bool blistered = CarBars.Fault(car, CarBars.Part.Paint);
            EvLine("PAINT: " + (S.debugMode ? Mathf.RoundToInt(car.paint) + "%" : CarBars.Word(car, CarBars.Part.Paint, car.paint)), 20, ColL + ColW * 0.55f, y, ColW * 0.45f, 24f, blistered ? MenuKit.Bad : car.paint > 60f ? MenuKit.Good : car.paint > 30f ? MenuKit.Accent : MenuKit.Bad,
                TextAnchor.MiddleRight, true, null, 0.9f);
            y -= 32f;

            // every colour
            float room = y - (CdFloor + bh + 10f);
            int n = def.SkinCount, cols = 2;
            while (cols < 6 && (room + G) / Mathf.CeilToInt(n / (float)cols) - G < 44f) cols++;
            float w = Mathf.Min((ColW - (cols - 1) * G) / cols, 420f), h = Mathf.Clamp((room + G) / Mathf.CeilToInt(n / (float)cols) - G, 38f, 76f);
            for (int i = 0; i < n; i++)
            {
                int idx = i;
                bool picked = i == show;
                var b = CdButton("Btn_COLOUR_" + i, ColL + (i % cols) * (w + G), y - (i / cols) * (h + G), w, h, picked ? CdAmberBg : CdPressBg, () => { paintPick = idx; Rebuild(); });
                float l = -w * 0.5f, sh = Mathf.Min(h - 14f, 40f);
                CarSwatch(b.transform, "Swatch", l + 10f, -(h - sh) * 0.5f, sh * 1.4f, sh, Paint.SwatchOf(def, i), 6f);
                float tx = l + 20f + sh * 1.4f, tw = w - 30f - sh * 1.4f;
                if (i == worn)
                {
                    float pw = CdPillW("ON IT");
                    CdPill(b.transform, "ON IT", l + w - 10f, -(h - 24f) * 0.5f, StGoodBg, 24f);
                    tw -= pw + 6f;
                }
                EvLine(Paint.LabelOf(def, i), 22, tx, 0f, tw, h, picked ? MenuKit.Accent : Color.white, TextAnchor.MiddleLeft, true, b.transform);
            }
        }

        /// <summary>AN ADVERT: the car, what it asks, its figures, and one button: go and see it.</summary>
        void BuildAdvertCards(CarListing listing, CarSpec spec)
        {
            const float G = 8f;
            StripName("FOR SALE IN THE HERALD");
            float y = CdTop, room = CdTop - CdFloor, lw = Mathf.Round(ColW * 0.52f), rx = ColL + lw + 16f, rw = ColR - rx;

            // ---- the car ----
            EvLine(listing.displayName, 26, ColL, y, lw, 32f, MenuKit.Accent);
            if (spec != null)
            {
                if (listing.shell) Viewer.ShowOwned(VisitCar() ?? Shells.Car(S, listing, "view#"), spec);
                else { Viewer.Show(spec); Viewer.Dress(VisitCar()); }   // a car already looked over: as the visit holds it
                if (Viewer.Shown != null) Viewer.AttachStudio(CdPanel("ViewCar", ColL, y - 34f, lw, room - 34f));
            }

            // ---- what it asks ----
            float ph = CdTight ? 58f : 66f, ry = y;
            CdFrame("Ask", rx, ry, rw, ph, MenuKit.Accent, CdAmberBg);
            float pw = Mathf.Ceil(EvTextW(MenuKit.Money(listing.price), 34, true) * EvSq) + 6f;
            EvLine(MenuKit.Money(listing.price), 34, rx + rw - 16f - pw, ry, pw, ph, Color.white, TextAnchor.MiddleRight, true, null, 0.9f);
            EvLine("ASKING", 22, rx + 16f, ry, 120f, ph, MenuKit.Accent);
            int left = Mathf.Max(0, listing.LastDay - S.day);
            CdPill(null, left == 0 ? "LAST DAY" : left + (left == 1 ? " DAY LEFT" : " DAYS LEFT"), rx + rw - pw - 30f, ry - (ph - 28f) * 0.5f, left <= 1 ? StBadBg : StWaitBg);
            ry -= ph + G;

            // ---- the foot: one button, and what stands in its way later ----
            bool full = S.cars.Count >= Room.GarageSlots(S), paper = S.newspaper.Contains(listing);
            float bh = CdTight ? 62f : 72f, foot = CdFloor + bh;
            string where0 = AdvertAddress(listing, false);
            if (paper)
                CdAction("Btn_SEE_IT", "GO AND SEE IT", where0 != null ? "THE MAP SHOWS THE WAY" : "IT TAKES AN AFTERNOON", rx, foot, rw, bh, MenuKit.Accent, () => DriveToSeller(listing), "road", 28);
            float ny = foot + 26f;
            string where = AdvertAddress(listing, true);   // LAB "cityvisit": an address in Charlotte
            EvLine(where != null ? "SEE IT AT  " + where : "You buy it at the seller's, in person.", 20, rx, ny, rw, 24f, where != null ? Color.white : EvSilver, TextAnchor.MiddleLeft, where != null, null, 0.9f);
            if (full) { ny += 24f; EvLine("YOUR GARAGE IS FULL (" + Room.GarageSlots(S) + "): SELL ONE FIRST", 20, rx, ny, rw, 24f, MenuKit.Bad, TextAnchor.MiddleLeft, true, null, 0.86f); }
            if (listing.problem.Length > 0)
            {
                float hh = 58f;
                ny += hh + 4f;
                CdPanel("Problem", rx, ny, rw, hh, new Color(0.30f, 0.10f, 0.09f, 1f));
                EvLine("THE SELLER SAYS: " + Viewings.AdSays(listing).ToUpperInvariant(), 20, rx + 14f, ny - 4f, rw - 28f, 26f, Color.white);
                EvLine(listing.shell ? "THEY DO NOT KNOW WHY. WORTH ABOUT " + MenuKit.Money(Shells.Done(spec, listing.odoMiles)) + " FINISHED" : "PRICED 45% UNDER BOOK, YOU FIX IT", 20, rx + 14f, ny - 29f, rw - 28f, 24f, EvSilver, TextAnchor.MiddleLeft, false, null, 0.86f);
            }

            // ---- the figures ----
            var facts = new List<(string k, string v)> { ("MILES", listing.odoMiles.ToString("N0")), ("CONDITION", listing.cond + " OF 100") };
            if (spec != null)
            {
                string boost = spec.IsTurbo ? "TURBO" : spec.IsSupercharged ? "SUPERCHARGED" : "NATURALLY ASPIRATED";
                facts.Add(("POWER", CarSpec.ToHp(spec.hp) + " HP" + (spec.IsBuiltToTune ? "" : ", BUILDS TO " + CarSpec.ToHp(spec.builtHp))));
                facts.Add(("WEIGHT", Upgrades.WeightText(spec.kg).ToUpperInvariant()));
                facts.Add(("TOP SPEED", Mathf.RoundToInt(SpeedUnits.FromKmh(spec.topSpeedMps * 3.6f)) + " " + SpeedUnits.Label));
                facts.Add(("DRIVE", spec.drv + "  ·  " + DriveSide.Label(spec.id).ToUpperInvariant() + "  ·  " + spec.gears + " GEARS"));
                facts.Add(("ENGINE", ((spec.dispCc > 0 ? spec.dispCc + "CC  " : "") + (spec.eType ?? "") + "  " + boost).ToUpperInvariant()));
                facts.Add(("YEAR", spec.modelYear.ToString()));
            }
            float fh = ry - ny - G;
            if ((fh - 10f) / facts.Count < 24f)   // a phone or a 21:9 screen with both notices under the table: the rows touched each other
            {
                facts.RemoveAll(f => f.k == "YEAR");   // (it is in the name over the picture)
                facts.RemoveAt(1);
                facts[0] = ("MILES", listing.odoMiles.ToString("N0") + "  ·  CONDITION " + listing.cond + " OF 100");
            }
            float lh = Mathf.Min((fh - 10f) / facts.Count, 38f);
            CdPanel("Facts", rx, ry, rw, lh * facts.Count + 10f);
            ry -= 5f;
            for (int i = 0; i < facts.Count; i++, ry -= lh)
            {
                if (i > 0) CdRule(rx + 14f, ry, rw - 28f);
                EvLine(facts[i].k, 20, rx + 16f, ry, rw * 0.3f, lh, EvSilver, TextAnchor.MiddleLeft, false, null, 0.86f);
                EvLine(facts[i].v, 20, rx + rw * 0.3f + 16f, ry, rw * 0.7f - 32f, lh, Color.white, TextAnchor.MiddleRight, true, null, 0.86f);
            }
        }

        void BuildClaimCards(OwnedCar car, CarFault f, FaultCatalog.Venue v)
        {
            const float G = 12f;
            StripName("INSURANCE");
            var q = FaultCatalog.GetQuote(S, car, f, v);
            var pay = Insurance.RepairPay(S, car, q.price, f.hitId);
            int add = Insurance.PointsIfFiled(S, car, f.hitId, pay.insurerPaid);
            int now = Insurance.MonthlyTotal(S), after = Insurance.MonthlyTotal(S, add);
            string shop = CarWhere.ShopNameOf((int)v);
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
            }, "Btn_CLAIM_FILE", "FILE A CLAIM", canClaim, MenuKit.Accent, BookIt(car, () =>
            {
                string err = Insurance.OrderRepairOnClaim(S, car, f, v);
                tab = claimBack;
                Booked(err, f.label + " booked on a claim");
            }));
            Way(1, "YOU PAY IT", "cash", q.price, new List<(string, string, Color)>
            {
                ("THE INSURER PAYS", "NOTHING", Color.white),
                ("YOUR RECORD", "NO NEW POINTS", MenuKit.Good),
                ("INSURANCE A MONTH", MenuKit.Money(now) + ", THE SAME", Color.white),
            }, "Btn_CLAIM_PAY", "PAY IT YOURSELF", canPay, new Color(0.20f, 0.36f, 0.55f, 1f), BookIt(car, () =>
            {
                string err = LifeRules.OrderRepair(S, car, f, v);
                tab = claimBack;
                Booked(err, f.label + " booked");
            }));
            y -= h + G;
            CdPara(null, pay.note + " Points stay for three years and raise the premium on every car you insure: a small repair can cost less paid yourself.",
                ColL + 4f, y, ColW - 8f, EvSilver);
        }

        /// <summary>OPTIONS for a career without DEBUG: the settings, the test switch, a new career.</summary>
        void BuildOptionsCards()
        {
            const float G = 12f;
            StripName("OPTIONS");
            float y = PersonPageOn ? PersonCard(CdTop) : CdTop, h = Mathf.Min(y - CdFloor, 250f), w0 = Mathf.Round(ColW * 0.44f), w = (ColW - w0 - 2f * G) * 0.5f;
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

        /// <summary>
        /// STORED PARTS: every spare as a tile (the shelf holds twenty: they fit), the chosen one beside them with what it
        /// gives, where it came from, who can take it, FIT and SCRAP. It was a list of four a screen.
        /// </summary>
        void BuildStoredPartsCards()
        {
            const float G = 8f;
            StripName("STORED PARTS");
            StripExit();
            int n = S.partsShelf != null ? S.partsShelf.Count : 0;
            float y = CdTop;
            if (n == 0)
            {
                CdPanel("NoSpares", ColL, y, ColW, 130f);
                CdGlyph(body, "wrench", ColL + 20f, y - 35f, 60f, MenuKit.Accent);
                EvLine("NOTHING ON THE SHELF", 28, ColL + 100f, y - 20f, ColW - 120f, 36f, Color.white);
                CdPara(null, "At the salvage yard, KEEP AS A SPARE puts a part here. It fits any car it suits, now or after you buy the car. Room for " + Spares.Capacity + ".",
                    ColL + 100f, y - 62f, ColW - 130f, EvSilver);
                return;
            }
            var list = new List<SparePart>(S.partsShelf);
            list.Sort((a, b) =>
            {
                int k = string.CompareOrdinal(Spares.KindWord(a), Spares.KindWord(b));
                return k != 0 ? k : b.grade.CompareTo(a.grade);
            });
            var pick = list.Find(p => p.id == sparePickId) ?? list[0];

            float gap = 14f, lw = Mathf.Round((ColW - gap) * 0.62f), rx = ColL + lw + gap, rw = ColW - gap - lw;
            EvLine(n + " OF " + Spares.Capacity + " PLACES  ·  PRESS A PART", 20, ColL + 2f, y, lw, 26f, MenuKit.Accent);
            float top = y - 30f, room = top - CdFloor;
            int cols = lw < 460f ? 1 : 2;   // (beside the garage's shelf the page is narrow)
            while (cols < 4 && (room + G) / Mathf.CeilToInt(n / (float)cols) - G < 46f) cols++;
            int rows = Mathf.CeilToInt(n / (float)cols);
            float w = (lw - (cols - 1) * G) / cols, h = Mathf.Min((room + G) / rows - G, 66f);
            for (int i = 0; i < n; i++)
            {
                var p = list[i];
                bool on = p == pick;
                var b = CdButton("Btn_spare_" + p.id, ColL + (i % cols) * (w + G), top - (i / cols) * (h + G), w, h, on ? new Color(0.34f, 0.26f, 0.09f, 1f) : CdPressBg,
                    () => { sparePickId = p.id; spareSellArmed = ""; Rebuild(); });
                int takers = Spares.CarsThatTakeIt(S, p).Count;
                string says = w < 220f ? takers.ToString() : takers == 0 ? "NO CAR" : takers + (takers == 1 ? " CAR" : " CARS");
                float pw = CdPillW(says), l = -w * 0.5f;
                CdPill(b.transform, says, l + w - 10f, -(h - 26f) * 0.5f, takers > 0 ? StGoodBg : StNoneBg, 26f);
                EvRound(b.transform, "Grade", l + 10f, -(h - 26f) * 0.5f, 8f, 26f, GradeInk(p.grade), 4f);
                EvLine(Shown.Of(p.label), 22, l + 28f, 0f, w - pw - 50f, h, Color.white, TextAnchor.MiddleLeft, true, b.transform);
            }

            // ---- the chosen one ----
            float ph = y - CdFloor;
            CdPanel("Spare", rx, y, rw, ph);
            float ty = y - 14f, tx = rx + 18f, tw = rw - 36f, bh = CdTight ? 52f : 60f;
            EvLine(Shown.Of(pick.label), 28, tx, ty, tw, 36f, Color.white);
            ty -= 42f;
            string grade = Junkyard.GradeWord(pick.grade);
            float gw = CdPillW(grade);
            EvRound(body, "GradeTile", tx, ty, gw, 28f, new Color(0.05f, 0.05f, 0.05f, 1f), 14f);
            EvLine(grade, 20, tx, ty, gw, 28f, GradeInk(pick.grade), TextAnchor.MiddleCenter);
            EvLine("PAID " + MenuKit.Money(pick.paid), 22, tx + gw + 14f, ty, tw - gw - 14f, 28f, EvSilver, TextAnchor.MiddleRight);
            ty -= 40f;
            bool slim = tw < 340f; string now = slim ? "NOW" : "TAKES IT NOW";
            void Row(string k, string v, Color ink)
            {
                CdRule(tx, ty, tw);
                EvLine(k, 20, tx, ty, tw * 0.24f, 34f, EvSilver, TextAnchor.MiddleLeft, false, null, 0.86f);
                EvLine(v, 20, tx + tw * 0.26f, ty, tw * 0.74f, 34f, ink, TextAnchor.MiddleRight, true, null, 0.86f);
                ty -= 34f;
            }
            Row("FITS", Spares.FitsLine(pick).Replace("FITS ", ""), Color.white);
            Row("FROM", pick.donorName.ToUpperInvariant() + (slim ? "" : ", " + LifeRules.DateLabel(pick.dayPulled)), Color.white);
            var can = Spares.CarsThatTakeIt(S, pick);
            float foot = y - ph + 2f * bh + 26f;
            if (can.Count == 0) Row(now, slim ? "NONE OF YOUR CARS" : "NONE OF YOUR CARS: IT KEEPS", MenuKit.Accent);
            for (int i = 0; i < can.Count; i++)
            {
                bool more = i + 1 < can.Count && ty - 68f < foot;
                if (ty - 34f < foot) break;
                var plan = Spares.Plan(S, can[i], pick, false, Spares.Use.Auto, null, gates: false);
                Row(i == 0 ? now : "", more ? "+ " + (can.Count - i) + " MORE OF YOUR CARS" : LifeRules.ShortName(can[i]).ToUpperInvariant() + " - " + plan.what.ToUpperInvariant(), MenuKit.Good);
                if (more) break;
            }
            CdAction("Btn_fit_" + pick.id, "INSTALL ON A CAR", null, rx + 12f, y - ph + 2f * bh + 20f, rw - 24f, bh, can.Count > 0 ? MenuKit.Accent : CdPressBg,
                () => { sparePickId = pick.id; spareSellArmed = ""; tab = "partfit"; Rebuild(); }, "car", 24);
            bool armed = spareSellArmed == pick.id;
            CdAction("Btn_sell_" + pick.id, armed ? "PRESS AGAIN: SCRAP IT FOR " + MenuKit.Money(Spares.ScrapValue(pick)) : "SELL FOR SCRAP  " + MenuKit.Money(Spares.ScrapValue(pick)), null,
                rx + 12f, y - ph + bh + 12f, rw - 24f, bh, armed ? StBadBg : CdPressBg, () =>
                {
                    if (spareSellArmed != pick.id) { spareSellArmed = pick.id; Rebuild(); return; }
                    spareSellArmed = "";
                    int got = Spares.SellForScrap(S, pick);
                    LifeSimManager.Save();
                    Rebuild();
                    Toast("scrapped " + Shown.Of(pick.label).ToLowerInvariant() + " for " + MenuKit.Money(got));
                }, null, 22);
        }

        /// <summary>WHICH CAR GETS THE SPARE: every car on one screen, two or three across, the ones that take it first; a press puts
        /// it on. (The list before had one car to a page on a 21:9 screen, eight pages for eight cars.)</summary>
        void BuildPartFitCards()
        {
            const float G = 10f, H = 72f;
            var p = Spares.Find(S, sparePickId);
            if (p == null) { tab = "parts"; Rebuild(); return; }
            StripName("INSTALL A SPARE");
            StripExit();
            float y = CdTop, x = ColL, w = ColW;
            int risk = Junkyard.FaultRisk(p.grade);
            CdPanel("Part", x, y, w, H);
            CdIcon(null, "wrench", x + 14f, y - 10f, 52f, GradeInk(p.grade), EvInk);
            float pw = CdPill(null, Junkyard.GradeWord(p.grade), x + w - 16f, y - 22f, StNoneBg);
            EvLine(Shown.Of(p.label) + ": PRESS A CAR", 28, x + 82f, y - 6f, w - 110f - pw, 36f, MenuKit.Accent);
            EvLine((risk > 0 ? risk + "% IT BRINGS A FAULT WITH IT  ·  " : "") + "FREE AT HOME, IT TAKES THE DAYS AND THE SKILL  ·  A MECHANIC PUTS IT ON FOR LABOR ONLY", 20,
                x + 82f, y - 41f, w - 110f - pw, 24f, EvSilver, TextAnchor.MiddleLeft, false, null, 0.90f);
            y -= H + CdGap;

            var cars = S.cars.FindAll(c => c != null);
            if (cars.Count == 0)
            {
                CdPanel("NoCars", x, y, w, 90f);
                EvLine("NO CAR TO PUT IT ON. IT KEEPS ON THE SHELF.", 24, x + 20f, y, w - 40f, 90f, Color.white);
                return;
            }
            var plans = new Dictionary<OwnedCar, Spares.FitPlan>();
            foreach (var c in cars) plans[c] = Spares.Plan(S, c, p, false);
            var order = cars.FindAll(c => plans[c].ok);
            order.AddRange(cars.FindAll(c => !plans[c].ok));
            int n = order.Count, cols = n > 8 ? 3 : n > 2 ? 2 : 1, rows = Mathf.CeilToInt(n / (float)cols);
            float cw = cols == 1 ? Mathf.Min(w, 900f) : (w - (cols - 1) * G) / cols, ch = Mathf.Clamp((y - CdFloor - (rows - 1) * G) / rows, 66f, 96f);
            for (int i = 0; i < n; i++)
            {
                var car = order[i];
                var plan = plans[car];
                var b = CdButton("Btn_pick_" + car.id, x + (i % cols) * (cw + G), y - (i / cols) * (ch + G), cw, ch, plan.ok ? CdPressBg : new Color(0.13f, 0.13f, 0.135f, 1f),
                    !plan.ok ? null : (UnityEngine.Events.UnityAction)(() =>
                    {
                        var pick = Spares.Find(S, sparePickId);
                        string label = pick != null ? Shown.Of(pick.label) : "it";
                        int days = Spares.Plan(S, car, pick, false).days;
                        string err = Spares.Fit(S, car, pick, false);
                        LifeSimManager.Save();
                        tab = "parts";
                        Rebuild();
                        Toast(err ?? (label.ToLowerInvariant() + " going onto your " + PhoneTalk.CarWord(car) + ", " + days + "d"));
                    }));
                float l = -cw * 0.5f, cy = -(ch - 58f) * 0.5f, right = l + cw - 14f, tx = l + 74f;
                CarSwatch(b.transform, "CarPaint", l + 14f, -(ch - 30f) * 0.5f, 46f, 30f, PaintOf(CarCatalog.Get(car), car), 7f);
                float dw = CdPill(b.transform, plan.ok ? plan.days == 1 ? "1 DAY" : plan.days + " DAYS" : "CAN'T", right, cy, plan.ok ? StGoodBg : StNoneBg, 28f, cw * 0.4f) + 10f;
                EvLine(car.displayName, 24, tx, cy, right - dw - tx, 30f, plan.ok ? Color.white : EvSilver, TextAnchor.MiddleLeft, true, b.transform);
                string says = plan.ok ? plan.what + (plan.skillReq > 0 ? "  ·  SKILL " + plan.skillReq : "") + (car.id == S.activeCar ? "  ·  YOU DRIVE THIS" : "") : plan.reason;
                EvLine((says ?? "").ToUpperInvariant(), 20, tx, cy - 32f, right - tx, 26f, plan.ok ? MenuKit.Good : MenuKit.Bad, TextAnchor.MiddleLeft, false, b.transform);
            }
        }
    }
}
