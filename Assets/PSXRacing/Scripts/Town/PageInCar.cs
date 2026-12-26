using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using PSXRacing.LifeSim;

namespace PSXRacing.Town
{
    /// <summary>
    /// THE PRINTED SHEET, TAKEN ALONG (LAB "shoppc"; owner, 2026-12-25: "view the directions, location of business, and print out"):
    /// an order whose sheet came out of Tony's printer has it with him on the way. T, the pad's D-PAD LEFT or the button on the
    /// glass holds it up at the left edge and puts it away again; the drive goes on meanwhile. Nothing printed, nothing to hold up.
    /// The sheet is the printer's own (<see cref="OrderSheet"/>), so are its map and its words.
    /// </summary>
    public sealed class PageInCar : MonoBehaviour
    {
        /// <summary>Over the drive's instruments and the phone's touch panel, under a call, the machine and the pause menu.</summary>
        public const int Order = 60;
        public static PageInCar Instance { get; private set; }

        Canvas canvas;
        RectTransform key, paper;
        Text keyText;
        Printout page;
        bool held;
        string drawn = "";

        /// <summary>The sheet is before his eyes.</summary>
        public bool Held => held && page != null;
        /// <summary>He has one to hold up.</summary>
        public bool Has => page != null;
        public Canvas Glass => canvas;
        public RectTransform Paper => paper;
        public RectTransform Key => key;
        /// <summary>For the check: every word had room.</summary>
        public bool Fits { get; private set; } = true;
        /// <summary>For the check: the windows in which a word had no room.</summary>
        public string Tight = "";

        void Awake() => Instance = this;
        void OnDestroy() { if (Instance == this) Instance = null; OnFoot.FootScreen.Reading = false; }

        /// <summary>The sheet of the order on the seat, when it was printed.</summary>
        static Printout Find()
        {
            var o = PizzaRun.Aboard;
            var s = LifeSimManager.Loaded;
            if (o == null || !PizzaRun.Carrying || s == null || s.prints == null) return null;
            string title = OrderSheet.Title(o);
            for (int i = s.prints.Count - 1; i >= 0; i--)
            {
                var p = s.prints[i];
                if (p != null && p.kind == "order" && p.day >= s.day - 1 && p.title == title) return p;
            }
            return null;
        }

        [System.NonSerialized] public CarController car;
        PlayerCarInput wheel;
        OnFoot.FirstPersonWalk walk;
        OnFoot.FootTouchPanel panel;

        /// <summary>He drives or walks: no page and no call stands before him.</summary>
        bool Free()
        {
            if (PauseMenu.IsOpen || ShopScreen.Up != null || PhoneLine.Busy || DeliveryDoneScreen.Open != null) return false;
            if (!OnFoot.ForecourtMode.OnFoot)
            {
                if (wheel == null && car != null) wheel = car.GetComponent<PlayerCarInput>();
                return wheel == null || wheel.inputEnabled;
            }
            if (walk == null) walk = FindFirstObjectByType<OnFoot.FirstPersonWalk>(FindObjectsInactive.Include);
            return walk != null && walk.isActiveAndEnabled;
        }

        void Update()
        {
            var now = ShopScreen.On ? Find() : null;
            if (now != page) { page = now; held = false; drawn = ""; }
            bool show = page != null && Free();
            OnFoot.FootScreen.Reading = show && held && OnFoot.ForecourtMode.OnFoot;
            if (canvas == null) { if (!show) return; Build(); }
            if (canvas.enabled != show) canvas.enabled = show;
            if (!show) return;
            if (Pressed()) { Toggle(); OnFoot.FootScreen.Reading = held && OnFoot.ForecourtMode.OnFoot; }
            string want = Layout();
            if (want != drawn) { drawn = want; Draw(); }
        }

        static bool Pressed()
        {
            var kb = Keyboard.current;
            var pad = Gamepad.current;
            return kb != null && kb.tKey.wasPressedThisFrame || pad != null && pad.dpad.left.wasPressedThisFrame;
        }

        public void Toggle() => held = !held;

        bool Thumbs
        {
            get
            {
                if (!OnFoot.ForecourtMode.OnFoot) return TouchControls.Showing;
                if (panel == null) panel = FindFirstObjectByType<OnFoot.FootTouchPanel>(FindObjectsInactive.Include);
                return panel != null && panel.Visible;
            }
        }

        /// <summary>What the glass looks like, in a line: drawn again when it changes.</summary>
        string Layout()
        {
            var size = Size();
            return (held ? "H" : "-") + (Thumbs ? "t" : Gamepad.current != null ? "p" : "k") + (TouchControls.Showing ? "w" + Mathf.RoundToInt(GaugeCluster.RightCornerTop) : OnFoot.ForecourtMode.OnFoot ? "f" : "-") + "|" + Mathf.RoundToInt(size.x) + "x" + Mathf.RoundToInt(size.y) + "|" + page.title;
        }

        /// <summary>The window in the canvas's units.</summary>
        static Vector2 Size()
        {
            var px = MenuKit.ScreenSizeOverride.y > 0f ? MenuKit.ScreenSizeOverride : new Vector2(Screen.width, Screen.height);
            return px / Mathf.Max(0.01f, Mathf.Sqrt(px.x / 1280f * (px.y / 720f)));
        }

        void Build()
        {
            MenuKit.EnsureEventSystem();
            var go = new GameObject("PageInCar");
            go.transform.SetParent(transform, false);
            canvas = go.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = Order;
            var scaler = go.AddComponent<CanvasScaler>();   // (the units of the MENU button and the touch panel: it stands beside them)
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1280f, 720f);
            scaler.matchWidthOrHeight = 0.5f;
            go.AddComponent<GraphicRaycaster>();
            drawn = "";
        }

        const float Edge = 24f, Gap = 10f, KeyH = 40f;

        void Draw()
        {
            if (key != null) Drop(key.gameObject);
            if (paper != null) Drop(paper.gameObject);
            key = paper = null;
            var root = (RectTransform)canvas.transform;
            var size = Size();
            var menu = PauseMenu.MenuButtonSize;
            bool wheel = TouchControls.Showing;
            // ---- the button: under MENU; on a driver's phone right of it, over the wheel ----
            string words = held ? "PUT IT AWAY" : "DIRECTIONS";
            string k = Thumbs ? "" : Gamepad.current != null ? "D-PAD LEFT  " : "T  ";
            float kw = Thumbs ? 150f : Gamepad.current != null ? 268f : 176f, kh = Thumbs ? menu.y : KeyH;
            var anchor = wheel ? new Vector2(0f, 0f) : new Vector2(0f, 1f);
            float under = Edge + menu.y + Gap + (size.x < 1200f && !OnFoot.ForecourtMode.OnFoot ? 14f : 0f);   // (on a 4:3 window the line in the middle reaches this far left)
            var at = wheel ? new Vector2(Edge + menu.x + Gap, PauseMenu.MenuButtonPos(true, out _).y) : new Vector2(Edge, -under);
            var b = MenuKit.Button(root, k + words, anchor, at, new Vector2(kw, kh), Toggle, 20, new Color(0.08f, 0.08f, 0.10f, 0.72f));
            b.gameObject.name = "Btn_page";
            b.navigation = new Navigation { mode = Navigation.Mode.None };   // (the drive's sticks are not a menu's)
            key = (RectTransform)b.transform;
            if (!held) return;
            // ---- the sheet: from the button down to the lower edge. On a driver's phone over the dials, between the wheel and the picture
            // of the pizzas, under the lines at the top. On foot in the middle, the whole height. ----
            float w = Mathf.Min(430f, size.x * 0.40f), h, x, top;
            if (wheel)
            {
                float from = Mathf.Max(TouchControls.WheelInset, Edge + menu.x + Gap + kw) + Gap, to = size.x - PizzaCam.TouchInset - Gap;
                w = Mathf.Clamp(to - from, 300f, 760f);
                x = from + Mathf.Max(0f, (to - from - w) * 0.5f);
                top = 92f;
                h = size.y - top - GaugeCluster.RightCornerTop - Gap;
                if (to - from < 440f)
                {
                    // (a tablet, 4:3: no room between them; there is over the buttons, from the left edge to the picture)
                    x = Edge;
                    w = Mathf.Min(760f, to - Edge);
                    h = size.y - top - (at.y + kh + Gap);
                }
            }
            else if (OnFoot.ForecourtMode.OnFoot)
            {
                w = Mathf.Min(480f, size.x - 2f * (Edge + kw + Gap));
                x = (size.x - w) * 0.5f;
                top = Edge;
                h = size.y - 2f * Edge;
            }
            else
            {
                x = Edge;
                top = under + kh + Gap;
                h = size.y - top - Edge;
            }
            var shade = MenuKit.Rect(root, "PageShade", new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(x, -top), new Vector2(w, h), new Color(0f, 0f, 0f, 0.35f));
            shade.GetComponent<Image>().raycastTarget = false;
            paper = shade;
            var sheet = MenuKit.Rect(shade, "PageSheet", new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(-4f, 4f), new Vector2(w, h), new Color(0.97f, 0.96f, 0.92f, 1f));
            sheet.GetComponent<Image>().raycastTarget = false;
            Fits = OrderSheet.Into(sheet, page, w, h);
            if (!Fits) Tight += " " + Mathf.RoundToInt(size.x) + "x" + Mathf.RoundToInt(size.y) + (wheel ? " touch" : "") + ": " + Mathf.RoundToInt(w) + "x" + Mathf.RoundToInt(h);
        }

        static void Drop(GameObject g)
        {
            g.SetActive(false);
            if (Application.isPlaying) Destroy(g); else DestroyImmediate(g);
        }
    }
}
