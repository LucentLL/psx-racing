using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using PSXRacing.LifeSim;
using PSXRacing.Town;

namespace PSXRacing.EditorTools
{
    /// <summary>GO AND SEE A CAR IN CHARLOTTE (LAB "cityvisit", 2026-12-26): where the adverts send him, and what the visit books.
    /// The drive itself is played by VisitPlayCheck.</summary>
    public static partial class LifeSimSelfTest
    {
        /// <summary>Only this one, for a shared sandbox: seconds, no scene build. Writes PSXRacing_selftest_cityvisit.txt (PSX_VISIT_OUT: there).</summary>
        public static void RunCityVisit()
        {
            log = new System.Text.StringBuilder(); failures = 0;
            var editionWas = Edition.Simulated;
            Edition.Simulate(EditionKind.All);
            try { Guard(nameof(TestCityVisit), TestCityVisit); }
            finally { Edition.Simulate(editionWas); }
            Line(failures == 0 ? "CITY VISIT SELF-TEST OK" : "CITY VISIT SELF-TEST FAILED (" + failures + ")");
            var to = System.Environment.GetEnvironmentVariable("PSX_VISIT_OUT");
            if (string.IsNullOrEmpty(to)) to = System.IO.Path.Combine(Application.dataPath, "..");
            System.IO.Directory.CreateDirectory(to);
            System.IO.File.WriteAllText(System.IO.Path.Combine(to, "PSXRacing_selftest_cityvisit.txt"), log.ToString());
        }

        static void TestCityVisit()
        {
            Line("cars for sale in Charlotte: the places, one afternoon, a game left there:");
            Check(!CityVisit.On && LabSwitches.Find("cityvisit") != null && !LabSwitches.Find("cityvisit").Default, "the LAB row is there, and off");
            var all = CitySpots.All;
            Check(all.Count(p => !p.IsLot) >= 4 && all.Count(p => p.IsLot) >= 2 && all.Length >= 6, "at least four houses and two car parks", all.Count(p => !p.IsLot) + " + " + all.Count(p => p.IsLot));
            Check(all.Select(p => p.Address).Distinct().Count() == all.Length && all.All(p => p.people.Length > 1), "an address and people of its own for each");

            var s = LifeRules.SeedNewGame("CITY VISIT", 30, LifeRules.DefaultJobIndex);
            int twice = 0, moved = 0, papers = 40, dear = 0, dearHouse = 0, trouble = 0, troubleDear = 0;
            var seen = new HashSet<int>();
            for (int i = 0; i < papers; i++)
            {
                s.newspaper.Clear();
                CarMarket.RefreshListings(s);
                foreach (var l in s.newspaper) CitySpots.Of(s, l);
                if (s.newspaper.Select(l => l.citySpot).Distinct().Count() != Mathf.Min(all.Length, s.newspaper.Count)) twice++;
                foreach (var l in s.newspaper)
                {
                    seen.Add(l.citySpot);
                    int was = l.citySpot; string who = CitySpots.Seller(l);
                    var back = JsonUtility.FromJson<CarListing>(JsonUtility.ToJson(l));
                    if (CitySpots.Of(s, back) != CitySpots.At(was) || CitySpots.Seller(back) != who) moved++;
                    if (l.problem.Length > 0) { trouble++; if (was <= 2) troubleDear++; }
                    else if (l.price >= 22000 && l.odoMiles < 180000f) { dear++; if (was <= 4) dearHouse++; }
                }
            }
            Check(twice == 0, "no two cars of one paper at one place", twice + " of " + papers + " papers");
            Check(moved == 0, "the advert keeps its place and its seller through the save");
            Check(seen.Count == all.Length, "every place is used", string.Join(" ", seen.OrderBy(x => x)));
            Check(dear == 0 || dearHouse >= dear * 0.6f, "the dear cars stand at the good houses", dearHouse + " of " + dear);
            Check(troubleDear <= trouble * 0.1f, "the ones with a problem do not", troubleDear + " of " + trouble);

            // the car that needs a tow: the advert says so, it stands at a house, it does not pull away; on a car park every car does
            CityVisit.On = true;
            try
            {
                int bad = 0, tow = 0, towLot = 0, towDrives = 0, keys = 0, lots = 0, lotTow = 0, said = 0;
                for (int i = 0; i < 160; i++)
                {
                    s.newspaper.Clear(); s.viewings.Clear();
                    CarMarket.RefreshListings(s);
                    s.newspaper.RemoveAll(l => l.shell);   // (life152: every one of them is towed: TestShells)
                    foreach (var l in s.newspaper) if (!l.isNew && l.problem.Length > 0 && i % 2 == 0) l.problem = "Bad transmission";
                    foreach (var l in s.newspaper)
                    {
                        var at = CitySpots.Of(s, l); var see = Viewings.Open(s, l, "paper");
                        if (l.problem == "Bad transmission") bad++;
                        if (Viewings.NeedsTow(l))
                        {
                            tow++; if (at.IsLot) towLot++; if (!Viewings.WontPullAway(see.car)) towDrives++;
                            if (Viewings.AskTestDrive(s, see)) keys++;
                            if (Viewings.AdSays(l) != l.problem && Viewings.TowOnly(see) != null) said++;
                        }
                        else if (at.IsLot) { lots++; if (Viewings.WontPullAway(see.car)) lotTow++; }
                    }
                }
                Check(tow > bad / 5 && tow < bad * 3 / 5, "some of the bad gearboxes need a tow", tow + " of " + bad);
                Check(said == tow && towDrives == 0 && keys == 0, "the advert and the seller say so, and nobody gets the keys", said + " said, " + towDrives + " drive, " + keys + " keys");
                Check(towLot == 0 && lots > 0 && lotTow == 0, "on a car park stands no car that cannot have come there", towLot + " + " + lotTow + " of " + lots);
                s.viewings.Clear();
            }
            finally { CityVisit.On = false; }

            // one afternoon: stamped at the car, paid by the drive home
            s.newspaper.Clear(); CarMarket.RefreshListings(s);
            var ad = s.newspaper[0];
            var v = Viewings.Open(s, ad, "paper");
            int slot = s.slotIndex, day = s.day;
            Viewings.ArriveInPerson(s, v);
            Check(v.visitDay == s.day && v.inCity && s.slotIndex == slot && s.day == day, "getting out at the car stamps the visit and spends nothing");
            // left there, loaded again: he is at home
            CityVisit.Over();
            s.activeViewing = v.key;
            CityVisit.AtHome(s, "home");
            Check(s.activeViewing == "", "a game left at the seller's starts at home, without him");
            Viewings.Arrive(s, v);
            s.activeViewing = v.key;
            CityVisit.AtHome(s, "home");
            Check(!v.inCity ? s.activeViewing == v.key : false, "the lot of its own keeps its door open, as before");
        }
    }
}
