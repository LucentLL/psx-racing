using System;
using System.IO;
using UnityEngine;
using PSXRacing.LifeSim;

namespace PSXRacing.EditorTools
{
    public static partial class LifePc148
    {
        /// <summary>PC153: the magazine's answer, the results, the player's page, the icons. PSX_PC152_SAVE = a copy of his career.</summary>
        public static void ShotsPc153()
        {
            LifeSimManager.UseScratchSave("Life148");
            string dir = Path.Combine(Out, "pc153"); Directory.CreateDirectory(dir);
            var sizes = new[] { ("owner", 2572, 1447), ("phone", 2340, 1080), ("4x3", 1280, 960) };
            string only = Environment.GetEnvironmentVariable("PSX_LIFE148_ONLY") ?? "", his = Environment.GetEnvironmentVariable("PSX_PC152_SAVE");
            int cut = 0;
            bool bootsWas = DeskSet.Boots, onlineWas = LifeHomeScreen.PcOnline;
            void Page(string label, string tab, Func<LifeState, (string, object)[]> set)
            {
                if (only != "" && !Array.Exists(only.Split(','), label.Contains)) return;
                LifeSimManager.StartNewGame("ROBIN", 25, LifeRules.DefaultJobIndex);
                var s = JsonUtility.FromJson<LifeState>(File.ReadAllText(his));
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
            LifeSimManager.UseScratchSave("Life148");
            try { DebugBenchPreview.ShootResults(dir, his, Environment.GetEnvironmentVariable("PSX_PC153_OLDER") ?? his, only); } finally { LifeSimManager.UseCareerSave(); }
            Debug.Log("[LifePc148] pc153 pages -> " + dir + (cut == 0 ? ", no label clipped" : ", CLIPPED " + cut));
        }
    }
}
