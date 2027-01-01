using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace PSXRacing
{
    /// <summary>
    /// CARPARTS STAGE 4: THE ENGINE IN THE BAY (decision 10). A car whose shell
    /// opens (CarParts.Allowed) gets its engine and the shared bay kit LOADED
    /// when it enters a place where its lid can open - its garage bay, the
    /// driveway or a meet lot on foot, the showroom, the inspection page, the
    /// player's car slowing under 15 km/h in free roam (<see cref="Preload"/>)
    /// - so the engine is ready before the lid can move. A lid never rises onto
    /// an empty bay: a press that comes first makes the lid WAIT (CarParts),
    /// and the wait is logged (<see cref="LongestWait"/>). The engine and the
    /// kit draw only while the hood is off its seat (zero pop-in: at 0 degrees
    /// the shut hood covers them); one draw each, assembled into one mesh a car
    /// at load (<see cref="Assemble"/>).
    ///
    /// PLACEMENT. The engine root stands at the car's Engine_Mount (or the
    /// per-car table's) as the fitted body carries it (the position through the
    /// body scale S, like a hinge pivot), with S cancelled (no shear), at one
    /// uniform scale: the table's (default 1.0), brought down to the mount's
    /// clear box where it would not fit, never below 0.92 (a car still too
    /// small is listed, <see cref="FitFails"/>). THE MIRROR: the car's
    /// downpipe side and the model's exhaust side are both in the imported
    /// frame (CarModelDef.hasEngineMount); a one-sided engine whose exhaust is
    /// on the other side is reflected (x -> -x); a V or flat engine never is
    /// for its exhaust, only by the table's hand. The kit: each Bay_ item at
    /// the car's Kit_ empty, else at the kit's default offset from the engine
    /// origin for the car's layout.
    ///
    /// The loader is one function (<see cref="EngineAssets"/>) so the real
    /// engines can move to an on-demand bundle like cockpit.bundle.
    /// </summary>
    public partial class CarEngineBay : MonoBehaviour
    {
        // =====================================================================
        //  The assets: one loader, a use count each
        // =====================================================================
        public static class EngineAssets
        {
            public const string Dir = "EngineModels/";
            static readonly Dictionary<string, EngineKitDef> loaded = new Dictionary<string, EngineKitDef>();
            static readonly Dictionary<string, ResourceRequest> pending = new Dictionary<string, ResourceRequest>();
            static readonly Dictionary<string, int> pendingFrom = new Dictionary<string, int>();
            /// <summary>Tests: hold a load this many frames past its start (the
            /// editor loads at once; a phone reading from storage does not).</summary>
            public static int TestDelayFrames;
            static readonly Dictionary<string, int> users = new Dictionary<string, int>();
            public static int Loads { get; private set; }

            /// <summary>The asset if it is in, else starts its load (async in play;
            /// at once in the editor's tools) and returns null.</summary>
            public static EngineKitDef Get(string key)
            {
                if (loaded.TryGetValue(key, out var d) && d != null) return d;
                if (!Application.isPlaying)
                {
                    var go = PSXTexDecode.LoadPrefab(Dir + key);
                    d = go != null ? go.GetComponent<EngineKitDef>() : null;
                    if (d != null) { loaded[key] = d; Loads++; EngineReal.Dress(d); }
                    return d;
                }
                if (!pending.TryGetValue(key, out var rq))
                {
                    rq = Resources.LoadAsync<GameObject>(Dir + key);
                    pending[key] = rq;
                    pendingFrom[key] = Time.frameCount;
                }
                if (!rq.isDone || Time.frameCount < pendingFrom[key] + TestDelayFrames) return null;
                pending.Remove(key);
                var g = rq.asset as GameObject;
                d = g != null ? g.GetComponent<EngineKitDef>() : null;
                if (d != null) { loaded[key] = d; Loads++; EngineReal.Dress(d); }
                return d;
            }

            public static void Use(string key, int delta)
            {
                users.TryGetValue(key, out int n);
                n = Mathf.Max(0, n + delta);
                users[key] = n;
                // the last user gone: the reference goes (the asset unloads with the next sweep)
                if (n == 0) loaded.Remove(key);
            }

            public static int Users(string key) { users.TryGetValue(key, out int n); return n; }
            public static int Cached => loaded.Count;
        }

        // =====================================================================
        //  Static API
        // =====================================================================

        /// <summary>The catalog row a body wears, where the place knows it
        /// (CarShell spawns, the viewer, CarBody): the engine's shape.</summary>
        static readonly Dictionary<MeshFilter, CarSpec> specs = new Dictionary<MeshFilter, CarSpec>();
        public static void Note(MeshFilter body, CarSpec spec)
        {
            if (body == null || spec == null) return;
            if (specs.Count > 64)
            {
                var gone = new List<MeshFilter>();
                foreach (var k in specs.Keys) if (k == null) gone.Add(k);
                foreach (var k in gone) specs.Remove(k);
            }
            specs[body] = spec;
        }

        /// <summary>The longest a lid waited for its engine, seconds (the hand-back's number).</summary>
        public static float LongestWait;
        public static int Waits;
        /// <summary>Cars whose engine would not fit their clear box even at 0.92.</summary>
        public static readonly List<string> FitFails = new List<string>();
        static readonly List<CarEngineBay> live = new List<CarEngineBay>();
        public static int LiveCount { get { live.RemoveAll(b => b == null); return live.Count; } }

        /// <summary>The catalogue car a body belongs to, or null.</summary>
        internal static CarSpec SpecOf(MeshFilter body) => body != null && specs.TryGetValue(body, out var s) ? s : null;

        public static CarEngineBay Of(MeshFilter body) => body != null ? body.GetComponent<CarEngineBay>() : null;

        /// <summary>Load this car's engine and kit now (a place where its lid can
        /// open). Nothing for a car without parts or without a mount.</summary>
        public static CarEngineBay Preload(MeshFilter body, CarModelDef def, CarSpec spec = null)
        {
            if (body == null || !CarParts.Allowed(def, body)) return null;
            CarParts.WarmCabin(body, def);      // (its cabin too: ready before a door moves)
            var pdef = CarParts.PartsDef(def);
            if (pdef == null || !pdef.hasEngineMount) return null;
            if ((CarParts.Available(def) & CarParts.Hood) == 0) return null;
            if (spec == null) specs.TryGetValue(body, out spec);
            var bay = Of(body);
            if (bay != null && bay.pdef == pdef) return bay;
            if (bay != null) Release(body);
            bay = body.gameObject.AddComponent<CarEngineBay>();
            bay.Init(body, def, pdef, spec);
            return bay;
        }

        /// <summary>Let go of this car's engine (it left the place, or a re-dress).</summary>
        public static void Release(MeshFilter body)
        {
            var bay = Of(body);
            if (bay == null) return;
            bay.Dispose();
            if (Application.isPlaying) Destroy(bay); else DestroyImmediate(bay);
        }

        // =====================================================================
        //  One car
        // =====================================================================

        MeshFilter body;
        CarModelDef def, pdef;
        CarSpec spec;
        public EngineLibrary.Choice Choice { get; private set; }
        public bool Reflected { get; private set; }
        public float Scale { get; private set; } = 1f;
        public bool Ready { get; private set; }
        public string Why { get; private set; } = "";
        Transform node;
        MeshFilter engineF, kitF, frontF;
        MeshRenderer engineR, kitR, frontR;
        /// <summary>DAMAGE-1224: radiator, fan and front intercooler on a node of their own while bodies bend (row
        /// "crashbody"): a crushed nose takes them along (<see cref="CrashBody"/>). Else one mesh with the kit, as before.</summary>
        public Transform Front
        {
            get
            {
                if (frontF == null && Ready && !disposed) { splitFront = true; Place(); if (!Application.isPlaying) Follow(); }
                return frontF != null ? frontF.transform : null;
            }
        }
        bool splitFront;
        /// <summary>Its place on an unhurt car (node frame), the middle of its front face, and how far back its rear face can go
        /// before it stands against the engine.</summary>
        public Vector3 FrontSeat { get; private set; }
        public Vector3 FrontFace { get; private set; }
        public float FrontRoom { get; private set; } = 0.02f;
        /// <summary>Its rear face from its seat along the car, how deep it is, and which way is ahead (node frame).</summary>
        public float FrontRear { get; private set; }
        public float FrontDepth { get; private set; } = 0.1f;
        public float FrontAhead { get; private set; } = 1f;

        /// <summary>The nose came back by this much at the front face (node frame): the stack goes back with it until it stands
        /// against the engine, then it is pressed flat between the two, and last it is driven a little way into it.</summary>
        public void Pressed(Vector3 move, Transform f)
        {
            if (crushOn) return;      // (the whole bay wears its crushed shape: CarEngineBay.Crush)
            float w = Mathf.Max(0f, -FrontAhead * move.z);
            float slide = Mathf.Min(w, FrontRoom);
            float flat = Mathf.Max(0.3f, 1f - (w - slide) / FrontDepth);
            slide += Mathf.Min(0.25f, w - slide - (1f - flat) * FrontDepth);
            f.localScale = new Vector3(1f, 1f, flat);
            f.localPosition = new Vector3(FrontSeat.x + Mathf.Clamp(move.x, -0.08f, 0.08f), FrontSeat.y + Mathf.Clamp(move.y, -0.06f, 0.06f),
                                          FrontSeat.z + FrontAhead * (FrontRear * (1f - flat) - slide));
        }
        /// <summary>...and what else stands in the bay (battery, bottles, the air box), each on its own: the first Sileighty at 45 mph
        /// carried its battery in front of its bumper (12-25). A piece goes back as far as the nose in front of it left it no room.</summary>
        public int KitCount => kitParts.Count;
        /// <summary>The place of the nose in front of this piece (node frame).</summary>
        public Vector3 KitFace(int i) => new Vector3(kitParts[i].mid.x, FrontSeat.y, FrontFace.z);
        public void KitPressed(int i, Vector3 move)
        {
            if (crushOn) return;
            var k = kitParts[i];
            // (nothing pushed: at its rest, also a piece that stands ahead of the radiator there)
            float w = -FrontAhead * move.z, room = Mathf.Max(0f, FrontAhead * (FrontFace.z - k.mid.z) - k.half.z), back = w <= 0f ? 0f : Mathf.Clamp(w - room, 0f, 0.60f);
            if (back == k.back || back != 0f && Mathf.Abs(back - k.back) < 0.002f) return;
            k.back = back; kitParts[i] = k; kitMoved = true;
        }
        /// <summary>After all of them: into the one mesh they share.</summary>
        public void KitDone()
        {
            if (crushOn || !kitMoved || kitF == null || kitF.sharedMesh == null) return;
            kitMoved = false;
            if (kitNow == null || kitNow.Length != kitRest.Length) kitNow = (Vector3[])kitRest.Clone();
            foreach (var k in kitParts)
                for (int v = k.from; v < k.from + k.count; v++) { var p = kitRest[v]; p.z -= FrontAhead * k.back; kitNow[v] = p; }
            kitF.sharedMesh.vertices = kitNow;
        }
        /// <summary>INSPECT (pc149): where one piece of the bay stands, by its name: its own mesh and its place under the renderer that
        /// draws it. False: not in this bay, or the bay is crushed (its pieces no longer have their own shape).</summary>
        public bool PieceAt(string name, out Mesh mesh, out Transform on, out Vector3 pos, out Quaternion rot, out Vector3 scale, out Material mat)
        {
            mesh = null; on = null; pos = Vector3.zero; rot = Quaternion.identity; scale = Vector3.one; mat = null;
            if (!Ready || disposed || crushOn || engineF == null) return false;
            foreach (var p in engine.pieces)
            {
                if (p.name != name || !Wanted(p)) continue;
                mesh = PlatformProfile.PC ? p.hd : p.low;
                on = engineF.transform; mat = engine.material;
                if (Reflected) scale = new Vector3(-1f, 1f, 1f);
                return mesh != null;
            }
            foreach (var k in kitAt3)
            {
                if (k.name != name) continue;
                mesh = k.mesh; rot = k.rot; scale = k.scale; mat = kit.material;
                bool front = k.ahead && frontF != null;
                on = front ? frontF.transform : kitF.transform;
                pos = front ? k.pos - FrontSeat : k.pos;
                return mesh != null;
            }
            return false;
        }
        /// <summary>
        /// The same piece on a car with a bent nose (owner, 2026-12-31, slide 4: the Civic's radiator stood in the picture and the
        /// line said NOT ON THIS MODEL; the whole bay of a bent car is one crushed shape and <see cref="PieceAt"/> has only the
        /// straight pieces): cut out of the mesh that is drawn, in its place. The mesh is new, whoever asked puts it away.
        /// </summary>
        public bool BentPieceAt(string name, out Mesh mesh, out Transform on, out Material mat)
        {
            mesh = null; on = null; mat = null;
            if (!Ready || disposed || engineF == null || engineF.sharedMesh == null) return false;
            bool hd = PlatformProfile.PC;
            int from = 0; Mesh piece = null; int at = 0;
            foreach (var p in engine.pieces)
            {
                if (!Wanted(p)) continue;
                var m = hd ? p.hd : p.low;
                if (m == null) continue;
                if (p.name == name) { piece = m; at = from; }
                from += m.vertexCount;
            }
            if (piece != null)
            {
                on = engineF.transform; mat = engine.material;
                mesh = CutOut(engineF.sharedMesh, piece, at, from, Reflected);
                return mesh != null;
            }
            bool ahead = false; int kits = 0, fronts = 0;
            foreach (var k in kitAt3)
            {
                bool f = k.ahead && frontF != null;
                if (k.name == name) { piece = k.mesh; ahead = f; at = f ? fronts : kits; }
                if (f) fronts += k.mesh.vertexCount; else kits += k.mesh.vertexCount;
            }
            var of = ahead ? frontF : kitF;
            if (piece == null || of == null || of.sharedMesh == null) return false;
            on = of.transform; mat = kit.material;
            mesh = CutOut(of.sharedMesh, piece, at, ahead ? fronts : kits, false);
            return mesh != null;
        }

        /// <summary>One piece's points out of the mesh they were put together in (<see cref="Combine"/> keeps them in a row).</summary>
        static Mesh CutOut(Mesh whole, Mesh piece, int from, int all, bool turned)
        {
            if (whole.vertexCount != all) return null;      // (not put together the way it is counted here)
            var m = Instantiate(piece); int n = piece.vertexCount;
            m.name = piece.name; m.hideFlags = HideFlags.DontSave;
            var v = new List<Vector3>(); var t = new List<Vector4>();
            whole.GetVertices(v); m.SetVertices(v, from, n);
            whole.GetNormals(v); if (v.Count == all) m.SetNormals(v, from, n);
            whole.GetTangents(t); if (t.Count == all) m.SetTangents(t, from, n);
            if (turned)
            {
                var i = m.triangles;
                for (int k = 0; k < i.Length; k += 3) { int a = i[k + 1]; i[k + 1] = i[k + 2]; i[k + 2] = a; }
                m.triangles = i;
            }
            m.RecalculateBounds();
            return m;
        }

        struct KitAt { public string name; public Mesh mesh; public Vector3 pos, scale; public Quaternion rot; public bool ahead; }
        readonly List<KitAt> kitAt3 = new List<KitAt>();

        struct KitPart { public int from, count; public Vector3 mid, half; public float back; }
        readonly List<KitPart> kitParts = new List<KitPart>();
        Vector3[] kitRest, kitNow; bool kitMoved;

        static bool AtTheFront(string piece) => piece == "Bay_Radiator" || piece == "Bay_Fan" || piece == "Bay_Intercooler";
        Vector3 solvedS = new Vector3(float.NaN, 0f, 0f);
        EngineKitDef engine, kit;
        bool usedEngine, usedKit, disposed, shown;
        /// <summary>The assets in the bay: Choice.key and Bay_Kit, or the finished models (EngineReal, LAB "realengines").</summary>
        string engineKey, kitKey, nextEngine, nextKit;
        public string EngineAsset => engineKey;
        public string KitAsset => kitKey;
        float requestedAt = -1f;
        /// <summary>The pieces in the assembled engine (names, for the fault markers).</summary>
        public readonly List<string> EnginePieces = new List<string>();
        public readonly List<string> KitPieces = new List<string>();
        public Renderer EngineRenderer => engineR;
        public Renderer KitRenderer => kitR;
        public Transform Node => node;
        /// <summary>Tests: ignore the reflection rule (proves the mirror test can fail).</summary>
        public static bool NoReflect;
        /// <summary>Tests and frames: every kit item at its default offset (the second placement path).</summary>
        public static bool IgnoreKitEmpties;

        void Init(MeshFilter b, CarModelDef d, CarModelDef pd, CarSpec s)
        {
            body = b; def = d; pdef = pd; spec = s;
            Choice = EngineLibrary.Choose(spec, pdef);
            engineKey = EngineReal.Engine(Choice); kitKey = EngineReal.Kit(Choice);
            live.Add(this);
            TryAssemble();
        }

        void Update()
        {
            if (disposed) return;
            if (nextEngine != null) TrySwap();
            if (!Ready) TryAssemble();
            if (Ready && body != null && body.transform.localScale != solvedS) Place();
            Follow();
        }

        /// <summary>Called by CarParts while a hood waits: ready yet? (and the wait logged)</summary>
        public bool ReadyForLid()
        {
            if (!Ready)
            {
                if (requestedAt < 0f) requestedAt = Time.realtimeSinceStartup;
                TryAssemble();
                if (!Ready) return false;
            }
            Follow();
            if (crushJob != null && !crushOn) return false;      // (a crushed car: nor onto an engine that still stands ahead of its nose)
            if (requestedAt >= 0f)
            {
                // the lid waited from its first ask to now
                float w = Time.realtimeSinceStartup - requestedAt;
                requestedAt = -1f;
                Waits++;
                if (w > LongestWait) LongestWait = w;
                Debug.Log($"[CarEngineBay] a lid waited {w * 1000f:0} ms for its engine ({Choice.key})");
            }
            return true;
        }

        void TryAssemble()
        {
            if (Ready || disposed) return;
            if (engine == null) { engine = EngineAssets.Get(engineKey); if (engine != null && !usedEngine) { EngineAssets.Use(engineKey, 1); usedEngine = true; } }
            if (kit == null) { kit = EngineAssets.Get(kitKey); if (kit != null && !usedKit) { EngineAssets.Use(kitKey, 1); usedKit = true; } }
            if (engine == null || kit == null) return;
            Assemble();
            Ready = true;
        }

        /// <summary>LAB "realengines" flipped: every bay takes the other models. The old ones stand until the new are in.</summary>
        public static void FlipModels()
        {
            live.RemoveAll(b => b == null);
            foreach (var b in live.ToArray())
            {
                b.nextEngine = EngineReal.Engine(b.Choice); b.nextKit = EngineReal.Kit(b.Choice);
                b.TrySwap();
            }
        }

        void TrySwap()
        {
            if (disposed || nextEngine == engineKey && nextKit == kitKey) { nextEngine = nextKit = null; return; }
            var ne = EngineAssets.Get(nextEngine); var nk = EngineAssets.Get(nextKit);
            if (ne == null || nk == null) return;
            EngineAssets.Use(nextEngine, 1); EngineAssets.Use(nextKit, 1);
            Strip();
            engine = ne; kit = nk; engineKey = nextEngine; kitKey = nextKit; nextEngine = nextKit = null;
            usedEngine = usedKit = true;
            Assemble();
            Ready = true;
        }

        /// <summary>Out of the bay: the node, its meshes, the holds on the assets.</summary>
        void Strip()
        {
            Uncrush(true);
            if (engineF != null) Kill(engineF.sharedMesh);
            if (kitF != null) Kill(kitF.sharedMesh);
            if (frontF != null) Kill(frontF.sharedMesh);
            if (node != null) Kill(node.gameObject);
            node = null; engineF = kitF = frontF = null; engineR = kitR = frontR = null;
            if (usedEngine) EngineAssets.Use(engineKey, -1);
            if (usedKit) EngineAssets.Use(kitKey, -1);
            usedEngine = usedKit = false;
            engine = kit = null;
            Ready = false;
        }

        bool Wanted(EngineKitDef.Piece p) => Wanted(Choice, p);

        /// <summary>Does this car's engine have this piece (its gearbox, its turbo, its kind of fan)?</summary>
        internal static bool Wanted(EngineLibrary.Choice c, EngineKitDef.Piece p)
        {
            switch (p.option)
            {
                case null: case "": return true;
                case "gearbox_inline": return c.gearbox == "Eng_Gearbox_Inline";
                case "gearbox_transaxle": return c.gearbox == "Eng_Gearbox_Transaxle";
                case "turbo1": return c.turbos >= 1;
                case "turbo2": return c.turbos >= 2;
                case "sc": return c.supercharger;
                case "fanclutch": return !c.electricFan;
                case "ohc": return !c.pushrod;
                case "pushrod": return c.pushrod;
                case "fan": return c.electricFan;
                case "ic": return c.intercooler;
                case "ictop": return c.intercoolerTop;
                default: return false;   // engineout: the junkyard's
            }
        }

        /// <summary>The car's engine (and kit) as one mesh each, the pieces it
        /// needs, the reflection and the fit decided.</summary>
        void Assemble()
        {
            bool hd = PlatformProfile.PC;
            // ---- the mirror ------------------------------------------------
            EngineLibrary.Table.TryGetValue(spec != null ? spec.id : "", out var row);
            if (row == null) EngineLibrary.Table.TryGetValue(pdef.key, out row);
            bool handReflect = row != null && row.reflect;
            int carSide = pdef.engineDownpipeSide;
            Reflected = !NoReflect && !engine.keepHand && (engine.exhaustSide != 0 && carSide != 0 ? engine.exhaustSide != carSide : false) ^ handReflect;
            // ---- the fit ------------------------------------------------------
            Vector3 mn = new Vector3(1e9f, 1e9f, 1e9f), mx = -mn;
            var parts = new List<CombineInstance>();
            EnginePieces.Clear();
            foreach (var p in engine.pieces)
            {
                if (!Wanted(p)) continue;
                var m = hd ? p.hd : p.low;
                if (m == null) continue;
                parts.Add(new CombineInstance { mesh = m, transform = Matrix4x4.identity });
                EnginePieces.Add(p.name);
                if (p.inFit) { mn = Vector3.Min(mn, p.min); mx = Vector3.Max(mx, p.max); }
            }
            if (Reflected) { float a = -mx.x, b = -mn.x; mn.x = a; mx.x = b; }
            fitMin = mn; fitMax = mx;
            float s = Choice.scale;
            var cb = pdef.engineClearBox;
            Why = "";
            if (cb != null && cb.Length == 6)
            {
                // front +Y, back -Y, left = the source's -X = imported +X, right = imported -X, up +Z, down -Z
                float[] need = { mx.y, -mn.y, mx.x, -mn.x, mx.z, -mn.z };
                for (int i = 0; i < 6; i++) if (need[i] > 1e-4f && cb[i] > 0f) s = Mathf.Min(s, cb[i] / need[i]);
                if (s < EngineLibrary.ScaleMin)
                {
                    Why = $"needs x{s:0.000} to fit its clear box, held at {EngineLibrary.ScaleMin}";
                    string id = (spec != null ? spec.id : pdef.key) + " (" + Choice.key + ")";
                    if (!FitFails.Contains(id)) FitFails.Add(id);
                    s = EngineLibrary.ScaleMin;
                }
            }
            Scale = Mathf.Clamp(s, EngineLibrary.ScaleMin, EngineLibrary.ScaleMax);
            var em = Combine(parts, "EngineBay_" + engineKey, Reflected, !engine.standIn);
            // ---- the node and the renderers -----------------------------------
            var go = new GameObject("EngineBay");
            go.layer = body.gameObject.layer;
            if (!Application.isPlaying) go.hideFlags = HideFlags.DontSave;
            node = go.transform;
            node.SetParent(body.transform, false);
            engineF = NewRenderer("Engine", engine.material, out engineR);
            engineF.sharedMesh = em;
            kitF = NewRenderer("BayKit", kit.material, out kitR);
            Place();
            Show(shown);
            if (!Application.isPlaying) { Ready = true; Follow(); }
        }

        MeshFilter NewRenderer(string name, Material mat, out MeshRenderer r)
        {
            var g = new GameObject(name);
            g.layer = node.gameObject.layer;
            if (!Application.isPlaying) g.hideFlags = HideFlags.DontSave;
            g.transform.SetParent(node, false);
            var f = g.AddComponent<MeshFilter>();
            r = g.AddComponent<MeshRenderer>();
            r.sharedMaterial = mat;
            // decision 14: no shadows from engines unless the PC tier's
            r.shadowCastingMode = PlatformProfile.PCShadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
            r.lightProbeUsage = LightProbeUsage.Off;
            r.reflectionProbeUsage = ReflectionProbeUsage.Off;
            var br = body.GetComponent<MeshRenderer>();
            if (br != null) r.renderingLayerMask = br.renderingLayerMask;
            return f;
        }

        /// <summary><paramref name="authored"/>: the model's own normals are turned over with it, not worked out anew.</summary>
        static Mesh Combine(List<CombineInstance> parts, string name, bool reflect, bool authored = false)
        {
            var m = new Mesh { name = name, hideFlags = HideFlags.DontSave, indexFormat = IndexFormat.UInt32 };
            if (parts.Count > 0) m.CombineMeshes(parts.ToArray(), true, true);
            if (reflect)
            {
                var v = m.vertices;
                for (int i = 0; i < v.Length; i++) v[i].x = -v[i].x;
                m.vertices = v;
                var t = m.triangles;
                for (int i = 0; i < t.Length; i += 3) { int a = t[i + 1]; t[i + 1] = t[i + 2]; t[i + 2] = a; }
                m.triangles = t;
                if (authored)
                {
                    var n = m.normals;
                    for (int i = 0; i < n.Length; i++) n[i].x = -n[i].x;
                    m.normals = n;
                }
                else m.RecalculateNormals();
            }
            m.RecalculateBounds();
            return m;
        }

        /// <summary>The engine at the mount as the fitted body carries it, S
        /// cancelled; the kit at its seats (rebuilt: its seats go through S).</summary>
        void Place()
        {
            Uncrush(false);
            var S = body.transform.localScale;
            solvedS = S;
            node.localPosition = Vector3.zero;
            node.localRotation = Quaternion.identity;
            node.localScale = new Vector3(1f / S.x, 1f / S.y, 1f / S.z);
            var et = engineF.transform;
            et.localPosition = Vector3.Scale(S, pdef.engineMountPos);
            et.localRotation = pdef.engineMountRot;
            et.localScale = Vector3.one * Scale;
            // the kit, in the node's (unscaled, body-aligned) frame
            bool hd = PlatformProfile.PC;
            var carRot = Quaternion.Inverse(Quaternion.Euler(0f, pdef.bodyYaw, 0f));   // car frame -> mesh frame
            var parts = new List<CombineInstance>(); var front = new List<CombineInstance>();
            bool split = splitFront || CrashShape.On;
            Vector3 seat = Vector3.zero;
            KitPieces.Clear(); kitAt3.Clear(); kitParts.Clear(); kitMoved = false; kitNow = null; int kitAt = 0; clutchFrom = clutchCount = 0;
            foreach (var p in kit.pieces)
            {
                if (!Wanted(p)) continue;
                var m = hd ? p.hd : p.low;
                if (m == null) continue;
                string empty = "Kit_" + p.name.Substring(4);   // Bay_Battery -> Kit_Battery
                Vector3 pos; Quaternion rot;
                int at = -1;
                bool ownSeats = !string.IsNullOrEmpty(kit.seatsFor) && kit.seatsFor == pdef.key;   // (a finished kit in the bay it was made in)
                if (pdef.kitMounts != null && p.name != "Bay_Intercooler_Top" && !IgnoreKitEmpties && !ownSeats && !p.onEngine)
                    for (int i = 0; i < pdef.kitMounts.Length; i++) if (pdef.kitMounts[i].name == empty) at = i;
                if (at >= 0) { pos = Vector3.Scale(S, pdef.kitMounts[at].pos); rot = pdef.kitMounts[at].rot * carRot; }
                else
                {
                    var d = Choice.layout == EngineLayout.Transverse ? p.defaultTransverse : p.defaultLongitudinal;
                    // (a finished kit's hoses meet the engine, which S does not stretch: its places are the engine's metres)
                    pos = kit.standIn ? Vector3.Scale(S, pdef.engineMountPos + carRot * d) : Vector3.Scale(S, pdef.engineMountPos) + carRot * d * Scale;
                    rot = carRot;
                }
                bool ahead = split && AtTheFront(p.name);
                var how = Matrix4x4.TRS(pos, rot, Vector3.one);
                var stands = new KitAt { name = p.name, mesh = m, pos = pos, rot = rot, scale = Vector3.one, ahead = ahead };
                if (p.onEngine)
                {
                    how = Matrix4x4.TRS(et.localPosition, et.localRotation, et.localScale);
                    stands.pos = et.localPosition; stands.rot = et.localRotation; stands.scale = et.localScale;
                    if (p.name == "Bay_Fan_Clutch")
                    {
                        how *= Matrix4x4.TRS(engine.fanPos, Quaternion.identity, engine.fanScale);
                        stands.pos += et.localRotation * Vector3.Scale(et.localScale, engine.fanPos);
                        stands.scale = Vector3.Scale(et.localScale, engine.fanScale);
                    }
                    pos = how.MultiplyPoint3x4(m.bounds.center) - new Vector3(0f, 0.2f, 0f);
                }
                kitAt3.Add(stands);
                if (ahead && (front.Count == 0 || p.name == "Bay_Radiator")) seat = pos + new Vector3(0f, 0.2f, 0f);
                (ahead ? front : parts).Add(new CombineInstance { mesh = m, transform = how });
                if (split && !ahead && p.name == "Bay_Fan_Clutch") { clutchFrom = kitAt; clutchCount = m.vertexCount; kitAt += m.vertexCount; }   // (bolted to the engine: the nose does not push it)
                else if (split && !ahead)
                {
                    var mb = m.bounds; Vector3 lo = Vector3.one * 1e6f, hi = -lo;
                    for (int c = 0; c < 8; c++) { var q = how.MultiplyPoint3x4(mb.center + Vector3.Scale(mb.extents, new Vector3((c & 1) == 0 ? -1f : 1f, (c & 2) == 0 ? -1f : 1f, (c & 4) == 0 ? -1f : 1f))); lo = Vector3.Min(lo, q); hi = Vector3.Max(hi, q); }
                    kitParts.Add(new KitPart { from = kitAt, count = m.vertexCount, mid = (lo + hi) * 0.5f, half = (hi - lo) * 0.5f });
                    kitAt += m.vertexCount;
                }
                KitPieces.Add(p.name + (at >= 0 ? " @" + empty : p.onEngine ? " @engine" : " @default"));
            }
            if (kitF.sharedMesh != null) Kill(kitF.sharedMesh);
            kitF.sharedMesh = Combine(parts, "BayKit", false);
            kitRest = split ? kitF.sharedMesh.vertices : null; if (kitRest == null || kitRest.Length != kitAt) kitParts.Clear();
            if (front.Count == 0) return;
            if (frontF == null) { frontF = NewRenderer("BayKitFront", kit.material, out frontR); frontR.enabled = shown; }
            if (frontF.sharedMesh != null) Kill(frontF.sharedMesh);
            for (int i = 0; i < front.Count; i++) { var c = front[i]; c.transform = Matrix4x4.Translate(-seat) * c.transform; front[i] = c; }
            frontF.sharedMesh = Combine(front, "BayKitFront", false);
            frontF.transform.localPosition = seat;
            FrontSeat = seat;
            float ahd = Mathf.Sign(seat.z - et.localPosition.z), reach = float.MinValue;
            var eb = engineF.sharedMesh.bounds; var em = Matrix4x4.TRS(et.localPosition, et.localRotation, et.localScale);
            for (int i = 0; i < 8; i++)
                reach = Mathf.Max(reach, ahd * em.MultiplyPoint3x4(eb.center + Vector3.Scale(eb.extents, new Vector3((i & 1) == 0 ? -1f : 1f, (i & 2) == 0 ? -1f : 1f, (i & 4) == 0 ? -1f : 1f))).z);
            var fb = frontF.sharedMesh.bounds;
            FrontAhead = ahd;
            FrontRear = ahd * fb.center.z - fb.extents.z; FrontDepth = Mathf.Max(0.05f, 2f * fb.extents.z);
            FrontFace = seat + new Vector3(0f, 0f, ahd * (FrontRear + FrontDepth));
            FrontRoom = Mathf.Max(0.005f, ahd * seat.z + FrontRear - reach - 0.01f);
            CrashBody.BayPlaced(body);
        }

        /// <summary>Draw or hide the engine and kit (CarParts: on as the hood
        /// leaves its seat, off when it is back on it).</summary>
        public void Show(bool on)
        {
            shown = on;
            on &= crushJob == null || crushOn;      // (a crushed car's engine is drawn from its first crushed shape on, a few frames later)
            if (engineR != null) engineR.enabled = on;
            if (kitR != null) kitR.enabled = on;
            if (frontR != null) frontR.enabled = on;
        }

        public bool Shown => shown && Ready;

        static void Kill(Object o)
        {
            if (o == null) return;
            if (Application.isPlaying) Destroy(o); else DestroyImmediate(o);
        }

        void Dispose()
        {
            if (disposed) return;
            disposed = true;
            live.Remove(this);
            Strip();
        }

        void OnDestroy() => Dispose();
    }
}
