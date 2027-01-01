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
        public static bool On = System.Environment.GetEnvironmentVariable("PSX_PCDESK") != "0";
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
            /// <summary>desk144-1225: the addresses this window showed before, oldest first (the bar's arrow).</summary>
            public readonly List<string> trail = new List<string>();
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
        bool pcSetBuilt;
        RectTransform pcIconRoot, pcStartRoot, pcDialRoot;
        /// <summary>The name under the door on the wallpaper: gone while the dial window stands there, which would cut it in half.</summary>
        Text pcWallWord;
        Transform pcWallPic;   // the owner's teal picture (WindoorsKit), where it is staged
        readonly List<Selectable> pcTaskKeys = new List<Selectable>();
        string pcNavKey = "";
        static int PcWinsMost => deviceLayout ? 6 : 8;   // (the CRT's bar has room for six buttons with their words)

        static bool PcDeskOn => PcWindows.On && PcSites.On && HomeMenu.On;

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
                case "web": return PcSetOn ? "web" : "";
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
            bool fresh = w == null;
            if (fresh)
            {
                w = new PcWin { key = key, born = ++pcBorn };
                pcWins.Add(w);
                PcWinsTrim(w);
                PcSounds.Play(PcSounds.Cue.Disk);
            }
            PcRaise(w);
            pcLive = w;
            PcStore(w);
            if (fresh) PcTakeOver(w);   // desk144-1225: an address picked in a window opens in it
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
            if (PcBooting || PcLeaned) return false;
            if (pcAddrOpen) { pcAddrOpen = false; Rebuild(); return true; }
            if (pcStart) { pcStart = false; Rebuild(); return true; }
            if (PcDialling) { PcDialStop(); return true; }
            bool took = false; FootageBack(ref took); if (took || DynoBack()) return true;
            if (pcLive == null) return PcLeanBack();   // the bare desktop: he leans back in his chair, and the next B is the house
            if (PcHasBack()) { PcSiteBack(); return true; }
            if (pcView == "ranks" && pcRankPage != "ladder") { PcGoRanks("ladder"); return true; }
            if (PcSetOn && PcTrailBack()) return true;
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

        static readonly Unity.Profiling.ProfilerMarker LapDesk = new Unity.Profiling.ProfilerMarker("Desk.Chrome"), LapFloor = new Unity.Profiling.ProfilerMarker("Desk.Floor"), LapWindow = new Unity.Profiling.ProfilerMarker("Desk.Window");

        void BuildPcDesk()
        {
            pcSetBuilt = PcSetOn;
            if (PcBooting) { pcDeskUp = pcDeskBuilt = true; BuildPcBoot(); return; }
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
            if (!dial && pcLive != null) PcVisit(PcAddrOf(pcView, pcPlace));
            if (pcAddrOpen && (dial || pcStart || pcLive == null || pcAddrKey != pcLive.key + "|" + pcLive.place)) pcAddrOpen = false;
            var asked = new PcWin();
            PcStore(asked);
            asked.key = pcWinKey;

            foreach (var k in pcWins) { k.root = null; if (k.w <= 0f) PcPlace(k); }   // (before the task bar: it prints their names)
            using (LapDesk.Auto()) PcDeskChrome();
            var page = body;
            pcIconRoot = PcLayer("PcDesk");
            body = pcIconRoot;
            using (LapFloor.Auto()) try { PcDeskFloor(H); } finally { body = page; }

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
                using (LapWindow.Auto())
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
                if (pcWallWord != null) pcWallWord.gameObject.SetActive(false);
                if (pcWallPic != null) pcWallPic.gameObject.SetActive(false);
                pcDialRoot = PcLayer("PcDial");
                body = pcDialRoot;
                try { PcDialWindow(); } finally { body = page; }
            }
            if (pcAddrOpen)
            {
                pcAddrRoot = PcLayer("PcAddr");
                body = pcAddrRoot;
                try { PcAddrList(H); } finally { body = page; }
            }
            if (pcStart)
            {
                pcStartRoot = PcLayer("PcStart");
                body = pcStartRoot;
                try { PcDeskStart(H); } finally { body = page; }
            }
            PcNoteDraw(H);
        }

        // =================== a notice ===================

        /// <summary>Notices not read yet, oldest first. The first one waits as a blinking sign in the task bar, beside the
        /// phone; its small window opens by itself only while the desk's lower right corner is free, else when the player
        /// presses the sign or walks the cursor to it (the coordinator, 12-24: it must not cover a window). It never takes
        /// the cursor.</summary>
        readonly List<string> pcNotes = new List<string>();
        /// <summary>0 it waits, 1 open by itself, 2 pressed open, 3 open while the cursor stands on the sign.</summary>
        int pcNoteUp;
        float pcNoteEnds, pcIconsRight, pcBinLeft;
        bool pcNoteDirty, pcNoteOn;
        Image pcNoteSign;
        RectTransform pcNoteRoot;
        /// <summary>The corner it needs: its own box and all to the right of it.</summary>
        Rect pcNoteR;
        static Color PcNoteLit => PcNight ? new Color(0.62f, 0.50f, 0.12f, 1f) : new Color(1f, 0.84f, 0.36f, 1f);
        static bool PointerHeld => (Mouse.current != null && Mouse.current.leftButton.isPressed) || (Touchscreen.current != null && Touchscreen.current.primaryTouch.press.isPressed);

        void PcNotice(string msg)
        {
            if (pcNoteUp == 1 && pcNotes.Count > 0) { pcNotes.RemoveAt(0); pcNoteUp = 0; }   // (it has been up: the new one takes its place)
            if (!pcNotes.Contains(msg)) { pcNotes.Add(msg); PcSounds.Play(PcSounds.Cue.Notice); }
            while (pcNotes.Count > 3) pcNotes.RemoveAt(pcNoteUp > 0 ? 1 : 0);
            pcNoteDirty = true;
            if (!Application.isPlaying && pcDeskUp) Rebuild();   // (the preview tools have no next frame)
        }

        /// <summary>The first notice is done with: its window and its sign go.</summary>
        void PcNoteRead()
        {
            if (pcNotes.Count > 0) pcNotes.RemoveAt(0);
            pcNoteUp = 0;
            pcNoteDirty = true;
            if (pcNoteRoot != null) pcNoteRoot.gameObject.SetActive(false);
        }

        void PcNotePress()
        {
            if (pcNoteUp > 0) { PcNoteRead(); return; }
            pcNoteUp = 2;
            pcNoteDirty = true;
        }

        /// <summary>No window, menu or dialogue stands in the notice's corner of the desk.</summary>
        bool PcNoteFree()
        {
            if (PcDialling || pcStart || pcAddrOpen) return false;
            foreach (var k in pcWins)
            {
                if (k.min) continue;
                if (k.max || pcCompact) return false;
                var by = k.root != null ? k.root.anchoredPosition : Vector2.zero;
                float l = k.l + by.x, t = k.t + by.y, h = k.drawn > 0f ? k.drawn : k.h;
                if (l < pcNoteR.xMax + 4f && l + k.w > pcNoteR.x - 4f && t > pcNoteR.y - pcNoteR.height - 4f && t - h < pcNoteR.y + 4f) return false;
            }
            return true;
        }

        /// <summary>The notice's small window, the desk's last layer: left of the Scrap Bin, above the task bar.</summary>
        void PcNoteDraw(float H)
        {
            // (pressed open, and the player has done something else since: read)
            if (pcNoteUp == 2 && !pcNoteDirty && Application.isPlaying && pcNotes.Count > 0) { PcNoteRead(); return; }
            pcNoteDirty = false;
            pcNoteRoot = null;
            if (pcNotes.Count == 0) { pcNoteUp = 0; return; }
            string msg = pcNotes[0];
            float right = pcBinLeft - 8f, most = Mathf.Min(620f, right - pcIconsRight - 8f), w = Mathf.Min(most, Mathf.Ceil(EvTextW(msg, 20, true)) + 84f), left = right - w;
            pcNoteRoot = PcLayer("PcNote");
            var page = body;
            body = pcNoteRoot;
            try
            {
                var box = PcRect(body, "PcWindow", left, 0f, w, 50f, PcFace);
                box.GetComponent<Image>().raycastTarget = true;
                var t = MenuKit.Para(body, msg, 20, new Vector2(0.5f, 1f), new Vector2(left + 26f, 0f), out float th, TextAnchor.UpperLeft, PcInk, w - 78f, true);
                t.raycastTarget = false;
                var ol = t.GetComponent<Outline>();
                if (ol != null) ol.enabled = false;
                float h = Mathf.Max(48f, th + 24f), top = -(H - 6f - h);
                box.sizeDelta = new Vector2(w, h);
                box.anchoredPosition = new Vector2(left, top);
                t.rectTransform.anchoredPosition += new Vector2(0f, top - (h - th) * 0.5f);
                PcRect(body, "PcNoteMark", left + 9f, top - 8f, 7f, h - 16f, PcNavy);
                PcBevel(box, true, 3f);
                // its own X (no stop of the pad's: the cursor closes it by leaving the sign, or with A on it)
                var x = PcGlyph("w_close", left + w - 42f, top - (h - 34f) * 0.5f, 36f, 34f, PcNoteRead);
                x.gameObject.name = "Btn_notice_x";
                var xn = x.navigation; xn.mode = Navigation.Mode.None; x.navigation = xn;
                pcNoteR = new Rect(left, top, pcDeskR.x + pcDeskR.width - left, h);
            }
            finally { body = page; }
            if (pcNoteUp >= 2) return;
            if (!PcNoteFree()) { KillNow(pcNoteRoot); pcNoteRoot = null; pcNoteUp = 0; return; }
            if (pcNoteUp == 0) { pcNoteUp = 1; pcNoteEnds = Time.unscaledTime + ToastSeconds; }
        }

        /// <summary>Every frame on the desk: the sign blinks, the cursor on it opens the notice, its time runs out. True when
        /// the page was drawn anew.</summary>
        bool PcNoteTick()
        {
            if (statusText != null)   // the house's message box came along to the desk: it is a notice here
            {
                string m = statusText.text;
                Destroy(statusText.transform.parent.gameObject);
                statusText = null;
                PcNotice(m);
            }
            if (pcNotes.Count > 0)
            {
                if (pcNoteSign != null) pcNoteSign.color = pcNoteUp > 0 || Mathf.Repeat(Time.unscaledTime, 1.1f) < 0.6f ? PcNoteLit : PcFace;
                var es = UnityEngine.EventSystems.EventSystem.current;
                var sel = es != null ? es.currentSelectedGameObject : null;
                if (sel != null && pcNoteSign != null && (sel == pcNoteSign.gameObject) != pcNoteOn)
                {
                    pcNoteOn = !pcNoteOn;
                    if (pcNoteOn && pcNoteUp < 2 && !PointerHeld) { pcNoteUp = 3; pcNoteDirty = true; }   // (a pointer's press opens it by its click)
                    else if (!pcNoteOn && pcNoteUp == 3) PcNoteRead();
                }
                if (pcNoteUp == 1 && Time.unscaledTime > pcNoteEnds) PcNoteRead();
                else if (pcNoteUp == 1 && pcNoteRoot != null && !PcNoteFree()) { pcNoteRoot.gameObject.SetActive(false); pcNoteUp = 0; pcNoteDirty = true; }   // a window is dragged into the corner
            }
            else pcNoteOn = false;
            // (a press of this very frame is somebody else's: drawn anew a frame later, else a B or a shoulder would be lost; RECORDS, 12-25)
            if (!pcNoteDirty || PointerHeld || pcStickWin != null || trkHeld || AnyPress() || ShoulderPressed()) return false;
            Rebuild();
            return true;
        }

        /// <summary>The player left the desk: what was not read is told by the house, one after the other.</summary>
        void PcNoteLeave()
        {
            if (pcNotes.Count == 0) return;
            if (pcNoteUp > 0) { pcNotes.RemoveAt(0); pcNoteUp = 0; }
            pcNoteOn = pcNoteDirty = false;
            if (pcNotes.Count == 0 || statusText != null || canvas == null) return;
            string m = pcNotes[0];
            pcNotes.RemoveAt(0);
            Toast(m);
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
                case "web": BuildPcWeb(); break;
                case "site":
                    var p = Places.ById(pcPlace);
                    if (p != null) BuildPcSite(p);
                    break;
                default:
                    if (k.key == "mine") BuildMyMachine();
                    else if (k.key == "bin") BuildScrapBin();
                    else if (k.key == "footage") BuildFootage();   // LifeHomeScreen.Footage.cs
                    else if (k.key == "cds") BuildCds();
                    else if (k.key == "dyno") BuildDynoRuns();   // LifeHomeScreen.Dyno.cs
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
            if (k.key == "map") { k.title = "City Map"; k.icon = "map16"; Put(crt ? 900f : 1090f, crt ? (PcSetOn ? 658f : 612f) : dh, 0f, 0f); }
            else if (k.key == "web") { k.title = KolNet.Name; k.icon = "web16"; Put(crt ? 890f : 1040f, dh - 16f, 8f, 8f); }
            else if (k.key == "footage") { k.title = "Race Footage"; k.icon = "footage16"; Put(900f, 560f, crt ? 12f : 146f, crt ? 40f : 24f); }   // (wide: clear of the Recycle Bin at the right)
            else if (k.key == "cds") { k.title = "CDs"; k.icon = "cds16"; Put(700f, 420f, crt ? 60f : 160f, crt ? 110f : 60f); }
            else if (k.key == "dyno") { k.title = "Dyno Runs"; k.icon = "dyno16"; Put(crt ? 906f : 1010f, dh - 12f, 14f, 6f); }
            else if (k.key == "ranks") { k.title = "Street List"; k.icon = "ranks16"; Put(crt ? 906f : 1010f, dh - 12f, 14f, 6f); }
            else if (k.key == "mine") { k.title = PcMineName; k.icon = "mine16"; Put(crt ? 760f : 900f, crt ? 470f : 440f, crt ? 30f : 120f, crt ? 74f : 30f); }
            else if (k.key == "bin") { k.title = PcBinName; k.icon = "bin16"; Put(620f, 400f, 60f, crt ? 200f : 70f); }
            else if (k.key.StartsWith("sheet:") && DynoSheetAt(k.key)) { k.title = "Printed Page"; k.icon = "sheet16"; Put(crt ? 906f : 1010f, dh - 12f, 14f, 6f); }   // (a chart wants the room)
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
            if (pcDeskBuilt && PcDeskOn && tab == "computer" && pcSetBuilt != PcSetOn)   // LAB "deskset" flipped on the page
            {
                pcWins.Clear();
                pcLive = null;
                pcView = "desktop";
                pcAddrOpen = false;
                Relayout();
                return true;
            }
            if (!PcDeskOn || tab != "computer") { pcBootAt = -1f; pcBootPart = 0; PcNoteLeave(); return false; }
            if (PcBooting) return PcBootTick();
            if (PcLeaned) return ShoulderPressed();
            if (PcDialling) return false;
            if (PcNoteTick()) return true;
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
            if (PcLeaned) return deviceStage.Keys();   // (what stands on the desk)
            if (!pcDeskUp) return MenuNav.Collect(body);
            if (PcBooting) return new List<Selectable>();
            if (pcAddrOpen && pcAddrRoot != null) return MenuNav.Collect(pcAddrRoot);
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
            string now = PcLeaned ? "lean" : !pcDeskUp ? "" : pcAddrOpen ? "addr" + pcAddrPage : pcStart ? "start" : pcLive != null ? (pcLive.group != "" ? pcLive.group : pcLive.key) + "|" + pcLive.place : "desk";
            if (pcDeskUp && now != pcNavKey) { navName = null; navIndex = -1; }
            pcNavKey = now;
        }

        // =================== the floor: wallpaper and icons ===================

        const string PcPaperKey = "psx.pc.paper";
        static int pcPaperPick = -1;
        static int PcPaperPick
        {
            get
            {
                if (pcPaperPick < 0)
                {
                    int fallback = PcDeskArt.DefaultPaper;
                    int saved = Application.isBatchMode ? fallback : PlayerPrefs.GetInt(PcPaperKey, fallback);
                    pcPaperPick = saved >= 0 && saved < PcDeskArt.PaperCount ? saved : fallback;
                }
                return pcPaperPick;
            }
            set
            {
                pcPaperPick = Mathf.Clamp(value, 0, PcDeskArt.PaperCount - 1);
                if (Application.isPlaying && !Application.isBatchMode) { PlayerPrefs.SetInt(PcPaperKey, pcPaperPick); PlayerPrefs.Save(); }
            }
        }

        /// <summary>The desk's programs, in the order the icons and START show them. Each does its job on the CRT.</summary>
        List<PcProgram> PcDeskPrograms()
        {
            var list = new List<PcProgram> { new PcProgram { id = "mine", label = PcMineName, run = () => PcOpenOwn("mine") } };
            if (PcSetOn && PcFootageUp) list.Add(new PcProgram { id = "footage", label = "Race Footage", run = () => PcOpenOwn("footage") });
            if (PcSetOn && Dyno.Up) list.Add(new PcProgram { id = "dyno", label = "Dyno Runs", run = () => { DynoRead(""); PcOpenOwn("dyno"); } });
            list.Add(new PcProgram { id = "tracks", label = "Track Files", run = () => PcOpenTracks(-1) });
            if (ProfileOn) list.Add(new PcProgram { id = "profile", label = "My Profile", run = () => OpenProfile("computer") });   // (owner, 12-31: from the computer too)
            if (PcSetOn) list.Add(new PcProgram { id = "web", label = KolNet.Name, run = PcGoWeb });   // every site is an address in it
            else list.AddRange(PcProgramsNew());   // the map, the board, the rankings, the paper
            return list;
        }

        // Used by the windowed desktop and both single-page layouts.
        bool PcDrawWallpaper(float width, float height)
        {
            int pick = PcPaperPick;
            var paper = PcDeskArt.Paper(pick);
            if (paper == null) return false;
            var go = new GameObject("PcWallpaper", typeof(RectTransform), typeof(RawImage));
            var image = go.GetComponent<RawImage>();
            var rt = image.rectTransform;
            rt.SetParent(body, false);
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 1f);
            rt.anchoredPosition = Vector2.zero;
            rt.sizeDelta = new Vector2(width, height);
            image.texture = paper;
            image.raycastTarget = false;
            if (PcDeskArt.IsPicture(pick))
            {
                image.color = Color.white;
                image.uvRect = PcDeskArt.PictureUV(paper, width, height);
                return true;
            }
            image.color = PcDesk;
            float tile = 16f * Mathf.Max(1f, Mathf.Round(2.5f / UnitsPerPixel())) * UnitsPerPixel();
            image.uvRect = new Rect(0f, 0f, width / tile, height / tile);
            return false;
        }

        void PcIconCaption(Text label, float width)
        {
            FitNoCut(label, width);
            if (PcPaperPick != PcDeskArt.Hill) return;
            var edge = label.GetComponent<Outline>();
            if (edge == null) edge = label.gameObject.AddComponent<Outline>();
            edge.effectColor = new Color(0f, 0f, 0f, 0.80f);
            edge.effectDistance = new Vector2(1.2f, -1.2f);
            edge.enabled = true;
        }

        void PcDeskFloor(float H)
        {
            pcWallWord = null;
            pcWallPic = null;
            if (PcPaperPick == PcDeskArt.Teal && WindoorsKit.Teal != null)
            {
                var root = PcTealPicture(H, PcNight ? new Color(0.62f, 0.62f, 0.68f) : Color.white);
                pcWallPic = root.childCount > 0 ? root.GetChild(root.childCount - 1) : null;
            }
            else if (!PcDrawWallpaper(pcHalfW * 2f, H) && (PcPaperPick == 0 || WindoorsKit.Teal == null))
            {
                float logo = PixSize(Mathf.Min(H * 0.34f, 200f));
                float lx = Mathf.Max(-logo * 0.5f, pcDeskR.x + 300f), ly = -Mathf.Max(14f, (H - logo - 50f) * 0.5f);
                PixImage(body, "logo", lx, ly, logo);
                pcWallWord = PcText("Windoors 98", 30, lx - 70f, ly - logo - 6f, logo + 140f, 40f, Color.white, TextAnchor.MiddleCenter, true);
            }

            var progs = PcDeskPrograms();
            float icon = PixSize(pcCompact ? 56f : 60f);
            float cellH = icon + 32f, cellW = 132f;
            int rows = Mathf.Max(1, Mathf.FloorToInt((H - 10f) / (cellH + 8f)));
            int thrown = S.binned != null ? S.binned.Count : 0;
            if (DeskIconsOn) { PcDeskIcons(progs, H, icon, cellW, cellH, thrown > 0); return; }   // (owner, 12-31: they go where he drags them - LifeHomeScreen.DeskIcons.cs)
            for (int i = 0; i < progs.Count; i++)
                PcDeskIcon(progs[i], pcDeskR.x + 2f + (i / rows) * (cellW + 6f), -8f - (i % rows) * (cellH + 8f), cellW, cellH, icon);
            pcIconsRight = pcDeskR.x + 2f + ((progs.Count - 1) / rows) * (cellW + 6f) + cellW;
            pcBinLeft = pcDeskR.x + pcDeskR.width - cellW - 2f;
            float binLeft = pcDeskR.x + pcDeskR.width - cellW - 2f, binTop = -(H - cellH - 8f);
            if (PcSetOn && progs.Count < rows)   // under the others, where no window lies over it (its corner is the windows' own)
            {
                binLeft = pcDeskR.x + 2f; binTop = -8f - progs.Count * (cellH + 8f);
                pcBinLeft = pcDeskR.x + pcDeskR.width;
            }
            PcDeskIcon(new PcProgram { id = "bin", label = PcBinName, run = () => PcOpenOwn("bin") }, binLeft, binTop, cellW, cellH, icon, thrown > 0 ? "bin" : "bin0");
        }

        Button PcDeskIcon(PcProgram pr, float left, float top, float cellW, float cellH, float icon, string pic = null)
        {
            var b = MenuKit.Button(body, "", new Vector2(0.5f, 1f), new Vector2(MenuKit.ColLeft(left, cellW), top), new Vector2(cellW, cellH), () => { if (!iconHeld) pr.run(); }, 20, PcNavy);   // (dragged and let go is no click)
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
            PcIconCaption(PcText(pr.label, 20, -cellW * 0.5f + 2f, -icon - 3f, cellW - 4f, 26f, Color.white, TextAnchor.MiddleCenter, false, b.transform), cellW - 4f);
            return b;
        }

        // =================== the task bar ===================

        /// <summary>The day and the hour, as the game's clock has them.</summary>
        string PcClock()
        {
            string d = LifeRules.DateLabel(S.day);
            int sp = d.LastIndexOf(' ');
            return (sp > 0 ? d.Substring(0, sp) : d) + "   " + TimeOfDay.ClockWords(TimeOfDay.ForSlot(S.slotIndex, S.day));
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
            // (more than four programs, on a phone's long bar more than six: the hour alone, so that every button has room for its word)
            var tasks = PcTasks();
            string clock = PcClock(), money = deviceLayout || pcCompact ? MenuKit.Money(S.money) : "";
            if (tasks.Count > (pcCompact ? 6 : 4)) clock = TimeOfDay.ClockWords(TimeOfDay.ForSlot(S.slotIndex, S.day));
            float cw = Mathf.Ceil(EvTextW(clock, 20, false)) + 6f, mw = money.Length > 0 ? Mathf.Ceil(EvTextW(money, 20, false)) + 6f : 0f;
            // (the computer that fills the window has no desk round it: the phone and the mail are two signs in the tray)
            bool noDesk = PcSetOn && !deviceLayout;
            int unread = noDesk ? HomeMail.Unread(S) : 0;
            float count = unread > 0 ? Mathf.Ceil(EvTextW(unread.ToString(), 20, true)) + 6f : 0f;
            float trayW = 10f + (noDesk ? 2f * (ic + 18f) + count : 0f) + (mw > 0f ? mw + 12f : 0f) + (PcOnline ? ic + 10f : 0f) + (pcNotes.Count > 0 ? ic + 20f : 0f) + cw + 6f;
            var tray = Cell("PcTray", full - 4f - trayW, trayW, false, null, out _);
            float tx = 10f;
            Button phoneSign = null, mailSign = null;
            Button Sign(string name, string icon, float w, UnityEngine.Events.UnityAction act)
            {
                var rt = MenuKit.Rect(tray, name, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(tx - 4f, 0f), new Vector2(w, ch - 4f), PcFace);
                var img = rt.GetComponent<Image>();
                img.raycastTarget = true;
                img.raycastPadding = new Vector4(-2f, -6f, -2f, -6f);
                PcBevel(rt, true, 1.5f);
                var b = rt.gameObject.AddComponent<Button>();
                b.targetGraphic = img;
                var c = b.colors;
                c.normalColor = Color.white; c.highlightedColor = new Color(1.12f, 1.12f, 1.18f); c.selectedColor = new Color(1.60f, 1.30f, 0.60f);
                b.colors = c;
                b.onClick.AddListener(act);
                var g = MenuKit.Rect(rt, "Glyph", new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(6f, 0f), new Vector2(ic, ic), PcInk);
                var gi = g.GetComponent<Image>();
                gi.sprite = MenuIcons.Get(icon); gi.raycastTarget = false;
                tx += w + 6f;
                return b;
            }
            if (noDesk)
            {
                phoneSign = Sign("Btn_tray_phone", "phone", ic + 12f, () => DeskPicked("phone"));
                mailSign = Sign("Btn_tray_mail", "mail", ic + 12f + count, () => DeskPicked("mail"));
                if (unread > 0) Word((RectTransform)mailSign.transform, unread.ToString(), 6f + ic + 2f, count, true).color = PcNight ? new Color(1f, 0.55f, 0.48f) : new Color(0.62f, 0.08f, 0.07f);
            }
            if (mw > 0f) { Word(tray, money, tx, mw, false).gameObject.name = "PcMoney"; tx += mw + 12f; }
            if (PcOnline) { Pic(tray, "lol16", tx); tx += ic + 10f; }
            pcNoteSign = null;
            Button sign = null;
            if (pcNotes.Count > 0)   // a notice waits: the sign beside the phone
            {
                var srt = MenuKit.Rect(tray, "Btn_note", new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(tx - 2f, 0f), new Vector2(ic + 12f, ch - 4f), PcNoteLit);
                pcNoteSign = srt.GetComponent<Image>();
                pcNoteSign.raycastTarget = true;
                pcNoteSign.raycastPadding = new Vector4(-4f, -6f, -4f, -6f);
                sign = srt.gameObject.AddComponent<Button>();
                sign.targetGraphic = pcNoteSign;
                var sc = sign.colors;
                sc.selectedColor = new Color(1.30f, 1.10f, 0.70f); sc.fadeDuration = 0f;
                sign.colors = sc;
                sign.onClick.AddListener(PcNotePress);
                PixImage(srt, "note16", 6f - srt.sizeDelta.x * 0.5f, -(ch - 4f - ic) * 0.5f, ic);
                tx += ic + 20f;
            }
            Word(tray, clock, tx, cw, false).gameObject.name = "PcClock";

            // one button a program that is open; the front one is pressed in
            float x0 = 4f + 108f + 8f, room = full - 4f - trayW - 8f - x0;
            if (tasks.Count > 0)
            {
                float even = Mathf.Min(196f, (room - 4f * (tasks.Count - 1)) / tasks.Count), chrome = 7f + ic + 6f + 5f;
                // a crowded bar: each button as wide as its short word needs, and what is left over shared out
                var need = tasks.ConvertAll(k => chrome + 3f + 0.87f * Mathf.Min(EvTextW(k.title, 20, true), EvTextW(PcTaskShort(k), 20, true)));
                float sum = 0f, at = x0;
                foreach (float n in need) sum += n;
                float over = (room - 4f * (tasks.Count - 1) - sum) / tasks.Count;
                bool crowded = over >= 0f && tasks.Exists(k => EvTextW(k.title, 20, true) * 0.86f > even - chrome);
                for (int i = 0; i < tasks.Count; i++)
                {
                    var w = tasks[i];
                    float bw = crowded ? Mathf.Min(196f, need[i] + over) : even;
                    bool front = PcSame(w, pcLive) && !PcDialling;
                    var c = Cell("Btn_task_" + w.key, at, bw, !front, () => { if (PcSame(w, pcLive) && !pcStart) PcMinimise(w); else PcFocus(w); }, out var b);
                    pcTaskKeys.Add(b);
                    at += bw + 4f;
                    float wordW = bw - chrome;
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
            if (phoneSign != null) { pcTaskKeys.Add(phoneSign); pcTaskKeys.Add(mailSign); }
            if (sign != null) pcTaskKeys.Add(sign);
        }

        /// <summary>A program's one short word, for a crowded task bar.</summary>
        static string PcTaskShort(PcWin w)
        {
            switch (w.key)
            {
                case "map": return "Map";
                case "web": return "Online";
                case "footage": return "Footage";
                case "cds": return "CDs";
                case "dyno": return "Dyno";
                case "ranks": return "List";
                case "mine": return DeskSet.On ? "Computer" : "Machine";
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
                case PlaceKind.Strip: return "Strip";
                case PlaceKind.Dyno: return "Dyno";
                case PlaceKind.Clothes: return "Clothes";
                case PlaceKind.Wheels: return "Wheels";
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
            items.Add(("Btn_start_bin", "bin16", PcBinName, () => PcOpenOwn("bin")));
            int programs = items.Count;
            items.Add(("Btn_start_settings", "", "Desktop Settings", () => PcOpenOwn("mine")));
            items.Add(("Btn_start_theme", "", PcNight ? "Light Colors" : "Dark Colors", () => { PcNight = !PcNight; Rebuild(); }));
            items.Add(("Btn_start_desk", "", "Show the Desktop", PcShowDesk));
            if (DeskIconsOn) items.Add(("Btn_start_line", "", "Line Up Icons", PcLineUp));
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
