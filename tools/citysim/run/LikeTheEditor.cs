// CITYSIM: Mono inlines a small method only when its class has run its static constructor by the time the CALLER is compiled, and
// an inlined float result keeps double precision where a returned one is rounded. So which classes are ready, and when, decides
// last bits. In the editor every UnityEngine value type is ready long before a project job starts, and the texture step
// (PSXRacingBuilder.EnsureCityTextures, which citysim skips) readies more between the map load and the first tile.
using System;
using System.Reflection;
using System.Runtime.CompilerServices;

namespace CitySim
{
    static class LikeTheEditor
    {
        static readonly string Off = Environment.GetEnvironmentVariable("CITYSIM_NOINIT") ?? "";
        static void Ready(Assembly a, string name) { try { var t = a.GetType(name); if (t != null) RuntimeHelpers.RunClassConstructor(t.TypeHandle); } catch (Exception e) { Log.Put("I", "[citysim] " + name + " not made ready: " + (e.InnerException ?? e).Message); } }

        /// <summary>Before any game code: Unity's own value types.</summary>
        public static void UnityTypes()
        {
            if (Off.Contains("u")) return; var core = Assembly.Load("UnityEngine.CoreModule");
            foreach (var n in new[] { "Mathf", "Vector2", "Vector3", "Vector4", "Vector2Int", "Vector3Int", "Quaternion", "Matrix4x4", "Color", "Color32", "Bounds", "BoundsInt", "Rect", "RectInt", "Plane", "Ray", "Pose", "RangeInt" }) Ready(core, "UnityEngine." + n);
            Ready(core, "UnityEngineInternal.MathfInternal");
        }
        /// <summary>After the map, before the first tile: the game classes the texture step touches.</summary>
        public static void TextureStep()
        {
            if (Off.Contains("t")) return; var g = Assembly.Load("Assembly-CSharp");
            foreach (var n in new[] { "TextureHD", "TextureTier", "TextureHDMap", "TexturePrefs", "CarHD", "PSXTexDecode", "TerrainDetail", "PSXGlobals", "CarDots", "StreetLights", "WaterPresets", "City.CityMeshes", "City.RoadProfiles", "City.CharlotteData", "City.CityKit", "City.JunctionOutline" }) Ready(g, "PSXRacing." + n);
        }
    }
}
