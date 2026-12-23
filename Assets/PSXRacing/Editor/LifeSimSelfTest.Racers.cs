using PSXRacing;

namespace PSXRacing.EditorTools
{
    public static partial class LifeSimSelfTest
    {
        /// <summary>
        /// Owner, 2026-12-05: every catalog car wears one of his CURRENT models - no pack shell, no first build
        /// (CarModelLibrary.Own / RacerKeys). With the default switches: no catalog row and no car any race
        /// generates (street, arcade, events, clubs, blacklist, meets, the built-in grid) is on another shell.
        /// RacerPoolReport.Build draws them all.
        /// </summary>
        static void TestCarsOwnModels()
        {
            Line("every car on the owner's current models (12-05):");
            if (!CarModelLibrary.CarsOwnOn) { Line("  ..   PSX_CARS_OWN=0 in this run: skipped"); return; }
            RacerPoolReport.Build(out int notOwn, out int notLegal, out int seen);
            Check(notOwn == 0, "no catalog row wears a pack or first-build shell", notOwn);
            Check(seen > 1000 && notLegal == 0, "no generated race car does either (street, arcade, events, clubs, blacklist, meets, built-in grid)",
                  notLegal + " of " + seen);
            var spec = CarCatalog.All.Count > 0 ? CarCatalog.All[0] : null;
            Check(spec != null && CarModelLibrary.KeyFor(spec) == CarModelLibrary.KeyFor(spec), "a row's shell is deterministic");
            // cars3-1222: the few placed rows on a better fitting shell. A mistyped id would do nothing, silently.
            int fitOk = 0;
            foreach (var kv in CarModelLibrary.OwnFit)
            {
                var c = CarCatalog.Get(kv.Key);
                if (c != null && CarModelLibrary.OwnerShell(kv.Value) && CarModelLibrary.KeyFor(c) == kv.Value) fitOk++;
            }
            Check(fitOk == CarModelLibrary.OwnFit.Count, "the rows of OwnFit wear the shells it names", fitOk + " of " + CarModelLibrary.OwnFit.Count);
            // ...and a better body moves nothing else: no other row changes its shell, and the starter roll draws from the same cars.
            int moved = 0, kept = 0;
            foreach (var c in CarCatalog.All)
            {
                bool same = CarModelLibrary.KeyFor(c) == CarModelLibrary.KeyBeforeFit(c);
                if (CarModelLibrary.OwnFit.ContainsKey(c.id)) { if (!same) moved++; } else if (same) kept++;
            }
            Check(moved == CarModelLibrary.OwnFit.Count && kept == CarCatalog.All.Count - CarModelLibrary.OwnFit.Count,
                  "OwnFit changes its own rows and no other", moved + " moved, " + kept + " kept of " + CarCatalog.All.Count);
            var bz = CarCatalog.Get("sileighty__98");
            bool inPool = false;
            for (int b = 0; b < LifeSim.CarMarket.StarterBodies.Length; b++) foreach (var c in LifeSim.CarMarket.StarterPool(b)) if (c == bz) inPool = true;
            Check(bz != null && !inPool, "the SILEIGHTY's own body does not make it a starter (seeded careers roll the same car)");
            RaceHandoff.ClearAll();
        }
    }
}
