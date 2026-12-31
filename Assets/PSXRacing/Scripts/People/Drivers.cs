using System.Collections.Generic;
using PSXRacing.LifeSim;
using PSXRacing.OnFoot;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace PSXRacing.People
{
    /// <summary>
    /// DRIVERS IN THE CARS (owner, 2026-12-30: "driving cars (not traffic)"). The player's figure in the player's car, one figure for good in every
    /// rival's, seen from outside through the panes: seated, hands on the wheel up to a quarter turn, eyes into the corner. Traffic, parked cars,
    /// the garage and the car he is not sitting in stay empty; so does every shell without a trusted glass mask (<see cref="Masked"/>).
    ///
    /// HOW. The panes of a shell are opaque paint. As for a broken pane (DamageCabin.cs) a companion of the body marks their pixels in the stencil,
    /// nothing more; driver, seats and wheel (one mesh) are drawn on that mark with a depth laid just before the pane, by PSX/BehindGlass, which adds their
    /// light to the pane as it stands, so that a reflection covers them as it covers all else; then the panes get their depth back, for the smoke before them: four drawings a car. In a pane that is broken the cockpit is drawn already: there he covers, inside it. Behind
    /// a door that is open, hangs or is gone he is drawn plainly, before the panes are marked. A shut door that is a panel of its own (CarParts)
    /// is marked like the body.
    /// Placed by the cockpit view's own fit (CockpitInterior.FitFor + Fit3), so he sits where the player's eye would.
    ///
    /// COST. Nothing while the LAB row "drivers" is off. On: the nearest <see cref="MostSeats"/> cars while their panes are more than a few pixels high
    /// (<see cref="ReachM"/> with an ordinary lens) and never past <see cref="MostM"/>; his light fades out before, the pane stays; none in mirrors and
    /// in the paint's own pictures; no shadows; out of sight nothing is posed.
    /// </summary>
    [DefaultExecutionOrder(1002)]
    public sealed partial class Drivers : MonoBehaviour
    {
        public static bool On { get; set; } = System.Environment.GetEnvironmentVariable("PSX_DRIVERS") is string v ? v == "1" : PlatformProfile.PC;
        /// <summary>How much of him comes through a pane.</summary>
        public static float Through = 0.95f;
        /// <summary>TOOLS: he sits there on foot too (an open door beside him).</summary>
        public static bool AlwaysIn;
        /// <summary>TOOLS: they sit there and nobody draws them (what a picture takes with and without them, one after the other).</summary>
        public static bool Unseen;
        /// <summary>TOOLS: 0 all of it, 1 the panes' passes alone, 2 he and his seats alone.</summary>
        public static int Part;
        public const float ReachM = 42f, FadeM = 30f, MostM = 60f, LensTan = 0.55f;
        public const int MostSeats = 8, StencilBit = 16;
        /// <summary>The kit's loop of a seated body: not time but the wheel, from HandDeg one way to the other.</summary>
        public const int SeatKind = 4;
        public const float HandDeg = 60f, HandStep = 15f;
        const int QOpen = 2000, QMark = 2001, QDepth = 2004, QAdd = 2005, QBack = 2006;

        static Drivers me;
        static readonly List<Seat> seats = new List<Seat>();
        public static IReadOnlyList<Seat> Seats => seats;
        SceneHandle seen; int wait;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Fresh() { me = null; seats.Clear(); foreach (var m in mats.Values) if (m != null) DestroyImmediate(m); mats.Clear(); foreach (var m in wholes.Values) if (m != null) DestroyImmediate(m); wholes.Clear(); chairs = rim = null; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (me != null) return;
            var go = new GameObject("Drivers") { hideFlags = HideFlags.DontSave }; DontDestroyOnLoad(go); me = go.AddComponent<Drivers>();
        }

        void OnEnable() { RenderPipelineManager.beginCameraRendering += Camera_; }
        void OnDisable() { RenderPipelineManager.beginCameraRendering -= Camera_; Empty(); }
        static void Empty() { foreach (var s in seats) s.Leave(); seats.Clear(); }

        void Update()
        {
            if (!On) { if (seats.Count > 0) Empty(); return; }
            var h = SceneManager.GetActiveScene().handle; if (h != seen) { seen = h; Empty(); wait = 6; }
            if (wait-- > 0) return;
            wait = 0; if (Time.frameCount % 15 == 0) Who();
            // (a figure is read from disk once: one a frame, on the grid)
            // (a person the player made comes in the background: the others sit down meanwhile)
            foreach (var s in seats) if (!s.Sits) { if (!CockpitModel.Ready) CockpitModel.Request(); else if (s.id == Wear.Id && !Wear.Come()) continue; else s.Sit(); break; }
        }

        void LateUpdate() { if (On) Step(Time.deltaTime); }

        /// <summary>Everybody's frame: with the body, hands and head. Public for the picture tools (no frames there).</summary>
        public static void Step(float dt) { foreach (var s in seats) s.Tick(dt); }

        // ---- who -------------------------------------------------------------------------------------------------------------------------
        static readonly List<CarController> cars = new List<CarController>();
        /// <summary>Who sits where now: the field of the race, or the player's car alone on the open road.</summary>
        public static void Who()
        {
            cars.Clear(); var race = RaceManager.Instance; if (race == null || !PeopleKit.Ready) { Empty(); return; }
            if (race.playerCar != null) cars.Add(race.playerCar);
            foreach (var c in race.allCars) if (c != null && !cars.Contains(c)) cars.Add(c);
            for (int i = seats.Count - 1; i >= 0; i--) if (seats[i].car == null || !cars.Contains(seats[i].car) || !May(seats[i].car, race)) { seats[i].Leave(); seats.RemoveAt(i); }
            // (told apart for good by who they are, so the whole field is dealt every time, whoever is near)
            int mine = LifeSimManager.State != null && LifeSimManager.State.person != null ? LifeSimManager.State.person.Figure : PersonLook.Default;
            var taken = new HashSet<int> { mine };
            foreach (var c in cars)
            {
                int id = c == race.playerCar ? mine : FigureFor(NameOf(c, race), taken); taken.Add(id);
                if (seats.Count >= MostSeats || !May(c, race) || seats.Exists(s => s.car == c)) continue;
                var b = c.GetComponentInChildren<CarBody>(); if (b != null && Masked(b)) seats.Add(new Seat(c, b, id));
            }
        }

        /// <summary>TOOLS: this figure into this car now, whoever the race says (edit mode has no race).</summary>
        public static Seat Put(CarController c, int id)
        {
            var b = c.GetComponentInChildren<CarBody>(); if (b == null || !Masked(b)) return null; if (!CockpitModel.Ready) CockpitModel.Request(); if (!CockpitModel.Ready) return null;
            seats.RemoveAll(s => { if (s.car != c) return false; s.Leave(); return true; }); var n = new Seat(c, b, id); seats.Add(n); n.Sit(); return n;
        }
        /// <summary>The cabin that is drawn behind a broken pane stands where he sits (DamageCabin).</summary>
        public static Vector3 ShiftOf(CarController c) { if (On && c != null) foreach (var s in seats) if (s.car == c) return s.Shift; return default; }
        /// <summary>TOOLS: everybody out.</summary>
        public static void Clear() => Empty();

        static bool May(CarController c, RaceManager race) => c.isActiveAndEnabled && (AlwaysIn || c != race.playerCar || !ForecourtMode.OnFoot);

        /// <summary>His name on the ladder when he has one, else his car and place: the same one every time.</summary>
        static string NameOf(CarController c, RaceManager race) =>
            !string.IsNullOrEmpty(RaceHandoff.RivalAlias) && cars.Count == 2 ? RaceHandoff.RivalAlias : (c.activeSpec != null ? c.activeSpec.id : "") + "/" + c.name;

        /// <summary>The figure of a name, for good; the next one when somebody in this race already looks like that.</summary>
        public static int FigureFor(string name, ICollection<int> taken)
        {
            uint h = 2166136261; foreach (char ch in name ?? "") h = (h ^ ch) * 16777619;
            var l = PeopleCast.AtTheWheel; int n = (int)(h % (uint)l.Length);
            for (int k = 0; k < l.Length; k++) { int id = l[(n + k) % l.Length]; if (taken == null || !taken.Contains(id)) return id; }
            return l[n];
        }

        /// <summary>The shell says itself which of its texels are glass (CarMatMask: 1 trusted, 0.4 lamps only, 0 none).</summary>
        public static bool Masked(CarBody b)
        {
            var m = b.bodyRenderer != null ? b.bodyRenderer.sharedMaterial : null;
            return b.Def != null && m != null && m.HasProperty(CarMatMask.OnId) && m.GetFloat(CarMatMask.OnId) > 0.5f;
        }

        // ---- per camera ------------------------------------------------------------------------------------------------------------------
        static void Camera_(ScriptableRenderContext ctx, Camera cam) => ForCamera(cam);
        /// <summary>Each seat shown to this camera or not (public for the picture tools).</summary>
        public static void ForCamera(Camera cam)
        {
            if (seats.Count == 0 || cam == null || SpeedBlur.DrawsHudOnly(cam)) return;
            // (the player's own eye and a replay's: not the mirrors, not the pictures the paint reflects)
            bool can = !Unseen && (cam.cameraType == CameraType.Game || cam.cameraType == CameraType.SceneView) && DamageCabin.HasStencil(cam) && (!Application.isPlaying || cam.targetTexture == null || cam.CompareTag("MainCamera"));
            Vector3 eye = cam.transform.position; float lens = Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad) / LensTan;
            foreach (var s in seats) s.For(eye, can, lens);
            // one car after another, the farthest first, each from its mark to its mended depth: two panes behind each other on the screen
            // never see the other's marks (the order goes before the queue in the opaque pass)
            foreach (var s in seats) { int k = 1; foreach (var o in seats) if (o.Far > s.Far) k++; s.Order(k); }
        }

        // ---- the things he sits among ----------------------------------------------------------------------------------------------------
        static readonly Dictionary<(Texture, int), Material> mats = new Dictionary<(Texture, int), Material>();
        static Mesh chairs, rim;

        /// <summary>what 0: depth alone, 1: through the glass, 2: covering, where the pane is broken, 3: covering, through an open door.</summary>
        static Material Mat(Texture t, int what)
        {
            if (mats.TryGetValue((t, what), out var m) && m != null) return m;
            var sh = Shader.Find("PSX/BehindGlass"); if (sh == null) return null;
            m = new Material(sh) { name = "Behind glass " + what, hideFlags = HideFlags.DontSave, mainTexture = t }; m.SetFloat("_Through", Through);
            int bit = what == 3 ? 0 : what == 2 ? DamageCabin.StencilBit : StencilBit; m.SetFloat("_PSXStRef", bit); m.SetFloat("_PSXStRead", bit);
            m.SetFloat("_PSXZWrite", what == 1 ? 0f : 1f); m.SetFloat("_PSXColorMask", what == 0 ? 0f : 14f); m.SetFloat("_PSXDst", what == 1 ? 1f : 0f); m.SetFloat("_PSXCovers", what >= 2 ? 1f : 0f); m.SetFloat("_LapDark", what == 3 ? 0.45f : 1f);
            m.renderQueue = what == 1 ? QAdd : what == 3 ? QOpen : QDepth; mats[(t, what)] = m; return m;
        }

        /// <summary>A figure goes (a new scene lets go of all of them): what a driver was made of with it goes along. (Its picture is taken out of memory, and a
        /// material kept from the race before went on drawing it: black, from the second race on.)</summary>
        internal static void Let(PeopleKit.Figure f)
        {
            var gone = new List<(Texture, int)>(); foreach (var k in mats.Keys) if (ReferenceEquals(k.Item1, f.color) || ReferenceEquals(k.Item1, f.sheet)) gone.Add(k);
            void Off(Object o) { if (o == null) return; if (Application.isPlaying) Destroy(o); else DestroyImmediate(o); }
            foreach (var k in gone) { Off(mats[k]); mats.Remove(k); }
            if (wholes.TryGetValue(f.id, out var m)) { Off(m); wholes.Remove(f.id); }
        }

        static Material deep; static Shader deepSh;
        /// <summary>A figure's depth alone, one material for every car.</summary>
        static Material Deep() { if (deep == null) deep = Deep(0, null); return deep; }
        /// <summary>...and with a car's paint: 1 the mark on its panes, 2 their own depth again and the mark wiped off.</summary>
        static Material Deep(int mode, Material paint)
        {
            if (deepSh == null) deepSh = Shader.Find("PSX/BehindGlassDepth"); if (deepSh == null) return null;
            var m = new Material(deepSh) { name = mode == 0 ? "Behind glass, depth" : mode == 1 ? "Pane, marked" : "Pane, mended", hideFlags = HideFlags.HideAndDontSave, renderQueue = mode == 0 ? QDepth : mode == 1 ? QMark : QBack };
            m.SetFloat("_PaneMode", mode); m.SetFloat("_PSXStRef", StencilBit); m.SetFloat("_PSXStRead", StencilBit); m.SetFloat("_PSXStWrite", mode == 0 ? 0f : StencilBit);
            m.SetFloat("_PSXStComp", (float)(mode == 1 ? CompareFunction.Always : CompareFunction.Equal)); m.SetFloat("_PSXStPass", (float)(mode == 1 ? StencilOp.Replace : mode == 2 ? StencilOp.Zero : StencilOp.Keep));
            m.SetFloat("_PSXZWrite", mode == 1 ? 0f : 1f); m.SetFloat("_PSXZTest", (float)(mode == 2 ? CompareFunction.Always : CompareFunction.LessEqual)); m.SetFloat("_PaneOffset", mode == 1 ? -1f : mode == 0 ? 16f : 0f); m.SetFloat("_PaneSlope", mode == 1 ? -1f : mode == 0 ? 0.02f : 0f);   // (another shader than the one it is compared with: a hair on the safe side. A whole pixel's slope was too much: what lay a finger behind an edge, or a neck within a collar, was added to him a second time, as a light line)
            if (paint != null) { m.SetTexture("_CarMatMask", paint.GetTexture("_CarMatMask")); Vector2 k = paint.mainTextureScale, o = paint.mainTextureOffset; m.SetVector("_PaneST", new Vector4(k.x, k.y, o.x, o.y)); }
            return m;
        }

        static void Box(List<Vector3> v, List<int> t, Vector3 mid, Vector3 size, Quaternion turn)
        {
            foreach (var n in new[] { Vector3.right, Vector3.left, Vector3.up, Vector3.down, Vector3.forward, Vector3.back })
            {
                var a = Mathf.Abs(n.y) > 0.5f ? Vector3.right : Vector3.up; var b = Vector3.Cross(n, a); int k = v.Count;
                foreach (var (p, q) in new[] { (-1f, -1f), (1f, -1f), (1f, 1f), (-1f, 1f) }) v.Add(mid + turn * Vector3.Scale(size * 0.5f, n + a * p + b * q));
                t.Add(k); t.Add(k + 1); t.Add(k + 2); t.Add(k); t.Add(k + 2); t.Add(k + 3);
            }
        }

        /// <summary>A cushion: a slab with round corners, narrower at its top; its rims are drawn in a little toward front and back.</summary>
        static void Pad(List<Vector3> v, List<int> t, Vector3 mid, float below, float above, float high, float deep, float round, Quaternion turn)
        {
            const int C = 4; var ring = new List<Vector2>();
            foreach (var (sx, sy, from) in new[] { (1f, 1f, 0f), (-1f, 1f, 90f), (-1f, -1f, 180f), (1f, -1f, 270f) })
                for (int i = 0; i <= C; i++)
                {
                    float a = (from + 90f * i / C) * Mathf.Deg2Rad, y = sy * (high * 0.5f - round) + Mathf.Sin(a) * round, half = Mathf.Lerp(below, above, y / high + 0.5f) * 0.5f; ring.Add(new Vector2(sx * (half - round) + Mathf.Cos(a) * round, y));
                }
            int n = ring.Count, at = v.Count; (float z, float s)[] cuts = { (-0.5f, 0.86f), (-0.28f, 1f), (0.28f, 1f), (0.5f, 0.86f) };
            foreach (var (z, s) in cuts) foreach (var p in ring) v.Add(mid + turn * new Vector3(p.x * s, p.y * (1f - (1f - s) * 0.6f), z * deep));
            for (int k = 0; k < cuts.Length - 1; k++) for (int i = 0; i < n; i++) { int a = at + k * n + i, b = at + k * n + (i + 1) % n; t.Add(a); t.Add(b); t.Add(b + n); t.Add(a); t.Add(b + n); t.Add(a + n); }
            int back = at, front = at + (cuts.Length - 1) * n; for (int i = 1; i < n - 1; i++) { t.Add(back); t.Add(back + i + 1); t.Add(back + i); t.Add(front); t.Add(front + i); t.Add(front + i + 1); }
        }

        static Mesh Made(string name, List<Vector3> v, List<int> t)
        {
            var m = new Mesh { name = name, hideFlags = HideFlags.DontSave }; m.SetVertices(v); m.SetTriangles(t, 0); m.RecalculateNormals(); m.RecalculateBounds();
            // (which way round a face stands is measured, not reasoned)
            return m;
        }

        /// <summary>A seat's back with its headrest, in the owner's cabin's metres about the driver's middle; how far to the side the other seat stands.</summary>
        const float OtherSeatM = 0.81f;
        static Mesh Chairs()
        {
            if (chairs != null) return chairs;
            var v = new List<Vector3>(); var t = new List<int>(); var lean = Quaternion.Euler(-14f, 0f, 0f); const float x = 0f; { Pad(v, t, new Vector3(x, 0.53f, -0.42f), 0.50f, 0.36f, 0.64f, 0.10f, 0.11f, lean); Pad(v, t, new Vector3(x, 0.935f, -0.52f), 0.24f, 0.20f, 0.16f, 0.08f, 0.055f, lean); }
            return chairs = Made("Seats behind glass", v, t);
        }

        /// <summary>The wheel: the rim the hands were fitted to (v08_layout.json: radius 179 mm, 15 mm thick), three spokes and a hub, facing -z.</summary>
        static Mesh Rim()
        {
            if (rim != null) return rim;
            const int N = 28, M = 6; const float R = 0.1791f, T = 0.0154f; var v = new List<Vector3>(); var t = new List<int>();
            for (int i = 0; i < N; i++) for (int j = 0; j < M; j++) { float a = i * 2f * Mathf.PI / N, b = j * 2f * Mathf.PI / M, r = R + T * Mathf.Cos(b); v.Add(new Vector3(Mathf.Cos(a) * r, Mathf.Sin(a) * r, T * Mathf.Sin(b))); }
            for (int i = 0; i < N; i++) for (int j = 0; j < M; j++) { int a = i * M + j, b = (i + 1) % N * M + j, c = (i + 1) % N * M + (j + 1) % M, d = i * M + (j + 1) % M; t.Add(a); t.Add(b); t.Add(c); t.Add(a); t.Add(c); t.Add(d); }
            foreach (float a in new[] { 0f, 180f, 270f }) { var q = Quaternion.Euler(0f, 0f, a); Box(v, t, q * new Vector3(R * 0.5f, 0f, 0.012f), new Vector3(R, 0.034f, 0.012f), q); }
            Box(v, t, new Vector3(0f, 0f, 0.012f), new Vector3(0.12f, 0.10f, 0.045f), Quaternion.identity);
            return rim = Made("Wheel behind glass", v, t);
        }

        static readonly Dictionary<int, Mesh> wholes = new Dictionary<int, Mesh>();
        /// <summary>
        /// He, the two seats and the wheel as one skin: his own bones, then one for his seat, one for the other, one for the wheel, one for the middle of the cabin. Four runs of the same
        /// corners: everything (for the depth), everything (for the light), he alone twice (a broken pane, an open door: the cockpit has its own seats there).
        /// At the corners: white with alpha 1 = his cloth's picture, alpha 0 = this color, alpha 0.5 = the light of a window on the far side.
        /// </summary>
        static Mesh Whole(PeopleKit.Figure f)
        {
            if (wholes.TryGetValue(f.id, out var had) && had != null) return had;
            var v = new List<Vector3>(f.v); var n = new List<Vector3>(f.n); var uv = new List<Vector2>(f.uv); var w = new List<BoneWeight>(f.w); var t = new List<int>(f.tris); var c = new List<Color32>(); int own = t.Count;
            for (int i = 0; i < v.Count; i++) c.Add(new Color32(255, 255, 255, 255));
            void Add(Mesh m, int bone, Color32 paint) { int at = v.Count; v.AddRange(m.vertices); n.AddRange(m.normals); foreach (int i in m.triangles) t.Add(at + i); while (c.Count < v.Count) { c.Add(paint); uv.Add(default); w.Add(new BoneWeight { boneIndex0 = bone, weight0 = 1f }); } }
            var cloth = new Color32(30, 30, 33, 0); Add(Chairs(), f.bones, cloth); Add(Chairs(), f.bones + 1, cloth); Add(Rim(), f.bones + 2, new Color32(16, 16, 17, 0));
            // the windows of the far side, each seen from within alone: across the car from the middle between the seats, over the belt, soft at their ends
            void Far(Vector3 mid, Vector3 along, float half, float low, float high)
            {
                int at = v.Count; float[] xs = { -half, -half + 0.12f, half - 0.12f, half }, ys = { low, low + 0.07f, high - 0.07f, high }; var into = -new Vector3(mid.x, 0f, mid.z).normalized;
                for (int y = 0; y < 4; y++) for (int x = 0; x < 4; x++) { v.Add(mid + along * xs[x] + Vector3.up * ys[y]); n.Add(into); uv.Add(default); w.Add(new BoneWeight { boneIndex0 = f.bones + 3, weight0 = 1f }); byte k = (byte)(x == 0 || x == 3 || y == 0 || y == 3 ? 0 : 255); c.Add(new Color32(k, k, k, 128)); }
                bool turnIt = Vector3.Dot(Vector3.Cross(v[at + 4] - v[at], v[at + 5] - v[at]), into) < 0f;
                for (int y = 0; y < 3; y++) for (int x = 0; x < 3; x++) { int a = at + y * 4 + x; foreach (var (i, j, k) in new[] { (a, a + 4, a + 5), (a, a + 5, a + 1) }) { t.Add(i); t.Add(turnIt ? k : j); t.Add(turnIt ? j : k); } }
            }
            float eye = CockpitModel.L.eye.y; Far(new Vector3(-0.70f, eye, -0.45f), Vector3.forward, 1.35f, -0.34f, 0.24f); Far(new Vector3(0.70f, eye, -0.45f), Vector3.forward, 1.35f, -0.34f, 0.24f);
            Far(new Vector3(0f, eye, -1.65f), Vector3.right, 0.62f, -0.20f, 0.20f); Far(new Vector3(0f, eye, 0.95f), Vector3.right, 0.66f, -0.26f, 0.20f);
            var bind = new Matrix4x4[f.bones + 4]; for (int i = 0; i < bind.Length; i++) bind[i] = i < f.bones ? Matrix4x4.Translate(-f.at[i]) : Matrix4x4.identity;
            var r = new Mesh { name = "Driver " + f.id, hideFlags = HideFlags.DontSave }; r.SetVertices(v); r.SetNormals(n); r.SetUVs(0, uv); r.SetColors(c); r.boneWeights = w.ToArray(); r.bindposes = bind; r.SetTriangles(t, 0);
            r.subMeshCount = 4; r.SetSubMesh(1, new SubMeshDescriptor(0, t.Count)); r.SetSubMesh(2, new SubMeshDescriptor(0, own)); r.SetSubMesh(3, new SubMeshDescriptor(0, own)); r.RecalculateBounds(); r.UploadMeshData(true); return wholes[f.id] = r;
        }

        // ---- one car's driver ------------------------------------------------------------------------------------------------------------
        public sealed partial class Seat
        {
            public readonly CarController car; public readonly CarBody body; public readonly int id;
            PeopleKit.Figure fig; GameObject root; Transform rig, turn, other, middle; Transform[] bones; SkinnedMeshRenderer man;
            /// <summary>A painted piece with panes in it: the body, and each door or hatch that is a panel of its own now, and its twins that mark them and mend their depth.</summary>
            sealed class Glass { public Renderer of; public MeshFilter mesh; public readonly MeshRenderer[] r = new MeshRenderer[2]; public readonly MeshFilter[] f = new MeshFilter[2]; public int version = -1; public bool bent, outs; }
            static readonly int[] Panels = { CarParts.DoorL, CarParts.DoorR, CarParts.DoorRL, CarParts.DoorRR, CarParts.Trunk };
            readonly Glass[] glass = new Glass[6]; readonly Material[] pane = new Material[3], mine = new Material[4];   // (0 the mark, 1 the mark as the paint itself makes it: a car with a pane out; 2 their depth again)
            Material from; Mesh wornMesh; CarParts up; DamageCabin broken; CockpitInterior cockpit; bool rhd, tried, shown = true, hole, open; int order = -1, layer = -1, part; uint layers; float scaleY = 1f, wheelDeg = float.NaN, yaw, best = -99f, seen; Vector3 rest, shift;
            /// <summary>How far he, his seat and his wheel stand from where the cockpit view has them.</summary>
            public Vector3 Shift => root != null ? shift : default;
            static MaterialPropertyBlock block; static readonly int UpId = Shader.PropertyToID("_PSXSeatUp"), SeenId = Shader.PropertyToID("_PSXSeatSeen"), DmgOnId = Shader.PropertyToID("_PSXDmgOn"), GlsOnId = Shader.PropertyToID("_PSXGlsOn"), PaneStateId = Shader.PropertyToID("_PSXGlsS"), ArchId = Shader.PropertyToID("_PSXArchFlare");
            static readonly Vector3[] p = new Vector3[25]; static readonly Quaternion[] q = new Quaternion[25];

            public Seat(CarController c, CarBody b, int figure) { car = c; body = b; id = figure; }
            public bool Sits => root != null || tried;
            DriverMoves moves;
            /// <summary>For the checks: what his hands and feet are at.</summary>
            public DriverMoves Moves => moves;
            /// <summary>For the checks: his root (the player's eye in this shell), his skin, and how far the wheel is turned.</summary>
            public Transform Root => root != null ? root.transform : null;
            public SkinnedMeshRenderer Man => man;
            /// <summary>How many of the mesh's corners are his own (the first ones; the seats and the wheel follow).</summary>
            public bool Drawn => root != null && shown;
            public int Corners => fig != null ? fig.v.Length : 0;
            public float WheelDeg => float.IsNaN(wheelDeg) ? 0f : wheelDeg;
            public CockpitInterior.Fit Fit { get; private set; }

            /// <summary>He gets in. Nothing happens when the kit has no seated body of him (a kit from before).</summary>
            public void Sit()
            {
                tried = true; fig = PeopleKit.Load(id); int loop = fig != null ? fig.LoopOf(SeatKind) : -1; var filter = body.bodyRenderer.GetComponent<MeshFilter>(); if (loop < 0 || filter == null) return;
                var sheet = fig.color != null ? fig.color : fig.sheet; if (Mat(sheet, 1) == null || Deep() == null) return;
                root = new GameObject("Driver " + id.ToString("000")); if (!Application.isPlaying) root.hideFlags = HideFlags.DontSave; root.transform.SetParent(car.transform, false);
                rig = Node("Cabin", root.transform); turn = Node("Wheel", root.transform); var seat = Node("Man", rig); bones = new Transform[fig.bones]; for (int i = 0; i < bones.Length; i++) bones[i] = Node("b" + i, seat);
                other = Node("Other seat", rig); middle = Node("Middle", rig); var all = new List<Transform>(bones) { Node("Seat", rig), other, turn, middle };
                man = seat.gameObject.AddComponent<SkinnedMeshRenderer>(); man.sharedMesh = Whole(fig); man.bones = all.ToArray(); man.rootBone = seat; man.quality = SkinQuality.Bone2; man.updateWhenOffscreen = false; man.skinnedMotionVectors = false;
                man.localBounds = new Bounds(new Vector3(0f, 0.6f, -0.4f), new Vector3(2.4f, 1.3f, 3.0f)); hole = open = false; Clothe();
                glass[0] = Twins(body.bodyRenderer, body.bodyFilter != null ? body.bodyFilter : filter);
                foreach (var r in root.GetComponentsInChildren<Renderer>(true)) Plain(r); SunShadows.Exclude(root); Place(); Dress(); Show(false); Tick(0f);
            }

            static Transform Node(string n, Transform under) { var t = new GameObject(n).transform; t.SetParent(under, false); return t; }
            static void Plain(Renderer r) { r.shadowCastingMode = ShadowCastingMode.Off; r.receiveShadows = false; r.lightProbeUsage = LightProbeUsage.Off; r.reflectionProbeUsage = ReflectionProbeUsage.Off; r.allowOcclusionWhenDynamic = false; }
            static Glass Twins(Renderer of, MeshFilter mesh)
            {
                var g = new Glass { of = of, mesh = mesh };
                for (int k = 0; k < 2; k++) { var t = Node(k == 0 ? "PaneMark" : "PaneMended", of.transform); g.f[k] = t.gameObject.AddComponent<MeshFilter>(); g.r[k] = t.gameObject.AddComponent<MeshRenderer>(); Plain(g.r[k]); if (!Application.isPlaying) t.gameObject.hideFlags = HideFlags.DontSave; }
                return g;
            }
            static void Drop(Object o) { if (o == null) return; if (Application.isPlaying) Destroy(o); else DestroyImmediate(o); }
            static void Drop(Glass g) { if (g != null) foreach (var r in g.r) if (r != null) Drop(r.gameObject); }

            public void Leave()
            {
                Drop(root); root = null; for (int i = 0; i < glass.Length; i++) { Drop(glass[i]); glass[i] = null; } for (int k = 0; k < 3; k++) { Drop(pane[k]); pane[k] = null; } for (int k = 0; k < 4; k++) { Drop(mine[k]); mine[k] = null; } from = null;
            }

            /// <summary>The top of his hair or hat over the seated eye, in the kit's own metres (his skin, seated, hands level).</summary>
            float crown;
            /// <summary>How far his elbows and shoulders reach to the side, in the kit's own metres: a broad one sits a hand's breadth nearer to the middle, off the door.</summary>
            float broad;
            public float Broad => broad;
            const float DoorM = 0.32f, MostInM = 0.05f;
            void Crown()
            {
                fig.Pose(fig.LoopOf(SeatKind), HandDeg / HandStep, p, q); float y = 0f; broad = 0f; for (int i = 0; i < fig.v.Length; i++) { int b = fig.w[i].boneIndex0; broad = Mathf.Max(broad, Mathf.Abs(p[b].x + (q[b] * (fig.v[i] - fig.at[b])).x)); if (b == fig.head) y = Mathf.Max(y, p[b].y + (q[b] * (fig.v[i] - fig.at[b])).y); } crown = y - CockpitModel.L.eye.y;
            }
            /// <summary>The cockpit view's fit of this shell, at rest (DamageCabin.Place).</summary>
            void Place()
            {
                var L = CockpitModel.L; var box = car.GetComponent<BoxCollider>(); rhd = DriveSide.IsRHD(car);
                var f = CockpitInterior.FitFor(box != null ? box.center : new Vector3(0f, 0.72f, 0.05f), box != null ? box.size : new Vector3(1.72f, 1f, 4.1f), body.Def, body.LengthScale, body.BodyLift, rhd);
                Fit = f = CockpitInterior.Fit3(f, body.Def, body.LengthScale, body.BodyLift, body.WidthScale); rest = f.eye; scaleY = f.ScaleY;
                // The cockpit's eye is laid out for the view ahead. From outside he belongs in the front side window (in a four-door the eye was behind the pillar between
                // the doors), his forehead under the window's upper edge and his hair or hat under the roof: this shell's own lines (Drivers.Table.cs)
                shift = default;
                if (Cabs.TryGetValue(body.Def.key, out var cab))
                {
                    float ls = body.LengthScale, up = body.BodyLift; if (crown <= 0f) Crown();
                    shift.z = Mathf.Clamp(cab.rear * ls + BehindM - rest.z, 0f, 0.30f); shift.y = -Mathf.Clamp(Mathf.Max(rest.y + BrowM * f.ScaleY - (cab.pane + up), rest.y + crown * f.ScaleY + AirM - (cab.roof + up)), 0f, MostDownM);
                    shift.x = (rhd ? -1f : 1f) * Mathf.Clamp((broad - DoorM) * f.scale * f.widthFit, 0f, MostInM); rest += shift;
                }
                // (he is not mirrored with a right-hand cabin: only his seat is, and which side the other seat stands on)
                var s = new Vector3(f.scale * f.widthFit, f.ScaleY, f.scale); rig.localScale = s; rig.localPosition = -Vector3.Scale(s, new Vector3(0f, L.eye.y, L.eye.z)); other.localPosition = new Vector3(rhd ? -OtherSeatM : OtherSeatM, 0f, 0f); middle.localPosition = other.localPosition * 0.5f - new Vector3(shift.x / (f.scale * f.widthFit), shift.y / f.ScaleY, shift.z / f.scale);   // (the windows stay where the car has them)
                CockpitInterior.WheelFrame(f, out var at, out var size, out _); at.x = 0f; turn.localPosition = at; turn.localScale = new Vector3(Mathf.Abs(size.x), size.y, size.z);
            }

            /// <summary>The body's paint, its mesh, its dents and its layers on the two that mark and mend its panes; the panels that are up.</summary>
            void Dress()
            {
                var b = body.bodyRenderer; var src = b.sharedMaterial; bool anew = src != from && src != null; if (block == null) block = new MaterialPropertyBlock();
                if (anew)
                {
                    from = src; foreach (var m in pane) Drop(m);
                    pane[0] = Deep(1, src); pane[1] = null; pane[2] = Deep(2, src);
                }
                // (a car with a panel up wears its open body, its doors and hatch are renderers of their own: CarParts)
                var worn = body.bodyFilter != null ? body.bodyFilter.sharedMesh : null; bool fresh = false;
                if (worn != wornMesh || (Time.frameCount & 7) == 0 || !Application.isPlaying) { wornMesh = worn; up = body.bodyFilter != null ? CarParts.Find(body.bodyFilter) : null; }
                for (int i = 0; i < Panels.Length; i++)
                {
                    var at = up != null ? up.PartTransform(Panels[i]) : null; var g = glass[i + 1]; if (g != null && (at == null || g.of == null || g.of.transform != at)) { Drop(g); glass[i + 1] = g = null; }
                    if (g != null || at == null) continue; var pr = at.GetComponent<MeshRenderer>(); var pf = at.GetComponent<MeshFilter>(); if (pr != null && pf != null) { glass[i + 1] = Twins(pr, pf); fresh = true; }
                }
                bool ajar = up != null && ((up.Target | up.Hanging | up.Gone) & (CarParts.Doors | CarParts.Trunk)) != 0; if (ajar != open) { open = ajar; Clothe(); }
                uint ls = b.renderingLayerMask & ~SpeedBlur.MotionMaskLayers; int la = b.gameObject.layer; bool relayer = ls != layers || la != layer || fresh; layers = ls; layer = la;
                foreach (var g in glass)
                {
                    if (g == null || g.of == null || g.mesh == null) continue; var mesh = g.mesh.sharedMesh; bool see = g.of.enabled; int n = Mathf.Max(1, g.of.sharedMaterials.Length);                     bool dents = g.version != DamageLook.BlockVersion; if (dents) { g.version = DamageLook.BlockVersion; g.of.GetPropertyBlock(block); var gl = block.GetVector(PaneStateId); g.bent = block.GetFloat(DmgOnId) > 0.5f || block.GetVector(ArchId).w > 0.5f; g.outs = block.GetFloat(DmgOnId) > 0.5f && block.GetFloat(GlsOnId) > 0.5f && Mathf.Max(Mathf.Max(gl.x, gl.y), Mathf.Max(gl.z, gl.w)) > 0.7f; }
                    if (g.outs && pane[1] == null) pane[1] = Pane(from); var mark = pane[g.outs ? 1 : 0]; bool wear = anew || g.r[0].sharedMaterial != mark;
                    for (int k = 0; k < 2; k++)
                    {
                        if (g.f[k].sharedMesh != mesh) g.f[k].sharedMesh = mesh; if (g.r[k].enabled != see) g.r[k].enabled = see; if (dents) g.r[k].SetPropertyBlock(g.bent ? block : null);   // (only where it moves the corners: a renderer with one is off the fast path)
                        if (wear) { var l = new Material[n]; for (int j = 0; j < n; j++) l[j] = k == 0 ? mark : pane[2]; g.r[k].sharedMaterials = l; }
                        if (relayer) { g.r[k].renderingLayerMask = ls; g.r[k].gameObject.layer = la; g.r[k].sortingOrder = Mathf.Max(0, order); g.r[k].forceRenderingOff = !shown; }
                    }
                }
                if (relayer) { man.renderingLayerMask = ls; man.gameObject.layer = la; }
            }

            Vector4 told; float toldFade;
            /// <summary>Where the cabin is and how much of it is seen, in his own materials (an extra on the renderer would take him off the fast path).</summary>
            void Tell() { for (int k = 1; k < 4; k++) if (mine[k] != null) { mine[k].SetVector(UpId, told); mine[k].SetVector(SeenId, new Vector4(toldFade, 0f, 0f, 0f)); } }

            /// <summary>What he is drawn with: through the panes always, through a broken one and an open door when there is one.</summary>
            void Clothe()
            {
                var t = fig.color != null ? fig.color : fig.sheet; var l = new List<Material> { Deep() }; bool more = false;
                for (int k = 1; k < 4; k++) { if (k == 1 || k == 2 && hole || k == 3 && open) { if (mine[k] == null) { mine[k] = new Material(Mat(t, k)) { hideFlags = HideFlags.HideAndDontSave }; more = true; } l.Add(mine[k]); } }
                man.sharedMaterials = l.ToArray(); if (more) Tell();
            }

            /// <summary>The mark as the paint itself makes it: it knows which pane is out of its frame.</summary>
            static Material Pane(Material src)
            {
                var m = new Material(src) { name = "Pane, broken", hideFlags = HideFlags.HideAndDontSave, renderQueue = QMark };
                m.SetFloat("_PSXHoleMode", 1.25f); m.SetFloat("_PSXStRef", StencilBit); m.SetFloat("_PSXStRead", StencilBit); m.SetFloat("_PSXStWrite", StencilBit); m.SetFloat("_PSXStComp", (float)CompareFunction.Always); m.SetFloat("_PSXStPass", (float)StencilOp.Replace);
                m.SetFloat("_PSXZWrite", 0f); m.SetFloat("_PSXZTest", (float)CompareFunction.LessEqual); m.SetFloat("_PSXColorMask", 0f); m.SetFloat("_PSXCull", 2f); m.SetFloat("_PSXInside", 0f); m.SetShaderPassEnabled("PSXCarSeen", false); return m;   // (the car itself says where a car is seen)
            }

            internal float Far { get; private set; }
            internal void Order(int k)
            {
                if (root == null || k == order) return; order = k; man.sortingOrder = k;
                foreach (var g in glass) if (g != null) foreach (var r in g.r) if (r != null) r.sortingOrder = k;
            }

            /// <summary>How much of him this eye would see: 1 near, 0 from where his pane is a few pixels high (by the lens) or 200 ft away; under 0 farther still.</summary>
            internal void For(Vector3 eye, bool can, float lens)
            {
                if (root == null) return; float d = Far = Vector3.Distance(eye, root.transform.position), k = Mathf.Min(1f, Mathf.Min((ReachM - d * lens) / (ReachM - FadeM), (MostM - d) / (MostM - 45f)));
                if (can && k > best) best = k; Show(can && k > 0f && !InCockpit());
            }

            bool InCockpit() { if (cockpit == null && (Time.frameCount & 31) == 0) cockpit = car.GetComponentInChildren<CockpitInterior>(true); return cockpit != null && cockpit.Shown; }

            void Show(bool on)
            {
                if (on == shown && part == Part) return; shown = on; part = Part; man.forceRenderingOff = !on || part == 1;
                foreach (var g in glass) if (g != null) foreach (var r in g.r) if (r != null) r.forceRenderingOff = !on || part == 2;
            }

            internal void Tick(float dt)
            {
                if (root == null) return; if (car == null || body == null || body.bodyRenderer == null) { Leave(); return; }
                seen = best; best = -99f; if (dt > 0f && seen < -0.35f) return;   // (no camera near him since the last frame)
                Dress(); if (rhd != DriveSide.IsRHD(car)) Place();
                // with the body: it leans and rides (DamageCabin.Ride)
                var br = body.bodyRoot; var rt = root.transform;
                if (br != null && br.parent == car.transform) { var lean = br.localRotation * Quaternion.Inverse(Quaternion.Euler(0f, body.Def.bodyYaw, 0f)); rt.localPosition = lean * rest + (br.localPosition - lean * body.SeatPosition); rt.localRotation = lean; }
                else { rt.localPosition = rest; rt.localRotation = Quaternion.identity; }
                // the wheel with the road wheels, as the cockpit's own (CockpitInterior.SetSteer); a replay turns the hubs alone
                var hub = car.wheelHubs != null && car.wheelHubs.Length > 0 ? car.wheelHubs[0] : null; float road = hub != null ? Mathf.DeltaAngle(0f, hub.localEulerAngles.y) : car.SteerAngleDeg;
                float want = Mathf.Clamp(-road / Mathf.Max(5f, Mathf.Max(car.maxSteerLowSpeedDeg, car.maxSteerDriftDeg)), -1.1f, 1.1f) * CockpitInterior.LockDeg;
                bool nu = PeopleLife.Smooth; if (nu) { if (moves == null) moves = new DriverMoves(car, id); moves.Step(dt, want); }
                float was = wheelDeg; wheelDeg = nu ? moves.Wheel : float.IsNaN(wheelDeg) || dt <= 0f ? want : Mathf.MoveTowards(wheelDeg, want, 1080f * dt); float yawWas = yaw, look = Mathf.Clamp(road * 1.1f, -26f, 26f); yaw = dt <= 0f ? look : yaw + (look - yaw) * (1f - Mathf.Exp(-5f * dt));
                if (nu || float.IsNaN(was) || Mathf.Abs(wheelDeg - was) > 0.2f || Mathf.Abs(yaw - yawWas) > 0.05f || dt <= 0f) Pose();
                // the light ends at the cabin's belt: the world's height as the cabin counts it
                var m = rt.worldToLocalMatrix.GetRow(1) / scaleY; m.w += CockpitModel.L.eye.y; float fade = dt <= 0f ? 1f : Mathf.Clamp01(seen);
                told = m; toldFade = fade; Tell();
                // a pane is gone: the cockpit is drawn there, and he sits in it
                if (broken == null && (Time.frameCount & 15) == 0 || dt <= 0f) broken = car.GetComponent<DamageCabin>();
                bool h = broken != null && broken.HasCabin; if (h != hole) { hole = h; Clothe(); }
            }

            void Pose()
            {
                turn.localRotation = CockpitModel.L.wheel.rot * Quaternion.Euler(0f, 0f, wheelDeg);
                if (PeopleLife.Smooth && moves != null) { moves.Pose(fig, yaw, rhd, true, p, q); for (int i = 0; i < bones.Length; i++) bones[i].SetLocalPositionAndRotation(p[i], q[i]); return; }
                // the hands go with the rim to HandDeg; past it the rim runs through them
                fig.Pose(fig.LoopOf(SeatKind), (HandDeg - Mathf.Clamp(wheelDeg, -HandDeg, HandDeg)) / HandStep, p, q);
                var half = Quaternion.Euler(0f, yaw * 0.45f, 0f); var all = Quaternion.Euler(0f, yaw, 0f);
                p[fig.head] = p[fig.neck] + half * (p[fig.head] - p[fig.neck]); q[fig.head] = all * q[fig.head]; q[fig.neck] = half * q[fig.neck];
                for (int i = 0; i < bones.Length; i++) bones[i].SetLocalPositionAndRotation(p[i], q[i]);
            }
        }
    }
}
