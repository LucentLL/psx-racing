using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace PSXRacing
{
    /// <summary>
    /// A CAR'S OWN BENT BODY (DAMAGE-1224). Sits beside the body's MeshFilter of a car that has been hit, and nowhere
    /// else: an undamaged car keeps the mesh it shares with every car of its model and never gets this component.
    /// Given the list of its dents (<see cref="CrashShape.DentsOf"/>) it works the shape out on a worker thread and,
    /// once, sends one vertex buffer; then it is switched off. Nothing runs while the car drives on.
    /// An empty list puts the shared mesh back: a repaired panel is straight again.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class CrashBody : MonoBehaviour
    {
        /// <summary>Bent bodies standing at once beside the player's own (each about 2 MB); the farthest goes back to
        /// its undented shape first.</summary>
        public static int MaxOthers = Application.isMobilePlatform ? 3 : 8;

        MeshFilter filter;
        Renderer rend;
        Mesh rest, bent, coverBent, coverRest;
        MeshFilter coverF;
        CrashSource src;
        readonly CrashWork work = new CrashWork();
        Matrix4x4 toBox;
        readonly List<Dent> want = new List<Dent>();
        int wantSig, doneSig;
        bool wantAny, showing, put;
        volatile int job;      // 0 idle, 1 running, 2 ready to send
        Dent[] sent;
        /// <summary>The player's own car: never put back to save memory.</summary>
        public bool mine;

        // ---- the numbers (the bench and the log)
        public static double LastJobMs, LastSendMs, LastPrepMs, LastReadMs;
        public static int Sends;
        public CrashSource Source => src;
        public CrashWork Work => work;
        public bool Showing => showing;

        static readonly List<CrashBody> live = new List<CrashBody>();
        static readonly Dictionary<Mesh, Mesh> restOf = new Dictionary<Mesh, Mesh>();
        static readonly int DentOnId = Shader.PropertyToID("_PSXDentOn");
        static MaterialPropertyBlock block;
        static readonly VertexAttributeDescriptor[] layout =
        {
            new VertexAttributeDescriptor(VertexAttribute.Position, VertexAttributeFormat.Float32, 3),
            new VertexAttributeDescriptor(VertexAttribute.Normal, VertexAttributeFormat.Float32, 3),
            new VertexAttributeDescriptor(VertexAttribute.Tangent, VertexAttributeFormat.Float32, 4),
            new VertexAttributeDescriptor(VertexAttribute.TexCoord0, VertexAttributeFormat.Float32, 2),
            new VertexAttributeDescriptor(VertexAttribute.TexCoord3, VertexAttributeFormat.Float32, 4),
            new VertexAttributeDescriptor(VertexAttribute.TexCoord4, VertexAttributeFormat.Float32, 1),
        };

        /// <summary>The model's own mesh behind a car's bent one (any other mesh: itself). Code that asks "is this
        /// still that shell's body" asks through here (CarModelDef.IsBodyOf, CarCovers).</summary>
        public static Mesh Rest(Mesh m) => restOf.Count > 0 && m != null && restOf.TryGetValue(m, out var r) ? r : m;

        /// <summary>
        /// Give this body its dents (none: straighten it). <paramref name="meshToBox"/>: the body mesh's frame to the
        /// body box's (its centre the origin, x right, y up, z to the nose). <paramref name="now"/>: finished when it
        /// returns (a menu's first picture, a tool). False: this model cannot bend (its mesh is not readable).
        /// </summary>
        public static bool Apply(MeshFilter f, Matrix4x4 meshToBox, List<Dent> dents, bool mine = false, bool now = false)
        {
            if (f == null) return false;
            var c = f.GetComponent<CrashBody>();
            bool any = dents != null && dents.Count > 0;
            if (!any)
            {
                if (c != null) c.Straighten();
                return true;
            }
            var body = Rest(f.sharedMesh);
            if (body == null || !body.isReadable) { if (c != null) c.Straighten(); return false; }
            if (c == null) { c = f.gameObject.AddComponent<CrashBody>(); c.filter = f; c.rend = f.GetComponent<Renderer>(); }
            c.mine = mine;
            c.toBox = meshToBox;
            if (c.rest != body) { c.Drop(); c.rest = body; c.src = null; }
            c.want.Clear(); c.want.AddRange(dents);
            c.wantAny = true;
            int sig = Signature(dents);
            if (sig != c.wantSig) c.put = false;      // (a body put back to save memory stays so until it is hit again)
            c.wantSig = sig;
            if (c.put) return true;
            // (a re-fitted shell, CarBody.Apply, wears the shared mesh again)
            if (c.showing && f.sharedMesh != c.bent) c.Wear();
            if (c.doneSig == c.wantSig && c.showing) return true;
            c.enabled = true;
            if (now) c.Finish(true); else c.Step();
            return true;
        }

        /// <summary>The shape as one number.</summary>
        public static int Signature(List<Dent> l)
        {
            unchecked
            {
                int h = 17;
                for (int i = 0; i < l.Count; i++)
                {
                    var d = l[i];
                    h = h * 31 + d.p.GetHashCode(); h = h * 31 + d.d.GetHashCode();
                    h = h * 31 + Mathf.RoundToInt(d.depth * 400f); h = h * 31 + Mathf.RoundToInt((d.a + d.b * 7f) * 100f);
                    h = h * 31 + Mathf.RoundToInt(d.reach * 100f);
                }
                return h == 0 ? 1 : h;
            }
        }

        void Update() => Step();

        void Step()
        {
            if (job == 2) Send();
            if (job == 1) return;
            if (!wantAny || doneSig == wantSig || put) { enabled = false; return; }
            if (src == null) src = CrashSource.Of(rest, CoverMesh(), false);
            if (src == null) { enabled = false; return; }
            if (src.failed != null) { enabled = false; return; }
            if (!src.ready) return;
            Begin();
            var s = src; var m = toBox; var d = sent;
            System.Threading.ThreadPool.QueueUserWorkItem(_ =>
            {
                try { work.Run(s, m, d); job = 2; }
                catch (System.Exception e) { Debug.LogWarning("[CrashBody] " + e); job = 3; }
            });
        }

        void Begin()
        {
            sent = want.ToArray();
            doneSig = wantSig;
            Riders();
            job = 1;
        }

        void Finish(bool all)
        {
            while (job == 1) System.Threading.Thread.Sleep(0);
            job = 0;
            src = CrashSource.Of(rest, CoverMesh(), true);
            if (src == null || !src.ready) { enabled = false; return; }
            Begin();
            work.Run(src, toBox, sent);
            Send();
            enabled = false;
        }

        Mesh CoverMesh()
        {
            var t = filter.transform.Find(CarCovers.ChildName);
            coverF = t != null ? t.GetComponent<MeshFilter>() : null;
            coverRest = coverF != null ? Rest(coverF.sharedMesh) : null;
            return coverRest;
        }

        void Send()
        {
            job = 0;
            if (filter == null || src == null) return;
            var sw = System.Diagnostics.Stopwatch.StartNew();
            const MeshUpdateFlags quiet = MeshUpdateFlags.DontValidateIndices | MeshUpdateFlags.DontRecalculateBounds |
                                          MeshUpdateFlags.DontNotifyMeshUsers | MeshUpdateFlags.DontResetBoneBounds;
            int vc = work.verts.Length;
            if (bent == null)
            {
                bent = new Mesh { name = rest.name + "_bent", hideFlags = HideFlags.DontSave };
                bent.SetVertexBufferParams(vc, layout);
                bent.SetVertexBufferData(work.verts, 0, 0, vc, 0, quiet);
                bent.indexFormat = vc > 65535 ? IndexFormat.UInt32 : IndexFormat.UInt16;
                bent.subMeshCount = src.subStart.Length;
                for (int i = 0; i < src.subStart.Length; i++) bent.SetTriangles(src.tris, src.subStart[i], src.subCount[i], i, false);
                var b = src.bounds; b.Expand(0.25f);
                bent.bounds = b;
                restOf[bent] = rest;
                if (!live.Contains(this)) live.Add(this);
            }
            else bent.SetVertexBufferData(work.verts, 0, 0, vc, 0, quiet);
            if (work.cover != null && coverF != null && coverRest == src.coverRest)
            {
                if (coverBent == null)
                {
                    coverBent = Instantiate(coverRest);
                    coverBent.name = coverRest.name + "_bent";
                    coverBent.hideFlags = HideFlags.DontSave;
                    restOf[coverBent] = coverRest;
                }
                coverBent.SetVertices(work.cover);
            }
            Wear();
            Ride();
            LastSendMs = sw.Elapsed.TotalMilliseconds; LastJobMs = work.ms; LastPrepMs = src.prepMs; LastReadMs = src.readMs;
            Sends++;
            Limit();
        }

        void Wear()
        {
            showing = true;
            filter.sharedMesh = bent;
            if (coverBent != null && coverF != null) coverF.sharedMesh = coverBent;
            Mark(1f);
        }

        void Mark(float on)
        {
            if (rend == null) return;
            if (block == null) block = new MaterialPropertyBlock();
            rend.GetPropertyBlock(block);
            block.SetFloat(DentOnId, on);
            rend.SetPropertyBlock(block);
            DamageLook.BlockVersion++;
        }

        /// <summary>The shared mesh again.</summary>
        void Straighten()
        {
            wantAny = false; wantSig = 0;
            if (!showing) return;
            while (job == 1) System.Threading.Thread.Sleep(0);
            job = 0; doneSig = 0;
            Unwear();
            Drop();
            enabled = false;
        }

        void Unwear()
        {
            showing = false;
            if (filter != null && bent != null && filter.sharedMesh == bent) filter.sharedMesh = rest;
            if (coverF != null && coverBent != null && coverF.sharedMesh == coverBent) coverF.sharedMesh = coverRest;
            Mark(0f);
            for (int i = 0; i < riders.Count; i++) riders[i].Back();
            riders.Clear();
            work.ridePoint = System.Array.Empty<Vector3>();
        }

        void Drop()
        {
            showing = false; doneSig = 0;
            live.Remove(this);
            Kill(ref bent); Kill(ref coverBent);
        }

        static void Kill(ref Mesh m)
        {
            if (m == null) return;
            restOf.Remove(m);
            if (Application.isPlaying) Destroy(m); else DestroyImmediate(m);
            m = null;
        }

        void OnDestroy()
        {
            while (job == 1) System.Threading.Thread.Sleep(0);
            job = 0;
            Drop();
        }

        /// <summary>Only so many at once: the farthest of the others goes back to its undented shape (until it is hit again).</summary>
        static void Limit()
        {
            int n = 0;
            foreach (var c in live) if (c != null && !c.mine) n++;
            if (n <= MaxOthers) return;
            var cam = Camera.main;
            Vector3 eye = cam != null ? cam.transform.position : Vector3.zero;
            CrashBody far = null; float fd = -1f;
            foreach (var c in live)
            {
                if (c == null || c.mine || !c.showing) continue;
                float d = (c.transform.position - eye).sqrMagnitude;
                if (d > fd) { fd = d; far = c; }
            }
            if (far == null) return;
            int keep = far.wantSig;
            far.Unwear(); far.Drop();
            far.doneSig = keep; far.put = true;
        }

        // ================= what sits on the body =================
        // Plates and lamp glows are quads of their own, placed on the authored skin (CarLights.Fit). Each goes where the
        // skin under it went, and turns with it.
        sealed class Rider
        {
            public Transform t;
            public Vector3 pos;
            public Quaternion rot;
            public void Back() { if (t != null) { t.localPosition = pos; t.localRotation = rot; } }
        }
        readonly List<Rider> riders = new List<Rider>();
        static readonly List<Transform> found = new List<Transform>();

        void Riders()
        {
            if (riders.Count > 0) return;
            var lights = GetComponentInParent<CarLights>(true);
            if (lights == null) return;
            found.Clear();
            lights.OnTheSkin(found);
            foreach (var t in found) if (t != null) riders.Add(new Rider { t = t, pos = t.localPosition, rot = t.localRotation });
            var p = new Vector3[riders.Count];
            for (int i = 0; i < p.Length; i++) p[i] = filter.transform.InverseTransformPoint(riders[i].t.position);
            work.ridePoint = p;
        }

        void Ride()
        {
            if (work.rideMove.Length != riders.Count) return;
            var ft = filter.transform;
            for (int i = 0; i < riders.Count; i++)
            {
                var r = riders[i];
                if (r.t == null || r.t.parent == null) continue;
                if (r.t.parent == ft) { r.t.localPosition = r.pos + work.rideMove[i]; r.t.localRotation = work.rideTurn[i] * r.rot; }
                else
                {
                    var par = r.t.parent;
                    r.t.localPosition = r.pos + par.InverseTransformVector(ft.TransformVector(work.rideMove[i]));
                    Quaternion q = Quaternion.Inverse(par.rotation) * ft.rotation;
                    r.t.localRotation = q * work.rideTurn[i] * Quaternion.Inverse(q) * r.rot;
                }
            }
        }

        /// <summary>CarLights has just placed its lamps and plate on the authored skin again: that is their rest.</summary>
        public static void LampsPlaced(CarLights lights)
        {
            if (live.Count == 0 || lights == null) return;
            foreach (var c in live)
                if (c != null && c.filter != null && c.GetComponentInParent<CarLights>(true) == lights)
                {
                    c.riders.Clear();
                    if (!c.showing || c.job == 1) return;
                    c.Riders();
                    c.work.rideNear = System.Array.Empty<int>();
                    if (c.wantAny) { c.doneSig = 0; c.enabled = true; }
                    return;
                }
        }
    }
}
