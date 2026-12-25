using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing
{
    /// <summary>
    /// Scenery that only lights up after dark: the lamps along the barriers and
    /// the pools they throw on the tarmac.
    ///
    /// One of these per scene, on a parent holding every glow quad, rather than
    /// a component per lamp — a circuit carries thirty of them and thirty
    /// Awake calls to toggle a renderer is thirty too many. The lamp POSTS are
    /// ordinary scenery and stay visible all day; only the light does not.
    ///
    /// WHAT IS LIT CHANGED ON 2026-09-21 (the Need for Speed 2015 night pass:
    /// "how street lights bathe the road"). The light on the road is no longer
    /// a quad under this object at all:
    ///   * The 16 m flat "Pool" quads are RETIRED. An additive disc lay ON the
    ///     tarmac and never lit it - nor the kerb, the wall, or the car parked
    ///     under it. Every lamp head is registered with
    ///     <see cref="StreetLights"/> instead, and PSXLamps.cginc lights every
    ///     PSX surface from the twelve nearest per pixel.
    ///   * The flat "Glow" quads under each head are retired too - a flat quad
    ///     eight metres up is an edge-on sliver from the driver's seat - but
    ///     the builders KEEP making them: each one's position is where a lamp
    ///     head is (that is how a baked scene tells this component where its
    ///     lamps are), and LampGlow.mat on them is what keeps PSX/Glow in the
    ///     WebGL build for the cars' lenses.
    ///   * Each head gets a camera-facing HALO instead (PSX/Halo): one merged
    ///     mesh per NightGlow, one draw call however many lamps, built at
    ///     runtime under a "Halos" child and never saved.
    /// Retired quads are switched off with SetActive(false), never with
    /// renderer.enabled - the hour switches renderers, and it would switch a
    /// retired disc straight back on. What the hour switches now is the halo
    /// (and anything else under here that is not a retired marker; nothing,
    /// today). The street lamps' light itself follows
    /// <see cref="StreetLights.StreetOn"/>, which <see cref="SetAll"/> sets.
    ///
    /// Three ways in. A baked scene's Awake reads its Glow markers (play
    /// mode). A streamed city tile adds this to an empty object and hands its
    /// heads to <see cref="Init"/>. A tool in edit mode - where Unity calls
    /// neither Awake nor OnEnable on this - runs <see cref="PreviewAll(bool)"/>.
    /// All three end in the same idempotent Build + register.
    /// </summary>
    public partial class NightGlow : MonoBehaviour
    {
        static readonly List<NightGlow> all = new List<NightGlow>();
        static bool on;

        /// <summary>Whether the hour has the street lamps lit.</summary>
        public static bool On => on;

        /// <summary>Name of the runtime child holding the merged halo mesh.</summary>
        public const string HaloName = "Halos";
        const string GlowName = "Glow", PoolName = "Pool";
        const string HaloMeshName = "NightGlowHalos";
        /// <summary>
        /// Metres: a halo's half-size before the per-halo multiplier and the
        /// wet-mist growth. Written onto the halo material as _Size, and the
        /// mesh bounds are grown by it - the four vertices of a halo all sit
        /// at its centre, so bounds from the vertices alone are a POINT, and
        /// a lamp whose centre is just off-screen would be culled while its
        /// glow was still on it.
        /// </summary>
        public const float HaloSize = 2.6f;
        /// <summary>A lamp of gain g's halo, as a share of a full lamp's: half
        /// the size at nothing, all of it at 1.</summary>
        public static float HaloSizeFor(float g) => Mathf.Lerp(0.5f, 1f, Mathf.Clamp01(g));

        Renderer[] glows;                                     // what the hour switches
        readonly List<Vector3> heads = new List<Vector3>();   // lamp heads, world space
        readonly List<float> gains = new List<float>();       // per head, Init's (1 when none given)
        readonly List<bool> mercs = new List<bool>();         // per head: a mercury-vapour head (the 1990s city)
        bool explicitHeads;                                   // Init gave them: never re-collect
        int lampHeads = int.MaxValue;                         // heads past this light nothing (halo only)
        bool built;
        GameObject haloGo;
        // the light-pop meter (Dev/LightPopMeter.cs)
        internal static List<NightGlow> MeterAll => all;
        internal Renderer MeterHalo => haloGo != null ? haloGo.GetComponent<MeshRenderer>() : null;
        Mesh haloMesh;
        static readonly List<Vector3> scratch = new List<Vector3>();

        bool Live => enabled && gameObject.activeInHierarchy;

        void Awake()
        {
            // Play mode only. The city's holder arrives here empty and is
            // filled by Init straight after AddComponent.
            if (!explicitHeads) CollectBaked();
            Build();
        }

        void OnEnable()
        {
            if (!all.Contains(this)) all.Add(this);
            if (built) Register();
            Apply();
        }

        void OnDisable()
        {
            all.Remove(this);
            StreetLights.RemoveAll(this);
        }

        /// <summary>A streamed city tile is dropped with Destroy: the halo
        /// mesh is ours, not an asset, and would leak one per tile.</summary>
        void OnDestroy()
        {
            StreetLights.RemoveAll(this);
            DropHalo();
            DropConesAir();   // (NIGHT 3: NightGlow.Air.cs)
        }

        /// <summary>
        /// The explicit path (a city tile): these world positions are the lamp
        /// heads. Self-sufficient and idempotent - it builds the halos and
        /// registers the lamps itself, so it works right after AddComponent in
        /// play mode AND in edit mode, where AddComponent runs no Awake.
        /// </summary>
        public void Init(IList<Vector3> worldHeads) => Init(worldHeads, null);

        /// <summary>As <see cref="Init(IList{Vector3})"/>, each lamp's light on
        /// the road scaled by its <paramref name="gain"/> (1 where the list is
        /// short or null): a city tile's acorn posts are pedestrian lamps, a
        /// fraction of a cobra-head (WP-15); their halos come out smaller and
        /// fainter with them (<see cref="BuildHaloMesh(IList{Vector3}, float, IList{float})"/>).</summary>
        public void Init(IList<Vector3> worldHeads, IList<float> gain) => Init(worldHeads, gain, null);

        /// <summary>As above, a head flagged in <paramref name="mercury"/> a
        /// MERCURY-VAPOUR head (the 1990s city, 2026-10-29: Charlotte's streets
        /// by CityMeshes.MercuryStreet): <see cref="StreetLights.MercuryLamp"/>
        /// on the road, in the lamp field and in its halo.</summary>
        public void Init(IList<Vector3> worldHeads, IList<float> gain, IList<bool> mercury) => Init(worldHeads, gain, mercury, int.MaxValue);

        /// <summary>As above; the heads from <paramref name="haloOnlyFrom"/> on
        /// are HALOS ONLY (signs round 2: the freeway guide signs' sign-lighting
        /// luminaires light their own panel, through its vertices, not the
        /// road, so they take no slot of the lamp table).</summary>
        public void Init(IList<Vector3> worldHeads, IList<float> gain, IList<bool> mercury, int haloOnlyFrom)
        {
            lampHeads = haloOnlyFrom;
            explicitHeads = true;
            heads.Clear(); gains.Clear(); mercs.Clear();
            if (worldHeads != null)
                for (int i = 0; i < worldHeads.Count; i++)
                {
                    heads.Add(worldHeads[i]);
                    bool lantern = lanterns != null && i < lanterns.Count && lanterns[i] && InUptown(worldHeads[i]);
                    gains.Add(lantern ? LanternGain : gain != null && i < gain.Count ? gain[i] : 1f);
                    mercs.Add(mercury != null && i < mercury.Count && mercury[i]);
                }
            Build();
            Enlist();
        }

        bool Merc(int i) => i < mercs.Count && mercs[i];

        /// <summary>
        /// Edit-mode init for one NightGlow, then light (or not) every lamp:
        /// read the markers (or keep Init's heads), retire the old quads, build
        /// the halos (DontSave: a tool that saves the scene never bakes them
        /// in), register the heads, and set the hour's state. Idempotent - a
        /// second call rebuilds the same thing.
        /// </summary>
        public void PreviewBuild(bool lit)
        {
            PreviewInit();
            SetAll(lit);
        }

        /// <summary><see cref="PreviewBuild"/> for every active NightGlow in
        /// the loaded scenes, then <see cref="SetAll"/>. The screenshot tools'
        /// entry point: edit mode never runs Awake.</summary>
        public static void PreviewAll(bool lit)
        {
            var found = Object.FindObjectsByType<NightGlow>(FindObjectsInactive.Exclude);
            for (int i = 0; i < found.Length; i++) found[i].PreviewInit();
            SetAll(lit);
        }

        /// <summary><see cref="PreviewAll(bool)"/> at the current hour's state.</summary>
        public static void PreviewAll() => PreviewAll(on);

        void PreviewInit()
        {
            if (!explicitHeads) CollectBaked();
            Build();
            Enlist();
        }

        void Enlist()
        {
            if (!all.Contains(this)) all.Add(this);
            if (Live) Register();
            else StreetLights.RemoveAll(this);
            Apply();
        }

        /// <summary>
        /// A baked scene's lamp heads are its "Glow" markers (inactive ones
        /// too: a second pass, or a scene saved after a preview, has them
        /// retired already). The markers and any "Pool" discs are retired as
        /// they are read.
        /// </summary>
        void CollectBaked()
        {
            heads.Clear(); mercs.Clear();
            var ts = GetComponentsInChildren<Transform>(true);
            for (int i = 0; i < ts.Length; i++)
            {
                var t = ts[i];
                if (t == transform) continue;
                string n = t.name;
                if (n == GlowName) { heads.Add(t.position); Retire(t.gameObject); }
                else if (n == PoolName) Retire(t.gameObject);
            }
        }

        static void Retire(GameObject go)
        {
            if (go.activeSelf) go.SetActive(false);
        }

        void Build()
        {
            DropHalo();
            if (heads.Count > 0) MakeHalo();
            var rs = GetComponentsInChildren<Renderer>(true);
            var keep = new List<Renderer>(rs.Length);
            for (int i = 0; i < rs.Length; i++)
            {
                var go = rs[i].gameObject;
                string n = go.name;
                if (n == GlowName || n == PoolName) continue;
                // A halo on its way out: Destroy is deferred in play mode.
                if (n == HaloName && go != haloGo) continue;
                keep.Add(rs[i]);
            }
            glows = keep.ToArray();
            built = true;
        }

        /// <summary>A lit city street's lamps (Charlotte's tiles set it before
        /// <see cref="Init(IList{Vector3}, IList{float})"/>): their pools are
        /// drawn by StreetLights' lamp field, not the slot table.</summary>
        [System.NonSerialized] public bool cityField;
        /// <summary>(uptown-1224) which heads are WALL LANTERNS, by index; set before Init, null: none. A lens behind
        /// frosted glass throws no camera star: PSX/Halo leaves the rays off it (uv1.y <see cref="LanternMark"/>).</summary>
        [System.NonSerialized] public IList<bool> lanterns;
        /// <summary>PSX/Halo's mark of a wall lantern: over 0.1 (no rays), under 0.5 (not a one-way lens).</summary>
        public const float LanternMark = 0.25f;
        /// <summary>What an Uptown lantern throws, against a cobra-head: CityWorld gives every wall lamp the 0.32 of a plant's wall pack, and
        /// a row of those on every other pier made a sidewalk brighter by night than by day. (Here and not in Scripts/City: a changed
        /// source in that folder makes every baked tile stale.)</summary>
        const float LanternGain = 0.045f;
        /// <summary>Uptown as PSX/Lit's stone bases know it: 1250 m round (-2400, 4650).</summary>
        static bool InUptown(Vector3 at) => (new Vector2(at.x, at.z) - new Vector2(-2400f, 4650f)).sqrMagnitude < 1562500f;
        /// <summary>(lightlook) every lamp of this set in one colour (sRGB; the
        /// tunnels' sodium, TunnelLamps) - its light and its halos - instead of
        /// the bulb / mercury heads; and its light on the world x
        /// <see cref="poolGain"/> (the halos keep their full brightness).</summary>
        [System.NonSerialized] public Color? lampColour;
        [System.NonSerialized] public float poolGain = 1f;
        /// <summary>(parkwaytunnel) lit at every hour, not on the hour's switch:
        /// the halos stay on and the lamps take the table by day too (the
        /// tunnels' wall lamps, TunnelLamps). <see cref="poolRadius"/>: each
        /// lamp's pool radius in metres (0 = the street lamp's).</summary>
        [System.NonSerialized] public bool allDay;
        [System.NonSerialized] public float poolRadius;

        void Register()
        {
            StreetLights.RemoveAll(this);
            for (int i = 0; i < heads.Count && i < lampHeads; i++)
            {
                int h = StreetLights.Add(this, heads[i], poolRadius > 0f ? poolRadius : StreetLights.StreetRadius, lampColour ?? (Merc(i) ? StreetLights.MercuryLamp : StreetLights.Bulb),
                                         StreetLights.StreetIntensity * (i < gains.Count ? gains[i] : 1f) * poolGain, StreetLights.Kind.Street);
                if (cityField) StreetLights.MarkField(h, true, Merc(i));
                if (allDay) StreetLights.SetAllDay(h, true);
            }
        }

        void MakeHalo()
        {
            // a set with a mercury head tints each halo by its vertex colour
            // (linear) under a white material; every other set is as it was
            List<Color> tints = null;
            if (lampColour.HasValue)
            {
                tints = new List<Color>(heads.Count);
                for (int k = 0; k < heads.Count; k++) tints.Add(lampColour.Value.linear);
            }
            else
            for (int i = 0; i < heads.Count; i++)
                if (Merc(i))
                {
                    tints = new List<Color>(heads.Count);
                    Color bulb = StreetLights.Bulb.linear, merc = StreetLights.MercuryLamp.linear;
                    for (int k = 0; k < heads.Count; k++) tints.Add(Merc(k) ? merc : bulb);
                    break;
                }
            var mat = tints != null ? HaloMaterialTinted : HaloMaterial;
            if (mat == null) return;   // warned once; the lamps still light the road
            haloGo = new GameObject(HaloName);
            haloGo.layer = gameObject.layer;
            var t = haloGo.transform;
            t.SetParent(transform, false);
            scratch.Clear();
            for (int i = 0; i < heads.Count; i++) scratch.Add(t.InverseTransformPoint(heads[i]));
            haloMesh = BuildHaloMesh(scratch, 1f, gains, tints, lanterns);
            var mf = haloGo.AddComponent<MeshFilter>();
            mf.sharedMesh = haloMesh;
            var mr = haloGo.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;
            mr.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
            mr.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
            mr.enabled = on || allDay;
            if (Application.isPlaying && explicitHeads) BirthIfSeen(mr);
            if (!Application.isPlaying)
            {
                // Never saved with the scene. The mesh is NOT DontUnloadUnusedAsset
                // (unlike HideFlags.DontSave): edit mode never calls OnDestroy
                // here, so once the scene holding its renderer closes, the next
                // asset unload is what frees it.
                haloGo.hideFlags = HideFlags.DontSave;
                mf.hideFlags = HideFlags.DontSave;
                mr.hideFlags = HideFlags.DontSave;
                haloMesh.hideFlags = HideFlags.DontSaveInEditor | HideFlags.DontSaveInBuild;
            }
        }

        // ---- NO LIGHT POPS (the lightpop round, 2026-11-22) ----
        /// <summary>Seconds a streamed tile's halos take to come up when the
        /// tile stands up inside the drawn distance (a late tile): a lamp head
        /// rises out of the night instead of switching on with its tile. A tile
        /// born beyond the drawn distance (the usual case) shows nothing to fade.</summary>
        public const float HaloBirthS = 1.0f;
        static readonly List<(MeshRenderer r, float t0)> births = new List<(MeshRenderer, float)>();
        static MaterialPropertyBlock birthBlock;
        static readonly int StrengthId = Shader.PropertyToID("_Strength");
        /// <summary>Tiles whose halos were faded in (tests, the meter's report).</summary>
        public static int BirthsFaded { get; private set; }

        void BirthIfSeen(MeshRenderer mr)
        {
            if (!StreetLights.NoPop || !on) return;
            var cam = Camera.main;
            if (cam == null) return;
            Vector3 eye = cam.transform.position;
            // the halo's own end (PSX/Halo: never past 0.92 of the far plane)
            float seen = cam.farClipPlane * (LightLook.PointsOn ? 1.02f : 0.92f), seen2 = seen * seen;   // (lightlook: halos are drawn to the far plane)
            bool any = false;
            for (int i = 0; i < heads.Count && !any; i++) any = (heads[i] - eye).sqrMagnitude < seen2;
            if (!any) return;
            if (birthBlock == null) birthBlock = new MaterialPropertyBlock();
            birthBlock.Clear();
            birthBlock.SetFloat(StrengthId, 0f);
            mr.SetPropertyBlock(birthBlock);
            births.Add((mr, PictureClock.Arrivals));
            BirthsFaded++;
        }

        /// <summary>Ease every born halo up (StreetLights' driver frame, once a frame).</summary>
        internal static void TickBirths()
        {
            if (births.Count == 0) return;
            float now = PictureClock.Arrivals;
            for (int i = births.Count - 1; i >= 0; i--)
            {
                var (r, t0) = births[i];
                if (r == null) { births.RemoveAt(i); continue; }
                float k = Mathf.Clamp01((now - t0) / HaloBirthS);
                if (k >= 1f) { r.SetPropertyBlock(null); births.RemoveAt(i); continue; }
                birthBlock.Clear();
                birthBlock.SetFloat(StrengthId, k * k * (3f - 2f * k));
                r.SetPropertyBlock(birthBlock);
            }
        }

        void DropHalo()
        {
            if (haloGo != null) Kill(haloGo);
            if (haloMesh != null) Kill(haloMesh);
            haloGo = null;
            haloMesh = null;
            if (Application.isPlaying) return;
            // Edit mode: a halo this instance no longer knows it built - a
            // domain reload forgets the field but not the DontSave object in
            // the open scene - would otherwise be doubled by the next build.
            for (int i = transform.childCount - 1; i >= 0; i--)
            {
                var c = transform.GetChild(i);
                if (c.name != HaloName) continue;
                var mf = c.GetComponent<MeshFilter>();
                if (mf != null && mf.sharedMesh != null && mf.sharedMesh.name == HaloMeshName)
                    Kill(mf.sharedMesh);
                Kill(c.gameObject);
            }
        }

        static void Kill(Object o)
        {
            if (Application.isPlaying) Destroy(o);
            else DestroyImmediate(o);
        }

        static Material haloMat;
        static bool haloWarned;
        /// <summary>One runtime material for every halo in the game. PSX/Halo
        /// reaches the build only through ProjectSettings' Always Included
        /// Shaders (no .mat uses it); if it is missing anyway, say so once and
        /// go without halos - the lamps still light the road.</summary>
        static Material HaloMaterial
        {
            get
            {
                if (haloMat != null) return haloMat;
                var sh = Shader.Find("PSX/Halo");
                if (sh == null)
                {
                    if (!haloWarned)
                    {
                        haloWarned = true;
                        Debug.LogWarning("NightGlow: PSX/Halo shader missing - lamp heads get no halo (the lamps still light the road).");
                    }
                    return null;
                }
                haloMat = new Material(sh) { name = "LampHalo", hideFlags = HideFlags.HideAndDontSave };
                // SetColor takes sRGB and Unity linearises it, the same as
                // StreetLights does for the light: the halo and the pool it
                // stands over are one colour.
                haloMat.SetColor("_Color", StreetLights.Bulb);
                haloMat.SetFloat("_Size", HaloSize);
                return haloMat;
            }
        }

        static Material haloMatTinted;
        /// <summary>As <see cref="HaloMaterial"/> with a WHITE tint: each halo
        /// its own colour from its vertex colour (linear), for a set that
        /// mixes bulbs and mercury heads (the 1990s city).</summary>
        static Material HaloMaterialTinted
        {
            get
            {
                if (haloMatTinted != null) return haloMatTinted;
                var baseMat = HaloMaterial;
                if (baseMat == null) return null;
                haloMatTinted = new Material(baseMat) { name = "LampHaloTinted", hideFlags = HideFlags.HideAndDontSave };
                haloMatTinted.SetColor("_Color", Color.white);
                return haloMatTinted;
            }
        }

        /// <summary>
        /// The merged halo mesh PSX/Halo draws: four vertices per halo, all AT
        /// its centre (the shader builds the quad in view space, facing the
        /// camera), uv0 = the corner, uv1.x = this halo's size multiplier,
        /// vertex colour white (the tint is the material's _Color, which Unity
        /// linearises; a vertex colour would not be) - or grey for a dimmer
        /// lamp, a plain brightness scale (WP-15). Bounds are set by hand:
        /// the vertices alone span only the centres.
        /// </summary>
        public static Mesh BuildHaloMesh(IList<Vector3> localCentres, float sizeMul) => BuildHaloMesh(localCentres, sizeMul, null);

        /// <summary>As above, each halo scaled by its lamp's gain (1 where the
        /// list is short or null; <see cref="Init(IList{Vector3}, IList{float})"/>):
        /// a dimmer lamp's glow is smaller (<see cref="HaloSizeFor"/>) and
        /// fainter (its tint, the gain).</summary>
        public static Mesh BuildHaloMesh(IList<Vector3> localCentres, float sizeMul, IList<float> gain) => BuildHaloMesh(localCentres, sizeMul, gain, null);

        /// <summary>As above, each halo's vertex colour its LINEAR tint x its
        /// gain (<see cref="HaloMaterialTinted"/>'s white _Color: the 1990s
        /// city's mercury heads beside its bulbs); null tints: white x gain.</summary>
        public static Mesh BuildHaloMesh(IList<Vector3> localCentres, float sizeMul, IList<float> gain, IList<Color> linTint, IList<bool> lantern = null)
        {
            int n = localCentres != null ? localCentres.Count : 0;
            var mesh = new Mesh { name = HaloMeshName };
            if (n == 0) return mesh;
            int nv = n * 4;
            if (nv > 65535) mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            var verts = new Vector3[nv];
            var uv0 = new Vector2[nv];
            var uv1 = new Vector2[nv];
            var cols = new Color32[nv];
            var tris = new int[n * 6];
            var white = new Color32(255, 255, 255, 255);
            var mul = new Vector2(sizeMul, 0f);
            var b = new Bounds(localCentres[0], Vector3.zero);
            for (int i = 0; i < n; i++)
            {
                Vector3 c = localCentres[i];
                b.Encapsulate(c);
                int v = i * 4;
                verts[v] = verts[v + 1] = verts[v + 2] = verts[v + 3] = c;
                uv0[v] = new Vector2(0f, 0f);
                uv0[v + 1] = new Vector2(1f, 0f);
                uv0[v + 2] = new Vector2(1f, 1f);
                uv0[v + 3] = new Vector2(0f, 1f);
                float g = gain != null && i < gain.Count ? Mathf.Clamp01(gain[i]) : 1f;
                var m = g < 1f ? new Vector2(sizeMul * HaloSizeFor(g), 0f) : mul;
                if (lantern != null && i < lantern.Count && lantern[i]) m.y = LanternMark;
                byte t = (byte)Mathf.RoundToInt(255f * g);
                var c32 = g < 1f ? new Color32(t, t, t, 255) : white;
                if (linTint != null && i < linTint.Count)
                {
                    var lc = linTint[i];
                    c32 = new Color32((byte)Mathf.RoundToInt(Mathf.Clamp01(lc.r * g) * 255f), (byte)Mathf.RoundToInt(Mathf.Clamp01(lc.g * g) * 255f),
                                      (byte)Mathf.RoundToInt(Mathf.Clamp01(lc.b * g) * 255f), 255);
                }
                uv1[v] = uv1[v + 1] = uv1[v + 2] = uv1[v + 3] = m;
                cols[v] = cols[v + 1] = cols[v + 2] = cols[v + 3] = c32;
                int k = i * 6;
                tris[k] = v; tris[k + 1] = v + 1; tris[k + 2] = v + 2;
                tris[k + 3] = v; tris[k + 4] = v + 2; tris[k + 5] = v + 3;
            }
            mesh.vertices = verts;
            mesh.uv = uv0;
            mesh.uv2 = uv1;
            mesh.colors32 = cols;
            mesh.triangles = tris;
            // Last: assigning triangles recomputes bounds from the vertices.
            // Grown by the biggest a halo gets (x1.5 in the wet) plus the pull
            // toward the eye.
            b.Expand(2f * (HaloSize * 1.5f * Mathf.Abs(sizeMul) + 0.6f));
            mesh.bounds = b;
            return mesh;
        }

        /// <summary>Called by <see cref="TimeOfDay.Apply"/>; the hour owns
        /// this, the same as it owns the cars' headlights. Lights the halos
        /// and, through <see cref="StreetLights.StreetOn"/>, the lamps'
        /// light on the world - including the lamps of city tiles that have
        /// not streamed in yet.</summary>
        public static void SetAll(bool lit)
        {
            on = lit;
            StreetLights.StreetOn = lit;
            for (int i = all.Count - 1; i >= 0; i--)
            {
                if (all[i] == null) { all.RemoveAt(i); continue; }
                all[i].Apply();
            }
        }

        void Apply()
        {
            if (glows == null) return;
            foreach (var r in glows) if (r != null) r.enabled = on || allDay;
        }
    }
}
