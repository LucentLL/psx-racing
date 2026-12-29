using System.Collections.Generic;
using UnityEngine;
using PSXRacing.City;

namespace PSXRacing
{
    /// <summary>
    /// WHO WEARS THE UPTOWN LOOK (uptown-1224). Every building in the city shares one facade material; the look (City/UptownFacades.cs,
    /// UptownDistrict.cginc) is a compiled variant of PSX/Lit, <see cref="Keyword"/>, and only a copy of that material carries it. This
    /// puts the copy on the buildings of Uptown's tiles while the look is on and the city's own material back when it goes off, so
    /// everything else, and Uptown itself with the look off, runs the plain shader.
    ///
    /// It stands outside Scripts/City on purpose: the baked tiles' number is made from the files there. A tile is dressed in the frame
    /// it stands up, before that frame is drawn (LateUpdate; CityWorld stands tiles up in Update).
    ///
    /// THE FAR COPIES wear it too (CitySkyline's towers, CityProxies' lower buildings): the tile's own builder makes them, so every wall
    /// says there which building it is, and a tower that changed its look the moment its tile took over would be a pop. They have materials
    /// of their own; only the first of their three draws has a color, and the lower buildings of the whole city are one mesh, so that one
    /// wears it only while Uptown can be in it.
    ///
    /// WITH THE LOOK COME (uptown4 12-29, Codex's Charlotte_PC146_Uptown_R4, HD tier) the towers' modelled profiles (UptownProfiles.cs) and
    /// Charlotte's night air (CharlotteAir.cs); both are ticked from here, and neither leaves anything behind when the look goes off.
    /// </summary>
    public sealed class UptownWear : MonoBehaviour
    {
        public const string Keyword = "PSX_UPTOWN_LOOK";
        // (UptownFacades.Centre and ReachM, UptownDistrict's circle in PSX/Lit: the three belong together)
        static readonly Vector2 Centre = new Vector2(-2400f, 4650f);
        const float ReachM = 1250f;
        const string TileName = "Tile_", WallsName = "Buildings";
        // (CityProxies: a chunk leaves the mesh 400 m past the radius, and is 512 m wide)
        static float FarReachM => ReachM + CityProxies.RadiusM + 400f + 1.5f * CityProxies.ChunkM;
        static readonly int DrawId = Shader.PropertyToID("_SkylinePass");
        static readonly List<Material> slots = new List<Material>(8);

        static readonly Dictionary<Material, Material> copyOf = new Dictionary<Material, Material>(), plainOf = new Dictionary<Material, Material>();
        static readonly Dictionary<Material, int> stateOf = new Dictionary<Material, int>();   // the plain material as it was when its copy was last made alike

        CityWorld world; bool worn, full; int tiles, frame; EntityId lastTile;
        readonly HashSet<EntityId> known = new HashSet<EntityId>();
        readonly List<Transform> towers = new List<Transform>();   // Uptown's tiles whose profiles are still to be looked for
        static readonly int AllColsId = Shader.PropertyToID("_UptownAllCols"), R4Id = Shader.PropertyToID("_UptownR4"), LampsId = Shader.PropertyToID("_UptownLamps"), ColourId = Shader.PropertyToID("_UptownColour");

#if UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Begin()
        {
            if (!PlatformProfile.PC) return;
            var go = new GameObject("UptownWear") { hideFlags = HideFlags.HideAndDontSave };
            DontDestroyOnLoad(go); go.AddComponent<UptownWear>();
        }
#endif

        void LateUpdate()
        {
            var w = CityWorld.Active;
            if (w == null) { if (tiles != 0 || known.Count > 0) { known.Clear(); towers.Clear(); tiles = 0; lastTile = default; world = null; Forget(); } CharlotteAir.Tick(null, null); return; }
            bool on = UptownFacades.Tier > 0, hd = UptownFacades.Tier == 2; var cam = Camera.main;
            // the copy exists as soon as the look is coming: the loading screen compiles what is in memory (CityShaderWarm)
            if (on || UptownFacades.Loading) { var kit = CityKit.Get(); int slot = (int)CityMeshes.Slot.FacadeGlass; if (kit != null && kit.slots != null && slot < kit.slots.Length) Copy(kit.slots[slot]); }
            if (on && ++frame % 30 == 0) Alike();
            Say(); DressFar(w, on, cam);
            Tiles(w, on, hd);
            // one tile's profiles a frame (it fades in over many)
            while (hd && towers.Count > 0) { var t = towers[towers.Count - 1]; towers.RemoveAt(towers.Count - 1); if (t != null && UptownProfiles.Put(t, WallsOf(t))) break; }
            UptownFarProfiles.Tick(w, hd, cam);
            CharlotteAir.Tick(w, cam);
        }

        void Tiles(CityWorld w, bool on, bool hd)
        {
            var root = w.transform; int n = root.childCount; EntityId last = n > 0 ? root.GetChild(n - 1).GetEntityId() : default;
            if (w == world && on == worn && hd == full && n == tiles && last == lastTile) return;
            if (w != world || on != worn || hd != full || known.Count > 4096) { known.Clear(); towers.Clear(); }
            world = w; worn = on; full = hd; tiles = n; lastTile = last;
            for (int i = 0; i < n; i++)
            {
                var t = root.GetChild(i); if (!known.Add(t.GetEntityId()) || !Dress(t, on)) continue;
                if (hd) towers.Add(t); else UptownProfiles.Drop(t);
            }
        }

        /// <summary>What the wall shader must know of the settings: whose buildings wear the building columns, and whether this build's wall
        /// arrays carry R4's four (tools/uptown_kit_r4.py marks them in a setting no array of ours uses; an older kit keeps today's walls).</summary>
        static void Say()
        {
            float all = TextureHD.BuildingsHD ? 1f : 0f; if (Shader.GetGlobalFloat(AllColsId) != all) Shader.SetGlobalFloat(AllColsId, all);
            // (the star round a wall lantern is a lamp's, so it goes by the night air's row: UptownFacades sets it with the walls)
            float lamps = UptownFacades.Lamps && CharlotteAir.Wanted ? 1f : 0f; if (Shader.GetGlobalFloat(LampsId) != lamps) Shader.SetGlobalFloat(LampsId, lamps);
            var c = UptownFacades.Tier == 2 ? Shader.GetGlobalTexture(ColourId) : null; float r4 = c != null && c.wrapModeW == TextureWrapMode.Clamp ? 1f : 0f;
            if (Shader.GetGlobalFloat(R4Id) != r4) Shader.SetGlobalFloat(R4Id, r4);
        }
        static MeshRenderer WallsOf(Transform tile) { var walls = tile.Find(WallsName); return walls != null ? walls.GetComponent<MeshRenderer>() : null; }

        /// <summary>One tile of the city: its walls in the look's material, or back in the city's own. True when it stands in Uptown.</summary>
        public static bool Dress(Transform tile, bool on)
        {
            if (!tile.name.StartsWith(TileName, System.StringComparison.Ordinal)) return false;
            var r = WallsOf(tile);
            if (r == null) return false;
            var b = r.bounds;
            if (b.SqrDistance(new Vector3(Centre.x, b.center.y, Centre.y)) > ReachM * ReachM) return false;
            var mats = r.sharedMaterials; bool changed = false;
            for (int i = 0; i < mats.Length; i++)
            {
                var want = on ? Copy(mats[i]) : mats[i] != null && plainOf.TryGetValue(mats[i], out var p) ? p : mats[i];
                if (want == mats[i]) continue;
                mats[i] = want; changed = true;
            }
            if (changed) r.sharedMaterials = mats;
            return true;
        }

        /// <summary>The city's far copies in the look, or out of it. Every frame: a far material is made when its first building comes into range.</summary>
        public static void DressFar(CityWorld city, bool on, Camera cam)
        {
            bool near = true;
            if (cam != null) { var p = cam.transform.position; near = (new Vector2(p.x, p.z) - Centre).sqrMagnitude < FarReachM * FarReachM; }
            if (city.Skyline != null) Far(city.Skyline.transform, on);
            if (city.Proxies != null && city.Proxies.transform.childCount > 0) Far(city.Proxies.transform.GetChild(0), on && near);
        }

        static void Far(Transform draw, bool on)
        {
            if (!draw.TryGetComponent<MeshRenderer>(out var r)) return;
            r.GetSharedMaterials(slots);
            foreach (var m in slots)
            {
                if (m == null || !m.IsKeywordEnabled("PSX_FACADE") || m.GetFloat(DrawId) > 1.5f) continue;
                if (on) TextureHD.LookColumns(m, true);   // (every frame: LAB "bldgmat" and the texture tier write these too)
                if (m.IsKeywordEnabled(Keyword) == on) continue;
                if (on) { m.DisableKeyword(CharlotteAir.Keyword); m.EnableKeyword(Keyword); } else { m.DisableKeyword(Keyword); TextureHD.LookColumns(m, false); }
            }
            slots.Clear();
        }

        /// <summary>Every tile under the city, and its far copies (the picture tools, where nothing ticks). Returns Uptown's.</summary>
        public static int DressAll(Transform city, bool on)
        {
            var cam = Camera.main; bool hd = on && UptownFacades.Tier == 2;
            if (city.TryGetComponent<CityWorld>(out var w)) DressFar(w, on, null); else w = null;
            Say(); Alike(); int n = 0;
            for (int i = 0; i < city.childCount; i++) { var t = city.GetChild(i); if (!Dress(t, on)) continue; n++; if (hd) UptownProfiles.Put(t, WallsOf(t)); else UptownProfiles.Drop(t); }
            if (w != null) { UptownFarProfiles.Tick(w, hd, cam); CharlotteAir.Tick(w, cam); }
            return n;
        }

        /// <summary>The copies in memory (the cost tool puts another shader file on them).</summary>
        public static IEnumerable<Material> Copies => copyOf.Values;

        static Material Copy(Material m)
        {
            if (m == null || plainOf.ContainsKey(m) || !m.IsKeywordEnabled("PSX_FACADE")) return m;
            if (copyOf.TryGetValue(m, out var c) && c != null) return c;
            c = new Material(m) { name = m.name + " (Uptown)", hideFlags = HideFlags.HideAndDontSave };
            Look(c);
            copyOf[m] = c; plainOf[c] = m; stateOf[m] = m.ComputeCRC();
            return c;
        }

        /// <summary>The city's material changed (the texture tier, the night's windows, a LAB row): its copy with it.</summary>
        static void Alike()
        {
            foreach (var p in copyOf)
            {
                if (p.Key == null || p.Value == null) continue;
                int now = p.Key.ComputeCRC(); if (stateOf[p.Key] == now) { TextureHD.LookColumns(p.Value, true); continue; }
                p.Value.CopyPropertiesFromMaterial(p.Key); Look(p.Value);
                stateOf[p.Key] = now;
            }
        }

        /// <summary>A copy of the city's material becomes Uptown's: the variant (it has the night air in it: never the air's own keyword as well)
        /// and the building columns.</summary>
        static void Look(Material c) { c.DisableKeyword(CharlotteAir.Keyword); c.EnableKeyword(Keyword); TextureHD.LookColumns(c, true); }

        /// <summary>The city is gone, and its walls with it.</summary>
        static void Forget()
        {
            foreach (var c in copyOf.Values) if (c != null) { if (Application.isPlaying) Destroy(c); else DestroyImmediate(c); }
            copyOf.Clear(); plainOf.Clear(); stateOf.Clear();
        }
    }
}
