using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing
{
    /// <summary>
    /// (snow 12-21, round 3) THE PLOUGHED EDGE AS A SHAPE. The coordinator over the round-2 frames, from the owner's
    /// target (a clear wet road, snowy verges): a low windrow of ploughed snow along a stage road's edges - about 30 cm
    /// high and 0.9 m wide, its road side steeper, a little grey with grime, broken where a side road joins and where the
    /// ground falls away or rises steeply, never on the tarmac, NO collider (the car never touches it: it lies outside
    /// the edge, and a wheel over it drives the ground under it as before).
    ///
    /// Built at runtime from the stage's TrackPath when the snow dress goes on with the LAB row "snowhd"; dropped when
    /// it comes off. Stages only: the city's edges (kerbs, driveways, junctions) are not done here.
    /// One mesh per 400 m stretch (frustum-culled), two rings of 7 vertices a waypoint: about 60 k triangles on a 12 km stage.
    /// </summary>
    public static class SnowWindrow
    {
        public const float WidthM = 0.9f, HeightM = 0.24f, OffEdgeM = 0.10f;   // (round 5: 30 -> 24 cm; at the driver's side it read as a kerb)
        static GameObject root;

        public static void Sync(int dress, Material snow)
        {
            bool want = dress == Seasons.DressSnow && SnowHD.Live && snow != null;
            if (!want) { Drop(); return; }
            if (root != null) return;
            var path = Object.FindFirstObjectByType<TrackPath>();
            if (path == null || path.Count < 20 || Object.FindFirstObjectByType<City.CityWorld>() != null) return;
            Build(path, snow);
        }

        public static void Drop()
        {
            if (root == null) return;
            if (Application.isPlaying) Object.Destroy(root); else Object.DestroyImmediate(root);
            root = null;
        }

        // the cross-section, from the road side outward: (share of the width, share of the height)
        static readonly Vector2[] Profile =
        {
            // (cost, round 4: 7 -> 5 points) the road face (0-2) steep, the crest, the long back slope
            new Vector2(0.00f, -0.15f), new Vector2(0.12f, 0.70f), new Vector2(0.35f, 1.00f), new Vector2(0.70f, 0.55f), new Vector2(1.00f, -0.15f),
        };

        static void Build(TrackPath path, Material snow)
        {
            root = new GameObject("~SnowWindrow") { hideFlags = HideFlags.DontSave };
            if (!hooked) { UnityEngine.Rendering.RenderPipelineManager.beginCameraRendering += BeforeCamera; hooked = true; }
            chunks.Clear();
            var mat = new Material(snow) { name = "SnowWindrow", hideFlags = HideFlags.DontSave };
            mat.color = new Color(snow.color.r * 0.90f, snow.color.g * 0.89f, snow.color.b * 0.88f, 1f);   // plough grime
            if (mat.HasProperty("_GroundTri")) mat.SetFloat("_GroundTri", 0f);
            // (round 4) THE ROAD FACE: the plough throws grit and the traffic spray greys what faces the road - a second
            // material on the face (submesh 1), the crest and back slope clean
            var dirty = new Material(mat) { name = "SnowWindrowRoadFace", hideFlags = HideFlags.DontSave };
            dirty.color = new Color(snow.color.r * 0.86f, snow.color.g * 0.85f, snow.color.b * 0.83f, 1f);   // (round 5: 0.70 read as concrete)
            mats2 = new[] { mat, dirty };
            int n = path.Count, P = Profile.Length;
            float half = path.roadWidth * 0.5f;
            // side roads in plan: the windrow breaks within 9 m of one (driveways and junctions are open)
            var side = path.sideRoadPts;
            int made = 0, tris = 0;
            for (int s = 0; s < 2; s++)
            {
                float sign = s == 0 ? 1f : -1f;   // +1 right of travel, -1 left
                var verts = new List<Vector3>(); var cols = new List<Color>(); var uvs = new List<Vector2>(); var idx = new List<int>(); var idxR = new List<int>();
                int runStart = -1, prevOk = -1;
                for (int i = 0; i < n; i++)
                {
                    Vector3 p = path.GetPoint(i), q = path.GetPoint(Mathf.Min(i + 1, n - 1)), o = path.GetPoint(Mathf.Max(i - 1, 0));
                    Vector3 f = q - o; f.y = 0f; if (f.sqrMagnitude < 1e-4f) continue; f.Normalize();
                    Vector3 r = new Vector3(f.z, 0f, -f.x) * sign;
                    float bank = s == 0 ? (path.bankR != null && i < path.bankR.Length ? path.bankR[i] : -0.02f)
                                        : (path.bankL != null && i < path.bankL.Length ? path.bankL[i] : -0.02f);
                    Vector3 edge = p + r * half + Vector3.up * (bank * half);
                    bool ok = !NearSide(side, edge, 9f);
                    // the ground under it: no seat on a cliff or a cut wall (the windrow would hang or bury)
                    float gIn = Ground(edge + r * OffEdgeM, edge.y), gOut = Ground(edge + r * (OffEdgeM + WidthM), edge.y);
                    if (Mathf.Abs(gIn - edge.y) > 0.45f || Mathf.Abs(gOut - gIn) > 0.6f) ok = false;
                    // the plough's pile varies along: 70-120 % height, by a smooth noise
                    // (round 5) and more: 40-130 % in two octaves, and the pile wanders in and out by up to 25 cm, so it
                    // never reads as a cast kerb
                    float k = 0.4f + 0.6f * Mathf.PerlinNoise(i * 0.21f + s * 37f, 0.5f) + 0.3f * Mathf.PerlinNoise(i * 0.83f + s * 11f, 2.5f);
                    float wob = (Mathf.PerlinNoise(i * 0.13f + s * 5f, 7.7f) - 0.5f) * 0.5f;
                    edge += r * Mathf.Max(0f, wob);
                    if (!ok) { prevOk = -1; continue; }
                    int ring = verts.Count;
                    for (int j = 0; j < P; j++)
                    {
                        float a = Profile[j].x;
                        Vector3 at = edge + r * (OffEdgeM + a * WidthM);
                        float gy = Mathf.Lerp(gIn, gOut, a);
                        at.y = gy + Profile[j].y * HeightM * k;
                        verts.Add(at);
                        // white: PSX/Lit reads a vertex colour's red as the sun's share under its sun model, so no
                        // per-vertex grime (the whole pile wears a greyer tint instead, below)
                        cols.Add(Color.white);
                        uvs.Add(new Vector2(a, i * path.spacing));
                    }
                    if (prevOk >= 0)
                        for (int j = 0; j < P - 1; j++)
                        {
                            int a0 = prevOk + j, a1 = prevOk + j + 1, b0 = ring + j, b1 = ring + j + 1;
                            var L = j < 2 ? idxR : idx;   // the road face: the dirty material
                            if (sign > 0f) { L.Add(a0); L.Add(b0); L.Add(a1); L.Add(a1); L.Add(b0); L.Add(b1); }
                            else { L.Add(a0); L.Add(a1); L.Add(b0); L.Add(a1); L.Add(b1); L.Add(b0); }
                        }
                    prevOk = ring;
                    if (runStart < 0) runStart = i;
                    // (round 4) a mesh every 40 waypoints (160 m), drawn within DrawM of the eye (CullFor)
                    if (verts.Count >= P * 40 && idx.Count > 0) { tris += Emit(verts, cols, uvs, idx, idxR, ++made); prevOk = -1; i--; }
                }
                if (idx.Count > 0) tris += Emit(verts, cols, uvs, idx, idxR, ++made);
            }
            Debug.Log("[SnowHD] windrow: " + made + " stretches, " + tris + " triangles (no collider)");
        }

        static Material[] mats2;
        static readonly List<MeshRenderer> chunks = new List<MeshRenderer>();
        /// <summary>(cost, round 4) drawn no farther than this (m): a 30 cm bank is under three pixels past it.</summary>
        public static float DrawM = 160f;
        /// <summary>The cost bench's part switch: false hides the whole bank.</summary>
        public static bool Shown = true;
        /// <summary>Each stretch drawn only within DrawM of the eye (its bounds' nearest point). Called before each camera
        /// renders (URP beginCameraRendering, before that camera culls), so every view - the game's, a mirror's, a tool's - is right.</summary>
        public static void CullFor(Vector3 eye)
        {
            float d2 = DrawM * DrawM;
            foreach (var r in chunks) if (r != null) r.enabled = Shown && r.bounds.SqrDistance(eye) < d2;
        }
        static bool hooked;
        static void BeforeCamera(UnityEngine.Rendering.ScriptableRenderContext ctx, Camera cam)
        {
            if (root == null || cam == null || cam.cameraType == CameraType.Preview) return;
            CullFor(cam.transform.position);
        }

        static int Emit(List<Vector3> v, List<Color> c, List<Vector2> uv, List<int> idx, List<int> idxR, int k)
        {
            var go = new GameObject("windrow" + k) { hideFlags = HideFlags.DontSave };
            go.transform.SetParent(root.transform, false);
            var m = new Mesh { name = "windrow" + k, indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            m.SetVertices(v); m.SetColors(c); m.SetUVs(0, uv); m.subMeshCount = 2; m.SetTriangles(idx, 0); m.SetTriangles(idxR, 1);
            m.RecalculateNormals(); m.RecalculateBounds();
            go.AddComponent<MeshFilter>().sharedMesh = m;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterials = mats2;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;
            chunks.Add(mr);
            int t = (idx.Count + idxR.Count) / 3;
            v.Clear(); c.Clear(); uv.Clear(); idx.Clear(); idxR.Clear();
            return t;
        }

        static bool NearSide(Vector2[] side, Vector3 p, float r)
        {
            if (side == null) return false;
            float r2 = r * r;
            for (int i = 0; i < side.Length; i++)
            {
                float dx = side[i].x - p.x, dz = side[i].y - p.z;
                if (dx * dx + dz * dz < r2) return true;
            }
            return false;
        }

        /// <summary>The ground's height here (a ray down through what has a collider, cars and triggers ignored); the
        /// fallback when nothing answers.</summary>
        static float Ground(Vector3 at, float fallback)
        {
            var hits = Physics.RaycastAll(at + Vector3.up * 3f, Vector3.down, 7f, ~0, QueryTriggerInteraction.Ignore);
            float best = float.NegativeInfinity;
            foreach (var h in hits)
            {
                if (h.collider.attachedRigidbody != null) continue;   // a car, a prop that moves
                if (h.point.y > best) best = h.point.y;
            }
            return best > float.NegativeInfinity ? best : fallback;
        }
    }
}
