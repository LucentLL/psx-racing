using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using PSXRacing.LifeSim;
using UnityEngine;
using UnityEngine.UI;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// WHAT THE OWNER COULD NOT DO ON 12-30 (PC148B), each pressed on the page itself: the wheels of a car on the bench into
    /// storage and back. A page is built in edit mode from a career of its own, a button is found by its name and pressed, and
    /// what is on the page afterwards is read - at 16:9, at 4:3 and on a phone's window.
    /// </summary>
    public static partial class LifeSimSelfTest
    {
        /// <summary>Only these, for a shared sandbox: seconds, no scene build. Writes PSXRacing_selftest_owner1230.txt.</summary>
        public static void RunOwner1230()
        {
            log = new StringBuilder();
            failures = 0;
            var editionWas = Edition.Simulated;
            Edition.Simulate(EditionKind.All);
            try { RunOwner1230Tests(); }
            finally { LifeSimManager.UseCareerSave(); Edition.Simulate(editionWas); }
            Line(failures == 0 ? "OWNER 12-30 SELF-TEST OK" : "OWNER 12-30 SELF-TEST FAILED (" + failures + ")");
            Debug.Log(log.ToString());
            File.WriteAllText(Path.Combine(Application.dataPath, "../PSXRacing_selftest_owner1230.txt"), log.ToString());
        }

        static void RunOwner1230Tests()
        {
            LifeSimManager.UseScratchSave("selftest.owner1230");
            try
            {
                Guard(nameof(TestBenchWheels), TestBenchWheels);
                Guard(nameof(TestInviteLetter), TestInviteLetter);
                Guard(nameof(TestEnginePathNumbers), TestEnginePathNumbers);
                Guard(nameof(TestEnginePathPage), TestEnginePathPage);
                Guard(nameof(TestBlowerCounts), TestBlowerCounts);
                Guard(nameof(TestBenchWords), TestBenchWords);
                Guard(nameof(TestTurboOff), TestTurboOff);
                Guard(nameof(TestTurboOffPage), TestTurboOffPage);
                Guard(nameof(TestBoardSentence), () => { bool menuWas = HomeMenu.On; HomeMenu.On = true; try { TestBoardSentence(); } finally { HomeMenu.On = menuWas; } });
                Guard(nameof(TestOnePlate), TestOnePlate);
                Guard(nameof(TestShiftButton), TestShiftButton);
                Guard(nameof(TestWorkOrderRules), TestWorkOrderRules);
                Guard(nameof(TestWorkOrderOldSave), TestWorkOrderOldSave);
                Guard(nameof(TestWorkOrderPage), () => { bool menuWas = HomeMenu.On; HomeMenu.On = true; try { TestWorkOrderPage(); } finally { HomeMenu.On = menuWas; } });   // (as the game has it: the suite runs with the house menu off)
                Guard(nameof(TestPartsAnswer), TestPartsAnswer);
                Guard(nameof(RunPc152Tests), RunPc152Tests);   // 12-31: LifeSimSelfTest.Pc152.cs
                LifeSimManager.UseScratchSave("selftest.owner1230");
                Guard(nameof(TestFreeSeats), TestFreeSeats);
                Guard(nameof(TestFreeWeight), TestFreeWeight);
                Guard(nameof(TestBrakeWear), TestBrakeWear);
                Guard(nameof(TestCompression), TestCompression);
                Guard(nameof(TestFreePartsOldSave), TestFreePartsOldSave);
                Guard(nameof(TestFreePartsPage), () => { bool menuWas = HomeMenu.On; HomeMenu.On = true; try { TestFreePartsPage(); } finally { HomeMenu.On = menuWas; } });
                Guard(nameof(TestTrackWheelWords), TestTrackWheelWords);
                Guard(nameof(TestPartPictures), () => { bool menuWas = HomeMenu.On; HomeMenu.On = true; try { TestPartPictures(); } finally { HomeMenu.On = menuWas; } });
            }
            finally { BenchHoldSaves(false); LifeSimManager.DeleteSave(); LifeSimManager.UseCareerSave(); }
        }

        // =================== a page, and a hand on it ===================

        /// <summary>One home page, open: its buttons by name, its words, a field of it. Dispose takes it all away.</summary>
        sealed class PageHand : System.IDisposable
        {
            const BindingFlags Any = BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Instance;
            readonly HashSet<GameObject> before;
            readonly UnityEngine.SceneManagement.Scene scene;
            public readonly LifeHomeScreen screen;

            public PageHand(string tab, Vector2 size, params (string, object)[] fields)
            {
                scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
                before = new HashSet<GameObject>(scene.GetRootGameObjects());
                MenuKit.ScreenSizeOverride = size;
                BenchHoldSaves(true);
                screen = new GameObject("PageHand").AddComponent<LifeHomeScreen>();
                Set("tab", tab);
                foreach (var (n, v) in fields) Set(n, v);
                typeof(LifeHomeScreen).GetMethod("Start", Any).Invoke(screen, null);
            }

            public void Set(string name, object v)
            {
                var f = typeof(LifeHomeScreen).GetField(name, Any);
                if (f == null) Check(false, "the page has a field " + name); else f.SetValue(screen, v);
            }
            public T Get<T>(string name) => (T)typeof(LifeHomeScreen).GetField(name, Any).GetValue(screen);
            public object Call(string name, params object[] args)
            {
                try { return typeof(LifeHomeScreen).GetMethod(name, Any).Invoke(screen, args); }
                catch (TargetInvocationException e) { throw new System.Exception(name + ": " + e.InnerException); }   // (what went wrong on the page, not that something did)
            }

            IEnumerable<T> All<T>() where T : Component =>
                scene.GetRootGameObjects().Where(g => !before.Contains(g)).SelectMany(g => g.GetComponentsInChildren<T>(false));
            public Button Find(string name) => All<Button>().FirstOrDefault(b => b.name == "Btn_" + name);
            public bool Has(string name) => Find(name) != null;
            /// <summary>Pressed as a hand would: only what is there and works. False = it could not be pressed.</summary>
            public bool Press(string name)
            {
                var b = Find(name);
                if (b == null || !b.interactable) return false;
                b.onClick.Invoke();
                return true;
            }
            public string Words() => string.Join("\n", All<Text>().Where(t => t.enabled && !string.IsNullOrEmpty(t.text)).Select(t => t.text));
            public bool Says(string part) => Words().IndexOf(part, System.StringComparison.OrdinalIgnoreCase) >= 0;
            /// <summary>The buttons whose name begins so.</summary>
            public string[] Names(string begin) => All<Button>().Where(b => b.name.StartsWith("Btn_" + begin)).Select(b => b.name.Substring(4)).ToArray();
            public string Buttons() => string.Join(", ", All<Button>().Select(b => b.name.StartsWith("Btn_") ? b.name.Substring(4) : b.name));
            /// <summary>Is a sentence there, and what other words or button does it touch? "" = nothing; null = it is not there.</summary>
            public string Touches(string sentence, params string[] buttons)
            {
                Rect Box(RectTransform t) { var c = new Vector3[4]; t.GetWorldCorners(c); return Rect.MinMaxRect(c[0].x, c[0].y, c[2].x, c[2].y); }
                var me = All<Text>().FirstOrDefault(t => t.enabled && t.text == sentence);
                if (me == null) return null;
                var r = Box(me.rectTransform);
                float unit = me.rectTransform.lossyScale.y;
                if (me.preferredHeight > me.rectTransform.rect.height + 1f) return "its own box, too low by " + (me.preferredHeight - me.rectTransform.rect.height);
                r = Rect.MinMaxRect(r.xMin + 2f * unit, r.yMin + 3f * unit, r.xMax - 2f * unit, r.yMax - 3f * unit);   // (air above and below the letters)
                foreach (var t in All<Text>()) if (t != me && t.enabled && !string.IsNullOrEmpty(t.text) && Box(t.rectTransform).Overlaps(r)) return "the words " + t.text;
                foreach (var n in buttons) { var b = Find(n); if (b != null && Box((RectTransform)b.transform).Overlaps(r)) return "the button " + n; }
                return "";
            }
            /// <summary>Do two buttons of the page's own body stand on each other?</summary>
            public string Overlap(params string[] names)
            {
                var r = new List<(string n, Rect r)>();
                foreach (var n in names)
                {
                    var b = Find(n); if (b == null) continue;
                    var c = new Vector3[4]; ((RectTransform)b.transform).GetWorldCorners(c);
                    r.Add((n, Rect.MinMaxRect(c[0].x, c[0].y, c[2].x, c[2].y)));
                }
                for (int i = 0; i < r.Count; i++) for (int j = i + 1; j < r.Count; j++)
                    if (r[i].r.Overlaps(r[j].r)) return r[i].n + " on " + r[j].n;
                return null;
            }

            public void Dispose()
            {
                BenchHoldSaves(false);
                MenuKit.ScreenSizeOverride = Vector2.zero;
                foreach (var go in scene.GetRootGameObjects()) if (!before.Contains(go)) Object.DestroyImmediate(go);
            }
        }

        static readonly (string what, Vector2 size)[] HandSizes =
            { ("16:9", new Vector2(1920, 1080)), ("4:3", new Vector2(1280, 960)), ("a phone's", new Vector2(2400, 1080)) };

        // =================== 1. the wheels ===================

        static void TestBenchWheels()
        {
            Line("WHEELS ON THE BENCH: off, into storage, and back, from the inspection itself");
            if (!CarCatalog.Ready) { Check(false, "the catalog loads"); return; }
            bool onWas = Workbench.On;
            Workbench.On = true;
            const string Off = "TAKE WHEELS OFF", On = "WHEELS BACK ON", Store = "PUT THIS SET IN STORAGE", Back = "PUT THIS SET BACK ON";
            try
            {
                string world = BenchWorld(40f);
                foreach (var (what, size) in HandSizes)
                {
                    var s = BenchLoad(world, out var car);
                    int had = s.wheelRack.Count;
                    string set = WheelSets.Current(car, CarCatalog.Get(car.specId));
                    using (var p = new PageHand("inspect", size, ("garageCarId", car.id), ("inspectCarId", car.id), ("benchCarId", car.id), ("inspectComp", Inspection.Comp.Wheels)))
                    {
                        Check(p.Has(Off) && !p.Has(Store), what + ": on the lift with a wrench: TAKE WHEELS OFF, nothing to store yet", p.Buttons());
                        Check(p.Press(Off) && p.Get<bool>("inspectWheelsOff") && p.Has(On), what + ": and pressing it takes them off (it was undone by its own page before)", p.Buttons());
                        Check(p.Has(Store), what + ": now PUT THIS SET IN STORAGE is beside it", p.Buttons());
                        string on = p.Overlap(On, Store, "STORED WHEELS (" + had + ")", "SET IT DOWN", "FINISH INSPECTION");
                        Check(on == null, what + ": none of the buttons stands on another", on);
                        Check(p.Press(Store) && car.noWheels && s.wheelRack.Count == had + 1 && s.wheelRack[had] == set, what + ": pressed: the set is on the rack and the car stands without", car.noWheels + ", rack " + s.wheelRack.Count);
                        Check(p.Says("NO WHEELS ON IT") && p.Has("STORED WHEELS (" + (had + 1) + ")"), what + ": the page says so at once", p.Words().Replace('\n', '|'));
                        Check(p.Has(Back) && !p.Has(Store) && !p.Has(Off), what + ": and has the way back", p.Buttons());
                        on = p.Overlap(Back, "STORED WHEELS (" + (had + 1) + ")", "PUT WHEELS ON FIRST", "FINISH INSPECTION");
                        Check(on == null, what + ": here too none stands on another", on);
                        Check(p.Press("PUT WHEELS ON FIRST") && Toolbox.RaiseOf(s, car) != Toolbox.Raise.Ground, what + ": it cannot be set down on nothing");
                        Check(p.Press(Back) && !car.noWheels && s.wheelRack.Count == had && WheelSets.Current(car, CarCatalog.Get(car.specId)) == set, what + ": PUT THIS SET BACK ON: the same set, off the rack", s.wheelRack.Count);
                        Check(p.Has(Off), what + ": and the page is where it began", p.Buttons());

                        // by way of the rack: one step back, not two
                        Check(p.Press("STORED WHEELS (" + had + ")") && p.Get<string>("tab") == "wheels", what + ": STORED WHEELS opens the rack", p.Get<string>("tab"));
                        p.Call("GoBack");
                        Check(p.Get<string>("tab") == "inspect" && p.Has(Off), what + ": BACK from it is the bench", p.Get<string>("tab"));

                        // set down again: the wheels are on it, and the button says why they stay
                        p.Press(Off);
                        Check(p.Press("SET IT DOWN") && !p.Get<bool>("inspectWheelsOff") && !p.Has(Store), what + ": set down, they are on it", p.Buttons());
                        Check(p.Press(Off) && !p.Get<bool>("inspectWheelsOff") && p.Says("raise it first"), what + ": and TAKE WHEELS OFF says what it needs", p.Words().Replace('\n', '|'));
                    }
                }
            }
            finally { Workbench.On = onWas; }
        }

        /// <summary>What the old inspection page said and the bench did not (coordinator, 12-30): what the car is, his skill beside the
        /// tools, what cannot be seen from here, the seller's no, a word when the car goes up or down, and what has been found.</summary>
        static void TestBenchWords()
        {
            Line("THE BENCH'S WORDS: the car, the skill, what is out of sight, the seller's no, up and down, what was found");
            if (!CarCatalog.Ready) { Check(false, "the catalog loads"); return; }
            bool onWas = Workbench.On;
            Workbench.On = true;
            try
            {
                string world = BenchWorld(40f);
                foreach (var (what, size) in HandSizes)
                {
                    var s = BenchLoad(world, out var car);
                    var spec = CarCatalog.Get(car.specId);
                    s.mechSkill = 37f;
                    s.tools.Remove(Toolbox.Scope);
                    using (var p = new PageHand("inspect", size, ("garageCarId", car.id), ("inspectCarId", car.id), ("benchCarId", car.id), ("inspectComp", Inspection.Comp.Engine)))
                    {
                        string line = p.Words().Split('\n').FirstOrDefault(t => t.StartsWith(spec.drv + "  ·  ")) ?? "";
                        Check(line.Contains(DebugCarOps.SideLabel(s, car)) && line.Contains(spec.eType.ToUpperInvariant()), what + ": under the name: the drive, the side the wheel is on, the engine", line);
                        Check(p.Says("MECHANIC SKILL 37"), what + ": his skill stands with the tools");
                        Check(p.Says("not without a borescope"), what + ": the engine without a borescope: what stays hidden", p.Words().Replace('\n', '|'));
                        if (Toolbox.RaiseOf(s, car) == Toolbox.Raise.Ground) p.Press("PUT IT ON THE LIFT");
                        Check(p.Press("SET IT DOWN") && p.Says("wheels back on the floor"), what + ": set down: it says so", p.Buttons());
                        p.Set("inspectComp", Inspection.Comp.Suspension); p.Call("Rebuild");
                        Check(p.Says("Not from here: the underside"), what + ": on its wheels the underside is out of sight", p.Words().Replace('\n', '|'));
                        Check(p.Press("PUT IT ON THE LIFT") && p.Says("the car is up, on the lift"), what + ": and up again", p.Buttons());
                        Check((p.Says("Everything here is in plain sight") || p.Says("On the lift you stand right under it")) && !p.Says("Not from here"), what + ": now all of it can be seen");
                        var found = p.Get<List<string>>("inspectFound");
                        found.AddRange(new[] { "CRACKED BUSHING", "TORN BALL JOINT BOOT", "LEAKING STRUT" });
                        p.Call("Rebuild");
                        Check(p.Says("FOUND SO FAR") && found.All(f => p.Says("! " + f) || p.Says("Found so far: ")), what + ": what has turned up is on the page", p.Words().Replace('\n', '|'));
                        for (int i = 0; i < 9; i++) found.Add("SOMETHING ELSE " + i);
                        p.Call("Rebuild");
                        Check(p.Says("Found so far: ") || found.All(f => p.Says("! " + f)), what + ": twelve of them: each on its line, or one line with how many more", p.Words().Replace('\n', '|'));
                        found.Clear();
                    }

                    // a private seller who will not have it raised
                    s = BenchLoad(world, out car);
                    if (!Toolbox.Owned(s, Toolbox.Jack)) s.tools.Add(Toolbox.Jack);   // (who has no stands has nothing to ask him for)
                    var spec2 = CarCatalog.All.First(c => !c.IsBuiltToTune && c.price > 3000);
                    var theirs = CarMarket.MakeOwnedCar(s, spec2, 60, 90000f, spec2.price);
                    s.cars.Remove(theirs);
                    s.viewings.Add(new Viewing { car = theirs, source = "paper", standsAsked = true, standsRefused = true });
                    using (var p = new PageHand("inspect", size, ("inspectCarId", theirs.id), ("benchCarId", theirs.id), ("inspectComp", Inspection.Comp.Body)))
                    {
                        Check(p.Says("LEVERAGE IN THE HAGGLE") && !p.Has("ASK FOR STANDS") && !p.Has("PUT IT ON THE LIFT"), what + ": the seller's no, and what it is worth", p.Words().Replace('\n', '|'));
                        Check(p.Has("FINISH INSPECTION"), what + ": FINISH is there", p.Buttons());
                    }
                }
            }
            finally { Workbench.On = onWas; }
        }

        // =================== 2. the invitation ===================

        /// <summary>What the letter says and opens, where KOL shows the list, and that the page leads to the race. (Pressed from the
        /// house to GO, with pad, keys and a finger: DeskPlayCheck.Invite.cs.)</summary>
        static void TestInviteLetter()
        {
            Line("THE INVITATION: the letter names the list's page, KOL shows it first, the page leads to the race");
            bool menuWas = HomeMenu.On, onlineWas = LifeHomeScreen.PcOnline, bootsWas = DeskSet.Boots;
            HomeMenu.On = true; LifeHomeScreen.PcOnline = true; DeskSet.Boots = false;
            try
            {
                string world = BenchWorld(40f);
                string talk = Resources.Load<TextAsset>("PhoneTexts").text;
                Check(System.Text.RegularExpressions.Regex.IsMatch(talk, @"note\.rival = .*\{list\}") && System.Text.RegularExpressions.Regex.IsMatch(talk, @"note\.rival\.live = .*\{list\}"), "the rival's page in the phone says where the list is");
                foreach (var (what, size) in HandSizes)
                {
                    var s = BenchLoad(world, out var car);
                    s.mail.Clear(); s.blInvited = false; s.blChallenge = null; s.playerJob = ""; s.clubs.Clear();
                    s.streetRep = 0f;   // (a page that opens hands out the invitation itself: not yet)
                    s.pcVisited.Clear(); s.pcVisited.AddRange(new[] { "web", "dealer", "ranks" });
                    List<string> Addresses(PageHand p) { var l = new List<string>(); foreach (var a in (System.Collections.IEnumerable)p.Call("PcAddresses", "web")) l.Add((string)a.GetType().GetField("id").GetValue(a)); return l; }
                    using (var p = new PageHand("computer", size, ("pcView", "web")))
                        Check(Addresses(p)[0] == "dealer" && !p.Has("list_line"), what + ": not on the list: the last used address first, no line for it", string.Join(" ", Addresses(p)));
                    s.streetRep = Blacklist.InviteRep + 1f;
                    Check(Blacklist.CheckInvite(s) == Blacklist.InviteHead && Blacklist.SiteNew(s), what + ": invited: the page is news, though he had looked at it once");
                    var letter = s.mail[s.mail.Count - 1];
                    Check(!letter.body.Contains(KolNet.Name) && !letter.body.Contains("~"), "no address is written into the save", letter.body);
                    using (var p = new PageHand("mail", size, ("mailOpen", letter)))
                    {
                        Check(p.Says(Blacklist.SiteName) && p.Says(Blacklist.SiteShort) && !p.Says("RIVALS tab"), what + ": the letter names the page and its address, no tab", p.Words().Replace('\n', '|'));
                        Check(p.Says("OPEN THE SITE") && p.Press("mail_act") && p.Get<string>("tab") == "computer" && p.Get<string>("pcView") == "ranks", what + ": its button opens it on the computer", p.Get<string>("tab") + " " + p.Get<string>("pcView"));
                        Check(!Blacklist.SiteNew(s), what + ": now he has looked");
                    }
                    // the letter an older build wrote is worded by this one
                    letter.body = "Word gets around. Eleven names, you're the last one. The RIVALS tab is open.";
                    using (var p = new PageHand("mail", size, ("mailOpen", letter)))
                        Check(p.Says(Blacklist.SiteShort) && !p.Says("RIVALS tab"), what + ": an older save's letter names it too");
                    s.pcVisited.Remove("ranks");
                    using (var p = new PageHand("computer", size, ("pcView", "web")))
                    {
                        Check(Addresses(p)[0] == "ranks", what + ": KOL has the list first until he has looked", string.Join(" ", Addresses(p)));
                        Check(p.Has("list_line") && p.Says("#11 OF 11"), what + ": the start page has a line for it", p.Words().Replace('\n', '|'));
                        Check(p.Press("list_line") && p.Get<string>("pcView") == "ranks" && p.Has("rank_challenge"), what + ": pressed: the list, over the names who is next, with CHALLENGE", p.Buttons());
                        Check(!p.Says("on MAIN"), what + ": it names no tab that is gone");
                        Check(p.Press("rank_challenge") && s.blChallenge != null && s.blChallenge.Live && p.Has("rank_race") && !p.Has("rank_challenge"), what + ": CHALLENGE: the series is on, TO THE RACE stands there", p.Buttons());
                        Check(p.Press("rank_race") && p.Get<string>("tab") == "rivals" && p.Has("BL_RACE"), what + ": the race's page", p.Buttons());
                        p.Call("GoBack");
                        Check(p.Get<string>("tab") == "computer" && p.Get<string>("pcView") == "ranks", what + ": BACK from it is the list", p.Get<string>("tab") + " " + p.Get<string>("pcView"));
                    }
                    using (var p = new PageHand("computer", size, ("pcView", "web")))
                        Check(p.Says("RACE 1 OF 3 WITH " + s.blChallenge.alias), what + ": and the start page says which race is due", p.Words().Replace('\n', '|'));
                }
            }
            finally { HomeMenu.On = menuWas; LifeHomeScreen.PcOnline = onlineWas; DeskSet.Boots = bootsWas; }
        }

        // =================== 3. the engine's ways ===================

        /// <summary>The numbers of the three ways for every car of the catalog: they are the engine's own, the paths' rules are the shop's.</summary>
        static void TestEnginePathNumbers()
        {
            Line("THE ENGINE'S WAYS, THE NUMBERS: every road car of the catalog");
            if (!CarCatalog.Ready) { Check(false, "the catalog loads"); return; }
            var s = LifeSimManager.State;
            int cars = 0, na = 0, turbo = 0, blown = 0, opened = 0, turboTop = 0, blowerTop = 0;
            string wrong = null, offRule = null, offCurve = null, offSum = null, offQuote = null, lowest = null;
            string stockLow = null;
            float worst = 1f, stockNear = 1f;
            foreach (var spec in CarCatalog.All)
            {
                if (spec.IsBuiltToTune || spec.hp <= 0) continue;
                cars++;
                var car = new OwnedCar { id = "paths", specId = spec.id, displayName = spec.id };
                var rows = EnginePaths.For(s, car, spec);
                bool nat = spec.CanFitTurboKit, all = spec.ThreeWays;   // (a factory turbo with the figures without it: EngineNatural)
                if (all && !nat) opened++;
                if (nat) na++; else if (spec.IsTurbo) turbo++; else blown++;
                EnginePaths.Row n = rows[0], t = rows[1], b = rows[2];
                if (rows.Count != 3 || all != (n.never == null) || (all || spec.IsTurbo) != (t.never == null) || (all || spec.IsSupercharged) != (b.never == null)) offRule = offRule ?? spec.id;
                EnginePaths.Now(car, spec, out int hpNow, out int nmNow);
                float near = Mathf.Min(hpNow / (float)CarSpec.ToHp(spec.hp), nmNow / (float)spec.peakTorqueNm);
                if (nat && (hpNow != CarSpec.ToHp(spec.hp) || Mathf.Abs(nmNow - spec.peakTorqueNm) > 1)) wrong = wrong ?? spec.id + " " + hpNow + "/" + CarSpec.ToHp(spec.hp) + " hp, " + nmNow + "/" + spec.peakTorqueNm + " Nm";
                if (near < stockNear) { stockNear = near; stockLow = spec.id + " " + hpNow + "/" + CarSpec.ToHp(spec.hp) + " hp, " + nmNow + "/" + spec.peakTorqueNm + " Nm"; }
                foreach (var r in rows)
                {
                    if (r.never != null) { if (r.line != null || r.never.Length < 20) offRule = offRule ?? spec.id; continue; }
                    float top = 0f; foreach (var v in r.curve) top = Mathf.Max(top, v.y);
                    if (Mathf.Abs(top - r.hp) > Mathf.Max(3f, r.hp * 0.04f)) offCurve = offCurve ?? spec.id + " " + r.path + ": " + r.hp + " hp, the curve " + top.ToString("0");
                    var sheet = EnginePaths.SheetOf(spec, r.path);
                    int quote = CarSpec.ToHp(sheet.HpAtStage(Upgrades.MaxStage, r.path == EnginePaths.Path.Turbo));
                    if (r.path == EnginePaths.Path.Natural && r.hp != quote) offQuote = offQuote ?? spec.id + " " + r.hp + "/" + quote;
                    if (r.path == EnginePaths.Path.Turbo && r.hp / (float)quote < worst) { worst = r.hp / (float)quote; lowest = spec.id + " " + r.hp + " of " + quote; }
                    int diy = r.blowerPrice, days = r.blowerPrice > 0 ? 3 : 0;
                    for (int f = 0; f < Upgrades.MaxStage; f++) { var p = Upgrades.PlanFrom(s, car, sheet, Upgrades.Kind.Power, f, r.path == EnginePaths.Path.Turbo && nat); diy += p.diyPrice; days += p.days; }
                    if (diy != r.diy || r.days >= days || r.days < 3 || r.shop <= r.diy || r.jobs != 4) offSum = offSum ?? spec.id + " " + r.path + " " + r.diy + "/" + diy;
                }
                if (all && b.hp <= n.hp) wrong = wrong ?? spec.id + ": the blower adds nothing";
                if (t.most) turboTop++; if (b.most) blowerTop++;
            }
            Check(offRule == null && cars > 250, "each way is open where the shop's rules allow it, and says why where they do not", offRule ?? cars + " cars: " + na + " without a boost of their own, " + turbo + " turbo (" + opened + " of them open to all three), " + blown + " blown from the factory");
            Check(wrong == null, "a stock car makes its sheet's figures, and a blower adds to them", wrong);
            Check(stockNear > 0.9f, "a stock turbo's figures are near its sheet's (its boost is a little late for some torque peaks)", stockLow);
            Check(offQuote == null, "an NA build makes what the shop sold", offQuote);
            Check(offCurve == null, "the figure is the top of the curve that is drawn (within 4 %)", offCurve);
            Check(offSum == null, "the price is the sum of the stages' own, the days are those of one work order: fewer than one by one", offSum);
            Check(worst > 0.9f, "a turbo build's figure is what the boost at those revs gives: never far under the quoted one", lowest);
            Line("       most power: turbo on " + turboTop + " cars, blower on " + blowerTop);
        }

        /// <summary>
        /// One car, one figure: the engine under a blower was what MY CARS, the car's page and the events' limit read. An entry
        /// made before the blower counted stands to its end, and the event's page says so.
        /// </summary>
        static void TestBlowerCounts()
        {
            Line("THE BLOWER COUNTS: every page's figure is the engine page's, and the events' limit reads it");
            if (!CarCatalog.Ready) { Check(false, "the catalog loads"); return; }
            string off = null, kits = null; int cars = 0; float lo = 9f, hi = 0f;
            foreach (var spec in CarCatalog.All)
            {
                if (spec.hp <= 0) continue;
                for (int stage = 0; stage <= Upgrades.MaxStage; stage++)
                {
                    var c = new OwnedCar { id = "blown", specId = spec.id, upPower = stage, supercharged = true };
                    int read = CarSpec.ToHp(Upgrades.EffectiveHp(c, spec)), nm = Upgrades.EffectiveTorqueNm(c, spec);
                    int bare = CarSpec.ToHp(Upgrades.EffectiveHp(new OwnedCar { id = "bare", specId = spec.id, upPower = stage }, spec));
                    if (!spec.CanFitTurboKit) { if (read != bare) off = off ?? spec.id + " takes no blower and reads " + read; continue; }
                    EnginePaths.Now(c, spec, out int h, out int t);
                    if (read != h || nm != t || TrackRecords.HpOf(c, spec) != h || Events.HpOf(c, spec) != h || read <= bare) off = off ?? spec.id + " stage " + stage + ": " + read + " / " + h + " hp, " + nm + " / " + t + " Nm";
                    if (stage == 0) { cars++; lo = Mathf.Min(lo, read / (float)bare); hi = Mathf.Max(hi, read / (float)bare); }
                    c.turbo = true;
                    if (CarSpec.ToHp(Upgrades.EffectiveHp(c, spec)) != CarSpec.ToHp(spec.HpAtStage(stage, true))) kits = kits ?? spec.id;
                }
            }
            Check(off == null && cars > 140, "the car page, the records, the events and the engine page read one figure, at every stage", off ?? cars + " cars, a blower gives x" + lo.ToString("0.00") + " to x" + hi.ToString("0.00"));
            Check(kits == null, "under a turbo kit a blower counts for nothing", kits);

            // over the limit by its blower alone
            var ev = Events.All.First(e => e.maxHp > 0 && e.drv == null && e.origin == null && e.maxYear == 0 && e.minYear == 0 && e.repNeed == 0 && !e.street);
            var mine = CarCatalog.All.First(c => c.CanFitTurboKit && CarSpec.ToHp(c.hp) <= ev.maxHp && CarSpec.ToHp(c.hp) * 1.1f > ev.maxHp);
            foreach (var (what, size) in HandSizes)
            {
                LifeSimManager.StartNewGame("BLOWN", 25, LifeRules.DefaultJobIndex);
                var s = LifeSimManager.State;
                s.cars.Clear(); s.garageSlots = 4; s.money = 90000;
                var car = CarMarket.MakeOwnedCar(s, mine, 90, 40000f, mine.price);
                s.activeCar = car.id;
                int stock = Events.HpOf(car, mine);
                Check(Events.CarRefusal(ev, car) == null, what + ": " + mine.id + ", " + stock + " hp, may enter the " + ev.name);
                bool ok = Events.SignUp(s, ev, out string said);
                var e = Events.ActiveEntry(s, ev);
                Check(ok && e != null && e.blowerCounts, what + ": a new entry goes by the new figure", said);
                car.supercharged = true;
                int blown = Events.HpOf(car, mine);
                Check(blown > ev.maxHp && Events.CarRefusal(ev, car, e) == "OVER " + ev.maxHp + " HP" && !Events.StandsBlown(ev, car, e), what + ": the blower takes it over the limit", stock + " > " + blown);
                int day = Events.RaceDay(ev, e.edition, 0), today = s.day, slot = s.slotIndex;
                s.day = day; s.slotIndex = Events.RaceSlot(ev, 0);
                using (var p = new PageHand("prerace", size))
                {
                    // the page opens with the word that no car of his may start
                    Check(p.Has("popup_no") && p.Says("NO ELIGIBLE CAR") && p.Press("popup_no"), what + ": on the day he is told first, before the page", p.Words().Replace('\n', '|'));
                    var shut = p.Find("now_go_event");
                    Check(!p.Says("STANDS TO ITS END") && p.Says("OVER " + ev.maxHp + " HP") && shut != null && !shut.interactable, what + ": on the day GO TO EVENT is shut and says why", p.Buttons());
                }
                s.day = today; s.slotIndex = slot;
                // the same entry, as a save from before has it
                e.blowerCounts = false;
                var back = JsonUtility.FromJson<LifeState>(JsonUtility.ToJson(s).Replace("\"blowerCounts\":false,", "").Replace(",\"blowerCounts\":false", ""));
                Check(back.evEntries.Count == 1 && !back.evEntries[0].blowerCounts, what + ": a save from before has no word of it: the old figure");
                Check(Events.CarRefusal(ev, car, e) == null && Events.StandsBlown(ev, car, e) && Events.CarRefusal(ev, car) != null, what + ": that entry stands, a new one would not");
                Check(Events.HasEligibleCar(s, ev, e) && !Events.HasEligibleCar(s, ev), what + ": so no letter says he has no car for it");
                s.day = day; s.slotIndex = Events.RaceSlot(ev, 0);
                using (var p = new PageHand("prerace", size))
                {
                    Check(p.Says(blown + " HP WITH ITS BLOWER, OVER " + ev.maxHp) && p.Says("STANDS TO ITS END"), what + ": on the day the event's page says why it may start", p.Words().Replace('\n', '|'));
                    var go = p.Find("now_go_event");
                    Check(go != null && go.interactable, what + ": and GO TO EVENT is open", p.Buttons());
                }
                Check(car.fuel > 0f && !Events.StandsBlown(ev, new OwnedCar { specId = car.specId, supercharged = true, upPower = 4 }, e), what + ": it covers the blower only, not a stage that was over before");
            }
        }

        static void TestBoardSentence()
        {
            Line("THE BLACKLIST: the sentence of the name above keeps off the car picker, one line or two");
            if (!CarCatalog.Ready) { Check(false, "the catalog loads"); return; }
            string world = BenchWorld(100f);
            string[] around = { "bl_car_prev", "bl_car_next", "CHALLENGE", "BL_RACE", "BL_WALK" };
            foreach (var (what, size) in HandSizes)
            {
                int full = 0, gone = 0, all = 0; string worst = null, lost = null;
                foreach (var who in Blacklist.Rivals)
                    for (int way = 0; way < 3 + who.taunts.Length; way++)
                    {
                        var s = BenchLoad(world, out var car);
                        s.blInvited = true; s.streetRep = 60f; Blacklist.SeedBoard(s);
                        var you = Blacklist.EntryOf(s, Blacklist.PlayerKey);
                        int at = Blacklist.RankOf(s, who.alias);   // (asked first: the board repairs itself when a name is missing)
                        s.blBoard.Remove(you); s.blBoard.Insert(at, you);
                        if (Blacklist.PlayerRank(s) != at + 1) Check(false, "the test puts the player right below " + who.alias, Blacklist.PlayerRank(s));
                        s.blNews = new List<string> { "one", "two", "three", "four", "five" };
                        s.blChallenge = new RankChallenge();
                        string said;
                        if (way == 0) { s.blRematchAlias = who.alias; s.blRematchDay = s.day + 5; said = Blacklist.ChallengeRefusal(s); }
                        else if (way == 1) { if (Blacklist.ChallengeDown(s) == null) continue; said = "Every race you skip is one you lose."; }
                        else { if (way == 2) Blacklist.ChallengeUp(s); said = null; }
                        string line = (way < 3 ? who.taunts.OrderByDescending(x => x.Length).First() : who.taunts[way - 3]).Replace("{playerCar}", "Mitsubishi Lancer Evolution");
                        said = said ?? who.alias + ": \"" + line + "\"";
                        using (var p = new PageHand("rivals", size, ("tauntAlias", who.alias), ("tauntLine", line)))
                        {
                            all++;
                            string hit = p.Touches(said, around);
                            if (hit == null) { gone++; lost = lost ?? said + " (live " + s.blChallenge.Live + ") -> " + p.Words().Replace('\n', '|'); } else if (hit == "") full++; else worst = worst ?? said + " ON " + hit;
                        }
                    }
                Check(gone == 0, what + ": it is on every page", gone);
                Check(worst == null, what + ": it touches nothing (" + all + " pages: " + full + " with it, " + gone + " without the room)", worst);
                Line("      " + what + ": left out, for example: " + (lost ?? "none"));
            }
        }

        static void TestEnginePathPage()
        {
            Line("THE ENGINE'S PAGE: three ways side by side, the stages of the chosen one, and back");
            if (!CarCatalog.Ready) { Check(false, "the catalog loads"); return; }
            string[] ways = { "way_natural", "way_turbo", "way_blower" };
            string world = BenchWorld(100f);
            foreach (var (what, size) in HandSizes)
            {
                var s = BenchLoad(world, out var car);
                var spec = CarCatalog.Get(car.specId);
                Check(spec.CanFitTurboKit, "(the test's car has all three ways)", spec.id);
                s.money = 400000; s.mechSkill = 100f;
                car.supercharged = car.turbo = false; Upgrades.SetStage(car, Upgrades.Kind.Power, 0);
                using (var p = new PageHand("tune", size, ("garageCarId", car.id)))
                {
                    Check(p.Has("ENGINE") && !p.Has("TURBO + BLOWER") && p.Says("3 WAYS OPEN"), what + ": one tile for the engine, it says three ways are open", p.Buttons());
                    Check(p.Press("ENGINE") && p.Get<string>("tab") == "enginepaths" && ways.All(p.Has), what + ": pressed: the three ways", p.Buttons());
                    Check(p.Overlap(ways) == null, what + ": none on another", p.Overlap(ways));
                    Check(p.Says("BLOWER + 4 STAGES") && !p.Says("SHOP AND YOU"), what + ": the blower's way: the blower and the stages, at the shop or by himself", p.Words().Replace('\n', '|'));
                    foreach (var r in EnginePaths.For(s, car, spec))
                        Check(p.Says(r.hp + " HP") && p.Says(MenuKit.Money(r.diy)) && p.Says(MenuKit.Money(r.shop)) && p.Says(r.closes) && p.Says(MenuKit.Money(r.back)),
                              what + ": " + r.name + ": its power, both prices, what it closes, what the way back costs", r.hp + " hp, " + r.diy + ", " + r.shop + ", " + r.days + " days, back " + r.back);
                    // the blower's way: the blower before the NA stages
                    Check(p.Press("way_blower") && p.Get<string>("partLine") == "supercharger" && p.Has("stage0") && p.Has("stage4"), what + ": SUPERCHARGED: the blower and the four stages in one chain", p.Buttons());
                    Check(p.Overlap("stage0", "stage1", "stage2", "stage3", "stage4", "way_diy", "BUY") == null, what + ": none on another", p.Overlap("stage0", "stage1", "stage2", "stage3", "stage4", "way_diy", "BUY"));
                    Check(p.Press("stage2") && p.Get<string>("partLine") == "engine_na" && p.Has("stage0"), what + ": a stage of it: the NA stage, the blower still before it", p.Get<string>("partLine"));
                    Check(p.Press("stage0") && p.Press("BUY") && car.supercharged, what + ": the blower bought", car.supercharged);
                    p.Call("GoBack");
                    Check(p.Get<string>("tab") == "enginepaths" && p.Says("YOURS: THE BLOWER IS ON") && p.Says("CLOSED: A BLOWER IS ON") && p.Says("OPEN UNDER YOUR BLOWER"), what + ": BACK: the ways; this one is his, the turbo's is closed", p.Words().Replace('\n', '|'));
                    Check(p.Press("way_turbo") && p.Has("REVERT") && !p.Has("BUY"), what + ": the closed way shows its stages and the way back to stock, nothing to buy", p.Buttons());
                    Check(p.Press("REVERT") && p.Press("REVERT") && !car.supercharged, what + ": back to stock, asked twice");
                    Check(p.Has("BUY"), what + ": and the kit can be had", p.Buttons());
                    int st = s.pendingParts.Count;
                    Check(p.Press("BUY") && car.turbo && s.pendingParts.Count == st + 1, what + ": ordered: the engine is on the turbo's way", s.pendingParts.Count);
                    p.Call("GoBack");
                    Check(p.Says("STAGE 1 READY") && p.Says("CLOSED: A TURBO KIT IS BOOKED") && p.Says("BACK TO STOCK: AFTER THAT JOB"), what + ": the page has the day it is ready, the others are closed", p.Words().Replace('\n', '|'));
                    Check(p.Press("way_blower") && p.Says("THE ENGINE HAS A TURBO KIT") && !p.Has("BUY"), what + ": the blower says why it cannot go on", p.Buttons());
                    p.Call("GoBack"); p.Call("GoBack");
                    Check(p.Get<string>("tab") == "tune", what + ": BACK twice: the shop", p.Get<string>("tab"));
                }

                // a turbo from the factory, and no figures without it (EngineNatural)
                s = BenchLoad(world, out _);
                var r34 = CarCatalog.All.First(c => c.IsTurbo && !c.IsBuiltToTune && c.WithoutTurbo == null);
                var sky = CarMarket.MakeOwnedCar(s, r34, 90, 40000f, r34.price);
                using (var p = new PageHand("enginepaths", size, ("garageCarId", sky.id)))
                {
                    Check(p.Has("way_turbo") && !p.Has("way_natural") && !p.Has("way_blower"), what + ": a factory turbo: its own way can be pressed", p.Buttons());
                    Check(p.Says("NOT OFFERED YET") && p.Says("no figures yet for this engine without its turbo") && (what == "a phone's" || p.Says("came from the factory with its turbo")) && p.Says("THE ONLY WAY OFFERED SO FAR"),   // (a phone's page has no line for that sentence)
                          what + ": the other two stand there, not offered yet, with the reason", p.Words().Replace('\n', '|'));
                    Check(p.Press("way_turbo") && p.Get<string>("partLine") == "engine_boost" && p.Has("stage4") && !p.Has("stage0"), what + ": pressed: its stages", p.Buttons());
                    p.Call("GoBack");
                    Check(p.Get<string>("tab") == "enginepaths", what + ": BACK: the engine's page", p.Get<string>("tab"));
                }
            }
        }
    }
}
