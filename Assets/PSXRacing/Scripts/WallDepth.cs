using System.Collections.Generic;
using PSXRacing.City;
using UnityEngine;

namespace PSXRacing
{
    /// <summary>
    /// THE CITY'S WALLS, DEPTH FIRST (uptown4 12-29; Resources/PSXWallDepth.shader). A tile's walls are one mesh in the order the houses were
    /// built, so in Uptown most screen pixels ran the wall's long pixel program for two or three houses that a nearer one then covered. Each
    /// standing tile gets a second renderer of the same mesh that writes depth alone, one queue earlier; the hidden walls (and the ground and
    /// trees behind them) are then thrown away by the card. Same picture: the depth lies a hair behind the wall itself.
    ///
    /// It has nothing to do with LAB "UPTOWN LOOK": it saves with the row off too. The PC profile only; PSX_WALLDEPTH=1: with it.
    /// Outside Scripts/City, so that no baked tile is made stale by it.
    /// </summary>
    public static class WallDepth
    {
        public const string ChildName = "WallDepth";
        /// <summary>LAB "walldepth", OFF, live. Off from the start: no tile has a second renderer. Turned off later: they stay, switched off, until
        /// their tile goes.</summary>
        public static bool On
        {
            get => on;
            set { if (on == value) return; on = value; var w = CityWorld.Active; if (on && w != null && PlatformProfile.PC) TileAll(w.transform); for (int i = all.Count - 1; i >= 0; i--) { if (all[i] == null) all.RemoveAt(i); else all[i].enabled = on; } }
        }
        static bool on = System.Environment.GetEnvironmentVariable("PSX_WALLDEPTH") == "1";   // (OFF until the pictures with and without it are compared)
        static readonly List<MeshRenderer> all = new List<MeshRenderer>();
        static Material depth, none;
        static readonly int CutoffId = Shader.PropertyToID("_Cutoff");
        /// <summary>For the tools: how many stand.</summary>
        public static int Tiles { get { int n = 0; foreach (var r in all) if (r != null) n++; return n; } }

        static bool Ready()
        {
            if (depth != null) return true;
            var s = Resources.Load<Shader>("PSXWallDepth"); if (s == null || !s.isSupported) return false;
            depth = new Material(s) { name = "WallDepth", hideFlags = HideFlags.HideAndDontSave };
            none = new Material(s) { name = "WallDepth (none)", hideFlags = HideFlags.HideAndDontSave }; none.SetFloat("_Fold", 1f);
            return true;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Hook()
        {
            CityWorld.TileBuilt -= OnTile; all.Clear();
            if (PlatformProfile.PC) CityWorld.TileBuilt += OnTile;
        }
        static void OnTile(CityWorld.TileTiming tt)
        {
            var w = CityWorld.Active; if (!on || w == null) return;
            var t = w.transform.Find("Tile_" + tt.tx + "_" + tt.tz); if (t != null) Tile(t);
        }

        /// <summary>One standing tile's depth draw, once.</summary>
        public static void Tile(Transform tile)
        {
            var g = tile.Find("Buildings"); if (g == null || tile.Find(ChildName) != null || !Ready()) return;
            if (!g.TryGetComponent<MeshFilter>(out var f) || !g.TryGetComponent<MeshRenderer>(out var walls) || f.sharedMesh == null) return;
            var from = walls.sharedMaterials; var to = new Material[from.Length]; bool any = false;
            // (a cutout's holes are not depth: left to its own draw)
            for (int i = 0; i < to.Length; i++) { bool solid = from[i] != null && from[i].renderQueue <= 2000 && (!from[i].HasProperty(CutoffId) || from[i].GetFloat(CutoffId) <= 0f); to[i] = solid ? depth : none; any |= solid; }
            if (!any) return;
            var go = new GameObject(ChildName) { layer = g.gameObject.layer, hideFlags = HideFlags.DontSave };
            go.transform.SetParent(tile, false);
            go.AddComponent<MeshFilter>().sharedMesh = f.sharedMesh;
            var r = go.AddComponent<MeshRenderer>(); r.sharedMaterials = to;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; r.receiveShadows = false;
            r.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off; r.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
            r.enabled = on; SunShadows.Exclude(go); all.Add(r);
            if (all.Count > 512) all.RemoveAll(x => x == null);
        }

        /// <summary>None stands any more (the cost tool's "without it").</summary>
        public static void Clear() { foreach (var r in all) if (r != null) { if (Application.isPlaying) Object.Destroy(r.gameObject); else Object.DestroyImmediate(r.gameObject); } all.Clear(); }

        /// <summary>Every tile under the city (the picture tools, where nothing ticks).</summary>
        public static void TileAll(Transform city) { for (int i = 0; i < city.childCount; i++) { var t = city.GetChild(i); if (t.name.StartsWith("Tile_", System.StringComparison.Ordinal)) Tile(t); } }
    }
}
