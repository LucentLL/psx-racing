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
    }
}
