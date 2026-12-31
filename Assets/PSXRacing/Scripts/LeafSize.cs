using UnityEngine;
using UnityEngine.SceneManagement;

namespace PSXRacing
{
    /// <summary>
    /// (leafsize-1223) THE LEAVES ON A MOUNTAIN ROAD'S GROUND (LAB "leafsteep" and "leafsize", World).
    /// Steep: the ground's material repeats 3 times a uv unit (13 m), but what a steep face shows (PSX/Lit _GroundTri, its side
    /// planes) was given the bare unit: the leaves on a slope over about 40 degrees were three times as large as on the flat beside
    /// it, half a metre long. NEW: the same size on both.
    /// Size: the leaf pictures lie at 4.2 m a repeat, an oak leaf 20 cm long; NEW: 2.4 m, 11 cm. Finer beside the road, plainer far off.
    /// Only the materials' own numbers change: no bake, no shader, no cost. What a material has now is written on it (a tag, which a
    /// copy of it takes along), so a row flips there and back at any time and never twice.
    /// </summary>
    public static class LeafSize
    {
        public const bool SteepDefault = false, SmallDefault = false;   // (ON once the game's own pictures show it)
        /// <summary>true size over today's (an oak leaf of 20 cm against 11)</summary>
        const float K = 1.8f;
        const string Tag = "PSXLeaf";
        static bool steep = Read("PSX_LEAFSTEEP", SteepDefault), small = Read("PSX_LEAFSIZE", SmallDefault);
        static bool Read(string env, bool def) { var v = System.Environment.GetEnvironmentVariable(env); return string.IsNullOrEmpty(v) ? def : v != "0"; }

        public static bool Steep { get => steep; [UnityEngine.Scripting.Preserve] set { if (steep == value) return; steep = value; Apply(); } }
        public static bool Small { get => small; [UnityEngine.Scripting.Preserve] set { if (small == value) return; small = value; Apply(); } }

        static readonly int TriId = Shader.PropertyToID("_GroundTri"), MainId = Shader.PropertyToID("_MainTex"), BlendTexId = Shader.PropertyToID("_BlendTex"),
            BlendId = Shader.PropertyToID("_BlendParams"), EarthTexId = Shader.PropertyToID("_SnowEarth"), EarthId = Shader.PropertyToID("_SnowEarthS");

        static bool Leaves(Texture t) => t != null && t.name.StartsWith("T_", System.StringComparison.Ordinal) && t.name.Contains("_leaves_0");
        static bool Has(Material m, char c) => m.GetTag(Tag, false, "").IndexOf(c) >= 0;

        /// <summary>A stage's ground near the road or far from it, in any season, and the snow's copies of it.</summary>
        static bool Ground(Material m) => m != null && m.HasProperty(TriId) && m.HasProperty(MainId)
            && (m.name.Contains("_Ground") || m.name.Contains("_RoadEdge"));

        /// <summary>What a bare winter ground shows through steep snow repeats at (SnowHD): <paramref name="winter"/>'s own repeats a
        /// metre, on the unit <paramref name="m"/> has. As it was, whatever the rows say about m.</summary>
        public static float EarthRepeat(Material m, Material winter)
        {
            float tri = m.HasProperty(TriId) ? m.GetFloat(TriId) : 0f;
            if (tri <= 0f) return 1f / 4.33f * (Has(winter, 'k') && Leaves(winter.mainTexture) ? K : 1f);
            if (Has(m, 's')) tri /= Mathf.Max(m.mainTextureScale.x, 0.01f);
            return tri * Mathf.Max(winter.mainTextureScale.x, 1f);
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Hook()
        {
            SceneManager.sceneLoaded -= Loaded;
            SceneManager.sceneLoaded += Loaded;
        }

        static void Loaded(Scene s, LoadSceneMode mode) { StageStretch(); if (steep || small) Apply(); }

        /// <summary>(stretch-1231; the owner's slides 11 and 12, "Texture stretching should never happen") What the check over all mountain
        /// stages found drawn out by its own uv: the piers of every bridge (one picture a side, whatever the height) and a town's curb
        /// stones by the metre; the far ground's steep faces from the side, as the near ground's.</summary>
        public static void StageStretch()
        {
            if (Application.isMobilePlatform) return;
            foreach (var m in Resources.FindObjectsOfTypeAll<Material>())
            {
                if (m == null || !m.HasProperty(TriId) || m.GetFloat(TriId) != 0f) continue;
                if (m.name.EndsWith("_Pier", System.StringComparison.Ordinal) || m.name.EndsWith("_Deck", System.StringComparison.Ordinal) || m.name.EndsWith("WideCurb", System.StringComparison.Ordinal)) m.SetFloat(TriId, -0.25f);
                else if (m.name.Contains("_GroundFar") && !m.name.Contains("Snow")) m.SetFloat(TriId, 1f / 13f);
            }
        }

        public static void Apply()
        {
            if (Application.isMobilePlatform) return;
            int n = 0;
            foreach (var m in Resources.FindObjectsOfTypeAll<Material>())
            {
                if (!Ground(m)) continue;
                bool s = Has(m, 's'), k = Has(m, 'k');
                if (s == steep && k == small) continue;
                if (s) Tri(m, false);          // (the side planes hold the repeat: taken off before it changes, put on after)
                if (k != small) Size(m, small ? K : 1f / K);
                if (steep) Tri(m, true);
                m.SetOverrideTag(Tag, (steep ? "s" : "") + (small ? "k" : ""));
                n++;
            }
            if (n > 0) Debug.Log($"[LeafSize] {n} ground materials: steep faces {(steep ? "as the flat" : "OLD")}, leaves {(small ? "true size" : "OLD")}");
        }

        static void Tri(Material m, bool on)
        {
            float t = m.GetFloat(TriId), r = Mathf.Max(m.mainTextureScale.x, 0.01f);
            if (t > 0f) m.SetFloat(TriId, on ? t * r : t / r);
        }

        static void Size(Material m, float by)
        {
            if (Leaves(m.mainTexture)) m.mainTextureScale *= by;
            if (m.HasProperty(BlendTexId) && Leaves(m.GetTexture(BlendTexId))) { var p = m.GetVector(BlendId); p.x *= by; m.SetVector(BlendId, p); }
            if (m.HasProperty(EarthTexId) && Leaves(m.GetTexture(EarthTexId))) m.SetFloat(EarthId, m.GetFloat(EarthId) * by);
        }
    }
}
