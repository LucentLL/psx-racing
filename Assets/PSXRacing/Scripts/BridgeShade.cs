using UnityEngine;

namespace PSXRacing
{
    /// <summary>
    /// UNDER A BRIDGE: THE SAME SURFACE WITH A SHADOW ON IT (bridgeshade 12-06; LAB row "bridgeshade", World,
    /// live). The owner, on a ramp deck under a flyover at I-77 / I-485: "I see bridges changes texture while
    /// under other bridges", and of a lighter shade: "Shouldn't be lighter. Should be same as bridges, but with a
    /// potential shadow on it from above bridge."
    ///
    /// The cause (PSXSunShadow.cginc): two shade looks met on one deck. The SUN's map shadows the flyover where
    /// the sun puts it - a low sun throws it metres off the flyover's own footprint - while the SKY's map
    /// (straight down, written for tunnels) took 78% of the AMBIENT from every point with anything over it, a
    /// hard-edged zone of its own. Where the sun gets under the flyover that zone is the sun's warm light with
    /// next to no sky - a second level, lighter than the sun's shadow beside it and another colour; where the
    /// sun does not (noon) it is 0.22 of a shadow - a wall facing sideways goes nearly black.
    ///
    /// NEW: (1) a roof takes the sky only as far as the point is ENCLOSED (a ring of the sky map's taps round
    /// it at the roof's height times a factor): an open-sided deck overhead takes none (a point under it is
    /// lit as a cast shadow is), a tunnel all of it, as before; (2) shade keeps the lit surface's HUE: the light
    /// a shaded point gets carries the colour the same point would get in the open, scaled down. OLD: as before.
    /// Every constant is a shader global with its default set here; the picture tool's g:&lt;name&gt;:&lt;value&gt;
    /// flips any one. An unset global (0) is the OLD look.
    /// </summary>
    public static class BridgeShade
    {
        static readonly int OnId = Shader.PropertyToID("_PSXBridgeShade");
        // default NEW (round 3, 12-06: the march once per sky-map redraw); PSX_BRIDGESHADE=0 = OLD
        static bool on = System.Environment.GetEnvironmentVariable("PSX_BRIDGESHADE") != "0";

        /// <summary>The defaults, name / value / sane range (also the hand-back's list).</summary>
        public static readonly (string name, float value, float min, float max)[] Globals =
        {
            ("_PSXBridgeOpenKeep", 1.00f, 0.22f, 1.00f),   // ambient kept under an open-sided roof (1 = a cast shadow's)
            ("_PSXBridgeDarkFrom", 0.60f, 0.00f, 1.00f),   // share of ring taps closed where the tunnel dark starts
            ("_PSXBridgeDarkFull", 0.95f, 0.00f, 1.00f),   // ... and where it is the full tunnel dark (0.22)
            ("_PSXBridgeTaps", 8f, 4f, 12f),               // ring taps of the sky map
            ("_PSXBridgeRingK", 2.0f, 0.5f, 4.0f),         // ring radius / the roof's height over the point
            ("_PSXBridgeRingMin", 6f, 1f, 20f),            // ring radius at least, metres
            ("_PSXBridgeRingMax", 10f, 5f, 60f),           // ring radius at most, metres (the sky map sees a hill's TOP, not a bore's roof: a big ring walked off a hill)
            ("_PSXBridgeStep", 4f, 1f, 8f),                // (2) march step, metres (+2 halvings at the first open tap)
            ("_PSXBridgeNear", 10f, 0f, 30f),              // (2) open both ways this near: fully a bridge
            ("_PSXBridgeFar", 45f, 15f, 80f),              // (2) march reach: open both ways no nearer = not through (a bore 80 m+)
            ("_PSXBridgeGain", 7.5f, 0.5f, 10f),           // (2) through share (4 axes) -> open (7.5: Elizabeth under I-277 at the cast-shadow level)
            ("_PSXBridgeMouthFar", 15f, 3f, 40f),          // (2) open one way within this: the light in from a mouth
            ("_PSXBridgeMouthGain", 2.7f, 0.5f, 6f),       // (2) mouth share (8 directions) -> open
            ("_PSXShadeHue", 0.6f, 0f, 1f),                // how much of the lit hue a shaded point keeps (0.6: the grade's toe saturates darks, 1 overshot warm by 3-5 %)
        };

        /// <summary>The row's default.</summary>
        public static bool Default => true;

        public static bool On { get => on; set { on = value; Push(); } }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
#if UNITY_EDITOR
        [UnityEditor.InitializeOnLoadMethod]
#endif
        public static void Init()
        {
            foreach (var g in Globals) Shader.SetGlobalFloat(g.name, g.value);
            Push();
        }

        /// <summary>3 = the march worked out once per sky-map redraw (NEW); 2 = the march per pixel (tools only); 1 = the first cut's ring (tools only); 0 = OLD.</summary>
        public static float Version = 3f;
        /// <summary>(3) the receiver under a sky-map texel, metres below its top (the openness pre-pass).</summary>
        public static float ReceiverBelowM = 4f;
        public static void Push() => Shader.SetGlobalFloat(OnId, on ? Version : 0f);
    }
}
