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

        /// <summary>How far the ground went to the side there, a reading every metre: the race line's place and its right; the yellow line and both edge lines, metres
        /// right of it, and what each moved; which curve. The stored meshes are moved already; plants, rocks and their colliders lie in the scene and go with them here.</summary>
        public Vector3[] shiftAt = new Vector3[0]; public Vector3[] shiftRight = new Vector3[0], shiftLine = new Vector3[0], shiftBy = new Vector3[0]; public int[] shiftSpan = new int[0];
        /// <summary>Things with a collider of their own that stand there (rocks), by their place in the scene.</summary>
        public Vector3[] thingAt = new Vector3[0];
        public const float ShiftReach = 15f, ShiftWhole = 1.6f, ShiftOut = 7f;      // (m: past the edge line the ground moves whole for 1.6 and runs out over 7)

        /// <summary>What a place moves whose line is moved by dl (left edge), dy (yellow), dr (right edge).</summary>
        public static float Beside(float lat, float l, float y, float r, float dl, float dy, float dr)
        {
            if (lat <= l) return dl * (1f - Mathf.SmoothStep(0f, 1f, (l - lat - ShiftWhole) / ShiftOut)); if (lat >= r) return dr * (1f - Mathf.SmoothStep(0f, 1f, (lat - r - ShiftWhole) / ShiftOut));
            return lat < y ? Mathf.Lerp(dl, dy, Mathf.InverseLerp(l, y, lat)) : Mathf.Lerp(dy, dr, Mathf.InverseLerp(y, r, lat));
        }
        Bounds shiftBox; bool boxed;
        /// <summary>How a thing at p goes with its ground.</summary>
        public Vector3 By(Vector3 p)
        {
            if (shiftAt.Length < 2) return Vector3.zero; if (!boxed) { boxed = true; shiftBox = new Bounds(shiftAt[0], Vector3.zero); foreach (var q in shiftAt) shiftBox.Encapsulate(q); shiftBox.Expand(new Vector3(2f * ShiftReach, 60f, 2f * ShiftReach)); } if (!shiftBox.Contains(p)) return Vector3.zero;
            int i = -1; float best = ShiftReach * ShiftReach; for (int k = 0; k < shiftAt.Length; k++) { float dx = shiftAt[k].x - p.x, dz = shiftAt[k].z - p.z, d = dx * dx + dz * dz; if (d < best && Mathf.Abs(shiftAt[k].y - p.y) < 25f) { best = d; i = k; } } if (i < 0) return Vector3.zero;
            var rt = shiftRight[i]; float al = -(p.x - shiftAt[i].x) * rt.z + (p.z - shiftAt[i].z) * rt.x, lat = (p.x - shiftAt[i].x) * rt.x + (p.z - shiftAt[i].z) * rt.z; int j = i + (al < 0f ? -1 : 1); if (j < 0 || j >= shiftAt.Length || shiftSpan[j] != shiftSpan[i]) return Mathf.Abs(al) > 1f ? Vector3.zero : rt * Of(i, lat);
            float t = Mathf.Clamp01(Mathf.Abs(al) / Mathf.Max(0.1f, (shiftAt[j] - shiftAt[i]).magnitude)); return rt * Mathf.Lerp(Of(i, lat), Of(j, lat), t);
        }
        float Of(int i, float lat) => Beside(lat, shiftLine[i].x, shiftLine[i].y, shiftLine[i].z, shiftBy[i].x, shiftBy[i].y, shiftBy[i].z);

        /// <summary>Before a stage's forest reads its plants (after its rocks were laid into the face): what stands on moved ground goes with it.</summary>
        public static int Shift(MeshForest f)
        {
            if (f == null || f.pooled || f.inst == null || System.Environment.GetEnvironmentVariable("PSX_STAGEMENDS") == "0") return 0; var all = Resources.Load<StageMends>(Folder + f.gameObject.scene.name); if (all == null || all.shiftAt.Length < 2) return 0;
            int n = 0; Vector4[] inst = null; for (int i = 0; i < f.inst.Length; i++) { var p = f.inst[i]; var d = all.By(p); if (d.sqrMagnitude < 1e-4f) continue; if (inst == null) inst = (Vector4[])f.inst.Clone(); inst[i] = new Vector4(p.x + d.x, p.y, p.z + d.z, p.w); n++; }
            if (n > 0) { f.inst = inst; Debug.Log($"[MeshForest] {n} plants and rocks moved with their ground (StageMends)"); }
            return n;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Hook() { SceneManager.sceneLoaded -= Loaded; SceneManager.sceneLoaded += Loaded; }
        static void Loaded(Scene s, LoadSceneMode mode) { if (System.Environment.GetEnvironmentVariable("PSX_STAGEMENDS") != "0") Apply(s); }

        /// <summary>How many pieces went in.</summary>
        public static int Apply(Scene s)
        {
            var all = Resources.Load<StageMends>(Folder + s.name); if (all == null) return 0; int n = 0; var done = new bool[all.patch.Length];
            if (all.laneAt.Length > 0) foreach (var root in s.GetRootGameObjects()) foreach (var p in root.GetComponentsInChildren<TrackPath>(true)) p.SetLanes(all.laneAt, all.lanes, all.laneOwn);
            if (all.thingAt.Length > 0 && all.shiftAt.Length > 1)
            {
                var at = new System.Collections.Generic.HashSet<Vector3Int>(); foreach (var p in all.thingAt) at.Add(Vector3Int.RoundToInt(p * 20f)); var went = new System.Collections.Generic.HashSet<Transform>();
                foreach (var root in s.GetRootGameObjects()) foreach (var c in root.GetComponentsInChildren<Collider>(true)) if (at.Contains(Vector3Int.RoundToInt(c.transform.position * 20f)) && went.Add(c.transform)) { c.transform.position += all.By(c.transform.position); n++; }
            }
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
