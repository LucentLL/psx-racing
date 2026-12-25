using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing.City
{
    /// <summary>
    /// THE FAR CITY (owner, 2026-10-24, an NFS 2015 night frame: "What can be
    /// done to make the city look this good? The city buildings look black and
    /// lit up from distance. Distant building lights are visible from a mile
    /// away"). The streamed world stops at the camera's 500 m far plane, and
    /// past it only uptown's tallest towers stood (CitySkyline): from 500 m to
    /// the horizon the night was black, and by day the land ended in sky. Four
    /// things now carry the city out to the horizon, drawn by the skyline's
    /// own rules (PSX/Lit's squeeze and OWN DEPTH, before the world):
    ///   * THE FAR LAND: the real ground (the DEM) with the real tree cover (the
    ///     canopy grid) standing on it, a <see cref="CellM"/> grid in 2 km
    ///     chunks out to <see cref="RadiusM"/>, in two colours MEASURED off the
    ///     city's own textures for today's dress (the trees' atlas, the
    ///     ground's grass) - no colour is made up here. Drawn only past the
    ///     squeeze's start (PSX/Lit _SkyFarLand), so never over the streamed
    ///     ground. It hides far lights and towers behind hills and woods where
    ///     the real ones are hidden.
    ///   * THE FAR LIGHTS: a dot for every street lamp the tiles stand
    ///     (CityMeshes.FarLampPlan: the same pitch, sides and pole height) and
    ///     for the lit windows of every building the skyline does not draw -
    ///     houses, shops, low offices - as PSX/Halo lights in the skyline's own
    ///     depth (_OwnDepth: hidden exactly by what stands in front of them),
    ///     never under a pixel, ONE draw.
    ///   * THE GLOW: the lit air over uptown, in the night sky only (PSX/Sky
    ///     CityGlow), so the towers stand black against it.
    ///   * THE EDGE: with all that behind it, the streamed world no longer fades
    ///     into the horizon colour at its edge; the band is pushed out past the
    ///     far plane (<see cref="EdgeStartShare"/>).
    /// In Fog weather none of it draws and TimeOfDay's band stands. The
    /// skyline's mid-rise tier (CitySkyline.MidMinM) stands the city's taller
    /// buildings on this land, by day and by night.
    /// </summary>
    public class CityFar : MonoBehaviour
    {
        // ---- the far land ----
        /// <summary>The far land's grid, metres.</summary>
        public const float CellM = 128f;
        const int ChunkCells = 16;
        /// <summary>A chunk of land (and of lights): 2,048 m.</summary>
        public const float ChunkM = CellM * ChunkCells;
        /// <summary>How far the far land reaches round the eye (a phone: less).</summary>
        public static float RadiusM => Application.isMobilePlatform ? 6000f : 9000f;
        /// <summary>A whole canopy cell stands this tall (Charlotte's willow
        /// oaks and pines are 15-22 m; CityTrees' cards); a cell of fraction f,
        /// f x <see cref="CanopyRise"/> of it, at most all of it.</summary>
        const float CanopyM = 18f, CanopyRise = 1.6f;
        /// <summary>The woods' share of a vertex's colour runs from nothing at
        /// this canopy to all of it at <see cref="WoodsFull"/>.</summary>
        const float WoodsFrom = 0.05f, WoodsFull = 0.40f;
        /// <summary>The land sits this far under the DEM: where it meets the
        /// streamed ground at the squeeze's start, the streamed ground wins.</summary>
        const float SinkM = 1.5f;
        /// <summary>A wood's top seen from afar is its own shade under its
        /// crowns, darker than one tree's card.</summary>
        const float CanopyShade = 0.80f;
        /// <summary>Of the far woods, the share that are pines (CityTrees: 45%
        /// past 4.5 km of uptown, willow oaks inside).</summary>
        const float PineShare = 0.45f, PineShareOld = 0.15f, OldCityM = 4500f;
        /// <summary>THE FAR ROADS (the first shots: I-77 ran into an olive
        /// wall at the far plane). Every road of this class or more is a
        /// ribbon on the far land, sampled every <see cref="RoadStepM"/>, in
        /// the asphalt's measured colour, <see cref="RoadLeadM"/> nearer in
        /// the skyline's own depth than the land round it; and the land within
        /// <see cref="CorridorM"/> of it comes down to it, its trees cleared,
        /// as a real road's corridor is.</summary>
        const int RoadMinCls = 3, CorridorMinCls = 4;
        /// (Round 2: a 96 m corridor left the land between two 128 m nodes
        /// standing over a road in a cut, hiding it; it is fully down to the
        /// road within <see cref="CorridorInner"/> of the corridor now.)
        const float RoadStepM = 64f, RoadLeadM = 40f, RoadSinkM = 0.3f, CorridorM = 160f, CorridorInner = 0.6f;

        // ---- the far trees ----
        /// <summary>THE FAR TREES (owner, 2026-10-25: "yes, far tree layer" -
        /// by day the far land read as a smooth mottled plain). Real tree cards
        /// - the city's own atlas in today's dress, CityTrees' species, sizes
        /// and two crossed cards - stand on the canopy grid past the streamed
        /// ring out to this far: at most one a <see cref="TreeCellM"/> cell,
        /// <see cref="TreeThin"/> of the near planting's density, never on a
        /// road or in a building. Past it the land's own crowns (PSX/Lit
        /// _FarBump) are the woods, fading in over the last
        /// <see cref="TreeHandoverShare"/> of it.</summary>
        public static float TreeRadiusM => Application.isMobilePlatform ? 1400f : 2200f;
        const float TreeCellM = 32f, TreeThin = 0.5f, TreeRoadClearM = 4f, TreeLotClearM = 1.5f, TreeSinkM = 0.3f, TreeHandoverShare = 0.2f, TreeStandScale = 1.2f;
        static readonly byte[] OakCells = { 8, 9, 10, 11 }, BroadCells = { 0, 1, 2, 4, 6, 8, 9, 10, 11 }, PineCells = { 12, 13, 14 };

        // ---- the far lights ----
        /// <summary>The far lights round the eye (a phone: fewer).</summary>
        public static float LightRadiusM => Application.isMobilePlatform ? 5000f : 8000f;
        /// <summary>A far light's least half-size, in SHARP's (480-line)
        /// pixels (PSX/Halo _MinPixels): a spark, never a sub-pixel.</summary>
        const float LightPx = 0.65f;
        /// <summary>Past this a far light's dot dims (PSX/Halo _FarFall).</summary>
        const float LightFallM = 3500f;
        /// <summary>A far light is this much nearer in depth (PSX/Halo
        /// _FarLead): it shows through its own block's solid 128 m canopy
        /// (the first shots: every lamp in a wooded street was hidden), never
        /// through a hill.</summary>
        const float LightLeadM = 120f;
        /// <summary>The share of windows lit: a house's, a frontage box's, an
        /// office storey's run (the first cut drew 124k windows city-wide).</summary>
        const float HouseLit = 0.22f, BoxLit = 0.20f, OfficeLit = 0.16f, ShopLit = 0.45f;
        /// <summary>THE CLOCK'S WINDOWS (the 1990s city, 2026-10-29): those
        /// shares are the LATE NIGHT's. A window dot is placed while its hash
        /// is under its share x the most its class ever shows - an office x
        /// <see cref="FarOfficeCap"/> (PSX/Halo FAR_OFFICE_CAP; the near
        /// facades go to 4.6x at dusk), a home x <see cref="HomeMax"/>, a shop
        /// x 1 - and carries its RANK (hash / share, x 1/4 in its colour's
        /// alpha) and its class (its mode): it shows while the hour's
        /// _PSXWinOccupancy is over its rank. The light table holds only the
        /// hour's own (<see cref="RebuildLights"/>), and rebuilds when the hour
        /// changes; PSX/Halo compares in between.</summary>
        public const float FarOfficeCap = 3f, HomeMax = 2.2f;
        const float ModeOffice = -0.75f, ModeHome = -0.70f, ModeShop = -0.80f, ModeBoxHome = -0.45f, ModeBoxShop = -0.55f, ModeLamp = -0.5f;
        /// <summary>Halo half-sizes, as multiples of NightGlow.HaloSize.</summary>
        const float LampSize = 0.35f, WindowSize = 0.15f;
        /// <summary>A residential street's posts: every other one is drawn
        /// (they are dim and mostly behind the trees), at this brightness.</summary>
        const float StreetLampGain = 0.70f, ArterialLampGain = 0.90f;
        const float StoreyM = 3.6f;
        /// <summary>The windows' colours, PSX/Lit's numbers (linear): a
        /// house's WIN_WARM, a shopfront's WIN_SHOP, and an office's TWO
        /// families (the 1990s city, 2026-10-29, the owner: "yellow and
        /// white/green were common colors for office lighting"; never blue):
        /// the vibrant incandescent gold FAC_WIN_GOLD (2026-10-26) and the
        /// fluorescent white-green FAC_WIN_TUBE measured on his photograph.
        /// A building is a yellow one, a tube one or mixed by storey stack -
        /// PSX/Lit's FLUO_* shares (<see cref="OfficeTube"/>).</summary>
        static readonly Color WinWarm = new Color(1.00f, 0.74f, 0.42f), WinOffice = new Color(1.00f, 0.58f, 0.09f), WinShop = new Color(1.00f, 0.80f, 0.48f);
        static readonly Color WinTube = new Color(0.87f, 0.95f, 0.67f);
        const float TubeBldgYellow = 0.25f, TubeBldgTube = 0.40f, TubeMixP = 0.70f;

        /// <summary>Whether footprint <paramref name="i"/>'s storey stack
        /// <paramref name="stack"/> is lit by tubes (a home never is).</summary>
        static bool OfficeTube(int i, int stack, bool home)
        {
            if (home) return false;
            float kind = Hash(i, 500);
            float p = kind < TubeBldgYellow ? 0.06f : kind < TubeBldgYellow + TubeBldgTube ? 0.94f : TubeMixP;
            return Hash(i, 600 + stack) < p;
        }

        // ---- the glow ----
        /// <summary>The lit city's radius round uptown, the height of the lit
        /// air over it (metres), its strength (linear, at full night) and
        /// colour: a warm grey, the lamps' bulbs in the haze. (The first cut,
        /// 3.5 km / 900 m / 0.045, lifted the whole sky from 17 to 35-48.)</summary>
        const float GlowRadiusM = 2000f, GlowAirM = 300f, GlowStrength = 0.035f, GlowWet = 1.4f;
        static readonly Color GlowColour = new Color(1.00f, 0.84f, 0.68f);

        // ---- the edge ----
        /// <summary>The streamed world's edge fade starts this share of the far
        /// plane out, and would end <see cref="EdgeEndMul"/> far planes out:
        /// nothing fades before the far plane cuts it, and the squeeze's start
        /// (PSX/Lit sA) lands 30 m inside the far plane.</summary>
        const float EdgeStartShare = 0.94f, EdgeEndMul = 3f;

        static readonly int GlowId = Shader.PropertyToID("_PSXCityGlow");
        static readonly int GlowColId = Shader.PropertyToID("_PSXCityGlowCol");
        static readonly int FarWorldId = Shader.PropertyToID("_PSXFarWorld");

        CityMap map;
        System.Func<CityMeshes.Slot, Material> matFor;
        PSXGlobals globals;

        sealed class LandChunk
        {
            public Vector3[] v;
            public Vector3[] n;
            public int[] tri;              // chunk-local triangles
            public Vector2[] uv;           // the look: x the woods' share, y the pines' (PSX/Lit THE FAR LAND'S LOOK)
            public Vector3[] rv;           // the far roads' quads in it, four corners each
        }
        readonly Dictionary<long, LandChunk> land = new Dictionary<long, LandChunk>();
        Mesh landMesh;
        MeshRenderer[] landR;
        /// <summary>Per draw: ground, woods, roads.</summary>
        Material[] landMats;
        const int LandLooks = 2;
        Material srcGround, srcTrees, srcRoad;
        /// <summary>The far roads' segments (edge, point) by 256 m cell, for the corridors.</summary>
        readonly Dictionary<long, List<Vector2Int>> roadCells = new Dictionary<long, List<Vector2Int>>();
        /// <summary>The far roads' quads by land chunk.</summary>
        readonly Dictionary<long, List<Vector3>> roadQuads = new Dictionary<long, List<Vector3>>();
        const float RoadCellM = 256f;
        long landAt = long.MinValue;
        float landRadius = -1f;

        struct FarTree { public Vector3 foot; public float h, w, yaw; public byte cell; }
        readonly Dictionary<long, List<FarTree>> trees = new Dictionary<long, List<FarTree>>();
        Mesh treeMesh;
        MeshRenderer[] treeR;
        Material[] treeMats;
        Material srcTreeCards;
        long treeAt = long.MinValue;
        int treesShown;
        /// <summary>Every road's segments (edge, point) by 64 m cell, and every
        /// outline's index by its centre's 64 m cell: where no far tree stands.</summary>
        readonly Dictionary<long, List<Vector2Int>> anyRoadCells = new Dictionary<long, List<Vector2Int>>();
        readonly Dictionary<long, List<int>> lotCells = new Dictionary<long, List<int>>();
        const float ClearCellM = 64f;

        struct FarLight { public Vector3 p; public Color32 c; public float size; public float mode, rank; }
        readonly Dictionary<long, List<FarLight>> lights = new Dictionary<long, List<FarLight>>();
        Mesh lightMesh;
        MeshRenderer lightR;
        Material lightMat;
        long lightAt = long.MinValue;
        int lightsShown;

        public int LampCount { get; private set; }
        public int WindowCount { get; private set; }
        public string Summary => $"land {(landMesh != null ? landMesh.vertexCount : 0)} verts, trees {treesShown}, lights {lightsShown} of {LampCount} lamps + {WindowCount} windows";

        static long Key(int cx, int cz) => ((long)cx << 24) ^ (cz & 0xFFFFFF);
        static int ChunkOf(float v) => Mathf.FloorToInt(v / ChunkM);

        /// <summary>Build the far city under <paramref name="parent"/>:
        /// the lights' table now; the land as the eye goes. <paramref name="skylineOutlines"/>:
        /// the buildings the skyline draws (their windows are its own).</summary>
        public static CityFar Create(Transform parent, CityMap map, System.Func<CityMeshes.Slot, Material> matFor,
                                     ICollection<int> skylineOutlines, Dictionary<long, List<CityBuildings.B>> boxes)
        {
            if (map == null) return null;
            var sw = System.Diagnostics.Stopwatch.StartNew();
            var cf = made; made = null;
            if (cf != null && !cf.MadeFor(map, skylineOutlines, boxes)) { Kill(cf.gameObject); cf = null; }
            bool early = cf != null;
            if (early && CityHeights.Verifying) cf.Compare(skylineOutlines, boxes);
            var go = early ? cf.gameObject : new GameObject("CityFar") { hideFlags = HideFlags.DontSave };
            go.transform.SetParent(parent, false);
            go.transform.position = Vector3.zero;
            go.transform.rotation = Quaternion.identity;
            go.transform.localScale = Vector3.one;
            if (!early) cf = go.AddComponent<CityFar>();
            cf.matFor = matFor;
            if (!early) { var tables = cf.TableSteps(map, skylineOutlines, boxes); while (tables.MoveNext()) { } }
            int quads = cf.madeQuads;
            cf.CreateRenderers();
            if (early) go.SetActive(true);
            Debug.Log($"[CityFar] {cf.LampCount} far lamps + {cf.WindowCount} far windows in {cf.lights.Count} chunks, {quads} far road quads ({sw.ElapsedMilliseconds} ms{(early ? $", its tables before the scene: {cf.madeMs:0} ms" : "")}); land {CellM:0} m cells to {RadiusM / 1000f:0.#} km");
            return cf;
        }

        // ---- the tables, made before the scene (skyline 12-24) ----
        static CityFar made;
        ICollection<int> madeOutlines; int madeQuads; double madeMs;

        System.Collections.IEnumerator TableSteps(CityMap map, ICollection<int> skylineOutlines, Dictionary<long, List<CityBuildings.B>> boxes)
        {
            this.map = map;
            BuildLights(skylineOutlines, boxes);
            yield return null;
            madeQuads = BuildRoads();
            yield return null;
            lotBoxes = boxes;   // city perf round 1 (THE FAR LAND'S COVER)
            BuildClearance();
        }

        /// <summary>The far city's tables (its lamps, windows, roads and the cells its land reads) made behind the loading
        /// screen for the world that stands up next: on a sleeping object of its own, which <see cref="Create"/> takes in.
        /// Nothing made, or made for another city: Create makes them itself, as before.</summary>
        public static System.Collections.IEnumerator PrepareSteps(CityMap map, ICollection<int> skylineOutlines, Dictionary<long, List<CityBuildings.B>> boxes)
        {
            if (made != null) { Kill(made.gameObject); made = null; }
            if (!CitySkyline.EarlyOn || map == null || !Application.isPlaying) yield break;
            var clock = System.Diagnostics.Stopwatch.StartNew();
            var go = new GameObject("CityFar") { hideFlags = HideFlags.DontSave };
            go.SetActive(false);
            DontDestroyOnLoad(go);
            var cf = go.AddComponent<CityFar>();
            cf.madeOutlines = skylineOutlines;
            var parts = cf.TableSteps(map, skylineOutlines, boxes);
            while (parts.MoveNext()) { clock.Stop(); yield return null; clock.Start(); }
            cf.madeMs = clock.Elapsed.TotalMilliseconds;
            made = cf;
        }
        bool MadeFor(CityMap m, ICollection<int> outlines, Dictionary<long, List<CityBuildings.B>> boxes)
        {
            if (map != m || !ReferenceEquals(lotBoxes, boxes) || (outlines == null) != (madeOutlines == null)) return false;
            if (outlines == null) return true;
            if (outlines.Count != madeOutlines.Count) return false;
            foreach (int i in outlines) if (!madeOutlines.Contains(i)) return false;
            return true;
        }
        /// <summary>PSX_ROADHEIGHTS=verify: the tables made before the scene against the same made here, entry by entry.</summary>
        void Compare(ICollection<int> outlines, Dictionary<long, List<CityBuildings.B>> boxes)
        {
            var go = new GameObject("CityFar (verify)") { hideFlags = HideFlags.DontSave }; go.SetActive(false);
            var b = go.AddComponent<CityFar>();
            var parts = b.TableSteps(map, outlines, boxes); while (parts.MoveNext()) { }
            string x = TableText(), y = b.TableText();
            if (x == y) Debug.Log("[CityFar] verify: the tables made before the scene are the scene's own: " + x + ": EQUAL"); else Debug.LogError("[CityFar] verify: DIFFERENT: " + x + " / " + y);
            Kill(go);
        }
        string TableText()
        {
            ulong n = 0;
            ulong H<T>(Dictionary<long, List<T>> d)
            {
                ulong h = 14695981039346656037UL;
                foreach (var kv in d) { h = (h ^ (ulong)kv.Key) * 1099511628211UL; foreach (var v in kv.Value) { h = (h ^ (uint)v.GetHashCode()) * 1099511628211UL; n++; } }
                return h;
            }
            ulong L = 14695981039346656037UL;
            foreach (var kv in lights) { L = (L ^ (ulong)kv.Key) * 1099511628211UL; foreach (var l in kv.Value) { n++; foreach (uint v in new[] { (uint)l.p.GetHashCode(), (uint)(l.c.r << 24 | l.c.g << 16 | l.c.b << 8 | l.c.a), (uint)l.size.GetHashCode(), (uint)l.mode.GetHashCode(), (uint)l.rank.GetHashCode() }) L = (L ^ v) * 1099511628211UL; } }
            return $"lights {L:x16} road cells {H(roadCells):x16} quads {H(roadQuads):x16} clear {H(anyRoadCells):x16} plots {H(lotCells):x16} parking {H(parkCells):x16}, {LampCount} lamps, {WindowCount} windows, {madeQuads} quads, {lotBoxCells.Count} lot cells, {n} entries";
        }

        void CreateRenderers()
        {
            // the land: three renderers on one mesh, the skyline's three draws
            landMesh = new Mesh { name = "CityFarLand" };
            landMesh.MarkDynamic();
            landR = new MeshRenderer[CitySkyline.DrawCount];
            for (int d = 0; d < landR.Length; d++)
            {
                var dgo = new GameObject("CityFarLand " + (d + 1)) { hideFlags = HideFlags.DontSave };
                dgo.transform.SetParent(transform, false);
                dgo.AddComponent<MeshFilter>().sharedMesh = landMesh;
                landR[d] = Quiet(dgo.AddComponent<MeshRenderer>());
            }
            // the trees: three renderers on one mesh, the skyline's three draws
            treeMesh = new Mesh { name = "CityFarTrees", indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            treeMesh.MarkDynamic();
            treeR = new MeshRenderer[CitySkyline.DrawCount];
            treeMf = new MeshFilter[CitySkyline.DrawCount];
            for (int d = 0; d < treeR.Length; d++)
            {
                var tgo = new GameObject("CityFarTrees " + (d + 1)) { hideFlags = HideFlags.DontSave };
                tgo.transform.SetParent(transform, false);
                treeMf[d] = tgo.AddComponent<MeshFilter>();
                treeMf[d].sharedMesh = treeMesh;
                treeR[d] = Quiet(tgo.AddComponent<MeshRenderer>());
            }
            // city perf round 1: the forest's fill, three more on one small mesh
            fillMesh = new Mesh { name = "CityFarTreeFill", indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            fillMesh.MarkDynamic();
            fillR = new MeshRenderer[CitySkyline.DrawCount];
            fillMf = new MeshFilter[CitySkyline.DrawCount];
            for (int d = 0; d < fillR.Length; d++)
            {
                var fgo = new GameObject("CityFarTreeFill " + (d + 1)) { hideFlags = HideFlags.DontSave };
                fgo.transform.SetParent(transform, false);
                fillMf[d] = fgo.AddComponent<MeshFilter>();
                fillMf[d].sharedMesh = fillMesh;
                fillR[d] = Quiet(fgo.AddComponent<MeshRenderer>());
            }
            // the lights: one
            var sh = Shader.Find("PSX/Halo");
            if (sh != null)
            {
                lightMesh = new Mesh { name = "CityFarLights", indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
                lightMesh.MarkDynamic();
                var lgo = new GameObject("CityFarLights") { hideFlags = HideFlags.DontSave };
                lgo.transform.SetParent(transform, false);
                lgo.AddComponent<MeshFilter>().sharedMesh = lightMesh;
                lightR = Quiet(lgo.AddComponent<MeshRenderer>());
                lightMat = new Material(sh) { name = "CityFarLights", hideFlags = HideFlags.HideAndDontSave };
                lightMat.SetColor("_Color", Color.white);
                lightMat.SetFloat("_Size", NightGlow.HaloSize);
                lightMat.SetFloat("_Strength", 1f);
                lightMat.SetFloat("_HaloAmt", 0.25f);
                lightMat.SetFloat("_MinPixels", LightPx);
                lightMat.SetFloat("_OwnDepth", 1f);
                lightMat.SetFloat("_FarFall", LightFallM);
                lightMat.SetFloat("_FarLead", LightLeadM);
                lightMat.renderQueue = CitySkyline.FarLightsQueue;
                lightR.sharedMaterial = lightMat;
            }
        }

        static MeshRenderer Quiet(MeshRenderer r)
        {
            r.enabled = false;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
            r.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
            r.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
            SunShadows.Exclude(r.gameObject);
            return r;
        }

        /// <summary>
        /// This camera's far city: the edge band, the glow, the land round the
        /// eye and the lights. Called BEFORE the skyline's own refresh (it
        /// reads the band this sets). The game calls it every frame; a tool
        /// that moves a camera by hand calls it before a shot.
        /// </summary>
        /// <summary>The chunk-ring rebuilds, for the profiler (tools\perf-probe.ps1).</summary>
        static readonly Unity.Profiling.ProfilerMarker LandMarker = new Unity.Profiling.ProfilerMarker("CityFar.RebuildLand"),
            TreesMarker = new Unity.Profiling.ProfilerMarker("CityFar.RebuildTrees"),
            LightsMarker = new Unity.Profiling.ProfilerMarker("CityFar.RebuildLights");

        public void Refresh(Camera cam)
        {
            var weather = Seasons.CurrentWeather;
            bool on = cam != null && weather != Weather.Fog;
            if (globals == null) globals = Object.FindFirstObjectByType<PSXGlobals>();
            PushEdge(cam, on);
            PushGlow(on, WeatherLayers.Separate ? Seasons.CurrentPrecipWeather : weather);   // (weatherlayers-1223: wet AIR scatters it, not a grey sky)
            Shader.SetGlobalFloat(FarWorldId, on ? 1f : 0f);
            if (!on) { ShowLand(false); ShowTrees(false); ShowFill(false); if (lightR != null) lightR.enabled = false; return; }

            Vector3 eye = cam.transform.position;
            float far = cam.farClipPlane;
            // every squeezed point is inside the far plane round the eye
            var b = new Bounds(eye, Vector3.one * (far * 2.2f));

            bool landOk = EnsureLandMaterials();
            bool treesOk = EnsureTreeMaterials();
            long at = Key(ChunkOf(eye.x), ChunkOf(eye.z));
            // at most ONE rebuild a frame in the game (a new chunk ring is a
            // land, a forest and a light table: no single frame pays for all
            // three); a tool's shot takes them all at once
            int budget = Application.isPlaying ? 1 : 3;
            long pc = PerfClock.On ? PerfClock.Now() : 0;   // city perf round 1
            if (landOk && (at != landAt || landRadius != RadiusM) && budget-- > 0) { using (LandMarker.Auto()) RebuildLand(eye, at); if (PerfClock.On) { PerfClock.Add(PerfClock.Slot.FarLand, pc); pc = PerfClock.Now(); } }
            if (treesOk && at != treeAt && budget-- > 0)
            {
                // city perf round 1: staged behind the shown forest once there is one
                if (StagedTrees && Application.isPlaying && treesShown > 0) StartTreeStage(eye, at);
                else using (TreesMarker.Auto()) RebuildTrees(eye, at);
                if (PerfClock.On) { PerfClock.Add(PerfClock.Slot.FarTrees, pc); pc = PerfClock.Now(); }
            }
            else if (treesOk && treeStaging && budget-- > 0) { using (TreesMarker.Auto()) StepTreeStage(); if (PerfClock.On) { PerfClock.Add(PerfClock.Slot.FarTrees, pc); pc = PerfClock.Now(); } }
            // city-build-hitches: a frame with no rebuild works out one chunk's
            // trees ahead (what the next chunk step will read); city perf
            // round 1: and the land's, which a rebuild built whole in its frame;
            // a native player's worker threads work out every chunk ahead
            else if (SliceRebuild && Application.isPlaying && budget > 0)
            {
                if (WorkerChunks && CityWorker.Threaded) QueueChunks(eye, treesOk, landOk);
                else if ((treesOk && PrefetchTrees(eye)) || (landOk && PrefetchLand && PrefetchLandChunk(eye))) budget--;
            }
            if (PerfClock.On) { PerfClock.Add(PerfClock.Slot.FarPrefetch, pc); pc = PerfClock.Now(); }
            // city perf round 1: THE FAR FOREST'S FILL (below), its own small mesh
            if (ForestFill && treesOk && fillR != null && Application.isPlaying) StepFill(eye, ref budget);
            else if (ForestFill && treesOk && fillR != null) FillNow(eye);
            if (PerfClock.On) { PerfClock.Add(PerfClock.Slot.FarOther, pc); pc = PerfClock.Now(); }
            ShowFill(ForestFill && treesOk && fillShown > 0);
            if (fillR != null) foreach (var r in fillR) r.bounds = b;
            ShowLand(landOk && landMesh.vertexCount > 0);
            if (landR != null) foreach (var r in landR) r.bounds = b;
            ShowTrees(treesOk && treesShown > 0);
            if (treeR != null) foreach (var r in treeR) r.bounds = b;

            if (lightR != null)
            {
                // (THE CLOCK'S WINDOWS: and when the hour's occupancy changes)
                // (city perf round 1: only while they light - by day a chunk step
                // rebuilt ~50k lights nobody saw; dusk rebuilds them once)
                if ((NightGlow.On || !DayLightsIdle) && (at != lightAt || Occupancy() != lightOcc) && budget-- > 0) { using (LightsMarker.Auto()) RebuildLights(eye, at); if (PerfClock.On) PerfClock.Add(PerfClock.Slot.FarLights, pc); }
                bool lit = NightGlow.On && lightsShown > 0;
                lightR.enabled = lit;
                lightR.bounds = b;
            }
        }

        void ShowLand(bool on)
        {
            if (landR == null) return;
            foreach (var r in landR) if (r.enabled != on) r.enabled = on;
        }

        void ShowTrees(bool on)
        {
            if (treeR == null) return;
            foreach (var r in treeR) if (r.enabled != on) r.enabled = on;
        }

        void ShowFill(bool on)
        {
            if (fillR == null) return;
            foreach (var r in fillR) if (r.enabled != on) r.enabled = on;
        }

        // ------------------------------------------------------------------
        //  THE EDGE AND THE GLOW
        // ------------------------------------------------------------------
        void PushEdge(Camera cam, bool on)
        {
            if (!on || globals == null || cam == null) return;
            float far = cam.farClipPlane;
            float n = far * EdgeStartShare, f = far * EdgeEndMul;
            if (Mathf.Abs(globals.fogNear - n) > 0.01f || Mathf.Abs(globals.fogFar - f) > 0.01f)
            {
                globals.fogNear = n;
                globals.fogFar = f;
                globals.Apply();
            }
        }

        void PushGlow(bool on, Weather weather)
        {
            float night = globals != null ? Mathf.Clamp01(globals.night) : 0f;
            float w = on ? GlowStrength * night * (weather == Weather.Rain || weather == Weather.Snow ? GlowWet : 1f) : 0f;
            Shader.SetGlobalVector(GlowId, new Vector4(map.uptown.x, GlowRadiusM, map.uptown.y, w));
            Shader.SetGlobalVector(GlowColId, new Vector4(GlowColour.r, GlowColour.g, GlowColour.b, GlowAirM));
        }

        void OnDisable()
        {
            // another venue's sky has no city in it
            Shader.SetGlobalVector(GlowId, Vector4.zero);
            Shader.SetGlobalFloat(FarWorldId, 0f);
        }

        // ------------------------------------------------------------------
        //  THE FAR LAND
        // ------------------------------------------------------------------
        /// <summary>The land's looks for today's dress: copies of the
        /// streamed ground's material (opaque, lit as the world is), white,
        /// with the colours MEASURED off the grass, the trees' atlas (its
        /// broadleaf cells and its pines) and the asphalt handed to PSX/Lit's
        /// far-land tint (_FarGround/_FarBroad/_FarPine/_FarRoad), which each
        /// vertex's UV mixes. Two materials a draw: the land, and the roads
        /// (with their lead). False with no material or texture to measure (no
        /// land is drawn then).</summary>
        bool EnsureLandMaterials()
        {
            var g = matFor != null ? matFor(CityMeshes.Slot.Ground) : null;
            var t = CityTrees.MaterialFor(CityTrees.DressNow());
            var rd = matFor != null ? matFor(CityMeshes.SlotOf(roadProfile, CityMeshes.Surface.AsphaltOld)) : null;
            // city perf round 1 (the owner: "plain green fields in the distance"):
            // the roofs and the water the far land shows where they really are
            var rt = matFor != null ? matFor(CityMeshes.Slot.RoofTiles) : null;
            var rf = matFor != null ? matFor(CityMeshes.Slot.RoofFlat) : null;
            var wt = matFor != null ? matFor(CityMeshes.Slot.Water) : null;
            if (g == null || t == null || g.mainTexture == null || t.mainTexture == null) return false;
            if (rd == null || rd.mainTexture == null) rd = g;
            Color gc = g.HasProperty("_Color") ? g.color : Color.white; Texture gt = g.mainTexture;   // (REVIEW136 12-21: the lawn set swaps both on ONE material)
            if (g == srcGround && gt == srcGroundTex && gc == srcGroundCol && t == srcTrees && rd == srcRoad && rt == srcRoofT && rf == srcRoofF && wt == srcWater && landMats != null) return true;
            srcGround = g; srcGroundTex = gt; srcGroundCol = gc; srcTrees = t; srcRoad = rd; srcRoofT = rt; srcRoofF = rf; srcWater = wt;
            // (REVIEW136 12-21) with the material's own colour, as the road, the roofs and the water have it: the HD lawn's sheet is 23-31 % darker
            // than the old one and its colour makes up for it, so without the factor the far fields stood that much darker than the near lawn
            Color grass = Tinted(MeanColour(gt, 1, 0, 0), gc);
            Color broad = MeanColour(t.mainTexture, 4, 0, 11) * CanopyShade;
            Color pine = MeanColour(t.mainTexture, 4, 12, 14) * CanopyShade;
            Color asphalt = MeanColour(rd.mainTexture, 1, 0, 0) * (rd.HasProperty("_Color") ? rd.color : Color.white);
            // a roof seen from afar: the shingles' and the gravel's own means, half each
            Color roofT = rt != null && rt.mainTexture != null ? MeanColour(rt.mainTexture, 1, 0, 0) * (rt.HasProperty("_Color") ? rt.color : Color.white) : asphalt;
            Color roofF = rf != null && rf.mainTexture != null ? MeanColour(rf.mainTexture, 1, 0, 0) * (rf.HasProperty("_Color") ? rf.color : Color.white) : asphalt;
            Color roof = new Color(Mathf.LinearToGammaSpace(0.5f * (roofT.linear.r + roofF.linear.r)), Mathf.LinearToGammaSpace(0.5f * (roofT.linear.g + roofF.linear.g)),
                                   Mathf.LinearToGammaSpace(0.5f * (roofT.linear.b + roofF.linear.b)), 1f);
            Color water = wt != null && wt.mainTexture != null ? MeanColour(wt.mainTexture, 1, 0, 0) * (wt.HasProperty("_Color") ? wt.color : Color.white) : new Color(0.20f, 0.24f, 0.24f);
            broad.a = 1f; pine.a = 1f; grass.a = 1f; asphalt.a = 1f; roof.a = 1f; water.a = 1f;
            if (landMats != null) foreach (var m in landMats) Kill(m);
            landMats = new Material[CitySkyline.DrawCount * LandLooks];
            for (int d = 0; d < CitySkyline.DrawCount; d++)
            {
                landMats[d * LandLooks] = FarMaterial(g, d, "land", 0f, grass, broad, pine, asphalt, roof, water);
                landMats[d * LandLooks + 1] = FarMaterial(g, d, "roads", RoadLeadM, grass, broad, pine, asphalt, roof, water);
                landR[d].sharedMaterials = new[] { landMats[d * LandLooks], landMats[d * LandLooks + 1] };
            }
            Debug.Log($"[CityFar] land colours for {t.name}: grass {Hex(grass)}, broadleaf {Hex(broad)}, pine {Hex(pine)}, roads {Hex(asphalt)} ({rd.name}), roofs {Hex(roof)}, water {Hex(water)}");
            return true;
        }
        Material srcRoofT, srcRoofF, srcWater;
        Texture srcGroundTex; Color srcGroundCol;
        /// <summary>A measured colour times a material's, in linear light, as the shader multiplies them.</summary>
        static Color Tinted(Color mean, Color by) => (mean.linear * by.linear).gamma;

        static string Hex(Color c) => "#" + ColorUtility.ToHtmlStringRGB(c);

        Material FarMaterial(Material src, int draw, string what, float lead, Color grass, Color broad, Color pine, Color asphalt, Color roof, Color water)
        {
            var m = new Material(src) { name = "CityFarLand " + what + " " + (draw + 1), hideFlags = HideFlags.DontSave };
            // the plain PSX/Lit variant: no baked sky in the vertex colour, no atlas
            m.shaderKeywords = System.Array.Empty<string>();
            m.SetTexture("_MainTex", Texture2D.whiteTexture);
            m.SetTextureScale("_MainTex", Vector2.one);
            m.SetTextureOffset("_MainTex", Vector2.zero);
            m.SetColor("_Color", Color.white);
            // LINEAR, by hand: the shader names these as Vectors, which nothing
            // converts (round 6: the far land came out sand, its sRGB codes read
            // as light)
            m.SetVector("_FarGround", (Vector4)grass.linear);
            m.SetVector("_FarBroad", (Vector4)broad.linear);
            m.SetVector("_FarPine", (Vector4)pine.linear);
            m.SetVector("_FarRoad", (Vector4)asphalt.linear);
            m.SetVector("_FarRoof", (Vector4)roof.linear);
            m.SetVector("_FarWater", (Vector4)water.linear);
            m.SetFloat("_Cutoff", 0f);
            m.SetFloat("_Cull", 0f);
            m.SetFloat("_Wet", 0f);
            m.SetFloat("_NightWin", 0f);
            m.SetFloat("_Emission", 0f);
            m.SetFloat("_Shore", 0f);
            m.SetFloat("_MainTexRaw", 0f);
            if (m.HasProperty("_SnowWorld")) m.SetFloat("_SnowWorld", 0f);   // (REVIEW136 12-21) the HD snow ground's drift noise: this copy is roads, woods and water too
            CitySkyline.SetDraw(m, draw);
            // 2: the land (its tint and its woods' crowns); 1 is a far tree card
            m.SetFloat("_SkyFarLand", 2f);
            m.SetFloat("_SkyLeadM", lead);
            // (city perf round 1: w, the crowns' unevenness - see RaggedCrowns)
            m.SetVector("_FarBump", new Vector4(CanopyM, TreeRadiusM * (1f - TreeHandoverShare), TreeRadiusM, RaggedCrowns ? CrownJag : 0f));
            return m;
        }

        /// <summary>
        /// The mean colour of a texture - over atlas cells <paramref name="from"/>..
        /// <paramref name="to"/> of a <paramref name="grid"/> x grid atlas
        /// (grid 1: the whole of it), weighted by alpha, in linear light -
        /// read back off the GPU (the textures are not CPU-readable in a
        /// build). A texture the shader decodes itself (PSXTexDecode: linear
        /// data holding sRGB codes) is copied through untouched; any other is
        /// encoded back to sRGB by the target. Either way the bytes read are
        /// the painted sRGB codes. Returned as an sRGB colour, which a material
        /// colour property takes.
        /// </summary>
        static Color MeanColour(Texture tex, int grid, int from, int to)
        {
            const int S = 128;
            bool raw = PSXTexDecode.IsRaw(tex);
            var rt = RenderTexture.GetTemporary(S, S, 0, RenderTextureFormat.ARGB32,
                                                raw ? RenderTextureReadWrite.Linear : RenderTextureReadWrite.sRGB);
            Graphics.Blit(tex, rt);
            var prev = RenderTexture.active;
            RenderTexture.active = rt;
            var t = new Texture2D(S, S, TextureFormat.RGBA32, false, true);
            t.ReadPixels(new Rect(0, 0, S, S), 0, 0, false);
            t.Apply(false);
            RenderTexture.active = prev;
            RenderTexture.ReleaseTemporary(rt);
            var px = t.GetPixels32();
            Kill(t);
            grid = Mathf.Max(1, grid);
            int cs = S / grid;
            double r = 0, g = 0, bl = 0, w = 0;
            for (int cell = from; cell <= Mathf.Max(from, to); cell++)
            {
                int col = cell % grid, row = cell / grid;
                for (int y = row * cs; y < (row + 1) * cs; y++)
                for (int x = col * cs; x < (col + 1) * cs; x++)
                {
                    var p = px[y * S + x];
                    float a = p.a / 255f;
                    if (a < 0.5f) continue;
                    r += Mathf.GammaToLinearSpace(p.r / 255f) * a;
                    g += Mathf.GammaToLinearSpace(p.g / 255f) * a;
                    bl += Mathf.GammaToLinearSpace(p.b / 255f) * a;
                    w += a;
                }
            }
            if (w <= 0.0) return new Color(0.2f, 0.22f, 0.15f);
            return new Color(Mathf.LinearToGammaSpace((float)(r / w)), Mathf.LinearToGammaSpace((float)(g / w)),
                             Mathf.LinearToGammaSpace((float)(bl / w)), 1f);
        }

        /// <summary>The land's height at a point: the DEM less the sink, and
        /// the canopy standing on it - brought down to a far road within
        /// <see cref="CorridorM"/> and its trees cleared there.
        /// <paramref name="canopy"/> its fraction.</summary>
        float LandY(float x, float z, out float canopy, CityElevation.DemReader dem = null)
        {
            canopy = CityCanopy.Fraction(x, z);
            float ground = (dem != null ? dem.BaseY(x, z) : CityElevation.BaseY(x, z)) - SinkM;
            if (NearestRoad(x, z, out float d, out float roadY))
            {
                // the land down to it over the corridor; its trees cleared
                // over the inner part only (round 4: clearing all 160 m of
                // every road left the city's far land a bare field)
                float kg = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(CorridorM * CorridorInner, CorridorM, d));
                ground = Mathf.Lerp(Mathf.Min(ground, roadY - 1f), ground, kg);
                canopy *= Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(CorridorM * 0.25f, CorridorM * CorridorInner, d));
            }
            // the crowns stand on it in the shader (_FarBump), past the far trees
            return ground;
        }

        /// <summary>The nearest far road within <see cref="CorridorM"/>: its
        /// plan distance and its height there.</summary>
        bool NearestRoad(float x, float z, out float dist, out float y)
        {
            dist = float.MaxValue; y = 0f;
            var p = new Vector2(x, z);
            int ix = Mathf.FloorToInt(x / RoadCellM), iz = Mathf.FloorToInt(z / RoadCellM);
            for (int dz = -1; dz <= 1; dz++)
            for (int dx = -1; dx <= 1; dx++)
            {
                if (!roadCells.TryGetValue(Key(ix + dx, iz + dz), out var list)) continue;
                foreach (var sg in list)
                {
                    var e = map.edges[sg.x];
                    var a = e.pts[sg.y]; var b = e.pts[sg.y + 1];
                    var ab = b - a;
                    float len2 = ab.sqrMagnitude;
                    float t = len2 > 1e-6f ? Mathf.Clamp01(Vector2.Dot(p - a, ab) / len2) : 0f;
                    float dd = Vector2.Distance(p, a + ab * t);
                    if (dd < dist) { dist = dd; y = e.YAt(Mathf.Lerp(e.s[sg.y], e.s[sg.y + 1], t)); }
                }
            }
            return dist < CorridorM;
        }

        int roadProfile;

        /// <summary>THE FAR ROADS (<see cref="RoadMinCls"/>): the segments by
        /// cell for the corridors, and each road's ribbon - every
        /// <see cref="RoadStepM"/>, its own width, just under its own height -
        /// as quads by land chunk. Returns the quads made.</summary>
        int BuildRoads()
        {
            int quads = 0;
            bool profiled = false;
            foreach (var e in map.edges)
            {
                if (e.cls < RoadMinCls || e.tunnel || e.link || e.pts == null || e.pts.Length < 2) continue;
                if (!profiled && e.cls >= 4) { roadProfile = e.profile; profiled = true; }
                // the corridors: freeways and trunks only (their cuts and fills)
                for (int i = 0; e.cls >= CorridorMinCls && i + 1 < e.pts.Length; i++)
                {
                    // every cell the segment's box touches
                    var a = e.pts[i]; var b = e.pts[i + 1];
                    int x0 = Mathf.FloorToInt(Mathf.Min(a.x, b.x) / RoadCellM), x1 = Mathf.FloorToInt(Mathf.Max(a.x, b.x) / RoadCellM);
                    int z0 = Mathf.FloorToInt(Mathf.Min(a.y, b.y) / RoadCellM), z1 = Mathf.FloorToInt(Mathf.Max(a.y, b.y) / RoadCellM);
                    for (int cz = z0; cz <= z1; cz++)
                    for (int cx = x0; cx <= x1; cx++)
                    {
                        long k = Key(cx, cz);
                        if (!roadCells.TryGetValue(k, out var list)) { list = new List<Vector2Int>(16); roadCells[k] = list; }
                        list.Add(new Vector2Int(e.index, i));
                    }
                }
                float hw = Mathf.Max(2f * e.PaveHalf, 7f) * 0.5f;
                int steps = Mathf.Max(1, Mathf.CeilToInt(e.length / RoadStepM));
                float step = e.length / steps;
                Vector2 pa = e.PointAt(0f);
                float ya = e.YAt(0f) - RoadSinkM;
                for (int k = 1; k <= steps; k++)
                {
                    float s = k * step;
                    var pb = e.PointAt(s);
                    float yb = e.YAt(s) - RoadSinkM;
                    var d = pb - pa;
                    if (d.sqrMagnitude > 1e-4f)
                    {
                        d.Normalize();
                        var n = new Vector2(-d.y, d.x) * hw;
                        var mid = (pa + pb) * 0.5f;
                        long ck = Key(ChunkOf(mid.x), ChunkOf(mid.y));
                        if (!roadQuads.TryGetValue(ck, out var q)) { q = new List<Vector3>(256); roadQuads[ck] = q; }
                        q.Add(new Vector3(pa.x - n.x, ya, pa.y - n.y));
                        q.Add(new Vector3(pa.x + n.x, ya, pa.y + n.y));
                        q.Add(new Vector3(pb.x + n.x, yb, pb.y + n.y));
                        q.Add(new Vector3(pb.x - n.x, yb, pb.y - n.y));
                        quads++;
                    }
                    pa = pb; ya = yb;
                }
            }
            return quads;
        }

        /// <param name="dem">A worker thread's own DEM reader (city perf round 1):
        /// null on the main thread, which samples CityElevation's.</param>
        LandChunk BuildLandChunk(int cx, int cz, CityElevation.DemReader dem = null)
        {
            const int N = ChunkCells + 1, B = N + 2;
            var c = new LandChunk { v = new Vector3[N * N], n = new Vector3[N * N] };
            var f = new float[N * N];
            float x0 = cx * ChunkM, z0 = cz * ChunkM;
            // the heights with a one-cell border, so the normals see the corridors too
            var h = new float[B * B];
            for (int j = 0; j < B; j++)
            for (int i = 0; i < B; i++)
            {
                h[j * B + i] = LandY(x0 + (i - 1) * CellM, z0 + (j - 1) * CellM, out float fr, dem);
                if (i >= 1 && i <= N && j >= 1 && j <= N) f[(j - 1) * N + (i - 1)] = fr;
            }
            for (int j = 0; j < N; j++)
            for (int i = 0; i < N; i++)
            {
                int k = (j + 1) * B + (i + 1);
                c.v[j * N + i] = new Vector3(x0 + i * CellM, h[k], z0 + j * CellM);
                float hx = h[k + 1] - h[k - 1], hz = h[k + B] - h[k - B];
                c.n[j * N + i] = new Vector3(-hx / (2f * CellM), 1f, -hz / (2f * CellM)).normalized;
            }
            c.rv = roadQuads.TryGetValue(Key(cx, cz), out var rq) ? rq.ToArray() : System.Array.Empty<Vector3>();
            var tl = new List<int>(ChunkCells * ChunkCells * 6);
            c.uv = new Vector2[N * N];
            var segSeen = LandCover ? new HashSet<long>() : null;
            for (int j = 0; j < N; j++)
            for (int i = 0; i < N; i++)
            {
                float x = x0 + i * CellM, z = z0 + j * CellM;
                float woods = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(WoodsFrom, WoodsFull, f[j * N + i]));
                // pines: willow oaks in the old city, nearly half pine past it
                // (CityTrees), mottled node by node
                float pines = Vector2.Distance(new Vector2(x, z), map.uptown) < OldCityM ? PineShareOld : PineShare;
                float hp = Hash(Mathf.RoundToInt(x / CellM), Mathf.RoundToInt(z / CellM) + 7919);
                float pineV = hp < pines ? 0.85f : 0.1f * hp;
                if (LandCover)
                {
                    // city perf round 1: THE FAR LAND'S COVER - the shares in
                    // eighths, packed over the pines' share (PSX/Lit unpacks them)
                    Cover(x, z, segSeen, out float bld, out float pav, out bool lake);
                    if (lake) { c.uv[j * N + i] = new Vector2(3f, 0f); continue; }
                    int qb = Mathf.Clamp(Mathf.RoundToInt(bld * 7f), 0, 7), qp = Mathf.Clamp(Mathf.RoundToInt(pav * 7f), 0, 7);
                    c.uv[j * N + i] = new Vector2(woods, pineV + 2f * (qb + 8 * qp));
                }
                else c.uv[j * N + i] = new Vector2(woods, pineV);
            }
            for (int j = 0; j < ChunkCells; j++)
            for (int i = 0; i < ChunkCells; i++)
            {
                int a = j * N + i, bq = a + 1, cq = a + N, dq = cq + 1;
                tl.Add(a); tl.Add(cq); tl.Add(dq);
                tl.Add(a); tl.Add(dq); tl.Add(bq);
            }
            c.tri = tl.ToArray();
            return c;
        }

        readonly List<Vector3> lv = new List<Vector3>(32768), ln = new List<Vector3>(32768);
        readonly List<Vector2> luv = new List<Vector2>(32768);
        readonly List<int> lg = new List<int>(98304), lr = new List<int>(32768);

        void RebuildLand(Vector3 eye, long at)
        {
            landAt = at;
            landRadius = RadiusM;
            float R = RadiusM;
            int ecx = ChunkOf(eye.x), ecz = ChunkOf(eye.z);
            int r = Mathf.CeilToInt(R / ChunkM) + 1;
            lv.Clear(); ln.Clear(); luv.Clear(); lg.Clear(); lr.Clear();
            for (int dz = -r; dz <= r; dz++)
            for (int dx = -r; dx <= r; dx++)
            {
                int cx = ecx + dx, cz = ecz + dz;
                // the chunk's nearest point to the eye, in plan
                float nx = Mathf.Clamp(eye.x, cx * ChunkM, (cx + 1) * ChunkM), nz = Mathf.Clamp(eye.z, cz * ChunkM, (cz + 1) * ChunkM);
                if ((nx - eye.x) * (nx - eye.x) + (nz - eye.z) * (nz - eye.z) > R * R) continue;
                long k = Key(cx, cz);
                if (!land.TryGetValue(k, out var c)) { c = BuildLandChunk(cx, cz); land[k] = c; }
                int v0 = lv.Count;
                lv.AddRange(c.v); ln.AddRange(c.n);
                luv.AddRange(c.uv);
                foreach (int t in c.tri) lg.Add(v0 + t);
                // the roads: flat quads, lit as faces looking up
                for (int q = 0; q + 3 < c.rv.Length; q += 4)
                {
                    int r0 = lv.Count;
                    for (int m = 0; m < 4; m++) { lv.Add(c.rv[q + m]); ln.Add(Vector3.up); luv.Add(new Vector2(2f, 0f)); }
                    lr.Add(r0); lr.Add(r0 + 1); lr.Add(r0 + 2); lr.Add(r0); lr.Add(r0 + 2); lr.Add(r0 + 3);
                }
            }
            landMesh.Clear();
            landMesh.indexFormat = lv.Count > 65000 ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16;
            landMesh.SetVertices(lv);
            landMesh.SetNormals(ln);
            landMesh.SetUVs(0, luv);
            landMesh.subMeshCount = LandLooks;
            landMesh.SetTriangles(lg, 0, false);
            landMesh.SetTriangles(lr, 1, false);
            landMesh.RecalculateBounds();
        }

        // ------------------------------------------------------------------
        //  THE FAR TREES
        // ------------------------------------------------------------------
        /// <summary>The far trees' looks: three copies of today's tree material
        /// (CityTrees.MaterialFor, the dress the near trees wear), one a draw
        /// of the skyline's three, clipped inside the squeeze's start. False
        /// without one.</summary>
        bool EnsureTreeMaterials()
        {
            var t = CityTrees.MaterialFor(CityTrees.DressNow());
            if (t == null) return false;
            if (t == srcTreeCards && treeMats != null) return true;
            srcTreeCards = t;
            if (treeMats != null) foreach (var m in treeMats) Kill(m);
            treeMats = new Material[CitySkyline.DrawCount];
            for (int d = 0; d < treeMats.Length; d++)
            {
                var m = new Material(t) { name = "CityFarTrees " + (d + 1), hideFlags = HideFlags.DontSave };
                CitySkyline.SetDraw(m, d);
                m.SetFloat("_SkyFarLand", 1f);
                treeMats[d] = m;
                treeR[d].sharedMaterial = m;
                if (fillR != null) fillR[d].sharedMaterial = m;   // city perf round 1: the fill wears the same
            }
            return true;
        }

        static long ClearKey(float x, float z) => Key(Mathf.FloorToInt(x / ClearCellM), Mathf.FloorToInt(z / ClearCellM));

        /// <summary>Where no far tree stands: every road's segments and every
        /// outline, bucketed by 64 m cell.</summary>
        void BuildClearance()
        {
            foreach (var e in map.edges)
            {
                if (e.tunnel || e.pts == null || e.pts.Length < 2) continue;
                for (int i = 0; i + 1 < e.pts.Length; i++)
                {
                    var a = e.pts[i]; var b = e.pts[i + 1];
                    int x0 = Mathf.FloorToInt(Mathf.Min(a.x, b.x) / ClearCellM), x1 = Mathf.FloorToInt(Mathf.Max(a.x, b.x) / ClearCellM);
                    int z0 = Mathf.FloorToInt(Mathf.Min(a.y, b.y) / ClearCellM), z1 = Mathf.FloorToInt(Mathf.Max(a.y, b.y) / ClearCellM);
                    for (int cz = z0; cz <= z1; cz++)
                    for (int cx = x0; cx <= x1; cx++)
                    {
                        long k = Key(cx, cz);
                        if (!anyRoadCells.TryGetValue(k, out var list)) { list = new List<Vector2Int>(8); anyRoadCells[k] = list; }
                        list.Add(new Vector2Int(e.index, i));
                    }
                }
            }
            var fs = map.footprints;
            for (int i = 0; i < fs.Length; i++)
            {
                if (fs[i].part) continue;
                long k = ClearKey(fs[i].centre.x, fs[i].centre.y);
                if (!lotCells.TryGetValue(k, out var list)) { list = new List<int>(8); lotCells[k] = list; }
                list.Add(i);
            }
            // city perf round 1: CityBuildings' lots by the 64 m cell their middle is in
            // (a pack tower's is its footprint's, above) - THE FAR LAND'S COVER
            if (lotBoxes != null)
                foreach (var kv in lotBoxes)
                    foreach (var bb in kv.Value)
                    {
                        if (bb.kind != 0 && CityProps.IsTower(bb.kind)) continue;
                        long k = ClearKey(bb.pos.x, bb.pos.y);
                        if (!lotBoxCells.TryGetValue(k, out var list)) { list = new List<CityBuildings.B>(8); lotBoxCells[k] = list; }
                        list.Add(bb);
                    }
            // city perf round 1: the parking lots by the 64 m cells their box touches (THE FAR LAND'S COVER)
            if (map.lots != null)
                for (int i = 0; i < map.lots.Length; i++)
                {
                    var b = map.lots[i].box;
                    for (int cz = Mathf.FloorToInt(b.y / ClearCellM); cz <= Mathf.FloorToInt(b.w / ClearCellM); cz++)
                    for (int cx = Mathf.FloorToInt(b.x / ClearCellM); cx <= Mathf.FloorToInt(b.z / ClearCellM); cx++)
                    {
                        long k = Key(cx, cz);
                        if (!parkCells.TryGetValue(k, out var list)) { list = new List<int>(4); parkCells[k] = list; }
                        list.Add(i);
                    }
                }
        }
        readonly Dictionary<long, List<int>> parkCells = new Dictionary<long, List<int>>();

        // ---- city perf round 1 (2026-10-30; owner: "plain green fields in the distance") ----
        /// <summary>THE FAR LAND'S COVER: a far-land node was the grass's
        /// colour wherever the canopy grid had no woods - Charlotte's houses,
        /// shops, lots and streets read as a plain green field from a mile out.
        /// Now each node takes what is really in the 128 m square round it: the
        /// buildings' share of it (their footprint boxes; the ROOFS' measured
        /// colour), the pavement's (the streets that have no far ribbon, at
        /// their width, and the parking lots; the asphalt's), the lakes (the
        /// water's), and the canopy over all of it as before. PSX/Lit decodes
        /// the shares from the node's UV (THE FAR LAND'S LOOK). ?ab=CityFar.LandCover:0
        /// (PSX_CITY_FARCOVER=0): grass and woods only, as before.</summary>
        public static bool LandCover = System.Environment.GetEnvironmentVariable("PSX_CITY_FARCOVER") != "0";
        /// <summary>City perf round 1: past the far trees the woods were the
        /// land raised by its canopy - a smooth swell on the horizon, read as
        /// green hills. Each 64 m patch's crowns now stand a hash of its place
        /// between 0.55 and 1.45 of the canopy's height (PSX/Lit _FarBump.w),
        /// so a far treeline is ragged. ?ab=CityFar.RaggedCrowns:0: smooth.</summary>
        public static bool RaggedCrowns = System.Environment.GetEnvironmentVariable("PSX_CITY_FARJAG") != "0";
        const float CrownJag = 1f;

        /// <summary>The buildings' and the pavement's shares of the 128 m
        /// square round a node, and whether it is in a lake. Reads only data
        /// built at load (safe on a worker).</summary>
        void Cover(float x, float z, HashSet<long> segSeen, out float bld, out float pav, out bool lake)
        {
            lake = map.InLake(new Vector2(x, z));
            float h = CellM * 0.5f, area = CellM * CellM;
            float sx0 = x - h, sx1 = x + h, sz0 = z - h, sz1 = z + h;
            int ix0 = Mathf.FloorToInt(sx0 / ClearCellM), ix1 = Mathf.FloorToInt((sx1 - 0.01f) / ClearCellM);
            int iz0 = Mathf.FloorToInt(sz0 / ClearCellM), iz1 = Mathf.FloorToInt((sz1 - 0.01f) / ClearCellM);
            double b = 0.0, p = 0.0;
            segSeen.Clear();
            // outside the OSM core the buildings are CityBuildings' lots and the
            // interior fill houses (CityHouses): the lots counted as they stand,
            // the fill by its own odds (below), from the nearest street
            var node = new Vector2(x, z);
            bool outside = !map.footprintBounds.Contains(node);
            float dStreet = float.MaxValue;
            bool wide = false;
            for (int cz = iz0; cz <= iz1; cz++)
            for (int cx = ix0; cx <= ix1; cx++)
            {
                long k = Key(cx, cz);
                if (lotCells.TryGetValue(k, out var lots))
                    foreach (int i in lots)
                    {
                        var f = map.footprints[i];
                        if (f.centre.x < sx0 || f.centre.x >= sx1 || f.centre.y < sz0 || f.centre.y >= sz1) continue;
                        b += 4.0 * f.hu * f.hv;
                    }
                if (lotBoxCells.TryGetValue(k, out var boxesHere))
                    foreach (var bb in boxesHere)
                    {
                        if (bb.pos.x < sx0 || bb.pos.x >= sx1 || bb.pos.y < sz0 || bb.pos.y >= sz1) continue;
                        b += bb.w * bb.d;
                    }
                if (anyRoadCells.TryGetValue(k, out var segs))
                    foreach (var sg in segs)
                    {
                        var e = map.edges[sg.x];
                        if (outside)
                        {
                            if (e.cls >= CorridorMinCls) wide = true;
                            else if (!e.link) dStreet = Mathf.Min(dStreet, SegDist(node, e.pts[sg.y], e.pts[sg.y + 1]));
                        }
                        // the far roads draw their own ribbons (RoadMinCls)
                        if (e.cls >= RoadMinCls && !e.link) continue;
                        if (!segSeen.Add(((long)sg.x << 20) | (uint)sg.y)) continue;
                        p += ClipLength(e.pts[sg.y], e.pts[sg.y + 1], sx0, sz0, sx1, sz1) * Mathf.Max(2f * e.PaveHalf, 5f);
                    }
                if (parkCells.TryGetValue(k, out var parks))
                    foreach (int i in parks)
                    {
                        if (!segSeen.Add(-1L - i)) continue;
                        var bx = map.lots[i].box;
                        float ox = Mathf.Min(bx.z, sx1) - Mathf.Max(bx.x, sx0), oz = Mathf.Min(bx.w, sz1) - Mathf.Max(bx.y, sz0);
                        if (ox > 0f && oz > 0f) p += ox * oz * 0.8;   // a lot's box holds its islands and edges too
                    }
            }
            // the interior fill houses, expected: CityHouses.FillInto stands one in a
            // 24 m cell at its keep (by the distance from uptown and from the
            // nearest street, none past 250 m) - a ~105 m2 roof - and none on a
            // wide road's corridor (half the square, near one)
            if (outside)
            {
                float dRoad = dStreet < float.MaxValue ? dStreet : 150f;
                if (dRoad <= 250f)
                {
                    float distUp = Vector2.Distance(node, map.uptown);
                    float keep = distUp < 7000f ? 0.62f : distUp < 12000f ? 0.42f : distUp < 16000f ? 0.22f : 0.07f;
                    keep *= Mathf.Lerp(1f, 0.3f, Mathf.Clamp01((dRoad - 110f) / 140f));
                    double free = System.Math.Max(0.0, 1.0 - (b + p) / area);
                    b += keep * FillHouseShare * (wide ? 0.5 : 1.0) * free * area;
                }
            }
            bld = Mathf.Clamp01((float)(b / area));
            pav = Mathf.Clamp01((float)(p / area));
            if (bld + pav > 1f) { float s = 1f / (bld + pav); bld *= s; pav *= s; }
        }
        /// <summary>A fill house's roof over its 24 m cell (CityHouses: 9.2-13.6 m x 7.6-10.8 m).</summary>
        const float FillHouseShare = 105f / (24f * 24f);
        /// <summary>CityBuildings' lots by the 64 m cell their middle is in (city perf round 1).</summary>
        readonly Dictionary<long, List<CityBuildings.B>> lotBoxCells = new Dictionary<long, List<CityBuildings.B>>();
        Dictionary<long, List<CityBuildings.B>> lotBoxes;

        static float SegDist(Vector2 p, Vector2 a, Vector2 b)
        {
            var ab = b - a;
            float len2 = ab.sqrMagnitude;
            float t = len2 > 1e-6f ? Mathf.Clamp01(Vector2.Dot(p - a, ab) / len2) : 0f;
            return Vector2.Distance(p, a + ab * t);
        }

        /// <summary>The length of segment a..b inside a box (Liang-Barsky).</summary>
        static float ClipLength(Vector2 a, Vector2 b, float x0, float z0, float x1, float z1)
        {
            float t0 = 0f, t1 = 1f, dx = b.x - a.x, dz = b.y - a.y;
            bool Clip(float pp, float q)
            {
                if (Mathf.Abs(pp) < 1e-9f) return q >= 0f;
                float r = q / pp;
                if (pp < 0f) { if (r > t1) return false; if (r > t0) t0 = r; }
                else { if (r < t0) return false; if (r < t1) t1 = r; }
                return true;
            }
            if (!Clip(-dx, a.x - x0) || !Clip(dx, x1 - a.x) || !Clip(-dz, a.y - z0) || !Clip(dz, z1 - a.y)) return 0f;
            return (t1 - t0) * Mathf.Sqrt(dx * dx + dz * dz);
        }

        /// <summary>A far tree may not stand here: on or beside a road's
        /// pavement, or inside a building's box.</summary>
        bool TreeBlocked(Vector2 p)
        {
            int ix = Mathf.FloorToInt(p.x / ClearCellM), iz = Mathf.FloorToInt(p.y / ClearCellM);
            for (int dz = -1; dz <= 1; dz++)
            for (int dx = -1; dx <= 1; dx++)
            {
                long k = Key(ix + dx, iz + dz);
                if (anyRoadCells.TryGetValue(k, out var segs))
                    foreach (var sg in segs)
                    {
                        var e = map.edges[sg.x];
                        var a = e.pts[sg.y]; var ab = e.pts[sg.y + 1] - a;
                        float len2 = ab.sqrMagnitude;
                        float t = len2 > 1e-6f ? Mathf.Clamp01(Vector2.Dot(p - a, ab) / len2) : 0f;
                        // a freeway's or trunk's corridor is clear as the land's
                        // crowns are (LandY), not only its pavement
                        float clear = e.cls >= CorridorMinCls ? Mathf.Max(e.PaveHalf + TreeRoadClearM, CorridorM * 0.25f) : e.PaveHalf + TreeRoadClearM;
                        if (Vector2.Distance(p, a + ab * t) < clear) return true;
                    }
                if (lotCells.TryGetValue(k, out var lots))
                    foreach (int i in lots)
                    {
                        var f = map.footprints[i];
                        var d = p - f.centre;
                        var v = new Vector2(-f.u.y, f.u.x);
                        if (Mathf.Abs(Vector2.Dot(d, f.u)) < f.hu + TreeLotClearM && Mathf.Abs(Vector2.Dot(d, v)) < f.hv + TreeLotClearM) return true;
                    }
            }
            return false;
        }

        /// <summary>One chunk's far trees: a jittered point a
        /// <see cref="TreeCellM"/> cell, kept with the canopy's odds (thinned),
        /// its species, height and width as CityTrees picks them.</summary>
        List<FarTree> BuildTreeChunk(int cx, int cz, CityElevation.DemReader dem = null)
        {
            var list = new List<FarTree>(1024);
            int n = Mathf.RoundToInt(ChunkM / TreeCellM);
            float x0 = cx * ChunkM, z0 = cz * ChunkM;
            float odds = TreeCellM * TreeCellM / CityTrees.CrownM2 * TreeThin;
            for (int j = 0; j < n; j++)
            for (int i = 0; i < n; i++)
            {
                int gx = cx * n + i, gz = cz * n + j;
                var p = new Vector2(x0 + (i + 0.15f + 0.7f * Hash(gx, gz * 3 + 1)) * TreeCellM,
                                    z0 + (j + 0.15f + 0.7f * Hash(gx * 7 + 3, gz)) * TreeCellM);
                float f = CityCanopy.Fraction(p.x, p.y);
                if (f < 0.03f || Hash(gx + 101, gz + 57) > Mathf.Min(0.95f, f * odds)) continue;
                if (TreeBlocked(p)) continue;
                bool old = Vector2.Distance(p, map.uptown) < OldCityM;
                bool pine = Hash(gx + 13, gz + 29) < (old ? PineShareOld : PineShare);
                float hs = Hash(gx + 211, gz + 7);
                var cells = pine ? PineCells : old ? OakCells : BroadCells;
                byte cell = cells[Mathf.Min(cells.Length - 1, (int)(Hash(gx + 5, gz + 401) * cells.Length))];
                // a little over the near cards' sizes: a far tree stands for its stand
                float h = (pine ? Mathf.Lerp(15f, 22f, hs) : Mathf.Lerp(11.5f, 16f, hs)) * TreeStandScale;
                list.Add(new FarTree
                {
                    foot = new Vector3(p.x, (dem != null ? dem.BaseY(p.x, p.y) : CityElevation.BaseY(p.x, p.y)) - TreeSinkM, p.y),
                    h = h,
                    w = pine ? h * 0.62f : h,
                    yaw = Hash(gx + 17, gz + 919) * 180f,
                    cell = cell,
                });
            }
            return list;
        }

        readonly List<Vector3> tv = new List<Vector3>(98304), tn = new List<Vector3>(98304);
        readonly List<Vector2> tuv = new List<Vector2>(98304);
        readonly List<int> tt = new List<int>(147456);

        // ---- city-build-hitches (2026-10-29): the far trees' chunks ahead ----
        /// <summary>A far-tree rebuild (the eye into a new chunk) worked out
        /// every chunk in its ring the cache did not hold yet, then laid the
        /// cards: 21-38 ms frames in the editor. A frame that rebuilds nothing
        /// now works out one chunk within the ring's reach of the eye's
        /// neighbouring chunks (a chunk's trees are the map's alone, the same
        /// whenever they are worked out), so a rebuild only lays cards.
        /// PSX_CITY_FARPREFETCH=0: as before.</summary>
        public static bool SliceRebuild = System.Environment.GetEnvironmentVariable("PSX_CITY_FARPREFETCH") != "0";

        bool PrefetchTrees(Vector3 eye)
        {
            float R = TreeRadiusM + ChunkM;
            int ecx = ChunkOf(eye.x), ecz = ChunkOf(eye.z);
            int r = Mathf.CeilToInt(R / ChunkM) + 1;
            for (int dz = -r; dz <= r; dz++)
            for (int dx = -r; dx <= r; dx++)
            {
                int cx = ecx + dx, cz = ecz + dz;
                long k = Key(cx, cz);
                if (trees.ContainsKey(k)) continue;
                float nx = Mathf.Clamp(eye.x, cx * ChunkM, (cx + 1) * ChunkM), nz = Mathf.Clamp(eye.z, cz * ChunkM, (cz + 1) * ChunkM);
                if ((nx - eye.x) * (nx - eye.x) + (nz - eye.z) * (nz - eye.z) > R * R) continue;
                trees[k] = BuildTreeChunk(cx, cz);
                return true;
            }
            return false;
        }

        // ---- city perf round 1 (2026-10-30): the land's chunks ahead too, and workers ----
        /// <summary>A land rebuild (the eye into a new 2 km chunk) built every
        /// chunk of its 9 km ring the cache did not hold, in that one frame -
        /// a ring's new edge is 7-11 chunks of 361 heights each, the canopy and
        /// the nearest far road under every one. A frame with no rebuild and
        /// no tree chunk to work out now works out one land chunk ahead
        /// (nearest first, ahead of the eye before behind it).</summary>
        public static bool PrefetchLand = System.Environment.GetEnvironmentVariable("PSX_CITY_FARLAND") != "0";
        /// <summary>A native player: the far chunks (land and trees) are worked
        /// out on the city's worker threads (<see cref="CityWorker"/>), every
        /// one within reach ahead of need; WebGL keeps the main thread's chunk a
        /// frame. The same builders, the same results (a worker samples the DEM
        /// through a reader of its own).</summary>
        public static bool WorkerChunks = System.Environment.GetEnvironmentVariable("PSX_CITY_FARWORKER") != "0";
        [System.ThreadStatic] static CityElevation.DemReader workerDem;
        static CityElevation.DemReader WorkerDem => workerDem ??= new CityElevation.DemReader();
        readonly HashSet<long> askedLand = new HashSet<long>(), askedTrees = new HashSet<long>();
        const int MaxInFlight = 6;

        /// <summary>The nearest land chunk in (and a chunk past) the land's
        /// reach that is not built yet, ahead first; false when none.</summary>
        bool NextMissing(Vector3 eye, float reach, bool landNotTrees, out int bx, out int bz)
        {
            bx = bz = 0;
            int ecx = ChunkOf(eye.x), ecz = ChunkOf(eye.z);
            int r = Mathf.CeilToInt(reach / ChunkM) + 1;
            float best = float.MaxValue;
            for (int dz = -r; dz <= r; dz++)
            for (int dx = -r; dx <= r; dx++)
            {
                int cx = ecx + dx, cz = ecz + dz;
                long k = Key(cx, cz);
                if (landNotTrees ? land.ContainsKey(k) || askedLand.Contains(k) : trees.ContainsKey(k) || askedTrees.Contains(k)) continue;
                float nx = Mathf.Clamp(eye.x, cx * ChunkM, (cx + 1) * ChunkM), nz = Mathf.Clamp(eye.z, cz * ChunkM, (cz + 1) * ChunkM);
                float d2 = (nx - eye.x) * (nx - eye.x) + (nz - eye.z) * (nz - eye.z);
                if (d2 > reach * reach) continue;
                if (d2 < best) { best = d2; bx = cx; bz = cz; }
            }
            return best < float.MaxValue;
        }

        bool PrefetchLandChunk(Vector3 eye)
        {
            if (!NextMissing(eye, RadiusM + ChunkM, true, out int cx, out int cz)) return false;
            land[Key(cx, cz)] = BuildLandChunk(cx, cz);
            return true;
        }

        /// <summary>A native player: every far chunk within reach that is
        /// neither built nor asked for, handed to the workers (a few in flight
        /// at once); each lands in its table on the main thread.</summary>
        void QueueChunks(Vector3 eye, bool treesOk, bool landOk)
        {
            // the canopy grid and the DEM loaded HERE, on the main thread (their
            // first reads load them; a worker only ever reads them)
            if (!CityCanopy.Loaded) return;
            CityElevation.BaseY(eye.x, eye.z);
            while (askedLand.Count + askedTrees.Count < MaxInFlight)
            {
                if (treesOk && NextMissing(eye, TreeRadiusM + ChunkM, false, out int tx, out int tz)) { AskTreeChunk(tx, tz); continue; }
                if (landOk && NextMissing(eye, RadiusM + ChunkM, true, out int lx, out int lz)) { AskLandChunk(lx, lz); continue; }
                break;
            }
        }

        // (the closures a worker's job needs, made only when one is asked for: a
        // lambda's captured locals put the compiler's closure object at the top of
        // the scope they live in - a loop's body would make one every pass)
        void AskTreeChunk(int tx, int tz)
        {
            long k = Key(tx, tz);
            askedTrees.Add(k);
            List<FarTree> got = null;
            CityWorker.Run(() => got = BuildTreeChunk(tx, tz, WorkerDem), () => { askedTrees.Remove(k); if (got != null && !trees.ContainsKey(k)) trees[k] = got; });
        }

        void AskLandChunk(int lx, int lz)
        {
            long k = Key(lx, lz);
            askedLand.Add(k);
            LandChunk got = null;
            CityWorker.Run(() => got = BuildLandChunk(lx, lz, WorkerDem), () => { askedLand.Remove(k); if (got != null && !land.ContainsKey(k)) land[k] = got; });
        }

        void AskFillTile(long k, int tx, int tz, float per)
        {
            askedFill.Add(k);
            FarTree[] got = null; float[] gr = null;
            CityWorker.Run(() => got = BuildFillTile(tx, tz, out gr, per, WorkerDem),
                           () => { askedFill.Remove(k); if (got != null) { fill[k] = got; fillRank[k] = gr; } });
        }

        // ---- city perf round 1 (2026-10-30; owner: "Trees abruptly stopped") ----
        /// <summary>
        /// THE FAR FOREST'S FILL. The streamed tiles plant their trees at the
        /// canopy's real density (CityTrees: canopy x area / 95 m2) out to the
        /// camera's 500 m far plane, and past it the far tree layer stood one
        /// card a 32 m cell at canopy odds x <see cref="TreeThin"/> - about a
        /// fifth of the cover: a wood ended in a wall 500 m out, and sparse cards
        /// on green land stood behind it. The fill carries the near density on
        /// past the edge: per 16 m square of a 256 m tile, the near rule's
        /// count, hashed points, the near trees' species and sizes, never on a
        /// road or in a building (the far layer's own tests); each with a rank,
        /// and kept while its rank is under the KEEP at its distance - all of
        /// them out to <see cref="FillFullM"/>, none past <see cref="FillToM"/>,
        /// a straight fade between - so the forest thins away over half a
        /// kilometre instead of stopping at a line. Its own small mesh (about
        /// 60k vertices), rebuilt as the eye crosses a tile, kept for the tile
        /// the eye is in (the keep is taken a half-diagonal nearer, so the eye
        /// anywhere in its tile never sees it thinner than its rule). Drawn by
        /// the far trees' own materials past the squeeze's start (PSX/Lit
        /// _SkyFarLand 1), so it never stands over a live tile's own trees.
        /// ?ab=CityFar.ForestFill:0 (PSX_CITY_FARFILL=0): no fill, as before.
        /// </summary>
        public static bool ForestFill = System.Environment.GetEnvironmentVariable("PSX_CITY_FARFILL") != "0";
        public const float FillFullM = 600f, FillToM = 1150f;
        const float FillSquareM = 16f, FillDensity = 0.85f, FillHalfDiagM = 182f, FillInnerSkipM = 230f;
        static float FillReachM => Application.isMobilePlatform ? 800f : FillToM;
        readonly Dictionary<long, FarTree[]> fill = new Dictionary<long, FarTree[]>();
        readonly Dictionary<long, float[]> fillRank = new Dictionary<long, float[]>();
        readonly HashSet<long> askedFill = new HashSet<long>();
        Mesh fillMesh;
        MeshRenderer[] fillR;
        long fillAt = long.MinValue;
        int fillShown;
        public int FillShown => fillShown;
        static long TileKeyOf(int tx, int tz) => ((long)tx << 24) ^ (tz & 0xFFFFFF);

        /// <summary>One tile's fill trees (and their ranks): the near rule's
        /// count per 16 m square, a hashed point each.</summary>
        /// <param name="per">Trees a fully wooded 16 m square stands (the
        /// near rule x the device's density: <see cref="FillPer"/>, read on
        /// the main thread).</param>
        FarTree[] BuildFillTile(int tx, int tz, out float[] ranks, float per, CityElevation.DemReader dem = null)
        {
            var list = new List<FarTree>(512);
            var rk = new List<float>(512);
            float T = CityMeshes.TileSize;
            int n = Mathf.RoundToInt(T / FillSquareM);
            float x0 = tx * T, z0 = tz * T;
            for (int j = 0; j < n; j++)
            for (int i = 0; i < n; i++)
            {
                int gx = tx * n + i, gz = tz * n + j;
                float f = CityCanopy.Fraction(x0 + (i + 0.5f) * FillSquareM, z0 + (j + 0.5f) * FillSquareM);
                if (f < 0.03f) continue;
                float want = f * per;
                int count = Mathf.FloorToInt(want) + (Hash(gx + 7001, gz + 913) < want - Mathf.Floor(want) ? 1 : 0);
                for (int k = 0; k < count && k < 4; k++)
                {
                    var p = new Vector2(x0 + (i + 0.1f + 0.8f * Hash(gx * 5 + k, gz * 3 + 11)) * FillSquareM,
                                        z0 + (j + 0.1f + 0.8f * Hash(gx * 3 + 17, gz * 5 + k)) * FillSquareM);
                    if (TreeBlocked(p)) continue;
                    int hx = gx * 4 + k, hz = gz;
                    bool old = Vector2.Distance(p, map.uptown) < OldCityM;
                    bool pine = Hash(hx + 13, hz + 29) < (old ? PineShareOld : PineShare);
                    float hs = Hash(hx + 211, hz + 7);
                    var cells = pine ? PineCells : old ? OakCells : BroadCells;
                    byte cell = cells[Mathf.Min(cells.Length - 1, (int)(Hash(hx + 5, hz + 401) * cells.Length))];
                    // the near trees' own sizes (CityTrees' heights): the fill IS the near wood
                    float h = pine ? Mathf.Lerp(15f, 22f, hs) : Mathf.Lerp(11.5f, 16f, hs);
                    list.Add(new FarTree
                    {
                        foot = new Vector3(p.x, (dem != null ? dem.BaseY(p.x, p.y) : CityElevation.BaseY(p.x, p.y)) - TreeSinkM, p.y),
                        h = h, w = pine ? h * 0.62f : h, yaw = Hash(hx + 17, hz + 919) * 180f, cell = cell,
                    });
                    rk.Add(Hash(hx + 3011, hz + 5381));
                }
            }
            ranks = rk.ToArray();
            return list.ToArray();
        }

        /// <summary>The keep at a distance: all to FillFullM, none past FillToM.</summary>
        static float FillKeep(float d) => d <= FillFullM ? 1f : d >= FillReachM ? 0f : 1f - (d - FillFullM) / (FillReachM - FillFullM);
        static float FillPer => FillSquareM * FillSquareM / CityTrees.CrownM2 * FillDensity * CityTrees.Density;
        bool fillStale;

        /// <summary>A frame's share of the fill: the tiles it reaches worked
        /// out (a tile a frame on the main thread; every one ahead on the
        /// workers), and the mesh rebuilt when the eye is in a new tile and
        /// every tile it reaches is there.</summary>
        void StepFill(Vector3 eye, ref int budget)
        {
            // a staged rebuild under way takes the frame's share first
            if (fillStaging && budget > 0) { StepFillStage(); budget--; }
            float T = CityMeshes.TileSize;
            int etx = Mathf.FloorToInt(eye.x / T), etz = Mathf.FloorToInt(eye.z / T);
            long at = TileKeyOf(etx, etz);
            float cx = (etx + 0.5f) * T, cz = (etz + 0.5f) * T;
            int r = Mathf.CeilToInt((FillReachM + FillHalfDiagM) / T) + 1;
            bool missing = false;
            float per = FillPer;
            for (int dz = -r; dz <= r; dz++)
            for (int dx = -r; dx <= r; dx++)
            {
                int tx = etx + dx, tz = etz + dz;
                long k = TileKeyOf(tx, tz);
                if (fill.ContainsKey(k)) continue;
                if (!FillTileInReach(tx, tz, cx, cz)) continue;
                missing = true;
                if (askedFill.Contains(k)) continue;
                if (WorkerChunks && CityWorker.Threaded)
                {
                    if (askedFill.Count >= MaxInFlight || !CityCanopy.Loaded) continue;
                    CityElevation.BaseY(eye.x, eye.z);
                    AskFillTile(k, tx, tz, per);
                }
                else if (budget > 0)
                {
                    fill[k] = BuildFillTile(tx, tz, out var rr, per);
                    fillRank[k] = rr;
                    budget--;
                }
            }
            if (budget <= 0) return;
            if (at != fillAt)
            {
                // a new tile: built when every tile in reach is there - the
                // old mesh (a tile off) serves meanwhile - or at once when there
                // is no old mesh or the eye has moved further than a tile on
                if (missing && fillShown > 0 && Mathf.Abs(TileXOf(fillAt) - etx) <= 1 && Mathf.Abs(TileZOf(fillAt) - etz) <= 1) return;
            }
            else if (!fillStale || missing) return;
            RebuildFill(etx, etz);
            fillStale = missing;
            budget--;
            // the tiles far behind forgotten
            List<long> drop = null;
            foreach (var kv in fill)
                if (Mathf.Abs(TileXOf(kv.Key) - etx) > r + 2 || Mathf.Abs(TileZOf(kv.Key) - etz) > r + 2) (drop ??= new List<long>()).Add(kv.Key);
            if (drop != null) foreach (var k in drop) { fill.Remove(k); fillRank.Remove(k); }
        }

        static int TileXOf(long k) => (int)(k >> 24);
        static int TileZOf(long k) => (int)((k << 40) >> 40);

        /// <summary>Does any part of a tile lie in the fill's band round the
        /// eye's tile centre (the half-diagonal both ways)?</summary>
        static bool FillTileInReach(int tx, int tz, float cx, float cz)
        {
            float T = CityMeshes.TileSize;
            float nx = Mathf.Clamp(cx, tx * T, (tx + 1) * T) - cx, nz = Mathf.Clamp(cz, tz * T, (tz + 1) * T) - cz;
            float dNear = Mathf.Sqrt(nx * nx + nz * nz);
            float fx = Mathf.Max(Mathf.Abs(tx * T - cx), Mathf.Abs((tx + 1) * T - cx)), fz = Mathf.Max(Mathf.Abs(tz * T - cz), Mathf.Abs((tz + 1) * T - cz));
            float dFar = Mathf.Sqrt(fx * fx + fz * fz);
            return dNear - FillHalfDiagM < FillReachM && dFar + FillHalfDiagM > FillInnerSkipM;
        }

        /// <summary>A tool's shot (edit mode): every tile in reach now, and the mesh.</summary>
        void FillNow(Vector3 eye)
        {
            int big = int.MaxValue;
            float T = CityMeshes.TileSize;
            int etx = Mathf.FloorToInt(eye.x / T), etz = Mathf.FloorToInt(eye.z / T);
            fillAt = long.MinValue;
            int r = Mathf.CeilToInt((FillReachM + FillHalfDiagM) / T) + 1;
            for (int dz = -r; dz <= r; dz++)
            for (int dx = -r; dx <= r; dx++)
            {
                long k = TileKeyOf(etx + dx, etz + dz);
                if (fill.ContainsKey(k) || !FillTileInReach(etx + dx, etz + dz, (etx + 0.5f) * T, (etz + 0.5f) * T)) continue;
                fill[k] = BuildFillTile(etx + dx, etz + dz, out var rr, FillPer);
                fillRank[k] = rr;
            }
            StepFill(eye, ref big);
        }

        readonly List<Vector3> fv = new List<Vector3>(65536), fn = new List<Vector3>(65536);
        readonly List<Vector2> fuv = new List<Vector2>(65536);
        readonly List<int> ft = new List<int>(98304);

        /// <summary>The fill's mesh for the eye's tile: every fill tree in reach
        /// whose rank is under its keep, the keep taken a half-diagonal nearer
        /// than its distance from the tile's centre.</summary>
        // the fill's own staging (as StagedTrees): its tiles' cards a share a
        // frame into the second mesh, an attribute a frame, then the swap
        Mesh fillBack;
        MeshFilter[] fillMf;
        bool fillStaging;
        int fillStageAt, fillUpload, fillStageTx, fillStageTz;
        readonly List<long> fillStageKeys = new List<long>(256);

        void RebuildFill(int etx, int etz)
        {
            if (StagedTrees && Application.isPlaying && fillShown > 0 && fillMf != null)
            {
                // staged behind the shown fill
                fillAt = TileKeyOf(etx, etz);
                fillStaging = true; fillStageAt = 0; fillUpload = 0; fillStageTx = etx; fillStageTz = etz;
                fillStageKeys.Clear();
                int rr = Mathf.CeilToInt((FillReachM + FillHalfDiagM) / CityMeshes.TileSize) + 1;
                for (int dz = -rr; dz <= rr; dz++)
                for (int dx = -rr; dx <= rr; dx++) fillStageKeys.Add(TileKeyOf(etx + dx, etz + dz));
                fv.Clear(); fn.Clear(); fuv.Clear(); ft.Clear();
                return;
            }
            fillStaging = false;
            RebuildFillWhole(etx, etz);
        }

        /// <summary>One frame's share of a staged fill rebuild (true: swapped).</summary>
        bool StepFillStage()
        {
            if (!fillStaging) return false;
            float T = CityMeshes.TileSize;
            var c = new Vector2((fillStageTx + 0.5f) * T, (fillStageTz + 0.5f) * T);
            if (fillStageAt < fillStageKeys.Count)
            {
                var clock = System.Diagnostics.Stopwatch.StartNew();
                while (fillStageAt < fillStageKeys.Count && clock.Elapsed.TotalMilliseconds < StageMs)
                {
                    long k = fillStageKeys[fillStageAt++];
                    if (fill.TryGetValue(k, out var trees) && fillRank.TryGetValue(k, out var ranks)) AppendFillCards(trees, ranks, c);
                }
                return false;
            }
            if (fillBack == null) { fillBack = new Mesh { name = "CityFarTreeFill", indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 }; fillBack.MarkDynamic(); }
            switch (fillUpload++)
            {
                case 0: fillBack.Clear(); fillBack.SetVertices(fv); return false;
                case 1: fillBack.SetNormals(fn); return false;
                case 2: fillBack.SetUVs(0, fuv); return false;
            }
            fillBack.SetTriangles(ft, 0, false);
            fillBack.bounds = new Bounds(new Vector3(c.x, 0f, c.y), Vector3.one * 1e5f);
            (fillMesh, fillBack) = (fillBack, fillMesh);
            foreach (var mf in fillMf) if (mf != null) mf.sharedMesh = fillMesh;
            fillShown = fv.Count / 8;
            fillStaging = false;
            return true;
        }

        void AppendFillCards(FarTree[] trees, float[] ranks, Vector2 c)
        {
            const float pad = 1.5f / 512f;
            for (int q = 0; q < trees.Length; q++)
            {
                var t = trees[q];
                float d = Vector2.Distance(new Vector2(t.foot.x, t.foot.z), c);
                if (d + FillHalfDiagM < FillInnerSkipM) continue;
                if (ranks[q] >= FillKeep(Mathf.Max(0f, d - FillHalfDiagM))) continue;
                int col = t.cell % 4, row = t.cell / 4;
                float u0 = col * 0.25f + pad, u1 = (col + 1) * 0.25f - pad;
                float v0 = row * 0.25f + pad, v1 = (row + 1) * 0.25f - pad;
                for (int cq = 0; cq < 2; cq++)
                {
                    float a = (t.yaw + cq * 90f) * Mathf.Deg2Rad;
                    float ca = Mathf.Cos(a), sa = Mathf.Sin(a);
                    var half = new Vector3(ca, 0f, sa) * (t.w * 0.5f);
                    int v = fv.Count;
                    fv.Add(t.foot - half); fv.Add(t.foot - half + Vector3.up * t.h);
                    fv.Add(t.foot + half + Vector3.up * t.h); fv.Add(t.foot + half);
                    var nrm = new Vector3(sa, 0f, -ca);
                    fn.Add(nrm); fn.Add(nrm); fn.Add(nrm); fn.Add(nrm);
                    fuv.Add(new Vector2(u0, v0)); fuv.Add(new Vector2(u0, v1));
                    fuv.Add(new Vector2(u1, v1)); fuv.Add(new Vector2(u1, v0));
                    ft.Add(v); ft.Add(v + 1); ft.Add(v + 2);
                    ft.Add(v); ft.Add(v + 2); ft.Add(v + 3);
                }
            }
        }

        void RebuildFillWhole(int etx, int etz)
        {
            float T = CityMeshes.TileSize;
            fillAt = TileKeyOf(etx, etz);
            var c = new Vector2((etx + 0.5f) * T, (etz + 0.5f) * T);
            fv.Clear(); fn.Clear(); fuv.Clear(); ft.Clear();
            const float pad = 1.5f / 512f;
            int r = Mathf.CeilToInt((FillReachM + FillHalfDiagM) / T) + 1;
            for (int dz = -r; dz <= r; dz++)
            for (int dx = -r; dx <= r; dx++)
            {
                long k = TileKeyOf(etx + dx, etz + dz);
                if (!fill.TryGetValue(k, out var trees) || !fillRank.TryGetValue(k, out var ranks)) continue;
                for (int q = 0; q < trees.Length; q++)
                {
                    var t = trees[q];
                    float d = Vector2.Distance(new Vector2(t.foot.x, t.foot.z), c);
                    if (d + FillHalfDiagM < FillInnerSkipM) continue;   // always inside the live ring's own trees
                    if (ranks[q] >= FillKeep(Mathf.Max(0f, d - FillHalfDiagM))) continue;
                    int col = t.cell % 4, row = t.cell / 4;
                    float u0 = col * 0.25f + pad, u1 = (col + 1) * 0.25f - pad;
                    float v0 = row * 0.25f + pad, v1 = (row + 1) * 0.25f - pad;
                    for (int cq = 0; cq < 2; cq++)
                    {
                        float a = (t.yaw + cq * 90f) * Mathf.Deg2Rad;
                        float ca = Mathf.Cos(a), sa = Mathf.Sin(a);
                        var half = new Vector3(ca, 0f, sa) * (t.w * 0.5f);
                        int v = fv.Count;
                        fv.Add(t.foot - half); fv.Add(t.foot - half + Vector3.up * t.h);
                        fv.Add(t.foot + half + Vector3.up * t.h); fv.Add(t.foot + half);
                        var nrm = new Vector3(sa, 0f, -ca);
                        fn.Add(nrm); fn.Add(nrm); fn.Add(nrm); fn.Add(nrm);
                        fuv.Add(new Vector2(u0, v0)); fuv.Add(new Vector2(u0, v1));
                        fuv.Add(new Vector2(u1, v1)); fuv.Add(new Vector2(u1, v0));
                        ft.Add(v); ft.Add(v + 1); ft.Add(v + 2);
                        ft.Add(v); ft.Add(v + 2); ft.Add(v + 3);
                    }
                }
            }
            fillShown = fv.Count / 8;
            fillMesh.Clear();
            fillMesh.SetVertices(fv);
            fillMesh.SetNormals(fn);
            fillMesh.SetUVs(0, fuv);
            fillMesh.SetTriangles(ft, 0, false);
            fillMesh.bounds = new Bounds(new Vector3(c.x, 0f, c.y), Vector3.one * 1e5f);
        }

        // ---- city perf round 1 (2026-10-30): the far trees' mesh built behind the one shown ----
        /// <summary>A far-tree rebuild (the eye into a new 2 km chunk) laid
        /// some 15k trees' cards into lists and uploaded 116k vertices in ONE
        /// frame (10.5 ms in the editor, the perf tour; a browser pays two to
        /// three times that). In play it is now staged: the cards of a chunk
        /// or two a frame (<see cref="StageMs"/>) into a second mesh, uploaded
        /// an attribute a frame, then the two swap - the old forest stands until
        /// the new one is whole (the eye has just crossed a chunk line: the old
        /// one still reaches 2 km round it). The same cards. ?ab=CityFar.StagedTrees:0:
        /// in one frame, as before.</summary>
        public static bool StagedTrees = System.Environment.GetEnvironmentVariable("PSX_CITY_FARSTAGE") != "0";
        /// <summary>City perf round 1: the far lights' table is not rebuilt
        /// while the street lights are off (by day). ?ab=CityFar.DayLightsIdle:0: as before.</summary>
        public static bool DayLightsIdle = System.Environment.GetEnvironmentVariable("PSX_CITY_FARLIGHTSDAY") != "0";
        const double StageMs = 1.5;
        Mesh treeBack;
        MeshFilter[] treeMf;
        bool treeStaging;
        int treeStageAt, treeUpload;
        readonly List<long> treeStageKeys = new List<long>(64);

        void StartTreeStage(Vector3 eye, long at)
        {
            treeAt = at;
            treeStaging = true; treeStageAt = 0; treeUpload = 0;
            treeStageKeys.Clear();
            float R = TreeRadiusM;
            int ecx = ChunkOf(eye.x), ecz = ChunkOf(eye.z);
            int r = Mathf.CeilToInt(R / ChunkM) + 1;
            for (int dz = -r; dz <= r; dz++)
            for (int dx = -r; dx <= r; dx++)
            {
                int cx = ecx + dx, cz = ecz + dz;
                float nx = Mathf.Clamp(eye.x, cx * ChunkM, (cx + 1) * ChunkM), nz = Mathf.Clamp(eye.z, cz * ChunkM, (cz + 1) * ChunkM);
                if ((nx - eye.x) * (nx - eye.x) + (nz - eye.z) * (nz - eye.z) > R * R) continue;
                treeStageKeys.Add(Key(cx, cz));
            }
            tv.Clear(); tn.Clear(); tuv.Clear(); tt.Clear();
        }

        /// <summary>One frame's share of the staged rebuild; true when it swapped.</summary>
        bool StepTreeStage()
        {
            if (!treeStaging) return false;
            if (treeStageAt < treeStageKeys.Count)
            {
                var clock = System.Diagnostics.Stopwatch.StartNew();
                while (treeStageAt < treeStageKeys.Count && clock.Elapsed.TotalMilliseconds < StageMs)
                {
                    long k = treeStageKeys[treeStageAt++];
                    if (!trees.TryGetValue(k, out var list)) { list = BuildTreeChunk((int)(k >> 24), (int)((k << 40) >> 40)); trees[k] = list; }
                    AppendTreeCards(list);
                }
                return false;
            }
            if (treeBack == null) { treeBack = new Mesh { name = "CityFarTrees", indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 }; treeBack.MarkDynamic(); }
            switch (treeUpload++)
            {
                case 0: treeBack.Clear(); treeBack.SetVertices(tv); return false;
                case 1: treeBack.SetNormals(tn); return false;
                case 2: treeBack.SetUVs(0, tuv); return false;
            }
            treeBack.SetTriangles(tt, 0, false);
            treeBack.RecalculateBounds();
            (treeMesh, treeBack) = (treeBack, treeMesh);
            if (treeMf != null) foreach (var mf in treeMf) if (mf != null) mf.sharedMesh = treeMesh;
            treesShown = tv.Count / 8;
            treeStaging = false;
            return true;
        }

        /// <summary>A chunk's far trees as cards (CityTrees.BuildMesh's, the same atlas cells).</summary>
        void AppendTreeCards(List<FarTree> list)
        {
            const float pad = 1.5f / 512f;
            foreach (var t in list)
            {
                int col = t.cell % 4, row = t.cell / 4;
                float u0 = col * 0.25f + pad, u1 = (col + 1) * 0.25f - pad;
                float v0 = row * 0.25f + pad, v1 = (row + 1) * 0.25f - pad;
                for (int q = 0; q < 2; q++)
                {
                    float a = (t.yaw + q * 90f) * Mathf.Deg2Rad;
                    float ca = Mathf.Cos(a), sa = Mathf.Sin(a);
                    var half = new Vector3(ca, 0f, sa) * (t.w * 0.5f);
                    int v = tv.Count;
                    tv.Add(t.foot - half); tv.Add(t.foot - half + Vector3.up * t.h);
                    tv.Add(t.foot + half + Vector3.up * t.h); tv.Add(t.foot + half);
                    var nrm = new Vector3(sa, 0f, -ca);
                    tn.Add(nrm); tn.Add(nrm); tn.Add(nrm); tn.Add(nrm);
                    tuv.Add(new Vector2(u0, v0)); tuv.Add(new Vector2(u0, v1));
                    tuv.Add(new Vector2(u1, v1)); tuv.Add(new Vector2(u1, v0));
                    tt.Add(v); tt.Add(v + 1); tt.Add(v + 2);
                    tt.Add(v); tt.Add(v + 2); tt.Add(v + 3);
                }
            }
        }

        void RebuildTrees(Vector3 eye, long at)
        {
            treeStaging = false;
            treeAt = at;
            float R = TreeRadiusM;
            int ecx = ChunkOf(eye.x), ecz = ChunkOf(eye.z);
            int r = Mathf.CeilToInt(R / ChunkM) + 1;
            tv.Clear(); tn.Clear(); tuv.Clear(); tt.Clear();
            const float pad = 1.5f / 512f;
            for (int dz = -r; dz <= r; dz++)
            for (int dx = -r; dx <= r; dx++)
            {
                int cx = ecx + dx, cz = ecz + dz;
                float nx = Mathf.Clamp(eye.x, cx * ChunkM, (cx + 1) * ChunkM), nz = Mathf.Clamp(eye.z, cz * ChunkM, (cz + 1) * ChunkM);
                if ((nx - eye.x) * (nx - eye.x) + (nz - eye.z) * (nz - eye.z) > R * R) continue;
                long k = Key(cx, cz);
                if (!trees.TryGetValue(k, out var list)) { list = BuildTreeChunk(cx, cz); trees[k] = list; }
                foreach (var t in list)
                {
                    // CityTrees.BuildMesh's cards, the same atlas cells
                    int col = t.cell % 4, row = t.cell / 4;
                    float u0 = col * 0.25f + pad, u1 = (col + 1) * 0.25f - pad;
                    float v0 = row * 0.25f + pad, v1 = (row + 1) * 0.25f - pad;
                    for (int q = 0; q < 2; q++)
                    {
                        float a = (t.yaw + q * 90f) * Mathf.Deg2Rad;
                        float ca = Mathf.Cos(a), sa = Mathf.Sin(a);
                        var half = new Vector3(ca, 0f, sa) * (t.w * 0.5f);
                        int v = tv.Count;
                        tv.Add(t.foot - half); tv.Add(t.foot - half + Vector3.up * t.h);
                        tv.Add(t.foot + half + Vector3.up * t.h); tv.Add(t.foot + half);
                        var nrm = new Vector3(sa, 0f, -ca);
                        tn.Add(nrm); tn.Add(nrm); tn.Add(nrm); tn.Add(nrm);
                        tuv.Add(new Vector2(u0, v0)); tuv.Add(new Vector2(u0, v1));
                        tuv.Add(new Vector2(u1, v1)); tuv.Add(new Vector2(u1, v0));
                        tt.Add(v); tt.Add(v + 1); tt.Add(v + 2);
                        tt.Add(v); tt.Add(v + 2); tt.Add(v + 3);
                    }
                }
            }
            treesShown = tv.Count / 8;
            treeMesh.Clear();
            treeMesh.SetVertices(tv);
            treeMesh.SetNormals(tn);
            treeMesh.SetUVs(0, tuv);
            treeMesh.SetTriangles(tt, 0, false);
            treeMesh.RecalculateBounds();
        }

        // ------------------------------------------------------------------
        //  THE FAR LIGHTS
        // ------------------------------------------------------------------
        /// <summary>A light: a lamp (<see cref="ModeLamp"/>, always) or a
        /// window dot of a class's mode with its rank (THE CLOCK'S WINDOWS).</summary>
        void AddLight(Vector3 p, Color c, float gain, float size, float mode = ModeLamp, float rank = 0f)
        {
            long k = Key(ChunkOf(p.x), ChunkOf(p.z));
            if (!lights.TryGetValue(k, out var list)) { list = new List<FarLight>(256); lights[k] = list; }
            // the rank's quarter in the alpha, FLOORED: a dot the table holds
            // (rank under the hour's share) is never hidden by PSX/Halo's compare
            byte a = mode == ModeLamp ? (byte)255 : (byte)Mathf.Clamp(Mathf.FloorToInt(rank * 0.25f * 255f), 0, 254);
            list.Add(new FarLight
            {
                p = p,
                c = new Color32((byte)Mathf.RoundToInt(Mathf.Clamp01(c.r * gain) * 255f), (byte)Mathf.RoundToInt(Mathf.Clamp01(c.g * gain) * 255f),
                                (byte)Mathf.RoundToInt(Mathf.Clamp01(c.b * gain) * 255f), a),
                size = size,
                mode = mode,
                rank = rank,
            });
        }

        /// <summary>The hour's share a window dot of <paramref name="mode"/>
        /// shows under (in its late-night shares), from _PSXWinOccupancy;
        /// lamps always.</summary>
        static float ShowUnder(float mode, Vector4 occ)
        {
            if (mode == ModeLamp) return float.MaxValue;
            if (mode == ModeOffice) return Mathf.Min(occ.x / PSXGlobals.WinOccNight, FarOfficeCap);
            if (mode == ModeHome || mode == ModeBoxHome) return occ.y;
            return occ.z;
        }

        /// <summary>The hour's occupancy as PSX/Halo reads it (the late night's
        /// when no hour has set it).</summary>
        static Vector4 Occupancy()
        {
            var v = Shader.GetGlobalVector(OccupancyId);
            return v.sqrMagnitude < 1e-8f ? new Vector4(PSXGlobals.WinOccNight, 1f, 1f, 0f) : v;
        }
        static readonly int OccupancyId = Shader.PropertyToID("_PSXWinOccupancy");
        Vector4 lightOcc = new Vector4(-1f, -1f, -1f, -1f);

        static float Hash(int a, int b)
        {
            unchecked
            {
                uint h = (uint)a * 2654435761u ^ (uint)b * 2246822519u;
                h ^= h >> 15; h *= 2246822519u; h ^= h >> 13; h *= 3266489917u; h ^= h >> 16;
                return (h & 0xFFFFFF) / 16777216f;
            }
        }

        void BuildLights(ICollection<int> skylineOutlines, Dictionary<long, List<CityBuildings.B>> boxes)
        {
            // the street lamps: the tiles' own plan, post for post (the far
            // dots take the bulb's sRGB numbers as they are; a mercury-vapour
            // street's take its head's the same way, at the bulb's luminance)
            var mercFar = StreetLights.MercuryLamp;
            foreach (var e in map.edges)
            {
                if (!CityMeshes.FarLampPlan(map, e, out float gap, out float height, out bool outsideOnly)) continue;
                bool street = e.cls <= 1;
                float gain = street ? StreetLampGain : e.cls >= 4 ? 1f : ArterialLampGain;
                bool merc = CityMeshes.MercuryStreet(e);
                int count = Mathf.Max(1, Mathf.RoundToInt(e.length / gap));
                float step = e.length / count;
                float lateral = e.PaveHalf + 1.0f;
                for (int k = 0; k < count; k++)
                {
                    if (street && (k & 1) == 1) continue;
                    float s = (k + 0.5f) * step;
                    var p = e.PointAt(s);
                    var t = e.TangentAt(s);
                    if (t.sqrMagnitude < 1e-6f) continue;
                    t.Normalize();
                    var right = new Vector2(t.y, -t.x);
                    float side = outsideOnly ? 1f : ((k + e.index) & 1) == 0 ? -1f : 1f;
                    var q = p + right * (side * lateral);
                    // (the 1990s city: a mercury-vapour street's heads, at the bulb's luminance)
                    AddLight(new Vector3(q.x, e.YAt(s) + height, q.y), merc ? mercFar : StreetLights.Bulb, gain, LampSize);
                    LampCount++;
                }
            }

            // the lit windows of what the skyline does not draw: the real
            // footprints (an outline drawn by its parts still has windows)...
            var fs = map.footprints;
            for (int i = 0; i < fs.Length; i++)
            {
                var f = fs[i];
                if (f.part || f.replaced || f.pts == null || f.pts.Length < 3) continue;
                if (skylineOutlines != null && skylineOutlines.Contains(i)) continue;
                float ground = CityElevation.BaseY(f.centre.x, f.centre.y);
                if (f.style == 3 || f.gable)
                {
                    // a house: a lamp in one window, some nights (more in the evening)
                    if (Hash(i, 1) > HouseLit * HomeMax) continue;
                    var at = OnOutline(f.pts, Hash(i, 2), Hash(i, 3));
                    AddLight(new Vector3(at.x, ground + (Hash(i, 4) < 0.6f ? 1.8f : 4.6f), at.y), WinWarm, 0.60f, WindowSize, ModeHome, Hash(i, 1) / HouseLit);
                    WindowCount++;
                    continue;
                }
                bool shop = f.style == 4;
                bool home = f.use == 2;
                int storeys = Mathf.Clamp(Mathf.RoundToInt(f.h / StoreyM), 1, 16);
                int stackH = 1 + (int)(Hash(i, 700) * 3f);
                float perim = 0f;
                for (int k = 0; k < f.pts.Length; k++) perim += Vector2.Distance(f.pts[k], f.pts[(k + 1) % f.pts.Length]);
                int per = Mathf.Clamp(Mathf.RoundToInt(perim / 40f), 1, 4);
                for (int st = 0; st < storeys; st++)
                for (int u = 0; u < per; u++)
                {
                    int salt = st * 8 + u;
                    bool shopFloor = shop && st == 0;
                    float pLit = shopFloor ? ShopLit : OfficeLit;
                    float mode = shopFloor ? ModeShop : home ? ModeHome : ModeOffice;
                    float h = Hash(i, 100 + salt);
                    if (h > pLit * (shopFloor ? 1f : home ? HomeMax : FarOfficeCap)) continue;
                    var at = OnOutline(f.pts, Hash(i, 200 + salt), Hash(i, 300 + salt));
                    var col = OfficeTube(i, st / stackH, home) ? WinTube : WinOffice;
                    AddLight(new Vector3(at.x, ground + (st + 0.45f) * StoreyM, at.y), col, shopFloor ? 0.70f : 0.55f, WindowSize, mode, h / pLit);
                    WindowCount++;
                }
            }

            // ...and the frontage boxes and houses the tiles place (CityBuildings)
            if (boxes != null)
            {
                int n = 0;
                foreach (var kv in boxes)
                foreach (var bx in kv.Value)
                {
                    n++;
                    if (bx.kind != 0 && !bx.gable) continue;   // a prop model: its own look
                    float pLit = bx.gable ? HouseLit : BoxLit;
                    float hb = Hash(n, 7);
                    if (hb > pLit * (bx.gable ? HomeMax : 1f)) continue;
                    float ang = Hash(n, 8) * Mathf.PI * 2f;
                    float reach = 0.5f * Mathf.Max(bx.w, bx.d);
                    var at = bx.pos + new Vector2(Mathf.Cos(ang), Mathf.Sin(ang)) * reach;
                    float ground = CityElevation.BaseY(bx.pos.x, bx.pos.y);
                    bool upstairs = bx.h > 5f && Hash(n, 9) < 0.4f;
                    AddLight(new Vector3(at.x, ground + (upstairs ? 4.6f : 1.8f), at.y), bx.gable ? WinWarm : WinShop, bx.gable ? 0.60f : 0.70f, WindowSize,
                             bx.gable ? ModeBoxHome : ModeBoxShop, hb / pLit);
                    WindowCount++;
                }
            }
        }

        /// <summary>A point on a polygon's outline, edge chosen by
        /// <paramref name="he"/> (weighted by length), along it by
        /// <paramref name="ht"/>, a little outside it.</summary>
        static Vector2 OnOutline(Vector2[] pts, float he, float ht)
        {
            int n = pts.Length;
            float perim = 0f;
            for (int k = 0; k < n; k++) perim += Vector2.Distance(pts[k], pts[(k + 1) % n]);
            float want = he * perim;
            for (int k = 0; k < n; k++)
            {
                var a = pts[k]; var b = pts[(k + 1) % n];
                float len = Vector2.Distance(a, b);
                if (want <= len || k == n - 1)
                {
                    var d = len > 1e-4f ? (b - a) / len : Vector2.right;
                    // outward for a counter-clockwise outline: the edge turned clockwise
                    return Vector2.Lerp(a, b, Mathf.Lerp(0.1f, 0.9f, ht)) + new Vector2(d.y, -d.x) * 0.4f;
                }
                want -= len;
            }
            return pts[0];
        }

        readonly List<Vector3> gv = new List<Vector3>(65536);
        readonly List<Vector2> gu0 = new List<Vector2>(65536), gu1 = new List<Vector2>(65536);
        readonly List<Color32> gc = new List<Color32>(65536);
        readonly List<int> gt = new List<int>(98304);

        void RebuildLights(Vector3 eye, long at)
        {
            lightAt = at;
            var occ = lightOcc = Occupancy();
            float showOffice = ShowUnder(ModeOffice, occ), showHome = ShowUnder(ModeHome, occ), showShop = ShowUnder(ModeShop, occ);
            float R = LightRadiusM;
            int ecx = ChunkOf(eye.x), ecz = ChunkOf(eye.z);
            int r = Mathf.CeilToInt(R / ChunkM) + 1;
            gv.Clear(); gu0.Clear(); gu1.Clear(); gc.Clear(); gt.Clear();
            for (int dz = -r; dz <= r; dz++)
            for (int dx = -r; dx <= r; dx++)
            {
                int cx = ecx + dx, cz = ecz + dz;
                float nx = Mathf.Clamp(eye.x, cx * ChunkM, (cx + 1) * ChunkM), nz = Mathf.Clamp(eye.z, cz * ChunkM, (cz + 1) * ChunkM);
                if ((nx - eye.x) * (nx - eye.x) + (nz - eye.z) * (nz - eye.z) > R * R) continue;
                if (!lights.TryGetValue(Key(cx, cz), out var list)) continue;
                foreach (var l in list)
                {
                    // the hour's window dots only (THE CLOCK'S WINDOWS)
                    if (l.mode != ModeLamp && l.rank >= (l.mode == ModeOffice ? showOffice : l.mode == ModeHome || l.mode == ModeBoxHome ? showHome : showShop)) continue;
                    int v = gv.Count;
                    gv.Add(l.p); gv.Add(l.p); gv.Add(l.p); gv.Add(l.p);
                    gu0.Add(new Vector2(0f, 0f)); gu0.Add(new Vector2(1f, 0f)); gu0.Add(new Vector2(1f, 1f)); gu0.Add(new Vector2(0f, 1f));
                    // a footprint's window (-0.70..-0.80): PSX/Halo hands it over to
                    // the proxies' own lit windows inside _PSXProxyFarM (CityProxies)
                    var u1 = new Vector2(l.size, l.mode);
                    gu1.Add(u1); gu1.Add(u1); gu1.Add(u1); gu1.Add(u1);
                    gc.Add(l.c); gc.Add(l.c); gc.Add(l.c); gc.Add(l.c);
                    gt.Add(v); gt.Add(v + 1); gt.Add(v + 2); gt.Add(v); gt.Add(v + 2); gt.Add(v + 3);
                }
            }
            lightsShown = gv.Count / 4;
            lightMesh.Clear();
            lightMesh.SetVertices(gv);
            lightMesh.SetUVs(0, gu0);
            lightMesh.SetUVs(1, gu1);
            lightMesh.SetColors(gc);
            lightMesh.SetTriangles(gt, 0, false);
            lightMesh.RecalculateBounds();
        }

        void OnDestroy()
        {
            if (landMesh != null) Kill(landMesh);
            if (treeMesh != null) Kill(treeMesh);
            // city perf round 1: the staged meshes and the fill's
            if (treeBack != null) Kill(treeBack);
            if (fillMesh != null) Kill(fillMesh);
            if (fillBack != null) Kill(fillBack);
            if (treeMats != null) foreach (var m in treeMats) if (m != null) Kill(m);
            if (lightMesh != null) Kill(lightMesh);
            if (lightMat != null) Kill(lightMat);
            if (landMats != null) foreach (var m in landMats) if (m != null) Kill(m);
        }

        static void Kill(Object o)
        {
            if (Application.isPlaying) Destroy(o); else DestroyImmediate(o);
        }
    }
}
