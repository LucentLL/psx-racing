using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace PSXRacing
{
    /// <summary>
    /// WHO HAS QUADS OF ITS OWN ON A CAR'S SKIN: the drive's CarLights (lamp glows, number plate) and, since carfix145, the
    /// menus' CarViewer (number plate). The owner, 12-26: "Car had serious damage and license plate is floating in space." The
    /// garage bent the body and left the plate where the unbent tail had been: the bent body asked CarLights only.
    /// </summary>
    internal interface ISkinRiders
    {
        void OnTheSkin(List<Transform> into);
        /// <summary>The plate, its frame, its lamp: they go with the panel they are screwed to (CarParts).</summary>
        void PlateOnTheSkin(List<Transform> into);
        Transform PlateFace { get; }
    }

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
        Mesh bentFrom;             // the model mesh `bent` was made from (another one while a swap is under way)
        Mesh coverNext, coverNextFrom;      // the covers' own copy, made a step before it is worn (Covers)
        Mesh next, nextFrom;       // the mesh the next shape goes into, out of sight: made while the worker still bends, later the one worn before
        int stage;                 // how far a finished shape has been handed over (Hand)
        int gone;                  // ...and how many of its points
        float again;               // no new shape before this (Time.unscaledTime)
        CarModelDef def;
        bool part;                 // one panel of a car, drawn on its own (CarParts)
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
        /// <summary>The last hand-over's steps, ms: the mesh made, its points sent, put on, what follows.</summary>
        public static readonly double[] LastSteps = new double[4];
        /// <summary>No frame gives more than about this to crashes, however many cars met in it (ms): the next step waits for
        /// the next frame. (One step is at most a few tenths.)</summary>
        public static double FrameMs = 0.45;
        /// <summary>...of a frame at 120 a second. A slower one has as much more room, up to twice at 60 (12-29: on a 60 frames screen the hand-over
        /// alone was five frames, 80 ms of the time from the blow to the bent car).</summary>
        internal static double Room => FrameMs * (Time.unscaledDeltaTime < Slow ? Mathf.Clamp(Time.unscaledDeltaTime * 120f, 1f, 2f) : 8f);
        /// <summary>From here a frame is so long that the steps of a shape are not seen in it, but every frame more is (12-29: on a full machine a shape that
        /// took one second to bend was on the car after seven, a frame for each step): 3.6 ms at most in a frame of 60 or more.</summary>
        const float Slow = 0.06f;
        /// <summary>So many points at a time (about 1 MB).</summary>
        const int Lot = 16384;
        /// <summary>A press that goes on changes the shape with every step of the physics: one body takes a new one this often (s).</summary>
        const float Apart = 0.05f;
        public static int Sends;
        /// <summary>"0.10 + 0.21 + 0.12 + 0.01" (the benches).</summary>
        public static string Steps => string.Join(" + ", System.Array.ConvertAll(LastSteps, x => x.ToString("0.00")));
        public CrashSource Source => src;
        public CrashWork Work => work;
        public bool Showing => showing;

        static readonly List<CrashBody> live = new List<CrashBody>();
        static readonly List<CrashBody> known = new List<CrashBody>();      // (every body ever asked to bend; `live` has it only once its first shape is on)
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
        /// <paramref name="def"/>: the shell (its panels follow, CarParts.Struck); <paramref name="part"/>: this filter
        /// draws one panel of it, not the body.
        public static bool Apply(MeshFilter f, Matrix4x4 meshToBox, List<Dent> dents, bool mine = false, bool now = false,
                                 CarModelDef def = null, bool part = false)
        {
            CrashCost.In("dents given");
            try { return Give(f, meshToBox, SidesBend ? dents : NoSides(dents), mine, now, def, part); }
            finally { CrashCost.Out(); }
        }

        /// <summary>
        /// A car of this model is about: read its body once and prepare it beside the game, long before the first hit
        /// (a crash must not stop the picture). Nothing while the row is off, nothing the second time.
        /// </summary>
        public static void Warm(CarModelDef def, int rank = CrashWorker.Traffic)
        {
            int was = CrashSource.Asking; CrashSource.Asking = rank;
            try { Prepare(def, rank); }
            finally { CrashSource.Asking = was; }
        }

        static void Prepare(CarModelDef def, int rank)
        {
            if (!CrashShape.On || def == null || def.bodyMesh == null || !Application.isPlaying) return;
            var own = CrashSource.Of(def.bodyMesh, CarCovers.For(def, def.bodyMesh), false, null, def);
            if (own == null) return;
            if (rank <= CrashWorker.Grid) CrashWarm.OnTheGrid(own);
            CrashWarm.Rehearse(def);
            CrashWarm.Once();
            void Body(Mesh m, Mesh whole) { if (m != null) CrashSource.Of(m, CarCovers.For(def, m), false, whole, def); }
            Body(def.lampsUpMesh, null);
            var pd = CarParts.On ? CarParts.PartsDef(def) : null;
            if (pd == null || CarPartsStandIn.IsStandIn(pd)) return;
            Body(pd.bodyOpenMesh, def.bodyMesh); Body(pd.bodyOpenUpMesh, def.bodyMesh);
            CrashWarm.Panels(def);
            if (pd.openingParts != null) foreach (var p in pd.openingParts) CrashSource.Of(p.mesh, null, false, def.bodyMesh, def);
            if (pd.looseParts != null) foreach (var p in pd.looseParts) CrashSource.Of(p.mesh, null, false, def.bodyMesh, def);
        }

        /// <summary>For CrashWarm: a shape at once, a deeper one by the way it goes in a drive, and straight again.</summary>
        internal static void Rehearse(MeshFilter f, List<Dent> dents)
        {
            Apply(f, Matrix4x4.identity, dents, false, true);
            var d = dents[0]; d.depth += 0.05f; dents[0] = d;
            Apply(f, Matrix4x4.identity, dents);
            var c = f.GetComponent<CrashBody>();
            if (c == null) return;
            for (int i = 0; i < 6 && c.enabled; i++) { c.Update(); c.Await(); }
            MoveAt(f, dents[0].p); On(f, out _, out _); Ready(f); VersionOf(f);
            // (indices of either width: the box has the short ones, a car the long ones)
            var m = new Mesh();
            m.SetVertexBufferParams(3, layout);
            m.SetIndexBufferParams(3, IndexFormat.UInt32);
            m.SetIndexBufferData(new[] { 0, 1, 2 }, 0, 0, 3, Quiet);
            DestroyImmediate(m);
        }

        /// <summary>false: a car with nothing but blows into its doors and side panels keeps the dents of the old way. The paint draws
        /// those for the whole car or, on a bent body, not at all (PSXCarDamage.cginc): one that is also bent at an end, scraped or
        /// squeezed bends at the door too, or that hit would show as nothing. The one line to change once a dark door looks right.</summary>
        public static bool SidesBend = false;
        static readonly List<Dent> none = new List<Dent>();
        static List<Dent> NoSides(List<Dent> l)
        {
            if (l == null) return null;
            foreach (var d in l) if (d.kind != 0 || Mathf.Abs(d.d.x) <= 0.7f) return l;
            return none;
        }

        static bool Give(MeshFilter f, Matrix4x4 meshToBox, List<Dent> dents, bool mine, bool now, CarModelDef def, bool part)
        {
            if (f == null) return false;
            var c = f.GetComponent<CrashBody>();
            bool any = dents != null && dents.Count > 0;
            if (!any)
            {
                if (c != null) c.Straighten();
                return true;
            }
            var body = Wears(f);
            if (body == null || !body.isReadable || def != null && !CrashSource.Fits(def.key)) { if (c != null) c.Straighten(); return false; }
            if (c == null) { c = f.gameObject.AddComponent<CrashBody>(); c.filter = f; c.rend = f.GetComponent<Renderer>(); known.Add(c); }
            c.mine = mine;
            c.toBox = meshToBox;
            c.def = def; c.part = part;
            if (c.rest != body) { c.Drop(); c.rest = body; c.src = null; }
            c.want.Clear(); c.want.AddRange(dents);
            c.wantAny = true;
            int sig = Signature(dents);
            if (sig != c.wantSig) c.put = false;      // (a body put back to save memory stays so until it is hit again)
            c.wantSig = sig;
            if (c.put) return true;
            // (a re-fitted shell, CarBody.Apply, wears the shared mesh again)
            if (c.showing && f.sharedMesh != c.bent) c.Wear();
            if (c.doneSig == c.wantSig && c.showing && c.bentFrom == c.rest) return true;
            c.enabled = true;
            if (CrashCost.Cpu != null && c.asked == 0.0) { c.asked = Time.realtimeSinceStartupAsDouble; c.askedFrame = Time.frameCount; }
            if (now) c.Finish(true); else c.Step();
            return true;
        }

        /// <summary>The model mesh this filter wears, or is about to (a swap under way, <see cref="Swap"/>).</summary>
        public static Mesh Wears(MeshFilter f)
        {
            if (f == null) return null;
            var m = f.sharedMesh;
            if (restOf.Count == 0 || m == null || !restOf.TryGetValue(m, out var r)) return m;
            var c = f.GetComponent<CrashBody>();
            return c != null && c.showing && c.bent == m ? c.rest : r;
        }

        /// <summary>Another body of the same shell on this filter (pop-up lamps up or down, a part open or shut), its
        /// clear covers with it. A bent car keeps its old shape in view until the other body is bent as well (a
        /// worker, a few frames); <paramref name="now"/>: done when it returns.</summary>
        public static void Swap(MeshFilter f, Mesh to, CarModelDef def, bool now = false)
        {
            if (f == null || to == null || Wears(f) == to) return;
            var c = restOf.Count > 0 ? f.GetComponent<CrashBody>() : null;
            if (c != null && c.showing && c.wantAny && to.isReadable)
            {
                // (a shape under way for the other body is not waited for: the pop-up lamps of a car go down in the middle of
                // its crash, and that stopped the picture for 35 ms. Without a source it is dropped when it is done, Hand.)
                if (c.job != 1) { c.job = 0; c.stage = 0; }
                CrashCost.In("another body");
                try
                {
                    c.rest = to; c.src = null; c.doneSig = 0; c.def = def; c.enabled = true;
                    if (now) c.Finish(true); else c.Step();
                }
                finally { CrashCost.Out(); }
                return;
            }
            f.sharedMesh = to;
            CarCovers.Dress(f, def);
        }

        /// <summary>A model is cut another way from now on (LAB "tailtear"): every car that wears dents takes them anew, from that cut.</summary>
        public static void Recut()
        {
            foreach (var c in known.ToArray())
            {
                if (c == null || c.rest == null) continue;
                c.Await();
                c.job = 0; c.stage = 0; c.src = null;
                if (!c.part) { c.bentFrom = null; c.nextFrom = c.coverNextFrom = null; Kill(ref c.next); Kill(ref c.coverNext); }      // (more points or fewer: a mesh of its own)
                if (!c.wantAny || c.put) continue;
                c.doneSig = 0; c.again = 0f; c.enabled = true;
            }
        }

        /// <summary>For a bench's report: what this body is doing and which dents it wears.</summary>
        public static string Tell(MeshFilter f)
        {
            if (f == null) return "THE CAR IS GONE";
            var c = f.GetComponent<CrashBody>();
            if (c == null) return "never bent";
            string s = $"showing {c.showing}, on {c.enabled}, wants {c.wantAny}, job {c.job}.{c.stage}, shape {(c.doneSig == c.wantSig ? "as wanted" : "older")}, put {c.put}, source {(c.src == null ? "none" : c.src.ready ? "ready" : c.src.failed ?? "not ready")}, dents";
            foreach (var d in c.want) s += $" [{d.kind}: {d.depth:0.00} m at ({d.p.x:0.00},{d.p.y:0.00},{d.p.z:0.00}) {d.a:0.00}x{d.b:0.00}]";
            return s;
        }

        int version;
        static int versions;
        /// <summary>Changes with every new shape of this body; 0 = straight.</summary>
        public static int VersionOf(MeshFilter f)
        {
            var c = f != null && live.Count > 0 ? f.GetComponent<CrashBody>() : null;
            return c != null && c.showing ? c.version : 0;
        }

        /// <summary>How far the metal at a point of the resting mesh went (mesh frame).</summary>
        public static Vector3 MoveAt(MeshFilter f, Vector3 p)
        {
            var c = f != null && live.Count > 0 ? f.GetComponent<CrashBody>() : null;
            if (c == null || !c.showing || c.src == null || c.job == 1) return Vector3.zero;
            return c.work.Move(c.src.Near(p));
        }

        /// <summary>The dents this body wears now, and its frame (null: none).</summary>
        public static List<Dent> On(MeshFilter f, out Matrix4x4 toBox, out bool mine)
        {
            var c = f != null && live.Count > 0 ? f.GetComponent<CrashBody>() : null;
            toBox = c != null ? c.toBox : Matrix4x4.identity; mine = c != null && c.mine;
            return c != null && c.wantAny && !c.put ? c.want : null;
        }

        /// <summary>This filter shows the dents it was last given (or has none to wait for).</summary>
        public static bool Ready(MeshFilter f)
        {
            var c = f != null ? f.GetComponent<CrashBody>() : null;
            return c == null || !c.wantAny || c.put || c.showing && c.doneSig == c.wantSig && c.job == 0 || !c.enabled;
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

        void Update()
        {
            CrashCost.In(job == 2 ? stage == 0 ? "mesh" : stage == 1 ? "points sent" : stage == 2 ? "put on" : "what follows" : job == 1 ? "beside the worker" : "start");
            try { Step(); }
            finally { CrashCost.Out(); }
        }

        double asked; int askedFrame;      // for a bench: when the shape under way was asked for (0: none)

        void Step()
        {
            CrashWorker.Look();
            if (job == 1)
            {
                Shell();      // (beside the worker: it is there when the shape is)
                return;
            }
            if (!wantAny || put) { job = 0; stage = 0; enabled = false; return; }
            while (job == 2)
            {
                if (CrashCost.Spent > Room) return;
                Hand();
            }
            if (doneSig == wantSig) { enabled = false; return; }
            if (CrashCost.Spent > Room || showing && Time.unscaledTime < again) return;
            var whole = Whole(false);
            if (src == null) src = CrashSource.Of(rest, CoverMesh(), false, whole != null ? def.bodyMesh : null, def);
            if (src == null) { enabled = false; return; }
            if (src.failed != null) { enabled = false; return; }
            if (!src.ready || whole != null && !whole.ready) return;
            Begin();
            var s = src; var m = toBox; var d = sent;
            CrashWorker.Do(() =>
            {
                CrashCost.Began = System.Diagnostics.Stopwatch.GetTimestamp();
                try { work.Run(s, m, d, whole); CrashCost.Bent = System.Diagnostics.Stopwatch.GetTimestamp(); job = 2; }
                catch (System.Exception e) { Debug.LogWarning("[CrashBody] " + e); job = 3; }
            });
        }

        /// <summary>The main thread stands still until the worker is done: only where the caller needs the shape at once
        /// (a menu's picture), or the car goes away. Counted (<see cref="CrashCost.Waited"/>).</summary>
        void Await()
        {
            if (job != 1) return;
            var sw = System.Diagnostics.Stopwatch.StartNew();
            CrashWorker.Hurry(true);
            while (job == 1) System.Threading.Thread.Sleep(0);
            CrashWorker.Hurry(false);
            CrashCost.Wait(sw.Elapsed.TotalMilliseconds);
        }

        void Begin()
        {
            sent = want.ToArray();
            doneSig = wantSig;
            Riders();
            work.wheels = WheelsOf(def, toBox);
            work.rolls = CrashShape.Front && CrashWheels.For(filter) != null;
            job = 1;
        }

        /// <summary>The four wheels where the model was drawn round them, in the box frame (a car fitted to its spec carries
        /// them along).</summary>
        static CrashWork.Wheel[] WheelsOf(CarModelDef def, Matrix4x4 toBox)
        {
            if (def == null || def.wheelRadius <= 0f) return System.Array.Empty<CrashWork.Wheel>();
            var w = new CrashWork.Wheel[4];
            var back = Quaternion.Inverse(Quaternion.Euler(0f, def.bodyYaw, 0f));
            float wide = def.wheelMesh != null ? def.wheelMesh.bounds.extents.x * def.wheelMeshScale : 0.1f;
            for (int i = 0; i < 4; i++)
            {
                bool rear = i > 1;
                float t = (rear && def.trackRear > 0f ? def.trackRear : def.trackWidth) * 0.5f;
                Vector3 hub = new Vector3(i % 2 == 0 ? -t : t, def.wheelRadius - def.bodyYOffset, (rear ? -0.5f : 0.5f) * def.wheelbase - def.bodyZOffset);
                w[i].c = toBox.MultiplyPoint3x4(back * hub);
                w[i].r = rear && def.tyreRadiusRear > 0f ? Mathf.Max(def.wheelRadius, def.tyreRadiusRear * def.wheelMeshScale) : def.wheelRadius;
                w[i].half = Mathf.Clamp(rear && def.tyreWidthRear > 0f ? def.tyreWidthRear * 0.5f : wide, 0.07f, 0.18f);
            }
            return w;
        }

        void Finish(bool all)
        {
            Await();
            job = 0;
            var whole = Whole(true);
            src = CrashSource.Of(rest, CoverMesh(), true, whole != null ? def.bodyMesh : null, def);
            if (src == null || !src.ready) { enabled = false; return; }
            Begin();
            work.Run(src, toBox, sent, whole);
            job = 2; stage = 0;
            while (job == 2) Hand();
            enabled = false;
        }

        /// <summary>The closed body this mesh is a piece of (null: it is the whole car).</summary>
        CrashSource Whole(bool now)
        {
            if (def == null || def.bodyMesh == null || rest == def.bodyMesh || !part && !def.IsOpenBody(rest)) return null;
            return CrashSource.Of(def.bodyMesh, CarCovers.For(def, def.bodyMesh), now, null, def);
        }

        Mesh CoverMesh()
        {
            // (a swap under way: the covers of the body to come)
            if (bent != null && bentFrom != rest && !part) return coverRest = CarCovers.For(def, rest);
            var t = filter.transform.Find(CarCovers.ChildName);
            coverF = t != null ? t.GetComponent<MeshFilter>() : null;
            coverRest = coverF != null ? Rest(coverF.sharedMesh) : null;
            return coverRest;
        }

        const MeshUpdateFlags Quiet = MeshUpdateFlags.DontValidateIndices | MeshUpdateFlags.DontRecalculateBounds |
                                      MeshUpdateFlags.DontNotifyMeshUsers | MeshUpdateFlags.DontResetBoneBounds;

        /// <summary>The mesh a shape goes into: its triangles are known before its points are.</summary>
        void Shell()
        {
            if (src == null || !src.ready || next != null && nextFrom == rest) return;
            var sw = System.Diagnostics.Stopwatch.StartNew();
            double T() => sw.Elapsed.TotalMilliseconds;
            Kill(ref next);
            double t1 = T();
            int vc = src.VertexCount, n = src.tris.Length;
            var b = src.bounds; b.Expand(0.25f);
            next = new Mesh { name = rest.name + "_bent", hideFlags = HideFlags.DontSave };
            nextFrom = rest;
            double t2 = T();
            next.SetVertexBufferParams(vc, layout);
            double t3 = T();
            if (src.tris16 != null) { next.SetIndexBufferParams(n, IndexFormat.UInt16); next.SetIndexBufferData(src.tris16, 0, 0, n, Quiet); }
            else { next.SetIndexBufferParams(n, IndexFormat.UInt32); next.SetIndexBufferData(src.tris, 0, 0, n, Quiet); }
            next.subMeshCount = src.subStart.Length;
            for (int i = 0; i < src.subStart.Length; i++)
                next.SetSubMesh(i, new SubMeshDescriptor(src.subStart[i], src.subCount[i]) { firstVertex = 0, vertexCount = vc, bounds = b }, Quiet);
            next.bounds = b;
            LastSteps[0] = T();
            if (CrashCost.Cpu != null) CrashCost.Part = $"{rest.name}, {vc} points, {n / 3} triangles: old one away {t1:0.00}, new {t2 - t1:0.00}, room for the points {t3 - t2:0.00}, triangles {T() - t3:0.00}";
        }

        /// <summary>One step of handing a finished shape to the car (job 2; 0 when it is done): a crash must not stop the
        /// picture, so <see cref="Step"/> takes as many a frame as <see cref="FrameMs"/> has room for. Nothing of it is seen
        /// before the third step puts it on.</summary>
        void Hand()
        {
            if (filter == null || src == null) { job = 0; stage = 0; return; }
            var sw = System.Diagnostics.Stopwatch.StartNew();
            if (stage == 0)
            {
                LastSendMs = LastSteps[1] = 0;
                stage = 1; gone = 0;
                if (next == null || nextFrom != rest) { Shell(); LastSendMs = LastSteps[0]; return; }
            }
            if (stage == 1)
            {
                int n = Mathf.Min(Lot, work.verts.Length - gone);
                next.SetVertexBufferData(work.verts, gone, gone, n, 0, Quiet);
                gone += n;
                if (gone >= work.verts.Length) stage = 2;
                LastSteps[1] += sw.Elapsed.TotalMilliseconds;
            }
            else if (stage == 2 && Covers()) LastSteps[1] += sw.Elapsed.TotalMilliseconds;
            else if (stage == 2)
            {
                bool other = bentFrom != rest;
                Mesh was = bent, wasCover = null;
                if (other) { wasCover = coverBent; coverBent = null; }
                bent = next; next = null; nextFrom = null; bentFrom = rest;
                restOf[bent] = rest;
                if (!live.Contains(this)) live.Add(this);
                if (other && was != null)
                {
                    // the other body of the shell, and its own covers
                    filter.sharedMesh = bent;
                    CarCovers.Dress(filter, def);
                    CoverMesh();
                }
                if (work.cover != null && coverF != null && coverRest != null && coverRest == src.coverRest)
                {
                    if (coverBent == null)
                    {
                        if (coverNext == null || coverNextFrom != coverRest) CoverCopy();
                        coverBent = coverNext; coverNext = coverNextFrom = null;
                        restOf[coverBent] = coverRest;
                    }
                    coverBent.SetVertices(work.cover);
                }
                Wear();
                if (asked != 0.0)
                {
                    if (CrashCost.Shown.Count < 40) CrashCost.Shown.Add($"{rest.name} {(Time.realtimeSinceStartupAsDouble - asked) * 1000.0:0} ms, {Time.frameCount - askedFrame} frames (the work {work.ms:0})");
                    asked = 0.0;
                }
                if (other) Kill(ref was); else { next = was; nextFrom = rest; }      // (the next dent goes into the one it wore)
                Kill(ref wasCover);
                Ride();
                if (!part) CrashWheels.Put(filter, work.shoved);
                stage = 3;
                LastSteps[2] = sw.Elapsed.TotalMilliseconds;
            }
            else
            {
                job = 0; stage = 0; again = Time.unscaledTime + Apart;
                LastJobMs = work.ms; LastPrepMs = src.prepMs; LastReadMs = src.readMs;
                Sends++;
                Limit();
                if (!part && def != null) CarParts.Struck(filter, def, work.fields, toBox);
                LastSteps[3] = sw.Elapsed.TotalMilliseconds;
            }
            LastSendMs += sw.Elapsed.TotalMilliseconds;
        }

        /// <summary>The first dent's copy of the clear covers over the lamps, in a step of its own: with the shape put on in the
        /// same step it was the longest one of all (1.8 ms once, 12-25). False: there is nothing to make.</summary>
        bool Covers()
        {
            if (work.cover == null || coverF == null || coverRest == null || coverRest != src.coverRest) return false;
            if (coverNext != null && coverNextFrom == coverRest || coverBent != null && bentFrom == rest) return false;
            CoverCopy();
            return true;
        }

        /// <summary>The covers over this body as it is now: the bent ones, where it wears a shape made with these.</summary>
        internal static Mesh CoverFor(MeshFilter f, Mesh asMade)
        {
            var c = f != null && live.Count > 0 ? f.GetComponent<CrashBody>() : null;
            return c != null && c.showing && c.coverBent != null && f.sharedMesh == c.bent ? c.coverBent : asMade;      // (a swap under way: the old shape is still in view, and its covers with it)
        }

        void CoverCopy()
        {
            Kill(ref coverNext);
            coverNext = Instantiate(coverRest);
            coverNext.name = coverRest.name + "_bent";
            coverNext.hideFlags = HideFlags.DontSave;
            coverNextFrom = coverRest;
        }

        void Wear()
        {
            showing = true;
            version = ++versions;
            filter.sharedMesh = bent;
            if (coverBent != null && coverF != null) coverF.sharedMesh = coverBent;
            Mark(1f);
        }

        static readonly int RubId = Shader.PropertyToID("_PSXDentRub");
        /// <summary>The paint or dust the scuffs took from what was hit: of a scrape first, else of the deepest dent.</summary>
        static Color RubOf(List<Dent> l)
        {
            int c = 0; float best = -1f;
            foreach (var d in l)
            {
                if (d.tint == 0) continue;
                float v = d.depth + (d.kind == CrashShape.Groove ? 1f : 0f);
                if (v > best) { best = v; c = d.tint; }
            }
            return c == 0 ? Color.clear : new Color(((c >> 16) & 255) / 255f, ((c >> 8) & 255) / 255f, (c & 255) / 255f, 1f);
        }

        void Mark(float on)
        {
            if (rend == null) return;
            if (block == null) block = new MaterialPropertyBlock();
            rend.GetPropertyBlock(block);
            block.SetFloat(DentOnId, on);
            block.SetColor(RubId, RubOf(want));
            rend.SetPropertyBlock(block);
            DamageLook.BlockVersion++;
        }

        /// <summary>The shared mesh again.</summary>
        void Straighten()
        {
            wantAny = false; wantSig = 0;
            if (!showing) return;
            Await();
            job = 0; stage = 0; doneSig = 0;
            bool swapping = bentFrom != rest;
            Unwear();
            Drop();
            if (swapping) CarCovers.Dress(filter, def);
            enabled = false;
            if (!part && def != null) CarParts.Struck(filter, def, null, toBox);
        }

        void Unwear()
        {
            showing = false;
            if (filter != null && bent != null && filter.sharedMesh == bent) filter.sharedMesh = rest;
            if (coverF != null && coverBent != null && coverF.sharedMesh == coverBent) coverF.sharedMesh = coverRest;
            Mark(0f);
            if (!part) CrashWheels.Put(filter, null);
            for (int i = 0; i < riders.Count; i++) riders[i].Back();
            riders.Clear();
            work.ridePoint = System.Array.Empty<Vector3>();
        }

        void Drop()
        {
            showing = false; doneSig = 0; bentFrom = null; nextFrom = null;
            if (job != 1) { job = 0; stage = 0; }
            live.Remove(this);
            Kill(ref bent); Kill(ref next); Kill(ref coverBent); Kill(ref coverNext); coverNextFrom = null;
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
            // (a worker still at it is not waited for: it has arrays only, and nobody reads them any more)
            known.Remove(this);
            Drop();
        }

        /// <summary>Only so many at once: the farthest of the others goes back to its undented shape (until it is hit again).</summary>
        static void Limit()
        {
            int n = 0;
            foreach (var c in live) if (c != null && !c.mine && !c.part) n++;
            if (n <= MaxOthers) return;
            var cam = Camera.main;
            Vector3 eye = cam != null ? cam.transform.position : Vector3.zero;
            CrashBody far = null; float fd = -1f;
            foreach (var c in live)
            {
                if (c == null || c.mine || c.part || !c.showing) continue;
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
            public Vector3 pos, at;        // at rest; and on the bent skin (turn), once a shape is on
            public Quaternion rot, turn;
            public bool bent;
            public CarEngineBay bay;       // the bay's radiator: goes along as the bay says, asked at its front face (null: a quad on the skin)
            public int plate;              // 1: the number plate, 2: its frame and its lamp's light, that go with it
            public int piece = -1;         // -1: the radiator's stack; else that piece of the bay's kit
            public Vector3 Asked => bay == null ? pos : piece < 0 ? bay.FrontFace : piece < bay.KitCount ? bay.KitFace(piece) : bay.FrontFace;
            public void Back() { if (piece >= 0) { if (bay != null && piece < bay.KitCount) { bay.KitPressed(piece, Vector3.zero); bay.KitDone(); } return; } if (t != null) { t.localPosition = pos; t.localRotation = rot; if (bay != null) t.localScale = Vector3.one; } }
        }
        readonly List<Rider> riders = new List<Rider>();
        static readonly List<Transform> found = new List<Transform>(), foundPlate = new List<Transform>();

        /// <summary>Where this quad sits on the undented skin (untouched when it does not ride on this body).</summary>
        public static void RestOf(MeshFilter f, Transform t, ref Vector3 pos, ref Quaternion rot)
        {
            var c = f != null ? f.GetComponent<CrashBody>() : null;
            if (c == null) return;
            foreach (var r in c.riders) if (r.t == t) { pos = r.pos; rot = r.rot; }
        }

        /// <summary>Where a quad that rests at (<paramref name="pos"/>, <paramref name="rot"/>) stands on the bent skin (untouched while the
        /// body is straight or it does not ride). A menu seats its plate before every picture, and asks here first.</summary>
        public static void BentOf(MeshFilter f, Transform t, ref Vector3 pos, ref Quaternion rot)
        {
            var c = f != null && live.Count > 0 ? f.GetComponent<CrashBody>() : null;
            if (c == null || !c.showing) return;
            foreach (var r in c.riders) if (r.t == t && r.bent) { pos = r.at; rot = r.turn; return; }
        }

        /// <summary>This quad goes with a panel that came loose: where it stands now is no longer the body's business.</summary>
        public static bool Release(MeshFilter f, Transform t)
        {
            var c = f != null ? f.GetComponent<CrashBody>() : null;
            if (c == null) return false;
            for (int i = 0; i < c.riders.Count; i++)
                if (c.riders[i].t == t)
                {
                    c.riders.RemoveAt(i);
                    c.work.ridePoint = System.Array.Empty<Vector3>(); c.work.rideMove = System.Array.Empty<Vector3>();
                    c.work.rideNear = System.Array.Empty<int>();
                    c.RidePoints();
                    return true;
                }
            return false;
        }

        void Riders()
        {
            if (part) return;
            Radiator();
            foreach (var r in riders) if (r.bay is null) return;
            var lights = GetComponentInParent<ISkinRiders>(true);
            if (lights == null) return;
            found.Clear(); foundPlate.Clear();
            lights.OnTheSkin(found); lights.PlateOnTheSkin(foundPlate);
            var face = lights.PlateFace;
            foreach (var t in found) if (t != null && t.GetComponentInParent<CarParts.Taken>(true) == null) riders.Add(new Rider { t = t, pos = t.localPosition, rot = t.localRotation, plate = t == face ? 1 : foundPlate.Contains(t) ? 2 : 0 });
            work.rideNear = System.Array.Empty<int>();      // (as many as before, in other places: the skin under each is looked up again)
            RidePoints();
        }

        /// <summary>The bay's own radiator (CarEngineBay) stood where it was while the nose went past it: a black slab in front of
        /// the bent car (the first pictures from the engine, 12-25). It goes back with what stands round it.</summary>
        void Radiator()
        {
            var bay = GetComponent<CarEngineBay>();
            var front = bay != null ? bay.Front : null;
            int at = riders.FindIndex(r => !(r.bay is null)), pieces = 0;
            foreach (var r in riders) if (r.piece >= 0) pieces++;
            if (at < 0 ? front == null : riders[at].t == front && pieces == bay.KitCount) return;
            riders.RemoveAll(r => !(r.bay is null));
            if (front != null)
            {
                riders.Add(new Rider { t = front, pos = bay.FrontSeat, rot = Quaternion.identity, bay = bay });
                for (int i = 0; i < bay.KitCount; i++) riders.Add(new Rider { t = front, pos = bay.FrontSeat, rot = Quaternion.identity, bay = bay, piece = i });
            }
            RidePoints();
            work.rideNear = System.Array.Empty<int>();
        }

        /// <summary>A bay was put together after its car was hit (the engine loads in the background): once more, with it.</summary>
        internal static void BayPlaced(MeshFilter f)
        {
            var c = f != null && live.Count > 0 ? f.GetComponent<CrashBody>() : null;
            if (c != null && c.wantAny && !c.part) { c.doneSig = 0; c.enabled = true; }
        }

        void RidePoints()
        {
            var ft = filter.transform;
            var p = new Vector3[riders.Count];
            for (int i = 0; i < p.Length; i++)
            {
                var par = riders[i].t.parent;
                p[i] = ft.InverseTransformPoint(par != null ? par.TransformPoint(riders[i].Asked) : riders[i].Asked);
            }
            work.ridePoint = p; work.rideBody = new bool[p.Length]; for (int i = 0; i < p.Length; i++) work.rideBody[i] = !(riders[i].bay is null);
            work.plate = riders.FindIndex(r => r.plate == 1); work.rideWith = new bool[p.Length];
            for (int i = 0; i < p.Length; i++) work.rideWith[i] = riders[i].plate == 2;
            if (work.plate >= 0)
            {
                var r = riders[work.plate]; var par = r.t.parent;
                Vector3 back = r.rot * Vector3.back;
                work.plateOut = ft.InverseTransformDirection(par != null ? par.TransformDirection(back) : back).normalized;
                work.plateSize = new Vector2(r.t.localScale.x, r.t.localScale.y) * 0.5f;
            }
        }

        void Ride()
        {
            if (work.rideMove.Length != riders.Count) return;
            var ft = filter.transform;
            for (int i = 0; i < riders.Count; i++)
            {
                var r = riders[i];
                if (r.t == null || r.t.parent == null) continue;
                if (r.piece >= 0) { if (r.bay != null && r.piece < r.bay.KitCount) { r.bay.KitPressed(r.piece, r.t.parent.InverseTransformVector(ft.TransformVector(work.rideMove[i]))); if (i + 1 == riders.Count || riders[i + 1].piece < 0) r.bay.KitDone(); } continue; }
                if (r.bay != null) { r.bay.Pressed(r.t.parent.InverseTransformVector(ft.TransformVector(work.rideMove[i])), r.t); continue; }
                if (r.t.parent == ft) { r.at = r.pos + work.rideMove[i]; r.turn = work.rideTurn[i] * r.rot; }
                else
                {
                    var par = r.t.parent;
                    r.at = r.pos + par.InverseTransformVector(ft.TransformVector(work.rideMove[i]));
                    Quaternion q = Quaternion.Inverse(par.rotation) * ft.rotation;
                    r.turn = q * work.rideTurn[i] * Quaternion.Inverse(q) * r.rot;
                }
                r.bent = true;
                r.t.localPosition = r.at; r.t.localRotation = r.turn;
            }
        }

        /// <summary>CarLights has just placed its lamps and plate on the authored skin again (or a menu's turntable the plate of
        /// another shell): that is their rest.</summary>
        internal static void LampsPlaced(ISkinRiders lights)
        {
            // (12-25, REVIEW, the second drive of a bent car: its number plate was gone. The first shape is begun in the scene's first
            // Update, on the lamps of the car the scene was saved with; his car's own are placed in the LateUpdate after it. That was
            // asked of `live` only, where a body stands once its first shape is ON: the shape put plate and tail lamps back where the
            // other car had them, at the nose of every body that is drawn turned round.)
            if (known.Count == 0 || lights == null) return;
            foreach (var c in known)
                if (c != null && !c.part && c.filter != null && c.GetComponentInParent<ISkinRiders>(true) == lights)
                {
                    c.riders.Clear();
                    if (c.job != 0)
                    {
                        // (the shape under way knows the old riders: once more after it, or lamps and plate stay on the unbent skin)
                        if (c.wantAny) { c.doneSig = 0; c.enabled = true; }
                        return;
                    }
                    if (!c.showing) return;
                    c.Riders();
                    c.work.rideNear = System.Array.Empty<int>();
                    if (c.wantAny) { c.doneSig = 0; c.enabled = true; }
                    return;
                }
        }
    }
}
