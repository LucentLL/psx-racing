using System.Collections.Generic;
using UnityEngine;

namespace PSXRacing
{
    /// <summary>
    /// (snow 12-21) THE PLOUGHED EDGE AS A SHAPE. The owner's target is a clear wet road with snowy verges: here the snow
    /// the plough threw lies along a stage road's edges.
    ///
    /// (fleet 5.6) ROUND 6: PLOUGHED SNOW, NOT A KERB. Rounds 3-5 drew one cross-section every 4 m with a steep face in a
    /// flat grey of its own: from the driver's seat and the chase camera it was a cast concrete kerb. A windrow is a loose
    /// ridge: now a cross-section every half metre, seven points over 1.7 m, faces at 30 to 40 degrees (nothing for a
    /// texture to smear down), its height 7 to 38 cm and its line wandering in two sizes of noise, its toe ragged, lumps on
    /// its back, loose clods lying either side of it; white like the field it runs into (its outer edge goes under the
    /// ground), the grit and the spray only on the road side of the crest, in the shader's own streaks and specks
    /// (PSX/Lit _SnowBank). It tapers to nothing over 6 m where it ends: at side roads, on steep ground, at a cut wall.
    ///
    /// Never on the tarmac, NO collider (it lies outside the edge; a wheel over it drives the ground under it as before).
    /// Built at runtime from the stage's TrackPath when the snow dress goes on with the LAB rows "snowhd" and "snowbank";
    /// dropped when either comes off. Stages only: the city's edges (kerbs, driveways, junctions) are not done here.
    ///
    /// COST, measured 12-21 on the card alone (RTX 3070, GPU timestamps, a chase view with both banks): drawn after the ground
    /// +0.2 ms at 3840 x 2160, all of it the ground shaded first and then covered; drawn BEFORE it (the queue below) +0.07 ms,
    /// and about nothing at 1920 x 1080. One mesh and ONE draw per 80 m of one side, 16-bit indices, no CPU copy kept; the
    /// distance test runs on plain arrays and touches a renderer only when its answer changes. Past 90 m a coarse mesh (a
    /// section every 2 m, no clods: an eighth of the triangles) stands in: it saved nothing measurable, it is there so that
    /// far lumps under a pixel do not glitter as the car moves (reasoned, not yet watched in the game).
    /// </summary>
    public static class SnowWindrow
    {
        /// <summary>The ridge's mean height (m), and how far out its outer edge lies.</summary>
        public const float HeightM = 0.20f, WidthM = 1.70f;
        // the cross-section, metres out from the asphalt's edge: a share of the ridge's height there
        static readonly float[] OutM = { 0.05f, 0.24f, 0.45f, 0.68f, 0.95f, 1.28f, WidthM };
        static readonly float[] Share = { -0.10f, 0.40f, 0.86f, 1.00f, 0.72f, 0.33f, -0.22f };
        const int ChunkWp = 20;
        /// <summary>Fine up to here (m, the stretch's nearest point); a 5 cm lump is a pixel at 95 m on a 4K screen.</summary>
        public static float FineM = 90f;
        static float StepM => Application.isMobilePlatform ? 1f : 0.5f;
        static int Clods => Application.isMobilePlatform ? 0 : 12;   // tries a waypoint (4 m) of one side; about half stand

        static GameObject root;

        public static void Sync(int dress, Material snow)
        {
            bool want = dress == Seasons.DressSnow && SnowHD.Live && SnowHD.Bank && snow != null;
            if (!want) { Drop(); return; }
            var path = Object.FindFirstObjectByType<TrackPath>();
            if (root != null && path != null && path == builtFor) return;
            Drop();   // (another stage's, if any)
            if (path == null || path.Count < 20 || Object.FindFirstObjectByType<City.CityWorld>() != null) return;
            // NOT NOW: at a stage's load this runs in SeasonDress.Awake, and the ridge is seated by rays on the stage's
            // colliders. Built in the frame's LateUpdate (Pump), when all of the stage stands and before anything is drawn.
            waiting = path; waitingSnow = snow;
            if (Application.isPlaying) Pump.Ensure();
            if (!hooked) { UnityEngine.Rendering.RenderPipelineManager.beginCameraRendering += BeforeCamera; hooked = true; }
        }
        static TrackPath waiting; static Material waitingSnow;

        public static void Drop()
        {
            if (root != null) root.SetActive(false);   // (nothing of it is drawn from here on)
            Retire(root); root = null; builtFor = null; waiting = null; waitingSnow = null;
            foreach (var m in meshes) Retire(m);   // (the stage may have been unloaded with its bank: the meshes are ours all the same)
            Retire(mat); mat = null;
            meshes.Clear(); rend.Clear(); centre.Clear(); radius.Clear(); on.Clear(); coarse.Clear();
        }
        static void Kill(Object o) { if (o == null) return; if (Application.isPlaying) Object.Destroy(o); else Object.DestroyImmediate(o); }
        static TrackPath builtFor;

        /// <summary>
        /// (gpucrash-1223) MADE AND LET GO OUTSIDE THE DRAWING. The ridge (228 meshes on Blue Ridge) was made inside a
        /// camera's begin-rendering hook, and the old one's meshes went in the frame that had just stopped drawing them.
        /// The owner's PC136 stopped with a device error on 12-22 right after such a build. That it was the cause is NOT
        /// proven; this is the order the work should have either way: built in LateUpdate, an old ridge hidden at once and
        /// destroyed <see cref="KeepFrames"/> frames later, when no frame the card may still be working on uses it.
        /// </summary>
        const int KeepFrames = 4;
        static readonly List<(Object o, int at)> leaving = new List<(Object, int)>();
        static void Retire(Object o)
        {
            if (o == null) return;
            if (!Application.isPlaying) { Object.DestroyImmediate(o); return; }
            leaving.Add((o, Time.frameCount));
            Pump.Ensure();
        }
        sealed class Pump : MonoBehaviour
        {
            static Pump inst;
            public static void Ensure()
            {
                if (inst != null) return;
                var go = new GameObject("~SnowWindrowPump") { hideFlags = HideFlags.HideAndDontSave };
                Object.DontDestroyOnLoad(go);
                inst = go.AddComponent<Pump>();
            }
            void LateUpdate()
            {
                BuildWaiting();
                for (int i = leaving.Count - 1; i >= 0; i--)
                {
                    if (Time.frameCount - leaving[i].at < KeepFrames) continue;
                    Kill(leaving[i].o);
                    leaving.RemoveAt(i);
                }
            }
        }
        static void BuildWaiting()
        {
            if (waiting == null || waitingSnow == null) return;
            var p = waiting; var sn = waitingSnow; waiting = null; waitingSnow = null;
            Build(p, sn);
        }

        /// <summary>One waypoint's seat on one side: the asphalt's edge, the way out, the ground 0.1 / 0.8 / 1.7 m out,
        /// and how much of the ridge stands here (0 none; tapered at the ends of a stretch).</summary>
        struct Seat { public Vector3 edge, outw; public float g0, g1, g2, k; }

        static void Build(TrackPath path, Material snow)
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            // (fleet 5.6) IT BELONGS TO ITS STAGE AND GOES WITH IT: HideFlags.DontSave keeps an object alive through a scene
            // change, so a snowy stage's bank stood on in the next stage and in Charlotte. In play it is a plain object of
            // the stage's own scene; only an edit-mode tool's is kept out of the saved scene.
            root = new GameObject("~SnowWindrow") { hideFlags = Application.isPlaying ? HideFlags.None : HideFlags.DontSave };
            if (Application.isPlaying) UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(root, path.gameObject.scene);
            builtFor = path;
            lastEye = new Vector3(1e9f, 0f, 0f);
            mat = new Material(snow) { name = "SnowWindrow", hideFlags = HideFlags.DontSave };
            if (mat.HasProperty("_SnowBank")) mat.SetFloat("_SnowBank", 1f);
            mat.renderQueue = Mathf.Max(1, snow.renderQueue - 1);   // before the ground it lies on (see COST)
            // the snow on the bank's own uv (metres over its surface), so nothing is stretched down a steep face: no side planes,
            // and no second layer, which lies on the plane from above
            if (mat.HasProperty("_GroundTri")) mat.SetFloat("_GroundTri", 0f);
            if (mat.HasProperty("_BlendParams")) { var bp = mat.GetVector("_BlendParams"); mat.SetVector("_BlendParams", new Vector4(bp.x, bp.y, -1f, bp.w)); }
            int n = path.Count, sub = Mathf.Max(1, Mathf.RoundToInt(path.spacing / StepM));
            float half = path.roadWidth * 0.5f;
            int made = 0, tris = 0, clods = Clods; float metres = 0f;
            var seats = new Seat[n];
            for (int s = 0; s < 2; s++)
            {
                float sign = s == 0 ? 1f : -1f;   // +1 right of travel, -1 left
                for (int i = 0; i < n; i++) seats[i] = SeatAt(path, i, n, sign, half);
                // the ends: up from nothing over 6 m
                int ends = Mathf.Max(1, Mathf.RoundToInt(6f / path.spacing));
                float run = 0f;
                for (int i = 0; i < n; i++) { run = seats[i].k > 0f ? run + 1f / ends : 0f; seats[i].k = Mathf.Min(seats[i].k, run); }
                run = 0f;
                for (int i = n - 1; i >= 0; i--) { run = seats[i].k > 0f ? run + 1f / ends : 0f; seats[i].k = Mathf.Min(seats[i].k, run); }

                for (int c = 0; c < n - 1; c += ChunkWp)
                for (int lod = 0; lod < 2; lod++)   // 0 fine, 1 coarse
                {
                    v.Clear(); uv.Clear(); idx.Clear();
                    int prev = -1, last = Mathf.Min(c + ChunkWp, n - 1), step = lod == 0 ? 1 : (sub & 1) == 0 ? sub / 2 : sub;
                    for (int i = c; i < last; i++)
                    {
                        if (seats[i].k <= 0f || seats[i + 1].k <= 0f) { prev = -1; continue; }
                        for (int q = prev < 0 ? 0 : step; q <= sub; q += step)
                        {
                            int ring = Ring(seats[i], seats[i + 1], q / (float)sub, (i + q / (float)sub) * path.spacing, s);
                            if (prev >= 0)
                                for (int j = 0; j < OutM.Length - 1; j++)
                                {
                                    int a0 = prev + j, a1 = a0 + 1, b0 = ring + j, b1 = b0 + 1;
                                    if (sign > 0f) { Tri(a0, b0, a1); Tri(a1, b0, b1); } else { Tri(a0, a1, b0); Tri(a1, b1, b0); }
                                }
                            prev = ring;
                        }
                        if (lod == 1) continue;
                        metres += path.spacing;
                        for (int k = 0; k < clods; k++) Clod(seats[i], seats[i + 1], (i * 16 + k) * 2 + s);   // (16 > Clods: no seed twice)
                    }
                    if (idx.Count > 0) { tris += idx.Count / 3; Emit(++made, lod == 1); }
                }
            }
            Debug.Log($"[SnowHD] windrow: {made} meshes, {tris} triangles over {metres / 1000f:0.0} km of edge (no collider), {clock.ElapsedMilliseconds} ms");
        }

        static readonly List<Vector3> v = new List<Vector3>();
        static readonly List<Vector2> uv = new List<Vector2>();
        static readonly List<int> idx = new List<int>();
        static void Tri(int a, int b, int c) { idx.Add(a); idx.Add(b); idx.Add(c); }

        static Seat SeatAt(TrackPath path, int i, int n, float sign, float half)
        {
            var st = new Seat();
            Vector3 p = path.GetPoint(i), a = path.GetPoint(Mathf.Min(i + 1, n - 1)), b = path.GetPoint(Mathf.Max(i - 1, 0));
            Vector3 f = a - b; f.y = 0f; if (f.sqrMagnitude < 1e-4f) return st; f.Normalize();
            st.outw = new Vector3(f.z, 0f, -f.x) * sign;
            var bk = sign > 0f ? path.bankR : path.bankL;
            float bank = bk != null && i < bk.Length ? bk[i] : -0.02f;
            st.edge = p + st.outw * half + Vector3.up * (bank * half);
            if (path.WideFlags(i) != 0 || NearSide(path.sideRoadPts, st.edge, 9f)) return st;
            st.g0 = Ground(st.edge + st.outw * 0.10f, st.edge.y);
            st.g1 = Ground(st.edge + st.outw * 0.80f, st.edge.y);
            st.g2 = Ground(st.edge + st.outw * WidthM, st.edge.y);
            // no seat on a cliff or against a cut wall: the ridge would hang, or bury itself
            if (Mathf.Abs(st.g0 - st.edge.y) > 0.40f || Mathf.Abs(st.g1 - st.g0) > 0.42f || Mathf.Abs(st.g2 - st.g1) > 0.60f) return st;
            st.k = 1f;
            return st;
        }

        /// <summary>One cross-section between two seats, <paramref name="m"/> metres along: its first vertex's index.</summary>
        static int Ring(in Seat a, in Seat b, float t, float m, int s)
        {
            int at = v.Count;
            Vector3 edge = Vector3.Lerp(a.edge, b.edge, t), outw = Vector3.Lerp(a.outw, b.outw, t).normalized;
            float g0 = Mathf.Lerp(a.g0, b.g0, t), g1 = Mathf.Lerp(a.g1, b.g1, t), g2 = Mathf.Lerp(a.g2, b.g2, t), k = Mathf.Lerp(a.k, b.k, t);
            float seed = s * 311.7f;
            // the ridge: long swells (8 m) and heaps (2 m) in its height, its line in and out by up to 25 cm
            float h = HeightM * (1f + 0.75f * N(m / 8.3f, seed) + 0.50f * N(m / 2.1f, seed + 9f));
            h = Mathf.Max(h, 0.07f) * k;
            float w = 0.15f * N(m / 6.1f, seed + 21f) + 0.09f * N(m / 1.3f, seed + 33f);
            float px = -1f, arc = 0f; Vector3 lastP = default;
            for (int j = 0; j < OutM.Length; j++)
            {
                bool inside = j > 0 && j < OutM.Length - 1;
                // the toe: ragged, up to 30 cm back from its own line, never nearer the road
                float x = OutM[j] + (j == 0 ? Mathf.Max(0f, w) * 0.6f + 0.13f * (0.75f + N(m / 0.9f, seed + 44f)) : w * (j < 5 ? 1f : 0.5f));
                float y = Share[j] * h;
                // lumps: blocks frozen into the pile, every half metre another, no two rows alike
                if (inside) { y += 0.52f * N(m / 0.77f + j * 5.3f, seed + 57f + j * 3.1f) * h * (j == 5 ? 0.6f : 1f); x += 0.06f * N(m / 0.7f + j * 2.7f, seed + 71f + j * 1.9f); }
                x = Mathf.Max(x, Mathf.Max(OutM[0], px + 0.05f)); px = x;
                float gy = x < 0.80f ? Mathf.Lerp(g0, g1, Mathf.Clamp01((x - 0.10f) / 0.70f)) : Mathf.Lerp(g1, g2, Mathf.Clamp01((x - 0.80f) / (WidthM - 0.80f)));
                Vector3 p = edge + outw * x; p.y = gy + y;
                if (!inside) p.y = Mathf.Min(p.y, gy - 0.02f);   // (its two edges go under the ground: no seam to see)
                if (j > 0) arc += Vector3.Distance(p, lastP);
                lastP = p; v.Add(p); uv.Add(new Vector2(arc, m));
            }
            return at;
        }

        /// <summary>A loose clod, a broken block of the pile: a rough drum of five sides with a cap, sunk a little, 4 to
        /// 16 cm, in heaps; on both feet of the ridge and on its back.</summary>
        static void Clod(in Seat a, in Seat b, int seed)
        {
            float r0 = R(seed, 1), r1 = R(seed, 2), r2 = R(seed, 3), r3 = R(seed, 4);
            if (r3 < 0.42f + 0.42f * N((seed >> 1) / 40f, 77.7f)) return;   // (in heaps, with gaps between)
            float t = r0, x = r1 < 0.50f ? 0.06f + 0.26f * R(seed, 5) : r1 < 0.72f ? 0.40f + 0.75f * R(seed, 5) : 1.30f + 0.80f * R(seed, 6), size = Mathf.Lerp(0.03f, 0.13f, r2 * r2 * r2);
            Vector3 c = Vector3.Lerp(a.edge, b.edge, t) + Vector3.Lerp(a.outw, b.outw, t) * x;
            c.y = (x < 0.8f ? Mathf.Lerp(Mathf.Lerp(a.g0, b.g0, t), Mathf.Lerp(a.g1, b.g1, t), Mathf.Clamp01((x - 0.10f) / 0.70f))
                            : Mathf.Lerp(Mathf.Lerp(a.g1, b.g1, t), Mathf.Lerp(a.g2, b.g2, t), Mathf.Clamp01((x - 0.80f) / (WidthM - 0.80f)))) - 0.012f;
            // one lying on the ridge stands on it (about where its section is there), not in the ground under it
            if (x > 0.36f && x < 1.25f) c.y += HeightM * 0.75f * Mathf.Lerp(a.k, b.k, t) * (1f - Mathf.Abs(x - 0.68f) / 0.75f);
            int at = v.Count; float turn = r3 * 6.283f, hgt = size * Mathf.Lerp(0.55f, 0.95f, r0); var g = new Vector2(x, r2 * 40f);   // (its own patch of the snow, unrolled from its cap)
            Vector3 lean = new Vector3(r1 - 0.5f, 0f, r2 - 0.5f) * (size * 0.6f);
            v.Add(c + lean + Vector3.up * (hgt + 0.012f)); uv.Add(g);
            for (int ring = 0; ring < 2; ring++)
                for (int q = 0; q < 5; q++)
                {
                    float an = turn + q * 1.2566f + (R(seed, 7 + q) - 0.5f) * 0.8f, rr = size * Mathf.Lerp(0.7f, 1.2f, R(seed, 13 + q)) * (ring == 0 ? 0.78f : 1f);
                    v.Add(c + (ring == 0 ? lean * 0.7f : Vector3.zero) + new Vector3(Mathf.Cos(an) * rr, ring == 0 ? hgt * Mathf.Lerp(0.55f, 1f, R(seed, 19 + q)) : -0.01f, Mathf.Sin(an) * rr));
                    uv.Add(g + new Vector2(Mathf.Cos(an), Mathf.Sin(an)) * (ring == 0 ? rr : rr + hgt));
                }
            for (int q = 0; q < 5; q++)
            {
                int a0 = at + 1 + q, a1 = at + 1 + (q + 1) % 5, b0 = a0 + 5, b1 = a1 + 5;
                Tri(at, a1, a0); Tri(a0, a1, b0); Tri(a1, b1, b0);
            }
        }

        /// <summary>Smooth noise, -1 to 1.</summary>
        static float N(float x, float y) => Mathf.Clamp(Mathf.PerlinNoise(x + 517.3f, y + 0.37f) * 2f - 1f, -1f, 1f) * 1.35f;
        static float R(int seed, int k) { uint h = (uint)(seed * 73856093) ^ (uint)(k * 19349663); h ^= h >> 13; h *= 1274126177u; h ^= h >> 16; return (h & 0xFFFFFF) / 16777216f; }

        static Material mat;
        static readonly List<Mesh> meshes = new List<Mesh>();
        static readonly List<MeshRenderer> rend = new List<MeshRenderer>();
        static readonly List<Vector3> centre = new List<Vector3>();
        static readonly List<float> radius = new List<float>();
        static readonly List<bool> on = new List<bool>(), coarse = new List<bool>();

        static void Emit(int k, bool far)
        {
            var go = new GameObject((far ? "windrow far " : "windrow ") + k) { hideFlags = root.hideFlags };
            go.transform.SetParent(root.transform, false);
            var m = new Mesh { name = "windrow" + k, hideFlags = HideFlags.DontSave, indexFormat = v.Count > 65000 ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16 };
            m.SetVertices(v); m.SetUVs(0, uv);
            var white = new Color32[v.Count]; for (int i = 0; i < white.Length; i++) white[i] = new Color32(255, 255, 255, 255);
            m.SetColors(white);   // (PSX/Lit reads the red as the sun's share)
            m.SetTriangles(idx, 0, true); m.RecalculateNormals();
            var b = m.bounds;
            m.UploadMeshData(true);
            go.AddComponent<MeshFilter>().sharedMesh = m;
            var mr = go.AddComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            mr.receiveShadows = false;
            mr.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
            mr.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
            mr.enabled = false;
            meshes.Add(m); rend.Add(mr); centre.Add(b.center); radius.Add(b.extents.magnitude); on.Add(false); coarse.Add(far);
        }

        /// <summary>Drawn no farther than this (m): a 20 cm ridge is about a pixel past it on a 4K screen.</summary>
        public static float DrawM = Application.isMobilePlatform ? 160f : 400f;
        /// <summary>The cost bench's part switch: false hides the whole bank.</summary>
        public static bool Shown { get => shown; set { shown = value; lastEye = new Vector3(1e9f, 0f, 0f); } }
        static bool shown = true;
        static Vector3 lastEye;
        /// <summary>Which stretches stand within DrawM of the eye. Before each camera renders (URP beginCameraRendering,
        /// before that camera culls), so every view is right - and only when the eye has moved 5 m since the last look.</summary>
        public static void CullFor(Vector3 eye)
        {
            if ((eye - lastEye).sqrMagnitude < 25f) return;
            lastEye = eye;
            for (int i = 0; i < rend.Count; i++)
            {
                // (one stretch's two meshes have all but the same bounds; the 2 m of slack is on the side of drawing both, never none)
                float d = (centre[i] - eye).magnitude - radius[i];
                bool want = shown && (coarse[i] ? d >= FineM - 2f && d < DrawM : d < FineM);
                if (want == on[i] || rend[i] == null) continue;
                on[i] = want; rend[i].enabled = want;
            }
        }
        static bool hooked;
        static void BeforeCamera(UnityEngine.Rendering.ScriptableRenderContext ctx, Camera cam)
        {
            if (cam == null || cam.cameraType == CameraType.Preview) return;
            if (!Application.isPlaying) BuildWaiting();   // (an edit-mode tool has no LateUpdate)
            if (root == null) return;
            if (SpeedBlur.DrawsHudOnly(cam)) return;   // (the HUD's camera stands at the origin)
            CullFor(cam.transform.position);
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

        static readonly RaycastHit[] hits = new RaycastHit[24];
        /// <summary>The ground's height here (a ray down through what has a collider, cars and triggers ignored); the
        /// fallback when nothing answers.</summary>
        static float Ground(Vector3 at, float fallback)
        {
            int n = Physics.RaycastNonAlloc(at + Vector3.up * 3f, Vector3.down, hits, 7f, ~0, QueryTriggerInteraction.Ignore);
            float best = float.NegativeInfinity;
            for (int i = 0; i < n; i++)
            {
                if (hits[i].collider.attachedRigidbody != null) continue;   // a car, a prop that moves
                if (hits[i].point.y > best) best = hits[i].point.y;
            }
            return best > float.NegativeInfinity ? best : fallback;
        }
    }
}
