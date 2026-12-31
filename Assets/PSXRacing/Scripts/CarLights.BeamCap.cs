using UnityEngine;

namespace PSXRacing
{
    /// <summary>
    /// HEADLIGHTS IN A PACK (light-1231, the owner's slide 16 of 12-31, Linn Cove at night: "The issue with headlights washing everything out
    /// is back. The Type X and RX7FD look completely matte"). The beams of all cars have been added up without an end since the first of them
    /// (09-21), those of every car in sight since 11-23: with the field close together the road had 7.3 where one car alone gives 2. Here is
    /// where the sum stops (PSXHeadlights.cginc, PSXBeamSum), how the others' beams thin out, and what grass and paint do in that light.
    /// LAB row "beamcap", on; PSX_BEAMCAP=0: as before, to the bit. The ceilings are in the light one car's two lamps give a road, so day and
    /// night keep their own strengths.
    /// </summary>
    public partial class CarLights
    {
        public const string BeamCapEnv = "PSX_BEAMCAP";
        public static bool BeamCapDefault => true;
        public static bool BeamCap = System.Environment.GetEnvironmentVariable(BeamCapEnv) is string v ? v != "0" : BeamCapDefault;
        /// <summary>The road and all that lies by it: this much of one car's light whole, from there on it bends over (his own car alone as ever, a pack at most 1.2).</summary>
        public static float BeamCapWhole = 0.95f, BeamCapSpan = 0.25f;
        /// <summary>A car's paint: what it scatters evenly. Low, so what it mirrors shows over it.</summary>
        public static float BeamCapPaint = 0.15f, BeamCapPaintSpan = 0.20f;
        /// <summary>A pool (a car that has no place in the table) on paint that looks up: it comes in nearly level.</summary>
        public static float BeamCapPoolUp = 0.10f;
        /// <summary>What stands upright (a wall, a trunk, a post) takes this share of the road's ceiling.</summary>
        public static float BeamCapWall = 0.55f;
        /// <summary>How much of the bulb's orange is left out of the light it throws (the lamps themselves keep it).</summary>
        public static float BeamCapGray = 0.35f;
        /// <summary>The beams of the others: half as strong this many metres from their lamps. The driver's own stays the plateau it was.</summary>
        public static float BeamThinsM = 9f;
        /// <summary>The soft glow round a lamp's image in the paint, against the image.</summary>
        public static float BeamPaintGlow = 0.35f;
        /// <summary>Grass in a lamp's light: the share of its color and of its brightness that stays.</summary>
        public static float BeamGrassColor = 0.60f, BeamGrassBright = 0.75f;
        static readonly int BeamCapId = Shader.PropertyToID("_PSXBeamCap"), BeamCapPId = Shader.PropertyToID("_PSXBeamCapP"), BeamLookId = Shader.PropertyToID("_PSXBeamLook");
        static float BeamThinsNow => BeamCap ? 1f / Mathf.Max(BeamThinsM * BeamThinsM, 1f) : 0f;

        static void BeamCapPush()
        {
            float car = 2f * BeamIntensityNow;   // (the halogen's brightest channel is 1)
            Shader.SetGlobalVector(BeamCapId, BeamCap ? new Vector4(1f, car * BeamCapWhole, car * BeamCapSpan, BeamCapPoolUp) : Vector4.zero);
            Shader.SetGlobalVector(BeamCapPId, new Vector4(car * BeamCapPaint, car * BeamCapPaintSpan, BeamCapWall, BeamCapGray));
            Shader.SetGlobalVector(BeamLookId, BeamCap ? new Vector4(BeamGrassColor, BeamGrassBright, BeamPaintGlow, BeamThinsNow) : Vector4.zero);
        }

        /// <summary>PSXBeamSum on this side, for <see cref="BeamLightAt"/>.</summary>
        static Vector3 BeamCapSum(Vector3 c, float up)
        {
            if (!BeamCap) return c;
            float car = 2f * BeamIntensityNow * Mathf.Lerp(BeamCapWall, 1f, up), whole = car * BeamCapWhole, span = Mathf.Max(car * BeamCapSpan, 1e-3f);
            float top = Mathf.Max(c.x, Mathf.Max(c.y, c.z)), over = Mathf.Max(top - whole, 0f);
            c *= (top - over + span * (1f - Mathf.Exp(-over / span))) / Mathf.Max(top, 1e-4f);
            return Vector3.Lerp(c, Vector3.one * (0.2126f * c.x + 0.7152f * c.y + 0.0722f * c.z), BeamCapGray);
        }
    }
}
