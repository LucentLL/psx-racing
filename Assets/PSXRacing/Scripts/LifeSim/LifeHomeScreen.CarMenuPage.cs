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
        /// <summary>Something on this car asks for a decision (a fault to repair, an engine to replace).</summary>
        static bool CarHasWork(OwnedCar car) => KnownFaults(car) > 0 || car.engineBlown || LifeRules.EngineJobOffered(car);

        /// <summary>What the stage leaves under itself: the two rows of buttons, and the line or the pager.</summary>
        static float CarMenuReserve(OwnedCar car) => 104f + (CarHasWork(car) || !CarMenuWide ? PagerFoot - 4f : 32f);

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
            if (!CarMenuWide || free.width < 200f || free.height < 130f) return false;
            float x = free.x, w = free.width, y = free.y - 4f, room = free.height - 4f;
            const float PillH = 26f;
            int known = KnownFaults(car);
            bool bench = S.debugMode;
            float bars = room - PillH - 6f - (bench ? 32f : 0f), pitch = Mathf.Clamp(bars / 7f, 17f, 25f);
            void Bar(string label, float value, bool exact = false)
            {
                float at = y;
                CompactBar(label, value, x, w, ref at, exact);
                y -= pitch;
            }
            if (car.engineBlown)
            {
                EvLine("ENGINE", 18, x, y, 98f, 20f, MenuKit.Dim, TextAnchor.MiddleLeft, false);
                EvLine("DESTROYED", 18, x + 98f, y, w - 98f, 20f, MenuKit.Bad);
                y -= pitch;
            }
            else Bar("ENGINE", car.engine);
            Bar("COOLING", CoolingModel.Health(car));
            Bar("TIRES", car.tires);
            Bar("BODY", car.carHP);
            Bar("PAINT", car.paint);
            Bar("COOLANT", car.coolant);
            Bar("FUEL", car.fuel, true);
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

        /// <summary>A car with nothing to decide: one line under its buttons, and the page is done.</summary>
        bool CarMenuLine(OwnedCar car, ref float y, bool away)
        {
            if (CarHasWork(car)) return false;
            var bits = new System.Collections.Generic.List<string>();
            Color ink = EvSilver;
            int jobs = 0;
            foreach (var p in S.pendingParts)
            {
                if (p == null || p.carId != car.id) continue;
                if (jobs++ > 0) continue;
                bits.Add((p.venue > CarWhere.VenueDiy ? "AT " + CarWhere.ShopNameOf(p.venue) : "IN YOUR GARAGE") + ": " + p.label.ToUpperInvariant() +
                         ", READY " + CarWhere.WhenLabel(S, p.readyDay, p.readySlot));
                ink = MenuKit.Accent;
            }
            if (jobs > 1) bits.Add("+ " + (jobs - 1) + " MORE");
            if (jobs == 0) bits.Add("ONLY AN INSPECTION FINDS FAULTS");
            if (car.coolant < CoolingModel.CoolantLowPct) { bits.Add("THE OVERFLOW TANK READS LOW"); ink = MenuKit.Accent; }
            else if (CoolingModel.Health(car) <= 70f) bits.Add("THE COOLING IS TIRED");
            var fuel = FuelProfile.For(car);
            bits.Add("ABOUT " + Mathf.RoundToInt(fuel.RangeKm(FuelModel.RacePaceLoad) * car.fuel / 100f) + " KM OF FUEL, DRIVEN HARD");
            int spares = SparesThatFit(car);
            if (spares > 0) bits.Add(spares + (spares == 1 ? " PART" : " PARTS") + " ON YOUR SHELF FIT IT");
            float bw = 0f;
            if (car.coolant < 99.5f)
            {
                bw = Mathf.Min(300f, ColW * 0.3f);
                bool can = S.money >= CoolingModel.CoolantTopUpCost;
                var b = MenuKit.Button(body, "TOP UP COOLANT  " + MenuKit.Money(CoolingModel.CoolantTopUpCost), new Vector2(0.5f, 1f),
                    new Vector2(MenuKit.ColLeft(ColR - bw, bw), y + 6f), new Vector2(bw, 32f), can ? (UnityEngine.Events.UnityAction)(() =>
                    {
                        string err = LifeRules.TopUpCoolant(S, car);
                        LifeSimManager.Save(); Rebuild();
                        Toast(err ?? "COOLANT TOPPED UP");
                    }) : null, 15, can ? (Color?)null : MenuKit.BtnBgDisabled);
                b.gameObject.name = "Btn_TOP_UP_COOLANT";
                bw += 14f;
            }
            EvLine(string.Join("  ·  ", bits.ToArray()), 20, ColL + 2f, y + 4f, ColW - bw - 4f, 28f, ink, TextAnchor.MiddleLeft, false);
            y -= 30f;
            return true;
        }

        int SparesThatFit(OwnedCar car)
        {
            if (S.partsShelf == null) return 0;
            int fit = 0;
            foreach (var p in S.partsShelf) if (Spares.Plan(S, car, p, false, Spares.Use.Auto, null, gates: false).ok) fit++;
            return fit;
        }

        // =================== the strip over a page: the way out of a shop, the page's name ===================

        UnityEngine.UI.Button tabOut;
        UnityEngine.UI.Text stripTitle;
        /// <summary>The page in hand is a shop's, with the car outside.</summary>
        bool stripOut;

        void StripBuild(Transform bar)
        {
            tabOut = MenuKit.Button(bar, "OUT TO THE CAR", new Vector2(0f, 0.5f), new Vector2(222f, 0f), new Vector2(230f, TabH - 14f),
                () => Town.TownReturn.Go(), MenuKit.MinLabelSize, GoBg);
            tabOut.gameObject.name = "Btn_OUT_TO_THE_CAR";
            stripTitle = MenuKit.Label(bar, "", 26, new Vector2(1f, 0.5f), new Vector2(-32f, 0f), TextAnchor.MiddleRight, MenuKit.Accent, 420f, height: 40f, bold: true);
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
            return true;
        }

        void StripMark(bool deep)
        {
            if (tabOut != null) tabOut.gameObject.SetActive(deep && stripOut);
            if (stripTitle != null)
                stripTitle.text = !deep || !HomeMenu.On ? "" : tab == "jobs" && jobView == "" ? "THE JOB" : tab == "bills" && billsView == "" ? "BILLS" : tab == "eat" ? "EAT" : "";
        }
    }
}
