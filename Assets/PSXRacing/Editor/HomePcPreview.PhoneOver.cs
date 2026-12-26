using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text;
using UnityEngine;
using UnityEngine.UI;
using PSXRacing.Devices;
using PSXRacing.LifeSim;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// CALLS OVER THE PAGE, as pictures and measured (EDITOR, outside play mode):
    ///   1. every moment of every call (CapturePhone's list) beside the handset, on two window shapes: what lies over what, what
    ///      is cut, what a pad cannot reach, what leaves the window, the longest words of the table;
    ///   2. the ones to look at, over the modelled computer: an event's page, SIGN UP from the first key to HANG UP (and the page
    ///      after it against the page before it, pixel by pixel), a shop that rings, the numbers, a work order.
    ///     -executeMethod PSXRacing.EditorTools.HomePcPreview.CapturePhoneOver
    ///   PSX_PHONE_SHOTS, PSX_PHONE_SIZES as CapturePhone; PSX_PHONE_ONLY=desk (2 only) | calls (1 only)
    ///   -> Screenshots/phone1225, PSXRacing_phone1225.txt
    /// </summary>
    public static partial class HomePcPreview
    {
        const BindingFlags OverAny = BindingFlags.NonPublic | BindingFlags.Instance;
        static object OverGet(LifeHomeScreen s, string field) => typeof(LifeHomeScreen).GetField(field, OverAny)?.GetValue(s);
        static void OverSet(LifeHomeScreen s, string field, object v)
        {
            var f = typeof(LifeHomeScreen).GetField(field, OverAny);
            if (f == null) Fail("no field " + field); else f.SetValue(s, v);
        }
        static void OverDo(LifeHomeScreen s, string method, params object[] args)
        {
            var m = typeof(LifeHomeScreen).GetMethod(method, OverAny);
            if (m == null) Fail("no method " + method); else m.Invoke(s, args);
        }
        static PhoneOver OverOf(LifeHomeScreen s) { var o = OverGet(s, "over") as PhoneOver; return o != null && o.Up ? o : null; }

        // =================== putting a call over a page ===================

        /// <summary>The phone comes out over the page that is up, and says what the fields say.</summary>
        static void OverPut(LifeHomeScreen screen, string where, (string name, object value)[] fields)
        {
            object Of(string n) { foreach (var f in fields) if (f.name == n) return f.value; return null; }
            string place = Of("phonePlace") as string ?? "";
            string no = PhoneLine.TakeOut();
            if (no != null) { Fail(where + " the phone does not come out: " + no); return; }
            if (place != "" && place[0] != '#')
            {
                PhoneLine.Pick(place);
                PhoneLine.To(PhoneStep.Talk);
                OverSet(screen, "overStep", PhoneStep.Talk);
                OverSet(screen, "overTalkAt", Time.unscaledTime - 47f);
            }
            foreach (var f in fields) OverSet(screen, f.name, f.value);
            if (place == "#machine") OverSet(screen, "machineAt", 0);
            OverDo(screen, "OverDraw");
        }

        /// <summary>A shop rings.</summary>
        static void OverBellNow(LifeHomeScreen screen, string where)
        {
            if (PhoneLine.Now != null) Fail(where + " the last call is still up");
            // (the call before it was hung up in this very frame here: the line counts as busy until the next one)
            typeof(PhoneLine).GetField("overFrame", BindingFlags.NonPublic | BindingFlags.Static).SetValue(null, -1);
            OverDo(screen, "PhoneLineTick");
            if (!PhoneLine.Ringing || OverOf(screen) == null) Fail(where + " it does not ring over the page");
            else OverOf(screen).Blink(true);
        }

        // =================== what is measured ===================

        /// <summary>The words' panel and every control on it: inside the window, off the handset, and the pad gets everywhere.</summary>
        static int OverWindow(PhoneOver over, RectTransform body, string where, bool quiet)
        {
            int bad = 0;
            void No(string what) { bad++; if (!quiet) Fail(where + " " + what); }
            Rect In(RectTransform t)
            {
                Vector2 a = body.InverseTransformPoint(t.TransformPoint(t.rect.min)), b = body.InverseTransformPoint(t.TransformPoint(t.rect.max));
                return Rect.MinMaxRect(Mathf.Min(a.x, b.x), Mathf.Min(a.y, b.y), Mathf.Max(a.x, b.x), Mathf.Max(a.y, b.y));
            }
            var win = body.rect;
            var panel = body.Find("PhonePanel") as RectTransform;
            if (panel == null) { No("has no panel"); return bad; }
            var pr = In(panel);
            if (pr.xMin < win.xMin - 1f || pr.xMax > win.xMax + 1f || pr.yMin < win.yMin - 1f || pr.yMax > win.yMax + 1f)
                No("the panel leaves the window: " + pr + " of " + win);
            PhoneOver.Frame(out var words, out var phone);
            float half = win.width * 0.5f, high = win.yMax;   // (the frame counts from the top middle)
            if (pr.xMax - win.center.x > phone.x + 1f) No("the panel stands behind the handset by " + (pr.xMax - win.center.x - phone.x).ToString("0"));
            if (phone.xMax > half + 1f || phone.y > 1f) No("the handset leaves the window");
            foreach (var s in body.GetComponentsInChildren<Selectable>())
            {
                if (!s.isActiveAndEnabled) continue;
                var r = In((RectTransform)s.transform);
                if (r.xMin < pr.xMin - 1f || r.xMax > pr.xMax + 1f || r.yMin < pr.yMin - 1f || r.yMax > pr.yMax + 1f) No(s.name + " stands outside the panel");
                if (r.height < 43f) No(s.name + " is only " + r.height.ToString("0") + " units high");
            }
            foreach (var t in body.GetComponentsInChildren<Text>())
                if (t.isActiveAndEnabled && !string.IsNullOrWhiteSpace(t.text) && t.fontSize < 18) No("small type (" + t.fontSize + "): " + t.text);
            var rows = MenuNav.Collect(body);
            MenuNav.Column(rows);
            if (rows.Count == 0) { No("nothing a pad can press"); return bad; }
            var seen = new HashSet<Selectable> { rows[0] };
            var todo = new Queue<Selectable>(seen);
            while (todo.Count > 0)
            {
                var n = todo.Dequeue().navigation;
                foreach (var x in new[] { n.selectOnUp, n.selectOnDown, n.selectOnLeft, n.selectOnRight }) if (x != null && seen.Add(x)) todo.Enqueue(x);
            }
            var lost = rows.Where(r => !seen.Contains(r)).Select(r => r.name).ToList();
            if (lost.Count > 0) No("UNREACHABLE on the phone: " + string.Join(", ", lost));
            return bad;
        }

        /// <summary>Every long line of the table beside the handset, with and without the narrator.</summary>
        static void OverWorstWords(LifeHomeScreen screen, string where, List<string> all, string note, StringBuilder log)
        {
            int laid = 0, bad = 0;
            foreach (var line in all.Distinct().OrderByDescending(l => l.Length).Take(16))
                foreach (var n in new[] { note, null })
                {
                    OverSet(screen, "talkProof", line);
                    OverSet(screen, "talkProofNote", n);
                    OverDo(screen, "OverDraw");
                    bad += TalkOverlaps(screen, where + " \"" + line.Substring(0, 28) + "...\"" + (n != null ? " + note" : ""));
                    laid++;
                }
            OverSet(screen, "talkProof", all.OrderByDescending(l => l.Length).First());
            OverSet(screen, "talkProofNote", note);
            OverDo(screen, "OverDraw");
            Canvas.ForceUpdateCanvases();
            var moved = OverOf(screen).Body.GetComponentsInChildren<Text>().FirstOrDefault(t => t.name == "TalkNote");
            if (moved == null) Fail(where + " has no narrator's line to try the check with");
            else
            {
                moved.rectTransform.anchoredPosition += new Vector2(0f, 14f);
                if (TalkOverlaps(screen, where, true) == 0) Fail(where + " the overlap check is blind: a line moved over another was not seen");
                moved.rectTransform.anchoredPosition -= new Vector2(0f, 14f);
            }
            log.AppendLine("  " + where + ": " + laid + " panels of the longest words laid out, " + bad + " complaints");
        }

        // =================== the pictures to look at ===================

        public static void CapturePhoneOver()
        {
            bool was = PhoneLine.On;
            string only = System.Environment.GetEnvironmentVariable("PSX_PHONE_ONLY") ?? "";
            var sizesWas = surveySizes;
            LifeSimManager.UseScratchSave("CapturePhoneOver");   // (Career deletes and starts a save: under its own key)
            try
            {
                PhoneLine.On = true;
                Debug.Log("[phone1225] " + PhoneModelImport.Apply());
                if (only != "calls") CaptureOverDesk();
                if (only == "desk") return;
                if (surveySizes == null && string.IsNullOrEmpty(System.Environment.GetEnvironmentVariable("PSX_PHONE_SIZES")))
                    surveySizes = PhoneSizes.Where(z => z.name == "43" || z.name == "phone").ToArray();   // (the narrow one and the low one)
                CapturePhone("phone1225", null);
            }
            catch (System.Exception e) { Debug.LogError("[phone1225] THREW " + (e.InnerException ?? e)); }
            finally { PhoneLine.On = was; surveySizes = sizesWas; }
        }

        static void CaptureOverDesk()
        {
            string outDir = System.IO.Path.Combine(ShotsRoot, "phone1225");
            System.IO.Directory.CreateDirectory(outDir);
            var log = new StringBuilder();
            int heard = 0, pics = 0;
            void Hear(string msg, string stack, LogType type)
            {
                if (msg.Contains("FAIL") || msg.Contains("NO STAGE") || type == LogType.Exception || type == LogType.Error) { heard++; log.AppendLine("  ! " + msg.Split('\n')[0]); }
            }
            Application.logMessageReceived += Hear;
            bool menuWas = HomeMenu.On, onlineWas = LifeHomeScreen.PcOnline, modelWas = PcModel.On, stageWas = PcModel.EditStage, layoutWas = PcModel.LayoutOnly, talkWas = ShopTalk.On;
            var shapes = new[] { ("his", 2572, 1447), ("43", 1600, 1200), ("phone", 2400, 1080), ("4k", 3840, 2160) };
            (string, object)[] Event(string id) => F(("pcView", "site"), ("pcPlace", "event:" + id), ("pcFromBoard", true));
            try
            {
                HomeMenu.On = true; ShopTalk.On = true;
                LifeHomeScreen.PcOnline = true;
                LifeState Career()
                {
                    var s = PcModelCareer();
                    s.money = 4200; s.racingRep = 60f; s.streetRep = 30f; s.mechSkill = 45f;
                    Duty.lastNotice = null; Places.lastHeard = null;
                    ShopTalk.Ringing = null;
                    LifeSimManager.Save();
                    return s;
                }
                foreach (var size in shapes)
                {
                    bool most = size.Item1 != "4k";
                    // ---- SIGN UP, from the page to the page ----
                    var s = Career();
                    var ev = Events.ById("rookie");
                    PcModelShots.ShootOver(outDir, size, Event("rookie"), (screen, pic) =>
                    {
                        Texture2D before = pic("1_event_page"); pics++;
                        string no = PhoneLine.Ring("event:rookie", PhoneLine.AboutEvent, "rookie");
                        if (no != null) { Fail(size.Item1 + " SIGN UP does not call: " + no); return; }
                        void Step(PhoneStep to) { PhoneLine.To(to); OverDo(screen, "OverTick"); }
                        if (most) { pic("2_picked_up"); pics++; }
                        Step(PhoneStep.Dial);
                        OverSet(screen, "overDialed", 5);
                        OverDo(screen, "OverLcd");
                        OverOf(screen).Key('0');
                        pic("3_dialing"); pics++;
                        Step(PhoneStep.Tone);
                        if (most) { pic("4_ringing_there"); pics++; }
                        Step(PhoneStep.Talk);
                        var t = OverGet(screen, "talk") as Talk;
                        if (t == null || t.node != "ev.hello") { Fail(size.Item1 + " the organizer does not pick up: " + (t == null ? "no talk" : t.node)); return; }
                        pic("5_organizer"); pics++;   // (the picture first: it puts the canvas at the window's size)
                        TalkOverlaps(screen, size.Item1 + " sign up");
                        t.Choose(t.Answers()[0]);
                        OverDo(screen, "OverDraw");
                        pic("6_the_fee"); pics++;
                        TalkOverlaps(screen, size.Item1 + " the fee");
                        if (t.Answers()[0].key != "ev.pay") Fail("the plain SIGN ME UP is not the first answer of the fee");
                        // not today: hang up, and the page must be the one that was there
                        PhoneLine.HangUp();
                        Texture2D after = pic("7_hung_up"); pics++;
                        if (OverOf(screen) != null) Fail(size.Item1 + " the phone is still up after HANG UP");
                        int off = 0;
                        var a = before.GetPixels32(); var b = after.GetPixels32();
                        for (int i = 0; i < a.Length; i++) if (Mathf.Abs(a[i].r - b[i].r) > 6 || Mathf.Abs(a[i].g - b[i].g) > 6 || Mathf.Abs(a[i].b - b[i].b) > 6) off++;
                        log.AppendLine("  " + size.Item1 + ": the page after HANG UP differs from the page before in " + off + " of " + a.Length + " pixels");
                        if (off > a.Length / 2000) Fail(size.Item1 + " HANG UP did not come back to the same picture (" + off + " pixels differ)");
                        // ... and again, all the way
                        PhoneLine.Ring("event:rookie", PhoneLine.AboutEvent, "rookie");
                        Step(PhoneStep.Talk);
                        t = OverGet(screen, "talk") as Talk;
                        int had = s.money;
                        t.Choose(t.Answers()[0]);
                        t.Choose(t.Answers()[0]);
                        OverDo(screen, "OverDraw");
                        if (Events.ActiveEntry(s, ev) == null || had - s.money != ev.fee) Fail(size.Item1 + " he is not signed up, or paid " + (had - s.money));
                        pic("8_signed_up"); pics++;
                        PhoneLine.HangUp();
                        pic("9_page_after"); pics++;
                    });

                    // ---- a street event that does not know him ----
                    if (most)
                    {
                        s = Career();
                        var street = Events.All.Where(e => e.street && e.repNeed > 0).OrderBy(e => e.repNeed).First();
                        s.streetRep = street.repNeed * 0.7f;
                        Events.Hear(s, street, "preview");
                        Duty.lastNotice = null; Places.lastHeard = null;
                        LifeSimManager.Save();
                        PcModelShots.ShootOver(outDir, size, Event(street.id), (screen, pic) =>
                        {
                            pic("20_street_page"); pics++;
                            PhoneLine.Ring("event:" + street.id, PhoneLine.AboutEvent, street.id);
                            PhoneLine.To(PhoneStep.Talk);
                            OverDo(screen, "OverTick");
                            pic("21_street_who"); pics++;
                            TalkOverlaps(screen, size.Item1 + " the street");
                            PhoneLine.HangUp();
                        });
                    }

                    // ---- a shop rings over the page; picked up: the estimate and its work order ----
                    s = Career();
                    var car = s.ActiveCar;
                    foreach (var id in new[] { "ball_joint", "alternator" }) { var f = FaultCatalog.MakeById(id, "jpn"); if (f != null) { f.hidden = false; car.faults.Add(f); } }
                    s.money += HomeCalls.TowFee;
                    HomeCalls.Tow(s, car, "mechanic");
                    var c = ShopTalk.StartLook(s, car, Places.ById("mechanic"), false);
                    ShopTalk.Look(s, c);
                    c.priced = true;
                    var m = new PhoneMessage { place = "mechanic", carId = car.id, kind = ShopTalk.MsgEstimate, ord = Duty.NowOrd(s) };
                    ShopTalk.Book(s).messages.Add(m);
                    Duty.lastNotice = null; Places.lastHeard = null;
                    LifeSimManager.Save();
                    PcModelShots.ShootOver(outDir, size, F(("pcView", "site"), ("pcPlace", "junkyard")), (screen, pic) =>
                    {
                        ShopTalk.Ringing = m;
                        OverBellNow(screen, size.Item1);
                        pic("10_it_rings"); pics++;
                        PhoneLine.Answer();
                        PhoneLine.To(PhoneStep.Talk);
                        OverDo(screen, "OverTick");
                        var t = OverGet(screen, "talk") as Talk;
                        if (t == null || t.car != car) Fail(size.Item1 + " picked up: not the shop's call");
                        pic("11_estimate"); pics++;
                        TalkOverlaps(screen, size.Item1 + " the estimate");
                        PhoneLine.HangUp();
                    });

                    // ---- the numbers, over the desktop ----
                    if (most)
                    {
                        ShopTalk.Ringing = null;
                        PcModelShots.ShootOver(outDir, size, F(("pcView", "desktop")), (screen, pic) =>
                        {
                            OverPut(screen, size.Item1 + " numbers", F(("phonePlace", "")));
                            pic("12_numbers"); pics++;
                            TalkOverlaps(screen, size.Item1 + " the numbers");
                            PhoneLine.HangUp();
                        });
                    }
                }
                // ---- the handsets, close ----
                foreach (var (force, name) in new[] { (0, "as_found"), (2, "plain") })
                {
                    PhoneHandset.Force = force;
                    PcModelShots.ShootOver(outDir, ("close", 1600, 2400), F(("pcView", "desktop")), (screen, pic) =>
                    {
                        OverPut(screen, "close", F(("phonePlace", "")));
                        var o = OverOf(screen);
                        log.AppendLine("  the handset (" + name + "): " + o.Handset.Model);
                        o.SaveHandset(System.IO.Path.Combine(outDir, "handset_" + name + ".png"));
                        PhoneLine.HangUp();
                    });
                }
            }
            catch (System.Exception e) { Fail("THREW " + (e.InnerException ?? e)); }
            finally
            {
                PhoneHandset.Force = 0;
                Application.logMessageReceived -= Hear;
                HomeMenu.On = menuWas; ShopTalk.On = talkWas; LifeHomeScreen.PcOnline = onlineWas;
                PcModel.On = modelWas; PcModel.EditStage = stageWas; PcModel.LayoutOnly = layoutWas;
                ShopTalk.Ringing = null;
                MenuKit.ScreenSizeOverride = Vector2.zero;
                RaceHandoff.ClearAll();
                Duty.lastNotice = null; Places.lastHeard = null;
                log.Insert(0, "CALLS OVER THE COMPUTER: " + pics + " pictures, " + heard + " complaints\n");
                log.AppendLine("DONE");
                string root = System.IO.Directory.GetParent(Application.dataPath).FullName;
                System.IO.File.WriteAllText(System.IO.Path.Combine(shotsRoot ?? root, "PSXRacing_phone1225_desk.txt"), log.ToString());
                Debug.Log(log.ToString());
            }
        }
    }
}
