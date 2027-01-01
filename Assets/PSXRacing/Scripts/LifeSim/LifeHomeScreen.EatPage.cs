using UnityEngine;

namespace PSXRacing.LifeSim
{
    /// <summary>
    /// EAT and DRIVE on one screen each (MENUS-1222, the sweep): the meals in the house and the three grocery bags side by
    /// side; every car as a card, two or three across, so seven cars need no second page.
    /// </summary>
    public partial class LifeHomeScreen
    {
        void BuildEat()
        {
            float y = CdTop, x = ColL, w = ColW, room = CdTop - CdFloor;
            bool canEat = S.foodStock > 0 && !S.ateToday;
            // ---- the kitchen ----
            float h = Mathf.Clamp(room * 0.30f, 116f, 150f), rw = w * 0.36f, lw = w - rw - CdGap;
            CdPanel("Kitchen", x, y, lw, h);
            float d = 84f;
            CdIcon(null, "food", x + 16f, y - (h - d) * 0.5f, d, S.foodStock > 0 ? MenuKit.Accent : StBadBg, S.foodStock > 0 ? EvInk : Color.white);
            float tx = x + d + 34f, tw = lw - d - 50f, cy = y - (h - 94f) * 0.5f;
            float pw = CdPill(null, S.ateToday ? "EATEN TODAY" : "NOT EATEN TODAY", x + lw - 14f, cy, S.ateToday ? StGoodBg : StBadBg);
            CdName("IN THE HOUSE", tx, cy, tw - pw - 10f);
            EvLine(S.foodStock + (S.foodStock == 1 ? " MEAL" : " MEALS"), 36, tx, cy - 26f, tw, 42f, S.foodStock > 0 ? Color.white : MenuKit.Bad);
            string hungry = S.ateToday ? "HEALTH " + Mathf.RoundToInt(S.health) + " OF 100"
                : S.daysSinceEat <= 0 ? "A DAY WITHOUT FOOD COSTS HEALTH" : S.daysSinceEat + (S.daysSinceEat == 1 ? " DAY" : " DAYS") + " WITHOUT FOOD: IT COSTS MORE EVERY DAY";
            EvLine(hungry, 20, tx, cy - 68f, tw, 26f, EvSilver, TextAnchor.MiddleLeft, false);
            CdAction("Btn_EAT_A_MEAL", S.ateToday ? "EATEN" : "EAT A MEAL", S.ateToday ? "AGAIN TOMORROW" : S.foodStock > 0 ? "ONE A DAY KEEPS YOU GOING" : "BUY GROCERIES FIRST",
                x + lw + CdGap, y, rw, h, MenuKit.Accent, canEat ? (UnityEngine.Events.UnityAction)(() =>
                {
                    Toast(LifeRules.EatMeal(S, S.lastMealTier == "" ? "regular" : S.lastMealTier));
                    LifeSimManager.Save(); Rebuild();
                }) : null, null, 32);
            y -= h + CdGap;

            // ---- the groceries ----
            CdName("GROCERIES", x, y, w * 0.4f);
            y -= 30f;
            const float G = 10f, Foot = 52f;
            var all = LifeRules.Groceries;
            float cw = (w - (all.Length - 1) * G) / all.Length, ch = Mathf.Min(y - CdFloor - Foot, 220f);
            for (int i = 0; i < all.Length; i++)
            {
                var g = all[i];
                bool afford = S.money >= g.cost;
                float cx = x + i * (cw + G), l = -cw * 0.5f, block = 118f;
                var b = CdButton("Btn_BUY_" + g.tier.ToUpperInvariant(), cx, y, cw, ch, afford ? CdPressBg : new Color(0.13f, 0.13f, 0.135f, 1f),
                    afford ? (UnityEngine.Events.UnityAction)(() =>
                    {
                        S.money -= g.cost;
                        S.foodStock += g.meals;
                        S.lastMealTier = g.tier;
                        LifeSimManager.Save(); Rebuild();
                    }) : null);
                float ty = -Mathf.Max(8f, (ch - block) * 0.5f);
                EvLine(g.tier.ToUpperInvariant(), 26, l + 18f, ty, cw * 0.55f, 32f, afford ? Color.white : MenuKit.Dim, TextAnchor.MiddleLeft, true, b.transform);
                EvLine(MenuKit.Money(g.cost), 34, l + cw * 0.55f, ty + 2f, cw * 0.45f - 18f, 36f, afford ? MenuKit.Accent : MenuKit.Bad, TextAnchor.MiddleRight, true, b.transform);
                EvLine("+ " + g.meals + " MEALS", 24, l + 18f, ty - 40f, cw - 36f, 30f, Color.white, TextAnchor.MiddleLeft, true, b.transform);
                int up = g.tier == "premium" ? 2 : g.tier == "junk" ? -1 : 1;
                string says = !afford ? "NOT ENOUGH MONEY" : (up > 0 ? "+" : "") + up + " HEALTH A DAY";
                CdPill(b.transform, says, l + 18f + CdPillW(says), ty - 80f, !afford ? StNoneBg : up > 0 ? StGoodBg : StBadBg, 28f, cw - 36f);
            }
            y -= ch + 8f;
            CdPara(null, "You can eat out, too: the " + PSXRacing.OnFoot.StationBrand.Name + " at the pumps, STACK BURGER drive-thrus and SLICE HOUSE pizzerias around Charlotte and Emerald Isle.",
                x, Mathf.Max(y, CdFloor + Foot - 2f), w, MenuKit.Dim);
        }

        /// <summary>
        /// WHICH CAR - the only question the house asks about a drive (MENUS-1222: as cards, all of them on one screen).
        /// A press takes the car and goes. Every owned car is drawn, not just the drivable ones: "your other car is at the
        /// paint shop until Thursday" is the answer to "where is my car".
        /// </summary>
        void BuildDrive()
        {
            float y = CdTop, x = ColL, w = ColW;
            int here = 0;
            foreach (var c in S.cars) if (CarWhere.Available(S, c)) here++;
            // ---- the shift that is on starts at Tony's, not on his drive (owner, 12-30) ----
            bool shift = ShiftAtCounter;
            if (shift) NowCard(ShiftNow(), x, ref y, w);
            // ---- what is waiting out there ----
            const float H = 72f;
            CdPanel("Out", x, y, w, H);
            CdIcon(null, "road", x + 14f, y - 10f, 52f, MenuKit.Accent, EvInk);
            string count = here + " OF " + S.cars.Count + " AT HOME";
            bool dyno = DynoShop.DueNow(S);
            float pw = dyno ? 250f : CdPill(null, count, x + w - 16f, y - 22f, here > 0 ? StGoodBg : StBadBg);
            if (dyno) CdAction("Btn_DYNO_PAGE", "GO TO THE DYNO", null, x + w - 10f - pw, y - 8f, pw, H - 16f, MenuKit.Accent, () => { tab = "dyno"; Rebuild(); }, null, 24);   // LifeHomeScreen.DynoShop.cs
            EvLine(shift ? "OR DRIVE OUT: PRESS A CAR AND GO" : "DRIVE: PRESS A CAR AND GO", 28, x + 82f, y - 6f, w - 110f - pw, 36f, MenuKit.Accent);
            EvLine(DriveLine(), 20, x + 82f, y - 41f, w - 110f - pw, 24f, DriveLineInk(), TextAnchor.MiddleLeft, false, null, 0.90f);
            y -= H + CdGap;
            if (S.cars.Count == 0)
            {
                CdPanel("NoCars", x, y, w, 90f);
                EvLine("NO CARS. THE CLASSIFIEDS ARE IN THE PAPER.", 24, x + 20f, y, w - 40f, 90f, Color.white);
                return;
            }
            const float G = 10f;
            int n = S.cars.Count, cols = n > 8 ? 3 : n > 2 ? 2 : 1, rows = Mathf.CeilToInt(n / (float)cols);
            while (cols < 3 && rows * (70f + G) - G > y - CdFloor) rows = Mathf.CeilToInt(n / (float)++cols);   // (the shift's card has taken some of the height)
            float cw = cols == 1 ? Mathf.Min(w, 900f) : (w - (cols - 1) * G) / cols, ch = Mathf.Clamp((y - CdFloor - (rows - 1) * G) / rows, 70f, 96f);
            for (int i = 0; i < n; i++)
                DriveCard(S.cars[i], x + (i % cols) * (cw + G), y - (i / cols) * (ch + G), cw, ch);
        }

        /// <summary>ALL MY CARS as cards (two or three across, every car on one screen); a press opens the car's page.</summary>
        /// <summary>"ROOM FOR 2 MORE", "NO ROOM FOR MORE".</summary>
        string RoomWords()
        {
            int free = Room.GarageSlots(S) - S.cars.Count;
            return free > 0 ? "ROOM FOR " + free + " MORE" : "NO ROOM FOR MORE";
        }

        void BuildGarageCards()
        {
            const float G = 10f;
            float y = CdTop, dw = S.debugMode ? 300f : 0f, bw = 200f;
            // (MY CARS is one of the tabs, so there is no BACK over the page: the way back to the stage is here)
            MenuKit.Button(body, "<  " + GarageWordTab, new Vector2(0.5f, 1f), new Vector2(MenuKit.ColLeft(ColL, bw), y), new Vector2(bw, 40f),
                () => { garageList = false; Rebuild(); }, 17, GoBg).gameObject.name = "Btn_GARAGE_STAGE";
            int here = 0, faults = 0;
            foreach (var c in S.cars) { if (CarWhere.Available(S, c)) here++; faults += KnownFaults(c); }
            EvLine(S.cars.Count + (S.cars.Count == 1 ? " CAR" : " CARS") + ", " + here + " AT HOME  ·  " + RoomWords() +
                   (faults > 0 ? "  ·  " + faults + (faults == 1 ? " KNOWN FAULT" : " KNOWN FAULTS") : ""), 22, ColL + bw + 18f, y, ColW - bw - dw - 40f, 40f, EvSilver);
            if (S.debugMode)
                MenuKit.Button(body, "DEBUG — ADD ANY CAR", new Vector2(0.5f, 1f), new Vector2(MenuKit.ColRight(ColR, 300f), y), new Vector2(300f, 40f),
                    () => { tab = "debugcars"; debugCarPage = 0; Rebuild(); }, 15, new Color(0.26f, 0.14f, 0.34f, 1f));
            y -= 48f;
            int n = S.cars.Count, cols = n <= 3 ? 1 : 2, rows;
            while (true)
            {
                rows = Mathf.CeilToInt(n / (float)cols);
                if (cols >= 3 || (y - CdFloor + G) / rows - G >= 74f) break;
                cols++;
            }
            float cw = cols == 1 ? Mathf.Min(ColW, 900f) : (ColW - (cols - 1) * G) / cols, ch = Mathf.Clamp((y - CdFloor + G) / rows - G, 66f, 104f);
            for (int i = 0; i < n; i++)
            {
                var car = S.cars[i];
                DriveCard(car, ColL + (i % cols) * (cw + G), y - (i / cols) * (ch + G), cw, ch, () => { garageCarId = car.id; tab = "carmenu"; Rebuild(); });
            }
        }

        void DriveCard(OwnedCar car, float x, float y, float w, float h, UnityEngine.Events.UnityAction open = null)
        {
            // DRY IS A REFUSAL HERE, not at the line: every road from there wants fuel too (CarStays).
            string no = open != null ? null : CarStays(car);
            bool mine = car.id == S.activeCar, away = CarWhere.Away(S, car);
            var b = CdButton("Btn_CAR_" + car.id, x, y, w, h, no != null ? new Color(0.13f, 0.13f, 0.135f, 1f) : mine ? new Color(0.34f, 0.26f, 0.09f, 1f) : CdPressBg,
                no != null ? null : open ?? (UnityEngine.Events.UnityAction)(() =>
                {
                    S.activeCar = car.id;
                    LifeSimManager.Save();
                    StartTown();
                }));
            var spec = CarCatalog.Get(car);
            float l = -w * 0.5f, cy = -(h - 58f) * 0.5f;
            CarSwatch(b.transform, "CarPaint", l + 14f, -(h - 30f) * 0.5f, 46f, 30f, PaintOf(spec, car), 7f);
            string word = away ? CarWhere.ReadyLabel(S, car).ToUpperInvariant() : no ?? (mine ? open != null ? "YOU DRIVE THIS" : "LAST DRIVEN" : null);
            float right = l + w - 14f, tx = l + 74f;
            float pw = 0f;
            if (!string.IsNullOrEmpty(word)) pw = CdPill(b.transform, word, right, cy - 30f, no != null || away ? StBadBg : StGoodBg, 28f, w * 0.5f) + 10f;
            float worst = Mathf.Min(Mathf.Min(car.engine, car.tires), Mathf.Min(car.carHP, car.paint));
            string cond = S.debugMode ? Mathf.RoundToInt(worst) + "%" : LifeRules.ConditionLabel(worst).ToUpperInvariant();
            int known = KnownFaults(car);
            if (known > 0) cond = known + (known == 1 ? " KNOWN FAULT" : " KNOWN FAULTS");
            float condW = Mathf.Ceil(EvTextW(cond, 20, true) * EvSq) + 8f;
            EvLine(cond, 20, right - condW, cy, condW, 30f, known > 0 ? MenuKit.Bad : worst > 60f ? MenuKit.Good : worst > 30f ? MenuKit.Accent : MenuKit.Bad, TextAnchor.MiddleRight, true, b.transform);
            EvLine(car.displayName, 24, tx, cy, right - condW - 10f - tx, 30f, no != null ? EvSilver : Color.white, TextAnchor.MiddleLeft, true, b.transform);
            string at = open != null ? CarWhere.Label(CarWhere.PlaceOf(S, car)) + "  ·  " : "", tank = "FUEL " + Mathf.RoundToInt(car.fuel) + "%",
                   hp = spec != null ? CarSpec.ToHp(Upgrades.EffectiveHp(car, spec)) + " HP  ·  " : "", odo = open != null ? car.odoMiles.ToString("N0") + " MI  ·  " : "";
            string facts = away ? "AT " + CarWhere.ShopName(CarWhere.PlaceOf(S, car))
                : EvFit(right - pw - tx, 20, false, at + (spec != null ? DrvSide(spec, car) + "  ·  " : "") + hp + odo + tank, at + hp + tank, at + tank, tank);
            EvLine(facts, 20, tx, cy - 32f, right - pw - tx, 26f, car.fuel <= DriveFuelPct && !away ? MenuKit.Bad : EvSilver, TextAnchor.MiddleLeft, false, b.transform);
        }
    }
}
