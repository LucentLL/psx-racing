using UnityEngine;
using UnityEngine.SceneManagement;

namespace PSXRacing
{
    /// <summary>
    /// (skybake-1223) THE GROUND'S SHARE OF THE SKY (LAB "groundsky", World; PSX_GROUNDSKY=0/1).
    /// A stage build measures how much of the sky every vertex of the ground sees, past the trees, the rock and the land
    /// (PSXRacingBuilder.BakedLight.cs), and the sky's light is scaled by it. From PC130 to PC138 the ground, the verge and the
    /// side roads went without: one kind of mesh was never measured, and that keeps a whole material plain. A stage built since
    /// has it again; OLD leaves the value unused. The rock's own share is not touched by the row.
    /// </summary>
    public static class GroundSky
    {
        public const bool Default = true;
        const string Env = "PSX_GROUNDSKY";
        static bool on = Read();
        static bool Read() { var v = System.Environment.GetEnvironmentVariable(Env); return string.IsNullOrEmpty(v) ? Default : v != "0"; }

        public static bool On { get => on; [UnityEngine.Scripting.Preserve] set { if (on == value) return; on = value; Apply(); } }

        static readonly int OffId = Shader.PropertyToID("_SkyShareOff");

        /// <summary>The ground and the verge (every season's copy), and the side roads.</summary>
        static bool Mine(Material m) => m != null && m.HasProperty(OffId) && m.IsKeywordEnabled("PSX_SKYVIS")
            && (m.name.Contains("_Ground") || m.name.Contains("_RoadEdge") || m.name.Contains("_Side"));

        static string built;
        static bool looked;

        /// <summary>null, or why the row can do nothing here (LAB).</summary>
        public static string Built
        {
            get
            {
                if (looked) return built;
                looked = true; built = "NOT BAKED";
                foreach (var m in Resources.FindObjectsOfTypeAll<Material>()) if (Mine(m)) { built = null; break; }
                return built;
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Hook()
        {
            SceneManager.sceneLoaded -= Loaded;
            SceneManager.sceneLoaded += Loaded;
        }

        static void Loaded(Scene s, LoadSceneMode m) { looked = false; if (!on) Apply(); }

        public static void Apply()
        {
            float want = on ? 0f : 1f; int n = 0;
            foreach (var m in Resources.FindObjectsOfTypeAll<Material>())
                if (Mine(m) && m.GetFloat(OffId) != want) { m.SetFloat(OffId, want); n++; }
            if (n > 0) Debug.Log($"[GroundSky] {n} ground materials {(on ? "with their baked sky" : "without their baked sky")}");
        }
    }
}
