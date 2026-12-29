using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using PSXRacing.Devices;
using PSXRacing.LifeSim;
using PcKit = PSXRacing.LifeSim.LifeHomeScreen.PcKit;

namespace PSXRacing.Town
{
    /// <summary>
    /// THE COMPUTER AT TONY'S (LAB "shoppc"; owner, 2026-12-25: "I'd also like a computer at the restaurant, so the player can view
    /// the directions, location of business, and print out (just like at home)", "start work at computer or answering phone").
    ///
    /// The same machine as at home (<see cref="DeviceStage"/>, the room round it is PcRoomShop's), and on it only what a shop has:
    /// the shift's orders at the left, the chosen one's sheet at the right - map, address, the way in words - PRINT, and TAKE IT
    /// OUT. The sheet is the one that comes out of the printer and lies with the printed pages at home (<see cref="OrderSheet"/>).
    /// The orders are TownWorld's (<see cref="TownWorld.NextOrder"/>, <see cref="TownWorld.Take"/>): the counter, the phone and
    /// this screen speak of the same one. It comes up over the town where he stands; no scene is loaded.
    ///
    /// Mouse, keyboard, pad and touch as at home; B or ESC or the corner's button stands up. On a phone the program fills the window.
    /// </summary>
    public sealed class ShopScreen : MonoBehaviour
    {
        /// <summary>LAB row "shoppc" (live): OFF = the counter hands the order over as before.</summary>
        public static bool On = System.Environment.GetEnvironmentVariable("PSX_SHOPPC") != "0";
        /// <summary>Over everything the town draws, under a call (PhoneOver) and the pause menu.</summary>
        public const int Order = 145;

        public static ShopScreen Up { get; private set; }
        static int closedAt = -1;
        /// <summary>The keys are this page's (and were, in the frame it closed): the pause menu stands back.</summary>
        public static bool HasKeys => Up != null || closedAt == Time.frameCount;

        public TownWorld world;
        public System.Action onClosed;

        Canvas canvas;
        RectTransform page;
        DeviceStage stage;
        PizzaRun.Order shown;
        string said = "", drawnFor = "";
        bool onDevice;
        int listPage;
        readonly HashSet<PizzaRun.Order> printed = new HashSet<PizzaRun.Order>();
        readonly List<Canvas> hidden = new List<Canvas>();
        Camera street;
        int streetSees;

        static LifeState S => LifeSimManager.State;

        public DeviceStage Stage => stage;
        public Canvas Page => canvas;
        public PizzaRun.Order Shown => shown;

        // =================== up and away ===================

        public void Open()
        {
            if (Up != null || world == null || S == null) return;
            Up = this;
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
            MenuKit.EnsureEventSystem();
            world.NextOrder();
            said = "";   // (what was done when he last sat here is not what is on the screen now)
            shown = PizzaRun.Aboard ?? PizzaRun.Waiting ?? (PizzaRun.Orders.Count > 0 ? PizzaRun.Orders[PizzaRun.Orders.Count - 1] : null);
            openedAt = Time.frameCount;
            HideStreet();
            // (the machine fills the window: the street behind it goes on, and is not drawn)
            street = Application.isPlaying ? Camera.main : null;
            if (street != null) { streetSees = street.cullingMask; street.cullingMask = 0; }
            canvas = MenuKit.Canvas(transform, "ShopCanvas", Order);
            OnFoot.PhoneInHand.Desk(true);
            Sit();
            Draw();
        }

        /// <summary>What the town draws on the window would stand over the machine. Who starts at the computer sits down in the frame the
        /// street's own page is still being made in: the first frames look again.</summary>
        void HideStreet()
        {
            if (!Application.isPlaying || PauseMenu.IsOpen) return;
            foreach (var c in FindObjectsByType<Canvas>(FindObjectsSortMode.None))
                if (c.isRootCanvas && c.enabled && c.renderMode == RenderMode.ScreenSpaceOverlay && c.sortingOrder < Order) { c.enabled = false; hidden.Add(c); }
        }
        int openedAt;

        public void Close()
        {
            if (Up != this) return;
            Up = null;
            closedAt = Time.frameCount;
            Stand();
            Drop(canvas != null ? canvas.gameObject : null);
            canvas = null;
            foreach (var c in hidden) if (c != null) c.enabled = true;
            hidden.Clear();
            if (street != null) street.cullingMask = streetSees;
            street = null;
            PcSounds.AtDesk(false);
            OnFoot.PhoneInHand.Desk(false);
            onClosed?.Invoke();
        }

        void OnDestroy() { if (Up == this) Close(); }

        static void Drop(Object o)
        {
            if (o == null) return;
            if (Application.isPlaying) Destroy(o); else DestroyImmediate(o);
        }

        /// <summary>The page onto the machine's tube, where the game has one.</summary>
        void Sit()
        {
            onDevice = false;
            if (!PcModel.On) return;
            if (stage == null) stage = DeviceStage.Build(transform, "pc", shop: true);
            if (stage == null) return;
            var was = MenuKit.ScreenSizeOverride;
            var feed = stage.Device.FeedPixels;
            MenuKit.ScreenSizeOverride = new Vector2(feed.x, feed.y);
            MenuKit.DesignHeightOverride = RetroPcDevice.DesignHeight;
            float column = MenuKit.DesignHeight;
            MenuKit.DesignHeightOverride = 0f;
            MenuKit.ScreenSizeOverride = was;
            stage.Caption = id => id == "phone" ? "YOUR PHONE" : "";
            stage.Picked = id => { if (id == "phone") OnFoot.PhoneInHand.Pick(); };
            stage.Enter(canvas, column, true, "<  COUNTER", Close);
            onDevice = true;
        }

        void Stand()
        {
            if (stage != null && onDevice) stage.Leave();
            onDevice = false;
        }

        // =================== every frame ===================

        void Update()
        {
            if (Up != this || canvas == null) return;
            PcSounds.AtDesk(true);
            if (Time.frameCount - openedAt < 20) HideStreet();
            if (onDevice != (PcModel.On && stage != null) || onDevice && stage.Device.Stale) { Stand(); Sit(); drawnFor = ""; }
            bool anew = drawnFor != State();
            if (anew) Draw();
            float bell = PhoneLine.Busy ? LifeHomeScreen.BellTop : 0f;
            if (bell != clearOf || anew && bell > 0f) ClearOf(bell);
            if (PauseMenu.IsOpen || PhoneLine.Busy) return;
            var kb = Keyboard.current;
            var pad = Gamepad.current;
            if (kb != null && kb.escapeKey.wasPressedThisFrame || pad != null && pad.buttonEast.wasPressedThisFrame) Close();
        }

        float clearOf;
        /// <summary>The sheet's lines the ringing panel stands on are gone while it does: its edge cuts no word in two.</summary>
        void ClearOf(float bell)
        {
            clearOf = bell;
            var sheet = page != null ? page.Find("OrderSheet") as RectTransform : null;
            if (sheet == null) return;
            var all = page.rect;
            var c = new Vector3[4];
            foreach (Transform t in sheet)
            {
                var word = t.GetComponent<Text>();
                if (word == null) continue;
                bool clear = true;
                if (bell > 0f)
                {
                    word.rectTransform.GetWorldCorners(c);
                    Vector2 low = page.InverseTransformPoint(c[0]);
                    var uv = new Vector2((low.x - all.x) / all.width, (low.y - all.y) / all.height);
                    if (onDevice) clear = stage.UvToScreen(uv, out var px) && px.y >= bell * stage.Camera.pixelRect.height;
                    else clear = uv.y >= bell;
                }
                word.enabled = clear;
            }
            if (onDevice) { stage.Device.Activity(); stage.Rewrite(); }
        }

        /// <summary>What the page shows, in one line: drawn again when it changes (an order taken on the phone, a new block of the day).</summary>
        string State()
        {
            var sb = new System.Text.StringBuilder();
            foreach (var o in PizzaRun.Orders) sb.Append((int)o.state).Append(o.byPhone ? 'p' : '.');
            return sb.Append('|').Append(PizzaRun.Orders.IndexOf(shown)).Append('|').Append(said).Append('|').Append(printed.Count).Append('|').Append(S.day).Append('/').Append(S.slotIndex)
                     .Append('|').Append(listPage).Append(LifeHomeScreen.PcNight ? 'n' : 'd').Append(onDevice ? 0 : Screen.width * 10000 + Screen.height).ToString();
        }

        // =================== the program ===================

        void Draw()
        {
            drawnFor = State();
            var held = MenuNav.Selected(canvas.transform);
            string at = held != null ? held.name : "";
            if (page != null) { page.gameObject.SetActive(false); Drop(page.gameObject); }
            var was = MenuKit.ScreenSizeOverride;
            if (onDevice)
            {
                var feed = stage.Device.FeedPixels;
                MenuKit.ScreenSizeOverride = new Vector2(feed.x, feed.y);
                MenuKit.DesignHeightOverride = RetroPcDevice.DesignHeight;
            }
            try { Build(MenuKit.HalfWidth * 2f, MenuKit.DesignHeight); }
            finally { MenuKit.DesignHeightOverride = 0f; MenuKit.ScreenSizeOverride = was; }
            if (onDevice) { stage.Device.Activity(); stage.Rewrite(); }

            var keys = MenuNav.Collect(page);
            MenuNav.Grid(keys);
            if (keys.Count == 0) return;
            var first = keys.Find(k => k.name == at) ?? keys.Find(k => k.name == "Btn_shop_take") ?? keys.Find(k => k.name == "Btn_shop_go") ?? keys[0];
            MenuNav.Select(first);
            MenuNav.Defer(MenuNav.Watch(gameObject, first), null, keys, null);
        }

        const float M = 12f, BH = 52f;

        void Build(float W, float H)
        {
            page = MenuKit.Stretch(canvas.transform, "ShopPage", Vector2.zero, Vector2.one, 0f, 0f, 0f, 0f, PcKit.Face);
            PcKit.Bevel(page, true, 3f);
            float x0 = -W * 0.5f, y = -5f;
            // ---- the title bar ----
            PcKit.Rect(page, "PcTitleBar", x0 + 5f, y, W - 10f, 36f, PcKit.Navy);
            PcKit.Press(page, "X", x0 + W - 5f - 48f, y - 3f, 44f, 30f, Close).gameObject.name = "Btn_shop_x";
            string when = LifeRules.LogDate(S.day).ToUpperInvariant() + ", " + LifeRules.SlotNames[Mathf.Clamp(S.slotIndex, 0, 5)].ToUpperInvariant();
            PcKit.Word(page, "TONY'S ORDER DESK", 22, x0 + 16f, y, 320f, 36f, Color.white, bold: true);
            PcKit.Word(page, when, 20, x0 + W - 5f - 48f - 372f, y, 360f, 36f, Color.white, TextAnchor.MiddleRight);
            y -= 36f + 8f;

            float foot = -(H - 8f), listW = Mathf.Clamp(W * 0.37f, 330f, 460f);
            List(x0 + M, y, listW, foot);
            float sx = x0 + M + listW + 12f, sw = W - 2f * M - listW - 12f;
            Sheet(sx, y, sw, foot);
        }

        /// <summary>The shift's orders: the number, where to, what, and how it stands.</summary>
        void List(float x, float y, float w, float foot)
        {
            PcKit.Word(page, "TODAY'S ORDERS", 22, x, y, w, 28f, PcKit.Ink, bold: true);
            y -= 32f;
            var all = PizzaRun.Orders;
            const float RowH = 64f, Gap = 4f;
            float room = y - (foot + BH + 10f + 60f);
            int fit = Mathf.Max(1, Mathf.FloorToInt((room - BH + Gap) / (RowH + Gap)));
            if (all.Count <= Mathf.FloorToInt((room + Gap) / (RowH + Gap))) fit = Mathf.Max(fit, all.Count);
            int pages = Mathf.Max(1, Mathf.CeilToInt(all.Count / (float)fit));
            listPage = Mathf.Clamp(listPage, 0, pages - 1);
            if (all.Count == 0)
            {
                string why = WorkSchedule.ClockOnRefusal(S);
                Say("No orders for you. " + (string.IsNullOrEmpty(why) ? "The phone is quiet." : char.ToUpperInvariant(why[0]) + why.Substring(1) + "."), x, y, w, PcKit.Ink);
            }
            // the newest on top
            for (int k = 0; k < fit; k++)
            {
                int i = all.Count - 1 - (listPage * fit + k);
                if (i < 0) break;
                var o = all[i];
                bool sel = o == shown;
                Color face = sel ? PcKit.Navy : k % 2 == 0 ? PcKit.Field : PcKit.RowAlt, ink = sel ? Color.white : PcKit.Ink, dim = sel ? Color.white : PcKit.Dim;
                var b = PcKit.Press(page, "", x, y, w, RowH, () => { shown = o; said = ""; Draw(); }, 20, face);
                b.gameObject.name = "Btn_shop_order_" + o.number;
                var on = b.transform;
                float l = -w * 0.5f;
                LifeHomeScreen.FitNoCut(PcKit.Word(on, "#" + o.number + "  " + o.name.ToUpperInvariant(), 20, l + 10f, -4f, w - 20f, 28f, ink, bold: true), w - 20f);
                string state = Word(o);
                float cw = state.Length * 13.6f + 8f;
                LifeHomeScreen.FitNoCut(PcKit.Word(on, OrderSheet.Contents(o), 20, l + 10f, -33f, w - 24f - cw, 26f, dim), w - 24f - cw);
                PcKit.Word(on, state, 20, l + w - 8f - cw, -33f, cw, 26f, dim, TextAnchor.MiddleRight);
                y -= RowH + Gap;
            }
            if (pages > 1)
            {
                float bw = (w - 8f) * 0.5f;
                PcKit.Press(page, "< NEWER", x, y, bw, BH - 6f, listPage > 0 ? () => { listPage--; Draw(); } : (UnityEngine.Events.UnityAction)null).gameObject.name = "Btn_shop_newer";
                PcKit.Press(page, "OLDER >", x + bw + 8f, y, bw, BH - 6f, listPage < pages - 1 ? () => { listPage++; Draw(); } : (UnityEngine.Events.UnityAction)null).gameObject.name = "Btn_shop_older";
            }
            // one line of what was just done, over the button
            string line = said.Length > 0 ? said : PizzaRun.Aboard != null && shown == PizzaRun.Aboard ? "The boxes are yours. The map shows the way." : "";
            if (line.Length > 0) Say(line, x, foot + BH + 10f + 54f, w, PcKit.Ink);
            PcKit.Press(page, "STAND UP", x, foot + BH, w, BH, Close, 20).gameObject.name = "Btn_shop_leave";
        }

        void Say(string s, float x, float y, float w, Color ink)
        {
            var t = MenuKit.Para(page, s, 20, new Vector2(0.5f, 1f), new Vector2(x, y), out _, TextAnchor.UpperLeft, ink, w);
            var ol = t.GetComponent<Outline>();
            if (ol != null) ol.enabled = false;
        }

        static string Word(PizzaRun.Order o) =>
            o.state == PizzaRun.OrderState.Up ? "WAITING" : o.state == PizzaRun.OrderState.Out ? "YOURS" : o.state == PizzaRun.OrderState.Done ? "TIP $" + o.tip : "LOST";

        /// <summary>The chosen order's sheet, and what can be done with it.</summary>
        void Sheet(float x, float y, float w, float foot)
        {
            float h = y - (foot + BH + 10f);
            var paper = PcKit.Rect(page, "OrderSheet", x, y, w, h, new Color(0.97f, 0.96f, 0.92f, 1f));
            PcKit.Bevel(paper, false);
            var o = shown;
            float half = (w - 10f) * 0.5f;
            if (o == null)
            {
                PcKit.Press(page, "PRINT", x, foot + BH, half, BH, null).gameObject.name = "Btn_shop_print";
                PcKit.Press(page, "TAKE IT OUT", x + half + 10f, foot + BH, half, BH, null).gameObject.name = "Btn_shop_take";
                return;
            }
            var p = OrderSheet.Page(o, world.Roads(), world.ShopAt, S);
            SheetFits = OrderSheet.Into(paper, p, w, h);
            bool has = printed.Contains(o);
            PcKit.Press(page, has ? "PRINTED" : "PRINT", x, foot + BH, half, BH, has ? (UnityEngine.Events.UnityAction)null : () => Print(o, p)).gameObject.name = "Btn_shop_print";
            var bright = new Color(1f, 0.86f, 0.30f, 1f);
            if (o.state == PizzaRun.OrderState.Out)
                PcKit.Press(page, "OUT TO THE CAR", x + half + 10f, foot + BH, half, BH, Close, 20, bright, PcKit.OnBright).gameObject.name = "Btn_shop_go";
            else
            {
                bool can = o.state == PizzaRun.OrderState.Up;
                PcKit.Press(page, "TAKE IT OUT", x + half + 10f, foot + BH, half, BH, can ? () => Take(o) : (UnityEngine.Events.UnityAction)null, 20, can ? bright : (Color?)null, can ? PcKit.OnBright : (Color?)null)
                     .gameObject.name = "Btn_shop_take";
            }
        }

        /// <summary>For the pictures' check: every word of the sheet had room.</summary>
        public bool SheetFits { get; private set; } = true;

        void Print(PizzaRun.Order o, Printout p)
        {
            LifeHomeScreen.KeepPrint(S, p);
            LifeSimManager.Save();
            printed.Add(o);
            said = "Printed. It is with your printed pages.";
            Draw();
        }

        void Take(PizzaRun.Order o)
        {
            if (world.TakeRefusal() == null && world.AskShift(() => Take(o))) return;
            string no = world.Take(o);
            // (what the counter calls out stands on this page already: the row says YOURS, the line below it the rest)
            said = no == null ? "The boxes are yours. The map shows the way." : no.Length > 0 ? no : "Not now.";
            Draw();
        }
    }
}
