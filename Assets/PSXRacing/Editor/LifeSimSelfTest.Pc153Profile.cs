using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using PSXRacing.LifeSim;

namespace PSXRacing.EditorTools
{
    /// <summary>PC153, the player's page (slides 7 to 9) and the icons (12): what older careers bring along, what a race counts, where an icon ends up.</summary>
    public static partial class LifeSimSelfTest
    {
        static LifeState FromCopy(string env)
        {
            string file = System.Environment.GetEnvironmentVariable(env);
            return string.IsNullOrEmpty(file) || !File.Exists(file) ? null : JsonUtility.FromJson<LifeState>(File.ReadAllText(file));
        }

        static void TestDriverFile()
        {
            Line("THE PLAYER'S PAGE (owner, 12-31, slides 7-9)");
            // ---- his careers, as they were before anything was counted ----
            var s = FromCopy("PSX_PC152_SAVE");
            if (s == null) Line("  (no copy of his career here: not checked)");
            else
            {
                var f = DriverFile.Of(s);
                Check(f.late && f.since == s.day && f.races == 0 && f.miles == 0f, "his career: the road counts from today, and nothing is made up", "since " + LifeRules.LogDate(f.since));
                Check(f.bought == 1 && f.sold == 0 && f.placed == 1 && f.podiums == 1 && f.won == 500 && f.quits == 0, "one car bought, one race, first of eight, $500",
                    f.bought + "/" + f.sold + "/" + f.placed + "/" + f.podiums + "/$" + f.won);
                Check(f.When("win") == "JUN 5" && f.When("car") == "JUN 1" && f.When("club") == "" && f.cups.Count == 1 && f.cups[0].places[0] == 1 && !DriverFile.Swept(f.cups[0]),
                    "the firsts and the Rookie Cup so far", f.firsts.Count + " firsts, " + f.cups[0].name + " " + string.Join(",", f.cups[0].places));
                string was = JsonUtility.ToJson(f); DriverFile.Of(s); DriverFile.Of(s);
                Check(JsonUtility.ToJson(f) == was, "read again: nothing is counted twice");
                Check(DriverFile.Kind(s).word == "NOT KNOWN YET", "no opinion on nothing", DriverFile.Kind(s).why);
            }
            s = FromCopy("PSX_PC153_OLDER");
            if (s != null)
            {
                var f = DriverFile.Of(s);
                Check(f.placed == s.streetRacesTotal && f.placed == 5 && f.podiums == 4 && f.quits == 3 && f.won == 500 + 275 + 312 + 500 + 400, "the older one: five races, three given up, $1,987",
                    f.placed + "/" + f.podiums + "/" + f.quits + "/$" + f.won);
                Check(f.When("club") == "JUL 2" && f.When("race") == "JUN 2" && f.bought == 1 && f.sold == 0, "in the club since JUL 2", f.When("club") + ", bought " + f.bought);
            }

            // ---- a race from its flag ----
            LifeSimManager.UseScratchSave("selftest.pc153");
            LifeSimManager.StartNewGame("ROBIN", 25, LifeRules.DefaultJobIndex);
            s = LifeSimManager.State;
            LifeRules.SeedFallbackCar(s);
            var car = s.ActiveCar ?? s.cars[0]; s.activeCar = car.id;
            Check(s.file != null && !s.file.late && s.file.since == s.day, "a new career counts from its first day", s.file.since);
            void Race(int pos, float miles, int caused, int walls, float kmh)
            {
                RaceHandoff.ClearAll(); RaceHandoff.FromLifeSim = RaceHandoff.ResultReady = true; RaceHandoff.CarId = car.id; RaceHandoff.TrackIndex = 0;
                RaceHandoff.PurseWin = 500; RaceHandoff.FieldSize = 8; RaceHandoff.FinishPos = pos; RaceHandoff.MetersDriven = miles * LifeRules.MetersPerMile;
                DriveTally.Begin(); DriveTally.Set(caused, 1, walls, kmh);
                LifeRules.ApplyRaceResult(s); RaceHandoff.ClearAll();
            }
            int cash = s.money;
            Race(1, 4f, 0, 0, 200f); Race(3, 4f, 0, 0, 180f); Race(6, 4f, 1, 1, 190f);
            var g = DriverFile.Of(s); var mine = g.cars.Find(c => c.id == car.id);
            Check(g.races == 3 && g.clean == 2 && g.caused == 1 && g.taken == 3 && g.walls == 1 && Mathf.Abs(g.miles - 12f) < 0.01f, "three races: 12 miles, two of them clean", g.races + "/" + g.clean + "/" + g.miles);
            Check(g.podiums == 2 && g.placed == 3 && g.tracks.Count == 1 && Mathf.RoundToInt(g.topMph) == 124, "two podiums, one track, 124 mph", g.podiums + "/" + g.tracks.Count + "/" + g.topMph);
            Check(mine != null && mine.races == 3 && mine.wins == 1 && g.Favorite() == mine, "and the car has its own count", mine?.wins);
            Check(g.won - g.lost == s.money - cash, "the money of the page is the money of the account", (g.won - g.lost) + " / " + (s.money - cash));
            Check(DriverFile.Kind(s).word == "HARD BUT FAIR", "what they say", DriverFile.Kind(s).word + ": " + DriverFile.Kind(s).why);
            Race(8, 1f, 14, 0, 90f);
            Check(DriverFile.Kind(s).word.StartsWith("DIRTY") || DriverFile.Kind(s).word == "RECKLESS", "one wild night changes it", DriverFile.Kind(s).word + ": " + DriverFile.Kind(s).why);
            DriverFile.Of(s);
            var disk = JsonUtility.FromJson<LifeState>(JsonUtility.ToJson(s));
            Check(JsonUtility.ToJson(DriverFile.Of(disk)) == JsonUtility.ToJson(g), "saved and loaded: the same");

            // ---- the three doors, and the way back ----
            Playing(s);
            using (var p = new PageHand("main", new Vector2(2572, 1447)))
            {
                p.Press("PROFILE");
                Check(p.Get<string>("tab") == "profile" && p.Says("ROBIN") && p.Says("WHAT KIND OF DRIVER"), "MAIN has the way in", p.Get<string>("tab"));
                foreach (string t in new[] { "RACING", "CARS", "TROPHIES" }) { p.Press("PROFILE_" + t); Check(p.Get<string>("tab") == "profile" && p.Get<int>("pfView") > 0, t + " opens", p.Get<int>("pfView")); }
                Check((string)p.Call("ParentTab") == "main", "BACK: MAIN");
            }
            LifeHomeScreen.ProfileOn = false;
            try { using (var p = new PageHand("main", new Vector2(2572, 1447))) Check(!p.Has("PROFILE") && p.Has("HOUSE"), "LAB row off: MAIN as it was"); }
            finally { LifeHomeScreen.ProfileOn = true; }
        }

        static void TestDeskIcons()
        {
            Line("THE ICONS STAY WHERE HE PUTS THEM (owner, 12-31, slide 12)");
            var ids = new List<string> { "a", "b", "c", "d", "e", "f", "g", "h", "i", "j", "k", "bin" };
            var at = new Dictionary<string, Vector2Int>();
            LifeHomeScreen.PlaceIcons(ids, new List<string>(), 13, 9, at);
            Check(at["a"] == Vector2Int.zero && at["i"] == new Vector2Int(0, 8) && at["j"] == new Vector2Int(1, 0), "none moved: down the columns as ever", at["j"]);
            LifeHomeScreen.PlaceIcons(ids, new List<string> { "b:1,1", "c:0.5,0.5", "bin:1,1", "gone:0,0", "bad" }, 13, 9, at);
            Check(at["bin"] == new Vector2Int(12, 8) && at["b"] != at["bin"] && Mathf.Abs(at["b"].x - 12) + Mathf.Abs(at["b"].y - 8) == 1 && at["c"] == new Vector2Int(6, 4), "two for one place: the last one put there has it, the other stands beside it",
                at["b"] + " " + at["bin"]);
            foreach (var (c, r) in new[] { (13, 9), (9, 4), (4, 4), (3, 3) })
            {
                LifeHomeScreen.PlaceIcons(ids, new List<string> { "b:1,1", "c:0.5,0.5", "d:0.5,0.5", "bin:1,1", "a:0.98,1" }, c, r, at);
                Check(at.Count == ids.Count && at.Values.Distinct().Count() == ids.Count && at.Values.All(v => v.x >= 0 && v.y >= 0 && v.y < r), c + " x " + r + " places: everybody has one of his own, none under the taskbar");
            }
            LifeSimManager.UseScratchSave("selftest.pc153");
            LifeSimManager.StartNewGame("ROBIN", 25, LifeRules.DefaultJobIndex);
            var s = LifeSimManager.State;
            LifeRules.SeedFallbackCar(s); s.activeCar = s.cars[0].id; Playing(s);
            bool boots = DeskSet.Boots; DeskSet.Boots = false;
            try
            {
                using (var p = new PageHand("computer", new Vector2(2572, 1447), ("pcView", "desk")))
                {
                    var b = p.Find("icon_bin"); var drag = b != null ? b.GetComponent<PcDrag>() : null;
                    Check(drag != null && b.GetComponent<PcIconKeys>() != null, "an icon can be taken", p.Buttons());
                    p.Call("PutIcon", "bin", new Vector2(99f, 99f));
                    Check(s.pcIcons.Count > 3 && s.pcIcons[s.pcIcons.Count - 1] == "bin:1,1", "dropped at the far corner, everybody else written down where he stood", string.Join(" ", s.pcIcons));
                    p.Call("Rebuild");
                    var there = (RectTransform)p.Find("icon_bin").transform;
                    Check(there.anchoredPosition.x > 400f, "it is drawn there", there.anchoredPosition);
                    p.Call("PutIconBeside", "bin", p.Get<Dictionary<string, Vector2Int>>("iconAt")["bin"], Vector2Int.left);
                    Check(p.Get<Dictionary<string, Vector2Int>>("iconAt")["bin"].x == p.Get<int>("iconCols") - 2, "with the keys: one place to the left");
                }
                using (var p = new PageHand("computer", new Vector2(1280, 960), ("pcView", "desk")))
                {
                    Check(p.Get<Dictionary<string, Vector2Int>>("iconAt")["bin"].y == p.Get<int>("iconRows") - 1, "on a narrow screen: still at the bottom right");
                    p.Call("PcLineUp");
                    Check(s.pcIcons.Count == 0 && p.Get<Dictionary<string, Vector2Int>>("iconAt")["mine"] == Vector2Int.zero, "Line Up Icons: the row they came in");
                    p.Press("icon_mine");
                    Check(p.Get<string>("pcView") == "win" && p.Get<string>("pcWinKey") == "mine", "a click without moving still opens", p.Get<string>("pcView") + " " + p.Get<string>("pcWinKey"));
                }
            }
            finally { DeskSet.Boots = boots; }
        }
    }
}
