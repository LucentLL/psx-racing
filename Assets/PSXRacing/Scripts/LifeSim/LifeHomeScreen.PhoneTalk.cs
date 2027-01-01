using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

namespace PSXRacing.LifeSim
{
    /// <summary>
    /// THE PHONE AS CONVERSATIONS (owner, 2026-12-24: "Using the phone is very unintuitive and clunky. Most of the dialogue options
    /// are not useful"). LAB "phonetalk"; OLD is BuildPhone's page as it was.
    ///
    ///   1. WHO: every number as a card that says why one would call ("ESTIMATE READY", "HOLDING A PART FOR YOU", "CLOSED"),
    ///      what is waiting for an answer first, and the answering machine.
    ///   2. THE CALL, on one screen: who it is and how they stand to you, what they say, a narrator's line where it says
    ///      something, up to six numbered answers, HANG UP. Beside it the car on their floor and the work order.
    ///
    /// What is said and what it does: PhoneTalk (nodes), ShopTalk (the shops), Resources/PhoneTexts.txt (the words).
    /// </summary>
    public partial class LifeHomeScreen
    {
        /// <summary>phonePlace while the answering machine plays.</summary>
        const string MachineId = "#machine";

        Talk talk;
        readonly List<PhoneMessage> machineList = new List<PhoneMessage>();
        int machineAt;
        /// <summary>The car the picture beside the call shows.</summary>
        OwnedCar talkCar;
        /// <summary>The car the truck has just taken to a shop: the tow call offers to put the player through.</summary>
        string towDoneCar = "";

        /// <summary>One answer on the page.</summary>
        struct TalkRow
        {
            public string tag, text, under, name;
            public UnityEngine.Events.UnityAction act;
        }

        static bool PhoneTalkOn => ShopTalk.On && HomeMenu.On;

        /// <summary>The call is over, or another one begins: nothing of the last one stays.</summary>
        void TalkDrop() { talk = null; machineList.Clear(); machineAt = 0; }

        void BuildPhoneTalk()
        {
            if (phonePlace == MachineId) { MachinePage(); return; }
            // he put the phone down, slept, and came back to this page: that call is over
            if (talk != null && (talk.s != S || !talk.Live)) { TalkDrop(); phonePlace = ""; }
            var p = Places.ById(phonePlace);
            if (p != null && p.kind == PlaceKind.Seller && (talk == null || talk.ad == null)) p = null;   // (his number is in the ad, not in the book)
            // Asked on every page: it also puts today's name on the number of whoever stands next on the list. Somebody whose
            // number goes with the deal, like the buyer of a car just sold, still says his last words.
            bool known = p != null && Places.IsKnown(S, p);
            if (p == null || !known && (talk == null || talk.place != p) || !p.HasPhone && talk == null) { phonePlace = ""; phoneFrom = ""; TalkDrop(); ContactsPage(); return; }
            var rows = new List<TalkRow>();
            if (PhoneTalk.Has(p) || talk != null && talk.call != null && talk.place == p)
            {
                if (talk == null || talk.place != p || talk.s != S) { talk = PhoneTalk.Call(S, p); LifeSimManager.Save(); }
                foreach (var a in talk.Answers())
                {
                    var answer = a;
                    string under = a.under != null ? a.under(talk) : null;
                    rows.Add(new TalkRow { tag = a.tag, text = PhoneTalk.Words(talk, a), under = under, name = "talk_" + (rows.Count + 1), act = () => TalkChoose(answer) });
                }
                var node = PhoneTalk.Node(talk.node);
                TalkPage(p, talk.Said, talk.Note, rows, talk.car ?? (talk.visit != null ? talk.visit.car : null), node.sheet ? talk.Case : null, talk.machine);
                return;
            }
            talk = null;
            // Everybody else, in the same form: they open with what one would ask anyway, and the answers are things to do.
            string note = null;
            var opts = OtherOptions(p, out string said);
            if (!string.IsNullOrEmpty(phoneSaid)) { said = phoneSaid; if (said.StartsWith("\"", System.StringComparison.Ordinal)) note = null; }
            int endQuote = said.Length > 1 && said[0] == '"' ? said.IndexOf('"', 1) : -1;
            if (endQuote > 0 && endQuote < said.Length - 1) note = said.Substring(endQuote + 1).Trim();   // (the insurer's cover, said by nobody)
            said = PhoneTalk.Speak(S, endQuote > 0 ? said.Substring(1, endQuote - 1) : said.Trim('"'));
            bool paged = opts.Count > PhoneTalk.MaxAnswers;
            int per = paged ? PhoneTalk.MaxAnswers - 1 : PhoneTalk.MaxAnswers, pages = Mathf.Max(1, Mathf.CeilToInt(opts.Count / (float)per));
            phoneOptPage = ((phoneOptPage % pages) + pages) % pages;
            for (int i = phoneOptPage * per; i < opts.Count && rows.Count < per; i++)
                rows.Add(OtherRow(opts[i], i));
            if (paged)
                rows.Add(new TalkRow { text = "MORE", under = (phoneOptPage + 1) + " OF " + pages, act = () => { phoneOptPage++; Rebuild(); }, name = "phoneopt_more" });
            bool tow = p.kind == PlaceKind.Tow || p.kind == PlaceKind.Insurer;
            TalkPage(p, said, note, rows, tow && towStep > 0 ? S.FindCar(towCarId) : null, null, false);
        }

        /// <summary>A car that is away: UNAVAILABLE while they work on it; what it waits for once it waits for you.</summary>
        string AwayWords(OwnedCar car) => (ShopTalk.On && CarWhere.WaitingAt(S, car) ? "  ·  " : "  ·  UNAVAILABLE  ·  ") + CarWhere.ReadyLabel(S, car);

        /// <summary>An answer of the older pages as a row of this one: the price at the right, the place named once.</summary>
        static TalkRow OtherRow(PhoneOption o, int i)
        {
            string text = o.label, under = o.sub;
            int cut = text.IndexOf("  -  ", System.StringComparison.Ordinal);
            if (cut > 0 && string.IsNullOrEmpty(under)) { under = text.Substring(cut + 5); text = text.Substring(0, cut); }
            if (!string.IsNullOrEmpty(under))
            {
                int two = under.IndexOf("  -  ", System.StringComparison.Ordinal);
                if (two > 0 && under.Substring(two + 5).StartsWith("AT " + under.Substring(0, two), System.StringComparison.Ordinal)) under = under.Substring(two + 5);
                under = under.Replace("  -  ", "  ·  ").Replace(" - ", "  ·  ");
            }
            return new TalkRow { text = text, under = under, act = o.act, name = "phoneopt_" + (i + 1) };
        }

        /// <summary>The two numbers without nodes, the truck and the cab: a list of cars, a list of places, and it is sent.</summary>
        List<PhoneOption> OtherOptions(Place p, out string said) { said = PhoneGreeting(p); return PhoneOptions(p); }

        /// <summary>The truck's own number, with the car and the place already said: one press sends it.</summary>
        void TalkTruck(OwnedCar car, string dest)
        {
            if (OverUp) OverDial("tow", PhoneLine.AboutCar, car.id);
            towCarId = car.id;
            towDest = dest;
            towStep = 2;
            phonePlace = "tow";
            phoneFrom = "";
            phoneSaid = "";
            phoneOptPage = 0;
            TalkDrop();
            Rebuild();
        }

        void DialOther(string id)
        {
            if (OverUp) { towStep = 0; towDest = null; towDoneCar = ""; OverDial(id); return; }
            TalkDrop();
            phonePlace = id; phoneFrom = ""; towStep = 0; towDoneCar = ""; phoneSaid = ""; phoneOptPage = 0;
            Rebuild();
        }

        /// <summary>The player says it: its effect, then the page again, or the call it leads to.</summary>
        void TalkChoose(TalkAnswer a)
        {
            var t = talk;
            if (t == null) return;
            bool on = t.Choose(a);
            LifeSimManager.Save();
            string door = t.door;
            t.door = null;
            if (phonePlace != t.place.id) { phonePlace = t.place.id; phoneFrom = ""; }   // the paper gave him the seller's number; the insurer put him through
            if (door == "maps") { PrintEventMaps(t.ev); LifeSimManager.Save(); }   // signed up: the roads' maps come off the printer
            if (ground != null && door == "seller" && !OverOut) { buyTarget = t.ad; tab = "buy"; Rebuild(); return; }   // (from the street: the ad's own page has the way there)
            if ((door == "market" || door == "dyno" || door == "club" || door == "seller" || door == "cab" || door == "parts" || door == "color") && OverOutSays()) { Rebuild(); return; }
            if (door == "market") { buyTarget = null; PhoneDoor("market"); return; }
            if (door == "parts") { PartsCallOpen(t.place, t.car); return; }   // life151: the parts shop's pages, they stay on the line
            if (door == "color") { ColorCallOpen(t.place, t.car); return; }   // life152: the paint page's colors, they stay on the line
            if (door == "club") { clubView = t.place.club.id; confirmLeaveClub = false; PhoneDoor("club"); return; }
            if (door == "dyno") { TalkDrop(); phonePlace = ""; if (OverUp) PhoneLine.HangUp(); DynoGo(); return; }
            if (door == "seller") { var ad = t.ad; TalkDrop(); phonePlace = ""; DriveToSeller(ad); if (OverUp && tab == lineTab) PhoneLine.HangUp(); return; }
            if (door == "cab") { TalkCab(t.place, t.place.kind == PlaceKind.Junkyard ? "junkyard" : CarWhere.PageOf(t.place)); return; }
            if (door != null && door.StartsWith("tow", System.StringComparison.Ordinal))
            {
                TalkTruck(t.car, door == "tow:home" ? "" : door.Length > 4 ? door.Substring(4) : t.place.id);   // (life148: "tow:paint", on to another shop)
                return;
            }
            if (!on) { PhoneHangUp(); return; }
            Rebuild();
        }

        /// <summary>The cab to the place this call is with, as the cab company's own number does it.</summary>
        void TalkCab(Place place, string page)
        {
            if (HomeCalls.TaxiRefusal(S) == null && AskTime("THE CAB THERE AND BACK", "GO ANYWAY", () => TalkCab(place, page))) return;
            string err = HomeCalls.TaxiToPlace(S, place, page);
            if (err != null) { Rebuild(); Toast(err.ToUpperInvariant()); return; }
            LifeSimManager.Save();
            HomeCalls.TaxiPlaceId = place.id;
            var there = CarWhere.FirstAt(S, place);
            garageCarId = there != null ? there.id : S.activeCar;
            paintPick = -1;
            TalkDrop();
            phonePlace = "";
            phoneFrom = "";
            phoneDoor = page;
            tab = page;
            Rebuild();
            Toast("THE CAB SETS YOU DOWN AT " + place.name + " - " + MenuKit.Money(HomeCalls.TaxiReturnFare) + " THERE AND BACK");
        }

        /// <summary>From the tow truck's line to the shop he has just taken the car to.</summary>
        void TalkThrough(Place shop, OwnedCar car)
        {
            towDoneCar = "";
            if (OverUp) { towStep = 0; towDest = null; OverDial(shop.id, PhoneLine.AboutCar, car.id); return; }
            phonePlace = shop.id;
            phoneFrom = "";
            phoneSaid = "";
            phoneOptPage = 0;
            talk = PhoneTalk.Call(S, shop, car);
            LifeSimManager.Save();
            Rebuild();
        }

        // =================== the ringing phone ===================

        /// <summary>A shop is calling and somebody is home: the phone rings over the page, once. False: nothing rings.</summary>
        bool RingGate()
        {
            var m = ShopTalk.Ringing;
            if (OverOn || GapAtTrack) return false;   // (OverRing, from Update: the page is not taken away for it; and at a track nobody is home)
            if (!PhoneTalkOn || m == null || m.heard || popup != null || tab == "popup" || tab == "fate" || Town.TownReturn.Pending || CarWhere.HerePlace(S) != null) return false;
            ShopTalk.Ringing = null;
            popup = new HomePopup
            {
                title = PhoneTexts.Get(null, "ring.title", 0), text = PhoneTexts.Get(null, "ring.text", 0),
                yes = PhoneTexts.Get(null, "ring.yes", 0), no = PhoneTexts.Get(null, "ring.no", 0), onYes = () => TalkPickUp(m),
            };
            popupReturn = tab;
            tab = "popup";
            return true;
        }

        void TalkPickUp(PhoneMessage m)
        {
            TalkDrop();
            talk = PhoneTalk.PickUp(S, m);
            m.heard = true;
            LifeSimManager.Save();
            if (talk == null) { Rebuild(); return; }
            phonePlace = talk.place.id;
            phoneFrom = "";
            phoneSaid = "";
            phoneOptPage = 0;
            towStep = 0;
            tab = "phone";
            Rebuild();
        }

        /// <summary>The house menu's PHONE says how many messages wait.</summary>
        void PhoneStripMark()
        {
            PhoneStripCount();
            int i = tabIds == null ? -1 : System.Array.IndexOf(tabIds, "phone");
            if (i < 0 || i >= tabButtons.Count || tabButtons[i] == null) return;
            var t = tabButtons[i].GetComponentInChildren<Text>(true);
            int n = PhoneTalkOn ? ShopTalk.Unheard(S) : 0;
            string want = n > 0 ? "PHONE (" + n + ")" : "PHONE";
            if (t != null && t.text != want) t.text = want;
        }

        // =================== the answering machine ===================

        void MachinePage()
        {
            if (machineList.Count == 0)
            {
                machineList.AddRange(ShopTalk.UnheardOf(S));
                machineAt = 0;
            }
            // what a message was about may have been settled since it was left
            machineList.RemoveAll(m => S.FindCar(m.carId) == null || ShopTalk.CaseOf(S, S.FindCar(m.carId)) == null);
            var rows = new List<TalkRow>();
            if (machineList.Count == 0)
            {
                rows.Add(new TalkRow { text = PhoneTexts.Get(null, "ask.done", 0), act = PhoneHangUp, name = "talk_1" });
                TalkPage(null, PhoneTexts.Get(null, OverOn ? "machine.none.cell" : "machine.none", 0), null, rows, null, null, true);
                return;
            }
            machineAt = Mathf.Clamp(machineAt, 0, machineList.Count - 1);
            var msg = machineList[machineAt];
            var place = Places.ById(msg.place);
            var car = S.FindCar(msg.carId);
            if (!msg.heard) { msg.heard = true; LifeSimManager.Save(); }
            rows.Add(new TalkRow
            {
                text = PhoneTexts.Get(null, "ask.callback", 0), name = "talk_1",
                under = place.name + "  ·  " + (ShopTalk.AnswersNow(S, place) ? place.phone : "CLOSED NOW, THEIR MACHINE TAKES IT"),
                act = () => { TalkDrop(); TalkThrough(place, car); },
            });
            if (machineAt < machineList.Count - 1)
                rows.Add(new TalkRow { text = PhoneTexts.Get(null, "ask.next", 0), under = (machineList.Count - 1 - machineAt) + " MORE", act = () => { machineAt++; Rebuild(); }, name = "talk_2" });
            rows.Add(new TalkRow { text = PhoneTexts.Get(null, "ask.done", 0), act = PhoneHangUp, name = "talk_" + (rows.Count + 1) });
            var c = ShopTalk.CaseOf(S, car);
            TalkPage(null, PhoneTalk.MessageText(S, msg), "Left " + PhoneTalk.WhenSay(S, msg.ord) + (msg.ord < Duty.NowOrd(S) - LifeRules.SlotCount ? " or before" : "") + ".",
                rows, car, c != null && c.state >= ShopTalk.Estimate ? c : null, true);
        }

        // =================== the call, on one screen ===================

        static Color TagColor(string tag)
        {
            switch (tag)
            {
                case PhoneTalk.Pizza: return new Color(0.95f, 0.45f, 0.30f, 1f);
                case PhoneTalk.Regular: return new Color(0.45f, 0.85f, 0.55f, 1f);
                case PhoneTalk.Street: return new Color(0.86f, 0.50f, 0.95f, 1f);
                case PhoneTalk.Track: return new Color(0.45f, 0.72f, 1f, 1f);
                case PhoneTalk.Mechanic: return new Color(0.80f, 0.84f, 0.90f, 1f);
                default: return new Color(0.60f, 0.90f, 0.40f, 1f);   // CASH
            }
        }

        static string PlaceIcon(PlaceKind k)
        {
            switch (k)
            {
                case PlaceKind.Mechanic: return "wrench";
                case PlaceKind.Dealer: return "car";
                case PlaceKind.Paint: return "star";
                case PlaceKind.Junkyard: return "wheel";
                case PlaceKind.Tow: return "road";
                case PlaceKind.Taxi: return "pin";
                case PlaceKind.Insurer: return "shield";
                case PlaceKind.Club: return "people";
                case PlaceKind.Event: return "flag";
                case PlaceKind.Boss: return "pizza";
                case PlaceKind.Rival: return "flag";
                case PlaceKind.Seller: return "car";
                case PlaceKind.Buyer: return "cash";
                default: return "rules";
            }
        }

        /// <summary>
        /// ONE SCREEN. Wide: the picture and the work order on the left, the talk on the right with the answers under it. On a
        /// phone the page is short: picture, talk and order stand side by side and the answers lie under them in two columns.
        /// </summary>
        void TalkPage(Place p, string said, string note, List<TalkRow> rows, OwnedCar car, ShopCase sheet, bool tape)
        {
            if (overDrawing) { OverTalk(p, said, note, rows, car, sheet, tape); return; }   // over the page he is on
            const float G = 14f;
            bool low = CdTight;
            float top = CdTop, H = top - CdFloor;
            bool order = sheet != null && (sheet.jobs.Count > 0 || sheet.bill.Count > 0);
            int cols = low ? 2 : 1, lines = Mathf.CeilToInt(rows.Count / (float)cols);
            float rowGap = low ? 6f : 7f, footH = low ? 40f : 44f;

            if (talkProof != null) { said = talkProof; note = talkProofNote; }
            string quoted = talkProof == null && talk != null && talk.Told ? said : "\"" + said + "\"";
            bool hasNote = !string.IsNullOrEmpty(note);

            // ---- where everything stands ----
            // The words come first: what they say and the narrator's line are broken into lines and measured before anything is
            // drawn, and the page takes the first arrangement that holds them: HANG UP under the talk; under the picture; and
            // on a phone's short page a narrower picture too. Nothing is ever laid over them.
            float leftW = 0f, talkX = 0f, talkW = 0f, picX = ColL, picY = top, picH = 0f, ordX = 0f, ordY = 0f, ordW = 0f, ordH = 0f, ansX = 0f, ansW = 0f, ansTop = 0f, ansBottom = 0f;
            float nameH = low ? 32f : 38f, headH = nameH + 24f + (low ? 6f : 12f);
            bool footLeft = false;
            int size = 20;
            string saidLines = quoted, noteLines = note;
            for (int pass = 0, done = 0; pass < 6 && done == 0; pass++)
            {
                int least = pass < 3 ? 22 : 20, way = pass % 3;
                footLeft = way > 0;
                float underPic = footLeft ? footH + 8f : 0f, room;
                if (!low)
                {
                    leftW = Mathf.Round((ColW - G) * (way == 2 ? 0.34f : 0.39f));
                    talkX = ColL + leftW + G; talkW = ColW - G - leftW;
                    picH = Mathf.Round((H - underPic) * (order ? 0.44f : 0.62f));
                    ordX = ColL; ordW = leftW; ordY = top - picH - 10f; ordH = H - picH - 10f - underPic;
                    ansX = talkX; ansW = talkW; ansBottom = CdFloor + (footLeft ? 0f : footH + 8f);   // (their top: under the talk, set when that is drawn)
                    room = top - headH - 12f - (ansBottom + lines * (43f + rowGap) - rowGap);
                }
                else
                {
                    float rowH = lines >= 3 ? 52f : 58f, ans = lines * (rowH + rowGap) - rowGap;
                    float upper = H - ans - 10f;
                    leftW = Mathf.Round(ColW * ((order ? 0.27f : 0.32f) - (way == 2 ? 0.07f : 0f)));
                    picH = upper - underPic;
                    ordW = Mathf.Round(ColW * 0.33f); ordX = ColR - ordW; ordY = top; ordH = upper;
                    talkX = ColL + leftW + G; talkW = (order ? ordX : ColR) - G - talkX + (order ? 0f : G);
                    ansX = ColL; ansW = ColW; ansTop = top - upper - 10f; ansBottom = CdFloor;
                    room = upper - headH - (footLeft ? 0f : footH + 8f);
                }
                if (hasNote) { noteLines = TalkLines(note, 20, talkW, out float nh); room -= nh + 8f; }
                for (size = low ? 24 : 28; size >= least; size -= 2)
                {
                    saidLines = TalkLines(quoted, size, talkW, out float sh);
                    if (sh <= room) { done = 1; break; }
                }
                if (size < 20) size = 20;
            }

            // ---- the picture: the car where it is, or who this is ----
            talkCar = car;
            var spec = car != null ? CarCatalog.Get(car) : null;
            bool pictured = spec != null && CarViewPanel(spec, picX + leftW * 0.5f, picY, leftW, picH, null, car) != null;
            if (!pictured)
            {
                CdPanel("TalkCalm", picX, picY, leftW, picH);
                float d = Mathf.Min(picH * 0.46f, leftW * 0.34f, 150f);
                CdIcon(null, p != null ? PlaceIcon(p.kind) : "tape", picX + (leftW - d) * 0.5f, picY - (picH - d) * 0.42f, d, CdPressBg, MenuKit.Accent);
            }
            if (order) TalkOrder(sheet, car, ordX, ordY, ordW, ordH);
            else if (!low) TalkStanding(p, ColL, top - picH - 10f, leftW, H - picH - 10f - (footLeft ? footH + 8f : 0f));

            // ---- who, and how they stand to you ----
            float y = top;
            string who = p != null ? p.name : "ANSWERING MACHINE";
            if (p != null && tape) who += " (THEIR MACHINE)";
            string pill = null; Color pillBg = StNoneBg;
            if (p != null && Relations.On && Relations.HasStanding(p))
            {
                int lv = Relations.Level(S, p.id);
                pill = ShopTalk.Regular(S, p) ? "REGULAR" : Relations.LevelNames[lv];
                if (pill == "REGULAR" && lv != 2) pill = Relations.LevelNames[lv] + ", REGULAR";
                pillBg = lv >= 3 ? StGoodBg : lv <= 1 ? StBadBg : pill == "REGULAR" ? StGoodBg : StNoneBg;
            }
            float pw = pill != null ? CdPillW(pill) : 0f;
            if (low) pw = 0f;
            EvLine(who, low ? 24 : 30, talkX, y, talkW - pw - (pw > 0f ? 10f : 0f), nameH, MenuKit.Accent);
            if (pw > 0f) CdPill(null, pill, talkX + talkW, y - (nameH - 28f) * 0.5f, pillBg);
            y -= nameH;
            string sub = p != null ? PlaceKindLine(p) + (low && pill != null ? "  ·  " + pill : "") : machineList.Count > 0 ? "MESSAGE " + (machineAt + 1) + " OF " + machineList.Count : "";
            EvLine(sub, 20, talkX, y, talkW, 24f, MenuKit.Dim, TextAnchor.MiddleLeft, false);
            y -= 24f + (low ? 6f : 12f);

            // ---- what they say, and the narrator ----
            y -= TalkPara("TalkSaid", saidLines, talkX, y, talkW, Color.white, size) + 6f;
            if (hasNote) y -= TalkPara("TalkNote", noteLines, talkX, y, talkW, EvSilver, 20) + 6f;

            // ---- the answers ----
            if (!low) ansTop = y - 6f;
            float cw = (ansW - (cols - 1) * 10f) / cols;
            float ah = Mathf.Clamp((ansTop - ansBottom + rowGap) / Mathf.Max(1, lines) - rowGap, 40f, low ? 58f : 62f);
            for (int i = 0; i < rows.Count; i++)
            {
                var r = rows[i];
                float x = ansX + (i % cols) * (cw + 10f), ry = ansTop - (i / cols) * (ah + rowGap);
                TalkAnswerRow(r, i + 1, x, ry, cw, ah);
                phoneActs.Add(r.act);
            }

            // ---- the foot: HANG UP, and the way back to the page the call came from ----
            bool fromPage = phoneFrom == "computer";
            phoneZero = PhoneHangUp;
            float footW = footLeft ? leftW : talkW, fy = low ? ansTop + 10f + footH : CdFloor + footH, fx = footLeft ? ColL : talkX;
            float fw = fromPage ? (footW - 10f) * 0.5f : footLeft ? footW : Mathf.Min(footW, low ? 260f : 300f);
            TalkFoot("Btn_HANG_UP", "0", p != null ? "HANG UP" : "PUT IT DOWN", fx, fy, fw, footH, PhoneHangUp);
            if (fromPage)
            {
                TalkFoot("Btn_BACK_TO_THE_WEB_PAGE", "9", "BACK TO THE PAGE", fx + fw + 10f, fy, fw, footH, PhoneBackToPage);
                while (phoneActs.Count < 8) phoneActs.Add(null);
                phoneActs.Add(PhoneBackToPage);
            }
        }

        void TalkFoot(string name, string key, string words, float x, float y, float w, float h, UnityEngine.Events.UnityAction act)
        {
            var b = CdButton(name, x, y, w, h, new Color(0.13f, 0.13f, 0.14f, 1f), act, 9f);
            float l = -w * 0.5f;
            EvLine(key, 22, l + 14f, 0f, 24f, h, MenuKit.Accent, TextAnchor.MiddleLeft, true, b.transform);
            EvLine(words, 20, l + 44f, 0f, w - 54f, h, new Color(0.86f, 0.86f, 0.88f, 1f), TextAnchor.MiddleLeft, true, b.transform);
        }

        /// <summary>"3  [PIZZA]  the words", and the price or the time at the right (under the words where it does not fit).</summary>
        void TalkAnswerRow(TalkRow r, int number, float x, float y, float w, float h)
        {
            bool can = r.act != null;
            var b = CdButton("Btn_" + r.name, x, y, w, h, can ? CdPressBg : new Color(0.13f, 0.13f, 0.14f, 1f), r.act, 9f);
            float l = -w * 0.5f, tx = l + 44f, tw = w - 56f;
            Color ink = can ? Color.white : MenuKit.Dim;
            EvLine(number.ToString(), 24, l + 14f, 0f, 26f, h, can ? MenuKit.Accent : MenuKit.Dim, TextAnchor.MiddleLeft, true, b.transform);
            if (!string.IsNullOrEmpty(r.tag))
            {
                string tag = "[" + r.tag + "]";
                float gw = EvTextW(tag, 20, true) * EvSq + 10f;
                EvLine(tag, 20, tx, 0f, gw, h, TagColor(r.tag), TextAnchor.MiddleLeft, true, b.transform);
                tx += gw; tw -= gw;
            }
            bool has = !string.IsNullOrEmpty(r.under);
            float uw = has ? EvTextW(r.under, 20, true) * EvSq + 8f : 0f, words = EvTextW(r.text, 22, true) * EvSq;
            if (has && words + uw + 14f <= tw)
            {
                EvLine(r.under, 20, tx + tw - uw, 0f, uw, h, can ? MenuKit.Accent : MenuKit.Dim, TextAnchor.MiddleRight, true, b.transform);
                EvLine(r.text, 22, tx, 0f, tw - uw - 14f, h, ink, TextAnchor.MiddleLeft, true, b.transform);
            }
            else if (has)
            {
                float line = Mathf.Min(26f, h * 0.5f);
                EvLine(r.text, 22, tx, -(h - 2f * line) * 0.5f, tw, line, ink, TextAnchor.MiddleLeft, true, b.transform);
                EvLine(r.under, 20, tx, -(h - 2f * line) * 0.5f - line, tw, line, can ? MenuKit.Accent : MenuKit.Dim, TextAnchor.MiddleLeft, true, b.transform);
            }
            else if (words <= tw || h < 46f) EvLine(r.text, 22, tx, 0f, tw, h, ink, TextAnchor.MiddleLeft, true, b.transform);
            else
            {
                // two lines, cut at the space nearest the middle that lets both fit
                int cut = -1; float best = float.MaxValue;
                for (int i = 1; i < r.text.Length - 1; i++)
                {
                    if (r.text[i] != ' ') continue;
                    float worst = Mathf.Max(EvTextW(r.text.Substring(0, i), 20, true), EvTextW(r.text.Substring(i + 1), 20, true));
                    if (worst < best) { best = worst; cut = i; }
                }
                float line = Mathf.Min(24f, h * 0.5f);
                EvLine(cut > 0 ? r.text.Substring(0, cut) : r.text, 20, tx, -(h - 2f * line) * 0.5f, tw, line, ink, TextAnchor.MiddleLeft, true, b.transform);
                if (cut > 0) EvLine(r.text.Substring(cut + 1), 20, tx, -(h - 2f * line) * 0.5f - line, tw, line, ink, TextAnchor.MiddleLeft, true, b.transform);
            }
        }

        /// <summary>For the picture tool only: other words than the call's, to prove that the longest ones fit.</summary>
        string talkProof = null, talkProofNote = null;

        /// <summary>
        /// The words broken into lines HERE, a little inside the width. Letters are drawn on whole pixels, so the same line is a
        /// few percent wider or narrower on another screen: left to the drawing, "it?" went to a line nobody had counted and the
        /// narrator was written over it.
        /// </summary>
        static string TalkLines(string s, int size, float w, out float height)
        {
            var sb = new System.Text.StringBuilder();
            string line = "";
            int n = 1;
            foreach (var word in Glyphs.Safe(s ?? "").Split(' '))
            {
                string longer = line == "" ? word : line + " " + word;
                if (line != "" && EvTextW(longer, size, false) > w * 0.955f)
                {
                    sb.Append(line).Append('\n');
                    line = word; n++;
                }
                else line = longer;
            }
            height = n * size * 1.18f + 4f;
            return sb.Append(line).ToString();
        }

        /// <summary>Lines of TalkLines, drawn; how high they are.</summary>
        float TalkPara(string name, string lines, float x, float y, float w, Color ink, int size)
        {
            var t = MenuKit.Para(body, lines, size, new Vector2(0.5f, 1f), new Vector2(x, y), out float used, TextAnchor.UpperLeft, ink, w);
            t.gameObject.name = name;
            var ol = t.GetComponent<Outline>();
            if (ol != null) ol.enabled = false;
            return used;
        }

        /// <summary>THE WORK ORDER: what they named and what it costs (once it has been said), or the bill so far.</summary>
        void TalkOrder(ShopCase c, OwnedCar car, float x, float y, float w, float h)
        {
            const float RowH = 26f;
            CdPanel("WorkOrder", x, y, w, h);
            float px = x + 14f, pw = w - 28f, ry = y - 8f, foot = y - h + 8f;
            bool bill = c.state >= ShopTalk.Working && c.bill.Count > 0;
            string head = bill ? (c.state == ShopTalk.Ready ? "THE BILL" : "THE BILL SO FAR") : "WORK ORDER";
            CdName(head, px, ry, pw);
            // (the car beside it where both have room; it stands under the shop's name too)
            float left = pw - EvTextW(head, 20, true) * 0.9f - 14f;
            if (car != null && EvTextW(LifeRules.ShortName(car), 20, false) * 0.72f <= left) EvLine(LifeRules.ShortName(car), 20, px + pw - left, ry, left, 24f, MenuKit.Dim, TextAnchor.MiddleRight, false);
            ry -= 28f;
            PcRect(body, "Rule", px, ry, pw, 1f, new Color(1f, 1f, 1f, 0.22f));
            ry -= 4f;

            var name = new List<string>(); var cost = new List<string>(); var ink = new List<Color>();
            int total = 0;
            if (bill)
            {
                foreach (var l in c.bill)
                {
                    name.Add(l.what); cost.Add((l.price < 0 ? "-" : "") + MenuKit.Money(Mathf.Abs(l.price)));
                    ink.Add(l.price < 0 ? MenuKit.Good : Color.white);
                }
                total = ShopTalk.BillOf(c);
            }
            else
            {
                foreach (var j in c.jobs)
                {
                    bool off = c.leftOut.Contains(j);
                    name.Add(ShopTalk.JobName(car, j));
                    cost.Add(off ? "NO" : !c.priced ? (ShopTalk.Urgent(car, j) ? "CAN'T WAIT" : "") : (j == "eng" ? "FROM " : "") + MenuKit.Money(ShopTalk.JobPrice(S, c, j)));
                    ink.Add(off ? new Color(0.5f, 0.5f, 0.52f, 1f) : ShopTalk.Urgent(car, j) ? new Color(1f, 0.80f, 0.42f, 1f) : Color.white);
                }
                total = c.priced ? ShopTalk.Total(S, c, ShopTalk.Listed(c)) : 0;
            }
            bool sum = bill || c.priced;
            int fit = Mathf.Max(1, Mathf.FloorToInt((ry - foot - (sum ? 32f : 0f)) / RowH));
            int shown = name.Count > fit ? fit - 1 : name.Count;
            for (int i = 0; i < shown; i++)
            {
                float cw = Mathf.Min(EvTextW(cost[i], 20, true) * EvSq + 4f, pw * 0.4f);
                EvLine(name[i], 20, px, ry, pw - cw - 8f, RowH, ink[i], TextAnchor.MiddleLeft, false);
                if (cost[i] != "") EvLine(cost[i], 20, px + pw - cw, ry, cw, RowH, ink[i], TextAnchor.MiddleRight);
                ry -= RowH;
            }
            if (shown < name.Count) EvLine("+ " + (name.Count - shown) + " MORE", 20, px, ry, pw, RowH, MenuKit.Dim, TextAnchor.MiddleLeft, false);
            if (!sum) return;
            PcRect(body, "Rule", px, foot + 30f, pw, 1f, new Color(1f, 1f, 1f, 0.22f));
            EvLine(bill ? "AT PICKUP" : c.claim ? "YOUR SHARE" : c.jobs.Contains("eng") && !c.leftOut.Contains("eng") ? "FROM" : "TOTAL", 20, px, foot + 28f, pw * 0.55f, 28f, MenuKit.Dim, TextAnchor.MiddleLeft, false);
            EvLine(MenuKit.Money(total), 24, px + pw * 0.5f, foot + 28f, pw * 0.5f, 28f, MenuKit.Accent, TextAnchor.MiddleRight);
        }

        /// <summary>What they know about you: it is what opens the answers in brackets.</summary>
        void TalkStanding(Place p, float x, float y, float w, float h)
        {
            if (h < 60f) return;
            CdPanel("TalkStanding", x, y, w, h);
            float px = x + 14f, pw = w - 28f, ry = y - 8f, foot = y - h + 6f;
            var l = new List<string[]>();
            bool facts = PhoneTalk.Facts(S, p, talk, out string title, l);
            bool counts = facts || p == null || Relations.HasStanding(p) && Relations.On;
            CdName(facts ? title : p == null ? "THE TAPE" : counts ? "WHAT THEY KNOW ABOUT YOU" : "WHO THEY ARE", px, ry, pw);
            ry -= 28f;
            if (!counts) { if (!string.IsNullOrEmpty(p.blurb)) CdPara(null, p.blurb, px, ry, pw, EvSilver, 20); return; }
            if (facts) { }
            else if (p == null) l.Add(new[] { "MESSAGES", machineList.Count.ToString() });
            else if (Relations.HasStanding(p) && Relations.On)
            {
                var st = Relations.Find(S, p.id);
                var n = ShopTalk.CountOf(S, p.id);
                l.Add(new[] { "PIZZAS, ON TIME AND INTACT", (st != null ? st.good : 0).ToString() });
                if (CarWhere.VenueOfKind(p.kind) > CarWhere.VenueDiy)
                {
                    l.Add(new[] { "JOBS YOU HAVE PAID FOR", (n != null ? n.jobs : 0).ToString() });
                    l.Add(new[] { "SPENT THERE", MenuKit.Money(n != null ? n.spent : 0) });
                    if (n != null && n.paidLate > 0) l.Add(new[] { "BILLS YOU CAME UP SHORT ON", n.paidLate.ToString() });
                }
                string deal = Relations.DealText(S, p.id);
                if (!string.IsNullOrEmpty(deal)) l.Add(new[] { "THEIR PRICE FOR YOU", deal.Split(':')[0].ToUpperInvariant() });
            }
            foreach (var r in l)
            {
                if (ry - 26f < foot) break;
                float vw = Mathf.Min(EvTextW(r[1], 20, true) * EvSq + 6f, pw * 0.55f);
                EvLine(r[0], 20, px, ry, pw - vw - 8f, 26f, MenuKit.Dim, TextAnchor.MiddleLeft, false);
                EvLine(r[1], 20, px + pw - vw, ry, vw, 26f, Color.white, TextAnchor.MiddleRight);
                ry -= 27f;
            }
        }

        // =================== who to call ===================

        struct PhoneCard
        {
            public Place place;
            public string line;
            public int rank;
        }

        /// <summary>Why one would call them now, and how much it presses (0: just their number).</summary>
        PhoneCard CardOf(Place p)
        {
            var k = new PhoneCard { place = p, line = "" };
            int rank = ShopTalk.CardState(S, p, out string line, out _);
            if (rank > 0) { k.rank = rank; k.line = line; return k; }
            bool closed = !ShopTalk.AnswersNow(S, p);
            string Day(int d) => LifeRules.WeekDayNames[LifeRules.WeekCol(d)];
            switch (p.kind)
            {
                case PlaceKind.Boss:
                {
                    if (S.laidOff && S.callBackOffered) { k.rank = 88; k.line = "THERE'S AN OPENING, CALL HIM BACK"; return k; }
                    if (S.laidOff) { k.line = "YOU'RE LAID OFF"; break; }
                    if (WorkSchedule.MissesInWindow(S, S.day) > 0) { k.rank = 52; k.line = "ONE MORE MISS AND YOU'RE OUT"; return k; }
                    k.line = WorkSchedule.NextShift(S, out int sd, out int ss) ? "NEXT SHIFT: " + (sd == S.day ? "TODAY" : Day(sd)) + ", " + LifeRules.SlotNames[ss] : "YOUR JOB";
                    break;
                }
                case PlaceKind.Rival:
                {
                    var ch = S.blChallenge;
                    if (Blacklist.AwaitingYourPick(S)) { k.rank = 82; k.line = ch.incoming && ch.LegsRun == 0 ? "CALLED YOU OUT, NAME THE ROAD" : "YOUR TURN TO NAME THE ROAD"; return k; }
                    if (Blacklist.Opponent(S) != null) { k.rank = 62; k.line = "RACE " + ch.LegNumber + " OF " + Blacklist.SeriesRaces + ", RUN IT BY " + Day(ch.deadlineDay); return k; }
                    k.line = Blacklist.CanChallengeUp(S) ? "#" + Blacklist.RankOf(S, p.name) + ", THE NAME TO BEAT" : "NOT TAKING YOUR CALLS";
                    break;
                }
                case PlaceKind.Buyer:
                {
                    var o = PhoneTalk.BestOffer(S);
                    k.rank = 78; k.line = MenuKit.Money(o.offerAmount) + " FOR YOUR " + LifeRules.ShortName(S.FindCar(o.carId));
                    return k;
                }
                case PlaceKind.Junkyard:
                {
                    var held = Junkyard.Held(S);
                    if (held != null) { k.rank = 60; k.line = "HOLDING: " + Shown.Of(held.label).ToUpperInvariant(); return k; }
                    int n = S.junkyard != null ? S.junkyard.Count : 0;
                    k.line = n > 0 ? n + (n == 1 ? " PART ON THE RACKS" : " PARTS ON THE RACKS") : "NOTHING RACKED TODAY";
                    break;
                }
                case PlaceKind.Tow:
                    foreach (var c in S.cars)
                        if (c != null && !CarWhere.Away(S, c) && (CrashFates.Undrivable(c) || c.engineBlown)) { k.rank = 65; k.line = "YOUR " + LifeRules.ShortName(c) + " WON'T DRIVE"; return k; }
                    foreach (var c in S.cars)
                        if (c != null && !CarWhere.Away(S, c) && c.fuel <= DriveFuelPct) { k.rank = 64; k.line = "YOUR " + LifeRules.ShortName(c) + " IS OUT OF GAS"; return k; }
                    k.line = "A TOW " + MenuKit.Money(HomeCalls.TowFee) + "  ·  GAS BROUGHT TO YOU";
                    break;
                case PlaceKind.Taxi: k.line = MenuKit.Money(HomeCalls.TaxiReturnFare) + " THERE AND BACK"; break;
                case PlaceKind.Insurer:
                {
                    bool full = false;
                    foreach (var c in S.cars) full |= c != null && Insurance.On && Insurance.CoverOf(S, c) == Insurance.Full;
                    k.line = !full ? "NO ROADSIDE HELP ON YOUR POLICY" : HomeCalls.RoadsideLeft(S) + " OF " + HomeCalls.RoadsideFreePerMonth + " FREE TOWS LEFT";
                    break;
                }
                case PlaceKind.Paper:
                {
                    int n = S.newspaper != null ? S.newspaper.Count : 0;
                    var kept = n > 0 ? S.newspaper.Find(x => x != null && x.heldUntil >= S.day) : null;
                    if (kept != null) { k.rank = 54; k.line = "A CAR HELD FOR YOU UNTIL " + Day(kept.LastDay); return k; }
                    k.line = n == 0 ? "NO CARS THIS WEEK" : n + (n == 1 ? " CAR" : " CARS") + " FOR SALE";
                    break;
                }
                case PlaceKind.Dealer: k.line = "SALES AND SERVICE"; break;
                case PlaceKind.Mechanic: k.line = "REPAIRS"; break;
                case PlaceKind.Paint: k.line = BodyShop.On ? "BODY WORK + PAINT" : "REPAINTS"; break;
                case PlaceKind.Dyno:
                    if (DynoShop.Booked(S)) { var dv = DynoShop.Of(S); k.rank = DynoShop.DueNow(S) ? 86 : 45; k.line = "YOU ARE BOOKED: " + (dv.day == S.day ? "TODAY" : Day(dv.day)) + ", " + LifeRules.SlotNames[dv.slot]; return k; }
                    k.line = "HORSEPOWER ON PAPER, " + MenuKit.Money(DynoShop.Price);
                    break;
                case PlaceKind.Clothes: k.line = "CLOTHES AND SHOES"; break;
                case PlaceKind.Wheels: k.line = "WHEELS"; break;
                case PlaceKind.Club:
                {
                    var st = Clubs.StandingOf(S, p.club);
                    if (Clubs.IsMember(S, p.club))
                        foreach (var o in Duty.StartingOn(S, S.day))
                            if (o.club == p.club.id && Duty.Ord(o.day, o.slot) >= Duty.NowOrd(S) && Duty.RecordFor(S, o) == null) { k.rank = 56; k.line = (o.kind == Duty.KindMeet ? "MEET TODAY, " : "RACE TODAY, ") + LifeRules.SlotNames[o.slot]; return k; }
                    if (Clubs.IsMember(S, p.club)) k.line = "MEMBER, #" + Clubs.PlayerRank(S, p.club);
                    else if (st != null && st.invited) { k.rank = 55; k.line = "THEY WANT YOU IN"; return k; }
                    else k.line = p.club.elite ? "BY INVITATION" : "NOT A MEMBER";
                    break;
                }
                default: k.line = PlaceKindWord(p); break;
            }
            if (closed) k.line = "CLOSED NOW" + (PhoneTalk.Has(p) ? ", LEAVE A MESSAGE" : "");
            return k;
        }

        void ContactsPage() { if (overDrawing) OverContacts(); else ContactsIn(CdTop, ColL, ColW, CdFloor); }

        void ContactsIn(float top, float L, float W, float floor)
        {
            var cards = new List<PhoneCard>();
            foreach (var k in Places.OnPhone(S)) cards.Add(CardOf(k));
            // what is waiting for an answer first; the rest as the phone book has them
            var order = new List<PhoneCard>(cards);
            order.Sort((a, b) => a.rank != b.rank ? b.rank.CompareTo(a.rank) : cards.FindIndex(c => c.place == a.place).CompareTo(cards.FindIndex(c => c.place == b.place)));

            // ---- the answering machine, across the top ----
            int news = ShopTalk.Unheard(S);
            float mh = CdTight ? 52f : 60f;
            var first = news > 0 ? ShopTalk.UnheardOf(S)[0] : null;
            var tape = CdButton("Btn_phone_machine", L, top, W, mh, news > 0 ? CdAmberBg : new Color(0.12f, 0.12f, 0.13f, 1f),
                news > 0 ? (UnityEngine.Events.UnityAction)(() => { TalkDrop(); phonePlace = MachineId; phoneFrom = ""; Rebuild(); }) : null);
            CdGlyph(tape.transform, "tape", -W * 0.5f + 14f, -(mh - 36f) * 0.5f, 36f, news > 0 ? MenuKit.Accent : MenuKit.Dim);
            EvLine(ShopTalk.MachineName, 24, -W * 0.5f + 64f, 0f, W * 0.4f, mh, news > 0 ? Color.white : MenuKit.Dim, TextAnchor.MiddleLeft, true, tape.transform);
            EvLine(news == 0 ? "NO MESSAGES" : news == 1 ? "1 NEW MESSAGE  ·  " + (Places.ById(first.place)?.name ?? "") : news + " NEW MESSAGES", 22, -W * 0.5f + W * 0.45f, 0f, W * 0.55f - 44f, mh,
                news > 0 ? MenuKit.Accent : MenuKit.Dim, TextAnchor.MiddleRight, true, tape.transform);
            if (news > 0) CdChevron(tape.transform, W * 0.5f - 14f, 0f, mh);

            // ---- everybody ----
            bool debugRow = S.debugMode && !Places.IsKnown(S, Places.TestPlaceId);
            float gTop = top - mh - 10f, foot = floor + (debugRow ? 46f : 0f), Gap = CdTight ? 7f : 10f;
            float TileH = CdTight ? 66f : 80f;
            var g = PcFit(order.Count, W, gTop - foot, 330f, TileH, Gap, 4, ref phoneListPage);
            if (g.paged)
            {
                var tight = PcFit(order.Count, W, gTop - foot, 290f, 62f, 6f, 4, ref phoneListPage);
                if (tight.pages <= g.pages) { g = tight; TileH = 62f; Gap = 6f; }
            }
            int firstCard = g.page * g.perPage, shown = Mathf.Min(g.perPage, order.Count - firstCard), cells = shown + (g.paged ? 1 : 0);
            for (int c = 0; c < cells; c++)
            {
                float x = L + (c % g.cols) * (g.cellW + Gap), y = gTop - (c / g.cols) * (TileH + Gap), l = -g.cellW * 0.5f;
                if (g.paged && c == cells - 1)
                {
                    var more = CdButton("Btn_phone_more", x, y, g.cellW, TileH, CdPressBg, () => { phoneListPage++; Rebuild(); });
                    EvLine("MORE NUMBERS", 22, l + 14f, 0f, g.cellW - 28f, TileH, MenuKit.Accent, TextAnchor.MiddleCenter, true, more.transform);
                    break;
                }
                var k = order[firstCard + c];
                bool now = k.rank >= 50;
                var b = CdButton("Btn_phone_" + k.place.id, x, y, g.cellW, TileH, now ? CdAmberBg : CdPressBg, () =>
                    DialOther(k.place.id));
                float d = Mathf.Min(TileH - 24f, 44f);
                CdGlyph(b.transform, PlaceIcon(k.place.kind), l + 12f, -(TileH - d) * 0.5f, d, now ? MenuKit.Accent : new Color(0.80f, 0.80f, 0.82f, 1f));
                float tx = l + 12f + d + 12f, tw = g.cellW - d - 36f, line = Mathf.Min(30f, TileH * 0.46f), cy = -(TileH - 2f * line) * 0.5f;
                EvLine(k.place.name, 22, tx, cy, tw, line, Color.white, TextAnchor.MiddleLeft, true, b.transform);
                EvLine(k.line, 20, tx, cy - line, tw, line, now ? MenuKit.Accent : MenuKit.Dim, TextAnchor.MiddleLeft, now, b.transform);
            }
            if (debugRow)
            {
                float w = Mathf.Min(W, 520f);
                var dbg = CdButton("Btn_phone_debug", L, floor + 40f, w, 40f, new Color(0.26f, 0.14f, 0.34f, 1f), () => { Places.Learn(S, Places.TestPlaceId, "debug"); LifeSimManager.Save(); Rebuild(); });
                EvLine("DEBUG - HEAR ABOUT A HIDDEN PLACE", 20, -w * 0.5f + 12f, 0f, w - 24f, 40f, Color.white, TextAnchor.MiddleCenter, true, dbg.transform);
            }
        }
    }
}
