using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace PSXRacing.LifeSim
{
    /// <summary>
    /// WHAT THE THINGS ON THE DESK DO (LAB "deskset"; DeviceStageDesk makes them pickable), and THE MAIL: the letters on the
    /// left, the newest first with what is not read marked, the one that is open as a sheet of paper on the right, with the
    /// one thing it asks for as a button under it.
    /// </summary>
    public partial class LifeHomeScreen
    {
        /// <summary>He sits leaned back: the desk is in the picture, not the screen alone. Kept while he reads his mail.</summary>
        bool pcLean;
        /// <summary>The desk is seen this long before he bends to the screen that is starting up.</summary>
        const float BootLean = 1.3f;
        /// <summary>How many discs wait for a buyer: the stack on the desk (RECORDS counts them).</summary>
        internal static int DiscsWaiting { get; private set; }

        bool PcLeaned => PcSetOn && deviceUp && deviceStage != null && deviceStage.Leaned;

        void PcLean(bool back)
        {
            if (deviceStage == null || !deviceUp) return;
            pcLean = back;
            deviceStage.Lean(back);
            pcStart = false;
            WireNavigation();
        }

        /// <summary>Leaned back and at rest: only now do the things have their buttons, so the pad's cursor goes to the computer.</summary>
        void DeskArrived()
        {
            if (tab != "computer" || !PcLeaned || PcBooting || OverUp) return;
            focusAfterRebuild = "desk_pc";
            WireNavigation();
        }

        /// <summary>B on the bare desktop: back in the chair. False where there is no desk (a phone's full-window computer).</summary>
        bool PcLeanBack()
        {
            if (!PcSetOn || !deviceUp || deviceStage == null || !deviceStage.CanLean) return false;
            PcLean(true);
            return true;
        }

        static bool ShoulderPressed()
        {
            var pad = UnityEngine.InputSystem.Gamepad.current;
            var kb = UnityEngine.InputSystem.Keyboard.current;
            return pad != null && (pad.leftShoulder.wasPressedThisFrame || pad.rightShoulder.wasPressedThisFrame) ||
                   kb != null && (kb.pageUpKey.wasPressedThisFrame || kb.pageDownKey.wasPressedThisFrame);
        }

        /// <summary>The bills come, the discs are counted: before the desk is drawn.</summary>
        void DeskFresh()
        {
            if (!DeskSet.On) return;
            HomeMail.Arrive(S);
            int n = 0;
            if (PcFootageUp) CdsWaiting(ref n);
            DiscsWaiting = n;
            DynoDiscsLying = DynoCds != null ? DynoCds.Count : 0;
        }

        string DeskCaption(string id)
        {
            switch (id)
            {
                case "pc": return "COMPUTER";
                case "printer": return S.prints != null && S.prints.Count > 0 ? "PRINTED PAGES" : "PRINTER";
                case "mail": { int n = HomeMail.Unread(S); return n > 0 ? "MAIL:  " + n + " NEW" : "MAIL"; }
                case "phone": return PhoneLine.Ringing ? "PHONE:  PICK UP" : "PHONE";
                case "cds": return DiscsWaiting > 0 ? "DISCS:  " + DiscsWaiting + " TO SELL" : "DISCS";
            }
            return "";
        }

        void DeskPicked(string id)
        {
            if (tab != "computer" || (PhoneLine.Now != null && !(id == "phone" && PhoneLine.Ringing))) return;
            switch (id)
            {
                case "pc":
                    PcLean(false);
                    break;
                case "printer":
                    PcLean(false);
                    if (!PcBooting) PcOpenOwn("mine");
                    break;
                case "mail":
                    mailFrom = "computer";
                    mailOpen = null;
                    mailPage = 0;
                    tab = "mail";
                    Rebuild();
                    break;
                case "phone":
                    if (PhoneLine.Ringing) { PhoneLine.Answer(); break; }
                    string no = PhoneLine.TakeOut();
                    if (no != null) Toast(no);
                    break;
                case "cds":
                    if (PcBooting) { PcLean(false); break; }
                    if (PcFootageUp || DynoCds != null && DynoCds.Count > 0) { PcLean(false); PcOpenOwn("cds"); }
                    else Toast("NO DISCS TO SELL");
                    break;
            }
        }

        // =================== the mail ===================

        string mailFrom = "main", mailDoor = "";
        MailItem mailOpen, mailSheetOf;
        int mailPage, mailSheet;

        static readonly Color[] MailInk =
        {
            new Color(0.17f, 0.36f, 0.60f), new Color(0.56f, 0.30f, 0.16f), new Color(0.62f, 0.50f, 0.22f),
            new Color(0.30f, 0.30f, 0.33f), new Color(0.72f, 0.18f, 0.14f), new Color(0.80f, 0.40f, 0.12f),
        };

        /// <summary>A text cut into sheets of a height, always between two words.</summary>
        static List<string> Sheets(Text on, string all, float height)
        {
            var sheets = new List<string>();
            string rest = (all ?? "").Trim();
            while (rest.Length > 0 && sheets.Count < 20)
            {
                var ends = new List<int>();
                for (int i = 1; i < rest.Length; i++) if (char.IsWhiteSpace(rest[i]) && !char.IsWhiteSpace(rest[i - 1])) ends.Add(i);
                ends.Add(rest.Length);
                int lo = 0, hi = ends.Count - 1;
                while (lo < hi)
                {
                    int mid = (lo + hi + 1) / 2;
                    on.text = rest.Substring(0, ends[mid]);
                    if (on.preferredHeight + 2f <= height) lo = mid; else hi = mid - 1;
                }
                sheets.Add(rest.Substring(0, ends[lo]));
                rest = rest.Substring(ends[lo]).TrimStart();
            }
            return sheets;
        }

        void BuildMail()
        {
            mailDoor = "";
            HomeMail.Arrive(S);
            var list = HomeMail.All(S);
            float y = CdTop, footH = 50f, foot = CdFloor + footH;
            int unread = HomeMail.Unread(S);

            // ---- the head: what this is, how much of it is new ----
            EvLine("MAIL", 34, ColL, y, 200f, 44f, Color.white);
            if (unread > 0) CdPill(null, unread + " NEW", ColL + 118f + CdPillW(unread + " NEW"), y - 8f, StSoonBg);
            if (unread > 1)
            {
                var all = CdButton("Btn_mail_all", ColR - 230f, y, 230f, 44f, CdPressBg, () => { foreach (var m in list) m.read = true; LifeSimManager.Save(); Rebuild(); });
                EvLine("MARK ALL AS READ", 20, -105f, 0f, 210f, 44f, Color.white, TextAnchor.MiddleCenter, true, all.transform);
            }
            y -= 54f;

            var back = CdButton("Btn_mail_back", ColL, foot, 200f, footH, CdPressBg, GoBack);
            EvLine(mailFrom == "computer" ? "<  DESK" : "<  BACK", 22, -90f, 0f, 180f, footH, Color.white, TextAnchor.MiddleCenter, true, back.transform);
            if (list.Count == 0)
            {
                CdPanel("MailNone", ColL, y, ColW, 90f);
                EvLine("NO MAIL TODAY", 26, ColL + 20f, y - 16f, ColW - 40f, 34f, Color.white);
                EvLine("BILLS COME A WEEK BEFORE THE 1ST. CLUBS, EVENTS AND YOUR BOSS WRITE WHEN THEY WANT SOMETHING.", 20, ColL + 20f, y - 50f, ColW - 40f, 26f, EvSilver, TextAnchor.MiddleLeft, false);
                return;
            }

            // ---- left: the letters ----
            const float G = 10f, RowH = 68f, RowGap = 6f;
            float room = y - (foot + G), lw = Mathf.Floor(ColW * 0.42f), rx = ColL + lw + 14f, rw = ColW - lw - 14f;
            int fit = Mathf.Max(1, Mathf.FloorToInt((room + RowGap) / (RowH + RowGap))), pages = Mathf.Max(1, Mathf.CeilToInt(list.Count / (float)fit));
            if (mailOpen == null || !list.Contains(mailOpen)) { mailOpen = list.Find(m => !m.read) ?? list[0]; }
            mailPage = Mathf.Clamp(list.IndexOf(mailOpen) / fit, 0, pages - 1);   // (the list stands where the open letter is, whatever the window)
            bool news = !mailOpen.read;
            mailOpen.read = true;
            if (news && Application.isPlaying) LifeSimManager.Save();
            float ry = y;
            for (int i = mailPage * fit; i < Mathf.Min(list.Count, (mailPage + 1) * fit); i++)
            {
                var m = list[i];
                bool open = m == mailOpen;
                var b = CdButton("Btn_mail_" + i, ColL, ry, lw, RowH, open ? CdAmberBg : CdPressBg, () => { mailOpen = m; Rebuild(); });
                EvRound(b.transform, "MailMark", -lw * 0.5f + 8f, -9f, 7f, RowH - 18f, MailInk[(int)HomeMail.KindOf(m)], 3f);
                string when = LifeRules.LogDate(m.day).ToUpperInvariant();
                float dw = Mathf.Ceil(EvTextW(when, 20, false) * EvSq) + 6f, l = -lw * 0.5f + 26f, iw = lw - 38f, pw = 0f;
                if (!m.read) pw = CdPill(b.transform, "NEW", lw * 0.5f - 12f, -7f, StSoonBg, 26f) + 8f;
                else EvLine(when, 20, lw * 0.5f - 12f - dw, -8f, dw, 24f, MenuKit.Dim, TextAnchor.MiddleRight, false, b.transform);
                EvLine(HomeMail.From(m).ToUpperInvariant(), 20, l, -8f, iw - (m.read ? dw + 8f : pw), 24f, open ? MenuKit.Accent : EvSilver, TextAnchor.MiddleLeft, true, b.transform);
                EvLine(m.subject.ToUpperInvariant(), 22, l, -34f, iw, 27f, Color.white, TextAnchor.MiddleLeft, true, b.transform, 0.80f);
                ry -= RowH + RowGap;
            }
            if (pages > 1)
            {
                float bw = 56f, right = ColL + lw;
                PagerItems = list.Count; PagerItemsShown = fit;
                pagerTurnAct = d => { mailPage += d; mailOpen = list[Mathf.Clamp(mailPage * fit, 0, list.Count - 1)]; Rebuild(); };
                pagerHasPrev = mailPage > 0; pagerHasNext = mailPage < pages - 1; listPager = true;
                var prev = CdButton("Btn_pager_prev", ColL + 214f, foot, bw, footH, CdPressBg, pagerHasPrev ? (UnityEngine.Events.UnityAction)(() => PagerStep(-1)) : null);
                EvLine("<", 26, -bw * 0.5f, 0f, bw, footH, pagerHasPrev ? Color.white : MenuKit.Dim, TextAnchor.MiddleCenter, true, prev.transform);
                var next = CdButton("Btn_pager_next", right - bw, foot, bw, footH, CdPressBg, pagerHasNext ? (UnityEngine.Events.UnityAction)(() => PagerStep(1)) : null);
                EvLine(">", 26, -bw * 0.5f, 0f, bw, footH, pagerHasNext ? Color.white : MenuKit.Dim, TextAnchor.MiddleCenter, true, next.transform);
                EvLine((mailPage + 1) + " / " + pages, 22, ColL + 214f + bw, foot, right - bw - (ColL + 214f + bw), footH, EvSilver, TextAnchor.MiddleCenter);
            }

            // ---- right: the letter that is open ----
            var kind = HomeMail.KindOf(mailOpen);
            string what = null;
            UnityEngine.Events.UnityAction act = null;
            void Go(string page) { mailDoor = page; tab = page; Rebuild(); }
            string head = mailOpen.subject, mag = RaceFootage.Up ? RaceFootage.MagOfMail(mailOpen) : null;
            if (mag != null) { what = "SEE THEIR SITE"; act = () => OpenSite(Places.ById(mag)); }
            else if (kind == HomeMail.Kind.Bill) { what = "SEE ALL YOUR BILLS"; act = () => { billsView = ""; Go("bills"); }; }
            else if (head.StartsWith("AN INVITATION"))
            {
                var club = System.Array.Find(Clubs.All, c => head.EndsWith(c.name));
                if (club != null) { what = "CALL THEM"; act = () => { string no = PhoneLine.Ring("club:" + club.id, "", "", call => Rebuild()); if (no != null) Toast(no); }; }
            }
            else if (kind == HomeMail.Kind.Street && S.blInvited && !head.StartsWith("WORD"))
            {
                // A call-out is answered on its own page; the invitation (and a call-out that is over) opens the list where it stands.
                if (Blacklist.Opponent(S) != null && head != Blacklist.InviteHead) { what = "ANSWER THE CALL-OUT"; act = () => Go("rivals"); }
                else if (PcSites.On) { what = "OPEN THE SITE"; act = PcOpenList; }
                else { what = "SEE THE LIST"; act = () => Go("rivals"); }
            }
            else if (kind == HomeMail.Kind.Invite && head.StartsWith("SIGNED UP") || head.StartsWith("WORD ON")) { what = "SEE THE EVENTS"; act = () => { evView = ""; Go("events"); }; }
            float sheetH = room;
            var sheet = MenuKit.Rect(body, "MailSheet", new Vector2(0.5f, 1f), new Vector2(0f, 1f), new Vector2(rx, y), new Vector2(rw, sheetH), new Color(0.955f, 0.940f, 0.895f, 1f));
            sheet.GetComponent<Image>().raycastTarget = false;
            Color ink = new Color(0.10f, 0.10f, 0.12f), soft = new Color(0.36f, 0.35f, 0.34f), mark = MailInk[(int)kind];
            var bar = MenuKit.Rect(sheet, "MailBar", new Vector2(0f, 1f), new Vector2(0f, 1f), Vector2.zero, new Vector2(rw, 10f), mark);
            bar.GetComponent<Image>().raycastTarget = false;
            Text T(string s, int size, float lx, float ty, float tw, float th, Color c, TextAnchor a = TextAnchor.MiddleLeft, bool bold = false)
            {
                var t = MenuKit.Label(sheet, s, size, new Vector2(0f, 1f), new Vector2(a == TextAnchor.MiddleRight ? lx + tw : lx, ty), a, c, tw, th, bold);
                var ol = t.GetComponent<Outline>();
                if (ol != null) ol.enabled = false;
                FitNoCut(t, tw);
                return t;
            }
            const float M = 30f;
            float iw2 = rw - 2f * M, cy = -28f;
            T(HomeMail.From(mailOpen).ToUpperInvariant(), 24, M, cy, iw2 * 0.64f, 32f, mark, TextAnchor.MiddleLeft, true);
            T(LifeRules.DateLabel(mailOpen.day), 20, M + iw2 * 0.64f, cy, iw2 * 0.36f, 32f, soft, TextAnchor.MiddleRight);
            cy -= 48f;
            var title = MenuKit.Para(sheet, mailOpen.subject.ToUpperInvariant(), 28, new Vector2(0f, 1f), new Vector2(M, cy), out float th1, TextAnchor.UpperLeft, ink, iw2, true);
            var o1 = title.GetComponent<Outline>(); if (o1 != null) o1.enabled = false;
            cy -= th1 + 18f;
            var rule = MenuKit.Rect(sheet, "MailRule", new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(M, cy), new Vector2(iw2, 2f), new Color(soft.r, soft.g, soft.b, 0.5f));
            rule.GetComponent<Image>().raycastTarget = false;
            cy -= 18f;
            // The type is as large as the sheet has room for, never under the smallest.
            float left = sheetH + cy - 24f;
            Text words = null;
            for (int size = 26; size >= MenuKit.MinLabelSize; size -= 2)
            {
                if (words != null) KillNow(words.rectTransform);
                words = MenuKit.Para(sheet, HomeMail.Body(mailOpen), size, new Vector2(0f, 1f), new Vector2(M, cy), out float used, TextAnchor.UpperLeft, ink, iw2);
                var o = words.GetComponent<Outline>(); if (o != null) o.enabled = false;
                if (used <= left) { left = -1f; break; }
            }
            if (left > 0f)
            {
                // A long letter in a low window: it has sheets of its own, turned one by one, the last one back to the first.
                if (mailSheetOf != mailOpen) { mailSheetOf = mailOpen; mailSheet = 0; }
                words.fontSize = 22;
                var sheets = Sheets(words, HomeMail.Body(mailOpen), left);
                mailSheet = Mathf.Clamp(mailSheet, 0, sheets.Count - 1);
                words.text = sheets[mailSheet];
                words.rectTransform.sizeDelta = new Vector2(iw2, Mathf.Ceil(words.preferredHeight) + 2f);
                int all = sheets.Count;
                CdAction("Btn_mail_sheet", "PAGE  " + (mailSheet + 1) + " / " + all + "  >", null, rx, foot, Mathf.Min(240f, what != null ? rw - 330f : rw), footH, CdPressBg, () => { mailSheet = (mailSheet + 1) % all; Rebuild(); }, null, 22);
            }
            if (what != null) CdAction("Btn_mail_act", what, null, rx + rw - 320f, foot, 320f, footH, StSoonBg, act, null, 24);
        }
    }
}
