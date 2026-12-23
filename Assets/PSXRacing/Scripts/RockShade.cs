using UnityEngine;
using UnityEngine.SceneManagement;

namespace PSXRacing
{
    /// <summary>
    /// (rockshade-1223) THE ROAD CUTS' SECOND LIGHT (LAB "rockshade", World; PSX_ROCKSHADE=1).
    /// OLD: every facet of a cut's rock is lit by itself, and its baked share of the sky is the wrong way round on ledges and
    /// undersides: hard squares, some near black. NEW: the light goes by the rock's smoothed normal and a sky share measured from
    /// the cut round it; the shape, the stone and the sun's shadow are the same. Both lights lie in the mesh's vertex colour
    /// (PSXRacingBuilder.RockShade.cs), so the row flips live. A stage baked without the second one keeps the first: LAB says so.
    /// </summary>
    public static class RockShade
    {
        public const bool Default = true;    // (12-23: NC 226A, noon and dusk, same moment: the black squares fade, the ledges stay light)
        const string Env = "PSX_ROCKSHADE";
        static bool on = Read();
        static bool Read() { var v = System.Environment.GetEnvironmentVariable(Env); return string.IsNullOrEmpty(v) ? Default : v != "0"; }

        public static bool On { get => on; [UnityEngine.Scripting.Preserve] set { if (on == value) return; on = value; Apply(); } }

        static readonly int ShadeId = Shader.PropertyToID("_RockShade");
        static string built;
        static bool looked;

        /// <summary>Does a cut's vertex colour hold the second light? (a byte of alpha under 253; the mesh also keeps corners that
        /// no triangle uses, and those stay at 255, the very first one mostly)</summary>
        public static bool Measured(Color32[] c)
        {
            for (int i = 0; i < c.Length; i++) if (c[i].a < 253) return true;
            return false;
        }

        /// <summary>null, or why the row can do nothing here (LAB).</summary>
        public static string Built { get { if (!looked) Look(); return built; } }

        /// <summary>Does the loaded stage's rock carry the second light? (its first cut with a colour answers for all)</summary>
        static void Look()
        {
            looked = true; built = null;
            foreach (var mf in Object.FindObjectsByType<MeshFilter>(FindObjectsInactive.Exclude))
            {
                var m = mf.sharedMesh;
                if (m == null || m.vertexCount == 0 || !m.isReadable || m.name.IndexOf("_StageBank", System.StringComparison.Ordinal) < 0 || m.name.Contains("Lip")) continue;
                var c = m.colors32;
                if (c == null || c.Length == 0) continue;
                built = Measured(c) ? null : "NOT BAKED";
                return;
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Hook()
        {
            SceneManager.sceneLoaded -= Loaded;
            SceneManager.sceneLoaded += Loaded;
        }

        static void Loaded(Scene s, LoadSceneMode m) { looked = false; if (on) Apply(); }

        /// <summary>Every rock-face material in memory; a season's or the snow's copy of one is found the same way.</summary>
        public static void Apply()
        {
            float want = on && !Application.isMobilePlatform ? 1f : 0f;
            int n = 0;
            foreach (var m in Resources.FindObjectsOfTypeAll<Material>())
            {
                if (m == null || !m.HasProperty(ShadeId) || !m.IsKeywordEnabled("PSX_ROCKFACE") || m.GetFloat(ShadeId) == want) continue;
                m.SetFloat(ShadeId, want);
                n++;
            }
            if (n > 0) Debug.Log($"[RockShade] {n} rock materials {(want > 0f ? "on the second light" : "back on the facets' own")}");
        }
    }
}
