using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing
{
    /// <summary>
    /// FOLIAGE LOOK (foliage-look-1217; LAB row "foliagelook", World, live). The owner, 12-17, an hour on the mountain
    /// stages: "Tree leaves colors are unbelievable (strangely bright and strangely dull)", "How is all of tree 1 darker
    /// than tree 3, while tree 2 is extremely bright", "Why does distant mountain look completely barren of trees?",
    /// "Trees are completely different color from lighting up close, in distance, and then non-existent on distant areas
    /// like mountains".
    ///
    /// ONE switch over four things, all in PSX/Lit under _PSXFol (see the block there):
    ///   * ONE ALBEDO RULE: every leaf sheet's own brightness is taken out (its leaf texels' mean, measured here once a
    ///     sheet: <see cref="Stamp"/>) and its species' hue put at the one luminance of its kind (<see cref="Tune"/>,
    ///     <see cref="Greens"/>): two trees in one light differ in hue, not in exposure;
    ///   * ONE LIGHT: the crown light (PSXLeafLight, the row "leaflight") on every leaf, near model and far card;
    ///   * OCTOBER, NOT NEON: the fall hues muted to old gold, russet and burgundy, each crown turning from its top and
    ///     outside in, some trees still green (the calendar's phase moves the share);
    ///   * MOUNTAINS WITH TREES: the land past the cards is the same crowns in the same mix under the same light, and they
    ///     stand up off it (<see cref="FarCrowns"/>: the land's mesh in four lifted shells), so a ridge has a treeline.
    /// Night: the trees are the old picture bit for bit; the far mountains keep their treeline, unlit.
    /// Winter and snow dresses, the city and the coast: the old picture, bit for bit.
    /// PSX_FOLIAGELOOK=0 = OLD. PSX_FOL_TUNE / PSX_FOL_GREEN&lt;dress&gt; / PSX_FOL_NEEDLE = "x,y,z,w": tools.
    /// </summary>
    public static class FoliageLook
    {
        static readonly int FolId = Shader.PropertyToID("_PSXFol"), GreenId = Shader.PropertyToID("_PSXFolGreen"),
            NeedleId = Shader.PropertyToID("_PSXFolNeedle"), TuneId = Shader.PropertyToID("_PSXFolTune"), PalId = Shader.PropertyToID("_PSXFolPal"), LightId = Shader.PropertyToID("_PSXFolLight"), ShadeId = Shader.PropertyToID("_PSXFolShade"), WrapId = Shader.PropertyToID("_PSXFolWrap"),
            MeanId = Shader.PropertyToID("_LeafMean"), HueId = Shader.PropertyToID("_LeafHue");

        public static bool Default => true;
        static bool on = Env("PSX_FOLIAGELOOK", Default);
        public static bool On { get => on; set { if (on == value) return; on = value; FarCrowns.Sync(); } }
        /// <summary>A mountain stage is loaded (a scene with a horizon). The city and the coast keep the old look: their
        /// trees' cards have not been judged under this one.</summary>
        public static bool Stage { get; private set; }
        /// <summary>SeasonDress put a dress on this scene (or left with it: <paramref name="gone"/>).</summary>
        public static void Dressed(bool gone = false)
        {
            var sc = gone ? null : Object.FindAnyObjectByType<StageCulling>(FindObjectsInactive.Include);
            Stage = sc != null && sc.horizonFarClip > 0f;
            City = !gone && !Stage && Object.FindAnyObjectByType<PSXRacing.City.CityWorld>(FindObjectsInactive.Include) != null;
            if (City) LeafBeam.City();   // (leafbeam-1223) the city's roadside plants say what they are
            Push();
        }

        /// <summary>
        /// (eyes 12-21, LAB "foliagecity") THE SAME RULE IN CHARLOTTE. The owner's words of 12-17 ("How is all of tree 1 darker
        /// than tree 3, while tree 2 is extremely bright") were answered on the mountain stages only: the city kept each pack's
        /// own sheet brightness and the old even light, so a black pine stands beside a neon beech and a blue-grey willow on every
        /// street. The trees there are drawn by the same mesh forest, their materials already carry the stamp (MeshForest.Faded),
        /// and the shader branch is the same: this only says that a city counts. With the city's own pine (loblolly: a yellower
        /// green than spruce and hemlock) and a deeper crown (<see cref="CityLight"/>), so the big oaks keep their inside.
        /// SPRING AND SUMMER ONLY: the city's fall trees wear sheets PAINTED in their fall colours, with no fall hue on the
        /// material, and the rule took them for evergreens - an October street came out all green (seen in the PC135 exe with
        /// the rule forced on, day 300). A species in flower (<see cref="Flowers"/>: the crape myrtles) keeps its own sheet too.
        /// PSX_FOLIAGECITY=1 / 0; PSX_FOL_* still tune whichever is loaded.
        /// </summary>
        public static bool InCity { get => inCity; set { if (inCity == value) return; inCity = value; FarCrowns.Sync(); } }
        public static bool InCityDefault => false;
        static bool inCity = Env("PSX_FOLIAGECITY", InCityDefault);
        /// <summary>In the city only what is at least this tall (m) is a tree to the rule; a shrub keeps its own sheet.</summary>
        public const float CityTreeM = 3.5f;
        /// <summary>A generated city is loaded (Charlotte).</summary>
        public static bool City { get; private set; }
        public static readonly Vector4 CityNeedle = new Vector4(0.72f, 1.00f, 0.33f, 0.034f), CityLight = new Vector4(11f, 0.75f, 0.6f, 0.35f);

        /// <summary>On, in a dress with leaves on the trees (spring, summer, fall): winter and snow are the old picture.</summary>
        public static bool Active => on && (Stage || (inCity && City && SeasonDress.AppliedDress != (int)Season.Fall)) && (SeasonDress.AppliedDress < 0 || SeasonDress.AppliedDress == (int)Season.Spring || SeasonDress.AppliedDress == (int)Season.Summer || SeasonDress.AppliedDress == (int)Season.Fall);

        /// <summary>(trunkline-1224, LAB "trunkline") The shade of leaves ends unevenly on the bark of a stage's trees (PSX/Lit
        /// _PSXTrunkLine): the level crown cards that cast for the mesh trees left a ruler-straight line between shade and sun on every
        /// trunk inside one's square. Stages only: the city's trees cast from upright cards. PSX_TRUNKLINE=1 / 0.</summary>
        public static readonly bool TrunkLineDefault = true;   // (12-24: seen at Lake Lure 8,694 m, fall noon, afternoon, sunset, winter noon)
        static bool trunkLine = Env("PSX_TRUNKLINE", TrunkLineDefault);
        public static bool TrunkLine { get => trunkLine; set { trunkLine = value; Push(); } }
        static readonly int TrunkLineId = Shader.PropertyToID("_PSXTrunkLine");

        /// <summary>x the luminance (linear albedo) of a burgundy crown, y of a gold one; z the far canopy's light to the
        /// cards' (it shows its lit tops only); w the air on the far crowns, 1 / m.</summary>
        public static Vector4 Tune = EnvVec("PSX_FOL_TUNE", new Vector4(0.055f, 0.100f, 0.75f, 1f / 45000f));
        /// <summary>The crown light, shares of PSXLeafLight's own: x the shade's (sky and bounce), y the sun's, z the crown's density, w the sun a leaf in a leaf's shadow keeps.</summary>
        public static Vector4 Light = EnvVec("PSX_FOL_LIGHT", new Vector4(17f, 0.60f, 0.4f, 0.5f));
        /// <summary>(round 2) x the near shadow map's say over the crown's own shade, y the warmth of a sunlit wood's shade,
        /// z a gold leaf's green share (its hue), w how far the crowns have turned at the peak.</summary>
        public static Vector4 Shade = EnvVec("PSX_FOL_SHADE", new Vector4(0.30f, 0.50f, 0.55f, 0.75f));
        /// <summary>(round 2) How far the sun reaches round a crown: 0 a solid ball, 1 the far side still has a little.</summary>
        public static float Wrap = EnvVec("PSX_FOL_WRAP", new Vector4(1.00f, 0f, 0f, 0f)).x;
        /// <summary>A far card's light to its mesh's.</summary>
        public static float Card = EnvVec("PSX_FOL_CARD", new Vector4(0.60f, 0f, 0f, 0f)).x;
        /// <summary>The broadleaf green per dress (linear rgb, its luminance): spring's fresh, summer's deep, fall's tired.</summary>
        public static readonly Vector4[] Greens =
        {
            new Vector4(0.62f, 1.00f, 0.24f, 0.070f), new Vector4(0.72f, 1.00f, 0.17f, 0.084f), new Vector4(0.64f, 1.00f, 0.17f, 0.066f),
            new Vector4(0.74f, 1.00f, 0.22f, 0.074f), new Vector4(0.62f, 1.00f, 0.24f, 0.070f),
        };
        public static Vector4 Needle = EnvVec("PSX_FOL_NEEDLE", new Vector4(0.52f, 1.00f, 0.42f, 0.035f));
        /// <summary>The far mountains' broadleaves in fall, as the near woods mix them (the kit's eight beech and oak
        /// crowns: two reds, two oranges, the golds and ambers; PSXRacingBuilder.MeshTrees Fall2*).</summary>
        static readonly Color[] Pal =
        {
            new Color(1.00f, 0.80f, 0.12f), new Color(1.00f, 0.62f, 0.07f), new Color(1.00f, 0.52f, 0.045f), new Color(1.00f, 0.30f, 0.19f),
            new Color(1.00f, 0.80f, 0.12f), new Color(1.00f, 0.45f, 0.03f), new Color(1.00f, 0.62f, 0.07f), new Color(1.00f, 0.52f, 0.045f),
        };

        static bool Env(string k, bool d) { var v = System.Environment.GetEnvironmentVariable(k); return string.IsNullOrEmpty(v) ? d : v != "0"; }
        static Vector4 EnvVec(string k, Vector4 d)
        {
            var v = System.Environment.GetEnvironmentVariable(k);
            if (string.IsNullOrEmpty(v)) return d;
            var p = v.Split(',');
            for (int i = 0; i < 4 && i < p.Length; i++)
                if (float.TryParse(p[i], System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float f)) d[i] = f;
            return d;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
#if UNITY_EDITOR
        [UnityEditor.InitializeOnLoadMethod]
#endif
        public static void Push()
        {
            int d = Mathf.Clamp(SeasonDress.AppliedDress < 0 ? (int)Season.Summer : SeasonDress.AppliedDress, 0, 4);
            Shader.SetGlobalVector(FolId, new Vector4(Active ? 1f : 0f, d, on && FarCrowns.Standing ? FarCrowns.ReachM : 0f, Card));
            Shader.SetGlobalVector(GreenId, EnvVec("PSX_FOL_GREEN" + d, Greens[d]));
            bool town = City && !Stage;
            Shader.SetGlobalVector(NeedleId, town ? EnvVec("PSX_FOL_NEEDLE", CityNeedle) : Needle);
            Shader.SetGlobalVector(TuneId, Tune);
            Shader.SetGlobalVector(LightId, town ? EnvVec("PSX_FOL_LIGHT", CityLight) : Light);
            Shader.SetGlobalVector(ShadeId, town ? MountainLook.TownShade : Shade);
            Shader.SetGlobalFloat(WrapId, town ? MountainLook.TownWrap : Wrap);
            Shader.SetGlobalFloat(TrunkLineId, Stage && trunkLine ? 1f : 0f);
            var p = new Vector4[8];
            for (int i = 0; i < 8; i++) p[i] = Pal[i].linear;
            Shader.SetGlobalVectorArray(PalId, p);
            RainLook.Push();     // (the crown light on every leaf)
        }

        // ---- the sheets' own brightness --------------------------------------------------------------------------

        static readonly Dictionary<Texture, Vector4> meanOf = new Dictionary<Texture, Vector4>();
        /// <summary>Sheets with flowers among green leaves: a few per cent of the leaf texels plainly redder than green, the rest
        /// green (a sheet of turned leaves is red all over).</summary>
        static readonly HashSet<Texture> flowers = new HashSet<Texture>();

        /// <summary>Stamp a draw copy of a foliage material (MeshForest.Faded): its sheet's leaf mean, its kind, its
        /// species' fall hue (<paramref name="leaf"/>: the material its model's leaves wear in this dress - a far card's
        /// own sheet holds the hue already baked in, at the old brightness).</summary>
        public static void Stamp(Material c, Material leaf)
        {
            if (c == null || !c.HasProperty(MeanId) || !c.HasProperty("_LeafVivid") || c.GetVector("_LeafVivid").z < 0.5f) return;
            var tex = c.mainTexture;
            if (tex == null) return;
            var m = MeanOf(tex);
            if (m.w <= 0f) return;
            if (City && !Stage && flowers.Contains(tex)) return;   // (the old picture for that species: _LeafMean.w stays 0)
            var tint = c.color.linear;
            float lum = 0.2126f * m.x * tint.r + 0.7152f * m.y * tint.g + 0.0722f * m.z * tint.b;
            if (leaf == null) leaf = c;
            bool needle = c.HasProperty("_NeedleShade") && c.GetVector("_NeedleShade").x > 0f;
            bool turns = leaf.HasProperty("_LeafFall") && leaf.GetVector("_LeafFall").x > 0.5f;
            // (a leaf with no fall colour of its own in the fall dress is one that stays green: PSX/Lit, _LeafHue.w 0)
            c.SetVector(MeanId, new Vector4(lum, needle ? 1f : 0f, 0f, 1f));
            var hue = leaf.HasProperty("_LeafTarget") ? leaf.GetColor("_LeafTarget").linear : Color.white;
            c.SetVector(HueId, new Vector4(hue.r, hue.g, hue.b, turns ? 1f : 0f));
        }

        /// <summary>The mean (linear) of a sheet's LEAF texels: opaque, and coloured as a leaf is (its twigs, bark and
        /// trunk are grey: PSX/Lit's own test, the same numbers). w 0 = not measured.</summary>
        internal static Vector4 MeanOf(Texture tex)
        {
            if (meanOf.TryGetValue(tex, out var m)) return m;
            m = Vector4.zero;
            if (SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null)
            {
                const int N = 128;
                var rt = RenderTexture.GetTemporary(N, N, 0, RenderTextureFormat.ARGBFloat, RenderTextureReadWrite.Linear);
                var prev = RenderTexture.active;
                Graphics.Blit(tex, rt);
                RenderTexture.active = rt;
                var t = new Texture2D(N, N, TextureFormat.RGBAFloat, false, true);
                t.ReadPixels(new Rect(0, 0, N, N), 0, 0);
                RenderTexture.active = prev;
                RenderTexture.ReleaseTemporary(rt);
                int raw = PSXTexDecode.FlagFor(tex);
                double r = 0, g = 0, b = 0, w = 0, r1 = 0, g1 = 0, b1 = 0, w1 = 0, red = 0;
                foreach (var q in t.GetPixels())
                {
                    if (q.a < 0.4f) continue;
                    var c = raw > 0 ? q.linear : q;
                    float mx = Mathf.Max(c.r, Mathf.Max(c.g, c.b)), sat = (mx - Mathf.Min(c.r, Mathf.Min(c.g, c.b))) / Mathf.Max(mx, 1e-3f);
                    float k = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.26f, 0.42f, sat));
                    if (c.r > c.g * 1.35f) red += k;
                    r += c.r * k; g += c.g * k; b += c.b * k; w += k;
                    r1 += c.r; g1 += c.g; b1 += c.b; w1 += 1;
                }
                if (w > w1 * 0.1) m = new Vector4((float)(r / w), (float)(g / w), (float)(b / w), 1f);
                else if (w1 > 0) m = new Vector4((float)(r1 / w1), (float)(g1 / w1), (float)(b1 / w1), 1f);
                if (Application.isPlaying) Object.Destroy(t); else Object.DestroyImmediate(t);
                if (w > 0 && g > r && red > w * 0.03) flowers.Add(tex);
            }
            meanOf[tex] = m;
            return m;
        }
    }

    /// <summary>
    /// THE FAR CROWNS (foliage-look-1217). The mountains past the tree cards (2.2 km) were the land's own 60 m mesh with
    /// crowns painted on it: a smooth dome against the sky. Here the same mesh is drawn again in four shells lifted 8 to
    /// 21 m over the land, each cut by PSX/Lit to the crowns that stand that high (_HorizonShell): crowns in front of
    /// crowns on a slope, a broken treeline on a ridge. One renderer a land chunk, built from the stage's own horizon
    /// chunks when its dress goes on (no scene build), PC only, no shadow. They rise with distance behind the cards
    /// (1.4 to 1.9 km, out of the land: no pop) and sink away before <see cref="ReachM"/>, where a crown is under two pixels tall.
    /// </summary>
    public static class FarCrowns
    {
        public const float ReachM = 12000f;
        static readonly float[] Heights = { 8.5f, 13f, 17f, 20.5f };   // m over the land (PSX/Lit FOL_SHELL_TOP 22)
        static readonly List<(MeshRenderer land, MeshRenderer shell)> pairs = new List<(MeshRenderer, MeshRenderer)>();
        static readonly Dictionary<Material, Material> copies = new Dictionary<Material, Material>();
        static readonly List<Mesh> meshes = new List<Mesh>();

        public static bool Standing { get { foreach (var p in pairs) if (p.shell != null) return true; return false; } }
        public static string Last = "none";

        /// <summary>(far-1219, LAB row "farcrownwhole") NEW: a chunk's shells fold away whole, and carry no skirts (no
        /// sheets pulled across the far mountains, no striped walls on a chunk's edge). OLD: each vertex folded by its own
        /// distance. PSX_FARCROWN_WHOLE=0 = OLD.</summary>
        public static bool WholeDefault => true;
        static bool whole = System.Environment.GetEnvironmentVariable("PSX_FARCROWN_WHOLE") != "0";
        public static bool Whole
        {
            get => whole;
            set
            {
                if (whole == value) return;
                whole = value;
                // the shells are built anew in the new rule
                foreach (var p in pairs) if (p.shell != null) Kill(p.shell.gameObject);
                pairs.Clear();
                Sync();
            }
        }
        static int skirts;

        /// <summary>The scene's dress went on, or the row was flipped: stand the shells up (once a scene), and put on each
        /// the land's material of the day.</summary>
        public static void Sync()
        {
            pairs.RemoveAll(p => p.land == null || p.shell == null);
            if (pairs.Count == 0)
            {
                foreach (var m in meshes) Kill(m);
                foreach (var m in copies.Values) Kill(m);
                meshes.Clear(); copies.Clear();
                if (FoliageLook.Active && PlatformProfile.PC) Build();
            }
            int dress = SeasonDress.AppliedDress;
            bool show = FoliageLook.Active && LookChoices.FarCanopy && dress >= 1 && dress <= 3;
            foreach (var p in pairs)
            {
                p.shell.enabled = show;
                var src = p.land.sharedMaterial;
                if (!show || src == null) continue;
                if (!copies.TryGetValue(src, out var c) || c == null)
                {
                    c = new Material(src) { name = src.name + " (far crowns)", hideFlags = HideFlags.DontSave };
                    c.SetFloat("_HorizonShell", 1f);
                    copies[src] = c;
                }
                p.shell.sharedMaterial = c;
            }
            FoliageLook.Push();
        }

        static void Kill(Object o) { if (o == null) return; if (Application.isPlaying) Object.Destroy(o); else Object.DestroyImmediate(o); }

        static void Build()
        {
            int layer = LayerMask.NameToLayer(StageCulling.HorizonLayerName);
            if (layer < 0) return;
            var t0 = Time.realtimeSinceStartup;
            // the route's box: no shell on land that is past the reach from everywhere on it
            Bounds route = default; bool have = false;
            foreach (var tp in Object.FindObjectsByType<TrackPath>(FindObjectsInactive.Include))
                for (int i = 0; i < tp.Count; i += 8) { if (!have) { route = new Bounds(tp.GetPoint(i), Vector3.zero); have = true; } else route.Encapsulate(tp.GetPoint(i)); }
            if (!have) return;
            // the lakes: level water; the land under it carries no crowns (they would stand out of the water)
            lakes.Clear();
            foreach (var r in Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Exclude))
                if (r.enabled && r.sharedMaterial != null && r.sharedMaterial.shader != null && r.sharedMaterial.shader.name.Contains("Water") && r.bounds.size.y < 3f && r.bounds.size.x * r.bounds.size.z > 2500f) lakes.Add(r.bounds);
            int verts = 0, skipped = 0;
            skirts = 0;
            foreach (var r in Object.FindObjectsByType<MeshRenderer>(FindObjectsInactive.Exclude))
            {
                if (r.gameObject.layer != layer || !r.enabled || r.name.EndsWith("_FarCrowns")) continue;
                var m = r.sharedMaterial;
                if (m == null || !m.HasProperty("_HorizonShell") || m.GetFloat("_HorizonCrowns") < 0.5f || m.GetFloat("_HorizonFringe") > 0.5f) continue;
                var b = r.bounds;
                float dx = Mathf.Max(0f, Mathf.Max(b.min.x - route.max.x, route.min.x - b.max.x)), dz = Mathf.Max(0f, Mathf.Max(b.min.z - route.max.z, route.min.z - b.max.z));
                if (dx * dx + dz * dz > ReachM * ReachM) continue;
                var mf = r.GetComponent<MeshFilter>();
                var src = mf != null ? mf.sharedMesh : null;
                if (src == null || r.isPartOfStaticBatch || !src.isReadable) { skipped++; continue; }
                var mesh = Shells(src, r.transform);
                if (mesh == null) continue;
                meshes.Add(mesh);
                var go = new GameObject(r.name + "_FarCrowns") { layer = layer, hideFlags = HideFlags.DontSave };
                go.transform.SetParent(r.transform, false);
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                var s = go.AddComponent<MeshRenderer>();
                s.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                s.receiveShadows = false;
                s.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
                s.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
                pairs.Add((r, s));
                verts += mesh.vertexCount;
            }
            Last = $"{pairs.Count} land chunks, {verts} vertices in {Heights.Length} shells ({(Whole ? "folded whole, " + skirts + " skirt triangles left out" : "OLD: folded by the vertex")}), {skipped} chunks without a readable mesh, {lakes.Count} level waters, {(Time.realtimeSinceStartup - t0) * 1000f:0} ms";
            if (pairs.Count > 0 || skipped > 0) Debug.Log("[FarCrowns] " + Last);
        }

        static readonly List<Bounds> lakes = new List<Bounds>();
        static bool UnderWater(Vector3 w)
        {
            foreach (var b in lakes)
                if (w.y < b.max.y + 0.3f && w.x > b.min.x - 30f && w.x < b.max.x + 30f && w.z > b.min.z - 30f && w.z < b.max.z + 30f) return true;
            return false;
        }

        static Mesh Shells(Mesh src, Transform at)
        {
            var v = src.vertices; var n = src.normals; var t = src.triangles;
            if (v.Length == 0 || t.Length == 0 || n.Length != v.Length) return null;
            int K = Heights.Length;
            // (far-1219) the horizon chunks' 250 m skirts (PSXRacingBuilder.Horizon: walls hung under a chunk's open edge) are
            // no land: lifted, a skirt stood as a wall over the edge with the crowns' pattern drawn down it in stripes
            if (Whole)
            {
                var keep = new List<int>(t.Length);
                for (int i = 0; i + 2 < t.Length; i += 3)
                {
                    var fn = Vector3.Cross(v[t[i + 1]] - v[t[i]], v[t[i + 2]] - v[t[i]]);
                    float len = fn.magnitude;
                    if (len < 1e-6f || Mathf.Abs(fn.y) / len < 0.17f) { skirts++; continue; }
                    keep.Add(t[i]); keep.Add(t[i + 1]); keep.Add(t[i + 2]);
                }
                if (keep.Count == 0) return null;
                t = keep.ToArray();
            }
            // (far-1219) THE CHUNK FOLDS WHOLE: PSX/Lit folded each vertex out of the way (to the mesh's origin) by its own
            // distance, so a triangle across the shells' near or far edge was pulled from the mountains to the origin - the
            // owner's "strange artifacts stretching across mountains" (slide 1). Each vertex now carries its chunk's centre
            // (mesh space) and radius (m): the shader folds the chunk only when all of it is past an edge. w < 0 = OLD.
            var lb = src.bounds;
            var sc = at.lossyScale;
            float rad = lb.extents.magnitude * Mathf.Max(Mathf.Abs(sc.x), Mathf.Max(Mathf.Abs(sc.y), Mathf.Abs(sc.z))) + 2f * 22f;
            var chunk = new Vector4(lb.center.x, lb.center.y, lb.center.z, Whole ? rad : -1f);
            var vs = new Vector3[v.Length * K]; var ns = new Vector3[v.Length * K]; var cs = new Color32[v.Length * K]; var ts = new int[t.Length * K];
            var us = new Vector4[v.Length * K];
            for (int i = 0; i < us.Length; i++) us[i] = chunk;
            bool[] wet = null;
            if (lakes.Count > 0) { wet = new bool[v.Length]; for (int i = 0; i < v.Length; i++) wet[i] = UnderWater(at.TransformPoint(v[i])); }
            for (int k = 0; k < K; k++)
            {
                // the tallest first: what stands in front is drawn first
                var c = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(Heights[K - 1 - k] / 22f * 255f));
                System.Array.Copy(v, 0, vs, k * v.Length, v.Length);
                System.Array.Copy(n, 0, ns, k * v.Length, v.Length);
                for (int i = 0; i < v.Length; i++) cs[k * v.Length + i] = wet != null && wet[i] ? new Color32(0, 255, 255, c.a) : c;
                for (int i = 0; i < t.Length; i++) ts[k * t.Length + i] = t[i] + k * v.Length;
            }
            var m = new Mesh { name = src.name + "_FarCrowns", hideFlags = HideFlags.DontSave, indexFormat = vs.Length > 65000 ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16 };
            m.vertices = vs; m.normals = ns; m.colors32 = cs; m.SetUVs(2, us); m.triangles = ts;
            var b = src.bounds; b.Encapsulate(b.max + Vector3.up * 22f); m.bounds = b;
            m.UploadMeshData(Application.isPlaying);
            return m;
        }
    }
}
