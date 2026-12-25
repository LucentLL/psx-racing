using UnityEngine;
using PSXRacing;
using PSXRacing.LifeSim;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// THE STANDING START (owner 2026-12-24, LAB row "launchrevs"). The model's own rules need no scene; the car in the
    /// running game is tools\launch-play-check.ps1. Only these, without Unity:
    ///   tools\citysim.ps1 -Method PSXRacing.EditorTools.LifeSimSelfTest.RunLaunch
    /// </summary>
    public static partial class LifeSimSelfTest
    {
        public static void RunLaunch()
        {
            log = new System.Text.StringBuilder();
            failures = 0;
            RunLaunchTests();
            Line(failures == 0 ? "LAUNCH SELF-TEST OK" : "LAUNCH SELF-TEST FAILED (" + failures + ")");
            Debug.Log(log.ToString());
            System.IO.File.WriteAllText(System.IO.Path.Combine(Application.dataPath, "../PSXRacing_selftest_launch.txt"), log.ToString());
        }

        /// <summary>The table for the city: the rows every city race's grid finds between its junctions, as laid and with the live grid
        /// (tools\citysim.ps1 -Method PSXRacing.EditorTools.LifeSimSelfTest.RunLaunchCity).</summary>
        public static void RunLaunchCity()
        {
            log = new System.Text.StringBuilder();
            failures = 0;
            // (the yellow lines' two late rules ask for the bake's patch plan; the grids do not need them)
            var lines = (PSXRacing.City.LineModel.PatchLinesOn, PSXRacing.City.LineModel.YellowCurveOn);
            PSXRacing.City.LineModel.PatchLinesOn = PSXRacing.City.LineModel.YellowCurveOn = false;
            var map = PSXRacing.City.CityMap.Get();
            CityTracks.Register(map);
            PSXRacing.City.CityWorld.TrimsFor(map);
            int races = 0, wide = 0, worse = 0;
            Check(CityTracks.Files.Count > 0, "the races of Resources/CityTracks are among them", CityTracks.Files.Count + " files");
            foreach (var t in TrackCatalog.All)
            {
                if (!t.IsCityRace || t.IsDeckRun) continue;
                var route = map.RouteById(t.cityRoute);
                if (route == null) { Check(false, t.id + ": its route is on the map"); continue; }
                races++;
                LaunchGrid.ForTools = false; var old = RoadSide.PlanGrid(map, route, t.TurnedRound, RaceField.MaxCars);
                LaunchGrid.ForTools = true; var now = RoadSide.PlanGrid(map, route, t.TurnedRound, RaceField.MaxCars);
                LaunchGrid.ForTools = null;
                string Say(RoadSide.GridPlan p) => p.blocked == int.MaxValue ? "as laid" : p.row.ToString("0.0") + " m rows, " + p.ahead.ToString("0") + " m on, " + p.blocked + " blocked";
                if (now.row == LaunchRows.RowM) wide++;
                if (now.blocked > old.blocked) worse++;
                Line($"  {t.id,-22} {Say(old),-34} -> {Say(now)}");
            }
            LaunchDeckStreets(map);
            LaunchDeckGrids(map);
            (PSXRacing.City.LineModel.PatchLinesOn, PSXRacing.City.LineModel.YellowCurveOn) = lines;
            Check(races > 0 && worse == 0, "no city grid stands worse for the wider rows", wide + " of " + races + " get them");
            System.IO.File.WriteAllText(System.IO.Path.Combine(Application.dataPath, "../PSXRacing_selftest_launch_city.txt"), log.ToString());
            Debug.Log(log.ToString());
        }

        /// <summary>The deck runs that start in the street: is the 32 m of its lane behind the line, where four cars stand in the wide
        /// rows, clear of junctions, crosswalks and the mouths of driveways, lots, filling stations and other decks on that side? No car is
        /// ever parked on a street (CityPropKit.ParkCar: stalls and roofs). LaunchRows.StreetRoom must be this answer. The surveyed
        /// driveways count only where the project has them (CityPlan/charlotte_lotplan.bytes).</summary>
        static void LaunchDeckStreets(PSXRacing.City.CityMap map)
        {
            Line("the deck runs that start in the street:");
            var trims = PSXRacing.City.CityWorld.TrimsFor(map);
            var houses = PSXRacing.City.CityBuildings.Precompute(map);
            foreach (var deck in PSXRacing.City.CityDecks.All) PSXRacing.City.CityDecks.Solve(map, deck);
            foreach (var t in TrackCatalog.All)
            {
                if (!t.IsDeckRun || t.deckLeg == PSXRacing.City.DeckRun.Down) continue;
                var go = new GameObject("~deckStreet");
                var path = go.AddComponent<TrackPath>();
                var own = PSXRacing.City.DeckRun.Find(t.deckWay);
                if (!PSXRacing.City.DeckRun.BuildPath(map, own, path, out int line, t.deckLeg)) { Check(false, t.id + ": the run can be laid"); Object.DestroyImmediate(go); continue; }
                Vector2 At(float back, out Vector2 fwd)   // so many meters of road behind the line (minus: past it), not of waypoints
                {
                    for (int i = back < 0f ? line + 1 : line; ; i += back < 0f ? 1 : -1)
                    {
                        Vector2 a = new Vector2(path.waypoints[i - 1].x, path.waypoints[i - 1].z), b = new Vector2(path.waypoints[i].x, path.waypoints[i].z);
                        float step = Vector2.Distance(a, b);
                        fwd = (b - a) / step;
                        if (back < 0f) { if (-back <= step || i >= path.Count - 1) return a - fwd * back; back += step; }
                        else { if (back <= step || i <= 1) return b - fwd * Mathf.Min(back, step); back -= step; }
                    }
                }
                const float Tail = 32f;
                var bad = new System.Collections.Generic.List<string>(); var far = new System.Collections.Generic.List<string>();
                // junctions and crosswalks, and the pavement, under every place of a car from the first to the last
                string road = ""; float jFrom = -1f, jTo = -1f, off = 0f;
                for (float back = LaunchRows.FrontM; back <= LaunchRows.FrontM + 3f * LaunchRows.RowM + 0.01f; back += 0.5f)
                {
                    var p = At(back, out var fwd);
                    if (!map.NearestRoadPoint(p, 12f, false, out int ei, out float s, out float dist)) { bad.Add("no street at " + back.ToString("0") + " m"); continue; }
                    var e = map.edges[ei];
                    string n = e.name + " e" + ei + (e.oneway ? " one-way" : "") + " " + e.lanes + " lanes";
                    if (!road.Contains(n)) road += (road == "" ? "" : ", ") + n;
                    if (RoadSide.OnJunction(map, e, s, out _, out _)) { if (jFrom < 0f) jFrom = back; jTo = back; }
                    var tan = e.TangentAt(s); if (Vector2.Dot(tan, fwd) < 0f) tan = -tan;
                    off = Mathf.Max(off, Vector2.Angle(tan, fwd));
                }
                if (jFrom >= 0f) bad.Add("a junction or crosswalk under a car standing " + jFrom.ToString("0.0") + " to " + jTo.ToString("0.0") + " m behind the line");
                if (off > 8f) bad.Add("the lane turns " + off.ToString("0") + " degrees off its street");
                // mouths
                var lo = At(0f, out _); var hi = lo;
                for (float back = 0f; back <= Tail; back += 2f) { var p = At(back, out _); lo = Vector2.Min(lo, p); hi = Vector2.Max(hi, p); }
                lo -= Vector2.one * 15f; hi += Vector2.one * 15f;
                bool oneWay = map.edges[own.streetEdge].oneway;
                void Mouth(string what, Vector2 m, float half)
                {
                    if (m.x < lo.x || m.y < lo.y || m.x > hi.x || m.y > hi.y) return;
                    float at = 0f, best = 1e9f, lat = 0f;
                    for (float back = -6f; back <= Tail + 8f; back += 0.25f)
                    {
                        var p = At(back, out var fwd); float d = Vector2.Distance(p, m);
                        if (d < best) { best = d; at = back; lat = Vector2.Dot(m - p, new Vector2(fwd.y, -fwd.x)); }
                    }
                    if (best > 14f) return;
                    string say = what + " " + at.ToString("0") + " m behind the line, " + (lat > 0f ? "right" : "left") + ", " + (2f * half).ToString("0") + " m wide";
                    (at + half > 1f && at - half < Tail && (lat > 0f || oneWay) ? bad : far).Add(say);
                }
                if (map.lotEntrances != null) for (int i = 0; i < map.lotEntrances.Length; i++) { PSXRacing.City.CityMeshes.LotEntranceFrame(map, i, out var m, out _, out _); Mouth("a lot's entrance", m, map.lotEntrances[i].half); }
                if (map.stations != null) foreach (var st in map.stations) foreach (var d in st.drives) Mouth("a filling station's driveway", d.mouth, d.half);
                foreach (var d in PSXRacing.City.CityDecks.All) if (d.ok) Mouth(d == own ? "its own driveway" : "another deck's driveway", d.roadEdge, PSXRacing.City.CityDecks.OpeningM * 0.5f);
                var drives = new System.Collections.Generic.List<PSXRacing.City.CityHouses.Driveway>();
                PSXRacing.City.CityHouses.DrivewaysNear(map, trims, houses, lo, hi, drives);
                foreach (var d in drives) Mouth("a driveway", (d.quad[0] + d.quad[1]) * 0.5f, Vector2.Distance(d.quad[0], d.quad[1]) * 0.5f);
                Line($"  {t.id,-20} {road}, line at waypoint {line}" + (bad.Count == 0 ? "; CLEAR" : "; NOT CLEAR: " + string.Join("; ", bad)) + (far.Count > 0 ? "  (does not count: " + string.Join("; ", far) + ")" : ""));
                Check((bad.Count == 0) == LaunchRows.HasStreetRoom(t), t.id + (bad.Count == 0 ? ": its street has the room, wide rows" : ": no room, the old rows"));
                if (bad.Count == 0)
                {
                    // the four places as CityMode.SetupDeckRun lays them, and where the wide rows put them
                    var laid = new System.Collections.Generic.List<Vector3>();
                    for (int slot = 0; slot < RaceField.DragAndDeckCars; slot++)
                    {
                        float f = line - (9f + slot * 6.5f) / path.spacing; int i = Mathf.FloorToInt(f);
                        laid.Add(Vector3.Lerp(path.GetPoint(i), path.GetPoint(i + 1), f - i) + Vector3.up * 0.35f);
                    }
                    var poses = LaunchRows.Poses(path, laid, true, out string why);
                    float worst = 0f;
                    if (poses != null) for (int slot = 0; slot < poses.Count; slot++) worst = Mathf.Max(worst, Vector2.Distance(new Vector2(poses[slot].pos.x, poses[slot].pos.z), At(LaunchRows.FrontM + slot * LaunchRows.RowM, out _)));
                    Check(poses != null && worst < 0.4f, t.id + ": four cars in single file, 8.5 m apart, in their lane", why ?? worst.ToString("0.00") + " m off at most");
                }
                Object.DestroyImmediate(go);
            }
        }

        /// <summary>The deck runs whose grid stays in the old rows, where everybody leaves alike (LaunchGrid.Even): how close the four
        /// stand and how steep, as CityMode.SetupDeckRun lays them. Then the paper: two cars alike, one behind the other, both flat from GO,
        /// the one behind with warm tires (they count from 60 feet on, CarController.GridEven). He may not come nearer in the jump, and
        /// not a car's air over the whole straight. NOT the race itself: a rival in these rows holds back behind the one before him (in PC142
        /// too), and full gas into him touches after a second (LaunchPlayCheck.Venues, DeckRunTryon, row ON and OFF).</summary>
        static void LaunchDeckGrids(PSXRacing.City.CityMap map)
        {
            Line("the deck runs where everybody leaves alike:");
            float Gain(float over, bool jump)   // meters the car behind gains until he has done so many
            {
                float most = 0f; const float D = 1f / 60f;
                foreach (float strength in new[] { 0.6f, 1.0f, 1.4f, 2.2f })
                {
                    var c = LaunchCar(strength, out var torque, out var grip); c.oldHold = 5200f;
                    float xa = 0f, va = 0f, aa = 0f, xb = 0f, vb = 0f, ab = 0f;
                    for (float t = 0f; xb < over && t < 20f; t += D)
                    {
                        float warm = jump ? 1.05f : Mathf.Lerp(1f, 1.05f, (xb - LaunchModel.SixtyFeet) / 20f);
                        float fa = Mathf.Min(grip(aa), torque(LaunchModel.OldRpm(in c, va)) * c.gear * c.eff / c.radius), fb = Mathf.Min(warm * grip(ab), torque(LaunchModel.OldRpm(in c, vb)) * c.gear * c.eff / c.radius);
                        aa = Mathf.Lerp(aa, fa / 1400f, 0.25f); va += fa / 1400f * D; xa += va * D;
                        ab = Mathf.Lerp(ab, fb / 1400f, 0.25f); vb += fb / 1400f * D; xb += vb * D;
                    }
                    most = Mathf.Max(most, xb - xa);
                }
                return most;
            }
            float sixty = Gain(LaunchModel.SixtyFeet, false), straight = Gain(PSXRacing.City.DeckRun.LeadInM, false), otherwise = Gain(PSXRacing.City.DeckRun.LeadInM, true);
            int runs = 0; float leastAir = 99f, steepest = 0f;
            foreach (var deck in PSXRacing.City.CityDecks.All) PSXRacing.City.CityDecks.Solve(map, deck);
            foreach (var t in TrackCatalog.All)
            {
                if (!t.IsDeckRun || !LaunchRows.OldRows(t)) continue;
                runs++;
                var go = new GameObject("~deckGrid"); var path = go.AddComponent<TrackPath>(); var own = PSXRacing.City.DeckRun.Find(t.deckWay);
                var grid = new System.Collections.Generic.List<(Vector3 pos, Vector3 fwd)>(); float slope = 0f, wall = 99f;
                bool laid = PSXRacing.City.DeckRun.BuildPath(map, own, path, out int line, t.deckLeg);
                for (int slot = 0; laid && slot < RaceField.DragAndDeckCars; slot++)
                {
                    if (t.deckLeg == PSXRacing.City.DeckRun.Down)
                    {
                        PSXRacing.City.DeckRun.RoofGrid(own, slot, out var p, out var r, out float back);
                        grid.Add((p, r * Vector3.forward)); wall = Mathf.Min(wall, back);
                        slope = Mathf.Max(slope, Mathf.Asin(Mathf.Clamp(Mathf.Abs((r * Vector3.forward).y), 0f, 1f)) * Mathf.Rad2Deg);
                    }
                    else
                    {
                        float f = Mathf.Clamp(line - (9f + slot * 6.5f) / path.spacing, 0f, path.Count - 1.001f); int i = Mathf.FloorToInt(f);
                        Vector3 way = path.GetTangent(i); slope = Mathf.Max(slope, Mathf.Asin(Mathf.Clamp(Mathf.Abs(way.normalized.y), 0f, 1f)) * Mathf.Rad2Deg);
                        way.y = 0f; grid.Add((Vector3.Lerp(path.GetPoint(i), path.GetPoint(i + 1), f - i), way.normalized));
                    }
                }
                Object.DestroyImmediate(go);
                if (!laid) { Check(false, t.id + ": the run can be laid"); continue; }
                bool wide = LaunchRows.Room(grid, out float least); float air = least - 4.6f;
                leastAir = Mathf.Min(leastAir, air); steepest = Mathf.Max(steepest, slope);
                Line($"  {t.id,-20} {grid.Count} cars, {least:0.00} m to the car ahead ({air:0.00} m of air behind a 4.6 m car), the road {slope:0.0} degrees" + (wall < 99f ? $", the wall {wall:0.0} m behind the last" : ""));
                Check(!wide && air - straight > 0.4f, t.id + ": two cars alike, both flat from GO, keep apart", (air - straight).ToString("0.00") + " m left at the driveway");
            }
            Check(runs == 13 && sixty < 0.01f, "thirteen runs; nobody gains in the first 60 feet, whatever he did before GO", runs + " runs, " + sixty.ToString("0.000") + " m; to the driveway " + straight.ToString("0.00") +
                  " m (warm tires counting from GO: " + otherwise.ToString("0.00") + "); the least air " + leastAir.ToString("0.00") + " m, the steepest " + steepest.ToString("0.0") + " degrees");
        }

        /// <summary>In the full suite, on the map it has loaded.</summary>
        static void TestLaunchDeckStreets()
        {
            var map = PSXRacing.City.CityMap.Get();
            if (map != null) { LaunchDeckStreets(map); LaunchDeckGrids(map); }
        }

        internal static void RunLaunchTests()
        {
            Guard(nameof(TestLaunchEngine), TestLaunchEngine);
            Guard(nameof(TestLaunchStarts), TestLaunchStarts);
            Guard(nameof(TestLaunchHeat), TestLaunchHeat);
            Guard(nameof(TestLaunchWear), TestLaunchWear);
            Guard(nameof(TestLaunchHands), TestLaunchHands);
            Guard(nameof(TestLaunchRows), TestLaunchRows);
            Guard(nameof(TestLaunchVenues), TestLaunchVenues);
        }

        /// <summary>A rear drive with a flat curve, 1400 kg: weak at 0.5 (it cannot spin its wheels), strong at 1.4.</summary>
        static LaunchModel.Car LaunchCar(float strength, out System.Func<float, float> torque, out System.Func<float, float> grip)
        {
            const float Kg = 1400f, Gear = 12f, Radius = 0.31f, Eff = 0.88f;
            System.Func<float, float> g = a => 1.25f * 1.05f * (Kg * 9.81f * 0.48f + Kg * a * 0.19f);
            float peak = strength * g(5f) * Radius / (Gear * Eff);
            System.Func<float, float> t = r => peak * Mathf.Clamp01(1f - Mathf.Pow((r - 4200f) / 6500f, 2f));
            torque = t; grip = g;
            return LaunchModel.Make(800f, 6800f, 7300f, LaunchModel.InertiaFor(3f, 0), peak, Gear, Eff, Radius, false, t, g(5f));
        }

        static void TestLaunchEngine()
        {
            Line("the grid, the engine by itself:");
            const float Dt = 1f / 60f;
            var c = LaunchCar(1.1f, out var torque, out _);
            var s = new LaunchModel.State { rpm = c.idle };
            float up = 0f;
            while (s.rpm < c.redline && up < 9f) { LaunchModel.FreeRev(in c, ref s, 1f, torque(s.rpm), Dt); up += Dt; }
            Check(up > 0.7f && up < 2.5f, "idle to the redline in a time a key can stop inside", up.ToString("0.00") + " s");
            float lo = 1e9f, hi = 0f; bool cut = false;
            for (int i = 0; i < 180; i++) { LaunchModel.FreeRev(in c, ref s, 1f, torque(s.rpm), Dt); if (i > 60) { lo = Mathf.Min(lo, s.rpm); hi = Mathf.Max(hi, s.rpm); cut |= s.onLimiter; } }
            Check(cut && hi <= c.limit + 0.5f && lo > c.limit - 250f && hi - lo > 15f, "held flat it bounces on the limiter", lo.ToString("0") + "-" + hi.ToString("0"));
            float down = 0f;
            while (s.rpm > c.idle + 30f && down < 9f) { LaunchModel.FreeRev(in c, ref s, 0f, torque(s.rpm), Dt); down += Dt; }
            Check(down > 0.6f && down < 4f, "and falls back to idle when lifted", down.ToString("0.00") + " s");
            // a finger on a key: on under the figure, off over it, 0.12 s late
            float aim = c.hold; bool key = false; float sw = 0f; lo = 1e9f; hi = 0f;
            var seen = new System.Collections.Generic.Queue<float>();
            for (int i = 0; i < 420; i++)
            {
                seen.Enqueue(s.rpm);
                float shown = seen.Count > 7 ? seen.Dequeue() : c.idle;
                sw += Dt;
                if (shown < aim != key && sw > 0.07f) { key = !key; sw = 0f; }
                LaunchModel.FreeRev(in c, ref s, key ? 1f : 0f, torque(s.rpm), Dt);
                if (i > 180) { lo = Mathf.Min(lo, s.rpm); hi = Mathf.Max(hi, s.rpm); }
            }
            Check(hi - lo < 0.3f * c.redline && lo < aim && hi > aim, "tapping a key keeps it round " + aim.ToString("0"), lo.ToString("0") + "-" + hi.ToString("0"));
        }

        static void TestLaunchStarts()
        {
            Line("the grid, the start:");
            foreach (float strength in new[] { 0.6f, 1.0f, 1.4f })
            {
                var c = LaunchCar(strength, out var torque, out var grip);
                float T(float rpm) => LaunchModel.Estimate(in c, torque, grip, 1400f, rpm, rpm > c.idle + 1f ? 1f : 0f);
                float idle = T(c.idle), low = T(Mathf.Lerp(c.idle, c.redline, 0.15f)), high = T(c.limit - 60f), best = 99f, at = 0f;
                for (float r = c.idle; r < c.limit; r += 200f) { float t = T(r); if (t < best) { best = t; at = r; } }
                Check(best < idle - 0.12f && best < low - 0.03f && best <= high + 0.001f && at > c.idle + 0.15f * (c.redline - c.idle),
                      "drive " + strength.ToString("0.0") + " x grip: there are revs that leave quicker than idle, low and the limiter",
                      best.ToString("0.00") + " s at " + at.ToString("0") + "; idle " + idle.ToString("0.00") + ", low " + low.ToString("0.00") + ", limiter " + high.ToString("0.00"));
                // the driving model's own start (PC141's), on the same paper
                var c2 = c; c2.oldHold = 5200f;
                float told = 0f, x = 0f, v = 0f, a = 0f; const float D = 1f / 60f;
                while (x < LaunchModel.SixtyFeet && told < 9f)
                {
                    float f = Mathf.Min(grip(a), torque(LaunchModel.OldRpm(in c2, v)) * c2.gear * c2.eff / c2.radius);
                    a = Mathf.Lerp(a, f / 1400f, 0.25f); v += f / 1400f * D; x += v * D; told += D;
                }
                float flat = LaunchModel.Estimate(in c2, torque, grip, 1400f, c.limit - 60f, 1f), right = LaunchModel.Estimate(in c2, torque, grip, 1400f, at, 1f);
                Check(flat <= told + 0.02f && right < told - 0.02f && right <= flat + 0.001f, "the pedal held flat from before GO leaves no slower than in PC141, the right revs quicker",
                      "PC141 " + told.ToString("0.00") + ", flat " + flat.ToString("0.00") + ", right " + right.ToString("0.00"));
                Check(idle < best + 1.2f && high < best + 0.6f, "and no start is a disaster", (idle - best).ToString("0.00") + " / " + (high - best).ToString("0.00"));
            }
            Check(LaunchModel.Grip(0f, 5f) == 0f && LaunchModel.Grip(LaunchModel.PeakSlip, 0f) > LaunchModel.Grip(6f, 0f), "a tire holds most at a little slip, less when it spins");
            Check(Mathf.Abs(LaunchModel.Grip(6f, 40f) - 1f) < 1e-4f, "and at speed it is the driving model's own circle");
            Check(LaunchGrid.Reaction(1f) < LaunchGrid.Reaction(0f) && LaunchGrid.RevError(1f) < LaunchGrid.RevError(0f) && LaunchGrid.Reaction(1f) > 0f,
                  "a better driver sees GO sooner and sits nearer his best revs");
        }

        static void TestLaunchHeat()
        {
            Line("the grid, the tires:");
            Check(LaunchModel.HeatGrip(0f) == 1f, "no burnout, no change: exactly 1");
            float h = 0f, warmAt = -1f, greasyAt = -1f, most = 0f;
            for (int i = 0; i < 60 * 8; i++)
            {
                h = LaunchModel.Heat(h, 12f, 1f / 60f);
                float g = LaunchModel.HeatGrip(h);
                most = Mathf.Max(most, g);
                if (warmAt < 0f && g > 1.04f) warmAt = i / 60f;
                if (greasyAt < 0f && g < 1f) greasyAt = i / 60f;
            }
            Check(most <= 1.0501f && warmAt > 1f && warmAt < 3f, "a short burnout warms them: 5 % at the most", warmAt.ToString("0.0") + " s to +4 %");
            Check(greasyAt > warmAt + 1f && LaunchModel.HeatGrip(h) > 0.93f, "overdone they go greasy", "under 1 after " + greasyAt.ToString("0.0") + " s, " + LaunchModel.HeatGrip(h).ToString("0.000") + " at the end");
            float cool = 1f, t = 0f;
            while (LaunchModel.HeatGrip(cool) > 1.01f && t < 120f) { cool = LaunchModel.Heat(cool, 0f, 1f / 60f); t += 1f / 60f; }
            Check(t > 5f && t < 40f, "and they cool on the way to the first corners", t.ToString("0") + " s");
        }

        static void TestLaunchHands()
        {
            Line("the grid, READY by touch, wheel, pad and keys:");
            bool road = true, pedals = true, wheel = true, top = true, wide = true;
            foreach (var s in new[] { new Vector2(2400, 1080), new Vector2(2532, 1170), new Vector2(3120, 1440), new Vector2(1280, 720), new Vector2(2048, 1536), new Vector2(2520, 1080) })
            {
                float unit = Mathf.Sqrt(s.x / 1280f * (s.y / 720f));
                road &= LaunchGrid.RoadTap(new Vector2(0.5f * s.x, 0.6f * s.y), s);
                for (float y = 0f; y <= s.y; y += 0.02f * s.y)
                {
                    pedals &= !LaunchGrid.RoadTap(new Vector2(s.x - TouchControls.PedalsInset * unit, y), s) && !LaunchGrid.RoadTap(new Vector2(s.x - 40f * unit, y), s);
                    wheel &= !LaunchGrid.RoadTap(new Vector2(TouchControls.WheelInset * unit, y), s) && !LaunchGrid.RoadTap(new Vector2(60f * unit, y), s);
                }
                for (float x = 0f; x <= s.x; x += 0.02f * s.x) top &= !LaunchGrid.RoadTap(new Vector2(x, s.y - (TouchControls.ActionTopInset + TouchControls.ActionH) * unit), s);
                float from = s.x, to = 0f;
                for (float x = 0f; x <= s.x; x += 0.01f * s.x) if (LaunchGrid.RoadTap(new Vector2(x, 0.6f * s.y), s)) { from = Mathf.Min(from, x); to = Mathf.Max(to, x); }
                wide &= to - from > 0.4f * s.x;
            }
            Check(road && wide, "a finger on the road is READY, on phones and tablets, and there is room for it");
            Check(pedals, "a hand on the pedals, the handbrake or the shifter is not");
            Check(wheel && top, "nor on the wheel, MENU or the buttons at the top");
            bool said = true; int most = 0;
            for (int layout = 0; layout < 3; layout++)
                for (int hands = 0; hands < 5; hands++)
                {
                    var lines = LaunchGrid.Words(5, layout, hands).Split('\n');
                    said &= lines.Length == (layout == 2 ? 3 : 4) && lines[1].Contains("GREEN") && lines[2].Contains("BURNOUT") == (layout != 2) &&
                            lines[lines.Length - 1].EndsWith(": START THE COUNTDOWN");
                    foreach (var l in lines) most = Mathf.Max(most, l.Length);
                }
            for (int layout = 0; layout < 3; layout++)
                for (int hands = 0; hands < 5; hands++)
                {
                    string even = LaunchGrid.Words(5, layout, hands, true);
                    said &= !even.Contains("GREEN") && !even.Contains("BEST") && even.Contains(": REV THE ENGINE\n") && even.Split('\n').Length == LaunchGrid.Words(5, layout, hands).Split('\n').Length;
                }
            Check(said && most <= 44, "everybody is told his own pedals, what they are good for and his own way on, on lines that fit", most + " letters at most");
        }

        static void TestLaunchRows()
        {
            Line("the grid, the room between the rows:");
            Check(LaunchRows.RowM - 4.55f > 3.9f && LaunchRows.FrontM > 2.9f, "four meters of air, and every nose behind the line");
            // roads as they are built: waypoints 4 m apart by name, closer on a bend, and an end not far behind the line
            Try("a straight road", 8, 4f, 0f, 30, LaunchRows.RowM);
            Try("waypoints of 3.7 m", 8, 3.7f, 0f, 30, LaunchRows.RowM);
            Try("a bend of 66 degrees in 44 m", 8, 3.75f, 6f, 30, LaunchRows.RowM);
            Try("the same to the left", 8, 3.75f, -6f, 30, LaunchRows.RowM);
            Try("seven cars on it", 7, 3.75f, -6f, 30, LaunchRows.RowM);
            Try("32 m behind the line", 8, 4f, 0f, 8, 8.1f);
            Try("31 m, uneven", 8, 3.88f, 0f, 8, 8.1f);
            Try("27 m: nobody is moved", 8, 3.4f, 0f, 8, 0f);

            // rows: what the closest pair has at least (0: no room, the grid stays as laid)
            void Try(string what, int cars, float step, float bend, int line, float rows)
            {
                var go = new GameObject("RowsProbe");
                try
                {
                    var path = go.AddComponent<TrackPath>();
                    var pts = new Vector3[60];
                    for (int i = 1; i < pts.Length; i++) pts[i] = pts[i - 1] + Quaternion.Euler(0f, bend * i, 0f) * Vector3.forward * step;
                    path.waypoints = pts; path.spacing = 4f; path.pointToPoint = true; path.roadWidth = 6.1f;
                    var laid = new System.Collections.Generic.List<Vector3>();
                    for (int slot = 0; slot < cars; slot++)   // the builder's own sums
                    {
                        float at = line - (9f + RaceField.Row(slot) * 6.5f) / path.spacing; int i0 = Mathf.FloorToInt(at);
                        laid.Add(Vector3.Lerp(pts[i0], pts[i0 + 1], at - i0) + path.GetRotation(i0) * Vector3.right * (RaceField.Side(slot) * 1.525f) + Vector3.up * 0.35f);
                    }
                    var poses = LaunchRows.Poses(path, laid, false, out string why);
                    if (poses == null) { Check(rows == 0f, "wide rows, " + what, why); return; }
                    bool room = LaunchRows.Room(poses.ConvertAll(p => (p.pos, p.rot * Vector3.forward)), out float least), on = true;
                    foreach (var p in poses) on &= OnRoad(path, p.pos);
                    float nose = Vector3.Dot(pts[line] - 0.5f * (poses[0].pos + poses[1].pos), path.GetTangent(line)), tail = Vector3.Dot(poses[cars - 1].pos - pts[0], path.GetTangent(0));
                    Check(rows > 0f && room && on && least > rows - 0.02f && least < rows + 0.6f && nose > 2.9f && nose < 4.3f && tail > 2.7f, "wide rows, " + what,
                          least.ToString("0.00") + " m, the front row " + nose.ToString("0.0") + " m behind the line, the last " + tail.ToString("0.0") + " m from the road's end");
                }
                finally { Object.DestroyImmediate(go); }
            }
        }

        static void TestLaunchVenues()
        {
            Line("the grid, where the pedals are live:");
            int roofs = 0, roofsOld = 0, streets = 0, streetsOld = 0, others = 0, othersOld = 0, dead = 0, off = 0;
            RaceHandoff.ClearAll();
            try
            {
                foreach (var t in TrackCatalog.All)
                {
                    LaunchGrid.ForTools = true;
                    bool live = LaunchGrid.LiveStart(t, false);
                    if (!live) dead++;
                    int stays = LaunchRows.OldRows(t) ? 1 : 0;
                    if (t.IsDeckRun && t.deckLeg == PSXRacing.City.DeckRun.Down) { roofs++; roofsOld += stays; }
                    else if (t.IsDeckRun && !LaunchRows.HasStreetRoom(t)) { streets++; streetsOld += stays; }
                    else { others++; othersOld += stays; }
                    LaunchGrid.ForTools = false;
                    if (LaunchGrid.LiveStart(t, false)) off++;
                }
                LaunchGrid.ForTools = true;
                Check(dead == 0, "no race greets anybody with dead pedals", (roofs + streets + others) + " venues");
                Check(roofs > 0 && roofsOld == roofs, "on a deck's roof everybody leaves alike", roofs + " roof starts");
                Check(streets > 0 && streetsOld == streets, "so they do on a deck's street without the room for wide rows", streets + " runs");
                Check(others > 0 && othersOld == 0, "everywhere else the right revs win the start", others + " venues");
                Check(!LaunchGrid.LiveStart(TrackCatalog.At(TrackCatalog.CheckVenue), true), "a rolling start does not");
                Check(off == 0, "and with the row OFF nowhere");
            }
            finally { LaunchGrid.ForTools = null; }
            // the last word is the grid's own: nobody closer behind another than a wide row
            bool Has(int cars, float row, bool single, out float least)
            {
                var g = new System.Collections.Generic.List<(Vector3, Vector3)>();
                for (int i = 0; i < cars; i++) g.Add((new Vector3(single ? 0f : 1.6f * RaceField.Side(i), 0f, -row * (single ? i : RaceField.Row(i))), Vector3.forward));
                return LaunchRows.Room(g, out least);
            }
            bool wide = Has(8, LaunchRows.RowM, false, out float w) && Has(4, LaunchRows.RowM, true, out _), abreast = Has(2, 6.5f, false, out _) && Has(1, 6.5f, true, out _);
            bool old = Has(8, 6.5f, false, out float o) || Has(3, 6.5f, false, out _) || Has(4, 6.5f, true, out _) || Has(4, 5.6f, false, out _);
            Check(wide && abreast && !old, "and nowhere do they win where a car stands closer behind another than a wide row", w.ToString("0.0") + " m is room, " + o.ToString("0.0") + " m is not");
        }

        /// <summary>TestGridStaging, one built scene, the last thing done with it: the grid as THIS venue lays it (turned round, or behind a
        /// section's own line), spread into the wider rows, has live pedals - by the game's own measure - and stands on the road.</summary>
        static void TestLaunchRowsIn(TrackPath path, RaceHandoffApplier applier, TrackCatalog.TrackDef def)
        {
            if (path.drag) return;
            if (def.TurnedRound) applier.ApplyReversal(path, def);
            if (def.IsSprintVariant) applier.ApplySprint(path, def);
            var laid = new System.Collections.Generic.List<Vector3>();
            foreach (var ai in applier.aiCars) if (ai != null) laid.Add(ai.transform.position);
            laid.Add(applier.playerCar.transform.position);
            var poses = LaunchRows.Poses(path, laid, false, out string why);
            if (poses == null) { Check(false, def.id + ": the wider rows of a live grid find room", why); return; }
            bool room = LaunchRows.Room(poses.ConvertAll(p => (p.pos, p.rot * Vector3.forward)), out float least);
            bool on = true, facing = true; float step = 0f, moved = 0f;
            for (int i = 0; i < poses.Count; i++)
            {
                on &= OnRoad(path, poses[i].pos);
                facing &= Vector3.Dot(poses[i].rot * Vector3.forward, path.GetTangent(path.NearestIndex(poses[i].pos))) > 0.95f;
                step = Mathf.Max(step, Mathf.Abs(poses[i].pos.y - laid[i].y));
                moved = Mathf.Max(moved, Vector3.Distance(poses[i].pos, laid[i]));
            }
            Check(room && on && facing && step < 1f && moved < 7f, def.id + ": the wider rows stand on the road, and the pedals are live", poses.Count + " cars, " + least.ToString("0.00") +
                  " m to the car ahead, moved " + moved.ToString("0.0") + " m, up or down " + step.ToString("0.00") + " m" + (room ? "" : ", TOO CLOSE") + (on ? "" : ", OFF THE ROAD") + (facing ? "" : ", CROOKED"));
        }

        static void TestLaunchWear()
        {
            Line("the grid, what a burnout costs:");
            float Tires(float burn, out float hp, out float paint)
            {
                var s = LifeRules.SeedNewGame("TESTER", 25, 3);
                LifeRules.SeedFallbackCar(s);
                var car = s.ActiveCar;
                car.tires = 80f; car.carHP = 80f; car.paint = 80f; car.fuel = 100f;
                RaceHandoff.ClearResult();
                RaceHandoff.ResultReady = true;
                RaceHandoff.CarId = car.id;
                RaceHandoff.MetersDriven = 3000f; RaceHandoff.FinishPos = 2; RaceHandoff.FieldSize = 4;
                RaceHandoff.BurnoutSeconds = burn;
                LifeRules.ApplyRaceResult(s);
                hp = car.carHP; paint = car.paint;
                return car.tires;
            }
            var dice = Random.state;
            Random.InitState(4); float none = Tires(0f, out float hp0, out float p0);
            Random.InitState(4); float burnt = Tires(5f, out float hp1, out float p1);
            Random.state = dice;
            Check(Mathf.Abs(none - burnt - 0.05f) < 0.002f, "five seconds of burnout are five of drifting to the tires", (none - burnt).ToString("0.000"));
            Check(hp0 == hp1 && p0 == p1, "and nothing to the car or its paint");
            RaceHandoff.BurnoutSeconds = 3f; RaceHandoff.ClearResult();
            Check(RaceHandoff.BurnoutSeconds == 0f, "the next result starts without them");
        }
    }
}
