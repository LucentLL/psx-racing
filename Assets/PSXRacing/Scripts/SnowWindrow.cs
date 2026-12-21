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
        public const float WidthM = 0.9f, HeightM = 0.30f, OffEdgeM = 0.10f;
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
            new Vector2(0.00f, -0.15f), new Vector2(0.08f, 0.55f), new Vector2(0.22f, 0.95f), new Vector2(0.40f, 1.00f),
            new Vector2(0.62f, 0.70f), new Vector2(0.84f, 0.28f), new Vector2(1.00f, -0.15f),
        };

        static void Build(TrackPath path, Material snow)
        {
            root = new GameObject("~SnowWindrow") { hideFlags = HideFlags.DontSave };
            var mat = new Material(snow) { name = "SnowWindrow", hideFlags = HideFlags.DontSave };
            mat.color = new Color(snow.color.r * 0.90f, snow.color.g * 0.89f, snow.color.b * 0.88f, 1f);   // plough grime
            if (mat.HasProperty("_GroundTri")) mat.SetFloat("_GroundTri", 0f);
            int n = path.Count, P = Profile.Length;
            float half = path.roadWidth * 0.5f;
            // side roads in plan: the windrow breaks within 9 m of one (driveways and junctions are open)
            var side = path.sideRoadPts;
            int made = 0, tris = 0;
            for (int s = 0; s < 2; s++)
            {
                float sign = s == 0 ? 1f : -1f;   // +1 right of travel, -1 left
                var verts = new List<Vector3>(); var cols = new List<Color>(); var uvs = new List<Vector2>(); var idx = new List<int>();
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
                    float k = 0.7f + 0.5f * Mathf.PerlinNoise(i * 0.21f + s * 37f, 0.5f);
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
                            if (sign > 0f) { idx.Add(a0); idx.Add(b0); idx.Add(a1); idx.Add(a1); idx.Add(b0); idx.Add(b1); }
                            else { idx.Add(a0); idx.Add(a1); idx.Add(b0); idx.Add(a1); idx.Add(b1); idx.Add(b0); }
                        }
                    prevOk = ring;
                    if (runStart < 0) runStart = i;
                    // a mesh every ~100 waypoints (400 m): culled by stretch
                    if (verts.Count >= P * 100 && idx.Count > 0) { tris += Emit(verts, cols, uvs, idx, mat, ++made); prevOk = -1; i--; }
                }
                if (idx.Count > 0) tris += Emit(verts, cols, uvs, idx, mat, ++made);
            }
            Debug.Log("[SnowHD] windrow: " + made + " stretches, " + tris + " triangles (no collider)");
        }

        static int Emit(List<Vector3> v, List<Color> c, List<Vector2> uv, List<int> idx, Material mat, int k)
        {
            var go = new GameObject("windrow" + k) { hideFlags = HideFlags.DontSave };
            go.transform.SetParent(root.transform, false);
            var m = new Mesh { name = "windrow" + k, indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            m.SetVertices(v); m.SetColors(c); m.SetUVs(0, uv); m.SetTriangles(idx, 0);
            m.RecalculateNormals(); m.RecalculateBounds();
            go.AddComponent<MeshFilter>().sharedMesh = m;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            int t = idx.Count / 3;
            v.Clear(); c.Clear(); uv.Clear(); idx.Clear();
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
