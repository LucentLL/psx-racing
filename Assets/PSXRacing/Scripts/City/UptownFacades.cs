using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.City
{
    /// <summary>
    /// THE UPTOWN WALLS (uptown-1224; look and art by Codex, "Uptown Drive R2"). Nine towers and the buildings round them in wall
    /// materials of their own, rooms and lobbies lit unevenly, and street lamps that differ from each other.
    ///
    /// BAKED (PSX_CITY_UPTOWNR2=0: the tiles as they were, bit for bit): each wall's building number, written into the wall descriptor
    /// the facades already carry (<see cref="Fac"/>), the ribs, slabs and copings (CityMeshes.UptownTrim.cs), and a base with a plinth,
    /// piers, high windows and wall lamps where a street wall was blank stone (CityMeshes.UptownBase.cs).
    /// LIVE (LAB "UPTOWN LOOK", PSX_UPTOWNR2): the materials, windows and ribs by <c>_UptownOn</c> (0 off, 1 Enhanced, 2 HD) in PSX/Lit,
    /// the lamps by <c>_UptownLamps</c> in PSXLampSplat.
    ///
    /// The three HD arrays and the Enhanced one are heavy and not in the repository: tools/uptown-kit.ps1 stages them into
    /// Resources/UptownR2 (PC only). Without them the walls draw as before.
    /// </summary>
    public static class UptownFacades
    {
        public const string Env = "PSX_UPTOWNR2", BakeEnv = "PSX_CITY_UPTOWNR2";
        /// <summary>LAB "UPTOWN LOOK": the look, live.</summary>
        public static bool Look = System.Environment.GetEnvironmentVariable(Env) != "0";
        /// <summary>The baked half: a bake setting (not readonly: the pictures build both).</summary>
        public static bool Baked = System.Environment.GetEnvironmentVariable(BakeEnv) != "0";

        /// <summary>The baked half's lobby fronts (PSX_CITY_UPTOWNSTONE=0: as the first round had them): paler stone, piers 1.0 m wide, openings 1.7 m deep.</summary>
        public static bool Stone = System.Environment.GetEnvironmentVariable("PSX_CITY_UPTOWNSTONE") != "0";

        /// <summary>The towers with a wall design of their own; rows above are the neighbours'.</summary>
        public const int Towers = 9;
        const int RowCode = 4096;     // over the wall codes 0..2305 (whole numbers, exact in the descriptor's floats)
        const float RowStoreys = 128f;  // over a wall top in storeys
        const int Slices = 22, Sectors = 8;
        static readonly Vector2 Centre = new Vector2(-2400f, 4650f);
        const float ReachM = 1250f;

        /// <summary>The tower a building is (1..9), 0 none. By landmark number; the eighth has none and is known by its place and height.</summary>
        public static int Tower(CityMap.Footprint building)
        {
            switch (building.landmark)
            {
                case 1: return 1;    // the spired crown tower
                case 2: return 2;    // the open-frame tower
                case 3: return 3;    // the silver crown tower
                case 15: return 4;   // a glass slab
                case 16: return 5;   // a glass tower with a slanted top
                case 4: return 6;    // the rose granite tower
                case 9: return 7;    // the tall apartment tower with balconies
                case 10: return 9;   // the ribbed slab on the square
            }
            return building.landmark == 0 && building.h > 166f && building.h < 174f &&
                   (building.centre - new Vector2(-3128f, 3885f)).sqrMagnitude < 18f * 18f ? 8 : 0;
        }

        // One row per building, shared by all its parts; read by the mesh workers, never changed once made, and the same whatever tile
        // is built first.
        sealed class Table
        {
            internal readonly CityMap map;
            internal readonly List<CityMap.Footprint> hosts = new List<CityMap.Footprint>();
            internal readonly Dictionary<CityMap.Footprint, int> rows = new Dictionary<CityMap.Footprint, int>();
            internal Table(CityMap m)
            {
                map = m;
                for (int i = 0; i <= Towers; i++) hosts.Add(null);
                foreach (var f in m.footprints)
                {
                    if (f.part && f.outline >= 0 || f.landmark == 14) continue;   // (14: the stadium, all stands)
                    int row = Tower(f);
                    if (row == 0)
                    {
                        if (f.h < 5f || (f.centre - Centre).sqrMagnitude > ReachM * ReachM) continue;
                        row = hosts.Count;
                        hosts.Add(f);
                    }
                    else hosts[row] = f;
                    rows[f] = row;
                }
            }
        }
        static volatile Table table;
        static readonly object gate = new object();
        static Table For(CityMap map)
        {
            var t = table;
            if (t != null && t.map == map) return t;
            lock (gate)
            {
                if (table == null || table.map != map) table = new Table(map);
                return table;
            }
        }

        /// <summary>A building's row for its walls; 0 outside Uptown, on a phone and with the baked half off.</summary>
        public static int Host(CityMap map, CityMap.Footprint building)
        {
#if UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN
            return Baked && For(map).rows.TryGetValue(building, out int row) ? row : 0;
#else
            return 0;
#endif
        }

        /// <summary>UV1 of a wall corner with its building's row in it: a tower's in the code, a neighbour's in the wall top. The solid
        /// strip (column 7) and metal keep the plain descriptor.</summary>
        public static Vector4 Fac(float s, float e, float top, float code, Color32 tint, int row)
        {
            int col = (tint.a >> 5) + 8 * (tint.r & 1);
            if (col == 7 || (tint.a & CityMeshes.FacadeMetalBit) != 0) return new Vector4(s, e, top, code);
            return row > Towers ? new Vector4(s, e, top + row * RowStoreys, code + (Towers + 1) * RowCode)
                                : new Vector4(s, e, top, code + row * RowCode);
        }

        // ---- the live half -------------------------------------------------------------------------------------------------
        static readonly int OnId = Shader.PropertyToID("_UptownOn"), LampsId = Shader.PropertyToID("_UptownLamps"), MassId = Shader.PropertyToID("_UptownMass"),
            ColourId = Shader.PropertyToID("_UptownColour"), NormalId = Shader.PropertyToID("_UptownNormal"), SurfaceId = Shader.PropertyToID("_UptownSurface");
        const string Folder = "UptownR2/";
        static int tier;                    // what is loaded or loading: 0 nothing, 1 Enhanced, 2 HD
        static ResourceRequest[] asked;
        static readonly Texture2DArray[] arrays = new Texture2DArray[3];
        static Texture2D mass;
        static Table massFor;
        static bool missing;

        /// <summary>The lamps' half of the look is on (StreetLights.Night3: the field is drawn again when this changes).</summary>
        public static bool Lamps { get; private set; }
        /// <summary>The arrays are being read: the loading screen waits for them.</summary>
        public static bool Loading => asked != null;
        /// <summary>What draws now: 0 the old walls, 1 Enhanced, 2 HD.</summary>
        public static int Tier => Mathf.RoundToInt(Shader.GetGlobalFloat(OnId));

        /// <summary>Uptown as PSX/Lit's stone bases know it: 1250 m round (-2400, 4650).</summary>
        public static bool Near(Vector3 at) => (new Vector2(at.x, at.z) - new Vector2(-2400f, 4650f)).sqrMagnitude < 1562500f;

        /// <summary>The look as the settings want it: at the city's load, every frame of it, and after the LAB row.</summary>
        public static void Sync()
        {
#if UNITY_STANDALONE_WIN || UNITY_EDITOR_WIN
            var map = CityMap.Loaded;
            bool pc = map != null && PlatformProfile.PC && TexturePrefs.Enhanced;
            bool lamps = Look && pc;
            if (lamps != Lamps) { Lamps = lamps; Shader.SetGlobalFloat(LampsId, lamps ? 1f : 0f); }
            var api = SystemInfo.graphicsDeviceType;
            int want = !pc || !SystemInfo.supports2DArrayTextures || api != UnityEngine.Rendering.GraphicsDeviceType.Direct3D11 && api != UnityEngine.Rendering.GraphicsDeviceType.Direct3D12
                ? 0 : TextureHD.Want ? 2 : 1;
            // (switched off in LAB the arrays stay, so that it comes back at once; never on: never read)
            if (want != tier && (want == 0 || Look)) { Release(); tier = want; if (want > 0) Ask(want == 2); }
            if (asked != null && System.Array.TrueForAll(asked, r => r.isDone)) { for (int i = 0; i < asked.Length; i++) arrays[i] = asked[i].asset as Texture2DArray; asked = null; Bind(); }
            bool ready = Look && tier > 0 && asked == null && arrays[0] != null && !missing;
            if (ready && (mass == null || massFor == null || massFor.map != map)) Massing(For(map));
            int now = ready ? tier : 0;
            if (now != Tier) Shader.SetGlobalFloat(OnId, now);
#endif
        }

        static void Ask(bool hd)
        {
            var names = hd ? new[] { "Colour", "Normal", "Surface" } : new[] { "Enhanced" };
            missing = false;
            if (Application.isPlaying)
            {
                asked = new ResourceRequest[names.Length];
                for (int i = 0; i < names.Length; i++) asked[i] = Resources.LoadAsync<Texture2DArray>(Folder + names[i]);
                return;
            }
            for (int i = 0; i < names.Length; i++) arrays[i] = Resources.Load<Texture2DArray>(Folder + names[i]);
            Bind();
        }

        static void Bind()
        {
            bool hd = tier == 2;
            int w = hd ? 1024 : 256;
            for (int i = 0; i < (hd ? 3 : 1); i++)
                if (arrays[i] == null || arrays[i].depth != Slices || arrays[i].width != w || arrays[i].height != 2 * w) missing = true;
            if (missing) { Debug.LogWarning("UPTOWN LOOK: the wall arrays are not in this build (tools/uptown-kit.ps1): the old walls draw"); return; }
            Shader.SetGlobalTexture(ColourId, arrays[0]);
            if (!hd) return;
            Shader.SetGlobalTexture(NormalId, arrays[1]);
            Shader.SetGlobalTexture(SurfaceId, arrays[2]);
        }

        static void Release()
        {
            Shader.SetGlobalFloat(OnId, 0f);
            asked = null;
            for (int i = 0; i < arrays.Length; i++)
            {
                if (arrays[i] != null && Application.isPlaying) Resources.UnloadAsset(arrays[i]);
                arrays[i] = null;
            }
            tier = 0; missing = false;
        }

        /// <summary>What a building's glass can mirror: in each of eight directions the neighbour that fills most of the view, its place,
        /// height, axis and half sizes (two texels each; empty: zero).</summary>
        static void Massing(Table t)
        {
            var data = new Color[t.hosts.Count * Sectors * 2];
            var score = new float[Sectors];
            for (int i = 1; i < t.hosts.Count; i++)
            {
                var h = t.hosts[i];
                if (h == null) continue;
                System.Array.Clear(score, 0, Sectors);
                foreach (var f in t.hosts)
                {
                    if (f == null || f == h || f.h < 9f || f.hu < 4f || f.hv < 3f) continue;
                    var v = f.centre - h.centre;
                    float r = v.sqrMagnitude;
                    if (r < 23f * 23f || r > 320f * 320f) continue;
                    int k = (Mathf.RoundToInt(Mathf.Atan2(v.y, v.x) * (Sectors / (2f * Mathf.PI))) + Sectors) % Sectors;
                    float s = Mathf.Min(42f, Mathf.Sqrt(f.hu * f.hv)) * Mathf.Min(f.h, 190f) / r;
                    if (s <= score[k]) continue;
                    score[k] = s;
                    int at = (i * Sectors + k) * 2;
                    data[at] = new Color(f.centre.x, f.centre.y, f.h, 0f);
                    data[at + 1] = new Color(f.u.x, f.u.y, f.hu, f.hv);
                }
            }
            if (mass != null) { if (Application.isPlaying) Object.Destroy(mass); else Object.DestroyImmediate(mass); }
            mass = new Texture2D(Sectors * 2, t.hosts.Count, TextureFormat.RGBAFloat, false, true)
            { name = "UptownMass", filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave };
            mass.SetPixels(data);
            mass.Apply(false, true);
            Shader.SetGlobalTexture(MassId, mass);
            massFor = t;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Reset()
        {
            table = null; massFor = null; asked = null; tier = 0; missing = false; Lamps = false;
            System.Array.Clear(arrays, 0, arrays.Length);
            Shader.SetGlobalFloat(OnId, 0f); Shader.SetGlobalFloat(LampsId, 0f);
            UnityEngine.SceneManagement.SceneManager.sceneLoaded -= Left;
            UnityEngine.SceneManagement.SceneManager.sceneLoaded += Left;
        }

        // a scene without the city: its arrays (180 MB of graphics memory in HD) go
        static void Left(UnityEngine.SceneManagement.Scene s, UnityEngine.SceneManagement.LoadSceneMode mode)
        {
            if (mode == UnityEngine.SceneManagement.LoadSceneMode.Single && tier != 0 && asked == null && Object.FindAnyObjectByType<CityWorld>() == null) Release();
        }
    }
}
