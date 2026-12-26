using System.Collections.Generic;
using Unity.Collections;
using Unity.Jobs;
using UnityEngine;
using UnityEngine.Rendering;

namespace PSXRacing
{
    /// <summary>
    /// THE SHADE UNDER A CAR LIES ON THE GROUND (carshade-1223). The owner on PC138B, 12-23, Emerald Isle at noon, the car on a
    /// bank of sand with a rear wheel in the air: "strange shadows under cars".
    ///
    /// CARS: STAND ON THE ROAD (SunShadows.ContactShade) draws the body's footprint nearly black on the quad every car has had
    /// since the first build: one flat sheet screwed to the car 7 cm over its floor. On a flat road that is the ground. On a
    /// slope, a crest, a kerb, or with a wheel up it is not: the sheet tilts and dives with the body, one end of it cut off by
    /// the ground in a hard, saw-edged line, the other hanging in the air as a black board. The round mask before it did the
    /// same, too faint to see. And the traffic had no shade at all.
    ///
    /// Now every car's shade is a piece of cloth of 5 x 5 points let down on what is under it: rays on the job threads (the nearest
    /// four cars every frame, the others every fourth; read a frame later and carried along by the slope they found), one
    /// mesh and one draw for all cars. It is lighter where the body stands higher over the ground, gone a metre up, and in full
    /// sun it stays inside the body's edge: the sun's own shadow is the shadow there. The quads are not drawn meanwhile.
    /// LAB row "contactground"; PSX_CONTACT_GROUND=1 / 0. Without CARS: STAND ON THE ROAD it does nothing.
    /// </summary>
    [DefaultExecutionOrder(1450)]   // after the cars are posed, the chase (0) and the cockpit (1000) cameras
    public class CarContactShade : MonoBehaviour
    {
        public const bool GroundDefault = true;
        public const string GroundEnv = "PSX_CONTACT_GROUND";
        public static bool Ground = Start0();
        static bool Start0() { string e = System.Environment.GetEnvironmentVariable(GroundEnv); return string.IsNullOrEmpty(e) ? GroundDefault : e != "0"; }

        const int Side = 5, PerCar = Side * Side, MaxCars = 24, EveryFrame = 4;
        const float FarM = 160f, FadeFromM = 110f;
        /// <summary>Rays start this far over the floor (inside the body) and reach this far down; ground more than ClimbM over the
        /// floor is a wall's top, not what the car stands on.</summary>
        const float FromM = 0.9f, DownM = 3.4f, ClimbM = 0.35f;
        const float LiftM = 0.015f, StaleM = 4f;
        /// <summary>The floor may be this far over the ground at no loss (springs, a crown); past it the shade falls by 1/e every FadeM.</summary>
        const float FreeM = 0.06f, FadeM = 0.30f;
        const int GroundMask = ~((1 << 2) | (1 << 10));

        internal class Patch
        {
            public CarLights lights;
            public CarBody body;
            public MeshRenderer quad;
            public Vector2 half; public float z;
            public readonly float[] h = new float[PerCar], x = new float[PerCar], zz = new float[PerCar];
            public readonly bool[] none = new bool[PerCar];
            public float gx, gz;
            public bool known;
            public Vector3 castAt; public Quaternion castTurn;
            public int castFrame = -100, phase = made++;
            static int made;
            public float dist;
        }

        [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
        struct Vtx { public Vector3 p; public Color32 c; public Vector2 uv; }

        static CarContactShade instance;
        static readonly List<Patch> near = new List<Patch>(64);
        static readonly Patch[] sent = new Patch[MaxCars];
        static int sentN;
        static NativeArray<RaycastCommand> cmds;
        static NativeArray<RaycastHit> hits;
        static NativeArray<Vtx> verts;
        static JobHandle job;
        static bool pending;
        static Material mat;
        RestRing<Mesh> meshes;   // (12-24) written every frame: always one that no picture of the last frames has (GpuSafe.cs)
        MeshFilter mf;
        MeshRenderer mr;
        bool quadsOff;
        static readonly int GroundId = Shader.PropertyToID("_Ground");
        static readonly System.Comparison<Patch> ByDist = (a, b) => a.dist.CompareTo(b.dist);

        /// <summary>Tools: cars drawn, rays sent, and this frame's main-thread ms.</summary>
        public static int CarsDrawn { get; private set; }
        public static int Rays { get; private set; }
        public static float Ms { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Begin()
        {
            if (instance != null || !Application.isPlaying) return;
            var go = new GameObject("CarContactShade") { hideFlags = HideFlags.HideAndDontSave, layer = 2 };
            DontDestroyOnLoad(go);
            instance = go.AddComponent<CarContactShade>();
        }

        /// <summary>Before a physics step (Night4PhysicsFence): the rays are finished.</summary>
        internal static void Fence() { if (pending) job.Complete(); }

        void OnDestroy()
        {
            if (pending) { job.Complete(); pending = false; }
            if (cmds.IsCreated) { cmds.Dispose(); hits.Dispose(); verts.Dispose(); }
            meshes?.Clear();
        }

        void LateUpdate()
        {
            bool on = Ground && SunShadows.ContactShade;
            if (!on)
            {
                if (pending && job.IsCompleted) { job.Complete(); pending = false; }
                if (quadsOff) { quadsOff = false; ShowQuads(true); }
                if (mr != null && mr.enabled) mr.enabled = false;
                CarsDrawn = Rays = 0; Ms = 0f;
                return;
            }
            var clock = System.Diagnostics.Stopwatch.StartNew();
            quadsOff = true;
            var cam = Camera.main;
            if (cam == null) { if (mr != null) mr.enabled = false; return; }
            if (pending && job.IsCompleted) Collect();
            Choose(cam.transform.position);
            if (!pending) Cast();
            Draw(cam.transform.position);
            Ms = (float)clock.Elapsed.TotalMilliseconds;
        }

        static void ShowQuads(bool show)
        {
            var all = CarLights.Every;
            for (int i = 0; i < all.Count; i++)
                if (all[i] != null && all[i].shade != null && all[i].shade.quad != null) all[i].shade.quad.enabled = show;
        }

        static void Choose(Vector3 eye)
        {
            near.Clear();
            var all = CarLights.Every;
            for (int i = 0; i < all.Count; i++)
            {
                var l = all[i];
                if (l == null || !l.isActiveAndEnabled) continue;
                var p = l.shade;
                if (p == null)
                {
                    p = l.shade = new Patch { lights = l, body = l.GetComponent<CarBody>() };
                    if (p.body != null && p.body.blobShadow != null) p.quad = p.body.blobShadow.GetComponent<MeshRenderer>();
                }
                if (p.quad != null)
                {
                    if (mat == null && p.quad.sharedMaterial != null) MakeMaterial(p.quad.sharedMaterial);
                    if (p.quad.enabled) p.quad.enabled = false;
                }
                float d = (l.transform.position - eye).sqrMagnitude;
                if (d > FarM * FarM) { p.known = false; continue; }
                p.dist = d;
                // the footprint: the shell's own, as the quad has it
                if (p.quad != null)
                {
                    var t = p.body.blobShadow;
                    p.half = new Vector2(t.localScale.x, t.localScale.y) * 0.5f;
                    p.z = t.localPosition.z;
                }
                else if (l.shellDef != null)
                {
                    float sx = l.box != null && l.shellDef.colliderSize.x > 0.1f ? l.box.size.x / l.shellDef.colliderSize.x : 1f;
                    p.half = new Vector2(l.shellDef.blobSize.x * sx, l.shellDef.blobSize.y) * 0.5f;
                    p.z = 0f;
                }
                else continue;
                near.Add(p);
            }
            near.Sort(ByDist);
            if (near.Count > MaxCars) near.RemoveRange(MaxCars, near.Count - MaxCars);
        }

        static void MakeMaterial(Material like)
        {
            mat = new Material(like) { name = "CarContactShade", hideFlags = HideFlags.DontSave };
            mat.SetFloat(GroundId, 1f);
        }

        void Cast()
        {
            Rays = 0;
            if (!cmds.IsCreated)
            {
                cmds = new NativeArray<RaycastCommand>(MaxCars * PerCar, Allocator.Persistent);
                hits = new NativeArray<RaycastHit>(MaxCars * PerCar, Allocator.Persistent);
            }
            var qp = new QueryParameters(GroundMask, false, QueryTriggerInteraction.Ignore, false);
            float size = SunShadows.ContactLook.y;
            int n = 0, frame = Time.frameCount;
            for (int k = 0; k < near.Count; k++)
            {
                var p = near[k];
                if (k >= EveryFrame && p.known && ((frame ^ p.phase) & 3) != 0 && frame - p.castFrame < 8) continue;   // (a quarter of them a frame)
                var t = p.lights.transform;
                Vector3 at = t.position + CrashEase.Of(t); var turn = t.rotation;
                // (a car that stands: what is under it is known)
                if (p.known && frame - p.castFrame < 60 && (at - p.castAt).sqrMagnitude < 4e-6f && Quaternion.Angle(turn, p.castTurn) < 0.05f) continue;
                Vector3 r = turn * Vector3.right, f = turn * Vector3.forward, o = at + f * p.z + Vector3.up * FromM;
                for (int j = 0, v = n * PerCar; j < Side; j++)
                    for (int i = 0; i < Side; i++, v++)
                        cmds[v] = new RaycastCommand(o + r * ((i - 2) * 0.5f * p.half.x * size) + f * ((j - 2) * 0.5f * p.half.y * size), Vector3.down, qp, DownM);
                p.castAt = at; p.castTurn = turn; p.castFrame = frame;
                sent[n++] = p;
            }
            sentN = n;
            if (n == 0) return;
            Rays = n * PerCar;
            job = RaycastCommand.ScheduleBatch(cmds.GetSubArray(0, Rays), hits.GetSubArray(0, Rays), PerCar, 1);
            pending = true;
            Night4PhysicsFence.Ensure();
            JobHandle.ScheduleBatchedJobs();
        }

        static void Collect()
        {
            job.Complete();
            pending = false;
            for (int k = 0; k < sentN; k++)
            {
                var p = sent[k];
                sent[k] = null;
                if (p.lights == null) continue;
                float mx = 0f, mz = 0f, my = 0f, floorAt = p.castAt.y;
                Vector3 nn = Vector3.zero; int got = 0;
                Vector3 r = p.castTurn * Vector3.right, f = p.castTurn * Vector3.forward;
                for (int v = 0; v < PerCar; v++)
                {
                    int c = k * PerCar + v;
                    var from = cmds[c].from;
                    p.x[v] = from.x; p.zz[v] = from.z;
                    var h = hits[c];
                    var hn = h.normal;
                    float y = h.point.y;
                    bool miss = hn == Vector3.zero;
                    // a wall's or a rail's top beside the car: the ground there is what the rest of the cloth says
                    p.none[v] = miss;
                    p.h[v] = float.NaN;
                    if (miss || y > from.y - FromM + ClimbM) continue;
                    p.h[v] = y;
                    mx += from.x; mz += from.z; my += y; got++;
                    if (hn.y > 0.5f) nn += hn;
                }
                if (got == 0) { p.known = false; continue; }
                mx /= got; mz /= got; my /= got;
                if (nn.y > 0.1f) { p.gx = -nn.x / nn.y; p.gz = -nn.z / nn.y; } else p.gx = p.gz = 0f;
                for (int v = 0; v < PerCar; v++)
                    if (float.IsNaN(p.h[v])) p.h[v] = my + (p.x[v] - mx) * p.gx + (p.zz[v] - mz) * p.gz;
                p.known = true;
            }
        }

        static Mesh NewMesh()
        {
            var mesh = new Mesh { name = "CarContactShade", hideFlags = HideFlags.DontSave };
            mesh.MarkDynamic();
            mesh.SetVertexBufferParams(MaxCars * PerCar,
                new VertexAttributeDescriptor(VertexAttribute.Position, VertexAttributeFormat.Float32, 3),
                new VertexAttributeDescriptor(VertexAttribute.Color, VertexAttributeFormat.UNorm8, 4),
                new VertexAttributeDescriptor(VertexAttribute.TexCoord0, VertexAttributeFormat.Float32, 2));
            const int Q = (Side - 1) * (Side - 1) * 6;
            var idx = new ushort[MaxCars * Q];
            for (int c = 0, w = 0; c < MaxCars; c++)
                for (int j = 0; j < Side - 1; j++)
                    for (int i = 0; i < Side - 1; i++)
                    {
                        int a = c * PerCar + j * Side + i, b = a + 1, d = a + Side, e = d + 1;
                        idx[w++] = (ushort)a; idx[w++] = (ushort)d; idx[w++] = (ushort)b;
                        idx[w++] = (ushort)b; idx[w++] = (ushort)d; idx[w++] = (ushort)e;
                    }
            mesh.SetIndexBufferParams(idx.Length, IndexFormat.UInt16);
            mesh.SetIndexBufferData(idx, 0, 0, idx.Length);
            return mesh;
        }

        void Draw(Vector3 eye)
        {
            if (meshes == null)
            {
                meshes = new RestRing<Mesh>(8, NewMesh);
                verts = new NativeArray<Vtx>(MaxCars * PerCar, Allocator.Persistent);
                mf = gameObject.AddComponent<MeshFilter>();
                mr = gameObject.AddComponent<MeshRenderer>();
                mr.shadowCastingMode = ShadowCastingMode.Off; mr.receiveShadows = false;
                mr.lightProbeUsage = LightProbeUsage.Off; mr.reflectionProbeUsage = ReflectionProbeUsage.Off;
                mr.motionVectorGenerationMode = MotionVectorGenerationMode.Camera;
            }
            var org = new Vector3(Mathf.Floor(eye.x), Mathf.Floor(eye.y), Mathf.Floor(eye.z));
            float size = SunShadows.ContactLook.y;
            int n = 0;
            for (int k = 0; k < near.Count; k++)
            {
                var p = near[k];
                if (!p.known) continue;
                var t = p.lights.transform;
                var turn = t.rotation;
                Vector3 at = t.position, r = turn * Vector3.right, f = turn * Vector3.forward, o = at + f * p.z;
                if ((at - p.castAt).sqrMagnitude > StaleM * StaleM) continue;   // (set down elsewhere: until its rays are back)
                float whole = Mathf.Clamp01((FarM - Mathf.Sqrt(p.dist)) / (FarM - FadeFromM)) * Mathf.Clamp01(((turn * Vector3.up).y - 0.2f) * 2.5f);
                if (whole <= 0f) continue;
                for (int j = 0, v = 0, w = n * PerCar; j < Side; j++)
                    for (int i = 0; i < Side; i++, v++, w++)
                    {
                        Vector3 q = o + r * ((i - 2) * 0.5f * p.half.x * size) + f * ((j - 2) * 0.5f * p.half.y * size);
                        float y = p.h[v] + (q.x - p.x[v]) * p.gx + (q.z - p.zz[v]) * p.gz;
                        float gap = q.y - y;
                        float s = p.none[v] ? 0f : whole * (gap <= FreeM ? 1f : Mathf.Exp((FreeM - gap) / FadeM));
                        verts[w] = new Vtx { p = new Vector3(q.x - org.x, y + LiftM - org.y, q.z - org.z), c = new Color32(255, 255, 255, (byte)(s * 255f + 0.5f)), uv = new Vector2(i * 0.25f, j * 0.25f) };
                    }
                n++;
            }
            CarsDrawn = n;
            bool show = n > 0 && mat != null;
            if (mr.enabled != show) mr.enabled = show;
            if (!show) return;
            transform.position = org;
            if (mr.sharedMaterial != mat) mr.sharedMaterial = mat;
            const MeshUpdateFlags Quiet = MeshUpdateFlags.DontRecalculateBounds | MeshUpdateFlags.DontValidateIndices | MeshUpdateFlags.DontNotifyMeshUsers | MeshUpdateFlags.DontResetBoneBounds;
            var mesh = meshes.Next();
            mesh.SetVertexBufferData(verts, 0, 0, n * PerCar, 0, Quiet);
            mesh.SetSubMesh(0, new SubMeshDescriptor(0, n * (Side - 1) * (Side - 1) * 6) { bounds = new Bounds(Vector3.zero, Vector3.one * FarM * 2.2f), vertexCount = n * PerCar }, Quiet);
            mesh.bounds = new Bounds(Vector3.zero, Vector3.one * FarM * 2.2f);
            mf.sharedMesh = mesh;
        }
    }

    public partial class CarLights
    {
        /// <summary>Every car with lamps that is switched on in the scene: the player's, the racers', the traffic (CarContactShade).</summary>
        internal static List<CarLights> Every => all;
        [System.NonSerialized] internal CarContactShade.Patch shade;
    }
}
