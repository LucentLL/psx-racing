using UnityEngine;

namespace PSXRacing
{
    /// <summary>
    /// WET-LOOK-1217 (the owner's PC128 slides 11, 13 and 16). The switches, each a LAB row, pushed as ONE
    /// global by <see cref="PSXGlobals"/> every frame (one SetGlobalVector: no cost to speak of):
    /// _PSXWetLook.x DampEven (PSXWet.cginc PSXDampShare), .y PaintAlways (PSXCarPaint), .z FarKeep (PSXLit), .w a DAMP road
    /// does not mirror like a WET one (weatherlayers-1223, with the row SEPARATE LAYERS; PSXWet.cginc PSXWetGloss).
    /// </summary>
    public static class WetLook
    {
        /// <summary>A damp road is evenly darker, varied at 2-18 m, no 38 m wet / dry stretches.</summary>
        public static bool DampEven = Env("PSX_DAMPEVEN", true);
        /// <summary>A clean car keeps its clear coat whatever the hour, the sky or the probe's state.</summary>
        public static bool PaintAlways = Env("PSX_PAINTALWAYS", true);
        /// <summary>Far small metal and smooth surfaces keep their near brightness (no sky-coloured glow).</summary>
        public static bool FarKeep = Env("PSX_FARKEEP", true);

        static int id;   // (found on the first push: the tyres read DampEven, and a check does outside Unity)

        public static void Push() =>
            Shader.SetGlobalVector(id != 0 ? id : id = Shader.PropertyToID("_PSXWetLook"), new Vector4(DampEven ? 1f : 0f, PaintAlways ? 1f : 0f, FarKeep ? 1f : 0f, WeatherLayers.Separate ? 1f : 0f));

        static bool Env(string name, bool def)
        {
            string v = System.Environment.GetEnvironmentVariable(name);
            return string.IsNullOrEmpty(v) ? def : v != "0";
        }
    }
}
