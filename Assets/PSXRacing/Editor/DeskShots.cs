using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;
using PSXRacing.Devices;
using PSXRacing.LifeSim;
using PSXRacing.Props;
using Debug = UnityEngine.Debug;
using Object = UnityEngine.Object;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// THE HOME PC'S DESKTOP (desktop-1224), pictured outside play mode: every page of it on the modelled CRT and filling the
    /// window (wide and phone), on a career of its own (LifeSimManager.UseScratchSave: the player's save is never read or
    /// written). Each picture is measured as well: a text outside its window, cut, shortened or printed over another, a
    /// control outside its window or over another, a window off the desk, type under 17 units, a control the pad's cursor
    /// cannot be on.
    ///   PSX_DESKSHOTS_OUT = folder   PSX_DESKSHOTS_ONLY = "tracks,desk" (parts of the labels; "=map" is that label alone)
    ///   PSX_DESKSHOTS_MOST = the size that gets every page of the modelled PC (crt4k)
    ///   PSX_DESKSHOTS_PLAY = 1: then DeskPlayCheck, in the same run   PSX_DESKSHOTS_SPARES = 1: SparesPreview as well (PSX_SPARES_OUT = folder)
    ///   PSX_DESKSHOTS_PHONE = 1: HomePcPreview.CapturePhoneOver as well (PSX_PHONE_ONLY, PSX_PHONE_SIZES as there)
    ///   -executeMethod PSXRacing.EditorTools.DeskShots.Run   (no -quit)
    /// </summary>
    public static class DeskShots
    {
        const BindingFlags Inst = BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance;
        internal static string Env(string k, string d) { var v = Environment.GetEnvironmentVariable(k); return string.IsNullOrEmpty(v) ? d : v; }
        internal static string OutDir => Env("PSX_DESKSHOTS_OUT", Path.Combine(Path.GetDirectoryName(Application.dataPath), "Screenshots", "desk"));
        static readonly StringBuilder report = new StringBuilder();
        internal static int faults;
        internal static void Say(string s) { report.AppendLine(s); Debug.Log("[Desk] " + s); File.WriteAllText(Path.Combine(OutDir, "desk.txt"), report.ToString()); }
        internal static void Fault(string s) { faults++; Say("  FAULT " + s); }

        static void Set(object o, string name, object value)
        {
            var f = o.GetType().GetField(name, Inst);
            if (f == null) Fault("no field " + name); else f.SetValue(o, value);
        }

        /// <summary>A window opened before the page is built: its key and what its page shows.</summary>
        static void Window(LifeHomeScreen s, string key, string view, string place, int born, bool max = false, int carShow = -1)
        {
            var t = typeof(LifeHomeScreen).GetNestedType("PcWin", BindingFlags.NonPublic);
            var w = Activator.CreateInstance(t, true);
            void F(string n, object v) => t.GetField(n, Inst).SetValue(w, v);
            F("key", key); F("view", view); F("place", place); F("born", born); F("max", max); F("carShow", carShow);
            ((IList)typeof(LifeHomeScreen).GetField("pcWins", Inst).GetValue(s)).Add(w);
        }

        sealed class Page
        {
            public string label;
            public Action<LifeHomeScreen> set;
            public bool night, offline, boots, lean, ring, away, house;
            public string pick;
            public Action<LifeState> before;
        }

        static List<Page> Pages()
        {
            var list = new List<Page>();
            void P(string label, Action<LifeHomeScreen> set, bool night = false, bool offline = false, Action<LifeState> before = null) =>
                list.Add(new Page { label = label, set = set, night = night, offline = offline, before = before });
            Action<LifeHomeScreen> Own(string key) => s => { Set(s, "pcView", "win"); Set(s, "pcWinKey", key); };
            Action<LifeHomeScreen> Site(string id, int car = -1) => s => { Set(s, "pcView", "site"); Set(s, "pcPlace", id); if (car >= 0) Set(s, "pcCarShow", car); };
            Action<LifeHomeScreen> Track(string id, int way = 0) => s =>
            {
                int i = TrackCatalog.IndexOf(id);
                typeof(LifeHomeScreen).GetMethod("TrkSeek", Inst).Invoke(s, new object[] { i });
                Set(s, "trkWay", way);
                Set(s, "pcView", "win"); Set(s, "pcWinKey", "trk:list");
            };
            P("desk", s => Set(s, "pcView", "desktop"));
            P("start", s => { Set(s, "pcView", "desktop"); Set(s, "pcStart", true); });
            P("dial", s => { Set(s, "pcView", "map"); Set(s, "pcDialStep", 1); }, offline: true);
            P("tracks_mountain", Track("BlueRidge"));
            P("tracks_sprint", Track("LittleSwitzerland"));
            P("tracks_city", Track("UptownLoop"));
            P("tracks_deck", s => { for (int i = 0; i < TrackCatalog.Count; i++) if (TrackCatalog.Offered(i) && TrackCatalog.At(i).IsDeckRun) { Track(TrackCatalog.At(i).id)(s); return; } });
            P("tracks_booked", Track("ChimneyRock"), before: s => LifeRules.Book(s, s.day, s.slotIndex, TrackCatalog.IndexOf("LakeLure"), false, -1, -1));
            P("tracks_dark", Track("LakeLure"), night: true);
            if (DragVisit.InMenu)   // the drag strip (dragvisit-1226): its slip free, with a time, booked, at night; its page behind the mark on the map
            {
                Action<LifeHomeScreen> strip = s => { typeof(LifeHomeScreen).GetMethod("TrkSeek", Inst).Invoke(s, new object[] { TrackCatalog.StripIndex }); Set(s, "pcView", "win"); Set(s, "pcWinKey", "trk:list"); };
                Action<LifeState> timed = s => { s.dragBestMs = 14862; s.dragBestMph10 = 933; s.dragBestDay = s.day; string l = ""; foreach (var c in CarCatalog.All) if (c != null && c.name != null && c.name.Length > l.Length) l = c.name; s.dragBestCar = l; };
                P("strip_tracks", strip);
                P("strip_tracks_best", strip, before: timed);
                P("strip_tracks_dark", strip, night: true, before: timed);
                P("strip_tracks_booked", strip, before: s => LifeRules.Book(s, s.day, s.slotIndex, TrackCatalog.IndexOf("LakeLure"), false, -1, -1));
                // (dragrain-1230) shut: a block of the calendar in which it rains
                Action<LifeState> rain = s => { for (int d = s.day; d < s.day + 200; d++) for (int k = 1; k < 5; k++) if (DragWeather.At(d, TimeOfDay.ForSlot(k, d)) == DragWeather.Shut.Rain) { s.day = d; s.slotIndex = k; return; } };
                P("strip_tracks_rain", strip, before: rain);
                P("strip_site_rain", Site(DragVisit.PlaceId), before: rain);
                P("strip_map_rain", s => Set(s, "pcView", "map"), before: rain);
                P("strip_site", Site(DragVisit.PlaceId));
                P("strip_site_best", Site(DragVisit.PlaceId), before: timed);
                P("strip_site_booked", Site(DragVisit.PlaceId), night: true, before: s => LifeRules.Book(s, s.day, s.slotIndex, TrackCatalog.IndexOf("LakeLure"), false, -1, -1));
            }
            P("mine", Own("mine"));
            P("mine_dark", Own("mine"), night: true);
            P("bin", Own("bin"));
            P("sheet_ranks", s => { Sheet(s, 0); });
            P("sheet_map", s => { Sheet(s, 1); });
            P("map", s => Set(s, "pcView", "map"));
            P("board", Site(Places.BoardId));
            P("event", Site("event:rookie"));
            P("ranks", s => Set(s, "pcView", "ranks"));
            P("dealer", Site("dealer"));
            P("dealer_car", Site("dealer", 0));
            P("herald", Site("herald"));
            foreach (string id in new[] { "junkyard", "mechanic", "paint", "tow", "taxi", "insurer", "club:japanese" }) P("site_" + id.Replace(":", "_"), Site(id));
            P("two", s =>
            {
                Window(s, "map", "map", "", 1); Set(s, "pcBorn", 1);
                Set(s, "pcView", "win"); Set(s, "pcWinKey", "mine");
            });
            P("many", s =>
            {
                Window(s, "map", "map", "", 1); Window(s, "site:dealer", "site", "dealer", 2); Window(s, "site:junkyard", "site", "junkyard", 3); Window(s, "bin", "win", "", 4);
                Set(s, "pcBorn", 4);
                Set(s, "pcView", "win"); Set(s, "pcWinKey", "mine");
            });
            P("many_full", s =>
            {
                Window(s, "map", "map", "", 1); Window(s, "site:dealer", "site", "dealer", 2, false, 0); Window(s, "site:junkyard", "site", "junkyard", 3); Window(s, "bin", "win", "", 4);
                Window(s, "ranks", "ranks", "", 5); Window(s, "site:" + Places.BoardId, "site", Places.BoardId, 6); Window(s, "mine", "win", "", 7);
                Set(s, "pcBorn", 7);
                Set(s, "pcView", "site"); Set(s, "pcPlace", "mechanic");
            });
            P("note_open", s =>
            {
                Window(s, "site:dealer", "site", "dealer", 1); Set(s, "pcBorn", 1); Set(s, "pcView", "win"); Set(s, "pcWinKey", "mine"); Set(s, "pcNoteUp", 2);
                ((List<string>)typeof(LifeHomeScreen).GetField("pcNotes", Inst).GetValue(s)).Add("MAIL - LANDLORD: the rent is due Friday. Pay it at the house, at the desk, before the end of the week.");
            });
            if (DeskSet.On)   // desk144-1225: the one web program, its address list, the boot screen's two pictures
            {
                P("desk_dark", s => Set(s, "pcView", "desktop"), night: true);
                P("web", s => Set(s, "pcView", "web"));
                P("web_dark", s => Set(s, "pcView", "web"), night: true);
                Action<LifeHomeScreen> List(string id, int page = 0) => s => { Set(s, "pcView", "site"); Set(s, "pcPlace", id); Set(s, "pcAddrOpen", true); Set(s, "pcAddrPage", page); Set(s, "pcAddrKey", "site:" + id + "|" + id); };
                P("addr", List("dealer"), before: s => s.pcVisited = new List<string> { "event:rookie", "ranks", "junkyard", "map", "herald" });
                P("addr_dark", List("mechanic"), night: true);
                // the desk he leans back to; the phone ringing, and taken out of its base; the mail
                list.Add(new Page { label = "lean", set = s => Set(s, "pcView", "desktop"), lean = true });
                foreach (string p in new[] { "pc", "mail", "phone" }) list.Add(new Page { label = "lean_pick_" + p, set = s => Set(s, "pcView", "desktop"), lean = true, pick = p });
                list.Add(new Page { label = "lean_ring", set = s => Set(s, "pcView", "desktop"), lean = true, ring = true });
                list.Add(new Page { label = "lean_away", set = s => Set(s, "pcView", "desktop"), lean = true, away = true });
                list.Add(new Page { label = "lean_empty", set = s => Set(s, "pcView", "desktop"), lean = true, before = s => { s.mail.Clear(); s.prints.Clear(); } });
                list.Add(new Page { label = "close_ring", set = s => Set(s, "pcView", "map"), ring = true });
                void Mail(string label, Func<MailItem, bool> which, Action<LifeState> before = null) => list.Add(new Page { label = label, house = true, before = before, set = s =>
                {
                    Set(s, "tab", "mail"); Set(s, "mailFrom", "computer");
                    if (which != null) Set(s, "mailOpen", HomeMail.All(LifeSimManager.State).Find(m => which(m)));
                } });
                Mail("mail", null);
                for (int k = 0; k < 6; k++) { int kind = k; Mail("mail_" + (HomeMail.Kind)k, m => (int)HomeMail.KindOf(m) == kind); }
                Mail("mail_long", m => m.body.Length > 400);
                Mail("mail_none", null, s => { s.mail.Clear(); s.day = 3; });
                foreach (int part in new[] { 0, 1 }) { int at = part; list.Add(new Page { label = part == 0 ? "boot_check" : "boot_door", set = s => Set(s, "pcBootPart", at), boots = true }); }
            }
            if (RaceFootage.Up) foreach (var f in FootageShots.Pages()) list.Add(new Page { label = f.label, set = f.set, night = f.night, before = f.before, house = f.label == "footstore" });   // footage144-1225
            if (Dyno.Up) foreach (var f in DynoShots.Pages()) list.Add(new Page { label = f.label, set = f.set, night = f.night, before = f.before, house = f.house });   // dyno-1226
            P("map_full_size", s => { Window(s, "map", "map", "", 1, true); Set(s, "pcBorn", 1); Set(s, "pcView", "map"); });
            return list;
        }

        static void Sheet(LifeHomeScreen s, int at)
        {
            var list = (List<Printout>)typeof(LifeHomeScreen).GetField("pcSheets", Inst).GetValue(s);
            list.Clear();
            foreach (var p in LifeSimManager.State.prints) list.Add(p);
            Set(s, "pcView", "win"); Set(s, "pcWinKey", "sheet:" + at);
        }

        /// <summary>A career with something on every page: printed sheets, thrown sheets.</summary>
        internal static LifeState Career()
        {
            var s = HomePcPreview.PcModelCareer();
            s.prints = new List<Printout>();
            s.binned = new List<Printout>();
            // (the sheets as the game prints them: this week's ladder, the maps of the longest-named event's races)
            var ev = Events.ById("rookie");
            foreach (var e in Events.All) if (!e.street && e.races.Length > 1 && e.name.Length > ev.name.Length) ev = e;
            var host = new GameObject("DeskPrinter");
            var lh = host.AddComponent<LifeHomeScreen>();
            var args = new object[] { "ladder", null };
            var lines = (List<string>)typeof(LifeHomeScreen).GetMethod("RankLines", Inst | BindingFlags.Static).Invoke(lh, args);
            string week = (string)typeof(LifeHomeScreen).GetMethod("WeekLine", Inst | BindingFlags.Static).Invoke(lh, null);
            Object.DestroyImmediate(host);
            Printout Rank() => new Printout { kind = "rank", title = args[1] + "  -  " + week, day = s.day, lines = lines };
            Printout Map(int r) => new Printout { kind = "map", title = ev.name + "  -  RACE " + (r + 1) + " OF " + ev.races.Length, day = s.day, ev = ev.id, edition = Events.ShownEdition(s, ev), race = r };
            s.prints.Add(Rank());
            for (int r = 0; r < ev.races.Length && r < 6; r++) s.prints.Add(Map(r));
            s.binned.Add(Map(ev.races.Length - 1));
            s.binned.Add(Rank());
            if (DeskSet.On) Letters(s);
            LifeSimManager.Save();
            return s;
        }

        /// <summary>A letter of every kind, as the game writes them, and one as long as they get.</summary>
        static void Letters(LifeState s)
        {
            s.mail.Clear();
            void L(int ago, string subject, string body, bool read = false) => s.mail.Add(new MailItem { day = Mathf.Max(1, s.day - ago), subject = subject, body = body, read = read });
            string longest = Clubs.All[0].name;
            foreach (var c in Clubs.All) if (c.name.Length > longest.Length) longest = c.name;
            L(9, "WELCOME TO THE " + longest, "You are in. Meets are on the calendar. Come to one a month or the club gives your place away.", true);
            L(6, "TONY'S: A STRIKE", "You did not come in for your shift. That is one strike. At three you are out of a job.", true);
            L(5, "TRACK TIMES: YOU WERE BEATEN", "Somebody was quicker than you at the mountain road this month. The board has the time and the car.", true);
            L(3, "AN INVITATION: " + longest, "We saw your car at the last meet. Call us if you want to join. The dues are paid each month.");
            L(2, "YOUR SPOT WAS CALLED OUT", "Somebody under you on the list wants your place. Race them within the week, or the place is theirs.");
            L(1, "OFFER FOR YOUR CAR", string.Join("\n\n", new[] { "I saw your car in the paper and I would like to come and look at it.", "I can pay in cash and I can take it away the same day. I do not mind a dent or a scratch. I do mind a car that was in a flood, so tell me now if it was.", "My price is what the paper says less what the tires cost, because the ones on it are nearly through. If that is no good for you, then call me and we will talk about it, but I will not go up by much.", "I work nights, so the best time to reach me is the afternoon." }));
            L(0, "TONY'S: NEW HOURS", "Your hours have changed. Look at the calendar before you come in.");
            HomeMail.Arrive(s);
            if (HomeMail.All(s).FindIndex(m => HomeMail.KindOf(m) == HomeMail.Kind.Bill) < 0) L(0, "BILL: RENT, January", "Rent for the house, January.\n\nAmount due: $450\nDue date: Sat Jan 1\n\nIt is taken from your money on that day with the other bills.");
        }

        static readonly string[] Everywhere = { "desk", "lean", "close_ring", "two", "many", "tracks_mountain", "addr", "boot_door", "strip_tracks", "strip_tracks_rain", "strip_site_rain", "strip_map_rain", "strip_tracks_best", "strip_tracks_booked", "strip_site", "strip_site_best", "dyno_two", "dyno_sheet" }, Often = { "lean_ring", "lean_away", "web", "boot_check", "foot_folder", "foot_cds", "herald", "site_junkyard", "dealer", "map" };

        /// <summary>The pictures looked at first are taken first (a run can be cut short).</summary>
        static List<Page> FirstThings(List<Page> all)
        {
            var list = new List<Page>();
            foreach (string k in Everywhere) list.AddRange(all.FindAll(p => p.label == k));
            foreach (string k in Often) list.AddRange(all.FindAll(p => p.label == k));
            foreach (var p in all) if (!list.Contains(p)) list.Add(p);
            return list;
        }

        /// <summary>The two parts of the self test that this round touches (a LAB row, two fields in the save), in the same run.</summary>
        static void SelfTests()
        {
            foreach (var (name, run, file) in new (string, Action, string)[] {
                ("LAB", LifeSimSelfTest.RunLab, "PSXRacing_selftest_lab.txt"), ("SAVE SAFETY", LifeSimSelfTest.RunSaveSafety, "PSXRacing_selftest_savesafety.txt") })
            {
                try
                {
                    run();
                    string path = Path.Combine(Application.dataPath, "../" + file);
                    var lines = File.ReadAllLines(path);
                    Say("SELF TEST " + name + ": " + (lines.Length > 0 ? Array.FindLast(lines, l => l.Trim().Length > 0) : "wrote nothing"));
                    foreach (var l in lines) if (l.Contains("FAIL") && !l.Contains("SELF-TEST") && !l.TrimStart().StartsWith("ok")) Fault("self test " + name + ": " + l.Trim());
                }
                catch (Exception e) { Fault("self test " + name + " THREW " + e); }
            }
        }

        /// <summary>Called from another tool (HomePcPreview.CaptureSurvey): the editor stays.</summary>
        internal static bool stay;

        public static void Run()
        {
            faults = 0;
            Directory.CreateDirectory(OutDir);
            foreach (var f in Directory.GetFiles(OutDir, "*.png")) File.Delete(f);
            if (Env("PSX_DESKSHOTS_SELF", Env("PSX_DESKSHOTS_PLAY", "0")) == "1") SelfTests();
            LifeSimManager.UseScratchSave("DeskShots");
            bool home = HomeMenu.On, online = LifeHomeScreen.PcOnline, night = LifeHomeScreen.PcNight, pics = DealerPics.On, model = PcModel.On, stage = PcModel.EditStage, only = PcModel.LayoutOnly,
                 desk = PcWindows.On;
            string pick = Env("PSX_DESKSHOTS_ONLY", ""), sizes = Env("PSX_DESKSHOTS_SIZES", "");
            try
            {
                HomeMenu.On = true; DealerPics.On = true; PcWindows.On = true;
                Say("DESK " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "  " + SystemInfo.graphicsDeviceName + "  save key " + LifeSimManager.SaveKey);
                Career();
                string clean = JsonUtility.ToJson(LifeSimManager.State);
                foreach (var pg in FirstThings(Pages()))
                {
                    if (pick.Length > 0 && !Array.Exists(pick.Split(','), k => k.StartsWith("=") ? pg.label == k.Substring(1) : pg.label.Contains(k))) continue;
                    foreach (var (name, w, h, crt) in new[] { ("crt2572", 2572, 1447, true), ("crt720", 1280, 720, true), ("crt4k", 3840, 2160, true), ("crt1080", 1920, 1080, true), ("crtphone", 2400, 1080, true), ("crttablet", 1440, 1080, true), ("wide1080", 1920, 1080, false), ("phone", 2400, 1080, false), ("tablet", 1440, 1080, false) })
                    {
                        if (sizes.Length > 0 && Array.IndexOf(sizes.Split(','), name) < 0) continue;
                        if (pg.house && crt || (pg.lean || pg.ring) && !crt || !crt && name == "tablet" && !pg.house) continue;   // (the mail is a page of the house; the desk is there on the modelled PC only)
                        // (the modelled PC at the other two window sizes shows the same page: once a kind is enough)
                        if (crt && name != Env("PSX_DESKSHOTS_MOST", "crt4k") && Array.IndexOf(Everywhere, pg.label) < 0 && !(name == "crt2572" && Array.IndexOf(Often, pg.label) >= 0)) continue;
                        JsonUtility.FromJsonOverwrite(clean, LifeSimManager.State);
                        pg.before?.Invoke(LifeSimManager.State);
                        LifeHomeScreen.PcOnline = !pg.offline;
                        LifeHomeScreen.PcNight = pg.night;
                        DeskSet.Boots = pg.boots;
                        Say(pg.label + " " + name);
                        try { One(pg, name, w, h, crt); }
                        catch (Exception e) { Fault(pg.label + " " + name + " THREW " + (e.InnerException ?? e)); }
                        MenuKit.ScreenSizeOverride = Vector2.zero;
                    }
                }
                Say(faults == 0 ? "NO FAULTS" : faults + " FAULTS");
            }
            catch (Exception e) { Fault("RUN THREW " + e); }
            finally
            {
                HomeMenu.On = home; LifeHomeScreen.PcOnline = online; LifeHomeScreen.PcNight = night; DealerPics.On = pics; PcModel.On = model; PcModel.EditStage = stage; PcModel.LayoutOnly = only;
                PcWindows.On = desk; DeskSet.Boots = false;
                MenuKit.ScreenSizeOverride = Vector2.zero;
                FootageShots.Done();
            }
            if (Env("PSX_DESKSHOTS_SPARES", "0") == "1")   // the wreck page and the shelf pages too, in the same start of the editor (their own save key)
            {
                try { SparesPreview.Capture(); Say("SPARES PAGES: " + LifeHomePreview.clipCount + " cut texts  " + DateTime.Now.ToString("HH:mm:ss")); if (LifeHomePreview.clipCount > 0) Fault("spares pages: cut texts, see the log"); }
                catch (Exception e) { Fault("spares pages THREW " + e); }
                LifeSimManager.UseScratchSave("DeskShots");
            }
            if (Env("PSX_DESKSHOTS_PHONE", "0") == "1")   // the calls over the pages, in the same start (its own report: PSXRacing_phone1225*.txt)
            {
                try { HomePcPreview.CapturePhoneOver(); Say("CALLS OVER THE PAGES: see PSXRacing_phone1225.txt  " + DateTime.Now.ToString("HH:mm:ss")); }
                catch (Exception e) { Fault("calls over the pages THREW " + e); }
                LifeSimManager.UseScratchSave("DeskShots");
            }
            if (Env("PSX_DESKSHOTS_PLAY", "0") == "1") { DeskPlayCheck.Begin(); return; }
            Say("DONE " + DateTime.Now.ToString("HH:mm:ss"));
            if (!stay) EditorApplication.Exit(faults == 0 ? 0 : 1);
        }

        /// <summary>The things on the desk: each to be picked, its name whole, on the window and over no other name; the phone whole beside the monitor in a wide window, else its small key.</summary>
        static void SpotCheck(DeviceStage stage, Page pg, string where, int w, int h)
        {
            if (!DeskSet.On) return;
            if (stage.Room == null || !stage.Room.Set) { Fault(where + ": the desk has none of its things"); return; }
            var root = (RectTransform)stage.Chrome.transform;
            Canvas.ForceUpdateCanvases();
            var names = new List<(string id, Rect box)>();
            string said = "";
            foreach (string id in new[] { "pc", "printer", "mail", "phone", "cds" })
            {
                var b = root.Find("Btn_desk_" + id);
                var plate = root.Find("DeskName_" + id);
                bool there = b != null && b.gameObject.activeSelf;
                if (!there) { if (pg.lean) Fault(where + ": " + id + " cannot be picked"); continue; }
                var r = In(root, (RectTransform)b);
                said += "  " + id + " " + R(r);
                if (!Inside(r, root.rect, 0.5f)) Fault(where + ": " + id + " leaves the window");
                if (!plate.gameObject.activeSelf) { if (pg.lean) Fault(where + ": " + id + " has no name"); continue; }
                var p = In(root, (RectTransform)plate);
                var word = plate.GetComponentInChildren<Text>();
                if (!Inside(p, root.rect, 0.5f)) Fault(where + ": the name of " + id + " leaves the window");
                if (!Glyphs(root, word, out var g) || !Inside(g, p, 0.5f)) Fault(where + ": the name of " + id + " leaves its plate: " + word.text);
                foreach (var (other, box) in names) if (box.Overlaps(p)) Fault(where + ": the names of " + id + " and " + other + " lie over each other");
                names.Add((id, p));
                if (!pg.lean || pg.ring) continue;
                // the picked one stands out for keys and controller: its sign amber, a frame round the thing
                var look = b.GetComponent<DeskSpot>();
                int Lines() { int n = 0; foreach (Transform c in b) if (c.name == "Line" && c.gameObject.activeSelf) n++; return n; }
                bool picked = pg.pick == id;
                look.OnSelect(null);
                if (plate.GetComponent<Image>().color != MenuKit.Accent || Lines() != 4) Fault(where + ": " + id + " does not show that it is picked");
                look.OnDeselect(null);
                if (plate.GetComponent<Image>().color == MenuKit.Accent || Lines() != 0) Fault(where + ": " + id + " looks picked and is not");
                if (picked) look.OnSelect(null);
            }
            if (pg.lean || pg.boots)
            {
                // no sign over a note, a poster, the calendar, the books, a disc's case, the mail's tag or the computer's screen
                float unit = h / MenuKit.DesignHeight;
                var read = new List<(string what, Rect box)>();
                foreach (var t in stage.Room.Readable())
                {
                    var m = t.GetComponent<MeshFilter>().sharedMesh.bounds;
                    Vector2 a = Vector2.positiveInfinity, z = Vector2.negativeInfinity;
                    for (int i = 0; i < 8; i++)
                    {
                        Vector2 q = stage.WorldToPixel(t.TransformPoint(m.center + Vector3.Scale(m.extents, new Vector3((i & 1) == 0 ? -1f : 1f, (i & 2) == 0 ? -1f : 1f, (i & 4) == 0 ? -1f : 1f)))) / unit + root.rect.min;
                        a = Vector2.Min(a, q); z = Vector2.Max(z, q);
                    }
                    read.Add((t.parent != null && t.name == "Card" ? t.parent.name : t.name, Rect.MinMaxRect(a.x, a.y, z.x, z.y)));
                }
                if (stage.PictureOnWindow(out _, out _, out Rect glass)) read.Add(("the screen", new Rect(glass.min / unit + root.rect.min, glass.size / unit)));
                foreach (var (id, p) in names) foreach (var (what, box) in read) if (box.Overlaps(p)) Fault(where + ": the name of " + id + " lies over " + what);
                foreach (var (what, box) in read) if (what == "WallCalendar" && !Inside(box, root.rect, 0.5f)) Fault(where + ": the calendar is cut by the window " + R(box));
                Say("        " + read.Count + " things to read");
            }
            bool key = root.Find("Btn_device_phone") != null && root.Find("Btn_device_phone").gameObject.activeSelf;
            Say("        " + (pg.lean ? "leaned back" : stage.Room.PhoneWhole ? "the phone is whole beside the monitor" : key ? "no room for the phone: its small key" : "no phone") + said);
            if (!pg.lean && !pg.boots && !stage.Room.PhoneWhole && !key) Fault(where + ": no way to the phone");
            if (!pg.lean && !pg.boots && h >= 1000 && w * 9 >= h * 16 && !stage.Room.PhoneWhole)   // (a small window keeps the letters' size and has the small key)
                Fault(where + ": the phone is not whole in a wide window");
        }

        static bool drawnOnce;

        static void One(Page pg, string name, int w, int h, bool crt)
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            MenuKit.ScreenSizeOverride = new Vector2(w, h);
            PcModel.On = crt; PcModel.EditStage = crt; PcModel.LayoutOnly = false;
            RetroPcDevice.FillRows = h > 1200 ? 1728 : 1152;   // (as a window of this height has it)
            Camera flat = null;
            var rt = new RenderTexture(w, h, 24, RenderTextureFormat.ARGB32) { antiAliasing = 1 };
            if (!crt)
            {
                flat = new GameObject("PreviewCam").AddComponent<Camera>();
                flat.clearFlags = CameraClearFlags.SolidColor;
                flat.backgroundColor = new Color(0.05f, 0.04f, 0.09f);
                flat.orthographic = true;
                flat.targetTexture = rt;
            }
            var screen = new GameObject("LifeHome").AddComponent<LifeHomeScreen>();
            Set(screen, "tab", "computer");
            pg.set(screen);
            if (pg.lean) Set(screen, "pcLean", true);
            typeof(LifeHomeScreen).GetMethod("Start", Inst).Invoke(screen, null);
            string file = Path.Combine(OutDir, pg.label + "_" + name + ".png");
            if (crt)
            {
                var stage = typeof(LifeHomeScreen).GetField("deviceStage", Inst).GetValue(screen) as DeviceStage;
                if (stage == null) { Fault("no stage"); return; }
                stage.Camera.targetTexture = rt;
                var chrome = stage.Chrome;
                if (chrome != null)
                {
                    foreach (var t in chrome.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = DeviceStage.Layer;
                    chrome.renderMode = RenderMode.ScreenSpaceCamera;
                    chrome.worldCamera = stage.Camera;
                    chrome.planeDistance = 0.05f;
                    var cs = chrome.GetComponent<CanvasScaler>();
                    if (cs != null) { cs.uiScaleMode = CanvasScaler.ScaleMode.ConstantPixelSize; cs.scaleFactor = h / MenuKit.DesignHeight; }
                }
                var ctl = stage.Device.Root.GetComponent<RetroPcControls>();
                foreach (string m in new[] { "Awake", "LateUpdate" }) ctl?.GetType().GetMethod(m, Inst)?.Invoke(ctl, null);
                Canvas.ForceUpdateCanvases();
                if (!Blind) foreach (var v in Object.FindObjectsByType<CarViewer>()) if (v != null && v.Studio) v.RenderNow();
                Check(screen, pg.label + " " + name);
                stage.Frame();
                if (pg.ring || pg.away) stage.Room?.Look(!pg.away, pg.ring);
                foreach (var d in Object.FindObjectsByType<DeskSpot>()) { d.call = pg.ring && d.name.EndsWith("phone"); if (pg.pick != null && d.name.EndsWith("_" + pg.pick)) d.OnSelect(null); else d.OnDeselect(null); }
                Physics.SyncTransforms();
                SpotCheck(stage, pg, pg.label + " " + name, w, h);
                if (pg.lean) { }
                else if (stage.PictureOnWindow(out float pw, out float ph, out Rect seen))
                {
                    var corner = stage.BackButtonOnWindow();
                    Say("        the picture " + pw.ToString("0") + " x " + ph.ToString("0") + " px of " + w + " x " + h + ", a unit is " + (ph / RetroPcDevice.FillUnitsH).ToString("0.00") + " px, the corner button " + corner.width.ToString("0") + " px wide");
                    if (seen.xMin < 0f || seen.yMin < 0f || seen.xMax > w || seen.yMax > h) Fault(pg.label + " " + name + ": the picture runs off the window " + seen);
                    if (corner.width > 1f && corner.Overlaps(seen)) Fault(pg.label + " " + name + ": the corner button stands on the picture " + corner + " / " + seen);
                }
                else
                {
                    string how = "";
                    foreach (var (side, at) in new (string, Func<float, Vector2>)[] { ("left", d => new Vector2(d, 0.5f)), ("right", d => new Vector2(1f - d, 0.5f)), ("bottom", d => new Vector2(0.5f, d)), ("top", d => new Vector2(0.5f, 1f - d)) })
                    {
                        float got = 1f; Vector2 px = default;
                        foreach (float d in new[] { 0f, 0.001f, 0.002f, 0.004f, 0.007f, 0.01f, 0.02f, 0.04f, 0.1f, 0.3f }) if (stage.UvToScreen(at(d), out px)) { got = d; break; }
                        how += "  " + side + " from " + got.ToString("0.000") + " at " + px;
                    }
                    Fault(pg.label + " " + name + ": the picture is not whole in view" + how);
                }
                // (PSX_ROOM_BARE=1: the room as before 12-25, without a block on each piece: the first picture of a run wears the poster everywhere)
                if (Env("PSX_ROOM_BARE", "0") == "1")
                    foreach (var r in Object.FindObjectsByType<MeshRenderer>())
                        if (r.sharedMaterial != null && r.sharedMaterial.name.StartsWith("PcRoom_") && r.sharedMaterial.GetTexture("_BaseMap") != null) r.SetPropertyBlock(null);
                if (!Blind) stage.RenderNow();
                Save(rt, file);
                if (!drawnOnce && !Blind)   // the first picture of a run beside the same one drawn again at once
                {
                    drawnOnce = true;
                    stage.RenderNow();
                    Save(rt, Path.Combine(OutDir, pg.label + "_" + name + "_again.png"));
                }
                if (name == "crt4k" && stage.Device.FeedCamera != null && stage.Device.FeedCamera.targetTexture != null)
                    Save(stage.Device.FeedCamera.targetTexture, Path.Combine(OutDir, pg.label + "_feed.png"));
                stage.Camera.targetTexture = null;
            }
            else
            {
                foreach (var c in Object.FindObjectsByType<Canvas>())
                {
                    if (c.renderMode != RenderMode.ScreenSpaceOverlay) continue;
                    c.renderMode = RenderMode.ScreenSpaceCamera;
                    c.worldCamera = flat;
                    c.planeDistance = 10f;
                    var cs = c.GetComponent<CanvasScaler>();
                    if (cs != null) { cs.uiScaleMode = CanvasScaler.ScaleMode.ConstantPixelSize; cs.scaleFactor = h / MenuKit.DesignHeight; }
                }
                Canvas.ForceUpdateCanvases();
                foreach (var c in Object.FindObjectsByType<Canvas>()) MenuKit.Resharpen(c);
                Canvas.ForceUpdateCanvases();
                if (!Blind) foreach (var v in Object.FindObjectsByType<CarViewer>()) if (v != null && v.Studio) v.RenderNow();
                Check(screen, pg.label + " " + name);
                if (!Blind) flat.Render();
                Save(rt, file);
                flat.targetTexture = null;
            }
            rt.Release();
            Object.DestroyImmediate(rt);
        }

        /// <summary>A run without a graphics card (-nographics) measures and plays; it draws nothing.</summary>
        internal static bool Blind => SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null;

        internal static void Save(RenderTexture rt, string path)
        {
            if (Blind) return;
            var prev = RenderTexture.active;
            RenderTexture.active = rt;
            var tex = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
            tex.Apply();
            RenderTexture.active = prev;
            File.WriteAllBytes(path, tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
        }

        // =================== the measures ===================

        internal static Rect In(RectTransform space, RectTransform rt)
        {
            var c = new Vector3[4];
            rt.GetWorldCorners(c);
            Vector2 a = space.InverseTransformPoint(c[0]), b = space.InverseTransformPoint(c[2]);
            return Rect.MinMaxRect(Mathf.Min(a.x, b.x), Mathf.Min(a.y, b.y), Mathf.Max(a.x, b.x), Mathf.Max(a.y, b.y));
        }

        internal static bool Glyphs(RectTransform space, Text t, out Rect box)
        {
            box = default;
            var gen = t.cachedTextGenerator;
            if (gen == null || gen.vertexCount == 0) return false;
            float upp = 1f / Mathf.Max(0.0001f, t.pixelsPerUnit);
            float x0 = float.MaxValue, x1 = float.MinValue, y0 = float.MaxValue, y1 = float.MinValue;
            var v = gen.verts;
            for (int i = 0; i < v.Count; i++)
            {
                if (i % 4 == 0 && i + 2 < v.Count && (v[i].position - v[i + 2].position).sqrMagnitude < 0.01f) { i += 3; continue; }   // a space
                Vector2 p = space.InverseTransformPoint(t.rectTransform.TransformPoint(v[i].position * upp));
                x0 = Mathf.Min(x0, p.x); x1 = Mathf.Max(x1, p.x); y0 = Mathf.Min(y0, p.y); y1 = Mathf.Max(y1, p.y);
            }
            if (x1 <= x0) return false;
            box = Rect.MinMaxRect(x0, y0, x1, y1);
            return true;
        }

        internal static bool Inside(Rect a, Rect b, float slack) => a.xMin >= b.xMin - slack && a.xMax <= b.xMax + slack && a.yMin >= b.yMin - slack && a.yMax <= b.yMax + slack;
        internal static string R(Rect r) => r.xMin.ToString("0") + "," + r.yMax.ToString("0") + " " + r.width.ToString("0") + "x" + r.height.ToString("0");

        internal static void Check(LifeHomeScreen screen, string where)
        {
            var body = (RectTransform)typeof(LifeHomeScreen).GetField("body", Inst).GetValue(screen);
            var desk = (Rect)typeof(LifeHomeScreen).GetField("pcDeskR", Inst).GetValue(screen);
            var deskBox = Rect.MinMaxRect(desk.x, desk.y - desk.height, desk.x + desk.width, desk.y);
            // (pcDeskR hangs from the body's top centre)
            var off = new Vector2(body.rect.center.x, body.rect.yMax);
            deskBox.position += off;
            var layers = new List<(RectTransform root, Rect frame)>();
            bool house = (string)typeof(LifeHomeScreen).GetField("tab", Inst).GetValue(screen) is "mail" or "videostore" or "prints" or "print" or "dyno" or "main" or "drive";   // (a page of the house: one sheet, no windows)
            var whole = (RectTransform)body.GetComponentInParent<Canvas>().rootCanvas.transform;
            if (house) layers.Add((whole, In(body, whole)));
            else foreach (Transform t in body)
            {
                if (!t.gameObject.activeInHierarchy) continue;
                string n = t.name;
                if (!n.StartsWith("PcWin_") && n != "PcDesk" && n != "PcStart" && n != "PcDial" && n != "PcNote" && n != "PcAddr" && n != "PcBoot") { if (t.GetComponentInChildren<Text>() != null) Fault(where + ": " + n + " stands on the desk outside every window"); continue; }
                Rect frame = deskBox;
                if (n == "PcBoot") { layers.Add(((RectTransform)t, body.rect)); continue; }
                var f = t.Find(n == "PcStart" ? "PcStartMenu" : n == "PcAddr" ? "PcAddrPanel" : "PcWindow");
                if (f != null) frame = In(body, (RectTransform)f);
                if (n != "PcDesk" && !Inside(frame, n == "PcStart" ? Grow(deskBox, 8f) : deskBox, 1.5f)) Fault(where + ": window " + n + " " + R(frame) + " leaves the desk " + R(deskBox));
                layers.Add(((RectTransform)t, frame));
            }
            // a notice that opened by itself lies over no window, icon or word of the desk; the canvas has no old box
            int noteUp = (int)typeof(LifeHomeScreen).GetField("pcNoteUp", Inst).GetValue(screen);
            foreach (var (root, frame) in layers)
            {
                if (root.name != "PcNote" || noteUp >= 2) continue;
                foreach (var (r2, f2) in layers) if (r2.name.StartsWith("PcWin_") && frame.Overlaps(f2)) Fault(where + ": the notice covers " + r2.name);
                foreach (var t in body.GetComponentsInChildren<Text>()) if (!t.transform.IsChildOf(root) && t.isActiveAndEnabled && Glyphs(body, t, out var g) && g.Overlaps(frame)) Fault(where + ": the notice covers \"" + t.text + "\"");
            }
            foreach (var b in body.GetComponentsInChildren<Button>()) if (b.name == "Btn_address" && b.GetComponentsInChildren<Text>().Length == 0) Fault(where + ": the address bar shows no address");
            if (!house && GameObject.Find("Toast") != null) Fault(where + ": the house's message box stands on the desk");
            for (int k = 0; k < layers.Count; k++)
            {
                var (root, frame) = layers[k];
                var boxes = new List<(Rect box, string text)>();
                foreach (var t in root.GetComponentsInChildren<Text>())
                {
                    if (!t.isActiveAndEnabled || string.IsNullOrWhiteSpace(t.text) || t.color.a < 0.05f) continue;
                    string s = t.text.Replace("\n", " ");
                    if (s.Length > 46) s = s.Substring(0, 46) + "~";
                    if (t.fontSize < 17) Fault(where + " " + root.name + ": type of " + t.fontSize + " units: \"" + s + "\"");
                    if (!Glyphs(body, t, out var box)) { Fault(where + " " + root.name + ": nothing drawn of \"" + s + "\""); continue; }
                    var mask = t.GetComponentInParent<RectMask2D>();
                    if (mask != null)   // a page cut into screens: what is on another screen is not looked at, what is cut through is a fault
                    {
                        var m = In(body, (RectTransform)mask.transform);
                        if (!box.Overlaps(m)) continue;
                        if (!Inside(box, m, 1.5f)) Fault(where + " " + root.name + ": \"" + s + "\" is cut by its page's edge");
                    }
                    if (!Inside(box, frame, root.name.StartsWith("PcWin_trk:") ? -3f : 1f)) Fault(where + " " + root.name + ": \"" + s + "\" " + R(box) + " leaves its window " + R(frame));   // (nor does it touch the frame)
                    for (var up = t.transform.parent; up != null && up != root; up = up.parent)   // print stays on its paper
                        if (up.name == "PrintSheet" && !Inside(box, In(body, (RectTransform)up), 1f)) Fault(where + " " + root.name + ": \"" + s + "\" runs off the printed sheet");
                    string plain = System.Text.RegularExpressions.Regex.Replace(t.text, "<[^>]+>", "").Replace("\n", "");
                    if (t.verticalOverflow == VerticalWrapMode.Truncate && t.cachedTextGenerator.characterCountVisible < plain.Length - 1) Fault(where + " " + root.name + ": CUT \"" + s + "\"");
                    if (plain.TrimEnd().EndsWith("…") || plain.TrimEnd().EndsWith("...")) Fault(where + " " + root.name + ": SHORTENED \"" + s + "\"");
                    boxes.Add((box, s));
                    foreach (var bt in root.GetComponentsInChildren<Button>())   // a title ends before its window's buttons
                        if ((bt.name.StartsWith("Btn_X") || bt.name == "Btn_min" || bt.name == "Btn_max") && !t.transform.IsChildOf(bt.transform) && box.Overlaps(In(body, (RectTransform)bt.transform)))
                            Fault(where + " " + root.name + ": \"" + s + "\" runs under " + bt.name);
                    // its button or its box holds it
                    var b = t.GetComponentInParent<Selectable>();
                    if (b != null && b.transform != root && !Inside(box, In(body, (RectTransform)b.transform), 2f)) Fault(where + " " + root.name + ": \"" + s + "\" stands out of " + b.name);
                    // a side window of a program is meant to be read with the others: nothing of it may lie under them
                    if (root.name.StartsWith("PcWin_trk:"))
                        for (int j = k + 1; j < layers.Count; j++)
                            if (layers[j].root.name.StartsWith("PcWin_trk:") && box.Overlaps(layers[j].frame)) Fault(where + " " + root.name + ": \"" + s + "\" lies under " + layers[j].root.name);
                }
                for (int i = 0; i < boxes.Count; i++)
                    for (int j = i + 1; j < boxes.Count; j++)
                    {
                        var a = boxes[i].box; var b = boxes[j].box;
                        float ox = Mathf.Min(a.xMax, b.xMax) - Mathf.Max(a.xMin, b.xMin), oy = Mathf.Min(a.yMax, b.yMax) - Mathf.Max(a.yMin, b.yMin);
                        if (ox > 3f && oy > 0.3f * Mathf.Min(a.height, b.height)) Fault(where + " " + root.name + ": \"" + boxes[i].text + "\" over \"" + boxes[j].text + "\"");
                    }
                var keys = new List<Selectable>(root.GetComponentsInChildren<Selectable>());
                for (int i = 0; i < keys.Count; i++)
                {
                    var a = In(body, (RectTransform)keys[i].transform);
                    var mk = keys[i].GetComponentInParent<RectMask2D>();
                    if (mk != null && !a.Overlaps(In(body, (RectTransform)mk.transform))) continue;
                    if (!Inside(a, frame, 1.5f)) Fault(where + " " + root.name + ": " + keys[i].name + " " + R(a) + " leaves its window " + R(frame));
                    if (root.name.StartsWith("PcWin_trk:"))
                        for (int j = k + 1; j < layers.Count; j++)
                            if (layers[j].root.name.StartsWith("PcWin_trk:") && a.Overlaps(layers[j].frame)) Fault(where + " " + root.name + ": " + keys[i].name + " lies under " + layers[j].root.name);
                    for (int j = i + 1; j < keys.Count; j++)
                    {
                        if (keys[j].transform.IsChildOf(keys[i].transform) || keys[i].transform.IsChildOf(keys[j].transform)) continue;
                        var b = In(body, (RectTransform)keys[j].transform);
                        if (Mathf.Min(a.xMax, b.xMax) - Mathf.Max(a.xMin, b.xMin) > 2f && Mathf.Min(a.yMax, b.yMax) - Mathf.Max(a.yMin, b.yMin) > 2f)
                            Fault(where + " " + root.name + ": " + keys[i].name + " lies over " + keys[j].name);
                    }
                }
            }
            if (house) return;
            // the task bar's words stand in their cells
            var bar = GameObject.Find("PcTaskbar");
            if (bar == null) { if (!where.StartsWith("boot_")) Fault(where + ": no task bar"); return; }
            var br = (RectTransform)bar.transform;
            float last = float.MinValue;
            var cells = new List<Rect>();
            foreach (Transform c in br)
            {
                if (!c.gameObject.activeInHierarchy || c.GetComponent<Image>() == null || c.childCount == 0) continue;
                var r = In(br, (RectTransform)c);
                if (r.width >= br.rect.width - 2f) continue;
                cells.Add(r);
                if (!Inside(r, br.rect, 1f)) Fault(where + " task bar: " + c.name + " leaves the bar");
                foreach (var t in c.GetComponentsInChildren<Text>()) if (Glyphs(br, t, out var g) && !Inside(g, r, 1f)) Fault(where + " task bar: \"" + t.text + "\" stands out of " + c.name);
            }
            cells.Sort((a, b) => a.xMin.CompareTo(b.xMin));
            foreach (var r in cells) { if (r.width < 8f) continue; if (r.xMin < last - 1f) Fault(where + " task bar: cells over each other at " + r.xMin.ToString("0")); last = Mathf.Max(last, r.xMax); }
        }

        static Rect Grow(Rect r, float by) => Rect.MinMaxRect(r.xMin - by, r.yMin - by, r.xMax + by, r.yMax + by);
    }
}
