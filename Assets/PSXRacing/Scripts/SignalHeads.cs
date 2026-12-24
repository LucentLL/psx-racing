using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using PSXRacing.City;

namespace PSXRacing
{
    /// <summary>
    /// THE OWNER'S SIGNAL HEADS ON THE CITY'S SIGNALS, LIVE (LIGHTS, 2026-12-21; LAB row "signalheads").
    ///
    /// His models SM_SignalHead3_A and SM_SignalHeadPed_A were delivered on 12-17 and stood nowhere: the generator draws a
    /// signal head as a black box, a plate and three flat squares inside each baked tile, and the street-prop kit had no
    /// socket for it. Nothing has to be baked again: a baked tile's lens mesh (CitySignals.EmitHead: three squares a head, red
    /// over yellow over green, the channel in the V of their UV) says where every head hangs, which way it faces and which
    /// channel of the signal plan it shows. When a tile's junction furniture stands up this
    ///   - hangs a copy of the tile's furniture mesh without the old head's own faces (housing, plate, visors) in its place - the
    ///     poles, the arms, the hangers and the wires stay as they are; the tile's own mesh is never written to, and is worn
    ///     again when the row goes to OLD;
    ///   - draws the model's housing there, instanced, its three levels at 25 and 70 m and the last one as far as the tile;
    ///   - gives each head three round domed lenses in one mesh a tile, on the lens material the city already uses, with their own
    ///     small texture: INCANDESCENT (1999, no LEDs): a filament's hot middle and a darker rim, warm colours, and a lamp that
    ///     takes a fifth of a second to come up and to go out. The clock is CitySignals' own (AspectOf): what the traffic obeys;
    ///   - at the junctions with crosswalks, hangs the PEDESTRIAN head on the signal poles that stand by a crosswalk's ends,
    ///     facing along it: WALK while the lane it crosses has red and will keep it, then DONT WALK flashing, then steady.
    /// The halos stay CitySignals' (they sit in front of the lenses, lit after dark).
    /// Without the models in the build (Resources/CityProps/signalhead3_*, written by tools/signal-heads.ps1: the owner's art,
    /// never committed) nothing changes at all.
    /// Off (the row on OLD): no object, no per-frame work. PSX_SIGNALHEADS=1: on.
    /// </summary>
    public sealed class SignalHeads : MonoBehaviour
    {
        public static bool On = System.Environment.GetEnvironmentVariable("PSX_SIGNALHEADS") == "1";
        /// <summary>The LAB row's default.</summary>
        public static bool Default => false;
        /// <summary>Tools: the row and its apply in one, so a run can flip it (PerfTour "set:SignalHeads.Shown:1").</summary>
        public static bool Shown { get => On; set { if (On == value) return; On = value; Apply(); } }
        /// <summary>Tools: the pedestrian heads too.</summary>
        public static bool Pedestrian = System.Environment.GetEnvironmentVariable("PSX_SIGNALHEADS_PED") != "0";

        // CitySignals' own numbers (private there): the head's box and its lenses
        const float HeadH = 1.06f, HeadD = 0.26f, LensStep = 0.34f, LensZ = HeadD * 0.5f + 0.012f;
        // the model's: foot at the origin, front +Z, 1.07 m tall; its three lenses
        const float ModelH = 1.07f, ModelLensR = 0.124f, ModelLensRim = 0.116f, ModelLensDome = 0.034f;
        static readonly float[] ModelLensY = { 0.892f, 0.535f, 0.178f };   // red, yellow, green
        // the pedestrian model: 0.45 m square, its lens a square of 0.372 at z 0.08..0.10
        const float PedH = 0.45f, PedLensHalf = 0.178f, PedLensZ = 0.104f, PedBottomM = 2.45f;

        public const float Lod1M = 25f, Lod2M = 70f, PedCullM = 220f;

        static SignalHeads inst;
        static bool looked;
        static readonly Mesh[] headLod = new Mesh[3], pedLod = new Mesh[3];
        static Material headMat, pedMat;
        /// <summary>The model is in this build.</summary>
        public static bool Have { get { Look(); return headLod[0] != null && headMat != null; } }
        /// <summary>Tools: heads drawn, pedestrian heads, tiles, the last frame's ms on the main thread.</summary>
        public static int Heads { get; private set; }
        public static int Peds { get; private set; }
        public static int Tiles => inst != null ? inst.tiles.Count : 0;
        public static float LastMs { get; private set; }

        sealed class Tile
        {
            public GameObject root, made;
            public MeshFilter furnitureAt;  // the tile's furniture, and its own mesh (never written to)
            public Mesh furniture, ours;    // ours: the copy without the old heads' faces, worn while the row is on
            public Renderer oldLenses;
            public Mesh lensMesh, pedMesh;
            public readonly List<Matrix4x4> heads = new List<Matrix4x4>(), peds = new List<Matrix4x4>();
            public readonly List<Vector3> at = new List<Vector3>(), pedAt = new List<Vector3>();
            public readonly List<int> rows = new List<int>();
        }
        readonly Dictionary<GameObject, Tile> tiles = new Dictionary<GameObject, Tile>();
        static bool dirty;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Hook()
        {
            CityWorld.TileBuilt -= OnTile;
            CityWorld.TileBuilt += OnTile;
        }
        static void OnTile(CityWorld.TileTiming t) { if (On) { dirty = true; Ensure(); } }

        /// <summary>The LAB row's apply: stand the heads up on every live tile, or put the old ones back.</summary>
        public static void Apply()
        {
            if (On) { dirty = true; Ensure(); return; }
            if (inst == null) return;
            inst.DropAll();
            Destroy(inst.gameObject);
            inst = null;
        }

        static void Ensure()
        {
            if (inst != null || !Application.isPlaying || !Have) return;
            var go = new GameObject("SignalHeads") { hideFlags = HideFlags.HideAndDontSave };
            DontDestroyOnLoad(go);
            inst = go.AddComponent<SignalHeads>();
        }

        static void Look()
        {
            if (looked) return;
            looked = true;
            headMat = LoadLods("signalhead3", headLod);
            pedMat = LoadLods("signalheadped", pedLod);
            Debug.Log("[SignalHeads] the owner's signal head " + (headMat != null ? "is in the build" : "is not in the build (the old heads stay)") +
                      "; the pedestrian head " + (pedMat != null ? "too" : "is not"));
        }

        /// <summary>A housing's three levels (tools/city/signal_heads.py's format) and its material: the one the street props
        /// wear (PSX/Lit, instanced) with the head's own colour map. Null: not in this build.</summary>
        static Material LoadLods(string key, Mesh[] lod)
        {
            var geo = Resources.Load<TextAsset>(CityPropKit.ResourceDir + key + "_geo");
            var col = Resources.Load<Texture2D>(CityPropKit.ResourceDir + key + "_col");
            if (geo == null || col == null) return null;
            try
            {
                var b = geo.bytes;
                if (b.Length < 8 || b[0] != 'S' || b[1] != 'G' || b[2] != 'H' || b[3] != '1') return null;
                int p = 4, levels = System.BitConverter.ToInt32(b, p); p += 4;
                for (int l = 0; l < levels && l < 3; l++)
                {
                    int nv = System.BitConverter.ToInt32(b, p), ni = System.BitConverter.ToInt32(b, p + 4); p += 8;
                    var v = new Vector3[nv]; var n = new Vector3[nv]; var u = new Vector2[nv]; var idx = new int[ni];
                    float F() { float f = System.BitConverter.ToSingle(b, p); p += 4; return f; }
                    for (int i = 0; i < nv; i++) { v[i] = new Vector3(F(), F(), F()); n[i] = new Vector3(F(), F(), F()); u[i] = new Vector2(F(), F()); }
                    for (int i = 0; i < ni; i++) { idx[i] = System.BitConverter.ToUInt16(b, p); p += 2; }
                    var m = new Mesh { name = key + "_LOD" + l, hideFlags = HideFlags.HideAndDontSave };
                    m.SetVertices(v); m.SetNormals(n); m.SetUVs(0, u);
                    var white = new Color32[nv]; for (int i = 0; i < nv; i++) white[i] = new Color32(255, 255, 255, 255);
                    m.colors32 = white;
                    m.SetTriangles(idx, 0, true);
                    m.UploadMeshData(true);
                    lod[l] = m;
                }
            }
            catch (System.Exception e) { Debug.LogWarning("[SignalHeads] " + key + " cannot be read (" + e.Message + "): the old heads stay"); lod[0] = null; return null; }
            if (lod[0] == null) return null;
            if (lod[1] == null) lod[1] = lod[0];
            if (lod[2] == null) lod[2] = lod[1];
            Material like = null;
            foreach (var name in new[] { "SM_LitterBin_A", "SM_BenchUptown_A" })
            {
                var go = Resources.Load<GameObject>(CityPropKit.ResourceDir + name);
                if (go == null) continue;
                foreach (var mr in go.GetComponentsInChildren<MeshRenderer>(true))
                    foreach (var m in mr.sharedMaterials) if (like == null && m != null && m.shader != null && m.shader.name == "PSX/Lit") like = m;
                if (like != null) break;
            }
            var sh = like == null ? Shader.Find("PSX/Lit") : null;
            if (like == null && sh == null) return null;
            var mat = like != null ? new Material(like) : new Material(sh);
            mat.name = "SignalHead_" + key; mat.hideFlags = HideFlags.HideAndDontSave;
            mat.mainTexture = col;
            if (mat.HasProperty("_Color")) mat.SetColor("_Color", Color.white);
            mat.enableInstancing = true;
            PSXTexDecode.Stamp(mat);
            return mat;
        }

        // ==================================================================
        //  THE LENSES' TEXTURE: a row per channel in view, 8 texels a lens from its rim to its middle
        // ==================================================================
        const int StepsN = 8, KindsN = 5, ColsN = StepsN * KindsN, RowsN = 512;   // red, yellow, green | DONT WALK, WALK
        /// <summary>
        /// THIS TEXTURE FROZE THE GRAPHICS CARD (GPUCRASH, 12-24; PC138B, the owner's city: nvlddmkm 153, the device hung in the
        /// first picture of the paint's reflections, 2 to 13 s after the car stood in the street). With this row alone on it
        /// froze; without the instanced housings, or with the furniture mesh left alone, it still froze; with the lamps' texture
        /// sent once and never again it did not. The likely reason: it was rewritten in LateUpdate, where CarReflections hands
        /// its picture, with these lenses in it, to the card. So: the lamps are written in <see cref="Update"/>, before anything
        /// of the frame is drawn (as CitySignals does with its own), and always into the texture of the ring used longest ago.
        /// </summary>
        static readonly Texture2D[] lampRing = new Texture2D[4];
        static int lampAt;
        /// <summary>(12-24, a precaution: no freeze is known from it) with a lamp on the move every frame the ring of four came
        /// round after three frames, whatever the card still had to draw. Now a texture is written again only once it has rested
        /// (GpuSafe.cs, PSX_SAFE_RINGS; 0 = the ring of four).</summary>
        static readonly RestRing<Texture2D> lampRest = new RestRing<Texture2D>(8, NewLampTex);
        static Texture2D NewLampTex() => new Texture2D(ColsN, RowsN, TextureFormat.RGBA32, false)
        { name = "SignalHeadLenses", filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave };
        static Texture2D NextLampTex()
        {
            if (GpuSafe.Rings) return lampRest.Next();
            lampAt = (lampAt + 1) % lampRing.Length;
            if (lampRing[lampAt] == null) lampRing[lampAt] = NewLampTex();
            return lampRing[lampAt];
        }
        static Texture2D lampTex;   // the one the lenses wear now
        static Material lampMat;
        static Color32[] px;
        /// <summary>A row is a channel some live tile shows; given back when the last such tile goes (a drive across the city
        /// meets thousands of channels, the ring a few hundred at a time).</summary>
        static readonly Dictionary<int, int> rowOf = new Dictionary<int, int>();
        static readonly int[] rowChan = new int[RowsN], rowRef = new int[RowsN];
        static readonly bool[] rowPed = new bool[RowsN], rowMoving = new bool[RowsN];
        static int rowTop;
        static float[] level;      // rows x 5, 0 dark .. 1 burning (-1: not lit yet)
        // a tungsten filament behind a tinted prismatic glass: the middle washed toward the filament's own colour, the rim the
        // glass's (CitySignals.LitColour's hues); dark glass by day is nearly black with its tint
        // (read bilinearly: a lens's coordinate runs from the middle of its first texel to the middle of its last, on the middle of
        // its row, so nothing of a neighbour comes in and the glass goes from rim to middle without rings)
        static readonly Color[] Core = { new Color(1.00f, 0.27f, 0.13f), new Color(1.00f, 0.86f, 0.42f), new Color(0.72f, 1.00f, 0.84f), new Color(1.00f, 0.60f, 0.22f), new Color(1.00f, 0.97f, 0.88f) };
        static readonly Color[] Rim = { new Color(0.80f, 0.07f, 0.035f), new Color(0.88f, 0.55f, 0.10f), new Color(0.22f, 0.72f, 0.48f), new Color(0.90f, 0.42f, 0.10f), new Color(0.86f, 0.83f, 0.76f) };
        static readonly Color[] Dark = { new Color(0.17f, 0.035f, 0.030f), new Color(0.17f, 0.115f, 0.022f), new Color(0.022f, 0.130f, 0.090f), new Color(0.07f, 0.045f, 0.03f), new Color(0.06f, 0.06f, 0.06f) };

        static int RowOf(int channel, Tile t, bool ped)
        {
            if (!rowOf.TryGetValue(channel, out int r))
            {
                for (r = 0; r < RowsN; r++) if (rowRef[r] == 0) break;
                if (r == RowsN) return RowsN - 1;       // (never met: 512 channels in one ring)
                rowOf[channel] = r; rowChan[r] = channel; rowPed[r] = false; rowMoving[r] = true;
                rowTop = Mathf.Max(rowTop, r + 1);
                for (int k = 0; k < KindsN; k++) level[r * KindsN + k] = -1f;
            }
            if (ped && !rowPed[r]) { rowPed[r] = true; rowMoving[r] = true; }
            if (!t.rows.Contains(r)) { t.rows.Add(r); rowRef[r]++; }
            return r;
        }
        static void RowsBack(Tile t)
        {
            foreach (int r in t.rows) if (--rowRef[r] == 0) rowOf.Remove(rowChan[r]);
            t.rows.Clear();
        }

        static Material LampMat()
        {
            if (lampMat != null && lampTex != null) return lampMat;
            var src = CitySignals.LampMaterial();
            if (src == null) return null;
            lampTex = NextLampTex();
            px = new Color32[ColsN * RowsN];
            level = new float[RowsN * KindsN];
            for (int i = 0; i < level.Length; i++) level[i] = -1f;
            lampMat = new Material(src) { name = "SignalHeadLenses", hideFlags = HideFlags.HideAndDontSave, mainTexture = lampTex };
            PSXTexDecode.Stamp(lampMat);
            for (int r = 0; r < rowTop; r++) rowMoving[r] = true;
            return lampMat;
        }

        static float Want(int channel, int k, double now)
        {
            if (k < 3) return (int)CitySignals.AspectOf(channel, now) == k ? 1f : 0f;
            // the crossing of the lane this channel stops: WALK once its red has stood 1 s and has 11 s and more to go; its last
            // 11 s DONT WALK flashes once a second (about 40 ft at 4 ft a second); steady for the rest
            bool red = CitySignals.AspectOf(channel, now) == CitySignals.Aspect.Red;
            bool walk = red && CitySignals.AspectOf(channel, now - 1.0) == CitySignals.Aspect.Red
                            && CitySignals.AspectOf(channel, now + 11.0) == CitySignals.Aspect.Red && RedRuns(channel, now, 11.0);
            if (k == 4) return walk ? 1f : 0f;
            if (walk) return 0f;
            bool flash = red && CitySignals.AspectOf(channel, now + 3.0) == CitySignals.Aspect.Red && RedRuns(channel, now, 3.0);
            return flash && (now - System.Math.Floor(now)) > 0.5 ? 0f : 1f;
        }
        static bool RedRuns(int channel, double now, double s)
        {
            for (double t = 1.5; t < s; t += 1.5) if (CitySignals.AspectOf(channel, now + t) != CitySignals.Aspect.Red) return false;
            return true;
        }

        /// <summary>The lamps follow the clock: up in 0.12 s, out in 0.18 (a filament). A row is asked every sixth frame, one whose
        /// lamp is on the move every frame; the texture is sent only when one moved.</summary>
        static void TickLamps(float dt, int frame)
        {
            if (lampTex == null) return;
            double now = CitySignals.Now;
            float up = 1f - Mathf.Exp(-dt / 0.05f), down = 1f - Mathf.Exp(-dt / 0.07f);
            for (int r = 0; r < rowTop; r++)
            {
                if (rowRef[r] == 0 || (!rowMoving[r] && (r + frame) % 6 != 0)) continue;
                bool moving = false;
                for (int k = 0; k < (rowPed[r] ? KindsN : 3); k++)
                {
                    int i = r * KindsN + k;
                    float want = Want(rowChan[r], k, now), was = level[i];
                    if (Mathf.Abs(want - was) < 1e-4f) continue;
                    float v = was < 0f ? want : was + (want - was) * (want > was ? up : down);
                    if (Mathf.Abs(want - v) < 0.02f) v = want; else moving = true;
                    level[i] = v;
                    WriteLens(r, k, v);
                }
                rowMoving[r] = moving;
            }
            if (!wrote) return;
            wrote = false;
            lampTex = NextLampTex();
            lampTex.SetPixels32(px);
            lampTex.Apply(false, false);
            lampMat.mainTexture = lampTex;
        }
        static bool wrote;
        static void WriteLens(int row, int k, float v)
        {
            for (int s = 0; s < StepsN; s++)
            {
                float t = s / (StepsN - 1f);                     // 0 at the rim, 1 in the middle
                var lit = Color.Lerp(Rim[k], Core[k], t * t * (3f - 2f * t));
                // coming up and going out a filament is redder than it burns
                if (v < 0.999f) lit = new Color(lit.r, lit.g * Mathf.Lerp(0.55f, 1f, v), lit.b * Mathf.Lerp(0.35f, 1f, v));
                var dark = Dark[k] * Mathf.Lerp(0.75f, 1.25f, t);
                var c = Color.Lerp(dark, lit, v); c.a = 1f;
                px[row * ColsN + k * StepsN + s] = c;
            }
            wrote = true;
        }
        static Vector2 LensUv(int row, int k, float t) => new Vector2((k * StepsN + 0.5f + Mathf.Clamp01(t) * (StepsN - 1)) / ColsN, (row + 0.5f) / RowsN);

        // ==================================================================
        //  A TILE
        // ==================================================================
        /// <summary>Everything that changes a mesh or the lamps' texture, before the frame's first picture.</summary>
        void Update()
        {
            var sw = System.Diagnostics.Stopwatch.StartNew();
            if (dirty) { dirty = false; Scan(); }
            TickLamps(Mathf.Min(PictureClock.Stopped ? (PictureClock.Standing ? 0f : Time.unscaledDeltaTime) : Time.deltaTime, 0.1f), Time.frameCount);   // (a seek in a paused replay: the lamps arrive)
            updateMs = (float)sw.Elapsed.TotalMilliseconds;
        }
        float updateMs;

        void LateUpdate()
        {
            var sw = System.Diagnostics.Stopwatch.StartNew();
            Draw(Camera.main, null);
            LastMs = updateMs + (float)sw.Elapsed.TotalMilliseconds;
        }

        static readonly List<GameObject> gone = new List<GameObject>();
        void Scan()
        {
            gone.Clear();
            foreach (var kv in tiles) if (kv.Key == null) gone.Add(kv.Key);
            foreach (var g in gone) { Free(tiles[g], false); tiles.Remove(g); }
            var w = CityWorld.Active;
            if (w == null) return;
            var tr = w.transform;
            for (int i = 0; i < tr.childCount; i++)
            {
                var c = tr.GetChild(i).gameObject;
                if (tiles.ContainsKey(c) || !c.name.StartsWith("Tile_")) continue;
                var lens = c.transform.Find("SignalLenses");
                if (lens == null) continue;            // (its tree frame has not stood up yet, or no signal on it)
                try { var t = Build(c, lens.gameObject); if (t != null) tiles[c] = t; }
                catch (System.Exception e) { Debug.LogWarning("[SignalHeads] " + c.name + ": the old heads stay (" + e.GetType().Name + ": " + e.Message + ")"); tiles[c] = new Tile { root = c }; }
            }
        }

        static readonly List<Vector3> lv = new List<Vector3>(), ln = new List<Vector3>(), fv = new List<Vector3>();
        static readonly List<Vector2> luv = new List<Vector2>();
        static readonly List<Vector3> ov = new List<Vector3>(), on = new List<Vector3>();
        static readonly List<Vector2> ouv = new List<Vector2>();
        static readonly List<int> oi = new List<int>(), keep = new List<int>();

        static Tile Build(GameObject root, GameObject lens)
        {
            var mat = LampMat();
            var lmf = lens.GetComponent<MeshFilter>(); var lmr = lens.GetComponent<MeshRenderer>();
            var lm = lmf != null ? lmf.sharedMesh : null;
            var furn = root.transform.Find("JunctionFurniture");
            var fm = furn != null ? furn.GetComponent<MeshFilter>().sharedMesh : null;
            if (mat == null || lm == null || !lm.isReadable || fm == null || !fm.isReadable || lmr == null || lmr.sharedMaterial == null) return new Tile { root = root };
            int chanRows = lmr.sharedMaterial.mainTexture != null ? lmr.sharedMaterial.mainTexture.height : 2;
            lm.GetVertices(lv); lm.GetNormals(ln); lm.GetUVs(0, luv);
            int heads = lv.Count / 12;                  // three squares of four
            if (heads == 0) return new Tile { root = root };
            var t = new Tile { root = root, furnitureAt = furn.GetComponent<MeshFilter>(), furniture = fm, oldLenses = lmr };
            var origin = root.transform.position;
            ov.Clear(); on.Clear(); ouv.Clear(); oi.Clear();
            fm.GetVertices(fv);
            var oldIdx = fm.GetIndices(0);
            var drop = new bool[oldIdx.Length / 3];
            for (int h = 0; h < heads; h++)
            {
                int i0 = h * 12;
                Vector3 Mid(int q) => (lv[i0 + q * 4] + lv[i0 + q * 4 + 2]) * 0.5f;
                Vector3 red = Mid(0), mid = Mid(1), green = Mid(2), face = ln[i0];
                // a head as EmitHead lays one: red over yellow over green, one step apart
                if (Mathf.Abs(red.y - mid.y - LensStep) > 0.02f || Mathf.Abs(mid.y - green.y - LensStep) > 0.02f) continue;
                int channel = Mathf.Clamp(Mathf.FloorToInt(luv[i0].y * chanRows), 0, chanRows - 1);
                var c = mid - face * LensZ;             // the housing's middle (tile-local)
                var rot = Quaternion.LookRotation(face, Vector3.up);
                var foot = c - Vector3.up * (ModelH * 0.5f);
                t.heads.Add(Matrix4x4.TRS(origin + foot, rot, Vector3.one));
                t.at.Add(origin + c);
                DropOld(c, face, fv, oldIdx, drop);
                int row = RowOf(channel, t, false);
                for (int k = 0; k < 3; k++)
                    Dome(foot + Vector3.up * ModelLensY[k] + face * ModelLensRim, face, rot * Vector3.right, row, k);
            }
            if (t.heads.Count == 0) return new Tile { root = root };
            keep.Clear();
            for (int f = 0; f < drop.Length; f++) if (!drop[f]) { keep.Add(oldIdx[f * 3]); keep.Add(oldIdx[f * 3 + 1]); keep.Add(oldIdx[f * 3 + 2]); }
            t.ours = Instantiate(fm);
            t.ours.name = fm.name; t.ours.hideFlags = HideFlags.DontSave;
            t.ours.SetIndices(keep, MeshTopology.Triangles, 0, false, 0);
            t.furnitureAt.sharedMesh = t.ours;

            t.made = new GameObject("SignalHeadLenses");
            t.made.transform.SetParent(root.transform, false);
            t.lensMesh = Stand(t.made, "SignalHeadLenses", mat, lmr);
            lmr.enabled = false;
            if (Pedestrian && pedMat != null) BuildPeds(root, t, origin, chanRows, mat, lmr);
            return t;
        }

        /// <summary>The lists laid so far as a mesh on its own object under <paramref name="g"/>.</summary>
        static Mesh Stand(GameObject g, string name, Material mat, Renderer like)
        {
            var m = new Mesh { name = name, hideFlags = HideFlags.DontSave };
            m.SetVertices(ov); m.SetNormals(on); m.SetUVs(0, ouv);
            var white = new Color32[ov.Count];
            for (int i = 0; i < white.Length; i++) white[i] = new Color32(255, 255, 255, 255);
            m.colors32 = white;
            m.SetTriangles(oi, 0, true);
            g.AddComponent<MeshFilter>().sharedMesh = m;
            var mr = g.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = ShadowCastingMode.Off; mr.receiveShadows = false;
            mr.lightProbeUsage = LightProbeUsage.Off; mr.reflectionProbeUsage = ReflectionProbeUsage.Off;
            if (like != null && like.HasPropertyBlock()) { var b = new MaterialPropertyBlock(); like.GetPropertyBlock(b); mr.SetPropertyBlock(b); }   // (the tile's fade)
            if (like != null) RendererBits.Copy(like, mr);   // (the same with the SRP batcher on: the tile's number)
            SunShadows.Exclude(g);
            return m;
        }

        /// <summary>A lens: a shallow dome, its texture coordinate the distance from its rim (0) to its middle (1).</summary>
        static void Dome(Vector3 at, Vector3 face, Vector3 right, int row, int k)
        {
            const int Seg = 14;
            int start = ov.Count;
            ov.Add(at + face * ModelLensDome); on.Add(face); ouv.Add(LensUv(row, k, 1f));
            for (int ring = 0; ring < 2; ring++)
            {
                float r = ring == 0 ? 0.55f : 1f;
                float z = ModelLensDome * (1f - r * r);
                for (int s = 0; s < Seg; s++)
                {
                    float a = s / (float)Seg * Mathf.PI * 2f;
                    var d = right * Mathf.Cos(a) + Vector3.up * Mathf.Sin(a);
                    ov.Add(at + d * (ModelLensR * r) + face * z);
                    on.Add((face + d * (r * 0.5f)).normalized);
                    ouv.Add(LensUv(row, k, 1f - r));
                }
            }
            for (int s = 0; s < Seg; s++)
            {
                int n = (s + 1) % Seg;
                Tri(start, start + 1 + s, start + 1 + n, face);
                Tri(start + 1 + s, start + 1 + Seg + s, start + 1 + Seg + n, face);
                Tri(start + 1 + s, start + 1 + Seg + n, start + 1 + n, face);
            }
        }
        static void Tri(int a, int b, int c, Vector3 n)
        {
            oi.Add(a);
            if (Vector3.Dot(Vector3.Cross(ov[b] - ov[a], ov[c] - ov[a]), n) > 0f) { oi.Add(b); oi.Add(c); } else { oi.Add(c); oi.Add(b); }
        }

        /// <summary>Mark the triangles of an old head (CitySignals.EmitHead's boxes: the housing, the plate behind it, the three
        /// visors): every corner inside the space they fill. The hanger over it (5 cm wide, above the housing) stays.</summary>
        static void DropOld(Vector3 c, Vector3 face, List<Vector3> v, int[] idx, bool[] drop)
        {
            var across = new Vector3(-face.z, 0f, face.x);
            bool In(int i, out bool hanger)
            {
                var d = v[i] - c;
                float x = Mathf.Abs(d.x * across.x + d.z * across.z), z = d.x * face.x + d.z * face.z;
                hanger = x < 0.06f && d.y > HeadH * 0.5f - 0.02f;
                return x < 0.325f && Mathf.Abs(d.y) < 0.665f && z > -0.175f && z < 0.33f;
            }
            for (int f = 0; f < drop.Length; f++)
            {
                if (drop[f]) continue;
                int a = idx[f * 3];
                if ((v[a] - c).sqrMagnitude > 0.75f) continue;
                if (!In(a, out bool h0) || !In(idx[f * 3 + 1], out bool h1) || !In(idx[f * 3 + 2], out bool h2)) continue;
                if (h0 && h1 && h2) continue;
                drop[f] = true;
            }
        }

        // ---- the pedestrian heads ----
        /// <summary>On the tile's own signal poles (CityWorld.LiveSignals): one head for each of the two crosswalk ends within
        /// 5 m of a pole, facing along the crosswalk, its bottom 2.45 m up (MUTCD 7 ft and more).</summary>
        static void BuildPeds(GameObject root, Tile t, Vector3 origin, int chanRows, Material mat, Renderer like)
        {
            var w = CityWorld.Active;
            if (w == null || w.Map == null) return;
            var ends = PedEnds(w.Map);
            if (ends == null || ends.Count == 0) return;
            ov.Clear(); on.Clear(); ouv.Clear(); oi.Clear();
            foreach (var st in w.LiveSignals)
            {
                if (st == null || root.name != "Tile_" + st.tx + "_" + st.tz) continue;
                for (int pi = 0; pi < st.poles.Count; pi++)
                {
                    if (st.postPoles.Contains(pi)) continue;     // (a pedestal carries its own head)
                    var (pf, top) = st.poles[pi];
                    if (top - pf.y < 5f) continue;
                    var pole = new Vector2(pf.x, pf.z);
                    // the two crosswalk ends nearest this pole, of two different arms
                    PedEnd a = null, b = null; float da = 5f * 5f, db = 5f * 5f;
                    foreach (var e in Near(ends, pole))
                    {
                        float d = (e.at - pole).sqrMagnitude;
                        if (d < da) { if (a != null && a.edge != e.edge) { b = a; db = da; } a = e; da = d; }
                        else if (d < db && (a == null || a.edge != e.edge)) { b = e; db = d; }
                    }
                    float bottom = pf.y + CitySignals.FootSinkM + PedBottomM;
                    foreach (var e in new[] { a, b })
                    {
                        if (e == null) continue;
                        var f3 = new Vector3(e.face.x, 0f, e.face.y);
                        var foot = new Vector3(pole.x, bottom, pole.y) + f3 * (0.16f + 0.15f);
                        // two heads on one pole stand a little apart, round its corner
                        var other = e == a ? b : a;
                        if (other != null) foot -= new Vector3(other.face.x, 0f, other.face.y) * 0.07f;
                        var rot = Quaternion.LookRotation(f3, Vector3.up);
                        t.peds.Add(Matrix4x4.TRS(foot, rot, Vector3.one));
                        t.pedAt.Add(foot);
                        PedLens(foot - origin, f3, rot * Vector3.right, RowOf(e.channel, t, true));
                    }
                }
            }
            if (t.peds.Count == 0) return;
            var g2 = new GameObject("PedHeadLenses");
            g2.transform.SetParent(t.made.transform, false);
            t.pedMesh = Stand(g2, "PedHeadLenses", mat, like);
        }

        sealed class PedEnd { public Vector2 at, face; public int edge, channel; }
        static Dictionary<long, List<PedEnd>> pedGrid; static CityMap pedMap;
        const float PedCell = 24f;
        static long CellOf(Vector2 p) => ((long)Mathf.FloorToInt(p.x / PedCell) << 32) ^ (uint)Mathf.FloorToInt(p.y / PedCell);
        static readonly List<PedEnd> nearBuf = new List<PedEnd>();
        static List<PedEnd> Near(Dictionary<long, List<PedEnd>> g, Vector2 p)
        {
            nearBuf.Clear();
            for (int x = -1; x <= 1; x++) for (int y = -1; y <= 1; y++)
                if (g.TryGetValue(CellOf(p + new Vector2(x, y) * PedCell), out var l)) nearBuf.AddRange(l);
            return nearBuf;
        }

        /// <summary>Every crosswalk's two ends (once a map): where a walker stands, the way he looks, and the channel of the
        /// lanes he crosses.</summary>
        static Dictionary<long, List<PedEnd>> PedEnds(CityMap map)
        {
            if (pedMap == map && pedGrid != null) return pedGrid;
            pedMap = map; pedGrid = new Dictionary<long, List<PedEnd>>();
            var w = CityWorld.Active;
            var trims = w != null ? w.NodeTrims : null;
            if (trims == null) { pedMap = null; return pedGrid; }
            // the channel of every signalised approach, by its edge and node
            var chanOf = new Dictionary<long, int>();
            foreach (var j in CitySignals.All(map, trims))
                if (j.signal) foreach (var ap in j.approaches) chanOf[((long)ap.edge << 32) | (uint)ap.node] = ap.channel;
            foreach (var cw in CitySignals.Crosswalks(map, trims))
            {
                if (cw.edge < 0 || cw.edge >= map.edges.Length) continue;
                if (!chanOf.TryGetValue(((long)cw.edge << 32) | (uint)cw.node, out int ch)) continue;   // (a one-way leaving the junction: no head of its own to follow)
                var e = map.edges[cw.edge];
                float s = 0.5f * (cw.sNear + cw.sFar);
                var q = e.PointAt(s); var tan = e.TangentAt(s).normalized;
                var side = new Vector2(tan.y, -tan.x);
                float half = e.width * 0.5f + 1.2f;
                foreach (float k in new[] { -1f, 1f })
                {
                    // the head by this end faces the walker coming from the other end
                    var pe = new PedEnd { at = q + side * (half * k), face = -side * k, edge = cw.edge, channel = ch };
                    long key = CellOf(pe.at);
                    if (!pedGrid.TryGetValue(key, out var l)) pedGrid[key] = l = new List<PedEnd>();
                    l.Add(pe);
                }
            }
            return pedGrid;
        }

        // DONT WALK over WALK (the MUTCD's own words, no apostrophe), a 1999 face: neither can be read while it is out. The
        // letters are strokes on the lens material's texels, laid on the model's square lens; upper case, 5 x 7 dots
        static readonly string[] Font =
        {
            "D:11110 10001 10001 10001 10001 10001 11110", "O:01110 10001 10001 10001 10001 10001 01110",
            "N:10001 11001 11001 10101 10011 10011 10001", "T:11111 00100 00100 00100 00100 00100 00100",
            "W:10001 10001 10001 10101 10101 11011 10001", "A:01110 10001 10001 11111 10001 10001 10001",
            "L:10000 10000 10000 10000 10000 10000 11111", "K:10001 10010 10100 11000 10100 10010 10001",
        };
        static Dictionary<char, string[]> glyphs;
        static void PedLens(Vector3 foot, Vector3 face, Vector3 right, int row)
        {
            if (glyphs == null) { glyphs = new Dictionary<char, string[]>(); foreach (var f in Font) glyphs[f[0]] = f.Substring(2).Split(' '); }
            var mid = foot + Vector3.up * (PedH * 0.5f) + face * PedLensZ;
            // seen from the front, a reader's right is the model's left
            Word("DONT", mid, face, -right, 0.105f, 0.090f, row, 3);
            Word("WALK", mid, face, -right, 0.000f, 0.090f, row, 3);
            Word("WALK", mid, face, -right, -0.115f, 0.090f, row, 4);
        }
        static void Word(string s, Vector3 mid, Vector3 face, Vector3 reader, float y, float h, int row, int k)
        {
            float dot = h / 7f, adv = dot * 6f, x0 = -0.5f * (s.Length * adv - dot);
            for (int c = 0; c < s.Length; c++)
            {
                if (!glyphs.TryGetValue(s[c], out var g)) continue;
                for (int r = 0; r < 7; r++)
                    for (int q = 0; q < 5;)
                    {
                        if (g[r][q] != '1') { q++; continue; }
                        int q1 = q; while (q1 + 1 < 5 && g[r][q1 + 1] == '1') q1++;
                        float xa = x0 + c * adv + q * dot, xb = x0 + c * adv + (q1 + 1) * dot, ya = y + h * 0.5f - (r + 1) * dot, yb = ya + dot;
                        int i = ov.Count;
                        var p = mid;
                        ov.Add(p + reader * xa + Vector3.up * ya); ov.Add(p + reader * xa + Vector3.up * yb); ov.Add(p + reader * xb + Vector3.up * yb); ov.Add(p + reader * xb + Vector3.up * ya);
                        for (int u = 0; u < 4; u++) { on.Add(face); ouv.Add(LensUv(row, k, 0.75f)); }
                        Tri(i, i + 1, i + 2, face); Tri(i, i + 2, i + 3, face);
                        q = q1 + 1;
                    }
            }
        }

        // ==================================================================
        //  THE HOUSINGS
        // ==================================================================
        static readonly List<Matrix4x4>[] batch = { new List<Matrix4x4>(256), new List<Matrix4x4>(256), new List<Matrix4x4>(1024) };
        static readonly List<Matrix4x4>[] pedBatch = { new List<Matrix4x4>(64), new List<Matrix4x4>(64), new List<Matrix4x4>(256) };

        void Draw(Camera cam, Camera only)
        {
            Heads = 0; Peds = 0;
            if (cam == null || headMat == null) return;
            var eye = cam.transform.position;
            for (int l = 0; l < 3; l++) { batch[l].Clear(); pedBatch[l].Clear(); }
            foreach (var kv in tiles)
            {
                var t = kv.Value;
                if (kv.Key == null) { dirty = true; continue; }
                for (int i = 0; i < t.heads.Count; i++)
                {
                    float d2 = (t.at[i] - eye).sqrMagnitude;
                    batch[d2 < Lod1M * Lod1M ? 0 : d2 < Lod2M * Lod2M ? 1 : 2].Add(t.heads[i]);
                }
                for (int i = 0; i < t.peds.Count; i++)
                {
                    float d2 = (t.pedAt[i] - eye).sqrMagnitude;
                    if (d2 < PedCullM * PedCullM) pedBatch[d2 < Lod1M * Lod1M ? 0 : d2 < Lod2M * Lod2M ? 1 : 2].Add(t.peds[i]);
                }
            }
            for (int l = 0; l < 3; l++)
            {
                Heads += batch[l].Count; Peds += pedBatch[l].Count;
                Submit(headMat, headLod[l], batch[l], only);
                if (pedMat != null) Submit(pedMat, pedLod[l], pedBatch[l], only);
            }
        }

        static void Submit(Material mat, Mesh mesh, List<Matrix4x4> list, Camera only)
        {
            if (mesh == null || list.Count == 0) return;
            var rp = new RenderParams(mat) { shadowCastingMode = ShadowCastingMode.Off, receiveShadows = true, layer = 0, camera = only, worldBounds = new Bounds(list[0].GetColumn(3), Vector3.one * 8000f) };
            for (int i = 0; i < list.Count; i += 500)
                Graphics.RenderMeshInstanced(rp, mesh, 0, list, Mathf.Min(500, list.Count - i), i);
        }

        void DropAll()
        {
            foreach (var kv in tiles) Free(kv.Value, kv.Key != null);
            tiles.Clear();
        }

        /// <summary>Back to the old heads (the tile stands), or only what this made (the tile is gone).</summary>
        static void Free(Tile t, bool stands)
        {
            if (stands)
            {
                if (t.furnitureAt != null && t.ours != null && t.furnitureAt.sharedMesh == t.ours) t.furnitureAt.sharedMesh = t.furniture;
                if (t.oldLenses != null) t.oldLenses.enabled = true;
                if (t.made != null) Destroy(t.made);
            }
            // (a moment later: no picture still on its way to the card reads them)
            void Later(Mesh m) { if (m != null) Destroy(m, 0.5f); }
            Later(t.ours); Later(t.lensMesh); Later(t.pedMesh);
            RowsBack(t);
        }

        void OnDestroy() { if (inst == this) inst = null; }
    }
}
