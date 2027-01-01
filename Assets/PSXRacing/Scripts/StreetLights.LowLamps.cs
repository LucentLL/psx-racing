using UnityEngine;

namespace PSXRacing
{
    /// <summary>
    /// A LOW LAMP IS A SMALL LAMP (light-1231; the wall in the owner's slide 3 of 12-31, West 6th Street at sunset: burnt white). It was not
    /// his headlights: with them left out the picture is the same. Uptown's black posts stand 15 ft high, every 20 to 30 m on both sides and
    /// a step from the walls, and each threw as much light as a 30 ft street lamp: on a pale wall and the walk three of them added up past white.
    /// A post lamp carries a small bulb. Here it gives its share, the tall lamps over the road stay as they are. LAB row "beamcap".
    /// </summary>
    public static partial class StreetLights
    {
        /// <summary>What a lamp with its head at most <see cref="LowLampFullM"/> over its ground gives of a street lamp's light (all of it from <see cref="LowLampTallM"/>).</summary>
        public static float LowLampShare = 0.30f;
        public const float LowLampFullM = 5.5f, LowLampTallM = 8f;
        static float LowLampNow => CarLights.BeamCap ? LowLampShare : 1f;
        static float LowLampK(float headOverGround) => Mathf.Lerp(LowLampNow, 1f, Mathf.InverseLerp(LowLampFullM, LowLampTallM, headOverGround));
    }
}
