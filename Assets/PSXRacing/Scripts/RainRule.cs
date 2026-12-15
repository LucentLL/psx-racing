using UnityEngine;

namespace PSXRacing
{
    /// <summary>
    /// WATER BY HOW HARD IT RAINS (rain-1214, 2026-12-14; the owner, from PC122: "I don't like the current effect
    /// for water moving across the car. It looks very...fake." and "Too much water pools on windshield with wipers
    /// moving at low speed or light rain. That should be reserved for heavy rain"). LAB row "rainrule" (Rain), live.
    ///
    /// THE CAUSE. The water on the cockpit's glass was set by ONE number, _CabinRain = WeatherFx.LensRain: 0 to 1
    /// over the three seconds after any rain starts, whatever its strength. The rain's strength (the weather's
    /// precipRate, 0.45 the lightest calendar rain .. 1 a downpour) only chose the wipers' speed. So the lightest
    /// rain laid a downpour's beads, film and pushed bank on the screen, and a slow wiper could not keep up. The
    /// chase view's "water moving across the car" was three things: the camera's LENS drops blown outward from the
    /// middle of the frame with tails (white pills sliding over a white car), the body's runs racing back along
    /// the air on glass and paint, and the larger beads creeping back with them.
    ///
    /// THE RULE, one table for every pane and every car (<see cref="Beads"/> .. <see cref="RefillSeconds"/>):
    ///   LIGHT  (rate under 0.60): scattered small drops, no film, no pushed bank, no runs; intermittent wipers.
    ///   MEDIUM (0.60 to 0.85):    more drops, short runs, a thin line of water before the blade; slow wipers.
    ///   HEAVY  (over 0.85):       the film, the bank and the covered parked screen of before; fast wipers.
    /// What has landed on a wiped point grows in a straight line with the seconds since the blade passed (drops
    /// land at a steady rate), over <see cref="RefillSeconds"/>.
    /// THE CAR FROM OUTSIDE: runs only on panels near vertical, creeping down and a little back, their number by
    /// the same rule; no bead creeps; the lens drops stay where they land (no slide, no tail), soft and fewer.
    ///
    /// Pushed as the global _PSXRainRule (x beads, y film, z runs, w bank; all 0 = the look before, also for any
    /// shader whose global was never set).
    /// </summary>
    public static class RainRule
    {
        static readonly int Id = Shader.PropertyToID("_PSXRainRule");
        static bool on = System.Environment.GetEnvironmentVariable("PSX_RAINRULE") != "0";

        /// <summary>The row's default: NEW.</summary>
        public static bool Default => true;
        public static bool On { get => on; set { on = value; Push(Rain2.RainNow); } }

        /// <summary>The top of LIGHT and of MEDIUM, as the weather's precipRate.</summary>
        public const float LightTop = 0.60f, MediumTop = 0.85f;

        /// <summary>The weather's precipRate from the number the rain shaders read (Rain2.RainNow, 0.55 .. 1).</summary>
        public static float RateOf(float rainNow) => Mathf.InverseLerp(0.55f, 1f, rainNow);

        public static string Level(float rate) => rate < LightTop ? "light" : rate <= MediumTop ? "medium" : "heavy";

        static float Smooth(float a, float b, float x) { x = Mathf.Clamp01((x - a) / (b - a)); return x * x * (3f - 2f * x); }

        /// <summary>The share of a downpour's beads a pane holds once it has filled.</summary>
        public static float Beads(float rate) => Mathf.Lerp(0.22f, 1f, Smooth(0.40f, 1f, rate));
        /// <summary>The film between the beads and the covered parked screen's blobs: heavy rain only.</summary>
        public static float Film(float rate) => Smooth(0.82f, 0.97f, rate);
        /// <summary>Runs down a pane or a panel, and the streaks blown over the glass at speed.</summary>
        public static float Runs(float rate) => Smooth(0.45f, 0.90f, rate);
        /// <summary>The water a blade pushes ahead of it and drops at the end of its arc.</summary>
        public static float Bank(float rate) => Smooth(0.50f, 0.95f, rate);
        /// <summary>Seconds for a wiped point to hold its full share of beads again.</summary>
        public static float RefillSeconds(float rate, float wind) => Mathf.Lerp(8f, 1.2f, Smooth(0.40f, 1f, rate)) * (1f - 0.3f * wind);
        /// <summary>The beads on a car's body and glass from outside, as a share of a downpour's.</summary>
        public static float BodyBeads(float rate) => Mathf.Lerp(0.60f, 1f, Smooth(0.40f, 1f, rate));

        /// <summary>The wipers by the same levels: intermittent, slow, fast (a stroke = up and back).</summary>
        public static void WiperTiming(float rate, out float stroke, out float period)
        {
            if (rate > MediumTop) { stroke = 0.80f; period = 1.00f; }
            else if (rate >= LightTop) { stroke = 1.20f; period = 1.50f; }
            else { stroke = 1.30f; period = 3.60f; }
        }

        /// <summary>The share of a downpour's beads on a swept point just before the next wipe.</summary>
        public static float BeforeWipe(float rate, float wind)
        {
            WiperTiming(rate, out _, out float period);
            return Beads(rate) * Mathf.Clamp01(period / RefillSeconds(rate, wind));
        }

        /// <summary>What the shaders read for rain <paramref name="rainNow"/> (Rain2.Push, every frame).</summary>
        public static void Push(float rainNow)
        {
            if (!on || !Rain2.On) { Shader.SetGlobalVector(Id, Vector4.zero); return; }
            float r = RateOf(rainNow);
            Shader.SetGlobalVector(Id, new Vector4(Beads(r), Film(r), Runs(r), Bank(r)));
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics() => Shader.SetGlobalVector(Id, Vector4.zero);
    }
}
