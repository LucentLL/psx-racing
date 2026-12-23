using System.Collections.Generic;
using Unity.Collections;
using Unity.Jobs;
using UnityEngine;

namespace PSXRacing
{
    /// <summary>
    /// (grass 5.6, LAB "stagegrass") THE MOUNTAIN STAGES' GRASS AT ITS REAL SIZE, LIVE - on any stage scene as it is built, no
    /// scene build. The owner, 12-21: "Grass still looks low res and extremely large (blades of grass are feet long and inches
    /// wide)". Two things on a stage were blown up:
    ///   1. THE TUFTS. The forest pack's grass (0.19 to 0.44 m tall as modelled, blades 4 to 9 mm wide) was planted at 1.5 to
    ///      2.6 times its size. Now each big tuft is taken for what it covered: in the same footprint stand two to six tufts at
    ///      0.9 to 1.45 times (0.2 to 0.6 m, a roadside's rough grass), so the ground is as closed as it was and a little
    ///      closer. DENSER, NOT BIGGER. Within 6 m of the paved edge, where the builder had already brought the lone tufts down
    ///      to half a metre, two more stand beside each. The new tufts keep the builder's rules: on the ground (a ray down to
    ///      it), never nearer the road than its own cover (0.9 m off the edge), never at or in a solid (a rail, a wall, a rock).
    ///   2. THE MOWN VERGE'S PHOTOGRAPH (Grass01_BigUV, summer and spring): 8.7 m a repeat, its blades 12 mm wide and 16 to 27 cm
    ///      long. Now 3.25 m a repeat, as the city's lawn (4 to 5 mm, 6 to 10 cm), with the same sheet at 6.7 m over it in broad
    ///      patches so the repeat does not read along the road.
    /// OLD: the arrays and the material scales as the scene holds them. PSX_STAGE_GRASSLIVE=0 / 1 holds the row.
    /// </summary>
    public static class StageGrass
    {
        public static readonly bool Default = false;   // (until judged in the game)
        static bool real = EnvOr("PSX_STAGE_GRASSLIVE", Default);
        static bool EnvOr(string k, bool d) { var v = System.Environment.GetEnvironmentVariable(k); return string.IsNullOrEmpty(v) ? d : v != "0"; }

        /// <summary>LAB "stagegrass": true = real size.</summary>
        public static bool Real
        {
            get => real;
            set
            {
                if (real == value) return;
                real = value;
                MeshForest.StageGrassAll(real);
                PushVerge();
            }
        }

        // ---- the mown verge's photograph ----
        /// <summary>The verge sheet's repeats a ground UV unit at 3.25 m a repeat (every mountain stage's ground runs one unit in 13 m; as built the
        /// sheet repeats 1.5 times in it, 8.7 m).</summary>
        const float VergeNew = 4f;
        const string Sheet = "Grass01_BigUV";
        /// <summary>A verge material as its scene was built (put back exactly), and whether it wears the real size now.</summary>
        sealed class Was { public Vector2 scale; public Texture blendTex; public Vector4 blend; public Color blendTint; public bool blendOn, now; public Texture town; public Color tint; public float rep; }
        static readonly Dictionary<Material, Was> verge = new Dictionary<Material, Was>();
        public static int VergeMats => verge.Count;
        /// <summary>The mown verge in the dresses that show grass (LawnBlades stands its blades on these): green in spring and summer,
        /// the ground's own straw in fall. Winter's is bare leaf litter, snow's is snow: none.</summary>
        public static readonly HashSet<Material> BladeSet = new HashSet<Material>();
        static void AddBlades(SeasonDress.Entry e)
        {
            bool mown = e.baseMat != null && verge.ContainsKey(e.baseMat);
            if (e.variants != null) foreach (var m in e.variants) if (m != null && verge.ContainsKey(m)) mown = true;
            if (!mown) return;
            if (e.baseMat != null) BladeSet.Add(e.baseMat);
            if (e.variants == null) return;
            foreach (var m in e.variants) if (m != null) BladeSet.Add(m);
            foreach (int d in new[] { (int)Season.Winter, Seasons.DressSnow }) if (d < e.variants.Length && e.variants[d] != null) BladeSet.Remove(e.variants[d]);
        }

        /// <summary>A scene's wardrobe is up (SeasonDress.Register): its mown-verge materials found, and dressed as the row says.</summary>
        public static void Scene(SeasonDress.Entry[] entries)
        {
            AsBuilt();
            if (entries == null) return;
            foreach (var e in entries)
            {
                if (e == null) continue;
                // (bldgmtn 12-23) a mountain town's lawns come dressed from the scene (evened, at their real size, a colour and leaves a season): nothing of
                // theirs is written here; the real blades stand on them in the dresses that show grass
                if (e.role == "townlawn")
                {
                    if (e.variants != null) for (int d = 0; d < e.variants.Length; d++) if (e.variants[d] != null && d != (int)Season.Winter && d != Seasons.DressSnow) BladeSet.Add(e.variants[d]);
                    continue;
                }
                Add(e.baseMat);
                if (e.variants != null) foreach (var m in e.variants) Add(m);
                AddBlades(e);
            }
            PushVerge();
        }

        static void Add(Material m)
        {
            // (the city's lawn wears the same sheet, at its own size: CityLawnSet's)
            if (m == null || verge.ContainsKey(m) || m.name.StartsWith("CityGround") || !m.HasProperty("_MainTex")) return;
            var t = m.mainTexture;
            if (t == null || t.name != Sheet) return;
            verge[m] = new Was
            {
                scale = m.mainTextureScale,
                blendTex = m.HasProperty("_BlendTex") ? m.GetTexture("_BlendTex") : null,
                blend = m.HasProperty("_BlendParams") ? m.GetVector("_BlendParams") : Vector4.zero,
                blendTint = m.HasProperty("_BlendTint") ? m.GetColor("_BlendTint") : Color.white,
                blendOn = m.IsKeywordEnabled("PSX_GROUNDBLEND"),
            };
        }

        /// <summary>Lake Lure's lawns and low grass cuts (LakeLure_TownGrass, _BankGrass) wear another, coarser photograph, 4 and 4.5 m a repeat,
        /// and no season of their own. Under the real blades they get the verge's sheet at its size and the verge's colour, while grass is
        /// green or turning; in winter and in snow they stay as built. Called for every material of the scene's one search (LawnBlades.Stage).</summary>
        internal static void Lawn(Material m)
        {
            if (m == null || verge.ContainsKey(m)) return;
            bool bank = m.name.EndsWith("_BankGrass", System.StringComparison.Ordinal);
            if (!bank && !m.name.EndsWith("_TownGrass", System.StringComparison.Ordinal)) return;
            int d = SeasonDress.AppliedGround;
            if (d < 0 || d == (int)Season.Winter || d == Seasons.DressSnow || !m.HasProperty("_BlendTex") || !m.HasProperty("_LawnEven")) return;
            Texture sheet = null;
            foreach (var kv in verge) if (kv.Key != null && kv.Value.town == null) { sheet = kv.Key.mainTexture; break; }
            if (sheet == null || m.mainTexture == null) return;
            var w = new Was
            {
                scale = m.mainTextureScale, blendTex = m.GetTexture("_BlendTex"), blend = m.GetVector("_BlendParams"), blendTint = m.GetColor("_BlendTint"),
                blendOn = m.IsKeywordEnabled("PSX_GROUNDBLEND"), town = TextureTier.OriginalOf(m.mainTexture) ?? m.mainTexture, tint = m.color, rep = (bank ? 4.5f : 4f) / 3.25f,
            };
            townSheet = sheet; verge[m] = w; BladeSet.Add(m);
            if (LawnBlades.On) Put(m, w, true);
        }
        static Texture townSheet;

        /// <summary>The verge as the rows say. A row that is OFF writes nothing: the materials stay the scene's own.</summary>
        public static void PushVerge() { foreach (var kv in verge) { bool to = kv.Value.town != null ? LawnBlades.On : VergeReal; if (kv.Key != null && (to || kv.Value.now)) Put(kv.Key, kv.Value, to); } }
        /// <summary>The verge's photograph at its real size: with this row, and under the real blades (LawnBlades), whose size it must share.</summary>
        static bool VergeReal => real || LawnBlades.On;
        static void AsBuilt() { foreach (var kv in verge) if (kv.Key != null && kv.Value.now) Put(kv.Key, kv.Value, false); verge.Clear(); BladeSet.Clear(); }

        static void Put(Material m, Was w, bool now)
        {
            w.now = now;
            // (the old sheet's HD normal and roughness go with it; put back, Stamp dresses the original in its tier again)
            if (w.town != null && now) m.DisableKeyword("PSX_HD");
            // (Stamp: the old sheet is raw 16-bit data the shader decodes, the new one is not: without it these lawns were nearly black)
            if (w.town != null) { m.mainTexture = now ? townSheet : w.town; m.color = now ? Color.white : w.tint; PSXTexDecode.Stamp(m); }
            m.mainTextureScale = now ? Vector2.one * (w.town != null ? w.rep : VergeNew) : w.scale;
            if (m.HasProperty("_BlendTex")) m.SetTexture("_BlendTex", now ? m.mainTexture : w.blendTex);
            if (m.HasProperty("_BlendParams")) m.SetVector("_BlendParams", now ? new Vector4(1f / 6.7f, 9f, 0.45f, 1f) : w.blend);
            if (m.HasProperty("_BlendTint")) m.SetColor("_BlendTint", now ? Color.white : w.blendTint);
            if (now || w.blendOn) m.EnableKeyword("PSX_GROUNDBLEND"); else m.DisableKeyword("PSX_GROUNDBLEND");
            m.SetVector(CityLawnSet.IdGraze, now && CityLawnSet.Low ? CityLawnSet.LowParams : Vector4.zero);
            LawnBlades.Dress(m, now && LawnBlades.On);
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            // (the editor: a play session must not leave the material assets changed)
            Application.quitting += AsBuilt;
        }
    }

    public partial class MeshForest
    {
        /// <summary>The tufts' scales at real size (the pack's 0.19 to 0.44 m at 0.2 to 0.6 m).</summary>
        const float SGrassS0 = 0.9f, SGrassS1 = 1.45f;
        /// <summary>What the new tufts cover against the footprint of the old one; the near band (m from the paved edge) and its tufts a place;
        /// past this far from the road (m) two a place are enough (the wood hides them).</summary>
        const float SGrassCover = 1.2f, SGrassNearM = 6f, SGrassFarM = 26f;
        const int SGrassNearTufts = 3;

        // the scene's own arrays, kept while the real-size ones stand in their place
        Vector4[] sgInst; Vector2[] sgSv, sgTilt; int[] sgStart, sgCount;
        bool sgOn;
        /// <summary>What the last fit did (the log and the tools): big tufts taken down, tufts added, places the ground or a solid refused, ms.</summary>
        public string StageGrassReport { get; private set; }
        public int StageGrassAdded { get; private set; }

        /// <summary>Every stage forest standing, now (LAB).</summary>
        public static void StageGrassAll(bool on) { foreach (var f in live) if (f != null) f.StageGrassSet(on); }

        /// <summary>This forest's grass as the row says; its tables and buffers are made again when it was up already.</summary>
        public void StageGrassSet(bool on)
        {
            if (pooled || on == sgOn || variants == null || chunks == null || inst == null) return;
            if (!StageGrassArrays(on)) return;
            if (!inited) return;
            ReleaseGpu();
            gpuTried = false; localM = null; worldM = null; preBuilt = false; cardsKnown = false; lastOn = false;
            lastDress = -3;                 // (the next frame dresses the new draws)
            bool gpu = GpuDriven && InitGpu();
            if (!gpu) EnsureLegacy();
        }

        /// <summary>The first fit runs as the forest wakes; if the scene's colliders were not up yet (no place met the ground) it is made once more here.</summary>
        void Start()
        {
            if (pooled || !sgOn || StageGrassAdded > 0) return;
            StageGrassSet(false); StageGrassSet(true);
        }

        static bool IsForestGrass(Variant v)
        {
            var m = v != null && v.lods != null && v.lods.Length > 0 ? v.lods[0] : null;
            return m != null && m.name.StartsWith("grass_beech_forest");
        }

        /// <summary>A surface grass grows out of, by its object's name (the pavement fringe's own list, and the road itself).</summary>
        static bool IsSoil(string n)
        {
            foreach (var no in NotSoil) if (n.IndexOf(no, System.StringComparison.Ordinal) >= 0) return false;
            return true;
        }
        static readonly string[] NotSoil = { "Wall", "Walk", "Deck", "Bridge", "Gutter", "Rail", "Pad", "Side", "Stair", "Lot", "Drive", "Tunnel", "Portal", "Road", "Kerb", "Water", "Sea", "Lake", "River", "Roof", "House", "Dock" };

        static uint SGHash(float x, float z, uint salt)
        {
            uint h = (uint)Mathf.FloorToInt(x * 13.7f) * 73856093u ^ (uint)Mathf.FloorToInt(z * 13.7f) * 19349663u ^ salt * 83492791u;
            h ^= h >> 13; h *= 0x5bd1e995u; h ^= h >> 15; h *= 0x2c1b3c6du; h ^= h >> 12;
            return h;
        }

        /// <summary>The instance arrays at real size, or the scene's own again. False: nothing to do (a forest without the pack's grass).</summary>
        bool StageGrassArrays(bool on)
        {
            if (on == sgOn) return false;
            if (!on)
            {
                inst = sgInst; instScaleVar = sgSv; instTilt = sgTilt;
                for (int c = 0; c < chunks.Length; c++) { chunks[c].start = sgStart[c]; chunks[c].count = sgCount[c]; }
                sgInst = null; sgSv = null; sgTilt = null; sgStart = null; sgCount = null;
                sgOn = false;
                return true;
            }
            var clock = System.Diagnostics.Stopwatch.StartNew();
            int nv = variants.Length;
            var grass = new bool[nv]; var forms = new List<int>(); var rad = new float[nv];
            for (int v = 0; v < nv; v++)
            {
                if (!IsForestGrass(variants[v])) continue;
                grass[v] = true; forms.Add(v);
                // (the tuft's half width at scale 1, from its mesh under the model's own transform)
                var b = variants[v].lods[0].bounds; var e = Vector3.zero;
                for (int k = 0; k < 3; k++)
                {
                    var ax = variants[v].pre.MultiplyVector(k == 0 ? new Vector3(b.extents.x, 0f, 0f) : k == 1 ? new Vector3(0f, b.extents.y, 0f) : new Vector3(0f, 0f, b.extents.z));
                    e += new Vector3(Mathf.Abs(ax.x), Mathf.Abs(ax.y), Mathf.Abs(ax.z));
                }
                rad[v] = Mathf.Max(e.x, e.z);
            }
            if (forms.Count == 0) { StageGrassReport = "no forest grass in this scene"; return false; }

            // the road, in 16 m cells: how far a tuft stands from the paved edge
            var path = FindFirstObjectByType<TrackPath>();
            var road = new Dictionary<long, List<int>>(); float half = 0f; Matrix4x4 toW = transform.localToWorldMatrix, toL = transform.worldToLocalMatrix;
            const float CellM = 32f;
            long Cell(float x, float z) => ((long)Mathf.FloorToInt(x / CellM) << 32) ^ (uint)Mathf.FloorToInt(z / CellM);
            var line = new Vector3[path != null && path.Count > 1 ? path.Count + 1 : 0];
            if (line.Length > 0)
            {
                half = path.roadWidth * 0.5f;
                for (int i = 0; i < line.Length; i++) line[i] = path.GetPoint(i);   // (the last: the first again on a loop, itself on a road with ends)
                for (int i = 0; i + 1 < line.Length; i++)
                {
                    var p = line[i]; long k = Cell(p.x, p.z);
                    if (!road.TryGetValue(k, out var l)) road[k] = l = new List<int>(8);
                    l.Add(i);
                }
            }
            float RoadD(float x, float z)
            {
                float best = 1e9f;
                for (int dz = -1; dz <= 1; dz++)
                    for (int dx = -1; dx <= 1; dx++)
                    {
                        if (!road.TryGetValue(Cell(x + dx * CellM, z + dz * CellM), out var l)) continue;
                        foreach (int i in l)
                        {
                            Vector3 a = line[i], b = line[i + 1];
                            float ex = b.x - a.x, ez = b.z - a.z, el = ex * ex + ez * ez;
                            if (el > 400f) { ex = ez = 0f; el = 1f; }   // (a stage's last point back to its first)
                            float t = el > 1e-6f ? Mathf.Clamp01(((x - a.x) * ex + (z - a.z) * ez) / el) : 0f;
                            float qx = a.x + ex * t - x, qz = a.z + ez * t - z;
                            best = Mathf.Min(best, qx * qx + qz * qz);
                        }
                    }
                return best > 1e8f ? 1e4f : Mathf.Sqrt(best);
            }

            // 1) the places wanted: per tuft how many more, where, which form, how big (worker threads: arithmetic on plain arrays only)
            int n = inst.Length, down = 0, near = 0;
            const int Most = 5;                                  // (tufts more a place at most)
            var newScale = new float[n]; var tuft = new List<int>(n / 6);
            for (int i = 0; i < n; i++)
            {
                newScale[i] = instScaleVar[i].x; int v = (int)instScaleVar[i].y;
                if (v >= 0 && v < nv && grass[v] && newScale[i] >= 0.05f) tuft.Add(i);
            }
            var pl = new Vector4[tuft.Count * Most]; var ps = new Vector2[tuft.Count * Most]; var pn = new byte[tuft.Count];
            var heights = new float[nv]; for (int v = 0; v < nv; v++) heights[v] = variants[v] != null ? variants[v].height : 1f;
            var plants = inst; var scales = instScaleVar;
            System.Threading.Tasks.Parallel.For(0, tuft.Count, q =>
            {
                int i = tuft[q], v = (int)scales[i].y; float s = scales[i].x;
                var w = toW.MultiplyPoint3x4(new Vector3(plants[i].x, plants[i].y, plants[i].z));
                uint h = SGHash(w.x, w.z, 1u);
                float d = RoadD(w.x, w.z), edge = d - half;
                bool big = s > SGrassS1, close = edge < SGrassNearM;
                if (big) { newScale[i] = Mathf.Lerp(SGrassS0, SGrassS1, (h & 1023u) / 1023f); System.Threading.Interlocked.Increment(ref down); }
                if (!big && !close) return;
                // as many as cover what the old one covered (its area over theirs), a little closer
                int tufts = big ? Mathf.Clamp(Mathf.RoundToInt(SGrassCover * s * s / 1.41f), 2, Most + 1) : 1;
                if (close) { tufts = Mathf.Max(tufts, SGrassNearTufts); System.Threading.Interlocked.Increment(ref near); }
                if (d > SGrassFarM) tufts = Mathf.Min(tufts, 2);
                float reach = Mathf.Max(big ? rad[v] * (s - 0.6f * newScale[i]) : rad[v] * 1.6f, 0.3f);
                float a0 = ((h >> 10) & 1023u) / 1023f * Mathf.PI * 2f;
                for (int k = 1; k < tufts; k++)
                {
                    uint g = SGHash(w.x, w.z, (uint)(k * 7 + 3));
                    float a = a0 + Mathf.PI * 2f * (k - 1 + 0.7f * ((g & 255u) / 255f - 0.5f)) / (tufts - 1);
                    float r = reach * Mathf.Lerp(0.55f, 1f, ((g >> 8) & 255u) / 255f);
                    float x = w.x + Mathf.Cos(a) * r, z = w.z + Mathf.Sin(a) * r;
                    // (never nearer the road than the builder's own cover: 0.9 m off the paved edge; within 2.5 m of it no taller than half a metre)
                    float here = edge < 4f ? RoadD(x, z) - half : edge;
                    if (here < 0.9f) continue;
                    int form = forms[(int)((g >> 12) % (uint)forms.Count)];
                    float fs = Mathf.Lerp(SGrassS0, SGrassS1, ((g >> 4) & 255u) / 255f);
                    if (here < 2.5f) fs = Mathf.Min(fs, 0.5f / Mathf.Max(0.05f, heights[form]));
                    int o = q * Most + pn[q]++;
                    pl[o] = new Vector4(x, w.y, z, (g >> 16) % 360u); ps[o] = new Vector2(fs, form);
                }
            });
            var ownerOf = new List<int>(n / 4); var want = new List<Vector4>(n / 4); var wantSv = new List<Vector2>(n / 4);
            for (int q = 0; q < tuft.Count; q++) for (int k = 0; k < pn[q]; k++) { ownerOf.Add(tuft[q]); want.Add(pl[q * Most + k]); wantSv.Add(ps[q * Most + k]); }

            // 2) the ground under each (a ray from 1.2 m over the old tuft's foot), and no solid at it
            int m = want.Count, noGround = 0, solid = 0;
            var ok = new bool[m];
            if (m > 0)
            {
                Physics.SyncTransforms();
                var rays = new NativeArray<RaycastCommand>(m, Allocator.TempJob);
                var hits = new NativeArray<RaycastHit>(m, Allocator.TempJob);
                var qp = new QueryParameters(~(1 << City.CityTrees.FoliageLayer), false, QueryTriggerInteraction.Ignore, false);
                for (int k = 0; k < m; k++) rays[k] = new RaycastCommand(new Vector3(want[k].x, want[k].y + 1.2f, want[k].z), Vector3.down, qp, 2.4f);
                RaycastCommand.ScheduleBatch(rays, hits, 256, 1).Complete();
                var balls = new NativeArray<OverlapSphereCommand>(m, Allocator.TempJob);
                var met = new NativeArray<ColliderHit>(m, Allocator.TempJob);
                var sp = new QueryParameters(1 << TreeTrunks.SolidLayer, false, QueryTriggerInteraction.Ignore, false);
                for (int k = 0; k < m; k++)
                {
                    float y = hits[k].colliderEntityId != EntityId.None ? hits[k].point.y : want[k].y;
                    balls[k] = new OverlapSphereCommand(new Vector3(want[k].x, y + 0.28f, want[k].z), 0.24f, sp);
                }
                OverlapSphereCommand.ScheduleBatch(balls, met, 256, 1).Complete();
                var soil = new Dictionary<EntityId, bool>();
                for (int k = 0; k < m; k++)
                {
                    var id = hits[k].colliderEntityId;
                    if (id == EntityId.None || hits[k].normal.y < 0.5f) { noGround++; continue; }
                    if (!soil.TryGetValue(id, out bool earth)) { var hc = hits[k].collider; soil[id] = earth = hc != null && hc.gameObject.layer != TreeTrunks.SolidLayer && IsSoil(hc.gameObject.name); }
                    if (!earth) { noGround++; continue; }
                    if (met[k].entityId != EntityId.None) { solid++; continue; }
                    want[k] = new Vector4(want[k].x, hits[k].point.y - 0.03f, want[k].z, want[k].w);
                    ok[k] = true;
                }
                rays.Dispose(); hits.Dispose(); balls.Dispose(); met.Dispose();
            }
            int added = 0; foreach (var b in ok) if (b) added++;

            // 3) the arrays laid again, chunk by chunk (a chunk's plants stay together)
            sgInst = inst; sgSv = instScaleVar; sgTilt = instTilt;
            sgStart = new int[chunks.Length]; sgCount = new int[chunks.Length];
            bool tilted = instTilt != null && instTilt.Length > 0;
            var outI = new Vector4[n + added]; var outS = new Vector2[n + added]; var outT = tilted ? new Vector2[n + added] : instTilt;
            var firstOf = new int[n + 1];   // (the wants are in the tufts' own order)
            { int k = 0; for (int i = 0; i <= n; i++) { while (k < m && ownerOf[k] < i) k++; firstOf[i] = k; } }
            var taken = new bool[n];
            int at = 0;
            void Lay(int i)
            {
                taken[i] = true;
                outI[at] = sgInst[i]; outS[at] = new Vector2(newScale[i], sgSv[i].y); if (tilted) outT[at] = i < sgTilt.Length ? sgTilt[i] : Vector2.zero; at++;
                for (int k = firstOf[i]; k < m && ownerOf[k] == i; k++)
                {
                    if (!ok[k]) continue;
                    var lp = toL.MultiplyPoint3x4(new Vector3(want[k].x, want[k].y, want[k].z));
                    outI[at] = new Vector4(lp.x, lp.y, lp.z, want[k].w); outS[at] = wantSv[k]; if (tilted) outT[at] = Vector2.zero; at++;
                }
            }
            for (int c = 0; c < chunks.Length; c++)
            {
                var ch = chunks[c];
                sgStart[c] = ch.start; sgCount[c] = ch.count;
                int s0 = at;
                for (int i = Mathf.Max(0, ch.start), e = Mathf.Min(n, ch.start + ch.count); i < e; i++) if (!taken[i]) Lay(i);
                ch.start = s0; ch.count = at - s0;
            }
            for (int i = 0; i < n; i++) if (!taken[i]) Lay(i);   // (plants of no chunk: never drawn, kept)
            if (at != outI.Length) { System.Array.Resize(ref outI, at); System.Array.Resize(ref outS, at); if (tilted) System.Array.Resize(ref outT, at); }
            inst = outI; instScaleVar = outS; instTilt = outT;
            sgOn = true;
            StageGrassAdded = added;
            StageGrassReport = $"{down} big tufts brought to {SGrassS0}-{SGrassS1}x, {near} places within {SGrassNearM:0} m of the edge, {added} tufts added ({noGround} places without ground, {solid} at a solid), {n} -> {at} plants, {clock.Elapsed.TotalMilliseconds:0} ms";
            Debug.Log("[MeshForest] stage grass at real size: " + StageGrassReport);
            return true;
        }
    }
}
