using System;
using System.Collections.Generic;
using System.Text;
using UnityEngine;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// (weatherlayers-1223) THE SHOWERS' OWN RULES, over hours of race clock and a year of three climates: the same seed and
    /// second give the same rain however the cells were gathered, nothing starts or stops at once, a place is rained on for the
    /// share of the time it was promised and for minutes at a time, the water left is the rain that fell less the drying, and a
    /// year has them neither always nor never. Pure C#: tools\weather-check.ps1 -Type PSXRacing.EditorTools.ShowersCheck.
    /// </summary>
    public static class ShowersCheck
    {
        /// <summary>A stage's centre line, x and z, a point every 4 m (Resources/&lt;stage&gt;_stage.json).</summary>
        static Vector2[] Road(string stage)
        {
            string file = System.IO.Path.Combine("Assets", "PSXRacing", "Resources", stage + "_stage.json");
            if (!System.IO.File.Exists(file)) return null;
            string s = System.IO.File.ReadAllText(file); int i = s.IndexOf("\"xyz\":[", StringComparison.Ordinal); if (i < 0) return null; i += 7;
            var f = s.Substring(i, s.IndexOf(']', i) - i).Split(','); var p = new Vector2[f.Length / 3];
            for (int k = 0; k < p.Length; k++) p[k] = new Vector2(float.Parse(f[3 * k], System.Globalization.CultureInfo.InvariantCulture), float.Parse(f[3 * k + 2], System.Globalization.CultureInfo.InvariantCulture));
            return p;
        }
        static Vector2 On(Vector2[] p, float m) { m = Math.Max(0f, Math.Min((p.Length - 1.01f) * 4f, m)) / 4f; int i = (int)m; return p[i] + (p[i + 1] - p[i]) * (m - i); }

        public static bool Run(out string report)
        {
            var L = new StringBuilder(); int bad = 0;
            void Fail(string s) { bad++; if (bad < 25) L.AppendLine("  FAIL " + s); }
            bool keepOn = Showers.On, keepSep = WeatherLayers.Separate; var keepT = Showers.Taped;
            Showers.On = true; WeatherLayers.Separate = true; Showers.Taped = null;
            var toSun = new Vector3(0.45f, 0.70f, 0.55f).normalized;
            var cells = new Showers.Cell[4096]; var cells2 = new Showers.Cell[4096];

            foreach (var (name, kind, rate, sky, season) in new[]
            {
                ("light showers", ShowerKind.Passing, 0.30f, SkyKind.PartlyCloudy, Season.Fall), ("showers", ShowerKind.Passing, 0.65f, SkyKind.PartlyCloudy, Season.Summer),
                ("heavy showers", ShowerKind.Passing, 1.0f, SkyKind.PartlyCloudy, Season.Summer), ("thunderstorms", ShowerKind.Storm, 0.9f, SkyKind.Storm, Season.Summer),
                ("showers about", ShowerKind.Near, 0f, SkyKind.PartlyCloudy, Season.Summer),
            })
            {
                var w = Climate.At(ClimateRegion.Mountains, 1016f, 105, 15f);
                w.sky = sky; w.precipRate = rate; w.showers = kind; w.precip = kind == ShowerKind.Near ? PrecipKind.None : PrecipKind.Rain; w.road.tempC = 28f;
                double under = 0, all = 0, wetSum = 0, soaked = 0; var spells = new List<float>(); var gaps = new List<float>(); float jump = 0f, sunJump = 0f, wetJump = 0f; int most = 0, dry40 = 0, runs = 0;
                for (uint seed = 1; seed <= 24; seed++)
                {
                    var a = Showers.PlanFor(w, default(WeatherPicks), new Vector2(7f, 4f), toSun, seed * 7919u);
                    // a car goes 25 m/s for 40 minutes, east then back (a race is a loop), and is asked every second
                    float at0 = -1f, dryFrom = 0f, prev = -1f, prevWet = -1f; bool any = false;
                    for (float t = 0f; t < 2400f; t += 2f)
                    {
                        var p = new Vector2(3000f * Mathf.Sin(t * 25f / 3000f), 3000f * Mathf.Cos(t * 25f / 3000f));
                        int n = Showers.Gather(a, p, 200f, t - a.roadDry, t + 3f, cells); most = Math.Max(most, n);
                        if (n >= cells.Length) Fail(name + ": too many cells");
                        float r = Showers.RainAt(a, cells, n, p, t);
                        // gathered from elsewhere and earlier: the same rain
                        if (((int)t & 63) == 0)
                        {
                            int m = Showers.Gather(a, p + new Vector2(900f, -700f), 2100f, t - 700f, t + 40f, cells2);
                            float r2 = Showers.RainAt(a, cells2, m, p, t);
                            if (Math.Abs(r - r2) > 1e-4f) Fail(name + ": the rain depends on how it was looked up: " + r + " / " + r2);
                        }
                        float r3 = Showers.RainAt(a, cells, n, p, t + 0.25f); jump = Math.Max(jump, Math.Abs(r3 - r));
                        Showers.WetAt(a, cells, n, p, t, out float road, out float ground); Showers.WetAt(a, cells, n, p, t + 0.25f, out float road2, out _);
                        wetJump = Math.Max(wetJump, Math.Abs(road2 - road));
                        if (road < 0f || road > 1f || ground < 0f || ground > 1f || float.IsNaN(road + ground)) Fail(name + ": wetness out of 0..1");
                        all++; if (r > 0.02f) { under++; any = true; } wetSum += road; if (road > 0.7f) soaked++;
                        bool on = r > 0.02f;
                        if (on && at0 < 0f) { at0 = t; if (prev >= 0f && dryFrom > 0f) gaps.Add(t - dryFrom); }
                        if (!on && at0 >= 0f) { spells.Add(t - at0); at0 = -1f; dryFrom = t; }
                        prev = r; prevWet = road;
                    }
                    runs++; if (!any) dry40++;
                }
                var plan = Showers.PlanFor(w, default(WeatherPicks), new Vector2(7f, 4f), toSun, 1u);
                double share = under / all;
                if (share < plan.share * 0.55 || share > plan.share * 1.45) Fail(name + ": under rain " + share.ToString("0.00") + " of the time, not " + plan.share);
                if (jump > 0.06f) Fail(name + ": rain jumps by " + jump + " in a quarter second");
                if (wetJump > 0.04f) Fail(name + ": wetness jumps by " + wetJump + " in a quarter second");
                spells.Sort(); gaps.Sort();
                string P(List<float> v, float q) => v.Count == 0 ? "-" : (v[(int)(q * (v.Count - 1))] / 60f).ToString("0.0");
                L.AppendLine("  " + name.PadRight(14) + " share " + share.ToString("0.00") + " (asked " + plan.share.ToString("0.00") + "), a spell at the wheel " + P(spells, 0.1f) + " / " + P(spells, 0.5f) + " / " + P(spells, 0.9f) +
                             " min, between them " + P(gaps, 0.1f) + " / " + P(gaps, 0.5f) + " / " + P(gaps, 0.9f) + " min, 40 minutes without any " + dry40 + " of " + runs + ", road soaked " + (soaked / all).ToString("0.00") +
                             " of the time, dries in " + (plan.roadDry / 60f).ToString("0") + " min, ground " + (plan.groundDry / 60f).ToString("0") + " min; most cells " + most);
            }

            // the closed form of the water against the rain added up second by second
            {
                var w = Climate.At(ClimateRegion.Mountains, 1016f, 105, 15f); w.showers = ShowerKind.Passing; w.precip = PrecipKind.Rain; w.precipRate = 0.8f; w.sky = SkyKind.PartlyCloudy;
                double worst = 0;
                for (uint seed = 1; seed < 400; seed++)
                {
                    var a = Showers.PlanFor(w, default(WeatherPicks), new Vector2(9f, 0f), toSun, seed);
                    a.first = true; a.firstAt = Vector2.zero; a.firstT = 30f; a.WayStraight();
                    var one = new Showers.Cell[1]; Showers.Gather(a, Vector2.zero, 50f, 0f, 60f, one);
                    var p = new Vector2(0f, (seed % 7) * 60f); double dose = 0;
                    for (float t = 0f; t < 900f; t += 1f)
                    {
                        dose += Showers.RainAt(a, one, 1, p, t);
                        if (((int)t % 60) != 0 || Showers.RainAt(a, one, 1, p, t) <= 0f) continue;
                        Showers.WetAt(a, one, 1, p, t, out float road, out _);
                        worst = Math.Max(worst, Math.Abs(road - (1 - Math.Exp(-dose / 26.0))));
                    }
                }
                L.AppendLine("  the water's closed form against the rain added up: at most " + worst.ToString("0.00") + " apart");
                if (worst > 0.22) Fail("the closed form of the water is off by " + worst);
            }

            // the first shower of a chosen rain: there when it was promised, for minutes
            for (uint seed = 1; seed < 300; seed++)
            {
                var w = Climate.At(ClimateRegion.Piedmont, 222f, 105, 15f); w.showers = ShowerKind.Passing; w.precip = PrecipKind.Rain; w.precipRate = 0.3f + 0.7f * (seed % 5) / 4f; w.sky = SkyKind.PartlyCloudy;
                var a = Showers.PlanFor(w, default(WeatherPicks), new Vector2(2f + seed % 13, 3f), toSun, seed);
                a.first = true; a.firstAt = new Vector2(500f, -300f); a.firstT = 25f; a.WayStraight();
                float from = -1f, to = -1f;
                var one = new Showers.Cell[1]; Showers.Gather(a, a.firstAt, 50f, 0f, 60f, one);
                for (float t = 0f; t < 1500f; t += 1f) if (Showers.RainAt(a, one, 1, a.firstAt, t) > 0.05f) { if (from < 0f) from = t; to = t; }
                if (from < 20f || from > 60f) { Fail("the first shower comes at " + from + " s, not at 25 (seed " + seed + ")"); break; }
                if (to - from < 100f || to - from > 300f) { Fail("the first shower lasts " + (to - from) + " s (seed " + seed + ")"); break; }
                // ...and laid across the way of a car that drives on at 65 mph: it is in it for a minute at the least
                a.firstGo = new Vector2((float)Math.Cos(seed), (float)Math.Sin(seed)) * 29f; a.WayStraight(); from = to = -1f; float wet = 0f;
                Showers.Gather(a, a.firstAt, 50f, 0f, 60f, one);
                for (float t = 25f; t < 600f; t += 1f)
                {
                    var car = a.firstAt + a.firstGo * (t - 25f);
                    if (Showers.RainAt(a, one, 1, car, t) > 0.05f) { if (from < 0f) from = t; to = t; wet++; }
                }
                if (from > 60f || wet < 45f || wet > 420f) { Fail("the first shower rains on a car that drives from " + from + " s for " + wet + " s (seed " + seed + ")"); break; }
                // ...and nothing else rains on it for five minutes: out of the first shower it drives into the sun. On a straight
                // road and on one that winds, by a driver a sixth faster or slower than the clock
                for (int road = 0; road < 4; road++)
                {
                    if (road > 0)
                    {
                        Vector2 g = a.firstGo, side = new Vector2(-g.y, g.x);
                        a.way1 = a.firstAt + (g * 0.8f + side * 0.3f) * Showers.WayS;
                        a.way2 = a.way1 + (g * -0.1f + side * 0.7f) * Showers.WayS;
                        a.way3 = a.way2 + (g * -0.6f - side * 0.2f) * Showers.WayS;
                    }
                    float pace = road == 2 ? 1.16f : road == 3 ? 0.84f : 1f;
                    Vector2 Car(float t)
                    {
                        float q = (t - 25f) * (t > 25f ? pace : 1f) / Showers.WayS; int leg = Math.Max(0, Math.Min(2, (int)Math.Floor(q)));
                        return a.Way(leg) + (a.Way(leg + 1) - a.Way(leg)) * (q - leg);
                    }
                    Showers.Gather(a, a.firstAt, 50f, 0f, 60f, one);
                    int n = Showers.Gather(a, a.firstAt, 16000f, 0f, 340f, cells); float other = 0f, sum = 0f;
                    for (float t = 0f; t < 330f; t += 2f)
                    {
                        var car = Car(t); float r = Showers.RainAt(a, cells, n, car, t);
                        sum += r; if (r > Showers.RainAt(a, one, 1, car, t) + 1e-3f) other += 2f;
                    }
                    if (sum <= 0f || other > 0f) { Fail("another shower rains on the car round the first one, for " + other + " s (seed " + seed + ", road " + road + ")"); break; }
                }
                w.road.water = 0.45f;
                var damp = Showers.PlanFor(w, new WeatherPicks(-1, 1, 2, (int)SurfaceKind.Damp, -1), new Vector2(5f, 3f), toSun, seed);
                float top = 0.45f + 0.55f * damp.wetsRoad;
                if (top <= 0.45f || top >= WeatherLayers.WetFrom) { Fail("a road chosen DAMP gets to " + top + " under a shower"); break; }
                var b = Showers.Plan.Of(a.ToFloats());
                if (b.seed != a.seed || !b.Same(a) || b.firstT != a.firstT || b.roadDry != a.roadDry || b.wetsGround != a.wetsGround || b.wetsRoad != a.wetsRoad || b.firstGo != a.firstGo || b.way1 != a.way1 || b.way2 != a.way2 || b.way3 != a.way3) { Fail("a tape's showers do not come back"); break; }
            }

            // the light goes with the rain: how long it rains on the car in the sun, and how long it stays dark after the rain, at
            // 65 mph through the first shower of a chosen rain, under a high sun, a two o'clock one in October and a low one
            foreach (var (sunAt, when) in new[] { (new Vector3(0.3f, 0.93f, 0.2f), "a high sun"), (new Vector3(-0.55f, 0.62f, -0.56f), "October, 2 PM"), (new Vector3(0.96f, 0.2f, 0.2f), "a low sun") })
            {
                float sunny = 0f, dark = 0f, worstSunny = 0f, worstDark = 0f, shine = 0f, leastShine = 1e9f, rainS = 0f, before = 0f; int rides = 0, noShine = 0, wetBefore = 0;
                for (uint seed = 1; seed < 300; seed++)
                {
                    var w = Climate.At(ClimateRegion.Mountains, 1016f, 45, 14f); w.showers = ShowerKind.Passing; w.precip = PrecipKind.Rain; w.precipRate = 0.8f; w.sky = SkyKind.PartlyCloudy;
                    var a = Showers.PlanFor(w, default(WeatherPicks), new Vector2(2f + seed % 13, 3f), sunAt, seed);
                    a.first = true; a.firstAt = new Vector2(500f, -300f); a.firstT = 25f; a.firstGo = new Vector2((float)Math.Cos(seed), (float)Math.Sin(seed)) * 29f; a.WayStraight();
                    var one = new Showers.Cell[1]; Showers.Gather(a, a.firstAt, 50f, 0f, 60f, one); var cl = new Vector4[1];
                    float inSun = 0f, last = -1f, back = -1f, gleam = 0f, ahead = 0f;
                    for (float t = 0f; t < 600f; t += 1f)
                    {
                        var car = a.firstAt + a.firstGo * (t - 25f); var m = one[0].at + a.v * (t - one[0].t0);
                        cl[0] = new Vector4(m.x, m.y, 1f / Showers.CloudRadius(one[0].r), Showers.CloudEnv(one[0], t));
                        float rain = Showers.RainAt(a, one, 1, car, t), sun = Showers.SunAt(a, cl, 1, car);
                        if (rain > 0.05f) { last = t; rainS++; if (sun > 0.9f) inSun++; }
                        else if (last >= 0f && sun > 0.85f) { Showers.WetAt(a, one, 1, car, t, out float road, out _); if (road > WeatherLayers.WetFrom) gleam++; }
                        else if (last < 0f) { Showers.WetAt(a, one, 1, car, t, out float road, out _); if (road > WeatherLayers.WetFrom) ahead++; }
                        if (sun < 0.9f) back = t;
                    }
                    if (last < 0f) continue;
                    rides++; sunny += inSun; float after = Math.Max(0f, back - last); dark += after; worstSunny = Math.Max(worstSunny, inSun); worstDark = Math.Max(worstDark, after); shine += gleam; leastShine = Math.Min(leastShine, gleam); if (gleam < 10f) noShine++; before += ahead; if (ahead > 10f) wetBefore++;
                }
                L.AppendLine($"  {when}: rain in the sun {sunny / rides:0} s of a ride (at most {worstSunny:0}), dark after the rain {dark / rides:0} s (at most {worstDark:0}); it rains on the car {rainS / rides:0} s; then the sun on a wet road {shine / rides:0} s (at least {leastShine:0}, under ten seconds on {noShine} of {rides}); a wet road before the first drop {before / rides:0} s, over ten seconds on {wetBefore}");
                if (shine / rides < 25f || noShine > rides / 20) Fail($"out of the shower into the sun the road is not wet any more under {when}: {shine / rides:0} s of it, under ten seconds on {noShine} of {rides} rides");
                if (wetBefore > rides / 50) Fail($"the first shower has wet the car's road before it comes under {when}: over ten seconds of it on {wetBefore} of {rides} rides");
                if (worstSunny > 25f || worstDark > 40f) Fail($"the light does not go with the rain under {when}: {worstSunny} s in the sun, {worstDark} s dark after it");
            }

            // the same story on the stages' own roads, wherever a race has got to: dry, the rain, a soaked road, the sun on it
            {
                int rides = 0, wetFirst = 0, little = 0, noShine = 0, inSun = 0, roads = 0; float rainS = 0f, shineS = 0f; var one = new Showers.Cell[1]; var cl = new Vector4[1];
                int oldWet = 0, oldDamp = 0, allShine = 0, early = 0; float oldS = 0f, allShineS = 0f, startWater = 0f;
                foreach (var stage in new[] { "brock", "lure", "swiss", "gap", "brp", "mtm", "beech", "swa" })
                {
                    var p = Road(stage); if (p == null) continue; roads++;
                    for (int k = 0; k < 240; k++)
                    {
                        var w = Climate.At(ClimateRegion.Mountains, 1016f, 45, 14f); w.showers = ShowerKind.Passing; w.precip = PrecipKind.Rain; w.precipRate = 0.35f + 0.65f * (k % 4) / 3f; w.sky = SkyKind.PartlyCloudy;
                        float ang = k * 0.7f, pace = 29f * (0.84f + 0.32f * (k % 3) / 2f), from = Math.Max(0f, p.Length * 4f - 420f * 29f) * (k % 8) / 7f;
                        var a = Showers.PlanFor(w, default(WeatherPicks), new Vector2((float)Math.Cos(ang), (float)Math.Sin(ang)) * (4f + k % 9), new Vector3(-0.55f, 0.62f, -0.56f), (uint)(k + 1) * 31u);
                        a.first = true; a.firstT = 25f; a.Along(s => On(p, from + 29f * s), 25f);
                        Showers.Gather(a, a.firstAt, 50f, 0f, 60f, one);
                        // (and with every other shower about, those that were here before the start with them: what the driver meets)
                        int na = Showers.Gather(a, On(p, from + 210f * pace), 7000f, -a.roadDry, 420f, cells);
                        float rained = 0f, wetB = 0f, gleam = 0f, lit = 0f, rainedA = 0f, wetA = 0f, dampA = 0f, gleamA = 0f;
                        for (float t = 0f; t < 420f && from + pace * t < p.Length * 4f - 8f; t += 1f)
                        {
                            var car = On(p, from + pace * t); var m = one[0].at + a.v * (t - one[0].t0);
                            cl[0] = new Vector4(m.x, m.y, 1f / Showers.CloudRadius(one[0].r), Showers.CloudEnv(one[0], t));
                            float rain = Showers.RainAt(a, one, 1, car, t), sun = Showers.SunAt(a, cl, 1, car);
                            Showers.WetAt(a, one, 1, car, t, out float road, out _); bool wet = road > WeatherLayers.WetFrom;
                            if (rain > 0.05f) { rained++; if (sun > 0.9f) lit++; } else if (rained == 0f) { if (wet) wetB++; } else if (wet && sun > 0.85f) gleam++;
                            float rainA = Showers.RainAt(a, cells, na, car, t); Showers.WetAt(a, cells, na, car, t, out float roadA, out _);
                            if (t == 0f) startWater += roadA;
                            if (rainA > 0.05f) { rainedA++; if (t < 10f) early++; }
                            else if (rainedA == 0f) { if (roadA > WeatherLayers.WetFrom) wetA++; if (roadA > 0.3f) dampA++; }
                            else if (roadA > WeatherLayers.WetFrom && sun > 0.85f) gleamA++;
                        }
                        oldS += dampA; allShineS += gleamA; if (wetA > 10f) oldWet++; if (dampA > 15f) oldDamp++; if (gleamA < 10f) allShine++;
                        rides++; rainS += rained; shineS += gleam; if (wetB > 10f) wetFirst++; if (rained < 40f) little++; if (gleam < 10f) noShine++; if (lit > 25f) inSun++;
                    }
                }
                if (roads == 0) L.AppendLine("  the stages' own roads: no road read (not run from the project's folder)");
                else
                {
                    L.AppendLine($"  {rides} rides on the roads of {roads} stages: rain on the car {rainS / rides:0} s, the sun on a wet road after it {shineS / rides:0} s; a wet road before the first drop on {wetFirst}, under 40 s of rain on {little}, under ten of the sun on the wet road on {noShine}, over 25 s of rain in the sun on {inSun}");
                    L.AppendLine($"  ...with every other shower about: the road's water at the start {startWater / rides:0.00}; before the first drop a wet road for over ten seconds on {oldWet}, a damp one for over fifteen on {oldDamp} ({oldS / rides:0} s of it); rain in the first ten seconds {early / (float)rides:0.0} s; the sun on a wet road {allShineS / rides:0} s, under ten on {allShine}");
                    // (the first shower alone was right while four rides in ten began on the water of the ones before it: 799 and 1,244 of 1,920)
                    if (oldWet > rides / 50 || oldDamp > rides / 20 || allShine > rides / 10) Fail("with the other showers about, the first one does not come over a dry road");
                    if (wetFirst > rides / 20 || little > rides / 20 || noShine > rides / 10 || inSun > rides / 20) Fail("the first shower's story does not hold on the stages' own roads");
                }
            }

            // both his examples, through the layers
            {
                var fall = new WeatherPicks((int)Season.Fall, (int)SkyKind.PartlyCloudy, (int)AmbientKind.LightRain, (int)SurfaceKind.Damp, (int)GroundCover.Wet);
                var w = WeatherLayers.Apply(Climate.At(ClimateRegion.Piedmont, 222f, 45, 14f), fall, Season.Fall, true); Showers.Settle(ref w, fall, Season.Fall, true, true);
                if (w.showers != ShowerKind.Passing || WeatherLayers.RoadOf(w.road) != SurfaceKind.Damp || WeatherLayers.GroundOf(w) != GroundCover.Wet) Fail("his fall: " + w.showers + ", " + WeatherLayers.RoadOf(w.road) + ", " + WeatherLayers.GroundOf(w));
                var snow = new WeatherPicks((int)Season.Winter, (int)SkyKind.Clear, (int)AmbientKind.Clear, (int)SurfaceKind.Dry, (int)GroundCover.Snow);
                w = WeatherLayers.Apply(Climate.At(ClimateRegion.Piedmont, 222f, 45, 14f), snow, Season.Winter, true); Showers.Settle(ref w, snow, Season.Winter, true, true);
                if (w.showers != ShowerKind.None || WeatherLayers.RoadOf(w.road) != SurfaceKind.Dry || WeatherLayers.GroundOf(w) != GroundCover.Snow) Fail("his winter: " + w.showers + ", " + WeatherLayers.RoadOf(w.road) + ", " + WeatherLayers.GroundOf(w));
            }

            // a year in three climates
            foreach (var (r, e, name) in new[] { (ClimateRegion.Piedmont, 222f, "Charlotte"), (ClimateRegion.Mountains, 1016f, "the mountains"), (ClimateRegion.Coast, 5f, "the coast") })
            {
                var show = new int[12]; var steady = new int[12]; double was = 0, now = 0; int hours = 0;
                for (int d = 1; d <= 1095; d++) for (float h = 0.5f; h < 24f; h += 1f)
                {
                    var w = Climate.At(r, e, d, h); var auto = default(WeatherPicks); hours++;
                    var k = Showers.KindOf(w, auto, WeatherLayers.SeasonOfDay(d)); int mo = (int)(((d - 1) % 365) / 30.42f);
                    if (w.precip == PrecipKind.Rain) was += w.precipRate;
                    if (k == ShowerKind.None) { if (w.precip == PrecipKind.Rain) { steady[mo]++; now += w.precipRate; } continue; }
                    show[mo]++; w.showers = k;
                    var a = Showers.PlanFor(w, auto, new Vector2(7f, 4f), toSun, 1u); now += a.share * 0.5f * (a.peakLo + a.peakHi) * 0.67f;
                }
                int sum = 0, st = 0; for (int m = 0; m < 12; m++) { sum += show[m]; st += steady[m]; }
                L.AppendLine("  " + name + ", hours a month with showers (steady rain), from day 1: " + string.Join(", ", Array.ConvertAll(Seq(12), m => (show[m] / 3f).ToString("0") + " (" + (steady[m] / 3f).ToString("0") + ")")) +
                             "; the year's rain is " + (now / was).ToString("0.00") + " of what it was");
                if (sum == 0 || sum > hours / 4) Fail(name + ": showers in " + sum + " of " + hours + " hours");
                if (st == 0) Fail(name + ": no steady rain left");
            }

            Showers.On = keepOn; WeatherLayers.Separate = keepSep; Showers.Taped = keepT;
            report = "SHOWERS: " + (bad == 0 ? "ALL OK" : bad + " FAILED") + "\n" + L;
            return bad == 0;
        }
        static int[] Seq(int n) { var a = new int[n]; for (int i = 0; i < n; i++) a[i] = i; return a; }
    }
}
