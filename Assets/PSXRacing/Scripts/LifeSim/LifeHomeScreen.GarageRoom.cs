using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using PSXRacing.Devices;

namespace PSXRacing.LifeSim
{
    /// <summary>
    /// MY CARS AS THE GARAGE ITSELF (garage153; owner, 2026-12-31, slides 10 and 11). The picture of his garage fills the page and the
    /// things in it are its buttons: the car opens its page, the tire rack the stored wheels, the pile of parts the stored parts, the tool
    /// chest (its drawer runs out) the tools, the jack and the lift put the car up, the gas can fills the tank. The INVENTORY tab and
    /// the TOOLBOX and FUEL TRUCK buttons are gone with it. One screen: the page of a thing stands beside the thing, over the same picture.
    ///
    /// Mouse and touch press a thing; the pad and the keys walk from thing to thing and down to the row of buttons (LinkGarageKeys).
    /// </summary>
    public partial class LifeHomeScreen
    {
        /// <summary>What the picture of the thing takes from the left of a page (LifeHomeScreen.ColL).</summary>
        static float leftInset;

        bool GarageUp => GarageRoom.Ready && S != null && !wizard && !deviceLayout && !GapAtTrack;
        /// <summary>The page of one of the garage's things, standing beside it.</summary>
        bool GarageThingPage(string t) => GarageUp && (t == "toolbox" || t == "parts" || t == "garagejack" || t == "garagegas" || t == "wheels" && !wheelsFromInspect);
        bool GarageRoomPage(string t) => GarageUp && t == "garage" && !garageList || GarageThingPage(t);

        /// <summary>What the tab is called: the page is the garage now.</summary>
        static string GarageWordTab => GarageRoom.Ready ? "GARAGE" : "MY CARS";

        /// <summary>A narrow window gives the thing less: the page needs its width.</summary>
        static float GarageThingW => Mathf.Clamp(MenuKit.HalfWidth * 2f * 0.30f, 240f, 380f);

        sealed class GSpot { public string id; public Button b; public DeskSpot look; public float x; }
        readonly List<GSpot> garageSpots = new List<GSpot>();
        readonly List<Button> garageBand = new List<Button>();

        /// <summary>The car the page is about: the one last looked at, else the one he is in.</summary>
        OwnedCar GarageShown()
        {
            var car = string.IsNullOrEmpty(garageShowId) ? null : S.FindCar(garageShowId);
            return car ?? S.ActiveCar ?? (S.cars.Count > 0 ? S.cars[0] : null);
        }

        /// <summary>It stands in his garage, not at a shop.</summary>
        bool InGarage(OwnedCar car) => car != null && RoomOf(car) == "Home";

        /// <summary>The picture: the whole page wide, down to its foot.</summary>
        RectTransform GaragePicture(string pick)
        {
            float W = MenuKit.HalfWidth * 2f;
            var at = MenuKit.Rect(body, "GarageRoom", new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), Vector2.zero, new Vector2(W, BodyH), Color.black);
            at.GetComponent<Image>().raycastTarget = false;
            var car = GarageShown();
            bool here = InGarage(car);
            if (here) { Viewer.ShowOwned(car, CarCatalog.Get(car)); here = Viewer.Shown != null; }
            roomCar = car;
            Viewer.CarUp = here ? StandsOn(car) : Toolbox.Raise.Ground;
            Viewer.AttachGarage(at, pick, pick == "" ? 1f : (leftInset + (W - ColWAll) * 0.5f) / W, here);
            return at;
        }
        static float ColWAll => MenuKit.HalfWidth * 2f * 0.95f;

        /// <summary>What the car stands on where it is seen: a car without wheels is on stands, whatever its raise says.</summary>
        Toolbox.Raise StandsOn(OwnedCar car)
        {
            var on = Toolbox.RaiseOf(S, car);
            return on == Toolbox.Raise.Ground && car != null && car.noWheels ? Toolbox.Raise.Stands : on;
        }

        // =================== the whole room ===================

        void BuildGarageRoom()
        {
            var pic = GaragePicture("");
            var car = GarageShown();
            bool here = InGarage(car);
            float W = MenuKit.HalfWidth * 2f, bandH = CdTight ? 84f : 96f, picH = BodyH - bandH;
            garageSpots.Clear(); garageBand.Clear();
            if (!garageWasUp) garageNames = 0f;
            // the cursor: where he was on this page, on the thing he comes back from, else on the car
            if (string.IsNullOrEmpty(focusAfterRebuild) && !garageWasUp) focusAfterRebuild = "garage_" + (garageFrom != "" ? garageFrom : "car");
            garageFrom = "";

            // ---- the things ----
            var ids = new List<string> { "car" };
            foreach (var t in GarageRoom.Things) ids.Add(t.id);
            var found = new List<(string id, Rect at, float far)>();
            foreach (var id in ids) if (Viewer.GarageSpot(id, out var r, out float far)) found.Add((id, r, far));
            found.Sort((a, b) => (b.at.width * b.at.height).CompareTo(a.at.width * a.at.height));   // (a small thing that stands in a bigger one's frame takes the press)
            var plates = new List<Rect>();
            foreach (var f in found)
            {
                float x0 = Mathf.Clamp(f.at.xMin * W, 4f, W - 4f), x1 = Mathf.Clamp(f.at.xMax * W, 4f, W - 4f);
                float y0 = Mathf.Clamp((1f - f.at.yMax) * BodyH, 4f, picH - 4f), y1 = Mathf.Clamp((1f - f.at.yMin) * BodyH, 4f, picH - 4f);
                if (x1 - x0 < 16f || y1 - y0 < 16f) continue;
                if (x1 - x0 < 48f) { float m = Mathf.Clamp((x0 + x1) * 0.5f, 28f, W - 28f); x0 = m - 24f; x1 = m + 24f; }   // (a thumb's width)
                if (y1 - y0 < 48f) { float m = Mathf.Clamp((y0 + y1) * 0.5f, 28f, picH - 28f); y0 = m - 24f; y1 = m + 24f; }
                GarageSpot(f.id, x0 - W * 0.5f, -y0, x1 - x0, y1 - y0);
            }
            // the names over all of it, none on another, the car's last (it has the most room)
            garageSpots.Sort((a, b) => (a.id == "car").CompareTo(b.id == "car"));
            foreach (var s in garageSpots) GarageName(s, W, picH, plates);

            GarageBand(car, here, W, bandH);
            if (GarageAtRest == null) return;
            garageSpots.Find(s => s.id == GarageAtRest)?.look.OnPointerEnter(null); Viewer.LightThing(GarageAtRest == "car" ? "" : GarageAtRest);
        }

        string GarageWord(string id)
        {
            switch (id)
            {
                case "car": return "OPEN THIS CAR";
                case "rack": return "STORED WHEELS" + (S.wheelRack.Count > 0 ? " (" + S.wheelRack.Count + ")" : "");
                case "parts": { int n = S.partsShelf != null ? S.partsShelf.Count : 0; return "PARTS" + (n > 0 ? " (" + n + ")" : ""); }
                case "box": return "TOOLS";
                case "jack": return "JACK";
                case "stands": return "STANDS";
                case "gas": return "GAS CAN";
                case "lift": return "LIFT";
                case "impact": return "IMPACT WRENCH";
                case "lamp": return "SHOP LAMP";
            }
            return id.ToUpperInvariant();
        }

        void GarageSpot(string id, float left, float top, float w, float h)
        {
            var rt = PcRect(body, "Btn_garage_" + id, left, top, w, h, Color.clear);
            rt.GetComponent<Image>().raycastTarget = true;
            var b = rt.gameObject.AddComponent<Button>();
            b.transition = Selectable.Transition.None;
            b.onClick.AddListener(() => GaragePick(id));
            var look = rt.gameObject.AddComponent<DeskSpot>();
            look.named = true; look.on = true;
            look.Frame(rt);
            garageSpots.Add(new GSpot { id = id, b = b, look = look, x = left + w * 0.5f });
        }

        /// <summary>How long the page has been up. The names are all there when it opens, then only the lit thing's; under a finger, which
        /// points at nothing, they stay, smaller.</summary>
        float garageNames;
        const float NamesUp = 3f, NamesFade = 0.5f;
        /// <summary>1 a finger touched last, 2 a mouse, the keys or a pad, 0 nobody yet.</summary>
        static int garageHand;
        static bool GarageTouch => garageHand == 1 || garageHand == 0 && (Application.isMobilePlatform || !Application.isPlaying && CdTight);
        float GarageNamesShown => GarageTouch ? 1f : !Application.isPlaying ? (GarageAtRest == null ? 1f : 0f) : Mathf.Clamp01((NamesUp + NamesFade - garageNames) / NamesFade);
        /// <summary>(tools) a picture of the page after the names have gone, the pointer on this thing.</summary>
        public static string GarageAtRest;

        static void GarageHand()
        {
            var ts = UnityEngine.InputSystem.Touchscreen.current; var ms = UnityEngine.InputSystem.Mouse.current;
            if (ts != null && ts.primaryTouch.press.isPressed) garageHand = 1;
            else if (ms != null && ms.delta.ReadValue().sqrMagnitude > 1f || AnyPress()) garageHand = 2;
        }

        void GarageName(GSpot s, float W, float picH, List<Rect> taken)
        {
            var rt = (RectTransform)s.b.transform;
            string words = GarageWord(s.id);
            var pi = PcRect(body, "GarageName_" + s.id, 0f, 0f, 10f, 30f, new Color(0.05f, 0.05f, 0.055f, 0.90f));
            var t = MenuKit.Label(pi, words, MenuKit.MinLabelSize, new Vector2(0.5f, 0.5f), Vector2.zero, TextAnchor.MiddleCenter, Color.white, 300f, 30f, bold: true);
            t.raycastTarget = false;
            bool small = GarageTouch;
            float pw = Mathf.Ceil(t.preferredWidth) + (small ? 10f : 24f), ph = small ? 25f : 30f;
            pi.sizeDelta = new Vector2(pw, ph); t.rectTransform.sizeDelta = new Vector2(pw, ph);
            // what is always there says its name; the bought tools say it under the pointer
            s.look.named = s.id != "impact" && s.id != "lamp"; s.look.keyed = true; s.look.shown = GarageNamesShown;
            s.look.plate = pi.GetComponent<Image>();
            float mid = Mathf.Clamp(rt.anchoredPosition.x + rt.sizeDelta.x * 0.5f - pw * 0.5f, -W * 0.5f + 6f, W * 0.5f - pw - 6f), over = rt.anchoredPosition.y + ph + 5f, under = rt.anchoredPosition.y - rt.sizeDelta.y - 5f;
            float inside = rt.anchoredPosition.y - rt.sizeDelta.y * 0.5f + ph * 0.5f;
            Rect Place(float y) => new Rect(mid, y - ph, pw, ph);   // (y down from the page's top, below zero)
            var tries = s.id == "car" ? new[] { inside, over } : s.id == "jack" ? new[] { under, inside, over } /* (its handle stands up into the parts) */ : new[] { over, under, over + 35f, under - 35f, inside };
            Rect at = default; bool ok = false;
            foreach (float y in tries)
            {
                at = Place(y); ok = at.yMax <= -4f && at.yMin >= -(picH - 4f);
                foreach (var r in taken) ok &= !r.Overlaps(at);
                if (ok) break;
            }
            for (int i = 0; !ok && i < 12; i++) { at = Place(-6f - i * 35f); ok = at.yMin >= -(picH - 4f); foreach (var r in taken) ok &= !r.Overlaps(at); }
            pi.anchoredPosition = new Vector2(at.x, at.yMax);
            if (s.look.named) taken.Add(at);
            s.look.Paint();
        }

        void GaragePick(string id)
        {
            var car = GarageShown();
            if (id == "car") { if (car == null) return; garageCarId = car.id; tab = "carmenu"; Rebuild(); return; }
            string page = GarageRoom.PageOf(id);
            if (page == null) return;
            if (car != null) garageCarId = page == "toolbox" ? S.activeCar : car.id;
            if (page == "wheels") { wheelTargetId = car != null ? car.id : S.activeCar; wheelsFromInspect = false; }
            if (page == "parts") spareSellArmed = "";
            garageFrom = id;
            tab = page; Rebuild();
        }

        /// <summary>The thing he came from: the cursor is on it again when he comes back.</summary>
        string garageFrom = "";
        /// <summary>The page before this one was the room already (an arrow, GET IN): the cursor stays where it is.</summary>
        bool garageWasUp;

        /// <summary>Under the picture's things: which car this is, the arrows to the next one, GET IN and ALL MY CARS.</summary>
        void GarageBand(OwnedCar car, bool here, float W, float h)
        {
            float top = -(BodyH - h), L = -W * 0.5f;
            var back = PcRect(body, "GarageBand", L, top, W, h, new Color(0.03f, 0.03f, 0.035f, 0.82f));
            back.GetComponent<Image>().raycastTarget = true;   // (what it covers of the picture cannot be pressed through it)
            const float G = 10f, M = 16f;
            float bh = h - 2f * 14f, x1 = W * 0.5f - M;
            var acts = new List<(string name, string cap, string sub, Color bg, UnityEngine.Events.UnityAction act)>();
            if (car != null)
            {
                bool away = CarWhere.Away(S, car), driving = car.id == S.activeCar;
                if (!here) acts.Add(("Btn_OPEN THIS CAR", "OPEN THIS CAR", null, new Color(0.62f, 0.48f, 0.12f, 1f), () => GaragePick("car")));
                acts.Add(driving ? ("Btn_IN THIS CAR", "IN THIS CAR", null, new Color(0.42f, 0.34f, 0.10f, 1f), () => Toast("already driving " + Clip(car.displayName, 30)))
                    : ("Btn_GET IN", "GET IN", null, new Color(0.20f, 0.30f, 0.24f, 1f), away ? (UnityEngine.Events.UnityAction)null : () =>
                    {
                        S.activeCar = car.id;
                        LifeSimManager.Save(); Rebuild();
                        Toast("now driving " + Clip(car.displayName, 30));
                    }));
                acts.Add(("Btn_ALL MY CARS", "ALL MY CARS (" + S.cars.Count + ")", null, CdPressBg, () => { garageList = true; Rebuild(); }));
            }
            // (what the desk holds when it is on: the old shelves only without it)
            if (Tapes.Enabled && !FootageUp) acts.Add(("Btn_tapeshelf", "TAPES (" + Tapes.Count() + ")", null, new Color(0.22f, 0.16f, 0.26f, 1f), () => { tab = "tapes"; Rebuild(); }));
            if (PcSites.On && !PcSetOn) acts.Add(("Btn_INV_prints", "PRINTED PAGES", null, CdPressBg, () => { printListPage = 0; printOpen = -1; tab = "prints"; Rebuild(); }));
            float room = (W - 2f * M) * 0.52f, bw = Mathf.Min(212f, (room - (acts.Count - 1) * G) / Mathf.Max(1, acts.Count));
            float x = x1 - acts.Count * bw - (acts.Count - 1) * G, right = x - 14f;
            foreach (var a in acts)
            {
                garageBand.Add(CdAction(a.name, a.cap, a.sub, x, top - 14f, bw, bh, a.bg, a.act, null, 22));
                x += bw + G;
            }
            float l = L + M;
            if (car == null)
            {
                EvLine("NO CAR", 26, l, top - 12f, right - l, 34f, Color.white);
                EvLine("The classifieds are in the paper, on the computer.", 20, l, top - 46f, right - l, 26f, EvSilver, TextAnchor.MiddleLeft, false);
                return;
            }
            if (S.cars.Count > 1)
            {
                int ci = Mathf.Max(0, S.cars.IndexOf(car));
                void Step(int d) { garageShowId = S.cars[(ci + d + S.cars.Count) % S.cars.Count].id; focusAfterRebuild = d < 0 ? "<" : ">"; Rebuild(); }
                garageBand.Insert(0, CdAction("Btn_<", "<", null, l, top - 14f, 50f, bh, CdPressBg, () => Step(-1), null, 28));
                garageBand.Insert(1, CdAction("Btn_>", ">", null, l + 56f, top - 14f, 50f, bh, CdPressBg, () => Step(1), null, 28));
                l += 120f;
            }
            float w = right - l;
            var spec = CarCatalog.Get(car);
            bool gone = CarWhere.Away(S, car), mine = car.id == S.activeCar;
            string name = LifeRules.ShortName(car).ToUpperInvariant();
            string where = gone ? CarWhere.Label(CarWhere.PlaceOf(S, car)) + AwayWords(car) : mine ? "YOU ARE DRIVING THIS ONE" : car.noWheels ? "NO WHEELS ON IT" : "READY TO DRIVE";
            float worst = Mathf.Min(Mathf.Min(car.engine, car.tires), Mathf.Min(car.carHP, car.paint));
            int known = KnownFaults(car);
            string state = known > 0 ? known + " KNOWN FAULT" + (known == 1 ? "" : "S") : LifeRules.ConditionLabel(worst).ToUpperInvariant();
            string count = S.cars.Count > 1 ? (S.cars.IndexOf(car) + 1) + " / " + S.cars.Count + "  ·  " : "";
            float lh = (h - 16f) / 3f;
            EvLine(name, 26, l, top - 6f, w, lh + 4f, Color.white);
            EvLine(count + where, 20, l, top - 8f - lh, w, lh, gone || car.noWheels ? MenuKit.Bad : mine ? MenuKit.Good : EvSilver, TextAnchor.MiddleLeft, true, null, 0.86f);
            EvLine("VALUE " + MenuKit.Money(CarMarket.CarValue(car)) + "  ·  FUEL " + Mathf.RoundToInt(car.fuel) + "%  ·  " + state + "  ·  " + car.odoMiles.ToString("N0") + " MI", 20,
                l, top - 8f - 2f * lh, w, lh, known > 0 || worst <= 30f ? MenuKit.Bad : EvSilver, TextAnchor.MiddleLeft, false, null, 0.86f);
        }

        /// <summary>The pad and the keys: left and right from thing to thing as they stand, down to the buttons, up to the tabs.</summary>
        void LinkGarageKeys()
        {
            garageWasUp = GarageRoomPage(tab) && !GarageThingPage(tab);
            if (!garageWasUp) return;
            var row = new List<GSpot>(garageSpots); row.RemoveAll(s => s.b == null); row.Sort((a, b) => a.x.CompareTo(b.x));
            var band = garageBand.FindAll(b => b != null && b.interactable);
            float X(Button b) { var r = (RectTransform)b.transform; return r.anchoredPosition.x + r.sizeDelta.x * (0.5f - r.pivot.x); }
            Button Near(List<Button> l, float x) { Button best = null; foreach (var b in l) if (best == null || Mathf.Abs(X(b) - x) < Mathf.Abs(X(best) - x)) best = b; return best; }
            int at = System.Array.IndexOf(tabIds, tab);
            Selectable up = at >= 0 && at < tabButtons.Count ? tabButtons[at] : tabBack;
            for (int i = 0; i < row.Count; i++)
            {
                var n = row[i].b.navigation; n.mode = Navigation.Mode.Explicit;
                n.selectOnLeft = row[(i - 1 + row.Count) % row.Count].b; n.selectOnRight = row[(i + 1) % row.Count].b;
                n.selectOnUp = up; n.selectOnDown = Near(band, row[i].x) ?? up; row[i].b.navigation = n;
            }
            var spots = row.ConvertAll(s => s.b);
            for (int i = 0; i < band.Count; i++)
            {
                var n = band[i].navigation; n.mode = Navigation.Mode.Explicit;
                n.selectOnLeft = band[(i - 1 + band.Count) % band.Count]; n.selectOnRight = band[(i + 1) % band.Count];
                n.selectOnUp = Near(spots, X(band[i])) ?? up; n.selectOnDown = up; band[i].navigation = n;
            }
            if (row.Count == 0) return;
            var car = row.Find(s => s.id == "car") ?? row[row.Count / 2];
            foreach (var b in tabButtons) { var n = b.navigation; n.mode = Navigation.Mode.Explicit; n.selectOnDown = car.b; b.navigation = n; }
        }

        /// <summary>Each frame: the thing under the pointer or the cursor is lit in the picture; no names while the camera is on its way.</summary>
        void TickGarageRoom()
        {
            if (viewer == null || garageSpots.Count == 0) return;
            if (!GarageRoomPage(tab) || GarageThingPage(tab)) { garageSpots.Clear(); viewer.LightThing(""); return; }
            string lit = "";
            GarageHand();
            if (!viewer.GarageMoving) garageNames += Mathf.Min(Time.unscaledDeltaTime, 0.1f);
            float shown = GarageNamesShown; bool pointed = false;
            foreach (var s in garageSpots) pointed |= s.look != null && s.look.Over;
            foreach (var s in garageSpots)
            {
                if (s.look == null) continue;
                s.look.hush = viewer.GarageMoving; s.look.shown = shown; s.look.quiet = pointed && !s.look.Over;
                if (s.look.Lit && (lit == "" || s.look.Over)) lit = s.id;
            }
            viewer.LightThing(lit == "car" ? "" : lit);
        }

        // =================== beside a thing ===================

        /// <summary>The page of a thing: its picture first, a dark ground under the page.</summary>
        void GarageThingGround(string page)
        {
            GaragePicture(GarageRoom.ThingOf(page, S));
            float l = ColL - 14f, r = MenuKit.HalfWidth;
            PcRect(body, "GaragePage", l, 0f, r - l, BodyH, new Color(0.03f, 0.03f, 0.035f, 0.80f));
        }

        /// <summary>TOOLS: every one there is, a line each; what is missing says who sells it, and the two ways there.</summary>
        void BuildGarageTools()
        {
            const float G = 8f;
            StripName("TOOLS");
            float y = CdTop;
            var all = Toolbox.All;
            bool shop = Toolbox.Missing(S).Count > 0;
            float shopH = shop ? (CdTight ? 92f : 112f) : 0f, h = Mathf.Min((y - CdFloor - (shop ? shopH + G : 0f) + G) / all.Length - G, 84f);
            foreach (var t in all)
            {
                bool owned = Toolbox.Owned(S, t.id);
                var p = CdPanel("Tool_" + t.id, ColL, y, ColW, h);
                float l = -ColW * 0.5f + 16f;
                string pill = owned ? "OWNED" : MenuKit.Money(t.price);
                float pw = CdPill(p, pill, ColW * 0.5f - 14f, -(h - 28f) * 0.5f, owned ? StGoodBg : StNoneBg), w = ColW - pw - 46f;
                EvLine(t.name.ToUpperInvariant(), 24, l, -(h * 0.5f - 27f), w, 28f, owned ? Color.white : EvSilver, TextAnchor.MiddleLeft, true, p);
                EvLine(EvFit(w, 20, false, t.blurb, ToolLine(t.id)), 20, l, -(h * 0.5f + 1f), w, 26f, EvSilver, TextAnchor.MiddleLeft, false, p, 0.86f);
                y -= h + G;
            }
            if (!shop) return;
            CdFrame("ToolShop", ColL, y, ColW, shopH, MenuKit.Accent, CdAmberBg);
            float pad = 14f, bh = shopH - 40f - pad, by = y - 40f, bw = (ColW - 2f * pad - G) * 0.5f;
            bool here = Toolbox.CounterRefusal(S) == null;
            EvLine(here ? "YOU ARE AT THE COUNTER OF " + CarWhere.MechanicName : EvFit(ColW - 2f * pad, 20, true, CarWhere.MechanicName + " SELLS THE REST OVER THE COUNTER", "THE REST: AT " + CarWhere.MechanicName),
                20, ColL + pad, y - 8f, ColW - 2f * pad, 26f, MenuKit.Accent);
            if (here) { CdAction("Btn_TOOLS_COUNTER", "TO THE COUNTER", null, ColL + pad, by, ColW - 2f * pad, bh, MenuKit.Accent, () => ToToolCounter(), null, 24); return; }
            ToolShopWays(ColL + pad, by, bw, bh, bh < 46f);   // (phone: no room for a second line)
        }

        /// <summary>What a tool does, where its own sentence is too long.</summary>
        static string ToolLine(string id) =>
            id == Toolbox.Jack ? "Gets the car up, to look and work underneath." : id == Toolbox.Lamp ? "+5% on every check." : id == Toolbox.Impact ? "Wheels off, to see the brakes."
            : id == Toolbox.Scope ? "+15% inside the engine." : "+15% underneath, a third quicker.";

        /// <summary>STORED WHEELS: the car they would go on, and the rack.</summary>
        void BuildGarageWheels()
        {
            const float G = 8f;
            StripName("STORED WHEELS");
            float y = CdTop;
            var car = S.FindCar(wheelTargetId) ?? GarageShown();
            var spec = CarCatalog.Get(car);
            bool can = false;
            if (car != null)
            {
                wheelTargetId = car.id;
                bool away = CarWhere.Away(S, car);
                can = WheelSets.CanFit(S, car);
                float h = 96f, l = ColL, r = ColR;
                if (S.cars.Count > 1)
                {
                    CdAction("Btn_WHEELS_PREV", "<", null, ColL, y, 54f, h, CdPressBg, () => StepWheelTarget(-1), null, 28);
                    CdAction("Btn_WHEELS_NEXT", ">", null, ColR - 54f, y, 54f, h, CdPressBg, () => StepWheelTarget(1), null, 28);
                    l += 54f + G; r -= 54f + G;
                }
                CdPanel("WheelState", l, y, r - l, h);
                EvLine(car.displayName, 24, l + 14f, y - 6f, r - l - 28f, 30f, Color.white);
                EvLine(car.noWheels ? "ON STANDS WITH NO WHEELS" : "WEARING " + WheelSets.Label(WheelSets.Current(car, spec)).ToUpperInvariant(), 20, l + 14f, y - 36f, r - l - 28f, 26f,
                    car.noWheels ? MenuKit.Bad : EvSilver, TextAnchor.MiddleLeft, true, null, 0.86f);
                EvLine(away ? "AT THE SHOP: SETS GO ON WHEN IT IS BACK" : can ? "READY: PRESS A SET TO PUT IT ON" : "TO PUT A SET ON: PUT THE CAR UP FIRST", 20, l + 14f, y - 64f, r - l - 28f, 26f, can && !away ? MenuKit.Good : MenuKit.Accent, TextAnchor.MiddleLeft, false, null, 0.86f);
                y -= h + G + 4f;
            }
            int n = S.wheelRack.Count;
            CdName("ON THE RACK  ·  " + n + (n == 1 ? " SET" : " SETS"), ColL, y, ColW);
            y -= 30f;
            if (n == 0)
            {
                CdPanel("NoWheels", ColL, y, ColW, 112f);
                CdGlyph(body, "wheel", ColL + 16f, y - 28f, 56f, MenuKit.Dim);
                CdPara(null, "No set in storage. Take a set off a car under INSPECT, WHEELS & BRAKES, and it hangs here.", ColL + 88f, y - 28f, ColW - 104f, EvSilver);
                return;
            }
            int cols = n > 6 ? 2 : 1, rows = Mathf.CeilToInt(n / (float)cols);
            float w = (ColW - (cols - 1) * G) / cols, rh = Mathf.Clamp((y - CdFloor + G) / rows - G, 38f, 60f);
            for (int i = 0; i < n; i++)
            {
                string k = S.wheelRack[i];
                CdAction("Btn_FIT_" + i, "PUT ON " + WheelSets.Label(k), null, ColL + (i % cols) * (w + G), y - (i / cols) * (rh + G), w, rh, CdPressBg, can ? (UnityEngine.Events.UnityAction)(() =>
                {
                    WheelSets.Fit(S, car, spec, k);
                    if (car == InspectTarget) inspectWheelsOff = false;
                    LifeSimManager.Save();
                    Rebuild();
                    Toast("installed " + WheelSets.Label(k));
                }) : null, null, 22);
            }
        }

        /// <summary>THE GAS CAN: what is in the tank of the car he is in, and what it costs to fill it here.</summary>
        void BuildGarageGas()
        {
            StripName("GAS CAN");
            float y = CdTop;
            var car = S.ActiveCar ?? GarageShown();
            if (car == null) { EvLine("NO CAR TO FILL", 26, ColL, y, ColW, 40f, Color.white); return; }
            CdPanel("Tank", ColL, y, ColW, 150f);
            float l = ColL + 18f, w = ColW - 36f;
            EvLine(car.displayName, 26, l, y - 12f, w, 34f, Color.white);
            EvLine("THE CAR YOU ARE IN", 20, l, y - 46f, w, 26f, EvSilver, TextAnchor.MiddleLeft, false, null, 0.86f);
            CdBar(null, l, y - 88f, w - 90f, 26f, car.fuel / 100f, car.fuel < 15f ? MenuKit.Bad : car.fuel < 40f ? MenuKit.Accent : MenuKit.Good);
            EvLine(Mathf.RoundToInt(car.fuel) + "%", 26, l + w - 78f, y - 82f, 78f, 38f, Color.white, TextAnchor.MiddleRight);
            y -= 160f;
            // (the same act and price as the fuel truck one phones for: the gas, and somebody who brings it)
            int cost = LifeRules.CallOutRefuelCost(car), gas = LifeRules.RefuelCost(car), way = cost - gas;
            bool full = car.fuel >= 99.5f, can = !full && S.money >= cost;
            CdAction("Btn_FILL THE TANK", full ? "THE TANK IS FULL" : "FILL THE TANK  ·  " + MenuKit.Money(cost),
                full ? null : !can ? "YOU HAVE " + MenuKit.Money(S.money) : way > 0 ? "GAS " + MenuKit.Money(gas) + "  +  BROUGHT TO THE HOUSE " + MenuKit.Money(way) : "GAS, BROUGHT TO THE HOUSE", ColL, y, ColW, 76f,
                MenuKit.Accent, can ? (UnityEngine.Events.UnityAction)(() => FillFromCan(car, cost)) : null, null, 26);
            y -= 90f;
            if (!full && way > 0) CdPara(null, "At a gas station you pay the " + MenuKit.Money(gas) + " only. Drive there and fill it yourself.", ColL + 2f, y, ColW - 4f, EvSilver);
        }

        void FillFromCan(OwnedCar car, int cost)
        {
            S.money -= cost;
            car.fuel = 100f;
            S.calendarLog.Add(LifeRules.LogDate(S.day) + ": gas brought to the house, tank filled - " + MenuKit.Money(cost));
            LifeSimManager.Save(); Rebuild();
            Toast("TANK FILLED - " + MenuKit.Money(cost));
        }

        /// <summary>THE JACK, or THE LIFT once there is one: the car up or down, and under it with the lamp.</summary>
        void BuildGarageJack()
        {
            var car = GarageShown();
            if (car != null && Toolbox.BestRaise(S, car) == Toolbox.Raise.Ground && Toolbox.RaiseOf(S, car) == Toolbox.Raise.Ground) { BuildGarageTools(); return; }   // (nothing to raise it: who sells it)
            bool lift = Toolbox.Owned(S, Toolbox.Lift);
            StripName(!lift ? "JACK + STANDS" : Toolbox.Owned(S, Toolbox.Jack) ? "JACK, STANDS, LIFT" : "TWO-POST LIFT");
            float y = CdTop;
            if (car == null) { EvLine("NO CAR TO PUT UP", 26, ColL, y, ColW, 40f, Color.white); return; }
            bool away = CarWhere.Away(S, car);
            var now = Toolbox.RaiseOf(S, car);
            bool up = now != Toolbox.Raise.Ground;
            CdPanel("Raise", ColL, y, ColW, 104f);
            float l = ColL + 18f, w = ColW - 36f;
            EvLine(car.displayName, 26, l, y - 14f, w, 34f, Color.white);
            EvLine(away ? CarWhere.Label(CarWhere.PlaceOf(S, car)) + ": NOT HERE" : Toolbox.RaiseName(now), 22, l, y - 54f, w, 32f, away ? MenuKit.Bad : up ? MenuKit.Good : EvSilver);
            y -= 114f;
            CdAction("Btn_RAISE", up ? "SET IT DOWN" : lift ? "PUT IT ON THE LIFT" : "PUT IT ON STANDS", null, ColL, y, ColW, 60f, up ? CdPressBg : new Color(0.16f, 0.30f, 0.34f, 1f), away ? (UnityEngine.Events.UnityAction)null : () =>
            {
                if (up && car.noWheels) { Toast("no wheels on it - fit a set from STORED WHEELS"); return; }
                var to = Toolbox.ToggleRaise(S, car);
                LifeSimManager.Save(); Rebuild();
                Toast(to == Toolbox.Raise.Ground ? "wheels back on the floor" : "the car is up, " + Toolbox.RaiseName(to).ToLowerInvariant());
            }, null, 24);
            y -= 70f;
            bool open = Inspection.OpenToday(S, car);
            CdAction("Btn_GARAGE_INSPECT", open ? "GO ON WITH THE INSPECTION" : "INSPECT IT", open ? null : "TAKES 1 TIME SLOT", ColL, y, ColW, 72f, MenuKit.Accent, away ? (UnityEngine.Events.UnityAction)null : TimedInspect(car, () => InspectFrom(car)), null, 24);
            y -= 86f;
            CdPara(null, lift ? "On the lift you see the most underneath, and it goes a third quicker." : "On stands you can look underneath. A two-post lift shows more, and it goes a third quicker.", ColL + 2f, y, ColW - 4f, EvSilver);
        }

        /// <summary>Under the car, from one of his own pages: FINISH comes back to the menu.</summary>
        void InspectFrom(OwnedCar car)
        {
            bool wasOpen = Inspection.OpenToday(S, car);
            Inspection.Enter(S, car);
            inspectComp = Inspection.Comp.Engine;
            inspectLine = null;
            garageCarId = inspectCarId = car.id;
            InspectReturnScene = -1;
            tab = "inspect";
            LifeSimManager.Save();
            Rebuild();
            Toast(wasOpen ? "back under " + Clip(car.displayName, 30) : "inspecting " + Clip(car.displayName, 30));
        }
    }
}
