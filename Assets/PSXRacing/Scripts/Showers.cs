using System;
using UnityEngine;

namespace PSXRacing
{
    /// <summary>What kind of rain an hour has: none or one long steady one, showers from a broken sky, a thunderstorm's
    /// gusts, or a dry hour beside a storm with single showers about.</summary>
    public enum ShowerKind : byte { None = 0, Passing = 1, Storm = 2, Near = 3 }

    /// <summary>
    /// RAIN THAT PASSES (weatherlayers-1223). The owner, 2026-12-23: "my first example captures dynamic weather. sometime
    /// rain just lasts a few minutes, or a single cloud rains." Where rain falls from a broken sky, or a summer storm, it
    /// comes in CELLS: each has a place, a size, a drift (the clouds' own, VolumetricClouds.CloudsFor) and a life of
    /// minutes. A cell is one function of the race's seed and clock, nothing is stepped, so a replay and a pause show
    /// exactly what was driven.
    ///
    /// ONE FUNCTION FOR EVERY READER. <see cref="RainAt"/> and <see cref="WetAt"/> give, at a place and a time, the rain falling, and what the rain
    /// that has passed left on the road and on the ground: water comes with the rain that fell there (a dose, closed form
    /// along the cell's path) and goes at a steady rate by sun, warmth and wind; the ground takes it slower and keeps it
    /// three times as long. The road's own state (dry, damp, ...) lies under it: local = base + (1 - base) x share.
    /// ShowersDriver.cs lays it out as a 4 km map round the camera that the road shader (PSXShower.cginc) and the tyres
    /// (RoadSurface) both read.
    ///
    /// Steady rain (a closed sky, the winter's and the fall's fronts) stays as it was: long, grey, everywhere.
    /// LAB "showers" (PSX_SHOWERS): off = every rain is a steady one, as in PC138.
    /// Pure C# (no engine calls): tools\weather-check.ps1 runs it without Unity.
    /// </summary>
    public static class Showers
    {
        public const bool Default = false;   // (until pictures of a whole shower from the seat are judged good)
        static bool on = EnvOr("PSX_SHOWERS", Default);
        static bool EnvOr(string k, bool d) { var v = Environment.GetEnvironmentVariable(k); return string.IsNullOrEmpty(v) ? d : v != "0"; }
        /// <summary>LAB "showers", live.</summary>
        public static bool On { get => on; set { if (on == value) return; on = value; WeatherLayers.Bump(); } }

        // ---- which hours have them ------------------------------------------------------------------------------------

        /// <summary>The kind of rain a state has. A light, a middling or a heavy rain from a broken sky can only be a passing
        /// one; under a storm sky it comes in gusts in the warm half of the year; under a closed sky it is steady.</summary>
        public static ShowerKind KindOf(in WeatherNow w, in WeatherPicks p, Season season)
        {
            if (Taped.HasValue) return Taped.Value;
            if (!on || !WeatherLayers.Separate) return ShowerKind.None;
            if (w.precip == PrecipKind.Rain)
            {
                if (w.sky < SkyKind.Overcast) return ShowerKind.Passing;
                bool warm = season == Season.Summer || season == Season.Spring;
                return w.sky == SkyKind.Storm && (p.ambient >= 0 ? warm : w.convective >= 1f || (p.sky >= 0 && warm)) ? ShowerKind.Storm : ShowerKind.None;
            }
            // the hours round an afternoon's storm: single showers under a broken sky
            return w.precip == PrecipKind.None && w.convective > 0f && !w.fog && p.ambient < 0 && p.sky < 0 &&
                   p.road != (int)SurfaceKind.Dry && p.ground != (int)GroundCover.Dry && w.scenery != SceneryKind.Snow ? ShowerKind.Near : ShowerKind.None;
        }

        /// <summary>A tape is being played: its kind (None on a tape without showers), whatever the row says now, and the
        /// water that lay on its road, its bridges and its ground between them (ShowersDriver.PlayTape).</summary>
        public static ShowerKind? Taped;
        public static float TapedRoad, TapedBridge, TapedGround;

        /// <summary>The road and the ground between showers, where they were not chosen: damp, not soaked; and between a
        /// thunderstorm's gusts.</summary>
        public const float BaseWater = 0.12f, BaseGround = 0.45f, StormWater = 0.50f, StormGround = 0.70f;

        /// <summary>The state with its showers: which kind it has, and under them the road and the ground (where nobody chose
        /// them) as the last ones left them, not as an hour of steady rain would.</summary>
        public static void Settle(ref WeatherNow w, in WeatherPicks p, Season season, bool roadChosen, bool groundChosen)
        {
            w.showers = KindOf(w, p, season);
            if (w.showers == ShowerKind.None) return;
            if (Taped.HasValue) { w.road.water = TapedRoad; w.bridge.water = TapedBridge; w.groundWet = TapedGround; return; }
            if (w.showers == ShowerKind.Near) { if (w.sky > SkyKind.PartlyCloudy) w.sky = SkyKind.PartlyCloudy; return; }
            bool storm = w.showers == ShowerKind.Storm;
            if (storm && p.ambient >= 0) return;            // a storm chosen by hand never lets up: it lies wet
            float water = storm ? StormWater : BaseWater, ground = storm ? StormGround : BaseGround;
            if (!roadChosen) { Cap(ref w.road, water); Cap(ref w.bridge, water); }
            if (!groundChosen && w.scenery != SceneryKind.Snow && w.groundWet > ground) { w.groundWet = ground; w.scenery = SceneryKind.Wet; }
        }
        static void Cap(ref DeckState d, float water) { if (!d.ice && d.water > water) d.water = water; }

        // ---- one race's showers ---------------------------------------------------------------------------------------

        public struct Plan
        {
            public ShowerKind kind;
            public uint seed;
            /// <summary>The share of any place's time under rain; radii (m); lives (s); strengths (precipRate).</summary>
            public float share, rLo, rHi, lifeLo, lifeHi, peakLo, peakHi;
            /// <summary>Rain that falls between the gusts as well (a storm chosen by hand never stops).</summary>
            public float steady;
            /// <summary>The drift (m/s), the clouds' own.</summary>
            public Vector2 v;
            /// <summary>Seconds for a soaked road, and soaked ground, to dry.</summary>
            public float roadDry, groundDry;
            /// <summary>How far a shower wets the road: all the way (1), not at all where it was chosen dry or white, and a road
            /// chosen DAMP to the top of damp and no further: what was chosen is what is told, drawn and driven on.</summary>
            public float wetsRoad;
            /// <summary>A ground chosen dry (or under snow) stays as it was chosen.</summary>
            public bool wetsGround;
            /// <summary>The sun a raining cloud takes from the ground under it, and where its shadow falls from it (m).</summary>
            public float shade; public Vector2 shadow;
            /// <summary>The clouds' base over the ground (m).</summary>
            public float cloudBase;
            /// <summary>The first shower of a race that was asked to have one: its edge reaches this place at this second, and
            /// from there on it is laid across the way of a car that goes on like this (m/s; none: one that stands).</summary>
            public bool first; public Vector2 firstAt; public float firstT; public Vector2 firstGo;
            /// <summary>Where that car is <see cref="WayS"/>, twice and three times as long after it (a mountain road winds): no
            /// other shower rains on this way (<see cref="InTheWay"/>).</summary>
            public Vector2 way1, way2, way3;
            public Vector2 Way(int i) => i <= 0 ? firstAt : i == 1 ? way1 : i == 2 ? way2 : way3;
            /// <summary>The first shower over a car whose place in so many seconds is known: a race's road (ShowersDriver.Ahead).</summary>
            public void Along(Func<float, Vector2> on, float s)
            {
                firstAt = on(s); firstGo = (on(s + 60f) - firstAt) / 60f;
                way1 = on(s + WayS); way2 = on(s + 2f * WayS); way3 = on(s + 3f * WayS);
            }
            /// <summary>A car that goes on straight like firstGo, or stands.</summary>
            public void WayStraight() { way1 = firstAt + firstGo * WayS; way2 = firstAt + firstGo * (2f * WayS); way3 = firstAt + firstGo * (3f * WayS); }

            /// <summary>What a tape keeps of it (<see cref="Of"/> reads it back).</summary>
            public float[] ToFloats() => new[]
            {
                (float)kind, seed & 0xFFFF, seed >> 16, share, rLo, rHi, lifeLo, lifeHi, peakLo, peakHi, steady, v.x, v.y, roadDry, groundDry,
                wetsRoad, wetsGround ? 1f : 0f, shade, shadow.x, shadow.y, cloudBase, first ? 1f : 0f, firstAt.x, firstAt.y, firstT, firstGo.x, firstGo.y,
                way1.x, way1.y, way2.x, way2.y, way3.x, way3.y,
            };
            public const int Floats = 33;
            public static Plan Of(float[] f) => new Plan
            {
                kind = (ShowerKind)(int)f[0], seed = (uint)f[1] | (uint)f[2] << 16, share = f[3], rLo = f[4], rHi = f[5], lifeLo = f[6], lifeHi = f[7],
                peakLo = f[8], peakHi = f[9], steady = f[10], v = new Vector2(f[11], f[12]), roadDry = f[13], groundDry = f[14],
                wetsRoad = f[15], wetsGround = f[16] > 0f, shade = f[17], shadow = new Vector2(f[18], f[19]), cloudBase = f[20],
                first = f[21] > 0f, firstAt = new Vector2(f[22], f[23]), firstT = f[24], firstGo = new Vector2(f[25], f[26]),
                way1 = new Vector2(f[27], f[28]), way2 = new Vector2(f[29], f[30]), way3 = new Vector2(f[31], f[32]),
            };

            public bool Same(in Plan o) => kind == o.kind && seed == o.seed && share == o.share && peakHi == o.peakHi && (v - o.v).sqrMagnitude < 1e-4f;
        }

        /// <summary>The most water a road chosen DAMP has under a shower (WeatherLayers.WetFrom is where wet begins).</summary>
        public const float DampTop = 0.62f;

        /// <summary>Seconds for a soaked road to dry in this weather: Climate.StepDeck's drying (sun, warmth, a clear sky's dry
        /// air) read in minutes, not hours - thin water off a warm road in the sun is gone in a quarter of an hour.</summary>
        public static float RoadDrySeconds(in WeatherNow w, float sun)
        {
            float cloud = w.sky == SkyKind.Clear ? 0.05f : w.sky == SkyKind.PartlyCloudy ? 0.4f : 0.95f;
            float e = 0.03f + 0.20f * sun * (1f - 0.8f * cloud) + 0.006f * Math.Max(0f, w.road.tempC) + 0.04f * (1f - cloud);
            return 60f * Clamp(5f / e, 8f, 45f);
        }

        public static Plan PlanFor(in WeatherNow w, in WeatherPicks p, Vector2 drift, Vector3 toSun, uint seed)
        {
            var a = new Plan { kind = w.showers, seed = seed };
            if (w.showers == ShowerKind.None) return a;
            float speed = drift.magnitude;
            a.v = speed < 0.5f ? new Vector2(6f, 0f) : drift * (Clamp(speed, 4f, 20f) / speed);
            float rate = w.precipRate, hard = Clamp((rate - 0.45f) / 0.55f, 0f, 1f);
            // (two to four kilometres across, as showers are: a driver at 60 mph is in the rain for a minute or three, a man on
            // the porch for five)
            switch (w.showers)
            {
                case ShowerKind.Passing:
                    a.share = Lerp(0.18f, 0.28f, hard); a.rLo = Lerp(900f, 1100f, hard); a.rHi = Lerp(1700f, 2000f, hard);
                    a.lifeLo = 240f; a.lifeHi = 540f; a.peakLo = Math.Min(1f, rate * 0.9f); a.peakHi = Math.Min(1f, rate * 1.2f);
                    break;
                case ShowerKind.Storm:
                    a.share = 0.50f; a.rLo = 1500f; a.rHi = 2600f; a.lifeLo = 500f; a.lifeHi = 1100f; a.peakLo = 0.75f; a.peakHi = 1f;
                    a.steady = p.ambient >= 0 ? Math.Min(rate, 0.45f) : 0f;
                    break;
                default:
                    a.share = 0.10f; a.rLo = 800f; a.rHi = 1400f; a.lifeLo = 240f; a.lifeHi = 480f; a.peakLo = 0.5f; a.peakHi = 0.95f;
                    break;
            }
            float up = Math.Max(0f, toSun.y);
            a.roadDry = RoadDrySeconds(w, Clamp(up * 1.3f, 0f, 1f));
            a.groundDry = Math.Min(a.roadDry * 3f, 3600f);
            a.wetsRoad = p.road < 0 || p.road == (int)SurfaceKind.Wet ? 1f
                       : p.road == (int)SurfaceKind.Damp && w.road.water < DampTop ? (DampTop - w.road.water) / (1f - w.road.water) : 0f;
            a.wetsGround = p.ground < 0 || p.ground == (int)GroundCover.Wet;
            a.cloudBase = 1350f;
            a.shade = w.sky < SkyKind.Overcast ? CloudTakes : 0f;
            a.shadow = new Vector2(toSun.x, toSun.z) * (a.cloudBase / Math.Max(up, 0.3f));
            // (by the book a two o'clock sun in the fall lays it 1.7 km beside its rain: it poured for a minute in full sun and stayed
            // dark for a minute and a half after the rain was over. It stays by its rain: a sun shower is a matter of seconds)
            if (a.shadow.magnitude > ShadowAsideM) a.shadow *= ShadowAsideM / a.shadow.magnitude;
            return a;
        }

        // ---- the cells ------------------------------------------------------------------------------------------------

        public struct Cell
        {
            /// <summary>Where its middle was when it was born (world x, z), and that second.</summary>
            public Vector2 at; public float t0, life, r, peak;
        }

        /// <summary>One cell may be born in every square this wide of the air that drifts, every so many seconds.</summary>
        const float LatticeM = 2200f, LatticeS = 360f;
        /// <summary>A cell's rain comes and goes over this long; its cloud stands this long before and after it.</summary>
        public const float RainEdgeS = 60f, CloudEarlyS = 150f, CloudLateS = 25f;
        /// <summary>...and thins over this long: from its last drops on, which fall in the first light.</summary>
        const float CloudFadeS = 70f;
        /// <summary>A cloud's shadow falls at most this far beside its rain (m).</summary>
        public const float ShadowAsideM = 350f;
        /// <summary>The way of the car is known in three pieces of this many seconds.</summary>
        public const float WayS = 110f;
        /// <summary>The cloud over a cell of radius r is this wide.</summary>
        /// <summary>What a raining cloud takes of the sun: a little more than a steady rain's sky does (TimeOfDay.SunMul: half). What
        /// is left is the light of a bright grey sky from one side, without which a wood under it stands black.</summary>
        public const float CloudTakes = 0.55f;
        public static float CloudRadius(float r) => r * 1.2f + 200f;

        static uint Mix(uint x) { x ^= x >> 16; x *= 0x7feb352dU; x ^= x >> 15; x *= 0x846ca68bU; x ^= x >> 16; return x; }
        static uint Key(uint seed, int i, int j, int k) => Mix(Mix(Mix(seed ^ (uint)i * 0x9E3779B1u) ^ (uint)j * 0x85EBCA77u) ^ (uint)k * 0xC2B2AE3Du);
        static float Next(ref uint h) { h = Mix(h + 0x6D2B79F5u); return (h & 0xFFFFFF) / 16777216f; }

        /// <summary>The chance of a birth in one square and one span, for the share of the time a place is to be rained on.</summary>
        static float BirthChance(in Plan a)
        {
            float rr = (a.rLo * a.rLo + a.rLo * a.rHi + a.rHi * a.rHi) / 3f, life = 0.5f * (a.lifeLo + a.lifeHi) - RainEdgeS;
            float alive = -(float)Math.Log(1.0 - a.share) / (Mathf.PI * rr);          // cells raining on a square metre's plane
            return Clamp(alive * LatticeM * LatticeM * LatticeS / life, 0f, 1f);
        }

        /// <summary>Every cell whose rain passes within <paramref name="reach"/> of <paramref name="eye"/> between two
        /// seconds, into the caller's list. Returns how many.</summary>
        public static int Gather(in Plan a, Vector2 eye, float reach, float from, float to, Cell[] into)
        {
            int n = 0;
            if (a.kind == ShowerKind.None) return 0;
            if (a.first)
            {
                var f = First(a);
                if (f.t0 <= to && f.t0 + f.life >= from && Passes(f, a.v, eye, reach + f.r, from, to)) into[n++] = f;
            }
            float chance = BirthChance(a), wide = reach + a.rHi;
            int k0 = (int)Math.Floor((from - a.lifeHi) / LatticeS) - 1, k1 = (int)Math.Floor(to / LatticeS);
            for (int k = k0; k <= k1; k++)
            {
                float tA = Math.Max(from, k * LatticeS), tB = Math.Min(to, (k + 1) * LatticeS + a.lifeHi);
                if (tB < tA) continue;
                // the window in the air that drifts, over that span
                Vector2 qa = eye - a.v * tA, qb = eye - a.v * tB;
                int i0 = (int)Math.Floor((Math.Min(qa.x, qb.x) - wide) / LatticeM) - 1, i1 = (int)Math.Floor((Math.Max(qa.x, qb.x) + wide) / LatticeM);
                int j0 = (int)Math.Floor((Math.Min(qa.y, qb.y) - wide) / LatticeM) - 1, j1 = (int)Math.Floor((Math.Max(qa.y, qb.y) + wide) / LatticeM);
                for (int i = i0; i <= i1; i++)
                    for (int j = j0; j <= j1; j++)
                    {
                        uint h = Key(a.seed, i, j, k);
                        if ((h & 0xFFFFFF) / 16777216f >= chance) continue;
                        var c = new Cell();
                        var q = new Vector2((i + Next(ref h)) * LatticeM, (j + Next(ref h)) * LatticeM);
                        c.t0 = (k + Next(ref h)) * LatticeS;
                        c.life = Lerp(a.lifeLo, a.lifeHi, Next(ref h));
                        c.r = Lerp(a.rLo, a.rHi, Next(ref h));
                        c.peak = Lerp(a.peakLo, a.peakHi, Next(ref h));
                        c.at = q + a.v * c.t0;
                        if (a.first && (InTheWay(a, c) || BeforeIt(a, c))) continue;
                        if (c.t0 > to || c.t0 + c.life < from || !Passes(c, a.v, eye, reach + c.r, from, to)) continue;
                        if (n >= into.Length) return n;
                        into[n++] = c;
                    }
            }
            return n;
        }

        /// <summary>Would this one rain on the car round the first shower's time? It is left out: the first is "a single cloud", a
        /// few minutes of rain with the sun before and after it, not the start of a wet half hour.</summary>
        static bool InTheWay(in Plan a, in Cell c)
        {
            for (int i = 0; i < 3; i++)
            {
                float t0 = a.firstT + i * WayS, tA = Math.Max(c.t0, i == 0 ? t0 - 60f : t0), tB = Math.Min(c.t0 + c.life, t0 + WayS);
                if (tB <= tA) continue;
                Vector2 from = a.Way(i), go = (a.Way(i + 1) - from) / WayS;
                Vector2 p = c.at + a.v * (tA - c.t0) - from - go * (tA - t0), d = (a.v - go) * (tB - tA);
                float L2 = d.sqrMagnitude, s = L2 > 1e-4f ? Clamp(-Vector2.Dot(p, d) / L2, 0f, 1f) : 0f;
                // (nobody drives by the clock: the farther on, the wider the berth)
                float reach = c.r + Math.Min(900f, 3f * Math.Max(0f, tB - a.firstT));
                if ((p + d * s).sqrMagnitude <= reach * reach) return true;
            }
            return false;
        }

        /// <summary>Did this one rain on the stretch the car starts on, not long enough ago for the road to have dried? It is left out
        /// too: with them four races in ten began on a wet road, and the first drops fell on water. (Some 1.2 km: the way to the
        /// first shower's edge at 65 mph, whichever way it goes. What comes later is as it comes.)</summary>
        static bool BeforeIt(in Plan a, in Cell c)
        {
            float tA = Math.Max(c.t0, a.firstT - 60f - a.roadDry), tB = Math.Min(c.t0 + c.life, a.firstT + 60f);
            if (tB <= tA) return false;
            Vector2 p = c.at + a.v * (tA - c.t0) - a.firstAt, d = a.v * (tB - tA);
            float L2 = d.sqrMagnitude, s = L2 > 1e-4f ? Clamp(-Vector2.Dot(p, d) / L2, 0f, 1f) : 0f, reach = c.r + StartM;
            return (p + d * s).sqrMagnitude <= reach * reach;
        }
        const float StartM = 1200f;

        /// <summary>The first shower rains this long before it is at the car: seen coming, but not long enough to have wet the road the
        /// car is still on when the wind goes the car's own way (one ride in six began on a wet road when this was 200 s).</summary>
        public const float FirstBornS = 75f;
        /// <summary>...and over this share of the car's way through it, for a driver a sixth faster than the clock too.</summary>
        const float FirstShare = 0.55f;

        /// <summary>The first shower: born upwind, its edge over the start at the plan's second. It rains itself out while the car is
        /// some way past its middle: the sun comes back over a road that is still wet for another half minute, whichever way the
        /// wind goes (a car that leaves a shower on its lee side drives out onto a dry road).</summary>
        static Cell First(in Plan a)
        {
            uint h = Mix(a.seed ^ 0xA511E9B3u);
            // (as the car sees it come: the shower's drift less the car's own way)
            Vector2 rel = a.v - a.firstGo; if (rel.sqrMagnitude < 9f) rel = a.v;
            float speed = rel.magnitude; Vector2 u = rel / speed, side = new Vector2(-u.y, u.x);
            var c = new Cell { r = a.rHi * Lerp(0.95f, 1.15f, Next(ref h)), peak = Lerp(0.5f * (a.peakLo + a.peakHi), a.peakHi, Next(ref h)) };
            float off = (Next(ref h) - 0.5f) * 0.3f * c.r, lead = (float)Math.Sqrt(c.r * c.r - off * off);
            c.t0 = a.firstT - FirstBornS;
            c.at = a.firstAt + side * off - u * lead - a.v * FirstBornS;
            // (when the car would be out of it on the way it is on: the rain ends well before that)
            float s = 0f, R2 = 0.9f * 0.9f * c.r * c.r; bool inside = false;
            for (; s < 3f * WayS; s += 5f)
            {
                int leg = Math.Min(2, (int)(s / WayS));
                Vector2 car = a.Way(leg) + (a.Way(leg + 1) - a.Way(leg)) * (s / WayS - leg);
                bool now = (car - c.at - a.v * (FirstBornS + s)).sqrMagnitude < R2;
                if (inside && !now) break;
                inside |= now;
            }
            c.life = FirstBornS + Clamp(FirstShare * s, 80f, 190f);
            return c;
        }

        static bool Passes(in Cell c, Vector2 v, Vector2 eye, float reach, float from, float to)
        {
            float t0 = Math.Max(from, c.t0), t1 = Math.Min(to, c.t0 + c.life);
            Vector2 p = c.at + v * (t0 - c.t0) - eye, d = v * Math.Max(0f, t1 - t0);
            float L2 = d.sqrMagnitude, s = L2 > 1e-4f ? Clamp(-Vector2.Dot(p, d) / L2, 0f, 1f) : 0f;
            return (p + d * s).sqrMagnitude <= reach * reach;
        }

        /// <summary>A cell's rain by its age: in over a minute, out over a minute.</summary>
        public static float RainEnv(in Cell c, float t)
        {
            float x = Math.Min(t - c.t0, c.t0 + c.life - t) / RainEdgeS;
            return Smooth(x);
        }
        /// <summary>...and its cloud, which stood before and stays a while after.</summary>
        public static float CloudEnv(in Cell c, float t) => Smooth(Math.Min((t - c.t0 + CloudEarlyS) / CloudEarlyS, (c.t0 + c.life + CloudLateS - t) / CloudFadeS));

        static float Smooth(float x) { x = Clamp(x, 0f, 1f); return x * x * (3f - 2f * x); }

        /// <summary>The rain falling at a place now, 0..1 (precipRate), out of the cells near it: flat over a cell's middle, gone
        /// over its last fifth.</summary>
        public static float RainAt(in Plan a, Cell[] cells, int n, Vector2 p, float t)
        {
            float sum = 0f;
            for (int i = 0; i < n; i++)
            {
                ref Cell c = ref cells[i];
                float dt = t - c.t0;
                if (dt <= 0f || dt >= c.life) continue;
                float x = p.x - c.at.x - a.v.x * dt, y = p.y - c.at.y - a.v.y * dt, q = (x * x + y * y) / (c.r * c.r);
                if (q < 1f) sum += c.peak * (1f - q * q) * RainEnv(c, t);
            }
            return Clamp(Math.Max(sum, a.steady), 0f, 1f);
        }

        /// <summary>Rain (seconds of a downpour) that wets a road to 63 %, and the ground.</summary>
        const float RoadDose = 26f, GroundDose = 85f;

        /// <summary>What the rain has left at a place by now, 0..1 on the road and on the ground.</summary>
        public static void WetAt(in Plan a, Cell[] cells, int n, Vector2 p, float t, out float road, out float ground)
        {
            float dryR = 1f, dryG = 1f, speed = a.v.magnitude, ux = a.v.x / speed, uy = a.v.y / speed;
            for (int i = 0; i < n; i++)
            {
                ref Cell c = ref cells[i];
                float rx = p.x - c.at.x, ry = p.y - c.at.y, b = (rx * uy - ry * ux) / c.r, bb = b * b;
                if (bb >= 1f) continue;                                            // it passes this place by
                // the place's way through the cell, in its radii: the rain is on between its birth and its end, inside its edge
                float t0 = c.t0 + 0.5f * RainEdgeS, t1 = Math.Min(t, c.t0 + c.life - 0.5f * RainEdgeS);
                if (t1 <= t0) continue;
                float along = rx * ux + ry * uy, k = speed / c.r, h = (float)Math.Sqrt(1f - bb);
                float x0 = Math.Max((speed * (t0 - c.t0) - along) / c.r, -h), x1 = Math.Min((speed * (t1 - c.t0) - along) / c.r, h);
                if (x1 <= x0) continue;
                float dose = c.peak / k * (Along(x1, bb) - Along(x0, bb));
                float ended = c.t0 + (x1 * c.r + along) / speed, since = Math.Max(0f, t - ended);
                if (since < a.roadDry) dryR *= 1f - Math.Max(0f, 1f - (float)Math.Exp(-dose / RoadDose) - since / a.roadDry);
                if (since < a.groundDry) dryG *= 1f - Math.Max(0f, 1f - (float)Math.Exp(-dose / GroundDose) - since / a.groundDry);
            }
            road = 1f - dryR; ground = 1f - dryG;
        }

        /// <summary>The rain along a chord a distance b (squared, in radii) from the middle: the integral of 1 - (b2 + x2)^2.</summary>
        static float Along(float x, float bb) { float x2 = x * x; return x * (1f - bb * bb - x2 * (2f * bb / 3f + x2 / 5f)); }

        /// <summary>The share of the sun left at a place under the clouds of the cells (their shadow falls beside them).</summary>
        public static float SunAt(in Plan a, Vector4[] clouds, int n, Vector2 p)
        {
            float s = 1f;
            for (int i = 0; i < n; i++)
            {
                float x = (p.x + a.shadow.x - clouds[i].x) * clouds[i].z, y = (p.y + a.shadow.y - clouds[i].y) * clouds[i].z;
                float k = Clamp((1f - x * x - y * y) * 1.8f, 0f, 1f);
                s *= 1f - a.shade * Clamp(clouds[i].w * 2f - 1f, 0f, 1f) * k * k * (3f - 2f * k);   // (a cloud half gone lets the light through)
            }
            return Math.Max(s, 1f - a.shade);   // (one under another take no more than one: PSXShowerSunK the same)
        }

        // ---- words ----------------------------------------------------------------------------------------------------

        /// <summary>What the menus call this air, or null where one word of the layer says it.</summary>
        public static string Word(in WeatherNow w) =>
            w.showers == ShowerKind.Passing ? (w.precipRate < RainRule.LightTop ? "LIGHT SHOWERS" : w.precipRate <= RainRule.MediumTop ? "SHOWERS" : "HEAVY SHOWERS")
            : w.showers == ShowerKind.Storm ? "THUNDERSTORMS" : w.showers == ShowerKind.Near ? "SHOWERS ABOUT" : null;

        static float Clamp(float v, float lo, float hi) => v < lo ? lo : v > hi ? hi : v;
        static float Lerp(float a, float b, float t) => a + (b - a) * t;
    }
}
