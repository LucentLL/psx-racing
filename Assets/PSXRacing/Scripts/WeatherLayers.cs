using System;

namespace PSXRacing
{
    /// <summary>The AMBIENT layer: what is in the air round the car, as one word.</summary>
    public enum AmbientKind { Clear = 0, Fog = 1, LightRain = 2, Rain = 3, HeavyRain = 4, LightSnow = 5, Snow = 6 }

    /// <summary>The GROUND layer: what lies beside the road.</summary>
    public enum GroundCover { Dry = 0, Wet = 1, PatchySnow = 2, Snow = 3 }

    /// <summary>
    /// What was chosen by hand for the five layers, each on its own; -1 = AUTO. A new one is all AUTO (each is kept one
    /// higher than the choice). <see cref="Pack"/> is the number that preferences and tapes keep.
    /// </summary>
    public struct WeatherPicks
    {
        public const int Axes = 5, Season = 0, Sky = 1, Ambient = 2, Road = 3, Ground = 4;
        /// <summary>How many choices each layer has (without AUTO).</summary>
        public static readonly int[] Count = { 4, 4, 7, 7, 4 };

        int s, k, a, r, g;
        static int In(int v, int axis) => v < 0 || v >= Count[axis] ? 0 : v + 1;
        /// <summary>A <see cref="PSXRacing.Season"/>, or -1.</summary>
        public int season { get => s - 1; set => s = In(value, Season); }
        /// <summary>A <see cref="SkyKind"/>, or -1.</summary>
        public int sky { get => k - 1; set => k = In(value, Sky); }
        /// <summary>An <see cref="AmbientKind"/>, or -1.</summary>
        public int ambient { get => a - 1; set => a = In(value, Ambient); }
        /// <summary>A <see cref="SurfaceKind"/>, or -1.</summary>
        public int road { get => r - 1; set => r = In(value, Road); }
        /// <summary>A <see cref="GroundCover"/>, or -1.</summary>
        public int ground { get => g - 1; set => g = In(value, Ground); }

        public int this[int axis]
        {
            get => axis == Season ? season : axis == Sky ? sky : axis == Ambient ? ambient : axis == Road ? road : ground;
            set
            {
                if (axis == Season) season = value; else if (axis == Sky) sky = value; else if (axis == Ambient) ambient = value;
                else if (axis == Road) road = value; else ground = value;
            }
        }

        public WeatherPicks(int season, int sky, int ambient, int road, int ground)
        {
            s = In(season, Season); k = In(sky, Sky); a = In(ambient, Ambient); r = In(road, Road); g = In(ground, Ground);
        }

        /// <summary>Nothing chosen: all five on AUTO.</summary>
        public bool AllAuto => (s | k | a | r | g) == 0;
        /// <summary>Is anything but the season chosen?</summary>
        public bool AnyWeather => (k | a | r | g) != 0;

        public int Pack() => s | k << 4 | a << 8 | r << 12 | g << 16;
        public static WeatherPicks Unpack(int v) =>
            v <= 0 ? default : new WeatherPicks((v & 15) - 1, (v >> 4 & 15) - 1, (v >> 8 & 15) - 1, (v >> 12 & 15) - 1, (v >> 16 & 15) - 1);
    }

    /// <summary>
    /// THE FIVE LAYERS OF THE WEATHER, EACH ON ITS OWN (weatherlayers-1223). The owner, 2026-12-23: "Something I've wanted
    /// to refine for months now, there should be a separation between weather. season, sky, ambient, road, ground/terrain.
    /// Example: season can be [f]all, sky can be partly cloudy, ambient can be light rain, road can be damp, terrain can be
    /// wet. / season can be winter, Sky can be clear, ambient can be clear, road can be dry, terrain can be covered in snow."
    ///
    /// The climate already had layers (2026-10-25) but the choice did not: a forced weather set all of them, and three rules
    /// tied them again behind it - whatever fell closed the sky, snow on the ground undressed the trees, and the light, the
    /// haze and the lamps were one word. Here:
    ///  - <see cref="WeatherPicks"/>: a choice per layer, or AUTO.
    ///  - <see cref="Apply"/>: the choices laid over the climate's hour. A layer left on AUTO follows the chosen ones (rain
    ///    chosen: a wet road under a grey sky); a chosen one is never overruled, however odd, and changes no other chosen
    ///    one. The temperatures bend to the choice, so nothing on the screen contradicts itself.
    ///  - the looks read their own layer: the light the SKY, haze and lamp cones the AMBIENT, the trees the SEASON, the
    ///    ground beside the road the GROUND, the tyres the ROAD on it and the GROUND off it.
    /// LAB "weatherlayers" (PSX_WLAYERS): off = PC138, where the choices are read as its one-word weather.
    /// Pure C# but for the switches, so the all-combinations check (tools\weather-check.ps1) runs without Unity.
    /// </summary>
    public static class WeatherLayers
    {
        public const bool SeparateDefault = true;
        static bool separate = EnvOr("PSX_WLAYERS", SeparateDefault);
        /// <summary>Counts every flip of a switch here (the memo in <see cref="Seasons.Now"/> keys on it).</summary>
        public static int Version { get; private set; }
        /// <summary>A switch of the weather elsewhere was flipped (<see cref="Showers.On"/>).</summary>
        public static void Bump() => Version++;
        /// <summary>LAB "weatherlayers": false = PC138.</summary>
        public static bool Separate
        {
            get => separate;
            set { if (separate == value) return; separate = value; Version++; }
        }
        static bool EnvOr(string k, bool d) { var v = Environment.GetEnvironmentVariable(k); return string.IsNullOrEmpty(v) ? d : v != "0"; }

        /// <summary>How hard each kind falls (the climate's precipRate; RainRule's three strengths).</summary>
        public const float LightRainRate = 0.45f, RainRate = 0.72f, HeavyRainRate = 1f, LightSnowRate = 0.35f, SnowRate = 0.80f;
        /// <summary>Under this a falling snow is LIGHT; under this much on the ground it lies in patches (cm).</summary>
        public const float LightSnowBelow = 0.55f, PatchyBelowCm = 3f;

        // ---- a state read as its layers --------------------------------------------------------------------------------

        public static AmbientKind AmbientOf(in WeatherNow w)
        {
            if (w.precip == PrecipKind.Rain)
                return w.precipRate < RainRule.LightTop ? AmbientKind.LightRain : w.precipRate <= RainRule.MediumTop ? AmbientKind.Rain : AmbientKind.HeavyRain;
            if (w.precip == PrecipKind.Snow) return w.precipRate < LightSnowBelow ? AmbientKind.LightSnow : AmbientKind.Snow;
            return w.fog ? AmbientKind.Fog : AmbientKind.Clear;
        }

        public static GroundCover GroundOf(in WeatherNow w) =>
            w.scenery == SceneryKind.Snow ? (w.snowDepthCm > 0f && w.snowDepthCm < PatchyBelowCm ? GroundCover.PatchySnow : GroundCover.Snow)
            : w.scenery == SceneryKind.Wet ? GroundCover.Wet : GroundCover.Dry;

        public static bool IsRain(AmbientKind a) => a == AmbientKind.LightRain || a == AmbientKind.Rain || a == AmbientKind.HeavyRain;
        public static bool IsSnow(AmbientKind a) => a == AmbientKind.LightSnow || a == AmbientKind.Snow;

        // ---- words ------------------------------------------------------------------------------------------------------

        public static readonly string[] AxisNames = { "SEASON", "SKY", "AMBIENT", "ROAD", "GROUND" };
        static readonly string[][] Words =
        {
            new[] { "WINTER", "SPRING", "SUMMER", "FALL" },
            new[] { "CLEAR", "PARTLY CLOUDY", "OVERCAST", "STORM" },
            new[] { "CLEAR", "FOG", "LIGHT RAIN", "RAIN", "HEAVY RAIN", "LIGHT SNOW", "SNOW" },
            new[] { "DRY", "DAMP", "WET", "SLUSH", "SNOW", "FROST", "ICE" },
            new[] { "DRY", "WET", "PATCHY SNOW", "SNOW" },
        };
        public static string Word(int axis, int value) =>
            axis < 0 || axis >= Words.Length || value < 0 || value >= Words[axis].Length ? "AUTO" : Words[axis][value];

        /// <summary>The whole choices a page offers beside the five rows; the owner's two examples first.</summary>
        public static readonly (string name, WeatherPicks picks)[] Presets =
        {
            ("ALL ON AUTO", default),
            ("FALL SHOWER", new WeatherPicks((int)PSXRacing.Season.Fall, (int)SkyKind.PartlyCloudy, (int)AmbientKind.LightRain, (int)SurfaceKind.Damp, (int)GroundCover.Wet)),
            ("SNOW, DRY ROAD", new WeatherPicks((int)PSXRacing.Season.Winter, (int)SkyKind.Clear, (int)AmbientKind.Clear, (int)SurfaceKind.Dry, (int)GroundCover.Snow)),
            ("CLEAR AND DRY", new WeatherPicks(-1, (int)SkyKind.Clear, (int)AmbientKind.Clear, (int)SurfaceKind.Dry, (int)GroundCover.Dry)),
            ("AFTER THE RAIN", new WeatherPicks(-1, (int)SkyKind.PartlyCloudy, (int)AmbientKind.Clear, (int)SurfaceKind.Wet, (int)GroundCover.Wet)),
            ("SUMMER STORM", new WeatherPicks((int)PSXRacing.Season.Summer, (int)SkyKind.Storm, (int)AmbientKind.HeavyRain, (int)SurfaceKind.Wet, (int)GroundCover.Wet)),
            ("FOGGY MORNING", new WeatherPicks((int)PSXRacing.Season.Fall, (int)SkyKind.PartlyCloudy, (int)AmbientKind.Fog, (int)SurfaceKind.Damp, (int)GroundCover.Wet)),
            ("SNOWFALL", new WeatherPicks((int)PSXRacing.Season.Winter, (int)SkyKind.Overcast, (int)AmbientKind.Snow, (int)SurfaceKind.Slush, (int)GroundCover.Snow)),
        };

        // ---- the day AUTO reads -----------------------------------------------------------------------------------------

        /// <summary>The 15th of a season's middle month, 1999 (the career's year).</summary>
        public static int DayIn(Season season) =>
            Climate.DayNumber(new DateTime(1999, season == PSXRacing.Season.Winter ? 1 : season == PSXRacing.Season.Spring ? 4 : season == PSXRacing.Season.Summer ? 7 : 10, 15));

        public static Season SeasonOfDay(int day)
        {
            if (day <= 0) return PSXRacing.Season.Fall;
            int m = Climate.DateOf(day).Month;
            return m == 12 || m <= 2 ? PSXRacing.Season.Winter : m <= 5 ? PSXRacing.Season.Spring : m <= 8 ? PSXRacing.Season.Summer : PSXRacing.Season.Fall;
        }

        /// <summary>A front end's own day a step on, round and round the year.</summary>
        public static int StepDay(int day, int by)
        {
            int first = Climate.DayNumber(new DateTime(1999, 1, 1));
            return first + ((day - first + by) % 365 + 365) % 365;
        }

        /// <summary>
        /// The day whose climate the AUTO layers read: the calendar's; without a calendar the front ends' own
        /// (<see cref="RaceHandoff.ClimateDay"/>, 0 = the fixed mild afternoon every scene was baked as); and where the
        /// chosen season is not that day's, the same day of the month in the middle of the chosen season.
        /// </summary>
        public static int ClimateDay(int calendarDay, int ownDay, int seasonPick)
        {
            int day = calendarDay > 0 ? calendarDay : ownDay;
            if (seasonPick < 0 || (day > 0 && SeasonOfDay(day) == (Season)seasonPick)) return day;
            if (day <= 0) return DayIn((Season)seasonPick);
            var d = Climate.DateOf(day); var mid = Climate.DateOf(DayIn((Season)seasonPick));
            return Climate.DayNumber(new DateTime(d.Year, mid.Month, Math.Min(d.Day, 28)));
        }

        // ---- the choices laid over the climate's hour -------------------------------------------------------------------

        static float Clamp(float v, float lo, float hi) => v < lo ? lo : v > hi ? hi : v;
        static float Lerp(float a, float b, float t) => a + (b - a) * Clamp(t, 0f, 1f);

        /// <summary>Water on a road that this rate of rain has fallen on for a while (Seasons.BenchWeather's numbers).</summary>
        public static float WaterOf(float rate) => rate < RainRule.LightTop ? 0.45f : rate <= RainRule.MediumTop ? 0.8f : 1f;
        public static float GroundWetOf(float rate) => Lerp(0.6f, 1f, (rate - 0.45f) / 0.55f);

        /// <summary>A state with this in its air and nothing else changed.</summary>
        static void SetAir(ref WeatherNow w, AmbientKind a)
        {
            w.fog = a == AmbientKind.Fog;
            w.precip = IsRain(a) ? PrecipKind.Rain : IsSnow(a) ? PrecipKind.Snow : PrecipKind.None;
            w.precipRate = a == AmbientKind.LightRain ? LightRainRate : a == AmbientKind.Rain ? RainRate : a == AmbientKind.HeavyRain ? HeavyRainRate
                         : a == AmbientKind.LightSnow ? LightSnowRate : a == AmbientKind.Snow ? SnowRate : 0f;
        }

        static void SetGround(ref WeatherNow w, GroundCover g)
        {
            if (g == GroundCover.Snow) w.snowDepthCm = Math.Max(w.snowDepthCm, 8f);
            else if (g == GroundCover.PatchySnow) { w.snowDepthCm = 1.8f; w.groundWet = Math.Max(w.groundWet, 0.6f); }
            else { w.snowDepthCm = 0f; w.groundWet = g == GroundCover.Wet ? Math.Max(w.groundWet, 0.8f) : 0f; }
            Name(ref w);
        }

        static void Name(ref WeatherNow w) =>
            w.scenery = w.snowDepthCm >= 1f ? SceneryKind.Snow : w.groundWet > 0.35f ? SceneryKind.Wet : SceneryKind.Dry;

        /// <summary>One deck in the state the word says, at a temperature.</summary>
        public static DeckState DeckOf(SurfaceKind kind, float tempC)
        {
            var d = new DeckState { tempC = tempC };
            switch (kind)
            {
                case SurfaceKind.Damp: d.water = 0.45f; break;
                case SurfaceKind.Wet: d.water = 1f; break;
                case SurfaceKind.Slush: d.slush = 1f; d.water = 0.6f; break;
                case SurfaceKind.Snow: d.snow = 1f; break;
                case SurfaceKind.Ice: d.water = 1f; d.ice = true; d.tempC = Math.Min(tempC, -2f); break;
                case SurfaceKind.Frost: d.frost = true; d.tempC = Math.Min(tempC, -2f); break;
            }
            return d;
        }

        /// <summary>A deck's water from here on is a WET road, under it a damp one.</summary>
        public const float WetFrom = 0.7f;
        /// <summary>What a road deck was chosen as, read back off the deck (Dry .. Ice).</summary>
        public static SurfaceKind RoadOf(in DeckState d) =>
            d.ice ? SurfaceKind.Ice : d.frost ? SurfaceKind.Frost : d.snow > 0.5f ? SurfaceKind.Snow : d.slush > 0.5f ? SurfaceKind.Slush
            : d.water >= WetFrom ? SurfaceKind.Wet : d.water >= 0.3f ? SurfaceKind.Damp : SurfaceKind.Dry;

        /// <summary>
        /// The choices over the climate's hour <paramref name="w"/>, in a season (chosen or the day's).
        /// <paramref name="clearWetRoad"/>: LAB "snowroad" - a snowfall's own road is clear and wet, not slush all over.
        /// </summary>
        public static WeatherNow Apply(WeatherNow w, in WeatherPicks p, Season season, bool clearWetRoad)
        {
            if (!p.AnyWeather) return w;
            AmbientKind was = AmbientOf(w);
            bool fell = w.precip != PrecipKind.None;

            // THE AIR. On AUTO it follows the sky chosen over it and the road and ground chosen under it.
            AmbientKind a = was;
            if (p.ambient >= 0) a = (AmbientKind)p.ambient;
            else
            {
                bool snowUnder = p.ground >= (int)GroundCover.PatchySnow || p.road >= (int)SurfaceKind.Slush;
                if (p.sky == (int)SkyKind.Clear && fell) a = AmbientKind.Clear;
                else if (p.sky == (int)SkyKind.PartlyCloudy && fell) a = IsRain(was) ? AmbientKind.LightRain : AmbientKind.LightSnow;
                else if (p.sky == (int)SkyKind.Storm && !fell) a = AmbientKind.HeavyRain;
                if ((p.road == (int)SurfaceKind.Dry || p.ground == (int)GroundCover.Dry) && (IsRain(a) || IsSnow(a))) a = AmbientKind.Clear;
                if (snowUnder && IsRain(a)) a = a == AmbientKind.LightRain ? AmbientKind.LightSnow : AmbientKind.Snow;
            }
            bool changed = a != was || p.ambient >= 0 && w.fog != (a == AmbientKind.Fog);
            if (changed) SetAir(ref w, a);
            bool falls = w.precip != PrecipKind.None;

            // THE SKY. Steady rain and snow come from a closed one, a light rain or a flurry from a broken one too.
            if (p.sky >= 0) w.sky = (SkyKind)p.sky;
            else if (changed)
            {
                if (a == AmbientKind.LightRain || a == AmbientKind.LightSnow) { if (w.sky < SkyKind.PartlyCloudy) w.sky = SkyKind.PartlyCloudy; }
                else if (falls) { if (w.sky < SkyKind.Overcast) w.sky = SkyKind.Overcast; }
                else if (fell) w.sky = SkyKind.PartlyCloudy;   // it has just stopped
            }

            // THE ROAD.
            if (p.road >= 0)
            {
                w.road = DeckOf((SurfaceKind)p.road, w.road.tempC);
                w.bridge = DeckOf((SurfaceKind)p.road, w.bridge.tempC);
                w.treated = p.road == (int)SurfaceKind.Slush;
            }
            else
            {
                if (changed && IsRain(a))
                {
                    float water = WaterOf(w.precipRate);
                    w.road = new DeckState { water = water, tempC = w.road.tempC }; w.bridge = new DeckState { water = water, tempC = w.bridge.tempC };
                    w.treated = false;
                }
                else if (changed && IsSnow(a))
                {
                    bool light = a == AmbientKind.LightSnow, clear = clearWetRoad || light;
                    w.road = new DeckState { slush = light ? 0.06f : clear ? 0.16f : 1f, water = light ? 0.55f : clear ? 0.88f : 0.6f, tempC = w.road.tempC };
                    w.bridge = new DeckState { slush = light ? 0.12f : clear ? 0.30f : 1f, water = light ? 0.55f : clear ? 0.88f : 0.6f, tempC = w.bridge.tempC };
                    w.treated = true;
                }
                else if (changed && a == AmbientKind.Fog) { w.road.water = Math.Max(w.road.water, 0.25f); w.bridge.water = Math.Max(w.bridge.water, 0.25f); }
                if (p.ground >= 0 && !falls)
                {
                    if (p.ground == (int)GroundCover.Dry) { w.road = new DeckState { tempC = w.road.tempC }; w.bridge = new DeckState { tempC = w.bridge.tempC }; }
                    else
                    {
                        // the ground stays wet, or white, long after the road: at most a low spot is still damp
                        w.road.water = Math.Max(w.road.water, 0.3f); w.bridge.water = Math.Max(w.bridge.water, 0.3f);
                        if (p.ground >= (int)GroundCover.PatchySnow) w.treated = true;
                    }
                }
            }

            // THE GROUND.
            if (p.ground >= 0) SetGround(ref w, (GroundCover)p.ground);
            else
            {
                if (changed && IsRain(a)) { w.groundWet = GroundWetOf(w.precipRate); w.snowDepthCm = w.snowDepthCm >= 1f ? 1.8f : 0f; }
                else if (changed && a == AmbientKind.Snow) w.snowDepthCm = Math.Max(w.snowDepthCm, 8f);
                else if (changed && a == AmbientKind.LightSnow) w.snowDepthCm = Math.Max(w.snowDepthCm, 1.8f);
                else if (changed && a == AmbientKind.Fog) w.groundWet = Math.Max(w.groundWet, 0.5f);
                if (p.road == (int)SurfaceKind.Wet) w.groundWet = Math.Max(w.groundWet, 0.7f);
                else if (p.road == (int)SurfaceKind.Damp) w.groundWet = Math.Max(w.groundWet, 0.45f);
                else if (p.road == (int)SurfaceKind.Slush || p.road == (int)SurfaceKind.Snow) w.snowDepthCm = Math.Max(w.snowDepthCm, 8f);
                Name(ref w);
            }

            FitTemperatures(ref w, p, season);
            return w;
        }

        /// <summary>The temperatures bend to what was chosen: snow falls in cold air, rain in air above freezing, a snow
        /// cover holds a day down, ice lies on a frozen deck; and a bridge is a degree colder than the road.</summary>
        static void FitTemperatures(ref WeatherNow w, in WeatherPicks p, Season season)
        {
            var g = GroundOf(w); var rk = RoadOf(w.road); var a = AmbientOf(w);
            float lo = -99f, hi = 99f;
            if (IsSnow(a)) hi = season == PSXRacing.Season.Winter ? -2f : 1f;
            if (IsRain(a)) lo = 0.5f;
            if (g == GroundCover.Snow) hi = Math.Min(hi, 5f); else if (g == GroundCover.PatchySnow) hi = Math.Min(hi, 9f);
            if (rk == SurfaceKind.Snow || rk == SurfaceKind.Slush) hi = Math.Min(hi, 2f);
            else if (rk == SurfaceKind.Ice || rk == SurfaceKind.Frost) hi = Math.Min(hi, 1f);
            if (lo > hi) lo = hi;
            float air = Clamp(w.airC, lo, hi), d = air - w.airC;
            w.airC = air; w.hiC += d; w.loC += d; w.road.tempC += d; w.bridge.tempC += d;
            FitDeck(ref w.road, rk, w.treated && p.road < 0, 1.5f);
            w.bridge.tempC = Math.Min(w.bridge.tempC, w.road.tempC - 1f);
            FitDeck(ref w.bridge, RoadOf(w.bridge), w.treated && p.road < 0, 0.5f);
        }

        static void FitDeck(ref DeckState d, SurfaceKind k, bool treated, float wetLo)
        {
            if (k == SurfaceKind.Ice || k == SurfaceKind.Frost) d.tempC = Math.Min(d.tempC, -2f);
            else if (k == SurfaceKind.Snow) d.tempC = Math.Min(d.tempC, -0.5f);
            else if (k == SurfaceKind.Slush) d.tempC = Clamp(d.tempC, -3f, 0.5f);
            else if (d.water > 0.02f && !treated) d.tempC = Math.Max(d.tempC, wetLo);   // (salted water stays water below freezing)
        }

        // ---- PC138's one-word weather -----------------------------------------------------------------------------------

        /// <summary>The choices as PC138 would have been told them: a weather word, a sky over it, a road, a rain's strength
        /// (each -1 = its own). The ground had no word then. What the LAB row's OLD shows, and nothing else.</summary>
        public static void ToWords(in WeatherPicks p, out int weather, out int sky, out int road, out float rate)
        {
            weather = -1; rate = -1f; sky = p.sky; road = p.road;
            if (p.ambient < 0) { if (p.sky >= 0) weather = p.sky == (int)SkyKind.Storm ? (int)Weather.Rain : (int)Weather.Clear; return; }
            var a = (AmbientKind)p.ambient;
            weather = a == AmbientKind.Fog ? (int)Weather.Fog : IsRain(a) ? (int)Weather.Rain : IsSnow(a) ? (int)Weather.Snow : (int)Weather.Clear;
            if (a == AmbientKind.LightRain) rate = LightRainRate; else if (a == AmbientKind.Rain) rate = RainRate;
        }

        /// <summary>
        /// An old one-word weather (a preference, a tape, a tool) as choices: the layers that word meant and no more, so the
        /// day looks as it did. CLEAR was a clear sky over a dry road and dry ground; FOG a grey sky; RAIN a downpour; SNOW
        /// the winter's trees too - the season's, where the calendar has none. ROAD and GROUND of the wet ones stay on AUTO,
        /// which follows the rain with the old numbers.
        /// </summary>
        public static WeatherPicks FromWord(int weather, int sky = -1, int road = -1, float rate = -1f, bool noCalendar = true)
        {
            var p = new WeatherPicks(-1, sky, -1, road, -1);
            switch (weather)
            {
                case (int)Weather.Clear:
                    p.ambient = (int)AmbientKind.Clear; if (sky < 0) p.sky = (int)SkyKind.Clear;
                    if (road < 0) p.road = (int)SurfaceKind.Dry;
                    p.ground = (int)GroundCover.Dry; break;
                case (int)Weather.Fog: p.ambient = (int)AmbientKind.Fog; if (sky < 0) p.sky = (int)SkyKind.Overcast; break;
                case (int)Weather.Rain:
                    p.ambient = (int)(rate <= 0f || rate > RainRule.MediumTop ? AmbientKind.HeavyRain : rate < RainRule.LightTop ? AmbientKind.LightRain : AmbientKind.Rain);
                    if (sky < 0) p.sky = (int)SkyKind.Overcast; break;
                case (int)Weather.Snow:
                    p.ambient = (int)AmbientKind.Snow; if (sky < 0) p.sky = (int)SkyKind.Overcast;
                    if (noCalendar) p.season = (int)PSXRacing.Season.Winter;
                    p.ground = (int)GroundCover.Snow; break;
            }
            return p;
        }

        /// <summary>A state as five explicit choices: what a tape keeps, so it plays under what was driven.</summary>
        public static WeatherPicks PicksOf(in WeatherNow w, Season season) =>
            new WeatherPicks((int)season, (int)w.sky, (int)AmbientOf(w), (int)RoadOf(w.road), (int)GroundOf(w));

        // ---- the light under a broken sky ---------------------------------------------------------------------------------

        /// <summary>How much of the sun is left through what falls from a broken sky (1 = all of it): a downpour takes half,
        /// a light rain a fifth. Under a closed sky the hour's grey light has it already.</summary>
        public static float SunThrough(in WeatherNow w) =>
            !separate || w.precip == PrecipKind.None || w.sky >= SkyKind.Overcast || w.showers != ShowerKind.None ? 1f   // (a shower's own cloud takes it, where it stands)
             : 1f - 0.5f * Clamp(w.precipRate, 0f, 1f);
    }
}
