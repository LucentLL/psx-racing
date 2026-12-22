using UnityEngine;
using PSXRacing.LifeSim;

namespace PSXRacing
{
    /// <summary>
    /// THE MOON (moon-1221). The owner, 2026-12-21: "the moon has no detail and is just a blank, dull white
    /// circle. Could use detail, vary in size and color based on averages of time year, moon phases."
    ///
    /// Before this the moon was two different blank circles: the PHOTO night sky's (Panorama_Sky_12 has a
    /// white disc baked in at 10 degrees up, turned onto the night light's bearing) and the DYNAMIC sky's
    /// (a flat step disc in PSXAtmosphere.cginc, wherever the hour's light came from).
    ///
    /// Now the moon is where the real one is for the game's own date and clock (LifeRules.DateOf, the hour's
    /// clock, Eastern time with the period's daylight-saving rule) over the venue's region - a low-precision
    /// ephemeris (Schlyter's, the moon's twelve largest longitude terms; about a quarter of a degree): so
    /// its phase follows the 29.53-day cycle, it rises and sets with the phase (a full moon rises at sunset,
    /// a first quarter is high at dusk and down by midnight, a new moon is never out at night), it rides high
    /// on winter nights and low on summer ones, and its apparent size follows its distance over the
    /// 27.55-day orbit (about +-6 %). The disc is drawn by Shaders/PSXMoon.cginc from one texture slot
    /// (Resources/Sky/moon_albedo.png, painted by tools/sky/gen_moon_map.py; drop a better map in its place):
    /// lit toward the real sun with the lunar surface's own flat law (Lommel-Seeliger: a full moon has no
    /// darker rim), a faint earthshine on the dark side of a crescent, the face turned as it is seen from
    /// 35 degrees north at that hour, and its colour by height through the air (amber near the horizon,
    /// pale yellow, then white high up). A daytime moon shows faintly, as the real one does.
    ///
    /// The night's light (the hour's one directional light IS the moon at NIGHT) comes from the moon's
    /// bearing when it is up and is a little brighter at full moon, darker at new moon - within the dark
    /// night's targets (NightDark, CarLights' beam ratios), not over them.
    ///
    /// WHAT THE DRIVER SEES (2026-12-21, second round). Three things are the game's, not the almanac's, because
    /// a moon nobody can see from the driver's seat is no moon: (1) the NIGHT hour stands for its whole block
    /// (22:00 to 04:00), and the moon is taken at a moment in it when it is up and the road looks at it
    /// (<see cref="NightClock"/>); (2) its HEIGHT is drawn lower than it is (<see cref="ShownAlt"/>: true near the
    /// horizon, a winter full moon 74 degrees up is shown at 19) - the order is kept, high in winter and low in
    /// summer, and it stays inside the windscreen; the old night's light stood at 16 degrees; (3) its SIZE is a
    /// little over life (<see cref="ShownRadiusDeg"/>), so that its face can be seen, and changes as it really does.
    ///
    /// Switch: <see cref="On"/> (LAB "MOON: REAL PHASES", NEW by default since the owner's verdict of 2026-12-22;
    /// PSX_MOON2=0 = the old moon exactly).
    /// Tools: PSX_MOON_DATE=yyyy-MM-dd or yyyy-MM-ddTHH:mm (local time) forces the date (and clock).
    /// </summary>
    public static class MoonSky
    {
        /// <summary>The LAB row's switch: true = the real moon, false = the old one exactly. Thrown while the game
        /// runs it re-applies the hour (its light and its sky), so a test run's "set:MoonSky.On:1" is the row.</summary>
        public static bool On
        {
            get => on;
            set { if (on == value) return; on = value; if (Application.isPlaying) TimeOfDay.Reapply(); }
        }
        static bool on = System.Environment.GetEnvironmentVariable("PSX_MOON2") != "0";

        /// <summary>Test runs: days added to the game's date, so one run can walk a month of moons
        /// ("set:MoonSky.DayShift:7"). 0 in play.</summary>
        public static int DayShift
        {
            get => dayShift;
            set { if (dayShift == value) return; dayShift = value; if (on && Application.isPlaying) TimeOfDay.Reapply(); }
        }
        static int dayShift;

        /// <summary>The disc's angular radius high in the sky at the moon's mean distance, degrees. The real moon's is
        /// 0.26. PC136 drew 1.4, then up to 1.18 x for a near moon and 1.30 x for a low one: 2.6 to 4.2 degrees across,
        /// five to eight real moons ("Moon looked nice, but sometimes too large", the owner, 2026-12-22). Now 0.70 to 0.89
        /// across, the year's largest one and a half real moons: about 23 to 29 pixels on his 2054-line window, where the
        /// seas can still be told apart; at the true size (18 pixels there, 9 on a 1080-line screen) they cannot.</summary>
        public static float BaseRadiusDeg = 0.37f;

        /// <summary>How much bigger it is drawn at the horizon than high up (the eye does this, a camera does not).</summary>
        public static float LowBonus = 0.10f;

        /// <summary>The radius it is drawn at: its real change with distance over the month and the year (0.95 to 1.10,
        /// not exaggerated any more), and up to <see cref="LowBonus"/> more within 30 degrees of the horizon.</summary>
        public static float ShownRadiusDeg(State s)
        {
            float high = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((float)s.altDeg / 30f));
            return BaseRadiusDeg * s.sizeScale * Mathf.Lerp(1f + LowBonus, 1f, high);
        }

        /// <summary>The height it is drawn at for its real height (degrees), from dusk to dawn: the real one at
        /// the horizon, never over 20. By day it keeps its real height (<see cref="Prepare"/>).</summary>
        public static float ShownAlt(float altDeg) => altDeg <= 0f ? altDeg : 20f * (1f - Mathf.Exp(-altDeg / 20f));

        /// <summary>Editor / day 0 (no LifeSim): the night of 21 October 1999, three days before the full
        /// moon - a bright waxing gibbous high in the south at 23:15, in the fall the scenes were baked for.</summary>
        static readonly System.DateTime DefaultDate = new System.DateTime(1999, 10, 21);

        /// <summary>What the last <see cref="Compute"/> found (the sheet tool prints it).</summary>
        public struct State
        {
            public System.DateTime local;
            public double altDeg, azDeg, sunAltDeg, sunAzDeg;
            public double illum;       // illuminated fraction 0..1
            public double phaseDeg;    // phase angle: 0 full .. 180 new
            public double ageDays;     // days since new moon (0..29.53)
            public bool waxing;
            public double distER;      // distance, earth radii (mean 60.27)
            public float sizeScale;    // apparent size / mean
            public float brightness;   // light relative to a full moon (the opposition law)
            public Vector3 moonDir, sunDir, moonNorth;
            /// <summary>The same three as DRAWN: turned together down the moon's own bearing to the height it is
            /// shown at, so its phase and the tilt of its face stay the real ones.</summary>
            public Vector3 shownDir, shownSun, shownNorth;
            public float shownAltDeg;
            public Color tint;         // the colour the air leaves it (display, max channel 1)
            public float airDim;       // how much of its light the air lets through (0..1, for the disc)
        }
        public static State Last;

        static readonly int Moon2Id = Shader.PropertyToID("_PSXMoon2");
        static readonly int MoonPosId = Shader.PropertyToID("_PSXMoonPos");
        static readonly int MoonSunId = Shader.PropertyToID("_PSXMoonSun");
        static readonly int MoonNorthId = Shader.PropertyToID("_PSXMoonNorth");
        static readonly int MoonColId = Shader.PropertyToID("_PSXMoonCol");
        static readonly int MoonTexId = Shader.PropertyToID("_PSXMoonTex");
        static Texture2D tex;

        // ---- the date and the place ------------------------------------------------------------

        /// <summary>The game's local date and clock time for an hour index; <paramref name="exact"/> when a tool
        /// named the minute.</summary>
        public static System.DateTime LocalNow(int hour, out bool exact)
        {
            exact = false;
            string env = System.Environment.GetEnvironmentVariable("PSX_MOON_DATE");
            if (!string.IsNullOrEmpty(env) && System.DateTime.TryParse(env, System.Globalization.CultureInfo.InvariantCulture,
                    System.Globalization.DateTimeStyles.None, out var forced))
            {
                exact = env.Contains("T") || env.Contains(" ");
                return exact ? forced : forced.Date.AddHours(TimeOfDay.ClockHours(hour));
            }
            int day = Seasons.CurrentDay;
            var date = day <= 0 ? DefaultDate : LifeRules.DateOf(day).Date;
            return date.AddDays(dayShift).AddHours(TimeOfDay.ClockHours(hour));
        }

        /// <summary>US Eastern time to UT: EDT (UT-4) from the first Sunday of April to the last Sunday of
        /// October (the rule in force 1987-2006, the game's era), else EST (UT-5).</summary>
        public static System.DateTime ToUtc(System.DateTime local)
        {
            int y = local.Year;
            var start = new System.DateTime(y, 4, 1);
            while (start.DayOfWeek != System.DayOfWeek.Sunday) start = start.AddDays(1);
            var end = new System.DateTime(y, 10, 31);
            while (end.DayOfWeek != System.DayOfWeek.Sunday) end = end.AddDays(-1);
            bool dst = local >= start.AddHours(2) && local < end.AddHours(2);
            return local.AddHours(dst ? 4 : 5);
        }

        /// <summary>Latitude and east longitude of the venue's region (degrees).</summary>
        public static void PlaceOf(ClimateRegion r, out double lat, out double lon)
        {
            switch (r)
            {
                case ClimateRegion.Mountains: lat = 35.43; lon = -82.20; break;   // Lake Lure / Chimney Rock
                case ClimateRegion.Coast: lat = 34.69; lon = -76.95; break;       // Emerald Isle
                default: lat = 35.23; lon = -80.84; break;                        // Charlotte
            }
        }

        // ---- the ephemeris ---------------------------------------------------------------------

        const double D2R = System.Math.PI / 180.0, R2D = 180.0 / System.Math.PI;
        static double Rev(double x) { x %= 360.0; return x < 0 ? x + 360.0 : x; }
        static double Sin(double d) => System.Math.Sin(d * D2R);
        static double Cos(double d) => System.Math.Cos(d * D2R);

        /// <summary>The moon and the sun for a UT instant at a place. Pure: no Unity state.</summary>
        public static State Compute(System.DateTime utc, double latDeg, double lonEastDeg)
        {
            var s = new State();
            // days since 2000 Jan 0.0 UT
            double d = (utc - new System.DateTime(1999, 12, 31, 0, 0, 0)).TotalDays;
            double ecl = 23.4393 - 3.563e-7 * d;

            // the sun
            double ws = 282.9404 + 4.70935e-5 * d, es = 0.016709 - 1.151e-9 * d;
            double Ms = Rev(356.0470 + 0.9856002585 * d);
            double Es = Ms + R2D * es * Sin(Ms) * (1.0 + es * Cos(Ms));
            double xv = Cos(Es) - es, yv = System.Math.Sqrt(1.0 - es * es) * Sin(Es);
            double sunLon = Rev(System.Math.Atan2(yv, xv) * R2D + ws);
            double rs = System.Math.Sqrt(xv * xv + yv * yv);

            // the moon (earth radii)
            double N = Rev(125.1228 - 0.0529538083 * d), inc = 5.1454, wm = Rev(318.0634 + 0.1643573223 * d);
            double a = 60.2666, em = 0.054900, Mm = Rev(115.3654 + 13.0649929509 * d);
            double E = Mm + R2D * em * Sin(Mm) * (1.0 + em * Cos(Mm));
            for (int k = 0; k < 4; k++) E -= (E - R2D * em * Sin(E) - Mm) / (1.0 - em * Cos(E));
            double mx = a * (Cos(E) - em), my = a * System.Math.Sqrt(1.0 - em * em) * Sin(E);
            double v = System.Math.Atan2(my, mx) * R2D, r = System.Math.Sqrt(mx * mx + my * my);
            double xh = r * (Cos(N) * Cos(v + wm) - Sin(N) * Sin(v + wm) * Cos(inc));
            double yh = r * (Sin(N) * Cos(v + wm) + Cos(N) * Sin(v + wm) * Cos(inc));
            double zh = r * Sin(v + wm) * Sin(inc);
            double mLon = System.Math.Atan2(yh, xh) * R2D, mLat = System.Math.Atan2(zh, System.Math.Sqrt(xh * xh + yh * yh)) * R2D;
            // the largest perturbations
            double Ls = Rev(Ms + ws), Lm = Rev(Mm + wm + N), D = Rev(Lm - Ls), F = Rev(Lm - N);
            mLon += -1.274 * Sin(Mm - 2 * D) + 0.658 * Sin(2 * D) - 0.186 * Sin(Ms) - 0.059 * Sin(2 * Mm - 2 * D)
                    - 0.057 * Sin(Mm - 2 * D + Ms) + 0.053 * Sin(Mm + 2 * D) + 0.046 * Sin(2 * D - Ms) + 0.041 * Sin(Mm - Ms)
                    - 0.035 * Sin(D) - 0.031 * Sin(Mm + Ms) - 0.015 * Sin(2 * F - 2 * D) + 0.011 * Sin(Mm - 4 * D);
            mLat += -0.173 * Sin(F - 2 * D) - 0.055 * Sin(Mm - F - 2 * D) - 0.046 * Sin(Mm + F - 2 * D)
                    + 0.033 * Sin(F + 2 * D) + 0.017 * Sin(2 * Mm + F);
            r += -0.58 * Cos(Mm - 2 * D) - 0.46 * Cos(2 * D);
            mLon = Rev(mLon);

            // the sky at the place
            double ut = utc.TimeOfDay.TotalHours;
            double lst = Rev(Ls + 180.0 + ut * 15.0 + lonEastDeg);
            ToHorizon(sunLon, 0.0, ecl, lst, latDeg, out double sAlt, out double sAz);
            ToHorizon(mLon, mLat, ecl, lst, latDeg, out double mAlt, out double mAz);
            // topocentric: the moon is near enough for the observer's place on the earth to lower it
            mAlt -= System.Math.Asin(1.0 / r) * R2D * Cos(mAlt);

            double elong = System.Math.Acos(System.Math.Max(-1.0, System.Math.Min(1.0, Cos(sunLon - mLon) * Cos(mLat)))) * R2D;
            double phase = 180.0 - elong;
            s.altDeg = mAlt; s.azDeg = mAz; s.sunAltDeg = sAlt; s.sunAzDeg = sAz;
            s.phaseDeg = phase;
            s.illum = (1.0 + Cos(phase)) * 0.5;
            s.waxing = Rev(mLon - sunLon) < 180.0;
            s.ageDays = Rev(mLon - sunLon) / 360.0 * 29.530589;
            s.distER = r;
            s.sizeScale = (float)(60.27 / System.Math.Max(50.0, r - Sin(mAlt)));
            // the moon's light by phase, relative to full: its magnitude -12.73 + 0.026 i + 4e-9 i^4
            s.brightness = (float)System.Math.Pow(10.0, -0.4 * (0.026 * phase + 4e-9 * System.Math.Pow(phase, 4)));
            s.moonDir = Dir(mAlt, mAz);
            s.sunDir = Dir(sAlt, sAz);
            // the moon's north as seen: toward the celestial pole, square to the line of sight
            Vector3 pole = Dir(latDeg, 0.0);
            Vector3 north = pole - Vector3.Dot(pole, s.moonDir) * s.moonDir;
            s.moonNorth = north.sqrMagnitude > 1e-8f ? north.normalized : Vector3.up;
            AirColour(mAlt, out s.tint, out s.airDim);
            return s;
        }

        static void ToHorizon(double lon, double lat, double ecl, double lstDeg, double latDeg, out double alt, out double az)
        {
            // ecliptic -> equatorial
            double x = Cos(lon) * Cos(lat), y = Sin(lon) * Cos(lat), z = Sin(lat);
            double ye = y * Cos(ecl) - z * Sin(ecl), ze = y * Sin(ecl) + z * Cos(ecl);
            double ra = System.Math.Atan2(ye, x) * R2D, dec = System.Math.Atan2(ze, System.Math.Sqrt(x * x + ye * ye)) * R2D;
            double ha = Rev(lstDeg - ra);
            double hx = Cos(ha) * Cos(dec), hy = Sin(ha) * Cos(dec), hz = Sin(dec);
            double xhor = hx * Sin(latDeg) - hz * Cos(latDeg), zhor = hx * Cos(latDeg) + hz * Sin(latDeg);
            az = Rev(System.Math.Atan2(hy, xhor) * R2D + 180.0);
            alt = System.Math.Asin(System.Math.Max(-1.0, System.Math.Min(1.0, zhor))) * R2D;
        }

        /// <summary>World direction for an altitude and an azimuth (from north, toward east). The game's
        /// world is +X east, +Z north (the hour table's suns: DAWN in +X, NOON toward -Z, SUNSET in -X).</summary>
        static Vector3 Dir(double altDeg, double azDeg)
        {
            double c = Cos(altDeg);
            return new Vector3((float)(Sin(azDeg) * c), (float)Sin(altDeg), (float)(Cos(azDeg) * c)).normalized;
        }

        /// <summary>
        /// THE AIR'S COLOUR ON THE MOON. Its light crosses the air mass of its height (Kasten-Young), thinned
        /// by Rayleigh scattering (680 / 550 / 440 nm, sea level: 0.043 / 0.097 / 0.235) and a Carolina haze's
        /// aerosol (0.10, nearly grey): amber at a few degrees, pale yellow at 20-30, white above 50. The
        /// tint is that transmission as seen by an eye adapted to the high moon (divided by the zenith's),
        /// its brightness on a softened scale - the eye adapts, and a rising moon is dimmer but not gone.
        /// </summary>
        public static void AirColour(double altDeg, out Color tint, out float dim)
        {
            double h = System.Math.Max(altDeg, -1.0);
            double am = 1.0 / (Sin(System.Math.Max(h, 0.0)) + 0.50572 * System.Math.Pow(System.Math.Max(h, 0.0) + 6.07995, -1.6364));
            am = System.Math.Min(am, 38.0);
            double tr = 0.043 + 0.10, tg = 0.097 + 0.105, tb = 0.235 + 0.11;
            double r = System.Math.Exp(-tr * (am - 1.0)), g = System.Math.Exp(-tg * (am - 1.0)), b = System.Math.Exp(-tb * (am - 1.0));
            double m = System.Math.Max(r, System.Math.Max(g, b));
            // the eye keeps a little of the colour it loses: not a red ember at 3 degrees, a deep amber
            double keep = 0.85;
            r = System.Math.Pow(r / m, keep); g = System.Math.Pow(g / m, keep); b = System.Math.Pow(b / m, keep);
            // the moon's own colour: a warm grey
            tint = new Color((float)(r * 1.00), (float)(g * 0.97), (float)(b * 0.90), 1f);
            double lum = 0.2126 * System.Math.Exp(-tr * (am - 1.0)) + 0.7152 * System.Math.Exp(-tg * (am - 1.0)) + 0.0722 * System.Math.Exp(-tb * (am - 1.0));
            dim = (float)(0.30 + 0.70 * System.Math.Sqrt(System.Math.Max(0.0, lum)));
            if (altDeg < 0.0) dim *= Mathf.Clamp01((float)(1.0 + altDeg));   // set: gone a degree under
        }

        // ---- the game ----------------------------------------------------------------------------

        /// <summary>The moon at the venue for the scene's hour, kept in <see cref="Last"/>.</summary>
        public static State Prepare(int hour)
        {
            Seasons.VenueNow(out var region, out _);
            PlaceOf(region, out double lat, out double lon);
            var local = LocalNow(hour, out bool exact);
            if (hour == TimeOfDay.Night && !exact)
            {
                // chosen once a scene and date: an hour applied again in mid-drive must not move the moon
                var scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene();
                if (nightFor != local || nightScene != scene)
                {
                    nightFor = local; nightScene = scene;
                    nightPick = NightClock(local, lat, lon, RoadHeadings());
                }
                local = nightPick;
            }
            var s = Compute(ToUtc(local), lat, lon);
            s.local = local;
            bool day = hour == TimeOfDay.Morning || hour == TimeOfDay.Noon || hour == TimeOfDay.Afternoon;
            Show(ref s, day ? (float)s.altDeg : ShownAlt((float)s.altDeg));
            Last = s;
            return s;
        }

        /// <summary>Turn the moon, its north and the sun that lights it to the height it is drawn at.</summary>
        static void Show(ref State s, float shownAlt)
        {
            s.shownAltDeg = shownAlt;
            s.shownDir = Dir(shownAlt, s.azDeg);
            var turn = Quaternion.FromToRotation(s.moonDir, s.shownDir);
            s.shownSun = turn * s.sunDir;
            s.shownNorth = turn * s.moonNorth;
        }

        /// <summary>
        /// THE NIGHT'S MOMENT. NIGHT is one hour of the game's table and stands for the block 22:00 to 04:00. At
        /// 23:15 sharp the real moon is under the horizon more than half the nights of the year, and a last
        /// quarter is never seen at all. So the moon is taken at a moment in the block when it stands at least 7
        /// degrees up, and of those, on a stage or a circuit, one when the ROAD looks at it: a one-way stage has a
        /// side of the sky its driver never faces (Lake Lure runs west and north-west all the way: at 23:15 the
        /// moon was ahead of him on 10 % of the road, against 48 % for the old painted one). Free roam and an even
        /// circuit get the moment nearest 23:15. A night with no such moment (four days before a new moon to six
        /// after it) is a moonless night, and a waning moon rises behind a west-bound driver, as it does.
        /// </summary>
        public static System.DateTime NightClock(System.DateTime at, double lat, double lon, float[] road = null)
        {
            var best = at; double top = double.NegativeInfinity;
            for (int step = -5; step <= 19; step++)       // 22:00 to 04:00 round 23:15
            {
                var t = at.AddMinutes(step * 15);
                double fromTen = (t - at.Date.AddHours(22)).TotalHours;
                if (fromTen < 0.0 || fromTen > 6.0) continue;
                var c = Compute(ToUtc(t), lat, lon);
                if (c.altDeg < 7.0) continue;
                double score = -0.005 * System.Math.Abs(step);
                if (road != null)
                {
                    // the share of the road with the moon inside a chase frame (44 degrees each side), worth more
                    // the clearer it stands of hills and trees
                    double seen = 0.0;
                    for (int k = 0; k < road.Length; k++)
                        seen += road[k] * Mathf.Clamp01((44f - Mathf.Abs(Mathf.DeltaAngle(k * 10f + 5f, (float)c.azDeg))) / 14f);
                    score += seen * (0.35 + 0.65 * System.Math.Min(1.0, (c.altDeg - 7.0) / 18.0));
                }
                if (score > top) { top = score; best = t; }
            }
            return best;
        }

        static System.DateTime nightFor, nightPick;
        static UnityEngine.SceneManagement.Scene nightScene;
        static TrackPath headsPath; static Vector3 headsStart; static int headsCount; static float[] heads;
        /// <summary>Where the venue's road goes: the share of it on each 10-degree bearing (36, from north), in the
        /// direction it is driven. Null with no fixed road (free roam).</summary>
        static float[] RoadHeadings()
        {
            var path = Object.FindAnyObjectByType<TrackPath>();
            if (path == null || path.Count < 40) { headsPath = null; return null; }
            Vector3 start = path.GetPoint(0);
            if (heads != null && headsPath == path && headsStart == start && headsCount == path.Count) return heads;
            var h = new float[36]; int n = 0;
            for (int i = 0; i < path.Count; i += 6)
            {
                Vector3 t = path.GetTangent(i);
                if (t.x * t.x + t.z * t.z < 1e-6f) continue;
                h[Mathf.Clamp((int)(Mathf.Repeat(Mathf.Atan2(t.x, t.z) * Mathf.Rad2Deg, 360f) / 10f), 0, 35)] += 1f; n++;
            }
            if (n == 0) return null;
            for (int k = 0; k < 36; k++) h[k] /= n;
            headsPath = path; headsStart = start; headsCount = path.Count; heads = h;
            return h;
        }

        /// <summary>The moon for the scene's hour, its globals pushed. Called by TimeOfDay.ApplySky (both
        /// skies). Off: the new moon's switch global at 0 and nothing else touched.</summary>
        public static void Push(int hour, Weather weather, bool dynamicSky)
        {
            if (!On) { Shader.SetGlobalVector(Moon2Id, Vector4.zero); return; }
            var s = Prepare(hour);

            if (tex == null) tex = Resources.Load<Texture2D>("Sky/moon_albedo");
            Shader.SetGlobalTexture(MoonTexId, tex != null ? (Texture)tex : Texture2D.grayTexture);

            // how strongly the sky shows it at this hour: a daytime moon is a pale patch on the blue
            string name = TimeOfDay.At(hour).name;
            float gain = name == "NIGHT" ? 1f : name == "DUSK" ? 0.80f : (name == "SUNSET" || name == "DAWN") ? 0.45f : 0.24f;
            // what hides it: the photograph cannot put its clouds in front of a moon drawn on top, so the
            // sky layer does (the dynamic sky's own clouds cover it where they are); fog hides it in both
            var now = Seasons.Now;
            float veil = 1f;
            if (now.fog) veil = 0.12f;
            else if (!dynamicSky)
                veil = now.sky == SkyKind.Clear ? 1f : now.sky == SkyKind.PartlyCloudy ? 0.75f : 0f;
            float up = Mathf.Clamp01((float)(s.altDeg + 1.0));
            float radius = ShownRadiusDeg(s) * Mathf.Deg2Rad;
            // earthshine: the earth's lit share seen from the moon, strongest at a thin crescent
            float earthshine = 0.028f * (float)(1.0 - s.illum) * (float)(1.0 - s.illum);
            Shader.SetGlobalVector(Moon2Id, new Vector4(1f, Mathf.Cos(radius), earthshine, radius));
            Shader.SetGlobalVector(MoonPosId, new Vector4(s.shownDir.x, s.shownDir.y, s.shownDir.z, up));
            Shader.SetGlobalVector(MoonSunId, new Vector4(s.shownSun.x, s.shownSun.y, s.shownSun.z, (float)s.illum));
            Shader.SetGlobalVector(MoonNorthId, new Vector4(s.shownNorth.x, s.shownNorth.y, s.shownNorth.z, s.brightness));
            float k = gain * veil * s.airDim;
            Shader.SetGlobalVector(MoonColId, new Vector4(s.tint.r * k, s.tint.g * k, s.tint.b * k, name == "NIGHT" ? veil : 0f));
        }

        /// <summary>
        /// THE NIGHT'S LIGHT FROM THE MOON (TimeOfDay.Apply, the NIGHT hour only). The hour's one light comes
        /// from where the moon is SHOWN while it is up (its height held to 13-22 degrees: the signed-off night's
        /// light stood at 16, and a light's height is most of what it puts on a road), and its strength follows the phase:
        /// x0.6 with the moon down or new, about x1 at a half moon (the light every night had before), up to
        /// x1.45 at full - the real ratio is a hundred to one, the dark night's look would not survive a
        /// tenth of it, so this is the hint of it the owner asked for ("a little brighter at full moon").
        /// The ambient moves a third as far. Returns the light's multiplier.
        /// </summary>
        public static float NightLight(Light sun, ref Color ambient)
        {
            var s = Last;
            float up = Mathf.Clamp01((float)(s.altDeg / 6.0));   // fades in over its first 6 degrees
            // brightness 1 full, ~0.09 half, ~0.02 crescent; on a log scale so the half moon sits near the old light
            float lit = Mathf.Clamp01(1f + Mathf.Log10(Mathf.Max(s.brightness, 1e-3f)) / 2f);   // full 1, half ~0.48, crescent ~0.15
            float mul = Mathf.Lerp(0.60f, 1.45f, lit * up);
            if (sun != null && up > 0.01f)
            {
                float alt = Mathf.Clamp(s.shownAltDeg, 13f, 22f);
                Vector3 to = Dir(alt, s.azDeg);
                Vector3 old = -sun.transform.forward;
                Vector3 want = Vector3.Slerp(old, to, up).normalized;
                sun.transform.rotation = Quaternion.LookRotation(-want, Vector3.up);
            }
            float amb = Mathf.Lerp(1f, mul, 0.33f);
            ambient = new Color(ambient.r * amb, ambient.g * amb, ambient.b * amb, ambient.a);
            return mul;
        }

        /// <summary>One line for a tool or the debug page.</summary>
        public static string Describe(State s) =>
            s.local.ToString("yyyy-MM-dd HH:mm") + "  alt " + s.altDeg.ToString("0.0") + "  az " + s.azDeg.ToString("0") +
            "  lit " + (s.illum * 100.0).ToString("0") + "% " + (s.waxing ? "waxing" : "waning") + "  age " + s.ageDays.ToString("0.0") +
            "d  size x" + s.sizeScale.ToString("0.000") + "  sun alt " + s.sunAltDeg.ToString("0.0") +
            "  SHOWN alt " + s.shownAltDeg.ToString("0.0") + " radius " + ShownRadiusDeg(s).ToString("0.00");
    }
}
