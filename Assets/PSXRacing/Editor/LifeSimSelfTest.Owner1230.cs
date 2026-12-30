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
            public object Call(string name, params object[] args) => typeof(LifeHomeScreen).GetMethod(name, Any).Invoke(screen, args);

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
            public string Buttons() => string.Join(", ", All<Button>().Select(b => b.name.StartsWith("Btn_") ? b.name.Substring(4) : b.name));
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
            int cars = 0, na = 0, turbo = 0, blown = 0, turboTop = 0, blowerTop = 0;
            string wrong = null, offRule = null, offCurve = null, offSum = null, offQuote = null, lowest = null;
            string stockLow = null;
            float worst = 1f, stockNear = 1f;
            foreach (var spec in CarCatalog.All)
            {
                if (spec.IsBuiltToTune || spec.hp <= 0) continue;
                cars++;
                var car = new OwnedCar { id = "paths", specId = spec.id, displayName = spec.id };
                var rows = EnginePaths.For(s, car, spec);
                bool nat = spec.CanFitTurboKit;
                if (nat) na++; else if (spec.IsTurbo) turbo++; else blown++;
                EnginePaths.Row n = rows[0], t = rows[1], b = rows[2];
                if (rows.Count != 3 || nat != (n.never == null) || (nat || spec.IsTurbo) != (t.never == null) || (nat || spec.IsSupercharged) != (b.never == null)) offRule = offRule ?? spec.id;
                EnginePaths.Now(car, spec, out int hpNow, out int nmNow);
                float near = Mathf.Min(hpNow / (float)CarSpec.ToHp(spec.hp), nmNow / (float)spec.peakTorqueNm);
                if (nat && (hpNow != CarSpec.ToHp(spec.hp) || Mathf.Abs(nmNow - spec.peakTorqueNm) > 1)) wrong = wrong ?? spec.id + " " + hpNow + "/" + CarSpec.ToHp(spec.hp) + " hp, " + nmNow + "/" + spec.peakTorqueNm + " Nm";
                if (near < stockNear) { stockNear = near; stockLow = spec.id + " " + hpNow + "/" + CarSpec.ToHp(spec.hp) + " hp, " + nmNow + "/" + spec.peakTorqueNm + " Nm"; }
                foreach (var r in rows)
                {
                    if (r.never != null) { if (r.line != null || r.never.Length < 20) offRule = offRule ?? spec.id; continue; }
                    float top = 0f; foreach (var v in r.curve) top = Mathf.Max(top, v.y);
                    if (Mathf.Abs(top - r.hp) > Mathf.Max(3f, r.hp * 0.04f)) offCurve = offCurve ?? spec.id + " " + r.path + ": " + r.hp + " hp, the curve " + top.ToString("0");
                    int quote = CarSpec.ToHp(spec.HpAtStage(Upgrades.MaxStage, r.path == EnginePaths.Path.Turbo));
                    if (r.path == EnginePaths.Path.Natural && r.hp != quote) offQuote = offQuote ?? spec.id + " " + r.hp + "/" + quote;
                    if (r.path == EnginePaths.Path.Turbo && r.hp / (float)quote < worst) { worst = r.hp / (float)quote; lowest = spec.id + " " + r.hp + " of " + quote; }
                    int diy = r.blowerPrice, days = 0;
                    for (int f = 0; f < Upgrades.MaxStage; f++) { var p = Upgrades.PlanFrom(s, car, spec, Upgrades.Kind.Power, f, r.path == EnginePaths.Path.Turbo && nat); diy += p.diyPrice; days += p.days; }
                    if (diy != r.diy || days != r.days || r.jobs != 4) offSum = offSum ?? spec.id + " " + r.path + " " + r.diy + "/" + diy;
                }
                if (nat && b.hp <= n.hp) wrong = wrong ?? spec.id + ": the blower adds nothing";
                if (t.most) turboTop++; if (b.most) blowerTop++;
            }
            Check(offRule == null && cars > 250, "each way is open where the shop's rules allow it, and says why where they do not", offRule ?? cars + " cars: " + na + " open to all three, " + turbo + " turbo, " + blown + " blown from the factory");
            Check(wrong == null, "a stock car makes its sheet's figures, and a blower adds to them", wrong);
            Check(stockNear > 0.9f, "a stock turbo's figures are near its sheet's (its boost is a little late for some torque peaks)", stockLow);
            Check(offQuote == null, "an NA build makes what the shop sold", offQuote);
            Check(offCurve == null, "the figure is the top of the curve that is drawn (within 4 %)", offCurve);
            Check(offSum == null, "price and days are the sum of the stages' own", offSum);
            Check(worst > 0.9f, "a turbo build's figure is what the boost at those revs gives: never far under the quoted one", lowest);
            Line("       most power: turbo on " + turboTop + " cars, blower on " + blowerTop);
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
                    foreach (var r in EnginePaths.For(s, car, spec))
                        Check(p.Says(r.hp + " HP") && p.Says(MenuKit.Money(r.diy)) && p.Says(MenuKit.Money(r.shop + r.blowerPrice)) && p.Says(r.closes) && p.Says(MenuKit.Money(r.back)),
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

                // his R34: a turbo from the factory
                s = BenchLoad(world, out _);
                var r34 = CarCatalog.All.First(c => c.id.Contains("skyline_gt_r") && c.id.Contains("r34") && c.IsTurbo && !c.IsBuiltToTune);
                var sky = CarMarket.MakeOwnedCar(s, r34, 90, 40000f, r34.price);
                using (var p = new PageHand("enginepaths", size, ("garageCarId", sky.id)))
                {
                    Check(p.Has("way_turbo") && !p.Has("way_natural") && !p.Has("way_blower"), what + ": a factory turbo: its own way can be pressed", p.Buttons());
                    Check(p.Says("There is no build without it") && p.Says("A blower does not go on top"), what + ": the other two stand there with the reason", p.Words().Replace('\n', '|'));
                    Check(p.Press("way_turbo") && p.Get<string>("partLine") == "engine_boost" && p.Has("stage4") && !p.Has("stage0"), what + ": pressed: its stages", p.Buttons());
                    p.Call("GoBack");
                    Check(p.Get<string>("tab") == "enginepaths", what + ": BACK: the engine's page", p.Get<string>("tab"));
                }
            }
        }
    }
}
