using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace PSXRacing.LifeSim
{
    /// <summary>LAB "pcdesk" (desktop-1224): the home PC is a desktop with several windows open at once, a task bar with the
    /// game's clock, MY MACHINE, the SCRAP BIN and TRACK FILES. OFF = one page at a time, as PC140 had it.</summary>
    public static class PcWindows
    {
        public static bool On = System.Environment.GetEnvironmentVariable("PSX_PCDESK") == "1";
    }

    /// <summary>
    /// THE HOME PC'S WINDOWS (owner, 2026-12-24, slides 1 and 2: "I like the iconic "My Computer, Reycle Bin", and multiple
    /// windows").
    ///
    /// Every page the computer had is built by the builder it always had (the map, a place's site, the board, the rankings);
    /// what is new is the box it is given. A <see cref="PcWin"/> remembers where its window stands and what its page was
    /// showing; the page's old fields (pcView, pcPlace, pcPageScroll ...) are the FRONT window's, so everything that sets
    /// them - a link, a call coming back, a tool - opens or raises a window without knowing there are any.
    ///
    /// A mouse or a finger: drag the title bar, the three buttons at its right, a click on a window behind raises it, the
    /// task bar's buttons raise and put away. A pad: the cursor walks the front window, the task bar and START; LB / RB go
    /// to the next window; the right stick moves the front one; B goes a page back, then closes. Keys: TAB, PAGE UP / DOWN,
    /// ESC. On a phone a window fills the desk (ChromeFit) and the task bar is the way between them.
    /// Nothing scrolls: the pages cut themselves into screens as before.
    /// </summary>
    public partial class LifeHomeScreen
    {
        sealed class PcWin
        {
            public string key = "", title = "", icon = "site16", group = "";
            /// <summary>Where it stands: left, top (down is negative), width, height. No width = not placed yet.</summary>
            public float l, t, w, h;
            /// <summary>The height it was drawn at (a short page's window ends under its text).</summary>
            public float drawn;
            public bool max, min;
            public int born;
            public string view = "win", place = "", siteFrom = "desktop", rankPage = "ladder";
            public bool fromBoard;
            public float scroll;
            public int carShow = -1, lotFocus = -1, listPage;
            public Printout sheet;
            public RectTransform root;
        }

        readonly List<PcWin> pcWins = new List<PcWin>();   // back to front
        PcWin pcLive;
        /// <summary>The window whose page is being built (null outside), and whether it is the front one.</summary>
        PcWin pcDrawing;
        bool pcDrawFront;
        /// <summary>pcView is "win": which of the PC's own programs.</summary>
        string pcWinKey = "";
        int pcBorn;
        /// <summary>The desk under the windows, in the body's units: x left, y top (negative), width, height.</summary>
        Rect pcDeskR;
        float pcHalfW = 640f, pcColumn = 720f;
        bool pcDeskUp, pcDeskBuilt;
        RectTransform pcIconRoot, pcStartRoot, pcDialRoot;
        readonly List<Selectable> pcTaskKeys = new List<Selectable>();
        string pcNavKey = "";
        static int PcWinsMost => deviceLayout ? 6 : 8;   // (the CRT's bar has room for six buttons with their words)

        bool PcDeskOn => PcWindows.On && PcSites.On && HomeMenu.On;

        // =================== a window's page and the page's fields ===================

        void PcStore(PcWin w)
        {
            w.view = pcView; w.place = pcPlace; w.siteFrom = pcSiteFrom; w.rankPage = pcRankPage; w.fromBoard = pcFromBoard;
            w.scroll = pcPageScroll; w.carShow = pcCarShow; w.lotFocus = pcLotFocus; w.listPage = pcListPage;
        }

        void PcLoad(PcWin w)
        {
            pcView = w.view; pcPlace = w.place; pcSiteFrom = w.siteFrom; pcRankPage = w.rankPage; pcFromBoard = w.fromBoard;
            pcPageScroll = w.scroll; pcCarShow = w.carShow; pcLotFocus = w.lotFocus; pcListPage = w.listPage;
            if (w.view == "win") pcWinKey = w.key;
        }

        /// <summary>The window the page's fields ask for ("" = the bare desk).</summary>
        string PcLiveKey()
        {
            switch (pcView)
            {
                case "map": return "map";
                case "ranks": return "ranks";
                case "win": return pcWinKey;
                case "site":
                    var p = Places.ById(pcPlace);
                    if (p == null || !Places.IsKnown(S, p)) { pcView = "map"; return "map"; }
                    return p.kind == PlaceKind.Event || p.kind == PlaceKind.EventBoard ? "site:" + Places.BoardId : "site:" + p.id;
                default: return "";
            }
        }

        /// <summary>The fields were changed by a press: the window they name comes to the front, opened if it was not.</summary>
        void PcSync()
        {
            string key = PcLiveKey();
            if (key == "") { pcLive = null; return; }
            if (pcLive != null && pcLive.key == key) { PcStore(pcLive); pcLive.min = false; return; }
            if (key.StartsWith("trk:")) TrkOpen("trk:list");   // LifeHomeScreen.Tracks.cs: its four windows together
            var w = pcWins.Find(k => k.key == key);
            if (w == null)
            {
                w = new PcWin { key = key, born = ++pcBorn };
                pcWins.Add(w);
                PcWinsTrim(w);
            }
            PcRaise(w);
            pcLive = w;
            PcStore(w);
        }

        /// <summary>The task bar holds so many programs (PcWinsMost): one more closes the one furthest back.</summary>
        void PcWinsTrim(PcWin keep)
        {
            while (PcPrograms8() > PcWinsMost)
            {
                var old = pcWins.Find(k => k != keep && (k.group == "" || k.group != keep.group));
                if (old == null) return;
                PcDrop(old);
            }
        }

        int PcPrograms8()
        {
            int n = 0;
            var seen = new HashSet<string>();
            foreach (var w in pcWins) if (seen.Add(w.group != "" ? w.group : w.key)) n++;
            return n;
        }

        static bool PcSame(PcWin a, PcWin b) => a != null && b != null && (a == b || (a.group != "" && a.group == b.group));

        /// <summary>To the front, with the other windows of its program behind it in the order they had.</summary>
        void PcRaise(PcWin w)
        {
            if (w.group != "")
            {
                var all = pcWins.FindAll(k => k.group == w.group && k != w);
                foreach (var k in all) { pcWins.Remove(k); pcWins.Add(k); k.min = false; }
            }
            pcWins.Remove(w);
            pcWins.Add(w);
            w.min = false;
        }

        void PcFocus(PcWin w)
        {
            if (w == null) return;
            pcStart = false;
            PcRaise(w);
            pcLive = w;
            PcLoad(w);
            Rebuild();
        }

        /// <summary>The next window down is the front one, or none is.</summary>
        void PcNextFront()
        {
            pcLive = null;
            for (int i = pcWins.Count - 1; i >= 0; i--) if (!pcWins[i].min) { pcLive = pcWins[i]; break; }
            if (pcLive != null) PcLoad(pcLive); else pcView = "desktop";
        }

        void PcDrop(PcWin w)
        {
            if (w == null) return;
            if (w.group != "") pcWins.RemoveAll(k => k.group == w.group); else pcWins.Remove(w);
        }

        void PcClose(PcWin w)
        {
            if (w == null) return;
            pcStart = false;
            // a side window of a program (a track's picture) closes alone; the program's own window takes them all along
            bool side = w.group != "" && w.key != w.group + ":list";
            if (side)
            {
                pcWins.Remove(w);
                if (pcLive == w) { var main = pcWins.Find(k => k.key == w.group + ":list"); if (main != null) { pcLive = main; PcLoad(main); } else PcNextFront(); }
            }
            else
            {
                bool was = PcSame(w, pcLive);
                PcDrop(w);
                if (was) PcNextFront();
            }
            Rebuild();
        }

        void PcMinimise(PcWin w)
        {
            if (w == null) return;
            foreach (var k in pcWins) if (PcSame(k, w)) k.min = true;
            if (PcSame(w, pcLive)) PcNextFront();
            Rebuild();
        }

        void PcShowDesk()
        {
            foreach (var k in pcWins) k.min = true;
            pcLive = null;
            pcView = "desktop";
            pcStart = false;
            Rebuild();
        }

        void PcShutDown()
        {
            pcWins.Clear();
            pcLive = null;
            pcStart = false;
            pcView = "desktop";
            tab = "main";
            Rebuild();
        }

        /// <summary>One of the PC's own programs ("mine", "bin", "sheet:.."), opened or raised.</summary>
        void PcOpenOwn(string key)
        {
            pcStart = false;
            pcView = "win";
            pcWinKey = key;
            pcPageScroll = 0f;
            tab = "computer";
            Rebuild();
        }

        /// <summary>The front window has a page behind the one it shows: an event's, back to the board; a car's, back to the line-up.</summary>
        bool PcHasBack()
        {
            if (pcView != "site") return false;
            var at = Places.ById(pcPlace);
            if (at == null) return false;
            if (pcCarShow >= 0 && (at.kind == PlaceKind.Dealer || at.kind == PlaceKind.Paper) && DealerPics.On) return true;
            return pcFromBoard && at.onBoard;
        }

        /// <summary>B / ESC on the desk. False = nothing is open: the way out to the house.</summary>
        bool PcDeskBack()
        {
            if (pcStart) { pcStart = false; Rebuild(); return true; }
            if (PcDialling) { PcDialStop(); return true; }
            if (pcLive == null) return false;
            if (PcHasBack()) { PcSiteBack(); return true; }
            if (pcView == "ranks" && pcRankPage != "ladder") { PcGoRanks("ladder"); return true; }
            PcClose(pcLive.group != "" ? pcWins.Find(k => k.key == pcLive.group + ":list") ?? pcLive : pcLive);
            return true;
        }

        /// <summary>The call is put down before it is through: the window that asked for the net does not open.</summary>
        void PcDialStop()
        {
            pcDialStart = -1f;
            pcDialStep = 0;
            PcNextFront();
            Rebuild();
        }

        // =================== the desk ===================

        /// <summary>The box the page being built has: its window's, or (LAB off) the whole of the desk.</summary>
        void PcBox(out float left, out float w, out float top, out float h)
        {
            if (pcDrawing != null) { PcBoxOf(pcDrawing, out left, out w, out top, out h); return; }
            left = ColL; w = ColW; top = -4f; h = BodyH - PcTaskH - 8f;
        }

        void PcBoxOf(PcWin k, out float left, out float w, out float top, out float h)
        {
            if (k.max || (pcCompact && k.group == "")) { left = pcDeskR.x; top = pcDeskR.y; w = pcDeskR.width; h = pcDeskR.height; }
            else { left = k.l; top = k.t; w = k.w; h = k.h; }
        }

        void BuildPcDesk()
        {
            bool dial = PcDialling;
            float H = BodyH - PcTaskH;
            pcHalfW = MenuKit.HalfWidth;
            pcColumn = MenuKit.DesignHeight;
            var desk = pcCompact ? new Rect(ColL, -4f, ColW, H - 8f) : new Rect(-pcHalfW + 8f, -4f, pcHalfW * 2f - 16f, H - 8f);
            if (Mathf.Abs(desk.width - pcDeskR.width) > 1f || Mathf.Abs(desk.height - pcDeskR.height) > 1f)
                foreach (var k in pcWins) k.w = 0f;   // another screen: every window finds its place on it again
            pcDeskR = desk;
            pcDeskUp = pcDeskBuilt = true;
            if (!dial) PcSync();
            var asked = new PcWin();
            PcStore(asked);
            asked.key = pcWinKey;

            foreach (var k in pcWins) { k.root = null; if (k.w <= 0f) PcPlace(k); }   // (before the task bar: it prints their names)
            PcDeskChrome();
            var page = body;
            pcIconRoot = PcLayer("PcDesk");
            body = pcIconRoot;
            try { PcDeskFloor(H); } finally { body = page; }

            for (int i = 0; i < pcWins.Count; i++)
            {
                var k = pcWins[i];
                if (k.min || PcCovered(i)) continue;
                pcDrawing = k;
                pcDrawFront = !dial && PcSame(k, pcLive);
                k.drawn = 0f;
                k.root = PcLayer("PcWin_" + k.key);
                PcLoad(k);
                PagerReset();
                body = k.root;
                try { PcDrawWindow(k); }
                finally { body = page; PcStore(k); pcDrawing = null; }
                if (!pcDrawFront) PcCatch(k);
            }
            pcDrawFront = false;
            PcLoad(dial ? asked : pcLive ?? new PcWin { view = "desktop" });
            if (dial) { pcView = asked.view; pcWinKey = asked.key; }

            if (dial)
            {
                PagerReset();
                pcDialRoot = PcLayer("PcDial");
                body = pcDialRoot;
                try { PcDialWindow(); } finally { body = page; }
            }
            if (pcStart)
            {
                pcStartRoot = PcLayer("PcStart");
                body = pcStartRoot;
                try { PcDeskStart(H); } finally { body = page; }
            }
        }

        /// <summary>A notice on the desk: a small message box over the clock, solid, so no word of it stands on another word.</summary>
        void PcNotice(string msg)
        {
            float most = Mathf.Min(620f, MenuKit.HalfWidth * 2f - 32f), w = Mathf.Min(most, Mathf.Ceil(EvTextW(msg, 20, true)) + 84f);   // (42 of it for its own X)
            var box = MenuKit.Rect(canvas.transform, "Toast", new Vector2(1f, 0f), new Vector2(1f, 0f), new Vector2(-6f, PcTaskH + 6f), new Vector2(w, 50f), PcFace);
            box.GetComponent<Image>().raycastTarget = false;
            FpsOverlay.MayStandAtTop(box);
            statusText = MenuKit.Para(box, msg, 20, new Vector2(0.5f, 1f), new Vector2(-w * 0.5f + 26f, -12f), out float h, TextAnchor.UpperLeft, PcInk, w - 78f, true);
            statusText.raycastTarget = false;
            var ol = statusText.GetComponent<Outline>();
            if (ol != null) ol.enabled = false;
            box.sizeDelta = new Vector2(w, h + 24f);
            var mark = MenuKit.Rect(box, "PcNoticeMark", new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(9f, 0f), new Vector2(7f, h + 8f), PcNavy);
            mark.GetComponent<Image>().raycastTarget = false;
            PcBevel(box, true, 3f);
            // its own X: a press puts it away before its time (not a stop of the pad's: it goes by itself)
            var x = MenuKit.Button(box, "", new Vector2(1f, 0.5f), new Vector2(-6f, 0f), new Vector2(36f, 34f), () => { toastExpires = 0f; TickToast(); }, 20, PcFace);
            x.gameObject.name = "Btn_notice_x";
            var xn = x.navigation; xn.mode = Navigation.Mode.None; x.navigation = xn;
            var xe = x.transform.Find("Edge");
            if (xe != null) xe.gameObject.SetActive(false);
            PcBevel((RectTransform)x.transform, true);
            float xs = Pix16(30f) * 10f / 16f;
            PixImage(x.transform, "w_close", -xs * 0.5f, -(34f - xs) * 0.5f, xs).color = PcInk;
            toastExpires = Time.unscaledTime + ToastSeconds;
        }

        /// <summary>An empty sheet over the page with the page's own coordinates (x from the middle, y down from the top).</summary>
        RectTransform PcLayer(string name)
        {
            var go = new GameObject(name, typeof(RectTransform));
            var rt = (RectTransform)go.transform;
            rt.SetParent(body, false);
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 1f);
            rt.anchoredPosition = Vector2.zero;
            rt.sizeDelta = Vector2.zero;
            return rt;
        }

        /// <summary>A window in front hides all of it: not drawn at all.</summary>
        bool PcCovered(int i)
        {
            PcBoxOf(pcWins[i], out float l, out float w, out float t, out float h);
            for (int j = i + 1; j < pcWins.Count; j++)
            {
                var f = pcWins[j];
                if (f.min) continue;
                PcBoxOf(f, out float fl, out float fw, out float ft, out float fh);
                if (!f.max && !(pcCompact && f.group == "")) { if (f.drawn <= 0f) continue; fh = f.drawn; }
                if (fl <= l + 0.5f && fl + fw >= l + w - 0.5f && ft >= t - 0.5f && ft - fh <= t - h + 0.5f) return true;
            }
            return false;
        }

        void PcDrawWindow(PcWin k)
        {
            if (k.group == "trk") { BuildTrackPane(k); return; }
            switch (k.view)
            {
                case "map": BuildPcMap(); break;
                case "ranks": BuildPcRanks(); break;
                case "site":
                    var p = Places.ById(pcPlace);
                    if (p != null) BuildPcSite(p);
                    break;
                default:
                    if (k.key == "mine") BuildMyMachine();
                    else if (k.key == "bin") BuildScrapBin();
                    else if (k.key.StartsWith("sheet:")) BuildSheetWindow(k);
                    break;
            }
            if (k.drawn <= 0f) { PcBoxOf(k, out _, out _, out _, out float h); k.drawn = h; }
        }

        /// <summary>Where a window first stands. The icons' column stays in view where there is the width for it.</summary>
        void PcPlace(PcWin k)
        {
            float dl = pcDeskR.x, dt = pcDeskR.y, dw = pcDeskR.width, dh = pcDeskR.height;
            bool crt = dw < 1000f;
            int n = (k.born - 1) % 3;
            void Put(float w, float h, float right, float down)
            {
                k.w = Mathf.Min(w, dw);
                k.h = Mathf.Min(h, dh);
                k.l = Mathf.Clamp(dl + dw - k.w - right, dl, dl + dw - k.w);
                k.t = Mathf.Clamp(dt - down, dt - dh + k.h, dt);
            }
            if (k.group == "trk") { TrackPanePlace(k); return; }
            if (k.key == "map") { k.title = "City Map"; k.icon = "map16"; Put(crt ? 900f : 1090f, crt ? 612f : dh, 0f, 0f); }
            else if (k.key == "ranks") { k.title = "Rankings"; k.icon = "ranks16"; Put(crt ? 906f : 1010f, dh - 12f, 14f, 6f); }
            else if (k.key == "mine") { k.title = "My Machine"; k.icon = "mine16"; Put(crt ? 760f : 900f, crt ? 470f : 440f, crt ? 30f : 120f, crt ? 74f : 30f); }
            else if (k.key == "bin") { k.title = "Scrap Bin"; k.icon = "bin16"; Put(620f, 400f, 60f, crt ? 200f : 70f); }
            else if (k.key.StartsWith("sheet:")) { k.title = "Printed Page"; k.icon = "sheet16"; Put(crt ? 800f : 900f, crt ? 560f : dh - 20f, 18f * n, 10f + 18f * n); }
            else
            {
                var p = Places.ById(k.place);
                k.title = p != null ? p.name : "Navigator";
                k.icon = "site16";
                if (k.key == "site:" + Places.BoardId) { k.title = "Events Board"; k.icon = "events16"; Put(crt ? 926f : 1100f, dh, 0f, 0f); }
                else if (p != null && p.kind == PlaceKind.Paper) { k.icon = "herald16"; Put(crt ? 906f : 1040f, dh, 20f, 0f); }
                else if (p != null && (p.kind == PlaceKind.Dealer || p.kind == PlaceKind.Junkyard)) Put(crt ? 880f : 1000f, crt ? dh - 20f : dh, 10f + 24f * n, crt ? 10f : 0f);
                else Put(crt ? 790f : 840f, dh - 24f - 20f * n, 10f + 26f * n, 12f + 20f * n);
            }
        }

        /// <summary>The page's frame ends here (a short page's window is as tall as its text).</summary>
        void PcFrameEnd(float bottom)
        {
            if (pcFrame != null) pcFrame.sizeDelta = new Vector2(pcFrame.sizeDelta.x, pcFrame.anchoredPosition.y - bottom);
            if (pcDrawing != null && pcFrame != null) pcDrawing.drawn = pcFrame.sizeDelta.y;
        }

        // =================== a window's frame ===================

        /// <summary>The frame and the title bar of the window being built: its small icon, its title, and at the right put
        /// away, full size, close. The bar is the handle it is dragged by. Returns the y under it.</summary>
        float PcDeskFrame(string title, float left, float top, float w, float h, float bar = 32f)
        {
            var k = pcDrawing;
            pcFrame = PcRect(body, "PcWindow", left, top, w, h, PcFace);
            pcFrame.GetComponent<Image>().raycastTarget = true;   // nothing behind a window takes a press through it
            PcBevel(pcFrame, true, 3f);
            bool front = pcDrawFront;
            var tb = PcRect(body, "PcTitleBar", left + 5f, top - 5f, w - 10f, bar, front ? PcNavy : PcNight ? new Color(0.28f, 0.29f, 0.32f, 1f) : new Color(0.46f, 0.46f, 0.48f, 1f));
            Color ink = front ? Color.white : new Color(0.90f, 0.90f, 0.90f, 1f);
            float ic = Pix16(bar - 4f);
            PixImage(body, k.icon, left + 11f, top - 5f - (bar - ic) * 0.5f, ic);
            bool side = k.group != "" && k.key != k.group + ":list";
            float bw = bar + 2f, bh = bar - 5f, x = left + w - 8f - bw, y = top - 7.5f;
            string tag = side ? "_" + k.key : "";
            PcGlyph("w_close", x, y, bw, bh, () => PcClose(k)).gameObject.name = "Btn_X" + tag;
            if (!side)
            {
                if (k.group == "" && !pcCompact)
                {
                    x -= bw + 3f;
                    PcGlyph(k.max ? "w_rest" : "w_max", x, y, bw, bh, () => { k.max = !k.max; Rebuild(); }).gameObject.name = "Btn_max";
                }
                x -= bw + (k.group == "" && !pcCompact ? 0f : 3f);
                PcGlyph("w_min", x, y, bw, bh, () => PcMinimise(k)).gameObject.name = "Btn_min";
            }
            float tl = left + 11f + ic + 8f;
            FitNoCut(PcText(title, 20, tl, top - 5f, x - tl - 8f, bar, ink, bold: true), x - tl - 8f);
            if (front && !k.max && !pcCompact)
            {
                tb.GetComponent<Image>().raycastTarget = true;
                PcDragOn(tb.gameObject, k, 0f, null);
            }
            return top - 5f - bar - 6f;
        }

        /// <summary>A 16 x 16 picture at the largest whole multiple of a screen pixel that stands in <paramref name="room"/> units.</summary>
        static float Pix16(float room)
        {
            float upp = UnitsPerPixel();
            return 16f * Mathf.Max(1, Mathf.FloorToInt(room / (16f * upp))) * upp;
        }

        Button PcGlyph(string glyph, float x, float y, float w, float h, UnityEngine.Events.UnityAction act)
        {
            var b = PcButton("", x, y, w, h, act);
            float upp = UnitsPerPixel(), s = 10f * Mathf.Max(1, Mathf.FloorToInt((h - 5f) / (10f * upp))) * upp;
            var im = PixImage(b.transform, glyph, -s * 0.5f, -(h - s) * 0.5f, s);
            im.color = PcInk;
            return b;
        }

        /// <summary>A window behind: a press anywhere on it brings it to the front, a drag on its title bar as well.</summary>
        void PcCatch(PcWin k)
        {
            PcBoxOf(k, out float l, out float w, out float t, out _);
            var c = MenuKit.Rect(k.root, "PcCatch", new Vector2(0.5f, 1f), new Vector2(0f, 1f), new Vector2(l, t), new Vector2(w, k.drawn), new Color(0f, 0f, 0f, 0f));
            c.GetComponent<Image>().raycastTarget = true;
            PcDragOn(c.gameObject, k, k.max || pcCompact ? -1f : 40f, () => PcFocus(k));
        }

        // =================== dragging ===================

        /// <summary>Where a point of the screen is on the desk, in the body's units.</summary>
        bool PcPoint(Vector2 px, out Vector2 u)
        {
            u = default;
            if (deviceUp && deviceStage != null && deviceStage.Device != null)
            {
                if (!deviceStage.Device.ScreenUV(deviceStage.PixelRay(px), out var uv)) return false;
                u = new Vector2((uv.x - 0.5f) * 2f * pcHalfW, (uv.y - 1f) * pcColumn);
                return true;
            }
            return body != null && RectTransformUtility.ScreenPointToLocalPointInRectangle(body, px, null, out u);
        }

        /// <summary><paramref name="grip"/>: only the top so many units of it are the handle (0 = all, below 0 = none).</summary>
        void PcDragOn(GameObject go, PcWin k, float grip, System.Action click)
        {
            var d = go.AddComponent<PcDrag>();
            Vector2 from = default;
            d.click = click;
            d.begin = p =>
            {
                if (grip < 0f || !PcPoint(p, out from)) return false;
                if (grip > 0f && from.y < k.t - grip) return false;
                if (k.root != null) k.root.SetAsLastSibling();
                return true;
            };
            d.move = p => { if (PcPoint(p, out var at)) PcShift(k, at - from); };
            d.end = () => PcSettle(k);
        }

        /// <summary>Move a window as it stands, kept whole on the desk.</summary>
        void PcShift(PcWin k, Vector2 by)
        {
            if (k.root == null || k.max) return;
            float h = k.drawn > 0f ? k.drawn : k.h;
            float x = Mathf.Clamp(k.l + by.x, pcDeskR.x, pcDeskR.x + pcDeskR.width - k.w);
            float y = Mathf.Clamp(k.t + by.y, Mathf.Min(pcDeskR.y, pcDeskR.y - pcDeskR.height + h), pcDeskR.y);
            k.root.anchoredPosition = new Vector2(x - k.l, y - k.t);
        }

        void PcSettle(PcWin k)
        {
            if (k.root == null) return;
            var by = k.root.anchoredPosition;
            k.l += by.x;
            k.t += by.y;
            // a short page's window keeps its foot on the desk if a longer page follows in it
            if (k.t - k.h < pcDeskR.y - pcDeskR.height) k.h = Mathf.Max(k.drawn, k.t - (pcDeskR.y - pcDeskR.height));
            PcFocus(k);
        }

        Vector2 pcStick;
        PcWin pcStickWin;

        // =================== every frame ===================

        /// <summary>The desk's own keys. True when the frame's input was used here.</summary>
        bool TickPcDesk()
        {
            if (pcDeskBuilt != PcDeskOn && (pcDeskBuilt || tab == "computer"))
            {
                pcDeskBuilt = PcDeskOn;
                pcWins.Clear();
                pcLive = null;
                if (pcView == "win") pcView = "desktop";
                Relayout();
                return true;
            }
            if (!PcDeskOn || tab != "computer" || PcDialling) return false;
            TrackTick();
            var pad = Gamepad.current;
            var kb = Keyboard.current;
            // the right stick moves the front window (a turntable or a turning track has it first)
            Vector2 st = pad != null && !pcCompact && (viewer == null || !viewer.Visible) && !TrackHasStick ? pad.rightStick.ReadValue() : Vector2.zero;
            if (st.sqrMagnitude > 0.09f && pcLive != null && !pcLive.max && !pcStart)
            {
                if (pcStickWin != pcLive) { pcStickWin = pcLive; pcStick = Vector2.zero; }
                pcStick += st * 520f * Time.unscaledDeltaTime;
                PcShift(pcLive, pcStick);
                if (pcLive.root != null) pcStick = pcLive.root.anchoredPosition;
                return false;
            }
            if (pcStickWin != null)
            {
                var w = pcStickWin;
                pcStickWin = null;
                if (w == pcLive && pcStick.sqrMagnitude > 1f) { pcStick = Vector2.zero; PcSettle(w); return true; }
                pcStick = Vector2.zero;
            }
            int step = 0;
            if (pad != null) step = pad.rightShoulder.wasPressedThisFrame ? 1 : pad.leftShoulder.wasPressedThisFrame ? -1 : 0;
            bool key = false;
            if (step == 0 && kb != null)
            {
                step = kb.pageDownKey.wasPressedThisFrame ? 1 : kb.pageUpKey.wasPressedThisFrame ? -1 : 0;
                key = step != 0;
            }
            if (step == 0) return false;
            if (pcStart) return true;
            int open = PcPrograms8();
            // The PAGE keys turn a page that has another screen first; the shoulders go from window to window first.
            if (pcLive != null && (key || open < 2) && pagerTurnAct != null && PagerInput(step)) return true;
            if (open >= 2) { PcCycle(step); return true; }
            return pcLive != null;   // (one window and no page to turn: the strip is not walked from inside a window)
        }

        /// <summary>The next program in the order they were opened, as the task bar shows them.</summary>
        void PcCycle(int step)
        {
            var list = PcTasks();
            if (list.Count == 0) return;
            int at = list.FindIndex(k => PcSame(k, pcLive));
            PcFocus(list[at < 0 ? (step > 0 ? 0 : list.Count - 1) : ((at + step) % list.Count + list.Count) % list.Count]);
        }

        /// <summary>One window a program, in the order they were opened (a program's own window speaks for it).</summary>
        List<PcWin> PcTasks()
        {
            var list = new List<PcWin>();
            foreach (var w in pcWins)
                if (w.group == "" || w.key == w.group + ":list") list.Add(w);
            list.Sort((a, b) => a.born.CompareTo(b.born));
            return list;
        }

        // =================== the pad's way round ===================

        /// <summary>What the pad's cursor walks: the Start menu alone while it is up; else the front window's page, its title
        /// bar, the task bar. With no window in front, the icons.</summary>
        List<Selectable> NavRows()
        {
            if (!pcDeskUp) return MenuNav.Collect(body);
            if (pcStart && pcStartRoot != null) return MenuNav.Collect(pcStartRoot);
            if (pcDialRoot != null) return MenuNav.Collect(pcDialRoot);
            var rows = new List<Selectable>();
            var bars = new List<Selectable>();
            if (pcLive != null)
                foreach (var w in pcWins)
                    if (w.root != null && PcSame(w, pcLive))
                        foreach (var s in MenuNav.Collect(w.root))
                            (s.name.StartsWith("Btn_X") || s.name == "Btn_min" || s.name == "Btn_max" ? bars : rows).Add(s);
            if (rows.Count + bars.Count == 0) rows.AddRange(MenuNav.Collect(pcIconRoot));
            rows.AddRange(bars);
            foreach (var t in pcTaskKeys) if (t != null) rows.Add(t);
            return rows;
        }

        /// <summary>Another window came to the front: the cursor starts at its first control, not where it was in the last one.</summary>
        void PcNavFresh()
        {
            string now = !pcDeskUp ? "" : pcStart ? "start" : pcLive != null ? (pcLive.group != "" ? pcLive.group : pcLive.key) + "|" + pcLive.place : "desk";
            if (pcDeskUp && now != pcNavKey) { navName = null; navIndex = -1; }
            pcNavKey = now;
        }

        // =================== the floor: wallpaper and icons ===================

        const string PcPaperKey = "psx.pc.paper";
        static int pcPaperPick = -1;
        static int PcPaperPick
        {
            get { if (pcPaperPick < 0) pcPaperPick = Application.isBatchMode ? 0 : Mathf.Clamp(PlayerPrefs.GetInt(PcPaperKey, 0), 0, PcDeskArt.Papers.Length - 1); return pcPaperPick; }
            set
            {
                pcPaperPick = Mathf.Clamp(value, 0, PcDeskArt.Papers.Length - 1);
                if (Application.isPlaying && !Application.isBatchMode) { PlayerPrefs.SetInt(PcPaperKey, pcPaperPick); PlayerPrefs.Save(); }
            }
        }

        /// <summary>The desk's programs, in the order the icons and START show them. Each does its job on the CRT.</summary>
        List<PcProgram> PcDeskPrograms()
        {
            var list = new List<PcProgram> { new PcProgram { id = "mine", label = "My Machine", run = () => PcOpenOwn("mine") } };
            list.Add(new PcProgram { id = "tracks", label = "Track Files", run = () => PcOpenTracks(-1) });
            list.AddRange(PcProgramsNew());   // the map, the board, the rankings, the paper
            return list;
        }

        void PcDeskFloor(float H)
        {
            var paper = PcDeskArt.Paper(PcPaperPick);
            if (paper != null)
            {
                var go = new GameObject("PcWallpaper", typeof(RectTransform));
                go.transform.SetParent(body, false);
                var ri = go.AddComponent<RawImage>();
                ri.texture = paper;
                ri.color = PcDesk;
                ri.raycastTarget = false;
                var rt = ri.rectTransform;
                rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 1f);
                rt.pivot = new Vector2(0.5f, 1f);
                rt.anchoredPosition = Vector2.zero;
                rt.sizeDelta = new Vector2(pcHalfW * 2f, H);
                float tile = 16f * Mathf.Max(1f, Mathf.Round(2.5f / UnitsPerPixel())) * UnitsPerPixel();
                ri.uvRect = new Rect(0f, 0f, pcHalfW * 2f / tile, H / tile);
            }
            float logo = PixSize(Mathf.Min(H * 0.34f, 200f));
            float lx = Mathf.Max(-logo * 0.5f, pcDeskR.x + 300f), ly = -Mathf.Max(14f, (H - logo - 50f) * 0.5f);
            PixImage(body, "logo", lx, ly, logo);
            PcText("Windoors 98", 30, lx - 70f, ly - logo - 6f, logo + 140f, 40f, Color.white, TextAnchor.MiddleCenter, true);

            var progs = PcDeskPrograms();
            float icon = PixSize(pcCompact ? 56f : 60f);
            float cellH = icon + 32f, cellW = 132f;
            int rows = Mathf.Max(1, Mathf.FloorToInt((H - 10f) / (cellH + 8f)));
            for (int i = 0; i < progs.Count; i++)
                PcDeskIcon(progs[i], pcDeskR.x + 2f + (i / rows) * (cellW + 6f), -8f - (i % rows) * (cellH + 8f), cellW, cellH, icon);
            int thrown = S.binned != null ? S.binned.Count : 0;
            PcDeskIcon(new PcProgram { id = "bin", label = "Scrap Bin", run = () => PcOpenOwn("bin") },
                pcDeskR.x + pcDeskR.width - cellW - 2f, -(H - cellH - 8f), cellW, cellH, icon, thrown > 0 ? "bin" : "bin0");
        }

        void PcDeskIcon(PcProgram pr, float left, float top, float cellW, float cellH, float icon, string pic = null)
        {
            var b = MenuKit.Button(body, "", new Vector2(0.5f, 1f), new Vector2(MenuKit.ColLeft(left, cellW), top), new Vector2(cellW, cellH), () => pr.run(), 20, PcNavy);
            var ic = b.colors;   // the tile shows only under the cursor: the 1990s selection (LifeHomeScreen.Sites.cs)
            ic.normalColor = new Color(1f, 1f, 1f, 0f);
            ic.highlightedColor = new Color(1f, 1f, 1f, 0.45f);
            ic.selectedColor = new Color(1f, 1f, 1f, pcLive == null ? 1f : 0f);
            ic.pressedColor = new Color(1.2f, 1.2f, 1.2f, 1f);
            ic.disabledColor = new Color(1f, 1f, 1f, 0f); ic.fadeDuration = 0f;   // (a fade would flash the tile at every redraw)
            b.colors = ic;
            b.gameObject.name = "Btn_icon_" + pr.id;
            var edge = b.transform.Find("Edge");
            if (edge != null) edge.gameObject.SetActive(false);
            PixImage(b.transform, pic ?? pr.id, -icon * 0.5f, -1f, icon);
            FitNoCut(PcText(pr.label, 20, -cellW * 0.5f + 2f, -icon - 3f, cellW - 4f, 26f, Color.white, TextAnchor.MiddleCenter, false, b.transform), cellW - 4f);
        }

        // =================== the task bar ===================

        /// <summary>The day and the hour, as the game's clock has them.</summary>
        string PcClock()
        {
            string d = LifeRules.DateLabel(S.day);
            int sp = d.LastIndexOf(' ');
            return (sp > 0 ? d.Substring(0, sp) : d) + "   " + TimeOfDay.At(TimeOfDay.ForSlot(S.slotIndex, S.day)).clock;
        }

        void PcDeskChrome()
        {
            bodyBottomInset = PcTaskH;
            bodyViewport.offsetMin = new Vector2(bodyViewport.offsetMin.x, PcTaskH);
            var back = bodyViewport.GetComponent<Image>();
            if (back != null) back.color = PcDesk;
            pcTaskbar = MenuKit.Stretch(canvas.transform, "PcTaskbar", new Vector2(0f, 0f), new Vector2(1f, 0f), 0f, 0f, 0f, PcTaskH, PcFace);
            PcBevel(pcTaskbar, true);
            pcTaskKeys.Clear();
            float full = MenuKit.HalfWidth * 2f, ch = PcTaskH - 8f;

            RectTransform Cell(string name, float x, float w, bool raised, UnityEngine.Events.UnityAction act, out Button b)
            {
                var rt = MenuKit.Rect(pcTaskbar, name, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(x, 0f), new Vector2(w, ch), PcFace);
                var img = rt.GetComponent<Image>();
                img.raycastTarget = act != null;
                // a finger's target: the bar's whole height
                img.raycastPadding = new Vector4(0f, -4f, 0f, -4f);
                PcBevel(rt, raised);
                b = null;
                if (act == null) return rt;
                b = rt.gameObject.AddComponent<Button>();
                b.targetGraphic = img;
                var c = b.colors;
                c.normalColor = Color.white;
                c.highlightedColor = new Color(1.12f, 1.12f, 1.18f);
                c.pressedColor = new Color(0.85f, 0.85f, 0.85f);
                c.selectedColor = new Color(1.60f, 1.30f, 0.60f);
                b.colors = c;
                b.onClick.AddListener(act);
                return rt;
            }
            Text Word(RectTransform cell, string s, float at, float w, bool bold, TextAnchor a = TextAnchor.MiddleLeft)
            {
                var t = MenuKit.Label(cell, s, 20, new Vector2(0f, 0.5f), new Vector2(a == TextAnchor.MiddleRight ? at + w : at, 0f), a, PcInk, w, ch, bold);
                var ol = t.GetComponent<Outline>();
                if (ol != null) ol.enabled = false;
                return t;
            }
            float ic = Pix16(ch - 2f);
            void Pic(RectTransform cell, string id, float at) =>
                PixImage(cell, id, at - cell.sizeDelta.x * 0.5f, -(ch - ic) * 0.5f, ic);

            var start = Cell("PcStart", 4f, 108f, !pcStart, PcToggleStart, out pcStartBtn);
            Pic(start, "logo16", 7f);
            Word(start, "Start", 7f + ic + 7f, 62f, true);

            // the tray: the money where the house's header is not on screen, the line when it is up, the date and the clock
            // (more than four programs: the hour alone, so that every button has room for its word)
            var tasks = PcTasks();
            string clock = PcClock(), money = deviceLayout || pcCompact ? MenuKit.Money(S.money) : "";
            if (tasks.Count > 4 && !pcCompact) clock = TimeOfDay.At(TimeOfDay.ForSlot(S.slotIndex, S.day)).clock;
            float cw = Mathf.Ceil(EvTextW(clock, 20, false)) + 6f, mw = money.Length > 0 ? Mathf.Ceil(EvTextW(money, 20, false)) + 6f : 0f;
            float trayW = 10f + (mw > 0f ? mw + 12f : 0f) + (PcOnline ? ic + 10f : 0f) + cw + 6f;
            var tray = Cell("PcTray", full - 4f - trayW, trayW, false, null, out _);
            float tx = 10f;
            if (mw > 0f) { Word(tray, money, tx, mw, false).gameObject.name = "PcMoney"; tx += mw + 12f; }
            if (PcOnline) { Pic(tray, "lol16", tx); tx += ic + 10f; }
            Word(tray, clock, tx, cw, false).gameObject.name = "PcClock";

            // one button a program that is open; the front one is pressed in
            float x0 = 4f + 108f + 8f, room = full - 4f - trayW - 8f - x0;
            if (tasks.Count > 0)
            {
                float bw = Mathf.Min(196f, (room - 4f * (tasks.Count - 1)) / tasks.Count);
                for (int i = 0; i < tasks.Count; i++)
                {
                    var w = tasks[i];
                    bool front = PcSame(w, pcLive) && !PcDialling;
                    var c = Cell("Btn_task_" + w.key, x0 + i * (bw + 4f), bw, !front, () => { if (PcSame(w, pcLive) && !pcStart) PcMinimise(w); else PcFocus(w); }, out var b);
                    pcTaskKeys.Add(b);
                    float wordW = bw - 7f - ic - 6f - 5f;
                    string label = PcTaskWord(w, wordW);
                    Pic(c, w.icon, label.Length > 0 ? 7f : (bw - ic) * 0.5f);
                    if (label.Length > 0) FitNoCut(Word(c, label, 7f + ic + 6f, wordW, front), wordW);
                }
            }
            else if (room > 300f)
            {
                var hint = MenuKit.Label(pcTaskbar, "START: Y / TAB      BACK: B / ESC", 20, new Vector2(0f, 0.5f), new Vector2(x0 + 4f, 0f), TextAnchor.MiddleLeft, PcDim, room - 8f, ch);
                var hol = hint.GetComponent<Outline>();
                if (hol != null) hol.enabled = false;
                if (hint.preferredWidth > room - 8f) hint.gameObject.SetActive(false);
            }
        }

        /// <summary>A program's one short word, for a crowded task bar.</summary>
        static string PcTaskShort(PcWin w)
        {
            switch (w.key)
            {
                case "map": return "Map";
                case "ranks": return "Ranks";
                case "mine": return "Machine";
                case "bin": return "Bin";
                case "trk:list": return "Tracks";
            }
            if (w.key.StartsWith("sheet:")) return "Page";
            var p = Places.ById(w.place);
            switch (p != null ? p.kind : PlaceKind.Hidden)
            {
                case PlaceKind.Paper: return "Herald";
                case PlaceKind.Dealer: return "Dealer";
                case PlaceKind.Junkyard: return "Salvage";
                case PlaceKind.Mechanic: return "Garage";
                case PlaceKind.Paint: return "Paint";
                case PlaceKind.Club: return "Club";
                case PlaceKind.Event: return "Event";
                case PlaceKind.EventBoard: return "Events";
                case PlaceKind.Tow: return "Tow";
                case PlaceKind.Taxi: return "Taxi";
                case PlaceKind.Insurer: return "Policy";
                default: return "Site";
            }
        }

        /// <summary>A task button's words, whole or not at all: the title, else its short word, else its first words.</summary>
        static string PcTaskWord(PcWin w, float room)
        {
            string s = w.title;
            if (EvTextW(s, 20, true) * 0.86f > room && EvTextW(PcTaskShort(w), 20, true) * 0.86f <= room) return PcTaskShort(w);
            while (s.Length > 0)
            {
                if (EvTextW(s, 20, true) * 0.86f <= room) return s;   // (17 units is the smallest type FitNoCut takes)
                int sp = s.LastIndexOf(' ');
                if (sp <= 0) return "";
                s = s.Substring(0, sp).TrimEnd('-', ',', '&', ' ');
            }
            return "";
        }

        // =================== START ===================

        void PcDeskStart(float H)
        {
            // a press anywhere else puts the menu away
            var all = MenuKit.Rect(body, "PcStartAway", new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), Vector2.zero, new Vector2(pcHalfW * 2f, H), new Color(0f, 0f, 0f, 0f));
            all.GetComponent<Image>().raycastTarget = true;
            all.gameObject.AddComponent<PcClick>().act = () => { pcStart = false; Rebuild(); };

            var items = new List<(string name, string icon, string label, UnityEngine.Events.UnityAction act)>();
            foreach (var pr in PcDeskPrograms()) { var run = pr.run; items.Add(("Btn_start_" + pr.id, pr.id + "16", pr.label, () => run())); }
            items.Add(("Btn_start_bin", "bin16", "Scrap Bin", () => PcOpenOwn("bin")));
            int programs = items.Count;
            items.Add(("Btn_start_theme", "", PcNight ? "Light Colors" : "Dark Colors", () => { PcNight = !PcNight; Rebuild(); }));
            items.Add(("Btn_start_desk", "", "Show the Desktop", PcShowDesk));
            items.Add(("Btn_start_shutdown", "", "Shut Down", PcShutDown));

            const float Pad = 7f, Gap = 3f, HeadH = 36f, Rule = 9f;
            float room = H - 6f - HeadH - Pad * 2f - Rule;
            float rowH = Mathf.Min(44f, (room - Gap * (items.Count - 1)) / items.Count);
            int cols = rowH >= 38f ? 1 : 2;
            int perCol = cols == 1 ? items.Count : Mathf.CeilToInt(items.Count / 2f);
            if (cols == 2) rowH = Mathf.Min(46f, (room - Gap * (perCol - 1)) / perCol);
            float cellW = 264f, w = cols * cellW + (cols - 1) * 8f + Pad * 2f;
            float h = HeadH + Pad * 2f + perCol * rowH + (perCol - 1) * Gap + (cols == 1 ? Rule : 0f);
            float left = pcCompact ? pcDeskR.x : -pcHalfW + 4f, top = -(H - 2f - h);

            var panel = PcRect(body, "PcStartMenu", left, top, w, h, PcFace);
            panel.GetComponent<Image>().raycastTarget = true;
            PcBevel(panel, true, 3f);
            PcRect(body, "PcStartHead", left + 4f, top - 4f, w - 8f, HeadH - 4f, PcNavy);
            PcDoor(body, left + 12f, top - 8f, 24f);
            PcText("Windoors 98", 22, left + 46f, top - 4f, w - 58f, HeadH - 4f, Color.white, bold: true);
            float ic = Pix16(rowH - 8f);
            for (int i = 0; i < items.Count; i++)
            {
                int col = i / perCol, row = i % perCol;
                float x = left + Pad + col * (cellW + 8f), y = top - HeadH - Pad - row * (rowH + Gap) - (cols == 1 && i >= programs ? Rule : 0f);
                var it = items[i];
                var b = PcButton("", x, y, cellW, rowH, it.act);
                b.gameObject.name = it.name;
                if (it.icon.Length > 0) PixImage(b.transform, it.icon, -cellW * 0.5f + 9f, -(rowH - ic) * 0.5f, ic);
                PcText(it.label, 20, -cellW * 0.5f + 9f + ic + 10f, 0f, cellW - ic - 28f, rowH, PcInk, bold: true, parent: b.transform);
            }
            if (cols == 1)
            {
                float ry = top - HeadH - Pad - programs * (rowH + Gap) - 2f;
                PcRect(body, "PcStartRule", left + Pad, ry, w - Pad * 2f, 1.5f, PcShade);
                PcRect(body, "PcStartRule", left + Pad, ry - 1.5f, w - Pad * 2f, 1.5f, PcHi);
            }
        }
    }

    /// <summary>A handle: dragged, it moves what it is told to; pressed without a drag, it is a click.</summary>
    public sealed class PcDrag : MonoBehaviour, IInitializePotentialDragHandler, IBeginDragHandler, IDragHandler, IEndDragHandler, IPointerClickHandler
    {
        public System.Func<Vector2, bool> begin;
        public System.Action<Vector2> move;
        public System.Action end, click;
        bool on;

        public void OnInitializePotentialDrag(PointerEventData e) { }
        public void OnBeginDrag(PointerEventData e)
        {
            on = begin == null || begin(e.pressPosition);
            if (on) move?.Invoke(e.position);
        }
        public void OnDrag(PointerEventData e) { if (on) move?.Invoke(e.position); }
        public void OnEndDrag(PointerEventData e)
        {
            if (!on) return;
            on = false;
            end?.Invoke();
        }
        public void OnPointerClick(PointerEventData e) { if (!e.dragging) click?.Invoke(); }
    }
}
