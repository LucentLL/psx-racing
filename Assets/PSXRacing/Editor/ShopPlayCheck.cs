using System.Collections;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.LowLevel;
using UnityEngine.UI;
using PSXRacing.Devices;
using PSXRacing.LifeSim;
using PSXRacing.OnFoot;
using PSXRacing.Town;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// TONY'S COMPUTER, PLAYED in the real street (PhoneFootPlayCheck.RunDesk): GO TO WORK, the machine is up at once; the first
    /// order is called in over it; printed; taken out by the pad; B stands up and pauses nothing; the counter offers the
    /// machine again; ESC; the drop pays the row in the list.
    /// </summary>
    public partial class PhoneFootCheckRunner
    {
        static string Row(PizzaRun.Order o) => o == null ? "none" : "#" + o.number + " " + o.name + " " + o.state;

        IEnumerator AtTheComputer()
        {
            yield return Frames(40);
            Hands();
            yield return Frames(5);
            // ---- at home: which car, and to work ----
            menu = FindFirstObjectByType<LifeHomeScreen>();
            string first = S.activeCar;
            MenuKit.ScreenSizeOverride = new Vector2(1920, 1080);
            Call("Rebuild");
            yield return Frames(5);
            var other = Find("Btn_nowcar_work_next");
            Check(other != null, "THE JOB page offers his cars");
            if (other != null) { EventSystem.current.SetSelectedGameObject(other); yield return Press(GamepadButton.South); }
            string chosen = S.activeCar;
            Check(chosen != first, "A on the arrow: another car", S.ActiveCar?.displayName);
            yield return Shot("work_home_car", 1920, 1080, Get<Canvas>("canvas"));
            MenuKit.ScreenSizeOverride = Vector2.zero;
            Call("Rebuild");
            yield return Frames(5);
            var go = Find("Btn_now_go_work");
            Check(go != null, "THE JOB page: straight to work");
            if (go == null) { Done(); yield break; }
            StartCoroutine(Quiet());   // (nobody calls until the pictures before it are taken)
            go.GetComponent<Button>().onClick.Invoke();
            yield return Until(() => ForecourtMode.OnFoot && ShopScreen.Up != null, 150f);
            var hand = FindFirstObjectByType<PhoneInHand>();
            menu = hand != null ? hand.GetComponentInChildren<LifeHomeScreen>() : null;
            var up = ShopScreen.Up;
            Check(up != null && menu != null, "he starts at the computer, his phone with him");
            if (up == null || menu == null) { Done(); yield break; }
            var town = FindFirstObjectByType<TownWorld>();
            var walk = FindFirstObjectByType<FirstPersonWalk>(FindObjectsInactive.Include);
            Check(town.player != null && Vector3.Distance(town.player.transform.position, town.pizzaKerb.position) < 3f, "his car at the curb");
            Check(S.activeCar == chosen, "the one he chose at home", S.ActiveCar?.displayName);
            Check(!walk.enabled && !PizzaRun.ShiftOn && !PizzaRun.AtWork, "he sits; nothing is spent yet");
            Check(up.Stage != null && up.Stage.Room != null && up.Stage.Room.Shop, "the machine, in Tony's room");
            // (the machine at the size of a real window for the whole time: its room and where the phone rings go by it)
            var window = new RenderTexture(1920, 1080, 24, RenderTextureFormat.ARGB32);
            up.Stage.Camera.targetTexture = window;
            yield return Frames(30);
            var o = PizzaRun.Waiting;
            Check(o != null && up.Shown == o && up.SheetFits && o.house >= 0, "the first order is on the screen, its sheet whole", Row(o));
            foreach (var c in FindObjectsByType<Canvas>()) if (c.isRootCanvas && c.enabled && c.renderMode == RenderMode.ScreenSpaceOverlay && c.sortingOrder < ShopScreen.Order) Check(false, "nothing of the street's stands over it", c.name);
            yield return new WaitForSecondsRealtime(1f);
            yield return DeskShot("work_desk_first", 1920, 1080);
            yield return WindowOfCameras("work_window_first", window);
            var corner = FindObjectsByType<PauseMenu>(FindObjectsInactive.Include).FirstOrDefault();
            Check(corner != null && !PauseMenu.InCorner, "no MENU button stands on \"< COUNTER\"");
            Plate(town.player, "at the curb");
            if (System.Environment.GetEnvironmentVariable("PSX_DESK_FIRST") == "1") { Done(); yield break; }   // (the first screen only)

            // ---- the call, over the machine ----
            StartCoroutine(HoldBell());
            quiet = false;
            HoldRing(false);
            yield return Until(() => At(PhoneStep.Bell), 15f);
            yield return Frames(4);
            Check(At(PhoneStep.Bell) && PhoneLine.Now.matter == PhoneTalk.AboutOrder, "the first order is called in, while he sits there", PhoneLine.Now);
            Check(up.Stage.PhoneInSight && up.Stage.Room.PhoneRings, "it rings on its boxes, beside the machine");
            yield return DeskShot("work_desk_rings", 1920, 1080);
            {
                int on = 0, off = 0;
                foreach (var t in ShopScreen.Up.Page.GetComponentsInChildren<UnityEngine.UI.Text>(true))
                    if (t.transform.parent.name == "OrderSheet" && t.gameObject.activeInHierarchy) { if (t.enabled) on++; else off++; }
                Check(LifeHomeScreen.BellTop > 0f && on > 0 && off > 0, "the ringing panel cuts no line of the sheet", on + " lines stand, " + off + " under it are gone");
            }
            holdBell = false;
            yield return Type(Key.P);
            yield return Until(() => At(PhoneStep.Talk), 6f);
            Check(At(PhoneStep.Talk) && ShopScreen.Up == up, "P: he answers, the machine stays up", Get<Talk>("talk")?.Said);
            yield return DeskShot("work_desk_order", 1920, 1080);
            yield return Type(Key.Digit1);
            Check(Get<Talk>("talk") != null && Get<Talk>("talk").node == "order.bye", "1: you got it", Get<Talk>("talk")?.Said);
            yield return DeskShot("work_desk_bye", 1920, 1080);
            yield return Type(Key.Escape);
            yield return Until(() => PhoneLine.Now == null, 3f);
            Check(PhoneLine.Now == null && ShopScreen.Up == up && !PauseMenu.IsOpen, "ESC hangs up; the machine stays, nothing is paused");
            Check(o.byPhone && o.state == PizzaRun.OrderState.Up && PizzaRun.Waiting == o, "the order is his, and still on the counter", Row(o));

            // ---- printed, taken ----
            int had = S.prints != null ? S.prints.Count : 0;
            var print = Find("Btn_shop_print");
            Check(print != null && print.GetComponent<Button>().interactable, "PRINT is there");
            if (print != null) { EventSystem.current.SetSelectedGameObject(print); yield return Press(GamepadButton.South); }
            Check(S.prints != null && S.prints.Count == had + 1 && S.prints[0].kind == "order" && S.prints[0].roads != null && S.prints[0].roads.Count > 0, "A on PRINT: the page with the map is kept", S.prints != null ? S.prints.Count : 0);
            yield return Frames(4);
            Check(Find("Btn_shop_print") != null && !Find("Btn_shop_print").GetComponent<Button>().interactable, "once an order");
            yield return DeskShot("work_desk_printed", 1920, 1080);
            var take = Find("Btn_shop_take");
            Check(take != null && take.GetComponent<Button>().interactable, "TAKE IT OUT is there");
            if (take != null) { EventSystem.current.SetSelectedGameObject(take); yield return Press(GamepadButton.South); }
            Check(o.state == PizzaRun.OrderState.Out && PizzaRun.Carrying && PizzaRun.ShiftOn && PizzaRun.LocalDrop && o.byPhone, "A on it: clocked on, the boxes are his", Row(o));
            yield return Frames(4);
            Check(EventSystem.current.currentSelectedGameObject != null && EventSystem.current.currentSelectedGameObject.name == "Btn_shop_go", "the cursor goes to OUT TO THE CAR", EventSystem.current.currentSelectedGameObject);
            yield return DeskShot("work_desk_taken", 1920, 1080);
            yield return DeskShot("work_desk_taken_43", 1440, 1080);
            yield return Press(GamepadButton.East);
            Check(ShopScreen.Up == null && walk.enabled && !PauseMenu.IsOpen, "B: he stands up and walks on, nothing is paused");
            Check(Camera.main != null && Camera.main.cullingMask != 0 && Line != null && Line.show, "the street is back on the window");
            var sheet = PageInCar.Instance;
            Check(sheet != null && sheet.Has && !sheet.Held, "the printed sheet is with him, put away");
            if (sheet == null || !sheet.Has) { Done(); yield break; }
            yield return Window("work_desk_after", 1920, 1080);
            yield return Type(Key.T);
            yield return Frames(3);
            Check(sheet.Held && sheet.Fits && walk.enabled, "T on foot: it is before his eyes, every word on it", sheet.Held + " " + sheet.Fits);
            yield return Window("work_page_foot", 1920, 1080);
            yield return Window("work_page_foot_43", 1440, 1080);
            yield return Type(Key.T);
            Check(!sheet.Held, "T again: put away");

            // ---- into the car, off with the sheet ----
            var mode = ForecourtMode.Instance;
            mode.StartCoroutine((IEnumerator)typeof(ForecourtMode).GetMethod("GetIn", Any).Invoke(mode, null));   // (what the car's own door does)
            var wheel = mode.playerCar.GetComponent<PlayerCarInput>();
            yield return Until(() => !ForecourtMode.OnFoot && wheel.inputEnabled, 30f);
            yield return Frames(20);
            Check(!ForecourtMode.OnFoot && wheel.inputEnabled && sheet.Has, "in the car, the sheet with him");
            yield return Window("work_car", 1920, 1080);
            yield return Press(GamepadButton.DpadLeft);
            yield return Frames(3);
            Check(sheet.Held && sheet.Fits, "D-PAD LEFT in the car: the sheet is up, every word on it");
            yield return Window("work_page_car", 1920, 1080);
            yield return Window("work_page_car_43", 1440, 1080);
            Vector3 from = mode.playerCar.transform.position;
            float until = Time.time + 6f;
            while (Time.time < until && Vector3.Distance(from, mode.playerCar.transform.position) < 12f)
            {
                InputSystem.QueueStateEvent(pad, new GamepadState { rightTrigger = 0.7f });
                yield return null;
            }
            InputSystem.QueueStateEvent(pad, new GamepadState());
            float drove = Vector3.Distance(from, mode.playerCar.transform.position);
            Check(drove > 5f && sheet.Held, "he drives off with the sheet up", drove.ToString("0.0") + " m");
            yield return Window("work_page_drives", 1920, 1080);
            // the finger, on the button of the sheet; a driver's phone, with its wheel and pedals
            var glass = InputSystem.AddDevice<Touchscreen>();
            yield return Frames(3);
            var hud = TouchControls.Instance;
            if (hud != null)
            {
                hud.SetVisible(true);
                yield return Frames(10);
                Check(TouchControls.Showing && sheet.Held && sheet.Fits, "a driver's phone: the sheet stands between the wheel and the pedals, every word on it");
                yield return Window("work_page_touch", 2400, 1080);
                yield return Window("work_page_touch_43", 1440, 1080);
                Check(sheet.Tight == "", "every word had room in every window", sheet.Tight);
            }
            yield return Tap(glass, sheet.Key);
            Check(!sheet.Held, "a finger on PUT IT AWAY");
            yield return Tap(glass, sheet.Key);
            Check(sheet.Held, "and on DIRECTIONS: up again");
            hud?.SetVisible(false);
            InputSystem.RemoveDevice(glass);
            yield return Frames(3);
            float brake = Time.time + 8f;
            while (Time.time < brake && !ForecourtMode.OfferGetOut) { InputSystem.QueueStateEvent(pad, new GamepadState { leftTrigger = 1f }); yield return null; }
            InputSystem.QueueStateEvent(pad, new GamepadState());
            Check(ForecourtMode.RequestGetOut(), "out of the car again", mode.playerCar.speedKmh.ToString("0.0") + " km/h");
            yield return Until(() => ForecourtMode.OnFoot && walk.isActiveAndEnabled, 30f);

            // ---- the drop, and back at the counter ----
            StartCoroutine(Quiet());   // (the next order may be called in too: that is PhoneFootPlayCheck.Work's)
            PizzaRun.Delivered(60f, 4);
            PizzaRun.ClearRun();
            yield return new WaitForSecondsRealtime(1f);   // (the counter looks at the order every 0.4 s)
            yield return Frames(6);
            var hook = town.pizzaHooks[town.pizzaHooks.Length - 1];
            FootTarget offer = null;
            foreach (var t in FindObjectsByType<FootTarget>()) if (t.isActiveAndEnabled && t.onUse != null && Vector3.Distance(t.transform.position, hook.position) < 0.6f) offer = t;
            Check(offer != null && offer.action == "TODAY'S ORDERS", "the counter offers the machine", offer != null ? offer.action : "none");
            offer?.onUse();
            yield return Frames(6);
            up = ShopScreen.Up;
            if (up != null && up.Stage != null) up.Stage.Camera.targetTexture = window;
            yield return Frames(4);
            Check(up != null && PizzaRun.Orders.Count == 2 && PizzaRun.Orders[0].state == PizzaRun.OrderState.Done && up.Shown == PizzaRun.Waiting, "the drop is in the list, the next order on the screen", PizzaRun.Orders.Count);
            yield return DeskShot("work_desk_second", 1920, 1080);
            // a business is hungry: the call is theirs, on Tony's line (12-26: the page threw it away and Tony answered instead)
            var firm = PizzaRun.Waiting;
            firm.place = "tow"; firm.club = ""; firm.special = false; firm.name = HomeCalls.TowName; firm.address = "";
            var phone = FindFirstObjectByType<PhoneInHand>();
            typeof(PhoneInHand).GetField("heard", Any).SetValue(phone, firm);
            typeof(PhoneInHand).GetField("willRing", Any).SetValue(phone, true);
            StartCoroutine(HoldBell());
            quiet = false;
            HoldRing(false);
            yield return Until(() => At(PhoneStep.Bell), 15f);
            holdBell = false;
            yield return Type(Key.P);
            yield return Until(() => At(PhoneStep.Talk), 6f);
            yield return Frames(3);
            var says = Get<Talk>("talk");
            Check(says != null && says.order == firm && says.node == "order.hello" && says.place.id == "tow", "the towing company orders on Tony's line, in its own name", says?.Said);
            yield return DeskShot("work_desk_business", 1920, 1080);
            yield return Type(Key.Digit1);
            Check(firm.byPhone, "and that order is his too");
            yield return Type(Key.Escape);
            yield return Until(() => PhoneLine.Now == null, 5f);
            yield return Type(Key.Escape);
            Check(ShopScreen.Up == null && walk.enabled && !PauseMenu.IsOpen, "ESC: up again, nothing is paused");
            yield return Type(Key.Escape);
            Check(PauseMenu.IsOpen, "and ESC on his feet pauses, as ever");
            var letters = MenuKit.Font.material.mainTexture;
            Check(MenuKit.LettersAnew == 0, "from the desk at home to here the letters' sheet was made once and never laid out anew", letters.width + "x" + letters.height + ", " + MenuKit.LettersAnew + " times");
            Done();
        }

        bool quiet;
        IEnumerator Quiet()
        {
            quiet = true;
            while (quiet) { if (FindFirstObjectByType<PhoneInHand>() != null) HoldRing(true); yield return null; }
        }

        /// <summary>The window as the player has it: the world and everything on the glass.</summary>
        IEnumerator Window(string name, int w, int h)
        {
            var on = new System.Collections.Generic.List<Canvas>();
            foreach (var c in FindObjectsByType<Canvas>()) if (c.isRootCanvas && c.enabled && c.gameObject.activeInHierarchy && (c.renderMode == RenderMode.ScreenSpaceOverlay || c.GetComponentInChildren<RaceHUD>() != null) && c.GetComponent<CanvasScaler>() != null) on.Add(c);
            on.Sort((a, b) => a.sortingOrder.CompareTo(b.sortingOrder));
            // (the world is drawn at the window's size below: the small picture of it that this run shows gives way, its lines keep the window's shape)
            var small = FindObjectsByType<RawImage>().Where(r => r.name == "PSXDisplay").ToArray();
            var fit = small.Select(r => r.GetComponent<AspectRatioFitter>()).ToArray();
            float was = fit.Length > 0 && fit[0] != null ? fit[0].aspectRatio : 1f;
            foreach (var r in small) r.enabled = false;
            foreach (var f in fit) if (f != null) f.aspectRatio = w / (float)h;
            settle = 0.6f;
            yield return Shot(name, w, h, on.ToArray());
            settle = 0f;
            foreach (var r in small) if (r != null) r.enabled = true;
            foreach (var f in fit) if (f != null) f.aspectRatio = was;
        }

        IEnumerator Tap(Touchscreen glass, RectTransform on)
        {
            var c = new Vector3[4];
            on.GetWorldCorners(c);
            Vector2 at = (c[0] + c[2]) * 0.5f;
            InputSystem.QueueStateEvent(glass, new TouchState { touchId = 5, phase = UnityEngine.InputSystem.TouchPhase.Began, position = at });
            yield return Frames(3);
            InputSystem.QueueStateEvent(glass, new TouchState { touchId = 5, phase = UnityEngine.InputSystem.TouchPhase.Ended, position = at });
            yield return Frames(5);
        }

        /// <summary>What reaches the window: every camera that draws on it, into one picture, in their order (owner 12-30, slide 1: the
        /// machine was fine, and the town's own camera wiped it black after it had been drawn. The stage's picture alone cannot show that.)</summary>
        IEnumerator WindowOfCameras(string name, RenderTexture window)
        {
            var all = FindObjectsByType<Camera>().Where(c => c.isActiveAndEnabled && (c.targetTexture == null || c.targetTexture == window)).ToArray();
            var had = all.Select(c => c.targetTexture).ToArray();
            foreach (var c in all) c.targetTexture = window;
            yield return Frames(6);   // (no WaitForEndOfFrame: without a window it never comes)
            var prev = RenderTexture.active;
            RenderTexture.active = window;
            var tex = new Texture2D(window.width, window.height, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, window.width, window.height), 0, 0);
            tex.Apply();
            RenderTexture.active = prev;
            for (int i = 0; i < all.Length; i++) if (all[i] != null) all[i].targetTexture = had[i];
            var px = tex.GetPixels32();
            int black = px.Count(p => p.r < 4 && p.g < 4 && p.b < 4);
            File.WriteAllBytes(Path.Combine(PhoneFootPlayCheck.Shots, name + ".png"), tex.EncodeToPNG());
            Destroy(tex);
            Check(black < px.Length / 4, "the machine reaches the window", (100f * black / px.Length).ToString("0") + " % of it is black; " +
                  string.Join(", ", all.OrderBy(c => c.depth).Select(c => c.name + " " + c.depth)));
        }

        /// <summary>His car wears the number of its record (owner 12-30, slide 10: another one each time he drove).</summary>
        static void Plate(CarController car, string where)
        {
            var lights = car != null ? car.GetComponentInChildren<CarLights>(true) : null;
            string has = lights == null ? "no lamps" : (string)typeof(CarLights).GetMethod("WantedPlateText", Any).Invoke(lights, null), own = PlateLamps.PlateOf(S.ActiveCar);
            Check(has == own, "his own plate on the car " + where, has + ", the record's " + own);
        }

        /// <summary>The machine as it stands, with a call over it when there is one.</summary>
        IEnumerator DeskShot(string name, int w, int h)
        {
            var stage = ShopScreen.Up != null ? ShopScreen.Up.Stage : null;
            if (stage == null) { Check(false, name + ": no machine to photograph"); yield break; }
            var sizeWas = MenuKit.ScreenSizeOverride;
            var cam = stage.Camera;
            var rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32);
            var target = cam.targetTexture;
            cam.targetTexture = rt;
            yield return new WaitForSecondsRealtime(0.5f);
            stage.Frame();
            var ui = new System.Collections.Generic.List<Canvas> { stage.Chrome };
            var o = Over;
            MenuKit.ScreenSizeOverride = new Vector2(w, h);
            if (o != null) { o.Place(); Call("OverDraw"); ui.Add(o.Canvas); }
            var undo = new System.Collections.Generic.List<System.Action>();
            for (int i = 0; i < ui.Count; i++)
            {
                var c = ui[i];
                if (c == null) continue;
                var scaler = c.GetComponent<CanvasScaler>();
                var modeS = scaler.uiScaleMode; float f = scaler.scaleFactor; int layer = c.gameObject.layer;
                var all = c.GetComponentsInChildren<Transform>(true);
                foreach (var t in all) t.gameObject.layer = DeviceStage.Layer;
                c.renderMode = RenderMode.ScreenSpaceCamera; c.worldCamera = cam; c.planeDistance = 0.05f - 0.01f * i;
                scaler.uiScaleMode = CanvasScaler.ScaleMode.ConstantPixelSize; scaler.scaleFactor = h / MenuKit.DesignHeight;
                undo.Add(() =>
                {
                    if (c == null) return;
                    c.renderMode = RenderMode.ScreenSpaceOverlay; c.worldCamera = null; scaler.uiScaleMode = modeS; scaler.scaleFactor = f;
                    foreach (var t in all) if (t != null) t.gameObject.layer = layer;
                });
            }
            Canvas.ForceUpdateCanvases();
            if (o != null) o.RenderNow();
            stage.RenderNow();
            var prev = RenderTexture.active;
            RenderTexture.active = rt;
            var tex = new Texture2D(w, h, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
            tex.Apply();
            RenderTexture.active = prev;
            cam.targetTexture = target;
            File.WriteAllBytes(Path.Combine(PhoneFootPlayCheck.Shots, name + ".png"), tex.EncodeToPNG());
            Destroy(tex);
            rt.Release();
            foreach (var u in undo) u();
            MenuKit.ScreenSizeOverride = sizeWas;
            stage.Frame();
            if (o != null && o.Up) { o.Place(); Call("OverDraw"); }
            yield return Frames(3);
            PhoneFootPlayCheck.log.AppendLine("  picture " + name + ".png");
        }
    }
}
