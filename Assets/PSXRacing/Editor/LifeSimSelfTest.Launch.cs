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

        internal static void RunLaunchTests()
        {
            Guard(nameof(TestLaunchEngine), TestLaunchEngine);
            Guard(nameof(TestLaunchStarts), TestLaunchStarts);
            Guard(nameof(TestLaunchHeat), TestLaunchHeat);
            Guard(nameof(TestLaunchWear), TestLaunchWear);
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
            Check(LaunchGrid.Reaction(1f) < LaunchGrid.Reaction(0f) && LaunchGrid.RevError(1f) < LaunchGrid.RevError(0f) && LaunchGrid.Reaction(1f) >= 0.05f,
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
