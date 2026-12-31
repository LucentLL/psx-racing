using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace PSXRacing.LifeSim
{
    /// <summary>
    /// THE DYNO SHOP'S PAGE (step C, 2026-12-26; rules in <see cref="DynoShop"/>, the engine in <see cref="DynoCar"/>, the rollers in
    /// CarViewer.Rollers.cs). Two pages in one tab: the appointment (what, when, DRIVE IT THERE) and the run screen: his car on the
    /// rollers, the shop's monitor drawing the curve as it is made, a band with the dial, the figures and three buttons.
    /// HOLD THE THROTTLE is the button itself (finger, mouse, A or ENTER on it), RT or W; letting go ends the pull and it does
    /// not count. While a pull runs nothing on the page is built anew: a held button would be gone.
    /// </summary>
    public partial class LifeHomeScreen
    {
        const int DynoReady = 0, DynoSpool = 1, DynoPulling = 2, DynoCoast = 3;
        const float SpoolSeconds = 0.9f, CoastSeconds = 3f;

        DynoCar dynoCar3;
        EngineCurve dynoEngine;
        Dyno.Roll dynoRoll;
        float dynoFault = 1f;
        int dynoPhase;
        float dynoClock, dynoRpm, dynoRpmEnd;
        bool dynoAuto, dynoLift, dynoLeaveArmed;
        string dynoSaid = "";
        DynoRun dynoLast, dynoGuess;
        string dynoFor = "";

        // what the frames write into
        DynoHold dynoHold;
        DynoTach dynoTach;
        DynoChart dynoChart;
        Text dynoHpT, dynoTqT, dynoRpmT, dynoMphT, dynoWaterT, dynoTimeT, dynoSaidT, dynoThirdT;
        RectTransform dynoGas;
        float dynoGasW;

        static readonly Color DynoAmber = new Color(1f, 0.66f, 0.14f), DynoGrey = new Color(0.50f, 0.54f, 0.57f), DynoWhite = new Color(0.93f, 0.94f, 0.95f);
        static readonly DynoChart.Look DynoMonitor = new DynoChart.Look
        {
            ground = new Color(0.043f, 0.058f, 0.068f), ink = new Color(0.82f, 0.85f, 0.87f), soft = new Color(0.60f, 0.64f, 0.67f), grid = new Color(0.15f, 0.19f, 0.22f),
            run = new[] { DynoGrey },
        };

        // =================== getting there ===================

        /// <summary>Why the booked car cannot go now, or null.</summary>
        string DynoGoNo(OwnedCar car) => DynoShop.Out(S) ? "GO HOME FIRST" : DynoShop.No(S, car) ?? (S.money < DynoShop.Of(S).price ? "BRING " + MenuKit.Money(DynoShop.Of(S).price) + " IN CASH" : null);

        void DynoGo()
        {
            string no = DynoGoNo(DynoShop.CarOf(S));
            if (no != null) { tab = "dyno"; Rebuild(); Toast(no); return; }
            if (AskTime("THE DYNO", "GO ANYWAY", DynoGo, "dyno", attending: SkipAsk.Dyno)) return;
            DynoShop.Arrive(S);
            LifeSimManager.Save();
            DynoStop();
            tab = "dyno";
            focusAfterRebuild = "dyno_hold";
            Rebuild();
        }

        /// <summary>His car is on the rollers: that is where the career goes on, whatever page it was put down at.</summary>
        void DynoGate()
        {
            if (!Dyno.Up || S == null || wizard) return;
            if (DynoShop.Tidy(S)) LifeSimManager.Save();
            if (DynoShop.There(S) && tab != "fate" && tab != "popup") tab = "dyno";
        }

        /// <summary>The page is left: the engine is shut off, the car rolls off the drums.</summary>
        void DynoStop()
        {
            if (dynoCar3 != null)
            {
                if (Application.isPlaying) Destroy(dynoCar3.gameObject); else DestroyImmediate(dynoCar3.gameObject);
            }
            dynoCar3 = null; dynoRoll = null; dynoFor = ""; dynoPhase = DynoReady; dynoAuto = false; dynoLast = null; dynoSaid = ""; dynoDamage = 0f;
            if (viewer != null) viewer.OffRollers();
        }

        /// <summary>BACK and B on the dyno's page. True = it was the page's own.</summary>
        bool DynoPageBack()
        {
            if (tab != "dyno" || !DynoShop.There(S)) return false;
            if (dynoPhase == DynoPulling || dynoPhase == DynoSpool) { DynoLift(); return true; }
            if (DynoShop.Of(S).pulls.Count > 0) { Toast("TAKE YOUR SHEET FIRST. IT IS PAID FOR."); return true; }
            DynoLeave();
            return true;
        }

        void DynoLeave()
        {
            if (!dynoLeaveArmed) { dynoLeaveArmed = true; Toast("PRESS AGAIN TO LEAVE. YOU GET YOUR " + MenuKit.Money(DynoShop.Of(S).price) + " BACK."); return; }
            dynoLeaveArmed = false;
            DynoShop.Leave(S);
            LifeSimManager.Save();
            DynoStop();
            tab = "main";
            Rebuild();
        }

        void DynoDone()
        {
            var p = DynoShop.Done(S);
            if (p == null) return;
            LifeSimManager.Save();
            DynoStop();
            printOpen = S.prints.IndexOf(p);
            invDoor = "print";
            tab = "print";
            Rebuild();
            Toast("YOUR SHEET. THE FILE IS ON YOUR COMPUTER, IN DYNO RUNS.");
        }

        // =================== the pages ===================

        void BuildDynoShop()
        {
            if (DynoShop.There(S)) BuildDynoRollers(); else BuildDynoBooking();
        }

        /// <summary>The appointment: his car on the left, when and what for on the right.</summary>
        void BuildDynoBooking()
        {
            var v = DynoShop.Of(S);
            bool booked = DynoShop.Booked(S), due = DynoShop.DueNow(S);
            var car = booked ? DynoShop.CarOf(S) : S.ActiveCar;
            float top = CdTop, h = BodyH - 18f, w = ColW, sw = Mathf.Round(w * 0.56f), x = ColL + sw + CdGap, rw = w - sw - CdGap;
            if (car != null)
            {
                Viewer.ShowOwned(car, CarCatalog.Get(car));
                if (Viewer.Shown != null) Viewer.AttachStudio(CdPanel("DynoStage", ColL, top, sw, h, Color.black));
            }
            CdPanel("DynoBook", x, top, rw, h);
            float y = top - 12f, l = x + 16f, tw = rw - 32f;
            CdName(Dyno.ShopName, l, y, tw); y -= 28f;
            int ord = Duty.Ord(v.day, v.slot);
            EvLine(!booked ? "NOTHING BOOKED" : due ? "YOU ARE DUE NOW" : PhoneTalk.WhenSay(S, ord).ToUpperInvariant(), 30, l, y, tw, 38f, due ? MenuKit.Accent : Color.white);
            y -= 44f;
            var place = Places.ById(Dyno.PlaceId);
            string says = booked ? "Your " + ShortCarName(car) + " goes on the rollers for up to three full-throttle pulls. "
                                 : "They put a car on the rollers and read its horsepower and torque at the wheels. Call " + place.phone + " and tell them which car and when. ";
            y -= CdPara(null, says + MenuKit.Money(booked ? v.price : DynoShop.Price) + " in cash is all of it: the session, the printed sheet and the file for your computer.", l, y, tw, EvSilver) + 12f;
            float bh = CdTight ? 58f : 72f, by = top - h + 12f + bh;
            if (booked)
            {
                string no = due ? DynoGoNo(car) : null;
                CdAction("Btn_dyno_go", "DRIVE IT THERE", no ?? (due ? MenuKit.Money(v.price) + ", SHEET INCLUDED  ·  TAKES ONE BLOCK" : "OPENS " + PhoneTalk.WhenSay(S, ord).ToUpperInvariant()), l, by + bh + 8f, tw, bh, MenuKit.Accent,
                    due && no == null ? (UnityEngine.Events.UnityAction)DynoGo : null, null, 28);
            }
            CdAction("Btn_dyno_call", booked ? "CALL THEM" : "CALL " + place.phone, booked ? "ANOTHER TIME, OR CANCEL" : null, l, by, tw, bh, booked ? CdPressBg : MenuKit.Accent, () => PcCall(place), null, 26);
        }

        /// <summary>The run screen.</summary>
        void BuildDynoRollers()
        {
            var v = DynoShop.Of(S);
            if (!v.paid) { DynoShop.Charge(S); LifeSimManager.Save(); }   // (a visit begun in an older build)
            var car = DynoShop.CarOf(S);
            var spec = CarCatalog.Get(car);
            DynoEngineOn(v, car, spec);

            float w = ColW, h = BodyH - 14f, band = Mathf.Clamp(h * 0.32f, 126f, 196f), up = h - band - CdGap, sw = Mathf.Round(w * 0.56f);
            Viewer.ShowOwned(car, spec);
            if (Viewer.Shown != null)
            {
                Viewer.OnRollers(spec.IsFrontDriven, spec.IsRearDriven, DynoYaw(spec));
                Viewer.AttachStudio(CdPanel("DynoStage", ColL, CdTop, sw, up, Color.black));
            }
            int made = v.pulls.Count;
            bool hot = dynoCar3 != null && dynoCar3.temp.celsius > DynoShop.NoMoreAtC && dynoPhase == DynoReady;
            bool more = made < DynoShop.Pulls && !hot;
            string gear = Ordinal(Dyno.GearOf(spec)).ToUpperInvariant() + " GEAR";
            CdPill(null, more ? "PULL " + (made + 1) + " OF " + DynoShop.Pulls + ", " + gear : made == 1 ? "1 PULL MADE" : made + " PULLS MADE", ColL + sw - 10f, CdTop - 10f, new Color(0.05f, 0.05f, 0.06f, 0.92f));
            string how = !more ? "" : EvFit(sw - 40f, 20, true, "HOLD THE BUTTON, W OR RT. LET GO AND THE PULL ENDS.", "HOLD THE BUTTON, W OR RT", "HOLD THE BUTTON");
            if (how.Length > 0)
            {
                float hw = CdPillW(how);
                CdPill(null, how, ColL + 10f + hw, CdTop - up + 38f, new Color(0.05f, 0.05f, 0.06f, 0.86f));
            }

            dynoGlass = new Vector4(ColL + sw + CdGap, up, w - sw - CdGap, 0f);
            DynoGlass();

            // ---- the band ----
            float by = CdTop - up - CdGap, bw = Mathf.Round(w * 0.31f), dial = band - 14f;
            CdPanel("DynoBand", ColL, by, w, band, new Color(0.045f, 0.055f, 0.062f, 1f));
            var tach = new GameObject("DynoTach", typeof(RectTransform), typeof(CanvasRenderer));
            tach.transform.SetParent(PcRect(body, "DynoDial", ColL + 10f, by - 7f, dial, dial, Color.clear), false);
            dynoTach = tach.AddComponent<DynoTach>();
            dynoTach.raycastTarget = false;
            dynoTach.top = Mathf.Ceil((dynoEngine.limiter + 1f) / 1000f) * 1000f;
            dynoTach.red = dynoEngine.redline;
            DynoFill(dynoTach.rectTransform);
            for (int k = 0; k * 1000f <= dynoTach.top + 1f; k++)
            {
                if (dynoTach.top > 10000f && k % 2 == 1) continue;
                var at = dynoTach.Way(k * 1000f) * (dial * 0.5f - 30f);
                PcText(k.ToString(), 20, ColL + 10f + dial * 0.5f + at.x - 16f, by - 7f - dial * 0.5f + at.y + 12f, 32f, 24f, DynoMonitor.ink, TextAnchor.MiddleCenter);
            }
            float nx = ColL + dial + 24f, nw = Mathf.Round(Mathf.Max(w * 0.17f, 178f)), row = (band - 16f) / 3.4f;
            int big = Mathf.RoundToInt(Mathf.Clamp(row * 0.86f, 30f, 46f));
            dynoHpT = PcText("0", big, nx, by - 6f, nw * 0.56f, row, Color.white, TextAnchor.MiddleRight, true);
            PcText("HP", 22, nx + nw * 0.62f, by - 6f, nw * 0.4f, row, DynoGrey, TextAnchor.MiddleLeft, true);
            dynoTqT = PcText("0", big, nx, by - 6f - row, nw * 0.56f, row, Color.white, TextAnchor.MiddleRight, true);
            PcText("LB-FT", 22, nx + nw * 0.62f, by - 6f - row, nw * 0.4f, row, DynoGrey, TextAnchor.MiddleLeft, true);
            float small = Mathf.Min(26f, row * 0.7f);
            dynoRpmT = PcText("", 20, nx, by - 8f - 2f * row, nw, small, DynoMonitor.ink);
            dynoMphT = PcText("", 20, nx, by - 8f - 2f * row - small, nw, small, DynoMonitor.ink);

            float px = nx + nw + 14f, bx = ColR - bw - 10f, pw = bx - px - 16f;
            PcRect(body, "DynoGasBack", px, by - 14f, pw, 12f, new Color(0.17f, 0.20f, 0.22f, 1f));
            dynoGas = PcRect(body, "DynoGas", px, by - 14f, pw, 12f, DynoAmber);
            dynoGasW = pw;
            PcText("WATER", 20, px, by - 30f, pw * 0.5f, 24f, DynoGrey);
            dynoWaterT = PcText("", 20, px + pw * 0.4f, by - 30f, pw * 0.6f, 24f, Color.white, TextAnchor.MiddleRight, true);
            PcText("TIME", 20, px, by - 53f, pw * 0.5f, 24f, DynoGrey);
            dynoTimeT = PcText("", 20, px + pw * 0.4f, by - 53f, pw * 0.6f, 24f, Color.white, TextAnchor.MiddleRight, true);
            dynoSaidT = PcText("", 20, px, by - 78f, pw, band - 84f, Color.white, TextAnchor.UpperLeft);
            dynoSaidT.fontStyle = FontStyle.Italic;
            dynoSaidT.horizontalOverflow = HorizontalWrapMode.Wrap;
            dynoSaidT.resizeTextForBestFit = true; dynoSaidT.resizeTextMinSize = 14; dynoSaidT.resizeTextMaxSize = 20;
            if (dynoSaid.Length == 0) dynoSaid = made == 0 ? "It's strapped down. Go when you're ready." : v.pulls[made - 1].said;
            if (hot) dynoSaid = made > 0 ? "That's enough. Look at the needle." : "I'm not running it this hot. Look at the needle.";

            // ---- the three buttons ----
            const float Gap = 6f;
            float bh = (band - 16f - 2f * Gap) / 3f, b1 = by - 8f;
            bool under = bh >= 52f;
            var b = CdAction("Btn_dyno_hold", "HOLD THE THROTTLE", under && more ? "THIS BUTTON, W OR RT" : null, bx, b1, bw, bh, DynoAmber, more ? (UnityEngine.Events.UnityAction)(() => { }) : null, null, 24);
            dynoHold = b.gameObject.AddComponent<DynoHold>();
            CdAction("Btn_dyno_auto", "LET THE OPERATOR DO IT", under && more ? "O OR Y" : null, bx, b1 - bh - Gap, bw, bh, CdPressBg, more ? (UnityEngine.Events.UnityAction)DynoAuto : null, null, 24);
            string third = dynoPhase == DynoSpool || dynoPhase == DynoPulling ? "SKIP TO THE END" : made > 0 ? "DONE, TAKE THE SHEET" : "LEAVE";
            var c3 = CdAction("Btn_dyno_third", "DONE, TAKE THE SHEET", null, bx, b1 - 2f * (bh + Gap), bw, bh, made > 0 && !more ? DynoAmber : CdPressBg, DynoThird, null, 24);
            var texts = c3.GetComponentsInChildren<Text>();   // (the one with the words: CdButton's own is off)
            dynoThirdT = texts[texts.Length - 1];
            dynoThirdT.text = third;
            dynoLeaveArmed = false;
            DynoShow(dynoPhase == DynoPulling ? 1f : 0f);
        }

        /// <summary>The shop's monitor: the pull before in grey, this one in amber. In a sheet of its own, so that a pull can clear
        /// the glass without touching the button that is being held.</summary>
        void DynoGlass()
        {
            var v = DynoShop.Of(S);
            var car = DynoShop.CarOf(S);
            int made = v.pulls.Count;
            float mx = dynoGlass.x, up = dynoGlass.y, mw = dynoGlass.z, rim = CdTight ? 6f : 10f;
            var old = body.Find("DynoScreen");
            int at = old != null ? old.GetSiblingIndex() : -1;
            if (old != null) { old.gameObject.SetActive(false); old.name = "DynoScreenOld"; if (Application.isPlaying) Destroy(old.gameObject); else DestroyImmediate(old.gameObject); }
            var on = new GameObject("DynoScreen", typeof(RectTransform)).GetComponent<RectTransform>();
            on.SetParent(body, false);
            if (at >= 0) on.SetSiblingIndex(at);
            DynoFill(on);
            EvRound(on, "DynoMonitor", mx, CdTop, mw, up, new Color(0.70f, 0.67f, 0.60f), 9f);
            float gx = mx + rim, gy = CdTop - rim, gw = mw - 2f * rim, gh = up - 2f * rim;
            EvRound(on, "DynoGlass", gx, gy, gw, gh, DynoMonitor.ground, 5f);
            // before: the pull it is laid over (this visit's last one, or the car's last visit); now: the one just made
            var now = dynoLast;
            var before = now == null ? DynoShop.Before(S) : made > 1 ? v.pulls[made - 2] : Dyno.Last(S, car.id);
            EvLine(now != null ? now.name : ShortCarName(car).ToUpperInvariant(), 20, gx + 10f, gy - 5f, gw * 0.50f, 24f, DynoAmber, TextAnchor.MiddleLeft, false, on);
            if (before != null) EvLine(v.pulls.Contains(before) ? "THE PULL BEFORE" : "LAST TIME: " + Dyno.DayWord(before.day), 20, gx + gw * 0.53f, gy - 5f, gw * 0.47f - 10f, 24f, DynoGrey, TextAnchor.MiddleRight, false, on);
            var plot = PcRect(on, "DynoPlot", gx + 6f, gy - 30f, gw - 12f, gh - 34f, Color.clear);
            var behind = new List<DynoRun>();
            if (before != null) behind.Add(before);
            dynoChart = DynoChart.Into(plot, (s, size, wx, wy, ww, wh, c, a, bold) => PcText(s, size, wx, wy, ww, wh, c, a, bold, on), gx + 6f, gy - 30f, gw - 12f, gh - 34f, behind, DynoMonitor, dynoGuess);
            if (dynoRoll != null) dynoChart.Live(dynoRoll.made, DynoAmber, dynoPhase == DynoPulling);
        }
        Vector4 dynoGlass;

        static void DynoFill(RectTransform rt) { rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one; rt.offsetMin = rt.offsetMax = Vector2.zero; }
        /// <summary>How the car stands to the camera: its driven end nearer.</summary>
        static float DynoYaw(CarSpec spec) => spec.drv == "FF" ? 232f : 308f;

        // =================== the pull ===================

        void DynoEngineOn(DynoVisit v, OwnedCar car, CarSpec spec)
        {
            if (dynoCar3 != null && dynoFor == car.id) return;
            DynoStop();
            dynoFor = car.id;
            dynoEngine = Dyno.EngineOf(car, spec);
            dynoFault = FaultCatalog.Aggregate_(car).accelMult;
            // the size of the paper: what this engine would do cool (the run itself is made when the pedal goes down)
            dynoGuess = new DynoRun();
            Dyno.Write(dynoGuess, Dyno.Pull(dynoEngine, CarController.DefaultDrivetrainEfficiency, dynoFault));
            dynoCar3 = DynoCar.Make(transform, car, spec, dynoEngine);
            if (v.heatC > 0f) dynoCar3.temp.celsius = v.heatC;
            else { dynoCar3.DroveOver(); dynoCar3.Idle(DynoShop.StrapSeconds); }
            dynoRpm = dynoEngine.idle;
            dynoPhase = DynoReady;
            dynoLift = true;
            if (dynoCar3.sound != null && v.pulls.Count == 0) dynoCar3.sound.PlayStartup(0f);
        }

        void DynoAuto()
        {
            if (dynoPhase != DynoReady && dynoPhase != DynoSpool && dynoPhase != DynoPulling) return;
            dynoAuto = true;
            if (dynoPhase == DynoReady) DynoStart();
        }

        void DynoThird()
        {
            if (dynoPhase == DynoSpool || dynoPhase == DynoPulling) { DynoSkip(); return; }
            if (DynoShop.Of(S).pulls.Count > 0) DynoDone(); else DynoLeave();
        }

        void DynoStart()
        {
            var v = DynoShop.Of(S);
            if (v.pulls.Count >= DynoShop.Pulls || dynoCar3 == null || dynoCar3.temp.celsius > DynoShop.NoMoreAtC) { dynoAuto = false; return; }
            dynoPhase = DynoSpool;
            dynoClock = 0f;
            dynoLast = null;
            dynoLeaveArmed = false;
            dynoSaid = dynoAuto ? "Stand back. I've got it." : "Keep your foot in it.";
            if (dynoThirdT != null) dynoThirdT.text = "SKIP TO THE END";
            var car3 = dynoCar3;
            dynoRoll = new Dyno.Roll(dynoEngine, CarController.DefaultDrivetrainEfficiency, dynoFault, car3.Heat);
            dynoRoll.Next();
            DynoGlass();   // (the last curve goes grey)
        }

        /// <summary>Off the pedal in the middle: nothing is written down.</summary>
        void DynoLift()
        {
            int rpm = Mathf.RoundToInt(dynoRpm / 50f) * 50;
            bool began = dynoPhase == DynoPulling;
            dynoSaid = began ? "You lifted at " + Dyno.Thousands(rpm) + ". That one doesn't count." : "You lifted. Go when you're ready.";
            DynoEnd();
        }

        void DynoSkip()
        {
            while (!dynoRoll.Done && dynoCar3.temp.celsius < DynoShop.LiftAtC) dynoRoll.Next();
            DynoFinish();
        }

        void DynoFinish()
        {
            var v = DynoShop.Of(S);
            var car = DynoShop.CarOf(S);
            dynoRpm = dynoRoll.Last.rpm;
            if (!dynoRoll.Done) dynoSaid = "I shut it down. Look at the needle.";
            else
            {
                var before = v.pulls.Count > 0 ? v.pulls[v.pulls.Count - 1] : null;
                dynoLast = Dyno.Paper(S, car, CarCatalog.Get(car), dynoRoll.made, DynoShop.Before(S));
                v.pulls.Add(dynoLast);
                dynoSaid = DynoShop.Versus(before, dynoLast);
            }
            // what the pull cost the car, as a drive's: the coolant is measured, the red costs the engine
            var t = dynoCar3.temp;
            car.coolant = Mathf.Clamp(t.coolantPct, 0f, 100f);
            if (t.EngineDamage > dynoDamage) { car.engine = Mathf.Max(0f, car.engine - (t.EngineDamage - dynoDamage)); dynoDamage = t.EngineDamage; }
            DynoEnd();
        }
        float dynoDamage;

        void DynoEnd()
        {
            dynoPhase = DynoCoast;
            dynoRpmEnd = dynoRpm;
            dynoClock = 0f;
            dynoAuto = false;
            dynoLift = true;
            var v = DynoShop.Of(S);
            v.heatC = dynoCar3.temp.celsius;
            LifeSimManager.Save();
            focusAfterRebuild = v.pulls.Count >= DynoShop.Pulls ? "dyno_third" : "dyno_hold";
            Rebuild();
        }

        /// <summary>From Update, before the page's keys. True = the key was the dyno's.</summary>
        bool DynoTick()
        {
            if (tab != "dyno" || dynoCar3 == null || dynoHold == null) return false;
            float dt = Mathf.Clamp(Time.unscaledDeltaTime, 0f, 0.1f);
            var pad = UnityEngine.InputSystem.Gamepad.current;
            var kb = UnityEngine.InputSystem.Keyboard.current;
            bool busy = OverUp || bench != null && bench.IsOpen || settings != null && settings.IsOpen;   // (something lies over the page)
            bool can = !busy && dynoHold.GetComponent<Button>().interactable;
            bool held = can && (dynoHold.Held || pad != null && pad.rightTrigger.ReadValue() > 0.4f || kb != null && kb.wKey.isPressed);
            bool auto = can && (pad != null && pad.buttonNorth.wasPressedThisFrame || kb != null && kb.oKey.wasPressedThisFrame);
            if (!held) dynoLift = false;
            if (auto) DynoAuto();
            if (dynoPhase == DynoReady && held && !dynoLift) DynoStart();
            float pedal = 0f;
            switch (dynoPhase)
            {
                case DynoSpool:
                    if (!held && !dynoAuto) { DynoLift(); break; }
                    dynoClock += dt;
                    pedal = 0.4f;
                    dynoRpm = Mathf.Lerp(dynoEngine.idle, dynoRoll.Last.rpm, Mathf.SmoothStep(0f, 1f, dynoClock / SpoolSeconds));
                    if (dynoClock >= SpoolSeconds) { dynoPhase = DynoPulling; dynoClock = 0f; }
                    break;
                case DynoPulling:
                    if (!held && !dynoAuto) { DynoLift(); break; }
                    dynoClock += dt;
                    pedal = 1f;
                    while (!dynoRoll.Done && dynoRoll.Due <= dynoClock && dynoCar3.temp.celsius < DynoShop.LiftAtC) dynoRoll.Next();
                    dynoRpm = dynoRoll.Last.rpm;
                    if (dynoRoll.Done || dynoCar3.temp.celsius >= DynoShop.LiftAtC) DynoFinish();
                    break;
                case DynoCoast:
                    // the drums run down; the minute between two pulls goes by with them
                    dynoClock += dt;
                    dynoRpm = Mathf.Lerp(dynoRpmEnd, dynoEngine.idle, 1f - Mathf.Pow(1f - Mathf.Clamp01(dynoClock / CoastSeconds), 1.8f));
                    dynoCar3.Idle(dt * DynoShop.RestSeconds / CoastSeconds);
                    if (dynoClock >= CoastSeconds)
                    {
                        dynoPhase = DynoReady;
                        DynoShop.Of(S).heatC = dynoCar3.temp.celsius;
                        LifeSimManager.Save();
                        if (dynoCar3.temp.celsius > DynoShop.NoMoreAtC) { focusAfterRebuild = "dyno_third"; Rebuild(); }
                    }
                    break;
            }
            if (dynoCar3 == null) return auto;
            dynoCar3.Set(dynoRpm + (dynoPhase == DynoReady ? Mathf.Sin(Time.unscaledTime * 2.1f) * 12f : 0f), pedal);
            DynoShow(pedal);
            return auto;
        }

        /// <summary>The figures of this moment onto the page.</summary>
        void DynoShow(float pedal = 0f)
        {
            if (dynoTach == null) return;
            bool pulling = dynoPhase == DynoPulling;
            dynoTach.Rpm = dynoRpm;
            var m = pulling && dynoRoll != null && dynoRoll.made.Count > 0 ? dynoRoll.Last : default;
            // running: what the drums read now. Standing: the last pull's two peaks.
            var shown = dynoLast ?? (dynoPhase == DynoReady && DynoShop.There(S) && DynoShop.Of(S).pulls.Count > 0 ? DynoShop.Of(S).pulls[DynoShop.Of(S).pulls.Count - 1] : null);
            Put(dynoHpT, pulling ? Mathf.RoundToInt(m.hp).ToString() : shown != null ? shown.Hp.ToString() : "0");
            Put(dynoTqT, pulling ? Mathf.RoundToInt(m.lbft).ToString() : shown != null ? shown.Lbft.ToString() : "0");
            Put(dynoRpmT, Dyno.Thousands(Mathf.RoundToInt(dynoRpm / 10f) * 10) + " RPM");
            float v = dynoPhase == DynoReady || dynoCar3 == null ? 0f : dynoCar3.Drum(dynoRpm) * (dynoPhase == DynoSpool ? Mathf.Clamp01(dynoClock / SpoolSeconds) : dynoPhase == DynoCoast ? 1f - Mathf.Clamp01(dynoClock / CoastSeconds) : 1f);
            Put(dynoMphT, Mathf.RoundToInt(v * 2.23694f) + " MPH");
            Put(dynoWaterT, dynoCar3 != null ? Mathf.RoundToInt(dynoCar3.Fahrenheit) + " F" : "");
            if (dynoCar3 != null) dynoWaterT.color = dynoCar3.temp.celsius > EngineTemp.RedMark ? MenuKit.Bad : Color.white;
            Put(dynoTimeT, (pulling && dynoRoll != null ? m.t : dynoLast != null ? Dyno.Seconds : 0f).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " S");
            Put(dynoSaidT, "\"" + dynoSaid + "\"");
            dynoGas.sizeDelta = new Vector2(Mathf.Max(0.01f, dynoGasW * pedal), dynoGas.sizeDelta.y);
            if (pulling && dynoChart != null) dynoChart.Live(dynoRoll.made, DynoAmber, true);
            if (viewer != null && viewer.Rolling) { viewer.RollSpeed = v; viewer.RollPush = pulling ? Mathf.Clamp01(m.lbft / 350f) : 0f; }
            void Put(Text t, string s) { if (t != null && t.text != s) t.text = s; }
        }

        // =================== where it is named ===================

        /// <summary>The calendar's two lines for a booked block.</summary>
        bool DynoBlockLines(int day, int slot, out (string, Color, string, Color) lines)
        {
            lines = default;
            if (!DynoShop.Booked(S)) return false;
            var v = DynoShop.Of(S);
            if (v.day != day || v.slot != slot) return false;
            var obs = Duty.At(S, day, slot);
            string with = DynoShop.RaceIn(S, day, slot) ? "YOUR RACE" : obs.Count > 0 ? Duty.Word(obs[0]) : null;   // (a race written in after the call)
            lines = ("DYNO", MenuKit.Accent, with != null ? "CONFLICTS WITH " + with : LifeRules.ShortName(DynoShop.CarOf(S)), with != null ? MenuKit.Bad : MenuKit.Good);
            return true;
        }

        /// <summary>The house's first button while he is due there, unless a race is waiting.</summary>
        void DynoRaceRow(bool race, ref string label, ref UnityEngine.Events.UnityAction act, ref Color bg)
        {
            if (race || !DynoShop.DueNow(S)) return;
            label = "YOU ARE DUE AT THE DYNO";
            act = () => { tab = "dyno"; Rebuild(); };
            bg = RaceBg;
        }

        /// <summary>The calendar's column for that block: the door to the appointment's page.</summary>
        bool PlannerDyno(int day, int slot, ref float y, float x, float w)
        {
            if (DynoShop.RaceIn(S, day, slot) || !DynoBlockLines(day, slot, out var says)) return false;   // (the race can be struck out there)
            EvLine(Dyno.ShopName, 26, x, y, w, 34f, Color.white);
            y -= 36f;
            EvLine(says.Item3 + "  ·  " + MenuKit.Money(DynoShop.Of(S).price) + " IN CASH", 20, x, y, w, 26f, says.Item4 == MenuKit.Bad ? MenuKit.Bad : EvSilver, TextAnchor.MiddleLeft, false, null, 0.86f);
            y -= 34f;
            bool due = DynoShop.DueNow(S);
            CdAction("Btn_DYNO_PAGE", due ? "GO TO THE DYNO" : "OPEN THE APPOINTMENT", due ? "IT IS NOW" : "DRIVE THERE WHEN IT IS ON", x, y, w, 72f, MenuKit.Accent, () => { tab = "dyno"; Rebuild(); }, null, 26);
            y -= 82f;
            return true;
        }

        /// <summary>Their page on the web.</summary>
        void SiteDyno(ref float y, float px, float pw)
        {
            PcTable(ref y, px, pw, new[] { "WHAT YOU GET", "PRICE" }, new[] { 0.72f, 0.28f }, new List<string[]>
            {
                new[] { "THREE PULLS, THE SHEET AND THE FILE", MenuKit.Money(DynoShop.Price) },
                new[] { "THE SHEET: HORSEPOWER AND TORQUE AT THE WHEELS", "INCLUDED" },
                new[] { "THE FILE, SENT TO YOUR COMPUTER", "INCLUDED" },
            }, new Color(0.13f, 0.16f, 0.19f, 1f), "");
            PcPara("Before a part goes on, and after. Any car that gets here under its own power. Morning to evening, every day.", 20, px, ref y, pw, PcInk);
        }

        /// <summary>The empty folder's one line on how to get a run, and the button for it.</summary>
        void DynoHowTo(ref float y, float x, float cw)
        {
            var place = Places.ById(Dyno.PlaceId);
            bool booked = DynoShop.Booked(S);
            var v = DynoShop.Of(S);
            PcPara(booked ? "You are booked for " + PhoneTalk.WhenSay(S, Duty.Ord(v.day, v.slot)) + ". The run will be here after that."
                          : "To get one, call " + Dyno.ShopName + " at " + place.phone + " and bring them a car. It is " + MenuKit.Money(DynoShop.Price) + ", sheet and file included.", 20, x, ref y, cw, PcInk);
            float bw = Mathf.Min(300f, cw * 0.6f);
            if (booked) PcButton("OPEN THE APPOINTMENT", x, y - 4f, bw, 38f, () => { tab = "dyno"; Rebuild(); }).gameObject.name = "Btn_dyno_open";
            else PcButton("CALL THEM", x, y - 4f, bw, 38f, () => PcCall(place)).gameObject.name = "Btn_dyno_callthem";
            y -= 46f;
        }
    }
}
