using System.IO;
using UnityEditor;
using UnityEngine;
using PSXRacing.LifeSim;

namespace PSXRacing.EditorTools
{
    /// <summary>
    /// (weatherlayers-1223) Every page that chooses or tells the weather's five layers, at the five sizes the rules name:
    /// the CONDITIONS page from Arcade and from the city, the doors to it, the debug bench's in a drive and the pause menu.
    /// The clipped-text, must-fit, reach and overflow lines print as in the other captures.
    /// -executeMethod PSXRacing.EditorTools.LifeHomePreview.CaptureConditions; PSX_WLSHOTS_OUT = where Screenshots\conditions goes.
    /// </summary>
    public static partial class LifeHomePreview
    {
        static readonly (string name, int w, int h)[] ConditionSizes =
        {
            ("4k_3840x2160", 3840, 2160), ("hd_1920x1080", 1920, 1080), ("his_2000x1077", 2000, 1077),
            ("phone_2400x1080", 2400, 1080), ("tablet_4x3", 1024, 768),
        };

        public static void CaptureConditions()
        {
            string outDir = Path.Combine(WeatherLayerShots.OutDir, "Screenshots", "conditions");
            Directory.CreateDirectory(outDir);
            string[] keys = { "psx.arcade.conditions", "psx.city.conditions", "psx.arcade.climateday", "psx.city.climateday" };
            var was = Edition.Simulated;
            var kept = new int?[keys.Length];
            for (int i = 0; i < keys.Length; i++) kept[i] = PlayerPrefs.HasKey(keys[i]) ? PlayerPrefs.GetInt(keys[i]) : (int?)null;
            void Choose(WeatherPicks p) { PlayerPrefs.SetInt(keys[0], p.Pack()); PlayerPrefs.SetInt(keys[1], p.Pack()); }
            try
            {
                Edition.Simulate(EditionKind.All);
                var fall = WeatherLayers.Presets[1].picks;
                // the longest words every row can hold, and a day with a long hour
                var wide = new WeatherPicks((int)Season.Summer, (int)SkyKind.PartlyCloudy, (int)AmbientKind.HeavyRain, (int)SurfaceKind.Slush, (int)GroundCover.PatchySnow);
                foreach (var (name, picks) in new[] { ("auto", default(WeatherPicks)), ("fall", fall), ("wide", wide) })
                {
                    Shoot(outDir, "arcade_" + name, arcadePage: "conditions:race", mustFit: true, sizes: ConditionSizes, before: () => Choose(picks));
                    if (name != "auto") Shoot(outDir, "arcade_door_" + name, arcadePage: "options:race", mustFit: true, sizes: ConditionSizes, before: () => Choose(picks));
                }
                ArcadeMode.Simulate(false);
                Edition.Simulate(EditionKind.City);
                Shoot(outDir, "city_fall", cityPage: "conditions", mustFit: true, sizes: ConditionSizes, before: () => Choose(fall));
                Shoot(outDir, "city_door_wide", cityPage: "drive", mustFit: true, sizes: ConditionSizes, before: () => Choose(wide));
                Edition.Simulate(was);

                RaceHandoff.ClearAll();
                RaceHandoff.TimeOfDayIndex = TimeOfDay.Afternoon;
                RaceHandoff.Picks = fall; RaceHandoff.ClimateDay = WeatherLayers.DayIn(Season.Fall);
                DebugBenchPreview.ShootConditions(outDir, "bench_fall", ConditionSizes);
                RaceHandoff.Picks = default; RaceHandoff.CalendarDay = WeatherLayers.DayIn(Season.Winter);
                DebugBenchPreview.ShootConditions(outDir, "bench_auto_career", ConditionSizes);
                // the pause menu asks for a drive of its own, so its weather is forced: the widest line it can have to say
                Seasons.Forced = WeatherLayers.Apply(Climate.At(ClimateRegion.Mountains, 1016f, WeatherLayers.DayIn(Season.Winter), 14f), wide, Season.Winter, true);
                DebugBenchPreview.ShootPause(outDir, "pause", sizes: ConditionSizes);
            }
            finally
            {
                for (int i = 0; i < keys.Length; i++) if (kept[i].HasValue) PlayerPrefs.SetInt(keys[i], kept[i].Value); else PlayerPrefs.DeleteKey(keys[i]);
                ArcadeMode.Simulate(false); ArcadeFrontEnd.PendingPage = null; CityFrontEnd.PendingPage = null;
                Edition.Simulate(was);
                Seasons.Forced = null; RaceHandoff.ClearAll(); MenuKit.ScreenSizeOverride = Vector2.zero;
            }
            Debug.Log("[HomePreview] CONDITIONS done, CLIP TOTAL " + clipCount);
        }
    }
}
