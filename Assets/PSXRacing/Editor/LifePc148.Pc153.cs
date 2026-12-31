using System;
using System.IO;
using UnityEngine;
using PSXRacing.LifeSim;

namespace PSXRacing.EditorTools
{
    public static partial class LifePc148
    {
        /// <summary>A season later (made up): two clubs, cups, a car lost and the counting since June.</summary>
        static void Later(LifeState s)
        {
            var f = DriverFile.Of(s);
            f.races = 23; f.clean = 17; f.caused = 11; f.taken = 19; f.walls = 9; f.miles = 412.6f; f.topMph = 151f; f.topCar = s.ActiveCar.displayName; f.won += 38450;
            f.sold = 2; f.totaled = 1; f.kept = 1; f.podiums = 15; f.quits = 2; f.bought = 7;
            s.streetRacesTotal = 28; s.streetRacesWon = 16; s.streetRep = 47f; s.racingRep = 31f;
            f.cars.Add(new DriverCar { id = s.activeCar, spec = s.ActiveCar.specId, name = s.ActiveCar.displayName, miles = 268.2f, races = 15, wins = 11 });
            f.tracks.Clear(); for (int i = 0; i < TrackCatalog.Count && f.tracks.Count < 14; i++) if (TrackCatalog.Offered(i)) f.tracks.Add(TrackCatalog.At(i).id);
            foreach (var c in new[] { ("rookie", 153, new[] { 1, 1 }), ("fridaynight", 169, new[] { 2, 1 }) })
            { var ev = Events.ById(c.Item1); f.cups.Add(new DriverCup { key = c.Item1 + "#1", name = ev.name, day = c.Item2, street = ev.street, places = new System.Collections.Generic.List<int>(c.Item3) }); }
            f.cups.Add(new DriverCup { key = "x", name = "Touge Night", day = 180, street = true, places = new System.Collections.Generic.List<int> { 3, 5, 0 } });
            foreach (var (id, when) in new[] { ("cup", "JUN 6"), ("podium", "JUN 5"), ("car", "JUN 9"), ("club", "JUN 18"), ("list", "JUL 2") }) if (f.When(id) == "") f.firsts.Add(new DriverFirst { id = id, when = when });
            var v = Clubs.ById("vintage"); if (!Clubs.IsMember(s, v)) s.clubs.Add(new ClubStanding { id = "vintage", member = true });
            s.ActiveCar.title = CrashFates.TitleSalvage;
        }

        /// <summary>PC153: the magazine's answer, the results, the player's page, the icons. PSX_PC152_SAVE = a copy of his career.</summary>
        public static void ShotsPc153()
        {
            LifeSimManager.UseScratchSave("Life148");
            string dir = Path.Combine(Out, "pc153"); Directory.CreateDirectory(dir);
            var sizes = new[] { ("owner", 2572, 1447), ("phone", 2340, 1080), ("4x3", 1280, 960) };
            string only = Environment.GetEnvironmentVariable("PSX_LIFE148_ONLY") ?? "", his = Environment.GetEnvironmentVariable("PSX_PC152_SAVE");
            int cut = 0;
            bool bootsWas = DeskSet.Boots, onlineWas = LifeHomeScreen.PcOnline;
            void Page(string label, string tab, Func<LifeState, (string, object)[]> set, string file = null)
            {
                if (only != "" && !Array.Exists(only.Split(','), label.Contains)) return;
                LifeSimManager.StartNewGame("ROBIN", 25, LifeRules.DefaultJobIndex);
                var s = JsonUtility.FromJson<LifeState>(File.ReadAllText(file ?? his));
                typeof(LifeSimManager).GetField("state", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static).SetValue(null, s);
                var f = set(s);
                LifeSimManager.Save();
                Duty.lastNotice = null;
                int was = LifeHomePreview.clipCount;
                LifeHomePreview.Shoot(dir, label, tab, garageCar: s.activeCar, sizes: sizes, fields: f);
                cut += LifeHomePreview.clipCount - was;
            }
            // (13) his race in his own car, sent in; the answer some days later
            FootageUse Sent(LifeState s, string id, int want)
            {
                FootageShots.Use(s);
                var keep = RaceFootage.Saving;
                RaceFootage.Saving = () => { };
                try
                {
                    var u = RaceFootage.Send(s, Tapes.Shelf().Find(x => x.id == id), out string why);
                    if (u == null) { Debug.LogError("[LifePc148] not sent: " + why); return null; }
                    if (want >= 0) u.want = want;
                    u.car = s.ActiveCar.specId;
                    if (want >= 0) { s.day = u.answerDay; RaceFootage.Tick(s); }
                    return u;
                }
                finally { RaceFootage.Saving = keep; }
            }
            (string, object)[] None() => new (string, object)[0];
            (string, object)[] Site(string id) => new (string, object)[] { ("pcView", "site"), ("pcPlace", id) };
            try
            {
                DeskSet.Boots = false; LifeHomeScreen.PcOnline = true;
                Page("13_choice", "computer", s => { FootageShots.Use(s); return new (string, object)[] { ("pcView", "win"), ("pcWinKey", "footage"), ("tapeSel", "legal"), ("footChoose", true) }; });
                Page("13_sent", "computer", s => { Sent(s, "legal", -1); return new (string, object)[] { ("pcView", "win"), ("pcWinKey", "footage"), ("tapeSel", "legal") }; });
                Page("13_yes", "main", s => { Sent(s, "legal", 3); return None(); });
                Page("13_no", "main", s => { Sent(s, "legal", 0); return None(); });
                Page("13_site", "computer", s => { Sent(s, "legal", 3); foreach (var u in s.footage) u.seen = true; return Site(RaceFootage.LegalMagId); });
                Page("13_street", "computer", s =>
                {
                    Sent(s, "good", 2);
                    s.footage.Add(new FootageUse { way = 2, mag = RaceFootage.StreetMagId, day = s.day, answerDay = s.day, level = 1, seen = true, head = "SIDEWAYS AT BLUE RIDGE PARKWAY", title = "Blue Ridge Parkway, 3rd of 4", file = "mess" });
                    s.footage.Add(new FootageUse { way = 2, mag = RaceFootage.StreetMagId, day = s.day, answerDay = s.day + 3, waiting = true, title = "Chimney Rock, 1st of 4" });
                    foreach (var u in s.footage) u.seen = true;
                    return Site(RaceFootage.StreetMagId);
                });
                Page("13_mail", "mail", s => { Sent(s, "legal", 3); foreach (var u in s.footage) u.seen = true; return None(); });
            }
            finally { DeskSet.Boots = bootsWas; LifeHomeScreen.PcOnline = onlineWas; FootageShots.Done(); LifeSimManager.UseCareerSave(); }
            // (7-9) his own page: his career, the one with a club, and the same one a season later (that one is made up, for full cards)
            LifeSimManager.UseScratchSave("Life148");
            LifeHomePreview.afterStart = (screen, name) =>
            {
                foreach (var p in screen.GetComponentsInChildren<PSXRacing.People.PersonStage>(true)) { Canvas.ForceUpdateCanvases(); p.Show(PSXRacing.People.PersonLook.Default); p.Draw(); }
            };
            try
            {
                string old = Environment.GetEnvironmentVariable("PSX_PC153_OLDER") ?? his;
                (string, object)[] View(int k) => new (string, object)[] { ("pfView", k) };
                Page("7_main", "main", s => None());
                for (int i = 0; i < 4; i++)
                {
                    int k = i; string n = new[] { "overview", "racing", "cars", "trophies" }[i];
                    Page("7_his_" + n, "profile", s => View(k));
                    Page("7_club_" + n, "profile", s => View(k), old);
                    Page("7_later_" + n, "profile", s => { Later(s); return View(k); }, old);
                }
                Page("7_desk", "computer", s => new (string, object)[] { ("pcView", "desk") });
                if (only == "" || only.Contains("7_"))
                {
                    PauseMenu.PreviewProfileRow = true;
                    DebugBenchPreview.ShootPause(dir, "7_pause", sizes: sizes);
                }
            }
            finally { PauseMenu.PreviewProfileRow = false; LifeHomePreview.afterStart = null; LifeSimManager.UseCareerSave(); }
            LifeSimManager.UseScratchSave("Life148");
            try { DebugBenchPreview.ShootResults(dir, his, Environment.GetEnvironmentVariable("PSX_PC153_OLDER") ?? his, only); } finally { LifeSimManager.UseCareerSave(); }
            Debug.Log("[LifePc148] pc153 pages -> " + dir + (cut == 0 ? ", no label clipped" : ", CLIPPED " + cut));
        }
    }
}
