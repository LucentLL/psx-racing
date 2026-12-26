using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEngine;
using PSXRacing.LifeSim;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// DAMAGE: VISUAL ONLY (VisualOnly; owner 2026-12-25): the same crash on the same dice in FULL and in VISUAL ONLY, in the
    /// career and in the arcade - it looks the same and does nothing; saved, loaded, repaired, sold; a car with a FULL crash
    /// behind it keeps every one of its faults to the letter; FULL, VISUAL ONLY and FULL again inside one day; the row.
    /// PSX_VO_OUT = a folder: the career with a car dented for its look is written there for an older build's own test.
    /// </summary>
    public static partial class LifeSimSelfTest
    {
        public static void RunVisualOnly()
        {
            EditionParking.RecoverIfNeeded();
            log = new System.Text.StringBuilder();
            failures = 0;
            var editionWas = Edition.Simulated;
            Edition.Simulate(EditionKind.All);
            try { RunVisualOnlyTests(); }
            finally { Edition.Simulate(editionWas); }
            Line(failures == 0 ? "VISUAL ONLY SELF-TEST OK" : "VISUAL ONLY SELF-TEST FAILED (" + failures + ")");
            Debug.Log(log.ToString());
            System.IO.File.WriteAllText(System.IO.Path.Combine(Application.dataPath, "../PSXRacing_selftest_visualonly.txt"), log.ToString());
        }

        static void RunVisualOnlyTests()
        {
            var randomWas = Random.state;
            var end = InjuryFx.EndDriveOverride;
            bool onWas = DamageModel.On, crashWas = CrashStopGap.On, view = DamageView.On, look = DamageLook.On, body = DamageLook.BodyOn, lamps = DamageLook.LampsOn;
            string keyWas = LifeSimManager.SaveKey;   // (back at the end)
            try
            {
                DamageModel.On = CrashStopGap.On = DamageView.On = DamageLook.On = DamageLook.BodyOn = DamageLook.LampsOn = true;
                InjuryFx.EndDriveOverride = _ => { };
                VoUse(null);
                Guard(nameof(TestVisualCareer), TestVisualCareer);
                Guard(nameof(TestVisualArcade), TestVisualArcade);
                Guard(nameof(TestVisualDice), TestVisualDice);
                Guard(nameof(TestVisualCarried), TestVisualCarried);
                Guard(nameof(TestVisualOneDay), TestVisualOneDay);
                Guard(nameof(TestVisualSwitch), TestVisualSwitch);
                Guard(nameof(TestVisualSaves), TestVisualSaves);
                Guard(nameof(TestVisualRow), TestVisualRow);
            }
            finally
            {
                InjuryFx.EndDriveOverride = end;
                DamageModel.On = onWas; CrashStopGap.On = crashWas; DamageView.On = view; DamageLook.On = look; DamageLook.BodyOn = body; DamageLook.LampsOn = lamps;
                Random.state = randomWas;
                VoUse(null);                                   // (the scratch career goes...)
                LifeSimManager.UseCareerSave();
                VoField("saveKey").SetValue(null, keyWas);     // (...and the key is the one it was; what is under it loads when it is asked for, with the guard's own verdict)
            }
        }

        // ================= helpers =================
        const string VoScratch = "selftest.visualonly";
        static FieldInfo VoField(string name) => typeof(LifeSimManager).GetField(name, BindingFlags.NonPublic | BindingFlags.Static);

        /// <summary>This career is the live one (null: none is loaded), on this group's own scratch key, emptied first. The tests below read and
        /// write the save by hand, so they stop here if the manager is on any other key. They never go back to the player's in between.</summary>
        static void VoUse(LifeState s)
        {
            LifeSimManager.UseScratchSave(VoScratch);
            VoOnScratch();
            VoField("state").SetValue(null, s);
        }

        /// <summary>The scratch career's key; no other is ever handed out.</summary>
        static string VoOnScratch()
        {
            string k = LifeSimManager.SaveKey;
            if (!k.EndsWith("." + VoScratch)) throw new System.InvalidOperationException("the VISUAL ONLY tests are not on their scratch career");
            return k;
        }

        /// <summary>One crash of every kind: nose twice (the second a wreck), corner, door, roof, belly, bump stop, drop, roll, water,
        /// and a rim on a curb.</summary>
        static void VoCrash(DamageLedger L, float at)
        {
            L.PlantHit(DamageModel.ZFront, -1, -1, 4f, at);
            L.PlantHit(DamageModel.ZFront, -1, -1, 14f, at + 20f);
            L.PlantHit(DamageModel.ZCorner, 1, 1, 7f, at + 40f);
            L.PlantHit(DamageModel.ZSide, -1, -1, 9f, at + 60f);
            L.PlantHit(DamageModel.ZRear, 1, -1, 6f, at + 80f);
            L.PlantHit(DamageModel.ZRoof, 0, -1, 5f, at + 100f);
            L.PlantHit(DamageModel.ZUnder, 0, -1, 4f, at + 120f);
            L.Bottom(2, 10.5f, at + 140f);
            L.PlantDrop(11f, at + 160f);
            L.BankRoll(3, 6f, at + 180f);
            L.BankWater(true, at + 200f);
            L.Wheel(0, 2, 5f, "Curb", at + 220f);
        }

        /// <summary>PriceOff on one row at a time: a small dent takes its share, a big one on a dear car no more than its repair, a really
        /// damaged place is dented once, and with the rows gone the price is back.</summary>
        static void VoPrices(LifeState s, OwnedCar like)
        {
            var c = JsonUtility.FromJson<OwnedCar>(JsonUtility.ToJson(like));
            string family = FaultCatalog.FamilyOf(c);
            CarFault One(string id, float mag, float stage) { var f = FaultCatalog.MakeById(id, family); f.mag = mag; f.stage = stage; f.zone1 = DamageModel.ZFront; f.cause = FaultCause.Impact; return f; }
            int With(params CarFault[] rows) { c.faults = rows.ToList(); return CarMarket.CarValue(c); }
            int Ask(CarFault f) => FaultCatalog.GetQuote(s, c, f, FaultCatalog.Venue.Mechanic).price;
            int none = With();
            var small = One(VisualOnly.PanelId, 1f, 1f);
            Check(Mathf.Abs(none - With(small) - 0.01f * none) <= 1.5f, "a small dent takes its 1%", none + " -> " + With(small));
            c.catalogPrice = 120000; none = With();
            var glass = One(VisualOnly.GlassId, 40f, 3f);
            Check(Mathf.Abs(none - With(glass) - Mathf.Min(Ask(glass), VisualOnly.MostOff * none)) <= 1.5f && Ask(glass) < 0.4f * none, "a crushed roof on a dear car takes no more than its repair, not its 40%", $"{none} -> {With(glass)}, the shop asks {Ask(glass)}");
            var real = One(DamageModel.PanelId, 8f, 4f); var same = One(VisualOnly.PanelId, 8f, 4f);
            Check(With(real, same) == With(real), "a place that is really damaged is dented once", none + " -> " + With(real));
            Check(With() == none, "with the rows gone the price is back");
        }

        static bool VoLookOnly(IEnumerable<Row> rows) => rows.All(r => VisualOnly.Is(r.id) || WheelScuff.Is(r.id));
        static bool VoNothing(Outcome o) => o.bodyLoss == 0f && o.radiatorLoss == 0f && o.leakPctMin == 0f && o.alignSeverity == 0 && !o.flood && !o.hydrolock;
        static string VoRows(OwnedCar c) => string.Join(",", c.faults.Select(f => f.id + (f.hidden ? "(hidden)" : "")));

        /// <summary>The two looks side by side; a lamp dark in the first is broken and lit in the second.</summary>
        static bool VoSameLook(DamageLook.Look full, DamageLook.Look vis) =>
            full.zones == vis.zones && full.roof == vis.roof && full.panes == vis.panes && full.biasF == vis.biasF && full.biasR == vis.biasR &&
            full.roofSide == vis.roofSide && full.rash == vis.rash && vis.lampOut == 0 && vis.lampGlass == full.lampOut && full.lampGlass == 0;
        static string VoSay(DamageLook.Look k) => $"zones {k.zones.ToString("0.00")} roof {k.roof:0.00} panes {k.panes.ToString("0.00")} lamps out {k.lampOut} glass {k.lampGlass}";

        // ================= the career =================
        static void TestVisualCareer()
        {
            Line("VISUAL ONLY in the career: the same crashes on the same dice, FULL and VISUAL ONLY:");
            var spec = CrashSpec("jpn", 1990);
            if (spec == null) { Check(false, "a Japanese road car to crash"); return; }
            var s = LifeRules.SeedNewGame("VISUALCAREER", 25, LifeRules.DefaultJobIndex);
            Check(!s.damageVisualOnly && !VisualOnly.In(s), "a new career starts with FULL");
            var looks = new DamageLook.Look[2]; int priceFull = 0;
            for (int m = 0; m < 2; m++)
            {
                bool vis = m == 1;
                string say = vis ? "VISUAL ONLY: " : "FULL: ";
                s.fate = new CrashFate();
                s.damageVisualOnly = vis;
                var owned = DmgCar(s, spec, spec.id + "#vocareer" + m);
                if (!s.cars.Contains(owned)) s.cars.Add(owned);
                s.activeCar = owned.id;
                int v0 = CarMarket.CarValue(owned);
                float eng0 = owned.engine;
                var car = DmgBench(spec, out var temp, out var resp);
                try
                {
                    VoUse(s);
                    foreach (var p in DamageBank.Files()) System.IO.File.Delete(p);
                    DmgCareerDrive(owned, spec);
                    temp.radiatorCond = 90f;
                    Check(CrashStopGap.Arm(car) && resp.Damage != null && resp.Damage.Banks && resp.Damage.LookOnly == vis && resp.Damage.Acts == !vis && VisualOnly.Drives(resp) == vis,
                          say + "the drive is armed so");
                    var L = resp.Damage;
                    L.DrawOverride = () => DmgDice(0.05f);
                    float weep = temp.radiatorWeep;
                    VoCrash(L, 10f);
                    looks[m] = DamageLook.Read((List<CarFault>)null, L);
                    bool hurt = L.incidents.Any(i => i.injury != CrashFates.None || i.injScore > 0f);
                    if (!vis)
                    {
                        Check(L.Failed != DamageRules.FailNone && car.faultAccelMult == 0f && car.hitSteerPull != 0f && temp.radiatorWeep > weep && temp.Seized && hurt && CareerDrive.NeedsTow(car),
                              say + "it cannot go on: no power, it pulls, the radiator runs, the engine drowned, the driver is hurt, the truck is due",
                              $"fail {L.Failed}, pull {car.hitSteerPull:0.00}, weep {temp.radiatorWeep:0.000}");
                        Check(L.incidents.All(i => !i.look && i.outcome.rows.All(r => !VisualOnly.Is(r.id) && r.bar == 0)), say + "no row of the look's own");
                    }
                    else
                    {
                        Check(L.Failed == DamageRules.FailNone && car.faultAccelMult == 1f && car.hitSteerPull == 0f && temp.radiatorWeep == weep && temp.radiatorCond == 90f &&
                              temp.radiatorHit == 0f && !temp.Seized && !hurt && !CareerDrive.NeedsTow(car),
                              say + "it drives as before: full power, no pull, no leak, the engine runs, nobody hurt, no truck",
                              $"fail {L.Failed}, power {car.faultAccelMult:0.00}, pull {car.hitSteerPull:0.00}, weep {temp.radiatorWeep:0.000}, cond {temp.radiatorCond:0}");
                        Check(L.incidents.All(i => VoLookOnly(i.outcome.rows) && VoNothing(i.outcome) && i.look == (i.kind != DamageModel.KWheel)), say + "every hit left its look and nothing else",
                              string.Join(" ", L.incidents.SelectMany(i => i.outcome.rows).Select(r => r.id).Distinct()));
                    }
                    L.Flush(400f);
                    var files = DamageBank.Files();
                    int folded = DamageBank.FoldFiles(s);
                    // (a scraped belly, a hard landing, water: in VISUAL ONLY they leave nothing to see, and nothing is written of them)
                    int marks = L.incidents.Count(i => i.outcome.Any);
                    Check(files.Length == 1 && folded == marks && (vis ? marks < L.incidents.Count : marks == L.incidents.Count) && L.incidents.All(i => i.outcome.Any || i.dents == null || i.dents.Count == 0),
                          say + "banked, every hit that left something once; the others have no dent either", folded + " of " + marks + ", hits " + L.incidents.Count);
                    int v1 = CarMarket.CarValue(owned);
                    if (!vis) priceFull = v1;
                    if (vis)
                    {
                        Check(owned.faults.Count > 0 && owned.faults.All(f => VisualOnly.Is(f.id) || WheelScuff.Is(f.id)) && owned.faults.Where(f => VisualOnly.Is(f.id)).All(f => !f.hidden && f.diagnosed),
                              say + "on the car: rows of the look, all of them known", VoRows(owned));
                        Check(owned.carHP == 80f && owned.radiator == 80f && owned.engine == eng0 && owned.wreckHit == 0 && owned.title == 0 && !owned.engineBlown,
                              say + "body points, radiator, engine and title as they were", $"body {owned.carHP:0} radiator {owned.radiator:0} title {owned.title} wreck {owned.wreckHit}");
                        Check(!s.fate.dead && JsonUtility.ToJson(s.fate) == JsonUtility.ToJson(new CrashFate()), say + "no hospital, no write-off, no death");
                        int est = CrashFates.RepairEstimate(s, owned);
                        var all = owned.faults; owned.faults = all.Where(f => !VisualOnly.Is(f.id)).ToList();
                        int scuffs = CrashFates.RepairEstimate(s, owned), bare = CarMarket.CarValue(owned); owned.faults = all;
                        int shop = all.Where(f => VisualOnly.Is(f.id)).Sum(f => FaultCatalog.GetQuote(s, owned, f, FaultCatalog.Venue.Mechanic).price);
                        Check(v1 >= priceFull && est == scuffs && !CrashFates.IsWriteOff(est, v0), say + "no further down than FULL, and never a total loss (its estimate knows the scuffed rims alone, as ever)",
                              v0 + " -> " + v1 + ", FULL " + priceFull + ", estimate " + est);
                        Check(v1 < bare && bare - v1 <= shop && bare - v1 <= VisualOnly.MostOff * bare + 1f, say + "all its dents and glass take no more off the price than the shop asks for them, and no more than 15%",
                              $"{bare} without them, {v1} with them: {bare - v1} off, the shop asks {shop}");
                        float scraped = L.incidents.Where(i => !i.outcome.rows.Any(r => VisualOnly.Is(r.id))).Sum(i => i.outcome.paintLoss);
                        Check(Mathf.Abs(80f - scraped - owned.paint) < 0.01f && L.incidents.All(i => i.outcome.paintLoss == 0f || !i.outcome.rows.Any(r => VisualOnly.Is(r.id))), say + "a dented place wears no paint beside its row", $"paint 80 -> {owned.paint:0.0}");
                        VoPrices(s, owned);
                        var e = VisualOnly.RowIds.Select(FaultCatalog.Effect).ToList();
                        Check(e.All(x => x.accelMult == 1f && x.gripMult == 1f && x.brakeMult == 1f && x.steerPull == 0f && x.engineWearMult == 1f && x.shiftMult == 1f), say + "its rows do nothing on the road");
                        // the scuffs of the leg: paint, not the body (which would throw hidden faults on later drives)
                        owned.carHP = owned.paint = owned.engine = owned.tires = 100f;
                        foreach (bool lookLeg in new[] { true, false })
                        {
                            float hp = owned.carHP, paint = owned.paint;
                            DmgCareerDrive(owned, spec);
                            CrashStopGap.StampHandoff(resp);
                            bool stamped = RaceHandoff.DamageLookOnly;
                            RaceHandoff.DamageLookOnly = lookLeg;
                            RaceHandoff.ResultReady = true; RaceHandoff.FreeRoam = true; RaceHandoff.CommuteLeg = true; RaceHandoff.MetersDriven = 10f; RaceHandoff.DamageScore = 30f;
                            LifeRules.ApplyRaceResult(s);
                            Check(stamped && !RaceHandoff.DamageLookOnly && owned.paint < paint && (lookLeg ? owned.carHP == hp : owned.carHP < hp),
                                  lookLeg ? say + "the leg's scrapes cost paint and no body points" : "FULL: the same scrapes cost both, as before", $"body {hp:0.0} -> {owned.carHP:0.0}, paint {paint:0.0} -> {owned.paint:0.0}");
                        }
                    }
                    else
                        Check(owned.faults.Any(f => f.id == DamageModel.RadiatorId) && owned.carHP < 80f && owned.wreckHit != 0 && !owned.faults.Any(f => VisualOnly.Is(f.id)), say + "the car carries its faults", VoRows(owned));
                }
                finally
                {
                    foreach (var p in DamageBank.Files()) try { System.IO.File.Delete(p); } catch { }
                    if (InjuryFx.Active != null) Object.DestroyImmediate(InjuryFx.Active.gameObject);
                    TuneDrop(car);
                    RaceHandoff.ClearAll();
                    VoUse(null);
                }
            }
            Check(looks[0].Any && VoSameLook(looks[0], looks[1]), "both look the same, only the lamps are still lit behind their broken glass", VoSay(looks[0]) + " | " + VoSay(looks[1]));
        }

        // ================= the arcade =================
        static void TestVisualArcade()
        {
            Line("VISUAL ONLY in the arcade: as in the career, and nothing is banked:");
            var spec = CrashSpec("jpn", 1990);
            if (spec == null) { Check(false, "a Japanese road car to crash"); return; }
            int modeWas = ArcadeDamage.Mode;
            var looks = new DamageLook.Look[2];
            var ed = Edition.Simulated;
            try
            {
                ArcadeMode.Simulate(true);
                for (int m = 0; m < 2; m++)
                {
                    bool vis = m == 1;
                    string say = vis ? "VISUAL ONLY: " : "FULL: ";
                    ArcadeDamage.Mode = vis ? ArcadeDamage.Visual : ArcadeDamage.Full;
                    var car = DmgBench(spec, out var temp, out var resp);
                    try
                    {
                        bool armed = ArcadeDamage.Arm(car);
                        var L = resp.Damage;
                        Check(armed && L != null && !L.Banks && L.LookOnly == vis && L.Acts == !vis, say + "armed");
                        if (L == null) continue;
                        L.DrawOverride = () => DmgDice(0.05f);
                        VoCrash(L, 10f);
                        looks[m] = DamageLook.Read((List<CarFault>)null, L);
                        if (vis)
                            Check(L.Failed == DamageRules.FailNone && car.faultAccelMult == 1f && car.hitSteerPull == 0f && !temp.Seized && temp.radiatorHit == 0f && !ArcadeDamage.Dnf &&
                                  L.incidents.All(i => VoLookOnly(i.outcome.rows) && VoNothing(i.outcome)), say + "no DNF, no pull, no leak, full power");
                        else Check(L.Failed != DamageRules.FailNone && car.faultAccelMult == 0f && car.hitSteerPull != 0f, say + "a wreck, as before");
                    }
                    finally { TuneDrop(car); }
                }
                Check(looks[0].Any && VoSameLook(looks[0], looks[1]), "both look the same, only the lamps are still lit behind their broken glass", VoSay(looks[0]) + " | " + VoSay(looks[1]));
            }
            finally
            {
                ArcadeDamage.Mode = modeWas;
                ArcadeDamage.Dnf = false;
                ArcadeMode.Simulate(false);
                Edition.Simulate(ed);
                RaceHandoff.ClearAll();
            }
        }

        // ================= many hits =================
        static void TestVisualDice()
        {
            Line("VISUAL ONLY on 1500 random hits, each on the same dice as FULL:");
            var spec = CrashSpec("jpn", 1990);
            if (spec == null) { Check(false, "a Japanese road car to crash"); return; }
            var car = DmgBench(spec, out _, out var resp);
            int n = 0, hits = 0, wrong = 0, look = 0; string first = null;
            var rng = new System.Random(1225);
            try
            {
                for (int d = 0; d < 500; d++)
                {
                    var plan = new List<(int zone, int side, int corner, float dv, float[] dice)>();
                    for (int k = 0; k < 3; k++)
                    {
                        int zone = 1 + rng.Next(6), corner = zone == DamageModel.ZCorner ? rng.Next(4) : -1;
                        int side = zone == DamageModel.ZCorner ? (corner % 2 == 0 ? -1 : 1) : zone == DamageModel.ZSide ? (rng.Next(2) == 0 ? -1 : 1) : rng.Next(3) - 1;
                        plan.Add((zone, side, corner, 1f + 15f * (float)rng.NextDouble(), DamageModel.Draw(rng)));
                    }
                    var got = new DamageLook.Look[2];
                    for (int m = 0; m < 2; m++)
                    {
                        car.faultAccelMult = 1f; car.hitSteerPull = 0f;
                        var L = new DamageLedger(car, resp, false, 5) { bumper = CrashStopGap.Bumper.Plastic, LiveFx = m == 0, LookOnly = m == 1 };
                        float t = 10f;
                        foreach (var h in plan) { L.DrawOverride = () => h.dice; L.PlantHit(h.zone, h.side, h.corner, h.dv, t); t += 20f; }
                        got[m] = DamageLook.Read((List<CarFault>)null, L);
                        if (m == 0) { hits += L.Events; if (L.incidents.Any(i => i.look || i.outcome.rows.Any(r => VisualOnly.Is(r.id) || r.bar != 0))) { wrong++; first = first ?? "FULL carries a look " + d; } continue; }
                        n += L.incidents.Count;
                        if (!L.incidents.All(i => VoLookOnly(i.outcome.rows) && VoNothing(i.outcome) && i.fail == DamageRules.FailNone && i.injury == CrashFates.None) || car.faultAccelMult != 1f || car.hitSteerPull != 0f)
                        { wrong++; first = first ?? "drive " + d + " does something"; }
                    }
                    // (a cover whose bar alone had a row gets a dent row of its own: it may show a little more, never less)
                    bool least = got[1].zones.x >= got[0].zones.x - 1e-4f && got[1].zones.y >= got[0].zones.y - 1e-4f && got[1].zones.z == got[0].zones.z && got[1].zones.w == got[0].zones.w &&
                                 got[1].roof == got[0].roof && got[1].lampGlass == got[0].lampOut && got[1].lampOut == 0;
                    if (!least) { look++; first = first ?? "drive " + d + ": " + VoSay(got[0]) + " | " + VoSay(got[1]); }
                }
            }
            finally { TuneDrop(car); }
            Check(n == 1500 && hits > 500 && wrong == 0 && look == 0, "none pulls, leaks, wrecks or hurts; each shows at least what FULL shows", $"{n} hits, {hits} of them with a trace in FULL, {wrong} wrong, {look} look less" + (first != null ? "; first: " + first : ""));
        }

        // ================= a car that was in a FULL crash =================
        static void TestVisualCarried()
        {
            Line("a car with a FULL crash behind it, driven on in VISUAL ONLY:");
            var spec = CrashSpec("jpn", 1990);
            if (spec == null) { Check(false, "a Japanese road car to crash"); return; }
            var s = LifeRules.SeedNewGame("VISUALCARRIED", 25, LifeRules.DefaultJobIndex);
            s.money = 100000;
            var owned = DmgCar(s, spec, spec.id + "#vocarried");
            if (!s.cars.Contains(owned)) s.cars.Add(owned);
            s.activeCar = owned.id;
            var car = DmgBench(spec, out var temp, out var resp);
            try
            {
                VoUse(s);
                foreach (var p in DamageBank.Files()) System.IO.File.Delete(p);
                DmgCareerDrive(owned, spec);
                CrashStopGap.Arm(car);
                resp.Damage.DrawOverride = () => DmgDice(0.05f);
                resp.Damage.PlantHit(DamageModel.ZFront, -1, -1, 4f, 10f);
                resp.Damage.PlantHit(DamageModel.ZCorner, 1, 1, 4f, 30f);
                resp.Damage.Flush(40f);
                DamageBank.FoldFiles(s);
                List<string> Real() => owned.faults.Where(f => !VisualOnly.Is(f.id) && !WheelScuff.Is(f.id)).Select(f => JsonUtility.ToJson(f)).ToList();
                var before = Real();
                float hp = owned.carHP, rad = owned.radiator;
                Check(before.Count >= 4 && owned.faults.Any(f => f.id == DamageModel.LampId) && owned.faults.Any(f => f.id == DamageModel.RadiatorId), "it carries real faults", VoRows(owned));

                s.damageVisualOnly = true;
                resp.Damage = null; temp.radiatorWeep = 0f; car.faultAccelMult = 0.9f;
                CrashStopGap.Arm(car);
                Check(resp.Damage.LookOnly && temp.radiatorWeep > 0f, "VISUAL ONLY: the radiator that was holed in FULL still leaks", temp.radiatorWeep.ToString("0.000"));
                float weep = temp.radiatorWeep;
                resp.Damage.DrawOverride = () => DmgDice(0.05f);
                VoCrash(resp.Damage, 100f);
                Check(temp.radiatorWeep == weep && car.faultAccelMult == 0.9f && car.hitSteerPull == 0f, "the new hits change none of it");
                resp.Damage.Flush(400f);
                DamageBank.FoldFiles(s);
                var after = Real();
                Check(after.SequenceEqual(before) && owned.carHP == hp && owned.radiator == rad, "every real fault is there to the letter, none better, none worse, none new", before.Count + " and " + after.Count);
                Check(owned.faults.Any(f => f.id == VisualOnly.PanelId && f.zone1 == DamageModel.ZFront && f.stage > owned.faults.Find(r => r.id == DamageModel.PanelId && r.zone1 == DamageModel.ZFront).stage),
                      "the deeper dent of the same nose stands beside them on a row of its own");
                var lamp = owned.faults.Find(f => f.id == DamageModel.LampId);
                Check(!owned.faults.Any(f => f.id == VisualOnly.LampId && f.zone1 == lamp.zone1 && f.hitSide == lamp.hitSide) && (DamageLook.Read(owned.faults, null).lampOut & 1) != 0,
                      "the lamp that was out stays out");
                Check(VisualOnly.RealMag(owned, owned.faults.Find(f => f.id == VisualOnly.PanelId && f.zone1 == DamageModel.ZFront)) > 0f, "one place takes its price off once");

                // the repairs: one never does the other
                float hp1 = owned.carHP;
                var lookRow = owned.faults.Find(f => f.id == VisualOnly.PanelId && f.zone1 == DamageModel.ZFront);
                int looks = owned.faults.Count(f => VisualOnly.Is(f.id)), money = s.money;
                bool menuWas = HomeMenu.On; string refused;
                HomeMenu.On = false;      // (booked from the house, as the other tests do; with the menu on he has to stand at the shop's counter)
                try { refused = LifeRules.OrderRepair(s, owned, lookRow, FaultCatalog.Venue.Mechanic); }
                finally { HomeMenu.On = menuWas; }
                bool booked = refused == null && s.pendingParts.Count == 1 && s.money < money;
                s.day += 9;
                typeof(LifeRules).GetMethod("TickPendingParts", BindingFlags.NonPublic | BindingFlags.Static).Invoke(null, new object[] { s });
                Check(booked && !owned.faults.Any(f => f.id == VisualOnly.PanelId) && owned.faults.Count(f => VisualOnly.Is(f.id)) < looks && Real().SequenceEqual(before) && owned.carHP == hp1,
                      "the shop beats the dents out for money: no body points for it, the real faults still there", refused ?? "paid " + (money - s.money));
                var real = owned.faults.Find(f => f.id == DamageModel.PanelId);
                int glass = owned.faults.Count(f => f.id == VisualOnly.GlassId);
                LifeRules.FinishFaultRepair(s, owned, real);
                Check(!owned.faults.Any(f => f.id == DamageModel.PanelId) && owned.faults.Count(f => f.id == VisualOnly.GlassId) == glass && glass > 0, "and a repair of the real panel leaves the look's glass");
                foreach (var f in owned.faults.ToList()) if (owned.faults.Contains(f)) LifeRules.FinishFaultRepair(s, owned, f);
                CrashShape.Prune(owned);
                var dents = new List<Dent>();
                CrashShape.DentsOf(owned, null, float.PositiveInfinity, new Vector3(0.85f, 0.6f, 2.1f), dents);
                Check(owned.faults.Count == 0 && !DamageLook.Read(owned.faults, null).Any && dents.Count == 0, "with everything repaired the car is clean");
            }
            finally
            {
                foreach (var p in DamageBank.Files()) try { System.IO.File.Delete(p); } catch { }
                if (InjuryFx.Active != null) Object.DestroyImmediate(InjuryFx.Active.gameObject);
                TuneDrop(car);
                RaceHandoff.ClearAll();
                VoUse(null);
            }
        }

        // ================= the switch in the middle of a drive =================
        /// <summary>
        /// The owner, 2026-12-26 (PC144): "I still can't enable "visual only" car damage so I can test out crashing damage visuals
        /// without actually impacting how the car drives or ending a race." In a debug career, as his: a real hit, then VEHICLE
        /// DAMAGE on the bench turned in the middle of the drive, the worst crashes, OFF, and ON again.
        /// </summary>
        static void TestVisualSwitch()
        {
            Line("VEHICLE DAMAGE turned in the middle of a drive (a debug career):");
            var spec = CrashSpec("jpn", 1990);
            if (spec == null) { Check(false, "a Japanese road car to crash"); return; }
            var s = LifeRules.SeedNewGame("VISUALSWITCH", 25, LifeRules.DefaultJobIndex);
            s.debugMode = true;
            var owned = DmgCar(s, spec, spec.id + "#voswitch");
            if (!s.cars.Contains(owned)) s.cars.Add(owned);
            s.activeCar = owned.id;
            var car = DmgBench(spec, out var temp, out var resp);
            try
            {
                VoUse(s);
                foreach (var p in DamageBank.Files()) System.IO.File.Delete(p);
                var row = SettingsCatalog.Items(null).First(o => o.name == "DAMAGE");
                string Words() => DebugCarOps.RuleWord(s, DebugCarOps.RuleDamage) + "/" + row.value();
                string said = Words();
                for (int i = 0; i < 3; i++) { DebugCarOps.NextRule(s, DebugCarOps.RuleDamage); said += " " + Words(); }
                Check(said == "ON/FULL VISUAL ONLY/VISUAL ONLY OFF/OFF ON/FULL", "the bench's button goes ON, VISUAL ONLY, OFF, and SETTINGS > GAMEPLAY > DAMAGE says the same", said);
                said = Words();
                for (int i = 0; i < 3; i++) { row.apply(); said += " " + Words(); }
                Check(said == "ON/FULL VISUAL ONLY/VISUAL ONLY OFF/OFF ON/FULL", "and so the other way round", said);
                Check(DebugCarOps.DamageLookText.StartsWith("VISUAL ONLY") && DebugCarOps.RuleText(s, DebugCarOps.RuleDamage) == DebugCarOps.RuleOnText[DebugCarOps.RuleDamage] && DebugCarOps.RulesLine(s) == null, "with its own line for each");

                DmgCareerDrive(owned, spec);
                CrashStopGap.Arm(car);
                var L = resp.Damage;
                L.DrawOverride = () => DmgDice(0.05f);
                var score = typeof(CollisionResponder).GetMethod("Score", BindingFlags.NonPublic | BindingFlags.Instance);
                score.Invoke(resp, new object[] { 10f });
                L.PlantHit(DamageModel.ZFront, -1, -1, 4f, 10f);
                var real = L.PlantHit(DamageModel.ZCorner, 1, 1, 4f, 30f);
                float weep = temp.radiatorWeep, cond = temp.radiatorCond, pull = car.hitSteerPull, power = car.faultAccelMult;
                Check(weep > 0f && pull != 0f && !real.look, "ON: the nose leaks and it pulls", $"weep {weep:0.000}, pull {pull:0.00}, power {power:0.00}");
                string rows = string.Join(",", L.incidents.SelectMany(i => i.outcome.rows).Select(r => r.id + r.stage));

                DebugCarOps.NextRule(s, DebugCarOps.RuleDamage);      // the bench, in the middle of the drive: nothing is armed again
                var seen = L.PlantHit(DamageModel.ZCorner, 1, 1, 4f, 30.2f);
                Check(seen != real && seen.look && !real.look && resp.Damage == L, "VISUAL ONLY: the next touch of the same place, 0.2 s later, is a hit of its own", L.incidents.Count + " hits");
                score.Invoke(resp, new object[] { 30f });
                var before = new HashSet<Incident>(L.incidents.Where(i => !i.look));      // (the real ones, from before the switch, keep their bump on his head)
                VoCrash(L, 100f);
                foreach (int z in new[] { DamageModel.ZFront, DamageModel.ZRear, DamageModel.ZSide, DamageModel.ZRoof }) L.PlantHit(z, -1, -1, 45f, 400f + z * 20f);      // (100 mph)
                Check(L.Failed == DamageRules.FailNone && temp.radiatorWeep == weep && temp.radiatorCond == cond && car.hitSteerPull == pull && car.faultAccelMult == power && !temp.Seized &&
                      !CareerDrive.NeedsTow(car) && L.incidents.All(i => i.injury == CrashFates.None && (before.Contains(i) || i.injScore == 0f)) && InjuryFx.Active == null && !CarOut.Is(car),
                      "every sort of crash and 100 mph into a barrier: no end, no leak, no pull more, nobody hurt, no truck",
                      $"fail {L.Failed}, power {car.faultAccelMult:0.00}, pull {car.hitSteerPull:0.00}, weep {temp.radiatorWeep:0.000}, radiator {cond:0.00} {temp.radiatorCond:0.00}, seized {temp.Seized}, truck {CareerDrive.NeedsTow(car)}, out {CarOut.Is(car)}, hurt by {L.incidents.Count(i => i.injury != CrashFates.None)}, new ones he felt {L.incidents.Count(i => !before.Contains(i) && i.injScore != 0f)}");
                Check(string.Join(",", L.incidents.Where(i => !i.look && i.kind != DamageModel.KWheel).SelectMany(i => i.outcome.rows).Select(r => r.id + r.stage)) == rows, "what the real hits did stays as it was", rows);
                Check(DamageLook.Read((List<CarFault>)null, L).Any && L.incidents.Where(i => i.look).All(i => VoLookOnly(i.outcome.rows) && VoNothing(i.outcome)), "and the new ones are there to be seen");
                Check(L.barCrushed[DamageModel.ZRear], "(the rear bumper looks gone)");

                CrashStopGap.StampHandoff(resp);
                Check(!RaceHandoff.DamageLookOnly && RaceHandoff.DamageScore == 40f && RaceHandoff.DamageLookScore == 30f, "the leg's scrapes: 40, of them 30 only to look at", RaceHandoff.DamageScore + " " + RaceHandoff.DamageLookScore);
                float Loss(float all, float look)
                {
                    var o = DmgCar(s, spec, spec.id + "#voloss" + all); o.carHP = o.paint = 100f; if (!s.cars.Contains(o)) s.cars.Add(o);
                    string was = s.activeCar; s.activeCar = o.id;
                    DmgCareerDrive(o, spec);
                    RaceHandoff.ResultReady = true; RaceHandoff.FreeRoam = true; RaceHandoff.CommuteLeg = true; RaceHandoff.MetersDriven = 10f; RaceHandoff.DamageScore = all; RaceHandoff.DamageLookScore = look;
                    LifeRules.ApplyRaceResult(s);
                    s.activeCar = was;
                    return 100f - o.carHP;
                }
                float ten = Loss(10f, 0f), mixed = Loss(40f, 30f);
                Check(ten > 0f && Mathf.Abs(ten - mixed) < 0.001f, "the body pays for the 10 real ones alone", $"{ten:0.000} and {mixed:0.000}");
                RaceHandoff.CarId = owned.id;

                // one scrape along a barrier with the switch turned in it (the rub's own way in: DAMAGE's OneScrape, 12-26)
                var join = typeof(DamageLedger).GetMethod("JoinOrOpen", BindingFlags.NonPublic | BindingFlags.Instance);
                Incident Rub(int zone, int corner, float at)
                {
                    var i = (Incident)join.Invoke(L, new object[] { DamageModel.KHit, zone, 1, corner, at, false, true, "rail", true });
                    i.tLast = at;
                    if (i.dv < 2f) L.PlantHit(i.zone, i.side, i.corner, 2f, at, false, true);
                    return i;
                }
                DebugCarOps.NextRule(s, DebugCarOps.RuleDamage); DebugCarOps.NextRule(s, DebugCarOps.RuleDamage);      // (ON)
                var rub = Rub(DamageModel.ZSide, -1, 580f);
                bool one = Rub(DamageModel.ZCorner, 1, 580.3f) == rub && !rub.look && rub.band <= 1;
                DebugCarOps.NextRule(s, DebugCarOps.RuleDamage);                                                       // (VISUAL ONLY)
                var rub2 = Rub(DamageModel.ZCorner, 1, 580.6f);
                Check(one && rub2 != rub && rub2.look && Rub(DamageModel.ZSide, -1, 580.9f) == rub2 && !rub.look, "one scrape along a barrier, VISUAL ONLY in the middle of it: two hits, one real, one to look at",
                      $"before the switch {(one ? "one" : "more than one")} of band {rub.band}, after it look {rub2.look}, a hit of its own {rub2 != rub}");

                DebugCarOps.NextRule(s, DebugCarOps.RuleDamage);      // OFF
                var none = L.PlantHit(DamageModel.ZFront, -1, -1, 14f, 600f);
                Check(!none.look && !none.outcome.Any && L.Failed == DamageRules.FailNone, "OFF: the next one leaves nothing");
                DebugCarOps.NextRule(s, DebugCarOps.RuleDamage);      // ON
                Check(!L.LookOnly && L.barCrushed[DamageModel.ZFront] && !L.barCrushed[DamageModel.ZRear], "ON again: the bumper that only looked gone stands in the way again, the broken one does not");
                L.PlantHit(DamageModel.ZFront, -1, -1, 14f, 700f);
                Check(L.Failed != DamageRules.FailNone && car.faultAccelMult == 0f, "and a hard crash ends the drive, as ever", "fail " + L.Failed);
                DebugCarOps.NextRule(s, DebugCarOps.RuleDamage);
                L.PlantHit(DamageModel.ZRear, -1, -1, 5f, 800f);
                Check(L.LookOnly && L.Failed != DamageRules.FailNone && car.faultAccelMult == 0f, "VISUAL ONLY then does not mend it");
            }
            finally
            {
                foreach (var p in DamageBank.Files()) try { System.IO.File.Delete(p); } catch { }
                if (InjuryFx.Active != null) Object.DestroyImmediate(InjuryFx.Active.gameObject);
                TuneDrop(car);
                RaceHandoff.ClearAll();
                VoUse(null);
            }
        }

        // ================= FULL, VISUAL ONLY, FULL in one day =================
        static void TestVisualOneDay()
        {
            Line("FULL, VISUAL ONLY and FULL again inside one day:");
            var spec = CrashSpec("jpn", 1990);
            if (spec == null) { Check(false, "a Japanese road car to crash"); return; }
            var s = LifeRules.SeedNewGame("VISUALDAY", 25, LifeRules.DefaultJobIndex);
            var owned = DmgCar(s, spec, spec.id + "#voday");
            if (!s.cars.Contains(owned)) s.cars.Add(owned);
            s.activeCar = owned.id;
            var car = DmgBench(spec, out var temp, out var resp);
            try
            {
                VoUse(s);
                foreach (var p in DamageBank.Files()) System.IO.File.Delete(p);
                int day = s.day;
                void Drive(bool vis, int zone, float dv, float at)
                {
                    if (VisualOnly.In(s) != vis) VisualOnly.Toggle();
                    DmgCareerDrive(owned, spec);
                    resp.Damage = null; car.faultAccelMult = 1f; car.hitSteerPull = 0f; temp.radiatorWeep = 0f;
                    CrashStopGap.Arm(car);
                    resp.Damage.DrawOverride = () => DmgDice(0.05f);
                    resp.Damage.PlantHit(zone, 0, -1, dv, at);
                    // (changed in the pause menu of this very drive: at once, both ways. 12-26)
                    VisualOnly.Toggle();
                    bool turned = resp.Damage.LookOnly == !vis && VisualOnly.Drives(resp) == !vis;
                    VisualOnly.Toggle();
                    Check(turned && resp.Damage.LookOnly == vis, (vis ? "VISUAL ONLY" : "FULL") + ": a change in the menu counts at once");
                    resp.Damage.Flush(at + 5f);
                    DamageBank.FoldFiles(s);
                }
                Drive(false, DamageModel.ZRear, 4f, 10f);
                string rear = string.Join("\n", owned.faults.Select(f => JsonUtility.ToJson(f)));
                int real = owned.faults.Count;
                float hp = owned.carHP;
                Drive(true, DamageModel.ZFront, 8f, 100f);
                string looks = string.Join("\n", owned.faults.Skip(real).Select(f => JsonUtility.ToJson(f)));
                Check(owned.faults.Count > real && owned.faults.Skip(real).All(f => VisualOnly.Is(f.id)) && string.Join("\n", owned.faults.Take(real).Select(f => JsonUtility.ToJson(f))) == rear && owned.carHP == hp,
                      "the second drive adds its look to the first drive's faults", VoRows(owned));
                Check(owned.faults.Any(f => f.id == VisualOnly.PanelId && f.bar > 0), "(the look remembers how far the bumper went)");

                // back to FULL: the old dents do nothing
                if (VisualOnly.In(s)) VisualOnly.Toggle();
                DmgCareerDrive(owned, spec);
                resp.Damage = null; temp.radiatorWeep = 0f; car.hitSteerPull = 0f; car.faultAccelMult = 1f;
                CrashStopGap.Arm(car);
                var L = resp.Damage;
                Check(!L.LookOnly && L.Acts && !L.barCrushed[DamageModel.ZFront] && L.barCrushed[DamageModel.ZRear] && temp.radiatorWeep == 0f && car.hitSteerPull == 0f && car.faultAccelMult == 1f && !CareerDrive.NeedsTow(car),
                      "FULL again: the dents of VISUAL ONLY are dents - the bumper behind them is whole, nothing leaks, nothing pulls; the first drive's crushed rear bar is still crushed");
                // the wear rolls read the car as if they were not there
                var bare = JsonUtility.FromJson<OwnedCar>(JsonUtility.ToJson(owned));
                bare.faults.RemoveAll(f => VisualOnly.Is(f.id));
                int other = 0;
                for (int i = 0; i < 300; i++)
                {
                    Random.InitState(i); var a = FaultCatalog.RollWearFault(owned, "hp", i % 2 == 0);
                    Random.InitState(i); var b = FaultCatalog.RollWearFault(bare, "hp", i % 2 == 0);
                    if ((a != null ? a.id : "") != (b != null ? b.id : "")) other++;
                }
                Check(other == 0, "wear throws the same faults with the dents and without them (300 rolls)", other + " differ");
                L.DrawOverride = () => DmgDice(0.05f);
                var hit = L.PlantHit(DamageModel.ZFront, 0, -1, 4f, 200f);
                Check(hit.band == DamageModel.Band(DamageModel.ZFront, 4f, L.bumper, false, false, false), "a new hit on that nose counts as the first one", "band " + hit.band);
                L.Flush(210f);
                DamageBank.FoldFiles(s);
                Check(owned.faults.Any(f => f.id == DamageModel.PanelId && f.zone1 == DamageModel.ZFront && f.hidden) && owned.faults.Any(f => f.id == DamageModel.RadiatorId) && owned.carHP < hp &&
                      string.Join("\n", owned.faults.Where(f => VisualOnly.Is(f.id)).Select(f => JsonUtility.ToJson(f))) == looks && s.day == day,
                      "and makes its own faults, hidden as ever; the look's rows stand as they were; all in one day", VoRows(owned));
            }
            finally
            {
                foreach (var p in DamageBank.Files()) try { System.IO.File.Delete(p); } catch { }
                if (InjuryFx.Active != null) Object.DestroyImmediate(InjuryFx.Active.gameObject);
                TuneDrop(car);
                RaceHandoff.ClearAll();
                VoUse(null);
            }
        }

        // ================= the save =================
        static void TestVisualSaves()
        {
            Line("VISUAL ONLY in the save, in the views, at the shop and at a sale:");
            var spec = CrashSpec("jpn", 1990);
            if (spec == null) { Check(false, "a Japanese road car to crash"); return; }
            var s = LifeRules.SeedNewGame("VISUALSAVE", 25, LifeRules.DefaultJobIndex);
            s.money = 50000;
            var owned = DmgCar(s, spec, spec.id + "#vosave");
            var second = DmgCar(s, spec, spec.id + "#vosecond");
            foreach (var c in new[] { owned, second }) if (!s.cars.Contains(c)) s.cars.Add(c);
            s.activeCar = owned.id;
            s.damageVisualOnly = true;
            var car = DmgBench(spec, out _, out var resp);
            GameObject go = null;
            try
            {
                VoUse(s);
                foreach (var p in DamageBank.Files()) System.IO.File.Delete(p);
                DmgCareerDrive(owned, spec);
                CrashStopGap.Arm(car);
                resp.Damage.DrawOverride = () => DmgDice(0.05f);
                VoCrash(resp.Damage, 10f);
                resp.Damage.Flush(400f);
                string file = DamageBank.Files().Length == 1 ? System.IO.File.ReadAllText(DamageBank.Files()[0]) : "";
                DamageBank.FoldFiles(s);
                string rows = string.Join("\n", owned.faults.Select(f => JsonUtility.ToJson(f)));
                var was = DamageLook.Read(owned.faults, null);
                LifeSimManager.Save();
                string saved = PlayerPrefs.GetString(VoOnScratch());
                string vout = System.Environment.GetEnvironmentVariable("PSX_VO_OUT");
                if (!string.IsNullOrEmpty(vout))
                {
                    System.IO.Directory.CreateDirectory(vout);
                    System.IO.File.WriteAllText(System.IO.Path.Combine(vout, "career.json"), saved);
                    System.IO.File.WriteAllText(System.IO.Path.Combine(vout, "damagefile.json"), file);
                }
                var re = LifeSimManager.Reload();
                var back = re != null ? re.FindCar(owned.id) : null;
                Check(back != null && re.damageVisualOnly && string.Join("\n", back.faults.Select(f => JsonUtility.ToJson(f))) == rows && VoSay(DamageLook.Read(back.faults, null)) == VoSay(was),
                      "saved and loaded: the choice, every row and the look are the same", saved.Length + " characters");
                // a save from before the choice
                Check(saved.Contains("\"damageVisualOnly\":true"), "the choice is in the save");
                PlayerPrefs.SetString(VoOnScratch(), saved.Replace("\"damageVisualOnly\":true,", "").Replace(",\"damageVisualOnly\":true", ""));
                var old = LifeSimManager.Reload();
                Check(old != null && old.playerName == "VISUALSAVE" && !old.damageVisualOnly && old.cars.Count == re.cars.Count, "a save without it (every one so far) loads and reads FULL");
                PlayerPrefs.SetString(VoOnScratch(), saved);
                s = LifeSimManager.Reload();
                owned = s.FindCar(owned.id);

                // the garage's view: the lamp's glass is broken and it is lit
                go = new GameObject("VisualOnlyViewTest") { hideFlags = HideFlags.HideAndDontSave };
                var viewer = go.AddComponent<CarViewer>();
                viewer.ShowOwned(owned, spec);
                var r = viewer.BodyRenderer;
                var lo = DvVec(r, DamageLook.LampOutId);
                // (which lamps a hit on one side takes with it is the crash model's affair: DAMAGE-1224 leaves the far one whole)
                var glass = DamageLook.Read(owned.faults, null);
                bool lamps = glass.lampOut == 0 && glass.lampGlass != 0;
                for (int i = 0; i < 4; i++) lamps &= lo[i] == ((glass.lampGlass & 1 << i) != 0 ? DamageLook.LampLit : 0f);
                Check(DvOn(r) == 1f && lamps, "the garage shows the car dented, the glass of every lamp that was hit broken, all lit", "lamps " + lo + ", hit " + glass.lampGlass);
                DvCrash(s, second, 92001, DamageModel.ZFront, -1, 6f, (DamageModel.LampId, 1, DamageModel.ZFront, -1), (DamageModel.PanelId, 2, DamageModel.ZFront, -1));
                viewer.ShowOwned(second, spec);
                lo = DvVec(viewer.BodyRenderer, DamageLook.LampOutId);
                Check(lo.x == 1f && lo.y == 0f, "a lamp out in FULL is dark as before", "lamps " + lo);

                // words, classes, checks, parts
                Check(VisualOnly.RowIds.All(id => FaultClass.Of(id) == FaultClassKind.Body && !string.IsNullOrEmpty(FaultCatalog.EffectSummary(id)) && PhoneTexts.Has("say." + id) && PhoneTexts.Has("noun." + id) &&
                                                  Workbench.SubOf(id, out _) != null && !ShopTalk.Urgent(owned, "f:" + id)),
                      "every row has its class, its words for the phone, its place in the inspection, and none is urgent");
                Check(Spares.Covers(new SparePart { label = "STRAIGHT FENDER", upgradeKind = "" }, VisualOnly.PanelId) && Spares.Covers(new SparePart { label = "TAIL LIGHT + TRIM", upgradeKind = "" }, VisualOnly.LampId) &&
                      Spares.Covers(new SparePart { label = "SHELL PANELS, WHOLE CAR", upgradeKind = "" }, VisualOnly.GlassId), "the yard's parts cover them");
                foreach (var v in new[] { FaultCatalog.Venue.Diy, FaultCatalog.Venue.Mechanic, FaultCatalog.Venue.Dealer })
                    foreach (var f in owned.faults.Where(f => VisualOnly.Is(f.id)))
                    {
                        var q = FaultCatalog.GetQuote(s, owned, f, v);
                        if (q.price <= 0) Check(false, v + " has a price for " + f.id, q.price);
                    }
                int hidden = Inspection.HiddenCount(owned);
                Check(hidden == owned.faults.Count(f => f.hidden) && owned.faults.Where(f => f.hidden).All(f => WheelScuff.Is(f.id)), "an inspection has nothing of it left to find (a rim off a curb as ever)", hidden + " hidden: " + VoRows(owned));
                int cars = s.cars.Count, money = s.money;
                string no = CarMarket.QuickSell(s, owned);
                Check(no == null && s.cars.Count == cars - 1 && s.money > money, "and the car can be sold", no ?? "for " + (s.money - money));
                LifeSimManager.Save();
                Check(LifeSimManager.Reload().cars.Count == cars - 1, "saved and loaded without it");
            }
            finally
            {
                if (go != null) Object.DestroyImmediate(go);
                foreach (var p in DamageBank.Files()) try { System.IO.File.Delete(p); } catch { }
                if (InjuryFx.Active != null) Object.DestroyImmediate(InjuryFx.Active.gameObject);
                TuneDrop(car);
                RaceHandoff.ClearAll();
                VoUse(null);
            }
        }

        // ================= the row =================
        static void TestVisualRow()
        {
            Line("SETTINGS > GAMEPLAY > DAMAGE:");
            var screenWas = MenuKit.ScreenSizeOverride;
            bool pagingWas = SettingsPaging.On, hadEvents = Object.FindAnyObjectByType<UnityEngine.EventSystems.EventSystem>() != null;
            var ed = Edition.Simulated;
            var s = LifeRules.SeedNewGame("VISUALROW", 25, LifeRules.DefaultJobIndex);
            GameObject go = null;
            try
            {
                VoUse(s);
                var host = new SettingsHost { debugInfo = () => false, toggleDebugInfo = () => { }, openBench = () => { } };
                foreach (var h in new[] { null, host })
                {
                    var rows = SettingsCatalog.Items(h).Where(o => o.name == "DAMAGE").ToList();
                    Check(rows.Count == 1 && rows[0].tab == SettingsTab.Gameplay && rows[0].value() == "FULL" && rows[0].blurb == VisualOnly.Blurb, h == null ? "the front end has the row, on FULL" : "a drive's menu has it too");
                    rows[0].apply();
                    Check(s.damageVisualOnly && rows[0].value() == "VISUAL ONLY" && PlayerPrefs.GetString(VoOnScratch()).Contains("\"damageVisualOnly\":true"), "a press sets VISUAL ONLY, saved at once");
                    rows[0].apply();
                    Check(!s.damageVisualOnly && rows[0].value() == "FULL" && PlayerPrefs.GetString(VoOnScratch()).Contains("\"damageVisualOnly\":false"), "another sets FULL again");
                }
                Check(!VisualOnly.Blurb.Contains("\n") && VisualOnly.Blurb.Length <= 118, "its help is one short text", VisualOnly.Blurb.Length + " characters");
                // no row jumps to a second page and no word is cut, on every screen
                SettingsPaging.On = true;
                foreach (var size in SettingsScreens)
                {
                    MenuKit.ScreenSizeOverride = new Vector2(size.w, size.h);
                    SettingsPages.Main.Forget();
                    if (go != null) Object.DestroyImmediate(go);
                    go = new GameObject("VisualOnlyRowTest");
                    var panel = go.AddComponent<SettingsPanel>();
                    panel.host = host;
                    panel.OpenPage(0);
                    LeafThrough(panel, SettingsPages.Main, (int)SettingsTab.Gameplay, size.name);
                    panel.OpenPage((int)SettingsTab.Gameplay);
                    Check(RowNames(panel).Contains("DAMAGE"), size.name + ": DAMAGE is on GAMEPLAY's first page", string.Join(",", RowNames(panel)));
                    panel.Close();
                }
                // the arcade keeps its own three
                ArcadeMode.Simulate(true);
                var arcade = SettingsCatalog.Items(null).Where(o => o.name == "DAMAGE").ToList();
                Check(arcade.Count == 1 && arcade[0].value() == ArcadeDamage.Label, "the arcade shows its own OFF, VISUAL ONLY, FULL", arcade.Count > 0 ? arcade[0].value() : "none");
                ArcadeMode.Simulate(false);
                Edition.Simulate(EditionKind.City);
                Check(!SettingsCatalog.Items(null).Any(o => o.name == "DAMAGE"), "the CITY edition has no career and no such row");
                Edition.Simulate(ed);
                VoUse(null);
                Check(!VisualOnly.Offered && !SettingsCatalog.Items(null).Any(o => o.name == "DAMAGE"), "and none before a career is loaded");
            }
            finally
            {
                if (go != null) Object.DestroyImmediate(go);
                if (!hadEvents) { var e = Object.FindAnyObjectByType<UnityEngine.EventSystems.EventSystem>(); if (e != null) Object.DestroyImmediate(e.gameObject); }
                SettingsPages.Main.Forget();
                SettingsPaging.On = pagingWas;
                MenuKit.ScreenSizeOverride = screenWas;
                ArcadeMode.Simulate(false);
                Edition.Simulate(ed);
                RaceHandoff.ClearAll();
                VoUse(null);
            }
        }
    }
}
