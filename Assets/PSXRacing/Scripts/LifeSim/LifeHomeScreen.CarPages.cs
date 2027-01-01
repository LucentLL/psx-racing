using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.LifeSim
{
    /// <summary>
    /// MENUS-1222, the sweep: the pages about the player's own things that were a column of rows and ran over the foot on a
    /// phone (SPECS seven screens, STORED WHEELS three with a full rack, TOOLBOX two), and the salvage yard's shelves
    /// (three on a PC, four on a phone). One screen each. The old bodies stay for the old menu (LAB).
    /// </summary>
    public partial class LifeHomeScreen
    {
        // =================== SPECS ===================

        void BuildSpecsCards(OwnedCar car, CarSpec spec)
        {
            const float G = 8f;
            StripName("SPECS");
            float y = CdTop, foot = 48f, room = y - CdFloor - foot - G;
            int effHp = Upgrades.EffectiveHp(car, spec), effKg = Upgrades.EffectiveKg(car, spec), effNm = Upgrades.EffectiveTorqueNm(car, spec);
            var fac = spec.Factory;   // (stock is what the factory built)
            int topStock = Mathf.RoundToInt(SpeedUnits.FromKmh(fac.topSpeedMps * 3.6f)), topBuilt = Mathf.RoundToInt(SpeedUnits.FromKmh(Upgrades.EffectiveTopSpeedMps(car, spec) * 3.6f));

            // the figures, as built; what the catalog says under them when the build moved them
            float th = Mathf.Clamp(room * 0.24f, 78f, 104f), tw = (ColW - 2f * G) / 3f;
            void Tile(int i, string label, string value, string stock, bool better = true)
            {
                float x = ColL + (i % 3) * (tw + G), ty = y - (i / 3) * (th + G);
                CdPanel("Spec_" + label, x, ty, tw, th);
                EvLine(label, 20, x + 14f, ty - 6f, tw - 28f, 24f, EvSilver, TextAnchor.MiddleLeft, false, null, 0.9f);
                EvLine(value, 32, x + 14f, ty - 30f, stock != null ? tw * 0.62f : tw - 28f, th - 38f, stock == null ? Color.white : better ? MenuKit.Good : MenuKit.Accent);
                if (stock != null) EvLine("WAS " + stock, 20, x + tw * 0.62f + 14f, ty - 30f, tw * 0.38f - 28f, th - 38f, MenuKit.Dim, TextAnchor.MiddleRight, false, null, 0.9f);
            }
            Tile(0, "TOP SPEED", topBuilt + " " + SpeedUnits.Label, topBuilt != topStock ? topStock.ToString() : null, topBuilt > topStock);
            Tile(1, "POWER", CarSpec.ToHp(effHp) + " HP", effHp != fac.hp ? CarSpec.ToHp(fac.hp).ToString() : null, effHp > fac.hp);
            Tile(2, "TORQUE", Upgrades.TorqueText(effNm).ToUpperInvariant(), effNm != fac.peakTorqueNm ? Upgrades.TorqueIn(fac.peakTorqueNm).ToString() : null, effNm > fac.peakTorqueNm);
            Tile(3, "WEIGHT", Upgrades.WeightText(effKg).ToUpperInvariant(), effKg != spec.kg ? Upgrades.WeightIn(spec.kg).ToString("N0") : null);
            Tile(4, "POWER TO WEIGHT", effKg > 0 ? Upgrades.PowerToWeightIn(CarSpec.ToHp(effHp), effKg) + " " + Upgrades.PowerToWeightUnit.ToUpperInvariant() : "-", null);
            Tile(5, "YEAR", spec.modelYear.ToString(), null);
            y -= 2f * (th + G);

            // the rest, two columns of lines on one panel
            bool sidePicked = DebugCarOps.IsRHD(S, car) != DriveSide.IsRHD(spec.id);
            string boost = spec.IsTurbo ? "TURBOCHARGED" : spec.IsSupercharged ? "SUPERCHARGED" : car.turbo && spec.CanFitTurboKit ? "TURBO KIT"
                         : car.supercharged ? "ROOTS BLOWER" : spec.TurboOff ? "NATURALLY ASPIRATED, TURBO OFF" : "NATURALLY ASPIRATED";
            var facts = new List<(string k, string v)>
            {
                ("DRIVETRAIN", spec.drv),
                ("ENGINE", ((spec.dispCc > 0 ? spec.dispCc + "CC  " : "") + (spec.eType ?? "")).ToUpperInvariant()),
                ("DRIVE SIDE", DebugCarOps.SideLabel(S, car).ToUpperInvariant() + (sidePicked ? ", DEBUG PICK" : DriveSide.Either(spec.id) ? ", SOLD BOTH WAYS" : "")),
                ("ASPIRATION", boost),
                ("GEARS", spec.gears.ToString()),
                ("REDLINE", spec.redline.ToString("N0") + " RPM"),
            };
            float bh = y - (CdFloor + foot + G), pad = 14f, colW = (ColW - 3f * pad) * 0.5f;
            int rows = facts.Count / 2 + 1;
            float lh = Mathf.Min((bh - 12f) / rows, 44f);
            bh = rows * lh + 12f;
            CdPanel("SpecFacts", ColL, y, ColW, bh);
            void Fact(string k, string v, float x, float w, int row)
            {
                float fy = y - 6f - row * lh, kw = Mathf.Min(w * 0.42f, 170f);
                if (row > 0) CdRule(x, fy, w);
                EvLine(k, 20, x, fy, kw, lh, EvSilver, TextAnchor.MiddleLeft, false, null, 0.9f);
                EvLine(v, 22, x + kw + 8f, fy, w - kw - 8f, lh, Color.white, TextAnchor.MiddleRight);
            }
            for (int i = 0; i < facts.Count; i++) Fact(facts[i].k, facts[i].v, ColL + pad + (i % 2) * (colW + pad), colW, i / 2);
            Fact("BUILDS TO", spec.IsBuiltToTune ? Upgrades.AlreadyBuilt(spec).ToUpperInvariant()
                : !spec.ThreeWays ? CarSpec.ToHp(spec.builtHp) + " HP AT STAGE 4"
                : Built(EnginePaths.Path.Natural) + " HP NATURALLY ASPIRATED  ·  " + Built(EnginePaths.Path.Turbo) + " HP TURBO" + (spec.Ways > 2 ? "  ·  " + Built(EnginePaths.Path.Blower) + " HP SUPERCHARGED" : ""), ColL + pad, ColW - 2f * pad, rows - 1);
            int Built(EnginePaths.Path p) => EnginePaths.Full(spec, p);   // (the engine page's three)

            // The same diagram the inspection draws: the layout of its drivetrain is as much a spec as its power.
            CdAction("Btn_X-RAY VIEW", "X-RAY VIEW", null, ColL, CdFloor + foot, Mathf.Min(ColW, 340f), foot, CdPressBg, () =>
            {
                inspectCarId = car.id;
                InspectReturnScene = -1;
                tab = "inspect";
                Rebuild();
            }, null, 24);
        }

        /// <summary>A thin rule between two lines of a panel.</summary>
        void CdRule(float x, float y, float w) => EvRound(body, "Rule", x, y, w, 1.5f, new Color(1f, 1f, 1f, 0.10f), 0.5f);

        // =================== the toolbox ===================

        /// <summary>
        /// THE TOOLBOX, at home: what is owned, and where the rest is sold. Nothing is bought here (the owner's rule: a
        /// purchase is made in person): a missing tool names the mechanic, whose counter sells it (MechanicToolCards).
        /// </summary>
        void BuildToolboxCards()
        {
            StripName("TOOLBOX");
            float y = CdTop;
            CdName("TOOLS DECIDE WHAT AN INSPECTION CAN REACH", ColL, y, ColW);
            y -= 30f;
            ToolGrid(y, 200f, false, out float w, out float h);
            // The sixth place on the grid: the shop, and the two ways there.
            if (Toolbox.Missing(S).Count == 0) return;
            const float G = 10f;
            float x = ColL + 2f * (w + G), ty = y - (h + G), pad = 14f;
            CdFrame("ToolShop", x, ty, w, h, MenuKit.Accent, CdAmberBg);
            EvLine(CarWhere.MechanicName, 24, x + pad, ty - 10f, w - 2f * pad, 30f, MenuKit.Accent);
            bool here = Toolbox.CounterRefusal(S) == null;
            float bh = Mathf.Min(62f, h - 82f), by = ty - h + pad + bh;
            CdPara(null, here ? "You are at the counter." : "Sells tools over the counter. Paid there, in person.", x + pad, ty - 42f, w - 2f * pad, Color.white);
            if (here)
            {
                CdAction("Btn_TOOLS_COUNTER", "TO THE COUNTER", null, x + pad, by, w - 2f * pad, bh, MenuKit.Accent, () => ToToolCounter(), null, 24);
                return;
            }
            ToolShopWays(x + pad, by, (w - 2f * pad - 8f) * 0.5f, bh);
        }

        /// <summary>To the shop that sells tools: DRIVE THERE, TAKE A CAB. <paramref name="slim"/>: one line high; what stands in the way
        /// is said when it is pressed.</summary>
        void ToolShopWays(float left, float by, float bw, float bh, bool slim = false)
        {
            string noDrive = DriveThereRefusal(S.ActiveCar), noCab = Town.TownReturn.Pending || HomeCalls.ByTaxi(S) ? "you are out" : HomeCalls.TaxiRefusal(S);
            UnityEngine.Events.UnityAction Why(string no) => slim ? () => Toast(no.ToUpperInvariant()) : (UnityEngine.Events.UnityAction)null;
            int size = slim ? 20 : 22;
            CdAction("Btn_TOOLS_DRIVE", "DRIVE THERE", slim ? null : noDrive?.ToUpperInvariant(), left, by, bw, bh, slim && noDrive != null ? MenuKit.BtnBgDisabled : MenuKit.Accent, noDrive != null ? Why(noDrive) : () =>
            {
                Relations.DriveDest = "";
                tab = "drive";
                Rebuild();
                Toast("DRIVE TO THE SHOPS AND WALK IN AT " + CarWhere.MechanicName);
            }, null, size);
            CdAction("Btn_TOOLS_CAB", slim ? "CAB " + MenuKit.Money(HomeCalls.TaxiReturnFare) : "TAKE A CAB", slim ? null : noCab != null ? noCab.ToUpperInvariant() : MenuKit.Money(HomeCalls.TaxiReturnFare) + ", BOTH WAYS", left + bw + 8f, by, bw, bh,
                slim && noCab != null ? MenuKit.BtnBgDisabled : new Color(0.20f, 0.36f, 0.55f, 1f), noCab != null ? Why(noCab) : Timed("THE CAB THERE AND BACK", "GO ANYWAY", () =>
            {
                string err = HomeCalls.TaxiToPlace(S, Places.ById("mechanic"), "service");
                LifeSimManager.Save();
                if (err != null) { Toast(err.ToUpperInvariant()); return; }
                ToToolCounter();
                Toast("THE CAB SETS YOU DOWN AT " + CarWhere.MechanicName);
            }), null, size);
        }

        /// <summary>The mechanic's page, open at its tools.</summary>
        void ToToolCounter()
        {
            garageCarId = S.activeCar;
            serviceView = "tools";
            tab = "service";
            Rebuild();
        }

        /// <summary>The mechanic's counter, its tools: a press buys one. Drawn only while the player stands there.</summary>
        void MechanicToolCards()
        {
            float y = CdTop;
            var here = CarWhere.HerePlace(S);
            EvLine("AT THE COUNTER  ·  " + (here != null ? here.name : CarWhere.MechanicName), 20, ColL, y, ColW * 0.5f, 24f, MenuKit.Good);
            EvLine(Toolbox.Missing(S).Count == 0 ? "YOU OWN EVERY TOOL THERE IS" : "PAID HERE, YOURS AT ONCE  ·  YOU HAVE " + MenuKit.Money(S.money), 20,
                ColL + ColW * 0.5f, y, ColW * 0.5f, 24f, EvSilver, TextAnchor.MiddleRight, false, null, 0.86f);
            y -= 30f;
            ToolGrid(y, 200f, true, out _, out _);
        }

        /// <summary>Every tool there is, three across. <paramref name="sold"/> = this is the counter: a missing one is a button that buys it;
        /// else each is a card to read, with its price and who sells it.</summary>
        void ToolGrid(float y, float maxH, bool sold, out float w, out float h)
        {
            const float G = 10f;
            int cols = 3, rows = Mathf.CeilToInt(Toolbox.All.Length / (float)cols);
            w = (ColW - (cols - 1) * G) / cols;
            h = Mathf.Min((y - CdFloor + G) / rows - G, maxH);
            for (int i = 0; i < Toolbox.All.Length; i++)
            {
                var t = Toolbox.All[i];
                bool owned = Toolbox.Owned(S, t.id), afford = S.money >= t.price;
                float x = ColL + (i % cols) * (w + G), ty = y - (i / cols) * (h + G), l = -w * 0.5f;
                bool buy = sold && !owned;
                var b = CdButton((sold ? "Btn_BUY_TOOL_" : "Btn_TOOL_") + t.id, x, ty, w, h, buy ? CdPressBg : CdPanelBg, buy && afford ? () =>
                {
                    string err = Toolbox.BuyAtCounter(S, t.id);
                    LifeSimManager.Save();
                    Rebuild();
                    Toast(err ?? ("bought " + t.name));
                } : (UnityEngine.Events.UnityAction)null);
                EvLine(t.name.ToUpperInvariant(), 24, l + 16f, -12f, w - 32f, 30f, owned || !sold || afford ? Color.white : EvSilver, TextAnchor.MiddleLeft, true, b.transform);
                CdPara(b.transform, t.blurb, l + 16f, -46f, w - 32f, EvSilver);
                if (owned) { CdPill(b.transform, "OWNED", l + 16f + CdPillW("OWNED"), -h + 42f, StGoodBg); continue; }
                EvLine(MenuKit.Money(t.price), 28, l + 16f, -h + 44f, w * 0.3f, 34f, !sold ? Color.white : afford ? MenuKit.Accent : MenuKit.Bad, TextAnchor.MiddleLeft, true, b.transform, 0.9f);
                float pillW = Mathf.Min(w * 0.62f, w - 42f - EvTextW(MenuKit.Money(t.price), 28, true) * EvSq);   // (never over the price)
                if (sold) CdPill(b.transform, EvFit(pillW - 22f, 20, true, afford ? "PRESS TO BUY" : "NOT ENOUGH MONEY", afford ? "BUY" : "TOO MUCH"), l + w - 16f, -h + 42f, afford ? StWaitBg : StNoneBg, 28f, pillW);
                else CdPill(b.transform, "AT " + CarWhere.MechanicName, l + w - 16f, -h + 42f, StNoneBg, 28f, pillW);
            }
        }

        // =================== stored wheels ===================

        void BuildStoredWheelsCards(OwnedCar car, CarSpec spec)
        {
            const float G = 8f;
            StripName("STORED WHEELS");
            float y = CdTop, room = y - CdFloor, lw = Mathf.Round(ColW * 0.44f), rx = ColL + lw + 16f, rw = ColR - rx;

            // left: the car they would go on, side-on, and which car that is
            float nav = 56f, nh = 46f;
            if (S.cars.Count > 1)
            {
                CdAction("Btn_WHEELS_PREV", "<", null, ColL, y, nav, nh, CdPressBg, () => StepWheelTarget(-1), null, 26);
                CdAction("Btn_WHEELS_NEXT", ">", null, ColL + lw - nav, y, nav, nh, CdPressBg, () => StepWheelTarget(1), null, 26);
            }
            EvLine(car.displayName, 24, ColL + nav + 10f, y, lw - 2f * nav - 20f, nh, Color.white, TextAnchor.MiddleCenter);
            float py = y - nh - G, infoH = 66f, backH = wheelsFromInspect ? 48f : 0f, ph = Mathf.Min(py - CdFloor - infoH - G - (backH > 0f ? backH + G : 0f), lw * 0.62f);
            var panel = CdPanel("WheelCar", ColL, py, lw, ph);
            Viewer.SetPose(CarViewer.ViewPose.Side, lw / ph);
            Viewer.ShowOwned(car, spec);
            if (Viewer.Shown != null) Viewer.AttachTo(panel);
            bool can = WheelSets.CanFit(S, car), away = CarWhere.Away(S, car);
            float iy = py - ph - G;
            CdPanel("WheelState", ColL, iy, lw, infoH);
            EvLine(car.noWheels ? "ON STANDS WITH NO WHEELS" : "WEARING " + WheelSets.Label(WheelSets.Current(car, spec)).ToUpperInvariant(), 20, ColL + 14f, iy - 6f, lw - 28f, 26f,
                car.noWheels ? MenuKit.Bad : Color.white, TextAnchor.MiddleLeft, true, null, 0.9f);
            EvLine(away ? "AT THE SHOP: SETS GO ON WHEN IT IS BACK" : can ? "READY: PRESS A SET TO PUT IT ON" : "TO PUT A SET ON: RAISE IT UNDER INSPECT", 20, ColL + 14f, iy - 34f, lw - 28f, 26f, can && !away ? MenuKit.Good : MenuKit.Accent, TextAnchor.MiddleLeft, false, null, 0.86f);
            if (wheelsFromInspect)   // came from an inspection: back to that car, not to MAIN
                CdAction("Btn_WHEELS_INSPECT", "BACK TO THE INSPECTION", null, ColL, iy - infoH - G, lw, backH, CdPressBg, () => { tab = BenchTab; Rebuild(); }, null, 22);

            // right: the rack
            int n = S.wheelRack.Count;
            CdName("ON THE RACK  ·  " + n + (n == 1 ? " SET" : " SETS"), rx, y, rw);
            float ry = y - 30f;
            if (n == 0)
            {
                CdPanel("NoWheels", rx, ry, rw, 112f);
                CdGlyph(body, "wheel", rx + 16f, ry - 28f, 56f, MenuKit.Dim);
                CdPara(null, "Nothing in storage. Take a set off a car under INSPECT, WHEELS & BRAKES, and it hangs here.", rx + 88f, ry - 28f, rw - 104f, EvSilver);
                return;
            }
            int cols = n > 7 || n * 56f > ry - CdFloor ? 2 : 1, rows = Mathf.CeilToInt(n / (float)cols);
            float w = (rw - (cols - 1) * G) / cols, h = Mathf.Clamp((ry - CdFloor + G) / rows - G, 38f, 64f);
            for (int i = 0; i < n; i++)
            {
                string k = S.wheelRack[i];
                CdAction("Btn_FIT_" + i, "PUT ON " + WheelSets.Label(k) + WheelSets.Note(spec, k), null, rx + (i % cols) * (w + G), ry - (i / cols) * (h + G), w, h, CdPressBg, can && WheelSets.NoFit(spec, k) == null ? (UnityEngine.Events.UnityAction)(() =>
                {
                    WheelSets.Fit(S, car, spec, k);
                    // BACK TO THE INSPECTION keeps a wheels-off view, but not past a new set.
                    if (car == InspectTarget) inspectWheelsOff = false;
                    LifeSimManager.Save();
                    Rebuild();
                    Toast("installed " + WheelSets.Label(k));
                }) : null, null, 22);
            }
        }

        // =================== the salvage yard ===================

        /// <summary>"" the shelves, "junk" the player's own cars for scrap.</summary>
        string yardView = "";

        void BuildYardCards()
        {
            const float G = 7f, Head = 26f;
            StripName(Junkyard.YardName.ToUpperInvariant());
            StripExit();
            float y = CdTop;
            var car = S.ActiveCar;
            var spec = car != null ? CarCatalog.Get(car) : null;
            if (yardView == "junk")
            {
                JunkBlock(ref y);   // R0c: JUNK IT
                return;
            }
            bool junk = Room.JunkOn && S.cars.Count > 0;
            float jw = junk ? 260f : 0f;
            EvLine(car != null ? "QUOTING FOR YOUR " + car.displayName.ToUpperInvariant() + "  ·  SKILL " + Mathf.RoundToInt(S.mechSkill) + "  ·  YOU INSTALL IT YOURSELF"
                               : "NO CAR: ANYTHING HERE GOES ON YOUR SHELF AS A SPARE", 20, ColL, y, ColW - jw - 12f, 24f, car != null ? EvSilver : MenuKit.Bad, TextAnchor.MiddleLeft, false, null, 0.86f);
            EvLine("RACKED STOCK. WHAT IS STILL ON THE SHELLS IN THE COMPOUND YOU FIND YOURSELF: DRIVE OUT AND WALK THE ROWS", 20, ColL, y - 24f, ColW - jw - 12f, 24f, MenuKit.Dim, TextAnchor.MiddleLeft, false, null, 0.8f);
            if (junk) CdAction("Btn_YARD_JUNK", "JUNK A CAR", null, ColR - jw, y, jw, 46f, CdPressBg, () => { yardView = "junk"; Rebuild(); }, null, 22);
            y -= 52f;
            RelationsDealLine("junkyard", ref y);   // why the prices are what they are (round RELATIONS)
            YardShellRow(ref y);

            int shelves = Junkyard.ShelfNames.Length, all2 = 0, all3 = 0;
            for (int sh = 0; sh < shelves; sh++)
            {
                int c = Mathf.Max(1, Junkyard.OnShelf(S, (Junkyard.Shelf)sh).Count);
                all2 += Mathf.CeilToInt(c / 2f); all3 += Mathf.CeilToInt(c / 3f);
            }
            float room = y - CdFloor - shelves * Head;
            int cols = room / all2 - G >= 56f || ColW < 900f ? 2 : 3, rowsAll = cols == 2 ? all2 : all3;
            float w = (ColW - (cols - 1) * G) / cols, h = Mathf.Clamp(room / rowsAll - G, 54f, 76f);
            for (int sh = 0; sh < shelves; sh++)
            {
                var shelf = (Junkyard.Shelf)sh;
                var rows = Junkyard.OnShelf(S, shelf);
                CdName(Junkyard.ShelfNames[sh] + "  (" + rows.Count + " OF " + Junkyard.SlotsOn(shelf) + ")", ColL, y, ColW);
                y -= Head;
                if (rows.Count == 0)
                {
                    EvLine("PICKED CLEAN. SOMETHING TURNS UP.", 20, ColL + 14f, y, ColW - 28f, h, MenuKit.Dim, TextAnchor.MiddleLeft, false);
                    y -= h + G;
                    continue;
                }
                for (int i = 0; i < rows.Count; i++) YardCard(car, spec, rows[i], ColL + (i % cols) * (w + G), y - (i / cols) * (h + G), w, h);
                y -= Mathf.CeilToInt(rows.Count / (float)cols) * (h + G);
            }
        }

        /// <summary>life152 (slide 9): the whole car out back that does not run, and a used set of wheels for one of his that has none.</summary>
        void YardShellRow(ref float y)
        {
            var bare = Shells.NeedsWheels(S);
            var shell = S.yardShells != null ? S.yardShells.Find(l => l != null && l.LastDay >= S.day) : null;
            string set = shell != null && bare != null ? null : UsedSets.AtTheYard(S);   // (two stand side by side, never three)
            if (shell == null && bare == null && set == null) return;
            const float G = 7f;
            float h = CdTight ? 50f : 56f, w = (shell != null ? 1 : 0) + (bare != null ? 1 : 0) + (set != null ? 1 : 0) > 1 ? (ColW - G) * 0.5f : ColW;
            if (shell != null)
                CdAction("Btn_YARD_SHELL", "A WHOLE CAR OUT BACK  ·  " + shell.displayName.ToUpperInvariant() + "  ·  " + MenuKit.Money(shell.price), "DOES NOT RUN: THEIR TRUCK BRINGS IT HOME. LOOK IT OVER.", ColL, y, w, h, CdAmberBg, () =>
                {
                    var v = Viewings.Open(S, shell, "yard");
                    S.activeViewing = v.key;
                    LifeSimManager.Save();
                    tab = "viewing"; Rebuild();
                }, null, 24);
            if (bare != null)
            {
                int price = Shells.WheelSetPrice(bare);
                CdAction("Btn_YARD_WHEELS", "A USED SET OF WHEELS  ·  " + MenuKit.Money(price), S.money < price ? "YOU HAVE " + MenuKit.Money(S.money) : "FOR " + PhoneTalk.CarTold(S.cars, bare).ToUpperInvariant() + ", TIRES ON. THEY HANG IN YOUR GARAGE.", ColR - w, y, w, h, CdPressBg,
                    S.money < price ? null : (UnityEngine.Events.UnityAction)(() => { string err = Shells.BuyWheelSet(S, bare); LifeSimManager.Save(); Rebuild(); Toast(err ?? "PUT THEM ON AT HOME: STORED WHEELS"); }), null, 24);
            }
            if (set != null)
            {
                int price = UsedSets.Price(S, set); var car = S.ActiveCar; var spec = car != null ? CarCatalog.Get(car) : null; WheelSize.Read(set, out var size);
                CdAction("Btn_YARD_SET", "USED WHEELS " + WheelSize.Short(size) + "  ·  " + MenuKit.Money(price), S.money < price ? "YOU HAVE " + MenuKit.Money(S.money) : spec != null ? "ON YOUR " + car.displayName.ToUpperInvariant() + ": " + WheelFit.Of(spec, set).why : "THEY HANG IN YOUR GARAGE", shell != null || bare != null ? ColL + w + G : ColL, y, w, h, CdAmberBg,
                    S.money < price ? null : (UnityEngine.Events.UnityAction)(() => { string err = UsedSets.Buy(S, set); LifeSimManager.Save(); Rebuild(); Toast(err ?? "IN YOUR GARAGE: STORED WHEELS"); }), null, 24);
            }
            y -= h + G;
        }

        /// <summary>One pull: what it is and how rough, what it does to this car, its price; a part that does not fit this
        /// car is kept as a spare (v24), and one that cannot be paid says so.</summary>
        void YardCard(OwnedCar car, CarSpec spec, YardPart part, float x, float y, float w, float h)
        {
            var q = Junkyard.GetQuote(S, car, spec, part);
            bool keep = !q.available, held = Junkyard.IsHeld(S, part);
            int price = keep ? Junkyard.RackKeepPrice(part) : q.price, left = Mathf.Max(0, part.expiresDay - S.day);
            bool full = keep && Spares.Full(S), usable = S.money >= price && !full;
            var b = CdButton("Btn_yard_" + part.shelf + "_" + part.label, x, y, w, h, usable ? CdPressBg : new Color(0.125f, 0.125f, 0.13f, 1f), usable ? (UnityEngine.Events.UnityAction)(() =>
            {
                string err = keep ? Junkyard.BuyToShelf(S, part)
                                  : Junkyard.Buy(S, S.ActiveCar, S.ActiveCar != null ? CarCatalog.Get(S.ActiveCar) : null, part);
                LifeSimManager.Save();
                Rebuild();
                Toast(err ?? (Shown.Of(part.label) + (keep ? " — on your shelf at home" : " — home in the trunk")));
            }) : null);
            float l = -w * 0.5f, cy = -(h - 50f) * 0.5f;
            string money = MenuKit.Money(price), grade = Junkyard.GradeWord(part.grade).ToUpperInvariant();
            float pw = Mathf.Ceil(EvTextW(money, 24, true) * EvSq) + 4f;
            // the grade's long word on a narrow card (4:3) pushed the part's name under it
            if (grade == "SERVICEABLE" && EvTextW(Shown.Of(part.label), 20, true) * 0.62f > w - pw - CdPillW(grade) - 48f) grade = "USABLE";
            float gw = CdPillW(grade);
            EvLine(money, 24, l + w - 12f - pw, cy, pw, 26f, usable ? MenuKit.Accent : MenuKit.Bad, TextAnchor.MiddleRight, true, b.transform, 0.9f);
            CdPill(b.transform, grade, l + w - 24f - pw, cy - 1f, part.grade >= 70 ? StGoodBg : part.grade >= 40 ? StWaitBg : StNoneBg, 24f);
            EvLine((held ? "HELD FOR YOU: " : "") + Shown.Of(part.label), 22, l + 12f, cy, w - pw - gw - 48f, 26f, held ? MenuKit.Good : usable ? Color.white : EvSilver, TextAnchor.MiddleLeft, true, b.transform);
            string what = full ? "YOUR SHELF IS FULL" : keep ? "A SPARE: " + (q.blockedReason ?? "no car") : (q.effect ?? Shown.Of(part.label)) + ", " + q.days + "D TO INSTALL";
            string tail = (q.risk > 0 ? "RISK " + q.risk + "%  ·  " : "") + (left == 0 ? "LAST DAY" : left + "D LEFT");
            string donor = "  ·  " + part.donorHint;
            float tw = Mathf.Ceil(EvTextW(tail, 20, false) * 0.86f) + 4f, dw = w - 36f - tw;
            what = EvFit(dw, 20, false, what, what.Replace("D TO INSTALL", "D WORK").Replace("A SPARE: needs ", "SPARE: ").Replace("A SPARE: NEEDS ", "SPARE: "));
            if (EvTextW(what + donor, 20, false) * 0.86f <= dw) what += donor;
            EvLine(what.ToUpperInvariant(), 20, l + 12f, cy - 26f, dw, 24f, usable ? EvSilver : MenuKit.Dim, TextAnchor.MiddleLeft, false, b.transform, 0.86f);
            EvLine(tail, 20, l + w - 12f - tw, cy - 26f, tw, 24f, q.risk >= 20 ? MenuKit.Bad : MenuKit.Dim, TextAnchor.MiddleRight, false, b.transform, 0.86f);
        }
    }
}
