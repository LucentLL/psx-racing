using UnityEngine;

namespace PSXRacing.LifeSim
{
    /// <summary>
    /// MENUS-1222, the sweep: a car's own page was two screens for every car, the second one a list of seven bars. On a
    /// wide canvas the bars stand under the figures beside the stage, one line under the buttons says the rest, and only
    /// a car with something to repair has a second screen: its faults, with their prices.
    /// </summary>
    public partial class LifeHomeScreen
    {
        /// <summary>An engine to replace: the one thing that still needs a second screen (its jobs, and how it died). Known faults are a door to REPAIRS.</summary>
        static bool CarHasWork(OwnedCar car) => car.engineBlown || LifeRules.EngineJobOffered(car);

        /// <summary>What the stage leaves under itself: the two rows of buttons, and the line or the pager.</summary>
        static float CarMenuReserve(OwnedCar car) => 104f + (CarHasWork(car) || !CarMenuWide ? PagerFoot - 4f : KnownFaults(car) > 0 ? 46f : 34f);

        static bool CarMenuWide => HomeMenu.On && Showroom.On && Showroom.BandBeside(ColW, BodyH);

        /// <summary>Over the stage, on the left: where the car is, and its miles.</summary>
        string CarMenuTag(OwnedCar car, out Color ink)
        {
            var place = CarWhere.PlaceOf(S, car);
            bool away = CarWhere.Away(S, car), driving = car.id == S.activeCar;
            ink = away ? MenuKit.Bad : driving ? MenuKit.Good : PlaceColor(place);
            return CarWhere.Label(place) + (away ? "  ·  " + CarWhere.ReadyLabel(S, car) : driving ? "  ·  YOUR DRIVE" : "  ·  PARKED") +
                   "  ·  " + car.odoMiles.ToString("N0") + " MI";
        }

        /// <summary>How the car is, in the column beside the stage. False = no such column on this canvas.</summary>
        bool CarMenuSide(OwnedCar car)
        {
            var free = Showroom.SideFree;   // x, top, width, height
            if (!CarMenuWide || free.width < 200f || free.height < 96f) return false;
            // A phone's short column: six bars and nothing else. The faults are on the button under the stage, a low
            // coolant tank in the line there, and a debug career's bench beside them.
            bool shortOne = free.height < 154f;
            float x = free.x, w = free.width, y = free.y - (shortOne ? 0f : 4f), room = free.height - (shortOne ? 0f : 4f);
            const float PillH = 26f;
            int known = KnownFaults(car);
            bool bench = S.debugMode && !shortOne;
            float bars = room - (shortOne ? 0f : PillH + 6f) - (bench ? 32f : 0f), pitch = Mathf.Clamp(bars / (shortOne ? 6f : 7f), shortOne ? 16f : 17f, 25f);
            void Bar(string label, float value, bool exact = false, CarBars.Part? part = null, string word = null)
            {
                float at = y;
                CompactBar(label, value, x, w, ref at, exact, part != null && CarBars.Fault(car, part.Value), word);
                y -= pitch;
            }
            if (car.engineBlown)
            {
                EvLine("ENGINE", 18, x, y, 98f, 20f, MenuKit.Dim, TextAnchor.MiddleLeft, false);
                EvLine("DESTROYED", 18, x + 98f, y, w - 98f, 20f, MenuKit.Bad);
                y -= pitch;
            }
            else Bar("ENGINE", car.engine, false, CarBars.Part.Engine);
            Bar("COOLING", CarBars.Cooling(car), false, CarBars.Part.Cooling);
            Bar("TIRES", car.tires, false, CarBars.Part.Tires);
            Bar("BODY", car.carHP, false, CarBars.Part.Body);
            Bar("PAINT", car.paint, false, CarBars.Part.Paint);
            if (!shortOne) Bar("COOLANT", car.coolant, false, null, CarBars.LevelWord(car.coolant));
            Bar("FUEL", car.fuel, true);
            if (shortOne) return true;
            y -= 4f;
            string says = known > 0 ? known + (known == 1 ? " KNOWN FAULT" : " KNOWN FAULTS") : "NO KNOWN FAULTS";
            CdPill(null, says, x + CdPillW(says), y, known > 0 ? StBadBg : StNoneBg, PillH);
            y -= PillH + 6f;
            // a debug career's bench: it stands with the car it is about
            if (bench)
            {
                var captured = car;
                bool under = y - 26f >= free.y - free.height - 1f;
                float bw = under ? Mathf.Min(200f, w) : Mathf.Max(80f, w - CdPillW(says) - 8f);
                MenuKit.FitOneLine(MenuKit.Button(body, BenchCaption, new Vector2(0.5f, 1f), new Vector2(MenuKit.ColLeft(under ? x : x + w - bw, bw), under ? y : y + PillH + 6f),
                    new Vector2(bw, 26f), () => OpenBench(captured), 14, new Color(0.26f, 0.14f, 0.34f, 1f)).GetComponentInChildren<UnityEngine.UI.Text>(), bw - 10f);
            }
            return true;
        }

        /// <summary>One line under the buttons, and the page is done: the known faults as the door to REPAIRS, what is under way, the fuel.</summary>
        bool CarMenuLine(OwnedCar car, ref float y, bool away)
        {
            if (CarHasWork(car)) return false;
            var bits = new System.Collections.Generic.List<string>();
            int known = KnownFaults(car);
            float left = 0f, lineH = known > 0 ? 40f : 28f;
            if (known > 0)
            {
                left = Mathf.Min(560f, ColW * 0.45f);
                CdAction("Btn_REPAIRS", "REPAIR WHAT IS WRONG  ·  " + known + (known == 1 ? " KNOWN FAULT" : " KNOWN FAULTS"), null, ColL, y + 4f, left, 40f, StBadBg,
                    () => OpenRepairs(car, "carmenu"), null, 22);
                left += 14f;
            }
            if (S.debugMode && Showroom.SideFree.height < 154f)   // (the bench, where the column beside the stage is too short for it)
            {
                var captured = car;
                MenuKit.Button(body, BenchCaption, new Vector2(0.5f, 1f), new Vector2(MenuKit.ColLeft(ColL + left, 170f), y + 4f), new Vector2(170f, lineH), () => OpenBench(captured), 14,
                    new Color(0.26f, 0.14f, 0.34f, 1f));
                left += 184f;
            }
            Color ink = EvSilver;
            int jobs = 0;
            foreach (var p in S.pendingParts)
            {
                if (p == null || p.carId != car.id) continue;
                if (jobs++ > 0) continue;
                bits.Add((p.venue > CarWhere.VenueDiy ? "AT " + CarWhere.ShopNameOf(p.venue) : "IN YOUR GARAGE") + ": " + Shown.Of(p.label).ToUpperInvariant() +
                         ", READY " + CarWhere.WhenLabel(S, p.readyDay, p.readySlot));
                ink = MenuKit.Accent;
            }
            if (jobs > 1) bits.Add("+ " + (jobs - 1) + " MORE");
            if (jobs == 0 && known == 0) bits.Add("ONLY AN INSPECTION FINDS FAULTS");
            if (car.coolant < CoolingModel.CoolantLowPct) { bits.Add("THE OVERFLOW TANK READS LOW"); ink = MenuKit.Accent; }
            else if (!CarBars.Fault(car, CarBars.Part.Cooling) && CarBars.Cooling(car) <= 70f) bits.Add("THE COOLING IS TIRED");
            var fuel = FuelProfile.For(car);
            bits.Add("FUEL FOR ABOUT " + SpeedUnits.Distance(fuel.RangeKm(FuelModel.RacePaceLoad) * car.fuel * 10f, "0").ToUpperInvariant() + ", DRIVEN HARD");
            int spares = SparesThatFit(car);
            if (spares > 0) bits.Add(spares + (spares == 1 ? " PART" : " PARTS") + " ON YOUR SHELF FIT IT");
            float bw = 0f;
            if (car.coolant < 99.5f)
            {
                bw = Mathf.Min(300f, ColW * 0.3f);
                bool can = S.money >= CoolingModel.CoolantTopUpCost;
                var b = MenuKit.Button(body, "TOP UP COOLANT  " + MenuKit.Money(CoolingModel.CoolantTopUpCost), new Vector2(0.5f, 1f),
                    new Vector2(MenuKit.ColLeft(ColR - bw, bw), y + 4f), new Vector2(bw, Mathf.Max(32f, lineH)), can ? (UnityEngine.Events.UnityAction)(() =>
                    {
                        string err = LifeRules.TopUpCoolant(S, car);
                        LifeSimManager.Save(); Rebuild();
                        Toast(err ?? "COOLANT TOPPED UP");
                    }) : null, 15, can ? (Color?)null : MenuKit.BtnBgDisabled);
                b.gameObject.name = "Btn_TOP_UP_COOLANT";
                bw += 14f;
            }
            // (what does not fit beside the buttons is left out from the end, never squeezed to nothing)
            float tw = ColW - bw - left - 4f;
            while (bits.Count > 1 && EvTextW(string.Join("  ·  ", bits.ToArray()), 20, false) * 0.7f > tw) bits.RemoveAt(bits.Count - 1);
            if (tw > 120f && bits.Count > 0) EvLine(string.Join("  ·  ", bits.ToArray()), 20, ColL + left + 2f, y + 4f, tw, lineH, ink, TextAnchor.MiddleLeft, false);
            y -= lineH + 2f;
            return true;
        }

        int SparesThatFit(OwnedCar car)
        {
            if (S.partsShelf == null) return 0;
            int fit = 0;
            foreach (var p in S.partsShelf) if (Spares.Plan(S, car, p, false, Spares.Use.Auto, null, gates: false).ok) fit++;
            return fit;
        }

        // =================== the dealer: the trade-in beside the stage ===================

        bool TradeInHere => Room.TradeInOn && !HomeCalls.ByTaxi(S) && S.ActiveCar != null && CarWhere.Available(S, S.ActiveCar);

        /// <summary>What the dealer's stage leaves under itself: a row for the trade-in where the column beside it is too short.</summary>
        float TradeInReserve() => TradeInHere && (CdTight || !Showroom.BandBeside(ColW, BodyH)) ? 70f : 10f;

        /// <summary>A line as it is, or broken at the space that leaves the shorter longest half, where it is wider than the room for it.</summary>
        static string[] TwoLines(string s, int size, bool bold, float w)
        {
            if (string.IsNullOrEmpty(s) || EvTextW(s, size, bold) <= w) return new[] { s };
            int cut = -1; float best = float.MaxValue;
            for (int i = s.IndexOf(' '); i > 0; i = s.IndexOf(' ', i + 1))
            {
                float m = Mathf.Max(EvTextW(s.Substring(0, i), size, bold), EvTextW(s.Substring(i + 1), size, bold));
                if (m < best) { best = m; cut = i; }
            }
            return cut < 0 ? new[] { s } : new[] { s.Substring(0, cut), s.Substring(cut + 1) };
        }

        /// <summary>The trade-in as a card in the free side column, or as one row under the stage. False: the house menu is off.</summary>
        bool TradeInCard(ref float y)
        {
            if (!HomeMenu.On) return false;
            if (!TradeInHere) return true;
            var car = S.ActiveCar;
            var free = Showroom.SideFree;
            bool side = free.width >= 240f && free.height >= 150f;
            bool asked = Room.Appraised(S, car);
            int owed = CarMarket.LoanPayoff(S, car.id);
            string says = !asked ? "THE APPRAISER TAKES IT AROUND THE BLOCK"
                : "CRESTLINE OFFERS " + MenuKit.Money(Room.QuoteToday(S, car)) + (owed > 0 ? ", YOU OWE " + MenuKit.Money(owed) : "") + ", TODAY";
            string label, name;
            System.Action act;
            string key = "sell:" + car.id;
            if (!asked)
            {
                label = "GET IT APPRAISED  ·  15 MIN"; name = "Btn_APPRAISE";
                act = () => { int q = Room.Appraise(S, car); LifeSimManager.Save(); Rebuild(); Toast("Crestline offers " + MenuKit.Money(q)); };
            }
            else
            {
                name = "Btn_SELL_TO_DEALER";
                string no = S.cars.Count > 1 ? Room.TradeInRefusal(S, car, false) : "YOUR ONLY CAR: TRADE IT ON ONE OF THESE";
                bool armed = armKey == key && no == null;
                label = no != null ? no.ToUpperInvariant() : (armed ? "SURE?  SELL IT, " : "SELL IT, ") + MenuKit.Money(Room.TradeInNet(S, car));
                act = no != null ? (System.Action)null : () =>
                {
                    if (armKey != key) { armKey = key; Rebuild(); return; }
                    armKey = null;
                    string sold = car.displayName, err = Room.TradeIn(S, car);
                    // The car on the forecourt is Crestline's now: the way out of this page is home, not back to it.
                    if (err == null) Town.TownReturn.Clear();
                    LifeSimManager.Save(); Rebuild();
                    Toast(err ?? ("sold the " + sold + " to Crestline"));
                };
            }
            // beside the stage: the letters at their own width, on two lines where one is too short, if the column has the room
            string[] nameL = { car.displayName }, saysL = { says };
            bool roomy = false;
            if (side)
            {
                nameL = TwoLines(car.displayName, 22, true, free.width - 72f); saysL = TwoLines(says, 20, false, free.width - 28f);
                roomy = 102f + nameL.Length * 26f + saysL.Length * 24f <= free.height;
            }
            float h = side ? (roomy ? 102f + nameL.Length * 26f + saysL.Length * 24f : 150f) : 58f, x = side ? free.x : ColL, w = side ? free.width : ColW, top = side ? free.y - free.height + h : y;
            CdPanel("TradeIn", x, top, w, h);
            var ink = asked ? MenuKit.Good : EvSilver;
            float bx, bw, by, bh, tx = x + 58f;
            CarSwatch(body, "CarPaint", x + 14f, top - (side ? 40f : 17f), 34f, 24f, PaintOf(CarCatalog.Get(car.specId), car), 6f);
            if (side)
            {
                CdName("TRADE-IN", x + 14f, top - 8f, w - 28f);
                if (roomy)
                {
                    float ly = top - 36f;
                    foreach (var l in nameL) { EvLine(l, 22, tx, ly, w - 72f, 28f, Color.white, squeeze: 1f); ly -= 26f; }
                    ly -= 4f;
                    foreach (var l in saysL) { EvLine(l, 20, x + 14f, ly, w - 28f, 24f, ink, TextAnchor.MiddleLeft, false, null, 1f); ly -= 24f; }
                }
                else
                {
                    EvLine(car.displayName, 22, tx, top - 36f, w - 72f, 30f, Color.white);
                    EvLine(says, 20, x + 14f, top - 68f, w - 28f, 24f, ink, TextAnchor.MiddleLeft, false, null, 0.86f);
                }
                bx = x + 8f; bw = w - 16f; bh = 46f; by = top - h + bh + 8f;
            }
            else
            {
                bw = w * 0.32f; bx = x + w - bw - 8f; bh = 42f; by = top - 8f;
                float tw = w - bw - 80f;
                EvLine("TRADE-IN  ·  " + car.displayName, 22, tx, top - 3f, tw, 28f, Color.white);
                EvLine(says, 20, tx, top - 30f, tw, 24f, ink, TextAnchor.MiddleLeft, false, null, 0.86f);
                y -= h + 8f;
            }
            CdAction(name, label, null, bx, by, bw, bh, armKey == key ? new Color(0.45f, 0.18f, 0.12f, 1f) : CdPressBg, act != null ? (UnityEngine.Events.UnityAction)(() => act()) : null, null, 22);
            return true;
        }

        // =================== the strip over a page: the way out of a shop, the page's name ===================

        UnityEngine.UI.Button tabOut;
        UnityEngine.UI.Text stripTitle;
        UnityEngine.UI.Text tabOutText;
        /// <summary>The page in hand is a shop's, with the car outside; stripCar: BACK leads out to it, so the button is its page.</summary>
        bool stripOut, stripCar;
        /// <summary>The page gave the strip its own name (cleared before every page).</summary>
        bool stripNamed;
        string stripSays;

        /// <summary>The page's name goes to the strip over it; false where there is no such strip (the page writes it itself).</summary>
        bool StripName(string name)
        {
            stripNamed = HomeMenu.On && !deviceLayout && stripTitle != null && System.Array.IndexOf(tabIds, tab) < 0;
            stripSays = stripNamed ? name : null;
            return stripNamed;
        }

        void StripBuild(Transform bar)
        {
            tabOut = MenuKit.Button(bar, "OUT TO THE CAR", new Vector2(0f, 0.5f), new Vector2(222f, 0f), new Vector2(230f, TabH - 14f),
                () =>
                {
                    // At the mechanic and the paint shop BACK is already the way out to the car: the second button is that car's page.
                    if (stripCar) { FlushSetup(); tab = "carmenu"; Rebuild(); }
                    else Town.TownReturn.Go();
                }, MenuKit.MinLabelSize, GoBg);
            tabOutText = tabOut.GetComponentInChildren<UnityEngine.UI.Text>();
            tabOut.gameObject.name = "Btn_OUT_TO_THE_CAR";
            stripTitle = MenuKit.Label(bar, "", 26, new Vector2(1f, 0.5f), new Vector2(OverOn ? -PhoneStripW - 14f : -32f, 0f), TextAnchor.MiddleRight, MenuKit.Accent, 420f, height: 40f, bold: true);
            tabOut.gameObject.SetActive(false);
        }

        /// <summary>
        /// A page's own rows of BACK and OUT TO THE CAR (ExitRow) are the strip's: BACK is there on every page below the
        /// tabs, and OUT TO THE CAR stands beside it, so neither costs a page its foot. False: the old menu, a device's screen.
        /// </summary>
        bool StripExit()
        {
            if (!HomeMenu.On || deviceLayout || tabBack == null || tabOut == null || System.Array.IndexOf(tabIds, tab) >= 0) return false;
            stripOut = Town.TownReturn.Pending;
            stripCar = stripOut && (tab == "service" || tab == "paint") && CarWhere.Available(S, S.ActiveCar);   // (GoBack's own rule)
            return true;
        }

        void StripMark(bool deep)
        {
            if (tabOut != null) tabOut.gameObject.SetActive(deep && stripOut);
            if (tabOutText != null) tabOutText.text = stripCar ? "THE CAR'S PAGE" : "OUT TO THE CAR";
            if (stripTitle != null)
                stripTitle.text = !deep || !HomeMenu.On ? "" : stripNamed ? stripSays : tab == "jobs" && jobView == "" ? "THE JOB" : tab == "bills" && billsView == "" ? "BILLS" : tab == "eat" ? "EAT" : "";
        }
    }
}
