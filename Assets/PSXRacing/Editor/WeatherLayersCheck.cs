using System.Collections.Generic;
using System.Text;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// (weatherlayers-1223) EVERY CHOICE OF THE FIVE LAYERS, over hours of all three climates: what is put into a layer comes
    /// back out of it, no layer moves another that was chosen, the grip is the road's own on the road and the ground's own
    /// off it, and nothing the player reads contradicts itself. Pure C#: tools\weather-check.ps1 runs it on the typecheck's
    /// DLLs without Unity, LifeSimSelfTest.Weather runs it in the editor.
    /// </summary>
    public static class WeatherLayersCheck
    {
        public static bool Run(out string report)
        {
            var L = new StringBuilder(); int bad = 0; var said = new Dictionary<string, int>();
            void Fail(string what, string where)
            {
                bad++;
                said.TryGetValue(what, out int n); said[what] = n + 1;
                if (n < 3) L.AppendLine("  FAIL " + what + ": " + where);
            }
            bool keepSep = WeatherLayers.Separate, keepEven = WetLook.DampEven;
            WeatherLayers.Separate = true; WetLook.DampEven = true;

            // hours to lay the choices over: day 0 (Arcade's), and dry, wet, snowing, thawing ones of all three climates
            var hours = new List<WeatherNow>();
            foreach (var (r, e) in new[] { (ClimateRegion.Piedmont, 222f), (ClimateRegion.Mountains, 1016f), (ClimateRegion.Coast, 5f) })
            {
                hours.Add(Climate.At(r, e, 0, 14f));
                foreach (int d in new[] { 15, 27, 45, 105, 196, 288, 390 })
                    foreach (float h in new[] { 7f, 14f, 23f }) hours.Add(Climate.At(r, e, d, h));
            }
            // ...and the first snowy, rainy and foggy hour the mountains have
            bool snow = false, rain = false, fog = false, patchy = false;
            for (int d = 1; d < 800 && !(snow && rain && fog && patchy); d++)
                for (float h = 0f; h < 24f; h += 1f)
                {
                    var w = Climate.At(ClimateRegion.Mountains, 1016f, d, h);
                    if (!snow && w.precip == PrecipKind.Snow) { snow = true; hours.Add(w); }
                    if (!rain && w.precip == PrecipKind.Rain) { rain = true; hours.Add(w); }
                    if (!fog && w.fog) { fog = true; hours.Add(w); }
                    if (!patchy && WeatherLayers.GroundOf(w) == GroundCover.PatchySnow) { patchy = true; hours.Add(w); }
                }

            int combos = 0;
            float roadLo = 9f, roadHi = 0f, offLo = 9f, offHi = 0f;
            var gripOfRoad = new float[WeatherPicks.Count[WeatherPicks.Road]];
            var gripOfGround = new float[WeatherPicks.Count[WeatherPicks.Ground]];
            for (int hi = 0; hi < hours.Count; hi++)
            for (int s = -1; s < 4; s++) for (int k = -1; k < 4; k++) for (int a = -1; a < 7; a++) for (int r = -1; r < 7; r++) for (int g = -1; g < 4; g++)
            {
                var p = new WeatherPicks(s, k, a, r, g);
                var season = s >= 0 ? (Season)s : WeatherLayers.SeasonOfDay(hours[hi].day);
                var w = WeatherLayers.Apply(hours[hi], p, season, (hi & 1) == 0);
                combos++;
                string at() => "hour " + hi + " picks " + s + "," + k + "," + a + "," + r + "," + g + " -> " + w.sky + ", " + WeatherLayers.AmbientOf(w) +
                               ", road " + WeatherLayers.RoadOf(w.road) + ", ground " + WeatherLayers.GroundOf(w) + ", air " + w.airC.ToString("0.0");
                // 1. what is put into a layer comes back out of it (and so no layer moves another that was chosen)
                if (k >= 0 && (int)w.sky != k) Fail("SKY as chosen", at());
                if (a >= 0 && (int)WeatherLayers.AmbientOf(w) != a) Fail("AMBIENT as chosen", at());
                if (r >= 0 && (int)WeatherLayers.RoadOf(w.road) != r) Fail("ROAD as chosen", at());
                if (r >= 0 && (int)WeatherLayers.RoadOf(w.bridge) != r) Fail("BRIDGES as the road chosen", at());
                if (g >= 0 && (int)WeatherLayers.GroundOf(w) != g) Fail("GROUND as chosen", at());
                if (WeatherPicks.Unpack(p.Pack()).Pack() != p.Pack() || WeatherPicks.Unpack(p.Pack())[WeatherPicks.Road] != r) Fail("pack and unpack", at());
                if (!p.AnyWeather && (w.sky != hours[hi].sky || w.precip != hours[hi].precip || w.road.water != hours[hi].road.water || w.airC != hours[hi].airC))
                    Fail("all on AUTO is the climate's hour, untouched", at());

                // 2. the grip: the ROAD's on the road, the GROUND's off it, whatever else is chosen
                var road = RoadSurface.OfDeck(w.road, 0.5f); var off = RoadSurface.OffRoad(w);
                roadLo = System.Math.Min(roadLo, road.grip); roadHi = System.Math.Max(roadHi, road.grip);
                offLo = System.Math.Min(offLo, off.grip); offHi = System.Math.Max(offHi, off.grip);
                if (r >= 0)
                {
                    if (gripOfRoad[r] == 0f) gripOfRoad[r] = road.grip;
                    if (System.Math.Abs(gripOfRoad[r] - road.grip) > 1e-4f) Fail("road grip from the ROAD alone", at() + " grip " + road.grip + " not " + gripOfRoad[r]);
                }
                if (g >= 0)
                {
                    if (gripOfGround[g] == 0f) gripOfGround[g] = off.grip;
                    if (System.Math.Abs(gripOfGround[g] - off.grip) > 0.075f) Fail("off-road grip from the GROUND alone", at() + " grip " + off.grip + " not " + gripOfGround[g]);
                }

                // 3. the words and the temperatures agree
                var amb = WeatherLayers.AmbientOf(w); var rk = WeatherLayers.RoadOf(w.road); var gc = WeatherLayers.GroundOf(w);
                if (!p.AnyWeather) continue;
                if (WeatherLayers.IsSnow(amb) && w.airC > 1.01f) Fail("snow falls in cold air", at());
                bool frozen = rk >= SurfaceKind.Slush || gc >= GroundCover.PatchySnow;
                if (WeatherLayers.IsRain(amb) && !frozen && w.airC < 0.49f) Fail("rain falls in air above freezing", at());
                if (gc == GroundCover.Snow && w.airC > 5.01f) Fail("a snow cover holds the day down", at());
                if ((rk == SurfaceKind.Ice || rk == SurfaceKind.Frost) && w.road.tempC > -1.9f) Fail("ice on a frozen road", at());
                if (rk == SurfaceKind.Snow && w.road.tempC > 0f) Fail("snow on a freezing road", at());
                if (w.bridge.tempC > w.road.tempC && r >= 0) Fail("a bridge no warmer than the road", at());
                if (r >= 0 && (rk == SurfaceKind.Damp || rk == SurfaceKind.Wet) && w.road.tempC < 0f) Fail("a wet road above freezing", at());
                if (w.loC > w.hiC + 0.01f) Fail("the low under the high", at());

                // 4. an AUTO sky follows what was chosen to fall
                if (k < 0 && a >= 0 && (amb == AmbientKind.Rain || amb == AmbientKind.HeavyRain || amb == AmbientKind.Snow) && w.sky < SkyKind.Overcast) Fail("steady rain and snow under a closed AUTO sky", at());
                if (k < 0 && a >= 0 && (amb == AmbientKind.LightRain || amb == AmbientKind.LightSnow) && w.sky < SkyKind.PartlyCloudy) Fail("a light rain out of some cloud", at());
                if (r < 0 && a >= 0 && WeatherLayers.IsRain(amb) && w.road.water < 0.44f && w.road.snow < 0.5f && w.road.slush < 0.5f) Fail("an AUTO road is wet under a chosen rain", at());
            }

            // 5. drier is grippier, in the order the row lists them
            for (int r = 1; r < 5; r++) if (!(gripOfRoad[r] < gripOfRoad[r - 1])) Fail("each road slipperier than the last", r + ": " + gripOfRoad[r]);
            if (!(gripOfRoad[(int)SurfaceKind.Ice] < gripOfRoad[(int)SurfaceKind.Snow])) Fail("ice the slipperiest", "");
            for (int g = 1; g < 4; g++) if (!(gripOfGround[g] < gripOfGround[g - 1])) Fail("each ground slipperier than the last", g + ": " + gripOfGround[g]);
            if (gripOfRoad[0] != 1f || gripOfGround[0] != 1f) Fail("dry is exactly 1", gripOfRoad[0] + " " + gripOfGround[0]);

            // 6. an old one-word weather is the day it was (numbers of Seasons.BenchWeather, on Arcade's own day 0)
            foreach (var (word, sky, precip, rate, water, wet, depth, fogOn) in new[]
            {
                (0, SkyKind.Clear, PrecipKind.None, 0f, 0f, 0f, 0f, false), (1, SkyKind.Overcast, PrecipKind.None, 0f, 0.25f, 0.5f, 0f, true),
                (2, SkyKind.Overcast, PrecipKind.Rain, 1f, 1f, 1f, 0f, false), (3, SkyKind.Overcast, PrecipKind.Snow, 0.8f, 0.6f, 0f, 8f, false),
            })
            {
                var w = WeatherLayers.Apply(hours[0], WeatherLayers.FromWord(word), word == 3 ? Season.Winter : Season.Fall, false);
                if (w.sky != sky || w.precip != precip || System.Math.Abs(w.precipRate - rate) > 1e-4f || System.Math.Abs(w.road.water - water) > 1e-4f ||
                    System.Math.Abs(w.groundWet - wet) > 1e-4f || System.Math.Abs(w.snowDepthCm - depth) > 1e-4f || w.fog != fogOn)
                    Fail("an old word looks as it did", (Weather)word + " -> " + w.sky + " " + w.precip + " " + w.precipRate + " water " + w.road.water + " ground " + w.groundWet + " snow " + w.snowDepthCm);
            }
            // 7. a drive's own state kept on a tape comes back as it was driven, whatever day it is played on
            foreach (var from in hours) foreach (var to in hours)
            {
                var want = WeatherLayers.PicksOf(from, Season.Winter);
                var got = WeatherLayers.PicksOf(WeatherLayers.Apply(to, want, Season.Winter, true), Season.Winter);
                if (got.Pack() != want.Pack()) Fail("a tape's five layers", want.Pack() + " -> " + got.Pack());
            }

            // 8. both halves of a road's water: the damp share is what PSXWet.cginc draws (spot values worked out by hand)
            float d0 = RoadSurface.DampShare(0.45f, 0.5f, 0f);
            if (System.Math.Abs(d0 - 0.6708f) > 1e-3f || RoadSurface.DampShare(1f, 0f, 1f) != 1f || RoadSurface.DampShare(0f, 1f, 0f) != 0f) Fail("the damp share", d0.ToString());

            // 9. the CONDITIONS page: every row steps through all its choices, there and back, and leaves the other four alone;
            // a front end's own day walks the year round; the season chosen is the season of the day AUTO reads
            for (int axis = 0; axis < WeatherPicks.Axes; axis++)
                foreach (int by in new[] { 1, -1 })
                {
                    var start = new WeatherPicks(1, 2, 3, 1, 2); var q = start; var seen = new HashSet<int>();
                    for (int i = 0; i <= WeatherPicks.Count[axis]; i++)
                    {
                        q = PSXRacing.LifeSim.ConditionsPage.Stepped(q, axis, by); seen.Add(q[axis]);
                        for (int o = 0; o < WeatherPicks.Axes; o++) if (o != axis && q[o] != start[o]) Fail("a row steps alone", axis + " moved " + o);
                    }
                    if (q.Pack() != start.Pack() || seen.Count != WeatherPicks.Count[axis] + 1 || !seen.Contains(-1)) Fail("a row steps through all and AUTO", "axis " + axis + " by " + by);
                }
            int day0 = WeatherLayers.DayIn(Season.Fall), day = day0;
            for (int i = 0; i < 365; i++)
            {
                for (int s = 0; s < 4; s++)
                    if (WeatherLayers.SeasonOfDay(WeatherLayers.ClimateDay(0, day, s)) != (Season)s) Fail("AUTO reads a day of the chosen season", "day " + day + " season " + s);
                day = WeatherLayers.StepDay(day, 1);
            }
            if (day != day0 || WeatherLayers.StepDay(WeatherLayers.StepDay(day0, -1), 1) != day0) Fail("the own day goes round the year", day + " not " + day0);
            // 10. the first start after the update: a saved CLEAR is clear, dry and fall in every climate, whatever day AUTO reads
            foreach (var (r, e) in new[] { (ClimateRegion.Piedmont, 222f), (ClimateRegion.Mountains, 1016f), (ClimateRegion.Coast, 5f) })
                foreach (float hour in new[] { 5.7f, 12.5f, 23.25f })
                {
                    var w = WeatherLayers.Apply(Climate.At(r, e, WeatherLayers.ClimateDay(0, day0, -1), hour), WeatherLayers.FromWord((int)Weather.Clear), Season.Fall, true);
                    if (w.sky != SkyKind.Clear || WeatherLayers.AmbientOf(w) != AmbientKind.Clear || WeatherLayers.RoadOf(w.road) != SurfaceKind.Dry ||
                        WeatherLayers.GroundOf(w) != GroundCover.Dry || WeatherLayers.SeasonOfDay(day0) != Season.Fall) Fail("a saved CLEAR stays as he left it", r + " " + hour);
                }

            WeatherLayers.Separate = keepSep; WetLook.DampEven = keepEven;
            L.Insert(0, "WEATHER LAYERS: " + combos + " states (" + hours.Count + " hours x 8000 choices), " + (bad == 0 ? "ALL OK" : bad + " FAILED") + "\n");
            L.AppendLine("  road grip " + string.Join(" ", System.Array.ConvertAll(gripOfRoad, x => x.ToString("0.00"))) + " (dry damp wet slush snow frost ice), " +
                         roadLo.ToString("0.00") + " to " + roadHi.ToString("0.00") + " over all; ground " +
                         string.Join(" ", System.Array.ConvertAll(gripOfGround, x => x.ToString("0.00"))) + " (dry wet patchy snow), " + offLo.ToString("0.00") + " to " + offHi.ToString("0.00"));
            foreach (var kv in said) if (kv.Value > 3) L.AppendLine("  (" + kv.Key + ": " + kv.Value + " in all)");
            report = L.ToString();
            return bad == 0;
        }
    }
}
