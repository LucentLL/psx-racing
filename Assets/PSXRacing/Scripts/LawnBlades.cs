using System.Collections.Generic;
using PSXRacing.City;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace PSXRacing
{
    /// <summary>
    /// (grass 12-22, LAB "lawnblades") REAL GRASS BLADES ON THE MOWN LAWN BESIDE THE ROAD. The owner, 12-21: "Grass still looks low
    /// res and extremely large (blades of grass are feet long and inches wide)".
    /// THE CAUSE that is left after the real-size photograph (CityLawnSet, StageGrass): the lawn is a flat picture. From a car a
    /// blade 5 mm wide on a flat sheet is thinner than a pixel from 5 m on; what the eye still sees of the sheet is its dark gaps
    /// between tufts, 20 to 25 cm long and 2 to 3 cm wide, and it takes those for the blades. And the lawn ends at the kerb as if
    /// cut with a knife.
    /// NEW, THE GROUND (PSX/Lit PSXLawnEven): the photograph keeps its blades and loses those gaps and patches, at every distance; the
    /// field gets the soft change of tone of a mown lawn instead.
    /// NEW, THE BLADES: within <see cref="LawnBladesDraw.Range"/> m of the eye stand real blades, 4 to 8 cm tall (a mown lawn; a kerb is 15 cm)
    /// and 4 mm wide, in the colour the ground under them has on the screen. They stand on the city's lawn (CityLawnSet's materials)
    /// and the mountain stages' mown verge (StageGrass), nowhere else; none on snow. The ground from above says where the lawn is
    /// (PSX/LawnField), so no tile and no scene is baked anew.
    /// PC only. OFF: nothing is drawn, no texture is made, the frame's copies stay as they were. PSX_LAWN_BLADES=0 / 1 holds the row.
    /// </summary>
    [DefaultExecutionOrder(1600)]   // after the chase (0), the cockpit (1000) and the forest (1500); before the tools' own pictures (20000)
    public sealed class LawnBlades : MonoBehaviour
    {
        public static readonly bool Default = false;   // (until judged in the game)
        static bool on = EnvOr("PSX_LAWN_BLADES", Default);
        static bool EnvOr(string k, bool d) { var v = System.Environment.GetEnvironmentVariable(k); return string.IsNullOrEmpty(v) ? d : v != "0"; }

        /// <summary>LAB "lawnblades".</summary>
        public static bool On
        {
            get => on;
            set { if (on == value) return; on = value; Boot(); PushGround(); }
        }

        /// <summary>The look, for the tools (PerfTour's set:): blades a square metre, tallest (m), least width on the screen (pixels), range (m).</summary>
        public static float Density { get => LawnBladesDraw.Density; set => LawnBladesDraw.Density = value; }
        public static float Tall { get => LawnBladesDraw.Size.y; set => LawnBladesDraw.Size.y = value; }
        public static float Pixels { get => LawnBladesDraw.Size.w; set => LawnBladesDraw.Size.w = value; }
        public static float Range { get => LawnBladesDraw.Range; set => LawnBladesDraw.Range = value; }

        /// <summary>The ground's half: PSX/Lit _LawnEven (the share of the photograph's patches taken out, the size over which it is evened in m,
        /// how dark a gap between two blades may stay, the soft change of tone over the field).</summary>
        public static readonly int IdEven = Shader.PropertyToID("_LawnEven");
        static Vector4 even = new Vector4(0.88f, 0.01f, 0.65f, 0.28f);
        public static Vector4 Even { get => even; set { even = value; PushGround(); } }
        public static float EvenShare { get => even.x; set { even.x = value; PushGround(); } }
        public static float EvenTone { get => even.w; set { even.w = value; PushGround(); } }
        static void PushGround() { CityLawnSet.PushEven(); StageGrass.PushVerge(); PushFringe(); }

        /// <summary>What a lawn has on it in its dress: PSX/Lit _LawnKind (x the share of the lawns gone dormant, y fallen leaves, z thin worn turf,
        /// w clover). Charlotte's warm-season lawns turn straw with the first frosts (November) and stay so into March, lot by lot, the
        /// fescue beside them stays green; a mountain verge has no lots and its straw is the material's own.</summary>
        public static readonly int IdKind = Shader.PropertyToID("_LawnKind");
        static Vector4 Kind(Material m)
        {
            string n = m.name;
            bool city = n.StartsWith("CityGround", System.StringComparison.Ordinal);
            if (n.EndsWith("_Snow")) return Vector4.zero;
            if (n.EndsWith("_Winter")) return new Vector4(city ? 0.72f : 0f, 0.16f, 0.60f, 0.20f);
            if (n.EndsWith("_Spring")) return new Vector4(city ? 0.10f : 0f, 0f, 0.40f, 0.60f);
            if (n.EndsWith("_Summer")) return new Vector4(0f, 0f, 0.52f, 0.50f);
            float t = Seasons.FallPhase(RaceHandoff.CalendarDay);   // (0 in September, half at the peak of the leaves, 1 at the end of November)
            return new Vector4(city ? Mathf.Lerp(0f, 0.55f, Mathf.InverseLerp(0.5f, 1f, t)) : 0f, 0.08f + 0.34f * Mathf.Min(1f, 1.6f * t), 0.50f, 0.36f);
        }
        /// <summary>The ground's half put on a lawn material, or taken off it.</summary>
        internal static void Dress(Material m, bool now)
        {
            m.SetVector(IdEven, now ? even : Vector4.zero);
            m.SetVector(IdKind, now ? Kind(m) : Vector4.zero);
        }

        static LawnBlades instance;
        static Camera drawnFor; static int drawnFrame = -1;

        /// <summary>Did this frame queue blades for this camera? (PerfSwitches: then the frame's colour copy is made;
        /// SpeedBlurFeature: and its depth copy.)</summary>
        public static bool DrawnFor(Camera cam) => on && cam != null && cam == drawnFor && drawnFrame == Time.frameCount;

        LawnBladesDraw draw;
        bool broken;
        float nextField;
        string said;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (!on || instance != null || !PlatformProfile.PC || !Application.isPlaying) return;
            var go = new GameObject("LawnBlades") { hideFlags = HideFlags.HideInHierarchy };
            DontDestroyOnLoad(go);
            instance = go.AddComponent<LawnBlades>();
        }

        void OnEnable() => SceneManager.sceneLoaded += Loaded;
        void OnDisable() { SceneManager.sceneLoaded -= Loaded; draw?.Dispose(); draw = null; }
        void OnDestroy() { if (instance == this) instance = null; bool w = on; on = false; PushFringe(); on = w; }   // (the editor: a play session leaves no asset changed)
        void Loaded(Scene s, LoadSceneMode m) { stage = null; tiles.Clear(); nextField = 0f; shoulders.Clear(); if (on) CityLawnSet.PushEven(); }   // (another day, another dress)

        void LateUpdate()
        {
            if (!on || broken) { drawnFor = null; return; }
            var world = CityWorld.Active;
            if (world == null && StageGrass.BladeSet.Count == 0) return;
            var cam = Camera.main;
            if (cam == null || !cam.isActiveAndEnabled || !WaterLook.CopyReady || !WaterLook.SceneCopies(cam)) return;
            if (draw == null && !Make()) return;
            Vector3 eye = cam.transform.position;
            // (tiles come and go, the dress changes: once a second at least, else every 4 m)
            if (draw.FieldStale(eye) || Time.unscaledTime >= nextField)
            {
                nextField = Time.unscaledTime + 1f;
                draw.Begin();
                if (world != null) City(world, eye); else Stage(eye);
                draw.MakeField(eye);
            }
            if (!draw.Draw(cam, 0)) return;
            drawnFor = cam; drawnFrame = Time.frameCount;
            if (said == null)
            {
                said = $"[LawnBlades] on: {draw.LawnParts} lawn and {draw.OtherParts} other parts in the field, {draw.CellsDrawn} cells, {draw.BladesDrawn} blades sent";
                Debug.Log(said);
            }
        }

        bool Make()
        {
            var f = Resources.Load<Shader>("LawnBlades/PSXLawnField"); var b = Resources.Load<Shader>("LawnBlades/PSXLawnBlades");
            if (f == null || b == null || !f.isSupported || !b.isSupported || !SystemInfo.supportsComputeShaders || !SystemInfo.SupportsRenderTextureFormat(RenderTextureFormat.RGFloat))
            {
                broken = true;
                Debug.LogWarning("[LawnBlades] no shader for this card in this build: the lawn stays flat");
                return false;
            }
            draw = new LawnBladesDraw(f, b);
            return true;
        }

        // ---- which ground is lawn ----
        static readonly List<Material> mats = new List<Material>();
        void AddParts(MeshRenderer r, HashSet<Material> lawn)
        {
            r.GetSharedMaterials(mats);
            for (int i = 0; i < mats.Count; i++)
            {
                var m = mats[i];
                if (m == null || m.renderQueue > 2500) continue;
                draw.Add(r, i, lawn.Contains(m));
            }
        }
        static bool InWindow(in Bounds b, Vector3 eye)
        {
            const float h = LawnBladesDraw.Half;
            return b.min.x < eye.x + h && b.max.x > eye.x - h && b.min.z < eye.z + h && b.max.z > eye.z - h;
        }

        /// <summary>A city tile's two meshes that make its ground: "Ground" (lawn, kerbs, walks, beds, water) and "Roads".</summary>
        readonly Dictionary<Transform, (MeshRenderer ground, MeshRenderer roads)> tiles = new Dictionary<Transform, (MeshRenderer, MeshRenderer)>();
        readonly HashSet<Material> cityLawn = new HashSet<Material>();
        static readonly List<MeshRenderer> floors = new List<MeshRenderer>();
        void City(CityWorld world, Vector3 eye)
        {
            if (cityLawn.Count == 0)
            {
                var set = CityLawnSet.Get();
                if (set != null && set.mats != null) foreach (var m in set.mats) if (m != null) cityLawn.Add(m);
            }
            if (cityLawn.Count == 0) return;
            if (tiles.Count > 600) tiles.Clear();   // (tiles that have gone)
            var t = world.transform;
            for (int i = 0; i < t.childCount; i++)
            {
                var c = t.GetChild(i);
                if (!tiles.TryGetValue(c, out var p))
                {
                    if (!c.name.StartsWith("Tile_", System.StringComparison.Ordinal)) { tiles[c] = default; continue; }
                    var g = c.Find("Ground"); var r = c.Find("Roads");
                    p = (g != null ? g.GetComponent<MeshRenderer>() : null, r != null ? r.GetComponent<MeshRenderer>() : null);
                    if (p.ground == null) continue;   // (not stood up yet: asked again)
                    tiles[c] = p;
                }
                if (!c.gameObject.activeInHierarchy) continue;
                if (p.ground != null && InWindow(p.ground.bounds, eye)) AddParts(p.ground, cityLawn);
                if (p.roads != null && InWindow(p.roads.bounds, eye)) AddParts(p.roads, cityLawn);
            }
            CityMeshTrees.FloorsIn(eye, LawnBladesDraw.Half, floors);
            foreach (var r in floors) draw.AddWood(r);
        }

        /// <summary>A stage's ground and paving, found once a scene.</summary>
        List<(MeshRenderer r, Bounds b)> stage;
        void Stage(Vector3 eye)
        {
            var lawn = StageGrass.BladeSet;
            if (stage == null)
            {
                stage = new List<(MeshRenderer, Bounds)>();
                shoulders.Clear();
                foreach (var r in Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Exclude))
                {
                    if (!r.enabled || r.shadowCastingMode == ShadowCastingMode.ShadowsOnly) continue;
                    if (lawn.Count > 0 && Shoulder(r)) { shoulders.Add(r); continue; }
                    bool ground = r.gameObject.layer == CityWorld.RoadLayer || GroundName(r.name) || (r.transform.parent != null && GroundName(r.transform.parent.name));
                    r.GetSharedMaterials(mats);
                    foreach (var m in mats) { StageGrass.Lawn(m); if (m != null && lawn.Contains(m)) ground = true; }
                    if (ground && r.GetComponentInParent<Rigidbody>() == null) stage.Add((r, r.bounds));
                }
                PushFringe();
            }
            foreach (var (r, b) in stage) if (r != null && InWindow(b, eye)) AddParts(r, lawn);
            foreach (var r in shoulders) if (r != null && Creeps && InWindow(r.bounds, eye)) draw.AddShoulder(r, 0, ShoulderM);
        }

        // ---- the mountain road's gravel shoulder: the verge creeps in over it (PSX/Lit _LawnFringe) ----
        /// <summary>The builder's KerbL and KerbR: a flat strip 0.9 m wide between the tarmac and the mown verge, gravel on a mountain stage.</summary>
        const float ShoulderM = 0.9f;
        static readonly List<MeshRenderer> shoulders = new List<MeshRenderer>();
        static readonly int IdFringe = Shader.PropertyToID("_LawnFringe");
        static bool Creeps => SeasonDress.AppliedGround != (int)Season.Winter && SeasonDress.AppliedGround != Seasons.DressSnow;
        static bool Shoulder(MeshRenderer r) => (r.name == "KerbL" || r.name == "KerbR") && r.sharedMaterial != null && r.sharedMaterial.name.EndsWith("_Kerb", System.StringComparison.Ordinal);
        static void PushFringe()
        {
            // (the mean of the verge's photograph; fall's verge is half straw)
            var green = SeasonDress.AppliedGround == (int)Season.Fall ? new Vector4(0.118f, 0.104f, 0.046f, ShoulderM) : new Vector4(0.085f, 0.108f, 0.036f, ShoulderM);
            foreach (var r in shoulders) if (r != null && r.sharedMaterial != null) r.sharedMaterial.SetVector(IdFringe, on && Creeps ? green : Vector4.zero);
        }
        static bool GroundName(string n) => n == "Ground" || n == "Road" || n == "RoadEdge" || n == "SideRoads";
    }
}
