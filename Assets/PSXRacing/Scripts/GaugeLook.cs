using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing
{
    /// <summary>
    /// NEW GAUGES (owner, 2026-12-24, playing PC141: "Please update the speedometer and tachometer in cockpit
    /// and outside of cockpit. These were made when the game was much lower fidelity.").
    ///
    /// ONE INSTRUMENT, TWICE. The cockpit's four dials (<see cref="CockpitGauges"/>, PSX/CabinGauge2) and the
    /// two dials over the picture (<see cref="GaugeCluster"/>, PSX/HudGauge) are printed by one painter in one
    /// typeface, and lit by the same rules: a 1990s backlit cluster. LAB row "gauges" flips the whole look live;
    /// OLD is the dials as they were up to PC141, untouched.
    ///
    /// WHAT IS PAINTED AND WHAT IS DRAWN. A face is printed ONCE into a mask, not into a picture: one channel per
    /// ink (<see cref="FaceInk"/>), so the bulb's color, day and night, a lit lamp and a turning needle are numbers
    /// on a material and never a new texture. The shaders do the rest: the depth, the needle and its shadow, the
    /// cap, the lens, the LCD's segments, the glow. The masks are kept (<see cref="Cached"/>): the next race, or a
    /// bulb changed in the menu, prints nothing.
    ///
    /// THE TYPEFACE is our own drawing (<see cref="Glyphs"/>): one even stroke with round ends, straight sides and
    /// round bowls, the way instrument numerals were engraved and later printed. No font file, no license to name.
    /// The seven warning symbols are our own drawings of the common ones on every dashboard.
    /// </summary>
    public static class GaugeLook
    {
        /// <summary>LAB: the new instruments (NEW).</summary>
        public static bool On = System.Environment.GetEnvironmentVariable("PSX_GAUGES") != "0";

        /// <summary>The big dials' zero and full scale, degrees clockwise from straight up: the owner's sweep.</summary>
        public const float From = -125f, To = 125f;

        // ------------------------------------------------------------------
        //  The launch band: a mark on the rev counter, for the countdown
        // ------------------------------------------------------------------

        /// <summary>
        /// THE ONE CALL for whoever runs the start: mark the revs from <paramref name="fromRpm"/> to <paramref name="toRpm"/>
        /// on the player's rev counter, in the cockpit and over the road alike, or take the mark away. It fades in and
        /// out by itself, costs nothing while it is off, may be called every frame, and is drawn under the needle and
        /// the print. The old dials (LAB "gauges" OLD) do not show it.
        /// </summary>
        public static void LaunchBand(float fromRpm, float toRpm, bool on)
        {
            launchOn = on && toRpm > fromRpm;
            if (launchOn) { launchFrom = fromRpm; launchTo = toRpm; }
        }
        static bool launchOn;
        static float launchFrom, launchTo;

        /// <summary>One rev counter's own mark: x, y the band's ends (radians clockwise from up), z how bright it is.</summary>
        internal struct LaunchMark
        {
            static readonly int LaunchId = Shader.PropertyToID("_Launch");
            float now, from, to;
            public void Step(Material m, float max, float dt)
            {
                float want = launchOn ? 1f : 0f;
                if (want == now && (now == 0f || from == launchFrom && to == launchTo)) return;
                now = dt <= 0f ? want : Mathf.MoveTowards(now, want, dt / 0.18f);
                from = launchFrom; to = launchTo;
                m.SetVector(LaunchId, new Vector4(Along(Mathf.Clamp01(from / max)) * Mathf.Deg2Rad, Along(Mathf.Clamp01(to / max)) * Mathf.Deg2Rad, now, 0f));
            }
        }

        // ------------------------------------------------------------------
        //  The kept masks
        // ------------------------------------------------------------------

        static readonly Dictionary<string, Texture2D> kept = new Dictionary<string, Texture2D>();
        static readonly List<string> order = new List<string>();
        /// <summary>Four faces in the cabin and three pieces on the HUD, twice over (two cars, or two units).</summary>
        const int Keep = 14;
        /// <summary>Faces printed since the start, and what they took (the tools log it).</summary>
        public static int Printed { get; private set; }
        public static double PrintedMs { get; private set; }
        public static string LastPrint { get; private set; }
        internal static bool Holds(string key, int n) => kept.TryGetValue(n + "|" + key, out var t) && t != null;

        /// <summary>The mask for this key, printed by <paramref name="paint"/> the first time it is asked for.</summary>
        public static Texture2D Cached(string key, int n, System.Action<FaceInk> paint)
        {
            key = n + "|" + key;
            if (kept.TryGetValue(key, out var t) && t != null) { order.Remove(key); order.Add(key); return t; }
            var clock = System.Diagnostics.Stopwatch.StartNew();
            var ink = new FaceInk(n);
            paint(ink);
            t = ink.Texture("GaugeInk " + key);
            Printed++; PrintedMs += clock.Elapsed.TotalMilliseconds; LastPrint = key;
            // all of them belong behind the loading screen or in a menu: a line here in the middle of a race is a frame he lost
            if (Application.isPlaying) Debug.Log("[Gauges] printed " + key + " in " + clock.Elapsed.TotalMilliseconds.ToString("0.0") + " ms, " + Time.timeSinceLevelLoad.ToString("0.0") + " s after the scene");
            kept[key] = t;
            order.Remove(key); order.Add(key);
            while (order.Count > Keep)
            {
                string old = order[0];
                order.RemoveAt(0);
                if (kept.TryGetValue(old, out var o) && o != null) { if (Application.isPlaying) Object.Destroy(o); else Object.DestroyImmediate(o); }
                kept.Remove(old);
            }
            return t;
        }

        // ------------------------------------------------------------------
        //  The cockpit's faces (UV units: 1 = the dial's diameter)
        // ------------------------------------------------------------------

        /// <summary>The print against the pane: the bezel's wall takes the rest.</summary>
        const float S = 0.962f;

        static float Along(float t) => Mathf.LerpUnclamped(From, To, t);

        /// <summary>The rev counter: numbered thousands, a redline band, the LCD's window left free, seven lamps.</summary>
        public static void Tach(FaceInk f, float max, float red, bool lamps)
        {
            int k = Mathf.RoundToInt(max / 1000f);
            f.Band(0.450f * S, 0.474f * S, Along(red), To + 0.35f, Ink.Red);
            int sub = k <= 8 ? 5 : k <= 9 ? 4 : 2;
            for (int i = 0; i <= k * sub; i++)
            {
                float v = i / (float)(k * sub), a = Along(v);
                bool major = i % sub == 0, half = !major && sub == 4 && i % 2 == 0;
                f.Tick(a, (major ? 0.392f : half ? 0.420f : 0.432f) * S, 0.4655f * S, major ? 0.0130f : half ? 0.0072f : 0.0056f, Ink.Main);
                if (major)
                    f.TextOn((i / sub).ToString(), a, 0.317f * S, k <= 9 ? 0.088f : 0.083f, 0.0135f, v >= red - 1e-3f ? Ink.Red : Ink.Main, 0.07f);
            }
            f.Text("x1000 r/min", 0.5f, 0.652f, 0.031f, 0.0040f, Ink.Main, 0.15f);
            f.Glow();
            if (!lamps) return;
            for (int i = 0; i < WarningLamps.Count; i++)
                f.Symbol((WarningLamps.Lamp)i, CabinLamp[i].x, CabinLamp[i].y, CabinLampSize, Ink.Red);
        }

        /// <summary>Where the seven lamps stand in the rev counter's empty wedge, UV: temp and fuel either side of
        /// the gear's window, the other five in an arc under it. None touches the 0, the last numeral or another
        /// lamp (<see cref="LampsClear"/>).</summary>
        public static readonly Vector2[] CabinLamp =
        {
            new Vector2(0.372f, 0.262f), new Vector2(0.334f, 0.172f), new Vector2(0.417f, 0.150f), new Vector2(0.500f, 0.142f),
            new Vector2(0.628f, 0.262f), new Vector2(0.583f, 0.150f), new Vector2(0.666f, 0.172f),
        };
        public const float CabinLampSize = 0.074f;

        /// <summary>The speedometer: the player's unit outside, the other one small inside.</summary>
        public static void Speed(FaceInk f, float max, bool mph)
        {
            float step = max <= 120f ? 10f : 20f;
            int k = Mathf.RoundToInt(max / step), sub = k <= 8 ? 4 : 2;
            for (int i = 0; i <= k * sub; i++)
            {
                float a = Along(i / (float)(k * sub));
                bool major = i % sub == 0, half = !major && sub > 2 && i % (sub / 2) == 0;
                f.Tick(a, (major ? 0.392f : half ? 0.418f : 0.432f) * S, 0.4655f * S, major ? 0.0130f : half ? 0.0072f : 0.0056f, Ink.Main);
                if (major && (k <= 12 || i / sub % 2 == 0))
                {
                    string t = Mathf.RoundToInt(i / sub * step).ToString();
                    bool three = t.Length > 2;
                    f.TextOn(t, a, (three ? 0.309f : 0.317f) * S, three ? 0.064f : 0.078f, three ? 0.0110f : 0.0124f, Ink.Main, 0.06f);
                }
            }
            float inMax = mph ? max / 0.621371f : max * 0.621371f, inStep = inMax <= 130f ? 10f : inMax <= 260f ? 20f : 40f;
            for (int j = 1; j * inStep <= inMax + 0.01f; j++)
            {
                float a = Along(j * inStep / inMax);
                f.Tick(a, 0.216f, 0.233f, 0.0046f, Ink.Second);
                if (j % 2 == 0 || inMax / inStep <= 6f)
                    f.TextOn(Mathf.RoundToInt(j * inStep).ToString(), a, 0.179f, 0.031f, 0.0044f, Ink.Second, 0.10f);
            }
            f.Text(mph ? "MPH" : "km/h", 0.5f, 0.345f, 0.044f, 0.0066f, Ink.Main, 0.15f);
            f.Text(mph ? "km/h" : "MPH", 0.5f, 0.284f, 0.032f, 0.0046f, Ink.Second, 0.12f);
            f.Glow();
        }

        /// <summary>A small dial: two letters, five marks from -50 to 50 degrees, its symbol under the pin.</summary>
        public static void Small(FaceInk f, string lo, string hi, float red, WarningLamps.Lamp symbol)
        {
            for (int i = 0; i < 5; i++)
            {
                bool end = i == 0 || i == 4, mid = i == 2;
                f.Tick(-50f + 25f * i, (end ? 0.345f : mid ? 0.365f : 0.392f) * S, 0.4655f * S, end ? 0.026f : mid ? 0.022f : 0.013f,
                       i == 4 && red >= 0f ? Ink.Red : Ink.Main);
            }
            if (red >= 0f) f.Band(0.452f * S, 0.474f * S, Mathf.LerpUnclamped(-50f, 50f, red), 52.2f, Ink.Red);
            f.TextOn(lo, -69f, 0.350f, 0.115f, 0.0185f, Ink.Main, 0.1f);
            f.TextOn(hi, 69f, 0.350f, 0.115f, 0.0185f, red >= 0f ? Ink.Red : Ink.Main, 0.1f);
            f.Symbol(symbol, 0.5f, 0.235f, 0.155f, Ink.Main);
            f.Glow();
        }

        // ------------------------------------------------------------------
        //  The HUD's faces (the owner's geometry: GaugeCluster.Dial holds the numbers)
        // ------------------------------------------------------------------

        /// <summary>What a HUD dial's face needs to know, in shares of its radius (GaugeCluster.Dial's constants).</summary>
        public struct HudDialScale
        {
            public float max, tick, label, labelScale, red;
            public string unit, low, high;
            public bool sub, highIsDanger;
            public float tickOut, tickIn, minorIn, redIn, redOut, labelR;
            public float subHubY, subHalfSweep, subLabelDeg, subLabelR;
            public string Key => "hud " + max + " " + tick + " " + label + " " + red + " " + unit + (sub ? " " + low + high : "") + (highIsDanger ? "!" : "");
        }

        public static void HudDial(FaceInk f, HudDialScale d)
        {
            const float R = 0.5f;
            int count = Mathf.Max(1, Mathf.RoundToInt(d.max / Mathf.Max(d.tick, 1f)));
            if (d.red > 0f) f.Band(d.redIn * R, d.redOut * R, Along(d.red), To + 0.25f, Ink.Red);
            for (int i = 0; i <= count * 2; i++)
            {
                bool major = i % 2 == 0;
                f.Tick(Along(i / (float)(count * 2)), (major ? d.tickIn : d.minorIn) * R, d.tickOut * R, major ? 0.0115f : 0.0068f, major ? Ink.Main : Ink.Second);
            }
            for (float v = 0f; v <= d.max + 0.01f; v += d.label)
                f.TextOn(Mathf.RoundToInt(v * d.labelScale).ToString(), Along(v / d.max), d.labelR * R, 0.0715f, 0.0118f, Ink.Main, 0.07f);
            f.Text(d.unit, 0.5f, 0.5f + 0.33f * R, 0.046f, 0.0066f, Ink.Second, 0.12f);
            if (d.sub)
            {
                // The marks end on the dial's own ring and aim at the small pin (the owner's rule, 2026-09-18).
                float end = d.tickOut - d.tickIn, minor = d.tickOut - d.minorIn;
                for (int t = 0; t < 5; t++)
                {
                    float q = (t - 2) * d.subHalfSweep * 0.5f * Mathf.Deg2Rad;
                    bool isEnd = t == 0 || t == 4, mid = t == 2;
                    float run = isEnd ? end : mid ? (end + minor) * 0.5f : minor;
                    float s = d.subHubY * Mathf.Sin(q), reach = -d.subHubY * Mathf.Cos(q) + Mathf.Sqrt(d.tickOut * d.tickOut - s * s);
                    Vector2 P(float r) => new Vector2(0.5f + R * Mathf.Sin(q) * r, 0.5f + R * (-d.subHubY - Mathf.Cos(q) * r));
                    f.Bar(P(reach - run), P(reach), isEnd ? 0.0155f : mid ? 0.0127f : 0.0083f,
                          d.highIsDanger && t == 4 ? Ink.Red : isEnd || mid ? Ink.Main : Ink.Second);
                }
                for (int e = -1; e <= 1; e += 2)
                {
                    float a = e * d.subLabelDeg * Mathf.Deg2Rad;
                    f.Text(e < 0 ? d.low : d.high, 0.5f + R * Mathf.Sin(a) * d.subLabelR, 0.5f + R * (-d.subHubY - Mathf.Cos(a) * d.subLabelR),
                           0.064f, 0.0105f, Ink.Main, 0.1f);
                }
            }
            f.Glow();
        }

        /// <summary>The panel between the two dials spans this many dial radii either way from its middle.</summary>
        public const float PlateSpan = 1.1f;
        /// <summary>The lamps on it, in dial radii from its middle: the seven windows the owner drew on 12-19.</summary>
        public static readonly Vector2[] PlateLamp =
        {
            new Vector2(-0.42f, 0.80f), new Vector2(0f, 0.80f), new Vector2(0.42f, 0.80f), new Vector2(0f, -0.06f),
            new Vector2(0.46f, -0.79f), new Vector2(0f, 0.36f), new Vector2(-0.46f, -0.79f),
        };
        public const float PlateLampSize = 0.29f;
        /// <summary>The gear's window: middle and half size, in dial radii from the panel's middle.</summary>
        public static readonly Vector4 PlateGear = new Vector4(0f, -0.735f, 0.195f, 0.195f);

        public static void Plate(FaceInk f, string mode, bool lamps)
        {
            const float K = 0.5f / PlateSpan;
            f.Text(mode, 0.5f, 0.5f - 0.405f * K, 0.118f * K, 0.0185f * K, Ink.Main, 0.10f);
            f.Glow();
            if (!lamps) return;
            for (int i = 0; i < WarningLamps.Count; i++)
                f.Symbol((WarningLamps.Lamp)i, 0.5f + PlateLamp[i].x * K, 0.5f + PlateLamp[i].y * K, PlateLampSize * K, Ink.Red);
        }

        /// <summary>On a touch screen: the seven lamps in one row (a lit one shows, an unlit one does not).</summary>
        public static Vector2 RowLamp(int i) => new Vector2((i - 3) * 0.30f, 0f);
        public const float RowLampSize = 0.26f;

        public static void Row(FaceInk f)
        {
            const float K = 0.5f / PlateSpan;
            for (int i = 0; i < WarningLamps.Count; i++)
                f.Symbol((WarningLamps.Lamp)i, 0.5f + RowLamp(i).x * K, 0.5f, RowLampSize * K, Ink.Red);
        }

        /// <summary>For the self-test: how close the nearest two of these windows come, less one window (negative: they overlap).</summary>
        public static float LampsClear(Vector2[] at, float size)
        {
            float worst = float.MaxValue;
            for (int i = 0; i < at.Length; i++)
                for (int j = i + 1; j < at.Length; j++)
                    worst = Mathf.Min(worst, Mathf.Max(Mathf.Abs(at[i].x - at[j].x), Mathf.Abs(at[i].y - at[j].y)) - size);
            return worst;
        }

        // ------------------------------------------------------------------
        //  The gear, on ten LCD segments (PSXGaugeDraw.cginc GSegments has the same order)
        // ------------------------------------------------------------------

        /// <summary>a 1, b 2, c 4, d 8, e 16, f 32, the middle's halves 64 and 128, the two slanted ones 256 and 512.</summary>
        public static float GearBits(int gear)
        {
            switch (gear)
            {
                case -1: return 755f;   // R
                case 0: return 822f;    // N
                case 1: return 6f;
                case 2: return 219f;
                case 3: return 207f;
                case 4: return 230f;
                case 5: return 237f;
                case 6: return 253f;
                case 7: return 7f;
                case 8: return 255f;
                case 9: return 239f;
                default: return 0f;     // a dead cluster: the bare window
            }
        }

        // ------------------------------------------------------------------
        //  The typeface: centre lines in a cell 0.86 high (the stroke adds its width), y up
        // ------------------------------------------------------------------

        public struct Glyph { public float width; public float[][] lines; }

        const float W = 0.48f, H = 0.86f, B = W * 0.5f, X = 0.60f;
        static Dictionary<char, Glyph> glyphs;

        /// <summary>For the self-test: every character a face prints is drawn.</summary>
        public static bool Has(string s)
        {
            foreach (char c in s) if (!Glyphs.ContainsKey(c)) return false;
            return true;
        }

        static float[] Arc(float cx, float cy, float rx, float ry, float a0, float a1)
        {
            int n = Mathf.Max(4, (int)(Mathf.Abs(a1 - a0) / 11f) + 1);
            var p = new float[(n + 1) * 2];
            for (int i = 0; i <= n; i++)
            {
                float a = Mathf.Lerp(a0, a1, i / (float)n) * Mathf.Deg2Rad;
                p[i * 2] = cx + rx * Mathf.Cos(a); p[i * 2 + 1] = cy + ry * Mathf.Sin(a);
            }
            return p;
        }

        static float[] Join(params float[][] parts)
        {
            var all = new List<float>();
            foreach (var p in parts) all.AddRange(p);
            return all.ToArray();
        }

        static float[] Line(params float[] p) => p;

        public static Dictionary<char, Glyph> Glyphs
        {
            get
            {
                if (glyphs != null) return glyphs;
                var g = new Dictionary<char, Glyph>();
                void Add(char c, float w, params float[][] lines) => g[c] = new Glyph { width = w, lines = lines };
                Add('0', W, Join(Arc(B, H - 0.27f, B, 0.27f, 180f, 0f), Arc(B, 0.27f, B, 0.27f, 0f, -180f), Line(0f, H - 0.27f)));
                Add('1', 0.30f, Line(0.07f, 0.655f, 0.27f, H, 0.27f, 0f));
                Add('2', W, Join(Arc(B, H - B, B, B, 168f, -43f), Line(0f, 0f, W, 0f)));
                Add('3', W, Join(Arc(0.235f, H - 0.205f, 0.215f, 0.205f, 158f, -90f), Line(0.17f, H - 0.41f)),
                            Join(Line(0.17f, H - 0.41f), Arc(0.24f, 0.225f, 0.24f, 0.225f, 90f, -160f)));
                Add('4', 0.52f, Line(0.52f, 0.215f, 0f, 0.215f, 0.375f, H, 0.375f, 0f));
                Add('5', W, Join(Line(0.44f, H, 0.075f, H, 0.04f, 0.435f), Arc(0.232f, 0.272f, 0.248f, 0.272f, 143f, -158f)));
                Add('6', W, Arc(B, 0.262f, B, 0.262f, 0f, 360f), Join(Line(0f, 0.262f, 0f, H - 0.27f), Arc(B, H - 0.27f, B, 0.27f, 180f, 28f)));
                Add('7', W, Line(0f, H, W, H, 0.15f, 0f));
                Add('8', W, Arc(B, H - 0.2f, 0.205f, 0.2f, -90f, 270f), Arc(B, 0.23f, B, 0.23f, 90f, 450f));
                Add('9', W, Arc(B, H - 0.262f, B, 0.262f, 0f, 360f), Join(Line(W, H - 0.262f, W, 0.27f), Arc(B, 0.27f, B, 0.27f, 0f, -152f)));
                Add('C', 0.52f, Join(Arc(0.26f, H - 0.28f, 0.26f, 0.28f, 28f, 180f), Arc(0.26f, 0.28f, 0.26f, 0.28f, 180f, 332f)));
                Add('H', 0.50f, Line(0f, 0f, 0f, H), Line(0.5f, 0f, 0.5f, H), Line(0f, 0.44f, 0.5f, 0.44f));
                Add('E', 0.42f, Line(0.42f, H, 0f, H, 0f, 0f, 0.42f, 0f), Line(0f, 0.44f, 0.38f, 0.44f));
                Add('F', 0.42f, Line(0.42f, H, 0f, H, 0f, 0f), Line(0f, 0.44f, 0.36f, 0.44f));
                Add('M', 0.62f, Line(0f, 0f, 0f, H, 0.31f, 0.2f, 0.62f, H, 0.62f, 0f));
                Add('T', 0.50f, Line(0f, H, 0.5f, H), Line(0.25f, H, 0.25f, 0f));
                Add('A', 0.56f, Line(0f, 0f, 0.28f, H, 0.56f, 0f), Line(0.095f, 0.27f, 0.465f, 0.27f));
                Add('B', 0.50f, Join(Line(0f, 0f, 0f, H, 0.26f, H), Arc(0.26f, H - 0.205f, 0.2f, 0.205f, 90f, -90f), Line(0f, 0.45f)),
                                Join(Line(0.26f, 0.45f), Arc(0.27f, 0.225f, 0.23f, 0.225f, 90f, -90f), Line(0f, 0f)));
                Add('S', 0.50f, Join(Arc(0.25f, H - 0.215f, 0.235f, 0.215f, 28f, 262f), Arc(0.25f, 0.22f, 0.25f, 0.22f, 82f, -155f)));
                Add('P', 0.48f, Join(Line(0f, 0f, 0f, H, 0.24f, H), Arc(0.24f, H - 0.225f, 0.24f, 0.225f, 90f, -90f), Line(0f, H - 0.45f)));
                Add('K', 0.48f, Line(0f, 0f, 0f, H), Line(0.47f, H, 0f, 0.30f), Line(0.155f, 0.485f, 0.48f, 0f));
                Add('k', 0.42f, Line(0f, 0f, 0f, H), Line(0.40f, X, 0f, 0.22f), Line(0.13f, 0.34f, 0.42f, 0f));
                Add('m', 0.68f, Line(0f, 0f, 0f, X), Join(Arc(0.17f, X - 0.17f, 0.17f, 0.17f, 180f, 0f), Line(0.34f, 0f)),
                                Join(Arc(0.51f, X - 0.17f, 0.17f, 0.17f, 180f, 0f), Line(0.68f, 0f)));
                Add('h', 0.42f, Line(0f, 0f, 0f, H), Join(Arc(0.21f, X - 0.21f, 0.21f, 0.21f, 180f, 0f), Line(0.42f, 0f)));
                Add('n', 0.42f, Line(0f, 0f, 0f, X), Join(Arc(0.21f, X - 0.21f, 0.21f, 0.21f, 180f, 0f), Line(0.42f, 0f)));
                Add('r', 0.26f, Line(0f, 0f, 0f, X), Arc(0.21f, X - 0.21f, 0.21f, 0.21f, 180f, 70f));
                Add('i', 0f, Line(0f, 0f, 0f, X), Line(0f, 0.80f, 0f, 0.83f));
                Add('x', 0.40f, Line(0f, 0f, 0.4f, X), Line(0f, X, 0.4f, 0f));
                Add('/', 0.34f, Line(0f, -0.06f, 0.34f, H + 0.06f));
                Add(' ', 0.2f);
                glyphs = g;
                return g;
            }
        }

        // ------------------------------------------------------------------
        //  The warning symbols, in a window one unit across
        // ------------------------------------------------------------------

        struct Drawing { public float width; public float[][] lines; public float[] dots; public string text; }
        static Dictionary<WarningLamps.Lamp, Drawing> drawings;

        static Drawing Symbol(WarningLamps.Lamp l)
        {
            if (drawings == null)
            {
                var wave = new float[50];
                for (int i = 0; i < 25; i++) { wave[i * 2] = -0.46f + i * 0.0383f; wave[i * 2 + 1] = -0.36f + 0.045f * Mathf.Sin(i * 0.0383f * 2f * Mathf.PI / 0.306f); }
                var brackets = new[] { Arc(0f, 0f, 0.41f, 0.41f, 145f, 215f), Arc(0f, 0f, 0.41f, 0.41f, -35f, 35f) };
                drawings = new Dictionary<WarningLamps.Lamp, Drawing>
                {
                    // the thermometer in its waves
                    [WarningLamps.Lamp.Temp] = new Drawing { width = 0.075f, dots = Line(0f, -0.13f, 0.125f), lines = new[]
                    {
                        Line(-0.022f, -0.10f, -0.022f, 0.38f), Line(0.022f, -0.10f, 0.022f, 0.38f),
                        Line(0.06f, 0.10f, 0.23f, 0.10f), Line(0.06f, 0.22f, 0.23f, 0.22f), Line(0.06f, 0.34f, 0.23f, 0.34f), wave,
                        Line(-0.46f, -0.16f, -0.40f, -0.13f, -0.33f, -0.16f, -0.26f, -0.19f, -0.21f, -0.17f),
                        Line(0.21f, -0.17f, 0.27f, -0.14f, 0.33f, -0.16f, 0.40f, -0.19f, 0.46f, -0.16f),
                    } },
                    // the oil can and its drop
                    [WarningLamps.Lamp.Oil] = new Drawing { width = 0.075f, dots = Line(0.445f, -0.06f, 0.045f), lines = new[]
                    {
                        Line(-0.27f, 0.07f, 0.10f, 0.07f, 0.17f, -0.02f, 0.42f, 0.13f, 0.18f, -0.20f, -0.27f, -0.20f, -0.27f, 0.07f),
                        Line(-0.27f, 0.02f, -0.42f, 0.09f, -0.45f, -0.03f, -0.27f, -0.11f), Line(-0.085f, 0.07f, -0.085f, 0.17f), Line(-0.19f, 0.185f, 0.02f, 0.185f),
                        Line(0.445f, 0.0f, 0.42f, -0.055f, 0.445f, -0.08f, 0.47f, -0.055f, 0.445f, 0.0f),
                    } },
                    [WarningLamps.Lamp.Battery] = new Drawing { width = 0.075f, lines = new[]
                    {
                        Line(-0.40f, 0.17f, 0.40f, 0.17f, 0.40f, -0.27f, -0.40f, -0.27f, -0.40f, 0.17f), Line(-0.32f, 0.245f, -0.13f, 0.245f), Line(0.13f, 0.245f, 0.32f, 0.245f),
                        Line(-0.31f, -0.05f, -0.13f, -0.05f), Line(0.13f, -0.05f, 0.31f, -0.05f), Line(0.22f, -0.14f, 0.22f, 0.04f),
                    } },
                    [WarningLamps.Lamp.Brake] = new Drawing { width = 0.075f, dots = Line(0f, -0.14f, 0.048f), lines = new[]
                    {
                        Arc(0f, 0f, 0.27f, 0.27f, 0f, 360f), brackets[0], brackets[1], Line(0f, 0.15f, 0f, -0.03f),
                    } },
                    [WarningLamps.Lamp.Fuel] = new Drawing { width = 0.075f, lines = new[]
                    {
                        Line(-0.27f, -0.36f, -0.27f, 0.36f, 0.10f, 0.36f, 0.10f, -0.36f), Line(-0.35f, -0.38f, 0.18f, -0.38f), Line(-0.27f, 0.05f, 0.10f, 0.05f),
                        Line(0.10f, -0.02f, 0.18f, -0.02f, 0.23f, -0.07f, 0.23f, -0.22f, 0.29f, -0.27f, 0.35f, -0.22f, 0.35f, 0.14f, 0.21f, 0.30f),
                    } },
                    // the engine: block, cover, filler, intake and fan
                    [WarningLamps.Lamp.CheckEngine] = new Drawing { width = 0.075f, lines = new[]
                    {
                        Line(-0.25f, 0.12f, -0.13f, 0.12f, -0.06f, 0.20f, 0.12f, 0.20f, 0.17f, 0.12f, 0.26f, 0.12f, 0.26f, 0.02f, 0.34f, 0.02f, 0.34f, 0.10f, 0.42f, 0.10f,
                             0.42f, -0.21f, 0.34f, -0.21f, 0.34f, -0.12f, 0.26f, -0.12f, 0.19f, -0.26f, -0.13f, -0.26f, -0.25f, -0.14f, -0.25f, 0.12f),
                        Line(0.03f, 0.20f, 0.03f, 0.30f), Line(-0.10f, 0.31f, 0.16f, 0.31f), Line(-0.25f, -0.01f, -0.40f, -0.01f), Line(-0.41f, 0.12f, -0.41f, -0.15f),
                    } },
                    [WarningLamps.Lamp.Abs] = new Drawing { width = 0.070f, text = "ABS", lines = new[]
                    {
                        Arc(0f, 0f, 0.30f, 0.30f, 0f, 360f), Arc(0f, 0f, 0.43f, 0.43f, 145f, 215f), Arc(0f, 0f, 0.43f, 0.43f, -35f, 35f),
                    } },
                };
            }
            return drawings[l];
        }

        /// <summary>The inks of a face, one channel each.</summary>
        public enum Ink { Main, Red, Second }

        /// <summary>
        /// The painter: coverage, not color. R the main ink, G the red one (and, in their windows, the warning
        /// symbols), B the second ink, A the glow round the marks (<see cref="Glow"/>). UV units, y up.
        /// </summary>
        public sealed class FaceInk
        {
            readonly int n;
            readonly Color32[] px;

            public FaceInk(int n) { this.n = n; px = new Color32[n * n]; }

            void Lay(int k, float cover, Ink ink)
            {
                if (cover <= 0f) return;
                byte v = (byte)(cover >= 1f ? 255 : (int)(cover * 255f + 0.5f));
                var c = px[k];
                switch (ink)
                {
                    case Ink.Main: if (v > c.r) { c.r = v; px[k] = c; } break;
                    case Ink.Red: if (v > c.g) { c.g = v; px[k] = c; } break;
                    default: if (v > c.b) { c.b = v; px[k] = c; } break;
                }
            }

            void Range(float x0, float y0, float x1, float y1, out int i0, out int i1, out int j0, out int j1)
            {
                i0 = Mathf.Max(0, (int)(x0 * n) - 1); i1 = Mathf.Min(n - 1, (int)(x1 * n) + 1);
                j0 = Mathf.Max(0, (int)(y0 * n) - 1); j1 = Mathf.Min(n - 1, (int)(y1 * n) + 1);
            }

            /// <summary>One stroke with round ends.</summary>
            public void Stroke(float ax, float ay, float bx, float by, float w, Ink ink)
            {
                float hw = w * 0.5f, dx = bx - ax, dy = by - ay, l2 = Mathf.Max(dx * dx + dy * dy, 1e-12f), un = 1f / n;
                Range(Mathf.Min(ax, bx) - hw, Mathf.Min(ay, by) - hw, Mathf.Max(ax, bx) + hw, Mathf.Max(ay, by) + hw, out int i0, out int i1, out int j0, out int j1);
                for (int j = j0; j <= j1; j++)
                {
                    float py = (j + 0.5f) * un - ay;
                    for (int i = i0; i <= i1; i++)
                    {
                        float qx = (i + 0.5f) * un - ax, t = (qx * dx + py * dy) / l2;
                        t = t < 0f ? 0f : t > 1f ? 1f : t;
                        float ex = qx - dx * t, ey = py - dy * t;
                        Lay(j * n + i, (hw - Mathf.Sqrt(ex * ex + ey * ey)) * n + 0.5f, ink);
                    }
                }
            }

            /// <summary>One mark with square ends.</summary>
            public void Bar(Vector2 a, Vector2 b, float w, Ink ink)
            {
                float hw = w * 0.5f, un = 1f / n;
                Vector2 d = b - a; float len = Mathf.Max(d.magnitude, 1e-6f); d /= len;
                Vector2 m = (a + b) * 0.5f;
                Range(Mathf.Min(a.x, b.x) - hw, Mathf.Min(a.y, b.y) - hw, Mathf.Max(a.x, b.x) + hw, Mathf.Max(a.y, b.y) + hw, out int i0, out int i1, out int j0, out int j1);
                for (int j = j0; j <= j1; j++)
                    for (int i = i0; i <= i1; i++)
                    {
                        float x = (i + 0.5f) * un - m.x, y = (j + 0.5f) * un - m.y;
                        float along = Mathf.Abs(x * d.x + y * d.y) - len * 0.5f, across = Mathf.Abs(x * d.y - y * d.x) - hw;
                        Lay(j * n + i, 0.5f - Mathf.Max(along, across) * n, ink);
                    }
            }

            static Vector2 Polar(float deg, float r) =>
                new Vector2(0.5f + Mathf.Sin(deg * Mathf.Deg2Rad) * r, 0.5f + Mathf.Cos(deg * Mathf.Deg2Rad) * r);

            public void Tick(float deg, float r0, float r1, float w, Ink ink) => Bar(Polar(deg, r0), Polar(deg, r1), w, ink);

            public void Band(float r0, float r1, float d0, float d1, Ink ink)
            {
                float un = 1f / n;
                Range(0.5f - r1, 0.5f - r1, 0.5f + r1, 0.5f + r1, out int i0, out int i1, out int j0, out int j1);
                for (int j = j0; j <= j1; j++)
                    for (int i = i0; i <= i1; i++)
                    {
                        float x = (i + 0.5f) * un - 0.5f, y = (j + 0.5f) * un - 0.5f, r2 = x * x + y * y;
                        if (r2 < (r0 - un) * (r0 - un) || r2 > (r1 + un) * (r1 + un)) continue;
                        float r = Mathf.Sqrt(r2), a = Mathf.Atan2(x, y) * Mathf.Rad2Deg;
                        float off = Mathf.Max(Mathf.Max(r0 - r, r - r1), Mathf.Max(d0 - a, a - d1) * Mathf.Deg2Rad * r);
                        Lay(j * n + i, 0.5f - off * n, ink);
                    }
            }

            public void Dot(float cx, float cy, float r, Ink ink) => Stroke(cx, cy, cx, cy, r * 2f, ink);

            void Lines(float[][] lines, float x, float y, float k, float w, Ink ink)
            {
                if (lines == null) return;
                foreach (var l in lines)
                    for (int i = 0; i + 3 < l.Length; i += 2)
                        Stroke(x + l[i] * k, y + l[i + 1] * k, x + l[i + 2] * k, y + l[i + 3] * k, w, ink);
            }

            public void TextOn(string s, float deg, float r, float h, float w, Ink ink, float track)
            {
                var p = Polar(deg, r);
                Text(s, p.x, p.y, h, w, ink, track);
            }

            /// <summary>Text centred at (cx, cy): h its height over all, w its stroke, track the space between two
            /// letters' strokes as a share of h.</summary>
            public void Text(string s, float cx, float cy, float h, float w, Ink ink, float track)
            {
                float k = (h - w) / H, total = w - (track * h + w);
                foreach (char c in s) if (Glyphs.TryGetValue(c, out var g)) total += g.width * k + track * h + w;
                float x = cx - total * 0.5f + w * 0.5f, y = cy - h * 0.5f + w * 0.5f;
                foreach (char c in s)
                {
                    if (!Glyphs.TryGetValue(c, out var g)) continue;
                    Lines(g.lines, x, y, k, w, ink);
                    x += g.width * k + track * h + w;
                }
            }

            public void Symbol(WarningLamps.Lamp l, float cx, float cy, float size, Ink ink)
            {
                var d = GaugeLook.Symbol(l);
                Lines(d.lines, cx, cy, size, d.width * size, ink);
                if (d.dots != null) Dot(cx + d.dots[0] * size, cy + d.dots[1] * size, d.dots[2] * size, ink);
                if (d.text != null) Text(d.text, cx, cy, 0.19f * size, 0.045f * size, ink, 0.07f);
            }

            /// <summary>
            /// The alpha: every mark printed so far, blurred. By night it is the light that spreads in the film round
            /// a lit numeral; on the HUD by day it is the dark the numeral stands in. Printed before the warning
            /// symbols, which must not glow while they are off. Two box blurs each way, so its cost does not grow with
            /// its width.
            /// </summary>
            public void Glow()
            {
                int rad = Mathf.Max(1, Mathf.RoundToInt(n * 0.0075f));
                var a = new int[n * n];
                var b = new int[n * n];
                for (int k = 0; k < a.Length; k++) { var c = px[k]; a[k] = Mathf.Max(c.r, Mathf.Max(c.g, c.b)); }
                for (int pass = 0; pass < 2; pass++) { BlurX(a, b, rad); BlurY(b, a, rad); }
                for (int k = 0; k < a.Length; k++)
                {
                    int v = a[k] * 2;                       // thin marks keep a halo worth seeing
                    var c = px[k]; c.a = (byte)(v > 255 ? 255 : v); px[k] = c;
                }
            }

            void BlurX(int[] from, int[] to, int rad)
            {
                int w = rad * 2 + 1;
                for (int j = 0; j < n; j++)
                {
                    int o = j * n, sum = 0;
                    for (int i = 0; i <= rad && i < n; i++) sum += from[o + i];
                    for (int i = 0; i < n; i++)
                    {
                        to[o + i] = sum / w;
                        if (i + rad + 1 < n) sum += from[o + i + rad + 1];
                        if (i - rad >= 0) sum -= from[o + i - rad];
                    }
                }
            }

            void BlurY(int[] from, int[] to, int rad)
            {
                int w = rad * 2 + 1;
                var sum = new int[n];
                for (int j = 0; j <= rad && j < n; j++) for (int i = 0; i < n; i++) sum[i] += from[j * n + i];
                for (int j = 0; j < n; j++)
                {
                    int o = j * n, add = j + rad + 1 < n ? (j + rad + 1) * n : -1, sub = j - rad >= 0 ? (j - rad) * n : -1;
                    for (int i = 0; i < n; i++)
                    {
                        to[o + i] = sum[i] / w;
                        if (add >= 0) sum[i] += from[add + i];
                        if (sub >= 0) sum[i] -= from[sub + i];
                    }
                }
            }

            public Color32[] Pixels => px;

            /// <summary>Data, not a picture: linear, with mips (a dial 300 pixels wide reads the 512 level) and eight
            /// taps along the slope the driver sees it at.</summary>
            public Texture2D Texture(string name)
            {
                var t = new Texture2D(n, n, TextureFormat.RGBA32, true, true)
                {
                    name = name, wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Trilinear, anisoLevel = 8,
                    hideFlags = HideFlags.HideAndDontSave,
                };
                t.SetPixels32(px);
                t.Apply(true, !Application.isEditor);
                return t;
            }
        }
    }
}
