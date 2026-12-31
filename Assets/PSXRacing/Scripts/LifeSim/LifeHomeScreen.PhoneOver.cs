using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using PSXRacing.Devices;

namespace PSXRacing.LifeSim
{
    /// <summary>
    /// A CALL OVER THE PAGE (LAB "phoneover"; owner, 2026-12-25). The page under it is not touched: no tab changes, nothing is
    /// built again until the phone is put away, and then it is the page that was there. This is the hand's side of a call:
    ///
    ///   Bell      the phone rings: who, PICK IT UP, LET THE MACHINE GET IT; after four rings the machine has it
    ///   PickUp    the hand has it; with nobody in mind, the numbers stand beside it
    ///   Dial      the keys go down with their tones        any press: no waiting
    ///   Tone      it rings at the other end                any press: no waiting
    ///   Talk      BuildPhoneTalk's page, drawn by OverTalk beside the handset
    ///
    /// B, Escape and 0 are always one step back or HANG UP and never reach the page. An answer that leads out of the house (the
    /// cab, a seller's street, the paper's desk) changes the page, and that ends the call.
    /// </summary>
    public partial class LifeHomeScreen
    {
        static bool OverOn => PhoneLine.On && PhoneTalkOn;

        PhoneOver over;
        bool OverUp => over != null && over.Up;
        /// <summary>The words are being drawn beside the handset, not on a page.</summary>
        bool overDrawing;
        /// <summary>Inside Relayout: the page under the call is built again.</summary>
        bool overUnder;
        /// <summary>The phone was taken with nobody in mind: a talk that ends is the numbers again.</summary>
        bool overBook;
        PhoneStep overStep = PhoneStep.Over;
        float overAt, overTalkAt;
        int overDialed, overSecond = -1;
        /// <summary>The control the page's cursor was on, and the message a shop is calling about.</summary>
        string overFocus;
        PhoneMessage overMessage;
        /// <summary>The page a call led away from: BACK there from the page it led to.</summary>
        string overDoorFrom = "";

        const float LiftSeconds = 0.42f, KeySeconds = 0.125f, FarWait = 1.9f;
        const int BellRings = 4;

        // =================== the call begins and ends ===================

        void OverOpen(PhoneCall call)
        {
            lineTab = tab;
            overBook = !call.theyRang && call.place == "";
            OverForget();
            var on = EventSystem.current != null ? EventSystem.current.currentSelectedGameObject : null;
            overFocus = on != null && on.name.StartsWith("Btn_", System.StringComparison.Ordinal) ? on.name.Substring(4) : null;
            OverMake();
            if (ground != null) GroundOpen();
            over.Show();
            OverEnter(call.step);
        }

        void OverMake()
        {
            if (over != null) return;
            using var _ = OverMade.Auto();
            over = PhoneOver.Make(transform);
            over.Tapped = OverTap;
            over.OnDesk = at => OverDeskSeen && OverDesk.PhoneAt(at);
        }

        /// <summary>Nothing of the last talk stays.</summary>
        void OverForget()
        {
            TalkDrop();
            towStep = 0; towDest = null; towDoneCar = ""; phoneHoldShelf = HoldNotPicking;
            phonePlace = ""; phoneFrom = ""; phoneSaid = ""; phoneOptPage = 0; phoneListPage = 0;
        }

        void OverClose(PhoneCall call)
        {
            bool led = tab != lineTab;
            if (led) overDoorFrom = lineTab;
            PhoneSounds.Quiet();
            if (overStep != PhoneStep.Bell) PhoneSounds.Play(PhoneSounds.Cue.Down);
            overStep = PhoneStep.Over;
            overMessage = null;
            lineTab = null;
            OverForget();
            if (over == null) return;
            // the car he came in has gone on the truck: no way back out to it
            var gone = Town.TownReturn.Pending ? CarWhere.StandPlace(S, S.FindCar(Town.TownReturn.CarId)) : null;
            if (gone != null && gone.name != Town.TownReturn.VenueName) Town.TownReturn.Clear();
            // what was being said at the top goes on over the page
            string say = statusText != null && statusText.transform.IsChildOf(over.Canvas.transform) ? statusText.text : null;
            if (say != null) { Destroy(statusText.transform.parent.gameObject); statusText = null; }
            over.Hide();
            if (ground != null) { GroundClose(led, say); return; }
            if (led || lineGone) return;   // (the page it led to is being built by whoever led there)
            if (Application.isPlaying && isActiveAndEnabled) { StartCoroutine(OverPageAgain(overFocus, say)); return; }
            focusAfterRebuild = overFocus;
            Rebuild();
            if (say != null) Toast(say);
        }

        /// <summary>The page under the call drawn again in a frame of its own (12-26: with the phone's going it was one long one).</summary>
        System.Collections.IEnumerator OverPageAgain(string focus, string say)
        {
            string at = tab;
            yield return null;
            if (tab == at && !OverUp) { focusAfterRebuild = focus; Rebuild(); }
            if (say != null) Toast(say);
        }

        /// <summary>A shop calls while he is at home: the bell, over whatever page is up.</summary>
        void OverRing()
        {
            var m = ShopTalk.Ringing;
            if (m == null || !OverOn || PhoneLine.Busy || Town.TownReturn.Pending || CarWhere.HerePlace(S) != null || DynoShop.There(S) || GapAtTrack) return;
            if (m.heard) { ShopTalk.Ringing = null; return; }
            overMessage = m;
            if (PhoneLine.RingHere(m.place, PhoneLine.AboutMessage) != null) { overMessage = null; return; }   // (not now: a notice is up)
            ShopTalk.Ringing = null;
        }

        /// <summary>The desk before him: his own, or the shop's. Null on foot and on a page that fills the window.</summary>
        Devices.DeviceStage OverDesk => ground != null ? ground.Desk : deviceUp ? deviceStage : null;
        /// <summary>His phone lies on it in sight: there it rings.</summary>
        bool OverDeskSeen => OverDesk != null && OverDesk.PhoneInSight;

        // =================== step by step ===================

        void OverEnter(PhoneStep step)
        {
            overStep = step;
            overAt = Time.unscaledTime;
            over.Ring(step == PhoneStep.Bell, OverDeskSeen);   // (one phone: in its base while it rings there in sight)
            switch (step)
            {
                case PhoneStep.Bell: PhoneSounds.Loop(PhoneSounds.Cue.Bell); break;
                case PhoneStep.PickUp: PhoneSounds.Quiet(); PhoneSounds.Play(PhoneSounds.Cue.Lift); break;
                case PhoneStep.Dial: PhoneSounds.Quiet(); overDialed = 0; break;
                case PhoneStep.Tone: PhoneSounds.Loop(PhoneSounds.Cue.Far); break;
                case PhoneStep.Talk:
                    PhoneSounds.Quiet();
                    PhoneSounds.Play(PhoneSounds.Cue.Open);
                    overTalkAt = Time.unscaledTime;
                    OverTalkBegins();
                    if (!OverUp) return;
                    break;
            }
            OverDraw();
        }

        void OverTalkBegins()
        {
            var c = PhoneLine.Now;
            phonePlace = c.place; phoneFrom = ""; phoneSaid = ""; phoneDoor = ""; phoneOptPage = 0;
            if (overMessage != null)
            {
                var m = overMessage;
                overMessage = null;
                m.heard = true;
                talk = PhoneTalk.PickUp(S, m);
                if (talk == null) { PhoneLine.HangUp(); return; }   // (settled since)
                phonePlace = talk.place.id;
            }
            else
            {
                using (OverOpens.Auto()) talk = PhoneTalk.Open(S, c);
                if (talk != null) phonePlace = talk.place.id;   // (on Tony's line, but the towing company is hungry: it is their call, not his)
            }
            if (c.matter == PhoneLine.AboutCar && towStep == 0 && S.FindCar(c.id) != null) { towCarId = c.id; towStep = 1; }
            LifeSimManager.Save();
        }

        /// <summary>From the numbers, or from one talk to the next number: that number is dialed.</summary>
        void OverDial(string place, string matter = "", string id = "")
        {
            TalkDrop();
            phonePlace = ""; phoneFrom = ""; phoneSaid = ""; phoneOptPage = 0;
            PhoneLine.Pick(place, matter, id);
            PhoneLine.To(PhoneStep.Dial);
            OverEnter(PhoneStep.Dial);
        }

        /// <summary>HANG UP, the end key, 0, B: the numbers again when he came from them, else the phone goes back.</summary>
        void OverHang()
        {
            var c = PhoneLine.Now;
            if (c == null) return;
            bool line = c.step == PhoneStep.Talk || c.step == PhoneStep.Dial || c.step == PhoneStep.Tone;
            if (line) { PhoneSounds.Quiet(); PhoneSounds.Play(PhoneSounds.Cue.Hang); }
            if (!overBook || !line && phonePlace == "") { PhoneLine.HangUp(); return; }   // (the answering machine: back to the numbers too)
            OverForget();
            PhoneLine.Pick("");
            PhoneLine.To(PhoneStep.PickUp);
            overStep = PhoneStep.PickUp;   // (it is in the hand already: no second lift)
            overAt = Time.unscaledTime;
            OverDraw();
        }

        /// <summary>Whether a press says "no waiting" now.</summary>
        bool OverWaiting => overStep == PhoneStep.Dial || overStep == PhoneStep.Tone || overStep == PhoneStep.PickUp && PhoneLine.Now != null && PhoneLine.Now.place != "";

        void OverSkip()
        {
            if (OverUp && OverWaiting && Time.unscaledTime - overAt > 0.05f) PhoneLine.To(PhoneStep.Talk);
        }

        /// <summary>A key of the handset under the pointer.</summary>
        void OverTap(char k)
        {
            if (!OverUp || PhoneLine.Now == null) return;
            if (k != ' ') over.Key(k);
            if (overStep == PhoneStep.Bell) { if (k == 'T') PhoneLine.Answer(); else if (k == 'E') PhoneLine.HangUp(); return; }
            if (k == 'E') { OverHang(); return; }
            if (OverWaiting) { OverSkip(); return; }
            if (k >= '0' && k <= '9') OverDigit(k - '0', false);
        }

        void OverDigit(int d, bool show = true)
        {
            var act = d == 0 ? phoneZero : d - 1 < phoneActs.Count ? phoneActs[d - 1] : null;
            if (act == null) return;
            if (show) over.Key((char)('0' + d));
            act.Invoke();
        }

        /// <summary>Every frame from Update. True: the phone has the keys, the pad and the pointer (also in the frame it is put away in).</summary>
        bool OverTick()
        {
            if (!OverUp)
            {
                if (OverOn && !PhoneLine.Busy) { if (++overRest > 20) OverWarm(); } else overRest = 0;
                return OverOn && PhoneLine.Busy;
            }
            var c = PhoneLine.Now;
            if (c == null) return true;
            if (c.step != overStep) { OverEnter(c.step); return true; }   // (picked up on the desk, or no waiting)
            // (a frame that takes long, the phone drawn for the first time, a street loading, is not ringing time: the four rings are there to be heard)
            if (overStep == PhoneStep.Bell && Time.unscaledDeltaTime > 0.25f) overAt += Time.unscaledDeltaTime - 0.25f;
            if (overStep != PhoneStep.Talk) OverWarm();   // (a call that comes before the page had its rest)
            float t = Time.unscaledTime - overAt;
            var pad = Gamepad.current;
            var kb = Keyboard.current;
            bool back = (pad != null && pad.buttonEast.wasPressedThisFrame) || (kb != null && kb.escapeKey.wasPressedThisFrame);
            bool take = PhoneKey();
            var place = c.Place;
            string number = place != null && place.phone != null ? place.phone : "";
            switch (overStep)
            {
                case PhoneStep.Bell:
                    over.Blink(t % PhoneSounds.BellSeconds < 1.1f && t * 8f % 2f < 1f);
                    if (take) PhoneLine.Answer();
                    else if (back || t > BellRings * PhoneSounds.BellSeconds) PhoneLine.HangUp();
                    return true;
                case PhoneStep.PickUp:
                    if (back || take && t > 0.2f) { OverHang(); return true; }
                    if (c.place != "" && t > LiftSeconds) PhoneLine.To(c.theyRang ? PhoneStep.Talk : PhoneStep.Dial);
                    break;
                case PhoneStep.Dial:
                {
                    if (back) { OverHang(); return true; }
                    int due = Mathf.FloorToInt(t / KeySeconds), n = 0;
                    foreach (char ch in number)
                    {
                        if (ch < '0' || ch > '9') continue;
                        if (n++ < overDialed) continue;
                        if (overDialed > due) break;
                        overDialed++;
                        over.Key(ch);
                        PhoneSounds.Key(ch);
                        OverLcd();
                        break;   // (a slow frame drops no key: the rest follow a frame apart)
                    }
                    int digits = 0;
                    foreach (char ch in number) if (ch >= '0' && ch <= '9') digits++;
                    if (overDialed >= digits && t > digits * KeySeconds + 0.25f) { over.Key('T'); PhoneLine.To(PhoneStep.Tone); }
                    break;
                }
                case PhoneStep.Tone:
                    if (back) { OverHang(); return true; }
                    if (t > FarWait) PhoneLine.To(PhoneStep.Talk);
                    break;
                case PhoneStep.Talk:
                    if (back) { if (!TowStepBack()) OverHang(); return true; }
                    if (take) { overBook = false; OverHang(); return true; }
                    if ((int)(Time.unscaledTime - overTalkAt) != overSecond) OverLcd();
                    break;
            }
            if (kb != null)
                for (int d = 0; d <= 9; d++)
                    if (DigitPressed(kb, d)) { OverDigit(d); return true; }
            return true;
        }

        static int overWarm;
        int overRest;
        bool overReady;
        /// <summary>For the measuring run: what each piece took, in ms.</summary>
        internal static string OverWarmed = "";
        RectTransform overTrial;

        /// <summary>
        /// The first talk of a session stood still for 60 to 70 ms while its words, its answers, its letters and its icons were made
        /// (measured 12-26), and the phone itself for 30. They are made a third of a second after a page or a room is up, one piece every
        /// third frame; the last piece is a page nobody sees.
        /// </summary>
        void OverWarm()
        {
            const int Pieces = 14, Apart = 3;
            if (!overReady && !OverUp)
            {
                // (the handset is this scene's: made, then drawn once)
                if (overRest % Apart != 0) return;
                float t1 = Time.realtimeSinceStartup;
                bool there = over != null;
                if (!there) OverMake(); else { over.Warm(); overReady = true; }
                OverWarmed += (there ? " drawn:" : " phone:") + ((Time.realtimeSinceStartup - t1) * 1000f).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture);
                return;
            }
            if (overWarm > Pieces * Apart) return;
            int at = overWarm++;
            if (at % Apart != 0) return;
            float t0 = Time.realtimeSinceStartup;
            switch (at / Apart)
            {
                case 0: PhoneTexts.Ready(); break;
                case 1: PhoneTalk.Ready(); break;
                case 2: MenuIcons.Get("phone"); break;
                case 3: MenuIcons.Get("calendar"); break;
                case 4: MenuIcons.Get("cash"); break;
                case 5: MenuIcons.Get("warning"); break;
                case 6: MenuIcons.Get("star"); break;
                case 7: OverTrial(28, true); break;   // (the letters a talk is drawn in)
                case 8: OverTrial(26, false); break;
                case 9: OverTrial(24, true); break;
                case 10: OverTrial(22, true); break;
                case 11: OverTrial(20, true); break;
                case 12: OverTrial(20, false); break;
                case 13: OverTrial(0, false); break;
                default: if (overTrial != null) Destroy(overTrial.gameObject); overTrial = null; break;
            }
            OverWarmed += " " + (at / Apart) + ":" + ((Time.realtimeSinceStartup - t0) * 1000f).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture);
        }

        /// <summary>Letters of one size, or (0) a whole page of a talk, where nobody sees or presses them.</summary>
        void OverTrial(int letters, bool bold)
        {
            if (overTrial == null)
            {
                overTrial = (RectTransform)MenuKit.Canvas(transform, "PhoneTrial", -100).transform;
                var g = overTrial.gameObject.AddComponent<CanvasGroup>();
                g.alpha = 0f; g.interactable = g.blocksRaycasts = false;
            }
            const string All = "ABCDEFGHIJKLMNOPQRSTUVWXYZ abcdefghijklmnopqrstuvwxyz 0123456789 .,:;'\"!?-$%()[]";
            var bodyWas = body; var zeroWas = phoneZero; var actsWas = phoneActs.ToArray(); bool drawingWas = overDrawing;
            float insetWas = sideInset;
            body = overTrial; sideInset = 0f; overDrawing = true;
            try
            {
                if (letters > 0) { EvLine(All, letters, 0f, 0f, 2000f, 40f, Color.white, TextAnchor.MiddleLeft, bold); return; }
                var rows = new List<TalkRow>();
                for (int i = 0; i < 3; i++) rows.Add(new TalkRow { tag = i == 1 ? PhoneTalk.Street : null, text = "All right, bring it in then.", under = i == 0 ? "$0" : null, name = "trial_" + i, act = null });
                OverTalk(PhoneLine.Now != null ? PhoneLine.Now.Place : null, "Yes, this is the shop. What can we do for you today?", "They write it down.", rows, null, null, false);
            }
            finally
            {
                body = bodyWas; sideInset = insetWas; overDrawing = drawingWas; phoneZero = zeroWas;
                phoneActs.Clear(); phoneActs.AddRange(actsWas);
            }
        }

        /// <summary>The key for the phone itself: P, or the pad's VIEW / SELECT.</summary>
        static bool PhoneKey()
        {
            var pad = Gamepad.current;
            var kb = Keyboard.current;
            return (pad != null && pad.selectButton.wasPressedThisFrame) || (kb != null && kb.pKey.wasPressedThisFrame);
        }

        // ---------------- the strip's phone ----------------

        /// <summary>The strip's end holds the phone itself: a key, not a page (a finger and a mouse have no P).</summary>
        const float PhoneStripW = 84f;
        Button phoneKeyBtn;
        Text phoneKeyCount;
        bool overBuilt;

        void PhoneStripBuild(Transform bar)
        {
            phoneKeyBtn = null; phoneKeyCount = null;
            if (!OverOn || spot != null) return;   // (at the seller's he talks to the seller)
            phoneKeyBtn = MenuKit.Button(bar, "", new Vector2(1f, 0.5f), new Vector2(-6f, 0f), new Vector2(PhoneStripW - 12f, TabH - 14f), PhoneTakeOut, MenuKit.MinLabelSize, CdPressBg);
            phoneKeyBtn.gameObject.name = "Btn_take_phone";
            var icon = new GameObject("PhoneIcon", typeof(RectTransform)).AddComponent<Image>();
            icon.transform.SetParent(phoneKeyBtn.transform, false);
            icon.sprite = MenuIcons.Get("phone");
            icon.preserveAspect = true;
            icon.raycastTarget = false;
            icon.rectTransform.sizeDelta = new Vector2(36f, 36f);
            phoneKeyCount = phoneKeyBtn.GetComponentInChildren<Text>(true);
            PhoneStripCount();
        }

        /// <summary>How many messages wait on the machine: the number beside the phone, and the phone in amber.</summary>
        void PhoneStripCount()
        {
            if (phoneKeyBtn == null) return;
            int n = ShopTalk.Unheard(S);
            var icon = phoneKeyBtn.transform.Find("PhoneIcon").GetComponent<Image>();
            icon.color = n > 0 ? MenuKit.Accent : new Color(0.86f, 0.86f, 0.88f, 1f);
            icon.rectTransform.anchoredPosition = new Vector2(n > 0 ? -14f : 0f, 0f);
            if (phoneKeyCount == null) return;
            phoneKeyCount.gameObject.SetActive(n > 0);
            phoneKeyCount.text = n.ToString();
            phoneKeyCount.color = MenuKit.Accent;
            phoneKeyCount.alignment = TextAnchor.MiddleCenter;
            phoneKeyCount.rectTransform.offsetMin = new Vector2(PhoneStripW * 0.42f, phoneKeyCount.rectTransform.offsetMin.y);
        }

        /// <summary>Every frame on a page of the house: the phone comes out, whom to call is the first thing.</summary>
        bool PhoneKeyTick()
        {
            if (!OverOn || !PhoneKey()) return false;
            var on = EventSystem.current != null ? EventSystem.current.currentSelectedGameObject : null;
            if (on != null && on.GetComponent<InputField>() != null || tab == "plate") return false;   // (a P is a letter there)
            PhoneTakeOut();
            return true;
        }

        void PhoneTakeOut()
        {
            if (GapAtTrack) { Toast("NO TELEPHONE IN THE PADDOCK"); return; }   // life148
            string no = PhoneLine.TakeOut();
            if (no != null) Toast(no.ToUpperInvariant());
        }

        /// <summary>The page's CALL: this number, or the reason it cannot be called now.</summary>
        void PhoneRing(string place, string matter = "", string id = "")
        {
            string no = PhoneLine.Ring(place, matter, id);
            if (no != null) Toast(no.ToUpperInvariant());
        }

        // =================== what it shows ===================

        static readonly Unity.Profiling.ProfilerMarker OverDrawn = new Unity.Profiling.ProfilerMarker("Phone.Page"), OverMade = new Unity.Profiling.ProfilerMarker("Phone.Make"), OverOpens = new Unity.Profiling.ProfilerMarker("Phone.Open");
        void OverDraw()
        {
            if (!OverUp || PhoneLine.Now == null) return;
            using var _ = OverDrawn.Auto();
            var c = PhoneLine.Now;
            var cur = MenuNav.Selected(over.Body);
            string was = cur != null ? cur.gameObject.name : null;
            var bodyWas = body;
            float insetWas = sideInset;
            over.Clear();
            body = over.Body;
            sideInset = 0f;
            phoneActs.Clear();
            phoneZero = null;
            BellTop = 0f;
            overDrawing = true;
            try
            {
                if (overStep == PhoneStep.Bell) OverBell(c);
                else if (overStep == PhoneStep.Talk || c.place == "") BuildPhoneTalk();
                else OverCalling(c);
            }
            finally { overDrawing = false; body = bodyWas; sideInset = insetWas; }
            OverLcd();

            var rows = MenuNav.Collect(over.Body);
            MenuNav.Column(rows);
            Selectable first = null;
            if (was != null) first = rows.Find(s => s.gameObject.name == was);
            if (first == null) first = rows.Find(s => s.gameObject.name == "Btn_talk_1" || s.gameObject.name == "Btn_phoneopt_1");
            if (first == null && rows.Count > 0) first = rows[0];
            MenuNav.Select(first);
            MenuNav.Defer(MenuNav.Watch(gameObject, first), null, rows, null);
        }

        static readonly string[] lcdNone = new string[0];

        /// <summary>The handset's own small screen: the day, the number as it is dialed, who it is and how long.</summary>
        void OverLcd()
        {
            var c = PhoneLine.Now;
            if (over == null || c == null) return;
            var p = Places.ById(string.IsNullOrEmpty(phonePlace) || phonePlace == MachineId ? c.place : phonePlace);
            string number = p != null && p.phone != null ? p.phone : "";
            var who = LcdName(phonePlace == MachineId ? "MESSAGES" : p != null ? p.name : "");
            switch (overStep)
            {
                case PhoneStep.Bell: over.Lcd("CALL FROM", who, "", true); return;
                case PhoneStep.Dial:
                {
                    int n = 0, at = 0;
                    while (at < number.Length && n < overDialed) { if (number[at] >= '0' && number[at] <= '9') n++; at++; }
                    over.Lcd("", new[] { number.Substring(0, at) }, "");
                    return;
                }
                case PhoneStep.Tone: over.Lcd("CALLING", who, number); return;
                case PhoneStep.Talk:
                {
                    int s = Mathf.Max(0, (int)(Time.unscaledTime - overTalkAt));
                    overSecond = s;
                    over.Lcd("", who, (s / 60).ToString("00") + ":" + (s % 60).ToString("00"), true);
                    return;
                }
                default:
                    over.Lcd(LifeRules.LogDate(Mathf.Max(1, S.day)), c.place == "" ? new[] { LifeRules.SlotNames[Mathf.Clamp(S.slotIndex, 0, LifeRules.SlotCount - 1)] } : lcdNone, c.place == "" ? "NAMES" : "", true);
                    return;
            }
        }

        /// <summary>A name in up to two lines of thirteen letters.</summary>
        static string[] LcdName(string s)
        {
            const int Most = 13;
            if (string.IsNullOrEmpty(s) || s.Length <= Most) return new[] { s ?? "" };
            int cut = -1;
            for (int i = 1; i < s.Length && i <= Most; i++) if (s[i] == ' ') cut = i;
            return cut > 0 ? new[] { s.Substring(0, cut), s.Substring(cut + 1) } : new[] { s.Substring(0, Most) };
        }

        static readonly Color OverBg = new Color(0.060f, 0.060f, 0.067f, 0.985f);

        /// <summary>The panel the words stand on, its lower edge at the window's foot.</summary>
        void OverPanel(Rect r, float h)
        {
            float top = r.y + h;
            EvRound(body, "PhonePanelEdge", r.x - 2f, top + 2f, r.width + 4f, h + 4f, new Color(0.40f, 0.29f, 0.10f, 1f), 14f);
            var p = EvRound(body, "PhonePanel", r.x, top, r.width, h, OverBg, 12f);
            p.GetComponent<Image>().raycastTarget = true;
        }

        /// <summary>While it rings: how high the panel stands, as a part of the window's height; else 0. A page under it can keep its lines clear of that edge.</summary>
        public static float BellTop { get; private set; }

        static Sprite overShade;
        /// <summary>The panel's own shadow on the page: a line of words the panel's edge would cut sinks into the dark instead.</summary>
        void OverShade(Rect r, float h)
        {
            const int N = 48; const float Wide = 38f;
            if (overShade == null)
            {
                var t = new Texture2D(2 * N, 2 * N, TextureFormat.RGBA32, false) { name = "PanelShade", wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave };
                for (int y = 0; y < 2 * N; y++)
                    for (int x = 0; x < 2 * N; x++)
                    {
                        float dx = Mathf.Max(0f, Mathf.Abs(x + 0.5f - N) - 0.5f), dy = Mathf.Max(0f, Mathf.Abs(y + 0.5f - N) - 0.5f);
                        float d = Mathf.Clamp01(Mathf.Sqrt(dx * dx + dy * dy) / (N - 1f));
                        t.SetPixel(x, y, new Color(1f, 1f, 1f, 0.97f * Mathf.Pow(1f - d * d, 1.25f)));
                    }
                t.Apply();
                overShade = Sprite.Create(t, new Rect(0f, 0f, 2 * N, 2 * N), new Vector2(0.5f, 0.5f), 100f * N / (Wide + 8f), 0, SpriteMeshType.FullRect, Vector4.one * (N - 1f));
                overShade.hideFlags = HideFlags.HideAndDontSave;
            }
            // (it starts eight units inside the panel, under its round corners)
            var s = EvRound(body, "PhonePanelShade", r.x - Wide, r.y + h + Wide, r.width + 2f * Wide, h + 2f * Wide, new Color(0.02f, 0.02f, 0.025f, 1f), 14f).GetComponent<Image>();
            s.sprite = overShade; s.type = Image.Type.Sliced; s.pixelsPerUnitMultiplier = 1f; s.raycastTarget = false;
        }

        /// <summary>It rings.</summary>
        void OverBell(PhoneCall c)
        {
            PhoneOver.Frame(out var r, out _);
            bool low = CdTight;
            float w = Mathf.Min(r.width, 760f), P = 18f, bh = low ? 48f : 50f, h = P + 36f + 28f + 12f + bh + P;
            var at = new Rect(r.xMax - w, r.y, w, h);
            OverShade(at, h);
            OverPanel(at, h);
            BellTop = 1f + (at.y + h + 2f) / MenuKit.DesignHeight;
            float x = at.x + P, iw = w - 2f * P, y = at.y + h - P;
            EvLine(PhoneTexts.Get(null, "ring.title", 0), 28, x, y, iw, 36f, MenuKit.Accent);
            y -= 36f;
            EvLine(c.Place != null ? c.Place.name : "", 22, x, y, iw, 28f, Color.white, TextAnchor.MiddleLeft, true);
            y -= 40f;
            float bw = (iw - 12f) * 0.5f;
            CdAction("Btn_popup_yes", PhoneTexts.Get(null, "ring.yes", 0), null, x, y, bw, bh, GoBg, PhoneLine.Answer, null, 22);
            CdAction("Btn_popup_no", PhoneTexts.Get(null, c.matter == PhoneTalk.AboutOrder ? "ring.no.order" : "ring.no.cell", 0), null, x + bw + 12f, y, bw, bh, CdPressBg, PhoneLine.HangUp, null, 22);
            phoneActs.Add(PhoneLine.Answer);
            phoneZero = PhoneLine.HangUp;
        }

        /// <summary>The number is dialed, it rings at the other end: one strip, and any press is "no waiting".</summary>
        void OverCalling(PhoneCall c)
        {
            PhoneOver.Frame(out var r, out _);
            bool low = CdTight;
            float w = Mathf.Min(r.width, 760f), h = low ? 84f : 92f, P = 18f, bh = low ? 48f : 46f;
            var at = new Rect(r.xMax - w, r.y, w, h);
            OverPanel(at, h);
            var p = c.Place;
            float top = at.y + h, bw = 190f, tw = w - 2f * P - bw - 12f;
            // (the whole strip is the button: a pad's A, ENTER and a finger all say "no waiting")
            var b = CdButton("Btn_over_wait", at.x + 6f, top - 6f, w - bw - P - 12f, h - 12f, OverBg, OverSkip, 9f);
            float l = -(w - bw - P - 12f) * 0.5f + P - 6f, line = (h - 12f) * 0.5f;
            EvLine(p != null ? p.name : "", 26, l, -2f, tw, line, MenuKit.Accent, TextAnchor.MiddleLeft, true, b.transform);
            EvLine((overStep == PhoneStep.Tone ? "IT'S RINGING" : c.theyRang ? "" : "DIALING") + (p != null && !c.theyRang ? "  ·  " + p.phone : ""), 20, l, -line + 2f, tw, line, MenuKit.Dim, TextAnchor.MiddleLeft, false, b.transform);
            TalkFoot("Btn_HANG_UP", "0", "HANG UP", at.x + w - P - bw, top - (h - bh) * 0.5f, bw, bh, OverHang);
            phoneZero = OverHang;
        }

        /// <summary>Whom to call: the numbers beside the handset, the answering machine on top.</summary>
        void OverContacts()
        {
            PhoneOver.Frame(out var r, out _);
            bool low = CdTight;
            float P = low ? 10f : 16f, h = r.height - (low ? 0f : 38f), top = r.y + h, headH = 44f, bw = 210f;   // (its top edge stays under the corner button)
            OverPanel(r, h);
            float x = r.x + P, w = r.width - 2f * P;
            ContactsIn(top - P - headH - 8f, x, w, r.y + P);
            EvLine("WHO DO YOU WANT TO CALL?", low ? 24 : 28, x + 4f, top - P, w - bw - 16f, headH, MenuKit.Accent);
            TalkFoot("Btn_HANG_UP", "0", "PUT IT AWAY", x + w - bw, top - P, bw, headH, PhoneLine.HangUp);
            phoneZero = PhoneLine.HangUp;
        }

        /// <summary>How many lines an answer needs in this width: one, two, or 3 = it does not fit.</summary>
        static int OverRowLines(TalkRow r, float w)
        {
            float tw = w - 56f;
            if (!string.IsNullOrEmpty(r.tag)) tw -= EvTextW("[" + r.tag + "]", 20, true) * EvSq + 10f;
            float words = EvTextW(r.text, 22, true) * EvSq;
            if (!string.IsNullOrEmpty(r.under))
            {
                float uw = EvTextW(r.under, 20, true) * EvSq + 8f;
                return words + uw + 14f <= tw ? 1 : words <= tw && uw <= tw ? 2 : 3;
            }
            if (words <= tw) return 1;
            float best = float.MaxValue;
            for (int i = 1; i < r.text.Length - 1; i++)
                if (r.text[i] == ' ')
                    best = Mathf.Min(best, Mathf.Max(EvTextW(r.text.Substring(0, i), 20, true), EvTextW(r.text.Substring(i + 1), 20, true)) * EvSq);
            return best <= tw ? 2 : 3;
        }

        /// <summary>
        /// THE TALK, beside the handset: who, what they say, the narrator, the work order where there is one, the answers. The panel is
        /// as high as its words need, from the window's foot up, so that as much as possible of the page stays in sight.
        /// </summary>
        void OverTalk(Place p, string said, string note, List<TalkRow> rows, OwnedCar car, ShopCase sheet, bool tape)
        {
            PhoneOver.Frame(out var r, out _);
            bool low = CdTight;
            float P = low ? 12f : 18f, inner = r.width - 2f * P, G = 16f, rowGap = low ? 6f : 7f;
            float nameH = 44f, subH = 24f, headH = nameH + subH + 4f, hangW = low ? 180f : 176f;
            if (talkProof != null) { said = talkProof; note = talkProofNote; }
            string quoted = talkProof == null && talk != null && talk.Told ? said : "\"" + said + "\"";
            bool hasNote = !string.IsNullOrEmpty(note);

            // ---- beside the words: the work order, or the numbers one calls about ----
            bool order = sheet != null && (sheet.jobs.Count > 0 || sheet.bill.Count > 0);
            var facts = new List<string[]>();
            bool counts = !order && inner >= 780f && PhoneTalk.Facts(S, p, talk, out _, facts) && facts.Count > 0;
            float sideW = order ? Mathf.Clamp(Mathf.Round(inner * 0.36f), 262f, 370f) : counts ? Mathf.Clamp(Mathf.Round(inner * 0.32f), 270f, 330f) : 0f;
            bool bill = order && sheet.state >= ShopTalk.Working && sheet.bill.Count > 0;
            float sideH = order ? 48f + 26f * (bill ? sheet.bill.Count : sheet.jobs.Count) + (bill || sheet.priced ? 34f : 0f) + 4f : counts ? 46f + 27f * facts.Count : 0f;
            float textW = inner - (sideW > 0f ? sideW + G : 0f);

            // ---- the answers in one column or two, whichever holds them all whole ----
            int cols = 1, worst = 1;
            float cw = inner;
            void Columns(int n)
            {
                cols = n; cw = (inner - (n - 1) * 10f) / n; worst = 1;
                foreach (var a in rows) worst = Mathf.Max(worst, OverRowLines(a, cw));
            }
            Columns(1);
            if (rows.Count > 2 && inner >= 600f) { Columns(2); if (worst > 2) Columns(1); }

            // ---- the words: as large as the height allows ----
            float most = MenuKit.DesignHeight - (low ? 20f : 56f), saidH = 0f, noteH = 0f, answers = 0f, rowH = 0f;
            int size = 20;
            string saidLines = quoted, noteLines = note;
            for (int pass = 0, done = 0; pass < 2 && done == 0; pass++)
            {
                if (pass == 1) { if (cols == 2 || rows.Count < 2) break; Columns(2); }
                rowH = worst > 1 ? 54f : low ? 48f : 46f;
                int lines = Mathf.CeilToInt(rows.Count / (float)cols);
                answers = lines * (rowH + rowGap) - rowGap;
                if (hasNote) noteLines = TalkLines(note, 20, textW, out noteH);
                for (size = low ? 24 : 26; size >= 20; size -= 2)
                {
                    saidLines = TalkLines(quoted, size, textW, out saidH);
                    if (P + headH + saidH + (hasNote ? noteH + 6f : 0f) + 12f + answers + P <= most) { done = 1; break; }
                }
                if (size < 20) size = 20;
            }
            float wordsH = saidH + (hasNote ? noteH + 6f : 0f), room = most - 2f * P - headH - 12f - answers;
            float upper = Mathf.Max(wordsH, Mathf.Min(sideH, room)), h = 2f * P + headH + upper + 12f + answers;
            OverPanel(r, h);

            // ---- who ----
            float x = r.x + P, top = r.y + h - P, y = top;
            string caller = talkProof == null && talk != null ? talk.who : null;   // (a customer on Tony's line)
            string who = caller ?? (p != null ? p.name : ShopTalk.MachineName);
            if (p != null && tape) who += " (THEIR MACHINE)";
            string pill = null; Color pillBg = StNoneBg;
            if (p != null && Relations.On && Relations.HasStanding(p))
            {
                int lv = Relations.Level(S, p.id);
                pill = ShopTalk.Regular(S, p) ? "REGULAR" : Relations.LevelNames[lv];
                if (pill == "REGULAR" && lv != 2) pill = Relations.LevelNames[lv] + ", REGULAR";
                pillBg = lv >= 3 ? StGoodBg : lv <= 1 ? StBadBg : pill == "REGULAR" ? StGoodBg : StNoneBg;
            }
            // life152: the car they talk about, to see: he has two Chevrolets, and one of them got the other's parts
            const float PhotoW = 109f;
            bool photo = car != null && caller == null && talkProof == null && inner - hangW - 14f - PhotoW - 12f >= 230f;
            if (photo) CarPhotoBox(body, car, x + inner - hangW - 14f - PhotoW, top, PhotoW, headH - 4f);
            float nameW = inner - hangW - 14f - (photo ? PhotoW + 12f : 0f), pw = pill != null ? CdPillW(pill) : 0f, wants = EvTextW(who, low ? 24 : 28, true) * EvSq;
            bool pillUp = pill != null && wants + pw + 14f <= nameW;
            EvLine(who, low ? 24 : 28, x, y, pillUp ? nameW - pw - 14f : nameW, nameH, MenuKit.Accent);
            if (pillUp) CdPill(null, pill, x + Mathf.Min(wants, nameW - pw - 14f) + 14f + pw, y - (nameH - 28f) * 0.5f, pillBg);
            y -= nameH;
            string sub = caller != null ? "ON TONY'S LINE" : p != null ? PlaceKindLine(p) + (pill != null && !pillUp ? "  ·  " + pill : "") + (car != null ? "  ·  " + PhoneTalk.CarTold(S.cars, car).ToUpperInvariant() : "")
                       : machineList.Count > 0 ? "MESSAGE " + (machineAt + 1) + " OF " + machineList.Count : "";
            EvLine(sub, 20, x, y, photo ? nameW : inner, subH, MenuKit.Dim, TextAnchor.MiddleLeft, false);
            y = top - headH;

            // ---- what they say ----
            float wy = y;
            wy -= TalkPara("TalkSaid", saidLines, x, wy, textW, Color.white, size) + 6f;
            if (hasNote) TalkPara("TalkNote", noteLines, x, wy, textW, EvSilver, 20);
            if (order) TalkOrder(sheet, car, x + inner - sideW, y, sideW, upper);
            else if (counts) TalkStanding(p, x + inner - sideW, y, sideW, upper);

            // ---- the answers ----
            float ay = y - upper - 12f;
            for (int i = 0; i < rows.Count; i++)
            {
                var a = rows[i];
                TalkAnswerRow(a, i + 1, x + (i % cols) * (cw + 10f), ay - (i / cols) * (rowH + rowGap), cw, rowH);
                phoneActs.Add(a.act);
            }
            TalkFoot("Btn_HANG_UP", "0", p != null ? "HANG UP" : "PUT IT DOWN", x + inner - hangW, top, hangW, nameH, OverHang);
            phoneZero = OverHang;
        }
    }
}
