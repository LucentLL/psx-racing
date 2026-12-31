using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace PSXRacing
{
    /// <summary>
    /// A MOUNTAIN ROAD'S SHOULDER AS IT IS (owner 12-30, Little Switzerland: "The sides of the road feel strange to me. They're very
    /// consistent width, don't add a drop off feel from the asphalt, are very consistent height"). The gravel beside the asphalt was one
    /// band 0.9 m wide, level with the road from the first metre to the last. Here, as in the photographs of these roads (Little Switzerland's
    /// tunnel, US 64 at Lake Lure): the asphalt breaks off 4 to 18 inches past the painted line, the ground behind it lies 2 to 5 inches
    /// lower, grass and leaves come up to it, and gravel lies in stretches and outside of bends. The wheels feel it, over a foot's slope.
    ///
    /// One Resources asset a stage (Editor/StageShoulderBaker), swapped in when the stage loads: no stage is built again. LAB row
    /// "shoulders", OFF until the owner has seen it; off = nothing is loaded, the scene as it was built.
    /// </summary>
    [PreferBinarySerialization]
    public class StageShoulders : ScriptableObject
    {
        public const string Folder = "StageShoulders/";
        /// <summary>The scene's mesh by name, and a piece of what stands in for it (128 m each, the name repeated). SK_ the strip: gravel, asphalt; SG_ the
        /// ground on the strip; SC_ the strip's solid, not drawn; SH_ the verge: gravel, ground, solid as drawn.</summary>
        public string[] from = new string[0];
        public Mesh[] to = new Mesh[0];
        /// <summary>How far the ground went down, by half metre: the place's key and the millimetres. Plants go down with it.</summary>
        public int[] dipAt = new int[0]; public byte[] dip = new byte[0];
        public static int Cell(float x, float z) => (Mathf.FloorToInt(x * 2f) << 16) ^ (Mathf.FloorToInt(z * 2f) & 0xffff);

        /// <summary>Before a stage's forest makes its tables: what grows beside the road stands on the lowered ground.</summary>
        public static int Lower(MeshForest f)
        {
            if (!on || f == null || f.pooled || f.inst == null) return 0; var all = Resources.Load<StageShoulders>(Folder + f.gameObject.scene.name); if (all == null || all.dipAt.Length == 0) return 0;
            var by = new Dictionary<int, byte>(all.dipAt.Length); for (int i = 0; i < all.dipAt.Length; i++) by[all.dipAt[i]] = all.dip[i];
            // (the builder's grass stood in one straight row, 0.9 m off the asphalt all along: now up to 0.45 m to any side of it, and of any height)
            var tuft = new bool[f.variants.Length]; for (int v = 0; v < tuft.Length; v++) { var l = f.variants[v] != null ? f.variants[v].lods : null; tuft[v] = l != null && l.Length > 0 && l[0] != null && l[0].name.IndexOf("grass", System.StringComparison.OrdinalIgnoreCase) >= 0; }
            Vector4[] inst = null; Vector2[] size = null; int n = 0, moved = 0; for (int i = 0; i < f.inst.Length; i++)
            {
                var p = f.inst[i]; if (!by.TryGetValue(Cell(p.x, p.z), out byte d)) continue; if (inst == null) { inst = (Vector4[])f.inst.Clone(); size = (Vector2[])f.instScaleVar.Clone(); } n++;
                int k = (int)size[i].y; if (k >= 0 && k < tuft.Length && tuft[k])
                {
                    float a = Mathf.Repeat(Mathf.Sin(p.x * 12.9898f + p.z * 78.233f) * 43758.547f, 1f), b = Mathf.Repeat(Mathf.Sin(p.x * 39.346f + p.z * 11.135f) * 24634.635f, 1f), r = 0.45f * Mathf.Sqrt(b);
                    float x = p.x + r * Mathf.Cos(a * 6.2832f), z = p.z + r * Mathf.Sin(a * 6.2832f); if (by.TryGetValue(Cell(x, z), out byte d2)) { d = d2; inst[i].x = x; inst[i].z = z; inst[i].y -= 0.02f; }
                    size[i].x *= 0.45f + 0.65f * Mathf.PerlinNoise(p.x * 0.35f + 91f, p.z * 0.35f + 17f) + 0.25f * b; moved++;
                }
                inst[i].y -= d * 0.001f;
            }
            if (n > 0) { f.inst = inst; f.instScaleVar = size; Debug.Log($"[MeshForest] {n} plants let down with the shoulder, {moved} of them grass out of its row (StageShoulders)"); }
            return n;
        }

        static bool on = Read();
        static bool Read() { var v = System.Environment.GetEnvironmentVariable("PSX_SHOULDERS"); return !string.IsNullOrEmpty(v) && v != "0"; }
        public static bool On { get => on; [UnityEngine.Scripting.Preserve] set => on = value; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Hook() { SceneManager.sceneLoaded -= Loaded; SceneManager.sceneLoaded += Loaded; }
        static void Loaded(Scene s, LoadSceneMode mode) { if (on) Swap(s); }

        /// <summary>The scene's strips and verges replaced; how many.</summary>
        public static int Swap(Scene s)
        {
            float t0 = Time.realtimeSinceStartup; var all = Resources.Load<StageShoulders>(Folder + s.name); if (all == null) return 0;
            var by = new Dictionary<string, List<Mesh>>(); for (int i = 0; i < all.from.Length && i < all.to.Length; i++) if (all.to[i] != null) { if (!by.TryGetValue(all.from[i], out var l)) by[all.from[i]] = l = new List<Mesh>(); l.Add(all.to[i]); }
            var old = new List<(MeshRenderer r, MeshCollider c, List<Mesh> m)>(); Material gravel = null, ground = null, road = null;
            foreach (var root in s.GetRootGameObjects())
                foreach (var r in root.GetComponentsInChildren<MeshRenderer>(true))
                {
                    if (r.name == "Road" && road == null && r.sharedMaterial != null) road = r.sharedMaterial;
                    bool strip = r.name == "KerbL" || r.name == "KerbR"; if (!strip && r.name != "RoadEdge") continue;
                    if (strip && gravel == null) gravel = r.sharedMaterial; if (!strip && ground == null) ground = r.sharedMaterial;
                    var c = r.GetComponent<MeshCollider>();      // (the collider's mesh keeps its name; the filter holds the player's combined batch)
                    if (c != null && c.sharedMesh != null && by.TryGetValue(c.sharedMesh.name, out var m)) old.Add((r, c, m));
                }
            if (gravel == null || ground == null || road == null) return 0;
            // (12-31, seen in play only: StageCulling draws a stage-long strip from a child of its own, "_Drawn" on the road's layer - it lay over the new ground)
            MeshRenderer Shown(MeshRenderer r) { var t = r.transform.Find(r.name + "_Drawn"); var c = t != null ? t.GetComponent<MeshRenderer>() : null; return c != null ? c : r; }
            MeshRenderer g0 = null, e0 = null; foreach (var o in old) if (o.r.name == "RoadEdge") e0 = e0 ?? Shown(o.r); else g0 = g0 ?? Shown(o.r); int roads = LayerMask.NameToLayer("Road");
            int pieces = 0; var near = new List<MeshRenderer>(); var banks = new List<(MeshRenderer was, MeshRenderer[] now)>(); foreach (var (r, c, ms) in old)
            {
                var mine = new List<MeshRenderer>(); foreach (var m in ms)
                {   // (the same name: the live grass, the snow and the shadows find it as they found the old one; the strip's ground is called as the verge is)
                    bool bare = m.name.StartsWith("SC_", System.StringComparison.Ordinal), floor = m.name.StartsWith("SG_", System.StringComparison.Ordinal), skin = m.name.StartsWith("SK_", System.StringComparison.Ordinal);
                    var go = new GameObject(floor ? "RoadEdge" : r.name) { layer = r.gameObject.layer }; go.transform.SetParent(r.transform, false); if (!bare) pieces++; var face = Shown(r); var eye = go; if (!bare && !floor && !skin) { eye = new GameObject(r.name) { layer = go.layer }; eye.transform.SetParent(go.transform, false); }      // (the picture apart from the solid: the wheels read a solid's layer for the grip)
                    if (!bare && roads >= 0) eye.layer = roads;      // (never culled by distance, as the old strip was not)
                    if (!bare)
                    {
                        eye.AddComponent<MeshFilter>().sharedMesh = m; var n = eye.AddComponent<MeshRenderer>(); mine.Add(n);
                        n.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;      // (flat ground: nothing under it to shade; the bank behind it has its own)
                        if (floor || skin) near.Add(n); n.receiveShadows = r.receiveShadows; n.lightProbeUsage = r.lightProbeUsage; n.reflectionProbeUsage = r.reflectionProbeUsage;
                    }
                    if (!floor && !skin) { var k = go.AddComponent<MeshCollider>(); k.sharedMaterial = c.sharedMaterial; k.sharedMesh = m; }
                }
                r.gameObject.AddComponent<Dress>().Of(mine, g0 != null ? g0 : r, e0 != null ? e0 : r, road); var was = Shown(r); r.enabled = false; c.enabled = false;
                if (r.name == "RoadEdge") { was.enabled = false; banks.Add((was, mine.FindAll(x => !near.Contains(x)).ToArray())); }      // (far off the old verge again: one material, the player's own batch)
                else
                {   // far off the old strip is drawn, one piece a side as ever, a hand lower: near the car it lies under the new ground
                    if (was == r) { var far = new GameObject(r.name + "_Drawn"); far.transform.SetParent(r.transform, false); if (roads >= 0) far.layer = roads; far.AddComponent<MeshFilter>().sharedMesh = c.sharedMesh; was = far.AddComponent<MeshRenderer>(); was.sharedMaterials = r.sharedMaterials; was.receiveShadows = r.receiveShadows; was.lightProbeUsage = r.lightProbeUsage; was.reflectionProbeUsage = r.reflectionProbeUsage; }
                    was.transform.position += Vector3.down * FarDown; was.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; was.enabled = true;
                }
            }
            if (near.Count > 0) { var n = new GameObject("StageShouldersNear").AddComponent<Near>(); n.all = near.ToArray(); n.banks = banks.ToArray(); }
            if (old.Count > 0) Debug.Log($"[StageShoulders] {s.name}: {old.Count} strips and verges with a drop at the asphalt, {pieces} pieces, {Time.realtimeSinceStartup - t0:0.0} s");
            return old.Count;
        }

        /// <summary>The far strip lies this much under the scene's (m): the new ground is 0.127 lower at the most (the baker's Low).</summary>
        const float FarDown = 0.16f;
        /// <summary>The broken edge and its ground are drawn to 180 m, where the change is a pixel or two; past that the old strip, a hand lower.
        /// (All of it to 1.1 km was up to 125 pieces and +0.5 to +0.9 ms, 500 m still 65 and +0.6 to +1.1, 260 m +0.44 to +0.53: measured in play 12-31.)</summary>
        class Near : MonoBehaviour
        {
            public MeshRenderer[] all; public (MeshRenderer was, MeshRenderer[] now)[] banks; const float M = 180f;
            void LateUpdate()
            {
                if (Time.frameCount % 12 != 0) return; var cam = Camera.main; if (cam == null) return; var p = cam.transform.position;
                foreach (var r in all) { if (r == null) continue; float d = r.bounds.SqrDistance(p); bool on = d < (r.enabled ? (M + 40f) * (M + 40f) : M * M); if (r.enabled != on) r.enabled = on; }
                foreach (var (was, now) in banks)
                {
                    if (was == null || now.Length == 0) continue; float d = was.bounds.SqrDistance(p); bool on = d < (was.enabled ? M * M : (M + 40f) * (M + 40f)); if (was.enabled != on) continue;
                    was.enabled = !on; foreach (var r in now) if (r != null) r.enabled = on;
                }
            }
        }

        /// <summary>After a change of season outside of play (the editor's picture box has no frames).</summary>
        public static void Refresh() => Dress.Again();

        /// <summary>The season's and the weather's materials go on the scene's own renderers (now not drawn): what they wear, these wear.</summary>
        class Dress : MonoBehaviour
        {
            List<MeshRenderer> me; MeshRenderer gravel, ground; Material road, g, e;
            /// <summary>The gravel with the road's dirt in it: the built one is the asphalt's own gray, and the two ran together into one band.</summary>
            static readonly Dictionary<Material, Material> stones = new Dictionary<Material, Material>();
            static readonly int ColorId = Shader.PropertyToID("_Color"), TintId = Shader.PropertyToID("_HouseTint");
            static Material Stone(Material m, bool dirt) { if (stones.TryGetValue(m, out var o) && o != null) return o; o = new Material(m) { name = m.name }; Tint(m, o, dirt); stones[m] = o; return o; }
            /// <summary>What the season, the weather and the LAB rows write into the scene's own materials goes over too; on top of it the dirt and the shade per corner (PSX/Lit _HouseTint 3).</summary>
            static void Tint(Material m, Material o, bool dirt) { o.CopyPropertiesFromMaterial(m); if (dirt) { var c = m.GetColor(ColorId); o.SetColor(ColorId, new Color(c.r * 1.12f, c.g * 1.02f, c.b * 0.90f, c.a)); } o.SetFloat(TintId, 3f); }
            static int nextTint;
            static readonly List<Dress> worn = new List<Dress>(); void OnDestroy() { worn.Remove(this); }
            public static void Again() { foreach (var d in worn) if (d != null) { d.LateUpdate(); if (d.g != null) Tint(d.g, Stone(d.g, true), true); if (d.e != null) Tint(d.e, Stone(d.e, false), false); } }
            public void Of(List<MeshRenderer> m, MeshRenderer gr, MeshRenderer ed, Material rd) { me = m; gravel = gr; ground = ed; road = rd; worn.Add(this); LateUpdate(); }
            void LateUpdate()
            {
                if (gravel == null || ground == null) return;
                if (gravel.sharedMaterial == g && ground.sharedMaterial == e) { if (Time.frameCount >= nextTint) { nextTint = Time.frameCount + 90; if (g != null) Tint(g, Stone(g, true), true); if (e != null) Tint(e, Stone(e, false), false); } return; }
                g = gravel.sharedMaterial; e = ground.sharedMaterial; if (g == null || e == null) return; Material stone = Stone(g, true), sod = Stone(e, false);
                foreach (var r in me) { string n = r.GetComponent<MeshFilter>().sharedMesh.name; r.sharedMaterials = n.StartsWith("SK_", System.StringComparison.Ordinal) ? new[] { stone, road } : n.StartsWith("SG_", System.StringComparison.Ordinal) ? new[] { sod } : new[] { stone, e }; }
            }
        }
    }
}
