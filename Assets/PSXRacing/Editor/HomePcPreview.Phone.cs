using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEngine;
using UnityEngine.UI;
using PSXRacing.LifeSim;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// THE PHONE AS CONVERSATIONS, every screen as a picture (EDITOR, outside play mode): who to call, the call about the towed
    /// car, the estimate, prices, picking, the order with the answers in brackets, ready and the bill, the answering machine, the
    /// ringing phone, their tape at night, the engine, the dealer, the other numbers, and the old page after the same tow.
    ///   PSX_PHONE_SHOTS = names (comma list, a part is enough; empty: all)   PSX_PHONE_SIZES = his,720,phone,43,tall
    ///   -> Screenshots/phone1224, PSXRacing_phone1224.txt (clipped text, overlaps, what a pad cannot reach)
    /// </summary>
    public static partial class HomePcPreview
    {
        static readonly (string name, int w, int h)[] PhoneSizes =
        {
            ("his", 2572, 1447), ("720", 1280, 720), ("phone", 2400, 1080), ("43", 1600, 1200), ("tall", 2560, 1080),
        };

        // ---- nothing lies over the words (the coordinator, 2026-12-24: the narrator was written over a second line) ----

        /// <summary>What they say, the narrator's line, the answers, HANG UP, the picture and the work order: none touches another, as DRAWN at this size.</summary>
        static int TalkOverlaps(LifeHomeScreen screen, string where, bool quiet = false)
        {
            var over = OverOf(screen);
            var body = over != null ? over.Body : typeof(LifeHomeScreen).GetField("body", BindingFlags.NonPublic | BindingFlags.Instance)?.GetValue(screen) as RectTransform;
            if (body == null) return 0;
            Canvas.ForceUpdateCanvases();
            int bad = over != null ? OverWindow(over, body, where, quiet) : 0;
            // the two lines of the header, each from its own edge
            Text Head(string field) => typeof(LifeHomeScreen).GetField(field, BindingFlags.NonPublic | BindingFlags.Instance)?.GetValue(screen) as Text;
            var date = Head("dateText"); var health = Head("healthText");
            if (!quiet && over == null && date != null && health != null)
            {
                float room = ((RectTransform)date.transform.parent).rect.width - 60f;
                if (!health.text.Contains("(") && date.preferredWidth + health.preferredWidth + 260f < room) Fail(where + " the header left its words out with room to spare: " + health.text);
                if (date.preferredWidth + health.preferredWidth > room) Fail(where + " the header's date runs into its health line by " + (date.preferredWidth + health.preferredWidth - room).ToString("0"));
            }
            var things = new List<(string name, Rect r)>();
            Rect In(RectTransform t, Rect local)
            {
                Vector2 a = body.InverseTransformPoint(t.TransformPoint(local.min)), b = body.InverseTransformPoint(t.TransformPoint(local.max));
                return Rect.MinMaxRect(Mathf.Min(a.x, b.x), Mathf.Min(a.y, b.y), Mathf.Max(a.x, b.x), Mathf.Max(a.y, b.y));
            }
            foreach (var t in body.GetComponentsInChildren<Text>())
            {
                if (t.name != "TalkSaid" && t.name != "TalkNote") continue;
                var g = new TextGenerator();
                g.Populate(t.text, t.GetGenerationSettings(t.rectTransform.rect.size));
                float ppu = Mathf.Max(0.01f, t.pixelsPerUnit), high = 0f;
                var rows = g.lines;
                if (rows.Count > 0) high = (rows[0].topY - rows[rows.Count - 1].topY + rows[rows.Count - 1].height) / ppu;
                var box = t.rectTransform.rect;
                things.Add((t.name, In(t.rectTransform, new Rect(box.xMin, box.yMax - high, box.width, high))));
                if (rows.Count > t.text.Split('\n').Length) Fail(where + " " + t.name + " wraps where nobody counted it: " + t.text.Replace('\n', '|'));
            }
            // the one-line words against each other, each as wide as its letters are ("THE BILL SO FAR" once ran into the car's name)
            var lines = new List<(string name, Rect r)>();
            foreach (var t in body.GetComponentsInChildren<Text>())
            {
                if (!t.isActiveAndEnabled || string.IsNullOrWhiteSpace(t.text) || t.name == "TalkSaid" || t.name == "TalkNote" || t.text.Contains("\n")) continue;
                var box = t.rectTransform.rect;
                float wide = t.preferredWidth, high = t.fontSize * 0.7f;
                if (wide > box.width + 1f && t.horizontalOverflow == HorizontalWrapMode.Wrap) continue;   // (a paragraph)
                int col = (int)t.alignment % 3, row = (int)t.alignment / 3;
                float x0 = col == 0 ? box.xMin : col == 1 ? box.center.x - wide * 0.5f : box.xMax - wide;
                float y0 = row == 0 ? box.yMax - t.fontSize : row == 1 ? box.center.y - high * 0.5f : box.yMin;
                lines.Add(("\"" + t.text + "\"", In(t.rectTransform, new Rect(x0, y0, wide, high))));
            }
            for (int i = 0; i < lines.Count; i++)
                for (int k = i + 1; k < lines.Count; k++)
                {
                    float ox = Mathf.Min(lines[i].r.xMax, lines[k].r.xMax) - Mathf.Max(lines[i].r.xMin, lines[k].r.xMin);
                    float oy = Mathf.Min(lines[i].r.yMax, lines[k].r.yMax) - Mathf.Max(lines[i].r.yMin, lines[k].r.yMin);
                    if (ox <= 1f || oy <= 2f) continue;
                    bad++;
                    if (!quiet) Fail(where + " " + lines[i].name + " runs into " + lines[k].name + " by " + ox.ToString("0"));
                }
            if (things.Count == 0) return bad;
            foreach (var t in body.GetComponentsInChildren<RectTransform>())
                if (t.name.StartsWith("Btn_") || t.name == "WorkOrder" || t.name == "TalkCalm") things.Add((t.name, In(t, t.rect)));
            for (int i = 0; i < things.Count; i++)
                for (int k = i + 1; k < things.Count; k++)
                {
                    float ox = Mathf.Min(things[i].r.xMax, things[k].r.xMax) - Mathf.Max(things[i].r.xMin, things[k].r.xMin);
                    float oy = Mathf.Min(things[i].r.yMax, things[k].r.yMax) - Mathf.Max(things[i].r.yMin, things[k].r.yMin);
                    if (ox <= 1f || oy <= 1f) continue;
                    bad++;
                    if (!quiet) Fail(where + " " + things[i].name + " over " + things[k].name + " by " + ox.ToString("0") + " x " + oy.ToString("0"));
                }
            return bad;
        }

        /// <summary>The page again with every line of the table, filled with the longest names and sums there are, each with the longest narrator's line.</summary>
        static void TalkWorstWords(LifeHomeScreen screen, string where, System.Text.StringBuilder log)
        {
            string car = "", shop = "";
            foreach (var c in CarCatalog.All) { string w = PhoneTalk.CarWord(new OwnedCar { displayName = c.name }); if (w.Length > car.Length) car = w; }
            foreach (var p in Places.All) if (PhoneTalk.Title(p.name).Length > shop.Length) shop = PhoneTalk.Title(p.name);
            List<string> Longest(string head, int n) => PhoneTexts.Keys.Where(k => k.StartsWith(head)).SelectMany(k => PhoneTexts.All(k)).OrderByDescending(l => l.Length).Take(n).ToList();
            // as FindSay and PricesSay put them together: the two worst things, and one more sentence
            string find = string.Join(" ", Longest("say.", 2).Concat(Longest("find.", 1)));
            var nouns = Longest("noun.", 2);
            string prices = char.ToUpperInvariant(nouns[0][0]) + nouns[0].Substring(1) + " is $1,850, " + nouns[1] + " is $1,419. " + PhoneTexts.All("find.more")[0];
            string Worst(string line) => System.Text.RegularExpressions.Regex.Replace(line, "\\{([a-z0-9.]+)\\}", m =>
            {
                switch (m.Groups[1].Value)
                {
                    case "place": case "dealer": case "insurer": case "where": return shop;
                    case "car": case "other": return car;
                    case "find": return find;
                    case "when": case "meet": case "race": return "Wednesday afternoon";
                    case "prices": return prices;
                    case "held": return "Transmission for the " + car + ", $1,250, till tomorrow night.";
                    case "racks": return "5 in the bin (gone tomorrow), 4 in this week's pulls, 3 in the back lot";
                    case "symptom": case "system": return "power steering";
                    // ---- the other people ----
                    case "ad": case "rcar": case "mycar": return car;
                    case "arcar": case "acar": return "an " + car;
                    case "rival": return PhoneTalk.Title(Blacklist.Rivals.OrderByDescending(r => r.alias.Length).First().alias);
                    case "road": case "clubroad": case "roadpick": return Enumerable.Range(0, TrackCatalog.Count).Where(TrackCatalog.Offered).Select(PhoneTalk.RoadName).OrderByDescending(n => n.Length).First();
                    case "askclub": return PhoneTalk.Title(Clubs.All.OrderByDescending(c => c.name.Length).First().name);
                    case "rule": return Clubs.All.OrderByDescending(c => c.rule.Length).First().rule.ToLowerInvariant();
                    case "event": return PhoneTalk.Title(Events.All.OrderByDescending(e => e.name.Length).First().name);
                    case "eventrule": return Events.All.Select(e => Events.RuleWords(e).ToLowerInvariant()).OrderByDescending(w => w.Length).First();
                    case "eventno": return "nobody has told you where it runs";
                    case "part": case "dropped": return "the transmission rebuild and the wheel bearing";
                    case "dropwhy": return "they are not done with the car";
                    case "problem": return "transmission slips in third";
                    case "sellersymptom": return FaultCatalog.AllIds().Select(FaultSymptoms.StarterSymptom).Where(w => !string.IsNullOrEmpty(w)).OrderByDescending(w => w.Length).First();
                    case "shift": case "that": case "extra": case "until": case "deadline": case "duty": case "eventwhen": case "helduntil": case "clear": case "rematch": return "next Wednesday afternoon";
                    case "mycars": case "ads": return "12 cars";
                    case "free": return "2 free trucks";
                    case "points": case "miles": return "112,850";
                    case "run": case "rank": case "rrank": case "myrank": case "parts": return "12";
                    case "leg": return "three";
                    case "why": return "can't sell your only car";
                    case "days": return "a couple of days";
                    // ---- the organizers ----
                    case "ev.day": return "next Wednesday";
                    case "ev.races": return "three races";
                    case "ev.acar": return "an " + car;
                    case "ev.friend": return Places.All.Where(q => q.kind == PlaceKind.Club || Relations.HasStanding(q)).Select(q => PhoneTalk.Title(q.name)).OrderByDescending(n => n.Length).First();
                    case "ev.fee": case "ev.fee2": return "$1,250";
                    // ---- the customers ----
                    case "order.what": return "three pizzas and two 2 liters";
                    case "order.to": return "214 Dogwood Ln";
                    case "order.who": return Places.All.Where(Relations.HasStanding).Select(q => PhoneTalk.Title(q.name)).OrderByDescending(n => n.Length).First();
                    case "order.time": return "seven minutes";
                    default: return "$11,850";
                }
            });
            var all = PhoneTexts.Keys.Where(k => !k.Contains("ask.") && !k.StartsWith("note.") && !k.StartsWith("find.") && !k.StartsWith("say.") && !k.StartsWith("noun.")).SelectMany(k => PhoneTexts.All(k)).Select(Worst).ToList();
            string note = PhoneTexts.Keys.Where(k => k.StartsWith("note.")).SelectMany(k => PhoneTexts.All(k)).Select(Worst).OrderByDescending(l => l.Length).First();
            if (OverOf(screen) != null) { OverWorstWords(screen, where, all, note, log); return; }
            var body = typeof(LifeHomeScreen).GetField("body", BindingFlags.NonPublic | BindingFlags.Instance)?.GetValue(screen) as RectTransform;
            var build = typeof(LifeHomeScreen).GetMethod("BuildPhoneTalk", BindingFlags.NonPublic | BindingFlags.Instance);
            FieldInfo F(string n) => typeof(LifeHomeScreen).GetField(n, BindingFlags.NonPublic | BindingFlags.Instance);
            int laid = 0, bad = 0;
            // what stands on the page now comes back at the end: the picture is taken after this
            var kept = new List<GameObject>();
            foreach (Transform t in body) if (t.gameObject.activeSelf) kept.Add(t.gameObject);
            foreach (var g in kept) g.SetActive(false);
            foreach (var line in all.Distinct().OrderByDescending(l => l.Length).Take(16))
                foreach (var n in new[] { note, null })
                {
                    F("talkProof").SetValue(screen, line);
                    F("talkProofNote").SetValue(screen, n);
                    int had = body.childCount;
                    build.Invoke(screen, null);
                    bad += TalkOverlaps(screen, where + " \"" + line.Substring(0, 28) + "...\"" + (n != null ? " + note" : ""));
                    laid++;
                    for (int i = body.childCount - 1; i >= had; i--) Object.DestroyImmediate(body.GetChild(i).gameObject);
                }
            // the picture shows the worst of them
            foreach (var g in kept) Object.DestroyImmediate(g);
            F("talkProof").SetValue(screen, all.OrderByDescending(l => l.Length).First());
            F("talkProofNote").SetValue(screen, note);
            build.Invoke(screen, null);
            Canvas.ForceUpdateCanvases();
            // and the check itself: the narrator moved half a line up must be caught
            var moved = body.GetComponentsInChildren<Text>().FirstOrDefault(t => t.name == "TalkNote");
            if (moved == null) Fail(where + " has no narrator's line to try the check with");
            else
            {
                moved.rectTransform.anchoredPosition += new Vector2(0f, 14f);
                if (TalkOverlaps(screen, where, true) == 0) Fail(where + " the overlap check is blind: a line moved over another was not seen");
                moved.rectTransform.anchoredPosition -= new Vector2(0f, 14f);
            }
            log.AppendLine("  " + where + ": " + laid + " pages of the longest words laid out, " + bad + " overlaps; the longest has " + all.Max(l => l.Length) + " letters (" + car + ", " + shop + ")");
        }

        public static void CapturePhone() => CapturePhone("phone1224", null);

        /// <param name="more">After the calls themselves, on the same career helpers (HomePcPreview.PhoneOver.cs).</param>
        static void CapturePhone(string folder, System.Action more)
        {
            string root = Directory.GetParent(Application.dataPath).FullName, outDir = Path.Combine(ShotsRoot, folder);
            Directory.CreateDirectory(outDir);
            string only = System.Environment.GetEnvironmentVariable("PSX_PHONE_SHOTS") ?? "", sz = System.Environment.GetEnvironmentVariable("PSX_PHONE_SIZES") ?? "";
            var sizes = surveySizes ?? PhoneSizes.Where(x => sz == "" || sz.Split(',').Contains(x.name)).ToArray();
            var log = new System.Text.StringBuilder();
            int heard = 0;   // (every complaint counts: "0 failures" stood over two overlaps in the list, 2026-12-24)
            void Hear(string msg, string stack, LogType type)
            {
                if (msg.Contains("] CLIP ") || msg.Contains("UNREACHABLE") || msg.Contains("FAIL") || msg.Contains("SCROLLS") || type == LogType.Exception || type == LogType.Error)
                { heard++; log.AppendLine("  ! " + msg.Split('\n')[0]); }
            }
            Application.logMessageReceived += Hear;
            bool menuWas = HomeMenu.On, onWas = ShopTalk.On;
            fails = 0;
            int shots = 0;
            LifeState s = null;
            OwnedCar car = null, other = null;

            // ---- the career: two cars, his money, the shop's standing ----
            void Career(int money, params string[] faults)
            {
                LifeSimManager.DeleteSave();
                LifeSimManager.StartNewGame("VINCE", 25, LifeRules.DefaultJobIndex);
                s = LifeSimManager.State;
                s.day = 40; s.slotIndex = 2; s.jobFrom = Duty.Ord(400, 0);
                s.money = money;
                s.cars.Clear();
                s.pendingParts.Clear();
                var civic = CarCatalog.All.FirstOrDefault(c => c.id.Contains("civic_sir_ii__eg")) ?? CarCatalog.All.First(c => !c.IsRaceCar && c.origin == "jpn");
                var second = CarCatalog.All.FirstOrDefault(c => c.id.Contains("subaru_impreza_sedan_wrx_sti__gc")) ?? civic;
                car = CarMarket.MakeOwnedCar(s, civic, 82, 91000f, civic.price);
                if (!s.cars.Contains(car)) s.cars.Add(car);
                other = CarMarket.MakeOwnedCar(s, second, 90, 40000f, second.price);
                if (!s.cars.Contains(other)) s.cars.Add(other);
                foreach (var c in s.cars) { c.faults.Clear(); c.fuel = 80f; c.tires = 90f; c.coolant = 95f; c.engine = 88f; }
                foreach (var id in faults) { var f = FaultCatalog.MakeById(id, "jpn"); if (f != null) { f.hidden = true; car.faults.Add(f); } }
                s.activeCar = car.id;
                s.mechSkill = 15f; s.streetRep = 0f; s.racingRep = 0f;
                Junkyard.RefreshStock(s); CarMarket.RefreshListings(s); CarMarket.RefreshLot(s);
                Duty.lastNotice = null; Places.lastHeard = null; LifeRules.lastDropOff = null;
                ShopTalk.Ringing = null; ShopTalk.lastNews = null; ShopTalk.lastBill = null;
                ShopTalk.FullDayOverride = 0;
                Relations.NowOverride = null;
            }
            Place P(string id) => Places.ById(id);
            void Towed(string to = "mechanic") { s.money += HomeCalls.TowFee; HomeCalls.Tow(s, car, to); }
            void Friend(string id, int points, int good, int jobs)
            {
                Relations.Knock(s, id, 1);
                var st = Relations.Find(s, id);
                if (st != null) { st.points = points; st.good = good; }
                if (jobs > 0) ShopTalk.CountPaid(s, id, jobs, 1460, true);
            }
            ShopCase Estimate(string to = "mechanic")
            {
                Towed(to);
                var c = ShopTalk.StartLook(s, car, P(to), false);
                foreach (var f in car.faults) f.hidden = false;
                ShopTalk.Look(s, c);
                return c;
            }
            bool Pick(Talk t, string key) { foreach (var a in t.Answers()) if (a.key == key) { t.Choose(a); return true; } Fail("no answer " + key + " at " + t.node); return false; }
            void Shot(string label, string tab, params (string, object)[] f)
            {
                if (only != "" && !only.Split(',').Any(x => label.Contains(x))) return;
                Duty.lastNotice = null; Places.lastHeard = null; LifeRules.lastDropOff = null;
                try
                {
                    foreach (var one in sizes)
                    {
                        // a message plays once: every size hears it for the first time
                        if (label.Contains("machine")) foreach (var old in ShopTalk.Book(s).messages) old.heard = false;
                        if (label.Contains("ringing")) { var ring = ShopTalk.Book(s).messages.Last(); ring.heard = false; ShopTalk.Ringing = ring; }
                        bool over = PhoneLine.On && tab == "phone";
                        LifeHomePreview.afterStart = !PhoneLine.On ? null : over ? (scr, w) => OverPut(scr, w, f) : label.Contains("ringing") ? (scr, w) => OverBellNow(scr, w) : (System.Action<LifeHomeScreen, string>)null;
                        LifeHomePreview.Shoot(outDir, label, over ? "main" : tab, sizes: new[] { one }, fields: over ? null : f, probe: (screen, where) =>
                        {
                            Overlaps(screen, where);
                            if (tab == "phone" || OverOf(screen) != null) TalkOverlaps(screen, where);
                            if (label.Contains("words")) TalkWorstWords(screen, where, log);
                        });
                        shots++;
                    }
                }
                catch (System.Exception e) { Fail(label + " THREW " + (e.InnerException ?? e)); }
            }
            void Call(string label, Talk t) => Shot(label, "phone", ("phonePlace", t.place.id), ("talk", t));
            void Number(string label, string id, params (string, object)[] f) => Shot(label, "phone", new (string, object)[] { ("phonePlace", id) }.Concat(f).ToArray());

            try
            {
                HomeMenu.On = true;
                if (!PhoneLine.On)
                {
                    ShopTalk.On = false;
                    Career(3200, "ball_joint", "alternator", "minor_rust");
                    Towed();
                    Shot("00_old_contacts", "phone");
                    Number("00_old_mechanic_after_tow", "mechanic");
                }
                ShopTalk.On = true;

                // ---- who to call ----
                Career(3200, "ball_joint", "alternator", "minor_rust");
                Shot("01_contacts_nothing", "phone");
                Towed();
                Shot("02_contacts_car_there", "phone");
                Friend("mechanic", 3, 1, 1);
                Call("03_mechanic_here", PhoneTalk.Call(s, P("mechanic")));
                Friend("mechanic", 5, 4, 4);   // (five jobs with the one above, as many as in 16)
                s.mechSkill = 45f;
                Call("04_mechanic_here_tags", PhoneTalk.Call(s, P("mechanic")));
                var t0 = PhoneTalk.Call(s, P("mechanic"));
                Pick(t0, "look");
                Call("05_mechanic_look_ok", t0);
                Call("06_mechanic_looking", PhoneTalk.Call(s, P("mechanic")));
                ShopTalk.FullDayOverride = 1;
                Career(3200, "ball_joint", "alternator", "minor_rust");
                ShopTalk.FullDayOverride = 1;
                Towed();
                t0 = PhoneTalk.Call(s, P("mechanic"));
                Pick(t0, "look");
                Call("07_mechanic_full", t0);

                // ---- they call back ----
                Career(3200, "ball_joint", "alternator", "minor_rust");
                Friend("mechanic", 5, 4, 5);
                s.mechSkill = 45f;
                var c0 = Estimate();
                var m = new PhoneMessage { place = "mechanic", carId = car.id, kind = ShopTalk.MsgEstimate, ord = Duty.NowOrd(s) };
                ShopTalk.Book(s).messages.Add(m);
                ShopTalk.Ringing = m;
                Shot("10_ringing", "main");
                ShopTalk.Ringing = null;
                Shot("11_contacts_message", "phone");
                m.heard = false;
                Shot("12_machine", "phone", ("phonePlace", "#machine"));
                m.heard = false;
                Call("13_estimate", PhoneTalk.PickUp(s, m));
                var t1 = PhoneTalk.Call(s, P("mechanic"));
                Pick(t1, "much");
                Call("14_prices", t1);
                Pick(t1, "pick");
                t1.Choose(t1.Answers()[2]);
                Call("15_pick", t1);
                c0.leftOut.Clear();
                s.racingRep = 40f;
                t1 = PhoneTalk.Call(s, P("mechanic"));
                Pick(t1, "all");
                Call("16_ordered_tags", t1);
                Pick(t1, "rush.pizza");
                Call("17_rush_pizza", t1);
                Call("18_working", PhoneTalk.Call(s, P("mechanic")));
                Shot("19_contacts_working", "phone");
                s.pendingParts.Clear();
                car.faults.Clear();
                c0.state = ShopTalk.Ready;
                Call("20_ready", PhoneTalk.Call(s, P("mechanic")));
                Shot("21_mycars_ready", "garage", ("garageShowId", car.id));
                HomeCalls.TaxiToPlace(s, P("mechanic"), "service");
                Shot("22_counter_collect", "service", ("garageCarId", car.id));
                HomeCalls.TaxiVisitOrd = -1;

                // ---- a shop with a grudge; no money; many jobs ----
                Career(3200, "ball_joint", "alternator");
                Friend("mechanic", -8, 0, 0);
                s.mechSkill = 45f;
                Estimate();
                Call("30_padded", PhoneTalk.Call(s, P("mechanic")));
                Career(240, "ball_joint", "alternator", "minor_rust");
                Estimate();
                t1 = PhoneTalk.Call(s, P("mechanic"));
                Pick(t1, "all");
                Call("31_short", t1);
                Career(9200, "ball_joint", "alternator", "minor_rust", "strut_wear", "rotor_warp", "spark_plugs", "ps_leak", "trans_slip", "exhaust_rot");
                Estimate();
                t1 = PhoneTalk.Call(s, P("mechanic"));
                Pick(t1, "much");
                Call("32_many", t1);
                Pick(t1, "pick");
                Call("33_many_pick", t1);
                Career(9200, "alternator");
                car.engineBlown = true; car.engine = 0f;
                Estimate();
                t1 = PhoneTalk.Call(s, P("mechanic"));
                Call("34_engine", t1);
                Pick(t1, "much");
                Call("35_engine_prices", t1);

                // ---- at night; the Night Shift; bringing one ----
                Career(3200, "ball_joint");
                Towed();
                s.slotIndex = 5;
                Shot("40_contacts_night", "phone");
                Call("41_tape", PhoneTalk.Call(s, P("mechanic")));
                Places.Learn(s, Relations.NightShiftId, "preview");
                Places.lastHeard = null;
                s.streetRep = 60f;
                Career(4200, "trans_slip", "ball_joint");
                Places.Learn(s, Relations.NightShiftId, "preview");
                s.slotIndex = 5; s.streetRep = 60f;
                Estimate(Relations.NightShiftId);
                t1 = PhoneTalk.Call(s, P(Relations.NightShiftId));
                Pick(t1, "all");
                Call("42_nightshift", t1);
                Career(3200, "ball_joint");
                s.streetRep = 60f;
                t1 = PhoneTalk.Call(s, P("mechanic"));
                Call("43_hello", t1);
                Pick(t1, "bring");
                Call("44_which", t1);
                t1.Choose(t1.Answers()[0]);
                Call("45_what", t1);
                Pick(t1, "lookover");
                Call("46_how", t1);
                Pick(t1, "drive");
                Call("47_expected", t1);
                Career(5200, "alternator");
                Towed("dealer");
                Call("48_dealer_here", PhoneTalk.Call(s, P("dealer")));

                // ---- the longest words there can be, in every arrangement of the page ----
                Career(3200, "ball_joint", "alternator", "minor_rust");
                Friend("mechanic", 5, 4, 5);
                s.mechSkill = 45f;
                Towed();
                Call("70_words_six_answers", PhoneTalk.Call(s, P("mechanic")));
                Career(3200, "ball_joint", "alternator", "minor_rust", "bad_solenoid", "brake_fade");
                Friend("mechanic", 5, 4, 5);
                s.mechSkill = 45f;
                var cw = Estimate();
                cw.priced = true;
                Call("71_words_order", PhoneTalk.Call(s, P("mechanic")));
                var mw = new PhoneMessage { place = "mechanic", carId = car.id, kind = ShopTalk.MsgEstimate, ord = Duty.NowOrd(s) };
                ShopTalk.Book(s).messages.Add(mw);
                Shot("72_words_machine", "phone", ("phonePlace", "#machine"));

                // ---- everybody else ----
                Career(3200, "ball_joint");
                Number("50_tow_1", "tow", ("towStep", 0));
                Number("51_tow_2", "tow", ("towStep", 1), ("towCarId", car.id));
                Number("52_tow_3", "tow", ("towStep", 2), ("towCarId", car.id), ("towDest", "mechanic"));
                Towed();
                Number("53_tow_done", "tow", ("towStep", 0), ("towDoneCar", car.id), ("phoneSaid", "\"It's on the hook. They'll have it at Delmar Auto before you find your shoes.\""));
                Number("54_taxi", "taxi");
                Number("61_dealer", "dealer");

                // ---- Tony ----
                void Hired()
                {
                    Career(3200);
                    while (LifeRules.WeekCol(s.day) != WorkSchedule.Tue) s.day++;
                    s.slotIndex = 2; s.jobFrom = 0; s.dutyLog.Clear(); s.laidOff = false; s.extraShiftDay = 0;
                    Relations.Knock(s, "mechanic", 0);
                    CarMarket.RefreshListings(s);
                    Junkyard.RefreshStock(s);
                }
                Talk Boss() => PhoneTalk.Call(s, P(PhoneTalk.BossId));
                Hired();
                s.relations.goodRun = 11;
                Call("80_boss", Boss());
                t1 = Boss();
                Pick(t1, "boss.extra");
                Call("80_boss_extra", t1);
                t1 = Boss();
                Pick(t1, "boss.off");
                Call("80_boss_off", t1);
                for (int i = 0; i < 6; i++) s.dutyLog.Add(new DutyRecord { day = s.day - 20 - i, slot = 3, kind = Duty.KindShift, outcome = Duty.Done, club = "" });
                t1 = Boss();
                Pick(t1, "boss.off");
                Call("81_boss_second_day_off", t1);
                Hired();
                s.relations.goodRun = 11;
                s.laidOff = true; s.layoffDay = s.day - 3; s.callBackDay = s.day + 4;
                Call("82_boss_laid_off", Boss());
                s.callBackOffered = true;
                Call("83_boss_opening", Boss());

                // ---- the paper and a seller ----
                Hired();
                s.money = 60000; s.mechSkill = 60f;
                Call("84_paper", PhoneTalk.Call(s, P("herald")));
                t1 = PhoneTalk.Call(s, P("herald"));
                int cheap = 0;   // (the paper is new every run: the one he can pay cash for)
                for (int i = 1; i < s.newspaper.Count && i < PhoneTalk.MaxAnswers - 1; i++) if (s.newspaper[i].price < s.newspaper[cheap].price) cheap = i;
                t1.Choose(t1.Answers()[cheap]);
                Call("85_seller", t1);
                Pick(t1, "seller.wrong");
                Call("85_seller_wrong", t1);
                Pick(t1, "seller.cash");
                Call("85_seller_cash", t1);
                Pick(t1, "seller.hold");
                Call("85_seller_hold", t1);

                // ---- the buyer ----
                Hired();
                s.mechSkill = 60f; s.streetRep = 60f;
                CarMarket.ListForSale(s, car);
                s.carAds[0].offerAmount = Mathf.RoundToInt(s.carAds[0].askPrice * 0.7f / 10f) * 10; s.carAds[0].offerDay = s.day;
                t1 = PhoneTalk.Call(s, P(PhoneTalk.BuyerId));
                Call("86_buyer", t1);
                Pick(t1, "buyer.mech");
                Call("86_buyer_up", t1);
                Pick(t1, "buyer.yes");
                Call("86_buyer_sure", t1);
                Pick(t1, "buyer.sell");
                Call("86_buyer_sold", t1);

                // ---- the name above you ----
                Hired();
                s.streetRep = 60f; s.blInvited = true; Blacklist.SeedBoard(s);
                t1 = PhoneTalk.Call(s, P(PhoneTalk.RivalId));
                Call("87_rival", t1);
                Pick(t1, "rival.call.street");
                Call("87_rival_called", t1);
                Pick(t1, "rival.where");
                Call("87_rival_roads", t1);
                Pick(t1, "rival.area.mountains");
                Call("87_rival_mountains", t1);
                Pick(t1, "road");
                Call("87_rival_way", t1);
                Pick(t1, "rival.way.on");
                Call("87_rival_road", t1);
                Pick(t1, "rival.quit");
                Call("87_rival_sure", t1);

                // ---- a club ----
                Hired();
                s.streetRep = 60f; s.racingRep = 60f; s.playerJob = "";
                var club = Clubs.All.First(c => !c.elite && Clubs.OwnsQualifying(s, c));
                Places.Learn(s, "club:" + club.id, "preview");
                Places.lastHeard = null;
                t1 = PhoneTalk.Call(s, P("club:" + club.id));
                Call("88_club", t1);
                Pick(t1, "club.street");
                Call("88_club_asked", t1);
                Pick(t1, "club.yes");
                Call("88_club_joined", t1);
                LifeRules.SpendActivitySlot(s, LifeRules.ActErrand);
                s.streetRep = 95f; s.racingRep = 95f;
                t1 = PhoneTalk.Call(s, P("club:" + club.id));
                Pick(t1, "club.where");
                Call("88_club_where", t1);
                Pick(t1, "club.skip");
                Call("88_club_skip", t1);
                if (t1.Answers().Any(a => a.key == "club.word")) { Pick(t1, "club.word"); Call("88_club_event", t1); }

                // ---- the insurer ----
                Hired();
                car.insCover = Insurance.Liability; other.insCover = Insurance.Full; car.fuel = 20f; other.fuel = 20f;
                t1 = PhoneTalk.Call(s, P("insurer"));
                Call("89_insurer", t1);
                t1.Choose(t1.Answers()[0]);
                Call("89_insurer_liability", t1);
                t1 = PhoneTalk.Call(s, P("insurer"));
                t1.Choose(t1.Answers()[1]);
                Call("89_insurer_full", t1);
                Pick(t1, "ins.truck");
                Call("89_insurer_where", t1);
                t1.Choose(t1.Answers()[1]);
                Call("89_insurer_sent", t1);
                Hired();
                car.insCover = Insurance.Full; car.standAt = "mechanic";
                ShopTalk.Arrived(s, car);
                var sc = ShopTalk.CaseOf(s, car);
                if (sc != null) { sc.bill.Add(new BillLine { what = "f:alternator", price = 419 }); sc.ordered = true; }
                t1 = PhoneTalk.Call(s, P("insurer"));
                t1.Choose(t1.Answers()[0]);
                Pick(t1, "ins.truck");
                Call("89_insurer_bill", t1);

                // ---- the yard and the paint shop ----
                Hired();
                var yard = Places.Listed(s).First(p => p.kind == PlaceKind.Junkyard);
                Friend(yard.id, 8, 6, 0);
                t1 = PhoneTalk.Call(s, yard);
                Call("90_yard", t1);
                Pick(t1, "yard.racks");
                Call("90_yard_shelf", t1);
                t1.Choose(t1.Answers()[0]);
                Call("90_yard_parts", t1);
                Pick(t1, "yard.part");
                Call("90_yard_held", t1);
                Hired();
                Friend("paint", 8, 6, 0);
                Call("91_paint", PhoneTalk.Call(s, P("paint")));
                Towed("paint");
                Call("91_paint_here", PhoneTalk.Call(s, P("paint")));
                s.pendingParts.Add(new PendingPart { carId = car.id, label = "Paint", stat = "paint", readyDay = s.day + 2, readySlot = 1, venue = CarWhere.VenuePaint, paintSkin = "x" });
                Call("91_paint_booth", PhoneTalk.Call(s, P("paint")));

                // ---- PC152: which car the parts are for, and the color said back (one car at Delmar, one at home) ----
                Hired();
                Friend("mechanic", 8, 6, 0); Friend("paint", 8, 6, 0);
                Towed();
                t1 = PhoneTalk.Call(s, P("mechanic"));
                Pick(t1, "parts");
                Call("93_parts_which", t1);
                Call("93_paint_color", PhoneTalk.Open(s, new PhoneCall { place = "paint", matter = PhoneTalk.AboutColor, id = other.id + "|" + PaintMix.Code(new Color32(170, 24, 20, 255)) }));

                // ---- everybody with news at once ----
                Hired();
                s.streetRep = 60f; s.blInvited = true; Blacklist.SeedBoard(s);
                Blacklist.ChallengeUp(s); Blacklist.LetYouPick(s);
                CarMarket.ListForSale(s, other);
                s.carAds[0].offerAmount = s.carAds[0].askPrice; s.carAds[0].offerDay = s.day;
                Towed();
                if (s.newspaper.Count > 0) s.newspaper[0].heldUntil = s.day + 2;
                if (s.junkyard.Count > 0) Junkyard.Hold(s, s.junkyard[0]);
                Clubs.Invite(s, Clubs.ById("japanese"), "preview");
                s.laidOff = true; s.callBackOffered = true;
                Shot("92_contacts_news", "phone");

                // ---- the longest words again, in a page without a work order ----
                Hired();
                s.relations.goodRun = 11;
                s.streetRep = 60f; s.mechSkill = 60f;
                CarMarket.ListForSale(s, car);
                s.carAds[0].offerAmount = s.carAds[0].askPrice / 2; s.carAds[0].offerDay = s.day;
                Call("93_words_buyer", PhoneTalk.Call(s, P(PhoneTalk.BuyerId)));
                Call("94_words_boss", Boss());

                // ---- signing up for an event (only over a page) ----
                if (PhoneLine.On)
                {
                    Talk Organizer(EventDef ev) => PhoneTalk.Open(s, new PhoneCall { place = "event:" + ev.id, matter = PhoneLine.AboutEvent, id = ev.id });
                    var rookie = Events.ById("rookie");
                    var street = Events.All.Where(e => e.street && e.repNeed > 0).OrderBy(e => e.repNeed).ThenByDescending(e => e.name.Length).First();
                    Hired();
                    t1 = Organizer(rookie);
                    Call("95_event_hello", t1);
                    t1.Choose(t1.Answers()[0]);
                    Call("95_event_fee", t1);
                    Pick(t1, "ev.pay");
                    Call("95_event_done", t1);
                    Call("95_event_again", Organizer(rookie));
                    Hired();
                    s.racingRep = 100f;
                    var none = Events.All.First(e => !Events.HasEligibleCar(s, e) && Events.SignUpRefusal(s, e) == null);
                    t1 = Organizer(none);
                    Call("96_event_no_car", t1);
                    Pick(t1, "ev.findone");
                    Call("96_event_no_car_fee_tag", t1);
                    Hired();
                    s.streetRep = street.repNeed * 0.7f; s.racingRep = 60f;
                    Events.Hear(s, street, "preview");
                    Duty.lastNotice = null;
                    t1 = Organizer(street);
                    Call("97_street_who", t1);
                    Pick(t1, "ev.who.cash");
                    Call("97_street_known_now", t1);
                    t1.Choose(t1.Answers()[0]);
                    Call("97_street_fee_twice", t1);
                    Hired();
                    s.streetRep = 100f;
                    Events.Hear(s, street, "preview");
                    Duty.lastNotice = null;
                    t1 = Organizer(street);
                    t1.Choose(t1.Answers()[0]);
                    Call("98_street_fee_tag", t1);
                    if (t1.Answers().Any(a => a.key == "ev.break.street")) { Pick(t1, "ev.break.street"); Call("98_street_break", t1); }
                    Pick(t1, "ev.pay");
                    Call("98_street_done", t1);
                    Hired();
                    s.racingRep = 100f;
                    Call("99_words_event", Organizer(rookie));
                    more?.Invoke();
                }
            }
            finally
            {
                Application.logMessageReceived -= Hear;
                HomeMenu.On = menuWas; ShopTalk.On = onWas;
                LifeHomePreview.afterStart = null;
                ShopTalk.FullDayOverride = -1; ShopTalk.Ringing = null; ShopTalk.lastNews = null;
                HomeCalls.TaxiVisitOrd = -1;
                MenuKit.ScreenSizeOverride = Vector2.zero;
                RaceHandoff.ClearAll();
                log.Insert(0, "THE PHONE'S PICTURES: " + shots + " drawn, " + heard + " complaints, " + fails + " failures\n");
                log.AppendLine("DONE");
                File.WriteAllText(Path.Combine(shotsRoot ?? root, "PSXRacing_" + folder + ".txt"), log.ToString());
                Debug.Log(log.ToString());
            }
        }
    }
}
