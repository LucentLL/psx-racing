using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEngine;
using PSXRacing.LifeSim;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// Docs/racer_pool.txt (owner, 2026-12-05: every catalog car wears one of his CURRENT models -
    /// CarModelLibrary.Own). Edit mode, no scene: the mapping old -> new, the rows placed by score
    /// (placeholders), rows per shell, the fit fences before | after, and every car the race code generates
    /// (street fields, arcade, events, clubs, blacklist, meets, the built-in grid) checked against
    /// CarModelLibrary.RacerKeys. The first two lines are the pass lines.
    /// -executeMethod PSXRacing.EditorTools.RacerPoolReport.Run
    /// </summary>
    public static class RacerPoolReport
    {
        const string OutPath = "Docs/racer_pool.txt";

        [MenuItem("Tools/PSX Racing/Racer Pool Report")]
        public static void Run()
        {
            var body = Build(out int notOwn, out int notLegal, out int checkedCars);
            var sb = new StringBuilder();
            sb.AppendLine("CATALOG ROWS NOT ON A CURRENT OWNER MODEL: " + notOwn);
            sb.AppendLine("RACERS NOT RACE-LEGAL: " + notLegal + "  (over " + checkedCars + " generated racer cars below)");
            sb.Append(body);
            string full = Path.Combine(Directory.GetParent(Application.dataPath).FullName, OutPath);
            Directory.CreateDirectory(Path.GetDirectoryName(full));
            File.WriteAllText(full, sb.ToString());
            Debug.Log("[RacerPoolReport] wrote " + OutPath + ": not own " + notOwn + ", racers not legal " + notLegal);
        }

        /// <summary>The round's whole edit-mode job: the hub table re-baked for the new (shell, car) pairs
        /// (ArchProbe.BakeExact), the mapping report, this report, then the LifeSim self-test.</summary>
        public static void RunJob()
        {
            var pre = Build(out int a, out int b, out _);
            string fence = pre.Split('\n').FirstOrDefault(l => l.StartsWith("FIT FENCES")) ?? "";
            Debug.Log("[RacerPoolReport] before the hub re-bake: not own " + a + ", racers not legal " + b + "; " + fence.Trim());
            ArchProbe.BakeExact();
            CarModelMappingReport.Dump();
            Run();
            LifeSimSelfTest.Run();
        }

        static string Shell(CarSpec c) => CarModelLibrary.KeyFor(c);
        static bool Own(string key) => CarModelLibrary.RacerKeys.Contains(key);

        /// <summary>The report body; <paramref name="notOwn"/> = catalog rows whose live shell is not one of
        /// the owner's current models, <paramref name="notLegal"/> = generated racer cars likewise.</summary>
        public static string Build(out int notOwn, out int notLegal, out int checkedCars)
        {
            var sb = new StringBuilder();
            notOwn = 0; notLegal = 0; checkedCars = 0;
            var all = CarCatalog.All.ToList();
            sb.AppendLine("switches: PSX_CARS_OWN " + (CarModelLibrary.CarsOwnOn ? "on" : "OFF") +
                          ", PSX_CARS1116 " + (CarModelLibrary.Cars1116On ? "on" : "OFF") + "; " + all.Count + " catalog rows");
            sb.AppendLine();

            // ---- the mapping --------------------------------------------------
            var moves = new SortedDictionary<string, SortedDictionary<string, int>>();
            var perShell = new SortedDictionary<string, int>();
            var placed = new List<string>();
            foreach (var c in all)
            {
                string o = CarModelLibrary.KeyFor(c, false), n = Shell(c);
                if (!Own(n)) { notOwn++; sb.AppendLine("  NOT OWN: " + c.name + " [" + n + "]"); }
                perShell[n] = (perShell.TryGetValue(n, out int k) ? k : 0) + 1;
                if (!moves.TryGetValue(o, out var to)) moves[o] = to = new SortedDictionary<string, int>();
                to[n] = (to.TryGetValue(n, out int m) ? m : 0) + 1;
                if (CarModelLibrary.IsPlaced(c))
                    placed.Add($"  {c.modelYear} {c.origin,-4} {c.drv,-3} {c.name}  :  {o} -> {n}");
            }
            sb.AppendLine("MOVES, per old shell: rows -> the owner's model (old shells that were already his stay)");
            foreach (var kv in moves)
            {
                bool kept = kv.Value.Count == 1 && kv.Value.ContainsKey(kv.Key);
                sb.AppendLine($"  {kv.Key,-18} {(kept ? "kept" : "->")} " +
                              string.Join(", ", kv.Value.Select(e => (kept ? "" : e.Key + " ") + "x" + e.Value)));
            }
            sb.AppendLine();
            sb.AppendLine("ROWS PER SHELL NOW (" + perShell.Count + " shells)");
            foreach (var kv in perShell.OrderByDescending(e => e.Value).ThenBy(e => e.Key))
                sb.AppendLine($"  {kv.Key,-18} {kv.Value,3}");
            sb.AppendLine();
            sb.AppendLine("PLACED BY SCORE (no direct twin) - placeholder until its own model exists (" + placed.Count + " rows):");
            foreach (var l in placed) sb.AppendLine(l);
            sb.AppendLine();

            // ---- the fit fences, old mapping | new --------------------------
            int clampOld = 0, pokeOld = 0, clampNew = 0, pokeNew = 0, hubsOld = 0, hubsNew = 0;
            foreach (var c in all)
            {
                for (int pass = 0; pass < 2; pass++)
                {
                    var d = CarModelLibrary.Load(CarModelLibrary.KeyFor(c, pass == 1));
                    if (d == null) continue;
                    var f = CarModelLibrary.Fit(d, c);
                    bool clamp = f.clampX || f.clampZ, poke = f.Pokes;
                    bool hub = ArchHubs.Get(f.tableKey) != null && ArchHubs.TryShellHubMax(f, 0, 0f, out _);
                    if (pass == 0) { if (clamp) clampOld++; if (poke) pokeOld++; if (!hub) hubsOld++; }
                    else { if (clamp) clampNew++; if (poke) pokeNew++; if (!hub) hubsNew++; }
                }
            }
            sb.AppendLine($"FIT FENCES (old mapping | new): !CLAMP {clampOld} | {clampNew}   !POKE {pokeOld} | {pokeNew}   " +
                          $"rows with no exact ArchHubs row (they use the per-shell ArchCeilings field) {hubsOld} | {hubsNew}");
            sb.AppendLine();

            // ---- every generated racer -------------------------------------
            int bad = 0, seen = 0;
            void Check(string where, IEnumerable<CarSpec> cars)
            {
                foreach (var c in cars)
                {
                    if (c == null) continue;
                    seen++;
                    if (!Own(Shell(c))) { bad++; sb.AppendLine("  NOT LEGAL (" + where + "): " + c.name + " [" + Shell(c) + "]"); }
                }
            }
            List<CarSpec> Handoff() => (RaceHandoff.OpponentSpecIds ?? "").Split(';')
                .Select(CarCatalog.Get).Where(x => x != null).ToList();

            var byPrice = all.Where(c => !c.IsRaceCar && !c.IsRallyCar).OrderBy(c => c.price).ToList();
            var players = new List<CarSpec>();
            foreach (float q in new[] { 0f, 0.1f, 0.2f, 0.25f, 0.35f, 0.5f, 0.6f, 0.75f, 0.85f, 0.95f, 1f })
                players.Add(byPrice[Mathf.Clamp(Mathf.RoundToInt(q * (byPrice.Count - 1)), 0, byPrice.Count - 1)]);
            var packRow = byPrice.FirstOrDefault(c => !Own(CarModelLibrary.KeyFor(c, false)) && CarModelLibrary.IsPlaced(c));
            if (packRow != null) players.Add(packRow);
            Random.InitState(1205);
            sb.AppendLine("STREET FIELDS (LifeRules.FillOpponentFieldFor), 50 draws each at tiers 0 and 3; distinct rival cars [shell]:");
            foreach (var p in players)
                foreach (int tier in new[] { 0, 3 })
                {
                    var distinct = new SortedDictionary<string, string>();
                    int empty = 0;
                    for (int i = 0; i < 50; i++)
                    {
                        RaceHandoff.ClearAll();
                        if (!LifeRules.FillOpponentFieldFor(p, p.price, tier)) { empty++; continue; }
                        var f = Handoff();
                        Check("street " + p.name, f);
                        foreach (var c in f) distinct[c.name] = Shell(c);
                    }
                    sb.AppendLine($"  {p.name} ({MenuKit.Money(p.price)}, was [{CarModelLibrary.KeyFor(p, false)}] now [{Shell(p)}]) tier {tier}: " +
                                  $"{distinct.Count} cars on {distinct.Values.Distinct().Count()} shells, {empty} empty draws");
                    sb.AppendLine("      " + string.Join("; ", distinct.Select(e => e.Key + " [" + e.Value + "]")));
                }
            sb.AppendLine();
            sb.AppendLine("ARCADE FIELDS (ArcadeMode.FillField, 7 rivals), 20 draws each: distinct shells");
            foreach (var p in players)
            {
                var shells = new SortedSet<string>();
                for (int i = 0; i < 20; i++)
                {
                    RaceHandoff.ClearAll();
                    if (!ArcadeMode.FillField(p, RaceField.MaxCars - 1)) continue;
                    var f = Handoff();
                    Check("arcade " + p.name, f);
                    foreach (var c in f) shells.Add(Shell(c));
                }
                sb.AppendLine($"  {p.name}: {string.Join(", ", shells)}");
            }
            RaceHandoff.ClearAll();
            sb.AppendLine();

            sb.AppendLine("EVENTS (Events.FieldFor, editions 0-3, every race): cars [shell] of edition 0");
            foreach (var ev in Events.All)
                for (int r = 0; r < ev.races.Length; r++)
                {
                    for (int ed = 0; ed < 4; ed++) Check("event " + ev.id, Events.FieldFor(ev, ed, r).cars);
                    var f0 = Events.FieldFor(ev, 0, r);
                    sb.AppendLine($"  {ev.id} R{r + 1}: " + string.Join("; ", f0.cars.Select(c => c.name + " [" + Shell(c) + "]")));
                }
            sb.AppendLine();

            sb.AppendLine("CLUBS (Clubs.MemberCar, every roster member):");
            foreach (var club in Clubs.All)
            {
                var cars = Clubs.Roster(club).Select(a => Clubs.MemberCar(club, a)).ToList();
                Check("club " + club.id, cars);
                sb.AppendLine($"  {club.id}: " + string.Join("; ", Clubs.Roster(club).Zip(cars, (a, c) =>
                    a + " " + (c != null ? c.name + " [" + Shell(c) + "]" : "-"))));
            }
            sb.AppendLine();

            sb.AppendLine("BLACKLIST (Blacklist.ResolveCar): car [old shell -> new shell]");
            foreach (var r in Blacklist.Rivals)
            {
                var c = Blacklist.ResolveCar(r);
                Check("blacklist " + r.alias, new[] { c });
                sb.AppendLine($"  #{r.startRank} {r.alias}: " +
                              (c != null ? c.name + " [" + CarModelLibrary.KeyFor(c, false) + " -> " + Shell(c) + "]" : "UNRESOLVED"));
            }
            sb.AppendLine();

            int meetCars = 0;
            for (int day = 1; day <= 14; day++)
            {
                var lot = CarMeets.Roster(null, day);
                meetCars += lot.Count;
                Check("meet day " + day, lot.Select(m => m.spec));
            }
            sb.AppendLine("MEETS (CarMeets.Roster, days 1-14): " + meetCars + " racers checked");
            sb.AppendLine();

            sb.AppendLine("BUILT-IN GRID (empty handoff / attract race: RaceHandoffApplier -> RacerPool.BuiltInField):");
            for (int track = 0; track < 4; track++)
            {
                var f = RacerPool.BuiltInField(null, RaceField.MaxCars - 1, 1009 + track * 7919);
                Check("built-in", f);
                sb.AppendLine($"  no player, track {track}: " + string.Join("; ", f.Select(c => c.name + " [" + Shell(c) + "]")));
            }
            foreach (var p in new[] { players[0], players[5], players[players.Count - 2] })
            {
                var f = RacerPool.BuiltInField(p, RaceField.MaxCars - 1, 1009);
                Check("built-in", f);
                sb.AppendLine($"  player {p.name}: " + string.Join("; ", f.Select(c => c.name + " [" + Shell(c) + "]")));
            }
            notLegal = bad; checkedCars = seen;
            return sb.ToString();
        }
    }
}
