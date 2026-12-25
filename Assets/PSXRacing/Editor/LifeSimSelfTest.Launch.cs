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
            foreach (var t in TrackCatalog.All)
            {
                if (!t.IsCityRace || t.IsDeckRun) continue;
                var route = map.RouteById(t.cityRoute);
                if (route == null) continue;
                races++;
                LaunchGrid.ForTools = false; var old = RoadSide.PlanGrid(map, route, t.TurnedRound, RaceField.MaxCars);
                LaunchGrid.ForTools = true; var now = RoadSide.PlanGrid(map, route, t.TurnedRound, RaceField.MaxCars);
                LaunchGrid.ForTools = null;
                string Say(RoadSide.GridPlan p) => p.blocked == int.MaxValue ? "as laid" : p.row.ToString("0.0") + " m rows, " + p.ahead.ToString("0") + " m on, " + p.blocked + " blocked";
                if (now.row == LaunchRows.RowM) wide++;
                if (now.blocked > old.blocked) worse++;
                Line($"  {t.id,-22} {Say(old),-34} -> {Say(now)}");
            }
            (PSXRacing.City.LineModel.PatchLinesOn, PSXRacing.City.LineModel.YellowCurveOn) = lines;
            Check(races > 0 && worse == 0, "no city grid stands worse for the wider rows", wide + " of " + races + " get them");
            System.IO.File.WriteAllText(System.IO.Path.Combine(Application.dataPath, "../PSXRacing_selftest_launch_city.txt"), log.ToString());
            Debug.Log(log.ToString());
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
                    said &= lines.Length == 3 && lines[1].Contains("BURNOUT") == (layout != 2) && lines[2].EndsWith(": READY");
                    foreach (var l in lines) most = Mathf.Max(most, l.Length);
                }
            Check(said && most <= 44, "everybody is told his own pedals and his own READY, on lines that fit", most + " letters at most");
        }

        static void TestLaunchRows()
        {
            Line("the grid, the room between the rows:");
            int last = RaceField.Row(RaceField.MaxCars - 1);
            float back = LaunchRows.FrontM + last * LaunchRows.RowM, old = back + LaunchRows.Shift(last);
            Check(Mathf.Abs(old - 28.5f) < 0.01f && Mathf.Abs(LaunchRows.Shift(0) - 5f) < 0.01f, "the shifts start from the grid as laid", old.ToString("0.0") + " m");
            Check(LaunchRows.RowM - 4.55f > 3.9f && LaunchRows.FrontM > 2.9f, "four meters of air, and every nose behind the line");
            Check(back + 3f < 33.3f, "eight cars still fit the shortest road behind a start line", (back + 3f).ToString("0.0") + " of 33.3 m");
        }

        static void TestLaunchVenues()
        {
            Line("the grid, where the pedals are live:");
            int roofs = 0, roofsLive = 0, others = 0, othersDead = 0, off = 0;
            RaceHandoff.ClearAll();
            try
            {
                foreach (var t in TrackCatalog.All)
                {
                    LaunchGrid.ForTools = true;
                    bool live = LaunchGrid.LiveStart(t, false);
                    if (t.IsDeckRun && t.deckLeg == PSXRacing.City.DeckRun.Down) { roofs++; if (live) roofsLive++; }
                    else { others++; if (!live) othersDead++; }
                    LaunchGrid.ForTools = false;
                    if (LaunchGrid.LiveStart(t, false)) off++;
                }
                LaunchGrid.ForTools = true;
                Check(roofs > 0 && roofsLive == 0, "a deck's roof keeps the old start: pedals dead until GO, no words, no mark", roofs + " roof starts");
                Check(others > 0 && othersDead == 0, "every other standing start has them live", others + " venues");
                Check(!LaunchGrid.LiveStart(TrackCatalog.At(TrackCatalog.CheckVenue), true), "a rolling start does not");
                Check(off == 0, "and with the row OFF nowhere");
            }
            finally { LaunchGrid.ForTools = null; }
        }

        /// <summary>TestGridStaging, one built scene: the wider rows stand on its road, behind its line, and the road is there.</summary>
        static void TestLaunchRowsIn(TrackPath path, RaceHandoffApplier applier, string id)
        {
            if (path.drag) return;
            var laid = new System.Collections.Generic.List<Vector3>();
            foreach (var ai in applier.aiCars) if (ai != null) laid.Add(ai.transform.position);
            laid.Add(applier.playerCar.transform.position);
            var poses = LaunchRows.Poses(path, laid, out string why);
            if (poses == null) { Check(false, id + ": the wider rows of a live grid find room", why); return; }
            bool on = true, facing = true; float air = 99f, step = 0f;
            for (int i = 0; i < poses.Count; i++)
            {
                on &= OnRoad(path, poses[i].pos);
                facing &= Vector3.Dot(poses[i].rot * Vector3.forward, path.GetTangent(path.NearestIndex(poses[i].pos))) > 0.95f;
                if (i > 1) air = Mathf.Min(air, Vector3.Distance(poses[i].pos, poses[i - 2].pos));
                step = Mathf.Max(step, Mathf.Abs(poses[i].pos.y - laid[i].y));
            }
            Check(on && facing && air > 8f && step < 1f, id + ": the wider rows stand on the road", "rows " + air.ToString("0.0") + " m, up or down " + step.ToString("0.00") + " m");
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
