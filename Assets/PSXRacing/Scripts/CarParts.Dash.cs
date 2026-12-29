using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;

namespace PSXRacing
{
    /// <summary>
    /// THE DASH BEHIND AN OPEN DOOR (148). The cabin had a lining, a carpet and two seats, and nothing in front of them. The dash,
    /// the console with its shifter, the pedals, the gauges and the wheel are the driver's own cockpit's (CockpitModel's geometry
    /// file), taken as whole pieces: no piece is cut, so none has a ragged edge. They are set into THIS car by its own measures,
    /// read off the body it wears: the feet on its floor, the front against its bulkhead, the ends at its doors, the top under its
    /// glass, the wheel before its seat. What would still stand through the skin is moved to a hair under it. The mesh hangs in the
    /// body's frame as the lining and the seats do, so every catalogue car on this shell has it in the same place.
    ///
    /// TWO DRAWS: every piece that has one colour takes it from a strip of colours, the printed ones from the cockpit's atlas; both
    /// with the shader of the seats and the lining, so the light on them is the same. The driver's own view is not touched.
    ///
    /// READY BEFORE THE DOOR MOVES: a place where a door can open asks for it with the car (CarEngineBay.Preload). The file and its
    /// picture come beside the frame, the work is a thread's, one step a frame is the game's.
    ///
    /// A CRASHED CAR: a dash that would stand through the bent bulkhead, glass or hood is left out from there on. No bulkhead, no
    /// seats, no room: no dash.
    /// </summary>
    public partial class CarParts
    {
        /// <summary>LAB "cabindash" (PSX_CABINDASH=0: off).</summary>
        public static bool Dash = System.Environment.GetEnvironmentVariable("PSX_CABINDASH") != "0";

        /// <summary>The cockpit's trim is lit there as a dark room; beside this cabin's seats and door cards it takes so much more of its
        /// colour, and less of its blue (a garage's tubes brought it out).</summary>
        public static float DashLift = 3.6f, DashPrintLift = 2.2f, DashGrey = 0.7f;
        /// <summary>How far the dash stays off the skin and off the doors, metres.</summary>
        const float DashIn = 0.008f, DashOffDoor = 0.010f;

        /// <summary>One body's dash for one side to drive from.</summary>
        sealed class DashSet
        {
            public Mesh mesh;
            public Material[] mats;
            /// <summary>Its outermost points, for the look at a bent body.</summary>
            public Vector3[] feel;
            public bool none;
        }

        static readonly Dictionary<(Mesh, bool), DashSet> dashes = new Dictionary<(Mesh, bool), DashSet>();
        static readonly DashWork dashWork = new DashWork();
        static byte[] dashFile;
        static Texture2D dashPrint;

        /// <summary>The thread's time and the longest single step of the game's own thread for a dash, ms; its triangles (benches).</summary>
        public static double DashMs, DashMainMs; public static int DashTris;

        MeshRenderer dashR;
        MeshFilter dashF;
        DashSet dash;
        CarController dashCar;
        bool dashFits, dashRight, dashAsked;

        static bool RightHand(CarController car, MeshFilter body)
        {
            var spec = CarEngineBay.SpecOf(body);
            return DriveSide.Override ?? (car != null && car.activeSpec != null ? DriveSide.IsRHD(car) : spec != null && DriveSide.IsRHD(spec.id));
        }

        /// <summary>The dash for this car, a step a call in the game; true when a bent body has to be looked at once more, with it.</summary>
        bool FitDash()
        {
            if (!Dash || dashR == null || cabinRest == null) return false;
            if (!dashAsked) { dashAsked = true; dashCar = filter.GetComponentInParent<CarController>(true); }
            bool right = RightHand(dashCar, filter);
            if (dash != null && right == dashRight) return false;
            if (!cabins.TryGetValue(cabinRest, out var known)) return false;
            dash = DashFor(pdef, cabinRest, right, known, !Application.isPlaying); dashRight = right;
            if (dash == null || dash.none || linedVersion <= 0) return false;
            linedVersion = -1; return true;
        }

        void MakeDash() { dashR = CabinNode("Dash"); dashF = dashR.GetComponent<MeshFilter>(); }

        void ShowDash(bool on, uint layers)
        {
            if (dashR == null) return;
            bool up = on && Dash && dashFits && dash != null && !dash.none;
            if (up && dashF.sharedMesh != dash.mesh) { dashF.sharedMesh = dash.mesh; dashR.sharedMaterials = dash.mats; }
            if (dashR.enabled != up) dashR.enabled = up;
            if (dashR.renderingLayerMask != layers) dashR.renderingLayerMask = layers;
        }

        // ---- ready before the door moves ---------------------------------------------------------------------------------------

        /// <summary>A car came to a place where its doors can open: its cabin is made now, a step a frame.</summary>
        public static void WarmCabin(MeshFilter body, CarModelDef def)
        {
            if (!Application.isPlaying || body == null || !Allowed(def, body) || RoomOf(PartsDef(def)) == null) return;
            if (body.TryGetComponent(out CabinWarm w) && w.def == def && w.body == body.sharedMesh) return;
            if (w == null) w = body.gameObject.AddComponent<CabinWarm>();
            w.def = def; w.body = body.sharedMesh; w.enabled = true;
        }

        /// <summary>Is all of it there, so that a door may open? (tests)</summary>
        public static bool CabinReady(MeshFilter body, CarModelDef def) => WarmStep(body, def);

        /// <summary>One step; true when there is nothing left to do.</summary>
        internal static bool WarmStep(MeshFilter body, CarModelDef def)
        {
            var p = PartsDef(def);
            if (p == null || !Allowed(def, body)) return true;
            var rest = p.OpenBodyFor(false);
            if (rest == null || !rest.isReadable || CarPartsStandIn.IsStandIn(p)) return true;
            if (!cabins.TryGetValue(rest, out var known) || known.lining == null) { WarmLining(p, rest); return false; }
            if (Seats && known.Seats && !seatNone && !SeatReady(false)) return false;
            if (!Dash) return true;
            return DashFor(p, rest, RightHand(body.GetComponentInParent<CarController>(true), body), known, false) != null;
        }

        static Mesh warming;
        static void WarmLining(CarModelDef p, Mesh rest)
        {
            if (!work.Done) return;
            if (warming == rest && work.owner == null && work.rest == rest)
            {
                warming = null;
                if (!work.Failed) PutRest(work, p.key);
                return;
            }
            if (work.owner != null) return;     // (a car whose door is open already: its turn)
            var room = RoomOf(p);
            work.Read(rest, room, FirstSeat(room), 1f, null);
            work.rest = rest; work.version = 0; work.known = null; warming = rest;
            work.task = Task.Run(work.Go);
        }

        // ---- one dash, a step a call ---------------------------------------------------------------------------------------------

        static DashSet DashFor(CarModelDef p, Mesh rest, bool right, Cabin known, bool now)
        {
            if (dashes.TryGetValue((rest, right), out var set)) return set;
            DashSet None() { dashFile = null; return dashes[(rest, right)] = new DashSet { none = true }; }
            if (!known.Seats || CockpitModel.L == null) return None();
            double t0 = Time.realtimeSinceStartupAsDouble;
            try
            {
                if (dashWork.busy)
                {
                    if (dashWork.task != null && !dashWork.task.IsCompleted) return null;
                    bool mine = dashWork.rest == rest && dashWork.right == right;
                    if (dashWork.task != null && dashWork.task.IsFaulted) { Debug.LogWarning("[CarParts] the dash: " + dashWork.task.Exception); dashWork.busy = false; return mine ? None() : null; }
                    if (!mine) { dashes[(dashWork.rest, dashWork.right)] = Made(dashWork); return null; }
                    return dashes[(rest, right)] = Made(dashWork);
                }
                if (CockpitModel.Missing) return None();
                if (dashPrint == null) { dashPrint = CockpitModel.Later<Texture2D>(CockpitModel.AtlasName); if (dashPrint == null || !now) return null; }
                if (dashFile == null) { var ta = CockpitModel.Later<TextAsset>(CockpitModel.GeoName); if (ta == null) return null; dashFile = ta.bytes; if (!now) return null; }
                dashWork.Read(p, rest, right, known, dashFile);
                if (!now) { dashWork.task = Task.Run(dashWork.Go); return null; }
                dashWork.task = null; dashWork.Go();
                return dashes[(rest, right)] = Made(dashWork);
            }
            finally { DashMainMs = System.Math.Max(DashMainMs, (Time.realtimeSinceStartupAsDouble - t0) * 1000.0 - (now ? DashMs : 0.0)); }
        }

        static DashSet Made(DashWork w)
        {
            w.busy = false; dashFile = null; DashMs = w.ms;
            if (w.pos == null) return new DashSet { none = true };
            var m = new Mesh { name = "CarPartsDash_" + w.key + (w.right ? "_RHD" : "_LHD"), hideFlags = HideFlags.HideAndDontSave };
            m.vertices = w.pos; m.normals = w.nrm; m.uv = w.uv;
            m.subMeshCount = 2; m.SetTriangles(w.plain, 0, false); m.SetTriangles(w.print, 1, false);
            m.RecalculateBounds();
            if (!Application.isEditor) m.UploadMeshData(true);      // (the tests read it)
            DashTris = (w.plain.Count + w.print.Count) / 3;
            var strip = new Texture2D(w.tones.Count, 1, TextureFormat.RGBA32, false) { name = "CarPartsDashTones", hideFlags = HideFlags.HideAndDontSave, filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
            for (int i = 0; i < w.tones.Count; i++) { Color c = ((Color)w.tones[i]).linear; float grey = c.r * 0.2126f + c.g * 0.7152f + c.b * 0.0722f, keep = Mathf.Max(c.r, c.b) > 3f * Mathf.Min(c.r, c.b) + 0.01f ? 0f : DashGrey; for (int k = 0; k < 3; k++) { float x = Mathf.Lerp(c[k], grey, keep); c[k] = x * DashLift / (1f + x * (DashLift - 1f)); } c.a = 1f; strip.SetPixel(i, 0, c.gamma); }
            strip.Apply(false, true);
            var plain = new Material(LiningMaterial) { name = "CarPartsDash", hideFlags = HideFlags.HideAndDontSave, mainTexture = strip };
            var print = new Material(LiningMaterial) { name = "CarPartsDashPrint", hideFlags = HideFlags.HideAndDontSave, mainTexture = dashPrint };
            float lift = Mathf.LinearToGammaSpace(DashPrintLift); print.SetColor("_Color", new Color(lift, lift, lift, 1f));
            var set = new DashSet { mesh = m, mats = new[] { plain, print }, feel = w.feel };
            w.Forget();
            return set;
        }

        /// <summary>
        /// The pieces, set into the car. In a frame of the car's own: right, up, ahead, from the middle of its cabin (the body mesh looks
        /// along -z on some shells). Read on the game's thread, Go on any.
        /// </summary>
        sealed class DashWork
        {
            public bool busy, right;
            public Mesh rest;
            public string key;
            public Task task;
            public double ms;
            public Vector3[] pos, nrm, feel; public Vector2[] uv; public List<int> plain, print; public List<Color32> tones;

            readonly List<Vector3> skin = new List<Vector3>(), readV = new List<Vector3>();
            readonly List<int> skinT = new List<int>(), readT = new List<int>(), doorT = new List<int>();
            Room room; float floor, seatX; byte[] file; Vector3 pivot; Quaternion tilt; Vector4[] prints;
            Color32 vinyl, abs, leather;

            public void Read(CarModelDef p, Mesh body, bool rhd, Cabin known, byte[] bytes)
            {
                busy = true; rest = body; right = rhd; key = p.key; file = bytes; room = RoomOf(p); pos = null;
                floor = known.seat.y - SeatOver; seatX = known.seat.x;
                skin.Clear(); skinT.Clear(); doorT.Clear();
                Take(body, false);
                foreach (var op in p.openingParts) if ((BitOf(op.name) & (DoorL | DoorR | Hood)) != 0 && op.mesh != null && op.mesh.isReadable) Take(op.mesh, BitOf(op.name) != Hood);
                var lay = CockpitModel.L; pivot = lay.wheel.pivot; tilt = lay.wheel.rot;
                vinyl = lay.surfaces.vinyl.gamma; abs = lay.surfaces.abs.gamma; leather = lay.surfaces.leather.gamma;
                prints = CockpitModel.PrintBoxes;
            }

            void Take(Mesh m, bool door)
            {
                int at = skin.Count; m.GetVertices(readV);
                foreach (var v in readV) skin.Add(new Vector3((v.x - room.mid.x) * room.nose, v.y, v.z * room.nose));
                for (int s = 0; s < m.subMeshCount; s++) { m.GetTriangles(readT, s); foreach (int i in readT) { skinT.Add(at + i); if (door) doorT.Add(at + i); } }
            }

            public void Forget() { file = null; pos = nrm = feel = null; uv = null; plain = print = null; tones = null; task = null; skin.Clear(); skinT.Clear(); doorT.Clear(); }

            Vector3 Home(Vector3 c) => new Vector3(room.mid.x + c.x * room.nose, c.y, c.z * room.nose);
            Vector3 HomeDir(Vector3 c) => new Vector3(c.x * room.nose, c.y, c.z * room.nose);

            /// <summary>Where the line along axis <paramref name="ax"/> through the point meets the skin: the nearest beyond <paramref name="from"/>.</summary>
            float Meet(int ax, float a, float b, float from, float way)
            {
                int o0 = ax == 0 ? 1 : 0, o1 = ax == 2 ? 1 : 2; float best = float.MaxValue;
                for (int i = 0; i < skinT.Count; i += 3)
                {
                    Vector3 p = skin[skinT[i]], q = skin[skinT[i + 1]], r = skin[skinT[i + 2]];
                    if (!DashMeets(p, q, r, o0, o1, ax, a, b, out float at)) continue;
                    float far = (at - from) * way; if (far > 0f && far < best) best = far;
                }
                return best;
            }

            // ---- the measures of the cockpit's file, metres in its own frame (cockpit_v08.py): its floor, the top of its dash's
            // front edge and where that is, the end of its dash, and from where on that end is stretched to this car's door
            const float FileFloor = 0.052f, FileTop = 0.68f, FileFront = 0.92f, FileEnd = 0.69f, FileStretch = 0.62f;
            float kx, ky, end, wall;

            Vector3 Place(Vector3 p)
            {
                float x = Mathf.Abs(p.x);
                x = (x < FileStretch ? x * kx : FileStretch * kx + (x - FileStretch) * (end - FileStretch * kx) / (FileEnd - FileStretch)) * Mathf.Sign(p.x);
                return new Vector3(right ? -x : x, Mathf.Max(floor + (p.y - FileFloor) * ky, floor + 0.001f),
                                   Mathf.Clamp(wall - DashIn + p.z - FileFront, room.rear * room.nose + 0.02f, wall - DashIn));
            }

            /// <summary>A whole piece of the file: is it of the dash? Not the doors', the pillars', the seats', the foot wells'.</summary>
            static bool Wanted(string mat, Vector3 lo, Vector3 hi)
            {
                float wide = Mathf.Max(-lo.x, hi.x);
                if (mat == "headliner" || lo.z < -0.85f || hi.y < 0.08f) return false;
                if (wide < 0.30f && hi.y < 0.60f) return true;                                                                         // the console and what stands on it
                if (lo.x * hi.x > 0f && Mathf.Min(Mathf.Abs(lo.x), Mathf.Abs(hi.x)) > 0.6f && lo.z < 0.45f) return false;               // a door's
                return lo.z >= 0.15f && hi.y < 0.75f && wide < 0.70f && lo.y >= 0.10f;
            }

            /// <summary>The pedals: rubber. (Their few dots of the atlas took the print beside them in at the edges.)</summary>
            static bool Rubber(Vector3 lo, Vector3 hi) => lo.z > 0.60f && lo.y >= 0.08f && hi.y < 0.25f && Mathf.Max(-lo.x, hi.x) > 0.25f;

            public void Go()
            {
                var clock = System.Diagnostics.Stopwatch.StartNew();
                try { Make(); } finally { ms = clock.Elapsed.TotalMilliseconds; }
            }

            void Make()
            {
                // ---- the car: its bulkhead, its doors, its glass
                float mid = room.mid.z * room.nose; wall = float.MaxValue;
                foreach (float x in new[] { -0.4f, -0.15f, 0.15f, 0.4f })
                    foreach (float y in new[] { 0.20f, 0.45f })
                    {
                        float far = Meet(2, x, floor + y, mid + 0.15f, 1f);
                        if (far > 1.2f) return;                 // (no bulkhead: nothing to stand a dash against)
                        wall = Mathf.Min(wall, mid + 0.15f + far);
                    }
                float half = float.MaxValue;
                foreach (float z in new[] { 0.08f, 0.20f, 0.33f })
                    foreach (float y in new[] { 0.30f, 0.45f, 0.60f }) { half = Mathf.Min(half, Meet(0, floor + y, wall - z, 0.2f, 1f) + 0.2f); half = Mathf.Min(half, Meet(0, floor + y, wall - z, -0.2f, -1f) + 0.2f); }
                end = Mathf.Min(half - DashOffDoor, 0.72f);
                float glass = Mathf.Min(Meet(1, -0.45f, wall - 0.02f, floor + 0.3f, 1f), Meet(1, 0.45f, wall - 0.02f, floor + 0.3f, 1f)) + floor + 0.3f;
                if (end < 0.55f || glass > floor + 1f) return;
                kx = Mathf.Clamp((seatX + 0.03f) / -pivot.x, 0.85f, 1f); kx = Mathf.Min(kx, (end - 0.02f) / FileStretch);
                ky = Mathf.Clamp((glass - 0.01f - floor) / (FileTop - FileFloor), 0.80f, 1.10f);

                // ---- the pieces
                var names = new HashSet<string> { "cabin", "wheel", "gauge_temp", "gauge_tach", "gauge_speed", "gauge_fuel" };
                var parts = CockpitModel.ReadRaw(file, names);
                var P = new List<Vector3>(16000); var N = new List<Vector3>(16000); var U = new List<Vector2>(16000); var A = new List<int>(16000);
                plain = new List<int>(48000); print = new List<int>(8000); tones = new List<Color32>();
                var toneOf = new Dictionary<int, int>(); var taken = new Dictionary<long, int>();
                int Tone(Color32 c) { int k = c.r << 16 | c.g << 8 | c.b; if (!toneOf.TryGetValue(k, out int i)) { toneOf[k] = i = tones.Count; tones.Add(new Color32(c.r, c.g, c.b, 255)); } return i; }
                var caps = new[] { new List<int>(), new List<int>() };
                Vector3 hub = Place(pivot); float round = Mathf.Min(kx, ky);
                foreach (var name in names)
                {
                    if (!parts.TryGetValue(name, out var part)) continue;
                    bool cabin = name == "cabin", wheel = name == "wheel"; taken.Clear();
                    var piece = cabin ? Pieces(part) : null; Vector3[] lo = null, hi = null;
                    if (cabin) Boxes(part, piece, out lo, out hi);
                    for (int s = 0; s < part.subs.Length; s++)
                    {
                        string mat = part.mats[s]; var t = part.subs[s];
                        for (int i = 0; i + 2 < t.Length; i += 3)
                        {
                            if (cabin && !Wanted(mat, lo[piece[t[i]]], hi[piece[t[i]]])) continue;
                            var c = part.col[t[i]]; bool printed = mat == "trim", own = mat == "solid" || c.a > 127;
                            if (cabin && printed && Rubber(lo[piece[t[i]]], hi[piece[t[i]]])) { printed = false; own = true; c = new Color32(24, 27, 30, 255); }
                            if (cabin && mat == "solid" && lo[piece[t[i]]].y < 0.10f) own = false;      // (the dark backing behind the console's seam, to the floor: from the open door it is a wall)
                            // (a modelled white letter reads backwards in a mirrored dash: left off)
                            if (right && mat == "solid" && c.r > 150 && c.g > 150 && c.b > 150) continue;
                            int tone = printed ? -1 : Tone(name.StartsWith("gauge") ? new Color32(8, 9, 10, 255) : own ? c : mat == "vinyl" || mat == "solid" ? vinyl : mat == "abs" ? abs : leather);
                            int turn = printed && right ? PrintAt(part.uv[t[i]], part.uv[t[i + 1]], part.uv[t[i + 2]]) : -1;
                            var into = printed ? print : plain; int first = into.Count;
                            for (int k = 0; k < 3; k++)
                            {
                                int v = t[i + k]; long id = ((long)(tone + 1) << 40) | ((long)(turn + 1) << 32) | (uint)v;
                                if (!taken.TryGetValue(id, out int at))
                                {
                                    taken[id] = at = P.Count; Vector3 n = part.nrm[v];
                                    if (wheel) { var q = tilt * part.pos[v] * round; n = tilt * n; if (right) q.x = -q.x; P.Add(hub + q); }
                                    else { P.Add(Place(part.pos[v])); n = new Vector3(n.x / kx, n.y / ky, n.z); }
                                    if (right) n.x = -n.x;
                                    N.Add(n.normalized);
                                    var u = part.uv[v]; if (turn >= 0) u.x = 2f * prints[turn].x / CockpitModel.AtlasPx - u.x;
                                    U.Add(u); A.Add(tone);
                                    if (cabin && Mathf.Abs(part.pos[v].x) > 0.60f && part.pos[v].z > 0.40f) caps[P[at].x > 0f ? 1 : 0].Add(at);
                                }
                                into.Add(at);
                            }
                            if (right) { int x = into[first + 1]; into[first + 1] = into[first + 2]; into[first + 2] = x; }
                        }
                    }
                }
                Lower(P);
                int last = Tone(vinyl); Close(P, N, caps[0], -1f); Close(P, N, caps[1], 1f); while (A.Count < P.Count) { A.Add(last); U.Add(default); }
                for (int i = 0; i < U.Count; i++) if (A[i] >= 0) U[i] = new Vector2((A[i] + 0.5f) / tones.Count, 0.5f);
                feel = Outer(P);
                // (what stands in a piece of the car as it was built is no sign of a bent one: a bracket on the bulkhead)
                var hit = new bool[feel.Length]; for (int ax = 1; ax < 3; ax++) DashStruck(feel, hit, skin, skinT, ax, 1f, 0f, mid, floor); DashStruck(feel, hit, skin, doorT, 0, 1f, 0f, mid, floor);
                int free = 0; for (int i = 0; i < feel.Length; i++) if (!hit[i]) feel[free++] = feel[i];
                System.Array.Resize(ref feel, free);
                var pos2 = P.ToArray(); var nrm2 = N.ToArray();
                for (int i = 0; i < pos2.Length; i++) { pos2[i] = Home(pos2[i]); nrm2[i] = HomeDir(nrm2[i]); }
                for (int i = 0; i < feel.Length; i++) feel[i] = Home(feel[i]);
                uv = U.ToArray(); nrm = nrm2; pos = pos2;
            }

            /// <summary>Points that hang together: one number each.</summary>
            static int[] Pieces(CockpitModel.RawPart p)
            {
                var up = new int[p.pos.Length]; for (int i = 0; i < up.Length; i++) up[i] = i;
                int Top(int x) { while (up[x] != x) { up[x] = up[up[x]]; x = up[x]; } return x; }
                foreach (var t in p.subs) for (int i = 0; i + 2 < t.Length; i += 3) { int a = Top(t[i]); up[Top(t[i + 1])] = a; up[Top(t[i + 2])] = a; }
                for (int i = 0; i < up.Length; i++) up[i] = Top(i);
                return up;
            }

            static void Boxes(CockpitModel.RawPart p, int[] piece, out Vector3[] lo, out Vector3[] hi)
            {
                lo = new Vector3[piece.Length]; hi = new Vector3[piece.Length];
                for (int i = 0; i < piece.Length; i++) { lo[i] = Vector3.one * 99f; hi[i] = Vector3.one * -99f; }
                for (int i = 0; i < piece.Length; i++) { int k = piece[i]; lo[k] = Vector3.Min(lo[k], p.pos[i]); hi[k] = Vector3.Max(hi[k], p.pos[i]); }
            }

            /// <summary>The print of the atlas all three corners lie on, or -1 (PSX/Cabin's CabPrintUV turns them the same way).</summary>
            int PrintAt(Vector2 a, Vector2 b, Vector2 c)
            {
                for (int k = 0; k < prints.Length; k++)
                {
                    var q = prints[k]; bool In(Vector2 u) { float dx = (u.x * CockpitModel.AtlasPx - q.x) / (Mathf.Abs(q.z) + 2f), dy = (u.y * CockpitModel.AtlasPx - q.y) / (Mathf.Abs(q.w) + 2f); return q.z < 0f ? dx * dx + dy * dy <= 1f : Mathf.Abs(dx) <= 1f && Mathf.Abs(dy) <= 1f; }
                    if (In(a) && In(b) && In(c)) return k;
                }
                return -1;
            }

            const float Cell = 0.04f;
            static int CellOf(float x, float z) => (Mathf.FloorToInt(x / Cell) + 512) * 1024 + Mathf.FloorToInt(z / Cell) + 512;

            /// <summary>No point above the skin over it: down to a hair under it.</summary>
            void Lower(List<Vector3> P)
            {
                var cells = new Dictionary<int, List<int>>(); var limit = new float[P.Count];
                float x0 = 9f, x1 = -9f, z0 = 9f, z1 = -9f;
                for (int i = 0; i < P.Count; i++)
                {
                    limit[i] = float.MaxValue; var p = P[i]; if (p.y < floor + 0.3f) continue;
                    int c = CellOf(p.x, p.z); if (!cells.TryGetValue(c, out var l)) cells[c] = l = new List<int>(); l.Add(i);
                    x0 = Mathf.Min(x0, p.x); x1 = Mathf.Max(x1, p.x); z0 = Mathf.Min(z0, p.z); z1 = Mathf.Max(z1, p.z);
                }
                for (int i = 0; i < skinT.Count; i += 3)
                {
                    Vector3 a = skin[skinT[i]], b = skin[skinT[i + 1]], c = skin[skinT[i + 2]]; var lo = Vector3.Min(a, Vector3.Min(b, c)); var hi = Vector3.Max(a, Vector3.Max(b, c));
                    if (hi.y < floor + 0.3f || hi.x < x0 || lo.x > x1 || hi.z < z0 || lo.z > z1) continue;
                    for (float x = Mathf.Max(lo.x, x0 - Cell); x <= Mathf.Min(hi.x, x1) + Cell; x += Cell)
                        for (float z = Mathf.Max(lo.z, z0 - Cell); z <= Mathf.Min(hi.z, z1) + Cell; z += Cell)
                            if (cells.TryGetValue(CellOf(x, z), out var l))
                                foreach (int k in l) if (DashMeets(a, b, c, 0, 2, 1, P[k].x, P[k].z, out float h) && h > floor + 0.3f && h < limit[k]) limit[k] = h;
                }
                for (int i = 0; i < P.Count; i++) if (limit[i] < float.MaxValue && P[i].y > limit[i] - DashIn) P[i] = new Vector3(P[i].x, limit[i] - DashIn, P[i].z);
            }

            /// <summary>The dash's ends are open in the file (its doors hide them): each closed with its own outline.</summary>
            void Close(List<Vector3> P, List<Vector3> N, List<int> cap, float side)
            {
                if (cap.Count < 3) return;
                float x = 0f; foreach (int i in cap) x = Mathf.Max(x, P[i].x * side);
                var q = new List<Vector2>(); foreach (int i in cap) q.Add(new Vector2(P[i].z, P[i].y));
                q.Sort((a, b) => a.x != b.x ? a.x.CompareTo(b.x) : a.y.CompareTo(b.y));
                float Turn(Vector2 o, Vector2 a, Vector2 b) => (a.x - o.x) * (b.y - o.y) - (a.y - o.y) * (b.x - o.x);
                var h = new List<Vector2>();
                for (int pass = 0; pass < 2; pass++)
                {
                    int from = h.Count;
                    for (int i = 0; i < q.Count; i++) { var p = q[pass == 0 ? i : q.Count - 1 - i]; while (h.Count >= from + 2 && Turn(h[h.Count - 2], h[h.Count - 1], p) <= 0f) h.RemoveAt(h.Count - 1); h.Add(p); }
                    h.RemoveAt(h.Count - 1);
                }
                int at = P.Count; foreach (var p in h) { P.Add(new Vector3(x * side, p.y, p.x)); N.Add(new Vector3(side, 0f, 0f)); }
                // (the outline runs against the clock in (ahead, up): seen from the right that is with the clock, a front face)
                for (int i = 1; i + 1 < h.Count; i++) { plain.Add(at); plain.Add(at + (side > 0f ? i + 1 : i)); plain.Add(at + (side > 0f ? i : i + 1)); }
            }

            /// <summary>The points a bent body meets first: the highest over every 3 cm of floor, the foremost over every 3 cm of bulkhead.</summary>
            static Vector3[] Outer(List<Vector3> P)
            {
                var top = new Dictionary<int, Vector3>(); var front = new Dictionary<int, Vector3>(); const float G = 0.03f;
                foreach (var p in P)
                {
                    int x = Mathf.FloorToInt(p.x / G) + 512, a = x * 1024 + Mathf.FloorToInt(p.z / G) + 512, b = x * 1024 + Mathf.FloorToInt(p.y / G) + 512;
                    if (!top.TryGetValue(a, out var t) || p.y > t.y) top[a] = p;
                    if (!front.TryGetValue(b, out var f) || p.z > f.z) front[b] = p;
                }
                var l = new List<Vector3>(top.Values); l.AddRange(front.Values); return l.ToArray();
            }
        }

        /// <summary>
        /// Which of a dash's outermost points do these faces stand in the way of? Along up (1): a face lower than the point, over the
        /// height of a knee. Along the car (2): a face that looks back into the cabin, nearer than the point. Across (0, a door's): its outer
        /// skin nearer than the point. On any thread.
        /// </summary>
        static void DashStruck(Vector3[] feel, bool[] hit, List<Vector3> v, List<int> t, int ax, float nose, float midX, float mid, float floor)
        {
            const float G = 0.05f; int o0 = ax == 0 ? 1 : 0, o1 = ax == 2 ? 1 : 2; float lo0 = 99f, hi0 = -99f, lo1 = 99f, hi1 = -99f;
            int Key(float a, float b) => (Mathf.FloorToInt(a / G) + 512) * 1024 + Mathf.FloorToInt(b / G) + 512;
            var cells = new Dictionary<int, List<int>>();
            for (int i = 0; i < feel.Length; i++)
            {
                var p = feel[i]; if (ax == 1 ? p.y < floor + 0.3f : ax == 2 ? p.z * nose < mid + 0.3f : Mathf.Abs(p.x - midX) < 0.4f) continue;
                int k = Key(p[o0], p[o1]); if (!cells.TryGetValue(k, out var l)) cells[k] = l = new List<int>(); l.Add(i);
                lo0 = Mathf.Min(lo0, p[o0]); hi0 = Mathf.Max(hi0, p[o0]); lo1 = Mathf.Min(lo1, p[o1]); hi1 = Mathf.Max(hi1, p[o1]);
            }
            for (int i = 0; i + 2 < t.Count; i += 3)
            {
                Vector3 a = v[t[i]], b = v[t[i + 1]], c = v[t[i + 2]]; var lo = Vector3.Min(a, Vector3.Min(b, c)); var hi = Vector3.Max(a, Vector3.Max(b, c));
                if (hi[o0] < lo0 || lo[o0] > hi0 || hi[o1] < lo1 || lo[o1] > hi1 || ax == 1 && hi.y < floor + 0.3f) continue;
                var n = Vector3.Cross(b - a, c - a); float side = lo.x + hi.x > 2f * midX ? 1f : -1f;
                if (ax == 2 && n.z * nose > -0.3f * n.magnitude || ax == 0 && n.x * side < 0.3f * n.magnitude) continue;
                for (float x = Mathf.Max(lo[o0], lo0 - G); x < Mathf.Min(hi[o0], hi0) + G; x += G)
                    for (float y = Mathf.Max(lo[o1], lo1 - G); y < Mathf.Min(hi[o1], hi1) + G; y += G)
                        if (cells.TryGetValue(Key(x, y), out var l))
                            foreach (int k in l)
                                if (!hit[k] && DashMeets(a, b, c, o0, o1, ax, feel[k][o0], feel[k][o1], out float at))
                                    hit[k] = ax == 1 ? at > floor + 0.3f && at < feel[k].y : ax == 2 ? at * nose > mid + 0.3f && at * nose < feel[k].z * nose
                                           : (feel[k].x - midX) * side > 0f && (at - midX) * side > 0.3f && (at - midX) * side < (feel[k].x - midX) * side;
            }
        }

        /// <summary>Where the line along axis <paramref name="ax"/> at (<paramref name="a"/>, <paramref name="b"/>) of the other two goes through a face.</summary>
        static bool DashMeets(Vector3 p, Vector3 q, Vector3 r, int o0, int o1, int ax, float a, float b, out float at)
        {
            at = 0f; float d = (q[o0] - p[o0]) * (r[o1] - p[o1]) - (r[o0] - p[o0]) * (q[o1] - p[o1]);
            if (Mathf.Abs(d) < 1e-10f) return false;
            float u = ((a - p[o0]) * (r[o1] - p[o1]) - (r[o0] - p[o0]) * (b - p[o1])) / d, w = ((q[o0] - p[o0]) * (b - p[o1]) - (a - p[o0]) * (q[o1] - p[o1])) / d;
            if (u < 0f || w < 0f || u + w > 1f) return false;
            at = p[ax] + u * (q[ax] - p[ax]) + w * (r[ax] - p[ax]); return true;
        }
    }

    /// <summary>Makes a car's cabin a step a frame while its doors are shut, then rests (<see cref="CarParts.WarmCabin"/>).</summary>
    public sealed class CabinWarm : MonoBehaviour
    {
        internal CarModelDef def; internal Mesh body;
        void Update() { if (def == null || CarParts.WarmStep(GetComponent<MeshFilter>(), def)) enabled = false; }
    }
}
