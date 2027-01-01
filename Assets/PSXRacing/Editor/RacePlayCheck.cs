using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using PSXRacing;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// A WHOLE FIELD RACING (tools\race-play-check.ps1): a venue with three AI
    /// rivals and the player on autopilot, raced for PSX_RACE_SECONDS, logging
    /// every hard hit (who, how fast, into what, where) and every retirement.
    /// Written for "all three opponents knocked out in the first half mile"
    /// (2026-09-27): the owner wants a car to retire in about half of races,
    /// more often late than early - never the whole field in a minute.
    /// </summary>
    public static class RacePlayCheck
    {
        internal static StringBuilder log;
        internal static int failures;

        /// <summary>One race of a run: where, at what traffic, which seed.</summary>
        internal struct Job { public string venue; public string traffic; public int seed; public bool trees, signs, poles; public string sky, arm; }
        internal static int SeedNow => current.seed;
        internal static string VenueNow => current.venue;
        static readonly Queue<Job> queue = new Queue<Job>();
        internal static Job current;
        /// <summary>More than one race in this Unity session
        /// (PSX_RACE_MATRIX): each race's report is APPENDED to the log file
        /// and one SUMMARY line per race goes to PSXRacing_race_matrix.txt.
        /// </summary>
        internal static bool matrix;
        static int totalFailures;

        static string ProjectDir => Path.GetDirectoryName(Application.dataPath);

        public static void Run()
        {
            EditionParking.RecoverIfNeeded();   // a killed edition build's park, back first
            queue.Clear();
            totalFailures = 0;
            // PSX_SPEEDBLUR = OFF / ZOOM / MOTION: the race under that blur,
            // FORCED for this session and never saved (the sandbox editor's
            // PlayerPrefs are the owner's own). Empty = his saved choice.
            string blurMode = System.Environment.GetEnvironmentVariable("PSX_SPEEDBLUR");
            int blurIndex = string.IsNullOrEmpty(blurMode)
                ? -1 : System.Array.IndexOf(SpeedBlurPrefs.Names, blurMode.Trim().ToUpperInvariant());
            SpeedBlurPrefs.Forced = blurIndex >= 0 ? (SpeedBlurMode?)blurIndex : null;
            if (blurIndex >= 0) Debug.Log("[RacePlay] SPEED BLUR forced to " + SpeedBlurPrefs.Label);
            // (STARTSIDE 12-22) two more fields, per race: the sky (snow = a day in January; rain, fog, - = the day's own) and
            // the arm (old = the rivals of PC136; new = every STARTSIDE rule; else letters: P patch grip, S side by side,
            // T traction): "BlueRidge:NONE:0:snow:old". (airace2 12-25) street = street racers + the edge + side by side;
            // letters W street racers, E the edge of the road.
            // PSX_RACE_MATRIX = "Venue:TRAFFIC:seed;Venue:TRAFFIC:seed;..." -
            // every race in ONE editor session (a Unity start per race was
            // most of the time a sweep took). Otherwise the one race the
            // PSX_RACE_VENUE / _TRAFFIC / _SEED variables name.
            string m = System.Environment.GetEnvironmentVariable("PSX_RACE_MATRIX");
            if (!string.IsNullOrEmpty(m))
            {
                foreach (var part in m.Split(';'))
                {
                    var f = part.Trim().Split(':');
                    if (f.Length == 0 || f[0].Length == 0) continue;
                    int sd = 0;
                    if (f.Length > 2) int.TryParse(f[2], out sd);
                    queue.Enqueue(new Job { venue = f[0], traffic = f.Length > 1 ? f[1] : "", seed = sd, trees = true, signs = true, poles = true,
                                            sky = f.Length > 3 ? f[3] : null, arm = f.Length > 4 ? f[4] : null });
                }
                matrix = true;
                File.WriteAllText(Path.Combine(ProjectDir, "PSXRacing_race_play_check.txt"), "");
            }
            else
            {
                // SEVERAL RACES IN ONE LAUNCH, the city's way (WP-08 review):
                // PSX_RACE_VENUES a comma list of venue ids, PSX_RACE_SEEDS a
                // comma list of seeds, and PSX_CITY_TREES / _SIGNS / _POLES
                // "1" (on, the default), "0" (off) or "ab" (every race twice,
                // on then off). One venue and one seed is the single race.
                string venues = System.Environment.GetEnvironmentVariable("PSX_RACE_VENUES");
                if (string.IsNullOrEmpty(venues)) venues = System.Environment.GetEnvironmentVariable("PSX_RACE_VENUE");
                if (string.IsNullOrEmpty(venues)) venues = "GillespieGap";
                string seeds = System.Environment.GetEnvironmentVariable("PSX_RACE_SEEDS");
                if (string.IsNullOrEmpty(seeds)) seeds = System.Environment.GetEnvironmentVariable("PSX_RACE_SEED");
                if (string.IsNullOrEmpty(seeds)) seeds = "0";
                string traffic = System.Environment.GetEnvironmentVariable("PSX_RACE_TRAFFIC") ?? "";
                string Mode(string key) { string v = System.Environment.GetEnvironmentVariable(key); return string.IsNullOrEmpty(v) ? "1" : v; }
                bool[] Ways(string mode) => mode == "ab" ? new[] { true, false } : new[] { mode != "0" };
                string treesMode = Mode("PSX_CITY_TREES"), signsMode = Mode("PSX_CITY_SIGNS"), polesMode = Mode("PSX_CITY_POLES");
                foreach (var v in venues.Split(','))
                    foreach (var sd in seeds.Split(','))
                    {
                        if (string.IsNullOrWhiteSpace(v) || !int.TryParse(sd.Trim(), out int seed)) continue;
                        foreach (bool tr in Ways(treesMode))
                            foreach (bool sg in Ways(signsMode))
                                foreach (bool pl in Ways(polesMode))
                                    queue.Enqueue(new Job { venue = v.Trim(), traffic = traffic, seed = seed, trees = tr, signs = sg, poles = pl });
                    }
                matrix = queue.Count > 1;
                if (matrix) File.WriteAllText(Path.Combine(ProjectDir, "PSXRacing_race_play_check.txt"), "");
            }
            StartNext();
        }

        /// <summary>The traffic level a name asks for (NONE, LIGHT, MEDIUM,
        /// HEAVY, RUSH / RUSHHOUR, or 0-4), or -1 for the hour's own.</summary>
        static int TrafficIndex(string name)
        {
            if (string.IsNullOrEmpty(name)) return -1;
            string n = name.Trim().ToUpperInvariant().Replace(" ", "").Replace("_", "");
            string[] names = { "NONE", "LIGHT", "MEDIUM", "HEAVY", "RUSHHOUR" };
            for (int i = 0; i < names.Length; i++) if (n == names[i]) return i;
            if (n == "RUSH") return 4;
            if (int.TryParse(n, out int k) && k >= 0 && k < names.Length) return k;
            return -1;
        }

        /// <summary>The arm's switches (airace2: street = street racers, the edge of the road and side by side together; W and E
        /// are the first two alone). Set before play and again in it: a saved LAB choice must not turn one back.</summary>
        static bool skillFromArm;
        internal static string FlipNote = "";
        static readonly string[] FlipRules = { "RivalSweep", "AirMode", "StopFaces", "NetOn", "LateOpen", "FailNeedsPush", "NeedsPush", "ChinRule", "BankRule", "OutOfSolidCap", "BuiltRule", "FloorRule" };
        internal static string SweepNote = "";
        /// <summary>The LAB page puts a row's chosen value back when a scene opens (ApplyPending): the choice goes with the arm.</summary>
        static void SweepRow(bool on)
        {
            System.Environment.SetEnvironmentVariable("PSX_RIVAL_SWEEP", on ? "1" : "0");
            var row = LabSwitches.Find("rivalsweep");
            var chosen = row != null ? row.GetType().GetField("chosen", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic) : null;
            if (chosen != null) chosen.SetValue(row, on);
        }

        internal static void ApplyArm()
        {
            string a = current.arm;
            if (a == null) return;
            // "...+J2", "...+J0" (last of all): RESET: CARS PASS THROUGH YOU on or off in that race; J1: on, and a wait of
            // 2.5 s for a gap before it (as it was for a morning). "J2", "J0" or "J1" alone: nothing else is set
            int gap = a.EndsWith("J1") ? 1 : a.EndsWith("J2") ? 2 : a.EndsWith("J0") ? 0 : -1;
            if (gap >= 0)
            {
                AIDriver.PlayerRejoinOn = gap > 0; RaceManager.PlayerRejoinHoldS = gap == 2 ? 0f : 2.5f;
                System.Environment.SetEnvironmentVariable("PSX_PLAYER_REJOIN", gap > 0 ? "1" : "0");
                var gr = LabSwitches.Find("playerrejoin");
                var gc = typeof(LabRow).GetField("chosen", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public);
                if (gr != null && gc != null) gc.SetValue(gr, gap > 0);
                a = a.Substring(0, a.Length - 2);
                if (a.EndsWith("+")) a = a.Substring(0, a.Length - 1);
                if (a.Length == 0) return;
            }
            // "street@0.84": that arm with a field of that skill (an easy, a middle, a hard race in one session)
            int skAt = a.IndexOf('@');
            if (skAt > 0) { System.Environment.SetEnvironmentVariable("PSX_RACE_SKILL", a.Substring(skAt + 1)); a = a.Substring(0, skAt); }
            else if (skillFromArm) System.Environment.SetEnvironmentVariable("PSX_RACE_SKILL", "");
            skillFromArm = skAt > 0;
            // "street+F": the curb and flip rules of the physics branch as well, where this tree has them; without it they are off
            // "...+X" (last): the put-back check, the rival with the most racers close behind it on its roof 40 s after the green (FlipOne)
            bool flipOne = a.EndsWith("+X"); if (flipOne) a = a.Substring(0, a.Length - 2);
            System.Environment.SetEnvironmentVariable("PSX_RACE_FLIPONE", flipOne ? "40" : "");
            // "street+V": PHYSICS' row RIVALS: NO GHOST BUMPS on in that race (rivals swept as the player's car is), where the tree has it
            bool sweep = a.EndsWith("+V"); if (sweep) a = a.Substring(0, a.Length - 2);
            var sw = typeof(CarController).GetField("RivalSweepOn", System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public);
            sw?.SetValue(null, sweep); SweepNote = sw == null ? "not in this tree" : sweep ? "ON" : "off";
            SweepRow(sweep);
            bool flip = a.EndsWith("+F"); if (flip) a = a.Substring(0, a.Length - 2);
            int found = 0;
            foreach (var t in typeof(AIDriver).Assembly.GetTypes())
                foreach (var name in FlipRules)
                {
                    var f = t.GetField(name, System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.DeclaredOnly);
                    if (f == null || f.IsLiteral || f.IsInitOnly) continue;
                    if (f.FieldType == typeof(bool)) { f.SetValue(null, flip); found++; }
                    else if (f.FieldType == typeof(int) && name == "AirMode") { f.SetValue(null, flip ? 1 : 0); found++; }
                }
            FlipNote = flip ? $"physics rules ON ({found} switches)" : $"physics rules off ({found} switches)";
            bool all = a == "new", street = a == "street", one = a != "old" && !all && !street;
            AIRoadGrip.On = all || (one && a.Contains("P"));
            AIDriver.SideBySideOn = all || street || (one && a.Contains("S"));
            AIDriver.TractionOn = all || (one && a.Contains("T"));
            AIDriver.StreetOn = street || (one && a.Contains("W"));
            AIDriver.EdgeOn = street || (one && a.Contains("E"));
            City.LineEase.On = street || (one && a.Contains("L"));
            AIDriver.RejoinOn = street || (one && a.Contains("R"));
            CollisionResponder.RubOn = street || (one && a.Contains("D"));   // door to door
            AIDriver.DropInOn = one && a.Contains("I");      // giving up a pass: a little slower than the car beside it, not to a stop
            AIDriver.FlatOutOn = one && a.Contains("F");     // a straight: what the car goes, not 68 m/s x skill
            AIDriver.WidePassOn = one && a.Contains("Z");    // passing traffic: the whole free lane, and faster
            AIDriver.LaneLookOn = one && a.Contains("H");    // whatever rule asks: not into the path of a slower car
            AIDriver.SideLookOn = one && a.Contains("G");    // leave room, but not into the back of a slower car
            AIDriver.MakeRoomOn = one && a.Contains("O");    // the car on the right lets one back in
            AIDriver.KeepRightOn = one && a.Contains("K");   // right of an oncoming car, and a way out of nose to nose
            AIDriver.CarryOn = one && a.Contains("C");   // the ground that is not there yet (PSX_CITY_COURSE=0 and PSX_RACE_TILES=0 to see it)
            AIDriver.ErrorLookOn = one && a.Contains("M");   // the planned error only: never part of "street"
            AIDriver.CityToo = true;                         // (an arm's rules count wherever it is raced)
            // the race's line is built at its load, before the runner sets the arm again: play mode's own statics read it here
            System.Environment.SetEnvironmentVariable("PSX_LINE_EASE", City.LineEase.On ? "1" : "0");
            // ...and with the statics kept from race to race (no domain reload) the LAB page put the row's old choice back when
            // the next scene opened (ApplyPending): the choice goes with the arm (Uptown, 12-25: the new line was never raced)
            var row = PSXRacing.LabSwitches.Find("lineease");
            var chosen = typeof(PSXRacing.LabRow).GetField("chosen", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic);
            if (row != null && chosen != null) chosen.SetValue(row, City.LineEase.On);
        }

        static void StartNext()
        {
            if (queue.Count == 0)
            {
                EditorApplication.Exit(totalFailures == 0 ? 0 : 1);
                return;
            }
            current = queue.Dequeue();
            log = new StringBuilder();
            failures = 0;
            string id = current.venue;
            PSXRacing.City.CityTrees.Enabled = current.trees;
            PSXRacing.City.CitySigns.Enabled = current.signs;
            PSXRacing.City.CityPoles.Enabled = current.poles;
            int index = -1;
            for (int i = 0; i < TrackCatalog.Count; i++)
                if (TrackCatalog.At(i).id == id) index = i;
            var scenes = EditorBuildSettings.scenes;
            int s = index >= 0 ? TrackCatalog.SceneIndex(index) : -1;
            if (s < 0 || s >= scenes.Length || !File.Exists(scenes[s].path))
            {
                log.AppendLine("race on " + id + ":");
                Check(false, "the venue " + id + " is built");
                Finish();
                StartNext();
                return;
            }
            log.AppendLine("race on " + id + ":");
            // The edition it plays AS (PSX_EDITION / -psxEdition; ALL by
            // default): a MAIN run races under MAIN's runtime rules.
            log.AppendLine("  edition " + Edition.Name(Edition.Current));
            if (matrix) log.AppendLine($"  seed {current.seed}, city trees {(current.trees ? "on" : "off")}, signs {(current.signs ? "on" : "off")}, poles {(current.poles ? "on" : "off")}");
            Check(Edition.Ships(TrackCatalog.At(index)), id + " is a venue this edition ships");
            EditorSceneManager.OpenScene(scenes[s].path);
            RaceHandoff.ClearAll();
            if (current.sky != null) System.Environment.SetEnvironmentVariable("PSX_WEATHER", current.sky == "-" ? "" : current.sky);
            if (current.arm != null)
            {
                ApplyArm();
                log.AppendLine($"  rivals: patch grip {AIRoadGrip.On}, side by side {AIDriver.SideBySideOn}, traction {AIDriver.TractionOn}, street racers {AIDriver.StreetOn}, edge {AIDriver.EdgeOn}, line eased {City.LineEase.On}, errors as errors {AIDriver.ErrorLookOn}, put back when clear {AIDriver.RejoinOn}, {FlipNote}");
            }
            Seasons.Invalidate();
            string sky = HandlingPlayCheck.ApplyEnvWeather();
            if (sky != null) Note(sky);
            RaceHandoff.FromLifeSim = true;
            RaceHandoff.TrackIndex = index;
            string hour = System.Environment.GetEnvironmentVariable("PSX_RACE_HOUR");
            // Any hour by its name (night, noon, dusk ...); morning by default.
            int hourIdx = TimeOfDay.Morning;
            for (int h = 0; h < TimeOfDay.All.Length; h++)
                if (!string.IsNullOrEmpty(hour) && string.Equals(TimeOfDay.All[h].name, hour, System.StringComparison.OrdinalIgnoreCase))
                    hourIdx = h;
            RaceHandoff.TimeOfDayIndex = hourIdx;
            if (current.sky == "snow") RaceHandoff.CalendarDay = 15;
            // PSX_RACE_DAY=20: the calendar day (a winter date: the season's dress)
            if (int.TryParse(System.Environment.GetEnvironmentVariable("PSX_RACE_DAY") ?? "", out int raceDay) && raceDay > 0) { RaceHandoff.CalendarDay = raceDay; log.AppendLine("  day " + raceDay); }
            log.AppendLine("  hour " + TimeOfDay.All[hourIdx].name);
            // THE TRAFFIC LEVEL (the owner's per-race toggle), by reflection so
            // this harness also runs against a build from before it existed -
            // the BASELINE a change is measured against. Absent there, the
            // hour's own traffic runs, and the log says so.
            int lvl = TrafficIndex(current.traffic);
            var fld = typeof(RaceHandoff).GetField("TrafficLevel",
                System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static);
            if (fld != null) fld.SetValue(null, lvl);
            log.AppendLine("  traffic " + (lvl < 0 ? "by the hour" : current.traffic.ToUpperInvariant()) +
                           (fld == null ? " (this build has no traffic setting: the hour's own)" : ""));
            var cars = CarCatalog.All;
            // Four cars of a price, like a booked race: the player's and the
            // next three in the catalog.
            int seed = current.seed;
            log.AppendLine("  seed " + seed);
            int b = Mathf.Clamp(20 + seed * 7, 0, cars.Count - 5);
            RaceHandoff.CarSpecId = cars[b].id;
            RaceHandoff.OpponentSpecIds = cars[b + 1].id + ";" + cars[b + 2].id + ";" + cars[b + 3].id;
            RaceHandoff.OpponentSkills = "1.0;0.95;0.9";
            // PSX_RACE_FIELD=8: a field of that many cars (player included,
            // RaceField.MaxCars at most) - the next ones in the catalog.
            if (int.TryParse(System.Environment.GetEnvironmentVariable("PSX_RACE_FIELD") ?? "", out int fieldN) && fieldN >= 2)
            {
                fieldN = Mathf.Min(fieldN, RaceField.MaxCars);
                int b0 = Mathf.Clamp(20 + seed * 7, 0, cars.Count - fieldN - 1);
                var fid = new List<string>(); var fsk = new List<string>();
                for (int k = 1; k < fieldN; k++) { fid.Add(cars[b0 + k].id); fsk.Add((1.0f - 0.03f * (k - 1)).ToString("0.00", System.Globalization.CultureInfo.InvariantCulture)); }
                RaceHandoff.CarSpecId = cars[b0].id;
                RaceHandoff.OpponentSpecIds = string.Join(";", fid);
                RaceHandoff.OpponentSkills = string.Join(";", fsk);
                log.AppendLine("  field of " + fieldN);
            }
            // PSX_RACE_CARS="player;rival;rival;rival" (catalog ids): a chosen
            // field instead of the seed's four - e.g. new shells as rivals.
            string pick = System.Environment.GetEnvironmentVariable("PSX_RACE_CARS");
            if (!string.IsNullOrEmpty(pick))
            {
                var ids = pick.Split(';');
                RaceHandoff.CarSpecId = ids[0];
                RaceHandoff.OpponentSpecIds = string.Join(";", ids, 1, ids.Length - 1);
                log.AppendLine("  field " + pick);
            }
            if (ClubMatchRace.On) ClubMatchRace.Hand(index);   // PSX_RACE_CLUBMATCH=1: two clubs, four against four (ClubMatchRace.cs)
            // PSX_RACE_SOLO=1: the field retired (a deck run's TIME TRIAL),
            // with the deck's best wiped so the run has to record one.
            if (System.Environment.GetEnvironmentVariable("PSX_RACE_SOLO") == "1")
            {
                RaceHandoff.Solo = true;
                log.AppendLine("  SOLO (time trial)");
                if (TrackCatalog.At(index).IsDeckRun) PSXRacing.City.DeckRun.ClearBest(TrackCatalog.At(index).deckWay, TrackCatalog.At(index).deckLeg);
            }
            ShippedTiles();
            EditorSettings.enterPlayModeOptionsEnabled = true;
            EditorSettings.enterPlayModeOptions = EnterPlayModeOptions.DisableDomainReload;
            EditorApplication.playModeStateChanged += OnState;
            EditorApplication.EnterPlaymode();
        }

        /// <summary>PSX_TILECACHE_DIR: a city race on a finished set of tiles, taken as this tree's whatever its sources say (as RaceStartCheck
        /// does): the course stands in seconds. Built live it took 25 minutes on a busy machine and the race never got its green (12-25).</summary>
        static void ShippedTiles()
        {
            string dir = System.Environment.GetEnvironmentVariable("PSX_TILECACHE_DIR") ?? "";
            if (dir.Length == 0 || City.CityTileCache.TileCount > 0) return;
            System.Runtime.CompilerServices.RuntimeHelpers.RunClassConstructor(typeof(CityTileBake).TypeHandle);
            if (System.Environment.GetEnvironmentVariable("PSX_CITY_WARMSHADERS") == "0") { City.CityShaderWarm.Enabled = false; System.Environment.SetEnvironmentVariable("PSX_CITY_WARMSHADERS", null); }
            var m = City.CityTileCache.Manifest.Load(dir);
            if (m == null) { Note("  NO TILES: no manifest in " + dir); return; }
            var own = City.CityTileCache.EditorFingerprint;
            City.CityTileCache.EditorFingerprint = () => m.fingerprint; City.CityTileCache.Reset();
            // this check's own three switches (all of them on, as they are without it) are not the bake's: out of the way while it is opened
            string[] mine = { "PSX_CITY_TREES", "PSX_CITY_SIGNS", "PSX_CITY_POLES" }; var were = new string[mine.Length];
            for (int i = 0; i < mine.Length; i++) { were[i] = System.Environment.GetEnvironmentVariable(mine[i]); if (were[i] == "1") System.Environment.SetEnvironmentVariable(mine[i], null); }
            bool on = City.CityTileCache.On;
            for (int i = 0; i < mine.Length; i++) System.Environment.SetEnvironmentVariable(mine[i], were[i]);
            Note((on ? "  tiles: " : "  NO TILES: ") + City.CityTileCache.Why);
            City.CityTileCache.EditorFingerprint = own;
        }

        static void OnState(PlayModeStateChange st)
        {
            if (st != PlayModeStateChange.EnteredPlayMode) return;
            EditorApplication.playModeStateChanged -= OnState;
            new GameObject("RacePlayCheckRunner").AddComponent<RacePlayCheckRunner>();
        }

        internal static void Check(bool ok, string what, object got = null)
        {
            if (!ok) failures++;
            log.AppendLine("  " + (ok ? "ok   " : "FAIL ") + what + (got != null ? "  [" + got + "]" : ""));
        }

        internal static void Note(string what) => log.AppendLine("  " + what);

        /// <summary>Objects in the scene named a barricade, a closure or a traffic cone (inactive ones too), and the
        /// first few names.</summary>
        internal static int RaceBarricades(out string what)
        {
            int n = 0; var names = new System.Text.StringBuilder();
            foreach (var t in Object.FindObjectsByType<Transform>(FindObjectsInactive.Include))
            {
                string nm = t.name;
                if (nm.IndexOf("Barricade", System.StringComparison.OrdinalIgnoreCase) < 0 &&
                    nm.IndexOf("Closure", System.StringComparison.OrdinalIgnoreCase) < 0 &&
                    nm.IndexOf("TrafficCone", System.StringComparison.OrdinalIgnoreCase) < 0) continue;
                if (n++ < 4) names.Append(nm).Append(' ');
            }
            what = n == 0 ? "none" : n + ": " + names.ToString().Trim();
            return n;
        }

        internal static void Finish()
        {
            // Under a forced SPEED BLUR: MOTION, say whether it ran: frames
            // smeared vs frames drawn sharp as cuts (grid, respawns, views).
            if (SpeedBlurPrefs.Forced == SpeedBlurMode.Motion)
                log.AppendLine("  note SPEED BLUR: MOTION " + MotionBlurFx.SmearedFrames + " frames with a motion, " +
                               MotionBlurFx.CutFrames + " drawn sharp as cuts");
            log.AppendLine(failures == 0 ? "RACE CHECK OK." : failures + " FAILURE(S).");
            totalFailures += failures;
            string path = Path.Combine(ProjectDir, "PSXRacing_race_play_check.txt");
            if (matrix) File.AppendAllText(path, log.ToString() + "\n");
            else File.WriteAllText(path, log.ToString());
            Debug.Log(log.ToString());
        }

        /// <summary>One machine-readable line per race (the sweep's table).</summary>
        internal static void Summary(string line)
        {
            log.AppendLine("SUMMARY " + line);
            File.AppendAllText(Path.Combine(ProjectDir, "PSXRacing_race_matrix.txt"), line + "\n");
        }

        /// <summary>This race is over: the next one, or the exit.</summary>
        internal static void Done()
        {
            Finish();
            if (!matrix || queue.Count == 0)
            {
                if (System.Environment.GetEnvironmentVariable("PSX_RACE_SELFTEST") == "1") totalFailures += CheckpointSelfTest.RunAll();
                EditorApplication.Exit(totalFailures == 0 ? 0 : 1);
                return;
            }
            EditorApplication.playModeStateChanged += OnExited;
            EditorApplication.ExitPlaymode();
        }

        static void OnExited(PlayModeStateChange st)
        {
            if (st != PlayModeStateChange.EnteredEditMode) return;
            EditorApplication.playModeStateChanged -= OnExited;
            // A frame for the editor to settle before the next scene opens.
            EditorApplication.delayCall += StartNext;
        }
    }

    public class RacePlayCheckRunner : MonoBehaviour
    {
        RaceManager rm;
        float t0;
        bool headless;
        bool steady; int frame0; float real0;   // (a fixed step of the race per frame, see Start)

        /// <summary>Every camera off, twice a second (the replay's and the
        /// HUD overlay's come and go).</summary>
        /// <summary>PSX_RACE_FILM=n (with a graphics device, PSX_HIDDEN_GFX=1): the first n planned errors as the player behind would
        /// see them, a frame each half second of the race from the moment the rival misses its brakes to three seconds after it is
        /// done. Screenshots/mistake/. The race's own camera, moved for the frame.</summary>
        IEnumerator FilmErrors(int most)
        {
            var on = new Dictionary<CarController, float[]>();   // since when (s), next frame (s), frames, last seen making it (s)
            System.IO.Directory.CreateDirectory("Screenshots/mistake");
            int films = 0;
            while (rm != null)
            {
                foreach (var c in rm.allCars)
                {
                    var ai = c != null && c != rm.playerCar ? c.GetComponent<AIDriver>() : null;
                    if (ai == null) continue;
                    if (!on.TryGetValue(c, out var s))
                    {
                        if (!ai.MakingMistake || films >= most) continue;
                        films++; on[c] = s = new[] { Time.time, Time.time, 0f, Time.time, films };
                    }
                    if (ai.MakingMistake) s[3] = Time.time;
                    if (Time.time < s[1] || Time.time > s[3] + 3f || s[2] >= 30f) continue;
                    s[1] += 0.5f; s[2]++;
                    var cam = Camera.main;
                    if (cam == null) continue;
                    Vector3 v = c.Body.linearVelocity; v.y = 0f;
                    Vector3 dir = v.sqrMagnitude > 9f ? v.normalized : c.transform.forward;
                    Vector3 eye = c.transform.position - dir * 7.5f + Vector3.up * 2.3f, at = c.transform.position + dir * 5f + Vector3.up * 0.7f;
                    string name = $"mistake/{RacePlayCheck.current.venue}_{s[4]:0}_{c.name.Replace(" AI", "")}_{s[2]:00}";
                    PSXScreenshotTool.ShotAs(cam, name, eye, Quaternion.LookRotation(at - eye));
                    int wp = rm.path.NearestIndex(c.transform.position, -1);
                    RacePlayCheck.Note($"  FILM {name} t {Time.time - s[0]:0.0} s wp {wp} {c.Body.linearVelocity.magnitude * 3.6f:0} km/h brake {c.brakeInput:0.0} gas {c.throttleInput:0.0} lat {ai.DebugRoadLat:+0.0;-0.0} {(ai.MakingMistake ? "in it" : "after it")}");
                }
                yield return null;
            }
        }

        /// <summary>PSX_RACE_RESETSHOTS=1, and a machine to draw with: the first three resets as his camera sees them (Screenshots/reset).</summary>
        System.Action<string> ResetShot()
        {
            if (headless || System.Environment.GetEnvironmentVariable("PSX_RACE_RESETSHOTS") != "1") return null;
            System.IO.Directory.CreateDirectory("Screenshots/reset");
            return n =>
            {
                var cam = Camera.main; if (cam == null) return;
                PSXScreenshotTool.ShotAs(cam, "reset/" + RacePlayCheck.current.venue + "_" + n, cam.transform.position, cam.transform.rotation);
                RacePlayCheck.Note($"  SHOT {n}, view {ChaseCamera.Current}, line on screen: {(rm.ResetWaits ? "WAITING FOR A GAP" : "none")}");
            };
        }

        IEnumerator FlipOne()
        {
            // PSX_RACE_FLIPONE=40: 40 s after the green the rival with the most racers close behind lies on its roof on the road, the field behind
            // it (what a flip does to it): how long until it drives again, where it is put back, who hits it there
            if (!float.TryParse(System.Environment.GetEnvironmentVariable("PSX_RACE_FLIPONE") ?? "", out float at) || at <= 0f) yield break;
            yield return new WaitForSeconds(at);
            // the rival with the most racers 60 to 350 m behind it and nobody nearer (a car stopped dead in front of another is a
            // crash no rule can help): a field that comes past one after the other. Asked again each second until there is one.
            CarController who = null; float best = -1f; int followers = 0;
            for (int tries = 0; tries < 200 && who == null; tries++)
            {
            if (tries > 0) yield return new WaitForSeconds(1f);
            foreach (var c in rm.allCars)
            {
                var p = c != null && c != rm.playerCar ? rm.GetProgress(c) : null;
                if (p == null || p.retired || p.finished) continue;
                int nb = 0; bool close = false;
                foreach (var o in rm.allCars) { var q = o != null && o != c ? rm.GetProgress(o) : null; if (q == null || q.retired) continue; float d = p.progress - q.progress; if (d > -15f && d < 60f) close = true; else if (d >= 60f && d < 350f) nb++; }
                if (close || nb < 2) continue;
                if (nb * 1e6f + p.progress > best) { best = nb * 1e6f + p.progress; who = c; followers = nb; }
            }
            }
            if (who == null) { RacePlayCheck.Note("FLIP CHECK: never a rival with two racers 60 to 350 m behind it and nobody nearer"); yield break; }
            yield return new WaitForFixedUpdate();
            var rb = who.Body; var ai = who.GetComponent<AIDriver>(); var resp = who.GetComponent<CollisionResponder>();
            rb.linearVelocity = Vector3.zero; rb.angularVelocity = Vector3.zero; rb.position += Vector3.up * 1.3f; rb.rotation = rb.rotation * Quaternion.Euler(0f, 0f, 180f);
            float t = Time.time, back = -1f, going = -1f; int hits0 = resp != null ? resp.HardHits : 0; Vector3 lay = rb.position, last = rb.position;
            string near = "", hit = ""; int waits0 = ai != null ? ai.RejoinWaits : 0, forced0 = ai != null ? ai.RejoinForced : 0;
            RacePlayCheck.Note($"FLIP CHECK {who.name}: on its roof at {t - t0:0} s with {followers} racers 60 to 350 m behind it, wp {rm.path.NearestIndex(rb.position)}, PUT BACK WHEN THE ROAD IS CLEAR {(AIDriver.RejoinOn ? "ON" : "off")}");
            while (Time.time - t < 60f && (going < 0f || Time.time - going < 6f))
            {
                yield return new WaitForFixedUpdate();
                if (back < 0f && who.transform.up.y > 0.8f && (rb.position - last).magnitude > 1.2f + rb.linearVelocity.magnitude * Time.fixedDeltaTime * 2f)
                {
                    back = Time.time;
                    float d = float.MaxValue; foreach (var o in rm.allCars) if (o != null && o != who && o.Body != null) { float dd = (o.Body.position - rb.position).magnitude; if (dd < d) { d = dd; near = $"{o.name} {dd:0} m away at {o.Body.linearVelocity.magnitude * 3.6f:0} km/h"; } }
                }
                if (hit.Length == 0 && resp != null && resp.HardHits > hits0) hit = $"HIT HARD {Time.time - t:0.0} s after the flip ({resp.WorstHit:0.0} m/s into {resp.WorstHitWhat})";
                if (going < 0f && who.transform.up.y > 0.7f && rb.linearVelocity.magnitude > 8f) going = Time.time;
                if (ai != null && ai.Retired) break;
                last = rb.position;
            }
            RacePlayCheck.Note($"FLIP CHECK {who.name}: {(back > 0f ? $"put back after {back - t:0.0} s, nearest {near}" : "NOT put back")}; {(going > 0f ? $"driving again after {going - t:0.0} s" : "NOT driving again in 60 s")}; waits for a gap {(ai != null ? ai.RejoinWaits - waits0 : 0)} (the last {(ai != null ? ai.RejoinLastS : 0f):0.0} s), set down with somebody coming {(ai != null ? ai.RejoinForced - forced0 : 0)}; {(hit.Length > 0 ? hit : "not hit")}{(ai != null && ai.Retired ? "; RETIRED" : "")}");
        }

        IEnumerator CamerasOff()
        {
            while (true)
            {
                foreach (var c in Camera.allCameras) if (c != null) c.enabled = false;
                // the cars' reflection probes render on their own (SubmitRenderRequest): with no device each one logged
                // "RenderTexture.Create failed" and a stack every frame, 0.9 GB of raceplay.log a race (aipass 11-17)
                foreach (var cr in Object.FindObjectsByType<CarReflections>()) if (cr != null) cr.enabled = false;
                yield return new WaitForSecondsRealtime(0.5f);
            }
        }

        /// <summary>...and with no device no camera may draw ONE frame: the first frames of the load drew before the race
        /// told the runner to switch them off, and in a snow scene the draw took the editor down (STARTSIDE 12-22: an
        /// access violation in RenderOffscreenCameras, 20 minutes into a session). After every LateUpdate, before the draw.</summary>
        [DefaultExecutionOrder(32000)]
        class NoDraw : MonoBehaviour
        {
            // ...and before the LateUpdates of the same frame: the reflections' one frame compiled the car paint for a picture
            // nobody sees, 5 to 9 minutes on a busy machine (airace2 12-25)
            void Awake() => LateUpdate();
            void Update() => LateUpdate();
            void LateUpdate()
            {
                foreach (var c in Camera.allCameras) if (c != null) c.enabled = false;
                foreach (var cr in Object.FindObjectsByType<CarReflections>()) if (cr != null) cr.enabled = false;
            }
        }

        IEnumerator Start()
        {
            DontDestroyOnLoad(gameObject);
            if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null) gameObject.AddComponent<NoDraw>();
            yield return null;
            yield return new WaitForFixedUpdate();
            rm = RaceManager.Instance;
            var car = rm != null ? rm.playerCar : null;
            RacePlayCheck.Check(rm != null && car != null && rm.path != null, "the scene has a race, a player and a path");
            if (rm == null || car == null) { Done(); yield break; }
            // NO BARRICADES in ANY race (owner 2026-11-16 ~21:00 and 11-17: "I asked for all road construction
            // barricades to be removed from races"): nothing named a barricade, closure or cone in the scene, city or
            // stage (Lake Lure's mouths were the last; CityRaceClosures is gone)
            RacePlayCheck.Check(RacePlayCheck.RaceBarricades(out string bwhat) == 0, "no barricade, closure or cone in this race's scene", bwhat);

            var deckVenue = TrackCatalog.At(RaceHandoff.TrackIndex);
            if (deckVenue.IsDeckRun) StartCoroutine(DeckWatch(car));
            if (deckVenue.IsDeckRun && deckVenue.deckLeg == PSXRacing.City.DeckRun.Down) StartCoroutine(RoofGridCheck());
            CollisionResponder.HitReported += OnHit;
            CollisionResponder.HitReportedOn += OnHitOn;
            RaceManager.Respawned += OnRespawn;
            // Repeatable per seed: the traffic laid at the green and the race's
            // incident roll both draw from here.
            int seedN = RacePlayCheck.current.seed;
            Random.InitState(9173 + seedN * 101);
            // PSX_RACE_TIMESCALE=3: the race in a third of the wall-clock time.
            // Physics keeps its fixed step (more steps per frame), so the
            // driving is the same; only the waiting goes.
            float scale = 1f;
            float.TryParse(System.Environment.GetEnvironmentVariable("PSX_RACE_TIMESCALE") ?? "1", out scale);
            Time.captureDeltaTime = 0f;
            Time.timeScale = Mathf.Clamp(scale, 0.25f, 8f);
            Debug.Log("[RacePlay] ears " + (RaceEar.Works() ? "WORK" : "REFUSED"));
            if (Time.timeScale > 1f) Time.maximumDeltaTime = 0.1f * Time.timeScale;
            RacePlayCheck.Note($"  time scale x{Time.timeScale:0.#}");
            // NO GRAPHICS DEVICE (-nographics): nothing can be drawn, and URP
            // logged "RenderTexture.Create failed" with a stack every frame -
            // 1.9 GB of raceplay.log in four races at an unpaced frame rate.
            // Cameras off (the race does not need them) and the frame rate
            // paced to 60 game-frames a second, so the per-frame half of the
            // game (lap counting, the HUD's clocks) steps as it does on a
            // screen.
            headless = SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null;
            if (headless)
            {
                QualitySettings.vSyncCount = 0;
                Application.targetFrameRate = Mathf.RoundToInt(60f * Time.timeScale);
                StartCoroutine(CamerasOff());
            }
            // a checkpoint race holds the countdown while its fields build: give it a minute on a busy machine
            float until = Time.realtimeSinceStartup + (rm.Checkpoints != null ? 60f : 15f);
            // (P0) a course preloaded LIVE in the editor takes minutes: PSX_RACE_HOLD=s waits that long
            if (float.TryParse(System.Environment.GetEnvironmentVariable("PSX_RACE_HOLD") ?? "", out float holdS) && holdS > 0f) until = Time.realtimeSinceStartup + holdS;
            float nextWatch = 0f, gridWorst = float.MaxValue; string gridWho = "-";
            while (rm.State == RaceManager.RaceState.Countdown && Time.realtimeSinceStartup < until)
            {
                // (P0) where the grid is while the countdown is held: the lowest car against its road
                // (P0) every car on its road from the spawn through the countdown: the lowest, every frame
                foreach (var c in rm.allCars)
                {
                    if (c == null || !c.gameObject.activeInHierarchy) continue;
                    float dyG = c.transform.position.y - rm.path.GetPoint(rm.path.NearestIndex(c.transform.position, -1, rm.path.Count)).y;
                    if (dyG < gridWorst) { gridWorst = dyG; gridWho = c.name; }
                }
                if (Time.realtimeSinceStartup >= nextWatch)
                {
                    nextWatch = Time.realtimeSinceStartup + 5f;
                    float worst = float.MaxValue; string who = "-";
                    foreach (var c in rm.allCars)
                    {
                        if (c == null) continue;
                        float dy = c.transform.position.y - rm.path.GetPoint(rm.path.NearestIndex(c.transform.position, -1, rm.path.Count)).y;
                        if (dy < worst) { worst = dy; who = c.name; }
                    }
                    var cw = PSXRacing.City.CityWorld.Active;
                    RacePlayCheck.Note($"  HOLD {Time.realtimeSinceStartup:0}s: lowest car {who} {worst:+0.00;-0.00} m against the path; course {(cw != null ? (cw.CourseProgress * 100f).ToString("0") + "%" : "-")}, {(cw != null ? cw.LiveTiles : 0)} live");
                }
                yield return null;
            }
            RacePlayCheck.Check(rm.State == RaceManager.RaceState.Racing, "the race goes live", rm.State);
            RacePlayCheck.Check(gridWorst > -2f, "every grid car on its road through the countdown", gridWho + " " + gridWorst.ToString("+0.00;-0.00") + " m against the path at its lowest");
            // (P0 11-23, PC61: "Charlotte levels aren't loading, falling through ground") every grid car
            // still on its road 10 s after the green
            StartCoroutine(OnRoadCheck(10f));
            RacePlayCheck.Note($"  road grip x{Seasons.RoadGripMult:0.00}, road {rm.path.roadWidth:0.0} m, two-way {(TrafficSystem.Instance != null && TrafficSystem.Instance.TwoWay)}");
            // PSX_RACE_VIEW=COCKPIT (race-play-check.ps1 -View Cockpit): the
            // race from the driver's seat, forced for the session and never
            // saved (PreviewView), with the driver's arms tallied at the end.
            bool cockpitView = string.Equals((System.Environment.GetEnvironmentVariable("PSX_RACE_VIEW") ?? "").Trim(), "cockpit",
                                             System.StringComparison.OrdinalIgnoreCase);
            if (cockpitView) { ChaseCamera.PreviewView(ChaseCamera.View.Cockpit); RacePlayCheck.Note("  camera forced to COCKPIT"); }
            CockpitInterior cabin = null;
            float wheelMax = 0f;

            // The player's own input stack OFF, not just told to stand down: it
            // still wrote the parking brake over the autopilot every tick, the
            // player sat on the grid, and the traffic - spawned and recycled
            // round the PLAYER - never went where the rivals raced.
            var input = car.GetComponent<PlayerCarInput>();
            if (input != null) { input.inputEnabled = false; input.enabled = false; }
            var tank = car.GetComponent<FuelTank>();
            if (tank != null) tank.percent = 100f;
            var auto = car.gameObject.AddComponent<AIDriver>();
            auto.path = rm.path;
            auto.skill = 0.9f;
            // Driven like the rivals, it must shift like them: the player's car
            // selects reverse on a held brake at a standstill, and the
            // autopilot, holding the brake behind a queue on a grade, drove it
            // backwards down Chimney Rock at 15 km/h ("WRONG WAY RX-7 Player").
            // The builder sets this false on every AI car for the same reason.
            car.allowReverse = false;
            // A CHECKPOINT RACE (PSX_CP_RACES): the autopilot routes like the rivals, and the gates are watched
            // PSX_RACE_LAPS=n (race-play-check -Laps): a circuit's laps for this run (Editor only)
            if (int.TryParse(System.Environment.GetEnvironmentVariable("PSX_RACE_LAPS") ?? "", out int lapsN) && lapsN > 0 && !rm.path.HasEnds)
            {
                rm.totalLaps = lapsN;
                if (rm.Checkpoints != null) rm.Checkpoints.SetLaps(lapsN);
                RacePlayCheck.Note("  laps forced to " + lapsN);
            }
            if (rm.Checkpoints != null) CheckpointRaceWatch.Begin(rm, car);
            LaneUseWatch.Begin(rm);   // cpfix 11-17: passes in the oncoming lane, near misses, the line back
            if (rm.Checkpoints != null && CheckpointTurnTrace.On) CheckpointTurnTrace.Begin(rm);   // cityai 11-25: junction turns traced (PSX_TT_OUT)

            // PSX_RACE_MISTAKE=0.3: hand every rival a driver error at that
            // fraction of the race (AIDriver.PlanMistake), to see what one does.
            var forced = System.Environment.GetEnvironmentVariable("PSX_RACE_MISTAKE");
            // "one@0.3": one rival only, the same one in every arm of a start value - as a real race has it - and nobody else's
            if (!string.IsNullOrEmpty(forced) && forced.StartsWith("one@") && float.TryParse(forced.Substring(4), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float mo))
            {
                var riv = new List<AIDriver>();
                foreach (var c in rm.allCars) { var ai = c != null && c != car ? c.GetComponent<AIDriver>() : null; if (ai != null) { ai.PlanMistake(-1f); riv.Add(ai); } }
                riv.Sort((x, y) => string.CompareOrdinal(x.name, y.name));
                if (riv.Count > 0) { var who = riv[RacePlayCheck.current.seed % riv.Count]; who.PlanMistake(mo); RacePlayCheck.Note($"  ONE PLANNED ERROR in this race: {who.name}, from {mo * 100f:0} % of it on, {(AIDriver.ErrorLookOn ? "the new one (brakes too late)" : "today's")}"); }
            }
            else if (!string.IsNullOrEmpty(forced) && float.TryParse(forced, out float mf))
                foreach (var c in rm.allCars)
                {
                    var ai = c != null && c != car ? c.GetComponent<AIDriver>() : null;
                    if (ai != null) ai.PlanMistake(mf);
                }
            // PSX_RACE_NOPLAN=1 (STARTSIDE 12-22): the race's own planned driver error off, so every retirement counted here
            // is a car that left the road or met another on its own.
            if (System.Environment.GetEnvironmentVariable("PSX_RACE_NOPLAN") == "1")
            {
                foreach (var c in rm.allCars) { var ai = c != null ? c.GetComponent<AIDriver>() : null; if (ai != null) ai.PlanMistake(-1f); }
                RacePlayCheck.Note("  no planned driver error in this run");
            }
            var wasMaking = new Dictionary<AIDriver, bool>();
            int unplanned = 0;

            float seconds = 150f;
            float.TryParse(System.Environment.GetEnvironmentVariable("PSX_RACE_SECONDS") ?? "150", out seconds);
            t0 = Time.time;
            // A BUSY MACHINE MUST NOT CHANGE THE RACE (airace2, 12-25: the owner played beside it and a frame grew to 0.3 s of the
            // race: gates, routes and rulers, once a frame, came every 10 m). Without a screen every frame is 1/60 s of the race
            // from the green on, however long the machine takes for it. PSX_RACE_STEADY=0: paced by the clock, as before.
            steady = headless && System.Environment.GetEnvironmentVariable("PSX_RACE_STEADY") != "0";
            if (steady) { Application.targetFrameRate = -1; Time.captureDeltaTime = 1f / 60f / Time.timeScale; }
            frame0 = Time.frameCount; real0 = Time.realtimeSinceStartup;
            roadHits.Begin(rm.path, t0); RaceEarOnCar.On(rm.allCars);
            RacePlayCheck.Note("RIVALS: NO GHOST BUMPS " + RacePlayCheck.SweepNote + "; the rivals' collision mode at the green: " + string.Join(", ", rm.allCars.ConvertAll(c => c != null && c.Body != null ? c.Body.collisionDetectionMode.ToString() : "-")));
            // How hard the AI drives, against what its car can do (AI at the limit).
            aiStats = new AIRaceStats();
            aiStats.Begin(rm, car, this);
            RacePlayCheck.ApplyArm();
            // the car in the player's place drives by the old rules in every arm: one yardstick (AIDriver.OldRules)
            auto.OldRules = true;
            // PSX_RACE_HIM=1: ...or the best driver there is in it, flat out: a stand-in for the owner (Independence, 12-25: he was home with the best rival 750 m short)
            if (System.Environment.GetEnvironmentVariable("PSX_RACE_HIM") == "1") { auto.OldRules = false; auto.AsHim = true; auto.skill = 1.05f; RacePlayCheck.Note("  his car: skill 1.05, flat out, today's rules (PSX_RACE_HIM)"); }
            // PSX_RACE_SKILL=0.84: a field of that skill, spread like a real one (+0.04 to -0.04), for an easy, a middle, a hard race
            if (float.TryParse(System.Environment.GetEnvironmentVariable("PSX_RACE_SKILL") ?? "", System.Globalization.NumberStyles.Float,
                               System.Globalization.CultureInfo.InvariantCulture, out float fieldSkill) && fieldSkill > 0.1f)
            {
                int nR = 0; foreach (var c in rm.allCars) if (c != null && c != car) nR++;
                int iR = 0;
                foreach (var c in rm.allCars)
                {
                    var ai = c != null && c != car ? c.GetComponent<AIDriver>() : null;
                    if (ai == null) continue;
                    ai.skill = Mathf.Clamp(fieldSkill + 0.04f - iR++ * (0.08f / Mathf.Max(1, nR - 1)), 0.75f, 1.1f);
                }
                RacePlayCheck.Note($"  the field's skill {fieldSkill:0.00} (PSX_RACE_SKILL), the player's autopilot {auto.skill:0.00}");
            }
            streetStats = new StreetRaceStats();
            streetStats.Begin(rm, car);
            // PSX_RACE_SUSP=1 (SuspensionRideCheck): every car's suspension tallied.
            bool suspTally = System.Environment.GetEnvironmentVariable("PSX_RACE_SUSP") == "1";
            if (suspTally)
                foreach (var c in rm.allCars)
                    if (c != null && c.GetComponent<SuspTally>() == null)
                    {
                        var st = c.gameObject.AddComponent<SuspTally>();
                        if (c == car) st.trace = new StringBuilder("s,v,gF,gR,cF,cR,hit\n");
                    }
            var retiredAt = new Dictionary<CarController, float>();
            // PSX_RACE_FINISH=1 (race-play-check.ps1 -Finish): the run is the
            // whole race - it goes on past the player's flag until every rival
            // has finished or retired (or the time is up), and every rival has
            // to get there, neither stalled nor driving the wrong way.
            bool toFinish = System.Environment.GetEnvironmentVariable("PSX_RACE_FINISH") == "1";
            var finishedAt = new Dictionary<CarController, float>();
            var wrongWay = new Dictionary<CarController, float>();
            bool RivalsRunning()
            {
                foreach (var c in rm.allCars)
                {
                    if (c == null || c == car) continue;
                    var p = rm.GetProgress(c);
                    if (p != null && !p.finished && !p.retired) return true;
                }
                return false;
            }
            if (ClubMatchRace.On) StartCoroutine(ClubMatchRace.Watch(rm, car));
            StartCoroutine(FlipOne());
            // PSX_RACE_RESETS=20: his reset in front of the field, that many times (Scripts/Dev/ResetDrill.cs)
            if (int.TryParse(System.Environment.GetEnvironmentVariable("PSX_RACE_RESETS") ?? "", out int resets) && resets > 0)
                StartCoroutine(ResetDrill.Run(resets, 0f, RacePlayCheck.Note, ResetShot()));
            if (!headless && int.TryParse(System.Environment.GetEnvironmentVariable("PSX_RACE_FILM") ?? "", out int films) && films > 0) StartCoroutine(FilmErrors(films));
            while (Time.time - t0 < seconds &&
                   (rm.State == RaceManager.RaceState.Racing || (toFinish && RivalsRunning())))
            {
                yield return new WaitForSeconds(0.5f);
                if (cockpitView)
                {
                    if (cabin == null) cabin = car.GetComponentInChildren<CockpitInterior>(true);
                    if (cabin != null) wheelMax = Mathf.Max(wheelMax, Mathf.Abs(cabin.WheelDeg));
                }
                foreach (var c in rm.allCars)
                {
                    var p = c != null ? rm.GetProgress(c) : null;
                    if (p == null) continue;
                    if (p.finished && !finishedAt.ContainsKey(c))
                    {
                        finishedAt[c] = Time.time - t0;
                        RacePlayCheck.Note($"FINISHED {c.name}{(c == car ? " (player, autopilot)" : "")} at {Time.time - t0:0}s");
                    }
                    if (p.finished || p.retired) continue;
                    // a checkpoint race judges wrong way on each car's own road (CheckpointRaceWatch)
                    if (rm.Checkpoints != null) continue;
                    // Wrong way: moving, nose against the road's direction.
                    Vector3 vel = c.Body != null ? Vector3.ProjectOnPlane(c.Body.linearVelocity, Vector3.up) : Vector3.zero;
                    if (vel.sqrMagnitude < 9f) continue;
                    // The car's own station (the race's progress hint): on a
                    // switchback the NEAREST station can be on the leg the other
                    // side of the hairpin, 13 m away and running the other way.
                    int wi = rm.path.NearestIndex(c.transform.position, p.nearestIdx);
                    Vector3 tan = Vector3.ProjectOnPlane(rm.path.GetTangent(wi), Vector3.up);
                    if (Vector3.Angle(vel, tan) > 110f)
                    {
                        wrongWay.TryGetValue(c, out float had);
                        wrongWay[c] = had + 0.5f;
                        if (had < 0.25f)
                            RacePlayCheck.Note($"WRONG WAY {c.name} at {Time.time - t0:0}s, wp {wi}, {vel.magnitude * 3.6f:0} km/h");
                    }
                }
                foreach (var c in rm.allCars)
                {
                    var ai = c != null ? c.GetComponent<AIDriver>() : null;
                    if (ai != null && c != car)
                    {
                        wasMaking.TryGetValue(ai, out bool was);
                        if (ai.MakingMistake && !was)
                            RacePlayCheck.Note($"MISTAKE {c.name} at {Time.time - t0:0}s, wp {rm.path.NearestIndex(c.transform.position)}, " +
                                               $"{Mathf.Abs(c.forwardSpeed) * 3.6f:0} km/h");
                        if (was && !ai.MakingMistake && AIDriver.ErrorLookOn && ai.DebugError != null)
                            RacePlayCheck.Note($"ERROR {c.name}: {ai.DebugError}{(ai.Retired ? " - RETIRED" : "")}");
                        wasMaking[ai] = ai.MakingMistake;
                    }
                }
                foreach (var c in rm.allCars)
                {
                    var p = c != null ? rm.GetProgress(c) : null;
                    if (p == null || !p.retired || retiredAt.ContainsKey(c)) continue;
                    retiredAt[c] = Time.time - t0;
                    var r = c.GetComponent<CollisionResponder>();
                    var who = c.GetComponent<AIDriver>();
                    bool planned = who != null && who.MistakeRecent;
                    if (!planned) unplanned++;
                    RacePlayCheck.Note($"OUT {c.name}: {causes.Out(c)}");
                    RacePlayCheck.Note($"RETIRED {(planned ? "(planned) " : "")}{c.name} at {Time.time - t0:0}s, wp {rm.path.NearestIndex(c.transform.position)} " +
                                       $"({rm.path.NearestIndex(c.transform.position) * rm.path.spacing:0} m): worst hit " +
                                       $"{(r != null ? r.WorstHit.ToString("0.0") : "?")} m/s into {(r != null ? r.WorstHitWhat : "?")}, " +
                                       $"damage {(r != null ? r.DamageScore.ToString("0") : "?")}");
                }
            }
            if (cockpitView)
            {
                var plan = cabin != null && cabin.Arms != null ? cabin.Arms.Plan : null;
                RacePlayCheck.Check(plan != null, "COCKPIT: the driver's arms were built and drove the race",
                                    cabin == null ? "no cabin" : plan == null ? "no arms" : null);
                if (plan != null)
                    RacePlayCheck.Note($"COCKPIT ARMS: wheel up to {wheelMax:0} deg, {plan.LetGos} hands let go at a ride's end, " +
                                       $"{plan.Returns} back on the rim, {plan.Reaches} shift/handbrake reaches; now L {plan.L.mode} R {plan.R.mode}");
            }
            CollisionResponder.HitReported -= OnHit;
            CollisionResponder.HitReportedOn -= OnHitOn;
            RaceManager.Respawned -= OnRespawn;
            // The eye's adaptation is a picture's: with no device and the
            // cameras off there is nothing to adapt to.
            CheckpointRaceWatch.End(toFinish);
            LaneUseWatch.End();
            CheckpointTurnTrace.End();
            if (headless) RacePlayCheck.Note("THE EYE (C10): not traced (no graphics device; cameras off)");
            else ReportEye();
            float raced = Time.time - t0;
            int rivals = 0;
            foreach (var c in rm.allCars)
            {
                if (c == null) continue;
                var r = c.GetComponent<CollisionResponder>();
                var p = rm.GetProgress(c);
                if (c != car) rivals++;
                RacePlayCheck.Note($"{c.name}{(c == car ? " (player, autopilot)" : "")}: " +
                                   $"{(p != null ? rm.path.NearestIndex(c.transform.position) * rm.path.spacing : 0f):0} m, " +
                                   $"damage {(r != null ? r.DamageScore.ToString("0") : "?")}, hard hits {(r != null ? r.HardHits : 0)}, " +
                                   $"worst {(r != null ? r.WorstHit.ToString("0.0") : "?")} into {(r != null ? r.WorstHitWhat : "?")}" +
                                   (p != null && p.retired ? ", RETIRED" : ""));
            }
            var ts = TrafficSystem.Instance;
            if (suspTally)
                foreach (var c in rm.allCars)
                {
                    var st = c != null ? c.GetComponent<SuspTally>() : null;
                    if (st != null && st.trace != null)
                        File.WriteAllText(Path.Combine(Path.GetDirectoryName(Application.dataPath), "PSXRacing_susp_trace.csv"), st.trace.ToString());
                    if (st != null)
                        RacePlayCheck.Note($"SUSP {c.name}{(c == car ? " (player, autopilot)" : "")} " +
                                           $"[{(c.activeSpec != null ? c.activeSpec.name : "?")}, {c.massKg:0} kg, k {c.springRateFront / 1000f:0.0}/{c.springRateRear / 1000f:0.0} kN/m]: {st.Text}");
                }
            if (ts != null) RacePlayCheck.Note(ts.WreckLog.Count + " traffic wrecks: " + string.Join("; ", ts.WreckLog));
            // A rival that is barely moving at the end: where it is, what it
            // is doing, and what traffic is round it.
            foreach (var c in rm.allCars)
            {
                // The autopilot player too: it races the same AIDriver.
                var ai = c != null ? c.GetComponent<AIDriver>() : null;
                var p = c != null ? rm.GetProgress(c) : null;
                if (ai == null || p == null || p.retired || p.finished || Mathf.Abs(c.forwardSpeed) > 3f) continue;
                RacePlayCheck.Note($"STALLED {c.name}: {Mathf.Abs(c.forwardSpeed) * 3.6f:0} km/h, trail: " +
                                   (trail.TryGetValue(c.name, out var tq) ? string.Join(" | ", tq) : "?"));
                // What is physically in front of it, at bumper height.
                foreach (var h in Physics.RaycastAll(c.transform.position + Vector3.up * 0.5f, c.transform.forward, 12f,
                                                     ~0, QueryTriggerInteraction.Ignore))
                    if (h.collider != null && !h.collider.transform.IsChildOf(c.transform))
                        RacePlayCheck.Note($"    in front: {h.collider.name} (layer {h.collider.gameObject.layer}) at {h.distance:0.0} m");
                if (ts != null)
                    foreach (var rb in ts.Obstacles)
                    {
                        if (rb == null) continue;
                        Vector3 lo = c.transform.InverseTransformPoint(rb.position);
                        if (lo.z < -10f || lo.z > 150f) continue;
                        int i = rm.path.NearestIndex(rb.position);
                        Vector3 r = Vector3.Cross(Vector3.up, rm.path.GetTangent(i)).normalized;
                        float lat = Vector3.Dot(rb.position - rm.path.GetPoint(i), r);
                        RacePlayCheck.Note($"    traffic {rb.name} {lo.z:0} m ahead, lat {lat:+0.0;-0.0}, " +
                                           $"{rb.linearVelocity.magnitude * 3.6f:0} km/h{(rb.useGravity ? ", WRECK" : "")}");
                    }
                foreach (var o in rm.allCars)
                {
                    if (o == null || o == c) continue;
                    Vector3 lo = c.transform.InverseTransformPoint(o.transform.position);
                    if (lo.z < -10f || lo.z > 60f) continue;
                    RacePlayCheck.Note($"    racer {o.name} {lo.z:0} m ahead, {lo.x:+0.0;-0.0} across, {Mathf.Abs(o.forwardSpeed) * 3.6f:0} km/h" +
                                       (rm.GetProgress(o) != null && rm.GetProgress(o).retired ? ", RETIRED" : ""));
                }
            }
            RacePlayCheck.Note($"hits by kind: {string.Join(", ", kinds)}");
            RacePlayCheck.Note($"raced {raced:0} s; {retiredAt.Count} of {rivals} rivals retired, {unplanned} unplanned");
            RacePlayCheck.Note(StartsideLine(raced, rivals, retiredAt.Count, unplanned));
            RacePlayCheck.Note($"city tree trunks hit: {trunkHits} (hard {trunkHard}); posts hit (billboards, gantries, utility poles: CityPost): {postHits} (hard {postHard})");
            RacePlayCheck.Check(retiredAt.Count <= 1, "at most one rival retires in the run", retiredAt.Count);
            if (toFinish)
            {
                int rivalsHome = 0, stalled = 0;
                float worstWrong = 0f;
                string wrongWho = "";
                foreach (var c in rm.allCars)
                {
                    if (c == null) continue;
                    var p = rm.GetProgress(c);
                    if (c != car && p != null && (p.finished || p.retired)) rivalsHome++;
                    if (c != car && p != null && !p.finished && !p.retired) stalled++;
                    if (wrongWay.TryGetValue(c, out float w) && w > worstWrong) { worstWrong = w; wrongWho = c.name; }
                }
                RacePlayCheck.Check(rivalsHome == rivals && stalled == 0,
                                    "every rival reaches the finish (or retires) within the run",
                                    rivalsHome + " of " + rivals + (stalled > 0 ? ", " + stalled + " still out there" : ""));
                RacePlayCheck.Check(finishedAt.Count >= rivals - retiredAt.Count, "and the finishers are counted",
                                    finishedAt.Count + " finished");
                // A spin can point a car backwards for a moment; a car that
                // DRIVES the wrong way does it for seconds.
                RacePlayCheck.Check(worstWrong <= 2f, "no car drives the wrong way for more than 2 s",
                                    worstWrong > 0f ? wrongWho + " " + worstWrong.ToString("0.0") + " s" : "none");
            }
            RacePlayCheck.Note($"FRAMES (WP-09; city streaming {(PSXRacing.City.CityWorld.SliceBuilds ? "SLICED" : "ONE TILE A FRAME")}): {framesN} frames, " +
                               $"over 33 ms {frames33}, over 50 ms {frames50}, over 100 ms {frames100}, worst {worstFrameMs:0} ms");
            aiStats.Report(finishedAt, retiredAt);
            ReportTraffic(retiredAt, finishedAt, raced);
            ReportStreet(raced, rivals, retiredAt.Count, unplanned);
            if (deckVenue.IsDeckRun)
            {
                float until2 = Time.realtimeSinceStartup + 8f;
                while (deckShotsPending && Time.realtimeSinceStartup < until2) yield return null;
                deckDone = true;
                var pp = rm.GetProgress(car);
                RacePlayCheck.Note($"DECK RUN {deckVenue.id}: line {deckLine}, flag {rm.path.finishIndex} ({(rm.path.finishIndex - deckLine) * rm.path.spacing:0} m), " +
                                   $"{(rm.path.gates != null ? rm.path.gates.Length : 0)} checkpoints, player through {(pp != null ? pp.gate : -1)}");
                RacePlayCheck.Check(pp != null && pp.finished, "the player's car (autopilot) takes the flag",
                                    pp != null ? (pp.finished ? pp.finishTime.ToString("0.0") + " s" : "wp " + pp.nearestIdx) : "no progress");
                RacePlayCheck.Check(pp != null && pp.gate == (rm.path.gates != null ? rm.path.gates.Length : 0),
                                    "and it was driven through every checkpoint", pp != null ? pp.gate : -1);
                RacePlayCheck.Check(deckFalls == 0, "no car falls through a deck floor", deckFalls);
                DeckClimbReport(maxY, roofY, jumpRm, jumpAi, pastRoofLow);
                if (RaceHandoff.Solo)
                {
                    float best = PSXRacing.City.DeckRun.Best(deckVenue.deckWay, deckVenue.deckLeg);
                    RacePlayCheck.Check(rm.allCars.Count == 1 || CountActive() == 1, "a time trial runs alone", CountActive());
                    RacePlayCheck.Check(pp != null && pp.finished && Mathf.Abs(best - pp.finishTime) < 0.05f && rm.DeckNewBest,
                                        "the time trial keeps the deck's best", PSXRacing.City.DeckRun.Clock(best));
                }
            }
            if (ClubMatchRace.On) { for (float w = 0f; w < 8f && !ClubMatchRace.Seen; w += Time.unscaledDeltaTime) yield return null; ClubMatchRace.End(rm, car); }
            Done();
        }

        /// <summary>One line a race for a table (STARTSIDE 12-22): how far the field got, what it hit, how often it was put
        /// back - so "nobody wrecked" cannot be bought by driving slowly without showing here.</summary>
        string StartsideLine(float raced, int rivals, int retired, int unplanned)
        {
            float sum = 0f, lead = 0f, dmg = 0f; int n = 0, hard = 0;
            foreach (var c in rm.allCars)
            {
                if (c == null || c == rm.playerCar) continue;
                var p = rm.GetProgress(c); var r = c.GetComponent<CollisionResponder>();
                if (p == null) continue;
                sum += p.progress; lead = Mathf.Max(lead, p.progress); n++;
                if (r != null) { dmg += r.DamageScore; hard += r.HardHits; }
            }
            return $"TABLE {TrackCatalog.At(RaceHandoff.TrackIndex).id} seed {RacePlayCheck.SeedNow} {RacePlayCheck.current.sky ?? ""} {RacePlayCheck.current.arm ?? ""} raced {raced:0} s: retired {retired}/{rivals}, unplanned {unplanned}, " +
                   $"field mean {(n > 0 ? sum / n : 0f):0} m, leader {lead:0} m, hard hits {hard}, damage {dmg:0}, put back {respawnsN}, beside held {SideSum(0):0} s gave {SideSum(1):0} s, throttle held {SideSum(2):0} s";
        }
        StreetRaceStats streetStats;
        /// <summary>The owner's four numbers for this race (StreetRaceStats): the line tools/race-street-check.ps1 adds up.</summary>
        void ReportStreet(float raced, int rivals, int retired, int unplanned)
        {
            if (streetStats == null) return;
            float held = 0f, give = 0f, sum = 0f, lead = 0f, dmg = 0f; int n = 0;
            foreach (var c in rm.allCars)
            {
                if (c == null || c == rm.playerCar) continue;
                held += stuckS.TryGetValue(c.name, out float h) ? h : 0f;
                give += giveS.TryGetValue(c.name, out float g) ? g : 0f;
                var p = rm.GetProgress(c); if (p != null) { sum += p.progress; lead = Mathf.Max(lead, p.progress); n++; }
                var r = c.GetComponent<CollisionResponder>(); if (r != null) dmg += r.DamageScore;
            }
            RacePlayCheck.Note(causes.Summary());
            RacePlayCheck.Note(causes.Flights());
            RacePlayCheck.Note(roadHits.Summary()); roadHits.End();
            RaceEarOnCar.Report(rm.allCars);
            RacePlayCheck.Note($"  STEP: {(Time.time - t0) / Mathf.Max(1, Time.frameCount - frame0) * 1000f:0.0} ms of the race per frame{(steady ? " (fixed)" : "")}, {Time.time - t0:0} s raced in {Time.realtimeSinceStartup - real0:0} s by the clock");
            // DOOR TO DOOR IS NO CRASH (PSX_CAR_RUB): the same scrapes billed by the old and by the new rule, rivals and the player's car
            float co = 0f, cn = 0f, cs = 0f, wo = 0f, wn = 0f, ws = 0f; string his = "";
            foreach (var c in rm.allCars)
            {
                var r = c != null ? c.GetComponent<CollisionResponder>() : null; if (r == null) continue;
                co += r.RubCarOld; cn += r.RubCarNew; cs += r.RubCarS; wo += r.RubWallOld; wn += r.RubWallNew; ws += r.RubWallS;
                if (c == rm.playerCar) his = $"; the player's car alone: against cars {r.RubCarS:0.0} s, {r.RubCarOld:0.00} -> {r.RubCarNew:0.00}, against walls {r.RubWallS:0.0} s, {r.RubWallOld:0.00} -> {r.RubWallNew:0.00}";
            }
            RacePlayCheck.Note($"SCRAPES billed old -> new (this race counts the {(CollisionResponder.RubOn ? "new" : "old")} way): against cars {cs:0.0} s, {co:0.0} -> {cn:0.0}; against walls and rails {ws:0.0} s, {wo:0.0} -> {wn:0.0}{his}");
            RacePlayCheck.Note(TilesLine());
            string line = streetStats.Report(held, give, unplanned, retired, rivals, raced, n > 0 ? sum / n : 0f, lead, trafficHitsRivals, hardTrafficHitsRivals, headOns,
                                             kindCount.TryGetValue("car", out int cars) ? cars : 0, dmg);
            line += $" switches={(AIDriver.StreetOn ? "W" : "")}{(AIDriver.EdgeOn ? "E" : "")}{(AIDriver.SideBySideOn ? "S" : "")}{(AIDriver.KeepRightOn ? "K" : "")}{(AIDriver.DropInOn ? "I" : "")}{(AIDriver.SideLookOn ? "G" : "")}{(AIDriver.WidePassOn ? "Z" : "")}{(AIDriver.MakeRoomOn ? "O" : "")}{(AIDriver.LaneLookOn ? "H" : "")}{(AIDriver.FlatOutOn ? "F" : "")}{(AIRoadGrip.On ? "P" : "")}{(AIDriver.TractionOn ? "T" : "")}{(City.LineEase.On ? "L" : "")}{(AIDriver.RejoinOn ? "R" : "")}{(AIDriver.CarryOn ? "C" : "")}{(CollisionResponder.RubOn ? "D" : "")}{(RacePlayCheck.FlipNote.Contains("ON") ? "+F" : "")}-";
            RacePlayCheck.Summary(line);
        }
        float SideSum(int what)
        {
            float s = 0f;
            foreach (var c in rm.allCars) { var ai = c != null ? c.GetComponent<AIDriver>() : null; if (ai != null) s += what == 0 ? ai.SideHeldS : what == 1 ? ai.SideGaveS : ai.TractionHeldS; }
            return s;
        }
        int respawnsN;
        readonly CrashCauses causes = new CrashCauses();
        readonly RoadHits roadHits = new RoadHits();

        // THE CITY'S TILES UNDER THE CARS (airace2, 12-25). At 3 times speed on a busy machine the streaming, which gets some ms a
        // FRAME, fell behind the field: cars drove off the end of the tiles that stood and fell 400 ft (all 14 take-offs of one
        // Uptown race within 10 m of a tile's border), and every count of that race was about the test. So the check stands the
        // tile under each car and the ones it reaches within 2.5 s itself. PSX_RACE_TILES=0: it only counts, to see how the
        // game's own streaming does at normal speed.
        static readonly bool standTiles = System.Environment.GetEnvironmentVariable("PSX_RACE_TILES") != "0";
        int tileTick, tileMissing, tileStood; readonly List<string> tileAt = new List<string>();
        void StepTiles()
        {
            var w = PSXRacing.City.CityWorld.Active;
            if (w == null || w.Map == null || tileTick++ % 5 != 0) return;
            foreach (var c in rm.allCars)
            {
                if (c == null || c.Body == null || !c.gameObject.activeInHierarchy) continue;
                var gone = c.GetComponent<AIDriver>(); if (gone != null && gone.Retired) continue;   // (towed to the world's zero point)
                Vector3 p = c.Body.position, v = c.Body.linearVelocity;
                if (!w.TileLive(new Vector2(p.x, p.z)))
                {
                    tileMissing++;
                    if (tileAt.Count < 12) tileAt.Add($"{c.name} {Time.time - t0:0.0}s ({p.x:0}, {p.z:0})");
                }
                if (!standTiles) continue;
                for (float t = 0f; t <= 2.5f; t += 1.25f)
                {
                    Vector3 q = p + v * t;
                    if (w.TileLive(new Vector2(q.x, q.z))) continue;
                    if (w.EnsureTile(Mathf.FloorToInt(q.x / PSXRacing.City.CityMeshes.TileSize), Mathf.FloorToInt(q.z / PSXRacing.City.CityMeshes.TileSize))) tileStood++;
                }
            }
        }
        string TilesLine() => PSXRacing.City.CityWorld.Active == null ? "TILES: not a streamed city"
            : $"TILES a car was over a tile that was not standing: {tileMissing} times (looked 10 times a second and car){(tileAt.Count > 0 ? ": " + string.Join(" | ", tileAt) : "")}; stood by the check itself {(standTiles ? tileStood.ToString() : "none (PSX_RACE_TILES=0)")}";

        // ---- DECK RUNS (parking decks part 2) -------------------------------
        int deckFalls, deckLine;
        bool deckShotsPending, deckDone;
        readonly Dictionary<CarController, float> maxY = new Dictionary<CarController, float>(), jumpRm = new Dictionary<CarController, float>(), jumpAi = new Dictionary<CarController, float>();
        readonly Dictionary<CarController, int> pastRoofLow = new Dictionary<CarController, int>();
        float roofY;
        /// <summary>Once, five seconds in: is the deck built here, and what
        /// does a ray straight down find under the path (its station's height
        /// against the collider's)? A path in the air over land means the
        /// deck the run was laid in was never built in this scene.</summary>
        void DeckProbe(TrackPath path, int fin)
        {
            var d = PSXRacing.City.DeckRun.Find(TrackCatalog.At(RaceHandoff.TrackIndex).deckWay);
            var sb = new System.Text.StringBuilder("DECK PROBE ");
            sb.Append(d == null ? "no deck" : $"way {d.way} built {d.built} ok {d.ok} why '{d.why}' y0 {d.y0:0.0} levels {d.levels} street e{d.streetEdge} s {d.streetS:0.0} drive {d.driveLen:0.0}");
            sb.Append($" | decks built {PSXRacing.City.CityMeshes.DecksBuilt} refused {PSXRacing.City.CityMeshes.DecksRefused} |");
            for (int i = 0; i < fin; i += Mathf.Max(1, fin / 12))
            {
                var q = path.GetPoint(i);
                bool hit = Physics.Raycast(q + Vector3.up * 1.5f, Vector3.down, out var h, 40f, ~0, QueryTriggerInteraction.Ignore);
                sb.Append($" wp{i} {q.y:0.0}:{(hit ? h.point.y.ToString("0.0") + " " + h.collider.name : "none")}");
            }
            RacePlayCheck.Note(sb.ToString());
        }

        int CountActive() { int n = 0; foreach (var c in rm.allCars) if (c != null && c.gameObject.activeInHierarchy) n++; return n; }

        /// <summary>Falls through a floor (any car more than 2.5 m under its
        /// station), and with PSX_RACE_SHOTS=dir the four game views: the grid,
        /// the climb with the rivals, the roof turnaround, the results.</summary>
        IEnumerator DeckWatch(CarController player)
        {
            var path = rm.path;
            string dir = System.Environment.GetEnvironmentVariable("PSX_RACE_SHOTS");
            string tag = (System.Environment.GetEnvironmentVariable("PSX_RACE_SHOTTAG") ?? "day") + "_" + TrackCatalog.At(RaceHandoff.TrackIndex).id;
            bool shots = !string.IsNullOrEmpty(dir) && !headless;
            if (shots) Directory.CreateDirectory(dir);
            deckShotsPending = shots;
            int fin = path.finishIndex, roof = 0;
            for (int i = 0; i < fin; i++) if (path.GetPoint(i).y > path.GetPoint(roof).y) roof = i;
            deckLine = PSXRacing.City.DeckRun.LastLine;
            var fell = new HashSet<CarController>();
            // 2026-10-06 owner: "I think the cars turned around without reaching the top floor"
            var lastRm = new Dictionary<CarController, int>(); var lastAi = new Dictionary<CarController, int>();
            roofY = path.GetPoint(roof).y;
            bool sRamp = false, sRoof = false, sRes = false;
            if (shots) { for (int i = 0; i < 30; i++) yield return null; yield return Shot(dir, tag + "_1_grid"); }
            float probeAt = Time.time + 5f;
            while (!deckDone)
            {
                yield return new WaitForSeconds(0.25f);
                if (probeAt > 0f && Time.time > probeAt) { probeAt = -1f; DeckProbe(path, fin); }
                foreach (var c in rm.allCars)
                {
                    var p = c != null ? rm.GetProgress(c) : null;
                    if (p == null || p.finished || p.retired || !c.gameObject.activeInHierarchy || fell.Contains(c)) continue;
                    {
                        float y = c.transform.position.y; maxY[c] = maxY.TryGetValue(c, out var my) ? Mathf.Max(my, y) : y;
                        if (lastRm.TryGetValue(c, out var li)) jumpRm[c] = Mathf.Max(jumpRm.TryGetValue(c, out var jr) ? jr : 0f, (p.nearestIdx - li) * path.spacing);
                        lastRm[c] = p.nearestIdx;
                        var ai = c.GetComponent<AIDriver>();
                        if (ai != null && ai.enabled)
                        {
                            if (lastAi.TryGetValue(c, out var la)) jumpAi[c] = Mathf.Max(jumpAi.TryGetValue(c, out var ja) ? ja : 0f, (ai.PathIndex - la) * path.spacing);
                            lastAi[c] = ai.PathIndex;
                        }
                        if (p.nearestIdx > roof + 4 && (!maxY.TryGetValue(c, out var mm) || mm < roofY - 2f))
                            pastRoofLow[c] = pastRoofLow.TryGetValue(c, out var pr) ? pr + 1 : 1;
                    }
                    var q = path.GetPoint(p.nearestIdx);
                    if (c.transform.position.y < q.y - 2.5f)
                    {
                        fell.Add(c); deckFalls++;
                        RacePlayCheck.Note($"FELL {c.name} at wp {p.nearestIdx}: {q.y - c.transform.position.y:0.0} m under the floor");
                    }
                }
                if (!shots) continue;
                var pp = rm.GetProgress(player);
                if (pp == null) continue;
                float frac = (pp.nearestIdx - deckLine) / (float)Mathf.Max(1, fin - deckLine);
                if (!sRamp && frac > 0.12f && (frac > 0.35f || RivalAhead(player)))
                { sRamp = true; yield return Shot(dir, tag + "_2_ramp"); }
                if (!sRoof && pp.nearestIdx >= roof - 2) { sRoof = true; yield return Shot(dir, tag + "_3_roof"); }
                if (!sRes && pp.finished)
                {
                    sRes = true;
                    yield return new WaitForSeconds(3.5f);
                    yield return Shot(dir, tag + "_4_results");
                    deckShotsPending = false;
                }
            }
        }

        /// <summary>A DOWN deck run's grid on the roof, settled: every car on
        /// the roof floor (not under it, not dropping), clear of the others.</summary>
        /// <summary>After <paramref name="after"/> s: every car within 2 m of its road's height (the path's,
        /// at its nearest point) and with ground under it (a ray down from 3 m over it).</summary>
        IEnumerator OnRoadCheck(float after)
        {
            float tEnd = Time.time + after;
            while (Time.time < tEnd) yield return null;
            int bad = 0, n = 0;
            foreach (var c in rm.allCars)
            {
                if (c == null || !c.gameObject.activeInHierarchy) continue;
                n++;
                var p = c.transform.position;
                int i = rm.path.NearestIndex(p, -1, rm.path.Count);
                float py = rm.path.GetPoint(i).y;
                bool ground = Physics.Raycast(p + Vector3.up * 3f, Vector3.down, out var g, 8f, ~(1 << 2), QueryTriggerInteraction.Ignore);
                float dy = p.y - py;
                bool on = dy > -2f && ground;
                if (!on) bad++;
                RacePlayCheck.Note($"ON ROAD {c.name}: {dy:+0.00;-0.00} m against the path, ground {(ground ? g.collider.name + " at " + (p.y - g.point.y).ToString("0.00") + " m under" : "NONE")} ({(on ? "ok" : "OFF THE ROAD")})");
            }
            RacePlayCheck.Check(bad == 0 && n > 0, "every car is on its road 10 s after the green", bad + " of " + n + " off");
        }

        IEnumerator RoofGridCheck()
        {
            yield return new WaitForSeconds(1.5f);
            int bad = 0; float closest = 99f;
            var cars = new List<CarController>();
            foreach (var c in rm.allCars) if (c != null && c.gameObject.activeInHierarchy) cars.Add(c);
            float roofFloor = rm.path.GetPoint(0).y;
            foreach (var c in cars)
            {
                float dy = c.transform.position.y - roofFloor;
                var rb = c.GetComponent<Rigidbody>();
                float vy = rb != null ? rb.linearVelocity.y : 0f;
                bool on = dy > -0.3f && dy < 1.5f && Mathf.Abs(vy) < 0.5f;
                if (!on) bad++;
                foreach (var o in cars) if (o != c) closest = Mathf.Min(closest, Vector3.Distance(c.transform.position, o.transform.position));
                RacePlayCheck.Note($"ROOF GRID {c.name}: {dy:0.00} m over the roof floor ({roofFloor:0.0} m), vy {vy:0.00} m/s ({(on ? "settled" : "OFF THE FLOOR")})");
            }
            RacePlayCheck.Check(bad == 0, "the DOWN grid settles on the roof floor", bad);
            RacePlayCheck.Check(cars.Count < 2 || closest > 2.2f, "and no two grid cars overlap", closest.ToString("0.0") + " m apart at the closest");
        }

        /// <summary>Per car after a deck run: the highest it got against the roof,
        /// and the biggest single-tick jump in the race's and the driver's own
        /// waypoint (a jump onto the way-down half reads as tens of metres).</summary>
        static void DeckClimbReport(Dictionary<CarController, float> maxY, float roofY, Dictionary<CarController, float> jumpRm,
                                    Dictionary<CarController, float> jumpAi, Dictionary<CarController, int> pastRoofLow)
        {
            int short_ = 0;
            foreach (var kv in maxY)
            {
                var c = kv.Key; if (c == null) continue;
                bool roofed = kv.Value >= roofY - 2f;
                if (!roofed) short_++;
                RacePlayCheck.Note($"CLIMB {c.name}: top {kv.Value:0.0} m vs roof {roofY:0.0} m ({(roofed ? "reached" : "SHORT")}), " +
                                   $"race wp jump {(jumpRm.TryGetValue(c, out var a) ? a : 0f):0} m, driver wp jump {(jumpAi.TryGetValue(c, out var b) ? b : 0f):0} m, " +
                                   $"counted past the roof below it {(pastRoofLow.TryGetValue(c, out var n) ? n : 0)} ticks");
            }
            RacePlayCheck.Check(short_ == 0, "every car climbs to the roof before it comes down", short_);
        }

        bool RivalAhead(CarController player)
        {
            foreach (var c in rm.allCars)
            {
                if (c == null || c == player || !c.gameObject.activeInHierarchy) continue;
                var lo = player.transform.InverseTransformPoint(c.transform.position);
                if (lo.z > 4f && lo.z < 22f && Mathf.Abs(lo.x) < 4f && Mathf.Abs(lo.y) < 1.5f) return true;
            }
            return false;
        }

        IEnumerator Shot(string dir, string name)
        {
            yield return new WaitForEndOfFrame();
            var tex = ScreenCapture.CaptureScreenshotAsTexture();
            string file = Path.Combine(dir, name + ".jpg");
            File.WriteAllBytes(file, tex.EncodeToJPG(88));
            RacePlayCheck.Note($"shot {file} ({tex.width}x{tex.height})");
            Destroy(tex);
        }

        // ------------------------------------------------------------------
        //  RACERS IN TRAFFIC (2026-09-30): "AI really struggles to pass when
        //  there is heavy traffic". Measured from the outside - positions and
        //  velocities only - so the same numbers come off a build from before
        //  any change (the baseline) and after it.
        // ------------------------------------------------------------------

        /// <summary>Per racer and traffic car: the signed along-road gap last
        /// sample (+ = the traffic car is ahead).</summary>
        readonly Dictionary<(Object, Object), float> passGap = new Dictionary<(Object, Object), float>();
        readonly Dictionary<Object, int> hintOf = new Dictionary<Object, int>();
        /// <summary>Per car name: passes on the left over the centreline, on the
        /// left inside its own lane, on the right; seconds held up behind
        /// traffic (following in its lane at its speed or less).</summary>
        readonly Dictionary<string, int> passL = new Dictionary<string, int>(), passLane = new Dictionary<string, int>(),
                                         passR = new Dictionary<string, int>();
        readonly Dictionary<string, float> stuckS = new Dictionary<string, float>();
        float trafficT0 = -1f, nextTrafficMark;
        readonly List<string> trafficMarks = new List<string>();
        /// <summary>Seconds each rival was held under its own pace by the
        /// traffic cap (AIDriver.TrafficCap), and seconds it lifted or braked
        /// for traffic (UpdateAvoidance's give).</summary>
        readonly Dictionary<string, float> capS = new Dictionary<string, float>(), giveS = new Dictionary<string, float>();
        /// <summary>Rivals' give seconds by the rule that asked for it
        /// (AIDriver.DebugGiveWhy), and give seconds NOT held up behind a car
        /// in the lane (the give an onlooker sees no reason for).</summary>
        readonly Dictionary<string, float> giveWhyS = new Dictionary<string, float>(), giveFreeS = new Dictionary<string, float>();
        int maxTraffic, trafficHitsRivals, trafficHitsPlayer, headOns, hardTrafficHitsRivals;
        int trunkHits, trunkHard, postHits, postHard;
        float lastPassSample;
        readonly List<string> headOnLines = new List<string>();

        int HintFor(Object o, Vector3 p)
        {
            if (!hintOf.TryGetValue(o, out int h)) h = -1;
            h = rm.path.NearestIndex(p, h);
            hintOf[o] = h;
            return h;
        }

        float LatAt(Vector3 p, int i)
        {
            Vector3 r = Vector3.Cross(Vector3.up, rm.path.GetTangent(i)).normalized;
            return Vector3.Dot(p - rm.path.GetPoint(i), r);
        }

        /// <summary>Ten times a (game) second: who passed whom and on which
        /// side, and who is sitting behind traffic.</summary>
        void SamplePasses()
        {
            var ts = TrafficSystem.Instance;
            if (ts == null || rm.State != RaceManager.RaceState.Racing) return;
            maxTraffic = Mathf.Max(maxTraffic, ts.Obstacles.Count);
            // TRAFFIC OVER TIME (owner, 2026-11-02: "traffic for about 30
            // seconds, then it dies down"): every 15 s, the cars driving and
            // those within 300 m of the player.
            if (trafficT0 < 0f) trafficT0 = Time.fixedTime;
            if (Time.fixedTime - trafficT0 >= nextTrafficMark && rm.playerCar != null)
            {
                nextTrafficMark += 15f;
                int driving = 0, near = 0;
                Vector3 pp = rm.playerCar.transform.position;
                foreach (var rb in ts.Obstacles)
                {
                    if (rb == null || !rb.gameObject.activeInHierarchy || rb.useGravity) continue;
                    driving++;
                    if ((rb.position - pp).sqrMagnitude < 300f * 300f) near++;
                }
                trafficMarks.Add($"{Time.fixedTime - trafficT0:0}s {driving}/{near}");
            }
            float total = rm.path.TotalLength;
            bool loop = !rm.path.HasEnds;
            float dtS = Time.fixedTime - lastPassSample;
            foreach (var c in rm.allCars)
            {
                if (c == null || c.Body == null) continue;
                var p = rm.GetProgress(c);
                if (p == null || p.finished || p.retired) continue;
                int ci = HintFor(c, c.transform.position);
                float cs = ci * rm.path.spacing;
                float cLat = LatAt(c.transform.position, ci);
                float cv = c.forwardSpeed;
                bool held = false;
                foreach (var rb in ts.Obstacles)
                {
                    if (rb == null || !rb.gameObject.activeInHierarchy) continue;
                    int ti = HintFor(rb, rb.position);
                    Vector3 tan = rm.path.GetTangent(ti);
                    float along = Vector3.Dot(rb.linearVelocity, tan);
                    var key = ((Object)c, (Object)rb);
                    // Same-direction, driving traffic only: an oncoming car is
                    // met, not passed; a wreck is scenery.
                    if (rb.useGravity || along < 1f) { passGap.Remove(key); continue; }
                    float d = ti * rm.path.spacing - cs;
                    if (loop) { if (d > total * 0.5f) d -= total; else if (d < -total * 0.5f) d += total; }
                    float tLat = LatAt(rb.position, ti);
                    if (passGap.TryGetValue(key, out float was) && Mathf.Abs(d - was) < 20f && was >= 0f && d < 0f && cv > along)
                    {
                        // Drawn level and gone by: the side is where the racer
                        // was at the moment it went past.
                        string n = c.name;
                        if (cLat > tLat) passR[n] = (passR.TryGetValue(n, out int k) ? k : 0) + 1;
                        else if (cLat >= 0.5f) passLane[n] = (passLane.TryGetValue(n, out int k2) ? k2 : 0) + 1;
                        else passL[n] = (passL.TryGetValue(n, out int k3) ? k3 : 0) + 1;
                    }
                    passGap[key] = d;
                    // Held up: in its lane, 4-40 m behind it, no faster than it.
                    if (d > 4f && d < 40f && Mathf.Abs(cLat - tLat) < 1.6f && cv <= along + 1f) held = true;
                }
                if (held) stuckS[c.name] = (stuckS.TryGetValue(c.name, out float s) ? s : 0f) + dtS;
                var ai = c.GetComponent<AIDriver>();
                if (ai != null && ai.enabled)
                {
                    if (ai.DebugCapBinds) capS[c.name] = (capS.TryGetValue(c.name, out float k) ? k : 0f) + dtS;
                    if (ai.DebugLift > 0.05f || ai.DebugTrafficBrake > 0f)
                    {
                        giveS[c.name] = (giveS.TryGetValue(c.name, out float g) ? g : 0f) + dtS;
                        if (!held) giveFreeS[c.name] = (giveFreeS.TryGetValue(c.name, out float gf) ? gf : 0f) + dtS;
                        if (c != rm.playerCar)
                        {
                            string w = (ai.DebugGiveWhy ?? "other") + (held ? "" : "/free");
                            giveWhyS[w] = (giveWhyS.TryGetValue(w, out float gw) ? gw : 0f) + dtS;
                        }
                    }
                }
            }
            lastPassSample = Time.fixedTime;
        }

        void ReportTraffic(Dictionary<CarController, float> retiredAt, Dictionary<CarController, float> finishedAt, float raced)
        {
            var car = rm.playerCar;
            int pl = 0, pln = 0, pr = 0, rivals = 0, retiredTraffic = 0;
            float stuckSum = 0f, stuckMax = 0f, capSum = 0f, giveSum = 0f, freeSum = 0f; int backUps = 0;
            var parts = new List<string>();
            foreach (var c in rm.allCars)
            {
                if (c == null) continue;
                string n = c.name;
                passL.TryGetValue(n, out int l); passLane.TryGetValue(n, out int ln); passR.TryGetValue(n, out int r);
                stuckS.TryGetValue(n, out float st);
                parts.Add($"{n}{(c == car ? "*" : "")} L{l}/lane{ln}/R{r} held {st:0}s");
                if (c == car) continue;
                rivals++;
                pl += l; pln += ln; pr += r;
                stuckSum += st; stuckMax = Mathf.Max(stuckMax, st);
                capS.TryGetValue(n, out float cs); giveS.TryGetValue(n, out float gs);
                capSum += cs; giveSum += gs;
                giveFreeS.TryGetValue(n, out float fs); freeSum += fs;
                var aiR = c.GetComponent<AIDriver>();
                if (aiR != null) backUps += aiR.DebugBackUps;
                if (retiredAt.ContainsKey(c))
                {
                    var resp = c.GetComponent<CollisionResponder>();
                    if (resp != null && resp.WorstHitWhat != null && resp.WorstHitWhat.StartsWith("Traffic")) retiredTraffic++;
                }
            }
            RacePlayCheck.Note("PASSES (L over the line / L inside its own lane / R on the verge) and seconds held up: " +
                               string.Join("; ", parts));
            foreach (var h in headOnLines) RacePlayCheck.Note(h);
            RacePlayCheck.Note("TRAFFIC OVER TIME (driving / within 300 m of the player): " + string.Join(", ", trafficMarks));
            var whys = new List<string>();
            foreach (var kv in giveWhyS) whys.Add($"{kv.Key} {kv.Value:0}s");
            whys.Sort();
            RacePlayCheck.Note("GIVE BY RULE (rivals, all together; /free = not held behind a car in its lane): " + string.Join(", ", whys));
            // The RIVALS' spread: the autopilot player drives in the middle of
            // the traffic window (traffic is born round the player), and its
            // finish says more about that than about the field.
            float spread = -1f, first = float.MaxValue, last = float.MinValue;
            int rivalsHome = 0;
            foreach (var kv in finishedAt)
            {
                if (kv.Key == car) continue;
                rivalsHome++;
                first = Mathf.Min(first, kv.Value); last = Mathf.Max(last, kv.Value);
            }
            if (rivalsHome >= 2) spread = last - first;
            passL.TryGetValue(car.name, out int ppl); passLane.TryGetValue(car.name, out int ppn);
            passR.TryGetValue(car.name, out int ppr); stuckS.TryGetValue(car.name, out float pst);
            var ts = TrafficSystem.Instance;
            int wrecksByRivals = 0;
            if (ts != null)
                foreach (var w in ts.WreckLog)
                    foreach (var c in rm.allCars)
                        if (c != null && c != car && w.Contains(c.name)) { wrecksByRivals++; break; }
            string venue = RacePlayCheck.current.venue;
            string lvl = string.IsNullOrEmpty(RacePlayCheck.current.traffic) ? "HOUR" : RacePlayCheck.current.traffic.ToUpperInvariant();
            RacePlayCheck.Summary($"{venue,-18} {lvl,-9} seed {RacePlayCheck.current.seed} | raced {raced:0}s | " +
                                  $"passes L {pl} lane {pln} R {pr} | held avg {(rivals > 0 ? stuckSum / rivals : 0f):0}s max {stuckMax:0}s | " +
                                  $"capped avg {(rivals > 0 ? capSum / rivals : 0f):0}s give avg {(rivals > 0 ? giveSum / rivals : 0f):0}s (not held {(rivals > 0 ? freeSum / rivals : 0f):0}s) backups {backUps} | " +
                                  $"traffic hits rivals {trafficHitsRivals} (hard {hardTrafficHitsRivals}) player {trafficHitsPlayer} | " +
                                  $"head-ons {headOns} | retired {retiredAt.Count} (traffic {retiredTraffic}) | " +
                                  $"wrecks by rivals {wrecksByRivals} | rivals home {rivalsHome}/{rivals} spread {(spread >= 0f ? spread.ToString("0") + "s" : "-")} | " +
                                  $"player L{ppl}/lane{ppn}/R{ppr} held {pst:0}s{(finishedAt.ContainsKey(car) ? "" : " DNF")} | " +
                                  $"max traffic {maxTraffic} | fails {RacePlayCheck.failures}");
            // NONE means none: nothing on the road, the whole race.
            if (lvl == "NONE") RacePlayCheck.Check(maxTraffic == 0, "TRAFFIC NONE: not one traffic car on the road", maxTraffic);
            RacePlayCheck.Note($"UNDRAWN RAILS (owner 2026-10-24, invisible walls on 277): {railSamples} samples at 4 Hz, " +
                               $"{railUndrawn} with a solid Guardrail within {RailProbeM:0} m of a car and nothing drawn for it, " +
                               $"{railUndrawnRails.Count} rails, nearest {(railNearest < float.MaxValue ? railNearest.ToString("0.0") + " m" : "-")}");
            RacePlayCheck.Check(railUndrawn == 0, "no car comes within 40 m of a W-beam rail that is solid but not drawn (UNDRAWN RAILS)", railUndrawn);
        }

        // ---- UNDRAWN RAILS: a Guardrail collider stands at a tile's build; its
        // drawn W-beam must stand with it (RailDrawn below) ----
        const float RailProbeM = 40f;
        float lastRail;
        int railSamples, railUndrawn;
        float railNearest = float.MaxValue;
        readonly HashSet<Collider> railUndrawnRails = new HashSet<Collider>();
        readonly Collider[] railHits = new Collider[64];

        void RailCheck()
        {
            if (Time.time - lastRail < 0.25f || rm.allCars == null) return;
            lastRail = Time.time;
            railSamples++;
            bool any = false;
            foreach (var c in rm.allCars)
            {
                if (c == null) continue;
                var p = c.transform.position;
                int n = Physics.OverlapSphereNonAlloc(p, RailProbeM, railHits, 1 << PSXRacing.City.CityWorld.SolidLayer, QueryTriggerInteraction.Ignore);
                for (int i = 0; i < n; i++)
                {
                    var h = railHits[i];
                    if (h == null || h.name != "Guardrail" || h.transform.parent == null) continue;
                    if (RailDrawn(h)) continue;
                    any = true;
                    railUndrawnRails.Add(h);
                    float d = Vector3.Distance(h.bounds.ClosestPoint(p), p);   // a concave MeshCollider's ClosestPoint is the query point
                    if (d < railNearest) railNearest = d;
                }
            }
            if (any) railUndrawn++;
        }

        readonly Dictionary<Collider, bool> railSeen = new Dictionary<Collider, bool>();
        /// <summary>Is this solid rail drawn: on its own (GuardrailDrawn), or, since the bridges pass (10-29), in the tile's Structure
        /// mesh. That one is there for every bridge, so its name says nothing: at least four in five of the rail's points must have a
        /// drawn point within a metre or so. Asked once a rail; one that cannot be read counts as drawn and is named.</summary>
        bool RailDrawn(Collider h)
        {
            if (railSeen.TryGetValue(h, out bool d)) return d;
            var root = h.transform.parent;
            d = root.Find("GuardrailDrawn") != null || root.Find("Furniture") != null;
            var st = root.Find("Structure"); var mf = st != null ? st.GetComponent<MeshFilter>() : null;
            var solid = (h as MeshCollider)?.sharedMesh; var drawn = mf != null ? mf.sharedMesh : null;
            string how = "nothing drawn on its tile";
            if (!d && drawn != null && solid != null)
            {
                if (!drawn.isReadable || !solid.isReadable) { d = true; RacePlayCheck.Note($"  a rail on {root.name} cannot be judged (its mesh is not readable)"); }
                else
                {
                    var cells = new HashSet<Vector3Int>(); foreach (var v in drawn.vertices) cells.Add(Vector3Int.FloorToInt(v));
                    int near = 0, all = 0;
                    foreach (var v in solid.vertices)
                    {
                        all++; var c = Vector3Int.FloorToInt(v); bool hit = false;
                        for (int k = 0; k < 27 && !hit; k++) hit = cells.Contains(c + new Vector3Int(k % 3 - 1, k / 3 % 3 - 1, k / 9 - 1));
                        if (hit) near++;
                    }
                    d = all > 0 && near >= all * 0.8f; how = $"{near} of its {all} points drawn";
                }
            }
            if (!d) RacePlayCheck.Note($"  UNDRAWN RAIL on {root.name}, about {h.bounds.center:0} (size {h.bounds.size:0}): {how}");
            return railSeen[h] = d;
        }

        /// <summary>Per car, the last 3 s: time, lateral (m right of the
        /// centreline), km/h, and the AI's line + give-way and limit.</summary>
        readonly Dictionary<string, Queue<string>> trail = new Dictionary<string, Queue<string>>();

        AIRaceStats aiStats;

        void FixedUpdate()
        {
            aiStats?.Tick();
            if (t0 > 0f) streetStats?.Tick();
            if (rm == null || rm.path == null || t0 <= 0f) return;
            StepTiles();
            causes.Step(rm.allCars);
            roadHits.Step(rm.allCars);
            LaneUseWatch.Step(Time.fixedDeltaTime);
            CheckpointTurnTrace.Step();
            if (Time.fixedTime - lastPassSample >= 0.1f) SamplePasses();
            if (Time.fixedTime - lastTrail < 0.25f) return;
            lastTrail = Time.fixedTime;
            foreach (var c in rm.allCars)
            {
                if (c == null) continue;
                var ai = c.GetComponent<AIDriver>();
                int i = rm.path.NearestIndex(c.transform.position);
                Vector3 r = Vector3.Cross(Vector3.up, rm.path.GetTangent(i)).normalized;
                float lat = Vector3.Dot(c.transform.position - rm.path.GetPoint(i), r);
                // Steer input and slip (velocity off the nose): a weave with the
                // wheel swinging is the controller; with slip, the car let go.
                // Everything in PLAN: a grade's pitch read as 7 deg of slip.
                var body = c.Body;
                Vector3 nose = Vector3.ProjectOnPlane(c.transform.forward, Vector3.up);
                Vector3 vel = body != null ? Vector3.ProjectOnPlane(body.linearVelocity, Vector3.up) : Vector3.zero;
                float slip = vel.sqrMagnitude > 4f ? Vector3.SignedAngle(nose, vel, Vector3.up) : 0f;
                float head = Vector3.SignedAngle(Vector3.ProjectOnPlane(rm.path.GetTangent(i), Vector3.up), nose, Vector3.up);
                float vAcross = Vector3.Dot(vel, r);
                string s = $"{Time.time - t0:0.00}s lat {lat:+0.0;-0.0} {Mathf.Abs(c.forwardSpeed) * 3.6f:0}kmh" +
                           $" st {c.steerInput:+0.00;-0.00} sl {slip:+0;-0} hd {head:+0;-0} vx {vAcross:+0.0;-0.0}" +
                           (ai != null ? $" line {ai.DebugLine:+0.0;-0.0} bias {ai.DebugBias:+0.0;-0.0}" +
                                         (float.IsNegativeInfinity(ai.DebugLeftLimit) ? "" : $" LIM {ai.DebugLeftLimit:+0.0;-0.0}") +
                                         PassNote(ai) +
                                         // pedals, gear, and what the give-way asked for
                                         $" th {c.throttleInput:0.00} br {c.brakeInput:0.00} g {c.currentGear}" +
                                         // (stage3) the speed the planner allowed here
                                         $" tg {Mathf.Min(ai.DebugTarget * 3.6f, 999f):0}" +
                                         $" bend {Mathf.Min(ai.DebugBendSpeed * 3.6f, 999f):0}@{ai.DebugBendAt:0}m wp{ai.DebugBendWp} r{(ai.DebugBendK > 1e-5f ? 1f / ai.DebugBendK : 9999f):0} e{ai.DebugBendBank:+0.00;-0.00} wp{i}" +
                                         (ai.DebugLift > 0f || ai.DebugTrafficBrake > 0f
                                             ? $" give {ai.DebugLift:0.00}/{ai.DebugTrafficBrake:0.00}" : "") : "");
                if (!trail.TryGetValue(c.name, out var q)) trail[c.name] = q = new Queue<string>();
                q.Enqueue(s);
                while (q.Count > 12) q.Dequeue();
                lastPose[c.name] = (c.transform.position, c.transform.rotation);
            }
        }
        float lastTrail;

        /// <summary>The pass this tick for the trail (" pass R VERGE"), read by
        /// reflection so the harness still builds against a baseline from
        /// before AIDriver.DebugPassSide existed.</summary>
        static readonly System.Reflection.PropertyInfo passSideProp = typeof(AIDriver).GetProperty("DebugPassSide");
        static readonly System.Reflection.PropertyInfo onVergeProp = typeof(AIDriver).GetProperty("DebugOnVerge");
        static string PassNote(AIDriver ai)
        {
            if (passSideProp == null || ai == null) return "";
            int side = (int)passSideProp.GetValue(ai);
            if (side == 0) return "";
            bool verge = onVergeProp != null && (bool)onVergeProp.GetValue(ai);
            return " pass " + (side < 0 ? "L" : "R") + (verge ? " VERGE" : "");
        }
        /// <summary>Each car's pose at its last trail sample (the recovery
        /// note looks round where the car WAS, not where it was put).</summary>
        readonly Dictionary<string, (Vector3 pos, Quaternion rot)> lastPose = new Dictionary<string, (Vector3, Quaternion)>();

        readonly List<string> kinds = new List<string>();
        readonly Dictionary<string, int> kindCount = new Dictionary<string, int>();

        void OnRespawn(CarController c, int step, float lat)
        {
            if (rm == null || c == null) return;
            if (c != rm.playerCar) respawnsN++;
            causes.PutBack(c);
            var ai = c.GetComponent<AIDriver>();
            RacePlayCheck.Note($"  recover {c.name} at {Time.time - t0:0}s ({(ai != null ? ai.LastRecoveryWhy : "?")}), " +
                               $"wp {rm.path.NearestIndex(c.transform.position)}: " +
                               (step < 0 ? $"NO clear station, seated on the centreline (asked lat {lat:+0.0;-0.0})"
                                         : $"{step} stations on, lat {lat:+0.0;-0.0}"));
            // PSX_RACE_WHY=1: what the car was doing before it was put back,
            // and what stood round it (the trail is from before the respawn:
            // FixedUpdate has not sampled the new pose yet).
            if (System.Environment.GetEnvironmentVariable("PSX_RACE_WHY") == "1")
            {
                if (trail.TryGetValue(c.name, out var tq))
                    RacePlayCheck.Note("      trail: " + string.Join(" | ", tq));
                var ts = TrafficSystem.Instance;
                if (ts != null && lastPose.TryGetValue(c.name, out var pose))
                    foreach (var rb in ts.Obstacles)
                    {
                        if (rb == null) continue;
                        Vector3 lo = Quaternion.Inverse(pose.rot) * (rb.position - pose.pos);
                        if (lo.z < -12f || lo.z > 40f || Mathf.Abs(lo.x) > 12f) continue;
                        RacePlayCheck.Note($"      traffic {rb.name} {lo.z:+0;-0} m ahead, {lo.x:+0.0;-0.0} across, " +
                                           $"{rb.linearVelocity.magnitude * 3.6f:0} km/h{(rb.useGravity ? ", WRECK" : "")}");
                    }
            }
        }

        void OnHit(CollisionResponder who, float speed, bool hard, string what)
        {
            if (rm != null && rm.playerCar != null && what == rm.playerCar.name && streetStats != null)
                streetStats.PlayerContact(who.GetComponentInParent<CarController>(), speed);
            if (speed < 6f || rm == null) return;
            if (what == PSXRacing.City.CityTrees.TrunkName) { trunkHits++; if (hard) trunkHard++; }
            if (what == PSXRacing.City.CitySigns.PostName) { postHits++; if (hard) postHard++; }
            string kind = what.StartsWith("WallColl") ? "wall" : what.StartsWith("Bank") ? "rock" :
                          what.StartsWith("Traffic") || what.Contains("traffic") ? "traffic" :
                          who.GetComponentInParent<CarController>() != null && what.Length > 0 && IsCarName(what) ? "car" : what;
            kindCount[kind] = kindCount.TryGetValue(kind, out int k) ? k + 1 : 1;
            kinds.Clear();
            foreach (var kv in kindCount) kinds.Add(kv.Key + " " + kv.Value);
            if (kind == "traffic")
            {
                bool isPlayer = who.GetComponentInParent<CarController>() == rm.playerCar;
                // aipass: a hit on a car of the ONCOMING stream from its front, whatever its speed (a queued or slowing
                // oncoming car met nose to nose is not a head-on below: it is not coming at 3 m/s)
                LaneUseWatch.TrafficHit(who.GetComponentInParent<CarController>(), lastHitOther != null ? lastHitOther.GetComponentInParent<Rigidbody>() : null, speed);
                if (isPlayer) trafficHitsPlayer++;
                else { trafficHitsRivals++; if (speed >= 10f) hardTrafficHitsRivals++; }
                // HEAD-ON: the traffic car was coming at us.
                var orb = lastHitOther != null ? lastHitOther.GetComponentInParent<Rigidbody>() : null;
                if (orb != null && Vector3.Dot(orb.linearVelocity, who.transform.forward) < -3f)
                {
                    headOns++;
                    headOnLines.Add($"HEAD-ON {who.name} at {Time.time - t0:0}s, {speed:0.0} m/s into {what}");
                    // aipass 11-17: every head-on's context, whatever its speed (the trail below is only for 15 m/s+)
                    LaneUseWatch.HeadOn(who.GetComponentInParent<CarController>(), orb, speed);
                    if (speed < 15f && trail.TryGetValue(who.name, out var trh))
                        RacePlayCheck.Note($"    before {who.name}'s head-on: " + string.Join(" | ", trh));
                }
            }
            if (speed < 10f) return;
            causes.Hit(who.GetComponentInParent<CarController>(), speed, kind, what, lastHitOther != null ? lastHitOther.GetComponentInParent<CarController>() : null);
            // The three seconds before a hard hit, for the car that took it.
            if (speed >= 15f && trail.TryGetValue(who.name, out var tr))
                RacePlayCheck.Note($"    before {who.name}'s hit: " + string.Join(" | ", tr));
            int wp = rm.path.NearestIndex(who.transform.position);
            // Where across the road: metres right of the centreline, for the
            // car and (found by name) what it hit; and which way the road bends.
            float Lat(Vector3 p)
            {
                int i = rm.path.NearestIndex(p);
                Vector3 r = Vector3.Cross(Vector3.up, rm.path.GetTangent(i)).normalized;
                return Vector3.Dot(p - rm.path.GetPoint(i), r);
            }
            // The collider that was hit (OnHitOn keeps it), not a Find by
            // name: traffic cars share names, and the old lookup reported
            // wherever ANOTHER Crown Vic happened to be.
            var other = lastHitOther != null && lastHitOther.name == what ? lastHitOther.gameObject : null;
            Vector3 t0v = rm.path.GetTangent(wp), t1v = rm.path.GetTangent(Mathf.Min(wp + 5, rm.path.Count - 1));
            float turn = Vector3.SignedAngle(t0v, t1v, Vector3.up);
            RacePlayCheck.Note($"  hit {Time.time - t0,5:0.0}s {who.name}: {speed:0.0} m/s {(hard ? "HARD" : "glancing")} into {what} at wp {wp}" +
                               $"  car lat {Lat(who.transform.position):+0.0;-0.0}" +
                               (other != null ? $", its lat {Lat(other.transform.position):+0.0;-0.0}" : "") +
                               $", road {(turn < -3f ? "bends LEFT" : turn > 3f ? "bends right" : "straight")} ({turn:0} deg over 20 m)" +
                               (other != null ? OtherInCarFrame(who.transform, other) : ""));
        }

        Collider lastHitOther;

        // HitReportedOn is raised just before HitReported for the same contact.
        void OnHitOn(CollisionResponder who, float speed, bool hard, Collider c) { lastHitOther = c; }

        static string OtherInCarFrame(Transform car, GameObject other)
        {
            Vector3 lo = car.InverseTransformPoint(other.transform.position);
            var rb = other.GetComponentInParent<Rigidbody>();
            float along = rb != null ? Vector3.Dot(rb.linearVelocity, car.forward) : 0f;
            return $" | it was {lo.z:+0.0;-0.0} m ahead, {lo.x:+0.0;-0.0} right, moving {along * 3.6f:+0;-0} km/h along our heading";
        }

        bool IsCarName(string what)
        {
            foreach (var c in rm.allCars) if (c != null && c.name == what) return true;
            return false;
        }

        // ------------------------------------------------------------------
        //  THE EYE'S ADAPTATION, traced (the colour pass, C10)
        // ------------------------------------------------------------------

        struct EyeSample { public float t, m, a, target, open; public bool tunnel; }
        readonly List<EyeSample> eye = new List<EyeSample>();
        float lastEye;
        int eyeHint = -1;

        /// <summary>Ten times a second: where the player is and what the eye
        /// is doing (ExposureAdapt, stepped by PSXGlobals this frame).</summary>
        // WP-09: how the race's frames went (the city's tile builds are the
        // spikes): frames over 33 / 50 / 100 ms and the worst, real time.
        int framesN, frames33, frames50, frames100;
        float worstFrameMs;

        // THE CITY BENCH (2026-10-02), PSX_RACE_BENCHCHECK=1 in a Charlotte
        // race: the date to winter (the planted trees must wear winter), then
        // three debug teleports - the I-277 loop, rural Beatties Ford 30 km
        // out, Uptown - each judged two seconds later: on a road, at its
        // height, not falling.
        int benchStep;
        float benchNext = 8f;
        void BenchCheck()
        {
            if (System.Environment.GetEnvironmentVariable("PSX_RACE_BENCHCHECK") != "1") return;
            var mode = FindAnyObjectByType<PSXRacing.City.CityMode>();
            var world = PSXRacing.City.CityWorld.Active;
            if (mode == null || world == null || world.Map == null) return;
            float t = Time.time - t0;
            if (t < benchNext || benchStep > 6) return;
            var car = rm.playerCar;
            switch (benchStep)
            {
                case 0:
                {
                    PSXRacing.LifeSim.DebugWorldOps.SetDay(PSXRacing.LifeSim.DebugWorldOps.DayIn(Season.Winter));
                    var want = PSXRacing.City.CityTrees.MaterialFor(PSXRacing.City.CityTrees.DressNow());
                    int trees = 0, dressed = 0;
                    foreach (var mr in world.GetComponentsInChildren<MeshRenderer>(false))
                    {
                        if (mr.gameObject.name != "Trees") continue;
                        trees++;
                        if (mr.sharedMaterial == want) dressed++;
                    }
                    RacePlayCheck.Note($"BENCH date -> {PSXRacing.LifeSim.DebugWorldOps.DateLine()}, dress {Seasons.DressNames[Seasons.CurrentDress]}: {dressed}/{trees} tiles' trees re-dressed");
                    RacePlayCheck.Check(trees > 0 && dressed == trees && Seasons.Current == Season.Winter,
                                        "the bench's date puts the planted trees in the day's dress", dressed + "/" + trees);
                    break;
                }
                case 1: case 3: case 5:
                {
                    Vector2[] spots = { LLPlan(35.2195, -80.8500), new Vector2(-8938f, 26444f), new Vector2(-2314f, 4726f) };
                    string[] names = { "I-277", "Beatties Ford", "Uptown" };
                    int k = benchStep / 2;
                    bool ok = mode.DebugTeleport(spots[k], out string where);
                    RacePlayCheck.Note($"BENCH teleport {names[k]} -> {(ok ? where : "REFUSED")}");
                    RacePlayCheck.Check(ok, "the bench can teleport to " + names[k]);
                    benchNext = t + 2f;
                    benchStep++;
                    return;
                }
                case 2: case 4: case 6:
                {
                    var p = car.transform.position;
                    bool onRoad = world.Map.NearestRoadPoint(new Vector2(p.x, p.z), 12f, false, out int ei, out float at, out float d);
                    float dy = onRoad ? p.y - world.Map.edges[ei].YAt(at) : float.NaN;
                    float vy = car.GetComponent<Rigidbody>().linearVelocity.y;
                    RacePlayCheck.Note($"  2 s later: {d:0.0} m off the road's line, {dy:+0.00;-0.00} m over its height, falling {-vy:0.0} m/s");
                    RacePlayCheck.Check(onRoad && Mathf.Abs(dy) < 1.5f && vy > -3f, "the car landed on the road and stayed there");
                    break;
                }
            }
            benchStep++;
            benchNext = t + 1f;
        }

        static Vector2 LLPlan(double lat, double lon)
        {
            const double Lat0 = 35.18456015184093, Lon0 = -80.81770185962013;
            double mLon = 111320.0 * System.Math.Cos(Lat0 * System.Math.PI / 180.0);
            return new Vector2((float)((lon - Lon0) * mLon), (float)((lat - Lat0) * 111132.0)) * PSXRacing.City.CityMap.LayoutScale;
        }

        void Update()
        {
            if (rm == null || rm.path == null || t0 <= 0f || rm.playerCar == null) return;
            float fms = Time.unscaledDeltaTime * 1000f;
            framesN++;
            if (fms > 33f) frames33++;
            if (fms > 50f) frames50++;
            if (fms > 100f) frames100++;
            if (fms > worstFrameMs) worstFrameMs = fms;
            BenchCheck();
            RailCheck();
            if (Time.time - lastEye < 0.1f) return;
            lastEye = Time.time;
            eyeHint = rm.path.NearestIndex(rm.playerCar.transform.position, eyeHint, 40);
            eye.Add(new EyeSample
            {
                t = Time.time - t0, m = eyeHint * rm.path.spacing, a = ExposureAdapt.Current,
                target = ExposureAdapt.Target, open = ExposureAdapt.Openness, tunnel = ExposureAdapt.Tunnel,
            });
        }

        /// <summary>
        /// The eye's trace, judged: through every tunnel, the gain it reached
        /// 1 and 2 s after the portal (readable in about 2 s: the settled
        /// tunnel gain is 2.4, and 1 + 1.4 x (1 - e^-2/1.2) = 2.13 at 2 s),
        /// the time it took to settle after the exit; and on the open road -
        /// open sky over the car, more than 3 s from any tunnel - the most it
        /// ever rose (no pumping under trees: at most 1.10).
        /// </summary>
        void ReportEye()
        {
            if (eye.Count == 0) { RacePlayCheck.Note("THE EYE (C10): no samples"); return; }
            float lo = float.MaxValue, hi = float.MinValue;
            foreach (var s in eye) { lo = Mathf.Min(lo, s.a); hi = Mathf.Max(hi, s.a); }
            RacePlayCheck.Note($"THE EYE (C10): {eye.Count} samples at 10 Hz, gain {lo:0.00}-{hi:0.00}");
            int tunnels = 0;
            for (int i = 0; i < eye.Count; i++)
            {
                if (!eye[i].tunnel || (i > 0 && eye[i - 1].tunnel)) continue;
                int j = i;
                while (j + 1 < eye.Count && eye[j + 1].tunnel) j++;
                tunnels++;
                float te = eye[i].t, tx = eye[j].t;
                float At(float t) { foreach (var s in eye) if (s.t >= t) return s.a; return eye[eye.Count - 1].a; }
                float a1 = At(te + 1f), a2 = At(te + 2f);
                // Settled after the exit: back within 5% of its target.
                float settle = -1f;
                for (int k = j + 1; k < eye.Count; k++)
                    if (Mathf.Abs(eye[k].a - eye[k].target) <= 0.05f * eye[k].target) { settle = eye[k].t - tx; break; }
                var trace = new System.Text.StringBuilder();
                for (float t = te - 1f; t <= tx + 3f + 1e-3f; t += 0.5f) trace.Append($" {At(t):0.00}");
                RacePlayCheck.Note($"  tunnel {tunnels}: in at {te:0.0}s ({eye[i].m:0} m), out at {tx:0.0}s ({eye[j].m:0} m); " +
                                   $"gain +1 s {a1:0.00}, +2 s {a2:0.00}; after the exit settled in {(settle >= 0f ? settle.ToString("0.0") + " s" : "never")}");
                RacePlayCheck.Note("    gain every 0.5 s from 1 s before the portal to 3 s after the exit:" + trace);
                if (tx - te >= 2f)
                    RacePlayCheck.Check(a2 >= 1.9f, $"tunnel {tunnels}: the eye has opened up 2 s in (gain >= 1.9)", a2.ToString("0.00"));
                RacePlayCheck.Check(settle >= 0f && settle <= 2.5f, $"tunnel {tunnels}: the exit's bloom settles within 2.5 s",
                                    settle >= 0f ? settle.ToString("0.0") + " s" : "never");
            }
            // The open road, away from the tunnels.
            float openMax = 1f; int openN = 0, crossings = 0; bool above = false;
            float shadeMax = 1f; int shadeN = 0;
            for (int i = 0; i < eye.Count; i++)
            {
                bool nearTunnel = false;
                for (int k = Mathf.Max(0, i - 30); k <= i && !nearTunnel; k++) nearTunnel |= eye[k].tunnel;
                if (nearTunnel || eye[i].tunnel) { above = false; continue; }
                if (eye[i].open >= 0.99f)
                {
                    openN++;
                    openMax = Mathf.Max(openMax, eye[i].a);
                    bool now = eye[i].a > 1.10f;
                    if (now && !above) crossings++;
                    above = now;
                }
                else { shadeN++; shadeMax = Mathf.Max(shadeMax, eye[i].a); }
            }
            RacePlayCheck.Note($"  open road: {openN} samples, gain at most {openMax:0.00}, {crossings} rise(s) over 1.10; " +
                               $"under something (a bridge, a building's shadow): {shadeN} samples, gain at most {shadeMax:0.00}");
            // A deck run comes OUT of a dark deck onto the street and the roof:
            // the eye's gain there is the exit settling (the tunnel exit's
            // bloom), not pumping on an open road - reported, not judged.
            if (TrackCatalog.At(RaceHandoff.TrackIndex).IsDeckRun)
                RacePlayCheck.Note($"  deck run: gain {openMax:0.00} under an open sky (out of the deck; not judged)");
            else
            RacePlayCheck.Check(openMax <= 1.10f, "no pumping on the open road (gain <= 1.10 under an open sky)", openMax.ToString("0.00"));
        }

        void Done()
        {
            Time.captureDeltaTime = 0f;
            Time.timeScale = 1f;
            Time.maximumDeltaTime = 1f / 3f;
            Application.targetFrameRate = -1;
            StopAllCoroutines();
            CollisionResponder.HitReported -= OnHit;
            CollisionResponder.HitReportedOn -= OnHitOn;
            RaceManager.Respawned -= OnRespawn;
            RacePlayCheck.Done();
        }
    }
}
