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
            RaceHandoff.ClearAll();
        }
    }
}
