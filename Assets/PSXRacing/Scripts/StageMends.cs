using UnityEngine;
using UnityEngine.SceneManagement;

namespace PSXRacing
{
    /// <summary>
    /// SMALL FAULTS OF THE MOUNTAIN ROADS CLOSED without building a stage again: a sliver of the race road's edge line and gravel left standing in
    /// the mouth of a side road is paved over (12-31, Little Switzerland's start), and a bridge's joint ends at the guardrail instead of running on
    /// over the deck's rim; a pit beside the edge where a wide road's bank meets the verge is filled. One Resources asset a stage (Editor/StageMendBaker). PSX_STAGEMENDS=0: as the scene has it.
    /// </summary>
    public class StageMends : ScriptableObject
    {
        public const string Folder = "StageMends/";
        /// <summary>The pieces of pavement, each in the material of the object it is named after; the bridges' joints, cut to the rail.</summary>
        public Mesh[] patch = new Mesh[0]; public string[] of = new string[0]; public Mesh joints;
        /// <summary>A pit beside the road filled: the wheels stand on it too.</summary>
        public bool[] solid = new bool[0];
        /// <summary>Where the lines of a laid stretch were led in one curve into the lap (Editor/StageLineEase): the race room left and right, the lanes of both directions
        /// and the middle of the race's own, by the waypoint's place (the list may be turned round or begin elsewhere when this comes).</summary>
        public Vector3[] laneAt = new Vector3[0]; public Vector4[] lanes = new Vector4[0]; public float[] laneOwn = new float[0]; public string laneOf = "";

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Hook() { SceneManager.sceneLoaded -= Loaded; SceneManager.sceneLoaded += Loaded; }
        static void Loaded(Scene s, LoadSceneMode mode) { if (System.Environment.GetEnvironmentVariable("PSX_STAGEMENDS") != "0") Apply(s); }

        /// <summary>How many pieces went in.</summary>
        public static int Apply(Scene s)
        {
            var all = Resources.Load<StageMends>(Folder + s.name); if (all == null) return 0; int n = 0; var done = new bool[all.patch.Length];
            if (all.laneAt.Length > 0) foreach (var root in s.GetRootGameObjects()) foreach (var p in root.GetComponentsInChildren<TrackPath>(true)) p.SetLanes(all.laneAt, all.lanes, all.laneOwn);
            foreach (var root in s.GetRootGameObjects())
                foreach (var r in root.GetComponentsInChildren<MeshRenderer>(true))
                {
                    if (all.joints != null && r.name == "BridgeJoints" && r.enabled) { Put(r, all.joints, false, true); r.enabled = false; n++; continue; }
                    if (r.name != "RoadEdge" && !r.name.StartsWith("SideRoad_", System.StringComparison.Ordinal)) continue;
                    for (int i = 0; i < all.patch.Length && i < all.of.Length; i++) if (!done[i] && all.patch[i] != null && all.of[i] == r.name) { done[i] = true; Put(r, all.patch[i], i < all.solid.Length && all.solid[i], false); n++; }
                }
            return n;
        }

        static void Put(MeshRenderer r, Mesh m, bool solid, bool local)
        {
            var g = new GameObject(r.name + "_Mend") { layer = r.gameObject.layer }; g.transform.SetParent(r.transform, !local); g.AddComponent<MeshFilter>().sharedMesh = m;
            var x = g.AddComponent<MeshRenderer>(); x.sharedMaterials = new[] { r.sharedMaterial }; x.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; x.receiveShadows = r.receiveShadows;
            if (solid) { var c = g.AddComponent<MeshCollider>(); var o = r.GetComponent<Collider>(); if (o != null) c.sharedMaterial = o.sharedMaterial; c.sharedMesh = m; }
            x.lightProbeUsage = r.lightProbeUsage; x.reflectionProbeUsage = r.reflectionProbeUsage;
        }
    }
}
