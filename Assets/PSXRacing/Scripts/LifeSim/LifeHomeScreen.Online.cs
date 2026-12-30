using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace PSXRacing.LifeSim
{
    /// <summary>LAB "deskset" (desk144-1225): MY COMPUTER and the RECYCLE BIN by those names, KOL (Keyboard Online) as the one web program
    /// with every site in its address bar, no skip on the dial-up, a boot screen once a day. OFF = as PC143 had it.</summary>
    public static class DeskSet
    {
        public static bool On = System.Environment.GetEnvironmentVariable("PSX_DESKSET") != "0";

        static int boots = -1;
        /// <summary>The computer boots the first time it is used each day. A batch run finds it on (the checks open a page
        /// and look at it), unless PSX_PCBOOT=1 or a check asks for it.</summary>
        public static bool Boots
        {
            get
            {
                if (boots < 0) { string e = System.Environment.GetEnvironmentVariable("PSX_PCBOOT"); boots = e == "1" || (e != "0" && Application.isPlaying && !Application.isBatchMode) ? 1 : 0; }
                return boots == 1;
            }
            set { boots = value ? 1 : 0; }
        }
    }

    /// <summary>
    /// THE NET ON THE HOME COMPUTER (owner, 2026-12-25: "I don't like that each "website" has an app icon. They should be
    /// selectable from the web address bar (like selecting from history)").
    ///
    /// KOL is one program. Its start page and the list under its address bar show the same thing: every address the
    /// player knows, the last used first. An address picked in a window opens in that window, and its arrow goes back. A link
    /// on a page (a marker on the map) opens a window of its own, as before.
    ///
    /// And the BOOT SCREEN: the first time each game day the computer checks itself, starts Windoors 98 and shows the desk.
    /// </summary>
    public partial class LifeHomeScreen
    {
        bool PcSetOn => DeskSet.On && PcDeskOn;
        static string PcMineName => DeskSet.On ? "My Computer" : "My Machine";
        static string PcBinName => DeskSet.On ? "Recycle Bin" : "Scrap Bin";
        static string PcWebName => KolNet.Name;
        /// <summary>A browser's PAGE UP and PAGE DOWN.</summary>
        float PcPageBtn => PcSetOn ? 154f : 158f;

        // =================== what another round draws ===================

        // RACE FOOTAGE and the discs waiting to be sold: LifeHomeScreen.Footage.cs (RECORDS, footage144-1225) implements these.
        partial void FootageOn(ref bool on);
        partial void CdsWaiting(ref int count);
        partial void BuildFootage();
        partial void BuildCds();
        partial void FootageBack(ref bool taken);
        bool PcFootageUp { get { bool on = false; FootageOn(ref on); return on; } }

        // =================== the addresses ===================

        struct PcAddr { public string id, name, url, icon; }

        /// <summary>The list under the address bar is open (the front window's), and the page of it.</summary>
        bool pcAddrOpen;
        int pcAddrPage;
        string pcAddrKey = "";
        /// <summary>Where the front window's address field stands: x left, y top (negative), width, height.</summary>
        Rect pcAddrR;
        RectTransform pcAddrRoot;
        /// <summary>The window an address was picked in: the page opens in its place (PcSync).</summary>
        PcWin pcGoFrom;
        bool pcGoBack;

        const int VisitedKept = 60;

        /// <summary>The address the page's fields name: "web" (the start page), "map", "ranks", a place's id; "" for a program that is not on the net.</summary>
        static string PcAddrOf(string view, string place) => view == "web" || view == "map" || view == "ranks" ? view : view == "site" ? place : "";

        PcAddr PcAddrFor(string id)
        {
            switch (id)
            {
                case "web": return new PcAddr { id = id, name = KolNet.Name + " START PAGE", url = KolNet.Url("start"), icon = "web16" };
                case "map": return new PcAddr { id = id, name = "CHARLOTTE CITY MAP", url = KolNet.Url("maps", "charlotte/"), icon = "map16" };
                case "ranks": return new PcAddr { id = id, name = Blacklist.SiteName, url = Blacklist.SiteUrl, icon = "ranks16" };
            }
            var p = Places.ById(id);
            return new PcAddr
            {
                id = id, name = p != null ? p.name : "", url = p != null ? KolNet.Url("www." + p.site) : "",
                icon = p == null ? "site16" : p.kind == PlaceKind.Paper ? "herald16" : p.kind == PlaceKind.EventBoard || p.kind == PlaceKind.Event ? "events16" : "site16",
            };
        }

        /// <summary>Every address the player knows, the last used first, then the others in the catalog's order. An event posted
        /// on the board is there once its page was looked at.</summary>
        List<PcAddr> PcAddresses(string without = "")
        {
            var ids = new List<string> { "web", "map", Places.BoardId, "ranks", "herald" };
            foreach (var p in Places.Listed(S)) if (!ids.Contains(p.id)) ids.Add(p.id);
            var used = S.pcVisited ?? new List<string>();
            var list = new List<PcAddr>();
            void Take(string id)
            {
                if (id == without || list.Exists(a => a.id == id)) return;
                if (id != "web" && id != "map" && id != "ranks")
                {
                    var p = Places.ById(id);
                    if (p == null || string.IsNullOrEmpty(p.site) || !Places.IsKnown(S, p)) return;
                }
                list.Add(PcAddrFor(id));
            }
            if (Blacklist.SiteNew(S)) Take("ranks");   // (he has just been put on it: first of all, until he has looked)
            foreach (var id in used) Take(id);
            foreach (var id in ids) Take(id);
            return list;
        }

        /// <summary>The page on show goes to the head of the list.</summary>
        void PcVisit(string id)
        {
            if (!PcSetOn || string.IsNullOrEmpty(id)) return;
            if (S.pcVisited == null) S.pcVisited = new List<string>();
            if (S.pcVisited.Count > 0 && S.pcVisited[0] == id) return;
            S.pcVisited.Remove(id);
            S.pcVisited.Insert(0, id);
            while (S.pcVisited.Count > VisitedKept) S.pcVisited.RemoveAt(S.pcVisited.Count - 1);
        }

        void PcGoWeb()
        {
            pcStart = false;
            pcView = "web";
            pcPageScroll = 0f;
            tab = "computer";
            Rebuild();
        }

        /// <summary>An address picked in the front window: its page opens there, and the arrow goes back.</summary>
        void PcGo(string id, bool back = false)
        {
            pcAddrOpen = false;
            pcAddrPage = 0;
            pcGoFrom = pcLive != null && PcAddrOf(pcLive.view, pcLive.place) != "" ? pcLive : null;
            pcGoBack = back;
            try
            {
                if (id == "web") PcGoWeb();
                else if (id == "map") PcGoMap();
                else if (id == "ranks") PcGoRanks("ladder");
                else
                {
                    var p = Places.ById(id);
                    if (p == null || !Places.IsKnown(S, p)) { Rebuild(); return; }
                    if (p.onBoard)   // an event's page belongs to the board: the arrow goes there
                    {
                        pcStart = false;
                        pcPageScroll = 0f;
                        pcCarShow = pcLotFocus = -1;
                        pcView = "site";
                        pcPlace = p.id;
                        pcFromBoard = true;
                        evConfirmWithdraw = false;
                        tab = "computer";
                        Rebuild();
                    }
                    else OpenSite(p);
                }
            }
            finally { pcGoFrom = null; pcGoBack = false; }
        }

        /// <summary>A page opened in the window <see cref="pcGoFrom"/>: it takes that window's corner and its way back, and that one goes.</summary>
        void PcTakeOver(PcWin w)
        {
            var from = pcGoFrom;
            if (from == null || from == w || !pcWins.Contains(from)) return;
            w.trail.AddRange(from.trail);
            if (!pcGoBack) w.trail.Add(PcAddrOf(from.view, from.place));
            PcPlace(w);
            w.max = from.max;
            w.born = from.born;   // (it keeps its place in the task bar)
            w.l = Mathf.Clamp(from.l, pcDeskR.x, pcDeskR.x + pcDeskR.width - w.w);
            w.t = Mathf.Clamp(from.t, pcDeskR.y - pcDeskR.height + w.h, pcDeskR.y);
            pcWins.Remove(from);
        }

        /// <summary>The page this window showed before the one it shows.</summary>
        bool PcTrailBack()
        {
            if (pcLive == null || pcLive.trail.Count == 0) return false;
            string id = pcLive.trail[pcLive.trail.Count - 1];
            pcLive.trail.RemoveAt(pcLive.trail.Count - 1);
            PcGo(id, true);
            return true;
        }

        /// <summary>The bar's arrow: within the page first (a car back to the line-up, an event back to the board), then the page before.</summary>
        void PcWebBack()
        {
            if (PcHasBack()) { PcSiteBack(); return; }
            if (pcView == "ranks" && pcRankPage != "ladder") { PcGoRanks("ladder"); return; }
            PcTrailBack();
        }

        // =================== the address bar ===================

        static string PcShortAddr(string address) => (address ?? "").Replace(KolNet.Scheme + "www.", "").Replace(KolNet.Scheme, "");

        /// <summary>The bar of KOL: back, the address with its list, CALL where the place has a number. The page's own
        /// pager stands at its right end (<paramref name="keepRight"/>).</summary>
        float PcAddressBar(ref float y, float x0, float cw, Place call, string address, float keepRight)
        {
            const float BH = 40f;
            if (pcCompact)   // no title bar on a phone: its X stands at the end of this one
            {
                PcButton("X", x0 + cw - 48f, y, 48f, BH, PcGoDesktop).gameObject.name = "Btn_X";
                cw -= 54f;
            }
            float right = x0 + cw - keepRight, x = x0;
            bool can = PcHasBack() || (pcView == "ranks" && pcRankPage != "ladder") || (pcDrawing != null && pcDrawing.trail.Count > 0);
            var back = PcGlyph("w_back", x, y, 52f, BH, can ? (UnityEngine.Events.UnityAction)PcWebBack : null);
            back.gameObject.name = "Btn_< BACK";
            if (!can) { var g = back.GetComponentInChildren<RawImage>(); if (g != null) g.color = PcDim; }   // (still to be read as an arrow)
            x += 58f;
            float lw = right - x;
            if (call != null)
            {
                float cb = Mathf.Ceil(EvTextW("CALL  " + call.phone, 20, true)) + 22f;
                float need = Mathf.Ceil(EvTextW(PcShortAddr(address), 20, false)) + 58f;   // (the address' short form must be readable whole)
                if (lw - cb - 6f < Mathf.Max(210f, need)) cb = Mathf.Ceil(EvTextW("CALL", 20, true)) + 26f;
                string word = cb < 100f ? "CALL" : "CALL  " + call.phone;
                PcButton(word, right - cb, y, cb, BH, () => PcCall(call), 20, new Color(1f, 0.93f, 0.45f, 1f), PcOnBright).gameObject.name = "Btn_CALL " + call.id;
                lw -= cb + 6f;
            }
            bool open = pcAddrOpen && pcDrawFront;
            var field = MenuKit.Button(body, "", new Vector2(0.5f, 1f), new Vector2(MenuKit.ColLeft(x, lw), y), new Vector2(lw, BH), () =>
            {
                pcAddrOpen = !pcAddrOpen;
                pcAddrPage = 0;
                pcAddrKey = pcLive != null ? pcLive.key + "|" + pcLive.place : "";
                Rebuild();
            }, 20, PcField);
            field.gameObject.name = "Btn_address";
            var edge = field.transform.Find("Edge");
            if (edge != null) edge.gameObject.SetActive(false);
            var fc = field.colors;
            fc.highlightedColor = PcNight ? new Color(1.6f, 1.6f, 1.7f) : new Color(0.93f, 0.95f, 1f);
            fc.selectedColor = PcNight ? new Color(2.4f, 2.1f, 1.3f) : new Color(1f, 0.93f, 0.62f);
            fc.fadeDuration = 0f;
            field.colors = fc;
            PcBevel((RectTransform)field.transform, false);
            // the list's own key at the field's right end
            const float DW = 38f;
            var key = PcRect(field.transform, "PcAddrKey", lw * 0.5f - DW - 3f, -3f, DW, BH - 6f, PcFace);
            PcBevel(key, !open);
            float upp = UnitsPerPixel(), gs = 10f * Mathf.Max(1, Mathf.FloorToInt(20f / (10f * upp))) * upp;
            var arrow = PixImage(key, "w_down", -gs * 0.5f, -(BH - 6f - gs) * 0.5f, gs);
            arrow.color = PcInk;
            float room = lw - DW - 18f;
            var t = PcText(address, 20, -lw * 0.5f + 9f, 0f, room, BH, PcInk, parent: field.transform);
            if (!FitNoCut(t, room))   // (a narrow bar: the address without its first part)
            {
                t.text = PcShortAddr(address);
                t.fontSize = 20;
                if (!FitNoCut(t, room)) t.gameObject.SetActive(false);
            }
            if (pcDrawFront) pcAddrR = new Rect(x, y, lw, BH);
            y -= BH + 6f;
            return right;
        }

        /// <summary>The list under the bar, over every window: one address a row, whole pages of it, never a scroll bar.</summary>
        void PcAddrList(float H)
        {
            // a press anywhere else puts it away
            var all = MenuKit.Rect(body, "PcAddrAway", new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), Vector2.zero, new Vector2(pcHalfW * 2f, H), new Color(0f, 0f, 0f, 0f));
            all.GetComponent<Image>().raycastTarget = true;
            all.gameObject.AddComponent<PcClick>().act = () => { pcAddrOpen = false; Rebuild(); };

            var list = PcAddresses(PcAddrOf(pcView, pcPlace));
            const float Pad = 4f;
            float row = pcCompact ? 42f : 37f, top = pcAddrR.y - pcAddrR.height + 1f;
            float areaH = H - 4f + top - Pad * 2f;
            float w = Mathf.Min(Mathf.Max(pcAddrR.width, 650f), pcDeskR.width);
            float left = Mathf.Clamp(pcAddrR.x, pcDeskR.x, pcDeskR.x + pcDeskR.width - w);
            var g = PcFit(list.Count, w - Pad * 2f, areaH, w - Pad * 2f, row, 0f, 1, ref pcAddrPage);
            int first = g.page * g.perPage, shown = Mathf.Min(g.perPage, list.Count - first), cells = shown + (g.paged ? 1 : 0);
            var panel = PcRect(body, "PcAddrPanel", left, top, w, cells * row + Pad * 2f, PcField);
            panel.GetComponent<Image>().raycastTarget = true;
            float rw = w - Pad * 2f;
            for (int k = 0; k < cells; k++)
            {
                bool more = g.paged && k == cells - 1;
                var a = more ? default : list[first + k];
                string id = a.id;
                var b = MenuKit.Button(body, "", new Vector2(0.5f, 1f), new Vector2(MenuKit.ColLeft(left + Pad, rw), top - Pad - k * row), new Vector2(rw, row),
                    more ? (UnityEngine.Events.UnityAction)(() => { pcAddrPage++; Rebuild(); }) : () => PcGo(id), 20, PcNavy);
                b.gameObject.name = more ? "Btn_addr_more" : "Btn_addr_" + id;
                var c = b.colors;   // the row under the cursor is a navy one with white words
                c.normalColor = new Color(1f, 1f, 1f, 0f); c.highlightedColor = c.selectedColor = Color.white; c.pressedColor = new Color(1.3f, 1.3f, 1.3f, 1f); c.fadeDuration = 0f;
                b.colors = c;
                var edge = b.transform.Find("Edge");
                if (edge != null) edge.gameObject.SetActive(false);
                float l = -rw * 0.5f;
                var ink = b.gameObject.AddComponent<PcRowInk>();
                if (more)
                {
                    ink.Add(PcText("MORE ADDRESSES   (" + (g.page + 1) + " OF " + g.pages + ")", 20, l + 10f, 0f, rw - 20f, row, PcInk, bold: true, parent: b.transform));
                    continue;
                }
                float at = l + 10f, urlW = Mathf.Ceil(EvTextW(a.url, 20, false)) + 4f, nameW = rw - 18f - urlW - 18f;
                ink.Add(PcText(a.url, 20, at, 0f, urlW, row, PcInk, parent: b.transform));
                var nm = PcText(a.name, 20, at + urlW + 18f, 0f, nameW, row, PcDim, TextAnchor.MiddleRight, parent: b.transform);
                if (!FitNoCut(nm, nameW)) nm.gameObject.SetActive(false); else ink.Add(nm);
            }
            PcBevel(panel, true);
        }

        // =================== the start page ===================

        void BuildPcWeb()
        {
            PcDesktop(PcWebName);
            PcBox(out float left, out float w, out float top, out float h);
            float y = PcBrowser(KolNet.Name + " - Start Page", left, top, w, h);
            float x0 = left + 10f, cw = w - 20f, foot = top - h + 10f;
            PcToolbar(ref y, x0, cw, null, false, null, PcAddrFor("web").url, 0f);
            float boxTop = y, boxH = boxTop - foot;
            var box = PcRect(body, "PcPaper", x0, boxTop, cw, boxH, PcPaper(new Color(0.95f, 0.96f, 1f, 1f)));
            float px = x0 + 14f, pw = cw - 28f;
            y -= 12f;
            PcRect(body, "PcBanner", px, y, pw, 54f, new Color(0.10f, 0.10f, 0.42f, 1f));
            PcRect(body, "PcBannerRule", px, y - 54f, pw, 4f, new Color(0.96f, 0.76f, 0.16f, 1f));
            float globe = 48f * Mathf.Max(1, Mathf.FloorToInt(50f / (48f * UnitsPerPixel()))) * UnitsPerPixel();
            if (globe <= 54f) PixImage(body, "web", px + 8f, y - (54f - globe) * 0.5f, globe);
            FitNoCut(PcText(KolNet.Long, 32, px + 70f, y, 350f, 54f, new Color(1f, 0.90f, 0.35f, 1f), bold: true), 350f);
            string day = PcClock();
            int gap = day.IndexOf("   ", System.StringComparison.Ordinal);
            if (gap > 0) day = day.Substring(0, gap);
            float dayW = pw - 440f;
            var hello = PcText("Welcome, " + (string.IsNullOrEmpty(S.playerName) ? "member" : S.playerName) + ".   " + day, 20, px + 430f, y, dayW, 54f, Color.white, TextAnchor.MiddleRight);
            if (!FitNoCut(hello, dayW - 14f)) { hello.text = day; hello.fontSize = 20; }
            y -= 66f;
            // The list has a line of its own once he is on it: where he stands, or the series that is on.
            if (S.blInvited && PcSites.On)
            {
                const float LineH = 38f;
                var go = PcButton("", px, y, pw, LineH, () => PcGo("ranks"), 20, new Color(1f, 0.93f, 0.45f, 1f), PcOnBright);
                go.gameObject.name = "Btn_list_line";
                var says = PcText("", 20, -pw * 0.5f + 12f, 0f, pw - 24f, LineH, PcOnBright, bold: true, parent: go.transform);
                foreach (string s in PcListLines()) { says.fontSize = 20; says.text = s; if (FitNoCut(says, pw - 24f)) break; }
                y -= LineH + 8f;
            }
            PcText("YOUR ADDRESSES, THE LAST USED FIRST", 20, px, y, pw, 28f, PcInk, bold: true);
            y -= 31f;

            var list = PcAddresses("web");
            const float Gap = 5f, MinW = 330f;
            float areaH = y - foot - 10f, cell = 52f;
            int cols = pw >= MinW * 3f + Gap * 2f ? 3 : pw >= MinW * 2f + Gap ? 2 : 1;
            if (list.Count > cols * Mathf.FloorToInt((areaH + Gap) / (cell + Gap))) cell = 46f;
            var g = PcFit(list.Count, pw, areaH, MinW, cell, Gap, cols, ref pcListPage);
            g.cols = cols; g.cellW = (pw - Gap * (cols - 1)) / cols;   // (the cells keep their width when there are few)
            g.perPage = Mathf.Max(1, g.cols * g.rows - (list.Count > g.cols * g.rows ? 1 : 0));
            int first = g.page * g.perPage, shown = Mathf.Min(g.perPage, list.Count - first), cells = shown + (g.paged ? 1 : 0);
            for (int k = 0; k < cells; k++)
            {
                float x = px + (k % g.cols) * (g.cellW + Gap), yy = y - (k / g.cols) * (cell + Gap);   // (read along the row: the last used are at the top)
                if (g.paged && k == cells - 1)
                {
                    PcButton("MORE ADDRESSES   (" + (g.page + 1) + " / " + g.pages + ")", x, yy, g.cellW, cell, () => { pcListPage++; Rebuild(); }).gameObject.name = "Btn_web_more";
                    break;
                }
                var a = list[first + k];
                string id = a.id;
                var b = PcButton("", x, yy, g.cellW, cell, () => PcGo(id));
                b.gameObject.name = "Btn_web_" + id;
                float l = -g.cellW * 0.5f, tw = g.cellW - 22f;
                // (words alone: the owner, 12-25 and again 12-26, wants no picture beside an address)
                FitNoCut(PcText(a.name, 20, l + 12f, -2f, tw, cell * 0.5f, PcInk, bold: true, parent: b.transform), tw);
                FitNoCut(PcText(a.url, 20, l + 12f, -cell * 0.5f + 1f, tw, cell * 0.5f - 2f, PcAccentInk, parent: b.transform), tw);
            }
            PcBevel(box, false);
        }

        /// <summary>The start page's line about the list, the longest way to say it first.</summary>
        IEnumerable<string> PcListLines()
        {
            var ch = S.blChallenge;
            string you = "#" + Blacklist.PlayerRank(S) + " OF " + Blacklist.BoardSize, now;
            if (ch != null && ch.Live)
            {
                int left = ch.deadlineDay - S.day;
                now = "RACE " + ch.LegNumber + " OF " + Blacklist.SeriesRaces + " WITH " + ch.alias + ", " + (left <= 0 ? "LAST DAY" : left + (left == 1 ? " DAY LEFT" : " DAYS LEFT"));
            }
            else if (Blacklist.SiteNew(S)) now = "YOU ARE ON IT NOW, " + you;
            else now = "YOU ARE " + you + (Blacklist.CanChallengeUp(S) ? ", NEXT UP: " + Blacklist.Above(S).alias : "");
            yield return Blacklist.SiteName + ":  " + now;
            yield return "STREET LIST:  " + now;
            yield return now;
        }

        // =================== the boot screen ===================

        /// <summary>When it began (-1 = not running), and which of its two pictures is drawn.</summary>
        float pcBootAt = -1f;
        int pcBootPart;
        readonly List<GameObject> pcBootBits = new List<GameObject>();
        const float BootCheck = 1.5f, BootAll = 3.8f;

        /// <summary>The computer was not switched on yet today.</summary>
        bool PcBooting => PcSetOn && DeskSet.Boots && S != null && S.pcBootDay != S.day;

        static readonly string[] BootLines =
        {
            "SYSTEM CHECK", "Processor        300 MHz", "Memory           65,536 K        OK", "Hard disk        4.3 GB          OK",
            "CD recorder      4 x             OK", "Modem            28,800 bps      OK", "Keyboard, mouse                  OK", "Starting Windoors 98",
        };

        /// <summary>First the check, a line at a time; then the door and a bar that fills. Nothing to press: it is short.</summary>
        void BuildPcBoot()
        {
            pcHalfW = MenuKit.HalfWidth;
            float H = BodyH;
            var back = bodyViewport.GetComponent<Image>();
            bool check = pcBootPart == 0;
            if (back != null) back.color = check ? new Color(0.01f, 0.01f, 0.015f, 1f) : new Color(0.02f, 0.16f, 0.20f, 1f);
            pcBootBits.Clear();
            var page = body;
            body = PcLayer("PcBoot");
            if (check)
            {
                float rowH = Mathf.Min(38f, (H - 60f) / (BootLines.Length + 1)), left = -Mathf.Min(pcHalfW - 40f, 420f);
                var ink = new Color(0.80f, 0.84f, 0.80f, 1f);
                for (int i = 0; i < BootLines.Length; i++)
                {
                    float y = -30f - (i + (i == 0 ? 0f : i == BootLines.Length - 1 ? 1f : 0.5f)) * rowH;
                    var line = PcLayer("PcBoot" + i);
                    // three columns, so the words stand under each other in any font
                    var part = System.Text.RegularExpressions.Regex.Split(BootLines[i], " {2,}");
                    PcText(part[0], 24, left, y, 420f, rowH, ink, bold: i == 0, parent: line);
                    if (part.Length > 2) PcText(part[1], 24, left + 270f, y, 260f, rowH, ink, parent: line);
                    else if (part.Length > 1 && part[1] != "OK") PcText(part[1], 24, left + 270f, y, 260f, rowH, ink, parent: line);
                    if (part[part.Length - 1] == "OK") PcText("OK", 24, left + 560f, y, 60f, rowH, new Color(0.55f, 0.90f, 0.55f, 1f), parent: line);
                    pcBootBits.Add(line.gameObject);
                }
            }
            else
            {
                const int Blocks = 16;
                float by;
                if (WindoorsKit.Teal != null) { PcTealPicture(H, Color.white); by = -H * 0.70f; if (back != null) back.color = new Color32(0, 134, 137, 255); }   // (his picture; its name ends at 0.62 of it)
                else
                {
                    float logo = PixSize(Mathf.Min(H * 0.42f, 250f)), top = -Mathf.Max(20f, (H - logo - 150f) * 0.5f);
                    PixImage(body, "logo", -logo * 0.5f, top, logo);
                    PcText("Windoors 98", 44, -240f, top - logo - 8f, 480f, 60f, Color.white, TextAnchor.MiddleCenter, true);
                    by = top - logo - 92f;
                }
                float bw = Mathf.Min(420f, pcHalfW * 1.4f), cell = (bw - 8f) / Blocks;
                PcBevel(PcRect(body, "PcBootTrough", -bw * 0.5f, by, bw, 30f, new Color(0.01f, 0.07f, 0.09f, 1f)), false);
                for (int i = 0; i < Blocks; i++)
                    pcBootBits.Add(PcRect(body, "PcBootBlock", -bw * 0.5f + 4f + i * cell + 1f, by - 4f, cell - 2f, 22f, new Color(0.96f, 0.76f, 0.16f, 1f)).gameObject);
            }
            body = page;
            PcBootShow(Application.isPlaying ? (pcBootAt < 0f ? 0f : Time.unscaledTime - pcBootAt) : check ? BootCheck : BootCheck + (BootAll - BootCheck) * 0.6f);
        }

        /// <summary>The teal picture whole and in its own shape, in the middle; what is left at the sides is its own teal.</summary>
        RectTransform PcTealPicture(float H, Color tint)
        {
            var root = PcLayer("PcTeal");
            var pic = WindoorsKit.Teal;
            RawImage Put(string name, float w, Rect uv)
            {
                var ri = new GameObject(name, typeof(RectTransform)).AddComponent<RawImage>();
                ri.transform.SetParent(root, false);
                ri.texture = pic; ri.uvRect = uv; ri.color = tint; ri.raycastTarget = false;
                var rt = ri.rectTransform;
                rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 1f);
                rt.anchoredPosition = Vector2.zero;
                rt.sizeDelta = new Vector2(w, H);
                return ri;
            }
            float w0 = H * pic.width / pic.height;
            if (w0 < pcHalfW * 2f) Put("PcTealSides", pcHalfW * 2f, new Rect(0.02f, 0.02f, 0.01f, 0.01f));
            Put("PcTealPicture", w0, new Rect(0f, 0f, 1f, 1f));
            return root;
        }

        /// <summary>As many lines, or as many blocks, as the time that has passed is worth.</summary>
        void PcBootShow(float t)
        {
            int n = pcBootPart == 0 ? 1 + Mathf.FloorToInt(t / BootCheck * pcBootBits.Count) : Mathf.CeilToInt((t - BootCheck) / (BootAll - BootCheck - 0.15f) * pcBootBits.Count);
            for (int i = 0; i < pcBootBits.Count; i++)
                if (pcBootBits[i] != null && pcBootBits[i].activeSelf != i < n) pcBootBits[i].SetActive(i < n);
        }

        /// <summary>Every frame while it boots. True when the page was drawn anew.</summary>
        bool PcBootTick()
        {
            if (pcBootAt < 0f) { pcBootAt = Time.unscaledTime; pcBootPart = 0; PcSounds.Restart(); }
            float t = Time.unscaledTime - pcBootAt;
            if (t >= BootAll)
            {
                S.pcBootDay = S.day;
                pcBootAt = -1f;
                pcBootPart = 0;
                pcBootBits.Clear();
                Rebuild();
                return true;
            }
            if (PcLeaned && t >= BootLean) PcLean(false);   // (the desk first, then he bends to the screen)
            if (pcBootPart == 0 && t >= BootCheck) { pcBootPart = 1; Rebuild(); return true; }
            PcBootShow(t);
            return false;
        }
    }

    /// <summary>The provider: KOL, Keyboard Online (owner, 2026-12-25). Its name and its addresses stand here only; a save keeps
    /// which pages were read, never a name or an address.</summary>
    public static class KolNet
    {
        public const string Name = "KOL", Long = "KEYBOARD ONLINE", Scheme = "kol://";
        public static string Url(string host, string rest = "") => Scheme + host + ".kol/" + rest;
    }

    /// <summary>Private desktop art staged by tools/windoors-kit.ps1. Either file can be absent.</summary>
    public static class WindoorsKit
    {
        static Texture2D teal, hill;
        static bool askedTeal, askedHill;
        // The wallpaper preference is independent of the optional KOL and boot sequence.
        public static Texture2D Teal
        {
            get
            {
                if (!askedTeal) { askedTeal = true; teal = Resources.Load<Texture2D>("Devices/WindoorsKit/teal"); }
                return teal;
            }
        }
        public static Texture2D Hill
        {
            get
            {
                if (!askedHill) { askedHill = true; hill = Resources.Load<Texture2D>("Devices/WindoorsKit/hill"); }
                return hill;
            }
        }
    }

    /// <summary>A list row's words: white while the row is the navy one under the cursor or the pointer.</summary>
    public sealed class PcRowInk : MonoBehaviour, UnityEngine.EventSystems.ISelectHandler, UnityEngine.EventSystems.IDeselectHandler,
        UnityEngine.EventSystems.IPointerEnterHandler, UnityEngine.EventSystems.IPointerExitHandler
    {
        readonly List<Text> words = new List<Text>();
        readonly List<Color> inks = new List<Color>();
        bool selected, over;

        public void Add(Text t) { words.Add(t); inks.Add(t.color); }
        void Paint() { for (int i = 0; i < words.Count; i++) if (words[i] != null) words[i].color = selected || over ? Color.white : inks[i]; }
        public void OnSelect(UnityEngine.EventSystems.BaseEventData e) { selected = true; Paint(); }
        public void OnDeselect(UnityEngine.EventSystems.BaseEventData e) { selected = false; Paint(); }
        public void OnPointerEnter(UnityEngine.EventSystems.PointerEventData e) { over = true; Paint(); }
        public void OnPointerExit(UnityEngine.EventSystems.PointerEventData e) { over = false; Paint(); }
    }
}
