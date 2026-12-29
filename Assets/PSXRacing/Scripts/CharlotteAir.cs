using System.Collections.Generic;
using UnityEngine;
using PSXRacing.City;

namespace PSXRacing
{
    /// <summary>
    /// CHARLOTTE'S NIGHT AIR (uptown4 12-29; the look by Codex, Charlotte_PC146_Uptown_R4: PSXCharlotteLight.cginc): deep blue over the
    /// skyline at dusk, a cold low glow at night, far walls going into it, tungsten and old office tubes behind the glass, sodium and
    /// mercury street lamps told apart, a wet road that mirrors that sky.
    ///
    /// It belongs to LAB "UPTOWN LOOK" and is COMPILED OUT with it: two keywords, set while the look is on, in Charlotte, at dusk and
    /// night, not in fog, on the PC's HD tier. By day, and with the row off, every shader runs the text it ran before.
    ///   PSX_CLT_NIGHT  everywhere at once: the sky, the lamps' halos, the grade (PSX/Sky, PSX/Halo, PSX/Blit)
    ///   PSX_CLT_AIR    PSX/Lit, on the city's own roads, far land, crowns, houses and walls (<see cref="Wears"/>); Uptown's own walls
    ///                  have the air in their variant (UptownWear)
    /// The street lamps' colour is made here once and not in a shader for every pixel and lamp (<see cref="Lamp"/>, StreetLights).
    ///
    /// IT IS THE GLOW OF A CITY, SO IT HAS AN END: whole to <see cref="WholeM"/> from Uptown, nothing from <see cref="GoneM"/> on, by the
    /// eye's own distance. The keywords stay on out there (nothing compiles on the road); the weight is what goes to nothing.
    /// </summary>
    public static class CharlotteAir
    {
        public const string Keyword = "PSX_CLT_AIR", SkyKeyword = "PSX_CLT_NIGHT";
        /// <summary>PSX_CLTAIR=0: the look's walls without its air (the pictures, the cost).</summary>
        public static bool Wanted = System.Environment.GetEnvironmentVariable("PSX_CLTAIR") != "0";
        public const float WholeM = 6000f, GoneM = 9000f;
        static readonly Vector2 Uptown = new Vector2(-2400f, 4650f);
        static readonly bool legacyDarks = System.Environment.GetEnvironmentVariable("PSX_COOLDARKS") == "0";
        static readonly int AirId = Shader.PropertyToID("_PSXCharlotteAir"), WetId = Shader.PropertyToID("_Wet"), WinId = Shader.PropertyToID("_NightWin"),
            LandId = Shader.PropertyToID("_SkyFarLand"), PassId = Shader.PropertyToID("_SkylinePass");

        /// <summary>The air is drawn now (its keywords are set), and how much of it at the eye (0..1).</summary>
        public static bool On { get; private set; }
        public static float Weight { get; private set; }
        static Vector4 said;
        static readonly HashSet<Material> worn = new HashSet<Material>();
        static readonly List<Material> slots = new List<Material>(8);

        /// <summary>Every frame of the city, after its tiles and far copies have what they need (UptownWear); null: the city is gone.</summary>
        public static void Tick(CityWorld city, Camera cam)
        {
            int hour = TimeOfDay.Current; var weather = Seasons.CurrentWeather;
            bool on = Wanted && !legacyDarks && city != null && UptownFacades.Tier == 2 && PlatformProfile.PCPicture && TextureHD.Want &&
                      (hour == TimeOfDay.Night || hour == TimeOfDay.Dusk) && weather != Weather.Fog;
            if (on != On) Turn(on);
            if (!on) return;
            Dress(city);
            float w = 1f;
            if (cam != null) { var p = cam.transform.position; w = 1f - Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(WholeM, GoneM, (new Vector2(p.x, p.z) - Uptown).magnitude)); }
            Weight = w;
            // x night, y blue hour, z how much of the blue hour's thin sun band rain and snow leave
            var a = new Vector4(hour == TimeOfDay.Night ? w : 0f, hour == TimeOfDay.Dusk ? w : 0f, weather == Weather.Rain || weather == Weather.Snow ? 0.36f : 1f, 0f);
            if (a != said) { said = a; Shader.SetGlobalVector(AirId, a); }
        }

        static void Turn(bool on)
        {
            On = on;
            if (on) { Shader.EnableKeyword(SkyKeyword); Kit(); return; }
            Shader.DisableKeyword(SkyKeyword);
            Weight = 0f; said = Vector4.zero; Shader.SetGlobalVector(AirId, said);
            foreach (var m in worn) if (m != null) Kw(m, false);
            worn.Clear();
        }

        /// <summary>The materials the city shares, and every frame its far copies' (one is made when its first building comes into range).</summary>
        static void Kit() { var kit = CityKit.Get(); if (kit != null && kit.slots != null) foreach (var m in kit.slots) Wear(m); }
        static void Dress(CityWorld city)
        {
            if (city.Skyline != null) Under(city.Skyline.transform);
            if (city.Proxies != null) Under(city.Proxies.transform);
            if (city.Far != null) Under(city.Far.transform);
        }
        static void Under(Transform t)
        {
            One(t); for (int i = 0; i < t.childCount; i++) One(t.GetChild(i));
        }
        static void One(Transform t)
        {
            if (!t.TryGetComponent<MeshRenderer>(out var r)) return;
            r.GetSharedMaterials(slots); foreach (var m in slots) Wear(m); slots.Clear();
        }

        static void Wear(Material m)
        {
            if (m == null || m.IsKeywordEnabled(Keyword)) return;
            if (Wears(m)) { Kw(m, true); worn.Add(m); }
        }

        /// <summary>Who has the air in its shader: a wet road or walk, a wall or house with rooms to light, a crown, the far land. Not a
        /// far copy's two depth draws, not what is drawn in instances, and never beside the sets HDVariantStripper takes the air out of.</summary>
        static bool Wears(Material m)
        {
            if (m.shader == null || m.shader.name != "PSX/Lit" || !m.IsKeywordEnabled(TextureHD.Keyword) && m.IsKeywordEnabled("PSX_FACADE")) return false;
            if (m.enableInstancing || m.IsKeywordEnabled(UptownWear.Keyword) || m.GetFloat(PassId) > 1.5f) return false;
            foreach (var k in Never) if (m.IsKeywordEnabled(k)) return false;
            return m.IsKeywordEnabled("PSX_FACADE") || m.GetFloat(WetId) > 0f || m.GetFloat(WinId) > 0f || m.GetFloat(LandId) > 1.5f;
        }
        /// <summary>The sets of PSX/Lit that never wear the air (HDVariantStripper compiles none for them).</summary>
        public static readonly string[] Never = { "PSX_ATLAS_RECT", "PSX_FURNITURE", "PSX_LODFADE", "PSX_GROUNDBLEND", "PSX_ROCKFACE" };

        // (kept off a material asset's saved state in the editor, as TextureHD.Kw does)
        static void Kw(Material m, bool on)
        {
#if UNITY_EDITOR
            bool clean = UnityEditor.EditorUtility.IsPersistent(m) && !UnityEditor.EditorUtility.IsDirty(m);
#endif
            if (on) m.EnableKeyword(Keyword); else m.DisableKeyword(Keyword);
#if UNITY_EDITOR
            if (clean) UnityEditor.EditorUtility.ClearDirty(m);
#endif
        }

        /// <summary>A street lamp's light (linear) in this air: sodium's spectrum a little broader, mercury's glass cooler, each at about its
        /// own brightness. The number PSX/Halo gives the lamp itself (CltLampSpectrum).</summary>
        public static Vector3 Lamp(Vector3 c)
        {
            if (Weight <= 0f || c.x < c.y * 0.8f || c.y < c.x * 0.54f || c.z < c.y * 0.18f) return c;
            var to = c.y >= c.x * 1.06f ? new Vector3(0.760f, 1.037f, 1.365f) : new Vector3(0.922f, 1.010f, 1.555f);
            return Vector3.Scale(c, Vector3.Lerp(Vector3.one, to, Weight));
        }
        public static Color Lamp(Color c) { if (Weight <= 0f) return c; var v = Lamp(new Vector3(c.r, c.g, c.b)); return new Color(v.x, v.y, v.z, c.a); }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Reset()
        {
            On = false; Weight = 0f; said = Vector4.zero; worn.Clear();
            Shader.DisableKeyword(SkyKeyword); Shader.SetGlobalVector(AirId, Vector4.zero);
            Application.quitting -= Quit; Application.quitting += Quit;
        }
        static void Quit() { if (On) Turn(false); }
    }
}
