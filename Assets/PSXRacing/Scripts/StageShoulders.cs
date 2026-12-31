using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace PSXRacing
{
    /// <summary>
    /// A MOUNTAIN ROAD'S SHOULDER AS IT IS (owner 12-30, Little Switzerland: "The sides of the road feel strange to me. They're very
    /// consistent width, don't add a drop off feel from the asphalt, are very consistent height"). The gravel beside the asphalt was one
    /// band 0.9 m wide, level with the road from the first metre to the last. Here it is a hand to five feet wide with grass and leaves
    /// creeping in, wider outside a bend, and lies one to four inches under the asphalt's edge, whose side is seen; washed out in places.
    /// The wheels feel it: the solid is the drawn mesh.
    ///
    /// One Resources asset a stage (Editor/StageShoulderBaker), swapped in when the stage loads: no stage is built again. LAB row
    /// "shoulders", OFF until the owner has seen it; off = nothing is loaded, the scene as it was built.
    /// </summary>
    [PreferBinarySerialization]
    public class StageShoulders : ScriptableObject
    {
        public const string Folder = "StageShoulders/";
        /// <summary>The scene's mesh by name, and a piece of what stands in for it (128 m each, the name repeated): slot 0 the gravel, 1 the ground, 2 the asphalt's side.</summary>
        public string[] from = new string[0];
        public Mesh[] to = new Mesh[0];

        static bool on = Read();
        static bool Read() { var v = System.Environment.GetEnvironmentVariable("PSX_SHOULDERS"); return !string.IsNullOrEmpty(v) && v != "0"; }
        public static bool On { get => on; [UnityEngine.Scripting.Preserve] set => on = value; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Hook() { SceneManager.sceneLoaded -= Loaded; SceneManager.sceneLoaded += Loaded; }
        static void Loaded(Scene s, LoadSceneMode mode) { if (on) Swap(s); }

        /// <summary>The scene's strips and verges replaced; how many.</summary>
        public static int Swap(Scene s)
        {
            var all = Resources.Load<StageShoulders>(Folder + s.name); if (all == null) return 0;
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
            MeshRenderer g0 = null, e0 = null; foreach (var o in old) if (o.r.name == "RoadEdge") e0 = e0 ?? o.r; else g0 = g0 ?? o.r;
            int pieces = 0; foreach (var (r, c, ms) in old)
            {
                var mine = new List<MeshRenderer>(); foreach (var m in ms)
                {   // (the same name: the live grass, the snow and the shadows find it as they found the old one)
                    var go = new GameObject(r.name) { layer = r.gameObject.layer }; go.transform.SetParent(r.transform, false); pieces++;
                    go.AddComponent<MeshFilter>().sharedMesh = m; var n = go.AddComponent<MeshRenderer>(); mine.Add(n);
                    n.shadowCastingMode = r.shadowCastingMode; n.receiveShadows = r.receiveShadows; n.lightProbeUsage = r.lightProbeUsage; n.reflectionProbeUsage = r.reflectionProbeUsage;
                    var k = go.AddComponent<MeshCollider>(); k.sharedMaterial = c.sharedMaterial; k.sharedMesh = m;
                }
                r.gameObject.AddComponent<Dress>().Of(mine, g0 != null ? g0 : r, e0 != null ? e0 : r, road); r.enabled = false; c.enabled = false;
            }
            if (old.Count > 0) Debug.Log($"[StageShoulders] {s.name}: {old.Count} strips and verges with a drop at the asphalt, {pieces} pieces");
            return old.Count;
        }

        /// <summary>The season's and the weather's materials go on the scene's own renderers (now not drawn): what they wear, these wear.</summary>
        class Dress : MonoBehaviour
        {
            List<MeshRenderer> me; MeshRenderer gravel, ground; Material road, g, e;
            public void Of(List<MeshRenderer> m, MeshRenderer gr, MeshRenderer ed, Material rd) { me = m; gravel = gr; ground = ed; road = rd; LateUpdate(); }
            void LateUpdate()
            {
                if (gravel == null || ground == null || (gravel.sharedMaterial == g && ground.sharedMaterial == e)) return;
                g = gravel.sharedMaterial; e = ground.sharedMaterial; var three = new[] { g, e, road }; var two = new[] { g, e };
                foreach (var r in me) r.sharedMaterials = r.GetComponent<MeshFilter>().sharedMesh.subMeshCount == 3 ? three : two;
            }
        }
    }
}
