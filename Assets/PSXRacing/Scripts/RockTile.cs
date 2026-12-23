using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace PSXRacing
{
    /// <summary>
    /// (rocktile-1222) THE ROCK OF THE ROAD CUTS AS A TILE (LAB "rocktile", World; PSX_ROCKTILE=1).
    /// Every PSX_ROCKFACE material (the thirteen stages' cuts, the Little Switzerland tunnel's rock, hill, boulders and
    /// portal stone) repeats _RockTex in world space. That texture was the Meadow pack's cliff SCAN: the unwrapped sheet of a
    /// model, a fifth of it the fans of stretched colour that pad its islands, and they lay on the cuts with the stone.
    /// NEW: the Mountain pack's "T_Flat_rock_01_tiled" (layered grey-brown stone, seamless on both axes), its layers dipping
    /// one way along the road, at two sizes laid in patches into each other (PSXLit.shader, PSX_ROCKFACE, _RockTile).
    /// Both live under Resources (tools\\store-assets.ps1, "Mountain Environment"); not staged: the row says so and the rock
    /// stays as it was. The materials are swapped in place when a scene loads and at each flip; a season's or the snow's copy
    /// of one is found the same way. The cliff MODELS (NM_meadow_*) wear the scan by their own UVs, which is right: not touched.
    /// </summary>
    public static class RockTile
    {
        public const bool Default = false;   // (ON once the game's own pictures of a PC138 candidate show it)
        const string Env = "PSX_ROCKTILE", Res = "RockTile/T_Flat_rock_01_tiled_";
        static bool on = Read();
        static bool Read() { var v = System.Environment.GetEnvironmentVariable(Env); return string.IsNullOrEmpty(v) ? Default : v != "0"; }

        public static bool On { get => on; [UnityEngine.Scripting.Preserve] set { if (on == value) return; on = value; Apply(); } }

        static readonly int TexId = Shader.PropertyToID("_RockTex"), NrmId = Shader.PropertyToID("_RockNrm"), TileId = Shader.PropertyToID("_RockTile");
        static Texture2D col, nrm;
        static bool tried;
        static readonly Dictionary<Material, (Texture c, Texture n)> was = new Dictionary<Material, (Texture, Texture)>();
        static Texture oldC, oldN;   // (a copy made of a material while it wore the tile has no OLD of its own: every one of them is this scan)

        /// <summary>null, or why the row can do nothing (LAB).</summary>
        public static string Built => Ensure() ? null : "NOT STAGED";

        static bool Ensure()
        {
            if (tried) return col != null && nrm != null;
            tried = true;
            if (Application.isMobilePlatform) return false;   // (the phone draws no PSX_ROCKFACE)
            col = Resources.Load<Texture2D>(Res + "BC");
            nrm = Resources.Load<Texture2D>(Res + "N");
            bool ok = col != null && nrm != null;
            Debug.Log(ok ? $"[RockTile] the rock tile is in ({col.width} px, normal {nrm.width} px)"
                         : "[RockTile] not staged (tools\\store-assets.ps1 -Only \"Mountain Environment\"): the rock as before");
            return ok;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Hook()
        {
            SceneManager.sceneLoaded -= Loaded;
            SceneManager.sceneLoaded += Loaded;
        }

        static void Loaded(Scene s, LoadSceneMode m) { if (on) Apply(); }

        /// <summary>Every rock-face material in memory on the tile, or back on the scan. Also called by the season's dresser.</summary>
        public static void Apply()
        {
            bool want = on && Ensure();
            int n = 0;
            foreach (var m in Resources.FindObjectsOfTypeAll<Material>())
            {
                if (m == null || !m.HasProperty(TileId) || !m.IsKeywordEnabled("PSX_ROCKFACE")) continue;
                bool now = m.GetFloat(TileId) > 0.5f;
                if (want == now) continue;
                if (want)
                {
                    var c = m.GetTexture(TexId); var b = m.GetTexture(NrmId);
                    was[m] = (c, b); oldC = c; oldN = b;
                    m.SetTexture(TexId, col); m.SetTexture(NrmId, nrm);
                }
                else
                {
                    if (!was.TryGetValue(m, out var o)) o = (oldC, oldN);
                    if (o.c == null || o.n == null) continue;
                    m.SetTexture(TexId, o.c); m.SetTexture(NrmId, o.n);
                }
                m.SetFloat(TileId, want ? 1f : 0f);
                n++;
            }
            if (n > 0) Debug.Log($"[RockTile] {n} rock materials {(want ? "on the tile" : "back on the scan")}");
        }
    }
}
